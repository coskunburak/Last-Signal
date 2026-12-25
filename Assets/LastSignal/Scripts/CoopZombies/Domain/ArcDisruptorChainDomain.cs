using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct ArcChainCandidate
    {
        public readonly int EntityId;
        public readonly float PosX;
        public readonly float PosY;
        public readonly float PosZ;
        public readonly bool IsAlive;
        public readonly bool IsBoss;

        public ArcChainCandidate(
            int entityId,
            float posX,
            float posY,
            float posZ,
            bool isAlive,
            bool isBoss)
        {
            EntityId = entityId;
            PosX = posX;
            PosY = posY;
            PosZ = posZ;
            IsAlive = isAlive;
            IsBoss = isBoss;
        }
    }

    public readonly struct ArcDisruptorChainPacket
    {
        public const int MaxEndpoints = 7;

        public readonly byte ShooterSlot;
        public readonly OverclockTier OverclockTier;
        public readonly uint ShotSeed;
        public readonly byte PointCount;
        public readonly Vec3 Point0;
        public readonly Vec3 Point1;
        public readonly Vec3 Point2;
        public readonly Vec3 Point3;
        public readonly Vec3 Point4;
        public readonly Vec3 Point5;
        public readonly Vec3 Point6;

        public ArcDisruptorChainPacket(
            byte shooterSlot,
            OverclockTier overclockTier,
            uint shotSeed,
            byte pointCount,
            Vec3 point0,
            Vec3 point1,
            Vec3 point2 = default,
            Vec3 point3 = default,
            Vec3 point4 = default,
            Vec3 point5 = default,
            Vec3 point6 = default)
        {
            ShooterSlot = shooterSlot;
            OverclockTier = overclockTier;
            ShotSeed = shotSeed;
            PointCount = pointCount > MaxEndpoints ? (byte)MaxEndpoints : pointCount;
            Point0 = point0;
            Point1 = point1;
            Point2 = point2;
            Point3 = point3;
            Point4 = point4;
            Point5 = point5;
            Point6 = point6;
        }

        public Vec3 GetPoint(int index)
        {
            switch (index)
            {
                case 0: return Point0;
                case 1: return Point1;
                case 2: return Point2;
                case 3: return Point3;
                case 4: return Point4;
                case 5: return Point5;
                case 6: return Point6;
                default: return default;
            }
        }
    }

    /// <summary>
    /// Deterministic, zero-allocation greedy nearest-unvisited chain-arc solver for Wonder Weapon 1 (wpn_arc_disruptor).
    /// Pure C# (zero UnityEngine references) with multi-collider entity deduplication and 0m/NaN guards.
    /// </summary>
    public static class ArcDisruptorChainSolver
    {
        public static int SolveChain(
            int primaryEntityId,
            ReadOnlySpan<ArcChainCandidate> candidates,
            in ArcDisruptorTuning tuning,
            Span<ArcChainHopResult> resultsOut,
            Span<int> visitedEntityScratch)
        {
            if (candidates.Length == 0 || resultsOut.Length == 0 || visitedEntityScratch.Length == 0)
                return 0;

            int maxHops = Math.Min(
                Math.Max(1, tuning.MaxChainTargets),
                Math.Min(resultsOut.Length, visitedEntityScratch.Length));

            int primaryIdx = -1;
            for (int i = 0; i < candidates.Length; i++)
            {
                ArcChainCandidate c = candidates[i];
                if (c.IsAlive && c.EntityId == primaryEntityId && IsFinitePosition(in c))
                {
                    primaryIdx = i;
                    break;
                }
            }

            if (primaryIdx < 0)
                return 0;

            ArcChainCandidate current = candidates[primaryIdx];
            float baseDamage = (!float.IsNaN(tuning.BaseDamage) && !float.IsInfinity(tuning.BaseDamage) && tuning.BaseDamage > 0f)
                ? tuning.BaseDamage
                : BalanceCatalog.ArcDisruptorBaseDamage;
            float stunBase = (!float.IsNaN(tuning.StunSeconds) && !float.IsInfinity(tuning.StunSeconds) && tuning.StunSeconds >= 0f)
                ? tuning.StunSeconds
                : BalanceCatalog.ArcDisruptorStunSeconds;
            float falloff = (!float.IsNaN(tuning.ChainDamageFalloff) && !float.IsInfinity(tuning.ChainDamageFalloff) && tuning.ChainDamageFalloff > 0f)
                ? tuning.ChainDamageFalloff
                : BalanceCatalog.ArcDisruptorChainDamageFalloff;
            float radius = (!float.IsNaN(tuning.ChainRadiusMeters) && !float.IsInfinity(tuning.ChainRadiusMeters) && tuning.ChainRadiusMeters > 0f)
                ? tuning.ChainRadiusMeters
                : BalanceCatalog.ArcDisruptorChainRadiusMeters;
            float radiusSq = radius * radius;

            int visitedCount = 0;
            visitedEntityScratch[visitedCount++] = current.EntityId;
            resultsOut[0] = new ArcChainHopResult(
                primaryIdx,
                baseDamage,
                ComputeStunSeconds(stunBase, current.IsBoss),
                0);

            int hopCount = 1;
            for (int hop = 1; hop < maxHops; hop++)
            {
                int bestIdx = -1;
                float bestDistSq = float.MaxValue;
                int bestEntityId = int.MaxValue;

                for (int i = 0; i < candidates.Length; i++)
                {
                    ArcChainCandidate cand = candidates[i];
                    if (!cand.IsAlive || !IsFinitePosition(in cand))
                        continue;

                    if (IsVisited(cand.EntityId, visitedEntityScratch, visitedCount))
                        continue;

                    float dx = cand.PosX - current.PosX;
                    float dy = cand.PosY - current.PosY;
                    float dz = cand.PosZ - current.PosZ;
                    float distSq = dx * dx + dy * dy + dz * dz;
                    if (float.IsNaN(distSq) || float.IsInfinity(distSq) || distSq > radiusSq)
                        continue;

                    if (distSq < bestDistSq - 1e-6f ||
                        (Math.Abs(distSq - bestDistSq) <= 1e-6f && cand.EntityId < bestEntityId))
                    {
                        bestDistSq = distSq;
                        bestIdx = i;
                        bestEntityId = cand.EntityId;
                    }
                }

                if (bestIdx < 0)
                    break;

                current = candidates[bestIdx];
                visitedEntityScratch[visitedCount++] = current.EntityId;

                float hopMult = (float)Math.Pow(falloff, hop);
                float hopDamage = Math.Max(1f, baseDamage * hopMult);
                resultsOut[hopCount++] = new ArcChainHopResult(
                    bestIdx,
                    hopDamage,
                    ComputeStunSeconds(stunBase, current.IsBoss),
                    (byte)hop);
            }

            return hopCount;
        }

        private static float ComputeStunSeconds(float baseStunSeconds, bool isBoss)
        {
            return isBoss ? baseStunSeconds * BalanceCatalog.ArcDisruptorBossStunScale : baseStunSeconds;
        }

        private static bool IsVisited(int entityId, ReadOnlySpan<int> visited, int visitedCount)
        {
            for (int i = 0; i < visitedCount; i++)
            {
                if (visited[i] == entityId)
                    return true;
            }
            return false;
        }

        private static bool IsFinitePosition(in ArcChainCandidate c)
        {
            return !float.IsNaN(c.PosX) && !float.IsInfinity(c.PosX)
                && !float.IsNaN(c.PosY) && !float.IsInfinity(c.PosY)
                && !float.IsNaN(c.PosZ) && !float.IsInfinity(c.PosZ);
        }
    }
}
