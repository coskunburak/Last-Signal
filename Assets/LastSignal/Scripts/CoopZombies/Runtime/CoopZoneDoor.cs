using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopZoneDoor : CoopInteractable
    {
        [SerializeField] private string _zoneId = "north_yard";
        [SerializeField] private string _zoneDisplayName = "North Signal Yard";
        [SerializeField] private int _costSp = 1000;
        [SerializeField] private GameObject _doorBarrierRoot;

        private NavMeshObstacle _navMeshObstacle;
        private Collider _barrierCollider;
        private Renderer[] _barrierRenderers;
        private bool _barrierComponentsCached;

        private bool _hasCachedPrompt;
        private bool _cachedUnlocked;
        private bool _cachedAffordable;
        private string _cachedPrompt = string.Empty;

        public ZoneId ZoneId => new ZoneId(_zoneId);
        public string ZoneDisplayName => _zoneDisplayName;
        public int StableTargetId => CoopEconomyTargetId.FromZoneId(ZoneId);
        public int CostSp => _costSp;
        public bool IsUnlocked { get; private set; }
        public NavMeshObstacle NavMeshObstacle
        {
            get
            {
                CacheBarrierComponents();
                return _navMeshObstacle;
            }
        }
        public bool IsNavMeshCarvingActive =>
            _navMeshObstacle != null &&
            _navMeshObstacle.enabled &&
            _navMeshObstacle.carving &&
            (_doorBarrierRoot == null || _doorBarrierRoot.activeInHierarchy);

        private void Awake()
        {
            CacheBarrierComponents();
        }

        private void CacheBarrierComponents()
        {
            if (_barrierComponentsCached)
                return;
            _barrierComponentsCached = true;

            GameObject searchRoot = _doorBarrierRoot != null ? _doorBarrierRoot : gameObject;
            _navMeshObstacle = searchRoot.GetComponent<NavMeshObstacle>();
            if (_navMeshObstacle == null)
                _navMeshObstacle = searchRoot.GetComponentInChildren<NavMeshObstacle>(true);
            if (_navMeshObstacle == null && _doorBarrierRoot != null)
                _navMeshObstacle = GetComponent<NavMeshObstacle>();

            _barrierCollider = searchRoot.GetComponent<Collider>();
            if (_barrierCollider == null)
                _barrierCollider = searchRoot.GetComponentInChildren<Collider>(true);

            _barrierRenderers = searchRoot.GetComponentsInChildren<Renderer>(true);
        }

        public void ApplyAuthoritativeState(bool unlocked)
        {
            CacheBarrierComponents();
            IsUnlocked = unlocked;
            _hasCachedPrompt = false;

            if (unlocked)
            {
                if (_navMeshObstacle != null)
                {
                    _navMeshObstacle.carving = false;
                    _navMeshObstacle.enabled = false;
                }

                if (_doorBarrierRoot != null)
                {
                    _doorBarrierRoot.SetActive(false);
                }
                else
                {
                    if (_barrierCollider != null)
                        _barrierCollider.enabled = false;
                    if (_barrierRenderers != null)
                    {
                        for (int i = 0; i < _barrierRenderers.Length; i++)
                        {
                            if (_barrierRenderers[i] != null)
                                _barrierRenderers[i].enabled = false;
                        }
                    }
                }
            }
            else
            {
                if (_doorBarrierRoot != null)
                {
                    _doorBarrierRoot.SetActive(true);
                }
                else
                {
                    if (_barrierCollider != null)
                        _barrierCollider.enabled = true;
                    if (_barrierRenderers != null)
                    {
                        for (int i = 0; i < _barrierRenderers.Length; i++)
                        {
                            if (_barrierRenderers[i] != null)
                                _barrierRenderers[i].enabled = true;
                        }
                    }
                }

                if (_navMeshObstacle != null)
                {
                    _navMeshObstacle.enabled = true;
                    _navMeshObstacle.carving = true;
                    _navMeshObstacle.carveOnlyStationary = false;
                }
            }
        }

        public void ApplyAuthoritativeUnlock() => ApplyAuthoritativeState(true);

        public void ResetLockState() => ApplyAuthoritativeState(false);

        public void Configure(string zoneId, string displayName, int costSp, GameObject barrierRoot)
        {
            _zoneId = zoneId;
            _zoneDisplayName = displayName;
            _costSp = costSp;
            _doorBarrierRoot = barrierRoot;
            _hasCachedPrompt = false;
            _barrierComponentsCached = false;
            CacheBarrierComponents();
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            return !IsUnlocked && match != null && match.GetLocalLedger().SignalPoints >= CostSp;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            bool unlocked = IsUnlocked;
            bool affordable = match == null || match.GetLocalLedger().SignalPoints >= CostSp;
            if (!_hasCachedPrompt || _cachedUnlocked != unlocked || _cachedAffordable != affordable)
            {
                _hasCachedPrompt = true;
                _cachedUnlocked = unlocked;
                _cachedAffordable = affordable;
                _cachedPrompt = unlocked
                    ? $"{_zoneDisplayName} Unlocked"
                    : (affordable
                        ? $"[E] Open {_zoneDisplayName}  ({CostSp} SP)"
                        : $"Open {_zoneDisplayName} [NEED {CostSp} SP]");
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (IsUnlocked || match == null) return false;
            if (!match.TryUnlockZoneDoor(ZoneId, _zoneDisplayName, _costSp))
                return false;

            ApplyAuthoritativeState(true);
            return true;
        }
    }
}
