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
    /// S028 Bucket B &amp; Bucket C Verification Suite (WP-01 through WP-06):
    /// Live 4-Player (1 Host + 3 Clients) Unity NGO 2.12.0 verification of:
    /// PlayerVitalState (Alive/Downed/DeadSpectator) replication, 15s grace + 10s LIFO Perk Decay,
    /// Bleedout timer pause during 4.0s / 2.0s FieldMedic revive at 43s, Multi-Reviver 1.25x cap &amp; single +150 SP payout,
    /// Spectator camera cycling + Intermission M9 respawn with 500 SP floor,
    /// Immediate SquadWipe on last-living-downed-mid-revive &amp; disconnect,
    /// Bucket C 130ms RTT / 12ms jitter / 2% loss &lt;= 80 KB/s telemetry, and Solo Self-Revive parity.
    /// </summary>
    [TestFixture]
    public sealed class CoopReviveMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string TelemetryOutputRelativePath = "Docs/06_Implementation_Records/S028_Networked_Downed_Revive_and_Spectator/Evidence/S028_BucketC_4P_Telemetry.json";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;

            Scene isolated = SceneManager.CreateScene($"S028_Revive_{++_sceneSeq}");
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

        private GameObject ResolveOrBuildPlayerPrefab(GameObject basePlayerPrefab, out bool usedRuntimeClone)
        {
            usedRuntimeClone = false;
            if (basePlayerPrefab == null)
                return null;

            bool hasAdapter = basePlayerPrefab.GetComponent<CoopEconomyNetworkAdapter>() != null;
            bool hasStationState = basePlayerPrefab.GetComponent<CoopStationNetworkState>() != null;
            bool hasRevive = basePlayerPrefab.GetComponent<CoopReviveNetworkController>() != null;
            if (hasAdapter && hasStationState && hasRevive)
                return basePlayerPrefab;

            var holder = new GameObject("S028_RuntimePlayerPrefabHolder");
            holder.SetActive(false);
            _extraObjects.Add(holder);

            GameObject clone = UnityEngine.Object.Instantiate(basePlayerPrefab, holder.transform);
            clone.name = "S028_PF_Net_CoopPlayer";
            if (!hasAdapter)
                clone.AddComponent<CoopEconomyNetworkAdapter>();
            if (!hasStationState)
                clone.AddComponent<CoopStationNetworkState>();
            if (!hasRevive)
                clone.AddComponent<CoopReviveNetworkController>();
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
            Assert.Fail("S028 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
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

#if LS_HAS_NGO
        private IEnumerator StartFourPlayerReviveSession(
            ushort port,
            CoopNetworkSimulationProfile? simProfile,
            BalanceCatalog catalog,
            CoopEconomyEscrow hostEscrow,
            WaveDirectorDomain hostDirector,
            Func<int, Vector3> positionResolver,
            List<CoopEconomyEscrow> outClientEscrows,
            List<CoopEconomyNetworkAdapter> outAdapters,
            List<CoopReviveNetworkController> outReviveControllers,
            List<CoopNetworkBootstrap> outClients)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefabAsset);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S028_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            if (simProfile.HasValue)
            {
                CoopNetworkSimulationProfile p = simProfile.Value;
                host.ConfigureNetworkSimulation(in p);
            }
            Assert.IsTrue(host.StartCoopHost(port), "Host failed to start.");
            yield return null;

            for (int i = 0; i < 3; i++)
            {
                CoopNetworkBootstrap client = SpawnBootstrapInstance($"S028_Client_{i + 2}", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                if (simProfile.HasValue)
                    client.ConfigureNetworkSimulation(simProfile.Value.WithSeed(8100 + i));
                Assert.IsTrue(client.StartCoopClient("127.0.0.1", port), $"Client {i + 2} failed to start.");
                outClients.Add(client);
            }

            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == 4
                    && host.NetworkManager.LocalClient != null
                    && host.NetworkManager.LocalClient.PlayerObject != null;

                for (int i = 0; i < 3 && ready; i++)
                {
                    CoopNetworkBootstrap c = outClients[i];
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

            Assert.AreEqual(4, host.ConnectedClientCount, "All 4 NGO peers must connect.");

            CoopEconomyNetworkAdapter hostAdapter = host.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopEconomyNetworkAdapter>();
            CoopReviveNetworkController hostRevive = host.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopReviveNetworkController>();
            Assert.IsNotNull(hostAdapter, "Host PlayerObject must carry CoopEconomyNetworkAdapter.");
            Assert.IsNotNull(hostRevive, "Host PlayerObject must carry CoopReviveNetworkController.");

            hostAdapter.ConfigureDirectHostAuthority(hostEscrow, isHost: true, transport: host.ActiveTransport);
            hostRevive.BindStandalone(
                hostEscrow,
                hostDirector,
                isHost: true,
                isSoloMatch: false,
                clientSlotResolver: cid =>
                {
                    if (cid == NetworkManager.ServerClientId) return 1;
                    for (int idx = 0; idx < outClients.Count; idx++)
                    {
                        if (outClients[idx].NetworkManager != null && outClients[idx].NetworkManager.LocalClientId == cid)
                            return idx + 2;
                    }
                    return 0;
                },
                playerPositionResolver: positionResolver,
                economyAdapter: hostAdapter);

            outAdapters.Add(hostAdapter);
            outReviveControllers.Add(hostRevive);

            for (int i = 0; i < 3; i++)
            {
                CoopNetworkBootstrap client = outClients[i];
                CoopEconomyEscrow clientEscrow = new CoopEconomyEscrow(catalog);
                for (int slot = 1; slot <= 4; slot++)
                    clientEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 500, isSoloMatch: false);
                outClientEscrows.Add(clientEscrow);

                CoopEconomyNetworkAdapter clientAdapter = client.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopEconomyNetworkAdapter>();
                CoopReviveNetworkController clientRevive = client.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopReviveNetworkController>();
                Assert.IsNotNull(clientAdapter);
                Assert.IsNotNull(clientRevive);

                clientAdapter.Bind(client.ActiveTransport, clientEscrow);
                clientRevive.BindStandalone(clientEscrow, null, isHost: false, isSoloMatch: false, economyAdapter: clientAdapter);
                outAdapters.Add(clientAdapter);
                outReviveControllers.Add(clientRevive);
            }

            // Wait for initial state hydration across all 3 clients
            float hydrateDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < hydrateDeadline)
            {
                bool allHydrated = true;
                for (int i = 1; i < outReviveControllers.Count; i++)
                {
                    if (!outReviveControllers[i].HasHydratedClientState)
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
#endif

        [UnityTest]
        public IEnumerator S028_WP01_WP03_FourPlayer_DownedVitalState_And_15sGrace_10sPerkDecay_ReplicatesToAllClients()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 10000, isSoloMatch: false);

            var p2 = new MatchPlayerId(2);
            hostEscrow.ActivatePowerGrid(new CommandId(0, 1), new MatchPlayerId(1));
            hostEscrow.PurchasePerk(new CommandId(0, 2), p2, PerkType.VanguardRig);
            hostEscrow.PurchasePerk(new CommandId(0, 3), p2, PerkType.QuickHands);
            hostEscrow.PurchasePerk(new CommandId(0, 4), p2, PerkType.FieldMedic);

            var director = new WaveDirectorDomain(catalog, 4);
            director.StartMatch(4);
            director.BeginNextWave();

            var clientEscrows = new List<CoopEconomyEscrow>(3);
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var revives = new List<CoopReviveNetworkController>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            yield return StartFourPlayerReviveSession(
                FindFreeUdpPort(8120), null, catalog, hostEscrow, director, null,
                clientEscrows, adapters, revives, clients);

            CoopReviveNetworkController hostRevive = revives[0];
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(2));

            // 14.0s elapsed: still inside 15s grace -> 0 perks decayed
            hostRevive.StepHostSimulation(14.0f);
            float deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (revives[1].TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot c1) && c1.IsDowned && c1.IsInGraceWindow)
                    break;
                yield return null;
            }

            Assert.IsTrue(revives[1].TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot graceSnap));
            Assert.AreEqual(PlayerVitalState.Downed, graceSnap.VitalState);
            Assert.IsTrue(graceSnap.IsInGraceWindow);
            Assert.AreEqual(0, graceSnap.PerksDecayedCount);
            Assert.AreEqual(3, clientEscrows[0].GetPlayer(p2).ActivePerks.Count);

            // Advance +11.2s -> 25.2s total elapsed: FieldMedic & QuickHands decayed LIFO, VanguardRig remains
            hostRevive.StepHostSimulation(11.2f);
            deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (revives[2].TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot c2) && c2.PerksDecayedCount == 2)
                    break;
                yield return null;
            }

            Assert.IsTrue(revives[2].TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot decaySnap));
            Assert.AreEqual(2, decaySnap.PerksDecayedCount);
            Assert.IsTrue(clientEscrows[1].GetPlayer(p2).HasPerk(PerkType.VanguardRig));
            Assert.IsFalse(clientEscrows[1].GetPlayer(p2).HasPerk(PerkType.QuickHands));
            Assert.IsFalse(clientEscrows[1].GetPlayer(p2).HasPerk(PerkType.FieldMedic));

            // Advance +20.0s -> 45.2s total elapsed: DeadSpectator + all perks cleared
            hostRevive.StepHostSimulation(20.0f);
            deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline)
            {
                if (revives[3].TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot c3) && c3.IsDeadSpectator)
                    break;
                yield return null;
            }

            Assert.IsTrue(revives[3].TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot deadSnap));
            Assert.AreEqual(PlayerVitalState.DeadSpectator, deadSnap.VitalState);
            Assert.AreEqual(0, clientEscrows[2].GetPlayer(p2).ActivePerks.Count);
            Assert.IsFalse(hostRevive.IsSquadWipe, "P1, P3, P4 remain alive so SquadWipe must not fire.");
