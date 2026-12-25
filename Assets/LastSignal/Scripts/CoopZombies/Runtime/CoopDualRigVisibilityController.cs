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
        private bool _isDeadOrSpectating;
        private bool _isFlashlightEnabled;
        private bool _hasAppliedState;

        public DualRigPresentationMode CurrentMode => _currentMode;
        public DualRigVisibilityPlan CurrentPlan => _currentPlan;
        public bool IsLocalOwner => _isLocalOwner;
        public bool IsThirdPersonDebugActive => _isThirdPersonDebugActive;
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
            if (_overclockOverlay == null)
                TryGetComponent(out _overclockOverlay);
            _currentPlan = DualRigVisibilityDomain.Resolve(
                _isLocalOwner,
                _isThirdPersonDebugActive,
                _isDeadOrSpectating,
                _isFlashlightEnabled);
        }

        private void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (_enableF5DebugToggle && _isLocalOwner && !_isDeadOrSpectating)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    bool togglePressed = kb.f5Key.wasPressedThisFrame
                        || (kb.digit5Key.wasPressedThisFrame && (_overclockOverlay == null || !_overclockOverlay.IsOpen));
                    if (togglePressed)
                        ToggleThirdPersonDebug();
                }
            }
#endif
        }

        private void OnDisable()
        {
            _isThirdPersonDebugActive = false;
        }

        private void OnDestroy()
        {
            _fpRenderers.Clear();
            _fpSecondaryScratch.Clear();
            _tpRenderers.Clear();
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

            _currentMode = DualRigVisibilityDomain.ResolvePresentationMode(
                _isLocalOwner,
                _isThirdPersonDebugActive,
                _isDeadOrSpectating);
            _currentPlan = DualRigVisibilityDomain.Resolve(
                _isLocalOwner,
                _isThirdPersonDebugActive,
                _isDeadOrSpectating,
                _isFlashlightEnabled);
            _hasAppliedState = true;

            ApplyResolvedPlan();
            return _currentPlan;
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

            ShadowCastingMode tpShadow = ToUnityShadowMode(_currentPlan.TpShadowPolicy);
            bool tpReceiveShadows = _currentPlan.TpShadowPolicy == RigShadowPolicy.On;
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
