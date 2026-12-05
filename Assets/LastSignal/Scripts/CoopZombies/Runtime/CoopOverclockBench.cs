using System;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopOverclockBench : CoopInteractable
    {
        private const string OfflinePrompt = "Overclock Bench (Requires Power Grid)";
        private const string DecoyFullPrompt = "Noise Decoy FULL [2/2]";

        private static readonly AmmoModType[] ModCycle =
        {
            AmmoModType.Incendiary,
            AmmoModType.CryoSlow,
            AmmoModType.ArcChain,
            AmmoModType.ArmorShred
        };

        private int _modIndex;
        private int _cachedPromptState = int.MinValue;
        private string _cachedWeaponId;
        private OverclockTier _cachedTier;
        private string _cachedPrompt = string.Empty;

        private int _cachedModIndex = -1;
        private string _cachedSecondaryPrompt = string.Empty;

        private int _cachedDecoyCharges = int.MinValue;
        private string _cachedTertiaryPrompt = string.Empty;

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || player.Loadout?.ActiveSlot == null)
                return string.Empty;

            if (!match.PowerGridOnline)
                return OfflinePrompt;

            WeaponSlotState activeSlot = player.Loadout.ActiveSlot;
            string weaponId = activeSlot.Spec.Id.Value;
            OverclockTier current = activeSlot.OverclockTier;
            int promptState = current >= OverclockTier.Tier3 ? 1 : 2;

            if (_cachedPromptState != promptState ||
                _cachedTier != current ||
                !string.Equals(_cachedWeaponId, weaponId, StringComparison.Ordinal))
            {
                _cachedPromptState = promptState;
                _cachedTier = current;
                _cachedWeaponId = weaponId;

                if (promptState == 1)
                {
                    _cachedPrompt = $"{activeSlot.Spec.DisplayName} MAX OVERCLOCK [Tier 3]";
                }
                else
                {
                    OverclockTier next = (OverclockTier)((int)current + 1);
                    BalanceCatalog.GetOverclockCost(next, out int sp, out int salvage);
                    _cachedPrompt = $"[F] Overclock {activeSlot.Spec.DisplayName} -> {next}  ({sp} SP + {salvage} Salvage)";
                }
            }
            return _cachedPrompt;
        }

        public override string GetSecondaryPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || !match.PowerGridOnline) return string.Empty;
            int idx = _modIndex % ModCycle.Length;
            if (_cachedModIndex != idx)
            {
                _cachedModIndex = idx;
                AmmoModType nextMod = ModCycle[idx];
                _cachedSecondaryPrompt = $"[H] Install {nextMod} Ammo Mod  ({BalanceCatalog.AmmoModCostSp} SP + {BalanceCatalog.AmmoModCostSalvage} Salvage)";
            }
            return _cachedSecondaryPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.TryOverclockWeapon(player);
        }

        public override bool TrySecondaryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null) return false;
            AmmoModType mod = ModCycle[_modIndex % ModCycle.Length];
            bool ok = match.TryPurchaseAmmoMod(player, mod);
            if (ok) _modIndex = (_modIndex + 1) % ModCycle.Length;
            return ok;
        }

        public override string GetTertiaryPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || !match.PowerGridOnline || player == null)
                return string.Empty;

            int charges = match.GetLocalNoiseDecoyCharges();
            int max = BalanceCatalog.NoiseDecoyMaxCharges;
            if (charges >= max)
                return DecoyFullPrompt;

            if (_cachedDecoyCharges != charges)
            {
                _cachedDecoyCharges = charges;
                _cachedTertiaryPrompt = $"[T] Craft Noise Decoy  ({BalanceCatalog.NoiseDecoySalvageCost} Salvage) [{charges}/{max}]";
            }

            return _cachedTertiaryPrompt;
        }

        public override bool TryTertiaryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.PowerGridOnline && match.TryCraftNoiseDecoy(player);
        }
    }
}
