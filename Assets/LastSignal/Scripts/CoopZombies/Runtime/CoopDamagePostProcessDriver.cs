using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Dedicated runtime URP 17.5.0 damage post-process Volume driver (S-FEEL-02):
    /// - Creates an isolated global Volume (priority 50) + runtime VolumeProfile in Awake()
    ///   and destroys it cleanly in OnDestroy() so V_AshCreek_Production.asset is NEVER dirtied
    /// - Drives instant hit chromatic aberration + crimson vignette flash (0.20s)
    /// - Drives continuous double-thump heartbeat vignette + desaturation when HP <= 35%
    /// - Smoothly resets to weight 0 on heal (>35%), revive, respawn, or OnDisable() with 0 B/frame GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDamagePostProcessDriver : MonoBehaviour
    {
        public const float RuntimeVolumePriority = 50f;
        public static readonly Color CrimsonVignetteColor = new Color(0.541f, 0.031f, 0.031f, 1f); // #8A0808

        private DamagePostProcessState _state;
        private CoopPlayerDamageFeedbackBridge _subscribedBridge;
        private CoopPlayerController _player;
        private CoopMetaProfileService _subscribedMetaService;

        private Camera _targetCamera;
        private UniversalAdditionalCameraData _cachedCameraData;
        private GameObject _volumeGo;
        private Volume _runtimeVolume;
        private VolumeProfile _runtimeProfile;
        private Vignette _vignette;
        private ChromaticAberration _chromaticAberration;
        private ColorAdjustments _colorAdjustments;

        private bool _reducedMotion;
        private bool _hasManualHealthRatio;
        private float _manualHealthRatio = 1f;
        private float _lastAppliedWeight = -1f;
        private int _lastUpdateFrame = -1;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public Volume RuntimeVolume => _runtimeVolume;
        public VolumeProfile RuntimeProfile => _runtimeProfile;
        public LowHpPostProcessOutput CurrentOutput => _state.CurrentOutput;
        public bool ReducedMotion => _reducedMotion;
        public float CurrentHealthRatio => ResolveHealthRatio();

        public bool IsActiveLocalOwner
        {
            get
            {
                if (_subscribedBridge != null && !_subscribedBridge.IsActiveLocalOwner)
                    return false;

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
            EnsureRuntimeVolume();
            _state.Reset();
            ApplyOutputToVolume(default, forceStackRefresh: false);
        }

        private void OnEnable()
        {
            EnsureRuntimeVolume();
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
            }
            SubscribeMetaProfileService();
        }

        private void Update()
        {
            if (_lastUpdateFrame == Time.frameCount)
                return;
            _lastUpdateFrame = Time.frameCount;

            TickPostProcess(Time.deltaTime);
        }

        private void OnDisable()
        {
            UnsubscribeBridge();
            UnsubscribeMetaProfileService();
            ResetEffects();
        }

        private void OnDestroy()
        {
            UnsubscribeBridge();
            UnsubscribeMetaProfileService();
            ResetEffects();
            DestroyRuntimeVolume();
        }

        public void Configure(
            CoopPlayerDamageFeedbackBridge bridge,
            CoopPlayerController player = null,
            Camera targetCamera = null)
        {
            if (player != null)
            {
                _player = player;
                _hasManualHealthRatio = false;
            }

            if (targetCamera != null)
            {
                _targetCamera = targetCamera;
                _cachedCameraData = _targetCamera.GetComponent<UniversalAdditionalCameraData>();
            }
            else if (_targetCamera == null && _player != null && _player.ViewCamera != null)
            {
                _targetCamera = _player.ViewCamera;
                _cachedCameraData = _targetCamera.GetComponent<UniversalAdditionalCameraData>();
            }

            EnsureRuntimeVolume();
            SubscribeBridge(bridge);
            SubscribeMetaProfileService();
        }

        public void SetReducedMotion(bool reduced)
        {
            _reducedMotion = reduced;
        }

        public void SetHealthRatio(float ratio01)
        {
            _hasManualHealthRatio = true;
            _manualHealthRatio = float.IsNaN(ratio01) || float.IsInfinity(ratio01)
                ? 1f
                : Mathf.Clamp01(ratio01);
        }

        public void ClearManualHealthRatio()
        {
            _hasManualHealthRatio = false;
            _manualHealthRatio = 1f;
        }

        public void ResetEffects()
        {
            _state.Reset();
            ApplyOutputToVolume(default, forceStackRefresh: _lastAppliedWeight > 0f);
        }

        public void TickPostProcess(float dt)
        {
            if (!IsActiveLocalOwner)
            {
                if (_lastAppliedWeight > 0f)
                    ResetEffects();
                return;
            }

            EnsureRuntimeVolume();
            float hpRatio = ResolveHealthRatio();
            LowHpPostProcessOutput output = _state.Step(dt, hpRatio, _reducedMotion);
            ApplyOutputToVolume(in output, forceStackRefresh: false);
        }

        private float ResolveHealthRatio()
        {
            if (!_hasManualHealthRatio && _player != null)
            {
                float maxHp = Mathf.Max(1f, _player.MaxHealth);
                return Mathf.Clamp01(_player.CurrentHealth / maxHp);
            }
            return _manualHealthRatio;
        }

        private void HandleLocalPlayerDamaged(PlayerDamageHitEvent hitEvent)
        {
            if (!IsActiveLocalOwner)
                return;

            if (_player == null)
                SetHealthRatio(hitEvent.RemainingHealthRatio);

            _state.TriggerHitFlash();
        }

        private void ApplyOutputToVolume(in LowHpPostProcessOutput output, bool forceStackRefresh)
        {
            if (_runtimeVolume == null)
                return;

            float weight = Mathf.Clamp01(output.ActiveVolumeWeight);
            bool wasActive = _lastAppliedWeight > 0.0001f;
            bool isActive = weight > 0.0001f;

            if (!wasActive && !isActive && !forceStackRefresh)
                return;

            _runtimeVolume.weight = weight;

            if (_vignette != null)
            {
                _vignette.color.value = CrimsonVignetteColor;
                _vignette.intensity.value = output.VignetteIntensity;
            }

            if (_chromaticAberration != null)
                _chromaticAberration.intensity.value = output.ChromaticAberration;

            if (_colorAdjustments != null)
                _colorAdjustments.saturation.value = output.SaturationOffset;

            bool weightChanged = Mathf.Abs(weight - _lastAppliedWeight) > 0.0005f;
            _lastAppliedWeight = weight;

            if (isActive || weightChanged || forceStackRefresh)
                TryRefreshViaScriptingVolumeStack();
        }

        private void TryRefreshViaScriptingVolumeStack()
        {
            if (VolumeManager.instance == null || !VolumeManager.instance.isInitialized)
                return;

            if (_targetCamera == null)
            {
                if (_player != null && _player.ViewCamera != null)
                    _targetCamera = _player.ViewCamera;
                else
                    _targetCamera = Camera.main;

                if (_targetCamera != null)
                    _cachedCameraData = _targetCamera.GetComponent<UniversalAdditionalCameraData>();
            }

            if (_targetCamera != null && _cachedCameraData != null)
            {
                if (_targetCamera.GetVolumeFrameworkUpdateMode() == VolumeFrameworkUpdateMode.ViaScripting)
                    _targetCamera.UpdateVolumeStack(_cachedCameraData);
            }
        }

        private void EnsureRuntimeVolume()
        {
            if (_runtimeVolume != null && _runtimeProfile != null)
                return;

            _volumeGo = new GameObject("RuntimeDamagePostProcessVolume");
            _volumeGo.transform.SetParent(transform, false);

            _runtimeVolume = _volumeGo.AddComponent<Volume>();
            _runtimeVolume.isGlobal = true;
            _runtimeVolume.priority = RuntimeVolumePriority;
            _runtimeVolume.weight = 0f;

            _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _runtimeProfile.name = "SFeel02_RuntimeDamageVolumeProfile";
            _runtimeProfile.hideFlags = HideFlags.DontSave;
            _runtimeVolume.sharedProfile = _runtimeProfile;

            _vignette = _runtimeProfile.Add<Vignette>(overrides: true);
            _vignette.color.Override(CrimsonVignetteColor);
            _vignette.intensity.Override(0f);
            _vignette.smoothness.Override(0.42f);

            _chromaticAberration = _runtimeProfile.Add<ChromaticAberration>(overrides: true);
            _chromaticAberration.intensity.Override(0f);

            _colorAdjustments = _runtimeProfile.Add<ColorAdjustments>(overrides: false);
            _colorAdjustments.saturation.overrideState = true;
            _colorAdjustments.saturation.value = 0f;
        }

        private void DestroyRuntimeVolume()
        {
            if (_runtimeVolume != null)
                _runtimeVolume.sharedProfile = null;

            if (_runtimeProfile != null)
            {
                if (Application.isPlaying) Destroy(_runtimeProfile);
                else DestroyImmediate(_runtimeProfile);
                _runtimeProfile = null;
            }

            if (_volumeGo != null)
            {
                if (Application.isPlaying) Destroy(_volumeGo);
                else DestroyImmediate(_volumeGo);
                _volumeGo = null;
            }

            _runtimeVolume = null;
            _vignette = null;
            _chromaticAberration = null;
            _colorAdjustments = null;
        }

        private void SubscribeBridge(CoopPlayerDamageFeedbackBridge bridge)
        {
            if (ReferenceEquals(_subscribedBridge, bridge))
                return;

            UnsubscribeBridge();
            _subscribedBridge = bridge;
            if (_subscribedBridge != null && isActiveAndEnabled)
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
        }

        private void UnsubscribeBridge()
        {
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge = null;
            }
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

            SetReducedMotion(_subscribedMetaService.CurrentProfile.Accessibility.ReducedCameraShake);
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
            SetReducedMotion(settings.ReducedCameraShake);
        }
    }
}
