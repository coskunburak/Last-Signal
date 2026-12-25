using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Scene atmosphere director for URP Volumetric Fog.
    /// Caches the active Volume and VolumetricFogVolumeComponent once in Awake()
    /// (zero per-frame lookups or GC allocations) and supports smooth map mood transitions
    /// plus quality-tier scaling (0 = Off/Low, 1 = Medium, 2 = High).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopVolumetricAtmosphereDirector : MonoBehaviour
    {
        public static readonly Color AshCreekTint = new Color(0.76f, 0.75f, 0.72f, 1.0f);
        public static readonly Color PineRidgeTint = new Color(0.60f, 0.71f, 0.86f, 1.0f);
        public static readonly Color BlackwaterClinicTint = new Color(0.64f, 0.78f, 0.70f, 1.0f);

        private const int MediumQualityMaxSteps = 48;
        private const int HighQualityMaxSteps = 64;
        private const int MediumQualityBlurIterations = 1;
        private const int HighQualityBlurIterations = 2;
        private const float MediumQualityMaxDistanceCap = 45f;

        [SerializeField] private Volume _targetVolume;
        [SerializeField] private ArenaFogMood _initialMood = ArenaFogMood.AshCreekIndustrial;
        [SerializeField, Range(0, 2)] private int _initialQualityTier = 2;

        private VolumetricFogVolumeComponent _fogComponent;
        private ArenaFogMood _activeMood;
        private int _qualityTier = 2;

        private bool _isTransitioning;
        private float _transitionElapsed;
        private float _transitionDuration;

        private float _startDensity;
        private float _startAnisotropy;
        private float _startScattering;
        private float _startDistance;
        private Color _startTint = AshCreekTint;

        private float _targetDensity;
        private float _targetAnisotropy;
        private float _targetScattering;
        private float _targetDistance;
        private Color _targetTint = AshCreekTint;

        private float _appliedDensity;
        private float _appliedAnisotropy;
        private float _appliedScattering;
        private float _appliedDistance;
        private Color _appliedTint = AshCreekTint;

        public bool HasCachedFogComponent => _fogComponent != null;
        public ArenaFogMood ActiveMood => _activeMood;
        public int QualityTier => _qualityTier;
        public bool IsTransitioning => _isTransitioning;
        public bool IsFogEnabled => _fogComponent != null && _fogComponent.enabled.value;
        public float CurrentDensity => _fogComponent != null ? _fogComponent.density.value : _appliedDensity;
        public float CurrentAnisotropy => _fogComponent != null ? _fogComponent.anisotropy.value : _appliedAnisotropy;
        public float CurrentScattering => _fogComponent != null ? _fogComponent.scattering.value : _appliedScattering;
        public float CurrentMaxDistance => _fogComponent != null ? _fogComponent.distance.value : _appliedDistance;
        public int CurrentMaxSteps => _fogComponent != null ? _fogComponent.maxSteps.value : 0;
        public Color CurrentTint => _fogComponent != null ? _fogComponent.tint.value : _appliedTint;

        private void Awake()
        {
            CacheVolumeAndFogComponent(ensureFogOverride: false);
            _qualityTier = Mathf.Clamp(_initialQualityTier, 0, 2);
            ApplyArenaMood(_initialMood, 0f);
            SetQualityTier(_qualityTier);
        }

        private void Update()
        {
            TickTransition(Time.deltaTime);
        }

        public void ConfigureVolume(Volume volume, bool ensureFogOverride = false)
        {
            _targetVolume = volume;
            _fogComponent = null;
            CacheVolumeAndFogComponent(ensureFogOverride);
            ApplyArenaMood(_activeMood, 0f);
            SetQualityTier(_qualityTier);
        }

        public void ApplyArenaMood(ArenaFogMood mood, float transitionDuration)
        {
            _activeMood = mood;
            ArenaFogProfileSpec spec = TacticalFlashlightDomain.GetFogProfile(mood);
            Color targetTint = GetMoodTint(mood);

            _targetDensity = spec.Density;
            _targetAnisotropy = spec.Anisotropy;
            _targetScattering = spec.Scattering;
            _targetDistance = spec.MaxDistanceMeters;
            _targetTint = targetTint;

            if (transitionDuration <= 0.0001f || float.IsNaN(transitionDuration) || float.IsInfinity(transitionDuration))
            {
                _isTransitioning = false;
                _transitionElapsed = 0f;
                _transitionDuration = 0f;
                ApplyFogValues(_targetDensity, _targetAnisotropy, _targetScattering, _targetDistance, _targetTint);
                return;
            }

            _startDensity = _appliedDensity;
            _startAnisotropy = _appliedAnisotropy;
            _startScattering = _appliedScattering;
            _startDistance = _appliedDistance;
            _startTint = _appliedTint;

            _transitionDuration = transitionDuration;
            _transitionElapsed = 0f;
            _isTransitioning = true;
        }

        public void SetQualityTier(int tier)
        {
            _qualityTier = Mathf.Clamp(tier, 0, 2);
            if (_fogComponent == null)
                return;

            if (_qualityTier == 0)
            {
                _fogComponent.enabled.overrideState = true;
                _fogComponent.enabled.value = false;
                return;
            }

            _fogComponent.enabled.overrideState = true;
            _fogComponent.enabled.value = true;
            _fogComponent.enableAdditionalLightsContribution.overrideState = true;
            _fogComponent.enableAdditionalLightsContribution.value = true;
            _fogComponent.maxSteps.overrideState = true;
            _fogComponent.maxSteps.value = _qualityTier == 1 ? MediumQualityMaxSteps : HighQualityMaxSteps;
            _fogComponent.blurIterations.overrideState = true;
            _fogComponent.blurIterations.value = _qualityTier == 1 ? MediumQualityBlurIterations : HighQualityBlurIterations;

            ApplyFogValues(_appliedDensity, _appliedAnisotropy, _appliedScattering, _appliedDistance, _appliedTint);
        }

        public void TickTransition(float dt)
        {
            if (!_isTransitioning)
                return;

            if (dt > 0f && !float.IsNaN(dt) && !float.IsInfinity(dt))
                _transitionElapsed += dt;

            float t = _transitionDuration > 0f ? Mathf.Clamp01(_transitionElapsed / _transitionDuration) : 1f;
            float smooth = t * t * (3f - 2f * t);

            float density = Mathf.Lerp(_startDensity, _targetDensity, smooth);
            float anisotropy = Mathf.Lerp(_startAnisotropy, _targetAnisotropy, smooth);
            float scattering = Mathf.Lerp(_startScattering, _targetScattering, smooth);
            float distance = Mathf.Lerp(_startDistance, _targetDistance, smooth);
            Color tint = Color.Lerp(_startTint, _targetTint, smooth);

            ApplyFogValues(density, anisotropy, scattering, distance, tint);

            if (t >= 1f)
                _isTransitioning = false;
        }

        public static Color GetMoodTint(ArenaFogMood mood)
        {
            switch (mood)
            {
                case ArenaFogMood.PineRidgeForest:
                    return PineRidgeTint;
                case ArenaFogMood.BlackwaterClinic:
                    return BlackwaterClinicTint;
                case ArenaFogMood.AshCreekIndustrial:
                default:
                    return AshCreekTint;
            }
        }

        private void CacheVolumeAndFogComponent(bool ensureFogOverride)
        {
            if (_targetVolume == null)
                _targetVolume = GetComponent<Volume>() ?? FindAnyObjectByType<Volume>();

            if (_targetVolume == null)
                return;

            VolumeProfile profile = _targetVolume.sharedProfile != null
                ? _targetVolume.sharedProfile
                : _targetVolume.profile;
            if (profile == null)
                return;

            if (!profile.TryGet(out _fogComponent) && ensureFogOverride)
                _fogComponent = profile.Add<VolumetricFogVolumeComponent>(overrides: true);

            if (_fogComponent != null)
            {
                _appliedDensity = _fogComponent.density.value;
                _appliedAnisotropy = _fogComponent.anisotropy.value;
                _appliedScattering = _fogComponent.scattering.value;
                _appliedDistance = _fogComponent.distance.value;
                _appliedTint = _fogComponent.tint.value;
            }
        }

        private void ApplyFogValues(float density, float anisotropy, float scattering, float distance, Color tint)
        {
            _appliedDensity = density;
            _appliedAnisotropy = anisotropy;
            _appliedScattering = scattering;
            _appliedDistance = distance;
            _appliedTint = tint;

            if (_fogComponent == null)
                return;

            float effectiveDistance = _qualityTier == 1
                ? Mathf.Min(distance, MediumQualityMaxDistanceCap)
                : distance;

            _fogComponent.active = true;
            _fogComponent.density.overrideState = true;
            _fogComponent.density.value = density;
            _fogComponent.anisotropy.overrideState = true;
            _fogComponent.anisotropy.value = anisotropy;
            _fogComponent.scattering.overrideState = true;
            _fogComponent.scattering.value = scattering;
            _fogComponent.distance.overrideState = true;
            _fogComponent.distance.value = effectiveDistance;
            _fogComponent.tint.overrideState = true;
            _fogComponent.tint.value = tint;
        }
    }
}
