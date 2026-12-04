using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public enum TransportMode
    {
        LocalLoopback = 0,
        UnityNgo = 1,
        FishNet = 2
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

        BandwidthTelemetryReport GetTelemetry();
    }
}
