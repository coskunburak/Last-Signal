using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pre-warmed 68-voice 5-tier Priority Audio Director (S011).
    /// Guarantees Tier 1 ThreatCritical cues never drop under weapon saturation,
    /// enforces -6 dB ambience / -2 dB weapons ducking, and performs time-sliced
    /// low-pass occlusion with zero steady-state heap allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopPriorityAudioDirector : MonoBehaviour
    {
        public const int TotalVoiceCount = 68;
        public const int DedicatedCombatFeedbackVoiceCount = AudioBusPriorityConfig.CombatFeedbackDedicatedVoiceCount;
        public const int DedicatedCombatFeedbackStartSlot = 24;
        public const float SecondaryLayerScheduleDelaySeconds = 0.012f;
        public const float AccentLayerScheduleDelaySeconds = 0.018f;
        public const float MaxFrameDeltaForScheduledLayer = 0.05f;
        public const string MixerWeaponsPlayerVolumeParam = "WeaponsPlayerVolume";
        public const string MixerAmbienceFoleyVolumeParam = "AmbienceFoleyVolume";
        public const string MasterVolumePrefKey = "LastSignal.Audio.MasterVolume";
        public const string EffectsVolumePrefKey = "LastSignal.Audio.EffectsVolume";
        public const float ClearCutoffHz = 22000f;
        public const float OccludedCutoffHz = 3200f;
        public const float OcclusionIntervalSeconds = 0.1f;
        public const int OcclusionBatchSize = 4;
        public const int DefaultOcclusionMask = ~(1 << 2) & ~(1 << 8) & ~(1 << 9) & ~(1 << 29) & ~(1 << 30) & ~(1 << 31);
        public const float SpatialImpactMaxDistanceMeters = 18f;
        public const float CasingBounceMinIntervalSeconds = 0.090f;

        public static CoopPriorityAudioDirector Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        [SerializeField] private CoopAudioCatalogAsset _catalog;
        [SerializeField] private Transform _listenerTransform;

        private readonly AudioBusPriorityConfig _config = AudioBusPriorityConfig.CreateDefaultV4();
        private readonly PriorityVoiceBusAllocator _allocator;
        private readonly AudioSource[] _sources = new AudioSource[TotalVoiceCount];
        private readonly AudioLowPassFilter[] _filters = new AudioLowPassFilter[TotalVoiceCount];
        private readonly float[] _slotBaseVolumes = new float[TotalVoiceCount];
        private readonly bool[] _slotSpatial = new bool[TotalVoiceCount];
        private readonly float[] _slotCutoffTargets = new float[TotalVoiceCount];
        private readonly float[] _slotFadeRemaining = new float[TotalVoiceCount];
        private readonly float[] _slotFadeDuration = new float[TotalVoiceCount];
        private readonly RaycastHit[] _occlusionHits = new RaycastHit[8];

        private bool _initialized;
        private float _simTime;
        private float _nextOcclusionTime;
        private int _occlusionCursor;
        private uint _pitchSeed;
        private int _lastManualStepFrame = -1;
        private AudioSource _ambienceLoopSource;
        private float _ambienceLoopBaseVolume;

        private bool _killDuckActive;
        private float _killDuckElapsed;
        private float _killDuckHoldSeconds;
        private float _killDuckStartWeaponsDb;
        private float _killDuckStartAmbienceDb;
        private float _killDuckTargetWeaponsDb;
        private float _killDuckTargetAmbienceDb;
        private float _currentKillDuckWeaponsDb;
        private float _currentKillDuckAmbienceDb;
        private float _currentKillDuckWeaponsLinear = 1f;
        private float _currentKillDuckAmbienceLinear = 1f;
        private float _lastAppliedMixerWeaponsDb;
        private float _lastAppliedMixerAmbienceDb;
        private bool _hasAppliedMixerDuck;
        private bool _warnedMissingCatalogClips;
        private float _lastCasingBounceTime = -10f;
        private AudioClip _tacticalPingFallbackClip;

        public PriorityVoiceBusAllocator Allocator
        {
            get
            {
                EnsureInitialized();
                return _allocator;
            }
        }

        public CoopAudioCatalogAsset Catalog => _catalog;
        public Transform ListenerTransform => _listenerTransform;
        public float SimTime => _simTime;
        public int LastPlayedSlotIndex { get; private set; } = -1;
        public float LastPlayedPitch { get; private set; } = 1f;
        public int LastCombatPrimarySlotIndex { get; private set; } = -1;
        public int LastCombatSecondarySlotIndex { get; private set; } = -1;
        public int LastCombatAccentSlotIndex { get; private set; } = -1;
        public int TacticalPingCalloutsPlayedCount { get; private set; }
        public TacticalPingType LastTacticalPingType { get; private set; }
        public bool IsKillDuckingActive => _killDuckActive;
        public float CurrentKillDuckWeaponsDb => _currentKillDuckWeaponsDb;
        public float CurrentKillDuckAmbienceDb => _currentKillDuckAmbienceDb;
        public float CurrentEffectiveWeaponsDuckLinear => Mathf.Min(_allocator.CurrentWeaponsDuckLinear, _currentKillDuckWeaponsLinear);
        public float CurrentEffectiveAmbienceDuckLinear => Mathf.Min(_allocator.CurrentAmbienceDuckLinear, _currentKillDuckAmbienceLinear);
        public bool IsAmbienceLoopPlaying => _ambienceLoopSource != null && _ambienceLoopSource.isPlaying;
        public AudioSource AmbienceLoopSource => _ambienceLoopSource;

        public CoopPriorityAudioDirector()
        {
            _allocator = new PriorityVoiceBusAllocator(_config);
        }

        private void Awake()
        {
            Instance = this;
            EnsureInitialized();
            if (_listenerTransform == null && Camera.main != null)
                _listenerTransform = Camera.main.transform;
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;
            AudioSettings.OnAudioConfigurationChanged -= HandleAudioConfigurationChanged;
            AudioSettings.OnAudioConfigurationChanged += HandleAudioConfigurationChanged;
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= HandleAudioConfigurationChanged;
            if (_initialized)
                ResetAllVoices();
            if (Instance == this)
                Instance = null;
        }

        private void OnDestroy()
        {
            if (_initialized)
                ResetAllVoices();
            if (_tacticalPingFallbackClip != null)
            {
                if (Application.isPlaying)
                    Destroy(_tacticalPingFallbackClip);
                else
                    DestroyImmediate(_tacticalPingFallbackClip);
                _tacticalPingFallbackClip = null;
            }
            if (Instance == this)
                Instance = null;
        }

        public void Configure(CoopAudioCatalogAsset catalog, Transform listener)
        {
            EnsureInitialized();
            _catalog = catalog;
            if (listener != null)
                _listenerTransform = listener;
        }

        public AudioSource GetSlotSource(int slotIndex)
        {
            EnsureInitialized();
            if (slotIndex < 0 || slotIndex >= TotalVoiceCount)
                return null;
            return _sources[slotIndex];
        }

        public AudioLowPassFilter GetSlotLowPassFilter(int slotIndex)
        {
            EnsureInitialized();
            if (slotIndex < 0 || slotIndex >= TotalVoiceCount)
                return null;
            return _filters[slotIndex];
        }

        public bool PlayClip(
            AudioPriorityTier tier,
            AudioClip clip,
            Vector3 position,
            bool spatial,
            float baseVolume,
            float basePitch = 1f,
            float pitchVariation = AudioBusPriorityConfig.DefaultPitchVariation,
            float fallbackDurationSeconds = 0.35f,
            string cueKey = null)
        {
            if (clip == null)
                return false;

            EnsureInitialized();

            float safeBasePitch = (float.IsNaN(basePitch) || float.IsInfinity(basePitch) || basePitch <= 0f)
                ? 1f
                : basePitch;
            float pitchFactor = AudioBusPriorityConfig.ComputePitchFactor(++_pitchSeed, pitchVariation);
            float finalPitch = Mathf.Clamp(safeBasePitch * pitchFactor, 0.25f, 3.0f);

            float safeFallback = (float.IsNaN(fallbackDurationSeconds) || float.IsInfinity(fallbackDurationSeconds))
                ? 0.35f
                : Mathf.Max(0.01f, fallbackDurationSeconds);
            float baseLength = clip.length > 0.01f ? clip.length : safeFallback;
            float duration = baseLength / Mathf.Max(0.25f, finalPitch);

            if (!_allocator.TryAcquireVoice(tier, cueKey ?? string.Empty, _simTime, duration, out int slotIndex, out _))
                return false;

            AudioSource source = _sources[slotIndex];
            if (source.isPlaying)
                source.Stop();

            source.transform.position = position;
            source.clip = clip;
            source.loop = false;
            source.outputAudioMixerGroup = _catalog != null ? _catalog.GetGroupForTier(tier) : null;
            source.priority = _config.GetSpec(tier).UnityPriority;
            source.spatialBlend = spatial ? 1f : 0f;

            if (spatial)
            {
                source.rolloffMode = AudioRolloffMode.Logarithmic;
                if (tier == AudioPriorityTier.ThreatCritical)
                {
                    source.minDistance = AudioBusPriorityConfig.ThreatMinDistanceMeters;
                    source.maxDistance = AudioBusPriorityConfig.ThreatMaxDistanceMeters;
                }
                else
                {
                    source.minDistance = 1.5f;
                    source.maxDistance = 28f;
                }
            }

            source.pitch = finalPitch;

            float safeVol = (float.IsNaN(baseVolume) || float.IsInfinity(baseVolume))
                ? 0f
                : Mathf.Clamp01(baseVolume);

            _slotBaseVolumes[slotIndex] = safeVol;
            _slotSpatial[slotIndex] = spatial;
            _slotCutoffTargets[slotIndex] = ClearCutoffHz;
            _slotFadeRemaining[slotIndex] = 0f;
            _slotFadeDuration[slotIndex] = 0f;

            AudioLowPassFilter lpf = _filters[slotIndex];
            lpf.cutoffFrequency = ClearCutoffHz;
            lpf.enabled = false;

            ApplyDuckingToActiveVoices();

            source.Play();

            LastPlayedSlotIndex = slotIndex;
            LastPlayedPitch = finalPitch;
            return true;
        }

        /// <summary>
        /// Dispatches a layered non-spatial S032A combat feedback plan onto the 4 pre-warmed
        /// priority-16 CombatFeedback voices and triggers transient kill ducking when lethal.
        /// </summary>
        public bool PlayCombatFeedbackPlan(in HitAudioDispatchPlan plan, uint seed)
        {
            if (!plan.HasAnyAudio || _catalog == null)
                return false;

            if (AudioListener.pause || AudioListener.volume <= 0.0001f)
                return false;

            float prefGain = ResolveCombatFeedbackPreferencesGain();
            if (prefGain <= 0.0001f)
                return false;

            EnsureInitialized();
            WarnOnceIfPersistedCatalogMissingDedicatedClips();

            AudioClip primaryClip = ResolveCombatFeedbackClip(plan.PrimaryLayer, seed);
            AudioClip secondaryClip = ResolveCombatFeedbackClip(plan.SecondaryLayer, seed ^ 0x9E3779B9u);
            AudioClip accentClip = ResolveCombatFeedbackClip(plan.AccentLayer, seed ^ 0x85EBCA6Bu);

            int playableLayers = 0;
            if (primaryClip != null) playableLayers++;
            if (secondaryClip != null) playableLayers++;
            if (accentClip != null) playableLayers++;

            if (playableLayers == 0)
                return false;

            float layerHeadroomScale = playableLayers > 1 ? 1f / Mathf.Sqrt(playableLayers) : 1f;
            float safetyMaxLinear = AudioBusPriorityConfig.DbToLinearGain(AudioBusPriorityConfig.CombatFeedbackSafetyCeilingDb);
            bool allowScheduledDelay = Application.isPlaying && Time.deltaTime <= MaxFrameDeltaForScheduledLayer;

            LastCombatPrimarySlotIndex = -1;
            LastCombatSecondarySlotIndex = -1;
            LastCombatAccentSlotIndex = -1;
            TacticalPingCalloutsPlayedCount = 0;

            int primarySlot = -1;
            float primaryPitchPlayed = 1f;
            if (primaryClip != null)
            {
                float vol = Mathf.Clamp(
                    plan.PrimaryVolume * _catalog.GetCombatFeedbackLayerGain(plan.PrimaryLayer) * layerHeadroomScale * prefGain,
                    0f,
                    safetyMaxLinear);
                if (TryPlayDedicatedCombatFeedbackVoice(
                    primaryClip,
                    plan.PrimaryPitch,
                    vol,
                    scheduleDelaySeconds: 0f,
                    cueKey: "CombatPrimary",
                    out primarySlot,
                    out primaryPitchPlayed))
                {
                    LastCombatPrimarySlotIndex = primarySlot;
                }
            }

            int accentSlot = -1;
            float accentPitchPlayed = 1f;
            if (accentClip != null)
            {
                float accentDelay = (allowScheduledDelay && primarySlot >= 0) ? AccentLayerScheduleDelaySeconds : 0f;
                float vol = Mathf.Clamp(
                    plan.AccentVolume * _catalog.GetCombatFeedbackLayerGain(plan.AccentLayer) * layerHeadroomScale * prefGain,
                    0f,
                    safetyMaxLinear);
                if (TryPlayDedicatedCombatFeedbackVoice(
                    accentClip,
                    plan.AccentPitch,
                    vol,
                    accentDelay,
                    cueKey: "CombatAccent",
                    out accentSlot,
                    out accentPitchPlayed))
                {
                    LastCombatAccentSlotIndex = accentSlot;
                }
            }

            int secondarySlot = -1;
            float secondaryPitchPlayed = 1f;
            if (secondaryClip != null)
            {
                float secondaryDelay = (allowScheduledDelay && primarySlot >= 0) ? SecondaryLayerScheduleDelaySeconds : 0f;
                float vol = Mathf.Clamp(
                    plan.SecondaryVolume * _catalog.GetCombatFeedbackLayerGain(plan.SecondaryLayer) * layerHeadroomScale * prefGain,
                    0f,
                    safetyMaxLinear);
                if (TryPlayDedicatedCombatFeedbackVoice(
                    secondaryClip,
                    plan.SecondaryPitch,
                    vol,
                    secondaryDelay,
                    cueKey: "CombatSecondary",
                    out secondarySlot,
                    out secondaryPitchPlayed))
                {
                    LastCombatSecondarySlotIndex = secondarySlot;
                }
            }

            bool anyPlayed = primarySlot >= 0 || secondarySlot >= 0 || accentSlot >= 0;
            if (!anyPlayed)
                return false;

            if (secondarySlot >= 0)
            {
                LastPlayedSlotIndex = secondarySlot;
                LastPlayedPitch = secondaryPitchPlayed;
            }
            else if (primarySlot >= 0)
            {
                LastPlayedSlotIndex = primarySlot;
                LastPlayedPitch = primaryPitchPlayed;
            }
            else
            {
                LastPlayedSlotIndex = accentSlot;
                LastPlayedPitch = accentPitchPlayed;
            }

            if (plan.DuckWeaponsDb < 0f || plan.DuckAmbienceDb < 0f)
            {
                TriggerKillDucking(plan.DuckWeaponsDb, plan.DuckAmbienceDb, plan.DuckHoldSeconds);
            }

            ApplyDuckingToActiveVoices();
            return true;
        }

        private AudioClip ResolveCombatFeedbackClip(HitConfirmLayer layer, uint seed)
        {
            if (layer == HitConfirmLayer.None || _catalog == null)
                return null;

            AudioClip[] clips = _catalog.GetCombatFeedbackLayerClips(layer);
            return CoopAudioCatalogAsset.PickClip(clips, seed);
        }

        private bool TryPlayDedicatedCombatFeedbackVoice(
            AudioClip clip,
            float requestedPitch,
            float clampedVolume,
            float scheduleDelaySeconds,
            string cueKey,
            out int slotIndex,
            out float finalPitch)
        {
            finalPitch = (float.IsNaN(requestedPitch) || float.IsInfinity(requestedPitch) || requestedPitch <= 0f)
                ? 1f
                : Mathf.Clamp(requestedPitch, 0.25f, 3.0f);

            float safeDelay = Mathf.Max(0f, scheduleDelaySeconds);
            float baseLength = clip.length > 0.01f ? clip.length : 0.18f;
            float duration = (baseLength / finalPitch) + safeDelay;

            if (!_allocator.TryAcquireReservedVoice(
                AudioPriorityTier.CombatFeedback,
                DedicatedCombatFeedbackStartSlot,
                DedicatedCombatFeedbackVoiceCount,
                cueKey,
                _simTime,
                duration,
                out slotIndex,
                out _))
            {
                return false;
            }

            AudioSource source = _sources[slotIndex];
            if (source.isPlaying)
                source.Stop();

            source.transform.position = _listenerTransform != null ? _listenerTransform.position : transform.position;
            source.clip = clip;
            source.loop = false;
            source.outputAudioMixerGroup = _catalog.GetGroupForTier(AudioPriorityTier.CombatFeedback);
            source.priority = AudioBusPriorityConfig.CombatFeedbackDedicatedUnityPriority;
            source.spatialBlend = 0f;
            source.bypassEffects = false;
            source.bypassReverbZones = true;
            source.dopplerLevel = 0f;
            source.pitch = finalPitch;

            _slotBaseVolumes[slotIndex] = Mathf.Clamp01(clampedVolume);
            _slotSpatial[slotIndex] = false;
            _slotCutoffTargets[slotIndex] = ClearCutoffHz;
            source.volume = _slotBaseVolumes[slotIndex];

            AudioLowPassFilter lpf = _filters[slotIndex];
            lpf.cutoffFrequency = ClearCutoffHz;
            lpf.enabled = false;

            if (safeDelay > 0f && Application.isPlaying)
                source.PlayScheduled(AudioSettings.dspTime + safeDelay);
            else
                source.Play();

            return true;
        }

        private void TriggerKillDucking(float weaponsDb, float ambienceDb, float holdSeconds)
        {
            float targetWpn = Mathf.Clamp(weaponsDb, -24f, 0f);
            float targetAmb = Mathf.Clamp(ambienceDb, -24f, 0f);

            _killDuckStartWeaponsDb = _killDuckActive ? _currentKillDuckWeaponsDb : 0f;
            _killDuckStartAmbienceDb = _killDuckActive ? _currentKillDuckAmbienceDb : 0f;
            _killDuckTargetWeaponsDb = _killDuckActive ? Mathf.Min(_currentKillDuckWeaponsDb, targetWpn) : targetWpn;
            _killDuckTargetAmbienceDb = _killDuckActive ? Mathf.Min(_currentKillDuckAmbienceDb, targetAmb) : targetAmb;
            _killDuckHoldSeconds = Mathf.Max(0.01f, holdSeconds);
            _killDuckElapsed = 0f;
            _killDuckActive = true;
        }

        private void StepKillDuckingEnvelope(float dt)
        {
            if (!_killDuckActive)
                return;

            _killDuckElapsed += dt;
            float attack = AudioBusPriorityConfig.KillDuckAttackSeconds;
            float holdEnd = attack + _killDuckHoldSeconds;
            float releaseEnd = holdEnd + AudioBusPriorityConfig.KillDuckReleaseSeconds;

            if (_killDuckElapsed < attack && attack > 0f)
            {
                float t = Mathf.Clamp01(_killDuckElapsed / attack);
                _currentKillDuckWeaponsDb = Mathf.Lerp(_killDuckStartWeaponsDb, _killDuckTargetWeaponsDb, t);
                _currentKillDuckAmbienceDb = Mathf.Lerp(_killDuckStartAmbienceDb, _killDuckTargetAmbienceDb, t);
            }
            else if (_killDuckElapsed <= holdEnd)
            {
                _currentKillDuckWeaponsDb = _killDuckTargetWeaponsDb;
                _currentKillDuckAmbienceDb = _killDuckTargetAmbienceDb;
            }
            else if (_killDuckElapsed < releaseEnd && AudioBusPriorityConfig.KillDuckReleaseSeconds > 0f)
            {
                float t = Mathf.Clamp01((_killDuckElapsed - holdEnd) / AudioBusPriorityConfig.KillDuckReleaseSeconds);
                _currentKillDuckWeaponsDb = Mathf.Lerp(_killDuckTargetWeaponsDb, 0f, t);
                _currentKillDuckAmbienceDb = Mathf.Lerp(_killDuckTargetAmbienceDb, 0f, t);
            }
            else
            {
                _killDuckActive = false;
                _killDuckElapsed = 0f;
                _killDuckHoldSeconds = 0f;
                _killDuckStartWeaponsDb = 0f;
                _killDuckStartAmbienceDb = 0f;
                _killDuckTargetWeaponsDb = 0f;
                _killDuckTargetAmbienceDb = 0f;
                _currentKillDuckWeaponsDb = 0f;
                _currentKillDuckAmbienceDb = 0f;
                _currentKillDuckWeaponsLinear = 1f;
                _currentKillDuckAmbienceLinear = 1f;
                SyncMixerKillDuckParameters(0f, 0f);
                return;
            }

            _currentKillDuckWeaponsLinear = AudioBusPriorityConfig.DbToLinearGain(_currentKillDuckWeaponsDb);
            _currentKillDuckAmbienceLinear = AudioBusPriorityConfig.DbToLinearGain(_currentKillDuckAmbienceDb);
            SyncMixerKillDuckParameters(_currentKillDuckWeaponsDb, _currentKillDuckAmbienceDb);
        }

        private void SyncMixerKillDuckParameters(float weaponsDuckDb, float ambienceDuckDb)
        {
            if (_catalog == null || _catalog.MasterMixer == null)
                return;

            float wpnDb = Mathf.Clamp(weaponsDuckDb, -80f, 0f);
            float ambDb = Mathf.Clamp(ambienceDuckDb, -80f, 0f);
            if (_hasAppliedMixerDuck &&
                Mathf.Abs(_lastAppliedMixerWeaponsDb - wpnDb) < 0.01f &&
                Mathf.Abs(_lastAppliedMixerAmbienceDb - ambDb) < 0.01f)
            {
                return;
            }

            _catalog.MasterMixer.SetFloat(MixerWeaponsPlayerVolumeParam, wpnDb);
            _catalog.MasterMixer.SetFloat(MixerAmbienceFoleyVolumeParam, ambDb);
            _lastAppliedMixerWeaponsDb = wpnDb;
            _lastAppliedMixerAmbienceDb = ambDb;
            _hasAppliedMixerDuck = true;
        }

        private static float ResolveCombatFeedbackPreferencesGain()
        {
            float master = PlayerPrefs.HasKey(MasterVolumePrefKey)
                ? Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePrefKey, 1f))
                : 1f;
            float effects = PlayerPrefs.HasKey(EffectsVolumePrefKey)
                ? Mathf.Clamp01(PlayerPrefs.GetFloat(EffectsVolumePrefKey, 1f))
                : 1f;
            return master * effects;
        }

        private void WarnOnceIfPersistedCatalogMissingDedicatedClips()
        {
#if UNITY_EDITOR
            if (_warnedMissingCatalogClips || _catalog == null)
                return;

            string assetPath = UnityEditor.AssetDatabase.GetAssetPath(_catalog);
            if (string.IsNullOrEmpty(assetPath))
                return;

            if (!_catalog.HasAssignedDedicatedClips(HitConfirmLayer.KillChirpStandard) ||
                !_catalog.HasAssignedDedicatedClips(HitConfirmLayer.KillChirpHeadshot))
            {
                _warnedMissingCatalogClips = true;
                Debug.LogWarning("[S032A] CoopAudioCatalogAsset is missing dedicated KillChirpStandardClips or KillChirpHeadshotClips; using fallback HitKillClips.");
            }
#endif
        }

        public bool PlayClipAtPoint(
            AudioPriorityTier tier,
            AudioClip clip,
            Vector3 position,
            float baseVolume = 1f,
            float basePitch = 1f,
            float pitchVariation = AudioBusPriorityConfig.DefaultPitchVariation,
            float fallbackDurationSeconds = 0.35f,
            string cueKey = null)
        {
            if (clip == null)
                return false;

            return PlayClip(tier, clip, position, spatial: true, baseVolume, basePitch, pitchVariation, fallbackDurationSeconds, cueKey);
        }

        public void StartAmbienceLoop()
        {
            EnsureInitialized();
            if (_ambienceLoopSource == null || _catalog == null)
                return;

            AudioClip loopClip = CoopAudioCatalogAsset.PickClip(_catalog.NightAmbienceLoops, ++_pitchSeed);
            if (loopClip == null)
                return;

            _ambienceLoopBaseVolume = 0.25f;
            _ambienceLoopSource.clip = loopClip;
            _ambienceLoopSource.outputAudioMixerGroup = _catalog.AmbienceFoleyGroup;
            _ambienceLoopSource.priority = _config.GetSpec(AudioPriorityTier.AmbienceFoley).UnityPriority;
            _ambienceLoopSource.loop = true;
            _ambienceLoopSource.spatialBlend = 0f;
            _ambienceLoopSource.volume = Mathf.Clamp01(_ambienceLoopBaseVolume * _allocator.CurrentAmbienceDuckLinear);
            if (!_ambienceLoopSource.isPlaying)
                _ambienceLoopSource.Play();
        }

        public void StopAmbienceLoop()
        {
            if (_ambienceLoopSource == null)
                return;

            if (_ambienceLoopSource.isPlaying)
                _ambienceLoopSource.Stop();
            _ambienceLoopSource.clip = null;
            _ambienceLoopSource.volume = 0f;
            _ambienceLoopBaseVolume = 0f;
        }

        public bool PlayThreatCue(AudioClip[] clips, Vector3 position)
        {
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            return PlayClip(
                AudioPriorityTier.ThreatCritical,
                clip,
                position,
                spatial: true,
                baseVolume: 0.95f,
                basePitch: 1f,
                pitchVariation: AudioBusPriorityConfig.DefaultPitchVariation,
                fallbackDurationSeconds: 0.65f,
                cueKey: "ThreatCue");
        }

        public bool PlayThreatCueTracked(AudioClip[] clips, Vector3 position, out int slotIndex)
        {
            bool played = PlayThreatCue(clips, position);
            slotIndex = played ? LastPlayedSlotIndex : -1;
            return played;
        }

        public void StopVoiceSlot(int slotIndex)
        {
            if (!_initialized || slotIndex < 0 || slotIndex >= TotalVoiceCount)
                return;

            AudioSource source = _sources[slotIndex];
            if (source != null)
            {
                if (source.isPlaying)
                    source.Stop();
                source.clip = null;
                source.volume = 0f;
            }

            _slotBaseVolumes[slotIndex] = 0f;
            _slotSpatial[slotIndex] = false;
            _slotCutoffTargets[slotIndex] = ClearCutoffHz;
            _slotFadeRemaining[slotIndex] = 0f;
            _slotFadeDuration[slotIndex] = 0f;

            AudioLowPassFilter lpf = _filters[slotIndex];
            if (lpf != null)
            {
                lpf.cutoffFrequency = ClearCutoffHz;
                lpf.enabled = false;
            }

            _allocator.ReleaseSlot(slotIndex);
            ApplyDuckingToActiveVoices();
        }

        public int PlayLocalSlideClip(
            AudioClip clip,
            float baseVolume,
            float pitchVariation = 0.05f,
            string cueKey = "SlideFoley")
        {
            if (clip == null)
                return -1;

            bool played = PlayClip(
                AudioPriorityTier.AmbienceFoley,
                clip,
                _listenerTransform != null ? _listenerTransform.position : transform.position,
                spatial: false,
                baseVolume: baseVolume,
                basePitch: 1.0f,
                pitchVariation: pitchVariation,
                fallbackDurationSeconds: 0.70f,
                cueKey: cueKey);

            return played ? LastPlayedSlotIndex : -1;
        }

        public void FadeOutVoiceSlot(int slotIndex, float fadeDurationSeconds = 0.06f)
        {
            if (!_initialized || slotIndex < 0 || slotIndex >= TotalVoiceCount)
                return;

            if (!_allocator.IsSlotActive(slotIndex))
                return;

            if (float.IsNaN(fadeDurationSeconds) || float.IsInfinity(fadeDurationSeconds) || fadeDurationSeconds <= 0.001f)
            {
                StopVoiceSlot(slotIndex);
                return;
            }

            _slotFadeDuration[slotIndex] = fadeDurationSeconds;
            _slotFadeRemaining[slotIndex] = fadeDurationSeconds;
        }

        public bool PlayZombieAudio(AudioClip[] clips, Vector3 position, AudioPriorityTier tier = AudioPriorityTier.AmbienceFoley)
        {
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            return PlayClip(
                tier,
                clip,
                position,
                spatial: true,
                baseVolume: 0.72f,
                basePitch: 1f,
                pitchVariation: AudioBusPriorityConfig.DefaultPitchVariation,
                fallbackDurationSeconds: 0.45f,
                cueKey: "ZombieAudio");
        }

        public bool PlaySpatialFleshImpact(Vector3 worldPos, HitZoneKind hitZone, bool isLethal)
        {
            if (_catalog == null)
                return false;

            bool boneHit = hitZone == HitZoneKind.Head || hitZone == HitZoneKind.BossNodule || hitZone == HitZoneKind.ArmorVest;
            AudioClip[] clips = boneHit && _catalog.SpatialBoneCrackClips != null && _catalog.SpatialBoneCrackClips.Length > 0
                ? _catalog.SpatialBoneCrackClips
                : (_catalog.SpatialFleshImpactClips != null && _catalog.SpatialFleshImpactClips.Length > 0
                    ? _catalog.SpatialFleshImpactClips
                    : _catalog.HitBodyClips);

            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            bool played = PlayClip(
                AudioPriorityTier.AmbienceFoley,
                clip,
                worldPos,
                spatial: true,
                baseVolume: isLethal ? 0.85f : 0.72f,
                basePitch: 1.0f,
                pitchVariation: 0.06f,
                fallbackDurationSeconds: 0.22f,
                cueKey: "SpatialFleshImpact");

            if (played && LastPlayedSlotIndex >= 0 && LastPlayedSlotIndex < TotalVoiceCount && _sources[LastPlayedSlotIndex] != null)
                _sources[LastPlayedSlotIndex].maxDistance = SpatialImpactMaxDistanceMeters;

            return played;
        }

        public bool PlaySpatialHeadPopImpact(Vector3 worldPos)
        {
            if (_catalog == null)
                return false;

            AudioClip[] clips = (_catalog.SpatialSkullPopClips != null && _catalog.SpatialSkullPopClips.Length > 0)
                ? _catalog.SpatialSkullPopClips
                : ((_catalog.SpatialBoneCrackClips != null && _catalog.SpatialBoneCrackClips.Length > 0)
                    ? _catalog.SpatialBoneCrackClips
                    : ((_catalog.KillChirpHeadshotClips != null && _catalog.KillChirpHeadshotClips.Length > 0)
                        ? _catalog.KillChirpHeadshotClips
                        : _catalog.HitKillClips));

            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            bool played = PlayClip(
                AudioPriorityTier.AmbienceFoley,
                clip,
                worldPos,
                spatial: true,
                baseVolume: 0.92f,
                basePitch: 0.98f,
                pitchVariation: 0.04f,
                fallbackDurationSeconds: 0.30f,
                cueKey: "SpatialSkullPop");

            if (played && LastPlayedSlotIndex >= 0 && LastPlayedSlotIndex < TotalVoiceCount && _sources[LastPlayedSlotIndex] != null)
                _sources[LastPlayedSlotIndex].maxDistance = SpatialImpactMaxDistanceMeters;

            return played;
        }

        public bool PlayCasingBounce(Vector3 worldPos, float currentTimeSeconds = -1f)
        {
            if (_catalog == null)
                return false;

            float now = currentTimeSeconds >= 0f ? currentTimeSeconds : _simTime;
            if (now - _lastCasingBounceTime < CasingBounceMinIntervalSeconds)
                return false;

            AudioClip[] clips = (_catalog.CasingBounceClips != null && _catalog.CasingBounceClips.Length > 0)
                ? _catalog.CasingBounceClips
                : _catalog.MetalFootstepClips;

            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            _lastCasingBounceTime = now;
            return PlayClip(
                AudioPriorityTier.AmbienceFoley,
                clip,
                worldPos,
                spatial: true,
                baseVolume: 0.22f,
                basePitch: 1.0f,
                pitchVariation: 0.08f,
                fallbackDurationSeconds: 0.16f,
                cueKey: "CasingBounce");
        }

        public bool PlayStationCue(AudioClip[] clips, Vector3 position)
        {
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            return PlayClip(
                AudioPriorityTier.StationsVo,
                clip,
                position,
                spatial: true,
                baseVolume: 0.85f,
                basePitch: 1f,
                pitchVariation: AudioBusPriorityConfig.DefaultPitchVariation,
                fallbackDurationSeconds: 0.40f,
                cueKey: "StationCue");
        }

        public bool PlayBarricadeSlideSwoosh(Vector3 position, int plankIndex)
        {
            if (_catalog == null)
                return false;

            AudioClip[] slideClips = (_catalog.BarricadeSlideClips != null && _catalog.BarricadeSlideClips.Length > 0)
                ? _catalog.BarricadeSlideClips
                : _catalog.BarricadeRepairClips;

            AudioClip clip = CoopAudioCatalogAsset.PickClip(slideClips, ++_pitchSeed);
            if (clip == null)
                return false;

            bool hasDedicatedSlide = _catalog.BarricadeSlideClips != null && _catalog.BarricadeSlideClips.Length > 0;
            return PlayClip(
                AudioPriorityTier.AmbienceFoley,
                clip,
                position,
                spatial: true,
                baseVolume: hasDedicatedSlide ? 0.50f : 0.32f,
                basePitch: hasDedicatedSlide ? (0.98f + plankIndex * 0.02f) : 1.28f,
                pitchVariation: 0.05f,
                fallbackDurationSeconds: 0.20f,
                cueKey: "BarricadeSlide");
        }

        public bool PlayBarricadePlankSlam(Vector3 position, int newPlankCount, int maxPlanks, bool isFinalSeal)
        {
            if (_catalog == null)
                return false;

            float slamPitch = BarricadeFeelDomain.ComputeRepairSlamPitch(newPlankCount, maxPlanks, ++_pitchSeed);
            bool playedAny = false;

            AudioClip[] slamClips = (_catalog.BarricadeSlamClips != null && _catalog.BarricadeSlamClips.Length > 0)
                ? _catalog.BarricadeSlamClips
                : _catalog.BarricadeRepairClips;
            AudioClip slamClip = CoopAudioCatalogAsset.PickClip(slamClips, ++_pitchSeed);
            if (slamClip != null)
            {
                playedAny |= PlayClip(
                    AudioPriorityTier.StationsVo,
                    slamClip,
                    position,
                    spatial: true,
                    baseVolume: isFinalSeal ? 0.96f : 0.88f,
                    basePitch: slamPitch,
                    pitchVariation: 0.025f,
                    fallbackDurationSeconds: 0.36f,
                    cueKey: "BarricadeSlam");
            }

            AudioClip[] nailClips = (_catalog.BarricadeNailClackClips != null && _catalog.BarricadeNailClackClips.Length > 0)
                ? _catalog.BarricadeNailClackClips
                : (_catalog.DoorUnlockClips != null && _catalog.DoorUnlockClips.Length > 0 ? _catalog.DoorUnlockClips : _catalog.StationPurchaseClips);
            AudioClip nailClip = CoopAudioCatalogAsset.PickClip(nailClips, ++_pitchSeed);
            if (nailClip != null)
            {
                playedAny |= PlayClip(
                    AudioPriorityTier.StationsVo,
                    nailClip,
                    position,
                    spatial: true,
                    baseVolume: 0.44f,
                    basePitch: 1.12f + 0.02f * Mathf.Clamp(newPlankCount, 1, 6),
                    pitchVariation: 0.04f,
                    fallbackDurationSeconds: 0.20f,
                    cueKey: "BarricadeNail");
            }

            if (isFinalSeal && slamClip != null)
            {
                playedAny |= PlayClip(
                    AudioPriorityTier.StationsVo,
                    slamClip,
                    position,
                    spatial: true,
                    baseVolume: 0.62f,
                    basePitch: 0.78f,
                    pitchVariation: 0.02f,
                    fallbackDurationSeconds: 0.42f,
                    cueKey: "BarricadeSeal");
            }

            return playedAny;
        }

        public bool PlayNoiseDecoyPinPull(Vector3 worldPos)
        {
            if (_catalog == null)
                return false;

            AudioClip[] clips = (_catalog.NoiseDecoyPinPullClips != null && _catalog.NoiseDecoyPinPullClips.Length > 0)
                ? _catalog.NoiseDecoyPinPullClips
                : _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            return PlayClip(
                AudioPriorityTier.CombatFeedback,
                clip,
                worldPos,
                spatial: true,
                baseVolume: 0.80f,
                basePitch: 1.0f,
                pitchVariation: 0.03f,
                fallbackDurationSeconds: 0.25f,
                cueKey: "NoiseDecoyPinPull");
        }

        public bool PlayNoiseDecoyImpact(Vector3 worldPos)
        {
            if (_catalog == null)
                return false;

            AudioClip[] clips = (_catalog.NoiseDecoyImpactClips != null && _catalog.NoiseDecoyImpactClips.Length > 0)
                ? _catalog.NoiseDecoyImpactClips
                : _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            return PlayClip(
                AudioPriorityTier.WeaponsPlayer,
                clip,
                worldPos,
                spatial: true,
                baseVolume: 0.78f,
                basePitch: 1.05f,
                pitchVariation: 0.06f,
                fallbackDurationSeconds: 0.25f,
                cueKey: "NoiseDecoyImpact");
        }

        public bool PlayNoiseDecoyBeep(Vector3 worldPos, bool accelerated)
        {
            if (_catalog == null)
                return false;

            AudioClip[] clips = (_catalog.NoiseDecoyBeepClips != null && _catalog.NoiseDecoyBeepClips.Length > 0)
                ? _catalog.NoiseDecoyBeepClips
                : _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            return PlayClip(
                AudioPriorityTier.CombatFeedback,
                clip,
                worldPos,
                spatial: true,
                baseVolume: 0.88f,
                basePitch: accelerated ? 1.38f : 1.0f,
                pitchVariation: 0f,
                fallbackDurationSeconds: 0.20f,
                cueKey: "NoiseDecoyBeep");
        }

        public bool PlayNoiseDecoyDetonation(Vector3 worldPos)
        {
            if (_catalog == null)
                return false;

            AudioClip[] clips = _catalog.NoiseDecoyDetonationClips;
            if ((clips == null || clips.Length == 0) && _catalog.Weapons != null && _catalog.Weapons.Length > 0)
                clips = _catalog.Weapons[0].FirePunchClips;
            if (clips == null || clips.Length == 0)
                clips = _catalog.HitKillClips;
            if (clips == null || clips.Length == 0)
                clips = _catalog.StationPurchaseClips;

            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            return PlayClip(
                AudioPriorityTier.ThreatCritical,
                clip,
                worldPos,
                spatial: true,
                baseVolume: 1.0f,
                basePitch: 0.95f,
                pitchVariation: 0.04f,
                fallbackDurationSeconds: 0.85f,
                cueKey: "NoiseDecoyDetonation");
        }

        public bool PlayUiDeniedCue()
        {
            if (_catalog == null)
                return false;

            AudioClip[] clips = (_catalog.StationPurchaseClips != null && _catalog.StationPurchaseClips.Length > 0)
                ? _catalog.StationPurchaseClips
                : _catalog.HitArmorClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            if (clip == null)
                return false;

            Vector3 pos = _listenerTransform != null ? _listenerTransform.position : transform.position;
            return PlayClip(
                AudioPriorityTier.StationsVo,
                clip,
                pos,
                spatial: false,
                baseVolume: 0.45f,
                basePitch: 0.62f,
                pitchVariation: 0.02f,
                fallbackDurationSeconds: 0.15f,
                cueKey: "UiDenied");
        }

        public bool PlayPerkDrink(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.PerkDrinkClips != null && _catalog.PerkDrinkClips.Length > 0)
                ? _catalog.PerkDrinkClips
                : _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.StationsVo, clip, position, spatial: false, 0.85f, 1.0f, 0.03f, 0.6f, "PerkDrink");
        }

        public bool PlayOverclockUpgrade(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.OverclockUpgradeClips != null && _catalog.OverclockUpgradeClips.Length > 0)
                ? _catalog.OverclockUpgradeClips
                : _catalog.PowerGridOnlineClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.StationsVo, clip, position, spatial: false, 0.90f, 1.05f, 0.03f, 0.7f, "OverclockUpgrade");
        }

        public bool PlayAmmoModProc(AmmoModType mod, Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips;
            switch (mod)
            {
                case AmmoModType.Incendiary: clips = _catalog.AmmoModIncendiaryClips; break;
                case AmmoModType.CryoSlow: clips = _catalog.AmmoModCryoClips; break;
                case AmmoModType.ArcChain: clips = _catalog.AmmoModArcClips; break;
                case AmmoModType.ArmorShred: clips = _catalog.AmmoModArmorShredClips; break;
                default: clips = null; break;
            }
            if (clips == null || clips.Length == 0)
                clips = _catalog.HitArmorClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.CombatFeedback, clip, position, spatial: true, 0.78f, 1.0f, 0.05f, 0.35f, "AmmoModProc");
        }

        public bool PlayArmorBreak(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.ArmorBreakClips != null && _catalog.ArmorBreakClips.Length > 0)
                ? _catalog.ArmorBreakClips
                : _catalog.HitArmorClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.ThreatCritical, clip, position, spatial: false, 0.92f, 0.88f, 0.03f, 0.45f, "ArmorBreak");
        }

        public bool PlayArmorPlatePickup(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.ArmorPlatePickupClips != null && _catalog.ArmorPlatePickupClips.Length > 0)
                ? _catalog.ArmorPlatePickupClips
                : _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.CombatFeedback, clip, position, spatial: false, 0.75f, 1.05f, 0.03f, 0.3f, "ArmorPlate");
        }

        public bool PlayBandageApply(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.BandageApplyClips != null && _catalog.BandageApplyClips.Length > 0)
                ? _catalog.BandageApplyClips
                : _catalog.MeleeSwingClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.CombatFeedback, clip, position, spatial: false, 0.65f, 0.96f, 0.03f, 0.35f, "BandageApply");
        }

        public bool PlayBandageComplete(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.BandageCompleteClips != null && _catalog.BandageCompleteClips.Length > 0)
                ? _catalog.BandageCompleteClips
                : _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.CombatFeedback, clip, position, spatial: false, 0.80f, 1.10f, 0.03f, 0.35f, "BandageComplete");
        }

        public bool PlayMolotovShatter(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.MolotovShatterClips != null && _catalog.MolotovShatterClips.Length > 0)
                ? _catalog.MolotovShatterClips
                : _catalog.NoiseDecoyDetonationClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.WeaponsPlayer, clip, position, spatial: true, 0.90f, 1.0f, 0.05f, 0.55f, "MolotovShatter");
        }

        public bool PlayReviveComplete(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.ReviveCompleteClips != null && _catalog.ReviveCompleteClips.Length > 0)
                ? _catalog.ReviveCompleteClips
                : _catalog.BandageCompleteClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.ThreatCritical, clip, position, spatial: false, 0.90f, 1.0f, 0.02f, 0.45f, "ReviveComplete");
        }

        public bool PlaySupplyBoxCue(AudioClip[] clips, Vector3 position, float baseVolume = 0.88f, float basePitch = 1.0f, string cueKey = "SupplyBoxCue")
        {
            if (_catalog == null) return false;
            AudioClip[] effectiveClips = (clips != null && clips.Length > 0)
                ? clips
                : _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(effectiveClips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.StationsVo, clip, position, spatial: true, baseVolume, basePitch, 0.03f, 0.50f, cueKey);
        }

        public bool PlaySupplyBoxRoll(Vector3 position)
        {
            if (_catalog == null) return false;
            return PlaySupplyBoxCue(_catalog.SupplyBoxRollClips, position, 0.88f, 1.04f, "SupplyBoxRoll");
        }

        public bool PlaySupplyBoxClaim(Vector3 position)
        {
            if (_catalog == null) return false;
            return PlaySupplyBoxCue(_catalog.SupplyBoxClaimClips, position, 0.90f, 1.00f, "SupplyBoxClaim");
        }

        public bool PlaySupplyBoxRelocate(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.SupplyBoxRelocateClips != null && _catalog.SupplyBoxRelocateClips.Length > 0)
                ? _catalog.SupplyBoxRelocateClips
                : _catalog.PowerGridOnlineClips;
            return PlaySupplyBoxCue(clips, position, 0.95f, 0.95f, "SupplyBoxRelocate");
        }

        public bool PlayPowerUpAnnouncer(PowerUpType type, Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = _catalog.GetPowerUpClips(type);
            if (clips == null || clips.Length == 0)
                clips = _catalog.PowerGridOnlineClips;
            if (clips == null || clips.Length == 0)
                clips = _catalog.StationPurchaseClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.StationsVo, clip, position, spatial: false, 0.92f, 1.02f, 0.02f, 0.65f, "PowerUpAnnouncer");
        }

        public bool PlaySpRegisterTick(int streakStep)
        {
            if (_catalog == null) return false;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(_catalog.SpRegisterTickClips, ++_pitchSeed);
            if (clip == null)
                return false;

            float gain = (_catalog.SpTickGain > 0f && _catalog.SpTickGain <= 1f) ? _catalog.SpTickGain : 0.28f;
            float pitch = 1.0f + Mathf.Min(Mathf.Max(0, streakStep), 8) * 0.02f;
            Vector3 pos = _listenerTransform != null ? _listenerTransform.position : transform.position;
            return PlayClip(AudioPriorityTier.CombatFeedback, clip, pos, spatial: false, gain, pitch, 0.02f, 0.16f, "SpRegisterTick");
        }

        public bool PlayPowerUpStinger(PowerUpType type)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = _catalog.PowerUpBassStingerClips;
            if (clips == null || clips.Length == 0)
                clips = _catalog.GetPowerUpClips(type);
            if (clips == null || clips.Length == 0)
                clips = _catalog.PowerGridOnlineClips;

            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            Vector3 pos = _listenerTransform != null ? _listenerTransform.position : transform.position;
            bool played = clip != null && PlayClip(AudioPriorityTier.StationsVo, clip, pos, spatial: false, 0.88f, 1.0f, 0.02f, 0.75f, "PowerUpStinger");
            if (played)
                TriggerKillDucking(0f, -4.0f, 0.18f);

            if (type == PowerUpType.MaxAmmo)
                PlayMaxAmmoMagRackSnap();

            return played;
        }

        public bool PlayMaxAmmoMagRackSnap()
        {
            if (_catalog == null) return false;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(_catalog.MaxAmmoMagRackClips, ++_pitchSeed);
            if (clip == null)
                return false;

            Vector3 pos = _listenerTransform != null ? _listenerTransform.position : transform.position;
            return PlayClip(AudioPriorityTier.WeaponsPlayer, clip, pos, spatial: false, 0.72f, 1.02f, 0.03f, 0.35f, "MaxAmmoMagRack");
        }

        public bool PlayPowerUpExpiredTone()
        {
            if (_catalog == null) return false;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(_catalog.PowerUpExpiredClips, ++_pitchSeed);
            if (clip == null)
                return false;

            Vector3 pos = _listenerTransform != null ? _listenerTransform.position : transform.position;
            return PlayClip(AudioPriorityTier.StationsVo, clip, pos, spatial: false, 0.42f, 0.98f, 0.02f, 0.55f, "PowerUpExpired");
        }

        public bool PlayTrapActivation(Vector3 position)
        {
            if (_catalog == null) return false;
            AudioClip[] clips = (_catalog.ElectricTrapClips != null && _catalog.ElectricTrapClips.Length > 0)
                ? _catalog.ElectricTrapClips
                : _catalog.AmmoModArcClips;
            if (clips == null || clips.Length == 0)
                clips = _catalog.PowerGridOnlineClips;
            AudioClip clip = CoopAudioCatalogAsset.PickClip(clips, ++_pitchSeed);
            return clip != null && PlayClip(AudioPriorityTier.CombatFeedback, clip, position, spatial: true, 0.90f, 1.00f, 0.04f, 0.65f, "ElectricTrap");
        }

        public bool PlayTacticalPingCallout(TacticalPingType pingType, Vector3 worldPos, AudioClip overrideClip = null)
        {
            AudioClip clip = overrideClip;
            if (clip == null && _catalog != null)
            {
                AudioClip[] pool = null;
                switch (pingType)
                {
                    case TacticalPingType.NeedHelp:
                        pool = _catalog.TeammateDownedClips;
                        break;
                    case TacticalPingType.HighThreat:
                        pool = _catalog.HowlerScreamClips;
                        break;
                    case TacticalPingType.PowerRelay:
                        pool = _catalog.PowerGridOnlineClips;
                        break;
                    case TacticalPingType.NeedAmmo:
                        pool = _catalog.MaxAmmoMagRackClips;
                        break;
                    case TacticalPingType.Exfil:
                        pool = _catalog.NoiseDecoyBeepClips;
                        break;
                }

                if (pool == null || pool.Length == 0)
                    pool = _catalog.StationPurchaseClips;
                if (pool == null || pool.Length == 0)
                    pool = _catalog.HitBodyClips;

                clip = CoopAudioCatalogAsset.PickClip(pool, ++_pitchSeed);
            }

            if (clip == null)
                clip = GetOrCreateTacticalPingFallbackClip();

            Vector3 listenerPos = _listenerTransform != null ? _listenerTransform.position : worldPos;
            bool played = PlayClip(
                AudioPriorityTier.CombatFeedback,
                clip,
                listenerPos,
                spatial: false,
                baseVolume: 0.85f,
                basePitch: TacticalPingInputMath.GetCalloutPitch(pingType),
                pitchVariation: 0.01f,
                fallbackDurationSeconds: 0.25f,
                cueKey: TacticalPingInputMath.GetAudioCueKey(pingType));

            if (played)
            {
                TacticalPingCalloutsPlayedCount++;
                LastTacticalPingType = pingType;
            }

            return played;
        }

        private AudioClip GetOrCreateTacticalPingFallbackClip()
        {
            if (_tacticalPingFallbackClip != null)
                return _tacticalPingFallbackClip;

            const int sampleRate = 22050;
            const int sampleCount = 1764;
            var samples = new float[sampleCount];
            for (int i = 0; i < sampleCount; i++)
            {
                float env = 1f - ((float)i / sampleCount);
                samples[i] = Mathf.Sin(2f * Mathf.PI * 880f * i / sampleRate) * 0.25f * env;
            }

            _tacticalPingFallbackClip = AudioClip.Create("S035_PingChirp", sampleCount, 1, sampleRate, false);
            _tacticalPingFallbackClip.SetData(samples, 0);
            return _tacticalPingFallbackClip;
        }

        public void StepSimulation(float dt)
        {
            EnsureInitialized();
            _lastManualStepFrame = Time.frameCount;
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            AdvanceInternal(safeDt);
        }

        public void ResetAllVoices()
        {
            EnsureInitialized();
            _allocator.Reset();
            _simTime = 0f;
            _nextOcclusionTime = 0f;
            _occlusionCursor = 0;
            _lastCasingBounceTime = -10f;
            LastPlayedSlotIndex = -1;
            LastPlayedPitch = 1f;
            LastCombatPrimarySlotIndex = -1;
            LastCombatSecondarySlotIndex = -1;
            LastCombatAccentSlotIndex = -1;
            TacticalPingCalloutsPlayedCount = 0;

            _killDuckActive = false;
            _killDuckElapsed = 0f;
            _killDuckHoldSeconds = 0f;
            _killDuckStartWeaponsDb = 0f;
            _killDuckStartAmbienceDb = 0f;
            _killDuckTargetWeaponsDb = 0f;
            _killDuckTargetAmbienceDb = 0f;
            _currentKillDuckWeaponsDb = 0f;
            _currentKillDuckAmbienceDb = 0f;
            _currentKillDuckWeaponsLinear = 1f;
            _currentKillDuckAmbienceLinear = 1f;
            if (_hasAppliedMixerDuck)
                SyncMixerKillDuckParameters(0f, 0f);

            StopAmbienceLoop();

            for (int i = 0; i < TotalVoiceCount; i++)
            {
                AudioSource source = _sources[i];
                if (source != null)
                {
                    source.Stop();
                    source.clip = null;
                    source.volume = 0f;
                }

                _slotBaseVolumes[i] = 0f;
                _slotSpatial[i] = false;
                _slotCutoffTargets[i] = ClearCutoffHz;
                _slotFadeRemaining[i] = 0f;
                _slotFadeDuration[i] = 0f;

                if (_filters[i] != null)
                {
                    _filters[i].cutoffFrequency = ClearCutoffHz;
                    _filters[i].enabled = false;
                }
            }
        }

        private void LateUpdate()
        {
            if (!_initialized)
                return;

            if (_lastManualStepFrame == Time.frameCount)
                return;

            AdvanceInternal(Mathf.Min(Time.deltaTime, 0.1f));
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            for (int i = 0; i < TotalVoiceCount; i++)
            {
                var voiceGo = new GameObject("PriorityVoice");
                voiceGo.transform.SetParent(transform, false);

                var source = voiceGo.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.dopplerLevel = 0f;
                source.volume = 0f;

                if (i >= DedicatedCombatFeedbackStartSlot &&
                    i < DedicatedCombatFeedbackStartSlot + DedicatedCombatFeedbackVoiceCount)
                {
                    source.spatialBlend = 0f;
                    source.bypassEffects = false;
                    source.bypassReverbZones = true;
                    source.priority = AudioBusPriorityConfig.CombatFeedbackDedicatedUnityPriority;
                }

                var lpf = voiceGo.AddComponent<AudioLowPassFilter>();
                lpf.cutoffFrequency = ClearCutoffHz;
                lpf.enabled = false;

                _sources[i] = source;
                _filters[i] = lpf;
                _slotCutoffTargets[i] = ClearCutoffHz;
            }

            var ambGo = new GameObject("AmbienceLoop");
            ambGo.transform.SetParent(transform, false);
            _ambienceLoopSource = ambGo.AddComponent<AudioSource>();
            _ambienceLoopSource.playOnAwake = false;
            _ambienceLoopSource.loop = true;
            _ambienceLoopSource.spatialBlend = 0f;
            _ambienceLoopSource.dopplerLevel = 0f;
            _ambienceLoopSource.volume = 0f;

            _initialized = true;
        }

        private void AdvanceInternal(float dt)
        {
            _simTime += dt;
            _allocator.Tick(_simTime);
            StepKillDuckingEnvelope(dt);

            if (_simTime >= _nextOcclusionTime)
            {
                _nextOcclusionTime = _simTime + OcclusionIntervalSeconds;
                UpdateOcclusionSlice();
            }

            float ambDuck = CurrentEffectiveAmbienceDuckLinear;
            float wpnDuck = CurrentEffectiveWeaponsDuckLinear;
            float lpfBlend = dt > 0f ? 1f - Mathf.Exp(-dt * 12f) : 1f;

            if (_ambienceLoopSource != null && _ambienceLoopSource.isPlaying)
                _ambienceLoopSource.volume = Mathf.Clamp01(_ambienceLoopBaseVolume * ambDuck);

            for (int i = 0; i < TotalVoiceCount; i++)
            {
                AudioSource source = _sources[i];
                AudioLowPassFilter lpf = _filters[i];
                if (!_allocator.IsSlotActive(i))
                {
                    if (source.isPlaying)
                        source.Stop();
                    if (lpf.enabled)
                        lpf.enabled = false;
                    continue;
                }

                AudioPriorityTier tier = _allocator.GetSlotTier(i);
                float duck = tier == AudioPriorityTier.AmbienceFoley
                    ? ambDuck
                    : (tier == AudioPriorityTier.WeaponsPlayer ? wpnDuck : 1f);

                float fadeGain = 1f;
                if (_slotFadeDuration[i] > 0f)
                {
                    _slotFadeRemaining[i] -= dt;
                    if (_slotFadeRemaining[i] <= 0f)
                    {
                        StopVoiceSlot(i);
                        continue;
                    }
                    fadeGain = Mathf.Clamp01(_slotFadeRemaining[i] / _slotFadeDuration[i]);
                }

                source.volume = Mathf.Clamp01(_slotBaseVolumes[i] * duck * fadeGain);
                if (lpf.enabled)
                    lpf.cutoffFrequency = ClampNyquistCutoff(Mathf.Lerp(lpf.cutoffFrequency, _slotCutoffTargets[i], lpfBlend));
                else
                    lpf.cutoffFrequency = ClearCutoffHz;
            }
        }

        private void HandleAudioConfigurationChanged(bool deviceWasChanged)
        {
            if (!_initialized)
                return;

            for (int i = 0; i < TotalVoiceCount; i++)
            {
                AudioLowPassFilter lpf = _filters[i];
                if (lpf != null && lpf.enabled)
                {
                    _slotCutoffTargets[i] = ClampNyquistCutoff(_slotCutoffTargets[i]);
                    lpf.cutoffFrequency = ClampNyquistCutoff(lpf.cutoffFrequency);
                }
            }

            if (Application.isPlaying &&
                _ambienceLoopSource != null &&
                _ambienceLoopSource.clip != null &&
                _ambienceLoopBaseVolume > 0f &&
                !_ambienceLoopSource.isPlaying)
            {
                _ambienceLoopSource.volume = Mathf.Clamp01(_ambienceLoopBaseVolume * CurrentEffectiveAmbienceDuckLinear);
                _ambienceLoopSource.Play();
            }
        }

        private static float ClampNyquistCutoff(float requestedCutoffHz)
        {
            int sampleRate = AudioSettings.outputSampleRate;
            if (sampleRate <= 0)
                return requestedCutoffHz;

            float nyquistSafeMax = Mathf.Max(800f, sampleRate * 0.45f);
            return Mathf.Min(requestedCutoffHz, nyquistSafeMax);
        }

        private void ApplyDuckingToActiveVoices()
        {
            float ambDuck = CurrentEffectiveAmbienceDuckLinear;
            float wpnDuck = CurrentEffectiveWeaponsDuckLinear;

            if (_ambienceLoopSource != null && _ambienceLoopSource.isPlaying)
                _ambienceLoopSource.volume = Mathf.Clamp01(_ambienceLoopBaseVolume * ambDuck);

            for (int i = 0; i < TotalVoiceCount; i++)
            {
                if (!_allocator.IsSlotActive(i))
                    continue;

                AudioPriorityTier tier = _allocator.GetSlotTier(i);
                float duck = tier == AudioPriorityTier.AmbienceFoley
                    ? ambDuck
                    : (tier == AudioPriorityTier.WeaponsPlayer ? wpnDuck : 1f);

                _sources[i].volume = Mathf.Clamp01(_slotBaseVolumes[i] * duck);
            }
        }

        private void UpdateOcclusionSlice()
        {
            if (_listenerTransform == null)
                return;

            Vector3 listenerPos = _listenerTransform.position;
            Transform listenerRoot = _listenerTransform.root;

            int checkedActive3D = 0;
            for (int scanned = 0; scanned < TotalVoiceCount && checkedActive3D < OcclusionBatchSize; scanned++)
            {
                int idx = _occlusionCursor;
                _occlusionCursor = (_occlusionCursor + 1) % TotalVoiceCount;

                if (!_allocator.IsSlotActive(idx) || !_slotSpatial[idx])
                    continue;

                AudioPriorityTier tier = _allocator.GetSlotTier(idx);
                if (tier == AudioPriorityTier.WeaponsPlayer || tier == AudioPriorityTier.CombatFeedback)
                {
                    _slotCutoffTargets[idx] = ClearCutoffHz;
                    _filters[idx].enabled = false;
                    continue;
                }

                checkedActive3D++;

                Vector3 delta = _sources[idx].transform.position - listenerPos;
                float distSq = delta.sqrMagnitude;
                if (distSq <= 0.0001f)
                {
                    _slotCutoffTargets[idx] = ClearCutoffHz;
                    _filters[idx].enabled = false;
                    continue;
                }

                float dist = Mathf.Sqrt(distSq);
                int hitCount = Physics.RaycastNonAlloc(
                    listenerPos,
                    delta / dist,
                    _occlusionHits,
                    dist,
                    DefaultOcclusionMask,
                    QueryTriggerInteraction.Ignore);

                bool blocked = false;
                for (int h = 0; h < hitCount; h++)
                {
                    Collider hitCol = _occlusionHits[h].collider;
                    if (hitCol == null)
                        continue;

                    if (hitCol.transform.root == listenerRoot)
                        continue;

                    if (hitCol.TryGetComponent<CoopZombieHitbox>(out _))
                        continue;

                    if (hitCol.GetComponentInParent<CoopZombieAgent>() != null ||
                        hitCol.GetComponentInParent<CoopRemoteZombiePuppet>() != null)
                        continue;

                    blocked = true;
                    break;
                }

                _slotCutoffTargets[idx] = blocked ? ClampNyquistCutoff(OccludedCutoffHz) : ClearCutoffHz;
                _filters[idx].enabled = blocked;
            }
        }
    }
}
