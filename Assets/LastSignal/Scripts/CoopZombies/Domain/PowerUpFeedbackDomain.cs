using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Immutable visual and timing specification for a Power-Up pickup banner and edge vignette flash.
    /// </summary>
    public readonly struct PowerUpVisualSpec
    {
        public readonly PowerUpType Type;
        public readonly string BannerTitle;
        public readonly float FlashR;
        public readonly float FlashG;
        public readonly float FlashB;
        public readonly float FlashMaxAlpha;
        public readonly float FlashDurationSeconds;
        public readonly bool IsTimedBuff;
        public readonly float LowTimeBlinkThresholdSeconds;

        public PowerUpVisualSpec(
            PowerUpType type,
            string bannerTitle,
            float r,
            float g,
            float b,
            float maxAlpha,
            float flashDurationSeconds,
            bool isTimedBuff,
            float lowTimeBlinkThresholdSeconds = 5.0f)
        {
            Type = type;
            BannerTitle = bannerTitle;
            FlashR = r;
            FlashG = g;
            FlashB = b;
            FlashMaxAlpha = maxAlpha;
            FlashDurationSeconds = flashDurationSeconds;
            IsTimedBuff = isTimedBuff;
            LowTimeBlinkThresholdSeconds = lowTimeBlinkThresholdSeconds;
        }
    }

    /// <summary>
    /// Pure C# Power-Up visual specification table, ReducedFlash clamp, and &lt; 5.0s urgency blink solver.
    /// </summary>
    public static class PowerUpFeedbackDomain
    {
        public const float MaxSafeFlashAlpha = 0.32f;
        public const float ReducedFlashMaxAlpha = 0.10f;
        public const float LowTimeThresholdSeconds = 5.0f;
        public const float DefaultFlashDurationSeconds = 0.285f;

        private static readonly PowerUpVisualSpec MaxAmmoSpec = new PowerUpVisualSpec(
            PowerUpType.MaxAmmo, "MAX AMMO", 0.18f, 0.86f, 1.00f, 0.28f, DefaultFlashDurationSeconds, isTimedBuff: false);

        private static readonly PowerUpVisualSpec InstaDismemberSpec = new PowerUpVisualSpec(
            PowerUpType.InstaDismember, "INSTA-DISMEMBER", 0.95f, 0.16f, 0.18f, 0.30f, DefaultFlashDurationSeconds, isTimedBuff: true);

        private static readonly PowerUpVisualSpec DoubleSignalSpec = new PowerUpVisualSpec(
            PowerUpType.DoubleSignal, "DOUBLE SIGNAL (2X)", 1.00f, 0.78f, 0.16f, 0.28f, DefaultFlashDurationSeconds, isTimedBuff: true);

        private static readonly PowerUpVisualSpec PowerSurgeSpec = new PowerUpVisualSpec(
            PowerUpType.PowerSurge, "POWER SURGE", 0.76f, 0.30f, 0.96f, 0.28f, DefaultFlashDurationSeconds, isTimedBuff: true);

        private static readonly PowerUpVisualSpec CarpenterSpec = new PowerUpVisualSpec(
            PowerUpType.Carpenter, "CARPENTER", 1.00f, 0.58f, 0.18f, 0.26f, DefaultFlashDurationSeconds, isTimedBuff: false);

        public static PowerUpVisualSpec GetSpec(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.MaxAmmo: return MaxAmmoSpec;
                case PowerUpType.InstaDismember: return InstaDismemberSpec;
                case PowerUpType.DoubleSignal: return DoubleSignalSpec;
                case PowerUpType.PowerSurge: return PowerSurgeSpec;
                case PowerUpType.Carpenter: return CarpenterSpec;
                default: return MaxAmmoSpec;
            }
        }

        public static float GetEffectiveFlashAlpha(in PowerUpVisualSpec spec, bool reducedFlash)
        {
            float cap = reducedFlash ? ReducedFlashMaxAlpha : MaxSafeFlashAlpha;
            if (float.IsNaN(spec.FlashMaxAlpha) || float.IsInfinity(spec.FlashMaxAlpha) || spec.FlashMaxAlpha <= 0f)
                return 0f;
            return spec.FlashMaxAlpha < cap ? spec.FlashMaxAlpha : cap;
        }

        /// <summary>
        /// Computes a 4 Hz -&gt; 8 Hz urgency alpha pulse when remainingSeconds &lt;= 5.0s,
        /// or slower 2 Hz -&gt; 3.5 Hz softened pulse when reducedFlash is enabled.
        /// </summary>
        public static float ComputeLowTimeBlinkAlpha(float remainingSeconds, float simTime, bool reducedFlash = false)
        {
            if (float.IsNaN(remainingSeconds) || float.IsInfinity(remainingSeconds) || remainingSeconds <= 0f || remainingSeconds > LowTimeThresholdSeconds)
                return 1.0f;

            float safeTime = (float.IsNaN(simTime) || float.IsInfinity(simTime)) ? 0f : simTime;
            float urgency01 = 1f - (remainingSeconds / LowTimeThresholdSeconds);
            if (urgency01 < 0f) urgency01 = 0f;
            if (urgency01 > 1f) urgency01 = 1f;

            float hz = reducedFlash
                ? (2.0f + 1.5f * urgency01)
                : (4.0f + 4.0f * urgency01);

            float wave01 = 0.5f + 0.5f * (float)Math.Sin(safeTime * hz * Math.PI * 2.0);
            float minAlpha = reducedFlash ? 0.55f : 0.30f;
            return minAlpha + (1f - minAlpha) * wave01;
        }
    }
}
