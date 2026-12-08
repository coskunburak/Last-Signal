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
    public sealed class CoopTransportParityPlayModeTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();
#if LS_HAS_NGO
        private readonly List<NgoTransportAdapter> _rawAdapters = new List<NgoTransportAdapter>();
        private readonly List<NetworkManager> _rawNetworkManagers = new List<NetworkManager>();
#endif

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            Scene isolated = SceneManager.CreateScene($"S020_Transport_Parity_{++_sceneSeq}");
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

            // NetworkManager.Awake() moves root CoopNetworkBootstrap GameObjects into DontDestroyOnLoad.
            // Destroy any idle CoopNetworkBootstrap left behind by prior scene tests before spawning S020 instances.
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

#if LS_HAS_NGO
            // 1. Shut down non-host raw adapters first, then host raw adapters
            for (int i = _rawAdapters.Count - 1; i >= 0; i--)
            {
                if (_rawAdapters[i] != null && !_rawAdapters[i].IsHost)
                    _rawAdapters[i].Disconnect();
            }
#endif

            // 2. Shut down non-host bootstrap sessions first
            for (int i = _bootstraps.Count - 1; i >= 0; i--)
            {
                CoopNetworkBootstrap boot = _bootstraps[i];
                if (boot != null && boot.SessionState != CoopNetworkSessionState.HostRunning)
                    boot.ShutdownSession();
            }

            yield return null;

#if LS_HAS_NGO
            for (int i = _rawAdapters.Count - 1; i >= 0; i--)
            {
                if (_rawAdapters[i] != null)
                    _rawAdapters[i].Disconnect();
            }
            _rawAdapters.Clear();
#endif

            // 3. Shut down host bootstrap sessions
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
                {
                    for (int i = 0; i < _rawNetworkManagers.Count; i++)
                    {
                        NetworkManager nm = _rawNetworkManagers[i];
                        if (nm != null && (nm.IsListening || nm.ShutdownInProgress))
                        {
                            anyBusy = true;
                            break;
                        }
                    }
                }
                if (!anyBusy)
                    break;
                yield return null;
            }

            for (int i = _rawNetworkManagers.Count - 1; i >= 0; i--)
            {
                if (_rawNetworkManagers[i] != null)
                    UnityEngine.Object.Destroy(_rawNetworkManagers[i].gameObject);
            }
            _rawNetworkManagers.Clear();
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
            Assert.Fail("PlayMode parity tests require UNITY_EDITOR and LS_HAS_NGO.");
            return null;
#endif
        }

#if UNITY_EDITOR && LS_HAS_NGO
        private (NetworkManager nm, UnityTransport utp) SpawnRawNgoInstance(string instanceName)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefab, $"Missing prefab at {BootstrapPrefabPath}.");
            var prefabBoot = prefab.GetComponent<CoopNetworkBootstrap>();
            Assert.IsNotNull(prefabBoot);

            var go = new GameObject(instanceName);
            go.SetActive(false);
            var nm = go.AddComponent<NetworkManager>();
            var utp = go.AddComponent<UnityTransport>();

            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = utp,
                ProtocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion,
                TickRate = 30u,
                ConnectionApproval = true,
                ForceSamePrefabs = true,
                EnableSceneManagement = false,
                PlayerPrefab = prefabBoot.PlayerPrefab
            };

            if (prefabBoot.NetworkPrefabsList != null)
                nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabBoot.NetworkPrefabsList);

            go.SetActive(true);
            _rawNetworkManagers.Add(nm);
            return (nm, utp);
        }