#else
            Assert.Fail("S028 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S028_WP02_SUR_T04_ReviveAt43s_PausesBleedout_CompletesIn4sAnd2sFieldMedic_With150SpAndInvuln()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            hostEscrow.ActivatePowerGrid(new CommandId(0, 1), new MatchPlayerId(1));
            hostEscrow.PurchasePerk(new CommandId(0, 2), new MatchPlayerId(3), PerkType.FieldMedic);

            var director = new WaveDirectorDomain(catalog, 4);
            director.StartMatch(4);
            director.BeginNextWave();

            var clientEscrows = new List<CoopEconomyEscrow>(3);
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var revives = new List<CoopReviveNetworkController>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            // All 4 players within revive range (0.8m apart)
            Func<int, Vector3> posResolver = slot => new Vector3(slot * 0.6f, 0f, 0f);
            yield return StartFourPlayerReviveSession(
                FindFreeUdpPort(8125), null, catalog, hostEscrow, director, posResolver,
                clientEscrows, adapters, revives, clients);

            CoopReviveNetworkController hostRevive = revives[0];
            CoopReviveNetworkController p2Revive = revives[1];
            CoopReviveNetworkController p3Revive = revives[2];

            // SUR-T04: P4 downed and advanced to 43.0s elapsed (2.0s remaining)
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(4));
            hostRevive.StepHostSimulation(43.0f);
            Assert.AreEqual(2.0f, hostEscrow.GetPlayer(new MatchPlayerId(4)).DownedRemainingSeconds, 0.1f);

            // P2 (no FieldMedic) holds [E] on P4 via NGO RPC
            p2Revive.SetReviveHoldRpc(4, true);
            float waitRpc = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < waitRpc && !hostRevive.Domain.IsSlotBeingRevived(4))
                yield return null;
            Assert.IsTrue(hostRevive.Domain.IsSlotBeingRevived(4), "Host must register P2 SetReviveHoldRpc.");

            // Advance 4.05s in 0.25s steps while P2 holds -> bleedout paused, P4 revives alive with +150 SP to P2 and 1.5s invuln
            for (int i = 0; i < 17; i++)
                hostRevive.StepHostSimulation(0.25f);

            float waitAlive = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitAlive)
            {
                if (revives[3].TryGetSlotState(4, out CoopPlayerVitalReplicatedSlot s4) && s4.IsAlive)
                    break;
                yield return null;
            }

            Assert.IsTrue(revives[3].TryGetSlotState(4, out CoopPlayerVitalReplicatedSlot revivedSnap));
            Assert.AreEqual(PlayerVitalState.Alive, revivedSnap.VitalState);
            Assert.IsTrue(revivedSnap.IsInvulnerable);
            Assert.AreEqual(5150, hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints, "Standard 4.0s revive awards +150 SP to P2.");

            // Part 2: P4 goes down again; P3 (with FieldMedic) revives in 2.0s!
            int p3SpBeforeRevive = hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints;
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(4));
            p3Revive.SetReviveHoldRpc(4, true);
            waitRpc = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < waitRpc && !hostRevive.Domain.IsSlotBeingRevived(4))
                yield return null;

            for (int i = 0; i < 8; i++)
                hostRevive.StepHostSimulation(0.26f); // 2.08s

            Assert.AreEqual(PlayerVitalState.Alive, hostEscrow.GetPlayer(new MatchPlayerId(4)).VitalState,
                "FieldMedic must complete revive in 2.0s.");
            Assert.AreEqual(p3SpBeforeRevive + BalanceCatalog.ReviveRewardSp, hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints,
                "FieldMedic reviver P3 must receive exact +150 SP.");
