using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S021_CoopSnapshotCodec_30Hz_Integration_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S021_BalanceCatalogChecksum_IsLocaleInvariant()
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

                Assert.That(trChecksum.Hex, Is.Not.Null);
                Assert.That(trChecksum.Hex.Length, Is.EqualTo(64));
                Assert.That(trChecksum.Hex, Is.EqualTo(enChecksum.Hex));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void S021_CoreInvariant_EnforcesRequirements()
        {
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
            Assert.That(CoopSnapshotCodec.MaxSnapshotWithHealthBytes, Is.EqualTo(531));
        }

        [Test]
        public void S021_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var commandId = new CommandId(playerId.Slot, 1021L);
            TransactionResult first = escrow.SpendSignalPoints(commandId, playerId, 250);
            TransactionResult second = escrow.SpendSignalPoints(commandId, playerId, 250);

            Assert.That(first.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(second.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(escrow.GetPlayer(playerId).SignalPoints, Is.EqualTo(250));
        }

        [Test]
        public void S021_CoopTransportParitySession_RejectsOutOfOrderSnapshots()
        {
            var transport = new RingBufferMockTransport();
            var escrow = new CoopEconomyEscrow(_catalog);
            var waveDirector = new WaveDirectorDomain(_catalog, playerCount: 1);

            using (var session = new CoopTransportParitySession(transport, escrow, waveDirector))
            {
                var players = new[] { new PlayerSnapshotState(1, 3.0f, 0.5f, -2.0f, 90f, 0f, 0, 0, false) };
                var zombies = new[] { new ZombieReplicationState(1, ZombieArchetype.Shambler, 6.0f, 0f, 4.0f, 180f, ZombieAnimState.Run, 0, 255) };

                transport.PushSnapshot(10u, players, zombies);
                transport.PushSnapshot(9u, players, zombies);
                transport.PushSnapshot(10u, players, zombies);
                transport.PushSnapshot(11u, players, zombies);

                session.ProcessIncomingFrames();

                Assert.That(session.LastDecodedServerTick, Is.EqualTo(11));
                Assert.That(session.RejectedOutOfOrderSnapshots, Is.EqualTo(2L));
            }
        }

        [Test]
        public void S021_DomainAssembly_HasZeroEngineOrNetcodeReferences()
        {
            string[] forbiddenPrefixes =
            {
                "UnityEngine",
                "UnityEditor",
                "Unity.Netcode",
                "Unity.Networking"
            };

            Assembly domainAssembly = typeof(CoopSnapshotCodec).Assembly;
            AssemblyName[] references = domainAssembly.GetReferencedAssemblies();

            for (int i = 0; i < references.Length; i++)
            {
                string name = references[i].Name ?? string.Empty;
                for (int j = 0; j < forbiddenPrefixes.Length; j++)
                {
                    Assert.That(
                        name.StartsWith(forbiddenPrefixes[j], StringComparison.OrdinalIgnoreCase),
                        Is.False,
                        $"Forbidden reference '{name}' found in {domainAssembly.GetName().Name}.");
                }
            }
        }

        private sealed class RingBufferMockTransport : ICoopNetworkTransport
        {
            private readonly CoopBinaryFrameRingBuffer _snapshotRx =
                new CoopBinaryFrameRingBuffer(16, CoopTransportFrameCodec.MaxSnapshotFrameBytes);
            private readonly CoopBinaryFrameRingBuffer _commandRx =
                new CoopBinaryFrameRingBuffer(16, CoopTransportFrameCodec.MaxReliableCommandBytes);
            private readonly byte[] _encodeBuffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];

            public TransportMode Mode => TransportMode.LocalLoopback;
            public bool IsHost => false;
            public bool IsConnected => true;
            public int ConnectedPlayerCount => 1;
            public ulong LocalClientId => 2UL;
            public int LocalPlayerSlot => 1;

            public event Action<CoopTransportPeerEvent> PeerConnected { add { } remove { } }
            public event Action<CoopTransportPeerEvent> PeerDisconnected { add { } remove { } }
            public event Action<CoopTransportPeerEvent> PeerRejected { add { } remove { } }
            public event Action<ulong, CoopTransportHeartbeatFrame> HeartbeatReceived { add { } remove { } }

            public void PushSnapshot(
                uint serverTick,
                IReadOnlyList<PlayerSnapshotState> players,
                IReadOnlyList<ZombieReplicationState> zombies)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(serverTick, players, zombies, _encodeBuffer, out int bytesWritten);
                _snapshotRx.TryEnqueue(1UL, new ReadOnlySpan<byte>(_encodeBuffer, 0, bytesWritten), dropOldestOnFull: false);
            }

            public void StartHost() { }
            public void StartClient(string lobbyOrAddress) { }
            public void Disconnect() { }
            public void BroadcastSnapshot(int serverTick, IReadOnlyList<PlayerSnapshotState> players, IReadOnlyList<ZombieReplicationState> zombies) { }
            public void Pump(float deltaSeconds) { }

            public bool TryDequeueReceivedSnapshot(
                out int serverTick,
                List<PlayerSnapshotState> playersOut,
                List<ZombieReplicationState> zombiesOut)
            {
                serverTick = 0;
                return false;
            }

            public void SendUnreliableSnapshot(ReadOnlySpan<byte> payload) { }
            public void SendUnreliableInput(ReadOnlySpan<byte> payload) { }
            public void SendReliableCommand(ReadOnlySpan<byte> cmd) { }

            public bool TryDequeueRawSnapshot(Span<byte> destination, out int bytesRead, out ulong senderClientId)
            {
                return _snapshotRx.TryDequeue(destination, out bytesRead, out senderClientId);
            }

            public bool TryDequeueRawInput(Span<byte> destination, out int bytesRead, out ulong senderClientId)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            public bool TryDequeueReliableCommand(Span<byte> destination, out int bytesRead, out ulong senderClientId)
            {
                return _commandRx.TryDequeue(destination, out bytesRead, out senderClientId);
            }

            public void SendHeartbeat(int currentTick) { }

            public bool TryGetAssignedSlot(ulong clientId, out int slot)
            {
                slot = clientId == LocalClientId ? LocalPlayerSlot : 0;
                return slot != 0;
            }

            public BandwidthTelemetryReport GetTelemetry()
            {
                return new BandwidthTelemetryReport(0.0, 0L, 0L, 0L);
            }
        }
    }
}
