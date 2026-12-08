using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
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
    public sealed class CoopNetcodeBootstrapPlayModeTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            Scene isolated = SceneManager.CreateScene($"S019_NGO_Bootstrap_{++_sceneSeq}");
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
            // 1. Shut down Clients / Solo instances first so remote disconnects flush cleanly.
            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null && boot.SessionState != CoopNetworkSessionState.HostRunning)
                    boot.ShutdownSession();
            }

            yield return null;

            // 2. Shut down Host instances cleanly.
            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null)
                    boot.ShutdownSession();
            }

#if LS_HAS_NGO
            // 3. Wait until every NGO NetworkManager completes ShutdownInternal() before destroying GameObjects.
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

            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null)
                    UnityEngine.Object.Destroy(boot.gameObject);
            }
            _bootstraps.Clear();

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

            if (prefab != null)
            {
                boot.ConfigureForIsolatedTest(
                    nm,
                    utp,
                    boot.NetworkPrefabsList,
                    boot.PlayerPrefab,
                    boot.ThemeCatalog,
                    enableSceneManagement: false,
                    registerAsSingleton: registerSingleton);
            }

            instance.SetActive(true);
            boot.EnsureInitialized();
            _bootstraps.Add(boot);
            return boot;
#else
            Assert.Fail("PlayMode bootstrap tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator WP01_StartSoloLoopback_UsesZeroSocketTransportAndShutsDownCleanly()
        {
            CoopNetworkBootstrap boot = SpawnBootstrapInstance("SoloBootstrap", registerSingleton: true);
            Assert.IsTrue(boot.StartSoloLoopback());
            Assert.AreEqual(CoopNetworkSessionState.SoloLoopback, boot.SessionState);
            Assert.IsNotNull(boot.ActiveTransport);
            Assert.AreEqual(TransportMode.LocalLoopback, boot.ActiveTransport.Mode);
            Assert.AreEqual(1, boot.ActiveTransport.ConnectedPlayerCount);
            Assert.AreEqual(1, boot.ConnectedClientCount);
#if LS_HAS_NGO
            Assert.IsFalse(boot.NetworkManager.IsListening, "Solo loopback must NOT open NGO UDP sockets.");
#endif
            yield return null;

            Assert.IsTrue(boot.ShutdownSession());
            Assert.AreEqual(CoopNetworkSessionState.Idle, boot.SessionState);
            Assert.IsNull(boot.ActiveTransport);
        }

        [UnityTest]
        public IEnumerator WP02_TwoInstanceHostClient_CompletesRealNgoHandshakeSpawnsPlayersAndDisconnectsCleanly()
        {
#if LS_HAS_NGO
            const ushort port = 7891;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("HostBootstrap", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("ClientBootstrap", registerSingleton: false);

            Assert.IsTrue(host.StartCoopHost(port), "Host must start on UDP loopback.");
            yield return null;

            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port), "Client must start connecting.");

            float deadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < deadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }

            Assert.AreEqual(CoopNetworkSessionState.HostRunning, host.SessionState);
            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);
            Assert.AreEqual(2, host.ConnectedClientCount);
            Assert.IsTrue(host.TryGetAssignedSlot(NetworkManager.ServerClientId, out int hostSlot));
            Assert.AreEqual(1, hostSlot);
            Assert.IsTrue(host.TryGetAssignedSlot(client.NetworkManager.LocalClientId, out int clientSlot));
            Assert.AreEqual(2, clientSlot);
            Assert.GreaterOrEqual(host.NetworkManager.SpawnManager.SpawnedObjectsList.Count, 2,
                "Host and approved remote client must both spawn Player NetworkObjects.");

            ulong remoteClientId = client.NetworkManager.LocalClientId;
            Assert.IsTrue(client.ShutdownSession());

            float disconnectDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < disconnectDeadline && host.ConnectedClientCount > 1)
                yield return null;

            Assert.AreEqual(1, host.ConnectedClientCount);
            Assert.IsFalse(host.TryGetAssignedSlot(remoteClientId, out _),
                "Disconnected client slot must be released cleanly on Host.");
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP03_ConnectionApproval_RejectsInvalidChecksumAndEnforcesMaxFourPlayers()
        {
#if LS_HAS_NGO
            const ushort port = 7892;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("HostApproval", registerSingleton: true);
            var rejectedReasons = new List<string>();
            host.ClientRejected += (_, reason) => rejectedReasons.Add(reason);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            // 1. Bad BalanceCatalog checksum client must be rejected
            CoopNetworkBootstrap badClient = SpawnBootstrapInstance("BadChecksumClient", registerSingleton: false);
            badClient.SetClientHandshakeOverrides(null, null, new string('0', 64), "BadClient");
            Assert.IsTrue(badClient.StartCoopClient("127.0.0.1", port));

            float rejectDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < rejectDeadline && rejectedReasons.Count == 0)
                yield return null;

            Assert.GreaterOrEqual(rejectedReasons.Count, 1);
            Assert.AreEqual("BalanceChecksumMismatch", rejectedReasons[0]);
            Assert.AreEqual(1, host.ConnectedClientCount);

            // Wait for bad client to disconnect cleanly
            float badDoneDeadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < badDoneDeadline && badClient.SessionState != CoopNetworkSessionState.Idle)
                yield return null;

            // 2. Connect 3 valid clients -> full 4P squad (Host + 3 Clients)
            var validClients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < validClients.Length; i++)
            {
                validClients[i] = SpawnBootstrapInstance($"ValidClient_{i + 2}", registerSingleton: false);
                Assert.IsTrue(validClients[i].StartCoopClient("127.0.0.1", port));
            }

            float fullSquadDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < fullSquadDeadline && host.ConnectedClientCount < 4)
                yield return null;

            Assert.AreEqual(4, host.ConnectedClientCount, "Host + 3 valid clients must occupy all 4 squad slots.");

            // 3. 5th player must be rejected as MatchFull
            CoopNetworkBootstrap fifthClient = SpawnBootstrapInstance("FifthClient", registerSingleton: false);
            Assert.IsTrue(fifthClient.StartCoopClient("127.0.0.1", port));

            float fifthDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < fifthDeadline && rejectedReasons.Count < 2)
                yield return null;

            Assert.GreaterOrEqual(rejectedReasons.Count, 2);
            Assert.AreEqual("MatchFull", rejectedReasons[1]);
            Assert.AreEqual(4, host.ConnectedClientCount);
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP04_NgoTransportAdapter_AdoptsActiveBootstrapHostAndCleansUp()
        {
#if LS_HAS_NGO
            const ushort port = 7893;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("AdapterHost", registerSingleton: true);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            Assert.IsNotNull(host.ActiveTransport);
            Assert.AreEqual(TransportMode.UnityNgo, host.ActiveTransport.Mode);
            Assert.IsTrue(host.ActiveTransport.IsHost);
            Assert.IsTrue(host.ActiveTransport.IsConnected);
            Assert.AreEqual(1, host.ActiveTransport.ConnectedPlayerCount);

            host.ActiveTransport.Pump(0.033f);
            Assert.AreEqual(1, host.ActiveTransport.ConnectedPlayerCount);

            Assert.IsTrue(host.ShutdownSession());
            Assert.AreEqual(CoopNetworkSessionState.Idle, host.SessionState);
            yield return null;
            Assert.IsFalse(host.NetworkManager.IsListening);
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP05_InvalidEndpointsAndDoubleStart_GuardSafelyWithZeroExceptions()
        {
            CoopNetworkBootstrap boot = SpawnBootstrapInstance("GuardBootstrap", registerSingleton: true);

            Assert.IsFalse(boot.StartCoopHost(0));
            Assert.AreEqual("InvalidPort", boot.LastDisconnectReason);
            Assert.IsFalse(boot.StartCoopClient("", 7777));
            Assert.AreEqual("InvalidEndpoint", boot.LastDisconnectReason);
            Assert.IsFalse(boot.StartCoopClient("127.0.0.1", 0));
            Assert.AreEqual("InvalidEndpoint", boot.LastDisconnectReason);

            Assert.IsTrue(boot.StartCoopHost(7894));
            yield return null;
            Assert.IsFalse(boot.StartCoopHost(7894), "Double StartCoopHost must be rejected safely.");
            Assert.AreEqual(CoopNetworkSessionState.HostRunning, boot.SessionState);
        }

        [UnityTest]
        public IEnumerator WP06_ConnectionApproval_RejectsProtocolBuildTagAndLateJoinWave4OverLiveNgo()
        {
#if LS_HAS_NGO
            const ushort port = 7895;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("HostHandshakeRules", registerSingleton: true);
            int simulatedWave = 1;
            host.SetCurrentWaveProvider(() => simulatedWave);

            var rejectedReasons = new List<string>();
            host.ClientRejected += (_, reason) => rejectedReasons.Add(reason);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            // 1. ProtocolVersionMismatch over real NGO UDP loopback
            CoopNetworkBootstrap badVerClient = SpawnBootstrapInstance("BadVersionClient", registerSingleton: false);
            badVerClient.SetClientHandshakeOverrides(99, null, null, "BadVer");
            Assert.IsTrue(badVerClient.StartCoopClient("127.0.0.1", port));

            float deadline1 = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline1 &&
                   (rejectedReasons.Count < 1 || badVerClient.SessionState != CoopNetworkSessionState.Idle))
            {
                yield return null;
            }
            Assert.GreaterOrEqual(rejectedReasons.Count, 1);
            Assert.IsTrue(rejectedReasons[0].StartsWith("ProtocolMismatch:", StringComparison.Ordinal),
                $"Expected ProtocolMismatch rejection, got: {rejectedReasons[0]}");

            // 2. BuildTag mismatch over real NGO UDP loopback
            CoopNetworkBootstrap badTagClient = SpawnBootstrapInstance("BadBuildTagClient", registerSingleton: false);
            badTagClient.SetClientHandshakeOverrides(null, "WRONG-TAG", null, "BadTag");
            Assert.IsTrue(badTagClient.StartCoopClient("127.0.0.1", port));

            float deadline2 = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline2 &&
                   (rejectedReasons.Count < 2 || badTagClient.SessionState != CoopNetworkSessionState.Idle))
            {
                yield return null;
            }
            Assert.GreaterOrEqual(rejectedReasons.Count, 2);
            Assert.IsTrue(rejectedReasons[1].StartsWith("ProtocolMismatch:", StringComparison.Ordinal),
                $"Expected BuildTag ProtocolMismatch rejection, got: {rejectedReasons[1]}");

            // 3. LateJoinWindowClosed when Wave > 3 (D-003)
            simulatedWave = 4;
            CoopNetworkBootstrap lateClient = SpawnBootstrapInstance("LateJoinWave4Client", registerSingleton: false);
            Assert.IsTrue(lateClient.StartCoopClient("127.0.0.1", port));

            float deadline3 = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline3 &&
                   (rejectedReasons.Count < 3 || lateClient.SessionState != CoopNetworkSessionState.Idle))
            {
                yield return null;
            }
            Assert.GreaterOrEqual(rejectedReasons.Count, 3);
            Assert.AreEqual("LateJoinWindowClosed:Wave=4", rejectedReasons[2]);
            Assert.AreEqual(1, host.ConnectedClientCount);
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }
    }
}
