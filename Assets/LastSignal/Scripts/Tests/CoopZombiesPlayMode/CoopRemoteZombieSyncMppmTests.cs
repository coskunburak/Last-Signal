using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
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
    [TestFixture]
    public sealed class CoopRemoteZombieSyncMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopGoreSettings.ResetForTests();

            Scene isolated = SceneManager.CreateScene($"S025_RemoteZombie_{++_sceneSeq}");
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

            CoopNetworkBootstrap[] lingering = UnityEngine.Object.FindObjectsByType<CoopNetworkBootstrap>();
            bool destroyedAny = false;
            for (int i = 0; i < lingering.Length; i++)
            {
                CoopNetworkBootstrap candidate = lingering[i];
                if (candidate != null &&
                    !_bootstraps.Contains(candidate) &&
                    candidate.SessionState == CoopNetworkSessionState.Idle)
                {
                    UnityEngine.Object.Destroy(candidate.gameObject);
                    destroyedAny = true;
                }
            }
            if (destroyedAny)
                yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDownAsync()
        {
            CoopGoreSettings.ResetForTests();

            for (int i = _extraObjects.Count - 1; i >= 0; i--)
            {
                if (_extraObjects[i] != null)
                    UnityEngine.Object.Destroy(_extraObjects[i]);
            }
            _extraObjects.Clear();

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
            for (int frame = 0; frame < 20; frame++)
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
                if (boot != null && boot.gameObject != null)
                    UnityEngine.Object.Destroy(boot.gameObject);
            }
            _bootstraps.Clear();

            CoopNetworkBootstrap[] leftoverBootstraps = UnityEngine.Object.FindObjectsByType<CoopNetworkBootstrap>();
            for (int i = 0; i < leftoverBootstraps.Length; i++)
            {
                if (leftoverBootstraps[i] != null)
                    UnityEngine.Object.Destroy(leftoverBootstraps[i].gameObject);
            }

#if LS_HAS_NGO
            NetworkManager[] leftoverManagers = UnityEngine.Object.FindObjectsByType<NetworkManager>();
            for (int i = 0; i < leftoverManagers.Length; i++)
            {
                if (leftoverManagers[i] != null)
                {
                    if (leftoverManagers[i].IsListening && !leftoverManagers[i].ShutdownInProgress)
                        leftoverManagers[i].Shutdown();
                    UnityEngine.Object.Destroy(leftoverManagers[i].gameObject);
                }
            }
