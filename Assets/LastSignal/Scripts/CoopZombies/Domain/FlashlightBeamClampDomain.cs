using System;

namespace LastSignal.CoopZombies.Domain
{
    public static class FlashlightBeamClampDomain
    {
        public const float DefaultNominalConeLengthMeters = 8.0f;
        public const float MinClampedLengthMeters = 0.45f;
        public const float WallPullbackMarginMeters = 0.08f;
        public const float ShortenSmoothRate = 28.0f;
        public const float ExtendSmoothRate = 10.0f;
        public const float BounceProximityNearMeters = 0.85f;
        public const float BounceProximityFarMeters = 6.50f;
        public const float BaselineOpenAirBounce = 0.15f;
        public const float BounceSmoothRate = 14.0f;
        public const float MaxStepSeconds = 0.05f;
    }

    public readonly struct BeamClampOutput
    {
        public readonly float ClampedLengthMeters;
        public readonly float LengthScaleFactor;
        public readonly float ClampUvMax;
        public readonly float WallProximityBounce01;
        public readonly float SafeBounceForwardOffsetMeters;

        public BeamClampOutput(
            float clampedLengthMeters,
            float lengthScaleFactor,
            float clampUvMax,
            float wallProximityBounce01,
            float safeBounceForwardOffsetMeters)
        {
            ClampedLengthMeters = clampedLengthMeters;
            LengthScaleFactor = lengthScaleFactor;
            ClampUvMax = clampUvMax;
            WallProximityBounce01 = wallProximityBounce01;
            SafeBounceForwardOffsetMeters = safeBounceForwardOffsetMeters;
        }

        public static BeamClampOutput Unclamped(float nominalLength = FlashlightBeamClampDomain.DefaultNominalConeLengthMeters)
        {
            float safeNominal = (float.IsNaN(nominalLength) || float.IsInfinity(nominalLength) || nominalLength <= 0.5f)
                ? FlashlightBeamClampDomain.DefaultNominalConeLengthMeters
                : nominalLength;

            return new BeamClampOutput(
                clampedLengthMeters: safeNominal,
                lengthScaleFactor: 1.0f,
                clampUvMax: 1.0f,
                wallProximityBounce01: FlashlightBeamClampDomain.BaselineOpenAirBounce,
                safeBounceForwardOffsetMeters: 0.65f);
        }
    }

    /// <summary>
    /// Pure C# deterministic solver for SphereCast beam occlusion retraction,
    /// shader UV clamp mapping, and wall-proximity bounce light coupling.
    /// </summary>
    public struct FlashlightBeamClampState
    {
        private float _currentLengthMeters;
        private float _currentBounce01;
        private bool _initialized;

        public void Reset(float nominalLengthMeters = FlashlightBeamClampDomain.DefaultNominalConeLengthMeters)
        {
            float safeNominal = SanitizeNominal(nominalLengthMeters);
            _currentLengthMeters = safeNominal;
            _currentBounce01 = FlashlightBeamClampDomain.BaselineOpenAirBounce;
            _initialized = false;
        }

        public BeamClampOutput Step(float rawHitDistanceMeters, bool hasHit, float nominalLengthMeters, float dt)
        {
            float nominal = SanitizeNominal(nominalLengthMeters);
            float clampedDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                ? 0f
                : (dt > FlashlightBeamClampDomain.MaxStepSeconds ? FlashlightBeamClampDomain.MaxStepSeconds : dt);

            bool validHit = hasHit
                && !float.IsNaN(rawHitDistanceMeters)
                && !float.IsInfinity(rawHitDistanceMeters)
                && rawHitDistanceMeters >= 0f;

            float targetLen = validHit
                ? Clamp(
                    rawHitDistanceMeters - FlashlightBeamClampDomain.WallPullbackMarginMeters,
                    FlashlightBeamClampDomain.MinClampedLengthMeters,
                    nominal)
                : nominal;

            float targetBounce;
            if (validHit)
            {
                float denom = FlashlightBeamClampDomain.BounceProximityFarMeters - FlashlightBeamClampDomain.BounceProximityNearMeters;
                float u = Clamp01((FlashlightBeamClampDomain.BounceProximityFarMeters - rawHitDistanceMeters) / denom);
                targetBounce = FlashlightBeamClampDomain.BaselineOpenAirBounce
                    + (1.0f - FlashlightBeamClampDomain.BaselineOpenAirBounce) * (u * u);
            }
            else
            {
                targetBounce = FlashlightBeamClampDomain.BaselineOpenAirBounce;
            }

            if (!_initialized || clampedDt <= 0f)
            {
                _currentLengthMeters = targetLen;
                _currentBounce01 = targetBounce;
                _initialized = true;
            }
            else
            {
                float lengthRate = targetLen < _currentLengthMeters
                    ? FlashlightBeamClampDomain.ShortenSmoothRate
                    : FlashlightBeamClampDomain.ExtendSmoothRate;
                float lengthAlpha = Clamp01(1.0f - (float)Math.Exp(-lengthRate * clampedDt));
                _currentLengthMeters = Lerp(_currentLengthMeters, targetLen, lengthAlpha);

                float bounceAlpha = Clamp01(1.0f - (float)Math.Exp(-FlashlightBeamClampDomain.BounceSmoothRate * clampedDt));
                _currentBounce01 = Lerp(_currentBounce01, targetBounce, bounceAlpha);
            }

            float clampedLen = Clamp(_currentLengthMeters, FlashlightBeamClampDomain.MinClampedLengthMeters, nominal);
            float scaleFactor = Clamp(clampedLen / nominal, 0.06f, 1.0f);
            float uvMax = Clamp(scaleFactor, 0.12f, 1.0f);
            float bounce01 = Clamp01(_currentBounce01);
            float safeForwardOffset = Math.Min(0.65f, Math.Max(0.18f, clampedLen * 0.45f));

            return new BeamClampOutput(clampedLen, scaleFactor, uvMax, bounce01, safeForwardOffset);
        }

        private static float SanitizeNominal(float nominalLengthMeters)
        {
            if (float.IsNaN(nominalLengthMeters) || float.IsInfinity(nominalLengthMeters) || nominalLengthMeters <= 0.5f)
                return FlashlightBeamClampDomain.DefaultNominalConeLengthMeters;
            return nominalLengthMeters;
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
                return 0f;
            if (value >= 1f)
                return 1f;
            return value;
        }

        private static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value) || value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Clamp01(t);
        }
    }
}