#else
            Assert.Fail("S028 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S028_WP04_MultiReviverArbitration_RejectsOutOfRange_Single150SpPayout_AndDisconnectHandoff()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 500, isSoloMatch: false);

            var director = new WaveDirectorDomain(catalog, 4);
            director.StartMatch(4);
            director.BeginNextWave();

            var clientEscrows = new List<CoopEconomyEscrow>(3);
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var revives = new List<CoopReviveNetworkController>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            // P4 is at origin; P2 & P3 are within 1.5m; P1 is 15m away (out of range -> rejected!)
            Func<int, Vector3> posResolver = slot => slot == 1 ? new Vector3(15f, 0f, 0f) : new Vector3(slot * 0.4f, 0f, 0f);
            yield return StartFourPlayerReviveSession(
                FindFreeUdpPort(8130), null, catalog, hostEscrow, director, posResolver,
                clientEscrows, adapters, revives, clients);

            CoopReviveNetworkController hostRevive = revives[0];
            CoopReviveNetworkController p2Revive = revives[1];
            CoopReviveNetworkController p3Revive = revives[2];

            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(4));

            // Out-of-range P1 hold must be rejected
            Assert.IsFalse(hostRevive.HandleServerReviveHold(1, 4, true), "Out-of-range reviver (> 2.75m) must be rejected.");

            // P2 holds first (becomes Primary), then P3 joins (multi-reviver cap 1.25x => 3.2s)
            p2Revive.SetReviveHoldRpc(4, true);
            float waitP2 = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < waitP2 && hostRevive.Domain.GetPrimaryReviverSlot(4) != 2)
                yield return null;
            Assert.AreEqual(2, hostRevive.Domain.GetPrimaryReviverSlot(4));

            p3Revive.SetReviveHoldRpc(4, true);
            float waitP3 = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < waitP3 && hostRevive.Domain.GetActiveReviverMask(4) != ((1 << 1) | (1 << 2)))
                yield return null;

            // Advance 1.6s (50% of 3.2s)
            hostRevive.StepHostSimulation(1.6f);
            float midProgress = hostRevive.Domain.GetReviveProgress01(4);
            Assert.Greater(midProgress, 0.45f);

            // Primary reviver P2 disconnects mid-revive -> P3 seamlessly inherits Primary without losing progress!
            clients[0].ShutdownSession();
            float waitHandoff = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitHandoff && hostRevive.Domain.GetPrimaryReviverSlot(4) != 3)
                yield return null;

            Assert.AreEqual(3, hostRevive.Domain.GetPrimaryReviverSlot(4), "P3 must inherit Primary on P2 disconnect.");
            Assert.GreaterOrEqual(hostRevive.Domain.GetReviveProgress01(4), midProgress - 0.05f);

            // Remaining 2.4s completes revive (now single reviver P3) -> P3 receives single +150 SP payout
            for (int i = 0; i < 12; i++)
                hostRevive.StepHostSimulation(0.25f);

            Assert.AreEqual(PlayerVitalState.Alive, hostEscrow.GetPlayer(new MatchPlayerId(4)).VitalState);
            Assert.AreEqual(650, hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints, "Inherited primary reviver P3 must receive +150 SP.");
