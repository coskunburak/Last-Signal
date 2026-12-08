using System;
using System.Globalization;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S020_NgoTransportAdapter_and_Solo_Parity_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S020_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            string checksumA = _catalog.ComputeChecksum().Hex;
            Assert.IsNotNull(checksumA);
            Assert.AreEqual(64, checksumA.Length, "SHA-256 hex digest must be 64 characters.");

            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string checksumTr = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string checksumEn = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                Assert.AreEqual(checksumA, checksumTr);
                Assert.AreEqual(checksumA, checksumEn);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
            }
        }

        [Test]
        public void S020_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);

            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "4-player active zombie cap must never exceed 40.");
            Assert.LessOrEqual(director.ActiveCap, WaveDirectorDomain.MaxActiveCap);
        }

        [Test]
        public void S020_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var cmd = new CommandId(playerId.Slot, sequence: 2020L);
            TransactionStatus first = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            TransactionStatus second = escrow.SpendSignalPoints(cmd, playerId, 250).Status;

            Assert.AreEqual(TransactionStatus.Committed, first);
            Assert.AreEqual(TransactionStatus.DuplicateIgnored, second, "Duplicate CommandId must never double-charge SP.");
            Assert.AreEqual(250, escrow.GetPlayer(playerId).SignalPoints);
        }

        [Test]
        public void S020_TransportFrameCodec_RoundTripsHeartbeatCommandAndEscrowSpend_AndRejectsInvalidFrames()
        {
            Assert.AreEqual(17, CoopTransportFrameCodec.HeartbeatFrameBytes);
            Assert.AreEqual(16, CoopTransportFrameCodec.CommandHeaderBytes);

            var heartbeatIn = new CoopTransportHeartbeatFrame(
                senderSlot: 3,
                sequence: 42U,
                tick: 900,
                elapsedSeconds: 30.25f,
                isFromHost: true,
                isAck: true);

            byte[] hbBuffer = new byte[CoopTransportFrameCodec.HeartbeatFrameBytes];
            CoopTransportFrameCodec.EncodeHeartbeat(in heartbeatIn, hbBuffer, out int hbBytesWritten);
            Assert.AreEqual(17, hbBytesWritten);

            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeHeartbeat(hbBuffer, out CoopTransportHeartbeatFrame heartbeatOut));
            Assert.AreEqual(heartbeatIn.SenderSlot, heartbeatOut.SenderSlot);
            Assert.AreEqual(heartbeatIn.Sequence, heartbeatOut.Sequence);
            Assert.AreEqual(heartbeatIn.Tick, heartbeatOut.Tick);
            Assert.AreEqual(heartbeatIn.ElapsedSeconds, heartbeatOut.ElapsedSeconds, 0.0001f);
            Assert.IsTrue(heartbeatOut.IsFromHost);
            Assert.IsTrue(heartbeatOut.IsAck);

            byte[] badMagicHb = (byte[])hbBuffer.Clone();
            badMagicHb[0] = (byte)'X';
            Assert.IsFalse(CoopTransportFrameCodec.TryDecodeHeartbeat(badMagicHb, out _));

            byte[] badVersionHb = (byte[])hbBuffer.Clone();
            badVersionHb[2] = 99;
            Assert.IsFalse(CoopTransportFrameCodec.TryDecodeHeartbeat(badVersionHb, out _));

            Assert.IsFalse(CoopTransportFrameCodec.TryDecodeHeartbeat(new ReadOnlySpan<byte>(hbBuffer, 0, 16), out _));

            byte[] spendBody = new byte[4];
            CoopTransportFrameCodec.EncodeEscrowSpendBody(750, spendBody, out int bodyBytes);
            Assert.AreEqual(4, bodyBytes);

            byte[] cmdBuffer = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.EscrowSpend,
                playerSlot: 2,
                sequence: 123456789L,
                body: new ReadOnlySpan<byte>(spendBody, 0, bodyBytes),
                destination: cmdBuffer,
                out int cmdBytesWritten,
                flags: 0x05);

            Assert.AreEqual(20, cmdBytesWritten);
            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeCommandEnvelope(
                new ReadOnlySpan<byte>(cmdBuffer, 0, cmdBytesWritten),
                out CoopTransportCommandHeader decodedHeader,
                out ReadOnlySpan<byte> decodedBody));

            Assert.AreEqual(CoopReliableCommandKind.EscrowSpend, decodedHeader.Kind);
            Assert.AreEqual(2, decodedHeader.PlayerSlot);
            Assert.AreEqual(0x05, decodedHeader.Flags);
            Assert.AreEqual(4, decodedHeader.PayloadLength);
            Assert.AreEqual(123456789L, decodedHeader.CommandSequence);
            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeEscrowSpendBody(decodedBody, out int decodedAmount));
            Assert.AreEqual(750, decodedAmount);

            // Empty body command envelope (e.g. Ping)
            byte[] pingBuffer = new byte[CoopTransportFrameCodec.CommandHeaderBytes];
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.Ping,
                playerSlot: 1,
                sequence: 7L,
                body: ReadOnlySpan<byte>.Empty,
                destination: pingBuffer,
                out int pingBytesWritten);
            Assert.AreEqual(16, pingBytesWritten);
            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeCommandEnvelope(
                new ReadOnlySpan<byte>(pingBuffer, 0, pingBytesWritten),
                out CoopTransportCommandHeader pingHeader,
                out ReadOnlySpan<byte> pingBody));
            Assert.AreEqual(CoopReliableCommandKind.Ping, pingHeader.Kind);
            Assert.AreEqual(0, pingHeader.PayloadLength);
            Assert.IsTrue(pingBody.IsEmpty);

            // Invalid magic, short header, truncated body, and short escrow spend body
            byte[] badMagicCmd = new byte[cmdBytesWritten];
            Buffer.BlockCopy(cmdBuffer, 0, badMagicCmd, 0, cmdBytesWritten);
            badMagicCmd[1] = (byte)'Z';
            Assert.IsFalse(CoopTransportFrameCodec.TryDecodeCommandEnvelope(badMagicCmd, out _, out _));
            Assert.IsFalse(CoopTransportFrameCodec.TryDecodeCommandEnvelope(new ReadOnlySpan<byte>(cmdBuffer, 0, 15), out _, out _));
            Assert.IsFalse(CoopTransportFrameCodec.TryDecodeCommandEnvelope(new ReadOnlySpan<byte>(cmdBuffer, 0, 19), out _, out _));
            Assert.IsFalse(CoopTransportFrameCodec.TryDecodeEscrowSpendBody(new byte[3], out _));
        }

        [Test]
        public void S020_BinaryFrameRingBuffer_EnforcesZeroOverwriteVsDropOldestAndTracksDrops()
        {
            var reliableRing = new CoopBinaryFrameRingBuffer(capacity: 3, maxFrameBytes: 16);
            Assert.IsTrue(reliableRing.TryEnqueue(1UL, new byte[] { 10, 1 }, dropOldestOnFull: false));
            Assert.IsTrue(reliableRing.TryEnqueue(2UL, new byte[] { 20, 2 }, dropOldestOnFull: false));
            Assert.IsTrue(reliableRing.TryEnqueue(3UL, new byte[] { 30, 3 }, dropOldestOnFull: false));
            Assert.AreEqual(3, reliableRing.Count);
            Assert.AreEqual(0L, reliableRing.DroppedCount);

            // Zero-overwrite mode refuses 4th item and increments DroppedCount
            Assert.IsFalse(reliableRing.TryEnqueue(4UL, new byte[] { 40, 4 }, dropOldestOnFull: false));
            Assert.AreEqual(3, reliableRing.Count);
            Assert.AreEqual(1L, reliableRing.DroppedCount);

            // Oversized payload is rejected and increments DroppedCount
            Assert.IsFalse(reliableRing.TryEnqueue(5UL, new byte[17], dropOldestOnFull: false));
            Assert.AreEqual(2L, reliableRing.DroppedCount);

            byte[] rx = new byte[16];
            Assert.IsTrue(reliableRing.TryDequeue(rx, out int len1, out ulong s1));
            Assert.AreEqual(2, len1);
            Assert.AreEqual(1UL, s1);
            Assert.AreEqual(10, rx[0]);

            Assert.IsTrue(reliableRing.TryDequeue(rx, out int len2, out ulong s2));
            Assert.AreEqual(2, len2);
            Assert.AreEqual(2UL, s2);
            Assert.AreEqual(20, rx[0]);

            Assert.IsTrue(reliableRing.TryDequeue(rx, out int len3, out ulong s3));
            Assert.AreEqual(2, len3);
            Assert.AreEqual(3UL, s3);
            Assert.AreEqual(30, rx[0]);

            Assert.IsFalse(reliableRing.TryDequeue(rx, out _, out _));

            // Drop-oldest mode evicts oldest entry (slot 100) when full
            var snapshotRing = new CoopBinaryFrameRingBuffer(capacity: 3, maxFrameBytes: 16);
            Assert.IsTrue(snapshotRing.TryEnqueue(100UL, new byte[] { 1 }, dropOldestOnFull: true));
            Assert.IsTrue(snapshotRing.TryEnqueue(101UL, new byte[] { 2 }, dropOldestOnFull: true));
            Assert.IsTrue(snapshotRing.TryEnqueue(102UL, new byte[] { 3 }, dropOldestOnFull: true));
            Assert.IsTrue(snapshotRing.TryEnqueue(103UL, new byte[] { 4 }, dropOldestOnFull: true));
            Assert.AreEqual(3, snapshotRing.Count);
            Assert.AreEqual(1L, snapshotRing.DroppedCount);

            Assert.IsTrue(snapshotRing.TryDequeue(rx, out _, out ulong d1));
            Assert.AreEqual(101UL, d1);
            Assert.AreEqual(2, rx[0]);

            Assert.IsTrue(snapshotRing.TryDequeue(rx, out _, out ulong d2));
            Assert.AreEqual(102UL, d2);
            Assert.AreEqual(3, rx[0]);

            Assert.IsTrue(snapshotRing.TryDequeue(rx, out _, out ulong d3));
            Assert.AreEqual(103UL, d3);
            Assert.AreEqual(4, rx[0]);

            snapshotRing.Clear();
            Assert.AreEqual(0, snapshotRing.Count);
        }

        [Test]
        public void S020_PeerHeartbeatTracker_TracksFourPeersIntervalsAndTimeouts()
        {
            var tracker = new CoopPeerHeartbeatTracker(intervalSeconds: 0.5f, timeoutSeconds: 3.0f);

            Assert.IsTrue(tracker.ShouldSendHeartbeat(0.0));
            tracker.MarkHeartbeatSent(0.0);
            Assert.IsFalse(tracker.ShouldSendHeartbeat(0.49));
            Assert.IsTrue(tracker.ShouldSendHeartbeat(0.50));

            Assert.IsFalse(tracker.RegisterPeer(0UL, 1, 1.0));
            Assert.IsTrue(tracker.RegisterPeer(11UL, 1, 1.0));
            Assert.IsTrue(tracker.RegisterPeer(12UL, 2, 1.0));
            Assert.IsTrue(tracker.RegisterPeer(13UL, 3, 1.0));
            Assert.IsTrue(tracker.RegisterPeer(14UL, 4, 1.0));
            Assert.IsFalse(tracker.RegisterPeer(15UL, 4, 1.0), "Tracker enforces max 4 peers.");
            Assert.AreEqual(4, tracker.ActivePeerCount);

            Assert.IsTrue(tracker.TryGetSlot(13UL, out int slot3));
            Assert.AreEqual(3, slot3);

            Assert.IsTrue(tracker.RecordHeartbeat(12UL, 1U, 2.5));
            Assert.IsTrue(tracker.RecordHeartbeat(13UL, 2U, 3.2));
            Assert.AreEqual(1, tracker.GetHeartbeatCount(12UL));
            Assert.AreEqual(1, tracker.GetHeartbeatCount(13UL));
            Assert.AreEqual(0, tracker.GetHeartbeatCount(11UL));

            ulong[] timedOut = new ulong[CoopPeerHeartbeatTracker.MaxTrackedPeers];
            int timedOutCount = tracker.CollectTimedOutPeers(4.1, timedOut);
            Assert.AreEqual(2, timedOutCount);
            CollectionAssert.AreEquivalent(new ulong[] { 11UL, 14UL }, new ulong[] { timedOut[0], timedOut[1] });

            Assert.IsTrue(tracker.UnregisterPeer(11UL));
            Assert.AreEqual(3, tracker.ActivePeerCount);
            Assert.IsTrue(tracker.RegisterPeer(15UL, 1, 4.1));
            Assert.AreEqual(4, tracker.ActivePeerCount);
        }

        [Test]
        public void S020_CommandDeduplicationFilter_HandlesMonotonicOutOfOrderAndWindowBoundsAcrossFourSlots()
        {
            var filter = new CoopCommandDeduplicationFilter();

            // Invalid inputs rejected
            Assert.IsFalse(filter.TryAcceptCommand(default));
            Assert.IsFalse(filter.TryAcceptCommand(new CommandId(0, 1L)));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CommandId(5, 1L));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CommandId(1, 0L));

            // Monotonic & replay rejection on slot 1
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 1L)));
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 2L)));
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 3L)));
            Assert.IsFalse(filter.TryAcceptCommand(new CommandId(1, 2L)));

            // Out-of-order acceptance within sliding 64-sequence window
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 10L)));
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 8L)));
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 9L)));
            Assert.IsFalse(filter.TryAcceptCommand(new CommandId(1, 8L)));

            // Sliding window boundary at delta == 63 vs delta == 64
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 100L)));
            Assert.IsFalse(filter.TryAcceptCommand(new CommandId(1, 36L)), "delta == 64 must be outside 64-bit window.");
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(1, 37L)), "delta == 63 must still be accepted once.");
            Assert.IsFalse(filter.TryAcceptCommand(new CommandId(1, 37L)));

            // Independent state across slots 2..4
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(2, 1L)));
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(3, 1L)));
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(4, 1L)));
            Assert.IsFalse(filter.TryAcceptCommand(new CommandId(2, 1L)));

            filter.ResetSlot(2);
            Assert.IsTrue(filter.TryAcceptCommand(new CommandId(2, 1L)));
            Assert.IsFalse(filter.TryAcceptCommand(new CommandId(3, 1L)));
        }

        [Test]
        public void S020_WaveDirectorAndEscrow_DisconnectScalingCompletesWaveWithoutSoftlock()
        {
            var director = new WaveDirectorDomain(_catalog, playerCount: 1);
            var escrow = new CoopEconomyEscrow(_catalog);
            for (int slot = 1; slot <= 4; slot++)
            {
                escrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 500, isSoloMatch: false);
            }

            director.StartMatch();
            director.OnPlayerConnected(4);
            Assert.AreEqual(4, director.PlayerCount);
            Assert.AreEqual(WaveDirectorDomain.ComputeActiveCap(4), director.ActiveCap);

            director.BeginNextWave();
            int initialWaveTotal = director.RemainingTotal;
            Assert.AreEqual(WaveDirectorDomain.CalculateTotalZombies(1, 4), initialWaveTotal);

            Assert.IsTrue(director.TrySpawnNext(out int firstId, out _));
            Assert.IsTrue(director.TrySpawnNext(out int secondId, out _));
            Assert.IsTrue(director.RegisterZombieKilled(firstId, out WaveClearReward? earlyClear));
            Assert.IsNull(earlyClear);

            // Simulate remote client 4 disconnecting mid-wave
            Assert.IsTrue(escrow.UnregisterPlayer(new MatchPlayerId(4)));
            Assert.IsFalse(escrow.HasPlayer(new MatchPlayerId(4)));
            director.OnPlayerDisconnected(3);

            Assert.AreEqual(3, director.PlayerCount);
            Assert.Less(director.RemainingTotal, initialWaveTotal);
            Assert.Greater(director.RemainingTotal, 0);

            // Clear all remaining zombies (starting with secondId + spawning the rest)
            Assert.IsTrue(director.RegisterZombieKilled(secondId, out WaveClearReward? midClear));
            if (midClear == null)
            {
                int safety = 512;
                WaveClearReward? finalReward = null;
                while (director.RemainingTotal > 0 && safety-- > 0)
                {
                    if (director.TrySpawnNext(out int spawnedId, out _))
                    {
                        Assert.IsTrue(director.RegisterZombieKilled(spawnedId, out finalReward));
                    }
                }

                Assert.Greater(safety, 0, "Wave must finish cleanly without softlocking.");
                Assert.IsNotNull(finalReward);
            }

            Assert.AreEqual(0, director.RemainingTotal);
            Assert.AreEqual(MatchPhase.Intermission, director.Phase);
        }

        [Test]
        public void S020_DomainAssembly_HasZeroEngineOrNetcodeReferences()
        {
            Assembly domainAsm = typeof(CoopTransportParitySession).Assembly;
            AssemblyName[] refs = domainAsm.GetReferencedAssemblies();
            for (int i = 0; i < refs.Length; i++)
            {
                string name = refs[i].Name ?? string.Empty;
                Assert.That(name.StartsWith("Unity.Netcode", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("Unity.Networking", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase), Is.False);
                Assert.That(name.StartsWith("UnityEditor", StringComparison.OrdinalIgnoreCase), Is.False);
            }
        }
    }
}
