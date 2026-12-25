using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class CrosshairProjectionDomainTests
    {
        [Test]
        public void ExtremeViewportOffsets_SoftKneeTanhClampNeverExceedsMaxRadius()
        {
            CrosshairProjectionConfig cfg = CrosshairProjectionConfig.CreateDefault();
            float[] extremeInputs = { -1000f, -10f, -1.5f, 0.0f, 0.5f, 1.0f, 2.5f, 10.0f, 1000f };

            for (int i = 0; i < extremeInputs.Length; i++)
            {
                for (int j = 0; j < extremeInputs.Length; j++)
                {
                    CrosshairProjectionResult res = CrosshairProjectionDomain.Evaluate(
                        in cfg,
                        extremeInputs[i],
                        extremeInputs[j],
                        adsAlpha: 0f,
                        staticCenterMode: false,
                        normalizedMoveSpeed: 0f,
                        isGrounded: true,
                        recoilSpreadPixels: 0f);

                    double radius = Math.Sqrt(
                        (double)res.NormalizedOffsetX * res.NormalizedOffsetX +
                        (double)res.NormalizedOffsetY * res.NormalizedOffsetY);

                    Assert.That(radius, Is.LessThanOrEqualTo(cfg.MaxDeadzoneRadiusNorm + 1e-6f));
                }
            }
        }

        [Test]
        public void AdsFullConvergence_ForcesZeroOffsetAndZeroAlpha()
        {
            CrosshairProjectionConfig cfg = CrosshairProjectionConfig.CreateDefault();
            CrosshairProjectionResult res = CrosshairProjectionDomain.Evaluate(
                in cfg,
                rawViewportX: 0.75f,
                rawViewportY: 0.30f,
                adsAlpha: 1.0f,
                staticCenterMode: false,
                normalizedMoveSpeed: 1.0f,
                isGrounded: true,
                recoilSpreadPixels: 0f);

            Assert.That(res.NormalizedOffsetX, Is.EqualTo(0f));
            Assert.That(res.NormalizedOffsetY, Is.EqualTo(0f));
            Assert.That(res.CrosshairAlpha, Is.EqualTo(0f));
        }

        [Test]
        public void StaticCenterMode_ForcesZeroOffsetWhilePreservingDynamicSpread()
        {
            CrosshairProjectionConfig cfg = CrosshairProjectionConfig.CreateDefault();
            CrosshairProjectionResult res = CrosshairProjectionDomain.Evaluate(
                in cfg,
                rawViewportX: 0.85f,
                rawViewportY: 0.25f,
                adsAlpha: 0f,
                staticCenterMode: true,
                normalizedMoveSpeed: 1.0f,
                isGrounded: false,
                recoilSpreadPixels: 10f);

            Assert.That(res.NormalizedOffsetX, Is.EqualTo(0f));
            Assert.That(res.NormalizedOffsetY, Is.EqualTo(0f));
            Assert.That(res.CrosshairAlpha, Is.EqualTo(1f));
            Assert.That(res.DynamicSpreadPixels, Is.EqualTo(8f + 14f + 22f + 10f).Within(1e-4f));
        }

        [Test]
        public void InvalidInputs_NeverProduceNaNOrInfinity()
        {
            CrosshairProjectionConfig cfg = CrosshairProjectionConfig.CreateDefault();
            CrosshairProjectionResult res = CrosshairProjectionDomain.Evaluate(
                in cfg,
                rawViewportX: float.NaN,
                rawViewportY: float.PositiveInfinity,
                adsAlpha: float.NegativeInfinity,
                staticCenterMode: false,
                normalizedMoveSpeed: float.NaN,
                isGrounded: false,
                recoilSpreadPixels: float.PositiveInfinity);

            Assert.That(float.IsNaN(res.NormalizedOffsetX) || float.IsInfinity(res.NormalizedOffsetX), Is.False);
            Assert.That(float.IsNaN(res.NormalizedOffsetY) || float.IsInfinity(res.NormalizedOffsetY), Is.False);
            Assert.That(float.IsNaN(res.DynamicSpreadPixels) || float.IsInfinity(res.DynamicSpreadPixels), Is.False);
            Assert.That(float.IsNaN(res.CrosshairAlpha) || float.IsInfinity(res.CrosshairAlpha), Is.False);
        }
    }
}
