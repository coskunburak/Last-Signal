using System.Globalization;
using System.Text;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Clean, zero-dependency Tactical HUD for Last Signal Co-op Zombies.
    /// Renders Wave, SP/Salvage, 2-slot weapon ammo, Perks, Downed state, hitmarkers, interact prompts, and [F3] Netcode stats.
    /// </summary>
    public sealed class CoopZombiesHud : MonoBehaviour
    {
        [SerializeField] private CoopZombieMatchController _match;
        [SerializeField] private CoopPlayerController _player;
        [SerializeField] private CoopHitmarkerPresenter _hitmarkerPresenter;

        private const float ResolveIntervalSeconds = 0.5f;

        private CoopZombieMatchController _subscribedMatch;
        private float _nextResolveTime;
        private bool _showNetcodeTelemetry;
        private GUIStyle _titleStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _centerStyle;
        private Texture2D _solidTex;

        // Dirty-checked cached HUD strings to eliminate steady-state OnGUI allocations.
        private readonly StringBuilder _scratchSb = new StringBuilder(96);

        private int _cachedWave = int.MinValue;
        private string _waveLabel = "WAVE 0";

        private MatchPhase _cachedPhase = (MatchPhase)(-1);
        private int _cachedZombiesRemaining = int.MinValue;
        private int _cachedIntermissionTenths = int.MinValue;
        private string _phaseLabel = string.Empty;

        private bool _cachedPowerOnline;
        private bool _hasCachedPower;
        private int _cachedTransportMode = int.MinValue;
        private string _powerLabel = "POWER: OFFLINE";

        private int _cachedWireRateHundredths = int.MinValue;
        private string _wireRateLabel = "Wire Rate: 0.00 KB/s (<=80)";
        private long _cachedPacketsSent = long.MinValue;
        private long _cachedPacketsDropped = long.MinValue;
        private string _packetsLabel = "Packets: 0 | Drop: 0";

        private bool _cachedDowned;
        private bool _cachedBleeding;
        private bool _cachedBeingRevived;
        private int _cachedBleedoutTenths = int.MinValue;
        private int _cachedHpCeil = int.MinValue;
        private int _cachedMaxHpCeil = int.MinValue;
        private string _hpLabel = "HP  100 / 100";

        private readonly CoopPlayerVitalReplicatedSlot[] _squadSlotScratch = new CoopPlayerVitalReplicatedSlot[CoopSnapshotCodec.MaxPlayers];
        private readonly CoopPlayerVitalReplicatedSlot[] _cachedSquadSlots = new CoopPlayerVitalReplicatedSlot[CoopSnapshotCodec.MaxPlayers];
        private readonly string[] _cachedSquadRowLabels = { string.Empty, string.Empty, string.Empty, string.Empty };
        private int _cachedSpectatorTargetSlot = int.MinValue;
        private SpectatorCameraMode _cachedSpectatorMode = (SpectatorCameraMode)byte.MaxValue;
        private int _cachedSpectatorHpCeil = int.MinValue;
        private bool _cachedSpectatorDowned;
        private string _spectatorHeaderLabel = "SPECTATING — FREE ORBIT";

        private int _cachedPerksCount = -1;
        private int _cachedPerksHash;
        private string _perksLabel = "PERKS: None";

        private int _cachedSlotIndex = -1;
        private string _cachedWeaponIdValue;
        private OverclockTier _cachedOverclockTier = (OverclockTier)(-1);
        private AmmoModType _cachedAmmoMod = (AmmoModType)(-1);
        private string _weaponHeaderLabel = string.Empty;

        private bool _cachedWasReloading;
        private bool _hasCachedAmmo;
        private int _cachedReloadPct = -1;
        private int _cachedAmmoInMag = int.MinValue;
        private int _cachedReserveAmmo = int.MinValue;
        private string _ammoLabel = string.Empty;

        private int _cachedSp = int.MinValue;
        private string _spLabel = "SP: 0";
        private int _cachedSalvage = int.MinValue;
        private string _salvageLabel = "SALVAGE: 0";
        private int _cachedArmorCeil = int.MinValue;
        private string _armorLabel = "AP  0 / 100";
        private int _cachedLethalCharges = int.MinValue;
        private LethalEquipmentType _cachedLethalType = (LethalEquipmentType)byte.MaxValue;
        private string _lethalLabel = "FRAG [3]: 2/2";
        private int _cachedSelfReviveCharges = int.MinValue;
        private string _selfReviveLabel = "SELF-REVIVE: 1/3";
        private int _cachedActiveDecoyTenths = int.MinValue;
        private string _activeDecoyLabel = "DECOY ACTIVE: 0.0s";
        private const string LastThreeSprintLabel = "LAST 3 SPRINT";

        private static readonly string[] DecoyLabels =
        {
            "DECOY [4/G]: 0/2",
            "DECOY [4/G]: 1/2",
            "DECOY [4/G]: 2/2"
        };

        private static readonly string[] ActiveDecoyLabels = BuildActiveDecoyLabelCache();

        private static readonly PowerUpType[] TimedPowerUpOrder =
        {
            PowerUpType.DoubleSignal,
            PowerUpType.InstaDismember,
            PowerUpType.PowerSurge
        };
        private static readonly string[] DoubleSignalCountdownLabels = BuildPowerUpCountdownCache("2X SIGNAL");
        private static readonly string[] InstaDismemberCountdownLabels = BuildPowerUpCountdownCache("INSTA-DISMEMBER");
        private static readonly string[] PowerSurgeCountdownLabels = BuildPowerUpCountdownCache("POWER SURGE");

        private const string MeleeReadyLabel = "[V] MELEE";
        private const string MeleeLowStaminaLabel = "[V] LOW STAM";
        private const string MeleeSwingingLabel = "[V] SWING";
        private static readonly string[] CooldownLabels =
        {
            "[V] 0.05s", "[V] 0.10s", "[V] 0.15s", "[V] 0.20s",
            "[V] 0.25s", "[V] 0.30s", "[V] 0.35s", "[V] 0.40s",
            "[V] 0.45s", "[V] 0.50s", "[V] 0.55s", "[V] 0.60s",
            "[V] 0.65s", "[V] 0.70s", "[V] 0.75s", "[V] 0.80s"
        };

        private const string HostDropReturnButtonLabel = "RETURN TO LOBBY [ENTER]";
        private bool _hasCachedHostDropModal;
        private string _cachedHostDropTitle;
        private string _cachedHostDropMessage;
        private long _cachedHostDropSavedXp;
        private int _cachedHostDropSavedKills;
        private int _cachedHostDropSavedHeadshots;
        private long _cachedHostDropTotalXp;
        private int _cachedHostDropAccountLevel;
        private string _hostDropSummaryLine1 = string.Empty;
        private string _hostDropSummaryLine2 = string.Empty;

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
        private static readonly Color ObjectiveCyanColor = new Color(0.220f, 0.741f, 0.973f, 1f);
        private static readonly Color ObjectiveAmberColor = new Color(0.95f, 0.72f, 0.22f, 1f);
        private static readonly Color ObjectiveGreenColor = new Color(0.180f, 0.780f, 0.440f, 1f);

        private int _cachedHudVoteSec = int.MinValue;
        private int _cachedHudVoteYes = -1;
        private int _cachedHudVoteNo = -1;
        private bool _cachedHudLocalVoted;
        private string _exfilVoteStripLabel = string.Empty;

        private int _cachedHudSiegeSec = int.MinValue;
        private int _cachedHudOvertimeSec = int.MinValue;
        private int _cachedHudPadZombies = -1;
        private bool _cachedHudSiegeOvertime;
        private string _exfilSiegeStripLabel = string.Empty;

        public string CurrentObjectiveLabel => _objectiveLabel;

        public CoopHitmarkerPresenter HitmarkerPresenter => ResolveHitmarkerPresenter();

        public void ConfigureReferences(
            CoopZombieMatchController match,
            CoopPlayerController player,
            CoopHitmarkerPresenter presenter = null)
        {
            _match = match;
            _player = player;
            if (presenter != null)
                _hitmarkerPresenter = presenter;
            EnsureMatchSubscription();
        }

        private void Awake()
        {
            ResolveReferences();
        }

        private void OnEnable()
        {
            ResolveReferences();
            EnsureMatchSubscription();
        }

        private void OnDisable()
        {
            UnsubscribeMatch();
        }

        private void OnDestroy()
        {
            UnsubscribeMatch();
            if (_solidTex != null)
            {
                if (Application.isPlaying)
                    Destroy(_solidTex);
                else
                    DestroyImmediate(_solidTex);
                _solidTex = null;
            }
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
            ResolveHitmarkerPresenter()?.NotifySpAwarded(spDelta, tier);
        }

        private void EnsureStyles()
        {
            if (_solidTex == null)
            {
                _solidTex = new Texture2D(1, 1);
                _solidTex.SetPixel(0, 0, Color.white);
                _solidTex.Apply();
            }

            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.95f, 0.97f, 0.99f) }
                };
            }

            if (_bodyStyle == null)
            {
                _bodyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.86f, 0.90f, 0.94f) }
                };
            }

            if (_centerStyle == null)
            {
                _centerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 17,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white }
                };
            }
        }

        private void OnGUI()
        {
            if (Event.current == null)
                return;

            bool showHostDropModal = CoopSessionResilienceController.IsActiveHostDropModalVisible;
            bool showMatchSummary = CoopMatchSummaryUi.ActiveInstance != null && CoopMatchSummaryUi.ActiveInstance.IsVisible;
            bool isRepaint = Event.current.type == EventType.Repaint;
            if (!isRepaint && !showHostDropModal)
                return;

            float w = Screen.width;
            float h = Screen.height;

            if (isRepaint && !showMatchSummary)
            {
                if (_match == null) _match = CoopZombieMatchController.Instance;
                if (_match != null && _player != null && _player.Loadout != null)
                {
                    EnsureMatchSubscription();
                    EnsureStyles();
                    PlayerMatchLedger ledger = _match.GetLocalLedger();
                    if (ledger != null)
                        DrawTacticalHud(w, h, ledger);
                }
            }

            if (showHostDropModal)
            {
                EnsureStyles();
                DrawHostDropModal(w, h);
            }
        }

        private void DrawTacticalHud(float w, float h, PlayerMatchLedger ledger)
        {

            // Top-Left: Wave + Remaining + Phase
            DrawPanel(new Rect(18, 18, 255, 82), new Color(0.06f, 0.08f, 0.10f, 0.78f));
            GUI.Label(new Rect(30, 24, 230, 30), GetWaveLabel(_match.CurrentWave), _titleStyle);
            GUI.Label(new Rect(30, 58, 235, 24), GetPhaseLabel(_match), _bodyStyle);
            if (_match.IsLastThreeSprintActive)
            {
                DrawPanel(new Rect(18, 104, 175, 24), new Color(0.45f, 0.14f, 0.08f, 0.88f));
                GUI.color = new Color(1.0f, 0.78f, 0.28f);
                GUI.Label(new Rect(30, 106, 155, 20), LastThreeSprintLabel, _bodyStyle);
                GUI.color = Color.white;
            }

            // Top-Right: Power + Netcode Telemetry
            float rightH = _showNetcodeTelemetry ? 120f : 62f;
            DrawPanel(new Rect(w - 295, 18, 277, rightH), new Color(0.06f, 0.08f, 0.10f, 0.78f));
            GUI.Label(new Rect(w - 282, 24, 255, 22), GetPowerLabel(_match), _bodyStyle);
            GUI.Label(new Rect(w - 282, 46, 255, 22), "[F3] Net Telemetry  |  [T] Flashlight", _bodyStyle);
            if (_showNetcodeTelemetry)
            {
                BandwidthTelemetryReport tel = _match.LatestTelemetry;
                GUI.Label(new Rect(w - 282, 74, 255, 22), GetWireRateLabel(tel), _bodyStyle);
                GUI.Label(new Rect(w - 282, 96, 255, 22), GetPacketsLabel(tel), _bodyStyle);
            }

            // Center Crosshair, 4-Tier Hitmarker, & Pooled Floating +SP Toasts
            float cx = w * 0.5f;
            float cy = h * 0.5f;

            // Top-Center: S031 1-Line Guided Relay Quest Objective Tracker + S032 Exfil Vote / Siege Strip
            DrawObjectiveTracker(cx, _match);
            DrawExfilVoteAndSiegeStrip(cx, _match);

            CoopHitmarkerPresenter presenter = ResolveHitmarkerPresenter();
            if (presenter != null)
                presenter.RenderOverlay(w, h, _centerStyle);

            // Wave Banner & Directional Threat Subtitle
            if (_match.BannerTimer > 0f && !string.IsNullOrEmpty(_match.BannerMessage))
            {
                DrawPanel(new Rect(cx - 320, 110, 640, 42), new Color(0.05f, 0.07f, 0.10f, 0.85f));
                GUI.Label(new Rect(cx - 310, 114, 620, 34), _match.BannerMessage, _centerStyle);
            }

            if (_match.ThreatSubtitleTimer > 0f && !string.IsNullOrEmpty(_match.ThreatSubtitleMessage))
            {
                DrawPanel(new Rect(cx - 240, 158, 480, 32), new Color(0.16f, 0.06f, 0.06f, 0.88f));
                GUI.color = new Color(1.0f, 0.78f, 0.30f);
                GUI.Label(new Rect(cx - 230, 160, 460, 28), _match.ThreatSubtitleMessage, _centerStyle);
                GUI.color = Color.white;
            }

            // Reward Toast (skip duplicate +SP hit toasts when S010 floating SP toasts are active)
            if (_match.RewardToastTimer > 0f && !string.IsNullOrEmpty(_match.RewardToast))
            {
                bool suppressDuplicateSpToast = presenter != null
                    && presenter.ActiveSpToastCount > 0
                    && IsDuplicateSpToast(_match.RewardToast);
                if (!suppressDuplicateSpToast)
                {
                    GUI.color = new Color(0.98f, 0.82f, 0.25f);
                    GUI.Label(new Rect(cx - 220, cy + 28, 440, 26), _match.RewardToast, _centerStyle);
                    GUI.color = Color.white;
                }
            }

            // Interact Prompt (Primary + Parallel [F] Barricade + Hold Progress Bar)
            bool hasPrimary = !string.IsNullOrEmpty(_player.ActivePrompt);
            bool hasParallel = !string.IsNullOrEmpty(_player.ParallelBarricadePrompt);
            bool hasSecondary = !string.IsNullOrEmpty(_player.SecondaryPrompt);
            bool hasTertiary = !string.IsNullOrEmpty(_player.TertiaryPrompt);
            if (hasPrimary || hasParallel || hasSecondary || hasTertiary)
            {
                int lineCount = (hasPrimary ? 1 : 0) + (hasParallel ? 1 : 0) + (hasSecondary ? 1 : 0) + (hasTertiary ? 1 : 0);
                float holdProgress = Mathf.Max(_player.HoldReviveProgress01, _player.HoldRepairProgress01);
                float boxH = 12f + lineCount * 26f + (holdProgress > 0.001f ? 14f : 0f);
                DrawPanel(new Rect(cx - 260, cy + 72, 520, boxH), new Color(0.05f, 0.07f, 0.10f, 0.84f));
                float lineY = cy + 76f;
                if (hasPrimary)
                {
                    GUI.Label(new Rect(cx - 250, lineY, 500, 28), _player.ActivePrompt, _centerStyle);
                    lineY += 28f;
                }
                if (hasParallel)
                {
                    GUI.color = new Color(0.96f, 0.80f, 0.34f);
                    GUI.Label(new Rect(cx - 250, lineY, 500, 26), _player.ParallelBarricadePrompt, _centerStyle);
                    GUI.color = Color.white;
                    lineY += 26f;
                }
                if (hasSecondary)
                {
                    GUI.Label(new Rect(cx - 250, lineY, 500, 26), _player.SecondaryPrompt, _centerStyle);
                    lineY += 26f;
                }
                if (hasTertiary)
                {
                    GUI.Label(new Rect(cx - 250, lineY, 500, 26), _player.TertiaryPrompt, _centerStyle);
                    lineY += 26f;
                }
                if (holdProgress > 0.001f)
                {
                    DrawPanel(new Rect(cx - 120, lineY + 2f, 240, 8), new Color(0.18f, 0.20f, 0.22f, 1f));
                    DrawPanel(new Rect(cx - 120, lineY + 2f, 240f * holdProgress, 8), new Color(0.22f, 0.74f, 0.97f));
                }
            }

            if (ledger.IsDead)
            {
                DrawSpectatorOverlay(cx, h);
            }

            // Bottom-Left: Armor + Health + Bleed/Bandage + Stamina + Perks
            DrawSquadVitalsStrip(h);
            DrawPanel(new Rect(18, h - 160, 316, 142), new Color(0.06f, 0.08f, 0.10f, 0.82f));
            GUI.color = new Color(0.32f, 0.80f, 0.98f);
            GUI.Label(new Rect(30, h - 154, 150, 20), GetArmorLabel(_player.CurrentArmor), _bodyStyle);
            GUI.color = Color.white;

            // 2-Segment Cyan Armor Bar (0-50, 50-100)
            float armorSeg1 = Mathf.Clamp01(_player.CurrentArmor / 50f);
            float armorSeg2 = Mathf.Clamp01((_player.CurrentArmor - 50f) / 50f);
            DrawPanel(new Rect(180, h - 148, 66, 8), new Color(0.16f, 0.19f, 0.22f, 1f));
            DrawPanel(new Rect(180, h - 148, 66f * armorSeg1, 8), new Color(0.22f, 0.74f, 0.97f));
            DrawPanel(new Rect(250, h - 148, 66, 8), new Color(0.16f, 0.19f, 0.22f, 1f));
            DrawPanel(new Rect(250, h - 148, 66f * armorSeg2, 8), new Color(0.22f, 0.74f, 0.97f));

            GUI.color = _player.IsBleeding ? new Color(0.98f, 0.34f, 0.34f) : Color.white;
            GUI.Label(new Rect(30, h - 130, 286, 22), GetHpLabel(ledger, _player), _bodyStyle);
            GUI.color = Color.white;

            float reviveBarPct = Mathf.Max(_player.SelfReviveProgress01, _player.BeingRevivedProgress01);
            float hpPct = ledger.IsDowned ? reviveBarPct : Mathf.Clamp01(_player.CurrentHealth / _player.MaxHealth);
            Color hpColor = ledger.IsDowned
                ? new Color(0.92f, 0.56f, 0.16f)
                : (hpPct < 0.35f ? new Color(0.92f, 0.24f, 0.24f) : new Color(0.24f, 0.78f, 0.44f));
            DrawPanel(new Rect(30, h - 106, 286, 12), new Color(0.18f, 0.20f, 0.22f, 1f));
            DrawPanel(new Rect(30, h - 106, 286f * hpPct, 12), hpColor);

            if (_player.IsBleeding && !ledger.IsDowned)
            {
                string bleedBanner = _player.IsBandaging ? "BANDAGING WOUND..." : "[HOLD H] BANDAGE BLEEDING (1.5s)";
                GUI.color = new Color(0.98f, 0.36f, 0.32f);
                GUI.Label(new Rect(30, h - 92, 286, 18), bleedBanner, _bodyStyle);
                GUI.color = Color.white;
                if (_player.IsBandaging)
                {
                    DrawPanel(new Rect(30, h - 72, 286, 5), new Color(0.22f, 0.14f, 0.14f, 1f));
                    DrawPanel(new Rect(30, h - 72, 286f * _player.BandageProgress01, 5), new Color(0.98f, 0.78f, 0.24f));
                }
            }

            float staminaPct = _player.Stamina != null ? _player.Stamina.NormalizedStamina : 1f;
            bool exhausted = _player.Stamina != null && _player.Stamina.IsExhausted;
            DrawPanel(new Rect(30, h - 62, 186, 8), new Color(0.18f, 0.20f, 0.22f, 1f));
            DrawPanel(new Rect(30, h - 62, 186f * staminaPct, 8), exhausted ? new Color(0.92f, 0.56f, 0.16f) : new Color(0.22f, 0.74f, 0.97f));

            bool lowStamina = _player.Stamina != null && !_player.Stamina.CanQuickMelee;
            if (lowStamina && !_player.IsQuickMeleeSwinging && _player.MeleeCooldownRemaining <= 0f)
                GUI.color = new Color(0.96f, 0.66f, 0.20f);
            GUI.Label(new Rect(224, h - 68, 102, 20), GetMeleeStatusLabel(_player), _bodyStyle);
            GUI.color = Color.white;

            GUI.Label(new Rect(30, h - 42, 286, 22), GetPerksLabel(ledger), _bodyStyle);

            // Active Noise Decoy Countdown Banner (above Bottom-Right panel)
            CoopNoiseDecoyThrowable activeDecoy = _match.SpawnDirector != null
                ? _match.SpawnDirector.GetPrimaryActiveDecoy()
                : null;
            if (activeDecoy != null && !activeDecoy.HasDetonated && activeDecoy.HasLanded)
            {
                DrawPanel(new Rect(w - 348, h - 172, 330, 24), new Color(0.05f, 0.14f, 0.18f, 0.88f));
                GUI.color = new Color(0.133f, 0.827f, 0.933f);
                GUI.Label(new Rect(w - 336, h - 170, 306, 20), GetActiveDecoyLabel(activeDecoy.RemainingSeconds), _bodyStyle);
                GUI.color = Color.white;
            }

            // Bottom-Right: Weapon + Ammo + SP + Salvage + Lethal + Noise Decoy + Self-Revive
            DrawPanel(new Rect(w - 348, h - 166, 330, 148), new Color(0.06f, 0.08f, 0.10f, 0.80f));
            WeaponSlotState slot = _player.Loadout.ActiveSlot;
            if (slot != null)
            {
                GUI.Label(new Rect(w - 336, h - 160, 306, 24), GetWeaponHeaderLabel(_player.Loadout.ActiveSlotIndex, slot), _bodyStyle);
                GUI.Label(new Rect(w - 336, h - 132, 306, 28), GetAmmoLabel(_player, slot), _titleStyle);
            }

            GUI.color = new Color(0.98f, 0.78f, 0.22f);
            GUI.Label(new Rect(w - 336, h - 98, 160, 24), GetSpLabel(ledger.SignalPoints), _bodyStyle);
            GUI.color = new Color(0.45f, 0.82f, 0.96f);
            GUI.Label(new Rect(w - 170, h - 98, 150, 24), GetSalvageLabel(ledger.Salvage), _bodyStyle);
            GUI.color = ledger.LethalCharges > 0 ? new Color(0.96f, 0.56f, 0.22f) : new Color(0.62f, 0.66f, 0.70f);
            GUI.Label(new Rect(w - 336, h - 72, 160, 22), GetLethalLabel(ledger.LethalType, ledger.LethalCharges), _bodyStyle);
            GUI.color = ledger.NoiseDecoyCharges > 0 ? new Color(0.95f, 0.76f, 0.22f) : new Color(0.62f, 0.66f, 0.70f);
            GUI.Label(new Rect(w - 170, h - 72, 160, 22), GetDecoyLabel(ledger.NoiseDecoyCharges), _bodyStyle);
            if (_match.IsSoloMatch)
            {
                GUI.color = ledger.SelfReviveCharges > 0 ? new Color(0.32f, 0.88f, 0.62f) : new Color(0.62f, 0.66f, 0.70f);
                GUI.Label(new Rect(w - 336, h - 46, 306, 22), GetSelfReviveLabel(ledger.SelfReviveCharges), _bodyStyle);
            }
            GUI.color = Color.white;

            DrawActivePowerUpBadges(cx, h);
        }

        private string GetWaveLabel(int wave)
        {
            if (_cachedWave != wave)
            {
                _cachedWave = wave;
                _waveLabel = $"WAVE {wave}";
            }
            return _waveLabel;
        }

        private string GetPhaseLabel(CoopZombieMatchController match)
        {
            MatchPhase phase = match.Phase;
            if (phase == MatchPhase.Intermission)
            {
                int tenths = Mathf.Max(0, Mathf.CeilToInt(match.IntermissionRemainingSeconds * 10f));
                if (_cachedPhase != phase || _cachedIntermissionTenths != tenths)
                {
                    _cachedPhase = phase;
                    _cachedIntermissionTenths = tenths;
                    _phaseLabel = $"NEXT WAVE: {tenths / 10}.{tenths % 10}s  [G]";
                }
                return _phaseLabel;
            }

            int remaining = match.ZombiesRemaining;
            if (_cachedPhase != phase || _cachedZombiesRemaining != remaining)
            {
                _cachedPhase = phase;
                _cachedZombiesRemaining = remaining;
                _phaseLabel = $"REMAINING: {remaining}  ({phase})";
            }
            return _phaseLabel;
        }

        private string GetPowerLabel(CoopZombieMatchController match)
        {
            bool powerOnline = match.PowerGridOnline;
            int mode = match.Transport != null ? (int)match.Transport.Mode : -1;
            if (!_hasCachedPower || _cachedPowerOnline != powerOnline || _cachedTransportMode != mode)
            {
                _hasCachedPower = true;
                _cachedPowerOnline = powerOnline;
                _cachedTransportMode = mode;
                string powerText = powerOnline ? "POWER: ONLINE" : "POWER: OFFLINE";
                _powerLabel = match.Transport != null
                    ? $"{powerText}   |   {match.Transport.Mode}"
                    : powerText;
            }
            return _powerLabel;
        }

        private string GetWireRateLabel(BandwidthTelemetryReport tel)
        {
            int hundredths = Mathf.RoundToInt((float)(tel.KilobytesPerSecond * 100.0));
            if (_cachedWireRateHundredths != hundredths)
            {
                _cachedWireRateHundredths = hundredths;
                _wireRateLabel = $"Wire Rate: {tel.KilobytesPerSecond.ToString("F2", CultureInfo.InvariantCulture)} KB/s (<=80)";
            }
            return _wireRateLabel;
        }

        private string GetPacketsLabel(BandwidthTelemetryReport tel)
        {
            if (_cachedPacketsSent != tel.TotalPacketsSent || _cachedPacketsDropped != tel.TotalPacketsDropped)
            {
                _cachedPacketsSent = tel.TotalPacketsSent;
                _cachedPacketsDropped = tel.TotalPacketsDropped;
                _packetsLabel = $"Packets: {tel.TotalPacketsSent} | Drop: {tel.TotalPacketsDropped}";
            }
            return _packetsLabel;
        }

        private string GetHpLabel(PlayerMatchLedger ledger, CoopPlayerController player)
        {
            if (ledger.IsDead)
            {
                if (!_cachedDowned || _cachedBleedoutTenths != -1)
                {
                    _cachedDowned = true;
                    _cachedBleedoutTenths = -1;
                    _hpLabel = "DEAD — SPECTATING (RESPAWN NEXT WAVE)";
                }
                return _hpLabel;
            }

            bool downed = ledger.IsDowned;
            if (downed)
            {
                int bleedTenths = Mathf.Max(0, Mathf.CeilToInt((BalanceCatalog.DownedBleedoutSeconds - ledger.DownedElapsedSeconds) * 10f));
                bool beingRevived = player.IsReviveInProgress || player.IsBeingRevivedByTeammate;
                if (!_cachedDowned || _cachedBleedoutTenths != bleedTenths || _cachedBeingRevived != beingRevived)
                {
                    _cachedDowned = true;
                    _cachedBleedoutTenths = bleedTenths;
                    _cachedBeingRevived = beingRevived;
                    string tag = beingRevived
                        ? " [PAUSED]"
                        : (ledger.IsInDownedGraceWindow ? " [GRACE]" : " [PERK DECAY]");
                    _hpLabel = $"DOWNED {bleedTenths / 10}.{bleedTenths % 10}s{tag}";
                }
                return _hpLabel;
            }

            int hpCeil = Mathf.CeilToInt(player.CurrentHealth);
            int maxHpCeil = Mathf.CeilToInt(player.MaxHealth);
            bool bleeding = player.IsBleeding;
            if (_cachedDowned || _cachedBleeding != bleeding || _cachedHpCeil != hpCeil || _cachedMaxHpCeil != maxHpCeil)
            {
                _cachedDowned = false;
                _cachedBeingRevived = false;
                _cachedBleeding = bleeding;
                _cachedHpCeil = hpCeil;
                _cachedMaxHpCeil = maxHpCeil;
                _hpLabel = bleeding
                    ? $"HP  {hpCeil} / {maxHpCeil}  [BLEEDING]"
                    : $"HP  {hpCeil} / {maxHpCeil}";
            }
            return _hpLabel;
        }

        private void DrawSpectatorOverlay(float cx, float h)
        {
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
                    _spectatorHeaderLabel = "SPECTATING — FREE ORBIT (RESPAWN NEXT INTERMISSION)";
                }
                else
                {
                    string stateTag = targetDowned ? "DOWNED" : $"{hpCeil} HP";
                    _spectatorHeaderLabel = $"SPECTATING P{targetSlot} ({stateTag}) — FOLLOW";
                }
            }

            DrawPanel(new Rect(cx - 260, h - 104, 520, 62), new Color(0.05f, 0.08f, 0.12f, 0.88f));
            GUI.color = new Color(0.32f, 0.82f, 0.98f);
            GUI.Label(new Rect(cx - 248, h - 98, 496, 24), _spectatorHeaderLabel, _centerStyle);
            GUI.color = new Color(0.82f, 0.86f, 0.90f);
            GUI.Label(new Rect(cx - 248, h - 72, 496, 22), "[LMB / RMB] Cycle Teammate   |   [SPACE] Toggle Orbit / Follow", _centerStyle);
            GUI.color = Color.white;
        }

        private void DrawSquadVitalsStrip(float h)
        {
            CoopReviveNetworkController reviveNet = _match != null ? _match.ReviveNetworkController : null;
            if (reviveNet == null)
                return;

            int count = reviveNet.GetAllSlotStates(_squadSlotScratch);
            if (count <= 1)
                return;

            int localSlot = _match.LocalPlayerId.Slot;
            int rowIndex = 0;
            for (int i = 0; i < count; i++)
            {
                ref readonly CoopPlayerVitalReplicatedSlot s = ref _squadSlotScratch[i];
                if (!s.IsRegistered || s.PlayerSlot == localSlot)
                    continue;

                float y = h - 196f - (rowIndex * 28f);
                DrawPanel(new Rect(18, y, 316, 24), new Color(0.06f, 0.08f, 0.10f, 0.78f));

                string label = GetSquadRowLabel(rowIndex, in s);
                if (s.IsDowned)
                    GUI.color = s.IsBeingRevived ? new Color(0.28f, 0.88f, 0.62f) : new Color(0.98f, 0.36f, 0.24f);
                else if (s.IsDeadSpectator)
                    GUI.color = new Color(0.58f, 0.62f, 0.68f);
                else
                    GUI.color = Color.white;

                GUI.Label(new Rect(26, y + 2f, 220, 20), label, _bodyStyle);

                float pct = s.IsDowned
                    ? Mathf.Clamp01(s.DownedRemainingSeconds / BalanceCatalog.DownedBleedoutSeconds)
                    : (s.IsDeadSpectator ? 0f : Mathf.Clamp01((float)s.HealthByte / Mathf.Max(1, (int)s.MaxHealthByte)));
                Color barColor = s.IsDowned
                    ? new Color(0.94f, 0.44f, 0.18f)
                    : new Color(0.24f, 0.78f, 0.44f);
                DrawPanel(new Rect(250, y + 8f, 74, 8), new Color(0.16f, 0.19f, 0.22f, 1f));
                DrawPanel(new Rect(250, y + 8f, 74f * pct, 8), barColor);

                GUI.color = Color.white;
                rowIndex++;
            }
        }

        private string GetSquadRowLabel(int rowIndex, in CoopPlayerVitalReplicatedSlot slotState)
        {
            if (rowIndex < 0 || rowIndex >= _cachedSquadSlots.Length)
                return string.Empty;

            if (!_cachedSquadSlots[rowIndex].Equals(slotState) || string.IsNullOrEmpty(_cachedSquadRowLabels[rowIndex]))
            {
                _cachedSquadSlots[rowIndex] = slotState;
                _scratchSb.Clear();
                _scratchSb.Append('P').Append((int)slotState.PlayerSlot).Append("  ");
                if (slotState.IsDeadSpectator)
                {
                    _scratchSb.Append("SPECTATOR");
                }
                else if (slotState.IsDowned)
                {
                    int sec = Mathf.CeilToInt(slotState.DownedRemainingSeconds);
                    _scratchSb.Append(slotState.IsBeingRevived ? "REVIVING " : "DOWNED ").Append(sec).Append('s');
                }
                else
                {
                    _scratchSb.Append((int)slotState.HealthByte).Append('/').Append((int)slotState.MaxHealthByte).Append(" HP");
                }
                _cachedSquadRowLabels[rowIndex] = _scratchSb.ToString();
            }

            return _cachedSquadRowLabels[rowIndex];
        }

        private string GetPerksLabel(PlayerMatchLedger ledger)
        {
            int count = ledger.ActivePerks.Count;
            int hash = 17;
            for (int i = 0; i < count; i++)
                hash = unchecked(hash * 31 + (int)ledger.ActivePerks[i]);

            if (_cachedPerksCount != count || _cachedPerksHash != hash)
            {
                _cachedPerksCount = count;
                _cachedPerksHash = hash;
                if (count == 0)
                {
                    _perksLabel = "PERKS: None";
                }
                else
                {
                    _scratchSb.Clear();
                    _scratchSb.Append("PERKS: ");
                    for (int i = 0; i < count; i++)
                    {
                        if (i > 0) _scratchSb.Append(" | ");
                        _scratchSb.Append(ledger.ActivePerks[i]);
                    }
                    _perksLabel = _scratchSb.ToString();
                }
            }
            return _perksLabel;
        }

        private string GetWeaponHeaderLabel(int slotIndex, WeaponSlotState slot)
        {
            string weaponIdValue = slot.Spec.Id.Value;
            if (_cachedSlotIndex != slotIndex ||
                !string.Equals(_cachedWeaponIdValue, weaponIdValue, System.StringComparison.Ordinal) ||
                _cachedOverclockTier != slot.OverclockTier ||
                _cachedAmmoMod != slot.AmmoMod)
            {
                _cachedSlotIndex = slotIndex;
                _cachedWeaponIdValue = weaponIdValue;
                _cachedOverclockTier = slot.OverclockTier;
                _cachedAmmoMod = slot.AmmoMod;
                string ocTag = slot.OverclockTier > OverclockTier.Tier0 ? $" [{slot.OverclockTier}]" : string.Empty;
                string modTag = slot.AmmoMod != AmmoModType.None ? $" ({slot.AmmoMod})" : string.Empty;
                _weaponHeaderLabel = $"[{slotIndex + 1}/2] {slot.Spec.DisplayName}{ocTag}{modTag}";
            }
            return _weaponHeaderLabel;
        }

        private string GetAmmoLabel(CoopPlayerController player, WeaponSlotState slot)
        {
            bool reloading = player.IsReloading;
            if (reloading)
            {
                int pct = Mathf.RoundToInt(player.ReloadProgress01 * 100f);
                if (!_hasCachedAmmo || !_cachedWasReloading || _cachedReloadPct != pct)
                {
                    _hasCachedAmmo = true;
                    _cachedWasReloading = true;
                    _cachedReloadPct = pct;
                    _ammoLabel = $"RELOADING... {pct}%";
                }
                return _ammoLabel;
            }

            int mag = slot.AmmoInMag;
            int res = slot.ReserveAmmo;
            if (!_hasCachedAmmo || _cachedWasReloading || _cachedAmmoInMag != mag || _cachedReserveAmmo != res)
            {
                _hasCachedAmmo = true;
                _cachedWasReloading = false;
                _cachedAmmoInMag = mag;
                _cachedReserveAmmo = res;
                _ammoLabel = $"AMMO  {mag} / {res}";
            }
            return _ammoLabel;
        }

        private string GetSpLabel(int sp)
        {
            if (_cachedSp != sp)
            {
                _cachedSp = sp;
                _spLabel = $"SP: {sp}";
            }
            return _spLabel;
        }

        private string GetSalvageLabel(int salvage)
        {
            if (_cachedSalvage != salvage)
            {
                _cachedSalvage = salvage;
                _salvageLabel = $"SALVAGE: {salvage}";
            }
            return _salvageLabel;
        }

        private static string GetDecoyLabel(int charges)
        {
            int clamped = charges < 0 ? 0 : (charges >= DecoyLabels.Length ? DecoyLabels.Length - 1 : charges);
            return DecoyLabels[clamped];
        }

        private string GetArmorLabel(float armorPoints)
        {
            int ceil = Mathf.CeilToInt(armorPoints);
            if (_cachedArmorCeil != ceil)
            {
                _cachedArmorCeil = ceil;
                _armorLabel = $"AP  {ceil} / 100";
            }
            return _armorLabel;
        }

        private string GetLethalLabel(LethalEquipmentType type, int charges)
        {
            int clamped = Mathf.Clamp(charges, 0, BalanceCatalog.LethalMaxCharges);
            if (_cachedLethalType != type || _cachedLethalCharges != clamped)
            {
                _cachedLethalType = type;
                _cachedLethalCharges = clamped;
                string tag = type == LethalEquipmentType.Molotov ? "MOLOTOV" : "FRAG";
                _lethalLabel = $"{tag} [3]: {clamped}/2";
            }
            return _lethalLabel;
        }

        private string GetSelfReviveLabel(int charges)
        {
            int clamped = Mathf.Clamp(charges, 0, BalanceCatalog.SoloSelfReviveMaxChargesPerMatch);
            if (_cachedSelfReviveCharges != clamped)
            {
                _cachedSelfReviveCharges = clamped;
                _selfReviveLabel = $"SELF-REVIVE: {clamped}/3";
            }
            return _selfReviveLabel;
        }

        private string GetActiveDecoyLabel(float remainingSeconds)
        {
            int tenths = Mathf.Max(0, Mathf.CeilToInt(remainingSeconds * 10f));
            if (tenths < ActiveDecoyLabels.Length)
            {
                _cachedActiveDecoyTenths = tenths;
                return ActiveDecoyLabels[tenths];
            }

            if (_cachedActiveDecoyTenths != tenths)
            {
                _cachedActiveDecoyTenths = tenths;
                _activeDecoyLabel = $"DECOY ACTIVE: {tenths / 10}.{tenths % 10}s";
            }
            return _activeDecoyLabel;
        }

        private static string[] BuildActiveDecoyLabelCache()
        {
            var labels = new string[61];
            for (int tenths = 0; tenths < labels.Length; tenths++)
                labels[tenths] = $"DECOY ACTIVE: {tenths / 10}.{tenths % 10}s";
            return labels;
        }

        private static string[] BuildPowerUpCountdownCache(string prefix)
        {
            var labels = new string[301];
            for (int tenths = 0; tenths < labels.Length; tenths++)
                labels[tenths] = $"{prefix}  {tenths / 10}.{tenths % 10}s";
            return labels;
        }

        private static string GetPowerUpBadgeLabel(PowerUpType type, float remainingSeconds)
        {
            int tenths = Mathf.Clamp(Mathf.CeilToInt(remainingSeconds * 10f), 0, 300);
            switch (type)
            {
                case PowerUpType.DoubleSignal: return DoubleSignalCountdownLabels[tenths];
                case PowerUpType.InstaDismember: return InstaDismemberCountdownLabels[tenths];
                case PowerUpType.PowerSurge: return PowerSurgeCountdownLabels[tenths];
                default: return string.Empty;
            }
        }

        private void DrawActivePowerUpBadges(float centerX, float screenHeight)
        {
            CoopPowerUpManager mgr = _match != null ? _match.PowerUpManager : null;
            if (mgr == null)
                return;

            int activeCount = 0;
            for (int i = 0; i < TimedPowerUpOrder.Length; i++)
            {
                if (mgr.GetRemainingSeconds(TimedPowerUpOrder[i]) > 0f)
                    activeCount++;
            }

            if (activeCount == 0)
                return;

            const float badgeWidth = 196f;
            const float badgeHeight = 36f;
            const float badgeGap = 10f;
            float totalWidth = activeCount * badgeWidth + (activeCount - 1) * badgeGap;
            float x = centerX - totalWidth * 0.5f;
            float y = screenHeight - 64f;

            for (int i = 0; i < TimedPowerUpOrder.Length; i++)
            {
                PowerUpType type = TimedPowerUpOrder[i];
                float remaining = mgr.GetRemainingSeconds(type);
                if (remaining <= 0f)
                    continue;

                bool blinking = mgr.IsHudBlinking(type);
                bool blinkOn = !blinking || Mathf.Repeat(Time.time * 5f, 1f) > 0.35f;
                if (blinkOn)
                {
                    Color accent = CoopPolygonThemeCatalog.GetPowerUpColor(type);
                    float maxDuration = Mathf.Max(0.1f, CoopActivePowerUpState.GetDefaultDurationSeconds(type));
                    float fill01 = Mathf.Clamp01(remaining / maxDuration);

                    DrawPanel(new Rect(x, y, badgeWidth, badgeHeight), new Color(0.05f, 0.07f, 0.10f, 0.86f));
                    DrawPanel(new Rect(x, y, badgeWidth * fill01, 4f), accent);
                    GUI.color = accent;
                    GUI.Label(new Rect(x + 4f, y + 6f, badgeWidth - 8f, badgeHeight - 8f), GetPowerUpBadgeLabel(type, remaining), _centerStyle);
                    GUI.color = Color.white;
                }

                x += badgeWidth + badgeGap;
            }
        }

        private static string GetMeleeStatusLabel(CoopPlayerController player)
        {
            if (player.IsQuickMeleeSwinging)
                return MeleeSwingingLabel;

            float cooldown = player.MeleeCooldownRemaining;
            if (cooldown > 0f)
            {
                int idx = Mathf.Clamp(Mathf.CeilToInt(cooldown * 20f) - 1, 0, CooldownLabels.Length - 1);
                return CooldownLabels[idx];
            }

            if (player.Stamina != null && !player.Stamina.CanQuickMelee)
                return MeleeLowStaminaLabel;

            return MeleeReadyLabel;
        }

        private static bool IsDuplicateSpToast(string rewardToast)
        {
            return !string.IsNullOrEmpty(rewardToast) && rewardToast[0] == '+';
        }

        private void DrawPanel(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, _solidTex);
            GUI.color = Color.white;
        }

        private void RefreshHostDropModalCache(in CoopHostDropModalData modal)
        {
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

            _scratchSb.Clear();
            _scratchSb.Append("SAVED: +");
            _scratchSb.Append(modal.SavedXpDelta.ToString(CultureInfo.InvariantCulture));
            _scratchSb.Append(" XP   |   ");
            _scratchSb.Append(modal.SavedKillsDelta.ToString(CultureInfo.InvariantCulture));
            _scratchSb.Append(" KILLS   |   ");
            _scratchSb.Append(modal.SavedHeadshotsDelta.ToString(CultureInfo.InvariantCulture));
            _scratchSb.Append(" HEADSHOTS");
            _hostDropSummaryLine1 = _scratchSb.ToString();

            _scratchSb.Clear();
            _scratchSb.Append("ACCOUNT LEVEL ");
            _scratchSb.Append(modal.AccountLevel.ToString(CultureInfo.InvariantCulture));
            _scratchSb.Append("   |   TOTAL ACCOUNT XP: ");
            _scratchSb.Append(modal.TotalAccountXp.ToString(CultureInfo.InvariantCulture));
            _hostDropSummaryLine2 = _scratchSb.ToString();
        }

        private void DrawHostDropModal(float w, float h)
        {
            CoopHostDropModalData modal = CoopSessionResilienceController.ActiveHostDropModal;
            RefreshHostDropModalCache(in modal);

            const float modalW = 620f;
            const float modalH = 264f;
            float x = (w - modalW) * 0.5f;
            float y = (h - modalH) * 0.5f;

            if (Event.current.type == EventType.Repaint)
            {
                DrawPanel(new Rect(0f, 0f, w, h), new Color(0.02f, 0.03f, 0.05f, 0.72f));
                DrawPanel(new Rect(x, y, modalW, modalH), new Color(0.05f, 0.07f, 0.10f, 0.96f));
                DrawPanel(new Rect(x, y, modalW, 5f), new Color(0.95f, 0.62f, 0.18f, 1f));

                GUI.color = new Color(0.98f, 0.78f, 0.28f);
                GUI.Label(new Rect(x + 20f, y + 22f, modalW - 40f, 32f), modal.Title, _centerStyle);

                GUI.color = new Color(0.90f, 0.94f, 0.98f);
                GUI.Label(new Rect(x + 20f, y + 62f, modalW - 40f, 44f), modal.Message, _centerStyle);

                GUI.color = new Color(0.32f, 0.88f, 0.62f);
                GUI.Label(new Rect(x + 20f, y + 118f, modalW - 40f, 26f), _hostDropSummaryLine1, _centerStyle);

                GUI.color = new Color(0.55f, 0.84f, 0.98f);
                GUI.Label(new Rect(x + 20f, y + 148f, modalW - 40f, 26f), _hostDropSummaryLine2, _centerStyle);
                GUI.color = Color.white;
            }

            var btnRect = new Rect(x + (modalW - 280f) * 0.5f, y + modalH - 64f, 280f, 38f);
            if (GUI.Button(btnRect, HostDropReturnButtonLabel))
                CoopSessionResilienceController.DismissActiveHostDropModal();
        }

        private void DrawObjectiveTracker(float cx, CoopZombieMatchController match)
        {
            string label = RefreshObjectiveLabel(match, out Color textColor);
            if (string.IsNullOrEmpty(label))
                return;

            DrawPanel(new Rect(cx - 285f, 18f, 570f, 34f), new Color(0.05f, 0.07f, 0.10f, 0.82f));
            GUI.color = textColor;
            GUI.Label(new Rect(cx - 275f, 21f, 550f, 28f), label, _centerStyle);
            GUI.color = Color.white;
        }

        private void DrawExfilVoteAndSiegeStrip(float cx, CoopZombieMatchController match)
        {
            if (match == null)
                return;

            CoopExfilSiegeController siege = match.ExfilSiegeController ?? CoopExfilSiegeController.ActiveController;
            if (siege == null)
                return;

            if (siege.IsVoteActive)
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

                    _scratchSb.Clear();
                    _scratchSb.Append("EXFIL VOTE (");
                    _scratchSb.Append(voteSec);
                    _scratchSb.Append("s) — YES: ");
                    _scratchSb.Append(yes);
                    _scratchSb.Append(" / NO: ");
                    _scratchSb.Append(no);
                    if (!localVoted)
                        _scratchSb.Append("   |   [F1/Y] ACCEPT   [F2/N] DECLINE");
                    else
                        _scratchSb.Append("   |   VOTE RECORDED");
                    _exfilVoteStripLabel = _scratchSb.ToString();
                }

                DrawPanel(new Rect(cx - 310f, 56f, 620f, 34f), new Color(0.05f, 0.14f, 0.10f, 0.90f));
                GUI.color = ObjectiveGreenColor;
                GUI.Label(new Rect(cx - 300f, 59f, 600f, 28f), _exfilVoteStripLabel, _centerStyle);
                GUI.color = Color.white;
                return;
            }

            if (match.Phase == MatchPhase.ExfilSiege)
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
                    if (isOvertime)
                        _cachedHudOvertimeSec = sec;
                    else
                        _cachedHudSiegeSec = sec;

                    _scratchSb.Clear();
                    if (isOvertime)
                    {
                        _scratchSb.Append("OVERTIME — ");
                        _scratchSb.Append(sec);
                        _scratchSb.Append("s   |   CLEAR EXFIL PAD: ");
                        _scratchSb.Append(padZombies);
                        _scratchSb.Append(" LEFT");
                    }
                    else
                    {
                        int mins = sec / 60;
                        int remSec = sec % 60;
                        _scratchSb.Append("EXFIL SIEGE — ");
                        if (mins < 10) _scratchSb.Append('0');
                        _scratchSb.Append(mins);
                        _scratchSb.Append(':');
                        if (remSec < 10) _scratchSb.Append('0');
                        _scratchSb.Append(remSec);
                        _scratchSb.Append("   |   PAD ZOMBIES: ");
                        _scratchSb.Append(padZombies);
                    }
                    _exfilSiegeStripLabel = _scratchSb.ToString();
                }

                Color bg = isOvertime ? new Color(0.28f, 0.10f, 0.06f, 0.90f) : new Color(0.05f, 0.14f, 0.10f, 0.88f);
                DrawPanel(new Rect(cx - 260f, 56f, 520f, 34f), bg);
                GUI.color = isOvertime ? ObjectiveAmberColor : ObjectiveGreenColor;
                GUI.Label(new Rect(cx - 250f, 59f, 500f, 28f), _exfilSiegeStripLabel, _centerStyle);
                GUI.color = Color.white;
            }
        }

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
                _scratchSb.Append(BalanceCatalog.GeneratorActivationCostSp);
                _scratchSb.Append(" SP)");
            }
            else if (aligned < BalanceCatalog.RelayNodeCount)
            {
                _scratchSb.Append("OBJECTIVE: Align Relay Nodes (");
                _scratchSb.Append(aligned);
                _scratchSb.Append('/');
                _scratchSb.Append(BalanceCatalog.RelayNodeCount);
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
                        _scratchSb.Append(progressPct);
                        _scratchSb.Append("%]");
                    }
                }
            }
            else if (wave < BalanceCatalog.ExfilMinWave)
            {
                _scratchSb.Append("OBJECTIVE: Survive to Wave ");
                _scratchSb.Append(BalanceCatalog.ExfilMinWave);
                _scratchSb.Append(" for Exfil (Current: Wave ");
                _scratchSb.Append(wave);
                _scratchSb.Append(')');
            }
            else if (endlessActive)
            {
                _scratchSb.Append("OBJECTIVE: Endless Mode — Survive or Re-Trigger Exfil Radio (Wave ");
                _scratchSb.Append(wave);
                _scratchSb.Append(')');
            }
            else
            {
                _scratchSb.Append("OBJECTIVE: Exfil Ready — Activate Exfil Radio");
            }

            _objectiveLabel = _scratchSb.ToString();
            return _objectiveLabel;
        }
    }
}
