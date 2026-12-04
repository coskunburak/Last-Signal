using UnityEngine;

namespace LastSignal.Audio
{
    /// <summary>Scene-owned audio presentation director (16-voice pool, occlusion & tension music).</summary>
    [DisallowMultipleComponent]
    public sealed class ProductionAudio : MonoBehaviour
    {
        public const int VoiceBudget = 16;
        [SerializeField] AudioCatalog catalog;
        [SerializeField] AudioSurface[] groundAreas = System.Array.Empty<AudioSurface>();
        public void ConfigureGroundAreas(AudioSurface[] areas) => groundAreas = areas;

        readonly AudioSource[] sources = new AudioSource[VoiceBudget];
        readonly AudioLowPassFilter[] filters = new AudioLowPassFilter[VoiceBudget];
        readonly Transform[] owners = new Transform[VoiceBudget];
        readonly bool[] fixedPosition = new bool[VoiceBudget];
        readonly AudioCue[] playing = new AudioCue[VoiceBudget];
        readonly float[] gains = new float[VoiceBudget], cutoff = new float[VoiceBudget];
        readonly int[] previous = new int[(int)AudioCue.RunnerRecovery + 1];
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly AudioSource[] loops = new AudioSource[8];
        static readonly AudioCue[] LoopCues = { AudioCue.Wind, AudioCue.Rain, AudioCue.HeavyRain, AudioCue.Night, AudioCue.Interior, AudioCue.Exploration, AudioCue.Threat, AudioCue.Relief };
        readonly System.Random random = new System.Random(15015);
        readonly AudioTension tension = new AudioTension();

        Transform listener;
        InteractionController interaction;
        float nextOcclusion, duckUntil, elapsed;
        int occlusionCursor;
        bool initialized;

        public AudioPreferences Preferences { get; } = new AudioPreferences();
        public AudioCatalog Catalog => catalog;
        public AudioCue LastCue { get; private set; }
        public int CueCount { get; private set; }
        public AudioCue MusicState => tension.State;
        public string Caption { get; private set; } = "";
        float captionUntil;
        public bool Active => initialized && isActiveAndEnabled && listener && listener.gameObject.activeInHierarchy;
        public void Configure(AudioCatalog value)
        {
            catalog = value;
            if (!catalog) return;
            if (!initialized)
            {
                EnsureInitialized();
                if (!enabled) enabled = true;
            }
            else
            {
                BindLoopClips();
            }
            if (initialized && listener == null && isActiveAndEnabled && Camera.main != null)
                BeginSession(Camera.main.transform);
        }

        void Awake()
        {
            Preferences.Load();
            for (int i = 0; i < previous.Length; i++) previous[i] = -1;
            if (catalog) EnsureInitialized();
        }

        bool EnsureInitialized()
        {
            if (initialized) return true;
            if (!catalog) return false;
            for (int i = 0; i < VoiceBudget; i++)
            {
                sources[i] = CreateSource("Cue " + i);
                filters[i] = sources[i].gameObject.AddComponent<AudioLowPassFilter>();
                cutoff[i] = 22000;
            }
            for (int i = 0; i < loops.Length; i++)
                loops[i] = CreateSource(LoopCues[i].ToString());
            BindLoopClips();
            initialized = true;
            return true;
        }

        void BindLoopClips()
        {
            if (!catalog) return;
            for (int i = 0; i < loops.Length; i++)
            {
                if (!loops[i]) continue;
                var cue = catalog.Get(LoopCues[i]);
                if (cue == null || cue.clips.Length == 0) continue;
                loops[i].clip = cue.clips[0]; loops[i].loop = true; loops[i].spatialBlend = 0;
                loops[i].outputAudioMixerGroup = catalog.Group(cue.bus); loops[i].priority = cue.priority; loops[i].volume = 0;
            }
        }

        AudioSource CreateSource(string label)
        {
            var go = new GameObject("Audio " + label); go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>(); source.playOnAwake = false; source.dopplerLevel = 0;
            return source;
        }

        void OnEnable()
        {
            if (initialized && listener == null && Camera.main != null)
                BeginSession(Camera.main.transform);
        }

        void Start()
        {
            if (!initialized && !EnsureInitialized())
            {
                Debug.LogError("Audio catalog missing.", this);
                enabled = false;
                return;
            }
            ApplyPreferences();
        }
        public void ApplyPreferences() { if (catalog && !Preferences.Apply(catalog.mixer)) Debug.LogWarning("Audio mixer parameter mapping incomplete.", this); }

