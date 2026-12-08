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
    [TestFixture]
    public sealed class CoopSnapshot30HzPlayModeTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            Scene isolated = SceneManager.CreateScene($"S021_Snapshot_30Hz_{++_sceneSeq}");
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
            for (int i = _extraObjects.Count - 1; i >= 0; i--)
            {
                if (_extraObjects[i] != null)
                    UnityEngine.Object.Destroy(_extraObjects[i]);
            }
            _extraObjects.Clear();

            // 1. Shut down non-host bootstrap sessions first
            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null && boot.SessionState != CoopNetworkSessionState.HostRunning)
                    boot.ShutdownSession();
            }

            yield return null;

            // 2. Shut down host bootstrap sessions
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

            // 3. Destroy DontDestroyOnLoad bootstrap objects
            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null)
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
            Assert.Fail("PlayMode snapshot tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

        [UnityTest]
        public IEnumerator WP01_WP02_WP03_HostBroadcaster_Streams531BSnapshotsAt30HzOverLiveNgoUnreliableSequenced()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7921;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S021_Host_WP01", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S021_Client_WP01", registerSingleton: false);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float connectDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < connectDeadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }

            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);
            Assert.GreaterOrEqual(host.ConnectedClientCount, 2);

            var broadcasterGo = new GameObject("S021_Broadcaster_WP01");
            var receiverGo = new GameObject("S021_Receiver_WP01");
            _extraObjects.Add(broadcasterGo);
            _extraObjects.Add(receiverGo);

            var broadcaster = broadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();

            broadcaster.Bind(host.ActiveTransport);
            broadcaster.SetExternalStateCollector((playersOut, zombiesOut) =>
            {
                PopulateSyntheticSquad(playersOut, offset: 0f);
                PopulateSyntheticHorde(zombiesOut, offset: 0f);
            });
            receiver.Bind(client.ActiveTransport);

            var clock = new CoopSimulationTickClock(CoopSnapshotCodec.FixedTickRateHz);
            const int totalFrames = 36;
            for (int frame = 0; frame < totalFrames; frame++)
            {
                clock.BeginFrame(CoopSnapshotCodec.FixedTickStepSeconds);
                while (clock.TryConsumeTick(out uint serverTick))
                {
                    broadcaster.TickBroadcast(serverTick);
                    host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                }
                yield return null;
            }

            for (int drain = 0; drain < 8; drain++)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.GreaterOrEqual(clock.TotalTicksExecuted, 30L, "Clock must execute at least 30 fixed ticks.");
            Assert.GreaterOrEqual(receiver.AcceptedSnapshotCount, 20L,
                "Client CoopSnapshotReceiver must accept >= 20 live 30 Hz snapshots.");
            Assert.AreEqual(531, receiver.LastAcceptedBytes,
                "Accepted snapshot payload size must match exact 531B v2 ceiling.");
            Assert.AreEqual(4, receiver.LatestPlayers.Count);
            Assert.AreEqual(40, receiver.LatestZombies.Count);

            var hostNgo = host.ActiveTransport as NgoTransportAdapter;
            var clientNgo = client.ActiveTransport as NgoTransportAdapter;
            Assert.IsNotNull(hostNgo);
            Assert.IsNotNull(clientNgo);

            Assert.GreaterOrEqual(hostNgo.TotalSnapshotPacketsSent, 25L);
            Assert.GreaterOrEqual(clientNgo.TotalSnapshotPacketsReceived, 20L);
            Assert.AreEqual(0L, clientNgo.RejectedSpoofedSnapshotPackets);
