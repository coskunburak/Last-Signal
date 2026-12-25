using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct ShoveTargetEvaluation
    {
        public static readonly ShoveTargetEvaluation Miss = default;

        public readonly bool IsInCone;
        public readonly Float3 KnockbackDirectionXZ;
        public readonly float KnockbackDistanceMeters;
        public readonly float StaggerDurationSec;
        public readonly bool InterruptedWindup;

        public ShoveTargetEvaluation(
            bool isInCone,
            Float3 knockbackDirectionXZ,
            float knockbackDistanceMeters,
            float staggerDurationSec,
            bool interruptedWindup)
        {
            IsInCone = isInCone;
            KnockbackDirectionXZ = knockbackDirectionXZ.Sanitized();
            KnockbackDistanceMeters = SanitizeNonNegative(knockbackDistanceMeters);
            StaggerDurationSec = SanitizeNonNegative(staggerDurationSec);
            InterruptedWindup = interruptedWindup;
        }

        private static float SanitizeNonNegative(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return 0f;
            return value;
        }
    }

    public struct TacticalShoveCooldownState
    {
        public float CooldownRemainingSec;
        public float CooldownDurationSec;

        public bool IsReady => CooldownRemainingSec <= 0f;

        public float NormalizedReadiness
        {
            get
            {
                if (float.IsNaN(CooldownRemainingSec) || float.IsInfinity(CooldownRemainingSec) || CooldownRemainingSec <= 0f)
                    return 1f;
                if (float.IsNaN(CooldownDurationSec) || float.IsInfinity(CooldownDurationSec) || CooldownDurationSec <= 0.001f)
                    return 1f;

                float ratio = CooldownRemainingSec / CooldownDurationSec;
                if (ratio < 0f) ratio = 0f;
                if (ratio > 1f) ratio = 1f;
                return 1f - ratio;
            }
        }

        public bool TryConsume(float cooldownDurationSec)
        {
            SanitizeState();
            if (!IsReady)
                return false;

            float safeDur = (!float.IsNaN(cooldownDurationSec) && !float.IsInfinity(cooldownDurationSec) && cooldownDurationSec > 0f)
                ? cooldownDurationSec
                : TacticalShoveDomain.DefaultCooldownSeconds;

            CooldownDurationSec = safeDur;
            CooldownRemainingSec = safeDur;
            return true;
        }

        public void Step(float dt)
        {
            SanitizeState();
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            float clampedDt = dt > TacticalShoveDomain.MaxStepSeconds ? TacticalShoveDomain.MaxStepSeconds : dt;
            if (CooldownRemainingSec > 0f)
            {
                CooldownRemainingSec -= clampedDt;
                if (CooldownRemainingSec < 0f)
                    CooldownRemainingSec = 0f;
            }
        }

        public void Reset()
        {
            CooldownRemainingSec = 0f;
            CooldownDurationSec = 0f;
        }

        private void SanitizeState()
        {
            if (float.IsNaN(CooldownRemainingSec) || float.IsInfinity(CooldownRemainingSec) || CooldownRemainingSec < 0f)
                CooldownRemainingSec = 0f;
            if (float.IsNaN(CooldownDurationSec) || float.IsInfinity(CooldownDurationSec) || CooldownDurationSec < 0f)
                CooldownDurationSec = 0f;
        }
    }

    /// <summary>
    /// Pure C# tactical cone shove geometry, cooldown state machine, archetype knockback/stagger
    /// scaling, and melee windup interrupt rules (S-FEEL-06). Zero allocations, zero engine refs.
    /// </summary>
    public static class TacticalShoveDomain
    {
        public const float MaxRangeMeters = 2.45f;
        public const float HalfAngleDegrees = 42.0f;
        public const float CosHalfAngle = 0.743144825f;
        public const float PointBlankRadiusMeters = 0.45f;
        public const float DefaultCooldownSeconds = 0.75f;
        public const int MaxTargetsPerSwing = 5;
        public const float MicroHitstopSeconds = 0.030f;
        public const float MaxStepSeconds = 0.05f;

        public static void GetArchetypeShoveProfile(
            ZombieArchetype archetype,
            bool isCrawler,
            out float knockbackDistanceMeters,
            out float staggerDurationSec,
            out bool canInterruptWindup)
        {
            if (isCrawler)
            {
                knockbackDistanceMeters = 1.50f;
                staggerDurationSec = 0.75f;
                canInterruptWindup = true;
                return;
            }

            switch (archetype)
            {
                case ZombieArchetype.Stalker:
                    knockbackDistanceMeters = 1.80f;
                    staggerDurationSec = 0.85f;
                    canInterruptWindup = true;
                    break;

                case ZombieArchetype.ArmoredRiot:
                case ZombieArchetype.SignalHusk:
                    knockbackDistanceMeters = 0.55f;
                    staggerDurationSec = 0.40f;
                    canInterruptWindup = true;
                    break;

                default:
                    knockbackDistanceMeters = 1.65f;
                    staggerDurationSec = 0.85f;
                    canInterruptWindup = true;
                    break;
            }
        }

        public static ShoveTargetEvaluation EvaluateTarget(
            Float3 playerPos,
            Float3 playerForward,
            Float3 targetPos,
            ZombieArchetype archetype,
            bool isCrawler,
            bool isInMeleeWindup)
        {
            if (!IsFinite(playerPos.X) || !IsFinite(playerPos.Z) ||
                !IsFinite(targetPos.X) || !IsFinite(targetPos.Z))
            {
                return ShoveTargetEvaluation.Miss;
            }

            Float3 unitFwd = NormalizePlanarOrForward(playerForward);
            float dx = targetPos.X - playerPos.X;
            float dz = targetPos.Z - playerPos.Z;
            float distSq = dx * dx + dz * dz;
            if (!IsFinite(distSq))
                return ShoveTargetEvaluation.Miss;

            float r = (float)Math.Sqrt(distSq);
            if (!IsFinite(r) || r > MaxRangeMeters)
                return ShoveTargetEvaluation.Miss;

            Float3 knockbackDir;
            if (r < PointBlankRadiusMeters)
            {
                knockbackDir = unitFwd;
            }
            else
            {
                float invR = 1.0f / r;
                Float3 dirXZ = new Float3(dx * invR, 0f, dz * invR);
                float dot = dirXZ.X * unitFwd.X + dirXZ.Z * unitFwd.Z;
                if (dot < CosHalfAngle)
                    return ShoveTargetEvaluation.Miss;

                knockbackDir = dirXZ;
            }

            GetArchetypeShoveProfile(
                archetype,
                isCrawler,
                out float knockbackDist,
                out float staggerDur,
                out bool canInterrupt);

            return new ShoveTargetEvaluation(
                isInCone: true,
                knockbackDirectionXZ: knockbackDir,
                knockbackDistanceMeters: knockbackDist,
                staggerDurationSec: staggerDur,
                interruptedWindup: isInMeleeWindup && canInterrupt);
        }

        private static Float3 NormalizePlanarOrForward(Float3 forward)
        {
            if (!IsFinite(forward.X) || !IsFinite(forward.Z))
                return new Float3(0f, 0f, 1f);

            float sq = forward.X * forward.X + forward.Z * forward.Z;
            if (!IsFinite(sq) || sq <= 1e-8f)
                return new Float3(0f, 0f, 1f);

            float inv = 1.0f / (float)Math.Sqrt(sq);
            return new Float3(forward.X * inv, 0f, forward.Z * inv);
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
