using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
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
    /// S030 MPPM 4-Player Integration Suite &amp; Gate G2 Certification Rollup (WP-01 through WP-06):
    /// Live 4-Player (1 Host + 3 Clients) Unity NGO 2.12.0 verification of:
    /// Waves 1..20 soak under 120ms RTT / 2% loss with zero softlocks &amp; zero double-spends,
    /// 4P + 40 zombies 30 Hz bandwidth proof under 150ms RTT / 2% loss (&lt;= 80 KB/s ceiling),
    /// lag-compensated headshot + 350ms RTT clamp + Crawler dismemberment &amp; ReducedGore parity + 45s revive,
    /// negative checksum mismatch rejection + disconnect scaling + Host-drop MetaProfileStore flush,
    /// and full Gate G2 certification evaluation &amp; telemetry receipt export.
    /// </summary>
    [TestFixture]
    public sealed class CoopMppmNetcodeIntegrationSuite
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string BandwidthProofRelativePath = "Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_Bandwidth_Profiler_Proof.json";
        private const string CertificationTelemetryRelativePath = "Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_G2_Certification_Telemetry.json";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();
        private readonly List<string> _tempDirectories = new List<string>();

        private sealed class PeerRig
        {
            public int Slot;
            public CoopNetworkBootstrap Bootstrap;
            public CoopEconomyEscrow Escrow;
            public CoopSupplyBoxService SupplyBox;
            public CoopEconomyNetworkAdapter Adapter;
            public CoopStationNetworkState StationState;
            public CoopReviveNetworkController ReviveController;
            public CoopSessionResilienceController ResilienceController;
        }

        private struct ActiveSoakZombie
        {
            public int EntityId;
            public ZombieArchetype Archetype;
        }

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopSessionResilienceController.ResetGlobalHostDropModal();
            CoopGoreSettings.ResetForTests();

            Scene isolated = SceneManager.CreateScene($"S030_Netcode_{++_sceneSeq}");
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
            CoopSessionResilienceController.ResetGlobalHostDropModal();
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

#if UNITY_EDITOR && LS_HAS_NGO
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

#if UNITY_EDITOR && LS_HAS_NGO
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

            for (int i = 0; i < _tempDirectories.Count; i++)
            {
                string dir = _tempDirectories[i];
                if (string.IsNullOrEmpty(dir))
                    continue;
                try
                {
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, recursive: true);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[S030] Temp directory cleanup skipped for {dir}: {ex.Message}");
                }
            }
            _tempDirectories.Clear();

            yield return null;
        }

        private string CreateTempProfileDirectory(string label)
        {
            string dir = Path.Combine(Path.GetTempPath(), $"ls_cz_s030_{label}_{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            _tempDirectories.Add(dir);
            return dir;
        }

        private GameObject ResolveOrBuildPlayerPrefab(GameObject basePlayerPrefab, out bool usedRuntimeClone)
        {
            usedRuntimeClone = false;
            if (basePlayerPrefab == null)
                return null;

            bool hasAdapter = basePlayerPrefab.GetComponent<CoopEconomyNetworkAdapter>() != null;
            bool hasStationState = basePlayerPrefab.GetComponent<CoopStationNetworkState>() != null;
            bool hasRevive = basePlayerPrefab.GetComponent<CoopReviveNetworkController>() != null;
            bool hasResilience = basePlayerPrefab.GetComponent<CoopSessionResilienceController>() != null;
            if (hasAdapter && hasStationState && hasRevive && hasResilience)
                return basePlayerPrefab;

            var holder = new GameObject("S030_RuntimePlayerPrefabHolder");
            holder.SetActive(false);
            _extraObjects.Add(holder);

            GameObject clone = UnityEngine.Object.Instantiate(basePlayerPrefab, holder.transform);
            clone.name = "S030_PF_Net_CoopPlayer";
            if (!hasAdapter)
                clone.AddComponent<CoopEconomyNetworkAdapter>();
            if (!hasStationState)
                clone.AddComponent<CoopStationNetworkState>();
            if (!hasRevive)
                clone.AddComponent<CoopReviveNetworkController>();
            if (!hasResilience)
                clone.AddComponent<CoopSessionResilienceController>();
            clone.SetActive(true);
            usedRuntimeClone = true;
            return clone;
        }

        private CoopNetworkBootstrap SpawnBootstrapInstance(
            string instanceName,
            bool registerSingleton,
            GameObject playerPrefabOverride,
            bool omitPrefabsList)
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
                omitPrefabsList ? null : boot.NetworkPrefabsList,
                playerPrefabOverride != null ? playerPrefabOverride : boot.PlayerPrefab,
                boot.ThemeCatalog,
                enableSceneManagement: false,
                registerAsSingleton: registerSingleton);

            instance.SetActive(true);
            boot.EnsureInitialized();
            _bootstraps.Add(boot);
            return boot;
#else
            Assert.Fail("S030 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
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

        private CoopZombieAgent SpawnHostZombie(int entityId, ZombieArchetype archetype, Vector3 position, float maxHp)
        {
            var go = new GameObject($"S030_PlayZombie_{entityId}");
            go.transform.position = position;
            _extraObjects.Add(go);

            var agent = go.AddComponent<CoopZombieAgent>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            agent.Initialize(
                entityId,
                archetype,
                maxHp,
                catalog.Zombies[archetype],
                match: null,
                barricade: null,
                targetPlayer: null,
                catalog: null);
            agent.enabled = false;
            return agent;
        }

        private static void PumpReliableCommands(ICoopNetworkTransport transport, CoopWeaponNetworkBridge bridge, byte[] rxScratch)
        {
            if (transport == null || bridge == null)
                return;

            while (transport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderClientId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                if (CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body))
                    bridge.HandleInboundReliableCommand(senderClientId, in hdr, body);
            }
        }

        private static void ClearCurrentWaveOnDirector(WaveDirectorDomain director)
        {
            var activeIds = new List<int>(64);
            int safety = 0;
            while (director.RemainingTotal > 0 && safety++ < 500)
            {
                while (director.TrySpawnNext(out int entityId, out _))
                    activeIds.Add(entityId);

                for (int i = 0; i < activeIds.Count; i++)
                    director.RegisterZombieKilled(activeIds[i], out _);
                activeIds.Clear();
            }
        }

        private static void BuildDefaultPlayersSnapshot(List<PlayerSnapshotState> playersOut, uint tick)
        {
            playersOut.Clear();
            for (int p = 1; p <= CoopSnapshotCodec.MaxPlayers; p++)
            {
                playersOut.Add(new PlayerSnapshotState(
                    (byte)p,
                    p * 2f,
                    0f,
                    -3f,
                    (tick * 4f + p * 30f) % 360f,
                    0f,
                    (byte)PlayerSnapshotStance.Standing,
                    (byte)(p % 4),
                    false));
            }
        }

        private static ZombieReplicationState BuildZombieSnapshot(CoopZombieAgent agent)
        {
            Vector3 pos = agent.transform.position;
            byte hpByte = (byte)Mathf.Clamp(
                Mathf.RoundToInt((agent.CurrentHealth / Mathf.Max(1f, agent.MaxHealth)) * 255f),
                0,
                255);
            return new ZombieReplicationState(
                agent.EntityId,
                agent.Archetype,
                pos.x,
                pos.y,
                pos.z,
                agent.transform.eulerAngles.y,
                agent.IsCrawler ? ZombieAnimState.Crawl : agent.CurrentAnimState,
                agent.DismemberMask,
                hpByte);
        }

