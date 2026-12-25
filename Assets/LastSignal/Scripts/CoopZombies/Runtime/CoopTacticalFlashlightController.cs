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
        public const float DefaultBaseIntensity = 210f;
        public const float DefaultVolumetricAnisotropy = 0.65f;
        public const float DefaultVolumetricBaseScattering = 1.15f;
        public const float DefaultVolumetricRadius = 0.35f;
        public const float DefaultConeBaseIntensity = 0.85f;

        private static readonly int ConeColorId = Shader.PropertyToID("_Color");
        private static readonly int ConeIntensityId = Shader.PropertyToID("_Intensity");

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
        [SerializeField] private Color _beamColor = new Color(1.0f, 0.949f, 0.863f, 1.0f); // #FFF2DC
        [SerializeField, Range(-1f, 1f)] private float _volumetricAnisotropy = DefaultVolumetricAnisotropy;
        [SerializeField, Range(0f, 16f)] private float _volumetricBaseScattering = DefaultVolumetricBaseScattering;
        [SerializeField, Range(0f, 1f)] private float _volumetricRadius = DefaultVolumetricRadius;
        [SerializeField] private Material _volumetricConeMaterial;
        [SerializeField, Range(0f, 1.5f)] private float _volumetricConeIntensity = DefaultConeBaseIntensity;
        [SerializeField] private bool _disableFlickerAccessibility;
        [SerializeField] private bool _startEnabled = true;

        private readonly TacticalFlashlightDomain _domain = new TacticalFlashlightDomain();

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
            CacheOptionalDependencies();
            EnsureLightRigAndCookie();
            _onTogglePerformed = HandleToggleActionPerformed;
            _onSpatialImpulseTriggered = HandleSpatialImpulseTriggered;
            TickFlashlight(0f);
        }

        private void OnEnable()
        {
            _activeLocalController = this;
            BindToggleAction();
            CoopSpatialCameraImpulseDirector.ImpulseTriggered += _onSpatialImpulseTriggered;
            CoopLightingController.Instance?.RegisterPlayerFlashlight(_spotLight, isLocalPlayer: true);
        }

        private void OnDisable()
        {
            CoopLightingController.Instance?.UnregisterPlayerFlashlight(_spotLight);
            UnbindToggleAction();
            CoopSpatialCameraImpulseDirector.ImpulseTriggered -= _onSpatialImpulseTriggered;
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
            if (_spotLight == null)
                return;

            FlashlightQualitySpec spec = ArenaLightingDomain.GetFlashlightQualitySpec(preset, isLocalPlayer: true);
            _spotLight.shadows = spec.ShadowsEnabled ? LightShadows.Soft : LightShadows.None;
            if (_volumetricLight != null)
                _volumetricLight.enabled = spec.VolumetricFogEnabled;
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

        public void SetExternalSocketRouter(Transform targetSocket, bool routerOwnsVolumetricCones, bool forceLightOff = false)
        {
            _externalSocketTransform = targetSocket;
            _routerOwnsVolumetricCones = routerOwnsVolumetricCones;
            _externalForceLightOff = forceLightOff;
            if (_routerOwnsVolumetricCones && _coneRenderer != null && _coneRenderer.enabled)
                _coneRenderer.enabled = false;
            if (_externalForceLightOff && _spotLight != null && _spotLight.enabled)
                _spotLight.enabled = false;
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

            UpdateRigPose(dt);

            float effectiveMultiplier = state.IntensityMultiplier * _externalFlickerMultiplier;
            bool allowLight = state.IsEnabled && !_externalForceLightOff;

            _spotLight.enabled = allowLight;
            _spotLight.spotAngle = state.SpotAngleDegrees;
            _spotLight.innerSpotAngle = state.SpotAngleDegrees * 0.40f;
            _spotLight.range = state.RangeMeters;
            _spotLight.intensity = allowLight ? _baseIntensity * effectiveMultiplier : 0f;
            _spotLight.color = _beamColor;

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
                    float coneIntensity = _volumetricConeIntensity * effectiveMultiplier * Mathf.Lerp(0.85f, 1.15f, state.VolumetricScatter);
                    _coneMpb.SetColor(ConeColorId, _beamColor);
                    _coneMpb.SetFloat(ConeIntensityId, coneIntensity);
                    _coneRenderer.SetPropertyBlock(_coneMpb);
                }
            }
        }

        private void UpdateRigPose(float dt)
        {
            if (_externalSocketTransform != null)
            {
                _lightTransform.SetPositionAndRotation(_externalSocketTransform.position, _externalSocketTransform.rotation);
                _currentWorldRotation = _externalSocketTransform.rotation;
                _rotationInitialized = true;
                return;
            }

            Transform aimSource = _playerCamera != null ? _playerCamera.transform : transform;
            Vector3 targetWorldPos = aimSource.TransformPoint(_cameraLocalOffset);
            Quaternion targetWorldRot = aimSource.rotation;

            _lightTransform.position = targetWorldPos;

            if (!_rotationInitialized || dt <= 0f)
            {
                _currentWorldRotation = targetWorldRot;
                _rotationInitialized = true;
            }
            else
            {
                float decay = 1f - Mathf.Exp(-Mathf.Max(1f, _angularLagRate) * dt);
                _currentWorldRotation = Quaternion.Slerp(_currentWorldRotation, targetWorldRot, decay);
            }

            _lightTransform.rotation = _currentWorldRotation;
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
            _spotLight.shadows = LightShadows.Soft;
            _spotLight.shadowBias = 0.05f;
            _spotLight.shadowNormalBias = 0.40f;
            _spotLight.shadowNearPlane = 0.35f;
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
            EnsureVolumetricCone();
            CoopLightingController.Instance?.RegisterPlayerFlashlight(_spotLight, isLocalPlayer: true);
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
            coneGo.transform.localRotation = Quaternion.Euler(0f, -2.5f, 0f);
            coneGo.transform.localScale = Vector3.one;

            _coneMeshFilter = coneGo.GetComponent<MeshFilter>();
            if (_coneMeshFilter == null)
                _coneMeshFilter = coneGo.AddComponent<MeshFilter>();
            _coneRenderer = coneGo.GetComponent<MeshRenderer>();
            if (_coneRenderer == null)
                _coneRenderer = coneGo.AddComponent<MeshRenderer>();

            if (_coneMeshFilter.sharedMesh == null)
            {
                _runtimeConeMesh = BuildVolumetricConeMesh(length: 7.5f, nearRadius: 0.022f, farRadius: 1.15f, radialSegments: 24);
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

        private static Mesh BuildVolumetricConeMesh(float length, float nearRadius, float farRadius, int radialSegments)
        {
            var mesh = new Mesh { name = "FlashlightVolumetricConeMesh" };
            int ringVerts = radialSegments + 1;
            var verts = new Vector3[ringVerts * 2];
            var normals = new Vector3[ringVerts * 2];
            var uvs = new Vector2[ringVerts * 2];
            var tris = new int[radialSegments * 6];

            float slopeZ = -(farRadius - nearRadius) / Mathf.Max(0.01f, length);
            for (int i = 0; i <= radialSegments; i++)
            {
                float u = i / (float)radialSegments;
                float angle = u * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                Vector3 n = new Vector3(cos, sin, slopeZ).normalized;

                int nearIdx = i;
                int farIdx = ringVerts + i;
                verts[nearIdx] = new Vector3(cos * nearRadius, sin * nearRadius, 0.05f);
                verts[farIdx] = new Vector3(cos * farRadius, sin * farRadius, 0.05f + length);
                normals[nearIdx] = n;
                normals[farIdx] = n;
                uvs[nearIdx] = new Vector2(u, 0f);
                uvs[farIdx] = new Vector2(u, 1f);
            }

            for (int i = 0; i < radialSegments; i++)
            {
                int t = i * 6;
                int a = i;
                int b = i + 1;
                int c = ringVerts + i;
                int d = ringVerts + i + 1;

                tris[t + 0] = a;
                tris[t + 1] = c;
                tris[t + 2] = b;
                tris[t + 3] = b;
                tris[t + 4] = c;
                tris[t + 5] = d;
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
                TriggerFault(FlashlightFaultKind.BossRoarSurge, _simTime);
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
