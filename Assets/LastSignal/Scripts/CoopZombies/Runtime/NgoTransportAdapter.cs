#if LS_HAS_NGO
using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using Unity.Collections;
using Unity.Netcode;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S020 Unity NGO 2.12.0 runtime transport adapter implementing <see cref="ICoopNetworkTransport"/>.
    /// Uses CustomMessagingManager named channels with pre-allocated buffers (zero steady-state GC, zero unsafe).
    /// </summary>
    public sealed class NgoTransportAdapter : ICoopNetworkTransport, ICoopTargetedCommandTransport, ICoopPeerRttProvider
    {
        public const string SnapshotChannelName = "LS.Coop.Snapshot.v2";
        public const string InputChannelName = "LS.Coop.Input.v2";
        public const string CommandChannelName = "LS.Coop.Command.v2";
        public const string HeartbeatChannelName = "LS.Coop.Heartbeat.v2";

        // CoopPeerHeartbeatTracker reserves clientId == 0UL as empty; NGO ServerClientId is 0UL.
        private const ulong HostTrackerSentinelId = ulong.MaxValue;
        private const int MaxTrackedPeers = 4;

        private readonly NetworkManager _networkManager;
        private readonly CoopConnectionApprovalEvaluator _externalApprovalEvaluator;
        private readonly Func<int> _waveProvider;
        private readonly bool _bindApprovalCallbackWhenUnset;

        private readonly byte[] _snapshotTxBuffer = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
        private readonly byte[] _inputTxBuffer = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
        private readonly byte[] _commandTxBuffer = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
        private readonly byte[] _heartbeatTxBuffer = new byte[CoopTransportFrameCodec.HeartbeatFrameBytes];
        private byte[] _rxScratchBuffer = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];

        private readonly CoopBinaryFrameRingBuffer _snapshotRxQueue =
            new CoopBinaryFrameRingBuffer(32, CoopTransportFrameCodec.MaxSnapshotFrameBytes);
        private readonly CoopBinaryFrameRingBuffer _inputRxQueue =
            new CoopBinaryFrameRingBuffer(64, CoopMovementInputPacketCodec.MaxPacketBytes);
        private readonly CoopBinaryFrameRingBuffer _commandRxQueue =
            new CoopBinaryFrameRingBuffer(64, CoopTransportFrameCodec.MaxReliableCommandBytes);
        private readonly List<ulong> _remoteClientIdScratch = new List<ulong>(MaxTrackedPeers);
        private readonly CoopPeerHeartbeatTracker _heartbeatTracker = new CoopPeerHeartbeatTracker(1.0f, 10.0f);

        private readonly Dictionary<ulong, int> _assignedSlots = new Dictionary<ulong, int>(MaxTrackedPeers);
        private readonly List<ulong> _emittedPeerConnected = new List<ulong>(MaxTrackedPeers);
        private readonly List<ulong> _timedOutSuppression = new List<ulong>(MaxTrackedPeers);
        private readonly ulong[] _rttOverrideClientIds = new ulong[MaxTrackedPeers];
        private readonly float[] _rttOverrideMs = new float[MaxTrackedPeers];
        private readonly bool[] _rttOverrideActive = new bool[MaxTrackedPeers];

        private CoopNetworkSimulationProfile _simProfile = CoopNetworkSimulationProfile.Disabled;
        private CoopNetworkConditionQueue _simSnapshotRxQueue;
        private CoopNetworkConditionQueue _simInputRxQueue;
        private CoopNetworkConditionQueue _simCommandRxQueue;
        private readonly byte[] _simDrainScratch = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];

        private CoopConnectionApprovalEvaluator _ownedApprovalEvaluator;
        private NetworkManager _boundNetworkManager;
        private bool _messagingBound;
        private bool _lifecycleCallbacksBound;
        private bool _ownsApprovalCallback;

        private double _elapsedSeconds;
        private long _totalBytesSent;
        private long _totalPacketsSent;
        private uint _heartbeatSequence;
        private int _lastKnownTick;

        public TransportMode Mode => TransportMode.UnityNgo;
        public bool IsHost { get; private set; }
        public bool IsConnected { get; private set; }
        public int ConnectedPlayerCount { get; private set; }
        public ulong LocalClientId { get; private set; }
        public int LocalPlayerSlot { get; private set; }
        public long TotalSnapshotPacketsSent { get; private set; }
        public long TotalSnapshotBytesSent { get; private set; }
        public long TotalSnapshotPacketsReceived { get; private set; }
        public long TotalSnapshotBytesReceived { get; private set; }
        public long RejectedSpoofedSnapshotPackets { get; private set; }
        public long TotalInputPacketsSent { get; private set; }
        public long TotalInputBytesSent { get; private set; }
        public long TotalInputPacketsReceived { get; private set; }
        public long TotalInputBytesReceived { get; private set; }
        public long RejectedSpoofedInputPackets { get; private set; }
        public long TotalCommandPacketsSent { get; private set; }
        public long TotalCommandBytesSent { get; private set; }
        public long TotalCommandPacketsReceived { get; private set; }
        public long TotalCommandBytesReceived { get; private set; }
        public long TotalHeartbeatPacketsSent { get; private set; }
        public long TotalHeartbeatBytesSent { get; private set; }
        public long TotalHeartbeatPacketsReceived { get; private set; }
        public long TotalHeartbeatBytesReceived { get; private set; }
        public long TotalBytesSent => _totalBytesSent;
        public long TotalPacketsSent => _totalPacketsSent;
        public long TotalBytesReceived => TotalSnapshotBytesReceived + TotalInputBytesReceived + TotalCommandBytesReceived + TotalHeartbeatBytesReceived;
        public long TotalPacketsReceived => TotalSnapshotPacketsReceived + TotalInputPacketsReceived + TotalCommandPacketsReceived + TotalHeartbeatPacketsReceived;
        public CoopNetworkSimulationProfile ActiveSimulationProfile => _simProfile;
        public long SimulatedPacketsDropped =>
            (_simSnapshotRxQueue != null ? _simSnapshotRxQueue.TotalPacketsDropped : 0L) +
            (_simInputRxQueue != null ? _simInputRxQueue.TotalPacketsDropped : 0L) +
            (_simCommandRxQueue != null ? _simCommandRxQueue.TotalPacketsDropped : 0L);

        public event Action<CoopTransportPeerEvent> PeerConnected;
        public event Action<CoopTransportPeerEvent> PeerDisconnected;
        public event Action<CoopTransportPeerEvent> PeerRejected;
        public event Action<ulong, CoopTransportHeartbeatFrame> HeartbeatReceived;

        public NgoTransportAdapter(NetworkManager networkManager = null)
            : this(networkManager, null, null, 1.0f, 10.0f, bindApprovalCallbackWhenUnset: true)
        {
        }

        public NgoTransportAdapter(
            NetworkManager networkManager,
            CoopConnectionApprovalEvaluator approvalEvaluator,
            Func<int> waveProvider = null,
            float heartbeatIntervalSeconds = 1.0f,
            float heartbeatTimeoutSeconds = 10.0f,
            bool bindApprovalCallbackWhenUnset = true)
        {
            _networkManager = networkManager;
            _externalApprovalEvaluator = approvalEvaluator;
            _waveProvider = waveProvider;
            _bindApprovalCallbackWhenUnset = bindApprovalCallbackWhenUnset;
            _heartbeatTracker.Configure(heartbeatIntervalSeconds, heartbeatTimeoutSeconds);
        }

        private NetworkManager ResolveNetworkManager()
        {
            return _networkManager != null ? _networkManager : NetworkManager.Singleton;
        }

        private CoopConnectionApprovalEvaluator ActiveApprovalEvaluator =>
            _externalApprovalEvaluator ?? _ownedApprovalEvaluator;

        public void ConfigureHeartbeat(float intervalSeconds, float timeoutSeconds)
        {
            _heartbeatTracker.Configure(intervalSeconds, timeoutSeconds);
        }

        public void ConfigureNetworkSimulation(in CoopNetworkSimulationProfile profile)
        {
            _simProfile = profile;
            if (!profile.Enabled)
            {
                _simSnapshotRxQueue?.Configure(in profile);
                _simInputRxQueue?.Configure(in profile);
                _simCommandRxQueue?.Configure(in profile);
                return;
            }

            if (_simSnapshotRxQueue == null)
            {
                _simSnapshotRxQueue = new CoopNetworkConditionQueue(
                    isReliableChannel: false,
                    capacity: CoopNetworkConditionQueue.DefaultCapacity,
                    maxFrameBytes: CoopTransportFrameCodec.MaxSnapshotFrameBytes);
            }
            if (_simInputRxQueue == null)
            {
                _simInputRxQueue = new CoopNetworkConditionQueue(
                    isReliableChannel: false,
                    capacity: CoopNetworkConditionQueue.DefaultCapacity,
                    maxFrameBytes: CoopMovementInputPacketCodec.MaxPacketBytes);
            }
            if (_simCommandRxQueue == null)
            {
                _simCommandRxQueue = new CoopNetworkConditionQueue(
                    isReliableChannel: true,
                    capacity: CoopNetworkConditionQueue.DefaultCapacity,
                    maxFrameBytes: CoopTransportFrameCodec.MaxReliableCommandBytes);
            }

            int baseSeed = profile.Seed == 0 ? 2026 : profile.Seed;
            CoopNetworkSimulationProfile snapProfile = profile.WithSeed(baseSeed);
            CoopNetworkSimulationProfile inputProfile = profile.WithSeed(baseSeed + 101);
            CoopNetworkSimulationProfile cmdProfile = profile.WithSeed(baseSeed + 202);
            _simSnapshotRxQueue.Configure(in snapProfile);
            _simInputRxQueue.Configure(in inputProfile);
            _simCommandRxQueue.Configure(in cmdProfile);
        }

        public int GetPeerHeartbeatCount(ulong clientId)
        {
            return _heartbeatTracker.GetHeartbeatCount(ToTrackerKey(clientId));
        }

        public void SetPeerRttOverrideMs(ulong clientId, float rttMs)
        {
            float sanitized = float.IsNaN(rttMs) || float.IsInfinity(rttMs) || rttMs < 0f ? 0f : rttMs;
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (_rttOverrideActive[i] && _rttOverrideClientIds[i] == clientId)
                {
                    _rttOverrideMs[i] = sanitized;
                    return;
                }
            }

            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (!_rttOverrideActive[i])
                {
                    _rttOverrideActive[i] = true;
                    _rttOverrideClientIds[i] = clientId;
                    _rttOverrideMs[i] = sanitized;
                    return;
                }
            }
        }

        public void ClearPeerRttOverride(ulong clientId)
        {
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (_rttOverrideActive[i] && _rttOverrideClientIds[i] == clientId)
                {
                    _rttOverrideActive[i] = false;
                    _rttOverrideClientIds[i] = 0UL;
                    _rttOverrideMs[i] = 0f;
                    return;
                }
            }
        }

        public bool TryGetPeerRttMs(ulong clientId, out float rttMs)
        {
            for (int i = 0; i < MaxTrackedPeers; i++)
            {
                if (_rttOverrideActive[i] && _rttOverrideClientIds[i] == clientId)
                {
                    rttMs = _rttOverrideMs[i];
                    return true;
                }
            }

            NetworkManager nm = ResolveNetworkManager();
            if (IsHost && nm != null && clientId == nm.LocalClientId)
            {
                rttMs = 0f;
                return true;
            }

            if (nm != null && nm.IsListening && nm.NetworkConfig != null && nm.NetworkConfig.NetworkTransport != null)
            {
                float baseRtt = nm.NetworkConfig.NetworkTransport.GetCurrentRtt(clientId);
                rttMs = _simProfile.Enabled ? baseRtt + _simProfile.RttMs : baseRtt;
                return true;
            }

            if (_simProfile.Enabled)
            {
                rttMs = _simProfile.RttMs;
                return true;
            }

            rttMs = 0f;
            return false;
        }

        public void StartHost()
        {
            NetworkManager nm = ResolveNetworkManager();
            if (nm == null)
            {
                ResetSessionState();
                return;
            }

            if (nm.IsListening && (nm.IsHost || nm.IsServer))
            {
                BindNetworkManager(nm, bindApprovalIfUnset: false);
                SyncHostState(nm);
                return;
            }

            if (nm.IsListening)
            {
                ResetSessionState();
                return;
            }

            BindNetworkManager(nm, bindApprovalIfUnset: _bindApprovalCallbackWhenUnset);
            if (!nm.StartHost())
            {
                UnbindNetworkManager();
                ResetSessionState();
                return;
            }

            BindMessagingHandlers(nm);
            SyncHostState(nm);
        }

        public void StartClient(string lobbyOrAddress)
        {
            NetworkManager nm = ResolveNetworkManager();
            if (nm == null)
            {
                ResetSessionState();
                return;
            }

            if (nm.IsListening && nm.IsClient)
            {
                BindNetworkManager(nm, bindApprovalIfUnset: false);
                SyncClientState(nm);
                return;
            }

            if (nm.IsListening)
            {
                ResetSessionState();
                return;
            }

            BindNetworkManager(nm, bindApprovalIfUnset: false);
            if (!nm.StartClient())
            {
                UnbindNetworkManager();
                ResetSessionState();
                return;
            }

            BindMessagingHandlers(nm);
            SyncClientState(nm);
        }

        public void Disconnect()
        {
            NetworkManager nm = _boundNetworkManager != null ? _boundNetworkManager : ResolveNetworkManager();
            UnbindNetworkManager();

            if (nm != null && nm.IsListening && !nm.ShutdownInProgress)
                nm.Shutdown();

            ResetSessionState();
        }

        public void BroadcastSnapshot(
            int serverTick,
            IReadOnlyList<PlayerSnapshotState> players,
            IReadOnlyList<ZombieReplicationState> zombies)
        {
            if (!IsConnected || !IsHost)
                return;

            _lastKnownTick = serverTick;
            CoopSnapshotCodec.EncodeSnapshotWithHealth(serverTick, players, zombies, _snapshotTxBuffer, out int written);
            SendUnreliableSnapshot(new ReadOnlySpan<byte>(_snapshotTxBuffer, 0, written));
        }

        public void SendUnreliableSnapshot(ReadOnlySpan<byte> payload)
        {
            if (!IsConnected || !IsHost || payload.IsEmpty || payload.Length > CoopTransportFrameCodec.MaxSnapshotFrameBytes)
                return;

            NetworkManager nm = ResolveNetworkManager();
            if (nm == null || !nm.IsListening || !nm.IsServer)
                return;

            using (CoopProfilerMarkers.TransportSendFrame.Auto())
            {
                int len = payload.Length;
                payload.CopyTo(_snapshotTxBuffer);
                _totalBytesSent += len;
                _totalPacketsSent++;
                TotalSnapshotBytesSent += len;
                TotalSnapshotPacketsSent++;

                if (nm.CustomMessagingManager == null || nm.ConnectedClientsIds.Count == 0)
                    return;

                PopulateRemoteClientIds(nm);
                if (_remoteClientIdScratch.Count == 0)
                    return;

                using (var writer = new FastBufferWriter(len, Allocator.Temp))
                {
                    writer.WriteBytesSafe(_snapshotTxBuffer, len, 0);
                    nm.CustomMessagingManager.SendNamedMessage(
                        SnapshotChannelName,
                        _remoteClientIdScratch,
                        writer,
                        NetworkDelivery.UnreliableSequenced);
                }
            }
        }

        public void SendUnreliableInput(ReadOnlySpan<byte> payload)
        {
            if (!IsConnected || payload.IsEmpty || payload.Length > CoopMovementInputPacketCodec.MaxPacketBytes)
                return;

            using (CoopProfilerMarkers.TransportSendFrame.Auto())
            {
                int len = payload.Length;
                payload.CopyTo(_inputTxBuffer);
                _totalBytesSent += len;
                _totalPacketsSent++;
                TotalInputBytesSent += len;
                TotalInputPacketsSent++;

                if (IsHost)
                {
                    _inputRxQueue.TryEnqueue(LocalClientId, payload, dropOldestOnFull: true);
                    return;
                }

                NetworkManager nm = ResolveNetworkManager();
                if (nm == null || !nm.IsListening || !nm.IsConnectedClient || nm.CustomMessagingManager == null)
                    return;

                using (var writer = new FastBufferWriter(len, Allocator.Temp))
                {
                    writer.WriteBytesSafe(_inputTxBuffer, len, 0);
                    nm.CustomMessagingManager.SendNamedMessage(
                        InputChannelName,
                        NetworkManager.ServerClientId,
                        writer,
                        NetworkDelivery.Unreliable);
                }
            }
        }

        public void SendReliableCommand(ReadOnlySpan<byte> cmd)
        {
            if (!IsConnected || cmd.IsEmpty || cmd.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            using (CoopProfilerMarkers.TransportSendFrame.Auto())
            {
                int len = cmd.Length;
                cmd.CopyTo(_commandTxBuffer);
                _totalBytesSent += len;
                _totalPacketsSent++;
                TotalCommandBytesSent += len;
                TotalCommandPacketsSent++;

                if (IsHost)
                {
                    _commandRxQueue.TryEnqueue(LocalClientId, cmd, dropOldestOnFull: false);
                    return;
                }

                NetworkManager nm = ResolveNetworkManager();
                if (nm == null || !nm.IsListening || !nm.IsConnectedClient || nm.CustomMessagingManager == null)
                    return;

                using (var writer = new FastBufferWriter(len, Allocator.Temp))
                {
                    writer.WriteBytesSafe(_commandTxBuffer, len, 0);
                    nm.CustomMessagingManager.SendNamedMessage(
                        CommandChannelName,
                        NetworkManager.ServerClientId,
                        writer,
                        NetworkDelivery.ReliableSequenced);
                }
            }
        }

        public void SendReliableCommandToClient(ulong targetClientId, ReadOnlySpan<byte> cmd)
        {
            if (!IsConnected || !IsHost || cmd.IsEmpty || cmd.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            NetworkManager nm = ResolveNetworkManager();
            if (nm == null || !nm.IsListening || !nm.IsServer)
                return;

            using (CoopProfilerMarkers.TransportSendFrame.Auto())
            {
                int len = cmd.Length;
                cmd.CopyTo(_commandTxBuffer);
                _totalBytesSent += len;
                _totalPacketsSent++;
                TotalCommandBytesSent += len;
                TotalCommandPacketsSent++;

                if (targetClientId == nm.LocalClientId)
                {
                    _commandRxQueue.TryEnqueue(nm.LocalClientId, cmd, dropOldestOnFull: false);
                    return;
                }

                if (nm.CustomMessagingManager == null || !IsClientConnectedInNgo(nm, targetClientId))
                    return;

                using (var writer = new FastBufferWriter(len, Allocator.Temp))
                {
                    writer.WriteBytesSafe(_commandTxBuffer, len, 0);
                    nm.CustomMessagingManager.SendNamedMessage(
                        CommandChannelName,
                        targetClientId,
                        writer,
                        NetworkDelivery.ReliableSequenced);
                }
            }
        }

        public void BroadcastReliableCommandToClients(ReadOnlySpan<byte> cmd)
        {
            if (!IsConnected || !IsHost || cmd.IsEmpty || cmd.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            NetworkManager nm = ResolveNetworkManager();
            if (nm == null || !nm.IsListening || !nm.IsServer)
                return;

            using (CoopProfilerMarkers.TransportSendFrame.Auto())
            {
                int len = cmd.Length;
                cmd.CopyTo(_commandTxBuffer);
                _totalBytesSent += len;
                _totalPacketsSent++;
                TotalCommandBytesSent += len;
                TotalCommandPacketsSent++;

                if (nm.CustomMessagingManager == null || nm.ConnectedClientsIds.Count == 0)
                    return;

                PopulateRemoteClientIds(nm);
                if (_remoteClientIdScratch.Count == 0)
                    return;

                using (var writer = new FastBufferWriter(len, Allocator.Temp))
                {
                    writer.WriteBytesSafe(_commandTxBuffer, len, 0);
                    nm.CustomMessagingManager.SendNamedMessage(
                        CommandChannelName,
                        _remoteClientIdScratch,
                        writer,
                        NetworkDelivery.ReliableSequenced);
                }
            }
        }

        public void SendHeartbeat(int currentTick)
        {
            if (!IsConnected)
                return;

            NetworkManager nm = ResolveNetworkManager();
            if (nm == null || !nm.IsListening || nm.CustomMessagingManager == null)
                return;

            _lastKnownTick = currentTick;
            _heartbeatSequence++;
            byte senderSlot = (byte)(LocalPlayerSlot >= 1 && LocalPlayerSlot <= MaxTrackedPeers ? LocalPlayerSlot : 1);
            var frame = new CoopTransportHeartbeatFrame(
                senderSlot,
                _heartbeatSequence,
                currentTick,
                (float)_elapsedSeconds,
                IsHost,
                isAck: false);

            CoopTransportFrameCodec.EncodeHeartbeat(in frame, _heartbeatTxBuffer, out int written);

            if (IsHost)
            {
                if (nm.ConnectedClientsIds.Count == 0)
                    return;

                PopulateRemoteClientIds(nm);
                if (_remoteClientIdScratch.Count == 0)
                    return;

                _totalBytesSent += written;
                _totalPacketsSent++;
                TotalHeartbeatBytesSent += written;
                TotalHeartbeatPacketsSent++;
                using (var writer = new FastBufferWriter(written, Allocator.Temp))
                {
                    writer.WriteBytesSafe(_heartbeatTxBuffer, written, 0);
                    nm.CustomMessagingManager.SendNamedMessage(
                        HeartbeatChannelName,
                        _remoteClientIdScratch,
                        writer,
                        NetworkDelivery.Unreliable);
                }
                return;
            }

            if (!nm.IsConnectedClient)
                return;

            _totalBytesSent += written;
            _totalPacketsSent++;
            TotalHeartbeatBytesSent += written;
            TotalHeartbeatPacketsSent++;
            using (var writer = new FastBufferWriter(written, Allocator.Temp))
            {
                writer.WriteBytesSafe(_heartbeatTxBuffer, written, 0);
                nm.CustomMessagingManager.SendNamedMessage(
                    HeartbeatChannelName,
                    NetworkManager.ServerClientId,
                    writer,
                    NetworkDelivery.Unreliable);
            }
        }

        public void Pump(float deltaSeconds)
        {
            using (CoopProfilerMarkers.TransportPump.Auto())
            {
                if (deltaSeconds > 0f && !float.IsNaN(deltaSeconds))
                    _elapsedSeconds += deltaSeconds;

                if (_simProfile.Enabled)
                {
                    DrainSimulatedQueues(deltaSeconds);
                }

                NetworkManager nm = ResolveNetworkManager();
                if (nm != null && nm.IsListening)
                {
                    BindMessagingHandlers(nm);
                    IsHost = nm.IsHost;
                    IsConnected = nm.IsServer || nm.IsHost || nm.IsConnectedClient;
                    LocalClientId = nm.LocalClientId;
                    LocalPlayerSlot = ResolveLocalSlot(nm);
                    ConnectedPlayerCount = nm.IsServer
                        ? nm.ConnectedClientsIds.Count
                        : (nm.IsConnectedClient ? 1 : 0);

                    bool transportReadyForHeartbeats = nm.IsServer || nm.IsConnectedClient;
                    if (transportReadyForHeartbeats)
                    {
                        if (_heartbeatTracker.ShouldSendHeartbeat(_elapsedSeconds))
                        {
                            SendHeartbeat(_lastKnownTick);
                            _heartbeatTracker.MarkHeartbeatSent(_elapsedSeconds);
                        }

                        ProcessHeartbeatTimeouts(nm);
                    }
                }
                else
                {
                    IsHost = false;
                    IsConnected = false;
                    ConnectedPlayerCount = 0;
                }
            }
        }

        public bool TryDequeueReceivedSnapshot(
            out int serverTick,
            List<PlayerSnapshotState> playersOut,
            List<ZombieReplicationState> zombiesOut)
        {
            serverTick = 0;
            if (!_snapshotRxQueue.TryDequeueRawRef(out byte[] buffer, out int length, out _))
                return false;

            return CoopSnapshotCodec.TryDecodeSnapshotWithHealth(buffer, length, out serverTick, playersOut, zombiesOut);
        }

        public bool TryDequeueRawSnapshot(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            return _snapshotRxQueue.TryDequeue(destination, out bytesRead, out senderClientId);
        }

        public bool TryDequeueRawInput(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            return _inputRxQueue.TryDequeue(destination, out bytesRead, out senderClientId);
        }

        public bool TryDequeueReliableCommand(Span<byte> destination, out int bytesRead, out ulong senderClientId)
        {
            return _commandRxQueue.TryDequeue(destination, out bytesRead, out senderClientId);
        }

        public bool TryGetAssignedSlot(ulong clientId, out int slot)
        {
            if (_assignedSlots.TryGetValue(clientId, out slot))
                return true;

            if (_heartbeatTracker.TryGetSlot(ToTrackerKey(clientId), out slot))
                return true;

            CoopConnectionApprovalEvaluator evaluator = ActiveApprovalEvaluator;
            if (evaluator != null && evaluator.TryGetSlot(clientId, out slot))
                return true;

            slot = 0;
            return false;
        }

        public BandwidthTelemetryReport GetTelemetry()
        {
            long dropped = _snapshotRxQueue.DroppedCount + _inputRxQueue.DroppedCount + _commandRxQueue.DroppedCount + SimulatedPacketsDropped;
            return new BandwidthTelemetryReport(_elapsedSeconds, _totalBytesSent, _totalPacketsSent, dropped);
        }

        private void DrainSimulatedQueues(float deltaSeconds)
        {
            if (deltaSeconds > 0f && !float.IsNaN(deltaSeconds))
            {
                double dt = deltaSeconds;
                _simSnapshotRxQueue?.AdvanceTime(dt);
                _simInputRxQueue?.AdvanceTime(dt);
                _simCommandRxQueue?.AdvanceTime(dt);
            }

            if (_simSnapshotRxQueue != null)
            {
                while (_simSnapshotRxQueue.TryDequeueReady(_simDrainScratch, out int len, out ulong senderId))
                {
                    _snapshotRxQueue.TryEnqueue(
                        senderId,
                        new ReadOnlySpan<byte>(_simDrainScratch, 0, len),
                        dropOldestOnFull: true);
                }
            }

            if (_simInputRxQueue != null)
            {
                while (_simInputRxQueue.TryDequeueReady(_simDrainScratch, out int len, out ulong senderId))
                {
                    _inputRxQueue.TryEnqueue(
                        senderId,
                        new ReadOnlySpan<byte>(_simDrainScratch, 0, len),
                        dropOldestOnFull: true);
                }
            }

            if (_simCommandRxQueue != null)
            {
                while (_simCommandRxQueue.TryDequeueReady(_simDrainScratch, out int len, out ulong senderId))
                {
                    _commandRxQueue.TryEnqueue(
                        senderId,
                        new ReadOnlySpan<byte>(_simDrainScratch, 0, len),
                        dropOldestOnFull: false);
                }
            }
        }

        public void NotifyPeerApproved(ulong clientId, int assignedSlot)
        {
            int clampedSlot = assignedSlot >= 1 && assignedSlot <= MaxTrackedPeers ? assignedSlot : 1;
            _assignedSlots[clientId] = clampedSlot;
            _timedOutSuppression.Remove(clientId);

            if (clientId != LocalClientId || !IsHost)
                _heartbeatTracker.RegisterPeer(ToTrackerKey(clientId), clampedSlot, _elapsedSeconds);

            NetworkManager nm = ResolveNetworkManager();
            if (nm == null || !nm.IsListening)
                EmitPeerConnectedOnce(clientId, clampedSlot, clientId == LocalClientId);
        }

        public void NotifyPeerRejected(ulong clientId, string reason)
        {
            _assignedSlots.Remove(clientId);
            _heartbeatTracker.UnregisterPeer(ToTrackerKey(clientId));
            PeerRejected?.Invoke(new CoopTransportPeerEvent(
                clientId,
                0,
                isLocalClient: false,
                CoopDisconnectReason.ConnectionRejected,
                reason ?? string.Empty));
        }

        public void NotifyPeerDisconnectedExternal(
            ulong clientId,
            int assignedSlot,
            CoopDisconnectReason reason,
            string detail)
        {
            if (_timedOutSuppression.Remove(clientId))
                return;

            int resolvedSlot = assignedSlot > 0
                ? assignedSlot
                : (TryGetAssignedSlot(clientId, out int trackedSlot) ? trackedSlot : 0);

            _assignedSlots.Remove(clientId);
            _emittedPeerConnected.Remove(clientId);
            _heartbeatTracker.UnregisterPeer(ToTrackerKey(clientId));
            ClearPeerRttOverride(clientId);

            bool isLocal = clientId == LocalClientId;
            PeerDisconnected?.Invoke(new CoopTransportPeerEvent(
                clientId,
                resolvedSlot,
                isLocal,
                reason,
                detail ?? string.Empty));
        }

        public void EnqueueCommandFromRpc(ulong senderClientId, ReadOnlySpan<byte> cmd)
        {
            if (cmd.IsEmpty || cmd.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            _commandRxQueue.TryEnqueue(senderClientId, cmd, dropOldestOnFull: false);
        }

        public void ReceiveHeartbeatFromRpc(ulong senderClientId, uint sequence, int tick)
        {
            int slot = TryGetAssignedSlot(senderClientId, out int resolvedSlot)
                ? resolvedSlot
                : (senderClientId == NetworkManager.ServerClientId ? 1 : 0);

            var frame = new CoopTransportHeartbeatFrame(
                (byte)(slot >= 0 && slot <= MaxTrackedPeers ? slot : 0),
                sequence,
                tick,
                (float)_elapsedSeconds,
                senderClientId == NetworkManager.ServerClientId,
                isAck: false);

            ProcessReceivedHeartbeat(senderClientId, in frame);
        }

        private void SyncHostState(NetworkManager nm)
        {
            IsHost = nm.IsHost;
            IsConnected = true;
            LocalClientId = nm.LocalClientId;
            LocalPlayerSlot = ResolveLocalSlot(nm);
            _assignedSlots[LocalClientId] = LocalPlayerSlot;
            ConnectedPlayerCount = nm.ConnectedClientsIds.Count;

            IReadOnlyList<ulong> connectedIds = nm.ConnectedClientsIds;
            for (int i = 0; i < connectedIds.Count; i++)
            {
                ulong cid = connectedIds[i];
                if (cid == nm.LocalClientId)
                    continue;

                int slot = TryGetAssignedSlot(cid, out int existingSlot) ? existingSlot : ResolveFallbackClientSlot(cid);
                _assignedSlots[cid] = slot;
                _heartbeatTracker.RegisterPeer(ToTrackerKey(cid), slot, _elapsedSeconds);
            }
        }

        private void SyncClientState(NetworkManager nm)
        {
            IsHost = nm.IsHost;
            IsConnected = nm.IsConnectedClient;
            LocalClientId = nm.LocalClientId;
            LocalPlayerSlot = ResolveLocalSlot(nm);
            ConnectedPlayerCount = nm.IsConnectedClient ? 1 : 0;

            if (nm.IsConnectedClient && !IsHost)
                _heartbeatTracker.RegisterPeer(ToTrackerKey(NetworkManager.ServerClientId), 1, _elapsedSeconds);
        }

        private void BindNetworkManager(NetworkManager nm, bool bindApprovalIfUnset)
        {
            if (_boundNetworkManager != null && _boundNetworkManager != nm)
                UnbindNetworkManager();

            _boundNetworkManager = nm;

            if (bindApprovalIfUnset && nm.ConnectionApprovalCallback == null)
            {
                if (_externalApprovalEvaluator == null && _ownedApprovalEvaluator == null)
                {
                    _ownedApprovalEvaluator = new CoopConnectionApprovalEvaluator(
                        BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex,
                        CoopConnectionApprovalCodec.CurrentProtocolVersion,
                        CoopConnectionApprovalCodec.DefaultBuildTag,
                        MaxTrackedPeers);
                }
                nm.ConnectionApprovalCallback = HandleOwnedConnectionApproval;
                _ownsApprovalCallback = true;
            }

            if (!_lifecycleCallbacksBound)
            {
                nm.OnClientConnectedCallback += HandleNgoClientConnected;
                if (_bindApprovalCallbackWhenUnset)
                {
                    nm.OnClientDisconnectCallback += HandleNgoClientDisconnected;
                    nm.OnTransportFailure += HandleNgoTransportFailure;
                }
                _lifecycleCallbacksBound = true;
            }

            BindMessagingHandlers(nm);
        }

        private void BindMessagingHandlers(NetworkManager nm)
        {
            if (_messagingBound || nm == null || nm.CustomMessagingManager == null)
                return;

            nm.CustomMessagingManager.RegisterNamedMessageHandler(SnapshotChannelName, HandleNamedSnapshotMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(InputChannelName, HandleNamedInputMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(CommandChannelName, HandleNamedCommandMessage);
            nm.CustomMessagingManager.RegisterNamedMessageHandler(HeartbeatChannelName, HandleNamedHeartbeatMessage);
            _messagingBound = true;
        }

        private void UnbindNetworkManager()
        {
            NetworkManager nm = _boundNetworkManager;
            if (nm == null)
            {
                _messagingBound = false;
                _lifecycleCallbacksBound = false;
                _ownsApprovalCallback = false;
                return;
            }

            if (_messagingBound && nm.CustomMessagingManager != null)
            {
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(SnapshotChannelName);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(InputChannelName);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(CommandChannelName);
                nm.CustomMessagingManager.UnregisterNamedMessageHandler(HeartbeatChannelName);
            }
            _messagingBound = false;

            if (_lifecycleCallbacksBound)
            {
                nm.OnClientConnectedCallback -= HandleNgoClientConnected;
                if (_bindApprovalCallbackWhenUnset)
                {
                    nm.OnClientDisconnectCallback -= HandleNgoClientDisconnected;
                    nm.OnTransportFailure -= HandleNgoTransportFailure;
                }
            }
            _lifecycleCallbacksBound = false;

            if (_ownsApprovalCallback && nm.ConnectionApprovalCallback == HandleOwnedConnectionApproval)
                nm.ConnectionApprovalCallback = null;
            _ownsApprovalCallback = false;

            _boundNetworkManager = null;
        }

        private void HandleOwnedConnectionApproval(
            NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            CoopConnectionApprovalEvaluator evaluator = ActiveApprovalEvaluator;
            if (evaluator == null)
            {
                response.Approved = true;
                response.CreatePlayerObject = _boundNetworkManager != null && _boundNetworkManager.NetworkConfig.PlayerPrefab != null;
                response.Pending = false;
                return;
            }

            bool isHostLocal = request.ClientNetworkId == NetworkManager.ServerClientId;
            int currentWave = _waveProvider != null ? _waveProvider() : 0;
            bool accepting = IsConnected || isHostLocal;

            CoopConnectionApprovalDecision decision = evaluator.Evaluate(
                request.ClientNetworkId,
                request.Payload,
                currentWave,
                isHostLocal,
                accepting);

            response.Approved = decision.Approved;
            response.CreatePlayerObject = decision.Approved && _boundNetworkManager != null && _boundNetworkManager.NetworkConfig.PlayerPrefab != null;
            response.Reason = decision.ReasonText;
            response.Pending = false;

            if (decision.Approved)
                NotifyPeerApproved(request.ClientNetworkId, decision.AssignedSlot);
            else
                NotifyPeerRejected(request.ClientNetworkId, decision.ReasonText);
        }

        private void HandleNgoClientConnected(ulong clientId)
        {
            NetworkManager nm = ResolveNetworkManager();
            if (nm == null)
                return;

            BindMessagingHandlers(nm);
            LocalClientId = nm.LocalClientId;

            if (nm.IsServer)
            {
                ConnectedPlayerCount = nm.ConnectedClientsIds.Count;
                int slot = TryGetAssignedSlot(clientId, out int knownSlot)
                    ? knownSlot
                    : (clientId == nm.LocalClientId ? 1 : ResolveFallbackClientSlot(clientId));

                _assignedSlots[clientId] = slot;
                if (clientId != nm.LocalClientId)
                    _heartbeatTracker.RegisterPeer(ToTrackerKey(clientId), slot, _elapsedSeconds);

                EmitPeerConnectedOnce(clientId, slot, clientId == nm.LocalClientId);
                return;
            }

            if (clientId == nm.LocalClientId)
            {
                IsConnected = true;
                ConnectedPlayerCount = 1;
                LocalPlayerSlot = ResolveLocalSlot(nm);
                _assignedSlots[clientId] = LocalPlayerSlot;
                _heartbeatTracker.RegisterPeer(ToTrackerKey(NetworkManager.ServerClientId), 1, _elapsedSeconds);
                EmitPeerConnectedOnce(clientId, LocalPlayerSlot, isLocalClient: true);
            }
        }

        private void HandleNgoClientDisconnected(ulong clientId)
        {
            NetworkManager nm = ResolveNetworkManager();
            if (nm == null)
                return;

            if (nm.IsServer)
            {
                int slot = TryGetAssignedSlot(clientId, out int knownSlot) ? knownSlot : 0;
                ActiveApprovalEvaluator?.ReleaseSlot(clientId);
                CoopDisconnectReason reason = IsHeartbeatTimeoutText(nm.DisconnectReason)
                    ? CoopDisconnectReason.HeartbeatTimeout
                    : CoopDisconnectReason.GracefulDisconnect;
                NotifyPeerDisconnectedExternal(clientId, slot, reason, nm.DisconnectReason);
                ConnectedPlayerCount = nm.ConnectedClientsIds.Count;
                return;
            }

            if (clientId == nm.LocalClientId || clientId == NetworkManager.ServerClientId)
            {
                CoopDisconnectReason reason = IsHeartbeatTimeoutText(nm.DisconnectReason)
                    ? CoopDisconnectReason.HeartbeatTimeout
                    : CoopDisconnectReason.GracefulDisconnect;
                NotifyPeerDisconnectedExternal(clientId, LocalPlayerSlot, reason, nm.DisconnectReason);
                Disconnect();
            }
        }

        private void HandleNgoTransportFailure()
        {
            NotifyPeerDisconnectedExternal(
                LocalClientId,
                LocalPlayerSlot,
                CoopDisconnectReason.TransportFailure,
                "TransportFailure");
            Disconnect();
        }

        private void HandleNamedSnapshotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (IsHost)
                return;

            if (senderClientId != NetworkManager.ServerClientId)
            {
                RejectedSpoofedSnapshotPackets++;
                return;
            }

            int readable = reader.Length - reader.Position;
            if (readable <= 0 || readable > CoopTransportFrameCodec.MaxSnapshotFrameBytes)
                return;

            reader.ReadBytesSafe(ref _rxScratchBuffer, readable, 0);
            TotalSnapshotPacketsReceived++;
            TotalSnapshotBytesReceived += readable;
            var span = new ReadOnlySpan<byte>(_rxScratchBuffer, 0, readable);
            if (_simProfile.Enabled && _simSnapshotRxQueue != null)
            {
                _simSnapshotRxQueue.TryEnqueue(senderClientId, span);
                return;
            }

            _snapshotRxQueue.TryEnqueue(
                senderClientId,
                span,
                dropOldestOnFull: true);
        }

        private void HandleNamedInputMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsHost)
            {
                RejectedSpoofedInputPackets++;
                return;
            }

            int readable = reader.Length - reader.Position;
            if (readable <= 0 || readable > CoopMovementInputPacketCodec.MaxPacketBytes)
                return;

            reader.ReadBytesSafe(ref _rxScratchBuffer, readable, 0);
            TotalInputPacketsReceived++;
            TotalInputBytesReceived += readable;
            var span = new ReadOnlySpan<byte>(_rxScratchBuffer, 0, readable);
            if (_simProfile.Enabled && _simInputRxQueue != null)
            {
                _simInputRxQueue.TryEnqueue(senderClientId, span);
                return;
            }

            _inputRxQueue.TryEnqueue(
                senderClientId,
                span,
                dropOldestOnFull: true);
        }

        private void HandleNamedCommandMessage(ulong senderClientId, FastBufferReader reader)
        {
            int readable = reader.Length - reader.Position;
            if (readable <= 0 || readable > CoopTransportFrameCodec.MaxReliableCommandBytes)
                return;

            reader.ReadBytesSafe(ref _rxScratchBuffer, readable, 0);
            TotalCommandPacketsReceived++;
            TotalCommandBytesReceived += readable;
            var span = new ReadOnlySpan<byte>(_rxScratchBuffer, 0, readable);
            if (_simProfile.Enabled && _simCommandRxQueue != null)
            {
                _simCommandRxQueue.TryEnqueue(senderClientId, span);
                return;
            }

            EnqueueCommandFromRpc(senderClientId, span);
        }

        private void HandleNamedHeartbeatMessage(ulong senderClientId, FastBufferReader reader)
        {
            int readable = reader.Length - reader.Position;
            if (readable < CoopTransportFrameCodec.HeartbeatFrameBytes || readable > _rxScratchBuffer.Length)
                return;

            reader.ReadBytesSafe(ref _rxScratchBuffer, readable, 0);
            TotalHeartbeatPacketsReceived++;
            TotalHeartbeatBytesReceived += readable;
            if (!CoopTransportFrameCodec.TryDecodeHeartbeat(
                    new ReadOnlySpan<byte>(_rxScratchBuffer, 0, readable),
                    out CoopTransportHeartbeatFrame frame))
            {
                return;
            }

            ProcessReceivedHeartbeat(senderClientId, in frame);
        }

        private void ProcessReceivedHeartbeat(ulong senderClientId, in CoopTransportHeartbeatFrame frame)
        {
            ulong trackerKey = ToTrackerKey(senderClientId);
            if (!_heartbeatTracker.RecordHeartbeat(trackerKey, frame.Sequence, _elapsedSeconds))
            {
                NetworkManager nm = ResolveNetworkManager();
                bool allowedAutoRegister = (!IsHost && senderClientId == NetworkManager.ServerClientId)
                    || nm == null
                    || !nm.IsListening
                    || IsClientConnectedInNgo(nm, senderClientId);

                if (allowedAutoRegister)
                {
                    int slot = frame.SenderSlot >= 1 && frame.SenderSlot <= MaxTrackedPeers
                        ? frame.SenderSlot
                        : (TryGetAssignedSlot(senderClientId, out int knownSlot) ? knownSlot : 1);
                    _heartbeatTracker.RegisterPeer(trackerKey, slot, _elapsedSeconds);
                    _heartbeatTracker.RecordHeartbeat(trackerKey, frame.Sequence, _elapsedSeconds);
                }
            }

            HeartbeatReceived?.Invoke(senderClientId, frame);
        }

        private void ProcessHeartbeatTimeouts(NetworkManager nm)
        {
            Span<ulong> timedOut = stackalloc ulong[CoopPeerHeartbeatTracker.MaxTrackedPeers];
            int count = _heartbeatTracker.CollectTimedOutPeers(_elapsedSeconds, timedOut);
            for (int i = 0; i < count; i++)
            {
                ulong trackerKey = timedOut[i];
                ulong peerClientId = FromTrackerKey(trackerKey);
                int slot = _heartbeatTracker.TryGetSlot(trackerKey, out int trackedSlot)
                    ? trackedSlot
                    : (TryGetAssignedSlot(peerClientId, out int assignedSlot) ? assignedSlot : 0);

                _heartbeatTracker.UnregisterPeer(trackerKey);

                if (IsHost && nm.IsServer)
                {
                    if (peerClientId == nm.LocalClientId)
                        continue;

                    ActiveApprovalEvaluator?.ReleaseSlot(peerClientId);
                    _assignedSlots.Remove(peerClientId);
                    _emittedPeerConnected.Remove(peerClientId);

                    if (!_timedOutSuppression.Contains(peerClientId))
                        _timedOutSuppression.Add(peerClientId);

                    if (IsClientConnectedInNgo(nm, peerClientId))
                        nm.DisconnectClient(peerClientId, "HeartbeatTimeout");

                    PeerDisconnected?.Invoke(new CoopTransportPeerEvent(
                        peerClientId,
                        slot,
                        isLocalClient: false,
                        CoopDisconnectReason.HeartbeatTimeout,
                        "HeartbeatTimeout"));
                }
                else if (!IsHost && peerClientId == NetworkManager.ServerClientId)
                {
                    _assignedSlots.Remove(NetworkManager.ServerClientId);
                    _emittedPeerConnected.Remove(nm.LocalClientId);

                    PeerDisconnected?.Invoke(new CoopTransportPeerEvent(
                        NetworkManager.ServerClientId,
                        1,
                        isLocalClient: false,
                        CoopDisconnectReason.HeartbeatTimeout,
                        "HeartbeatTimeout"));

                    Disconnect();
                    break;
                }
            }
        }

        private void EmitPeerConnectedOnce(ulong clientId, int slot, bool isLocalClient)
        {
            if (_emittedPeerConnected.Contains(clientId))
                return;

            _emittedPeerConnected.Add(clientId);
            PeerConnected?.Invoke(new CoopTransportPeerEvent(clientId, slot, isLocalClient));
        }

        private void PopulateRemoteClientIds(NetworkManager nm)
        {
            _remoteClientIdScratch.Clear();
            IReadOnlyList<ulong> connected = nm.ConnectedClientsIds;
            for (int i = 0; i < connected.Count; i++)
            {
                ulong cid = connected[i];
                if (cid != nm.LocalClientId)
                    _remoteClientIdScratch.Add(cid);
            }
        }

        private static bool IsClientConnectedInNgo(NetworkManager nm, ulong clientId)
        {
            IReadOnlyList<ulong> connected = nm.ConnectedClientsIds;
            for (int i = 0; i < connected.Count; i++)
            {
                if (connected[i] == clientId)
                    return true;
            }
            return false;
        }

        private int ResolveLocalSlot(NetworkManager nm)
        {
            if (nm == null)
                return 0;

            if (nm.IsHost || nm.IsServer || nm.LocalClientId == NetworkManager.ServerClientId)
                return 1;

            if (_assignedSlots.TryGetValue(nm.LocalClientId, out int knownSlot))
                return knownSlot;

            return ResolveFallbackClientSlot(nm.LocalClientId);
        }

        private static int ResolveFallbackClientSlot(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId)
                return 1;

            return (int)(((clientId - 1UL) % 3UL) + 2UL);
        }

        private static ulong ToTrackerKey(ulong clientId)
        {
            return clientId == 0UL ? HostTrackerSentinelId : clientId;
        }

        private static ulong FromTrackerKey(ulong trackerKey)
        {
            return trackerKey == HostTrackerSentinelId ? NetworkManager.ServerClientId : trackerKey;
        }

        private static bool IsHeartbeatTimeoutText(string reason)
        {
            return !string.IsNullOrEmpty(reason)
                && reason.IndexOf("Heartbeat", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void ResetSessionState()
        {
            IsHost = false;
            IsConnected = false;
            ConnectedPlayerCount = 0;
            LocalClientId = 0UL;
            LocalPlayerSlot = 0;
            TotalSnapshotPacketsSent = 0L;
            TotalSnapshotBytesSent = 0L;
            TotalSnapshotPacketsReceived = 0L;
            TotalSnapshotBytesReceived = 0L;
            RejectedSpoofedSnapshotPackets = 0L;
            TotalInputPacketsSent = 0L;
            TotalInputBytesSent = 0L;
            TotalInputPacketsReceived = 0L;
            TotalInputBytesReceived = 0L;
            RejectedSpoofedInputPackets = 0L;
            TotalCommandPacketsSent = 0L;
            TotalCommandBytesSent = 0L;
            TotalCommandPacketsReceived = 0L;
            TotalCommandBytesReceived = 0L;
            TotalHeartbeatPacketsSent = 0L;
            TotalHeartbeatBytesSent = 0L;
            TotalHeartbeatPacketsReceived = 0L;
            TotalHeartbeatBytesReceived = 0L;

            _snapshotRxQueue.Clear();
            _inputRxQueue.Clear();
            _commandRxQueue.Clear();
            _simSnapshotRxQueue?.Reset();
            _simInputRxQueue?.Reset();
            _simCommandRxQueue?.Reset();
            _heartbeatTracker.Reset();
            _assignedSlots.Clear();
            _emittedPeerConnected.Clear();
            _timedOutSuppression.Clear();
            _remoteClientIdScratch.Clear();
            Array.Clear(_rttOverrideActive, 0, MaxTrackedPeers);
            Array.Clear(_rttOverrideClientIds, 0, MaxTrackedPeers);
            Array.Clear(_rttOverrideMs, 0, MaxTrackedPeers);
            _ownedApprovalEvaluator?.Reset();
        }
    }
}
#endif
