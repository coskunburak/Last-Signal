using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Client-side 30 Hz binary snapshot receiver (S021 WP-03 / WP-04 / WP-06).
    /// Polls raw unreliable snapshot frames from <see cref="ICoopNetworkTransport"/>, rejects
    /// duplicate or out-of-order frames (<c>tick &lt;= lastTick</c>) before decoding, and
    /// maintains zero-GC latest snapshot state.
    /// </summary>
    public sealed class CoopSnapshotReceiver : MonoBehaviour
    {
        private readonly byte[] _rxBuffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
        private readonly List<PlayerSnapshotState> _latestPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
        private readonly List<ZombieReplicationState> _latestZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
        private readonly CoopSnapshotSequenceFilter _sequenceFilter = new CoopSnapshotSequenceFilter();
        private readonly CoopBandwidthWindowMeter _receiveBandwidthMeter = new CoopBandwidthWindowMeter();

        private ICoopNetworkTransport _transport;

        public ICoopNetworkTransport BoundTransport => _transport;
        public bool HasReceivedSnapshot => _sequenceFilter.HasReceivedSnapshot;
        public uint LastAcceptedTick => _sequenceFilter.LastAcceptedTick;
        public long AcceptedSnapshotCount => _sequenceFilter.AcceptedCount;
        public long RejectedOutOfOrderCount => _sequenceFilter.RejectedOutOfOrderCount;
        public long RejectedDuplicateCount => _sequenceFilter.RejectedDuplicateCount;
        public long RejectedStaleCount => _sequenceFilter.RejectedStaleCount;
        public long RejectedMalformedCount => _sequenceFilter.RejectedMalformedCount;
        public long TotalGapTicksObserved => _sequenceFilter.TotalGapTicksObserved;
        public uint LargestGapObserved => _sequenceFilter.LargestGapObserved;
        public int LastAcceptedBytes { get; private set; }
        public IReadOnlyList<PlayerSnapshotState> LatestPlayers => _latestPlayers;
        public IReadOnlyList<ZombieReplicationState> LatestZombies => _latestZombies;
        public CoopBandwidthWindowMeter ReceiveBandwidthMeter => _receiveBandwidthMeter;

        public event Action<uint, IReadOnlyList<PlayerSnapshotState>, IReadOnlyList<ZombieReplicationState>> SnapshotAccepted;
        public event Action<uint, uint> OutOfOrderSnapshotRejected;

        public void Bind(ICoopNetworkTransport transport)
        {
            _transport = transport;
        }

        public void Unbind()
        {
            _transport = null;
        }

        public void ResetState()
        {
            _sequenceFilter.Reset();
            _receiveBandwidthMeter.Reset();
            _latestPlayers.Clear();
            _latestZombies.Clear();
            LastAcceptedBytes = 0;
            Array.Clear(_rxBuffer, 0, _rxBuffer.Length);
        }

        public int PollIncomingSnapshots(double elapsedDeltaSeconds = 0.0)
        {
            if (elapsedDeltaSeconds > 0.0)
                _receiveBandwidthMeter.AdvanceTime(elapsedDeltaSeconds);

            if (_transport == null)
                return 0;

            int acceptedInPoll = 0;
            while (_transport.TryDequeueRawSnapshot(_rxBuffer, out int bytesRead, out ulong _))
            {
                if (bytesRead <= 0)
                    continue;

                _receiveBandwidthMeter.RecordPacket(bytesRead);
                CoopSnapshotDecodeStatus status = TryIngestRawSnapshot(
                    new ReadOnlySpan<byte>(_rxBuffer, 0, bytesRead),
                    out uint _);

                if (status == CoopSnapshotDecodeStatus.Accepted)
                    acceptedInPoll++;
            }

            return acceptedInPoll;
        }

        public CoopSnapshotDecodeStatus TryIngestRawSnapshot(
            ReadOnlySpan<byte> payload,
            out uint decodedServerTick)
        {
            using (CoopProfilerMarkers.SnapshotDecode.Auto())
            {
                CoopSnapshotDecodeStatus status = _sequenceFilter.TryDecodeMonotonic(
                    payload,
                    _latestPlayers,
                    _latestZombies,
                    out decodedServerTick);

                if (status == CoopSnapshotDecodeStatus.Accepted)
                {
                    LastAcceptedBytes = payload.Length;
                    SnapshotAccepted?.Invoke(decodedServerTick, _latestPlayers, _latestZombies);
                }
                else if (status == CoopSnapshotDecodeStatus.RejectedDuplicate ||
                         status == CoopSnapshotDecodeStatus.RejectedStale)
                {
                    OutOfOrderSnapshotRejected?.Invoke(decodedServerTick, _sequenceFilter.LastAcceptedTick);
                }

                return status;
            }
        }

        private void OnDisable()
        {
            Unbind();
        }

        private void OnDestroy()
        {
            Unbind();
            SnapshotAccepted = null;
            OutOfOrderSnapshotRejected = null;
        }
    }
}
