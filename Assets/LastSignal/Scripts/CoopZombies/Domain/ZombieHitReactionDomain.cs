using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct ZombieHitReactionPlan
    {
        public readonly float SpinePitchDegrees;    // Negative = snap backward, Positive = hunch forward
        public readonly float SpineYawDegrees;      // LeftArm hit -> +Yaw (twist right), RightArm -> -Yaw
        public readonly float HeadSnapPitchDegrees; // Head hit -> sharp -30° snap back
        public readonly float FlinchDurationSeconds;// 0.14s - 0.22s elastic recovery
        public readonly float MicroStaggerSeconds;  // 0.10s / 0.14s speed slow (0.0s if immune/cooldown)
        public readonly float MicroStaggerSpeedMul; // 0.35f (65% slow) for standard, 0.70f for Boss/Brute
        public readonly bool TriggerHeadPop;        // Lethal Head hit (or InstaDismember)
        public readonly bool TriggerLegStumble;     // Leg hit above stagger threshold

        public ZombieHitReactionPlan(
            float spinePitchDegrees,
            float spineYawDegrees,
            float headSnapPitchDegrees,
            float flinchDurationSeconds,
            float microStaggerSeconds,
            float microStaggerSpeedMul,
            bool triggerHeadPop,
            bool triggerLegStumble)
        {
            SpinePitchDegrees = spinePitchDegrees;
            SpineYawDegrees = spineYawDegrees;
            HeadSnapPitchDegrees = headSnapPitchDegrees;
            FlinchDurationSeconds = flinchDurationSeconds;
            MicroStaggerSeconds = microStaggerSeconds;
            MicroStaggerSpeedMul = microStaggerSpeedMul;
            TriggerHeadPop = triggerHeadPop;
            TriggerLegStumble = triggerLegStumble;
        }
    }

    /// <summary>
    /// Computes locational bone-flinch impulses and anti-stunlock micro-stagger cooldowns.
    /// Pure C# domain model with zero engine references.
    /// </summary>
    public sealed class ZombieHitReactionDomain
    {
        public const float StandardMicroStaggerSeconds = 0.10f;
        public const float LegMicroStaggerSeconds = 0.14f;
        public const float MicroStaggerCooldownSeconds = 0.35f; // Prevents infinite SMG stunlock
        public const float StandardSpeedMultiplier = 0.35f;
        public const float HeavyEnemySpeedMultiplier = 0.70f;
        public const float MinTorsoDamageScale = 0.50f;
        public const float MaxTorsoDamageScale = 1.35f;

        private float _lastMicroStaggerEndTime = -10f;

        public ZombieHitReactionPlan ComputeReaction(
            HitZoneKind hitZone,
            float damageRatioOfMaxHp,
            bool isLethal,
            bool isHeavyOrBoss,
            float simTime)
        {
            float safeRatio = IsFinite(damageRatioOfMaxHp) && damageRatioOfMaxHp > 0f ? damageRatioOfMaxHp : 0f;
            float safeSimTime = IsFinite(simTime) ? simTime : 0f;
            float torsoScale = Clamp(safeRatio * 2.5f, MinTorsoDamageScale, MaxTorsoDamageScale);

            float spinePitch;
            float spineYaw;
            float headSnapPitch;
            float flinchDuration;
            float desiredStagger;
            bool triggerHeadPop = false;
            bool triggerLegStumble = false;

            switch (hitZone)
            {
                case HitZoneKind.Head:
                    spinePitch = -10f;
                    spineYaw = 0f;
                    headSnapPitch = -30f;
                    flinchDuration = 0.18f;
                    desiredStagger = StandardMicroStaggerSeconds;
                    triggerHeadPop = isLethal;
                    break;

                case HitZoneKind.LeftArm:
                    spinePitch = -8f;
                    spineYaw = 22f;
                    headSnapPitch = -6f;
                    flinchDuration = 0.18f;
                    desiredStagger = StandardMicroStaggerSeconds;
                    break;

                case HitZoneKind.RightArm:
                    spinePitch = -8f;
                    spineYaw = -22f;
                    headSnapPitch = -6f;
                    flinchDuration = 0.18f;
                    desiredStagger = StandardMicroStaggerSeconds;
                    break;

                case HitZoneKind.Torso:
                    spinePitch = -18f * torsoScale;
                    spineYaw = 0f;
                    headSnapPitch = -8f * torsoScale;
                    flinchDuration = 0.18f;
                    desiredStagger = StandardMicroStaggerSeconds;
                    break;

                case HitZoneKind.ArmorVest:
                    spinePitch = -18f * torsoScale;
                    spineYaw = 0f;
                    headSnapPitch = -8f * torsoScale;
                    flinchDuration = 0.16f;
                    desiredStagger = StandardMicroStaggerSeconds;
                    break;

                case HitZoneKind.LeftLeg:
                    spinePitch = 14f;
                    spineYaw = 8f;
                    headSnapPitch = 10f;
                    flinchDuration = 0.22f;
                    desiredStagger = LegMicroStaggerSeconds;
                    triggerLegStumble = true;
                    break;

                case HitZoneKind.RightLeg:
                    spinePitch = 14f;
                    spineYaw = -8f;
                    headSnapPitch = 10f;
                    flinchDuration = 0.22f;
                    desiredStagger = LegMicroStaggerSeconds;
                    triggerLegStumble = true;
                    break;

                case HitZoneKind.BossNodule:
                    spinePitch = -16f * torsoScale;
                    spineYaw = 0f;
                    headSnapPitch = -18f;
                    flinchDuration = 0.20f;
                    desiredStagger = StandardMicroStaggerSeconds;
                    break;

                default:
                    spinePitch = -18f * torsoScale;
                    spineYaw = 0f;
                    headSnapPitch = -8f * torsoScale;
                    flinchDuration = 0.18f;
                    desiredStagger = StandardMicroStaggerSeconds;
                    break;
            }

            float microStaggerSeconds = 0f;
            float microStaggerSpeedMul = 1.0f;

            if (!isLethal &&
                desiredStagger > 0f &&
                safeSimTime >= _lastMicroStaggerEndTime + MicroStaggerCooldownSeconds)
            {
                microStaggerSeconds = desiredStagger;
                microStaggerSpeedMul = isHeavyOrBoss ? HeavyEnemySpeedMultiplier : StandardSpeedMultiplier;
                _lastMicroStaggerEndTime = safeSimTime + desiredStagger;
            }

            return new ZombieHitReactionPlan(
                spinePitchDegrees: spinePitch,
                spineYawDegrees: spineYaw,
                headSnapPitchDegrees: headSnapPitch,
                flinchDurationSeconds: flinchDuration,
                microStaggerSeconds: microStaggerSeconds,
                microStaggerSpeedMul: microStaggerSpeedMul,
                triggerHeadPop: triggerHeadPop,
                triggerLegStumble: triggerLegStumble);
        }

        public void Reset()
        {
            _lastMicroStaggerEndTime = -10f;
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }
    }
}
