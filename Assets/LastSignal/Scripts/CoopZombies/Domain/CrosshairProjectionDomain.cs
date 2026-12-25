using System;

namespace LastSignal.CoopZombies.Domain
{
    public struct CrosshairProjectionConfig
    {
        public float MaxDeadzoneRadiusNorm;
        public float BaseSpreadPixels;
        public float MoveSpreadPixels;
        public float AirSpreadPixels;
        public float MaxTotalSpreadPixels;

        public static CrosshairProjectionConfig CreateDefault()
        {
            return new CrosshairProjectionConfig
            {
                MaxDeadzoneRadiusNorm = 0.040f,
                BaseSpreadPixels = 8.0f,
                MoveSpreadPixels = 14.0f,
                AirSpreadPixels = 22.0f,
                MaxTotalSpreadPixels = 64.0f
            };
        }
    }

    public struct CrosshairProjectionResult
    {
        public float NormalizedOffsetX;
        public float NormalizedOffsetY;
        public float DynamicSpreadPixels;
        public float CrosshairAlpha;
    }

    /// <summary>
    /// Pure C# muzzle-projected crosshair soft-knee deadzone clamp, ADS convergence,
    /// and dynamic spread evaluator (S-CHAR-05).
    /// Zero engine dependencies, zero allocations.
    /// </summary>
    public static class CrosshairProjectionDomain
    {
        public static CrosshairProjectionResult Evaluate(
            in CrosshairProjectionConfig config,
            float rawViewportX,
            float rawViewportY,
            float adsAlpha,
            bool staticCenterMode,
            float normalizedMoveSpeed,
            bool isGrounded,
            float recoilSpreadPixels)
        {
            float safeVx = SanitizeScalar(rawViewportX, 0.5f);
            float safeVy = SanitizeScalar(rawViewportY, 0.5f);
            float clampedAds = Clamp(SanitizeScalar(adsAlpha, 0f), 0f, 1f);
            float s = Clamp(SanitizeScalar(normalizedMoveSpeed, 0f), 0f, 1.5f);
            float safeRecoil = Math.Max(0f, SanitizeScalar(recoilSpreadPixels, 0f));

            float dx = safeVx - 0.5f;
            float dy = safeVy - 0.5f;
            float rMax = Math.Max(0.001f, SanitizePositive(config.MaxDeadzoneRadiusNorm, 0.040f));
            double rSq = (double)dx * dx + (double)dy * dy;
            float r = (float)Math.Sqrt(rSq);

            float clampedX = 0f;
            float clampedY = 0f;
            if (r > 1e-6f)
            {
                double rClamped = rMax * Math.Tanh((double)r / rMax);
                float scale = (float)(rClamped / r);
                clampedX = dx * scale;
                clampedY = dy * scale;
            }

            float finalX;
            float finalY;
            if (staticCenterMode)
            {
                finalX = 0f;
                finalY = 0f;
            }
            else
            {
                float hipWeight = 1.0f - clampedAds;
                finalX = clampedX * hipWeight;
                finalY = clampedY * hipWeight;
            }

            float alpha = Clamp(1.0f - (clampedAds * 1.35f), 0.0f, 1.0f);

            float baseSpread = Math.Max(0f, SanitizeScalar(config.BaseSpreadPixels, 8.0f));
            float moveSpread = Math.Max(0f, SanitizeScalar(config.MoveSpreadPixels, 14.0f));
            float airSpread = Math.Max(0f, SanitizeScalar(config.AirSpreadPixels, 22.0f));
            float maxTotalSpread = SanitizePositive(config.MaxTotalSpreadPixels, 64.0f);

            float g = isGrounded ? 1.0f : 0.0f;
            float spread = baseSpread + (moveSpread * s) + (airSpread * (1.0f - g)) + safeRecoil;
            spread = Clamp(spread, 0f, maxTotalSpread);

            return new CrosshairProjectionResult
            {
                NormalizedOffsetX = finalX,
                NormalizedOffsetY = finalY,
                DynamicSpreadPixels = spread,
                CrosshairAlpha = alpha
            };
        }

        private static float SanitizeScalar(float value, float fallback)
        {
            return (float.IsNaN(value) || float.IsInfinity(value)) ? fallback : value;
        }

        private static float SanitizePositive(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
                return fallback;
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
