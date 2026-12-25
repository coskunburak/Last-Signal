using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum DamageDirectionSector : byte
    {
        Front = 0,
        Right = 1,
        Rear = 2,
        Left = 3
    }

    public readonly struct PlayerDamageHitEvent
    {
        public readonly Float3 AttackerWorldPosition;
        public readonly float DamageAmount;
        public readonly float ArmorAbsorbed;
        public readonly float HealthLost;
        public readonly float RemainingHealthRatio; // 0..1
        public readonly bool IsArmorBreak;
        public readonly bool HasValidAttackerPosition;
        public readonly uint SequenceId;

        public PlayerDamageHitEvent(
            Float3 attackerWorldPosition,
            float damageAmount,
            float armorAbsorbed,
            float healthLost,
            float remainingHealthRatio,
            bool isArmorBreak,
            bool hasValidAttackerPosition,
            uint sequenceId)
        {
            AttackerWorldPosition = attackerWorldPosition.Sanitized();
            DamageAmount = SanitizeNonNegative(damageAmount);
            ArmorAbsorbed = SanitizeNonNegative(armorAbsorbed);
            HealthLost = SanitizeNonNegative(healthLost);
            RemainingHealthRatio = Float3.ClampScalar(remainingHealthRatio, 0f, 1f);
            IsArmorBreak = isArmorBreak;
            HasValidAttackerPosition = hasValidAttackerPosition;
            SequenceId = sequenceId;
        }

        private static float SanitizeNonNegative(float value)
        {
            if (!Float3.IsFiniteScalar(value) || value < 0f)
                return 0f;
            return value;
        }
    }

    public readonly struct DamageBearingResult
    {
        public readonly float SignedAngleDeg;       // -180..+180 (0 = front, +90 = right, -90 = left, +-180 = rear)
        public readonly float LocalRightDot;        // -1..+1
        public readonly float LocalForwardDot;      // -1..+1
        public readonly DamageDirectionSector Sector;

        public DamageBearingResult(
            float signedAngleDeg,
            float localRightDot,
            float localForwardDot,
            DamageDirectionSector sector)
        {
            SignedAngleDeg = Float3.ClampScalar(signedAngleDeg, -180f, 180f);
            LocalRightDot = Float3.ClampScalar(localRightDot, -1f, 1f);
            LocalForwardDot = Float3.ClampScalar(localForwardDot, -1f, 1f);
            Sector = sector;
        }
    }

    public readonly struct DamageFlinchImpulse
    {
        public readonly Float3 ViewModelPosVelocity;
        public readonly Float3 ViewModelRotVelocity;

        public DamageFlinchImpulse(Float3 viewModelPosVelocity, Float3 viewModelRotVelocity)
        {
            ViewModelPosVelocity = viewModelPosVelocity.Sanitized();
            ViewModelRotVelocity = viewModelRotVelocity.Sanitized();
        }
    }

    public readonly struct DamagePunchImpulse
    {
        public readonly Float3 CameraPosVelocity;   // Local meters/sec impulse into HeadBobPivot position spring
        public readonly Float3 CameraRotVelocity;   // Local deg/sec impulse (Pitch X, Yaw Y, Roll Z)
        public readonly Float3 ViewModelPosVelocity;
        public readonly Float3 ViewModelRotVelocity;
        public readonly float LeftMotorWeight;      // 0..1
        public readonly float RightMotorWeight;     // 0..1
        public readonly float HapticsDurationSec;

        public DamagePunchImpulse(
            Float3 cameraPosVelocity,
            Float3 cameraRotVelocity,
            Float3 viewModelPosVelocity,
            Float3 viewModelRotVelocity,
            float leftMotorWeight,
            float rightMotorWeight,
            float hapticsDurationSec)
        {
            CameraPosVelocity = cameraPosVelocity.Sanitized();
            CameraRotVelocity = cameraRotVelocity.Sanitized();
            ViewModelPosVelocity = viewModelPosVelocity.Sanitized();
            ViewModelRotVelocity = viewModelRotVelocity.Sanitized();
            LeftMotorWeight = Float3.ClampScalar(leftMotorWeight, 0f, 1f);
            RightMotorWeight = Float3.ClampScalar(rightMotorWeight, 0f, 1f);
            HapticsDurationSec = Float3.IsFiniteScalar(hapticsDurationSec) && hapticsDurationSec > 0f
                ? hapticsDurationSec
                : 0f;
        }

        public DamageFlinchImpulse ToViewModelFlinch()
        {
            return new DamageFlinchImpulse(ViewModelPosVelocity, ViewModelRotVelocity);
        }
    }

    public struct DamageFeedbackTuning
    {
        public float ReferenceHeavyHitDamage;
        public float MinSeverityScale;
        public float MaxSeverityScale;
        public float ArmorOnlyPunchScale;
        public float ArmorBreakPunchBoost;

        public float RearPitchVelocity;
        public float RearRollVelocity;
        public float RearYawVelocity;
        public float RearForwardPosVelocity;
        public float RearDipPosVelocity;
        public float RearLateralPosVelocity;

        public float FlankRollVelocity;
        public float FlankYawVelocity;
        public float FlankPitchVelocity;
        public float FlankLateralPosVelocity;
        public float FlankDipPosVelocity;

        public float FrontPitchVelocity;
        public float FrontRollVelocity;
        public float FrontYawVelocity;
        public float FrontBackPosVelocity;
        public float FrontDipPosVelocity;

        public float ViewModelRearPitchVelocity;
        public float ViewModelRearRollVelocity;
        public Float3 ViewModelRearPosVelocity;

        public float ViewModelFlankRollVelocity;
        public float ViewModelFlankPitchVelocity;
        public float ViewModelFlankYawVelocity;
        public Float3 ViewModelFlankPosVelocity;

        public float ViewModelFrontPitchVelocity;
        public float ViewModelFrontRollVelocity;
        public Float3 ViewModelFrontPosVelocity;

        public float LeftFlankLeftMotor;
        public float LeftFlankRightMotor;
        public float RightFlankLeftMotor;
        public float RightFlankRightMotor;
        public float RearLeftMotor;
        public float RearRightMotor;
        public float FrontLeftMotor;
        public float FrontRightMotor;

        public float RearHapticsDurationSec;
        public float FlankHapticsDurationSec;
        public float FrontHapticsDurationSec;
        public float ArmorBreakHighFreqBoost;
        public float ArmorBreakDurationBonusSec;

        public static DamageFeedbackTuning CreateDefault()
        {
            return new DamageFeedbackTuning
            {
                ReferenceHeavyHitDamage = 35f,
                MinSeverityScale = 0.55f,
                MaxSeverityScale = 1.35f,
                ArmorOnlyPunchScale = 0.78f,
                ArmorBreakPunchBoost = 1.15f,

                RearPitchVelocity = 1040f,
                RearRollVelocity = 360f,
                RearYawVelocity = 220f,
                RearForwardPosVelocity = 4.8f,
                RearDipPosVelocity = -2.2f,
                RearLateralPosVelocity = 1.4f,

                FlankRollVelocity = 1200f,
                FlankYawVelocity = 420f,
                FlankPitchVelocity = 320f,
                FlankLateralPosVelocity = 3.2f,
                FlankDipPosVelocity = -1.2f,

                FrontPitchVelocity = -800f,
                FrontRollVelocity = 350f,
                FrontYawVelocity = 120f,
                FrontBackPosVelocity = -3.8f,
                FrontDipPosVelocity = -0.9f,

                ViewModelRearPitchVelocity = 480f,
                ViewModelRearRollVelocity = 420f,
                ViewModelRearPosVelocity = new Float3(1.4f, -2.0f, 2.6f),

                ViewModelFlankRollVelocity = 580f,
                ViewModelFlankPitchVelocity = 260f,
                ViewModelFlankYawVelocity = 340f,
                ViewModelFlankPosVelocity = new Float3(2.6f, -1.6f, -1.4f),

                ViewModelFrontPitchVelocity = -460f,
                ViewModelFrontRollVelocity = 320f,
                ViewModelFrontPosVelocity = new Float3(1.2f, -1.4f, -2.8f),

                LeftFlankLeftMotor = 0.85f,
                LeftFlankRightMotor = 0.20f,
                RightFlankLeftMotor = 0.20f,
                RightFlankRightMotor = 0.85f,
                RearLeftMotor = 0.90f,
                RearRightMotor = 0.70f,
                FrontLeftMotor = 0.60f,
                FrontRightMotor = 0.55f,

                RearHapticsDurationSec = 0.22f,
                FlankHapticsDurationSec = 0.18f,
                FrontHapticsDurationSec = 0.15f,
                ArmorBreakHighFreqBoost = 0.15f,
                ArmorBreakDurationBonusSec = 0.03f
            };
        }
    }

    public struct HitSlowState
    {
        public const float DefaultSlowMultiplier = 0.72f;
        public const float DefaultDurationSec = 0.20f;
        public const float DefaultMinFloorMultiplier = 0.68f;
        public const float DefaultRetriggerGraceSec = 0.35f;
        public const float MaxStepSeconds = 0.05f;

        public float RemainingDuration;
        public float CurrentMultiplier;             // 1.0 = normal, >= MinSpeedMultiplier
        public float CooldownRemaining;             // Anti-stunlock diminishing/grace guard

        private float _totalDuration;
        private float _startMultiplier;
        private float _minFloorMultiplier;
        private bool _initialized;

        public void TriggerHit(float slowMultiplier, float durationSec, float minFloorMultiplier, float retriggerGraceSec)
        {
            if (!_initialized)
                Reset();

            float floor = Float3.ClampScalar(minFloorMultiplier, 0.50f, 1.0f);
            float clampedSlow = Float3.ClampScalar(slowMultiplier, 0.10f, 1.0f);
            float targetSlow = clampedSlow < floor ? floor : clampedSlow;
            float dur = Float3.ClampScalar(durationSec, 0.02f, 1.0f);
            float grace = Float3.ClampScalar(retriggerGraceSec, 0f, 2.0f);

            _minFloorMultiplier = floor;

            if (CooldownRemaining <= 0f)
            {
                RemainingDuration = dur;
                _totalDuration = dur;
                _startMultiplier = targetSlow;
                CurrentMultiplier = targetSlow;
                CooldownRemaining = dur + grace;
                return;
            }

            if (RemainingDuration > 0f)
            {
                // Non-stacking bounded refresh during active slow; never extends CooldownRemaining so grace window always triggers.
                float refreshCap = dur * 0.60f;
                if (RemainingDuration < refreshCap)
                    RemainingDuration = refreshCap;

                float blended = CurrentMultiplier < targetSlow ? CurrentMultiplier : targetSlow;
                if (blended < floor)
                    blended = floor;
                CurrentMultiplier = blended;
                if (_startMultiplier < floor || _startMultiplier > blended)
                    _startMultiplier = blended;
            }
            // During grace period (CooldownRemaining > 0 && RemainingDuration <= 0), ignore re-slow to prevent stunlock loops.
        }

        public float Step(float dt)
        {
            if (!_initialized)
            {
                Reset();
                return 1.0f;
            }

            float clampedDt = Float3.ClampScalar(dt, 0f, MaxStepSeconds);
            if (CooldownRemaining > 0f)
            {
                CooldownRemaining -= clampedDt;
                if (CooldownRemaining < 0f || !Float3.IsFiniteScalar(CooldownRemaining))
                    CooldownRemaining = 0f;
            }

            if (RemainingDuration > 0f)
            {
                RemainingDuration -= clampedDt;
                if (RemainingDuration <= 0f || _totalDuration <= 1e-5f || !Float3.IsFiniteScalar(RemainingDuration))
                {
                    RemainingDuration = 0f;
                    CurrentMultiplier = 1.0f;
                }
                else
                {
                    float progress = Float3.ClampScalar(1f - (RemainingDuration / _totalDuration), 0f, 1f);
                    float smooth = progress * progress * (3f - 2f * progress);
                    float recovered = _startMultiplier + (1.0f - _startMultiplier) * smooth;
                    if (recovered < _minFloorMultiplier)
                        recovered = _minFloorMultiplier;
                    CurrentMultiplier = Float3.ClampScalar(recovered, _minFloorMultiplier, 1.0f);
                }
            }
            else
            {
                CurrentMultiplier = 1.0f;
            }

            return CurrentMultiplier;
        }

        public void Reset()
        {
            RemainingDuration = 0f;
            CurrentMultiplier = 1.0f;
            CooldownRemaining = 0f;
            _totalDuration = 0f;
            _startMultiplier = 1.0f;
            _minFloorMultiplier = DefaultMinFloorMultiplier;
            _initialized = true;
        }
    }

    public static class DamageFeedbackDomain
    {
        private const float DegenerateLengthSq = 1e-8f; // len < 1e-4f
        private const double RadToDeg = 180.0 / Math.PI;

        public static DamageBearingResult ComputeBearing(
            Float3 playerPos,
            Float3 playerForward,
            Float3 playerRight,
            Float3 attackerPos)
        {
            Float3 safePlayerPos = playerPos.Sanitized();
            Float3 safeAttackerPos = attackerPos.Sanitized();

            float dx = safeAttackerPos.X - safePlayerPos.X;
            float dz = safeAttackerPos.Z - safePlayerPos.Z;
            float distSq = dx * dx + dz * dz;
            if (!Float3.IsFiniteScalar(distSq) || distSq < DegenerateLengthSq)
                return new DamageBearingResult(0f, 0f, 1f, DamageDirectionSector.Front);

            float invDist = 1f / (float)Math.Sqrt(distSq);
            float dirX = dx * invDist;
            float dirZ = dz * invDist;

            NormalizePlanarOrFallback(playerForward, 0f, 1f, out float fwdX, out float fwdZ);
            NormalizePlanarOrFallback(playerRight, fwdZ, -fwdX, out float rightX, out float rightZ);

            float forwardDot = Float3.ClampScalar(dirX * fwdX + dirZ * fwdZ, -1f, 1f);
            float rightDot = Float3.ClampScalar(dirX * rightX + dirZ * rightZ, -1f, 1f);
            float signedAngleDeg = Float3.ClampScalar((float)(Math.Atan2(rightDot, forwardDot) * RadToDeg), -180f, 180f);

            DamageDirectionSector sector;
            if (signedAngleDeg >= -45f && signedAngleDeg <= 45f)
                sector = DamageDirectionSector.Front;
            else if (signedAngleDeg > 45f && signedAngleDeg < 135f)
                sector = DamageDirectionSector.Right;
            else if (signedAngleDeg < -45f && signedAngleDeg > -135f)
                sector = DamageDirectionSector.Left;
            else
                sector = DamageDirectionSector.Rear;

            return new DamageBearingResult(signedAngleDeg, rightDot, forwardDot, sector);
        }

        public static DamagePunchImpulse ComputeImpulses(
            in PlayerDamageHitEvent hitEvent,
            in DamageBearingResult bearing)
        {
            DamageFeedbackTuning defaults = DamageFeedbackTuning.CreateDefault();
            return ComputeImpulses(in hitEvent, in bearing, in defaults);
        }

        public static DamagePunchImpulse ComputeImpulses(
            in PlayerDamageHitEvent hitEvent,
            in DamageBearingResult bearing,
            in DamageFeedbackTuning tuning)
        {
            if (!Float3.IsFiniteScalar(hitEvent.DamageAmount) || hitEvent.DamageAmount <= 0f)
                return default;

            float refHeavy = tuning.ReferenceHeavyHitDamage > 1f ? tuning.ReferenceHeavyHitDamage : 35f;
            float minSeverity = Float3.ClampScalar(tuning.MinSeverityScale, 0.25f, 1f);
            float maxSeverity = Float3.ClampScalar(tuning.MaxSeverityScale, minSeverity, 2.0f);
            float rawRatio = Float3.ClampScalar(hitEvent.DamageAmount / refHeavy, 0f, maxSeverity);
            float severity = rawRatio < minSeverity ? minSeverity : rawRatio;

            float armorScale = (hitEvent.ArmorAbsorbed > 0f && hitEvent.HealthLost <= 0f)
                ? Float3.ClampScalar(tuning.ArmorOnlyPunchScale, 0.35f, 1f)
                : 1f;
            float breakBoost = hitEvent.IsArmorBreak
                ? Float3.ClampScalar(tuning.ArmorBreakPunchBoost, 1f, 1.5f)
                : 1f;
            float impulseScale = severity * armorScale * breakBoost;

            float rightDot = Float3.ClampScalar(bearing.LocalRightDot, -1f, 1f);
            float shoulderSign = Math.Abs(rightDot) >= 0.01f ? (rightDot > 0f ? 1f : -1f) : 0f;

            Float3 camPos;
            Float3 camRot;
            Float3 vmPos;
            Float3 vmRot;
            float leftMotor;
            float rightMotor;
            float hapticsDuration;

            switch (bearing.Sector)
            {
                case DamageDirectionSector.Rear:
                    ComputeRearSectorImpulses(
                        in tuning,
                        impulseScale,
                        rightDot,
                        shoulderSign,
                        out camPos,
                        out camRot,
                        out vmPos,
                        out vmRot,
                        out leftMotor,
                        out rightMotor,
                        out hapticsDuration);
                    break;

                case DamageDirectionSector.Left:
                    camPos = new Float3(
                        tuning.FlankLateralPosVelocity * impulseScale,
                        tuning.FlankDipPosVelocity * impulseScale,
                        0f);
                    camRot = new Float3(
                        tuning.FlankPitchVelocity * impulseScale,
                        tuning.FlankYawVelocity * impulseScale,
                        -tuning.FlankRollVelocity * impulseScale);
                    vmPos = new Float3(
                        tuning.ViewModelFlankPosVelocity.X * impulseScale,
                        tuning.ViewModelFlankPosVelocity.Y * impulseScale,
                        tuning.ViewModelFlankPosVelocity.Z * impulseScale);
                    vmRot = new Float3(
                        tuning.ViewModelFlankPitchVelocity * impulseScale,
                        tuning.ViewModelFlankYawVelocity * impulseScale,
                        -tuning.ViewModelFlankRollVelocity * impulseScale);
                    leftMotor = tuning.LeftFlankLeftMotor;
                    rightMotor = tuning.LeftFlankRightMotor;
                    hapticsDuration = tuning.FlankHapticsDurationSec;
                    break;

                case DamageDirectionSector.Right:
                    camPos = new Float3(
                        -tuning.FlankLateralPosVelocity * impulseScale,
                        tuning.FlankDipPosVelocity * impulseScale,
                        0f);
                    camRot = new Float3(
                        tuning.FlankPitchVelocity * impulseScale,
                        -tuning.FlankYawVelocity * impulseScale,
                        tuning.FlankRollVelocity * impulseScale);
                    vmPos = new Float3(
                        -tuning.ViewModelFlankPosVelocity.X * impulseScale,
                        tuning.ViewModelFlankPosVelocity.Y * impulseScale,
                        tuning.ViewModelFlankPosVelocity.Z * impulseScale);
                    vmRot = new Float3(
                        tuning.ViewModelFlankPitchVelocity * impulseScale,
                        -tuning.ViewModelFlankYawVelocity * impulseScale,
                        tuning.ViewModelFlankRollVelocity * impulseScale);
                    leftMotor = tuning.RightFlankLeftMotor;
                    rightMotor = tuning.RightFlankRightMotor;
                    hapticsDuration = tuning.FlankHapticsDurationSec;
                    break;

                default: // Front
                    camPos = new Float3(
                        -rightDot * 0.8f * impulseScale,
                        tuning.FrontDipPosVelocity * impulseScale,
                        tuning.FrontBackPosVelocity * impulseScale);
                    camRot = new Float3(
                        tuning.FrontPitchVelocity * impulseScale,
                        -rightDot * tuning.FrontYawVelocity * impulseScale,
                        rightDot * tuning.FrontRollVelocity * impulseScale);
                    vmPos = new Float3(
                        -rightDot * tuning.ViewModelFrontPosVelocity.X * impulseScale,
                        tuning.ViewModelFrontPosVelocity.Y * impulseScale,
                        tuning.ViewModelFrontPosVelocity.Z * impulseScale);
                    vmRot = new Float3(
                        tuning.ViewModelFrontPitchVelocity * impulseScale,
                        -rightDot * 100f * impulseScale,
                        rightDot * tuning.ViewModelFrontRollVelocity * impulseScale);
                    leftMotor = tuning.FrontLeftMotor - 0.15f * rightDot;
                    rightMotor = tuning.FrontRightMotor + 0.15f * rightDot;
                    hapticsDuration = tuning.FrontHapticsDurationSec;
                    break;
            }

            float hapticsSeverity = Float3.ClampScalar(severity, 0.70f, 1.10f);
            leftMotor *= hapticsSeverity;
            rightMotor *= hapticsSeverity;

            if (hitEvent.IsArmorBreak)
            {
                rightMotor += Float3.ClampScalar(tuning.ArmorBreakHighFreqBoost, 0f, 0.5f);
                hapticsDuration += Float3.ClampScalar(tuning.ArmorBreakDurationBonusSec, 0f, 0.25f);
            }

            return new DamagePunchImpulse(
                camPos,
                camRot,
                vmPos,
                vmRot,
                Float3.ClampScalar(leftMotor, 0f, 1f),
                Float3.ClampScalar(rightMotor, 0f, 1f),
                Float3.ClampScalar(hapticsDuration, 0f, 1f));
        }

        private static void ComputeRearSectorImpulses(
            in DamageFeedbackTuning tuning,
            float impulseScale,
            float rightDot,
            float shoulderSign,
            out Float3 camPos,
            out Float3 camRot,
            out Float3 vmPos,
            out Float3 vmRot,
            out float leftMotor,
            out float rightMotor,
            out float hapticsDuration)
        {
            camPos = new Float3(
                -rightDot * tuning.RearLateralPosVelocity * impulseScale,
                tuning.RearDipPosVelocity * impulseScale,
                tuning.RearForwardPosVelocity * impulseScale);
            camRot = new Float3(
                tuning.RearPitchVelocity * impulseScale,
                shoulderSign * tuning.RearYawVelocity * impulseScale,
                -shoulderSign * tuning.RearRollVelocity * impulseScale);
            vmPos = new Float3(
                -rightDot * tuning.ViewModelRearPosVelocity.X * impulseScale,
                tuning.ViewModelRearPosVelocity.Y * impulseScale,
                tuning.ViewModelRearPosVelocity.Z * impulseScale);
            vmRot = new Float3(
                tuning.ViewModelRearPitchVelocity * impulseScale,
                shoulderSign * 180f * impulseScale,
                -rightDot * tuning.ViewModelRearRollVelocity * impulseScale);
            leftMotor = tuning.RearLeftMotor;
            rightMotor = tuning.RearRightMotor;
            hapticsDuration = tuning.RearHapticsDurationSec;
        }

        private static void NormalizePlanarOrFallback(Float3 vec, float fallbackX, float fallbackZ, out float outX, out float outZ)
        {
            Float3 safe = vec.Sanitized();
            float lenSq = safe.X * safe.X + safe.Z * safe.Z;
            if (!Float3.IsFiniteScalar(lenSq) || lenSq < DegenerateLengthSq)
            {
                outX = fallbackX;
                outZ = fallbackZ;
                return;
            }

            float invLen = 1f / (float)Math.Sqrt(lenSq);
            outX = safe.X * invLen;
            outZ = safe.Z * invLen;
        }
    }
}