#else
            Assert.Fail("PlayMode snapshot tests require UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP04_ClientSnapshotReceiver_RejectsOutOfOrderAndDuplicateTicks_PreservingLatestLiveNgoState()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7922;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S021_Host_WP04", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S021_Client_WP04", registerSingleton: false);

            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float connectDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < connectDeadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || host.ConnectedClientCount < 2))
            {
                yield return null;
            }

            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, client.SessionState);

            var broadcasterGo = new GameObject("S021_Broadcaster_WP04");
            var receiverGo = new GameObject("S021_Receiver_WP04");
            _extraObjects.Add(broadcasterGo);
            _extraObjects.Add(receiverGo);

            var broadcaster = broadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();
            broadcaster.Bind(host.ActiveTransport);
            receiver.Bind(client.ActiveTransport);

            var playersTick50 = new List<PlayerSnapshotState>(4);
            var zombiesTick50 = new List<ZombieReplicationState>(40);
            PopulateSyntheticSquad(playersTick50, offset: 50f);
            PopulateSyntheticHorde(zombiesTick50, offset: 50f);

            int sent50 = broadcaster.TickBroadcast(50u, playersTick50, zombiesTick50);
            Assert.AreEqual(531, sent50);

            float rx50Deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < rx50Deadline && receiver.LastAcceptedTick < 50u)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.IsTrue(receiver.HasReceivedSnapshot);
            Assert.AreEqual(50u, receiver.LastAcceptedTick);
            Assert.AreEqual(4, receiver.LatestPlayers.Count);
            Assert.AreEqual(40, receiver.LatestZombies.Count);
            float liveTick50Player1X = receiver.LatestPlayers[0].PosX;
            float liveTick50Zombie1X = receiver.LatestZombies[0].PosX;

            var altPlayers = new List<PlayerSnapshotState>(4);
            var altZombies = new List<ZombieReplicationState>(40);
            PopulateSyntheticSquad(altPlayers, offset: -60f);
            PopulateSyntheticHorde(altZombies, offset: -60f);

            byte[] scratch = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];

            CoopSnapshotCodec.EncodeSnapshotWithHealth(50u, altPlayers, altZombies, new Span<byte>(scratch), out int dupLen);
            Assert.AreEqual(
                CoopSnapshotDecodeStatus.RejectedDuplicate,
                receiver.TryIngestRawSnapshot(new ReadOnlySpan<byte>(scratch, 0, dupLen), out _));

            CoopSnapshotCodec.EncodeSnapshotWithHealth(48u, altPlayers, altZombies, new Span<byte>(scratch), out int staleLen);
            Assert.AreEqual(
                CoopSnapshotDecodeStatus.RejectedStale,
                receiver.TryIngestRawSnapshot(new ReadOnlySpan<byte>(scratch, 0, staleLen), out _));

            Assert.AreEqual(
                CoopSnapshotDecodeStatus.Malformed,
                receiver.TryIngestRawSnapshot(new ReadOnlySpan<byte>(scratch, 0, 3), out _));

            Assert.AreEqual(1L, receiver.RejectedDuplicateCount);
            Assert.AreEqual(1L, receiver.RejectedStaleCount);
            Assert.AreEqual(1L, receiver.RejectedMalformedCount);
            Assert.AreEqual(50u, receiver.LastAcceptedTick);
            Assert.AreEqual(liveTick50Player1X, receiver.LatestPlayers[0].PosX,
                "Duplicate/stale/malformed injections must not overwrite live tick 50 player state.");
            Assert.AreEqual(liveTick50Zombie1X, receiver.LatestZombies[0].PosX,
                "Duplicate/stale/malformed injections must not overwrite live tick 50 zombie state.");

            var playersTick51 = new List<PlayerSnapshotState>(4);
            var zombiesTick51 = new List<ZombieReplicationState>(40);
            PopulateSyntheticSquad(playersTick51, offset: 51f);
            PopulateSyntheticHorde(zombiesTick51, offset: 51f);

            broadcaster.TickBroadcast(51u, playersTick51, zombiesTick51);

            float rx51Deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < rx51Deadline && receiver.LastAcceptedTick < 51u)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                client.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                receiver.PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            Assert.AreEqual(51u, receiver.LastAcceptedTick);
