using System;
using System.Collections.Generic;
using UnityEngine;
using ZLinq;

namespace LastSignal.CoopZombies.Runtime
{
    public readonly struct CoopSpatialTarget
    {
        public readonly int EntityId;
        public readonly Vector3 Position;
        public readonly bool IsAlive;
        public readonly float CurrentHealth;

        public CoopSpatialTarget(int entityId, Vector3 position, bool isAlive, float currentHealth = 100f)
        {
            EntityId = entityId;
            Position = position;
            IsAlive = isAlive;
            CurrentHealth = currentHealth;
        }
    }

    /// <summary>
    /// Zero-allocation spatial target query service backed by Cysharp ZLinq (AsValueEnumerable)
    /// and caller-supplied Span buffers. Uses pre-allocated predicates and instance query state
    /// to prevent closure/delegate allocations on hot paths.
    /// </summary>
    public sealed class CoopZeroGcTargetQueryService
    {
        private const int DefaultVisitedCapacity = 64;
        private const int StackallocSortLimit = 128;

        private readonly Func<CoopSpatialTarget, bool> _aliveInRadiusPredicate;
        private readonly Func<CoopSpatialTarget, bool> _unvisitedJumpPredicate;
        private readonly Func<CoopZombieAgent, bool> _aliveAgentInRadiusPredicate;
        private readonly Func<CoopZombieAgent, bool> _unvisitedJumpAgentPredicate;

        private readonly int[] _visitedEntityIds = new int[DefaultVisitedCapacity];
        private float[] _sortScratch = new float[StackallocSortLimit];

        private Vector3 _queryOrigin;
        private float _queryRadiusSq;
        private int _excludedEntityId;
        private int _visitedCount;

        public CoopZeroGcTargetQueryService()
        {
            _aliveInRadiusPredicate = EvaluateAliveInRadius;
            _unvisitedJumpPredicate = EvaluateUnvisitedJumpCandidate;
            _aliveAgentInRadiusPredicate = EvaluateAliveAgentInRadius;
            _unvisitedJumpAgentPredicate = EvaluateUnvisitedJumpAgent;
        }

        public int QueryNearestAliveZombies(
            CoopSpatialTarget[] candidates,
            Vector3 origin,
            float maxRange,
            Span<CoopSpatialTarget> results)
        {
            if (candidates == null || candidates.Length == 0 || results.Length == 0 || maxRange < 0f)
                return 0;

            BeginRadiusQuery(origin, maxRange);
            Span<float> distSqBuffer = GetSortDistanceBuffer(results.Length);
            int count = 0;

            var filtered = candidates.AsValueEnumerable().Where(_aliveInRadiusPredicate);
            foreach (CoopSpatialTarget candidate in filtered)
            {
                InsertNearestTarget(
                    candidate,
                    SqrDistance(origin, candidate.Position),
                    results,
                    distSqBuffer,
                    ref count);
            }

            return count;
        }

        public int QueryNearestAliveZombies(
            List<CoopSpatialTarget> candidates,
            Vector3 origin,
            float maxRange,
            Span<CoopSpatialTarget> results)
        {
            if (candidates == null || candidates.Count == 0 || results.Length == 0 || maxRange < 0f)
                return 0;

            BeginRadiusQuery(origin, maxRange);
            Span<float> distSqBuffer = GetSortDistanceBuffer(results.Length);
            int count = 0;

            var filtered = candidates.AsValueEnumerable().Where(_aliveInRadiusPredicate);
            foreach (CoopSpatialTarget candidate in filtered)
            {
                InsertNearestTarget(
                    candidate,
                    SqrDistance(origin, candidate.Position),
                    results,
                    distSqBuffer,
                    ref count);
            }

            return count;
        }

        public int QueryNearestAliveZombies(
            CoopZombieAgent[] candidates,
            Vector3 origin,
            float maxRange,
            Span<CoopZombieAgent> results)
        {
            if (candidates == null || candidates.Length == 0 || results.Length == 0 || maxRange < 0f)
                return 0;

            BeginRadiusQuery(origin, maxRange);
            Span<float> distSqBuffer = GetSortDistanceBuffer(results.Length);
            int count = 0;

            var filtered = candidates.AsValueEnumerable().Where(_aliveAgentInRadiusPredicate);
            foreach (CoopZombieAgent candidate in filtered)
            {
                InsertNearestAgent(
                    candidate,
                    SqrDistance(origin, candidate.BodyWorldCenter),
                    results,
                    distSqBuffer,
                    ref count);
            }

            return count;
        }

