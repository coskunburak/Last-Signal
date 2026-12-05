using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using Unity.Profiling;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Host-only 4-bucket 10 Hz time-sliced AI scheduler for Co-op Zombies (S013 WP-03 &amp; WP-06).
    /// Zero per-frame GC allocations across up to 40 active zombie agents.
    /// </summary>
    public sealed class CoopWaveSpawnDirector : MonoBehaviour
    {
        public const int BucketCount = BalanceCatalog.AiTimeSliceBucketCount;
        public const float BucketSliceIntervalSeconds = 1f / (BalanceCatalog.AiTimeSliceTickHz * BucketCount);

        private static readonly ProfilerMarker TimeSliceBucketMarker =
            new ProfilerMarker("LastSignal.AI.TimeSlicedBucket");

        private readonly List<CoopZombieAgent> _activeAgents = new List<CoopZombieAgent>(WaveDirectorDomain.MaxActiveCap);
        private readonly List<CoopNoiseDecoyThrowable> _activeDecoys = new List<CoopNoiseDecoyThrowable>(4);
        private readonly int[] _bucketTickCounts = new int[BucketCount];

        private ICoopGameplayNoiseBridge _noiseBridge;
        private float _accumulator;
        private float _strandedMonitorTimer;
        private int _currentBucket;
        private int _lastManualStepFrame = -1;
        private int _lastManualStrandedStepFrame = -1;

        public bool IsHostAuthority { get; private set; } = true;
        public int ActiveZombieCount => _activeAgents.Count;
        public int ActiveDecoyCount => _activeDecoys.Count;
        public IReadOnlyList<CoopZombieAgent> ActiveAgents => _activeAgents;
        public int TotalTimeSliceTicksExecuted { get; private set; }
        public int StrandedRequeueCount { get; private set; }
        public int CurrentBucket => _currentBucket;

        private void OnDisable()
        {
            ClearAll();
        }

        private void OnDestroy()
        {
            ClearAll();
        }

        public void SetNoiseBridge(ICoopGameplayNoiseBridge bridge)
        {
            _noiseBridge = bridge;
        }

        public void ConfigureAuthority(bool isHost)
        {
            IsHostAuthority = isHost;
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                CoopZombieAgent agent = _activeAgents[i];
                if (agent != null)
                    agent.SetHostAuthority(isHost);
            }
        }

        public int GetBucketTickCount(int bucket)
        {
            if (bucket < 0 || bucket >= BucketCount)
                return 0;
            return _bucketTickCounts[bucket];
        }

        public void RegisterAgent(CoopZombieAgent agent)
        {
            if (agent == null)
                return;

            for (int i = 0; i < _activeAgents.Count; i++)
            {
                if (ReferenceEquals(_activeAgents[i], agent))
                    return;
            }

            _activeAgents.Add(agent);
            if (agent.IsHostAuthority != IsHostAuthority)
                agent.SetHostAuthority(IsHostAuthority);
            _noiseBridge?.RegisterZombieAgent(agent);
        }

        public void UnregisterAgent(CoopZombieAgent agent)
        {
            if (agent == null)
                return;

            for (int i = _activeAgents.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_activeAgents[i], agent))
                {
                    _activeAgents.RemoveAt(i);
                    _noiseBridge?.UnregisterZombieAgent(agent);
                    return;
                }
            }
        }

        public void RegisterActiveDecoy(CoopNoiseDecoyThrowable decoy)
        {
            if (decoy == null)
                return;

            for (int i = 0; i < _activeDecoys.Count; i++)
            {
                if (ReferenceEquals(_activeDecoys[i], decoy))
                    return;
            }

            _activeDecoys.Add(decoy);
        }

        public void UnregisterActiveDecoy(CoopNoiseDecoyThrowable decoy)
        {
            if (decoy == null)
                return;

            for (int i = _activeDecoys.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_activeDecoys[i], decoy))
                {
                    _activeDecoys.RemoveAt(i);
                    return;
                }
            }
        }

        public CoopNoiseDecoyThrowable GetPrimaryActiveDecoy()
        {
            CoopNoiseDecoyThrowable primary = null;
            for (int i = _activeDecoys.Count - 1; i >= 0; i--)
            {
                CoopNoiseDecoyThrowable decoy = _activeDecoys[i];
                if (decoy == null || decoy.HasDetonated)
                {
                    _activeDecoys.RemoveAt(i);
                    continue;
                }

                if (decoy.HasLanded && decoy.HasNavMeshLurePoint && decoy.DomainState.IsActive)
                    primary = decoy;
            }

            return primary;
        }

        public bool TryGetNearestActiveDecoy(Vector3 zombiePos, ZombieArchetype archetype, out Vector3 lurePos)
        {
            lurePos = default;
            if (!NoiseDecoyDomainState.CanAttractArchetype(archetype) || _activeDecoys.Count == 0)
                return false;

            Vec3 zVec = new Vec3(zombiePos.x, zombiePos.y, zombiePos.z);
            float bestDistSq = float.MaxValue;
            bool found = false;

            for (int i = _activeDecoys.Count - 1; i >= 0; i--)
            {
                CoopNoiseDecoyThrowable decoy = _activeDecoys[i];
                if (decoy == null || decoy.HasDetonated)
                {
                    _activeDecoys.RemoveAt(i);
                    continue;
                }

                if (!decoy.HasLanded || !decoy.HasNavMeshLurePoint || !decoy.DomainState.IsActive)
                    continue;

                Vector3 decoyPos = decoy.LurePosition;
                Vec3 dVec = new Vec3(decoyPos.x, decoyPos.y, decoyPos.z);
                if (!NoiseDecoyDomainState.IsWithinLureRadius(dVec, zVec))
                    continue;

                Vector3 delta = decoyPos - zombiePos;
                float distSq = delta.x * delta.x + delta.y * delta.y + delta.z * delta.z;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    lurePos = decoyPos;
                    found = true;
                }
            }

            return found;
        }

        public int ApplyHowlerSpeedBuffInRadius(
            Vector3 origin,
            float radiusMeters,
            float speedMultiplier,
            float durationSeconds,
            int sourceEntityId = 0)
        {
            float radiusSq = radiusMeters * radiusMeters;
            int buffedCount = 0;

            for (int i = 0; i < _activeAgents.Count; i++)
            {
                CoopZombieAgent agent = _activeAgents[i];
                if (agent == null || agent.IsDead || agent.EntityId == sourceEntityId)
                    continue;

                Vector3 delta = agent.transform.position - origin;
                if (delta.sqrMagnitude > radiusSq)
                    continue;

                CoopArchetypeBehaviors behaviors = agent.ArchetypeBehaviors;
                if (behaviors != null)
                {
                    behaviors.ApplyHowlerSpeedBuff(speedMultiplier, durationSeconds);
                    buffedCount++;
                }
            }

            return buffedCount;
        }

        public void BroadcastAuditoryEvent(Vector3 position, float radiusMeters, float intensity, bool isReload)
        {
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                CoopZombieAgent agent = _activeAgents[i];
                if (agent == null || agent.IsDead || agent.Archetype != ZombieArchetype.Stalker)
                    continue;

                agent.ArchetypeBehaviors?.NotifyPlayerAuditoryEvent(position, radiusMeters, intensity, isReload);
            }
        }

        public void ClearAll()
        {
            if (_noiseBridge != null)
            {
                for (int i = 0; i < _activeAgents.Count; i++)
                {
                    if (_activeAgents[i] != null)
                        _noiseBridge.UnregisterZombieAgent(_activeAgents[i]);
                }
            }

            for (int i = _activeDecoys.Count - 1; i >= 0; i--)
            {
                if (i >= _activeDecoys.Count)
                    continue;

                CoopNoiseDecoyThrowable decoy = _activeDecoys[i];
                if (decoy != null)
                    decoy.ForceCancelAndRecycle();
            }

            _activeAgents.Clear();
            _activeDecoys.Clear();
            _accumulator = 0f;
            _strandedMonitorTimer = 0f;
            _currentBucket = 0;
            _lastManualStrandedStepFrame = -1;
            TotalTimeSliceTicksExecuted = 0;
            StrandedRequeueCount = 0;
            for (int i = 0; i < BucketCount; i++)
                _bucketTickCounts[i] = 0;
        }

        public void TickStrandedMonitor(
            float dt,
            Vector3 nearestLivingPlayerPos,
            bool hasLivingPlayer,
            CoopZombieMatchController match)
        {
            if (_lastManualStrandedStepFrame == Time.frameCount)
                return;

            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            float safeDt = Mathf.Min(dt, BalanceCatalog.StrandedMonitorIntervalSeconds);
            TickStrandedMonitorInternal(safeDt, nearestLivingPlayerPos, hasLivingPlayer, match);
        }

        public void ManualStepStrandedMonitorForTest(
            float dt,
            Vector3 nearestLivingPlayerPos,
            bool hasLivingPlayer,
            CoopZombieMatchController match)
        {
            _lastManualStrandedStepFrame = Time.frameCount;
            TickStrandedMonitorInternal(dt, nearestLivingPlayerPos, hasLivingPlayer, match);
        }

        private void TickStrandedMonitorInternal(
            float dt,
            Vector3 nearestLivingPlayerPos,
            bool hasLivingPlayer,
            CoopZombieMatchController match)
        {
            if (!IsHostAuthority || float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (match != null)
            {
                MatchPhase phase = match.Phase;
                bool isActiveCombat = phase == MatchPhase.Spawning ||
                                      phase == MatchPhase.Active ||
                                      phase == MatchPhase.BlackoutWave ||
                                      phase == MatchPhase.ExfilSiege;
                if (!isActiveCombat)
                    return;
            }

            _strandedMonitorTimer += dt;
            while (_strandedMonitorTimer >= BalanceCatalog.StrandedMonitorIntervalSeconds)
            {
                _strandedMonitorTimer -= BalanceCatalog.StrandedMonitorIntervalSeconds;

                for (int i = _activeAgents.Count - 1; i >= 0; i--)
                {
                    if (i >= _activeAgents.Count)
                        continue;

                    CoopZombieAgent agent = _activeAgents[i];
                    if (agent == null)
                    {
                        _activeAgents.RemoveAt(i);
                        continue;
                    }

                    if (!agent.isActiveAndEnabled || agent.IsDead)
                        continue;

                    if (agent.EvaluateStrandedSample(
                        BalanceCatalog.StrandedMonitorIntervalSeconds,
                        nearestLivingPlayerPos,
                        hasLivingPlayer))
                    {
                        StrandedRequeueCount++;
                        match?.RequeueZombie(agent);
                    }
                }
            }
        }

        public void StepTimeSlicedAi(float dt, Vector3 targetPos, bool hasValidTarget)
        {
            if (_lastManualStepFrame == Time.frameCount)
                return;

            StepTimeSlicedAiInternal(dt, targetPos, hasValidTarget);
        }

        public void ManualStepForTest(float dt, Vector3 targetPos, bool hasValidTarget)
        {
            _lastManualStepFrame = Time.frameCount;
            StepTimeSlicedAiInternal(dt, targetPos, hasValidTarget);
        }

        private void StepTimeSlicedAiInternal(float dt, Vector3 targetPos, bool hasValidTarget)
        {
            if (!IsHostAuthority)
                return;

            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            float safeDt = Mathf.Min(dt, 0.5f);
            _accumulator += safeDt;

            const float sliceDt = BucketSliceIntervalSeconds * BucketCount;
            while (_accumulator >= BucketSliceIntervalSeconds)
            {
                _accumulator -= BucketSliceIntervalSeconds;
                ExecuteBucket(_currentBucket, sliceDt, targetPos, hasValidTarget);
                _currentBucket = WaveDirectorDomain.AdvanceAiTimeSliceBucket(_currentBucket);
            }
        }

        private void ExecuteBucket(int bucket, float sliceDt, Vector3 targetPos, bool hasValidTarget)
        {
            using (TimeSliceBucketMarker.Auto())
            {
                _bucketTickCounts[bucket]++;
                TotalTimeSliceTicksExecuted++;

                for (int i = _activeAgents.Count - 1; i >= 0; i--)
                {
                    if (i >= _activeAgents.Count)
                        continue;

                    CoopZombieAgent agent = _activeAgents[i];
                    if (agent == null)
                    {
                        _activeAgents.RemoveAt(i);
                        continue;
                    }

                    if (!agent.isActiveAndEnabled || agent.IsDead || !agent.IsHostAuthority)
                        continue;

                    if (agent.TimeSliceBucket == bucket)
                    {
                        agent.ExecuteTimeSlicedHostTick(sliceDt, targetPos, hasValidTarget);
                        if (!agent.IsDead)
                            _noiseBridge?.SyncZombiePosition(agent);
                    }
                }
            }
        }
    }
}
