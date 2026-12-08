using System;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopRelayQuestDomainTests
    {
        private BalanceCatalog _catalog;
        private CoopRelayQuestDomain _quest;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
            _quest = new CoopRelayQuestDomain(_catalog);
        }

        [Test]
        public void BalanceCatalog_S031RelayConstants_MatchDesignSpecAndChecksumIsLocaleInvariant()
        {
            Assert.That(BalanceCatalog.RelayNodeCount, Is.EqualTo(3));
            Assert.That(BalanceCatalog.RelayDefenseRadiusMeters, Is.EqualTo(8.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.RelayDefenseDurationSeconds, Is.EqualTo(20.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.RelayExtraTeammateSpeedBonus, Is.EqualTo(0.15f).Within(1e-4f));
            Assert.That(BalanceCatalog.RelayPauseGraceSeconds, Is.EqualTo(8.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.RelayDecayRatePerSecond, Is.EqualTo(0.03f).Within(1e-4f));
            Assert.That(BalanceCatalog.RelayRewardSp, Is.EqualTo(500));
            Assert.That(BalanceCatalog.RelayRewardSalvage, Is.EqualTo(25));
            Assert.That(BalanceCatalog.ExfilMinWave, Is.EqualTo(15));

            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string trHex = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string enHex = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Assert.That(trHex, Is.EqualTo(enHex));
                Assert.That(trHex.Length, Is.EqualTo(64));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void PowerOffLock_BlocksAllRelayNodesUntilPowerActivated()
        {
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.AwaitPower));
            Assert.That(_quest.PowerOnline, Is.False);
            Assert.That(_quest.CanStartRelayNode(0), Is.False);
            Assert.That(_quest.TryStartRelayNode(new CommandId(1, 1), 0), Is.EqualTo(TransactionStatus.PowerOffline));
            Assert.That(_quest.TryCompleteRelayNode(0), Is.False);
            Assert.That(_quest.CanTriggerExfil(15), Is.False);

            _quest.OnPowerActivated(currentWave: 1);

            Assert.That(_quest.PowerOnline, Is.True);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.AlignNodes));
            Assert.That(_quest.CanStartRelayNode(0), Is.True);
            Assert.That(_quest.GetNodeState(0), Is.EqualTo(RelayNodeDefenseState.Ready));
        }

        [Test]
        public void SoloDefense_CompletesInExactlyTwentySeconds_AndSetsBitmask()
        {
            _quest.OnPowerActivated(currentWave: 1);
            Assert.That(_quest.TryStartRelayNode(new CommandId(1, 10), 0), Is.EqualTo(TransactionStatus.Committed));
            Assert.That(_quest.ActiveNodeIndex, Is.EqualTo(0));

            // 19.0s -> 95% (not yet complete)
            RelayNodeTickResult mid = _quest.TickDefense(19.0f, livingPlayersInsideRing: 1, currentWave: 1);
            Assert.That(mid.CompletedThisTick, Is.False);
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.95f).Within(1e-4f));
            Assert.That(_quest.IsNodeAligned(0), Is.False);

            // +1.0s -> 100% (complete)
            RelayNodeTickResult end = _quest.TickDefense(1.0f, livingPlayersInsideRing: 1, currentWave: 1);
            Assert.That(end.CompletedThisTick, Is.True);
            Assert.That(end.CompletedNodeIndex, Is.EqualTo(0));
            Assert.That(end.AllNodesNowAligned, Is.False);
            Assert.That(_quest.IsNodeAligned(0), Is.True);
            Assert.That(_quest.AlignedNodesBitmask, Is.EqualTo(0b001));
            Assert.That(_quest.AlignedNodeCount, Is.EqualTo(1));
            Assert.That(_quest.ActiveNodeIndex, Is.EqualTo(-1));
            Assert.That(_quest.GetNodeState(0), Is.EqualTo(RelayNodeDefenseState.Aligned));
        }

        [Test]
        public void MultiPlayerRing_ScalesFillSpeedBy15PercentPerExtraLivingTeammate()
        {
            Assert.That(CoopRelayQuestDomain.ComputeFillRateMultiplier(0), Is.EqualTo(0f));
            Assert.That(CoopRelayQuestDomain.ComputeFillRateMultiplier(1), Is.EqualTo(1.00f).Within(1e-5f));
            Assert.That(CoopRelayQuestDomain.ComputeFillRateMultiplier(2), Is.EqualTo(1.15f).Within(1e-5f));
            Assert.That(CoopRelayQuestDomain.ComputeFillRateMultiplier(3), Is.EqualTo(1.30f).Within(1e-5f));
            Assert.That(CoopRelayQuestDomain.ComputeFillRateMultiplier(4), Is.EqualTo(1.45f).Within(1e-5f));

            // 4P inside ring: 20.0s / 1.45 = 13.7931s -> after 10.0s progress = 10 * 1.45 / 20 = 0.725
            _quest.OnPowerActivated(currentWave: 2);
            Assert.That(_quest.TryStartRelayNode(new CommandId(1, 20), 1), Is.EqualTo(TransactionStatus.Committed));

            _quest.TickDefense(10.0f, livingPlayersInsideRing: 4, currentWave: 2);
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.725f).Within(1e-4f));

            RelayNodeTickResult finish = _quest.TickDefense(3.8f, livingPlayersInsideRing: 4, currentWave: 2);
            Assert.That(finish.CompletedThisTick, Is.True);
            Assert.That(finish.CompletedNodeIndex, Is.EqualTo(1));
            Assert.That(_quest.IsNodeAligned(1), Is.True);
        }

        [Test]
        public void SoloPauseGrace_HoldsProgressZeroDecayFor8Seconds_ThenDecaysAt3PercentPerSecond()
        {
            _quest.OnPowerActivated(currentWave: 3);
            Assert.That(_quest.TryStartRelayNode(new CommandId(1, 30), 2), Is.EqualTo(TransactionStatus.Committed));

            // Build to 50% (10.0s)
            _quest.TickDefense(10.0f, livingPlayersInsideRing: 1, currentWave: 3);
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-4f));

            // Step outside ring for 7.5s -> 0% decay, PausedGrace state
            RelayNodeTickResult exitTick = _quest.TickDefense(5.0f, livingPlayersInsideRing: 0, currentWave: 3);
            Assert.That(exitTick.EnteredPauseGraceThisTick, Is.True);
            Assert.That(exitTick.EnteredDecayThisTick, Is.False);
            Assert.That(_quest.ActiveNodeDefenseState, Is.EqualTo(RelayNodeDefenseState.PausedGrace));
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-4f));

            _quest.TickDefense(2.5f, livingPlayersInsideRing: 0, currentWave: 3);
            Assert.That(_quest.ActivePauseGraceRemainingSeconds, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-4f));

            // Cross 8.0s grace by 2.5s total (0.5s left in grace + 2.0s decay) -> -6% progress (0.44f)
            RelayNodeTickResult decayTick = _quest.TickDefense(2.5f, livingPlayersInsideRing: 0, currentWave: 3);
            Assert.That(decayTick.EnteredDecayThisTick, Is.True);
            Assert.That(_quest.ActiveNodeDefenseState, Is.EqualTo(RelayNodeDefenseState.Decaying));
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.44f).Within(1e-4f));

            // Re-enter ring -> resets pause grace to 8.0s and resumes defense
            RelayNodeTickResult resumeTick = _quest.TickDefense(1.0f, livingPlayersInsideRing: 1, currentWave: 3);
            Assert.That(resumeTick.ResumedDefenseThisTick, Is.True);
            Assert.That(_quest.ActiveNodeDefenseState, Is.EqualTo(RelayNodeDefenseState.Defending));
            Assert.That(_quest.ActivePauseGraceRemainingSeconds, Is.EqualTo(BalanceCatalog.RelayPauseGraceSeconds).Within(1e-4f));
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.49f).Within(1e-4f));
        }

        [Test]
        public void BitmaskIdempotency_RejectsDuplicateCommandsCompletedNodesAndConcurrentNodes()
        {
            _quest.OnPowerActivated(currentWave: 1);

            var startCmd = new CommandId(1, 100);
            Assert.That(_quest.TryStartRelayNode(startCmd, 0), Is.EqualTo(TransactionStatus.Committed));
            Assert.That(_quest.TryStartRelayNode(startCmd, 0), Is.EqualTo(TransactionStatus.DuplicateCommand));
            Assert.That(_quest.TryStartRelayNode(new CommandId(2, 101), 1), Is.EqualTo(TransactionStatus.TargetLocked));

            _quest.TickDefense(20.0f, livingPlayersInsideRing: 1, currentWave: 1);
            Assert.That(_quest.IsNodeAligned(0), Is.True);
            Assert.That(_quest.TryClaimNodeCompletionReward(0), Is.True);
            Assert.That(_quest.TryClaimNodeCompletionReward(0), Is.False, "Reward claim per node must be strictly idempotent.");
            Assert.That(_quest.TryStartRelayNode(new CommandId(1, 102), 0), Is.EqualTo(TransactionStatus.InvalidState));
            Assert.That(_quest.TryCompleteRelayNode(0), Is.False);
        }

        [Test]
        public void SharedSquadProgress_SurvivesInitiatorDownedAndBleedout()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var initiator = new MatchPlayerId(1);
            var teammate = new MatchPlayerId(2);
            escrow.RegisterPlayer(initiator, startingSp: 2000, isSoloMatch: false);
            escrow.RegisterPlayer(teammate, startingSp: 1000, isSoloMatch: false);
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 1), initiator).Succeeded, Is.True);

            _quest.OnPowerActivated(currentWave: 4);
            Assert.That(_quest.TryStartRelayNode(new CommandId(1, 2), 0), Is.EqualTo(TransactionStatus.Committed));

            // Initiator holds for 10s (50%)
            _quest.TickDefense(10.0f, livingPlayersInsideRing: 1, currentWave: 4);
            Assert.That(_quest.ActiveProgress01, Is.EqualTo(0.50f).Within(1e-4f));

            // Initiator goes down and bleeds out completely (45s) -> IsDead = true
            escrow.EnterDownedState(initiator);
            escrow.TickDownedState(initiator, BalanceCatalog.DownedBleedoutSeconds);
            Assert.That(escrow.GetPlayer(initiator).IsDead, Is.True);

            // Teammate enters ring and finishes remaining 10s -> progress did NOT reset on initiator death
            RelayNodeTickResult result = _quest.TickDefense(10.0f, livingPlayersInsideRing: 1, currentWave: 4);
            Assert.That(result.CompletedThisTick, Is.True);
            Assert.That(_quest.IsNodeAligned(0), Is.True);
        }

        [Test]
        public void ExfilGate_RequiresAllThreeNodesAlignedAndWave15()
        {
            _quest.OnPowerActivated(currentWave: 14);
            Assert.That(_quest.TryCompleteRelayNode(0, currentWave: 14), Is.True);
            Assert.That(_quest.TryCompleteRelayNode(1, currentWave: 14), Is.True);

            // Wave 15 reached with only 2/3 nodes -> still blocked
            _quest.OnWaveChanged(15);
            Assert.That(_quest.CanTriggerExfil(15), Is.False);
            Assert.That(_quest.TryBeginExfil(15), Is.False);

            // Align 3rd node on Wave 14 -> AwaitWave15, blocked at W14
            _quest.TryCompleteRelayNode(2, currentWave: 14);
            Assert.That(_quest.AreAllNodesAligned, Is.True);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.AwaitWave15));
            Assert.That(_quest.CanTriggerExfil(14), Is.False);

            // Wave advances to 15 -> ExfilUnlocked
            _quest.OnWaveChanged(15);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilUnlocked));
            Assert.That(_quest.CanTriggerExfil(15), Is.True);
            Assert.That(_quest.TryBeginExfil(15), Is.True);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilInProgress));

            _quest.TickExfilTimer(BalanceCatalog.ExfilSiegeDurationSeconds, remainingExfilZombies: 2);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilInProgress));
            _quest.TickExfilTimer(1.0f, remainingExfilZombies: 0);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilCompleted));
        }

        [Test]
        public void ReplicatedState_RoundTripsCleanlyAndRejectsStaleRevisions()
        {
            _quest.OnPowerActivated(currentWave: 5);
            _quest.TryCompleteRelayNode(0, currentWave: 5);
            _quest.TryStartRelayNode(new CommandId(1, 55), 1);
            _quest.TickDefense(5.0f, livingPlayersInsideRing: 2, currentWave: 5);

            CoopRelayQuestReplicatedState snap = _quest.CaptureReplicatedState();
            var lateJoinClient = new CoopRelayQuestDomain(_catalog);
            Assert.That(lateJoinClient.ApplyAuthoritativeReplicatedState(in snap), Is.True);
            Assert.That(lateJoinClient.Stage, Is.EqualTo(RelayQuestStage.AlignNodes));
            Assert.That(lateJoinClient.IsNodeAligned(0), Is.True);
            Assert.That(lateJoinClient.ActiveNodeIndex, Is.EqualTo(1));
            Assert.That(lateJoinClient.ActiveProgress01, Is.EqualTo(snap.ActiveProgress01).Within(1e-4f));

            var stale = new CoopRelayQuestReplicatedState(RelayQuestStage.AwaitPower, 0, -1, 0, RelayNodeDefenseState.LockedPowerOff, 0, 0, snap.Revision - 1);
            Assert.That(lateJoinClient.ApplyAuthoritativeReplicatedState(in stale), Is.False);
        }
    }
}
