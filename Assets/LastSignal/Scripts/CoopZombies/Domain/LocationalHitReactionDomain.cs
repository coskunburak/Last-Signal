using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum ZombieHitZone : byte
    {
        Torso = 0,
        Head = 1,
        LeftArm = 2,
        RightArm = 3,
        Legs = 4
    }

    public readonly struct ZombieStaggerArchetypeConfig
    {
        public readonly float StaggerThreshold;
        public readonly float StaggerDurationSec;
        public readonly float StaggerSpeedMultiplier;
        public readonly float StaggerCooldownSec;

        public static readonly ZombieStaggerArchetypeConfig Standard =
            new ZombieStaggerArchetypeConfig(55.0f, 0.65f, 0.35f, 1.80f);

        public static readonly ZombieStaggerArchetypeConfig Stalker =
            new ZombieStaggerArchetypeConfig(40.0f, 0.55f, 0.40f, 1.60f);

        public static readonly ZombieStaggerArchetypeConfig Brute =
            new ZombieStaggerArchetypeConfig(140.0f, 0.40f, 0.55f, 2.60f);

        public static readonly ZombieStaggerArchetypeConfig Crawler =
            new ZombieStaggerArchetypeConfig(35.0f, 0.50f, 0.35f, 1.50f);

        public ZombieStaggerArchetypeConfig(
            float staggerThreshold,
            float staggerDurationSec,
            float staggerSpeedMultiplier,
            float staggerCooldownSec)
        {
            StaggerThreshold = SanitizeNonNegative(staggerThreshold);
            StaggerDurationSec = SanitizeNonNegative(staggerDurationSec);
            StaggerSpeedMultiplier = ClampScalar(SanitizeOrDefault(staggerSpeedMultiplier, 1.0f), 0.10f, 1.0f);
            StaggerCooldownSec = SanitizeNonNegative(staggerCooldownSec);
        }

        public static ZombieStaggerArchetypeConfig FromArchetype(ZombieArchetype archetype, bool isCrawler)
        {
            if (isCrawler)
                return Crawler;

            switch (archetype)
            {
                case ZombieArchetype.Stalker:
                    return Stalker;
                case ZombieArchetype.ArmoredRiot:
                case ZombieArchetype.SignalHusk:
                    return Brute;
                default:
                    return Standard;
            }
        }

        private static float SanitizeNonNegative(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return 0f;
            return value;
        }

        private static float SanitizeOrDefault(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return fallback;
            return value;
        }

        private static float ClampScalar(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public readonly struct HitReactionImpulseResult
    {
        public readonly Float3 SpineRotImpulseDeg;
        public readonly Float3 HeadRotImpulseDeg;
        public readonly bool TriggeredStaggerInterrupt;

        public HitReactionImpulseResult(
            Float3 spineRotImpulseDeg,
            Float3 headRotImpulseDeg,
            bool triggeredStaggerInterrupt)
        {
            SpineRotImpulseDeg = spineRotImpulseDeg.Sanitized();
            HeadRotImpulseDeg = headRotImpulseDeg.Sanitized();
            TriggeredStaggerInterrupt = triggeredStaggerInterrupt;
        }
    }

    /// <summary>
    /// Pure C# locational stopping-power, stagger accumulation, anti-permastagger cooldown,
    /// and procedural bone flinch impulse calculator (S-FEEL-05). Zero allocations, zero engine refs.
    /// </summary>
    public struct ZombieHitReactionState
    {
        public const float MaxStepSeconds = 0.05f;
        public const float StaggerDecayPerSecond = 25.0f;
        public const float MaxBoneAngleDegrees = 35.0f;
        public const float BoneSpringFrequencyHz = 14.0f;
        public const float BoneSpringDampingRatio = 0.72f;
        public const float M9StaggerPower = 22.0f;
        public const float M870PelletStaggerPower = 16.0f;

        public float StaggerAccumulated;
        public float StaggerRemainingSec;
        public float StaggerCooldownRemainingSec;

        public bool IsStaggered => StaggerRemainingSec > 0f;

        public static float GetZoneMultiplier(ZombieHitZone zone)
        {
            switch (zone)
            {
                case ZombieHitZone.Head: return 1.65f;
                case ZombieHitZone.Legs: return 1.35f;
                case ZombieHitZone.Torso: return 1.00f;
                case ZombieHitZone.LeftArm: return 0.75f;
                case ZombieHitZone.RightArm: return 0.75f;
                default: return 1.00f;
            }
        }

        public static ZombieHitZone MapHitZoneKind(HitZoneKind zoneKind)
        {
            switch (zoneKind)
            {
                case HitZoneKind.Head:
                case HitZoneKind.BossNodule:
                    return ZombieHitZone.Head;
                case HitZoneKind.LeftArm:
                    return ZombieHitZone.LeftArm;
                case HitZoneKind.RightArm:
                    return ZombieHitZone.RightArm;
                case HitZoneKind.LeftLeg:
                case HitZoneKind.RightLeg:
                    return ZombieHitZone.Legs;
                default:
                    return ZombieHitZone.Torso;
            }
        }

        public static float GetWeaponStaggerPower(string weaponId, bool isMelee)
        {
            if (isMelee || string.Equals(weaponId, BalanceCatalog.QuickMeleeWeaponId, StringComparison.Ordinal))
                return 45.0f;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
                return M9StaggerPower;
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
                return M870PelletStaggerPower;
            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
                return 14.0f;
            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
                return 18.0f;
            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
                return 32.0f;
            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
                return 38.0f;
            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
                return 28.0f;

            return M9StaggerPower;
        }

        public HitReactionImpulseResult ApplyHit(
            in ZombieStaggerArchetypeConfig config,
            ZombieHitZone zone,
            float weaponStaggerPower,
            Float3 localHitDirection)
        {
            SanitizeState();

            float safePower = SanitizeNonNegative(weaponStaggerPower);
            float safeThreshold = SanitizeNonNegative(config.StaggerThreshold);
            float safeDuration = SanitizeNonNegative(config.StaggerDurationSec);
            float safeCooldown = SanitizeNonNegative(config.StaggerCooldownSec);

            StaggerAccumulated += safePower * GetZoneMultiplier(zone);

            bool triggeredStaggerInterrupt = false;
            if (!IsStaggered &&
                StaggerCooldownRemainingSec <= 0f &&
                safeThreshold > 0f &&
                StaggerAccumulated >= safeThreshold)
            {
                StaggerAccumulated = 0f;
                StaggerRemainingSec = safeDuration;
                StaggerCooldownRemainingSec = safeCooldown;
                triggeredStaggerInterrupt = true;
            }

            Float3 safeDir = localHitDirection.Sanitized();
            float magSq = safeDir.MagnitudeSquared;
            bool hasDir = magSq > 1e-4f;
            Float3 dir = hasDir ? safeDir * (1.0f / (float)Math.Sqrt(magSq)) : Float3.Zero;

            Float3 spineImpulse;
            Float3 headImpulse;

            switch (zone)
            {
                case ZombieHitZone.Head:
                    spineImpulse = new Float3(-8.0f, 0f, 0f);
                    headImpulse = new Float3(-26.0f, 0f, 0f);
                    break;

                case ZombieHitZone.LeftArm:
                    spineImpulse = new Float3(-7.0f, -18.0f, 0f);
                    headImpulse = new Float3(-3.0f, -6.0f, 0f);
                    break;

                case ZombieHitZone.RightArm:
                    spineImpulse = new Float3(-7.0f, 18.0f, 0f);
                    headImpulse = new Float3(-3.0f, 6.0f, 0f);
                    break;

                case ZombieHitZone.Legs:
                    spineImpulse = new Float3(10.0f, 0f, 0f);
                    headImpulse = new Float3(4.0f, 0f, 0f);
                    break;

                case ZombieHitZone.Torso:
                default:
                    float dotScale = hasDir ? ClampScalar(MathF.Abs(dir.Z), 0.45f, 1.0f) : 1.0f;
                    float lateralYaw = hasDir ? ClampScalar(dir.X * 6.0f, -6.0f, 6.0f) : 0f;
                    spineImpulse = new Float3(-14.0f * dotScale, lateralYaw, 0f);
                    headImpulse = new Float3(-4.0f * dotScale, 0f, 0f);
                    break;
            }

            spineImpulse = spineImpulse.Clamp(-MaxBoneAngleDegrees, MaxBoneAngleDegrees);
            headImpulse = headImpulse.Clamp(-MaxBoneAngleDegrees, MaxBoneAngleDegrees);

            return new HitReactionImpulseResult(spineImpulse, headImpulse, triggeredStaggerInterrupt);
        }

        public float Step(in ZombieStaggerArchetypeConfig config, float dt)
        {
            SanitizeState();

            float clampedDt = ClampDt(dt);
            if (clampedDt > 0f)
            {
                if (StaggerRemainingSec > 0f)
                {
                    StaggerRemainingSec -= clampedDt;
                    if (StaggerRemainingSec < 0f)
                        StaggerRemainingSec = 0f;
                }
                else if (StaggerAccumulated > 0f)
                {
                    StaggerAccumulated -= StaggerDecayPerSecond * clampedDt;
                    if (StaggerAccumulated < 0f)
                        StaggerAccumulated = 0f;
                }

                if (StaggerCooldownRemainingSec > 0f)
                {
                    StaggerCooldownRemainingSec -= clampedDt;
                    if (StaggerCooldownRemainingSec < 0f)
                        StaggerCooldownRemainingSec = 0f;
                }
            }

            if (IsStaggered)
            {
                float safeMult = Float3.IsFiniteScalar(config.StaggerSpeedMultiplier)
                    ? config.StaggerSpeedMultiplier
                    : 1.0f;
                return ClampScalar(safeMult, 0.10f, 1.0f);
            }

            return 1.0f;
        }

        public void Reset()
        {
            StaggerAccumulated = 0f;
            StaggerRemainingSec = 0f;
            StaggerCooldownRemainingSec = 0f;
        }

        private void SanitizeState()
        {
            StaggerAccumulated = SanitizeNonNegative(StaggerAccumulated);
            StaggerRemainingSec = SanitizeNonNegative(StaggerRemainingSec);
            StaggerCooldownRemainingSec = SanitizeNonNegative(StaggerCooldownRemainingSec);
        }

        private static float ClampDt(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepSeconds ? MaxStepSeconds : dt;
        }

        private static float SanitizeNonNegative(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return 0f;
            return value;
        }

        private static float ClampScalar(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
