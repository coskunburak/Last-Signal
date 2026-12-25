using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum SpecialInfectedArchetype : byte
    {
        Stalker = 0,
        Howler = 1,
        Breacher = 2,
        SignalHuskBoss = 3
    }

    public enum TacticalGoalKind : byte
    {
        DirectChase = 0,
        FlankPlayer = 1,
        BreachWeakestBarricade = 2,
        MaintainScreamRange = 3,
        RepositionCover = 4
    }

    public readonly struct TacticalSituationSnapshot
    {
        public readonly SpecialInfectedArchetype Archetype;
        public readonly float DistanceToPlayerMeters;
        public readonly bool PlayerAimingAtSelf;
        public readonly bool HasWeakBarricadeNearby;
        public readonly float HealthRatio01;
        public readonly bool AbilityOffCooldown;

        public TacticalSituationSnapshot(
            SpecialInfectedArchetype archetype,
            float dist,
            bool aimedAt,
            bool weakBarricade,
            float hp01,
            bool abilityReady)
        {
            Archetype = archetype;
            DistanceToPlayerMeters = dist;
            PlayerAimingAtSelf = aimedAt;
            HasWeakBarricadeNearby = weakBarricade;
            HealthRatio01 = hp01;
            AbilityOffCooldown = abilityReady;
        }
    }

    /// <summary>
    /// Pure C# tactical decision domain for special infected GOAP goal selection,
    /// deterministic flank/scream geometry, 0.25s replan throttling, and <= 6 concurrent planner cap.
    /// </summary>
    public sealed class SpecialInfectedTacticsDomain
    {
        public const int MaxConcurrentGoapAgents = 6;
        public const float MinReplanIntervalSeconds = 0.25f;
        public const float FlankOffsetDegrees = 65f;
        public const float StalkerRepositionMinDistanceMeters = 6f;
        public const float HowlerMinScreamRangeMeters = 10f;
        public const float HowlerMaxScreamRangeMeters = 18f;
        public const float HowlerPreferredScreamRangeMeters = 14f;
        public const float BossEnragedHealthRatio = 0.50f;

        private const float DegToRad = MathF.PI / 180f;

        private readonly int[] _activeEntityIds = new int[MaxConcurrentGoapAgents];
        private int _activeCount;

        public int ActiveGoapAgentCount => _activeCount;

        public static TacticalGoalKind SelectHighestPriorityGoal(in TacticalSituationSnapshot snap)
        {
            switch (snap.Archetype)
            {
                case SpecialInfectedArchetype.Stalker:
                    return snap.PlayerAimingAtSelf && snap.DistanceToPlayerMeters > StalkerRepositionMinDistanceMeters
                        ? TacticalGoalKind.RepositionCover
                        : TacticalGoalKind.FlankPlayer;

                case SpecialInfectedArchetype.Howler:
                    return snap.AbilityOffCooldown
                        ? TacticalGoalKind.MaintainScreamRange
                        : TacticalGoalKind.RepositionCover;

                case SpecialInfectedArchetype.Breacher:
                    return snap.HasWeakBarricadeNearby
                        ? TacticalGoalKind.BreachWeakestBarricade
                        : TacticalGoalKind.DirectChase;

                case SpecialInfectedArchetype.SignalHuskBoss:
                    return snap.HasWeakBarricadeNearby && snap.HealthRatio01 > BossEnragedHealthRatio
                        ? TacticalGoalKind.BreachWeakestBarricade
                        : TacticalGoalKind.DirectChase;

                default:
                    return TacticalGoalKind.DirectChase;
            }
        }

        public static bool TryMapZombieArchetype(ZombieArchetype zombieArchetype, out SpecialInfectedArchetype specialArchetype)
        {
            switch (zombieArchetype)
            {
                case ZombieArchetype.Stalker:
                    specialArchetype = SpecialInfectedArchetype.Stalker;
                    return true;
                case ZombieArchetype.Howler:
                    specialArchetype = SpecialInfectedArchetype.Howler;
                    return true;
                case ZombieArchetype.ArmoredRiot:
                    specialArchetype = SpecialInfectedArchetype.Breacher;
                    return true;
                case ZombieArchetype.SignalHusk:
                    specialArchetype = SpecialInfectedArchetype.SignalHuskBoss;
                    return true;
                default:
                    specialArchetype = default;
                    return false;
            }
        }

        public static float ComputeFlankAngleDegrees(int entityId)
        {
            return (entityId & 1) == 0 ? FlankOffsetDegrees : -FlankOffsetDegrees;
        }

        public static void ComputeFlankOffsetXZ(
            float selfX,
            float selfZ,
            float targetX,
            float targetZ,
            float angleDegrees,
            float standOffMeters,
            out float destX,
            out float destZ)
        {
            float dx = selfX - targetX;
            float dz = selfZ - targetZ;
            float distSq = dx * dx + dz * dz;
            if (distSq < 1e-6f)
            {
                dx = 0f;
                dz = 1f;
            }
            else
            {
                float invDist = 1f / MathF.Sqrt(distSq);
                dx *= invDist;
                dz *= invDist;
            }

            float rad = angleDegrees * DegToRad;
            float cos = MathF.Cos(rad);
            float sin = MathF.Sin(rad);
            float rx = dx * cos - dz * sin;
            float rz = dx * sin + dz * cos;

            float clampedStandOff = standOffMeters < 1.5f ? 1.5f : (standOffMeters > 12f ? 12f : standOffMeters);
            destX = targetX + rx * clampedStandOff;
            destZ = targetZ + rz * clampedStandOff;
        }

        public static void ComputeScreamRangePointXZ(
            float selfX,
            float selfZ,
            float targetX,
            float targetZ,
            out float destX,
            out float destZ)
        {
            float dx = selfX - targetX;
            float dz = selfZ - targetZ;
            float distSq = dx * dx + dz * dz;
            if (distSq < 1e-6f)
            {
                destX = targetX;
                destZ = targetZ + HowlerPreferredScreamRangeMeters;
                return;
            }

            float dist = MathF.Sqrt(distSq);
            if (IsWithinScreamRange(dist))
            {
                destX = selfX;
                destZ = selfZ;
                return;
            }

            float invDist = 1f / dist;
            destX = targetX + dx * invDist * HowlerPreferredScreamRangeMeters;
            destZ = targetZ + dz * invDist * HowlerPreferredScreamRangeMeters;
        }

        public static bool IsWithinScreamRange(float distanceMeters)
        {
            return distanceMeters >= HowlerMinScreamRangeMeters && distanceMeters <= HowlerMaxScreamRangeMeters;
        }

        public static bool CanAcquirePlannerSlot(int currentActiveGoapAgents)
        {
            return currentActiveGoapAgents >= 0 && currentActiveGoapAgents < MaxConcurrentGoapAgents;
        }

        public static bool ShouldReplan(float elapsedSinceLastReplanSeconds)
        {
            return elapsedSinceLastReplanSeconds >= MinReplanIntervalSeconds;
        }

        public static float ComputeStaggeredInitialDelay(int slotIndex)
        {
            int normalized = slotIndex < 0 ? 0 : slotIndex;
            return (normalized % MaxConcurrentGoapAgents) * (MinReplanIntervalSeconds / MaxConcurrentGoapAgents);
        }

        public bool TryAcquireSlot(int entityId)
        {
            if (HasSlot(entityId))
                return true;

            if (!CanAcquirePlannerSlot(_activeCount))
                return false;

            _activeEntityIds[_activeCount++] = entityId;
            return true;
        }

        public bool ReleaseSlot(int entityId)
        {
            for (int i = 0; i < _activeCount; i++)
            {
                if (_activeEntityIds[i] == entityId)
                {
                    int lastIndex = _activeCount - 1;
                    _activeEntityIds[i] = _activeEntityIds[lastIndex];
                    _activeEntityIds[lastIndex] = 0;
                    _activeCount = lastIndex;
                    return true;
                }
            }

            return false;
        }

        public bool HasSlot(int entityId)
        {
            for (int i = 0; i < _activeCount; i++)
            {
                if (_activeEntityIds[i] == entityId)
                    return true;
            }

            return false;
        }

        public void ClearSlots()
        {
            for (int i = 0; i < _activeEntityIds.Length; i++)
                _activeEntityIds[i] = 0;

            _activeCount = 0;
        }
    }
}
