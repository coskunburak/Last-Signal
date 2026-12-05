using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopZoneDoor : CoopInteractable
    {
        [SerializeField] private string _zoneId = "north_yard";
        [SerializeField] private string _zoneDisplayName = "North Signal Yard";
        [SerializeField] private int _costSp = 1000;
        [SerializeField] private GameObject _doorBarrierRoot;

        private bool _hasCachedPrompt;
        private bool _cachedUnlocked;
        private string _cachedPrompt = string.Empty;

        public ZoneId ZoneId => new ZoneId(_zoneId);
        public int CostSp => _costSp;
        public bool IsUnlocked { get; private set; }

        public void Configure(string zoneId, string displayName, int costSp, GameObject barrierRoot)
        {
            _zoneId = zoneId;
            _zoneDisplayName = displayName;
            _costSp = costSp;
            _doorBarrierRoot = barrierRoot;
            _hasCachedPrompt = false;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            bool unlocked = IsUnlocked;
            if (!_hasCachedPrompt || _cachedUnlocked != unlocked)
            {
                _hasCachedPrompt = true;
                _cachedUnlocked = unlocked;
                _cachedPrompt = unlocked
                    ? $"{_zoneDisplayName} Unlocked"
                    : $"[F] Open {_zoneDisplayName}  ({CostSp} SP)";
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (IsUnlocked || match == null) return false;
            if (!match.TryUnlockZoneDoor(ZoneId, _zoneDisplayName, _costSp))
                return false;

            IsUnlocked = true;
            if (_doorBarrierRoot != null)
                _doorBarrierRoot.SetActive(false);
            return true;
        }
    }
}
