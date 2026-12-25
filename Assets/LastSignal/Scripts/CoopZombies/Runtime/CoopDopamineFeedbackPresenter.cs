using System;
using LastSignal.CoopZombies.Domain;
using PrimeTween;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S032F Dopamine Loop Presenter (UGUI-ready for S034):
    /// Owns rolling SP display text, 90 ms kill-bonus SP scale pop,
    /// 64x64 radial-edge Power-Up vignette flash, Power-Up title banner,
    /// &lt; 5.0 s timed buff urgency blink, and ReducedFlash accessibility clamp.
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDopamineFeedbackPresenter : MonoBehaviour
    {
        public const int VignetteTextureSize = 64;
        public const float SpScalePopDurationSeconds = 0.090f;
        public const float SpScalePopPeak = 1.14f;
        public const float VignetteRampUpSeconds = 0.045f;
        public const float VignetteHoldSeconds = 0.060f;
        public const float VignetteFadeOutSeconds = 0.180f;
        public const float BannerPopInSeconds = 0.120f;
        public const float BannerHoldSeconds = 1.400f;
        public const float BannerFadeOutSeconds = 0.250f;
        public const float BannerTotalDurationSeconds = BannerPopInSeconds + BannerHoldSeconds + BannerFadeOutSeconds;
        private const int MaxCachedSpLabelValue = 20000;
        private const int MaxCachedSecondsValue = 60;

        private static readonly string[] SpCounterLabelCache = BuildSpCounterLabelCache();
        private static readonly string[] CachedSecondsLabels = BuildSecondsLabelCache();
        private static readonly PowerUpType[] TimedBuffOrder =
        {
            PowerUpType.DoubleSignal,
            PowerUpType.InstaDismember,
            PowerUpType.PowerSurge
        };

        private static readonly Action<CoopDopamineFeedbackPresenter, float> ApplySpScaleCallback =
            static (p, progress01) => p.ApplySpScaleProgress(progress01);

        private static readonly Action<CoopDopamineFeedbackPresenter, float> ApplyVignetteCallback =
            static (p, progress01) => p.ApplyVignetteProgress(progress01);

        private static readonly Action<CoopDopamineFeedbackPresenter, float> ApplyBannerCallback =
            static (p, progress01) => p.ApplyBannerProgress(progress01);

        [Header("Dependencies")]
        [SerializeField] private CoopPowerUpManager _powerUpManager;
        [SerializeField] private CoopPriorityAudioDirector _audioDirector;
        [SerializeField] private CoopKineticCalloutPresenter _kineticCalloutPresenter;

        [Header("Accessibility")]
        [SerializeField] private bool _reducedFlash;

        private readonly ScoreStreamFeedbackDomain _scoreDomain = new ScoreStreamFeedbackDomain();

        private Texture2D _vignetteTex;
        private CoopPowerUpManager _subscribedPowerUpManager;
        private Tween _spScaleTween;
        private Tween _vignetteTween;
        private Tween _bannerTween;
        private float _vignetteElapsed;
        private float _vignetteDuration;
        private float _vignettePeakAlpha;
        private float _bannerElapsed;
        private float _bannerDuration;
        private float _simTime;
        private int _lastManualTickFrame = -1;
        private int _cachedDisplayedSp = int.MinValue;
        private string _displayedSpText = "SP: 0";
        private GUIStyle _bannerStyle;

        public int AuthoritativeSp => _scoreDomain.AuthoritativeSp;
        public int DisplayedSp => _scoreDomain.DisplayedSp;
        public string DisplayedSpText => _displayedSpText;
        public float SpCounterScale { get; private set; } = 1.0f;
        public Color ActiveVignetteColor { get; private set; } = Color.clear;
        public float ActiveVignetteAlpha { get; private set; }
        public string ActiveBannerText { get; private set; } = string.Empty;
        public float ActiveBannerAlpha { get; private set; }
        public float ActiveBannerScale { get; private set; } = 1.0f;
        public Color ActiveBannerColor { get; private set; } = Color.white;
        public float BuffBlinkAlpha { get; private set; } = 1.0f;
        public bool ReducedFlash
        {
            get => _reducedFlash;
            set => _reducedFlash = value;
        }

        public bool HasActiveTweens =>
            _spScaleTween.isAlive ||
            _vignetteTween.isAlive ||
            _bannerTween.isAlive;

        public PowerUpType LastActivatedPowerUp { get; private set; }
        public int PowerUpActivationCount { get; private set; }
        public int PowerUpExpirationCount { get; private set; }
        public int SpTickAudioTriggerCount { get; private set; }
        public Texture2D VignetteTexture => _vignetteTex;

        public event Action<int> OnKillSpAwarded;
        public event Action<PowerUpType> OnPowerUpActivated;
        public event Action<PowerUpType> OnPowerUpExpired;
        public event Action<string, bool> OnWaveBannerShown;
        public event Action<int> OnMultiKillTriggered;
        public event Action<int> OnWaveTransitionTriggered;

        private void Awake()
        {
            EnsureVignetteTexture();
            _scoreDomain.SyncImmediate(0);
            RefreshDisplayedSpText();
        }

        private void OnEnable()
        {
            EnsureVignetteTexture();
            if (_powerUpManager != null)
                SubscribePowerUpManager(_powerUpManager);
        }

        private void OnDisable()
        {
            UnsubscribePowerUpManager();
            StopAllTweensAndResetVisuals();
        }

        private void OnDestroy()
        {
            UnsubscribePowerUpManager();
            StopAllTweensAndResetVisuals();
            if (_vignetteTex != null)
            {
                if (Application.isPlaying)
                    Destroy(_vignetteTex);
                else
                    DestroyImmediate(_vignetteTex);
                _vignetteTex = null;
            }
        }

        private void Update()
        {
            if (_lastManualTickFrame == Time.frameCount)
                return;

            TickFeedback(Time.deltaTime, Time.time);
        }

        public void Configure(CoopPowerUpManager powerUpManager, CoopPriorityAudioDirector audioDirector = null)
        {
            if (audioDirector != null)
                _audioDirector = audioDirector;

            if (_powerUpManager != powerUpManager)
            {
                _powerUpManager = powerUpManager;
                SubscribePowerUpManager(powerUpManager);
            }
            else if (isActiveAndEnabled && powerUpManager != null && _subscribedPowerUpManager != powerUpManager)
            {
                SubscribePowerUpManager(powerUpManager);
            }
        }

        public void SyncAuthoritativeSp(int sp, bool immediate = false)
        {
            if (immediate)
            {
                _scoreDomain.SyncImmediate(sp);
                RefreshDisplayedSpText();
                return;
            }

            int delta = sp - _scoreDomain.AuthoritativeSp;
            _scoreDomain.SetAuthoritativeSp(sp);
            if (delta >= 100)
            {
                TriggerSpScalePop();
                OnKillSpAwarded?.Invoke(delta);
            }
        }

        public void NotifySpBonus(int spDelta)
        {
            if (spDelta >= 100)
            {
                TriggerSpScalePop();
                OnKillSpAwarded?.Invoke(spDelta);
            }
        }

        public void HandlePowerUpActivated(PowerUpType type, double expiresAt)
        {
            EnsureVignetteTexture();
            PowerUpVisualSpec spec = PowerUpFeedbackDomain.GetSpec(type);
            float effectiveAlpha = PowerUpFeedbackDomain.GetEffectiveFlashAlpha(in spec, _reducedFlash);

            LastActivatedPowerUp = type;
            PowerUpActivationCount++;

            if (_vignetteTween.isAlive) _vignetteTween.Stop();
            if (_bannerTween.isAlive) _bannerTween.Stop();

            ActiveVignetteColor = new Color(spec.FlashR, spec.FlashG, spec.FlashB, 1f);
            _vignettePeakAlpha = effectiveAlpha;
            _vignetteDuration = Mathf.Max(0.05f, spec.FlashDurationSeconds);
            _vignetteElapsed = 0f;
            ActiveVignetteAlpha = 0f;

            ActiveBannerText = spec.BannerTitle;
            ActiveBannerColor = new Color(spec.FlashR, spec.FlashG, spec.FlashB, 1f);
            _bannerDuration = BannerTotalDurationSeconds;
            _bannerElapsed = 0f;
            ActiveBannerAlpha = 1f;
            ActiveBannerScale = 1.35f;

            _vignetteTween = Tween.Custom(
                this,
                0f,
                1f,
                _vignetteDuration,
                ApplyVignetteCallback,
                Ease.Linear);

            _bannerTween = Tween.Custom(
                this,
                0f,
                1f,
                _bannerDuration,
                ApplyBannerCallback,
                Ease.Linear);

            _audioDirector?.PlayPowerUpStinger(type);
            OnPowerUpActivated?.Invoke(type);
            if (_kineticCalloutPresenter != null && !_kineticCalloutPresenter.IsSubscribedTo(this))
                _kineticCalloutPresenter.PushPowerUp(type);
        }

        public void HandlePowerUpExpired(PowerUpType type)
        {
            PowerUpExpirationCount++;
            _audioDirector?.PlayPowerUpExpiredTone();
            OnPowerUpExpired?.Invoke(type);
        }

        public void NotifyWaveBannerShown(string bannerMessage, bool isExfilOrRelayAlert = false)
        {
            OnWaveBannerShown?.Invoke(bannerMessage, isExfilOrRelayAlert);
        }

        public void SetKineticCalloutPresenter(CoopKineticCalloutPresenter kineticCalloutPresenter)
        {
            _kineticCalloutPresenter = kineticCalloutPresenter;
        }

        public void NotifyMultiKill(int killCount)
        {
            OnMultiKillTriggered?.Invoke(killCount);
            if (_kineticCalloutPresenter != null && !_kineticCalloutPresenter.IsSubscribedTo(this))
                _kineticCalloutPresenter.PushMultiKill(killCount);
        }

        public void NotifyWaveTransition(int waveNumber)
        {
            OnWaveTransitionTriggered?.Invoke(waveNumber);
            if (_kineticCalloutPresenter != null && !_kineticCalloutPresenter.IsSubscribedTo(this))
                _kineticCalloutPresenter.PushWaveTransition(waveNumber);
        }

        public void TickFeedback(float dt, float simTime)
        {
            _lastManualTickFrame = Time.frameCount;
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            _simTime = (float.IsNaN(simTime) || float.IsInfinity(simTime)) ? _simTime + safeDt : simTime;

            if (_scoreDomain.Step(safeDt, _simTime))
            {
                SpTickAudioTriggerCount++;
                _audioDirector?.PlaySpRegisterTick(_scoreDomain.RapidEarnStreakCount);
            }
            RefreshDisplayedSpText();

            if (_vignetteDuration > 0f && safeDt > 0f)
            {
                _vignetteElapsed += safeDt;
                float p = Mathf.Clamp01(_vignetteElapsed / _vignetteDuration);
                ApplyVignetteProgress(p);
                if (p >= 1f)
                {
                    if (_vignetteTween.isAlive) _vignetteTween.Stop();
                    _vignetteDuration = 0f;
                    ActiveVignetteAlpha = 0f;
                }
            }

            if (_bannerDuration > 0f && safeDt > 0f)
            {
                _bannerElapsed += safeDt;
                float p = Mathf.Clamp01(_bannerElapsed / _bannerDuration);
                ApplyBannerProgress(p);
                if (p >= 1f)
                {
                    if (_bannerTween.isAlive) _bannerTween.Stop();
                    _bannerDuration = 0f;
                    ActiveBannerAlpha = 0f;
                }
            }

            UpdateBuffBlinkAlpha();
        }

        public static string GetCachedSecondsLabel(float remainingSeconds)
        {
            int sec = Mathf.Clamp(Mathf.CeilToInt(remainingSeconds), 0, MaxCachedSecondsValue);
            return CachedSecondsLabels[sec];
        }

        public void RenderOverlay(float screenW, float screenH, GUIStyle bannerStyle = null)
        {
            if (ActiveVignetteAlpha > 0.001f && _vignetteTex != null)
            {
                Color c = ActiveVignetteColor;
                c.a = ActiveVignetteAlpha;
                GUI.color = c;
                GUI.DrawTexture(new Rect(0f, 0f, screenW, screenH), _vignetteTex, ScaleMode.StretchToFill, true);
            }

            if (ActiveBannerAlpha > 0.001f && !string.IsNullOrEmpty(ActiveBannerText))
            {
                EnsureBannerStyle(bannerStyle);
                float cx = screenW * 0.5f;
                float y = screenH * 0.22f;
                Rect rect = new Rect(cx - 220f, y - 22f, 440f, 44f);
                Matrix4x4 prev = GUI.matrix;
                if (!Mathf.Approximately(ActiveBannerScale, 1f))
                {
                    Vector2 pivot = new Vector2(cx, y);
                    GUIUtility.ScaleAroundPivot(new Vector2(ActiveBannerScale, ActiveBannerScale), pivot);
                }

                GUI.color = new Color(0f, 0f, 0f, ActiveBannerAlpha * 0.78f);
                GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), ActiveBannerText, _bannerStyle);

                Color bc = ActiveBannerColor;
                bc.a = ActiveBannerAlpha;
                GUI.color = bc;
                GUI.Label(rect, ActiveBannerText, _bannerStyle);
                GUI.matrix = prev;
            }

            GUI.color = Color.white;
        }

        private void TriggerSpScalePop()
        {
            if (_spScaleTween.isAlive)
                _spScaleTween.Stop();

            SpCounterScale = SpScalePopPeak;
            _spScaleTween = Tween.Custom(
                this,
                0f,
                1f,
                SpScalePopDurationSeconds,
                ApplySpScaleCallback,
                Ease.Linear);
        }

        private void ApplySpScaleProgress(float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            SpCounterScale = p < 0.25f
                ? Mathf.Lerp(1.0f, SpScalePopPeak, p / 0.25f)
                : Mathf.Lerp(SpScalePopPeak, 1.0f, (p - 0.25f) / 0.75f);
        }

        private void ApplyVignetteProgress(float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            float total = VignetteRampUpSeconds + VignetteHoldSeconds + VignetteFadeOutSeconds;
            float t = p * total;

            if (t < VignetteRampUpSeconds)
            {
                float u = t / VignetteRampUpSeconds;
                float easedOut = 1f - (1f - u) * (1f - u);
                ActiveVignetteAlpha = _vignettePeakAlpha * easedOut;
            }
            else if (t < VignetteRampUpSeconds + VignetteHoldSeconds)
            {
                ActiveVignetteAlpha = _vignettePeakAlpha;
            }
            else
            {
                float u = (t - VignetteRampUpSeconds - VignetteHoldSeconds) / VignetteFadeOutSeconds;
                ActiveVignetteAlpha = _vignettePeakAlpha * Mathf.Clamp01(1f - u);
            }
        }

        private void ApplyBannerProgress(float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            float t = p * BannerTotalDurationSeconds;

            if (t < BannerPopInSeconds)
            {
                float u = t / BannerPopInSeconds;
                float easedOut = 1f - (1f - u) * (1f - u);
                ActiveBannerScale = Mathf.Lerp(1.35f, 1.0f, easedOut);
                ActiveBannerAlpha = Mathf.Clamp01(u * 2f);
            }
            else if (t < BannerPopInSeconds + BannerHoldSeconds)
            {
                ActiveBannerScale = 1.0f;
                ActiveBannerAlpha = 1.0f;
            }
            else
            {
                float u = (t - BannerPopInSeconds - BannerHoldSeconds) / BannerFadeOutSeconds;
                ActiveBannerScale = 1.0f;
                ActiveBannerAlpha = Mathf.Clamp01(1f - u);
            }
        }

        private void UpdateBuffBlinkAlpha()
        {
            if (_powerUpManager == null)
            {
                BuffBlinkAlpha = 1.0f;
                return;
            }

            float minRemaining = float.MaxValue;
            for (int i = 0; i < TimedBuffOrder.Length; i++)
            {
                float rem = _powerUpManager.GetRemainingSeconds(TimedBuffOrder[i]);
                if (rem > 0f && rem < minRemaining)
                    minRemaining = rem;
            }

            BuffBlinkAlpha = minRemaining < float.MaxValue
                ? PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(minRemaining, _simTime, _reducedFlash)
                : 1.0f;
        }

        private void RefreshDisplayedSpText()
        {
            int sp = _scoreDomain.DisplayedSp;
            if (_cachedDisplayedSp == sp)
                return;

            _cachedDisplayedSp = sp;
            if (sp >= 0 && sp <= MaxCachedSpLabelValue)
                _displayedSpText = SpCounterLabelCache[sp];
            else
                _displayedSpText = $"SP: {sp}";
        }

        private void SubscribePowerUpManager(CoopPowerUpManager mgr)
        {
            UnsubscribePowerUpManager();
            if (mgr == null)
                return;

            mgr.PowerUpActivated += HandlePowerUpActivated;
            mgr.PowerUpExpired += HandlePowerUpExpired;
            _subscribedPowerUpManager = mgr;
        }

        private void UnsubscribePowerUpManager()
        {
            if (_subscribedPowerUpManager != null)
            {
                _subscribedPowerUpManager.PowerUpActivated -= HandlePowerUpActivated;
                _subscribedPowerUpManager.PowerUpExpired -= HandlePowerUpExpired;
                _subscribedPowerUpManager = null;
            }
        }

        private void StopAllTweensAndResetVisuals()
        {
            if (_spScaleTween.isAlive) _spScaleTween.Stop();
            if (_vignetteTween.isAlive) _vignetteTween.Stop();
            if (_bannerTween.isAlive) _bannerTween.Stop();
            _vignetteDuration = 0f;
            _bannerDuration = 0f;
            ActiveVignetteAlpha = 0f;
            ActiveBannerAlpha = 0f;
            ActiveBannerScale = 1f;
            SpCounterScale = 1f;
            BuffBlinkAlpha = 1f;
        }

        private void EnsureVignetteTexture()
        {
            if (_vignetteTex != null)
                return;

            const int size = VignetteTextureSize;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: false);
            tex.name = "S032F_PowerUpEdgeVignette";
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            var pixels = new Color32[size * size];
            float invHalf = 1f / ((size - 1) * 0.5f);
            float center = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - center) * invHalf;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - center) * invHalf;
                    float dist = Mathf.Sqrt(nx * nx + ny * ny);
                    // Keep center 100% transparent up to normalized radius 0.52 so crosshair stays unobstructed.
                    float edge = Mathf.Clamp01((dist - 0.52f) / 0.72f);
                    float smooth = edge * edge * (3f - 2f * edge);
                    byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(smooth * 255f), 0, 255);
                    pixels[y * size + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            _vignetteTex = tex;
        }

        private void EnsureBannerStyle(GUIStyle template)
        {
            if (_bannerStyle != null)
                return;

            _bannerStyle = template != null
                ? new GUIStyle(template)
                : new GUIStyle(GUI.skin.label);
            _bannerStyle.fontSize = 24;
            _bannerStyle.fontStyle = FontStyle.Bold;
            _bannerStyle.alignment = TextAnchor.MiddleCenter;
        }

        private static string[] BuildSpCounterLabelCache()
        {
            var cache = new string[MaxCachedSpLabelValue + 1];
            for (int i = 0; i <= MaxCachedSpLabelValue; i++)
                cache[i] = $"SP: {i}";
            return cache;
        }

        private static string[] BuildSecondsLabelCache()
        {
            var cache = new string[MaxCachedSecondsValue + 1];
            for (int i = 0; i <= MaxCachedSecondsValue; i++)
                cache[i] = $"{i}s";
            return cache;
        }
    }
}
