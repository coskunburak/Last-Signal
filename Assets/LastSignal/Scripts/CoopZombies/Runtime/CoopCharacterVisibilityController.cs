using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Enforces Dual-Representation Parity between 1P ViewModel and 3P Humanoid Character:
    /// - Local Owner (IsOwner == true or Solo): 1P ViewModel + Overlay Camera ON; 3P body & world weapon renderers set to ShadowsOnly.
    /// - Remote Teammate (IsOwner == false): 1P ViewModel + Overlay Camera OFF; 3P body & world weapon renderers set to ShadowCastingMode.On on Layer 0.
    /// Zero allocations in steady-state toggles.
    /// </summary>
    public sealed class CoopCharacterVisibilityController : MonoBehaviour
    {
        private const int DefaultWorldLayer = 0;

        [Header("1P Representation")]
        [SerializeField] private CoopFirstPersonViewModelRig _firstPersonRig;
        [SerializeField] private CoopViewModelCameraSetup _cameraSetup;
        [SerializeField] private CoopViewModelCameraRig _cameraRig;
        [SerializeField] private GameObject _firstPersonWeaponHolder;

        [Header("3P Representation Roots")]
        [SerializeField] private Transform _thirdPersonBodyRoot;
        [SerializeField] private Transform _thirdPersonWeaponRoot;

        private Renderer[] _cachedThirdPersonBodyRenderers = Array.Empty<Renderer>();
        private Renderer[] _cachedThirdPersonWeaponRenderers = Array.Empty<Renderer>();
        private bool _isLocalOwner = true;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public bool IsLocalOwner => _isLocalOwner;
        public int CachedBodyRendererCount => _cachedThirdPersonBodyRenderers != null ? _cachedThirdPersonBodyRenderers.Length : 0;
        public int CachedWeaponRendererCount => _cachedThirdPersonWeaponRenderers != null ? _cachedThirdPersonWeaponRenderers.Length : 0;
        public Renderer[] CachedThirdPersonBodyRenderers => _cachedThirdPersonBodyRenderers;
        public Renderer[] CachedThirdPersonWeaponRenderers => _cachedThirdPersonWeaponRenderers;

        private void Awake()
        {
#if LS_HAS_NGO
            _cachedNetworkObject = GetComponentInParent<NetworkObject>();
            _networkObjectChecked = true;
#endif
            if (_thirdPersonBodyRoot != null)
                _cachedThirdPersonBodyRenderers = _thirdPersonBodyRoot.GetComponentsInChildren<Renderer>(true);
            if (_thirdPersonWeaponRoot != null)
                _cachedThirdPersonWeaponRenderers = _thirdPersonWeaponRoot.GetComponentsInChildren<Renderer>(true);
        }

        private void OnDisable()
        {
            _firstPersonRig?.SetVisible(false);
        }

        private void OnDestroy()
        {
            _cachedThirdPersonBodyRenderers = Array.Empty<Renderer>();
            _cachedThirdPersonWeaponRenderers = Array.Empty<Renderer>();
        }

        /// <summary>
        /// Binds 1P and 3P representation roots and caches all 3P renderers once (outside tick loops).
        /// </summary>
        public void ConfigureReferences(
            CoopFirstPersonViewModelRig firstPersonRig,
            CoopViewModelCameraSetup cameraSetup,
            CoopViewModelCameraRig cameraRig,
            GameObject firstPersonWeaponHolder,
            Transform thirdPersonBodyRoot,
            Transform thirdPersonWeaponRoot = null)
        {
            _firstPersonRig = firstPersonRig;
            _cameraSetup = cameraSetup;
            _cameraRig = cameraRig;
            _firstPersonWeaponHolder = firstPersonWeaponHolder;
            _thirdPersonBodyRoot = thirdPersonBodyRoot;
            _thirdPersonWeaponRoot = thirdPersonWeaponRoot;

            _cachedThirdPersonBodyRenderers = _thirdPersonBodyRoot != null
                ? _thirdPersonBodyRoot.GetComponentsInChildren<Renderer>(true)
                : Array.Empty<Renderer>();
            _cachedThirdPersonWeaponRenderers = _thirdPersonWeaponRoot != null
                ? _thirdPersonWeaponRoot.GetComponentsInChildren<Renderer>(true)
                : Array.Empty<Renderer>();
        }

        /// <summary>
        /// Refreshes cached 3P world weapon renderers on equip/slot switch and applies current visibility parity.
        /// </summary>
        public void RefreshThirdPersonWeaponRenderers(GameObject worldWeaponGo)
        {
            _thirdPersonWeaponRoot = worldWeaponGo != null ? worldWeaponGo.transform : null;
            _cachedThirdPersonWeaponRenderers = worldWeaponGo != null
                ? worldWeaponGo.GetComponentsInChildren<Renderer>(true)
                : Array.Empty<Renderer>();

            ApplyRenderersShadowMode(_cachedThirdPersonWeaponRenderers, _isLocalOwner);
        }

        /// <summary>
        /// Zero-allocation overload accepting pre-cached renderers from CoopThirdPersonVfxBridge.
        /// </summary>
        public void RefreshThirdPersonWeaponRenderers(Transform weaponRoot, Renderer[] preCachedRenderers)
        {
            _thirdPersonWeaponRoot = weaponRoot;
            _cachedThirdPersonWeaponRenderers = preCachedRenderers ?? Array.Empty<Renderer>();
            ApplyRenderersShadowMode(_cachedThirdPersonWeaponRenderers, _isLocalOwner);
        }

        /// <summary>
        /// Evaluates NGO 2.x IsOwner (defaulting to true in Solo/LocalLoopback) and applies visibility parity.
        /// </summary>
        public bool ApplyFromNetworkOwnership()
        {
            bool isLocalOwner = true;
#if LS_HAS_NGO
            bool isListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (isListening)
            {
                if (!_networkObjectChecked)
                {
                    _cachedNetworkObject = GetComponentInParent<NetworkObject>();
                    _networkObjectChecked = true;
                }
                bool isOwner = _cachedNetworkObject == null || !_cachedNetworkObject.IsSpawned || _cachedNetworkObject.IsOwner;
                isLocalOwner = TacticalRigKinematicsDomain.ResolveIsLocalOwner(isListening, isOwner);
            }
#endif
            ConfigureForLocalOwner(isLocalOwner);
            return isLocalOwner;
        }

        /// <summary>
        /// Configures 1P ViewModel visibility and 3P shadow casting parity with zero allocations.
        /// </summary>
        public void ConfigureForLocalOwner(bool isLocalOwner)
        {
            _isLocalOwner = isLocalOwner;

            _firstPersonRig?.SetVisible(isLocalOwner);
            _cameraSetup?.SetOverlayActive(isLocalOwner);
            _cameraRig?.SetOverlayActive(isLocalOwner);
            if (_firstPersonWeaponHolder != null && _firstPersonWeaponHolder.activeSelf != isLocalOwner)
                _firstPersonWeaponHolder.SetActive(isLocalOwner);

            ApplyRenderersShadowMode(_cachedThirdPersonBodyRenderers, isLocalOwner);
            ApplyRenderersShadowMode(_cachedThirdPersonWeaponRenderers, isLocalOwner);
        }

        private static void ApplyRenderersShadowMode(Renderer[] renderers, bool isLocalOwner)
        {
            if (renderers == null)
                return;

            ShadowCastingMode mode = isLocalOwner ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            bool receiveShadows = !isLocalOwner;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                    continue;

                if (!r.enabled)
                    r.enabled = true;
                r.shadowCastingMode = mode;
                r.receiveShadows = receiveShadows;
                if (r.gameObject.layer != DefaultWorldLayer)
                    r.gameObject.layer = DefaultWorldLayer;
            }
        }
    }
}
