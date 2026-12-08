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
    /// S029 Bucket B &amp; Bucket C Verification Suite (WP-01 through WP-06):
    /// Live 4-Player (1 Host + 3 Clients) Unity NGO 2.12.0 verification of:
    /// 4P -&gt; 2P -&gt; 1P disconnect scaling without softlock, Supply Box lock release &amp; active revive cancellation,
    /// Waves 1..3 late-join approval with starter M9 (500 SP) &amp; full NetVar hydration,
    /// deterministic Wave 4 late-join rejection without triggering Host Drop modal,
    /// periodic shadow XP checkpoints + deliberate Host kill atomic MetaProfileStore flush &amp; modal,
    /// and Bucket C (130 ms RTT, 12 ms jitter, 2% loss) &lt;= 80 KB/s bandwidth telemetry receipt.
    /// </summary>
    [TestFixture]
    public sealed class CoopDisconnectMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string TelemetryOutputRelativePath = "Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence/S029_BucketC_4P_Telemetry.json";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();
        private readonly List<string> _tempDirectories = new List<string>();

        private sealed class ResiliencePeerRig
        {
            public CoopNetworkBootstrap Bootstrap;
            public CoopEconomyEscrow Escrow;
            public CoopSupplyBoxService SupplyBox;
            public CoopEconomyNetworkAdapter Adapter;
            public CoopStationNetworkState StationState;
            public CoopReviveNetworkController ReviveController;
            public CoopSessionResilienceController ResilienceController;
        }

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;
            CoopSessionResilienceController.ResetGlobalHostDropModal();

            Scene isolated = SceneManager.CreateScene($"S029_Disconnect_{++_sceneSeq}");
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
                    Debug.LogWarning($"[S029] Temp directory cleanup skipped for {dir}: {ex.Message}");
                }
            }
            _tempDirectories.Clear();

            yield return null;
        }

        private string CreateTempProfileDirectory(string label)
        {
            string dir = Path.Combine(Path.GetTempPath(), $"ls_cz_s029_{label}_{Guid.NewGuid():N}");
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

            var holder = new GameObject("S029_RuntimePlayerPrefabHolder");
            holder.SetActive(false);
            _extraObjects.Add(holder);

            GameObject clone = UnityEngine.Object.Instantiate(basePlayerPrefab, holder.transform);
            clone.name = "S029_PF_Net_CoopPlayer";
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
            Assert.Fail("S029 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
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

        private static void AdvanceWaveDirectorToWave(WaveDirectorDomain director, int targetWave)
        {
            var activeIds = new List<int>(64);
            while (director.CurrentWave < targetWave)
            {
                director.BeginNextWave();
                if (director.CurrentWave >= targetWave)
                    break;

                int safety = 0;
                while (director.RemainingTotal > 0 && safety++ < 500)
                {
                    while (director.TrySpawnNext(out int entityId, out _))
                        activeIds.Add(entityId);

                    for (int i = 0; i < activeIds.Count; i++)
                        director.RegisterZombieKilled(activeIds[i], out _);
                    activeIds.Clear();
                }

                Assert.AreEqual(MatchPhase.Intermission, director.Phase,
                    $"Wave {director.CurrentWave} must clear cleanly to Intermission.");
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

#if LS_HAS_NGO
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
            List<ResiliencePeerRig> outRigs,
            bool configureShortHeartbeat = false)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefabAsset);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            slotByClientId[NetworkManager.ServerClientId] = 1;

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S029_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            host.SetCurrentWaveProvider(() => hostDirector.CurrentWave);
            if (configureShortHeartbeat)
                host.ConfigureHeartbeatSettings(0.2f, 1.2f);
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
                CoopNetworkBootstrap client = SpawnBootstrapInstance($"S029_Client_{i + 2}", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                if (configureShortHeartbeat)
                    client.ConfigureHeartbeatSettings(0.2f, 1.2f);
                if (simProfile.HasValue)
                    client.ConfigureNetworkSimulation(simProfile.Value.WithSeed(8900 + i));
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

            outRigs.Add(new ResiliencePeerRig
            {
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
                var clientSupplyBox = new CoopSupplyBoxService(catalog, clientEscrow, seed: 2910 + i);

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

                outRigs.Add(new ResiliencePeerRig
                {
                    Bootstrap = client,
                    Escrow = clientEscrow,
                    SupplyBox = clientSupplyBox,
                    Adapter = clientAdapter,
                    StationState = clientStation,
                    ReviveController = clientRevive,
                    ResilienceController = clientResilience
                });
            }

            float hydrateDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < hydrateDeadline)
            {
                bool allHydrated = true;
                for (int i = 1; i < outRigs.Count; i++)
                {
                    ResiliencePeerRig rig = outRigs[i];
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
            bool configureShortHeartbeat,
            Action<ResiliencePeerRig> onConnected)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap lateClient = SpawnBootstrapInstance(instanceName, registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            if (configureShortHeartbeat)
                lateClient.ConfigureHeartbeatSettings(0.2f, 1.2f);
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
            var lateSupplyBox = new CoopSupplyBoxService(catalog, lateEscrow, seed: 2999);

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

            onConnected?.Invoke(new ResiliencePeerRig
            {
                Bootstrap = lateClient,
                Escrow = lateEscrow,
                SupplyBox = lateSupplyBox,
                Adapter = lateAdapter,
                StationState = lateStation,
                ReviveController = lateRevive,
                ResilienceController = lateResilience
            });
        }
#endif

        [UnityTest]
        public IEnumerator S029_Mppm_4PTo2PTo1P_ClientDropsScaleWaveDirectorAndUnlockStationsCleanly()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2901);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 4);
            hostDirector.StartMatch(playerCount: 4);

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<ResiliencePeerRig>(4);
            Func<int, Vector3> posResolver = slot => new Vector3(slot * 0.5f, 0f, 0f);

            yield return StartMultiPlayerSession(
                FindFreeUdpPort(8210),
                initialClientCount: 3,
                simProfile: null,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: posResolver,
                lateJoinLoadoutInitializer: null,
                slotByClientId: slotByClientId,
                outRigs: rigs);

            // Advance to Wave 11 AFTER the 4P squad has connected (Waves > 3 reject late-joiners per D-003).
            AdvanceWaveDirectorToWave(hostDirector, targetWave: 11);
            Assert.AreEqual(11, hostDirector.CurrentWave);
            Assert.AreEqual(4, hostDirector.PlayerCount);

            ResiliencePeerRig hostRig = rigs[0];
            ResiliencePeerRig p2Rig = rigs[1];
            ResiliencePeerRig p3Rig = rigs[2];
            ResiliencePeerRig p4Rig = rigs[3];
            hostRig.ResilienceController.PublishSessionMatchState(force: true);

            // P2 rolls Supply Box (acquires roller lock)
            var p2Loadout = new CoopWeaponLoadout(catalog);
            SupplyBoxBeginRollResult rollResult = hostSupplyBox.TryBeginRoll(
                new CommandId(2, 100),
                new MatchPlayerId(2),
                p2Loadout,
                unlockedAnchorCount: 1);
            Assert.AreEqual(TransactionStatus.Committed, rollResult.Status);
            Assert.AreEqual(SupplyBoxState.Rolling, hostSupplyBox.State);
            Assert.IsTrue(hostSupplyBox.HasLockedRoller);
            Assert.AreEqual(2, hostSupplyBox.LockedRollerId.Slot);
            hostRig.StationState.PublishAuthoritativeState(force: true);

            float waitBoxDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitBoxDeadline &&
                   (p4Rig.SupplyBox.State != SupplyBoxState.Rolling || !p4Rig.SupplyBox.HasLockedRoller))
            {
                yield return null;
            }
            Assert.AreEqual(SupplyBoxState.Rolling, p4Rig.SupplyBox.State);
            Assert.IsTrue(p4Rig.SupplyBox.HasLockedRoller);

            // P4 is downed and P3 holds Revive via NGO SetReviveHoldRpc
            Assert.IsTrue(hostRig.ReviveController.NotifySlotEnteredDowned(4));
            p3Rig.ReviveController.SetReviveHoldRpc(4, true);

            float waitReviveDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitReviveDeadline &&
                   (!hostRig.ReviveController.Domain.IsSlotBeingRevived(4) ||
                    hostRig.ReviveController.Domain.GetActiveReviverMask(4) != (1 << 2)))
            {
                yield return null;
            }
            Assert.IsTrue(hostRig.ReviveController.Domain.IsSlotBeingRevived(4));
            Assert.AreEqual(1 << 2, hostRig.ReviveController.Domain.GetActiveReviverMask(4));

            float remainingBeforeDrop = hostEscrow.GetPlayer(new MatchPlayerId(4)).DownedRemainingSeconds;
            int pendingBeforeDrop = hostDirector.PendingInQueue;

            // Disconnect P2 and P3 (4P -> 2P)
            p2Rig.Bootstrap.ShutdownSession();
            p3Rig.Bootstrap.ShutdownSession();

            float waitTwoPlayerDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < waitTwoPlayerDeadline)
            {
                bool hostHandled = hostRig.ResilienceController.ClientDropsHandledCount >= 2 &&
                                   hostDirector.PlayerCount == 2 &&
                                   !hostSupplyBox.HasLockedRoller &&
                                   hostRig.ReviveController.Domain.GetActiveReviverMask(4) == 0;
                bool p4Synced = p4Rig.SupplyBox.State == SupplyBoxState.Idle &&
                                !p4Rig.SupplyBox.HasLockedRoller &&
                                p4Rig.ReviveController.TryGetSlotState(4, out CoopPlayerVitalReplicatedSlot p4VitalCheck) &&
                                p4VitalCheck.ActiveReviverMask == 0;
                if (hostHandled && p4Synced)
                    break;
                yield return null;
            }

            Assert.AreEqual(2, hostDirector.PlayerCount, "WaveDirector must scale down to 2P after P2 & P3 drop.");
            Assert.Less(hostDirector.PendingInQueue, pendingBeforeDrop, "PendingInQueue must reduce cleanly on 4P -> 2P.");
            Assert.GreaterOrEqual(hostDirector.DisconnectScaleCount, 1);

            Assert.AreEqual(SupplyBoxState.Idle, hostSupplyBox.State);
            Assert.IsFalse(hostSupplyBox.HasLockedRoller);
            Assert.AreEqual(SupplyBoxState.Idle, p4Rig.SupplyBox.State, "P4 must observe Supply Box unlock via CoopStationNetworkState.");
            Assert.IsFalse(p4Rig.SupplyBox.HasLockedRoller);

            Assert.AreEqual(0, hostRig.ReviveController.Domain.GetActiveReviverMask(4), "P3 revive hold must cancel on disconnect.");
            Assert.IsFalse(hostRig.ReviveController.Domain.IsSlotBeingRevived(4));
            Assert.IsTrue(p4Rig.ReviveController.TryGetSlotState(4, out CoopPlayerVitalReplicatedSlot p4VitalAfterDrop));
            Assert.AreEqual(0, p4VitalAfterDrop.ActiveReviverMask);

            // Bleedout must resume once P3 revive hold is cancelled
            hostRig.ReviveController.StepHostSimulation(1.5f);
            float remainingAfterResume = hostEscrow.GetPlayer(new MatchPlayerId(4)).DownedRemainingSeconds;
            Assert.Less(remainingAfterResume, remainingBeforeDrop - 1.0f, "Downed bleedout must resume after reviver disconnect.");

            Assert.GreaterOrEqual(hostRig.ResilienceController.ClientDropsHandledCount, 2);
            Assert.GreaterOrEqual(hostRig.ResilienceController.SupplyBoxUnlocksOnDisconnectCount, 1);
            Assert.GreaterOrEqual(hostRig.ResilienceController.ActiveRevivesCancelledOnDisconnectCount, 1);

            // Disconnect P4 (2P -> 1P)
            p4Rig.Bootstrap.ShutdownSession();

            float waitOnePlayerDeadline = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < waitOnePlayerDeadline &&
                   (hostRig.ResilienceController.ClientDropsHandledCount < 3 || hostDirector.PlayerCount != 1))
            {
                yield return null;
            }

            Assert.AreEqual(1, hostDirector.PlayerCount, "WaveDirector must scale down to 1P after P4 drops.");
            Assert.GreaterOrEqual(hostDirector.DisconnectScaleCount, 2);
            Assert.GreaterOrEqual(hostDirector.PendingInQueue, 1, "At least 1 zombie must remain so Wave 11 clears cleanly.");
            Assert.IsFalse(hostRig.ReviveController.IsSquadWipe, "Host P1 remains alive so SquadWipe must not trigger.");

            // Host spawns & kills all remaining zombies -> Wave 11 clears cleanly to Intermission with RemainingTotal == 0
            ClearCurrentWaveOnDirector(hostDirector);
            Assert.AreEqual(MatchPhase.Intermission, hostDirector.Phase);
            Assert.AreEqual(0, hostDirector.RemainingTotal);
