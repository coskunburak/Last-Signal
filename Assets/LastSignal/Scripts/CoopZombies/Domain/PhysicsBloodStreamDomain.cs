using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Pure C# ballistic blood packet &amp; surface area-conserving pool accumulation solver.
    /// Zero UnityEngine references, zero heap allocations.
    /// </summary>
    public static class PhysicsBloodStreamDomain
    {
        public const float BloodGravityMps2 = 15.696f; // Matches 1.60f * 9.81f on arterial ParticleSystems
        public const float BloodAirDragPerSec = 0.65f;
        public const float MaxPacketLifetimeSec = 2.80f;
        public const float FloorMergeRadiusM = 0.95f;
        public const float FloorMergeMaxHeightDeltaM = 0.28f;
        public const float MinLandingSplashRadiusM = 0.10f;
        public const float MaxAccumulatedPoolRadiusM = 1.15f;
        public const float PoolGrowthRateMps = 0.42f;
        public const float WallRunoffMaxHeightM = 1.80f;

        private const float Pi = 3.14159265359f;
        private const float TwoPi = 6.28318530718f;
        private const float DegToRad = 0.01745329252f;

        public static float ComputeAccumulatedPoolRadius(
            float currentTargetRadiusM,
            float addedAreaM2,
            float maxRadiusM = MaxAccumulatedPoolRadiusM)
        {
            float safeMax = IsFinite(maxRadiusM) && maxRadiusM >= MinLandingSplashRadiusM
                ? maxRadiusM
                : MaxAccumulatedPoolRadiusM;
            float safeCur = IsFinite(currentTargetRadiusM) && currentTargetRadiusM > 0f
                ? currentTargetRadiusM
                : 0f;
            float safeArea = IsFinite(addedAreaM2) && addedAreaM2 > 0f
                ? addedAreaM2
                : 0f;

            float nextSq = (safeCur * safeCur) + (safeArea / Pi);
            float nextRadius = nextSq > 0f ? MathF.Sqrt(nextSq) : MinLandingSplashRadiusM;

            if (nextRadius < MinLandingSplashRadiusM)
                nextRadius = MinLandingSplashRadiusM;
            if (nextRadius > safeMax)
                nextRadius = safeMax;
            return nextRadius;
        }

        public static void StepBallisticPacket(
            ref Float3 position,
            ref Float3 velocity,
            float dt)
        {
            float clampedDt = GoreAudioVfxDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            Float3 safePos = position.Sanitized();
            Float3 safeVel = velocity.Sanitized();

            float drag = MathF.Exp(-BloodAirDragPerSec * clampedDt);
            safeVel = new Float3(
                safeVel.X * drag,
                safeVel.Y * drag - BloodGravityMps2 * clampedDt,
                safeVel.Z * drag);

            safePos = new Float3(
                safePos.X + safeVel.X * clampedDt,
                safePos.Y + safeVel.Y * clampedDt,
                safePos.Z + safeVel.Z * clampedDt);

            position = safePos;
            velocity = safeVel;
        }

        public static void ComputeArterialSpurtPacketVelocity(
            Float3 stumpDirWorld,
            float pressure01,
            int packetIndex,
            uint seed,
            out Float3 initialVelocity,
            out float addedAreaM2)
        {
            Float3 fwd = NormalizeOrDefault(stumpDirWorld, new Float3(0f, 1f, 0f));
            BuildOrthonormalBasis(fwd, out Float3 right, out Float3 up);

            float clampedPressure = IsFinite(pressure01) ? Clamp01(pressure01) : 0f;

            uint h = MixSeed(seed, packetIndex + 101);
            float rollAngle = NextFloat01(ref h) * TwoPi;
            float coneFrac = NextFloat01(ref h) * MathF.Tan(18.0f * DegToRad);
            float randSpeed = NextFloat01(ref h);
            float randVol = NextFloat01(ref h);

            Float3 coneDir = NormalizeOrDefault(
                fwd
                + right * (MathF.Cos(rollAngle) * coneFrac)
                + up * (MathF.Sin(rollAngle) * coneFrac)
                + new Float3(0f, 0.12f, 0f),
                fwd);

            float speed = (2.4f + 5.6f * clampedPressure) * (0.78f + 0.44f * randSpeed);
            initialVelocity = coneDir * speed;
            addedAreaM2 = 0.045f + 0.065f * clampedPressure * (0.7f + 0.6f * randVol);
        }

        public static void ComputeKillImpactSprayVelocity(
            Float3 bulletDirWorld,
            bool isCriticalOrSever,
            int packetIndex,
            uint seed,
            out Float3 initialVelocity,
            out float addedAreaM2)
        {
            Float3 fwd = NormalizeOrDefault(bulletDirWorld, new Float3(0f, 0f, 1f));
            BuildOrthonormalBasis(fwd, out Float3 right, out Float3 up);

            uint h = MixSeed(seed, packetIndex + 313);
            float yawRad = (NextFloat01(ref h) * 2f - 1f) * (34.0f * DegToRad);
            float pitchRad = (NextFloat01(ref h) * 2f - 1f) * (34.0f * DegToRad);
            float loft = 0.15f + NextFloat01(ref h) * 0.23f;
            float randSpeed = NextFloat01(ref h);
            float randVol = NextFloat01(ref h);

            Float3 sprayDir = NormalizeOrDefault(
                fwd
                + right * MathF.Tan(yawRad)
                + up * MathF.Tan(pitchRad)
                + new Float3(0f, loft, 0f),
                fwd);

            float speedBase = isCriticalOrSever ? 6.2f : 4.6f;
            float speed = speedBase * (0.70f + 0.85f * randSpeed);
            initialVelocity = sprayDir * speed;
            addedAreaM2 = isCriticalOrSever
                ? (0.055f + 0.065f * randVol)
                : (0.038f + 0.042f * randVol);
        }

        private static uint MixSeed(uint seed, int salt)
        {
            uint z = seed ^ ((uint)salt * 0x9E3779B9u);
            if (z == 0u)
                z = 0x6D2B79F5u;
            z ^= z >> 16;
            z *= 0x85EBCA6Bu;
            z ^= z >> 13;
            z *= 0xC2B2AE35u;
            z ^= z >> 16;
            return z == 0u ? 0xA511E9B3u : z;
        }

        private static float NextFloat01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 65535.0f;
        }

        private static Float3 NormalizeOrDefault(Float3 v, Float3 fallback)
        {
            Float3 s = v.Sanitized();
            float magSq = s.MagnitudeSquared;
            if (!IsFinite(magSq) || magSq <= 1e-8f)
                return fallback;
            return s * (1.0f / MathF.Sqrt(magSq));
        }

        private static void BuildOrthonormalBasis(Float3 fwd, out Float3 right, out Float3 up)
        {
            Float3 refUp = MathF.Abs(fwd.Y) < 0.92f
                ? new Float3(0f, 1f, 0f)
                : new Float3(1f, 0f, 0f);
            right = NormalizeOrDefault(Cross(refUp, fwd), new Float3(1f, 0f, 0f));
            up = NormalizeOrDefault(Cross(fwd, right), new Float3(0f, 1f, 0f));
        }

        private static Float3 Cross(Float3 a, Float3 b)
        {
            return new Float3(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float Clamp01(float value)
        {
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }
    }
}
