using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032E_Movement_Slide_DomainTests
    {
        private TacticalMovementDomain _move;
        private CameraDynamicsDomain _camera;

        [SetUp]
        public void SetUp()
        {
            _move = new TacticalMovementDomain();
            _camera = new CameraDynamicsDomain();
        }

        [Test]
        public void Slide_RequiresMinimumSprintTime_AndSpeedRatio()
        {
            _move.Step(0.10f, isGrounded: true, isSprinting: true);
            Assert.IsFalse(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 0.95f));

            _move.Step(0.14f, isGrounded: true, isSprinting: true);
            Assert.IsFalse(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 0.60f));
            Assert.IsFalse(_move.TryStartSlide(isGrounded: false, isSprinting: true, horizontalSpeedRatio01: 0.95f));
            Assert.IsFalse(_move.TryStartSlide(isGrounded: true, isSprinting: false, horizontalSpeedRatio01: 0.95f));

            Assert.IsTrue(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 0.90f));
            Assert.IsTrue(_move.IsSliding);
        }

        [Test]
        public void Slide_DecaysQuadraticEaseOutFromBurstToEndSpeed_AndExitsAfterDuration()
        {
            _move.Step(0.25f, isGrounded: true, isSprinting: true);
            Assert.IsTrue(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 1.0f));

            SlideStateSnapshot startSnap = _move.Step(0.02f, isGrounded: true, isSprinting: false);
            Assert.IsTrue(startSnap.IsSliding);
            Assert.Greater(startSnap.SpeedMultiplier, 1.25f);
            Assert.AreEqual(TacticalMovementDomain.SlideEyeHeightMeters, startSnap.TargetEyeHeightMeters, 0.001f);
            Assert.AreEqual(TacticalMovementDomain.SlideColliderHeight, startSnap.TargetColliderHeight, 0.001f);
            Assert.AreEqual(TacticalMovementDomain.WeaponCantRollDegrees, startSnap.WeaponCantRollDegrees, 0.001f);

            SlideStateSnapshot lateSnap = _move.Step(0.55f, isGrounded: true, isSprinting: false);
            Assert.IsTrue(lateSnap.IsSliding);
            Assert.Less(lateSnap.SpeedMultiplier, 0.85f);
            Assert.GreaterOrEqual(lateSnap.SpeedMultiplier, TacticalMovementDomain.EndSpeedMultiplier - 0.001f);

            SlideStateSnapshot endSnap = _move.Step(0.15f, isGrounded: true, isSprinting: false);
            Assert.IsFalse(endSnap.IsSliding);
            Assert.IsTrue(_move.ExitedNaturallyLastStep);
            Assert.Greater(_move.CooldownRemaining, 0f);
        }

        [Test]
        public void SlideCancel_Enforces250MsCancelGate_And550MsCooldownAntiSpam()
        {
            _move.Step(0.30f, isGrounded: true, isSprinting: true);
            Assert.IsTrue(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 1.0f));

            _move.Step(0.10f, isGrounded: true, isSprinting: true);
            Assert.IsFalse(_move.TryCancelSlideByAction());
            Assert.IsTrue(_move.IsSliding);

            _move.Step(0.16f, isGrounded: true, isSprinting: true);
            Assert.IsTrue(_move.TryCancelSlideByAction());
            Assert.IsFalse(_move.IsSliding);
            Assert.AreEqual(TacticalMovementDomain.SlideCooldownSeconds, _move.CooldownRemaining, 0.001f);

            // Immediate re-slide blocked by 0.55s cooldown even after 0.25s sprint.
            _move.Step(0.25f, isGrounded: true, isSprinting: true);
            Assert.IsFalse(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 1.0f));

            // Allowed once cooldown clears and 0.22s continuous sprint is met.
            _move.Step(0.40f, isGrounded: true, isSprinting: true);
            Assert.IsTrue(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 1.0f));
        }

        [Test]
        public void SlideOffLedge_CancelsIntoAirborneAfter120MsGrace()
        {
            _move.Step(0.25f, isGrounded: true, isSprinting: true);
            Assert.IsTrue(_move.TryStartSlide(isGrounded: true, isSprinting: true, horizontalSpeedRatio01: 1.0f));

            SlideStateSnapshot graceSnap = _move.Step(0.08f, isGrounded: false, isSprinting: false);
            Assert.IsTrue(graceSnap.IsSliding);

            SlideStateSnapshot fallSnap = _move.Step(0.06f, isGrounded: false, isSprinting: false);
            Assert.IsFalse(fallSnap.IsSliding);
            Assert.IsTrue(_move.CancelledByAirborneLastStep);
        }

        [Test]
        public void CameraDynamics_ComputesDynamicFovTargets_AndSmoothAdsZoom()
        {
            CameraDynamicsTarget walk = _camera.Evaluate(90f, 0.78f, 0f, true, false, false, false, 0f, 1.0f);
            Assert.AreEqual(90f, walk.TargetFovDegrees, 0.01f);

            CameraDynamicsTarget sprint = _camera.Evaluate(90f, 0.78f, 0f, true, true, false, false, 0f, 1.4f);
            Assert.AreEqual(96f, sprint.TargetFovDegrees, 0.01f);

            CameraDynamicsTarget slide = _camera.Evaluate(90f, 0.78f, 0f, true, false, true, false, 0f, 1.5f);
            Assert.AreEqual(99f, slide.TargetFovDegrees, 0.01f);
            Assert.AreEqual(CameraDynamicsDomain.SlideEyeDipMeters, slide.EyeDipOffsetMeters, 0.001f);

            CameraDynamicsTarget crouch = _camera.Evaluate(90f, 0.78f, 0f, true, false, false, true, 0f, 0.5f);
            Assert.AreEqual(88f, crouch.TargetFovDegrees, 0.01f);

            CameraDynamicsTarget ads = _camera.Evaluate(90f, 0.78f, 1.0f, true, false, true, false, 0f, 1.0f);
            Assert.AreEqual(90f * 0.78f, ads.TargetFovDegrees, 0.01f);
        }

        [Test]
        public void CameraDynamics_ComputesStrafeAndSlideRoll_AttenuatesInAds_AndScalesWithMotionSetting()
        {
            CameraDynamicsTarget strafeRight = _camera.Evaluate(90f, 0.78f, 0f, true, false, false, false, 1.0f, 1.0f);
            Assert.AreEqual(-1.8f, strafeRight.StrafeRollDegrees, 0.01f);
            Assert.AreEqual(0.018f, strafeRight.HeadbobAmplitudeMeters, 0.001f);

            CameraDynamicsTarget sprintBob = _camera.Evaluate(90f, 0.78f, 0f, true, true, false, false, 0f, 1.4f);
            Assert.AreEqual(0.032f, sprintBob.HeadbobAmplitudeMeters, 0.001f);

            CameraDynamicsTarget slideRoll = _camera.Evaluate(90f, 0.78f, 0f, true, false, true, false, 0f, 1.4f);
            Assert.AreEqual(2.8f, slideRoll.SlideRollDegrees, 0.01f);
            Assert.AreEqual(0f, slideRoll.HeadbobAmplitudeMeters, 0.0001f);

            CameraDynamicsTarget adsStrafe = _camera.Evaluate(90f, 0.78f, 1.0f, true, false, false, false, 1.0f, 1.0f);
            Assert.AreEqual(-1.8f * 0.35f, adsStrafe.StrafeRollDegrees, 0.01f);
            Assert.AreEqual(0.018f * 0.20f, adsStrafe.HeadbobAmplitudeMeters, 0.0005f);

            _camera.SetCameraMotionScale(0.0f);
            CameraDynamicsTarget muted = _camera.Evaluate(90f, 0.78f, 0f, true, true, true, false, 1.0f, 1.4f);
            Assert.AreEqual(0f, muted.TargetRollDegrees, 0.0001f);
            Assert.AreEqual(0f, muted.HeadbobAmplitudeMeters, 0.0001f);
        }

        [Test]
        public void NetworkFlags_AndAnimationState_IncludeIsSlidingBit()
        {
            Assert.AreEqual(128, (int)CoopMovementInputFlags.IsSliding);
            var anim = new CoopPlayerAnimationState(
                0f, 1.2f, 1.2f, 0f,
                CoopSoldierWeaponClass.AssaultRifle,
                CoopSoldierPosture.Standing,
                isAiming: false, isSprinting: false, isReloading: false,
                isGrounded: true, isDowned: false, isDead: false, isBleeding: false,
                isSliding: true);
            Assert.IsTrue(anim.IsSliding);

            var downedAnim = new CoopPlayerAnimationState(
                0f, 0f, 0f, 0f,
                CoopSoldierWeaponClass.Sidearm,
                CoopSoldierPosture.DownedProne,
                false, false, false, true, isDowned: true, isDead: false, isBleeding: false, isSliding: true);
            Assert.IsFalse(downedAnim.IsSliding);
        }
    }
}