#else
            Assert.Fail("S029 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S029_Mppm_Wave1To3_LateJoinApprovedWithStarterLoadoutAndFullNetVarSync()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 3; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2902);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 3);
            hostDirector.StartMatch(playerCount: 3);
            AdvanceWaveDirectorToWave(hostDirector, targetWave: 2);
            Assert.AreEqual(2, hostDirector.CurrentWave);
            Assert.IsTrue(hostDirector.IsLateJoinWindowOpen);

            // Host activates power, unlocks a zone door, and updates barricade planks before Wave 2 late-join
            Assert.IsTrue(hostEscrow.ActivatePowerGrid(new CommandId(1, 1), new MatchPlayerId(1)).Succeeded);
            Assert.IsTrue(hostEscrow.UnlockZoneDoor(new CommandId(1, 2), new MatchPlayerId(1), new ZoneId("zone_courtyard"), 1000).Succeeded);
            var barSocket = new SocketId("win_01");
            hostEscrow.RegisterBarricade(barSocket, BalanceCatalog.MaxBarricadePlanks);
            Assert.IsTrue(hostEscrow.DamageBarricade(barSocket));
            Assert.IsTrue(hostEscrow.DamageBarricade(barSocket));
            Assert.AreEqual(4, hostEscrow.GetBarricadePlanks(barSocket));

            var loadouts = new Dictionary<int, CoopWeaponLoadout>(4);
            Func<int, CoopWeaponLoadout> loadoutInitializer = slot =>
            {
                if (!loadouts.TryGetValue(slot, out CoopWeaponLoadout loadout))
                {
                    loadout = new CoopWeaponLoadout(catalog);
                    loadout.ResetToStarter(catalog, CoopReviveDomain.IntermissionRespawnM9AmmoInMag, CoopReviveDomain.IntermissionRespawnM9ReserveAmmo);
                    loadouts[slot] = loadout;
                }
                return loadout;
            };

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<ResiliencePeerRig>(3);
            ushort port = FindFreeUdpPort(8215);

            yield return StartMultiPlayerSession(
                port,
                initialClientCount: 2,
                simProfile: null,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: null,
                lateJoinLoadoutInitializer: loadoutInitializer,
                slotByClientId: slotByClientId,
                outRigs: rigs);

            ResiliencePeerRig hostRig = rigs[0];
            hostRig.ResilienceController.PublishAllAuthoritativeState(force: true);
            yield return null;

            // 4th Client joins on Wave 2
            ResiliencePeerRig p4Rig = null;
            yield return ConnectLateJoinClientRig(
                "S029_LateJoiner_P4",
                port,
                hostRig.Bootstrap,
                simProfile: null,
                catalog: catalog,
                expectedSlot: 4,
                configureShortHeartbeat: false,
                onConnected: rig => p4Rig = rig);

            Assert.IsNotNull(p4Rig);

            float waitHydrate = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitHydrate)
            {
                bool synced = p4Rig.ResilienceController.HasHydratedClientState
                    && p4Rig.StationState.HasHydratedClientState
                    && p4Rig.ReviveController.HasHydratedClientState
                    && p4Rig.Adapter.CurrentReplicatedLedgerState.TryGetSlot(4, out CoopReplicatedPlayerLedger ledgerReady)
                    && ledgerReady.IsRegistered
                    && ledgerReady.SignalPoints == 500
                    && p4Rig.Escrow.GetBarricadePlanks(barSocket) == 4;
                if (synced)
                    break;
                yield return null;
            }

            Assert.IsTrue(hostRig.Bootstrap.TryGetAssignedSlot(p4Rig.Bootstrap.NetworkManager.LocalClientId, out int assignedSlot));
            Assert.AreEqual(4, assignedSlot, "Late-joiner must be assigned slot 4.");
            Assert.IsTrue(loadouts.TryGetValue(4, out CoopWeaponLoadout p4Loadout), "Host must initialize starter loadout for late-joiner.");
            Assert.AreEqual(CoopWeaponLoadout.StarterWeaponId, p4Loadout.ActiveSlot.Spec.Id);
            Assert.AreEqual("wpn_m9_9mm", p4Loadout.ActiveSlot.Spec.Id.Value);
            Assert.AreEqual(500, hostEscrow.GetPlayer(new MatchPlayerId(4)).SignalPoints);
            Assert.AreEqual(4, hostDirector.PlayerCount);

            // Verify SessionMatchState NetVar hydration on 4th Client
            Assert.IsTrue(p4Rig.ResilienceController.HasHydratedClientState);
            CoopSessionMatchSyncSnapshot syncSnap = p4Rig.ResilienceController.SessionMatchState.Value.ToDomain();
            Assert.AreEqual(2, syncSnap.CurrentWave);
            Assert.IsTrue(syncSnap.PowerGridOnline);
            Assert.AreNotEqual(0u, syncSnap.UnlockedZoneMask);
            Assert.IsTrue(syncSnap.IsLateJoinWindowOpen);
            Assert.AreEqual(4, syncSnap.ActivePlayerCount);

            // Verify CoopStationNetworkState hydration on 4th Client
            Assert.IsTrue(p4Rig.StationState.HasHydratedClientState);
            Assert.IsTrue(p4Rig.StationState.PowerOnline.Value);
            Assert.AreNotEqual(0u, p4Rig.StationState.UnlockedZonesMask.Value);
            Assert.Greater(p4Rig.StationState.BarricadeState.Value.Revision, 0u);
            Assert.AreEqual(4, p4Rig.Escrow.GetBarricadePlanks(barSocket));

            // Verify CoopReviveNetworkController & CoopEconomyNetworkAdapter hydration on 4th Client
            Assert.IsTrue(p4Rig.ReviveController.HasHydratedClientState);
            Assert.IsTrue(p4Rig.ReviveController.TryGetSlotState(4, out CoopPlayerVitalReplicatedSlot p4Vital));
            Assert.AreEqual(PlayerVitalState.Alive, p4Vital.VitalState);

            Assert.IsTrue(p4Rig.Adapter.CurrentReplicatedLedgerState.TryGetSlot(4, out CoopReplicatedPlayerLedger p4Ledger));
            Assert.AreEqual(500, p4Ledger.SignalPoints);
            Assert.GreaterOrEqual(hostRig.ResilienceController.LateJoinPlayersHydratedHostCount, 1);
            Assert.GreaterOrEqual(p4Rig.ResilienceController.LateJoinStateHydrationsCount, 1);
