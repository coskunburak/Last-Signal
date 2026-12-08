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
using UnityEngine.AI;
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
    /// S027 Bucket B &amp; Bucket C Verification Suite (WP-01 through WP-07):
    /// Live 4-Player (1 Host + 3 Clients) Unity NGO 2.12.0 verification of all 8 networked arena stations:
    /// ZoneDoors + NavMeshObstacle carving, Barricades (0..6 planks + silent late-join vs live audio),
    /// Supply Box 4-state machine + roller lock + disconnect unlock, Power Grid + 6 Perks + WallBuy + Overclock,
    /// Arena Trap active/cooldown timers + D-005 friendly-fire safety, Wave 2 late-joiner hydration under
    /// Bucket C 130ms RTT / 12ms jitter / 2% loss &lt;= 80 KB/s, and Solo Loopback zero-socket parity.
    /// </summary>
    [TestFixture]
    public sealed class CoopNetworkedStationsMppmTests
    {
        private const string BootstrapPrefabPath = "Assets/LastSignal/Prefabs/CoopZombies/Network/PF_CoopNetworkBootstrap.prefab";
        private const string TelemetryOutputRelativePath = "Docs/06_Implementation_Records/S027_Networked_Arena_Interactables/Evidence/S027_BucketC_4P_Telemetry.json";

        private static int _sceneSeq;
        private readonly List<CoopNetworkBootstrap> _bootstraps = new List<CoopNetworkBootstrap>();
        private readonly List<GameObject> _extraObjects = new List<GameObject>();

        private sealed class StationRig
        {
            public GameObject Root;
            public CoopZoneDoor NorthDoor;
            public CoopZoneDoor EastDoor;
            public CoopZoneDoor[] Doors;
            public CoopBarricadeWindow Win01;
            public CoopBarricadeWindow Win02;
            public CoopBarricadeWindow[] Barricades;
            public CoopSupplyBoxInteractable SupplyBoxVisual;
            public CoopArenaTrapInteractable Trap;
            public CoopArenaTrapInteractable[] Traps;
            public CoopPowerGenerator Generator;
            public CoopPerkMachine[] PerkMachines;
            public CoopOverclockBench OverclockBench;
            public CoopWallBuy WallBuy;
            public CoopWeaponLoadout[] Loadouts;
        }

        [UnitySetUp]
        public IEnumerator SetUpCleanScene()
        {
            Time.timeScale = 1f;

            Scene isolated = SceneManager.CreateScene($"S027_NetworkedStations_{++_sceneSeq}");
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
            if (hasAdapter && hasStationState)
                return basePlayerPrefab;

            // Inactive parent keeps activeSelf=true on the template while hiding it from FindObjectsByType<NetworkObject>.
            var holder = new GameObject("S027_RuntimePlayerPrefabHolder");
            holder.SetActive(false);
            _extraObjects.Add(holder);

            GameObject clone = UnityEngine.Object.Instantiate(basePlayerPrefab, holder.transform);
            clone.name = "S027_PF_Net_CoopPlayer";
            if (!hasAdapter)
                clone.AddComponent<CoopEconomyNetworkAdapter>();
            if (!hasStationState)
                clone.AddComponent<CoopStationNetworkState>();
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
            Assert.Fail("S027 4P NGO tests require UNITY_EDITOR and LS_HAS_NGO.");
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

        private StationRig CreateStationRig(string rigName, BalanceCatalog catalog)
        {
            var root = new GameObject($"S027_StationRig_{rigName}");
            _extraObjects.Add(root);

            var northDoor = CreateDoor(root.transform, "north_yard", "North Signal Yard", 1000);
            var eastDoor = CreateDoor(root.transform, "east_armory", "East Armory", 1250);
            var win01 = CreateBarricade(root.transform, "win_01", "courtyard");
            var win02 = CreateBarricade(root.transform, "win_02", "courtyard");

            var boxGo = new GameObject("SupplyBox");
            boxGo.transform.SetParent(root.transform, false);
            var boxVisual = boxGo.AddComponent<CoopSupplyBoxInteractable>();
            var anchor0Go = new GameObject("BoxAnchor_0");
            anchor0Go.transform.SetParent(root.transform, false);
            var anchor0 = anchor0Go.AddComponent<CoopSupplyBoxAnchor>();
            anchor0.Configure("courtyard");
            var anchor1Go = new GameObject("BoxAnchor_1");
            anchor1Go.transform.SetParent(root.transform, false);
            anchor1Go.transform.position = new Vector3(8f, 0f, 0f);
            var anchor1 = anchor1Go.AddComponent<CoopSupplyBoxAnchor>();
            anchor1.Configure("north_yard");
            var anchor2Go = new GameObject("BoxAnchor_2");
            anchor2Go.transform.SetParent(root.transform, false);
            anchor2Go.transform.position = new Vector3(-8f, 0f, 0f);
            var anchor2 = anchor2Go.AddComponent<CoopSupplyBoxAnchor>();
            anchor2.Configure("east_armory");
            boxVisual.ConfigureAnchors(new[] { anchor0, anchor1, anchor2 }, initialAnchorIndex: 0);

            var trapGo = new GameObject("ArenaTrap");
            trapGo.transform.SetParent(root.transform, false);
            var trapLightGo = new GameObject("TrapLight");
            trapLightGo.transform.SetParent(trapGo.transform, false);
            var trapLight = trapLightGo.AddComponent<Light>();
            var trap = trapGo.AddComponent<CoopArenaTrapInteractable>();
            trap.Configure("Electric Fence", new Vector3(2.8f, 1.5f, 1.2f), trapGo.transform, null, trapLight);

            var genGo = new GameObject("PowerGenerator");
            genGo.transform.SetParent(root.transform, false);
            var gen = genGo.AddComponent<CoopPowerGenerator>();

            PerkType[] perkTypes =
            {
                PerkType.VanguardRig,
                PerkType.QuickHands,
                PerkType.FieldMedic,
                PerkType.HollowPoint,
                PerkType.Overdrive,
                PerkType.DeadEye
            };
            var perks = new CoopPerkMachine[perkTypes.Length];
            for (int i = 0; i < perkTypes.Length; i++)
            {
                var perkGo = new GameObject($"Perk_{perkTypes[i]}");
                perkGo.transform.SetParent(root.transform, false);
                var pm = perkGo.AddComponent<CoopPerkMachine>();
                pm.Configure(perkTypes[i]);
                perks[i] = pm;
            }

            var benchGo = new GameObject("OverclockBench");
            benchGo.transform.SetParent(root.transform, false);
            var bench = benchGo.AddComponent<CoopOverclockBench>();

            var wallBuyGo = new GameObject("WallBuy");
            wallBuyGo.transform.SetParent(root.transform, false);
            var wallBuy = wallBuyGo.AddComponent<CoopWallBuy>();
            wallBuy.Configure("wpn_ar556_carbine");

            var loadouts = new CoopWeaponLoadout[CoopSnapshotCodec.MaxPlayers + 1];
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                loadouts[slot] = new CoopWeaponLoadout(catalog);

            return new StationRig
            {
                Root = root,
                NorthDoor = northDoor,
                EastDoor = eastDoor,
                Doors = new[] { northDoor, eastDoor },
                Win01 = win01,
                Win02 = win02,
                Barricades = new[] { win01, win02 },
                SupplyBoxVisual = boxVisual,
                Trap = trap,
                Traps = new[] { trap },
                Generator = gen,
                PerkMachines = perks,
                OverclockBench = bench,
                WallBuy = wallBuy,
                Loadouts = loadouts
            };
        }

        private static CoopZoneDoor CreateDoor(Transform parent, string zoneId, string displayName, int costSp)
        {
            var doorGo = new GameObject($"ZoneDoor_{zoneId}");
            doorGo.transform.SetParent(parent, false);
            var barrierGo = new GameObject($"Barrier_{zoneId}");
            barrierGo.transform.SetParent(doorGo.transform, false);
            barrierGo.AddComponent<BoxCollider>();
            var obstacle = barrierGo.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            var door = doorGo.AddComponent<CoopZoneDoor>();
            door.Configure(zoneId, displayName, costSp, barrierGo);
            door.ResetLockState();
            return door;
        }

        private static CoopBarricadeWindow CreateBarricade(Transform parent, string socketId, string zoneId)
        {
            var barGo = new GameObject($"Barricade_{socketId}");
            barGo.transform.SetParent(parent, false);
            var planks = new GameObject[BalanceCatalog.MaxBarricadePlanks];
            for (int i = 0; i < planks.Length; i++)
            {
                planks[i] = new GameObject($"Plank_{i}");
                planks[i].transform.SetParent(barGo.transform, false);
            }
            var win = barGo.AddComponent<CoopBarricadeWindow>();
            win.Configure(socketId, zoneId, null, null, planks);
            win.SyncPlanks(BalanceCatalog.MaxBarricadePlanks);
            return win;
        }

        private static Func<CommandId, MatchPlayerId, CoopEconomyActionType, int, int, CoopEconomyTransactionReceipt> BuildHostStationExecutor(
            BalanceCatalog catalog,
            CoopEconomyEscrow hostEscrow,
            CoopSupplyBoxService hostBox,
            StationRig hostRig,
            CoopStationNetworkState hostStationState,
            CoopCommandIdGenerator hostCmdGen)
        {
            return (cmdId, playerId, actionType, targetId, auxParam) =>
            {
                TransactionResult tx;
                int auxResult = 0;

                switch (actionType)
                {
                    case CoopEconomyActionType.UnlockZoneDoor:
                    {
                        CoopZoneDoor matchedDoor = null;
                        for (int i = 0; i < hostRig.Doors.Length; i++)
                        {
                            if (hostRig.Doors[i].StableTargetId == targetId)
                            {
                                matchedDoor = hostRig.Doors[i];
                                break;
                            }
                        }
                        ZoneId zoneId = matchedDoor != null ? matchedDoor.ZoneId : new ZoneId("zone_" + targetId);
                        int costSp = matchedDoor != null ? matchedDoor.CostSp : (auxParam > 0 ? auxParam : CoopEconomyEscrow.DefaultZoneDoorCostSp);
                        tx = hostEscrow.UnlockZoneDoor(cmdId, playerId, zoneId, costSp);
                        if (tx.Succeeded && matchedDoor != null)
                            matchedDoor.ApplyAuthoritativeState(true);
                        break;
                    }

                    case CoopEconomyActionType.ActivatePowerGrid:
                    {
                        int costSp = auxParam > 0 ? auxParam : BalanceCatalog.GeneratorActivationCostSp;
                        tx = hostEscrow.ActivatePowerGrid(cmdId, playerId, costSp);
                        if (tx.Succeeded)
                        {
                            hostRig.Generator.ApplyPowerStateVisual(true);
                            for (int i = 0; i < hostRig.PerkMachines.Length; i++)
                                hostRig.PerkMachines[i].ApplyPowerStateVisual(true);
                            hostRig.OverclockBench.ApplyPowerStateVisual(true);
                        }
                        break;
                    }

                    case CoopEconomyActionType.PurchasePerk:
                        tx = targetId >= 0 && targetId <= (int)PerkType.DeadEye
                            ? hostEscrow.PurchasePerk(cmdId, playerId, (PerkType)targetId)
                            : new TransactionResult(TransactionStatus.InvalidState);
                        break;

                    case CoopEconomyActionType.BuyWallWeapon:
                    {
                        WeaponId wpnId = CoopWeaponIndexMap.FromByte((byte)(targetId & 0x07));
                        if (!catalog.Weapons.TryGetValue(wpnId, out WeaponSpec spec))
                        {
                            tx = new TransactionResult(TransactionStatus.InvalidState);
                            break;
                        }
                        CoopWeaponLoadout loadout = hostRig.Loadouts[playerId.Slot];
                        int slotIdx = loadout.FindSlotIndex(wpnId);
                        bool owned = slotIdx >= 0;
                        OverclockTier tier = owned ? loadout.GetSlot(slotIdx).OverclockTier : OverclockTier.Tier0;
                        int cost = owned ? BalanceCatalog.GetOverclockWallAmmoCostSp(tier, spec.WallBuyCostSp) : spec.WallBuyCostSp;
                        tx = hostEscrow.SpendSignalPoints(cmdId, playerId, cost);
                        if (tx.Succeeded)
                            loadout.EquipOrBuyWeapon(spec, out _);
                        break;
                    }

                    case CoopEconomyActionType.PurchaseOverclock:
                    {
                        OverclockTier targetTier = targetId >= (int)OverclockTier.Tier1 && targetId <= (int)OverclockTier.Tier3
                            ? (OverclockTier)targetId
                            : OverclockTier.Tier0;
                        CoopWeaponLoadout loadout = hostRig.Loadouts[playerId.Slot];
                        OverclockTier currentTier = loadout?.ActiveSlot != null
                            ? loadout.ActiveSlot.OverclockTier
                            : (OverclockTier)Mathf.Clamp(auxParam, 0, (int)OverclockTier.Tier3);
                        tx = targetTier != OverclockTier.Tier0
                            ? hostEscrow.PurchaseOverclockForSlot(cmdId, playerId, currentTier, targetTier)
                            : new TransactionResult(TransactionStatus.InvalidState);
                        if (tx.Succeeded)
                            loadout?.SetActiveOverclockTier(targetTier);
                        break;
                    }

                    case CoopEconomyActionType.PurchaseAmmoMod:
                    {
                        AmmoModType mod = targetId > (int)AmmoModType.None && targetId <= (int)AmmoModType.ArmorShred
                            ? (AmmoModType)targetId
                            : AmmoModType.None;
                        CoopWeaponLoadout loadout = hostRig.Loadouts[playerId.Slot];
                        AmmoModType currentMod = loadout?.ActiveSlot != null
                            ? loadout.ActiveSlot.AmmoMod
                            : (AmmoModType)Mathf.Clamp(auxParam, 0, (int)AmmoModType.ArmorShred);
                        tx = mod != AmmoModType.None
                            ? hostEscrow.PurchaseAmmoModForSlot(cmdId, playerId, currentMod, mod)
                            : new TransactionResult(TransactionStatus.InvalidState);
                        if (tx.Succeeded)
                            loadout?.SetActiveAmmoMod(mod);
                        break;
                    }

                    case CoopEconomyActionType.RepairBarricade:
                    {
                        SocketId sock = hostRig.Win01.SocketId;
                        for (int i = 0; i < hostRig.Barricades.Length; i++)
                        {
                            if (CoopEconomyTargetId.FromSocketId(hostRig.Barricades[i].SocketId) == targetId || i == targetId)
                            {
                                sock = hostRig.Barricades[i].SocketId;
                                break;
                            }
                        }
                        tx = hostEscrow.RepairBarricade(cmdId, playerId, sock, doubleSignalActive: false);
                        if (tx.Succeeded)
                        {
                            auxResult = hostEscrow.GetBarricadePlanks(sock);
                            for (int i = 0; i < hostRig.Barricades.Length; i++)
                            {
                                if (hostRig.Barricades[i].SocketId == sock)
                                    hostRig.Barricades[i].ApplyAuthoritativePlankCount(auxResult, isInitialSync: false, audio: null, playRepairAudio: true);
                            }
                        }
                        break;
                    }

                    case CoopEconomyActionType.RollSupplyBox:
                    {
                        CoopWeaponLoadout loadout = hostRig.Loadouts[playerId.Slot];
                        int unlockedAnchors = auxParam > 0 ? auxParam : 1;
                        SupplyBoxBeginRollResult roll = hostBox.TryBeginRoll(
                            cmdId,
                            playerId,
                            loadout,
                            unlockedAnchors,
                            hostCmdGen.NextForSlot(0));
                        tx = new TransactionResult(
                            roll.Status,
                            signalPointsDelta: roll.Succeeded ? (roll.SignalPointsRefunded - roll.SignalPointsCharged) : 0);
                        auxResult = roll.TriggeredRelocation ? 1 : 0;
                        break;
                    }

                    case CoopEconomyActionType.ClaimSupplyBox:
                    {
                        if (hostBox.State == SupplyBoxState.Claimable &&
                            hostBox.HasLockedRoller &&
                            hostBox.LockedRollerId != playerId)
                        {
                            tx = new TransactionResult(TransactionStatus.TargetLocked);
                            break;
                        }
                        CoopWeaponLoadout loadout = hostRig.Loadouts[playerId.Slot];
                        if (hostBox.TryClaim(playerId, loadout, out WeaponSpec claimed))
                        {
                            tx = new TransactionResult(TransactionStatus.Committed);
                            auxResult = CoopWeaponIndexMap.ToByte(claimed.Id);
                        }
                        else
                        {
                            tx = new TransactionResult(TransactionStatus.InvalidState);
                        }
                        break;
                    }

                    case CoopEconomyActionType.ActivateArenaTrap:
                    {
                        CoopArenaTrapInteractable trap = targetId >= 0 && targetId < hostRig.Traps.Length ? hostRig.Traps[targetId] : null;
                        if (trap != null && trap.State != ArenaTrapState.Idle)
                        {
                            tx = new TransactionResult(TransactionStatus.TargetLocked);
                            break;
                        }
                        tx = hostEscrow.ActivateArenaTrap(cmdId, playerId, auxParam != 0);
                        if (tx.Succeeded && trap != null)
                            trap.BeginActive(playerId.Slot);
                        break;
                    }

                    default:
                        tx = new TransactionResult(TransactionStatus.InvalidState);
                        break;
                }

                if (tx.Succeeded)
                    hostStationState.PublishAuthoritativeState(force: true);

                int sp = hostEscrow.TryGetPlayer(playerId, out PlayerMatchLedger l) ? l.SignalPoints : 0;
                int salv = l != null ? l.Salvage : 0;
                return new CoopEconomyTransactionReceipt(
                    cmdId,
                    (byte)actionType,
                    targetId,
                    (byte)playerId.Slot,
                    tx.Status,
                    tx.SignalPointsDelta,
                    tx.SalvageDelta,
                    sp,
                    salv,
                    auxResult,
                    hostEscrow.LedgerRevision);
            };
        }

#if LS_HAS_NGO
        private IEnumerator StartNgoSession(
            ushort port,
            int clientCount,
            CoopNetworkSimulationProfile? simProfile,
            BalanceCatalog catalog,
            CoopEconomyEscrow hostEscrow,
            CoopSupplyBoxService hostBox,
            StationRig hostRig,
            bool useCustomStationExecutor,
            List<CoopEconomyEscrow> outClientEscrows,
            List<CoopSupplyBoxService> outClientBoxes,
            List<StationRig> outClientRigs,
            List<CoopEconomyNetworkAdapter> outAdapters,
            List<CoopStationNetworkState> outStationStates,
            List<CoopNetworkBootstrap> outClients)
        {
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            Assert.IsNotNull(prefabAsset);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap host = SpawnBootstrapInstance("S027_Host", registerSingleton: true, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            if (simProfile.HasValue)
            {
                CoopNetworkSimulationProfile p = simProfile.Value;
                host.ConfigureNetworkSimulation(in p);
            }
            Assert.IsTrue(host.StartCoopHost(port), "Host failed to start.");
            yield return null;

            for (int i = 0; i < clientCount; i++)
            {
                CoopNetworkBootstrap client = SpawnBootstrapInstance($"S027_Client_{i + 2}", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
                if (simProfile.HasValue)
                    client.ConfigureNetworkSimulation(simProfile.Value.WithSeed(7100 + i));
                Assert.IsTrue(client.StartCoopClient("127.0.0.1", port), $"Client {i + 2} failed to start.");
                outClients.Add(client);
            }

            int expectedConnected = 1 + clientCount;
            float deadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool ready = host.ConnectedClientCount == expectedConnected
                    && host.NetworkManager.LocalClient != null
                    && host.NetworkManager.LocalClient.PlayerObject != null;

                for (int i = 0; i < clientCount && ready; i++)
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

            Assert.AreEqual(expectedConnected, host.ConnectedClientCount, $"All {expectedConnected} NGO peers must connect.");

            CoopEconomyNetworkAdapter hostAdapter = host.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopEconomyNetworkAdapter>();
            CoopStationNetworkState hostStationState = host.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopStationNetworkState>();
            Assert.IsNotNull(hostAdapter, "Host PlayerObject must carry CoopEconomyNetworkAdapter.");
            Assert.IsNotNull(hostStationState, "Host PlayerObject must carry CoopStationNetworkState.");

            var hostCmdGen = new CoopCommandIdGenerator(0);
            hostStationState.BindStandalone(
                hostEscrow,
                hostBox,
                isHost: true,
                clientSlotResolver: null,
                loadoutResolver: slot => (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers) ? hostRig.Loadouts[slot] : null,
                doors: hostRig.Doors,
                barricades: hostRig.Barricades,
                supplyBoxVisual: hostRig.SupplyBoxVisual,
                traps: hostRig.Traps,
                powerGenerator: hostRig.Generator,
                perkMachines: hostRig.PerkMachines,
                overclockBench: hostRig.OverclockBench);

            hostAdapter.ConfigureDirectHostAuthority(
                hostEscrow,
                isHost: true,
                transport: host.ActiveTransport,
                supplyBox: hostBox,
                customHostExecutor: useCustomStationExecutor
                    ? BuildHostStationExecutor(catalog, hostEscrow, hostBox, hostRig, hostStationState, hostCmdGen)
                    : null);

            outAdapters.Add(hostAdapter);
            outStationStates.Add(hostStationState);

            for (int i = 0; i < clientCount; i++)
            {
                CoopEconomyNetworkAdapter clientAdapter = outClients[i].NetworkManager.LocalClient.PlayerObject.GetComponent<CoopEconomyNetworkAdapter>();
                CoopStationNetworkState clientStationState = outClients[i].NetworkManager.LocalClient.PlayerObject.GetComponent<CoopStationNetworkState>();
                Assert.IsNotNull(clientAdapter);
                Assert.IsNotNull(clientStationState);

                CoopEconomyEscrow cEscrow = outClientEscrows[i];
                CoopSupplyBoxService cBox = outClientBoxes[i];
                StationRig cRig = outClientRigs[i];

                clientAdapter.Bind(outClients[i].ActiveTransport, cEscrow, null, cBox);
                clientStationState.BindStandalone(
                    cEscrow,
                    cBox,
                    isHost: false,
                    clientSlotResolver: null,
                    loadoutResolver: slot => (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers) ? cRig.Loadouts[slot] : null,
                    doors: cRig.Doors,
                    barricades: cRig.Barricades,
                    supplyBoxVisual: cRig.SupplyBoxVisual,
                    traps: cRig.Traps,
                    powerGenerator: cRig.Generator,
                    perkMachines: cRig.PerkMachines,
                    overclockBench: cRig.OverclockBench);

                outAdapters.Add(clientAdapter);
                outStationStates.Add(clientStationState);
            }

            hostAdapter.PublishAuthoritativeLedgerSnapshot(force: true);
            hostStationState.PublishAuthoritativeState(force: true);
            yield return null;
        }
#endif

        [UnityTest]
        public IEnumerator S027_WP01_ZoneDoorUnlockedZonesMask_And_DynamicNavMeshObstacleCarving_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 3000, isSoloMatch: false);

            StationRig hostRig = CreateStationRig("Host", catalog);
            var clientEscrows = new List<CoopEconomyEscrow> { new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog) };
            var clientBoxes = new List<CoopSupplyBoxService> { null, null, null };
            var clientRigs = new List<StationRig> { CreateStationRig("P2", catalog), CreateStationRig("P3", catalog), CreateStationRig("P4", catalog) };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var states = new List<CoopStationNetworkState>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7991);
            yield return StartNgoSession(port, 3, null, catalog, hostEscrow, null, hostRig, useCustomStationExecutor: false,
                clientEscrows, clientBoxes, clientRigs, adapters, states, clients);

            // Initially locked with active NavMeshObstacle carving on all 4 peers
            Assert.IsFalse(hostRig.NorthDoor.IsUnlocked);
            Assert.IsTrue(hostRig.NorthDoor.IsNavMeshCarvingActive);
            for (int c = 0; c < 3; c++)
            {
                Assert.IsFalse(clientRigs[c].NorthDoor.IsUnlocked);
                Assert.IsTrue(clientRigs[c].NorthDoor.IsNavMeshCarvingActive);
                Assert.IsTrue(clientRigs[c].EastDoor.IsNavMeshCarvingActive);
            }

            // P2 unlocks north_yard (1000 SP), P3 unlocks east_armory (1250 SP) via direct ExecuteDirectOnEscrow
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.UnlockZoneDoor, hostRig.NorthDoor.StableTargetId, 1000);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.UnlockZoneDoor, hostRig.EastDoor.StableTargetId, 1250);

            float deadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < deadline)
            {
                bool allOpen = true;
                for (int c = 0; c < 3; c++)
                {
                    if (!clientRigs[c].NorthDoor.IsUnlocked || !clientRigs[c].EastDoor.IsUnlocked)
                    {
                        allOpen = false;
                        break;
                    }
                }
                if (allOpen && hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints == 2000 &&
                    hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints == 1750)
                {
                    break;
                }
                yield return null;
            }

            for (int c = 0; c < 3; c++)
            {
                Assert.IsTrue(clientRigs[c].NorthDoor.IsUnlocked, $"Client P{c + 2} must unlock North Signal Yard.");
                Assert.IsFalse(clientRigs[c].NorthDoor.IsNavMeshCarvingActive, $"Client P{c + 2} must disable NavMesh carving on unlocked door.");
                Assert.IsFalse(clientRigs[c].NorthDoor.NavMeshObstacle.enabled);
                Assert.IsFalse(clientRigs[c].NorthDoor.NavMeshObstacle.carving);

                Assert.IsTrue(clientRigs[c].EastDoor.IsUnlocked, $"Client P{c + 2} must unlock East Armory.");
                Assert.IsFalse(clientRigs[c].EastDoor.IsNavMeshCarvingActive);
            }

            Assert.AreEqual(2000, hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints);
            Assert.AreEqual(1750, hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints);
            Assert.AreEqual(3000, hostEscrow.GetPlayer(new MatchPlayerId(1)).SignalPoints);
            Assert.AreEqual(3000, hostEscrow.GetPlayer(new MatchPlayerId(4)).SignalPoints);
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S027 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S027_WP02_WindowBarricadePlanks0To6_ZombieTearAndRepair_SyncAndAudio_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 500, isSoloMatch: false);

            var win1Sock = new SocketId("win_01");
            var win2Sock = new SocketId("win_02");
            hostEscrow.RegisterBarricade(win1Sock, 6);
            hostEscrow.RegisterBarricade(win2Sock, 6);

            StationRig hostRig = CreateStationRig("Host", catalog);
            var clientEscrows = new List<CoopEconomyEscrow> { new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog) };
            var clientBoxes = new List<CoopSupplyBoxService> { null, null, null };
            var clientRigs = new List<StationRig> { CreateStationRig("P2", catalog), CreateStationRig("P3", catalog), CreateStationRig("P4", catalog) };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var states = new List<CoopStationNetworkState>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7992);
            yield return StartNgoSession(port, 3, null, catalog, hostEscrow, null, hostRig, useCustomStationExecutor: false,
                clientEscrows, clientBoxes, clientRigs, adapters, states, clients);

            // Host tears 4 planks off win_01 (6 -> 2)
            for (int i = 0; i < 4; i++)
                Assert.IsTrue(hostEscrow.DamageBarricade(win1Sock));
            hostRig.Win01.SyncPlanks(2);
            states[0].PublishAuthoritativeState(force: true);

            float tearDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < tearDeadline)
            {
                bool allTorn = true;
                for (int c = 0; c < 3; c++)
                {
                    if (clientRigs[c].Win01.CurrentVisualPlankCount != 2)
                    {
                        allTorn = false;
                        break;
                    }
                }
                if (allTorn)
                    break;
                yield return null;
            }

            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(2, clientRigs[c].Win01.CurrentVisualPlankCount);
                Assert.AreEqual(2, clientEscrows[c].GetBarricadePlanks(win1Sock));
                Assert.AreEqual(6, clientRigs[c].Win02.CurrentVisualPlankCount);
                Assert.AreEqual(0, clientRigs[c].Win01.SynchronizedRepairAudioCount,
                    "Zombie plank tear must not fire synchronized repair audio.");
            }

            // Client P2 repairs 1 plank (2 -> 3) via direct ExecuteDirectOnEscrow
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.RepairBarricade, CoopEconomyTargetId.FromSocketId(win1Sock));

            float repairDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < repairDeadline)
            {
                bool allRepaired = true;
                for (int c = 0; c < 3; c++)
                {
                    if (clientRigs[c].Win01.CurrentVisualPlankCount != 3)
                    {
                        allRepaired = false;
                        break;
                    }
                }
                if (allRepaired && hostEscrow.GetBarricadePlanks(win1Sock) == 3)
                    break;
                yield return null;
            }

            Assert.AreEqual(3, hostEscrow.GetBarricadePlanks(win1Sock));
            Assert.AreEqual(500 + BalanceCatalog.BarricadeRepairSpReward, hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints);
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(3, clientRigs[c].Win01.CurrentVisualPlankCount);
                Assert.AreEqual(3, clientEscrows[c].GetBarricadePlanks(win1Sock));
                Assert.GreaterOrEqual(clientRigs[c].Win01.SynchronizedRepairAudioCount, 1,
                    $"Client P{c + 2} must trigger synchronized repair audio on live plank increment.");
            }
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S027 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S027_WP03_SupplyBoxStateMachine_All4States_RollerLock_And_DisconnectUnlock_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 15000, isSoloMatch: false);

            var hostBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2027);
            hostBox.ConfigureAnchors(totalAnchorCount: 3, initialAnchorIndex: 0);
            StationRig hostRig = CreateStationRig("Host", catalog);

            var clientEscrows = new List<CoopEconomyEscrow> { new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog) };
            var clientBoxes = new List<CoopSupplyBoxService>
            {
                new CoopSupplyBoxService(catalog, clientEscrows[0], seed: 1),
                new CoopSupplyBoxService(catalog, clientEscrows[1], seed: 2),
                new CoopSupplyBoxService(catalog, clientEscrows[2], seed: 3)
            };
            var clientRigs = new List<StationRig> { CreateStationRig("P2", catalog), CreateStationRig("P3", catalog), CreateStationRig("P4", catalog) };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var states = new List<CoopStationNetworkState>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7993);
            yield return StartNgoSession(port, 3, null, catalog, hostEscrow, hostBox, hostRig, useCustomStationExecutor: false,
                clientEscrows, clientBoxes, clientRigs, adapters, states, clients);

            // State 1: Idle
            for (int c = 0; c < 3; c++)
                Assert.AreEqual(SupplyBoxState.Idle, clientBoxes[c].State);

            // P2 rolls -> State 2: Rolling
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.RollSupplyBox, targetId: 1, auxParam: 1);
            // P3 attempts concurrent roll -> rejected
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.RollSupplyBox, targetId: 1, auxParam: 1);

            float rollDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < rollDeadline)
            {
                bool allRolling = hostBox.State == SupplyBoxState.Rolling;
                for (int c = 0; c < 3 && allRolling; c++)
                {
                    if (clientBoxes[c].State != SupplyBoxState.Rolling || clientBoxes[c].LockedRollerId.Slot != 2)
                        allRolling = false;
                }
                if (allRolling && hostEscrow.TotalRejectedTransactions >= 1L)
                    break;
                yield return null;
            }

            Assert.AreEqual(SupplyBoxState.Rolling, hostBox.State);
            Assert.AreEqual(2, hostBox.LockedRollerId.Slot);
            Assert.AreEqual(15000, hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints, "Rejected roller must not be charged.");
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(SupplyBoxState.Rolling, clientBoxes[c].State);
                Assert.AreEqual(2, clientBoxes[c].LockedRollerId.Slot);
            }

            // Advance Host SupplyBox to State 3: Claimable
            int[] oneAnchor = { 0 };
            hostBox.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.05f, oneAnchor, out _);
            Assert.AreEqual(SupplyBoxState.Claimable, hostBox.State);
            states[0].PublishAuthoritativeState(force: true);

            float claimableDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < claimableDeadline)
            {
                bool allClaimable = true;
                for (int c = 0; c < 3; c++)
                {
                    if (clientBoxes[c].State != SupplyBoxState.Claimable || clientBoxes[c].LockedRollerId.Slot != 2)
                    {
                        allClaimable = false;
                        break;
                    }
                }
                if (allClaimable)
                    break;
                yield return null;
            }

            // P3 tries to steal P2's Claimable weapon -> TargetLocked
            long p3ReceiptsBefore = adapters[2].ReceiptsReceivedCount;
            long rejectedBeforeSteal = hostEscrow.TotalRejectedTransactions;
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.ClaimSupplyBox);
            float stealWait = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < stealWait &&
                   (adapters[2].ReceiptsReceivedCount == p3ReceiptsBefore || hostEscrow.TotalRejectedTransactions == rejectedBeforeSteal))
            {
                yield return null;
            }
            Assert.Greater(adapters[2].ReceiptsReceivedCount, p3ReceiptsBefore, "Non-roller must receive authoritative ClaimSupplyBox rejection receipt.");
            Assert.AreEqual(TransactionStatus.TargetLocked, adapters[2].LastReceipt.Status, "Non-roller must receive TargetLocked status.");
            Assert.Greater(hostEscrow.TotalRejectedTransactions, rejectedBeforeSteal, "Non-roller must be blocked from stealing Claimable box.");
            Assert.AreEqual(SupplyBoxState.Claimable, hostBox.State);

            // P2 claims -> returns to Idle
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.ClaimSupplyBox);
            float claimedDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < claimedDeadline)
            {
                bool allIdle = hostBox.State == SupplyBoxState.Idle;
                for (int c = 0; c < 3 && allIdle; c++)
                {
                    if (clientBoxes[c].State != SupplyBoxState.Idle || clientBoxes[c].HasLockedRoller)
                        allIdle = false;
                }
                if (allIdle)
                    break;
                yield return null;
            }
            Assert.AreEqual(SupplyBoxState.Idle, hostBox.State);
            Assert.IsFalse(hostBox.HasLockedRoller);

            // Disconnect unlock: P3 rolls to lock box, then P3 disconnects -> box unlocks back to Idle on Host & remaining clients
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.RollSupplyBox, targetId: 1, auxParam: 1);
            float p3RollDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < p3RollDeadline)
            {
                if (hostBox.State == SupplyBoxState.Rolling && hostBox.LockedRollerId.Slot == 3 &&
                    clientBoxes[0].State == SupplyBoxState.Rolling && clientBoxes[2].State == SupplyBoxState.Rolling)
                {
                    break;
                }
                yield return null;
            }
            Assert.AreEqual(SupplyBoxState.Rolling, hostBox.State);
            Assert.AreEqual(3, hostBox.LockedRollerId.Slot);

            clients[1].ShutdownSession();
            float disconnectDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < disconnectDeadline)
            {
                if (hostBox.State == SupplyBoxState.Idle &&
                    !hostBox.HasLockedRoller &&
                    states[0].DisconnectRollerUnlocksCount >= 1 &&
                    clientBoxes[0].State == SupplyBoxState.Idle &&
                    clientBoxes[2].State == SupplyBoxState.Idle)
                {
                    break;
                }
                yield return null;
            }
            Assert.AreEqual(SupplyBoxState.Idle, hostBox.State, "Box must unlock immediately when locked roller P3 disconnects.");
            Assert.IsFalse(hostBox.HasLockedRoller);
            Assert.GreaterOrEqual(states[0].DisconnectRollerUnlocksCount, 1);
            Assert.AreEqual(SupplyBoxState.Idle, clientBoxes[0].State);
            Assert.AreEqual(SupplyBoxState.Idle, clientBoxes[2].State);

            // State 4: Relocating (drive hostBox rolls until relocation threshold triggers)
            int[] allAnchors = { 0, 1, 2 };
            bool triggeredRelocate = false;
            var cmdGen = new CoopCommandIdGenerator(0);
            for (int attempt = 0; attempt < BalanceCatalog.SupplyBoxRelocateMaxUses + 2; attempt++)
            {
                SupplyBoxBeginRollResult roll = hostBox.TryBeginRoll(
                    cmdGen.NextForSlot(0),
                    new MatchPlayerId(1),
                    hostRig.Loadouts[1],
                    allAnchors.Length,
                    cmdGen.NextForSlot(0));
                Assert.IsTrue(roll.Succeeded);
                if (roll.TriggeredRelocation)
                {
                    triggeredRelocate = true;
                    break;
                }
                hostBox.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.05f, allAnchors, out _);
                hostBox.Tick(BalanceCatalog.SupplyBoxClaimWindowSeconds + 0.05f, allAnchors, out _);
            }
            Assert.IsTrue(triggeredRelocate, "SupplyBox must reach Relocating state within RelocateMaxUses.");
            Assert.AreEqual(SupplyBoxState.Relocating, hostBox.State);
            states[0].PublishAuthoritativeState(force: true);

            float relocateDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < relocateDeadline)
            {
                if (clientBoxes[0].State == SupplyBoxState.Relocating && clientBoxes[2].State == SupplyBoxState.Relocating)
                    break;
                yield return null;
            }
            Assert.AreEqual(SupplyBoxState.Relocating, clientBoxes[0].State);
            Assert.AreEqual(SupplyBoxState.Relocating, clientBoxes[2].State);
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S027 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S027_WP04_PowerGrid_SixFieldPerks_WallBuy_AndOverclockBench_Sync_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
            {
                var pid = new MatchPlayerId(slot);
                hostEscrow.RegisterPlayer(pid, startingSp: 12000, isSoloMatch: false);
                hostEscrow.GrantSalvage(new CommandId(0, slot), pid, 400);
            }

            StationRig hostRig = CreateStationRig("Host", catalog);
            var clientEscrows = new List<CoopEconomyEscrow> { new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog) };
            var clientBoxes = new List<CoopSupplyBoxService> { null, null, null };
            var clientRigs = new List<StationRig> { CreateStationRig("P2", catalog), CreateStationRig("P3", catalog), CreateStationRig("P4", catalog) };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var states = new List<CoopStationNetworkState>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7994);
            yield return StartNgoSession(port, 3, null, catalog, hostEscrow, null, hostRig, useCustomStationExecutor: true,
                clientEscrows, clientBoxes, clientRigs, adapters, states, clients);

            // Power starts offline across all machines
            for (int c = 0; c < 3; c++)
            {
                Assert.IsFalse(clientRigs[c].Generator.IsPowerVisualOnline);
                Assert.IsFalse(clientRigs[c].OverclockBench.IsPowerVisualOnline);
                for (int p = 0; p < 6; p++)
                    Assert.IsFalse(clientRigs[c].PerkMachines[p].IsPowerVisualOnline);
            }

            // P2 buys perk while power is offline -> rejected
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.VanguardRig);
            float rejectDeadline = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < rejectDeadline && hostEscrow.TotalRejectedTransactions == 0L)
                yield return null;
            Assert.GreaterOrEqual(hostEscrow.TotalRejectedTransactions, 1L);
            Assert.IsFalse(hostEscrow.GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.VanguardRig));

            // P2 activates power grid -> all 4 peers turn online
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.ActivatePowerGrid, 0, BalanceCatalog.GeneratorActivationCostSp);
            float powerDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < powerDeadline)
            {
                bool allOnline = hostEscrow.PowerGridOnline;
                for (int c = 0; c < 3 && allOnline; c++)
                {
                    if (!clientRigs[c].Generator.IsPowerVisualOnline || !clientRigs[c].OverclockBench.IsPowerVisualOnline)
                        allOnline = false;
                }
                if (allOnline)
                    break;
                yield return null;
            }

            for (int c = 0; c < 3; c++)
            {
                Assert.IsTrue(clientRigs[c].Generator.IsPowerVisualOnline);
                Assert.IsTrue(clientRigs[c].OverclockBench.IsPowerVisualOnline);
                for (int p = 0; p < 6; p++)
                    Assert.IsTrue(clientRigs[c].PerkMachines[p].IsPowerVisualOnline, $"Client P{c + 2} perk machine {p} must illuminate.");
            }

            // Buy all 6 Field Perks across P2 and P3, and WallBuy + Overclock Tier1 + ArcChain AmmoMod on P4
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.VanguardRig);
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.QuickHands);
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.FieldMedic);

            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.HollowPoint);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.Overdrive);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.DeadEye);

            byte carbineIdx = CoopWeaponIndexMap.ToByte(new WeaponId("wpn_ar556_carbine"));
            adapters[3].SubmitLocalTransaction(CoopEconomyActionType.BuyWallWeapon, carbineIdx);
            yield return new WaitForSeconds(0.15f);
            adapters[3].SubmitLocalTransaction(CoopEconomyActionType.PurchaseOverclock, (int)OverclockTier.Tier1, 0);
            adapters[3].SubmitLocalTransaction(CoopEconomyActionType.PurchaseAmmoMod, (int)AmmoModType.ArcChain, 0);

            float upgradeDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < upgradeDeadline)
            {
                bool allSynced = true;
                for (int c = 0; c < 3; c++)
                {
                    if (!clientEscrows[c].GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.FieldMedic) ||
                        !clientEscrows[c].GetPlayer(new MatchPlayerId(3)).HasPerk(PerkType.DeadEye) ||
                        clientRigs[c].Loadouts[4].ActiveSlot == null ||
                        clientRigs[c].Loadouts[4].ActiveSlot.OverclockTier != OverclockTier.Tier1 ||
                        clientRigs[c].Loadouts[4].ActiveSlot.AmmoMod != AmmoModType.ArcChain)
                    {
                        allSynced = false;
                        break;
                    }
                }
                if (allSynced)
                    break;
                yield return null;
            }

            for (int c = 0; c < 3; c++)
            {
                PlayerMatchLedger p2 = clientEscrows[c].GetPlayer(new MatchPlayerId(2));
                Assert.IsTrue(p2.HasPerk(PerkType.VanguardRig));
                Assert.IsTrue(p2.HasPerk(PerkType.QuickHands));
                Assert.IsTrue(p2.HasPerk(PerkType.FieldMedic));

                PlayerMatchLedger p3 = clientEscrows[c].GetPlayer(new MatchPlayerId(3));
                Assert.IsTrue(p3.HasPerk(PerkType.HollowPoint));
                Assert.IsTrue(p3.HasPerk(PerkType.Overdrive));
                Assert.IsTrue(p3.HasPerk(PerkType.DeadEye));

                WeaponSlotState p4Active = clientRigs[c].Loadouts[4].ActiveSlot;
                Assert.IsNotNull(p4Active);
                Assert.AreEqual(new WeaponId("wpn_ar556_carbine"), p4Active.Spec.Id);
                Assert.AreEqual(OverclockTier.Tier1, p4Active.OverclockTier);
                Assert.AreEqual(AmmoModType.ArcChain, p4Active.AmmoMod);
            }
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S027 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S027_WP05_ArenaTrapActiveCooldownTimers_And_FriendlyFireSafeDamage_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
                hostEscrow.RegisterPlayer(new MatchPlayerId(slot), startingSp: 4000, isSoloMatch: false);

            StationRig hostRig = CreateStationRig("Host", catalog);
            var clientEscrows = new List<CoopEconomyEscrow> { new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog) };
            var clientBoxes = new List<CoopSupplyBoxService> { null, null, null };
            var clientRigs = new List<StationRig> { CreateStationRig("P2", catalog), CreateStationRig("P3", catalog), CreateStationRig("P4", catalog) };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var states = new List<CoopStationNetworkState>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            ushort port = FindFreeUdpPort(7995);
            yield return StartNgoSession(port, 3, null, catalog, hostEscrow, null, hostRig, useCustomStationExecutor: true,
                clientEscrows, clientBoxes, clientRigs, adapters, states, clients);

            // Friendly-fire safety (D-005): 0 damage to players
            Assert.AreEqual(0, hostRig.Trap.EvaluatePlayerFriendlyFireDamage(hostRig.Trap.HazardCenter.position));

            // Turn power online first
            adapters[0].SubmitLocalTransaction(CoopEconomyActionType.ActivatePowerGrid, 0, BalanceCatalog.GeneratorActivationCostSp);
            float pwrDeadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < pwrDeadline && !hostEscrow.PowerGridOnline)
                yield return null;

            // P2 activates trap 0 -> Active (18s)
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.ActivateArenaTrap, targetId: 0, auxParam: 0);

            float activeDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < activeDeadline)
            {
                bool allActive = hostRig.Trap.State == ArenaTrapState.Active;
                for (int c = 0; c < 3 && allActive; c++)
                {
                    if (clientRigs[c].Trap.State != ArenaTrapState.Active ||
                        clientRigs[c].Trap.LastActivatorPlayerSlot != 2)
                    {
                        allActive = false;
                    }
                }
                if (allActive)
                    break;
                yield return null;
            }

            Assert.AreEqual(ArenaTrapState.Active, hostRig.Trap.State);
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(ArenaTrapState.Active, clientRigs[c].Trap.State);
                Assert.AreEqual(2, clientRigs[c].Trap.LastActivatorPlayerSlot);
                Assert.Greater(clientRigs[c].Trap.StateRemainingSeconds, 10f);
                Assert.IsTrue(clientRigs[c].Trap.IsPowerVisualOnline);
            }

            // Concurrent P3 trap activation while active -> TargetLocked rejection
            long p3TrapReceiptsBefore = adapters[2].ReceiptsReceivedCount;
            long rejBefore = hostEscrow.TotalRejectedTransactions;
            int p3SpBefore = hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints;
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.ActivateArenaTrap, targetId: 0, auxParam: 0);
            float rejWait = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < rejWait &&
                   (adapters[2].ReceiptsReceivedCount == p3TrapReceiptsBefore || hostEscrow.TotalRejectedTransactions == rejBefore))
            {
                yield return null;
            }
            Assert.Greater(adapters[2].ReceiptsReceivedCount, p3TrapReceiptsBefore);
            Assert.AreEqual(TransactionStatus.TargetLocked, adapters[2].LastReceipt.Status);
            Assert.Greater(hostEscrow.TotalRejectedTransactions, rejBefore);
            Assert.AreEqual(p3SpBefore, hostEscrow.GetPlayer(new MatchPlayerId(3)).SignalPoints);

            // Transition host trap into Cooldown (45s) and verify clients sync
            hostRig.Trap.ApplyAuthoritativeState(ArenaTrapState.Cooldown, BalanceCatalog.ArenaTrapCooldownSeconds, powerOnline: true, isInitialSync: false, audio: null, activatorSlot: 2);
            states[0].PublishAuthoritativeState(force: true);

            float cdDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < cdDeadline)
            {
                bool allCooldown = true;
                for (int c = 0; c < 3; c++)
                {
                    if (clientRigs[c].Trap.State != ArenaTrapState.Cooldown)
                    {
                        allCooldown = false;
                        break;
                    }
                }
                if (allCooldown)
                    break;
                yield return null;
            }

            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(ArenaTrapState.Cooldown, clientRigs[c].Trap.State);
                Assert.Greater(clientRigs[c].Trap.StateRemainingSeconds, 35f);
            }

            // Power Surge clears cooldown -> back to Idle
            hostRig.Trap.ClearCooldownForPowerSurge();
            states[0].PublishAuthoritativeState(force: true);

            float idleDeadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < idleDeadline)
            {
                bool allIdle = true;
                for (int c = 0; c < 3; c++)
                {
                    if (clientRigs[c].Trap.State != ArenaTrapState.Idle)
                    {
                        allIdle = false;
                        break;
                    }
                }
                if (allIdle)
                    break;
                yield return null;
            }

            for (int c = 0; c < 3; c++)
                Assert.AreEqual(ArenaTrapState.Idle, clientRigs[c].Trap.State);
            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
