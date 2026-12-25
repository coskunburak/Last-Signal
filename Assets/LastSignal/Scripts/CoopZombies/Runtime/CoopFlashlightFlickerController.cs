using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    internal static class CoopProceduralFlashlightClickSfx
    {
        private const int SampleRate = 22050;
        private static AudioClip _electricalClick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticClip()
        {
            _electricalClick = null;
        }

        public static AudioClip GetElectricalClickClip()
        {
            if (_electricalClick != null)
                return _electricalClick;

            const float dur = 0.045f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xE1EC7u;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 95f);
                seed = seed * 1664525u + 1013904223u;
                float spark = ((seed >> 16) / 32767.5f) - 1f;
                float snap = Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.45f;
                data[i] = Mathf.Clamp((spark * 0.55f + snap) * env * 0.65f, -1f, 1f);
            }

            _electricalClick = AudioClip.Create("SFeel04_FlashlightClick", samples, 1, SampleRate, stream: false);
            _electricalClick.hideFlags = HideFlags.DontSave;
            _electricalClick.SetData(data, 0);
            return _electricalClick;
        }
    }

    /// <summary>
    /// Owner-scoped damage and low-HP tactical flashlight flicker controller (S-FEEL-04):
    /// - Subscribes to CoopPlayerDamageFeedbackBridge.OnLocalPlayerDamaged
    /// - Drives 0.22s multi-notch electrical stutter + procedural click SFX on hits
    /// - Drives subtle periodic micro-flickers when HP <= 30%
    /// - Modulates Spot Light + volumetric cone MaterialPropertyBlock with 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(75)]
    [DisallowMultipleComponent]
    public sealed class CoopFlashlightFlickerController : MonoBehaviour
    {
        private static readonly int ConeIntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int ConeColorId = Shader.PropertyToID("_Color");

        [SerializeField] private CoopTacticalFlashlightController _tacticalFlashlight;
        [SerializeField] private Light _standaloneSpotLight;
        [SerializeField] private Renderer _standaloneBeamRenderer;
        [SerializeField] private AudioClip _electricalClickClip;

        private FlashlightFlickerState _state;
        private CoopPlayerDamageFeedbackBridge _subscribedBridge;
        private CoopPlayerController _player;
        private CoopMetaProfileService _subscribedMetaService;
        private MaterialPropertyBlock _beamMpb;
        private AudioSource _clickAudioSource;

        private float _standaloneBaseIntensity = 210f;
        private float _standaloneBaseBeamIntensity = 0.85f;
        private Color _standaloneBaseBeamColor = new Color(1.0f, 0.949f, 0.863f, 1.0f);
        private bool _reducedFlash;
        private bool _hasManualHealthRatio;
        private float _manualHealthRatio = 1f;
        private float _lastAppliedMultiplier = 1f;
        private int _lastLateUpdateFrame = -1;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public float CurrentIntensityMultiplier => _state.CurrentIntensityMultiplier > 0f ? _state.CurrentIntensityMultiplier : 1f;
        public bool ReducedFlash => _reducedFlash;
        public int ElectricalClickCount { get; private set; }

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
            _state.Reset();
            CacheDependencies();
            EnsureAudioSource();
        }

        private void OnEnable()
        {
            CacheDependencies();
            EnsureAudioSource();
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
            }
            SubscribeMetaProfileService();
        }

        private void OnDisable()
        {
            UnsubscribeBridge();
            UnsubscribeMetaProfileService();
            ResetFlicker();
        }

        private void OnDestroy()
        {
            UnsubscribeBridge();
            UnsubscribeMetaProfileService();
            ResetFlicker();
        }

#if LS_HAS_NGO
        public void NotifyNetworkDespawn()
        {
            UnsubscribeBridge();
            UnsubscribeMetaProfileService();
            ResetFlicker();
        }