#else
            Assert.Fail("S029 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S029_Mppm_Wave4_LateJoinRejectedDeterministically()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 3; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2903);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 3);
            hostDirector.StartMatch(playerCount: 3);

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<ResiliencePeerRig>(3);

            ushort port = FindFreeUdpPort(8220);
            yield return StartMultiPlayerSession(
                port,
                initialClientCount: 2,
                simProfile: null,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: null,
                lateJoinLoadoutInitializer: null,
                slotByClientId: slotByClientId,
                outRigs: rigs);

            // Advance to Wave 4 AFTER the initial 3P squad is connected, then verify Wave 4+ late-join rejection.
            AdvanceWaveDirectorToWave(hostDirector, targetWave: 4);
            Assert.AreEqual(4, hostDirector.CurrentWave);
            Assert.IsFalse(hostDirector.IsLateJoinWindowOpen);

            ResiliencePeerRig hostRig = rigs[0];
            hostRig.ResilienceController.PublishSessionMatchState(force: true);

            var rejectedReasons = new List<string>(1);
            hostRig.Bootstrap.ClientRejected += (_, reason) => rejectedReasons.Add(reason);

            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap rejectedClient = SpawnBootstrapInstance("S029_Wave4_RejectedClient", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            Assert.IsTrue(rejectedClient.StartCoopClient("127.0.0.1", port));

            float waitReject = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitReject &&
                   (rejectedReasons.Count < 1 || rejectedClient.SessionState != CoopNetworkSessionState.Idle))
            {
                yield return null;
            }

            Assert.GreaterOrEqual(rejectedReasons.Count, 1, "Host must reject Wave 4 late-joiner.");
            Assert.AreEqual(CoopNetworkSessionState.Idle, rejectedClient.SessionState, "Rejected client must return cleanly to Idle.");
            Assert.IsTrue(rejectedClient.LastDisconnectReason.IndexOf("LateJoinWindowClosed", StringComparison.Ordinal) >= 0,
                $"Expected LateJoinWindowClosed reason, got '{rejectedClient.LastDisconnectReason}'.");
            Assert.IsFalse(CoopSessionResilienceController.IsActiveHostDropModalVisible,
                "Wave 4 handshake rejection must NOT show the Host Drop modal.");
            Assert.AreEqual(3, hostRig.Bootstrap.ConnectedClientCount);
#else
            Assert.Fail("S029 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S029_Mppm_PeriodicShadowXpCheckpoint_AndDeliberateHostKill_FlushesAtomicProfileAndShowsModal()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 3; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 1000, isSoloMatch: false);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2904);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 3);
            hostDirector.StartMatch(playerCount: 3);
            AdvanceWaveDirectorToWave(hostDirector, targetWave: 1);

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<ResiliencePeerRig>(3);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(8929);

            yield return StartMultiPlayerSession(
                FindFreeUdpPort(8225),
                initialClientCount: 2,
                simProfile: sim,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: null,
                lateJoinLoadoutInitializer: null,
                slotByClientId: slotByClientId,
                outRigs: rigs,
                configureShortHeartbeat: true);

            ResiliencePeerRig hostRig = rigs[0];
            ResiliencePeerRig p2Rig = rigs[1];
            ResiliencePeerRig p3Rig = rigs[2];

            string p2Dir = CreateTempProfileDirectory("p2_hostdrop");
            string p3Dir = CreateTempProfileDirectory("p3_hostdrop");
            var p2AccountId = new SteamAccountId(76561198000029102UL);
            var p3AccountId = new SteamAccountId(76561198000029103UL);

            p2Rig.ResilienceController.ConfigureLocalProfilePersistence(
                p2Dir,
                p2AccountId,
                CoopSessionResilienceConstants.DefaultMapId,
                autoFlushOnWaveClear: true);
            p3Rig.ResilienceController.ConfigureLocalProfilePersistence(
                p3Dir,
                p3AccountId,
                CoopSessionResilienceConstants.DefaultMapId,
                autoFlushOnWaveClear: true);

            hostRig.ResilienceController.ConfigureShadowCheckpointInterval(0.4f);

            // Wave 1 clear -> +125 XP (100 + 25), HighestWave = 1
            ClearCurrentWaveOnDirector(hostDirector);
            hostRig.ResilienceController.RecordAuthoritativeWaveCleared(1);
            hostDirector.BeginNextWave(); // Advance to Wave 2

            // Mid-Wave 2 kills/headshots:
            // P2: 2x AR556 headshots (80 XP) + 1x M9 body (25 XP) => +105 XP (Total 230 XP)
            hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_m9_9mm", isHeadshot: false, isMelee: false);

            // P3: 1x M9 headshot (40 XP) + 1x AR556 body (25 XP) => +65 XP (Total 190 XP)
            hostRig.ResilienceController.RecordAuthoritativeKill(3, "wpn_m9_9mm", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.RecordAuthoritativeKill(3, "wpn_ar556_carbine", isHeadshot: false, isMelee: false);

            // Step Host simulation past 0.4s periodic checkpoint interval so ShadowProgressState publishes & replicates
            hostRig.ResilienceController.StepHostSimulation(0.45f);

            float waitShadowSync = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitShadowSync)
            {
                bool p2Ready = p2Rig.ResilienceController.ShadowCheckpointsReceivedCount >= 1 &&
                               p2Rig.ResilienceController.ShadowLedger.ClientShadowXp == 230L;
                bool p3Ready = p3Rig.ResilienceController.ShadowCheckpointsReceivedCount >= 1 &&
                               p3Rig.ResilienceController.ShadowLedger.ClientShadowXp == 190L;
                if (p2Ready && p3Ready)
                    break;
                yield return null;
            }

            Assert.GreaterOrEqual(p2Rig.ResilienceController.ShadowCheckpointsReceivedCount, 1);
            Assert.AreEqual(230L, p2Rig.ResilienceController.ShadowLedger.ClientShadowXp);
            Assert.GreaterOrEqual(p3Rig.ResilienceController.ShadowCheckpointsReceivedCount, 1);
            Assert.AreEqual(190L, p3Rig.ResilienceController.ShadowLedger.ClientShadowXp);

            // Deliberate Host Kill mid-Wave 2!
            hostRig.Bootstrap.ShutdownSession();

            float waitDropFlush = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < waitDropFlush)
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

            Assert.IsTrue(p2Rig.ResilienceController.HasFlushedCurrentSessionHostDrop, "P2 must detect Host drop and flush.");
            Assert.IsTrue(p3Rig.ResilienceController.HasFlushedCurrentSessionHostDrop, "P3 must detect Host drop and flush.");
            Assert.IsTrue(CoopSessionResilienceController.IsActiveHostDropModalVisible, "Host Drop modal must be visible.");
            Assert.AreEqual(
                CoopSessionResilienceConstants.DefaultHostDropModalMessage,
                CoopSessionResilienceController.ActiveHostDropModal.Message);

            // Verify atomic MetaProfileStore reload for P2 and P3
            var p2Store = new MetaProfileStore(p2Dir);
            ProfileLoadResult p2Loaded = p2Store.LoadOrRecover(p2AccountId);
            Assert.AreEqual(ProfileLoadStatus.LoadedPrimary, p2Loaded.Status);
            Assert.AreEqual(230L, p2Loaded.Profile.AccountXp);
            Assert.AreEqual(2, p2Loaded.Profile.WeaponKills["wpn_ar556_carbine"]);
            Assert.AreEqual(2, p2Loaded.Profile.WeaponHeadshots["wpn_ar556_carbine"]);
            Assert.AreEqual(1, p2Loaded.Profile.WeaponKills["wpn_m9_9mm"]);
            Assert.AreEqual(1, p2Loaded.Profile.MapHighestWave[CoopSessionResilienceConstants.DefaultMapId]);
            long p2GenBefore = p2Loaded.Profile.Generation;

            var p3Store = new MetaProfileStore(p3Dir);
            ProfileLoadResult p3Loaded = p3Store.LoadOrRecover(p3AccountId);
            Assert.AreEqual(ProfileLoadStatus.LoadedPrimary, p3Loaded.Status);
            Assert.AreEqual(190L, p3Loaded.Profile.AccountXp);
            Assert.AreEqual(1, p3Loaded.Profile.WeaponKills["wpn_m9_9mm"]);
            Assert.AreEqual(1, p3Loaded.Profile.WeaponHeadshots["wpn_m9_9mm"]);
            Assert.AreEqual(1, p3Loaded.Profile.WeaponKills["wpn_ar556_carbine"]);
            Assert.AreEqual(1, p3Loaded.Profile.MapHighestWave[CoopSessionResilienceConstants.DefaultMapId]);
            long p3GenBefore = p3Loaded.Profile.Generation;

            // Duplicate HandleHostDroppedLocally() calls must cause ZERO duplicate XP
            p2Rig.ResilienceController.HandleHostDroppedLocally();
            p3Rig.ResilienceController.HandleHostDroppedLocally();

            ProfileLoadResult p2Reload = p2Store.LoadOrRecover(p2AccountId);
            ProfileLoadResult p3Reload = p3Store.LoadOrRecover(p3AccountId);
            Assert.AreEqual(230L, p2Reload.Profile.AccountXp, "Duplicate HandleHostDroppedLocally must produce zero duplicate XP.");
            Assert.AreEqual(p2GenBefore, p2Reload.Profile.Generation);
            Assert.AreEqual(190L, p3Reload.Profile.AccountXp, "Duplicate HandleHostDroppedLocally must produce zero duplicate XP.");
            Assert.AreEqual(p3GenBefore, p3Reload.Profile.Generation);
#else
            Assert.Fail("S029 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S029_Mppm_BucketC_4P_BandwidthAndZeroSoftlockTelemetryReceipt()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 3; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            var hostSupplyBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2905);
            var hostDirector = new WaveDirectorDomain(catalog, playerCount: 3);
            hostDirector.StartMatch(playerCount: 3);
            AdvanceWaveDirectorToWave(hostDirector, targetWave: 2);

            var loadouts = new Dictionary<int, CoopWeaponLoadout>(4);
            Func<int, CoopWeaponLoadout> loadoutInitializer = slot =>
            {
                if (!loadouts.TryGetValue(slot, out CoopWeaponLoadout loadout))
                {
                    loadout = new CoopWeaponLoadout(catalog);
                    loadout.ResetToStarter(catalog, CoopReviveDomain.IntermissionRespawnM9AmmoInMag, CoopReviveDomain.IntermissionRespawnM9ReserveAmmo);
                    loadouts[slot] = loadout;
                }
                return loadout;
            };

            var slotByClientId = new Dictionary<ulong, int>(4);
            var rigs = new List<ResiliencePeerRig>(4);
            ushort port = FindFreeUdpPort(8230);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(8930);

            yield return StartMultiPlayerSession(
                port,
                initialClientCount: 2,
                simProfile: sim,
                catalog: catalog,
                hostEscrow: hostEscrow,
                hostSupplyBox: hostSupplyBox,
                hostDirector: hostDirector,
                positionResolver: slot => new Vector3(slot * 0.5f, 0f, 0f),
                lateJoinLoadoutInitializer: loadoutInitializer,
                slotByClientId: slotByClientId,
                outRigs: rigs,
                configureShortHeartbeat: true);

            ResiliencePeerRig hostRig = rigs[0];
            ResiliencePeerRig p2Rig = rigs[1];
            ResiliencePeerRig p3Rig = rigs[2];
            hostRig.ResilienceController.ConfigureShadowCheckpointInterval(0.35f);

            // Phase 1: Wave 2 late-join under Bucket C (3P -> 4P)
            ResiliencePeerRig p4Rig = null;
            yield return ConnectLateJoinClientRig(
                "S029_BucketC_LateJoin_P4",
                port,
                hostRig.Bootstrap,
                sim.WithSeed(8934),
                catalog,
                expectedSlot: 4,
                configureShortHeartbeat: true,
                onConnected: rig => p4Rig = rig);
            Assert.IsNotNull(p4Rig);
            rigs.Add(p4Rig);

            string p4Dir = CreateTempProfileDirectory("p4_bucketc");
            var p4AccountId = new SteamAccountId(76561198000029104UL);
            p4Rig.ResilienceController.ConfigureLocalProfilePersistence(
                p4Dir,
                p4AccountId,
                CoopSessionResilienceConstants.DefaultMapId,
                autoFlushOnWaveClear: true);

            float waitLateHydrate = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitLateHydrate &&
                   (!p4Rig.ResilienceController.HasHydratedClientState ||
                    !p4Rig.StationState.HasHydratedClientState ||
                    !p4Rig.ReviveController.HasHydratedClientState))
            {
                yield return null;
            }
            Assert.AreEqual(4, hostDirector.PlayerCount);

            // Phase 2: Shadow checkpoint sync across 4P
            hostRig.ResilienceController.RecordAuthoritativeWaveCleared(1);
            hostRig.ResilienceController.RecordAuthoritativeKill(4, "wpn_ar556_carbine", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_m9_9mm", isHeadshot: false, isMelee: false);
            hostRig.ResilienceController.StepHostSimulation(0.4f);

            float waitCheckpoints = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitCheckpoints &&
                   (p2Rig.ResilienceController.ShadowCheckpointsReceivedCount < 1 ||
                    p4Rig.ResilienceController.ShadowCheckpointsReceivedCount < 1))
            {
                yield return null;
            }

            double peakClientKBps = 0.0;
            for (int i = 1; i < rigs.Count; i++)
            {
                if (rigs[i].Bootstrap.ActiveTransport != null)
                {
                    double rate = rigs[i].Bootstrap.ActiveTransport.GetTelemetry().KilobytesPerSecond;
                    if (rate > peakClientKBps)
                        peakClientKBps = rate;
                }
            }

            // Phase 3: 4P -> 2P -> 1P disconnects under Bucket C
            if (p2Rig.Bootstrap.ActiveTransport != null)
                peakClientKBps = Math.Max(peakClientKBps, p2Rig.Bootstrap.ActiveTransport.GetTelemetry().KilobytesPerSecond);
            if (p3Rig.Bootstrap.ActiveTransport != null)
                peakClientKBps = Math.Max(peakClientKBps, p3Rig.Bootstrap.ActiveTransport.GetTelemetry().KilobytesPerSecond);

            p2Rig.Bootstrap.ShutdownSession();
            p3Rig.Bootstrap.ShutdownSession();

            float wait2P = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < wait2P &&
                   (hostRig.ResilienceController.ClientDropsHandledCount < 2 || hostDirector.PlayerCount != 2))
            {
                yield return null;
            }
            Assert.AreEqual(2, hostDirector.PlayerCount);

            if (p4Rig.Bootstrap.ActiveTransport != null)
                peakClientKBps = Math.Max(peakClientKBps, p4Rig.Bootstrap.ActiveTransport.GetTelemetry().KilobytesPerSecond);
            p4Rig.Bootstrap.ShutdownSession();

            float wait1P = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < wait1P &&
                   (hostRig.ResilienceController.ClientDropsHandledCount < 3 || hostDirector.PlayerCount != 1))
            {
                yield return null;
            }
            Assert.AreEqual(1, hostDirector.PlayerCount);

            ClearCurrentWaveOnDirector(hostDirector);
            Assert.AreEqual(MatchPhase.Intermission, hostDirector.Phase);
            Assert.AreEqual(0, hostDirector.RemainingTotal);

            // Phase 4: Rejoin on Wave 3 + Host Drop under Bucket C
            hostDirector.BeginNextWave(); // Wave 3 (still within late-join window <= 3)
            Assert.AreEqual(3, hostDirector.CurrentWave);

            ResiliencePeerRig wave3ClientRig = null;
            yield return ConnectLateJoinClientRig(
                "S029_BucketC_Wave3_HostDropPeer",
                port,
                hostRig.Bootstrap,
                sim.WithSeed(8935),
                catalog,
                expectedSlot: 2,
                configureShortHeartbeat: true,
                onConnected: rig => wave3ClientRig = rig);
            Assert.IsNotNull(wave3ClientRig);

            string wave3Dir = CreateTempProfileDirectory("w3_bucketc");
            var wave3AccountId = new SteamAccountId(76561198000029105UL);
            wave3ClientRig.ResilienceController.ConfigureLocalProfilePersistence(
                wave3Dir,
                wave3AccountId,
                CoopSessionResilienceConstants.DefaultMapId,
                autoFlushOnWaveClear: false);

            hostRig.ResilienceController.RecordAuthoritativeKill(2, "wpn_ar556_carbine", isHeadshot: true, isMelee: false);
            hostRig.ResilienceController.StepHostSimulation(0.4f);

            float waitW3Sync = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitW3Sync &&
                   wave3ClientRig.ResilienceController.ShadowCheckpointsReceivedCount < 1)
            {
                yield return null;
            }

            if (wave3ClientRig.Bootstrap.ActiveTransport != null)
                peakClientKBps = Math.Max(peakClientKBps, wave3ClientRig.Bootstrap.ActiveTransport.GetTelemetry().KilobytesPerSecond);

            // Capture Host metrics BEFORE ShutdownSession() despawns the host NetworkObject.
            int hostClientDropsHandled = hostRig.ResilienceController.ClientDropsHandledCount;
            int hostWaveDirectorScales = hostRig.ResilienceController.WaveDirectorDisconnectScalesCount;
            int hostLateJoinHydrated = hostRig.ResilienceController.LateJoinPlayersHydratedHostCount;
            int hostShadowCheckpointsPublished = hostRig.ResilienceController.ShadowCheckpointsPublishedCount;

            Assert.GreaterOrEqual(hostClientDropsHandled, 3);
            Assert.GreaterOrEqual(hostWaveDirectorScales, 2);
            Assert.GreaterOrEqual(hostLateJoinHydrated, 2);
            Assert.GreaterOrEqual(hostShadowCheckpointsPublished, 2);

            BandwidthTelemetryReport hostTelemetry = hostRig.Bootstrap.ActiveTransport.GetTelemetry();
            hostRig.Bootstrap.ShutdownSession();

            float waitHostDrop = Time.realtimeSinceStartup + 6f;
            while (Time.realtimeSinceStartup < waitHostDrop)
            {
                if (CoopZombieMatchController.Instance != null)
                    wave3ClientRig.Bootstrap.ActiveTransport?.Pump(Time.unscaledDeltaTime);

                if (wave3ClientRig.ResilienceController.HasFlushedCurrentSessionHostDrop &&
                    CoopSessionResilienceController.IsActiveHostDropModalVisible)
                {
                    break;
                }
                yield return null;
            }

            Assert.IsTrue(wave3ClientRig.ResilienceController.HasFlushedCurrentSessionHostDrop);
            Assert.IsTrue(CoopSessionResilienceController.IsActiveHostDropModalVisible);
            ProfileLoadResult wave3Loaded = new MetaProfileStore(wave3Dir).LoadOrRecover(wave3AccountId);
            Assert.AreEqual(ProfileLoadStatus.LoadedPrimary, wave3Loaded.Status);
            Assert.Greater(wave3Loaded.Profile.AccountXp, 0L);

            Assert.LessOrEqual(peakClientKBps, 80.0,
                $"S029 Bucket C peak per-client wire rate must remain <= 80 KB/s (observed {peakClientKBps:F4} KB/s).");
            Assert.LessOrEqual(hostTelemetry.KilobytesPerSecond, 80.0,
                $"S029 Bucket C host wire rate must remain <= 80 KB/s (observed {hostTelemetry.KilobytesPerSecond:F4} KB/s).");

            int clientHostDropsHandled = wave3ClientRig.ResilienceController != null
                ? wave3ClientRig.ResilienceController.HostDropsHandledCount
                : 1;

            WriteBucketCEvidenceJson(
                hostEscrow,
                hostClientDropsHandled,
                hostWaveDirectorScales,
                hostLateJoinHydrated,
                hostShadowCheckpointsPublished,
                clientHostDropsHandled,
                peakClientKBps,
                hostTelemetry);
