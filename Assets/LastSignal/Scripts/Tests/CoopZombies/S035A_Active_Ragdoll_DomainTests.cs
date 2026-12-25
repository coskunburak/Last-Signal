using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S035A_Active_Ragdoll_DomainTests
    {
        private ActiveRagdollReactionDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new ActiveRagdollReactionDomain();
        }

        [Test]
        public void EvaluateHit_CaliberImpulseScaling_AndHardClamp42()
        {
            RagdollImpulseCommand pistol = _domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.PistolSmg, false, 0, 1f, 5f);
            RagdollImpulseCommand rifle = _domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.Rifle, false, 0, 1f, 5f);
            RagdollImpulseCommand shotgun = _domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.Shotgun, false, 0, 1f, 5f);
            RagdollImpulseCommand explosiveHeadLethal = _domain.EvaluateHit(RagdollHitZone.Head, RagdollCaliberClass.Explosive, true, 0, 1f, 5f);

            Assert.IsTrue(pistol.Accepted);
            Assert.IsTrue(rifle.Accepted);
            Assert.IsTrue(shotgun.Accepted);
            Assert.IsTrue(explosiveHeadLethal.Accepted);

            Assert.Less(pistol.ImpulseNewtonSeconds, rifle.ImpulseNewtonSeconds);
            Assert.Less(rifle.ImpulseNewtonSeconds, shotgun.ImpulseNewtonSeconds);
            Assert.LessOrEqual(explosiveHeadLethal.ImpulseNewtonSeconds, ActiveRagdollReactionDomain.MaxImpulseClamp);
            Assert.AreEqual(42f, explosiveHeadLethal.ImpulseNewtonSeconds, 0.001f);
        }

        [Test]
        public void EvaluateHit_EnforcesMaxConcurrentCapOf8_ForNonLethalHits()
        {
            RagdollImpulseCommand slot7 = _domain.EvaluateHit(RagdollHitZone.LeftArm, RagdollCaliberClass.Rifle, false, 7, 1f, 8f);
            RagdollImpulseCommand slot8Blocked = _domain.EvaluateHit(RagdollHitZone.LeftArm, RagdollCaliberClass.Rifle, false, 8, 1f, 8f);

            Assert.IsTrue(slot7.Accepted);
            Assert.IsFalse(slot8Blocked.Accepted);
        }

        [Test]
        public void EvaluateHit_LethalWithin18m_StealsSlot_WhenAtCap()
        {
            RagdollImpulseCommand lethalNear = _domain.EvaluateHit(
                RagdollHitZone.Head,
                RagdollCaliberClass.Shotgun,
                isLethal: true,
                currentActiveRagdollCount: ActiveRagdollReactionDomain.MaxConcurrentActiveRagdolls,
                timeSinceLastAgentHit: 0.01f,
                distanceToPlayerMeters: 18f);

            RagdollImpulseCommand lethalFar = _domain.EvaluateHit(
                RagdollHitZone.Head,
                RagdollCaliberClass.Shotgun,
                isLethal: true,
                currentActiveRagdollCount: ActiveRagdollReactionDomain.MaxConcurrentActiveRagdolls,
                timeSinceLastAgentHit: 1f,
                distanceToPlayerMeters: 18.5f);

            Assert.IsTrue(lethalNear.Accepted);
            Assert.IsTrue(lethalNear.FullRagdollLethal);
            Assert.AreEqual(1f, lethalNear.BlendAlpha, 0.0001f);
            Assert.IsTrue(_domain.RequiresSlotSteal(true, 8, 18f));
            Assert.IsFalse(lethalFar.Accepted);
        }

        [Test]
        public void EvaluateHit_Enforces28mDistanceLodCutoff()
        {
            RagdollImpulseCommand atCutoff = _domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.Rifle, false, 0, 1f, 28f);
            RagdollImpulseCommand beyondCutoff = _domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.Rifle, true, 0, 1f, 28.01f);

            Assert.IsTrue(atCutoff.Accepted);
            Assert.IsFalse(beyondCutoff.Accepted);
        }

        [Test]
        public void EvaluateHit_PerAgentThrottle_BlocksRapidNonLethal_AllowsLethal()
        {
            RagdollImpulseCommand throttled = _domain.EvaluateHit(RagdollHitZone.RightArm, RagdollCaliberClass.PistolSmg, false, 0, 0.04f, 6f);
            RagdollImpulseCommand allowedAfterInterval = _domain.EvaluateHit(RagdollHitZone.RightArm, RagdollCaliberClass.PistolSmg, false, 0, 0.08f, 6f);
            RagdollImpulseCommand lethalBypassesThrottle = _domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.PistolSmg, true, 0, 0.01f, 6f);

            Assert.IsFalse(throttled.Accepted);
            Assert.IsTrue(allowedAfterInterval.Accepted);
            Assert.IsTrue(lethalBypassesThrottle.Accepted);
        }

        [Test]
        public void EvaluateHit_BlendAlphaAndRecoveryWindow_WithinNormativeBounds()
        {
            for (int c = 0; c <= (int)RagdollCaliberClass.Explosive; c++)
            {
                for (int z = 0; z <= (int)RagdollHitZone.Legs; z++)
                {
                    RagdollImpulseCommand cmd = _domain.EvaluateHit(
                        (RagdollHitZone)z,
                        (RagdollCaliberClass)c,
                        isLethal: false,
                        currentActiveRagdollCount: 0,
                        timeSinceLastAgentHit: 1f,
                        distanceToPlayerMeters: 4f);

                    Assert.IsTrue(cmd.Accepted);
                    Assert.GreaterOrEqual(cmd.BlendAlpha, ActiveRagdollReactionDomain.MinPartialBlendAlpha);
                    Assert.LessOrEqual(cmd.BlendAlpha, ActiveRagdollReactionDomain.MaxPartialBlendAlpha);
                    Assert.GreaterOrEqual(cmd.RecoverySeconds, ActiveRagdollReactionDomain.MinRecoverySeconds);
                    Assert.LessOrEqual(cmd.RecoverySeconds, ActiveRagdollReactionDomain.MaxRecoverySeconds);
                    Assert.IsFalse(cmd.FullRagdollLethal);
                }
            }
        }

        [Test]
        public void ShouldSleepLethalRagdoll_TriggersAt3Point5Seconds()
        {
            Assert.IsFalse(ActiveRagdollReactionDomain.ShouldSleepLethalRagdoll(3.49f));
            Assert.IsTrue(ActiveRagdollReactionDomain.ShouldSleepLethalRagdoll(3.5f));
            Assert.IsTrue(ActiveRagdollReactionDomain.ShouldSleepLethalRagdoll(5.0f));
        }

        [Test]
        public void EvaluateHit_NaNOrInfinityDistance_SafelyRejected()
        {
            Assert.IsFalse(_domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.Rifle, false, 0, 1f, float.NaN).Accepted);
            Assert.IsFalse(_domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.Rifle, false, 0, 1f, float.PositiveInfinity).Accepted);
            Assert.IsFalse(_domain.EvaluateHit(RagdollHitZone.Chest, RagdollCaliberClass.Rifle, false, 0, -0.1f, 5f).Accepted);
        }
    }
}
