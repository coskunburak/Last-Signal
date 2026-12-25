using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032C_Locational_Reaction_DomainTests
    {
        private ZombieHitReactionDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new ZombieHitReactionDomain();
        }

        [Test]
        public void LeftArmHit_TwistsSpineRight_AndRightArmTwistsLeft()
        {
            var leftPlan = _domain.ComputeReaction(HitZoneKind.LeftArm, 0.25f, false, false, 1.0f);
            _domain.Reset();
            var rightPlan = _domain.ComputeReaction(HitZoneKind.RightArm, 0.25f, false, false, 1.0f);

            Assert.Greater(leftPlan.SpineYawDegrees, 0f);
            Assert.AreEqual(22f, leftPlan.SpineYawDegrees, 0.01f);
            Assert.AreEqual(-8f, leftPlan.SpinePitchDegrees, 0.01f);

            Assert.Less(rightPlan.SpineYawDegrees, 0f);
            Assert.AreEqual(-22f, rightPlan.SpineYawDegrees, 0.01f);
            Assert.AreEqual(-8f, rightPlan.SpinePitchDegrees, 0.01f);
        }

        [Test]
        public void LethalHeadshot_TriggersHeadPopAndSharpHeadSnap()
        {
            var plan = _domain.ComputeReaction(HitZoneKind.Head, 0.6f, isLethal: true, isHeavyOrBoss: false, simTime: 2.0f);

            Assert.IsTrue(plan.TriggerHeadPop);
            Assert.LessOrEqual(plan.HeadSnapPitchDegrees, -20f);
            Assert.AreEqual(-30f, plan.HeadSnapPitchDegrees, 0.01f);
            Assert.AreEqual(-10f, plan.SpinePitchDegrees, 0.01f);
        }

        [Test]
        public void NonLethalHeadshot_DoesNotTriggerHeadPop()
        {
            var plan = _domain.ComputeReaction(HitZoneKind.Head, 0.25f, isLethal: false, isHeavyOrBoss: false, simTime: 2.0f);

            Assert.IsFalse(plan.TriggerHeadPop);
            Assert.AreEqual(-30f, plan.HeadSnapPitchDegrees, 0.01f);
            Assert.AreEqual(ZombieHitReactionDomain.StandardMicroStaggerSeconds, plan.MicroStaggerSeconds, 0.001f);
        }

        [Test]
        public void MicroStagger_EnforcesAntiStunlockCooldown()
        {
            var first = _domain.ComputeReaction(HitZoneKind.Torso, 0.2f, false, false, 1.00f);
            var second = _domain.ComputeReaction(HitZoneKind.Torso, 0.2f, false, false, 1.15f);
            var third = _domain.ComputeReaction(HitZoneKind.Torso, 0.2f, false, false, 1.50f);

            Assert.Greater(first.MicroStaggerSeconds, 0f);
            Assert.AreEqual(ZombieHitReactionDomain.StandardSpeedMultiplier, first.MicroStaggerSpeedMul, 0.001f);
            Assert.AreEqual(0f, second.MicroStaggerSeconds, "Must not re-stagger inside 0.35s cooldown.");
            Assert.AreEqual(1.0f, second.MicroStaggerSpeedMul, 0.001f);
            Assert.Greater(third.MicroStaggerSeconds, 0f, "Must allow stagger again after cooldown expires.");
        }

        [Test]
        public void HeavyOrBoss_UsesReducedSlowMultiplier()
        {
            var heavy = _domain.ComputeReaction(HitZoneKind.Torso, 0.15f, isLethal: false, isHeavyOrBoss: true, simTime: 1.0f);

            Assert.AreEqual(ZombieHitReactionDomain.StandardMicroStaggerSeconds, heavy.MicroStaggerSeconds, 0.001f);
            Assert.AreEqual(ZombieHitReactionDomain.HeavyEnemySpeedMultiplier, heavy.MicroStaggerSpeedMul, 0.001f);
        }

        [Test]
        public void LegHits_CauseForwardStumble_AndLongerMicroStagger()
        {
            var leftLeg = _domain.ComputeReaction(HitZoneKind.LeftLeg, 0.2f, false, false, 1.0f);
            _domain.Reset();
            var rightLeg = _domain.ComputeReaction(HitZoneKind.RightLeg, 0.2f, false, false, 1.0f);

            Assert.IsTrue(leftLeg.TriggerLegStumble);
            Assert.IsTrue(rightLeg.TriggerLegStumble);
            Assert.AreEqual(14f, leftLeg.SpinePitchDegrees, 0.01f);
            Assert.AreEqual(14f, rightLeg.SpinePitchDegrees, 0.01f);
            Assert.AreEqual(ZombieHitReactionDomain.LegMicroStaggerSeconds, leftLeg.MicroStaggerSeconds, 0.001f);
            Assert.AreEqual(ZombieHitReactionDomain.LegMicroStaggerSeconds, rightLeg.MicroStaggerSeconds, 0.001f);
        }

        [Test]
        public void TorsoAndArmorVest_ScalePitchWithinClampBounds_AndBossNoduleReact()
        {
            var lightTorso = _domain.ComputeReaction(HitZoneKind.Torso, 0.05f, false, false, 1.0f);
            _domain.Reset();
            var heavyTorso = _domain.ComputeReaction(HitZoneKind.Torso, 0.90f, false, false, 1.0f);
            _domain.Reset();
            var vest = _domain.ComputeReaction(HitZoneKind.ArmorVest, 0.40f, false, true, 1.0f);
            _domain.Reset();
            var nodule = _domain.ComputeReaction(HitZoneKind.BossNodule, 0.40f, false, true, 1.0f);

            Assert.AreEqual(-18f * 0.50f, lightTorso.SpinePitchDegrees, 0.01f);
            Assert.AreEqual(-18f * 1.35f, heavyTorso.SpinePitchDegrees, 0.01f);
            Assert.AreEqual(-18f * 1.00f, vest.SpinePitchDegrees, 0.01f);
            Assert.AreEqual(-16f * 1.00f, nodule.SpinePitchDegrees, 0.01f);
            Assert.AreEqual(-18f, nodule.HeadSnapPitchDegrees, 0.01f);
        }

        [Test]
        public void NonFiniteInputs_AreSanitizedWithoutNaN()
        {
            var plan = _domain.ComputeReaction(HitZoneKind.Torso, float.NaN, false, false, float.PositiveInfinity);

            Assert.IsFalse(float.IsNaN(plan.SpinePitchDegrees));
            Assert.IsFalse(float.IsNaN(plan.FlinchDurationSeconds));
            Assert.IsFalse(float.IsNaN(plan.MicroStaggerSeconds));
            Assert.IsFalse(float.IsNaN(plan.MicroStaggerSpeedMul));
        }
    }
}
