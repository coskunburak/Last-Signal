using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032_Wave15_Exfil_Siege_and_Endless_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S032_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string checksumTr = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string checksumEn = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Assert.IsNotNull(checksumEn);
                Assert.AreEqual(64, checksumEn.Length, "SHA-256 hex digest must be 64 characters.");
                Assert.AreEqual(checksumTr, checksumEn, "BalanceCatalog checksum must remain invariant across tr-TR and en-US.");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void S032_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");

            var quest = new CoopRelayQuestDomain(_catalog);
            quest.OnPowerActivated(currentWave: 15);
            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
                Assert.IsTrue(quest.TryCompleteRelayNode(i, currentWave: 15));

            Assert.AreEqual(RelayQuestStage.ExfilUnlocked, quest.Stage);
            Assert.IsTrue(quest.CanTriggerExfil(15));

            ExfilVoteState soloStart = quest.StartVote(15, initiatorSlot: 1, activePlayerCount: 1);
            Assert.AreEqual(ExfilVoteStatus.Accepted, soloStart.Status);
            Assert.AreEqual(RelayQuestStage.ExfilInProgress, quest.Stage);

            ExfilSiegeTickResult at60s = quest.TickExfilTimer(30.0f, remainingExfilZombies: 2);
            Assert.IsTrue(at60s.ShouldSpawnExfilSignalHusk);

            ExfilSiegeTickResult victory = quest.TickExfilTimer(60.0f, remainingExfilZombies: 0);
            Assert.AreEqual(ExfilTickOutcome.VictoryExfil, victory.Outcome);
            Assert.AreEqual(RelayQuestStage.ExfilCompleted, quest.Stage);
        }

        [Test]
        public void S032_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);
            var cmd = new CommandId(1, 1001L + 31);
            TransactionResult first = escrow.SpendSignalPoints(cmd, playerId, costSp: 250);
            TransactionResult second = escrow.SpendSignalPoints(cmd, playerId, costSp: 250);
            Assert.AreEqual(TransactionStatus.Success, first.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, second.Status,
                "Duplicate CommandId must never double-charge SP.");
        }
    }
}
