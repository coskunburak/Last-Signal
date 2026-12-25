using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S035B_Combat_HFSM_DomainTests
    {
        [Test]
        public void ReloadCancel_Respects008sGraceWindow_AndRequiresAmmo()
        {
            WeaponTransitionContext sprintBeforeGrace = new WeaponTransitionContext(
                fire: false, reload: false, melee: false, sprinting: true,
                ammo: 12, reserve: 60, elapsed: 0.079f, reloadDur: 1.6f);
            WeaponTransitionContext sprintAtGrace = new WeaponTransitionContext(
                fire: false, reload: false, melee: false, sprinting: true,
                ammo: 12, reserve: 60, elapsed: 0.08f, reloadDur: 1.6f);
            WeaponTransitionContext sprintEmptyMag = new WeaponTransitionContext(
                fire: false, reload: false, melee: false, sprinting: true,
                ammo: 0, reserve: 60, elapsed: 0.50f, reloadDur: 1.6f);

            Assert.IsFalse(CombatStateGraphDomain.CanSprintCancelReload(in sprintBeforeGrace));
            Assert.IsTrue(CombatStateGraphDomain.CanSprintCancelReload(in sprintAtGrace));
            Assert.IsFalse(CombatStateGraphDomain.CanSprintCancelReload(in sprintEmptyMag));

            WeaponTransitionContext fireBeforeGrace = new WeaponTransitionContext(
                fire: true, reload: false, melee: false, sprinting: false,
                ammo: 5, reserve: 60, elapsed: 0.079f, reloadDur: 1.6f);
            WeaponTransitionContext fireAtGrace = new WeaponTransitionContext(
                fire: true, reload: false, melee: false, sprinting: false,
                ammo: 5, reserve: 60, elapsed: 0.08f, reloadDur: 1.6f);
            WeaponTransitionContext fireEmptyMag = new WeaponTransitionContext(
                fire: true, reload: false, melee: false, sprinting: false,
                ammo: 0, reserve: 60, elapsed: 0.50f, reloadDur: 1.6f);

            Assert.IsFalse(CombatStateGraphDomain.CanFireCancelReload(in fireBeforeGrace));
            Assert.IsTrue(CombatStateGraphDomain.CanFireCancelReload(in fireAtGrace));
            Assert.IsFalse(CombatStateGraphDomain.CanFireCancelReload(in fireEmptyMag));
        }

        [Test]
        public void MeleeInterrupt_EnforcesStateGuards_AndReloadGraceWindow()
        {
            WeaponTransitionContext earlyReload = new WeaponTransitionContext(
                fire: false, reload: false, melee: true, sprinting: false,
                ammo: 0, reserve: 30, elapsed: 0.04f, reloadDur: 1.6f);
            WeaponTransitionContext pastGraceReload = new WeaponTransitionContext(
                fire: false, reload: false, melee: true, sprinting: false,
                ammo: 0, reserve: 30, elapsed: 0.08f, reloadDur: 1.6f);

            Assert.IsTrue(CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Ready, in earlyReload));
            Assert.IsTrue(CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Firing, in earlyReload));
            Assert.IsTrue(CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.SprintLowered, in earlyReload));
            Assert.IsFalse(CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Equip, in pastGraceReload));
            Assert.IsFalse(CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.MeleeBash, in pastGraceReload));
            Assert.IsFalse(CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Reloading, in earlyReload));
            Assert.IsTrue(CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Reloading, in pastGraceReload));
        }

        [Test]
        public void ResolveNextWeaponState_ReloadCancelPriority_IsCompleteThenMeleeThenFireThenSprint()
        {
            WeaponTransitionContext completeBeatsAll = new WeaponTransitionContext(
                fire: true, reload: true, melee: true, sprinting: true,
                ammo: 10, reserve: 30, elapsed: 1.60f, reloadDur: 1.60f);
            Assert.AreEqual(
                WeaponCycleState.Ready,
                CombatStateGraphDomain.ResolveNextWeaponState(WeaponCycleState.Reloading, in completeBeatsAll));

            WeaponTransitionContext meleeBeatsFireAndSprint = new WeaponTransitionContext(
                fire: true, reload: false, melee: true, sprinting: true,
                ammo: 10, reserve: 30, elapsed: 0.12f, reloadDur: 1.60f);
            Assert.AreEqual(
                WeaponCycleState.MeleeBash,
                CombatStateGraphDomain.ResolveNextWeaponState(WeaponCycleState.Reloading, in meleeBeatsFireAndSprint));

            WeaponTransitionContext fireBeatsSprint = new WeaponTransitionContext(
                fire: true, reload: false, melee: false, sprinting: true,
                ammo: 10, reserve: 30, elapsed: 0.12f, reloadDur: 1.60f);
            Assert.AreEqual(
                WeaponCycleState.Firing,
                CombatStateGraphDomain.ResolveNextWeaponState(WeaponCycleState.Reloading, in fireBeatsSprint));

            WeaponTransitionContext sprintCancelsReload = new WeaponTransitionContext(
                fire: false, reload: false, melee: false, sprinting: true,
                ammo: 10, reserve: 30, elapsed: 0.12f, reloadDur: 1.60f);
            Assert.AreEqual(
                WeaponCycleState.SprintLowered,
                CombatStateGraphDomain.ResolveNextWeaponState(WeaponCycleState.Reloading, in sprintCancelsReload));
        }

        [Test]
        public void ResolveNextWeaponState_RapidInputSpam_NeverLocksAndSettlesToReady()
        {
            WeaponCycleState state = WeaponCycleState.Equip;
            float elapsed = 0f;

            for (int i = 0; i < 300; i++)
            {
                elapsed += 0.03f;
                WeaponTransitionContext ctx = new WeaponTransitionContext(
                    fire: (i % 2) == 0,
                    reload: (i % 3) == 0,
                    melee: (i % 5) == 0,
                    sprinting: (i % 4) == 0,
                    ammo: (i % 7 == 0) ? 0 : 12,
                    reserve: 60,
                    elapsed: elapsed,
                    reloadDur: 0.45f);

                WeaponCycleState next = CombatStateGraphDomain.ResolveNextWeaponState(state, in ctx, magCapacity: 30);
                Assert.IsTrue(Enum.IsDefined(typeof(WeaponCycleState), next));
                if (next != state)
                {
                    state = next;
                    elapsed = 0f;
                }
            }

            for (int i = 0; i < 40; i++)
            {
                elapsed += 0.05f;
                WeaponTransitionContext idle = new WeaponTransitionContext(
                    fire: false, reload: false, melee: false, sprinting: false,
                    ammo: 12, reserve: 60, elapsed: elapsed, reloadDur: 0.45f);
                WeaponCycleState next = CombatStateGraphDomain.ResolveNextWeaponState(state, in idle, magCapacity: 30);
                if (next != state)
                {
                    state = next;
                    elapsed = 0f;
                }
            }

            Assert.AreEqual(WeaponCycleState.Ready, state);
        }

        [Test]
        public void EvaluateBossPhase_EnforcesDeterministicPriority_And40PercentEnrageThreshold()
        {
            Assert.AreEqual(BossPhaseState.Dead, CombatStateGraphDomain.EvaluateBossPhase(0f, true, true, true));
            Assert.AreEqual(BossPhaseState.Dead, CombatStateGraphDomain.EvaluateBossPhase(-0.1f, true, true, true));
            Assert.AreEqual(BossPhaseState.Dead, CombatStateGraphDomain.EvaluateBossPhase(float.NaN, true, true, true));

            Assert.AreEqual(BossPhaseState.MicroStagger, CombatStateGraphDomain.EvaluateBossPhase(0.25f, true, true, true));
            Assert.AreEqual(BossPhaseState.EnragedRush, CombatStateGraphDomain.EvaluateBossPhase(0.40f, true, false, true));
            Assert.AreEqual(BossPhaseState.EnragedRush, CombatStateGraphDomain.EvaluateBossPhase(0.15f, false, false, false));

            Assert.AreEqual(BossPhaseState.TelegraphRoar, CombatStateGraphDomain.EvaluateBossPhase(0.4001f, true, false, true));
            Assert.AreEqual(BossPhaseState.BreachBarricade, CombatStateGraphDomain.EvaluateBossPhase(0.75f, true, false, false));
            Assert.AreEqual(BossPhaseState.Stalk, CombatStateGraphDomain.EvaluateBossPhase(0.75f, false, false, false));

            Assert.IsFalse(CombatStateGraphDomain.IsBossEnraged(0.4001f));
            Assert.IsTrue(CombatStateGraphDomain.IsBossEnraged(0.40f));
            Assert.IsFalse(CombatStateGraphDomain.IsBossEnraged(0f));
        }
    }
}
