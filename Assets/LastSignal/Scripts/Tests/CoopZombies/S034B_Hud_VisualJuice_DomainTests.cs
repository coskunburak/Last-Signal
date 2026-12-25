using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034B_Hud_VisualJuice_DomainTests
    {
        private HudVisualJuiceDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new HudVisualJuiceDomain();
        }

        [Test]
        public void LowHealthCurve_IsZeroAbove35Percent_AndActiveBelow15Percent()
        {
            HudShaderFeedbackState healthy = _domain.Step(0.016f, 1.0f, healthRatio01: 0.80f, bannerProgress01: 0f, reducedFlash: false);
            HudShaderFeedbackState critical = _domain.Step(0.016f, 1.0f, healthRatio01: 0.10f, bannerProgress01: 0f, reducedFlash: false);

            Assert.AreEqual(0f, healthy.LowHealthEdgeIntensity01);
            Assert.AreEqual(0f, healthy.LowHealthBlurFactor01);
            Assert.Greater(critical.LowHealthEdgeIntensity01, 0.35f);
            Assert.LessOrEqual(critical.LowHealthBlurFactor01, HudVisualJuiceDomain.MaxLowHealthBlurFactor);
        }

        [Test]
        public void LowHealthCurve_RampsLinearlyBetween35And15Percent()
        {
            HudShaderFeedbackState atThreshold = _domain.Step(0.016f, 0.5f, healthRatio01: 0.35f, bannerProgress01: 0f, reducedFlash: false);
            HudShaderFeedbackState atMidpoint = _domain.Step(0.016f, 0.5f, healthRatio01: 0.25f, bannerProgress01: 0f, reducedFlash: false);
            HudShaderFeedbackState nearCritical = _domain.Step(0.016f, 0.5f, healthRatio01: 0.16f, bannerProgress01: 0f, reducedFlash: false);

            Assert.AreEqual(0f, atThreshold.LowHealthEdgeIntensity01, 0.0001f);
            Assert.AreEqual(0.25f, atMidpoint.LowHealthEdgeIntensity01, 0.001f);
            Assert.Greater(nearCritical.LowHealthEdgeIntensity01, atMidpoint.LowHealthEdgeIntensity01);
            Assert.LessOrEqual(nearCritical.LowHealthEdgeIntensity01, HudVisualJuiceDomain.LowHealthMidPeak + 0.0001f);
        }

        [Test]
        public void LowHealthCurve_PulsesAtHeartbeatFrequencyBelow15Percent_WithinBounds()
        {
            float minSeen = float.MaxValue;
            float maxSeen = float.MinValue;

            for (int i = 0; i < 60; i++)
            {
                float t = i * 0.016f;
                HudShaderFeedbackState s = _domain.Step(0.016f, t, healthRatio01: 0.10f, bannerProgress01: 0f, reducedFlash: false);
                if (s.LowHealthEdgeIntensity01 < minSeen) minSeen = s.LowHealthEdgeIntensity01;
                if (s.LowHealthEdgeIntensity01 > maxSeen) maxSeen = s.LowHealthEdgeIntensity01;
                Assert.GreaterOrEqual(s.LowHealthEdgeIntensity01, HudVisualJuiceDomain.CriticalPulseMin - 0.001f);
                Assert.LessOrEqual(s.LowHealthEdgeIntensity01, HudVisualJuiceDomain.CriticalPulseMax + 0.001f);
                Assert.LessOrEqual(s.LowHealthBlurFactor01, HudVisualJuiceDomain.MaxLowHealthBlurFactor + 0.0001f);
            }

            Assert.Greater(maxSeen - minSeen, 0.25f);
        }

        [Test]
        public void LowHealthCurve_HealAbove35Percent_DecaysSmoothlyToZeroOver180ms()
        {
            HudShaderFeedbackState damaged = _domain.Step(0.016f, 0.2f, healthRatio01: 0.10f, bannerProgress01: 0f, reducedFlash: false);
            Assert.Greater(damaged.LowHealthEdgeIntensity01, 0.40f);

            HudShaderFeedbackState midDecay = _domain.Step(0.06f, 0.26f, healthRatio01: 0.80f, bannerProgress01: 0f, reducedFlash: false);
            Assert.Greater(midDecay.LowHealthEdgeIntensity01, 0f);
            Assert.Less(midDecay.LowHealthEdgeIntensity01, damaged.LowHealthEdgeIntensity01);

            HudShaderFeedbackState settled = _domain.Step(0.15f, 0.41f, healthRatio01: 0.80f, bannerProgress01: 0f, reducedFlash: false);
            Assert.AreEqual(0f, settled.LowHealthEdgeIntensity01, 0.0001f);
            Assert.AreEqual(0f, settled.LowHealthBlurFactor01, 0.0001f);
        }

        [Test]
        public void ReducedFlash_ClampsHeartbeatAmplitude_AndSuppressesRadioGlitch()
        {
            _domain.TriggerRadioGlitch(0.28f);

            float minEdge = float.MaxValue;
            float maxEdge = float.MinValue;
            for (int i = 0; i < 60; i++)
            {
                float t = i * 0.016f;
                HudShaderFeedbackState s = _domain.Step(0.016f, t, healthRatio01: 0.08f, bannerProgress01: 0f, reducedFlash: true);
                if (s.LowHealthEdgeIntensity01 < minEdge) minEdge = s.LowHealthEdgeIntensity01;
                if (s.LowHealthEdgeIntensity01 > maxEdge) maxEdge = s.LowHealthEdgeIntensity01;

                Assert.AreEqual(0f, s.RadioGlitchIntensity01, 0.0001f);
                Assert.LessOrEqual(s.LowHealthBlurFactor01, HudVisualJuiceDomain.ReducedFlashBlurCap + 0.0001f);
                Assert.GreaterOrEqual(s.LowHealthEdgeIntensity01, HudVisualJuiceDomain.ReducedFlashCriticalMin - 0.001f);
                Assert.LessOrEqual(s.LowHealthEdgeIntensity01, HudVisualJuiceDomain.ReducedFlashCriticalMax + 0.001f);
            }

            Assert.LessOrEqual(maxEdge - minEdge, 0.05f);
        }

        [Test]
        public void RadioGlitch_DecaysToZeroAfter280ms()
        {
            _domain.TriggerRadioGlitch(0.28f);

            HudShaderFeedbackState active = _domain.Step(0.05f, 0.05f, healthRatio01: 1.0f, bannerProgress01: 0f, reducedFlash: false);
            Assert.Greater(active.RadioGlitchIntensity01, 0.30f);

            HudShaderFeedbackState decayed = _domain.Step(0.25f, 0.30f, healthRatio01: 1.0f, bannerProgress01: 0f, reducedFlash: false);
            Assert.AreEqual(0f, decayed.RadioGlitchIntensity01, 0.0001f);
        }

        [Test]
        public void SpSparkThrottle_BlocksSpamWithin120ms()
        {
            Assert.IsTrue(_domain.TryConsumeSpSparkThrottle(1.00f));
            Assert.IsFalse(_domain.TryConsumeSpSparkThrottle(1.05f));
            Assert.IsTrue(_domain.TryConsumeSpSparkThrottle(1.15f));
        }

        [Test]
        public void BannerDissolve_MapsZeroToRevealed_AndOneToDissolved()
        {
            HudShaderFeedbackState revealed = _domain.Step(0.016f, 0.1f, healthRatio01: 1f, bannerProgress01: 0f, reducedFlash: false);
            HudShaderFeedbackState half = _domain.Step(0.016f, 0.1f, healthRatio01: 1f, bannerProgress01: 0.5f, reducedFlash: false);
            HudShaderFeedbackState dissolved = _domain.Step(0.016f, 0.1f, healthRatio01: 1f, bannerProgress01: 1f, reducedFlash: false);

            Assert.AreEqual(0f, revealed.BannerDissolve01, 0.0001f);
            Assert.AreEqual(0.5f, half.BannerDissolve01, 0.0001f);
            Assert.AreEqual(1f, dissolved.BannerDissolve01, 0.0001f);
        }
    }
}
