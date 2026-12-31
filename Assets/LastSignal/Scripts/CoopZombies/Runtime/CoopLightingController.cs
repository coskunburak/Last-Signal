using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S033 URP 17.5.0 arena lighting, fog, floodlight sweep, blackout storm flicker,
    /// exfil green strobe, Stalker eye contrast, and 4-player flashlight cross-quality controller.
    /// Operates with VolumeFrameworkUpdateMode.ViaScripting and 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopLightingController : MonoBehaviour
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly Color StalkerCyanEyeColor = new Color(0.15f, 0.92f, 1.00f, 1f);
        private static readonly Color ExfilGreenBeaconColor = new Color(0.18f, 0.88f, 0.44f, 1f);
        private static readonly Color EmergencySconceAmberColor = new Color(1.0f, 0.702f, 0.361f, 1f); // #FFB35C

        private const int MaxFloodlightCount = 32;
        private const int MaxExfilBeaconCount = 16;
        private const int MaxEmergencySconceCount = 24;
        private const int StateCount = 4;
        private const float DefaultFloodlightBaseIntensity = 45f;
        private const float DefaultExfilBeaconBaseIntensity = 4.5f;
        private const float DefaultEmergencySconceBaseIntensity = 2.6f;
        private const float DefaultLocalFlashlightIntensity = CoopTacticalFlashlightController.DefaultBaseIntensity;
        private const float DefaultRemoteFlashlightIntensity = 18f;

        public static CoopLightingController Instance { get; private set; }

        [Header("Core Scene & URP References")]
        [SerializeField] private Camera _targetCamera;
        [SerializeField] private Light _directionalMoonlight;
        [SerializeField] private Light[] _facilityFloodlights = Array.Empty<Light>();
        [SerializeField] private Renderer[] _floodlightFixtureRenderers = Array.Empty<Renderer>();
        [SerializeField] private Light[] _exfilBeaconLights = Array.Empty<Light>();
        [SerializeField] private Renderer[] _exfilBeaconRenderers = Array.Empty<Renderer>();
        [SerializeField] private Light[] _emergencySconceLights = Array.Empty<Light>();
        [SerializeField] private Renderer[] _emergencySconceRenderers = Array.Empty<Renderer>();
        [SerializeField] private Volume[] _stateVolumes = new Volume[StateCount];
        [SerializeField] private CoopVolumetricAtmosphereDirector _volumetricAtmosphereDirector;

        [Header("Accessibility & Quality")]
        [SerializeField] private bool _reducedMotionOrPhotosensitive;
        [SerializeField] private LightingQualityPreset _qualityPreset = LightingQualityPreset.High;
        [SerializeField] private ArenaLightingState _initialState = ArenaLightingState.PowerOff;

        private readonly float[] _floodlightBaseIntensities = new float[MaxFloodlightCount];
        private readonly float[] _exfilBeaconBaseIntensities = new float[MaxExfilBeaconCount];
        private readonly float[] _emergencySconceBaseIntensities = new float[MaxEmergencySconceCount];
        private readonly float[] _startVolumeWeights = new float[StateCount];
        private readonly float[] _targetVolumeWeights = new float[StateCount];
        private readonly float[] _currentVolumeWeights = new float[StateCount];
        private readonly Light[] _registeredFlashlights = new Light[ArenaLightingDomain.MaxPlayerFlashlights];
        private readonly bool[] _registeredFlashlightIsLocal = new bool[ArenaLightingDomain.MaxPlayerFlashlights];

        private Renderer[] _explicitStalkerEyeRenderers = Array.Empty<Renderer>();
        private MaterialPropertyBlock _fixtureMpb;
        private MaterialPropertyBlock _exfilMpb;
        private MaterialPropertyBlock _sconceMpb;
        private MaterialPropertyBlock _stalkerEyeMpb;
        private UniversalAdditionalCameraData _cachedCameraData;
        private Transform _volumeTrigger;

        private ArenaLightingState _currentState;
        private ArenaLightingState _targetState;
        private bool _isTransitioning;
        private float _transitionElapsed;
        private float _transitionDuration;
        private float _effectTime;

        private float _startMoonIntensity;
        private Color _startMoonColor;
        private float _startAmbientIntensity;
        private Color _startAmbientColor;
        private float _startFogDensity;
        private Color _startFogColor;
        private float _startFloodlightScale;
        private Color _startFloodlightColor;
        private float _startFloodlightEmissive;
        private float _startStalkerEyeMultiplier;
        private float _startExfilBeaconEmissive;

        private ArenaLightingProfileSpec _targetSpec;
        private Color _appliedFloodlightColor;
        private float _appliedFloodlightEmissive;
        private float _appliedExfilBeaconEmissive;
        private float _lastAppliedStalkerMultiplier = -1f;

        private bool _viaScriptingConfigured;
        private bool _pendingVolumeStackUpdate;
        private int _volumeStackUpdateCount;

        public ArenaLightingState CurrentState => _currentState;
        public ArenaLightingState TargetState => _targetState;
        public bool IsTransitioning => _isTransitioning;
        public bool ReducedMotionOrPhotosensitive
        {
            get => _reducedMotionOrPhotosensitive;
            set => _reducedMotionOrPhotosensitive = value;
        }
        public LightingQualityPreset CurrentQualityPreset => _qualityPreset;
        public bool IsViaScriptingConfigured => _viaScriptingConfigured;
        public int VolumeStackUpdateCount => _volumeStackUpdateCount;
        public float CurrentFloodlightScale { get; private set; }
        public float CurrentEffectiveFloodlightScale { get; private set; }
        public float CurrentFlickerFactor { get; private set; } = 1f;
        public float CurrentExfilPulse { get; private set; } = 1f;
        public float CurrentStalkerEyeMultiplier { get; private set; }
        public float CurrentFogDensity { get; private set; }
        public Color CurrentFogColor { get; private set; }
        public int EmergencySconceCount => _emergencySconceLights != null ? _emergencySconceLights.Length : 0;
        public int RegisteredFlashlightCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _registeredFlashlights.Length; i++)
                {
                    if (_registeredFlashlights[i] != null)
                        count++;
                }
                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Instance = null;
        }

        private void Awake()
        {
            Instance = this;
            EnsurePropertyBlocks();
            if (_targetCamera == null)
                _targetCamera = Camera.main;
            if (_volumetricAtmosphereDirector == null)
                _volumetricAtmosphereDirector = GetComponent<CoopVolumetricAtmosphereDirector>();

            CacheBaseLightIntensities();
            BindCameraForViaScripting(_targetCamera, _targetCamera != null ? _targetCamera.transform : transform);
            ApplyImmediateState(_initialState);
            ApplyQualityPreset(_qualityPreset);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            TickLighting(Time.deltaTime);
        }

        public void ConfigureRig(
            Camera targetCamera,
            Light directionalMoonlight,
            Light[] floodlights,
            Renderer[] floodlightFixtures,
            Light[] exfilBeaconLights,
            Renderer[] exfilBeaconRenderers,
            Volume[] stateVolumes,
            CoopVolumetricAtmosphereDirector volumetricAtmosphereDirector = null)
        {
            EnsurePropertyBlocks();

            if (targetCamera != null)
                _targetCamera = targetCamera;
            if (directionalMoonlight != null)
                _directionalMoonlight = directionalMoonlight;
            if (floodlights != null)
                _facilityFloodlights = floodlights;
            if (floodlightFixtures != null)
                _floodlightFixtureRenderers = floodlightFixtures;
            if (exfilBeaconLights != null)
                _exfilBeaconLights = exfilBeaconLights;
            if (exfilBeaconRenderers != null)
                _exfilBeaconRenderers = exfilBeaconRenderers;
            if (stateVolumes != null)
                _stateVolumes = stateVolumes;
            if (volumetricAtmosphereDirector != null)
                _volumetricAtmosphereDirector = volumetricAtmosphereDirector;

            CacheBaseLightIntensities();
            if (_targetCamera != null)
                BindCameraForViaScripting(_targetCamera, _targetCamera.transform);

            ApplyImmediateState(_currentState);
            ApplyQualityPreset(_qualityPreset);
        }

        public void ConfigureEmergencySconces(Light[] sconceLights, Renderer[] sconceRenderers)
        {
            EnsurePropertyBlocks();
            _emergencySconceLights = sconceLights ?? Array.Empty<Light>();
            _emergencySconceRenderers = sconceRenderers ?? Array.Empty<Renderer>();
            CacheBaseLightIntensities();
            ApplyEmergencySconceOutputs(ResolveEmergencySconceScale(_currentState, CurrentFlickerFactor));
        }

        public bool BindCameraForViaScripting(Camera targetCamera, Transform volumeTrigger = null)
        {
            _targetCamera = targetCamera;
            _viaScriptingConfigured = false;
            _cachedCameraData = null;
            _volumeTrigger = volumeTrigger != null ? volumeTrigger : (targetCamera != null ? targetCamera.transform : null);

            if (_targetCamera == null)
                return false;

            _cachedCameraData = _targetCamera.GetComponent<UniversalAdditionalCameraData>();
            if (_cachedCameraData == null)
                _cachedCameraData = _targetCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();

            _targetCamera.allowHDR = true;
            _cachedCameraData.renderPostProcessing = true;
            _cachedCameraData.dithering = true;
            _cachedCameraData.stopNaN = true;
            _cachedCameraData.volumeTrigger = _volumeTrigger != null ? _volumeTrigger : _targetCamera.transform;

            if (VolumeManager.instance != null && VolumeManager.instance.isInitialized)
            {
                _targetCamera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
                _viaScriptingConfigured = _targetCamera.GetVolumeFrameworkUpdateMode() == VolumeFrameworkUpdateMode.ViaScripting;
                _pendingVolumeStackUpdate = true;
                return _viaScriptingConfigured;
            }

            _pendingVolumeStackUpdate = true;
            return false;
        }

        public void SetStalkerEyeRenderers(Renderer[] eyeRenderers)
        {
            _explicitStalkerEyeRenderers = eyeRenderers ?? Array.Empty<Renderer>();
            _lastAppliedStalkerMultiplier = -1f;
            ApplyStalkerEyeContrast(CurrentStalkerEyeMultiplier);
        }

        public void SyncFromMatchState(MatchPhase phase, bool isPowerOn, float duration = ArenaLightingDomain.DefaultTransitionDurationSeconds)
        {
            ArenaLightingState resolved = ArenaLightingDomain.ResolveState(phase, isPowerOn);
            TransitionTo(resolved, duration);
        }

        public void TransitionTo(ArenaLightingState state)
        {
            TransitionTo(state, ArenaLightingDomain.DefaultTransitionDurationSeconds);
        }

        public void TransitionTo(ArenaLightingState state, float duration)
        {
            EnsurePropertyBlocks();

            if (state == ArenaLightingState.Blackout && _targetState != ArenaLightingState.Blackout)
                CoopTacticalFlashlightController.NotifyGlobalFault(FlashlightFaultKind.PowerOutagePulse);

            _targetState = state;
            _targetSpec = ArenaLightingDomain.GetProfileSpec(state);

            if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0.0001f)
            {
                ApplyImmediateState(state);
                return;
            }

            CaptureCurrentAsTransitionStart();

            for (int i = 0; i < StateCount; i++)
                _targetVolumeWeights[i] = i == (int)state ? 1f : 0f;

            _transitionDuration = duration;
            _transitionElapsed = 0f;
            _isTransitioning = true;
            _pendingVolumeStackUpdate = true;
        }

        public void TickLighting(float dt)
        {
            float safeDt = (!float.IsNaN(dt) && !float.IsInfinity(dt) && dt > 0f) ? dt : 0f;
            _effectTime += safeDt;

            bool needsVolumeUpdate = _pendingVolumeStackUpdate;

            if (_isTransitioning)
            {
                _transitionElapsed += safeDt;
                float rawT = _transitionDuration > 0f ? Mathf.Clamp01(_transitionElapsed / _transitionDuration) : 1f;
                float smoothT = ArenaLightingDomain.SmoothStep01(rawT);

                ApplyInterpolatedValues(smoothT);
                needsVolumeUpdate = true;

                if (rawT >= 1f)
                {
                    _isTransitioning = false;
                    _currentState = _targetState;
                }
            }

            if (_currentState == ArenaLightingState.Blackout || _targetState == ArenaLightingState.Blackout)
            {
                CurrentFlickerFactor = ArenaLightingDomain.EvaluateBlackoutFlicker(_effectTime, _reducedMotionOrPhotosensitive);
                float effectiveScale = CurrentFloodlightScale * CurrentFlickerFactor;
                CurrentEffectiveFloodlightScale = effectiveScale;
                ApplyFloodlightOutputs(effectiveScale, _appliedFloodlightColor, _appliedFloodlightEmissive * CurrentFlickerFactor);
                ApplyEmergencySconceOutputs(ResolveEmergencySconceScale(_targetState, CurrentFlickerFactor));
            }
            else
            {
                CurrentFlickerFactor = 1f;
                CurrentEffectiveFloodlightScale = CurrentFloodlightScale;
            }

            if (_currentState == ArenaLightingState.Exfil || _targetState == ArenaLightingState.Exfil)
            {
                CurrentExfilPulse = ArenaLightingDomain.EvaluateExfilStrobe(_effectTime, _reducedMotionOrPhotosensitive);
                ApplyExfilBeaconOutputs(_appliedExfilBeaconEmissive * CurrentExfilPulse);
            }
            else if (_appliedExfilBeaconEmissive <= 0.001f)
            {
                CurrentExfilPulse = 0f;
            }

            if (needsVolumeUpdate)
                TriggerViaScriptingVolumeUpdate();
        }

        public float GetStateVolumeWeight(ArenaLightingState state)
        {
            int idx = (int)state;
            if (_stateVolumes != null && idx >= 0 && idx < _stateVolumes.Length && _stateVolumes[idx] != null)
                return _stateVolumes[idx].weight;
            return idx >= 0 && idx < _currentVolumeWeights.Length ? _currentVolumeWeights[idx] : 0f;
        }

        public bool RegisterPlayerFlashlight(Light spotLight, bool isLocalPlayer)
        {
            if (spotLight == null)
                return false;

            int emptySlot = -1;
            for (int i = 0; i < _registeredFlashlights.Length; i++)
            {
                if (ReferenceEquals(_registeredFlashlights[i], spotLight))
                {
                    _registeredFlashlightIsLocal[i] = isLocalPlayer;
                    ApplyQualityToFlashlightSlot(i, _qualityPreset);
                    return true;
                }

                if (_registeredFlashlights[i] == null && emptySlot < 0)
                    emptySlot = i;
            }

            if (emptySlot < 0)
                return false;

            _registeredFlashlights[emptySlot] = spotLight;
            _registeredFlashlightIsLocal[emptySlot] = isLocalPlayer;
            ApplyQualityToFlashlightSlot(emptySlot, _qualityPreset);
            return true;
        }

        public void UnregisterPlayerFlashlight(Light spotLight)
        {
            if (spotLight == null)
                return;

            for (int i = 0; i < _registeredFlashlights.Length; i++)
            {
                if (ReferenceEquals(_registeredFlashlights[i], spotLight))
                {
                    _registeredFlashlights[i] = null;
                    _registeredFlashlightIsLocal[i] = false;
                }
            }
        }

        public void ApplyQualityPreset(LightingQualityPreset preset)
        {
            _qualityPreset = preset;

            for (int i = 0; i < _registeredFlashlights.Length; i++)
            {
                if (_registeredFlashlights[i] != null)
                    ApplyQualityToFlashlightSlot(i, preset);
            }

            if (_volumetricAtmosphereDirector != null)
            {
                FlashlightQualitySpec spec = ArenaLightingDomain.GetFlashlightQualitySpec(preset, isLocalPlayer: true);
                _volumetricAtmosphereDirector.SetQualityTier(spec.VolumetricQualityTier);
            }

            CoopExpandingBloodDecalPool.Instance?.ApplyQualityPreset(preset);
            CoopBulletImpactDecalPool.Instance?.ApplyQualityPreset(preset);
            CoopImpactDebrisPool.Instance?.ApplyQualityPreset(preset);
            _pendingVolumeStackUpdate = true;
        }

        private void ApplyQualityToFlashlightSlot(int slotIndex, LightingQualityPreset preset)
        {
            Light spot = _registeredFlashlights[slotIndex];
            if (spot == null)
                return;

            bool isLocal = _registeredFlashlightIsLocal[slotIndex];
            FlashlightQualitySpec spec = ArenaLightingDomain.GetFlashlightQualitySpec(preset, isLocal);

            spot.type = LightType.Spot;
            spot.enabled = spec.LightEnabled;
            spot.range = spec.RangeMeters;
            spot.spotAngle = spec.SpotAngleDegrees;
            spot.innerSpotAngle = spec.SpotAngleDegrees * 0.46f;
            spot.shadows = (isLocal && spec.ShadowsEnabled) ? LightShadows.Soft : LightShadows.None;
            if (isLocal)
                spot.cullingMask &= ~(1 << CoopViewModelCameraSetup.ResolveViewModelLayer());

            if (spot.TryGetComponent<UniversalAdditionalLightData>(out UniversalAdditionalLightData urpData))
            {
                if (!isLocal || preset == LightingQualityPreset.Low)
                    urpData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
                else if (preset == LightingQualityPreset.Medium)
                    urpData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
                else
                    urpData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh;
            }

            float baseIntensity = spot.intensity > 0.1f
                ? spot.intensity
                : (isLocal ? DefaultLocalFlashlightIntensity : DefaultRemoteFlashlightIntensity);
            spot.intensity = Mathf.Max(0.1f, baseIntensity * spec.IntensityMultiplier);

            if (spot.TryGetComponent<VolumetricAdditionalLight>(out VolumetricAdditionalLight volLight))
                volLight.enabled = spec.VolumetricFogEnabled;
        }

        private void ApplyImmediateState(ArenaLightingState state)
        {
            _isTransitioning = false;
            _transitionElapsed = 0f;
            _transitionDuration = 0f;
            _currentState = state;
            _targetState = state;
            _targetSpec = ArenaLightingDomain.GetProfileSpec(state);

            for (int i = 0; i < StateCount; i++)
            {
                float w = i == (int)state ? 1f : 0f;
                _startVolumeWeights[i] = w;
                _targetVolumeWeights[i] = w;
                _currentVolumeWeights[i] = w;
                if (_stateVolumes != null && i < _stateVolumes.Length && _stateVolumes[i] != null)
                    _stateVolumes[i].weight = w;
            }

            ApplySpecDirect(_targetSpec);
            _pendingVolumeStackUpdate = true;
            TriggerViaScriptingVolumeUpdate();
        }

        private void CaptureCurrentAsTransitionStart()
        {
            _startMoonIntensity = _directionalMoonlight != null ? _directionalMoonlight.intensity : _targetSpec.MoonlightIntensity;
            _startMoonColor = _directionalMoonlight != null ? _directionalMoonlight.color : ToUnityColor(_targetSpec.MoonlightColor);
            _startAmbientIntensity = RenderSettings.ambientIntensity;
            _startAmbientColor = RenderSettings.ambientLight;
            _startFogDensity = CurrentFogDensity > 0f ? CurrentFogDensity : RenderSettings.fogDensity;
            _startFogColor = RenderSettings.fogColor;
            _startFloodlightScale = CurrentFloodlightScale;
            _startFloodlightColor = _appliedFloodlightColor;
            _startFloodlightEmissive = _appliedFloodlightEmissive;
            _startStalkerEyeMultiplier = CurrentStalkerEyeMultiplier > 0f ? CurrentStalkerEyeMultiplier : _targetSpec.StalkerEyeEmissiveMultiplier;
            _startExfilBeaconEmissive = _appliedExfilBeaconEmissive;

            for (int i = 0; i < StateCount; i++)
            {
                float w = (_stateVolumes != null && i < _stateVolumes.Length && _stateVolumes[i] != null)
                    ? _stateVolumes[i].weight
                    : _currentVolumeWeights[i];
                _startVolumeWeights[i] = w;
            }
        }

        private void ApplySpecDirect(in ArenaLightingProfileSpec spec)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            Color moonColor = ToUnityColor(spec.MoonlightColor);
            Color ambientColor = ToUnityColor(spec.AmbientColor);
            Color fogColor = ToUnityColor(spec.FogColor);
            Color floodColor = ToUnityColor(spec.FloodlightColor);

            if (_directionalMoonlight != null)
            {
                _directionalMoonlight.intensity = spec.MoonlightIntensity;
                _directionalMoonlight.color = moonColor;
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.reflectionIntensity = 0.20f;
            RenderSettings.ambientIntensity = spec.AmbientIntensity;
            RenderSettings.ambientLight = ambientColor;
            RenderSettings.ambientSkyColor = ambientColor;
            RenderSettings.ambientEquatorColor = ambientColor * 0.68f;
            RenderSettings.ambientGroundColor = ambientColor * 0.35f;
            RenderSettings.fogDensity = spec.FogDensity;
            RenderSettings.fogColor = fogColor;
            if (_targetCamera != null && _targetCamera.clearFlags == CameraClearFlags.SolidColor)
                _targetCamera.backgroundColor = fogColor;

            CurrentFogDensity = spec.FogDensity;
            CurrentFogColor = fogColor;
            CurrentFloodlightScale = spec.FloodlightIntensityScale;
            CurrentFlickerFactor = spec.State == ArenaLightingState.Blackout
                ? ArenaLightingDomain.EvaluateBlackoutFlicker(_effectTime, _reducedMotionOrPhotosensitive)
                : 1f;
            CurrentEffectiveFloodlightScale = CurrentFloodlightScale * CurrentFlickerFactor;
            _appliedFloodlightColor = floodColor;
            _appliedFloodlightEmissive = spec.FloodlightEmissiveIntensity;
            _appliedExfilBeaconEmissive = spec.ExfilBeaconEmissiveMultiplier;

            ApplyFloodlightOutputs(
                CurrentEffectiveFloodlightScale,
                _appliedFloodlightColor,
                _appliedFloodlightEmissive * CurrentFlickerFactor);
            ApplyEmergencySconceOutputs(ResolveEmergencySconceScale(spec.State, CurrentFlickerFactor));

            CurrentExfilPulse = spec.State == ArenaLightingState.Exfil
                ? ArenaLightingDomain.EvaluateExfilStrobe(_effectTime, _reducedMotionOrPhotosensitive)
                : 0f;
            ApplyExfilBeaconOutputs(_appliedExfilBeaconEmissive * CurrentExfilPulse);

            CurrentStalkerEyeMultiplier = spec.StalkerEyeEmissiveMultiplier;
            ApplyStalkerEyeContrast(CurrentStalkerEyeMultiplier);
        }

        private void ApplyInterpolatedValues(float t)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            Color targetMoon = ToUnityColor(_targetSpec.MoonlightColor);
            Color targetAmbient = ToUnityColor(_targetSpec.AmbientColor);
            Color targetFog = ToUnityColor(_targetSpec.FogColor);
            Color targetFlood = ToUnityColor(_targetSpec.FloodlightColor);

            if (_directionalMoonlight != null)
            {
                _directionalMoonlight.intensity = Mathf.Lerp(_startMoonIntensity, _targetSpec.MoonlightIntensity, t);
                _directionalMoonlight.color = Color.Lerp(_startMoonColor, targetMoon, t);
            }

            RenderSettings.ambientMode = AmbientMode.Trilight;
            Color interpAmbient = Color.Lerp(_startAmbientColor, targetAmbient, t);
            RenderSettings.ambientIntensity = Mathf.Lerp(_startAmbientIntensity, _targetSpec.AmbientIntensity, t);
            RenderSettings.ambientLight = interpAmbient;
            RenderSettings.ambientSkyColor = interpAmbient;
            RenderSettings.ambientEquatorColor = interpAmbient * 0.68f;
            RenderSettings.ambientGroundColor = interpAmbient * 0.35f;

            float fogDensity = Mathf.Lerp(_startFogDensity, _targetSpec.FogDensity, t);
            Color fogColor = Color.Lerp(_startFogColor, targetFog, t);
            RenderSettings.fogDensity = fogDensity;
            RenderSettings.fogColor = fogColor;
            if (_targetCamera != null && _targetCamera.clearFlags == CameraClearFlags.SolidColor)
                _targetCamera.backgroundColor = fogColor;
            CurrentFogDensity = fogDensity;
            CurrentFogColor = fogColor;

            CurrentFloodlightScale = Mathf.Lerp(_startFloodlightScale, _targetSpec.FloodlightIntensityScale, t);
            _appliedFloodlightColor = Color.Lerp(_startFloodlightColor, targetFlood, t);
            _appliedFloodlightEmissive = Mathf.Lerp(_startFloodlightEmissive, _targetSpec.FloodlightEmissiveIntensity, t);
            _appliedExfilBeaconEmissive = Mathf.Lerp(_startExfilBeaconEmissive, _targetSpec.ExfilBeaconEmissiveMultiplier, t);

            bool isBlackout = _currentState == ArenaLightingState.Blackout || _targetState == ArenaLightingState.Blackout;
            float flicker = isBlackout
                ? ArenaLightingDomain.EvaluateBlackoutFlicker(_effectTime, _reducedMotionOrPhotosensitive)
                : 1f;
            CurrentFlickerFactor = flicker;
            CurrentEffectiveFloodlightScale = CurrentFloodlightScale * flicker;

            ApplyFloodlightOutputs(
                CurrentEffectiveFloodlightScale,
                _appliedFloodlightColor,
                _appliedFloodlightEmissive * flicker);
            ApplyEmergencySconceOutputs(Mathf.Lerp(
                ResolveEmergencySconceScale(_currentState, flicker),
                ResolveEmergencySconceScale(_targetState, flicker),
                t));

            bool isExfil = _currentState == ArenaLightingState.Exfil || _targetState == ArenaLightingState.Exfil;
            float exfilPulse = isExfil
                ? ArenaLightingDomain.EvaluateExfilStrobe(_effectTime, _reducedMotionOrPhotosensitive)
                : 1f;
            CurrentExfilPulse = isExfil ? exfilPulse : 0f;
            ApplyExfilBeaconOutputs(_appliedExfilBeaconEmissive * exfilPulse);

            CurrentStalkerEyeMultiplier = Mathf.Lerp(_startStalkerEyeMultiplier, _targetSpec.StalkerEyeEmissiveMultiplier, t);
            ApplyStalkerEyeContrast(CurrentStalkerEyeMultiplier);

            for (int i = 0; i < StateCount; i++)
            {
                float w = Mathf.Lerp(_startVolumeWeights[i], _targetVolumeWeights[i], t);
                _currentVolumeWeights[i] = w;
                if (_stateVolumes != null && i < _stateVolumes.Length && _stateVolumes[i] != null)
                    _stateVolumes[i].weight = w;
            }
        }

        private void ApplyFloodlightOutputs(float intensityScale, Color lightColor, float emissiveIntensity)
        {
            bool lightsEnabled = intensityScale > 0.005f;
            if (_facilityFloodlights != null)
            {
                for (int i = 0; i < _facilityFloodlights.Length; i++)
                {
                    Light fl = _facilityFloodlights[i];
                    if (fl == null)
                        continue;

                    fl.enabled = lightsEnabled;
                    if (lightsEnabled)
                    {
                        float baseInt = i < _floodlightBaseIntensities.Length && _floodlightBaseIntensities[i] > 0.1f
                            ? _floodlightBaseIntensities[i]
                            : DefaultFloodlightBaseIntensity;
                        fl.intensity = baseInt * intensityScale;
                        fl.color = lightColor;
                    }
                }
            }

            if (_floodlightFixtureRenderers != null && _floodlightFixtureRenderers.Length > 0)
            {
                Color emission = lightColor * emissiveIntensity;
                for (int i = 0; i < _floodlightFixtureRenderers.Length; i++)
                {
                    Renderer r = _floodlightFixtureRenderers[i];
                    if (r == null)
                        continue;
                    r.GetPropertyBlock(_fixtureMpb);
                    _fixtureMpb.SetColor(EmissionColorId, emission);
                    r.SetPropertyBlock(_fixtureMpb);
                }
            }
        }

        private void ApplyExfilBeaconOutputs(float emissiveIntensity)
        {
            bool active = emissiveIntensity > 0.01f;
            if (_exfilBeaconLights != null)
            {
                for (int i = 0; i < _exfilBeaconLights.Length; i++)
                {
                    Light beacon = _exfilBeaconLights[i];
                    if (beacon == null)
                        continue;

                    beacon.enabled = active;
                    if (active)
                    {
                        float baseInt = i < _exfilBeaconBaseIntensities.Length && _exfilBeaconBaseIntensities[i] > 0.1f
                            ? _exfilBeaconBaseIntensities[i]
                            : DefaultExfilBeaconBaseIntensity;
                        beacon.color = ExfilGreenBeaconColor;
                        beacon.intensity = baseInt * (emissiveIntensity / 2.4f);
                    }
                }
            }

            if (_exfilBeaconRenderers != null && _exfilBeaconRenderers.Length > 0)
            {
                Color emission = active ? ExfilGreenBeaconColor * emissiveIntensity : Color.black;
                for (int i = 0; i < _exfilBeaconRenderers.Length; i++)
                {
                    Renderer r = _exfilBeaconRenderers[i];
                    if (r == null)
                        continue;
                    r.GetPropertyBlock(_exfilMpb);
                    _exfilMpb.SetColor(EmissionColorId, emission);
                    r.SetPropertyBlock(_exfilMpb);
                }
            }
        }

        private void ApplyStalkerEyeContrast(float multiplier)
        {
            if (Mathf.Approximately(_lastAppliedStalkerMultiplier, multiplier))
                return;

            _lastAppliedStalkerMultiplier = multiplier;
            Color eyeEmission = StalkerCyanEyeColor * multiplier;

            if (_explicitStalkerEyeRenderers != null && _explicitStalkerEyeRenderers.Length > 0)
            {
                for (int i = 0; i < _explicitStalkerEyeRenderers.Length; i++)
                {
                    Renderer r = _explicitStalkerEyeRenderers[i];
                    if (r == null)
                        continue;
                    r.GetPropertyBlock(_stalkerEyeMpb);
                    _stalkerEyeMpb.SetColor(BaseColorId, StalkerCyanEyeColor);
                    _stalkerEyeMpb.SetColor(EmissionColorId, eyeEmission);
                    r.SetPropertyBlock(_stalkerEyeMpb);
                }
            }

            CoopZombieMatchController match = CoopZombieMatchController.Instance;
            if (match != null && match.ActiveAgents != null)
            {
                var agents = match.ActiveAgents;
                for (int i = 0; i < agents.Count; i++)
                {
                    CoopZombieAgent agent = agents[i];
                    if (agent != null && !agent.IsDead && agent.Archetype == ZombieArchetype.Stalker)
                        agent.SetEyeEmissiveContrastMultiplier(multiplier);
                }
            }
        }

        private void TriggerViaScriptingVolumeUpdate()
        {
            if (VolumeManager.instance == null || !VolumeManager.instance.isInitialized)
            {
                _pendingVolumeStackUpdate = true;
                return;
            }

            if (_targetCamera != null)
            {
                if (_cachedCameraData == null)
                    _cachedCameraData = _targetCamera.GetComponent<UniversalAdditionalCameraData>();

                if (_cachedCameraData != null)
                {
                    if (_cachedCameraData.volumeTrigger == null)
                        _cachedCameraData.volumeTrigger = _volumeTrigger != null ? _volumeTrigger : _targetCamera.transform;

                    if (!_viaScriptingConfigured || _targetCamera.GetVolumeFrameworkUpdateMode() != VolumeFrameworkUpdateMode.ViaScripting)
                    {
                        _targetCamera.SetVolumeFrameworkUpdateMode(VolumeFrameworkUpdateMode.ViaScripting);
                        _viaScriptingConfigured = _targetCamera.GetVolumeFrameworkUpdateMode() == VolumeFrameworkUpdateMode.ViaScripting;
                    }

                    _targetCamera.UpdateVolumeStack(_cachedCameraData);
                    _pendingVolumeStackUpdate = false;
                    _volumeStackUpdateCount++;
                    return;
                }
            }

            VolumeManager.instance.Update(_volumeTrigger != null ? _volumeTrigger : transform, -1);
            _pendingVolumeStackUpdate = false;
            _volumeStackUpdateCount++;
        }

        private static float ResolveEmergencySconceScale(ArenaLightingState state, float flickerFactor)
        {
            switch (state)
            {
                case ArenaLightingState.PowerOn:
                    return 1.35f;
                case ArenaLightingState.Blackout:
                    return 0.65f + 0.35f * Mathf.Clamp01(flickerFactor);
                case ArenaLightingState.Exfil:
                    return 0.80f;
                case ArenaLightingState.PowerOff:
                default:
                    return 1.00f;
            }
        }

        private void ApplyEmergencySconceOutputs(float scale)
        {
            bool active = scale > 0.01f;
            if (_emergencySconceLights != null)
            {
                for (int i = 0; i < _emergencySconceLights.Length; i++)
                {
                    Light sconce = _emergencySconceLights[i];
                    if (sconce == null)
                        continue;

                    sconce.enabled = active;
                    if (active)
                    {
                        float baseInt = i < _emergencySconceBaseIntensities.Length && _emergencySconceBaseIntensities[i] > 0.05f
                            ? _emergencySconceBaseIntensities[i]
                            : DefaultEmergencySconceBaseIntensity;
                        sconce.color = EmergencySconceAmberColor;
                        sconce.intensity = baseInt * scale;
                    }
                }
            }

            if (_emergencySconceRenderers != null && _emergencySconceRenderers.Length > 0)
            {
                Color emission = active ? EmergencySconceAmberColor * (1.85f * scale) : Color.black;
                for (int i = 0; i < _emergencySconceRenderers.Length; i++)
                {
                    Renderer r = _emergencySconceRenderers[i];
                    if (r == null)
                        continue;
                    r.GetPropertyBlock(_sconceMpb);
                    _sconceMpb.SetColor(EmissionColorId, emission);
                    r.SetPropertyBlock(_sconceMpb);
                }
            }
        }

        private void CacheBaseLightIntensities()
        {
            if (_facilityFloodlights != null)
            {
                for (int i = 0; i < _facilityFloodlights.Length && i < _floodlightBaseIntensities.Length; i++)
                {
                    _floodlightBaseIntensities[i] = _facilityFloodlights[i] != null && _facilityFloodlights[i].intensity > 0.1f
                        ? _facilityFloodlights[i].intensity
                        : DefaultFloodlightBaseIntensity;
                }
            }

            if (_exfilBeaconLights != null)
            {
                for (int i = 0; i < _exfilBeaconLights.Length && i < _exfilBeaconBaseIntensities.Length; i++)
                {
                    _exfilBeaconBaseIntensities[i] = _exfilBeaconLights[i] != null && _exfilBeaconLights[i].intensity > 0.1f
                        ? _exfilBeaconLights[i].intensity
                        : DefaultExfilBeaconBaseIntensity;
                }
            }

            if (_emergencySconceLights != null)
            {
                for (int i = 0; i < _emergencySconceLights.Length && i < _emergencySconceBaseIntensities.Length; i++)
                {
                    _emergencySconceBaseIntensities[i] = _emergencySconceLights[i] != null && _emergencySconceLights[i].intensity > 0.05f
                        ? _emergencySconceLights[i].intensity
                        : DefaultEmergencySconceBaseIntensity;
                }
            }
        }

        private void EnsurePropertyBlocks()
        {
            if (_fixtureMpb == null)
                _fixtureMpb = new MaterialPropertyBlock();
            if (_exfilMpb == null)
                _exfilMpb = new MaterialPropertyBlock();
            if (_sconceMpb == null)
                _sconceMpb = new MaterialPropertyBlock();
            if (_stalkerEyeMpb == null)
                _stalkerEyeMpb = new MaterialPropertyBlock();
        }

        private static Color ToUnityColor(RgbColor c)
        {
            return new Color(c.R, c.G, c.B, 1f);
        }
    }
}
