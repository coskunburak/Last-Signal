using System;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopNetworkSessionState : byte
    {
        Idle = 0,
        SoloLoopback = 1,
        HostRunning = 2,
        ClientConnecting = 3,
        ClientConnected = 4,
        ShuttingDown = 5
    }

    /// <summary>
    /// S019 NGO 2.x NetworkManager & UnityTransport Bootstrapper.
    /// Manages Solo zero-socket loopback, Host startup with ConnectionApproval (1-4P), and Client join lifecycle.
    /// </summary>
    public sealed class CoopNetworkBootstrap : MonoBehaviour
    {
        public static CoopNetworkBootstrap Instance { get; private set; }

        [Header("Session & Protocol Settings (S019 / D-002)")]
        [SerializeField] private ushort _defaultPort = 7777;
        [SerializeField] private string _listenAddress = "0.0.0.0";
        [SerializeField, Range(1, 4)] private int _maxPlayers = 4;
        [SerializeField] private ushort _protocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion;
        [SerializeField] private string _protocolBuildTag = CoopConnectionApprovalCodec.DefaultBuildTag;
        [SerializeField] private uint _tickRate = 30u;
        [SerializeField] private float _heartbeatIntervalSeconds = 1.0f;
        [SerializeField] private float _heartbeatTimeoutSeconds = 10.0f;
        [SerializeField] private bool _enableSceneManagement = true;
        [SerializeField] private bool _autoStartOnAwake;
        [SerializeField] private bool _registerAsSingleton = true;
        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        [Header("Bucket C Network Condition Simulator (Optional)")]
        [SerializeField] private bool _enableNetworkSimulator;
        [SerializeField, Range(0f, 500f)] private float _simRttMs = 130f;
        [SerializeField, Range(0f, 100f)] private float _simJitterMs = 12f;
        [SerializeField, Range(0f, 0.25f)] private float _simPacketLossRate = 0.02f;
        [SerializeField] private int _simSeed = 2026;

        [Header("Steamworks P2P Bridge (S036)")]
        [SerializeField] private SteamP2PTransportBridge _steamTransportBridge;

#if LS_HAS_NGO
        [Header("Unity NGO 2.x References (LS_HAS_NGO)")]
        [SerializeField] private NetworkManager _networkManager;
        [SerializeField] private UnityTransport _unityTransport;
        [SerializeField] private NetworkPrefabsList _networkPrefabsList;
        [SerializeField] private GameObject _playerPrefab;
#endif

        private CoopConnectionApprovalEvaluator _approvalEvaluator;
        private string _expectedBalanceChecksum = string.Empty;
        private Func<int> _waveProvider;
        private bool _callbacksRegistered;
        private bool _initialized;

        private ushort? _clientProtocolVersionOverride;
        private string _clientBuildTagOverride;
        private string _clientChecksumOverride;
        private string _clientPlayerNameOverride;

        public static bool IsNgoCompiled
        {
            get
            {
#if LS_HAS_NGO
                return true;
#else
                return false;
#endif
            }
        }

        public bool HasNgoSupport => IsNgoCompiled;
        public SteamP2PTransportBridge SteamTransportBridge => _steamTransportBridge;
        public bool IsUsingSteamP2P { get; private set; }
        public bool IsOfflineSoloFallbackActive { get; private set; }
        public string OfflineFallbackReason { get; private set; } = string.Empty;
        public CoopNetworkSessionState SessionState { get; private set; } = CoopNetworkSessionState.Idle;
        public ICoopNetworkTransport ActiveTransport { get; private set; }
        public int MaxPlayers => Mathf.Clamp(_maxPlayers, 1, 4);
        public ushort DefaultPort => _defaultPort;
        public string ExpectedBalanceChecksum => _expectedBalanceChecksum;
        public string LastDisconnectReason { get; private set; } = string.Empty;
        public bool WasUnexpectedHostDrop { get; private set; }
        public CoopPolygonThemeCatalog ThemeCatalog => _themeCatalog;
        public CoopNetworkSimulationProfile NetworkSimulationProfile => new CoopNetworkSimulationProfile(
            _enableNetworkSimulator,
            _simRttMs,
            _simJitterMs,
            _simPacketLossRate,
            _simSeed);

#if LS_HAS_NGO
        public NetworkManager NetworkManager => _networkManager;
        public UnityTransport UnityTransport => _unityTransport;
        public NetworkPrefabsList NetworkPrefabsList => _networkPrefabsList;
        public GameObject PlayerPrefab => _playerPrefab;
#endif

        public int ConnectedClientCount
        {
            get
            {
                if (SessionState == CoopNetworkSessionState.SoloLoopback)
                    return 1;
                if (SessionState == CoopNetworkSessionState.HostRunning && _approvalEvaluator != null)
                    return _approvalEvaluator.ActivePlayerCount;
                if (SessionState == CoopNetworkSessionState.ClientConnected)
                    return 1;
                return 0;
            }
        }

        public event Action<CoopNetworkSessionState> SessionStateChanged;
        public event Action<ulong, int> ClientApprovedAndAssignedSlot;
        public event Action<ulong, string> ClientRejected;
        public event Action<ulong> ClientDisconnected;
        public event Action<string> OfflineSoloFallbackActivated;
#if !LS_HAS_NGO
#pragma warning disable CS0067
#endif
        public event Action<CoopTransportPeerEvent> PeerDisconnectDetailed;
        public event Action<string> HostDroppedLocally;
#if !LS_HAS_NGO
#pragma warning restore CS0067
#endif

        private void Awake()
        {
            EnsureInitialized();
            if (_registerAsSingleton && (Instance == null || Instance.SessionState == CoopNetworkSessionState.Idle))
                Instance = this;

            if (_autoStartOnAwake && SessionState == CoopNetworkSessionState.Idle)
                StartSoloLoopback();
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            _expectedBalanceChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;
            _approvalEvaluator = new CoopConnectionApprovalEvaluator(
                _expectedBalanceChecksum,
                _protocolVersion,
                _protocolBuildTag,
                MaxPlayers);

            if (_steamTransportBridge == null)
                _steamTransportBridge = GetComponent<SteamP2PTransportBridge>();

#if LS_HAS_NGO
            if (_networkManager == null)
                _networkManager = GetComponent<NetworkManager>();
            if (_unityTransport == null)
                _unityTransport = GetComponent<UnityTransport>();
#endif
        }

#if LS_HAS_NGO
        public void ConfigureAuthoringReferences(
            CoopPolygonThemeCatalog themeCatalog,
            NetworkManager networkManager,
            UnityTransport unityTransport,
            NetworkPrefabsList networkPrefabsList,
            GameObject playerPrefab,
            bool autoStartOnAwake = false,
            bool registerAsSingleton = true)
        {
            _themeCatalog = themeCatalog;
            _networkManager = networkManager;
            _unityTransport = unityTransport;
            _networkPrefabsList = networkPrefabsList;
            _playerPrefab = playerPrefab;
            _autoStartOnAwake = autoStartOnAwake;
            _registerAsSingleton = registerAsSingleton;
        }

        public void ConfigureForIsolatedTest(
            NetworkManager networkManager,
            UnityTransport unityTransport,
            NetworkPrefabsList networkPrefabsList,
            GameObject playerPrefab,
            CoopPolygonThemeCatalog themeCatalog = null,
            bool enableSceneManagement = false,
            bool registerAsSingleton = false)
        {
            _registerAsSingleton = registerAsSingleton;
            _autoStartOnAwake = false;
            _enableSceneManagement = enableSceneManagement;
            _networkManager = networkManager;
            _unityTransport = unityTransport;
            _networkPrefabsList = networkPrefabsList;
            _playerPrefab = playerPrefab;
            if (themeCatalog != null)
                _themeCatalog = themeCatalog;

            _initialized = false;
            EnsureInitialized();
        }
#endif

        public void SetCurrentWaveProvider(Func<int> waveProvider)
        {
            _waveProvider = waveProvider;
        }

        public void ConfigureHeartbeatSettings(float intervalSeconds, float timeoutSeconds)
        {
            _heartbeatIntervalSeconds = float.IsNaN(intervalSeconds) || intervalSeconds < 0.05f
                ? 0.05f
                : intervalSeconds;
            _heartbeatTimeoutSeconds = float.IsNaN(timeoutSeconds) || timeoutSeconds < 0.25f
                ? 0.25f
                : timeoutSeconds;

#if LS_HAS_NGO
            if (ActiveTransport is NgoTransportAdapter ngoAdapter)
                ngoAdapter.ConfigureHeartbeat(_heartbeatIntervalSeconds, _heartbeatTimeoutSeconds);
#endif
        }

        public void ConfigureNetworkSimulation(in CoopNetworkSimulationProfile profile)
        {
            _enableNetworkSimulator = profile.Enabled;
            _simRttMs = profile.RttMs;
            _simJitterMs = profile.JitterMs;
            _simPacketLossRate = profile.PacketLossRate;
            _simSeed = profile.Seed;

#if LS_HAS_NGO
            if (ActiveTransport is NgoTransportAdapter ngoAdapter)
                ngoAdapter.ConfigureNetworkSimulation(in profile);
#endif
        }

        public void SetClientHandshakeOverrides(
            ushort? protocolVersionOverride,
            string buildTagOverride,
            string checksumOverride,
            string playerNameOverride)
        {
            _clientProtocolVersionOverride = protocolVersionOverride;
            _clientBuildTagOverride = buildTagOverride;
            _clientChecksumOverride = checksumOverride;
            _clientPlayerNameOverride = playerNameOverride;
        }

        public bool TryGetAssignedSlot(ulong clientId, out int slot)
        {
            EnsureInitialized();
            return _approvalEvaluator.TryGetSlot(clientId, out slot);
        }

        public void ConfigureSteamTransportBridge(SteamP2PTransportBridge steamTransportBridge)
        {
            _steamTransportBridge = steamTransportBridge;
        }

        public bool StartSoloLoopback()
        {
            EnsureInitialized();
            if (SessionState == CoopNetworkSessionState.SoloLoopback)
                return true;

            if (SessionState != CoopNetworkSessionState.Idle)
                ShutdownSession();

            IsUsingSteamP2P = false;
            LastDisconnectReason = string.Empty;
            WasUnexpectedHostDrop = false;
            var loopback = new LocalLoopbackTransportAdapter(
                rttMs: 0f,
                jitterMs: 0f,
                packetLossRate: 0f,
                simulatedConnectedPlayers: 1);
            loopback.StartHost();
            ActiveTransport = loopback;
            if (_registerAsSingleton)
                Instance = this;
            SetSessionState(CoopNetworkSessionState.SoloLoopback);
            return true;
        }

        /// <summary>
        /// Starts 1P Solo mode and cleanly falls back to <see cref="LocalLoopbackTransportAdapter"/>
        /// when the Steam client is offline or Steamworks SDK is unavailable (S036 WP-05).
        /// </summary>
        public bool StartSoloOrSteamFallback()
        {
            EnsureInitialized();
            bool steamReady = _steamTransportBridge != null && _steamTransportBridge.TryInitializeSteam();
            if (!steamReady)
            {
                string reason = _steamTransportBridge != null && !string.IsNullOrEmpty(_steamTransportBridge.LastError)
                    ? _steamTransportBridge.LastError
                    : "SteamClientUnavailable";
                return ActivateOfflineSoloFallback(reason);
            }

            IsOfflineSoloFallbackActive = false;
            OfflineFallbackReason = string.Empty;
            return StartSoloLoopback();
        }

        /// <summary>
        /// Starts a Host session over Steam Networking Sockets P2P relay, or cleanly falls back to
        /// 1P Solo <see cref="LocalLoopbackTransportAdapter"/> when <paramref name="fallbackToSoloOnFailure"/> is true.
        /// </summary>
        public bool StartSteamP2PHost(ulong hostSteamId = 0UL, bool fallbackToSoloOnFailure = true)
        {
            EnsureInitialized();
            if (SessionState == CoopNetworkSessionState.HostRunning ||
                SessionState == CoopNetworkSessionState.ClientConnecting ||
                SessionState == CoopNetworkSessionState.ClientConnected)
            {
                return false;
            }

            if (_steamTransportBridge == null)
            {
                string reason = "MissingSteamTransportBridge";
                return fallbackToSoloOnFailure
                    ? ActivateOfflineSoloFallback(reason)
                    : FailSteamStart(reason);
            }

            if (!_steamTransportBridge.TryInitializeSteam() || !_steamTransportBridge.ConfigureForHost(hostSteamId))
            {
                string reason = string.IsNullOrEmpty(_steamTransportBridge.LastError)
                    ? "SteamUnavailable"
                    : _steamTransportBridge.LastError;
                return fallbackToSoloOnFailure
                    ? ActivateOfflineSoloFallback(reason)
                    : FailSteamStart(reason);
            }

#if !LS_HAS_NGO
            return fallbackToSoloOnFailure
                ? ActivateOfflineSoloFallback("NgoNotInstalled")
                : FailSteamStart("NgoNotInstalled");
#else
            if (SessionState == CoopNetworkSessionState.SoloLoopback)
                ShutdownSession();

            if (_networkManager == null)
                _networkManager = GetComponent<NetworkManager>();

            NetworkTransport steamTransport = _steamTransportBridge.ActiveSteamNgoTransport;
            if (_networkManager == null || _networkManager.NetworkConfig == null || steamTransport == null)
            {
                string reason = _networkManager == null || _networkManager.NetworkConfig == null
                    ? "MissingNetworkManager"
                    : "MissingSteamNgoTransport";
                _steamTransportBridge.ResetTransportState();
                return fallbackToSoloOnFailure
                    ? ActivateOfflineSoloFallback(reason)
                    : FailSteamStart(reason);
            }

            if (_networkManager.IsListening)
                return false;

            _approvalEvaluator.Reset();
            LastDisconnectReason = string.Empty;
            WasUnexpectedHostDrop = false;
            IsOfflineSoloFallbackActive = false;
            OfflineFallbackReason = string.Empty;

            ConfigureNetworkConfig(steamTransport);

            var hostPayload = new CoopConnectionApprovalPayload(
                _protocolVersion,
                _protocolBuildTag,
                _expectedBalanceChecksum,
                "Host");
            _networkManager.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(hostPayload);

            RegisterNgoCallbacks();
            bool started = _networkManager.StartHost();
            if (!started)
            {
                UnregisterNgoCallbacks();
                _approvalEvaluator.Reset();
                _steamTransportBridge.ResetTransportState();
                return fallbackToSoloOnFailure
                    ? ActivateOfflineSoloFallback("SteamHostStartFailed")
                    : FailSteamStart("SteamHostStartFailed");
            }

            var adapter = new NgoTransportAdapter(
                _networkManager,
                _approvalEvaluator,
                ResolveCurrentWave,
                _heartbeatIntervalSeconds,
                _heartbeatTimeoutSeconds,
                bindApprovalCallbackWhenUnset: false);
            if (_enableNetworkSimulator)
            {
                CoopNetworkSimulationProfile profile = NetworkSimulationProfile;
                adapter.ConfigureNetworkSimulation(in profile);
            }
            adapter.PeerDisconnected += HandleAdapterPeerDisconnected;
            adapter.StartHost();
            ActiveTransport = adapter;
            IsUsingSteamP2P = true;
            _steamTransportBridge.MarkTransportConnected();
            if (_registerAsSingleton)
                Instance = this;
            SetSessionState(CoopNetworkSessionState.HostRunning);
            return true;
#endif
        }

        public bool StartSteamP2PClient(ulong hostSteamId)
        {
            EnsureInitialized();
            if (hostSteamId == 0UL)
                return FailSteamStart("InvalidHostSteamId");

            if (SessionState == CoopNetworkSessionState.HostRunning ||
                SessionState == CoopNetworkSessionState.ClientConnecting ||
                SessionState == CoopNetworkSessionState.ClientConnected)
            {
                return false;
            }

            if (_steamTransportBridge == null)
                return FailSteamStart("MissingSteamTransportBridge");

            if (!_steamTransportBridge.TryInitializeSteam() || !_steamTransportBridge.ConfigureForClient(hostSteamId))
            {
                string reason = string.IsNullOrEmpty(_steamTransportBridge.LastError)
                    ? "SteamClientConnectFailed"
                    : _steamTransportBridge.LastError;
                return FailSteamStart(reason);
            }

#if !LS_HAS_NGO
            return FailSteamStart("NgoNotInstalled");
#else
            if (SessionState == CoopNetworkSessionState.SoloLoopback)
                ShutdownSession();

            if (_networkManager == null)
                _networkManager = GetComponent<NetworkManager>();

            NetworkTransport steamTransport = _steamTransportBridge.ActiveSteamNgoTransport;
            if (_networkManager == null || _networkManager.NetworkConfig == null || steamTransport == null)
            {
                _steamTransportBridge.ResetTransportState();
                return FailSteamStart(_networkManager == null ? "MissingNetworkManager" : "MissingSteamNgoTransport");
            }

            if (_networkManager.IsListening)
                return false;

            _approvalEvaluator.Reset();
            LastDisconnectReason = string.Empty;
            WasUnexpectedHostDrop = false;
            IsOfflineSoloFallbackActive = false;
            OfflineFallbackReason = string.Empty;

            ConfigureNetworkConfig(steamTransport);

            var clientPayload = new CoopConnectionApprovalPayload(
                _clientProtocolVersionOverride ?? _protocolVersion,
                _clientBuildTagOverride ?? _protocolBuildTag,
                _clientChecksumOverride ?? _expectedBalanceChecksum,
                _clientPlayerNameOverride ?? "Client");
            _networkManager.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(clientPayload);

            RegisterNgoCallbacks();
            bool started = _networkManager.StartClient();
            if (!started)
            {
                UnregisterNgoCallbacks();
                _steamTransportBridge.ResetTransportState();
                return FailSteamStart("SteamClientStartFailed");
            }

            var adapter = new NgoTransportAdapter(
                _networkManager,
                null,
                null,
                _heartbeatIntervalSeconds,
                _heartbeatTimeoutSeconds,
                bindApprovalCallbackWhenUnset: false);
            if (_enableNetworkSimulator)
            {
                CoopNetworkSimulationProfile profile = NetworkSimulationProfile;
                adapter.ConfigureNetworkSimulation(in profile);
            }
            adapter.PeerDisconnected += HandleAdapterPeerDisconnected;
            adapter.StartClient(hostSteamId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ActiveTransport = adapter;
            IsUsingSteamP2P = true;
            if (_registerAsSingleton)
                Instance = this;
            SetSessionState(CoopNetworkSessionState.ClientConnecting);
            return true;
#endif
        }

        private bool ActivateOfflineSoloFallback(string reason)
        {
            IsOfflineSoloFallbackActive = true;
            OfflineFallbackReason = string.IsNullOrEmpty(reason) ? "SteamUnavailable" : reason;
            Debug.Log("[CoopNetworkBootstrap] Activating clean 1P Solo LocalLoopback fallback (" + OfflineFallbackReason + ").");
            bool started = StartSoloLoopback();
            OfflineSoloFallbackActivated?.Invoke(OfflineFallbackReason);
            return started;
        }

        private bool FailSteamStart(string reason)
        {
            LastDisconnectReason = string.IsNullOrEmpty(reason) ? "SteamStartFailed" : reason;
            return false;
        }

        public bool StartCoopHost() => StartCoopHost(_defaultPort);

        public bool StartCoopHost(ushort port)
        {
            EnsureInitialized();
            if (port == 0)
            {
                LastDisconnectReason = "InvalidPort";
                return false;
            }

            if (SessionState == CoopNetworkSessionState.HostRunning ||
                SessionState == CoopNetworkSessionState.ClientConnecting ||
                SessionState == CoopNetworkSessionState.ClientConnected)
            {
                return false;
            }

#if !LS_HAS_NGO
            LastDisconnectReason = "NgoNotInstalled";
            return false;
#else
            if (SessionState == CoopNetworkSessionState.SoloLoopback)
                ShutdownSession();

            if (!ValidateNgoComponents())
            {
                LastDisconnectReason = "MissingNgoComponents";
                return false;
            }

            if (_networkManager.IsListening)
                return false;

            _approvalEvaluator.Reset();
            IsUsingSteamP2P = false;
            IsOfflineSoloFallbackActive = false;
            OfflineFallbackReason = string.Empty;
            LastDisconnectReason = string.Empty;
            WasUnexpectedHostDrop = false;

            ConfigureNetworkConfig();
            string listenAddr = string.IsNullOrWhiteSpace(_listenAddress) ? "0.0.0.0" : _listenAddress.Trim();
            _unityTransport.SetConnectionData(true, "127.0.0.1", port, listenAddr);

            var hostPayload = new CoopConnectionApprovalPayload(
                _protocolVersion,
                _protocolBuildTag,
                _expectedBalanceChecksum,
                "Host");
            _networkManager.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(hostPayload);

            RegisterNgoCallbacks();
            bool started = _networkManager.StartHost();
            if (!started)
            {
                UnregisterNgoCallbacks();
                _approvalEvaluator.Reset();
                LastDisconnectReason = "HostStartFailed";
                return false;
            }

            var adapter = new NgoTransportAdapter(
                _networkManager,
                _approvalEvaluator,
                ResolveCurrentWave,
                _heartbeatIntervalSeconds,
                _heartbeatTimeoutSeconds,
                bindApprovalCallbackWhenUnset: false);
            if (_enableNetworkSimulator)
            {
                CoopNetworkSimulationProfile profile = NetworkSimulationProfile;
                adapter.ConfigureNetworkSimulation(in profile);
            }
            adapter.PeerDisconnected += HandleAdapterPeerDisconnected;
            adapter.StartHost();
            ActiveTransport = adapter;
            if (_registerAsSingleton)
                Instance = this;
            SetSessionState(CoopNetworkSessionState.HostRunning);
            return true;
#endif
        }

        public bool StartCoopClient(string addr, ushort port)
        {
            EnsureInitialized();
            if (string.IsNullOrWhiteSpace(addr) || port == 0)
            {
                LastDisconnectReason = "InvalidEndpoint";
                return false;
            }

            if (SessionState == CoopNetworkSessionState.HostRunning ||
                SessionState == CoopNetworkSessionState.ClientConnecting ||
                SessionState == CoopNetworkSessionState.ClientConnected)
            {
                return false;
            }

#if !LS_HAS_NGO
            LastDisconnectReason = "NgoNotInstalled";
            return false;
#else
            if (SessionState == CoopNetworkSessionState.SoloLoopback)
                ShutdownSession();

            if (!ValidateNgoComponents())
            {
                LastDisconnectReason = "MissingNgoComponents";
                return false;
            }

            if (_networkManager.IsListening)
                return false;

            _approvalEvaluator.Reset();
            IsUsingSteamP2P = false;
            IsOfflineSoloFallbackActive = false;
            OfflineFallbackReason = string.Empty;
            LastDisconnectReason = string.Empty;
            WasUnexpectedHostDrop = false;

            ConfigureNetworkConfig();
            string cleanAddr = addr.Trim();
            _unityTransport.SetConnectionData(true, cleanAddr, port);

            var clientPayload = new CoopConnectionApprovalPayload(
                _clientProtocolVersionOverride ?? _protocolVersion,
                _clientBuildTagOverride ?? _protocolBuildTag,
                _clientChecksumOverride ?? _expectedBalanceChecksum,
                _clientPlayerNameOverride ?? "Client");
            _networkManager.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(clientPayload);

            RegisterNgoCallbacks();
            bool started = _networkManager.StartClient();
            if (!started)
            {
                UnregisterNgoCallbacks();
                LastDisconnectReason = "ClientStartFailed";
                return false;
            }

            var adapter = new NgoTransportAdapter(
                _networkManager,
                null,
                null,
                _heartbeatIntervalSeconds,
                _heartbeatTimeoutSeconds,
                bindApprovalCallbackWhenUnset: false);
            if (_enableNetworkSimulator)
            {
                CoopNetworkSimulationProfile profile = NetworkSimulationProfile;
                adapter.ConfigureNetworkSimulation(in profile);
            }
            adapter.PeerDisconnected += HandleAdapterPeerDisconnected;
            adapter.StartClient(cleanAddr);
            ActiveTransport = adapter;
            if (_registerAsSingleton)
                Instance = this;
            SetSessionState(CoopNetworkSessionState.ClientConnecting);
            return true;
#endif
        }

        public bool ShutdownSession()
        {
#if LS_HAS_NGO
            bool ngoStillListening = _networkManager != null && _networkManager.IsListening && !_networkManager.ShutdownInProgress;
#else
            bool ngoStillListening = false;
#endif
            if (SessionState == CoopNetworkSessionState.Idle && ActiveTransport == null && !ngoStillListening)
                return false;

            SetSessionState(CoopNetworkSessionState.ShuttingDown);

#if LS_HAS_NGO
            UnregisterNgoCallbacks();
            if (ActiveTransport is NgoTransportAdapter ngoAdapter)
                ngoAdapter.PeerDisconnected -= HandleAdapterPeerDisconnected;
#endif

            if (ActiveTransport != null)
            {
                ActiveTransport.Disconnect();
                ActiveTransport = null;
            }
#if LS_HAS_NGO
            if (_networkManager != null && _networkManager.IsListening && !_networkManager.ShutdownInProgress)
            {
                _networkManager.Shutdown();
            }
#endif

            _approvalEvaluator?.Reset();
            ClearClientHandshakeOverrides();
            IsUsingSteamP2P = false;
            _steamTransportBridge?.ResetTransportState();
            SetSessionState(CoopNetworkSessionState.Idle);
            return true;
        }

        public void ClearClientHandshakeOverrides()
        {
            _clientProtocolVersionOverride = null;
            _clientBuildTagOverride = null;
            _clientChecksumOverride = null;
            _clientPlayerNameOverride = null;
        }

#if LS_HAS_NGO
        private bool ValidateNgoComponents()
        {
            if (_networkManager == null)
                _networkManager = GetComponent<NetworkManager>();
            if (_unityTransport == null)
                _unityTransport = GetComponent<UnityTransport>();

            if (_networkManager == null || _unityTransport == null)
            {
                Debug.LogError("[CoopNetworkBootstrap] Missing NetworkManager or UnityTransport component.");
                return false;
            }

            return _networkManager.NetworkConfig != null;
        }

        private void ConfigureNetworkConfig(NetworkTransport transportOverride = null)
        {
            NetworkConfig cfg = _networkManager.NetworkConfig;
            cfg.ProtocolVersion = _protocolVersion;
            cfg.NetworkTransport = transportOverride != null ? transportOverride : _unityTransport;
            cfg.TickRate = Math.Max(1u, _tickRate);
            cfg.ConnectionApproval = true;
            cfg.ForceSamePrefabs = true;
            cfg.EnableSceneManagement = _enableSceneManagement;

            if (_playerPrefab != null)
                cfg.PlayerPrefab = _playerPrefab;
            else if (_themeCatalog != null && _themeCatalog.NetworkPlayerPrefab != null)
                cfg.PlayerPrefab = _themeCatalog.NetworkPlayerPrefab;

            if (_networkPrefabsList != null)
            {
                if (!cfg.Prefabs.NetworkPrefabsLists.Contains(_networkPrefabsList))
                    cfg.Prefabs.NetworkPrefabsLists.Add(_networkPrefabsList);
            }
        }

        private void RegisterNgoCallbacks()
        {
            if (_callbacksRegistered || _networkManager == null)
                return;

            _networkManager.ConnectionApprovalCallback = HandleConnectionApproval;
            _networkManager.OnClientConnectedCallback += HandleClientConnected;
            _networkManager.OnClientDisconnectCallback += HandleClientDisconnected;
            _networkManager.OnTransportFailure += HandleTransportFailure;
            _callbacksRegistered = true;
        }

        private void UnregisterNgoCallbacks()
        {
            if (!_callbacksRegistered || _networkManager == null)
                return;

            if (_networkManager.ConnectionApprovalCallback == HandleConnectionApproval)
                _networkManager.ConnectionApprovalCallback = null;
            _networkManager.OnClientConnectedCallback -= HandleClientConnected;
            _networkManager.OnClientDisconnectCallback -= HandleClientDisconnected;
            _networkManager.OnTransportFailure -= HandleTransportFailure;
            _callbacksRegistered = false;
        }

        private void HandleConnectionApproval(
            NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            using (CoopProfilerMarkers.NetworkBootstrapHandshake.Auto())
            {
                bool isHostLocal = _networkManager != null && request.ClientNetworkId == NetworkManager.ServerClientId;
                int currentWave = ResolveCurrentWave();
                bool matchEnded = CoopZombieMatchController.Instance != null &&
                    (CoopZombieMatchController.Instance.Phase == MatchPhase.SquadWipe ||
                     CoopZombieMatchController.Instance.Phase == MatchPhase.VictoryExfil);
                bool accepting = (SessionState == CoopNetworkSessionState.HostRunning && !matchEnded) || isHostLocal;

                CoopConnectionApprovalDecision decision = _approvalEvaluator.Evaluate(
                    request.ClientNetworkId,
                    request.Payload,
                    currentWave,
                    isHostLocal,
                    accepting);

                response.Approved = decision.Approved;
                response.CreatePlayerObject = decision.Approved && _networkManager != null && _networkManager.NetworkConfig.PlayerPrefab != null;
                response.Reason = decision.ReasonText;
                response.Pending = false;

                if (decision.Approved)
                {
                    float offsetX = (decision.AssignedSlot - 2.5f) * 1.6f;
                    response.Position = new Vector3(offsetX, 0.05f, -4.0f);
                    response.Rotation = Quaternion.identity;
                    (ActiveTransport as NgoTransportAdapter)?.NotifyPeerApproved(request.ClientNetworkId, decision.AssignedSlot);
                    ClientApprovedAndAssignedSlot?.Invoke(request.ClientNetworkId, decision.AssignedSlot);
                }
                else
                {
                    LastDisconnectReason = decision.ReasonText;
                    (ActiveTransport as NgoTransportAdapter)?.NotifyPeerRejected(request.ClientNetworkId, decision.ReasonText);
                    ClientRejected?.Invoke(request.ClientNetworkId, decision.ReasonText);
                }
            }
        }

        private void HandleClientConnected(ulong clientId)
        {
            if (_networkManager == null)
                return;

            if (!_networkManager.IsServer && clientId == _networkManager.LocalClientId)
            {
                if (IsUsingSteamP2P)
                    _steamTransportBridge?.MarkTransportConnected();
                SetSessionState(CoopNetworkSessionState.ClientConnected);
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (_networkManager == null)
                return;

            if (_networkManager.IsServer)
            {
                int slot = 0;
                if (_approvalEvaluator != null)
                {
                    _approvalEvaluator.TryGetSlot(clientId, out slot);
                    _approvalEvaluator.ReleaseSlot(clientId);
                }
                string rawReason = _networkManager.DisconnectReason ?? string.Empty;
                CoopDisconnectReason reason = !string.IsNullOrEmpty(rawReason)
                    && rawReason.IndexOf("Heartbeat", StringComparison.OrdinalIgnoreCase) >= 0
                    ? CoopDisconnectReason.HeartbeatTimeout
                    : CoopDisconnectReason.GracefulDisconnect;
                (ActiveTransport as NgoTransportAdapter)?.NotifyPeerDisconnectedExternal(clientId, slot, reason, rawReason);
                ClientDisconnected?.Invoke(clientId);
                return;
            }

            if (clientId == _networkManager.LocalClientId || clientId == NetworkManager.ServerClientId)
            {
                bool wasActiveConnectedClient = SessionState == CoopNetworkSessionState.ClientConnected;
                if (wasActiveConnectedClient)
                    WasUnexpectedHostDrop = true;

                if (!string.IsNullOrEmpty(_networkManager.DisconnectReason))
                    LastDisconnectReason = _networkManager.DisconnectReason;
                else if (string.IsNullOrEmpty(LastDisconnectReason))
                    LastDisconnectReason = "DisconnectedFromHost";

                CoopDisconnectReason reason = !string.IsNullOrEmpty(LastDisconnectReason)
                    && LastDisconnectReason.IndexOf("Heartbeat", StringComparison.OrdinalIgnoreCase) >= 0
                    ? CoopDisconnectReason.HeartbeatTimeout
                    : (SessionState == CoopNetworkSessionState.ShuttingDown
                        ? CoopDisconnectReason.HostShutdown
                        : CoopDisconnectReason.GracefulDisconnect);

                int localSlot = 1;
                if (ActiveTransport is NgoTransportAdapter ngoAdapter)
                {
                    localSlot = ngoAdapter.LocalPlayerSlot > 0 ? ngoAdapter.LocalPlayerSlot : 1;
                    ngoAdapter.NotifyPeerDisconnectedExternal(clientId, localSlot, reason, LastDisconnectReason);
                    ngoAdapter.PeerDisconnected -= HandleAdapterPeerDisconnected;
                    ngoAdapter.Disconnect();
                }

                UnregisterNgoCallbacks();
                ActiveTransport = null;
                if (_networkManager.IsListening && !_networkManager.ShutdownInProgress)
                    _networkManager.Shutdown();
                SetSessionState(CoopNetworkSessionState.Idle);
                ClientDisconnected?.Invoke(clientId);
                if (wasActiveConnectedClient)
                    HostDroppedLocally?.Invoke(LastDisconnectReason);
            }
        }

        private void HandleTransportFailure()
        {
            bool wasActiveConnectedClient = SessionState == CoopNetworkSessionState.ClientConnected;
            if (wasActiveConnectedClient)
                WasUnexpectedHostDrop = true;

            LastDisconnectReason = "TransportFailure";
            ulong localId = _networkManager != null ? _networkManager.LocalClientId : 0UL;
            int localSlot = ActiveTransport != null && ActiveTransport.LocalPlayerSlot > 0
                ? ActiveTransport.LocalPlayerSlot
                : 1;
            (ActiveTransport as NgoTransportAdapter)?.NotifyPeerDisconnectedExternal(
                localId,
                localSlot,
                CoopDisconnectReason.TransportFailure,
                "TransportFailure");
            ShutdownSession();
            if (wasActiveConnectedClient)
                HostDroppedLocally?.Invoke(LastDisconnectReason);
        }

        private void HandleAdapterPeerDisconnected(CoopTransportPeerEvent evt)
        {
            PeerDisconnectDetailed?.Invoke(evt);
            if (evt.DisconnectReason == CoopDisconnectReason.HeartbeatTimeout
                && SessionState == CoopNetworkSessionState.ClientConnected)
            {
                bool wasActiveConnectedClient = SessionState == CoopNetworkSessionState.ClientConnected;
                if (wasActiveConnectedClient)
                    WasUnexpectedHostDrop = true;
                LastDisconnectReason = string.IsNullOrEmpty(evt.DetailReason) ? "HeartbeatTimeout" : evt.DetailReason;
                ShutdownSession();
                if (wasActiveConnectedClient)
                    HostDroppedLocally?.Invoke(LastDisconnectReason);
            }
        }

        private int ResolveCurrentWave()
        {
            if (_waveProvider != null)
                return _waveProvider();

            return CoopZombieMatchController.Instance != null
                ? CoopZombieMatchController.Instance.CurrentWave
                : 0;
        }
#endif

        private void Update()
        {
            if ((SessionState == CoopNetworkSessionState.HostRunning || SessionState == CoopNetworkSessionState.ClientConnected)
                && ActiveTransport != null
                && CoopZombieMatchController.Instance == null)
            {
                ActiveTransport.Pump(Time.unscaledDeltaTime);
            }
        }

        private void SetSessionState(CoopNetworkSessionState nextState)
        {
            if (SessionState == nextState)
                return;

            SessionState = nextState;
            SessionStateChanged?.Invoke(nextState);
        }

        private void OnDisable()
        {
            if (SessionState != CoopNetworkSessionState.Idle)
                ShutdownSession();
        }

        private void OnApplicationQuit()
        {
            if (SessionState != CoopNetworkSessionState.Idle)
                ShutdownSession();
        }

        private void OnDestroy()
        {
            if (SessionState != CoopNetworkSessionState.Idle)
                ShutdownSession();

            if (Instance == this)
                Instance = null;

            SessionStateChanged = null;
            ClientApprovedAndAssignedSlot = null;
            ClientRejected = null;
            ClientDisconnected = null;
            OfflineSoloFallbackActivated = null;
            PeerDisconnectDetailed = null;
            HostDroppedLocally = null;
        }
    }
}
