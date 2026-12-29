using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-03 WP-04: 4-Layer KF2 Crunch Audio Synthesis controller.
    /// Pre-warms spatial &amp; local AudioSources + procedural AudioClips once at Awake(),
    /// firing Layer 1 (+0ms Sub-Bass Thump), Layer 2 (+0ms Dry Bone Crack),
    /// Layer 3 (+18ms Wet Organic Flesh Burst), and rate-limited Layer 4 (Wet Gib Floor Plop)
    /// with 0 B/frame steady-state GC. Preserved when Reduced Gore is enabled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopGoreCrunchAudioController : MonoBehaviour
    {
        public const int SpatialSourcePoolSize = 6;
        public const int LocalSourcePoolSize = 2;
        public const int PendingBurstCapacity = 16;
        private const int SampleRate = 22050;
        private const float MinFloorPlopIntervalSec = 0.06f;

        private struct PendingWetBurst
        {
            public bool Active;
            public float RemainingSec;
            public Vector3 WorldPos;
            public float Volume;
            public bool IsLocalShooter;
        }

        public static CoopGoreCrunchAudioController Instance { get; private set; }

        [Header("Optional Clip Overrides (Procedural Fallback if Unset)")]
        [SerializeField] private AudioClip _subBassThumpClip;
        [SerializeField] private AudioClip _dryBoneCrackClip;
        [SerializeField] private AudioClip _wetFleshBurstClip;
        [SerializeField] private AudioClip _wetFloorPlopClip;

        private readonly AudioSource[] _spatialSources = new AudioSource[SpatialSourcePoolSize];
        private readonly AudioSource[] _localSources = new AudioSource[LocalSourcePoolSize];
        private readonly PendingWetBurst[] _pendingBursts = new PendingWetBurst[PendingBurstCapacity];

        private AudioClip _resolvedSubBassClip;
        private AudioClip _resolvedBoneCrackClip;
        private AudioClip _resolvedWetBurstClip;
        private AudioClip _resolvedFloorPlopClip;
        private Transform _audioRoot;
        private bool _initialized;
        private int _nextSpatialIndex;
        private int _nextLocalIndex;
        private float _elapsedTime;
        private float _lastFloorPlopTime = -10f;
        private int _lastManualFrame = -1;
        private uint _pitchSeed = 0x7F4A7C15u;

        public bool IsInitialized => _initialized;
        public int TotalCrunchesTriggered { get; private set; }
        public int TotalWetBurstsPlayed { get; private set; }
        public int TotalFloorPlopsPlayed { get; private set; }
        public CrunchAudioSchedule LastSchedule { get; private set; }

        public static CoopGoreCrunchAudioController EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopGoreCrunchAudioController>();
            if (Instance == null)
            {
                var go = new GameObject("CoopGoreCrunchAudioController");
                Instance = go.AddComponent<CoopGoreCrunchAudioController>();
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

        private void OnDestroy()
        {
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

            var rootGo = new GameObject("GoreCrunchAudioPool");
            rootGo.transform.SetParent(transform, false);
            _audioRoot = rootGo.transform;

            for (int i = 0; i < SpatialSourcePoolSize; i++)
            {
                var go = new GameObject("SpatialCrunchSrc_" + i);
                go.transform.SetParent(_audioRoot, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1.0f;
                src.dopplerLevel = 0f;
                src.minDistance = 2.0f;
                src.maxDistance = 36.0f;
                _spatialSources[i] = src;
            }

            for (int i = 0; i < LocalSourcePoolSize; i++)
            {
                var go = new GameObject("LocalCrunchSrc_" + i);
                go.transform.SetParent(_audioRoot, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0.0f;
                src.dopplerLevel = 0f;
                _localSources[i] = src;
            }

            _resolvedSubBassClip = _subBassThumpClip != null ? _subBassThumpClip : BuildSubBassThumpClip();
            _resolvedBoneCrackClip = _dryBoneCrackClip != null ? _dryBoneCrackClip : BuildDryBoneCrackClip();
            _resolvedWetBurstClip = _wetFleshBurstClip != null ? _wetFleshBurstClip : BuildWetFleshBurstClip();
            _resolvedFloorPlopClip = _wetFloorPlopClip != null ? _wetFloorPlopClip : BuildWetFloorPlopClip();

            _initialized = true;
        }

        public CrunchAudioSchedule TriggerCrunch(
            Vector3 worldPos,
            bool isHeadPop,
            float caliberEnergy,
            bool isLocalShooter)
        {
            EnsureInitialized();

            CrunchAudioSchedule schedule = GoreAudioVfxDomain.ComputeCrunchSchedule(isHeadPop, caliberEnergy);
            LastSchedule = schedule;

            float vol = schedule.IntensityScale;
            PlaySpatial(_resolvedSubBassClip, worldPos, vol * 0.90f, 0.96f);
            PlaySpatial(_resolvedBoneCrackClip, worldPos, vol * 0.85f, 0.94f + (NextSeed() % 13u) * 0.01f);

            if (isLocalShooter)
            {
                PlayLocal(_resolvedSubBassClip, vol * 0.35f, 1.0f);
                PlayLocal(_resolvedBoneCrackClip, vol * 0.40f, 1.0f);
            }

            ScheduleWetBurst(worldPos, schedule.WetBurstDelaySec, vol * 0.82f, isLocalShooter);
            TotalCrunchesTriggered++;
            return schedule;
        }

        public bool TriggerWetFloorPlop(Vector3 worldPos, float volume = 0.42f)
        {
            EnsureInitialized();

            if ((_elapsedTime - _lastFloorPlopTime) < MinFloorPlopIntervalSec)
                return false;

            _lastFloorPlopTime = _elapsedTime;
            float safeVol = Mathf.Clamp01(float.IsNaN(volume) || float.IsInfinity(volume) ? 0.42f : volume);
            PlaySpatial(_resolvedFloorPlopClip, worldPos, safeVol, 0.90f + (NextSeed() % 21u) * 0.01f);
            TotalFloorPlopsPlayed++;
            return true;
        }

        public void StepAudio(float dt)
        {
            _lastManualFrame = Time.frameCount;
            if (!_initialized)
                return;

            float clampedDt = GoreAudioVfxDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            _elapsedTime += clampedDt;

            for (int i = 0; i < PendingBurstCapacity; i++)
            {
                ref PendingWetBurst entry = ref _pendingBursts[i];
                if (!entry.Active)
                    continue;

                entry.RemainingSec -= clampedDt;
                if (entry.RemainingSec <= 0f)
                {
                    entry.Active = false;
                    PlaySpatial(_resolvedWetBurstClip, entry.WorldPos, entry.Volume, 0.95f + (NextSeed() % 11u) * 0.01f);
                    if (entry.IsLocalShooter)
                        PlayLocal(_resolvedWetBurstClip, entry.Volume * 0.35f, 1.0f);
                    TotalWetBurstsPlayed++;
                }
            }
        }

        public void ClearPending()
        {
            for (int i = 0; i < PendingBurstCapacity; i++)
                _pendingBursts[i].Active = false;
        }

        private void ScheduleWetBurst(Vector3 worldPos, float delaySec, float volume, bool isLocalShooter)
        {
            for (int i = 0; i < PendingBurstCapacity; i++)
            {
                if (!_pendingBursts[i].Active)
                {
                    _pendingBursts[i] = new PendingWetBurst
                    {
                        Active = true,
                        RemainingSec = delaySec,
                        WorldPos = worldPos,
                        Volume = volume,
                        IsLocalShooter = isLocalShooter
                    };
                    return;
                }
            }

            // Fallback immediate playback if all 16 pending slots are saturated
            PlaySpatial(_resolvedWetBurstClip, worldPos, volume, 1.0f);
            TotalWetBurstsPlayed++;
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
            _pitchSeed ^= _pitchSeed << 13;
            _pitchSeed ^= _pitchSeed >> 17;
            _pitchSeed ^= _pitchSeed << 5;
            return _pitchSeed;
        }

        private static AudioClip BuildSubBassThumpClip()
        {
            const float dur = 0.14f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float freq = Mathf.Lerp(118f, 58f, t / dur);
                float env = Mathf.Exp(-t * 24f);
                data[i] = Mathf.Clamp(Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.92f, -1f, 1f);
            }
            return CreateProceduralClip("SGore03_SubBassThump", data);
        }

        private static AudioClip BuildDryBoneCrackClip()
        {
            const float dur = 0.08f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xB04E123u;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 68f) + 0.45f * Mathf.Exp(-Mathf.Abs(t - 0.015f) * 110f);
                float n = NextNoise(ref seed);
                float snap = Mathf.Sin(2f * Mathf.PI * 1650f * t) * 0.35f + n * 0.65f;
                data[i] = Mathf.Clamp(snap * env * 0.90f, -1f, 1f);
            }
            return CreateProceduralClip("SGore03_DryBoneCrack", data);
        }

        private static AudioClip BuildWetFleshBurstClip()
        {
            const float dur = 0.16f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xF1E5B7u;
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float n = NextNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.25f);
                float env = Mathf.Exp(-t * 18f);
                data[i] = Mathf.Clamp((lp * 0.72f + (n - lp) * 0.28f) * env * 0.88f, -1f, 1f);
            }
            return CreateProceduralClip("SGore03_WetFleshBurst", data);
        }

        private static AudioClip BuildWetFloorPlopClip()
        {
            const float dur = 0.07f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0x61B910u;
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
            return CreateProceduralClip("SGore03_WetFloorPlop", data);
        }

        private static AudioClip CreateProceduralClip(string name, float[] samples)
        {
            AudioClip clip = AudioClip.Create(name, samples.Length, 1, SampleRate, false);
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
            if (_subBassThumpClip == null) DestroyClip(ref _resolvedSubBassClip);
            if (_dryBoneCrackClip == null) DestroyClip(ref _resolvedBoneCrackClip);
            if (_wetFleshBurstClip == null) DestroyClip(ref _resolvedWetBurstClip);
            if (_wetFloorPlopClip == null) DestroyClip(ref _resolvedFloorPlopClip);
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
