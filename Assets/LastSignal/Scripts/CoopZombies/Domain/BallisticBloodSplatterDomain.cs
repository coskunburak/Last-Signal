using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum BloodSurfaceKind : byte
    {
        Floor = 0,
        VerticalWall = 1,
        Ceiling = 2
    }

    public readonly struct BallisticArcSegment
    {
        public readonly Float3 StartPos;
        public readonly Float3 EndPos;
        public readonly float StartTimeSec;
        public readonly float EndTimeSec;
        public readonly Float3 SegmentVelocity;

        public BallisticArcSegment(
            Float3 startPos,
            Float3 endPos,
            float startTimeSec,
            float endTimeSec,
            Float3 segmentVelocity)
        {
            StartPos = startPos;
            EndPos = endPos;
            StartTimeSec = startTimeSec;
            EndTimeSec = endTimeSec;
            SegmentVelocity = segmentVelocity;
        }
    }

    public readonly struct BallisticObliqueStretch
    {
        public readonly float WidthMeters;
        public readonly float LengthMeters;
        public readonly float AspectRatio;

        public BallisticObliqueStretch(float widthMeters, float lengthMeters, float aspectRatio)
        {
            WidthMeters = widthMeters;
            LengthMeters = lengthMeters;
            AspectRatio = aspectRatio;
        }
    }

    /// <summary>
    /// Pure C# zero-allocation ballistic blood trajectory solver.
    /// Computes 2-segment parabolic arcs, exact flight arrival delays, surface classifications,
    /// and oblique impact shear elongation without UnityEngine dependencies or particle callbacks.
    /// </summary>
    public static class BallisticBloodSplatterDomain
    {
        public const float GravityMps2 = 9.81f;
        public const float Segment1DurationSec = 0.22f;
        public const float Segment2EndDurationSec = 0.68f;
        public const float MaxBallisticWallRangeMeters = 5.50f;
        public const float MaxArrivalDelaySec = 0.65f;
        public const float MinArrivalDelaySec = 0.02f;
        public const float MaxObliqueElongationAspect = 2.35f;
        public const int MaxRaysPerSprayEvent = 4;

        private static readonly Float3 DefaultSafeVelocity = new Float3(0f, 0.8f, 4.0f);

        public static Float3 EvaluateParabolicPosition(Float3 p0, Float3 v0, float tSec)
        {
            Float3 safeP0 = p0.Sanitized();
            if (!IsFinite(tSec) || tSec <= 0f)
                return safeP0;

            Float3 safeV0 = v0.Sanitized();
            float t = tSec;
            return new Float3(
                safeP0.X + safeV0.X * t,
                safeP0.Y + safeV0.Y * t - 0.5f * GravityMps2 * t * t,
                safeP0.Z + safeV0.Z * t);
        }

        public static Float3 EvaluateParabolicVelocity(Float3 v0, float tSec)
        {
            Float3 safeV0 = v0.Sanitized();
            float t = IsFinite(tSec) && tSec > 0f ? tSec : 0f;
            return new Float3(
                safeV0.X,
                safeV0.Y - GravityMps2 * t,
                safeV0.Z);
        }

        public static void BuildTwoSegmentArc(
            Float3 origin,
            Float3 velocity,
            out BallisticArcSegment seg1,
            out BallisticArcSegment seg2)
        {
            Float3 safeOrigin = origin.Sanitized();
            Float3 safeVel = velocity.Sanitized();
            if (!IsFinite(safeVel.MagnitudeSquared) || safeVel.MagnitudeSquared <= 1e-5f)
                safeVel = DefaultSafeVelocity;

            Float3 pMid = EvaluateParabolicPosition(safeOrigin, safeVel, Segment1DurationSec);
            Float3 pEnd = EvaluateParabolicPosition(safeOrigin, safeVel, Segment2EndDurationSec);

            seg1 = new BallisticArcSegment(
                safeOrigin,
                pMid,
                0f,
                Segment1DurationSec,
                EvaluateParabolicVelocity(safeVel, Segment1DurationSec * 0.5f));

            seg2 = new BallisticArcSegment(
                pMid,
                pEnd,
                Segment1DurationSec,
                Segment2EndDurationSec,
                EvaluateParabolicVelocity(safeVel, (Segment1DurationSec + Segment2EndDurationSec) * 0.5f));
        }

        public static Float3 PerturbSprayVelocity(
            Float3 baseVelocity,
            int rayIndex,
            int totalRays,
            float coneSpreadRad,
            uint seed)
        {
            Float3 safeVel = baseVelocity.Sanitized();
            float magSq = safeVel.MagnitudeSquared;
            if (!IsFinite(magSq) || magSq <= 1e-5f)
                safeVel = DefaultSafeVelocity;

            if (rayIndex <= 0 || totalRays <= 1)
                return safeVel;

            float speed = MathF.Sqrt(safeVel.MagnitudeSquared);
            Float3 fwd = safeVel * (1.0f / speed);
            BuildOrthonormalBasis(fwd, out Float3 right, out Float3 up);

            float safeSpread = IsFinite(coneSpreadRad) && coneSpreadRad > 0f
                ? (coneSpreadRad > 1.2f ? 1.2f : coneSpreadRad)
                : 0.28f;

            uint h = seed ^ ((uint)(rayIndex + 1) * 0x9E3779B9u);
            if (h == 0u)
                h = 0x6D2B79F5u;

            float uSpeed = NextFloat01(ref h);
            float uPitch = NextFloat01(ref h);
            float uAzJitter = NextFloat01(ref h);
            float uElev = NextFloat01(ref h);
            float speedMult = 0.70f + 0.48f * uSpeed * uSpeed;

            // Asymmetric golden-angle distribution + power-law tilt so multi-ray splashes break vertical/horizontal alignment.
            const float goldenAngle = 2.39996323f;
            float baseAzimuth = rayIndex * goldenAngle + (seed & 255u) * 0.0245f;
            float azimuth = baseAzimuth + (uAzJitter - 0.5f) * 1.15f;
            float powerTilt = MathF.Pow(uPitch, 0.72f);
            float tiltTan = MathF.Tan(safeSpread * (0.28f + 0.92f * powerTilt));

            float verticalAsymmetry = (uElev - 0.42f) * tiltTan * 0.65f;
            Float3 lateral = right * MathF.Cos(azimuth) + up * (MathF.Sin(azimuth) + verticalAsymmetry);
            Float3 dir = NormalizeOrDefault(fwd + lateral * tiltTan, fwd);
            return dir * (speed * speedMult);
        }

        public static float ComputeImpactArrivalDelaySec(
            float segStartSec,
            float segEndSec,
            float hitFraction01)
        {
            float safeStart = IsFinite(segStartSec) && segStartSec >= 0f ? segStartSec : 0f;
            float safeEnd = IsFinite(segEndSec) && segEndSec >= safeStart ? segEndSec : safeStart;
            float t = safeStart + (safeEnd - safeStart) * Clamp01(hitFraction01);

            if (t < MinArrivalDelaySec) return MinArrivalDelaySec;
            if (t > MaxArrivalDelaySec) return MaxArrivalDelaySec;
            return t;
        }

        public static BloodSurfaceKind ClassifySurface(float normalY)
        {
            if (!IsFinite(normalY))
                return BloodSurfaceKind.Floor;

            if (normalY < -BloodDripAndCoagulationDomain.MaxVerticalWallNormalAbsY)
                return BloodSurfaceKind.Ceiling;

            if (BloodDripAndCoagulationDomain.IsVerticalWallSurface(normalY))
                return BloodSurfaceKind.VerticalWall;

            return BloodSurfaceKind.Floor;
        }

        public static BallisticObliqueStretch ComputeObliqueStretch(
            Float3 impactVelocityDir,
            Float3 surfaceNormal,
            float baseSizeMeters)
        {
            float safeBase = IsFinite(baseSizeMeters) && baseSizeMeters > 0.05f ? baseSizeMeters : 0.45f;
            Float3 velDir = NormalizeOrDefault(impactVelocityDir, new Float3(0f, -1f, 0f));
            Float3 normal = NormalizeOrDefault(surfaceNormal, new Float3(0f, 1f, 0f));

            float cosIncidence = MathF.Abs(velDir.X * normal.X + velDir.Y * normal.Y + velDir.Z * normal.Z);
            float grazing01 = 1.0f - Clamp01(cosIncidence);

            float aspect = 1.05f + (MaxObliqueElongationAspect - 1.05f) * grazing01;
            float width = safeBase * (1.0f - 0.18f * grazing01);
            float length = width * aspect;

            return new BallisticObliqueStretch(width, length, aspect);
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

        private static float NextFloat01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 65535.0f;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float Clamp01(float v)
        {
            if (!IsFinite(v) || v <= 0f) return 0f;
            if (v >= 1f) return 1f;
            return v;
        }
    }
}
