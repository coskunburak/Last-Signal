using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class DamageFeedbackDomainTests
    {
        [Test]
        public void ComputeBearing_ClassifiesCardinalAndDiagonalAnglesAccurately()
        {
            Float3 origin = Float3.Zero;
            Float3 fwd = new Float3(0f, 0f, 1f);
            Float3 right = new Float3(1f, 0f, 0f);

            DamageBearingResult front = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(0f, 0f, 5f));
            Assert.That(front.Sector, Is.EqualTo(DamageDirectionSector.Front));
            Assert.That(front.SignedAngleDeg, Is.EqualTo(0f).Within(0.01f));
            Assert.That(front.LocalForwardDot, Is.EqualTo(1f).Within(0.001f));

            DamageBearingResult rightHit = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(4f, 0f, 0f));
            Assert.That(rightHit.Sector, Is.EqualTo(DamageDirectionSector.Right));
            Assert.That(rightHit.SignedAngleDeg, Is.EqualTo(90f).Within(0.01f));
            Assert.That(rightHit.LocalRightDot, Is.EqualTo(1f).Within(0.001f));

            DamageBearingResult leftHit = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(-4f, 0f, 0f));
            Assert.That(leftHit.Sector, Is.EqualTo(DamageDirectionSector.Left));
            Assert.That(leftHit.SignedAngleDeg, Is.EqualTo(-90f).Within(0.01f));
            Assert.That(leftHit.LocalRightDot, Is.EqualTo(-1f).Within(0.001f));

            DamageBearingResult rearHit = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(0f, 0f, -6f));
            Assert.That(rearHit.Sector, Is.EqualTo(DamageDirectionSector.Rear));
            Assert.That(Math.Abs(rearHit.SignedAngleDeg), Is.EqualTo(180f).Within(0.01f));
            Assert.That(rearHit.LocalForwardDot, Is.EqualTo(-1f).Within(0.001f));

            // Boundary diagonals: +-45 deg -> Front, +-135 deg -> Rear
            DamageBearingResult diagFrontRight = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(1f, 0f, 1f));
            Assert.That(diagFrontRight.SignedAngleDeg, Is.EqualTo(45f).Within(0.05f));
            Assert.That(diagFrontRight.Sector, Is.EqualTo(DamageDirectionSector.Front));

            DamageBearingResult diagFrontLeft = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(-1f, 0f, 1f));
            Assert.That(diagFrontLeft.SignedAngleDeg, Is.EqualTo(-45f).Within(0.05f));
            Assert.That(diagFrontLeft.Sector, Is.EqualTo(DamageDirectionSector.Front));

            DamageBearingResult diagRearRight = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(1f, 0f, -1f));
            Assert.That(diagRearRight.SignedAngleDeg, Is.EqualTo(135f).Within(0.05f));
            Assert.That(diagRearRight.Sector, Is.EqualTo(DamageDirectionSector.Rear));

            DamageBearingResult diagRearLeft = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, new Float3(-1f, 0f, -1f));
            Assert.That(diagRearLeft.SignedAngleDeg, Is.EqualTo(-135f).Within(0.05f));
            Assert.That(diagRearLeft.Sector, Is.EqualTo(DamageDirectionSector.Rear));
        }

        [Test]
        public void ComputeBearing_RespectsRotatedPlayerHeading_AndDegenerateFallbackNeverProducesNaN()
        {
            // Player facing +X (Right is -Z)
            Float3 pos = new Float3(10f, 1.5f, -4f);
            Float3 fwd = new Float3(1f, 0f, 0f);
            Float3 right = new Float3(0f, 0f, -1f);

            DamageBearingResult behindRotated = DamageFeedbackDomain.ComputeBearing(pos, fwd, right, new Float3(6f, 0f, -4f));
            Assert.That(behindRotated.Sector, Is.EqualTo(DamageDirectionSector.Rear));
            Assert.That(Math.Abs(behindRotated.SignedAngleDeg), Is.EqualTo(180f).Within(0.01f));

            // Degenerate zero-distance and NaN inputs fall back cleanly to Front with zero NaN
            DamageBearingResult zeroDist = DamageFeedbackDomain.ComputeBearing(pos, fwd, right, pos);
            Assert.That(zeroDist.Sector, Is.EqualTo(DamageDirectionSector.Front));
            Assert.That(zeroDist.SignedAngleDeg, Is.EqualTo(0f));
            Assert.That(float.IsNaN(zeroDist.LocalRightDot), Is.False);
            Assert.That(float.IsNaN(zeroDist.LocalForwardDot), Is.False);

            DamageBearingResult nanInput = DamageFeedbackDomain.ComputeBearing(
                new Float3(float.NaN, 0f, 0f),
                new Float3(0f, 0f, float.PositiveInfinity),
                Float3.Zero,
                new Float3(0f, float.NaN, 0f));
            Assert.That(nanInput.Sector, Is.EqualTo(DamageDirectionSector.Front));
            Assert.That(float.IsNaN(nanInput.SignedAngleDeg), Is.False);
        }

        [Test]
        public void ComputeImpulses_ProducesExpectedDirectionalSignsForRearLeftRightAndFront()
        {
            Float3 origin = Float3.Zero;
            Float3 fwd = new Float3(0f, 0f, 1f);
            Float3 right = new Float3(1f, 0f, 0f);

            var rearHit = new PlayerDamageHitEvent(new Float3(0.4f, 0f, -4f), 25f, 0f, 25f, 0.75f, false, true, 1u);
            DamageBearingResult rearBearing = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, rearHit.AttackerWorldPosition);
            DamagePunchImpulse rearImpulse = DamageFeedbackDomain.ComputeImpulses(in rearHit, in rearBearing);
            Assert.That(rearImpulse.CameraRotVelocity.X, Is.GreaterThan(0f), "Rear hit must nod head forward (+pitch).");
            Assert.That(rearImpulse.CameraPosVelocity.Z, Is.GreaterThan(0f), "Rear hit must shove camera forward (+Z).");
            Assert.That(rearImpulse.CameraPosVelocity.Y, Is.LessThan(0f), "Rear hit must dip camera slightly (-Y).");

            var leftHit = new PlayerDamageHitEvent(new Float3(-4f, 0f, 0f), 25f, 0f, 25f, 0.75f, false, true, 2u);
            DamageBearingResult leftBearing = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, leftHit.AttackerWorldPosition);
            DamagePunchImpulse leftImpulse = DamageFeedbackDomain.ComputeImpulses(in leftHit, in leftBearing);
            Assert.That(leftImpulse.CameraRotVelocity.Z, Is.LessThan(0f), "Left hit must roll camera right (-roll).");
            Assert.That(leftImpulse.CameraRotVelocity.Y, Is.GreaterThan(0f), "Left hit must yaw right (+yaw).");
            Assert.That(leftImpulse.CameraPosVelocity.X, Is.GreaterThan(0f), "Left hit must push camera right (+X).");

            var rightHit = new PlayerDamageHitEvent(new Float3(4f, 0f, 0f), 25f, 0f, 25f, 0.75f, false, true, 3u);
            DamageBearingResult rightBearing = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, rightHit.AttackerWorldPosition);
            DamagePunchImpulse rightImpulse = DamageFeedbackDomain.ComputeImpulses(in rightHit, in rightBearing);
            Assert.That(rightImpulse.CameraRotVelocity.Z, Is.GreaterThan(0f), "Right hit must roll camera left (+roll).");
            Assert.That(rightImpulse.CameraRotVelocity.Y, Is.LessThan(0f), "Right hit must yaw left (-yaw).");
            Assert.That(rightImpulse.CameraPosVelocity.X, Is.LessThan(0f), "Right hit must push camera left (-X).");

            var frontHit = new PlayerDamageHitEvent(new Float3(0f, 0f, 4f), 25f, 0f, 25f, 0.75f, false, true, 4u);
            DamageBearingResult frontBearing = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, frontHit.AttackerWorldPosition);
            DamagePunchImpulse frontImpulse = DamageFeedbackDomain.ComputeImpulses(in frontHit, in frontBearing);
            Assert.That(frontImpulse.CameraRotVelocity.X, Is.LessThan(0f), "Front hit must kick camera upward (-pitch).");
            Assert.That(frontImpulse.CameraPosVelocity.Z, Is.LessThan(0f), "Front hit must recoil camera backward (-Z).");
        }

        [Test]
        public void ComputeImpulses_AppliesSeverityFloorArmorAttenuationAndArmorBreakAccent()
        {
            DamageBearingResult rearBearing = new DamageBearingResult(180f, 0f, -1f, DamageDirectionSector.Rear);

            // Very light hit still hits floor (0.55f)
            var lightHit = new PlayerDamageHitEvent(new Float3(0f, 0f, -2f), 5f, 0f, 5f, 0.95f, false, true, 1u);
            var floorHit = new PlayerDamageHitEvent(new Float3(0f, 0f, -2f), 19.25f, 0f, 19.25f, 0.80f, false, true, 2u);
            DamagePunchImpulse lightImpulse = DamageFeedbackDomain.ComputeImpulses(in lightHit, in rearBearing);
            DamagePunchImpulse floorImpulse = DamageFeedbackDomain.ComputeImpulses(in floorHit, in rearBearing);
            Assert.That(lightImpulse.CameraRotVelocity.X, Is.EqualTo(floorImpulse.CameraRotVelocity.X).Within(0.01f));

            // Armor-only hit attenuates camera punch vs flesh hit
            var armorOnlyHit = new PlayerDamageHitEvent(new Float3(0f, 0f, -2f), 25f, 25f, 0f, 1.0f, false, true, 3u);
            var fleshHit = new PlayerDamageHitEvent(new Float3(0f, 0f, -2f), 25f, 0f, 25f, 0.75f, false, true, 4u);
            DamagePunchImpulse armorImpulse = DamageFeedbackDomain.ComputeImpulses(in armorOnlyHit, in rearBearing);
            DamagePunchImpulse fleshImpulse = DamageFeedbackDomain.ComputeImpulses(in fleshHit, in rearBearing);
            Assert.That(armorImpulse.CameraRotVelocity.X, Is.LessThan(fleshImpulse.CameraRotVelocity.X));

            // Armor break adds +15% punch accent and high-frequency haptics boost
            var armorBreakHit = new PlayerDamageHitEvent(new Float3(0f, 0f, -2f), 25f, 12.5f, 12.5f, 0.875f, true, true, 5u);
            DamagePunchImpulse breakImpulse = DamageFeedbackDomain.ComputeImpulses(in armorBreakHit, in rearBearing);
            Assert.That(breakImpulse.CameraRotVelocity.X, Is.EqualTo(fleshImpulse.CameraRotVelocity.X * 1.15f).Within(0.05f));
            Assert.That(breakImpulse.RightMotorWeight, Is.GreaterThan(fleshImpulse.RightMotorWeight));
        }

        [Test]
        public void HitSlowState_NeverStacksBelowFloorAcrossRapidMultiHits_AndRecoversCleanly()
        {
            var slow = new HitSlowState();
            slow.Reset();
            Assert.That(slow.CurrentMultiplier, Is.EqualTo(1.0f));

            // 10 rapid hits spaced 30ms apart
            for (int hit = 0; hit < 10; hit++)
            {
                slow.TriggerHit(
                    HitSlowState.DefaultSlowMultiplier,
                    HitSlowState.DefaultDurationSec,
                    HitSlowState.DefaultMinFloorMultiplier,
                    HitSlowState.DefaultRetriggerGraceSec);

                Assert.That(slow.CurrentMultiplier, Is.GreaterThanOrEqualTo(HitSlowState.DefaultMinFloorMultiplier));
                Assert.That(slow.CurrentMultiplier, Is.LessThanOrEqualTo(1.0f));

                float stepped = slow.Step(0.03f);
                Assert.That(float.IsNaN(stepped), Is.False);
                Assert.That(stepped, Is.GreaterThanOrEqualTo(HitSlowState.DefaultMinFloorMultiplier));
            }

            // Advance past duration; player must recover to 1.0f cleanly
            for (int i = 0; i < 20; i++)
                slow.Step(0.02f);

            Assert.That(slow.CurrentMultiplier, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(slow.RemainingDuration, Is.EqualTo(0f));

            // Bad dt / reset checks
            slow.TriggerHit(0.72f, 0.20f, 0.68f, 0.35f);
            slow.Step(float.NaN);
            slow.Step(-0.5f);
            Assert.That(float.IsNaN(slow.CurrentMultiplier), Is.False);
            slow.Reset();
            Assert.That(slow.CurrentMultiplier, Is.EqualTo(1.0f));
        }

        [Test]
        public void ComputeImpulses_MapsAsymmetricHapticsWeightsWithinBounds()
        {
            Float3 origin = Float3.Zero;
            Float3 fwd = new Float3(0f, 0f, 1f);
            Float3 right = new Float3(1f, 0f, 0f);

            var leftHit = new PlayerDamageHitEvent(new Float3(-3f, 0f, 0f), 35f, 0f, 35f, 0.65f, false, true, 1u);
            DamageBearingResult leftBearing = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, leftHit.AttackerWorldPosition);
            DamagePunchImpulse leftImp = DamageFeedbackDomain.ComputeImpulses(in leftHit, in leftBearing);
            Assert.That(leftImp.LeftMotorWeight, Is.GreaterThan(leftImp.RightMotorWeight));
            Assert.That(leftImp.LeftMotorWeight, Is.EqualTo(0.85f).Within(0.01f));
            Assert.That(leftImp.RightMotorWeight, Is.EqualTo(0.20f).Within(0.01f));

            var rightHit = new PlayerDamageHitEvent(new Float3(3f, 0f, 0f), 35f, 0f, 35f, 0.65f, false, true, 2u);
            DamageBearingResult rightBearing = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, rightHit.AttackerWorldPosition);
            DamagePunchImpulse rightImp = DamageFeedbackDomain.ComputeImpulses(in rightHit, in rightBearing);
            Assert.That(rightImp.RightMotorWeight, Is.GreaterThan(rightImp.LeftMotorWeight));
            Assert.That(rightImp.RightMotorWeight, Is.EqualTo(0.85f).Within(0.01f));
            Assert.That(rightImp.LeftMotorWeight, Is.EqualTo(0.20f).Within(0.01f));

            var rearHeavyBreak = new PlayerDamageHitEvent(new Float3(0f, 0f, -3f), 80f, 25f, 55f, 0.25f, true, true, 3u);
            DamageBearingResult rearBearing = DamageFeedbackDomain.ComputeBearing(origin, fwd, right, rearHeavyBreak.AttackerWorldPosition);
            DamagePunchImpulse rearImp = DamageFeedbackDomain.ComputeImpulses(in rearHeavyBreak, in rearBearing);
            Assert.That(rearImp.LeftMotorWeight, Is.InRange(0f, 1f));
            Assert.That(rearImp.RightMotorWeight, Is.InRange(0f, 1f));
            Assert.That(rearImp.LeftMotorWeight, Is.GreaterThanOrEqualTo(0.85f));
            Assert.That(rearImp.RightMotorWeight, Is.GreaterThanOrEqualTo(0.75f));
            Assert.That(rearImp.HapticsDurationSec, Is.GreaterThanOrEqualTo(0.22f));
        }
    }
}
