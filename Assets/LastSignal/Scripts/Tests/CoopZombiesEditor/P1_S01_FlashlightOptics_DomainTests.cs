using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class P1_S01_FlashlightOptics_DomainTests
    {
        [Test]
        public void CookieResolution_Is512_AndOuterTwoPixelBorderIsStrictlyZero()
        {
            Texture2D cookie = CoopFlashlightCookieFactory.CreateTacticalCookie();
            try
            {
                Assert.IsNotNull(cookie);
                Assert.AreEqual(512, CoopFlashlightCookieFactory.CookieResolution);
                Assert.AreEqual(512, cookie.width);
                Assert.AreEqual(512, cookie.height);
                Assert.AreEqual(TextureWrapMode.Clamp, cookie.wrapMode);
                Assert.AreEqual(FilterMode.Bilinear, cookie.filterMode);

                Color32[] pixels = cookie.GetPixels32();
                Assert.AreEqual(512 * 512, pixels.Length);

                for (int y = 0; y < 512; y++)
                {
                    bool borderRow = y <= 1 || y >= 510;
                    int rowOffset = y * 512;
                    for (int x = 0; x < 512; x++)
                    {
                        if (!borderRow && x > 1 && x < 510)
                            continue;

                        Color32 p = pixels[rowOffset + x];
                        Assert.AreEqual(0, p.r, $"Border pixel ({x},{y}) red channel must be 0.");
                        Assert.AreEqual(0, p.g, $"Border pixel ({x},{y}) green channel must be 0.");
                        Assert.AreEqual(0, p.b, $"Border pixel ({x},{y}) blue channel must be 0.");
                        Assert.AreEqual(0, p.a, $"Border pixel ({x},{y}) alpha channel must be 0.");
                    }
                }
            }
            finally
            {
                CoopFlashlightCookieFactory.DestroyCookie(ref cookie);
            }
        }

        [Test]
        public void RadialOpticalProfile_DeliversHotSpot_Corona_Spill_AndZeroCutoff()
        {
            Assert.Greater(CoopFlashlightCookieFactory.EvaluateRadialIntensity(0f), 0.90f);
            Assert.Greater(
                CoopFlashlightCookieFactory.EvaluateRadialIntensity(0.34f),
                CoopFlashlightCookieFactory.EvaluateRadialIntensity(0.50f));
            Assert.Greater(CoopFlashlightCookieFactory.EvaluateRadialIntensity(0.70f), 0.05f);
            Assert.AreEqual(0f, CoopFlashlightCookieFactory.EvaluateRadialIntensity(0.96f), 0.0001f);
            Assert.AreEqual(0f, CoopFlashlightCookieFactory.EvaluateRadialIntensity(float.NaN), 0.0001f);
            Assert.AreEqual(0f, CoopFlashlightCookieFactory.EvaluateRadialIntensity(float.PositiveInfinity), 0.0001f);
        }

        [Test]
        public void AngularLensModulation_IsDeterministic_Subtle_AndNeutralAtCenterAndEdge()
        {
            Assert.AreEqual(1f, CoopFlashlightCookieFactory.EvaluateAngularLensModulation(0.05f, 1.2f), 0.0001f);
            Assert.AreEqual(1f, CoopFlashlightCookieFactory.EvaluateAngularLensModulation(0.95f, 1.2f), 0.0001f);
            Assert.AreEqual(1f, CoopFlashlightCookieFactory.EvaluateAngularLensModulation(float.NaN, 1.2f), 0.0001f);
            Assert.AreEqual(1f, CoopFlashlightCookieFactory.EvaluateAngularLensModulation(0.50f, float.PositiveInfinity), 0.0001f);

            float[] sampleRadii = { 0.35f, 0.55f, 0.72f };
            float[] sampleAngles = { -2.4f, -0.7f, 0.0f, 1.15f, 2.85f };

            for (int rIdx = 0; rIdx < sampleRadii.Length; rIdx++)
            {
                float radius = sampleRadii[rIdx];
                for (int aIdx = 0; aIdx < sampleAngles.Length; aIdx++)
                {
                    float angle = sampleAngles[aIdx];
                    float first = CoopFlashlightCookieFactory.EvaluateAngularLensModulation(radius, angle);
                    float second = CoopFlashlightCookieFactory.EvaluateAngularLensModulation(radius, angle);

                    Assert.AreEqual(first, second, 0.000001f);
                    Assert.That(first, Is.InRange(0.95f, 1.05f));
                }
            }
        }
    }
}
