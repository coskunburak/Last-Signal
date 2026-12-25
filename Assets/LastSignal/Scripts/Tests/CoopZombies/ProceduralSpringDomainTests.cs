using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class ProceduralSpringDomainTests
    {
        [Test]
        public void SpringDamperFloat_ConvergesToTarget_WithinTolerance()
        {
            var spring = new SpringDamperFloat();
            spring.Reset(0f);

            for (int i = 0; i < 180; i++)
                spring.Step(1f, 12f, 0.85f, 1f / 60f);

            Assert.That(spring.Value, Is.EqualTo(1f).Within(0.0001f));
            Assert.That(Math.Abs(spring.Velocity), Is.LessThan(0.001f));
        }

        [Test]
        public void SpringDamperFloat_CriticallyDamped_DoesNotOvershootTarget()
        {
            var spring = new SpringDamperFloat();
            spring.Reset(0f);

            float maxValue = float.MinValue;
            for (int i = 0; i < 120; i++)
            {
                float v = spring.Step(1f, 10f, 1.0f, 1f / 60f);
                if (v > maxValue)
                    maxValue = v;
            }

            Assert.That(maxValue, Is.LessThanOrEqualTo(1.0001f));
            Assert.That(spring.Value, Is.EqualTo(1f).Within(0.0001f));
        }

        [Test]
        public void SpringDamperFloat_UnderDamped_ProducesBoundedOvershootAndSettles()
        {
            var spring = new SpringDamperFloat();
            spring.Reset(0f);

            float maxValue = float.MinValue;
            for (int i = 0; i < 240; i++)
            {
                float v = spring.Step(1f, 10f, 0.45f, 1f / 60f);
                if (v > maxValue)
                    maxValue = v;
            }

            Assert.That(maxValue, Is.GreaterThan(1.05f));
            Assert.That(maxValue, Is.LessThan(1.35f));
            Assert.That(spring.Value, Is.EqualTo(1f).Within(0.001f));
        }

        [Test]
        public void SpringDamperFloat_ImpulseAndFrameHitchDtClamp_NeverProducesNaNOrInfinity()
        {
            var spring = new SpringDamperFloat();
            spring.Reset(0f);
            spring.Impulse(float.NaN);
            spring.Impulse(float.PositiveInfinity);
            spring.Impulse(-25f);

            // Simulate severe frame hitches & invalid dt
            float[] badDts = { -1f, 0f, 0.5f, 5f, float.NaN, float.PositiveInfinity, 0.016f };
            for (int i = 0; i < badDts.Length; i++)
            {
                float val = spring.Step(0f, 18f, 0.65f, badDts[i]);
                Assert.That(float.IsNaN(val), Is.False);
                Assert.That(float.IsInfinity(val), Is.False);
                Assert.That(float.IsNaN(spring.Velocity), Is.False);
                Assert.That(float.IsInfinity(spring.Velocity), Is.False);
            }
        }

        [Test]
        public void SpringDamperFloat_IsDeterministicAcrossRepeatedRuns_AndStableAcross30To240Fps()
        {
            // Analytical solver must match at identical elapsed time t = 0.25s regardless of step rate (30 vs 240 FPS)
            var s30 = new SpringDamperFloat();
            var s240 = new SpringDamperFloat();
            var s240Repeat = new SpringDamperFloat();

            s30.Impulse(12f);
            s240.Impulse(12f);
            s240Repeat.Impulse(12f);

            for (int i = 0; i < 8; i++) // 8 * (1/30) = 0.2667s
                s30.Step(1f, 8f, 0.7f, 1f / 30f);

            for (int i = 0; i < 64; i++) // 64 * (1/240) = 0.2667s
            {
                s240.Step(1f, 8f, 0.7f, 1f / 240f);
                s240Repeat.Step(1f, 8f, 0.7f, 1f / 240f);
            }

            Assert.That(s240.Value, Is.EqualTo(s240Repeat.Value));
            Assert.That(s30.Value, Is.EqualTo(s240.Value).Within(0.0005f));
            Assert.That(s30.Velocity, Is.EqualTo(s240.Velocity).Within(0.002f));
        }

        [Test]
        public void SpringDamper3D_ImpulseStepAndReset_ConvergesDeterministicallyAcrossAllAxes()
        {
            var spring = new SpringDamper3D();
            spring.Impulse(new Float3(2f, -3f, 5f));

            Float3 target = new Float3(0.15f, -0.10f, 0.35f);
            for (int i = 0; i < 200; i++)
                spring.Step(target, 14f, 0.75f, 1f / 60f);

            Assert.That(spring.Value.X, Is.EqualTo(target.X).Within(0.0001f));
            Assert.That(spring.Value.Y, Is.EqualTo(target.Y).Within(0.0001f));
            Assert.That(spring.Value.Z, Is.EqualTo(target.Z).Within(0.0001f));

            spring.Reset(new Float3(1f, 2f, 3f));
            Assert.That(spring.Value, Is.EqualTo(new Float3(1f, 2f, 3f)));
            Assert.That(spring.Velocity, Is.EqualTo(Float3.Zero));
        }
    }
}
