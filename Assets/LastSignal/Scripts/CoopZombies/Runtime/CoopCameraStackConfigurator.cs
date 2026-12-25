using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Authoritative URP 17.5.0 Base + Overlay Camera Stack configurator for Dual-Rig isolation:
    /// - BaseCamera excludes FP_ViewModel, TP_LocalBody, and legacy ViewModel layers
    /// - ViewModelCamera (Overlay, nearClipPlane = 0.03f) renders ONLY FP_ViewModel
    /// - Deduplicates cameraStack entries cleanly and removes Overlay camera on disable/destroy
    /// - Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopCameraStackConfigurator : MonoBehaviour
    {
        public const float DefaultViewModelNearClip = 0.03f;
        public const float DefaultViewModelFarClip = 10f;
        private const string ViewModelCameraName = "ViewModelCamera";
        private const string ViewModelFillLightName = "ViewModelFillLight";

        [SerializeField] private Camera _baseCamera;
        [SerializeField] private Camera _viewModelCamera;
        [SerializeField] private Camera _debugThirdPersonCamera;
        [SerializeField] private Light _viewModelFillLight;
        [SerializeField] private float _baseFovDegrees = 90f;

        public Camera BaseCamera => _baseCamera;
        public Camera ViewModelCamera => _viewModelCamera;
        public Camera DebugThirdPersonCamera => _debugThirdPersonCamera;
        public Light ViewModelFillLight => _viewModelFillLight;
        public float BaseFovDegrees => _baseFovDegrees;

        public bool IsStackConfigured
        {
            get
            {
                if (_baseCamera == null || _viewModelCamera == null)
                    return false;

                CoopDualRigLayers.EnsureInitialized();
                if (!CoopDualRigLayers.IsValid)
                    return false;

                int fpMask = CoopDualRigLayers.FpViewModelMask;
                int tpMask = CoopDualRigLayers.TpLocalBodyMask;
                if ((_baseCamera.cullingMask & (fpMask | tpMask)) != 0)
                    return false;
                if (_viewModelCamera.cullingMask != fpMask)
                    return false;

                UniversalAdditionalCameraData baseData = _baseCamera.GetUniversalAdditionalCameraData();
                UniversalAdditionalCameraData overlayData = _viewModelCamera.GetUniversalAdditionalCameraData();
                if (baseData == null || overlayData == null || baseData.cameraStack == null)
                    return false;

                if (overlayData.renderType != CameraRenderType.Overlay || overlayData.renderShadows)
                    return false;

                int occurrences = 0;
                for (int i = 0; i < baseData.cameraStack.Count; i++)
                {
                    if (baseData.cameraStack[i] == _viewModelCamera)
                        occurrences++;
                }
                return occurrences == 1;
            }
        }

        private void OnDisable()
        {
            RemoveFromCameraStack();
        }

        private void OnDestroy()
        {
            RemoveFromCameraStack();
        }

        /// <summary>
        /// Configures Base + Overlay URP camera stack, enforces dual-rig culling masks, and deduplicates cameraStack.
        /// </summary>
        public bool Configure(
            Camera baseCamera,
            Camera existingViewModelCamera = null,
            Transform overlayParent = null,
            float baseFovDegrees = 90f,
            bool isLocalOwner = true)
        {
            if (baseCamera == null)
                return false;

            CoopDualRigLayers.EnsureInitialized();
            if (!CoopDualRigLayers.IsValid)
                return false;

            _baseCamera = baseCamera;
            _baseFovDegrees = Mathf.Clamp(baseFovDegrees, 60f, 115f);

            int fpLayer = CoopDualRigLayers.FpViewModelLayer;
            int fpMask = CoopDualRigLayers.FpViewModelMask;
            int tpMask = CoopDualRigLayers.TpLocalBodyMask;
            int legacyMask = CoopDualRigLayers.LegacyViewModelMask;

            _baseCamera.cullingMask &= ~(fpMask | tpMask | legacyMask);

            if (existingViewModelCamera != null)
                _viewModelCamera = existingViewModelCamera;
            else if (_viewModelCamera == null)
                _viewModelCamera = FindExistingOverlayCamera(overlayParent, _baseCamera.transform);

            Transform parent = overlayParent != null ? overlayParent : _baseCamera.transform;
            if (_viewModelCamera == null)
            {
                var vmGo = new GameObject(ViewModelCameraName);
                vmGo.transform.SetParent(parent, false);
                _viewModelCamera = vmGo.AddComponent<Camera>();
            }
            else if (_viewModelCamera.transform.parent != parent)
            {
                _viewModelCamera.transform.SetParent(parent, false);
            }

            _viewModelCamera.transform.localPosition = Vector3.zero;
            _viewModelCamera.transform.localRotation = Quaternion.identity;
            _viewModelCamera.transform.localScale = Vector3.one;
            _viewModelCamera.gameObject.layer = fpLayer;

            _viewModelCamera.cullingMask = fpMask;
            _viewModelCamera.clearFlags = CameraClearFlags.Depth;
            _viewModelCamera.nearClipPlane = DefaultViewModelNearClip;
            _viewModelCamera.farClipPlane = DefaultViewModelFarClip;
            _viewModelCamera.allowHDR = _baseCamera.allowHDR;
            _viewModelCamera.allowMSAA = _baseCamera.allowMSAA;
            _viewModelCamera.depth = _baseCamera.depth + 1f;

            UniversalAdditionalCameraData overlayData = _viewModelCamera.GetUniversalAdditionalCameraData();
            if (overlayData != null)
            {
                overlayData.renderType = CameraRenderType.Overlay;
                overlayData.renderShadows = false;
                overlayData.renderPostProcessing = false;
                overlayData.antialiasing = AntialiasingMode.None;
            }

            SyncViewModelFillLight(fpLayer, fpMask);

            UniversalAdditionalCameraData baseData = _baseCamera.GetUniversalAdditionalCameraData();
            if (baseData != null)
            {
                baseData.renderType = CameraRenderType.Base;
                if (baseData.cameraStack != null)
                {
                    DeduplicateStack(baseData);
                    if (isLocalOwner && !baseData.cameraStack.Contains(_viewModelCamera))
                        baseData.cameraStack.Add(_viewModelCamera);
                    else if (!isLocalOwner)
                        baseData.cameraStack.Remove(_viewModelCamera);
                }
            }

            SetOverlayEnabled(isLocalOwner);
            SyncFov(_baseFovDegrees, 0f, 0.78f);
            return IsStackConfigured || !isLocalOwner;
        }

        /// <summary>
        /// Configures an optional 3P Debug / Inspection camera so it excludes FP_ViewModel and renders Default world geometry.
        /// </summary>
        public void ConfigureDebugCamera(Camera debugCamera)
        {
            if (debugCamera == null)
                return;

            CoopDualRigLayers.EnsureInitialized();
            _debugThirdPersonCamera = debugCamera;
            int mask = debugCamera.cullingMask;
            mask &= ~(CoopDualRigLayers.FpViewModelMask | CoopDualRigLayers.LegacyViewModelMask);
            mask |= (1 << CoopDualRigLayers.DefaultWorldLayer);
            debugCamera.cullingMask = mask;
        }

        /// <summary>
        /// Enables or disables the ViewModel Overlay camera and dedicated fill light with 0 B GC.
        /// </summary>
        public void SetOverlayEnabled(bool enabled)
        {
            if (_viewModelCamera != null && _viewModelCamera.enabled != enabled)
                _viewModelCamera.enabled = enabled;
            if (_viewModelFillLight != null && _viewModelFillLight.enabled != enabled)
                _viewModelFillLight.enabled = enabled;
        }

        /// <summary>
        /// Syncs Base and Overlay camera FOV with 0 B/frame GC.
        /// </summary>
        public void SyncFov(float baseFovDegrees, float adsAmount, float adsZoomMultiplier = 0.78f)
        {
            _baseFovDegrees = Mathf.Clamp(baseFovDegrees, 60f, 115f);
            float ads = Mathf.Clamp01(adsAmount);
            float zoom = Mathf.Clamp(adsZoomMultiplier, 0.55f, 0.95f);

            if (_baseCamera != null)
                _baseCamera.fieldOfView = Mathf.Lerp(_baseFovDegrees, _baseFovDegrees * zoom, ads);

            if (_viewModelCamera != null)
                _viewModelCamera.fieldOfView = CoopViewModelCameraRig.ComputeViewModelFov(_baseFovDegrees, ads, zoom);
        }

        /// <summary>
        /// Cleanly removes the Overlay camera from BaseCamera.cameraStack on disable/destroy.
        /// </summary>
        public void RemoveFromCameraStack()
        {
            if (_baseCamera == null || _viewModelCamera == null)
                return;

            UniversalAdditionalCameraData baseData = _baseCamera.GetUniversalAdditionalCameraData();
            if (baseData != null && baseData.cameraStack != null)
                baseData.cameraStack.Remove(_viewModelCamera);
        }

        private void SyncViewModelFillLight(int fpLayer, int fpMask)
        {
            if (_viewModelCamera == null)
                return;

            if (_viewModelFillLight == null)
            {
                Transform existing = _viewModelCamera.transform.Find(ViewModelFillLightName);
                if (existing != null)
                    _viewModelFillLight = existing.GetComponent<Light>();
            }

            if (_viewModelFillLight != null)
            {
                _viewModelFillLight.gameObject.layer = fpLayer;
                _viewModelFillLight.cullingMask = fpMask;
            }
        }

        private void DeduplicateStack(UniversalAdditionalCameraData baseData)
        {
            bool seenOverlay = false;
            for (int i = baseData.cameraStack.Count - 1; i >= 0; i--)
            {
                Camera entry = baseData.cameraStack[i];
                if (entry == null)
                {
                    baseData.cameraStack.RemoveAt(i);
                    continue;
                }

                if (entry == _viewModelCamera)
                {
                    if (seenOverlay)
                        baseData.cameraStack.RemoveAt(i);
                    else
                        seenOverlay = true;
                }
            }
        }

        private static Camera FindExistingOverlayCamera(Transform primaryParent, Transform fallbackParent)
        {
            if (primaryParent != null)
            {
                Transform found = primaryParent.Find(ViewModelCameraName);
                if (found != null)
                    return found.GetComponent<Camera>();
            }

            if (fallbackParent != null)
            {
                Transform found = fallbackParent.Find(ViewModelCameraName);
                if (found != null)
                    return found.GetComponent<Camera>();
            }

            return null;
        }
    }
}