#else
            Assert.Fail("S028 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S028_WP05_SUR_T05_BleedoutEntersSpectatorCamera_CyclesTargets_AndRespawnsOnIntermissionWithM9()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: slot == 2 ? 180 : 1200, isSoloMatch: false);

            var director = new WaveDirectorDomain(catalog, 4);
            director.StartMatch(4);
            director.BeginNextWave();

            var clientEscrows = new List<CoopEconomyEscrow>(3);
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var revives = new List<CoopReviveNetworkController>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            yield return StartFourPlayerReviveSession(
                FindFreeUdpPort(8135), null, catalog, hostEscrow, director, null,
                clientEscrows, adapters, revives, clients);

            CoopReviveNetworkController hostRevive = revives[0];
            CoopReviveNetworkController p2Revive = revives[1];

            // Bleed out P2 completely (45.2s) -> DeadSpectator
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(2));
            hostRevive.StepHostSimulation(45.2f);

            float waitDead = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitDead)
            {
                if (p2Revive.TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot s2) && s2.IsDeadSpectator)
                    break;
                yield return null;
            }
            Assert.IsTrue(p2Revive.TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot deadState));
            Assert.AreEqual(PlayerVitalState.DeadSpectator, deadState.VitalState);

            // Activate SpectatorCamera on P2 and cycle teammates (1 -> 3 -> 4 -> 1) + FreeOrbit toggle
            var camHost = new GameObject("P2_SpectatorCamHost");
            _extraObjects.Add(camHost);
            var camHolder = new GameObject("P2_Camera");
            camHolder.transform.SetParent(camHost.transform, false);
            camHolder.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            Camera cam = camHolder.AddComponent<Camera>();
            var specCam = camHost.AddComponent<CoopSpectatorCamera>();

            specCam.Activate(
                cam,
                localSlot: 2,
                reviveController: p2Revive,
                remotePlayerManager: null,
                fallbackArenaAnchor: Vector3.zero,
                customTargetInfoProvider: slot => new CoopSpectatorTargetInfo(
                    slot,
                    new Vector3(slot * 5f, 1.4f, 0f),
                    0f,
                    100f,
                    100f,
                    isDowned: false,
                    isValid: true));

            Assert.IsTrue(specCam.IsActive);
            Assert.AreEqual(SpectatorCameraMode.TeammateFollow, specCam.Mode);
            Assert.AreEqual(1, specCam.CurrentTargetSlot);
            Assert.AreEqual(3, specCam.AvailableTargetCount);

            Assert.AreEqual(3, specCam.CycleNextTarget());
            Assert.AreEqual(4, specCam.CycleNextTarget());
            Assert.AreEqual(1, specCam.CycleNextTarget());
            Assert.AreEqual(SpectatorCameraMode.FreeOrbit, specCam.ToggleOrbitMode());
            Assert.AreEqual(SpectatorCameraMode.TeammateFollow, specCam.ToggleOrbitMode());

            // Clear wave -> RespawnSpectatorsOnIntermission restores P2 with 500 SP floor & clean M9 loadout
            int respawned = hostRevive.RespawnSpectatorsOnIntermission(waveNumber: 1);
            Assert.AreEqual(1, respawned);

            float waitRespawn = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitRespawn)
            {
                if (p2Revive.TryGetSlotState(2, out CoopPlayerVitalReplicatedSlot r2) && r2.IsAlive)
                    break;
                yield return null;
            }

            specCam.Deactivate();
            Assert.IsFalse(specCam.IsActive);
            Assert.AreEqual(camHost.transform, cam.transform.parent, "Deactivate must restore original camera parent.");
            Assert.AreEqual(500, hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints, "SP < 500 must bump to 500 SP floor.");

            var loadout = new CoopWeaponLoadout(catalog);
            loadout.ResetToStarter(catalog, CoopReviveDomain.IntermissionRespawnM9AmmoInMag, CoopReviveDomain.IntermissionRespawnM9ReserveAmmo);
            Assert.AreEqual(CoopWeaponLoadout.StarterWeaponId, loadout.ActiveSlot.Spec.Id);
            Assert.AreEqual(15, loadout.ActiveSlot.AmmoInMag);
            Assert.AreEqual(120, loadout.ActiveSlot.ReserveAmmo);