        public void BeginSession(Transform listenerTransform, GameObject playerRoot = null)
        {
            EndSession();
            if (!initialized || !listenerTransform) return;
            listener = listenerTransform;
            interaction = playerRoot ? playerRoot.GetComponent<InteractionController>() : listenerTransform.GetComponentInParent<InteractionController>();
            if (interaction) interaction.InteractionSucceeded += OnInteraction;
        }

        public void EndSession()
        {
            if (interaction) interaction.InteractionSucceeded -= OnInteraction;
            interaction = null; listener = null; elapsed = 0; tension.Reset(); Caption = ""; duckUntil = 0;
            for (int i = 0; i < sources.Length; i++) { if (sources[i]) sources[i].Stop(); owners[i] = null; }
            for (int i = 0; i < loops.Length; i++) if (loops[i]) loops[i].Stop();
        }

        void OnDisable() => EndSession();
        void OnInteraction() { if (listener) Play(AudioCue.Confirm, listener, .5f); }
        public void Threat(Transform actor)
        { if (Active && listener && actor && (actor.position - listener.position).sqrMagnitude < 24 * 24) tension.Signal(elapsed); }
        public void StopOwner(Transform actor)
        { for (int i = 0; i < sources.Length; i++) if (owners[i] == actor) { if (sources[i]) sources[i].Stop(); owners[i] = null; } }
        public static string Direction(Vector3 local)
        { return Mathf.Abs(local.x) > Mathf.Abs(local.z) ? (local.x < 0 ? "Sol" : "Sağ") : (local.z < 0 ? "Arka" : "Ön"); }

        public bool Play(AudioCue id, Transform owner, float scale = 1)
            => PlayAt(id, owner, owner ? owner.position + Vector3.up * .8f : Vector3.zero, scale, false);

        public bool PlayAt(AudioCue id, Transform owner, Vector3 position, float scale = 1, bool fixedWorldPosition = true)
        {
            if (!Active || !listener || !owner) return false;
            var cue = catalog.Get(id);
            if (cue == null || cue.clips == null || cue.clips.Length == 0) return false;
            float distance = (position - listener.position).sqrMagnitude;
            if (cue.spatial && distance > cue.range * cue.range) return false;
            bool critical = id == AudioCue.ZombieTelegraph || id == AudioCue.LurkerTelegraph || id == AudioCue.RunnerTelegraph || id == AudioCue.RunnerPreparation;
            if (critical || id == AudioCue.ZombieAlert)
            {
                Caption = (critical ? "Saldırı hazırlığı" : "Yakın hırıltı") + " · " + Direction(listener.InverseTransformDirection(owner.position - listener.position));
                captionUntil = elapsed + 1.4f;
                if (critical) duckUntil = elapsed + .9f;
            }
            int slot = -1, activeCategory = 0;
            int start = critical ? 0 : 4;
            for (int i = 0; i < VoiceBudget; i++) if (sources[i].isPlaying && playing[i] == id) activeCategory++;
            if (!critical && activeCategory >= (id == AudioCue.ZombieIdle ? 2 : 4))
            {
                if (id != AudioCue.Fire) return false;
                for (int i = start; i < VoiceBudget; i++) if (sources[i].isPlaying && playing[i] == id && (slot < 0 || sources[i].time > sources[slot].time)) slot = i;
            }
            if (slot < 0) for (int i = start; i < VoiceBudget; i++) if (!sources[i].isPlaying) { slot = i; break; }
            if (slot < 0)
            {
                int least = -1;
                for (int i = start; i < VoiceBudget; i++) if ((critical || sources[i].priority > cue.priority) && (least < 0 || sources[i].priority > sources[least].priority)) least = i;
                slot = least;
            }
            if (slot < 0) return false;
            int index = AudioCatalog.Variation(cue.clips.Length, previous[(int)id], random.Next());
            var clip = cue.clips[index]; if (!clip) return false;
            previous[(int)id] = index;
            var source = sources[slot]; source.Stop(); owners[slot] = owner; playing[slot] = id;
            source.transform.position = position; fixedPosition[slot] = fixedWorldPosition;
            source.outputAudioMixerGroup = catalog.Group(cue.bus); source.clip = clip; source.loop = false;
            source.spatialBlend = cue.spatial ? 1 : 0; source.rolloffMode = AudioRolloffMode.Linear; source.minDistance = 1; source.maxDistance = cue.range;
            source.priority = cue.priority; source.pitch = 1 + ((float)random.NextDouble() * 2 - 1) * cue.pitchVariation;
            gains[slot] = Mathf.Clamp01(cue.gain * scale * (.93f + (float)random.NextDouble() * .07f)); source.volume = gains[slot];
            cutoff[slot] = 22000; filters[slot].cutoffFrequency = 22000;
            source.Play(); LastCue = id; CueCount++; return true;
        }

