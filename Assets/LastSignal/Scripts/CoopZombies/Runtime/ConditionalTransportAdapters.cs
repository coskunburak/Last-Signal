using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Built-in deterministic loopback transport implementing ICoopNetworkTransport for immediate S002 spikes.
    /// </summary>
    public sealed class LocalLoopbackTransportAdapter : ICoopNetworkTransport
    {
        private readonly SimulatedNetworkChannel _channel;
        private readonly byte[] _txBuffer = new byte[CoopSnapshotCodec.MaxSnapshotBytes + 64];

        public TransportMode Mode => TransportMode.LocalLoopback;
        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public int ConnectedPlayerCount { get; private set; }

        public float SimulatedRttMs
        {
            get => _channel.RttMs;
            set => _channel.RttMs = value;
        }

        public float SimulatedPacketLoss
        {
            get => _channel.PacketLossRate;
            set => _channel.PacketLossRate = value;
        }

        public LocalLoopbackTransportAdapter(float rttMs = 100f, float jitterMs = 12f, float packetLossRate = 0.02f)
        {
            _channel = new SimulatedNetworkChannel(rttMs, jitterMs, packetLossRate);
        }

        public void StartHost()
        {
            IsHost = true;
            IsConnected = true;
            ConnectedPlayerCount = 2; // Host + 1 simulated remote client for spike telemetry
        }

        public void StartClient(string lobbyOrAddress)
        {
            IsHost = false;
            IsConnected = true;
            ConnectedPlayerCount = 2;
        }

        public void Disconnect()
        {
            IsConnected = false;
            ConnectedPlayerCount = 0;
        }

        public void BroadcastSnapshot(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            if (!IsConnected) return;
            CoopSnapshotCodec.EncodeSnapshotWithHealth(serverTick, players, zombies, _txBuffer, out int written);
            _channel.SendUnreliable(_txBuffer, written);
        }

        public void Pump(float deltaSeconds)
        {
            if (!IsConnected) return;
            _channel.AdvanceTime(deltaSeconds);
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

        public BandwidthTelemetryReport GetTelemetry() => _channel.GetTelemetry();
    }

#if LS_HAS_NGO
    /// <summary>
    /// Conditional adapter activated automatically when Unity Netcode for GameObjects (D-002 Candidate A) is installed.
    /// </summary>
    public sealed class NgoTransportAdapter : ICoopNetworkTransport
    {
        public TransportMode Mode => TransportMode.UnityNgo;
        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public int ConnectedPlayerCount { get; private set; }

        public void StartHost()
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && nm.StartHost())
            {
                IsHost = true;
                IsConnected = true;
                ConnectedPlayerCount = nm.ConnectedClientsIds.Count;
            }
        }

        public void StartClient(string lobbyOrAddress)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && nm.StartClient())
            {
                IsHost = false;
                IsConnected = true;
            }
        }

        public void Disconnect()
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null) nm.Shutdown();
            IsConnected = false;
            ConnectedPlayerCount = 0;
        }

        public void BroadcastSnapshot(int serverTick, IReadOnlyList<PlayerSnapshotState> players, IReadOnlyList<ZombieReplicationState> zombies) { }
        public void Pump(float deltaSeconds)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && nm.IsListening) ConnectedPlayerCount = nm.ConnectedClientsIds.Count;
        }
        public bool TryDequeueReceivedSnapshot(out int serverTick, List<PlayerSnapshotState> playersOut, List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0;
            return false;
        }
        public BandwidthTelemetryReport GetTelemetry() => new BandwidthTelemetryReport(0, 0, 0, 0);
    }
#endif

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

        public void StartHost() { IsHost = true; IsConnected = true; ConnectedPlayerCount = 1; }
        public void StartClient(string lobbyOrAddress) { IsHost = false; IsConnected = true; ConnectedPlayerCount = 1; }
        public void Disconnect() { IsConnected = false; ConnectedPlayerCount = 0; }
        public void BroadcastSnapshot(int serverTick, IReadOnlyList<PlayerSnapshotState> players, IReadOnlyList<ZombieReplicationState> zombies) { }
        public void Pump(float deltaSeconds) { }
        public bool TryDequeueReceivedSnapshot(out int serverTick, List<PlayerSnapshotState> playersOut, List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0;
            return false;
        }
        public BandwidthTelemetryReport GetTelemetry() => new BandwidthTelemetryReport(0, 0, 0, 0);
    }
#endif
}
