using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Built-in deterministic loopback transport implementing <see cref="ICoopNetworkTransport"/>
    /// with full S020 zero-GC command/snapshot/heartbeat/peer-event parity and zero sockets.
    /// </summary>
    public sealed class LocalLoopbackTransportAdapter : ICoopNetworkTransport, ICoopTargetedCommandTransport, ICoopPeerRttProvider
    {
        private const int MaxPeers = 4;

        private readonly SimulatedNetworkChannel _channel;
        private readonly SimulatedNetworkChannel _inputChannel;
        private readonly byte[] _txBuffer = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
        private readonly byte[] _rawSnapshotTxBuffer = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
        private readonly byte[] _rawInputTxBuffer = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
        private readonly CoopBinaryFrameRingBuffer _commandRxQueue =
            new CoopBinaryFrameRingBuffer(64, CoopTransportFrameCodec.MaxReliableCommandBytes);
        private readonly CoopPeerHeartbeatTracker _heartbeatTracker = new CoopPeerHeartbeatTracker(1.0f, 10.0f);
        private readonly ulong[] _peerClientIds = new ulong[MaxPeers];
        private readonly int[] _peerSlots = new int[MaxPeers];
        private readonly bool[] _peerActive = new bool[MaxPeers];
        private readonly int _simulatedConnectedPlayers;

        private double _elapsedSeconds;
        private uint _heartbeatSequence;
        private bool _hasPeerRttOverride;
        private float _peerRttOverrideMs;

        public TransportMode Mode => TransportMode.LocalLoopback;
        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public int ConnectedPlayerCount { get; private set; }
        public ulong LocalClientId => 0UL;
        public int LocalPlayerSlot => 1;

        public event Action<CoopTransportPeerEvent> PeerConnected;
        public event Action<CoopTransportPeerEvent> PeerDisconnected;
        public event Action<CoopTransportPeerEvent> PeerRejected;
        public event Action<ulong, CoopTransportHeartbeatFrame> HeartbeatReceived;

        public float SimulatedRttMs
        {
            get => _channel.RttMs;
            set
            {
                _channel.RttMs = value;
                _inputChannel.RttMs = value;
            }
        }

        public float SimulatedPacketLoss
        {
            get => _channel.PacketLossRate;
            set
            {
                _channel.PacketLossRate = value;
                _inputChannel.PacketLossRate = value;
            }
        }

        public LocalLoopbackTransportAdapter(
            float rttMs = 100f,
            float jitterMs = 12f,
            float packetLossRate = 0.02f,
            int simulatedConnectedPlayers = 2)
        {
            _channel = new SimulatedNetworkChannel(rttMs, jitterMs, packetLossRate);
            _inputChannel = new SimulatedNetworkChannel(rttMs, jitterMs, packetLossRate, seed: 2027);
            _simulatedConnectedPlayers = simulatedConnectedPlayers < 1 ? 1 : simulatedConnectedPlayers;
        }

        public void StartHost()
        {
            IsHost = true;
            IsConnected = true;
            ConnectedPlayerCount = _simulatedConnectedPlayers;
            Array.Clear(_peerActive, 0, _peerActive.Length);
            _peerActive[0] = true;
            _peerClientIds[0] = LocalClientId;
            _peerSlots[0] = LocalPlayerSlot;
        }

        public void StartClient(string lobbyOrAddress)
        {
            IsHost = false;
            IsConnected = true;
            ConnectedPlayerCount = 2;
        }

        public void Disconnect()
        {
            IsHost = false;
            IsConnected = false;
            ConnectedPlayerCount = 0;
            _channel.Reset();
            _inputChannel.Reset();
            _commandRxQueue.Clear();
            _heartbeatTracker.Reset();
            Array.Clear(_peerActive, 0, _peerActive.Length);
            Array.Clear(_peerClientIds, 0, _peerClientIds.Length);
            Array.Clear(_peerSlots, 0, _peerSlots.Length);
            _hasPeerRttOverride = false;
            _peerRttOverrideMs = 0f;
        }

        public void BroadcastSnapshot(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            if (!IsConnected) return;
            CoopSnapshotCodec.EncodeSnapshotWithHealth(serverTick, players, zombies, _txBuffer, out int written);
            SendUnreliableSnapshot(new ReadOnlySpan<byte>(_txBuffer, 0, written));
        }

        public void SendUnreliableSnapshot(ReadOnlySpan<byte> payload)
        {
            if (!IsConnected || payload.IsEmpty || payload.Length > CoopTransportFrameCodec.MaxSnapshotFrameBytes)
                return;

            payload.CopyTo(_rawSnapshotTxBuffer);
            _channel.SendUnreliable(_rawSnapshotTxBuffer, payload.Length);
        }

        public void SendUnreliableInput(ReadOnlySpan<byte> payload)
        {
            if (!IsConnected || payload.IsEmpty || payload.Length > CoopMovementInputPacketCodec.MaxPacketBytes)
                return;

            payload.CopyTo(_rawInputTxBuffer);
            _inputChannel.SendUnreliable(_rawInputTxBuffer, payload.Length);
        }

        public void SendReliableCommand(ReadOnlySpan<byte> cmd)
        {
            if (!IsConnected || cmd.IsEmpty || cmd.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            _commandRxQueue.TryEnqueue(LocalClientId, cmd, dropOldestOnFull: false);
        }

        public void SendReliableCommandToClient(ulong targetClientId, ReadOnlySpan<byte> cmd)
        {
            if (!IsConnected || cmd.IsEmpty || cmd.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            _commandRxQueue.TryEnqueue(LocalClientId, cmd, dropOldestOnFull: false);
        }

        public void BroadcastReliableCommandToClients(ReadOnlySpan<byte> cmd)
        {
            if (!IsConnected || cmd.IsEmpty || cmd.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            _commandRxQueue.TryEnqueue(LocalClientId, cmd, dropOldestOnFull: false);
        }

        public void SetPeerRttOverrideMs(float rttMs)
        {
            _hasPeerRttOverride = true;
            _peerRttOverrideMs = float.IsNaN(rttMs) || float.IsInfinity(rttMs) || rttMs < 0f ? 0f : rttMs;
        }

        public void ClearPeerRttOverride()
        {
            _hasPeerRttOverride = false;
            _peerRttOverrideMs = 0f;
        }

        public bool TryGetPeerRttMs(ulong clientId, out float rttMs)
        {
            if (_hasPeerRttOverride)
            {
                rttMs = _peerRttOverrideMs;
                return true;
            }

            rttMs = SimulatedRttMs;
            return true;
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
                (float)_elapsedSeconds,
                IsHost,
                isAck: false);

            Span<byte> scratch = stackalloc byte[CoopTransportFrameCodec.HeartbeatFrameBytes];
            CoopTransportFrameCodec.EncodeHeartbeat(in frame, scratch, out _);
            _heartbeatTracker.MarkHeartbeatSent(_elapsedSeconds);
            HeartbeatReceived?.Invoke(LocalClientId, frame);
        }

        public void Pump(float deltaSeconds)
        {
            if (!IsConnected) return;
            if (deltaSeconds > 0f && !float.IsNaN(deltaSeconds))
                _elapsedSeconds += deltaSeconds;

            _channel.AdvanceTime(deltaSeconds);
            _inputChannel.AdvanceTime(deltaSeconds);

            Span<ulong> timedOut = stackalloc ulong[CoopPeerHeartbeatTracker.MaxTrackedPeers];
            int timedOutCount = _heartbeatTracker.CollectTimedOutPeers(_elapsedSeconds, timedOut);
            for (int i = 0; i < timedOutCount; i++)
            {
                SimulatePeerDisconnect(timedOut[i], CoopDisconnectReason.HeartbeatTimeout, "HeartbeatTimeout");
            }
        }

        public bool TryDequeueReceivedSnapshot(
            out int serverTick,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0;
            if (!_channel.TryReceive(out byte[] data, out int len))
                return false;

            return CoopSnapshotCodec.TryDecodeSnapshotWithHealth(data, len, out serverTick, playersOut, zombiesOut);
        }

        public bool TryDequeueRawSnapshot(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            if (!_channel.TryReceive(out byte[] data, out int len) || data == null || destination.Length < len)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            new ReadOnlySpan<byte>(data, 0, len).CopyTo(destination);
            bytesRead = len;
            senderClientId = LocalClientId;
            return true;
        }

        public bool TryDequeueRawInput(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            if (!_inputChannel.TryReceive(out byte[] data, out int len) || data == null || destination.Length < len)
            {
                bytesRead = 0;
                senderClientId = 0UL;
                return false;
            }

            new ReadOnlySpan<byte>(data, 0, len).CopyTo(destination);
            bytesRead = len;
            senderClientId = LocalClientId;
            return true;
        }

        public bool TryDequeueReliableCommand(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            return _commandRxQueue.TryDequeue(destination, out bytesRead, out senderClientId);
        }

        public bool TryGetAssignedSlot(ulong clientId, out int slot)
        {
            for (int i = 0; i < MaxPeers; i++)
            {
                if (_peerActive[i] && _peerClientIds[i] == clientId)
                {
                    slot = _peerSlots[i];
                    return true;
                }
            }

            if (clientId == LocalClientId)
            {
                slot = LocalPlayerSlot;
                return true;
            }

            slot = 0;
            return false;
        }

        public void SimulatePeerConnected(ulong clientId, int slot)
        {
            int clampedSlot = slot < 1 ? 1 : (slot > MaxPeers ? MaxPeers : slot);
            int idx = clampedSlot - 1;
            _peerActive[idx] = true;
            _peerClientIds[idx] = clientId;
            _peerSlots[idx] = clampedSlot;

            if (clientId != 0UL)
                _heartbeatTracker.RegisterPeer(clientId, clampedSlot, _elapsedSeconds);

            ConnectedPlayerCount = Math.Max(1, CountActivePeers());
            PeerConnected?.Invoke(new CoopTransportPeerEvent(clientId, clampedSlot, clientId == LocalClientId));
        }

        public void SimulatePeerDisconnect(ulong clientId, CoopDisconnectReason reason, string detail = "")
        {
            int slot = 0;
            for (int i = 0; i < MaxPeers; i++)
            {
                if (_peerActive[i] && _peerClientIds[i] == clientId)
                {
                    slot = _peerSlots[i];
                    _peerActive[i] = false;
                    _peerClientIds[i] = 0UL;
                    _peerSlots[i] = 0;
                    break;
                }
            }

            if (clientId != 0UL)
                _heartbeatTracker.UnregisterPeer(clientId);

            ConnectedPlayerCount = Math.Max(1, CountActivePeers());
            PeerDisconnected?.Invoke(new CoopTransportPeerEvent(
                clientId,
                slot,
                clientId == LocalClientId,
                reason,
                detail));
        }

        public void SimulatePeerRejected(ulong clientId, string detail = "")
        {
            PeerRejected?.Invoke(new CoopTransportPeerEvent(
                clientId,
                0,
                isLocalClient: false,
                CoopDisconnectReason.ConnectionRejected,
                detail));
        }

        public BandwidthTelemetryReport GetTelemetry() => _channel.GetTelemetry();

        private int CountActivePeers()
        {
            int count = 0;
            for (int i = 0; i < MaxPeers; i++)
            {
                if (_peerActive[i])
                    count++;
            }
            return count;
        }
    }

#if LS_HAS_FISHNET
    /// <summary>
    /// Conditional adapter activated automatically when FishNet (D-002 Candidate B) is installed.
    /// </summary>
    public sealed class FishNetTransportAdapter : ICoopNetworkTransport
    {
        public TransportMode Mode => TransportMode.FishNet;
        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public int ConnectedPlayerCount { get; private set; }
        public ulong LocalClientId => 0UL;
        public int LocalPlayerSlot => 1;

#pragma warning disable CS0067
        public event Action<CoopTransportPeerEvent> PeerConnected;
        public event Action<CoopTransportPeerEvent> PeerDisconnected;
        public event Action<CoopTransportPeerEvent> PeerRejected;
        public event Action<ulong, CoopTransportHeartbeatFrame> HeartbeatReceived;
#pragma warning restore CS0067

        public void StartHost() { IsHost = true; IsConnected = true; ConnectedPlayerCount = 1; }
        public void StartClient(string lobbyOrAddress) { IsHost = false; IsConnected = true; ConnectedPlayerCount = 1; }
        public void Disconnect() { IsHost = false; IsConnected = false; ConnectedPlayerCount = 0; }
        public void BroadcastSnapshot(int serverTick, IReadOnlyList<PlayerSnapshotState> players, IReadOnlyList<ZombieReplicationState> zombies) { }
        public void SendUnreliableSnapshot(ReadOnlySpan<byte> payload) { }
        public void SendUnreliableInput(ReadOnlySpan<byte> payload) { }
        public void SendReliableCommand(ReadOnlySpan<byte> cmd) { }
        public void SendHeartbeat(int currentTick) { }
        public void Pump(float deltaSeconds) { }

        public bool TryDequeueReceivedSnapshot(out int serverTick, List<PlayerSnapshotState> playersOut, List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0;
            return false;
        }

        public bool TryDequeueRawSnapshot(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            bytesRead = 0;
            senderClientId = 0UL;
            return false;
        }

        public bool TryDequeueRawInput(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            bytesRead = 0;
            senderClientId = 0UL;
            return false;
        }

        public bool TryDequeueReliableCommand(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            bytesRead = 0;
            senderClientId = 0UL;
            return false;
        }

        public bool TryGetAssignedSlot(ulong clientId, out int slot)
        {
            slot = clientId == LocalClientId ? LocalPlayerSlot : 0;
            return slot != 0;
        }

        public BandwidthTelemetryReport GetTelemetry() => new BandwidthTelemetryReport(0, 0, 0, 0);
    }
#endif
}