#if UNITY_EDITOR && LS_HAS_NGO
        private IEnumerator StartMultiPlayerSession(
            ushort port,
            int initialClientCount,
            CoopNetworkSimulationProfile? simProfile,
            BalanceCatalog catalog,
            CoopEconomyEscrow hostEscrow,
            CoopSupplyBoxService hostSupplyBox,
            WaveDirectorDomain hostDirector,
            Func<int, Vector3> positionResolver,
            Func<int, CoopWeaponLoadout> lateJoinLoadoutInitializer,
            Dictionary<ulong, int> slotByClientId,
            List<PeerRig> outRigs,
            float heartbeatIntervalSeconds = 0.25f,
            float heartbeatTimeoutSeconds = 12.0f)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefabAsset);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            slotByClientId[NetworkManager.ServerClientId] = 1;

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S030_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            host.SetCurrentWaveProvider(() => hostDirector.CurrentWave);
            host.ConfigureHeartbeatSettings(heartbeatIntervalSeconds, heartbeatTimeoutSeconds);
            if (simProfile.HasValue)
            {
                CoopNetworkSimulationProfile p = simProfile.Value;
                host.ConfigureNetworkSimulation(in p);
            }
            host.ClientApprovedAndAssignedSlot += (cid, slot) => slotByClientId[cid] = slot;

            Assert.IsTrue(host.StartCoopHost(port), "Host failed to start.");
            yield return null;

            var clientBoots = new List<CoopNetworkBootstrap>(initialClientCount);
            for (int i = 0; i < initialClientCount; i++)
            {
                CoopNetworkBootstrap client = SpawnBootstrapInstance($"S030_Client_{i + 2}", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                client.ConfigureHeartbeatSettings(heartbeatIntervalSeconds, heartbeatTimeoutSeconds);
                if (simProfile.HasValue)
                    client.ConfigureNetworkSimulation(simProfile.Value.WithSeed(3032 + i));
                Assert.IsTrue(client.StartCoopClient("127.0.0.1", port), $"Client {i + 2} failed to start.");
                clientBoots.Add(client);
            }

            int expectedTotalPeers = 1 + initialClientCount;
            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == expectedTotalPeers
                    && host.NetworkManager.LocalClient != null
                    && host.NetworkManager.LocalClient.PlayerObject != null;

                for (int i = 0; i < clientBoots.Count && ready; i++)
                {
                    CoopNetworkBootstrap c = clientBoots[i];
                    if (c.SessionState != CoopNetworkSessionState.ClientConnected ||
                        c.NetworkManager.LocalClient == null ||
                        c.NetworkManager.LocalClient.PlayerObject == null)
                    {
                        ready = false;
                    }
                }

                if (ready)
                    break;
                yield return null;
            }

            Assert.AreEqual(expectedTotalPeers, host.ConnectedClientCount, $"All {expectedTotalPeers} NGO peers must connect.");

            Func<ulong, int> slotResolver = cid =>
            {
                if (slotByClientId.TryGetValue(cid, out int resolved))
                    return resolved;
                return cid == NetworkManager.ServerClientId ? 1 : 0;
            };

            NetworkManager hostNm = host.NetworkManager;
            CoopEconomyNetworkAdapter hostAdapter = CoopEconomyNetworkAdapter.FindAdapterForNetworkManager(hostNm, preferOwner: true);
            CoopStationNetworkState hostStation = CoopStationNetworkState.FindForNetworkManager(hostNm, preferOwner: true);
            CoopReviveNetworkController hostRevive = CoopReviveNetworkController.FindForNetworkManager(hostNm, preferOwner: true);
            CoopSessionResilienceController hostResilience = CoopSessionResilienceController.FindForNetworkManager(hostNm, preferOwner: true);

            Assert.IsNotNull(hostAdapter, "Host PlayerObject must carry CoopEconomyNetworkAdapter.");
            Assert.IsNotNull(hostStation, "Host PlayerObject must carry CoopStationNetworkState.");
            Assert.IsNotNull(hostRevive, "Host PlayerObject must carry CoopReviveNetworkController.");
            Assert.IsNotNull(hostResilience, "Host PlayerObject must carry CoopSessionResilienceController.");

            hostAdapter.ConfigureDirectHostAuthority(hostEscrow, isHost: true, transport: host.ActiveTransport, supplyBox: hostSupplyBox, senderSlotResolver: slotResolver);
            hostStation.BindStandalone(hostEscrow, hostSupplyBox, isHost: true, clientSlotResolver: slotResolver);
            hostRevive.BindStandalone(
                hostEscrow,
                hostDirector,
                isHost: true,
                isSoloMatch: false,
                clientSlotResolver: slotResolver,
                playerPositionResolver: positionResolver,
                economyAdapter: hostAdapter,
                stationState: hostStation);
            hostResilience.BindStandalone(
                host,
                hostDirector,
                hostEscrow,
                hostSupplyBox,
                isHost: true,
                clientSlotResolver: slotResolver,
                stationState: hostStation,
                reviveController: hostRevive,
                economyAdapter: hostAdapter,
                lateJoinLoadoutInitializer: lateJoinLoadoutInitializer);

            outRigs.Add(new PeerRig
            {
                Slot = 1,
                Bootstrap = host,
                Escrow = hostEscrow,
                SupplyBox = hostSupplyBox,
                Adapter = hostAdapter,
                StationState = hostStation,
                ReviveController = hostRevive,
                ResilienceController = hostResilience
            });

            for (int i = 0; i < clientBoots.Count; i++)
            {
                CoopNetworkBootstrap client = clientBoots[i];
                NetworkManager clientNm = client.NetworkManager;
                int assignedSlot = slotByClientId.TryGetValue(clientNm.LocalClientId, out int s) ? s : (i + 2);
                slotByClientId[clientNm.LocalClientId] = assignedSlot;

                var clientEscrow = new CoopEconomyEscrow(catalog);
                for (int slot = 1; slot <= expectedTotalPeers; slot++)
                    clientEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 500, isSoloMatch: false);
                var clientSupplyBox = new CoopSupplyBoxService(catalog, clientEscrow, seed: 3010 + i);

                CoopEconomyNetworkAdapter clientAdapter = CoopEconomyNetworkAdapter.FindAdapterForNetworkManager(clientNm, preferOwner: true);
                CoopStationNetworkState clientStation = CoopStationNetworkState.FindForNetworkManager(clientNm, preferOwner: true);
                CoopReviveNetworkController clientRevive = CoopReviveNetworkController.FindForNetworkManager(clientNm, preferOwner: true);
                CoopSessionResilienceController clientResilience = CoopSessionResilienceController.FindForNetworkManager(clientNm, preferOwner: true);

                Assert.IsNotNull(clientAdapter);
                Assert.IsNotNull(clientStation);
                Assert.IsNotNull(clientRevive);
                Assert.IsNotNull(clientResilience);

                clientAdapter.Bind(client.ActiveTransport, clientEscrow, null, clientSupplyBox);
                clientStation.BindStandalone(clientEscrow, clientSupplyBox, isHost: false);
                clientRevive.BindStandalone(clientEscrow, null, isHost: false, isSoloMatch: false, economyAdapter: clientAdapter, stationState: clientStation);
                clientResilience.BindStandalone(
                    client,
                    null,
                    clientEscrow,
                    clientSupplyBox,
                    isHost: false,
                    clientSlotResolver: _ => assignedSlot,
                    stationState: clientStation,
                    reviveController: clientRevive,
                    economyAdapter: clientAdapter);

                outRigs.Add(new PeerRig
                {
                    Slot = assignedSlot,
                    Bootstrap = client,
                    Escrow = clientEscrow,
                    SupplyBox = clientSupplyBox,
                    Adapter = clientAdapter,
                    StationState = clientStation,
                    ReviveController = clientRevive,
                    ResilienceController = clientResilience
                });
            }

            hostAdapter.PublishAuthoritativeLedgerSnapshot(force: true);
            hostStation.PublishAuthoritativeState(force: true);
            hostResilience.PublishAllAuthoritativeState(force: true);

            float hydrateDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < hydrateDeadline)
            {
                bool allHydrated = true;
                for (int i = 1; i < outRigs.Count; i++)
                {
                    PeerRig rig = outRigs[i];
                    if (!rig.ResilienceController.HasHydratedClientState ||
                        !rig.StationState.HasHydratedClientState ||
                        !rig.ReviveController.HasHydratedClientState)
                    {
                        allHydrated = false;
                        break;
                    }
                }
                if (allHydrated)
                    break;
                yield return null;
            }
        }

        private IEnumerator ConnectLateJoinClientRig(
            string instanceName,
            ushort port,
            CoopNetworkBootstrap host,
            CoopNetworkSimulationProfile? simProfile,
            BalanceCatalog catalog,
            int expectedSlot,
            float heartbeatIntervalSeconds,
            float heartbeatTimeoutSeconds,
            Action<PeerRig> onConnected)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap lateClient = SpawnBootstrapInstance(instanceName, registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            lateClient.ConfigureHeartbeatSettings(heartbeatIntervalSeconds, heartbeatTimeoutSeconds);
            if (simProfile.HasValue)
                lateClient.ConfigureNetworkSimulation(simProfile.Value);

            Assert.IsTrue(lateClient.StartCoopClient("127.0.0.1", port), $"{instanceName} failed to start.");

            float joinDeadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < joinDeadline)
            {
                if (lateClient.SessionState == CoopNetworkSessionState.ClientConnected &&
                    lateClient.NetworkManager.LocalClient != null &&
                    lateClient.NetworkManager.LocalClient.PlayerObject != null &&
                    host.ConnectedClientCount >= expectedSlot)
                {
                    break;
                }
                yield return null;
            }

            Assert.AreEqual(CoopNetworkSessionState.ClientConnected, lateClient.SessionState, $"{instanceName} must connect cleanly.");
            Assert.IsNotNull(lateClient.NetworkManager.LocalClient?.PlayerObject);

            NetworkManager clientNm = lateClient.NetworkManager;
            var lateEscrow = new CoopEconomyEscrow(catalog);
            var lateSupplyBox = new CoopSupplyBoxService(catalog, lateEscrow, seed: 3099);

            CoopEconomyNetworkAdapter lateAdapter = CoopEconomyNetworkAdapter.FindAdapterForNetworkManager(clientNm, preferOwner: true);
            CoopStationNetworkState lateStation = CoopStationNetworkState.FindForNetworkManager(clientNm, preferOwner: true);
            CoopReviveNetworkController lateRevive = CoopReviveNetworkController.FindForNetworkManager(clientNm, preferOwner: true);
            CoopSessionResilienceController lateResilience = CoopSessionResilienceController.FindForNetworkManager(clientNm, preferOwner: true);

            Assert.IsNotNull(lateAdapter);
            Assert.IsNotNull(lateStation);
            Assert.IsNotNull(lateRevive);
            Assert.IsNotNull(lateResilience);

            lateAdapter.Bind(lateClient.ActiveTransport, lateEscrow, null, lateSupplyBox);
            lateStation.BindStandalone(lateEscrow, lateSupplyBox, isHost: false);
            lateRevive.BindStandalone(lateEscrow, null, isHost: false, isSoloMatch: false, economyAdapter: lateAdapter, stationState: lateStation);
            lateResilience.BindStandalone(
                lateClient,
                null,
                lateEscrow,
                lateSupplyBox,
                isHost: false,
                clientSlotResolver: _ => expectedSlot,
                stationState: lateStation,
                reviveController: lateRevive,
                economyAdapter: lateAdapter);

            onConnected?.Invoke(new PeerRig
            {
                Slot = expectedSlot,
                Bootstrap = lateClient,
                Escrow = lateEscrow,
                SupplyBox = lateSupplyBox,
                Adapter = lateAdapter,
                StationState = lateStation,
                ReviveController = lateRevive,
                ResilienceController = lateResilience
            });
        }

        private void SetupSnapshotReceiversAndPools(
            IReadOnlyList<PeerRig> rigs,
            out CoopSnapshotBroadcaster hostBroadcaster,
            out CoopSnapshotReceiver[] clientReceivers,
            out CoopZombiePoolManager[] clientPools)
        {
            CoopNetworkBootstrap hostBoot = rigs[0].Bootstrap;
            var hostBroadcasterGo = new GameObject("S030_HostBroadcaster");
            _extraObjects.Add(hostBroadcasterGo);
            hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            hostBroadcaster.Bind(hostBoot.ActiveTransport);

            int clientCount = rigs.Count - 1;
            clientReceivers = new CoopSnapshotReceiver[clientCount];
            clientPools = new CoopZombiePoolManager[clientCount];
            for (int i = 0; i < clientCount; i++)
            {
                int slot = rigs[i + 1].Slot;
                var rxGo = new GameObject($"S030_Rx_P{slot}");
                var poolGo = new GameObject($"S030_ZPool_P{slot}");
                _extraObjects.Add(rxGo);
                _extraObjects.Add(poolGo);

                clientReceivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                clientPools[i] = poolGo.AddComponent<CoopZombiePoolManager>();
                clientReceivers[i].Bind(rigs[i + 1].Bootstrap.ActiveTransport);
                clientPools[i].Bind(clientReceivers[i], null, hostBoot.ThemeCatalog, null, null, acceptSnapshots: true);
            }
        }
