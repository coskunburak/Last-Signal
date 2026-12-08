using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopWallBuy : CoopInteractable
    {
        [SerializeField] private string _weaponId = "wpn_compact_45";

        private bool _hasCachedPrompt;
        private bool _cachedOwned;
        private bool _cachedAffordable;
        private OverclockTier _cachedTier = (OverclockTier)(-1);
        private string _cachedWeaponId;
        private string _cachedPrompt = string.Empty;

        public WeaponId WeaponId => new WeaponId(_weaponId);

        public void Configure(string weaponId)
        {
            _weaponId = weaponId;
            _hasCachedPrompt = false;
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || player.Loadout == null) return false;
            if (!match.Catalog.Weapons.TryGetValue(WeaponId, out WeaponSpec spec)) return false;
            int cost = ResolveCost(player, spec, out _, out _);
            return match.GetLocalLedger().SignalPoints >= cost;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || player.Loadout == null) return string.Empty;
            if (!match.Catalog.Weapons.TryGetValue(WeaponId, out WeaponSpec spec))
                return "Unknown Weapon";

            int cost = ResolveCost(player, spec, out bool owned, out OverclockTier ownedTier);
            bool affordable = match.GetLocalLedger().SignalPoints >= cost;
            if (!_hasCachedPrompt || _cachedOwned != owned || _cachedAffordable != affordable || _cachedTier != ownedTier ||
                !string.Equals(_cachedWeaponId, _weaponId, StringComparison.Ordinal))
            {
                _hasCachedPrompt = true;
                _cachedOwned = owned;
                _cachedAffordable = affordable;
                _cachedTier = ownedTier;
                _cachedWeaponId = _weaponId;
                string verb = owned ? "Buy Ammo" : $"Buy {spec.DisplayName}";
                _cachedPrompt = affordable
                    ? $"[E] {verb}  ({cost} SP)"
                    : $"{verb} [NEED {cost} SP]";
            }
            return _cachedPrompt;
        }

        public int ResolveCostForPlayer(CoopZombieMatchController match, CoopPlayerController player, out bool owned, out OverclockTier tier)
        {
            owned = false;
            tier = OverclockTier.Tier0;
            if (match == null || player == null || player.Loadout == null)
                return 0;
            if (!match.Catalog.Weapons.TryGetValue(WeaponId, out WeaponSpec spec))
                return 0;
            return ResolveCost(player, spec, out owned, out tier);
        }

        private int ResolveCost(CoopPlayerController player, WeaponSpec spec, out bool owned, out OverclockTier tier)
        {
            int slotIdx = player.Loadout.FindSlotIndex(WeaponId);
            owned = slotIdx >= 0;
            tier = owned ? player.Loadout.GetSlot(slotIdx).OverclockTier : OverclockTier.Tier0;
            return owned
                ? BalanceCatalog.GetOverclockWallAmmoCostSp(tier, spec.WallBuyCostSp)
                : spec.WallBuyCostSp;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.TryBuyWallWeapon(player, WeaponId);
        }
    }
}
