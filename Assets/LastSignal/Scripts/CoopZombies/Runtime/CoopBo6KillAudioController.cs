using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-04 WP-02: 5-Layer BO6 "Critical Kill &amp; Relief" Audio Stack.
    /// Pre-allocates spatial &amp; local AudioSources and synthesizes fallback AudioClips once at Awake():
    /// Layer 1 (+0ms Sub-Bass Pressure Pop), Layer 2 (+0ms Dry Cranial/Bone Snap),
    /// Layer 3 (+16ms Wet Hydrostatic Burst), Layer 4 (+20ms Local-Only BO6 Tension-Release Chime
    /// pitch-scaled by KillComboState), and Layer 5 (+150..350ms Spatial Floor-Drop Plops).
    /// Zero runtime GC after Awake(). Preserves Layers 1-4 when Reduced Gore is enabled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBo6KillAudioController : MonoBehaviour
    {
        public const int SpatialSourcePoolSize = 8;
        public const int LocalSourcePoolSize = 4;
        public const int PendingLayerCapacity = 24;
        private const int SampleRate = 22050;
        private const float MinFloorDropIntervalSec = 0.055f;

        private enum PendingLayerKind : byte
        {
            WetBurst = 0,
            ReliefChime = 1,
            FloorDropPlop = 2
        }

        private struct PendingAudioLayer
        {
            public bool Active;
            public PendingLayerKind Kind;
            public float RemainingSec;
            public Vector3 WorldPos;
            public float Volume;
            public float Pitch;
            public bool IsLocalKiller;
            public bool IsCritical;
        }

        public static CoopBo6KillAudioController Instance { get; private set; }

        [Header("Optional Clip Overrides (Procedural Fallback if Unset)")]
        [SerializeField] private AudioClip _subBassPopClip;
        [SerializeField] private AudioClip _dryBoneSnapClip;
        [SerializeField] private AudioClip _wetHydrostaticBurstClip;
        [SerializeField] private AudioClip _standardReliefChimeClip;
        [SerializeField] private AudioClip _criticalReliefChimeClip;
        [SerializeField] private AudioClip _wetFloorDropClip;

        private readonly AudioSource[] _spatialSources = new AudioSource[SpatialSourcePoolSize];
        private readonly AudioSource[] _localSources = new AudioSource[LocalSourcePoolSize];
        private readonly PendingAudioLayer[] _pendingLayers = new PendingAudioLayer[PendingLayerCapacity];

        private AudioClip _resolvedSubBassClip;
        private AudioClip _resolvedBoneSnapClip;
        private AudioClip _resolvedWetBurstClip;
        private AudioClip _resolvedStandardChimeClip;
        private AudioClip _resolvedCriticalChimeClip;
        private AudioClip _resolvedFloorDropClip;

        private Transform _audioRoot;
        private bool _initialized;
        private int _nextSpatialIndex;
        private int _nextLocalIndex;
        private float _elapsedTime;
        private float _lastFloorDropTime = -10f;
        private int _lastManualFrame = -1;
        private uint _rngSeed = 0xB06F1EEu;

        public bool IsInitialized => _initialized;
        public int TotalKillsTriggered { get; private set; }
        public int TotalWetBurstsPlayed { get; private set; }
        public int TotalReliefChimesPlayed { get; private set; }
        public int TotalFloorDropsPlayed { get; private set; }
        public float LastReliefChimePitch { get; private set; }
        public bool LastReliefChimeWasCritical { get; private set; }
        public bool LastReliefChimeWasLocal2D { get; private set; }

        public static CoopBo6KillAudioController EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopBo6KillAudioController>();
            if (Instance == null)
            {
                var go = new GameObject("CoopBo6KillAudioController");
                Instance = go.AddComponent<CoopBo6KillAudioController>();
            }
            Instance.EnsureInitialized();
            return Instance;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            else if (!ReferenceEquals(Instance, this))
            {
                Destroy(gameObject);
                return;
            }

            EnsureInitialized();
        }

        private void OnDisable()
        {
            ClearPending();
        }

        private void OnDestroy()
        {
            ClearPending();
            CleanupProceduralClips();
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }

        private void Update()
        {
            if (_lastManualFrame == Time.frameCount)
                return;

            StepAudio(Time.deltaTime);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            var rootGo = new GameObject("Bo6KillAudioPool");
            rootGo.transform.SetParent(transform, false);
            _audioRoot = rootGo.transform;

            for (int i = 0; i < SpatialSourcePoolSize; i++)
            {
                var go = new GameObject("Bo6SpatialSrc_" + i);
                go.transform.SetParent(_audioRoot, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1.0f;
                src.dopplerLevel = 0f;
                src.minDistance = 2.0f;
                src.maxDistance = 38.0f;
                _spatialSources[i] = src;
            }

            for (int i = 0; i < LocalSourcePoolSize; i++)
            {
                var go = new GameObject("Bo6LocalSrc_" + i);
                go.transform.SetParent(_audioRoot, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0.0f;
                src.dopplerLevel = 0f;
                _localSources[i] = src;
            }

            _resolvedSubBassClip = _subBassPopClip != null ? _subBassPopClip : BuildSubBassPopClip();
            _resolvedBoneSnapClip = _dryBoneSnapClip != null ? _dryBoneSnapClip : BuildDryBoneSnapClip();
            _resolvedWetBurstClip = _wetHydrostaticBurstClip != null ? _wetHydrostaticBurstClip : BuildWetFleshBurstClip();
            _resolvedStandardChimeClip = _standardReliefChimeClip != null ? _standardReliefChimeClip : BuildStandardReliefChimeClip();
            _resolvedCriticalChimeClip = _criticalReliefChimeClip != null ? _criticalReliefChimeClip : BuildCriticalReliefChimeClip();
            _resolvedFloorDropClip = _wetFloorDropClip != null ? _wetFloorDropClip : BuildWetFloorPlopClip();

            _initialized = true;
        }

        public void TriggerKillAudio(
            Vector3 worldPos,
            KillFeedbackType feedbackType,
            float reliefChimePitch,
            float caliberEnergy,
            bool isLocalKiller,
            bool scheduleFloorDrops = true)
        {
            EnsureInitialized();

            bool isCrit = feedbackType == KillFeedbackType.CriticalHeadKill ||
                          feedbackType == KillFeedbackType.ExplosiveOverkill;
            float safeEnergy = (!float.IsNaN(caliberEnergy) && !float.IsInfinity(caliberEnergy) && caliberEnergy > 0f)
                ? caliberEnergy
                : 40f;
            float baseScale = isCrit ? 0.86f : (feedbackType == KillFeedbackType.LimbSeverKill ? 0.72f : 0.62f);
            float vol = Mathf.Clamp(baseScale + 0.0018f * safeEnergy, 0.55f, 1.0f);

            // Layer 1 (+0ms): Sub-Bass Pressure Pop (55-110 Hz)
            PlaySpatial(_resolvedSubBassClip, worldPos, vol * 0.92f, 0.95f + (NextSeed() % 9u) * 0.01f);
            if (isLocalKiller)
                PlayLocal(_resolvedSubBassClip, vol * 0.38f, 1.0f);

            // Layer 2 (+0ms): Crisp Dry Cranial / Bone Snap
            float boneVol = isCrit ? vol * 0.90f : vol * 0.70f;
            PlaySpatial(_resolvedBoneSnapClip, worldPos, boneVol, 0.94f + (NextSeed() % 13u) * 0.01f);
            if (isLocalKiller)
                PlayLocal(_resolvedBoneSnapClip, boneVol * 0.42f, 1.0f);

            // Layer 3 (+16ms): Wet Hydrostatic Flesh Burst
            ScheduleLayer(
                PendingLayerKind.WetBurst,
                Bo6KillFeelDomain.WetBurstDelaySec,
                worldPos,
                vol * 0.85f,
                0.95f + (NextSeed() % 11u) * 0.01f,
                isLocalKiller,
                isCrit);

            // Layer 4 (+20ms): Signature BO6 Tension-Release Kill-Confirm Chime (strictly 2D on local killer)
            if (isLocalKiller)
            {
                float clampedPitch = Mathf.Clamp(
                    float.IsNaN(reliefChimePitch) || float.IsInfinity(reliefChimePitch)
                        ? KillComboState.StandardBasePitch
                        : reliefChimePitch,
                    KillComboState.MinReliefChimePitch,
                    KillComboState.MaxReliefChimePitch);

                ScheduleLayer(
                    PendingLayerKind.ReliefChime,
                    Bo6KillFeelDomain.ReliefChimeDelaySec,
                    worldPos,
                    isCrit ? 0.78f : 0.62f,
                    clampedPitch,
                    isLocalKiller: true,
                    isCritical: isCrit);
            }

            // Layer 5 (+150..350ms): Spatialized wet gib floor-drop plops
            if (scheduleFloorDrops && !CoopGoreSettings.ReducedGoreEnabled && feedbackType != KillFeedbackType.StandardKill)
            {
                float delayA = Mathf.Lerp(Bo6KillFeelDomain.FloorDropMinDelaySec, 0.24f, (NextSeed() & 0xFFu) / 255.0f);
                float delayB = Mathf.Lerp(0.24f, Bo6KillFeelDomain.FloorDropMaxDelaySec, (NextSeed() & 0xFFu) / 255.0f);

                ScheduleLayer(PendingLayerKind.FloorDropPlop, delayA, worldPos, 0.42f, 0.92f, isLocalKiller: false, isCritical: false);
                ScheduleLayer(PendingLayerKind.FloorDropPlop, delayB, worldPos, 0.34f, 1.05f, isLocalKiller: false, isCritical: false);
            }

            TotalKillsTriggered++;
        }

        public bool TriggerFloorDropPlop(Vector3 worldPos, float volume = 0.42f)
        {
            EnsureInitialized();

            if ((_elapsedTime - _lastFloorDropTime) < MinFloorDropIntervalSec)
                return false;

            _lastFloorDropTime = _elapsedTime;
            float safeVol = Mathf.Clamp01(float.IsNaN(volume) || float.IsInfinity(volume) ? 0.42f : volume);
            PlaySpatial(_resolvedFloorDropClip, worldPos, safeVol, 0.90f + (NextSeed() % 21u) * 0.01f);
            TotalFloorDropsPlayed++;
            return true;
        }

        public void StepAudio(float dt)
        {
            _lastManualFrame = Time.frameCount;
            if (!_initialized)
                return;

            float clampedDt = Bo6KillFeelDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            _elapsedTime += clampedDt;

            for (int i = 0; i < PendingLayerCapacity; i++)
            {
                ref PendingAudioLayer entry = ref _pendingLayers[i];
                if (!entry.Active)
                    continue;

                entry.RemainingSec -= clampedDt;
                if (entry.RemainingSec <= 0f)
                {
                    entry.Active = false;
                    ExecutePendingLayer(in entry);
                }
            }
        }

        public void ClearPending()
        {
            for (int i = 0; i < PendingLayerCapacity; i++)
                _pendingLayers[i].Active = false;
        }

        public void ResetStatsForTesting()
        {
            ClearPending();
            TotalKillsTriggered = 0;
            TotalWetBurstsPlayed = 0;
            TotalReliefChimesPlayed = 0;
            TotalFloorDropsPlayed = 0;
            LastReliefChimePitch = 0f;
            LastReliefChimeWasCritical = false;
            LastReliefChimeWasLocal2D = false;
        }

        private void ScheduleLayer(
            PendingLayerKind kind,
            float delaySec,
            Vector3 worldPos,
            float volume,
            float pitch,
            bool isLocalKiller,
            bool isCritical)
        {
            for (int i = 0; i < PendingLayerCapacity; i++)
            {
                if (!_pendingLayers[i].Active)
                {
                    _pendingLayers[i] = new PendingAudioLayer
                    {
                        Active = true,
                        Kind = kind,
                        RemainingSec = delaySec,
                        WorldPos = worldPos,
                        Volume = volume,
                        Pitch = pitch,
                        IsLocalKiller = isLocalKiller,
                        IsCritical = isCritical
                    };
                    return;
                }
            }

            // Fallback immediate playback if all pending slots are saturated
            var fallback = new PendingAudioLayer
            {
                Active = true,
                Kind = kind,
                RemainingSec = 0f,
                WorldPos = worldPos,
                Volume = volume,
                Pitch = pitch,
                IsLocalKiller = isLocalKiller,
                IsCritical = isCritical
            };
            ExecutePendingLayer(in fallback);
        }

        private void ExecutePendingLayer(in PendingAudioLayer layer)
        {
            switch (layer.Kind)
            {
                case PendingLayerKind.WetBurst:
                    PlaySpatial(_resolvedWetBurstClip, layer.WorldPos, layer.Volume, layer.Pitch);
                    if (layer.IsLocalKiller)
                        PlayLocal(_resolvedWetBurstClip, layer.Volume * 0.35f, layer.Pitch);
                    TotalWetBurstsPlayed++;
                    break;

                case PendingLayerKind.ReliefChime:
                    if (!layer.IsLocalKiller)
                        return;
                    AudioClip chimeClip = layer.IsCritical ? _resolvedCriticalChimeClip : _resolvedStandardChimeClip;
                    PlayLocal(chimeClip, layer.Volume, layer.Pitch);
                    LastReliefChimePitch = layer.Pitch;
                    LastReliefChimeWasCritical = layer.IsCritical;
                    LastReliefChimeWasLocal2D = true;
                    TotalReliefChimesPlayed++;
                    break;

                case PendingLayerKind.FloorDropPlop:
                    TriggerFloorDropPlop(layer.WorldPos, layer.Volume);
                    break;
            }
        }

        private void PlaySpatial(AudioClip clip, Vector3 worldPos, float volume, float pitch)
        {
            if (clip == null)
                return;

            AudioSource src = _spatialSources[_nextSpatialIndex];
            _nextSpatialIndex = (_nextSpatialIndex + 1) % SpatialSourcePoolSize;
            if (src == null)
                return;

            src.transform.position = worldPos;
            src.pitch = pitch;
            src.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private void PlayLocal(AudioClip clip, float volume, float pitch)
        {
            if (clip == null)
                return;

            AudioSource src = _localSources[_nextLocalIndex];
            _nextLocalIndex = (_nextLocalIndex + 1) % LocalSourcePoolSize;
            if (src == null)
                return;

            src.pitch = pitch;
            src.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private uint NextSeed()
        {
            _rngSeed ^= _rngSeed << 13;
            _rngSeed ^= _rngSeed >> 17;
            _rngSeed ^= _rngSeed << 5;
            return _rngSeed;
        }

        private static AudioClip BuildSubBassPopClip()
        {
            const float dur = 0.14f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float freq = Mathf.Lerp(110f, 55f, t / dur);
                float env = Mathf.Exp(-t * 24f);
                data[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.94f, -1f, 1f);
            }
            return CreateProceduralClip("SGore04_SubBassPressurePop", data);
        }

        private static AudioClip BuildDryBoneSnapClip()
        {
            const float dur = 0.075f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xC8A411Au;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 72f) + 0.42f * Mathf.Exp(-Mathf.Abs(t - 0.014f) * 115f);
                float n = NextNoise(ref seed);
                float snap = Mathf.Sin(2f * Mathf.PI * 1780f * t) * 0.36f + n * 0.64f;
                data[i] = Mathf.Clamp(snap * env * 0.92f, -1f, 1f);
            }
            return CreateProceduralClip("SGore04_DryBoneSnap", data);
        }

        private static AudioClip BuildWetFleshBurstClip()
        {
            const float dur = 0.16f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xF1E5B79u;
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.25f);
                float env = Mathf.Exp(-t * 17f);
                data[i] = Mathf.Clamp((lp * 0.72f + (n - lp) * 0.28f) * env * 0.88f, -1f, 1f);
            }
            return CreateProceduralClip("SGore04_WetHydrostaticBurst", data);
        }

        private static AudioClip BuildStandardReliefChimeClip()
        {
            const float dur = 0.14f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 28f) * Mathf.Clamp01(t / 0.004f);
                float fundamental = Mathf.Sin(2f * Mathf.PI * 587.33f * t); // D5
                float fifth = Mathf.Sin(2f * Mathf.PI * 880.0f * t) * 0.45f; // A5
                data[i] = Mathf.Clamp((fundamental + fifth) * 0.45f * env, -1f, 1f);
            }
            return CreateProceduralClip("SGore04_StandardReliefChime", data);
        }

        private static AudioClip BuildCriticalReliefChimeClip()
        {
            const float dur = 0.19f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float attack = Mathf.Clamp01(t / 0.003f);
                float transientEnv = Mathf.Exp(-t * 95f);
                float bodyEnv = Mathf.Exp(-t * 20f) * attack;

                float tick = Mathf.Sin(2f * Mathf.PI * 1567.98f * t) * transientEnv * 0.35f;
                float chimeRoot = Mathf.Sin(2f * Mathf.PI * 783.99f * t);        // G5
                float chimeFifth = Mathf.Sin(2f * Mathf.PI * 1174.66f * t) * 0.55f; // D6
                float chimeOct = Mathf.Sin(2f * Mathf.PI * 1567.98f * t) * 0.30f;   // G6

                float sample = tick + (chimeRoot + chimeFifth + chimeOct) * 0.38f * bodyEnv;
                data[i] = Mathf.Clamp(sample, -1f, 1f);
            }
            return CreateProceduralClip("SGore04_CriticalReliefChime", data);
        }

        private static AudioClip BuildWetFloorPlopClip()
        {
            const float dur = 0.07f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x61B9109u;
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.20f);
                float env = Mathf.Exp(-t * 45f);
                float thud = Mathf.Sin(2f * Mathf.PI * 190f * t) * 0.45f;
                data[i] = Mathf.Clamp((thud + lp * 0.55f) * env * 0.80f, -1f, 1f);
            }
            return CreateProceduralClip("SGore04_WetFloorPlop", data);
        }

        private static AudioClip CreateProceduralClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        private static float NextNoise(ref uint seed)
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return ((seed & 0xFFFFu) / 32767.5f) - 1.0f;
        }

        private void CleanupProceduralClips()
        {
            if (_subBassPopClip == null) DestroyClip(ref _resolvedSubBassClip);
            if (_dryBoneSnapClip == null) DestroyClip(ref _resolvedBoneSnapClip);
            if (_wetHydrostaticBurstClip == null) DestroyClip(ref _resolvedWetBurstClip);
            if (_standardReliefChimeClip == null) DestroyClip(ref _resolvedStandardChimeClip);
            if (_criticalReliefChimeClip == null) DestroyClip(ref _resolvedCriticalChimeClip);
            if (_wetFloorDropClip == null) DestroyClip(ref _resolvedFloorDropClip);
        }

        private static void DestroyClip(ref AudioClip clip)
        {
            if (clip == null)
                return;
            if (Application.isPlaying)
                Destroy(clip);
            else
                DestroyImmediate(clip);
            clip = null;
        }
    }
}