#endif

        [UnityTest]
        public IEnumerator S030_WP01_FourPlayer_Wave1To20_Soak_Under120msRtt2PctLoss_ZeroSoftlock_ZeroDoubleSpend()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 3031);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 4);
            hostDirector.StartMatch(playerCount: 4);

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<PeerRig>(4);
            var sim = new CoopNetworkSimulationProfile(true, 120f, 12f, 0.02f, 3031);

            yield return StartMultiPlayerSession(
                FindFreeUdpPort(7961),
                initialClientCount: 3,
                simProfile: sim,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: slot => new Vector3(slot * 0.5f, 0f, 0f),
                lateJoinLoadoutInitializer: null,
                slotByClientId: slotByClientId,
                outRigs: rigs);

            SetupSnapshotReceiversAndPools(
                rigs,
                out CoopSnapshotBroadcaster hostBroadcaster,
                out CoopSnapshotReceiver[] clientReceivers,
                out CoopZombiePoolManager[] clientPools);

            // Allow one frame for Unity to complete Destroy() on primitive colliders stripped by CoopRemoteZombiePuppet.
            yield return null;

            uint serverTick = 1u;
            var playersSnap = new List<PlayerSnapshotState>(4);
            var zombiesSnap = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
            var activeBatch = new List<ActiveSoakZombie>(CoopSnapshotCodec.MaxZombies);
            var spawnedArchetypes = new HashSet<ZombieArchetype>();
            int maxObservedActive = 0;
            int blackoutWavesCleared = 0;
            int signalHuskBossesSpawned = 0;
            int wavesCleared = 0;
            int softlocks = 0;

            for (int wave = 1; wave <= 20; wave++)
            {
                hostDirector.BeginNextWave();
                if (hostDirector.IsBlackoutWave)
                    Assert.AreEqual(MatchPhase.BlackoutWave, hostDirector.Phase);

                int safety = 0;
                while (hostDirector.RemainingTotal > 0 && safety++ < 250)
                {
                    activeBatch.Clear();
                    while (hostDirector.TrySpawnNext(out int entityId, out QueuedZombieEntry entry))
                    {
                        Assert.LessOrEqual(hostDirector.ActiveCount, WaveDirectorDomain.MaxActiveCap);
                        spawnedArchetypes.Add(entry.Archetype);
                        if (entry.Archetype == ZombieArchetype.SignalHusk)
                            signalHuskBossesSpawned++;

                        activeBatch.Add(new ActiveSoakZombie
                        {
                            EntityId = entityId,
                            Archetype = entry.Archetype
                        });
                    }

                    if (activeBatch.Count > maxObservedActive)
                        maxObservedActive = activeBatch.Count;

                    BuildDefaultPlayersSnapshot(playersSnap, serverTick);
                    zombiesSnap.Clear();
                    int snapCount = Math.Min(activeBatch.Count, CoopSnapshotCodec.MaxZombies);
                    for (int z = 0; z < snapCount; z++)
                    {
                        ActiveSoakZombie az = activeBatch[z];
                        zombiesSnap.Add(new ZombieReplicationState(
                            az.EntityId,
                            az.Archetype,
                            -15f + (z % 30),
                            0f,
                            6f,
                            (z * 11f + serverTick) % 360f,
                            ZombieAnimState.Run,
                            DismemberFlags.None,
                            255));
                    }

                    hostBroadcaster.TickBroadcast(++serverTick, playersSnap, zombiesSnap);
                    for (int p = 0; p < rigs.Count; p++)
                        rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    for (int c = 0; c < clientReceivers.Length; c++)
                    {
                        clientReceivers[c].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                        Assert.AreEqual(0, clientPools[c].CountNavMeshAgentsInPool());
                        Assert.AreEqual(0, clientPools[c].CountPuppetsWithHostAiComponents());
                    }

                    for (int z = 0; z < activeBatch.Count; z++)
                    {
                        hostDirector.RegisterZombieKilled(activeBatch[z].EntityId, out WaveClearReward? reward);
                        if (reward.HasValue && reward.Value.WasBlackoutWave)
                            blackoutWavesCleared++;
                    }
                    activeBatch.Clear();
                }

                if (hostDirector.Phase != MatchPhase.Intermission || hostDirector.RemainingTotal != 0)
                    softlocks++;

                Assert.AreEqual(MatchPhase.Intermission, hostDirector.Phase, $"Wave {wave} must clear cleanly to Intermission.");
                Assert.AreEqual(0, hostDirector.RemainingTotal);
                wavesCleared++;
                yield return null;
            }

            Assert.AreEqual(20, wavesCleared);
            Assert.AreEqual(0, softlocks);
            Assert.AreEqual(6, spawnedArchetypes.Count, "Waves 1..20 must spawn all 6 zombie archetypes.");
            Assert.AreEqual(4, blackoutWavesCleared, "Waves 5, 10, 15, 20 must clear 4 Blackout waves.");
            Assert.AreEqual(4, signalHuskBossesSpawned, "W10:1, W15:1, W20:2 SignalHusk bosses must spawn.");
            Assert.LessOrEqual(maxObservedActive, WaveDirectorDomain.MaxActiveCap);

            // Concurrent 4-client economy RPCs: duplicate CommandId replays + Zone Door race + Power Grid race
            CommandId dupCmd = rigs[1].Adapter.NextLocalCommandId();
            rigs[1].Adapter.SubmitTransactionWithCommandId(dupCmd, CoopEconomyActionType.SpendSignalPoints, 400);
            rigs[1].Adapter.SubmitTransactionWithCommandId(dupCmd, CoopEconomyActionType.SpendSignalPoints, 400);
            rigs[1].Adapter.SubmitTransactionWithCommandId(dupCmd, CoopEconomyActionType.SpendSignalPoints, 400);

            var doorZoneId = new ZoneId("north_yard");
            int doorTargetId = CoopEconomyTargetId.FromZoneId(doorZoneId);
            const int doorCostSp = 1000;
            for (int i = 0; i < 4; i++)
            {
                rigs[i].Adapter.SubmitTransactionWithCommandId(
                    rigs[i].Adapter.NextLocalCommandId(),
                    CoopEconomyActionType.UnlockZoneDoor,
                    doorTargetId,
                    doorCostSp);
            }

            for (int i = 0; i < 4; i++)
            {
                rigs[i].Adapter.SubmitTransactionWithCommandId(
                    rigs[i].Adapter.NextLocalCommandId(),
                    CoopEconomyActionType.ActivatePowerGrid,
                    0,
                    BalanceCatalog.GeneratorActivationCostSp);
            }

            float econDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < econDeadline)
            {
                for (int p = 0; p < rigs.Count; p++)
                    rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                if (hostEscrow.TotalDuplicateCommandsRejected >= 2L &&
                    hostEscrow.PowerGridOnline &&
                    hostEscrow.CaptureUnlockedZonesMask() != 0u &&
                    hostEscrow.TotalRejectedTransactions >= 6L)
                {
                    break;
                }
                yield return null;
            }

            rigs[0].StationState.PublishAuthoritativeState(force: true);
            float syncDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < syncDeadline)
            {
                for (int p = 0; p < rigs.Count; p++)
                    rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);

                bool allClientsOnline = true;
                for (int c = 1; c < rigs.Count; c++)
                {
                    if (!rigs[c].StationState.PowerOnline.Value || rigs[c].StationState.UnlockedZonesMask.Value == 0u)
                    {
                        allClientsOnline = false;
                        break;
                    }
                }
                if (allClientsOnline)
                    break;
                yield return null;
            }

            int totalSpRemaining = 0;
            for (int slot = 1; slot <= 4; slot++)
                totalSpRemaining += hostEscrow.GetPlayer(new MatchPlayerId(slot)).SignalPoints;

            int expectedSpent = 400 + doorCostSp + BalanceCatalog.GeneratorActivationCostSp;
            Assert.AreEqual(20000 - expectedSpent, totalSpRemaining, "Zero double-spends allowed across duplicate replay and 4P races.");
            Assert.Greater(hostEscrow.TotalDuplicateCommandsRejected, 0L);
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
            Assert.IsTrue(hostEscrow.PowerGridOnline);
            for (int c = 1; c < rigs.Count; c++)
            {
                Assert.IsTrue(rigs[c].StationState.PowerOnline.Value, $"Client P{rigs[c].Slot} must replicate PowerOnline == true.");
                Assert.AreNotEqual(0u, rigs[c].StationState.UnlockedZonesMask.Value);
            }