        public int QueryNearestAliveZombies(
            List<CoopZombieAgent> candidates,
            Vector3 origin,
            float maxRange,
            Span<CoopZombieAgent> results)
        {
            if (candidates == null || candidates.Count == 0 || results.Length == 0 || maxRange < 0f)
                return 0;

            BeginRadiusQuery(origin, maxRange);
            Span<float> distSqBuffer = GetSortDistanceBuffer(results.Length);
            int count = 0;

            var filtered = candidates.AsValueEnumerable().Where(_aliveAgentInRadiusPredicate);
            foreach (CoopZombieAgent candidate in filtered)
            {
                InsertNearestAgent(
                    candidate,
                    SqrDistance(origin, candidate.BodyWorldCenter),
                    results,
                    distSqBuffer,
                    ref count);
            }

            return count;
        }

        public int QueryExplosionTargets(
            CoopSpatialTarget[] candidates,
            Vector3 origin,
            float explosionRadius,
            Span<CoopSpatialTarget> results)
        {
            if (candidates == null || candidates.Length == 0 || results.Length == 0 || explosionRadius < 0f)
                return 0;

            BeginRadiusQuery(origin, explosionRadius);
            int count = candidates
                .AsValueEnumerable()
                .Where(_aliveInRadiusPredicate)
                .Take(results.Length)
                .CopyTo(results);

            SortTargetsByDistance(results, count, origin);
            return count;
        }

        public int QueryExplosionTargets(
            List<CoopSpatialTarget> candidates,
            Vector3 origin,
            float explosionRadius,
            Span<CoopSpatialTarget> results)
        {
            if (candidates == null || candidates.Count == 0 || results.Length == 0 || explosionRadius < 0f)
                return 0;

            BeginRadiusQuery(origin, explosionRadius);
            int count = candidates
                .AsValueEnumerable()
                .Where(_aliveInRadiusPredicate)
                .Take(results.Length)
                .CopyTo(results);

            SortTargetsByDistance(results, count, origin);
            return count;
        }

        public int QueryExplosionTargets(
            CoopZombieAgent[] candidates,
            Vector3 origin,
            float explosionRadius,
            Span<CoopZombieAgent> results)
        {
            if (candidates == null || candidates.Length == 0 || results.Length == 0 || explosionRadius < 0f)
                return 0;

            BeginRadiusQuery(origin, explosionRadius);
            int count = candidates
                .AsValueEnumerable()
                .Where(_aliveAgentInRadiusPredicate)
                .Take(results.Length)
                .CopyTo(results);

            SortAgentsByDistance(results, count, origin);
            return count;
        }

        public int QueryExplosionTargets(
            List<CoopZombieAgent> candidates,
            Vector3 origin,
            float explosionRadius,
            Span<CoopZombieAgent> results)
        {
            if (candidates == null || candidates.Count == 0 || results.Length == 0 || explosionRadius < 0f)
                return 0;

            BeginRadiusQuery(origin, explosionRadius);
            int count = candidates
                .AsValueEnumerable()
                .Where(_aliveAgentInRadiusPredicate)
                .Take(results.Length)
                .CopyTo(results);

            SortAgentsByDistance(results, count, origin);
            return count;
        }

