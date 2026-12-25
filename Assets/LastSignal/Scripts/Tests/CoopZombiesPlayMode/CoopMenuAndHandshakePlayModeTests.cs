using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif
#if LS_HAS_NGO
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopMenuAndHandshakePlayModeTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string InputActionsPath = "Assets/LastSignal/Settings/Input/InputSystem_Actions.inputactions";
        private const string AudioMixerPath = "Assets/LastSignal/Audio/Mixers/LastSignal.mixer";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string PlayerPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_Net_CoopPlayer.prefab";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _spawnedObjects = new List<GameObject>();
        private string _tempSettingsDir;

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopGoreSettings.ResetForTests();

            Scene isolated = SceneManager.CreateScene($"S037_MenuHandshake_{++_sceneSeq}");
            SceneManager.SetActiveScene(isolated);

            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene candidate = SceneManager.GetSceneAt(i);
                if (candidate.IsValid() &&
                    candidate != isolated &&
                    candidate.isLoaded &&
                    !candidate.name.StartsWith("InitTestScene", StringComparison.Ordinal))
                {
                    AsyncOperation unload = SceneManager.UnloadSceneAsync(candidate);
                    for (int f = 0; f < 30 && unload != null && !unload.isDone; f++)
                        yield return null;
                }
            }
        }

        [UnityTearDown]
        public IEnumerator TearDownAsync()
        {
            Time.timeScale = 1f;

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null && boot.SessionState != CoopNetworkSessionState.HostRunning)
                    boot.ShutdownSession();
            }

            yield return null;

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null)
                    boot.ShutdownSession();
            }

#if LS_HAS_NGO
            for (int frame = 0; frame < 15; frame++)
            {
                bool anyBusy = false;
                for (int i = 0; i < _bootstraps.Count; i++)
                {
                    CoopNetworkBootstrap boot = _bootstraps[i];
                    if (boot != null && boot.NetworkManager != null &&
                        (boot.NetworkManager.IsListening || boot.NetworkManager.ShutdownInProgress))
                    {
                        anyBusy = true;
                        break;
                    }
                }
                if (!anyBusy)
                    break;
                yield return null;
            }
#else
            yield return null;
#endif

            for (int i = _spawnedObjects.Count - 1; i >= 0; i--)
            {
                if (_spawnedObjects[i] != null)
                    UnityEngine.Object.Destroy(_spawnedObjects[i]);
            }
            _spawnedObjects.Clear();

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                if (_bootstraps[i] != null)
                    UnityEngine.Object.Destroy(_bootstraps[i].gameObject);
            }
            _bootstraps.Clear();

            if (!string.IsNullOrEmpty(_tempSettingsDir) && Directory.Exists(_tempSettingsDir))
            {
                try { Directory.Delete(_tempSettingsDir, recursive: true); } catch (IOException) { }
                _tempSettingsDir = null;
            }

            CoopGoreSettings.ResetForTests();
            Time.timeScale = 1f;
            yield return null;
        }

        private CoopNetworkBootstrap SpawnBootstrapInstance(string instanceName, bool registerSingleton)
        {
#if UNITY_EDITOR && LS_HAS_NGO
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefab, $"Missing prefab at {BootstrapPrefabPath}.");

            bool prevActive = prefab.activeSelf;
            GameObject instance;
            prefab.SetActive(false);
            try
            {
                instance = UnityEngine.Object.Instantiate(prefab);
            }
            finally
            {
                prefab.SetActive(prevActive);
            }

            instance.name = instanceName;
            var boot = instance.GetComponent<CoopNetworkBootstrap>();
            var nm = instance.GetComponent<NetworkManager>();
            var utp = instance.GetComponent<UnityTransport>();

            boot.ConfigureForIsolatedTest(
                nm,
                utp,
                boot.NetworkPrefabsList,
                boot.PlayerPrefab,
                boot.ThemeCatalog,
                enableSceneManagement: false,
                registerAsSingleton: registerSingleton);

            instance.SetActive(true);
            boot.EnsureInitialized();
            _bootstraps.Add(boot);
            return boot;
#else
            var go = new GameObject(instanceName);
            var boot = go.AddComponent<CoopNetworkBootstrap>();
            boot.EnsureInitialized();
            _bootstraps.Add(boot);
            return boot;
