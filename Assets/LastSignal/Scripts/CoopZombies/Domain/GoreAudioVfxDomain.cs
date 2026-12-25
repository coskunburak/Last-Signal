using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct CrunchAudioSchedule
    {
        public readonly float SubBassDelaySec;
        public readonly float BoneCrackDelaySec;
        public readonly float WetBurstDelaySec;
        public readonly float IntensityScale;

        public CrunchAudioSchedule(
            float subBassDelaySec,
            float boneCrackDelaySec,
            float wetBurstDelaySec,
            float intensityScale)
        {
            SubBassDelaySec = subBassDelaySec;
            BoneCrackDelaySec = boneCrackDelaySec;
            WetBurstDelaySec = wetBurstDelaySec;
            IntensityScale = intensityScale;
        }
    }

    public readonly struct PointBlankLensBloodPlan
    {
        public readonly int DropletCount;
        public readonly float Intensity;
        public readonly float DurationSec;

        public PointBlankLensBloodPlan(int dropletCount, float intensity, float durationSec)
        {
            DropletCount = dropletCount;
            Intensity = intensity;
            DurationSec = durationSec;
        }
    }

    /// <summary>
    /// Pure C# deterministic timing envelopes, pool math, and audio schedules for S-GORE-03:
    /// arterial fountain pressure (1.25s, 3 heartbeat spurts), expanding floor blood pools (0.25m -> 1.35m),
    /// 4-layer KF2 crunch timings, ballistic gib exit cones (+-30 deg, 400-900 deg/s), and &lt; 3.5m lens blood.
    /// Zero engine references, zero allocations.
    /// </summary>
    public static class GoreAudioVfxDomain
    {
        public const float MaxStepDtSec = 0.05f;

        public const float DefaultArterialDurationSec = 1.25f;
        public const float ArterialPulseFrequencyHz = 2.4f;

        public const float DefaultBloodPoolDurationSec = 2.5f;
        public const float DefaultBloodPoolMinRadiusM = 0.25f;
        public const float DefaultBloodPoolMaxRadiusM = 1.35f;

        public const float PointBlankMaxDistanceMeters = 3.5f;
        public const float PointBlankCloseDistanceMeters = 2.0f;
        public const float LensBloodDurationSec = 1.80f;

        public const float WetBurstStaggerSec = 0.018f;
        public const float GibFloorDropMinDelaySec = 0.16f;
        public const float GibFloorDropMaxDelaySec = 0.35f;

        public const float GibExitConeHalfAngleDeg = 30.0f;
        public const float CosGibExitConeHalfAngle = 0.8660254f; // cos(30 deg)
        public const float GibMinSpinDegPerSec = 400.0f;
        public const float GibMaxSpinDegPerSec = 900.0f;

        public const int HeadPopGibMinCount = 8;
        public const int HeadPopGibMaxCount = 10;
        public const int LimbSeverGibCount = 4;

        private const float ClampInnerCos = 0.8746197f; // ~29 deg safety margin
        private const float ClampInnerSin = 0.4848096f;

        public static float ClampDt(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepDtSec ? MaxStepDtSec : dt;
        }

        public static float EvaluateArterialPressure(float elapsedSec, float durationSec = DefaultArterialDurationSec)
        {
            if (float.IsNaN(elapsedSec) || float.IsInfinity(elapsedSec) ||
                float.IsNaN(durationSec) || float.IsInfinity(durationSec) ||
                durationSec <= 1e-4f || elapsedSec < 0f || elapsedSec >= durationSec)
            {
                return 0f;
            }

            float normalized = Clamp01(elapsedSec / durationSec);
            float decay = MathF.Pow(1.0f - normalized, 1.4f);
            float pulseSin = MathF.Max(0f, MathF.Sin(2.0f * MathF.PI * ArterialPulseFrequencyHz * elapsedSec));
            return decay * (0.45f + 0.55f * pulseSin * pulseSin);
        }

        public static float EvaluateBloodPoolRadius(
            float elapsedSec,
            float durationSec = DefaultBloodPoolDurationSec,
            float minRadiusM = DefaultBloodPoolMinRadiusM,
            float maxRadiusM = DefaultBloodPoolMaxRadiusM)
        {
            float safeMin = IsFinite(minRadiusM) && minRadiusM >= 0f ? minRadiusM : DefaultBloodPoolMinRadiusM;
            float safeMax = IsFinite(maxRadiusM) && maxRadiusM >= safeMin ? maxRadiusM : MathF.Max(safeMin, DefaultBloodPoolMaxRadiusM);

            if (float.IsNaN(elapsedSec) || float.IsInfinity(elapsedSec) || elapsedSec <= 0f)
                return safeMin;

            float safeDuration = IsFinite(durationSec) && durationSec > 1e-4f ? durationSec : DefaultBloodPoolDurationSec;
            float u = Clamp01(elapsedSec / safeDuration);
            float oneMinus = 1.0f - u;
            float easeOut = 1.0f - (oneMinus * oneMinus * oneMinus);
            return safeMin + (safeMax - safeMin) * easeOut;
        }

        public static CrunchAudioSchedule ComputeCrunchSchedule(bool isHeadPop, float caliberEnergy)
        {
            float safeEnergy = IsFinite(caliberEnergy) && caliberEnergy > 0f ? caliberEnergy : 0f;
            float baseScale = isHeadPop ? 0.78f : 0.56f;
            float intensity = Clamp(baseScale + 0.002f * safeEnergy, 0.50f, 1.00f);

            return new CrunchAudioSchedule(
                subBassDelaySec: 0.000f,
                boneCrackDelaySec: 0.000f,
                wetBurstDelaySec: WetBurstStaggerSec,
                intensityScale: intensity);
        }

        public static PointBlankLensBloodPlan EvaluatePointBlankLensBlood(float distanceMeters, bool reducedGore)
        {
            if (reducedGore || !IsFinite(distanceMeters) || distanceMeters < 0f || distanceMeters >= PointBlankMaxDistanceMeters)
                return new PointBlankLensBloodPlan(0, 0f, 0f);

            float intensity = Clamp(1.0f - (distanceMeters / PointBlankMaxDistanceMeters), 0.25f, 1.0f);
            int droplets = distanceMeters < PointBlankCloseDistanceMeters ? 3 : 2;
            return new PointBlankLensBloodPlan(droplets, intensity, LensBloodDurationSec);
        }

        public static int ResolveGibCount(bool isHeadPop, uint seed)
        {
            if (!isHeadPop)
                return LimbSeverGibCount;

            int span = (HeadPopGibMaxCount - HeadPopGibMinCount) + 1;
            return HeadPopGibMinCount + (int)(seed % (uint)span);
        }

        public static void ComputeBallisticGibVelocity(
            Float3 bulletDirWorld,
            float baseSpeedMps,
            int gibIndex,
            uint seed,
            out Float3 linearVelocity,
            out Float3 angularVelocityDeg,
            out float scaleMult)
        {
            Float3 fwd = NormalizeOrForward(bulletDirWorld);
            BuildOrthonormalBasis(fwd, out Float3 right, out Float3 up);

            uint h = seed ^ ((uint)(gibIndex + 1) * 0x9E3779B9u);
            if (h == 0u)
                h = 0x6D2B79F5u;

            float angle = NextFloat01(ref h) * 6.2831853f;
            float spreadFrac = NextFloat01(ref h) * 0.48f;
            float uSpeed = NextFloat01(ref h);
            float uSpinSpeed = NextFloat01(ref h);
            float uAxisX = NextFloat01(ref h) * 2f - 1f;
            float uAxisY = NextFloat01(ref h) * 2f - 1f;
            float uAxisZ = NextFloat01(ref h) * 2f - 1f;
            float uScale = NextFloat01(ref h);

            Float3 offset = right * (MathF.Cos(angle) * spreadFrac) + up * (MathF.Sin(angle) * spreadFrac);
            Float3 loft = new Float3(0f, 0.14f, 0f);
            Float3 cand = NormalizeOrForward(fwd + loft + offset);

            float dot = Dot(cand, fwd);
            Float3 dir;
            if (dot >= CosGibExitConeHalfAngle)
            {
                dir = cand;
            }
            else
            {
                Float3 perp = cand - fwd * dot;
                float perpMagSq = perp.MagnitudeSquared;
                Float3 perpUnit = perpMagSq > 1e-8f
                    ? perp * (1.0f / MathF.Sqrt(perpMagSq))
                    : up;
                dir = NormalizeOrForward(fwd * ClampInnerCos + perpUnit * ClampInnerSin);
            }

            float safeBase = (IsFinite(baseSpeedMps) && baseSpeedMps > 0.2f) ? baseSpeedMps : 5.6f;
            linearVelocity = dir * (safeBase * (0.78f + 0.48f * uSpeed));

            Float3 spinAxis = NormalizeOrForward(new Float3(
                MathF.Abs(uAxisX) < 0.1f ? ((gibIndex & 1) == 0 ? 0.6f : -0.6f) : uAxisX,
                uAxisY,
                uAxisZ));
            float spinSpeed = GibMinSpinDegPerSec + (GibMaxSpinDegPerSec - GibMinSpinDegPerSec) * uSpinSpeed;
            angularVelocityDeg = spinAxis * spinSpeed;

            scaleMult = 0.75f + 0.55f * uScale;
        }

        public static string FormatScheduleInvariant(in CrunchAudioSchedule schedule)
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "wet={0:0.###},int={1:0.##}",
                schedule.WetBurstDelaySec,
                schedule.IntensityScale);
        }

        private static Float3 NormalizeOrForward(Float3 v)
        {
            Float3 s = v.Sanitized();
            float magSq = s.MagnitudeSquared;
            if (!IsFinite(magSq) || magSq <= 1e-8f)
                return new Float3(0f, 0f, 1f);
            return s * (1.0f / MathF.Sqrt(magSq));
        }

        private static void BuildOrthonormalBasis(Float3 fwd, out Float3 right, out Float3 up)
        {
            Float3 refUp = MathF.Abs(fwd.Y) < 0.92f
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

        private static float Clamp01(float value)
        {
            if (value <= 0f) return 0f;
            if (value >= 1f) return 1f;
            return value;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