        public int QueryChainShockJumps(
            CoopSpatialTarget[] candidates,
            Vector3 initialPosition,
            int excludedInitialEntityId,
            float jumpRadius,
            int maxJumps,
            Span<CoopSpatialTarget> results)
        {
            if (candidates == null || candidates.Length == 0 || results.Length == 0 || maxJumps <= 0 || jumpRadius <= 0f)
                return 0;

            int limit = Math.Min(Math.Min(maxJumps, results.Length), _visitedEntityIds.Length);
            _excludedEntityId = excludedInitialEntityId;
            _visitedCount = 0;

            Vector3 currentPos = initialPosition;
            float radiusSq = jumpRadius * jumpRadius;
            int written = 0;

            for (int hop = 0; hop < limit; hop++)
            {
                _queryOrigin = currentPos;
                _queryRadiusSq = radiusSq;

                bool found = false;
                CoopSpatialTarget bestTarget = default;
                float bestDistSq = float.MaxValue;

                var filtered = candidates.AsValueEnumerable().Where(_unvisitedJumpPredicate);
                foreach (CoopSpatialTarget candidate in filtered)
                {
                    float distSq = SqrDistance(currentPos, candidate.Position);
                    if (!found
                        || distSq < bestDistSq
                        || (distSq == bestDistSq && candidate.EntityId < bestTarget.EntityId))
                    {
                        found = true;
                        bestTarget = candidate;
                        bestDistSq = distSq;
                    }
                }

                if (!found)
                    break;

                results[written++] = bestTarget;
                _visitedEntityIds[_visitedCount++] = bestTarget.EntityId;
                currentPos = bestTarget.Position;
            }

            return written;
        }

        public int QueryChainShockJumps(
            List<CoopSpatialTarget> candidates,
            Vector3 initialPosition,
            int excludedInitialEntityId,
            float jumpRadius,
            int maxJumps,
            Span<CoopSpatialTarget> results)
        {
            if (candidates == null || candidates.Count == 0 || results.Length == 0 || maxJumps <= 0 || jumpRadius <= 0f)
                return 0;

            int limit = Math.Min(Math.Min(maxJumps, results.Length), _visitedEntityIds.Length);
            _excludedEntityId = excludedInitialEntityId;
            _visitedCount = 0;

            Vector3 currentPos = initialPosition;
            float radiusSq = jumpRadius * jumpRadius;
            int written = 0;

            for (int hop = 0; hop < limit; hop++)
            {
                _queryOrigin = currentPos;
                _queryRadiusSq = radiusSq;

                bool found = false;
                CoopSpatialTarget bestTarget = default;
                float bestDistSq = float.MaxValue;

                var filtered = candidates.AsValueEnumerable().Where(_unvisitedJumpPredicate);
                foreach (CoopSpatialTarget candidate in filtered)
                {
                    float distSq = SqrDistance(currentPos, candidate.Position);
                    if (!found
                        || distSq < bestDistSq
                        || (distSq == bestDistSq && candidate.EntityId < bestTarget.EntityId))
                    {
                        found = true;
                        bestTarget = candidate;
                        bestDistSq = distSq;
                    }
                }

                if (!found)
                    break;

                results[written++] = bestTarget;
                _visitedEntityIds[_visitedCount++] = bestTarget.EntityId;
                currentPos = bestTarget.Position;
            }

            return written;
        }

        public int QueryChainShockJumps(
            CoopZombieAgent[] candidates,
            Vector3 initialPosition,
            int excludedInitialEntityId,
            float jumpRadius,
            int maxJumps,
            Span<CoopZombieAgent> results)
        {
            if (candidates == null || candidates.Length == 0 || results.Length == 0 || maxJumps <= 0 || jumpRadius <= 0f)
                return 0;

            int limit = Math.Min(Math.Min(maxJumps, results.Length), _visitedEntityIds.Length);
            _excludedEntityId = excludedInitialEntityId;
            _visitedCount = 0;

            Vector3 currentPos = initialPosition;
            float radiusSq = jumpRadius * jumpRadius;
            int written = 0;

            for (int hop = 0; hop < limit; hop++)
            {
                _queryOrigin = currentPos;
                _queryRadiusSq = radiusSq;

                CoopZombieAgent bestAgent = null;
                float bestDistSq = float.MaxValue;

                var filtered = candidates.AsValueEnumerable().Where(_unvisitedJumpAgentPredicate);
                foreach (CoopZombieAgent candidate in filtered)
                {
                    float distSq = SqrDistance(currentPos, candidate.BodyWorldCenter);
                    if (bestAgent == null
                        || distSq < bestDistSq
                        || (distSq == bestDistSq && candidate.EntityId < bestAgent.EntityId))
                    {
                        bestAgent = candidate;
                        bestDistSq = distSq;
                    }
                }

                if (bestAgent == null)
                    break;

                results[written++] = bestAgent;
                _visitedEntityIds[_visitedCount++] = bestAgent.EntityId;
                currentPos = bestAgent.BodyWorldCenter;
            }

            return written;
        }

