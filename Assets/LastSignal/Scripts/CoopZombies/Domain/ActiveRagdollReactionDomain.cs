using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum RagdollHitZone : byte
    {
        Head = 0,
        Chest = 1,
        LeftArm = 2,
        RightArm = 3,
        Legs = 4
    }

    public enum RagdollCaliberClass : byte
    {
        PistolSmg = 0,
        Rifle = 1,
        Shotgun = 2,
        Explosive = 3
    }

    public readonly struct RagdollImpulseCommand
    {
        public readonly bool Accepted;
        public readonly RagdollHitZone Zone;
        public readonly float ImpulseNewtonSeconds;
        public readonly float BlendAlpha;
        public readonly float RecoverySeconds;
        public readonly bool FullRagdollLethal;

        public RagdollImpulseCommand(
            bool accepted,
            RagdollHitZone zone,
            float impulse,
            float blendAlpha,
            float recoverySeconds,
            bool fullLethal)
        {
            Accepted = accepted;
            Zone = zone;
            ImpulseNewtonSeconds = impulse;
            BlendAlpha = blendAlpha;
            RecoverySeconds = recoverySeconds;
            FullRagdollLethal = fullLethal;
        }
    }

    public sealed class ActiveRagdollReactionDomain
    {
        public const int MaxConcurrentActiveRagdolls = 8;
        public const float MaxImpulseClamp = 42f;
        public const float MinHitIntervalPerAgent = 0.08f;
        public const float MaxActiveDistanceMeters = 28f;
        public const float LethalSlotStealMaxDistanceMeters = 18f;
        public const float LethalSleepDelaySeconds = 3.5f;
        public const float MinPartialBlendAlpha = 0.45f;
        public const float MaxPartialBlendAlpha = 0.85f;
        public const float MinRecoverySeconds = 0.22f;
        public const float MaxRecoverySeconds = 0.45f;

        public RagdollImpulseCommand EvaluateHit(
            RagdollHitZone zone,
            RagdollCaliberClass caliber,
            bool isLethal,
            int currentActiveRagdollCount,
            float timeSinceLastAgentHit,
            float distanceToPlayerMeters)
        {
            if (float.IsNaN(distanceToPlayerMeters) || float.IsInfinity(distanceToPlayerMeters) ||
                float.IsNaN(timeSinceLastAgentHit) || float.IsNegativeInfinity(timeSinceLastAgentHit) ||
                timeSinceLastAgentHit < 0f)
            {
                return default;
            }

            if (currentActiveRagdollCount < 0)
                currentActiveRagdollCount = 0;

            if (distanceToPlayerMeters < 0f)
                distanceToPlayerMeters = 0f;

            if (distanceToPlayerMeters > MaxActiveDistanceMeters)
                return default;

            if (!isLethal && timeSinceLastAgentHit < MinHitIntervalPerAgent)
                return default;

            bool atBudgetCap = currentActiveRagdollCount >= MaxConcurrentActiveRagdolls;
            bool canStealSlot = isLethal && distanceToPlayerMeters <= LethalSlotStealMaxDistanceMeters;
            if (atBudgetCap && !canStealSlot)
                return default;

            float baseImpulse = GetBaseImpulse(caliber);
            float zoneMultiplier = GetZoneImpulseMultiplier(zone);
            float lethalMultiplier = isLethal ? 1.15f : 1.0f;
            float impulse = Clamp(baseImpulse * zoneMultiplier * lethalMultiplier, 0f, MaxImpulseClamp);

            float blendAlpha;
            float recoverySeconds;
            if (isLethal)
            {
                blendAlpha = 1.0f;
                recoverySeconds = 0f;
            }
            else
            {
                float rawAlpha = GetBasePartialBlendAlpha(caliber) + GetZoneBlendDelta(zone);
                blendAlpha = Clamp(rawAlpha, MinPartialBlendAlpha, MaxPartialBlendAlpha);
                recoverySeconds = Clamp(GetBaseRecoverySeconds(caliber), MinRecoverySeconds, MaxRecoverySeconds);
            }

            return new RagdollImpulseCommand(
                accepted: true,
                zone: zone,
                impulse: impulse,
                blendAlpha: blendAlpha,
                recoverySeconds: recoverySeconds,
                fullLethal: isLethal);
        }

        public bool RequiresSlotSteal(bool isLethal, int currentActiveRagdollCount, float distanceToPlayerMeters)
        {
            if (!isLethal || currentActiveRagdollCount < MaxConcurrentActiveRagdolls)
                return false;

            if (float.IsNaN(distanceToPlayerMeters) || float.IsInfinity(distanceToPlayerMeters))
                return false;

            float clampedDist = distanceToPlayerMeters < 0f ? 0f : distanceToPlayerMeters;
            return clampedDist <= LethalSlotStealMaxDistanceMeters;
        }

        public static bool ShouldSleepLethalRagdoll(float elapsedLethalSeconds)
        {
            return !float.IsNaN(elapsedLethalSeconds) && elapsedLethalSeconds >= LethalSleepDelaySeconds;
        }

        public static RagdollHitZone MapHitZone(HitZoneKind zone)
        {
            switch (zone)
            {
                case HitZoneKind.Head:
                case HitZoneKind.BossNodule:
                    return RagdollHitZone.Head;
                case HitZoneKind.LeftArm:
                    return RagdollHitZone.LeftArm;
                case HitZoneKind.RightArm:
                    return RagdollHitZone.RightArm;
                case HitZoneKind.LeftLeg:
                case HitZoneKind.RightLeg:
                    return RagdollHitZone.Legs;
                case HitZoneKind.Torso:
                case HitZoneKind.ArmorVest:
                default:
                    return RagdollHitZone.Chest;
            }
        }

        public static RagdollCaliberClass InferCaliberClass(string weaponId, bool isMelee)
        {
            if (isMelee || string.IsNullOrEmpty(weaponId))
                return RagdollCaliberClass.PistolSmg;

            if (ContainsIgnoreCase(weaponId, "shotgun") ||
                ContainsIgnoreCase(weaponId, "pump") ||
                ContainsIgnoreCase(weaponId, "buck") ||
                ContainsIgnoreCase(weaponId, "sg"))
            {
                return RagdollCaliberClass.Shotgun;
            }

            if (ContainsIgnoreCase(weaponId, "grenade") ||
                ContainsIgnoreCase(weaponId, "rocket") ||
                ContainsIgnoreCase(weaponId, "explos") ||
                ContainsIgnoreCase(weaponId, "launcher") ||
                ContainsIgnoreCase(weaponId, "c4"))
            {
                return RagdollCaliberClass.Explosive;
            }

            if (ContainsIgnoreCase(weaponId, "rifle") ||
                ContainsIgnoreCase(weaponId, "carbine") ||
                ContainsIgnoreCase(weaponId, "ar") ||
                ContainsIgnoreCase(weaponId, "lmg") ||
                ContainsIgnoreCase(weaponId, "sniper") ||
                ContainsIgnoreCase(weaponId, "dmr") ||
                ContainsIgnoreCase(weaponId, "ak") ||
                ContainsIgnoreCase(weaponId, "m4"))
            {
                return RagdollCaliberClass.Rifle;
            }

            return RagdollCaliberClass.PistolSmg;
        }

        private static float GetBaseImpulse(RagdollCaliberClass caliber)
        {
            switch (caliber)
            {
                case RagdollCaliberClass.Rifle:
                    return 16f;
                case RagdollCaliberClass.Shotgun:
                    return 30f;
                case RagdollCaliberClass.Explosive:
                    return 42f;
                case RagdollCaliberClass.PistolSmg:
                default:
                    return 9f;
            }
        }

        private static float GetZoneImpulseMultiplier(RagdollHitZone zone)
        {
            switch (zone)
            {
                case RagdollHitZone.Head:
                    return 1.15f;
                case RagdollHitZone.LeftArm:
                case RagdollHitZone.RightArm:
                    return 0.90f;
                case RagdollHitZone.Legs:
                    return 0.85f;
                case RagdollHitZone.Chest:
                default:
                    return 1.0f;
            }
        }

        private static float GetBasePartialBlendAlpha(RagdollCaliberClass caliber)
        {
            switch (caliber)
            {
                case RagdollCaliberClass.Rifle:
                    return 0.60f;
                case RagdollCaliberClass.Shotgun:
                    return 0.78f;
                case RagdollCaliberClass.Explosive:
                    return 0.85f;
                case RagdollCaliberClass.PistolSmg:
                default:
                    return 0.45f;
            }
        }

        private static float GetZoneBlendDelta(RagdollHitZone zone)
        {
            switch (zone)
            {
                case RagdollHitZone.Head:
                    return 0.05f;
                case RagdollHitZone.LeftArm:
                case RagdollHitZone.RightArm:
                    return 0.04f;
                case RagdollHitZone.Legs:
                    return -0.03f;
                case RagdollHitZone.Chest:
                default:
                    return 0f;
            }
        }

        private static float GetBaseRecoverySeconds(RagdollCaliberClass caliber)
        {
            switch (caliber)
            {
                case RagdollCaliberClass.Rifle:
                    return 0.30f;
                case RagdollCaliberClass.Shotgun:
                    return 0.40f;
                case RagdollCaliberClass.Explosive:
                    return 0.45f;
                case RagdollCaliberClass.PistolSmg:
                default:
                    return 0.22f;
            }
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static bool ContainsIgnoreCase(string source, string value)
        {
            return source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