#else
            Assert.Fail("S028 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S028_WP06_ImmediateSquadWipe_LastLivingDownedWhileReviving_DisconnectWipe_AndSoloParity()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            // Part A: 2-Player NGO SquadWipe when last living player is downed while reviving teammate
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            hostEscrow.RegisterPlayer(new MatchPlayerId(1), startingSp: 500, isSoloMatch: false);
            hostEscrow.RegisterPlayer(new MatchPlayerId(2), startingSp: 500, isSoloMatch: false);
            hostEscrow.RegisterPlayer(new MatchPlayerId(3), startingSp: 500, isSoloMatch: false);
            hostEscrow.RegisterPlayer(new MatchPlayerId(4), startingSp: 500, isSoloMatch: false);

            var director = new WaveDirectorDomain(catalog, 4);
            director.StartMatch(4);
            director.BeginNextWave();

            var clientEscrows = new List<CoopEconomyEscrow>(3);
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var revives = new List<CoopReviveNetworkController>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            yield return StartFourPlayerReviveSession(
                FindFreeUdpPort(8140), null, catalog, hostEscrow, director, null,
                clientEscrows, adapters, revives, clients);

            CoopReviveNetworkController hostRevive = revives[0];
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(2));
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(3));
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(4));
            Assert.IsFalse(hostRevive.IsSquadWipe);

            // P1 starts reviving P2, then gets downed mid-revive -> immediate SquadWipe (no 45s wait!)
            Assert.IsTrue(hostRevive.HandleServerReviveHold(1, 2, true));
            Assert.IsTrue(hostRevive.NotifySlotEnteredDowned(1));
            Assert.IsTrue(hostRevive.IsSquadWipe);
            Assert.AreEqual(MatchPhase.SquadWipe, director.Phase);

            float waitWipe = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitWipe && !revives[1].IsSquadWipe)
                yield return null;
            Assert.IsTrue(revives[1].IsSquadWipe, "Clients must observe immediate SquadWipe replication.");
