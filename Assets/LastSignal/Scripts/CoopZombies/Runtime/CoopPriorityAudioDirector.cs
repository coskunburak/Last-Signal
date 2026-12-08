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
        public const float ClearCutoffHz = 22000f;
        public const float OccludedCutoffHz = 3200f;
        public const float OcclusionIntervalSeconds = 0.1f;
        public const int OcclusionBatchSize = 4;
        public const int DefaultOcclusionMask = ~(1 << 2) & ~(1 << 29);

        [SerializeField] private CoopAudioCatalogAsset _catalog;
        [SerializeField] private Transform _listenerTransform;

        private readonly AudioBusPriorityConfig _config = AudioBusPriorityConfig.CreateDefaultV4();
        private readonly PriorityVoiceBusAllocator _allocator;
        private readonly AudioSource[] _sources = new AudioSource[TotalVoiceCount];
        private readonly AudioLowPassFilter[] _filters = new AudioLowPassFilter[TotalVoiceCount];
        private readonly float[] _slotBaseVolumes = new float[TotalVoiceCount];
        private readonly bool[] _slotSpatial = new bool[TotalVoiceCount];
        private readonly float[] _slotCutoffTargets = new float[TotalVoiceCount];
        private readonly RaycastHit[] _occlusionHits = new RaycastHit[8];

        private bool _initialized;
        private float _simTime;
        private float _nextOcclusionTime;
        private int _occlusionCursor;
        private uint _pitchSeed;
        private int _lastManualStepFrame = -1;
        private AudioSource _ambienceLoopSource;
        private float _ambienceLoopBaseVolume;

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
        public int LastPlayedSlotIndex { get; private set; } = -1;
        public float LastPlayedPitch { get; private set; } = 1f;
        public bool IsAmbienceLoopPlaying => _ambienceLoopSource != null && _ambienceLoopSource.isPlaying;
        public AudioSource AmbienceLoopSource => _ambienceLoopSource;

        public CoopPriorityAudioDirector()
        {
            _allocator = new PriorityVoiceBusAllocator(_config);
        }

        private void Awake()
        {
            EnsureInitialized();
            if (_listenerTransform == null && Camera.main != null)
                _listenerTransform = Camera.main.transform;
        }

        private void OnDisable()
        {
            if (_initialized)
                ResetAllVoices();
        }

        private void OnDestroy()
        {
            if (_initialized)
                ResetAllVoices();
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

            AudioLowPassFilter lpf = _filters[slotIndex];
            lpf.cutoffFrequency = ClearCutoffHz;
            lpf.enabled = false;

            ApplyDuckingToActiveVoices();

            source.Play();

            LastPlayedSlotIndex = slotIndex;
            LastPlayedPitch = finalPitch;
            return true;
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

            AudioLowPassFilter lpf = _filters[slotIndex];
            if (lpf != null)
            {
                lpf.cutoffFrequency = ClearCutoffHz;
                lpf.enabled = false;
            }

            _allocator.ReleaseSlot(slotIndex);
            ApplyDuckingToActiveVoices();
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
            LastPlayedSlotIndex = -1;
            LastPlayedPitch = 1f;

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

            if (_simTime >= _nextOcclusionTime)
            {
                _nextOcclusionTime = _simTime + OcclusionIntervalSeconds;
                UpdateOcclusionSlice();
            }

            float ambDuck = _allocator.CurrentAmbienceDuckLinear;
            float wpnDuck = _allocator.CurrentWeaponsDuckLinear;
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

                source.volume = Mathf.Clamp01(_slotBaseVolumes[i] * duck);
                if (lpf.enabled)
                    lpf.cutoffFrequency = Mathf.Lerp(lpf.cutoffFrequency, _slotCutoffTargets[i], lpfBlend);
                else
                    lpf.cutoffFrequency = ClearCutoffHz;
            }
        }

        private void ApplyDuckingToActiveVoices()
        {
            float ambDuck = _allocator.CurrentAmbienceDuckLinear;
            float wpnDuck = _allocator.CurrentWeaponsDuckLinear;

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

                    blocked = true;
                    break;
                }

                _slotCutoffTargets[idx] = blocked ? OccludedCutoffHz : ClearCutoffHz;
                _filters[idx].enabled = blocked;
            }
        }
    }
}
