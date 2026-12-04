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
        private readonly int[] _bucketTickCounts = new int[BucketCount];

        private float _accumulator;
        private int _currentBucket;
        private int _lastManualStepFrame = -1;

        public bool IsHostAuthority { get; private set; } = true;
        public int ActiveZombieCount => _activeAgents.Count;
        public int TotalTimeSliceTicksExecuted { get; private set; }
        public int CurrentBucket => _currentBucket;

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
                    return;
                }
            }
        }

        public void ClearAll()
        {
            _activeAgents.Clear();
            _accumulator = 0f;
            _currentBucket = 0;
            TotalTimeSliceTicksExecuted = 0;
            for (int i = 0; i < BucketCount; i++)
                _bucketTickCounts[i] = 0;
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

                    if (agent.IsDead || !agent.IsHostAuthority)
                        continue;

                    if (agent.TimeSliceBucket == bucket)
                        agent.ExecuteTimeSlicedHostTick(sliceDt, targetPos, hasValidTarget);
                }
            }
        }
    }
}
