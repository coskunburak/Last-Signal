using System;
using System.Collections;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopMenuControllerMode : byte
    {
        Bootstrap = 0,
        MainMenuLobby = 1,
        ArenaPauseOverlay = 2
    }

    /// <summary>
    /// S037 Main Menu, Bootstrapper, Esc Pause Overlay &amp; Clean Return-to-Lobby Controller (WP-01..WP-06).
    /// - Bootstrap mode initializes persistent CoopNetworkBootstrap (via CoopPolygonThemeCatalog D-001 indirection),
    ///   SteamLobbyManager, and CoopSettingsController, then loads CZ_MainMenu_Lobby.
    /// - MainMenuLobby mode provides responsive 16:9 / 16:10 / 21:9 UGUI/TMP Play Solo, Host Co-op,
    ///   Join by Room Code/Address, Settings, and Quit flows.
    /// - ArenaPauseOverlay mode binds Esc/Start via New Input System InputAction:
    ///   freezes Time.timeScale = 0f in 1P Solo, stays live Time.timeScale = 1f in Co-op,
    ///   and executes clean Return-to-Lobby &amp; Re-Host teardown with 0 leaked NetworkObjects.
    /// </summary>
    public sealed class CoopMainMenuController : MonoBehaviour
    {
        public const string BootstrapSceneName = "CZ_Bootstrap";
        public const string MainMenuLobbySceneName = "CZ_MainMenu_Lobby";
        public const string DefaultArenaSceneName = "CZ_Arena_AshCreek";

        public static CoopMainMenuController Instance { get; private set; }

        [Header("Mode & Persistent Wiring (S037)")]
        [SerializeField] private CoopMenuControllerMode _mode = CoopMenuControllerMode.MainMenuLobby;
        [SerializeField] private bool _autoTransitionFromBootstrap = true;
        [SerializeField] private bool _persistBootstrapAcrossScenes = true;
        [SerializeField] private ushort _defaultHostPort = 7777;

        [Header("Catalogs & Shared Assets (D-001)")]
        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;
        [SerializeField] private CoopArenaMapCatalog _mapCatalog;
        [SerializeField] private AudioMixer _audioMixer;
        [SerializeField] private InputActionAsset _inputActions;
        [SerializeField] private CoopLobbyUiController _lobbyController;

        private CoopNetworkBootstrap _networkBootstrap;
        private SteamP2PTransportBridge _steamTransportBridge;
        private SteamLobbyManager _steamLobbyManager;
        private CoopSettingsController _settingsController;
        private CoopSettingsUiPanel _settingsUiPanel;

        private Canvas _rootCanvas;
        private RectTransform _safeAreaRoot;
        private GameObject _mainMenuCard;
        private GameObject _pauseOverlayRoot;
        private TMP_Text _menuStatusText;
        private TMP_Text _pauseHeaderText;
        private TMP_Text _pauseModeBadgeText;
        private TMP_InputField _roomCodeInput;
        private Button _playSoloBtn;
        private Button _hostCoopBtn;
        private Button _joinCodeBtn;
        private Button _settingsBtn;
        private Button _quitBtn;
        private Button _pauseResumeBtn;
        private Button _pauseSettingsBtn;
        private Button _pauseReturnLobbyBtn;
        private Sprite _whiteSprite;

        private InputAction _pauseAction;
        private bool _ownsPauseAction;
        private bool _pauseCallbackBound;
        private bool _sceneEventsBound;
        private bool _initialized;
        private bool _uiBuilt;
        private bool _bootstrapTransitionDispatched;

        public CoopMenuControllerMode Mode => _mode;
        public bool IsPauseMenuOpen { get; private set; }
        public string LastStatusMessage { get; private set; } = string.Empty;
        public CoopLobbyUiController LobbyController => _lobbyController;
        public CoopSettingsUiPanel SettingsPanel => _settingsUiPanel;
        public CoopSettingsController SettingsController => _settingsController;

        public bool IsCoopSessionActive
        {
            get
            {
                CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
                if (boot == null)
                    return false;

                CoopNetworkSessionState s = boot.SessionState;
                return s == CoopNetworkSessionState.HostRunning ||
                       s == CoopNetworkSessionState.ClientConnecting ||
                       s == CoopNetworkSessionState.ClientConnected;
            }
        }

        public event Action<bool, bool> PauseStateChanged;
        public event Action ReturnedToLobby;
        public event Action<CoopLobbyMatchLaunchConfig> SceneLaunchRequested;

        private void Awake()
        {
            InitializeController();
        }

        private void OnEnable()
        {
            InitializeController();
            if (Instance == null)
                Instance = this;
            BindPauseInputAction();
            BindSceneEvents();
        }

        private void Start()
        {
            if (_mode == CoopMenuControllerMode.Bootstrap &&
                _autoTransitionFromBootstrap &&
                !_bootstrapTransitionDispatched &&
                Application.CanStreamedLevelBeLoaded(MainMenuLobbySceneName))
            {
                _bootstrapTransitionDispatched = true;
                SceneManager.LoadScene(MainMenuLobbySceneName, LoadSceneMode.Single);
            }
        }

        private void LateUpdate()
        {
            // Zero-alloc guard: while pause overlay is visible, keep cursor unlocked so PlayerController cannot re-lock it.
            if (IsPauseMenuOpen)
            {
                if (Cursor.lockState != CursorLockMode.None)
                    Cursor.lockState = CursorLockMode.None;
                if (!Cursor.visible)
                    Cursor.visible = true;
            }
        }

        private void OnDisable()
        {
            UnbindPauseInputAction();
            UnbindSceneEvents();
            if (IsPauseMenuOpen)
                IsPauseMenuOpen = false;
            RestoreNormalTimeScale();
        }

        private void OnDestroy()
        {
            UnbindPauseInputAction();
            UnbindSceneEvents();

            if (_ownsPauseAction && _pauseAction != null)
            {
                _pauseAction.Disable();
                _pauseAction.Dispose();
                _pauseAction = null;
                _ownsPauseAction = false;
            }

            if (Instance == this)
                Instance = null;

            UnbindUiEvents();
            if (_rootCanvas != null)
            {
                Destroy(_rootCanvas.gameObject);
                _rootCanvas = null;
            }
            if (_settingsUiPanel != null && _settingsUiPanel.gameObject == gameObject)
            {
                Destroy(_settingsUiPanel);
                _settingsUiPanel = null;
            }
            PauseStateChanged = null;
            ReturnedToLobby = null;
            SceneLaunchRequested = null;

            if (_whiteSprite != null)
            {
                if (_whiteSprite.texture != null)
                    Destroy(_whiteSprite.texture);
                Destroy(_whiteSprite);
                _whiteSprite = null;
            }

            RestoreNormalTimeScale();
        }

        public void ConfigureForTest(
            CoopMenuControllerMode mode,
            CoopNetworkBootstrap networkBootstrap = null,
            CoopLobbyUiController lobbyController = null,
            CoopSettingsController settingsController = null,
            InputActionAsset inputActions = null,
            AudioMixer audioMixer = null,
            CoopPolygonThemeCatalog themeCatalog = null,
            CoopArenaMapCatalog mapCatalog = null,
            bool persistAcrossScenes = false)
        {
            _mode = mode;
            _autoTransitionFromBootstrap = false;
            _persistBootstrapAcrossScenes = persistAcrossScenes;

            if (networkBootstrap != null) _networkBootstrap = networkBootstrap;
            if (lobbyController != null) _lobbyController = lobbyController;
            if (settingsController != null) _settingsController = settingsController;
            if (inputActions != null) _inputActions = inputActions;
            if (audioMixer != null) _audioMixer = audioMixer;
            if (themeCatalog != null) _themeCatalog = themeCatalog;
            if (mapCatalog != null) _mapCatalog = mapCatalog;

            _initialized = false;
            InitializeController();
            if (isActiveAndEnabled)
                BindPauseInputAction();
        }

        public void InitializeController()
        {
            if (_initialized)
                return;

            _initialized = true;
            if (Instance == null || Instance == this)
                Instance = this;

            RestoreNormalTimeScale();

            _settingsController = _settingsController ?? CoopSettingsController.Shared;
            _settingsController.BindDependencies(_audioMixer, _inputActions);
            _settingsController.LoadAllAndApply();

            EnsureNetworkAndSteamServices();
            EnsureLobbyController();

            if (_mode == CoopMenuControllerMode.Bootstrap)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                SetStatusMessage("Bootstrap ready.");
                return;
            }

            BuildResponsiveUi();

            if (_mode == CoopMenuControllerMode.MainMenuLobby)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ShowMainMenuView();
            }
            else if (_mode == CoopMenuControllerMode.ArenaPauseOverlay)
            {
                if (_mainMenuCard != null)
                    _mainMenuCard.SetActive(false);
                if (_pauseOverlayRoot != null)
                    _pauseOverlayRoot.SetActive(false);
            }
        }

        public void StartSoloQuickLaunch(
            ArenaMapId map = ArenaMapId.AshCreek,
            bool hardcoreFriendlyFire = false,
            bool loadArenaScene = true)
        {
            InitializeController();
            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
            if (boot == null || !boot.StartSoloLoopback())
            {
                SetStatusMessage("Failed to initialize Solo Loopback transport.");
                return;
            }

            _lobbyController.ConfigureSoloSession(map, hardcoreFriendlyFire);
            CoopLobbyMatchLaunchConfig cfg = _lobbyController.BuildLaunchConfig();
            SetStatusMessage("Deploying Solo to " + cfg.SceneName + "...");
            SceneLaunchRequested?.Invoke(cfg);

            if (loadArenaScene && Application.CanStreamedLevelBeLoaded(cfg.SceneName))
            {
                EnsurePersistentArenaPauseHost();
                SceneManager.LoadScene(cfg.SceneName, LoadSceneMode.Single);
            }
        }

        public bool StartCoopHostLobby(ushort port = 0, bool preferSteam = true)
        {
            InitializeController();
            ushort resolvedPort = port == 0 ? _defaultHostPort : port;
            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
            if (boot == null)
            {
                SetStatusMessage("CoopNetworkBootstrap is unavailable.");
                return false;
            }

            if (preferSteam && _steamLobbyManager != null && _steamTransportBridge != null && _steamTransportBridge.IsSteamSdkCompiled && _steamTransportBridge.TryInitializeSteam())
            {
                _ = _steamLobbyManager.CreateLobbyAsync(CoopLobbyUiController.MaxPlayers, CoopLobbyVisibility.FriendsOnly);
                SetStatusMessage("Creating Steam P2P Co-op Lobby...");
                ShowLobbyRoomView();
                return true;
            }

            if (!boot.StartCoopHost(resolvedPort))
            {
                string reason = string.IsNullOrEmpty(boot.LastDisconnectReason) ? "HostStartFailed" : boot.LastDisconnectReason;
                SetStatusMessage("Host failed: " + reason);
                _lobbyController.ShowRejectionModal(CoopLobbyErrorCode.Unknown, "UI.LOBBY.ERR_CREATE_FAILED", reason);
                return false;
            }

            string localCode = "UDP:" + resolvedPort.ToString(CultureInfo.InvariantCulture);
            _lobbyController.EnterHostLobby(localCode, _lobbyController.SelectedMap);
            ShowLobbyRoomView();
            SetStatusMessage("Hosting Co-op Lobby (" + localCode + ").");
            return true;
        }

        public bool JoinCoopByRoomCodeOrAddress(string codeOrAddress, ushort port = 0)
        {
            InitializeController();
            ushort resolvedPort = port == 0 ? _defaultHostPort : port;
            string trimmed = string.IsNullOrWhiteSpace(codeOrAddress) ? string.Empty : codeOrAddress.Trim();

            if (string.IsNullOrEmpty(trimmed))
            {
                _lobbyController.ShowRejectionModal(
                    CoopLobbyErrorCode.InvalidRoomCode,
                    "UI.LOBBY.ERR_INVALID_ROOM_CODE",
                    "EmptyRoomCodeOrAddress");
                SetStatusMessage("Enter a 6-character Room Code or IPv4 address.");
                return false;
            }

            // 6-character Steam room code path
            if (CoopRoomCodeGenerator.TryNormalize(trimmed, out string normalizedCode) &&
                trimmed.IndexOf('.') < 0 &&
                trimmed.IndexOf(':') < 0)
            {
                if (_steamLobbyManager != null && _steamTransportBridge != null && _steamTransportBridge.IsSteamSdkCompiled && _steamTransportBridge.TryInitializeSteam())
                {
                    _ = _steamLobbyManager.JoinByCodeAsync(normalizedCode);
                    SetStatusMessage("Joining Steam lobby " + normalizedCode + "...");
                    return true;
                }

                _lobbyController.ShowRejectionModal(
                    CoopLobbyErrorCode.SteamUnavailable,
                    "UI.LOBBY.ERR_STEAM_UNAVAILABLE",
                    "SteamOfflineForRoomCode:" + normalizedCode);
                SetStatusMessage("Steam unavailable for room code join.");
                return false;
            }

            // Direct IP / host:port NGO client fallback (also used in local MPPM / PlayMode tests)
            string hostAddr = trimmed;
            int colonIdx = trimmed.LastIndexOf(':');
            if (colonIdx > 0 && colonIdx < trimmed.Length - 1)
            {
                string portToken = trimmed.Substring(colonIdx + 1);
                if (ushort.TryParse(portToken, NumberStyles.Integer, CultureInfo.InvariantCulture, out ushort parsedPort) && parsedPort > 0)
                {
                    resolvedPort = parsedPort;
                    hostAddr = trimmed.Substring(0, colonIdx);
                }
            }

            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
            if (boot == null || !boot.StartCoopClient(hostAddr, resolvedPort))
            {
                string reason = boot != null && !string.IsNullOrEmpty(boot.LastDisconnectReason)
                    ? boot.LastDisconnectReason
                    : "ClientConnectFailed";
                _lobbyController.ShowRejectionModal(CoopLobbyErrorCode.DisconnectedFromHost, "UI.LOBBY.ERR_JOIN_FAILED", reason);
                SetStatusMessage("Failed to connect to " + hostAddr + ".");
                return false;
            }

            _lobbyController.EnterClientLobby(0UL, 2, hostAddr);
            ShowLobbyRoomView();
            SetStatusMessage("Connecting to " + hostAddr + ":" + resolvedPort.ToString(CultureInfo.InvariantCulture) + "...");
            return true;
        }

        public bool LaunchActiveLobbyMatch(bool loadArenaScene = true)
        {
            InitializeController();
            if (_lobbyController == null || !_lobbyController.CanLaunchMatch)
            {
                SetStatusMessage("Cannot deploy: ensure all squad members are ready.");
                return false;
            }

            CoopLobbyMatchLaunchConfig cfg = _lobbyController.BuildLaunchConfig();
            SceneLaunchRequested?.Invoke(cfg);

            if (!loadArenaScene || !Application.CanStreamedLevelBeLoaded(cfg.SceneName))
            {
                SetStatusMessage("Match config ready (" + cfg.SceneName + ").");
                return true;
            }

            EnsurePersistentArenaPauseHost();

#if LS_HAS_NGO
            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
            if (boot != null &&
                boot.NetworkManager != null &&
                boot.NetworkManager.IsListening &&
                boot.NetworkManager.IsServer &&
                boot.NetworkManager.NetworkConfig.EnableSceneManagement &&
                boot.NetworkManager.SceneManager != null)
            {
                boot.NetworkManager.SceneManager.LoadScene(cfg.SceneName, LoadSceneMode.Single);
                return true;
            }
#endif

            SceneManager.LoadScene(cfg.SceneName, LoadSceneMode.Single);
            return true;
        }

        public void OpenSettings(SettingsTabKind initialTab = SettingsTabKind.Video)
        {
            InitializeController();
            BuildResponsiveUi();
            _settingsUiPanel?.Open(initialTab);
        }

        public void CloseSettings()
        {
            _settingsUiPanel?.Close();
        }

        public void OpenPauseMenu()
        {
            InitializeController();
            BuildResponsiveUi();

            bool coopActive = IsCoopSessionActive;
            IsPauseMenuOpen = true;
            Time.timeScale = coopActive ? 1f : 0f;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            CoopZombieMatchController.Instance?.LocalPlayer?.SetCursorLock(false);

            if (_pauseOverlayRoot != null)
                _pauseOverlayRoot.SetActive(true);
            if (_pauseHeaderText != null)
                _pauseHeaderText.text = coopActive ? "CO-OP PAUSE (LIVE)" : "GAME PAUSED (SOLO)";
            if (_pauseModeBadgeText != null)
            {
                _pauseModeBadgeText.text = coopActive
                    ? "Simulation continues live for all squadmates."
                    : "Simulation frozen (TimeScale = 0).";
            }

            PauseStateChanged?.Invoke(true, !coopActive);
        }

        public void ClosePauseMenu()
        {
            if (_settingsUiPanel != null && _settingsUiPanel.IsOpen)
                _settingsUiPanel.Close();

            IsPauseMenuOpen = false;
            RestoreNormalTimeScale();

            if (_pauseOverlayRoot != null)
                _pauseOverlayRoot.SetActive(false);

            if (CoopZombieMatchController.Instance != null && CoopZombieMatchController.Instance.LocalPlayer != null)
                CoopZombieMatchController.Instance.LocalPlayer.SetCursorLock(true);

            PauseStateChanged?.Invoke(false, false);
        }

        public void TogglePauseMenu()
        {
            if (IsPauseMenuOpen)
                ClosePauseMenu();
            else
                OpenPauseMenu();
        }

        public void ReturnToLobbyClean(bool loadLobbyScene = true)
        {
            PerformPreShutdownCleanup();
            ShutdownNetworkAndDespawnTransients();
            ResetLobbyAfterTeardown();

            ReturnedToLobby?.Invoke();

            if (loadLobbyScene && Application.CanStreamedLevelBeLoaded(MainMenuLobbySceneName))
            {
                if (_mode == CoopMenuControllerMode.ArenaPauseOverlay)
                    Destroy(this);
                SceneManager.LoadScene(MainMenuLobbySceneName, LoadSceneMode.Single);
            }
            else if (_mode == CoopMenuControllerMode.MainMenuLobby)
            {
                ShowMainMenuView();
            }
        }

        public IEnumerator ReturnToLobbyAndWaitShutdownAsync(bool loadLobbyScene = true)
        {
            PerformPreShutdownCleanup();
            ShutdownNetworkAndDespawnTransients();

#if LS_HAS_NGO
            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
            for (int frame = 0; frame < 30; frame++)
            {
                if (boot == null ||
                    boot.NetworkManager == null ||
                    (!boot.NetworkManager.IsListening && !boot.NetworkManager.ShutdownInProgress))
                {
                    break;
                }
                yield return null;
            }
#else
            yield return null;
#endif

            DestroyOrphanedTransientNetworkObjects();
            ResetLobbyAfterTeardown();
            ReturnedToLobby?.Invoke();

            if (loadLobbyScene && Application.CanStreamedLevelBeLoaded(MainMenuLobbySceneName))
            {
                if (_mode == CoopMenuControllerMode.ArenaPauseOverlay)
                    Destroy(this);
                SceneManager.LoadScene(MainMenuLobbySceneName, LoadSceneMode.Single);
            }
        }

        public void QuitApplication()
        {
            PerformPreShutdownCleanup();
            ShutdownNetworkAndDespawnTransients();
#if UNITY_EDITOR
            Debug.Log("[CoopMainMenuController] QuitApplication requested in Editor.");
#else
            Application.Quit();
#endif
        }

        public static int CountActiveNetworkObjects(GameObject excludedBootstrapRoot = null)
        {
#if LS_HAS_NGO
            NetworkObject[] netObjs = UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include);

            int count = 0;
            for (int i = 0; i < netObjs.Length; i++)
            {
                NetworkObject netObj = netObjs[i];
                if (netObj == null)
                    continue;
                if (excludedBootstrapRoot != null && netObj.transform.IsChildOf(excludedBootstrapRoot.transform))
                    continue;
                count++;
            }
            return count;
