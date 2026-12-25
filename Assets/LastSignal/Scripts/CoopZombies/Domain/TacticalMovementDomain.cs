using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Immutable per-frame output of <see cref="TacticalMovementDomain"/> describing
    /// active slide state, speed multiplier, posture dimensions, and weapon cant roll.
    /// </summary>
    public readonly struct SlideStateSnapshot
    {
        public readonly bool IsSliding;
        public readonly float NormalizedProgress01;
        public readonly float SpeedMultiplier;
        public readonly float TargetEyeHeightMeters;
        public readonly float TargetColliderHeight;
        public readonly float WeaponCantRollDegrees;

        public SlideStateSnapshot(
            bool isSliding,
            float normalizedProgress01,
            float speedMultiplier,
            float targetEyeHeightMeters,
            float targetColliderHeight,
            float weaponCantRollDegrees)
        {
            IsSliding = isSliding;
            NormalizedProgress01 = normalizedProgress01;
            SpeedMultiplier = speedMultiplier;
            TargetEyeHeightMeters = targetEyeHeightMeters;
            TargetColliderHeight = targetColliderHeight;
            WeaponCantRollDegrees = weaponCantRollDegrees;
        }
    }

    /// <summary>
    /// Deterministic Black Ops Running Slide state machine with minimum sprint threshold,
    /// quadratic ease-out velocity decay, anti-spam cooldown, airborne cancel, and slide-cancel.
    /// Pure C# — zero UnityEngine references.
    /// </summary>
    public sealed class TacticalMovementDomain
    {
        public const float MinSprintDurationBeforeSlide = 0.22f;
        public const float SlideDurationSeconds = 0.68f;
        public const float SlideCooldownSeconds = 0.55f;
        public const float MinSlideCancelElapsedSeconds = 0.25f;
        public const float MaxAirborneGraceSeconds = 0.12f;
        public const float MinHorizontalSpeedRatioForSlide = 0.75f;
        public const float InitialSpeedMultiplier = 1.38f;
        public const float EndSpeedMultiplier = 0.55f;
        public const float SlideEyeHeightMeters = 0.72f;
        public const float SlideColliderHeight = 0.95f;
        public const float StandingEyeHeightMeters = 1.60f;
        public const float StandingColliderHeight = 1.80f;
        public const float WeaponCantRollDegrees = -22f;
        public const float MaxSteerAngleDegrees = 18f;

        private float _continuousSprintTime;
        private float _slideElapsed;
        private float _cooldownRemaining;
        private float _ungroundedElapsed;

        public bool IsSliding { get; private set; }
        public float ContinuousSprintTime => _continuousSprintTime;
        public float SlideElapsed => _slideElapsed;
        public float CooldownRemaining => _cooldownRemaining;
        public bool CanSlideCancel => IsSliding && _slideElapsed >= MinSlideCancelElapsedSeconds;
        public bool ExitedNaturallyLastStep { get; private set; }
        public bool CancelledByAirborneLastStep { get; private set; }

        public bool TryStartSlide(bool isGrounded, bool isSprinting, float horizontalSpeedRatio01)
        {
            if (IsSliding || !isGrounded || !isSprinting)
                return false;
            if (_cooldownRemaining > 0f)
                return false;
            if (_continuousSprintTime < MinSprintDurationBeforeSlide)
                return false;
            if (float.IsNaN(horizontalSpeedRatio01) || float.IsInfinity(horizontalSpeedRatio01) || horizontalSpeedRatio01 < MinHorizontalSpeedRatioForSlide)
                return false;

            IsSliding = true;
            _slideElapsed = 0f;
            _ungroundedElapsed = 0f;
            ExitedNaturallyLastStep = false;
            CancelledByAirborneLastStep = false;
            return true;
        }

        public void CancelSlide()
        {
            if (!IsSliding)
                return;

            IsSliding = false;
            _slideElapsed = 0f;
            _ungroundedElapsed = 0f;
            _continuousSprintTime = 0f;
            _cooldownRemaining = SlideCooldownSeconds;
        }

        public bool TryCancelSlideByAction()
        {
            if (!CanSlideCancel)
                return false;

            CancelSlide();
            return true;
        }

        public SlideStateSnapshot Step(float dt, bool isGrounded, bool isSprinting)
        {
            ExitedNaturallyLastStep = false;
            CancelledByAirborneLastStep = false;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;

            if (_cooldownRemaining > 0f)
            {
                _cooldownRemaining -= safeDt;
                if (_cooldownRemaining < 0f)
                    _cooldownRemaining = 0f;
            }

            if (IsSliding)
            {
                if (!isGrounded)
                {
                    _ungroundedElapsed += safeDt;
                    if (_ungroundedElapsed > MaxAirborneGraceSeconds)
                    {
                        CancelSlide();
                        CancelledByAirborneLastStep = true;
                        return BuildInactiveSnapshot();
                    }
                }
                else
                {
                    _ungroundedElapsed = 0f;
                }

                _slideElapsed += safeDt;
                if (_slideElapsed >= SlideDurationSeconds)
                {
                    CancelSlide();
                    ExitedNaturallyLastStep = true;
                    return BuildInactiveSnapshot();
                }

                float progress01 = _slideElapsed / SlideDurationSeconds;
                if (progress01 < 0f) progress01 = 0f;
                if (progress01 > 1f) progress01 = 1f;

                // Quadratic ease-out: quick burst retention early, smooth friction decay toward end.
                float inv = 1f - progress01;
                float eased = 1f - inv * inv;
                float speedMultiplier = InitialSpeedMultiplier + (EndSpeedMultiplier - InitialSpeedMultiplier) * eased;

                return new SlideStateSnapshot(
                    isSliding: true,
                    normalizedProgress01: progress01,
                    speedMultiplier: speedMultiplier,
                    targetEyeHeightMeters: SlideEyeHeightMeters,
                    targetColliderHeight: SlideColliderHeight,
                    weaponCantRollDegrees: WeaponCantRollDegrees);
            }

            if (isGrounded && isSprinting)
                _continuousSprintTime += safeDt;
            else
                _continuousSprintTime = 0f;

            return BuildInactiveSnapshot();
        }

        public void Reset()
        {
            IsSliding = false;
            _continuousSprintTime = 0f;
            _slideElapsed = 0f;
            _cooldownRemaining = 0f;
            _ungroundedElapsed = 0f;
            ExitedNaturallyLastStep = false;
            CancelledByAirborneLastStep = false;
        }

        private static SlideStateSnapshot BuildInactiveSnapshot()
        {
            return new SlideStateSnapshot(
                isSliding: false,
                normalizedProgress01: 0f,
                speedMultiplier: 1f,
                targetEyeHeightMeters: StandingEyeHeightMeters,
                targetColliderHeight: StandingColliderHeight,
                weaponCantRollDegrees: 0f);
        }
    }
}
