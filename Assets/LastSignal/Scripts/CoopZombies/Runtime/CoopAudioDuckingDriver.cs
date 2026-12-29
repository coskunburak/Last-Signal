using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Audio;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Dynamic Low-Pass Audio Ducking Driver (S-FEEL-03):
    /// - Heavy hits (>= 25 dmg or Armor Break) sweep cutoff 22000 Hz -> 1400 Hz -> 22000 Hz over 0.35s
    /// - Critical HP (<= 25%) smoothly ducks steady-state ceiling down to 3800 Hz
    /// - Strictly local-owner only and guarantees 22000 Hz restoration on heal, respawn, OnDisable, and OnDestroy.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopAudioDuckingDriver : MonoBehaviour
    {
        [Header("Filter & Optional Mixer Targets")]
        [SerializeField] private AudioLowPassFilter _lowPassFilter;
        [SerializeField] private AudioMixer _targetMixer;
        [SerializeField] private string _cutoffMixerParameter = "DamageLowPassCutoff";

        private AudioDuckingState _state;
        private CoopPlayerDamageFeedbackBridge _subscribedBridge;
        private CoopPlayerController _player;
        private Camera _targetCamera;

        private bool _hasManualHealthRatio;
        private float _manualHealthRatio = 1f;
        private float _lastAppliedCutoffHz = AudioDuckingState.NormalCutoffHz;
        private int _lastUpdateFrame = -1;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public float CurrentCutoffHz => _state.CurrentCutoffHz > 0f ? _state.CurrentCutoffHz : AudioDuckingState.NormalCutoffHz;
        public bool IsShockDuckActive => _state.IsShockDuckActive;
        public AudioLowPassFilter LowPassFilter => _lowPassFilter;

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
            EnsureLowPassFilter();
            ApplyCutoff(AudioDuckingState.NormalCutoffHz, force: true);
        }

        private void OnEnable()
        {
            EnsureLowPassFilter();
            AudioSettings.OnAudioConfigurationChanged -= HandleAudioConfigurationChanged;
            AudioSettings.OnAudioConfigurationChanged += HandleAudioConfigurationChanged;
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
            }
            ApplyCutoff(CurrentCutoffHz, force: true);
        }

        private void Update()
        {
            if (_lastUpdateFrame == Time.frameCount)
                return;
            _lastUpdateFrame = Time.frameCount;

            TickDucking(Time.deltaTime);
        }

        private void OnDisable()
        {
            AudioSettings.OnAudioConfigurationChanged -= HandleAudioConfigurationChanged;
            UnsubscribeBridge();
            ResetDucking();
        }

        private void OnDestroy()
        {
            UnsubscribeBridge();
            ResetDucking();
        }

        public void Configure(
            CoopPlayerDamageFeedbackBridge bridge,
            CoopPlayerController player = null,
            Camera targetCamera = null,
            AudioLowPassFilter explicitFilter = null)
        {
            if (player != null)
            {
                _player = player;
                _hasManualHealthRatio = false;
            }
            if (targetCamera != null)
                _targetCamera = targetCamera;
            if (explicitFilter != null)
                _lowPassFilter = explicitFilter;

            EnsureLowPassFilter();
            SubscribeBridge(bridge);
            ApplyCutoff(CurrentCutoffHz, force: true);
        }

        public void SetHealthRatio(float ratio01)
        {
            _hasManualHealthRatio = true;
            _manualHealthRatio = float.IsNaN(ratio01) || float.IsInfinity(ratio01)
                ? 1f
                : Mathf.Clamp01(ratio01);
        }

        public void ResetDucking()
        {
            _state.Reset();
            ApplyCutoff(AudioDuckingState.NormalCutoffHz, force: true);
        }

        public void TickDucking(float dt)
        {
            if (!IsActiveLocalOwner)
            {
                if (Mathf.Abs(_lastAppliedCutoffHz - AudioDuckingState.NormalCutoffHz) > 0.5f)
                    ResetDucking();
                return;
            }

            float cutoff = _state.Step(dt, ResolveHealthRatio());
            ApplyCutoff(cutoff, force: false);
        }

        private void HandleLocalPlayerDamaged(PlayerDamageHitEvent hitEvent)
        {
            if (!IsActiveLocalOwner)
                return;

            if (_player == null)
                SetHealthRatio(hitEvent.RemainingHealthRatio);

            _state.TryTriggerHeavyHit(hitEvent.DamageAmount, hitEvent.IsArmorBreak);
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

        private void ApplyCutoff(float cutoffHz, bool force)
        {
            float clamped = Mathf.Clamp(cutoffHz, AudioDuckingState.HeavyHitCutoffHz, AudioDuckingState.NormalCutoffHz);
            bool shouldEnable = clamped < AudioDuckingState.NormalCutoffHz - 10f;
            if (!force &&
                Mathf.Abs(clamped - _lastAppliedCutoffHz) <= 0.5f &&
                (_lowPassFilter == null || _lowPassFilter.enabled == shouldEnable))
            {
                return;
            }

            _lastAppliedCutoffHz = clamped;

            float safeCutoff = shouldEnable ? ClampNyquistCutoff(clamped) : AudioDuckingState.NormalCutoffHz;
            if (_lowPassFilter != null)
            {
                _lowPassFilter.enabled = shouldEnable;
                _lowPassFilter.cutoffFrequency = safeCutoff;
            }

            if (_targetMixer != null && !string.IsNullOrEmpty(_cutoffMixerParameter))
                _targetMixer.SetFloat(_cutoffMixerParameter, clamped);
        }

        private void HandleAudioConfigurationChanged(bool deviceWasChanged)
        {
            ApplyCutoff(_lastAppliedCutoffHz, force: true);
        }

        private static float ClampNyquistCutoff(float requestedCutoffHz)
        {
            int sampleRate = AudioSettings.outputSampleRate;
            if (sampleRate <= 0)
                return requestedCutoffHz;

            float nyquistSafeMax = Mathf.Max(AudioDuckingState.HeavyHitCutoffHz, sampleRate * 0.45f);
            return Mathf.Min(requestedCutoffHz, nyquistSafeMax);
        }

        private void EnsureLowPassFilter()
        {
            if (_lowPassFilter != null)
                return;

            AudioListener listener = GetComponentInChildren<AudioListener>(true);
            if (listener == null && _targetCamera != null)
                listener = _targetCamera.GetComponent<AudioListener>();
            if (listener == null)
                listener = FindAnyObjectByType<AudioListener>();

            GameObject host = listener != null
                ? listener.gameObject
                : (_targetCamera != null ? _targetCamera.gameObject : gameObject);

            _lowPassFilter = host.GetComponent<AudioLowPassFilter>();
            if (_lowPassFilter == null)
                _lowPassFilter = host.AddComponent<AudioLowPassFilter>();
            if (_lowPassFilter != null)
            {
                _lowPassFilter.cutoffFrequency = AudioDuckingState.NormalCutoffHz;
                _lowPassFilter.lowpassResonanceQ = 1.0f;
                _lowPassFilter.enabled = false;
            }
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
    }
}
