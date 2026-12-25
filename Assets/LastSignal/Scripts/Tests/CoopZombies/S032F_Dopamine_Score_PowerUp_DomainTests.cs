using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032F_Dopamine_Score_PowerUp_DomainTests
    {
        private ScoreStreamFeedbackDomain _score;

        [SetUp]
        public void SetUp()
        {
            _score = new ScoreStreamFeedbackDomain();
            _score.SyncImmediate(500);
        }

        [Test]
        public void RollingCounter_ConvergesSmoothlyWithin035sAndThrottlesTickAudio()
        {
            _score.SetAuthoritativeSp(1500);

            int tickCount = 0;
            float simTime = 1.0f;
            int convergedAtStep = -1;
            for (int i = 0; i < 30; i++)
            {
                simTime += 0.016f;
                if (_score.Step(0.016f, simTime))
                    tickCount++;
                if (convergedAtStep < 0 && _score.DisplayedSp == 1500)
                    convergedAtStep = i;
            }

            Assert.AreEqual(1500, _score.DisplayedSp, "Rolling counter must converge to authoritative SP within 0.5s.");
            Assert.GreaterOrEqual(convergedAtStep, 0);
            Assert.LessOrEqual(convergedAtStep * 0.016f, 0.35f, "Rolling counter must settle within <= 0.35s.");
            Assert.Greater(tickCount, 2);
            Assert.LessOrEqual(tickCount, 10, "55ms audio throttle must prevent buzz-spam.");
        }

        [Test]
        public void RollingCounter_SpendingSp_NeverTriggersEarnTickAudio()
        {
            _score.SyncImmediate(2000);
            _score.SetAuthoritativeSp(500);

            int tickCount = 0;
            float simTime = 2.0f;
            for (int i = 0; i < 30; i++)
            {
                simTime += 0.016f;
                if (_score.Step(0.016f, simTime))
                    tickCount++;
            }

            Assert.AreEqual(500, _score.DisplayedSp);
            Assert.AreEqual(0, tickCount, "Spending SP must never play earn register-tick audio.");
        }

        [Test]
        public void PowerUpFeedbackDomain_DefinesSafeEdgeAlphaForAllFiveTypes_AndReducedFlashClamp()
        {
            var types = new[]
            {
                PowerUpType.MaxAmmo,
                PowerUpType.InstaDismember,
                PowerUpType.DoubleSignal,
                PowerUpType.PowerSurge,
                PowerUpType.Carpenter
            };

            foreach (PowerUpType t in types)
            {
                PowerUpVisualSpec spec = PowerUpFeedbackDomain.GetSpec(t);
                Assert.IsNotEmpty(spec.BannerTitle);
                Assert.LessOrEqual(spec.FlashMaxAlpha, 0.32f, $"Flash alpha for {t} must not blind crosshair.");
                Assert.LessOrEqual(PowerUpFeedbackDomain.GetEffectiveFlashAlpha(in spec, reducedFlash: true), 0.10f);
            }
        }

        [Test]
        public void PowerUpFeedbackDomain_LowTimeBlinkAlpha_PulsesUnder5Seconds_AndSolidAbove5Seconds()
        {
            Assert.AreEqual(1.0f, PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(12.0f, 1.25f), 0.0001f);

            float minAlpha = float.MaxValue;
            float maxAlpha = float.MinValue;
            for (int i = 0; i < 40; i++)
            {
                float a = PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(2.0f, i * 0.0125f, reducedFlash: false);
                if (a < minAlpha) minAlpha = a;
                if (a > maxAlpha) maxAlpha = a;
            }

            Assert.Less(minAlpha, 0.50f);
            Assert.Greater(maxAlpha, 0.90f);

            float reducedMin = float.MaxValue;
            for (int i = 0; i < 60; i++)
            {
                float a = PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(2.0f, i * 0.015f, reducedFlash: true);
                if (a < reducedMin) reducedMin = a;
            }
            Assert.GreaterOrEqual(reducedMin, 0.549f);
        }

        [Test]
        public void FloatingSpToastBuffer_PrioritizesKillToastsOverHitToasts_AndStaggersHorizontally()
        {
            var buffer = new FloatingSpToastBuffer(capacity: 4);
            buffer.Push(10, HitFeedbackTier.Body, ScoreEventKind.BulletHit);
            buffer.Push(115, HitFeedbackTier.CriticalHead, ScoreEventKind.HeadshotKill);
            buffer.Push(10, HitFeedbackTier.Body, ScoreEventKind.BulletHit);
            buffer.Push(10, HitFeedbackTier.Body, ScoreEventKind.BulletHit);
            buffer.Push(10, HitFeedbackTier.Body, ScoreEventKind.BulletHit);

            bool foundHeadshot = false;
            bool hasNegativeX = false;
            bool hasPositiveX = false;
            for (int i = 0; i < buffer.Capacity; i++)
            {
                FloatingSpToastEntry entry = buffer.GetEntry(i);
                if (entry.Active && entry.EventKind == ScoreEventKind.HeadshotKill && entry.SpDelta == 115)
                    foundHeadshot = true;
                if (entry.HorizontalJitterPx < 0f) hasNegativeX = true;
                if (entry.HorizontalJitterPx > 0f) hasPositiveX = true;
            }

            Assert.IsTrue(foundHeadshot, "Kill toast should survive FIFO recycle ahead of BulletHit +10 toasts.");
            Assert.IsTrue(hasNegativeX && hasPositiveX, "Toast stream must stagger horizontally.");
        }
    }
}
