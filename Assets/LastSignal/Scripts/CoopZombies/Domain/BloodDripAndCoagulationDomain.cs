using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Pure C# deterministic solver for vertical wall-surface classification,
    /// viscous gravity wall-drip progression, real-time wet-to-coagulated drying,
    /// and wall-base floor puddle triggers. Zero UnityEngine references, zero allocations.
    /// </summary>
    public static class BloodDripAndCoagulationDomain
    {
        public const float MaxVerticalWallNormalAbsY = 0.42f;
        public const float DefaultWallDripDurationSec = 2.40f;
        public const float MinWallDripDurationSec = 1.40f;
        public const float MaxWallDripDurationSec = 3.60f;
        public const float DefaultWetHoldBeforeDryingSec = 12.0f;
        public const float DefaultCoagulationDurationSec = 22.0f;
        public const float WallBasePuddleMaxHeightMeters = 1.85f;
        public const float WallBasePuddleTriggerProgress = 0.85f;
        public const float MinWallDripAspect = 1.55f;
        public const float MaxWallDripAspect = 2.15f;

        public static bool IsVerticalWallSurface(float normalY)
        {
            return IsFinite(normalY) && MathF.Abs(normalY) <= MaxVerticalWallNormalAbsY;
        }

        public static float EvaluateGravityDripProgress01(
            float ageSec,
            float dripDurationSec = DefaultWallDripDurationSec)
        {
            if (!IsFinite(ageSec) || ageSec <= 0f || !IsFinite(dripDurationSec) || dripDurationSec <= 1e-4f)
                return 0f;

            if (ageSec >= dripDurationSec)
                return 1f;

            float u = Clamp01(ageSec / dripDurationSec);
            return 1f - MathF.Pow(1f - u, 2.25f);
        }

        public static float EvaluateCoagulationDryProgress01(
            float ageSec,
            float wetHoldSec = DefaultWetHoldBeforeDryingSec,
            float dryDurationSec = DefaultCoagulationDurationSec)
        {
            if (!IsFinite(ageSec) || ageSec <= 0f)
                return 0f;

            float safeHold = IsFinite(wetHoldSec) && wetHoldSec > 0f ? wetHoldSec : 0f;
            if (ageSec <= safeHold)
                return 0f;

            if (!IsFinite(dryDurationSec) || dryDurationSec <= 1e-4f)
                return 1f;

            float dryElapsed = ageSec - safeHold;
            if (dryElapsed >= dryDurationSec)
                return 1f;

            float u = Clamp01(dryElapsed / dryDurationSec);
            return u * u * (3f - 2f * u);
        }

        public static float ResolveWallDripDurationSec(float severity01, uint seed)
        {
            float safeSev = SanitizeClamp01(severity01);
            uint h = seed ^ 0x9E3779B9u;
            h ^= h << 13;
            h ^= h >> 17;
            h ^= h << 5;
            float jitter01 = (h & 0xFFFFu) / 65535.0f;

            // Higher severity runs slightly faster/longer while preserving organic variance.
            float t = Clamp01((1.0f - safeSev * 0.45f) * 0.65f + jitter01 * 0.35f);
            return MinWallDripDurationSec + (MaxWallDripDurationSec - MinWallDripDurationSec) * t;
        }

        public static float ResolveWallDripAspectRatio(float severity01)
        {
            float safeSev = SanitizeClamp01(severity01);
            return MinWallDripAspect + (MaxWallDripAspect - MinWallDripAspect) * safeSev;
        }

        public static bool ShouldSpawnWallBasePuddle(
            float wallHitHeightAboveFloorM,
            float currentDripProgress01,
            bool alreadySpawned)
        {
            if (alreadySpawned)
                return false;

            if (!IsFinite(currentDripProgress01) || currentDripProgress01 < WallBasePuddleTriggerProgress)
                return false;

            return IsFinite(wallHitHeightAboveFloorM)
                && wallHitHeightAboveFloorM > 0.08f
                && wallHitHeightAboveFloorM <= WallBasePuddleMaxHeightMeters;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float SanitizeClamp01(float v)
        {
            if (!IsFinite(v) || v <= 0f)
                return 0f;
            return v >= 1f ? 1f : v;
        }

        private static float Clamp01(float v)
        {
            if (v <= 0f) return 0f;
            if (v >= 1f) return 1f;
            return v;
        }
    }
}
