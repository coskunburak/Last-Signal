using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC muzzle-projected physical crosshair controller (S-CHAR-05).
    /// Runs in LateUpdate after procedural ViewModel & Two-Bone IK updates, casts a single
    /// pre-allocated Physics.RaycastNonAlloc from WeaponSocketAuthoring.Muzzle, projects into
    /// Main Camera viewport space through CrosshairProjectionDomain (tanh soft-knee deadzone +
    /// ADS convergence), and drives the 4-bar HUD crosshair with 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(60)]
    [DisallowMultipleComponent]
    public sealed class CoopPhysicalCrosshairController : MonoBehaviour
    {
        public const float MaxRaycastDistanceMeters = 45f;
        public const float FallbackAimDistanceMeters = 25f;
        public const float MinWallClampDistanceMeters = 2.5f;
        public const int DefaultAimLayerMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

        [Header("Scene & Weapon Bindings")]
        [SerializeField] private Camera _mainCamera;
        [SerializeField] private Transform _muzzleTransform;
        [SerializeField] private ViewModelMotionProfile _activeProfile;
        [SerializeField] private LayerMask _aimLayerMask = DefaultAimLayerMask;

        [Header("HUD Crosshair Widgets")]
        [SerializeField] private RectTransform _crosshairRoot;
        [SerializeField] private CanvasGroup _crosshairCanvasGroup;
        [SerializeField] private RectTransform _topBar;
        [SerializeField] private RectTransform _bottomBar;
        [SerializeField] private RectTransform _leftBar;
        [SerializeField] private RectTransform _rightBar;
        [SerializeField] private RectTransform _canvasRect;

        private readonly RaycastHit[] _muzzleHitBuffer = new RaycastHit[1];
        private readonly CrosshairProjectionConfig _fallbackConfig = CrosshairProjectionConfig.CreateDefault();

        private SpringDamperFloat _offsetXSpring;
        private SpringDamperFloat _offsetYSpring;
        private SpringDamperFloat _spreadSpring;

        private float _adsAlpha;
        private float _normalizedMoveSpeed;
        private bool _isGrounded = true;
        private bool _staticCenterMode;
        private bool _isThirdPersonMode;
        private bool _isThirdPersonFreeLook;
        private float _recoilSpreadPixels;
        private int _lastLateUpdateFrame = -1;

        private CoopMetaProfileService _subscribedMetaService;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public Vector3 CurrentAimWorldPoint { get; private set; }
        public Vector2 CurrentScreenOffsetNormalized { get; private set; }
        public float CurrentCrosshairAlpha { get; private set; } = 1f;
        public float CurrentDynamicSpreadPixels { get; private set; } = 8f;
        public bool IsStaticCenterMode => _staticCenterMode;
        public bool IsThirdPersonMode => _isThirdPersonMode;
        public bool HasValidAimPoint { get; private set; }
        public Transform MuzzleTransform => _muzzleTransform;
        public ViewModelMotionProfile ActiveProfile => _activeProfile;

        public bool IsActiveLocalOwner
        {
            get
            {
#if LS_HAS_NGO
                if (!_networkObjectChecked)
                {
                    _cachedNetworkObject = GetComponentInParent<NetworkObject>();
                    _networkObjectChecked = true;
                }
                if (_cachedNetworkObject != null && _cachedNetworkObject.IsSpawned && !_cachedNetworkObject.IsOwner)
                    return false;
#endif
                return true;
            }
        }

        private void Awake()
        {
            if (_mainCamera == null)
                _mainCamera = GetComponentInChildren<Camera>();
            _spreadSpring.Reset(_fallbackConfig.BaseSpreadPixels);
            CurrentDynamicSpreadPixels = _fallbackConfig.BaseSpreadPixels;
            ApplyLocalOwnershipGuard();
        }

        private void OnEnable()
        {
            if (!ApplyLocalOwnershipGuard())
                return;

            SubscribeMetaProfileService();
        }

        private void OnDisable()
        {
            UnsubscribeMetaProfileService();
            ResetCrosshairState();
        }

        private void OnDestroy()
        {
            UnsubscribeMetaProfileService();
            ResetCrosshairState();
        }

#if LS_HAS_NGO
        public void NotifyNetworkDespawn()
        {
            UnsubscribeMetaProfileService();
            ResetCrosshairState();
        }
#endif

        public bool ApplyLocalOwnershipGuard()
        {
            bool localOwner = IsActiveLocalOwner;
            if (!localOwner && enabled)
                enabled = false;
            return localOwner;
        }

        public void ConfigureCamera(Camera mainCamera)
        {
            _mainCamera = mainCamera;
        }

        public void SetAimLayerMask(LayerMask mask)
        {
            _aimLayerMask = mask.value == 0 ? DefaultAimLayerMask : mask.value;
        }

        public void ConfigureHudWidgets(
            RectTransform crosshairRoot,
            CanvasGroup canvasGroup,
            RectTransform topBar,
            RectTransform bottomBar,
            RectTransform leftBar,
            RectTransform rightBar,
            RectTransform canvasRect = null)
        {
            _crosshairRoot = crosshairRoot;
            _crosshairCanvasGroup = canvasGroup;
            _topBar = topBar;
            _bottomBar = bottomBar;
            _leftBar = leftBar;
            _rightBar = rightBar;
            _canvasRect = canvasRect != null
                ? canvasRect
                : (_crosshairRoot != null ? _crosshairRoot.parent as RectTransform : null);

            ApplyHudVisuals();
        }

        public void SetWeaponMuzzle(Transform muzzleTransform, ViewModelMotionProfile profile)
        {
            _muzzleTransform = muzzleTransform;
            _activeProfile = profile;
            _recoilSpreadPixels = 0f;
            float baseSpread = profile != null ? profile.CrosshairBaseSpreadPixels : _fallbackConfig.BaseSpreadPixels;
            _spreadSpring.Reset(baseSpread);
            CurrentDynamicSpreadPixels = baseSpread;
        }

        public void SetStaticCenterMode(bool staticCenter)
        {
            _staticCenterMode = staticCenter;
            if (staticCenter)
            {
                _offsetXSpring.Reset(0f);
                _offsetYSpring.Reset(0f);
                CurrentScreenOffsetNormalized = Vector2.zero;
                ApplyHudVisuals();
            }
        }

        public void SetThirdPersonMode(bool isThirdPerson)
        {
            if (_isThirdPersonMode == isThirdPerson)
                return;

            _isThirdPersonMode = isThirdPerson;
            if (isThirdPerson)
            {
                _offsetXSpring.Reset(0f);
                _offsetYSpring.Reset(0f);
                CurrentScreenOffsetNormalized = Vector2.zero;
                CurrentCrosshairAlpha = _isThirdPersonFreeLook ? 0.35f : 1f;
                ApplyHudVisuals();
            }
            else
            {
                _isThirdPersonFreeLook = false;
                if (IsActiveLocalOwner)
                    TickProjection(0f);
            }
        }

        public void SetThirdPersonFreeLook(bool isFreeLooking)
        {
            if (_isThirdPersonFreeLook == isFreeLooking)
                return;

            _isThirdPersonFreeLook = isFreeLooking;
            if (_isThirdPersonMode)
            {
                CurrentCrosshairAlpha = isFreeLooking ? 0.35f : 1f;
                ApplyHudVisuals();
            }
        }

        public void AddFireSpreadImpulse(float spreadPixels)
        {
            if (float.IsNaN(spreadPixels) || float.IsInfinity(spreadPixels) || spreadPixels <= 0f)
                return;

            float maxSpread = _activeProfile != null
                ? _activeProfile.CrosshairMaxSpreadPixels
                : _fallbackConfig.MaxTotalSpreadPixels;
            _recoilSpreadPixels = Mathf.Min(maxSpread, _recoilSpreadPixels + spreadPixels);
        }

        public void SetLocomotionAndAdsState(float adsAlpha, float normalizedMoveSpeed, bool isGrounded)
        {
            _adsAlpha = Mathf.Clamp01(float.IsNaN(adsAlpha) || float.IsInfinity(adsAlpha) ? 0f : adsAlpha);
            _normalizedMoveSpeed = Mathf.Clamp(float.IsNaN(normalizedMoveSpeed) || float.IsInfinity(normalizedMoveSpeed) ? 0f : normalizedMoveSpeed, 0f, 1.5f);
            _isGrounded = isGrounded;
        }

        public Vector3 ComputeBlendedAimDirection(Vector3 eyeOrigin, Vector3 cameraForward, float adsAlpha)
        {
            Vector3 safeCamFwd = cameraForward.sqrMagnitude > 0.0001f ? cameraForward.normalized : Vector3.forward;
            if (_staticCenterMode || !HasValidAimPoint)
                return safeCamFwd;

            Vector3 toAim = CurrentAimWorldPoint - eyeOrigin;
            if (toAim.sqrMagnitude < 0.0001f)
                return safeCamFwd;

            Vector3 muzzleAimDir = toAim.normalized;
            float hipWeight = _activeProfile != null ? Mathf.Clamp01(_activeProfile.MuzzleAimWeight) : 0.85f;
            float blendWeight = Mathf.Lerp(hipWeight, 1.0f, Mathf.Clamp01(adsAlpha));
            return Vector3.Slerp(safeCamFwd, muzzleAimDir, blendWeight).normalized;
        }

        public void ResetCrosshairState()
        {
            _offsetXSpring.Reset(0f);
            _offsetYSpring.Reset(0f);
            float baseSpread = _activeProfile != null ? _activeProfile.CrosshairBaseSpreadPixels : _fallbackConfig.BaseSpreadPixels;
            _spreadSpring.Reset(baseSpread);
            _recoilSpreadPixels = 0f;
            _adsAlpha = 0f;
            _normalizedMoveSpeed = 0f;
            _isGrounded = true;
            CurrentScreenOffsetNormalized = Vector2.zero;
            CurrentCrosshairAlpha = 1f;
            CurrentDynamicSpreadPixels = baseSpread;
            HasValidAimPoint = false;
            _lastLateUpdateFrame = -1;
            ApplyHudVisuals();
        }

        private void LateUpdate()
        {
            if (!IsActiveLocalOwner)
            {
                enabled = false;
                return;
            }

            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            TickProjection(Time.deltaTime);
        }

        public void TickProjection(float dt)
        {
            if (!IsActiveLocalOwner)
            {
                enabled = false;
                return;
            }

            float clampedDt = Mathf.Clamp(
                (float.IsNaN(dt) || float.IsInfinity(dt)) ? 0f : dt,
                0f,
                GaitCadenceSolver.MaxStepSeconds);

            if (clampedDt > 0f && _recoilSpreadPixels > 0f)
            {
                _recoilSpreadPixels *= Mathf.Exp(-14f * clampedDt);
                if (_recoilSpreadPixels < 0.01f)
                    _recoilSpreadPixels = 0f;
            }

            Vector3 worldPoint;
            float rawViewportX = 0.5f;
            float rawViewportY = 0.5f;

            if (!_isThirdPersonMode && _muzzleTransform != null)
            {
                Vector3 muzzlePos = _muzzleTransform.position;
                Vector3 muzzleFwd = _muzzleTransform.forward;
                if (muzzleFwd.sqrMagnitude > 0.0001f)
                    muzzleFwd.Normalize();
                else
                    muzzleFwd = Vector3.forward;

                int hitCount = Physics.RaycastNonAlloc(
                    muzzlePos,
                    muzzleFwd,
                    _muzzleHitBuffer,
                    MaxRaycastDistanceMeters,
                    _aimLayerMask,
                    QueryTriggerInteraction.Ignore);

                if (hitCount > 0)
                {
                    float hitDist = _muzzleHitBuffer[0].distance;
                    worldPoint = hitDist >= MinWallClampDistanceMeters
                        ? _muzzleHitBuffer[0].point
                        : muzzlePos + muzzleFwd * MinWallClampDistanceMeters;
                }
                else
                {
                    worldPoint = muzzlePos + muzzleFwd * FallbackAimDistanceMeters;
                }

                CurrentAimWorldPoint = worldPoint;
                HasValidAimPoint = true;

                if (_mainCamera != null)
                {
                    Vector3 vp = _mainCamera.WorldToViewportPoint(worldPoint);
                    if (vp.z > 0.01f
                        && !float.IsNaN(vp.x) && !float.IsInfinity(vp.x)
                        && !float.IsNaN(vp.y) && !float.IsInfinity(vp.y))
                    {
                        rawViewportX = vp.x;
                        rawViewportY = vp.y;
                    }
                }
            }
            else if (_mainCamera != null)
            {
                Transform camTr = _mainCamera.transform;
                CurrentAimWorldPoint = camTr.position + camTr.forward * FallbackAimDistanceMeters;
                HasValidAimPoint = true;
            }
            else
            {
                HasValidAimPoint = false;
            }

            CrosshairProjectionConfig cfg = _activeProfile != null
                ? _activeProfile.BuildCrosshairProjectionConfig()
                : _fallbackConfig;

            bool effectiveStaticCenter = _staticCenterMode || _isThirdPersonMode;
            CrosshairProjectionResult evaluated = CrosshairProjectionDomain.Evaluate(
                in cfg,
                rawViewportX,
                rawViewportY,
                _isThirdPersonMode ? 0f : _adsAlpha,
                effectiveStaticCenter,
                _normalizedMoveSpeed,
                _isGrounded,
                _recoilSpreadPixels);

            float smoothHz = _activeProfile != null ? Mathf.Clamp(_activeProfile.CrosshairSmoothHz, 4f, 45f) : 14f;

            if (effectiveStaticCenter)
            {
                _offsetXSpring.Reset(0f);
                _offsetYSpring.Reset(0f);
                CurrentScreenOffsetNormalized = Vector2.zero;
            }
            else if (clampedDt > 0f)
            {
                float sx = _offsetXSpring.Step(evaluated.NormalizedOffsetX, smoothHz, 0.95f, clampedDt);
                float sy = _offsetYSpring.Step(evaluated.NormalizedOffsetY, smoothHz, 0.95f, clampedDt);
                CurrentScreenOffsetNormalized = new Vector2(sx, sy);
            }
            else
            {
                _offsetXSpring.Reset(evaluated.NormalizedOffsetX);
                _offsetYSpring.Reset(evaluated.NormalizedOffsetY);
                CurrentScreenOffsetNormalized = new Vector2(evaluated.NormalizedOffsetX, evaluated.NormalizedOffsetY);
            }

            float targetSpreadPixels = _isThirdPersonMode
                ? Mathf.Max(2.5f, evaluated.DynamicSpreadPixels * Mathf.Lerp(1.0f, 0.30f, _adsAlpha))
                : evaluated.DynamicSpreadPixels;

            CurrentDynamicSpreadPixels = clampedDt > 0f
                ? _spreadSpring.Step(targetSpreadPixels, 20f, 0.90f, clampedDt)
                : targetSpreadPixels;

            CurrentCrosshairAlpha = _isThirdPersonMode
                ? (_isThirdPersonFreeLook ? 0.35f : 1f)
                : evaluated.CrosshairAlpha;
            ApplyHudVisuals();
        }

        private void ApplyHudVisuals()
        {
            if (_crosshairRoot != null)
            {
                if (_staticCenterMode || _isThirdPersonMode)
                {
                    _crosshairRoot.anchoredPosition = Vector2.zero;
                }
                else
                {
                    float refW = 1920f;
                    float refH = 1080f;
                    if (_canvasRect != null)
                    {
                        Rect r = _canvasRect.rect;
                        if (r.width > 1f && r.height > 1f)
                        {
                            refW = r.width;
                            refH = r.height;
                        }
                    }
                    _crosshairRoot.anchoredPosition = new Vector2(
                        CurrentScreenOffsetNormalized.x * refW,
                        CurrentScreenOffsetNormalized.y * refH);
                }
            }

            if (_crosshairCanvasGroup != null)
                _crosshairCanvasGroup.alpha = CurrentCrosshairAlpha;

            float centerOffset = CurrentDynamicSpreadPixels + 4f;
            if (_topBar != null)
                _topBar.anchoredPosition = new Vector2(0f, centerOffset);
            if (_bottomBar != null)
                _bottomBar.anchoredPosition = new Vector2(0f, -centerOffset);
            if (_leftBar != null)
                _leftBar.anchoredPosition = new Vector2(-centerOffset, 0f);
            if (_rightBar != null)
                _rightBar.anchoredPosition = new Vector2(centerOffset, 0f);
        }

        private void SubscribeMetaProfileService()
        {
            CoopMetaProfileService service = CoopMetaProfileService.Instance;
            if (service == null)
                return;

            if (!ReferenceEquals(_subscribedMetaService, service))
            {
                UnsubscribeMetaProfileService();
                _subscribedMetaService = service;
                _subscribedMetaService.AccessibilityChanged += HandleAccessibilityChanged;
            }

            SetStaticCenterMode(_subscribedMetaService.CurrentProfile.Accessibility.StaticCenterCrosshair);
        }

        private void UnsubscribeMetaProfileService()
        {
            if (_subscribedMetaService != null)
            {
                _subscribedMetaService.AccessibilityChanged -= HandleAccessibilityChanged;
                _subscribedMetaService = null;
            }
        }

        private void HandleAccessibilityChanged(AccessibilityProfileSettings settings)
        {
            SetStaticCenterMode(settings.StaticCenterCrosshair);
        }
    }
}