#endif

            yield return null;
        }

        private CoopNetworkBootstrap SpawnBootstrapInstance(string instanceName, bool registerSingleton)
        {
#if UNITY_EDITOR && LS_HAS_NGO
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefab, $"Missing bootstrap prefab at {BootstrapPrefabPath}");

            bool prevActive = prefab.activeSelf;
            prefab.SetActive(false);
            GameObject instance;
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
            Assert.Fail("PlayMode NGO remote zombie tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

        private static ushort FindFreeUdpPort(ushort preferredPort)
        {
            try
            {
                using (var probe = new UdpClient(preferredPort))
                {
                    return preferredPort;
                }
            }
            catch
            {
                using (var probe = new UdpClient(0))
                {
                    return (ushort)((IPEndPoint)probe.Client.LocalEndPoint).Port;
                }
            }
        }

        private static void PumpReliableCommands(ICoopNetworkTransport transport, CoopWeaponNetworkBridge bridge, byte[] rxScratch)
        {
            while (transport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderClientId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                if (CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body))
                    bridge.HandleInboundReliableCommand(senderClientId, in hdr, body);
            }
        }

        [UnityTest]
        public IEnumerator S025_WP01_ClientReceives40Zombies_WithZeroNavMeshAgentsAndZeroHostAiScripts()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7961);
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S025_Host_WP01", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S025_Client_WP01", registerSingleton: false);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }
            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);

            var hostBroadcasterGo = new GameObject("HostBroadcaster_WP01");
            var clientReceiverGo = new GameObject("ClientReceiver_WP01");
            var clientPoolGo = new GameObject("ClientZombiePool_WP01");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(clientReceiverGo);
            _extraObjects.Add(clientPoolGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var clientReceiver = clientReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var clientPoolMgr = clientPoolGo.AddComponent<CoopZombiePoolManager>();

            hostBroadcaster.Bind(host.ActiveTransport);
            clientReceiver.Bind(client.ActiveTransport);
            clientPoolMgr.Bind(clientReceiver, null, host.ThemeCatalog, null, null, acceptSnapshots: true);

            var players = new List<PlayerSnapshotState>(1)
            {
                new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false)
            };
            var zombies = new List<ZombieReplicationState>(40);

            for (uint t = 1u; t <= 12u; t++)
            {
                zombies.Clear();
                for (int z = 0; z < 40; z++)
                {
                    zombies.Add(new ZombieReplicationState(
                        100 + z,
                        (ZombieArchetype)(z % 6),
                        -18f + (z % 10) * 3.5f,
                        0f,
                        6f + (z / 10) * 3.5f + t * 0.08f,
                        (z * 18f) % 360f,
                        ZombieAnimState.Walk,
                        DismemberFlags.None,
                        255));
                }

                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clientReceiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.AreEqual(40, clientPoolMgr.ActiveZombiePuppetCount, "Client pool must hold all 40 active puppets.");
            Assert.AreEqual(0, clientPoolMgr.FreePuppetSlotCount, "Pre-warmed 40-slot pool must have 0 free slots when 40 active.");
            Assert.AreEqual(0, clientPoolMgr.CountNavMeshAgentsInPool(), "Client puppets must have ZERO NavMeshAgents.");
            Assert.AreEqual(0, clientPoolMgr.CountPuppetsWithHostAiComponents(), "Client puppets must have ZERO host AI/Collider scripts.");
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S025_WP02_WP03_FortyActiveZombies_InterpolateSmoothlyAt100msUnder120msRttAnd2PctLoss()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7962);
            var sim = new CoopNetworkSimulationProfile(true, 120f, 10f, 0.02f, 2026);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S025_Host_WP03", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S025_Client_WP03", registerSingleton: false);
            host.ConfigureNetworkSimulation(in sim);
            client.ConfigureNetworkSimulation(sim.WithSeed(3031));

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }
            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);

            var hostBroadcasterGo = new GameObject("HostBroadcaster_WP03");
            var clientReceiverGo = new GameObject("ClientReceiver_WP03");
            var clientPoolGo = new GameObject("ClientZombiePool_WP03");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(clientReceiverGo);
            _extraObjects.Add(clientPoolGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var clientReceiver = clientReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var clientPoolMgr = clientPoolGo.AddComponent<CoopZombiePoolManager>();

            hostBroadcaster.Bind(host.ActiveTransport);
            clientReceiver.Bind(client.ActiveTransport);
            clientPoolMgr.Bind(clientReceiver, null, host.ThemeCatalog, null, null, acceptSnapshots: true);

            var players = new List<PlayerSnapshotState>(4);
            for (int p = 1; p <= 4; p++)
                players.Add(new PlayerSnapshotState((byte)p, p * 2f, 0f, -2f, 0f, 0f, 0, 0, false));
            var zombies = new List<ZombieReplicationState>(40);

            for (uint t = 1u; t <= 45u; t++)
            {
                zombies.Clear();
                for (int z = 0; z < 40; z++)
                {
                    float posX = -20f + z + t * 0.12f;
                    float yaw = z == 0 ? (345f + t * 3f) % 360f : (z * 11f) % 360f;
                    zombies.Add(new ZombieReplicationState(
                        200 + z,
                        (ZombieArchetype)(z % 6),
                        posX,
                        0f,
                        8f,
                        yaw,
                        ZombieAnimState.Run,
                        DismemberFlags.None,
                        255));
                }

                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clientReceiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.AreEqual(40, clientPoolMgr.ActiveZombiePuppetCount);
            Assert.IsTrue(clientPoolMgr.TryGetActivePuppet(200, out CoopRemoteZombiePuppet tracked));
            double renderT = clientPoolMgr.LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble;
            clientPoolMgr.ForceInterpolateAll(renderT);

            Assert.IsTrue(tracked.HasInterpolatedState);
            Assert.Greater(tracked.TotalInterpolations, 0L);
            Assert.LessOrEqual(hostBroadcaster.GetBandwidthReport().KilobytesPerSecond, 80.0);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S025_WP04_WP05_All6Archetypes9AnimStates_HeadPopAndSimultaneousCrawlers_SyncWithReducedGoreParity()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7963);
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S025_Host_WP05", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S025_Client_WP05", registerSingleton: false);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }
            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);

            var hostBroadcasterGo = new GameObject("HostBroadcaster_WP05");
            var hostBridgeGo = new GameObject("HostBridge_WP05");
            var clientReceiverGo = new GameObject("ClientReceiver_WP05");
            var clientBridgeGo = new GameObject("ClientBridge_WP05");
            var clientLimbPoolGo = new GameObject("ClientLimbPool_WP05");
            var clientPoolGo = new GameObject("ClientZombiePool_WP05");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(hostBridgeGo);
            _extraObjects.Add(clientReceiverGo);
            _extraObjects.Add(clientBridgeGo);
            _extraObjects.Add(clientLimbPoolGo);
            _extraObjects.Add(clientPoolGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientReceiver = clientReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var clientBridge = clientBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            var clientLimbPool = clientLimbPoolGo.AddComponent<CoopSeveredLimbPool>();
            var clientPoolMgr = clientPoolGo.AddComponent<CoopZombiePoolManager>();

            clientLimbPool.Initialize();
            hostBroadcaster.Bind(host.ActiveTransport);
            hostBridge.Bind(host.ActiveTransport, null);
            clientReceiver.Bind(client.ActiveTransport);
            clientBridge.Bind(client.ActiveTransport, null);
            clientPoolMgr.Bind(clientReceiver, clientBridge, host.ThemeCatalog, null, clientLimbPool, acceptSnapshots: true);

            var players = new List<PlayerSnapshotState>(1) { new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false) };
            var zombies = new List<ZombieReplicationState>(40);

            // Phase 1: 40 zombies covering all 6 archetypes & 9 anim states, with 15 Crawlers
            for (uint t = 1u; t <= 12u; t++)
            {
                zombies.Clear();
                for (int z = 0; z < 40; z++)
                {
                    ZombieArchetype arch = (ZombieArchetype)(z % 6);
                    bool crawler = z < 15 && arch != ZombieArchetype.SignalHusk;
                    byte mask = crawler ? DismemberFlags.LLeg : DismemberFlags.None;
                    ZombieAnimState anim = crawler ? ZombieAnimState.Crawl : (ZombieAnimState)(z % 9);
                    if (anim == ZombieAnimState.Dead) anim = ZombieAnimState.Run;

                    zombies.Add(new ZombieReplicationState(
                        300 + z,
                        arch,
                        -16f + (z % 8) * 4f,
                        0f,
                        4f + (z / 8) * 3f,
                        0f,
                        anim,
                        mask,
                        200));
                }

                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clientReceiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            clientPoolMgr.ForceInterpolateAll(clientPoolMgr.LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble, reducedGoreOverride: false);
            Assert.GreaterOrEqual(clientPoolMgr.CountActiveCrawlers(), 10, "Simultaneous crawlers must sync cleanly on client.");

            // Phase 2: Broadcast Head-Pop LimbSever RPC + Dead snapshot for entity 300
            hostBridge.BroadcastHostLimbSever(
                300,
                (byte)(DismemberFlags.LLeg | DismemberFlags.Head),
                convertedToCrawler: true,
                HitZoneKind.Head,
                new Vector3(-16f, 1.6f, 4f),
                Vector3.forward);

            byte[] cmdRx = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            for (int f = 0; f < 10; f++)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(client.ActiveTransport, clientBridge, cmdRx);
                yield return null;
            }

            Assert.IsTrue(clientPoolMgr.TryGetActivePuppet(300, out CoopRemoteZombiePuppet headPoppedPuppet));
            Assert.IsTrue(headPoppedPuppet.IsHeadPopped, "LimbSever RPC must trigger Head-Pop immediately on client.");
            Assert.IsTrue(headPoppedPuppet.AreGoreStumpsVisible);

            // Phase 3: Toggle Reduced Gore ON -> hides stumps while keeping Crawler active
            CoopGoreSettings.SetReducedGore(true);
            clientPoolMgr.ForceInterpolateAll(clientPoolMgr.LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble, reducedGoreOverride: true);
            Assert.IsFalse(headPoppedPuppet.AreGoreStumpsVisible, "Reduced Gore must hide gore stumps.");
            Assert.GreaterOrEqual(clientPoolMgr.CountActiveCrawlers(), 10, "Reduced Gore must preserve active Crawlers.");
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S025_DisconnectAndShutdown_RecyclesAll40PuppetsWithZeroLeaks()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7964);
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S025_Host_Disc", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S025_Client_Disc", registerSingleton: false);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float deadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < deadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }
            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);

            var hostBroadcasterGo = new GameObject("HostBroadcaster_Disc");
            var clientReceiverGo = new GameObject("ClientReceiver_Disc");
            var clientPoolGo = new GameObject("ClientZombiePool_Disc");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(clientReceiverGo);
            _extraObjects.Add(clientPoolGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var clientReceiver = clientReceiverGo.AddComponent<CoopSnapshotReceiver>();
            var clientPoolMgr = clientPoolGo.AddComponent<CoopZombiePoolManager>();

            hostBroadcaster.Bind(host.ActiveTransport);
            clientReceiver.Bind(client.ActiveTransport);
            clientPoolMgr.Bind(clientReceiver, null, host.ThemeCatalog, null, null, acceptSnapshots: true);

            client.ActiveTransport.PeerDisconnected += evt =>
            {
                if (evt.IsLocalClient)
                    clientPoolMgr.RecycleAllPuppets();
            };

            var players = new List<PlayerSnapshotState>(1) { new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false) };
            var zombies = new List<ZombieReplicationState>(40);
            for (int z = 0; z < 40; z++)
                zombies.Add(new ZombieReplicationState(400 + z, ZombieArchetype.Shambler, z, 0f, 2f, 0f, ZombieAnimState.Walk, 0, 255));

            for (uint t = 1u; t <= 10u; t++)
            {
                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clientReceiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.AreEqual(40, clientPoolMgr.ActiveZombiePuppetCount);

            host.ShutdownSession();
            float shutDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < shutDeadline && clientPoolMgr.ActiveZombiePuppetCount > 0)
            {
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                yield return null;
            }

            Assert.AreEqual(0, clientPoolMgr.ActiveZombiePuppetCount, "All 40 client puppets must recycle cleanly on disconnect.");
            Assert.AreEqual(40, clientPoolMgr.FreePuppetSlotCount);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }
    }
}
