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
        public float NextAllowedFireTime { get; private set; }
        public int EffectiveMagazineSize => Spec == null
            ? 0
            : (OverclockTier == OverclockTier.Tier0
                ? Spec.MagazineSize
                : Math.Max(Spec.MagazineSize, (int)Math.Round(Spec.MagazineSize * BalanceCatalog.GetOverclockAmmoMultiplier(OverclockTier), MidpointRounding.AwayFromZero)));
        public int EffectiveReserveCapacity => Spec == null
            ? 0
            : (OverclockTier == OverclockTier.Tier0
                ? Spec.ReserveAmmo
                : Math.Max(Spec.ReserveAmmo, (int)Math.Round(Spec.ReserveAmmo * BalanceCatalog.GetOverclockAmmoMultiplier(OverclockTier), MidpointRounding.AwayFromZero)));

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
            NextAllowedFireTime = 0f;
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
            return Spec != null && AmmoInMag < EffectiveMagazineSize && ReserveAmmo > 0;
        }

        internal int CompleteReload()
        {
            if (!CanReload())
                return 0;

            int needed = EffectiveMagazineSize - AmmoInMag;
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
                int cap = EffectiveMagazineSize;
                ReloadProgress01 = cap > 0 ? (float)AmmoInMag / cap : 0f;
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
                int shellCap = Math.Max(1, EffectiveMagazineSize);
                float shellTotalDuration = ComputeReloadDuration(Spec.ReloadSeconds, isTactical: false, hasQuickHands: hasQuickHands);
                float shellInterval = Math.Max(0.05f, shellTotalDuration / shellCap);
                _shellTimer += deltaSeconds;
                while (_shellTimer >= shellInterval && CanReload())
                {
                    _shellTimer -= shellInterval;
                    AmmoInMag++;
                    ReserveAmmo--;
                    roundsLoaded++;
                }

                ReloadProgress01 = shellCap > 0
                    ? Math.Min(1f, (float)AmmoInMag / shellCap)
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

        public float GetEffectiveReloadDurationSeconds(bool hasQuickHands)
        {
            float baseSec = Spec != null ? Spec.ReloadSeconds : 1.5f;
            return ComputeReloadDuration(baseSec, IsTacticalReload, hasQuickHands);
        }

        public bool ApplyActiveReloadTimeSkip(float skipNormalized, out int roundsLoaded)
        {
            roundsLoaded = 0;
            if (!IsReloading || IsShellByShell ||
                float.IsNaN(skipNormalized) || float.IsInfinity(skipNormalized) || skipNormalized <= 0f)
            {
                return false;
            }

            ReloadProgress01 = Math.Min(1f, ReloadProgress01 + skipNormalized);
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

        public void RecordShotFired(float simTime, float minTimeBetweenShots)
        {
            if (float.IsNaN(simTime))
                return;
            float cooldown = !float.IsNaN(minTimeBetweenShots) && minTimeBetweenShots > 0f ? minTimeBetweenShots : 0f;
            float next = simTime + cooldown;
            if (next > NextAllowedFireTime)
                NextAllowedFireTime = next;
        }

        public void EnforceMinimumNextFireTime(float minAllowedTime)
        {
            if (!float.IsNaN(minAllowedTime) && minAllowedTime > NextAllowedFireTime)
                NextAllowedFireTime = minAllowedTime;
        }

        public bool CanFireAt(float simTime)
        {
            return !float.IsNaN(simTime) && simTime >= NextAllowedFireTime;
        }

        public bool CancelReload(float reloadCancelThreshold01, out bool committedAmmo)
        {
            committedAmmo = false;
            if (!IsReloading)
                return false;

            if (IsShellByShell)
            {
                InterruptReload();
                return true;
            }

            float threshold = float.IsNaN(reloadCancelThreshold01)
                ? 0.72f
                : (reloadCancelThreshold01 < 0f ? 0f : (reloadCancelThreshold01 > 1f ? 1f : reloadCancelThreshold01));

            if (ReloadProgress01 >= threshold)
            {
                int loaded = CompleteReload();
                ResetReloadState();
                committedAmmo = loaded > 0;
                return true;
            }

            InterruptReload();
            committedAmmo = false;
            return true;
        }

        public bool CancelReload(
            float reloadCancelThreshold01,
            float simTime,
            float chamberSettleSeconds,
            out bool committedAmmo)
        {
            bool canceled = CancelReload(reloadCancelThreshold01, out committedAmmo);
            if (canceled && committedAmmo && !float.IsNaN(simTime) && chamberSettleSeconds > 0f)
                EnforceMinimumNextFireTime(simTime + chamberSettleSeconds);
            return canceled;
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
            AmmoInMag = EffectiveMagazineSize;
            ReserveAmmo = EffectiveReserveCapacity;
            ResetReloadState();
        }

        internal void SetOverclockTier(OverclockTier tier)
        {
            bool upgraded = tier > OverclockTier;
            OverclockTier = tier;
            if (upgraded && Spec != null)
            {
                AmmoInMag = EffectiveMagazineSize;
                ReserveAmmo = EffectiveReserveCapacity;
                ResetReloadState();
            }
        }

        internal void SetAmmoMod(AmmoModType mod)
        {
            AmmoMod = mod;
        }

        public void SetAmmo(int magAmmo, int reserveAmmo)
        {
            AmmoInMag = Math.Max(0, Math.Min(EffectiveMagazineSize, magAmmo));
            ReserveAmmo = Math.Max(0, reserveAmmo);
            ResetReloadState();
            SavedReloadStage = MechanicalReloadStage.Ready;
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
        public bool IsArcDisruptorEquipped => OwnsWeapon(new WeaponId(BalanceCatalog.ArcDisruptorWeaponId));
        public bool OwnsWonderWeapon
        {
            get
            {
                for (int i = 0; i < MaxWeaponSlots; i++)
                {
                    if (_slots[i] != null && _slots[i].Spec != null && _slots[i].Spec.IsWonderWeapon)
                        return true;
                }
                return false;
            }
        }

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

        /// <summary>
        /// Resets loadout to a single starter M9 Tact-9mm (15/120 on Intermission respawn, REQ-VIS-004).
        /// </summary>
        public void ResetToStarter(BalanceCatalog catalog, int magAmmo = 15, int reserveAmmo = 120)
        {
            BalanceCatalog resolved = catalog ?? throw new ArgumentNullException(nameof(catalog));
            if (!resolved.Weapons.TryGetValue(StarterWeaponId, out WeaponSpec starter))
                throw new InvalidOperationException("Starter weapon 'wpn_m9_9mm' missing from BalanceCatalog.");

            if (_slots[0] == null)
                _slots[0] = new WeaponSlotState(starter);
            else
                _slots[0].Reset(starter);

            if (magAmmo >= 0 && reserveAmmo >= 0)
                _slots[0].SetAmmo(magAmmo, reserveAmmo);

            for (int i = 1; i < MaxWeaponSlots; i++)
                _slots[i] = null;

            ActiveSlotIndex = 0;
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

        public float ActiveNextAllowedFireTime => ActiveSlot != null ? ActiveSlot.NextAllowedFireTime : 0f;

        public bool CancelReload(float reloadCancelThreshold01, out bool committedAmmo)
        {
            if (ActiveSlot == null)
            {
                committedAmmo = false;
                return false;
            }

            return ActiveSlot.CancelReload(reloadCancelThreshold01, out committedAmmo);
        }

        public bool CancelReload(
            float reloadCancelThreshold01,
            float simTime,
            float chamberSettleSeconds,
            out bool committedAmmo)
        {
            if (ActiveSlot == null)
            {
                committedAmmo = false;
                return false;
            }

            return ActiveSlot.CancelReload(reloadCancelThreshold01, simTime, chamberSettleSeconds, out committedAmmo);
        }

        public void RecordActiveShotFired(float simTime, float minTimeBetweenShots)
        {
            ActiveSlot?.RecordShotFired(simTime, minTimeBetweenShots);
        }

        public bool CanFireActiveAt(float simTime)
        {
            return ActiveSlot != null && ActiveSlot.CanFireAt(simTime);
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
                return baseTime * BalanceCatalog.QuickHandsMultiplier;
            return baseTime;
        }

        public static float GetEffectiveSwapSeconds(PlayerMatchLedger ledger)
        {
            bool quickHands = ledger != null && ledger.HasPerk(PerkType.QuickHands);
            return BalanceCatalog.WeaponSwapDurationSeconds * (quickHands ? BalanceCatalog.QuickHandsMultiplier : 1.0f);
        }

        public static float GetEffectiveBarricadeRepairSeconds(PlayerMatchLedger ledger)
        {
            bool quickHands = ledger != null && ledger.HasPerk(PerkType.QuickHands);
            return BalanceCatalog.BarricadeRepairHoldSeconds * (quickHands ? BalanceCatalog.BarricadeRepairQuickHandsMultiplier : 1.0f);
        }

        public static float GetEffectiveReviveSeconds(PlayerMatchLedger ledger)
        {
            bool fieldMedic = ledger != null && ledger.HasPerk(PerkType.FieldMedic);
            return fieldMedic ? BalanceCatalog.FieldMedicReviveDurationSeconds : BalanceCatalog.BaseReviveDurationSeconds;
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

        public CoopPlayerLoadoutUpgradeSnapshot CaptureUpgradeSnapshot(byte playerSlot, PlayerMatchLedger ledger)
        {
            byte activeSlot = (byte)Math.Max(0, Math.Min(MaxWeaponSlots - 1, ActiveSlotIndex));

            byte s0Weapon = CoopPlayerLoadoutUpgradeSnapshot.EmptyWeaponIndex;
            byte s0Tier = 0;
            byte s0Mod = 0;
            if (_slots[0] != null && _slots[0].Spec != null)
            {
                s0Weapon = CoopWeaponIndexMap.ToByte(_slots[0].Spec.Id);
                s0Tier = (byte)_slots[0].OverclockTier;
                s0Mod = (byte)_slots[0].AmmoMod;
            }

            byte s1Weapon = CoopPlayerLoadoutUpgradeSnapshot.EmptyWeaponIndex;
            byte s1Tier = 0;
            byte s1Mod = 0;
            if (_slots[1] != null && _slots[1].Spec != null)
            {
                s1Weapon = CoopWeaponIndexMap.ToByte(_slots[1].Spec.Id);
                s1Tier = (byte)_slots[1].OverclockTier;
                s1Mod = (byte)_slots[1].AmmoMod;
            }

            byte perksMask = ledger != null
                ? CoopReplicatedPlayerLedger.EncodePerksMask(ledger.ActivePerks)
                : (byte)0;
            byte maxPerks = ledger != null
                ? (byte)Math.Max(BalanceCatalog.DefaultMaxPerkSlots, Math.Min(byte.MaxValue, ledger.MaxPerkSlots))
                : (byte)BalanceCatalog.DefaultMaxPerkSlots;

            return new CoopPlayerLoadoutUpgradeSnapshot(
                playerSlot,
                activeSlot,
                s0Weapon,
                s0Tier,
                s0Mod,
                s1Weapon,
                s1Tier,
                s1Mod,
                perksMask,
                maxPerks);
        }

        public bool ApplyAuthoritativeUpgradeSnapshot(in CoopPlayerLoadoutUpgradeSnapshot snapshot, BalanceCatalog catalog)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));

            bool changed = false;
            changed |= ApplySlotSnapshot(0, snapshot.Slot0WeaponIndex, snapshot.Slot0OverclockTier, snapshot.Slot0AmmoMod, catalog);
            changed |= ApplySlotSnapshot(1, snapshot.Slot1WeaponIndex, snapshot.Slot1OverclockTier, snapshot.Slot1AmmoMod, catalog);

            int targetActive = snapshot.ActiveSlotIndex;
            if (targetActive >= 0 && targetActive < MaxWeaponSlots && _slots[targetActive] != null)
            {
                if (ActiveSlotIndex != targetActive)
                {
                    ActiveSlotIndex = targetActive;
                    changed = true;
                }
            }
            else if (_slots[ActiveSlotIndex] == null && _slots[0] != null)
            {
                ActiveSlotIndex = 0;
                changed = true;
            }

            return changed;
        }

        private bool ApplySlotSnapshot(
            int slotIndex,
            byte weaponIndex,
            byte rawOverclockTier,
            byte rawAmmoMod,
            BalanceCatalog catalog)
        {
            if (weaponIndex == CoopPlayerLoadoutUpgradeSnapshot.EmptyWeaponIndex)
            {
                if (slotIndex > 0 && _slots[slotIndex] != null)
                {
                    _slots[slotIndex] = null;
                    return true;
                }
                return false;
            }

            WeaponId weaponId = CoopWeaponIndexMap.FromByte(weaponIndex);
            if (!catalog.Weapons.TryGetValue(weaponId, out WeaponSpec targetSpec))
                return false;

            bool changed = false;
            WeaponSlotState slot = _slots[slotIndex];
            if (slot == null)
            {
                slot = new WeaponSlotState(targetSpec);
                _slots[slotIndex] = slot;
                changed = true;
            }
            else if (slot.Spec.Id != targetSpec.Id)
            {
                slot.Reset(targetSpec);
                changed = true;
            }

            OverclockTier targetTier = rawOverclockTier <= (byte)OverclockTier.Tier3
                ? (OverclockTier)rawOverclockTier
                : OverclockTier.Tier0;
            if (slot.OverclockTier != targetTier)
            {
                slot.SetOverclockTier(targetTier);
                changed = true;
            }

            AmmoModType targetMod = rawAmmoMod <= (byte)AmmoModType.ArmorShred
                ? (AmmoModType)rawAmmoMod
                : AmmoModType.None;
            if (slot.AmmoMod != targetMod)
            {
                slot.SetAmmoMod(targetMod);
                changed = true;
            }

            return changed;
        }
    }

    public readonly struct CoopPlayerLoadoutUpgradeSnapshot : IEquatable<CoopPlayerLoadoutUpgradeSnapshot>
    {
        public const byte EmptyWeaponIndex = byte.MaxValue;

        public byte PlayerSlot { get; }
        public byte ActiveSlotIndex { get; }
        public byte Slot0WeaponIndex { get; }
        public byte Slot0OverclockTier { get; }
        public byte Slot0AmmoMod { get; }
        public byte Slot1WeaponIndex { get; }
        public byte Slot1OverclockTier { get; }
        public byte Slot1AmmoMod { get; }
        public byte ActivePerksMask { get; }
        public byte MaxPerkSlots { get; }

        public CoopPlayerLoadoutUpgradeSnapshot(
            byte playerSlot,
            byte activeSlotIndex,
            byte slot0WeaponIndex,
            byte slot0OverclockTier,
            byte slot0AmmoMod,
            byte slot1WeaponIndex,
            byte slot1OverclockTier,
            byte slot1AmmoMod,
            byte activePerksMask,
            byte maxPerkSlots)
        {
            PlayerSlot = playerSlot;
            ActiveSlotIndex = activeSlotIndex;
            Slot0WeaponIndex = slot0WeaponIndex;
            Slot0OverclockTier = slot0OverclockTier <= (byte)OverclockTier.Tier3
                ? slot0OverclockTier
                : (byte)OverclockTier.Tier0;
            Slot0AmmoMod = slot0AmmoMod <= (byte)AmmoModType.ArmorShred
                ? slot0AmmoMod
                : (byte)AmmoModType.None;
            Slot1WeaponIndex = slot1WeaponIndex;
            Slot1OverclockTier = slot1OverclockTier <= (byte)OverclockTier.Tier3
                ? slot1OverclockTier
                : (byte)OverclockTier.Tier0;
            Slot1AmmoMod = slot1AmmoMod <= (byte)AmmoModType.ArmorShred
                ? slot1AmmoMod
                : (byte)AmmoModType.None;
            ActivePerksMask = activePerksMask;
            MaxPerkSlots = maxPerkSlots < BalanceCatalog.DefaultMaxPerkSlots
                ? (byte)BalanceCatalog.DefaultMaxPerkSlots
                : maxPerkSlots;
        }

        public bool HasPerk(PerkType perk)
        {
            int idx = (int)perk;
            return idx >= 0 && idx < 8 && (ActivePerksMask & (1 << idx)) != 0;
        }

        public bool Equals(CoopPlayerLoadoutUpgradeSnapshot other)
        {
            return PlayerSlot == other.PlayerSlot
                && ActiveSlotIndex == other.ActiveSlotIndex
                && Slot0WeaponIndex == other.Slot0WeaponIndex
                && Slot0OverclockTier == other.Slot0OverclockTier
                && Slot0AmmoMod == other.Slot0AmmoMod
                && Slot1WeaponIndex == other.Slot1WeaponIndex
                && Slot1OverclockTier == other.Slot1OverclockTier
                && Slot1AmmoMod == other.Slot1AmmoMod
                && ActivePerksMask == other.ActivePerksMask
                && MaxPerkSlots == other.MaxPerkSlots;
        }

        public override bool Equals(object obj) => obj is CoopPlayerLoadoutUpgradeSnapshot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot;
                hash = (hash * 397) ^ ActiveSlotIndex;
                hash = (hash * 397) ^ Slot0WeaponIndex;
                hash = (hash * 397) ^ Slot0OverclockTier;
                hash = (hash * 397) ^ Slot0AmmoMod;
                hash = (hash * 397) ^ Slot1WeaponIndex;
                hash = (hash * 397) ^ Slot1OverclockTier;
                hash = (hash * 397) ^ Slot1AmmoMod;
                hash = (hash * 397) ^ ActivePerksMask;
                hash = (hash * 397) ^ MaxPerkSlots;
                return hash;
            }
        }

        public static bool operator ==(CoopPlayerLoadoutUpgradeSnapshot left, CoopPlayerLoadoutUpgradeSnapshot right) => left.Equals(right);
        public static bool operator !=(CoopPlayerLoadoutUpgradeSnapshot left, CoopPlayerLoadoutUpgradeSnapshot right) => !left.Equals(right);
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

    public enum SupplyBoxState : byte
    {
        Idle = 0,
        Rolling = 1,
        Claimable = 2,
        Relocating = 3
    }

    public enum SupplyBoxTickEvent : byte
    {
        None = 0,
        BecameClaimable = 1,
        ClaimExpired = 2,
        RelocationCompleted = 3
    }

    public enum SupplyBoxTransitionEvent : byte
    {
        None = 0,
        RollStarted = 1,
        BecameClaimable = 2,
        Claimed = 3,
        ClaimExpired = 4,
        RelocationStarted = 5,
        RelocationCompleted = 6,
        RollerDisconnectedUnlock = 7
    }

    public readonly struct CoopSupplyBoxReplicatedState : IEquatable<CoopSupplyBoxReplicatedState>
    {
        public const byte NoPendingWeaponIndex = byte.MaxValue;

        public SupplyBoxState State { get; }
        public byte ActiveAnchorIndex { get; }
        public byte LockedRollerSlot { get; }
        public byte PendingWeaponIndex { get; }
        public ushort StateRemainingCentiseconds { get; }
        public byte UsesAtCurrentAnchor { get; }
        public SupplyBoxTransitionEvent LastTransition { get; }
        public uint Revision { get; }

        public bool HasLockedRoller => LockedRollerSlot >= 1 && LockedRollerSlot <= 4;
        public bool HasPendingWeapon => PendingWeaponIndex != NoPendingWeaponIndex;
        public float StateRemainingSeconds => StateRemainingCentiseconds / 100f;

        public CoopSupplyBoxReplicatedState(
            SupplyBoxState state,
            byte activeAnchorIndex,
            byte lockedRollerSlot,
            byte pendingWeaponIndex,
            ushort stateRemainingCentiseconds,
            byte usesAtCurrentAnchor,
            SupplyBoxTransitionEvent lastTransition,
            uint revision)
        {
            State = state;
            ActiveAnchorIndex = activeAnchorIndex;
            LockedRollerSlot = lockedRollerSlot;
            PendingWeaponIndex = pendingWeaponIndex;
            StateRemainingCentiseconds = stateRemainingCentiseconds;
            UsesAtCurrentAnchor = usesAtCurrentAnchor;
            LastTransition = lastTransition;
            Revision = revision;
        }

        public bool Equals(CoopSupplyBoxReplicatedState other)
        {
            return State == other.State
                && ActiveAnchorIndex == other.ActiveAnchorIndex
                && LockedRollerSlot == other.LockedRollerSlot
                && PendingWeaponIndex == other.PendingWeaponIndex
                && StateRemainingCentiseconds == other.StateRemainingCentiseconds
                && UsesAtCurrentAnchor == other.UsesAtCurrentAnchor
                && LastTransition == other.LastTransition
                && Revision == other.Revision;
        }

        public override bool Equals(object obj) => obj is CoopSupplyBoxReplicatedState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)State;
                hash = (hash * 397) ^ ActiveAnchorIndex;
                hash = (hash * 397) ^ LockedRollerSlot;
                hash = (hash * 397) ^ PendingWeaponIndex;
                hash = (hash * 397) ^ StateRemainingCentiseconds;
                hash = (hash * 397) ^ UsesAtCurrentAnchor;
                hash = (hash * 397) ^ (int)LastTransition;
                hash = (hash * 397) ^ (int)Revision;
                return hash;
            }
        }

        public static bool operator ==(CoopSupplyBoxReplicatedState left, CoopSupplyBoxReplicatedState right) => left.Equals(right);
        public static bool operator !=(CoopSupplyBoxReplicatedState left, CoopSupplyBoxReplicatedState right) => !left.Equals(right);
    }

    public readonly struct SupplyBoxBeginRollResult
    {
        public TransactionStatus Status { get; }
        public bool TriggeredRelocation { get; }
        public WeaponSpec PendingWeapon { get; }
        public int SignalPointsCharged { get; }
        public int SignalPointsRefunded { get; }
        public bool Succeeded => Status == TransactionStatus.Committed;

        public SupplyBoxBeginRollResult(
            TransactionStatus status,
            bool triggeredRelocation,
            WeaponSpec pendingWeapon,
            int signalPointsCharged,
            int signalPointsRefunded)
        {
            Status = status;
            TriggeredRelocation = triggeredRelocation;
            PendingWeapon = pendingWeapon;
            SignalPointsCharged = signalPointsCharged;
            SignalPointsRefunded = signalPointsRefunded;
        }
    }

    /// <summary>
    /// Host-authoritative Mystery Supply Box (950 SP, BL-CZ-WPN).
    /// Supports both immediate TryRollBox (legacy/unit) and 4-state cycle/claim/relocation machine (S018).
    /// Excludes weapons already carried in the player's 2 slots and weights Wonder Weapon rolls (~12%).
    /// </summary>
    public sealed class CoopSupplyBoxService
    {
        public const float WonderWeaponWeight = BalanceCatalog.SupplyBoxWonderWeaponWeight;

        private readonly BalanceCatalog _catalog;
        private readonly CoopEconomyEscrow _escrow;
        private readonly Random _rng;
        private readonly List<WeaponSpec> _standardPool = new List<WeaponSpec>(16);
        private readonly List<WeaponSpec> _wonderPool = new List<WeaponSpec>(4);
        private readonly List<int> _candidateAnchors = new List<int>(8);
        private readonly HashSet<CommandId> _processedQuestAwardCommands = new HashSet<CommandId>();
        private long _autoRefundSequence = 900_000_000L;

        public SupplyBoxState State { get; private set; } = SupplyBoxState.Idle;
        public int ActiveAnchorIndex { get; private set; }
        public int TotalAnchorCount { get; private set; } = 1;
        public int UsesAtCurrentAnchor { get; private set; }
        public int RelocateThreshold { get; private set; }
        public float StateRemainingSeconds { get; private set; }
        public MatchPlayerId LockedRollerId { get; private set; }
        public bool HasLockedRoller { get; private set; }
        public WeaponSpec PendingWeapon { get; private set; }
        public SupplyBoxTransitionEvent LastTransitionEvent { get; private set; }

        public CoopSupplyBoxService(BalanceCatalog catalog, CoopEconomyEscrow escrow, int seed = 2026)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _escrow = escrow ?? throw new ArgumentNullException(nameof(escrow));
            _rng = new Random(seed);
            RelocateThreshold = RollRelocateThreshold();
        }

        public void ConfigureAnchors(int totalAnchorCount, int initialAnchorIndex = 0)
        {
            TotalAnchorCount = Math.Max(1, totalAnchorCount);
            ActiveAnchorIndex = (initialAnchorIndex >= 0 && initialAnchorIndex < TotalAnchorCount) ? initialAnchorIndex : 0;
        }

        public SupplyBoxRollResult TryRollBox(CommandId commandId, MatchPlayerId playerId, CoopWeaponLoadout loadout)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));

            if (!PopulatePools(loadout))
                return new SupplyBoxRollResult(TransactionStatus.InvalidState, null, 0);

            TransactionResult tx = _escrow.SpendSignalPoints(commandId, playerId, BalanceCatalog.SupplyBoxCostSp);
            if (!tx.Succeeded)
                return new SupplyBoxRollResult(tx.Status, null, 0);

            WeaponSpec chosen = ChooseWeaponFromPools();
            loadout.EquipOrBuyWeapon(chosen, out _);
            return new SupplyBoxRollResult(TransactionStatus.Committed, chosen, BalanceCatalog.SupplyBoxCostSp);
        }

        public SupplyBoxBeginRollResult TryBeginRoll(
            CommandId commandId,
            MatchPlayerId rollerId,
            CoopWeaponLoadout loadout,
            int unlockedAnchorCount,
            CommandId? refundCommandId = null)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));
            if (State != SupplyBoxState.Idle)
                return new SupplyBoxBeginRollResult(TransactionStatus.InvalidState, false, null, 0, 0);

            if (!PopulatePools(loadout))
                return new SupplyBoxBeginRollResult(TransactionStatus.InvalidState, false, null, 0, 0);

            TransactionResult tx = _escrow.SpendSignalPoints(commandId, rollerId, BalanceCatalog.SupplyBoxCostSp);
            if (!tx.Succeeded)
                return new SupplyBoxBeginRollResult(tx.Status, false, null, 0, 0);

            if (UsesAtCurrentAnchor >= RelocateThreshold && TotalAnchorCount > 1 && unlockedAnchorCount > 1)
            {
                CommandId effectiveRefundCmd = refundCommandId ?? new CommandId(0, ++_autoRefundSequence);
                TransactionResult refundTx = _escrow.RefundSignalPoints(effectiveRefundCmd, rollerId, BalanceCatalog.SupplyBoxCostSp);
                if (!refundTx.Succeeded && refundCommandId.HasValue)
                    refundTx = _escrow.RefundSignalPoints(new CommandId(0, ++_autoRefundSequence), rollerId, BalanceCatalog.SupplyBoxCostSp);

                int refundedSp = refundTx.Succeeded ? BalanceCatalog.SupplyBoxCostSp : 0;

                State = SupplyBoxState.Relocating;
                StateRemainingSeconds = BalanceCatalog.SupplyBoxRelocateTransitSeconds;
                HasLockedRoller = false;
                LockedRollerId = default;
                PendingWeapon = null;
                LastTransitionEvent = SupplyBoxTransitionEvent.RelocationStarted;

                return new SupplyBoxBeginRollResult(
                    TransactionStatus.Committed,
                    triggeredRelocation: true,
                    pendingWeapon: null,
                    signalPointsCharged: BalanceCatalog.SupplyBoxCostSp,
                    signalPointsRefunded: refundedSp);
            }

            WeaponSpec chosen = ChooseWeaponFromPools();
            UsesAtCurrentAnchor++;
            LockedRollerId = rollerId;
            HasLockedRoller = true;
            PendingWeapon = chosen;
            State = SupplyBoxState.Rolling;
            StateRemainingSeconds = BalanceCatalog.SupplyBoxCycleDurationSeconds;
            LastTransitionEvent = SupplyBoxTransitionEvent.RollStarted;

            return new SupplyBoxBeginRollResult(
                TransactionStatus.Committed,
                triggeredRelocation: false,
                pendingWeapon: chosen,
                signalPointsCharged: BalanceCatalog.SupplyBoxCostSp,
                signalPointsRefunded: 0);
        }

        public void Tick(float deltaSeconds, out SupplyBoxTickEvent tickEvent)
        {
            Tick(deltaSeconds, ReadOnlySpan<int>.Empty, out tickEvent);
        }

        public void Tick(float deltaSeconds, ReadOnlySpan<int> unlockedAnchorIndices, out SupplyBoxTickEvent tickEvent)
        {
            tickEvent = SupplyBoxTickEvent.None;
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f || State == SupplyBoxState.Idle)
                return;

            StateRemainingSeconds -= deltaSeconds;
            if (StateRemainingSeconds > 0f)
                return;

            if (State == SupplyBoxState.Rolling)
            {
                State = SupplyBoxState.Claimable;
                StateRemainingSeconds = BalanceCatalog.SupplyBoxClaimWindowSeconds;
                LastTransitionEvent = SupplyBoxTransitionEvent.BecameClaimable;
                tickEvent = SupplyBoxTickEvent.BecameClaimable;
                return;
            }

            if (State == SupplyBoxState.Claimable)
            {
                ClearRollLock();
                State = SupplyBoxState.Idle;
                StateRemainingSeconds = 0f;
                LastTransitionEvent = SupplyBoxTransitionEvent.ClaimExpired;
                tickEvent = SupplyBoxTickEvent.ClaimExpired;
                return;
            }

            if (State == SupplyBoxState.Relocating)
            {
                ActiveAnchorIndex = SelectNextAnchorIndex(unlockedAnchorIndices);
                UsesAtCurrentAnchor = 0;
                RelocateThreshold = RollRelocateThreshold();
                ClearRollLock();
                State = SupplyBoxState.Idle;
                StateRemainingSeconds = 0f;
                LastTransitionEvent = SupplyBoxTransitionEvent.RelocationCompleted;
                tickEvent = SupplyBoxTickEvent.RelocationCompleted;
            }
        }

        public bool TryClaim(MatchPlayerId claimerId, CoopWeaponLoadout loadout, out WeaponSpec claimedWeapon)
        {
            if (loadout == null) throw new ArgumentNullException(nameof(loadout));

            claimedWeapon = null;
            if (State != SupplyBoxState.Claimable || PendingWeapon == null || !HasLockedRoller || claimerId != LockedRollerId)
                return false;

            claimedWeapon = PendingWeapon;
            loadout.EquipOrBuyWeapon(claimedWeapon, out _);
            ClearRollLock();
            State = SupplyBoxState.Idle;
            StateRemainingSeconds = 0f;
            LastTransitionEvent = SupplyBoxTransitionEvent.Claimed;
            return true;
        }

        public bool TryReleaseRollerLockOnDisconnect(MatchPlayerId playerId)
        {
            if (!HasLockedRoller || LockedRollerId != playerId)
                return false;

            ClearRollLock();
            if (State == SupplyBoxState.Rolling || State == SupplyBoxState.Claimable)
            {
                State = SupplyBoxState.Idle;
                StateRemainingSeconds = 0f;
            }
            LastTransitionEvent = SupplyBoxTransitionEvent.RollerDisconnectedUnlock;
            return true;
        }

        public void OnRollerDisconnected(MatchPlayerId playerId)
        {
            TryReleaseRollerLockOnDisconnect(playerId);
        }

        public void ResetState(int initialAnchorIndex = 0)
        {
            ActiveAnchorIndex = (initialAnchorIndex >= 0 && initialAnchorIndex < TotalAnchorCount) ? initialAnchorIndex : 0;
            UsesAtCurrentAnchor = 0;
            RelocateThreshold = RollRelocateThreshold();
            State = SupplyBoxState.Idle;
            StateRemainingSeconds = 0f;
            LastTransitionEvent = SupplyBoxTransitionEvent.None;
            _processedQuestAwardCommands.Clear();
            ClearRollLock();
        }

        public static bool ValidateWonderWeaponWeightInvariant(BalanceCatalog catalog)
        {
            if (catalog == null)
                return false;
            if (!catalog.Weapons.TryGetValue(new WeaponId(BalanceCatalog.ArcDisruptorWeaponId), out WeaponSpec wonder))
                return false;
            return wonder.IsWonderWeapon && Math.Abs(WonderWeaponWeight - 0.12f) < 1e-5f;
        }

        public static float ComputeEffectiveWonderWeaponProbability(bool ownsWonderWeapon, int eligibleStandardCount)
        {
            if (ownsWonderWeapon)
                return 0f;
            if (eligibleStandardCount <= 0)
                return 1f;
            return WonderWeaponWeight;
        }

        /// <summary>
        /// Host-authoritative idempotent Quest drop / reward weapon award (e.g. Guided Relay Quest completion).
        /// Refills ammo cleanly if already held, otherwise equips into empty/active slot.
        /// </summary>
        public TransactionStatus TryAwardQuestWeapon(
            CommandId commandId,
            MatchPlayerId playerId,
            WeaponId weaponId,
            CoopWeaponLoadout loadout,
            out bool wasAmmoRefill)
        {
            wasAmmoRefill = false;
            if (loadout == null || !commandId.IsValid || !playerId.IsValid)
                return TransactionStatus.InvalidState;

            if (_processedQuestAwardCommands.Contains(commandId))
                return TransactionStatus.DuplicateCommand;

            if (!_catalog.Weapons.TryGetValue(weaponId, out WeaponSpec spec))
                return TransactionStatus.InvalidState;

            _processedQuestAwardCommands.Add(commandId);
            wasAmmoRefill = loadout.EquipOrBuyWeapon(spec, out _);
            return TransactionStatus.Committed;
        }

        public CoopSupplyBoxReplicatedState CaptureReplicatedState(uint revision)
        {
            byte anchorIndex = (byte)Math.Max(0, Math.Min(byte.MaxValue, ActiveAnchorIndex));
            byte lockedSlot = HasLockedRoller && LockedRollerId.IsValid
                ? (byte)LockedRollerId.Slot
                : (byte)0;
            byte pendingWeaponIndex = PendingWeapon != null
                ? CoopWeaponIndexMap.ToByte(PendingWeapon.Id)
                : CoopSupplyBoxReplicatedState.NoPendingWeaponIndex;
            int centiseconds = (int)Math.Round(Math.Max(0f, StateRemainingSeconds) * 100f, MidpointRounding.AwayFromZero);
            ushort clampedCentiseconds = (ushort)Math.Max(0, Math.Min(ushort.MaxValue, centiseconds));
            byte uses = (byte)Math.Max(0, Math.Min(byte.MaxValue, UsesAtCurrentAnchor));

            return new CoopSupplyBoxReplicatedState(
                State,
                anchorIndex,
                lockedSlot,
                pendingWeaponIndex,
                clampedCentiseconds,
                uses,
                LastTransitionEvent,
                revision);
        }

        public bool ApplyAuthoritativeState(in CoopSupplyBoxReplicatedState state)
        {
            SupplyBoxState targetState = (byte)state.State <= (byte)SupplyBoxState.Relocating
                ? state.State
                : SupplyBoxState.Idle;
            int targetAnchor = state.ActiveAnchorIndex;
            int targetUses = state.UsesAtCurrentAnchor;
            float targetRemaining = state.StateRemainingSeconds;
            bool targetHasLocked = state.HasLockedRoller;
            MatchPlayerId targetLockedId = targetHasLocked ? new MatchPlayerId(state.LockedRollerSlot) : default;
            WeaponSpec targetPending = null;
            if (state.HasPendingWeapon &&
                _catalog.Weapons.TryGetValue(CoopWeaponIndexMap.FromByte(state.PendingWeaponIndex), out WeaponSpec spec))
            {
                targetPending = spec;
            }
            SupplyBoxTransitionEvent targetTransition = state.LastTransition;

            bool changed = State != targetState
                || ActiveAnchorIndex != targetAnchor
                || UsesAtCurrentAnchor != targetUses
                || Math.Abs(StateRemainingSeconds - targetRemaining) > 1e-4f
                || HasLockedRoller != targetHasLocked
                || LockedRollerId != targetLockedId
                || !ReferenceEquals(PendingWeapon, targetPending)
                || LastTransitionEvent != targetTransition;

            TotalAnchorCount = Math.Max(TotalAnchorCount, targetAnchor + 1);
            ActiveAnchorIndex = targetAnchor;
            State = targetState;
            UsesAtCurrentAnchor = targetUses;
            StateRemainingSeconds = targetRemaining;
            HasLockedRoller = targetHasLocked;
            LockedRollerId = targetLockedId;
            PendingWeapon = targetPending;
            LastTransitionEvent = targetTransition;

            return changed;
        }

        public void TickClientVisualCountdown(float deltaSeconds)
        {
            if (State != SupplyBoxState.Idle &&
                !float.IsNaN(deltaSeconds) &&
                !float.IsInfinity(deltaSeconds) &&
                deltaSeconds > 0f)
            {
                StateRemainingSeconds = Math.Max(0f, StateRemainingSeconds - deltaSeconds);
            }
        }

        private void ClearRollLock()
        {
            HasLockedRoller = false;
            LockedRollerId = default;
            PendingWeapon = null;
        }

        private int RollRelocateThreshold()
        {
            return _rng.Next(BalanceCatalog.SupplyBoxRelocateMinUses, BalanceCatalog.SupplyBoxRelocateMaxUses + 1);
        }

        private bool PopulatePools(CoopWeaponLoadout loadout)
        {
            _standardPool.Clear();
            _wonderPool.Clear();

            foreach (WeaponSpec spec in _catalog.Weapons.Values)
            {
                if (loadout.OwnsWeapon(spec.Id))
                    continue;
                if (spec.IsWonderWeapon)
                    _wonderPool.Add(spec);
                else
                    _standardPool.Add(spec);
            }

            // Deterministic ordering so seed behavior stays consistent across Mono / .NET Core
            _standardPool.Sort((a, b) => string.CompareOrdinal(a.Id.Value, b.Id.Value));
            _wonderPool.Sort((a, b) => string.CompareOrdinal(a.Id.Value, b.Id.Value));

            return _standardPool.Count > 0 || _wonderPool.Count > 0;
        }

        private WeaponSpec ChooseWeaponFromPools()
        {
            if (_wonderPool.Count > 0 && (_standardPool.Count == 0 || _rng.NextDouble() < WonderWeaponWeight))
                return _wonderPool[_rng.Next(_wonderPool.Count)];

            return _standardPool[_rng.Next(_standardPool.Count)];
        }

        private int SelectNextAnchorIndex(ReadOnlySpan<int> unlockedAnchorIndices)
        {
            _candidateAnchors.Clear();
            for (int i = 0; i < unlockedAnchorIndices.Length; i++)
            {
                int idx = unlockedAnchorIndices[i];
                if (idx >= 0 && idx < TotalAnchorCount && idx != ActiveAnchorIndex && !_candidateAnchors.Contains(idx))
                    _candidateAnchors.Add(idx);
            }

            if (_candidateAnchors.Count == 0)
            {
                for (int i = 0; i < TotalAnchorCount; i++)
                {
                    if (i != ActiveAnchorIndex)
                        _candidateAnchors.Add(i);
                }
            }

            if (_candidateAnchors.Count == 0)
                return ActiveAnchorIndex;

            return _candidateAnchors[_rng.Next(_candidateAnchors.Count)];
        }
    }

    public enum CoopArenaTrapPhase : byte
    {
        Idle = 0,
        Active = 1,
        Cooldown = 2
    }

    public readonly struct CoopArenaTrapReplicatedEntry : IEquatable<CoopArenaTrapReplicatedEntry>
    {
        public const byte FlagPowerSurgeFree = 1 << 0;

        public byte TrapIndex { get; }
        public CoopArenaTrapPhase Phase { get; }
        public ushort RemainingCentiseconds { get; }
        public byte ActivatorSlot { get; }
        public byte Flags { get; }

        public float RemainingSeconds => RemainingCentiseconds / 100f;
        public bool IsPowerSurgeFree => (Flags & FlagPowerSurgeFree) != 0;

        public CoopArenaTrapReplicatedEntry(
            byte trapIndex,
            CoopArenaTrapPhase phase,
            ushort remainingCentiseconds,
            byte activatorSlot,
            byte flags)
        {
            TrapIndex = trapIndex;
            Phase = phase;
            RemainingCentiseconds = remainingCentiseconds;
            ActivatorSlot = activatorSlot;
            Flags = flags;
        }

        public bool Equals(CoopArenaTrapReplicatedEntry other)
        {
            return TrapIndex == other.TrapIndex
                && Phase == other.Phase
                && RemainingCentiseconds == other.RemainingCentiseconds
                && ActivatorSlot == other.ActivatorSlot
                && Flags == other.Flags;
        }

        public override bool Equals(object obj) => obj is CoopArenaTrapReplicatedEntry other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = TrapIndex;
                hash = (hash * 397) ^ (int)Phase;
                hash = (hash * 397) ^ RemainingCentiseconds;
                hash = (hash * 397) ^ ActivatorSlot;
                hash = (hash * 397) ^ Flags;
                return hash;
            }
        }

        public static bool operator ==(CoopArenaTrapReplicatedEntry left, CoopArenaTrapReplicatedEntry right) => left.Equals(right);
        public static bool operator !=(CoopArenaTrapReplicatedEntry left, CoopArenaTrapReplicatedEntry right) => !left.Equals(right);
    }

    /// <summary>
    /// Host-authoritative hazard damage evaluation for powered Arena Traps (LS-DOC-09 / S018 / S027):
    /// strictly friendly-fire safe for players, lethal for standard zombies, 180 DMG + 2.0s stun on SignalHusk Boss.
    /// </summary>
    public static class CoopArenaTrapDamageRules
    {
        public const int BossHitDamage = 180;
        public const float BossHitCooldownSeconds = 1.0f;

        public static int EvaluateHazardDamage(
            bool targetIsPlayer,
            ZombieArchetype archetype,
            float zombieCurrentHealth,
            bool bossOnCooldown,
            out bool shouldStaggerBoss,
            out float staggerSeconds)
        {
            shouldStaggerBoss = false;
            staggerSeconds = 0f;

            if (targetIsPlayer || float.IsNaN(zombieCurrentHealth) || zombieCurrentHealth <= 0f)
                return 0;

            if (archetype == ZombieArchetype.SignalHusk)
            {
                if (bossOnCooldown)
                    return 0;

                shouldStaggerBoss = true;
                staggerSeconds = BalanceCatalog.ArenaTrapBossStunSeconds;
                return BossHitDamage;
            }

            if (float.IsInfinity(zombieCurrentHealth))
                return int.MaxValue;

            double ceilHealth = Math.Ceiling(zombieCurrentHealth);
            if (ceilHealth >= int.MaxValue)
                return int.MaxValue;

            return Math.Max(1, (int)ceilHealth);
        }
    }
}
