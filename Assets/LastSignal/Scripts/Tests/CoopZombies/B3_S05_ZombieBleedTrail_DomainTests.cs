using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class B3_S05_ZombieBleedTrail_DomainTests
    {
        [Test]
        public void IsEligibleToBleed_IgnoresHealthyDeadAndReducedGore_TriggersOnWoundedDismemberedOrCrawler()
        {
            Assert.IsFalse(ZombieBleedTrailDomain.IsEligibleToBleed(1.0f, isDead: false, isCrawler: false, dismemberMask: 0, reducedGore: false));
            Assert.IsFalse(ZombieBleedTrailDomain.IsEligibleToBleed(0.61f, isDead: false, isCrawler: false, dismemberMask: 0, reducedGore: false));
            Assert.IsFalse(ZombieBleedTrailDomain.IsEligibleToBleed(0.40f, isDead: true, isCrawler: false, dismemberMask: 0, reducedGore: false));
            Assert.IsFalse(ZombieBleedTrailDomain.IsEligibleToBleed(0.40f, isDead: false, isCrawler: true, dismemberMask: 1, reducedGore: true));

            Assert.IsTrue(ZombieBleedTrailDomain.IsEligibleToBleed(0.60f, isDead: false, isCrawler: false, dismemberMask: 0, reducedGore: false));
            Assert.IsTrue(ZombieBleedTrailDomain.IsEligibleToBleed(0.20f, isDead: false, isCrawler: false, dismemberMask: 0, reducedGore: false));
            Assert.IsTrue(ZombieBleedTrailDomain.IsEligibleToBleed(0.95f, isDead: false, isCrawler: false, dismemberMask: 2, reducedGore: false));
            Assert.IsTrue(ZombieBleedTrailDomain.IsEligibleToBleed(0.80f, isDead: false, isCrawler: true, dismemberMask: 0, reducedGore: false));
        }

        [Test]
        public void Step_EmitsAt065mForWounded_045mForCritical_And035mForCrawler()
        {
            var state = new ZombieBleedTrailState();

            // Wounded (0.50 HP): 0.65m spacing
            BleedTrailStepDecision d1 = state.Step(0.35f, 0.20f, 0.50f, false, false, 0, false);
            Assert.IsFalse(d1.ShouldEmit);
            BleedTrailStepDecision d2 = state.Step(0.32f, 0.20f, 0.50f, false, false, 0, false);
            Assert.IsTrue(d2.ShouldEmit);
            Assert.IsFalse(d2.IsCrawlerDrag);

            // Critical (0.20 HP): 0.45m spacing
            state.Reset();
            BleedTrailStepDecision c1 = state.Step(0.30f, 0.20f, 0.20f, false, false, 0, false);
            Assert.IsFalse(c1.ShouldEmit);
            BleedTrailStepDecision c2 = state.Step(0.16f, 0.20f, 0.20f, false, false, 0, false);
            Assert.IsTrue(c2.ShouldEmit);
            Assert.IsFalse(c2.IsCrawlerDrag);

            // Crawler: 0.35m spacing
            state.Reset();
            BleedTrailStepDecision k1 = state.Step(0.20f, 0.20f, 0.40f, false, true, 0, false);
            Assert.IsFalse(k1.ShouldEmit);
            BleedTrailStepDecision k2 = state.Step(0.16f, 0.20f, 0.40f, false, true, 0, false);
            Assert.IsTrue(k2.ShouldEmit);
            Assert.IsTrue(k2.IsCrawlerDrag);
            Assert.AreEqual(0.90f, k2.Severity01, 1e-4f);
        }

        [Test]
        public void Step_IgnoresTeleportJumpsAbove250m_AndGuardsNaN()
        {
            var state = new ZombieBleedTrailState();

            BleedTrailStepDecision nanStep = state.Step(float.NaN, 0.2f, 0.4f, false, false, 0, false);
            Assert.IsFalse(nanStep.ShouldEmit);

            // Accumulate 0.40m, then teleport 15m -> resets accumulator and does NOT emit
            Assert.IsFalse(state.Step(0.40f, 0.2f, 0.4f, false, false, 0, false).ShouldEmit);
            BleedTrailStepDecision teleport = state.Step(15.0f, 0.2f, 0.4f, false, true, 0, false);
            Assert.IsFalse(teleport.ShouldEmit);
            Assert.AreEqual(0f, state.AccumulatedDistanceMeters);
        }
    }
}
