using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Bootstraps and guards the local player's URP Overlay Camera on the dedicated ViewModel layer.
    /// Ensures non-owning remote player instances never render a 1P overlay camera or fill light.
    /// </summary>
    public sealed class CoopViewModelCameraSetup : MonoBehaviour
    {
        public const string ViewModelLayerName = "ViewModel";
        public const int FallbackViewModelLayer = CoopWeaponViewModelRig.ViewModelLayer;
        public const float DefaultViewModelFov = 58f;

        [SerializeField] private Camera _baseCamera;
        [SerializeField] private CoopViewModelCameraRig _cameraRig;
        [SerializeField] private float _baseFovDegrees = 90f;
        [SerializeField, Range(45f, 75f)] private float _dedicatedViewModelFov = DefaultViewModelFov;
        [SerializeField] private bool _overrideFixedViewModelFov;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public Camera BaseCamera => _cameraRig != null ? _cameraRig.BaseCamera : _baseCamera;
        public Camera ViewModelCamera => _cameraRig != null ? _cameraRig.ViewModelCamera : null;
        public CoopViewModelCameraRig CameraRig => _cameraRig;
        public bool IsOverlayConfigured => _cameraRig != null && _cameraRig.IsOverlayConfigured;

        /// <summary>
        /// Resolves the dedicated ViewModel layer from TagManager, falling back to Layer 29.
        /// </summary>
        public static int ResolveViewModelLayer()
        {
            int layer = LayerMask.NameToLayer(ViewModelLayerName);
            return layer >= 0 ? layer : FallbackViewModelLayer;
        }

        private void Awake()
        {
            if (_cameraRig == null)
                _cameraRig = GetComponent<CoopViewModelCameraRig>();
#if LS_HAS_NGO
            _cachedNetworkObject = GetComponentInParent<NetworkObject>();
            _networkObjectChecked = true;
#endif
        }

        /// <summary>
        /// Returns true when this player is local/owned (always true in Solo/LocalLoopback mode).
        /// </summary>
        public bool IsLocalPlayerOwner()
        {
#if LS_HAS_NGO
            bool isListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!isListening)
                return true;
            if (!_networkObjectChecked)
            {
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
                _networkObjectChecked = true;
            }
            bool isOwner = _cachedNetworkObject == null || !_cachedNetworkObject.IsSpawned || _cachedNetworkObject.IsOwner;
            return TacticalRigKinematicsDomain.ResolveIsLocalOwner(isListening, isOwner);
#else
            return true;
#endif
        }

        /// <summary>
        /// Configures the URP Base + Overlay Camera stack and applies the local ownership guard.
        /// </summary>
        public bool Configure(Camera baseCamera = null, float baseFovDegrees = -1f)
        {
            if (baseCamera != null)
                _baseCamera = baseCamera;
            else if (_baseCamera == null)
                _baseCamera = GetComponentInChildren<Camera>();

            if (_baseCamera == null)
                return false;

            if (_cameraRig == null && !TryGetComponent(out _cameraRig))
                _cameraRig = gameObject.AddComponent<CoopViewModelCameraRig>();

            float resolvedFov = baseFovDegrees > 0f ? baseFovDegrees : _baseFovDegrees;
            _baseFovDegrees = Mathf.Clamp(resolvedFov, 60f, 115f);

            _cameraRig.Configure(_baseCamera, _baseFovDegrees);

            if (_overrideFixedViewModelFov && _cameraRig.ViewModelCamera != null)
                _cameraRig.ViewModelCamera.fieldOfView = Mathf.Clamp(_dedicatedViewModelFov, 45f, 75f);

            _cameraRig.SetOverlayActive(IsLocalPlayerOwner());
            return _cameraRig.IsOverlayConfigured;
        }

        /// <summary>
        /// Enables or disables the 1P ViewModel overlay camera and fill light with zero allocations.
        /// </summary>
        public void SetOverlayActive(bool active)
        {
            if (_cameraRig != null)
                _cameraRig.SetOverlayActive(active);
        }
    }
}
