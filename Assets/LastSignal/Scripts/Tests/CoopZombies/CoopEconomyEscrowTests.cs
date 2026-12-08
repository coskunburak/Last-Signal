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

        [Test]
        public void CommandIdGenerator_EmitsStrictlyMonotonicSequencesPerSlot_AndSupportsAdvanceAndReset()
        {
            var gen = new CoopCommandIdGenerator(defaultPlayerSlot: 2);
            CommandId p2a = gen.Next();
            CommandId p2b = gen.Next();
            CommandId p3a = gen.NextForSlot(3);
            CommandId p0a = gen.NextForSlot(0);

            Assert.That(p2a.PlayerSlot, Is.EqualTo(2));
            Assert.That(p2a.Sequence, Is.EqualTo(1L));
            Assert.That(p2b.PlayerSlot, Is.EqualTo(2));
            Assert.That(p2b.Sequence, Is.EqualTo(2L));
            Assert.That(p3a.PlayerSlot, Is.EqualTo(3));
            Assert.That(p3a.Sequence, Is.EqualTo(1L));
            Assert.That(p0a.PlayerSlot, Is.EqualTo(0));
            Assert.That(p0a.Sequence, Is.EqualTo(1L));

            gen.AdvanceMinimumSequence(2, 50L);
            CommandId p2c = gen.Next();
            Assert.That(p2c.Sequence, Is.EqualTo(51L));

            gen.ResetSlot(2);
            Assert.That(gen.PeekLastSequence(2), Is.EqualTo(0L));
            Assert.That(gen.Next().Sequence, Is.EqualTo(1L));
            Assert.That(gen.PeekLastSequence(3), Is.EqualTo(1L));
        }

        [Test]
        public void CommandId_TryCreate_HandlesBoundaryAndMalformedInputsWithoutThrowing()
        {
            Assert.That(CommandId.TryCreate(-1, 1L, out _), Is.False);
            Assert.That(CommandId.TryCreate(5, 1L, out _), Is.False);
            Assert.That(CommandId.TryCreate(1, 0L, out _), Is.False);
            Assert.That(CommandId.TryCreate(1, -10L, out _), Is.False);

            Assert.That(CommandId.TryCreate(0, 1L, out CommandId hostCmd), Is.True);
            Assert.That(hostCmd.IsValid, Is.True);

            Assert.That(CommandId.TryCreate(4, 999L, out CommandId p4Cmd), Is.True);
            Assert.That(p4Cmd.PlayerSlot, Is.EqualTo(4));
            Assert.That(p4Cmd.Sequence, Is.EqualTo(999L));
            Assert.That(default(CommandId).IsValid, Is.False);
        }

        [Test]
        public void IdempotentSalvageGrantAndSpend_RejectDuplicatesAndPreventNegativeOrOverflow()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 1000);

            var grantCmd = new CommandId(0, 101L);
            var g1 = escrow.GrantSalvage(grantCmd, p1, 150);
            var g2 = escrow.GrantSalvage(grantCmd, p1, 150);
            Assert.That(g1.Status, Is.EqualTo(TransactionStatus.Success));
            Assert.That(g2.Status, Is.EqualTo(TransactionStatus.DuplicateCommand));
            Assert.That(escrow.GetPlayer(p1).Salvage, Is.EqualTo(150));

            var spendCmd = new CommandId(1, 1L);
            var s1 = escrow.SpendSalvage(spendCmd, p1, 100);
            var s2 = escrow.SpendSalvage(spendCmd, p1, 100);
            var sTooMuch = escrow.SpendSalvage(new CommandId(1, 2L), p1, 100);
            Assert.That(s1.Succeeded, Is.True);
            Assert.That(s2.Status, Is.EqualTo(TransactionStatus.DuplicateCommand));
            Assert.That(sTooMuch.Status, Is.EqualTo(TransactionStatus.InsufficientFunds));
            Assert.That(escrow.GetPlayer(p1).Salvage, Is.EqualTo(50));

            var overflowGrant = escrow.GrantSalvage(new CommandId(0, 102L), p1, int.MaxValue);
            Assert.That(overflowGrant.Succeeded, Is.True);
            Assert.That(escrow.GetPlayer(p1).Salvage, Is.EqualTo(int.MaxValue));
            Assert.That(escrow.ValidateZeroNegativeBalances(), Is.True);
        }

        [Test]
        public void AllEscrowTransactions_RejectDuplicateCommandWithDuplicateCommandStatus_AndRejectNonPositiveSequence()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 25000, isSoloMatch: true);
            escrow.GrantSalvage(new CommandId(0, 1L), p1, 5000);

            Assert.That(escrow.SpendSignalPoints(default(CommandId), p1, 100).Status, Is.EqualTo(TransactionStatus.InvalidState));

            var gen = new CoopCommandIdGenerator(1);
            CommandId pwrCmd = gen.Next();
            Assert.That(escrow.ActivatePowerGrid(pwrCmd, p1).Status, Is.EqualTo(TransactionStatus.Success));
            Assert.That(escrow.ActivatePowerGrid(pwrCmd, p1).Status, Is.EqualTo(TransactionStatus.DuplicateCommand));

            CommandId perkCmd = gen.Next();
            Assert.That(escrow.PurchasePerk(perkCmd, p1, PerkType.VanguardRig).Status, Is.EqualTo(TransactionStatus.Success));
            Assert.That(escrow.PurchasePerk(perkCmd, p1, PerkType.VanguardRig).Status, Is.EqualTo(TransactionStatus.DuplicateCommand));

            CommandId ocCmd = gen.Next();
            Assert.That(escrow.PurchaseOverclock(ocCmd, p1, OverclockTier.Tier1).Status, Is.EqualTo(TransactionStatus.Success));
            Assert.That(escrow.PurchaseOverclock(ocCmd, p1, OverclockTier.Tier1).Status, Is.EqualTo(TransactionStatus.DuplicateCommand));

            CommandId modCmd = gen.Next();
            Assert.That(escrow.PurchaseAmmoMod(modCmd, p1, AmmoModType.CryoSlow).Status, Is.EqualTo(TransactionStatus.Success));
            Assert.That(escrow.PurchaseAmmoMod(modCmd, p1, AmmoModType.CryoSlow).Status, Is.EqualTo(TransactionStatus.DuplicateCommand));

            CommandId trapCmd = gen.Next();
            Assert.That(escrow.ActivateArenaTrap(trapCmd, p1, powerSurgeActive: false).Status, Is.EqualTo(TransactionStatus.Success));
            Assert.That(escrow.ActivateArenaTrap(trapCmd, p1, powerSurgeActive: false).Status, Is.EqualTo(TransactionStatus.DuplicateCommand));

            CommandId decoyCmd = gen.Next();
            Assert.That(escrow.CraftNoiseDecoy(decoyCmd, p1).Status, Is.EqualTo(TransactionStatus.Success));
            Assert.That(escrow.CraftNoiseDecoy(decoyCmd, p1).Status, Is.EqualTo(TransactionStatus.DuplicateCommand));

            Assert.That(escrow.TotalDuplicateCommandsRejected, Is.EqualTo(6L));
            Assert.That(escrow.ValidateZeroNegativeBalances(), Is.True);
        }

        [Test]
        public void AuthoritativeLedgerSnapshot_RoundTripsViaBinaryCodec_AndRejectsStaleRevisionsOnClient()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            var clientEscrow = new CoopEconomyEscrow(catalog);

            for (int slot = 1; slot <= 4; slot++)
            {
                var pid = new MatchPlayerId(slot);
                hostEscrow.RegisterPlayer(pid, startingSp: 3000 * slot, isSoloMatch: false);
                hostEscrow.GrantSalvage(new CommandId(0, slot), pid, 100 * slot);
            }

            Assert.That(hostEscrow.ActivatePowerGrid(new CommandId(1, 1L), new MatchPlayerId(1)).Succeeded, Is.True);
            Assert.That(hostEscrow.PurchasePerk(new CommandId(2, 1L), new MatchPlayerId(2), PerkType.QuickHands).Succeeded, Is.True);
            Assert.That(hostEscrow.PurchaseOverclock(new CommandId(3, 1L), new MatchPlayerId(3), OverclockTier.Tier1).Succeeded, Is.True);

            var snapshots = new CoopReplicatedPlayerLedger[4];
            int count = hostEscrow.CaptureAllPlayerLedgerSnapshots(snapshots);
            Assert.That(count, Is.EqualTo(4));

            byte[] wire = new byte[CoopTransportFrameCodec.MaxEconomyLedgerSyncBodyBytes];
            CoopTransportFrameCodec.EncodeEconomyLedgerSyncBody(
                hostEscrow.PowerGridOnline,
                hostEscrow.LedgerRevision,
                snapshots,
                wire,
                out int written);
            Assert.That(written, Is.LessThanOrEqualTo(CoopTransportFrameCodec.MaxEconomyLedgerSyncBodyBytes));

            var decoded = new CoopReplicatedPlayerLedger[4];
            bool ok = CoopTransportFrameCodec.TryDecodeEconomyLedgerSyncBody(
                new System.ReadOnlySpan<byte>(wire, 0, written),
                decoded,
                out int decodedCount,
                out bool decodedPower,
                out uint decodedRevision);
            Assert.That(ok, Is.True);
            Assert.That(decodedCount, Is.EqualTo(4));
            Assert.That(decodedPower, Is.True);
            Assert.That(decodedRevision, Is.EqualTo(hostEscrow.LedgerRevision));

            for (int i = 0; i < decodedCount; i++)
                Assert.That(clientEscrow.ApplyAuthoritativeLedgerSnapshot(in decoded[i]), Is.True);

            Assert.That(clientEscrow.PowerGridOnline, Is.True);
            Assert.That(clientEscrow.GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.QuickHands), Is.True);
            Assert.That(clientEscrow.GetPlayer(new MatchPlayerId(3)).WeaponOverclockTier, Is.EqualTo(OverclockTier.Tier1));
            Assert.That(clientEscrow.GetPlayer(new MatchPlayerId(4)).SignalPoints, Is.EqualTo(12000));
            Assert.That(clientEscrow.GetPlayer(new MatchPlayerId(4)).Salvage, Is.EqualTo(400));

            // Stale older revision must be rejected without mutating client state
            var stale = new CoopReplicatedPlayerLedger(
                playerSlot: 4,
                signalPoints: 99999,
                salvage: 99999,
                barricadeSpEarnedThisWave: 0,
                activePerksMask: 0,
                maxPerkSlots: BalanceCatalog.DefaultMaxPerkSlots,
                weaponOverclockTier: 0,
                weaponAmmoMod: 0,
                noiseDecoyCharges: 0,
                lethalTypeAndCharges: 0,
                selfReviveChargesAndTotal: 0,
                stateFlags: CoopReplicatedPlayerLedger.FlagRegistered,
                ledgerRevision: decodedRevision - 1u);
            Assert.That(clientEscrow.ApplyAuthoritativeLedgerSnapshot(in stale), Is.False);
            Assert.That(clientEscrow.GetPlayer(new MatchPlayerId(4)).SignalPoints, Is.EqualTo(12000));
        }

        [Test]
        public void Simultaneous4Client_DoorAndSupplyBoxRace_ChargesExactlyOneWinner_ZeroDoubleCharges()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var box = new CoopSupplyBoxService(catalog, escrow, seed: 2026);
            box.ConfigureAnchors(totalAnchorCount: 3, initialAnchorIndex: 0);

            var loadouts = new CoopWeaponLoadout[4];
            var generators = new CoopCommandIdGenerator[4];
            for (int i = 0; i < 4; i++)
            {
                var pid = new MatchPlayerId(i + 1);
                escrow.RegisterPlayer(pid, startingSp: 3000, isSoloMatch: false);
                loadouts[i] = new CoopWeaponLoadout(catalog);
                generators[i] = new CoopCommandIdGenerator(i + 1);
            }

            // Simultaneous 4-client click race on the same Zone Door (1000 SP)
            var northDoor = new ZoneId("zone_north_yard");
            int doorWinners = 0;
            for (int i = 0; i < 4; i++)
            {
                var pid = new MatchPlayerId(i + 1);
                var tx = escrow.UnlockZoneDoor(generators[i].Next(), pid, northDoor, 1000);
                if (tx.Succeeded)
                    doorWinners++;
                else
                    Assert.That(tx.Status, Is.EqualTo(TransactionStatus.ZoneAlreadyUnlocked));
            }
            Assert.That(doorWinners, Is.EqualTo(1));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(1)).SignalPoints, Is.EqualTo(2000));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(2)).SignalPoints, Is.EqualTo(3000));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(3)).SignalPoints, Is.EqualTo(3000));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(4)).SignalPoints, Is.EqualTo(3000));

            // Simultaneous 4-client click race on Mystery Supply Box (950 SP)
            int boxWinners = 0;
            for (int i = 0; i < 4; i++)
            {
                var pid = new MatchPlayerId(i + 1);
                SupplyBoxBeginRollResult roll = box.TryBeginRoll(
                    generators[i].Next(),
                    pid,
                    loadouts[i],
                    unlockedAnchorCount: 1);
                if (roll.Succeeded)
                    boxWinners++;
                else
                    Assert.That(roll.Status, Is.EqualTo(TransactionStatus.InvalidState));
            }
            Assert.That(boxWinners, Is.EqualTo(1));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(1)).SignalPoints, Is.EqualTo(1050));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(2)).SignalPoints, Is.EqualTo(3000));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(3)).SignalPoints, Is.EqualTo(3000));
            Assert.That(escrow.GetPlayer(new MatchPlayerId(4)).SignalPoints, Is.EqualTo(3000));
            Assert.That(escrow.ValidateZeroNegativeBalances(), Is.True);
        }

        [Test]
        public void HighVolumeInterleavedTransactions_EnforceZeroNegativeBalancesAcrossAll4Slots()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var generators = new CoopCommandIdGenerator[4];

            for (int i = 0; i < 4; i++)
            {
                var pid = new MatchPlayerId(i + 1);
                escrow.RegisterPlayer(pid, startingSp: 1200, isSoloMatch: false);
                generators[i] = new CoopCommandIdGenerator(i + 1);
            }

            escrow.ActivatePowerGrid(generators[0].Next(), new MatchPlayerId(1), costSp: 1200);
            Assert.That(escrow.GetPlayer(new MatchPlayerId(1)).SignalPoints, Is.EqualTo(0));

            long expectedDuplicates = 0L;
            for (int round = 0; round < 20; round++)
            {
                for (int i = 0; i < 4; i++)
                {
                    var pid = new MatchPlayerId(i + 1);
                    CommandId cmd = generators[i].Next();
                    TransactionResult first = escrow.SpendSignalPoints(cmd, pid, 400);
                    TransactionResult replay = escrow.SpendSignalPoints(cmd, pid, 400);
                    if (first.Succeeded)
                    {
                        Assert.That(replay.Status, Is.EqualTo(TransactionStatus.DuplicateCommand));
                        expectedDuplicates++;
                    }
                    else
                    {
                        Assert.That(first.Status, Is.EqualTo(TransactionStatus.InsufficientFunds));
                        Assert.That(replay.Status, Is.EqualTo(TransactionStatus.InsufficientFunds));
                    }
                    escrow.PurchasePerk(generators[i].Next(), pid, PerkType.QuickHands);
                    escrow.SpendSalvage(generators[i].Next(), pid, 50);
                }
            }

            Assert.That(escrow.ValidateZeroNegativeBalances(), Is.True);
            Assert.That(expectedDuplicates, Is.EqualTo(9L));
            Assert.That(escrow.TotalDuplicateCommandsRejected, Is.EqualTo(expectedDuplicates));
        }
    }
}