        public void Step(Transform actor, float scale, bool zombie)
        {
            if (!Active || !listener || (actor.position - listener.position).sqrMagnitude > (zombie ? 14 * 14 : 3 * 3)) return;
            int count = Physics.RaycastNonAlloc(actor.position + Vector3.up * .35f, Vector3.down, hits, 1.2f, ~((1 << 8) | (1 << 2)), QueryTriggerInteraction.Ignore);
            Collider surface = null; float nearest = float.MaxValue;
            if (count < hits.Length) for (int i = 0; i < count; i++) if (!hits[i].transform.IsChildOf(actor) && (hits[i].distance < nearest - .01f || Mathf.Abs(hits[i].distance - nearest) <= .01f && AudioSurface.Resolve(hits[i].collider) == AudioSurfaceKind.Wood)) { nearest = hits[i].distance; surface = hits[i].collider; }
            var kind = AudioSurface.Resolve(surface);
            if (kind == AudioSurfaceKind.Default || kind == AudioSurfaceKind.Grass)
                for (int i = 0; i < groundAreas.Length; i++) if (groundAreas[i] && groundAreas[i].ContainsArea(actor.position)) { kind = groundAreas[i].surface; break; }
            var cue = AudioSurface.Cue(kind);
            if (catalog.Get(cue) == null) cue = AudioCue.StepDefault;
            Play(cue, actor, scale * (zombie ? .7f : 1));
        }

        void LateUpdate()
        {
            if (!initialized) return;
            if (!Active || !listener)
            {
                for (int i = 0; i < loops.Length; i++) if (loops[i].isPlaying) loops[i].Pause();
                for (int i = 0; i < sources.Length; i++) if (sources[i].isPlaying) { sources[i].Stop(); owners[i] = null; }
                Caption = ""; return;
            }
            float dt = Mathf.Min(Time.deltaTime, .1f); elapsed += dt; tension.Tick(elapsed);
            if (elapsed > captionUntil) Caption = "";
            float duck = elapsed < duckUntil ? .55f : 1;
            for (int i = 0; i < loops.Length; i++)
            {
                var source = loops[i]; if (!source.clip) continue;
                float weight = i == 0 ? 0.35f : i == 3 ? 0.45f : (LoopCues[i] == tension.State ? 1f : 0f);
                float target = catalog.Get(LoopCues[i]).gain * weight * (i < 5 ? duck : 1);
                source.volume = Mathf.MoveTowards(source.volume, target, dt * .18f);
                if (source.volume > .001f) { source.UnPause(); if (!source.isPlaying) source.Play(); }
                else if (source.isPlaying) source.Stop();
            }
            if (elapsed >= nextOcclusion)
            {
                nextOcclusion = elapsed + .1f;
                for (int n = 0; n < 4; n++)
                {
                    int i = occlusionCursor++ % VoiceBudget;
                    if (!sources[i].isPlaying || !owners[i] || sources[i].spatialBlend == 0) continue;
                    Vector3 delta = sources[i].transform.position - listener.position;
                    bool blocked = Physics.Raycast(listener.position, delta.normalized, delta.magnitude, ~((1 << 8) | (1 << 2)), QueryTriggerInteraction.Ignore);
                    cutoff[i] = blocked ? 3200 : 22000;
                }
            }
            for (int i = 0; i < sources.Length; i++)
            {
                if (!sources[i].isPlaying) continue;
                if (!owners[i] || !owners[i].gameObject.activeInHierarchy) { sources[i].Stop(); continue; }
                if (!fixedPosition[i]) sources[i].transform.position = owners[i].position + Vector3.up * .8f;
                filters[i].cutoffFrequency = Mathf.Lerp(filters[i].cutoffFrequency, cutoff[i], 1 - Mathf.Exp(-dt * 8));
                sources[i].volume = Mathf.Lerp(sources[i].volume, gains[i] * (cutoff[i] < 10000 ? .65f : 1) * (playing[i] == AudioCue.Fire && elapsed < duckUntil ? .7f : 1), 1 - Mathf.Exp(-dt * 8));
            }
        }
    }
}
