using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_STEAMWORKS_NET
using Steamworks;
#elif LS_HAS_FACEPUNCH_STEAMWORKS
using Steamworks;
using Steamworks.Data;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S036 Steam Lobby orchestrator handling Public/Friends/Private creation, 6-char Room Code queries,
    /// Steam Overlay friend invites, Rich Presence join callbacks, and BalanceCatalog/MapId validation.
    /// </summary>
    public sealed class SteamLobbyManager : MonoBehaviour
    {
        public const int MinLobbyPlayers = 1;
        public const int MaxLobbyPlayers = 4;

        [Header("Dependencies (Cached in Awake)")]
        [SerializeField] private SteamP2PTransportBridge _transportBridge;
        [SerializeField] private CoopNetworkBootstrap _networkBootstrap;

        [Header("Lobby & Metadata Defaults (S036)")]
        [SerializeField] private string _defaultMapId = CoopSessionResilienceConstants.DefaultMapId;
        [SerializeField] private float _lobbyOperationTimeoutSeconds = 10.0f;
        [SerializeField] private ushort _protocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion;
        [SerializeField] private string _protocolBuildTag = CoopConnectionApprovalCodec.DefaultBuildTag;
        [SerializeField] private bool _requireMapParityOnJoin = true;

        private readonly CoopLobbyJoinGuard _joinGuard = new CoopLobbyJoinGuard();
        private CancellationTokenSource _lifetimeCts;
        private string _localBalanceChecksum = string.Empty;
        private string _activeMapId = CoopSessionResilienceConstants.DefaultMapId;
        private bool _initialized;
        private bool _callbacksRegistered;
        private bool _checkedLaunchArgs;

#if LS_HAS_STEAMWORKS_NET
        private Callback<GameLobbyJoinRequested_t> _gameLobbyJoinRequestedCb;
        private Callback<GameRichPresenceJoinRequested_t> _gameRichPresenceJoinRequestedCb;
        private Callback<LobbyDataUpdate_t> _lobbyDataUpdateCb;
        private CallResult<LobbyCreated_t> _lobbyCreatedCallResult;
        private CallResult<LobbyMatchList_t> _lobbyMatchListCallResult;
        private CallResult<LobbyEnter_t> _lobbyEnterCallResult;
        private TaskCompletionSource<LobbyCreated_t> _pendingCreateTcs;
        private TaskCompletionSource<LobbyMatchList_t> _pendingMatchListTcs;
        private TaskCompletionSource<LobbyEnter_t> _pendingEnterTcs;
        private TaskCompletionSource<ulong> _pendingMetadataLobbyIdTcs;
        private ulong _awaitingMetadataLobbyId;
#endif

        public ulong ActiveLobbyId { get; private set; }
        public string CurrentRoomCode { get; private set; } = string.Empty;
        public string ActiveMapId => _activeMapId;
        public string LocalBalanceChecksum => _localBalanceChecksum;
        public CoopLobbyVisibility CurrentVisibility { get; private set; } = CoopLobbyVisibility.FriendsOnly;
        public CoopLobbyMetadata CurrentLobbyMetadata { get; private set; }
        public bool IsInLobby => ActiveLobbyId != 0UL;
        public bool IsOperationInProgress => _joinGuard.IsOperationInProgress;
        public CoopLobbyValidationResult LastValidationResult { get; private set; } = CoopLobbyValidationResult.Valid();
        public string LastErrorMessage { get; private set; } = string.Empty;

        public event Action<CoopLobbyMetadata> LobbyCreated;
        public event Action<CoopLobbyMetadata> LobbyJoined;
        public event Action<CoopLobbyValidationResult> LobbyJoinFailed;
        public event Action<ulong> LobbyLeft;
        public event Action<ulong, ulong> InviteJoinRequested;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            if (_lifetimeCts == null || _lifetimeCts.IsCancellationRequested)
                _lifetimeCts = new CancellationTokenSource();

            RegisterSteamCallbacks();
            if (!_checkedLaunchArgs)
            {
                _checkedLaunchArgs = true;
                TryCheckLaunchCommandLineInvite();
            }
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            if (_transportBridge == null)
                _transportBridge = GetComponent<SteamP2PTransportBridge>();
            if (_networkBootstrap == null)
                _networkBootstrap = GetComponent<CoopNetworkBootstrap>() ?? CoopNetworkBootstrap.Instance;

            _localBalanceChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;
            _activeMapId = string.IsNullOrWhiteSpace(_defaultMapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : _defaultMapId.Trim();
        }

        public void ConfigureReferences(SteamP2PTransportBridge transportBridge, CoopNetworkBootstrap networkBootstrap)
        {
            _transportBridge = transportBridge != null ? transportBridge : _transportBridge;
            _networkBootstrap = networkBootstrap != null ? networkBootstrap : _networkBootstrap;
        }

        public void SetActiveMapId(string mapId)
        {
            EnsureInitialized();
            _activeMapId = string.IsNullOrWhiteSpace(mapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : mapId.Trim();

#if LS_HAS_STEAMWORKS_NET
            if (IsInLobby && _transportBridge != null && _transportBridge.IsSteamInitialized)
            {
                var lobbySteamId = new CSteamID(ActiveLobbyId);
                if (SteamMatchmaking.GetLobbyOwner(lobbySteamId) == SteamUser.GetSteamID())
                {
                    SteamMatchmaking.SetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.MapId, _activeMapId);
                    UpdateRichPresence(_activeMapId, ActiveLobbyId);
                }
            }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            if (IsInLobby && _transportBridge != null && _transportBridge.IsSteamInitialized)
            {
                var lobby = new Lobby(ActiveLobbyId);
                if (lobby.Owner.Id.Value == _transportBridge.LocalSteamId)
                {
                    lobby.SetData(CoopLobbyMetadataKeys.MapId, _activeMapId);
                    UpdateRichPresence(_activeMapId, ActiveLobbyId);
                }
            }
#endif
        }

        public CoopLobbyValidationResult ValidateRemoteLobbyMetadata(in CoopLobbyMetadata remoteMetadata)
        {
            EnsureInitialized();
            return CoopLobbyMetadataValidator.ValidateJoinCompatibility(
                in remoteMetadata,
                _localBalanceChecksum,
                _activeMapId,
                _protocolVersion,
                _protocolBuildTag,
                _requireMapParityOnJoin);
        }

        // Authoritative S036 Contract (REQ-NET-001)
        public Task<string> CreateLobbyAsync(int maxPlayers, bool friendsOnly)
        {
            CoopLobbyVisibility visibility = friendsOnly
                ? CoopLobbyVisibility.FriendsOnly
                : CoopLobbyVisibility.Public;
            return CreateLobbyAsync(maxPlayers, visibility, null, CancellationToken.None);
        }

        public async Task<string> CreateLobbyAsync(
            int maxPlayers,
            CoopLobbyVisibility visibility,
            string activeMapId = null,
            CancellationToken cancellationToken = default)
        {
            EnsureInitialized();

            if (!string.IsNullOrWhiteSpace(activeMapId))
                _activeMapId = activeMapId.Trim();

            int clampedMax = Mathf.Clamp(maxPlayers, MinLobbyPlayers, MaxLobbyPlayers);
            if (!_joinGuard.TryBeginCreate(out CoopLobbyJoinFailureReason guardFailure, out bool needsLeaveCurrent))
            {
                RecordFailure(
                    guardFailure,
                    "UI.LOBBY.ERR_OPERATION_IN_PROGRESS",
                    "Cannot create lobby while another lobby operation is in progress.");
                return string.Empty;
            }

            if (needsLeaveCurrent)
                LeaveLobbyInternal(shutdownBootstrap: true);

            if (_transportBridge == null || !_transportBridge.TryInitializeSteam())
            {
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.SteamUnavailable,
                    "UI.LOBBY.ERR_STEAM_UNAVAILABLE",
                    _transportBridge != null ? _transportBridge.LastError : "MissingSteamTransportBridge");
                return string.Empty;
            }

            using (var linkedCts = CreateLinkedCts(cancellationToken))
            {
                CancellationToken token = linkedCts.Token;
#if LS_HAS_STEAMWORKS_NET
                try
                {
                    ELobbyType steamLobbyType = ToSteamworksNetLobbyType(visibility);
                    _pendingCreateTcs = new TaskCompletionSource<LobbyCreated_t>();
                    SteamAPICall_t handle = SteamMatchmaking.CreateLobby(steamLobbyType, clampedMax);
                    _lobbyCreatedCallResult.Set(handle);

                    LobbyCreated_t created = await AwaitWithTimeoutAsync(_pendingCreateTcs.Task, token);
                    if (created.m_eResult != EResult.k_EResultOK || created.m_ulSteamIDLobby == 0UL)
                    {
                        _joinGuard.FailOperation();
                        RecordFailure(
                            CoopLobbyJoinFailureReason.UnknownError,
                            "UI.LOBBY.ERR_CREATE_FAILED",
                            "SteamCreateLobbyResult:" + created.m_eResult.ToString());
                        return string.Empty;
                    }

                    ulong lobbyId = created.m_ulSteamIDLobby;
                    ulong localSteamId = _transportBridge.LocalSteamId;
                    string roomCode = CoopRoomCodeGenerator.GenerateDeterministic(lobbyId, localSteamId);

                    var lobbySteamId = new CSteamID(lobbyId);
                    WriteSteamworksNetLobbyMetadata(lobbySteamId, roomCode, visibility, clampedMax, localSteamId);

                    if (!TryStartHostTransport(localSteamId))
                    {
                        SteamMatchmaking.LeaveLobby(lobbySteamId);
                        _joinGuard.FailOperation();
                        RecordFailure(
                            CoopLobbyJoinFailureReason.TransportStartFailed,
                            "UI.LOBBY.ERR_TRANSPORT_START",
                            _networkBootstrap != null ? _networkBootstrap.LastDisconnectReason : "MissingBootstrap");
                        return string.Empty;
                    }

                    var metadata = BuildLocalMetadata(lobbyId, localSteamId, roomCode, visibility, clampedMax);
                    CompleteLobbyEntry(metadata, isHostCreate: true);
                    UpdateRichPresence(_activeMapId, lobbyId);
                    return roomCode;
                }
                catch (OperationCanceledException)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.Cancelled, "UI.LOBBY.ERR_CANCELLED", "CreateLobbyCancelled");
                    return string.Empty;
                }
                catch (TimeoutException ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.JoinTimedOut, "UI.LOBBY.ERR_TIMEOUT", ex.Message);
                    return string.Empty;
                }
                catch (Exception ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.UnknownError, "UI.LOBBY.ERR_CREATE_FAILED", ex.Message);
                    return string.Empty;
                }
                finally
                {
                    _pendingCreateTcs = null;
                }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
                try
                {
                    Lobby? createdNullable = await AwaitTaskWithTimeoutAsync(
                        SteamMatchmaking.CreateLobbyAsync(clampedMax),
                        token);

                    if (!createdNullable.HasValue || createdNullable.Value.Id.Value == 0UL)
                    {
                        _joinGuard.FailOperation();
                        RecordFailure(
                            CoopLobbyJoinFailureReason.UnknownError,
                            "UI.LOBBY.ERR_CREATE_FAILED",
                            "FacepunchCreateLobbyReturnedNull");
                        return string.Empty;
                    }

                    Lobby lobby = createdNullable.Value;
                    ApplyFacepunchLobbyVisibility(lobby, visibility);
                    ulong lobbyId = lobby.Id.Value;
                    ulong localSteamId = _transportBridge.LocalSteamId;
                    string roomCode = CoopRoomCodeGenerator.GenerateDeterministic(lobbyId, localSteamId);

                    WriteFacepunchLobbyMetadata(lobby, roomCode, visibility, clampedMax, localSteamId);

                    if (!TryStartHostTransport(localSteamId))
                    {
                        lobby.Leave();
                        _joinGuard.FailOperation();
                        RecordFailure(
                            CoopLobbyJoinFailureReason.TransportStartFailed,
                            "UI.LOBBY.ERR_TRANSPORT_START",
                            _networkBootstrap != null ? _networkBootstrap.LastDisconnectReason : "MissingBootstrap");
                        return string.Empty;
                    }

                    var metadata = BuildLocalMetadata(lobbyId, localSteamId, roomCode, visibility, clampedMax);
                    CompleteLobbyEntry(metadata, isHostCreate: true);
                    UpdateRichPresence(_activeMapId, lobbyId);
                    return roomCode;
                }
                catch (OperationCanceledException)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.Cancelled, "UI.LOBBY.ERR_CANCELLED", "CreateLobbyCancelled");
                    return string.Empty;
                }
                catch (TimeoutException ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.JoinTimedOut, "UI.LOBBY.ERR_TIMEOUT", ex.Message);
                    return string.Empty;
                }
                catch (Exception ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.UnknownError, "UI.LOBBY.ERR_CREATE_FAILED", ex.Message);
                    return string.Empty;
                }