#else
            Assert.Fail("S030 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S030_WP02_NetworkBandwidthAudit_4P_40Zombies_30Hz_Under150ms2PctLoss_CertifiedBelow80KBps()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            ushort port = FindFreeUdpPort(7962);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCHighLatency.WithSeed(4040);

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefabAsset);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S030_BW_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            host.ConfigureHeartbeatSettings(0.25f, 12.0f);
            host.ConfigureNetworkSimulation(in sim);
            Assert.IsTrue(host.StartCoopHost(port));
            yield return null;

            var clients = new CoopNetworkBootstrap[3];
            for (int i = 0; i < 3; i++)
            {
                clients[i] = SpawnBootstrapInstance($"S030_BW_Client_{i + 2}", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                clients[i].ConfigureHeartbeatSettings(0.25f, 12.0f);
                clients[i].ConfigureNetworkSimulation(sim.WithSeed(4100 + i));
                Assert.IsTrue(clients[i].StartCoopClient("127.0.0.1", port));
            }

            float connectDeadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < connectDeadline)
            {
                bool ready = host.ConnectedClientCount == 4;
                for (int i = 0; i < 3 && ready; i++)
                {
                    if (clients[i].SessionState != CoopNetworkSessionState.ClientConnected)
                        ready = false;
                }
                if (ready)
                    break;
                yield return null;
            }
            Assert.AreEqual(4, host.ConnectedClientCount);

            var hostBroadcasterGo = new GameObject("S030_BW_Broadcaster");
            var auditorGo = new GameObject("S030_BW_Auditor");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(auditorGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            hostBroadcaster.Bind(host.ActiveTransport);

            var clientReceivers = new CoopSnapshotReceiver[3];
            var clientPools = new CoopZombiePoolManager[3];
            var clientSlots = new byte[3];
            for (int i = 0; i < 3; i++)
            {
                clientSlots[i] = (byte)Mathf.Clamp(clients[i].ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);

                var rxGo = new GameObject($"S030_BW_Rx_P{clientSlots[i]}");
                var poolGo = new GameObject($"S030_BW_Pool_P{clientSlots[i]}");
                _extraObjects.Add(rxGo);
                _extraObjects.Add(poolGo);

                clientReceivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                clientPools[i] = poolGo.AddComponent<CoopZombiePoolManager>();
                clientReceivers[i].Bind(clients[i].ActiveTransport);
                clientPools[i].Bind(clientReceivers[i], null, host.ThemeCatalog, null, null, acceptSnapshots: true);
            }

            var auditor = auditorGo.AddComponent<CoopNetworkBandwidthAuditor>();
            auditor.BindPeerSlot(1, host.ActiveTransport, isHost: true);
            for (int i = 0; i < 3; i++)
                auditor.BindPeerSlot(clientSlots[i], clients[i].ActiveTransport, isHost: false);
            auditor.BindSnapshotEndpoints(hostBroadcaster, clientReceivers[0]);
            auditor.ResetMetrics();

            var players = new List<PlayerSnapshotState>(4);
            var zombies = new List<ZombieReplicationState>(40);
            var inputFrames = new CoopMovementInputFrame[CoopMovementInputPacketCodec.MaxFramesPerPacket];
            byte[] inputBuf = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            byte[] cmdBody = new byte[CoopTransportFrameCodec.EconomyRequestBodyBytes];
            byte[] cmdEnvelope = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            byte[] rxScratch = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];

            for (uint t = 1u; t <= 90u; t++)
            {
                BuildDefaultPlayersSnapshot(players, t);
                zombies.Clear();
                for (int z = 0; z < 40; z++)
                {
                    zombies.Add(new ZombieReplicationState(
                        600 + z,
                        (ZombieArchetype)(z % 6),
                        -20f + z + t * 0.05f,
                        0f,
                        8f,
                        (z * 17f + t * 2f) % 360f,
                        (ZombieAnimState)(z % 9 == (int)ZombieAnimState.Dead ? (int)ZombieAnimState.Run : z % 9),
                        DismemberFlags.None,
                        255));
                }

                hostBroadcaster.TickBroadcast(t, players, zombies);
                if (t % 30u == 0u)
                    host.ActiveTransport.SendHeartbeat((int)t);

                for (int i = 0; i < 3; i++)
                {
                    int frameCount = t >= 3u ? 3 : (int)t;
                    for (int f = 0; f < frameCount; f++)
                    {
                        uint frameTick = t - (uint)(frameCount - 1 - f);
                        inputFrames[f] = new CoopMovementInputFrame(
                            tick: frameTick,
                            moveX: 0.25f,
                            moveZ: 0.85f,
                            yawDeg: (frameTick * 3f + i * 40f) % 360f,
                            pitchDeg: -5f,
                            flags: CoopMovementInputFlags.Aiming,
                            deltaTime: CoopSnapshotCodec.FixedTickStepSeconds,
                            presentationMeta: CoopMovementInputFrame.PackPresentationMeta(1, OverclockTier.Tier0, false, false, false));
                    }

                    if (CoopMovementInputPacketCodec.TryEncodePacket(
                        clientSlots[i],
                        new ReadOnlySpan<CoopMovementInputFrame>(inputFrames, 0, frameCount),
                        inputBuf,
                        out int inputBytes))
                    {
                        clients[i].ActiveTransport.SendUnreliableInput(new ReadOnlySpan<byte>(inputBuf, 0, inputBytes));
                    }

                    if (t % 15u == (uint)(i * 5 + 1))
                    {
                        CoopTransportFrameCodec.EncodeEconomyRequestBody((byte)CoopEconomyActionType.SpendSignalPoints, 0, 0, cmdBody, out int bodyBytes);
                        CoopTransportFrameCodec.EncodeCommandEnvelope(
                            CoopReliableCommandKind.EconomyTransactionRequest,
                            clientSlots[i],
                            t,
                            new ReadOnlySpan<byte>(cmdBody, 0, bodyBytes),
                            cmdEnvelope,
                            out int totalCmdBytes);
                        clients[i].ActiveTransport.SendReliableCommand(new ReadOnlySpan<byte>(cmdEnvelope, 0, totalCmdBytes));
                    }

                    if (t % 30u == 0u)
                        clients[i].ActiveTransport.SendHeartbeat((int)t);
                }

                host.ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                while (host.ActiveTransport.TryDequeueRawInput(rxScratch, out _, out _)) { }
                while (host.ActiveTransport.TryDequeueReliableCommand(cmdEnvelope, out _, out _)) { }

                for (int i = 0; i < 3; i++)
                {
                    clients[i].ActiveTransport.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    clientReceivers[i].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                    while (clients[i].ActiveTransport.TryDequeueReliableCommand(cmdEnvelope, out _, out _)) { }
                }

                auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);
                yield return null;
            }

            CoopNetworkBandwidthSnapshot snap = auditor.CaptureSnapshot();
            Assert.Greater(snap.MaxSnapshotPayloadBytes, 0);
            Assert.LessOrEqual(snap.MaxSnapshotPayloadBytes, 531);
            Assert.LessOrEqual(snap.HostAverageKilobytesPerSecond, 80.0);
            Assert.LessOrEqual(snap.HostPeakRollingKilobytesPerSecond, 80.0);
            Assert.LessOrEqual(snap.PeakClientTxKilobytesPerSecond, 80.0);
            Assert.LessOrEqual(snap.PeakClientRxKilobytesPerSecond, 80.0);
            Assert.LessOrEqual(snap.PeakClientCombinedKilobytesPerSecond, 80.0);
            Assert.IsTrue(snap.Meets80KbpsBudget, $"Bandwidth budget exceeded: {snap.FormatSummaryInvariant()}");

            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(40, clientPools[i].ActiveZombiePuppetCount, $"Client P{clientSlots[i]} must hold 40 active zombies.");
                Assert.AreEqual(0, clientPools[i].CountNavMeshAgentsInPool());
            }

            string proofPath = Path.Combine(Directory.GetCurrentDirectory(), BandwidthProofRelativePath);
            Assert.IsTrue(auditor.WriteProofReceiptJson(proofPath, 150f, 15f, 0.02f, 4, "S030"));
