using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopPerkMachine : CoopInteractable
    {
        [SerializeField] private PerkType _perkType = PerkType.VanguardRig;

        private int _cachedStateKey = int.MinValue;
        private PerkType _cachedPerkType;
        private string _cachedPrompt = string.Empty;

        public PerkType PerkType => _perkType;

        public void Configure(PerkType perkType)
        {
            _perkType = perkType;
            _cachedStateKey = int.MinValue;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null) return string.Empty;
            if (!match.Catalog.Perks.TryGetValue(_perkType, out PerkSpec spec))
                return "Perk Offline";

            int stateKey = !match.PowerGridOnline ? 1 : (match.HasPerk(_perkType) ? 2 : 3);
            if (_cachedStateKey != stateKey || _cachedPerkType != _perkType)
            {
                _cachedStateKey = stateKey;
                _cachedPerkType = _perkType;
                switch (stateKey)
                {
                    case 1:
                        _cachedPrompt = $"{spec.DisplayName} (Requires Power Grid)";
                        break;
                    case 2:
                        _cachedPrompt = $"{spec.DisplayName} Equipped";
                        break;
                    default:
                        _cachedPrompt = $"[F] Drink {spec.DisplayName}  ({spec.CostSp} SP)";
                        break;
                }
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryBuyPerk(_perkType);
        }
    }
}
