using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S031_Guided_Relay_Quest_State_Machine_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S031_BalanceCatalogChecksum_IsLocaleInvariant()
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
                Assert.AreEqual(checksumTr, checksumEn, "BalanceCatalog checksum must be invariant across tr-TR and en-US locales.");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void S031_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");

            var quest = new CoopRelayQuestDomain(_catalog);
            Assert.AreEqual(RelayQuestStage.AwaitPower, quest.Stage);
            Assert.AreEqual(TransactionStatus.PowerOffline, quest.TryStartRelayNode(new CommandId(1, 1), 0));

            quest.OnPowerActivated(currentWave: 1);
            Assert.AreEqual(RelayQuestStage.AlignNodes, quest.Stage);

            for (int node = 0; node < BalanceCatalog.RelayNodeCount; node++)
            {
                Assert.AreEqual(TransactionStatus.Committed, quest.TryStartRelayNode(new CommandId(1, 10 + node), node));
                RelayNodeTickResult tick = quest.TickDefense(BalanceCatalog.RelayDefenseDurationSeconds, livingPlayersInsideRing: 1, currentWave: 1);
                Assert.IsTrue(tick.CompletedThisTick);
                Assert.IsTrue(quest.IsNodeAligned(node));
            }

            Assert.AreEqual(RelayQuestStage.AwaitWave15, quest.Stage);
            Assert.IsFalse(quest.CanTriggerExfil(14));

            quest.OnWaveChanged(15);
            Assert.AreEqual(RelayQuestStage.ExfilUnlocked, quest.Stage);
            Assert.IsTrue(quest.CanTriggerExfil(15));
        }

        [Test]
        public void S031_EscrowIdempotency_AwardsRelaySpAndSalvageOncePerCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 500, isSoloMatch: false);
            escrow.RegisterPlayer(p2, startingSp: 500, isSoloMatch: false);

            var spCmd = new CommandId(0, 900001L);
            TransactionResult firstSp = escrow.AwardCombatAction(spCmd, p1, CombatRewardType.RelayQuestStep, doubleSignalActive: false);
            TransactionResult dupSp = escrow.AwardCombatAction(spCmd, p1, CombatRewardType.RelayQuestStep, doubleSignalActive: false);
            Assert.AreEqual(TransactionStatus.Success, firstSp.Status);
            Assert.AreEqual(BalanceCatalog.RelayRewardSp, firstSp.SignalPointsDelta);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, dupSp.Status,
                "Duplicate CommandId must never double-award Relay SP.");

            var salvageCmd = new CommandId(0, 900101L);
            TransactionResult firstSalvage = escrow.GrantSalvage(salvageCmd, p1, BalanceCatalog.RelayRewardSalvage);
            TransactionResult dupSalvage = escrow.GrantSalvage(salvageCmd, p1, BalanceCatalog.RelayRewardSalvage);
            Assert.AreEqual(TransactionStatus.Success, firstSalvage.Status);
            Assert.AreEqual(BalanceCatalog.RelayRewardSalvage, firstSalvage.SalvageDelta);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, dupSalvage.Status,
                "Duplicate CommandId must never double-award Relay Salvage.");
        }
    }
}
