using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Signal Overclock Bench interactive overlay (S017 WP-04).
    /// Supports Tier I-III Overclock, 4 Signal Ammo Mods, Armor Plates (50 Salvage),
    /// Frag/Molotov (50 Salvage), Noise Decoy (75 Salvage), and Solo Self-Revive (150 Salvage).
    /// Auto-closes cleanly on [Esc], distance &gt; 3.0 m, Downed, or MatchEnd with zero input trap
    /// and 0 B/frame steady-state GC when closed or open.
    /// </summary>
    public sealed class CoopOverclockUiOverlay : MonoBehaviour
    {
        private CoopZombieMatchController _match;
        private CoopPlayerController _player;
        private CoopOverclockBench _activeBench;
        private Collider _activeBenchCollider;

        private GUIStyle _titleStyle;
        private GUIStyle _rowStyle;
        private GUIStyle _hintStyle;
        private Texture2D _solidTex;

        private string _cachedWeaponHeader = string.Empty;
        private string _cachedWeaponId = string.Empty;
        private OverclockTier _cachedTier = (OverclockTier)(-1);
        private AmmoModType _cachedMod = (AmmoModType)(-1);

        private string _cachedBalanceHeader = string.Empty;
        private int _cachedSp = int.MinValue;
        private int _cachedSalvage = int.MinValue;

        private string _cachedOverclockRow = string.Empty;
        private OverclockTier _cachedOcRowTier = (OverclockTier)(-1);

        private string _cachedArmorRow = "  [6] Full Armor Plates (100 AP)        50 Salvage";
        private int _cachedArmorCeil = int.MinValue;

        private string _cachedSelfReviveRow = "  [7] Solo Self-Revive Charge          150 Salvage  [1/3]";
        private int _cachedSelfReviveCount = int.MinValue;
        private int _cachedSelfReviveTotal = int.MinValue;
        private int _cachedSoloMode = -1;

        private string _cachedDecoyRow = "  [0] Noise Decoy (2x)                  75 Salvage  [0/2]";
        private int _cachedDecoyCharges = int.MinValue;

        public bool IsOpen { get; private set; }
        public int LastClosedFrame { get; private set; } = -1;
        public CoopOverclockBench ActiveBench => _activeBench;
        public string StatusBanner { get; private set; } = string.Empty;

        public void Configure(CoopZombieMatchController match, CoopPlayerController player)
        {
            _match = match;
            _player = player;
        }

        public bool Open(CoopOverclockBench bench, CoopZombieMatchController match, CoopPlayerController player)
        {
            _match = match ?? _match;
            _player = player ?? _player;
            if (_match == null || !_match.PowerGridOnline || _player == null)
                return false;

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            if (ledger != null && (ledger.IsDowned || ledger.IsDead))
                return false;

            _activeBench = bench;
            _activeBenchCollider = bench != null ? bench.GetComponentInChildren<Collider>() : null;
            IsOpen = true;
            StatusBanner = string.Empty;
            _player.SetCursorLock(false);
            return true;
        }

        public void Close(bool restoreCursorLock = true)
        {
            if (!IsOpen)
                return;

            IsOpen = false;
            LastClosedFrame = Time.frameCount;
            _activeBench = null;
            _activeBenchCollider = null;
            if (restoreCursorLock && _player != null && _match != null &&
                _match.Phase != MatchPhase.SquadWipe && _match.Phase != MatchPhase.VictoryExfil)
            {
                _player.SetCursorLock(true);
            }
        }

        public bool TryUpgradeOverclock()
        {
            return _match != null && _player != null && _match.TryOverclockWeapon(_player);
        }

        public bool TryInstallAmmoMod(AmmoModType mod)
        {
            return _match != null && _player != null && _match.TryPurchaseAmmoMod(_player, mod);
        }

        public bool TryBuyArmorPlates()
        {
            return _match != null && _player != null && _match.TryBuyArmorPlates(_player);
        }

        public bool TryCraftLethal(LethalEquipmentType lethalType)
        {
            return _match != null && _player != null && _match.TryCraftLethalEquipment(_player, lethalType);
        }

        public bool TryCraftNoiseDecoy()
        {
            return _match != null && _player != null && _match.TryCraftNoiseDecoy(_player);
        }

        public bool TryBuySoloSelfRevive()
        {
            return _match != null && _player != null && _match.TryBuySoloSelfRevive(_player);
        }

        private void Update()
        {
            if (!IsOpen)
                return;

            if (_match == null || _player == null || !_match.PowerGridOnline ||
                _match.Phase == MatchPhase.SquadWipe || _match.Phase == MatchPhase.VictoryExfil)
            {
                Close(restoreCursorLock: false);
                return;
            }

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            if (ledger != null && (ledger.IsDowned || ledger.IsDead))
            {
                Close(restoreCursorLock: false);
                return;
            }

            if (_activeBench != null)
            {
                Vector3 eyePos = _player.EyeTransform != null
                    ? _player.EyeTransform.position
                    : _player.transform.position + Vector3.up * 1.5f;
                Vector3 anchorPos = _activeBenchCollider != null
                    ? _activeBenchCollider.ClosestPoint(eyePos)
                    : _activeBench.transform.position;
                float dist = Vector3.Distance(eyePos, anchorPos);
                if (dist > BalanceCatalog.OverclockOverlayMaxDistanceMeters)
                {
                    Close(restoreCursorLock: true);
                    return;
                }
            }

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.escapeKey.wasPressedThisFrame)
            {
                Close(restoreCursorLock: true);
                return;
            }

            if (kb.digit1Key.wasPressedThisFrame) TryUpgradeOverclock();
            else if (kb.digit2Key.wasPressedThisFrame) TryInstallAmmoMod(AmmoModType.Incendiary);
            else if (kb.digit3Key.wasPressedThisFrame) TryInstallAmmoMod(AmmoModType.CryoSlow);
            else if (kb.digit4Key.wasPressedThisFrame) TryInstallAmmoMod(AmmoModType.ArcChain);
            else if (kb.digit5Key.wasPressedThisFrame) TryInstallAmmoMod(AmmoModType.ArmorShred);
            else if (kb.digit6Key.wasPressedThisFrame) TryBuyArmorPlates();
            else if (kb.digit7Key.wasPressedThisFrame) TryBuySoloSelfRevive();
            else if (kb.digit8Key.wasPressedThisFrame) TryCraftLethal(LethalEquipmentType.FragGrenade);
            else if (kb.digit9Key.wasPressedThisFrame) TryCraftLethal(LethalEquipmentType.Molotov);
            else if (kb.digit0Key.wasPressedThisFrame) TryCraftNoiseDecoy();
        }

        private void OnDestroy()
        {
            if (_solidTex != null)
            {
                if (Application.isPlaying) Destroy(_solidTex);
                else DestroyImmediate(_solidTex);
                _solidTex = null;
            }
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
                    fontSize = 18,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.84f, 0.56f, 0.98f) }
                };
            }

            if (_rowStyle == null)
            {
                _rowStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.90f, 0.93f, 0.96f) }
                };
            }

            if (_hintStyle == null)
            {
                _hintStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    normal = { textColor = new Color(0.68f, 0.74f, 0.80f) }
                };
            }
        }

        private void OnGUI()
        {
            if (!IsOpen || _match == null || _player == null || _player.Loadout?.ActiveSlot == null)
                return;

            if (Event.current == null || Event.current.type != EventType.Repaint)
                return;

            EnsureStyles();
            PlayerMatchLedger ledger = _match.GetLocalLedger();
            WeaponSlotState slot = _player.Loadout.ActiveSlot;

            float panelW = 540f;
            float panelH = 382f;
            float x = (Screen.width - panelW) * 0.5f;
            float y = (Screen.height - panelH) * 0.5f - 20f;

            DrawPanel(new Rect(x, y, panelW, panelH), new Color(0.05f, 0.06f, 0.09f, 0.92f));
            DrawPanel(new Rect(x, y, panelW, 3f), new Color(0.753f, 0.267f, 0.898f, 1f));

            GUI.Label(new Rect(x + 18f, y + 10f, panelW - 36f, 26f), "SIGNAL OVERCLOCK WORKBENCH", _titleStyle);
            GUI.Label(new Rect(x + 18f, y + 36f, panelW - 36f, 20f), GetWeaponHeader(slot), _rowStyle);
            GUI.Label(new Rect(x + 18f, y + 56f, panelW - 36f, 20f), GetBalanceHeader(ledger), _hintStyle);

            float rowY = y + 84f;
            const float step = 24f;

            DrawRow(x + 18f, rowY, panelW - 36f, GetOverclockRow(slot), CanAffordOverclock(slot, ledger)); rowY += step;
            DrawRow(x + 18f, rowY, panelW - 36f, "  [2] Ammo Mod: Incendiary (Burn)     1500 SP + 60 Salv", CanAffordMod(slot, AmmoModType.Incendiary, ledger)); rowY += step;
            DrawRow(x + 18f, rowY, panelW - 36f, "  [3] Ammo Mod: CryoSlow (Chill)      1500 SP + 60 Salv", CanAffordMod(slot, AmmoModType.CryoSlow, ledger)); rowY += step;
            DrawRow(x + 18f, rowY, panelW - 36f, "  [4] Ammo Mod: ArcChain (3-Zap)      1500 SP + 60 Salv", CanAffordMod(slot, AmmoModType.ArcChain, ledger)); rowY += step;
            DrawRow(x + 18f, rowY, panelW - 36f, "  [5] Ammo Mod: ArmorShred (Shatter)  1500 SP + 60 Salv", CanAffordMod(slot, AmmoModType.ArmorShred, ledger)); rowY += step + 6f;

            bool canArmor = _player.CurrentArmor < BalanceCatalog.MaxArmorPoints - 1e-3f && ledger.Salvage >= BalanceCatalog.ArmorRefillSalvageCost;
            DrawRow(x + 18f, rowY, panelW - 36f, GetArmorRow(), canArmor); rowY += step;

            bool canSelfRevive = _match.IsSoloMatch && ledger.TotalSelfRevivesOwnedThisMatch < BalanceCatalog.SoloSelfReviveMaxChargesPerMatch && ledger.Salvage >= BalanceCatalog.SoloSelfReviveSalvageCost;
            DrawRow(x + 18f, rowY, panelW - 36f, GetSelfReviveRow(ledger), canSelfRevive); rowY += step;

            bool canFrag = !(ledger.LethalType == LethalEquipmentType.FragGrenade && ledger.LethalCharges >= BalanceCatalog.LethalMaxCharges) && ledger.Salvage >= BalanceCatalog.LethalSalvageCost;
            DrawRow(x + 18f, rowY, panelW - 36f, "  [8] Frag Grenade (2x)                50 Salvage", canFrag); rowY += step;

            bool canMolotov = !(ledger.LethalType == LethalEquipmentType.Molotov && ledger.LethalCharges >= BalanceCatalog.LethalMaxCharges) && ledger.Salvage >= BalanceCatalog.LethalSalvageCost;
            DrawRow(x + 18f, rowY, panelW - 36f, "  [9] Molotov Cocktail (2x)            50 Salvage", canMolotov); rowY += step;

            bool canDecoy = ledger.NoiseDecoyCharges < BalanceCatalog.NoiseDecoyMaxCharges && ledger.Salvage >= BalanceCatalog.NoiseDecoySalvageCost;
            DrawRow(x + 18f, rowY, panelW - 36f, GetDecoyRow(ledger), canDecoy); rowY += step + 8f;

            GUI.Label(new Rect(x + 18f, rowY, panelW - 36f, 20f), "Press [1]-[0] to craft/upgrade  |  [E] or [ESC] or walk away (>3m) to close", _hintStyle);
        }

        private void DrawRow(float x, float y, float w, string label, bool affordable)
        {
            GUI.color = affordable ? new Color(0.58f, 0.96f, 0.72f) : new Color(0.92f, 0.44f, 0.44f);
            GUI.Label(new Rect(x, y, w, 22f), label, _rowStyle);
            GUI.color = Color.white;
        }

        private void DrawPanel(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, _solidTex);
            GUI.color = Color.white;
        }

        private string GetWeaponHeader(WeaponSlotState slot)
        {
            string id = slot.Spec.Id.Value;
            if (!string.Equals(_cachedWeaponId, id) || _cachedTier != slot.OverclockTier || _cachedMod != slot.AmmoMod)
            {
                _cachedWeaponId = id;
                _cachedTier = slot.OverclockTier;
                _cachedMod = slot.AmmoMod;
                _cachedWeaponHeader = $"Active: {slot.Spec.DisplayName}  [{slot.OverclockTier}]  Mod: {slot.AmmoMod}";
            }
            return _cachedWeaponHeader;
        }

        private string GetBalanceHeader(PlayerMatchLedger ledger)
        {
            if (_cachedSp != ledger.SignalPoints || _cachedSalvage != ledger.Salvage)
            {
                _cachedSp = ledger.SignalPoints;
                _cachedSalvage = ledger.Salvage;
                _cachedBalanceHeader = $"Funds: {_cachedSp} SP   |   {_cachedSalvage} Salvage";
            }
            return _cachedBalanceHeader;
        }

        private string GetOverclockRow(WeaponSlotState slot)
        {
            if (_cachedOcRowTier != slot.OverclockTier)
            {
                _cachedOcRowTier = slot.OverclockTier;
                if (slot.OverclockTier >= OverclockTier.Tier3)
                {
                    _cachedOverclockRow = "  [1] Overclock: MAX TIER [Tier 3]     (3.50x Dmg, +75% Ammo)";
                }
                else
                {
                    OverclockTier next = (OverclockTier)((int)slot.OverclockTier + 1);
                    BalanceCatalog.GetOverclockCost(next, out int sp, out int salv);
                    _cachedOverclockRow = $"  [1] Upgrade -> {next}                  {sp} SP + {salv} Salv";
                }
            }
            return _cachedOverclockRow;
        }

        private string GetArmorRow()
        {
            int armorCeil = Mathf.CeilToInt(_player.CurrentArmor);
            if (_cachedArmorCeil != armorCeil)
            {
                _cachedArmorCeil = armorCeil;
                _cachedArmorRow = armorCeil >= 100
                    ? "  [6] Armor Plates FULL                100 / 100 AP"
                    : $"  [6] Full Armor Plates (100 AP)        50 Salvage  [{armorCeil}/100]";
            }
            return _cachedArmorRow;
        }

        private string GetSelfReviveRow(PlayerMatchLedger ledger)
        {
            int soloMode = (_match != null && _match.IsSoloMatch) ? 1 : 0;
            if (_cachedSoloMode != soloMode ||
                _cachedSelfReviveCount != ledger.SelfReviveCharges ||
                _cachedSelfReviveTotal != ledger.TotalSelfRevivesOwnedThisMatch)
            {
                _cachedSoloMode = soloMode;
                _cachedSelfReviveCount = ledger.SelfReviveCharges;
                _cachedSelfReviveTotal = ledger.TotalSelfRevivesOwnedThisMatch;
                if (soloMode == 0)
                {
                    _cachedSelfReviveRow = "  [7] Solo Self-Revive                 [SOLO ONLY]";
                }
                else
                {
                    _cachedSelfReviveRow = ledger.TotalSelfRevivesOwnedThisMatch >= BalanceCatalog.SoloSelfReviveMaxChargesPerMatch
                        ? $"  [7] Solo Self-Revive MAX             [{ledger.SelfReviveCharges}/3]"
                        : $"  [7] Solo Self-Revive Charge          150 Salvage  [{ledger.SelfReviveCharges}/3]";
                }
            }
            return _cachedSelfReviveRow;
        }

        private string GetDecoyRow(PlayerMatchLedger ledger)
        {
            if (_cachedDecoyCharges != ledger.NoiseDecoyCharges)
            {
                _cachedDecoyCharges = ledger.NoiseDecoyCharges;
                _cachedDecoyRow = ledger.NoiseDecoyCharges >= BalanceCatalog.NoiseDecoyMaxCharges
                    ? "  [0] Noise Decoy FULL                 [2/2]"
                    : $"  [0] Noise Decoy (2x)                  75 Salvage  [{ledger.NoiseDecoyCharges}/2]";
            }
            return _cachedDecoyRow;
        }

        private static bool CanAffordOverclock(WeaponSlotState slot, PlayerMatchLedger ledger)
        {
            if (slot.OverclockTier >= OverclockTier.Tier3)
                return false;
            OverclockTier next = (OverclockTier)((int)slot.OverclockTier + 1);
            BalanceCatalog.GetOverclockCost(next, out int sp, out int salv);
            return ledger.SignalPoints >= sp && ledger.Salvage >= salv;
        }

        private static bool CanAffordMod(WeaponSlotState slot, AmmoModType mod, PlayerMatchLedger ledger)
        {
            return slot.AmmoMod != mod &&
                   ledger.SignalPoints >= BalanceCatalog.AmmoModCostSp &&
                   ledger.Salvage >= BalanceCatalog.AmmoModCostSalvage;
        }
    }
}
