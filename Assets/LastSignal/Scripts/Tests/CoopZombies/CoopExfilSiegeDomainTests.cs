using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopExfilSiegeDomainTests
    {
        private BalanceCatalog _catalog;
        private CoopRelayQuestDomain _quest;
        private WaveDirectorDomain _director;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
            _quest = new CoopRelayQuestDomain(_catalog);
            _director = new WaveDirectorDomain(_catalog, playerCount: 1);
        }

        private void UnlockQuestAtWave(int wave)
        {
            _quest.OnPowerActivated(currentWave: 1);
            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
                _quest.TryCompleteRelayNode(i, currentWave: 1);
            _quest.OnWaveChanged(wave);
        }

        private void AdvanceDirectorToWave(int targetWave, int playerCount = 1)
        {
            _director = new WaveDirectorDomain(_catalog, playerCount);
            _director.StartMatch(playerCount);
            while (_director.CurrentWave < targetWave)
            {
                _director.BeginNextWave();
                while (_director.Phase != MatchPhase.Intermission)
                {
                    if (_director.TrySpawnNext(out int id, out _))
                        _director.RegisterZombieKilled(id, out _);
                    else
                        break;
                }
            }
        }

        [Test]
        public void S032_BalanceCatalogConstants_AndLocaleInvariantChecksum_MatchSpec()
        {
            Assert.That(BalanceCatalog.ExfilUnlockWave, Is.EqualTo(15));
            Assert.That(BalanceCatalog.ExfilVoteDurationSeconds, Is.EqualTo(15.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.ExfilSiegeDurationSeconds, Is.EqualTo(90.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.ExfilOvertimeGraceSeconds, Is.EqualTo(15.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.ExfilSignalHuskSpawnAtRemainingSeconds, Is.EqualTo(60.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.ExfilPadRadiusMeters, Is.EqualTo(15.0f).Within(1e-4f));
            Assert.That(BalanceCatalog.ExfilVictoryXpMultiplier, Is.EqualTo(1.50f).Within(1e-4f));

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
        public void SoloVote_IsAcceptedImmediately_WithoutWaitingFifteenSeconds()
        {
            UnlockQuestAtWave(15);
            AdvanceDirectorToWave(15, playerCount: 1);

            ExfilVoteState state = _quest.StartVote(currentWave: 15, initiatorSlot: 1, activePlayerCount: 1);

            Assert.That(state.Status, Is.EqualTo(ExfilVoteStatus.Accepted));
            Assert.That(state.IsActive, Is.False);
            Assert.That(state.YesVotes, Is.EqualTo(1));
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilInProgress));
            Assert.That(_quest.ExfilRemainingSeconds, Is.EqualTo(BalanceCatalog.ExfilSiegeDurationSeconds).Within(1e-4f));
        }

        [Test]
        public void SquadVote_RejectsDuplicatesAndInvalidSlots_AndMajorityWinsOrTieGoesEndless()
        {
            // 4P: 3 Yes / 1 No -> early majority accept after 3rd Yes
            UnlockQuestAtWave(15);
            ExfilVoteState start4P = _quest.StartVote(currentWave: 15, initiatorSlot: 1, activePlayerCount: 4);
            Assert.That(start4P.Status, Is.EqualTo(ExfilVoteStatus.Active));
            Assert.That(start4P.YesVotes, Is.EqualTo(1));
            Assert.That(start4P.RemainingSeconds, Is.EqualTo(15.0f).Within(1e-4f));

            // Duplicate initiator vote & invalid slots rejected
            Assert.That(_quest.CastVote(slot: 1, accept: false, currentWave: 15).NoVotes, Is.EqualTo(0));
            Assert.That(_quest.CastVote(slot: 0, accept: true, currentWave: 15).YesVotes, Is.EqualTo(1));
            Assert.That(_quest.CastVote(slot: 5, accept: true, currentWave: 15).YesVotes, Is.EqualTo(1));

            // Slot 2 Yes (2-0), Slot 3 No (2-1), Slot 4 Yes (3-1 -> Accepted)
            Assert.That(_quest.CastVote(2, accept: true, currentWave: 15).Status, Is.EqualTo(ExfilVoteStatus.Active));
            Assert.That(_quest.CastVote(3, accept: false, currentWave: 15).Status, Is.EqualTo(ExfilVoteStatus.Active));
            ExfilVoteState accepted = _quest.CastVote(4, accept: true, currentWave: 15);
            Assert.That(accepted.Status, Is.EqualTo(ExfilVoteStatus.Accepted));
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilInProgress));

            // 2P: 1 Yes / 1 No -> 1 No immediately reaches blocking count (2+1)/2 = 1 -> DeclinedToEndless
            _quest = new CoopRelayQuestDomain(_catalog);
            UnlockQuestAtWave(15);
            _quest.StartVote(currentWave: 15, initiatorSlot: 1, activePlayerCount: 2);
            ExfilVoteState tieDeclined = _quest.CastVote(2, accept: false, currentWave: 15);
            Assert.That(tieDeclined.Status, Is.EqualTo(ExfilVoteStatus.DeclinedToEndless));
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilUnlocked));

            // 4P Tie on timer expiry (2 Yes vs 2 No) -> DeclinedToEndless
            _quest = new CoopRelayQuestDomain(_catalog);
            UnlockQuestAtWave(15);
            _quest.StartVote(currentWave: 15, initiatorSlot: 1, activePlayerCount: 4);
            _quest.CastVote(2, accept: true, currentWave: 15);  // 2 Yes
            _quest.CastVote(3, accept: false, currentWave: 15); // 1 No
            _quest.CastVote(4, accept: false, currentWave: 15); // 2 No -> blocking threshold (4+1)/2 = 2
            Assert.That(_quest.ExfilVoteStatus, Is.EqualTo(ExfilVoteStatus.DeclinedToEndless));

            // 3P timer expiry with 1 Yes (abstentions do not block when Yes > No) -> Accepted on expiry
            _quest = new CoopRelayQuestDomain(_catalog);
            UnlockQuestAtWave(15);
            _quest.StartVote(currentWave: 15, initiatorSlot: 1, activePlayerCount: 3);
            ExfilVoteState midTick = _quest.TickVote(10.0f, currentWave: 15);
            Assert.That(midTick.Status, Is.EqualTo(ExfilVoteStatus.Active));
            ExfilVoteState endTick = _quest.TickVote(5.0f, currentWave: 15);
            Assert.That(endTick.Status, Is.EqualTo(ExfilVoteStatus.Accepted));
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilInProgress));
        }

        [Test]
        public void NinetySecondSiege_SpawnsOneSignalHuskAtSixtySeconds_AndWinsAtZeroWithEmptyPad()
        {
            UnlockQuestAtWave(15);
            _quest.StartVote(currentWave: 15, initiatorSlot: 1, activePlayerCount: 1);

            // 90s -> 65s: SignalHusk NOT yet triggered
            ExfilSiegeTickResult t1 = _quest.TickExfilTimer(25.0f, remainingExfilZombies: 5);
            Assert.That(t1.Outcome, Is.EqualTo(ExfilTickOutcome.Active));
            Assert.That(t1.ShouldSpawnExfilSignalHusk, Is.False);
            Assert.That(_quest.ExfilRemainingSeconds, Is.EqualTo(65.0f).Within(1e-4f));

            // 65s -> 60s: SignalHusk triggers ONCE
            ExfilSiegeTickResult t2 = _quest.TickExfilTimer(5.0f, remainingExfilZombies: 4);
            Assert.That(t2.ShouldSpawnExfilSignalHusk, Is.True);
            Assert.That(_quest.HasSpawnedExfilSignalHusk, Is.True);

            // 60s -> 30s: SignalHusk never fires a second time
            ExfilSiegeTickResult t3 = _quest.TickExfilTimer(30.0f, remainingExfilZombies: 2);
            Assert.That(t3.ShouldSpawnExfilSignalHusk, Is.False);

            // 30s -> 0s with 0 pad zombies -> immediate VictoryExfil
            ExfilSiegeTickResult t4 = _quest.TickExfilTimer(30.0f, remainingExfilZombies: 0);
            Assert.That(t4.Outcome, Is.EqualTo(ExfilTickOutcome.VictoryExfil));
            Assert.That(t4.VictoryTriggeredThisTick, Is.True);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilCompleted));
            Assert.That(CoopRelayQuestDomain.ComputeExfilMatchXp(1000L, isVictoryExfil: true), Is.EqualTo(1500L));
        }

        [Test]
        public void ExfilOvertime_ClearsPadToWin_OrTimesOutIntoSafeEndlessFallback()
        {
            // Path A: 0s with 2 zombies in pad -> 15s Overtime -> clear at 6s -> VictoryExfil
            UnlockQuestAtWave(15);
            _quest.StartVote(15, 1, 1);
            ExfilSiegeTickResult enterOt = _quest.TickExfilTimer(90.0f, remainingExfilZombies: 2);
            Assert.That(enterOt.Outcome, Is.EqualTo(ExfilTickOutcome.EnteredOvertime));
            Assert.That(enterOt.EnteredOvertimeThisTick, Is.True);
            Assert.That(_quest.IsExfilOvertimeActive, Is.True);
            Assert.That(_quest.ExfilOvertimeRemainingSeconds, Is.EqualTo(15.0f).Within(1e-4f));

            ExfilSiegeTickResult otActive = _quest.TickExfilTimer(6.0f, remainingExfilZombies: 1);
            Assert.That(otActive.Outcome, Is.EqualTo(ExfilTickOutcome.OvertimeActive));
            Assert.That(_quest.ExfilOvertimeRemainingSeconds, Is.EqualTo(9.0f).Within(1e-4f));

            ExfilSiegeTickResult otWin = _quest.TickExfilTimer(0.1f, remainingExfilZombies: 0);
            Assert.That(otWin.Outcome, Is.EqualTo(ExfilTickOutcome.VictoryExfil));
            Assert.That(otWin.VictoryTriggeredThisTick, Is.True);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilCompleted));

            // Path B: Overtime hits 0s with stragglers -> Safe Endless Fallback (NOT SquadWipe, re-armable at Wave 16)
            _quest = new CoopRelayQuestDomain(_catalog);
            UnlockQuestAtWave(15);
            AdvanceDirectorToWave(15, 1);

            _quest.StartVote(15, 1, 1);
            _director.EnterExfilSiege();
            _quest.TickExfilTimer(90.0f, remainingExfilZombies: 3);
            ExfilSiegeTickResult timedOut = _quest.TickExfilTimer(15.0f, remainingExfilZombies: 1);

            Assert.That(timedOut.Outcome, Is.EqualTo(ExfilTickOutcome.TimedOutToEndless));
            Assert.That(timedOut.TimedOutToEndlessThisTick, Is.True);
            Assert.That(_quest.Stage, Is.EqualTo(RelayQuestStage.ExfilUnlocked));
            Assert.That(_quest.IsExfilOvertimeActive, Is.False);

            _director.FallbackToEndlessFromExfil();
            Assert.That(_director.Phase, Is.EqualTo(MatchPhase.EndlessMode));
            Assert.That(_director.IsEndlessModeSelected, Is.True);
            Assert.That(_director.CanStartExfil, Is.True);

            _director.BeginNextWave();
            Assert.That(_director.CurrentWave, Is.EqualTo(16));
            Assert.That(_quest.CanTriggerExfil(16), Is.True);
        }

        [Test]
        public void WaveDirector_VictoryPreventsSubsequentSquadWipe()
        {
            AdvanceDirectorToWave(15, 1);
            _director.EnterExfilSiege();
            _director.CompleteExfilVictory();
            Assert.That(_director.Phase, Is.EqualTo(MatchPhase.VictoryExfil));

            _director.TriggerSquadWipe();
            Assert.That(_director.Phase, Is.EqualTo(MatchPhase.VictoryExfil),
                "SquadWipe must never overwrite a completed VictoryExfil.");
        }

        [Test]
        public void MetaProfileStore_VictoryAndWipeCommit_RoundTripsFastestExfilAndBadgesLocaleInvariantly()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_s032_meta_" + Guid.NewGuid().ToString("N"));
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000000321UL);

                var kills = new Dictionary<string, int> { { "wpn_ar556_carbine", 120 } };
                var headshots = new Dictionary<string, int> { { "wpn_ar556_carbine", 48 } };

                MetaProfileData afterWin = store.CommitMatchOutcome(
                    steamId,
                    baseEarnedXp: 2000L,
                    isVictoryExfil: true,
                    kills,
                    headshots,
                    mapId: "map_ash_creek",
                    highestWaveReached: 15,
                    exfilDurationSeconds: 92.45f,
                    out MatchOutcomeCommitReceipt winReceipt);

                Assert.That(winReceipt.FinalXp, Is.EqualTo(3000L)); // 1.50x
                Assert.That(winReceipt.BonusXp, Is.EqualTo(1000L));
                Assert.That(winReceipt.NewFastestExfilRecord, Is.True);
                Assert.That(winReceipt.ExfilBadgeId, Is.EqualTo("ash_creek_exfil"));
                Assert.That(afterWin.AccountXp, Is.EqualTo(3000L));
                Assert.That(afterWin.MapExfilBadges.Contains("ash_creek_exfil"), Is.True);
                Assert.That(afterWin.MapFastestExfilSeconds["map_ash_creek"], Is.EqualTo(92.45f).Within(1e-2f));

                // Load under en-US to verify SHA-256 + CultureInfo.InvariantCulture float parsing
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                ProfileLoadResult loaded = store.LoadOrRecover(steamId);
                Assert.That(loaded.Status, Is.EqualTo(ProfileLoadStatus.LoadedPrimary));
                Assert.That(loaded.Profile.MapFastestExfilSeconds["map_ash_creek"], Is.EqualTo(92.45f).Within(1e-2f));

                // Slower second exfil does not overwrite faster record
                MetaProfileData slowerWin = store.CommitMatchOutcome(
                    steamId,
                    baseEarnedXp: 1000L,
                    isVictoryExfil: true,
                    kills,
                    headshots,
                    mapId: "map_ash_creek",
                    highestWaveReached: 18,
                    exfilDurationSeconds: 101.20f,
                    out MatchOutcomeCommitReceipt slowerReceipt);
                Assert.That(slowerReceipt.NewFastestExfilRecord, Is.False);
                Assert.That(slowerWin.MapFastestExfilSeconds["map_ash_creek"], Is.EqualTo(92.45f).Within(1e-2f));
                Assert.That(slowerWin.MapHighestWave["map_ash_creek"], Is.EqualTo(18));

                // Squad wipe grants 1.0x XP and no fastest record
                MetaProfileData afterWipe = store.CommitMatchOutcome(
                    steamId,
                    baseEarnedXp: 800L,
                    isVictoryExfil: false,
                    kills,
                    headshots,
                    mapId: "map_ash_creek",
                    highestWaveReached: 19,
                    exfilDurationSeconds: 50.0f,
                    out MatchOutcomeCommitReceipt wipeReceipt);
                Assert.That(wipeReceipt.FinalXp, Is.EqualTo(800L));
                Assert.That(wipeReceipt.BonusXp, Is.EqualTo(0L));
                Assert.That(wipeReceipt.NewFastestExfilRecord, Is.False);
                Assert.That(afterWipe.AccountXp, Is.EqualTo(3000L + 1500L + 800L));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void ShadowLedger_CommitMatchOutcomeToStore_DoesNotDoubleCountWaveClearFlushes()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_s032_shadow_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000000999UL);
                var ledger = new CoopShadowProgressLedger();
                ledger.RegisterSlot(1);

                // Wave 1 kills + clear flushed mid-match
                for (int i = 0; i < 4; i++)
                    ledger.RecordKill(1, "wpn_m9_9mm", isHeadshot: true);
                ledger.RecordWaveCleared(1);

                CoopPlayerShadowProgressSnapshot wave1Snap = ledger.CaptureSlotSnapshot(1);
                Assert.That(ledger.ApplyAuthoritativeCheckpoint(in wave1Snap), Is.True);
                Assert.That(ledger.FlushPendingToStore(store, steamId, "map_ash_creek", out CoopHostDropFlushReceipt midReceipt), Is.True);

                long midFlushedXp = midReceipt.FlushedXpDelta;
                Assert.That(midFlushedXp, Is.GreaterThan(0L));

                // Wave 2 kills before Exfil Victory
                ledger.RecordKill(1, "wpn_ar556_carbine", isHeadshot: false);
                ledger.RecordWaveCleared(15);

                CoopPlayerShadowProgressSnapshot finalSnap = ledger.CaptureSlotSnapshot(1);
                Assert.That(ledger.ApplyAuthoritativeCheckpoint(in finalSnap), Is.True);

                long expectedTotalBaseXp = finalSnap.EarnedXp;
                long expectedTotalFinalXp = CoopRelayQuestDomain.ComputeExfilMatchXp(expectedTotalBaseXp, isVictoryExfil: true);

                Assert.That(ledger.CommitMatchOutcomeToStore(
                    store,
                    steamId,
                    "map_ash_creek",
                    isVictoryExfil: true,
                    waveReached: 15,
                    exfilDurationSeconds: 90.0f,
                    out MatchOutcomeCommitReceipt finalReceipt,
                    out int totalKills,
                    out int totalHeadshots,
                    out long totalBaseXp,
                    out _,
                    out _), Is.True);

                Assert.That(totalKills, Is.EqualTo(5));
                Assert.That(totalHeadshots, Is.EqualTo(4));
                Assert.That(totalBaseXp, Is.EqualTo(expectedTotalBaseXp));
                Assert.That(finalReceipt.FinalXp, Is.EqualTo(expectedTotalFinalXp));

                MetaProfileData persisted = store.LoadOrRecover(steamId).Profile;
                Assert.That(persisted.AccountXp, Is.EqualTo(expectedTotalFinalXp),
                    "Earlier wave flush + end-of-match commit must equal exact 1.5x total XP with zero double-counting.");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
