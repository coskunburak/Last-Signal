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
    /// S026 Bucket B &amp; Bucket C Verification Suite (WP-01 through WP-06):
    /// Live 4-Player (1 Host + 3 Clients) Unity NGO 2.12.0 verification of Host-authoritative
    /// CoopEconomyEscrow RPCs (SubmitTransactionRpc), monotonic CommandId idempotency lock,
    /// spoofed-slot rejection, simultaneous 4-client door/box click races, authoritative
    /// SP &amp; Salvage NetworkVariable replication, disconnect lock release, and <= 80 KB/s ceiling.
    /// </summary>
    [TestFixture]
    public sealed class CoopDoubleSpendMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string TelemetryOutputRelativePath = "Docs/06_Implementation_Records/S026_Host_Authoritative_Escrow_RPCs/Evidence/S026_BucketC_4P_Telemetry.json";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;

            Scene isolated = SceneManager.CreateScene($"S026_DoubleSpend_{++_sceneSeq}");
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

        private GameObject ResolveOrBuildPlayerPrefabWithEconomyAdapter(GameObject basePlayerPrefab, out bool usedRuntimeClone)
        {
            usedRuntimeClone = false;
            if (basePlayerPrefab == null)
                return null;

            if (basePlayerPrefab.GetComponent<CoopEconomyNetworkAdapter>() != null)
                return basePlayerPrefab;

            // Inactive parent keeps activeSelf=true on the template while hiding it from FindObjectsByType<NetworkObject>.
            var holder = new GameObject("S026_RuntimePlayerPrefabHolder");
            holder.SetActive(false);
            _extraObjects.Add(holder);

            GameObject clone = UnityEngine.Object.Instantiate(basePlayerPrefab, holder.transform);
            clone.name = "S026_PF_Net_CoopPlayer";
            clone.AddComponent<CoopEconomyNetworkAdapter>();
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
            Assert.Fail("S026 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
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
        private IEnumerator Start4PlayerNgoSession(
            ushort port,
            CoopNetworkSimulationProfile? simProfile,
            CoopEconomyEscrow hostEscrow,
            CoopSupplyBoxService hostBox,
            CoopEconomyEscrow[] clientEscrows,
            List<CoopEconomyNetworkAdapter> outClientAdapters,
            List<CoopNetworkBootstrap> outClients)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefabAsset);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefabWithEconomyAdapter(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S026_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            if (simProfile.HasValue)
            {
                CoopNetworkSimulationProfile p = simProfile.Value;
                host.ConfigureNetworkSimulation(in p);
            }
            Assert.IsTrue(host.StartCoopHost(port), "Host failed to start.");
            yield return null;

            for (int i = 0; i < 3; i++)
            {
                CoopNetworkBootstrap client = SpawnBootstrapInstance($"S026_Client_{i + 2}", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                if (simProfile.HasValue)
                    client.ConfigureNetworkSimulation(simProfile.Value.WithSeed(5100 + i));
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

            Assert.AreEqual(4, host.ConnectedClientCount, "All 4 NGO peers (P1..P4) must be approved and connected.");

            // Bind host authority to host player adapter (shared across all server-side PlayerObjects on host NM)
            CoopEconomyNetworkAdapter hostAdapter = host.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopEconomyNetworkAdapter>();
            Assert.IsNotNull(hostAdapter, "Host PlayerObject must carry CoopEconomyNetworkAdapter.");
            hostAdapter.ConfigureDirectHostAuthority(hostEscrow, isHost: true, transport: host.ActiveTransport, supplyBox: hostBox);
            outClientAdapters.Add(hostAdapter);

            for (int i = 0; i < 3; i++)
            {
                CoopEconomyNetworkAdapter clientAdapter = outClients[i].NetworkManager.LocalClient.PlayerObject.GetComponent<CoopEconomyNetworkAdapter>();
                Assert.IsNotNull(clientAdapter, $"Client P{i + 2} PlayerObject must carry CoopEconomyNetworkAdapter.");
                clientAdapter.Bind(outClients[i].ActiveTransport, clientEscrows[i]);
                outClientAdapters.Add(clientAdapter);
            }

            hostAdapter.PublishAuthoritativeLedgerSnapshot(force: true);
            yield return null;
        }
#endif

        [UnityTest]
        public IEnumerator S026_WP01_WP04_DuplicateCommandReplay_And_SpoofedSlot_ZeroDoubleSpend_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
            {
                var pid = new MatchPlayerId(slot);
                hostEscrow.RegisterPlayer(pid, startingSp: 2000, isSoloMatch: false);
                hostEscrow.GrantSalvage(new CommandId(0, slot), pid, 150);
            }

            var clientEscrows = new[]
            {
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog)
            };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7981);
            yield return Start4PlayerNgoSession(port, null, hostEscrow, null, clientEscrows, adapters, clients);

            CoopEconomyNetworkAdapter p2Adapter = adapters[1];
            CommandId legitimateCmd = p2Adapter.NextLocalCommandId();
            Assert.AreEqual(2, legitimateCmd.PlayerSlot);
            Assert.AreEqual(1L, legitimateCmd.Sequence);

            // Submit legitimate 600 SP spend + 2 identical packet replays + 1 spoofed P3 command from P2
            p2Adapter.SubmitTransactionWithCommandId(legitimateCmd, CoopEconomyActionType.SpendSignalPoints, 600);
            p2Adapter.SubmitTransactionWithCommandId(legitimateCmd, CoopEconomyActionType.SpendSignalPoints, 600);
            p2Adapter.SubmitTransactionWithCommandId(legitimateCmd, CoopEconomyActionType.SpendSignalPoints, 600);
            p2Adapter.SubmitTransactionWithCommandId(new CommandId(3, 99L), CoopEconomyActionType.SpendSignalPoints, 500);

            float waitDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitDeadline)
            {
                if (hostEscrow.TotalDuplicateCommandsRejected >= 2L &&
                    clientEscrows[0].HasPlayer(new MatchPlayerId(2)) &&
                    clientEscrows[0].GetPlayer(new MatchPlayerId(2)).SignalPoints == 1400)
                {
                    break;
                }
                yield return null;
            }

            Assert.AreEqual(1400, hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints,
                "P2 must be charged exactly once (600 SP) despite 3 identical RPC submissions.");
            Assert.AreEqual(2000, hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints,
                "P2 spoofing PlayerSlot=3 must never deduct P3 SP.");
            Assert.GreaterOrEqual(hostEscrow.TotalDuplicateCommandsRejected, 2L);
            Assert.AreEqual(1400, clientEscrows[0].GetPlayer(new MatchPlayerId(2)).SignalPoints,
                "Client P2 must observe authoritative 1400 SP via NetworkVariable replication.");
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S026 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S026_WP05_Simultaneous4Client_ZoneDoorRace_OnlyOnePlayerCharged_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 2500, isSoloMatch: false);

            var clientEscrows = new[]
            {
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog)
            };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7982);
            yield return Start4PlayerNgoSession(port, null, hostEscrow, null, clientEscrows, adapters, clients);

            int doorTargetId = CoopEconomyTargetId.FromKey("north_yard");
            const int doorCostSp = 1000;

            // All 4 players (Host P1 + Clients P2, P3, P4) click the exact same Zone Door in the same frame!
            for (int i = 0; i < 4; i++)
                adapters[i].SubmitLocalTransaction(CoopEconomyActionType.UnlockZoneDoor, doorTargetId, doorCostSp);

            float waitDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitDeadline)
            {
                if (hostEscrow.TotalCommittedTransactions >= 1L &&
                    hostEscrow.TotalRejectedTransactions >= 3L)
                {
                    break;
                }
                yield return null;
            }

            // Wait for NetworkVariable replication to converge across all 3 clients
            float syncDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < syncDeadline)
            {
                bool allSynced = true;
                for (int c = 0; c < 3 && allSynced; c++)
                {
                    if (clientEscrows[c].LedgerRevision < hostEscrow.LedgerRevision)
                    {
                        allSynced = false;
                        break;
                    }
                    for (int slot = 1; slot <= 4; slot++)
                    {
                        if (!clientEscrows[c].HasPlayer(new MatchPlayerId(slot)))
                        {
                            allSynced = false;
                            break;
                        }
                    }
                }
                if (allSynced)
                    break;
                yield return null;
            }

            int chargedPlayers = 0;
            int totalSpAcrossSquad = 0;
            for (int slot = 1; slot <= 4; slot++)
            {
                int sp = hostEscrow.GetPlayer(new MatchPlayerId(slot)).SignalPoints;
                totalSpAcrossSquad += sp;
                if (sp == 1500)
                    chargedPlayers++;
                else
                    Assert.AreEqual(2500, sp, $"Non-winning slot P{slot} must retain full 2500 SP.");
            }

            Assert.AreEqual(1, chargedPlayers, "Simultaneous 4-client door click race must charge exactly ONE winner.");
            Assert.AreEqual(9000, totalSpAcrossSquad, "Total squad SP must reflect exactly one 1000 SP charge.");
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());

            // Every client's replicated ledger must match Host's exact SP for all 4 slots
            for (int c = 0; c < 3; c++)
            {
                for (int slot = 1; slot <= 4; slot++)
                {
                    Assert.AreEqual(
                        hostEscrow.GetPlayer(new MatchPlayerId(slot)).SignalPoints,
                        clientEscrows[c].GetPlayer(new MatchPlayerId(slot)).SignalPoints,
                        $"Client P{c + 2} must match Host SP for slot P{slot}.");
                }
            }
