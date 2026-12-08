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
    public sealed class S029_Disconnect_Resilience_and_LateJoin_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "219584014da2dc587b17fa50c609156c03da33a2e28ee814218f9d573c94c52a";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S029_BalanceCatalogChecksum_IsLocaleInvariant()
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
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void S029_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
            Assert.AreEqual(3, CoopConnectionApprovalCodec.MaxLateJoinWave);
            Assert.AreEqual(15.0f, CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds, 1e-4f);
            Assert.AreEqual(10.0f, CoopSessionResilienceConstants.HostDropTimeoutSeconds, 1e-4f);
            Assert.AreEqual(8, CoopSessionResilienceConstants.MaxTrackedWeapons);
            Assert.AreEqual(7, CoopSessionResilienceConstants.MeleeWeaponMasteryIndex);
            Assert.AreEqual("wpn_crowbar_melee", CoopSessionResilienceConstants.MeleeWeaponMasteryId);

            string[] expectedIds =
            {
                "wpn_m9_9mm",
                "wpn_357_revolver",
                "wpn_compact_45",
                "wpn_m870_pump",
                "wpn_ar556_carbine",
                "wpn_mk14_scout",
                "wpn_arc_disruptor"
            };
            for (int i = 0; i < expectedIds.Length; i++)
            {
                byte idx = CoopSessionResilienceConstants.ResolveMasteryWeaponIndex(expectedIds[i], isMelee: false);
                Assert.AreEqual((byte)i, idx);
                Assert.AreEqual(expectedIds[i], CoopSessionResilienceConstants.ResolveMasteryWeaponId(idx));
            }

            byte meleeIdx = CoopSessionResilienceConstants.ResolveMasteryWeaponIndex(string.Empty, isMelee: true);
            Assert.AreEqual((byte)CoopSessionResilienceConstants.MeleeWeaponMasteryIndex, meleeIdx);
            Assert.AreEqual(CoopSessionResilienceConstants.MeleeWeaponMasteryId,
                CoopSessionResilienceConstants.ResolveMasteryWeaponId(meleeIdx));

            Assembly domainAsm = typeof(CoopShadowProgressLedger).Assembly;
            AssemblyName[] refs = domainAsm.GetReferencedAssemblies();
            for (int i = 0; i < refs.Length; i++)
            {
                string name = refs[i].Name ?? string.Empty;
                Assert.IsFalse(name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase),
                    "Pure C# Domain assembly must not reference UnityEngine.");
                Assert.IsFalse(name.StartsWith("Unity.Netcode", StringComparison.OrdinalIgnoreCase),
                    "Pure C# Domain assembly must not reference Unity.Netcode.");
            }
        }

        [Test]
        public void S029_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 2000);
            escrow.RegisterPlayer(p2, startingSp: 1000);

            var spendCmd = new CommandId(playerSlot: 1, sequence: 2901L);
            TransactionResult spend1 = escrow.SpendSignalPoints(spendCmd, p1, costSp: 350);
            TransactionResult spend2 = escrow.SpendSignalPoints(spendCmd, p1, costSp: 350);
            Assert.AreEqual(TransactionStatus.Committed, spend1.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, spend2.Status);
            Assert.AreEqual(1650, escrow.GetPlayer(p1).SignalPoints);

            var powerCmd = new CommandId(playerSlot: 1, sequence: 2902L);
            TransactionResult pwr1 = escrow.ActivatePowerGrid(powerCmd, p1);
            TransactionResult pwr2 = escrow.ActivatePowerGrid(powerCmd, p1);
            Assert.AreEqual(TransactionStatus.Committed, pwr1.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, pwr2.Status);
            Assert.IsTrue(escrow.PowerGridOnline);
            Assert.IsTrue(escrow.ValidateZeroNegativeBalances());
        }

        [Test]
        public void S029_WP01_WaveDirector_4PTo2PTo1P_SequentialDropsScaleCleanlyWithoutSoftlock()
        {
            var director = new WaveDirectorDomain(_catalog, playerCount: 4);
            director.StartMatch(playerCount: 4);
            Assert.AreEqual(0, director.LastDisconnectTrimmedCount);
            Assert.AreEqual(0, director.DisconnectScaleCount);

            director.BeginNextWave();
            int initialWaveTotal = director.RemainingTotal;
            Assert.AreEqual(WaveDirectorDomain.CalculateTotalZombies(1, 4), initialWaveTotal);

            // Spawn 4 zombies, then requeue 1 stranded zombie to confirm _requeueQueue is never trimmed.
            // NOTE: TrySpawnNext() drains _requeueQueue first (S016 priority), so the requeue must happen
            // AFTER the extra spawns, otherwise the stranded entry is respawned before the disconnect check.
            Assert.IsTrue(director.TrySpawnNext(out int strandedId, out QueuedZombieEntry strandedEntry));
            for (int i = 0; i < 3; i++)
                Assert.IsTrue(director.TrySpawnNext(out _, out _));

            Assert.IsTrue(director.RequeueStrandedZombie(strandedId, strandedEntry.Archetype, strandedEntry.InitialHealth * 0.5f));
            Assert.AreEqual(1, director.RequeuedPendingCount);

            // 4P -> 2P disconnect
            bool scaledTo2 = director.TryOnPlayerDisconnected(2, out int removedTo2);
            Assert.IsTrue(scaledTo2);
            Assert.AreEqual(2, director.PlayerCount);
            Assert.AreEqual(1, director.DisconnectScaleCount);
            Assert.Greater(removedTo2, 0);
            Assert.AreEqual(removedTo2, director.LastDisconnectTrimmedCount);
            Assert.AreEqual(1, director.RequeuedPendingCount, "Stranded requeue queue must never be trimmed on disconnect.");

            // 2P -> 1P disconnect
            bool scaledTo1 = director.TryOnPlayerDisconnected(1, out int removedTo1);
            Assert.IsTrue(scaledTo1);
            Assert.AreEqual(1, director.PlayerCount);
            Assert.AreEqual(2, director.DisconnectScaleCount);
            Assert.Greater(removedTo1, 0);
            Assert.AreEqual(removedTo1, director.LastDisconnectTrimmedCount);
            Assert.AreEqual(1, director.RequeuedPendingCount);

            // Non-decreasing player count must no-op cleanly
            bool redundant = director.TryOnPlayerDisconnected(1, out int removedRedundant);
            Assert.IsFalse(redundant);
            Assert.AreEqual(0, removedRedundant);
            Assert.AreEqual(0, director.LastDisconnectTrimmedCount);
            Assert.AreEqual(2, director.DisconnectScaleCount);

            Assert.Throws<ArgumentOutOfRangeException>(() => director.TryOnPlayerDisconnected(0, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => director.TryOnPlayerDisconnected(5, out _));

            // Verify StartMatch() resets disconnect diagnostics
            var director2 = new WaveDirectorDomain(_catalog, playerCount: 4);
            director2.StartMatch(4);
            Assert.AreEqual(0, director2.LastDisconnectTrimmedCount);
            Assert.AreEqual(0, director2.DisconnectScaleCount);
            director2.BeginNextWave();

            var spawnedIds = new List<int>(32);
            Assert.IsTrue(director2.TrySpawnNext(out int reqId, out QueuedZombieEntry reqEntry));
            Assert.IsTrue(director2.RequeueStrandedZombie(reqId, reqEntry.Archetype, reqEntry.InitialHealth * 0.6f));
            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(director2.TrySpawnNext(out int sid, out _));
                spawnedIds.Add(sid);
            }

            Assert.IsTrue(director2.TryOnPlayerDisconnected(2, out _));
            Assert.IsTrue(director2.TryOnPlayerDisconnected(1, out _));

            WaveClearReward? lastReward = null;
            for (int i = 0; i < spawnedIds.Count; i++)
                Assert.IsTrue(director2.RegisterZombieKilled(spawnedIds[i], out lastReward));

            int safety = 0;
            while (director2.RemainingTotal > 0 && safety++ < 200)
            {
                while (director2.TrySpawnNext(out int nextId, out _))
                    spawnedIds.Add(nextId);

                for (int i = 0; i < spawnedIds.Count; i++)
                {
                    if (director2.RegisterZombieKilled(spawnedIds[i], out WaveClearReward? reward) && reward.HasValue)
                        lastReward = reward;
                }
            }

            Assert.AreEqual(0, director2.RemainingTotal, "Wave must reach zero remaining zombies after disconnect scaling.");
            Assert.IsTrue(lastReward.HasValue, "Final kill must emit WaveClearReward without softlocking.");
            Assert.AreEqual(1, lastReward.Value.ClearedWave);
            Assert.AreEqual(MatchPhase.Intermission, director2.Phase);
        }

        [Test]
        public void S029_WP02_DisconnectReleasesSupplyBoxLock_AndCancelsReviveBothDirections()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            var p3 = new MatchPlayerId(3);
            var p4 = new MatchPlayerId(4);
            escrow.RegisterPlayer(p1, startingSp: 3000);
            escrow.RegisterPlayer(p2, startingSp: 3000);
            escrow.RegisterPlayer(p3, startingSp: 3000);
            escrow.RegisterPlayer(p4, startingSp: 3000);

            // Part A: Supply Box lock released when rolling player disconnects
            var loadout1 = new CoopWeaponLoadout(_catalog);
            var loadout2 = new CoopWeaponLoadout(_catalog);
            var box = new CoopSupplyBoxService(_catalog, escrow, seed: 2026);
            SupplyBoxBeginRollResult roll1 = box.TryBeginRoll(new CommandId(1, 10), p1, loadout1, unlockedAnchorCount: 1);
            Assert.AreEqual(TransactionStatus.Committed, roll1.Status);
            Assert.AreEqual(SupplyBoxState.Rolling, box.State);
            Assert.IsTrue(box.HasLockedRoller);
            Assert.AreEqual(p1, box.LockedRollerId);

            bool released = box.TryReleaseRollerLockOnDisconnect(p1);
            Assert.IsTrue(released);
            Assert.IsFalse(box.HasLockedRoller);
            Assert.AreEqual(SupplyBoxState.Idle, box.State);
            Assert.AreEqual(SupplyBoxTransitionEvent.RollerDisconnectedUnlock, box.LastTransitionEvent);

            SupplyBoxBeginRollResult roll2 = box.TryBeginRoll(new CommandId(2, 10), p2, loadout2, unlockedAnchorCount: 1);
            Assert.AreEqual(TransactionStatus.Committed, roll2.Status, "Remaining peer must be able to roll unlocked Supply Box.");

            // Part B: Revive cancelled when reviver disconnects, and when downed target disconnects
            var revive = new CoopReviveDomain();
            revive.RegisterPlayer(1);
            revive.RegisterPlayer(2);
            revive.RegisterPlayer(3);
            revive.RegisterPlayer(4);

            Assert.IsTrue(revive.TryEnterDowned(2, escrow, isSoloMatch: false, out bool wipeOnDown));
            Assert.IsFalse(wipeOnDown);
            Assert.IsTrue(revive.SetReviveHold(reviverSlot: 1, targetSlot: 2, isHolding: true, escrow, isSoloMatch: false));
            Assert.IsTrue(revive.IsSlotBeingRevived(2));

            // Reviver (slot 1) disconnects -> cancelledActiveRevive == true, target slot 2 no longer has reviver mask
            Assert.IsTrue(revive.UnregisterPlayer(1, escrow, isSoloMatch: false, out bool wipeReviver, out bool cancelledReviver));
            Assert.IsFalse(wipeReviver);
            Assert.IsTrue(cancelledReviver);
            Assert.AreEqual(0, revive.GetActiveReviverMask(2));
            Assert.IsFalse(revive.IsSlotBeingRevived(2));
            Assert.IsFalse(revive.IsSlotRegistered(1));

            // Slot 3 begins reviving downed slot 2, then downed target (slot 2) disconnects -> cancelledActiveRevive == true
            Assert.IsTrue(revive.SetReviveHold(reviverSlot: 3, targetSlot: 2, isHolding: true, escrow, isSoloMatch: false));
            Assert.IsTrue(revive.IsSlotBeingRevived(2));
            Assert.IsTrue(revive.UnregisterPlayer(2, escrow, isSoloMatch: false, out bool wipeTarget, out bool cancelledTarget));
            Assert.IsFalse(wipeTarget);
            Assert.IsTrue(cancelledTarget);
            Assert.IsFalse(revive.IsSlotRegistered(2));

            // Down slot 4 and disconnect last alive slot 3 -> triggers SquadWipe
            Assert.IsTrue(revive.TryEnterDowned(4, escrow, isSoloMatch: false, out bool wipeDown4));
            Assert.IsFalse(wipeDown4);
            Assert.IsTrue(revive.UnregisterPlayer(3, escrow, isSoloMatch: false, out bool wipeLastAlive, out bool cancelledNone));
            Assert.IsFalse(cancelledNone);
            Assert.IsTrue(wipeLastAlive);
            Assert.IsTrue(revive.IsSquadWipe);
        }

        [Test]
        public void S029_WP03_LateJoinApproval_AllowsWaves1To3_RejectsWave4AndFullAndBadChecksum()
        {
            string checksum = _catalog.ComputeChecksum().Hex;
            var approval = new CoopConnectionApprovalEvaluator(checksum);
            var director = new WaveDirectorDomain(_catalog, playerCount: 1);
            director.StartMatch(1);
            Assert.IsTrue(director.IsLateJoinWindowOpen, "Lobby/Intermission wave 0 must allow late join.");

            byte[] validPayload(string name, string overrideChecksum = null) => CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(
                    CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    CoopConnectionApprovalCodec.DefaultBuildTag,
                    overrideChecksum ?? checksum,
                    name));

            // Host claims slot 1 at wave 0
            CoopConnectionApprovalDecision hostDecision = approval.Evaluate(100UL, validPayload("Host"), currentWave: 0, isHostLocalClient: true);
            Assert.IsTrue(hostDecision.Approved);
            Assert.AreEqual(1, hostDecision.AssignedSlot);

            // Wave 1, 2, 3 late joins succeed up to 4 players
            director.BeginNextWave(); // Wave 1
            Assert.IsTrue(director.IsLateJoinWindowOpen);
            CoopConnectionApprovalDecision p2 = approval.Evaluate(200UL, validPayload("P2"), currentWave: director.CurrentWave, isHostLocalClient: false);
            Assert.IsTrue(p2.Approved);
            Assert.AreEqual(2, p2.AssignedSlot);

            // Bad checksum rejected even during wave 1
            CoopConnectionApprovalDecision badChecksum = approval.Evaluate(999UL, validPayload("Bad", new string('0', 64)), currentWave: 1, isHostLocalClient: false);
            Assert.IsFalse(badChecksum.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.BalanceChecksumMismatch, badChecksum.Reason);

            // Advance to Wave 2 & 3
            Assert.IsTrue(approval.Evaluate(300UL, validPayload("P3"), currentWave: 2, isHostLocalClient: false).Approved);
            CoopConnectionApprovalDecision p4 = approval.Evaluate(400UL, validPayload("P4"), currentWave: 3, isHostLocalClient: false);
            Assert.IsTrue(p4.Approved);
            Assert.AreEqual(4, p4.AssignedSlot);

            // 5th client rejected as MatchFull in wave 3
            CoopConnectionApprovalDecision fullDecision = approval.Evaluate(500UL, validPayload("P5"), currentWave: 3, isHostLocalClient: false);
            Assert.IsFalse(fullDecision.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.MatchFull, fullDecision.Reason);

            // Free slot 4, but advance wave to 4 -> rejected as LateJoinWindowClosed
            Assert.IsTrue(approval.ReleaseSlot(400UL));
            CoopConnectionApprovalDecision wave4Decision = approval.Evaluate(500UL, validPayload("P5"), currentWave: 4, isHostLocalClient: false);
            Assert.IsFalse(wave4Decision.Approved);
            Assert.AreEqual(CoopConnectionRejectionReason.LateJoinWindowClosed, wave4Decision.Reason);

            // Verify WaveDirectorDomain.IsLateJoinWindowOpen transitions at Wave 4 and SquadWipe
            director.OnPlayerConnected(4);
            var escrow = new CoopEconomyEscrow(_catalog);
            escrow.RegisterPlayer(new MatchPlayerId(1), startingSp: 5000);
            escrow.UnlockZoneDoor(new CommandId(1, 1), new MatchPlayerId(1), new ZoneId("zone_courtyard"), 1000);
            escrow.ActivatePowerGrid(new CommandId(1, 2), new MatchPlayerId(1));

            CoopSessionMatchSyncSnapshot syncSnap = CoopSessionMatchSyncSnapshot.Capture(director, escrow, connectedSlotMask: 0b0111, revision: 12U);
            Assert.AreEqual(1, syncSnap.CurrentWave);
            Assert.IsTrue(syncSnap.PowerGridOnline);
            Assert.IsTrue(syncSnap.IsLateJoinWindowOpen);
            Assert.AreNotEqual(0U, syncSnap.UnlockedZoneMask);

            director.TriggerSquadWipe();
            Assert.IsFalse(director.IsLateJoinWindowOpen);
        }

        [Test]
        public void S029_WP04_ShadowProgressLedger_15sPeriodicAndWaveClearCheckpoints_AndMonotonicGuard()
        {
            var ledger = new CoopShadowProgressLedger();
            ledger.RegisterSlot(2);

            // 1 body kill (25) + 1 headshot kill (40) + 1 melee kill (35) + 1 revive (50) = 150 XP
            Assert.IsTrue(ledger.RecordKill(2, "wpn_m9_9mm", isHeadshot: false, isMelee: false));
            Assert.IsTrue(ledger.RecordKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false));
            Assert.IsTrue(ledger.RecordKill(2, CoopSessionResilienceConstants.MeleeWeaponMasteryId, isHeadshot: false, isMelee: true));
            Assert.IsTrue(ledger.RecordRevive(2));

            // 15s periodic checkpoint timer boundary
            Assert.IsFalse(ledger.TickCheckpointTimer(14.9f));
            Assert.IsTrue(ledger.TickCheckpointTimer(0.1f));
            Assert.AreEqual(1U, ledger.HostCheckpointSequence);

            CoopPlayerShadowProgressSnapshot snap1 = ledger.CaptureSlotSnapshot(2);
            Assert.AreEqual(2, snap1.PlayerSlot);
            Assert.AreEqual(150L, snap1.EarnedXp);
            Assert.AreEqual(3, snap1.TotalKills);
            Assert.AreEqual(1, snap1.TotalHeadshots);

            Assert.IsTrue(ledger.ApplyAuthoritativeCheckpoint(in snap1));
            Assert.AreEqual(150L, ledger.ClientShadowXp);
            Assert.AreEqual(1, ledger.GetClientShadowWeaponKills("wpn_m9_9mm"));
            Assert.AreEqual(1, ledger.GetClientShadowWeaponKills("wpn_ar556_carbine"));
            Assert.AreEqual(1, ledger.GetClientShadowWeaponHeadshots("wpn_ar556_carbine"));
            Assert.AreEqual(1, ledger.GetClientShadowWeaponKills(CoopSessionResilienceConstants.MeleeWeaponMasteryId, isMelee: true));

            // Wave 1 clear resets checkpoint timer and awards 100 + 25 = 125 XP -> total 275 XP
            Assert.IsFalse(ledger.TickCheckpointTimer(7.5f));
            Assert.IsTrue(ledger.RecordWaveCleared(1));
            Assert.AreEqual(0f, ledger.CheckpointTimerSeconds, 1e-5f);

            CoopPlayerShadowProgressSnapshot snap2 = ledger.CaptureSlotSnapshot(2);
            Assert.AreEqual(275L, snap2.EarnedXp);
            Assert.AreEqual(1, snap2.HighestWaveReached);
            Assert.Greater(snap2.Sequence, snap1.Sequence);

            Assert.IsTrue(ledger.ApplyAuthoritativeCheckpoint(in snap2));
            Assert.AreEqual(275L, ledger.ClientShadowXp);
            Assert.AreEqual(1, ledger.ClientShadowHighestWave);

            // Monotonic guard: stale snapshot1 and sequence-0 snapshot must be rejected without regressing client shadow
            Assert.IsFalse(ledger.ApplyAuthoritativeCheckpoint(in snap1));
            var seqZero = new CoopPlayerShadowProgressSnapshot(2, 0U, 9999L, 99, 99);
            Assert.IsFalse(ledger.ApplyAuthoritativeCheckpoint(in seqZero));
            Assert.AreEqual(275L, ledger.ClientShadowXp);
            Assert.AreEqual(1, ledger.ClientShadowHighestWave);
        }

        [Test]
        public void S029_WP05_MetaProfileStore_HostDropFlush_IdempotentWatermark_HeadshotsAndBackupRecovery()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "ls_cz_s029_" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new MetaProfileStore(tempDir);
                var steamId = new SteamAccountId(76561198000029001UL);

                // Seed initial Generation 1 profile
                var initial = new MetaProfileData
                {
                    SteamId = steamId.Value,
                    AccountXp = 500L
                };
                initial.WeaponKills["wpn_ar556_carbine"] = 10;
                initial.WeaponHeadshots["wpn_ar556_carbine"] = 3;
                store.SaveAtomic(initial);

                // Client receives authoritative shadow checkpoint
                var ledger = new CoopShadowProgressLedger();
                ledger.RegisterSlot(2);
                ledger.RecordKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false); // +40 XP
                ledger.RecordKill(2, "wpn_ar556_carbine", isHeadshot: false, isMelee: false); // +25 XP
                ledger.RecordWaveCleared(3); // +175 XP -> 240 XP total, Wave 3
                CoopPlayerShadowProgressSnapshot snap = ledger.CaptureSlotSnapshot(2);
                Assert.IsTrue(ledger.ApplyAuthoritativeCheckpoint(in snap));

                // First flush on Host Drop
                bool flushed1 = ledger.FlushPendingToStore(
                    store,
                    steamId,
                    CoopSessionResilienceConstants.DefaultMapId,
                    out CoopHostDropFlushReceipt receipt1);
                Assert.IsTrue(flushed1);
                Assert.IsTrue(receipt1.Flushed);
                Assert.AreEqual(240L, receipt1.FlushedXpDelta);
                Assert.AreEqual(2, receipt1.FlushedKillsDelta);
                Assert.AreEqual(1, receipt1.FlushedHeadshotsDelta);
                Assert.AreEqual(3, receipt1.HighestWaveRecorded);
                Assert.AreEqual(740L, receipt1.ResultingAccountXp);
                Assert.AreEqual(2L, receipt1.ResultingProfileGeneration);

                CoopHostDropModalData modal = CoopHostDropModalData.FromReceipt(in receipt1);
                Assert.AreEqual(CoopSessionResilienceConstants.DefaultHostDropModalTitle, modal.Title);
                Assert.AreEqual(CoopSessionResilienceConstants.DefaultHostDropModalMessage, modal.Message);
                Assert.IsTrue(modal.HasSavedProgress);
                Assert.AreEqual(240L, modal.SavedXpDelta);

                // Second flush with same watermark must be a complete idempotent no-op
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
                Assert.AreEqual(740L, receipt2.ResultingAccountXp);
                Assert.AreEqual(2L, receipt2.ResultingProfileGeneration);

                // Perform one more save (Gen 3) so Gen 2 (with headshots + XP) is promoted to .bak, then corrupt primary
                MetaProfileData gen3 = store.FlushHostDropProgress(
                    steamId,
                    earnedXp: 100L,
                    weaponKillsDelta: null,
                    weaponHeadshotsDelta: null,
                    mapId: CoopSessionResilienceConstants.DefaultMapId,
                    highestWaveReached: 4);
                Assert.AreEqual(840L, gen3.AccountXp);
                Assert.AreEqual(3L, gen3.Generation);

                string primaryPath = Path.Combine(tempDir, "meta_profile.dat");
                File.WriteAllText(primaryPath, "SHA256=bad0000\nXP=not_a_number\n");

                ProfileLoadResult recovered = store.LoadOrRecover(steamId);
                Assert.AreEqual(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary, recovered.Status);
                Assert.AreEqual(740L, recovered.Profile.AccountXp);
                Assert.AreEqual(12, recovered.Profile.WeaponKills["wpn_ar556_carbine"]);
                Assert.AreEqual(4, recovered.Profile.WeaponHeadshots["wpn_ar556_carbine"]);
                Assert.AreEqual(3, recovered.Profile.MapHighestWave[CoopSessionResilienceConstants.DefaultMapId]);
                Assert.IsTrue(File.Exists(recovered.QuarantinedFilePath));
            }
            finally
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