#else
                await Task.CompletedTask;
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.SteamUnavailable,
                    "UI.LOBBY.ERR_STEAM_UNAVAILABLE",
                    "SteamworksSdkNotCompiled");
                return string.Empty;
#endif
            }
        }

        // Authoritative S036 Contract (REQ-NET-001)
        public Task<bool> JoinByCodeAsync(string code)
        {
            return JoinByCodeAsync(code, CancellationToken.None);
        }

        public async Task<bool> JoinByCodeAsync(string code, CancellationToken cancellationToken)
        {
            EnsureInitialized();
            if (!CoopRoomCodeGenerator.TryNormalize(code, out string normalizedCode))
            {
                RecordFailure(
                    CoopLobbyJoinFailureReason.InvalidRoomCode,
                    "UI.LOBBY.ERR_INVALID_ROOM_CODE",
                    "InvalidRoomCodeFormat");
                return false;
            }

            if (!_joinGuard.TryBeginJoin(0UL, out CoopLobbyJoinFailureReason guardFailure, out bool needsLeaveCurrent))
            {
                RecordFailure(
                    guardFailure,
                    "UI.LOBBY.ERR_OPERATION_IN_PROGRESS",
                    "Lobby join already in progress.");
                return false;
            }

            if (needsLeaveCurrent)
                LeaveLobbyInternal(shutdownBootstrap: true);

            if (_transportBridge == null || !_transportBridge.TryInitializeSteam())
            {
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.SteamUnavailable,
                    "UI.LOBBY.ERR_STEAM_UNAVAILABLE",
                    _transportBridge != null ? _transportBridge.LastError : "MissingSteamTransportBridge");
                return false;
            }

            using (var linkedCts = CreateLinkedCts(cancellationToken))
            {
                CancellationToken token = linkedCts.Token;
#if LS_HAS_STEAMWORKS_NET
                try
                {
                    SteamMatchmaking.AddRequestLobbyListStringFilter(
                        CoopLobbyMetadataKeys.RoomCode,
                        normalizedCode,
                        ELobbyComparison.k_ELobbyComparisonEqual);
                    SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
                    SteamMatchmaking.AddRequestLobbyListResultCountFilter(8);

                    _pendingMatchListTcs = new TaskCompletionSource<LobbyMatchList_t>();
                    SteamAPICall_t listHandle = SteamMatchmaking.RequestLobbyList();
                    _lobbyMatchListCallResult.Set(listHandle);

                    LobbyMatchList_t matchList = await AwaitWithTimeoutAsync(_pendingMatchListTcs.Task, token);
                    if (matchList.m_nLobbiesMatching == 0u)
                    {
                        _joinGuard.FailOperation();
                        RecordFailure(
                            CoopLobbyJoinFailureReason.LobbyNotFound,
                            "UI.LOBBY.ERR_LOBBY_NOT_FOUND",
                            "NoLobbyFoundForCode:" + normalizedCode);
                        return false;
                    }

                    CSteamID targetLobby = SteamMatchmaking.GetLobbyByIndex(0);
                    return await EnterAndValidateSteamworksNetLobbyAsync(targetLobby, token);
                }
                catch (OperationCanceledException)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.Cancelled, "UI.LOBBY.ERR_CANCELLED", "JoinByCodeCancelled");
                    return false;
                }
                catch (TimeoutException ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.JoinTimedOut, "UI.LOBBY.ERR_TIMEOUT", ex.Message);
                    return false;
                }
                catch (Exception ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.UnknownError, "UI.LOBBY.ERR_JOIN_FAILED", ex.Message);
                    return false;
                }
                finally
                {
                    _pendingMatchListTcs = null;
                }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
                try
                {
                    Lobby[] matches = await AwaitTaskWithTimeoutAsync(
                        SteamMatchmaking.LobbyList
                            .FilterDistanceWorldwide()
                            .WithKeyValue(CoopLobbyMetadataKeys.RoomCode, normalizedCode)
                            .WithMaxResults(8)
                            .RequestAsync(),
                        token);

                    if (matches == null || matches.Length == 0)
                    {
                        _joinGuard.FailOperation();
                        RecordFailure(
                            CoopLobbyJoinFailureReason.LobbyNotFound,
                            "UI.LOBBY.ERR_LOBBY_NOT_FOUND",
                            "NoLobbyFoundForCode:" + normalizedCode);
                        return false;
                    }

                    return await EnterAndValidateFacepunchLobbyAsync(matches[0].Id.Value, token);
                }
                catch (OperationCanceledException)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.Cancelled, "UI.LOBBY.ERR_CANCELLED", "JoinByCodeCancelled");
                    return false;
                }
                catch (TimeoutException ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.JoinTimedOut, "UI.LOBBY.ERR_TIMEOUT", ex.Message);
                    return false;
                }
                catch (Exception ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.UnknownError, "UI.LOBBY.ERR_JOIN_FAILED", ex.Message);
                    return false;
                }
