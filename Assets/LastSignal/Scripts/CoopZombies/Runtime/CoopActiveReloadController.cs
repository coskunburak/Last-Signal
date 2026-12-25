using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    internal static class CoopProceduralActiveReloadSfx
    {
        private const int SampleRate = 22050;

        private static AudioClip _boltSlap;
        private static AudioClip _jamClick;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCachedClips()
        {
            _boltSlap = null;
            _jamClick = null;
        }

        public static AudioClip GetBoltSlapClip()
        {
            if (_boltSlap != null)
                return _boltSlap;

            const float dur = 0.11f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xB01751u;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 34f);
                float metallic = Mathf.Sin(2f * Mathf.PI * 1650f * t) * 0.42f
                               + Mathf.Sin(2f * Mathf.PI * 2980f * t) * 0.28f;
                float slap = NextNoise(ref seed) * Mathf.Exp(-t * 72f) * 0.45f;
                float punch = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 88f, t / dur) * t) * 0.55f;
                data[i] = Mathf.Clamp((metallic * 0.7f + slap + punch) * env * 0.85f, -1f, 1f);
            }

            _boltSlap = CreateClip("SFeel07_ActiveReloadBoltSlap", data);
            return _boltSlap;
        }

        public static AudioClip GetJamClickClip()
        {
            if (_jamClick != null)
                return _jamClick;

            const float dur = 0.10f;
            int samples = Mathf.RoundToInt(SampleRate * dur);
            float[] data = new float[samples];
            uint seed = 0xFA11C1u;

            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / SampleRate;
                float c1 = Mathf.Exp(-t * 95f);
                float c2 = Mathf.Exp(-Mathf.Max(0f, t - 0.032f) * 95f) * (t >= 0.032f ? 1f : 0f);
                float click = Mathf.Sin(2f * Mathf.PI * 980f * t) * 0.48f
                            + NextNoise(ref seed) * 0.52f;
                data[i] = Mathf.Clamp(click * (c1 + 0.8f * c2) * 0.75f, -1f, 1f);
            }

            _jamClick = CreateClip("SFeel07_ActiveReloadJamClick", data);
            return _jamClick;
        }

        private static AudioClip CreateClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        private static float NextNoise(ref uint seed)
        {
            seed ^= seed << 13;
            seed ^= seed >> 17;
            seed ^= seed << 5;
            return ((seed & 0xFFFFu) / 32767.5f) - 1.0f;
        }
    }

    /// <summary>
    /// S-FEEL-07 WP-02: Zero-GC 5-Stage Tactical Active Reload controller.
    /// Evaluates [R] timing during reload against [0.62..0.78] sweet-spot with 0.25s start
    /// debounce, applies -30% quick-chamber skip + bolt-slap impulse/SFX on Perfect, or
    /// +0.35s fumble jam pause + rattle impulse/SFX on miss. Strictly local owner audio/UI.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopActiveReloadController : MonoBehaviour
    {
        public const float PerfectFlashSeconds = 0.25f;
        public const float FumbleFlashSeconds = 0.35f;

        [Header("Optional Clip Overrides (Procedural Fallback if Unset)")]
        [SerializeField] private AudioClip _boltSlapClip;
        [SerializeField] private AudioClip _jamClickClip;

        [Header("Mix Volumes")]
        [SerializeField] [Range(0f, 1f)] private float _boltSlapVolume = 0.85f;
        [SerializeField] [Range(0f, 1f)] private float _jamClickVolume = 0.78f;

        private CoopPlayerController _player;
        private CoopProceduralViewModelAnimator _viewModelAnimator;
#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
#endif
        private AudioSource _audioSource;
        private AudioClip _resolvedBoltSlapClip;
        private AudioClip _resolvedJamClickClip;
        private bool _initialized;

        private ActiveReloadState _state;
        private ActiveReloadConfig _config = ActiveReloadConfig.Default;
        private ActiveReloadOutcome _flashOutcome = ActiveReloadOutcome.None;
        private float _flashRemainingSec;
        private float _flashDurationSec;
        private int _lastManualUpdateFrame = -1;

        public bool IsReloadActive => _state.IsReloadActive;
        public bool IsFumblePaused => _state.IsFumblePaused;
        public bool AttemptConsumed => _state.AttemptConsumed;
        public float NormalizedProgress => _state.NormalizedProgress;
        public float ElapsedSec => _state.ElapsedSec;
        public float TotalDurationSec => _state.TotalDurationSec;
        public float FumblePenaltyRemainingSec => _state.FumblePenaltyRemainingSec;
        public ActiveReloadOutcome LastOutcome => _state.LastOutcome;
        public float SweetSpotMinNorm => _config.SweetSpotMinNorm;
        public float SweetSpotMaxNorm => _config.SweetSpotMaxNorm;
        public ActiveReloadOutcome FlashOutcome => _flashRemainingSec > 0f ? _flashOutcome : ActiveReloadOutcome.None;
        public float FlashAlpha01 => (_flashRemainingSec > 0f && _flashDurationSec > 0.001f)
            ? Mathf.Clamp01(_flashRemainingSec / _flashDurationSec)
            : 0f;

        public int PerfectCount { get; private set; }
        public int FumbleCount { get; private set; }
        public int DebounceIgnoredCount { get; private set; }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            ResetState();
        }

        public void Configure(
            CoopPlayerController player,
            CoopProceduralViewModelAnimator viewModelAnimator = null)
        {
            _player = player;
            if (viewModelAnimator != null)
                _viewModelAnimator = viewModelAnimator;
#if LS_HAS_NGO
            _cachedNetworkObject = player != null
                ? player.GetComponentInParent<NetworkObject>()
                : GetComponentInParent<NetworkObject>();
#endif
            EnsureInitialized();
        }

        public void BeginReload(float totalDurationSec, float initialNormalizedProgress = 0f)
        {
            EnsureInitialized();
            _state.BeginReload(totalDurationSec, initialNormalizedProgress);
        }

        public void NotifyReloadStarted(WeaponSlotState slot, bool hasQuickHands)
        {
            EnsureInitialized();
            if (slot == null || slot.IsShellByShell || !slot.IsReloading)
            {
                _state.Reset();
                return;
            }

            float durationSec = slot.GetEffectiveReloadDurationSeconds(hasQuickHands);
            _state.BeginReload(durationSec, slot.ReloadProgress01);
        }

        public ActiveReloadOutcome TryActiveReloadInput(WeaponSlotState activeSlot = null)
        {
            EnsureInitialized();

            if (!IsLocalOwner())
                return ActiveReloadOutcome.None;

            ActiveReloadOutcome outcome = _state.TryActiveReloadInput(in _config);
            if (outcome == ActiveReloadOutcome.IgnoredDebounce)
            {
                DebounceIgnoredCount++;
                return outcome;
            }

            if (outcome == ActiveReloadOutcome.Perfect)
            {
                PerfectCount++;
                if (_viewModelAnimator != null)
                    _viewModelAnimator.ApplyActiveReloadImpulse(isPerfect: true);

                if (_audioSource != null && _resolvedBoltSlapClip != null && _boltSlapVolume > 0f)
                {
                    _audioSource.pitch = 1.0f;
                    _audioSource.PlayOneShot(_resolvedBoltSlapClip, _boltSlapVolume);
                }

                StartFlash(ActiveReloadOutcome.Perfect, PerfectFlashSeconds);

                if (activeSlot != null)
                {
                    bool completed = activeSlot.ApplyActiveReloadTimeSkip(_config.PerfectTimeSkipNorm, out _);
                    if (completed)
                        _state.IsReloadActive = false;
                }
            }
            else if (outcome == ActiveReloadOutcome.Fumble)
            {
                FumbleCount++;
                if (_viewModelAnimator != null)
                    _viewModelAnimator.ApplyActiveReloadImpulse(isPerfect: false);

                if (_audioSource != null && _resolvedJamClickClip != null && _jamClickVolume > 0f)
                {
                    _audioSource.pitch = 1.0f;
                    _audioSource.PlayOneShot(_resolvedJamClickClip, _jamClickVolume);
                }

                StartFlash(ActiveReloadOutcome.Fumble, FumbleFlashSeconds);
            }

            return outcome;
        }

        public bool StepReload(float dt)
        {
            bool steppedReload = false;
            if (_state.IsReloadActive)
                steppedReload = _state.Step(dt);

            if (_flashRemainingSec > 0f)
            {
                float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                    ? 0f
                    : (dt > ActiveReloadState.MaxStepSeconds ? ActiveReloadState.MaxStepSeconds : dt);
                _flashRemainingSec = Mathf.Max(0f, _flashRemainingSec - safeDt);
                if (_flashRemainingSec <= 0f)
                    _flashOutcome = ActiveReloadOutcome.None;
            }

            return steppedReload;
        }

        public bool StepReloadFromOwner(float dt)
        {
            _lastManualUpdateFrame = Time.frameCount;
            return StepReload(dt);
        }

        public void StepForTesting(float dt)
        {
            _lastManualUpdateFrame = Time.frameCount;
            StepReload(dt);
        }

        public void ResetState()
        {
            _state.Reset();
            _flashRemainingSec = 0f;
            _flashDurationSec = 0f;
            _flashOutcome = ActiveReloadOutcome.None;
        }

        private void Update()
        {
            if (!Application.isPlaying || _lastManualUpdateFrame == Time.frameCount)
                return;

            if (!_state.IsReloadActive && _flashRemainingSec <= 0f)
                return;

            StepReload(Time.deltaTime);
        }

        private void StartFlash(ActiveReloadOutcome outcome, float durationSec)
        {
            _flashOutcome = outcome;
            _flashDurationSec = durationSec;
            _flashRemainingSec = durationSec;
        }

        private bool IsLocalOwner()
        {
#if LS_HAS_NGO
            if (_cachedNetworkObject == null)
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
            if (_cachedNetworkObject != null && _cachedNetworkObject.IsSpawned && !_cachedNetworkObject.IsOwner)
                return false;
#endif
            return _player == null || _player.IsLocalShooterOwner;
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            if (_player == null)
                _player = GetComponent<CoopPlayerController>();
            if (_viewModelAnimator == null)
                _viewModelAnimator = GetComponent<CoopProceduralViewModelAnimator>();
#if LS_HAS_NGO
            if (_cachedNetworkObject == null)
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
#endif

            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
                _audioSource = gameObject.AddComponent<AudioSource>();

            _audioSource.playOnAwake = false;
            _audioSource.loop = false;
            _audioSource.spatialBlend = 0.0f;
            _audioSource.dopplerLevel = 0.0f;

            _resolvedBoltSlapClip = _boltSlapClip != null ? _boltSlapClip : CoopProceduralActiveReloadSfx.GetBoltSlapClip();
            _resolvedJamClickClip = _jamClickClip != null ? _jamClickClip : CoopProceduralActiveReloadSfx.GetJamClickClip();

            _initialized = true;
        }
    }
}