#else
            Assert.Fail("S027 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S027_WP06_Wave2LateJoiner_HydratesExactDoors_Power_Planks_Box_Perks_AndTrap_Live4PNgo()
        {
#if UNITY_EDITOR && LS_HAS_NGO
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
            {
                var pid = new MatchPlayerId(slot);
                hostEscrow.RegisterPlayer(pid, startingSp: 10000, isSoloMatch: false);
                hostEscrow.GrantSalvage(new CommandId(0, slot), pid, 300);
            }
            hostEscrow.RegisterBarricade(new SocketId("win_01"), 6);
            hostEscrow.RegisterBarricade(new SocketId("win_02"), 6);

            var hostBox = new CoopSupplyBoxService(catalog, hostEscrow, seed: 2027);
            hostBox.ConfigureAnchors(totalAnchorCount: 3, initialAnchorIndex: 0);
            StationRig hostRig = CreateStationRig("Host", catalog);

            var clientEscrows = new List<CoopEconomyEscrow> { new CoopEconomyEscrow(catalog), new CoopEconomyEscrow(catalog) };
            var clientBoxes = new List<CoopSupplyBoxService>
            {
                new CoopSupplyBoxService(catalog, clientEscrows[0], seed: 1),
                new CoopSupplyBoxService(catalog, clientEscrows[1], seed: 2)
            };
            var clientRigs = new List<StationRig> { CreateStationRig("P2", catalog), CreateStationRig("P3", catalog) };
            var adapters = new List<CoopEconomyNetworkAdapter>(4);
            var states = new List<CoopStationNetworkState>(4);
            var clients = new List<CoopNetworkBootstrap>(3);

            // Start Host (P1) + 2 clients (P2, P3) under Bucket C simulation profile (130 ms RTT, 12 ms jitter, 2% loss)
            ushort port = FindFreeUdpPort(7996);
            CoopNetworkSimulationProfile sim = CoopNetworkSimulationProfile.BucketCStandard.WithSeed(7777);
            yield return StartNgoSession(port, 2, sim, catalog, hostEscrow, hostBox, hostRig, useCustomStationExecutor: true,
                clientEscrows, clientBoxes, clientRigs, adapters, states, clients);

            // Mutate all 8 station domains into Wave 2 mid-match state before late-joiner P4 connects:
            // 1) Unlock north_yard (leave east_armory locked)
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.UnlockZoneDoor, hostRig.NorthDoor.StableTargetId, 1000);
            // 2) Activate Power Grid
            adapters[0].SubmitLocalTransaction(CoopEconomyActionType.ActivatePowerGrid, 0, BalanceCatalog.GeneratorActivationCostSp);
            yield return new WaitForSeconds(0.20f);

            // 3) Barricade planks: win_01 = 2, win_02 = 5
            for (int i = 0; i < 4; i++)
                hostEscrow.DamageBarricade(new SocketId("win_01"));
            hostEscrow.DamageBarricade(new SocketId("win_02"));
            hostRig.Win01.SyncPlanks(2);
            hostRig.Win02.SyncPlanks(5);

            // 4) Perks + WallBuy + Overclock + AmmoMod
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.VanguardRig);
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.QuickHands);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)PerkType.HollowPoint);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.BuyWallWeapon, CoopWeaponIndexMap.ToByte(new WeaponId("wpn_ar556_carbine")));
            yield return new WaitForSeconds(0.20f);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.PurchaseOverclock, (int)OverclockTier.Tier1, 0);
            adapters[2].SubmitLocalTransaction(CoopEconomyActionType.PurchaseAmmoMod, (int)AmmoModType.CryoSlow, 0);

            // 5) Supply Box rolled by P2 -> advance to Claimable (locked to P2)
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.RollSupplyBox, targetId: 1, auxParam: 2);
            // 6) Activate Arena Trap 0
            adapters[1].SubmitLocalTransaction(CoopEconomyActionType.ActivateArenaTrap, targetId: 0, auxParam: 0);

            float wave2SetupDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < wave2SetupDeadline)
            {
                if (hostRig.NorthDoor.IsUnlocked &&
                    hostEscrow.PowerGridOnline &&
                    hostBox.State == SupplyBoxState.Rolling &&
                    hostRig.Trap.State == ArenaTrapState.Active &&
                    hostRig.Loadouts[3].ActiveSlot != null &&
                    hostRig.Loadouts[3].ActiveSlot.OverclockTier == OverclockTier.Tier1 &&
                    hostRig.Loadouts[3].ActiveSlot.AmmoMod == AmmoModType.CryoSlow)
                {
                    break;
                }
                yield return null;
            }

            int[] unlockedAnchors = { 0, 1 };
            hostBox.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.05f, unlockedAnchors, out _);
            states[0].PublishAuthoritativeState(force: true);
            yield return null;

            // Connect Wave 2 Late-Joiner Client P4!
            GameObject prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>(BootstrapPrefabPath);
            var baseBoot = prefabAsset.GetComponent<CoopNetworkBootstrap>();
            GameObject resolvedPlayerPrefab = ResolveOrBuildPlayerPrefab(baseBoot.PlayerPrefab, out bool usedClone);

            CoopNetworkBootstrap lateClient = SpawnBootstrapInstance("S027_LateJoiner_P4", registerSingleton: false, resolvedPlayerPrefab, omitPrefabsList: usedClone);
            lateClient.ConfigureNetworkSimulation(sim.WithSeed(7999));
            Assert.IsTrue(lateClient.StartCoopClient("127.0.0.1", port), "Wave 2 late-joiner P4 failed to start.");
            clients.Add(lateClient);

            float joinDeadline = Time.realtimeSinceStartup + 10f;
            while (Time.realtimeSinceStartup < joinDeadline)
            {
                if (lateClient.SessionState == CoopNetworkSessionState.ClientConnected &&
                    lateClient.NetworkManager.LocalClient != null &&
                    lateClient.NetworkManager.LocalClient.PlayerObject != null &&
                    _bootstraps[0].ConnectedClientCount == 4)
                {
                    break;
                }
                yield return null;
            }

            Assert.AreEqual(4, _bootstraps[0].ConnectedClientCount, "Late-joiner P4 must connect cleanly.");
            var lateEscrow = new CoopEconomyEscrow(catalog);
            var lateBox = new CoopSupplyBoxService(catalog, lateEscrow, seed: 4);
            StationRig lateRig = CreateStationRig("LateJoiner_P4", catalog);

            CoopEconomyNetworkAdapter lateAdapter = lateClient.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopEconomyNetworkAdapter>();
            CoopStationNetworkState lateState = lateClient.NetworkManager.LocalClient.PlayerObject.GetComponent<CoopStationNetworkState>();
            Assert.IsNotNull(lateAdapter);
            Assert.IsNotNull(lateState);

            lateAdapter.Bind(lateClient.ActiveTransport, lateEscrow, null, lateBox);
            lateState.BindStandalone(
                lateEscrow,
                lateBox,
                isHost: false,
                clientSlotResolver: null,
                loadoutResolver: slot => (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers) ? lateRig.Loadouts[slot] : null,
                doors: lateRig.Doors,
                barricades: lateRig.Barricades,
                supplyBoxVisual: lateRig.SupplyBoxVisual,
                traps: lateRig.Traps,
                powerGenerator: lateRig.Generator,
                perkMachines: lateRig.PerkMachines,
                overclockBench: lateRig.OverclockBench);

            float hydrateDeadline = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < hydrateDeadline)
            {
                if (lateState.HasHydratedClientState &&
                    lateEscrow.PowerGridOnline &&
                    lateRig.NorthDoor.IsUnlocked &&
                    lateRig.Win01.CurrentVisualPlankCount == 2 &&
                    lateBox.State == SupplyBoxState.Claimable &&
                    lateRig.Trap.State == ArenaTrapState.Active &&
                    lateRig.Loadouts[3].ActiveSlot != null &&
                    lateRig.Loadouts[3].ActiveSlot.OverclockTier == OverclockTier.Tier1)
                {
                    break;
                }
                yield return null;
            }

            // Assert exact hydrated Wave 2 state on P4
            Assert.IsTrue(lateState.HasHydratedClientState);
            Assert.GreaterOrEqual(lateState.LateJoinHydrationsCount, 1);

            Assert.IsTrue(lateRig.NorthDoor.IsUnlocked, "Late-joiner P4 must hydrate unlocked North Yard door.");
            Assert.IsFalse(lateRig.NorthDoor.IsNavMeshCarvingActive, "Late-joiner P4 must disable NavMesh carving on unlocked door.");
            Assert.IsFalse(lateRig.EastDoor.IsUnlocked, "Late-joiner P4 must keep locked East Armory door closed.");
            Assert.IsTrue(lateRig.EastDoor.IsNavMeshCarvingActive, "Late-joiner P4 must enable NavMesh carving on locked door.");

            Assert.IsTrue(lateEscrow.PowerGridOnline);
            Assert.IsTrue(lateRig.Generator.IsPowerVisualOnline);
            Assert.IsTrue(lateRig.OverclockBench.IsPowerVisualOnline);
            for (int p = 0; p < 6; p++)
                Assert.IsTrue(lateRig.PerkMachines[p].IsPowerVisualOnline);

            Assert.AreEqual(2, lateRig.Win01.CurrentVisualPlankCount);
            Assert.AreEqual(5, lateRig.Win02.CurrentVisualPlankCount);
            Assert.AreEqual(0, lateRig.Win01.SynchronizedRepairAudioCount,
                "Late-joiner initial plank hydration must be completely silent (0 repair audio cues).");
            Assert.AreEqual(0, lateRig.Win02.SynchronizedRepairAudioCount);
            Assert.AreEqual(0, lateState.SynchronizedRepairAudioPlayedCount);

            Assert.AreEqual(SupplyBoxState.Claimable, lateBox.State);
            Assert.IsTrue(lateBox.HasLockedRoller);
            Assert.AreEqual(2, lateBox.LockedRollerId.Slot);

            Assert.AreEqual(ArenaTrapState.Active, lateRig.Trap.State);
            Assert.Greater(lateRig.Trap.StateRemainingSeconds, 5f);
            Assert.IsTrue(lateRig.Trap.IsPowerVisualOnline);

            Assert.IsTrue(lateEscrow.GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.VanguardRig));
            Assert.IsTrue(lateEscrow.GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.QuickHands));
            Assert.IsTrue(lateEscrow.GetPlayer(new MatchPlayerId(3)).HasPerk(PerkType.HollowPoint));
            Assert.IsNotNull(lateRig.Loadouts[3].ActiveSlot);
            Assert.AreEqual(OverclockTier.Tier1, lateRig.Loadouts[3].ActiveSlot.OverclockTier);
            Assert.AreEqual(AmmoModType.CryoSlow, lateRig.Loadouts[3].ActiveSlot.AmmoMod);

            Assert.IsTrue(hostEscrow.ValidateZeroNegativeBalances());
            Assert.IsTrue(lateEscrow.ValidateZeroNegativeBalances());

            BandwidthTelemetryReport hostTelemetry = _bootstraps[0].ActiveTransport.GetTelemetry();
            Assert.LessOrEqual(hostTelemetry.KilobytesPerSecond, 80.0,
                $"S027 station replication + RPCs must stay under 80 KB/s ceiling (observed {hostTelemetry.KilobytesPerSecond:F2} KB/s).");

            WriteBucketCEvidenceJson(hostEscrow, lateState, hostTelemetry);