#else
                await Task.CompletedTask;
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.SteamUnavailable,
                    "UI.LOBBY.ERR_STEAM_UNAVAILABLE",
                    "SteamworksSdkNotCompiled");
                return false;
#endif
            }
        }

        public async Task<bool> JoinLobbyByIdAsync(ulong targetLobbyId, CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            if (targetLobbyId == 0UL)
            {
                RecordFailure(
                    CoopLobbyJoinFailureReason.LobbyNotFound,
                    "UI.LOBBY.ERR_LOBBY_NOT_FOUND",
                    "TargetLobbyIdIsZero");
                return false;
            }

            if (!_joinGuard.TryBeginJoin(targetLobbyId, out CoopLobbyJoinFailureReason guardFailure, out bool needsLeaveCurrent))
            {
                RecordFailure(
                    guardFailure,
                    "UI.LOBBY.ERR_OPERATION_IN_PROGRESS",
                    "DuplicateOrActiveLobbyJoinRejected");
                return false;
            }

            if (needsLeaveCurrent)
                LeaveLobbyInternal(shutdownBootstrap: true);

            if (_transportBridge == null || !_transportBridge.TryInitializeSteam())
            {
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.SteamUnavailable,
                    "UI.LOBBY.ERR_STEAM_UNAVAILABLE",
                    _transportBridge != null ? _transportBridge.LastError : "MissingSteamTransportBridge");
                return false;
            }

            using (var linkedCts = CreateLinkedCts(cancellationToken))
            {
                CancellationToken token = linkedCts.Token;
#if LS_HAS_STEAMWORKS_NET
                try
                {
                    return await EnterAndValidateSteamworksNetLobbyAsync(new CSteamID(targetLobbyId), token);
                }
                catch (OperationCanceledException)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.Cancelled, "UI.LOBBY.ERR_CANCELLED", "JoinByIdCancelled");
                    return false;
                }
                catch (TimeoutException ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.JoinTimedOut, "UI.LOBBY.ERR_TIMEOUT", ex.Message);
                    return false;
                }
                catch (Exception ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.UnknownError, "UI.LOBBY.ERR_JOIN_FAILED", ex.Message);
                    return false;
                }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
                try
                {
                    return await EnterAndValidateFacepunchLobbyAsync(targetLobbyId, token);
                }
                catch (OperationCanceledException)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.Cancelled, "UI.LOBBY.ERR_CANCELLED", "JoinByIdCancelled");
                    return false;
                }
                catch (TimeoutException ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.JoinTimedOut, "UI.LOBBY.ERR_TIMEOUT", ex.Message);
                    return false;
                }
                catch (Exception ex)
                {
                    _joinGuard.FailOperation();
                    RecordFailure(CoopLobbyJoinFailureReason.UnknownError, "UI.LOBBY.ERR_JOIN_FAILED", ex.Message);
                    return false;
                }
