using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Weapon-mounted volumetric tactical flashlight presenter.
    /// Drives a SpotLight + procedural cookie + VolumetricAdditionalLight with frame-rate-independent
    /// angular spring lag, ADS focus tightening, New Input System toggle, combat fault dips,
    /// and 0 B/frame steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopTacticalFlashlightController : MonoBehaviour
    {
        public static readonly Vector3 WeaponRailCameraOffset = new Vector3(0.145f, -0.132f, 0.48f);
        public const float AngularLagRate = 15f;
        public const float DefaultBaseIntensity = 340f;
        public const float DefaultBounceBaseIntensity = 12.0f;
        public const float DefaultBounceMaxWallBoostIntensity = 24.0f;
        public const float DefaultBounceRangeMeters = 11.0f;
        public const float DefaultBounceForwardOffsetMeters = 1.10f;
        public const float DefaultVolumetricAnisotropy = 0.65f;
        public const float DefaultVolumetricBaseScattering = 0.55f;
        public const float DefaultVolumetricRadius = 0.35f;
        public const float DefaultConeBaseIntensity = 0.26f;
        public const float DefaultShadowBias = 0.025f;
        public const float DefaultShadowNormalBias = 0.18f;
        public const float DefaultShadowNearPlane = 0.20f;

        private static readonly int ConeColorId = Shader.PropertyToID("_Color");
        private static readonly int ConeIntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int ConeIsFirstPersonId = Shader.PropertyToID("_IsFirstPerson");
        private static readonly int ConeClampUvMaxId = Shader.PropertyToID("_BeamClampUvMax");

        private static CoopTacticalFlashlightController _activeLocalController;

        [Header("References")]
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private CoopPlayerController _playerController;
        [SerializeField] private CoopCameraDynamicsPresenter _cameraDynamics;
        [SerializeField] private Light _spotLight;
        [SerializeField] private InputActionReference _toggleFlashlightAction;
        [SerializeField] private AudioSource _clickAudioSource;
        [SerializeField] private AudioClip _toggleClickClip;
        [SerializeField, Range(0f, 1f)] private float _clickVolume = 0.65f;

        [Header("Beam & Volumetric Tuning")]
        [SerializeField] private Vector3 _cameraLocalOffset = WeaponRailCameraOffset;
        [SerializeField] private float _angularLagRate = AngularLagRate;
        [SerializeField] private float _baseIntensity = DefaultBaseIntensity;
        [SerializeField] private Color _beamColor = new Color(1.0f, 0.953f, 0.871f, 1.0f); // #FFF3DE
        [SerializeField, Range(-1f, 1f)] private float _volumetricAnisotropy = DefaultVolumetricAnisotropy;
        [SerializeField, Range(0f, 16f)] private float _volumetricBaseScattering = DefaultVolumetricBaseScattering;
        [SerializeField, Range(0f, 1f)] private float _volumetricRadius = DefaultVolumetricRadius;
        [SerializeField] private Material _volumetricConeMaterial;
        [SerializeField, Range(0f, 1.5f)] private float _volumetricConeIntensity = DefaultConeBaseIntensity;
        [SerializeField] private bool _disableFlickerAccessibility;
        [SerializeField] private bool _startEnabled = true;

        [Header("Tactical Inertia & Sway")]
        [SerializeField] private bool _enableRoutedSocketLag = true;
        [SerializeField] private bool _enableMicroSway = true;
        [SerializeField, Range(0f, 1.5f)] private float _swayScale = 1.0f;
        [SerializeField] private bool _isRemotePlayerRig;

        [Header("Proximity Bounce & Spill Fill")]
        [SerializeField] private bool _enableBounceFillLight = true;
        [SerializeField, Range(0f, 60f)] private float _bounceBaseIntensity = DefaultBounceBaseIntensity;
        [SerializeField, Range(0f, 90f)] private float _bounceMaxWallBoostIntensity = DefaultBounceMaxWallBoostIntensity;
        [SerializeField, Range(1f, 24f)] private float _bounceRangeMeters = DefaultBounceRangeMeters;
        [SerializeField, Range(0.2f, 2.5f)] private float _bounceForwardOffsetMeters = DefaultBounceForwardOffsetMeters;
        [SerializeField] private Color _bounceTint = new Color(1.0f, 0.925f, 0.805f, 1.0f);

        [Header("Beam Occlusion Clamping & Dust Motes")]
        [SerializeField] private bool _enableBeamOcclusionClamp = true;
        [SerializeField, Range(0.03f, 0.25f)] private float _beamCastRadius = 0.08f;
        [SerializeField] private float _nominalConeLengthMeters = FlashlightBeamClampDomain.DefaultNominalConeLengthMeters;
        [SerializeField] private LayerMask _beamOcclusionMask = ~0;
        [SerializeField] private bool _enableDustMotes = true;

        private readonly TacticalFlashlightDomain _domain = new TacticalFlashlightDomain();
        private readonly RaycastHit[] _beamClampHits = new RaycastHit[4];

        private Transform _lightTransform;
        private UniversalAdditionalLightData _urpLightData;
        private VolumetricAdditionalLight _volumetricLight;
        private Texture2D _cookieTexture;
        private MeshRenderer _coneRenderer;
        private MeshFilter _coneMeshFilter;
        private Mesh _runtimeConeMesh;
        private Material _runtimeConeMaterial;
        private MaterialPropertyBlock _coneMpb;
        private CoopPriorityAudioDirector _audioDirector;
        private InputAction _runtimeToggleAction;
        private Action<InputAction.CallbackContext> _onTogglePerformed;
        private Action<SpatialImpulseKind, Vector3> _onSpatialImpulseTriggered;

        private Quaternion _currentWorldRotation = Quaternion.identity;
        private bool _rotationInitialized;
        private float _simTime;
        private bool _hasExternalAdsOverride;
        private float _externalAdsOverride;
        private float _externalFlickerMultiplier = 1f;
        private FlashlightOutputState _lastOutput;
        private Transform _externalSocketTransform;
        private bool _routerOwnsVolumetricCones;
        private bool _externalForceLightOff;
        private Light _bounceFillLight;
        private Transform _bounceFillTransform;
        private bool _bounceAllowedByQuality = true;
        private bool _bounceSuppressedForRemote;
        private float _wallProximityBounceFactor = 0.25f;
        private float _bounceForwardDistanceOverride = -1f;
        private TacticalFlashlightDynamicsState _dynamics;
        private Vector3 _lastRootPosition;
        private bool _hasLastRootPosition;
        private float _smoothedMoveSpeed01;
        private Transform _lastExternalSocket;
        private int _lastPoseTickFrame = -1;
        private float _lastEvaluatedAds01;
        private bool _lastEvaluatedReduceMotion;
        private FlashlightBeamClampState _beamClampState;
        private BeamClampOutput _lastBeamClampOutput;
        private Transform _ownerRootTransform;
        private int _resolvedOcclusionMask;
        private CoopFlashlightDustMotesPresenter _dustMotesPresenter;
        private CoopViewModelCameraRig _viewModelCameraRig;
        private LightingQualityPreset _activeQualityPreset = LightingQualityPreset.High;
        private bool _hasManualWallProximityOverride;

        public TacticalFlashlightDomain Domain => _domain;
        public float ExternalFlickerMultiplier => _externalFlickerMultiplier;
        public float CurrentEffectiveIntensityMultiplier => _lastOutput.IsEnabled ? _lastOutput.IntensityMultiplier * _externalFlickerMultiplier : 0f;
        public Color BeamColor => _beamColor;
        public float VolumetricConeIntensity => _volumetricConeIntensity;
        public Mesh ConeSharedMesh => _coneMeshFilter != null ? _coneMeshFilter.sharedMesh : null;
        public Material ConeSharedMaterial => _coneRenderer != null ? _coneRenderer.sharedMaterial : _volumetricConeMaterial;
        public Light SpotLight => _spotLight;
        public Texture2D CookieTexture => _cookieTexture;
        public bool IsOn => _domain.IsOn;
        public bool HasVolumetricAdditionalLight => _volumetricLight != null;
        public bool HasVolumetricConeRenderer => _coneRenderer != null;
        public MeshRenderer VolumetricConeRenderer => _coneRenderer;
        public VolumetricAdditionalLight VolumetricAdditionalLightComponent => _volumetricLight;
        public float VolumetricAnisotropy => _volumetricLight != null ? _volumetricLight.Anisotropy : 0f;
        public float VolumetricScattering => _volumetricLight != null ? _volumetricLight.Scattering : 0f;
        public float VolumetricRadius => _volumetricLight != null ? _volumetricLight.Radius : 0f;
        public FlashlightOutputState LastOutput => _lastOutput;
        public Light BounceFillLight => _bounceFillLight;
        public bool IsBounceFillActive => _bounceFillLight != null && _bounceFillLight.enabled;
        public float WallProximityBounceFactor => _wallProximityBounceFactor;
        public Quaternion CurrentSmoothedWorldRotation => _currentWorldRotation;
        public BeamClampOutput LastBeamClampOutput => _lastBeamClampOutput;
        public CoopFlashlightDustMotesPresenter DustMotesPresenter => _dustMotesPresenter;
        public bool DisableFlickerAccessibility
        {
            get => _disableFlickerAccessibility;
            set => _disableFlickerAccessibility = value;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _activeLocalController = null;
        }

        public static void NotifyGlobalFault(FlashlightFaultKind kind)
        {
            if (_activeLocalController != null && _activeLocalController.isActiveAndEnabled)
                _activeLocalController.TriggerFault(kind);
        }

        private void Awake()
        {
            _domain.Reset(_startEnabled);
            _dynamics.Reset();
            _beamClampState.Reset(_nominalConeLengthMeters);
            _lastBeamClampOutput = BeamClampOutput.Unclamped(_nominalConeLengthMeters);
            _hasLastRootPosition = false;
            _smoothedMoveSpeed01 = 0f;
            CacheOptionalDependencies();
            EnsureLightRigAndCookie();
            _onTogglePerformed = HandleToggleActionPerformed;
            _onSpatialImpulseTriggered = HandleSpatialImpulseTriggered;
            TickFlashlight(0f);
        }

        private void OnEnable()
        {
            if (!_isRemotePlayerRig)
                _activeLocalController = this;
            BindToggleAction();
            CoopSpatialCameraImpulseDirector.ImpulseTriggered += _onSpatialImpulseTriggered;
            CoopLightingController.Instance?.RegisterPlayerFlashlight(_spotLight, isLocalPlayer: !_isRemotePlayerRig);
        }

        private void OnDisable()
        {
            CoopLightingController.Instance?.UnregisterPlayerFlashlight(_spotLight);
            UnbindToggleAction();
            CoopSpatialCameraImpulseDirector.ImpulseTriggered -= _onSpatialImpulseTriggered;
            if (_bounceFillLight != null)
                _bounceFillLight.enabled = false;
            _dustMotesPresenter?.SetState(false, 0f, 0f, _activeQualityPreset);
            if (_activeLocalController == this)
                _activeLocalController = null;
        }

        private void OnDestroy()
        {
            if (_runtimeToggleAction != null)
            {
                _runtimeToggleAction.Dispose();
                _runtimeToggleAction = null;
            }

            if (_spotLight != null && ReferenceEquals(_spotLight.cookie, _cookieTexture))
                _spotLight.cookie = null;

            CoopFlashlightCookieFactory.DestroyCookie(ref _cookieTexture);

            if (_runtimeConeMesh != null)
            {
                if (Application.isPlaying)
                    Destroy(_runtimeConeMesh);
                else
                    DestroyImmediate(_runtimeConeMesh);
                _runtimeConeMesh = null;
            }

            if (_runtimeConeMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(_runtimeConeMaterial);
                else
                    DestroyImmediate(_runtimeConeMaterial);
                _runtimeConeMaterial = null;
            }

            if (_activeLocalController == this)
                _activeLocalController = null;
        }

        private void LateUpdate()
        {
            TickFlashlight(Time.deltaTime);
        }

        public void Configure(
            Camera playerCamera,
            CoopPlayerController playerController = null,
            Light existingSpotLight = null,
            CoopCameraDynamicsPresenter cameraDynamics = null)
        {
            if (playerCamera != null)
                _playerCamera = playerCamera;
            if (playerController != null)
                _playerController = playerController;
            if (cameraDynamics != null)
                _cameraDynamics = cameraDynamics;
            if (existingSpotLight != null)
                _spotLight = existingSpotLight;

            CacheOptionalDependencies();
            EnsureLightRigAndCookie();
            _rotationInitialized = false;
            TickFlashlight(0f);
        }

        public bool TryToggle()
        {
            return TryToggle(_simTime);
        }

        public bool TryToggle(float simTime)
        {
            SyncSimTime(simTime);
            bool toggled = _domain.TryToggle(simTime);
            if (!toggled)
                return false;

            PlayToggleClickCue();
            ApplyEvaluatedState(0f);
            return true;
        }

        public void SetEnabled(bool enabled)
        {
            _domain.SetEnabled(enabled);
            ApplyEvaluatedState(0f);
        }

        public void ApplyQualityPreset(LightingQualityPreset preset)
        {
            _activeQualityPreset = preset;
            if (_spotLight == null)
                return;

            FlashlightQualitySpec spec = ArenaLightingDomain.GetFlashlightQualitySpec(preset, isLocalPlayer: !_isRemotePlayerRig);
            _spotLight.shadows = (!_isRemotePlayerRig && spec.ShadowsEnabled) ? LightShadows.Soft : LightShadows.None;
            if (_urpLightData != null)
            {
                if (_isRemotePlayerRig || preset == LightingQualityPreset.Low)
                {
                    _urpLightData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
                }
                else
                {
                    switch (preset)
                    {
                        case LightingQualityPreset.High:
                            _urpLightData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh;
                            break;
                        case LightingQualityPreset.Medium:
                        default:
                            _urpLightData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
                            break;
                    }
                }
            }
            if (_volumetricLight != null)
                _volumetricLight.enabled = spec.VolumetricFogEnabled;

            _bounceAllowedByQuality = preset != LightingQualityPreset.Low;
            if (!_bounceAllowedByQuality && _bounceFillLight != null)
            {
                _bounceFillLight.enabled = false;
            }
            else if (_bounceAllowedByQuality && _bounceFillLight != null && _spotLight.enabled
                     && _enableBounceFillLight && !_bounceSuppressedForRemote
                     && !_externalForceLightOff && _bounceBaseIntensity > 0.001f)
            {
                _bounceFillLight.enabled = true;
            }

            bool allowLight = _domain.IsOn && !_externalForceLightOff;
            _dustMotesPresenter?.SetState(
                allowLight && _enableDustMotes && !_isRemotePlayerRig,
                CurrentEffectiveIntensityMultiplier,
                _lastBeamClampOutput.ClampedLengthMeters,
                preset);
        }

        public void TriggerFault(FlashlightFaultKind kind)
        {
            TriggerFault(kind, _simTime);
        }

        public void TriggerFault(FlashlightFaultKind kind, float simTime)
        {
            SyncSimTime(simTime);
            _domain.TriggerFault(kind, simTime);
            ApplyEvaluatedState(0f);
        }

        private void SyncSimTime(float simTime)
        {
            if (!float.IsNaN(simTime) && !float.IsInfinity(simTime) && simTime > _simTime)
                _simTime = simTime;
        }

        public void SetAdsOverride(float adsAmount01)
        {
            _hasExternalAdsOverride = true;
            _externalAdsOverride = Mathf.Clamp01(adsAmount01);
        }

        public void ClearAdsOverride()
        {
            _hasExternalAdsOverride = false;
            _externalAdsOverride = 0f;
        }

        public void SetExternalFlickerMultiplier(float multiplier01)
        {
            _externalFlickerMultiplier = Mathf.Clamp01(
                float.IsNaN(multiplier01) || float.IsInfinity(multiplier01) ? 1f : multiplier01);
        }

        public void SetWallProximityBounce(float proximity01, float forwardOffsetMeters = -1f)
        {
            _hasManualWallProximityOverride = true;
            ApplyWallProximityValues(proximity01, forwardOffsetMeters);
        }

        public void ClearManualWallProximityOverride()
        {
            _hasManualWallProximityOverride = false;
        }

        private void ApplyAutoWallProximityBounce(float proximity01, float forwardOffsetMeters)
        {
            if (_hasManualWallProximityOverride)
                return;

            ApplyWallProximityValues(proximity01, forwardOffsetMeters);
        }

        private void ApplyWallProximityValues(float proximity01, float forwardOffsetMeters)
        {
            _wallProximityBounceFactor = (float.IsNaN(proximity01) || float.IsInfinity(proximity01))
                ? 0.25f
                : Mathf.Clamp01(proximity01);

            if (float.IsNaN(forwardOffsetMeters) || float.IsInfinity(forwardOffsetMeters) || forwardOffsetMeters <= 0f)
                _bounceForwardDistanceOverride = -1f;
            else
                _bounceForwardDistanceOverride = Mathf.Clamp(forwardOffsetMeters, 0.18f, Mathf.Max(0.20f, _bounceForwardOffsetMeters));
        }

        public void SetBounceFillSuppressed(bool suppressed)
        {
            _bounceSuppressedForRemote = suppressed;
            if (suppressed && _bounceFillLight != null && _bounceFillLight.enabled)
                _bounceFillLight.enabled = false;
        }

        public void TriggerRecoilKick(float pitchKickDegrees, float yawKickDegrees = 0f)
        {
            bool reducedMotion = _disableFlickerAccessibility
                || (_cameraDynamics != null && _cameraDynamics.CameraMotionScale <= 0.0001f);
            _dynamics.TriggerRecoilKick(pitchKickDegrees, yawKickDegrees, reducedMotion);
        }

        public void ResetRotationSmoothing()
        {
            _rotationInitialized = false;
        }

        public void SetRemotePlayerMode(bool isRemote)
        {
            _isRemotePlayerRig = isRemote;
            if (isRemote && _activeLocalController == this)
                _activeLocalController = null;
            else if (!isRemote && isActiveAndEnabled)
                _activeLocalController = this;

            _dustMotesPresenter?.SetLocalPlayer(!isRemote);
            if (_spotLight != null)
            {
                if (isRemote)
                    _spotLight.shadows = LightShadows.None;
                CoopLightingController.Instance?.RegisterPlayerFlashlight(_spotLight, isLocalPlayer: !isRemote);
            }
        }

        public void SyncRoutedPoseIfNeeded(Transform activeSocket, float dt)
        {
            if (_lightTransform == null)
                return;

            _externalSocketTransform = activeSocket;
            if (_rotationInitialized && _lastPoseTickFrame == Time.frameCount && _lastExternalSocket == activeSocket)
                return;

            UpdateRigPose(dt, _lastEvaluatedAds01, _lastEvaluatedReduceMotion);
        }

        public void SetExternalSocketRouter(Transform targetSocket, bool routerOwnsVolumetricCones, bool forceLightOff = false)
        {
            _externalSocketTransform = targetSocket;
            _routerOwnsVolumetricCones = routerOwnsVolumetricCones;
            _externalForceLightOff = forceLightOff;
            if (_routerOwnsVolumetricCones && _coneRenderer != null && _coneRenderer.enabled)
                _coneRenderer.enabled = false;
            if (_externalForceLightOff && _spotLight != null && _spotLight.enabled)
                _spotLight.enabled = false;
            if (_externalForceLightOff && _bounceFillLight != null && _bounceFillLight.enabled)
                _bounceFillLight.enabled = false;
        }

        public void ClearExternalSocketRouter()
        {
            _externalSocketTransform = null;
            _routerOwnsVolumetricCones = false;
            _externalForceLightOff = false;
        }

        public void TickFlashlight(float dt)
        {
            if (dt > 0f && !float.IsNaN(dt) && !float.IsInfinity(dt))
                _simTime += dt;

            ApplyEvaluatedState(dt);
        }

        private void ApplyEvaluatedState(float dt)
        {
            if (_spotLight == null || _lightTransform == null)
                return;

            float adsAmount01 = _hasExternalAdsOverride
                ? _externalAdsOverride
                : (_playerController != null ? _playerController.CurrentAdsAmount : 0f);
            bool reduceFlicker = _disableFlickerAccessibility
                || (_cameraDynamics != null && _cameraDynamics.CameraMotionScale <= 0.0001f);

            FlashlightOutputState state = _domain.Evaluate(_simTime, adsAmount01, reduceFlicker);
            _lastOutput = state;
            _lastEvaluatedAds01 = adsAmount01;
            _lastEvaluatedReduceMotion = reduceFlicker;

            UpdateRigPose(dt, adsAmount01, reduceFlicker);

            float effectiveMultiplier = state.IntensityMultiplier * _externalFlickerMultiplier;
            bool allowLight = state.IsEnabled && !_externalForceLightOff;

            if (allowLight && _enableBeamOcclusionClamp)
            {
                float castDist = Mathf.Max(1.0f, _nominalConeLengthMeters);
                int hitCount = Physics.SphereCastNonAlloc(
                    _lightTransform.position,
                    _beamCastRadius,
                    _lightTransform.forward,
                    _beamClampHits,
                    castDist,
                    _resolvedOcclusionMask,
                    QueryTriggerInteraction.Ignore);

                bool foundHit = false;
                float closestDist = float.MaxValue;
                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = _beamClampHits[i].collider;
                    float dist = _beamClampHits[i].distance;
                    if (col == null || dist <= 0.001f)
                        continue;
                    if (_ownerRootTransform != null && col.transform.IsChildOf(_ownerRootTransform))
                        continue;

                    if (dist < closestDist)
                    {
                        closestDist = dist;
                        foundHit = true;
                    }
                }

                _lastBeamClampOutput = _beamClampState.Step(closestDist, foundHit, _nominalConeLengthMeters, dt);
                ApplyAutoWallProximityBounce(
                    _lastBeamClampOutput.WallProximityBounce01,
                    _lastBeamClampOutput.SafeBounceForwardOffsetMeters);
            }
            else if (!_enableBeamOcclusionClamp)
            {
                _lastBeamClampOutput = BeamClampOutput.Unclamped(_nominalConeLengthMeters);
            }

            _spotLight.enabled = allowLight;
            _spotLight.spotAngle = state.SpotAngleDegrees;
            _spotLight.innerSpotAngle = state.SpotAngleDegrees * 0.40f;
            _spotLight.range = state.RangeMeters;
            _spotLight.intensity = allowLight ? _baseIntensity * effectiveMultiplier : 0f;
            _spotLight.color = _beamColor;

            if (_bounceFillLight != null && _bounceFillTransform != null)
            {
                bool bounceOn = allowLight
                    && _enableBounceFillLight
                    && _bounceAllowedByQuality
                    && !_bounceSuppressedForRemote
                    && _bounceBaseIntensity > 0.001f;

                if (_bounceFillLight.enabled != bounceOn)
                    _bounceFillLight.enabled = bounceOn;

                if (bounceOn)
                {
                    float adsSpillScale = Mathf.Lerp(1.0f, 0.72f, adsAmount01);
                    float baseBounce = Mathf.Lerp(_bounceBaseIntensity, _bounceMaxWallBoostIntensity, _wallProximityBounceFactor);
                    _bounceFillLight.intensity = baseBounce * adsSpillScale * effectiveMultiplier;
                    _bounceFillLight.range = _bounceRangeMeters;
                    _bounceFillLight.color = _bounceTint;
                    float resolvedOffset = _bounceForwardDistanceOverride > 0f
                        ? _bounceForwardDistanceOverride
                        : _bounceForwardOffsetMeters;
                    _bounceFillTransform.localPosition = new Vector3(0f, 0f, resolvedOffset);
                }
            }

            if (_volumetricLight != null)
            {
                _volumetricLight.Anisotropy = _volumetricAnisotropy;
                _volumetricLight.Scattering = allowLight ? _volumetricBaseScattering * state.VolumetricScatter * _externalFlickerMultiplier : 0f;
                _volumetricLight.Radius = _volumetricRadius;
            }

            if (_coneRenderer != null)
            {
                bool coneVisible = allowLight && !_routerOwnsVolumetricCones && _volumetricConeIntensity > 0.0001f;
                _coneRenderer.enabled = coneVisible;
                if (coneVisible && _coneMpb != null)
                {
                    float scaleZ = _lastBeamClampOutput.LengthScaleFactor > 0.001f
                        ? _lastBeamClampOutput.LengthScaleFactor
                        : 1.0f;
                    float uvMax = _lastBeamClampOutput.ClampUvMax > 0.001f
                        ? _lastBeamClampOutput.ClampUvMax
                        : 1.0f;
                    _coneRenderer.transform.localScale = new Vector3(1f, 1f, scaleZ);

                    float coneIntensity = _volumetricConeIntensity * effectiveMultiplier * Mathf.Lerp(0.85f, 1.15f, state.VolumetricScatter);
                    _coneMpb.SetColor(ConeColorId, _beamColor);
                    _coneMpb.SetFloat(ConeIntensityId, coneIntensity);
                    _coneMpb.SetFloat(ConeIsFirstPersonId, 1.0f);
                    _coneMpb.SetFloat(ConeClampUvMaxId, uvMax);
                    _coneRenderer.SetPropertyBlock(_coneMpb);
                }
            }

            _dustMotesPresenter?.SetState(
                allowLight && _enableDustMotes && !_isRemotePlayerRig,
                effectiveMultiplier,
                _lastBeamClampOutput.ClampedLengthMeters,
                _activeQualityPreset);

            if (_viewModelCameraRig != null && !_isRemotePlayerRig)
            {
                _viewModelCameraRig.SetFlashlightBounceContribution(
                    allowLight ? Mathf.Clamp01(effectiveMultiplier) : 0f,
                    _wallProximityBounceFactor);
            }
        }

        private void UpdateRigPose(float dt, float adsAmount01, bool reducedMotion)
        {
            _lastPoseTickFrame = Time.frameCount;

            if (!_hasLastRootPosition)
            {
                _lastRootPosition = transform.position;
                _hasLastRootPosition = true;
                _smoothedMoveSpeed01 = 0f;
            }
            else if (dt > 0.0001f && !float.IsNaN(dt) && !float.IsInfinity(dt))
            {
                float rawSpeed01 = Mathf.Clamp01((transform.position - _lastRootPosition).magnitude / (dt * 6.0f));
                _lastRootPosition = transform.position;
                _smoothedMoveSpeed01 = Mathf.Lerp(
                    _smoothedMoveSpeed01,
                    rawSpeed01,
                    1f - Mathf.Exp(-10f * Mathf.Min(dt, 0.05f)));
            }

            Vector3 targetWorldPos;
            Quaternion targetWorldRot;

            if (_externalSocketTransform != null)
            {
                if (_lastExternalSocket != _externalSocketTransform)
                {
                    _rotationInitialized = false;
                    _lastExternalSocket = _externalSocketTransform;
                }

                targetWorldPos = _externalSocketTransform.position;
                targetWorldRot = _externalSocketTransform.rotation;
            }
            else
            {
                _lastExternalSocket = null;
                Transform aimSource = _playerCamera != null ? _playerCamera.transform : transform;
                targetWorldPos = aimSource.TransformPoint(_cameraLocalOffset);
                targetWorldRot = aimSource.rotation;
            }

            if (!_rotationInitialized || dt <= 0f || (_externalSocketTransform != null && !_enableRoutedSocketLag))
            {
                _currentWorldRotation = targetWorldRot;
                _rotationInitialized = true;
            }
            else
            {
                float effectiveRate = _externalSocketTransform != null
                    ? TacticalFlashlightDynamicsState.ResolveEffectiveLagRate(adsAmount01, _isRemotePlayerRig)
                    : Mathf.Max(1f, _angularLagRate);

                float alpha = TacticalFlashlightDynamicsState.ComputeSlerpAlpha(dt, effectiveRate);
                _currentWorldRotation = Quaternion.Slerp(_currentWorldRotation, targetWorldRot, alpha);

                if (_externalSocketTransform != null)
                {
                    float maxDev = TacticalFlashlightDynamicsState.ResolveMaxDeviationDegrees(adsAmount01, _isRemotePlayerRig);
                    float currentDev = Quaternion.Angle(targetWorldRot, _currentWorldRotation);
                    if (currentDev > maxDev && currentDev > 0.0001f)
                    {
                        float pullT = 1f - (maxDev / currentDev);
                        _currentWorldRotation = Quaternion.Slerp(_currentWorldRotation, targetWorldRot, pullT);
                    }
                }
            }

            bool applySway = _enableMicroSway && _swayScale > 0.001f
                && (_externalSocketTransform != null || _smoothedMoveSpeed01 > 0.01f);
            FlashlightSwayAngles angles = _dynamics.StepAndEvaluateOffsets(
                dt,
                adsAmount01,
                _smoothedMoveSpeed01,
                reducedMotion || !applySway);

            Quaternion finalWorldRot = _currentWorldRotation
                * Quaternion.Euler(angles.PitchDegrees * _swayScale, angles.YawDegrees * _swayScale, 0f);
            _lightTransform.SetPositionAndRotation(targetWorldPos, finalWorldRot);
        }

        private void EnsureLightRigAndCookie()
        {
            if (_spotLight == null)
            {
                var lightGo = new GameObject("TacticalFlashlightSpot");
                Transform parent = _playerCamera != null ? _playerCamera.transform : transform;
                lightGo.transform.SetParent(parent, false);
                lightGo.transform.localPosition = _cameraLocalOffset;
                lightGo.transform.localRotation = Quaternion.identity;
                _spotLight = lightGo.AddComponent<Light>();
            }

            _lightTransform = _spotLight.transform;
            _spotLight.type = LightType.Spot;
            _spotLight.shadows = _isRemotePlayerRig ? LightShadows.None : LightShadows.Soft;
            _spotLight.shadowBias = DefaultShadowBias;
            _spotLight.shadowNormalBias = DefaultShadowNormalBias;
            _spotLight.shadowNearPlane = DefaultShadowNearPlane;
            _spotLight.renderMode = LightRenderMode.Auto;
            _spotLight.color = _beamColor;
            _spotLight.cullingMask &= ~(1 << CoopViewModelCameraSetup.ResolveViewModelLayer());
            CoopDualRigLayers.EnsureInitialized();
            if (CoopDualRigLayers.FpViewModelLayer >= 0)
                _spotLight.cullingMask &= ~CoopDualRigLayers.FpViewModelMask;

            if (_cookieTexture == null)
                _cookieTexture = CoopFlashlightCookieFactory.CreateTacticalCookie();
            _spotLight.cookie = _cookieTexture;

            GameObject lightObj = _spotLight.gameObject;
            _urpLightData = lightObj.GetComponent<UniversalAdditionalLightData>();
            if (_urpLightData == null)
                _urpLightData = lightObj.AddComponent<UniversalAdditionalLightData>();
            if (Application.isPlaying)
                _urpLightData.additionalLightsShadowResolutionTier = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh;
            _volumetricLight = lightObj.GetComponent<VolumetricAdditionalLight>();
            if (_volumetricLight == null)
                _volumetricLight = lightObj.AddComponent<VolumetricAdditionalLight>();

            _volumetricLight.Anisotropy = _volumetricAnisotropy;
            _volumetricLight.Scattering = _volumetricBaseScattering;
            _volumetricLight.Radius = _volumetricRadius;

            _ownerRootTransform = _playerController != null ? _playerController.transform : transform.root;
            int mask = _beamOcclusionMask.value;
            mask &= ~(1 << 2); // Ignore Raycast
            mask &= ~(1 << CoopViewModelCameraSetup.ResolveViewModelLayer());
            if (CoopDualRigLayers.FpViewModelLayer >= 0)
                mask &= ~CoopDualRigLayers.FpViewModelMask;
            if (CoopDualRigLayers.TpLocalBodyLayer >= 0)
                mask &= ~CoopDualRigLayers.TpLocalBodyMask;
            _resolvedOcclusionMask = mask;

            EnsureVolumetricCone();
            EnsureBounceFillLight();
            EnsureDustMotesPresenter();
            CoopLightingController.Instance?.RegisterPlayerFlashlight(_spotLight, isLocalPlayer: !_isRemotePlayerRig);
        }

        private void EnsureDustMotesPresenter()
        {
            if (_lightTransform == null)
                return;

            if (_dustMotesPresenter == null)
            {
                _dustMotesPresenter = GetComponent<CoopFlashlightDustMotesPresenter>();
                if (_dustMotesPresenter == null)
                    _dustMotesPresenter = gameObject.AddComponent<CoopFlashlightDustMotesPresenter>();
            }

            _dustMotesPresenter.Configure(_lightTransform, isLocalPlayer: !_isRemotePlayerRig);
        }

        private void EnsureBounceFillLight()
        {
            if (_lightTransform == null || _spotLight == null)
                return;

            Transform existing = _lightTransform.Find("TacticalFlashlightBounce");
            GameObject bounceGo;
            if (existing != null)
            {
                bounceGo = existing.gameObject;
            }
            else if (_bounceFillLight != null)
            {
                bounceGo = _bounceFillLight.gameObject;
                if (bounceGo.transform.parent != _lightTransform)
                    bounceGo.transform.SetParent(_lightTransform, false);
            }
            else
            {
                bounceGo = new GameObject("TacticalFlashlightBounce");
                bounceGo.transform.SetParent(_lightTransform, false);
            }

            _bounceFillTransform = bounceGo.transform;
            _bounceFillTransform.localPosition = new Vector3(0f, 0f, _bounceForwardOffsetMeters);
            _bounceFillTransform.localRotation = Quaternion.identity;

            if (!bounceGo.TryGetComponent<Light>(out _bounceFillLight))
                _bounceFillLight = bounceGo.AddComponent<Light>();

            _bounceFillLight.type = LightType.Point;
            _bounceFillLight.shadows = LightShadows.None;
            _bounceFillLight.renderMode = LightRenderMode.Auto;
            _bounceFillLight.range = _bounceRangeMeters;
            _bounceFillLight.color = _bounceTint;
            _bounceFillLight.cullingMask = _spotLight.cullingMask;

            if (bounceGo.GetComponent<UniversalAdditionalLightData>() == null)
                bounceGo.AddComponent<UniversalAdditionalLightData>();
        }

        public void SetVolumetricConeMaterial(Material material)
        {
            _volumetricConeMaterial = material;
            if (_coneRenderer != null && material != null)
                _coneRenderer.sharedMaterial = material;
        }

        private void EnsureVolumetricCone()
        {
            if (_lightTransform == null)
                return;

            if (_coneMpb == null)
                _coneMpb = new MaterialPropertyBlock();

            Transform existing = _lightTransform.Find("FlashlightVolumetricCone");
            GameObject coneGo = existing != null ? existing.gameObject : new GameObject("FlashlightVolumetricCone");
            if (existing == null)
                coneGo.transform.SetParent(_lightTransform, false);

            coneGo.layer = CoopThirdPersonRigController.DefaultWorldLayer;
            coneGo.transform.localPosition = Vector3.zero;
            coneGo.transform.localRotation = Quaternion.identity;
            coneGo.transform.localScale = Vector3.one;

            _coneMeshFilter = coneGo.GetComponent<MeshFilter>();
            if (_coneMeshFilter == null)
                _coneMeshFilter = coneGo.AddComponent<MeshFilter>();
            _coneRenderer = coneGo.GetComponent<MeshRenderer>();
            if (_coneRenderer == null)
                _coneRenderer = coneGo.AddComponent<MeshRenderer>();

            if (_coneMeshFilter.sharedMesh == null)
            {
                _runtimeConeMesh = BuildVolumetricConeMesh();
                _coneMeshFilter.sharedMesh = _runtimeConeMesh;
            }

            if (_volumetricConeMaterial != null)
            {
                _coneRenderer.sharedMaterial = _volumetricConeMaterial;
            }
            else if (_coneRenderer.sharedMaterial == null)
            {
                Shader coneShader = Shader.Find("LastSignal/FlashlightCone") ?? Shader.Find("Universal Render Pipeline/Unlit");
                if (coneShader != null)
                {
                    _runtimeConeMaterial = new Material(coneShader) { name = "M_FlashlightCone_Runtime" };
                    _coneRenderer.sharedMaterial = _runtimeConeMaterial;
                }
            }

            _coneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _coneRenderer.receiveShadows = false;
            _coneRenderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            _coneRenderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            _coneRenderer.allowOcclusionWhenDynamic = false;
        }

        public static Mesh BuildVolumetricConeMesh(
            float length = 8.0f,
            float nearRadius = 0.028f,
            float farRadius = 1.45f,
            int radialSegments = 32,
            int lengthSegments = 6)
        {
            var mesh = new Mesh { name = "FlashlightVolumetricConeMesh" };
            int ringVerts = radialSegments + 1;
            int lengthRings = lengthSegments + 1;
            var verts = new Vector3[lengthRings * ringVerts];
            var normals = new Vector3[lengthRings * ringVerts];
            var uvs = new Vector2[lengthRings * ringVerts];
            var tris = new int[lengthSegments * radialSegments * 6];

            float slopeZ = -(farRadius - nearRadius) / Mathf.Max(0.01f, length - 0.02f);
            for (int l = 0; l <= lengthSegments; l++)
            {
                float v = l / (float)lengthSegments;
                float z = Mathf.Lerp(0.02f, length, v);
                float radius = Mathf.Lerp(nearRadius, farRadius, v);
                int rowOffset = l * ringVerts;

                for (int i = 0; i <= radialSegments; i++)
                {
                    float u = i / (float)radialSegments;
                    float angle = u * Mathf.PI * 2f;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    Vector3 n = new Vector3(cos, sin, slopeZ).normalized;

                    int idx = rowOffset + i;
                    verts[idx] = new Vector3(cos * radius, sin * radius, z);
                    normals[idx] = n;
                    uvs[idx] = new Vector2(u, v);
                }
            }

            int triCursor = 0;
            for (int l = 0; l < lengthSegments; l++)
            {
                int rowA = l * ringVerts;
                int rowB = (l + 1) * ringVerts;

                for (int i = 0; i < radialSegments; i++)
                {
                    int a = rowA + i;
                    int b = a + 1;
                    int c = rowB + i;
                    int d = c + 1;

                    tris[triCursor + 0] = a;
                    tris[triCursor + 1] = c;
                    tris[triCursor + 2] = b;
                    tris[triCursor + 3] = b;
                    tris[triCursor + 4] = c;
                    tris[triCursor + 5] = d;
                    triCursor += 6;
                }
            }

            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CacheOptionalDependencies()
        {
            if (_playerController == null)
                _playerController = GetComponent<CoopPlayerController>();
            if (_playerCamera == null)
                _playerCamera = _playerController != null && _playerController.ViewCamera != null
                    ? _playerController.ViewCamera
                    : GetComponentInChildren<Camera>();
            if (_cameraDynamics == null)
                _cameraDynamics = GetComponent<CoopCameraDynamicsPresenter>();
            if (_audioDirector == null)
                _audioDirector = GetComponent<CoopPriorityAudioDirector>()
                    ?? GetComponentInChildren<CoopPriorityAudioDirector>();
            if (_viewModelCameraRig == null)
                _viewModelCameraRig = GetComponent<CoopViewModelCameraRig>()
                    ?? GetComponentInChildren<CoopViewModelCameraRig>();
        }

        private void BindToggleAction()
        {
            InputAction action = _toggleFlashlightAction != null ? _toggleFlashlightAction.action : null;
            if (action == null)
            {
                if (_runtimeToggleAction == null)
                {
                    _runtimeToggleAction = new InputAction("ToggleFlashlight", InputActionType.Button);
                    _runtimeToggleAction.AddBinding("<Keyboard>/f");
                    _runtimeToggleAction.AddBinding("<Gamepad>/dpad/up");
                }
                action = _runtimeToggleAction;
            }

            action.performed -= _onTogglePerformed;
            action.performed += _onTogglePerformed;
            if (!action.enabled)
                action.Enable();
        }

        private void UnbindToggleAction()
        {
            InputAction action = _toggleFlashlightAction != null ? _toggleFlashlightAction.action : _runtimeToggleAction;
            if (action == null)
                return;

            action.performed -= _onTogglePerformed;
            if (ReferenceEquals(action, _runtimeToggleAction) && action.enabled)
                action.Disable();
        }

        private void HandleToggleActionPerformed(InputAction.CallbackContext context)
        {
            if (!context.performed)
                return;

            TryToggle(_simTime);
        }

        private void HandleSpatialImpulseTriggered(SpatialImpulseKind kind, Vector3 worldPos)
        {
            if (kind == SpatialImpulseKind.SignalHuskRoar || kind == SpatialImpulseKind.HowlerScream)
            {
                TriggerFault(FlashlightFaultKind.BossRoarSurge, _simTime);
                TriggerRecoilKick(-1.4f, 0.55f);
            }
        }

        private void PlayToggleClickCue()
        {
            if (_toggleClickClip == null)
                return;

            if (_clickAudioSource != null)
            {
                _clickAudioSource.PlayOneShot(_toggleClickClip, _clickVolume);
                return;
            }

            if (_audioDirector != null)
            {
                _audioDirector.PlayClip(
                    AudioPriorityTier.CombatFeedback,
                    _toggleClickClip,
                    transform.position,
                    spatial: false,
                    baseVolume: _clickVolume,
                    basePitch: 1.0f,
                    pitchVariation: 0.04f,
                    fallbackDurationSeconds: 0.08f,
                    cueKey: "FlashlightToggle");
            }
        }
    }
}