#else
            Assert.Fail("S027 requires UNITY_EDITOR and LS_HAS_NGO.");
            yield break;
#endif
        }

        [UnityTest]
        public IEnumerator S027_SoloLoopbackParity_All8StationsOperateWithZeroSockets()
        {
            var matchGo = new GameObject("S027_SoloMatchController");
            _extraObjects.Add(matchGo);

            var playerGo = new GameObject("S027_SoloPlayer");
            _extraObjects.Add(playerGo);
            playerGo.AddComponent<CharacterController>();
            var player = playerGo.AddComponent<CoopPlayerController>();

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            StationRig rig = CreateStationRig("Solo", catalog);

            var match = matchGo.AddComponent<CoopZombieMatchController>();
            match.ConfigureSceneReferences(null, Array.Empty<Light>(), null, player);
            yield return null;

            // Zero NGO sockets opened; LocalLoopback mode active
            Assert.IsNotNull(match.Transport);
            Assert.AreEqual(TransportMode.LocalLoopback, match.Transport.Mode);
            Assert.IsFalse(match.IsRemoteCoopClient);
            Assert.IsNotNull(match.StationNetworkState);

            // Grant sufficient SP & Salvage for all 8 station interactions
            match.Escrow.AwardPowerUpReward(match.CommandIdGenerator.NextForSlot(0), match.LocalPlayerId, 15000, doubleSignalActive: false);
            match.Escrow.GrantSalvage(match.CommandIdGenerator.NextForSlot(0), match.LocalPlayerId, 300);

            // 1. ZoneDoor
            Assert.IsTrue(rig.NorthDoor.TryInteract(match, player));
            Assert.IsTrue(rig.NorthDoor.IsUnlocked);
            Assert.IsFalse(rig.NorthDoor.IsNavMeshCarvingActive);

            // 2. Barricade
            match.DamageBarricade(rig.Win01.SocketId);
            Assert.AreEqual(5, match.GetBarricadePlanks(rig.Win01.SocketId));
            Assert.IsTrue(rig.Win01.TryInteract(match, player));
            Assert.AreEqual(6, match.GetBarricadePlanks(rig.Win01.SocketId));

            // 3. PowerGenerator
            Assert.IsTrue(rig.Generator.TryInteract(match, player));
            Assert.IsTrue(match.PowerGridOnline);
            Assert.IsTrue(rig.Generator.IsPowerVisualOnline);

            // 4. PerkMachine
            Assert.IsTrue(rig.PerkMachines[0].TryInteract(match, player));
            Assert.IsTrue(match.HasPerk(PerkType.VanguardRig));

            // 5. WallBuy
            Assert.IsTrue(rig.WallBuy.TryInteract(match, player));
            Assert.IsTrue(player.Loadout.OwnsWeapon(rig.WallBuy.WeaponId));

            // 6. OverclockBench (Tier1 + AmmoMod)
            Assert.IsTrue(match.TryOverclockWeapon(player));
            Assert.AreEqual(OverclockTier.Tier1, player.Loadout.ActiveSlot.OverclockTier);
            Assert.IsTrue(match.TryPurchaseAmmoMod(player, AmmoModType.Incendiary));
            Assert.AreEqual(AmmoModType.Incendiary, player.Loadout.ActiveSlot.AmmoMod);

            // 7. SupplyBox (Begin roll + Tick to Claimable + Claim)
            Assert.IsTrue(rig.SupplyBoxVisual.TryInteract(match, player));
            Assert.AreEqual(SupplyBoxState.Rolling, match.SupplyBox.State);
            int[] oneAnchor = { 0 };
            match.SupplyBox.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.05f, oneAnchor, out _);
            Assert.AreEqual(SupplyBoxState.Claimable, match.SupplyBox.State);
            Assert.IsTrue(rig.SupplyBoxVisual.TryInteract(match, player));
            Assert.AreEqual(SupplyBoxState.Idle, match.SupplyBox.State);

            // 8. ArenaTrap
            Assert.IsTrue(rig.Trap.TryInteract(match, player));
            Assert.AreEqual(ArenaTrapState.Active, rig.Trap.State);
            Assert.AreEqual(0, rig.Trap.EvaluatePlayerFriendlyFireDamage(Vector3.zero));

            Assert.IsTrue(match.Escrow.ValidateZeroNegativeBalances());
        }

        private static void WriteBucketCEvidenceJson(
            CoopEconomyEscrow hostEscrow,
            CoopStationNetworkState lateState,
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
                    "{{\n  \"sprint\": \"S027\",\n  \"timestampUtc\": \"{0}\",\n  \"playersConnected\": 4,\n  \"simRttMs\": 130.0,\n  \"simJitterMs\": 12.0,\n  \"simPacketLossRate\": 0.02,\n  \"lateJoinHydrationsCount\": {1},\n  \"stationStateUpdatesApplied\": {2},\n  \"lateJoinRepairAudioCount\": {3},\n  \"hostCommittedTransactions\": {4},\n  \"hostRejectedTransactions\": {5},\n  \"zeroNegativeBalances\": {6},\n  \"hostWireKilobytesPerSecond\": {7:F4},\n  \"bandwidthBudgetCeilingKBps\": 80.0\n}}\n",
                    DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    lateState != null ? lateState.LateJoinHydrationsCount : 0,
                    lateState != null ? lateState.StationStateUpdatesApplied : 0,
                    lateState != null ? lateState.SynchronizedRepairAudioPlayedCount : 0,
                    hostEscrow.TotalCommittedTransactions,
                    hostEscrow.TotalRejectedTransactions,
                    hostEscrow.ValidateZeroNegativeBalances() ? "true" : "false",
                    telemetry.KilobytesPerSecond);

                File.WriteAllText(fullPath, json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[S027] Could not write Bucket C telemetry JSON: {ex.Message}");
            }
        }
    }
}
