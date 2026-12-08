using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
    /// <summary>
    /// Production Bucket C Verification Suite (S025-T04):
    /// Live 4-Player (1 Host + 3 Clients) Unity NGO 2.12.0 stress verification under
    /// 150 ms RTT, 15 ms jitter, and 2% packet loss driving 40 active remote zombie puppets
    /// across all 3 client instances with 0 NavMeshAgents, smooth 100ms interpolation,
    /// 9-state Animator + 6-archetype variants, simultaneous Head-Pop &amp; Crawlers + LimbSever RPC,
    /// ReducedGore parity, and <= 80 KB/s bandwidth ceiling.
    /// </summary>
    [TestFixture]
    public sealed class CoopRemoteZombieBucketC4PStressTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string TelemetryOutputRelativePath = "Docs/06_Implementation_Records/S025_Remote_Zombie_40_Interpolation_and_Gore_Sync/Evidence/S025_BucketC_4P_Telemetry.json";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopGoreSettings.ResetForTests();

            Scene isolated = SceneManager.CreateScene($"S025_BucketC_{++_sceneSeq}");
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
            Assert.Fail("Bucket C 4P NGO zombie tests require UNITY_EDITOR and LS_HAS_NGO.");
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
        public IEnumerator BucketC_4P_LiveNGO_40ActiveZombies_150msRtt2PctLoss_SmoothSyncUnder80KBps()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7971);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCHighLatency.WithSeed(4040);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S025_BucketC_Host", registerSingleton: true);
            host.ConfigureNetworkSimulation(in sim);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < 3; i++)
            {
                clients[i] = SpawnBootstrapInstance($"S025_BucketC_Client_{i + 2}", registerSingleton: false);
                clients[i].ConfigureNetworkSimulation(sim.WithSeed(4100 + i));
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == 4;
                for (int i = 0; i < 3; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        ready = false;
                }
                if (ready) break;
                yield return null;
            }
            Assert.AreEqual(4, host.ConnectedClientCount);

            var hostBroadcasterGo = new GameObject("BucketC_HostBroadcaster");
            _extraObjects.Add(hostBroadcasterGo);
            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            hostBroadcaster.Bind(host.ActiveTransport);

            var clientReceivers = new CoopSnapshotReceiver[3];
            var clientPools = new CoopZombiePoolManager[3];
            var clientSlots = new byte[3];
            for (int i = 0; i < 3; i++)
            {
                clientSlots[i] = (byte)clients[i].ActiveTransport.LocalPlayerSlot;

                var rxGo = new GameObject($"BucketC_Rx_P{clientSlots[i]}");
                var poolGo = new GameObject($"BucketC_ZPool_P{clientSlots[i]}");
                _extraObjects.Add(rxGo);
                _extraObjects.Add(poolGo);

                clientReceivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                clientPools[i] = poolGo.AddComponent<CoopZombiePoolManager>();

                clientReceivers[i].Bind(clients[i].ActiveTransport);
                clientPools[i].Bind(clientReceivers[i], null, host.ThemeCatalog, null, null, acceptSnapshots: true);
            }

            var players = new List<PlayerSnapshotState>(4);
            var zombies = new List<ZombieReplicationState>(40);

            for (uint t = 1u; t <= 45u; t++)
            {
                players.Clear();
                for (int p = 1; p <= 4; p++)
                    players.Add(new PlayerSnapshotState((byte)p, p * 2f, 0f, -3f, (t * 4f) % 360f, 0f, 1, (byte)(p % 4), false));

                zombies.Clear();
                for (int z = 0; z < 40; z++)
                {
                    zombies.Add(new ZombieReplicationState(
                        600 + z,
                        (ZombieArchetype)(z % 6),
                        -20f + z + t * 0.1f,
                        0f,
                        8f,
                        (z * 17f + t * 2f) % 360f,
                        (ZombieAnimState)(z % 9 == (int)ZombieAnimState.Dead ? (int)ZombieAnimState.Run : z % 9),
                        DismemberFlags.None,
                        255));
                }

                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                for (int i = 0; i < 3; i++)
                {
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    clientReceivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                }

                yield return null;
            }

            BandwidthTelemetryReport hostBw = hostBroadcaster.GetBandwidthReport();
            Assert.LessOrEqual(hostBw.KilobytesPerSecond, 80.0, "4P + 40Z 531B snapshots must stay under 80 KB/s.");
            Assert.AreEqual(531, hostBroadcaster.LastBytesWritten, "4P + 40Z snapshot must be exact 531 bytes.");

            for (int i = 0; i < 3; i++)
            {
                Assert.Greater(clientReceivers[i].AcceptedSnapshotCount, 15L);
                Assert.AreEqual(40, clientPools[i].ActiveZombiePuppetCount, $"Client P{clientSlots[i]} must manage 40 zombies.");
                Assert.AreEqual(0, clientPools[i].CountNavMeshAgentsInPool());
                Assert.AreEqual(0, clientPools[i].CountPuppetsWithHostAiComponents());

                double renderTime = clientPools[i].LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble;
                clientPools[i].ForceInterpolateAll(renderTime);
                Assert.IsTrue(clientPools[i].TryGetActivePuppet(600, out CoopRemoteZombiePuppet sample));
                Assert.IsTrue(sample.HasInterpolatedState);
            }

            long totalDropped = host.ActiveTransport.GetTelemetry().TotalPacketsDropped;
            for (int i = 0; i < 3; i++)
                totalDropped += clients[i].ActiveTransport.GetTelemetry().TotalPacketsDropped;

            WriteBucketCTelemetryReceipt(hostBw.KilobytesPerSecond, totalDropped, clientSlots, clientReceivers, clientPools);
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator BucketC_4P_LiveNGO_SimultaneousHeadPopAndCrawlers_WithLimbSeverRpcAndReducedGoreToggle()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7972);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(4200);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S025_BucketC_GoreHost", registerSingleton: true);
            host.ConfigureNetworkSimulation(in sim);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < 3; i++)
            {
                clients[i] = SpawnBootstrapInstance($"S025_BucketC_GoreClient_{i + 2}", registerSingleton: false);
                clients[i].ConfigureNetworkSimulation(sim.WithSeed(4300 + i));
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == 4;
                for (int i = 0; i < 3; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        ready = false;
                }
                if (ready) break;
                yield return null;
            }
            Assert.AreEqual(4, host.ConnectedClientCount);

            var hostBroadcasterGo = new GameObject("BucketC_GoreBroadcaster");
            var hostBridgeGo = new GameObject("BucketC_GoreHostBridge");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(hostBridgeGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            hostBroadcaster.Bind(host.ActiveTransport);
            hostBridge.Bind(host.ActiveTransport, null);

            var clientReceivers = new CoopSnapshotReceiver[3];
            var clientBridges = new CoopWeaponNetworkBridge[3];
            var clientPools = new CoopZombiePoolManager[3];

            var limbPoolGo = new GameObject("BucketC_GoreLimbPool");
            _extraObjects.Add(limbPoolGo);
            var limbPool = limbPoolGo.AddComponent<CoopSeveredLimbPool>();
            limbPool.Initialize();

            for (int i = 0; i < 3; i++)
            {
                var rxGo = new GameObject($"BucketC_GoreRx_{i}");
                var brGo = new GameObject($"BucketC_GoreBridge_{i}");
                var poolGo = new GameObject($"BucketC_GoreZPool_{i}");
                _extraObjects.Add(rxGo);
                _extraObjects.Add(brGo);
                _extraObjects.Add(poolGo);

                clientReceivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                clientBridges[i] = brGo.AddComponent<CoopWeaponNetworkBridge>();
                clientPools[i] = poolGo.AddComponent<CoopZombiePoolManager>();

                clientReceivers[i].Bind(clients[i].ActiveTransport);
                clientBridges[i].Bind(clients[i].ActiveTransport, null);
                clientPools[i].Bind(clientReceivers[i], clientBridges[i], host.ThemeCatalog, null, limbPool, acceptSnapshots: true);
            }

            var players = new List<PlayerSnapshotState>(1) { new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false) };
            var zombies = new List<ZombieReplicationState>(40);

            for (uint t = 1u; t <= 16u; t++)
            {
                zombies.Clear();
                for (int z = 0; z < 40; z++)
                {
                    ZombieArchetype arch = (ZombieArchetype)(z % 6);
                    bool isCrawler = z < 20 && arch != ZombieArchetype.SignalHusk;
                    byte mask = isCrawler ? DismemberFlags.LLeg : DismemberFlags.None;
                    ZombieAnimState anim = isCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Run;
                    zombies.Add(new ZombieReplicationState(700 + z, arch, z - 20f, 0f, 5f, 0f, anim, mask, 180));
                }

                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                for (int i = 0; i < 3; i++)
                {
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    clientReceivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                }
                yield return null;
            }

            hostBridge.BroadcastHostLimbSever(
                700,
                (byte)(DismemberFlags.LLeg | DismemberFlags.Head),
                convertedToCrawler: true,
                HitZoneKind.Head,
                new Vector3(-20f, 1.6f, 5f),
                Vector3.forward);

            byte[] cmdRx = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            for (int f = 0; f < 16; f++)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                for (int i = 0; i < 3; i++)
                {
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    PumpReliableCommands(clients[i].ActiveTransport, clientBridges[i], cmdRx);
                }
                yield return null;
            }

            for (int i = 0; i < 3; i++)
            {
                clientPools[i].ForceInterpolateAll(clientPools[i].LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble, reducedGoreOverride: false);
                Assert.GreaterOrEqual(clientPools[i].CountActiveCrawlers(), 15);
                Assert.IsTrue(clientPools[i].TryGetActivePuppet(700, out CoopRemoteZombiePuppet headPopped));
                Assert.IsTrue(headPopped.IsHeadPopped);
            }

            CoopGoreSettings.SetReducedGore(true);
            for (int i = 0; i < 3; i++)
            {
                clientPools[i].ForceInterpolateAll(clientPools[i].LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble, reducedGoreOverride: true);
                Assert.IsTrue(clientPools[i].TryGetActivePuppet(700, out CoopRemoteZombiePuppet p));
                Assert.IsFalse(p.AreGoreStumpsVisible);
                Assert.GreaterOrEqual(clientPools[i].CountActiveCrawlers(), 15);
            }
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator BucketC_4P_LiveNGO_MidMatchClientDisconnect_Recycles40PuppetsCleanlyWithoutHostDisruption()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7973);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(4500);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S025_BucketC_DiscHost", registerSingleton: true);
            host.ConfigureHeartbeatSettings(0.25f, 12.0f);
            host.ConfigureNetworkSimulation(in sim);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < 3; i++)
            {
                clients[i] = SpawnBootstrapInstance($"S025_BucketC_DiscClient_{i + 2}", registerSingleton: false);
                clients[i].ConfigureHeartbeatSettings(0.25f, 12.0f);
                clients[i].ConfigureNetworkSimulation(sim.WithSeed(4600 + i));
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == 4;
                for (int i = 0; i < 3; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        ready = false;
                }
                if (ready) break;
                yield return null;
            }
            Assert.AreEqual(4, host.ConnectedClientCount);

            var hostBroadcasterGo = new GameObject("BucketC_DiscBroadcaster");
            _extraObjects.Add(hostBroadcasterGo);
            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            hostBroadcaster.Bind(host.ActiveTransport);

            var clientReceivers = new CoopSnapshotReceiver[3];
            var clientPools = new CoopZombiePoolManager[3];
            for (int i = 0; i < 3; i++)
            {
                var rxGo = new GameObject($"BucketC_DiscRx_{i}");
                var poolGo = new GameObject($"BucketC_DiscZPool_{i}");
                _extraObjects.Add(rxGo);
                _extraObjects.Add(poolGo);

                clientReceivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                clientPools[i] = poolGo.AddComponent<CoopZombiePoolManager>();
                clientReceivers[i].Bind(clients[i].ActiveTransport);
                clientPools[i].Bind(clientReceivers[i], null, host.ThemeCatalog, null, null, acceptSnapshots: true);

                int idx = i;
                clients[i].SessionStateChanged += nextState =>
                {
                    if (nextState == CoopNetworkSessionState.Idle)
                        clientPools[idx].RecycleAllPuppets();
                };
                clients[i].ActiveTransport.PeerDisconnected += evt =>
                {
                    if (evt.IsLocalClient)
                        clientPools[idx].RecycleAllPuppets();
                };
            }

            var players = new List<PlayerSnapshotState>(1) { new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false) };
            var zombies = new List<ZombieReplicationState>(40);
            for (int z = 0; z < 40; z++)
                zombies.Add(new ZombieReplicationState(800 + z, ZombieArchetype.Runner, z - 20f, 0f, 4f, 0f, ZombieAnimState.Run, 0, 255));

            for (uint t = 1u; t <= 16u; t++)
            {
                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                for (int i = 0; i < 3; i++)
                {
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    clientReceivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                }
                yield return null;
            }

            for (int i = 0; i < 3; i++)
                Assert.AreEqual(40, clientPools[i].ActiveZombiePuppetCount);

            // Drop client 1 mid-match
            clients[1].ShutdownSession();
            for (uint t = 17u; t <= 26u; t++)
            {
                hostBroadcaster.TickBroadcast(t, players, zombies);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clients[0].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clientReceivers[0].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                clients[2].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                clientReceivers[2].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.AreEqual(0, clientPools[1].ActiveZombiePuppetCount, "Disconnected client pool must recycle all 40 puppets.");
            Assert.AreEqual(40, clientPools[0].ActiveZombiePuppetCount, "Remaining client 0 must keep syncing 40 zombies.");
            Assert.AreEqual(40, clientPools[2].ActiveZombiePuppetCount, "Remaining client 2 must keep syncing 40 zombies.");
#else
            Assert.Inconclusive("Requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        private static void WriteBucketCTelemetryReceipt(
            double hostKbps,
            long totalSimulatedDrops,
            byte[] clientSlots,
            CoopSnapshotReceiver[] clientReceivers,
            CoopZombiePoolManager[] clientPools)
        {
            string fullPath = Path.Combine(Directory.GetCurrentDirectory(), TelemetryOutputRelativePath);
            string dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            string json = string.Format(
                CultureInfo.InvariantCulture,
                "{{\n" +
                "  \"sprint\": \"S025\",\n" +
                "  \"testId\": \"S025-T04\",\n" +
                "  \"simRttMs\": 150,\n" +
                "  \"simJitterMs\": 15,\n" +
                "  \"simPacketLossPct\": 2.0,\n" +
                "  \"hostBandwidthKBps\": {0:F2},\n" +
                "  \"budgetCeilingKBps\": 80.0,\n" +
                "  \"simulatedPacketsDropped\": {1},\n" +
                "  \"clients\": [\n" +
                "    {{ \"slot\": {2}, \"acceptedSnapshots\": {3}, \"lastBytes\": {4}, \"activeZombies\": {5} }},\n" +
                "    {{ \"slot\": {6}, \"acceptedSnapshots\": {7}, \"lastBytes\": {8}, \"activeZombies\": {9} }},\n" +
                "    {{ \"slot\": {10}, \"acceptedSnapshots\": {11}, \"lastBytes\": {12}, \"activeZombies\": {13} }}\n" +
                "  ]\n" +
                "}}\n",
                hostKbps,
                totalSimulatedDrops,
                clientSlots[0], clientReceivers[0].AcceptedSnapshotCount, clientReceivers[0].LastAcceptedBytes, clientPools[0].ActiveZombiePuppetCount,
                clientSlots[1], clientReceivers[1].AcceptedSnapshotCount, clientReceivers[1].LastAcceptedBytes, clientPools[1].ActiveZombiePuppetCount,
                clientSlots[2], clientReceivers[2].AcceptedSnapshotCount, clientReceivers[2].LastAcceptedBytes, clientPools[2].ActiveZombiePuppetCount);

            File.WriteAllText(fullPath, json);
        }
    }
}