#endif

        private void LateUpdate()
        {
            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            TickFlicker(Time.deltaTime);
        }

        public void Configure(
            CoopPlayerDamageFeedbackBridge bridge,
            CoopPlayerController player = null,
            CoopTacticalFlashlightController tacticalFlashlight = null,
            Light standaloneSpotLight = null,
            Renderer standaloneBeamRenderer = null)
        {
            if (player != null)
            {
                _player = player;
                _hasManualHealthRatio = false;
            }
            if (tacticalFlashlight != null)
                _tacticalFlashlight = tacticalFlashlight;
            if (standaloneSpotLight != null)
            {
                _standaloneSpotLight = standaloneSpotLight;
                _standaloneBaseIntensity = Mathf.Max(0f, standaloneSpotLight.intensity);
            }
            if (standaloneBeamRenderer != null)
            {
                _standaloneBeamRenderer = standaloneBeamRenderer;
                CacheStandaloneBeamBaseline();
            }

            CacheDependencies();
            EnsureAudioSource();
            SubscribeBridge(bridge);
            SubscribeMetaProfileService();
            ApplyMultiplier(CurrentIntensityMultiplier, force: true);
        }

        public void SetReducedFlash(bool reduced)
        {
            _reducedFlash = reduced;
        }

        public void SetHealthRatio(float ratio01)
        {
            _hasManualHealthRatio = true;
            _manualHealthRatio = float.IsNaN(ratio01) || float.IsInfinity(ratio01)
                ? 1f
                : Mathf.Clamp01(ratio01);
        }

        public void ResetFlicker()
        {
            _state.Reset();
            ApplyMultiplier(1.0f, force: true);
        }

        public void TickFlicker(float dt)
        {
            if (!IsActiveLocalOwner)
            {
                if (Mathf.Abs(_lastAppliedMultiplier - 1f) > 0.001f)
                    ResetFlicker();
                return;
            }

            float hpRatio = ResolveHealthRatio();
            _state.Step(hpRatio, _reducedFlash, dt);

            if (_state.TriggeredElectricalClickSfx)
                PlayElectricalClickSfx();

            ApplyMultiplier(_state.CurrentIntensityMultiplier, force: false);
        }

        private void HandleLocalPlayerDamaged(PlayerDamageHitEvent hitEvent)
        {
            if (!IsActiveLocalOwner)
                return;

            if (_player == null)
                SetHealthRatio(hitEvent.RemainingHealthRatio);

            float severity01 = Mathf.Clamp(hitEvent.DamageAmount / 35f, 0.45f, 1.0f);
            _state.TriggerHitFlicker(severity01, _reducedFlash);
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

        private void ApplyMultiplier(float multiplier01, bool force)
        {
            float clamped = Mathf.Clamp(multiplier01, 0.15f, 1.0f);
            if (!force && Mathf.Abs(clamped - _lastAppliedMultiplier) <= 0.001f)
                return;

            _lastAppliedMultiplier = clamped;

            if (_tacticalFlashlight != null)
            {
                _tacticalFlashlight.SetExternalFlickerMultiplier(clamped);
                return;
            }

            if (_standaloneSpotLight != null)
                _standaloneSpotLight.intensity = _standaloneBaseIntensity * clamped;

            if (_standaloneBeamRenderer != null && _beamMpb != null)
            {
                _beamMpb.SetColor(ConeColorId, _standaloneBaseBeamColor);
                _beamMpb.SetFloat(ConeIntensityId, _standaloneBaseBeamIntensity * clamped);
                _standaloneBeamRenderer.SetPropertyBlock(_beamMpb);
            }
        }

        private void PlayElectricalClickSfx()
        {
            EnsureAudioSource();
            AudioClip clip = _electricalClickClip != null
                ? _electricalClickClip
                : CoopProceduralFlashlightClickSfx.GetElectricalClickClip();
            if (_clickAudioSource != null && clip != null)
            {
                _clickAudioSource.PlayOneShot(clip, 0.45f);
                ElectricalClickCount++;
            }
        }

        private void CacheDependencies()
        {
            if (_tacticalFlashlight == null)
                _tacticalFlashlight = GetComponent<CoopTacticalFlashlightController>();

            if (_tacticalFlashlight == null && _standaloneSpotLight != null)
            {
                if (_standaloneBaseIntensity <= 0.001f && _standaloneSpotLight.intensity > 0f)
                    _standaloneBaseIntensity = _standaloneSpotLight.intensity;
            }

            if (_beamMpb == null)
                _beamMpb = new MaterialPropertyBlock();

            if (_standaloneBeamRenderer != null)
                CacheStandaloneBeamBaseline();
        }

        private void CacheStandaloneBeamBaseline()
        {
            if (_standaloneBeamRenderer == null)
                return;

            Material mat = _standaloneBeamRenderer.sharedMaterial;
            if (mat != null)
            {
                if (mat.HasProperty(ConeIntensityId))
                    _standaloneBaseBeamIntensity = mat.GetFloat(ConeIntensityId);
                if (mat.HasProperty(ConeColorId))
                    _standaloneBaseBeamColor = mat.GetColor(ConeColorId);
            }
        }

        private void EnsureAudioSource()
        {
            if (_clickAudioSource != null)
                return;

            var childGo = new GameObject("SFeel04_FlashlightFlickerAudio");
            childGo.transform.SetParent(transform, false);
            _clickAudioSource = childGo.AddComponent<AudioSource>();
            _clickAudioSource.playOnAwake = false;
            _clickAudioSource.loop = false;
            _clickAudioSource.spatialBlend = 0f;
            _clickAudioSource.bypassListenerEffects = true;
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

            SetReducedFlash(_subscribedMetaService.CurrentProfile.Accessibility.ReducedCameraShake);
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
            SetReducedFlash(settings.ReducedCameraShake);
        }
    }
}
