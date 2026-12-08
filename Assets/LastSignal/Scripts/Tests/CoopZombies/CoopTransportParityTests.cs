using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    internal sealed class MockCoopNetworkTransport : ICoopNetworkTransport
    {
        private const int DefaultRingCapacity = 64;

        private readonly string _expectedChecksum;
        private readonly ushort _expectedProtocolVersion;
        private readonly string _expectedBuildTag;
        private readonly CoopConnectionApprovalPayload _approvalPayload;
        private readonly CoopConnectionApprovalEvaluator _approvalEvaluator;
        private readonly CoopPeerHeartbeatTracker _heartbeatTracker;
        private readonly CoopBinaryFrameRingBuffer _rxSnapshotBuffer;
        private readonly CoopBinaryFrameRingBuffer _rxInputBuffer;
        private readonly CoopBinaryFrameRingBuffer _rxCommandBuffer;
        private readonly List<MockCoopNetworkTransport> _connectedClients = new List<MockCoopNetworkTransport>(4);
        private readonly byte[] _scratchSnapshotBuffer = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
        private readonly byte[] _scratchHeartbeatBuffer = new byte[CoopTransportFrameCodec.HeartbeatFrameBytes];
        private readonly ulong[] _timedOutScratch = new ulong[CoopPeerHeartbeatTracker.MaxTrackedPeers];
        private readonly List<PlayerSnapshotState> _tmpPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
        private readonly List<ZombieReplicationState> _tmpZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);

        private MockCoopNetworkTransport _hostPeer;
        private ulong _nextClientId = 2UL;
        private uint _heartbeatSequence;
        private double _clockSeconds;
        private long _totalBytesSent;
        private long _totalPacketsSent;
        private long _totalPacketsDropped;

        public TransportMode Mode { get; }
        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public int ConnectedPlayerCount { get; private set; }
        public ulong LocalClientId { get; private set; }
        public int LocalPlayerSlot { get; private set; }
        public int CurrentWave { get; set; }
        public bool SuppressHeartbeat { get; set; }

        public event Action<CoopTransportPeerEvent> PeerConnected;
        public event Action<CoopTransportPeerEvent> PeerDisconnected;
        public event Action<CoopTransportPeerEvent> PeerRejected;
        public event Action<ulong, CoopTransportHeartbeatFrame> HeartbeatReceived;

        private MockCoopNetworkTransport(
            TransportMode mode,
            string expectedChecksum,
            ushort expectedProtocolVersion,
            string expectedBuildTag,
            CoopConnectionApprovalPayload approvalPayload,
            float heartbeatIntervalSeconds,
            float heartbeatTimeoutSeconds,
            MockCoopNetworkTransport hostPeer)
        {
            Mode = mode;
            _expectedChecksum = expectedChecksum;
            _expectedProtocolVersion = expectedProtocolVersion;
            _expectedBuildTag = expectedBuildTag;
            _approvalPayload = approvalPayload;
            _hostPeer = hostPeer;

            _approvalEvaluator = hostPeer == null
                ? new CoopConnectionApprovalEvaluator(expectedChecksum, expectedProtocolVersion, expectedBuildTag)
                : null;
            _heartbeatTracker = new CoopPeerHeartbeatTracker(heartbeatIntervalSeconds, heartbeatTimeoutSeconds);
            _rxSnapshotBuffer = new CoopBinaryFrameRingBuffer(DefaultRingCapacity, CoopTransportFrameCodec.MaxSnapshotFrameBytes);
            _rxInputBuffer = new CoopBinaryFrameRingBuffer(DefaultRingCapacity, CoopMovementInputPacketCodec.MaxPacketBytes);
            _rxCommandBuffer = new CoopBinaryFrameRingBuffer(DefaultRingCapacity, CoopTransportFrameCodec.MaxReliableCommandBytes);
        }

        public static MockCoopNetworkTransport CreateHost(
            TransportMode mode,
            string expectedChecksum,
            ushort expectedProtocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion,
            string expectedBuildTag = CoopConnectionApprovalCodec.DefaultBuildTag,
            float heartbeatIntervalSeconds = 0.5f,
            float heartbeatTimeoutSeconds = 3.0f)
        {
            var hostPayload = new CoopConnectionApprovalPayload(
                expectedProtocolVersion,
                expectedBuildTag,
                expectedChecksum,
                "Host");

            return new MockCoopNetworkTransport(
                mode,
                expectedChecksum,
                expectedProtocolVersion,
                expectedBuildTag,
                hostPayload,
                heartbeatIntervalSeconds,
                heartbeatTimeoutSeconds,
                hostPeer: null);
        }

        public static MockCoopNetworkTransport CreateClient(
            MockCoopNetworkTransport host,
            string checksumOverride = null,
            ushort? protocolVersionOverride = null,
            string buildTagOverride = null,
            string playerName = "Client",
            float heartbeatIntervalSeconds = 0.5f,
            float heartbeatTimeoutSeconds = 3.0f)
        {
            if (host == null)
                throw new ArgumentNullException(nameof(host));

            var payload = new CoopConnectionApprovalPayload(
                protocolVersionOverride ?? host._expectedProtocolVersion,
                buildTagOverride ?? host._expectedBuildTag,
                checksumOverride ?? host._expectedChecksum,
                playerName);

            return new MockCoopNetworkTransport(
                host.Mode,
                host._expectedChecksum,
                host._expectedProtocolVersion,
                host._expectedBuildTag,
                payload,
                heartbeatIntervalSeconds,
                heartbeatTimeoutSeconds,
                host);
        }

        public void StartHost()
        {
            if (_hostPeer != null)
                throw new InvalidOperationException("Client transport cannot call StartHost.");

            ResetStatsAndBuffers();
            _approvalEvaluator.Reset();
            _heartbeatTracker.Reset();
            _connectedClients.Clear();

            IsHost = true;
            LocalClientId = 1UL;

            byte[] rawPayload = CoopConnectionApprovalCodec.Encode(_approvalPayload);
            CoopConnectionApprovalDecision decision = _approvalEvaluator.Evaluate(
                LocalClientId,
                rawPayload,
                CurrentWave,
                isHostLocalClient: true);

            if (!decision.Approved)
                throw new InvalidOperationException("Host approval failed: " + decision.ReasonText);

            IsConnected = true;
            LocalPlayerSlot = decision.AssignedSlot;
            ConnectedPlayerCount = _approvalEvaluator.ActivePlayerCount;

            PeerConnected?.Invoke(new CoopTransportPeerEvent(
                LocalClientId,
                LocalPlayerSlot,
                isLocalClient: true));
        }

        public void StartClient(string lobbyOrAddress)
        {
            if (_hostPeer == null || !_hostPeer.IsHost || !_hostPeer.IsConnected)
            {
                PeerRejected?.Invoke(new CoopTransportPeerEvent(
                    0UL,
                    0,
                    isLocalClient: true,
                    CoopDisconnectReason.ConnectionRejected,
                    "HostUnavailable"));
                return;
            }

            ResetStatsAndBuffers();
            _heartbeatTracker.Reset();
            IsHost = false;

            byte[] rawPayload = CoopConnectionApprovalCodec.Encode(_approvalPayload);
            _hostPeer.HandleClientConnectRequest(this, rawPayload);
        }

        public void Disconnect()
        {
            if (!IsConnected)
                return;

            if (IsHost)
            {
                for (int i = _connectedClients.Count - 1; i >= 0; i--)
                {
                    HandleRemoteDisconnect(_connectedClients[i].LocalClientId, CoopDisconnectReason.HostShutdown, "HostShutdown");
                }

                IsConnected = false;
                IsHost = false;
                ConnectedPlayerCount = 0;
                _approvalEvaluator.Reset();
                _heartbeatTracker.Reset();
                PeerDisconnected?.Invoke(new CoopTransportPeerEvent(
                    LocalClientId,
                    LocalPlayerSlot,
                    isLocalClient: true,
                    CoopDisconnectReason.HostShutdown,
                    "HostShutdown"));
            }
            else if (_hostPeer != null)
            {
                _hostPeer.HandleRemoteDisconnect(LocalClientId, CoopDisconnectReason.GracefulDisconnect, "GracefulDisconnect");
            }
        }

        public void BroadcastSnapshot(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            if (!IsHost || !IsConnected)
                return;

            CoopSnapshotCodec.EncodeSnapshotWithHealth(
                serverTick,
                players,
                zombies,
                _scratchSnapshotBuffer,
                out int bytesWritten);

            SendUnreliableSnapshot(new ReadOnlySpan<byte>(_scratchSnapshotBuffer, 0, bytesWritten));
        }

        public void SendUnreliableSnapshot(ReadOnlySpan<byte> payload)
        {
            if (!IsHost || !IsConnected)
                return;

            _totalPacketsSent++;
            _totalBytesSent += payload.Length;

            if (Mode == TransportMode.LocalLoopback)
            {
                if (!_rxSnapshotBuffer.TryEnqueue(LocalClientId, payload, dropOldestOnFull: true))
                    _totalPacketsDropped++;
            }

            for (int i = 0; i < _connectedClients.Count; i++)
            {
                MockCoopNetworkTransport client = _connectedClients[i];
                if (client.IsConnected && !client._rxSnapshotBuffer.TryEnqueue(LocalClientId, payload, dropOldestOnFull: true))
                {
                    _totalPacketsDropped++;
                }
            }
        }

        public void SendUnreliableInput(ReadOnlySpan<byte> payload)
        {
            if (!IsConnected || payload.IsEmpty || payload.Length > CoopMovementInputPacketCodec.MaxPacketBytes)
                return;

            _totalPacketsSent++;
            _totalBytesSent += payload.Length;

            if (IsHost)
            {
                if (!_rxInputBuffer.TryEnqueue(LocalClientId, payload, dropOldestOnFull: true))
                    _totalPacketsDropped++;
            }
            else if (_hostPeer != null && _hostPeer.IsConnected)
            {
                if (!_hostPeer._rxInputBuffer.TryEnqueue(LocalClientId, payload, dropOldestOnFull: true))
                    _totalPacketsDropped++;
            }
        }

        public void SendReliableCommand(ReadOnlySpan<byte> cmd)
        {
            if (!IsConnected)
                return;

            _totalPacketsSent++;
            _totalBytesSent += cmd.Length;

            if (IsHost)
            {
                if (!_rxCommandBuffer.TryEnqueue(LocalClientId, cmd, dropOldestOnFull: false))
                    _totalPacketsDropped++;
            }
            else if (_hostPeer != null && _hostPeer.IsConnected)
            {
                if (!_hostPeer._rxCommandBuffer.TryEnqueue(LocalClientId, cmd, dropOldestOnFull: false))
                    _totalPacketsDropped++;
            }
        }

        public bool TryDequeueReceivedSnapshot(
            out int serverTick,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0;
            if (!TryDequeueRawSnapshot(_scratchSnapshotBuffer, out int bytesRead, out ulong _))
                return false;

            return CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                _scratchSnapshotBuffer,
                bytesRead,
                out serverTick,
                playersOut ?? _tmpPlayers,
                zombiesOut ?? _tmpZombies);
        }

        public bool TryDequeueRawSnapshot(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            return _rxSnapshotBuffer.TryDequeue(destination, out bytesRead, out senderClientId);
        }

        public bool TryDequeueRawInput(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            return _rxInputBuffer.TryDequeue(destination, out bytesRead, out senderClientId);
        }

        public bool TryDequeueReliableCommand(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            return _rxCommandBuffer.TryDequeue(destination, out bytesRead, out senderClientId);
        }

        public void SendHeartbeat(int currentTick)
        {
            if (!IsConnected)
                return;

            _heartbeatSequence++;
            var frame = new CoopTransportHeartbeatFrame(
                (byte)LocalPlayerSlot,
                _heartbeatSequence,
                currentTick,
                (float)_clockSeconds,
                IsHost,
                isAck: false);

            CoopTransportFrameCodec.EncodeHeartbeat(in frame, _scratchHeartbeatBuffer, out int bytesWritten);
            var encodedSpan = new ReadOnlySpan<byte>(_scratchHeartbeatBuffer, 0, bytesWritten);

            if (IsHost)
            {
                for (int i = 0; i < _connectedClients.Count; i++)
                {
                    MockCoopNetworkTransport client = _connectedClients[i];
                    if (client.IsConnected)
                        client.ReceiveHeartbeatFrame(LocalClientId, encodedSpan);
                }
            }
            else if (_hostPeer != null && _hostPeer.IsConnected)
            {
                _hostPeer.ReceiveHeartbeatFrame(LocalClientId, encodedSpan);
            }
        }

        public void Pump(float deltaSeconds)
        {
            if (deltaSeconds > 0f)
                _clockSeconds += deltaSeconds;

            if (!IsConnected)
                return;

            if (!SuppressHeartbeat && _heartbeatTracker.ShouldSendHeartbeat(_clockSeconds))
            {
                SendHeartbeat(currentTick: 0);
                _heartbeatTracker.MarkHeartbeatSent(_clockSeconds);
            }

            if (IsHost)
            {
                int timedOutCount = _heartbeatTracker.CollectTimedOutPeers(_clockSeconds, _timedOutScratch);
                for (int i = 0; i < timedOutCount; i++)
                {
                    HandleRemoteDisconnect(
                        _timedOutScratch[i],
                        CoopDisconnectReason.HeartbeatTimeout,
                        "HeartbeatTimeout");
                }
            }
        }

        public bool TryGetAssignedSlot(ulong clientId, out int slot)
        {
            if (IsHost)
                return _approvalEvaluator.TryGetSlot(clientId, out slot);

            if (IsConnected && clientId == LocalClientId)
            {
                slot = LocalPlayerSlot;
                return true;
            }

            slot = 0;
            return false;
        }

        public BandwidthTelemetryReport GetTelemetry()
        {
            return new BandwidthTelemetryReport(_clockSeconds, _totalBytesSent, _totalPacketsSent, _totalPacketsDropped);
        }

        private void HandleClientConnectRequest(MockCoopNetworkTransport client, byte[] rawPayload)
        {
            ulong candidateId = _nextClientId++;
            CoopConnectionApprovalDecision decision = _approvalEvaluator.Evaluate(
                candidateId,
                rawPayload,
                CurrentWave,
                isHostLocalClient: false);

            if (!decision.Approved)
            {
                var hostReject = new CoopTransportPeerEvent(
                    candidateId,
                    0,
                    isLocalClient: false,
                    CoopDisconnectReason.ConnectionRejected,
                    decision.ReasonText);
                PeerRejected?.Invoke(hostReject);

                client.IsConnected = false;
                client.LocalPlayerSlot = 0;
                client.PeerRejected?.Invoke(new CoopTransportPeerEvent(
                    candidateId,
                    0,
                    isLocalClient: true,
                    CoopDisconnectReason.ConnectionRejected,
                    decision.ReasonText));
                return;
            }

            _connectedClients.Add(client);
            _heartbeatTracker.RegisterPeer(candidateId, decision.AssignedSlot, _clockSeconds);
            ConnectedPlayerCount = _approvalEvaluator.ActivePlayerCount;

            client.LocalClientId = candidateId;
            client.LocalPlayerSlot = decision.AssignedSlot;
            client.IsConnected = true;
            client._heartbeatTracker.RegisterPeer(LocalClientId, LocalPlayerSlot, client._clockSeconds);
            SyncConnectedPlayerCounts();

            PeerConnected?.Invoke(new CoopTransportPeerEvent(
                candidateId,
                decision.AssignedSlot,
                isLocalClient: false));

            client.PeerConnected?.Invoke(new CoopTransportPeerEvent(
                candidateId,
                decision.AssignedSlot,
                isLocalClient: true));
        }

        private void HandleRemoteDisconnect(ulong clientId, CoopDisconnectReason reason, string detail)
        {
            if (!IsHost)
                return;

            int releasedSlot = 0;
            _approvalEvaluator.TryGetSlot(clientId, out releasedSlot);
            _approvalEvaluator.ReleaseSlot(clientId);
            _heartbeatTracker.UnregisterPeer(clientId);
            ConnectedPlayerCount = _approvalEvaluator.ActivePlayerCount;

            MockCoopNetworkTransport targetClient = null;
            for (int i = 0; i < _connectedClients.Count; i++)
            {
                if (_connectedClients[i].LocalClientId == clientId)
                {
                    targetClient = _connectedClients[i];
                    _connectedClients.RemoveAt(i);
                    break;
                }
            }

            SyncConnectedPlayerCounts();

            PeerDisconnected?.Invoke(new CoopTransportPeerEvent(
                clientId,
                releasedSlot,
                isLocalClient: false,
                reason,
                detail));

            if (targetClient != null)
            {
                targetClient.IsConnected = false;
                targetClient.ConnectedPlayerCount = 0;
                targetClient.PeerDisconnected?.Invoke(new CoopTransportPeerEvent(
                    clientId,
                    releasedSlot,
                    isLocalClient: true,
                    reason,
                    detail));
            }
        }

        private void ReceiveHeartbeatFrame(ulong senderClientId, ReadOnlySpan<byte> frameBytes)
        {
            if (!CoopTransportFrameCodec.TryDecodeHeartbeat(frameBytes, out CoopTransportHeartbeatFrame frame))
                return;

            _heartbeatTracker.RecordHeartbeat(senderClientId, frame.Sequence, _clockSeconds);
            HeartbeatReceived?.Invoke(senderClientId, frame);
        }

        private void SyncConnectedPlayerCounts()
        {
            for (int i = 0; i < _connectedClients.Count; i++)
            {
                _connectedClients[i].ConnectedPlayerCount = ConnectedPlayerCount;
            }
        }

        private void ResetStatsAndBuffers()
        {
            _clockSeconds = 0.0;
            _heartbeatSequence = 0U;
            _totalBytesSent = 0L;
            _totalPacketsSent = 0L;
            _totalPacketsDropped = 0L;
            _rxSnapshotBuffer.Clear();
            _rxInputBuffer.Clear();
            _rxCommandBuffer.Clear();
        }
    }

    [TestFixture]
    public sealed class CoopTransportParityTests
    {
        private BalanceCatalog _catalog;
        private string _checksum;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
            _checksum = _catalog.ComputeChecksum().Hex;
        }

        [Test]
        public void MockTransport_531BSnapshotAt30Hz_StaysUnder80KbpsAndPreservesQuantizedState()
        {
            MockCoopNetworkTransport host = MockCoopNetworkTransport.CreateHost(TransportMode.UnityNgo, _checksum);
            MockCoopNetworkTransport client = MockCoopNetworkTransport.CreateClient(host);

            host.StartHost();
            client.StartClient("mock-lobby");
            Assert.IsTrue(client.IsConnected);

            var players = BuildFourPlayers();
            var zombies = BuildFortyZombies();

            const int ticks = 60; // 2.0 seconds at 30 Hz
            const float stepSeconds = 1f / 30f;

            var decodedPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var decodedZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
            int lastDecodedTick = 0;

            for (int t = 1; t <= ticks; t++)
            {
                host.BroadcastSnapshot(t, players, zombies);
                host.Pump(stepSeconds);
                client.Pump(stepSeconds);

                Assert.IsTrue(client.TryDequeueReceivedSnapshot(out int decodedTick, decodedPlayers, decodedZombies));
                lastDecodedTick = decodedTick;
            }

            Assert.AreEqual(ticks, lastDecodedTick);
            Assert.AreEqual(4, decodedPlayers.Count);
            Assert.AreEqual(40, decodedZombies.Count);

            for (int i = 0; i < players.Count; i++)
            {
                Assert.AreEqual(players[i].Slot, decodedPlayers[i].Slot);
                Assert.AreEqual(players[i].PosX, decodedPlayers[i].PosX, 0.015f);
                Assert.AreEqual(players[i].PosY, decodedPlayers[i].PosY, 0.015f);
                Assert.AreEqual(players[i].PosZ, decodedPlayers[i].PosZ, 0.015f);
                Assert.AreEqual(players[i].IsDowned, decodedPlayers[i].IsDowned);
            }

            for (int i = 0; i < zombies.Count; i++)
            {
                Assert.AreEqual(zombies[i].EntityId, decodedZombies[i].EntityId);
                Assert.AreEqual(zombies[i].Archetype, decodedZombies[i].Archetype);
                Assert.AreEqual(zombies[i].AnimState, decodedZombies[i].AnimState);
                Assert.AreEqual(zombies[i].DismemberMask, decodedZombies[i].DismemberMask);
                Assert.AreEqual(zombies[i].HealthRatioByte, decodedZombies[i].HealthRatioByte);
                Assert.AreEqual(zombies[i].PosX, decodedZombies[i].PosX, 0.015f);
                Assert.AreEqual(zombies[i].PosZ, decodedZombies[i].PosZ, 0.015f);
            }

            BandwidthTelemetryReport telemetry = host.GetTelemetry();
            Assert.AreEqual(ticks, telemetry.TotalPacketsSent);
            Assert.AreEqual(ticks * 531L, telemetry.TotalBytesSent);
            Assert.IsTrue(telemetry.Meets80KbpsBudget);
            Assert.That(telemetry.KilobytesPerSecond, Is.InRange(14.5, 16.5));
        }

        [Test]
        public void MockTransport_ReliableCommandAndDeduplication_PreventsDoubleSpend()
        {
            MockCoopNetworkTransport host = MockCoopNetworkTransport.CreateHost(TransportMode.UnityNgo, _checksum);
            MockCoopNetworkTransport client = MockCoopNetworkTransport.CreateClient(host);

            var hostEscrow = new CoopEconomyEscrow(_catalog);
            var hostDirector = new WaveDirectorDomain(_catalog);
            using var hostSession = new CoopTransportParitySession(host, hostEscrow, hostDirector);

            host.StartHost();
            client.StartClient("mock-lobby");

            byte[] spendBody = new byte[4];
            CoopTransportFrameCodec.EncodeEscrowSpendBody(250, spendBody, out int bodyBytes);
            byte[] envelope = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.EscrowSpend,
                playerSlot: 2,
                sequence: 101L,
                body: new ReadOnlySpan<byte>(spendBody, 0, bodyBytes),
                destination: envelope,
                out int totalBytes);

            // Replay identical CommandId twice across the wire
            var cmdSpan = new ReadOnlySpan<byte>(envelope, 0, totalBytes);
            client.SendReliableCommand(cmdSpan);
            client.SendReliableCommand(cmdSpan);

            hostSession.Tick(1f / 30f, serverTick: 1, BuildFourPlayers(), BuildFortyZombies());

            Assert.AreEqual(250, hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints);
            Assert.AreEqual(1, hostSession.ProcessedCommandCount);
            Assert.AreEqual(1, hostSession.DuplicateCommandsRejected);
        }

        [Test]
        public void DualModeParity_SoloLoopbackLikeAndMultiClientCoop_ProduceIdenticalEconomyAndWaveState()
        {
            // Run A: 1P Solo (LocalLoopback)
            MockCoopNetworkTransport soloTransport = MockCoopNetworkTransport.CreateHost(TransportMode.LocalLoopback, _checksum);
            var soloEscrow = new CoopEconomyEscrow(_catalog);
            var soloDirector = new WaveDirectorDomain(_catalog);
            using var soloSession = new CoopTransportParitySession(soloTransport, soloEscrow, soloDirector);

            soloTransport.StartHost();
            Assert.AreEqual(1, soloSession.ConnectedPeerCount);
            Assert.AreEqual(1, soloEscrow.GetPlayer(new MatchPlayerId(1)).SelfReviveCharges);

            soloDirector.StartMatch();
            soloDirector.BeginNextWave();
            var soloSnapshotPlayers = new List<PlayerSnapshotState> { BuildFourPlayers()[0] };
            var soloSnapshotZombies = new List<ZombieReplicationState> { BuildFortyZombies()[0] };

            Assert.IsTrue(soloSession.SubmitEscrowSpend(playerSlot: 1, sequence: 1L, amountSp: 150));
            Assert.IsTrue(soloSession.SubmitEscrowSpend(playerSlot: 1, sequence: 2L, amountSp: 100));
            Assert.IsTrue(soloSession.SubmitEscrowSpend(playerSlot: 1, sequence: 2L, amountSp: 100)); // duplicate replay
            soloSession.Tick(1f / 30f, serverTick: 12, soloSnapshotPlayers, soloSnapshotZombies);

            DrainAndClearWave(soloDirector);

            // Run B: 4P Co-op (UnityNgo Host + 3 Clients)
            MockCoopNetworkTransport coopHost = MockCoopNetworkTransport.CreateHost(TransportMode.UnityNgo, _checksum);
            MockCoopNetworkTransport coopClient2 = MockCoopNetworkTransport.CreateClient(coopHost, playerName: "P2");
            MockCoopNetworkTransport coopClient3 = MockCoopNetworkTransport.CreateClient(coopHost, playerName: "P3");
            MockCoopNetworkTransport coopClient4 = MockCoopNetworkTransport.CreateClient(coopHost, playerName: "P4");

            var coopEscrow = new CoopEconomyEscrow(_catalog);
            var coopDirector = new WaveDirectorDomain(_catalog);
            using var coopSession = new CoopTransportParitySession(coopHost, coopEscrow, coopDirector);

            coopHost.StartHost();
            coopClient2.StartClient("coop-lobby");
            coopClient3.StartClient("coop-lobby");
            coopClient4.StartClient("coop-lobby");

            Assert.AreEqual(4, coopSession.ConnectedPeerCount);
            Assert.AreEqual(4, coopDirector.PlayerCount);
            Assert.AreEqual(0, coopEscrow.GetPlayer(new MatchPlayerId(1)).SelfReviveCharges);

            coopDirector.StartMatch();
            coopDirector.BeginNextWave();

            // Execute identical slot-1 spend + duplicate replay sequence on Co-op Host
            Assert.IsTrue(coopSession.SubmitEscrowSpend(playerSlot: 1, sequence: 1L, amountSp: 150));
            Assert.IsTrue(coopSession.SubmitEscrowSpend(playerSlot: 1, sequence: 2L, amountSp: 100));
            Assert.IsTrue(coopSession.SubmitEscrowSpend(playerSlot: 1, sequence: 2L, amountSp: 100));
            coopSession.Tick(1f / 30f, serverTick: 12, BuildFourPlayers(), BuildFortyZombies());

            // Verify client 2 also receives and decodes the quantized snapshot via CoopTransportParitySession
            using var client2Session = new CoopTransportParitySession(
                coopClient2,
                new CoopEconomyEscrow(_catalog),
                new WaveDirectorDomain(_catalog));
            coopClient2.Pump(1f / 30f);
            client2Session.ProcessIncomingFrames();

            DrainAndClearWave(coopDirector);

            // Verify identical slot-1 economy & post-wave state across Solo and Co-op
            Assert.AreEqual(soloEscrow.GetPlayer(new MatchPlayerId(1)).SignalPoints,
                coopEscrow.GetPlayer(new MatchPlayerId(1)).SignalPoints);
            Assert.AreEqual(250, coopEscrow.GetPlayer(new MatchPlayerId(1)).SignalPoints);
            Assert.AreEqual(soloSession.ProcessedCommandCount, coopSession.ProcessedCommandCount);
            Assert.AreEqual(soloSession.DuplicateCommandsRejected, coopSession.DuplicateCommandsRejected);
            Assert.AreEqual(soloSession.LastDecodedServerTick, client2Session.LastDecodedServerTick);
            Assert.AreEqual(12, client2Session.LastDecodedServerTick);
            Assert.AreEqual(soloDirector.Phase, coopDirector.Phase);
            Assert.AreEqual(MatchPhase.Intermission, coopDirector.Phase);
            Assert.AreEqual(soloDirector.CurrentWave, coopDirector.CurrentWave);
            Assert.AreEqual(0, coopDirector.RemainingTotal);

            // Disconnect 3 remote clients and verify Wave 2 scales back to exact 1P Solo parity
            coopClient2.Disconnect();
            coopClient3.Disconnect();
            coopClient4.Disconnect();
            Assert.AreEqual(1, coopDirector.PlayerCount);

            soloDirector.BeginNextWave();
            coopDirector.BeginNextWave();
            Assert.AreEqual(soloDirector.RemainingTotal, coopDirector.RemainingTotal);
        }

        [Test]
        public void MockTransport_ConnectionApproval_EnforcesBuildVersionChecksumAndMaxFourSlots()
        {
            MockCoopNetworkTransport host = MockCoopNetworkTransport.CreateHost(TransportMode.UnityNgo, _checksum);
            var rejectedReasons = new List<string>();
            host.PeerRejected += evt => rejectedReasons.Add(evt.DetailReason);

            host.StartHost();

            MockCoopNetworkTransport badBuild = MockCoopNetworkTransport.CreateClient(host, buildTagOverride: "OLD-BUILD");
            MockCoopNetworkTransport badVersion = MockCoopNetworkTransport.CreateClient(host, protocolVersionOverride: 99);
            MockCoopNetworkTransport badChecksum = MockCoopNetworkTransport.CreateClient(host, checksumOverride: new string('f', 64));

            badBuild.StartClient("lobby");
            badVersion.StartClient("lobby");
            badChecksum.StartClient("lobby");

            Assert.IsFalse(badBuild.IsConnected);
            Assert.IsFalse(badVersion.IsConnected);
            Assert.IsFalse(badChecksum.IsConnected);
            Assert.AreEqual(3, rejectedReasons.Count);
            Assert.AreEqual(1, host.ConnectedPlayerCount);

            MockCoopNetworkTransport c2 = MockCoopNetworkTransport.CreateClient(host, playerName: "P2");
            MockCoopNetworkTransport c3 = MockCoopNetworkTransport.CreateClient(host, playerName: "P3");
            MockCoopNetworkTransport c4 = MockCoopNetworkTransport.CreateClient(host, playerName: "P4");
            MockCoopNetworkTransport c5 = MockCoopNetworkTransport.CreateClient(host, playerName: "P5");

            c2.StartClient("lobby");
            c3.StartClient("lobby");
            c4.StartClient("lobby");
            c5.StartClient("lobby");

            Assert.IsTrue(c2.IsConnected);
            Assert.AreEqual(2, c2.LocalPlayerSlot);
            Assert.IsTrue(c3.IsConnected);
            Assert.AreEqual(3, c3.LocalPlayerSlot);
            Assert.IsTrue(c4.IsConnected);
            Assert.AreEqual(4, c4.LocalPlayerSlot);
            Assert.IsFalse(c5.IsConnected);
            Assert.AreEqual(4, host.ConnectedPlayerCount);
            Assert.AreEqual("MatchFull", rejectedReasons[3]);

            c3.Disconnect();
            Assert.AreEqual(3, host.ConnectedPlayerCount);

            c5.StartClient("lobby");
            Assert.IsTrue(c5.IsConnected);
            Assert.AreEqual(3, c5.LocalPlayerSlot);
            Assert.AreEqual(4, host.ConnectedPlayerCount);
        }

        [Test]
        public void MockTransport_HeartbeatTimeoutAndDisconnect_ForwardsCleanlyToParitySession()
        {
            MockCoopNetworkTransport host = MockCoopNetworkTransport.CreateHost(
                TransportMode.UnityNgo,
                _checksum,
                heartbeatIntervalSeconds: 0.5f,
                heartbeatTimeoutSeconds: 3.0f);
            MockCoopNetworkTransport client2 = MockCoopNetworkTransport.CreateClient(host, playerName: "P2");
            MockCoopNetworkTransport client3 = MockCoopNetworkTransport.CreateClient(host, playerName: "P3");

            var escrow = new CoopEconomyEscrow(_catalog);
            var director = new WaveDirectorDomain(_catalog);
            using var session = new CoopTransportParitySession(host, escrow, director);

            host.StartHost();
            client2.StartClient("lobby");
            client3.StartClient("lobby");

            Assert.AreEqual(3, session.ConnectedPeerCount);
            Assert.AreEqual(3, director.PlayerCount);
            Assert.IsTrue(escrow.HasPlayer(new MatchPlayerId(2)));
            Assert.IsTrue(escrow.HasPlayer(new MatchPlayerId(3)));

            // Client 3 stops sending heartbeats while Client 2 stays healthy
            client3.SuppressHeartbeat = true;
            var players = BuildFourPlayers();
            var zombies = BuildFortyZombies();

            for (int step = 0; step < 7; step++)
            {
                client2.Pump(0.5f);
                client3.Pump(0.5f);
                session.Tick(0.5f, serverTick: step + 1, players, zombies);
            }

            Assert.IsTrue(client2.IsConnected);
            Assert.IsFalse(client3.IsConnected);
            Assert.AreEqual(CoopDisconnectReason.HeartbeatTimeout, session.LastDisconnectEvent.DisconnectReason);
            Assert.AreEqual(3, session.LastDisconnectEvent.AssignedSlot);
            Assert.AreEqual(2, session.ConnectedPeerCount);
            Assert.AreEqual(2, director.PlayerCount);
            Assert.IsTrue(escrow.HasPlayer(new MatchPlayerId(1)));
            Assert.IsTrue(escrow.HasPlayer(new MatchPlayerId(2)));
            Assert.IsFalse(escrow.HasPlayer(new MatchPlayerId(3)));
        }

        [Test]
        public void SimulatedNetworkChannel_PreAllocatedPool_Maintains30HzBudgetWithPacketLossAndReset()
        {
            var channel = new SimulatedNetworkChannel(rttMs: 100f, jitterMs: 12f, packetLossRate: 0.05f, seed: 2026);
            byte[] txBuffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var players = BuildFourPlayers();
            var zombies = BuildFortyZombies();

            var decodedPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var decodedZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);

            const int totalFrames = 200;
            const double stepSeconds = 1.0 / 30.0;
            int receivedCount = 0;

            for (int tick = 1; tick <= totalFrames; tick++)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, players, zombies, txBuffer, out int bytesWritten);
                Assert.AreEqual(531, bytesWritten);

                channel.SendUnreliable(new ReadOnlySpan<byte>(txBuffer, 0, bytesWritten));
                channel.AdvanceTime(stepSeconds);

                while (channel.TryReceive(out byte[] rxData, out int rxLength))
                {
                    Assert.IsTrue(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                        rxData,
                        rxLength,
                        out int _,
                        decodedPlayers,
                        decodedZombies));
                    receivedCount++;
                }
            }

            BandwidthTelemetryReport telemetry = channel.GetTelemetry();
            Assert.AreEqual(totalFrames, telemetry.TotalPacketsSent);
            Assert.Greater(telemetry.TotalPacketsDropped, 0L);
            Assert.IsTrue(telemetry.Meets80KbpsBudget);
            Assert.That(telemetry.KilobytesPerSecond, Is.InRange(14.5, 16.5));

            // Flush any remaining in-flight packets after RTT + jitter
            channel.AdvanceTime(0.25);
            while (channel.TryReceive(out byte[] tailData, out int tailLength))
            {
                Assert.IsTrue(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                    tailData,
                    tailLength,
                    out int _,
                    decodedPlayers,
                    decodedZombies));
                receivedCount++;
            }

            Assert.AreEqual(totalFrames, receivedCount + telemetry.TotalPacketsDropped);

            channel.Reset();
            Assert.AreEqual(0L, channel.TotalBytesSent);
            Assert.AreEqual(0L, channel.TotalPacketsSent);
            Assert.AreEqual(0L, channel.TotalPacketsDropped);
            Assert.IsFalse(channel.TryReceive(out _, out _));

            // Verify channel operates cleanly after Reset()
            CoopSnapshotCodec.EncodeSnapshotWithHealth(1, players, zombies, txBuffer, out int postResetBytes);
            channel.PacketLossRate = 0f;
            channel.SendUnreliable(new ReadOnlySpan<byte>(txBuffer, 0, postResetBytes));
            channel.AdvanceTime(0.2);
            Assert.IsTrue(channel.TryReceive(out byte[] postResetRx, out int postResetLen));
            Assert.AreEqual(531, postResetLen);
            Assert.IsTrue(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                postResetRx,
                postResetLen,
                out int postResetTick,
                decodedPlayers,
                decodedZombies));
            Assert.AreEqual(1, postResetTick);
        }

        private static void DrainAndClearWave(WaveDirectorDomain director)
        {
            int safety = 512;
            while (director.RemainingTotal > 0 && safety-- > 0)
            {
                if (director.TrySpawnNext(out int entityId, out _))
                {
                    director.RegisterZombieKilled(entityId, out _);
                }
            }
            Assert.Greater(safety, 0, "Wave drain exceeded safety bound.");
        }

        private static List<PlayerSnapshotState> BuildFourPlayers()
        {
            var players = new List<PlayerSnapshotState>(4);
            for (int i = 0; i < 4; i++)
            {
                players.Add(new PlayerSnapshotState(
                    slot: (byte)(i + 1),
                    posX: -12f + i * 7.5f,
                    posY: 0.5f * i,
                    posZ: 18f - i * 4f,
                    yawDeg: 45f * i,
                    pitchDeg: -10f + i * 5f,
                    stance: (byte)(i % 3),
                    activeWeaponSlot: (byte)(i % 2),
                    isDowned: i == 3));
            }
            return players;
        }

        private static List<ZombieReplicationState> BuildFortyZombies()
        {
            var zombies = new List<ZombieReplicationState>(40);
            for (int i = 0; i < 40; i++)
            {
                zombies.Add(new ZombieReplicationState(
                    entityId: 100 + i,
                    archetype: (ZombieArchetype)(i % 5),
                    posX: -40f + (i % 10) * 8f,
                    posY: 0f,
                    posZ: -25f + (i / 10) * 12f,
                    yawDeg: (i * 23) % 360,
                    animState: (ZombieAnimState)(i % 6),
                    dismemberMask: (byte)(i % 2 == 0 ? (DismemberFlags.LArm | DismemberFlags.LLeg) : DismemberFlags.Head),
                    healthRatioByte: (byte)(255 - (i * 5))));
            }
            return zombies;
        }
    }
}
