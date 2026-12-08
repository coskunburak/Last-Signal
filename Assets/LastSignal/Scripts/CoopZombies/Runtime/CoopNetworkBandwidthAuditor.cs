using System;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S030 Zero-Allocation Runtime Network Bandwidth Auditor &amp; Proof Exporter.
    /// Aggregates Host + Client (slots 1..4) per-channel wire throughput into
    /// <see cref="CoopNetworkBandwidthLedger"/> with 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopNetworkBandwidthAuditor : MonoBehaviour
    {
        private struct PeerSampleCursor
        {
            public bool Bound;
            public bool IsHost;
            public int Slot;
            public ICoopNetworkTransport Transport;
            public long LastSnapshotTx;
            public long LastInputTx;
            public long LastCommandTx;
            public long LastHeartbeatTx;
            public long LastSnapshotRx;
            public long LastSnapshotPacketsTx;
            public long LastSnapshotPacketsRx;
            public long LastInputRx;
            public long LastCommandRx;
            public long LastHeartbeatRx;
            public long LastGenericTx;
            public long LastDropped;
        }

        [SerializeField] private bool _autoSampleInUpdate = true;

        private readonly CoopNetworkBandwidthLedger _ledger = new CoopNetworkBandwidthLedger();
        private readonly PeerSampleCursor[] _peerCursors = new PeerSampleCursor[CoopSnapshotCodec.MaxPlayers];

        private CoopSnapshotBroadcaster _broadcaster;
        private CoopSnapshotReceiver _receiver;
        private bool _isBound;
        private int _lastBroadcasterSnapshotBytes;
        private long _lastBroadcasterSentCount;
        private int _lastReceiverSnapshotBytes;
        private long _lastReceiverAcceptedCount;

        public CoopNetworkBandwidthLedger Ledger => _ledger;
        public bool IsSamplingActive => _isBound;
        public double LastSampleHostKBps { get; private set; }
        public double LastSamplePeakClientKBps { get; private set; }
        public bool Meets80KbpsBudget => _ledger.BuildSnapshot().Meets80KbpsBudget;

        public void SetAutoSampleInUpdate(bool enabled)
        {
            _autoSampleInUpdate = enabled;
        }

        private void Awake()
        {
            if (_broadcaster == null)
                _broadcaster = GetComponent<CoopSnapshotBroadcaster>();
            if (_receiver == null)
                _receiver = GetComponent<CoopSnapshotReceiver>();
        }

        public void BindSinglePeer(
            ICoopNetworkTransport transport,
            CoopSnapshotBroadcaster broadcaster = null,
            CoopSnapshotReceiver receiver = null,
            int localSlot = 1)
        {
            Unbind();
            int clampedSlot = Mathf.Clamp(localSlot, 1, CoopSnapshotCodec.MaxPlayers);
            bool isHost = transport != null && transport.IsHost;
            BindPeerSlot(clampedSlot, transport, isHost);
            BindSnapshotEndpoints(broadcaster, receiver);
        }

        public void BindPeerSlot(int slot, ICoopNetworkTransport transport, bool isHost = false)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            int idx = slot - 1;
            _peerCursors[idx] = default;

            if (transport == null)
            {
                RefreshBoundFlag();
                return;
            }

            var cursor = new PeerSampleCursor
            {
                Bound = true,
                IsHost = isHost || transport.IsHost,
                Slot = slot,
                Transport = transport
            };
            SeedCursorBaselines(ref cursor);
            _peerCursors[idx] = cursor;
            _isBound = true;
        }

        public void BindSnapshotEndpoints(CoopSnapshotBroadcaster broadcaster, CoopSnapshotReceiver receiver)
        {
            _broadcaster = broadcaster;
            _receiver = receiver;
            _lastBroadcasterSentCount = broadcaster != null ? broadcaster.TotalSnapshotsSent : 0L;
            _lastBroadcasterSnapshotBytes = broadcaster != null ? broadcaster.LastBytesWritten : 0;
            _lastReceiverAcceptedCount = receiver != null ? receiver.AcceptedSnapshotCount : 0L;
            _lastReceiverSnapshotBytes = receiver != null ? receiver.LastAcceptedBytes : 0;
            if (broadcaster != null || receiver != null)
                _isBound = true;
        }

        public void SampleStep(float deltaSeconds)
        {
            if (!_isBound || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f)
                return;

            using (CoopProfilerMarkers.NetworkBandwidthAudit.Auto())
            {
                _ledger.AdvanceTime(deltaSeconds);

                for (int i = 0; i < _peerCursors.Length; i++)
                {
                    if (!_peerCursors[i].Bound || _peerCursors[i].Transport == null)
                        continue;

                    SamplePeerCursor(ref _peerCursors[i]);
                }

                if (_broadcaster != null && _broadcaster.TotalSnapshotsSent > _lastBroadcasterSentCount)
                {
                    _lastBroadcasterSentCount = _broadcaster.TotalSnapshotsSent;
                    int snapBytes = _broadcaster.LastBytesWritten;
                    if (snapBytes > _lastBroadcasterSnapshotBytes)
                        _lastBroadcasterSnapshotBytes = snapBytes;
                    if (snapBytes > 0)
                    {
                        if (_broadcaster.BoundTransport == null)
                            _ledger.RecordHostTx(CoopBandwidthChannel.Snapshot, snapBytes);
                        else
                            _ledger.ObserveSnapshotPayloadBytes(snapBytes);
                    }
                }

                if (_receiver != null && _receiver.AcceptedSnapshotCount > _lastReceiverAcceptedCount)
                {
                    _lastReceiverAcceptedCount = _receiver.AcceptedSnapshotCount;
                    int rxBytes = _receiver.LastAcceptedBytes;
                    if (rxBytes > _lastReceiverSnapshotBytes)
                        _lastReceiverSnapshotBytes = rxBytes;
                    if (rxBytes > 0)
                        _ledger.ObserveSnapshotPayloadBytes(rxBytes);
                }

                CoopNetworkBandwidthSnapshot snap = _ledger.BuildSnapshot();
                LastSampleHostKBps = Math.Max(snap.HostAverageKilobytesPerSecond, snap.HostPeakRollingKilobytesPerSecond);
                LastSamplePeakClientKBps = snap.PeakClientCombinedKilobytesPerSecond;
            }
        }

        public CoopNetworkBandwidthSnapshot CaptureSnapshot()
        {
            return _ledger.BuildSnapshot();
        }

        public bool WriteProofReceiptJson(
            string outputPath,
            float simRttMs,
            float simJitterMs,
            float simPacketLossRate,
            int playersConnected,
            string sprintTag = "S030")
        {
            if (string.IsNullOrWhiteSpace(outputPath))
                return false;

            try
            {
                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                CoopNetworkBandwidthSnapshot snapshot = _ledger.BuildSnapshot();
                string json = snapshot.ToJsonInvariant(
                    sprintTag,
                    simRttMs,
                    simJitterMs,
                    simPacketLossRate,
                    playersConnected);
                File.WriteAllText(outputPath, json);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CoopNetworkBandwidthAuditor] Failed to write proof receipt to {outputPath}: {ex.Message}");
                return false;
            }
        }

        public void ResetMetrics()
        {
            _ledger.Reset();
            LastSampleHostKBps = 0.0;
            LastSamplePeakClientKBps = 0.0;
            _lastBroadcasterSentCount = _broadcaster != null ? _broadcaster.TotalSnapshotsSent : 0L;
            _lastBroadcasterSnapshotBytes = 0;
            _lastReceiverAcceptedCount = _receiver != null ? _receiver.AcceptedSnapshotCount : 0L;
            _lastReceiverSnapshotBytes = 0;

            for (int i = 0; i < _peerCursors.Length; i++)
            {
                if (_peerCursors[i].Bound && _peerCursors[i].Transport != null)
                    SeedCursorBaselines(ref _peerCursors[i]);
            }
        }

        public void Unbind()
        {
            for (int i = 0; i < _peerCursors.Length; i++)
                _peerCursors[i] = default;

            _broadcaster = null;
            _receiver = null;
            _isBound = false;
            _lastBroadcasterSentCount = 0L;
            _lastBroadcasterSnapshotBytes = 0;
            _lastReceiverAcceptedCount = 0L;
            _lastReceiverSnapshotBytes = 0;
        }

        private void Update()
        {
            if (!_autoSampleInUpdate || !_isBound)
                return;

            SampleStep(Time.unscaledDeltaTime);
        }

        private void OnDisable()
        {
            Unbind();
        }

        private void OnDestroy()
        {
            Unbind();
            _ledger.Reset();
        }

        private void RefreshBoundFlag()
        {
            bool any = _broadcaster != null || _receiver != null;
            for (int i = 0; i < _peerCursors.Length && !any; i++)
            {
                if (_peerCursors[i].Bound)
                    any = true;
            }
            _isBound = any;
        }

        private void SamplePeerCursor(ref PeerSampleCursor cursor)
        {
            ICoopNetworkTransport transport = cursor.Transport;
            BandwidthTelemetryReport generic = transport.GetTelemetry();
            long deltaDropped = generic.TotalPacketsDropped - cursor.LastDropped;
            if (deltaDropped > 0L)
            {
                cursor.LastDropped = generic.TotalPacketsDropped;
                _ledger.RecordDroppedPackets(deltaDropped);
            }
            else if (generic.TotalPacketsDropped < cursor.LastDropped)
            {
                cursor.LastDropped = generic.TotalPacketsDropped;
            }

#if LS_HAS_NGO
            if (transport is NgoTransportAdapter ngo)
            {
                long dSnapTx = ReadPositiveDelta(ngo.TotalSnapshotBytesSent, ref cursor.LastSnapshotTx);
                long dSnapPktsTx = ReadPositiveDelta(ngo.TotalSnapshotPacketsSent, ref cursor.LastSnapshotPacketsTx);
                long dInTx = ReadPositiveDelta(ngo.TotalInputBytesSent, ref cursor.LastInputTx);
                long dCmdTx = ReadPositiveDelta(ngo.TotalCommandBytesSent, ref cursor.LastCommandTx);
                long dHbTx = ReadPositiveDelta(ngo.TotalHeartbeatBytesSent, ref cursor.LastHeartbeatTx);

                long dSnapRx = ReadPositiveDelta(ngo.TotalSnapshotBytesReceived, ref cursor.LastSnapshotRx);
                long dSnapPktsRx = ReadPositiveDelta(ngo.TotalSnapshotPacketsReceived, ref cursor.LastSnapshotPacketsRx);
                long dInRx = ReadPositiveDelta(ngo.TotalInputBytesReceived, ref cursor.LastInputRx);
                long dCmdRx = ReadPositiveDelta(ngo.TotalCommandBytesReceived, ref cursor.LastCommandRx);
                long dHbRx = ReadPositiveDelta(ngo.TotalHeartbeatBytesReceived, ref cursor.LastHeartbeatRx);

                if (cursor.IsHost)
                {
                    RecordHostTxDelta(CoopBandwidthChannel.Snapshot, dSnapTx, dSnapPktsTx);
                    RecordHostTxDelta(CoopBandwidthChannel.MovementInput, dInTx);
                    RecordHostTxDelta(CoopBandwidthChannel.ReliableCommand, dCmdTx);
                    RecordHostTxDelta(CoopBandwidthChannel.Heartbeat, dHbTx);

                    RecordHostRxDelta(CoopBandwidthChannel.Snapshot, dSnapRx);
                    RecordHostRxDelta(CoopBandwidthChannel.MovementInput, dInRx);
                    RecordHostRxDelta(CoopBandwidthChannel.ReliableCommand, dCmdRx);
                    RecordHostRxDelta(CoopBandwidthChannel.Heartbeat, dHbRx);
                }
                else
                {
                    RecordClientTxDelta(cursor.Slot, CoopBandwidthChannel.Snapshot, dSnapTx);
                    RecordClientTxDelta(cursor.Slot, CoopBandwidthChannel.MovementInput, dInTx);
                    RecordClientTxDelta(cursor.Slot, CoopBandwidthChannel.ReliableCommand, dCmdTx);
                    RecordClientTxDelta(cursor.Slot, CoopBandwidthChannel.Heartbeat, dHbTx);

                    RecordClientRxDelta(cursor.Slot, CoopBandwidthChannel.Snapshot, dSnapRx, dSnapPktsRx);
                    RecordClientRxDelta(cursor.Slot, CoopBandwidthChannel.MovementInput, dInRx);
                    RecordClientRxDelta(cursor.Slot, CoopBandwidthChannel.ReliableCommand, dCmdRx);
                    RecordClientRxDelta(cursor.Slot, CoopBandwidthChannel.Heartbeat, dHbRx);
                }

                cursor.LastGenericTx = generic.TotalBytesSent;
                return;
            }
#endif

            long deltaGenericTx = ReadPositiveDelta(generic.TotalBytesSent, ref cursor.LastGenericTx);
            if (deltaGenericTx > 0L)
            {
                CoopBandwidthChannel fallbackChannel = cursor.IsHost
                    ? CoopBandwidthChannel.Snapshot
                    : CoopBandwidthChannel.MovementInput;

                int clampedBytes = deltaGenericTx > int.MaxValue ? int.MaxValue : (int)deltaGenericTx;
                if (cursor.IsHost)
                    _ledger.RecordHostTx(fallbackChannel, clampedBytes);
                else
                    _ledger.RecordClientTx(cursor.Slot, fallbackChannel, clampedBytes);
            }
        }

        private static void SeedCursorBaselines(ref PeerSampleCursor cursor)
        {
            if (cursor.Transport == null)
                return;

            BandwidthTelemetryReport generic = cursor.Transport.GetTelemetry();
            cursor.LastGenericTx = generic.TotalBytesSent;
            cursor.LastDropped = generic.TotalPacketsDropped;

#if LS_HAS_NGO
            if (cursor.Transport is NgoTransportAdapter ngo)
            {
                cursor.LastSnapshotTx = ngo.TotalSnapshotBytesSent;
                cursor.LastSnapshotPacketsTx = ngo.TotalSnapshotPacketsSent;
                cursor.LastInputTx = ngo.TotalInputBytesSent;
                cursor.LastCommandTx = ngo.TotalCommandBytesSent;
                cursor.LastHeartbeatTx = ngo.TotalHeartbeatBytesSent;
                cursor.LastSnapshotRx = ngo.TotalSnapshotBytesReceived;
                cursor.LastSnapshotPacketsRx = ngo.TotalSnapshotPacketsReceived;
                cursor.LastInputRx = ngo.TotalInputBytesReceived;
                cursor.LastCommandRx = ngo.TotalCommandBytesReceived;
                cursor.LastHeartbeatRx = ngo.TotalHeartbeatBytesReceived;
            }
#endif
        }

        private static long ReadPositiveDelta(long currentTotal, ref long lastTotal)
        {
            if (currentTotal < lastTotal)
            {
                lastTotal = currentTotal;
                return 0L;
            }

            long delta = currentTotal - lastTotal;
            lastTotal = currentTotal;
            return delta;
        }

        private void RecordHostTxDelta(CoopBandwidthChannel channel, long bytes, long packets = 1L)
        {
            if (bytes > 0L)
            {
                int clampedBytes = bytes > int.MaxValue ? int.MaxValue : (int)bytes;
                int clampedPackets = packets > 1L ? (packets > int.MaxValue ? int.MaxValue : (int)packets) : 1;
                _ledger.RecordHostTx(channel, clampedBytes, clampedPackets);
            }
        }

        private void RecordHostRxDelta(CoopBandwidthChannel channel, long bytes)
        {
            if (bytes > 0L)
                _ledger.RecordHostRx(channel, bytes > int.MaxValue ? int.MaxValue : (int)bytes);
        }

        private void RecordClientTxDelta(int slot, CoopBandwidthChannel channel, long bytes)
        {
            if (bytes > 0L)
                _ledger.RecordClientTx(slot, channel, bytes > int.MaxValue ? int.MaxValue : (int)bytes);
        }

        private void RecordClientRxDelta(int slot, CoopBandwidthChannel channel, long bytes, long packets = 1L)
        {
            if (bytes > 0L)
            {
                int clampedBytes = bytes > int.MaxValue ? int.MaxValue : (int)bytes;
                int clampedPackets = packets > 1L ? (packets > int.MaxValue ? int.MaxValue : (int)packets) : 1;
                _ledger.RecordClientRx(slot, channel, clampedBytes, clampedPackets);
            }
        }
    }
}
