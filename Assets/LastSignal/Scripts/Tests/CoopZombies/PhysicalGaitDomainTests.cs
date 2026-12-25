using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class PhysicalGaitDomainTests
    {
        [Test]
        public void WalkStrideCycle_ProducesRealisticTacticalCadence_NotFastTinySteps()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            Assert.That(cfg.StrideLengthWalk, Is.GreaterThanOrEqualTo(2.20f));
            Assert.That(cfg.StrideLengthWalk, Is.LessThanOrEqualTo(2.40f));
            Assert.That(cfg.StrideLengthCrouch, Is.GreaterThanOrEqualTo(1.65f));
            Assert.That(cfg.StrideLengthSprint, Is.GreaterThanOrEqualTo(2.70f));

            float walkStepsPerSec = MeasureStepsPerSecond(in cfg, speedMps: 5.4f, isCrouching: false, isSprinting: false, seconds: 10f);
            float crouchStepsPerSec = MeasureStepsPerSecond(in cfg, speedMps: 3.24f, isCrouching: true, isSprinting: false, seconds: 10f);
            float sprintStepsPerSec = MeasureStepsPerSecond(in cfg, speedMps: 7.83f, isCrouching: false, isSprinting: true, seconds: 10f);

            Assert.That(walkStepsPerSec, Is.InRange(1.55f, 1.90f),
                "Tactical walk cadence must feel heavy and deliberate (~1.55-1.85 steps/sec, never > 2.8 steps/sec).");
            Assert.That(crouchStepsPerSec, Is.InRange(1.15f, 1.55f));
            Assert.That(sprintStepsPerSec, Is.InRange(1.90f, 2.35f));
        }

        [Test]
        public void AsymmetricHeelStrikeWaveform_HasSharpDownwardDipAndSlowerControlledRise()
        {
            const int sampleCount = 1000;
            float minVal = float.MaxValue;
            float maxVal = float.MinValue;
            int minIndex = 0;
            int maxIndex = 0;

            for (int i = 0; i < sampleCount; i++)
            {
                double p01 = (i / (double)sampleCount) * 0.5;
                float val = GaitCadenceSolver.EvaluateAsymmetricVerticalWave(p01);
                if (val < minVal)
                {
                    minVal = val;
                    minIndex = i;
                }
                if (val > maxVal)
                {
                    maxVal = val;
                    maxIndex = i;
                }
            }

            // Trough sits right after 0.0 heel-strike (~0.047 cycles -> index ~94 of 1000 in [0, 0.5])
            Assert.That(minVal, Is.LessThan(-0.95f));
            Assert.That(maxVal, Is.GreaterThan(0.95f));
            int riseSamples = (maxIndex - minIndex + sampleCount) % sampleCount;
            int dropSamples = sampleCount - riseSamples;
            Assert.That(riseSamples, Is.GreaterThan(dropSamples),
                "Heel-strike drop must be noticeably faster than the controlled upward rise.");

            // Check lateral weight shift, roll toward planted foot, and positive nose-down pitch dip
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var solver = new GaitCadenceSolver { StridePhaseRad = 0.08f * GaitCadenceSolver.TwoPi };
            GaitStepOutput afterLeft = solver.Step(in cfg, 5.4f, 0f, 0f, true, false, false, 0f, 0f);
            Assert.That(afterLeft.CameraVerticalOffset, Is.LessThan(-0.025f));
            Assert.That(afterLeft.CameraLateralOffset, Is.LessThan(-0.01f));
            Assert.That(afterLeft.CameraRotOffsetDeg.Z, Is.GreaterThan(0.5f));
            Assert.That(afterLeft.CameraPitchOffsetDeg, Is.GreaterThan(0.4f));

            solver.StridePhaseRad = 0.58f * GaitCadenceSolver.TwoPi;
            GaitStepOutput afterRight = solver.Step(in cfg, 5.4f, 0f, 0f, true, false, false, 0f, 0f);
            Assert.That(afterRight.CameraVerticalOffset, Is.LessThan(-0.025f));
            Assert.That(afterRight.CameraLateralOffset, Is.GreaterThan(0.01f));
            Assert.That(afterRight.CameraRotOffsetDeg.Z, Is.LessThan(-0.5f));
        }

        [Test]
        public void FootstepEvents_FireAtZeroAndHalfPhaseCrossings_WithWeaponPhaseLag()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var solver = new GaitCadenceSolver();
            solver.Reset();

            const float dt = 1f / 120f;
            float rightHeadPhase = -1f;
            float rightWeaponSettlePhase = -1f;
            float leftHeadPhase = -1f;
            float leftWeaponSettlePhase = -1f;

            for (int i = 0; i < 200; i++)
            {
                GaitStepOutput outp = solver.Step(in cfg, 5.4f, 0f, 0f, true, false, false, 0f, dt);

                if (outp.FootstepEvent == FootstepEvent.RightPlanted && rightHeadPhase < 0f)
                {
                    rightHeadPhase = outp.NormalizedPhase01;
                    Assert.That(outp.ImpactStrength, Is.InRange(0.4f, 1.0f));
                }
                else if (outp.FootstepEvent == FootstepEvent.LeftPlanted && leftHeadPhase < 0f)
                {
                    leftHeadPhase = outp.NormalizedPhase01;
                    Assert.That(outp.ImpactStrength, Is.InRange(0.4f, 1.0f));
                }

                if (outp.TriggeredWeaponHeelSettle)
                {
                    if (outp.WeaponSettleFootSide == FootSide.Right && rightWeaponSettlePhase < 0f)
                        rightWeaponSettlePhase = outp.NormalizedPhase01;
                    else if (outp.WeaponSettleFootSide == FootSide.Left && leftWeaponSettlePhase < 0f)
                        leftWeaponSettlePhase = outp.NormalizedPhase01;
                }
            }

            Assert.That(rightHeadPhase, Is.EqualTo(0.50f).Within(0.02f));
            Assert.That(leftHeadPhase, Is.LessThan(0.03f));
            Assert.That(rightWeaponSettlePhase - rightHeadPhase, Is.InRange(0.11f, 0.18f),
                "Weapon heel-strike settle must trail head heel-strike by ~45-60 degrees (0.125-0.167 cycles).");
            Assert.That(leftWeaponSettlePhase, Is.InRange(0.11f, 0.18f));
        }

        [Test]
        public void StartStopAccelerationInertia_PullsBackOnAccelAndCarriesForwardWithDipOnBrake()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var accelSolver = new GaitCadenceSolver();
            var brakeSolver = new GaitCadenceSolver();

            GaitStepOutput accelOut = default;
            GaitStepOutput brakeOut = default;
            for (int i = 0; i < 15; i++)
            {
                accelOut = accelSolver.Step(in cfg, 4.0f, 0f, forwardAccel: 14f, isGrounded: true, false, false, 0f, 0.016f);
                brakeOut = brakeSolver.Step(in cfg, 4.0f, 0f, forwardAccel: -14f, isGrounded: true, false, false, 0f, 0.016f);
            }

            Assert.That(accelOut.WeaponPosOffset.Z, Is.LessThan(-0.004f),
                "Forward acceleration must pull weapon back (-Z).");
            Assert.That(brakeOut.WeaponPosOffset.Z, Is.GreaterThan(0.004f),
                "Braking/stopping must carry weapon momentum forward (+Z).");
            Assert.That(brakeOut.WeaponPosOffset.Y, Is.LessThan(accelOut.WeaponPosOffset.Y - 0.002f),
                "Braking must dip the weapon downward.");
        }

        [Test]
        public void SteadyState_AllocatesZeroBytesAndResistsDtSpikes()
        {
            GaitCadenceConfig cfg = GaitCadenceConfig.CreateDefault();
            var solver = new GaitCadenceSolver();
            solver.Reset();

            for (int i = 0; i < 10; i++)
                solver.Step(in cfg, 5.4f, 1.2f, 4f, true, false, false, 0.25f, 1f / 60f);

            bool allFinite = true;
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                GaitStepOutput o = solver.Step(in cfg, 5.4f, 1.2f, -3f, true, false, false, 0.25f, i == 60 ? 2.5f : 1f / 60f);
                allFinite &= o.WeaponPosOffset.IsFinite && o.WeaponRotOffsetDeg.IsFinite && o.CameraRotOffsetDeg.IsFinite;
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(allFinite, Is.True);
            Assert.That(after - before, Is.EqualTo(0L));
        }

        private static float MeasureStepsPerSecond(
            in GaitCadenceConfig cfg,
            float speedMps,
            bool isCrouching,
            bool isSprinting,
            float seconds)
        {
            var solver = new GaitCadenceSolver();
            solver.Reset();
            const float dt = 1f / 120f;
            int totalFrames = (int)Math.Round(seconds / dt);
            int footsteps = 0;

            for (int i = 0; i < totalFrames; i++)
            {
                GaitStepOutput outp = solver.Step(
                    in cfg,
                    speedMps,
                    strafeSpeed: 0f,
                    forwardAccel: 0f,
                    isGrounded: true,
                    isCrouching: isCrouching,
                    isSprinting: isSprinting,
                    adsAlpha: 0f,
                    dt: dt);
                if (outp.FootstepEvent != FootstepEvent.None)
                    footsteps++;
            }

            return footsteps / seconds;
        }
    }
}
