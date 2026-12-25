using System.Globalization;
using System.Text;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Production zero-allocation (0 B/frame) UGUI/TMP Co-op Zombies HUD.
    /// Renders:
    ///   1. Top-Left/Top-Center Wave, Phase, Relay Quest Objective &amp; Exfil/Telemetry Header
    ///   2. Bottom-Left Squad Vitals (Own HP/AP/Bleed/Stamina + 3 Teammate Cards w/ Radial Downed Rings)
    ///   3. Bottom-Center Perk Badges &amp; Timed Power-Up Radial Countdown Sweeps
    ///   4. Bottom-Right SP/Salvage, 2-Slot Weapon/Overclock/AmmoMod &amp; 5-Stage Reload Bar
    ///   5. Tab-held 4-Player Scoreboard (CoopScoreboardOverlay)
    /// Uses New Input System exclusively (Keyboard.current) and CoopHudStringCache dirty checks.
    /// </summary>
    public sealed class CoopZombiesHud : MonoBehaviour
    {
        public const int MaxTeammateCards = 3;
        public const int MaxPerkBadges = BalanceCatalog.ExpandedMaxPerkSlots;
        public const int ReloadStageCount = 5;
        public const int TimedPowerUpCount = 3;

        [SerializeField] private CoopZombieMatchController _match;
        [SerializeField] private CoopPlayerController _player;
        [SerializeField] private CoopHitmarkerPresenter _hitmarkerPresenter;
        [SerializeField] private CoopDopamineFeedbackPresenter _dopaminePresenter;
        [SerializeField] private CoopHudShaderAndParticlePresenter _hudJuicePresenter;
        [SerializeField] private CoopScoreboardOverlay _scoreboardOverlay;
        [SerializeField] private CoopPhysicalCrosshairController _physicalCrosshairController;
        [SerializeField] private CoopDirectionalDamageArcHud _directionalDamageArcHud;
        [SerializeField] private CoopScreenClawSlashHud _screenClawSlashHud;
        [SerializeField] private CoopDamagePostProcessDriver _damagePostProcessDriver;
        [SerializeField] private CoopHitmarkerHud _hitmarkerHud;
        [SerializeField] private CoopBo6HitmarkerHud _bo6HitmarkerHud;
        [SerializeField] private CoopLensBloodSplatterHud _lensBloodSplatterHud;
        [SerializeField] private Canvas _hudCanvas;

        private const float ResolveIntervalSeconds = 0.5f;

        private static readonly Color PanelBgColor = new Color(0.05f, 0.07f, 0.10f, 0.80f);
        private static readonly Color PanelDarkColor = new Color(0.04f, 0.06f, 0.09f, 0.88f);
        private static readonly Color BarTrackColor = new Color(0.16f, 0.19f, 0.22f, 1f);
        private static readonly Color ObjectiveCyanColor = new Color(0.220f, 0.741f, 0.973f, 1f);
        private static readonly Color ObjectiveAmberColor = new Color(0.95f, 0.72f, 0.22f, 1f);
        private static readonly Color ObjectiveGreenColor = new Color(0.180f, 0.780f, 0.440f, 1f);
        private static readonly Color HealthGreenColor = new Color(0.24f, 0.78f, 0.44f, 1f);
        private static readonly Color HealthLowRedColor = new Color(0.92f, 0.24f, 0.24f, 1f);
        private static readonly Color DownedAmberColor = new Color(0.94f, 0.52f, 0.16f, 1f);
        private static readonly Color RevivingMintColor = new Color(0.28f, 0.88f, 0.62f, 1f);
        private static readonly Color SpGoldColor = new Color(0.98f, 0.78f, 0.22f, 1f);
        private static readonly Color SalvageCyanColor = new Color(0.45f, 0.82f, 0.96f, 1f);
        private static readonly Color OverclockMagentaColor = new Color(0.753f, 0.267f, 0.898f, 1f);
        private static readonly Color TextPrimaryColor = new Color(0.95f, 0.97f, 0.99f, 1f);
        private static readonly Color TextMutedColor = new Color(0.65f, 0.70f, 0.76f, 1f);
        private static readonly Color InactiveSlotBg = new Color(0.06f, 0.08f, 0.11f, 0.72f);
        private static readonly Color ActiveSlotBg = new Color(0.09f, 0.15f, 0.22f, 0.92f);
        private static readonly Color ReloadActiveColor = new Color(0.22f, 0.74f, 0.97f, 1f);
        private static readonly Color ReloadDoneColor = new Color(0.24f, 0.82f, 0.48f, 1f);
        private static readonly Color ReloadPendingColor = new Color(0.20f, 0.23f, 0.27f, 0.90f);
        private static readonly Color ReloadSweetSpotGoldColor = new Color(1.0f, 0.820f, 0.400f, 0.55f); // #FFD166
        private static readonly Color ReloadPerfectFlashColor = new Color(0.302f, 1.000f, 0.533f, 1f);  // #4DFF88
        private static readonly Color ReloadFumbleFlashColor = new Color(1.000f, 0.141f, 0.141f, 1f);   // #FF2424

        private static readonly PowerUpType[] TimedPowerUpOrder =
        {
            PowerUpType.DoubleSignal,
            PowerUpType.InstaDismember,
            PowerUpType.PowerSurge
        };

        private static readonly string[] TimedPowerUpNames =
        {
            "2X SIGNAL",
            "INSTA-DISM",
            "PWR SURGE"
        };

        private static readonly string[] ReloadStageNames =
        {
            "READY",
            "LOCK",
            "MAG OUT",
            "MAG IN",
            "CHAMBER"
        };

        private static readonly string[] PlayerTagLabels = { "P1", "P2", "P3", "P4" };

        private static readonly string[] CooldownLabels =
        {
            "[V] 0.05s", "[V] 0.10s", "[V] 0.15s", "[V] 0.20s",
            "[V] 0.25s", "[V] 0.30s", "[V] 0.35s", "[V] 0.40s",
            "[V] 0.45s", "[V] 0.50s", "[V] 0.55s", "[V] 0.60s",
            "[V] 0.65s", "[V] 0.70s", "[V] 0.75s", "[V] 0.80s"
        };

        private sealed class SquadCardWidgets
        {
            public GameObject Root;
            public Image RingFill;
            public Image BarFill;
            public TMP_Text LabelText;
            public TMP_Text StatusText;
            public CoopPlayerVitalReplicatedSlot CachedSlot;
            public bool HasCachedSlot;
            public bool IsVisible;
        }

        private sealed class PerkBadgeWidgets
        {
            public GameObject Root;
            public Image AccentBar;
            public TMP_Text LabelText;
            public PerkType CachedPerk;
            public bool HasCached;
            public bool IsVisible;
        }

        private sealed class PowerUpBadgeWidgets
        {
            public GameObject Root;
            public Image CanvasGroupTintBg;
            public Image RadialSweep;
            public TMP_Text TitleText;
            public TMP_Text TimerText;
            public int CachedTenths = int.MinValue;
            public bool IsVisible;
        }

        private sealed class WeaponSlotWidgets
        {
            public Image Background;
            public Image AccentLine;
            public TMP_Text NameText;
            public TMP_Text OverclockText;
            public TMP_Text ModText;
            public TMP_Text AmmoText;
            public string CachedWeaponId;
            public OverclockTier CachedOverclock = (OverclockTier)(-1);
            public AmmoModType CachedMod = (AmmoModType)(-1);
            public int CachedMag = int.MinValue;
            public int CachedReserve = int.MinValue;
            public bool CachedIsActive;
            public bool HasActiveState;
        }

        private readonly CoopHudStringCache _stringCache = new CoopHudStringCache();
        private readonly StringBuilder _scratchSb = new StringBuilder(96);
        private readonly CoopPlayerVitalReplicatedSlot[] _squadSlotScratch = new CoopPlayerVitalReplicatedSlot[CoopSnapshotCodec.MaxPlayers];

        private readonly SquadCardWidgets[] _squadCards = new SquadCardWidgets[MaxTeammateCards];
        private readonly PerkBadgeWidgets[] _perkBadges = new PerkBadgeWidgets[MaxPerkBadges];
        private readonly PowerUpBadgeWidgets[] _powerUpBadges = new PowerUpBadgeWidgets[TimedPowerUpCount];
        private readonly WeaponSlotWidgets[] _weaponSlotWidgets = new WeaponSlotWidgets[2];
        private readonly Image[] _reloadStageBars = new Image[ReloadStageCount];
        private readonly TMP_Text[] _reloadStageLabels = new TMP_Text[ReloadStageCount];
        private Image _reloadSweetSpotHighlight;
        private RectTransform _reloadProgressCursor;
        private Image _reloadProgressCursorImage;
        private Image _reloadOutcomeFlashOverlay;

        private CoopZombieMatchController _subscribedMatch;
        private float _nextResolveTime;
        private bool _showNetcodeTelemetry;
        private bool _isUguiInitialized;
        private bool _ownsCanvas;

        // Procedural UI sprites (tiny shared assets, cleaned up in OnDestroy)
        private Texture2D _whiteTex;
        private Sprite _whiteSprite;
        private Texture2D _ringTex;
        private Sprite _ringSprite;

        // Top-Left Header Widgets
        private TMP_Text _waveText;
        private TMP_Text _phaseText;
        private GameObject _lastThreeBadge;
        private int _cachedWave = int.MinValue;
        private MatchPhase _cachedPhase = (MatchPhase)(-1);
        private int _cachedZombiesRemaining = int.MinValue;
        private int _cachedIntermissionTenths = int.MinValue;

        // Top-Right Power + Telemetry Widgets
        private TMP_Text _powerText;
        private GameObject _telemetryPanel;
        private TMP_Text _wireRateText;
        private TMP_Text _packetsText;
        private bool _cachedPowerOnline;
        private bool _hasCachedPower;
        private int _cachedTransportMode = int.MinValue;
        private int _cachedWireRateHundredths = int.MinValue;
        private long _cachedPacketsSent = long.MinValue;
        private long _cachedPacketsDropped = long.MinValue;

        // Top-Center Objective / Vote / Siege / Banners
        private GameObject _objectiveRoot;
        private TMP_Text _objectiveText;
        private GameObject _exfilVoteRoot;
        private TMP_Text _exfilVoteText;
        private GameObject _exfilSiegeRoot;
        private Image _exfilSiegeBg;
        private TMP_Text _exfilSiegeText;
        private GameObject _bannerRoot;
        private TMP_Text _bannerText;
        private string _cachedBannerMsg = string.Empty;
        private GameObject _threatRoot;
        private TMP_Text _threatText;
        private string _cachedThreatMsg = string.Empty;
        private GameObject _pingRoot;
        private TMP_Text _pingText;
        private string _cachedPingMsg = string.Empty;

        // Objective cache
        private bool _hasCachedObjective;
        private bool _cachedObjectivePowerOnline;
        private RelayQuestStage _cachedObjectiveStage = (RelayQuestStage)255;
        private int _cachedObjectiveAligned = -1;
        private int _cachedObjectiveActiveNode = -2;
        private int _cachedObjectiveProgressPct = -1;
        private bool _cachedObjectivePaused;
        private int _cachedObjectiveWave = -1;
        private bool _cachedObjectiveVoteActive;
        private bool _cachedObjectiveOvertime;
        private bool _cachedObjectiveEndless;
        private string _objectiveLabel = "OBJECTIVE: Restore Facility Power Grid (1500 SP)";

        private int _cachedHudVoteSec = int.MinValue;
        private int _cachedHudVoteYes = -1;
        private int _cachedHudVoteNo = -1;
        private bool _cachedHudLocalVoted;
        private int _cachedHudSiegeSec = int.MinValue;
        private int _cachedHudOvertimeSec = int.MinValue;
        private int _cachedHudPadZombies = -1;
        private bool _cachedHudSiegeOvertime;

        // Center Interact Prompt + Spectator + Host-Drop Modal
        private GameObject _interactRoot;
        private TMP_Text _interactPrimaryText;
        private TMP_Text _interactParallelText;
        private TMP_Text _interactSecondaryText;
        private TMP_Text _interactTertiaryText;
        private GameObject _interactHoldBarRoot;
        private Image _interactHoldBarFill;
        private string _cachedPrimaryPrompt = string.Empty;
        private string _cachedParallelPrompt = string.Empty;
        private string _cachedSecondaryPrompt = string.Empty;
        private string _cachedTertiaryPrompt = string.Empty;

        private GameObject _spectatorRoot;
        private TMP_Text _spectatorHeaderText;
        private int _cachedSpectatorTargetSlot = int.MinValue;
        private SpectatorCameraMode _cachedSpectatorMode = (SpectatorCameraMode)byte.MaxValue;
        private int _cachedSpectatorHpCeil = int.MinValue;
        private bool _cachedSpectatorDowned;

        private GameObject _hostDropRoot;
        private TMP_Text _hostDropTitleText;
        private TMP_Text _hostDropMessageText;
        private TMP_Text _hostDropLine1Text;
        private TMP_Text _hostDropLine2Text;

        // Physical Muzzle-Projected Crosshair (S-CHAR-05)
        private RectTransform _physicalCrosshairRoot;
        private CanvasGroup _physicalCrosshairCanvasGroup;
        private RectTransform _crosshairTopBar;
        private RectTransform _crosshairBottomBar;
        private RectTransform _crosshairLeftBar;
        private RectTransform _crosshairRightBar;
        private CoopPhysicalCrosshairController _boundCrosshairController;
        private CoopPlayerController _boundHitmarkerPlayer;
        private bool _hasCachedHostDropModal;
        private string _cachedHostDropTitle;
        private string _cachedHostDropMessage;
        private long _cachedHostDropSavedXp;
        private int _cachedHostDropSavedKills;
        private int _cachedHostDropSavedHeadshots;
        private long _cachedHostDropTotalXp;
        private int _cachedHostDropAccountLevel;

        // Bottom-Left Own Vitals
        private TMP_Text _armorText;
        private Image _armorSeg1Fill;
        private Image _armorSeg2Fill;
        private TMP_Text _hpText;
        private Image _hpBarFill;
        private GameObject _bleedRoot;
        private TMP_Text _bleedText;
        private Image _bandageBarFill;
        private Image _staminaBarFill;
        private Image _meleeCooldownBarFill;
        private TMP_Text _meleeStatusText;
        private int _cachedArmorCeil = int.MinValue;
        private int _cachedArmorMax = int.MinValue;
        private bool _cachedDowned;
        private bool _cachedBleeding;
        private bool _cachedBeingRevived;
        private int _cachedBleedoutTenths = int.MinValue;
        private int _cachedHpCeil = int.MinValue;
        private int _cachedMaxHpCeil = int.MinValue;
        private int _cachedBandagingState = -1;
        private int _cachedMeleeStateKey = int.MinValue;

        // Bottom-Right Economy, Equipment & Reload
        private TMP_Text _spText;
        private RectTransform _spRect;
        private TMP_Text _salvageText;
        private TMP_Text _lethalText;
        private TMP_Text _decoyText;
        private GameObject _activeDecoyBanner;
        private TMP_Text _activeDecoyText;
        private TMP_Text _selfReviveText;
        private TMP_Text _reloadPercentText;
        private TMP_Text _reloadStageHeaderText;
        private int _cachedSp = int.MinValue;
        private int _cachedSalvage = int.MinValue;
        private int _cachedLethalCharges = int.MinValue;
        private LethalEquipmentType _cachedLethalType = (LethalEquipmentType)byte.MaxValue;
        private int _cachedDecoyCharges = int.MinValue;
        private int _cachedActiveDecoyTenths = int.MinValue;
        private int _cachedSelfReviveCharges = int.MinValue;
        private int _cachedReloadPct = -1;
        private MechanicalReloadStage _cachedReloadStage = (MechanicalReloadStage)255;

        // Juice & Ping Subtitles
        private int _lastJuiceWave = -1;
        private MatchPhase _lastJuicePhase = (MatchPhase)(-1);
        private RelayQuestStage _lastJuiceStage = (RelayQuestStage)255;
        private string _pingSubtitleMessage = string.Empty;
        private float _pingSubtitleTimer;
        private Color _pingSubtitleColor = Color.white;
        private CoopPlayerDamageFeedbackBridge _boundDamageFeedbackBridge;
        private bool _wasLocalDownedOrDead;

        // Public API preserved for existing callers & tests
        public string ActivePingSubtitle => _pingSubtitleTimer > 0f ? _pingSubtitleMessage : string.Empty;
        public string CurrentObjectiveLabel => _objectiveLabel;
        public CoopHitmarkerPresenter HitmarkerPresenter => _hitmarkerPresenter != null ? _hitmarkerPresenter : ResolveHitmarkerPresenter();
        public CoopDopamineFeedbackPresenter DopaminePresenter => _dopaminePresenter != null ? _dopaminePresenter : ResolveDopaminePresenter();
        public CoopHudShaderAndParticlePresenter HudJuicePresenter => _hudJuicePresenter != null ? _hudJuicePresenter : ResolveHudJuicePresenter();

        // Production UGUI HUD inspection properties
        public Canvas HudCanvas => _hudCanvas;
        public CoopScoreboardOverlay ScoreboardOverlay => _scoreboardOverlay;
        public CoopHudStringCache StringCache => _stringCache;
        public bool IsUguiInitialized => _isUguiInitialized;
        public int SquadCardCount => MaxTeammateCards;
        public int PerkBadgeCount => MaxPerkBadges;
        public int PowerUpBadgeCount => TimedPowerUpCount;
        public int ReloadStageBarCount => ReloadStageCount;
        public RectTransform PhysicalCrosshairRoot => _physicalCrosshairRoot;
        public CanvasGroup PhysicalCrosshairCanvasGroup => _physicalCrosshairCanvasGroup;
        public RectTransform CrosshairTopBar => _crosshairTopBar;
        public RectTransform CrosshairBottomBar => _crosshairBottomBar;
        public RectTransform CrosshairLeftBar => _crosshairLeftBar;
        public RectTransform CrosshairRightBar => _crosshairRightBar;
        public CoopPhysicalCrosshairController PhysicalCrosshairController => _physicalCrosshairController;
        public CoopDirectionalDamageArcHud DirectionalDamageArcHud => _directionalDamageArcHud;
        public CoopScreenClawSlashHud ScreenClawSlashHud => _screenClawSlashHud;
        public CoopDamagePostProcessDriver DamagePostProcessDriver => _damagePostProcessDriver;
        public CoopHitmarkerHud HitmarkerHud => _hitmarkerHud;
        public CoopBo6HitmarkerHud Bo6HitmarkerHud => _bo6HitmarkerHud;
        public CoopLensBloodSplatterHud LensBloodSplatterHud => _lensBloodSplatterHud;
        public Image MeleeCooldownBarFill => _meleeCooldownBarFill;
        public Image ReloadSweetSpotHighlight => _reloadSweetSpotHighlight;
        public RectTransform ReloadProgressCursor => _reloadProgressCursor;
        public Image ReloadOutcomeFlashOverlay => _reloadOutcomeFlashOverlay;

        public void ShowPingSubtitle(string message, Color accentColor, float durationSeconds = 3.5f)
        {
            _pingSubtitleMessage = message ?? string.Empty;
            _pingSubtitleColor = accentColor;
            _pingSubtitleTimer = durationSeconds > 0f ? durationSeconds : 0f;
        }

        public void ConfigureReferences(
            CoopZombieMatchController match,
            CoopPlayerController player,
            CoopHitmarkerPresenter presenter = null)
        {
            _match = match;
            _player = player;
            if (presenter != null)
                _hitmarkerPresenter = presenter;
            EnsureUguiHierarchy();
            EnsureMatchSubscription();
        }

        private void Awake()
        {
            ResolveReferences();
            EnsureUguiHierarchy();
        }

        private void OnEnable()
        {
            ResolveReferences();
            EnsureUguiHierarchy();
            EnsureMatchSubscription();
            if (_hudCanvas != null && _ownsCanvas)
                _hudCanvas.enabled = true;
        }

        private void OnDisable()
        {
            UnsubscribeMatch();
            if (_hitmarkerPresenter != null)
                _hitmarkerPresenter.SuppressLegacyOnGuiCrosshair = false;
            _boundCrosshairController = null;
            _boundDamageFeedbackBridge = null;
            _boundHitmarkerPlayer = null;
            _wasLocalDownedOrDead = false;
            _directionalDamageArcHud?.ClearAll();
            _screenClawSlashHud?.ClearAll();
            _damagePostProcessDriver?.ResetEffects();
            _hitmarkerHud?.Clear();
            _lensBloodSplatterHud?.ClearAll();
            if (_scoreboardOverlay != null)
                _scoreboardOverlay.SetVisible(false);
        }

        private void OnDestroy()
        {
            UnsubscribeMatch();
            if (_hitmarkerPresenter != null)
                _hitmarkerPresenter.SuppressLegacyOnGuiCrosshair = false;
            _boundCrosshairController = null;
            _boundDamageFeedbackBridge = null;
            _boundHitmarkerPlayer = null;
            _wasLocalDownedOrDead = false;
            _directionalDamageArcHud?.ClearAll();
            _screenClawSlashHud?.ClearAll();
            _damagePostProcessDriver?.ResetEffects();
            _hitmarkerHud?.Clear();
            _lensBloodSplatterHud?.ClearAll();
            CleanupProceduralAssets();
        }

        private void Update()
        {
            if (Keyboard.current != null && Keyboard.current.f3Key.wasPressedThisFrame)
                _showNetcodeTelemetry = !_showNetcodeTelemetry;

            if (CoopSessionResilienceController.IsActiveHostDropModalVisible &&
                Keyboard.current != null &&
                Keyboard.current.enterKey.wasPressedThisFrame)
            {
                CoopSessionResilienceController.DismissActiveHostDropModal();
            }

            ResolveReferencesThrottled();

            if (_subscribedMatch == null)
                EnsureMatchSubscription();

            if (_pingSubtitleTimer > 0f)
                _pingSubtitleTimer = Mathf.Max(0f, _pingSubtitleTimer - Time.unscaledDeltaTime);

            SyncHudVisualJuice();
            TickHud();
        }

        private void OnGUI()
        {
            if (Event.current == null || Event.current.type != EventType.Repaint)
                return;

            if (_match == null || _player == null)
                return;

            if (Time.timeScale <= 0f ||
                CoopSessionResilienceController.IsActiveHostDropModalVisible ||
                (CoopMatchSummaryUi.ActiveInstance != null && CoopMatchSummaryUi.ActiveInstance.IsVisible) ||
                (_scoreboardOverlay != null && _scoreboardOverlay.IsVisible))
            {
                return;
            }

            PlayerMatchLedger localLedger = _match.GetLocalLedger();
            if (localLedger == null || localLedger.IsDead)
                return;

            if (_player.OverclockOverlay != null && _player.OverclockOverlay.IsOpen)
                return;

            float screenW = Screen.width;
            float screenH = Screen.height;

            CoopDopamineFeedbackPresenter dopamine = _dopaminePresenter;
            if (dopamine != null)
                dopamine.RenderOverlay(screenW, screenH, null);

            CoopHitmarkerPresenter hitmarker = _hitmarkerPresenter != null ? _hitmarkerPresenter : ResolveHitmarkerPresenter();
            if (hitmarker != null)
                hitmarker.RenderOverlay(screenW, screenH, null);
        }

        /// <summary>
        /// Zero-allocation steady-state HUD refresh pass. Callable directly from PlayMode/verification tests.
        /// </summary>
        public void TickHud()
        {
            if (!_isUguiInitialized)
                EnsureUguiHierarchy();

            TrySyncPhysicalCrosshairBinding();
            TrySyncDamageFeedbackBinding();

            bool showHostDropModal = CoopSessionResilienceController.IsActiveHostDropModalVisible;
            if (_hostDropRoot != null && _hostDropRoot.activeSelf != showHostDropModal)
                _hostDropRoot.SetActive(showHostDropModal);

            if (showHostDropModal)
                RefreshHostDropModal();

            if (_match == null)
                _match = CoopZombieMatchController.Instance;

            PlayerMatchLedger localLedger = _match != null ? _match.GetLocalLedger() : null;
            bool showMatchSummary = CoopMatchSummaryUi.ActiveInstance != null && CoopMatchSummaryUi.ActiveInstance.IsVisible;

            if (_scoreboardOverlay != null)
                _scoreboardOverlay.Tick(_match, _player, localLedger);

            if (_match == null || _player == null || localLedger == null || showMatchSummary)
                return;

            bool downedOrDead = localLedger.IsDowned || localLedger.IsDead;
            if (localLedger.IsDead || (_wasLocalDownedOrDead && !downedOrDead))
            {
                _directionalDamageArcHud?.ClearAll();
                _screenClawSlashHud?.ClearAll();
                _damagePostProcessDriver?.ResetEffects();
                _hitmarkerHud?.Clear();
            _lensBloodSplatterHud?.ClearAll();
            }
            _wasLocalDownedOrDead = downedOrDead;

            RefreshTopHeader(_match);
            RefreshObjectiveAndExfil(_match);
            RefreshBanners(_match);
            RefreshInteractPrompts(_player);
            RefreshSpectatorOverlay(localLedger);
            RefreshOwnVitals(localLedger, _player);
            RefreshSquadCards(_match);
            RefreshPerkBadges(localLedger);
            RefreshPowerUpBadges(_match);
            RefreshEconomyAndLoadout(localLedger, _player, _match);
        }

        private void ResolveReferencesThrottled()
        {
            if (_match == null)
                _match = CoopZombieMatchController.Instance;

            if ((_match == null || _player == null) && Time.unscaledTime >= _nextResolveTime)
            {
                _nextResolveTime = Time.unscaledTime + ResolveIntervalSeconds;
                if (_match == null)
                    _match = FindAnyObjectByType<CoopZombieMatchController>();
                if (_player == null)
                    _player = FindAnyObjectByType<CoopPlayerController>();
            }
        }

        private void ResolveReferences()
        {
            ResolveReferencesThrottled();
            ResolveHitmarkerPresenter();
            ResolveDopaminePresenter();
            ResolveHudJuicePresenter();
            TrySyncPhysicalCrosshairBinding();
            TrySyncDamageFeedbackBinding();
        }

        public void BindPhysicalCrosshairController(CoopPhysicalCrosshairController controller)
        {
            EnsureUguiHierarchy();
            _physicalCrosshairController = controller;
            _boundCrosshairController = controller;

            if (controller != null)
            {
                RectTransform canvasRt = _hudCanvas != null ? _hudCanvas.transform as RectTransform : null;
                controller.ConfigureHudWidgets(
                    _physicalCrosshairRoot,
                    _physicalCrosshairCanvasGroup,
                    _crosshairTopBar,
                    _crosshairBottomBar,
                    _crosshairLeftBar,
                    _crosshairRightBar,
                    canvasRt);
            }

            CoopHitmarkerPresenter hitmarker = _hitmarkerPresenter != null ? _hitmarkerPresenter : ResolveHitmarkerPresenter();
            if (hitmarker != null)
                hitmarker.SuppressLegacyOnGuiCrosshair = controller != null;
        }

        private void TrySyncPhysicalCrosshairBinding()
        {
            CoopPhysicalCrosshairController target = _physicalCrosshairController;
            if (target == null && _player != null)
                target = _player.PhysicalCrosshairController;

            if (target != null && !ReferenceEquals(_boundCrosshairController, target))
            {
                BindPhysicalCrosshairController(target);
            }
            else if (_boundCrosshairController != null && _hitmarkerPresenter != null && !_hitmarkerPresenter.SuppressLegacyOnGuiCrosshair)
            {
                _hitmarkerPresenter.SuppressLegacyOnGuiCrosshair = true;
            }
        }

        private void TrySyncDamageFeedbackBinding()
        {
            if (_hitmarkerHud != null && _player != null && !ReferenceEquals(_boundHitmarkerPlayer, _player))
            {
                EnsureUguiHierarchy();
                RectTransform hmCanvasRt = _hudCanvas != null ? _hudCanvas.transform as RectTransform : null;
                _hitmarkerHud.Configure(hmCanvasRt, _player, _physicalCrosshairRoot);
                _boundHitmarkerPlayer = _player;
            }

            if (_player == null)
                return;

            CoopPlayerDamageFeedbackBridge bridge = _player.DamageFeedbackBridge;
            if (bridge == null || ReferenceEquals(_boundDamageFeedbackBridge, bridge))
                return;

            EnsureUguiHierarchy();
            RectTransform canvasRt = _hudCanvas != null ? _hudCanvas.transform as RectTransform : null;
            _directionalDamageArcHud?.Configure(canvasRt, bridge, _player.transform);
            _screenClawSlashHud?.Configure(canvasRt, bridge, _player.transform);
            _damagePostProcessDriver?.Configure(bridge, _player, _player.ViewCamera);
            _boundDamageFeedbackBridge = bridge;
        }

        private CoopHudShaderAndParticlePresenter ResolveHudJuicePresenter()
        {
            if (_hudJuicePresenter == null)
            {
                _hudJuicePresenter = GetComponent<CoopHudShaderAndParticlePresenter>()
                    ?? FindAnyObjectByType<CoopHudShaderAndParticlePresenter>();
                if (_hudJuicePresenter == null)
                    _hudJuicePresenter = gameObject.AddComponent<CoopHudShaderAndParticlePresenter>();
            }
            _hudJuicePresenter.Configure(_dopaminePresenter != null ? _dopaminePresenter : ResolveDopaminePresenter());
            return _hudJuicePresenter;
        }

        private CoopDopamineFeedbackPresenter ResolveDopaminePresenter()
        {
            if (_dopaminePresenter == null)
            {
                _dopaminePresenter = GetComponent<CoopDopamineFeedbackPresenter>()
                    ?? FindAnyObjectByType<CoopDopamineFeedbackPresenter>();
                if (_dopaminePresenter == null)
                    _dopaminePresenter = gameObject.AddComponent<CoopDopamineFeedbackPresenter>();
            }
            CoopPriorityAudioDirector audio = _player != null ? _player.GetComponent<CoopPriorityAudioDirector>() : null;
            _dopaminePresenter.Configure(_match != null ? _match.PowerUpManager : null, audio);
            return _dopaminePresenter;
        }

        private CoopHitmarkerPresenter ResolveHitmarkerPresenter()
        {
            if (_hitmarkerPresenter != null)
                return _hitmarkerPresenter;

            if (_player != null && _player.HitmarkerPresenter != null)
            {
                _hitmarkerPresenter = _player.HitmarkerPresenter;
                return _hitmarkerPresenter;
            }

            _hitmarkerPresenter = GetComponent<CoopHitmarkerPresenter>()
                ?? FindAnyObjectByType<CoopHitmarkerPresenter>();

            if (_hitmarkerPresenter == null)
            {
                GameObject host = _player != null ? _player.gameObject : gameObject;
                _hitmarkerPresenter = host.AddComponent<CoopHitmarkerPresenter>();
            }

            return _hitmarkerPresenter;
        }

        private void SyncHudVisualJuice()
        {
            CoopHudShaderAndParticlePresenter hudJuice = _hudJuicePresenter;
            if (hudJuice == null)
                return;

            float hpRatio = _player != null && _player.MaxHealth > 0f
                ? Mathf.Clamp01(_player.CurrentHealth / _player.MaxHealth)
                : 1f;
            hudJuice.SetHealthRatio(hpRatio);
            hudJuice.SetReducedFlash(_dopaminePresenter != null && _dopaminePresenter.ReducedFlash);

            if (_match == null)
                return;

            int wave = _match.CurrentWave;
            MatchPhase phase = _match.Phase;
            RelayQuestStage stage = _match.RelayQuestController != null
                ? _match.RelayQuestController.Stage
                : _cachedObjectiveStage;

            bool waveChanged = _lastJuiceWave >= 0 && wave != _lastJuiceWave;
            bool exfilPhaseEntered = phase == MatchPhase.ExfilSiege && _lastJuicePhase != MatchPhase.ExfilSiege;
            bool relayOrExfilStageTriggered = _lastJuiceStage != (RelayQuestStage)255
                && stage != _lastJuiceStage
                && (stage == RelayQuestStage.AlignNodes || stage == RelayQuestStage.ExfilUnlocked || stage == RelayQuestStage.ExfilInProgress);

            if ((waveChanged || exfilPhaseEntered || relayOrExfilStageTriggered) && _dopaminePresenter != null)
                _dopaminePresenter.NotifyWaveBannerShown(_match.BannerMessage, exfilPhaseEntered || relayOrExfilStageTriggered);

            _lastJuiceWave = wave;
            _lastJuicePhase = phase;
            _lastJuiceStage = stage;
        }

        private void EnsureMatchSubscription()
        {
            if (_match == null)
                _match = CoopZombieMatchController.Instance;

            if (_subscribedMatch == _match)
                return;

            UnsubscribeMatch();
            if (_match != null)
            {
                _match.SpAwarded += OnMatchSpAwarded;
                _subscribedMatch = _match;
            }
        }

        private void UnsubscribeMatch()
        {
            if (_subscribedMatch != null)
            {
                _subscribedMatch.SpAwarded -= OnMatchSpAwarded;
                _subscribedMatch = null;
            }
        }

        private void OnMatchSpAwarded(int spDelta, HitFeedbackTier tier)
        {
            if (_hitmarkerPresenter != null)
                _hitmarkerPresenter.NotifySpAwarded(spDelta, tier);
        }

        // =========================================================================
        // 1. TOP HEADER (Wave, Phase, Power, Telemetry)
        // =========================================================================

        private void RefreshTopHeader(CoopZombieMatchController match)
        {
            _stringCache.SetWaveDirty(_waveText, ref _cachedWave, match.CurrentWave);

            MatchPhase phase = match.Phase;
            if (phase == MatchPhase.Intermission)
            {
                int tenths = Mathf.Max(0, Mathf.CeilToInt(match.IntermissionRemainingSeconds * 10f));
                if (_cachedPhase != phase || _cachedIntermissionTenths != tenths)
                {
                    _cachedPhase = phase;
                    _cachedIntermissionTenths = tenths;
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("NEXT WAVE: ");
                    _stringCache.AppendTimerTenthsInvariant(sb, tenths);
                    sb.Append("  [G]");
                    _stringCache.CommitBuild(_phaseText);
                }
            }
            else
            {
                int remaining = match.ZombiesRemaining;
                if (_cachedPhase != phase || _cachedZombiesRemaining != remaining)
                {
                    _cachedPhase = phase;
                    _cachedZombiesRemaining = remaining;
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("REMAINING: ");
                    _stringCache.AppendIntInvariant(sb, remaining);
                    sb.Append("  (");
                    AppendPhaseName(sb, phase);
                    sb.Append(')');
                    _stringCache.CommitBuild(_phaseText);
                }
            }

            bool lastThree = match.IsLastThreeSprintActive;
            if (_lastThreeBadge != null && _lastThreeBadge.activeSelf != lastThree)
                _lastThreeBadge.SetActive(lastThree);

            bool powerOnline = match.PowerGridOnline;
            int mode = match.Transport != null ? (int)match.Transport.Mode : -1;
            if (!_hasCachedPower || _cachedPowerOnline != powerOnline || _cachedTransportMode != mode)
            {
                _hasCachedPower = true;
                _cachedPowerOnline = powerOnline;
                _cachedTransportMode = mode;
                StringBuilder sb = _stringCache.BeginBuild();
                sb.Append(powerOnline ? "POWER: ONLINE" : "POWER: OFFLINE");
                if (match.Transport != null)
                {
                    sb.Append("  |  ");
                    AppendTransportModeName(sb, match.Transport.Mode);
                }
                _stringCache.CommitBuild(_powerText);
                _powerText.color = powerOnline ? ObjectiveCyanColor : ObjectiveAmberColor;
            }

            if (_telemetryPanel != null && _telemetryPanel.activeSelf != _showNetcodeTelemetry)
                _telemetryPanel.SetActive(_showNetcodeTelemetry);

            if (_showNetcodeTelemetry)
            {
                BandwidthTelemetryReport tel = match.LatestTelemetry;
                _stringCache.SetFixedTwoDecimalsDirty(_wireRateText, ref _cachedWireRateHundredths, tel.KilobytesPerSecond, "Wire: ", " KB/s (<=80)");
                if (_cachedPacketsSent != tel.TotalPacketsSent || _cachedPacketsDropped != tel.TotalPacketsDropped)
                {
                    _cachedPacketsSent = tel.TotalPacketsSent;
                    _cachedPacketsDropped = tel.TotalPacketsDropped;
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("Pkts: ");
                    _stringCache.AppendLongInvariant(sb, tel.TotalPacketsSent);
                    sb.Append(" | Drop: ");
                    _stringCache.AppendLongInvariant(sb, tel.TotalPacketsDropped);
                    _stringCache.CommitBuild(_packetsText);
                }
            }
        }

        private void RefreshObjectiveAndExfil(CoopZombieMatchController match)
        {
            string label = RefreshObjectiveLabel(match, out Color accentColor);
            bool hasObj = !string.IsNullOrEmpty(label);
            if (_objectiveRoot != null && _objectiveRoot.activeSelf != hasObj)
                _objectiveRoot.SetActive(hasObj);
            if (hasObj)
            {
                _objectiveText.color = accentColor;
            }

            CoopExfilSiegeController siege = match.ExfilSiegeController ?? CoopExfilSiegeController.ActiveController;
            bool showVote = siege != null && siege.IsVoteActive;
            if (_exfilVoteRoot != null && _exfilVoteRoot.activeSelf != showVote)
                _exfilVoteRoot.SetActive(showVote);

            if (showVote)
            {
                int voteSec = Mathf.Max(0, Mathf.CeilToInt(siege.VoteRemainingSeconds));
                int yes = siege.YesVoteCount;
                int no = siege.NoVoteCount;
                bool localVoted = siege.LocalPlayerHasVoted;
                if (_cachedHudVoteSec != voteSec || _cachedHudVoteYes != yes || _cachedHudVoteNo != no || _cachedHudLocalVoted != localVoted)
                {
                    _cachedHudVoteSec = voteSec;
                    _cachedHudVoteYes = yes;
                    _cachedHudVoteNo = no;
                    _cachedHudLocalVoted = localVoted;
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("EXFIL VOTE (");
                    _stringCache.AppendIntInvariant(sb, voteSec);
                    sb.Append("s) — YES: ");
                    _stringCache.AppendIntInvariant(sb, yes);
                    sb.Append(" / NO: ");
                    _stringCache.AppendIntInvariant(sb, no);
                    sb.Append(localVoted ? "  |  RECORDED" : "  |  [F1/Y] YES  [F2/N] NO");
                    _stringCache.CommitBuild(_exfilVoteText);
                }
            }

            bool showSiege = !showVote && siege != null && match.Phase == MatchPhase.ExfilSiege;
            if (_exfilSiegeRoot != null && _exfilSiegeRoot.activeSelf != showSiege)
                _exfilSiegeRoot.SetActive(showSiege);

            if (showSiege)
            {
                bool isOvertime = siege.IsOvertimeActive;
                int padZombies = Mathf.Max(0, siege.RemainingPadZombieCount);
                int sec = isOvertime
                    ? Mathf.Max(0, Mathf.CeilToInt(siege.OvertimeRemainingSeconds))
                    : Mathf.Max(0, Mathf.CeilToInt(siege.ExfilRemainingSeconds));

                if (_cachedHudSiegeOvertime != isOvertime ||
                    _cachedHudPadZombies != padZombies ||
                    (isOvertime ? _cachedHudOvertimeSec != sec : _cachedHudSiegeSec != sec))
                {
                    _cachedHudSiegeOvertime = isOvertime;
                    _cachedHudPadZombies = padZombies;
                    if (isOvertime) _cachedHudOvertimeSec = sec;
                    else _cachedHudSiegeSec = sec;

                    StringBuilder sb = _stringCache.BeginBuild();
                    if (isOvertime)
                    {
                        sb.Append("OVERTIME — ");
                        _stringCache.AppendIntInvariant(sb, sec);
                        sb.Append("s  |  PAD ZOMBIES: ");
                        _stringCache.AppendIntInvariant(sb, padZombies);
                        _exfilSiegeBg.color = new Color(0.28f, 0.10f, 0.06f, 0.90f);
                        _exfilSiegeText.color = ObjectiveAmberColor;
                    }
                    else
                    {
                        int mins = sec / 60;
                        int remSec = sec % 60;
                        sb.Append("EXFIL SIEGE — ");
                        if (mins < 10) sb.Append('0');
                        _stringCache.AppendIntInvariant(sb, mins);
                        sb.Append(':');
                        if (remSec < 10) sb.Append('0');
                        _stringCache.AppendIntInvariant(sb, remSec);
                        sb.Append("  |  PAD ZOMBIES: ");
                        _stringCache.AppendIntInvariant(sb, padZombies);
                        _exfilSiegeBg.color = new Color(0.05f, 0.14f, 0.10f, 0.88f);
                        _exfilSiegeText.color = ObjectiveGreenColor;
                    }
                    _stringCache.CommitBuild(_exfilSiegeText);
                }
            }
        }

        private void RefreshBanners(CoopZombieMatchController match)
        {
            bool showBanner = match.BannerTimer > 0f && !string.IsNullOrEmpty(match.BannerMessage);
            if (_bannerRoot != null && _bannerRoot.activeSelf != showBanner)
                _bannerRoot.SetActive(showBanner);
            if (showBanner)
                _stringCache.SetStaticTextDirty(_bannerText, ref _cachedBannerMsg, match.BannerMessage);

            bool showThreat = match.ThreatSubtitleTimer > 0f && !string.IsNullOrEmpty(match.ThreatSubtitleMessage);
            if (_threatRoot != null && _threatRoot.activeSelf != showThreat)
                _threatRoot.SetActive(showThreat);
            if (showThreat)
                _stringCache.SetStaticTextDirty(_threatText, ref _cachedThreatMsg, match.ThreatSubtitleMessage);

            bool showPing = _pingSubtitleTimer > 0f && !string.IsNullOrEmpty(_pingSubtitleMessage);
            if (_pingRoot != null && _pingRoot.activeSelf != showPing)
                _pingRoot.SetActive(showPing);
            if (showPing)
            {
                _stringCache.SetStaticTextDirty(_pingText, ref _cachedPingMsg, _pingSubtitleMessage);
                _pingText.color = _pingSubtitleColor;
            }
        }

        // =========================================================================
        // 2. BOTTOM-LEFT SQUAD VITALS (Own HP/AP/Bleed/Stamina + 3 Teammates)
        // =========================================================================

        private void RefreshOwnVitals(PlayerMatchLedger ledger, CoopPlayerController player)
        {
            float armor = player.CurrentArmor;
            int armorCeil = Mathf.CeilToInt(armor);
            _stringCache.SetRatioDirty(_armorText, ref _cachedArmorCeil, ref _cachedArmorMax, armorCeil, 100, "AP ", " / ", null);
            _armorSeg1Fill.fillAmount = Mathf.Clamp01(armor / 50f);
            _armorSeg2Fill.fillAmount = Mathf.Clamp01((armor - 50f) / 50f);

            if (ledger.IsDead)
            {
                if (!_cachedDowned || _cachedBleedoutTenths != -1)
                {
                    _cachedDowned = true;
                    _cachedBleedoutTenths = -1;
                    _hpText.SetText("DEAD — SPECTATING");
                    _hpText.color = TextMutedColor;
                }
                _hpBarFill.fillAmount = 0f;
                _hpBarFill.color = TextMutedColor;
            }
            else if (ledger.IsDowned)
            {
                int bleedTenths = Mathf.Max(0, Mathf.CeilToInt((BalanceCatalog.DownedBleedoutSeconds - ledger.DownedElapsedSeconds) * 10f));
                bool beingRevived = player.IsReviveInProgress || player.IsBeingRevivedByTeammate;
                if (!_cachedDowned || _cachedBleedoutTenths != bleedTenths || _cachedBeingRevived != beingRevived)
                {
                    _cachedDowned = true;
                    _cachedBleedoutTenths = bleedTenths;
                    _cachedBeingRevived = beingRevived;
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("DOWNED ");
                    _stringCache.AppendTimerTenthsInvariant(sb, bleedTenths);
                    sb.Append(beingRevived ? " [PAUSED]" : (ledger.IsInDownedGraceWindow ? " [GRACE]" : " [DECAY]"));
                    _stringCache.CommitBuild(_hpText);
                    _hpText.color = beingRevived ? RevivingMintColor : DownedAmberColor;
                }
                _hpBarFill.fillAmount = Mathf.Max(player.SelfReviveProgress01, player.BeingRevivedProgress01);
                _hpBarFill.color = beingRevived ? RevivingMintColor : DownedAmberColor;
            }
            else
            {
                int hpCeil = Mathf.CeilToInt(player.CurrentHealth);
                int maxHp = Mathf.Max(1, Mathf.CeilToInt(player.MaxHealth));
                bool bleeding = player.IsBleeding;
                if (_cachedDowned || _cachedBleeding != bleeding || _cachedHpCeil != hpCeil || _cachedMaxHpCeil != maxHp)
                {
                    _cachedDowned = false;
                    _cachedBeingRevived = false;
                    _cachedBleeding = bleeding;
                    _cachedHpCeil = hpCeil;
                    _cachedMaxHpCeil = maxHp;
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("HP ");
                    _stringCache.AppendIntInvariant(sb, hpCeil);
                    sb.Append(" / ");
                    _stringCache.AppendIntInvariant(sb, maxHp);
                    if (bleeding)
                        sb.Append(" [BLEED]");
                    _stringCache.CommitBuild(_hpText);
                    _hpText.color = bleeding ? HealthLowRedColor : TextPrimaryColor;
                }
                float hpPct = Mathf.Clamp01(player.CurrentHealth / Mathf.Max(1f, player.MaxHealth));
                _hpBarFill.fillAmount = hpPct;
                _hpBarFill.color = hpPct < 0.35f ? HealthLowRedColor : HealthGreenColor;
            }

            bool showBleed = player.IsBleeding && !ledger.IsDowned;
            if (_bleedRoot != null && _bleedRoot.activeSelf != showBleed)
                _bleedRoot.SetActive(showBleed);
            if (showBleed)
            {
                int bandState = player.IsBandaging ? 1 : 0;
                if (_cachedBandagingState != bandState)
                {
                    _cachedBandagingState = bandState;
                    _bleedText.SetText(player.IsBandaging ? "BANDAGING WOUND..." : "[HOLD H] BANDAGE (1.5s)");
                }
                _bandageBarFill.fillAmount = player.IsBandaging ? player.BandageProgress01 : 0f;
            }

            float staminaPct = player.Stamina != null ? player.Stamina.NormalizedStamina : 1f;
            bool exhausted = player.Stamina != null && player.Stamina.IsExhausted;
            _staminaBarFill.fillAmount = staminaPct;
            _staminaBarFill.color = exhausted ? DownedAmberColor : ObjectiveCyanColor;

            float effectiveMeleeCd = Mathf.Max(
                player.MeleeCooldownRemaining,
                player.TacticalShoveController != null ? player.TacticalShoveController.CooldownRemainingSec : 0f);
            float meleeReadiness = player.TacticalShoveReadiness01;
            if (_meleeCooldownBarFill != null)
            {
                _meleeCooldownBarFill.fillAmount = meleeReadiness;
                _meleeCooldownBarFill.color = meleeReadiness >= 0.999f ? ObjectiveCyanColor : DownedAmberColor;
            }

            int meleeKey;
            if (player.IsQuickMeleeSwinging)
                meleeKey = -1;
            else if (effectiveMeleeCd > 0f)
                meleeKey = Mathf.Clamp(Mathf.CeilToInt(effectiveMeleeCd * 20f) - 1, 0, CooldownLabels.Length - 1);
            else if (player.Stamina != null && !player.Stamina.CanQuickMelee)
                meleeKey = -2;
            else
                meleeKey = -3;

            if (_cachedMeleeStateKey != meleeKey)
            {
                _cachedMeleeStateKey = meleeKey;
                if (meleeKey == -1)
                    _meleeStatusText.SetText("[V] SWING");
                else if (meleeKey == -2)
                    _meleeStatusText.SetText("[V] LOW STAM");
                else if (meleeKey == -3)
                    _meleeStatusText.SetText("[V] MELEE");
                else
                    _meleeStatusText.SetText(CooldownLabels[meleeKey]);
                _meleeStatusText.color = meleeKey == -2 ? ObjectiveAmberColor : TextPrimaryColor;
            }
        }

        private void RefreshSquadCards(CoopZombieMatchController match)
        {
            CoopReviveNetworkController reviveNet = match != null ? match.ReviveNetworkController : null;
            int count = reviveNet != null ? reviveNet.GetAllSlotStates(_squadSlotScratch) : 0;
            int localSlot = match != null ? match.LocalPlayerId.Slot : 1;

            int cardIdx = 0;
            for (int i = 0; i < count && cardIdx < MaxTeammateCards; i++)
            {
                ref readonly CoopPlayerVitalReplicatedSlot s = ref _squadSlotScratch[i];
                if (!s.IsRegistered || s.PlayerSlot == localSlot)
                    continue;

                SquadCardWidgets card = _squadCards[cardIdx];
                if (!card.IsVisible)
                {
                    card.IsVisible = true;
                    card.Root.SetActive(true);
                }

                if (!card.HasCachedSlot || !card.CachedSlot.Equals(s))
                {
                    card.HasCachedSlot = true;
                    card.CachedSlot = s;

                    int slotIdx = Mathf.Clamp(s.PlayerSlot - 1, 0, PlayerTagLabels.Length - 1);
                    card.LabelText.SetText(PlayerTagLabels[slotIdx]);

                    StringBuilder sb = _stringCache.BeginBuild();
                    if (s.IsDeadSpectator)
                    {
                        sb.Append("DEAD");
                        card.StatusText.color = TextMutedColor;
                        card.RingFill.fillAmount = 0f;
                        card.BarFill.fillAmount = 0f;
                    }
                    else if (s.IsDowned)
                    {
                        int sec = Mathf.CeilToInt(s.DownedRemainingSeconds);
                        sb.Append(s.IsBeingRevived ? "REV " : "DOWN ");
                        _stringCache.AppendIntInvariant(sb, sec);
                        sb.Append('s');
                        Color ringCol = s.IsBeingRevived ? RevivingMintColor : HealthLowRedColor;
                        card.StatusText.color = ringCol;
                        card.RingFill.color = ringCol;
                        card.RingFill.fillAmount = Mathf.Clamp01(s.DownedRemainingSeconds / BalanceCatalog.DownedBleedoutSeconds);
                        card.BarFill.color = DownedAmberColor;
                        card.BarFill.fillAmount = card.RingFill.fillAmount;
                    }
                    else
                    {
                        _stringCache.AppendIntInvariant(sb, s.HealthByte);
                        sb.Append('/');
                        _stringCache.AppendIntInvariant(sb, s.MaxHealthByte);
                        card.StatusText.color = TextPrimaryColor;
                        float hpPct = Mathf.Clamp01((float)s.HealthByte / Mathf.Max(1, s.MaxHealthByte));
                        card.RingFill.color = hpPct < 0.35f ? HealthLowRedColor : HealthGreenColor;
                        card.RingFill.fillAmount = hpPct;
                        card.BarFill.color = card.RingFill.color;
                        card.BarFill.fillAmount = hpPct;
                    }
                    _stringCache.CommitBuild(card.StatusText);
                }
                cardIdx++;
            }

            for (int i = cardIdx; i < MaxTeammateCards; i++)
            {
                SquadCardWidgets card = _squadCards[i];
                if (card.IsVisible)
                {
                    card.IsVisible = false;
                    card.HasCachedSlot = false;
                    card.Root.SetActive(false);
                }
            }
        }

        // =========================================================================
        // 3. BOTTOM-CENTER PERK BADGES & RADIAL POWER-UP SWEEPS
        // =========================================================================

        private void RefreshPerkBadges(PlayerMatchLedger ledger)
        {
            int count = ledger.ActivePerks.Count;
            for (int i = 0; i < MaxPerkBadges; i++)
            {
                PerkBadgeWidgets badge = _perkBadges[i];
                if (i < count)
                {
                    if (!badge.IsVisible)
                    {
                        badge.IsVisible = true;
                        badge.Root.SetActive(true);
                    }
                    PerkType perk = ledger.ActivePerks[i];
                    if (!badge.HasCached || badge.CachedPerk != perk)
                    {
                        badge.HasCached = true;
                        badge.CachedPerk = perk;
                        badge.AccentBar.color = CoopPolygonThemeCatalog.GetPerkColor(perk);
                        badge.LabelText.SetText(GetPerkShortName(perk));
                    }
                }
                else if (badge.IsVisible)
                {
                    badge.IsVisible = false;
                    badge.HasCached = false;
                    badge.Root.SetActive(false);
                }
            }
        }

        private void RefreshPowerUpBadges(CoopZombieMatchController match)
        {
            CoopPowerUpManager mgr = match != null ? match.PowerUpManager : null;
            bool reducedFlash = _dopaminePresenter != null && _dopaminePresenter.ReducedFlash;

            for (int i = 0; i < TimedPowerUpCount; i++)
            {
                PowerUpBadgeWidgets badge = _powerUpBadges[i];
                PowerUpType type = TimedPowerUpOrder[i];
                float remaining = mgr != null ? mgr.GetRemainingSeconds(type) : 0f;
                bool active = remaining > 0f;

                if (badge.IsVisible != active)
                {
                    badge.IsVisible = active;
                    badge.Root.SetActive(active);
                }

                if (!active)
                    continue;

                float maxDuration = Mathf.Max(0.1f, CoopActivePowerUpState.GetDefaultDurationSeconds(type));
                float fill01 = Mathf.Clamp01(remaining / maxDuration);
                float blinkAlpha = PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(remaining, Time.time, reducedFlash);
                Color accent = CoopPolygonThemeCatalog.GetPowerUpColor(type);

                badge.RadialSweep.fillAmount = fill01;
                badge.RadialSweep.color = new Color(accent.r, accent.g, accent.b, blinkAlpha);
                badge.TitleText.color = new Color(accent.r, accent.g, accent.b, blinkAlpha);
                badge.CanvasGroupTintBg.color = new Color(0.05f, 0.07f, 0.10f, 0.86f * blinkAlpha);

                _stringCache.SetTimerTenthsDirty(badge.TimerText, ref badge.CachedTenths, remaining);
            }
        }

        // =========================================================================
        // 4. BOTTOM-RIGHT SP/SALVAGE, 2-SLOT WEAPON & 5-STAGE RELOAD BAR
        // =========================================================================

        private void RefreshEconomyAndLoadout(PlayerMatchLedger ledger, CoopPlayerController player, CoopZombieMatchController match)
        {
            if (_dopaminePresenter != null)
                _dopaminePresenter.SyncAuthoritativeSp(ledger.SignalPoints);

            int displayedSp = _dopaminePresenter != null ? _dopaminePresenter.DisplayedSp : ledger.SignalPoints;
            _stringCache.SetPrefixedIntDirty(_spText, ref _cachedSp, "SP: ", displayedSp);
            float spScale = _dopaminePresenter != null ? _dopaminePresenter.SpCounterScale : 1f;
            _spRect.localScale = new Vector3(spScale, spScale, 1f);

            _stringCache.SetPrefixedIntDirty(_salvageText, ref _cachedSalvage, "SALV: ", ledger.Salvage);

            int lethalClamped = Mathf.Clamp(ledger.LethalCharges, 0, BalanceCatalog.LethalMaxCharges);
            if (_cachedLethalType != ledger.LethalType || _cachedLethalCharges != lethalClamped)
            {
                _cachedLethalType = ledger.LethalType;
                _cachedLethalCharges = lethalClamped;
                StringBuilder sb = _stringCache.BeginBuild();
                sb.Append(ledger.LethalType == LethalEquipmentType.Molotov ? "MOLOTOV [3]: " : "FRAG [3]: ");
                _stringCache.AppendIntInvariant(sb, lethalClamped);
                sb.Append("/2");
                _stringCache.CommitBuild(_lethalText);
                _lethalText.color = lethalClamped > 0 ? DownedAmberColor : TextMutedColor;
            }

            if (_cachedDecoyCharges != ledger.NoiseDecoyCharges)
            {
                _cachedDecoyCharges = ledger.NoiseDecoyCharges;
                StringBuilder sb = _stringCache.BeginBuild();
                sb.Append("DECOY [4/G]: ");
                _stringCache.AppendIntInvariant(sb, Mathf.Clamp(ledger.NoiseDecoyCharges, 0, 2));
                sb.Append("/2");
                _stringCache.CommitBuild(_decoyText);
                _decoyText.color = ledger.NoiseDecoyCharges > 0 ? SpGoldColor : TextMutedColor;
            }

            CoopNoiseDecoyThrowable activeDecoy = match.SpawnDirector != null ? match.SpawnDirector.GetPrimaryActiveDecoy() : null;
            bool showDecoyBanner = activeDecoy != null && !activeDecoy.HasDetonated && activeDecoy.HasLanded;
            if (_activeDecoyBanner != null && _activeDecoyBanner.activeSelf != showDecoyBanner)
                _activeDecoyBanner.SetActive(showDecoyBanner);
            if (showDecoyBanner)
                _stringCache.SetTimerTenthsDirty(_activeDecoyText, ref _cachedActiveDecoyTenths, activeDecoy.RemainingSeconds, "DECOY: ");

            bool showSelfRevive = match.IsSoloMatch;
            if (_selfReviveText != null && _selfReviveText.gameObject.activeSelf != showSelfRevive)
                _selfReviveText.gameObject.SetActive(showSelfRevive);
            if (showSelfRevive)
            {
                int sr = Mathf.Clamp(ledger.SelfReviveCharges, 0, BalanceCatalog.SoloSelfReviveMaxChargesPerMatch);
                if (_cachedSelfReviveCharges != sr)
                {
                    _cachedSelfReviveCharges = sr;
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("SELF-REVIVE: ");
                    _stringCache.AppendIntInvariant(sb, sr);
                    sb.Append("/3");
                    _stringCache.CommitBuild(_selfReviveText);
                    _selfReviveText.color = sr > 0 ? RevivingMintColor : TextMutedColor;
                }
            }

            CoopWeaponLoadout loadout = player.Loadout;
            if (loadout != null)
            {
                RefreshWeaponSlotWidget(0, loadout.GetSlot(0), loadout.ActiveSlotIndex == 0);
                RefreshWeaponSlotWidget(1, loadout.GetSlot(1), loadout.ActiveSlotIndex == 1);
                RefreshFiveStageReloadBar(loadout.ActiveSlot, player.ActiveReloadController);
            }
        }

        private void RefreshWeaponSlotWidget(int slotIdx, WeaponSlotState slot, bool isActive)
        {
            WeaponSlotWidgets w = _weaponSlotWidgets[slotIdx];
            if (!w.HasActiveState || w.CachedIsActive != isActive)
            {
                w.HasActiveState = true;
                w.CachedIsActive = isActive;
                w.Background.color = isActive ? ActiveSlotBg : InactiveSlotBg;
                w.AccentLine.color = isActive ? ObjectiveCyanColor : BarTrackColor;
            }

            if (slot == null || slot.IsEmpty)
            {
                if (w.CachedWeaponId != string.Empty)
                {
                    w.CachedWeaponId = string.Empty;
                    w.NameText.SetText("---");
                    w.OverclockText.SetText(string.Empty);
                    w.ModText.SetText(string.Empty);
                    w.AmmoText.SetText("0 / 0");
                }
                return;
            }

            string idVal = slot.Spec.Id.Value;
            if (!string.Equals(w.CachedWeaponId, idVal, System.StringComparison.Ordinal))
            {
                w.CachedWeaponId = idVal;
                StringBuilder sb = _stringCache.BeginBuild();
                sb.Append('[');
                _stringCache.AppendIntInvariant(sb, slotIdx + 1);
                sb.Append("] ");
                sb.Append(slot.Spec.DisplayName);
                _stringCache.CommitBuild(w.NameText);
            }

            if (w.CachedOverclock != slot.OverclockTier)
            {
                w.CachedOverclock = slot.OverclockTier;
                w.OverclockText.SetText(GetOverclockShortTag(slot.OverclockTier));
                w.OverclockText.color = slot.OverclockTier > OverclockTier.Tier0 ? OverclockMagentaColor : TextMutedColor;
            }

            if (w.CachedMod != slot.AmmoMod)
            {
                w.CachedMod = slot.AmmoMod;
                w.ModText.SetText(GetAmmoModShortTag(slot.AmmoMod));
                w.ModText.color = slot.AmmoMod != AmmoModType.None ? ObjectiveAmberColor : TextMutedColor;
            }

            _stringCache.SetAmmoDirty(w.AmmoText, ref w.CachedMag, ref w.CachedReserve, slot.AmmoInMag, slot.ReserveAmmo);
        }

        public void RefreshActiveReloadOverlayForTesting(
            bool reloading,
            bool isShellByShell,
            float progress01,
            CoopActiveReloadController activeReload)
        {
            if (!_isUguiInitialized)
                EnsureUguiHierarchy();
            UpdateActiveReloadOverlayWidgets(reloading, isShellByShell, progress01, activeReload);
        }

        private void RefreshFiveStageReloadBar(WeaponSlotState activeSlot, CoopActiveReloadController activeReload = null)
        {
            bool reloading = activeSlot != null && activeSlot.IsReloading;
            bool isShellByShell = activeSlot != null && activeSlot.IsShellByShell;
            MechanicalReloadStage stage = reloading ? activeSlot.ActiveReloadStage : MechanicalReloadStage.Ready;
            float progress = reloading ? activeSlot.ReloadProgress01 : 0f;
            int pct = reloading ? Mathf.Clamp(Mathf.RoundToInt(progress * 100f), 0, 100) : 0;

            if (_cachedReloadStage != stage)
            {
                _cachedReloadStage = stage;
                _reloadStageHeaderText.SetText(ReloadStageNames[Mathf.Clamp((int)stage, 0, ReloadStageCount - 1)]);
                _reloadStageHeaderText.color = reloading ? ReloadActiveColor : TextMutedColor;
            }

            if (_cachedReloadPct != pct)
            {
                _cachedReloadPct = pct;
                if (reloading)
                    _stringCache.SetPercentDirty(_reloadPercentText, ref _cachedReloadPct, pct);
                else
                    _reloadPercentText.SetText(string.Empty);
            }

            int activeStageIdx = (int)stage;
            for (int i = 0; i < ReloadStageCount; i++)
            {
                if (!reloading)
                {
                    _reloadStageBars[i].color = i == 0 ? ReloadDoneColor : ReloadPendingColor;
                    _reloadStageLabels[i].color = i == 0 ? TextPrimaryColor : TextMutedColor;
                }
                else if (i < activeStageIdx)
                {
                    _reloadStageBars[i].color = ReloadDoneColor;
                    _reloadStageLabels[i].color = TextPrimaryColor;
                }
                else if (i == activeStageIdx)
                {
                    _reloadStageBars[i].color = ReloadActiveColor;
                    _reloadStageLabels[i].color = ReloadActiveColor;
                }
                else
                {
                    _reloadStageBars[i].color = ReloadPendingColor;
                    _reloadStageLabels[i].color = TextMutedColor;
                }
            }

            UpdateActiveReloadOverlayWidgets(reloading, isShellByShell, progress, activeReload);
        }

        private void UpdateActiveReloadOverlayWidgets(
            bool reloading,
            bool isShellByShell,
            float progress01,
            CoopActiveReloadController activeReload)
        {
            bool showSweetSpot = reloading && !isShellByShell;
            if (_reloadSweetSpotHighlight != null)
            {
                if (_reloadSweetSpotHighlight.enabled != showSweetSpot)
                    _reloadSweetSpotHighlight.enabled = showSweetSpot;
                if (showSweetSpot)
                    _reloadSweetSpotHighlight.color = ReloadSweetSpotGoldColor;
            }

            if (_reloadProgressCursorImage != null && _reloadProgressCursor != null)
            {
                if (_reloadProgressCursorImage.enabled != showSweetSpot)
                    _reloadProgressCursorImage.enabled = showSweetSpot;
                if (showSweetSpot)
                {
                    float p = Mathf.Clamp01(progress01);
                    _reloadProgressCursor.anchorMin = new Vector2(p, 0.48f);
                    _reloadProgressCursor.anchorMax = new Vector2(p, 1.08f);
                }
            }

            if (_reloadOutcomeFlashOverlay != null)
            {
                float alpha = activeReload != null ? activeReload.FlashAlpha01 : 0f;
                ActiveReloadOutcome flashOutcome = activeReload != null ? activeReload.FlashOutcome : ActiveReloadOutcome.None;
                bool showFlash = alpha > 0.001f && (flashOutcome == ActiveReloadOutcome.Perfect || flashOutcome == ActiveReloadOutcome.Fumble);
                if (_reloadOutcomeFlashOverlay.enabled != showFlash)
                    _reloadOutcomeFlashOverlay.enabled = showFlash;

                if (showFlash)
                {
                    Color fc = flashOutcome == ActiveReloadOutcome.Perfect ? ReloadPerfectFlashColor : ReloadFumbleFlashColor;
                    fc.a = alpha * 0.72f;
                    _reloadOutcomeFlashOverlay.color = fc;
                }
            }
        }

        // =========================================================================
        // 5. INTERACT PROMPTS, SPECTATOR & HOST-DROP MODAL
        // =========================================================================

        private void RefreshInteractPrompts(CoopPlayerController player)
        {
            bool hasPrimary = !string.IsNullOrEmpty(player.ActivePrompt);
            bool hasParallel = !string.IsNullOrEmpty(player.ParallelBarricadePrompt);
            bool hasSecondary = !string.IsNullOrEmpty(player.SecondaryPrompt);
            bool hasTertiary = !string.IsNullOrEmpty(player.TertiaryPrompt);
            bool any = hasPrimary || hasParallel || hasSecondary || hasTertiary;

            if (_interactRoot != null && _interactRoot.activeSelf != any)
                _interactRoot.SetActive(any);
            if (!any)
                return;

            _interactPrimaryText.gameObject.SetActive(hasPrimary);
            if (hasPrimary) _stringCache.SetStaticTextDirty(_interactPrimaryText, ref _cachedPrimaryPrompt, player.ActivePrompt);

            _interactParallelText.gameObject.SetActive(hasParallel);
            if (hasParallel) _stringCache.SetStaticTextDirty(_interactParallelText, ref _cachedParallelPrompt, player.ParallelBarricadePrompt);

            _interactSecondaryText.gameObject.SetActive(hasSecondary);
            if (hasSecondary) _stringCache.SetStaticTextDirty(_interactSecondaryText, ref _cachedSecondaryPrompt, player.SecondaryPrompt);

            _interactTertiaryText.gameObject.SetActive(hasTertiary);
            if (hasTertiary) _stringCache.SetStaticTextDirty(_interactTertiaryText, ref _cachedTertiaryPrompt, player.TertiaryPrompt);

            float holdProgress = Mathf.Max(player.HoldReviveProgress01, player.HoldRepairProgress01);
            bool showHold = holdProgress > 0.001f;
            if (_interactHoldBarRoot.activeSelf != showHold)
                _interactHoldBarRoot.SetActive(showHold);
            if (showHold)
                _interactHoldBarFill.fillAmount = holdProgress;
        }

        private void RefreshSpectatorOverlay(PlayerMatchLedger ledger)
        {
            bool isDead = ledger.IsDead;
            if (_spectatorRoot != null && _spectatorRoot.activeSelf != isDead)
                _spectatorRoot.SetActive(isDead);
            if (!isDead)
                return;

            CoopSpectatorCamera spec = _match != null ? _match.SpectatorCamera : null;
            int targetSlot = spec != null ? spec.CurrentTargetSlot : 0;
            SpectatorCameraMode mode = spec != null ? spec.Mode : SpectatorCameraMode.FreeOrbit;
            int hpCeil = spec != null ? Mathf.CeilToInt(spec.CurrentTargetHp) : 0;
            bool targetDowned = spec != null && spec.CurrentTargetIsDowned;

            if (_cachedSpectatorTargetSlot != targetSlot ||
                _cachedSpectatorMode != mode ||
                _cachedSpectatorHpCeil != hpCeil ||
                _cachedSpectatorDowned != targetDowned)
            {
                _cachedSpectatorTargetSlot = targetSlot;
                _cachedSpectatorMode = mode;
                _cachedSpectatorHpCeil = hpCeil;
                _cachedSpectatorDowned = targetDowned;

                if (mode == SpectatorCameraMode.FreeOrbit || targetSlot <= 0)
                {
                    _spectatorHeaderText.SetText("SPECTATING — FREE ORBIT");
                }
                else
                {
                    StringBuilder sb = _stringCache.BeginBuild();
                    sb.Append("SPECTATING P");
                    _stringCache.AppendIntInvariant(sb, targetSlot);
                    sb.Append(targetDowned ? " (DOWNED)" : " (");
                    if (!targetDowned)
                    {
                        _stringCache.AppendIntInvariant(sb, hpCeil);
                        sb.Append(" HP)");
                    }
                    _stringCache.CommitBuild(_spectatorHeaderText);
                }
            }
        }

        private void RefreshHostDropModal()
        {
            CoopHostDropModalData modal = CoopSessionResilienceController.ActiveHostDropModal;
            if (_hasCachedHostDropModal &&
                string.Equals(_cachedHostDropTitle, modal.Title, System.StringComparison.Ordinal) &&
                string.Equals(_cachedHostDropMessage, modal.Message, System.StringComparison.Ordinal) &&
                _cachedHostDropSavedXp == modal.SavedXpDelta &&
                _cachedHostDropSavedKills == modal.SavedKillsDelta &&
                _cachedHostDropSavedHeadshots == modal.SavedHeadshotsDelta &&
                _cachedHostDropTotalXp == modal.TotalAccountXp &&
                _cachedHostDropAccountLevel == modal.AccountLevel)
            {
                return;
            }

            _hasCachedHostDropModal = true;
            _cachedHostDropTitle = modal.Title;
            _cachedHostDropMessage = modal.Message;
            _cachedHostDropSavedXp = modal.SavedXpDelta;
            _cachedHostDropSavedKills = modal.SavedKillsDelta;
            _cachedHostDropSavedHeadshots = modal.SavedHeadshotsDelta;
            _cachedHostDropTotalXp = modal.TotalAccountXp;
            _cachedHostDropAccountLevel = modal.AccountLevel;

            _hostDropTitleText.SetText(modal.Title ?? string.Empty);
            _hostDropMessageText.SetText(modal.Message ?? string.Empty);

            StringBuilder sb = _stringCache.BeginBuild();
            sb.Append("SAVED: +");
            _stringCache.AppendLongInvariant(sb, modal.SavedXpDelta);
            sb.Append(" XP  |  ");
            _stringCache.AppendIntInvariant(sb, modal.SavedKillsDelta);
            sb.Append(" KILLS  |  ");
            _stringCache.AppendIntInvariant(sb, modal.SavedHeadshotsDelta);
            sb.Append(" HEADSHOTS");
            _stringCache.CommitBuild(_hostDropLine1Text);

            sb = _stringCache.BeginBuild();
            sb.Append("ACCOUNT LV ");
            _stringCache.AppendIntInvariant(sb, modal.AccountLevel);
            sb.Append("  |  TOTAL XP: ");
            _stringCache.AppendLongInvariant(sb, modal.TotalAccountXp);
            _stringCache.CommitBuild(_hostDropLine2Text);
        }

        // =========================================================================
        // OBJECTIVE LABEL (Public API preserved)
        // =========================================================================

        public string RefreshObjectiveLabel(CoopZombieMatchController match, out Color accentColor)
        {
            bool powerOnline = match != null && match.PowerGridOnline;
            int wave = match != null ? match.CurrentWave : 1;
            CoopRelayQuestController relay = match != null ? match.RelayQuestController : CoopRelayQuestController.ActiveController;
            CoopExfilSiegeController siege = match != null ? match.ExfilSiegeController : CoopExfilSiegeController.ActiveController;

            RelayQuestStage stage = relay != null
                ? relay.Stage
                : (powerOnline ? RelayQuestStage.AlignNodes : RelayQuestStage.AwaitPower);
            int aligned = relay != null ? relay.AlignedNodeCount : 0;
            int activeNode = relay != null ? relay.ActiveNodeIndex : -1;
            int progressPct = relay != null && activeNode >= 0
                ? Mathf.Clamp(Mathf.RoundToInt(relay.ActiveProgress01 * 100f), 0, 100)
                : 0;
            bool paused = relay != null && relay.IsActiveNodePaused;
            bool voteActive = siege != null && siege.IsVoteActive;
            bool overtimeActive = siege != null && siege.IsOvertimeActive;
            bool endlessActive = match != null && match.WaveDirector != null && match.WaveDirector.IsEndlessModeSelected && match.Phase != MatchPhase.ExfilSiege && match.Phase != MatchPhase.VictoryExfil;

            if (stage == RelayQuestStage.ExfilInProgress || (match != null && match.Phase == MatchPhase.ExfilSiege))
            {
                accentColor = overtimeActive ? ObjectiveAmberColor : ObjectiveGreenColor;
                stage = RelayQuestStage.ExfilInProgress;
            }
            else if (!powerOnline)
            {
                accentColor = ObjectiveAmberColor;
            }
            else if (aligned < BalanceCatalog.RelayNodeCount)
            {
                accentColor = paused ? ObjectiveAmberColor : ObjectiveCyanColor;
            }
            else if (wave >= BalanceCatalog.ExfilMinWave)
            {
                accentColor = ObjectiveGreenColor;
            }
            else
            {
                accentColor = ObjectiveCyanColor;
            }

            if (_hasCachedObjective &&
                _cachedObjectivePowerOnline == powerOnline &&
                _cachedObjectiveStage == stage &&
                _cachedObjectiveAligned == aligned &&
                _cachedObjectiveActiveNode == activeNode &&
                _cachedObjectiveProgressPct == progressPct &&
                _cachedObjectivePaused == paused &&
                _cachedObjectiveWave == wave &&
                _cachedObjectiveVoteActive == voteActive &&
                _cachedObjectiveOvertime == overtimeActive &&
                _cachedObjectiveEndless == endlessActive)
            {
                return _objectiveLabel;
            }

            _hasCachedObjective = true;
            _cachedObjectivePowerOnline = powerOnline;
            _cachedObjectiveStage = stage;
            _cachedObjectiveAligned = aligned;
            _cachedObjectiveActiveNode = activeNode;
            _cachedObjectiveProgressPct = progressPct;
            _cachedObjectivePaused = paused;
            _cachedObjectiveWave = wave;
            _cachedObjectiveVoteActive = voteActive;
            _cachedObjectiveOvertime = overtimeActive;
            _cachedObjectiveEndless = endlessActive;

            _scratchSb.Clear();
            if (stage == RelayQuestStage.ExfilCompleted)
            {
                _scratchSb.Append("OBJECTIVE: Extraction Complete");
            }
            else if (stage == RelayQuestStage.ExfilInProgress)
            {
                _scratchSb.Append(overtimeActive
                    ? "OBJECTIVE: OVERTIME — Clear Exfil Pad"
                    : "OBJECTIVE: Hold Exfil Zone");
            }
            else if (voteActive)
            {
                _scratchSb.Append("OBJECTIVE: Squad Exfil Vote in Progress");
            }
            else if (!powerOnline)
            {
                _scratchSb.Append("OBJECTIVE: Restore Facility Power Grid (");
                _stringCache.AppendIntInvariant(_scratchSb, BalanceCatalog.GeneratorActivationCostSp);
                _scratchSb.Append(" SP)");
            }
            else if (aligned < BalanceCatalog.RelayNodeCount)
            {
                _scratchSb.Append("OBJECTIVE: Align Relay Nodes (");
                _stringCache.AppendIntInvariant(_scratchSb, aligned);
                _scratchSb.Append('/');
                _stringCache.AppendIntInvariant(_scratchSb, BalanceCatalog.RelayNodeCount);
                _scratchSb.Append(')');

                if (activeNode >= 0)
                {
                    if (paused)
                    {
                        _scratchSb.Append(" — [PAUSED — Return to 8m Ring]");
                    }
                    else
                    {
                        _scratchSb.Append(" — [Active: ");
                        _stringCache.AppendIntInvariant(_scratchSb, progressPct);
                        _scratchSb.Append("%]");
                    }
                }
            }
            else if (wave < BalanceCatalog.ExfilMinWave)
            {
                _scratchSb.Append("OBJECTIVE: Survive to Wave ");
                _stringCache.AppendIntInvariant(_scratchSb, BalanceCatalog.ExfilMinWave);
                _scratchSb.Append(" for Exfil (Current: Wave ");
                _stringCache.AppendIntInvariant(_scratchSb, wave);
                _scratchSb.Append(')');
            }
            else if (endlessActive)
            {
                _scratchSb.Append("OBJECTIVE: Endless Mode — Survive or Re-Trigger Exfil Radio (Wave ");
                _stringCache.AppendIntInvariant(_scratchSb, wave);
                _scratchSb.Append(')');
            }
            else
            {
                _scratchSb.Append("OBJECTIVE: Exfil Ready — Activate Exfil Radio");
            }

            _objectiveLabel = _scratchSb.ToString();
            if (_objectiveText != null)
                _objectiveText.SetText(_scratchSb);
            return _objectiveLabel;
        }

        // =========================================================================
        // UGUI/TMP HIERARCHY CONSTRUCTION (Runs Once in Awake)
        // =========================================================================

        private void EnsureUguiHierarchy()
        {
            if (_isUguiInitialized && _hudCanvas != null)
                return;

            EnsureProceduralSprites();

            if (_hudCanvas == null)
            {
                if (_hudJuicePresenter != null && _hudJuicePresenter.HudCanvas != null)
                {
                    _hudCanvas = _hudJuicePresenter.HudCanvas;
                }
                else
                {
                    var canvasGo = new GameObject("CoopZombiesHudCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
                    canvasGo.transform.SetParent(transform, false);
                    _hudCanvas = canvasGo.GetComponent<Canvas>();
                    _hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    _hudCanvas.sortingOrder = 100;
                    var scaler = canvasGo.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f, 1080f);
                    scaler.matchWidthOrHeight = 0.5f;
                    _ownsCanvas = true;
                }
            }

            Transform root = _hudCanvas.transform;
            BuildTopHeader(root);
            BuildCenterOverlays(root);
            BuildBottomLeftVitals(root);
            BuildBottomCenterPerksAndPowerUps(root);
            BuildBottomRightEconomyAndLoadout(root);

            if (_scoreboardOverlay == null)
                _scoreboardOverlay = GetComponent<CoopScoreboardOverlay>() ?? gameObject.AddComponent<CoopScoreboardOverlay>();
            _scoreboardOverlay.Initialize(_hudCanvas, _stringCache);

            RectTransform canvasRt = _hudCanvas.transform as RectTransform;
            if (_directionalDamageArcHud == null)
                _directionalDamageArcHud = GetComponent<CoopDirectionalDamageArcHud>();
            if (_directionalDamageArcHud == null)
                _directionalDamageArcHud = gameObject.AddComponent<CoopDirectionalDamageArcHud>();
            _directionalDamageArcHud.Configure(canvasRt, _boundDamageFeedbackBridge, _player != null ? _player.transform : null);

            if (_screenClawSlashHud == null)
                _screenClawSlashHud = GetComponent<CoopScreenClawSlashHud>();
            if (_screenClawSlashHud == null)
                _screenClawSlashHud = gameObject.AddComponent<CoopScreenClawSlashHud>();
            _screenClawSlashHud.Configure(canvasRt, _boundDamageFeedbackBridge, _player != null ? _player.transform : null);

            if (_damagePostProcessDriver == null)
                _damagePostProcessDriver = GetComponent<CoopDamagePostProcessDriver>();
            if (_damagePostProcessDriver == null)
                _damagePostProcessDriver = gameObject.AddComponent<CoopDamagePostProcessDriver>();
            _damagePostProcessDriver.Configure(_boundDamageFeedbackBridge, _player, _player != null ? _player.ViewCamera : null);

            if (_hitmarkerHud == null)
                _hitmarkerHud = GetComponent<CoopHitmarkerHud>();
            if (_hitmarkerHud == null)
                _hitmarkerHud = gameObject.AddComponent<CoopHitmarkerHud>();
            _hitmarkerHud.Configure(canvasRt, _player, _physicalCrosshairRoot);
            _boundHitmarkerPlayer = _player;

            if (_bo6HitmarkerHud == null)
                _bo6HitmarkerHud = GetComponent<CoopBo6HitmarkerHud>();
            if (_bo6HitmarkerHud == null)
                _bo6HitmarkerHud = gameObject.AddComponent<CoopBo6HitmarkerHud>();
            _bo6HitmarkerHud.Configure(canvasRt, _physicalCrosshairRoot);

            if (_lensBloodSplatterHud == null)
                _lensBloodSplatterHud = GetComponent<CoopLensBloodSplatterHud>();
            if (_lensBloodSplatterHud == null)
                _lensBloodSplatterHud = gameObject.AddComponent<CoopLensBloodSplatterHud>();
            _lensBloodSplatterHud.Configure(canvasRt);

            _isUguiInitialized = true;
        }

        private void BuildTopHeader(Transform root)
        {
            // Top-Left Wave Card
            var waveCard = CreatePanel(root, "WaveHeaderPanel", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -24f), new Vector2(290f, 84f), PanelBgColor);
            CreateFillImage(waveCard, "AccentTop", new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 3f), ObjectiveCyanColor);
            _waveText = CreateTmp(waveCard, "WaveText", "WAVE 0", 28, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -10f), new Vector2(-24f, 34f));
            _phaseText = CreateTmp(waveCard, "PhaseText", "REMAINING: 0", 15, FontStyles.Bold, TextMutedColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(16f, 12f), new Vector2(-24f, 26f));

            var lastThree = CreatePanel(root, "LastThreeBadge", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -114f), new Vector2(180f, 26f), new Color(0.45f, 0.14f, 0.08f, 0.90f));
            CreateTmp(lastThree, "Text", "LAST 3 SPRINT", 13, FontStyles.Bold, ObjectiveAmberColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _lastThreeBadge = lastThree.gameObject;
            _lastThreeBadge.SetActive(false);

            // Top-Center Objective / Vote / Siege
            var objPanel = CreatePanel(root, "ObjectiveHeader", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(640f, 38f), PanelBgColor);
            _objectiveText = CreateTmp(objPanel, "ObjectiveText", _objectiveLabel, 17, FontStyles.Bold, ObjectiveAmberColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, new Vector2(12f, 0f), new Vector2(-24f, 0f));
            _objectiveRoot = objPanel.gameObject;

            var votePanel = CreatePanel(root, "ExfilVoteStrip", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -68f), new Vector2(680f, 34f), new Color(0.05f, 0.14f, 0.10f, 0.90f));
            _exfilVoteText = CreateTmp(votePanel, "Text", string.Empty, 15, FontStyles.Bold, ObjectiveGreenColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _exfilVoteRoot = votePanel.gameObject;
            _exfilVoteRoot.SetActive(false);

            var siegePanel = CreatePanel(root, "ExfilSiegeStrip", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -68f), new Vector2(560f, 34f), new Color(0.05f, 0.14f, 0.10f, 0.88f));
            _exfilSiegeBg = siegePanel.GetComponent<Image>();
            _exfilSiegeText = CreateTmp(siegePanel, "Text", string.Empty, 15, FontStyles.Bold, ObjectiveGreenColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _exfilSiegeRoot = siegePanel.gameObject;
            _exfilSiegeRoot.SetActive(false);

            // Top-Right Power + Telemetry
            var rightCard = CreatePanel(root, "PowerTelemetryPanel", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -24f), new Vector2(310f, 64f), PanelBgColor);
            _powerText = CreateTmp(rightCard, "PowerText", "POWER: OFFLINE", 15, FontStyles.Bold, ObjectiveAmberColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -8f), new Vector2(-28f, 24f));
            CreateTmp(rightCard, "HintText", "[F3] Telemetry  |  [TAB] Scores", 12, FontStyles.Normal, TextMutedColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 8f), new Vector2(-28f, 20f));

            var telPanel = CreatePanel(root, "NetcodeTelemetry", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -94f), new Vector2(310f, 54f), PanelDarkColor);
            _wireRateText = CreateTmp(telPanel, "WireRate", "Wire: 0.00 KB/s (<=80)", 13, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -6f), new Vector2(-28f, 20f));
            _packetsText = CreateTmp(telPanel, "Packets", "Pkts: 0 | Drop: 0", 13, FontStyles.Normal, TextMutedColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(14f, 6f), new Vector2(-28f, 20f));
            _telemetryPanel = telPanel.gameObject;
            _telemetryPanel.SetActive(false);
        }

        private void BuildCenterOverlays(Transform root)
        {
            var banner = CreatePanel(root, "WaveBanner", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(680f, 44f), PanelDarkColor);
            _bannerText = CreateTmp(banner, "Text", string.Empty, 20, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _bannerRoot = banner.gameObject;
            _bannerRoot.SetActive(false);

            var threat = CreatePanel(root, "ThreatSubtitle", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -168f), new Vector2(520f, 32f), new Color(0.18f, 0.06f, 0.06f, 0.88f));
            _threatText = CreateTmp(threat, "Text", string.Empty, 15, FontStyles.Bold, ObjectiveAmberColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _threatRoot = threat.gameObject;
            _threatRoot.SetActive(false);

            var ping = CreatePanel(root, "PingSubtitle", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -206f), new Vector2(460f, 28f), PanelDarkColor);
            _pingText = CreateTmp(ping, "Text", string.Empty, 14, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _pingRoot = ping.gameObject;
            _pingRoot.SetActive(false);

            // Center Interact Prompt
            var interact = CreatePanel(root, "InteractPromptPanel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -110f), new Vector2(540f, 112f), PanelDarkColor);
            _interactPrimaryText = CreateTmp(interact, "Primary", string.Empty, 16, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -6f), new Vector2(-24f, 26f));
            _interactParallelText = CreateTmp(interact, "Parallel", string.Empty, 14, FontStyles.Bold, ObjectiveAmberColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -32f), new Vector2(-24f, 22f));
            _interactSecondaryText = CreateTmp(interact, "Secondary", string.Empty, 14, FontStyles.Normal, TextPrimaryColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -54f), new Vector2(-24f, 22f));
            _interactTertiaryText = CreateTmp(interact, "Tertiary", string.Empty, 14, FontStyles.Normal, TextMutedColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -76f), new Vector2(-24f, 22f));
            var holdBg = CreatePanel(interact, "HoldBarBg", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(260f, 8f), BarTrackColor);
            _interactHoldBarFill = CreateFilledBar(holdBg, "Fill", ObjectiveCyanColor);
            _interactHoldBarRoot = holdBg.gameObject;
            _interactHoldBarRoot.SetActive(false);
            _interactRoot = interact.gameObject;
            _interactRoot.SetActive(false);

            // Spectator Banner
            var spec = CreatePanel(root, "SpectatorOverlay", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 96f), new Vector2(540f, 62f), PanelDarkColor);
            _spectatorHeaderText = CreateTmp(spec, "Header", "SPECTATING — FREE ORBIT", 16, FontStyles.Bold, ObjectiveCyanColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(12f, -6f), new Vector2(-24f, 24f));
            CreateTmp(spec, "Hint", "[LMB/RMB] Cycle Teammate  |  [SPACE] Orbit / Follow", 13, FontStyles.Normal, TextMutedColor, TextAlignmentOptions.Center, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(12f, 8f), new Vector2(-24f, 22f));
            _spectatorRoot = spec.gameObject;
            _spectatorRoot.SetActive(false);

            // Host-Drop Modal
            var modal = CreatePanel(root, "HostDropModal", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 250f), new Color(0.04f, 0.06f, 0.09f, 0.96f));
            CreateFillImage(modal, "TopWarnBar", new Vector2(0f, 1f), new Vector2(1f, 1f), Vector2.zero, new Vector2(0f, 5f), ObjectiveAmberColor);
            _hostDropTitleText = CreateTmp(modal, "Title", string.Empty, 20, FontStyles.Bold, ObjectiveAmberColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -18f), new Vector2(-40f, 32f));
            _hostDropMessageText = CreateTmp(modal, "Message", string.Empty, 15, FontStyles.Normal, TextPrimaryColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -56f), new Vector2(-40f, 48f));
            _hostDropLine1Text = CreateTmp(modal, "Summary1", string.Empty, 15, FontStyles.Bold, RevivingMintColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -118f), new Vector2(-40f, 26f));
            _hostDropLine2Text = CreateTmp(modal, "Summary2", string.Empty, 14, FontStyles.Bold, ObjectiveCyanColor, TextAlignmentOptions.Center, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(20f, -148f), new Vector2(-40f, 26f));
            CreateTmp(modal, "Footer", "PRESS [ENTER] TO RETURN TO LOBBY", 14, FontStyles.Bold, TextMutedColor, TextAlignmentOptions.Center, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(20f, 18f), new Vector2(-40f, 28f));
            _hostDropRoot = modal.gameObject;
            _hostDropRoot.SetActive(false);

            // S-CHAR-05 Physical Muzzle-Projected Crosshair (0 B/frame UGUI 4-bar reticle)
            RectTransform xhairRoot = CreateRect(root, "PhysicalCrosshairRoot", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(128f, 128f));
            CanvasGroup xhairCg = xhairRoot.gameObject.AddComponent<CanvasGroup>();
            xhairCg.interactable = false;
            xhairCg.blocksRaycasts = false;
            xhairCg.alpha = 1f;

            Color reticleColor = new Color(0.92f, 0.96f, 1.0f, 1.0f);
            Image topBar = CreateImageObj(xhairRoot, "TopBar", _whiteSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 12f), new Vector2(2f, 8f), reticleColor);
            Image bottomBar = CreateImageObj(xhairRoot, "BottomBar", _whiteSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -12f), new Vector2(2f, 8f), reticleColor);
            Image leftBar = CreateImageObj(xhairRoot, "LeftBar", _whiteSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-12f, 0f), new Vector2(8f, 2f), reticleColor);
            Image rightBar = CreateImageObj(xhairRoot, "RightBar", _whiteSprite, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(12f, 0f), new Vector2(8f, 2f), reticleColor);

            _physicalCrosshairRoot = xhairRoot;
            _physicalCrosshairCanvasGroup = xhairCg;
            _crosshairTopBar = topBar.rectTransform;
            _crosshairBottomBar = bottomBar.rectTransform;
            _crosshairLeftBar = leftBar.rectTransform;
            _crosshairRightBar = rightBar.rectTransform;
        }

        private void BuildBottomLeftVitals(Transform root)
        {
            // Own Vitals Panel
            var vitals = CreatePanel(root, "OwnVitalsPanel", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 24f), new Vector2(340f, 134f), PanelBgColor);
            _armorText = CreateTmp(vitals, "ArmorText", "AP 0 / 100", 14, FontStyles.Bold, ObjectiveCyanColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 1f), new Vector2(0.48f, 1f), new Vector2(14f, -10f), new Vector2(-14f, 22f));

            var apSeg1Bg = CreatePanel(vitals, "ArmorSeg1", new Vector2(0.50f, 1f), new Vector2(0.73f, 1f), new Vector2(0f, 0.5f), new Vector2(0f, -21f), new Vector2(0f, 9f), BarTrackColor);
            _armorSeg1Fill = CreateFilledBar(apSeg1Bg, "Fill", ObjectiveCyanColor);
            var apSeg2Bg = CreatePanel(vitals, "ArmorSeg2", new Vector2(0.75f, 1f), new Vector2(0.96f, 1f), new Vector2(0f, 0.5f), new Vector2(0f, -21f), new Vector2(0f, 9f), BarTrackColor);
            _armorSeg2Fill = CreateFilledBar(apSeg2Bg, "Fill", ObjectiveCyanColor);

            _hpText = CreateTmp(vitals, "HpText", "HP 100 / 100", 18, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(14f, -38f), new Vector2(-28f, 26f));
            var hpBg = CreatePanel(vitals, "HpBarBg", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -68f), new Vector2(-28f, 14f), BarTrackColor);
            _hpBarFill = CreateFilledBar(hpBg, "Fill", HealthGreenColor);

            var bleedGo = CreatePanel(vitals, "BleedBanner", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(-28f, 22f), new Color(0.32f, 0.08f, 0.08f, 0.90f));
            _bleedText = CreateTmp(bleedGo, "Text", "[HOLD H] BANDAGE (1.5s)", 12, FontStyles.Bold, HealthLowRedColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _bandageBarFill = CreateFilledBar(bleedGo, "BandageFill", ObjectiveAmberColor);
            _bandageBarFill.fillAmount = 0f;
            _bleedRoot = bleedGo.gameObject;
            _bleedRoot.SetActive(false);

            var stamBg = CreatePanel(vitals, "StaminaBarBg", new Vector2(0f, 0f), new Vector2(0.62f, 0f), new Vector2(0f, 0f), new Vector2(14f, 12f), new Vector2(-14f, 9f), BarTrackColor);
            _staminaBarFill = CreateFilledBar(stamBg, "Fill", ObjectiveCyanColor);
            _meleeStatusText = CreateTmp(vitals, "MeleeStatus", "[V] MELEE", 13, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineRight, new Vector2(0.63f, 0f), new Vector2(1f, 0f), new Vector2(0f, 9f), new Vector2(-14f, 20f));
            var meleeCdBg = CreatePanel(vitals, "MeleeCooldownBarBg", new Vector2(0.63f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(0f, 4f), new Vector2(-14f, 4f), BarTrackColor);
            _meleeCooldownBarFill = CreateFilledBar(meleeCdBg, "Fill", ObjectiveCyanColor);

            // 3 Teammate Squad Cards with Radial Downed/Health Rings
            for (int i = 0; i < MaxTeammateCards; i++)
            {
                float y = 166f + (i * 44f);
                var cardRt = CreatePanel(root, $"SquadCard_{i + 1}", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, y), new Vector2(340f, 38f), PanelBgColor);

                // Radial ring background + fill
                var ringBg = CreateImageObj(cardRt, "RingBg", _ringSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(26f, 26f), BarTrackColor);
                var ringFill = CreateImageObj(ringBg.transform, "RingFill", _ringSprite, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, HealthGreenColor);
                ringFill.type = Image.Type.Filled;
                ringFill.fillMethod = Image.FillMethod.Radial360;
                ringFill.fillOrigin = (int)Image.Origin360.Top;
                ringFill.fillClockwise = true;
                ringFill.fillAmount = 1f;

                var labelTmp = CreateTmp(cardRt, "SlotLabel", "P2", 14, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(44f, 0f), new Vector2(40f, 0f));
                var statusTmp = CreateTmp(cardRt, "Status", "100/100", 13, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(0.62f, 1f), new Vector2(84f, 0f), new Vector2(-84f, 0f));

                var barBg = CreatePanel(cardRt, "BarBg", new Vector2(0.64f, 0.5f), new Vector2(0.96f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 8f), BarTrackColor);
                var barFill = CreateFilledBar(barBg, "Fill", HealthGreenColor);

                cardRt.gameObject.SetActive(false);
                _squadCards[i] = new SquadCardWidgets
                {
                    Root = cardRt.gameObject,
                    RingFill = ringFill,
                    BarFill = barFill,
                    LabelText = labelTmp,
                    StatusText = statusTmp
                };
            }
        }

        private void BuildBottomCenterPerksAndPowerUps(Transform root)
        {
            // Perk Badge Row
            var perkRow = CreateRect(root, "PerkBadgeRow", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(MaxPerkBadges * 106f, 38f));
            for (int i = 0; i < MaxPerkBadges; i++)
            {
                float x = (i - (MaxPerkBadges - 1) * 0.5f) * 106f;
                var badgeRt = CreatePanel(perkRow, $"PerkBadge_{i}", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(98f, 34f), PanelDarkColor);
                var accent = CreateFillImage(badgeRt, "Accent", new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 4f), ObjectiveCyanColor);
                var txt = CreateTmp(badgeRt, "Label", string.Empty, 12, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.Center, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(2f, 3f), new Vector2(-4f, -4f));
                badgeRt.gameObject.SetActive(false);
                _perkBadges[i] = new PerkBadgeWidgets
                {
                    Root = badgeRt.gameObject,
                    AccentBar = accent,
                    LabelText = txt
                };
            }

            // Timed Power-Up Radial Sweep Badges
            var puRow = CreateRect(root, "PowerUpSweepRow", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(TimedPowerUpCount * 168f, 54f));
            for (int i = 0; i < TimedPowerUpCount; i++)
            {
                float x = (i - (TimedPowerUpCount - 1) * 0.5f) * 168f;
                var puRt = CreatePanel(puRow, $"PowerUp_{i}", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(x, 0f), new Vector2(158f, 48f), PanelDarkColor);
                var bgImg = puRt.GetComponent<Image>();

                var ringBg = CreateImageObj(puRt, "SweepBg", _ringSprite, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(34f, 34f), BarTrackColor);
                var sweep = CreateImageObj(ringBg.transform, "SweepFill", _ringSprite, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, ObjectiveCyanColor);
                sweep.type = Image.Type.Filled;
                sweep.fillMethod = Image.FillMethod.Radial360;
                sweep.fillOrigin = (int)Image.Origin360.Top;
                sweep.fillClockwise = true;
                sweep.fillAmount = 1f;

                var titleTmp = CreateTmp(puRt, "Title", TimedPowerUpNames[i], 12, FontStyles.Bold, ObjectiveCyanColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(48f, -2f), new Vector2(-54f, 0f));
                var timerTmp = CreateTmp(puRt, "Timer", "00.0s", 14, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(1f, 0.55f), new Vector2(48f, 2f), new Vector2(-54f, 0f));

                puRt.gameObject.SetActive(false);
                _powerUpBadges[i] = new PowerUpBadgeWidgets
                {
                    Root = puRt.gameObject,
                    CanvasGroupTintBg = bgImg,
                    RadialSweep = sweep,
                    TitleText = titleTmp,
                    TimerText = timerTmp
                };
            }
        }

        private void BuildBottomRightEconomyAndLoadout(Transform root)
        {
            // Active Decoy Banner above Bottom-Right Panel
            var decoyBanner = CreatePanel(root, "ActiveDecoyBanner", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 224f), new Vector2(360f, 26f), new Color(0.05f, 0.14f, 0.18f, 0.90f));
            _activeDecoyText = CreateTmp(decoyBanner, "Text", "DECOY: 00.0s", 13, FontStyles.Bold, ObjectiveCyanColor, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _activeDecoyBanner = decoyBanner.gameObject;
            _activeDecoyBanner.SetActive(false);

            var panel = CreatePanel(root, "EconomyLoadoutPanel", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 24f), new Vector2(360f, 194f), PanelBgColor);

            // 2 Weapon Slots (Primary & Secondary)
            for (int i = 0; i < 2; i++)
            {
                float y = -8f - (i * 42f);
                var slotRt = CreatePanel(panel, $"WeaponSlot_{i + 1}", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(-16f, 38f), i == 0 ? ActiveSlotBg : InactiveSlotBg);
                var slotBg = slotRt.GetComponent<Image>();
                var accent = CreateFillImage(slotRt, "AccentLeft", new Vector2(0f, 0f), new Vector2(0f, 1f), Vector2.zero, new Vector2(4f, 0f), i == 0 ? ObjectiveCyanColor : BarTrackColor);

                var nameTmp = CreateTmp(slotRt, "Name", "---", 14, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(0.55f, 1f), new Vector2(10f, 0f), new Vector2(-10f, 0f));
                var ocTmp = CreateTmp(slotRt, "Overclock", string.Empty, 11, FontStyles.Bold, OverclockMagentaColor, TextAlignmentOptions.MidlineLeft, new Vector2(0.54f, 0.5f), new Vector2(0.76f, 1f), Vector2.zero, Vector2.zero);
                var modTmp = CreateTmp(slotRt, "AmmoMod", string.Empty, 11, FontStyles.Bold, ObjectiveAmberColor, TextAlignmentOptions.MidlineLeft, new Vector2(0.54f, 0f), new Vector2(0.76f, 0.5f), Vector2.zero, Vector2.zero);
                var ammoTmp = CreateTmp(slotRt, "Ammo", "0 / 0", 16, FontStyles.Bold, TextPrimaryColor, TextAlignmentOptions.MidlineRight, new Vector2(0.74f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-10f, 0f));

                _weaponSlotWidgets[i] = new WeaponSlotWidgets
                {
                    Background = slotBg,
                    AccentLine = accent,
                    NameText = nameTmp,
                    OverclockText = ocTmp,
                    ModText = modTmp,
                    AmmoText = ammoTmp
                };
            }

            // 5-Stage Mechanical Reload Bar
            _reloadStageHeaderText = CreateTmp(panel, "ReloadStageHeader", "READY", 11, FontStyles.Bold, TextMutedColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(12f, -94f), new Vector2(0f, 16f));
            _reloadPercentText = CreateTmp(panel, "ReloadPct", string.Empty, 11, FontStyles.Bold, ReloadActiveColor, TextAlignmentOptions.MidlineRight, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(0f, -94f), new Vector2(-12f, 16f));

            var stageContainer = CreateRect(panel, "ReloadStageBars", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(-24f, 20f));
            for (int i = 0; i < ReloadStageCount; i++)
            {
                float xMin = i / (float)ReloadStageCount;
                float xMax = (i + 1) / (float)ReloadStageCount;
                var segRt = CreatePanel(stageContainer, $"Stage_{i}", new Vector2(xMin, 0.55f), new Vector2(xMax, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-4f, 0f), ReloadPendingColor);
                _reloadStageBars[i] = segRt.GetComponent<Image>();
                _reloadStageLabels[i] = CreateTmp(stageContainer, $"StageLbl_{i}", ReloadStageNames[i], 9, FontStyles.Bold, TextMutedColor, TextAlignmentOptions.Center, new Vector2(xMin, 0f), new Vector2(xMax, 0.55f), Vector2.zero, Vector2.zero);
            }

            // S-FEEL-07 Active Reload Sweet-Spot Bracket ([0.62..0.78]), Progress Cursor & Flash Overlay
            _reloadSweetSpotHighlight = CreateImageObj(
                stageContainer,
                "ActiveReloadSweetSpot",
                _whiteSprite,
                new Vector2(0.62f, 0.52f),
                new Vector2(0.78f, 1.05f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                Vector2.zero,
                ReloadSweetSpotGoldColor);
            _reloadSweetSpotHighlight.raycastTarget = false;
            _reloadSweetSpotHighlight.enabled = false;

            _reloadProgressCursorImage = CreateImageObj(
                stageContainer,
                "ActiveReloadCursor",
                _whiteSprite,
                new Vector2(0f, 0.48f),
                new Vector2(0f, 1.08f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                new Vector2(2.5f, 0f),
                Color.white);
            _reloadProgressCursorImage.raycastTarget = false;
            _reloadProgressCursorImage.enabled = false;
            _reloadProgressCursor = _reloadProgressCursorImage.rectTransform;

            _reloadOutcomeFlashOverlay = CreateImageObj(
                stageContainer,
                "ActiveReloadOutcomeFlash",
                _whiteSprite,
                new Vector2(0f, 0.55f),
                new Vector2(1f, 1f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                Vector2.zero,
                Color.clear);
            _reloadOutcomeFlashOverlay.raycastTarget = false;
            _reloadOutcomeFlashOverlay.enabled = false;

            // Economy Row: SP + Salvage
            _spText = CreateTmp(panel, "SpText", "SP: 0", 17, FontStyles.Bold, SpGoldColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(0.52f, 0f), new Vector2(12f, 34f), new Vector2(-12f, 26f));
            _spRect = _spText.rectTransform;
            _salvageText = CreateTmp(panel, "SalvageText", "SALV: 0", 15, FontStyles.Bold, SalvageCyanColor, TextAlignmentOptions.MidlineRight, new Vector2(0.52f, 0f), new Vector2(1f, 0f), new Vector2(0f, 34f), new Vector2(-12f, 26f));

            // Equipment Row: Lethal + Decoy + Solo Self-Revive
            _lethalText = CreateTmp(panel, "LethalText", "FRAG [3]: 2/2", 12, FontStyles.Bold, DownedAmberColor, TextAlignmentOptions.MidlineLeft, new Vector2(0f, 0f), new Vector2(0.36f, 0f), new Vector2(12f, 10f), new Vector2(0f, 20f));
            _decoyText = CreateTmp(panel, "DecoyText", "DECOY [4/G]: 0/2", 12, FontStyles.Bold, TextMutedColor, TextAlignmentOptions.Center, new Vector2(0.36f, 0f), new Vector2(0.70f, 0f), Vector2.zero, new Vector2(0f, 20f));
            _selfReviveText = CreateTmp(panel, "SelfReviveText", "SR: 1/3", 12, FontStyles.Bold, RevivingMintColor, TextAlignmentOptions.MidlineRight, new Vector2(0.70f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(-12f, 20f));
        }

        // =========================================================================
        // PROCEDURAL SPRITES & UI BUILDER HELPERS
        // =========================================================================

        private void EnsureProceduralSprites()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "CoopHud_White", hideFlags = HideFlags.HideAndDontSave };
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
                _whiteSprite = Sprite.Create(_whiteTex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            }

            if (_ringTex == null)
            {
                const int size = 64;
                _ringTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "CoopHud_RadialRing", hideFlags = HideFlags.HideAndDontSave };
                float center = (size - 1) * 0.5f;
                float outer = center - 1f;
                float inner = outer - 10f;
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - center;
                        float dy = y - center;
                        float dist = Mathf.Sqrt(dx * dx + dy * dy);
                        float alpha = dist >= inner && dist <= outer ? 1f : 0f;
                        _ringTex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                    }
                }
                _ringTex.Apply();
                _ringSprite = Sprite.Create(_ringTex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
            }
        }

        private void CleanupProceduralAssets()
        {
            if (_whiteSprite != null) { SafeDestroy(_whiteSprite); _whiteSprite = null; }
            if (_whiteTex != null) { SafeDestroy(_whiteTex); _whiteTex = null; }
            if (_ringSprite != null) { SafeDestroy(_ringSprite); _ringSprite = null; }
            if (_ringTex != null) { SafeDestroy(_ringTex); _ringTex = null; }
        }

        private static void SafeDestroy(Object obj)
        {
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        private RectTransform CreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        private RectTransform CreatePanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rt = CreateRect(parent, name, anchorMin, anchorMax, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        private Image CreateFillImage(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Color color)
        {
            RectTransform rt = CreateRect(parent, name, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private Image CreateFilledBar(Transform parent, string name, Color color)
        {
            RectTransform rt = CreateRect(parent, name, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = _whiteSprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillAmount = 1f;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Image CreateImageObj(Transform parent, string name, Sprite sprite, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static TMP_Text CreateTmp(Transform parent, string name, string initialText, float fontSize, FontStyles style, Color color, TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x, anchorMin.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = initialText;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private static string GetPerkShortName(PerkType perk)
        {
            switch (perk)
            {
                case PerkType.VanguardRig: return "VANGUARD";
                case PerkType.QuickHands: return "QK HANDS";
                case PerkType.FieldMedic: return "MEDIC";
                case PerkType.Overdrive: return "OVERDRIVE";
                case PerkType.HollowPoint: return "HOLLOW PT";
                case PerkType.DeadEye: return "DEAD EYE";
                default: return "PERK";
            }
        }

        private static string GetOverclockShortTag(OverclockTier tier)
        {
            switch (tier)
            {
                case OverclockTier.Tier1: return "OC I";
                case OverclockTier.Tier2: return "OC II";
                case OverclockTier.Tier3: return "OC III";
                default: return string.Empty;
            }
        }

        private static string GetAmmoModShortTag(AmmoModType mod)
        {
            switch (mod)
            {
                case AmmoModType.Incendiary: return "BURN";
                case AmmoModType.CryoSlow: return "CRYO";
                case AmmoModType.ArcChain: return "ARC";
                case AmmoModType.ArmorShred: return "SHRED";
                default: return string.Empty;
            }
        }

        private static void AppendPhaseName(StringBuilder sb, MatchPhase phase)
        {
            switch (phase)
            {
                case MatchPhase.Intermission: sb.Append("Intermission"); break;
                case MatchPhase.Spawning: sb.Append("Spawning"); break;
                case MatchPhase.Active: sb.Append("Active"); break;
                case MatchPhase.BlackoutWave: sb.Append("Blackout"); break;
                case MatchPhase.ExfilSiege: sb.Append("ExfilSiege"); break;
                case MatchPhase.VictoryExfil: sb.Append("Victory"); break;
                case MatchPhase.EndlessMode: sb.Append("Endless"); break;
                case MatchPhase.SquadWipe: sb.Append("Wipe"); break;
                default: sb.Append("Lobby"); break;
            }
        }

        private static void AppendTransportModeName(StringBuilder sb, TransportMode mode)
        {
            switch (mode)
            {
                case TransportMode.LocalLoopback: sb.Append("Solo"); break;
                case TransportMode.UnityNgo: sb.Append("NGO"); break;
                case TransportMode.FishNet: sb.Append("FishNet"); break;
                default: sb.Append("Local"); break;
            }
        }
    }
}
