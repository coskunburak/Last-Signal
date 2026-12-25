using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopActiveRagdollBudgetManager : MonoBehaviour
    {
        private struct ActiveRagdollSlot
        {
            public CoopZombieActiveRagdollBridge Bridge;
            public bool Occupied;
            public bool IsLethal;
            public float ActivatedTime;
            public float LastDistanceMeters;
            public float LethalElapsedSeconds;
            public uint Sequence;
        }

        public static CoopActiveRagdollBudgetManager Instance { get; private set; }

        public int ActiveCount => _activeCount;
        public int MaxCapacity => ActiveRagdollReactionDomain.MaxConcurrentActiveRagdolls;
        public int TotalSleptRagdolls => _totalSleptRagdolls;
        public ActiveRagdollReactionDomain Domain => _domain;

        private readonly ActiveRagdollSlot[] _slots = new ActiveRagdollSlot[ActiveRagdollReactionDomain.MaxConcurrentActiveRagdolls];
        private readonly ActiveRagdollReactionDomain _domain = new ActiveRagdollReactionDomain();

        private int _activeCount;
        private int _totalSleptRagdolls;
        private uint _sequenceCounter;
        private int _ringCursor;
        private static bool _layerIsolationConfigured;

        public static CoopActiveRagdollBudgetManager EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            GameObject go = new GameObject("CoopActiveRagdollBudgetManager");
            Instance = go.AddComponent<CoopActiveRagdollBudgetManager>();
            return Instance;
        }

        public static void ConfigureRagdollLayerIsolation()
        {
            if (_layerIsolationConfigured)
                return;

            int zombieRagdollLayer = LayerMask.NameToLayer("ZombieRagdoll");
            if (zombieRagdollLayer >= 0)
            {
                Physics.IgnoreLayerCollision(zombieRagdollLayer, zombieRagdollLayer, true);

                int enemyHitRegionLayer = LayerMask.NameToLayer("EnemyHitRegion");
                if (enemyHitRegionLayer >= 0)
                    Physics.IgnoreLayerCollision(zombieRagdollLayer, enemyHitRegionLayer, true);
            }

            _layerIsolationConfigured = true;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            ConfigureRagdollLayerIsolation();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            TickBudget(Time.deltaTime, Time.time);
        }

        public bool TryEvaluateAndAcquireSlot(
            CoopZombieActiveRagdollBridge bridge,
            RagdollHitZone zone,
            RagdollCaliberClass caliber,
            bool isLethal,
            float distanceToPlayerMeters,
            float nowSeconds,
            out RagdollImpulseCommand command)
        {
            if (bridge == null)
            {
                command = default;
                return false;
            }

            int existingIndex = FindSlotIndex(bridge);
            int effectiveActiveCount = existingIndex >= 0 ? Mathf.Max(0, _activeCount - 1) : _activeCount;

            command = _domain.EvaluateHit(
                zone,
                caliber,
                isLethal,
                effectiveActiveCount,
                bridge.GetTimeSinceLastHit(nowSeconds),
                distanceToPlayerMeters);

            if (!command.Accepted)
                return false;

            if (existingIndex >= 0)
            {
                if (isLethal && !_slots[existingIndex].IsLethal)
                    _slots[existingIndex].LethalElapsedSeconds = 0f;

                _slots[existingIndex].IsLethal |= isLethal;
                _slots[existingIndex].ActivatedTime = nowSeconds;
                _slots[existingIndex].LastDistanceMeters = distanceToPlayerMeters;
                _slots[existingIndex].Sequence = ++_sequenceCounter;
                return true;
            }

            int targetIndex = FindFreeSlotFromCursor();
            if (targetIndex < 0)
            {
                targetIndex = SelectStealVictimSlot();
                if (targetIndex < 0)
                {
                    command = default;
                    return false;
                }

                CoopZombieActiveRagdollBridge victim = _slots[targetIndex].Bridge;
                ClearSlot(targetIndex);
                if (victim != null)
                    victim.ForceRetireFromBudget();
            }

            _slots[targetIndex] = new ActiveRagdollSlot
            {
                Bridge = bridge,
                Occupied = true,
                IsLethal = isLethal,
                ActivatedTime = nowSeconds,
                LastDistanceMeters = distanceToPlayerMeters,
                LethalElapsedSeconds = 0f,
                Sequence = ++_sequenceCounter
            };

            _ringCursor = (targetIndex + 1) % _slots.Length;
            RecalculateActiveCount();
            return true;
        }

        public void ReleaseBridge(CoopZombieActiveRagdollBridge bridge)
        {
            if (bridge == null)
                return;

            int index = FindSlotIndex(bridge);
            if (index >= 0)
            {
                ClearSlot(index);
                RecalculateActiveCount();
            }
        }

        public void TickBudget(float deltaTime, float nowSeconds)
        {
            float clampedDt = Mathf.Max(0f, deltaTime);
            bool changed = false;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Occupied)
                    continue;

                CoopZombieActiveRagdollBridge bridge = _slots[i].Bridge;
                if (bridge == null || !bridge.isActiveAndEnabled)
                {
                    ClearSlot(i);
                    changed = true;
                    continue;
                }

                if (_slots[i].IsLethal)
                {
                    _slots[i].LethalElapsedSeconds += clampedDt;
                    if (ActiveRagdollReactionDomain.ShouldSleepLethalRagdoll(_slots[i].LethalElapsedSeconds))
                    {
                        ClearSlot(i);
                        _totalSleptRagdolls++;
                        bridge.EnterRagdollSleep();
                        changed = true;
                    }
                }
                else if (!bridge.IsPartialRagdollActive)
                {
                    ClearSlot(i);
                    changed = true;
                }
            }

            if (changed)
                RecalculateActiveCount();
        }

        public void ResetAll()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Occupied)
                    continue;

                CoopZombieActiveRagdollBridge bridge = _slots[i].Bridge;
                ClearSlot(i);
                if (bridge != null)
                    bridge.ForceRetireFromBudget();
            }

            _activeCount = 0;
            _totalSleptRagdolls = 0;
            _ringCursor = 0;
            _sequenceCounter = 0;
        }

        private int FindSlotIndex(CoopZombieActiveRagdollBridge bridge)
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Occupied && _slots[i].Bridge == bridge)
                    return i;
            }

            return -1;
        }

        private int FindFreeSlotFromCursor()
        {
            for (int offset = 0; offset < _slots.Length; offset++)
            {
                int index = (_ringCursor + offset) % _slots.Length;
                if (!_slots[index].Occupied)
                    return index;
            }

            return -1;
        }

        private int SelectStealVictimSlot()
        {
            int bestNonLethalIndex = -1;
            float farthestNonLethalDistance = -1f;
            uint oldestNonLethalSeq = uint.MaxValue;

            int oldestLethalIndex = -1;
            uint oldestLethalSeq = uint.MaxValue;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Occupied)
                    continue;

                if (!_slots[i].IsLethal)
                {
                    float dist = _slots[i].LastDistanceMeters;
                    uint seq = _slots[i].Sequence;
                    if (bestNonLethalIndex < 0 ||
                        dist > farthestNonLethalDistance ||
                        (Mathf.Approximately(dist, farthestNonLethalDistance) && seq < oldestNonLethalSeq))
                    {
                        bestNonLethalIndex = i;
                        farthestNonLethalDistance = dist;
                        oldestNonLethalSeq = seq;
                    }
                }
                else if (oldestLethalIndex < 0 || _slots[i].Sequence < oldestLethalSeq)
                {
                    oldestLethalIndex = i;
                    oldestLethalSeq = _slots[i].Sequence;
                }
            }

            return bestNonLethalIndex >= 0 ? bestNonLethalIndex : oldestLethalIndex;
        }

        private void ClearSlot(int index)
        {
            _slots[index] = default;
        }

        private void RecalculateActiveCount()
        {
            int count = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Occupied)
                    count++;
            }

            _activeCount = count;
        }
    }
}
