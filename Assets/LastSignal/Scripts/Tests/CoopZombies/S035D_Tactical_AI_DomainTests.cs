using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S035D_Tactical_AI_DomainTests
    {
        [Test]
        public void SelectHighestPriorityGoal_Stalker_RepositionsWhenAimedAtBeyond6m_ElseFlanks()
        {
            var aimedFar = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.Stalker,
                dist: 11.5f,
                aimedAt: true,
                weakBarricade: false,
                hp01: 1.0f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.RepositionCover,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in aimedFar));

            var aimedClose = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.Stalker,
                dist: 5.5f,
                aimedAt: true,
                weakBarricade: false,
                hp01: 1.0f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.FlankPlayer,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in aimedClose));

            var unspottedFar = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.Stalker,
                dist: 14.0f,
                aimedAt: false,
                weakBarricade: false,
                hp01: 1.0f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.FlankPlayer,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in unspottedFar));
        }

        [Test]
        public void SelectHighestPriorityGoal_HowlerAndBreacherAndBoss_AreDeterministic()
        {
            var howlerReady = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.Howler,
                dist: 14.0f,
                aimedAt: false,
                weakBarricade: false,
                hp01: 1.0f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.MaintainScreamRange,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in howlerReady));

            var howlerCooldown = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.Howler,
                dist: 14.0f,
                aimedAt: true,
                weakBarricade: false,
                hp01: 0.7f,
                abilityReady: false);
            Assert.AreEqual(
                TacticalGoalKind.RepositionCover,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in howlerCooldown));

            var breacherWithWeakBarricade = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.Breacher,
                dist: 9.0f,
                aimedAt: false,
                weakBarricade: true,
                hp01: 1.0f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.BreachWeakestBarricade,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in breacherWithWeakBarricade));

            var breacherNoBarricade = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.Breacher,
                dist: 9.0f,
                aimedAt: false,
                weakBarricade: false,
                hp01: 1.0f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.DirectChase,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in breacherNoBarricade));

            var bossHealthyWithBarricade = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.SignalHuskBoss,
                dist: 10.0f,
                aimedAt: false,
                weakBarricade: true,
                hp01: 0.80f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.BreachWeakestBarricade,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in bossHealthyWithBarricade));

            var bossEnragedWithBarricade = new TacticalSituationSnapshot(
                SpecialInfectedArchetype.SignalHuskBoss,
                dist: 10.0f,
                aimedAt: false,
                weakBarricade: true,
                hp01: 0.40f,
                abilityReady: true);
            Assert.AreEqual(
                TacticalGoalKind.DirectChase,
                SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in bossEnragedWithBarricade));
        }

        [Test]
        public void PlannerSlotTracker_EnforcesMaxSixConcurrentAgents_AndReleasesCleanly()
        {
            Assert.AreEqual(6, SpecialInfectedTacticsDomain.MaxConcurrentGoapAgents);

            var tracker = new SpecialInfectedTacticsDomain();
            for (int i = 1; i <= 6; i++)
                Assert.IsTrue(tracker.TryAcquireSlot(100 + i));

            Assert.AreEqual(6, tracker.ActiveGoapAgentCount);
            Assert.IsTrue(tracker.TryAcquireSlot(101));
            Assert.AreEqual(6, tracker.ActiveGoapAgentCount);
            Assert.IsFalse(tracker.TryAcquireSlot(107));
            Assert.IsFalse(SpecialInfectedTacticsDomain.CanAcquirePlannerSlot(tracker.ActiveGoapAgentCount));

            Assert.IsTrue(tracker.ReleaseSlot(103));
            Assert.IsFalse(tracker.ReleaseSlot(999));
            Assert.AreEqual(5, tracker.ActiveGoapAgentCount);
            Assert.IsTrue(SpecialInfectedTacticsDomain.CanAcquirePlannerSlot(tracker.ActiveGoapAgentCount));
            Assert.IsTrue(tracker.TryAcquireSlot(107));
            Assert.AreEqual(6, tracker.ActiveGoapAgentCount);
        }

        [Test]
        public void ReplanIntervalAndGeometryHelpers_Enforce025sThrottle_AndFlankAndScreamBounds()
        {
            Assert.AreEqual(0.25f, SpecialInfectedTacticsDomain.MinReplanIntervalSeconds, 1e-6f);
            Assert.IsFalse(SpecialInfectedTacticsDomain.ShouldReplan(0.249f));
            Assert.IsTrue(SpecialInfectedTacticsDomain.ShouldReplan(0.25f));

            Assert.AreEqual(65f, SpecialInfectedTacticsDomain.ComputeFlankAngleDegrees(10));
            Assert.AreEqual(-65f, SpecialInfectedTacticsDomain.ComputeFlankAngleDegrees(11));

            SpecialInfectedTacticsDomain.ComputeFlankOffsetXZ(
                selfX: 0f,
                selfZ: 10f,
                targetX: 0f,
                targetZ: 0f,
                angleDegrees: 65f,
                standOffMeters: 6f,
                out float flankX,
                out float flankZ);

            float flankRadius = MathF.Sqrt(flankX * flankX + flankZ * flankZ);
            Assert.AreEqual(6f, flankRadius, 1e-3f);
            Assert.Less(MathF.Abs(flankX), 6f);
            Assert.Greater(MathF.Abs(flankX), 4f);

            SpecialInfectedTacticsDomain.ComputeScreamRangePointXZ(
                selfX: 0f,
                selfZ: 4f,
                targetX: 0f,
                targetZ: 0f,
                out float screamX,
                out float screamZ);

            float screamDist = MathF.Sqrt(screamX * screamX + screamZ * screamZ);
            Assert.IsTrue(SpecialInfectedTacticsDomain.IsWithinScreamRange(screamDist));
            Assert.AreEqual(SpecialInfectedTacticsDomain.HowlerPreferredScreamRangeMeters, screamDist, 1e-3f);

            float prevDelay = -1f;
            for (int slot = 0; slot < SpecialInfectedTacticsDomain.MaxConcurrentGoapAgents; slot++)
            {
                float delay = SpecialInfectedTacticsDomain.ComputeStaggeredInitialDelay(slot);
                Assert.Greater(delay, prevDelay);
                Assert.Less(delay, SpecialInfectedTacticsDomain.MinReplanIntervalSeconds);
                prevDelay = delay;
            }
        }

        [Test]
        public void TryMapZombieArchetype_MapsSpecialsAndExcludesHordeShamblerAndRunner()
        {
            Assert.IsTrue(SpecialInfectedTacticsDomain.TryMapZombieArchetype(ZombieArchetype.Stalker, out SpecialInfectedArchetype stalker));
            Assert.AreEqual(SpecialInfectedArchetype.Stalker, stalker);

            Assert.IsTrue(SpecialInfectedTacticsDomain.TryMapZombieArchetype(ZombieArchetype.Howler, out SpecialInfectedArchetype howler));
            Assert.AreEqual(SpecialInfectedArchetype.Howler, howler);

            Assert.IsTrue(SpecialInfectedTacticsDomain.TryMapZombieArchetype(ZombieArchetype.ArmoredRiot, out SpecialInfectedArchetype breacher));
            Assert.AreEqual(SpecialInfectedArchetype.Breacher, breacher);

            Assert.IsTrue(SpecialInfectedTacticsDomain.TryMapZombieArchetype(ZombieArchetype.SignalHusk, out SpecialInfectedArchetype boss));
            Assert.AreEqual(SpecialInfectedArchetype.SignalHuskBoss, boss);

            Assert.IsFalse(SpecialInfectedTacticsDomain.TryMapZombieArchetype(ZombieArchetype.Shambler, out _));
            Assert.IsFalse(SpecialInfectedTacticsDomain.TryMapZombieArchetype(ZombieArchetype.Runner, out _));
        }
    }
}
