using System;
using Coffee.UIEffects;
using Coffee.UIExtensions;
using LastSignal.CoopZombies.Domain;
using PrimeTween;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S034B Visceral HUD Shader &amp; Canvas Particle Presenter:
    /// Drives URP-native UIEffect shaders (Low-HP peripheral vignette/blur, Power-Up banner
    /// dissolve reveal, Relay/Exfil radio interference glitch) and 3 pre-warmed UIParticle
    /// emitters inside a Screen-Space Overlay Canvas with zero extra cameras, zero RenderTextures,
    /// and 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopHudShaderAndParticlePresenter : MonoBehaviour
    {
        public const int SpSparkMaxParticles = 24;
        public const int PowerUpBurstMaxParticles = 24;
        public const int WaveEmberMaxParticles = 28;
        public const float PowerUpBannerRevealSeconds = 0.160f;
        public const float PowerUpBannerHoldSeconds = 1.550f;
        public const float PowerUpBannerDissolveOutSeconds = 0.250f;
        private const int SparkTextureSize = 32;
        private const int VignetteTextureSize = 64;
        private const int BannerGlowWidth = 64;
        private const int BannerGlowHeight = 16;

        private static readonly Action<CoopHudShaderAndParticlePresenter, float> ApplyBannerDissolveCallback =
            static (p, value) => p.SetBannerDissolveTarget(value);

        private static readonly Color SpGoldColor = new Color(1.00f, 0.82f, 0.24f, 1f);
        private static readonly Color MaxAmmoCyanColor = new Color(0.18f, 0.86f, 1.00f, 1f);
        private static readonly Color InstaCrimsonColor = new Color(0.98f, 0.22f, 0.24f, 1f);
        private static readonly Color DoubleGoldColor = new Color(1.00f, 0.82f, 0.20f, 1f);
        private static readonly Color SurgeVioletColor = new Color(0.68f, 0.38f, 1.00f, 1f);
        private static readonly Color CarpenterAmberColor = new Color(0.98f, 0.62f, 0.18f, 1f);
        private static readonly Color WaveEmberColor = new Color(1.00f, 0.56f, 0.18f, 1f);
        private static readonly Color ExfilEmberColor = new Color(0.24f, 0.88f, 0.98f, 1f);
        private static readonly Color LowHealthCrimsonColor = new Color(0.85f, 0.08f, 0.08f, 1f);
        private static readonly Color PowerUpGlowColor = new Color(0.95f, 0.92f, 0.72f, 0.16f);

        [Header("Dependencies")]
        [SerializeField] private CoopDopamineFeedbackPresenter _dopaminePresenter;
        [SerializeField] private Canvas _hudCanvas;

        [Header("UIEffect Widgets")]
        [SerializeField] private Image _lowHealthVignetteImage;
        [SerializeField] private UIEffect _lowHealthVignetteEffect;
        [SerializeField] private Image _powerUpBannerImage;
        [SerializeField] private UIEffect _powerUpBannerEffect;
        [SerializeField] private Image _radioBannerImage;
        [SerializeField] private UIEffect _radioBannerEffect;

        [Header("UIParticle Emitters")]
        [SerializeField] private UIParticle _spSparkUiParticle;
        [SerializeField] private ParticleSystem _spSparkParticleSystem;
        [SerializeField] private UIParticle _powerUpBurstUiParticle;
        [SerializeField] private ParticleSystem _powerUpBurstParticleSystem;
        [SerializeField] private UIParticle _waveEmberUiParticle;
        [SerializeField] private ParticleSystem _waveEmberParticleSystem;

        [Header("Accessibility & Quality")]
        [SerializeField] private bool _reducedFlash;
        [SerializeField] private int _qualityLevelOverride = -1;

        private readonly HudVisualJuiceDomain _domain = new HudVisualJuiceDomain();

        private CoopDopamineFeedbackPresenter _subscribedDopamine;
        private Tween _powerUpBannerTween;
        private ParticleSystem.EmitParams _cachedEmitParams;
        private HudShaderFeedbackState _currentState;

        private Texture2D _vignetteTex;
        private Sprite _vignetteSprite;
        private Texture2D _powerUpBannerTex;
        private Sprite _powerUpBannerSprite;
        private Texture2D _sparkTex;
        private Material _sharedSparkMaterial;
        private bool _ownsVignetteAssets;
        private bool _ownsBannerGlowAssets;
        private bool _ownsSparkAssets;

        private float _healthRatio01 = 1f;
        private float _bannerDissolveProgress = 1f;
        private float _powerUpBannerAutoHideRemaining = -1f;
        private bool _isAutoDissolvingBanner;
        private float _simTime;
        private int _lastManualTickFrame = -1;

        private float _appliedLowHpEdge = -1f;
        private float _appliedLowHpBlur = -1f;
        private float _appliedBannerDissolve = -1f;
        private float _appliedRadioGlitch = -1f;
        private bool _hasAppliedState;

        public HudShaderFeedbackState CurrentShaderState => _currentState;
        public bool IsLowHealthVignetteEffectEnabled => _lowHealthVignetteEffect != null && _lowHealthVignetteEffect.enabled;
        public bool IsPowerUpBannerEffectEnabled => _powerUpBannerEffect != null && _powerUpBannerEffect.enabled;
        public bool IsRadioBannerEffectEnabled => _radioBannerEffect != null && _radioBannerEffect.enabled;
        public ParticleSystem SpSparkParticleSystem => _spSparkParticleSystem;
        public ParticleSystem PowerUpBurstParticleSystem => _powerUpBurstParticleSystem;
        public ParticleSystem WaveEmberParticleSystem => _waveEmberParticleSystem;
        public MaskableGraphic SpSparkUiParticle => _spSparkUiParticle;
        public MaskableGraphic PowerUpBurstUiParticle => _powerUpBurstUiParticle;
        public MaskableGraphic WaveEmberUiParticle => _waveEmberUiParticle;
        public Canvas HudCanvas => _hudCanvas;
        public bool HasActiveTweens => _powerUpBannerTween.isAlive;
        public bool IsLowQualityPreset =>
            (_qualityLevelOverride >= 0 ? _qualityLevelOverride : QualitySettings.GetQualityLevel()) <= 0;

        public int SpSparkEmissionCount { get; private set; }
        public int PowerUpBurstEmissionCount { get; private set; }
        public int WaveEmberEmissionCount { get; private set; }
        public int ShaderPropertyWriteCount { get; private set; }

        private void Awake()
        {
            EnsureHudRig();
            _currentState = new HudShaderFeedbackState(0f, 0f, 1f, 0f);
            ApplyShaderState(in _currentState, force: true);
        }

        private void OnEnable()
        {
            EnsureHudRig();
            SubscribeDopamine(_dopaminePresenter);
            ApplyShaderState(in _currentState, force: true);
        }

        private void OnDisable()
        {
            UnsubscribeDopamine();
            if (_powerUpBannerTween.isAlive)
                _powerUpBannerTween.Stop();

            ClearAllEmitters();
            DisableAllEffects();
            _domain.Reset();
            _bannerDissolveProgress = 1f;
            _powerUpBannerAutoHideRemaining = -1f;
            _isAutoDissolvingBanner = false;
            _hasAppliedState = false;
            _currentState = new HudShaderFeedbackState(0f, 0f, 1f, 0f);
        }

        private void OnDestroy()
        {
            UnsubscribeDopamine();
            if (_powerUpBannerTween.isAlive)
                _powerUpBannerTween.Stop();

            CleanupOwnedAssets();
        }

        private void Update()
        {
            if (_lastManualTickFrame == Time.frameCount)
                return;

            Tick(Time.deltaTime, Time.time);
        }

        public void Configure(CoopDopamineFeedbackPresenter dopaminePresenter)
        {
            EnsureHudRig();
            if (_dopaminePresenter != dopaminePresenter)
            {
                _dopaminePresenter = dopaminePresenter;
                if (isActiveAndEnabled)
                    SubscribeDopamine(dopaminePresenter);
            }
            else if (isActiveAndEnabled && dopaminePresenter != null && _subscribedDopamine != dopaminePresenter)
            {
                SubscribeDopamine(dopaminePresenter);
            }
        }

        public void SetHealthRatio(float healthRatio01)
        {
            _healthRatio01 = float.IsNaN(healthRatio01) ? 1f : Mathf.Clamp01(healthRatio01);
        }

        public void SetReducedFlash(bool reducedFlash)
        {
            _reducedFlash = reducedFlash;
        }

        public void SetQualityLevelOverride(int qualityLevel)
        {
            _qualityLevelOverride = qualityLevel;
            bool allowParticles = !IsLowQualityPreset;
            SetEmitterEnabled(_spSparkUiParticle, _spSparkParticleSystem, allowParticles);
            SetEmitterEnabled(_powerUpBurstUiParticle, _powerUpBurstParticleSystem, allowParticles);
            SetEmitterEnabled(_waveEmberUiParticle, _waveEmberParticleSystem, allowParticles);
        }

        public void Tick(float dt, float simTime)
        {
            EnsureHudRig();
            _lastManualTickFrame = Time.frameCount;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            _simTime = (float.IsNaN(simTime) || float.IsInfinity(simTime)) ? _simTime + safeDt : simTime;

            if (_powerUpBannerAutoHideRemaining >= 0f)
            {
                _powerUpBannerAutoHideRemaining -= safeDt;
                if (_powerUpBannerAutoHideRemaining <= 0f)
                {
                    _powerUpBannerAutoHideRemaining = -1f;
                    _isAutoDissolvingBanner = true;
                }
            }

            if (_isAutoDissolvingBanner)
            {
                if (_powerUpBannerTween.isAlive)
                    _powerUpBannerTween.Stop();

                float step = PowerUpBannerDissolveOutSeconds > 0.001f ? safeDt / PowerUpBannerDissolveOutSeconds : 1f;
                _bannerDissolveProgress = Mathf.MoveTowards(_bannerDissolveProgress, 1f, step);
                if (_bannerDissolveProgress >= 0.999f)
                {
                    _bannerDissolveProgress = 1f;
                    _isAutoDissolvingBanner = false;
                }
            }

            bool effectiveReducedFlash = _reducedFlash || (_dopaminePresenter != null && _dopaminePresenter.ReducedFlash);
            _currentState = _domain.Step(safeDt, _simTime, _healthRatio01, _bannerDissolveProgress, effectiveReducedFlash);
            ApplyShaderState(in _currentState, force: !_hasAppliedState);
        }

        public void TriggerKillSpSparks(int spDelta)
        {
            if (spDelta < 100)
                return;

            EnsureHudRig();
            if (IsLowQualityPreset || _spSparkParticleSystem == null)
                return;

            if (!_domain.TryConsumeSpSparkThrottle(_simTime))
                return;

            int count = HudVisualJuiceDomain.GetDefaultBurstCount(HudParticleBurstKind.SpHeadshotGoldSparks);
            _cachedEmitParams.startColor = SpGoldColor;
            _cachedEmitParams.applyShapeToPosition = true;
            _spSparkParticleSystem.Emit(_cachedEmitParams, count);
            SpSparkEmissionCount++;
        }

        public void TriggerPowerUpFeedback(PowerUpType type)
        {
            EnsureHudRig();

            if (_powerUpBannerTween.isAlive)
                _powerUpBannerTween.Stop();

            _bannerDissolveProgress = 1f;
            _isAutoDissolvingBanner = false;
            _powerUpBannerAutoHideRemaining = PowerUpBannerRevealSeconds + PowerUpBannerHoldSeconds;
            _powerUpBannerTween = Tween.Custom(
                this,
                1f,
                0f,
                PowerUpBannerRevealSeconds,
                ApplyBannerDissolveCallback,
                Ease.OutQuad);

            if (!IsLowQualityPreset && _powerUpBurstParticleSystem != null)
            {
                int count = HudVisualJuiceDomain.GetDefaultBurstCount(HudParticleBurstKind.PowerUpPickupBurst);
                _cachedEmitParams.startColor = GetPowerUpBurstColor(type);
                _cachedEmitParams.applyShapeToPosition = true;
                _powerUpBurstParticleSystem.Emit(_cachedEmitParams, count);
                PowerUpBurstEmissionCount++;
            }
        }

        public void TriggerPowerUpExpireDissolve(PowerUpType _)
        {
            EnsureHudRig();

            _powerUpBannerAutoHideRemaining = -1f;
            _isAutoDissolvingBanner = false;
            if (_powerUpBannerTween.isAlive)
                _powerUpBannerTween.Stop();

            _powerUpBannerTween = Tween.Custom(
                this,
                _bannerDissolveProgress,
                1f,
                PowerUpBannerDissolveOutSeconds,
                ApplyBannerDissolveCallback,
                Ease.InQuad);
        }

        public void TriggerWaveBannerFeedback(string _, bool isExfilOrRelayAlert)
        {
            EnsureHudRig();

            if (isExfilOrRelayAlert)
                TriggerRadioGlitch();

            if (!IsLowQualityPreset && _waveEmberParticleSystem != null)
            {
                HudParticleBurstKind kind = isExfilOrRelayAlert
                    ? HudParticleBurstKind.ExfilAlertPulse
                    : HudParticleBurstKind.WaveCompleteEmbers;
                int count = HudVisualJuiceDomain.GetDefaultBurstCount(kind);
                _cachedEmitParams.startColor = isExfilOrRelayAlert ? ExfilEmberColor : WaveEmberColor;
                _cachedEmitParams.applyShapeToPosition = true;
                _waveEmberParticleSystem.Emit(_cachedEmitParams, count);
                WaveEmberEmissionCount++;
            }
        }

        public void TriggerRadioGlitch(float durationSeconds = HudVisualJuiceDomain.DefaultRadioGlitchDurationSeconds)
        {
            _domain.TriggerRadioGlitch(durationSeconds);
        }

        private void SetBannerDissolveTarget(float value)
        {
            _bannerDissolveProgress = Mathf.Clamp01(value);
        }

        private void ApplyShaderState(in HudShaderFeedbackState state, bool force)
        {
            _hasAppliedState = true;

            if (_lowHealthVignetteEffect != null && _lowHealthVignetteImage != null)
            {
                bool wantLowHp = state.LowHealthEdgeIntensity01 > 0.001f;
                if (!wantLowHp)
                {
                    if (_lowHealthVignetteEffect.enabled || _lowHealthVignetteImage.enabled || force)
                    {
                        _lowHealthVignetteEffect.enabled = false;
                        _lowHealthVignetteImage.enabled = false;
                        _appliedLowHpEdge = 0f;
                        _appliedLowHpBlur = 0f;
                    }
                }
                else
                {
                    if (!_lowHealthVignetteImage.enabled)
                        _lowHealthVignetteImage.enabled = true;
                    if (!_lowHealthVignetteEffect.enabled)
                        _lowHealthVignetteEffect.enabled = true;

                    bool dirty = force
                        || Mathf.Abs(state.LowHealthEdgeIntensity01 - _appliedLowHpEdge) > HudVisualJuiceDomain.PropertyDirtyThreshold
                        || Mathf.Abs(state.LowHealthBlurFactor01 - _appliedLowHpBlur) > HudVisualJuiceDomain.PropertyDirtyThreshold;
                    if (dirty)
                    {
                        _appliedLowHpEdge = state.LowHealthEdgeIntensity01;
                        _appliedLowHpBlur = state.LowHealthBlurFactor01;

                        Color c = LowHealthCrimsonColor;
                        c.a = Mathf.Clamp01(state.LowHealthEdgeIntensity01);
                        _lowHealthVignetteImage.color = c;
                        _lowHealthVignetteEffect.colorIntensity = Mathf.Clamp01(state.LowHealthEdgeIntensity01);
                        _lowHealthVignetteEffect.samplingIntensity = Mathf.Clamp(
                            state.LowHealthBlurFactor01,
                            0f,
                            HudVisualJuiceDomain.MaxLowHealthBlurFactor);
                        ShaderPropertyWriteCount++;
                    }
                }
            }

            if (_powerUpBannerEffect != null && _powerUpBannerImage != null)
            {
                bool wantBanner = state.BannerDissolve01 < 0.995f || _powerUpBannerTween.isAlive;
                if (!wantBanner)
                {
                    if (_powerUpBannerEffect.enabled || _powerUpBannerImage.enabled || force)
                    {
                        _powerUpBannerEffect.enabled = false;
                        _powerUpBannerImage.enabled = false;
                        _appliedBannerDissolve = 1f;
                    }
                }
                else
                {
                    if (!_powerUpBannerImage.enabled)
                        _powerUpBannerImage.enabled = true;
                    if (!_powerUpBannerEffect.enabled)
                        _powerUpBannerEffect.enabled = true;

                    bool dirty = force
                        || Mathf.Abs(state.BannerDissolve01 - _appliedBannerDissolve) > HudVisualJuiceDomain.PropertyDirtyThreshold;
                    if (dirty)
                    {
                        _appliedBannerDissolve = state.BannerDissolve01;
                        _powerUpBannerEffect.transitionRate = state.BannerDissolve01;
                        ShaderPropertyWriteCount++;
                    }
                }
            }

            if (_radioBannerEffect != null && _radioBannerImage != null)
            {
                bool wantGlitch = state.RadioGlitchIntensity01 > 0.001f;
                if (!wantGlitch)
                {
                    if (_radioBannerEffect.enabled || _radioBannerImage.enabled || force)
                    {
                        _radioBannerEffect.enabled = false;
                        _radioBannerImage.enabled = false;
                        _appliedRadioGlitch = 0f;
                    }
                }
                else
                {
                    if (!_radioBannerImage.enabled)
                        _radioBannerImage.enabled = true;
                    if (!_radioBannerEffect.enabled)
                        _radioBannerEffect.enabled = true;

                    bool dirty = force
                        || Mathf.Abs(state.RadioGlitchIntensity01 - _appliedRadioGlitch) > HudVisualJuiceDomain.PropertyDirtyThreshold;
                    if (dirty)
                    {
                        _appliedRadioGlitch = state.RadioGlitchIntensity01;
                        _radioBannerEffect.samplingIntensity = state.RadioGlitchIntensity01 * 0.45f;
                        _radioBannerEffect.toneIntensity = state.RadioGlitchIntensity01 * 0.35f;
                        ShaderPropertyWriteCount++;
                    }
                }
            }
        }

        private void EnsureHudRig()
        {
            EnsureSharedAssets();

            if (_hudCanvas == null)
            {
                var canvasGo = new GameObject("S034B_HudVisualJuiceCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                canvasGo.transform.SetParent(transform, false);
                _hudCanvas = canvasGo.GetComponent<Canvas>();
                _hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _hudCanvas.sortingOrder = 50;

                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }

            Transform canvasRoot = _hudCanvas.transform;

            if (_lowHealthVignetteImage == null || _lowHealthVignetteEffect == null)
            {
                var go = new GameObject("LowHealthVignette", typeof(RectTransform), typeof(Image), typeof(UIEffect));
                go.transform.SetParent(canvasRoot, false);
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                _lowHealthVignetteImage = go.GetComponent<Image>();
                _lowHealthVignetteImage.sprite = _vignetteSprite;
                _lowHealthVignetteImage.type = Image.Type.Simple;
                _lowHealthVignetteImage.color = Color.clear;
                _lowHealthVignetteImage.raycastTarget = false;

                _lowHealthVignetteEffect = go.GetComponent<UIEffect>();
                _lowHealthVignetteEffect.colorFilter = ColorFilter.Multiply;
                _lowHealthVignetteEffect.color = LowHealthCrimsonColor;
                _lowHealthVignetteEffect.colorIntensity = 0f;
                _lowHealthVignetteEffect.samplingFilter = SamplingFilter.BlurFast;
                _lowHealthVignetteEffect.samplingIntensity = 0f;
                _lowHealthVignetteEffect.enabled = false;
                _lowHealthVignetteImage.enabled = false;
            }

            if (_powerUpBannerImage == null || _powerUpBannerEffect == null)
            {
                var go = new GameObject("PowerUpBannerEffect", typeof(RectTransform), typeof(Image), typeof(UIEffect));
                go.transform.SetParent(canvasRoot, false);
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.78f);
                rt.anchorMax = new Vector2(0.5f, 0.78f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(460f, 52f);
                rt.anchoredPosition = Vector2.zero;

                _powerUpBannerImage = go.GetComponent<Image>();
                _powerUpBannerImage.sprite = _powerUpBannerSprite;
                _powerUpBannerImage.type = Image.Type.Simple;
                _powerUpBannerImage.color = PowerUpGlowColor;
                _powerUpBannerImage.raycastTarget = false;

                _powerUpBannerEffect = go.GetComponent<UIEffect>();
                _powerUpBannerEffect.transitionFilter = TransitionFilter.Dissolve;
                _powerUpBannerEffect.transitionRate = 1f;
                _powerUpBannerEffect.colorFilter = ColorFilter.Additive;
                _powerUpBannerEffect.colorIntensity = 0.25f;
                _powerUpBannerEffect.enabled = false;
                _powerUpBannerImage.enabled = false;
            }

            if (_radioBannerImage == null || _radioBannerEffect == null)
            {
                var go = new GameObject("RadioObjectiveBannerEffect", typeof(RectTransform), typeof(Image), typeof(UIEffect));
                go.transform.SetParent(canvasRoot, false);
                RectTransform rt = go.GetComponent<RectTransform>();
                rt.anchorMin = new Vector2(0.5f, 0.90f);
                rt.anchorMax = new Vector2(0.5f, 0.90f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(620f, 36f);
                rt.anchoredPosition = Vector2.zero;

                _radioBannerImage = go.GetComponent<Image>();
                _radioBannerImage.color = new Color(0.18f, 0.85f, 0.98f, 0.30f);
                _radioBannerImage.raycastTarget = false;

                _radioBannerEffect = go.GetComponent<UIEffect>();
                _radioBannerEffect.samplingFilter = SamplingFilter.RgbShift;
                _radioBannerEffect.samplingIntensity = 0f;
                _radioBannerEffect.toneFilter = ToneFilter.Posterize;
                _radioBannerEffect.toneIntensity = 0f;
                _radioBannerEffect.enabled = false;
                _radioBannerImage.enabled = false;
            }

            if (_spSparkUiParticle == null || _spSparkParticleSystem == null)
            {
                CreateUiParticleEmitter(
                    canvasRoot,
                    "SpSparkUIParticle",
                    new Vector2(1f, 0f),
                    new Vector2(-260f, 88f),
                    SpSparkMaxParticles,
                    0.35f,
                    14f,
                    0.22f,
                    0.18f,
                    out _spSparkUiParticle,
                    out _spSparkParticleSystem);
            }

            if (_powerUpBurstUiParticle == null || _powerUpBurstParticleSystem == null)
            {
                CreateUiParticleEmitter(
                    canvasRoot,
                    "PowerUpBurstUIParticle",
                    new Vector2(0.5f, 0.78f),
                    Vector2.zero,
                    PowerUpBurstMaxParticles,
                    0.55f,
                    22f,
                    0.35f,
                    0.08f,
                    out _powerUpBurstUiParticle,
                    out _powerUpBurstParticleSystem);
            }

            if (_waveEmberUiParticle == null || _waveEmberParticleSystem == null)
            {
                CreateUiParticleEmitter(
                    canvasRoot,
                    "ExfilEmberUIParticle",
                    new Vector2(0.5f, 0.86f),
                    Vector2.zero,
                    WaveEmberMaxParticles,
                    0.95f,
                    10f,
                    0.28f,
                    -0.25f,
                    out _waveEmberUiParticle,
                    out _waveEmberParticleSystem);
            }
        }

        private void CreateUiParticleEmitter(
            Transform parent,
            string emitterName,
            Vector2 anchor,
            Vector2 anchoredPosition,
            int maxParticles,
            float lifetimeSeconds,
            float startSpeed,
            float startSize,
            float gravityModifier,
            out UIParticle uiParticle,
            out ParticleSystem particleSystem)
        {
            var hostGo = new GameObject(emitterName, typeof(RectTransform), typeof(UIParticle));
            hostGo.transform.SetParent(parent, false);
            RectTransform rt = hostGo.GetComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(32f, 32f);
            rt.anchoredPosition = anchoredPosition;

            uiParticle = hostGo.GetComponent<UIParticle>();
            uiParticle.scale = 100f;
            uiParticle.meshSharing = UIParticle.MeshSharing.Auto;
            uiParticle.autoScalingMode = UIParticle.AutoScalingMode.UIParticle;
            uiParticle.raycastTarget = false;

            var psGo = new GameObject("ParticleSystem", typeof(RectTransform), typeof(ParticleSystem));
            psGo.transform.SetParent(hostGo.transform, false);
            particleSystem = psGo.GetComponent<ParticleSystem>();

            ParticleSystem.MainModule main = particleSystem.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = maxParticles;
            main.startLifetime = lifetimeSeconds;
            main.startSpeed = startSpeed;
            main.startSize = startSize;
            main.gravityModifier = gravityModifier;

            ParticleSystem.EmissionModule emission = particleSystem.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = particleSystem.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.25f;

            var renderer = particleSystem.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && _sharedSparkMaterial != null)
                renderer.sharedMaterial = _sharedSparkMaterial;

            particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            uiParticle.RefreshParticles();
        }

        private void EnsureSharedAssets()
        {
            if (_vignetteTex == null)
            {
                const int size = VignetteTextureSize;
                _vignetteTex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: false);
                _vignetteTex.name = "S034B_LowHpVignette";
                _vignetteTex.hideFlags = HideFlags.HideAndDontSave;
                _vignetteTex.wrapMode = TextureWrapMode.Clamp;
                _vignetteTex.filterMode = FilterMode.Bilinear;

                var pixels = new Color32[size * size];
                float center = (size - 1) * 0.5f;
                float invHalf = 1f / center;
                for (int y = 0; y < size; y++)
                {
                    float ny = (y - center) * invHalf;
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x - center) * invHalf;
                        float dist = Mathf.Sqrt(nx * nx + ny * ny);
                        float edge = Mathf.Clamp01((dist - 0.52f) / 0.72f);
                        float smooth = edge * edge * (3f - 2f * edge);
                        byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(smooth * 255f), 0, 255);
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }

                _vignetteTex.SetPixels32(pixels);
                _vignetteTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                _vignetteSprite = Sprite.Create(
                    _vignetteTex,
                    new Rect(0f, 0f, size, size),
                    new Vector2(0.5f, 0.5f),
                    100f);
                _vignetteSprite.hideFlags = HideFlags.HideAndDontSave;
                _ownsVignetteAssets = true;
            }

            if (_powerUpBannerTex == null)
            {
                _powerUpBannerTex = new Texture2D(BannerGlowWidth, BannerGlowHeight, TextureFormat.RGBA32, mipChain: false, linear: false);
                _powerUpBannerTex.name = "S034B_BannerSoftGlow";
                _powerUpBannerTex.hideFlags = HideFlags.HideAndDontSave;
                _powerUpBannerTex.wrapMode = TextureWrapMode.Clamp;
                _powerUpBannerTex.filterMode = FilterMode.Bilinear;

                var pixels = new Color32[BannerGlowWidth * BannerGlowHeight];
                for (int y = 0; y < BannerGlowHeight; y++)
                {
                    float ny = Mathf.Abs((y + 0.5f) / BannerGlowHeight * 2f - 1f);
                    float fallY = Mathf.Clamp01(1f - ny * ny);
                    for (int x = 0; x < BannerGlowWidth; x++)
                    {
                        float nx = Mathf.Abs((x + 0.5f) / BannerGlowWidth * 2f - 1f);
                        float fallX = Mathf.Clamp01(1f - nx * nx);
                        float glow = fallX * fallX * fallY * fallY;
                        byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(glow * 255f), 0, 255);
                        pixels[y * BannerGlowWidth + x] = new Color32(255, 255, 255, a);
                    }
                }

                _powerUpBannerTex.SetPixels32(pixels);
                _powerUpBannerTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                _powerUpBannerSprite = Sprite.Create(
                    _powerUpBannerTex,
                    new Rect(0f, 0f, BannerGlowWidth, BannerGlowHeight),
                    new Vector2(0.5f, 0.5f),
                    100f);
                _powerUpBannerSprite.hideFlags = HideFlags.HideAndDontSave;
                _ownsBannerGlowAssets = true;
            }

            if (_sparkTex == null)
            {
                const int size = SparkTextureSize;
                _sparkTex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: false);
                _sparkTex.name = "S034B_SoftSpark";
                _sparkTex.hideFlags = HideFlags.HideAndDontSave;
                _sparkTex.wrapMode = TextureWrapMode.Clamp;
                _sparkTex.filterMode = FilterMode.Bilinear;

                var pixels = new Color32[size * size];
                float center = (size - 1) * 0.5f;
                float invHalf = 1f / center;
                for (int y = 0; y < size; y++)
                {
                    float ny = (y - center) * invHalf;
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x - center) * invHalf;
                        float dist = Mathf.Sqrt(nx * nx + ny * ny);
                        float falloff = Mathf.Clamp01(1f - dist);
                        float glow = falloff * falloff;
                        byte a = (byte)Mathf.Clamp(Mathf.RoundToInt(glow * 255f), 0, 255);
                        pixels[y * size + x] = new Color32(255, 255, 255, a);
                    }
                }

                _sparkTex.SetPixels32(pixels);
                _sparkTex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                    ?? Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    _sharedSparkMaterial = new Material(shader);
                    _sharedSparkMaterial.name = "S034B_SoftSparkMat";
                    _sharedSparkMaterial.hideFlags = HideFlags.HideAndDontSave;
                    _sharedSparkMaterial.mainTexture = _sparkTex;
                }

                _ownsSparkAssets = true;
            }
        }

        private void SubscribeDopamine(CoopDopamineFeedbackPresenter presenter)
        {
            UnsubscribeDopamine();
            if (presenter == null)
                return;

            presenter.OnKillSpAwarded += TriggerKillSpSparks;
            presenter.OnPowerUpActivated += TriggerPowerUpFeedback;
            presenter.OnPowerUpExpired += TriggerPowerUpExpireDissolve;
            presenter.OnWaveBannerShown += TriggerWaveBannerFeedback;
            _subscribedDopamine = presenter;
        }

        private void UnsubscribeDopamine()
        {
            if (_subscribedDopamine != null)
            {
                _subscribedDopamine.OnKillSpAwarded -= TriggerKillSpSparks;
                _subscribedDopamine.OnPowerUpActivated -= TriggerPowerUpFeedback;
                _subscribedDopamine.OnPowerUpExpired -= TriggerPowerUpExpireDissolve;
                _subscribedDopamine.OnWaveBannerShown -= TriggerWaveBannerFeedback;
                _subscribedDopamine = null;
            }
        }

        private void ClearAllEmitters()
        {
            ClearEmitter(_spSparkParticleSystem);
            ClearEmitter(_powerUpBurstParticleSystem);
            ClearEmitter(_waveEmberParticleSystem);
        }

        private void DisableAllEffects()
        {
            if (_lowHealthVignetteEffect != null)
                _lowHealthVignetteEffect.enabled = false;
            if (_lowHealthVignetteImage != null)
                _lowHealthVignetteImage.enabled = false;
            if (_powerUpBannerEffect != null)
                _powerUpBannerEffect.enabled = false;
            if (_powerUpBannerImage != null)
                _powerUpBannerImage.enabled = false;
            if (_radioBannerEffect != null)
                _radioBannerEffect.enabled = false;
            if (_radioBannerImage != null)
                _radioBannerImage.enabled = false;
        }

        private static void ClearEmitter(ParticleSystem ps)
        {
            if (ps != null)
                ps.Clear(true);
        }

        private static void SetEmitterEnabled(UIParticle uiParticle, ParticleSystem ps, bool enabled)
        {
            if (uiParticle != null)
                uiParticle.enabled = enabled;
            if (!enabled && ps != null)
                ps.Clear(true);
        }

        private static Color GetPowerUpBurstColor(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.MaxAmmo:
                    return MaxAmmoCyanColor;
                case PowerUpType.InstaDismember:
                    return InstaCrimsonColor;
                case PowerUpType.DoubleSignal:
                    return DoubleGoldColor;
                case PowerUpType.PowerSurge:
                    return SurgeVioletColor;
                case PowerUpType.Carpenter:
                    return CarpenterAmberColor;
                default:
                    PowerUpVisualSpec spec = PowerUpFeedbackDomain.GetSpec(type);
                    return new Color(spec.FlashR, spec.FlashG, spec.FlashB, 1f);
            }
        }

        private void CleanupOwnedAssets()
        {
            if (_ownsVignetteAssets)
            {
                DestroyOwnedObject(_vignetteSprite);
                DestroyOwnedObject(_vignetteTex);
                _vignetteSprite = null;
                _vignetteTex = null;
                _ownsVignetteAssets = false;
            }

            if (_ownsBannerGlowAssets)
            {
                DestroyOwnedObject(_powerUpBannerSprite);
                DestroyOwnedObject(_powerUpBannerTex);
                _powerUpBannerSprite = null;
                _powerUpBannerTex = null;
                _ownsBannerGlowAssets = false;
            }

            if (_ownsSparkAssets)
            {
                DestroyOwnedObject(_sharedSparkMaterial);
                DestroyOwnedObject(_sparkTex);
                _sharedSparkMaterial = null;
                _sparkTex = null;
                _ownsSparkAssets = false;
            }
        }

        private static void DestroyOwnedObject(UnityEngine.Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