#else
            Assert.Fail("S026 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S026_WP05_Simultaneous4Client_SupplyBoxRace_OnlyOneRollerCharged_And_DisconnectReleasesLock_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            var hostBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2026);
            hostBox.ConfigureAnchors(totalAnchorCount: 3, initialAnchorIndex: 0);

            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 2000, isSoloMatch: false);

            var clientEscrows = new[]
            {
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog)
            };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7983);
            yield return Start4PlayerNgoSession(port, null, hostEscrow, hostBox, clientEscrows, adapters, clients);

            // Simultaneous 4-client race on Mystery Supply Box (950 SP)
            for (int i = 0; i < 4; i++)
                adapters[i].SubmitLocalTransaction(CoopEconomyActionType.RollSupplyBox, targetId: 1, auxParam: 1);

            float waitDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < waitDeadline)
            {
                if (hostBox.State == SupplyBoxState.Rolling &&
                    hostEscrow.TotalRejectedTransactions >= 3L)
                {
                    break;
                }
                yield return null;
            }

            Assert.AreEqual(SupplyBoxState.Rolling, hostBox.State, "Supply Box must lock into Rolling state.");
            Assert.IsTrue(hostBox.HasLockedRoller);

            int chargedCount = 0;
            for (int slot = 1; slot <= 4; slot++)
            {
                int sp = hostEscrow.GetPlayer(new MatchPlayerId(slot)).SignalPoints;
                if (sp == 1050)
                    chargedCount++;
                else
                    Assert.AreEqual(2000, sp, $"Losing box clicker P{slot} must never be charged.");
            }
            Assert.AreEqual(1, chargedCount, "Exactly 1 player may win the simultaneous Supply Box race.");

            // If a remote roller disconnects mid-roll, lock releases cleanly so squad is never softlocked
            MatchPlayerId lockedRoller = hostBox.LockedRollerId;
            hostBox.OnRollerDisconnected(lockedRoller);
            Assert.AreEqual(SupplyBoxState.Idle, hostBox.State, "Supply Box must unlock cleanly when roller disconnects.");
            Assert.IsFalse(hostBox.HasLockedRoller);
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S026 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S026_WP03_WP06_AuthoritativeSpAndSalvageReplication_ZeroNegativeBalances_And_BandwidthCeiling_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
            {
                var pid = new MatchPlayerId(slot);
                hostEscrow.RegisterPlayer(pid, startingSp: 5000, isSoloMatch: false);
                hostEscrow.GrantSalvage(new CommandId(0, slot), pid, 300);
            }

            var clientEscrows = new[]
            {
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog),
                new CoopEconomyEscrow(catalog)
            };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7984);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCHighLatency.WithSeed(6060);
            yield return Start4PlayerNgoSession(port, sim, hostEscrow, null, clientEscrows, adapters, clients);

            // Power online by P1, then interleaved multi-client Perks, Overclock, AmmoMod, Armor, and Overdraft attempts
            adapters[0].SubmitLocalTransaction(CoopEconomyActionType.ActivatePowerGrid, 0, BalanceCatalog.GeneratorActivationCostSp);
            yield return new WaitForSeconds(0.25f);

            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.VanguardRig);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.PurchaseOverclock, (int)OverclockTier.Tier1);
            adapters[3].SubmitLocalTransaction(CoopEconomyActionType.PurchaseAmmoMod, (int)AmmoModType.CryoSlow);
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchaseArmorPlates, 0, 25);
            // Attempted massive overdraft from P4
            adapters[3].SubmitLocalTransaction(CoopEconomyActionType.SpendSignalPoints, 999999);
            adapters[3].SubmitLocalTransaction(CoopEconomyActionType.SpendSalvage, 999999);

            float waitDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < waitDeadline)
            {
                if (clientEscrows[0].PowerGridOnline &&
                    clientEscrows[0].GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.VanguardRig) &&
                    clientEscrows[1].GetPlayer(new MatchPlayerId(3)).WeaponOverclockTier == OverclockTier.Tier1 &&
                    clientEscrows[2].GetPlayer(new MatchPlayerId(4)).WeaponAmmoMod == AmmoModType.CryoSlow)
                {
                    break;
                }
                yield return null;
            }

            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
            Assert.IsTrue(hostEscrow.PowerGridOnline);
            Assert.IsTrue(hostEscrow.GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.VanguardRig));
            Assert.AreEqual(OverclockTier.Tier1, hostEscrow.GetPlayer(new MatchPlayerId(3)).WeaponOverclockTier);
            Assert.AreEqual(AmmoModType.CryoSlow, hostEscrow.GetPlayer(new MatchPlayerId(4)).WeaponAmmoMod);

            for (int c = 0; c < 3; c++)
            {
                Assert.IsTrue(clientEscrows[c].ValidateZeroNegativeBalances());
                Assert.IsTrue(clientEscrows[c].PowerGridOnline);
                for (int slot = 1; slot <= 4; slot++)
                {
                    var pid = new MatchPlayerId(slot);
                    Assert.AreEqual(hostEscrow.GetPlayer(pid).SignalPoints, clientEscrows[c].GetPlayer(pid).SignalPoints);
                    Assert.AreEqual(hostEscrow.GetPlayer(pid).Salvage, clientEscrows[c].GetPlayer(pid).Salvage);
                }
            }

            BandwidthTelemetryReport hostTelemetry = _bootstraps[0].ActiveTransport.GetTelemetry();
            Assert.LessOrEqual(hostTelemetry.KilobytesPerSecond, 80.0,
                $"S026 escrow RPCs + ledger sync must stay well under 80 KB/s ceiling (observed {hostTelemetry.KilobytesPerSecond:F2} KB/s).");

            WriteBucketCEvidenceJson(hostEscrow, hostTelemetry);
