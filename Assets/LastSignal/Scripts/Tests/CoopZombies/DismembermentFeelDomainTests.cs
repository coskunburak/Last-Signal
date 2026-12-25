using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class DismembermentFeelDomainTests
    {
        [Test]
        public void EvaluatePlan_FatalHeadshot_ReturnsHeadPopWith5GibsAnd25MsHitstop()
        {
            DismembermentPlan headPop = DismembermentFeelCalculator.EvaluatePlan(
                ZombieHitZone.Head,
                isFatal: true,
                isLimbSever: false,
                distanceToLocalCameraMeters: 2.0f,
                reducedGore: false);

            Assert.That(headPop.Mode, Is.EqualTo(DismembermentMode.HeadPopExplosion));
            Assert.That(headPop.GibCount, Is.EqualTo(5));
            Assert.That(headPop.MicroHitstopSec, Is.EqualTo(0.025f).Within(0.0001f));
            Assert.That(headPop.LensDropletCount, Is.EqualTo(2));
            Assert.That(headPop.LensBloodIntensity, Is.GreaterThan(0.25f));

            DismembermentPlan limb = DismembermentFeelCalculator.EvaluatePlan(
                ZombieHitZone.LeftArm,
                isFatal: false,
                isLimbSever: true,
                distanceToLocalCameraMeters: 1.5f,
                reducedGore: false);

            Assert.That(limb.Mode, Is.EqualTo(DismembermentMode.LimbSever));
            Assert.That(limb.GibCount, Is.EqualTo(3));
            Assert.That(limb.MicroHitstopSec, Is.EqualTo(0f));
            Assert.That(limb.LensDropletCount, Is.EqualTo(0));
        }

        [Test]
        public void EvaluatePlan_LensBloodAndReducedGore_RespectDistanceAndAccessibility()
        {
            DismembermentPlan close = DismembermentFeelCalculator.EvaluatePlan(
                ZombieHitZone.Head, isFatal: true, isLimbSever: false, 1.5f, reducedGore: false);
            Assert.That(close.LensDropletCount, Is.EqualTo(3));

            DismembermentPlan farAway = DismembermentFeelCalculator.EvaluatePlan(
                ZombieHitZone.Head, isFatal: true, isLimbSever: false, 5.0f, reducedGore: false);
            Assert.That(farAway.LensDropletCount, Is.EqualTo(0));
            Assert.That(farAway.LensBloodIntensity, Is.EqualTo(0f));

            DismembermentPlan reduced = DismembermentFeelCalculator.EvaluatePlan(
                ZombieHitZone.Head, isFatal: true, isLimbSever: false, 1.5f, reducedGore: true);
            Assert.That(reduced.Mode, Is.EqualTo(DismembermentMode.HeadPopExplosion));
            Assert.That(reduced.GibCount, Is.EqualTo(0));
            Assert.That(reduced.LensDropletCount, Is.EqualTo(0));
            Assert.That(reduced.MicroHitstopSec, Is.EqualTo(0.025f).Within(0.0001f));
        }

        [Test]
        public void ComputeGibImpulse_StaysWithinForward28DegCone_AndM870ExceedsM9Speed()
        {
            Float3 bulletFwd = new Float3(0.3f, 0.05f, 0.95f);
            float mag = bulletFwd.Magnitude;
            Float3 unitFwd = bulletFwd * (1f / mag);

            float m870Speed = DismembermentFeelCalculator.GetWeaponBaseEjectionSpeed("wpn_m870_pump");
            float m9Speed = DismembermentFeelCalculator.GetWeaponBaseEjectionSpeed("wpn_m9_9mm");
            Assert.That(m870Speed, Is.GreaterThan(m9Speed));

            float m870TotalSpeed = 0f;
            float m9TotalSpeed = 0f;
            for (int i = 0; i < 5; i++)
            {
                GibLaunchImpulse g870 = DismembermentFeelCalculator.ComputeGibImpulse(unitFwd, m870Speed, i, 0x123456u);
                GibLaunchImpulse g9 = DismembermentFeelCalculator.ComputeGibImpulse(unitFwd, m9Speed, i, 0x123456u);

                Assert.That(g870.LinearVelocity.IsFinite, Is.True);
                Assert.That(g870.AngularVelocityDeg.IsFinite, Is.True);
                Assert.That(g870.LinearVelocity.Magnitude, Is.GreaterThan(0.5f));

                float invSpeed = 1f / g870.LinearVelocity.Magnitude;
                float dot = g870.LinearVelocity.X * invSpeed * unitFwd.X
                          + g870.LinearVelocity.Y * invSpeed * unitFwd.Y
                          + g870.LinearVelocity.Z * invSpeed * unitFwd.Z;
                Assert.That(dot, Is.GreaterThanOrEqualTo(DismembermentFeelCalculator.CosConeHalfAngle - 0.001f),
                    $"Gib {i} exceeded forward 28 deg cone (dot={dot}).");

                m870TotalSpeed += g870.LinearVelocity.Magnitude;
                m9TotalSpeed += g9.LinearVelocity.Magnitude;
            }

            Assert.That(m870TotalSpeed, Is.GreaterThan(m9TotalSpeed));
        }

        [Test]
        public void AdvanceRingIndex_Wraps24SlotFifoCleanly_AndClampDtGuardsNaN()
        {
            Assert.That(DismembermentFeelCalculator.AdvanceRingIndex(22, 24), Is.EqualTo(23));
            Assert.That(DismembermentFeelCalculator.AdvanceRingIndex(23, 24), Is.EqualTo(0));
            Assert.That(DismembermentFeelCalculator.ClampDt(float.NaN), Is.EqualTo(0f));
            Assert.That(DismembermentFeelCalculator.ClampDt(1.0f), Is.EqualTo(0.05f));
        }
    }
}
