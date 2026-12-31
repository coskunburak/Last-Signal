using System;

namespace LastSignal.CoopZombies.Domain
{
    public static class BallisticPropImpulseDomain
    {
        public const float MaxSingleImpactImpulseNs = 28.0f;
        public const float MaxPropLinearSpeedMps = 12.0f;
        public const float MaxPropAngularSpeedRad = 18.0f;
        public const float SleepLinearSpeedThresholdMps = 0.08f;
        public const float SleepAngularSpeedThresholdRad = 0.12f;
        public const float SleepSettleDurationSec = 2.50f;
        public const float UpwardLiftBiasFactor = 0.18f;
        public const float RicochetImpulseFactor = 0.45f;

        public static float ComputeEffectiveImpulseNs(
            float rawCaliberImpulseNs,
            float energyRatio01,
            float propMassKg,
            float propImpulseMultiplier,
            bool isRicochet)
        {
            if (float.IsNaN(rawCaliberImpulseNs) || float.IsInfinity(rawCaliberImpulseNs) || rawCaliberImpulseNs <= 0f)
                return 0f;
            if (float.IsNaN(energyRatio01) || float.IsInfinity(energyRatio01) || energyRatio01 <= 0f)
                return 0f;
            if (float.IsNaN(propMassKg) || float.IsInfinity(propMassKg) || propMassKg <= 0.001f)
                return 0f;
            if (float.IsNaN(propImpulseMultiplier) || float.IsInfinity(propImpulseMultiplier) || propImpulseMultiplier <= 0f)
                return 0f;

            float clampedEnergy = energyRatio01 >= 1f ? 1f : energyRatio01;
            float scaled = rawCaliberImpulseNs * clampedEnergy * propImpulseMultiplier;
            if (isRicochet)
                scaled *= RicochetImpulseFactor;

            float massSpeedCap = propMassKg * MaxPropLinearSpeedMps;
            float upperCap = Math.Min(MaxSingleImpactImpulseNs, massSpeedCap);
            return Math.Max(0f, Math.Min(upperCap, scaled));
        }

        public static bool EvaluateShouldForceSleep(
            float linearSpeedMps,
            float angularSpeedRad,
            ref float quietAccumSec,
            float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return false;
            if (float.IsNaN(linearSpeedMps) || float.IsInfinity(linearSpeedMps) ||
                float.IsNaN(angularSpeedRad) || float.IsInfinity(angularSpeedRad))
            {
                quietAccumSec = 0f;
                return false;
            }

            if (linearSpeedMps <= SleepLinearSpeedThresholdMps &&
                angularSpeedRad <= SleepAngularSpeedThresholdRad)
            {
                quietAccumSec += dt;
                return quietAccumSec >= SleepSettleDurationSec;
            }

            quietAccumSec = 0f;
            return false;
        }
    }
}
