using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Tunable S-FEEL-01 profile for directional camera punch, ViewModel flinch,
    /// anti-stunlock hit-slow, and asymmetric gamepad haptics.
    /// </summary>
    [CreateAssetMenu(menuName = "Last Signal/Coop Zombies/Damage Feedback Profile", fileName = "DFP_DefaultPlayerDamageFeedback")]
    public sealed class DamageFeedbackProfile : ScriptableObject
    {
        [Header("Severity & Armor Scaling")]
        [Min(1f)] public float ReferenceHeavyHitDamage = 35f;
        [Range(0.25f, 1.0f)] public float MinSeverityScale = 0.55f;
        [Range(1.0f, 2.0f)] public float MaxSeverityScale = 1.35f;
        [Range(0.35f, 1.0f)] public float ArmorOnlyPunchScale = 0.78f;
        [Range(1.0f, 1.5f)] public float ArmorBreakPunchBoost = 1.15f;

        [Header("Camera Punch Spring & Anti-Disorientation Clamps")]
        [Range(8f, 20f)] public float CameraPunchSpringFrequencyHz = 12.5f;
        [Range(0.45f, 0.95f)] public float CameraPunchSpringDamping = 0.62f;
        [Range(1f, 15f)] public float MaxPitchPunchDeg = 10f;
        [Range(1f, 15f)] public float MaxRollPunchDeg = 11f;
        [Range(1f, 10f)] public float MaxYawPunchDeg = 5f;
        [Range(0.005f, 0.10f)] public float MaxPosPunchMeters = 0.045f;

        [Header("Camera Punch Velocities — Rear")]
        public float RearPitchVelocity = 1040f;
        public float RearRollVelocity = 360f;
        public float RearYawVelocity = 220f;
        public float RearForwardPosVelocity = 4.8f;
        public float RearDipPosVelocity = -2.2f;
        public float RearLateralPosVelocity = 1.4f;

        [Header("Camera Punch Velocities — Flank (Left / Right)")]
        public float FlankRollVelocity = 1200f;
        public float FlankYawVelocity = 420f;
        public float FlankPitchVelocity = 320f;
        public float FlankLateralPosVelocity = 3.2f;
        public float FlankDipPosVelocity = -1.2f;

        [Header("Camera Punch Velocities — Front")]
        public float FrontPitchVelocity = -800f;
        public float FrontRollVelocity = 350f;
        public float FrontYawVelocity = 120f;
        public float FrontBackPosVelocity = -3.8f;
        public float FrontDipPosVelocity = -0.9f;

        [Header("ViewModel Flinch Spring & Velocities")]
        [Range(8f, 24f)] public float ViewModelFlinchSpringFrequencyHz = 14.0f;
        [Range(0.45f, 1.0f)] public float ViewModelFlinchSpringDamping = 0.65f;
        [Range(0.10f, 1.0f)] public float ViewModelFlinchAdsScale = 0.50f;
        public float ViewModelRearPitchVelocity = 480f;
        public float ViewModelRearRollVelocity = 420f;
        public Vector3 ViewModelRearPosVelocity = new Vector3(1.4f, -2.0f, 2.6f);
        public float ViewModelFlankRollVelocity = 580f;
        public float ViewModelFlankPitchVelocity = 260f;
        public float ViewModelFlankYawVelocity = 340f;
        public Vector3 ViewModelFlankPosVelocity = new Vector3(2.6f, -1.6f, -1.4f);
        public float ViewModelFrontPitchVelocity = -460f;
        public float ViewModelFrontRollVelocity = 320f;
        public Vector3 ViewModelFrontPosVelocity = new Vector3(1.2f, -1.4f, -2.8f);

        [Header("Anti-Stunlock Hit-Slow")]
        [Range(0.50f, 1.0f)] public float HitSlowMultiplier = 0.72f;
        [Range(0.05f, 0.50f)] public float HitSlowDurationSec = 0.20f;
        [Range(0.68f, 1.0f)] public float HitSlowMinFloorMultiplier = 0.68f;
        [Range(0.0f, 1.50f)] public float HitSlowRetriggerGraceSec = 0.35f;

        [Header("Asymmetric Gamepad Haptics")]
        [Range(0f, 1f)] public float LeftFlankLeftMotor = 0.85f;
        [Range(0f, 1f)] public float LeftFlankRightMotor = 0.20f;
        [Range(0f, 1f)] public float RightFlankLeftMotor = 0.20f;
        [Range(0f, 1f)] public float RightFlankRightMotor = 0.85f;
        [Range(0f, 1f)] public float RearLeftMotor = 0.90f;
        [Range(0f, 1f)] public float RearRightMotor = 0.70f;
        [Range(0f, 1f)] public float FrontLeftMotor = 0.60f;
        [Range(0f, 1f)] public float FrontRightMotor = 0.55f;
        [Range(0.05f, 0.50f)] public float RearHapticsDurationSec = 0.22f;
        [Range(0.05f, 0.50f)] public float FlankHapticsDurationSec = 0.18f;
        [Range(0.05f, 0.50f)] public float FrontHapticsDurationSec = 0.15f;
        [Range(0f, 0.40f)] public float ArmorBreakHighFreqBoost = 0.15f;
        [Range(0f, 0.15f)] public float ArmorBreakDurationBonusSec = 0.03f;

        public DamageFeedbackTuning ToDomainTuning()
        {
            return new DamageFeedbackTuning
            {
                ReferenceHeavyHitDamage = ReferenceHeavyHitDamage,
                MinSeverityScale = MinSeverityScale,
                MaxSeverityScale = MaxSeverityScale,
                ArmorOnlyPunchScale = ArmorOnlyPunchScale,
                ArmorBreakPunchBoost = ArmorBreakPunchBoost,

                RearPitchVelocity = RearPitchVelocity,
                RearRollVelocity = RearRollVelocity,
                RearYawVelocity = RearYawVelocity,
                RearForwardPosVelocity = RearForwardPosVelocity,
                RearDipPosVelocity = RearDipPosVelocity,
                RearLateralPosVelocity = RearLateralPosVelocity,

                FlankRollVelocity = FlankRollVelocity,
                FlankYawVelocity = FlankYawVelocity,
                FlankPitchVelocity = FlankPitchVelocity,
                FlankLateralPosVelocity = FlankLateralPosVelocity,
                FlankDipPosVelocity = FlankDipPosVelocity,

                FrontPitchVelocity = FrontPitchVelocity,
                FrontRollVelocity = FrontRollVelocity,
                FrontYawVelocity = FrontYawVelocity,
                FrontBackPosVelocity = FrontBackPosVelocity,
                FrontDipPosVelocity = FrontDipPosVelocity,

                ViewModelRearPitchVelocity = ViewModelRearPitchVelocity,
                ViewModelRearRollVelocity = ViewModelRearRollVelocity,
                ViewModelRearPosVelocity = new Float3(ViewModelRearPosVelocity.x, ViewModelRearPosVelocity.y, ViewModelRearPosVelocity.z),

                ViewModelFlankRollVelocity = ViewModelFlankRollVelocity,
                ViewModelFlankPitchVelocity = ViewModelFlankPitchVelocity,
                ViewModelFlankYawVelocity = ViewModelFlankYawVelocity,
                ViewModelFlankPosVelocity = new Float3(ViewModelFlankPosVelocity.x, ViewModelFlankPosVelocity.y, ViewModelFlankPosVelocity.z),

                ViewModelFrontPitchVelocity = ViewModelFrontPitchVelocity,
                ViewModelFrontRollVelocity = ViewModelFrontRollVelocity,
                ViewModelFrontPosVelocity = new Float3(ViewModelFrontPosVelocity.x, ViewModelFrontPosVelocity.y, ViewModelFrontPosVelocity.z),

                LeftFlankLeftMotor = LeftFlankLeftMotor,
                LeftFlankRightMotor = LeftFlankRightMotor,
                RightFlankLeftMotor = RightFlankLeftMotor,
                RightFlankRightMotor = RightFlankRightMotor,
                RearLeftMotor = RearLeftMotor,
                RearRightMotor = RearRightMotor,
                FrontLeftMotor = FrontLeftMotor,
                FrontRightMotor = FrontRightMotor,

                RearHapticsDurationSec = RearHapticsDurationSec,
                FlankHapticsDurationSec = FlankHapticsDurationSec,
                FrontHapticsDurationSec = FrontHapticsDurationSec,
                ArmorBreakHighFreqBoost = ArmorBreakHighFreqBoost,
                ArmorBreakDurationBonusSec = ArmorBreakDurationBonusSec
            };
        }
    }
}
