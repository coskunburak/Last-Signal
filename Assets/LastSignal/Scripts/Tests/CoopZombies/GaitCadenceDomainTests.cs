using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class GaitCadenceDomainTests
    {
        [Test]
        public void StationaryPlayer_ProducesZeroPhaseAdvanceAndNoFootstep()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var solver = new GaitCadenceSolver();
            solver.Reset();

            for (int i = 0; i < 60; i++)
            {
                GaitStepOutput output = solver.Step(
                    in cfg,
                    horizontalSpeed: 0f,
                    strafeSpeed: 0f,
                    forwardAccel: 0f,
                    isGrounded: true,
                    isCrouching: false,
                    isSprinting: false,
                    adsAlpha: 0f,
                    dt: 1f / 60f);

                Assert.That(solver.StridePhaseRad, Is.EqualTo(0f));
                Assert.That(output.TriggeredFootstep, Is.False);
                Assert.That(output.FootstepEvent, Is.EqualTo(FootstepEvent.None));
                Assert.That(output.WeaponPosOffset.Magnitude, Is.EqualTo(0f).Within(1e-5f));
                Assert.That(output.CameraVerticalOffset, Is.EqualTo(0f).Within(1e-5f));
            }
        }

        [Test]
        public void WalkingFullStrides_AlternatesRightThenLeftHeelStrikes()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var solver = new GaitCadenceSolver();
            solver.Reset();

            // At walkSpeed 5.4 m/s (tactical equivalent 2.00 m/s) and 2.30m full stride cycle,
            // 1 full cycle = 1.15s -> 2.30s = 2 full cycles = 4 alternating footsteps (0.5, 1.0, 1.5, 2.0).
            const float walkSpeed = 5.4f;
            const float dt = 1f / 120f;
            var sides = new List<FootSide>();
            var events = new List<FootstepEvent>();

            for (int i = 0; i < 278; i++) // 2.317s -> cleanly crosses 0.5, 1.0, 1.5, 2.0 cycles
            {
                GaitStepOutput output = solver.Step(
                    in cfg,
                    horizontalSpeed: walkSpeed,
                    strafeSpeed: 0f,
                    forwardAccel: 0f,
                    isGrounded: true,
                    isCrouching: false,
                    isSprinting: false,
                    adsAlpha: 0f,
                    dt: dt);

                if (output.TriggeredFootstep)
                {
                    sides.Add(output.LastFootSide);
                    events.Add(output.FootstepEvent);
                }
            }

            Assert.That(sides.Count, Is.EqualTo(4));
            Assert.That(sides[0], Is.EqualTo(FootSide.Right));
            Assert.That(sides[1], Is.EqualTo(FootSide.Left));
            Assert.That(sides[2], Is.EqualTo(FootSide.Right));
            Assert.That(sides[3], Is.EqualTo(FootSide.Left));
            Assert.That(events[0], Is.EqualTo(FootstepEvent.RightPlanted));
            Assert.That(events[1], Is.EqualTo(FootstepEvent.LeftPlanted));
        }

        [Test]
        public void CrouchWalkSprint_UseDistinctStrideLengths()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            const float speed = 3.0f;
            const float dt = 0.02f;

            var crouchSolver = new GaitCadenceSolver();
            var walkSolver = new GaitCadenceSolver();
            var sprintSolver = new GaitCadenceSolver();

            crouchSolver.Step(in cfg, speed, 0f, 0f, true, isCrouching: true, isSprinting: false, 0f, dt);
            walkSolver.Step(in cfg, speed, 0f, 0f, true, isCrouching: false, isSprinting: false, 0f, dt);
            sprintSolver.Step(in cfg, speed, 0f, 0f, true, isCrouching: false, isSprinting: true, 0f, dt);

            Assert.That(crouchSolver.StridePhaseRad, Is.GreaterThan(walkSolver.StridePhaseRad));
            Assert.That(walkSolver.StridePhaseRad, Is.GreaterThan(sprintSolver.StridePhaseRad));
        }

        [Test]
        public void Airborne_HaltsPhaseAdvanceAndDecaysOutputTowardZero()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var solver = new GaitCadenceSolver();
            solver.Reset();

            GaitStepOutput lastGrounded = default;
            for (int i = 0; i < 40; i++)
                lastGrounded = solver.Step(in cfg, 5.4f, 0f, 0f, true, false, false, 0f, 1f / 60f);

            float frozenPhase = solver.StridePhaseRad;
            Assert.That(lastGrounded.WeaponPosOffset.Magnitude, Is.GreaterThan(0.001f));

            GaitStepOutput air = default;
            for (int i = 0; i < 60; i++)
            {
                air = solver.Step(in cfg, 5.4f, 0f, 0f, false, false, false, 0f, 1f / 60f);
                Assert.That(air.TriggeredFootstep, Is.False);
                Assert.That(air.FootstepEvent, Is.EqualTo(FootstepEvent.None));
                Assert.That(solver.StridePhaseRad, Is.EqualTo(frozenPhase));
            }

            Assert.That(air.WeaponPosOffset.Magnitude, Is.LessThan(0.0005f));
            Assert.That(air.CameraVerticalOffset, Is.EqualTo(0f).Within(0.0005f));
        }

        [Test]
        public void AdsAttenuation_ReducesWeaponBobBy82PercentAndUsesAdsCameraBob()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var hipSolver = new GaitCadenceSolver { StridePhaseRad = 0.9f };
            var adsSolver = new GaitCadenceSolver { StridePhaseRad = 0.9f };

            GaitStepOutput hip = default;
            GaitStepOutput ads = default;
            for (int i = 0; i < 30; i++)
            {
                hip = hipSolver.Step(in cfg, 5.4f, 0f, 0f, true, false, false, adsAlpha: 0f, dt: 0.01f);
                ads = adsSolver.Step(in cfg, 5.4f, 0f, 0f, true, false, false, adsAlpha: 1f, dt: 0.01f);
            }

            Assert.That(ads.WeaponPosOffset.X, Is.EqualTo(hip.WeaponPosOffset.X * 0.18f).Within(1e-5f));
            Assert.That(Math.Abs(ads.CameraVerticalOffset), Is.LessThanOrEqualTo(cfg.CameraAdsBobAmpY + 1e-4f));
            Assert.That(Math.Abs(ads.CameraVerticalOffset), Is.LessThan(Math.Abs(hip.CameraVerticalOffset) * 0.5f));
        }

        [Test]
        public void DtSpikesAndInvalidInputs_NeverProduceNaNOrInfinity()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var solver = new GaitCadenceSolver();
            solver.StridePhaseRad = float.NaN;

            float[] badDts = { 1.0f, -0.1f, float.NaN, float.PositiveInfinity, 0.016f };
            float[] badSpeeds = { float.NaN, float.PositiveInfinity, -5f, 12f, 5.4f };

            for (int i = 0; i < badDts.Length; i++)
            {
                GaitStepOutput outp = solver.Step(
                    in cfg,
                    badSpeeds[i],
                    float.NaN,
                    float.NegativeInfinity,
                    true,
                    false,
                    false,
                    float.NaN,
                    badDts[i]);

                Assert.That(float.IsNaN(solver.StridePhaseRad) || float.IsInfinity(solver.StridePhaseRad), Is.False);
                Assert.That(outp.WeaponPosOffset.IsFinite, Is.True);
                Assert.That(outp.WeaponRotOffsetDeg.IsFinite, Is.True);
                Assert.That(outp.CameraRotOffsetDeg.IsFinite, Is.True);
                Assert.That(float.IsNaN(outp.CameraVerticalOffset) || float.IsInfinity(outp.CameraVerticalOffset), Is.False);
                Assert.That(float.IsNaN(outp.CameraLateralOffset) || float.IsInfinity(outp.CameraLateralOffset), Is.False);
                Assert.That(float.IsNaN(outp.CameraPitchOffsetDeg) || float.IsInfinity(outp.CameraPitchOffsetDeg), Is.False);
                Assert.That(float.IsNaN(outp.NormalizedSpreadContribution) || float.IsInfinity(outp.NormalizedSpreadContribution), Is.False);
            }
        }
    }
}
