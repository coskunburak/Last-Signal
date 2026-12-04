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

        private CoopZombieMatchController _subscribedMatch;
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
        private int _cachedBleedoutTenths = int.MinValue;
        private int _cachedHpCeil = int.MinValue;
        private int _cachedMaxHpCeil = int.MinValue;
        private string _hpLabel = "HP  100 / 100";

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

            if (_subscribedMatch == null)
                EnsureMatchSubscription();
        }

        private void ResolveReferences()
        {
            if (_match == null) _match = CoopZombieMatchController.Instance ?? FindAnyObjectByType<CoopZombieMatchController>();
            if (_player == null) _player = FindAnyObjectByType<CoopPlayerController>();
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
                _match = CoopZombieMatchController.Instance ?? FindAnyObjectByType<CoopZombieMatchController>();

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
            if (_match == null) _match = CoopZombieMatchController.Instance;
            if (_player == null) _player = FindAnyObjectByType<CoopPlayerController>();
            if (_match == null || _player == null || _player.Loadout == null) return;

            EnsureMatchSubscription();
            EnsureStyles();
            PlayerMatchLedger ledger = _match.GetLocalLedger();
            float w = Screen.width;
            float h = Screen.height;

            // Top-Left: Wave + Remaining + Phase
            DrawPanel(new Rect(18, 18, 255, 82), new Color(0.06f, 0.08f, 0.10f, 0.78f));
            GUI.Label(new Rect(30, 24, 230, 30), GetWaveLabel(_match.CurrentWave), _titleStyle);
            GUI.Label(new Rect(30, 58, 235, 24), GetPhaseLabel(_match), _bodyStyle);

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
            CoopHitmarkerPresenter presenter = ResolveHitmarkerPresenter();
            if (presenter != null)
                presenter.RenderOverlay(w, h, _centerStyle);

            // Wave Banner
            if (_match.BannerTimer > 0f && !string.IsNullOrEmpty(_match.BannerMessage))
            {
                DrawPanel(new Rect(cx - 320, 110, 640, 42), new Color(0.05f, 0.07f, 0.10f, 0.85f));
                GUI.Label(new Rect(cx - 310, 114, 620, 34), _match.BannerMessage, _centerStyle);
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

            // Interact Prompt
            if (!string.IsNullOrEmpty(_player.ActivePrompt))
            {
                float boxH = string.IsNullOrEmpty(_player.SecondaryPrompt) ? 38f : 64f;
                DrawPanel(new Rect(cx - 260, cy + 72, 520, boxH), new Color(0.05f, 0.07f, 0.10f, 0.84f));
                GUI.Label(new Rect(cx - 250, cy + 76, 500, 28), _player.ActivePrompt, _centerStyle);
                if (!string.IsNullOrEmpty(_player.SecondaryPrompt))
                    GUI.Label(new Rect(cx - 250, cy + 104, 500, 26), _player.SecondaryPrompt, _centerStyle);
            }

            // Bottom-Left: Health + Stamina + Perks
            DrawPanel(new Rect(18, h - 126, 300, 108), new Color(0.06f, 0.08f, 0.10f, 0.80f));
            GUI.Label(new Rect(30, h - 120, 276, 22), GetHpLabel(ledger, _player), _bodyStyle);

            float hpPct = ledger.IsDowned ? _player.SelfReviveProgress01 : Mathf.Clamp01(_player.CurrentHealth / _player.MaxHealth);
            DrawPanel(new Rect(30, h - 96, 276, 12), new Color(0.18f, 0.20f, 0.22f, 1f));
            DrawPanel(new Rect(30, h - 96, 276f * hpPct, 12), ledger.IsDowned ? new Color(0.92f, 0.56f, 0.16f) : new Color(0.24f, 0.78f, 0.44f));

            float staminaPct = _player.Stamina != null ? _player.Stamina.NormalizedStamina : 1f;
            bool exhausted = _player.Stamina != null && _player.Stamina.IsExhausted;
            DrawPanel(new Rect(30, h - 78, 178, 8), new Color(0.18f, 0.20f, 0.22f, 1f));
            DrawPanel(new Rect(30, h - 78, 178f * staminaPct, 8), exhausted ? new Color(0.92f, 0.56f, 0.16f) : new Color(0.22f, 0.74f, 0.97f));

            bool lowStamina = _player.Stamina != null && !_player.Stamina.CanQuickMelee;
            if (lowStamina && !_player.IsQuickMeleeSwinging && _player.MeleeCooldownRemaining <= 0f)
                GUI.color = new Color(0.96f, 0.66f, 0.20f);
            GUI.Label(new Rect(216, h - 84, 102, 20), GetMeleeStatusLabel(_player), _bodyStyle);
            GUI.color = Color.white;

            GUI.Label(new Rect(30, h - 54, 276, 22), GetPerksLabel(ledger), _bodyStyle);

            // Bottom-Right: Weapon + Ammo + SP + Salvage
            DrawPanel(new Rect(w - 348, h - 118, 330, 100), new Color(0.06f, 0.08f, 0.10f, 0.80f));
            WeaponSlotState slot = _player.Loadout.ActiveSlot;
            if (slot != null)
            {
                GUI.Label(new Rect(w - 336, h - 112, 306, 24), GetWeaponHeaderLabel(_player.Loadout.ActiveSlotIndex, slot), _bodyStyle);
                GUI.Label(new Rect(w - 336, h - 84, 306, 28), GetAmmoLabel(_player, slot), _titleStyle);
            }

            GUI.color = new Color(0.98f, 0.78f, 0.22f);
            GUI.Label(new Rect(w - 336, h - 50, 160, 24), GetSpLabel(ledger.SignalPoints), _bodyStyle);
            GUI.color = new Color(0.45f, 0.82f, 0.96f);
            GUI.Label(new Rect(w - 170, h - 50, 150, 24), GetSalvageLabel(ledger.Salvage), _bodyStyle);
            GUI.color = Color.white;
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
                _wireRateLabel = $"Wire Rate: {tel.KilobytesPerSecond:F2} KB/s (<=80)";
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
            bool downed = ledger.IsDowned;
            if (downed)
            {
                int bleedTenths = Mathf.Max(0, Mathf.CeilToInt((BalanceCatalog.DownedBleedoutSeconds - ledger.DownedElapsedSeconds) * 10f));
                if (!_cachedDowned || _cachedBleedoutTenths != bleedTenths)
                {
                    _cachedDowned = true;
                    _cachedBleedoutTenths = bleedTenths;
                    _hpLabel = $"DOWNED! BLEEDOUT: {bleedTenths / 10}.{bleedTenths % 10}s";
                }
                return _hpLabel;
            }

            int hpCeil = Mathf.CeilToInt(player.CurrentHealth);
            int maxHpCeil = Mathf.CeilToInt(player.MaxHealth);
            if (_cachedDowned || _cachedHpCeil != hpCeil || _cachedMaxHpCeil != maxHpCeil)
            {
                _cachedDowned = false;
                _cachedHpCeil = hpCeil;
                _cachedMaxHpCeil = maxHpCeil;
                _hpLabel = $"HP  {hpCeil} / {maxHpCeil}";
            }
            return _hpLabel;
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
    }
}