#else
            return 0;
#endif
        }

        private void PerformPreShutdownCleanup()
        {
            IsPauseMenuOpen = false;
            RestoreNormalTimeScale();

            if (_settingsUiPanel != null && _settingsUiPanel.IsOpen)
                _settingsUiPanel.Close();
            if (_pauseOverlayRoot != null)
                _pauseOverlayRoot.SetActive(false);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            CoopSeveredLimbPool.Instance?.ClearAllLimbs();
            CoopZombieDeathCorpsePool.Instance?.ClearAll();
            CoopVfxPoolManager.Instance?.ResetAllPools();

            CoopSessionResilienceController resilience = FindAnyObjectByType<CoopSessionResilienceController>();
            resilience?.ResetSession();
            CoopReviveNetworkController revive = FindAnyObjectByType<CoopReviveNetworkController>();
            revive?.ResetSession();
            CoopWeaponNetworkBridge weaponBridge = FindAnyObjectByType<CoopWeaponNetworkBridge>();
            weaponBridge?.ResetSession();
            CoopPingNetworkBridge pingBridge = FindAnyObjectByType<CoopPingNetworkBridge>();
            pingBridge?.ResetSession();
            CoopPowerUpManager powerUp = FindAnyObjectByType<CoopPowerUpManager>();
            powerUp?.ResetSession();
            CoopAmmoModProcessor ammoMod = FindAnyObjectByType<CoopAmmoModProcessor>();
            ammoMod?.ResetSession();
        }

        private void ShutdownNetworkAndDespawnTransients()
        {
            _lobbyController?.UnbindNetworkEvents();
            _steamLobbyManager?.LeaveLobby();

            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
#if LS_HAS_NGO
            if (boot != null && boot.NetworkManager != null && boot.NetworkManager.IsListening && boot.NetworkManager.IsServer)
            {
                var spawnManager = boot.NetworkManager.SpawnManager;
                if (spawnManager != null && spawnManager.SpawnedObjectsList != null)
                {
                    // Snapshot spawned set before despawning so collection mutation does not throw or skip entries.
                    var spawnedSnapshot = new System.Collections.Generic.List<NetworkObject>(spawnManager.SpawnedObjectsList);
                    for (int i = spawnedSnapshot.Count - 1; i >= 0; i--)
                    {
                        NetworkObject netObj = spawnedSnapshot[i];
                        if (netObj == null || netObj.transform.IsChildOf(boot.transform))
                            continue;

                        if (netObj.IsSpawned)
                            netObj.Despawn(destroy: true);
                        else
                            Destroy(netObj.gameObject);
                    }
                }
            }
#endif

            if (boot != null)
                boot.ShutdownSession();

            DestroyOrphanedTransientNetworkObjects();
        }

        private void DestroyOrphanedTransientNetworkObjects()
        {
#if LS_HAS_NGO
            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
            GameObject excludedRoot = boot != null ? boot.gameObject : null;
            NetworkObject[] remaining = UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include);

            for (int i = 0; i < remaining.Length; i++)
            {
                NetworkObject netObj = remaining[i];
                if (netObj == null)
                    continue;
                if (excludedRoot != null && netObj.transform.IsChildOf(excludedRoot.transform))
                    continue;

                if (netObj.IsSpawned && boot != null && boot.NetworkManager != null && boot.NetworkManager.IsListening && boot.NetworkManager.IsServer)
                    netObj.Despawn(destroy: true);
                else
                    Destroy(netObj.gameObject);
            }
