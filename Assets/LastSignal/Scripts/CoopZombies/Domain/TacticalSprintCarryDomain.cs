using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Shared 1P + 3P tactical sprint carry pose specification anchored to HumanSoldierAnimations.
    /// Pure C# domain model with zero UnityEngine dependencies.
    /// </summary>
    public readonly struct TacticalSprintCarryPose
    {
        public readonly Float3 FirstPersonPosOffset;
        public readonly Float3 ThirdPersonChestLocalPosOffset;
        public readonly Float3 CarryRotationEuler;

        public TacticalSprintCarryPose(
            Float3 firstPersonPosOffset,
            Float3 thirdPersonChestLocalPosOffset,
            Float3 carryRotationEuler)
        {
            FirstPersonPosOffset = firstPersonPosOffset.Sanitized();
            ThirdPersonChestLocalPosOffset = thirdPersonChestLocalPosOffset.Sanitized();
            CarryRotationEuler = carryRotationEuler.Sanitized();
        }
    }

    /// <summary>
    /// Single source of truth for HumanSoldierAnimations-matched tactical sprint carry poses
    /// across 1P ViewModel and 3P Synty rig, plus clamped chest-stride motion limits for 1P coupling.
    /// </summary>
    public static class TacticalSprintCarryDomain
    {
        public const float MaxChestPosDeltaX = 0.035f;
        public const float MaxChestPosDeltaY = 0.040f;
        public const float MaxChestPosDeltaZ = 0.025f;
        public const float MaxChestEulerDeltaDeg = 6.0f;

        public static readonly TacticalSprintCarryPose PistolPose = new TacticalSprintCarryPose(
            new Float3(-0.038f, -0.052f, -0.028f),
            new Float3(-0.05f, -0.05f, -0.03f),
            new Float3(10f, -26f, 12f));

        public static readonly TacticalSprintCarryPose LongGunPose = new TacticalSprintCarryPose(
            new Float3(-0.065f, -0.068f, -0.045f),
            new Float3(-0.08f, -0.06f, -0.04f),
            new Float3(14f, -42f, 16f));

        public static readonly TacticalSprintCarryPose MeleePose = new TacticalSprintCarryPose(
            new Float3(-0.030f, -0.040f, -0.020f),
            new Float3(-0.04f, -0.04f, -0.02f),
            new Float3(8f, -18f, 10f));

        public static TacticalSprintCarryPose ResolveForGripClass(WeaponGripClass gripClass)
        {
            switch (gripClass)
            {
                case WeaponGripClass.Pistol:
                    return PistolPose;
                case WeaponGripClass.Melee:
                    return MeleePose;
                case WeaponGripClass.Shotgun:
                case WeaponGripClass.LongGun:
                default:
                    return LongGunPose;
            }
        }

        public static TacticalSprintCarryPose ResolveForWeaponId(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId))
                return LongGunPose;

            WeaponGripProfileData profile = WeaponGripCalibrationDomain.GetDefaultProfile(weaponId);
            return ResolveForGripClass(profile.GripClass);
        }

        public static Float3 ClampChestMotionPosDelta(Float3 rawDelta)
        {
            Float3 safe = rawDelta.Sanitized();
            return new Float3(
                Clamp(safe.X, -MaxChestPosDeltaX, MaxChestPosDeltaX),
                Clamp(safe.Y, -MaxChestPosDeltaY, MaxChestPosDeltaY),
                Clamp(safe.Z, -MaxChestPosDeltaZ, MaxChestPosDeltaZ));
        }

        public static Float3 ClampChestMotionEulerDelta(Float3 rawEuler)
        {
            Float3 safe = rawEuler.Sanitized();
            return new Float3(
                Clamp(safe.X, -MaxChestEulerDeltaDeg, MaxChestEulerDeltaDeg),
                Clamp(safe.Y, -MaxChestEulerDeltaDeg, MaxChestEulerDeltaDeg),
                Clamp(safe.Z, -MaxChestEulerDeltaDeg, MaxChestEulerDeltaDeg));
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