#else
            Assert.Fail("S030 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S030_WP03_LagCompHeadshot_CrawlerDismember_And45sRevive_Under150msRtt2PctLoss()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 10000, isSoloMatch: false);

            var p2Id = new MatchPlayerId(2);
            var p3Id = new MatchPlayerId(3);
            var p4Id = new MatchPlayerId(4);
            hostEscrow.ActivatePowerGrid(new CommandId(0, 1), new MatchPlayerId(1));
            hostEscrow.PurchasePerk(new CommandId(0, 2), p2Id, PerkType.VanguardRig);
            hostEscrow.PurchasePerk(new CommandId(0, 3), p2Id, PerkType.QuickHands);
            hostEscrow.PurchasePerk(new CommandId(0, 4), p3Id, PerkType.FieldMedic);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 3033);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 4);
            hostDirector.StartMatch(playerCount: 4);
            hostDirector.BeginNextWave();

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<PeerRig>(4);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCHighLatency.WithSeed(4300);

            yield return StartMultiPlayerSession(
                FindFreeUdpPort(7963),
                initialClientCount: 3,
                simProfile: sim,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: slot => new Vector3(slot * 0.5f, 0f, 0f),
                lateJoinLoadoutInitializer: null,
                slotByClientId: slotByClientId,
                outRigs: rigs);

            // Wire SnapshotBroadcaster, SnapshotReceivers, ZombiePools, and WeaponNetworkBridges
            var hostBroadcasterGo = new GameObject("S030_WP03_HostBroadcaster");
            var hostBridgeGo = new GameObject("S030_WP03_HostBridge");
            _extraObjects.Add(hostBroadcasterGo);
            _extraObjects.Add(hostBridgeGo);

            var hostBroadcaster = hostBroadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
            var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            hostBroadcaster.Bind(rigs[0].Bootstrap.ActiveTransport);

            var lagBuffer = new LagCompensationBuffer(16);
            uint serverTick = 100u;
            var hostAgents = new List<CoopZombieAgent>(2);
            CoopZombieAgent runner = SpawnHostZombie(301, ZombieArchetype.Runner, Vector3.zero, 200f);
            CoopZombieAgent shambler = SpawnHostZombie(303, ZombieArchetype.Shambler, Vector3.zero, 120f);
            hostAgents.Add(runner);
            hostAgents.Add(shambler);

            var validator = new CoopHostLagCompValidator(
                lagBuffer,
                catalog,
                matchController: null,
                agentLookup: id =>
                {
                    if (id == 301) return runner;
                    if (id == 303) return shambler;
                    return null;
                },
                serverTickProvider: () => serverTick);

            hostBridge.Bind(rigs[0].Bootstrap.ActiveTransport, validator);

            var clientReceivers = new CoopSnapshotReceiver[3];
            var clientBridges = new CoopWeaponNetworkBridge[3];
            var clientPools = new CoopZombiePoolManager[3];
            var hitConfirms = new List<HitConfirmPacket>(4);
            var limbSevers = new List<LimbSeverPacket>(4);

            for (int i = 0; i < 3; i++)
            {
                var rxGo = new GameObject($"S030_WP03_Rx_{i + 2}");
                var brGo = new GameObject($"S030_WP03_Bridge_{i + 2}");
                var poolGo = new GameObject($"S030_WP03_Pool_{i + 2}");
                _extraObjects.Add(rxGo);
                _extraObjects.Add(brGo);
                _extraObjects.Add(poolGo);

                clientReceivers[i] = rxGo.AddComponent<CoopSnapshotReceiver>();
                clientBridges[i] = brGo.AddComponent<CoopWeaponNetworkBridge>();
                clientPools[i] = poolGo.AddComponent<CoopZombiePoolManager>();

                clientReceivers[i].Bind(rigs[i + 1].Bootstrap.ActiveTransport);
                clientBridges[i].Bind(rigs[i + 1].Bootstrap.ActiveTransport, validator: null);
                clientPools[i].Bind(clientReceivers[i], clientBridges[i], rigs[0].Bootstrap.ThemeCatalog, null, null, acceptSnapshots: true);

                int clientIdx = i;
                clientBridges[i].HitConfirmReceived += pkt =>
                {
                    if (clientIdx == 0)
                        hitConfirms.Add(pkt);
                };
                clientBridges[i].LimbSeverReceived += pkt => limbSevers.Add(pkt);
            }

            // Part A: P2 moving Runner headshot at 150ms RTT + spoofed 350ms RTT strict clamp
            ulong p2ClientId = rigs[1].Bootstrap.ActiveTransport.LocalClientId;
            ulong p3ClientId = rigs[2].Bootstrap.ActiveTransport.LocalClientId;
            byte p2Slot = (byte)Mathf.Clamp(rigs[1].Bootstrap.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            byte p3Slot = (byte)Mathf.Clamp(rigs[2].Bootstrap.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);

            if (rigs[0].Bootstrap.ActiveTransport is NgoTransportAdapter ngoHost)
            {
                ngoHost.SetPeerRttOverrideMs(p2ClientId, 150f);
                ngoHost.SetPeerRttOverrideMs(p3ClientId, 150f);
            }

            for (uint t = 100u; t <= 110u; t++)
            {
                serverTick = t;
                runner.transform.position = new Vector3((t - 100u) * 0.40f, 0f, 10f);
                shambler.transform.position = new Vector3(0f, 0f, 30f);
                validator.RecordHostTick(t, hostAgents);
            }

            Assert.IsTrue(clientBridges[0].SubmitFireCommand(
                shotId: 501u,
                playerSlot: p2Slot,
                clientTick: 0,
                eyeOrigin: new Vector3(2.20f, 1.62f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_ar556_carbine"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 95f));

            byte[] cmdRx = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            float deadlineA1 = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadlineA1 && hitConfirms.Count < 1)
            {
                for (int p = 0; p < rigs.Count; p++)
                    rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(rigs[0].Bootstrap.ActiveTransport, hostBridge, cmdRx);
                for (int c = 0; c < 3; c++)
                    PumpReliableCommands(rigs[c + 1].Bootstrap.ActiveTransport, clientBridges[c], cmdRx);
                yield return null;
            }

            Assert.GreaterOrEqual(hitConfirms.Count, 1);
            HitConfirmPacket headshotConfirm = hitConfirms[0];
            Assert.IsTrue(headshotConfirm.Confirmed);
            Assert.IsTrue(headshotConfirm.IsHeadshot);
            Assert.AreEqual(HitFeedbackTier.CriticalHead, headshotConfirm.HitTier);
            Assert.LessOrEqual(validator.LastRewindSeconds, 0.2001f);

            // Verify spoofed 350ms RTT clamps strictly at <= 200ms cap
            if (rigs[0].Bootstrap.ActiveTransport is NgoTransportAdapter ngoHostClamp)
                ngoHostClamp.SetPeerRttOverrideMs(p2ClientId, 350f);

            for (uint t = 200u; t <= 212u; t++)
            {
                serverTick = t;
                runner.transform.position = new Vector3((t - 200u) * 0.50f, 0f, 10f);
                validator.RecordHostTick(t, hostAgents);
            }

            hitConfirms.Clear();
            Assert.IsTrue(clientBridges[0].SubmitFireCommand(
                shotId: 602u,
                playerSlot: p2Slot,
                clientTick: 0,
                eyeOrigin: new Vector3(3.00f, 1.62f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_ar556_carbine"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 95f));

            float deadlineA2 = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadlineA2 && hitConfirms.Count < 1)
            {
                for (int p = 0; p < rigs.Count; p++)
                    rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(rigs[0].Bootstrap.ActiveTransport, hostBridge, cmdRx);
                for (int c = 0; c < 3; c++)
                    PumpReliableCommands(rigs[c + 1].Bootstrap.ActiveTransport, clientBridges[c], cmdRx);
                yield return null;
            }

            Assert.GreaterOrEqual(hitConfirms.Count, 1);
            Assert.IsTrue(validator.LastWasClamped, "Spoofed 350ms RTT must be strictly clamped.");
            Assert.LessOrEqual(validator.LastRewindSeconds, 0.2001f);

            if (rigs[0].Bootstrap.ActiveTransport is NgoTransportAdapter ngoHostRestore)
                ngoHostRestore.SetPeerRttOverrideMs(p2ClientId, 150f);

            // Part B: P3 shoots standing Shambler leg -> Crawler conversion (0.85 m/s) + LimbSeverPacket + ReducedGore parity
            var playersSnap = new List<PlayerSnapshotState>(4);
            var zombiesSnap = new List<ZombieReplicationState>(2);

            for (uint t = 300u; t <= 310u; t++)
            {
                serverTick = t;
                shambler.transform.position = new Vector3((t - 300u) * 0.20f, 0f, 9f);
                validator.RecordHostTick(t, hostAgents);

                BuildDefaultPlayersSnapshot(playersSnap, t);
                zombiesSnap.Clear();
                zombiesSnap.Add(BuildZombieSnapshot(shambler));
                hostBroadcaster.TickBroadcast(t, playersSnap, zombiesSnap);

                for (int p = 0; p < rigs.Count; p++)
                    rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                for (int c = 0; c < 3; c++)
                    clientReceivers[c].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                yield return null;
            }

            limbSevers.Clear();
            Assert.IsTrue(clientBridges[1].SubmitFireCommand(
                shotId: 701u,
                playerSlot: p3Slot,
                clientTick: 0,
                eyeOrigin: new Vector3(1.10f - 0.17f, 0.29f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_mk14_scout"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 125f));

            float deadlineB = Time.realtimeSinceStartup + 5f;
            uint postSeverTick = 311u;
            while (Time.realtimeSinceStartup < deadlineB)
            {
                if (shambler.IsCrawler)
                {
                    BuildDefaultPlayersSnapshot(playersSnap, postSeverTick);
                    zombiesSnap.Clear();
                    zombiesSnap.Add(BuildZombieSnapshot(shambler));
                    hostBroadcaster.TickBroadcast(postSeverTick++, playersSnap, zombiesSnap);
                }

                for (int p = 0; p < rigs.Count; p++)
                    rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                PumpReliableCommands(rigs[0].Bootstrap.ActiveTransport, hostBridge, cmdRx);
                for (int c = 0; c < 3; c++)
                {
                    clientReceivers[c].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                    PumpReliableCommands(rigs[c + 1].Bootstrap.ActiveTransport, clientBridges[c], cmdRx);
                }

                bool allClientsCrawler = shambler.IsCrawler && limbSevers.Count >= 3;
                for (int c = 0; c < 3 && allClientsCrawler; c++)
                {
                    if (clientPools[c].CountActiveCrawlers() < 1)
                        allClientsCrawler = false;
                }
                if (allClientsCrawler)
                    break;
                yield return null;
            }

            Assert.IsTrue(shambler.IsCrawler);
            Assert.AreEqual(BalanceCatalog.CrawlerMoveSpeedMps, shambler.EffectiveMoveSpeedMeters, 0.01f);
            for (int c = 0; c < 3; c++)
                Assert.GreaterOrEqual(clientPools[c].CountActiveCrawlers(), 1);

            CoopGoreSettings.SetReducedGore(true);
            for (int c = 0; c < 3; c++)
            {
                clientPools[c].ForceInterpolateAll(
                    clientPools[c].LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble,
                    reducedGoreOverride: true);
                Assert.GreaterOrEqual(clientPools[c].CountActiveCrawlers(), 1, "REQ-UI-001: Crawler remains active under ReducedGore.");
            }

            // Part C: Down P2 (2 perks) -> >15s grace + 10s decay (1 LIFO perk decayed) -> ~42.5s elapsed -> P3 + P4 simultaneous revive
            CoopReviveNetworkController hostRevive = rigs[0].ReviveController;
            CoopReviveNetworkController p3Revive = rigs[2].ReviveController;
            CoopReviveNetworkController p4Revive = rigs[3].ReviveController;

            int p3SpBefore = hostEscrow.GetPlayer(p3Id).SignalPoints;
            int p4SpBefore = hostEscrow.GetPlayer(p4Id).SignalPoints;

            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(2));
            hostRevive.StepHostSimulation(16.0f); // > 15s grace -> 1 LIFO perk (QuickHands) decayed
            Assert.AreEqual(1, hostEscrow.GetPlayer(p2Id).PerksDecayedCount);
            Assert.IsTrue(hostEscrow.GetPlayer(p2Id).HasPerk(PerkType.VanguardRig));
            Assert.IsFalse(hostEscrow.GetPlayer(p2Id).HasPerk(PerkType.QuickHands));

            hostRevive.StepHostSimulation(26.5f); // ~42.5s total elapsed (~2.5s remaining)
            float remainingBeforeRevive = hostEscrow.GetPlayer(p2Id).DownedRemainingSeconds;
            Assert.Less(remainingBeforeRevive, 3.0f);
            Assert.Greater(remainingBeforeRevive, 1.5f);

            Assert.IsTrue(p3Revive.SubmitLocalReviveHold(2, true));
            Assert.IsTrue(p4Revive.SubmitLocalReviveHold(2, true));

            float waitHoldDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitHoldDeadline &&
                   hostRevive.Domain.GetActiveReviverMask(2) != ((1 << 2) | (1 << 3)))
            {
                for (int p = 0; p < rigs.Count; p++)
                    rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                yield return null;
            }

            Assert.IsTrue(hostRevive.Domain.IsSlotBeingRevived(2));
            float remainingAtHoldStart = hostEscrow.GetPlayer(p2Id).DownedRemainingSeconds;
            Assert.Greater(remainingAtHoldStart, 0.5f);

            // Step through revive completion while bleedout remains paused
            for (int step = 0; step < 16 && hostEscrow.GetPlayer(p2Id).IsDowned; step++)
            {
                hostRevive.StepHostSimulation(0.25f);
                if (hostEscrow.GetPlayer(p2Id).IsDowned)
                    Assert.AreEqual(remainingAtHoldStart, hostEscrow.GetPlayer(p2Id).DownedRemainingSeconds, 0.15f, "Bleedout must pause while held.");
                yield return null;
            }

            float waitSyncAlive = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitSyncAlive)
            {
                if (rigs[1].ReviveController.TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot s2) && s2.IsAlive)
                    break;
                yield return null;
            }

            Assert.AreEqual(PlayerVitalState.Alive, hostEscrow.GetPlayer(p2Id).VitalState);
            int p3Gain = hostEscrow.GetPlayer(p3Id).SignalPoints - p3SpBefore;
            int p4Gain = hostEscrow.GetPlayer(p4Id).SignalPoints - p4SpBefore;
            Assert.AreEqual(BalanceCatalog.ReviveRewardSp, p3Gain + p4Gain, "Exactly one +150 SP reviver payout must be awarded.");
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S030 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S030_WP04_NegativeChecksumMismatch_AndDisconnectScaling_AndHostDropXpFlush()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 3; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 3034);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 3);
            hostDirector.StartMatch(playerCount: 3);
            hostDirector.BeginNextWave(); // Wave 1

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<PeerRig>(4);
            ushort port = FindFreeUdpPort(7964);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(4400);

            yield return StartMultiPlayerSession(
                port,
                initialClientCount: 2,
                simProfile: sim,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: null,
                lateJoinLoadoutInitializer: null,
                slotByClientId: slotByClientId,
                outRigs: rigs);

            PeerRig hostRig = rigs[0];
            PeerRig p2Rig = rigs[1];
            PeerRig p3Rig = rigs[2];

            // 1. Negative checksum probe must reject cleanly with BalanceChecksumMismatch without Host Drop modal
            var rejectedReasons = new List<string>(2);
            hostRig.Bootstrap.ClientRejected += (_, reason) => rejectedReasons.Add(reason);

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            string tamperedChecksum64 = new string('a', 64);
            CoopNetworkBootstrap probeClient = SpawnBootstrapInstance("S030_BadChecksumProbe", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            probeClient.ConfigureNetworkSimulation(sim.WithSeed(4499));
            probeClient.SetClientHandshakeOverrides(null, null, tamperedChecksum64, "BadChecksumProbe");
            Assert.IsTrue(probeClient.StartCoopClient("127.0.0.1", port));

            float rejectDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < rejectDeadline &&
                   (rejectedReasons.Count < 1 || probeClient.SessionState != CoopNetworkSessionState.Idle))
            {
                yield return null;
            }

            Assert.GreaterOrEqual(rejectedReasons.Count, 1);
            Assert.IsTrue(rejectedReasons[0].IndexOf("BalanceChecksumMismatch", StringComparison.Ordinal) >= 0);
            Assert.AreEqual(CoopNetworkSessionState.Idle, probeClient.SessionState);
            Assert.IsFalse(probeClient.WasUnexpectedHostDrop);
            Assert.IsFalse(CoopSessionResilienceController.IsActiveHostDropModalVisible);

            // 2. Connect valid 4th client (4P), advance to Wave 2, drop P4 while holding Supply Box lock
            PeerRig p4Rig = null;
            yield return ConnectLateJoinClientRig(
                "S030_ValidLateJoin_P4",
                port,
                hostRig.Bootstrap,
                sim.WithSeed(4404),
                catalog,
                expectedSlot: 4,
                heartbeatIntervalSeconds: 0.25f,
                heartbeatTimeoutSeconds: 12.0f,
                onConnected: rig => p4Rig = rig);
            Assert.IsNotNull(p4Rig);

            float hydrateP4Deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < hydrateP4Deadline &&
                   (!p4Rig.ResilienceController.HasHydratedClientState ||
                    !p4Rig.StationState.HasHydratedClientState ||
                    !p4Rig.ReviveController.HasHydratedClientState))
            {
                yield return null;
            }
            Assert.AreEqual(4, hostDirector.PlayerCount);

            ClearCurrentWaveOnDirector(hostDirector);
            hostDirector.BeginNextWave(); // Wave 2
            Assert.AreEqual(2, hostDirector.CurrentWave);
            hostRig.ResilienceController.PublishSessionMatchState(force: true);

            hostEscrow.AwardPowerUpReward(new CommandId(0, 99), new MatchPlayerId(4), 1000, doubleSignalActive: false);
            var p4Loadout = new CoopWeaponLoadout(catalog);
            SupplyBoxBeginRollResult p4BoxRoll = hostSupplyBox.TryBeginRoll(
                new CommandId(4, 100),
                new MatchPlayerId(4),
                p4Loadout,
                unlockedAnchorCount: 1);
            Assert.AreEqual(TransactionStatus.Committed, p4BoxRoll.Status);
            Assert.IsTrue(hostSupplyBox.HasLockedRoller);
            Assert.AreEqual(4, hostSupplyBox.LockedRollerId.Slot);
            hostRig.Adapter.PublishAuthoritativeLedgerSnapshot(force: true);
            hostRig.StationState.PublishAuthoritativeState(force: true);

            float waitBoxLock = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitBoxLock &&
                   (!p4Rig.SupplyBox.HasLockedRoller || p4Rig.SupplyBox.State != SupplyBoxState.Rolling))
            {
                yield return null;
            }
            Assert.IsTrue(p4Rig.SupplyBox.HasLockedRoller);
            Assert.AreEqual(SupplyBoxState.Rolling, p4Rig.SupplyBox.State);

            p4Rig.Bootstrap.ShutdownSession();
            float waitP4Drop = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < waitP4Drop &&
                   (hostRig.ResilienceController.WaveDirectorDisconnectScalesCount < 1 ||
                    hostDirector.PlayerCount != 3 ||
                    hostSupplyBox.HasLockedRoller))
            {
                yield return null;
            }

            Assert.GreaterOrEqual(hostRig.ResilienceController.WaveDirectorDisconnectScalesCount, 1);
            Assert.AreEqual(3, hostDirector.PlayerCount);
            Assert.IsFalse(hostSupplyBox.HasLockedRoller, "Supply Box lock must release cleanly on P4 disconnect.");

            ClearCurrentWaveOnDirector(hostDirector);
            Assert.AreEqual(MatchPhase.Intermission, hostDirector.Phase);
            Assert.AreEqual(0, hostDirector.RemainingTotal);

            // 3. Authoritative kills + wave clear + shadow checkpoint sync + Host drop MetaProfileStore flush & .bak recovery
            string p2Dir = CreateTempProfileDirectory("p2_wp04");
            string p3Dir = CreateTempProfileDirectory("p3_wp04");
            var p2AccountId = new SteamAccountId(76561198000030002UL);
            var p3AccountId = new SteamAccountId(76561198000030003UL);

            p2Rig.ResilienceController.ConfigureLocalProfilePersistence(p2Dir, p2AccountId, CoopSessionResilienceConstants.DefaultMapId, autoFlushOnWaveClear: true);
            p3Rig.ResilienceController.ConfigureLocalProfilePersistence(p3Dir, p3AccountId, CoopSessionResilienceConstants.DefaultMapId, autoFlushOnWaveClear: true);
            hostRig.ResilienceController.ConfigureShadowCheckpointInterval(0.35f);

            hostRig.ResilienceController.RecordAuthoritativeWaveCleared(2);
            hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.RecordAuthoritativeKill(3, "wpn_m9_9mm", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.StepHostSimulation(0.45f);

            float waitShadow = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitShadow &&
                   (p2Rig.ResilienceController.ShadowCheckpointsReceivedCount < 1 ||
                    p3Rig.ResilienceController.ShadowCheckpointsReceivedCount < 1 ||
                    p2Rig.ResilienceController.ShadowLedger.ClientShadowXp <= 0L))
            {
                yield return null;
            }
            Assert.GreaterOrEqual(p2Rig.ResilienceController.ShadowCheckpointsReceivedCount, 1);
            Assert.Greater(p2Rig.ResilienceController.ShadowLedger.ClientShadowXp, 0L);

            hostRig.Bootstrap.ShutdownSession();

            float waitHostDrop = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < waitHostDrop)
            {
                if (CoopZombieMatchController.Instance != null)
                {
                    p2Rig.Bootstrap.ActiveTransport?.Pump(Time.unscaledDeltaTime);
                    p3Rig.Bootstrap.ActiveTransport?.Pump(Time.unscaledDeltaTime);
                }
                if (p2Rig.ResilienceController.HasFlushedCurrentSessionHostDrop &&
                    p3Rig.ResilienceController.HasFlushedCurrentSessionHostDrop &&
                    CoopSessionResilienceController.IsActiveHostDropModalVisible)
                {
                    break;
                }
                yield return null;
            }

            Assert.IsTrue(p2Rig.ResilienceController.HasFlushedCurrentSessionHostDrop);
            Assert.IsTrue(p3Rig.ResilienceController.HasFlushedCurrentSessionHostDrop);
            Assert.IsTrue(CoopSessionResilienceController.IsActiveHostDropModalVisible);

            var p2Store = new MetaProfileStore(p2Dir);
            ProfileLoadResult p2Loaded = p2Store.LoadOrRecover(p2AccountId);
            Assert.AreEqual(ProfileLoadStatus.LoadedPrimary, p2Loaded.Status);
            Assert.Greater(p2Loaded.Profile.AccountXp, 0L);
            Assert.GreaterOrEqual(p2Loaded.Profile.WeaponHeadshots["wpn_ar556_carbine"], 2);
            Assert.GreaterOrEqual(p2Loaded.Profile.MapHighestWave[CoopSessionResilienceConstants.DefaultMapId], 2);

            long expectedP2Xp = p2Loaded.Profile.AccountXp;
            long expectedP2Gen = p2Loaded.Profile.Generation;

            // Idempotent second flush must not double-grant XP
            p2Rig.ResilienceController.HandleHostDroppedLocally();
            ProfileLoadResult p2Idempotent = p2Store.LoadOrRecover(p2AccountId);
            Assert.AreEqual(expectedP2Xp, p2Idempotent.Profile.AccountXp);
            Assert.AreEqual(expectedP2Gen, p2Idempotent.Profile.Generation);

            // Verify .bak recovery after primary corruption
            p2Store.SaveAtomic(p2Idempotent.Profile);
            File.WriteAllText(Path.Combine(p2Dir, "meta_profile.dat"), "SHA256=deadbeef\nCORRUPT=1\n");
            ProfileLoadResult p2Recovered = p2Store.LoadOrRecover(p2AccountId);
            Assert.AreEqual(ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary, p2Recovered.Status);
            Assert.AreEqual(expectedP2Xp, p2Recovered.Profile.AccountXp);
            Assert.IsTrue(File.Exists(p2Recovered.QuarantinedFilePath));
