using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class ZombieMeleeWindupDomainTests
    {
        [Test]
        public void WindupState_StartsTelegraphOnce_AndEmitsImpactHitWhenTargetStaysInReach()
        {
            ZombieMeleeArchetypeConfig cfg = ZombieMeleeArchetypeConfig.Standard; // 2.00m trigger, 0.32s windup, 2.15m reach, 0.55s recovery
            var state = new ZombieMeleeWindupState();

            ZombieMeleeStepResult start = state.Step(in cfg, 1.85f, isTargetAlive: true, isZombieAlive: true, dt: 0.016f);
            Assert.That(start.CurrentPhase, Is.EqualTo(ZombieMeleePhase.Windup));
            Assert.That(start.StartedTelegraph, Is.True);
            Assert.That(start.TriggeredImpactHit, Is.False);
            Assert.That(start.TriggeredWhiff, Is.False);

            // Mid-windup ticks must NOT re-emit StartedTelegraph
            for (int i = 0; i < 6; i++)
            {
                ZombieMeleeStepResult mid = state.Step(in cfg, 1.90f, isTargetAlive: true, isZombieAlive: true, dt: 0.05f);
                Assert.That(mid.CurrentPhase, Is.EqualTo(ZombieMeleePhase.Windup));
                Assert.That(mid.StartedTelegraph, Is.False);
                Assert.That(mid.TriggeredImpactHit, Is.False);
                Assert.That(mid.TriggeredWhiff, Is.False);
            }

            // Impact frame at >= 0.32s while within MeleeReach (2.15m)
            ZombieMeleeStepResult impact = state.Step(in cfg, 2.05f, isTargetAlive: true, isZombieAlive: true, dt: 0.03f);
            Assert.That(impact.CurrentPhase, Is.EqualTo(ZombieMeleePhase.Recovery));
            Assert.That(impact.TriggeredImpactHit, Is.True);
            Assert.That(impact.TriggeredWhiff, Is.False);

            // Recovery completes back to Idle
            for (int i = 0; i < 12; i++)
                state.Step(in cfg, 2.05f, isTargetAlive: true, isZombieAlive: true, dt: 0.05f);

            Assert.That(state.Phase, Is.EqualTo(ZombieMeleePhase.Idle));
        }

        [Test]
        public void WindupState_DodgingOutsideMeleeReach_EmitsWhiffWithZeroHit()
        {
            ZombieMeleeArchetypeConfig stalkerCfg = ZombieMeleeArchetypeConfig.Stalker; // 1.95m trigger, 0.26s windup, 2.05m reach
            var state = new ZombieMeleeWindupState();

            ZombieMeleeStepResult start = state.Step(in stalkerCfg, 1.80f, isTargetAlive: true, isZombieAlive: true, dt: 0.016f);
            Assert.That(start.StartedTelegraph, Is.True);

            for (int i = 0; i < 5; i++)
                state.Step(in stalkerCfg, 2.50f, isTargetAlive: true, isZombieAlive: true, dt: 0.05f);

            // Player dodged outside 2.05m before 0.26s impact frame
            ZombieMeleeStepResult impact = state.Step(in stalkerCfg, 2.60f, isTargetAlive: true, isZombieAlive: true, dt: 0.02f);
            Assert.That(impact.CurrentPhase, Is.EqualTo(ZombieMeleePhase.Recovery));
            Assert.That(impact.TriggeredWhiff, Is.True);
            Assert.That(impact.TriggeredImpactHit, Is.False);
        }

        [Test]
        public void WindupState_ZombieDeathMidWindup_CancelsImmediatelyWithZeroGhostHits()
        {
            ZombieMeleeArchetypeConfig bruteCfg = ZombieMeleeArchetypeConfig.Brute;
            var state = new ZombieMeleeWindupState();

            ZombieMeleeStepResult start = state.Step(in bruteCfg, 2.10f, isTargetAlive: true, isZombieAlive: true, dt: 0.016f);
            Assert.That(start.StartedTelegraph, Is.True);

            state.Step(in bruteCfg, 2.00f, isTargetAlive: true, isZombieAlive: true, dt: 0.05f);

            // Zombie dies mid-windup
            ZombieMeleeStepResult deadStep = state.Step(in bruteCfg, 1.20f, isTargetAlive: true, isZombieAlive: false, dt: 0.05f);
            Assert.That(deadStep.CurrentPhase, Is.EqualTo(ZombieMeleePhase.Idle));
            Assert.That(deadStep.TriggeredImpactHit, Is.False);
            Assert.That(deadStep.TriggeredWhiff, Is.False);
            Assert.That(state.Phase, Is.EqualTo(ZombieMeleePhase.Idle));
            Assert.That(state.PhaseElapsedSec, Is.EqualTo(0f));
        }

        [Test]
        public void ArchetypeConfigs_MatchCalibratedPresets_AndBadDtNeverProducesNaN()
        {
            Assert.That(ZombieMeleeArchetypeConfig.ForArchetype(ZombieArchetype.Shambler, false).WindupDurationSec, Is.EqualTo(0.32f));
            Assert.That(ZombieMeleeArchetypeConfig.ForArchetype(ZombieArchetype.Stalker, false).WindupDurationSec, Is.EqualTo(0.26f));
            Assert.That(ZombieMeleeArchetypeConfig.ForArchetype(ZombieArchetype.ArmoredRiot, false).WindupDurationSec, Is.EqualTo(0.42f));
            Assert.That(ZombieMeleeArchetypeConfig.ForArchetype(ZombieArchetype.Shambler, true).WindupDurationSec, Is.EqualTo(0.30f));

            var state = new ZombieMeleeWindupState();
            ZombieMeleeArchetypeConfig cfg = ZombieMeleeArchetypeConfig.Standard;
            state.Step(in cfg, 1.5f, true, true, 0.016f);
            state.Step(in cfg, float.NaN, true, true, float.NaN);
            state.Step(in cfg, -5f, true, true, 10f); // Clamped to <= 0.05s, so 0.05 < 0.32s still in Windup

            Assert.That(float.IsNaN(state.PhaseElapsedSec) || float.IsInfinity(state.PhaseElapsedSec), Is.False);
            Assert.That(state.Phase, Is.EqualTo(ZombieMeleePhase.Windup));
        }

        [Test]
        public void AudioDuckingState_HeavyHitAndCriticalHpDuckAndRecoverCleanly()
        {
            var duck = new AudioDuckingState();
            duck.Reset();
            Assert.That(duck.CurrentCutoffHz, Is.EqualTo(AudioDuckingState.NormalCutoffHz));

            // Light hit (< 25, no armor break) does NOT shock-duck
            Assert.That(duck.TryTriggerHeavyHit(15f, false), Is.False);
            Assert.That(duck.Step(0.02f, 0.90f), Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(1f));

            // Heavy hit (>= 25) drops to 1400 Hz and recovers back to 22000 Hz over 0.35s
            Assert.That(duck.TryTriggerHeavyHit(28f, false), Is.True);
            float dropped = duck.Step(0.03f, 0.70f);
            Assert.That(dropped, Is.EqualTo(AudioDuckingState.HeavyHitCutoffHz).Within(5f));

            for (int i = 0; i < 10; i++)
                duck.Step(0.04f, 0.70f);
            Assert.That(duck.IsShockDuckActive, Is.False);
            Assert.That(duck.CurrentCutoffHz, Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(5f));

            // Critical HP (<= 25%) lowers steady-state ceiling toward 3800 Hz; heal restores 22000 Hz
            for (int i = 0; i < 30; i++)
                duck.Step(0.05f, 0.05f);
            Assert.That(duck.CurrentCutoffHz, Is.EqualTo(7440f).Within(15f));

            for (int i = 0; i < 30; i++)
                duck.Step(0.05f, 0.0f);
            Assert.That(duck.CurrentCutoffHz, Is.EqualTo(AudioDuckingState.CriticalHpCeilingHz).Within(10f));

            for (int i = 0; i < 40; i++)
                duck.Step(0.05f, 0.90f);
            Assert.That(duck.CurrentCutoffHz, Is.EqualTo(AudioDuckingState.NormalCutoffHz).Within(10f));
        }
    }
}
