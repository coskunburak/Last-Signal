using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class F3_S06_PropImpulse_DomainTests
    {
        [Test]
        public void ComputeEffectiveImpulseNs_RespectsMassVelocityCap_RicochetReduction_AndGuardsNaN()
        {
            float direct = BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(
                14.5f, 1.0f, propMassKg: 12f, propImpulseMultiplier: 1.0f, isRicochet: false);
            float ricochet = BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(
                14.5f, 1.0f, propMassKg: 12f, propImpulseMultiplier: 1.0f, isRicochet: true);

            Assert.That(direct, Is.EqualTo(14.5f).Within(0.001f));
            Assert.That(ricochet, Is.EqualTo(14.5f * BallisticPropImpulseDomain.RicochetImpulseFactor).Within(0.001f));

            // Light 1.5 kg cone capped at 1.5 * 12.0 = 18.0 N*s
            float lightConeCap = BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(
                25.0f, 1.0f, propMassKg: 1.5f, propImpulseMultiplier: 1.5f, isRicochet: false);
            Assert.That(lightConeCap, Is.EqualTo(18.0f).Within(0.001f));

            // Heavy prop still capped by MaxSingleImpactImpulseNs (28.0)
            float heavyCap = BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(
                60.0f, 1.0f, propMassKg: 50f, propImpulseMultiplier: 2.0f, isRicochet: false);
            Assert.That(heavyCap, Is.EqualTo(BallisticPropImpulseDomain.MaxSingleImpactImpulseNs).Within(0.001f));

            Assert.That(BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(float.NaN, 1f, 10f, 1f, false), Is.EqualTo(0f));
            Assert.That(BallisticPropImpulseDomain.ComputeEffectiveImpulseNs(10f, 1f, 0f, 1f, false), Is.EqualTo(0f));
        }

        [Test]
        public void EvaluateShouldForceSleep_SleepsAfterQuietWindow_AndResetsOnMotion()
        {
            float quiet = 0f;

            Assert.That(BallisticPropImpulseDomain.EvaluateShouldForceSleep(0.02f, 0.03f, ref quiet, 1.5f), Is.False);
            Assert.That(quiet, Is.EqualTo(1.5f).Within(0.001f));

            // Motion resets quiet accumulator
            Assert.That(BallisticPropImpulseDomain.EvaluateShouldForceSleep(0.85f, 0.02f, ref quiet, 0.1f), Is.False);
            Assert.That(quiet, Is.EqualTo(0f));

            // Accumulate past SleepSettleDurationSec (2.50s)
            Assert.That(BallisticPropImpulseDomain.EvaluateShouldForceSleep(0.03f, 0.04f, ref quiet, 1.5f), Is.False);
            Assert.That(BallisticPropImpulseDomain.EvaluateShouldForceSleep(0.03f, 0.04f, ref quiet, 1.1f), Is.True);
        }
    }
}
