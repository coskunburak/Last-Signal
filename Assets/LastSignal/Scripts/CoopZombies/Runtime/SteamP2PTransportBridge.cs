using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif
#if LS_HAS_STEAMWORKS_NET
using Steamworks;
#elif LS_HAS_FACEPUNCH_STEAMWORKS
using Steamworks;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S036 Runtime bridge wrapping Steamworks SDK initialization, Steam Networking Sockets P2P relay access,
    /// and NGO 2.x transport binding behind compile guards for clean Solo and Co-op compilation.
    /// </summary>
    public sealed class SteamP2PTransportBridge : MonoBehaviour, ICoopSteamTransportBridge
    {
        public const uint DefaultSpacewarAppId = 480u;

        [Header("Steamworks P2P Settings (S036)")]
        [SerializeField] private uint _steamAppId = DefaultSpacewarAppId;
        [SerializeField] private bool _autoInitializeOnAwake = true;
        [SerializeField] private bool _preferRelayNetworkAccess = true;

#if LS_HAS_NGO
        [Header("NGO 2.x SteamNetworkingSockets Transport (LS_HAS_NGO)")]
        [SerializeField] private NetworkManager _networkManager;
        [SerializeField] private NetworkTransport _steamNgoTransport;
#endif

#if LS_HAS_STEAMWORKS_NET || LS_HAS_FACEPUNCH_STEAMWORKS
        private bool _ownsSteamInit;
#endif
        private bool _loggedNotCompiledWarning;
        private bool _initializedComponents;

        public uint SteamAppId => _steamAppId == 0u ? DefaultSpacewarAppId : _steamAppId;
        public bool IsSteamSdkCompiled
        {
            get
            {
#if LS_HAS_STEAMWORKS_NET || LS_HAS_FACEPUNCH_STEAMWORKS
                return true;
#else
                return false;
#endif
            }
        }

        public bool IsSteamInitialized { get; private set; }
        public bool IsRelayActive { get; private set; }
        public ulong LocalSteamId { get; private set; }
        public ulong TargetHostSteamId { get; private set; }
        public CoopSteamTransportState State { get; private set; } = CoopSteamTransportState.Uninitialized;
        public string LastError { get; private set; } = string.Empty;

        /// <summary>
        /// Optional delegate supplied by scene/bootstrap wiring to assign the remote Host SteamID
        /// onto an installed SteamNetworkingSockets NGO NetworkTransport without reflection.
        /// </summary>
        public Action<ulong> CustomTargetHostSetter { get; set; }

#if LS_HAS_NGO
        public NetworkManager NetworkManager => _networkManager;
        public NetworkTransport ActiveSteamNgoTransport => _steamNgoTransport;
        public bool HasConfiguredSteamNgoTransport => _steamNgoTransport != null;
#else
        public bool HasConfiguredSteamNgoTransport => false;
#endif

        public event Action<CoopSteamTransportState> StateChanged;

        private void Awake()
        {
            CacheComponentReferences();
            if (_autoInitializeOnAwake)
                TryInitializeSteam();
        }

        public void CacheComponentReferences()
        {
            if (_initializedComponents)
                return;

            _initializedComponents = true;
#if LS_HAS_NGO
            if (_networkManager == null)
                _networkManager = GetComponent<NetworkManager>();
#endif
        }

#if LS_HAS_NGO
        public void ConfigureNgoTransportReferences(NetworkManager networkManager, NetworkTransport steamNgoTransport)
        {
            _networkManager = networkManager != null ? networkManager : _networkManager;
            _steamNgoTransport = steamNgoTransport;
            _initializedComponents = true;
        }
#endif

        public bool TryInitializeSteam()
        {
            CacheComponentReferences();
            if (IsSteamInitialized)
                return true;

#if LS_HAS_STEAMWORKS_NET
            try
            {
                if (!SteamAPI.Init())
                {
                    LastError = "SteamAPI.InitReturnedFalse";
                    IsSteamInitialized = false;
                    IsRelayActive = false;
                    LocalSteamId = 0UL;
                    SetState(CoopSteamTransportState.OfflineFallback);
                    Debug.LogWarning("[SteamP2PTransportBridge] Steam client is not running (SteamAPI.Init returned false). Falling back to offline Solo.");
                    return false;
                }

                _ownsSteamInit = true;
                IsSteamInitialized = true;
                LocalSteamId = SteamUser.GetSteamID().m_SteamID;
                LastError = string.Empty;

                if (_preferRelayNetworkAccess)
                {
                    SteamNetworkingUtils.InitRelayNetworkAccess();
                    IsRelayActive = true;
                }

                SetState(CoopSteamTransportState.Ready);
                return true;
            }
            catch (DllNotFoundException ex)
            {
                LastError = "SteamworksNativeLibraryMissing:" + ex.Message;
                IsSteamInitialized = false;
                IsRelayActive = false;
                LocalSteamId = 0UL;
                SetState(CoopSteamTransportState.OfflineFallback);
                Debug.LogWarning("[SteamP2PTransportBridge] Native Steamworks library missing: " + ex.Message);
                return false;
            }
            catch (Exception ex)
            {
                LastError = "SteamInitException:" + ex.Message;
                IsSteamInitialized = false;
                IsRelayActive = false;
                LocalSteamId = 0UL;
                SetState(CoopSteamTransportState.OfflineFallback);
                Debug.LogWarning("[SteamP2PTransportBridge] Steam initialization failed: " + ex.Message);
                return false;
            }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            try
            {
                SteamClient.Init(SteamAppId, asyncCallbacks: false);
                _ownsSteamInit = true;
                IsSteamInitialized = SteamClient.IsValid;
                LocalSteamId = IsSteamInitialized ? SteamClient.SteamId.Value : 0UL;

                if (!IsSteamInitialized)
                {
                    LastError = "FacepunchSteamClientInvalid";
                    IsRelayActive = false;
                    SetState(CoopSteamTransportState.OfflineFallback);
                    return false;
                }

                LastError = string.Empty;
                if (_preferRelayNetworkAccess)
                {
                    SteamNetworkingUtils.InitRelayNetworkAccess();
                    IsRelayActive = true;
                }

                SetState(CoopSteamTransportState.Ready);
                return true;
            }
            catch (Exception ex)
            {
                LastError = "FacepunchInitException:" + ex.Message;
                IsSteamInitialized = false;
                IsRelayActive = false;
                LocalSteamId = 0UL;
                SetState(CoopSteamTransportState.OfflineFallback);
                Debug.LogWarning("[SteamP2PTransportBridge] Facepunch Steamworks init failed: " + ex.Message);
                return false;
            }
#else
            LastError = "SteamworksSdkNotCompiled";
            IsSteamInitialized = false;
            IsRelayActive = false;
            LocalSteamId = 0UL;
            SetState(CoopSteamTransportState.OfflineFallback);
            if (!_loggedNotCompiledWarning)
            {
                _loggedNotCompiledWarning = true;
                Debug.LogWarning("[SteamP2PTransportBridge] Steamworks SDK define (LS_HAS_STEAMWORKS_NET or LS_HAS_FACEPUNCH_STEAMWORKS) is not active. Offline Solo fallback is enabled.");
            }
            return false;
#endif
        }

        public bool ConfigureForHost(ulong hostSteamId)
        {
            CacheComponentReferences();
            if (!IsSteamInitialized && !TryInitializeSteam())
                return false;

            ulong resolvedHostId = hostSteamId != 0UL ? hostSteamId : LocalSteamId;
            if (resolvedHostId == 0UL)
            {
                LastError = "InvalidHostSteamId";
                SetState(CoopSteamTransportState.Faulted);
                return false;
            }

#if LS_HAS_NGO
            if (_steamNgoTransport == null)
            {
                LastError = "MissingSteamNgoTransport";
                SetState(CoopSteamTransportState.Faulted);
                Debug.LogWarning("[SteamP2PTransportBridge] Cannot configure Steam P2P host: _steamNgoTransport is unassigned.");
                return false;
            }
#endif

            TargetHostSteamId = resolvedHostId;
            EnsureRelayAccessInitialized();
            CustomTargetHostSetter?.Invoke(resolvedHostId);
            LastError = string.Empty;
            SetState(CoopSteamTransportState.Hosting);
            return true;
        }

        public bool ConfigureForClient(ulong hostSteamId)
        {
            CacheComponentReferences();
            if (hostSteamId == 0UL)
            {
                LastError = "InvalidTargetHostSteamId";
                SetState(CoopSteamTransportState.Faulted);
                return false;
            }

            if (!IsSteamInitialized && !TryInitializeSteam())
                return false;

#if LS_HAS_NGO
            if (_steamNgoTransport == null)
            {
                LastError = "MissingSteamNgoTransport";
                SetState(CoopSteamTransportState.Faulted);
                Debug.LogWarning("[SteamP2PTransportBridge] Cannot configure Steam P2P client: _steamNgoTransport is unassigned.");
                return false;
            }
#endif

            TargetHostSteamId = hostSteamId;
            EnsureRelayAccessInitialized();
            CustomTargetHostSetter?.Invoke(hostSteamId);
            LastError = string.Empty;
            SetState(CoopSteamTransportState.Connecting);
            return true;
        }

        public void MarkTransportConnected()
        {
            if (IsSteamInitialized && (State == CoopSteamTransportState.Hosting || State == CoopSteamTransportState.Connecting))
                SetState(CoopSteamTransportState.Connected);
        }

        public void ResetTransportState()
        {
            TargetHostSteamId = 0UL;
            if (IsSteamInitialized)
                SetState(CoopSteamTransportState.Ready);
            else
                SetState(CoopSteamTransportState.OfflineFallback);
        }

        public void ShutdownSteam()
        {
            if (State == CoopSteamTransportState.ShuttingDown)
                return;

            SetState(CoopSteamTransportState.ShuttingDown);
            TargetHostSteamId = 0UL;
            IsRelayActive = false;

#if LS_HAS_STEAMWORKS_NET
            if (_ownsSteamInit && IsSteamInitialized)
            {
                try
                {
                    SteamAPI.Shutdown();
                }
                catch (Exception ex)
                {
                    LastError = "SteamShutdownException:" + ex.Message;
                    Debug.LogWarning("[SteamP2PTransportBridge] SteamAPI.Shutdown error: " + ex.Message);
                }
            }
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            if (_ownsSteamInit && IsSteamInitialized)
            {
                try
                {
                    SteamClient.Shutdown();
                }
                catch (Exception ex)
                {
                    LastError = "FacepunchShutdownException:" + ex.Message;
                    Debug.LogWarning("[SteamP2PTransportBridge] SteamClient.Shutdown error: " + ex.Message);
                }
            }
#endif

#if LS_HAS_STEAMWORKS_NET || LS_HAS_FACEPUNCH_STEAMWORKS
            _ownsSteamInit = false;
#endif
            IsSteamInitialized = false;
            LocalSteamId = 0UL;
            SetState(CoopSteamTransportState.Uninitialized);
        }

        public CoopSteamTransportTelemetry GetSteamTelemetry()
        {
            int peerCount = 0;
            float rttMs = 0f;

#if LS_HAS_NGO
            if (_networkManager != null && _networkManager.IsListening)
            {
                peerCount = _networkManager.IsServer
                    ? _networkManager.ConnectedClientsIds.Count
                    : (_networkManager.IsConnectedClient ? 1 : 0);

                if (_steamNgoTransport != null && !_networkManager.IsServer && _networkManager.IsConnectedClient)
                    rttMs = _steamNgoTransport.GetCurrentRtt(NetworkManager.ServerClientId);
            }
#endif

            return new CoopSteamTransportTelemetry(
                State,
                IsRelayActive,
                peerCount,
                LocalSteamId,
                TargetHostSteamId,
                rttMs,
                bytesPerSecondOut: 0f,
                bytesPerSecondIn: 0f,
                LastError);
        }

        private void EnsureRelayAccessInitialized()
        {
            if (!_preferRelayNetworkAccess || IsRelayActive || !IsSteamInitialized)
                return;

#if LS_HAS_STEAMWORKS_NET || LS_HAS_FACEPUNCH_STEAMWORKS
            try
            {
                SteamNetworkingUtils.InitRelayNetworkAccess();
                IsRelayActive = true;
            }
            catch (Exception ex)
            {
                LastError = "RelayInitFailed:" + ex.Message;
                Debug.LogWarning("[SteamP2PTransportBridge] Failed to initialize Steam SDR relay access: " + ex.Message);
            }
#endif
        }

        private void Update()
        {
            if (!IsSteamInitialized)
                return;

#if LS_HAS_STEAMWORKS_NET
            SteamAPI.RunCallbacks();
#elif LS_HAS_FACEPUNCH_STEAMWORKS
            SteamClient.RunCallbacks();
#endif
        }

        private void SetState(CoopSteamTransportState nextState)
        {
            if (State == nextState)
                return;

            State = nextState;
            StateChanged?.Invoke(nextState);
        }

        private void OnDisable()
        {
            ResetTransportState();
        }

        private void OnApplicationQuit()
        {
            ShutdownSteam();
        }

        private void OnDestroy()
        {
            ShutdownSteam();
            StateChanged = null;
            CustomTargetHostSetter = null;
        }
    }
}
