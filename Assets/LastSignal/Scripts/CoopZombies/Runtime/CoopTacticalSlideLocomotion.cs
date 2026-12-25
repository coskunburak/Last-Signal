using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-allocation runtime coordinator for S032E Running Slide physics,
    /// ±18 deg slide steering, SphereCastNonAlloc ceiling-clip prevention,
    /// and grazing corner-glide deflection around arena obstacles.
    /// </summary>
    public sealed class CoopTacticalSlideLocomotion
    {
        public const float HeadroomSphereRadius = 0.32f;
        public const int EnvironmentHeadroomMask = ~((1 << 2) | (1 << 29));
        public const float MaxWallNormalY = 0.25f;
        public const float MaxGrazingIntoWallDot = 0.65f;

        private readonly TacticalMovementDomain _domain = new TacticalMovementDomain();
        private readonly RaycastHit[] _headroomHits = new RaycastHit[8];

        private Vector3 _lockedSlideDir = Vector3.forward;
        private Vector3 _lastWallNormal;
        private bool _hasWallHit;
        private bool _isApplyingGlide;
        private bool _wasCrouchPressed;
        private bool _lockedOutStandingCrouch;

        public TacticalMovementDomain Domain => _domain;

        public void Reset()
        {
            _domain.Reset();
            _lockedSlideDir = Vector3.forward;
            _lastWallNormal = Vector3.zero;
            _hasWallHit = false;
            _isApplyingGlide = false;
            _wasCrouchPressed = false;
            _lockedOutStandingCrouch = false;
        }

        public void BeginMoveStep()
        {
            _hasWallHit = false;
        }

        public void NotifyControllerColliderHit(ControllerColliderHit hit)
        {
            if (_isApplyingGlide || hit == null || hit.collider == null)
                return;

            if (hit.collider.isTrigger || hit.normal.y >= MaxWallNormalY)
                return;

            if (hit.gameObject.layer == 2 || hit.collider.TryGetComponent<CoopZombieHitbox>(out _))
                return;

            _lastWallNormal = hit.normal;
            _hasWallHit = true;
        }

        public bool HasStandingHeadroom(Transform playerTransform, CharacterController cc)
        {
            if (playerTransform == null)
                return true;

            float radius = HeadroomSphereRadius;
            float originOffset = radius + 0.04f;
            float topClearance = TacticalMovementDomain.StandingColliderHeight - 0.02f;
            float castDistance = Mathf.Max(0.10f, topClearance - originOffset - radius);
            Vector3 origin = playerTransform.position + Vector3.up * originOffset;

            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                radius,
                Vector3.up,
                _headroomHits,
                castDistance,
                EnvironmentHeadroomMask,
                QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _headroomHits[i].collider;
                if (col == null || col == cc || col.transform.IsChildOf(playerTransform))
                    continue;
                if (col.GetComponentInParent<CoopZombieHitbox>() != null)
                    continue;

                return false;
            }

            return true;
        }

        public void StepSlideAndPosture(
            float dt,
            Transform playerTransform,
            CharacterController cc,
            bool downed,
            bool isGrounded,
            bool isSprinting,
            bool crouchPressed,
            bool cancelActionPressed,
            Vector3 wishDir,
            float currentHorizontalSpeed,
            float maxSprintSpeed,
            out bool startedSlide,
            out bool cancelledEarly,
            out bool endedNaturally,
            out bool resultingCrouching,
            out Vector3 slideVelocity)
        {
            startedSlide = false;
            cancelledEarly = false;
            endedNaturally = false;
            slideVelocity = Vector3.zero;

            bool crouchJustPressed = crouchPressed && !_wasCrouchPressed;
            _wasCrouchPressed = crouchPressed;

            if (downed)
            {
                if (_domain.IsSliding)
                {
                    _domain.CancelSlide();
                    cancelledEarly = true;
                }
                _lockedOutStandingCrouch = false;
                resultingCrouching = false;
                return;
            }

            if (crouchJustPressed && !_domain.IsSliding && isGrounded && isSprinting)
            {
                float speedRatio = maxSprintSpeed > 0.1f ? currentHorizontalSpeed / maxSprintSpeed : 0f;
                if (_domain.TryStartSlide(isGrounded, isSprinting, speedRatio))
                {
                    Vector3 entryDir = wishDir.sqrMagnitude > 0.001f ? wishDir : playerTransform.forward;
                    entryDir.y = 0f;
                    _lockedSlideDir = entryDir.sqrMagnitude > 0.0001f ? entryDir.normalized : Vector3.forward;
                    startedSlide = true;
                    _lockedOutStandingCrouch = false;
                }
            }

            if (_domain.IsSliding && cancelActionPressed && _domain.TryCancelSlideByAction())
            {
                cancelledEarly = true;
                _lockedOutStandingCrouch = !HasStandingHeadroom(playerTransform, cc);
            }

            SlideStateSnapshot snap = _domain.Step(dt, isGrounded, isSprinting);
            if (_domain.ExitedNaturallyLastStep)
            {
                endedNaturally = true;
                _lockedOutStandingCrouch = !HasStandingHeadroom(playerTransform, cc);
            }
            else if (_domain.CancelledByAirborneLastStep)
            {
                cancelledEarly = true;
                _lockedOutStandingCrouch = false;
            }

            if (snap.IsSliding)
            {
                Vector3 steeredDir = ComputeSteeredSlideDirection(_lockedSlideDir, wishDir);
                slideVelocity = steeredDir * (maxSprintSpeed * snap.SpeedMultiplier);
                resultingCrouching = false;
                return;
            }

            bool wantsManualCrouch = !isSprinting && isGrounded && crouchPressed;
            if (wantsManualCrouch)
            {
                _lockedOutStandingCrouch = false;
                resultingCrouching = true;
                return;
            }

            if (_lockedOutStandingCrouch)
            {
                if (HasStandingHeadroom(playerTransform, cc))
                    _lockedOutStandingCrouch = false;
                else
                {
                    resultingCrouching = true;
                    return;
                }
            }

            resultingCrouching = false;
        }

        public void StepAndMove(
            CoopPlayerController owner,
            CharacterController cc,
            float dt,
            bool downed,
            bool isGrounded,
            bool isSprinting,
            bool crouchPressed,
            bool cancelActionPressed,
            Vector3 wishDir,
            float walkSpeed,
            float sprintMultiplier,
            float perkMult,
            ref Vector3 horizontalVelocity,
            float verticalVelocity,
            Vector3 externalKnockback,
            CoopFootstepAudioPresenter footstepPresenter,
            out bool resultingSprinting,
            out bool resultingCrouching)
        {
            float maxSprintSpeed = walkSpeed * sprintMultiplier * perkMult;
            float currentHorizSpeed = Mathf.Sqrt(horizontalVelocity.x * horizontalVelocity.x + horizontalVelocity.z * horizontalVelocity.z);
            StepSlideAndPosture(
                dt, owner.transform, cc, downed, isGrounded, isSprinting, crouchPressed, cancelActionPressed,
                wishDir, currentHorizSpeed, maxSprintSpeed,
                out bool startedSlide, out bool cancelledEarly, out _, out resultingCrouching, out Vector3 slideVel);

            if (startedSlide) footstepPresenter?.PlaySlideFoley();
            else if (cancelledEarly) footstepPresenter?.StopSlideFoley(0.06f);

            resultingSprinting = isSprinting && !_domain.IsSliding;
            float speed = (downed ? 1.1f : walkSpeed * (resultingSprinting ? sprintMultiplier : (resultingCrouching ? 0.60f : 1f))) * (downed ? 1f : perkMult);
            horizontalVelocity = _domain.IsSliding ? slideVel : wishDir * speed;

            owner.ApplyPostureCapsuleAndEyeHeight(downed, resultingCrouching, dt, instant: false, sliding: _domain.IsSliding);
            if (cc != null && dt > 0f)
            {
                Vector3 preMovePos = owner.transform.position;
                BeginMoveStep();
                cc.Move((horizontalVelocity + externalKnockback + Vector3.up * verticalVelocity) * dt);
                ApplyPostMoveCornerGlide(cc, preMovePos, horizontalVelocity * dt);
            }
        }

        public void ApplyPostMoveCornerGlide(CharacterController cc, Vector3 preMovePos, Vector3 desiredHorizontalDisp)
        {
            if (!_hasWallHit || cc == null)
                return;

            Vector3 actualHoriz = cc.transform.position - preMovePos;
            actualHoriz.y = 0f;
            Vector3 desiredHoriz = new Vector3(desiredHorizontalDisp.x, 0f, desiredHorizontalDisp.z);
            float desiredMag = desiredHoriz.magnitude;
            if (desiredMag < 0.0001f)
                return;

            // Only assist when horizontal motion was noticeably snagged by a grazing wall contact.
            if (actualHoriz.magnitude >= desiredMag * 0.90f)
                return;

            Vector3 remaining = desiredHoriz - actualHoriz;
            Vector3 deflected = DeflectHorizontalDisplacement(remaining, _lastWallNormal);
            if (deflected.sqrMagnitude <= 0.000001f)
                return;

            _isApplyingGlide = true;
            cc.Move(deflected);
            _isApplyingGlide = false;
        }

        public static Vector3 DeflectHorizontalDisplacement(Vector3 desiredHorizontalDisp, Vector3 wallNormal)
        {
            if (wallNormal.y >= MaxWallNormalY)
                return Vector3.zero;

            Vector3 horizDisp = new Vector3(desiredHorizontalDisp.x, 0f, desiredHorizontalDisp.z);
            float dispMag = horizDisp.magnitude;
            if (dispMag <= 0.00001f)
                return Vector3.zero;

            Vector3 horizNormal = new Vector3(wallNormal.x, 0f, wallNormal.z);
            if (horizNormal.sqrMagnitude <= 0.0001f)
                return Vector3.zero;
            horizNormal.Normalize();

            Vector3 moveDir = horizDisp / dispMag;
            float intoWallDot = Vector3.Dot(moveDir, -horizNormal);
            if (intoWallDot <= 0f || intoWallDot >= MaxGrazingIntoWallDot)
                return Vector3.zero;

            Vector3 projected = Vector3.ProjectOnPlane(horizDisp, horizNormal);
            float projMag = projected.magnitude;
            if (projMag <= 0.00001f)
                return Vector3.zero;

            return projected * Mathf.Min(1.0f, dispMag / projMag);
        }

        private static Vector3 ComputeSteeredSlideDirection(Vector3 lockedForward, Vector3 wishDir)
        {
            Vector3 flatWish = new Vector3(wishDir.x, 0f, wishDir.z);
            if (flatWish.sqrMagnitude <= 0.0001f)
                return lockedForward;

            flatWish.Normalize();
            float angle = Vector3.SignedAngle(lockedForward, flatWish, Vector3.up);
            float clampedAngle = Mathf.Clamp(angle, -TacticalMovementDomain.MaxSteerAngleDegrees, TacticalMovementDomain.MaxSteerAngleDegrees);
            return (Quaternion.AngleAxis(clampedAngle, Vector3.up) * lockedForward).normalized;
        }
    }
}