        public int QueryChainShockJumps(
            List<CoopZombieAgent> candidates,
            Vector3 initialPosition,
            int excludedInitialEntityId,
            float jumpRadius,
            int maxJumps,
            Span<CoopZombieAgent> results)
        {
            if (candidates == null || candidates.Count == 0 || results.Length == 0 || maxJumps <= 0 || jumpRadius <= 0f)
                return 0;

            int limit = Math.Min(Math.Min(maxJumps, results.Length), _visitedEntityIds.Length);
            _excludedEntityId = excludedInitialEntityId;
            _visitedCount = 0;

            Vector3 currentPos = initialPosition;
            float radiusSq = jumpRadius * jumpRadius;
            int written = 0;

            for (int hop = 0; hop < limit; hop++)
            {
                _queryOrigin = currentPos;
                _queryRadiusSq = radiusSq;

                CoopZombieAgent bestAgent = null;
                float bestDistSq = float.MaxValue;

                var filtered = candidates.AsValueEnumerable().Where(_unvisitedJumpAgentPredicate);
                foreach (CoopZombieAgent candidate in filtered)
                {
                    float distSq = SqrDistance(currentPos, candidate.BodyWorldCenter);
                    if (bestAgent == null
                        || distSq < bestDistSq
                        || (distSq == bestDistSq && candidate.EntityId < bestAgent.EntityId))
                    {
                        bestAgent = candidate;
                        bestDistSq = distSq;
                    }
                }

                if (bestAgent == null)
                    break;

                results[written++] = bestAgent;
                _visitedEntityIds[_visitedCount++] = bestAgent.EntityId;
                currentPos = bestAgent.BodyWorldCenter;
            }

            return written;
        }

        private void BeginRadiusQuery(Vector3 origin, float radius)
        {
            _queryOrigin = origin;
            _queryRadiusSq = radius * radius;
        }

        private Span<float> GetSortDistanceBuffer(int requiredLength)
        {
            if (_sortScratch.Length < requiredLength)
                _sortScratch = new float[requiredLength];

            return _sortScratch.AsSpan(0, requiredLength);
        }

        private bool EvaluateAliveInRadius(CoopSpatialTarget candidate)
        {
            return candidate.IsAlive && SqrDistance(_queryOrigin, candidate.Position) <= _queryRadiusSq;
        }

        private bool EvaluateUnvisitedJumpCandidate(CoopSpatialTarget candidate)
        {
            return candidate.IsAlive
                && candidate.EntityId != _excludedEntityId
                && !IsVisited(candidate.EntityId)
                && SqrDistance(_queryOrigin, candidate.Position) <= _queryRadiusSq;
        }

        private bool EvaluateAliveAgentInRadius(CoopZombieAgent candidate)
        {
            return candidate != null
                && candidate.IsAlive
                && SqrDistance(_queryOrigin, candidate.BodyWorldCenter) <= _queryRadiusSq;
        }

        private bool EvaluateUnvisitedJumpAgent(CoopZombieAgent candidate)
        {
            return candidate != null
                && candidate.IsAlive
                && candidate.EntityId != _excludedEntityId
                && !IsVisited(candidate.EntityId)
                && SqrDistance(_queryOrigin, candidate.BodyWorldCenter) <= _queryRadiusSq;
        }

        private bool IsVisited(int entityId)
        {
            for (int i = 0; i < _visitedCount; i++)
            {
                if (_visitedEntityIds[i] == entityId)
                    return true;
            }

            return false;
        }