#endif

        [UnityTest]
        public IEnumerator WP01_NgoTransportAdapter_CustomMessaging_RoundTrips531BSnapshotAndReliableCommandOverLiveUdp()
        {
#if LS_HAS_NGO
            const ushort port = 7911;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S020_Host_WP01", registerSingleton: true);
            CoopNetworkBootstrap client = SpawnBootstrapInstance("S020_Client_WP01", registerSingleton: false);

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
            Assert.IsNotNull(host.ActiveTransport);
            Assert.IsNotNull(client.ActiveTransport);
            Assert.AreEqual(TransportMode.UnityNgo, host.ActiveTransport.Mode);

            var players = new List<PlayerSnapshotState>(4);
            for (int p = 1; p <= 4; p++)
                players.Add(new PlayerSnapshotState((byte)p, p * 4f - 8f, 0.25f, p * 2f - 4f, p * 45f, -5f, 0, 1, p == 4));

            var zombies = new List<ZombieReplicationState>(40);
            for (int z = 1; z <= 40; z++)
                zombies.Add(new ZombieReplicationState(z, (ZombieArchetype)(z % 6), (z - 20) * 2.5f, 0f, (z % 5) * 4f, (z * 11f) % 360f, ZombieAnimState.Run, (byte)(z % 16), 220));

            byte[] rawSnapshotTx = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(420, players, zombies, rawSnapshotTx, out int writtenSnap);
            Assert.AreEqual(531, writtenSnap, "4P + 40 zombies snapshot must equal exact 531B ceiling.");

            var decodedPlayers = new List<PlayerSnapshotState>(4);
            var decodedZombies = new List<ZombieReplicationState>(40);
            bool clientDecoded = false;

            for (int tick = 0; tick < 10 && !clientDecoded; tick++)
            {
                host.ActiveTransport.BroadcastSnapshot(420 + tick, players, zombies);
                host.ActiveTransport.Pump(1f / 30f);
                client.ActiveTransport.Pump(1f / 30f);
                yield return null;

                if (client.ActiveTransport.TryDequeueReceivedSnapshot(out int serverTick, decodedPlayers, decodedZombies))
                {
                    Assert.GreaterOrEqual(serverTick, 420);
                    Assert.AreEqual(4, decodedPlayers.Count);
                    Assert.AreEqual(40, decodedZombies.Count);
                    Assert.IsTrue(decodedPlayers[3].IsDowned);
                    clientDecoded = true;
                }
            }
            Assert.IsTrue(clientDecoded, "Client NgoTransportAdapter must decode 531B CustomMessagingManager snapshot over UDP.");

            byte[] cmdTx = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            byte[] spendBody = new byte[4];
            CoopTransportFrameCodec.EncodeEscrowSpendBody(250, spendBody, out int bodyLen);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.EscrowSpend,
                playerSlot: 2,
                sequence: 9001L,
                new ReadOnlySpan<byte>(spendBody, 0, bodyLen),
                cmdTx,
                out int cmdLen);

            client.ActiveTransport.SendReliableCommand(new ReadOnlySpan<byte>(cmdTx, 0, cmdLen));

            byte[] cmdRx = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            bool hostReceivedCmd = false;
            float cmdDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < cmdDeadline && !hostReceivedCmd)
            {
                if (host.ActiveTransport.TryDequeueReliableCommand(cmdRx, out int readBytes, out ulong senderClientId))
                {
                    Assert.AreEqual(client.NetworkManager.LocalClientId, senderClientId);
                    Assert.IsTrue(CoopTransportFrameCodec.TryDecodeCommandEnvelope(
                        new ReadOnlySpan<byte>(cmdRx, 0, readBytes),
                        out CoopTransportCommandHeader header,
                        out ReadOnlySpan<byte> rxBody));
                    Assert.AreEqual(CoopReliableCommandKind.EscrowSpend, header.Kind);
                    Assert.AreEqual(2, header.PlayerSlot);
                    Assert.AreEqual(9001L, header.CommandSequence);
                    Assert.IsTrue(CoopTransportFrameCodec.TryDecodeEscrowSpendBody(rxBody, out int amountSp));
                    Assert.AreEqual(250, amountSp);
                    hostReceivedCmd = true;
                    break;
                }
                yield return null;
            }
            Assert.IsTrue(hostReceivedCmd, "Host NgoTransportAdapter must receive reliable command via CustomMessagingManager.");

            BandwidthTelemetryReport hostTelemetry = host.ActiveTransport.GetTelemetry();
            Assert.IsTrue(hostTelemetry.Meets80KbpsBudget,
                $"Host bandwidth {hostTelemetry.KilobytesPerSecond:F2} KB/s exceeded 80 KB/s ceiling.");
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP02_LocalLoopbackSolo_ZeroSocketPathMatchesNgoGameplayCommandParity()
        {
#if LS_HAS_NGO
            const ushort port = 7912;

            // 1. Solo Loopback Path (Zero Sockets)
            CoopNetworkBootstrap soloBoot = SpawnBootstrapInstance("S020_Solo_WP02", registerSingleton: true);
            Assert.IsTrue(soloBoot.StartSoloLoopback());
            Assert.IsFalse(soloBoot.NetworkManager.IsListening, "Solo loopback must keep NGO sockets closed.");

            var soloCatalog = BalanceCatalog.CreateDefaultV2();
            var soloEscrow = new CoopEconomyEscrow(soloCatalog);
            var soloWave = new WaveDirectorDomain(soloCatalog, playerCount: 1);
            soloWave.StartMatch(1);
            var soloSession = new CoopTransportParitySession(soloBoot.ActiveTransport, soloEscrow, soloWave);

            Assert.IsTrue(soloSession.SubmitEscrowSpend(1, 501L, 150));
            Assert.IsTrue(soloSession.SubmitEscrowSpend(1, 501L, 150)); // duplicate CommandId
            soloSession.Tick(1f / 30f, 1, null, null);
            soloSession.Dispose();
            Assert.AreEqual(350, soloEscrow.GetPlayer(new MatchPlayerId(1)).SignalPoints);
            Assert.AreEqual(1, soloSession.ProcessedCommandCount);
            Assert.AreEqual(1, soloSession.DuplicateCommandsRejected);

            soloBoot.ShutdownSession();
            yield return null;

            // 2. Live NGO Host Path executing identical CoopTransportParitySession sequence
            CoopNetworkBootstrap ngoHost = SpawnBootstrapInstance("S020_NgoHost_WP02", registerSingleton: false);
            Assert.IsTrue(ngoHost.StartCoopHost(port));
            yield return null;

            var ngoCatalog = BalanceCatalog.CreateDefaultV2();
            var ngoEscrow = new CoopEconomyEscrow(ngoCatalog);
            var ngoWave = new WaveDirectorDomain(ngoCatalog, playerCount: 1);
            ngoWave.StartMatch(1);
            var ngoSession = new CoopTransportParitySession(ngoHost.ActiveTransport, ngoEscrow, ngoWave);

            Assert.IsTrue(ngoSession.SubmitEscrowSpend(1, 501L, 150));
            Assert.IsTrue(ngoSession.SubmitEscrowSpend(1, 501L, 150)); // duplicate CommandId
            ngoSession.Tick(1f / 30f, 1, null, null);
            ngoSession.Dispose();

            Assert.AreEqual(
                soloEscrow.GetPlayer(new MatchPlayerId(1)).SignalPoints,
                ngoEscrow.GetPlayer(new MatchPlayerId(1)).SignalPoints,
                "Solo Loopback and NGO Host must yield identical SP ledger balances.");
            Assert.AreEqual(soloSession.ProcessedCommandCount, ngoSession.ProcessedCommandCount);
            Assert.AreEqual(soloSession.DuplicateCommandsRejected, ngoSession.DuplicateCommandsRejected);
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP03_StandaloneNgoTransportAdapter_ConnectionApproval_EnforcesBuildVersionAndMaxFourSlots()
        {
#if LS_HAS_NGO
            const ushort port = 7913;
            string checksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

            (NetworkManager hostNm, UnityTransport hostUtp) = SpawnRawNgoInstance("S020_RawHost_WP03");
            hostUtp.SetConnectionData(true, "127.0.0.1", port, "0.0.0.0");
            hostNm.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(
                    CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    CoopConnectionApprovalCodec.DefaultBuildTag,
                    checksum,
                    "RawHost"));

            var hostAdapter = new NgoTransportAdapter(
                hostNm,
                approvalEvaluator: null,
                waveProvider: () => 1,
                heartbeatIntervalSeconds: 1.0f,
                heartbeatTimeoutSeconds: 10.0f,
                bindApprovalCallbackWhenUnset: true);
            _rawAdapters.Add(hostAdapter);

            var rejectedReasons = new List<string>();
            hostAdapter.PeerRejected += evt => rejectedReasons.Add(evt.DetailReason);

            hostAdapter.StartHost();
            Assert.IsTrue(hostAdapter.IsHost);
            Assert.IsTrue(hostAdapter.IsConnected);
            yield return null;

            // 1. Mismatched BuildTag must be rejected by NgoTransportAdapter's standalone approval callback
            (NetworkManager badTagNm, UnityTransport badTagUtp) = SpawnRawNgoInstance("S020_RawBadTag_WP03");
            badTagUtp.SetConnectionData(true, "127.0.0.1", port);
            badTagNm.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(
                    CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    "WRONG-BUILD-TAG",
                    checksum,
                    "BadTag"));
            var badTagAdapter = new NgoTransportAdapter(badTagNm, null, null, 1.0f, 10.0f, bindApprovalCallbackWhenUnset: false);
            _rawAdapters.Add(badTagAdapter);
            badTagAdapter.StartClient("127.0.0.1");

            float rejectDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < rejectDeadline && rejectedReasons.Count < 1)
                yield return null;

            Assert.GreaterOrEqual(rejectedReasons.Count, 1);
            Assert.IsTrue(rejectedReasons[0].StartsWith("ProtocolMismatch:", StringComparison.Ordinal),
                $"Expected ProtocolMismatch rejection, got: {rejectedReasons[0]}");
            badTagAdapter.Disconnect();
            yield return null;

            // 2. Connect 3 valid clients -> full 4P squad (Host + 3 Clients)
            var validAdapters = new NgoTransportAdapter[3];
            for (int i = 0; i < validAdapters.Length; i++)
            {
                (NetworkManager cNm, UnityTransport cUtp) = SpawnRawNgoInstance($"S020_RawClient_{i + 2}_WP03");
                cUtp.SetConnectionData(true, "127.0.0.1", port);
                cNm.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(
                    new CoopConnectionApprovalPayload(
                        CoopConnectionApprovalCodec.CurrentProtocolVersion,
                        CoopConnectionApprovalCodec.DefaultBuildTag,
                        checksum,
                        $"Client_{i + 2}"));
                validAdapters[i] = new NgoTransportAdapter(cNm, null, null, 1.0f, 10.0f, bindApprovalCallbackWhenUnset: false);
                _rawAdapters.Add(validAdapters[i]);
                validAdapters[i].StartClient("127.0.0.1");
            }

            float squadDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < squadDeadline && hostNm.ConnectedClientsIds.Count < 4)
            {
                hostAdapter.Pump(0.033f);
                yield return null;
            }
            hostAdapter.Pump(0.033f);
            Assert.AreEqual(4, hostAdapter.ConnectedPlayerCount);

            // 3. 5th client must be rejected as MatchFull
            (NetworkManager fifthNm, UnityTransport fifthUtp) = SpawnRawNgoInstance("S020_RawFifth_WP03");
            fifthUtp.SetConnectionData(true, "127.0.0.1", port);
            fifthNm.NetworkConfig.ConnectionData = CoopConnectionApprovalCodec.Encode(
                new CoopConnectionApprovalPayload(
                    CoopConnectionApprovalCodec.CurrentProtocolVersion,
                    CoopConnectionApprovalCodec.DefaultBuildTag,
                    checksum,
                    "Fifth"));
            var fifthAdapter = new NgoTransportAdapter(fifthNm, null, null, 1.0f, 10.0f, bindApprovalCallbackWhenUnset: false);
            _rawAdapters.Add(fifthAdapter);
            fifthAdapter.StartClient("127.0.0.1");

            float fifthDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < fifthDeadline && rejectedReasons.Count < 2)
                yield return null;

            Assert.GreaterOrEqual(rejectedReasons.Count, 2);
            Assert.AreEqual("MatchFull", rejectedReasons[1]);
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP04_DisconnectAndHeartbeatTimeout_ForwardCleanlyToMatchControllerWithZeroExceptions()
        {
#if LS_HAS_NGO
            const ushort port = 7914;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S020_Host_WP04", registerSingleton: true);
            host.ConfigureHeartbeatSettings(intervalSeconds: 0.10f, timeoutSeconds: 0.45f);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var matchGo = new GameObject("S020_MatchController_WP04");
            _extraObjects.Add(matchGo);
            var matchController = matchGo.AddComponent<CoopZombieMatchController>();
            yield return null; // allow Start() to initialize WaveDirector into Intermission

            Assert.AreSame(host.ActiveTransport, matchController.Transport,
                "MatchController must adopt active Host CoopNetworkBootstrap.ActiveTransport.");

            matchController.WaveDirector.BeginNextWave();
            Assert.AreEqual(1, matchController.WaveDirector.PlayerCount);

            CoopNetworkBootstrap client = SpawnBootstrapInstance("S020_Client_WP04", registerSingleton: false);
            client.ConfigureHeartbeatSettings(intervalSeconds: 0.08f, timeoutSeconds: 5.0f);
            Assert.IsTrue(client.StartCoopClient("127.0.0.1", port));

            float connectDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < connectDeadline &&
                   (client.SessionState != CoopNetworkSessionState.ClientConnected || matchController.ConnectedRemotePeerCount < 1))
            {
                if (client.ActiveTransport != null && client.SessionState == CoopNetworkSessionState.ClientConnected)
                    client.ActiveTransport.Pump(0.033f);
                yield return null;
            }

            Assert.AreEqual(1, matchController.ConnectedRemotePeerCount);
            Assert.AreEqual(2, matchController.WaveDirector.PlayerCount);

            // Pause client.ActiveTransport.Pump(...) while MatchController continues pumping Host at 30Hz -> triggers HeartbeatTimeout
            CoopTransportPeerEvent? observedDisconnect = null;
            matchController.PlayerPeerDisconnected += evt => observedDisconnect = evt;

            float timeoutDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < timeoutDeadline && !observedDisconnect.HasValue)
                yield return null;

            Assert.IsTrue(observedDisconnect.HasValue,
                "MatchController must receive PlayerPeerDisconnected when remote client stops sending heartbeats.");
            Assert.AreEqual(CoopDisconnectReason.HeartbeatTimeout, observedDisconnect.Value.DisconnectReason);
            Assert.GreaterOrEqual(matchController.TotalDisconnectEventsHandled, 1);
            Assert.AreEqual(0, matchController.ConnectedRemotePeerCount);
            Assert.AreEqual(1, matchController.WaveDirector.PlayerCount,
                "WaveDirector must scale PlayerCount back to 1 after timeout disconnect without softlocking.");
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator WP06_HostPlusThreeClients_Full4PSquadConnectsReceivesSnapshotsCommandsAndHeartbeats()
        {
#if LS_HAS_NGO
            const ushort port = 7915;
            CoopNetworkBootstrap host = SpawnBootstrapInstance("S020_Host_WP06", registerSingleton: true);
            host.ConfigureHeartbeatSettings(intervalSeconds: 0.08f, timeoutSeconds: 5.0f);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < clients.Length; i++)
            {
                clients[i] = SpawnBootstrapInstance($"S020_Client_{i + 2}_WP06", registerSingleton: false);
                clients[i].ConfigureHeartbeatSettings(intervalSeconds: 0.08f, timeoutSeconds: 5.0f);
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

            Assert.AreEqual(4, host.ConnectedClientCount, "Host + 3 Clients must connect concurrently.");

            // Pump all 4 instances to exchange periodic heartbeats & 531B snapshots
            var players = new List<PlayerSnapshotState>(4);
            for (int p = 1; p <= 4; p++)
                players.Add(new PlayerSnapshotState((byte)p, p * 2f, 0f, -2f, 0f, 0f, 0, 0, false));
            var zombies = new List<ZombieReplicationState>(40);
            for (int z = 1; z <= 40; z++)
                zombies.Add(new ZombieReplicationState(z, ZombieArchetype.Shambler, z * 1.2f, 0f, z * -0.5f, 90f, ZombieAnimState.Walk, 0, 255));

            bool[] clientGotSnapshot = new bool[3];
            var rxPlayers = new List<PlayerSnapshotState>(4);
            var rxZombies = new List<ZombieReplicationState>(40);

            for (int frame = 0; frame < 18; frame++)
            {
                host.ActiveTransport.BroadcastSnapshot(100 + frame, players, zombies);
                host.ActiveTransport.Pump(0.05f);
                for (int i = 0; i < clients.Length; i++)
                {
                    clients[i].ActiveTransport.Pump(0.05f);
                    if (clients[i].ActiveTransport.TryDequeueReceivedSnapshot(out int tick, rxPlayers, rxZombies)
                        && tick >= 100
                        && rxPlayers.Count == 4
                        && rxZombies.Count == 40)
                    {
                        clientGotSnapshot[i] = true;
                    }
                }
                yield return null;
            }

            for (int i = 0; i < clients.Length; i++)
                Assert.IsTrue(clientGotSnapshot[i], $"Client {i + 2} must receive 531B snapshot from Host.");

            // Verify all 3 clients received Host heartbeats and Host received heartbeats from all 3 clients
            var hostNgo = host.ActiveTransport as NgoTransportAdapter;
            Assert.IsNotNull(hostNgo);

            for (int i = 0; i < clients.Length; i++)
            {
                ulong cid = clients[i].NetworkManager.LocalClientId;
                Assert.GreaterOrEqual(hostNgo.GetPeerHeartbeatCount(cid), 1,
                    $"Host must have received heartbeat from Client {i + 2} (clientId={cid}).");

                var clientNgo = clients[i].ActiveTransport as NgoTransportAdapter;
                Assert.IsNotNull(clientNgo);
                Assert.GreaterOrEqual(clientNgo.GetPeerHeartbeatCount(NetworkManager.ServerClientId), 1,
                    $"Client {i + 2} must have received heartbeat from Host.");
            }

            // Each of the 3 clients sends a unique reliable command to Host
            byte[] txCmd = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            byte[] spendBody = new byte[4];
            for (int i = 0; i < clients.Length; i++)
            {
                CoopTransportFrameCodec.EncodeEscrowSpendBody(100 + i * 50, spendBody, out int bodyLen);
                CoopTransportFrameCodec.EncodeCommandEnvelope(
                    CoopReliableCommandKind.EscrowSpend,
                    playerSlot: (byte)(i + 2),
                    sequence: 2000L + i,
                    new ReadOnlySpan<byte>(spendBody, 0, bodyLen),
                    txCmd,
                    out int cmdLen);
                clients[i].ActiveTransport.SendReliableCommand(new ReadOnlySpan<byte>(txCmd, 0, cmdLen));
            }

            int commandsReceived = 0;
            byte[] rxCmd = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            float cmdDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < cmdDeadline && commandsReceived < 3)
            {
                while (host.ActiveTransport.TryDequeueReliableCommand(rxCmd, out int readBytes, out _))
                {
                    if (CoopTransportFrameCodec.TryDecodeCommandEnvelope(
                            new ReadOnlySpan<byte>(rxCmd, 0, readBytes),
                            out CoopTransportCommandHeader hdr,
                            out _))
                    {
                        if (hdr.Kind == CoopReliableCommandKind.EscrowSpend)
                            commandsReceived++;
                    }
                }
                yield return null;
            }
            Assert.AreEqual(3, commandsReceived, "Host must receive reliable commands from all 3 connected clients.");
#else
            Assert.Fail("LS_HAS_NGO required.");
            yield break;
#endif
        }
    }
}