#else
            Assert.Fail("S026 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S026_SoloLoopbackParity_EconomyRoutingAndIdempotency_ZeroRegression()
        {
            var matchGo = new GameObject("S026_SoloMatchController");
            _extraObjects.Add(matchGo);
            var match = matchGo.AddComponent<CoopZombieMatchController>();
            yield return null;

            Assert.IsNotNull(match.Escrow);
            Assert.IsNotNull(match.EconomyNetworkAdapter);
            Assert.IsFalse(match.IsRemoteCoopClient);

            CommandId c1 = match.CommandIdGenerator.Next();
            CommandId c2 = match.CommandIdGenerator.Next();
            Assert.AreEqual(1, c1.PlayerSlot);
            Assert.Less(c1.Sequence, c2.Sequence);

            // Grant SP + Salvage on Host and verify door unlock + power activation + zero negative balances
            match.Escrow.AwardPowerUpReward(match.CommandIdGenerator.NextForSlot(0), match.LocalPlayerId, 3000, doubleSignalActive: false);
            Assert.IsTrue(match.TryUnlockZoneDoor(new ZoneId("north_yard"), "North Signal Yard", 1000));
            Assert.IsTrue(match.TryActivatePower());
            Assert.IsTrue(match.PowerGridOnline);
            Assert.IsTrue(match.Escrow.ValidateZeroNegativeBalances());
        }

        private static void WriteBucketCEvidenceJson(CoopEconomyEscrow hostEscrow, BandwidthTelemetryReport telemetry)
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
                    "{{\n  \"sprint\": \"S026\",\n  \"timestampUtc\": \"{0}\",\n  \"playersConnected\": 4,\n  \"simRttMs\": 150.0,\n  \"simJitterMs\": 15.0,\n  \"simPacketLossRate\": 0.02,\n  \"hostCommittedTransactions\": {1},\n  \"hostRejectedTransactions\": {2},\n  \"duplicateCommandsRejected\": {3},\n  \"zeroNegativeBalances\": {4},\n  \"hostWireKilobytesPerSecond\": {5:F4},\n  \"bandwidthBudgetCeilingKBps\": 80.0\n}}\n",
                    DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    hostEscrow.TotalCommittedTransactions,
                    hostEscrow.TotalRejectedTransactions,
                    hostEscrow.TotalDuplicateCommandsRejected,
                    hostEscrow.ValidateZeroNegativeBalances() ? "true" : "false",
                    telemetry.KilobytesPerSecond);

                File.WriteAllText(fullPath, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[S026] Could not write Bucket C telemetry JSON: {ex.Message}");
            }
        }
    }
}
