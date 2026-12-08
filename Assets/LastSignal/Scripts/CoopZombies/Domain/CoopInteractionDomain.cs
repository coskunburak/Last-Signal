using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum InteractPriority : byte
    {
        None = 0,
        ArenaStation = 50,
        Barricade = 60,
        PowerUpOrb = 90,
        ReviveTeammate = 100
    }

    public enum InteractDeniedReason : byte
    {
        None = 0,
        RequiresPower = 1,
        InsufficientSp = 2,
        InsufficientSalvage = 3,
        InsufficientSpAndSalvage = 4,
        AlreadyOwned = 5,
        PerkSlotsFull = 6,
        BarricadeFull = 7,
        BarricadeZombieVaulting = 8,
        PowerAlreadyOnline = 9,
        MaxOverclockReached = 10,
        SoloOnly = 11,
        SelfReviveCapReached = 12,
        InvalidState = 13
    }

    public readonly struct InteractionCandidate
    {
        public readonly int StationId;
        public readonly InteractPriority Priority;
        public readonly float DistanceMeters;
        public readonly float ViewConeDot;
        public readonly bool HasLineOfSight;
        public readonly bool IsEligible;
        public readonly float MaxRangeMeters;

        public InteractionCandidate(
            int stationId,
            InteractPriority priority,
            float distanceMeters,
            float viewConeDot,
            bool hasLineOfSight,
            bool isEligible = true,
            float maxRangeMeters = BalanceCatalog.StationInteractRangeMeters)
        {
            StationId = stationId;
            Priority = priority;
            DistanceMeters = distanceMeters;
            ViewConeDot = viewConeDot;
            HasLineOfSight = hasLineOfSight;
            IsEligible = isEligible;
            MaxRangeMeters = maxRangeMeters;
        }
    }

    public readonly struct InteractionSelectionResult
    {
        public readonly int TopPriorityStationId;
        public readonly InteractPriority TopPriorityTier;
        public readonly int ActiveEStationId;
        public readonly int ActiveFBarricadeStationId;
        public readonly bool AllowEFallbackOnBarricade;

        public bool HasSelection => TopPriorityStationId != 0;

        public InteractionSelectionResult(
            int topPriorityStationId,
            InteractPriority topPriorityTier,
            int activeEStationId,
            int activeFBarricadeStationId,
            bool allowEFallbackOnBarricade)
        {
            TopPriorityStationId = topPriorityStationId;
            TopPriorityTier = topPriorityTier;
            ActiveEStationId = activeEStationId;
            ActiveFBarricadeStationId = activeFBarricadeStationId;
            AllowEFallbackOnBarricade = allowEFallbackOnBarricade;
        }
    }

    /// <summary>
    /// Pure C# 1:1 Prompt = Authority interaction conflict arbitrator (REQ-INT-001).
    /// Enforces Revive > PowerUp > Barricade > Station strictly, with zero heap allocations.
    /// </summary>
    public static class InteractionPriorityArbitrator
    {
        private const float DistanceEpsilon = 1e-4f;

        public static bool ValidateGeometry(
            float distanceMeters,
            float maxRangeMeters,
            float viewConeDot,
            bool hasLineOfSight,
            InteractPriority priority = InteractPriority.ArenaStation)
        {
            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) || distanceMeters < 0f)
                return false;
            if (float.IsNaN(maxRangeMeters) || float.IsInfinity(maxRangeMeters) || maxRangeMeters <= 0f)
                return false;
            if (float.IsNaN(viewConeDot) || float.IsInfinity(viewConeDot))
                return false;
            if (!hasLineOfSight)
                return false;

            float effectiveMaxRange = priority == InteractPriority.ReviveTeammate
                ? Math.Min(maxRangeMeters, BalanceCatalog.ReviveInteractRangeMeters)
                : Math.Min(maxRangeMeters, BalanceCatalog.StationInteractRangeMeters);

            if (distanceMeters > effectiveMaxRange + DistanceEpsilon)
                return false;

            // PowerUp orbs within pickup radius auto-collect regardless of facing cone
            if (priority == InteractPriority.PowerUpOrb)
                return true;

            return viewConeDot >= BalanceCatalog.InteractViewConeMinDot - DistanceEpsilon;
        }

        public static bool IsBetterSameTier(in InteractionCandidate candidate, in InteractionCandidate currentBest)
        {
            if (candidate.ViewConeDot > currentBest.ViewConeDot + 1e-4f)
                return true;
            if (Math.Abs(candidate.ViewConeDot - currentBest.ViewConeDot) <= 1e-4f)
            {
                if (candidate.DistanceMeters < currentBest.DistanceMeters - 1e-4f)
                    return true;
                if (Math.Abs(candidate.DistanceMeters - currentBest.DistanceMeters) <= 1e-4f)
                    return candidate.StationId < currentBest.StationId;
            }
            return false;
        }

        public static InteractionSelectionResult SelectBest(ReadOnlySpan<InteractionCandidate> candidates)
        {
            bool hasTop = false;
            InteractionCandidate top = default;

            bool hasBestStation = false;
            InteractionCandidate bestStation = default;

            bool hasBestBarricade = false;
            InteractionCandidate bestBarricade = default;

            for (int i = 0; i < candidates.Length; i++)
            {
                ref readonly InteractionCandidate c = ref candidates[i];
                if (c.StationId == 0 || c.Priority == InteractPriority.None)
                    continue;

                if (!ValidateGeometry(c.DistanceMeters, c.MaxRangeMeters, c.ViewConeDot, c.HasLineOfSight, c.Priority))
                    continue;

                if (!hasTop || c.Priority > top.Priority || (c.Priority == top.Priority && IsBetterSameTier(in c, in top)))
                {
                    top = c;
                    hasTop = true;
                }

                if (c.Priority == InteractPriority.ArenaStation)
                {
                    if (!hasBestStation || IsBetterSameTier(in c, in bestStation))
                    {
                        bestStation = c;
                        hasBestStation = true;
                    }
                }
                else if (c.Priority == InteractPriority.Barricade && c.IsEligible)
                {
                    if (!hasBestBarricade || IsBetterSameTier(in c, in bestBarricade))
                    {
                        bestBarricade = c;
                        hasBestBarricade = true;
                    }
                }
            }

            if (!hasTop)
                return default;

            // Tier 1 (Revive) and Tier 2 (PowerUp) strictly lock out Barricades and Stations.
            if (top.Priority == InteractPriority.ReviveTeammate)
            {
                return new InteractionSelectionResult(
                    top.StationId,
                    InteractPriority.ReviveTeammate,
                    activeEStationId: top.StationId,
                    activeFBarricadeStationId: 0,
                    allowEFallbackOnBarricade: false);
            }

            if (top.Priority == InteractPriority.PowerUpOrb)
            {
                return new InteractionSelectionResult(
                    top.StationId,
                    InteractPriority.PowerUpOrb,
                    activeEStationId: 0,
                    activeFBarricadeStationId: 0,
                    allowEFallbackOnBarricade: false);
            }

            // Tier 3 (Barricade) + Tier 4 (Station): dedicated [F] for Barricade and [E] for Station in parallel.
            if (hasBestBarricade && hasBestStation)
            {
                return new InteractionSelectionResult(
                    top.StationId,
                    top.Priority,
                    activeEStationId: bestStation.StationId,
                    activeFBarricadeStationId: bestBarricade.StationId,
                    allowEFallbackOnBarricade: false);
            }

            if (top.Priority == InteractPriority.Barricade)
            {
                return new InteractionSelectionResult(
                    top.StationId,
                    InteractPriority.Barricade,
                    activeEStationId: 0,
                    activeFBarricadeStationId: top.StationId,
                    allowEFallbackOnBarricade: true);
            }

            return new InteractionSelectionResult(
                top.StationId,
                top.Priority,
                activeEStationId: top.StationId,
                activeFBarricadeStationId: hasBestBarricade ? bestBarricade.StationId : 0,
                allowEFallbackOnBarricade: false);
        }
    }
}