#else
            Assert.Fail("S029 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        private static void WriteBucketCEvidenceJson(
            CoopEconomyEscrow hostEscrow,
            int hostClientDropsHandledCount,
            int hostWaveDirectorScalesCount,
            int hostLateJoinHydratedCount,
            int hostShadowCheckpointsPublishedCount,
            int clientHostDropsHandledCount,
            double peakClientKilobytesPerSecond,
            BandwidthTelemetryReport hostTelemetry)
        {
            try
            {
                string root = Directory.GetCurrentDirectory();
                string fullPath = Path.Combine(root, TelemetryOutputRelativePath);
                string dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                string json = string.Format(
                    CultureInfo.InvariantCulture,
                    "{{\n" +
                    "  \"sprint\": \"S029\",\n" +
                    "  \"timestampUtc\": \"{0}\",\n" +
                    "  \"playersConnected\": 4,\n" +
                    "  \"simRttMs\": 130.0,\n" +
                    "  \"simJitterMs\": 12.0,\n" +
                    "  \"simPacketLossRate\": 0.02,\n" +
                    "  \"clientDropsHandledCount\": {1},\n" +
                    "  \"waveDirectorDisconnectScalesCount\": {2},\n" +
                    "  \"lateJoinPlayersHydratedHostCount\": {3},\n" +
                    "  \"shadowCheckpointsPublishedCount\": {4},\n" +
                    "  \"hostDropsHandledCount\": {5},\n" +
                    "  \"zeroNegativeBalances\": {6},\n" +
                    "  \"peakClientWireKilobytesPerSecond\": {7:F4},\n" +
                    "  \"hostWireKilobytesPerSecond\": {8:F4},\n" +
                    "  \"bandwidthBudgetCeilingKBps\": 80.0\n" +
                    "}}\n",
                    DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    hostClientDropsHandledCount,
                    hostWaveDirectorScalesCount,
                    hostLateJoinHydratedCount,
                    hostShadowCheckpointsPublishedCount,
                    clientHostDropsHandledCount,
                    hostEscrow.ValidateZeroNegativeBalances() ? "true" : "false",
                    peakClientKilobytesPerSecond,
                    hostTelemetry.KilobytesPerSecond);

                File.WriteAllText(fullPath, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[S029] Could not write Bucket C telemetry JSON: {ex.Message}");
            }
        }
    }
}
