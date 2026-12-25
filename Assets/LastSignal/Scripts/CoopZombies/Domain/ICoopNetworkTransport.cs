using System;
using System.Collections.Generic;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public enum TransportMode
    {
        LocalLoopback = 0,
        UnityNgo = 1,
        FishNet = 2,
        SteamP2P = 3
    }

    public enum CoopLobbyVisibility : byte
    {
        Public = 0,
        FriendsOnly = 1,
        Private = 2
    }

    public enum CoopLobbyJoinFailureReason : byte
    {
        None = 0,
        SteamUnavailable = 1,
        InvalidRoomCode = 2,
        LobbyNotFound = 3,
        LobbyFull = 4,
        JoinTimedOut = 5,
        BalanceChecksumMismatch = 6,
        MapIdMismatch = 7,
        ProtocolVersionMismatch = 8,
        DuplicateJoinInProgress = 9,
        TransportStartFailed = 10,
        Cancelled = 11,
        UnknownError = 12
    }

    public enum CoopSteamTransportState : byte
    {
        Uninitialized = 0,
        OfflineFallback = 1,
        Ready = 2,
        Hosting = 3,
        Connecting = 4,
        Connected = 5,
        Faulted = 6,
        ShuttingDown = 7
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
        EconomyLedgerSync = 11,
        ArcChainVfx = 12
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

    /// <summary>
    /// Canonical Steam Lobby metadata and Rich Presence key constants (S036).
    /// </summary>
    public static class CoopLobbyMetadataKeys
    {
        public const string RoomCode = "ls_room_code";
        public const string BalanceChecksum = "ls_balance_sha256";
        public const string MapId = "ls_map_id";
        public const string ProtocolVersion = "ls_proto_ver";
        public const string BuildTag = "ls_build_tag";
        public const string Visibility = "ls_visibility";
        public const string HostSteamId = "ls_host_steam_id";
        public const string MaxPlayers = "ls_max_players";
        public const string RichPresenceConnectKey = "connect";
        public const string RichPresenceStatusKey = "status";
        public const string RichPresenceConnectPrefix = "+connect_lobby ";
    }

    /// <summary>
    /// Immutable snapshot of Steam Lobby metadata validated prior to starting P2P transport (S036).
    /// </summary>
    public readonly struct CoopLobbyMetadata
    {
        public ulong LobbyId { get; }
        public ulong HostSteamId { get; }
        public string RoomCode { get; }
        public string BalanceChecksum { get; }
        public string MapId { get; }
        public ushort ProtocolVersion { get; }
        public string BuildTag { get; }
        public CoopLobbyVisibility Visibility { get; }
        public int MaxPlayers { get; }

        public bool HasValidChecksum => !string.IsNullOrEmpty(BalanceChecksum) && BalanceChecksum.Length == 64;

        public CoopLobbyMetadata(
            ulong lobbyId,
            ulong hostSteamId,
            string roomCode,
            string balanceChecksum,
            string mapId,
            ushort protocolVersion,
            string buildTag,
            CoopLobbyVisibility visibility,
            int maxPlayers)
        {
            LobbyId = lobbyId;
            HostSteamId = hostSteamId;
            RoomCode = CoopRoomCodeGenerator.Normalize(roomCode);
            BalanceChecksum = string.IsNullOrWhiteSpace(balanceChecksum)
                ? string.Empty
                : balanceChecksum.Trim().ToLowerInvariant();
            MapId = string.IsNullOrWhiteSpace(mapId) ? string.Empty : mapId.Trim();
            ProtocolVersion = protocolVersion;
            BuildTag = string.IsNullOrWhiteSpace(buildTag) ? string.Empty : buildTag.Trim();
            Visibility = visibility;
            MaxPlayers = maxPlayers < 1 ? 1 : (maxPlayers > 4 ? 4 : maxPlayers);
        }
    }

    /// <summary>
    /// Structured lobby join/metadata validation outcome with localization key for UI error display (S036).
    /// </summary>
    public readonly struct CoopLobbyValidationResult
    {
        public bool IsValid { get; }
        public CoopLobbyJoinFailureReason FailureReason { get; }
        public string LocalizationKey { get; }
        public string DiagnosticDetail { get; }

        public CoopLobbyValidationResult(
            bool isValid,
            CoopLobbyJoinFailureReason failureReason,
            string localizationKey,
            string diagnosticDetail)
        {
            IsValid = isValid;
            FailureReason = failureReason;
            LocalizationKey = localizationKey ?? string.Empty;
            DiagnosticDetail = diagnosticDetail ?? string.Empty;
        }

        public static CoopLobbyValidationResult Valid()
        {
            return new CoopLobbyValidationResult(true, CoopLobbyJoinFailureReason.None, string.Empty, string.Empty);
        }

        public static CoopLobbyValidationResult Fail(
            CoopLobbyJoinFailureReason reason,
            string localizationKey,
            string diagnosticDetail)
        {
            return new CoopLobbyValidationResult(false, reason, localizationKey, diagnosticDetail);
        }
    }

    /// <summary>
    /// Zero-allocation telemetry snapshot exposed by <see cref="ICoopSteamTransportBridge"/> (S036).
    /// </summary>
    public readonly struct CoopSteamTransportTelemetry
    {
        public CoopSteamTransportState State { get; }
        public bool IsRelayActive { get; }
        public int ActivePeerCount { get; }
        public ulong LocalSteamId { get; }
        public ulong HostSteamId { get; }
        public float EstimatedRttMs { get; }
        public float BytesPerSecondOut { get; }
        public float BytesPerSecondIn { get; }
        public string LastError { get; }

        public CoopSteamTransportTelemetry(
            CoopSteamTransportState state,
            bool isRelayActive,
            int activePeerCount,
            ulong localSteamId,
            ulong hostSteamId,
            float estimatedRttMs,
            float bytesPerSecondOut,
            float bytesPerSecondIn,
            string lastError)
        {
            State = state;
            IsRelayActive = isRelayActive;
            ActivePeerCount = activePeerCount;
            LocalSteamId = localSteamId;
            HostSteamId = hostSteamId;
            EstimatedRttMs = estimatedRttMs;
            BytesPerSecondOut = bytesPerSecondOut;
            BytesPerSecondIn = bytesPerSecondIn;
            LastError = lastError ?? string.Empty;
        }
    }

    /// <summary>
    /// Deterministic, locale-invariant 6-character Room Code generator & Rich Presence lobby parser (S036).
    /// Excludes visually ambiguous characters (0, 1, I, L, O).
    /// </summary>
    public static class CoopRoomCodeGenerator
    {
        public const int CodeLength = 6;
        public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

        public static string GenerateDeterministic(ulong lobbyId, ulong hostSteamId, uint salt = 0u)
        {
            ulong state = SplitMix64(lobbyId ^ 0x9E3779B97F4A7C15UL);
            state ^= SplitMix64(hostSteamId + ((ulong)salt * 0xBF58476D1CE4E5B9UL));
            state = SplitMix64(state + 0x94D049BB133111EBUL);

            Span<char> chars = stackalloc char[CodeLength];
            uint alphabetLen = (uint)Alphabet.Length;
            for (int i = 0; i < CodeLength; i++)
            {
                state = SplitMix64(state + (ulong)(i + 1) * 0x9E3779B97F4A7C15UL);
                int idx = (int)(state % alphabetLen);
                chars[i] = Alphabet[idx];
            }

            return new string(chars);
        }

        public static string Normalize(string rawCode)
        {
            if (string.IsNullOrWhiteSpace(rawCode))
                return string.Empty;

            Span<char> buffer = stackalloc char[rawCode.Length];
            int count = 0;
            for (int i = 0; i < rawCode.Length; i++)
            {
                char ch = rawCode[i];
                if (char.IsWhiteSpace(ch) || ch == '-')
                    continue;

                if (ch >= 'a' && ch <= 'z')
                    ch = (char)(ch - ('a' - 'A'));

                buffer[count++] = ch;
            }

            return count == 0 ? string.Empty : new string(buffer.Slice(0, count));
        }

        public static bool IsValid(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length != CodeLength)
                return false;

            for (int i = 0; i < CodeLength; i++)
            {
                if (Alphabet.IndexOf(code[i]) < 0)
                    return false;
            }

            return true;
        }

        public static bool TryNormalize(string rawCode, out string normalized)
        {
            normalized = Normalize(rawCode);
            if (!IsValid(normalized))
            {
                normalized = string.Empty;
                return false;
            }

            return true;
        }

        public static bool TryParseRichPresenceLobbyId(string connectValue, out ulong lobbyId)
        {
            lobbyId = 0UL;
            if (string.IsNullOrWhiteSpace(connectValue))
                return false;

            string trimmed = connectValue.Trim();
            const string prefix = "+connect_lobby";
            string numericPart;

            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                numericPart = trimmed.Substring(prefix.Length).Trim();
            }
            else
            {
                numericPart = trimmed;
            }

            if (string.IsNullOrEmpty(numericPart))
                return false;

            int spaceIdx = numericPart.IndexOf(' ');
            if (spaceIdx > 0)
                numericPart = numericPart.Substring(0, spaceIdx);

            if (!ulong.TryParse(numericPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsed))
                return false;

            if (parsed == 0UL)
                return false;

            lobbyId = parsed;
            return true;
        }

        private static ulong SplitMix64(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }
    }

    /// <summary>
    /// Locale-invariant validator verifying BalanceCatalog SHA-256 checksum, MapId, and protocol parity
    /// against remote Steam Lobby metadata before starting the client transport (S036 WP-04).
    /// </summary>
    public static class CoopLobbyMetadataValidator
    {
        public static CoopLobbyValidationResult ValidateJoinCompatibility(
            in CoopLobbyMetadata remoteLobby,
            string localBalanceChecksum,
            string localMapId,
            ushort localProtocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion,
            string localBuildTag = CoopConnectionApprovalCodec.DefaultBuildTag,
            bool requireMapParity = true)
        {
            string expectedBuildTag = string.IsNullOrWhiteSpace(localBuildTag)
                ? CoopConnectionApprovalCodec.DefaultBuildTag
                : localBuildTag.Trim();

            if (remoteLobby.ProtocolVersion != localProtocolVersion ||
                (!string.IsNullOrEmpty(remoteLobby.BuildTag) &&
                 !string.Equals(remoteLobby.BuildTag, expectedBuildTag, StringComparison.Ordinal)))
            {
                return CoopLobbyValidationResult.Fail(
                    CoopLobbyJoinFailureReason.ProtocolVersionMismatch,
                    "UI.LOBBY.ERR_PROTOCOL_MISMATCH",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "ProtocolMismatch:Expected={0}/{1},Got={2}/{3}",
                        localProtocolVersion,
                        expectedBuildTag,
                        remoteLobby.ProtocolVersion,
                        remoteLobby.BuildTag));
            }

            string normalizedLocalChecksum = string.IsNullOrWhiteSpace(localBalanceChecksum)
                ? string.Empty
                : localBalanceChecksum.Trim().ToLowerInvariant();

            if (normalizedLocalChecksum.Length != 64 ||
                !remoteLobby.HasValidChecksum ||
                !string.Equals(remoteLobby.BalanceChecksum, normalizedLocalChecksum, StringComparison.OrdinalIgnoreCase))
            {
                return CoopLobbyValidationResult.Fail(
                    CoopLobbyJoinFailureReason.BalanceChecksumMismatch,
                    "UI.LOBBY.ERR_CHECKSUM_MISMATCH",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "BalanceChecksumMismatch:Expected={0},Got={1}",
                        normalizedLocalChecksum,
                        remoteLobby.BalanceChecksum));
            }

            string normalizedLocalMap = string.IsNullOrWhiteSpace(localMapId)
                ? string.Empty
                : localMapId.Trim();

            if (requireMapParity && !string.IsNullOrEmpty(normalizedLocalMap))
            {
                if (string.IsNullOrEmpty(remoteLobby.MapId) ||
                    !string.Equals(remoteLobby.MapId, normalizedLocalMap, StringComparison.OrdinalIgnoreCase))
                {
                    return CoopLobbyValidationResult.Fail(
                        CoopLobbyJoinFailureReason.MapIdMismatch,
                        "UI.LOBBY.ERR_MAP_MISMATCH",
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "MapIdMismatch:Expected={0},Got={1}",
                            normalizedLocalMap,
                            remoteLobby.MapId));
                }
            }

            if (remoteLobby.MaxPlayers < 1 || remoteLobby.MaxPlayers > 4)
            {
                return CoopLobbyValidationResult.Fail(
                    CoopLobbyJoinFailureReason.LobbyFull,
                    "UI.LOBBY.ERR_LOBBY_FULL",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "InvalidMaxPlayers:{0}",
                        remoteLobby.MaxPlayers));
            }

            return CoopLobbyValidationResult.Valid();
        }

        public static string FormatLocalizedFallbackMessage(in CoopLobbyValidationResult result)
        {
            if (result.IsValid)
                return string.Empty;

            switch (result.FailureReason)
            {
                case CoopLobbyJoinFailureReason.SteamUnavailable:
                    return "Steam client is unavailable. Running in offline solo mode or launch Steam to use Co-op lobbies.";
                case CoopLobbyJoinFailureReason.InvalidRoomCode:
                    return "Invalid room code. Enter a 6-character code using valid letters and digits.";
                case CoopLobbyJoinFailureReason.LobbyNotFound:
                    return "No matching Co-op lobby was found for that room code.";
                case CoopLobbyJoinFailureReason.LobbyFull:
                    return "This Co-op lobby is already full.";
                case CoopLobbyJoinFailureReason.JoinTimedOut:
                    return "Timed out while contacting the Steam lobby.";
                case CoopLobbyJoinFailureReason.BalanceChecksumMismatch:
                    return "Version mismatch: Host BalanceCatalog checksum differs from your local build.";
                case CoopLobbyJoinFailureReason.MapIdMismatch:
                    return "Map mismatch: Host selected a different arena map than your active selection.";
                case CoopLobbyJoinFailureReason.ProtocolVersionMismatch:
                    return "Protocol mismatch: Host is running an incompatible build or netcode version.";
                case CoopLobbyJoinFailureReason.DuplicateJoinInProgress:
                    return "A lobby join or creation request is already in progress.";
                case CoopLobbyJoinFailureReason.TransportStartFailed:
                    return "Failed to initialize Steam P2P transport for the target host.";
                case CoopLobbyJoinFailureReason.Cancelled:
                    return "Lobby operation was cancelled.";
                default:
                    return string.IsNullOrEmpty(result.DiagnosticDetail)
                        ? "Unable to join Steam lobby."
                        : string.Format(CultureInfo.InvariantCulture, "Unable to join Steam lobby ({0}).", result.DiagnosticDetail);
            }
        }
    }

    /// <summary>
    /// Pure C# re-entrancy & mid-session lobby switch guard (S036 WP-03).
    /// Ensures overlapping join/invite callbacks are rejected and prior lobbies are flagged for clean exit.
    /// </summary>
    public sealed class CoopLobbyJoinGuard
    {
        public ulong CurrentLobbyId { get; private set; }
        public ulong PendingJoinLobbyId { get; private set; }
        public bool IsOperationInProgress { get; private set; }

        public bool TryBeginCreate(out CoopLobbyJoinFailureReason failureReason, out bool needsLeaveCurrentLobby)
        {
            if (IsOperationInProgress)
            {
                failureReason = CoopLobbyJoinFailureReason.DuplicateJoinInProgress;
                needsLeaveCurrentLobby = false;
                return false;
            }

            IsOperationInProgress = true;
            PendingJoinLobbyId = 0UL;
            needsLeaveCurrentLobby = CurrentLobbyId != 0UL;
            failureReason = CoopLobbyJoinFailureReason.None;
            return true;
        }

        public bool TryBeginJoin(ulong targetLobbyId, out CoopLobbyJoinFailureReason failureReason, out bool needsLeaveCurrentLobby)
        {
            if (IsOperationInProgress)
            {
                failureReason = CoopLobbyJoinFailureReason.DuplicateJoinInProgress;
                needsLeaveCurrentLobby = false;
                return false;
            }

            if (targetLobbyId != 0UL && targetLobbyId == CurrentLobbyId)
            {
                failureReason = CoopLobbyJoinFailureReason.DuplicateJoinInProgress;
                needsLeaveCurrentLobby = false;
                return false;
            }

            IsOperationInProgress = true;
            PendingJoinLobbyId = targetLobbyId;
            needsLeaveCurrentLobby = CurrentLobbyId != 0UL && CurrentLobbyId != targetLobbyId;
            failureReason = CoopLobbyJoinFailureReason.None;
            return true;
        }

        public void CompleteOperation(ulong activeLobbyId)
        {
            IsOperationInProgress = false;
            PendingJoinLobbyId = 0UL;
            CurrentLobbyId = activeLobbyId;
        }

        public void FailOperation()
        {
            IsOperationInProgress = false;
            PendingJoinLobbyId = 0UL;
        }

        public void MarkLeftLobby()
        {
            CurrentLobbyId = 0UL;
            if (!IsOperationInProgress)
                PendingJoinLobbyId = 0UL;
        }
    }

    /// <summary>
    /// Narrow runtime port decoupling Steamworks SDK / P2P relay lifecycle from lobby orchestration (S036 WP-01).
    /// </summary>
    public interface ICoopSteamTransportBridge
    {
        bool IsSteamSdkCompiled { get; }
        bool IsSteamInitialized { get; }
        bool IsRelayActive { get; }
        ulong LocalSteamId { get; }
        ulong TargetHostSteamId { get; }
        CoopSteamTransportState State { get; }
        string LastError { get; }

        bool TryInitializeSteam();
        bool ConfigureForHost(ulong hostSteamId);
        bool ConfigureForClient(ulong hostSteamId);
        void ResetTransportState();
        void ShutdownSteam();
        CoopSteamTransportTelemetry GetSteamTelemetry();

        event Action<CoopSteamTransportState> StateChanged;
    }
}
