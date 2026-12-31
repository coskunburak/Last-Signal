using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Configures a URP Layer 29 (ViewModel) Overlay Camera stacked onto the player's
    /// Base Camera to eliminate weapon wall-clipping and decouple viewmodel FOV across 75..105 deg.
    /// </summary>
    public sealed class CoopViewModelCameraRig : MonoBehaviour
    {
        public const float DefaultDarknessRimIntensity = 0.08f;
        public const float DefaultFlashlightOpenBounceIntensity = 0.16f;
        public const float DefaultFlashlightWallBounceIntensity = 0.28f;

        private const string ViewModelCameraName = "ViewModelCamera";
        private const string ViewModelFillLightName = "ViewModelFillLight";
        private static readonly Color DarknessRimColor = new Color(0.62f, 0.68f, 0.78f, 1f);
        private static readonly Color WarmBounceColor = new Color(0.96f, 0.90f, 0.80f, 1f);

        [SerializeField] private Camera _baseCamera;
        [SerializeField] private Camera _viewModelCamera;
        [SerializeField] private Light _viewModelFillLight;
        [SerializeField] private float _baseFovDegrees = 90f;
        [SerializeField, Range(0f, 0.5f)] private float _darknessRimIntensity = DefaultDarknessRimIntensity;
        [SerializeField, Range(0f, 0.6f)] private float _flashlightOpenBounceIntensity = DefaultFlashlightOpenBounceIntensity;
        [SerializeField, Range(0f, 0.8f)] private float _flashlightWallBounceIntensity = DefaultFlashlightWallBounceIntensity;

        private float _lastAppliedFillIntensity = -1f;
        private float _lastAppliedFillWarmth = -1f;

        public Camera BaseCamera => _baseCamera;
        public Camera ViewModelCamera => _viewModelCamera;
        public Light ViewModelFillLight => _viewModelFillLight;
        public float BaseFovDegrees => _baseFovDegrees;

        public bool IsOverlayConfigured
        {
            get
            {
                if (_baseCamera == null || _viewModelCamera == null)
                    return false;

                int layerMask = 1 << CoopViewModelCameraSetup.ResolveViewModelLayer();
                if ((_baseCamera.cullingMask & layerMask) != 0)
                    return false;
                if (_viewModelCamera.cullingMask != layerMask)
                    return false;

                UniversalAdditionalCameraData overlayData = _viewModelCamera.GetUniversalAdditionalCameraData();
                UniversalAdditionalCameraData baseData = _baseCamera.GetUniversalAdditionalCameraData();
                return overlayData != null
                    && baseData != null
                    && overlayData.renderType == CameraRenderType.Overlay
                    && !overlayData.renderShadows
                    && baseData.cameraStack != null
                    && baseData.cameraStack.Contains(_viewModelCamera);
            }
        }

        public void Configure(Camera baseCamera, float baseFovDegrees = 90f)
        {
            if (baseCamera == null)
                return;

            _baseCamera = baseCamera;
            _baseFovDegrees = Mathf.Clamp(baseFovDegrees, 60f, 115f);

            int vmLayer = CoopViewModelCameraSetup.ResolveViewModelLayer();
            int vmLayerMask = 1 << vmLayer;
            _baseCamera.cullingMask &= ~vmLayerMask;

            if (_viewModelCamera == null)
            {
                Transform existing = _baseCamera.transform.Find(ViewModelCameraName);
                if (existing != null)
                    _viewModelCamera = existing.GetComponent<Camera>();
            }

            if (_viewModelCamera == null)
            {
                var vmCamGo = new GameObject(ViewModelCameraName);
                vmCamGo.transform.SetParent(_baseCamera.transform, false);
                vmCamGo.transform.localPosition = Vector3.zero;
                vmCamGo.transform.localRotation = Quaternion.identity;
                vmCamGo.transform.localScale = Vector3.one;
                _viewModelCamera = vmCamGo.AddComponent<Camera>();
            }
            else
            {
                if (_viewModelCamera.transform.parent != _baseCamera.transform)
                    _viewModelCamera.transform.SetParent(_baseCamera.transform, false);
                _viewModelCamera.transform.localPosition = Vector3.zero;
                _viewModelCamera.transform.localRotation = Quaternion.identity;
                _viewModelCamera.transform.localScale = Vector3.one;
            }

            _viewModelCamera.cullingMask = vmLayerMask;
            _viewModelCamera.clearFlags = CameraClearFlags.Depth;
            _viewModelCamera.nearClipPlane = 0.01f;
            _viewModelCamera.farClipPlane = 10f;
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

            ConfigureViewModelFillLight(vmLayer, vmLayerMask);

            UniversalAdditionalCameraData baseData = _baseCamera.GetUniversalAdditionalCameraData();
            if (baseData != null)
            {
                baseData.renderType = CameraRenderType.Base;
                if (baseData.cameraStack != null)
                {
                    for (int i = baseData.cameraStack.Count - 1; i >= 0; i--)
                    {
                        if (baseData.cameraStack[i] == null)
                            baseData.cameraStack.RemoveAt(i);
                    }
                    if (!baseData.cameraStack.Contains(_viewModelCamera))
                        baseData.cameraStack.Add(_viewModelCamera);
                }
            }

            SyncFov(_baseFovDegrees, 0f, 0.78f);
        }

        private void ConfigureViewModelFillLight(int vmLayer, int vmLayerMask)
        {
            if (_viewModelCamera == null)
                return;

            if (_viewModelFillLight == null)
            {
                Transform existingLight = _viewModelCamera.transform.Find(ViewModelFillLightName);
                if (existingLight != null)
                    _viewModelFillLight = existingLight.GetComponent<Light>();
            }

            if (_viewModelFillLight == null)
            {
                var lightGo = new GameObject(ViewModelFillLightName);
                lightGo.transform.SetParent(_viewModelCamera.transform, false);
                _viewModelFillLight = lightGo.AddComponent<Light>();
            }
            else if (_viewModelFillLight.transform.parent != _viewModelCamera.transform)
            {
                _viewModelFillLight.transform.SetParent(_viewModelCamera.transform, false);
            }

            _viewModelFillLight.gameObject.layer = vmLayer;
            _viewModelFillLight.transform.localPosition = new Vector3(-0.22f, 0.24f, 0.16f);
            _viewModelFillLight.transform.localRotation = Quaternion.Euler(28f, 22f, 0f);
            _viewModelFillLight.type = LightType.Point;
            _viewModelFillLight.range = 1.8f;
            _viewModelFillLight.intensity = _darknessRimIntensity;
            _viewModelFillLight.color = DarknessRimColor;
            _viewModelFillLight.shadows = LightShadows.None;
            _viewModelFillLight.cullingMask = vmLayerMask;
            _lastAppliedFillIntensity = _darknessRimIntensity;
            _lastAppliedFillWarmth = 0f;
        }

        public void SetFlashlightBounceContribution(float effectiveFlashlightIntensity01, float wallProximity01)
        {
            if (_viewModelFillLight == null)
                return;

            float fl = (float.IsNaN(effectiveFlashlightIntensity01) || float.IsInfinity(effectiveFlashlightIntensity01))
                ? 0f
                : Mathf.Clamp01(effectiveFlashlightIntensity01);
            float prox = (float.IsNaN(wallProximity01) || float.IsInfinity(wallProximity01))
                ? 0f
                : Mathf.Clamp01(wallProximity01);

            float activeBounce = Mathf.Lerp(_flashlightOpenBounceIntensity, _flashlightWallBounceIntensity, prox);
            float targetIntensity = Mathf.Lerp(_darknessRimIntensity, activeBounce, fl);
            float targetWarmth = fl * Mathf.Lerp(0.45f, 1.0f, prox);

            if (Mathf.Abs(targetIntensity - _lastAppliedFillIntensity) > 0.002f)
            {
                _viewModelFillLight.intensity = targetIntensity;
                _lastAppliedFillIntensity = targetIntensity;
            }

            if (Mathf.Abs(targetWarmth - _lastAppliedFillWarmth) > 0.005f)
            {
                _viewModelFillLight.color = Color.Lerp(DarknessRimColor, WarmBounceColor, targetWarmth);
                _lastAppliedFillWarmth = targetWarmth;
            }
        }

        private void OnDestroy()
        {
            if (_baseCamera == null || _viewModelCamera == null)
                return;

            UniversalAdditionalCameraData baseData = _baseCamera.GetUniversalAdditionalCameraData();
            if (baseData != null && baseData.cameraStack != null)
                baseData.cameraStack.Remove(_viewModelCamera);
        }

        public void SyncFov(float baseFovDegrees, float adsAmount)
        {
            SyncFov(baseFovDegrees, adsAmount, 0.78f);
        }

        public void SyncFov(float baseFovDegrees, float adsAmount, float adsZoomMultiplier)
        {
            _baseFovDegrees = Mathf.Clamp(baseFovDegrees, 60f, 115f);
            float ads = Mathf.Clamp01(adsAmount);
            float zoom = Mathf.Clamp(adsZoomMultiplier, 0.55f, 0.95f);

            if (_baseCamera != null)
                _baseCamera.fieldOfView = Mathf.Lerp(_baseFovDegrees, _baseFovDegrees * zoom, ads);

            if (_viewModelCamera != null)
                _viewModelCamera.fieldOfView = ComputeViewModelFov(_baseFovDegrees, ads, zoom);
        }

        public void SyncViewModelFovOnly(float baseFovDegrees, float adsAmount, float adsZoomMultiplier)
        {
            _baseFovDegrees = Mathf.Clamp(baseFovDegrees, 60f, 115f);
            if (_viewModelCamera != null)
                _viewModelCamera.fieldOfView = ComputeViewModelFov(_baseFovDegrees, Mathf.Clamp01(adsAmount), Mathf.Clamp(adsZoomMultiplier, 0.55f, 0.95f));
        }

        /// <summary>
        /// Toggles the ViewModel overlay camera and its dedicated fill light without allocations.
        /// </summary>
        public void SetOverlayActive(bool active)
        {
            if (_viewModelCamera != null)
                _viewModelCamera.enabled = active;
            if (_viewModelFillLight != null)
                _viewModelFillLight.enabled = active;
        }

        public static float ComputeViewModelFov(float baseFovDegrees, float adsAmount)
        {
            return ComputeViewModelFov(baseFovDegrees, adsAmount, 0.78f);
        }

        public static float ComputeViewModelFov(float baseFovDegrees, float adsAmount, float adsZoomMultiplier)
        {
            float clampedBase = Mathf.Clamp(baseFovDegrees, 60f, 115f);
            float zoom = Mathf.Clamp(adsZoomMultiplier, 0.55f, 0.95f);
            float hipVmFov = Mathf.Clamp(clampedBase * 0.69f, 58f, 65f);
            float adsVmScale = Mathf.Lerp(0.74f, 0.90f, Mathf.InverseLerp(0.65f, 0.90f, zoom));
            float adsVmFov = Mathf.Clamp(hipVmFov * adsVmScale, 40f, 66f);
            return Mathf.Lerp(hipVmFov, adsVmFov, Mathf.Clamp01(adsAmount));
        }
    }
}