#else
                await Task.CompletedTask;
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.SteamUnavailable,
                    "UI.LOBBY.ERR_STEAM_UNAVAILABLE",
                    "SteamworksSdkNotCompiled");
                return false;
#endif
            }
        }

        public bool OpenFriendInviteOverlay()
        {
            EnsureInitialized();
            if (!IsInLobby || _transportBridge == null || !_transportBridge.IsSteamInitialized)
                return false;

#if LS_HAS_STEAMWORKS_NET
            SteamFriends.ActivateGameOverlayInviteDialog(new CSteamID(ActiveLobbyId));
            return true;
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            SteamFriends.OpenGameInviteOverlay(new SteamId { Value = ActiveLobbyId });
            return true;
#else
            return false;
#endif
        }

        public bool InviteFriend(ulong friendSteamId)
        {
            EnsureInitialized();
            if (!IsInLobby || friendSteamId == 0UL || _transportBridge == null || !_transportBridge.IsSteamInitialized)
                return false;

#if LS_HAS_STEAMWORKS_NET
            return SteamMatchmaking.InviteUserToLobby(new CSteamID(ActiveLobbyId), new CSteamID(friendSteamId));
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            var lobby = new Lobby(ActiveLobbyId);
            return lobby.InviteFriend(new SteamId { Value = friendSteamId });
#else
            return false;
#endif
        }

        public Task<bool> HandleGameLobbyJoinRequestedAsync(ulong targetLobbyId, ulong inviterSteamId = 0UL)
        {
            InviteJoinRequested?.Invoke(targetLobbyId, inviterSteamId);
            return JoinLobbyByIdAsync(targetLobbyId);
        }

        public Task<bool> HandleRichPresenceJoinRequestedAsync(string connectString, ulong friendSteamId = 0UL)
        {
            if (!CoopRoomCodeGenerator.TryParseRichPresenceLobbyId(connectString, out ulong targetLobbyId))
            {
                RecordFailure(
                    CoopLobbyJoinFailureReason.LobbyNotFound,
                    "UI.LOBBY.ERR_INVALID_INVITE",
                    "UnparseableRichPresenceConnectString");
                return Task.FromResult(false);
            }

            InviteJoinRequested?.Invoke(targetLobbyId, friendSteamId);
            return JoinLobbyByIdAsync(targetLobbyId);
        }

        public void LeaveLobby()
        {
            LeaveLobbyInternal(shutdownBootstrap: true);
        }

        private void LeaveLobbyInternal(bool shutdownBootstrap)
        {
            ulong previousLobbyId = ActiveLobbyId;

            if (shutdownBootstrap && _networkBootstrap != null && _networkBootstrap.IsUsingSteamP2P)
                _networkBootstrap.ShutdownSession();

#if LS_HAS_STEAMWORKS_NET
            if (previousLobbyId != 0UL && _transportBridge != null && _transportBridge.IsSteamInitialized)
            {
                try
                {
                    SteamMatchmaking.LeaveLobby(new CSteamID(previousLobbyId));
                    SteamFriends.ClearRichPresence();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SteamLobbyManager] Error leaving Steamworks.NET lobby: " + ex.Message);
                }
            }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            if (previousLobbyId != 0UL && _transportBridge != null && _transportBridge.IsSteamInitialized)
            {
                try
                {
                    new Lobby(previousLobbyId).Leave();
                    SteamFriends.ClearRichPresence();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[SteamLobbyManager] Error leaving Facepunch lobby: " + ex.Message);
                }
            }