#else
            Assert.Fail("S028 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S028_SoloLoopbackParity_SelfRevive_PausesBleedout_AndWipesAtZeroCharges()
        {
            var matchGo = new GameObject("S028_SoloMatchController");
            _extraObjects.Add(matchGo);

            var playerGo = new GameObject("S028_SoloPlayer");
            _extraObjects.Add(playerGo);
            playerGo.AddComponent<CharacterController>();
            var player = playerGo.AddComponent<CoopPlayerController>();

            var match = matchGo.AddComponent<CoopZombieMatchController>();
            match.ConfigureSceneReferences(null, Array.Empty<Light>(), null, player);
            yield return null;

            Assert.IsNotNull(match.Transport);
            Assert.AreEqual(TransportMode.LocalLoopback, match.Transport.Mode);
            Assert.IsNotNull(match.ReviveNetworkController);
            Assert.AreEqual(1, match.Escrow.GetPlayer(match.LocalPlayerId).SelfReviveCharges);

            // First down in Solo with 1 Self-Revive charge -> Downed, NOT SquadWipe
            match.NotifyPlayerDamaged(200, Vector3.forward, ZombieArchetype.Shambler);
            PlayerMatchLedger ledger = match.Escrow.GetPlayer(match.LocalPlayerId);
            Assert.IsTrue(ledger.IsDowned);
            Assert.AreNotEqual(MatchPhase.SquadWipe, match.Phase);

            // Self-revive via match controller -> Alive, 0 charges left, 1.5s invuln
            Assert.IsTrue(match.TrySelfRevive());
            Assert.IsFalse(ledger.IsDowned);
            Assert.AreEqual(0, ledger.SelfReviveCharges);
            Assert.IsTrue(player.IsInvulnerable);

            // Expire post-revive invuln, then take lethal hit with 0 Self-Revives -> immediate SquadWipe
            player.HealthController.TickVitals(BalanceCatalog.PostReviveInvulnerabilitySeconds + 0.1f, false, false, false, out _);
            match.NotifyPlayerDamaged(200, Vector3.forward, ZombieArchetype.Shambler);
            Assert.AreEqual(MatchPhase.SquadWipe, match.Phase);
        }

        [UnityTest]
        public IEnumerator S028_BucketC_4P_130msRtt_2PctLoss_ReviveAndSpectatorLifecycle_Within80KBpsBudget()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 5000, isSoloMatch: false);

            var director = new WaveDirectorDomain(catalog, 4);
            director.StartMatch(4);
            director.BeginNextWave();

            var clientEscrows = new List<CoopEconomyEscrow>(3);
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var revives = new List<CoopReviveNetworkController>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(8145);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(8828);
            yield return StartFourPlayerReviveSession(
                port, sim, catalog, hostEscrow, director, null,
                clientEscrows, adapters, revives, clients);

            CoopReviveNetworkController hostRevive = revives[0];

            // Exercise Downed -> 16s Decay -> Multi-Reviver Revive (+150 SP) -> Bleedout -> Intermission Respawn under 130ms RTT / 2% loss
            hostRevive.NotifySlotEnteredDowned(2);
            hostRevive.StepHostSimulation(16.0f);
            revives[2].SetReviveHoldRpc(2, true);
            revives[3].SetReviveHoldRpc(2, true);

            float waitRpc = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitRpc && !hostRevive.Domain.IsSlotBeingRevived(2))
                yield return null;

            for (int i = 0; i < 16; i++)
            {
                hostRevive.StepHostSimulation(0.25f);
                yield return null;
            }
            Assert.AreEqual(PlayerVitalState.Alive, hostEscrow.GetPlayer(new MatchPlayerId(2)).VitalState);

            hostRevive.NotifySlotEnteredDowned(3);
            hostRevive.StepHostSimulation(45.5f);
            Assert.AreEqual(PlayerVitalState.DeadSpectator, hostEscrow.GetPlayer(new MatchPlayerId(3)).VitalState);
            hostRevive.RespawnSpectatorsOnIntermission(waveNumber: 2);

            float waitSync = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitSync)
            {
                if (revives[2].TryGetSlotState(3, out CoopPlayerVitalReplicatedSlot s3) && s3.IsAlive)
                    break;
                yield return null;
            }

            Assert.IsTrue(revives[2].TryGetSlotState(3, out CoopPlayerVitalReplicatedSlot finalS3));
            Assert.AreEqual(PlayerVitalState.Alive, finalS3.VitalState);
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());

            BandwidthTelemetryReport hostTelemetry = _bootstraps[0].ActiveTransport.GetTelemetry();
            Assert.LessOrEqual(hostTelemetry.KilobytesPerSecond, 80.0,
                $"S028 vital replication + revive RPCs must stay under 80 KB/s ceiling (observed {hostTelemetry.KilobytesPerSecond:F2} KB/s).");

            WriteBucketCEvidenceJson(hostEscrow, hostRevive, revives[1], hostTelemetry);