#else
            Assert.Fail("PlayMode snapshot tests require UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP06_FourPlayerHostPlusThreeClients_40ZombiesAt30Hz_LiveBandwidthWellBelow80Kbps()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7923;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S021_Host_WP06", registerSingleton: true);
            host.ConfigureHeartbeatSettings(intervalSeconds: 0.25f, timeoutSeconds: 10.0f);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < clients.Length; i++)
            {
                clients[i] = SpawnBootstrapInstance($"S021_Client_{i + 2}_WP06", registerSingleton: false);
                clients[i].ConfigureHeartbeatSettings(intervalSeconds: 0.25f, timeoutSeconds: 10.0f);
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float squadDeadline = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < squadDeadline)
            {
                bool allConnected = host.ConnectedClientCount == 4;
                for (int i = 0; i < clients.Length; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        allConnected = false;
                }
                if (allConnected)
                    break;
                yield return null;
            }

            Assert.AreEqual(4, host.ConnectedClientCount, "Host + 3 Clients (Slots 1..4) must all be connected.");

            var broadcasterGo = new GameObject("S021_Broadcaster_WP06");
            _extraObjects.Add(broadcasterGo);
            var broadcaster = broadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            broadcaster.Bind(host.ActiveTransport);
            broadcaster.SetExternalStateCollector((playersOut, zombiesOut) =>
            {
                PopulateSyntheticSquad(playersOut, offset: 0f);
                PopulateSyntheticHorde(zombiesOut, offset: 0f);
            });

            var receivers = new CoopSnapshotReceiver[3];
            for (int i = 0; i < receivers.Length; i++)
            {
                var rxGo = new GameObject($"S021_Receiver_{i + 2}_WP06");
                _extraObjects.Add(rxGo);
                receivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                receivers[i].Bind(clients[i].ActiveTransport);
            }

            const int streamTicks = 60;
            for (int tick = 1; tick <= streamTicks; tick++)
            {
                broadcaster.TickBroadcast((uint)tick);
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    receivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                }
                yield return null;
            }

            for (int drain = 0; drain < 10; drain++)
            {
                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    receivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                }
                yield return null;
            }

            for (int i = 0; i < receivers.Length; i++)
            {
                Assert.GreaterOrEqual(receivers[i].AcceptedSnapshotCount, 30L,
                    $"Client {i + 2} must accept snapshots during 60-tick 30 Hz broadcast.");
                Assert.AreEqual(531, receivers[i].LastAcceptedBytes);
                Assert.AreEqual(4, receivers[i].LatestPlayers.Count);
                Assert.AreEqual(40, receivers[i].LatestZombies.Count);
            }

            Assert.Less(broadcaster.BandwidthMeter.AverageKilobytesPerSecond, 25.0,
                $"Expected 531B @ 30Hz (~15.56 KB/s) well below 25 KB/s, got {broadcaster.BandwidthMeter.AverageKilobytesPerSecond:F2} KB/s.");
            Assert.IsTrue(broadcaster.BandwidthMeter.Meets80KbpsBudget);
            Assert.IsTrue(host.ActiveTransport.GetTelemetry().Meets80KbpsBudget);
