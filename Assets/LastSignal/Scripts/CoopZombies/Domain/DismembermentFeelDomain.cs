using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum DismembermentMode : byte
    {
        None = 0,
        HeadPopExplosion = 1,
        LimbSever = 2
    }

    public readonly struct GibLaunchImpulse
    {
        public readonly Float3 LinearVelocity;
        public readonly Float3 AngularVelocityDeg;
        public readonly float ScaleMultiplier;

        public GibLaunchImpulse(
            Float3 linearVelocity,
            Float3 angularVelocityDeg,
            float scaleMultiplier)
        {
            LinearVelocity = linearVelocity.Sanitized();
            AngularVelocityDeg = angularVelocityDeg.Sanitized();
            ScaleMultiplier = (!float.IsNaN(scaleMultiplier) && !float.IsInfinity(scaleMultiplier) && scaleMultiplier > 0.05f)
                ? scaleMultiplier
                : 1.0f;
        }
    }

    public readonly struct DismembermentPlan
    {
        public readonly DismembermentMode Mode;
        public readonly int GibCount;
        public readonly int LensDropletCount;
        public readonly float LensBloodIntensity;
        public readonly float MicroHitstopSec;

        public DismembermentPlan(
            DismembermentMode mode,
            int gibCount,
            int lensDropletCount,
            float lensBloodIntensity,
            float microHitstopSec)
        {
            Mode = mode;
            GibCount = gibCount > 0 ? gibCount : 0;
            LensDropletCount = lensDropletCount > 0 ? lensDropletCount : 0;
            LensBloodIntensity = SanitizeClamp01(lensBloodIntensity);
            MicroHitstopSec = (!float.IsNaN(microHitstopSec) && !float.IsInfinity(microHitstopSec) && microHitstopSec > 0f)
                ? microHitstopSec
                : 0f;
        }

        private static float SanitizeClamp01(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
                return 0f;
            return value > 1f ? 1f : value;
        }
    }

    /// <summary>
    /// Pure C# ballistic dismemberment, head-pop gib ejection cone, point-blank lens blood,
    /// and 24-slot FIFO decal ring math (S-FEEL-08). Zero allocations, zero engine refs.
    /// </summary>
    public static class DismembermentFeelCalculator
    {
        public const float M870BaseEjectionSpeedMps = 7.5f;
        public const float M9BaseEjectionSpeedMps = 4.6f;
        public const float DefaultBaseEjectionSpeedMps = 5.4f;
        public const float UpwardLoft = 0.35f;
        public const float ConeHalfAngleDegrees = 28.0f;
        public const float CosConeHalfAngle = 0.88294759f; // cos(28 deg)
        public const float MaxAngularSpinDegPerSec = 720.0f;
        public const float MinTumbleSpinDegPerSec = 360.0f;
        public const int HeadPopGibCount = 5;
        public const int LimbSeverGibCount = 3;
        public const float HeadPopMicroHitstopSec = 0.025f;
        public const float LensBloodMaxDistanceMeters = 3.5f;
        public const float LensBloodCloseDistanceMeters = 2.0f;
        public const float LensBloodDurationSec = 1.80f;
        public const int DecalPoolCapacity = 24;
        public const float MaxStepSeconds = 0.05f;

        private const float ClampInnerCos = 0.8910065f; // ~27 deg inner safety margin for float32 cone clamp
        private const float ClampInnerSin = 0.4539905f;

        public static float ClampDt(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepSeconds ? MaxStepSeconds : dt;
        }

        public static float GetWeaponBaseEjectionSpeed(string weaponId)
        {
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
                return M870BaseEjectionSpeedMps;
            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
                return M9BaseEjectionSpeedMps;
            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
                return 6.8f;
            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
                return 6.4f;
            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
                return 5.8f;
            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
                return 4.8f;

            return DefaultBaseEjectionSpeedMps;
        }

        public static DismembermentPlan EvaluatePlan(
            ZombieHitZone zone,
            bool isFatal,
            bool isLimbSever,
            float distanceToLocalCameraMeters,
            bool reducedGore)
        {
            DismembermentMode mode;
            if (isFatal && zone == ZombieHitZone.Head)
                mode = DismembermentMode.HeadPopExplosion;
            else if (isLimbSever)
                mode = DismembermentMode.LimbSever;
            else
                return default;

            int gibCount = reducedGore
                ? 0
                : (mode == DismembermentMode.HeadPopExplosion ? HeadPopGibCount : LimbSeverGibCount);
            float hitstop = mode == DismembermentMode.HeadPopExplosion ? HeadPopMicroHitstopSec : 0f;

            int droplets = 0;
            float intensity = 0f;
            if (mode == DismembermentMode.HeadPopExplosion &&
                !reducedGore &&
                IsFinite(distanceToLocalCameraMeters) &&
                distanceToLocalCameraMeters >= 0f &&
                distanceToLocalCameraMeters < LensBloodMaxDistanceMeters)
            {
                float rawIntensity = 1.0f - (distanceToLocalCameraMeters / LensBloodMaxDistanceMeters);
                intensity = ClampScalar(rawIntensity, 0.25f, 1.0f);
                droplets = distanceToLocalCameraMeters < LensBloodCloseDistanceMeters ? 3 : 2;
            }

            return new DismembermentPlan(mode, gibCount, droplets, intensity, hitstop);
        }

        public static GibLaunchImpulse ComputeGibImpulse(
            Float3 bulletDirection,
            float baseEjectionSpeedMps,
            int gibIndex,
            uint seed)
        {
            Float3 fwd = NormalizeOrForward(bulletDirection);
            BuildOrthonormalBasis(fwd, out Float3 right, out Float3 up);

            uint h = seed ^ ((uint)(gibIndex + 1) * 0x9E3779B9u);
            if (h == 0u)
                h = 0x6D2B79F5u;

            float angleOffset = NextFloat01(ref h) * 6.2831853f;
            float spreadFrac = NextFloat01(ref h) * 0.45f;
            float uSpeed = NextFloat01(ref h);
            float uSpinX = NextFloat01(ref h);
            float uSpinY = NextFloat01(ref h);
            float uSpinZ = NextFloat01(ref h);
            float uScale = NextFloat01(ref h);

            float sx = (float)Math.Cos(angleOffset) * spreadFrac;
            float sy = (float)Math.Sin(angleOffset) * spreadFrac;
            Float3 eps = right * sx + up * sy;
            Float3 loft = new Float3(0f, UpwardLoft * 0.45f, 0f);
            Float3 cand = NormalizeOrForward(fwd + loft + eps);

            float dot = Dot(cand, fwd);
            Float3 dir;
            if (dot >= CosConeHalfAngle)
            {
                dir = cand;
            }
            else
            {
                Float3 perp = cand - fwd * dot;
                float perpMagSq = perp.MagnitudeSquared;
                Float3 perpUnit = perpMagSq > 1e-8f
                    ? perp * (1.0f / (float)Math.Sqrt(perpMagSq))
                    : up;
                dir = NormalizeOrForward(fwd * ClampInnerCos + perpUnit * ClampInnerSin);
            }

            float safeSpeed = (IsFinite(baseEjectionSpeedMps) && baseEjectionSpeedMps > 0.1f)
                ? baseEjectionSpeedMps
                : DefaultBaseEjectionSpeedMps;
            Float3 linearVel = dir * (safeSpeed * (0.75f + 0.50f * uSpeed));

            float signX = (gibIndex & 1) == 0 ? 1f : -1f;
            float signY = (gibIndex & 2) == 0 ? 1f : -1f;
            float omegaX = signX * (MinTumbleSpinDegPerSec + (MaxAngularSpinDegPerSec - MinTumbleSpinDegPerSec) * uSpinX);
            float omegaY = signY * (MinTumbleSpinDegPerSec + (MaxAngularSpinDegPerSec - MinTumbleSpinDegPerSec) * uSpinY);
            float omegaZ = (uSpinZ * 2f - 1f) * MaxAngularSpinDegPerSec;
            var angularVel = new Float3(omegaX, omegaY, omegaZ);

            float scaleMult = 0.75f + 0.55f * uScale;
            return new GibLaunchImpulse(linearVel, angularVel, scaleMult);
        }

        public static int AdvanceRingIndex(int currentIndex, int capacity = DecalPoolCapacity)
        {
            if (capacity <= 0)
                return 0;
            if (currentIndex < 0)
                return 0;
            return (currentIndex + 1) % capacity;
        }

        private static Float3 NormalizeOrForward(Float3 v)
        {
            Float3 s = v.Sanitized();
            float magSq = s.MagnitudeSquared;
            if (!IsFinite(magSq) || magSq <= 1e-8f)
                return new Float3(0f, 0f, 1f);
            return s * (1.0f / (float)Math.Sqrt(magSq));
        }

        private static void BuildOrthonormalBasis(Float3 fwd, out Float3 right, out Float3 up)
        {
            Float3 refUp = Math.Abs(fwd.Y) < 0.92f
                ? new Float3(0f, 1f, 0f)
                : new Float3(1f, 0f, 0f);
            right = NormalizeOrForward(Cross(refUp, fwd));
            up = NormalizeOrForward(Cross(fwd, right));
        }

        private static Float3 Cross(Float3 a, Float3 b)
        {
            return new Float3(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        private static float Dot(Float3 a, Float3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

        private static float NextFloat01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 65535.0f;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float ClampScalar(float v, float min, float max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }
    }
}