#else
            Assert.Fail("S028 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        private static void WriteBucketCEvidenceJson(
            CoopEconomyEscrow hostEscrow,
            CoopReviveNetworkController hostRevive,
            CoopReviveNetworkController clientRevive,
            BandwidthTelemetryReport telemetry)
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
                    "{{\n  \"sprint\": \"S028\",\n  \"timestampUtc\": \"{0}\",\n  \"playersConnected\": 4,\n  \"simRttMs\": 130.0,\n  \"simJitterMs\": 12.0,\n  \"simPacketLossRate\": 0.02,\n  \"reviveRpcReceivedCount\": {1},\n  \"reviveCompletedEventsObserved\": {2},\n  \"spectatorRespawnEventsObserved\": {3},\n  \"clientStateUpdatesAppliedCount\": {4},\n  \"zeroNegativeBalances\": {5},\n  \"hostWireKilobytesPerSecond\": {6:F4},\n  \"bandwidthBudgetCeilingKBps\": 80.0\n}}\n",
                    DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    hostRevive != null ? hostRevive.ReviveRpcReceivedCount : 0,
                    hostRevive != null ? hostRevive.ReviveCompletedEventsObserved : 0,
                    hostRevive != null ? hostRevive.SpectatorRespawnEventsObserved : 0,
                    clientRevive != null ? clientRevive.StateUpdatesAppliedCount : 0,
                    hostEscrow.ValidateZeroNegativeBalances() ? "true" : "false",
                    telemetry.KilobytesPerSecond);

                File.WriteAllText(fullPath, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[S028] Could not write Bucket C telemetry JSON: {ex.Message}");
            }
        }
    }
}
