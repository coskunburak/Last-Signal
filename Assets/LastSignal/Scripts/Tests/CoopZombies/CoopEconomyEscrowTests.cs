using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class CoopEconomyEscrowTests
    {
        [Test]
        public void DuplicateCommandId_IsIgnoredWithZeroDoubleSpend()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 2000);

            var zoneNorth = new ZoneId("zone_north_market");
            var cmd = new CommandId(1, 1001);

            var first = escrow.UnlockZoneDoor(cmd, p1, zoneNorth, costSp: 750);
            var replay = escrow.UnlockZoneDoor(cmd, p1, zoneNorth, costSp: 750);

            Assert.That(first.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(replay.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(escrow.GetPlayer(p1).SignalPoints, Is.EqualTo(1250));
        }

        [Test]
        public void BarricadeRepair_Enforces150SpWaveCapWhileAllowingPhysicalRepair()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 0);

            var win1 = new SocketId("win_01");
            var win2 = new SocketId("win_02");
            escrow.RegisterBarricade(win1, initialPlanks: 0);
            escrow.RegisterBarricade(win2, initialPlanks: 0);

            long seq = 1;
            // 6 planks on win1 + 4 planks on win2 = 10 repairs -> 150 SP cap
            for (int i = 0; i < 6; i++)
                Assert.That(escrow.RepairBarricade(new CommandId(1, seq++), p1, win1).SignalPointsDelta, Is.EqualTo(15));
            for (int i = 0; i < 4; i++)
                Assert.That(escrow.RepairBarricade(new CommandId(1, seq++), p1, win2).SignalPointsDelta, Is.EqualTo(15));

            Assert.That(escrow.GetPlayer(p1).SignalPoints, Is.EqualTo(150));

            // 11th plank repair still physically repairs win2 to 5 planks, but awards 0 SP
            var capped = escrow.RepairBarricade(new CommandId(1, seq++), p1, win2);
            Assert.That(capped.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(capped.SignalPointsDelta, Is.EqualTo(0));
            Assert.That(escrow.GetBarricadePlanks(win2), Is.EqualTo(5));

            // New wave resets cap
            escrow.OnNewWave();
            var nextWave = escrow.RepairBarricade(new CommandId(1, seq++), p1, win2);
            Assert.That(nextWave.SignalPointsDelta, Is.EqualTo(15));
            Assert.That(escrow.GetBarricadePlanks(win2), Is.EqualTo(6));
        }

        [Test]
        public void OverclockAndPerks_RequirePowerAndRollbackAtomicallyWhenSalvageShort()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 10000);
            escrow.GrantSalvage(p1, 20); // Short of 50 Salvage needed for Tier 1

            // Power is offline
            var perkOffline = escrow.PurchasePerk(new CommandId(1, 1), p1, PerkType.QuickHands);
            Assert.That(perkOffline.Status, Is.EqualTo(TransactionStatus.PowerOffline));

            // Activate power (1500 SP -> 8500 left)
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 2), p1).Succeeded, Is.True);

            // Overclock fails atomically without deducting SP
            var ocFail = escrow.PurchaseOverclock(new CommandId(1, 3), p1, OverclockTier.Tier1);
            Assert.That(ocFail.Status, Is.EqualTo(TransactionStatus.InsufficientFunds));
            Assert.That(escrow.GetPlayer(p1).SignalPoints, Is.EqualTo(8500));
            Assert.That(escrow.GetPlayer(p1).Salvage, Is.EqualTo(20));
            Assert.That(escrow.GetPlayer(p1).WeaponOverclockTier, Is.EqualTo(OverclockTier.Tier0));

            // Grant salvage and succeed
            escrow.GrantSalvage(p1, 40); // 60 Salvage total
            var ocOk = escrow.PurchaseOverclock(new CommandId(1, 4), p1, OverclockTier.Tier1);
            Assert.That(ocOk.Succeeded, Is.True);
            Assert.That(escrow.GetPlayer(p1).SignalPoints, Is.EqualTo(6000));
            Assert.That(escrow.GetPlayer(p1).Salvage, Is.EqualTo(10));
            Assert.That(escrow.GetPlayer(p1).WeaponOverclockTier, Is.EqualTo(OverclockTier.Tier1));
        }

        [Test]
        public void DownedTimer_PreservesPerksUnder15sThenDecaysOnePer10sUntilBleedout()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 20000);
            escrow.RegisterPlayer(p2, startingSp: 500);
            escrow.ActivatePowerGrid(new CommandId(1, 1), p1);

            escrow.PurchasePerk(new CommandId(1, 2), p1, PerkType.VanguardRig);
            escrow.PurchasePerk(new CommandId(1, 3), p1, PerkType.QuickHands);
            escrow.PurchasePerk(new CommandId(1, 4), p1, PerkType.DeadEye);
            Assert.That(escrow.GetPlayer(p1).ActivePerks.Count, Is.EqualTo(3));

            escrow.EnterDownedState(p1);
            escrow.TickDownedState(p1, 14f);
            Assert.That(escrow.GetPlayer(p1).ActivePerks.Count, Is.EqualTo(3));

            // Crossing 15s decays 1st perk
            escrow.TickDownedState(p1, 2f); // 16s
            Assert.That(escrow.GetPlayer(p1).ActivePerks.Count, Is.EqualTo(2));

            // Crossing 25s decays 2nd perk
            escrow.TickDownedState(p1, 10f); // 26s
            Assert.That(escrow.GetPlayer(p1).ActivePerks.Count, Is.EqualTo(1));

            // P2 revives P1 at 26s -> P1 keeps remaining 1 perk, P2 gets +150 SP
            var rev = escrow.RevivePlayer(new CommandId(2, 1), p2, p1);
            Assert.That(rev.Succeeded, Is.True);
            Assert.That(escrow.GetPlayer(p1).IsDowned, Is.False);
            Assert.That(escrow.GetPlayer(p1).ActivePerks.Count, Is.EqualTo(1));
            Assert.That(escrow.GetPlayer(p2).SignalPoints, Is.EqualTo(650));

            // Re-down and let bleed out past 45s -> Dead & 0 perks
            escrow.EnterDownedState(p1);
            escrow.TickDownedState(p1, 46f);
            Assert.That(escrow.GetPlayer(p1).IsDead, Is.True);
            Assert.That(escrow.GetPlayer(p1).ActivePerks.Count, Is.EqualTo(0));
        }
    }
}
