using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Authoritative Dual-Rig Visibility, Layer &amp; Shadow State Machine (S-CHAR-06.1):
    /// - Enforces Section 3 Truth Matrix across LocalFirstPerson, LocalThirdPersonDebug, RemoteThirdPerson, and DeadOrSpectating
    /// - Caches all FP &amp; TP Renderer arrays in pre-allocated Lists (rebuilt ONLY on Configure or NotifyHierarchyChanged)
    /// - Atomically applies FP_ViewModel / TP_LocalBody / Default layers, ShadowCastingMode, local shadow Z back-offset,
    ///   URP Overlay Camera toggle, and single-source Flashlight routing with 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(56)]
    [DisallowMultipleComponent]
    public sealed class CoopDualRigVisibilityController : MonoBehaviour
    {
        [Header("Dual-Rig Subtree Roots")]
        [SerializeField] private Transform _fpRoot;
        [SerializeField] private Transform _fpSecondaryRoot;
        [SerializeField] private Transform _fpWeaponMountRoot;
        [SerializeField] private Transform _tpRoot;
        [SerializeField] private Transform _tpLocalShadowOffsetTarget;

        [Header("Coupled Stack & Flashlight Router")]
        [SerializeField] private CoopCameraStackConfigurator _cameraStack;
        [SerializeField] private CoopDualRigFlashlightRouter _flashlightRouter;
        [SerializeField] private CoopOverclockUiOverlay _overclockOverlay;

        [Header("Development / Editor Inspection")]
        [SerializeField] private bool _enableF5DebugToggle = true;

        private readonly List<Renderer> _fpRenderers = new List<Renderer>(16);
        private readonly List<Renderer> _fpSecondaryScratch = new List<Renderer>(8);
        private readonly List<Renderer> _tpRenderers = new List<Renderer>(16);

        private CoopFirstPersonAnimationRigDriver _cachedFpArmDriver;
        private DualRigPresentationMode _currentMode = DualRigPresentationMode.LocalFirstPerson;
        private DualRigVisibilityPlan _currentPlan;
        private bool _isLocalOwner = true;
        private bool _isThirdPersonDebugActive;
        private bool _isFirstPersonAdsOverride;
        private bool _isCameraTooCloseHideBody;
        private bool _isDeadOrSpectating;
        private bool _isFlashlightEnabled;
        private bool _hasAppliedState;
        private bool _isRenderPipelineSubscribed;
        private bool _temporarilyVisibleForSceneView;
        private Action<ScriptableRenderContext, Camera> _onBeginCameraRendering;
        private Action<ScriptableRenderContext, Camera> _onEndCameraRendering;

        public DualRigPresentationMode CurrentMode => _currentMode;
        public DualRigVisibilityPlan CurrentPlan => _currentPlan;
        public bool IsLocalOwner => _isLocalOwner;
        public bool IsThirdPersonDebugActive => _isThirdPersonDebugActive;
        public bool IsFirstPersonAdsOverrideActive => _isFirstPersonAdsOverride;
        public bool IsCameraTooCloseHideBody => _isCameraTooCloseHideBody;
        public bool IsThirdPersonPresentationActive => _isThirdPersonDebugActive && !_isFirstPersonAdsOverride;
        public bool IsDeadOrSpectating => _isDeadOrSpectating;
        public bool IsFlashlightEnabled => _isFlashlightEnabled;
        public Transform FpRoot => _fpRoot;
        public Transform FpSecondaryRoot => _fpSecondaryRoot;
        public Transform FpWeaponMountRoot => _fpWeaponMountRoot;
        public Transform TpRoot => _tpRoot;
        public int CachedFpRendererCount => _fpRenderers.Count;
        public int CachedTpRendererCount => _tpRenderers.Count;

        private void Awake()
        {
            CoopDualRigLayers.EnsureInitialized();
            EnsureRenderPipelineDelegates();
            if (_overclockOverlay == null)
                TryGetComponent(out _overclockOverlay);
            _currentPlan = DualRigVisibilityDomain.Resolve(
                _isLocalOwner,
                _isThirdPersonDebugActive,
                _isDeadOrSpectating,
                _isFlashlightEnabled);
        }

        private void OnEnable()
        {
            SubscribeRenderPipelineCallbacks();
        }

        private void Update()
        {
            if (!_isLocalOwner || _isDeadOrSpectating)
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            bool overlayBlocked = _overclockOverlay != null && _overclockOverlay.IsOpen;
            bool togglePressed = !overlayBlocked && kb.vKey.wasPressedThisFrame;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (!togglePressed && _enableF5DebugToggle)
            {
                togglePressed = kb.f5Key.wasPressedThisFrame
                    || (kb.digit5Key.wasPressedThisFrame && !overlayBlocked);
            }
#endif

            if (togglePressed)
                ToggleThirdPersonDebug();
        }

        private void OnDisable()
        {
            UnsubscribeRenderPipelineCallbacks();
            RestoreVisibilityAfterCamera();
            _isThirdPersonDebugActive = false;
            _isFirstPersonAdsOverride = false;
            _isCameraTooCloseHideBody = false;
        }

        private void OnDestroy()
        {
            UnsubscribeRenderPipelineCallbacks();
            RestoreVisibilityAfterCamera();
            _fpRenderers.Clear();
            _fpSecondaryScratch.Clear();
            _tpRenderers.Clear();
        }

        /// <summary>
        /// Temporarily switches 3P ShadowsOnly renderers to ShadowCastingMode.On when rendering Unity Scene View,
        /// so the full 3D survivor remains visible in the Scene viewport while 1P Game camera keeps ShadowsOnly.
        /// Zero steady-state GC allocations.
        /// </summary>
        public void PrepareVisibilityForCamera(Camera cam)
        {
            if (cam == null
                || cam.cameraType != CameraType.SceneView
                || !_hasAppliedState
                || !_currentPlan.TpRigActive
                || _currentPlan.TpShadowPolicy != RigShadowPolicy.ShadowsOnly)
            {
                return;
            }

            _temporarilyVisibleForSceneView = true;
            ApplyShadowPolicy(_tpRenderers, ShadowCastingMode.On, receiveShadows: true);
        }

        /// <summary>
        /// Restores the Game camera shadow policy immediately after Scene View rendering completes.
        /// </summary>
        public void RestoreVisibilityAfterCamera()
        {
            if (!_temporarilyVisibleForSceneView)
                return;

            _temporarilyVisibleForSceneView = false;
            bool hideTpRenderersForCloseWall = _isCameraTooCloseHideBody
                && _currentPlan.TpShadowPolicy == RigShadowPolicy.On
                && !_isFirstPersonAdsOverride;
            ShadowCastingMode tpShadow = hideTpRenderersForCloseWall
                ? ShadowCastingMode.ShadowsOnly
                : ToUnityShadowMode(_currentPlan.TpShadowPolicy);
            bool tpReceiveShadows = !hideTpRenderersForCloseWall && _currentPlan.TpShadowPolicy == RigShadowPolicy.On;
            ApplyShadowPolicy(_tpRenderers, tpShadow, tpReceiveShadows);
        }

        private void EnsureRenderPipelineDelegates()
        {
            if (_onBeginCameraRendering == null)
                _onBeginCameraRendering = (_, cam) => PrepareVisibilityForCamera(cam);
            if (_onEndCameraRendering == null)
                _onEndCameraRendering = (_, _) => RestoreVisibilityAfterCamera();
        }

        private void SubscribeRenderPipelineCallbacks()
        {
#if UNITY_EDITOR
            if (_isRenderPipelineSubscribed)
                return;

            EnsureRenderPipelineDelegates();
            RenderPipelineManager.beginCameraRendering += _onBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += _onEndCameraRendering;
            _isRenderPipelineSubscribed = true;
#endif
        }

        private void UnsubscribeRenderPipelineCallbacks()
        {
            if (!_isRenderPipelineSubscribed)
                return;

            if (_onBeginCameraRendering != null)
                RenderPipelineManager.beginCameraRendering -= _onBeginCameraRendering;
            if (_onEndCameraRendering != null)
                RenderPipelineManager.endCameraRendering -= _onEndCameraRendering;
            _isRenderPipelineSubscribed = false;
        }

        /// <summary>
        /// Binds FP and TP hierarchy roots once and populates pre-allocated renderer caches.
        /// </summary>
        public void Configure(
            Transform fpRoot,
            Transform tpRoot,
            CoopCameraStackConfigurator cameraStack = null,
            CoopDualRigFlashlightRouter flashlightRouter = null,
            Transform tpLocalShadowOffsetTarget = null,
            Transform fpSecondaryRoot = null,
            Transform fpWeaponMountRoot = null)
        {
            _fpRoot = fpRoot;
            _fpSecondaryRoot = fpSecondaryRoot;
            _fpWeaponMountRoot = fpWeaponMountRoot;
            _tpRoot = tpRoot;
            if (cameraStack != null)
                _cameraStack = cameraStack;
            if (flashlightRouter != null)
                _flashlightRouter = flashlightRouter;
            _tpLocalShadowOffsetTarget = tpLocalShadowOffsetTarget != null ? tpLocalShadowOffsetTarget : _tpRoot;
            _cachedFpArmDriver = ResolveFpArmDriver();

            NotifyHierarchyChanged();
        }

        public void SetEnableF5DebugToggle(bool enabled)
        {
            _enableF5DebugToggle = enabled;
        }

        /// <summary>
        /// Rebuilds cached FP &amp; TP Renderer lists (on init or weapon swap) and immediately enforces the active plan.
        /// </summary>
        public void NotifyHierarchyChanged()
        {
            if (_cachedFpArmDriver == null)
                _cachedFpArmDriver = ResolveFpArmDriver();

            _fpRenderers.Clear();
            if (_fpRoot != null)
                _fpRoot.GetComponentsInChildren(true, _fpRenderers);

            if (_fpSecondaryRoot != null && _fpSecondaryRoot != _fpRoot)
            {
                _fpSecondaryScratch.Clear();
                _fpSecondaryRoot.GetComponentsInChildren(true, _fpSecondaryScratch);
                for (int i = 0; i < _fpSecondaryScratch.Count; i++)
                {
                    Renderer r = _fpSecondaryScratch[i];
                    if (r != null && !_fpRenderers.Contains(r))
                        _fpRenderers.Add(r);
                }
                _fpSecondaryScratch.Clear();
            }

            if (_fpWeaponMountRoot != null && _fpWeaponMountRoot != _fpRoot && _fpWeaponMountRoot != _fpSecondaryRoot)
            {
                _fpSecondaryScratch.Clear();
                _fpWeaponMountRoot.GetComponentsInChildren(true, _fpSecondaryScratch);
                for (int i = 0; i < _fpSecondaryScratch.Count; i++)
                {
                    Renderer r = _fpSecondaryScratch[i];
                    if (r != null && !_fpRenderers.Contains(r))
                        _fpRenderers.Add(r);
                }
                _fpSecondaryScratch.Clear();
            }

            _tpRenderers.Clear();
            if (_tpRoot != null)
                _tpRoot.GetComponentsInChildren(true, _tpRenderers);

            if (_hasAppliedState)
                ApplyResolvedPlan();
        }

        /// <summary>
        /// Resolves and enforces the Dual-Rig Truth Matrix with 0 B/frame steady-state GC.
        /// </summary>
        public DualRigVisibilityPlan ApplyState(
            bool isLocalOwner,
            bool isThirdPersonDebugActive,
            bool isDeadOrSpectating,
            bool isFlashlightEnabled)
        {
            _isLocalOwner = isLocalOwner;
            _isThirdPersonDebugActive = isLocalOwner && !isDeadOrSpectating && isThirdPersonDebugActive;
            _isDeadOrSpectating = isDeadOrSpectating;
            _isFlashlightEnabled = isFlashlightEnabled;

            if (!_isThirdPersonDebugActive)
            {
                _isFirstPersonAdsOverride = false;
                _isCameraTooCloseHideBody = false;
            }
            if (_isFirstPersonAdsOverride)
                _isCameraTooCloseHideBody = false;

            bool effectiveTp = _isThirdPersonDebugActive && !_isFirstPersonAdsOverride;
            _currentMode = DualRigVisibilityDomain.ResolvePresentationMode(
                _isLocalOwner,
                effectiveTp,
                _isDeadOrSpectating);
            _currentPlan = DualRigVisibilityDomain.Resolve(
                _isLocalOwner,
                effectiveTp,
                _isDeadOrSpectating,
                _isFlashlightEnabled);
            _hasAppliedState = true;

            ApplyResolvedPlan();
            return _currentPlan;
        }

        public DualRigVisibilityPlan SetFirstPersonAdsOverride(bool active)
        {
            bool target = active && _isLocalOwner && !_isDeadOrSpectating && _isThirdPersonDebugActive;
            if (_isFirstPersonAdsOverride == target && _hasAppliedState)
                return _currentPlan;

            _isFirstPersonAdsOverride = target;
            if (_isFirstPersonAdsOverride)
                _isCameraTooCloseHideBody = false;

            bool effectiveTp = _isThirdPersonDebugActive && !_isFirstPersonAdsOverride;
            _currentMode = DualRigVisibilityDomain.ResolvePresentationMode(
                _isLocalOwner,
                effectiveTp,
                _isDeadOrSpectating);
            _currentPlan = DualRigVisibilityDomain.Resolve(
                _isLocalOwner,
                effectiveTp,
                _isDeadOrSpectating,
                _isFlashlightEnabled);
            _hasAppliedState = true;

            ApplyResolvedPlan();
            return _currentPlan;
        }

        public void SetCameraTooCloseHideBody(bool hide)
        {
            bool target = hide && _isLocalOwner && !_isDeadOrSpectating && _isThirdPersonDebugActive && !_isFirstPersonAdsOverride;
            if (_isCameraTooCloseHideBody == target)
                return;

            _isCameraTooCloseHideBody = target;
            if (_hasAppliedState)
                ApplyResolvedPlan();
        }

        public bool ToggleThirdPersonDebug()
        {
            if (!_isLocalOwner || _isDeadOrSpectating)
                return false;

            ApplyState(_isLocalOwner, !_isThirdPersonDebugActive, _isDeadOrSpectating, _isFlashlightEnabled);
            return _isThirdPersonDebugActive;
        }

        private void ApplyResolvedPlan()
        {
            CoopDualRigLayers.EnsureInitialized();

            // 1. First-Person ViewModel Rig
            if (_fpRoot != null)
            {
                if (_fpRoot.gameObject.activeSelf != _currentPlan.FpRigActive)
                    _fpRoot.gameObject.SetActive(_currentPlan.FpRigActive);
                if (CoopDualRigLayers.FpViewModelLayer >= 0)
                    CoopDualRigLayers.ApplyLayerRecursive(_fpRoot, CoopDualRigLayers.FpViewModelLayer);
            }

            if (_fpSecondaryRoot != null && _fpSecondaryRoot != _fpRoot)
            {
                if (_fpSecondaryRoot.gameObject.activeSelf != _currentPlan.FpRigActive)
                    _fpSecondaryRoot.gameObject.SetActive(_currentPlan.FpRigActive);
                if (CoopDualRigLayers.FpViewModelLayer >= 0)
                    CoopDualRigLayers.ApplyLayerRecursive(_fpSecondaryRoot, CoopDualRigLayers.FpViewModelLayer);
            }

            if (_fpWeaponMountRoot != null)
            {
                if (_fpWeaponMountRoot.gameObject.activeSelf != _currentPlan.FpRigActive)
                    _fpWeaponMountRoot.gameObject.SetActive(_currentPlan.FpRigActive);
                if (CoopDualRigLayers.FpViewModelLayer >= 0)
                    CoopDualRigLayers.ApplyLayerRecursive(_fpWeaponMountRoot, CoopDualRigLayers.FpViewModelLayer);
            }

            if (_cachedFpArmDriver != null)
            {
                _cachedFpArmDriver.SetVisible(_currentPlan.FpRigActive);
                if (_currentPlan.FpRigActive)
                    _cachedFpArmDriver.SyncTransformsImmediate();
            }

            ShadowCastingMode fpShadow = ToUnityShadowMode(_currentPlan.FpShadowPolicy);
            ApplyShadowPolicy(_fpRenderers, fpShadow, receiveShadows: false);

            // 2. Third-Person Synty Full-Body Rig
            int tpLayer = (_currentPlan.TpUseLocalHiddenLayer && CoopDualRigLayers.TpLocalBodyLayer >= 0)
                ? CoopDualRigLayers.TpLocalBodyLayer
                : CoopDualRigLayers.DefaultWorldLayer;

            if (_tpRoot != null)
            {
                if (_tpRoot.gameObject.activeSelf != _currentPlan.TpRigActive)
                    _tpRoot.gameObject.SetActive(_currentPlan.TpRigActive);
                CoopDualRigLayers.ApplyLayerRecursive(_tpRoot, tpLayer);
            }

            bool hideTpRenderersForCloseWall = _isCameraTooCloseHideBody
                && _currentPlan.TpShadowPolicy == RigShadowPolicy.On
                && !_isFirstPersonAdsOverride;
            ShadowCastingMode tpShadow = hideTpRenderersForCloseWall
                ? ShadowCastingMode.ShadowsOnly
                : ToUnityShadowMode(_currentPlan.TpShadowPolicy);
            bool tpReceiveShadows = !hideTpRenderersForCloseWall && _currentPlan.TpShadowPolicy == RigShadowPolicy.On;
            ApplyShadowPolicy(_tpRenderers, tpShadow, tpReceiveShadows);

            if (_tpLocalShadowOffsetTarget != null)
            {
                float backOffsetZ = DualRigVisibilityDomain.ResolveLocalShadowBackOffsetMeters(in _currentPlan);
                Vector3 pos = _tpLocalShadowOffsetTarget.localPosition;
                if (!Mathf.Approximately(pos.z, backOffsetZ) || !Mathf.Approximately(pos.x, 0f) || !Mathf.Approximately(pos.y, 0f))
                    _tpLocalShadowOffsetTarget.localPosition = new Vector3(0f, 0f, backOffsetZ);
            }

            // 3. URP Overlay Camera & Single-Source Flashlight Router
            _cameraStack?.SetOverlayEnabled(_currentPlan.FpRigActive);
            _flashlightRouter?.ApplyVisibilityPlan(in _currentPlan, _isFlashlightEnabled);
        }

        private CoopFirstPersonAnimationRigDriver ResolveFpArmDriver()
        {
            if (_fpSecondaryRoot != null)
            {
                if (_fpSecondaryRoot.TryGetComponent(out CoopFirstPersonAnimationRigDriver secondaryDriver))
                    return secondaryDriver;
                CoopFirstPersonAnimationRigDriver childDriver = _fpSecondaryRoot.GetComponentInChildren<CoopFirstPersonAnimationRigDriver>(true);
                if (childDriver != null)
                    return childDriver;
            }

            if (_fpRoot != null)
            {
                if (_fpRoot.TryGetComponent(out CoopFirstPersonAnimationRigDriver rootDriver))
                    return rootDriver;
                return _fpRoot.GetComponentInChildren<CoopFirstPersonAnimationRigDriver>(true);
            }

            return null;
        }

        private static void ApplyShadowPolicy(List<Renderer> renderers, ShadowCastingMode shadowMode, bool receiveShadows)
        {
            for (int i = 0; i < renderers.Count; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                    continue;

                if (!r.enabled)
                    r.enabled = true;
                if (r.shadowCastingMode != shadowMode)
                    r.shadowCastingMode = shadowMode;
                if (r.receiveShadows != receiveShadows)
                    r.receiveShadows = receiveShadows;
            }
        }

        private static ShadowCastingMode ToUnityShadowMode(RigShadowPolicy policy)
        {
            switch (policy)
            {
                case RigShadowPolicy.On:
                    return ShadowCastingMode.On;
                case RigShadowPolicy.ShadowsOnly:
                    return ShadowCastingMode.ShadowsOnly;
                default:
                    return ShadowCastingMode.Off;
            }
        }
    }
}
