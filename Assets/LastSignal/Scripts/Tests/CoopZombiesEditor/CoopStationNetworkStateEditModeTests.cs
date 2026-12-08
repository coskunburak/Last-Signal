using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using Unity.Collections;
using UnityEngine;
using UnityEngine.AI;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopStationNetworkStateEditModeTests
    {
        [Test]
        public void S027_CoopStationNetworkState_MatchesAuthoritativeContract_PowerOnlineAndUnlockedZonesMask()
        {
#if LS_HAS_NGO
            Type stateType = typeof(CoopStationNetworkState);
            Assert.IsTrue(typeof(NetworkBehaviour).IsAssignableFrom(stateType),
                "CoopStationNetworkState must inherit NetworkBehaviour.");

            var expectedVars = new Dictionary<string, Type>
            {
                { nameof(CoopStationNetworkState.PowerOnline), typeof(NetworkVariable<bool>) },
                { nameof(CoopStationNetworkState.UnlockedZonesMask), typeof(NetworkVariable<uint>) },
                { nameof(CoopStationNetworkState.BarricadeState), typeof(NetworkVariable<CoopBarricadeNetState>) },
                { nameof(CoopStationNetworkState.SupplyBoxState), typeof(NetworkVariable<CoopSupplyBoxNetState>) },
                { nameof(CoopStationNetworkState.ArenaTrapsState), typeof(NetworkVariable<CoopArenaTrapsNetState>) },
                { nameof(CoopStationNetworkState.PlayerUpgradesState), typeof(NetworkVariable<CoopPlayerStationUpgradesNetState>) }
            };

            var go = new GameObject("S027_StationNetStateContractProbe");
            try
            {
                var comp = go.AddComponent<CoopStationNetworkState>();
                foreach (var kvp in expectedVars)
                {
                    FieldInfo field = stateType.GetField(kvp.Key, BindingFlags.Public | BindingFlags.Instance);
                    Assert.IsNotNull(field, $"CoopStationNetworkState must declare public NetworkVariable '{kvp.Key}'.");
                    Assert.AreEqual(kvp.Value, field.FieldType, $"Unexpected field type for '{kvp.Key}'.");
                    Assert.IsTrue(field.IsInitOnly, $"NetworkVariable '{kvp.Key}' should be readonly.");

                    var netVarBase = field.GetValue(comp) as NetworkVariableBase;
                    Assert.IsNotNull(netVarBase, $"NetworkVariable '{kvp.Key}' must be initialized inline.");
                    Assert.AreEqual(NetworkVariableReadPermission.Everyone, netVarBase.ReadPerm,
                        $"'{kvp.Key}' must allow Everyone read permission.");
                    Assert.AreEqual(NetworkVariableWritePermission.Server, netVarBase.WritePerm,
                        $"'{kvp.Key}' must enforce Server write permission.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
#else
            Assert.Fail("LS_HAS_NGO must be defined for S027 EditMode contract verification.");
#endif
        }

        [Test]
        public void S027_AllStationNetStateStructs_SerializeRoundTripViaNgoFastBuffers()
        {
#if LS_HAS_NGO
            // 1. CoopBarricadeNetState
            ulong packed = 0UL;
            packed = CoopBarricadeStateSnapshot.PackPlanks(packed, 0, 6);
            packed = CoopBarricadeStateSnapshot.PackPlanks(packed, 1, 2);
            packed = CoopBarricadeStateSnapshot.PackPlanks(packed, 2, 0);
            var origBarricade = new CoopBarricadeNetState
            {
                PackedPlankNibbles = packed,
                RegisteredMask = 0b0111,
                Revision = 14u
            };
            CoopBarricadeNetState decodedBarricade = RoundTripNetSerializable(origBarricade);
            Assert.AreEqual(origBarricade, decodedBarricade);
            CoopBarricadeStateSnapshot domainBar = decodedBarricade.ToDomain();
            Assert.AreEqual(6, domainBar.GetPlanks(0));
            Assert.AreEqual(2, domainBar.GetPlanks(1));
            Assert.AreEqual(0, domainBar.GetPlanks(2));

            // 2. CoopSupplyBoxNetState
            var domainBox = new CoopSupplyBoxReplicatedState(
                SupplyBoxState.Claimable,
                activeAnchorIndex: 2,
                lockedRollerSlot: 3,
                pendingWeaponIndex: 4,
                stateRemainingCentiseconds: 675,
                usesAtCurrentAnchor: 5,
                lastTransition: SupplyBoxTransitionEvent.BecameClaimable,
                revision: 22u);
            CoopSupplyBoxNetState origBox = CoopSupplyBoxNetState.FromDomain(in domainBox);
            CoopSupplyBoxNetState decodedBox = RoundTripNetSerializable(origBox);
            Assert.AreEqual(origBox, decodedBox);
            Assert.AreEqual(domainBox, decodedBox.ToDomain());

            // 3. CoopArenaTrapsNetState
            var origTraps = new CoopArenaTrapsNetState
            {
                Revision = 7u,
                TrapCount = 2
            };
            origTraps.SetEntry(0, new CoopArenaTrapNetEntry
            {
                TrapIndex = 0,
                Phase = (byte)ArenaTrapState.Active,
                RemainingCentiseconds = 1750,
                ActivatorSlot = 2,
                Flags = 0
            });
            origTraps.SetEntry(1, new CoopArenaTrapNetEntry
            {
                TrapIndex = 1,
                Phase = (byte)ArenaTrapState.Cooldown,
                RemainingCentiseconds = 4200,
                ActivatorSlot = 4,
                Flags = CoopArenaTrapReplicatedEntry.FlagPowerSurgeFree
            });
            CoopArenaTrapsNetState decodedTraps = RoundTripNetSerializable(origTraps);
            Assert.AreEqual(origTraps, decodedTraps);
            Assert.AreEqual(2, decodedTraps.TrapCount);
            Assert.AreEqual(1750, decodedTraps.GetEntry(0).RemainingCentiseconds);
            Assert.AreEqual(CoopArenaTrapReplicatedEntry.FlagPowerSurgeFree, decodedTraps.GetEntry(1).Flags);

            // 4. CoopPlayerStationUpgradesNetState
            var origUpgrades = new CoopPlayerStationUpgradesNetState { Revision = 19u };
            origUpgrades.SetSlot(1, new CoopPlayerStationUpgradeNetSlot
            {
                PlayerSlot = 1,
                ActiveSlotIndex = 0,
                Slot0WeaponIndex = 1,
                Slot0OverclockTier = (byte)OverclockTier.Tier2,
                Slot0AmmoMod = (byte)AmmoModType.ArcChain,
                Slot1WeaponIndex = CoopPlayerLoadoutUpgradeSnapshot.EmptyWeaponIndex,
                Slot1OverclockTier = 0,
                Slot1AmmoMod = 0,
                ActivePerksMask = 0x15,
                MaxPerkSlots = BalanceCatalog.DefaultMaxPerkSlots
            });
            origUpgrades.SetSlot(3, new CoopPlayerStationUpgradeNetSlot
            {
                PlayerSlot = 3,
                ActiveSlotIndex = 1,
                Slot0WeaponIndex = 0,
                Slot0OverclockTier = (byte)OverclockTier.Tier1,
                Slot0AmmoMod = (byte)AmmoModType.CryoSlow,
                Slot1WeaponIndex = 3,
                Slot1OverclockTier = (byte)OverclockTier.Tier3,
                Slot1AmmoMod = (byte)AmmoModType.Incendiary,
                ActivePerksMask = 0x3F,
                MaxPerkSlots = 6
            });
            CoopPlayerStationUpgradesNetState decodedUpgrades = RoundTripNetSerializable(origUpgrades);
            Assert.AreEqual(origUpgrades, decodedUpgrades);
            Assert.IsTrue(decodedUpgrades.TryGetSlot(1, out CoopPlayerLoadoutUpgradeSnapshot slot1Snap));
            Assert.IsFalse(decodedUpgrades.TryGetSlot(2, out _));
            Assert.IsTrue(decodedUpgrades.TryGetSlot(3, out CoopPlayerLoadoutUpgradeSnapshot slot3Snap));
            Assert.AreEqual((byte)OverclockTier.Tier2, slot1Snap.Slot0OverclockTier);
            Assert.AreEqual((byte)AmmoModType.Incendiary, slot3Snap.Slot1AmmoMod);
            Assert.AreEqual(0x3F, slot3Snap.ActivePerksMask);
#else
            Assert.Fail("LS_HAS_NGO must be defined.");
#endif
        }

        [Test]
        public void S027_ZoneDoor_DynamicNavMeshObstacleCarving_TogglesOnAuthoritativeState()
        {
            var doorGo = new GameObject("S027_ZoneDoor");
            var barrierGo = new GameObject("DoorBarrier");
            barrierGo.transform.SetParent(doorGo.transform, false);
            barrierGo.AddComponent<BoxCollider>();
            NavMeshObstacle obstacle = barrierGo.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            CoopZoneDoor door = doorGo.AddComponent<CoopZoneDoor>();

            try
            {
                door.Configure("north_yard", "North Signal Yard", 1000, barrierGo);
                door.ResetLockState();

                Assert.IsFalse(door.IsUnlocked);
                Assert.IsTrue(barrierGo.activeSelf);
                Assert.IsTrue(door.IsNavMeshCarvingActive,
                    "Locked CoopZoneDoor must enable dynamic NavMeshObstacle carving.");
                Assert.IsTrue(door.NavMeshObstacle.enabled);
                Assert.IsTrue(door.NavMeshObstacle.carving);

                door.ApplyAuthoritativeState(true);
                Assert.IsTrue(door.IsUnlocked);
                Assert.IsFalse(barrierGo.activeSelf);
                Assert.IsFalse(door.IsNavMeshCarvingActive,
                    "Unlocked CoopZoneDoor must disable dynamic NavMeshObstacle carving.");
                Assert.IsFalse(door.NavMeshObstacle.enabled);
                Assert.IsFalse(door.NavMeshObstacle.carving);

                door.ApplyAuthoritativeState(false);
                Assert.IsFalse(door.IsUnlocked);
                Assert.IsTrue(barrierGo.activeSelf);
                Assert.IsTrue(door.IsNavMeshCarvingActive);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(doorGo);
            }
        }

        [Test]
        public void S027_BarricadeWindow_SilentLateJoinHydration_Vs_LiveRepairAudio()
        {
            var barGo = new GameObject("S027_BarricadeWindow");
            var planks = new GameObject[BalanceCatalog.MaxBarricadePlanks];
            for (int i = 0; i < planks.Length; i++)
            {
                planks[i] = new GameObject($"Plank_{i}");
                planks[i].transform.SetParent(barGo.transform, false);
            }

            try
            {
                CoopBarricadeWindow win = barGo.AddComponent<CoopBarricadeWindow>();
                win.Configure("win_01", "courtyard", null, null, planks);

                // Silent late-join hydration to 3 planks -> 0 repair audio cues
                win.ApplyAuthoritativePlankCount(3, isInitialSync: true, audio: null, playRepairAudio: true);
                Assert.AreEqual(3, win.CurrentVisualPlankCount);
                Assert.AreEqual(0, win.SynchronizedRepairAudioCount,
                    "Initial late-join hydration must never trigger live repair audio.");
                for (int i = 0; i < planks.Length; i++)
                    Assert.AreEqual(i < 3, planks[i].activeSelf);

                // Live plank repair (3 -> 4) -> increments synchronized repair audio count
                win.ApplyAuthoritativePlankCount(4, isInitialSync: false, audio: null, playRepairAudio: true);
                Assert.AreEqual(4, win.CurrentVisualPlankCount);
                Assert.AreEqual(1, win.SynchronizedRepairAudioCount,
                    "Live plank increment must trigger synchronized repair audio.");

                // Live plank tear (4 -> 2) -> does not trigger repair audio
                win.ApplyAuthoritativePlankCount(2, isInitialSync: false, audio: null, playRepairAudio: true);
                Assert.AreEqual(2, win.CurrentVisualPlankCount);
                Assert.AreEqual(1, win.SynchronizedRepairAudioCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(barGo);
            }
        }

        [Test]
        public void S027_ArenaTrap_FriendlyFireSafeEvaluation_And_PowerVisualStates()
        {
            var trapGo = new GameObject("S027_ArenaTrap");
            var lightGo = new GameObject("TrapLight");
            lightGo.transform.SetParent(trapGo.transform, false);
            Light trapLight = lightGo.AddComponent<Light>();

            try
            {
                CoopArenaTrapInteractable trap = trapGo.AddComponent<CoopArenaTrapInteractable>();
                trap.Configure("Electric Fence", new Vector3(2.5f, 1.5f, 1.2f), trapGo.transform, null, trapLight);

                // D-005: 0 friendly-fire damage to players, lethal to standard zombies
                Assert.AreEqual(0, trap.EvaluatePlayerFriendlyFireDamage(Vector3.zero),
                    "Arena Trap must deal 0 friendly-fire damage to players.");
                Assert.AreEqual(0, CoopArenaTrapDamageRules.EvaluateHazardDamage(
                    targetIsPlayer: true,
                    ZombieArchetype.Shambler,
                    zombieCurrentHealth: 100f,
                    bossOnCooldown: false,
                    out _,
                    out _));
                Assert.Greater(CoopArenaTrapDamageRules.EvaluateHazardDamage(
                    targetIsPlayer: false,
                    ZombieArchetype.Shambler,
                    zombieCurrentHealth: 120f,
                    bossOnCooldown: false,
                    out _,
                    out _), 0);

                trap.ApplyAuthoritativeState(ArenaTrapState.Idle, 0f, powerOnline: false, isInitialSync: true);
                Assert.IsFalse(trap.IsPowerVisualOnline);
                Assert.IsFalse(trapLight.enabled);

                trap.ApplyAuthoritativeState(ArenaTrapState.Active, 18f, powerOnline: true, isInitialSync: false, audio: null, activatorSlot: 2);
                Assert.IsTrue(trap.IsPowerVisualOnline);
                Assert.AreEqual(ArenaTrapState.Active, trap.State);
                Assert.AreEqual(18f, trap.StateRemainingSeconds, 0.01f);
                Assert.AreEqual(2, trap.LastActivatorPlayerSlot);
                Assert.IsTrue(trapLight.enabled);

                trap.ApplyAuthoritativeState(ArenaTrapState.Cooldown, 45f, powerOnline: true, isInitialSync: false, audio: null, activatorSlot: 2);
                Assert.IsTrue(trap.IsPowerVisualOnline);
                Assert.AreEqual(ArenaTrapState.Cooldown, trap.State);
                Assert.AreEqual(45f, trap.StateRemainingSeconds, 0.01f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(trapGo);
            }
        }

        [Test]
        public void S027_StationCatalog_ClassifiesAll8ArenaStationTypes()
        {
            var objects = new List<GameObject>(8);
            var seenKinds = new HashSet<CoopArenaStationKind>();

            try
            {
                CoopInteractable[] stations =
                {
                    CreateStation<CoopZoneDoor>("ZoneDoor", objects),
                    CreateStation<CoopWallBuy>("WallBuy", objects),
                    CreateStation<CoopSupplyBoxInteractable>("SupplyBox", objects),
                    CreateStation<CoopBarricadeWindow>("Barricade", objects),
                    CreateStation<CoopPowerGenerator>("PowerGenerator", objects),
                    CreateStation<CoopPerkMachine>("PerkMachine", objects),
                    CreateStation<CoopOverclockBench>("OverclockBench", objects),
                    CreateStation<CoopArenaTrapInteractable>("ArenaTrap", objects)
                };

                for (int i = 0; i < stations.Length; i++)
                {
                    Assert.IsTrue(CoopArenaStationCatalog.Classify(stations[i], out CoopArenaStationKind kind),
                        $"Station {stations[i].GetType().Name} must be classified by CoopArenaStationCatalog.");
                    Assert.IsTrue(seenKinds.Add(kind), $"Duplicate CoopArenaStationKind '{kind}' classified.");
                }

                Assert.AreEqual(CoopArenaStationCatalog.StationTypeCount, seenKinds.Count);
            }
            finally
            {
                for (int i = 0; i < objects.Count; i++)
                {
                    if (objects[i] != null)
                        UnityEngine.Object.DestroyImmediate(objects[i]);
                }
            }
        }

        private static T CreateStation<T>(string name, List<GameObject> tracker) where T : CoopInteractable
        {
            var go = new GameObject($"S027_{name}");
            tracker.Add(go);
            return go.AddComponent<T>();
        }

#if LS_HAS_NGO
        private static T RoundTripNetSerializable<T>(T value) where T : INetworkSerializable, new()
        {
            byte[] bytes;
            using (var writer = new FastBufferWriter(512, Allocator.Temp))
            {
                writer.WriteNetworkSerializable(in value);
                bytes = writer.ToArray();
            }

            using (var reader = new FastBufferReader(bytes, Allocator.Temp))
            {
                reader.ReadNetworkSerializable(out T decoded);
                return decoded;
            }
        }
#endif
    }
}
