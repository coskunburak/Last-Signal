using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S030_MPPM_4P_Stress_Test_and_G2_Signoff_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "219584014da2dc587b17fa50c609156c03da33a2e28ee814218f9d573c94c52a";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S030_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;

            try
            {
                var trCulture = new CultureInfo("tr-TR");
                Thread.CurrentThread.CurrentCulture = trCulture;
                Thread.CurrentThread.CurrentUICulture = trCulture;
                CatalogChecksum trChecksum = _catalog.ComputeChecksum();

                var enCulture = new CultureInfo("en-US");
                Thread.CurrentThread.CurrentCulture = enCulture;
                Thread.CurrentThread.CurrentUICulture = enCulture;
                CatalogChecksum enChecksum = _catalog.ComputeChecksum();

                Assert.IsNotNull(trChecksum.Hex);
                Assert.AreEqual(64, trChecksum.Hex.Length, "SHA-256 hex digest must be 64 characters.");
                Assert.AreEqual(trChecksum.Hex, enChecksum.Hex);
                Assert.AreEqual(ExpectedBalanceChecksum, trChecksum.Hex);
                Assert.AreEqual(CoopG2GateThresholds.ExpectedBalanceCatalogChecksumHex, trChecksum.Hex);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void S030_CoreInvariant_EnforcesRequirements()
        {
            Assert.AreEqual(40, WaveDirectorDomain.MaxActiveCap);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap for 4P must never exceed 40.");

            Assert.AreEqual(80.0, CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond, 1e-6);
            Assert.AreEqual(531, CoopG2GateThresholds.MaxSnapshotWithHealthBytes);
            Assert.AreEqual(200f, CoopG2GateThresholds.MaxLagCompRewindMs, 1e-4f);
            Assert.AreEqual(20, CoopG2GateThresholds.TargetSoakWaves);
            Assert.AreEqual(3, CoopG2GateThresholds.MaxLateJoinWave);

            Assembly domainAsm = typeof(CoopG2CertificationEvaluator).Assembly;
            AssemblyName[] refs = domainAsm.GetReferencedAssemblies();
            for (int i = 0; i < refs.Length; i++)
            {
                string name = refs[i].Name ?? string.Empty;
                Assert.IsFalse(name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase),
                    "Pure C# Domain assembly must not reference UnityEngine.");
                Assert.IsFalse(name.StartsWith("UnityEditor", StringComparison.OrdinalIgnoreCase),
                    "Pure C# Domain assembly must not reference UnityEditor.");
                Assert.IsFalse(name.StartsWith("Unity.Netcode", StringComparison.OrdinalIgnoreCase),
                    "Pure C# Domain assembly must not reference Unity.Netcode.");
            }
        }

        [Test]
        public void S030_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            var p3 = new MatchPlayerId(3);
            var p4 = new MatchPlayerId(4);

            escrow.RegisterPlayer(p1, startingSp: 2500, isSoloMatch: false);
            escrow.RegisterPlayer(p2, startingSp: 2000, isSoloMatch: false);
            escrow.RegisterPlayer(p3, startingSp: 2000, isSoloMatch: false);
            escrow.RegisterPlayer(p4, startingSp: 2000, isSoloMatch: false);

            var spendCmd = new CommandId(playerSlot: 1, sequence: 3001L);
            TransactionResult spend1 = escrow.SpendSignalPoints(spendCmd, p1, costSp: 500);
            TransactionResult spend2 = escrow.SpendSignalPoints(spendCmd, p1, costSp: 500);
            Assert.AreEqual(TransactionStatus.Committed, spend1.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, spend2.Status);
            Assert.AreEqual(2000, escrow.GetPlayer(p1).SignalPoints);

            // 4-player concurrent race on the same zone door: only 1 player pays, 3 get ZoneAlreadyUnlocked
            var doorZone = new ZoneId("north_yard");
            const int doorCostSp = 1000;

            TransactionResult r1 = escrow.UnlockZoneDoor(new CommandId(1, 3002L), p1, doorZone, doorCostSp);
            TransactionResult r2 = escrow.UnlockZoneDoor(new CommandId(2, 3002L), p2, doorZone, doorCostSp);
            TransactionResult r3 = escrow.UnlockZoneDoor(new CommandId(3, 3002L), p3, doorZone, doorCostSp);
            TransactionResult r4 = escrow.UnlockZoneDoor(new CommandId(4, 3002L), p4, doorZone, doorCostSp);

            Assert.AreEqual(TransactionStatus.Committed, r1.Status);
            Assert.AreEqual(-doorCostSp, r1.SignalPointsDelta);
            Assert.AreEqual(TransactionStatus.ZoneAlreadyUnlocked, r2.Status);
            Assert.AreEqual(TransactionStatus.ZoneAlreadyUnlocked, r3.Status);
            Assert.AreEqual(TransactionStatus.ZoneAlreadyUnlocked, r4.Status);

            Assert.AreEqual(1000, escrow.GetPlayer(p1).SignalPoints);
            Assert.AreEqual(2000, escrow.GetPlayer(p2).SignalPoints);
            Assert.AreEqual(2000, escrow.GetPlayer(p3).SignalPoints);
            Assert.AreEqual(2000, escrow.GetPlayer(p4).SignalPoints);
            Assert.AreEqual(1L, escrow.TotalDuplicateCommandsRejected);
            Assert.IsTrue(escrow.ValidateZeroNegativeBalances());
        }

        [Test]
        public void S030_WP01_Wave1To20_FourPlayerSoak_CompletesZeroSoftlockWithAllArchetypesAndBosses()
        {
            var director = new WaveDirectorDomain(_catalog, playerCount: 4);
            director.StartMatch(playerCount: 4);

            var distinctArchetypes = new HashSet<ZombieArchetype>();
            var activeIds = new List<int>(WaveDirectorDomain.MaxActiveCap);
            int blackoutWavesCleared = 0;
            int totalBossesSpawned = 0;
            int maxObservedActive = 0;
            bool requeueExercised = false;

            for (int wave = 1; wave <= CoopG2GateThresholds.TargetSoakWaves; wave++)
            {
                director.BeginNextWave();
                Assert.AreEqual(wave, director.CurrentWave);

                bool expectedBlackout = (wave % 5) == 0;
                Assert.AreEqual(expectedBlackout, director.IsBlackoutWave);

                int waveBosses = 0;
                WaveClearReward? waveReward = null;
                int safetyTicks = 0;

                while (director.RemainingTotal > 0)
                {
                    Assert.Less(safetyTicks++, 10000, $"Wave {wave} exceeded safety tick limit (softlock).");

                    while (director.TrySpawnNext(out int entityId, out QueuedZombieEntry entry))
                    {
                        Assert.LessOrEqual(director.ActiveCount, WaveDirectorDomain.MaxActiveCap,
                            "Active zombies must never exceed MaxActiveCap (40).");

                        if (director.ActiveCount > maxObservedActive)
                            maxObservedActive = director.ActiveCount;

                        distinctArchetypes.Add(entry.Archetype);

                        if (entry.Archetype == ZombieArchetype.SignalHusk && !entry.IsRequeued)
                        {
                            waveBosses++;
                            totalBossesSpawned++;
                        }

                        if (!requeueExercised && wave == 7 && activeIds.Count == 0)
                        {
                            Assert.IsTrue(director.RequeueStrandedZombie(
                                entityId,
                                entry.Archetype,
                                entry.InitialHealth * 0.5f));
                            Assert.AreEqual(1, director.RequeuedPendingCount);
                            requeueExercised = true;
                            continue;
                        }

                        activeIds.Add(entityId);
                    }

                    for (int i = 0; i < activeIds.Count; i++)
                    {
                        if (director.RegisterZombieKilled(activeIds[i], out WaveClearReward? reward) && reward.HasValue)
                            waveReward = reward;
                    }
                    activeIds.Clear();
                }

                Assert.AreEqual(0, director.RemainingTotal, $"Wave {wave} must end with zero remaining zombies.");
                Assert.AreEqual(MatchPhase.Intermission, director.Phase, $"Wave {wave} must transition to Intermission.");
                Assert.IsTrue(waveReward.HasValue, $"Wave {wave} must emit a WaveClearReward.");
                Assert.AreEqual(wave, waveReward.Value.ClearedWave);

                if (expectedBlackout)
                {
                    blackoutWavesCleared++;
                    Assert.IsTrue(waveReward.Value.WasBlackoutWave);
                    Assert.IsTrue(waveReward.Value.GrantMaxAmmo);
                    Assert.AreEqual(100, waveReward.Value.BonusSalvagePerPlayer);
                }
                else
                {
                    Assert.IsFalse(waveReward.Value.WasBlackoutWave);
                    Assert.AreEqual(0, waveReward.Value.BonusSalvagePerPlayer);
                }

                if (wave == 10 || wave == 15)
                    Assert.AreEqual(1, waveBosses, $"Wave {wave} must spawn exactly 1 SignalHusk boss.");
                else if (wave == 20)
                    Assert.AreEqual(2, waveBosses, "Wave 20 must spawn exactly 2 SignalHusk bosses.");
                else
                    Assert.AreEqual(0, waveBosses, $"Wave {wave} must not spawn SignalHusk bosses.");
            }

            Assert.IsTrue(requeueExercised, "Mid-run RequeueStrandedZombie must be exercised.");
            Assert.AreEqual(6, distinctArchetypes.Count, "All 6 zombie archetypes must appear across W1..W20.");
            Assert.AreEqual(4, blackoutWavesCleared, "Waves 5, 10, 15, 20 must be Blackout waves.");
            Assert.AreEqual(4, totalBossesSpawned, "W10 (1) + W15 (1) + W20 (2) = 4 SignalHusk bosses total.");
            Assert.LessOrEqual(maxObservedActive, WaveDirectorDomain.MaxActiveCap);
        }

        [Test]
        public void S030_WP02_BandwidthLedger_FourPlayersFortyZombies_Meets80KbpsBudget_AndFlagsOverBudget()
        {
            var ledger = new CoopNetworkBandwidthLedger();
            var players = BuildSyntheticPlayers(4);
            var zombies = BuildSyntheticZombies(40);
            byte[] snapBuf = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            byte[] inputBuf = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            var inputFrames = new CoopMovementInputFrame[CoopMovementInputPacketCodec.MaxFramesPerPacket];
            byte[] hbBuf = new byte[CoopTransportFrameCodec.HeartbeatFrameBytes];
            byte[] cmdBuf = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            Span<byte> spendBody = stackalloc byte[4];

            const double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;
            const int totalTicks = 300; // 10s at 30 Hz

            for (int tick = 1; tick <= totalTicks; tick++)
            {
                ledger.AdvanceTime(dt);

                CoopSnapshotCodec.EncodeSnapshotWithHealth(
                    (uint)tick,
                    players,
                    zombies,
                    new Span<byte>(snapBuf),
                    out int snapBytes);
                Assert.AreEqual(531, snapBytes);

                // Host broadcasts snapshot to 3 remote clients (slots 2..4) and local mirror
                for (int remoteSlot = 2; remoteSlot <= 4; remoteSlot++)
                    ledger.RecordHostTx(CoopBandwidthChannel.Snapshot, snapBytes);

                for (int slot = 1; slot <= 4; slot++)
                {
                    ledger.RecordClientRx(slot, CoopBandwidthChannel.Snapshot, snapBytes);

                    uint baseTick = (uint)Math.Max(1, tick - 2);
                    inputFrames[0] = new CoopMovementInputFrame(baseTick, 0.5f, 1.0f, 45f, -2f, CoopMovementInputFlags.Sprint);
                    inputFrames[1] = new CoopMovementInputFrame(baseTick + 1u, 0.5f, 1.0f, 46f, -2f, CoopMovementInputFlags.Sprint);
                    inputFrames[2] = new CoopMovementInputFrame(baseTick + 2u, 0.5f, 1.0f, 47f, -2f, CoopMovementInputFlags.Sprint);

                    int frameCount = tick >= 3 ? 3 : tick;
                    Assert.IsTrue(CoopMovementInputPacketCodec.TryEncodePacket(
                        (byte)slot,
                        new ReadOnlySpan<CoopMovementInputFrame>(inputFrames, 0, frameCount),
                        new Span<byte>(inputBuf),
                        out int inputBytes));

                    ledger.RecordClientTx(slot, CoopBandwidthChannel.MovementInput, inputBytes);
                    ledger.RecordHostRx(CoopBandwidthChannel.MovementInput, inputBytes);
                }

                // Periodic reliable commands every 15 ticks (~2 Hz)
                if (tick % 15 == 0)
                {
                    CoopTransportFrameCodec.EncodeEscrowSpendBody(250, spendBody, out int bodyLen);
                    CoopTransportFrameCodec.EncodeCommandEnvelope(
                        CoopReliableCommandKind.EscrowSpend,
                        playerSlot: 2,
                        sequence: tick,
                        spendBody.Slice(0, bodyLen),
                        new Span<byte>(cmdBuf),
                        out int cmdBytes);

                    ledger.RecordClientTx(2, CoopBandwidthChannel.ReliableCommand, cmdBytes);
                    ledger.RecordHostRx(CoopBandwidthChannel.ReliableCommand, cmdBytes);
                    ledger.RecordHostTx(CoopBandwidthChannel.ReliableCommand, cmdBytes);
                    ledger.RecordClientRx(2, CoopBandwidthChannel.ReliableCommand, cmdBytes);
                }

                // Heartbeats at 1 Hz (every 30 ticks)
                if (tick % 30 == 0)
                {
                    var hb = new CoopTransportHeartbeatFrame(
                        senderSlot: 1,
                        sequence: (uint)(tick / 30),
                        tick: tick,
                        elapsedSeconds: (float)(tick * dt),
                        isFromHost: true,
                        isAck: false);
                    CoopTransportFrameCodec.EncodeHeartbeat(in hb, new Span<byte>(hbBuf), out int hbBytes);

                    for (int remoteSlot = 2; remoteSlot <= 4; remoteSlot++)
                    {
                        ledger.RecordHostTx(CoopBandwidthChannel.Heartbeat, hbBytes);
                        ledger.RecordClientRx(remoteSlot, CoopBandwidthChannel.Heartbeat, hbBytes);
                        ledger.RecordClientTx(remoteSlot, CoopBandwidthChannel.Heartbeat, hbBytes);
                        ledger.RecordHostRx(CoopBandwidthChannel.Heartbeat, hbBytes);
                    }
                }
            }

            CoopNetworkBandwidthSnapshot snap = ledger.BuildSnapshot();
            Assert.LessOrEqual(snap.MaxSnapshotPayloadBytes, CoopG2GateThresholds.MaxSnapshotWithHealthBytes);
            Assert.AreEqual(531, snap.MaxSnapshotPayloadBytes);
            Assert.LessOrEqual(snap.HostAverageKilobytesPerSecond, 80.0);
            Assert.LessOrEqual(snap.HostPeakRollingKilobytesPerSecond, 80.0);
            Assert.LessOrEqual(snap.PeakClientCombinedKilobytesPerSecond, 80.0);
            Assert.IsTrue(snap.Meets80KbpsBudget);

            string json = snap.ToJsonInvariant("S030", 130f, 12f, 0.02f, 4);
            StringAssert.Contains("\"meets80KbpsBudget\": true", json);

            // Guard checks: NaN, negative values, and out-of-range slots must be ignored cleanly
            double elapsedBeforeInvalid = ledger.ElapsedSeconds;
            ledger.AdvanceTime(double.NaN);
            ledger.AdvanceTime(double.PositiveInfinity);
            ledger.AdvanceTime(-1.0);
            Assert.AreEqual(elapsedBeforeInvalid, ledger.ElapsedSeconds, 1e-9);

            ledger.RecordHostTx(CoopBandwidthChannel.Snapshot, -100);
            ledger.RecordClientTx(0, CoopBandwidthChannel.MovementInput, 42);
            ledger.RecordClientTx(5, CoopBandwidthChannel.MovementInput, 42);
            ledger.RecordClientRx(0, CoopBandwidthChannel.Snapshot, 531);
            ledger.RecordClientRx(5, CoopBandwidthChannel.Snapshot, 531);
            Assert.AreEqual(0.0, ledger.GetClientTxKilobytesPerSecond(0));
            Assert.AreEqual(0.0, ledger.GetClientTxKilobytesPerSecond(5));
            Assert.AreEqual(0.0, ledger.GetClientRxKilobytesPerSecond(0));
            Assert.AreEqual(0.0, ledger.GetClientRxKilobytesPerSecond(5));

            // Over-budget spike (> 80 KB/s) flips Meets80KbpsBudget to false
            ledger.AdvanceTime(dt);
            ledger.RecordHostTx(CoopBandwidthChannel.NgoRpcOrNetVar, 95 * 1024);
            CoopNetworkBandwidthSnapshot overBudgetSnap = ledger.BuildSnapshot();
            Assert.Greater(overBudgetSnap.HostPeakRollingKilobytesPerSecond, 80.0);
            Assert.IsFalse(overBudgetSnap.Meets80KbpsBudget);
            StringAssert.Contains("\"meets80KbpsBudget\": false", overBudgetSnap.ToJsonInvariant("S030", 130f, 12f, 0.02f, 4));
        }

        [Test]
        public void S030_WP03_LagCompRewindClamp200ms_CrawlerAndReviveDomainInvariants()
        {
            // 1. Lag compensation rewind clamping at 200ms
            LagCompRewindWindow clamped = LagCompensationBuffer.ComputeRewindWindow(
                currentServerTick: 100,
                clientTick: 0,
                clientRttMs: 350f,
                tickDeltaSeconds: CoopSnapshotCodec.FixedTickStepSeconds);
            Assert.IsTrue(clamped.WasClamped, "350ms RTT must clamp to 200ms ceiling.");
            Assert.LessOrEqual(clamped.ClampedRewindSeconds, 0.20001f);
            Assert.AreEqual(0.200f, clamped.ClampedRewindSeconds, 1e-4f);

            LagCompRewindWindow preserved = LagCompensationBuffer.ComputeRewindWindow(
                currentServerTick: 100,
                clientTick: 0,
                clientRttMs: 150f,
                tickDeltaSeconds: CoopSnapshotCodec.FixedTickStepSeconds);
            Assert.IsFalse(preserved.WasClamped, "150ms RTT must be preserved without clamping.");
            Assert.AreEqual(0.150f, preserved.ClampedRewindSeconds, 1e-4f);

            // 2. CoopReviveDomain: 45s bleedout, 15s grace + 10s LIFO perk decay, hold pause, 2.0s FieldMedic, single +150 SP payout
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 10000, isSoloMatch: false);
            escrow.RegisterPlayer(p2, startingSp: 10000, isSoloMatch: false);

            Assert.IsTrue(escrow.ActivatePowerGrid(new CommandId(1, 1L), p1).Succeeded);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 2L), p1, PerkType.VanguardRig).Succeeded);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 3L), p1, PerkType.QuickHands).Succeeded);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 4L), p1, PerkType.Overdrive).Succeeded);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(2, 1L), p2, PerkType.FieldMedic).Succeeded);

            var revive = new CoopReviveDomain();
            revive.RegisterPlayer(1, hasVanguardRig: true);
            revive.RegisterPlayer(2, hasVanguardRig: false);

            Assert.IsTrue(revive.TryEnterDowned(1, escrow, isSoloMatch: false, out bool wipeOnDown));
            Assert.IsFalse(wipeOnDown);
            Assert.AreEqual(45f, escrow.GetPlayer(p1).DownedRemainingSeconds, 1e-3f);

            Span<CoopReviveEvent> events = stackalloc CoopReviveEvent[16];
            var cmdGen = new CoopCommandIdGenerator(defaultPlayerSlot: 2, initialSequence: 100L);

            // Within 15s grace window: no perk lost
            revive.Tick(14.5f, escrow, isSoloMatch: false, slot => cmdGen.NextForSlot(slot), events, out int evtCount);
            Assert.IsTrue(escrow.GetPlayer(p1).IsInDownedGraceWindow);
            Assert.AreEqual(3, escrow.GetPlayer(p1).ActivePerks.Count);
            Assert.AreEqual(30.5f, escrow.GetPlayer(p1).DownedRemainingSeconds, 1e-2f);

            // Cross 15s grace -> LIFO decay removes Overdrive
            revive.Tick(1.0f, escrow, isSoloMatch: false, slot => cmdGen.NextForSlot(slot), events, out evtCount);
            Assert.IsFalse(escrow.GetPlayer(p1).IsInDownedGraceWindow);
            Assert.AreEqual(2, escrow.GetPlayer(p1).ActivePerks.Count);
            Assert.IsFalse(escrow.GetPlayer(p1).HasPerk(PerkType.Overdrive));
            Assert.AreEqual(PerkType.Overdrive, escrow.GetPlayer(p1).LastDecayedPerk);

            // Advance 10s -> next LIFO decay removes QuickHands, VanguardRig remains
            revive.Tick(10.0f, escrow, isSoloMatch: false, slot => cmdGen.NextForSlot(slot), events, out evtCount);
            Assert.AreEqual(1, escrow.GetPlayer(p1).ActivePerks.Count);
            Assert.IsFalse(escrow.GetPlayer(p1).HasPerk(PerkType.QuickHands));
            Assert.IsTrue(escrow.GetPlayer(p1).HasPerk(PerkType.VanguardRig));
            Assert.AreEqual(PerkType.QuickHands, escrow.GetPlayer(p1).LastDecayedPerk);

            // FieldMedic P2 holds revive -> bleedout timer pauses, completes in 2.0s with single +150 SP payout
            float remainingBeforeHold = escrow.GetPlayer(p1).DownedRemainingSeconds;
            Assert.IsTrue(revive.SetReviveHold(reviverSlot: 2, targetSlot: 1, isHolding: true, escrow, isSoloMatch: false));
            Assert.AreEqual(2.0f, revive.ComputeEffectiveReviveDurationSeconds(1, escrow), 1e-4f);

            revive.Tick(1.0f, escrow, isSoloMatch: false, slot => cmdGen.NextForSlot(slot), events, out evtCount);
            Assert.AreEqual(remainingBeforeHold, escrow.GetPlayer(p1).DownedRemainingSeconds, 1e-4f,
                "Bleedout timer must pause while actively held.");
            Assert.AreEqual(0.5f, revive.GetReviveProgress01(1), 1e-3f);

            int p2SpBefore = escrow.GetPlayer(p2).SignalPoints;
            revive.Tick(1.0f, escrow, isSoloMatch: false, slot => cmdGen.NextForSlot(slot), events, out evtCount);
            Assert.IsFalse(escrow.GetPlayer(p1).IsDowned);
            Assert.AreEqual(p2SpBefore + 150, escrow.GetPlayer(p2).SignalPoints);

            int completedEvents = 0;
            for (int i = 0; i < evtCount; i++)
            {
                if (events[i].Kind == CoopReviveEventKind.ReviveCompleted)
                {
                    completedEvents++;
                    Assert.AreEqual(1, events[i].TargetSlot);
                    Assert.AreEqual(2, events[i].ReviverSlot);
                    Assert.AreEqual(150, events[i].AuxInt);
                }
            }
            Assert.AreEqual(1, completedEvents);

            // Verify no second payout on subsequent ticks
            revive.Tick(1.0f, escrow, isSoloMatch: false, slot => cmdGen.NextForSlot(slot), events, out _);
            Assert.AreEqual(p2SpBefore + 150, escrow.GetPlayer(p2).SignalPoints);

            // Verify 45s full bleedout transitions downed player to DeadSpectator
            Assert.IsTrue(revive.TryEnterDowned(2, escrow, isSoloMatch: false, out bool wipeP2));
            Assert.IsFalse(wipeP2);
            revive.Tick(45.0f, escrow, isSoloMatch: false, slot => cmdGen.NextForSlot(slot), events, out _);
            Assert.IsTrue(escrow.GetPlayer(p2).IsDead);
            Assert.AreEqual(PlayerVitalState.DeadSpectator, revive.CaptureSlotSnapshot(2, escrow).VitalState);
        }

        [Test]
        public void S030_WP04_NegativeChecksumRejection_AndHostDropAtomicFlush_IdempotentWatermark()
        {
            string expectedChecksum = _catalog.ComputeChecksum().Hex;
            var approval = new CoopConnectionApprovalEvaluator(expectedChecksum);

            byte[] hostPayload = CoopConnectionApprovalCodec.Encode(new CoopConnectionApprovalPayload(
                CoopConnectionApprovalCodec.CurrentProtocolVersion,
                CoopConnectionApprovalCodec.DefaultBuildTag,
                expectedChecksum,
                "Host"));
            Assert.IsTrue(approval.Evaluate(10UL, hostPayload, currentWave: 0, isHostLocalClient: true).Approved);

            byte[] mismatchPayload = CoopConnectionApprovalCodec.Encode(new CoopConnectionApprovalPayload(
                CoopConnectionApprovalCodec.CurrentProtocolVersion,
                CoopConnectionApprovalCodec.DefaultBuildTag,
                new string('0', 64),
                "BadChecksumPeer"));
            CoopConnectionApprovalDecision badChecksum = approval.Evaluate(20UL, mismatchPayload, currentWave: 1, isHostLocalClient: false);
            Assert.IsFalse(badChecksum.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.BalanceChecksumMismatch, badChecksum.Reason);

            byte[] validClientPayload = CoopConnectionApprovalCodec.Encode(new CoopConnectionApprovalPayload(
                CoopConnectionApprovalCodec.CurrentProtocolVersion,
                CoopConnectionApprovalCodec.DefaultBuildTag,
                expectedChecksum,
                "LateClient"));
            CoopConnectionApprovalDecision wave4Reject = approval.Evaluate(30UL, validClientPayload, currentWave: 4, isHostLocalClient: false);
            Assert.IsFalse(wave4Reject.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.LateJoinWindowClosed, wave4Reject.Reason);

            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_s030_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000030001UL);

                var initial = new MetaProfileData
                {
                    SteamId = steamId.Value,
                    AccountXp = 500L
                };
                initial.WeaponKills["wpn_ar556_carbine"] = 4;
                initial.WeaponHeadshots["wpn_ar556_carbine"] = 1;
                store.SaveAtomic(initial); // Gen 1

                var ledger = new CoopShadowProgressLedger();
                ledger.RegisterSlot(2);
                Assert.IsTrue(ledger.RecordKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false)); // +40 XP
                Assert.IsTrue(ledger.RecordKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false)); // +40 XP
                Assert.IsTrue(ledger.RecordWaveCleared(6)); // +250 XP -> 330 XP total, Wave 6
                CoopPlayerShadowProgressSnapshot snap = ledger.CaptureSlotSnapshot(2);
                Assert.IsTrue(ledger.ApplyAuthoritativeCheckpoint(in snap));

                bool flushed1 = ledger.FlushPendingToStore(
                    store,
                    steamId,
                    CoopSessionResilienceConstants.DefaultMapId,
                    out CoopHostDropFlushReceipt receipt1);
                Assert.IsTrue(flushed1);
                Assert.IsTrue(receipt1.Flushed);
                Assert.AreEqual(330L, receipt1.FlushedXpDelta);
                Assert.AreEqual(2, receipt1.FlushedKillsDelta);
                Assert.AreEqual(2, receipt1.FlushedHeadshotsDelta);
                Assert.AreEqual(6, receipt1.HighestWaveRecorded);
                Assert.AreEqual(830L, receipt1.ResultingAccountXp);
                Assert.AreEqual(2L, receipt1.ResultingProfileGeneration);

                // Repeat flush at same watermark must be idempotent no-op
                bool flushed2 = ledger.FlushPendingToStore(
                    store,
                    steamId,
                    CoopSessionResilienceConstants.DefaultMapId,
                    out CoopHostDropFlushReceipt receipt2);
                Assert.IsFalse(flushed2);
                Assert.IsFalse(receipt2.Flushed);
                Assert.AreEqual(0L, receipt2.FlushedXpDelta);
                Assert.AreEqual(0, receipt2.FlushedKillsDelta);
                Assert.AreEqual(0, receipt2.FlushedHeadshotsDelta);
                Assert.AreEqual(830L, receipt2.ResultingAccountXp);
                Assert.AreEqual(2L, receipt2.ResultingProfileGeneration);

                // Flush another delta via FlushHostDropProgress (Gen 3 -> promotes Gen 2 to .bak), then corrupt primary
                MetaProfileData gen3 = store.FlushHostDropProgress(
                    steamId,
                    earnedXp: 120L,
                    weaponKillsDelta: new Dictionary<string, int>(StringComparer.Ordinal) { { "wpn_m9_9mm", 3 } },
                    weaponHeadshotsDelta: new Dictionary<string, int>(StringComparer.Ordinal) { { "wpn_m9_9mm", 2 } },
                    mapId: CoopSessionResilienceConstants.DefaultMapId,
                    highestWaveReached: 7);
                Assert.AreEqual(950L, gen3.AccountXp);
                Assert.AreEqual(3L, gen3.Generation);
                Assert.AreEqual(2, gen3.WeaponHeadshots["wpn_m9_9mm"]);
                Assert.AreEqual(7, gen3.MapHighestWave[CoopSessionResilienceConstants.DefaultMapId]);

                string primaryPath = Path.Combine(tempDir, "meta_profile.dat");
                File.WriteAllText(primaryPath, "SHA256=corrupted0000\nXP=bad\n");

                ProfileLoadResult recovered = store.LoadOrRecover(steamId);
                Assert.AreEqual(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary, recovered.Status);
                Assert.AreEqual(830L, recovered.Profile.AccountXp);
                Assert.AreEqual(6, recovered.Profile.WeaponKills["wpn_ar556_carbine"]);
                Assert.AreEqual(3, recovered.Profile.WeaponHeadshots["wpn_ar556_carbine"]);
                Assert.AreEqual(6, recovered.Profile.MapHighestWave[CoopSessionResilienceConstants.DefaultMapId]);
                Assert.IsTrue(File.Exists(recovered.QuarantinedFilePath));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }

        [Test]
        public void S030_WP06_G2CertificationEvaluator_PassesWhenAllGreen_AndBlocksOnEveryS0Failure()
        {
            CoopG2CertificationInput allGreen = CreateCertificationInput();
            CoopG2CertificationReport passReport = CoopG2CertificationEvaluator.Evaluate(in allGreen);

            Assert.AreEqual(CoopG2Verdict.Pass, passReport.Verdict);
            Assert.IsTrue(passReport.IsCertified);
            Assert.AreEqual(CoopG2CheckFlags.AllRequired, passReport.PassedChecks);
            Assert.AreEqual(CoopG2CheckFlags.None, passReport.FailedChecks);

            // Individual S0 failure trigger checks
            AssertBlocked(CreateCertificationInput(wavesCleared: 19), CoopG2CheckFlags.Wave1To20CompletedWithoutSoftlock);
            AssertBlocked(CreateCertificationInput(peakPerClientKBps: 81.5), CoopG2CheckFlags.BandwidthWithin80Kbps);
            AssertBlocked(CreateCertificationInput(doubleSpendCount: 1), CoopG2CheckFlags.ZeroDoubleSpendsAndNegativeBalances);
            AssertBlocked(CreateCertificationInput(maxObservedRewindMs: 250f), CoopG2CheckFlags.LagCompAndCrawlerDismemberVerified);
            AssertBlocked(CreateCertificationInput(clientNavMeshAgentCount: 1), CoopG2CheckFlags.LagCompAndCrawlerDismemberVerified);
            AssertBlocked(CreateCertificationInput(revivesCompletedUnderLag: 0), CoopG2CheckFlags.ReviveAndPerkDecayVerified);
            AssertBlocked(CreateCertificationInput(checksumMismatchRejected: false), CoopG2CheckFlags.ChecksumMismatchRejectedCleanly);
            AssertBlocked(CreateCertificationInput(hostDropFlushedXp: 0L), CoopG2CheckFlags.DisconnectScalingAndHostDropXpPreserved);
            AssertBlocked(CreateCertificationInput(localeTrMatchesEn: false), CoopG2CheckFlags.LocaleInvariantBalanceChecksumValid);
            AssertBlocked(CreateCertificationInput(consoleExceptionCount: 1), CoopG2CheckFlags.ZeroConsoleExceptionsAndZeroS0Defects);

            // JSON invariant parity across tr-TR and en-US
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;
            try
            {
                const string fixedTs = "2026-12-08T15:00:00Z";

                var tr = new CultureInfo("tr-TR");
                Thread.CurrentThread.CurrentCulture = tr;
                Thread.CurrentThread.CurrentUICulture = tr;
                string trJson = passReport.ToJsonInvariant(fixedTs);

                var en = new CultureInfo("en-US");
                Thread.CurrentThread.CurrentCulture = en;
                Thread.CurrentThread.CurrentUICulture = en;
                string enJson = passReport.ToJsonInvariant(fixedTs);

                Assert.AreEqual(enJson, trJson);
                StringAssert.Contains("\"verdict\": \"Pass\"", enJson);
                StringAssert.Contains("\"isCertified\": true", enJson);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        private static void AssertBlocked(CoopG2CertificationInput input, CoopG2CheckFlags expectedFailure)
        {
            CoopG2CertificationReport report = CoopG2CertificationEvaluator.Evaluate(in input);
            Assert.AreEqual(CoopG2Verdict.BlockedByS0, report.Verdict);
            Assert.IsFalse(report.IsCertified);
            Assert.AreEqual(expectedFailure, report.FailedChecks);
        }

        private static CoopG2CertificationInput CreateCertificationInput(
            int wavesCleared = 20,
            double peakPerClientKBps = 21.5,
            int doubleSpendCount = 0,
            float maxObservedRewindMs = 135f,
            int clientNavMeshAgentCount = 0,
            int revivesCompletedUnderLag = 4,
            bool checksumMismatchRejected = true,
            long hostDropFlushedXp = 1250L,
            bool localeTrMatchesEn = true,
            int consoleExceptionCount = 0)
        {
            return new CoopG2CertificationInput(
                wavesCleared: wavesCleared,
                softlockCount: 0,
                maxObservedActiveZombies: 40,
                distinctArchetypesEncountered: 6,
                blackoutWavesCleared: 4,
                signalHuskBossesDefeated: 4,
                peakPerClientKilobytesPerSecond: peakPerClientKBps,
                hostKilobytesPerSecond: 46.8,
                maxSnapshotPayloadBytes: 531,
                simulatedRttMs: 130f,
                simulatedJitterMs: 12f,
                simulatedPacketLossRate: 0.02f,
                doubleSpendCount: doubleSpendCount,
                negativeBalanceCount: 0,
                duplicateCommandsRejected: 3,
                lagCompHeadshotsConfirmed: 12,
                crawlerDismembermentsSynced: 5,
                maxObservedRewindMs: maxObservedRewindMs,
                clientNavMeshAgentCount: clientNavMeshAgentCount,
                reducedGoreCrawlerParityVerified: true,
                revivesCompletedUnderLag: revivesCompletedUnderLag,
                bleedoutPausedWhileHoldingRevive: true,
                perkDecayVerifiedUnderLag: true,
                singleReviverPayoutVerified: true,
                checksumMismatchRejected: checksumMismatchRejected,
                hostDropModalSuppressedOnChecksumReject: true,
                disconnectScalesCount: 2,
                hostDropFlushedXp: hostDropFlushedXp,
                hostDropModalShown: true,
                saveEnvelopeSha256Valid: true,
                balanceChecksumHex: ExpectedBalanceChecksum,
                localeTrMatchesEn: localeTrMatchesEn,
                consoleExceptionCount: consoleExceptionCount,
                openS0DefectCount: 0);
        }

        private static List<PlayerSnapshotState> BuildSyntheticPlayers(int count)
        {
            var players = new List<PlayerSnapshotState>(count);
            for (int i = 1; i <= count; i++)
            {
                players.Add(new PlayerSnapshotState(
                    slot: (byte)i,
                    posX: i * 3.0f,
                    posY: 0.2f,
                    posZ: -i * 2.0f,
                    yawDeg: (i * 45f) % 360f,
                    pitchDeg: -5f,
                    stance: (byte)(i % 4),
                    activeWeaponSlot: (byte)(i % 3),
                    isDowned: false));
            }
            return players;
        }

        private static List<ZombieReplicationState> BuildSyntheticZombies(int count)
        {
            var zombies = new List<ZombieReplicationState>(count);
            for (int i = 1; i <= count; i++)
            {
                zombies.Add(new ZombieReplicationState(
                    entityId: i,
                    archetype: (ZombieArchetype)(i % 6),
                    posX: (i - 20) * 1.5f,
                    posY: 0f,
                    posZ: (i % 8) * 2.25f,
                    yawDeg: (i * 19f) % 360f,
                    animState: ZombieAnimState.Run,
                    dismemberMask: (byte)(i % 16),
                    healthRatioByte: (byte)(150 + (i % 100))));
            }
            return zombies;
        }
    }
}
