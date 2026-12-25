using System;
using LastSignal.CoopZombies.Domain;
using PrimeTween;
using TMPEffects.CharacterData;
using TMPEffects.Components;
using TMPEffects.Components.Animator;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S034C Kinetic Combat Typography &amp; Priority Callout Presenter:
    /// Arbitrates overlapping HUD callouts via pure C# KineticCalloutDomain (4-slot priority queue),
    /// drives TMPEffects (TMPAnimator + TMPWriter) from 100% pre-cached zero-GC lookup tables,
    /// disables TMPAnimator when idle (0.00 ms CPU), enforces >= 60 ms radio-beep throttling,
    /// and provides ReducedMotion static-text parity with full Turkish/English Noto Sans glyph support.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopKineticCalloutPresenter : MonoBehaviour
    {
        public const float FadeInSeconds = 0.12f;
        public const float FadeOutSeconds = 0.22f;
        public const float IdleAlphaEpsilon = 0.01f;
        public const float RadioBeepMinIntervalSeconds = 0.060f;
        public const int MaxPreCachedWave = 99;
        public const int MaxRelayNodes = 3;

        public const string TurkishEnglishGlyphVerificationSet =
            "ĞÜŞİÖÇğüşiöçABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789!-+() ";

        private const string KineticInstaDismember = "<shake maxx=4 minx=4 maxy=4 miny=4>INSTA-DISMEMBER!</shake>";
        private const string PlainInstaDismember = "INSTA-DISMEMBER!";
        private const string KineticMaxAmmo = "<jump>MAX AMMO</jump>";
        private const string PlainMaxAmmo = "MAX AMMO";
        private const string KineticDoubleSignal = "<wave>DOUBLE SIGNAL 2X</wave>";
        private const string PlainDoubleSignal = "DOUBLE SIGNAL 2X";
        private const string KineticPowerSurge = "<wave>POWER SURGE</wave>";
        private const string PlainPowerSurge = "POWER SURGE";
        private const string KineticCarpenter = "<jump>CARPENTER</jump>";
        private const string PlainCarpenter = "CARPENTER";

        private const string PlainPowerRestored = "POWER RESTORED";
        private const string KineticExfilSiegeActive = "<shake maxx=3 minx=3 maxy=3 miny=3>EXFIL SIEGE ACTIVE</shake>";
        private const string PlainExfilSiegeActive = "EXFIL SIEGE ACTIVE";
        private const string KineticExfilExtractNow = "<shake maxx=3 minx=3 maxy=3 miny=3>EXTRACT NOW</shake>";
        private const string PlainExfilExtractNow = "EXTRACT NOW";

        private const string KineticDoubleKill = "<jump>DOUBLE KILL</jump>";
        private const string PlainDoubleKill = "DOUBLE KILL";
        private const string KineticTripleKill = "<jump>TRIPLE KILL</jump>";
        private const string PlainTripleKill = "TRIPLE KILL";
        private const string KineticOverkill = "<shake maxx=3 minx=3 maxy=3 miny=3>OVERKILL</shake>";
        private const string PlainOverkill = "OVERKILL";
        private const string KineticHeadshotStreak = "<shake maxx=3 minx=3 maxy=3 miny=3>HEADSHOT STREAK</shake>";
        private const string PlainHeadshotStreak = "HEADSHOT STREAK";

        private static readonly string[] WaveKineticCache = BuildWaveCache(isKinetic: true);
        private static readonly string[] WavePlainCache = BuildWaveCache(isKinetic: false);
        private static readonly string[] RelayNodeOnlineCache = BuildRelayNodeCache();

        private static readonly Action<CoopKineticCalloutPresenter, float> ApplyFadeAlphaCallback =
            static (presenter, alpha) => presenter.ApplyFadeAlpha(alpha);

        [Header("UI & TMPEffects References")]
        [SerializeField] private TMP_Text _tmpText;
        [SerializeField] private TMPAnimator _tmpAnimator;
        [SerializeField] private TMPWriter _tmpWriter;
        [SerializeField] private CanvasGroup _canvasGroup;
        [SerializeField] private TMP_FontAsset _notoFontAsset;
        [SerializeField] private Font _notoFallbackFont;

        [Header("Gameplay Event Sources")]
        [SerializeField] private CoopDopamineFeedbackPresenter _dopaminePresenter;
        [SerializeField] private CoopRelayQuestController _relayQuestController;
        [SerializeField] private CoopExfilSiegeController _exfilSiegeController;

        [Header("Audio")]
        [SerializeField] private CoopPriorityAudioDirector _audioDirector;
        [SerializeField] private AudioClip _radioBeepClip;

        [Header("Accessibility")]
        [SerializeField] private bool _reducedMotion;

        private readonly KineticCalloutDomain _domain = new KineticCalloutDomain();

        private CoopDopamineFeedbackPresenter _subscribedDopamine;
        private TMP_FontAsset _runtimeFontAsset;
        private Tween _fadeTween;
        private string _lastAppliedTmpText;
        private ulong _appliedActivationVersion;
        private float _currentAlpha;
        private float _simTime;
        private float _lastRadioBeepSimTime = float.NegativeInfinity;
        private float _fadeInElapsed;
        private float _fadeInStartAlpha;
        private float _fadeOutElapsed;
        private float _fadeOutStartAlpha;
        private bool _isFadingIn;
        private bool _isFadingOut;
        private bool _subscribedWriterEvents;
        private int _lastManualTickFrame = -1;

        private int _cachedHighWaveNumber = -1;
        private string _cachedHighWaveKinetic = string.Empty;
        private string _cachedHighWavePlain = string.Empty;

        private bool _hasQuestBaseline;
        private byte _lastAlignedNodesBitmask;
        private RelayQuestStage _lastRelayStage;
        private bool _lastExfilSiegeActive;

        public KineticCalloutDomain Domain => _domain;
        public string ActiveDisplayText { get; private set; } = string.Empty;
        public float CurrentAlpha => _currentAlpha;
        public int RadioBeepTriggerCount { get; private set; }
        public int CalloutActivationCount { get; private set; }

        public bool IsAnimatorEnabled => _tmpAnimator != null && _tmpAnimator.enabled;
        public bool IsWriterEnabled => _tmpWriter != null && _tmpWriter.enabled;

        public bool ReducedMotion
        {
            get => _reducedMotion;
            set
            {
                if (_reducedMotion == value)
                    return;

                _reducedMotion = value;
                HandleReducedMotionChanged();
            }
        }

        private void Awake()
        {
            ResolveMissingComponents();
            EnsureNotoSansFontAsset();
            ForceIdleComponentState();
        }

        private void OnEnable()
        {
            ResolveMissingComponents();
            EnsureNotoSansFontAsset();
            SubscribeEventSources();
            SyncQuestBaseline();

            if (!_domain.HasActive)
                ForceIdleComponentState();
        }

        private void OnDisable()
        {
            UnsubscribeEventSources();
            UnsubscribeWriterEvents();
            StopFadeTween();
            _domain.Clear();
            _appliedActivationVersion = 0UL;
            ForceIdleComponentState();
        }

        private void OnDestroy()
        {
            UnsubscribeEventSources();
            UnsubscribeWriterEvents();
            StopFadeTween();
            _domain.Clear();

            if (_runtimeFontAsset != null)
            {
                if (Application.isPlaying)
                    Destroy(_runtimeFontAsset);
                else
                    DestroyImmediate(_runtimeFontAsset);
                _runtimeFontAsset = null;
            }
        }

        private void Update()
        {
            if (_lastManualTickFrame == Time.frameCount)
                return;

            TickCallout(Time.deltaTime, Time.time);
        }

        public void Configure(
            TMP_Text tmpText,
            TMPAnimator tmpAnimator,
            TMPWriter tmpWriter = null,
            CanvasGroup canvasGroup = null,
            TMP_FontAsset notoFontAsset = null,
            CoopDopamineFeedbackPresenter dopaminePresenter = null,
            CoopRelayQuestController relayQuestController = null,
            CoopExfilSiegeController exfilSiegeController = null,
            CoopPriorityAudioDirector audioDirector = null,
            AudioClip radioBeepClip = null)
        {
            _tmpText = tmpText;
            _tmpAnimator = tmpAnimator;
            _tmpWriter = tmpWriter;
            _canvasGroup = canvasGroup;

            if (notoFontAsset != null)
                _notoFontAsset = notoFontAsset;
            if (audioDirector != null)
                _audioDirector = audioDirector;
            if (radioBeepClip != null)
                _radioBeepClip = radioBeepClip;

            _relayQuestController = relayQuestController;
            _exfilSiegeController = exfilSiegeController;

            if (_dopaminePresenter != dopaminePresenter)
            {
                _dopaminePresenter = dopaminePresenter;
                if (isActiveAndEnabled)
                    SubscribeEventSources();
            }

            EnsureNotoSansFontAsset();
            SyncQuestBaseline();

            if (!_domain.HasActive)
                ForceIdleComponentState();
        }

        public bool IsSubscribedTo(CoopDopamineFeedbackPresenter presenter)
        {
            return presenter != null && _subscribedDopamine == presenter;
        }

        public bool EnsureNotoSansFontAsset()
        {
            if (_tmpText == null)
                return false;

            if (_notoFontAsset != null)
            {
                if (_tmpText.font != _notoFontAsset)
                    _tmpText.font = _notoFontAsset;
                return true;
            }

            if (_tmpText.font != null)
                return true;

            if (_notoFallbackFont != null)
            {
                if (_runtimeFontAsset == null)
                {
                    if (TMP_Settings.GetSettings() == null)
                        return false;

                    _runtimeFontAsset = TMP_FontAsset.CreateFontAsset(
                        _notoFallbackFont,
                        48,
                        6,
                        GlyphRenderMode.SDFAA,
                        1024,
                        1024,
                        AtlasPopulationMode.Dynamic,
                        enableMultiAtlasSupport: true);
                    if (_runtimeFontAsset != null)
                        _runtimeFontAsset.name = "S034C_NotoSans_RuntimeSDF";
                }

                if (_runtimeFontAsset != null)
                {
                    _tmpText.font = _runtimeFontAsset;
                    return true;
                }
            }

            return false;
        }

        public static bool VerifyFontSupportsTurkishAndEnglish(TMP_FontAsset fontAsset, out string missingCharacters)
        {
            if (fontAsset == null)
            {
                missingCharacters = TurkishEnglishGlyphVerificationSet;
                return false;
            }

            bool allAdded = fontAsset.TryAddCharacters(TurkishEnglishGlyphVerificationSet, out missingCharacters, includeFontFeatures: false);
            return allAdded && string.IsNullOrEmpty(missingCharacters);
        }

        public bool PushCallout(in CalloutRequest request)
        {
            bool accepted = _domain.Enqueue(in request);
            if (accepted && _domain.HasActive && _domain.ActivationVersion != _appliedActivationVersion)
                ApplyActiveCallout();

            return accepted;
        }

        public bool PushWaveTransition(int waveNumber, float holdSeconds = 2.0f)
        {
            int safeWave = waveNumber < 1 ? 1 : waveNumber;
            if (safeWave > MaxPreCachedWave && _cachedHighWaveNumber != safeWave)
            {
                _cachedHighWaveNumber = safeWave;
                _cachedHighWavePlain = $"WAVE {safeWave}";
                _cachedHighWaveKinetic = $"<wave amp=3 uppd=0.25 dnpd=0.25>WAVE {safeWave}</wave>";
            }

            var req = new CalloutRequest(
                CalloutPriority.WaveTransition,
                KineticTextStyle.SignalWave,
                KineticCalloutTemplateId.Wave,
                safeWave,
                holdSeconds);
            return PushCallout(in req);
        }

        public bool PushPowerUp(PowerUpType type, float holdSeconds = 1.6f)
        {
            var req = new CalloutRequest(
                CalloutPriority.PowerUp,
                KineticCalloutTemplateId.GetPowerUpStyle(type),
                KineticCalloutTemplateId.GetPowerUpTemplateId(type),
                (int)type,
                holdSeconds);
            return PushCallout(in req);
        }

        public bool PushRelayNodeOnline(int nodeOneBasedIndex, float holdSeconds = 2.0f)
        {
            int clampedNode = nodeOneBasedIndex < 1 ? 1 : (nodeOneBasedIndex > MaxRelayNodes ? MaxRelayNodes : nodeOneBasedIndex);
            var req = new CalloutRequest(
                CalloutPriority.RelayQuest,
                KineticTextStyle.RadioTypewriter,
                KineticCalloutTemplateId.RelayNodeOnline,
                clampedNode,
                holdSeconds);
            return PushCallout(in req);
        }

        public bool PushPowerRestored(float holdSeconds = 2.0f)
        {
            var req = new CalloutRequest(
                CalloutPriority.RelayQuest,
                KineticTextStyle.RadioTypewriter,
                KineticCalloutTemplateId.RelayPowerRestored,
                0,
                holdSeconds);
            return PushCallout(in req);
        }

        public bool PushExfilSiegeActive(float holdSeconds = 2.4f)
        {
            var req = new CalloutRequest(
                CalloutPriority.ExfilCritical,
                KineticTextStyle.ImpactShake,
                KineticCalloutTemplateId.ExfilSiegeActive,
                0,
                holdSeconds);
            return PushCallout(in req);
        }

        public bool PushExtractNow(float holdSeconds = 2.4f)
        {
            var req = new CalloutRequest(
                CalloutPriority.ExfilCritical,
                KineticTextStyle.ImpactShake,
                KineticCalloutTemplateId.ExfilExtractNow,
                0,
                holdSeconds);
            return PushCallout(in req);
        }

        public bool PushMultiKill(int killCount, float holdSeconds = 1.2f)
        {
            int templateId = KineticCalloutTemplateId.GetKillStreakTemplateId(killCount);
            var req = new CalloutRequest(
                CalloutPriority.KillStreak,
                KineticCalloutTemplateId.GetKillStreakStyle(templateId),
                templateId,
                killCount,
                holdSeconds);
            return PushCallout(in req);
        }

        public bool PushHeadshotStreak(int headshotCount = 3, float holdSeconds = 1.2f)
        {
            var req = new CalloutRequest(
                CalloutPriority.KillStreak,
                KineticTextStyle.ImpactShake,
                KineticCalloutTemplateId.KillStreakHeadshot,
                headshotCount,
                holdSeconds);
            return PushCallout(in req);
        }

        public void TickCallout(float dt, float simTime)
        {
            _lastManualTickFrame = Time.frameCount;
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            _simTime = (float.IsNaN(simTime) || float.IsInfinity(simTime)) ? _simTime + safeDt : simTime;

            PollQuestAndExfilEdges();

            bool hadActive = _domain.HasActive;
            ulong prevVersion = _domain.ActivationVersion;

            _domain.Step(safeDt, out _);

            if (_domain.HasActive && _domain.ActivationVersion != prevVersion)
            {
                ApplyActiveCallout();
            }
            else if (hadActive && !_domain.HasActive)
            {
                BeginFadeOut();
            }

            if (_isFadingIn && safeDt > 0f)
            {
                _fadeInElapsed += safeDt;
                float u = Mathf.Clamp01(_fadeInElapsed / FadeInSeconds);
                ApplyFadeAlpha(Mathf.Lerp(_fadeInStartAlpha, 1f, u));
                if (u >= 1f)
                    _isFadingIn = false;
            }
            else if (_isFadingOut && safeDt > 0f)
            {
                _fadeOutElapsed += safeDt;
                float u = Mathf.Clamp01(_fadeOutElapsed / FadeOutSeconds);
                float alpha = Mathf.Lerp(_fadeOutStartAlpha, 0f, u);
                ApplyFadeAlpha(alpha);
                if (u >= 1f || alpha <= IdleAlphaEpsilon)
                    CompleteIdleShutdown();
            }
            else if (!_domain.HasActive && !_isFadingOut && _currentAlpha <= IdleAlphaEpsilon)
            {
                if (IsAnimatorEnabled || IsWriterEnabled)
                    ForceIdleComponentState();
            }
        }

        public bool TryTriggerRadioBeep(float simTime)
        {
            if (float.IsNaN(simTime) || float.IsInfinity(simTime))
                return false;

            if (simTime - _lastRadioBeepSimTime < RadioBeepMinIntervalSeconds)
                return false;

            _lastRadioBeepSimTime = simTime;
            RadioBeepTriggerCount++;

            if (_audioDirector != null && _radioBeepClip != null)
            {
                _audioDirector.PlayClip(
                    AudioPriorityTier.StationsVo,
                    _radioBeepClip,
                    Vector3.zero,
                    spatial: false,
                    baseVolume: 0.55f,
                    basePitch: 1.0f,
                    pitchVariation: 0.03f,
                    fallbackDurationSeconds: 0.06f,
                    cueKey: "RadioTypewriterBeep");
            }

            return true;
        }

        public static string ResolveCalloutText(in CalloutRequest request, bool reducedMotion)
        {
            bool plain = reducedMotion || request.Style == KineticTextStyle.Plain;

            switch (request.TemplateId)
            {
                case KineticCalloutTemplateId.Wave:
                {
                    int w = request.NumericArg;
                    if (w < 1) w = 1;
                    if (w > MaxPreCachedWave) w = MaxPreCachedWave;
                    return plain ? WavePlainCache[w] : WaveKineticCache[w];
                }
                case KineticCalloutTemplateId.PowerUpMaxAmmo:
                    return plain ? PlainMaxAmmo : KineticMaxAmmo;
                case KineticCalloutTemplateId.PowerUpInstaDismember:
                    return plain ? PlainInstaDismember : KineticInstaDismember;
                case KineticCalloutTemplateId.PowerUpDoubleSignal:
                    return plain ? PlainDoubleSignal : KineticDoubleSignal;
                case KineticCalloutTemplateId.PowerUpPowerSurge:
                    return plain ? PlainPowerSurge : KineticPowerSurge;
                case KineticCalloutTemplateId.PowerUpCarpenter:
                    return plain ? PlainCarpenter : KineticCarpenter;
                case KineticCalloutTemplateId.RelayNodeOnline:
                {
                    int n = request.NumericArg;
                    if (n < 1) n = 1;
                    if (n > MaxRelayNodes) n = MaxRelayNodes;
                    return RelayNodeOnlineCache[n];
                }
                case KineticCalloutTemplateId.RelayPowerRestored:
                    return PlainPowerRestored;
                case KineticCalloutTemplateId.ExfilSiegeActive:
                    return plain ? PlainExfilSiegeActive : KineticExfilSiegeActive;
                case KineticCalloutTemplateId.ExfilExtractNow:
                    return plain ? PlainExfilExtractNow : KineticExfilExtractNow;
                case KineticCalloutTemplateId.KillStreakDouble:
                    return plain ? PlainDoubleKill : KineticDoubleKill;
                case KineticCalloutTemplateId.KillStreakTriple:
                    return plain ? PlainTripleKill : KineticTripleKill;
                case KineticCalloutTemplateId.KillStreakOverkill:
                    return plain ? PlainOverkill : KineticOverkill;
                case KineticCalloutTemplateId.KillStreakHeadshot:
                    return plain ? PlainHeadshotStreak : KineticHeadshotStreak;
                default:
                    return string.Empty;
            }
        }

        private string ResolveActiveDisplayText(in CalloutRequest request)
        {
            if (request.TemplateId == KineticCalloutTemplateId.Wave && request.NumericArg > MaxPreCachedWave)
            {
                if (_cachedHighWaveNumber == request.NumericArg)
                {
                    bool plain = _reducedMotion || request.Style == KineticTextStyle.Plain;
                    return plain ? _cachedHighWavePlain : _cachedHighWaveKinetic;
                }
            }

            return ResolveCalloutText(in request, _reducedMotion);
        }

        private void ApplyActiveCallout()
        {
            _appliedActivationVersion = _domain.ActivationVersion;
            CalloutRequest active = _domain.Active;
            string text = ResolveActiveDisplayText(in active);

            ActiveDisplayText = text;
            CalloutActivationCount++;

            bool useKineticAnimator =
                !_reducedMotion &&
                active.Style != KineticTextStyle.Plain &&
                active.Style != KineticTextStyle.RadioTypewriter;

            bool useRadioWriter =
                !_reducedMotion &&
                active.Style == KineticTextStyle.RadioTypewriter;

            if (_tmpAnimator != null)
            {
                if (useKineticAnimator)
                {
                    if (!_tmpAnimator.enabled)
                        _tmpAnimator.enabled = true;

                    if (isActiveAndEnabled &&
                        _tmpAnimator.isActiveAndEnabled &&
                        _tmpAnimator.UpdateFrom != UpdateFrom.Script &&
                        !_tmpAnimator.IsAnimating)
                    {
                        _tmpAnimator.StartAnimating();
                    }
                }
                else
                {
                    DisableAnimatorImmediate();
                }
            }

            if (_tmpText != null && !ReferenceEquals(_lastAppliedTmpText, text))
            {
                _lastAppliedTmpText = text;
                _tmpText.SetText(text);
            }

            if (_tmpWriter != null)
            {
                if (useRadioWriter)
                {
                    if (!_tmpWriter.enabled)
                        _tmpWriter.enabled = true;
                    SubscribeWriterEvents();

                    if (isActiveAndEnabled && _tmpWriter.isActiveAndEnabled)
                        _tmpWriter.RestartWriter();
                }
                else
                {
                    DisableWriterImmediate();
                }
            }

            StartFadeIn();
        }

        private void HandleReducedMotionChanged()
        {
            if (_reducedMotion)
            {
                DisableAnimatorImmediate();
                DisableWriterImmediate();

                if (_domain.HasActive)
                {
                    CalloutRequest active = _domain.Active;
                    string plain = ResolveActiveDisplayText(in active);
                    ActiveDisplayText = plain;
                    if (_tmpText != null && !ReferenceEquals(_lastAppliedTmpText, plain))
                    {
                        _lastAppliedTmpText = plain;
                        _tmpText.SetText(plain);
                    }
                }
            }
            else if (_domain.HasActive)
            {
                ApplyActiveCallout();
            }
        }

        private void StartFadeIn()
        {
            StopFadeTween();
            _isFadingOut = false;
            _isFadingIn = true;
            _fadeInElapsed = 0f;
            _fadeInStartAlpha = _currentAlpha;

            if (isActiveAndEnabled)
            {
                _fadeTween = Tween.Custom(
                    this,
                    _currentAlpha,
                    1f,
                    FadeInSeconds,
                    ApplyFadeAlphaCallback,
                    Ease.OutQuad);
            }
            else
            {
                ApplyFadeAlpha(1f);
                _isFadingIn = false;
            }
        }

        private void BeginFadeOut()
        {
            StopFadeTween();
            _isFadingIn = false;
            _isFadingOut = true;
            _fadeOutElapsed = 0f;
            _fadeOutStartAlpha = _currentAlpha;

            if (_currentAlpha <= IdleAlphaEpsilon)
            {
                CompleteIdleShutdown();
                return;
            }

            if (isActiveAndEnabled)
            {
                _fadeTween = Tween.Custom(
                    this,
                    _currentAlpha,
                    0f,
                    FadeOutSeconds,
                    ApplyFadeAlphaCallback,
                    Ease.Linear);
            }
            else
            {
                CompleteIdleShutdown();
            }
        }

        private void CompleteIdleShutdown()
        {
            StopFadeTween();
            _isFadingIn = false;
            _isFadingOut = false;
            ApplyFadeAlpha(0f);
            ActiveDisplayText = string.Empty;
            DisableWriterImmediate();
            DisableAnimatorImmediate();
        }

        private void ForceIdleComponentState()
        {
            _isFadingIn = false;
            _isFadingOut = false;
            ApplyFadeAlpha(0f);
            ActiveDisplayText = string.Empty;
            DisableWriterImmediate();
            DisableAnimatorImmediate();
        }

        private void ApplyFadeAlpha(float alpha)
        {
            float clamped = Mathf.Clamp01(alpha);
            _currentAlpha = clamped;
            if (_canvasGroup != null)
                _canvasGroup.alpha = clamped;

            if (_isFadingOut && !_domain.HasActive && clamped <= IdleAlphaEpsilon)
                CompleteIdleShutdown();
        }

        private void StopFadeTween()
        {
            if (_fadeTween.isAlive)
                _fadeTween.Stop();
        }

        private void DisableAnimatorImmediate()
        {
            if (_tmpAnimator == null)
                return;

            if (_tmpAnimator.isActiveAndEnabled &&
                _tmpAnimator.UpdateFrom != UpdateFrom.Script &&
                _tmpAnimator.IsAnimating)
            {
                _tmpAnimator.StopAnimating();
            }

            if (_tmpAnimator.enabled)
                _tmpAnimator.enabled = false;
        }

        private void DisableWriterImmediate()
        {
            if (_tmpWriter == null)
                return;

            if (_tmpWriter.isActiveAndEnabled && _tmpWriter.IsWriting)
                _tmpWriter.StopWriter();

            if (_tmpWriter.enabled)
                _tmpWriter.enabled = false;
        }

        private void SubscribeEventSources()
        {
            if (_subscribedDopamine == _dopaminePresenter)
                return;

            UnsubscribeEventSources();
            if (_dopaminePresenter == null)
                return;

            _dopaminePresenter.OnPowerUpActivated += HandleDopaminePowerUpActivated;
            _dopaminePresenter.OnMultiKillTriggered += HandleDopamineMultiKill;
            _dopaminePresenter.OnWaveTransitionTriggered += HandleDopamineWaveTransition;
            _subscribedDopamine = _dopaminePresenter;
        }

        private void UnsubscribeEventSources()
        {
            if (_subscribedDopamine != null)
            {
                _subscribedDopamine.OnPowerUpActivated -= HandleDopaminePowerUpActivated;
                _subscribedDopamine.OnMultiKillTriggered -= HandleDopamineMultiKill;
                _subscribedDopamine.OnWaveTransitionTriggered -= HandleDopamineWaveTransition;
                _subscribedDopamine = null;
            }
        }

        private void SubscribeWriterEvents()
        {
            if (_tmpWriter == null || _subscribedWriterEvents || _tmpWriter.OnCharacterShown == null)
                return;

            _tmpWriter.OnCharacterShown.AddListener(HandleWriterCharacterShown);
            _subscribedWriterEvents = true;
        }

        private void UnsubscribeWriterEvents()
        {
            if (_tmpWriter != null && _subscribedWriterEvents && _tmpWriter.OnCharacterShown != null)
                _tmpWriter.OnCharacterShown.RemoveListener(HandleWriterCharacterShown);
            _subscribedWriterEvents = false;
        }

        private void HandleDopaminePowerUpActivated(PowerUpType type)
        {
            PushPowerUp(type);
        }

        private void HandleDopamineMultiKill(int killCount)
        {
            PushMultiKill(killCount);
        }

        private void HandleDopamineWaveTransition(int waveNumber)
        {
            PushWaveTransition(waveNumber);
        }

        private void HandleWriterCharacterShown(TMPWriter writer, CharData charData)
        {
            if (char.IsWhiteSpace(charData.info.character))
                return;

            float t = _simTime > 0f ? _simTime : Time.time;
            TryTriggerRadioBeep(t);
        }

        private void SyncQuestBaseline()
        {
            if (_relayQuestController != null)
            {
                _lastAlignedNodesBitmask = _relayQuestController.AlignedNodesBitmask;
                _lastRelayStage = _relayQuestController.Stage;
                _hasQuestBaseline = true;
            }
            else
            {
                _hasQuestBaseline = false;
                _lastAlignedNodesBitmask = 0;
                _lastRelayStage = RelayQuestStage.AwaitPower;
            }

            _lastExfilSiegeActive = IsExfilSiegeActive();
        }

        private void PollQuestAndExfilEdges()
        {
            if (_relayQuestController != null)
            {
                byte bitmask = _relayQuestController.AlignedNodesBitmask;
                RelayQuestStage stage = _relayQuestController.Stage;

                if (!_hasQuestBaseline)
                {
                    _lastAlignedNodesBitmask = bitmask;
                    _lastRelayStage = stage;
                    _hasQuestBaseline = true;
                }
                else
                {
                    if (_lastRelayStage == RelayQuestStage.AwaitPower && stage != RelayQuestStage.AwaitPower)
                        PushPowerRestored();

                    byte newlyAligned = (byte)(bitmask & ~_lastAlignedNodesBitmask);
                    if (newlyAligned != 0)
                    {
                        for (int i = 0; i < MaxRelayNodes; i++)
                        {
                            if ((newlyAligned & (1 << i)) != 0)
                                PushRelayNodeOnline(i + 1);
                        }
                    }

                    _lastAlignedNodesBitmask = bitmask;
                    _lastRelayStage = stage;
                }
            }

            bool exfilActive = IsExfilSiegeActive();
            if (exfilActive && !_lastExfilSiegeActive)
                PushExfilSiegeActive();
            _lastExfilSiegeActive = exfilActive;
        }

        private bool IsExfilSiegeActive()
        {
            if (_relayQuestController != null && _relayQuestController.Stage == RelayQuestStage.ExfilInProgress)
                return true;

            if (_exfilSiegeController != null && _exfilSiegeController.ExfilElapsedSeconds > 0f)
                return true;

            return false;
        }

        private void ResolveMissingComponents()
        {
            if (_tmpText == null)
                _tmpText = GetComponent<TMP_Text>();
            if (_tmpAnimator == null)
                _tmpAnimator = GetComponent<TMPAnimator>();
            if (_tmpWriter == null)
                _tmpWriter = GetComponent<TMPWriter>();
            if (_canvasGroup == null)
                _canvasGroup = GetComponent<CanvasGroup>();
        }

        private static string[] BuildWaveCache(bool isKinetic)
        {
            var cache = new string[MaxPreCachedWave + 1];
            cache[0] = string.Empty;
            for (int i = 1; i <= MaxPreCachedWave; i++)
            {
                cache[i] = isKinetic
                    ? $"<wave amp=3 uppd=0.25 dnpd=0.25>WAVE {i}</wave>"
                    : $"WAVE {i}";
            }

            return cache;
        }

        private static string[] BuildRelayNodeCache()
        {
            var cache = new string[MaxRelayNodes + 1];
            cache[0] = string.Empty;
            for (int i = 1; i <= MaxRelayNodes; i++)
                cache[i] = $"RELAY NODE {i} ONLINE";

            return cache;
        }
    }
}