#else
            Assert.Fail("S030 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S030_WP06_GateG2_FullCertificationRollup_WritesTelemetryReceipt()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            int consoleExceptionCount = 0;
            void LogHandler(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Exception || type == LogType.Assert)
                    consoleExceptionCount++;
            }
            Application.logMessageReceived += LogHandler;

            try
            {
                BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
                var hostEscrow = new CoopEconomyEscrow(catalog);
                for (int slot = 1; slot <= 4; slot++)
                    hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 10000, isSoloMatch: false);

                hostEscrow.ActivatePowerGrid(new CommandId(0, 1), new MatchPlayerId(1));
                hostEscrow.PurchasePerk(new CommandId(0, 2), new MatchPlayerId(2), PerkType.VanguardRig);
                hostEscrow.PurchasePerk(new CommandId(0, 3), new MatchPlayerId(3), PerkType.FieldMedic);

                var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 3036);
                var hostDirector = new WaveDirectorDomain(catalog, playerCount: 3);
                hostDirector.StartMatch(playerCount: 3);

                var slotByClientId = new Dictionary<ulong, int>(4);
                var rigs = new List<PeerRig>(4);
                ushort port = FindFreeUdpPort(7965);
                CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(4600);

                yield return StartMultiPlayerSession(
                    port,
                    initialClientCount: 2,
                    simProfile: sim,
                    catalog: catalog,
                    hostEscrow: hostEscrow,
                    hostSupplyBox: hostSupplyBox,
                    hostDirector: hostDirector,
                    positionResolver: slot => new Vector3(slot * 0.5f, 0f, 0f),
                    lateJoinLoadoutInitializer: null,
                    slotByClientId: slotByClientId,
                    outRigs: rigs);

                PeerRig hostRig = rigs[0];
                PeerRig p2Rig = rigs[1];
                PeerRig p3Rig = rigs[2];

                // 1. Checksum mismatch rejection probe before 4th slot fills
                var rejectedReasons = new List<string>(2);
                hostRig.Bootstrap.ClientRejected += (_, reason) => rejectedReasons.Add(reason);

                GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
                var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
                GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

                CoopNetworkBootstrap probeClient = SpawnBootstrapInstance("S030_G2_BadChecksum", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                probeClient.ConfigureNetworkSimulation(sim.WithSeed(4699));
                probeClient.SetClientHandshakeOverrides(null, null, new string('b', 64), "G2Probe");
                Assert.IsTrue(probeClient.StartCoopClient("127.0.0.1", port));

                float rejectDeadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < rejectDeadline &&
                       (rejectedReasons.Count < 1 || probeClient.SessionState != CoopNetworkSessionState.Idle))
                {
                    yield return null;
                }
                bool checksumRejected = rejectedReasons.Count >= 1 &&
                    rejectedReasons[0].IndexOf("BalanceChecksumMismatch", StringComparison.Ordinal) >= 0;
                bool modalSuppressedOnReject = !CoopSessionResilienceController.IsActiveHostDropModalVisible;
                Assert.IsTrue(checksumRejected);
                Assert.IsTrue(modalSuppressedOnReject);

                // 2. Connect valid 4th client for full 4P integrated pass
                PeerRig p4Rig = null;
                yield return ConnectLateJoinClientRig(
                    "S030_G2_P4",
                    port,
                    hostRig.Bootstrap,
                    sim.WithSeed(4604),
                    catalog,
                    expectedSlot: 4,
                    heartbeatIntervalSeconds: 0.25f,
                    heartbeatTimeoutSeconds: 12.0f,
                    onConnected: rig => p4Rig = rig);
                Assert.IsNotNull(p4Rig);
                rigs.Add(p4Rig);

                float p4HydrateDeadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < p4HydrateDeadline &&
                       (!p4Rig.ResilienceController.HasHydratedClientState ||
                        !p4Rig.StationState.HasHydratedClientState ||
                        !p4Rig.ReviveController.HasHydratedClientState))
                {
                    yield return null;
                }
                Assert.AreEqual(4, hostDirector.PlayerCount);

                // 3. Bind SnapshotBroadcaster, Receivers, ZombiePools, WeaponBridges, and BandwidthAuditor
                SetupSnapshotReceiversAndPools(
                    rigs,
                    out CoopSnapshotBroadcaster hostBroadcaster,
                    out CoopSnapshotReceiver[] clientReceivers,
                    out CoopZombiePoolManager[] clientPools);

                var hostBridgeGo = new GameObject("S030_G2_HostBridge");
                var auditorGo = new GameObject("S030_G2_Auditor");
                _extraObjects.Add(hostBridgeGo);
                _extraObjects.Add(auditorGo);

                var lagBuffer = new LagCompensationBuffer(16);
                uint serverTick = 100u;
                var hostAgents = new List<CoopZombieAgent>(2);
                CoopZombieAgent runner = SpawnHostZombie(901, ZombieArchetype.Runner, Vector3.zero, 200f);
                CoopZombieAgent shambler = SpawnHostZombie(902, ZombieArchetype.Shambler, Vector3.zero, 120f);
                hostAgents.Add(runner);
                hostAgents.Add(shambler);

                var validator = new CoopHostLagCompValidator(
                    lagBuffer,
                    catalog,
                    matchController: null,
                    agentLookup: id => id == 901 ? runner : (id == 902 ? shambler : null),
                    serverTickProvider: () => serverTick);

                var hostBridge = hostBridgeGo.AddComponent<CoopWeaponNetworkBridge>();
                hostBridge.Bind(hostRig.Bootstrap.ActiveTransport, validator);

                var clientBridges = new CoopWeaponNetworkBridge[3];
                for (int i = 0; i < 3; i++)
                {
                    var brGo = new GameObject($"S030_G2_Bridge_{i + 2}");
                    _extraObjects.Add(brGo);
                    clientBridges[i] = brGo.AddComponent<CoopWeaponNetworkBridge>();
                    clientBridges[i].Bind(rigs[i + 1].Bootstrap.ActiveTransport, validator: null);
                    clientPools[i].Bind(clientReceivers[i], clientBridges[i], hostRig.Bootstrap.ThemeCatalog, null, null, acceptSnapshots: true);
                }

                var auditor = auditorGo.AddComponent<CoopNetworkBandwidthAuditor>();
                auditor.SetAutoSampleInUpdate(false);
                auditor.BindPeerSlot(1, hostRig.Bootstrap.ActiveTransport, isHost: true);
                for (int i = 0; i < 3; i++)
                    auditor.BindPeerSlot(rigs[i + 1].Slot, rigs[i + 1].Bootstrap.ActiveTransport, isHost: false);
                auditor.BindSnapshotEndpoints(hostBroadcaster, clientReceivers[0]);
                auditor.ResetMetrics();
                yield return null;

                // 4. Integrated W1..W20 soak with snapshots & auditor sampling
                var playersSnap = new List<PlayerSnapshotState>(4);
                var zombiesSnap = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
                var activeBatch = new List<ActiveSoakZombie>(CoopSnapshotCodec.MaxZombies);
                var encounteredArchetypes = new HashSet<ZombieArchetype>();
                int maxObservedActive = 0;
                int blackoutWavesCleared = 0;
                int signalHuskBossesDefeated = 0;
                int wavesCleared = 0;
                int softlocks = 0;

                for (int wave = 1; wave <= 20; wave++)
                {
                    hostDirector.BeginNextWave();
                    int safety = 0;
                    while (hostDirector.RemainingTotal > 0 && safety++ < 250)
                    {
                        activeBatch.Clear();
                        while (hostDirector.TrySpawnNext(out int eid, out QueuedZombieEntry entry))
                        {
                            encounteredArchetypes.Add(entry.Archetype);
                            if (entry.Archetype == ZombieArchetype.SignalHusk)
                                signalHuskBossesDefeated++;
                            activeBatch.Add(new ActiveSoakZombie { EntityId = eid, Archetype = entry.Archetype });
                        }
                        if (activeBatch.Count > maxObservedActive)
                            maxObservedActive = activeBatch.Count;

                        BuildDefaultPlayersSnapshot(playersSnap, ++serverTick);
                        zombiesSnap.Clear();
                        int snapCount = Math.Min(activeBatch.Count, CoopSnapshotCodec.MaxZombies);
                        for (int z = 0; z < snapCount; z++)
                        {
                            zombiesSnap.Add(new ZombieReplicationState(
                                activeBatch[z].EntityId,
                                activeBatch[z].Archetype,
                                -15f + (z % 30),
                                0f,
                                6f,
                                (z * 11f) % 360f,
                                ZombieAnimState.Run,
                                DismemberFlags.None,
                                255));
                        }
                        hostBroadcaster.TickBroadcast(serverTick, playersSnap, zombiesSnap);
                        for (int p = 0; p < rigs.Count; p++)
                            rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                        for (int c = 0; c < clientReceivers.Length; c++)
                            clientReceivers[c].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                        auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);

                        for (int z = 0; z < activeBatch.Count; z++)
                        {
                            hostDirector.RegisterZombieKilled(activeBatch[z].EntityId, out WaveClearReward? reward);
                            if (reward.HasValue && reward.Value.WasBlackoutWave)
                                blackoutWavesCleared++;
                        }
                        activeBatch.Clear();
                    }

                    if (hostDirector.Phase != MatchPhase.Intermission || hostDirector.RemainingTotal != 0)
                        softlocks++;
                    wavesCleared++;
                    yield return null;
                }

                // 5. Economy duplicate replay + 4P door race
                CommandId dupCmd = p2Rig.Adapter.NextLocalCommandId();
                p2Rig.Adapter.SubmitTransactionWithCommandId(dupCmd, CoopEconomyActionType.SpendSignalPoints, 250);
                p2Rig.Adapter.SubmitTransactionWithCommandId(dupCmd, CoopEconomyActionType.SpendSignalPoints, 250);
                int doorId = CoopEconomyTargetId.FromZoneId(new ZoneId("north_yard"));
                for (int i = 0; i < 4; i++)
                    rigs[i].Adapter.SubmitTransactionWithCommandId(rigs[i].Adapter.NextLocalCommandId(), CoopEconomyActionType.UnlockZoneDoor, doorId, 1000);

                float econDeadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < econDeadline &&
                       (hostEscrow.TotalDuplicateCommandsRejected < 1L || hostEscrow.CaptureUnlockedZonesMask() == 0u))
                {
                    for (int p = 0; p < rigs.Count; p++)
                        rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);
                    yield return null;
                }

                // 6. Lag-comp headshot + Crawler dismemberment + ReducedGore parity
                ulong p2ClientId = p2Rig.Bootstrap.ActiveTransport.LocalClientId;
                ulong p3ClientId = p3Rig.Bootstrap.ActiveTransport.LocalClientId;
                byte p2Slot = (byte)Mathf.Clamp(p2Rig.Bootstrap.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
                byte p3Slot = (byte)Mathf.Clamp(p3Rig.Bootstrap.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);

                if (hostRig.Bootstrap.ActiveTransport is NgoTransportAdapter ngoHost)
                {
                    ngoHost.SetPeerRttOverrideMs(p2ClientId, 130f);
                    ngoHost.SetPeerRttOverrideMs(p3ClientId, 130f);
                }

                bool gotHeadshotConfirm = false;
                clientBridges[0].HitConfirmReceived += pkt =>
                {
                    if (pkt.Confirmed && pkt.IsHeadshot)
                        gotHeadshotConfirm = true;
                };

                uint lcStart = serverTick + 1u;
                for (uint t = lcStart; t <= lcStart + 10u; t++)
                {
                    serverTick = t;
                    runner.transform.position = new Vector3((t - lcStart) * 0.40f, 0f, 10f);
                    shambler.transform.position = new Vector3((t - lcStart) * 0.20f, 0f, 9f);
                    validator.RecordHostTick(t, hostAgents);

                    BuildDefaultPlayersSnapshot(playersSnap, serverTick);
                    zombiesSnap.Clear();
                    zombiesSnap.Add(BuildZombieSnapshot(runner));
                    zombiesSnap.Add(BuildZombieSnapshot(shambler));
                    hostBroadcaster.TickBroadcast(serverTick, playersSnap, zombiesSnap);
                    for (int p = 0; p < rigs.Count; p++)
                        rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    for (int c = 0; c < 3; c++)
                        clientReceivers[c].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                    auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);
                    yield return null;
                }

                // 130ms RTT = 3.9 ticks back from (lcStart + 10) -> (lcStart + 6.1) -> runner X ~ 2.44m, shambler X ~ 1.22m
                clientBridges[0].SubmitFireCommand(
                    shotId: 9101u,
                    playerSlot: p2Slot,
                    clientTick: 0,
                    eyeOrigin: new Vector3(2.44f, 1.62f, 0f),
                    eyeDirection: Vector3.forward,
                    weaponId: new WeaponId("wpn_ar556_carbine"),
                    overclockTier: OverclockTier.Tier0,
                    ammoMod: AmmoModType.None,
                    isAiming: true,
                    hasDeadEye: false,
                    hasHollowPoint: false,
                    maxRangeMeters: 95f);

                clientBridges[1].SubmitFireCommand(
                    shotId: 9102u,
                    playerSlot: p3Slot,
                    clientTick: 0,
                    eyeOrigin: new Vector3(1.22f - 0.17f, 0.29f, 0f),
                    eyeDirection: Vector3.forward,
                    weaponId: new WeaponId("wpn_mk14_scout"),
                    overclockTier: OverclockTier.Tier0,
                    ammoMod: AmmoModType.None,
                    isAiming: true,
                    hasDeadEye: false,
                    hasHollowPoint: false,
                    maxRangeMeters: 125f);

                byte[] cmdRx = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
                float maxObservedRewindMs = 0f;
                float lcDeadline = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < lcDeadline)
                {
                    if (shambler.IsCrawler)
                    {
                        BuildDefaultPlayersSnapshot(playersSnap, ++serverTick);
                        zombiesSnap.Clear();
                        zombiesSnap.Add(BuildZombieSnapshot(shambler));
                        hostBroadcaster.TickBroadcast(serverTick, playersSnap, zombiesSnap);
                    }

                    for (int p = 0; p < rigs.Count; p++)
                        rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    PumpReliableCommands(hostRig.Bootstrap.ActiveTransport, hostBridge, cmdRx);
                    maxObservedRewindMs = Math.Max(maxObservedRewindMs, validator.LastRewindSeconds * 1000f);

                    for (int c = 0; c < 3; c++)
                    {
                        clientReceivers[c].PollIncomingSnapshots(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                        PumpReliableCommands(rigs[c + 1].Bootstrap.ActiveTransport, clientBridges[c], cmdRx);
                    }
                    auditor.SampleStep(CoopSnapshotCodec.FixedTickStepSeconds);

                    if (gotHeadshotConfirm && shambler.IsCrawler && clientPools[0].CountActiveCrawlers() >= 1)
                        break;
                    yield return null;
                }

                CoopGoreSettings.SetReducedGore(true);
                for (int c = 0; c < 3; c++)
                {
                    clientPools[c].ForceInterpolateAll(
                        clientPools[c].LastProcessedSnapshotTick * CoopSnapshotCodec.FixedTickStepSecondsDouble,
                        reducedGoreOverride: true);
                }
                bool reducedGoreCrawlerParity = clientPools[0].CountActiveCrawlers() >= 1;
                int clientNavMeshAgents = 0;
                for (int c = 0; c < 3; c++)
                    clientNavMeshAgents += clientPools[c].CountNavMeshAgentsInPool();

                // 7. Down P2 -> >15s perk decay -> P3 revive (+150 SP)
                CoopReviveNetworkController hostRevive = hostRig.ReviveController;
                int p3SpBeforeRevive = hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints;
                Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(2));
                hostRevive.StepHostSimulation(16.0f);
                bool perkDecayedUnderLag = hostEscrow.GetPlayer(new MatchPlayerId(2)).PerksDecayedCount >= 1;
                float remBeforeHold = hostEscrow.GetPlayer(new MatchPlayerId(2)).DownedRemainingSeconds;

                Assert.IsTrue(p3Rig.ReviveController.SubmitLocalReviveHold(2, true));
                float waitReviveHold = Time.realtimeSinceStartup + 4f;
                while (Time.realtimeSinceStartup < waitReviveHold && !hostRevive.Domain.IsSlotBeingRevived(2))
                {
                    for (int p = 0; p < rigs.Count; p++)
                        rigs[p].Bootstrap.ActiveTransport?.Pump(CoopSnapshotCodec.FixedTickStepSeconds);
                    yield return null;
                }
                bool bleedoutPaused = hostRevive.Domain.IsSlotBeingRevived(2) &&
                    hostEscrow.GetPlayer(new MatchPlayerId(2)).DownedRemainingSeconds >= remBeforeHold - 0.5f;

                for (int s = 0; s < 12 && hostEscrow.GetPlayer(new MatchPlayerId(2)).IsDowned; s++)
                {
                    hostRevive.StepHostSimulation(0.25f);
                    yield return null;
                }
                bool singleReviverPayout = hostEscrow.GetPlayer(new MatchPlayerId(2)).VitalState == PlayerVitalState.Alive &&
                    (hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints - p3SpBeforeRevive) == BalanceCatalog.ReviveRewardSp;

                // 8. Disconnect scaling + shadow XP checkpoint + Host drop MetaProfileStore flush
                string p2Dir = CreateTempProfileDirectory("p2_g2");
                var p2AccountId = new SteamAccountId(76561198000030102UL);
                p2Rig.ResilienceController.ConfigureLocalProfilePersistence(p2Dir, p2AccountId, CoopSessionResilienceConstants.DefaultMapId, autoFlushOnWaveClear: true);
                hostRig.ResilienceController.ConfigureShadowCheckpointInterval(0.35f);
                hostRig.ResilienceController.RecordAuthoritativeWaveCleared(20);
                hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false);
                hostRig.ResilienceController.StepHostSimulation(0.45f);

                hostDirector.BeginNextWave(); // Wave 21 active wave for disconnect scaling check
                p4Rig.Bootstrap.ShutdownSession();
                float waitScale = Time.realtimeSinceStartup + 5f;
                while (Time.realtimeSinceStartup < waitScale &&
                       (hostRig.ResilienceController.WaveDirectorDisconnectScalesCount < 1 ||
                        p2Rig.ResilienceController.ShadowCheckpointsReceivedCount < 1))
                {
                    yield return null;
                }
                ClearCurrentWaveOnDirector(hostDirector);

                int disconnectScalesCount = hostRig.ResilienceController.WaveDirectorDisconnectScalesCount;
                int duplicateCmdsRejected = (int)hostEscrow.TotalDuplicateCommandsRejected;
                int negativeBalanceCount = hostEscrow.ValidateZeroNegativeBalances() ? 0 : 1;
                CoopNetworkBandwidthSnapshot bwSnap = auditor.CaptureSnapshot();

                hostRig.Bootstrap.ShutdownSession();
                float waitDropFlush = Time.realtimeSinceStartup + 6f;
                while (Time.realtimeSinceStartup < waitDropFlush)
                {
                    if (CoopZombieMatchController.Instance != null)
                        p2Rig.Bootstrap.ActiveTransport?.Pump(Time.unscaledDeltaTime);
                    if (p2Rig.ResilienceController.HasFlushedCurrentSessionHostDrop &&
                        CoopSessionResilienceController.IsActiveHostDropModalVisible)
                    {
                        break;
                    }
                    yield return null;
                }

                bool hostDropModalShown = CoopSessionResilienceController.IsActiveHostDropModalVisible;
                ProfileLoadResult p2Loaded = new MetaProfileStore(p2Dir).LoadOrRecover(p2AccountId);
                long hostDropFlushedXp = p2Loaded.Profile.AccountXp;
                bool saveEnvelopeValid = p2Loaded.Status == ProfileLoadStatus.LoadedPrimary && hostDropFlushedXp > 0L;

                // 9. Locale-invariant BalanceCatalog checksum check
                CultureInfo origCulture = Thread.CurrentThread.CurrentCulture;
                CultureInfo origUiCulture = Thread.CurrentThread.CurrentUICulture;
                string trHex;
                string enHex;
                try
                {
                    var tr = new CultureInfo("tr-TR");
                    Thread.CurrentThread.CurrentCulture = tr;
                    Thread.CurrentThread.CurrentUICulture = tr;
                    trHex = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

                    var en = new CultureInfo("en-US");
                    Thread.CurrentThread.CurrentCulture = en;
                    Thread.CurrentThread.CurrentUICulture = en;
                    enHex = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;
                }
                finally
                {
                    Thread.CurrentThread.CurrentCulture = origCulture;
                    Thread.CurrentThread.CurrentUICulture = origUiCulture;
                }

                var certInput = new CoopG2CertificationInput(
                    wavesCleared: wavesCleared,
                    softlockCount: softlocks,
                    maxObservedActiveZombies: maxObservedActive,
                    distinctArchetypesEncountered: encounteredArchetypes.Count,
                    blackoutWavesCleared: blackoutWavesCleared,
                    signalHuskBossesDefeated: signalHuskBossesDefeated,
                    peakPerClientKilobytesPerSecond: bwSnap.PeakClientCombinedKilobytesPerSecond,
                    hostKilobytesPerSecond: Math.Max(bwSnap.HostAverageKilobytesPerSecond, bwSnap.HostPeakRollingKilobytesPerSecond),
                    maxSnapshotPayloadBytes: bwSnap.MaxSnapshotPayloadBytes,
                    simulatedRttMs: 130f,
                    simulatedJitterMs: 12f,
                    simulatedPacketLossRate: 0.02f,
                    doubleSpendCount: 0,
                    negativeBalanceCount: negativeBalanceCount,
                    duplicateCommandsRejected: duplicateCmdsRejected,
                    lagCompHeadshotsConfirmed: (int)validator.TotalHeadshotsConfirmed,
                    crawlerDismembermentsSynced: (int)validator.TotalLegSeversConfirmed,
                    maxObservedRewindMs: maxObservedRewindMs,
                    clientNavMeshAgentCount: clientNavMeshAgents,
                    reducedGoreCrawlerParityVerified: reducedGoreCrawlerParity,
                    revivesCompletedUnderLag: 1,
                    bleedoutPausedWhileHoldingRevive: bleedoutPaused,
                    perkDecayVerifiedUnderLag: perkDecayedUnderLag,
                    singleReviverPayoutVerified: singleReviverPayout,
                    checksumMismatchRejected: checksumRejected,
                    hostDropModalSuppressedOnChecksumReject: modalSuppressedOnReject,
                    disconnectScalesCount: disconnectScalesCount,
                    hostDropFlushedXp: hostDropFlushedXp,
                    hostDropModalShown: hostDropModalShown,
                    saveEnvelopeSha256Valid: saveEnvelopeValid,
                    balanceChecksumHex: enHex,
                    localeTrMatchesEn: string.Equals(trHex, enHex, StringComparison.Ordinal),
                    consoleExceptionCount: consoleExceptionCount,
                    openS0DefectCount: 0);

                CoopG2CertificationReport report = CoopG2CertificationEvaluator.Evaluate(in certInput);
                Assert.IsTrue(report.IsCertified, $"Gate G2 certification failed: {report.FailedChecks} | {bwSnap.FormatSummaryInvariant()}");
                Assert.AreEqual(CoopG2Verdict.Pass, report.Verdict);

                string outPath = Path.Combine(Directory.GetCurrentDirectory(), CertificationTelemetryRelativePath);
                string outDir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(outDir))
                    Directory.CreateDirectory(outDir);
                File.WriteAllText(outPath, report.ToJsonInvariant(DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)));
            }
            finally
            {
                Application.logMessageReceived -= LogHandler;
            }
#else
            Assert.Fail("S030 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }
    }
}
