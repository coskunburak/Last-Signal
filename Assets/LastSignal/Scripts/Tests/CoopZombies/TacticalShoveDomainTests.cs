using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class TacticalShoveDomainTests
    {
        [Test]
        public void EvaluateTarget_ConeGeometry_AcceptsInside245mAnd42Deg_RejectsWideOrOutOfRange()
        {
            var playerPos = new Float3(0f, 0f, 0f);
            var playerFwd = new Float3(0f, 0f, 1f);

            // Dead ahead within 2.45m -> accept
            ShoveTargetEvaluation deadAhead = TacticalShoveDomain.EvaluateTarget(
                playerPos, playerFwd, new Float3(0f, 0f, 2.20f),
                ZombieArchetype.Shambler, isCrawler: false, isInMeleeWindup: true);
            Assert.That(deadAhead.IsInCone, Is.True);
            Assert.That(deadAhead.InterruptedWindup, Is.True);
            Assert.That(deadAhead.KnockbackDistanceMeters, Is.EqualTo(1.65f).Within(0.001f));
            Assert.That(deadAhead.StaggerDurationSec, Is.EqualTo(0.85f).Within(0.001f));

            // 35 deg (< 42 deg half angle) -> accept
            ShoveTargetEvaluation insideAngle = TacticalShoveDomain.EvaluateTarget(
                playerPos, playerFwd, new Float3(1.147f, 0f, 1.638f),
                ZombieArchetype.Shambler, isCrawler: false, isInMeleeWindup: false);
            Assert.That(insideAngle.IsInCone, Is.True);
            Assert.That(insideAngle.InterruptedWindup, Is.False);

            // 60 deg (> 42 deg half angle) -> reject
            ShoveTargetEvaluation wideAngle = TacticalShoveDomain.EvaluateTarget(
                playerPos, playerFwd, new Float3(1.732f, 0f, 1.0f),
                ZombieArchetype.Shambler, isCrawler: false, isInMeleeWindup: true);
            Assert.That(wideAngle.IsInCone, Is.False);

            // Out of range (3.0m > 2.45m) -> reject
            ShoveTargetEvaluation tooFar = TacticalShoveDomain.EvaluateTarget(
                playerPos, playerFwd, new Float3(0f, 0f, 3.0f),
                ZombieArchetype.Shambler, isCrawler: false, isInMeleeWindup: false);
            Assert.That(tooFar.IsInCone, Is.False);
        }

        [Test]
        public void EvaluateTarget_PointBlankAndExactOverlap_AlwaysAcceptsWithUnitForwardKnockback()
        {
            var playerPos = new Float3(5f, 1f, -3f);
            var playerFwd = new Float3(0f, 0f, 1f);

            // Exact overlap r == 0 -> no NaN, accepts with unit forward
            ShoveTargetEvaluation exactOverlap = TacticalShoveDomain.EvaluateTarget(
                playerPos, playerFwd, playerPos,
                ZombieArchetype.Runner, isCrawler: false, isInMeleeWindup: false);
            Assert.That(exactOverlap.IsInCone, Is.True);
            Assert.That(exactOverlap.KnockbackDirectionXZ.IsFinite, Is.True);
            Assert.That(exactOverlap.KnockbackDirectionXZ.Magnitude, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(exactOverlap.KnockbackDirectionXZ.Z, Is.EqualTo(1.0f).Within(0.001f));

            // Point-blank behind/beside player (0.30m < 0.45m) -> accepts unconditionally
            ShoveTargetEvaluation pointBlankSide = TacticalShoveDomain.EvaluateTarget(
                playerPos, playerFwd, new Float3(5f, 1f, -3.30f),
                ZombieArchetype.Stalker, isCrawler: false, isInMeleeWindup: false);
            Assert.That(pointBlankSide.IsInCone, Is.True);
            Assert.That(pointBlankSide.KnockbackDirectionXZ.Z, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(pointBlankSide.KnockbackDistanceMeters, Is.EqualTo(1.80f).Within(0.001f));
        }

        [Test]
        public void CooldownState_BlocksSpamFor075Sec_AndRecoversNormalizedReadiness()
        {
            var cooldown = new TacticalShoveCooldownState();
            Assert.That(cooldown.IsReady, Is.True);
            Assert.That(cooldown.NormalizedReadiness, Is.EqualTo(1.0f));

            Assert.That(cooldown.TryConsume(TacticalShoveDomain.DefaultCooldownSeconds), Is.True);
            Assert.That(cooldown.IsReady, Is.False);
            Assert.That(cooldown.NormalizedReadiness, Is.EqualTo(0.0f).Within(0.001f));
            Assert.That(cooldown.TryConsume(TacticalShoveDomain.DefaultCooldownSeconds), Is.False);

            // Step half way: 8 * 0.05 = 0.40s -> 0.35s left => readiness ~0.533
            for (int i = 0; i < 8; i++)
                cooldown.Step(0.05f);

            Assert.That(cooldown.IsReady, Is.False);
            Assert.That(cooldown.NormalizedReadiness, Is.InRange(0.50f, 0.56f));

            // Step remaining 0.35s + safety against NaN/dt spikes
            cooldown.Step(float.NaN);
            cooldown.Step(-0.1f);
            for (int i = 0; i < 7; i++)
                cooldown.Step(0.05f);

            Assert.That(cooldown.IsReady, Is.True);
            Assert.That(cooldown.NormalizedReadiness, Is.EqualTo(1.0f));
            Assert.That(cooldown.TryConsume(TacticalShoveDomain.DefaultCooldownSeconds), Is.True);
        }

        [Test]
        public void ArchetypeScaling_BruteResistsKnockbackComparedToStandardStalkerAndCrawler()
        {
            var origin = Float3.Zero;
            var fwd = new Float3(0f, 0f, 1f);
            var target = new Float3(0f, 0f, 1.5f);

            ShoveTargetEvaluation std = TacticalShoveDomain.EvaluateTarget(origin, fwd, target, ZombieArchetype.Shambler, false, false);
            ShoveTargetEvaluation stalker = TacticalShoveDomain.EvaluateTarget(origin, fwd, target, ZombieArchetype.Stalker, false, false);
            ShoveTargetEvaluation brute = TacticalShoveDomain.EvaluateTarget(origin, fwd, target, ZombieArchetype.ArmoredRiot, false, true);
            ShoveTargetEvaluation crawler = TacticalShoveDomain.EvaluateTarget(origin, fwd, target, ZombieArchetype.Shambler, true, false);

            Assert.That(std.KnockbackDistanceMeters, Is.EqualTo(1.65f).Within(0.001f));
            Assert.That(stalker.KnockbackDistanceMeters, Is.EqualTo(1.80f).Within(0.001f));
            Assert.That(brute.KnockbackDistanceMeters, Is.EqualTo(0.55f).Within(0.001f));
            Assert.That(brute.StaggerDurationSec, Is.EqualTo(0.40f).Within(0.001f));
            Assert.That(brute.InterruptedWindup, Is.True);
            Assert.That(crawler.KnockbackDistanceMeters, Is.EqualTo(1.50f).Within(0.001f));
            Assert.That(brute.KnockbackDistanceMeters, Is.LessThan(std.KnockbackDistanceMeters));
        }
    }
}
