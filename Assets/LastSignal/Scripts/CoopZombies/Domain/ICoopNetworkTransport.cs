using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public enum TransportMode
    {
        LocalLoopback = 0,
        UnityNgo = 1,
        FishNet = 2
    }

    public enum CoopDisconnectReason : byte
    {
        None = 0,
        GracefulDisconnect = 1,
        HeartbeatTimeout = 2,
        TransportFailure = 3,
        ConnectionRejected = 4,
        HostShutdown = 5
    }

    public enum CoopReliableCommandKind : byte
    {
        Custom = 0,
        Fire = 1,
        HitConfirm = 2,
        LimbSever = 3,
        Interact = 4,
        EscrowSpend = 5,
        Revive = 6,
        Ping = 7,
        MatchStateSync = 8,
        EconomyTransactionRequest = 9,
        EconomyTransactionReceipt = 10,
        EconomyLedgerSync = 11
    }

    public readonly struct CoopTransportPeerEvent
    {
        public ulong ClientId { get; }
        public int AssignedSlot { get; }
        public bool IsLocalClient { get; }
        public CoopDisconnectReason DisconnectReason { get; }
        public string DetailReason { get; }

        public CoopTransportPeerEvent(
            ulong clientId,
            int assignedSlot,
            bool isLocalClient,
            CoopDisconnectReason disconnectReason = CoopDisconnectReason.None,
            string detailReason = "")
        {
            ClientId = clientId;
            AssignedSlot = assignedSlot;
            IsLocalClient = isLocalClient;
            DisconnectReason = disconnectReason;
            DetailReason = detailReason ?? string.Empty;
        }
    }

    public readonly struct CoopTransportHeartbeatFrame
    {
        public byte SenderSlot { get; }
        public uint Sequence { get; }
        public int Tick { get; }
        public float ElapsedSeconds { get; }
        public bool IsFromHost { get; }
        public bool IsAck { get; }

        public CoopTransportHeartbeatFrame(
            byte senderSlot,
            uint sequence,
            int tick,
            float elapsedSeconds,
            bool isFromHost,
            bool isAck)
        {
            SenderSlot = senderSlot;
            Sequence = sequence;
            Tick = tick;
            ElapsedSeconds = elapsedSeconds;
            IsFromHost = isFromHost;
            IsAck = isAck;
        }
    }

    public readonly struct CoopTransportCommandHeader
    {
        public CoopReliableCommandKind Kind { get; }
        public byte PlayerSlot { get; }
        public byte Flags { get; }
        public ushort PayloadLength { get; }
        public long CommandSequence { get; }

        public CoopTransportCommandHeader(
            CoopReliableCommandKind kind,
            byte playerSlot,
            byte flags,
            ushort payloadLength,
            long commandSequence)
        {
            Kind = kind;
            PlayerSlot = playerSlot;
            Flags = flags;
            PayloadLength = payloadLength;
            CommandSequence = commandSequence;
        }
    }

    /// <summary>
    /// Hexagonal network transport port decoupling Co-op domain logic from NGO vs FishNet (D-002).
    /// </summary>
    public interface ICoopNetworkTransport
    {
        TransportMode Mode { get; }
        bool IsHost { get; }
        bool IsConnected { get; }
        int ConnectedPlayerCount { get; }
        ulong LocalClientId { get; }
        int LocalPlayerSlot { get; }

        void StartHost();
        void StartClient(string lobbyOrAddress);
        void Disconnect();

        void BroadcastSnapshot(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies);

        void Pump(float deltaSeconds);
        bool TryDequeueReceivedSnapshot(
            out int serverTick,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut);

        void SendUnreliableSnapshot(ReadOnlySpan<byte> payload);
        void SendUnreliableInput(ReadOnlySpan<byte> payload);
        void SendReliableCommand(ReadOnlySpan<byte> cmd);
        bool TryDequeueRawSnapshot(Span<byte> destination, out int bytesRead, out ulong senderClientId);
        bool TryDequeueRawInput(Span<byte> destination, out int bytesRead, out ulong senderClientId);
        bool TryDequeueReliableCommand(Span<byte> destination, out int bytesRead, out ulong senderClientId);
        void SendHeartbeat(int currentTick);
        bool TryGetAssignedSlot(ulong clientId, out int slot);

        event Action<CoopTransportPeerEvent> PeerConnected;
        event Action<CoopTransportPeerEvent> PeerDisconnected;
        event Action<CoopTransportPeerEvent> PeerRejected;
        event Action<ulong, CoopTransportHeartbeatFrame> HeartbeatReceived;

        BandwidthTelemetryReport GetTelemetry();
    }

    /// <summary>
    /// Optional narrow port exposing live per-peer RTT in milliseconds to Host lag compensation (S023).
    /// </summary>
    public interface ICoopPeerRttProvider
    {
        bool TryGetPeerRttMs(ulong clientId, out float rttMs);
    }

    /// <summary>
    /// Optional narrow port enabling Host-targeted reliable HitConfirmPacket and broadcast LimbSeverPacket delivery (S023).
    /// </summary>
    public interface ICoopTargetedCommandTransport
    {
        void SendReliableCommandToClient(ulong targetClientId, ReadOnlySpan<byte> cmd);
        void BroadcastReliableCommandToClients(ReadOnlySpan<byte> cmd);
    }
}
