using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public enum CoopBandwidthChannel : byte
    {
        Snapshot = 0,
        MovementInput = 1,
        ReliableCommand = 2,
        NgoRpcOrNetVar = 3,
        Heartbeat = 4
    }

    public static class CoopG2GateThresholds
    {
        public const int BandwidthChannelCount = 5;
        public const double MaxBandwidthKilobytesPerSecond = CoopSnapshotCodec.BandwidthBudgetKilobytesPerSecond;
        public const int MaxSnapshotCoreBytes = CoopSnapshotCodec.MaxSnapshotBytes;
        public const int MaxSnapshotWithHealthBytes = CoopSnapshotCodec.MaxSnapshotWithHealthBytes;
        public const float MaxLagCompRewindMs = LagCompensationBuffer.MaxRewindSeconds * 1000f;
        public const int TargetSoakWaves = 20;
        public const int MaxActiveZombiesCap = WaveDirectorDomain.MaxActiveCap;
        public const int MaxLateJoinWave = CoopConnectionApprovalCodec.MaxLateJoinWave;
        public const float MinBucketCRttMs = 100f;
        public const float MaxBucketCRttMs = 150f;
        public const float TargetBucketCPacketLossRate = 0.02f;
        public const int MaxClientNavMeshAgents = 0;
        public const int RequiredDistinctArchetypes = 6;
        public const int ExpectedBlackoutWavesInW1To20 = 4;
        public const int ExpectedSignalHuskBossesInW1To20 = 4;
        public const string ExpectedBalanceCatalogChecksumHex = "b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb";
    }

    public readonly struct CoopBandwidthChannelStats
    {
        public CoopBandwidthChannel Channel { get; }
        public long TotalBytesSent { get; }
        public long TotalBytesReceived { get; }
        public long TotalPacketsSent { get; }
        public long TotalPacketsReceived { get; }

        public CoopBandwidthChannelStats(
            CoopBandwidthChannel channel,
            long totalBytesSent,
            long totalBytesReceived,
            long totalPacketsSent,
            long totalPacketsReceived)
        {
            Channel = channel;
            TotalBytesSent = totalBytesSent;
            TotalBytesReceived = totalBytesReceived;
            TotalPacketsSent = totalPacketsSent;
            TotalPacketsReceived = totalPacketsReceived;
        }
    }

    public readonly struct CoopNetworkBandwidthSnapshot
    {
        public double ElapsedSeconds { get; }
        public long HostTotalBytesSent { get; }
        public long HostTotalBytesReceived { get; }
        public double HostAverageKilobytesPerSecond { get; }
        public double HostRollingKilobytesPerSecond { get; }
        public double HostPeakRollingKilobytesPerSecond { get; }
        public double PeakClientTxKilobytesPerSecond { get; }
        public double PeakClientRxKilobytesPerSecond { get; }
        public double PeakClientCombinedKilobytesPerSecond { get; }
        public int MaxSnapshotPayloadBytes { get; }
        public long TotalPacketsDropped { get; }
        public long SnapshotBytes { get; }
        public long MovementInputBytes { get; }
        public long ReliableCommandBytes { get; }
        public long NgoRpcOrNetVarBytes { get; }
        public long HeartbeatBytes { get; }

        public bool Meets80KbpsBudget =>
            !double.IsNaN(HostAverageKilobytesPerSecond)
            && !double.IsInfinity(HostAverageKilobytesPerSecond)
            && HostAverageKilobytesPerSecond <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond
            && !double.IsNaN(HostPeakRollingKilobytesPerSecond)
            && !double.IsInfinity(HostPeakRollingKilobytesPerSecond)
            && HostPeakRollingKilobytesPerSecond <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond
            && !double.IsNaN(PeakClientTxKilobytesPerSecond)
            && !double.IsInfinity(PeakClientTxKilobytesPerSecond)
            && PeakClientTxKilobytesPerSecond <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond
            && !double.IsNaN(PeakClientRxKilobytesPerSecond)
            && !double.IsInfinity(PeakClientRxKilobytesPerSecond)
            && PeakClientRxKilobytesPerSecond <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond
            && !double.IsNaN(PeakClientCombinedKilobytesPerSecond)
            && !double.IsInfinity(PeakClientCombinedKilobytesPerSecond)
            && PeakClientCombinedKilobytesPerSecond <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond
            && MaxSnapshotPayloadBytes <= CoopG2GateThresholds.MaxSnapshotWithHealthBytes;

        public CoopNetworkBandwidthSnapshot(
            double elapsedSeconds,
            long hostTotalBytesSent,
            long hostTotalBytesReceived,
            double hostAverageKilobytesPerSecond,
            double hostRollingKilobytesPerSecond,
            double hostPeakRollingKilobytesPerSecond,
            double peakClientTxKilobytesPerSecond,
            double peakClientRxKilobytesPerSecond,
            double peakClientCombinedKilobytesPerSecond,
            int maxSnapshotPayloadBytes,
            long totalPacketsDropped,
            long snapshotBytes,
            long movementInputBytes,
            long reliableCommandBytes,
            long ngoRpcOrNetVarBytes,
            long heartbeatBytes)
        {
            ElapsedSeconds = elapsedSeconds;
            HostTotalBytesSent = hostTotalBytesSent;
            HostTotalBytesReceived = hostTotalBytesReceived;
            HostAverageKilobytesPerSecond = hostAverageKilobytesPerSecond;
            HostRollingKilobytesPerSecond = hostRollingKilobytesPerSecond;
            HostPeakRollingKilobytesPerSecond = hostPeakRollingKilobytesPerSecond;
            PeakClientTxKilobytesPerSecond = peakClientTxKilobytesPerSecond;
            PeakClientRxKilobytesPerSecond = peakClientRxKilobytesPerSecond;
            PeakClientCombinedKilobytesPerSecond = peakClientCombinedKilobytesPerSecond;
            MaxSnapshotPayloadBytes = maxSnapshotPayloadBytes;
            TotalPacketsDropped = totalPacketsDropped;
            SnapshotBytes = snapshotBytes;
            MovementInputBytes = movementInputBytes;
            ReliableCommandBytes = reliableCommandBytes;
            NgoRpcOrNetVarBytes = ngoRpcOrNetVarBytes;
            HeartbeatBytes = heartbeatBytes;
        }

        public string FormatSummaryInvariant()
        {
            return string.Format(
                CultureInfo.InvariantCulture,
                "elapsed={0:F2}s, hostAvgKBps={1:F3}, hostPeakKBps={2:F3}, clientPeakTxKBps={3:F3}, clientPeakRxKBps={4:F3}, clientPeakTotalKBps={5:F3}, maxSnapB={6}, dropped={7}, budgetOK={8}",
                ElapsedSeconds,
                HostAverageKilobytesPerSecond,
                HostPeakRollingKilobytesPerSecond,
                PeakClientTxKilobytesPerSecond,
                PeakClientRxKilobytesPerSecond,
                PeakClientCombinedKilobytesPerSecond,
                MaxSnapshotPayloadBytes,
                TotalPacketsDropped,
                Meets80KbpsBudget ? "true" : "false");
        }

        public string ToJsonInvariant(
            string sprintTag,
            float simRttMs,
            float simJitterMs,
            float simPacketLossRate,
            int playersConnected)
        {
            string tag = string.IsNullOrWhiteSpace(sprintTag) ? "S030" : sprintTag.Trim();
            return string.Format(
                CultureInfo.InvariantCulture,
                "{{\n" +
                "  \"sprint\": \"{0}\",\n" +
                "  \"timestampUtc\": \"{1}\",\n" +
                "  \"playersConnected\": {2},\n" +
                "  \"simRttMs\": {3:F1},\n" +
                "  \"simJitterMs\": {4:F1},\n" +
                "  \"simPacketLossRate\": {5:F4},\n" +
                "  \"elapsedSeconds\": {6:F3},\n" +
                "  \"hostAverageKilobytesPerSecond\": {7:F4},\n" +
                "  \"hostRollingKilobytesPerSecond\": {8:F4},\n" +
                "  \"hostPeakRollingKilobytesPerSecond\": {9:F4},\n" +
                "  \"peakClientTxKilobytesPerSecond\": {10:F4},\n" +
                "  \"peakClientRxKilobytesPerSecond\": {11:F4},\n" +
                "  \"peakClientCombinedKilobytesPerSecond\": {12:F4},\n" +
                "  \"maxSnapshotPayloadBytes\": {13},\n" +
                "  \"snapshotPayloadLimitBytes\": {14},\n" +
                "  \"totalPacketsDropped\": {15},\n" +
                "  \"channels\": {{\n" +
                "    \"snapshotBytes\": {16},\n" +
                "    \"movementInputBytes\": {17},\n" +
                "    \"reliableCommandBytes\": {18},\n" +
                "    \"ngoRpcOrNetVarBytes\": {19},\n" +
                "    \"heartbeatBytes\": {20}\n" +
                "  }},\n" +
                "  \"bandwidthBudgetCeilingKBps\": {21:F1},\n" +
                "  \"meets80KbpsBudget\": {22}\n" +
                "}}\n",
                EscapeJson(tag),
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                playersConnected,
                simRttMs,
                simJitterMs,
                simPacketLossRate,
                ElapsedSeconds,
                HostAverageKilobytesPerSecond,
                HostRollingKilobytesPerSecond,
                HostPeakRollingKilobytesPerSecond,
                PeakClientTxKilobytesPerSecond,
                PeakClientRxKilobytesPerSecond,
                PeakClientCombinedKilobytesPerSecond,
                MaxSnapshotPayloadBytes,
                CoopG2GateThresholds.MaxSnapshotWithHealthBytes,
                TotalPacketsDropped,
                SnapshotBytes,
                MovementInputBytes,
                ReliableCommandBytes,
                NgoRpcOrNetVarBytes,
                HeartbeatBytes,
                CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond,
                Meets80KbpsBudget ? "true" : "false");
        }

        private static string EscapeJson(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            return input.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }

    /// <summary>
    /// Pre-allocated zero-GC per-channel and per-slot network bandwidth audit ledger for S030 / Gate G2.
    /// Tracks Host TX/RX, Client 1..4 TX/RX, and 5 discrete protocol channels against the 80 KB/s ceiling.
    /// </summary>
    public sealed class CoopNetworkBandwidthLedger
    {
        private readonly CoopBandwidthWindowMeter _hostTxMeter = new CoopBandwidthWindowMeter();
        private readonly CoopBandwidthWindowMeter[] _clientTxMeters = new CoopBandwidthWindowMeter[CoopSnapshotCodec.MaxPlayers];
        private readonly CoopBandwidthWindowMeter[] _clientRxMeters = new CoopBandwidthWindowMeter[CoopSnapshotCodec.MaxPlayers];
        private readonly double[] _clientPeakCombinedKBps = new double[CoopSnapshotCodec.MaxPlayers];
        private readonly long[] _channelTxBytes = new long[CoopG2GateThresholds.BandwidthChannelCount];
        private readonly long[] _channelRxBytes = new long[CoopG2GateThresholds.BandwidthChannelCount];
        private readonly long[] _channelTxPackets = new long[CoopG2GateThresholds.BandwidthChannelCount];
        private readonly long[] _channelRxPackets = new long[CoopG2GateThresholds.BandwidthChannelCount];

        private double _elapsedSeconds;
        private long _hostTotalBytesSent;
        private long _hostTotalBytesReceived;
        private long _totalPacketsDropped;
        private int _maxSnapshotPayloadBytes;

        public double ElapsedSeconds => _elapsedSeconds;
        public int MaxSnapshotPayloadBytes => _maxSnapshotPayloadBytes;
        public long TotalPacketsDropped => _totalPacketsDropped;

        public CoopNetworkBandwidthLedger()
        {
            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                _clientTxMeters[i] = new CoopBandwidthWindowMeter();
                _clientRxMeters[i] = new CoopBandwidthWindowMeter();
            }
        }

        public void AdvanceTime(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds <= 0.0)
                return;

            _elapsedSeconds += deltaSeconds;
            _hostTxMeter.AdvanceTime(deltaSeconds);
            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                _clientTxMeters[i].AdvanceTime(deltaSeconds);
                _clientRxMeters[i].AdvanceTime(deltaSeconds);
            }
        }

        public void RecordHostTx(CoopBandwidthChannel channel, int bytes, int packetCount = 1)
        {
            if (bytes <= 0)
                return;

            int packets = packetCount > 1 ? packetCount : 1;
            int ch = ResolveChannelIndex(channel);
            _hostTotalBytesSent += bytes;
            _channelTxBytes[ch] += bytes;
            _channelTxPackets[ch] += packets;
            _hostTxMeter.RecordPacket(bytes);

            if (channel == CoopBandwidthChannel.Snapshot)
            {
                int perPacketBytes = packets > 1 ? (bytes + packets - 1) / packets : bytes;
                if (perPacketBytes > _maxSnapshotPayloadBytes)
                    _maxSnapshotPayloadBytes = perPacketBytes;
            }
        }

        public void RecordHostRx(CoopBandwidthChannel channel, int bytes)
        {
            if (bytes <= 0)
                return;

            int ch = ResolveChannelIndex(channel);
            _hostTotalBytesReceived += bytes;
            _channelRxBytes[ch] += bytes;
            _channelRxPackets[ch]++;
        }

        public void RecordClientTx(int playerSlot, CoopBandwidthChannel channel, int bytes)
        {
            if (bytes <= 0 || playerSlot < 1 || playerSlot > CoopSnapshotCodec.MaxPlayers)
                return;

            int idx = playerSlot - 1;
            int ch = ResolveChannelIndex(channel);
            _clientTxMeters[idx].RecordPacket(bytes);
            _channelTxBytes[ch] += bytes;
            _channelTxPackets[ch]++;
            UpdateClientPeakCombined(idx);
        }

        public void RecordClientRx(int playerSlot, CoopBandwidthChannel channel, int bytes, int packetCount = 1)
        {
            if (bytes <= 0 || playerSlot < 1 || playerSlot > CoopSnapshotCodec.MaxPlayers)
                return;

            int packets = packetCount > 1 ? packetCount : 1;
            int idx = playerSlot - 1;
            int ch = ResolveChannelIndex(channel);
            _clientRxMeters[idx].RecordPacket(bytes);
            _channelRxBytes[ch] += bytes;
            _channelRxPackets[ch] += packets;

            if (channel == CoopBandwidthChannel.Snapshot)
            {
                int perPacketBytes = packets > 1 ? (bytes + packets - 1) / packets : bytes;
                if (perPacketBytes > _maxSnapshotPayloadBytes)
                    _maxSnapshotPayloadBytes = perPacketBytes;
            }

            UpdateClientPeakCombined(idx);
        }

        public void ObserveSnapshotPayloadBytes(int singleFrameBytes)
        {
            if (singleFrameBytes > _maxSnapshotPayloadBytes)
                _maxSnapshotPayloadBytes = singleFrameBytes;
        }

        public void RecordDroppedPackets(long count)
        {
            if (count > 0L)
                _totalPacketsDropped += count;
        }

        public double GetClientTxKilobytesPerSecond(int playerSlot)
        {
            if (playerSlot < 1 || playerSlot > CoopSnapshotCodec.MaxPlayers)
                return 0.0;

            return _clientTxMeters[playerSlot - 1].RollingKilobytesPerSecond;
        }

        public double GetClientRxKilobytesPerSecond(int playerSlot)
        {
            if (playerSlot < 1 || playerSlot > CoopSnapshotCodec.MaxPlayers)
                return 0.0;

            return _clientRxMeters[playerSlot - 1].RollingKilobytesPerSecond;
        }

        public double GetClientPeakRollingKilobytesPerSecond(int playerSlot)
        {
            if (playerSlot < 1 || playerSlot > CoopSnapshotCodec.MaxPlayers)
                return 0.0;

            return _clientPeakCombinedKBps[playerSlot - 1];
        }

        public CoopBandwidthChannelStats GetChannelStats(CoopBandwidthChannel channel)
        {
            int ch = ResolveChannelIndex(channel);
            return new CoopBandwidthChannelStats(
                channel,
                _channelTxBytes[ch],
                _channelRxBytes[ch],
                _channelTxPackets[ch],
                _channelRxPackets[ch]);
        }

        public CoopNetworkBandwidthSnapshot BuildSnapshot()
        {
            double peakClientTx = 0.0;
            double peakClientRx = 0.0;
            double peakClientCombined = 0.0;

            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                double txPeak = Math.Max(
                    _clientTxMeters[i].PeakRollingKilobytesPerSecond,
                    _clientTxMeters[i].AverageKilobytesPerSecond);
                double rxPeak = Math.Max(
                    _clientRxMeters[i].PeakRollingKilobytesPerSecond,
                    _clientRxMeters[i].AverageKilobytesPerSecond);
                double avgCombined = _clientTxMeters[i].AverageKilobytesPerSecond + _clientRxMeters[i].AverageKilobytesPerSecond;
                double combinedPeak = Math.Max(_clientPeakCombinedKBps[i], avgCombined);

                if (txPeak > peakClientTx) peakClientTx = txPeak;
                if (rxPeak > peakClientRx) peakClientRx = rxPeak;
                if (combinedPeak > peakClientCombined) peakClientCombined = combinedPeak;
            }

            return new CoopNetworkBandwidthSnapshot(
                _elapsedSeconds,
                _hostTotalBytesSent,
                _hostTotalBytesReceived,
                _hostTxMeter.AverageKilobytesPerSecond,
                _hostTxMeter.RollingKilobytesPerSecond,
                _hostTxMeter.PeakRollingKilobytesPerSecond,
                peakClientTx,
                peakClientRx,
                peakClientCombined,
                _maxSnapshotPayloadBytes,
                _totalPacketsDropped,
                _channelTxBytes[(int)CoopBandwidthChannel.Snapshot] + _channelRxBytes[(int)CoopBandwidthChannel.Snapshot],
                _channelTxBytes[(int)CoopBandwidthChannel.MovementInput] + _channelRxBytes[(int)CoopBandwidthChannel.MovementInput],
                _channelTxBytes[(int)CoopBandwidthChannel.ReliableCommand] + _channelRxBytes[(int)CoopBandwidthChannel.ReliableCommand],
                _channelTxBytes[(int)CoopBandwidthChannel.NgoRpcOrNetVar] + _channelRxBytes[(int)CoopBandwidthChannel.NgoRpcOrNetVar],
                _channelTxBytes[(int)CoopBandwidthChannel.Heartbeat] + _channelRxBytes[(int)CoopBandwidthChannel.Heartbeat]);
        }

        public void Reset()
        {
            _elapsedSeconds = 0.0;
            _hostTotalBytesSent = 0L;
            _hostTotalBytesReceived = 0L;
            _totalPacketsDropped = 0L;
            _maxSnapshotPayloadBytes = 0;
            _hostTxMeter.Reset();

            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                _clientTxMeters[i].Reset();
                _clientRxMeters[i].Reset();
                _clientPeakCombinedKBps[i] = 0.0;
            }

            Array.Clear(_channelTxBytes, 0, _channelTxBytes.Length);
            Array.Clear(_channelRxBytes, 0, _channelRxBytes.Length);
            Array.Clear(_channelTxPackets, 0, _channelTxPackets.Length);
            Array.Clear(_channelRxPackets, 0, _channelRxPackets.Length);
        }

        private void UpdateClientPeakCombined(int slotIndex)
        {
            double rollingCombined =
                _clientTxMeters[slotIndex].RollingKilobytesPerSecond +
                _clientRxMeters[slotIndex].RollingKilobytesPerSecond;

            if (rollingCombined > _clientPeakCombinedKBps[slotIndex])
                _clientPeakCombinedKBps[slotIndex] = rollingCombined;
        }

        private static int ResolveChannelIndex(CoopBandwidthChannel channel)
        {
            int idx = (int)channel;
            if (idx < 0 || idx >= CoopG2GateThresholds.BandwidthChannelCount)
                return (int)CoopBandwidthChannel.NgoRpcOrNetVar;
            return idx;
        }
    }

    [Flags]
    public enum CoopG2CheckFlags : uint
    {
        None = 0u,
        Wave1To20CompletedWithoutSoftlock = 1u << 0,
        BandwidthWithin80Kbps = 1u << 1,
        ZeroDoubleSpendsAndNegativeBalances = 1u << 2,
        LagCompAndCrawlerDismemberVerified = 1u << 3,
        ReviveAndPerkDecayVerified = 1u << 4,
        ChecksumMismatchRejectedCleanly = 1u << 5,
        DisconnectScalingAndHostDropXpPreserved = 1u << 6,
        LocaleInvariantBalanceChecksumValid = 1u << 7,
        ZeroConsoleExceptionsAndZeroS0Defects = 1u << 8,
        AllRequired = Wave1To20CompletedWithoutSoftlock
            | BandwidthWithin80Kbps
            | ZeroDoubleSpendsAndNegativeBalances
            | LagCompAndCrawlerDismemberVerified
            | ReviveAndPerkDecayVerified
            | ChecksumMismatchRejectedCleanly
            | DisconnectScalingAndHostDropXpPreserved
            | LocaleInvariantBalanceChecksumValid
            | ZeroConsoleExceptionsAndZeroS0Defects
    }

    public enum CoopG2Verdict : byte
    {
        BlockedByS0 = 0,
        Pass = 1
    }

    public readonly struct CoopG2CertificationInput
    {
        public int WavesCleared { get; }
        public int SoftlockCount { get; }
        public int MaxObservedActiveZombies { get; }
        public int DistinctArchetypesEncountered { get; }
        public int BlackoutWavesCleared { get; }
        public int SignalHuskBossesDefeated { get; }
        public double PeakPerClientKilobytesPerSecond { get; }
        public double HostKilobytesPerSecond { get; }
        public int MaxSnapshotPayloadBytes { get; }
        public float SimulatedRttMs { get; }
        public float SimulatedJitterMs { get; }
        public float SimulatedPacketLossRate { get; }
        public int DoubleSpendCount { get; }
        public int NegativeBalanceCount { get; }
        public int DuplicateCommandsRejected { get; }
        public int LagCompHeadshotsConfirmed { get; }
        public int CrawlerDismembermentsSynced { get; }
        public float MaxObservedRewindMs { get; }
        public int ClientNavMeshAgentCount { get; }
        public bool ReducedGoreCrawlerParityVerified { get; }
        public int RevivesCompletedUnderLag { get; }
        public bool BleedoutPausedWhileHoldingRevive { get; }
        public bool PerkDecayVerifiedUnderLag { get; }
        public bool SingleReviverPayoutVerified { get; }
        public bool ChecksumMismatchRejected { get; }
        public bool HostDropModalSuppressedOnChecksumReject { get; }
        public int DisconnectScalesCount { get; }
        public long HostDropFlushedXp { get; }
        public bool HostDropModalShown { get; }
        public bool SaveEnvelopeSha256Valid { get; }
        public string BalanceChecksumHex { get; }
        public bool LocaleTrMatchesEn { get; }
        public int ConsoleExceptionCount { get; }
        public int OpenS0DefectCount { get; }

        public CoopG2CertificationInput(
            int wavesCleared,
            int softlockCount,
            int maxObservedActiveZombies,
            int distinctArchetypesEncountered,
            int blackoutWavesCleared,
            int signalHuskBossesDefeated,
            double peakPerClientKilobytesPerSecond,
            double hostKilobytesPerSecond,
            int maxSnapshotPayloadBytes,
            float simulatedRttMs,
            float simulatedJitterMs,
            float simulatedPacketLossRate,
            int doubleSpendCount,
            int negativeBalanceCount,
            int duplicateCommandsRejected,
            int lagCompHeadshotsConfirmed,
            int crawlerDismembermentsSynced,
            float maxObservedRewindMs,
            int clientNavMeshAgentCount,
            bool reducedGoreCrawlerParityVerified,
            int revivesCompletedUnderLag,
            bool bleedoutPausedWhileHoldingRevive,
            bool perkDecayVerifiedUnderLag,
            bool singleReviverPayoutVerified,
            bool checksumMismatchRejected,
            bool hostDropModalSuppressedOnChecksumReject,
            int disconnectScalesCount,
            long hostDropFlushedXp,
            bool hostDropModalShown,
            bool saveEnvelopeSha256Valid,
            string balanceChecksumHex,
            bool localeTrMatchesEn,
            int consoleExceptionCount,
            int openS0DefectCount)
        {
            WavesCleared = wavesCleared;
            SoftlockCount = softlockCount;
            MaxObservedActiveZombies = maxObservedActiveZombies;
            DistinctArchetypesEncountered = distinctArchetypesEncountered;
            BlackoutWavesCleared = blackoutWavesCleared;
            SignalHuskBossesDefeated = signalHuskBossesDefeated;
            PeakPerClientKilobytesPerSecond = peakPerClientKilobytesPerSecond;
            HostKilobytesPerSecond = hostKilobytesPerSecond;
            MaxSnapshotPayloadBytes = maxSnapshotPayloadBytes;
            SimulatedRttMs = simulatedRttMs;
            SimulatedJitterMs = simulatedJitterMs;
            SimulatedPacketLossRate = simulatedPacketLossRate;
            DoubleSpendCount = doubleSpendCount;
            NegativeBalanceCount = negativeBalanceCount;
            DuplicateCommandsRejected = duplicateCommandsRejected;
            LagCompHeadshotsConfirmed = lagCompHeadshotsConfirmed;
            CrawlerDismembermentsSynced = crawlerDismembermentsSynced;
            MaxObservedRewindMs = maxObservedRewindMs;
            ClientNavMeshAgentCount = clientNavMeshAgentCount;
            ReducedGoreCrawlerParityVerified = reducedGoreCrawlerParityVerified;
            RevivesCompletedUnderLag = revivesCompletedUnderLag;
            BleedoutPausedWhileHoldingRevive = bleedoutPausedWhileHoldingRevive;
            PerkDecayVerifiedUnderLag = perkDecayVerifiedUnderLag;
            SingleReviverPayoutVerified = singleReviverPayoutVerified;
            ChecksumMismatchRejected = checksumMismatchRejected;
            HostDropModalSuppressedOnChecksumReject = hostDropModalSuppressedOnChecksumReject;
            DisconnectScalesCount = disconnectScalesCount;
            HostDropFlushedXp = hostDropFlushedXp;
            HostDropModalShown = hostDropModalShown;
            SaveEnvelopeSha256Valid = saveEnvelopeSha256Valid;
            BalanceChecksumHex = balanceChecksumHex ?? string.Empty;
            LocaleTrMatchesEn = localeTrMatchesEn;
            ConsoleExceptionCount = consoleExceptionCount;
            OpenS0DefectCount = openS0DefectCount;
        }
    }

    public readonly struct CoopG2CertificationReport
    {
        public CoopG2Verdict Verdict { get; }
        public CoopG2CheckFlags PassedChecks { get; }
        public CoopG2CheckFlags FailedChecks { get; }
        public CoopG2CertificationInput Input { get; }

        public bool IsCertified =>
            Verdict == CoopG2Verdict.Pass && FailedChecks == CoopG2CheckFlags.None;

        public CoopG2CertificationReport(
            CoopG2Verdict verdict,
            CoopG2CheckFlags passedChecks,
            CoopG2CheckFlags failedChecks,
            in CoopG2CertificationInput input)
        {
            Verdict = verdict;
            PassedChecks = passedChecks;
            FailedChecks = failedChecks;
            Input = input;
        }

        public string ToJsonInvariant(string timestampUtcIso)
        {
            string ts = string.IsNullOrWhiteSpace(timestampUtcIso)
                ? DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                : timestampUtcIso.Trim();

            return string.Format(
                CultureInfo.InvariantCulture,
                "{{\n" +
                "  \"sprint\": \"S030\",\n" +
                "  \"gate\": \"G2\",\n" +
                "  \"timestampUtc\": \"{0}\",\n" +
                "  \"verdict\": \"{1}\",\n" +
                "  \"isCertified\": {2},\n" +
                "  \"passedChecksMask\": {3},\n" +
                "  \"failedChecksMask\": {4},\n" +
                "  \"failedChecksSummary\": \"{5}\",\n" +
                "  \"wavesCleared\": {6},\n" +
                "  \"softlockCount\": {7},\n" +
                "  \"maxObservedActiveZombies\": {8},\n" +
                "  \"distinctArchetypesEncountered\": {9},\n" +
                "  \"blackoutWavesCleared\": {10},\n" +
                "  \"signalHuskBossesDefeated\": {11},\n" +
                "  \"peakPerClientKilobytesPerSecond\": {12:F4},\n" +
                "  \"hostKilobytesPerSecond\": {13:F4},\n" +
                "  \"maxSnapshotPayloadBytes\": {14},\n" +
                "  \"bandwidthBudgetCeilingKBps\": {15:F1},\n" +
                "  \"simulatedRttMs\": {16:F1},\n" +
                "  \"simulatedJitterMs\": {17:F1},\n" +
                "  \"simulatedPacketLossRate\": {18:F4},\n" +
                "  \"doubleSpendCount\": {19},\n" +
                "  \"negativeBalanceCount\": {20},\n" +
                "  \"duplicateCommandsRejected\": {21},\n" +
                "  \"lagCompHeadshotsConfirmed\": {22},\n" +
                "  \"crawlerDismembermentsSynced\": {23},\n" +
                "  \"maxObservedRewindMs\": {24:F2},\n" +
                "  \"clientNavMeshAgentCount\": {25},\n" +
                "  \"reducedGoreCrawlerParityVerified\": {26},\n" +
                "  \"revivesCompletedUnderLag\": {27},\n" +
                "  \"bleedoutPausedWhileHoldingRevive\": {28},\n" +
                "  \"perkDecayVerifiedUnderLag\": {29},\n" +
                "  \"singleReviverPayoutVerified\": {30},\n" +
                "  \"checksumMismatchRejected\": {31},\n" +
                "  \"hostDropModalSuppressedOnChecksumReject\": {32},\n" +
                "  \"disconnectScalesCount\": {33},\n" +
                "  \"hostDropFlushedXp\": {34},\n" +
                "  \"hostDropModalShown\": {35},\n" +
                "  \"saveEnvelopeSha256Valid\": {36},\n" +
                "  \"balanceChecksumHex\": \"{37}\",\n" +
                "  \"localeTrMatchesEn\": {38},\n" +
                "  \"consoleExceptionCount\": {39},\n" +
                "  \"openS0DefectCount\": {40}\n" +
                "}}\n",
                EscapeJson(ts),
                Verdict.ToString(),
                IsCertified ? "true" : "false",
                (uint)PassedChecks,
                (uint)FailedChecks,
                EscapeJson(FailedChecks.ToString()),
                Input.WavesCleared,
                Input.SoftlockCount,
                Input.MaxObservedActiveZombies,
                Input.DistinctArchetypesEncountered,
                Input.BlackoutWavesCleared,
                Input.SignalHuskBossesDefeated,
                Input.PeakPerClientKilobytesPerSecond,
                Input.HostKilobytesPerSecond,
                Input.MaxSnapshotPayloadBytes,
                CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond,
                Input.SimulatedRttMs,
                Input.SimulatedJitterMs,
                Input.SimulatedPacketLossRate,
                Input.DoubleSpendCount,
                Input.NegativeBalanceCount,
                Input.DuplicateCommandsRejected,
                Input.LagCompHeadshotsConfirmed,
                Input.CrawlerDismembermentsSynced,
                Input.MaxObservedRewindMs,
                Input.ClientNavMeshAgentCount,
                Input.ReducedGoreCrawlerParityVerified ? "true" : "false",
                Input.RevivesCompletedUnderLag,
                Input.BleedoutPausedWhileHoldingRevive ? "true" : "false",
                Input.PerkDecayVerifiedUnderLag ? "true" : "false",
                Input.SingleReviverPayoutVerified ? "true" : "false",
                Input.ChecksumMismatchRejected ? "true" : "false",
                Input.HostDropModalSuppressedOnChecksumReject ? "true" : "false",
                Input.DisconnectScalesCount,
                Input.HostDropFlushedXp,
                Input.HostDropModalShown ? "true" : "false",
                Input.SaveEnvelopeSha256Valid ? "true" : "false",
                EscapeJson(Input.BalanceChecksumHex),
                Input.LocaleTrMatchesEn ? "true" : "false",
                Input.ConsoleExceptionCount,
                Input.OpenS0DefectCount);
        }

        private static string EscapeJson(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty;

            return input.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }

    public static class CoopG2CertificationEvaluator
    {
        public static CoopG2CertificationReport Evaluate(in CoopG2CertificationInput input)
        {
            CoopG2CheckFlags passed = CoopG2CheckFlags.None;

            if (input.WavesCleared >= CoopG2GateThresholds.TargetSoakWaves
                && input.SoftlockCount == 0
                && input.MaxObservedActiveZombies >= 0
                && input.MaxObservedActiveZombies <= CoopG2GateThresholds.MaxActiveZombiesCap
                && input.DistinctArchetypesEncountered >= CoopG2GateThresholds.RequiredDistinctArchetypes
                && input.BlackoutWavesCleared >= CoopG2GateThresholds.ExpectedBlackoutWavesInW1To20
                && input.SignalHuskBossesDefeated >= CoopG2GateThresholds.ExpectedSignalHuskBossesInW1To20)
            {
                passed |= CoopG2CheckFlags.Wave1To20CompletedWithoutSoftlock;
            }

            if (!double.IsNaN(input.PeakPerClientKilobytesPerSecond)
                && !double.IsInfinity(input.PeakPerClientKilobytesPerSecond)
                && input.PeakPerClientKilobytesPerSecond >= 0.0
                && input.PeakPerClientKilobytesPerSecond <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond
                && !double.IsNaN(input.HostKilobytesPerSecond)
                && !double.IsInfinity(input.HostKilobytesPerSecond)
                && input.HostKilobytesPerSecond >= 0.0
                && input.HostKilobytesPerSecond <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond
                && input.MaxSnapshotPayloadBytes > 0
                && input.MaxSnapshotPayloadBytes <= CoopG2GateThresholds.MaxSnapshotWithHealthBytes)
            {
                passed |= CoopG2CheckFlags.BandwidthWithin80Kbps;
            }

            if (input.DoubleSpendCount == 0
                && input.NegativeBalanceCount == 0
                && input.DuplicateCommandsRejected > 0)
            {
                passed |= CoopG2CheckFlags.ZeroDoubleSpendsAndNegativeBalances;
            }

            if (!float.IsNaN(input.MaxObservedRewindMs)
                && !float.IsInfinity(input.MaxObservedRewindMs)
                && input.LagCompHeadshotsConfirmed > 0
                && input.CrawlerDismembermentsSynced > 0
                && input.MaxObservedRewindMs >= 0f
                && input.MaxObservedRewindMs <= CoopG2GateThresholds.MaxLagCompRewindMs + 0.01f
                && input.ClientNavMeshAgentCount == CoopG2GateThresholds.MaxClientNavMeshAgents
                && input.ReducedGoreCrawlerParityVerified)
            {
                passed |= CoopG2CheckFlags.LagCompAndCrawlerDismemberVerified;
            }

            if (input.RevivesCompletedUnderLag > 0
                && input.BleedoutPausedWhileHoldingRevive
                && input.PerkDecayVerifiedUnderLag
                && input.SingleReviverPayoutVerified)
            {
                passed |= CoopG2CheckFlags.ReviveAndPerkDecayVerified;
            }

            if (input.ChecksumMismatchRejected && input.HostDropModalSuppressedOnChecksumReject)
            {
                passed |= CoopG2CheckFlags.ChecksumMismatchRejectedCleanly;
            }

            if (input.DisconnectScalesCount > 0
                && input.HostDropFlushedXp > 0L
                && input.HostDropModalShown
                && input.SaveEnvelopeSha256Valid)
            {
                passed |= CoopG2CheckFlags.DisconnectScalingAndHostDropXpPreserved;
            }

            if (input.LocaleTrMatchesEn
                && string.Equals(
                    input.BalanceChecksumHex,
                    CoopG2GateThresholds.ExpectedBalanceCatalogChecksumHex,
                    StringComparison.Ordinal))
            {
                passed |= CoopG2CheckFlags.LocaleInvariantBalanceChecksumValid;
            }

            if (input.ConsoleExceptionCount == 0 && input.OpenS0DefectCount == 0)
            {
                passed |= CoopG2CheckFlags.ZeroConsoleExceptionsAndZeroS0Defects;
            }

            CoopG2CheckFlags failed = CoopG2CheckFlags.AllRequired & ~passed;
            CoopG2Verdict verdict = failed == CoopG2CheckFlags.None
                ? CoopG2Verdict.Pass
                : CoopG2Verdict.BlockedByS0;

            return new CoopG2CertificationReport(verdict, passed, failed, in input);
        }
    }
}