        private static void InsertNearestTarget(
            in CoopSpatialTarget candidate,
            float distSq,
            Span<CoopSpatialTarget> results,
            Span<float> distSqBuffer,
            ref int count)
        {
            int capacity = results.Length;
            int insertIndex = count;

            if (count == capacity)
            {
                float worstDistSq = distSqBuffer[capacity - 1];
                int worstId = results[capacity - 1].EntityId;
                if (distSq > worstDistSq || (distSq == worstDistSq && candidate.EntityId >= worstId))
                    return;

                insertIndex = capacity - 1;
            }
            else
            {
                count++;
            }

            while (insertIndex > 0)
            {
                float prevDistSq = distSqBuffer[insertIndex - 1];
                int prevId = results[insertIndex - 1].EntityId;
                if (prevDistSq < distSq || (prevDistSq == distSq && prevId <= candidate.EntityId))
                    break;

                distSqBuffer[insertIndex] = prevDistSq;
                results[insertIndex] = results[insertIndex - 1];
                insertIndex--;
            }

            distSqBuffer[insertIndex] = distSq;
            results[insertIndex] = candidate;
        }

        private static void InsertNearestAgent(
            CoopZombieAgent candidate,
            float distSq,
            Span<CoopZombieAgent> results,
            Span<float> distSqBuffer,
            ref int count)
        {
            int capacity = results.Length;
            int insertIndex = count;

            if (count == capacity)
            {
                float worstDistSq = distSqBuffer[capacity - 1];
                int worstId = results[capacity - 1].EntityId;
                if (distSq > worstDistSq || (distSq == worstDistSq && candidate.EntityId >= worstId))
                    return;

                insertIndex = capacity - 1;
            }
            else
            {
                count++;
            }

            while (insertIndex > 0)
            {
                float prevDistSq = distSqBuffer[insertIndex - 1];
                int prevId = results[insertIndex - 1].EntityId;
                if (prevDistSq < distSq || (prevDistSq == distSq && prevId <= candidate.EntityId))
                    break;

                distSqBuffer[insertIndex] = prevDistSq;
                results[insertIndex] = results[insertIndex - 1];
                insertIndex--;
            }

            distSqBuffer[insertIndex] = distSq;
            results[insertIndex] = candidate;
        }

        private void SortTargetsByDistance(Span<CoopSpatialTarget> results, int count, Vector3 origin)
        {
            if (count <= 1)
                return;

            Span<float> distSqBuffer = GetSortDistanceBuffer(count);
            for (int i = 0; i < count; i++)
                distSqBuffer[i] = SqrDistance(origin, results[i].Position);

            for (int i = 1; i < count; i++)
            {
                CoopSpatialTarget keyTarget = results[i];
                float keyDistSq = distSqBuffer[i];
                int j = i - 1;

                while (j >= 0)
                {
                    float prevDistSq = distSqBuffer[j];
                    if (prevDistSq < keyDistSq || (prevDistSq == keyDistSq && results[j].EntityId <= keyTarget.EntityId))
                        break;

                    results[j + 1] = results[j];
                    distSqBuffer[j + 1] = prevDistSq;
                    j--;
                }

                results[j + 1] = keyTarget;
                distSqBuffer[j + 1] = keyDistSq;
            }
        }

        private void SortAgentsByDistance(Span<CoopZombieAgent> results, int count, Vector3 origin)
        {
            if (count <= 1)
                return;

            Span<float> distSqBuffer = GetSortDistanceBuffer(count);
            for (int i = 0; i < count; i++)
                distSqBuffer[i] = SqrDistance(origin, results[i].BodyWorldCenter);

            for (int i = 1; i < count; i++)
            {
                CoopZombieAgent keyAgent = results[i];
                float keyDistSq = distSqBuffer[i];
                int j = i - 1;

                while (j >= 0)
                {
                    float prevDistSq = distSqBuffer[j];
                    if (prevDistSq < keyDistSq || (prevDistSq == keyDistSq && results[j].EntityId <= keyAgent.EntityId))
                        break;

                    results[j + 1] = results[j];
                    distSqBuffer[j + 1] = prevDistSq;
                    j--;
                }

                results[j + 1] = keyAgent;
                distSqBuffer[j + 1] = keyDistSq;
            }
        }

        private static float SqrDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dy = a.y - b.y;
            float dz = a.z - b.z;
            return dx * dx + dy * dy + dz * dz;
        }
    }
}
