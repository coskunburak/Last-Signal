using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S025 Pre-warmed 40-Zombie Client Puppet Pool &amp; Snapshot Sync Coordinator (WP-02 / WP-03 / WP-05).
    /// Subscribes to <see cref="CoopSnapshotReceiver.SnapshotAccepted"/> and
    /// <see cref="CoopWeaponNetworkBridge.LimbSeverReceived"/>, maintains a slewed server clock,
    /// drives up to 40 pooled <see cref="CoopRemoteZombiePuppet"/> instances with 0 B/frame steady-state GC,
    /// and guarantees zero NavMeshAgents or host AI scripts on non-server clients.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombiePoolManager : MonoBehaviour
    {
        private const double MaxClockSnapErrorSeconds = 0.50;
        private const double ClockDriftSlewFactor = 0.15;

        private CoopRemoteZombiePuppet[] _puppets = Array.Empty<CoopRemoteZombiePuppet>();
        private int[] _expiredSlotScratch = Array.Empty<int>();
        private readonly CoopZombieAgent[] _pooledHostAgents = new CoopZombieAgent[CoopRemoteZombieInterpolationConstants.PreWarmedPoolCapacity];
        private int _pooledHostAgentCount;
        private CoopZombiePoolTracker _tracker;
        private GameObject _poolRoot;

        private CoopSnapshotReceiver _snapshotReceiver;
        private CoopWeaponNetworkBridge _weaponBridge;
        private CoopPolygonThemeCatalog _themeCatalog;
        private CoopVfxPoolManager _vfxPoolManager;
        private CoopSeveredLimbPool _severedLimbPool;

        private bool _isSnapshotSubscribed;
        private bool _isWeaponBridgeSubscribed;
        private bool _isPrewarmed;
        private bool _hasServerTimeAnchor;
        private double _estimatedServerTime;
        private bool _acceptSnapshots = true;
        private int _missingDespawnGraceTicks = CoopRemoteZombieInterpolationConstants.MissingSnapshotDespawnGraceTicks;

        public int PoolCapacity { get; private set; } = CoopRemoteZombieInterpolationConstants.PreWarmedPoolCapacity;
        public int PooledHostAgentCount => _pooledHostAgentCount;
        public bool IsPrewarmed => _isPrewarmed;
        public bool AcceptSnapshots => _acceptSnapshots;
        public int ActiveZombiePuppetCount => _tracker != null ? _tracker.ActiveCount : 0;
        public int FreePuppetSlotCount => _tracker != null ? _tracker.FreeCount : 0;
        public long TotalAcquires => _tracker != null ? _tracker.TotalAcquires : 0L;
        public long TotalRecycles => _tracker != null ? _tracker.TotalRecycles : 0L;
        public long TotalEvictions => _tracker != null ? _tracker.TotalEvictions : 0L;
        public long TotalLimbSeverRpcsApplied { get; private set; }
        public double EstimatedServerTime => _estimatedServerTime;
        public bool HasServerTimeAnchor => _hasServerTimeAnchor;
        public uint LastProcessedSnapshotTick { get; private set; }
        public CoopSnapshotReceiver BoundSnapshotReceiver => _snapshotReceiver;
        public CoopWeaponNetworkBridge BoundWeaponBridge => _weaponBridge;
        public int MissingDespawnGraceTicks
        {
            get => _missingDespawnGraceTicks;
            set => _missingDespawnGraceTicks = Mathf.Max(1, value);
        }

        public void Prewarm(
            CoopPolygonThemeCatalog themeCatalog = null,
            CoopVfxPoolManager vfxPoolManager = null,
            CoopSeveredLimbPool severedLimbPool = null,
            int poolCapacity = CoopRemoteZombieInterpolationConstants.PreWarmedPoolCapacity)
        {
            if (themeCatalog != null)
                _themeCatalog = themeCatalog;
            if (vfxPoolManager != null)
                _vfxPoolManager = vfxPoolManager;
            if (severedLimbPool != null)
                _severedLimbPool = severedLimbPool;

            int resolvedCapacity = Mathf.Clamp(poolCapacity, 1, CoopSnapshotCodec.MaxZombies);
            if (_isPrewarmed && PoolCapacity == resolvedCapacity && _puppets.Length == resolvedCapacity)
                return;

            DestroyPoolHierarchy();

            PoolCapacity = resolvedCapacity;
            _tracker = new CoopZombiePoolTracker(PoolCapacity);
            _puppets = new CoopRemoteZombiePuppet[PoolCapacity];
            _expiredSlotScratch = new int[PoolCapacity];

            _poolRoot = new GameObject("RemoteZombiePoolRoot");
            _poolRoot.transform.SetParent(transform, false);

            for (int i = 0; i < PoolCapacity; i++)
            {
                var puppetGo = new GameObject("RemoteZombiePuppet_" + i);
                puppetGo.transform.SetParent(_poolRoot.transform, false);
                CoopRemoteZombiePuppet puppet = puppetGo.AddComponent<CoopRemoteZombiePuppet>();
                puppet.InitializeForPool(i, _themeCatalog, _vfxPoolManager, _severedLimbPool);
                _puppets[i] = puppet;
            }

            _isPrewarmed = true;
        }

        public void Bind(
            CoopSnapshotReceiver receiver,
            CoopWeaponNetworkBridge weaponBridge,
            CoopPolygonThemeCatalog themeCatalog = null,
            CoopVfxPoolManager vfxPoolManager = null,
            CoopSeveredLimbPool severedLimbPool = null,
            bool acceptSnapshots = true,
            int poolCapacity = CoopRemoteZombieInterpolationConstants.PreWarmedPoolCapacity)
        {
            if (!ReferenceEquals(_snapshotReceiver, receiver))
            {
                UnsubscribeSnapshotReceiver();
                _snapshotReceiver = receiver;
                _hasServerTimeAnchor = false;
                _estimatedServerTime = 0.0;
                LastProcessedSnapshotTick = 0u;
            }

            if (!ReferenceEquals(_weaponBridge, weaponBridge))
            {
                UnsubscribeWeaponBridge();
                _weaponBridge = weaponBridge;
            }

            _themeCatalog = themeCatalog ?? _themeCatalog;
            _vfxPoolManager = vfxPoolManager ?? _vfxPoolManager;
            _severedLimbPool = severedLimbPool ?? _severedLimbPool;

            Prewarm(_themeCatalog, _vfxPoolManager, _severedLimbPool, poolCapacity);
            SetAcceptSnapshots(acceptSnapshots);
            SubscribeEvents();
        }

        public void SetAcceptSnapshots(bool acceptSnapshots)
        {
            _acceptSnapshots = acceptSnapshots;
            if (!acceptSnapshots)
                RecycleAllPuppets();
        }

        public void Unbind()
        {
            UnsubscribeSnapshotReceiver();
            UnsubscribeWeaponBridge();
            _snapshotReceiver = null;
            _weaponBridge = null;
            _hasServerTimeAnchor = false;
            _estimatedServerTime = 0.0;
            LastProcessedSnapshotTick = 0u;
        }

        public void IngestZombieSnapshotBatch(uint serverTick, IReadOnlyList<ZombieReplicationState> zombies)
        {
            if (!_acceptSnapshots || serverTick == 0u)
                return;

            using (CoopProfilerMarkers.RemoteZombiePoolSync.Auto())
            {
                if (!_isPrewarmed)
                    Prewarm(_themeCatalog, _vfxPoolManager, _severedLimbPool, PoolCapacity);

                double snapshotTime = serverTick * CoopSnapshotCodec.FixedTickStepSecondsDouble;
                if (!_hasServerTimeAnchor)
                {
                    _hasServerTimeAnchor = true;
                    _estimatedServerTime = snapshotTime;
                }
                else
                {
                    double error = snapshotTime - _estimatedServerTime;
                    if (Math.Abs(error) > MaxClockSnapErrorSeconds)
                        _estimatedServerTime = snapshotTime;
                    else if (Math.Abs(error) > 0.005)
                        _estimatedServerTime += error * ClockDriftSlewFactor;
                }

                LastProcessedSnapshotTick = serverTick;
                _tracker.BeginSnapshotSweep();

                if (zombies != null)
                {
                    int count = zombies.Count < PoolCapacity ? zombies.Count : PoolCapacity;
                    for (int i = 0; i < count; i++)
                    {
                        ZombieReplicationState raw = zombies[i];
                        ZombieSnapshotEntry entry = raw.ToEntry();

                        if (!_tracker.AcquireOrGetSlot(entry.EntityId, serverTick, out int slotIdx, out bool isNewAssignment, out int evictedEntityId))
                            continue;

                        CoopRemoteZombiePuppet puppet = _puppets[slotIdx];
                        if (puppet == null)
                            continue;

                        if (isNewAssignment || evictedEntityId != 0)
                        {
                            puppet.ResetForPool();
                            puppet.ActivateForEntity(entry.EntityId, entry.Archetype);
                        }

                        puppet.PushSnapshot(serverTick, in entry);
                        _tracker.MarkSlotSeen(slotIdx, serverTick, entry.IsDead);
                    }
                }

                int expiredCount = _tracker.CollectExpiredSlots(_missingDespawnGraceTicks, new Span<int>(_expiredSlotScratch));
                for (int i = 0; i < expiredCount; i++)
                {
                    int expiredSlot = _expiredSlotScratch[i];
                    CoopRemoteZombiePuppet puppet = _puppets[expiredSlot];
                    puppet?.ResetForPool();
                    _tracker.ReleaseSlot(expiredSlot, out _);
                }
            }
        }

        public void ForceInterpolateAll(double renderTime, bool? reducedGoreOverride = null)
        {
            if (!_isPrewarmed)
                return;

            bool reducedGore = reducedGoreOverride ?? CoopGoreSettings.ReducedGoreEnabled;
            for (int i = 0; i < _puppets.Length; i++)
            {
                CoopRemoteZombiePuppet puppet = _puppets[i];
                if (puppet != null && puppet.IsActivated)
                    puppet.Interpolate(renderTime, reducedGore);
            }
        }

        public bool TryGetActivePuppet(int entityId, out CoopRemoteZombiePuppet puppet)
        {
            if (_tracker != null && _tracker.TryFindSlot(entityId, out int slotIndex) &&
                slotIndex >= 0 && slotIndex < _puppets.Length)
            {
                CoopRemoteZombiePuppet candidate = _puppets[slotIndex];
                if (candidate != null && candidate.IsActivated)
                {
                    puppet = candidate;
                    return true;
                }
            }

            puppet = null;
            return false;
        }

        public CoopRemoteZombiePuppet GetSlotPuppet(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _puppets.Length)
                return null;
            return _puppets[slotIndex];
        }

        public bool RecycleEntity(int entityId)
        {
            if (_tracker == null || !_tracker.TryFindSlot(entityId, out int slotIndex))
                return false;

            if (slotIndex >= 0 && slotIndex < _puppets.Length)
                _puppets[slotIndex]?.ResetForPool();

            return _tracker.ReleaseSlot(slotIndex, out _);
        }

        public void RecycleAllPuppets()
        {
            if (_puppets != null)
            {
                for (int i = 0; i < _puppets.Length; i++)
                    _puppets[i]?.ResetForPool();
            }

            _tracker?.ResetAll();
            _hasServerTimeAnchor = false;
            _estimatedServerTime = 0.0;
            LastProcessedSnapshotTick = 0u;
        }

        public int CountNavMeshAgentsInPool()
        {
            int count = 0;
            for (int i = 0; i < _puppets.Length; i++)
            {
                CoopRemoteZombiePuppet puppet = _puppets[i];
                if (puppet != null && puppet.GetComponentInChildren<NavMeshAgent>(true) != null)
                    count++;
            }
            return count;
        }

        public int CountPuppetsWithHostAiComponents()
        {
            int count = 0;
            for (int i = 0; i < _puppets.Length; i++)
            {
                CoopRemoteZombiePuppet puppet = _puppets[i];
                if (puppet != null && !puppet.HasZeroHostAiComponents)
                    count++;
            }
            return count;
        }

        public int CountActiveCrawlers()
        {
            int count = 0;
            for (int i = 0; i < _puppets.Length; i++)
            {
                CoopRemoteZombiePuppet puppet = _puppets[i];
                if (puppet != null && puppet.IsActivated && puppet.IsCrawler && !puppet.IsDead)
                    count++;
            }
            return count;
        }

        public int CountHeadPoppedPuppets()
        {
            int count = 0;
            for (int i = 0; i < _puppets.Length; i++)
            {
                CoopRemoteZombiePuppet puppet = _puppets[i];
                if (puppet != null && puppet.IsActivated && puppet.IsHeadPopped)
                    count++;
            }
            return count;
        }

        private void Update()
        {
            if (!_acceptSnapshots || !_hasServerTimeAnchor || !_isPrewarmed)
                return;

            _estimatedServerTime += Time.deltaTime;
            bool reducedGore = CoopGoreSettings.ReducedGoreEnabled;

            for (int i = 0; i < _puppets.Length; i++)
            {
                CoopRemoteZombiePuppet puppet = _puppets[i];
                if (puppet == null || !puppet.IsActivated)
                    continue;

                puppet.Interpolate(_estimatedServerTime, reducedGore);

                if (puppet.IsDead &&
                    puppet.DeadElapsedSeconds(_estimatedServerTime) >= CoopRemoteZombieInterpolationConstants.DeadCorpseHoldSeconds)
                {
                    puppet.ResetForPool();
                    _tracker.ReleaseSlot(i, out _);
                }
            }
        }

        private void HandleSnapshotAccepted(
            uint serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            IngestZombieSnapshotBatch(serverTick, zombies);
        }

        private void HandleLimbSeverReceived(LimbSeverPacket sever)
        {
            if (!_acceptSnapshots || !_isPrewarmed)
                return;

            if (TryGetActivePuppet(sever.EntityId, out CoopRemoteZombiePuppet puppet))
            {
                puppet.ApplyLimbSeverPacket(in sever, CoopGoreSettings.ReducedGoreEnabled);
                TotalLimbSeverRpcsApplied++;
            }
        }

        private void SubscribeEvents()
        {
            if (_snapshotReceiver != null && !_isSnapshotSubscribed)
            {
                _snapshotReceiver.SnapshotAccepted += HandleSnapshotAccepted;
                _isSnapshotSubscribed = true;
            }

            if (_weaponBridge != null && !_isWeaponBridgeSubscribed)
            {
                _weaponBridge.LimbSeverReceived += HandleLimbSeverReceived;
                _isWeaponBridgeSubscribed = true;
            }
        }

        private void UnsubscribeSnapshotReceiver()
        {
            if (_snapshotReceiver != null && _isSnapshotSubscribed)
                _snapshotReceiver.SnapshotAccepted -= HandleSnapshotAccepted;
            _isSnapshotSubscribed = false;
        }

        private void UnsubscribeWeaponBridge()
        {
            if (_weaponBridge != null && _isWeaponBridgeSubscribed)
                _weaponBridge.LimbSeverReceived -= HandleLimbSeverReceived;
            _isWeaponBridgeSubscribed = false;
        }

        public bool ReturnZombieAgentToPool(CoopZombieAgent agent)
        {
            if (agent == null)
                return false;

            agent.ResetForPool();

            for (int i = 0; i < _pooledHostAgentCount; i++)
            {
                if (ReferenceEquals(_pooledHostAgents[i], agent))
                    return true;
            }

            if (_pooledHostAgentCount >= _pooledHostAgents.Length)
                CompactPooledHostAgents();

            if (_pooledHostAgentCount >= _pooledHostAgents.Length)
                return false;

            Transform poolParent = _poolRoot != null ? _poolRoot.transform : transform;
            agent.transform.SetParent(poolParent, false);
            _pooledHostAgents[_pooledHostAgentCount++] = agent;
            return true;
        }

        public bool TryAcquirePooledHostAgent(out CoopZombieAgent agent)
        {
            while (_pooledHostAgentCount > 0)
            {
                int idx = --_pooledHostAgentCount;
                CoopZombieAgent candidate = _pooledHostAgents[idx];
                _pooledHostAgents[idx] = null;
                if (candidate == null)
                    continue;

                candidate.gameObject.SetActive(true);
                agent = candidate;
                return true;
            }

            agent = null;
            return false;
        }

        private void CompactPooledHostAgents()
        {
            int writeIdx = 0;
            for (int i = 0; i < _pooledHostAgentCount; i++)
            {
                CoopZombieAgent entry = _pooledHostAgents[i];
                if (entry != null)
                    _pooledHostAgents[writeIdx++] = entry;
            }

            for (int i = writeIdx; i < _pooledHostAgentCount; i++)
                _pooledHostAgents[i] = null;

            _pooledHostAgentCount = writeIdx;
        }

        private void ClearPooledHostAgents()
        {
            for (int i = 0; i < _pooledHostAgentCount; i++)
                _pooledHostAgents[i] = null;
            _pooledHostAgentCount = 0;
        }

        private void DestroyPoolHierarchy()
        {
            ClearPooledHostAgents();
            if (_poolRoot != null)
            {
                if (Application.isPlaying)
                    Destroy(_poolRoot);
                else
                    DestroyImmediate(_poolRoot);
                _poolRoot = null;
            }

            _puppets = Array.Empty<CoopRemoteZombiePuppet>();
            _expiredSlotScratch = Array.Empty<int>();
            _tracker = null;
            _isPrewarmed = false;
        }

        private void OnEnable()
        {
            SubscribeEvents();
        }

        private void OnDisable()
        {
            Unbind();
            RecycleAllPuppets();
        }

        private void OnDestroy()
        {
            Unbind();
            RecycleAllPuppets();
            ClearPooledHostAgents();
            DestroyPoolHierarchy();
        }
    }
}