#endif

            ActiveLobbyId = 0UL;
            CurrentRoomCode = string.Empty;
            CurrentLobbyMetadata = default;
            _joinGuard.MarkLeftLobby();

            if (previousLobbyId != 0UL)
                LobbyLeft?.Invoke(previousLobbyId);
        }

        private bool TryStartHostTransport(ulong hostSteamId)
        {
            if (_networkBootstrap == null)
                _networkBootstrap = CoopNetworkBootstrap.Instance;

            if (_networkBootstrap == null)
                return false;

            return _networkBootstrap.StartSteamP2PHost(hostSteamId, fallbackToSoloOnFailure: false);
        }

        private bool TryStartClientTransport(ulong hostSteamId)
        {
            if (_networkBootstrap == null)
                _networkBootstrap = CoopNetworkBootstrap.Instance;

            if (_networkBootstrap == null)
                return false;

            return _networkBootstrap.StartSteamP2PClient(hostSteamId);
        }

        private void CompleteLobbyEntry(in CoopLobbyMetadata metadata, bool isHostCreate)
        {
            ActiveLobbyId = metadata.LobbyId;
            CurrentRoomCode = metadata.RoomCode;
            CurrentVisibility = metadata.Visibility;
            CurrentLobbyMetadata = metadata;
            LastValidationResult = CoopLobbyValidationResult.Valid();
            LastErrorMessage = string.Empty;
            _joinGuard.CompleteOperation(metadata.LobbyId);

            if (isHostCreate)
                LobbyCreated?.Invoke(metadata);
            else
                LobbyJoined?.Invoke(metadata);
        }

        private CoopLobbyMetadata BuildLocalMetadata(
            ulong lobbyId,
            ulong hostSteamId,
            string roomCode,
            CoopLobbyVisibility visibility,
            int maxPlayers)
        {
            return new CoopLobbyMetadata(
                lobbyId,
                hostSteamId,
                roomCode,
                _localBalanceChecksum,
                _activeMapId,
                _protocolVersion,
                _protocolBuildTag,
                visibility,
                maxPlayers);
        }

        private void RecordFailure(
            CoopLobbyJoinFailureReason reason,
            string localizationKey,
            string diagnosticDetail)
        {
            var result = CoopLobbyValidationResult.Fail(reason, localizationKey, diagnosticDetail);
            LastValidationResult = result;
            LastErrorMessage = CoopLobbyMetadataValidator.FormatLocalizedFallbackMessage(in result);
            Debug.LogWarning("[SteamLobbyManager] " + LastErrorMessage + " (" + diagnosticDetail + ")");
            LobbyJoinFailed?.Invoke(result);
        }

        private void TryCheckLaunchCommandLineInvite()
        {
            string[] args = Environment.GetCommandLineArgs();
            if (args == null || args.Length < 2)
                return;

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "+connect_lobby", StringComparison.OrdinalIgnoreCase) &&
                    ulong.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong lobbyId) &&
                    lobbyId != 0UL)
                {
                    _ = HandleGameLobbyJoinRequestedAsync(lobbyId, 0UL);
                    return;
                }
            }
        }

        private CancellationTokenSource CreateLinkedCts(CancellationToken callerToken)
        {
            if (_lifetimeCts == null || _lifetimeCts.IsCancellationRequested)
                _lifetimeCts = new CancellationTokenSource();

            return callerToken.CanBeCanceled
                ? CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token, callerToken)
                : CancellationTokenSource.CreateLinkedTokenSource(_lifetimeCts.Token);
        }

        private async Task<T> AwaitWithTimeoutAsync<T>(Task<T> task, CancellationToken token)
        {
            int timeoutMs = Mathf.Clamp(Mathf.RoundToInt(_lobbyOperationTimeoutSeconds * 1000f), 500, 60000);
            Task delayTask = Task.Delay(timeoutMs, token);
            Task completed = await Task.WhenAny(task, delayTask);
            if (completed != task)
            {
                token.ThrowIfCancellationRequested();
                throw new TimeoutException("Steam lobby operation timed out.");
            }

            return await task;
        }

#if LS_HAS_FACEPUNCH_STEAMWORKS
        private Task<T> AwaitTaskWithTimeoutAsync<T>(Task<T> task, CancellationToken token)
        {
            return AwaitWithTimeoutAsync(task, token);
        }
#endif

        private void RegisterSteamCallbacks()
        {
            if (_callbacksRegistered)
                return;

#if LS_HAS_STEAMWORKS_NET
            if (_transportBridge == null || !_transportBridge.IsSteamSdkCompiled)
                return;

            _gameLobbyJoinRequestedCb = Callback<GameLobbyJoinRequested_t>.Create(OnSteamworksNetLobbyJoinRequested);
            _gameRichPresenceJoinRequestedCb = Callback<GameRichPresenceJoinRequested_t>.Create(OnSteamworksNetRichPresenceJoinRequested);
            _lobbyDataUpdateCb = Callback<LobbyDataUpdate_t>.Create(OnSteamworksNetLobbyDataUpdated);
            _lobbyCreatedCallResult = CallResult<LobbyCreated_t>.Create(OnSteamworksNetLobbyCreated);
            _lobbyMatchListCallResult = CallResult<LobbyMatchList_t>.Create(OnSteamworksNetLobbyMatchList);
            _lobbyEnterCallResult = CallResult<LobbyEnter_t>.Create(OnSteamworksNetLobbyEnter);
            _callbacksRegistered = true;
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            SteamFriends.OnGameLobbyJoinRequested += OnFacepunchGameLobbyJoinRequested;
            SteamFriends.OnGameRichPresenceJoinRequested += OnFacepunchRichPresenceJoinRequested;
            _callbacksRegistered = true;
#endif
        }

        private void UnregisterSteamCallbacks()
        {
            if (!_callbacksRegistered)
                return;

#if LS_HAS_STEAMWORKS_NET
            _pendingCreateTcs?.TrySetCanceled();
            _pendingMatchListTcs?.TrySetCanceled();
            _pendingEnterTcs?.TrySetCanceled();
            _pendingMetadataLobbyIdTcs?.TrySetCanceled();
            _pendingCreateTcs = null;
            _pendingMatchListTcs = null;
            _pendingEnterTcs = null;
            _pendingMetadataLobbyIdTcs = null;
            _awaitingMetadataLobbyId = 0UL;

            _gameLobbyJoinRequestedCb?.Dispose();
            _gameRichPresenceJoinRequestedCb?.Dispose();
            _lobbyDataUpdateCb?.Dispose();
            _lobbyCreatedCallResult?.Dispose();
            _lobbyMatchListCallResult?.Dispose();
            _lobbyEnterCallResult?.Dispose();

            _gameLobbyJoinRequestedCb = null;
            _gameRichPresenceJoinRequestedCb = null;
            _lobbyDataUpdateCb = null;
            _lobbyCreatedCallResult = null;
            _lobbyMatchListCallResult = null;
            _lobbyEnterCallResult = null;
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            SteamFriends.OnGameLobbyJoinRequested -= OnFacepunchGameLobbyJoinRequested;
            SteamFriends.OnGameRichPresenceJoinRequested -= OnFacepunchRichPresenceJoinRequested;
#endif

            _callbacksRegistered = false;
        }

