using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034_Production_UGUI_HUD_and_Scoreboard_VerificationTests
    {
        [Test]
        public void PlayerMatchLedger_ScoreboardCounters_TrackAndResetCleanly()
        {
            var escrow = new CoopEconomyEscrow(BalanceCatalog.CreateDefaultV2());
            PlayerMatchLedger ledger = escrow.RegisterPlayer(new MatchPlayerId(1), startingSp: 500);

            Assert.That(ledger.Kills, Is.EqualTo(0));
            Assert.That(ledger.Headshots, Is.EqualTo(0));
            Assert.That(ledger.Revives, Is.EqualTo(0));
            Assert.That(ledger.PingMs, Is.EqualTo(0));

            ledger.RecordKill(isHeadshot: false);
            ledger.RecordKill(isHeadshot: true);
            ledger.RecordKill(isHeadshot: true);
            ledger.RecordRevive();
            ledger.SetPingMs(42);

            Assert.That(ledger.Kills, Is.EqualTo(3));
            Assert.That(ledger.Headshots, Is.EqualTo(2));
            Assert.That(ledger.Revives, Is.EqualTo(1));
            Assert.That(ledger.PingMs, Is.EqualTo(42));

            ledger.SetPingMs(-15);
            Assert.That(ledger.PingMs, Is.EqualTo(0));

            ledger.Reset(500);
            Assert.That(ledger.Kills, Is.EqualTo(0));
            Assert.That(ledger.Headshots, Is.EqualTo(0));
            Assert.That(ledger.Revives, Is.EqualTo(0));
            Assert.That(ledger.PingMs, Is.EqualTo(0));
        }

        [Test]
        public void FiveStageReloadEnum_MatchesProductionHudBarContract()
        {
            Assert.That((int)MechanicalReloadStage.Ready, Is.EqualTo(0));
            Assert.That((int)MechanicalReloadStage.ReserveLocked, Is.EqualTo(1));
            Assert.That((int)MechanicalReloadStage.MagOut, Is.EqualTo(2));
            Assert.That((int)MechanicalReloadStage.MagIn, Is.EqualTo(3));
            Assert.That((int)MechanicalReloadStage.Chambered, Is.EqualTo(4));
        }

        [Test]
        public void PowerUpFeedbackDomain_LowTimeBlinkAlpha_StaysInValidRange()
        {
            float normalAlpha = PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(15f, 1.0f, reducedFlash: false);
            float lowAlpha = PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(2.0f, 1.25f, reducedFlash: false);
            float reducedAlpha = PowerUpFeedbackDomain.ComputeLowTimeBlinkAlpha(2.0f, 1.25f, reducedFlash: true);

            Assert.That(normalAlpha, Is.InRange(0f, 1f));
            Assert.That(lowAlpha, Is.InRange(0f, 1f));
            Assert.That(reducedAlpha, Is.InRange(0f, 1f));
        }

        [Test]
        public void MaxPlayers_IsFour_ForSquadCardsAndScoreboard()
        {
            Assert.That(CoopSnapshotCodec.MaxPlayers, Is.EqualTo(4));
        }
    }
}