#else
            Assert.Fail("PlayMode snapshot tests require UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S019_S021_MatchController_AutoRebindsLiveBootstrapTransport_AndDrives30HzBroadcaster()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            const ushort port = 7924;
            CoopNetworkBootstrap hostBoot = SpawnBootstrapInstance("S021_Host_S019AutoRebind", registerSingleton: true);
            Assert.IsTrue(hostBoot.StartSoloLoopback());

            var matchGo = new GameObject("S021_MatchController_S019AutoRebind");
            _extraObjects.Add(matchGo);
            var matchController = matchGo.AddComponent<CoopZombieMatchController>();
            yield return null;

            Assert.IsNotNull(matchController.Transport);
            Assert.AreEqual(TransportMode.LocalLoopback, matchController.Transport.Mode);
            Assert.AreSame(hostBoot.ActiveTransport, matchController.Transport);

            Assert.IsTrue(hostBoot.StartCoopHost(port));
            yield return null;

            Assert.IsNotNull(matchController.Transport);
            Assert.AreEqual(TransportMode.UnityNgo, matchController.Transport.Mode,
                "MatchController must auto-rebind to UnityNgo when CoopNetworkBootstrap transitions Solo -> HostRunning.");
            Assert.AreSame(hostBoot.ActiveTransport, matchController.Transport);

            CoopNetworkBootstrap clientBoot = SpawnBootstrapInstance("S021_Client_S019AutoRebind", registerSingleton: false);
            Assert.IsTrue(clientBoot.StartCoopClient("127.0.0.1", port));

            float connectDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < connectDeadline &&
                   (clientBoot.SessionState != CoopNetworkSessionState.ClientConnected || hostBoot.ConnectedClientCount < 2))
            {
                if (clientBoot.ActiveTransport != null)
                    clientBoot.ActiveTransport.Pump(Time.deltaTime);
                yield return null;
            }

            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, clientBoot.SessionState);
            Assert.GreaterOrEqual(hostBoot.ConnectedClientCount, 2);

            var receiverGo = new GameObject("S021_ClientReceiver_S019AutoRebind");
            _extraObjects.Add(receiverGo);
            var clientReceiver = receiverGo.AddComponent<CoopSnapshotReceiver>();
            clientReceiver.Bind(clientBoot.ActiveTransport);

            float streamDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < streamDeadline &&
                   (clientReceiver.AcceptedSnapshotCount < 5L ||
                    matchController.SnapshotBroadcaster.TotalSnapshotsSent < 5L))
            {
                clientBoot.ActiveTransport.Pump(Time.deltaTime);
                clientReceiver.PollIncomingSnapshots(Time.deltaTime);
                yield return null;
            }

            Assert.IsNotNull(matchController.SnapshotBroadcaster);
            Assert.AreSame(hostBoot.ActiveTransport, matchController.Transport);
            Assert.AreEqual(TransportMode.UnityNgo, matchController.Transport.Mode);
            Assert.GreaterOrEqual(matchController.SnapshotBroadcaster.TotalSnapshotsSent, 5L,
                "MatchController must drive SnapshotBroadcaster at 30 Hz after auto-rebind.");
            Assert.GreaterOrEqual(clientReceiver.AcceptedSnapshotCount, 5L,
                "Client CoopSnapshotReceiver must receive snapshots driven by MatchController after auto-rebind.");
            Assert.GreaterOrEqual(clientReceiver.LastAcceptedTick, 1u);
#else
            Assert.Fail("PlayMode snapshot tests require UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        private static void PopulateSyntheticSquad(List<PlayerSnapshotState> playersOut, float offset)
        {
            playersOut.Clear();
            for (int p = 1; p <= 4; p++)
            {
                playersOut.Add(new PlayerSnapshotState(
                    slot: (byte)p,
                    posX: offset + p * 3f,
                    posY: 0.25f,
                    posZ: -p * 2f,
                    yawDeg: (p * 45f) % 360f,
                    pitchDeg: -5f,
                    stance: (byte)(p % 4),
                    activeWeaponSlot: (byte)(p % 3),
                    isDowned: p == 4));
            }
        }

        private static void PopulateSyntheticHorde(List<ZombieReplicationState> zombiesOut, float offset)
        {
            zombiesOut.Clear();
            for (int z = 1; z <= 40; z++)
            {
                zombiesOut.Add(new ZombieReplicationState(
                    entityId: z,
                    archetype: (ZombieArchetype)(z % 6),
                    posX: offset + (z - 20) * 1.8f,
                    posY: 0f,
                    posZ: (z % 6) * 3f,
                    yawDeg: (z * 13f) % 360f,
                    animState: ZombieAnimState.Run,
                    dismemberMask: (byte)(z % 16),
                    healthRatioByte: (byte)(140 + (z % 115))));
            }
        }
    }
}