#endif
        }

        private void ResetLobbyAfterTeardown()
        {
            _lobbyController?.ResetLobbyState();
            SetStatusMessage("Returned to Lobby.");
        }

        private void EnsureNetworkAndSteamServices()
        {
            _networkBootstrap = ResolveNetworkBootstrap();
            if (_networkBootstrap == null && _themeCatalog != null && _themeCatalog.NetworkBootstrapPrefab != null)
            {
                // Strict D-001 visual/prefab indirection via CoopPolygonThemeCatalog.asset.
                GameObject bootGo = Instantiate(_themeCatalog.NetworkBootstrapPrefab);
                bootGo.name = "PF_CoopNetworkBootstrap";
                _networkBootstrap = bootGo.GetComponent<CoopNetworkBootstrap>();
                if (_persistBootstrapAcrossScenes)
                    DontDestroyOnLoad(bootGo);
            }

            if (_networkBootstrap == null && _mode == CoopMenuControllerMode.Bootstrap)
            {
                var bootGo = new GameObject("CoopNetworkBootstrap");
                _networkBootstrap = bootGo.AddComponent<CoopNetworkBootstrap>();
                if (_persistBootstrapAcrossScenes)
                    DontDestroyOnLoad(bootGo);
            }

            if (_networkBootstrap != null)
            {
                _networkBootstrap.EnsureInitialized();
                _steamTransportBridge = _networkBootstrap.GetComponent<SteamP2PTransportBridge>()
                    ?? _networkBootstrap.SteamTransportBridge
                    ?? _networkBootstrap.gameObject.AddComponent<SteamP2PTransportBridge>();
                _networkBootstrap.ConfigureSteamTransportBridge(_steamTransportBridge);

                _steamLobbyManager = _networkBootstrap.GetComponent<SteamLobbyManager>()
                    ?? FindAnyObjectByType<SteamLobbyManager>()
                    ?? _networkBootstrap.gameObject.AddComponent<SteamLobbyManager>();
                _steamLobbyManager.ConfigureReferences(_steamTransportBridge, _networkBootstrap);

                if (_persistBootstrapAcrossScenes && _mode == CoopMenuControllerMode.Bootstrap)
                    DontDestroyOnLoad(_networkBootstrap.gameObject);
            }
            else
            {
                _steamLobbyManager = FindAnyObjectByType<SteamLobbyManager>();
                _steamTransportBridge = FindAnyObjectByType<SteamP2PTransportBridge>();
            }
        }

        private void EnsureLobbyController()
        {
            if (_lobbyController == null)
                _lobbyController = GetComponent<CoopLobbyUiController>() ?? FindAnyObjectByType<CoopLobbyUiController>();

            if (_lobbyController == null && _mode == CoopMenuControllerMode.MainMenuLobby)
                _lobbyController = gameObject.AddComponent<CoopLobbyUiController>();

            if (_lobbyController != null)
            {
                _lobbyController.ConfigureDependencies(_networkBootstrap, _steamLobbyManager, _mapCatalog, _themeCatalog);
                _lobbyController.SetCallbacks(
                    () => LaunchActiveLobbyMatch(loadArenaScene: true),
                    () =>
                    {
                        ShutdownNetworkAndDespawnTransients();
                        _lobbyController.ResetLobbyState();
                        ShowMainMenuView();
                    });
            }
        }

        private CoopNetworkBootstrap ResolveNetworkBootstrap()
        {
            if (_networkBootstrap != null)
                return _networkBootstrap;

            _networkBootstrap = CoopNetworkBootstrap.Instance ?? FindAnyObjectByType<CoopNetworkBootstrap>();
            return _networkBootstrap;
        }

        private void EnsurePersistentArenaPauseHost()
        {
            if (!_persistBootstrapAcrossScenes)
                return;

            // Attach a lightweight persistent pause host onto the active CoopNetworkBootstrap root so Esc Pause works in Arena scenes.
            CoopNetworkBootstrap boot = ResolveNetworkBootstrap();
            if (boot == null)
                return;

            var existing = boot.GetComponent<CoopMainMenuController>();
            if (existing == null)
            {
                var pauseHost = boot.gameObject.AddComponent<CoopMainMenuController>();
                pauseHost.ConfigureForTest(
                    CoopMenuControllerMode.ArenaPauseOverlay,
                    boot,
                    null,
                    _settingsController,
                    _inputActions,
                    _audioMixer,
                    _themeCatalog,
                    _mapCatalog,
                    persistAcrossScenes: true);
                Instance = pauseHost;
            }
            else if (existing._mode == CoopMenuControllerMode.ArenaPauseOverlay)
            {
                Instance = existing;
            }
        }

        private void BindPauseInputAction()
        {
            if (_pauseCallbackBound)
                return;

            if (_pauseAction == null)
            {
                InputAction assetPause = _inputActions != null
                    ? _inputActions.FindAction("Player/Pause", throwIfNotFound: false)
                    : null;

                if (assetPause != null)
                {
                    _pauseAction = assetPause;
                    _ownsPauseAction = false;
                }
                else
                {
                    _pauseAction = new InputAction("Pause", InputActionType.Button, "<Keyboard>/escape");
                    _pauseAction.AddBinding("<Gamepad>/start");
                    _ownsPauseAction = true;
                }
            }

            _pauseAction.performed += OnPauseActionPerformed;
            if (!_pauseAction.enabled)
                _pauseAction.Enable();
            _pauseCallbackBound = true;
        }

        private void UnbindPauseInputAction()
        {
            if (!_pauseCallbackBound || _pauseAction == null)
                return;

            _pauseAction.performed -= OnPauseActionPerformed;
            _pauseCallbackBound = false;
        }

        private void OnPauseActionPerformed(InputAction.CallbackContext ctx)
        {
            if (_mode == CoopMenuControllerMode.Bootstrap)
                return;

            if (_mode == CoopMenuControllerMode.MainMenuLobby)
            {
                if (_settingsUiPanel != null && _settingsUiPanel.IsOpen)
                    CloseSettings();
                return;
            }

            if (CoopMatchSummaryUi.ActiveInstance != null && CoopMatchSummaryUi.ActiveInstance.IsVisible)
                return;

            TogglePauseMenu();
        }

        private void BindSceneEvents()
        {
            if (_sceneEventsBound)
                return;

            SceneManager.sceneUnloaded += OnSceneUnloaded;
            _sceneEventsBound = true;
        }

        private void UnbindSceneEvents()
        {
            if (!_sceneEventsBound)
                return;

            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            _sceneEventsBound = false;
        }

        private void OnSceneUnloaded(Scene unloadedScene)
        {
            if (IsPauseMenuOpen)
            {
                IsPauseMenuOpen = false;
                if (_pauseOverlayRoot != null)
                    _pauseOverlayRoot.SetActive(false);
            }
            RestoreNormalTimeScale();
        }

        private static void RestoreNormalTimeScale()
        {
            if (!Mathf.Approximately(Time.timeScale, 1f))
                Time.timeScale = 1f;
        }

        private void ShowMainMenuView()
        {
            if (_mainMenuCard != null)
                _mainMenuCard.SetActive(true);
            _lobbyController?.HideLobbyRoom();
        }

        private void ShowLobbyRoomView()
        {
            if (_mainMenuCard != null)
                _mainMenuCard.SetActive(false);
            _lobbyController?.ShowLobbyRoom();
        }

        private void SetStatusMessage(string message)
        {
            LastStatusMessage = message ?? string.Empty;
            if (_menuStatusText != null)
                _menuStatusText.text = LastStatusMessage;
        }

        private void BuildResponsiveUi()
        {
            if (_uiBuilt)
                return;

            _uiBuilt = true;
            if (_whiteSprite == null)
            {
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                _whiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            }

            EnsureEventSystemWithInputSystemModule();

            var canvasGo = new GameObject("CoopMenuCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);

            _rootCanvas = canvasGo.GetComponent<Canvas>();
            _rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _rootCanvas.sortingOrder = 500;

            // Supports 16:9 (1920x1080), 16:10 (1920x1200), and 21:9 (2560x1080 / 3440x1440) without clipping.
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _safeAreaRoot = CreateContainer(canvasGo.transform, "SafeAreaRoot");
            ApplySafeAreaPadding(_safeAreaRoot);

            if (_mode == CoopMenuControllerMode.MainMenuLobby)
                BuildMainMenuPanel(_safeAreaRoot);

            BuildPauseOverlayPanel(_safeAreaRoot);

            _lobbyController?.BuildOrBindUi(_safeAreaRoot);

            _settingsUiPanel = gameObject.GetComponent<CoopSettingsUiPanel>() ?? gameObject.AddComponent<CoopSettingsUiPanel>();
            _settingsUiPanel.Initialize(_settingsController, _safeAreaRoot, CloseSettings);
        }

        private static void ApplySafeAreaPadding(RectTransform safeRoot)
        {
            if (safeRoot == null || Screen.width <= 0 || Screen.height <= 0)
                return;

            Rect safe = Screen.safeArea;
            Vector2 min = new Vector2(Mathf.Clamp01(safe.xMin / Screen.width), Mathf.Clamp01(safe.yMin / Screen.height));
            Vector2 max = new Vector2(Mathf.Clamp01(safe.xMax / Screen.width), Mathf.Clamp01(safe.yMax / Screen.height));
            safeRoot.anchorMin = min;
            safeRoot.anchorMax = max;
            safeRoot.offsetMin = Vector2.zero;
            safeRoot.offsetMax = Vector2.zero;
        }

        private void BuildMainMenuPanel(Transform parent)
        {
            _mainMenuCard = CreateBox(
                parent,
                "MainMenuCard",
                new Vector2(0.08f, 0.5f),
                new Vector2(0.08f, 0.5f),
                new Vector2(0f, 0.5f),
                Vector2.zero,
                new Vector2(540f, 560f),
                new Color(0.05f, 0.07f, 0.10f, 0.94f)).gameObject;

            CreateLabel(
                _mainMenuCard.transform,
                "GameTitle",
                "PROJECT LAST SIGNAL",
                32f,
                FontStyles.Bold,
                TextAlignmentOptions.Left,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -34f),
                new Vector2(-64f, 44f));

            CreateLabel(
                _mainMenuCard.transform,
                "Subtitle",
                "CO-OP ZOMBIES · S037 LOBBY & HANDSHAKE",
                14f,
                FontStyles.Normal,
                TextAlignmentOptions.Left,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -76f),
                new Vector2(-64f, 24f));

            _playSoloBtn = CreateButton(
                _mainMenuCard.transform,
                "PlaySoloBtn",
                "PLAY SOLO (1P)",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -130f),
                new Vector2(-64f, 52f),
                () => StartSoloQuickLaunch(ArenaMapId.AshCreek, false, true));

            _hostCoopBtn = CreateButton(
                _mainMenuCard.transform,
                "HostCoopBtn",
                "HOST CO-OP LOBBY (1-4P)",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -196f),
                new Vector2(-64f, 52f),
                () => StartCoopHostLobby(_defaultHostPort, preferSteam: true));

            _roomCodeInput = CreateInputField(
                _mainMenuCard.transform,
                "RoomCodeInput",
                "Room Code (6-char) or Host IP...",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -266f),
                new Vector2(-240f, 46f));

            _joinCodeBtn = CreateButton(
                _mainMenuCard.transform,
                "JoinRoomCodeBtn",
                "JOIN",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-32f, -266f),
                new Vector2(160f, 46f),
                () => JoinCoopByRoomCodeOrAddress(_roomCodeInput != null ? _roomCodeInput.text : string.Empty, _defaultHostPort));

            _settingsBtn = CreateButton(
                _mainMenuCard.transform,
                "SettingsBtn",
                "SETTINGS",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -334f),
                new Vector2(-64f, 48f),
                () => OpenSettings(SettingsTabKind.Video));

            _quitBtn = CreateButton(
                _mainMenuCard.transform,
                "QuitBtn",
                "QUIT",
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(32f, -396f),
                new Vector2(-64f, 48f),
                QuitApplication);

            _menuStatusText = CreateLabel(
                _mainMenuCard.transform,
                "MenuStatus",
                "Ready.",
                13f,
                FontStyles.Normal,
                TextAlignmentOptions.Left,
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(32f, 24f),
                new Vector2(-64f, 30f));
        }

        private void BuildPauseOverlayPanel(Transform parent)
        {
            _pauseOverlayRoot = CreateBox(
                parent,
                "EscPauseOverlay",
                Vector2.zero,
                Vector2.one,
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.02f, 0.03f, 0.05f, 0.78f)).gameObject;

            RectTransform card = CreateBox(
                _pauseOverlayRoot.transform,
                "PauseCard",
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                new Vector2(460f, 360f),
                new Color(0.06f, 0.08f, 0.11f, 0.96f));

            _pauseHeaderText = CreateLabel(
                card,
                "PauseHeader",
                "PAUSED",
                26f,
                FontStyles.Bold,
                TextAlignmentOptions.Center,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(24f, -28f),
                new Vector2(-48f, 36f));

            _pauseModeBadgeText = CreateLabel(
                card,
                "PauseModeBadge",
                string.Empty,
                13f,
                FontStyles.Normal,
                TextAlignmentOptions.Center,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(24f, -70f),
                new Vector2(-48f, 24f));

            _pauseResumeBtn = CreateButton(card, "PauseResumeBtn", "RESUME", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -120f), new Vector2(-72f, 50f), ClosePauseMenu);
            _pauseSettingsBtn = CreateButton(card, "PauseSettingsBtn", "SETTINGS", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -184f), new Vector2(-72f, 50f), () => OpenSettings(SettingsTabKind.Video));
            _pauseReturnLobbyBtn = CreateButton(card, "PauseReturnLobbyBtn", "RETURN TO LOBBY", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(36f, -248f), new Vector2(-72f, 50f), () => ReturnToLobbyClean(loadLobbyScene: true));

            _pauseOverlayRoot.SetActive(false);
        }

        private static void EnsureEventSystemWithInputSystemModule()
        {
            EventSystem existing = EventSystem.current ?? FindAnyObjectByType<EventSystem>();
            if (existing == null)
                existing = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)).GetComponent<EventSystem>();

            InputSystemUIInputModule uiModule = existing.GetComponent<InputSystemUIInputModule>();
            if (uiModule == null)
                uiModule = existing.gameObject.AddComponent<InputSystemUIInputModule>();

            if (uiModule != null && (uiModule.point == null || uiModule.leftClick == null))
                uiModule.AssignDefaultActions();
        }

        private void UnbindUiEvents()
        {
            if (_playSoloBtn != null) _playSoloBtn.onClick.RemoveAllListeners();
            if (_hostCoopBtn != null) _hostCoopBtn.onClick.RemoveAllListeners();
            if (_joinCodeBtn != null) _joinCodeBtn.onClick.RemoveAllListeners();
            if (_settingsBtn != null) _settingsBtn.onClick.RemoveAllListeners();
            if (_quitBtn != null) _quitBtn.onClick.RemoveAllListeners();
            if (_pauseResumeBtn != null) _pauseResumeBtn.onClick.RemoveAllListeners();
            if (_pauseSettingsBtn != null) _pauseSettingsBtn.onClick.RemoveAllListeners();
            if (_pauseReturnLobbyBtn != null) _pauseReturnLobbyBtn.onClick.RemoveAllListeners();
        }

        private static RectTransform CreateContainer(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        private RectTransform CreateBox(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = color;
            return rt;
        }

        private TMP_Text CreateLabel(Transform parent, string name, string text, float size, FontStyles style, TextAlignmentOptions align, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x, anchorMin.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = new Color(0.95f, 0.97f, 0.99f, 1f);
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private Button CreateButton(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = new Color(0.14f, 0.22f, 0.30f, 1f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            var txt = CreateLabel(go.transform, "Label", label, 16f, FontStyles.Bold, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            txt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return btn;
        }

        private TMP_InputField CreateInputField(Transform parent, string name, string placeholderText, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(TMP_InputField));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = new Color(0.10f, 0.13f, 0.17f, 1f);

            RectTransform textArea = CreateContainer(go.transform, "Text Area");
            textArea.offsetMin = new Vector2(12f, 4f);
            textArea.offsetMax = new Vector2(-12f, -4f);

            TMP_Text placeholder = CreateLabel(textArea, "Placeholder", placeholderText, 14f, FontStyles.Italic, TextAlignmentOptions.Left, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            placeholder.color = new Color(0.55f, 0.60f, 0.66f, 0.85f);
            placeholder.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            TMP_Text textComp = CreateLabel(textArea, "Text", string.Empty, 15f, FontStyles.Normal, TextAlignmentOptions.Left, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            textComp.rectTransform.pivot = new Vector2(0.5f, 0.5f);

            var input = go.GetComponent<TMP_InputField>();
            input.textViewport = textArea;
            input.textComponent = textComp;
            input.placeholder = placeholder;
            return input;
        }
    }
}
