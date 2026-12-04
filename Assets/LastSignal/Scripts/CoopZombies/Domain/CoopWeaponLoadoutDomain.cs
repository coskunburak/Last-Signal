using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public enum MechanicalReloadStage : byte
    {
        Ready = 0,
        ReserveLocked = 1, // 0% - 24%
        MagOut = 2,        // 25% - 54% (preserved on interrupt)
        MagIn = 3,         // 55% - 84% (preserved on interrupt)
        Chambered = 4      // 85% - 99% (skipped on tactical reload when AmmoInMag > 0)
    }

    /// <summary>
    /// Mutable runtime state of one equipped weapon slot in classic 2-slot CoD Zombies loadout.
    /// Zero backpack/grid or loot-survival abstractions (ADR-008).
    /// </summary>
    public sealed class WeaponSlotState
    {
        public WeaponSpec Spec { get; private set; }
        public int AmmoInMag { get; private set; }
        public int ReserveAmmo { get; private set; }
        public OverclockTier OverclockTier { get; private set; }
        public AmmoModType AmmoMod { get; private set; }
        public bool IsReloading { get; private set; }
        public MechanicalReloadStage ActiveReloadStage { get; private set; }
        public MechanicalReloadStage SavedReloadStage { get; private set; }
        public float ReloadProgress01 { get; private set; }
        public bool IsTacticalReload { get; private set; }
        public bool IsShellByShell => Spec != null && Spec.Id.Value == "wpn_m870_pump";

        private float _shellTimer;

        public bool IsEmpty => Spec == null;

        public WeaponSlotState(WeaponSpec spec)
        {
            Reset(spec);
        }

        internal void Reset(WeaponSpec spec)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            AmmoInMag = spec.MagazineSize;
            ReserveAmmo = spec.ReserveAmmo;
            OverclockTier = OverclockTier.Tier0;
            AmmoMod = AmmoModType.None;
            ResetReloadState();
        }

        private void ResetReloadState()
        {
            IsReloading = false;
            ActiveReloadStage = MechanicalReloadStage.Ready;
            SavedReloadStage = MechanicalReloadStage.Ready;
            ReloadProgress01 = 0f;
            IsTacticalReload = false;
            _shellTimer = 0f;
        }

        public static float ComputeReloadDuration(float baseReloadSeconds, bool isTactical, bool hasQuickHands)
        {
            float duration = baseReloadSeconds;
            if (hasQuickHands) duration *= 0.60f;
            if (isTactical) duration *= 0.85f;
            return Math.Max(0.1f, duration);
        }

        internal bool TryConsumeRound()
        {
            if (Spec == null || AmmoInMag <= 0)
                return false;
            AmmoInMag--;
            return true;
        }

        internal bool CanReload()
        {
            return Spec != null && AmmoInMag < Spec.MagazineSize && ReserveAmmo > 0;
        }

        internal int CompleteReload()
        {
            if (!CanReload())
                return 0;

            int needed = Spec.MagazineSize - AmmoInMag;
            int loaded = Math.Min(needed, ReserveAmmo);
            AmmoInMag += loaded;
            ReserveAmmo -= loaded;
            return loaded;
        }

        public bool BeginOrResumeReload(bool hasQuickHands)
        {
            if (!CanReload())
                return false;
            if (IsReloading)
                return true;

            _shellTimer = 0f;
            if (IsShellByShell)
            {
                IsReloading = true;
                IsTacticalReload = false;
                ActiveReloadStage = MechanicalReloadStage.MagIn;
                ReloadProgress01 = Spec.MagazineSize > 0 ? (float)AmmoInMag / Spec.MagazineSize : 0f;
                return true;
            }

            IsReloading = true;
            IsTacticalReload = AmmoInMag > 0;
            if (SavedReloadStage == MechanicalReloadStage.MagIn)
            {
                ActiveReloadStage = MechanicalReloadStage.MagIn;
                ReloadProgress01 = 0.55f;
            }
            else if (SavedReloadStage == MechanicalReloadStage.MagOut)
            {
                ActiveReloadStage = MechanicalReloadStage.MagOut;
                ReloadProgress01 = 0.25f;
            }
            else
            {
                ActiveReloadStage = MechanicalReloadStage.ReserveLocked;
                SavedReloadStage = MechanicalReloadStage.Ready;
                ReloadProgress01 = 0f;
            }

            return true;
        }

        public bool TickReload(float deltaSeconds, bool hasQuickHands, out int roundsLoaded)
        {
            roundsLoaded = 0;
            if (!IsReloading || deltaSeconds <= 0f || Spec == null)
                return false;

            if (IsShellByShell)
            {
                float shellTotalDuration = ComputeReloadDuration(Spec.ReloadSeconds, isTactical: false, hasQuickHands: hasQuickHands);
                float shellInterval = Math.Max(0.05f, shellTotalDuration / Math.Max(1, Spec.MagazineSize));
                _shellTimer += deltaSeconds;
                while (_shellTimer >= shellInterval && CanReload())
                {
                    _shellTimer -= shellInterval;
                    AmmoInMag++;
                    ReserveAmmo--;
                    roundsLoaded++;
                }

                ReloadProgress01 = Spec.MagazineSize > 0
                    ? Math.Min(1f, (float)AmmoInMag / Spec.MagazineSize)
                    : 1f;

                if (!CanReload())
                {
                    ResetReloadState();
                    return true;
                }

                return false;
            }

            float effectiveDuration = ComputeReloadDuration(Spec.ReloadSeconds, IsTacticalReload, hasQuickHands);
            ReloadProgress01 = Math.Min(1f, ReloadProgress01 + (deltaSeconds / effectiveDuration));

            if (ReloadProgress01 >= 1f)
            {
                roundsLoaded = CompleteReload();
                ResetReloadState();
                return true;
            }

            if (ReloadProgress01 < 0.25f)
            {
                ActiveReloadStage = MechanicalReloadStage.ReserveLocked;
            }
            else if (ReloadProgress01 < 0.55f)
            {
                ActiveReloadStage = MechanicalReloadStage.MagOut;
                SavedReloadStage = MechanicalReloadStage.MagOut;
            }
            else if (IsTacticalReload || ReloadProgress01 < 0.85f)
            {
                // Tactical reload (AmmoInMag > 0) stays in MagIn and skips Stage 4 (Chambered).
                ActiveReloadStage = MechanicalReloadStage.MagIn;
                SavedReloadStage = MechanicalReloadStage.MagIn;
            }
            else
            {
                ActiveReloadStage = MechanicalReloadStage.Chambered;
                SavedReloadStage = MechanicalReloadStage.MagIn;
            }

            return false;
        }

        public void InterruptReload()
        {
            if (!IsReloading)
                return;

            IsReloading = false;
            _shellTimer = 0f;

            if (IsShellByShell)
            {
                ActiveReloadStage = MechanicalReloadStage.Ready;
                SavedReloadStage = MechanicalReloadStage.Ready;
                ReloadProgress01 = 0f;
                return;
            }

            if (ActiveReloadStage >= MechanicalReloadStage.MagIn)
            {
                SavedReloadStage = MechanicalReloadStage.MagIn;
                ReloadProgress01 = 0.55f;
            }
            else if (ActiveReloadStage == MechanicalReloadStage.MagOut)
            {
                SavedReloadStage = MechanicalReloadStage.MagOut;
                ReloadProgress01 = 0.25f;
            }
            else
            {
                SavedReloadStage = MechanicalReloadStage.Ready;
                ReloadProgress01 = 0f;
            }

            ActiveReloadStage = MechanicalReloadStage.Ready;
        }

        public bool TryFireCancelReload()
        {
            if (!IsReloading || !IsShellByShell || AmmoInMag <= 0)
                return false;

            InterruptReload();
            return true;
        }

        internal void RestoreSavedReloadStage(byte savedStage)
        {
            if (IsShellByShell)
            {
                SavedReloadStage = MechanicalReloadStage.Ready;
                return;
            }

            if (savedStage >= (byte)MechanicalReloadStage.MagIn)
                SavedReloadStage = MechanicalReloadStage.MagIn;
            else if (savedStage == (byte)MechanicalReloadStage.MagOut)
                SavedReloadStage = MechanicalReloadStage.MagOut;
            else
                SavedReloadStage = MechanicalReloadStage.Ready;
        }

        internal void RefillFullAmmo()
        {
            if (Spec == null) return;
            AmmoInMag = Spec.MagazineSize;
            ReserveAmmo = Spec.ReserveAmmo;
            ResetReloadState();
        }

        internal void SetOverclockTier(OverclockTier tier)
        {
            OverclockTier = tier;
        }

        internal void SetAmmoMod(AmmoModType mod)
        {
            AmmoMod = mod;
        }
    }

    /// <summary>
    /// Classic 2-slot Co-op Zombies weapon loadout + per-slot Overclock / Perk damage math.
    /// </summary>
    public sealed class CoopWeaponLoadout
    {
        public const int MaxWeaponSlots = 2;
        public static readonly WeaponId StarterWeaponId = new WeaponId("wpn_m9_9mm");

        private readonly WeaponSlotState[] _slots = new WeaponSlotState[MaxWeaponSlots];
        public int ActiveSlotIndex { get; private set; }

        public WeaponSlotState ActiveSlot => _slots[ActiveSlotIndex];

        public CoopWeaponLoadout(BalanceCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            if (!catalog.Weapons.TryGetValue(StarterWeaponId, out WeaponSpec starter))
                throw new InvalidOperationException("Starter weapon 'wpn_m9_9mm' missing from BalanceCatalog.");

            _slots[0] = new WeaponSlotState(starter);
            ActiveSlotIndex = 0;
        }

        public WeaponSlotState GetSlot(int index)
        {
            if (index < 0 || index >= MaxWeaponSlots)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _slots[index];
        }

        public bool OwnsWeapon(WeaponId weaponId) => FindSlotIndex(weaponId) >= 0;

        public int FindSlotIndex(WeaponId weaponId)
        {
            for (int i = 0; i < MaxWeaponSlots; i++)
            {
                if (_slots[i] != null && _slots[i].Spec.Id == weaponId)
                    return i;
            }
            return -1;
        }

        /// <summary>
        /// Equips a purchased or Mystery Box weapon: refills ammo if already held, fills empty Slot 1,
        /// or replaces the currently active slot when both slots are occupied.
        /// Returns true when ammo-only refill occurred on an already-owned weapon.
        /// </summary>
        public bool EquipOrBuyWeapon(WeaponSpec spec, out int targetSlotIndex)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));

            int existing = FindSlotIndex(spec.Id);
            if (existing >= 0)
            {
                _slots[existing].RefillFullAmmo();
                ActiveSlotIndex = existing;
                targetSlotIndex = existing;
                return true;
            }

            for (int i = 0; i < MaxWeaponSlots; i++)
            {
                if (_slots[i] == null)
                {
                    _slots[i] = new WeaponSlotState(spec);
                    ActiveSlotIndex = i;
                    targetSlotIndex = i;
                    return false;
                }
            }

            _slots[ActiveSlotIndex].Reset(spec);
            targetSlotIndex = ActiveSlotIndex;
            return false;
        }

        public bool SwitchSlot(int index)
        {
            if (index < 0 || index >= MaxWeaponSlots || _slots[index] == null)
                return false;
            if (index != ActiveSlotIndex)
                ActiveSlot?.InterruptReload();
            ActiveSlotIndex = index;
            return true;
        }

        public bool CycleSlot()
        {
            int next = (ActiveSlotIndex + 1) % MaxWeaponSlots;
            return SwitchSlot(next);
        }

        public bool TryConsumeRound()
        {
            return ActiveSlot != null && ActiveSlot.TryConsumeRound();
        }

        public bool CanReloadActive()
        {
            return ActiveSlot != null && ActiveSlot.CanReload();
        }

        public int CompleteReloadActive()
        {
            return ActiveSlot != null ? ActiveSlot.CompleteReload() : 0;
        }

        public bool BeginOrResumeReloadActive(bool hasQuickHands)
        {
            return ActiveSlot != null && ActiveSlot.BeginOrResumeReload(hasQuickHands);
        }

        public bool TickReloadActive(float deltaSeconds, bool hasQuickHands, out int roundsLoaded)
        {
            roundsLoaded = 0;
            return ActiveSlot != null && ActiveSlot.TickReload(deltaSeconds, hasQuickHands, out roundsLoaded);
        }

        public void InterruptReloadActive()
        {
            ActiveSlot?.InterruptReload();
        }

        public bool TryFireCancelReloadActive()
        {
            return ActiveSlot != null && ActiveSlot.TryFireCancelReload();
        }

        public void RestoreActiveSavedReloadStage(byte savedStage)
        {
            ActiveSlot?.RestoreSavedReloadStage(savedStage);
        }

        public float GetEffectiveReloadSeconds(PlayerMatchLedger ledger)
        {
            if (ActiveSlot == null) return 0f;
            float baseTime = ActiveSlot.Spec.ReloadSeconds;
            if (ledger != null && ledger.HasPerk(PerkType.QuickHands))
                return baseTime * 0.60f;
            return baseTime;
        }

        public int GetEffectiveDamage(bool isHeadshot, PlayerMatchLedger ledger)
        {
            if (ActiveSlot == null) return 0;

            float dmg = ActiveSlot.Spec.BodyDamage * BalanceCatalog.GetOverclockDamageMultiplier(ActiveSlot.OverclockTier);
            if (isHeadshot)
            {
                float headMult = ActiveSlot.Spec.HeadshotMultiplier;
                if (ledger != null && ledger.HasPerk(PerkType.HollowPoint))
                    headMult *= 1.25f;
                dmg *= headMult;
            }

            return Math.Max(1, (int)Math.Round(dmg, MidpointRounding.AwayFromZero));
        }

        public void SetActiveOverclockTier(OverclockTier tier)
        {
            if (ActiveSlot != null)
                ActiveSlot.SetOverclockTier(tier);
        }

        public void SetActiveAmmoMod(AmmoModType mod)
        {
            if (ActiveSlot != null)
                ActiveSlot.SetAmmoMod(mod);
        }

        public void GrantMaxAmmo()
        {
            for (int i = 0; i < MaxWeaponSlots; i++)
                _slots[i]?.RefillFullAmmo();
        }
    }

    public readonly struct SupplyBoxRollResult
    {
        public TransactionStatus Status { get; }
        public WeaponSpec AwardedWeapon { get; }
        public int SignalPointsSpent { get; }
        public bool Succeeded => Status == TransactionStatus.Committed && AwardedWeapon != null;

        public SupplyBoxRollResult(TransactionStatus status, WeaponSpec awardedWeapon, int signalPointsSpent)
        {
            Status = status;
            AwardedWeapon = awardedWeapon;
            SignalPointsSpent = signalPointsSpent;
        }
    }

    /// <summary>
    /// Host-authoritative Mystery Supply Box (950 SP, BL-CZ-WPN).
    /// Excludes weapons already carried in the player's 2 slots and weights Wonder Weapon rolls (~12%).
    /// </summary>
    public sealed class CoopSupplyBoxService
    {
        public const float WonderWeaponWeight = 0.12f;

        private readonly BalanceCatalog _catalog;
        private readonly CoopEconomyEscrow _escrow;
        private readonly Random _rng;

        public CoopSupplyBoxService(BalanceCatalog catalog, CoopEconomyEscrow escrow, int seed = 2026)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _escrow = escrow ?? throw new ArgumentNullException(nameof(escrow));
            _rng = new Random(seed);
        }

        public SupplyBoxRollResult TryRollBox(CommandId commandId, MatchPlayerId playerId, CoopWeaponLoadout loadout)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));

            var standardPool = new List<WeaponSpec>();
            var wonderPool = new List<WeaponSpec>();

            foreach (WeaponSpec spec in _catalog.Weapons.Values)
            {
                if (loadout.OwnsWeapon(spec.Id))
                    continue;
                if (spec.IsWonderWeapon)
                    wonderPool.Add(spec);
                else
                    standardPool.Add(spec);
            }

            // Deterministic ordering so seed behavior stays consistent across Mono / .NET Core
            standardPool.Sort((a, b) => string.CompareOrdinal(a.Id.Value, b.Id.Value));
            wonderPool.Sort((a, b) => string.CompareOrdinal(a.Id.Value, b.Id.Value));

            if (standardPool.Count == 0 && wonderPool.Count == 0)
                return new SupplyBoxRollResult(TransactionStatus.InvalidState, null, 0);

            TransactionResult tx = _escrow.SpendSignalPoints(commandId, playerId, BalanceCatalog.SupplyBoxCostSp);
            if (!tx.Succeeded)
                return new SupplyBoxRollResult(tx.Status, null, 0);

            WeaponSpec chosen;
            if (wonderPool.Count > 0 && (standardPool.Count == 0 || _rng.NextDouble() < WonderWeaponWeight))
            {
                chosen = wonderPool[_rng.Next(wonderPool.Count)];
            }
            else
            {
                chosen = standardPool[_rng.Next(standardPool.Count)];
            }

            loadout.EquipOrBuyWeapon(chosen, out _);
            return new SupplyBoxRollResult(TransactionStatus.Committed, chosen, BalanceCatalog.SupplyBoxCostSp);
        }
    }
}