#if LS_HAS_STEAMWORKS_NET
        private static ELobbyType ToSteamworksNetLobbyType(CoopLobbyVisibility visibility)
        {
            switch (visibility)
            {
                case CoopLobbyVisibility.Public:
                    return ELobbyType.k_ELobbyTypePublic;
                case CoopLobbyVisibility.Private:
                    return ELobbyType.k_ELobbyTypePrivate;
                default:
                    return ELobbyType.k_ELobbyTypeFriendsOnly;
            }
        }

        private void WriteSteamworksNetLobbyMetadata(
            CSteamID lobbySteamId,
            string roomCode,
            CoopLobbyVisibility visibility,
            int maxPlayers,
            ulong hostSteamId)
        {
            SteamMatchmaking.SetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.RoomCode, roomCode);
            SteamMatchmaking.SetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.BalanceChecksum, _localBalanceChecksum);
            SteamMatchmaking.SetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.MapId, _activeMapId);
            SteamMatchmaking.SetLobbyData(
                lobbySteamId,
                CoopLobbyMetadataKeys.ProtocolVersion,
                _protocolVersion.ToString(CultureInfo.InvariantCulture));
            SteamMatchmaking.SetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.BuildTag, _protocolBuildTag);
            SteamMatchmaking.SetLobbyData(
                lobbySteamId,
                CoopLobbyMetadataKeys.Visibility,
                ((byte)visibility).ToString(CultureInfo.InvariantCulture));
            SteamMatchmaking.SetLobbyData(
                lobbySteamId,
                CoopLobbyMetadataKeys.HostSteamId,
                hostSteamId.ToString(CultureInfo.InvariantCulture));
            SteamMatchmaking.SetLobbyData(
                lobbySteamId,
                CoopLobbyMetadataKeys.MaxPlayers,
                maxPlayers.ToString(CultureInfo.InvariantCulture));
        }

        private async Task<bool> EnterAndValidateSteamworksNetLobbyAsync(CSteamID targetLobby, CancellationToken token)
        {
            _pendingEnterTcs = new TaskCompletionSource<LobbyEnter_t>();
            try
            {
                SteamAPICall_t joinHandle = SteamMatchmaking.JoinLobby(targetLobby);
                _lobbyEnterCallResult.Set(joinHandle);

                LobbyEnter_t enter = await AwaitWithTimeoutAsync(_pendingEnterTcs.Task, token);
                if (enter.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                {
                    CoopLobbyJoinFailureReason reason = enter.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseFull
                        ? CoopLobbyJoinFailureReason.LobbyFull
                        : CoopLobbyJoinFailureReason.LobbyNotFound;
                    _joinGuard.FailOperation();
                    RecordFailure(reason, "UI.LOBBY.ERR_ENTER_DENIED", "ChatRoomEnterResponse:" + enter.m_EChatRoomEnterResponse.ToString(CultureInfo.InvariantCulture));
                    return false;
                }

                await EnsureSteamworksNetMetadataLoadedAsync(targetLobby, token);

                CoopLobbyMetadata remoteMetadata = ReadSteamworksNetLobbyMetadata(targetLobby);
                CoopLobbyValidationResult validation = ValidateRemoteLobbyMetadata(in remoteMetadata);
                if (!validation.IsValid)
                {
                    SteamMatchmaking.LeaveLobby(targetLobby);
                    _joinGuard.FailOperation();
                    LastValidationResult = validation;
                    LastErrorMessage = CoopLobbyMetadataValidator.FormatLocalizedFallbackMessage(in validation);
                    Debug.LogWarning("[SteamLobbyManager] Metadata parity rejected: " + LastErrorMessage);
                    LobbyJoinFailed?.Invoke(validation);
                    return false;
                }

                if (!TryStartClientTransport(remoteMetadata.HostSteamId))
                {
                    SteamMatchmaking.LeaveLobby(targetLobby);
                    _joinGuard.FailOperation();
                    RecordFailure(
                        CoopLobbyJoinFailureReason.TransportStartFailed,
                        "UI.LOBBY.ERR_TRANSPORT_START",
                        _networkBootstrap != null ? _networkBootstrap.LastDisconnectReason : "ClientTransportStartFailed");
                    return false;
                }

                CompleteLobbyEntry(remoteMetadata, isHostCreate: false);
                UpdateRichPresence(remoteMetadata.MapId, remoteMetadata.LobbyId);
                return true;
            }
            finally
            {
                _pendingEnterTcs = null;
            }
        }

        private async Task EnsureSteamworksNetMetadataLoadedAsync(CSteamID targetLobby, CancellationToken token)
        {
            string existingChecksum = SteamMatchmaking.GetLobbyData(targetLobby, CoopLobbyMetadataKeys.BalanceChecksum);
            if (!string.IsNullOrEmpty(existingChecksum))
                return;

            _awaitingMetadataLobbyId = targetLobby.m_SteamID;
            _pendingMetadataLobbyIdTcs = new TaskCompletionSource<ulong>();
            try
            {
                if (SteamMatchmaking.RequestLobbyData(targetLobby))
                    await AwaitWithTimeoutAsync(_pendingMetadataLobbyIdTcs.Task, token);
            }
            finally
            {
                _awaitingMetadataLobbyId = 0UL;
                _pendingMetadataLobbyIdTcs = null;
            }
        }

        private static CoopLobbyMetadata ReadSteamworksNetLobbyMetadata(CSteamID lobbySteamId)
        {
            string roomCode = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.RoomCode);
            string checksum = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.BalanceChecksum);
            string mapId = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.MapId);
            string protoStr = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.ProtocolVersion);
            string buildTag = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.BuildTag);
            string visStr = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.Visibility);
            string hostStr = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.HostSteamId);
            string maxStr = SteamMatchmaking.GetLobbyData(lobbySteamId, CoopLobbyMetadataKeys.MaxPlayers);

            ushort.TryParse(protoStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort protoVer);
            byte.TryParse(visStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte visRaw);
            ulong.TryParse(hostStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong hostId);
            int.TryParse(maxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxPlayers);

            if (hostId == 0UL)
                hostId = SteamMatchmaking.GetLobbyOwner(lobbySteamId).m_SteamID;
            if (maxPlayers <= 0)
                maxPlayers = SteamMatchmaking.GetLobbyMemberLimit(lobbySteamId);

            CoopLobbyVisibility visibility = visRaw <= (byte)CoopLobbyVisibility.Private
                ? (CoopLobbyVisibility)visRaw
                : CoopLobbyVisibility.FriendsOnly;

            return new CoopLobbyMetadata(
                lobbySteamId.m_SteamID,
                hostId,
                roomCode,
                checksum,
                mapId,
                protoVer,
                buildTag,
                visibility,
                maxPlayers);
        }

        private static void UpdateRichPresence(string mapId, ulong lobbyId)
        {
            string safeMap = string.IsNullOrWhiteSpace(mapId) ? CoopSessionResilienceConstants.DefaultMapId : mapId.Trim();
            SteamFriends.SetRichPresence(
                CoopLobbyMetadataKeys.RichPresenceConnectKey,
                CoopLobbyMetadataKeys.RichPresenceConnectPrefix + lobbyId.ToString(CultureInfo.InvariantCulture));
            SteamFriends.SetRichPresence(CoopLobbyMetadataKeys.RichPresenceStatusKey, "In Co-op Lobby: " + safeMap);
        }

        private void OnSteamworksNetLobbyCreated(LobbyCreated_t callback, bool ioFailure)
        {
            if (ioFailure)
                _pendingCreateTcs?.TrySetException(new InvalidOperationException("Steam LobbyCreated IO failure."));
            else
                _pendingCreateTcs?.TrySetResult(callback);
        }

        private void OnSteamworksNetLobbyMatchList(LobbyMatchList_t callback, bool ioFailure)
        {
            if (ioFailure)
                _pendingMatchListTcs?.TrySetException(new InvalidOperationException("Steam LobbyMatchList IO failure."));
            else
                _pendingMatchListTcs?.TrySetResult(callback);
        }

        private void OnSteamworksNetLobbyEnter(LobbyEnter_t callback, bool ioFailure)
        {
            if (ioFailure)
                _pendingEnterTcs?.TrySetException(new InvalidOperationException("Steam LobbyEnter IO failure."));
            else
                _pendingEnterTcs?.TrySetResult(callback);
        }

        private void OnSteamworksNetLobbyDataUpdated(LobbyDataUpdate_t callback)
        {
            if (_awaitingMetadataLobbyId != 0UL && callback.m_ulSteamIDLobby == _awaitingMetadataLobbyId)
            {
                if (callback.m_bSuccess != 0)
                    _pendingMetadataLobbyIdTcs?.TrySetResult(callback.m_ulSteamIDLobby);
                else
                    _pendingMetadataLobbyIdTcs?.TrySetException(new InvalidOperationException("Steam LobbyDataUpdate failed."));
            }
        }

        private void OnSteamworksNetLobbyJoinRequested(GameLobbyJoinRequested_t callback)
        {
            _ = HandleGameLobbyJoinRequestedAsync(callback.m_steamIDLobby.m_SteamID, callback.m_steamIDFriend.m_SteamID);
        }

        private void OnSteamworksNetRichPresenceJoinRequested(GameRichPresenceJoinRequested_t callback)
        {
            _ = HandleRichPresenceJoinRequestedAsync(callback.m_rgchConnect, callback.m_steamIDFriend.m_SteamID);
        }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
        private static void ApplyFacepunchLobbyVisibility(Lobby lobby, CoopLobbyVisibility visibility)
        {
            switch (visibility)
            {
                case CoopLobbyVisibility.Public:
                    lobby.SetPublic();
                    break;
                case CoopLobbyVisibility.Private:
                    lobby.SetPrivate();
                    break;
                default:
                    lobby.SetFriendsOnly();
                    break;
            }
        }

        private void WriteFacepunchLobbyMetadata(
            Lobby lobby,
            string roomCode,
            CoopLobbyVisibility visibility,
            int maxPlayers,
            ulong hostSteamId)
        {
            lobby.SetData(CoopLobbyMetadataKeys.RoomCode, roomCode);
            lobby.SetData(CoopLobbyMetadataKeys.BalanceChecksum, _localBalanceChecksum);
            lobby.SetData(CoopLobbyMetadataKeys.MapId, _activeMapId);
            lobby.SetData(
                CoopLobbyMetadataKeys.ProtocolVersion,
                _protocolVersion.ToString(CultureInfo.InvariantCulture));
            lobby.SetData(CoopLobbyMetadataKeys.BuildTag, _protocolBuildTag);
            lobby.SetData(
                CoopLobbyMetadataKeys.Visibility,
                ((byte)visibility).ToString(CultureInfo.InvariantCulture));
            lobby.SetData(
                CoopLobbyMetadataKeys.HostSteamId,
                hostSteamId.ToString(CultureInfo.InvariantCulture));
            lobby.SetData(
                CoopLobbyMetadataKeys.MaxPlayers,
                maxPlayers.ToString(CultureInfo.InvariantCulture));
        }

        private async Task<bool> EnterAndValidateFacepunchLobbyAsync(ulong targetLobbyId, CancellationToken token)
        {
            Lobby? joinedNullable = await AwaitTaskWithTimeoutAsync(
                SteamMatchmaking.JoinLobbyAsync(new SteamId { Value = targetLobbyId }),
                token);

            if (!joinedNullable.HasValue || joinedNullable.Value.Id.Value == 0UL)
            {
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.LobbyNotFound,
                    "UI.LOBBY.ERR_LOBBY_NOT_FOUND",
                    "FacepunchJoinLobbyFailed");
                return false;
            }

            Lobby lobby = joinedNullable.Value;
            await lobby.RefreshAsync();

            CoopLobbyMetadata remoteMetadata = ReadFacepunchLobbyMetadata(lobby);
            CoopLobbyValidationResult validation = ValidateRemoteLobbyMetadata(in remoteMetadata);
            if (!validation.IsValid)
            {
                lobby.Leave();
                _joinGuard.FailOperation();
                LastValidationResult = validation;
                LastErrorMessage = CoopLobbyMetadataValidator.FormatLocalizedFallbackMessage(in validation);
                Debug.LogWarning("[SteamLobbyManager] Metadata parity rejected: " + LastErrorMessage);
                LobbyJoinFailed?.Invoke(validation);
                return false;
            }

            if (!TryStartClientTransport(remoteMetadata.HostSteamId))
            {
                lobby.Leave();
                _joinGuard.FailOperation();
                RecordFailure(
                    CoopLobbyJoinFailureReason.TransportStartFailed,
                    "UI.LOBBY.ERR_TRANSPORT_START",
                    _networkBootstrap != null ? _networkBootstrap.LastDisconnectReason : "ClientTransportStartFailed");
                return false;
            }

            CompleteLobbyEntry(remoteMetadata, isHostCreate: false);
            UpdateRichPresence(remoteMetadata.MapId, remoteMetadata.LobbyId);
            return true;
        }

        private static CoopLobbyMetadata ReadFacepunchLobbyMetadata(Lobby lobby)
        {
            string roomCode = lobby.GetData(CoopLobbyMetadataKeys.RoomCode);
            string checksum = lobby.GetData(CoopLobbyMetadataKeys.BalanceChecksum);
            string mapId = lobby.GetData(CoopLobbyMetadataKeys.MapId);
            string protoStr = lobby.GetData(CoopLobbyMetadataKeys.ProtocolVersion);
            string buildTag = lobby.GetData(CoopLobbyMetadataKeys.BuildTag);
            string visStr = lobby.GetData(CoopLobbyMetadataKeys.Visibility);
            string hostStr = lobby.GetData(CoopLobbyMetadataKeys.HostSteamId);
            string maxStr = lobby.GetData(CoopLobbyMetadataKeys.MaxPlayers);

            ushort.TryParse(protoStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort protoVer);
            byte.TryParse(visStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte visRaw);
            ulong.TryParse(hostStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong hostId);
            int.TryParse(maxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int maxPlayers);

            if (hostId == 0UL)
                hostId = lobby.Owner.Id.Value;
            if (maxPlayers <= 0)
                maxPlayers = lobby.MaxMembers;

            CoopLobbyVisibility visibility = visRaw <= (byte)CoopLobbyVisibility.Private
                ? (CoopLobbyVisibility)visRaw
                : CoopLobbyVisibility.FriendsOnly;

            return new CoopLobbyMetadata(
                lobby.Id.Value,
                hostId,
                roomCode,
                checksum,
                mapId,
                protoVer,
                buildTag,
                visibility,
                maxPlayers);
        }

        private static void UpdateRichPresence(string mapId, ulong lobbyId)
        {
            string safeMap = string.IsNullOrWhiteSpace(mapId) ? CoopSessionResilienceConstants.DefaultMapId : mapId.Trim();
            SteamFriends.SetRichPresence(
                CoopLobbyMetadataKeys.RichPresenceConnectKey,
                CoopLobbyMetadataKeys.RichPresenceConnectPrefix + lobbyId.ToString(CultureInfo.InvariantCulture));
            SteamFriends.SetRichPresence(CoopLobbyMetadataKeys.RichPresenceStatusKey, "In Co-op Lobby: " + safeMap);
        }

        private void OnFacepunchGameLobbyJoinRequested(Lobby lobby, SteamId inviter)
        {
            _ = HandleGameLobbyJoinRequestedAsync(lobby.Id.Value, inviter.Value);
        }

        private void OnFacepunchRichPresenceJoinRequested(Friend friend, string connectString)
        {
            _ = HandleRichPresenceJoinRequestedAsync(connectString, friend.Id.Value);
        }
#endif

        private void OnDisable()
        {
            if (_lifetimeCts != null && !_lifetimeCts.IsCancellationRequested)
                _lifetimeCts.Cancel();

            LeaveLobbyInternal(shutdownBootstrap: false);
            UnregisterSteamCallbacks();
        }

        private void OnApplicationQuit()
        {
            LeaveLobbyInternal(shutdownBootstrap: false);
            UnregisterSteamCallbacks();
        }

        private void OnDestroy()
        {
            if (_lifetimeCts != null)
            {
                if (!_lifetimeCts.IsCancellationRequested)
                    _lifetimeCts.Cancel();
                _lifetimeCts.Dispose();
                _lifetimeCts = null;
            }

            LeaveLobbyInternal(shutdownBootstrap: false);
            UnregisterSteamCallbacks();

            LobbyCreated = null;
            LobbyJoined = null;
            LobbyJoinFailed = null;
            LobbyLeft = null;
            InviteJoinRequested = null;
        }
    }
}
