using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct HeadlessStumbleStepResult
    {
        public readonly bool IsStumbling;
        public readonly float ForwardSpeedMps;
        public readonly float LateralSwayMps;
        public readonly bool TriggerRagdollCollapse;

        public HeadlessStumbleStepResult(
            bool isStumbling,
            float forwardSpeedMps,
            float lateralSwayMps,
            bool triggerRagdollCollapse)
        {
            IsStumbling = isStumbling;
            ForwardSpeedMps = forwardSpeedMps;
            LateralSwayMps = lateralSwayMps;
            TriggerRagdollCollapse = triggerRagdollCollapse;
        }
    }

    public struct HeadlessStumbleState
    {
        public const float MinDurationSec = 1.10f;
        public const float MaxDurationSec = 1.55f;
        public const float DefaultDurationSec = 1.30f;
        public const float MaxStepDtSec = 0.05f;
        public const float ForwardSpeedScale = 0.65f;
        public const float LateralSwayFrequency = 7.5f;
        public const float LateralSwayAmplitudeMps = 0.45f;
        public const float StandardStalkerStumbleChance = 0.45f;

        public bool IsActive;
        public float ElapsedSec;
        public float DurationSec;

        public void BeginStumble(float durationSec)
        {
            float safeDuration = (!float.IsNaN(durationSec) && !float.IsInfinity(durationSec) && durationSec > 0f)
                ? Clamp(durationSec, MinDurationSec, MaxDurationSec)
                : DefaultDurationSec;

            DurationSec = safeDuration;
            ElapsedSec = 0f;
            IsActive = true;
        }

        public HeadlessStumbleStepResult Step(float baseWalkSpeedMps, float dt)
        {
            if (!IsActive)
                return default;

            float clampedDt = ClampDt(dt);
            float safeWalkSpeed = (!float.IsNaN(baseWalkSpeedMps) && !float.IsInfinity(baseWalkSpeedMps) && baseWalkSpeedMps > 0f)
                ? baseWalkSpeedMps
                : 0f;

            ElapsedSec += clampedDt;
            if (ElapsedSec >= DurationSec - 1e-5f)
            {
                ElapsedSec = DurationSec;
                IsActive = false;
                return new HeadlessStumbleStepResult(
                    isStumbling: false,
                    forwardSpeedMps: 0f,
                    lateralSwayMps: 0f,
                    triggerRagdollCollapse: true);
            }

            float ratio = DurationSec > 1e-4f ? Clamp(ElapsedSec / DurationSec, 0f, 1f) : 1f;
            float oneMinus = 1.0f - ratio;
            float vFwd = safeWalkSpeed * ForwardSpeedScale * oneMinus * oneMinus;
            float vLat = MathF.Sin(LateralSwayFrequency * ElapsedSec) * LateralSwayAmplitudeMps;

            return new HeadlessStumbleStepResult(
                isStumbling: true,
                forwardSpeedMps: vFwd,
                lateralSwayMps: vLat,
                triggerRagdollCollapse: false);
        }

        public void Reset()
        {
            IsActive = false;
            ElapsedSec = 0f;
            DurationSec = 0f;
        }

        public static bool ShouldTriggerHeadlessStumble(
            byte archetypeId,
            bool isPointBlank,
            uint deterministicSeed,
            out float chosenDurationSec)
        {
            if (isPointBlank ||
                (archetypeId != OrganicDismembermentCalculator.ArchetypeStandard &&
                 archetypeId != OrganicDismembermentCalculator.ArchetypeStalker))
            {
                chosenDurationSec = 0f;
                return false;
            }

            uint h = deterministicSeed ^ 0x9E3779B9u;
            if (h == 0u)
                h = 0x6D2B79F5u;
            h ^= h << 13;
            h ^= h >> 17;
            h ^= h << 5;

            float uChance = (h & 0xFFFFu) / 65535.0f;
            if (uChance >= StandardStalkerStumbleChance)
            {
                chosenDurationSec = 0f;
                return false;
            }

            h ^= h << 13;
            h ^= h >> 17;
            h ^= h << 5;
            float uDur = (h & 0xFFFFu) / 65535.0f;
            chosenDurationSec = MinDurationSec + (MaxDurationSec - MinDurationSec) * uDur;
            return true;
        }

        public static float ClampDt(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepDtSec ? MaxStepDtSec : dt;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public static class RagdollImpulseCalculator
    {
        public const float MaxRagdollBoneSpeedMps = 9.5f;

        public const float M9BaseImpulseNs = 14.0f;
        public const float M870CloseImpulseNs = 38.0f;
        public const float M870FarImpulseNs = 18.0f;
        public const float M870FalloffStartMeters = 5.0f;
        public const float M870FalloffEndMeters = 12.0f;

        public const float AutoSleepTimeoutSec = 3.5f;
        public const float AutoSleepVelocityThresholdMps = 0.08f;
        public const float AutoSleepMinDelaySec = 0.40f;

        public const float CrawlerSpeedMultiplier = 0.40f;
        public const float CrawlerCapsuleHeightMeters = 0.65f;
        public const float CrawlerCapsuleCenterYMeters = 0.325f;
        public const float CrawlerAnkleSwipeReachMeters = 1.85f;
        public const float PointBlankDistanceThresholdMeters = 5.0f;

        private const float FarFalloffRatio = M870FarImpulseNs / M870CloseImpulseNs;

        public static Float3 ComputeClampedImpulse(
            Float3 bulletDirUnit,
            float baseImpulseNs,
            float distanceMeters,
            float falloffStartM,
            float falloffEndM)
        {
            Float3 dir = NormalizeOrForward(bulletDirUnit);
            float safeBase = (!float.IsNaN(baseImpulseNs) && !float.IsInfinity(baseImpulseNs) && baseImpulseNs > 0f)
                ? baseImpulseNs
                : 0f;
            float safeDist = (!float.IsNaN(distanceMeters) && !float.IsInfinity(distanceMeters) && distanceMeters >= 0f)
                ? distanceMeters
                : 0f;
            float safeStart = (!float.IsNaN(falloffStartM) && !float.IsInfinity(falloffStartM) && falloffStartM >= 0f)
                ? falloffStartM
                : 0f;
            float safeEnd = (!float.IsNaN(falloffEndM) && !float.IsInfinity(falloffEndM) && falloffEndM >= 0f)
                ? falloffEndM
                : 0f;

            float factor = 1.0f;
            if (safeEnd > safeStart)
            {
                float t = Clamp01((safeDist - safeStart) / (safeEnd - safeStart));
                factor = 1.0f + (FarFalloffRatio - 1.0f) * t;
            }

            return dir * (safeBase * factor);
        }

        public static Float3 ClampBoneVelocity(Float3 velocityMps)
        {
            Float3 s = velocityMps.Sanitized();
            float magSq = s.MagnitudeSquared;
            float maxSq = MaxRagdollBoneSpeedMps * MaxRagdollBoneSpeedMps;
            if (magSq <= maxSq)
                return s;

            float invMag = MaxRagdollBoneSpeedMps / (float)Math.Sqrt(magSq);
            return s * invMag;
        }

        public static void GetWeaponImpulseProfile(
            string weaponId,
            out float baseImpulseNs,
            out float falloffStartM,
            out float falloffEndM)
        {
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
            {
                baseImpulseNs = M870CloseImpulseNs;
                falloffStartM = M870FalloffStartMeters;
                falloffEndM = M870FalloffEndMeters;
                return;
            }

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
            {
                baseImpulseNs = M9BaseImpulseNs;
                falloffStartM = 0f;
                falloffEndM = 0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
            {
                baseImpulseNs = 26.0f;
                falloffStartM = 6.0f;
                falloffEndM = 20.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
            {
                baseImpulseNs = 24.0f;
                falloffStartM = 8.0f;
                falloffEndM = 28.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
            {
                baseImpulseNs = 18.0f;
                falloffStartM = 6.0f;
                falloffEndM = 22.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
            {
                baseImpulseNs = 12.0f;
                falloffStartM = 5.0f;
                falloffEndM = 16.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
            {
                baseImpulseNs = 22.0f;
                falloffStartM = 5.0f;
                falloffEndM = 18.0f;
                return;
            }

            if (string.Equals(weaponId, BalanceCatalog.QuickMeleeWeaponId, StringComparison.Ordinal))
            {
                baseImpulseNs = 20.0f;
                falloffStartM = 0f;
                falloffEndM = 0f;
                return;
            }

            baseImpulseNs = M9BaseImpulseNs;
            falloffStartM = 0f;
            falloffEndM = 0f;
        }

        private static Float3 NormalizeOrForward(Float3 v)
        {
            Float3 s = v.Sanitized();
            float magSq = s.MagnitudeSquared;
            if (float.IsNaN(magSq) || float.IsInfinity(magSq) || magSq <= 1e-8f)
                return new Float3(0f, 0f, 1f);
            return s * (1.0f / (float)Math.Sqrt(magSq));
        }

        private static float Clamp01(float value)
        {
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }
    }

    /// <summary>
    /// Compact 5-byte wire payload (2-byte ushort DismembermentMask + 3-byte quantized direction)
    /// for 4P co-op dismemberment, crawler, and ragdoll synchronization within &lt;= 80 KB/s.
    /// </summary>
    public readonly struct DismembermentNetSnapshot : IEquatable<DismembermentNetSnapshot>
    {
        public const int WireSizeBytes = 5;

        public readonly ushort Mask;
        public readonly sbyte DirX;
        public readonly sbyte DirY;
        public readonly sbyte DirZ;

        public DismembermentNetSnapshot(ushort mask, sbyte dirX, sbyte dirY, sbyte dirZ)
        {
            Mask = mask;
            DirX = dirX;
            DirY = dirY;
            DirZ = dirZ;
        }

        public static DismembermentNetSnapshot Pack(DismembermentMask mask, Float3 impulseDir)
        {
            Float3 s = impulseDir.Sanitized();
            float magSq = s.MagnitudeSquared;
            Float3 unit = magSq > 1e-8f
                ? s * (1.0f / (float)Math.Sqrt(magSq))
                : new Float3(0f, 0f, 1f);

            return new DismembermentNetSnapshot(
                (ushort)mask,
                QuantizeAxis(unit.X),
                QuantizeAxis(unit.Y),
                QuantizeAxis(unit.Z));
        }

        public Float3 UnpackDirection()
        {
            var dir = new Float3(DirX / 127.0f, DirY / 127.0f, DirZ / 127.0f);
            float magSq = dir.MagnitudeSquared;
            return magSq > 1e-8f
                ? dir * (1.0f / (float)Math.Sqrt(magSq))
                : new Float3(0f, 0f, 1f);
        }

        public string FormatInvariant()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0}:{1},{2},{3}",
                Mask,
                DirX,
                DirY,
                DirZ);
        }

        public bool Equals(DismembermentNetSnapshot other)
        {
            return Mask == other.Mask
                && DirX == other.DirX
                && DirY == other.DirY
                && DirZ == other.DirZ;
        }

        public override bool Equals(object obj) => obj is DismembermentNetSnapshot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Mask.GetHashCode();
                hash = (hash * 397) ^ DirX.GetHashCode();
                hash = (hash * 397) ^ DirY.GetHashCode();
                hash = (hash * 397) ^ DirZ.GetHashCode();
                return hash;
            }
        }

        private static sbyte QuantizeAxis(float value)
        {
            int q = (int)Math.Round(value * 127.0f, MidpointRounding.AwayFromZero);
            if (q < -127) return -127;
            if (q > 127) return 127;
            return (sbyte)q;
        }
    }
}
