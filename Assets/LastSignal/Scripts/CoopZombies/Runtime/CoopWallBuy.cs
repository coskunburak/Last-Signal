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
        private string _cachedWeaponId;
        private string _cachedPrompt = string.Empty;

        public WeaponId WeaponId => new WeaponId(_weaponId);

        public void Configure(string weaponId)
        {
            _weaponId = weaponId;
            _hasCachedPrompt = false;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || player.Loadout == null) return string.Empty;
            if (!match.Catalog.Weapons.TryGetValue(WeaponId, out WeaponSpec spec))
                return "Unknown Weapon";

            bool owned = player.Loadout.OwnsWeapon(WeaponId);
            if (!_hasCachedPrompt || _cachedOwned != owned || !string.Equals(_cachedWeaponId, _weaponId, StringComparison.Ordinal))
            {
                _hasCachedPrompt = true;
                _cachedOwned = owned;
                _cachedWeaponId = _weaponId;
                int cost = owned ? Math.Max(250, spec.WallBuyCostSp / 2) : spec.WallBuyCostSp;
                string verb = owned ? "Buy Ammo" : $"Buy {spec.DisplayName}";
                _cachedPrompt = $"[F] {verb}  ({cost} SP)";
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.TryBuyWallWeapon(player, WeaponId);
        }
    }
}