#endif
        }

        private CoopMainMenuController CreateMenuController(
            CoopMenuControllerMode mode,
            CoopNetworkBootstrap bootstrap = null,
            InputActionAsset inputActions = null,
            AudioMixer audioMixer = null)
        {
            var go = new GameObject("TestMenuController_" + mode);
            _spawnedObjects.Add(go);

            var lobby = go.AddComponent<CoopLobbyUiController>();
            var menu = go.AddComponent<CoopMainMenuController>();

#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
#else
            CoopPolygonThemeCatalog catalog = null;
#endif
            menu.ConfigureForTest(
                mode,
                networkBootstrap: bootstrap,
                lobbyController: lobby,
                settingsController: null,
                inputActions: inputActions,
                audioMixer: audioMixer,
                themeCatalog: catalog,
                mapCatalog: null,
                persistAcrossScenes: false);

            return menu;
        }

        [UnityTest]
        public IEnumerator WP01_BuildSettingsAndMenuBootstrap_InitializeWithoutErrors()
        {
            Assert.IsTrue(
                Application.CanStreamedLevelBeLoaded(CoopMainMenuController.BootstrapSceneName),
                "CZ_Bootstrap must be registered in EditorBuildSettings.");
            Assert.IsTrue(
                Application.CanStreamedLevelBeLoaded(CoopMainMenuController.MainMenuLobbySceneName),
                "CZ_MainMenu_Lobby must be registered in EditorBuildSettings.");
            Assert.IsTrue(
                Application.CanStreamedLevelBeLoaded(CoopMainMenuController.DefaultArenaSceneName),
                "CZ_Arena_AshCreek must be registered in EditorBuildSettings.");

            CoopNetworkBootstrap boot = SpawnBootstrapInstance("WP01_Bootstrap", registerSingleton: true);
            CoopMainMenuController menu = CreateMenuController(CoopMenuControllerMode.MainMenuLobby, boot);
            yield return null;

            Assert.IsNotNull(menu.LobbyController);
            Assert.IsNotNull(menu.SettingsPanel);
            Assert.AreEqual(CoopMenuControllerMode.MainMenuLobby, menu.Mode);

            menu.StartSoloQuickLaunch(ArenaMapId.AshCreek, hardcoreFriendlyFire: false, loadArenaScene: false);
            Assert.AreEqual(CoopNetworkSessionState.SoloLoopback, boot.SessionState);
            Assert.AreEqual(TransportMode.LocalLoopback, boot.ActiveTransport.Mode);
        }

        [UnityTest]
        public IEnumerator WP02_LobbyRoom_MapVote_ReadyUp_AndHostAuthoritativeFriendlyFireMutator()
        {
            CoopNetworkBootstrap boot = SpawnBootstrapInstance("WP02_Bootstrap", registerSingleton: true);
            CoopMainMenuController menu = CreateMenuController(CoopMenuControllerMode.MainMenuLobby, boot);
            yield return null;

            Assert.IsTrue(menu.StartCoopHostLobby(port: 7911, preferSteam: false));
            CoopLobbyUiController lobby = menu.LobbyController;
            Assert.IsTrue(lobby.IsLobbyRoomVisible);
            Assert.IsTrue(lobby.IsLocalHost);
            Assert.IsFalse(lobby.CanLaunchMatch, "Host is not ready yet.");

            lobby.SetSlotOccupiedForLobby(2, 2002UL, isHost: false, "Survivor_2");
            lobby.SetSlotOccupiedForLobby(3, 3003UL, isHost: false, "Survivor_3");

            // Majority Map Vote: P2 & P3 vote PineRidgeMill, Host votes AshCreek -> PineRidgeMill wins
            lobby.SetSlotMapVote(1, ArenaMapId.AshCreek);
            lobby.SetSlotMapVote(2, ArenaMapId.PineRidgeMill);
            lobby.SetSlotMapVote(3, ArenaMapId.PineRidgeMill);
            Assert.AreEqual(ArenaMapId.PineRidgeMill, lobby.SelectedMap);

            // Hardcore Friendly-Fire is Host-authoritative
            Assert.IsTrue(lobby.SetHardcoreFriendlyFire(true));
            Assert.IsTrue(lobby.HardcoreFriendlyFireEnabled);
            Assert.IsTrue(CoopLobbyUiController.IsHardcoreFriendlyFireActive);

            // Ready-Up toggles across all 3 occupied slots
            Assert.IsTrue(lobby.ToggleLocalReady());
            Assert.IsTrue(lobby.SetSlotReady(2, true));
            Assert.IsFalse(lobby.AreAllOccupiedPlayersReady);
            Assert.IsTrue(lobby.SetSlotReady(3, true));
            Assert.IsTrue(lobby.AreAllOccupiedPlayersReady);
            Assert.IsTrue(lobby.CanLaunchMatch);

            // Verify non-host cannot mutate Hardcore Friendly-Fire
            lobby.EnterClientLobby(4004UL, 2, "REMOTE");
            Assert.IsFalse(lobby.SetHardcoreFriendlyFire(false), "Non-host must be blocked from toggling Friendly-Fire.");
        }

        [UnityTest]
        public IEnumerator WP03_ChecksumMismatch_TriggersLocalizedRejectionModalAndCleanDisconnect()
        {
            CoopNetworkBootstrap host = SpawnBootstrapInstance("WP03_Host", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("WP03_Client", registerSingleton: false);
            CoopMainMenuController clientMenu = CreateMenuController(CoopMenuControllerMode.MainMenuLobby, client);
            CoopLobbyUiController clientLobby = clientMenu.LobbyController;

            // 1. Metadata validation check with mismatched 64-char SHA-256 checksum
            string wrongChecksum = string.Equals(clientLobby.LocalBalanceChecksum, new string('a', 64), StringComparison.OrdinalIgnoreCase)
                ? new string('b', 64)
                : new string('a', 64);

            bool valid = clientLobby.ValidateRemoteHandshake(wrongChecksum);
            Assert.IsFalse(valid);
            Assert.IsTrue(clientLobby.IsRejectionModalVisible);
            Assert.AreEqual(CoopLobbyErrorCode.BalanceChecksumMismatch, clientLobby.RejectionModalState.ErrorCode);
            Assert.AreEqual("UI.LOBBY.ERR_CHECKSUM_MISMATCH", clientLobby.RejectionModalState.LocalizationKey);
            Assert.IsNotEmpty(clientLobby.RejectionModalState.Message);
            clientLobby.DismissRejectionModal();
            Assert.IsFalse(clientLobby.IsRejectionModalVisible);

#if LS_HAS_NGO
            // 2. Live NGO ConnectionApproval handshake mismatch check
            const ushort port = 7912;
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            client.SetClientHandshakeOverrides(null, null, new string('0', 64), "BadChecksumClient");
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline &&
                   (!clientLobby.IsRejectionModalVisible || client.SessionState != CoopNetworkSessionState.Idle))
            {
                yield return null;
            }

            Assert.IsTrue(clientLobby.IsRejectionModalVisible, "Mismatched client must show localized rejection modal.");
            Assert.AreEqual(CoopLobbyErrorCode.BalanceChecksumMismatch, clientLobby.RejectionModalState.ErrorCode);
            Assert.AreEqual("UI.LOBBY.ERR_CHECKSUM_MISMATCH", clientLobby.RejectionModalState.LocalizationKey);
            Assert.AreEqual(CoopNetworkSessionState.Idle, client.SessionState, "Client partial session must tear down cleanly.");
            Assert.AreEqual(1, host.ConnectedClientCount, "Host must reject client without occupying a slot.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator WP04_PauseMenu_FreezesTimeScaleInSolo_AndStaysLiveInCoop()
        {
            CoopNetworkBootstrap boot = SpawnBootstrapInstance("WP04_Bootstrap", registerSingleton: true);
            CoopMainMenuController pauseMenu = CreateMenuController(CoopMenuControllerMode.ArenaPauseOverlay, boot);
            yield return null;

            // 1. Solo mode -> Time.timeScale == 0f while paused, restored to 1f on resume
            Assert.IsTrue(boot.StartSoloLoopback());
            Assert.IsFalse(pauseMenu.IsCoopSessionActive);

            pauseMenu.OpenPauseMenu();
            Assert.IsTrue(pauseMenu.IsPauseMenuOpen);
            Assert.AreEqual(0f, Time.timeScale, 0.001f, "Solo Pause must freeze simulation (Time.timeScale == 0).");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
            Assert.IsTrue(Cursor.visible);

            pauseMenu.ClosePauseMenu();
            Assert.IsFalse(pauseMenu.IsPauseMenuOpen);
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Resuming Solo Pause must restore Time.timeScale == 1.");

#if LS_HAS_NGO
            // 2. Co-op mode -> Time.timeScale == 1f live non-pausing overlay
            Assert.IsTrue(boot.StartCoopHost(port: 7913));
            yield return null;
            Assert.IsTrue(pauseMenu.IsCoopSessionActive);

            pauseMenu.OpenPauseMenu();
            Assert.IsTrue(pauseMenu.IsPauseMenuOpen);
            Assert.AreEqual(1f, Time.timeScale, 0.001f, "Co-op Pause must keep simulation live (Time.timeScale == 1).");
            Assert.AreEqual(CursorLockMode.None, Cursor.lockState);
            Assert.IsTrue(Cursor.visible);

            pauseMenu.ClosePauseMenu();
            Assert.IsFalse(pauseMenu.IsPauseMenuOpen);
            Assert.AreEqual(1f, Time.timeScale, 0.001f);
#endif
        }

        [UnityTest]
        public IEnumerator WP05_SettingsController_ApplyVideo_AudioFiveBuses_AndInputRebindsRoundTrip()
        {
            _tempSettingsDir = Path.Combine(Path.GetTempPath(), "LastSignal_S037_" + Guid.NewGuid().ToString("N"));

#if UNITY_EDITOR
            InputActionAsset sourceActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath);
            AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(AudioMixerPath);
#else
            InputActionAsset sourceActions = null;
            AudioMixer mixer = null;
#endif
            InputActionAsset clonedActions = sourceActions != null
                ? UnityEngine.Object.Instantiate(sourceActions)
                : ScriptableObject.CreateInstance<InputActionAsset>();

            if (sourceActions == null)
            {
                var map = new InputActionMap("Player");
                map.AddAction("Pause", InputActionType.Button, "<Keyboard>/escape");
                map.AddAction("Reload", InputActionType.Button, "<Keyboard>/r");
                clonedActions.AddActionMap(map);
            }

            UniversalRenderPipelineAsset activeUrp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset
                ?? QualitySettings.renderPipeline as UniversalRenderPipelineAsset;

            var settings = new CoopSettingsController(_tempSettingsDir, mixer, clonedActions, activeUrp);
            float originalRenderScale = activeUrp != null ? activeUrp.renderScale : 1.0f;
            bool originalStp = activeUrp != null && activeUrp.isStpUsed;

            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            try
            {
                // Run under tr-TR locale to verify CultureInfo.InvariantCulture JSON serialization
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");

                var cfg = new VideoConfig
                {
                    FieldOfViewDegrees = 96f,
                    QualityLevelIndex = 0,
                    EnableStpUpscaling = true,
                    RenderScale = 0.80f,
                    VSyncEnabled = false,
                    TargetFrameRate = 120,
                    FullScreenMode = FullScreenMode.FullScreenWindow,
                    ReducedGore = true,
                    ColorblindMode = ColorblindPaletteMode.Deuteranopia
                };

                settings.ApplyVideoSettings(cfg);
                Assert.AreEqual(96f, settings.CurrentVideoConfig.FieldOfViewDegrees, 0.01f);
                Assert.IsTrue(settings.CurrentVideoConfig.EnableStpUpscaling);
                Assert.AreEqual(0.80f, settings.CurrentVideoConfig.RenderScale, 0.01f);
                Assert.IsTrue(CoopGoreSettings.ReducedGoreEnabled);

                if (activeUrp != null)
                {
                    Assert.AreEqual(0.80f, activeUrp.renderScale, 0.01f);
                    Assert.IsTrue(activeUrp.isStpUsed || settings.LastAppliedStpEnabled);
                }

                // Audio 5 buses
                var audio = new AudioBusVolumes
                {
                    Master = 0.80f,
                    Sfx = 0.70f,
                    Music = 0.50f,
                    VoiceDialogue = 0.90f,
                    Ambient = 0.65f
                };
                settings.ApplyAudioSettings(audio);
                Assert.AreEqual(0.50f, settings.GetAudioBusVolume(AudioBusKind.Music), 0.001f);
                Assert.AreEqual(0.65f, settings.GetAudioBusVolume(AudioBusKind.Ambient), 0.001f);
                Assert.IsTrue(settings.SaveSettingsJson());

                // Input rebind persistence round-trip
                int idx = settings.FindPreferredKeyboardBindingIndex("Reload");
                Assert.GreaterOrEqual(idx, 0);
                Assert.IsTrue(settings.ApplyBindingOverrideDirect("Reload", idx, "<Keyboard>/t"));
                settings.SaveInputRebindsJson();
                Assert.IsTrue(File.Exists(settings.InputRebindsFilePath));

                // Reload into fresh controller instance
                InputActionAsset reloadedActions = sourceActions != null
                    ? UnityEngine.Object.Instantiate(sourceActions)
                    : UnityEngine.Object.Instantiate(clonedActions);

                using (var reloaded = new CoopSettingsController(_tempSettingsDir, mixer, reloadedActions, activeUrp))
                {
                    Assert.IsTrue(reloaded.LoadSettingsJson(applyLoaded: false));
                    Assert.AreEqual(96f, reloaded.CurrentVideoConfig.FieldOfViewDegrees, 0.01f);
                    Assert.AreEqual(0.80f, reloaded.CurrentVideoConfig.RenderScale, 0.01f);
                    Assert.IsTrue(reloaded.CurrentVideoConfig.ReducedGore);
                    Assert.AreEqual(ColorblindPaletteMode.Deuteranopia, reloaded.CurrentVideoConfig.ColorblindMode);
                    Assert.AreEqual(0.50f, reloaded.GetAudioBusVolume(AudioBusKind.Music), 0.001f);

                    Assert.IsTrue(reloaded.LoadInputRebindsJson());
                    string boundDisplay = reloaded.GetBindingDisplayString("Reload", idx);
                    Assert.IsTrue(
                        boundDisplay.IndexOf("T", StringComparison.OrdinalIgnoreCase) >= 0,
                        $"Expected rebound 'T' key display, got '{boundDisplay}'.");
                }

                UnityEngine.Object.Destroy(reloadedActions);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                if (activeUrp != null)
                {
                    var restore = VideoConfig.CreateDefault();
                    restore.RenderScale = originalRenderScale;
                    restore.EnableStpUpscaling = originalStp;
                    settings.ApplyVideoSettings(restore);
                }
                settings.Dispose();
                UnityEngine.Object.Destroy(clonedActions);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator WP06_ReturnToLobbyAndReHostCycle_LeavesZeroLeakedNetworkObjects()
        {
#if LS_HAS_NGO && UNITY_EDITOR
            CoopNetworkBootstrap host = SpawnBootstrapInstance("WP06_Host", registerSingleton: true);
            CoopMainMenuController menu = CreateMenuController(CoopMenuControllerMode.MainMenuLobby, host);
            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            Assert.IsNotNull(playerPrefab, $"Missing prefab at {PlayerPrefabPath}.");

            const ushort basePort = 7920;
            for (int cycle = 0; cycle < 2; cycle++)
            {
                ushort port = (ushort)(basePort + cycle);
                Assert.IsTrue(menu.StartCoopHostLobby(port, preferSteam: false), $"Cycle {cycle} Host start failed.");
                yield return null;

                // Spawn an extra transient NetworkObject simulating match runtime entities
                GameObject transientGo = UnityEngine.Object.Instantiate(playerPrefab, new Vector3(cycle * 2f, 0f, 0f), Quaternion.identity);
                transientGo.name = "TransientArenaEntity_" + cycle;
                var transientNetObj = transientGo.GetComponent<NetworkObject>();
                Assert.IsNotNull(transientNetObj);
                transientNetObj.Spawn(destroyWithScene: true);
                yield return null;

                Assert.GreaterOrEqual(
                    CoopMainMenuController.CountActiveNetworkObjects(host.gameObject),
                    1,
                    "Expected spawned NetworkObjects before Return to Lobby.");

                yield return menu.ReturnToLobbyAndWaitShutdownAsync(loadLobbyScene: false);
                yield return null;

                Assert.AreEqual(CoopNetworkSessionState.Idle, host.SessionState, $"Cycle {cycle} must reach Idle.");
                Assert.AreEqual(1f, Time.timeScale, 0.001f);
                Assert.AreEqual(
                    0,
                    CoopMainMenuController.CountActiveNetworkObjects(host.gameObject),
                    $"Cycle {cycle} leaked transient NetworkObject(s) after Return to Lobby.");
            }
#else
            Assert.Fail("WP06 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }
    }
}
