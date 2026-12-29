using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct BarricadePlankLayoutOffset
    {
        public readonly float OffsetX;
        public readonly float OffsetY;
        public readonly float OffsetZ;
        public readonly float PitchDegX;
        public readonly float YawDegY;
        public readonly float RollDegZ;
        public readonly float ScaleMultX;
        public readonly float ScaleMultY;
        public readonly float ScaleMultZ;
        public readonly float WeatheredTintFactor;
        public readonly float ApproachSideSign;

        public BarricadePlankLayoutOffset(
            float offsetX,
            float offsetY,
            float offsetZ,
            float pitchDegX,
            float yawDegY,
            float rollDegZ,
            float scaleMultX,
            float scaleMultY,
            float scaleMultZ,
            float weatheredTintFactor,
            float approachSideSign)
        {
            OffsetX = offsetX;
            OffsetY = offsetY;
            OffsetZ = offsetZ;
            PitchDegX = pitchDegX;
            YawDegY = yawDegY;
            RollDegZ = rollDegZ;
            ScaleMultX = scaleMultX;
            ScaleMultY = scaleMultY;
            ScaleMultZ = scaleMultZ;
            WeatheredTintFactor = weatheredTintFactor;
            ApproachSideSign = approachSideSign;
        }
    }

    /// <summary>
    /// Deterministic pure-C# math for Black Ops Zombies style crooked barricade plank silhouettes,
    /// two-stage magnetic fly-in slam curves, neighbor rattle, escalating audio pitch, and camera kick.
    /// Zero allocations, no UnityEngine dependency.
    /// </summary>
    public static class BarricadeFeelDomain
    {
        public const float RepairFlyInDurationSeconds = 0.34f;
        public const float ImpactContactNormalized = 0.56f;
        public const float MaxOvertravelDepthMeters = 0.048f;
        public const float NeighborRattleDurationSeconds = 0.14f;
        public const float CarpenterPlankStaggerSeconds = 0.065f;
        public const float CarpenterWindowStaggerSeconds = 0.045f;
        public const float LocalCameraKickMaxDistanceMeters = 4.2f;

        private const uint DefaultWindowSeed = 0x9E3779B9u;

        // 6-plank improvised blueprint modeled after Black Ops Zombies windows:
        // two pronounced diagonal cross-braces (slots 2 & 4) plus staggered crooked rails.
        private static readonly float[] BaseRollsDeg = { -7.5f, 8.5f, -14.5f, 6.8f, 13.8f, -8.2f };
        private static readonly float[] BaseRollJittersDeg = { 2.5f, 2.5f, 2.8f, 2.4f, 2.6f, 2.6f };
        private static readonly float[] BaseYShiftsMeters = { 0f, 0f, 0.035f, 0f, -0.030f, 0f };
        private static readonly float[] BaseZLayersMeters = { -0.048f, -0.024f, 0.004f, -0.036f, 0.032f, 0.056f };
        private static readonly float[] BaseScaleXMins = { 0.99f, 0.98f, 1.04f, 0.98f, 1.04f, 0.99f };
        private static readonly float[] BaseScaleXMaxs = { 1.04f, 1.05f, 1.08f, 1.04f, 1.08f, 1.05f };

        public static uint HashSocketId(string socketId)
        {
            if (string.IsNullOrEmpty(socketId))
                return DefaultWindowSeed;

            uint hash = 2166136261u;
            for (int i = 0; i < socketId.Length; i++)
            {
                hash ^= socketId[i];
                hash *= 16777619u;
            }

            return hash == 0u ? DefaultWindowSeed : hash;
        }

        public static BarricadePlankLayoutOffset ComputeCrookedPlankLayout(uint windowSeed, int plankIndex, int totalPlanks)
        {
            uint seed = windowSeed == 0u ? DefaultWindowSeed : windowSeed;
            int slot = ((plankIndex % 6) + 6) % 6;
            int cycle = plankIndex / 6;

            float paritySign = (seed & 1u) != 0u ? -1f : 1f;
            float rRoll = SampleSignedUnit(seed, slot * 17 + 1 + cycle * 31);
            float rX = SampleSignedUnit(seed, slot * 17 + 2);
            float rY = SampleSignedUnit(seed, slot * 17 + 3);
            float rZ = SampleSignedUnit(seed, slot * 17 + 4);
            float rPitch = SampleSignedUnit(seed, slot * 17 + 5);
            float rYaw = SampleSignedUnit(seed, slot * 17 + 6);
            float rScaleX = SampleUnit01(seed, slot * 17 + 7);
            float rScaleY = SampleUnit01(seed, slot * 17 + 8);
            float rScaleZ = SampleUnit01(seed, slot * 17 + 9);
            float rTint = SampleUnit01(seed, slot * 17 + 10);

            float rawRoll = (BaseRollsDeg[slot] * paritySign) + (rRoll * BaseRollJittersDeg[slot]);
            float rollSign = rawRoll < 0f ? -1f : 1f;
            float absRoll = rawRoll < 0f ? -rawRoll : rawRoll;
            if (absRoll < 4.0f) absRoll = 4.0f;
            else if (absRoll > 18.0f) absRoll = 18.0f;
            float rollDegZ = rollSign * absRoll;

            float offsetX = rX * 0.085f;
            float offsetY = BaseYShiftsMeters[slot] + (rY * 0.025f);
            if (offsetY < -0.060f) offsetY = -0.060f;
            else if (offsetY > 0.060f) offsetY = 0.060f;

            // Keep Z separation distinct across neighbors and cleanly bounded inside 0.35m jamb posts.
            float offsetZ = BaseZLayersMeters[slot] + (rZ * 0.004f);
            if (offsetZ < -0.058f) offsetZ = -0.058f;
            else if (offsetZ > 0.064f) offsetZ = 0.064f;

            float pitchDegX = rPitch * 1.8f;
            float yawDegY = rYaw * 2.4f;

            float scaleMultX = Lerp(BaseScaleXMins[slot], BaseScaleXMaxs[slot], rScaleX);
            float scaleMultY = Lerp(0.88f, 1.14f, rScaleY);
            float scaleMultZ = Lerp(0.60f, 0.78f, rScaleZ);
            float weatheredTint = Lerp(0.74f, 1.10f, rTint);

            float approachSideSign = (((slot + (int)(seed & 3u)) & 1) == 0) ? 1f : -1f;

            return new BarricadePlankLayoutOffset(
                offsetX,
                offsetY,
                offsetZ,
                pitchDegX,
                yawDegY,
                rollDegZ,
                scaleMultX,
                scaleMultY,
                scaleMultZ,
                weatheredTint,
                approachSideSign);
        }

        public static void EvaluateRepairFlyIn(
            float normalizedTime01,
            out float travelAlpha,
            out float slamOvertravelZ,
            out float settleRollDeg,
            out bool isPastImpact)
        {
            float t = Clamp01(normalizedTime01);
            if (t < ImpactContactNormalized)
            {
                float u = t / ImpactContactNormalized;
                travelAlpha = u * u * (0.35f + 0.65f * u);
                slamOvertravelZ = 0f;
                settleRollDeg = 0f;
                isPastImpact = false;
                return;
            }

            travelAlpha = 1f;
            isPastImpact = true;
            if (t >= 1f)
            {
                slamOvertravelZ = 0f;
                settleRollDeg = 0f;
                return;
            }

            float post = Clamp01((t - ImpactContactNormalized) / (1f - ImpactContactNormalized));
            float damp = (float)Math.Exp(-6.5 * post);
            slamOvertravelZ = MaxOvertravelDepthMeters * damp * (float)Math.Sin(post * Math.PI * 2.0);
            settleRollDeg = 2.4f * damp * (float)Math.Sin(post * Math.PI * 3.0);
        }

        public static void EvaluateNeighborRattle(
            float elapsedSec,
            float durationSec,
            float phaseOffset,
            out float offsetZ,
            out float offsetY,
            out float rollDeg)
        {
            if (durationSec <= 0.0001f || elapsedSec < 0f || elapsedSec >= durationSec ||
                float.IsNaN(elapsedSec) || float.IsInfinity(elapsedSec))
            {
                offsetZ = 0f;
                offsetY = 0f;
                rollDeg = 0f;
                return;
            }

            float u = elapsedSec / durationSec;
            float env = (1f - u) * (1f - u);
            float angle = (elapsedSec * 42.0f) + phaseOffset;
            float s = (float)Math.Sin(angle);
            float c = (float)Math.Cos(angle * 0.85f);

            offsetZ = s * 0.011f * env;
            offsetY = c * 0.007f * env;
            rollDeg = s * 1.15f * env;
        }

        public static float ComputeRepairSlamPitch(int newPlankCount, int maxPlanks, uint seed)
        {
            int safeMax = maxPlanks > 1 ? maxPlanks : 6;
            int clampedCount = newPlankCount < 1 ? 1 : (newPlankCount > safeMax ? safeMax : newPlankCount);
            float progress = (clampedCount - 1) / (float)(safeMax - 1);
            float basePitch = Lerp(0.93f, 1.09f, progress);
            float jitter = SampleSignedUnit(seed == 0u ? DefaultWindowSeed : seed, clampedCount * 29) * 0.018f;
            float pitch = basePitch + jitter;
            if (pitch < 0.85f) return 0.85f;
            if (pitch > 1.20f) return 1.20f;
            return pitch;
        }

        public static void ComputeRepairCameraKick(
            int newPlankCount,
            int maxPlanks,
            float sideSign,
            float cameraMotionScale01,
            float distanceMeters,
            out float pitchDeg,
            out float rollDeg)
        {
            if (float.IsNaN(distanceMeters) || float.IsInfinity(distanceMeters) ||
                float.IsNaN(cameraMotionScale01) || float.IsInfinity(cameraMotionScale01) ||
                distanceMeters < 0f || distanceMeters > LocalCameraKickMaxDistanceMeters ||
                cameraMotionScale01 <= 0.0001f)
            {
                pitchDeg = 0f;
                rollDeg = 0f;
                return;
            }

            float motionScale = Clamp01(cameraMotionScale01);
            float falloff = 1f - (distanceMeters / LocalCameraKickMaxDistanceMeters);
            int safeMax = maxPlanks > 1 ? maxPlanks : 6;
            bool isFinalSeal = newPlankCount >= safeMax;
            float pitchSealMult = isFinalSeal ? 1.38f : 1.0f;
            float rollSealMult = isFinalSeal ? 1.30f : 1.0f;
            float dir = sideSign < 0f ? -1f : 1f;

            pitchDeg = -0.68f * pitchSealMult * falloff * motionScale;
            rollDeg = 0.48f * dir * rollSealMult * falloff * motionScale;
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value)) return 0f;
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * t;
        }

        private static float SampleUnit01(uint seed, int index)
        {
            uint h = seed ^ ((uint)(index + 1) * 0x9E3779B9u);
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return (h & 0xFFFFu) / 65535.0f;
        }

        private static float SampleSignedUnit(uint seed, int index)
        {
            return SampleUnit01(seed, index) * 2.0f - 1.0f;
        }
    }
}
