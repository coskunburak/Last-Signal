using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S039 Map 1 (Ash Creek Relay Station) 140x140m 6-Zone Graybox Builder, NavMesh Baker,
    /// CoopPolygonThemeCatalog 1u=1m Swap Anchor Binder, and Automated Topology Auditor (REQ-MAP-001, D-001).
    /// </summary>
    public static class CoopMapTopologyAuditEditorTool
    {
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string CoopAudioCatalogPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        private const string ArenaMaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string StationsPrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/Stations";
        private const string InputActionsPath = "Assets/LastSignal/Settings/Input/InputSystem_Actions.inputactions";

        public sealed class TopologyAuditReport
        {
            public bool Passed;
            public string MapId;
            public int ZoneCount;
            public int ReachableZoneCount;
            public int DeadEndZoneCount;
            public int SingleBridgeCount;
            public int WindowCount;
            public int SpawnPointCount;
            public int ZoneDoorCount;
            public int ShortcutCount;
            public int ElectricTrapCount;
            public int PowerGeneratorCount;
            public int PerkPedestalCount;
            public int DistinctPerkTypeCount;
            public int OverclockStationCount;
            public int SupplyBoxAnchorCount;
            public int RelayNodeCount;
            public int ExfilRadioCount;
            public int NavMeshLoopChecksPassed;
            public int NavMeshLoopChecksTotal;
            public int SwapAnchorCount;
            public int NonUrpMaterialCount;
            public int MissingScriptCount;
            public float MinCorridorWidthMeters;
            public float CourtyardKitingRingDiameterMeters;
            public readonly List<string> Failures = new List<string>();
        }

        [MenuItem("Last Signal/Audit/Validate Arena Topology")]
        public static void AuditActiveScene()
        {
            TopologyAuditReport report = AuditActiveSceneAndReturnReport();
            string summary = FormatReport(report);
            if (report.Passed)
                Debug.Log(summary);
            else
                Debug.LogError(summary);
        }

        [MenuItem("Last Signal/Audit/Build & Bake Ash Creek 6-Zone Graybox (S039)")]
        public static void BuildAndBakeAshCreek6ZoneGraybox()
        {
            BuildAndBakeInternal();
            AuditActiveScene();
        }

        public static void BuildAndAuditAshCreekBatchmode()
        {
            BuildAndBakeInternal();
            TopologyAuditReport report = AuditActiveSceneAndReturnReport();
            string summary = FormatReport(report);
            if (!report.Passed)
            {
                Debug.LogError(summary);
                throw new InvalidOperationException("[S039][TopologyAudit] Ash Creek batchmode build/audit FAILED:\n" + summary);
            }

            Debug.Log(summary);
        }

        private static void BuildAndBakeInternal()
        {
            EnsureFolder("Assets/LastSignal/Scenes/Arena");
            EnsureFolder("Assets/LastSignal/Config");
            EnsureFolder(ArenaMaterialsDir);
            EnsureFolder(StationsPrefabsDir);

            CoopAudioCatalogAsset coopAudioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(CoopAudioCatalogPath);
            if (coopAudioCatalog == null)
            {
                CoopS011AudioAuthoringMenu.BuildPriorityAudioCatalog();
                coopAudioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(CoopAudioCatalogPath);
            }

            CoopPolygonThemeCatalog catalog = GetOrCreateThemeCatalog();
            if (catalog.BloodDecalMaterial == null || catalog.TracerMaterial == null)
            {
                CoopS012VfxAuthoringMenu.BuildAndRegisterVfxAssets();
                catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath) ?? GetOrCreateThemeCatalog();
            }

            if (catalog.ShamblerPrefab == null || catalog.RunnerPrefab == null || catalog.HowlerPrefab == null
                || catalog.ArmoredRiotPrefab == null || catalog.StalkerPrefab == null || catalog.SignalHuskPrefab == null)
            {
                CoopS013ZombieAuthoringMenu.BuildZombiePrefabsAndRegisterCatalog();
                catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath) ?? GetOrCreateThemeCatalog();
            }

            if (catalog.NoiseDecoyPrefab == null)
            {
                CoopS016FairHordeAuthoringMenu.BuildNoiseDecoyAssetsAndBindCatalog();
                catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath) ?? GetOrCreateThemeCatalog();
            }

            if (catalog.FragGrenadePrefab == null || catalog.MolotovPrefab == null || catalog.ArmorPlatePickupPrefab == null)
            {
                CoopS017StationsAuthoringMenu.BuildEquipmentPrefabsAndBindCatalog();
                catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath) ?? GetOrCreateThemeCatalog();
            }

            if (catalog.PowerUpMaxAmmoPrefab == null || catalog.PowerUpDoubleSignalPrefab == null
                || catalog.PowerUpInstaDismemberPrefab == null || catalog.PowerUpCarpenterPrefab == null
                || catalog.PowerUpPowerSurgePrefab == null)
            {
                CoopS018SupplyBoxAndPowerUpsAuthoringMenu.BuildPowerUpPrefabsAndBindCatalog();
                catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath) ?? GetOrCreateThemeCatalog();
            }

            if (catalog.NetworkBootstrapPrefab == null || catalog.NetworkPlayerPrefab == null)
            {
                CoopS019NetcodeBootstrapAuthoringMenu.BuildNetworkBootstrapAndPrefabs();
                catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath) ?? GetOrCreateThemeCatalog();
            }

            if (coopAudioCatalog != null &&
                (coopAudioCatalog.SupplyBoxRollClips == null || coopAudioCatalog.SupplyBoxRollClips.Length == 0
                || coopAudioCatalog.PowerUpMaxAmmoClips == null || coopAudioCatalog.PowerUpMaxAmmoClips.Length == 0
                || coopAudioCatalog.ElectricTrapClips == null || coopAudioCatalog.ElectricTrapClips.Length == 0))
            {
                CoopS018SupplyBoxAndPowerUpsAuthoringMenu.BindS018AudioClips(coopAudioCatalog);
                EditorUtility.SetDirty(coopAudioCatalog);
                AssetDatabase.SaveAssets();
            }

            // Build & bind S039 1u=1m graybox station/barricade swap prefabs into CoopPolygonThemeCatalog (WP-06)
            BuildAndBindStationSwapPrefabs(catalog);

            int relayIgnore = 0;
            catalog = CoopS031RelayAuthoringMenu.BuildRelayAssetsAndBindCatalog(ref relayIgnore) ?? catalog;
            int exfilIgnore = 0;
            catalog = CoopS032ExfilAuthoringMenu.BuildExfilAssetsAndBindCatalog(ref exfilIgnore) ?? catalog;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            coopAudioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(CoopAudioCatalogPath);
            catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath) ?? GetOrCreateThemeCatalog();
            if (coopAudioCatalog == null)
                throw new InvalidOperationException($"[S039] Failed to load CoopAudioCatalogAsset at {CoopAudioCatalogPath} after NewScene.");
            if (catalog == null)
                throw new InvalidOperationException($"[S039] Failed to load CoopPolygonThemeCatalog at {ThemeCatalogPath} after NewScene.");

            Material groundMat = GetOrCreateLitMaterial("LP_Asphalt", catalog.GroundColor, 0.14f);
            Material floorConcreteMat = GetOrCreateLitMaterial("LP_Concrete", catalog.ConcreteColor, 0.18f);
            Material bunkerConcreteMat = GetOrCreateLitMaterial("LP_BunkerConcrete", new Color(0.19f, 0.22f, 0.25f), 0.20f);
            Material wallDarkMat = GetOrCreateLitMaterial("LP_WallDark", catalog.StructureDarkColor, 0.12f);
            Material plankMat = GetOrCreateLitMaterial("LP_PlankWood", catalog.WoodPlankColor, 0.10f);
            Material metalMat = GetOrCreateLitMaterial("LP_Metal", catalog.MetalAccentColor, 0.42f);
            Material amberMat = GetOrCreateLitMaterial("LP_DoorAmber", catalog.EmergencyAmberColor, 0.25f, catalog.EmergencyAmberColor * 0.45f);
            Material shortcutMat = GetOrCreateLitMaterial("LP_ShortcutDoor", new Color(0.20f, 0.62f, 0.78f), 0.28f, new Color(0.20f, 0.62f, 0.78f) * 0.35f);
            Material powerCyanMat = GetOrCreateLitMaterial("LP_PowerCyan", catalog.PowerActiveCyanColor, 0.35f, catalog.PowerActiveCyanColor * 1.4f);
            Material boxMat = GetOrCreateLitMaterial("LP_SupplyBox", new Color(0.24f, 0.32f, 0.20f), 0.22f, new Color(0.55f, 0.42f, 0.12f) * 0.35f);
            Material boxTrimMat = GetOrCreateLitMaterial("LP_SupplyBoxTrim", catalog.EmergencyAmberColor, 0.40f, catalog.EmergencyAmberColor * 0.55f);
            Material boxBeamMat = GetOrCreateLitMaterial("LP_SupplyBoxBeam", catalog.EmergencyAmberColor, 0.20f, catalog.EmergencyAmberColor * 1.45f);
            Material boxPadInactiveMat = GetOrCreateLitMaterial("LP_SupplyBoxPadInactive", new Color(0.22f, 0.25f, 0.28f), 0.15f);
            Material overclockMat = GetOrCreateLitMaterial("LP_Overclock", catalog.OverclockMagentaColor, 0.35f, catalog.OverclockMagentaColor * 0.8f);
            Material exfilMat = GetOrCreateLitMaterial("LP_Exfil", catalog.ExfilGreenColor, 0.30f, catalog.ExfilGreenColor * 0.7f);
            Material trapArcMat = GetOrCreateLitMaterial("LP_ElectricTrapArc", catalog.PowerActiveCyanColor, 0.55f, catalog.PowerActiveCyanColor * 1.4f);

            // Cold Night Lighting & Fog
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.055f, 0.075f, 0.095f, 1f);
            RenderSettings.fogDensity = 0.016f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.19f, 0.23f, 1f);

            var moonGo = new GameObject("MoonDirectionalLight");
            var moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.62f, 0.72f, 0.86f);
            moon.intensity = 0.42f;
            moon.shadows = LightShadows.Soft;
            moonGo.transform.rotation = Quaternion.Euler(42f, -38f, 0f);

            var envRoot = new GameObject("Environment_LowPolyArena");
            var nonWalkableRoofsRoot = new GameObject("Environment_NonWalkableRoofs");
            var swapAnchors = new List<ArenaPolygonSwapAnchor>(128);

            // 140x140m Asphalt Ground Base (X: [-70..+70], Z: [-70..+70], top surface Y = 0.0)
            GameObject groundBase = CreateBox("Ground_Base", envRoot.transform, new Vector3(0f, -0.25f, 0f), new Vector3(140f, 0.5f, 140f), groundMat);
            SetAudioSurfaceTag(groundBase, CoopSurfaceAudioTag.Asphalt);

            // 6 Interconnected Zone Floor Slabs (1u=1m Grid, bottom-center pivots at Y = 0.0)
            CreateZoneFloorSlab("Slab_Z0_StartOutpost", envRoot.transform, new Vector3(-38f, 0f, 0f), new Vector3(36f, 0.04f, 32f), floorConcreteMat, CoopSurfaceAudioTag.Concrete, 0, swapAnchors);
            CreateZoneFloorSlab("Slab_Z1_NorthDepot", envRoot.transform, new Vector3(-38f, 0f, 36f), new Vector3(36f, 0.04f, 40f), floorConcreteMat, CoopSurfaceAudioTag.Concrete, 1, swapAnchors);
            CreateZoneFloorSlab("Slab_Z2_SouthGas", envRoot.transform, new Vector3(-38f, 0f, -36f), new Vector3(36f, 0.04f, 40f), floorConcreteMat, CoopSurfaceAudioTag.Concrete, 2, swapAnchors);
            CreateZoneFloorSlab("Slab_Z3_PowerCourtyard", envRoot.transform, new Vector3(18f, 0f, 0f), new Vector3(76f, 0.04f, 48f), floorConcreteMat, CoopSurfaceAudioTag.Concrete, 3, swapAnchors);
            CreateZoneFloorSlab("Slab_Z4_NorthRelayExfil", envRoot.transform, new Vector3(18f, 0f, 40f), new Vector3(76f, 0.04f, 32f), floorConcreteMat, CoopSurfaceAudioTag.Concrete, 4, swapAnchors);
            CreateZoneFloorSlab("Slab_Z5_SublevelBunker", envRoot.transform, new Vector3(18f, 0f, -40f), new Vector3(76f, 0.04f, 32f), bunkerConcreteMat, CoopSurfaceAudioTag.Concrete, 5, swapAnchors);

            // Overhead Bunker Ceiling Slab (excluded from NavMeshSurface bake so zombies never spawn/walk on roof)
            CreateBottomPivotBox("BunkerCeiling_Z5", nonWalkableRoofsRoot.transform, new Vector3(18f, 4.0f, -40f), new Vector3(76f, 0.3f, 32f), wallDarkMat, CoopSurfaceAudioTag.Concrete);

            // Outer Perimeter Walls (112x112m compound: X = +-56, Z = +-56) with 22 Window Openings (2.2m x 2.4m)
            CreateWallAlongZ(envRoot.transform, "Wall_Outer_West", -56f, -56.5f, 56.5f,
                new[] { -44f, -28f, -12f, -4f, 4f, 12f, 28f, 44f }, wallDarkMat, swapAnchors);
            CreateWallAlongX(envRoot.transform, "Wall_Outer_North", 56f, -55.5f, 55.5f,
                new[] { -46f, -30f, -4f, 36f }, wallDarkMat, swapAnchors);
            CreateWallAlongX(envRoot.transform, "Wall_Outer_South", -56f, -55.5f, 55.5f,
                new[] { -46f, -30f, -4f, 36f }, wallDarkMat, swapAnchors);
            CreateWallAlongZ(envRoot.transform, "Wall_Outer_East", 56f, -56.5f, 56.5f,
                new[] { -40f, -16f, -6f, 6f, 16f, 40f }, wallDarkMat, swapAnchors);

            // Internal Dividing Walls with 6.0m Wide Doorway Openings (>= 4.5m required)
            // Z0 <-> Z1 at Z = +16 (X: -55.5..-20.5), 6m opening at X = -38 (-41..-35)
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z0_Z1_West", 16f, -55.5f, -41f, wallDarkMat, 0, swapAnchors);
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z0_Z1_East", 16f, -35f, -20.5f, wallDarkMat, 0, swapAnchors);

            // Z0 <-> Z2 at Z = -16 (X: -55.5..-20.5), 6m opening at X = -38 (-41..-35)
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z0_Z2_West", -16f, -55.5f, -41f, wallDarkMat, 0, swapAnchors);
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z0_Z2_East", -16f, -35f, -20.5f, wallDarkMat, 0, swapAnchors);

            // Z3 <-> Z4 at Z = +24 (X: -19.5..+55.5), 6m opening at X = +18 (+15..+21)
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z3_Z4_West", 24f, -19.5f, 15f, wallDarkMat, 3, swapAnchors);
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z3_Z4_East", 24f, 21f, 55.5f, wallDarkMat, 3, swapAnchors);

            // Z3 <-> Z5 at Z = -24 (X: -19.5..+55.5), 6m opening at X = +18 (+15..+21)
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z3_Z5_West", -24f, -19.5f, 15f, wallDarkMat, 3, swapAnchors);
            CreateWallSegmentX(envRoot.transform, "Wall_Div_Z3_Z5_East", -24f, 21f, 55.5f, wallDarkMat, 3, swapAnchors);

            // West/East Spine Divider at X = -20 (Z: -55.5..+55.5) with 4x 6.0m openings:
            // Shortcut Z5<->Z2 at Z=-40 (-43..-37), Door Z2<->Z3 at Z=-20 (-23..-17), Door Z1<->Z3 at Z=+20 (+17..+23), Shortcut Z4<->Z1 at Z=+40 (+37..+43)
            CreateWallSegmentZ(envRoot.transform, "Wall_Spine_Seg1", -20f, -55.5f, -43f, wallDarkMat, 2, swapAnchors);
            CreateWallSegmentZ(envRoot.transform, "Wall_Spine_Seg2", -20f, -37f, -23f, wallDarkMat, 2, swapAnchors);
            CreateWallSegmentZ(envRoot.transform, "Wall_Spine_Seg3_Z0Block", -20f, -17f, 17f, wallDarkMat, 0, swapAnchors);
            CreateWallSegmentZ(envRoot.transform, "Wall_Spine_Seg4", -20f, 23f, 37f, wallDarkMat, 1, swapAnchors);
            CreateWallSegmentZ(envRoot.transform, "Wall_Spine_Seg5", -20f, 43f, 55.5f, wallDarkMat, 1, swapAnchors);

            // Tactical Cover Crates (preserving >= 5m aisles & unobstructed 18m Central Power Courtyard kiting ring around (+18, 0, 0))
            CreateCoverProp("Cover_Z0_GuardCrateA", envRoot.transform, new Vector3(-45f, 0f, -6f), new Vector3(2.8f, 1.4f, 1.8f), metalMat, CoopSurfaceAudioTag.Metal, 0, swapAnchors);
            CreateCoverProp("Cover_Z0_GuardCrateB", envRoot.transform, new Vector3(-31f, 0f, 6f), new Vector3(2.4f, 1.4f, 2.4f), metalMat, CoopSurfaceAudioTag.Metal, 0, swapAnchors);
            CreateCoverProp("Cover_Z1_DepotShelfA", envRoot.transform, new Vector3(-46f, 0f, 26f), new Vector3(3.2f, 1.5f, 1.8f), plankMat, CoopSurfaceAudioTag.Wood, 1, swapAnchors);
            CreateCoverProp("Cover_Z1_DepotShelfB", envRoot.transform, new Vector3(-28f, 0f, 34f), new Vector3(2.2f, 1.5f, 3.0f), metalMat, CoopSurfaceAudioTag.Metal, 1, swapAnchors);
            CreateCoverProp("Cover_Z2_GasPumpA", envRoot.transform, new Vector3(-46f, 0f, -26f), new Vector3(3.2f, 1.5f, 1.8f), metalMat, CoopSurfaceAudioTag.Metal, 2, swapAnchors);
            CreateCoverProp("Cover_Z2_GasTankB", envRoot.transform, new Vector3(-28f, 0f, -34f), new Vector3(2.2f, 1.5f, 3.0f), metalMat, CoopSurfaceAudioTag.Metal, 2, swapAnchors);
            CreateCoverProp("Cover_Z3_FlankCrateNW", envRoot.transform, new Vector3(2f, 0f, 14f), new Vector3(3.0f, 1.5f, 2.0f), metalMat, CoopSurfaceAudioTag.Metal, 3, swapAnchors);
            CreateCoverProp("Cover_Z3_FlankCrateSW", envRoot.transform, new Vector3(2f, 0f, -14f), new Vector3(3.0f, 1.5f, 2.0f), metalMat, CoopSurfaceAudioTag.Metal, 3, swapAnchors);
            CreateCoverProp("Cover_Z3_FlankCrateNE", envRoot.transform, new Vector3(34f, 0f, 14f), new Vector3(3.0f, 1.5f, 2.0f), metalMat, CoopSurfaceAudioTag.Metal, 3, swapAnchors);
            CreateCoverProp("Cover_Z3_FlankCrateSE", envRoot.transform, new Vector3(34f, 0f, -14f), new Vector3(3.0f, 1.5f, 2.0f), metalMat, CoopSurfaceAudioTag.Metal, 3, swapAnchors);
            CreateCoverProp("Cover_Z4_RelayBarricadeW", envRoot.transform, new Vector3(-4f, 0f, 40f), new Vector3(2.6f, 1.4f, 2.6f), metalMat, CoopSurfaceAudioTag.Metal, 4, swapAnchors);
            CreateCoverProp("Cover_Z4_RelayBarricadeE", envRoot.transform, new Vector3(40f, 0f, 40f), new Vector3(2.6f, 1.4f, 2.6f), metalMat, CoopSurfaceAudioTag.Metal, 4, swapAnchors);
            CreateCoverProp("Cover_Z5_BunkerConsoleW", envRoot.transform, new Vector3(0f, 0f, -40f), new Vector3(3.0f, 1.5f, 2.2f), metalMat, CoopSurfaceAudioTag.Metal, 5, swapAnchors);
            CreateCoverProp("Cover_Z5_BunkerPillarE", envRoot.transform, new Vector3(28f, 0f, -34f), new Vector3(2.0f, 3.8f, 2.0f), wallDarkMat, CoopSurfaceAudioTag.Concrete, 5, swapAnchors);

            // Central Generator Island Pedestal (Zone 3 center (+18, 0, 0), radius ~2.5m inside 18m kiting ring)
            CreateCoverProp("Cover_Z3_GeneratorIsland", envRoot.transform, new Vector3(18f, 0f, 0f), new Vector3(4.2f, 0.35f, 3.4f), wallDarkMat, CoopSurfaceAudioTag.Concrete, 3, swapAnchors);

            // Bake NavMesh across Environment_LowPolyArena children
            var navSurface = envRoot.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.Children;
            navSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navSurface.BuildNavMesh();

            // Interactables & Spawns Roots
            var interactablesRoot = new GameObject("Interactables_CoopZombies");
            var spawnsRoot = new GameObject("SpawnPoints");

            // WP-02: 6 Zone Doors + 2 Shortcuts (all 6.0m wide, unique ZoneIds, NavMeshObstacle carving)
            var corridors = new List<ArenaCorridorDefinition>(8);

            CoopZoneDoor doorZ0Z1 = CreateZoneDoor(interactablesRoot.transform, "Door_Z0_NorthDepot",
                BalanceCatalog.AshCreekZone1Id, "North Depot & Market", BalanceCatalog.AshCreekDoorStartToNorthDepotCostSp,
                new Vector3(-38f, 0f, 16f), Quaternion.identity, new Vector3(6.0f, 3.6f, 0.5f), amberMat);
            RegisterDoorAnchorAndCorridor(doorZ0Z1, "door_z0_z1", 0, 1, new Vector3(-38f, 0f, 13f), new Vector3(-38f, 0f, 19f), false, swapAnchors, corridors);

            CoopZoneDoor doorZ0Z2 = CreateZoneDoor(interactablesRoot.transform, "Door_Z0_SouthGas",
                BalanceCatalog.AshCreekZone2Id, "South Gas & Garage", BalanceCatalog.AshCreekDoorStartToSouthGasCostSp,
                new Vector3(-38f, 0f, -16f), Quaternion.identity, new Vector3(6.0f, 3.6f, 0.5f), amberMat);
            RegisterDoorAnchorAndCorridor(doorZ0Z2, "door_z0_z2", 0, 2, new Vector3(-38f, 0f, -13f), new Vector3(-38f, 0f, -19f), false, swapAnchors, corridors);

            CoopZoneDoor doorZ1Z3 = CreateZoneDoor(interactablesRoot.transform, "Door_Z1_PowerCourtyard",
                BalanceCatalog.AshCreekZone3Id, "Central Power Courtyard", BalanceCatalog.AshCreekDoorNorthDepotToCourtyardCostSp,
                new Vector3(-20f, 0f, 20f), Quaternion.Euler(0f, 90f, 0f), new Vector3(6.0f, 3.6f, 0.5f), amberMat);
            RegisterDoorAnchorAndCorridor(doorZ1Z3, "door_z1_z3", 1, 3, new Vector3(-23f, 0f, 20f), new Vector3(-17f, 0f, 20f), false, swapAnchors, corridors);

            CoopZoneDoor doorZ2Z3 = CreateZoneDoor(interactablesRoot.transform, "Door_Z2_PowerCourtyard",
                BalanceCatalog.AshCreekZone3SouthGateId, "Central Power Courtyard (South)", BalanceCatalog.AshCreekDoorSouthGasToCourtyardCostSp,
                new Vector3(-20f, 0f, -20f), Quaternion.Euler(0f, 90f, 0f), new Vector3(6.0f, 3.6f, 0.5f), amberMat);
            RegisterDoorAnchorAndCorridor(doorZ2Z3, "door_z2_z3", 2, 3, new Vector3(-23f, 0f, -20f), new Vector3(-17f, 0f, -20f), false, swapAnchors, corridors);

            CoopZoneDoor doorZ3Z4 = CreateZoneDoor(interactablesRoot.transform, "Door_Z3_NorthRelay",
                BalanceCatalog.AshCreekZone4Id, "North Relay & Exfil Pad", BalanceCatalog.AshCreekDoorCourtyardToNorthRelayCostSp,
                new Vector3(18f, 0f, 24f), Quaternion.identity, new Vector3(6.0f, 3.6f, 0.5f), amberMat);
            RegisterDoorAnchorAndCorridor(doorZ3Z4, "door_z3_z4", 3, 4, new Vector3(18f, 0f, 21f), new Vector3(18f, 0f, 27f), false, swapAnchors, corridors);

            CoopZoneDoor doorZ3Z5 = CreateZoneDoor(interactablesRoot.transform, "Door_Z3_SublevelBunker",
                BalanceCatalog.AshCreekZone5Id, "Sublevel Signal Bunker", BalanceCatalog.AshCreekDoorCourtyardToSublevelBunkerCostSp,
                new Vector3(18f, 0f, -24f), Quaternion.identity, new Vector3(6.0f, 3.6f, 0.5f), amberMat);
            RegisterDoorAnchorAndCorridor(doorZ3Z5, "door_z3_z5", 3, 5, new Vector3(18f, 0f, -21f), new Vector3(18f, 0f, -27f), false, swapAnchors, corridors);

            CoopZoneDoor shortcutZ4Z1 = CreateZoneDoor(interactablesRoot.transform, "Shortcut_Z4_NorthDepot",
                BalanceCatalog.AshCreekShortcutNorthId, "North Relay Shortcut", BalanceCatalog.AshCreekShortcutNorthRelayToNorthDepotCostSp,
                new Vector3(-20f, 0f, 40f), Quaternion.Euler(0f, 90f, 0f), new Vector3(6.0f, 3.6f, 0.5f), shortcutMat);
            RegisterDoorAnchorAndCorridor(shortcutZ4Z1, "shortcut_z4_z1", 4, 1, new Vector3(-17f, 0f, 40f), new Vector3(-23f, 0f, 40f), true, swapAnchors, corridors);

            CoopZoneDoor shortcutZ5Z2 = CreateZoneDoor(interactablesRoot.transform, "Shortcut_Z5_SouthGas",
                BalanceCatalog.AshCreekShortcutSouthId, "Sublevel Bunker Shortcut", BalanceCatalog.AshCreekShortcutSublevelBunkerToSouthGasCostSp,
                new Vector3(-20f, 0f, -40f), Quaternion.Euler(0f, 90f, 0f), new Vector3(6.0f, 3.6f, 0.5f), shortcutMat);
            RegisterDoorAnchorAndCorridor(shortcutZ5Z2, "shortcut_z5_z2", 5, 2, new Vector3(-17f, 0f, -40f), new Vector3(-23f, 0f, -40f), true, swapAnchors, corridors);

            // WP-02: 22 Barricaded Windows + Paired Exterior Spawn Points + NavMeshLinks
            var zoneWindows = new List<CoopBarricadeWindow>[BalanceCatalog.AshCreekZoneCount];
            var zoneSpawns = new List<Transform>[BalanceCatalog.AshCreekZoneCount];
            for (int z = 0; z < BalanceCatalog.AshCreekZoneCount; z++)
            {
                zoneWindows[z] = new List<CoopBarricadeWindow>(4);
                zoneSpawns[z] = new List<Transform>(4);
            }

            var windowSpecs = new (string socketId, int zoneIdx, string zoneKey, Vector3 pos, Quaternion rot)[]
            {
                // Zone 0: Start Outpost (4)
                ("win_01", 0, BalanceCatalog.AshCreekZone0Id, new Vector3(-55.4f, 0f, -12f), Quaternion.Euler(0f, 90f, 0f)),
                ("win_02", 0, BalanceCatalog.AshCreekZone0Id, new Vector3(-55.4f, 0f, -4f), Quaternion.Euler(0f, 90f, 0f)),
                ("win_03", 0, BalanceCatalog.AshCreekZone0Id, new Vector3(-55.4f, 0f, 4f), Quaternion.Euler(0f, 90f, 0f)),
                ("win_04", 0, BalanceCatalog.AshCreekZone0Id, new Vector3(-55.4f, 0f, 12f), Quaternion.Euler(0f, 90f, 0f)),

                // Zone 1: North Depot & Market (4)
                ("win_05", 1, BalanceCatalog.AshCreekZone1Id, new Vector3(-55.4f, 0f, 28f), Quaternion.Euler(0f, 90f, 0f)),
                ("win_06", 1, BalanceCatalog.AshCreekZone1Id, new Vector3(-55.4f, 0f, 44f), Quaternion.Euler(0f, 90f, 0f)),
                ("win_07", 1, BalanceCatalog.AshCreekZone1Id, new Vector3(-46f, 0f, 55.4f), Quaternion.Euler(0f, 180f, 0f)),
                ("win_08", 1, BalanceCatalog.AshCreekZone1Id, new Vector3(-30f, 0f, 55.4f), Quaternion.Euler(0f, 180f, 0f)),

                // Zone 2: South Gas & Garage (4)
                ("win_09", 2, BalanceCatalog.AshCreekZone2Id, new Vector3(-55.4f, 0f, -28f), Quaternion.Euler(0f, 90f, 0f)),
                ("win_10", 2, BalanceCatalog.AshCreekZone2Id, new Vector3(-55.4f, 0f, -44f), Quaternion.Euler(0f, 90f, 0f)),
                ("win_11", 2, BalanceCatalog.AshCreekZone2Id, new Vector3(-46f, 0f, -55.4f), Quaternion.Euler(0f, 0f, 0f)),
                ("win_12", 2, BalanceCatalog.AshCreekZone2Id, new Vector3(-30f, 0f, -55.4f), Quaternion.Euler(0f, 0f, 0f)),

                // Zone 3: Central Power Courtyard (4)
                ("win_13", 3, BalanceCatalog.AshCreekZone3Id, new Vector3(55.4f, 0f, 16f), Quaternion.Euler(0f, -90f, 0f)),
                ("win_14", 3, BalanceCatalog.AshCreekZone3Id, new Vector3(55.4f, 0f, 6f), Quaternion.Euler(0f, -90f, 0f)),
                ("win_15", 3, BalanceCatalog.AshCreekZone3SouthGateId, new Vector3(55.4f, 0f, -6f), Quaternion.Euler(0f, -90f, 0f)),
                ("win_16", 3, BalanceCatalog.AshCreekZone3SouthGateId, new Vector3(55.4f, 0f, -16f), Quaternion.Euler(0f, -90f, 0f)),

                // Zone 4: North Relay & Exfil Pad (3)
                ("win_17", 4, BalanceCatalog.AshCreekZone4Id, new Vector3(-4f, 0f, 55.4f), Quaternion.Euler(0f, 180f, 0f)),
                ("win_18", 4, BalanceCatalog.AshCreekZone4Id, new Vector3(36f, 0f, 55.4f), Quaternion.Euler(0f, 180f, 0f)),
                ("win_19", 4, BalanceCatalog.AshCreekZone4Id, new Vector3(55.4f, 0f, 40f), Quaternion.Euler(0f, -90f, 0f)),

                // Zone 5: Sublevel Signal Bunker (3)
                ("win_20", 5, BalanceCatalog.AshCreekZone5Id, new Vector3(-4f, 0f, -55.4f), Quaternion.Euler(0f, 0f, 0f)),
                ("win_21", 5, BalanceCatalog.AshCreekZone5Id, new Vector3(36f, 0f, -55.4f), Quaternion.Euler(0f, 0f, 0f)),
                ("win_22", 5, BalanceCatalog.AshCreekZone5Id, new Vector3(55.4f, 0f, -40f), Quaternion.Euler(0f, -90f, 0f)),
            };

            for (int i = 0; i < windowSpecs.Length; i++)
            {
                var spec = windowSpecs[i];
                CreateBarricadeWindowAndSpawn(
                    interactablesRoot.transform,
                    spawnsRoot.transform,
                    spec.socketId,
                    spec.zoneKey,
                    spec.pos,
                    spec.rot,
                    wallDarkMat,
                    plankMat,
                    out CoopBarricadeWindow window,
                    out CoopZombieSpawnPoint spawnPoint);

                zoneWindows[spec.zoneIdx].Add(window);
                zoneSpawns[spec.zoneIdx].Add(spawnPoint.transform);
                swapAnchors.Add(new ArenaPolygonSwapAnchor
                {
                    AnchorId = $"Anchor_{spec.socketId}",
                    Category = PolygonSwapAnchorCategory.BarricadeWindow,
                    TargetTransform = window.transform,
                    ZoneIndex = spec.zoneIdx,
                    GridPositionMeters = spec.pos,
                    GridExtentsMeters = new Vector3(2.2f, 2.4f, 1.2f),
                    UsesBottomCenterPivot = true,
                    CatalogSlotKey = "BarricadePlankPrefab"
                });
            }

            // WP-02: Electric Fence Trap (1) guarding Z3 -> Z4 entry lane
            GameObject trapSwitchGo = CreateBottomPivotInteractable<CoopArenaTrapInteractable>(
                "ElectricFenceTrap",
                interactablesRoot.transform,
                new Vector3(22.2f, 0f, 29.5f),
                new Vector3(0.75f, 1.6f, 0.75f),
                metalMat);
            SetAudioSurfaceTag(trapSwitchGo, CoopSurfaceAudioTag.Metal);

            var hazardCenterGo = new GameObject("ElectricFenceHazardCenter");
            hazardCenterGo.layer = 2;
            hazardCenterGo.transform.SetParent(interactablesRoot.transform, false);
            hazardCenterGo.transform.position = new Vector3(18f, 1.0f, 29f);

            var arcRenderers = new List<Renderer>(4);
            GameObject pylonL = CreateBox("ElectricPylonLeft", hazardCenterGo.transform, new Vector3(-3.0f, 0.25f, 0f), new Vector3(0.28f, 2.5f, 0.28f), metalMat, local: true);
            pylonL.layer = 2;
            StripColliderImmediate(pylonL);
            GameObject pylonR = CreateBox("ElectricPylonRight", hazardCenterGo.transform, new Vector3(3.0f, 0.25f, 0f), new Vector3(0.28f, 2.5f, 0.28f), metalMat, local: true);
            pylonR.layer = 2;
            StripColliderImmediate(pylonR);
            GameObject arcTop = CreateBox("ElectricArcTop", hazardCenterGo.transform, new Vector3(0f, 1.35f, 0f), new Vector3(6.0f, 0.14f, 0.14f), trapArcMat, local: true);
            arcTop.layer = 2;
            StripColliderImmediate(arcTop);
            arcRenderers.Add(arcTop.GetComponent<Renderer>());
            GameObject arcMid = CreateBox("ElectricArcMid", hazardCenterGo.transform, new Vector3(0f, 0.45f, 0f), new Vector3(6.0f, 0.08f, 0.08f), trapArcMat, local: true);
            arcMid.layer = 2;
            StripColliderImmediate(arcMid);
            arcRenderers.Add(arcMid.GetComponent<Renderer>());
            GameObject switchIndicator = CreateBox("TrapSwitchIndicator", trapSwitchGo.transform, new Vector3(0f, 1.68f, 0f), new Vector3(0.55f, 0.18f, 0.55f), trapArcMat, local: true);
            switchIndicator.layer = 2;
            StripColliderImmediate(switchIndicator);
            arcRenderers.Add(switchIndicator.GetComponent<Renderer>());

            var trapLightGo = new GameObject("ElectricTrapLight");
            trapLightGo.layer = 2;
            trapLightGo.transform.SetParent(hazardCenterGo.transform, false);
            trapLightGo.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            var trapLight = trapLightGo.AddComponent<Light>();
            trapLight.type = LightType.Point;
            trapLight.color = catalog.PowerActiveCyanColor;
            trapLight.range = 7.5f;
            trapLight.intensity = 0f;
            trapLight.enabled = false;

            CoopArenaTrapInteractable electricTrap = trapSwitchGo.GetComponent<CoopArenaTrapInteractable>();
            electricTrap.Configure("Electric Fence", new Vector3(3.0f, 1.5f, 1.2f), hazardCenterGo.transform, arcRenderers.ToArray(), trapLight);
            EditorUtility.SetDirty(electricTrap);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = "Anchor_ElectricFenceTrap",
                Category = PolygonSwapAnchorCategory.ElectricTrap,
                TargetTransform = trapSwitchGo.transform,
                ZoneIndex = 4,
                GridPositionMeters = new Vector3(22.2f, 0f, 29.5f),
                GridExtentsMeters = new Vector3(0.75f, 1.6f, 0.75f),
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "ElectricTrap"
            });

            // WP-03: Power Generator (1) on Zone 3 central island + 6 Zone Floodlights
            GameObject genGo = CreateBottomPivotInteractable<CoopPowerGenerator>(
                "PowerGenerator",
                interactablesRoot.transform,
                new Vector3(18f, 0f, 0f),
                new Vector3(2.4f, 2.2f, 1.6f),
                metalMat);
            SetAudioSurfaceTag(genGo, CoopSurfaceAudioTag.Metal);
            GameObject powerSignifier = CreateBox("PowerOnlineBeacon", genGo.transform, new Vector3(0f, 2.7f, 0f), new Vector3(0.4f, 0.5f, 0.4f), powerCyanMat, local: true);
            powerSignifier.layer = 2;
            StripColliderImmediate(powerSignifier);
            powerSignifier.SetActive(false);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = "Anchor_PowerGenerator",
                Category = PolygonSwapAnchorCategory.PowerGenerator,
                TargetTransform = genGo.transform,
                ZoneIndex = 3,
                GridPositionMeters = new Vector3(18f, 0f, 0f),
                GridExtentsMeters = new Vector3(2.4f, 2.2f, 1.6f),
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "PowerGeneratorPrefab"
            });

            var floodlights = new List<Light>(6);
            Vector3[] floodCoords =
            {
                new Vector3(-38f, 8.5f, 0f),
                new Vector3(-38f, 8.5f, 36f),
                new Vector3(-38f, 8.5f, -36f),
                new Vector3(18f, 9.5f, 0f),
                new Vector3(18f, 8.5f, 40f),
                new Vector3(18f, 3.8f, -40f)
            };
            for (int i = 0; i < floodCoords.Length; i++)
            {
                var flGo = new GameObject($"FacilityFloodlight_{i + 1}");
                flGo.transform.SetParent(envRoot.transform, false);
                flGo.transform.position = floodCoords[i];
                flGo.transform.LookAt(new Vector3(floodCoords[i].x, 0f, floodCoords[i].z));
                var spot = flGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.range = 48f;
                spot.spotAngle = 98f;
                spot.intensity = 45f;
                spot.color = new Color(0.84f, 0.93f, 1f);
                spot.enabled = false;
                floodlights.Add(spot);
            }

            // Ambient low-intensity dim bunker light so Sublevel Bunker remains readable pre-power
            var bunkerDimLightGo = new GameObject("SublevelBunker_EmergencyLight");
            bunkerDimLightGo.transform.SetParent(envRoot.transform, false);
            bunkerDimLightGo.transform.position = new Vector3(18f, 3.6f, -40f);
            var bunkerLight = bunkerDimLightGo.AddComponent<Light>();
            bunkerLight.type = LightType.Point;
            bunkerLight.range = 28f;
            bunkerLight.intensity = 2.0f;
            bunkerLight.color = catalog.EmergencyAmberColor;
            bunkerLight.shadows = LightShadows.None;

            // WP-03: 6 Perk Pedestals (all 6 distinct PerkTypes, distributed across all 6 zones)
            var perkPlacements = new (PerkType perk, int zoneIdx, Vector3 pos)[]
            {
                (PerkType.Overdrive, 0, new Vector3(-24f, 0f, 10f)),
                (PerkType.VanguardRig, 1, new Vector3(-24f, 0f, 48f)),
                (PerkType.QuickHands, 2, new Vector3(-24f, 0f, -48f)),
                (PerkType.HollowPoint, 3, new Vector3(44f, 0f, 0f)),
                (PerkType.DeadEye, 4, new Vector3(-10f, 0f, 30f)),
                (PerkType.FieldMedic, 5, new Vector3(-10f, 0f, -30f))
            };
            for (int i = 0; i < perkPlacements.Length; i++)
            {
                var p = perkPlacements[i];
                GameObject perkGo = CreatePerkMachine(interactablesRoot.transform, p.perk, p.pos, catalog);
                swapAnchors.Add(new ArenaPolygonSwapAnchor
                {
                    AnchorId = $"Anchor_Perk_{p.perk}",
                    Category = PolygonSwapAnchorCategory.PerkPedestal,
                    TargetTransform = perkGo.transform,
                    ZoneIndex = p.zoneIdx,
                    GridPositionMeters = p.pos,
                    GridExtentsMeters = new Vector3(1.1f, 2.5f, 1.0f),
                    UsesBottomCenterPivot = true,
                    CatalogSlotKey = "PerkMachinePrefab"
                });
            }

            // WP-03: Overclock Bench (1) in Zone 3 west plaza (outside 18m kiting ring)
            GameObject overclockGo = CreateBottomPivotInteractable<CoopOverclockBench>(
                "OverclockWorkbench",
                interactablesRoot.transform,
                new Vector3(4f, 0f, 0f),
                new Vector3(2.2f, 1.3f, 1.2f),
                overclockMat);
            AttachStationAccentLight(overclockGo, "OverclockAccentLight", catalog.OverclockMagentaColor, new Vector3(0f, 1.55f, 0f));
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = "Anchor_OverclockWorkbench",
                Category = PolygonSwapAnchorCategory.OverclockStation,
                TargetTransform = overclockGo.transform,
                ZoneIndex = 3,
                GridPositionMeters = new Vector3(4f, 0f, 0f),
                GridExtentsMeters = new Vector3(2.2f, 1.3f, 1.2f),
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "OverclockBenchPrefab"
            });

            // 5 Wall Buys matching Ash Creek GDD zone progression
            var wallBuySpecs = new (string name, string weaponId, int zoneIdx, Vector3 pos, Quaternion rot)[]
            {
                ("WallBuy_Revolver", "wpn_357_revolver", 0, new Vector3(-21f, 0f, -8f), Quaternion.Euler(0f, 90f, 0f)),
                ("WallBuy_CompactSMG", "wpn_compact_45", 1, new Vector3(-48f, 0f, 36f), Quaternion.Euler(0f, 90f, 0f)),
                ("WallBuy_Shotgun", "wpn_m870_pump", 2, new Vector3(-48f, 0f, -36f), Quaternion.Euler(0f, 90f, 0f)),
                ("WallBuy_AR556", "wpn_ar556_carbine", 5, new Vector3(8f, 0f, -54.8f), Quaternion.identity),
                ("WallBuy_MK14", "wpn_mk14_scout", 5, new Vector3(28f, 0f, -54.8f), Quaternion.identity)
            };
            for (int i = 0; i < wallBuySpecs.Length; i++)
            {
                var wb = wallBuySpecs[i];
                GameObject wbGo = CreateWallBuy(interactablesRoot.transform, wb.name, wb.weaponId, wb.pos, wb.rot, metalMat);
                swapAnchors.Add(new ArenaPolygonSwapAnchor
                {
                    AnchorId = $"Anchor_{wb.name}",
                    Category = PolygonSwapAnchorCategory.WallBuy,
                    TargetTransform = wbGo.transform,
                    ZoneIndex = wb.zoneIdx,
                    GridPositionMeters = wb.pos,
                    GridExtentsMeters = new Vector3(1.5f, 0.8f, 0.15f),
                    UsesBottomCenterPivot = true,
                    CatalogSlotKey = "WallBuyFramePrefab"
                });
            }

            // WP-03: 4 Mystery Supply Box Anchors + CoopSupplyBox (bottom-center pivoted at Y=0.0)
            var anchorsRoot = new GameObject("SupplyBoxAnchors");
            anchorsRoot.transform.SetParent(interactablesRoot.transform, false);

            var anchorDefs = new (string name, int zoneIdx, string zoneId, Vector3 pos, Quaternion rot)[]
            {
                ("SupplyBoxAnchor_0_SublevelBunker", 5, BalanceCatalog.AshCreekZone5Id, new Vector3(18f, 0f, -40f), Quaternion.identity),
                ("SupplyBoxAnchor_1_StartOutpost", 0, BalanceCatalog.AshCreekZone0Id, new Vector3(-28f, 0f, -10f), Quaternion.identity),
                ("SupplyBoxAnchor_2_NorthDepot", 1, BalanceCatalog.AshCreekZone1Id, new Vector3(-48f, 0f, 48f), Quaternion.Euler(0f, -90f, 0f)),
                ("SupplyBoxAnchor_3_SouthGas", 2, BalanceCatalog.AshCreekZone2Id, new Vector3(-48f, 0f, -48f), Quaternion.Euler(0f, 90f, 0f))
            };

            var supplyBoxAnchors = new CoopSupplyBoxAnchor[anchorDefs.Length];
            var supplyBoxAnchorTransforms = new Transform[anchorDefs.Length];
            for (int i = 0; i < anchorDefs.Length; i++)
            {
                var def = anchorDefs[i];
                var anchorGo = new GameObject(def.name);
                anchorGo.transform.SetParent(anchorsRoot.transform, false);
                anchorGo.transform.SetPositionAndRotation(def.pos, def.rot);

                GameObject activeVisual = CreateBox("ActivePadBeacon", anchorGo.transform, new Vector3(0f, 0.04f, 0f), new Vector3(2.5f, 0.06f, 1.4f), boxTrimMat, local: true);
                activeVisual.layer = 2;
                StripColliderImmediate(activeVisual);

                GameObject inactiveVisual = CreateBox("InactivePadMarker", anchorGo.transform, new Vector3(0f, 0.03f, 0f), new Vector3(2.4f, 0.05f, 1.3f), boxPadInactiveMat, local: true);
                inactiveVisual.layer = 2;
                StripColliderImmediate(inactiveVisual);

                var anchor = anchorGo.AddComponent<CoopSupplyBoxAnchor>();
                anchor.Configure(def.zoneId, activeVisual, inactiveVisual);
                anchor.SetAnchorActive(i == 0);
                EditorUtility.SetDirty(anchor);

                supplyBoxAnchors[i] = anchor;
                supplyBoxAnchorTransforms[i] = anchorGo.transform;
                swapAnchors.Add(new ArenaPolygonSwapAnchor
                {
                    AnchorId = $"Anchor_{def.name}",
                    Category = PolygonSwapAnchorCategory.SupplyBoxAnchor,
                    TargetTransform = anchorGo.transform,
                    ZoneIndex = def.zoneIdx,
                    GridPositionMeters = def.pos,
                    GridExtentsMeters = new Vector3(2.5f, 0.1f, 1.4f),
                    UsesBottomCenterPivot = true,
                    CatalogSlotKey = "SupplyBoxPrefab"
                });
            }

            GameObject boxGo = CreateBottomPivotInteractable<CoopSupplyBox>(
                "MysterySupplyBox",
                interactablesRoot.transform,
                anchorDefs[0].pos,
                new Vector3(2.2f, 1.1f, 1.1f),
                boxMat);
            SetAudioSurfaceTag(boxGo, CoopSurfaceAudioTag.Wood);

            var lidPivotGo = new GameObject("BoxLidPivot");
            lidPivotGo.layer = 2;
            lidPivotGo.transform.SetParent(boxGo.transform, false);
            lidPivotGo.transform.localPosition = new Vector3(0f, 1.05f, -0.48f);
            GameObject lidMesh = CreateBox("BoxLidMesh", lidPivotGo.transform, new Vector3(0f, 0.06f, 0.48f), new Vector3(2.2f, 0.14f, 1.1f), boxTrimMat, local: true);
            lidMesh.layer = 2;
            StripColliderImmediate(lidMesh);

            var previewPivotGo = new GameObject("BoxWeaponPreviewPivot");
            previewPivotGo.layer = 2;
            previewPivotGo.transform.SetParent(boxGo.transform, false);
            previewPivotGo.transform.localPosition = new Vector3(0f, 1.1f, 0f);

            GameObject beamGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beamGo.name = "BoxSkyBeaconBeam";
            beamGo.layer = 2;
            StripColliderImmediate(beamGo);
            beamGo.transform.SetParent(boxGo.transform, false);
            beamGo.transform.localPosition = new Vector3(0f, 12.0f, 0f);
            beamGo.transform.localScale = new Vector3(0.18f, 12.0f, 0.18f);
            Renderer beamRenderer = beamGo.GetComponent<Renderer>();
            if (beamRenderer != null)
            {
                beamRenderer.shadowCastingMode = ShadowCastingMode.Off;
                beamRenderer.sharedMaterial = boxBeamMat;
            }

            var boxLightGo = new GameObject("BoxBeacon");
            boxLightGo.layer = 2;
            boxLightGo.transform.SetParent(boxGo.transform, false);
            boxLightGo.transform.localPosition = new Vector3(0f, 1.8f, 0f);
            var boxLight = boxLightGo.AddComponent<Light>();
            boxLight.type = LightType.Point;
            boxLight.color = catalog.EmergencyAmberColor;
            boxLight.range = 7f;
            boxLight.intensity = 2.4f;

            CoopSupplyBox supplyBox = boxGo.GetComponent<CoopSupplyBox>();
            supplyBox.ConfigureAnchors(supplyBoxAnchors, initialAnchorIndex: 0);
            supplyBox.ConfigureVisuals(lidPivotGo.transform, previewPivotGo.transform, boxLight, beamRenderer);
            EditorUtility.SetDirty(supplyBox);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = "Anchor_MysterySupplyBox",
                Category = PolygonSwapAnchorCategory.SupplyBox,
                TargetTransform = boxGo.transform,
                ZoneIndex = 5,
                GridPositionMeters = anchorDefs[0].pos,
                GridExtentsMeters = new Vector3(2.2f, 1.1f, 1.1f),
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "SupplyBoxPrefab"
            });

            // Exfil Radio (1) in Zone 4 at (+18, 0, +40) so 15m ExfilPad fits cleanly inside Zone 4
            GameObject exfilGo = CreateBottomPivotInteractable<CoopExfilRadio>(
                "ExfilRadioBeacon",
                interactablesRoot.transform,
                new Vector3(18f, 0f, 40f),
                new Vector3(0.9f, 1.5f, 0.9f),
                exfilMat);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = "Anchor_ExfilRadioBeacon",
                Category = PolygonSwapAnchorCategory.ExfilRadio,
                TargetTransform = exfilGo.transform,
                ZoneIndex = 4,
                GridPositionMeters = new Vector3(18f, 0f, 40f),
                GridExtentsMeters = new Vector3(0.9f, 1.5f, 0.9f),
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "ExfilRadioPrefab"
            });

            // Player FPS Rig (New Input System ONLY) in Zone 0 Start Outpost
            CoopPlayerController playerCtrl = CreatePlayerRig(
                new Vector3(-36f, 0.05f, 0f),
                Quaternion.Euler(0f, 90f, 0f),
                coopAudioCatalog,
                catalog,
                out Transform visualCamRoot,
                out Camera mainCam,
                out Light flashlight,
                out Transform weaponHolder,
                out CoopFirstPersonWeaponGrip weaponGrip,
                out CoopViewModelCameraRig vmCamRig,
                out CoopPlayerPredictionController predictionCtrl,
                out CoopPriorityAudioDirector priorityAudioDirector,
                out CoopWeaponAudioPresenter weaponAudioPresenter,
                out CoopFootstepAudioPresenter footstepAudioPresenter,
                out CoopCombatAudioBridge audioBridge,
                out CoopVfxPoolManager vfxPoolManager,
                out CoopAmmoModProcessor ammoModProcessor,
                out CoopOverclockUiOverlay overclockOverlay,
                out CoopInteractionSensor interactionSensor);

            // Match Controller & Supporting Systems
            var matchGo = new GameObject("CoopZombieMatchController");
            var matchCtrl = matchGo.AddComponent<CoopZombieMatchController>();
            matchGo.AddComponent<CoopSnapshotBroadcaster>();
            matchGo.AddComponent<CoopSnapshotReceiver>();
            matchGo.AddComponent<CoopWeaponNetworkBridge>();
            matchGo.AddComponent<CoopRemotePlayerManager>();
            matchGo.AddComponent<CoopZombiePoolManager>();
            matchGo.AddComponent<CoopMppmSessionBootstrapper>();
            matchCtrl.ConfigureSceneReferences(catalog, floodlights.ToArray(), powerSignifier, playerCtrl);
            var spawnDirector = matchGo.AddComponent<CoopWaveSpawnDirector>();
            spawnDirector.ConfigureAuthority(isHost: true);
            matchGo.AddComponent<CoopGameplayNoiseBridge>();
            var severedLimbPool = matchGo.AddComponent<CoopSeveredLimbPool>();
            BindSerializedReference(severedLimbPool, "_themeCatalog", catalog);
            matchGo.AddComponent<CoopPowerUpManager>();
            var hud = matchGo.AddComponent<CoopZombiesHud>();
            var hitmarkerPresenter = matchGo.AddComponent<CoopHitmarkerPresenter>();

            playerCtrl.ConfigureHitmarkerPresenter(hitmarkerPresenter);
            BindPlayerControllerReferences(playerCtrl, visualCamRoot, mainCam, flashlight, weaponHolder, weaponGrip, vmCamRig, hitmarkerPresenter, predictionCtrl);
            ammoModProcessor.Configure(matchCtrl, playerCtrl, vfxPoolManager, priorityAudioDirector);
            overclockOverlay.Configure(matchCtrl, playerCtrl);
            interactionSensor.Initialize(matchCtrl, playerCtrl, overclockOverlay);
            hud.ConfigureReferences(matchCtrl, playerCtrl, hitmarkerPresenter);
            BindHudReferences(hud, matchCtrl, playerCtrl, hitmarkerPresenter);

            AssertAudioCatalogBound(priorityAudioDirector, "CoopPriorityAudioDirector");
            AssertAudioCatalogBound(weaponAudioPresenter, "CoopWeaponAudioPresenter");
            AssertAudioCatalogBound(footstepAudioPresenter, "CoopFootstepAudioPresenter");

            if (catalog.NetworkBootstrapPrefab != null)
            {
                var bootstrapGo = PrefabUtility.InstantiatePrefab(catalog.NetworkBootstrapPrefab) as GameObject;
                if (bootstrapGo != null)
                    bootstrapGo.name = "CoopNetworkBootstrap";
            }

            // WP-03: 3 Relay Quest Nodes positioned cleanly across Zone 1, Zone 2, Zone 5
            CoopRelayQuestController relayCtrl = CoopS031RelayAuthoringMenu.EnsureRelayQuestInCurrentScene(catalog, interactablesRoot.transform, matchCtrl);
            var relayPlacementSpecs = new (int zoneIdx, string zoneLabel, Vector3 pos)[]
            {
                (1, "North Depot", new Vector3(-38f, 0f, 36f)),
                (2, "South Gas", new Vector3(-38f, 0f, -36f)),
                (5, "Sublevel Bunker", new Vector3(38f, 0f, -40f))
            };
            var relayAnchorTransforms = new Transform[BalanceCatalog.AshCreekRelayNodeCount];
            if (relayCtrl != null && relayCtrl.Nodes != null)
            {
                for (int i = 0; i < relayCtrl.Nodes.Length && i < relayPlacementSpecs.Length; i++)
                {
                    CoopRelayNodeInteractable node = relayCtrl.Nodes[i];
                    if (node == null) continue;
                    var rp = relayPlacementSpecs[i];
                    node.transform.SetPositionAndRotation(rp.pos, Quaternion.identity);
                    Transform consoleT = node.transform.Find("RelayConsoleCore");
                    Transform beamT = node.transform.Find("RelaySkyBeam");
                    Transform ringT = node.transform.Find("DefenseRing");
                    Transform lightT = node.transform.Find("StatusBeaconLight");
                    node.Configure(
                        i,
                        rp.zoneLabel,
                        BalanceCatalog.RelayDefenseRadiusMeters,
                        relayCtrl,
                        consoleT != null ? consoleT.GetComponent<Renderer>() : node.GetComponentInChildren<Renderer>(),
                        beamT != null ? beamT.GetComponent<Renderer>() : null,
                        ringT != null ? ringT.GetComponent<LineRenderer>() : null,
                        lightT != null ? lightT.GetComponent<Light>() : null);
                    EditorUtility.SetDirty(node);
                    relayAnchorTransforms[i] = node.transform;
                    swapAnchors.Add(new ArenaPolygonSwapAnchor
                    {
                        AnchorId = $"Anchor_RelayNode_{i}",
                        Category = PolygonSwapAnchorCategory.RelayNode,
                        TargetTransform = node.transform,
                        ZoneIndex = rp.zoneIdx,
                        GridPositionMeters = rp.pos,
                        GridExtentsMeters = new Vector3(1.1f, 2.5f, 1.1f),
                        UsesBottomCenterPivot = true,
                        CatalogSlotKey = "RelayNodePrefab"
                    });
                }
            }

            // Wire S032 Exfil Pad around Zone 4 ExfilRadioBeacon (+18, 0, +40) & S033 URP Lighting Rig
            int exfilErr = 0;
            CoopS032ExfilAuthoringMenu.EnsureExfilSiegeInCurrentScene(
                catalog,
                interactablesRoot.transform,
                matchCtrl,
                relayCtrl,
                out _,
                out _,
                out _,
                ref exfilErr);
            if (exfilErr > 0)
                throw new InvalidOperationException($"[S039] Exfil authoring failed with {exfilErr} error(s).");

            UnityEngine.Rendering.VolumeProfile[] lightingProfiles = CoopS033LightingAuthoringMenu.GenerateOrUpdateVolumeProfiles();
            CoopS033LightingAuthoringMenu.WireCurrentSceneLighting(lightingProfiles);

            // Wire ArenaTopologyDescriptor (WP-01, WP-06)
            var zoneDefinitions = new ArenaZoneDefinition[]
            {
                new ArenaZoneDefinition
                {
                    ZoneId = 0, ZoneKey = BalanceCatalog.AshCreekZone0Id, ZoneNameKey = "Start Outpost", StartsUnlocked = true,
                    BoundsCenter = new Vector3(-38f, 0f, 0f), BoundsSize = new Vector3(36f, 4f, 32f),
                    ConnectedZoneIds = new[] { 1, 2 },
                    ZombieSpawnNodes = zoneSpawns[0].ToArray(),
                    WindowBarricades = zoneWindows[0].ToArray()
                },
                new ArenaZoneDefinition
                {
                    ZoneId = 1, ZoneKey = BalanceCatalog.AshCreekZone1Id, ZoneNameKey = "North Depot & Market", StartsUnlocked = false,
                    BoundsCenter = new Vector3(-38f, 0f, 36f), BoundsSize = new Vector3(36f, 4f, 40f),
                    ConnectedZoneIds = new[] { 0, 3, 4 },
                    ZombieSpawnNodes = zoneSpawns[1].ToArray(),
                    WindowBarricades = zoneWindows[1].ToArray()
                },
                new ArenaZoneDefinition
                {
                    ZoneId = 2, ZoneKey = BalanceCatalog.AshCreekZone2Id, ZoneNameKey = "South Gas & Garage", StartsUnlocked = false,
                    BoundsCenter = new Vector3(-38f, 0f, -36f), BoundsSize = new Vector3(36f, 4f, 40f),
                    ConnectedZoneIds = new[] { 0, 3, 5 },
                    ZombieSpawnNodes = zoneSpawns[2].ToArray(),
                    WindowBarricades = zoneWindows[2].ToArray()
                },
                new ArenaZoneDefinition
                {
                    ZoneId = 3, ZoneKey = BalanceCatalog.AshCreekZone3Id, ZoneNameKey = "Central Power Courtyard", StartsUnlocked = false,
                    BoundsCenter = new Vector3(18f, 0f, 0f), BoundsSize = new Vector3(76f, 4f, 48f),
                    ConnectedZoneIds = new[] { 1, 2, 4, 5 },
                    ZombieSpawnNodes = zoneSpawns[3].ToArray(),
                    WindowBarricades = zoneWindows[3].ToArray()
                },
                new ArenaZoneDefinition
                {
                    ZoneId = 4, ZoneKey = BalanceCatalog.AshCreekZone4Id, ZoneNameKey = "North Relay & Exfil Pad", StartsUnlocked = false,
                    BoundsCenter = new Vector3(18f, 0f, 40f), BoundsSize = new Vector3(76f, 4f, 32f),
                    ConnectedZoneIds = new[] { 3, 1 },
                    ZombieSpawnNodes = zoneSpawns[4].ToArray(),
                    WindowBarricades = zoneWindows[4].ToArray()
                },
                new ArenaZoneDefinition
                {
                    ZoneId = 5, ZoneKey = BalanceCatalog.AshCreekZone5Id, ZoneNameKey = "Sublevel Signal Bunker", StartsUnlocked = false,
                    BoundsCenter = new Vector3(18f, 0f, -40f), BoundsSize = new Vector3(76f, 4f, 32f),
                    ConnectedZoneIds = new[] { 3, 2 },
                    ZombieSpawnNodes = zoneSpawns[5].ToArray(),
                    WindowBarricades = zoneWindows[5].ToArray()
                }
            };

            var kitingRings = new ArenaKitingRingDefinition[]
            {
                new ArenaKitingRingDefinition
                {
                    RingId = "ring_central_power_courtyard",
                    ZoneId = 3,
                    Center = new Vector3(18f, 0f, 0f),
                    DiameterMeters = 18.0f,
                    InnerIslandRadiusMeters = 2.6f
                }
            };

            var descriptorGo = new GameObject("ArenaTopologyDescriptor");
            var descriptor = descriptorGo.AddComponent<ArenaTopologyDescriptor>();
            descriptor.Configure(
                BalanceCatalog.AshCreekMapId,
                BalanceCatalog.AshCreekArenaExtentMeters,
                BalanceCatalog.AshCreekMinCorridorWidthMeters,
                catalog,
                zoneDefinitions,
                corridors.ToArray(),
                kitingRings,
                supplyBoxAnchorTransforms,
                relayAnchorTransforms,
                swapAnchors.ToArray());
            EditorUtility.SetDirty(descriptor);

            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            RegisterArenaSceneInBuildSettings(ArenaScenePath);
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        public static TopologyAuditReport AuditActiveSceneAndReturnReport()
        {
            var report = new TopologyAuditReport();
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid())
            {
                report.Failures.Add("Active scene is invalid.");
                return report;
            }

            // 1. Missing Scripts & URP Shader Check
            GameObject[] roots = activeScene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                report.MissingScriptCount += CountMissingScriptsRecursive(roots[i]);
                report.NonUrpMaterialCount += CountNonUrpMaterialsRecursive(roots[i], report.Failures);
            }
            if (report.MissingScriptCount > 0)
                report.Failures.Add($"Detected {report.MissingScriptCount} missing script component(s) in {activeScene.name}.");

            // 2. Descriptor & BalanceCatalog Checks
            ArenaTopologyDescriptor descriptor = Object.FindAnyObjectByType<ArenaTopologyDescriptor>();
            if (descriptor == null)
            {
                report.Failures.Add("Missing ArenaTopologyDescriptor in active scene.");
                return report;
            }

            report.MapId = descriptor.MapId;
            if (!string.Equals(descriptor.MapId, BalanceCatalog.AshCreekMapId, StringComparison.Ordinal))
                report.Failures.Add($"Expected MapId '{BalanceCatalog.AshCreekMapId}', found '{descriptor.MapId}'.");
            if (descriptor.ArenaExtentMeters < BalanceCatalog.AshCreekArenaExtentMeters - 0.01f)
                report.Failures.Add($"ArenaExtentMeters {descriptor.ArenaExtentMeters:F2}m < {BalanceCatalog.AshCreekArenaExtentMeters:F2}m.");
            if (descriptor.ThemeCatalog == null)
                report.Failures.Add("ArenaTopologyDescriptor.ThemeCatalog is null.");

            // 3. Zone Connectivity & Zero Dead Ends (BFS + 2-Edge-Connectivity Bridge Check)
            report.ZoneCount = descriptor.Zones != null ? descriptor.Zones.Length : 0;
            if (report.ZoneCount != BalanceCatalog.AshCreekZoneCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekZoneCount} zones, found {report.ZoneCount}.");

            var adjacency = BuildZoneAdjacency(descriptor);
            report.ReachableZoneCount = CountReachableZones(adjacency, 0, skipEdgeA: -1, skipEdgeB: -1);
            if (report.ReachableZoneCount != report.ZoneCount)
                report.Failures.Add($"Only {report.ReachableZoneCount}/{report.ZoneCount} zones reachable from Zone 0.");

            for (int z = 0; z < report.ZoneCount; z++)
            {
                int deg = adjacency.TryGetValue(z, out List<int> neighbors) ? neighbors.Count : 0;
                if (deg < 2)
                {
                    report.DeadEndZoneCount++;
                    report.Failures.Add($"Zone {z} is a dead end (degree {deg} < 2).");
                }
            }

            if (descriptor.Corridors != null)
            {
                for (int c = 0; c < descriptor.Corridors.Length; c++)
                {
                    ArenaCorridorDefinition cor = descriptor.Corridors[c];
                    int reachableWithoutEdge = CountReachableZones(adjacency, 0, cor.FromZoneId, cor.ToZoneId);
                    if (reachableWithoutEdge < report.ZoneCount)
                    {
                        report.SingleBridgeCount++;
                        report.Failures.Add($"Corridor '{cor.CorridorId}' ({cor.FromZoneId}<->{cor.ToZoneId}) is a single-edge bridge (dead-end risk).");
                    }
                }
            }

            // 4. Corridor Width >= 4.5m & Courtyard Kiting Ring >= 14.0m (Descriptor + Physics Geometry)
            float minCorridor = float.MaxValue;
            if (descriptor.Corridors != null && descriptor.Corridors.Length > 0)
            {
                for (int c = 0; c < descriptor.Corridors.Length; c++)
                {
                    ArenaCorridorDefinition cor = descriptor.Corridors[c];
                    float measuredWidth = MeasurePhysicalDoorwayClearance(cor);
                    float effectiveWidth = Mathf.Min(cor.WidthMeters, measuredWidth);
                    if (effectiveWidth < minCorridor)
                        minCorridor = effectiveWidth;

                    if (effectiveWidth < BalanceCatalog.AshCreekMinCorridorWidthMeters - 0.05f)
                        report.Failures.Add($"Corridor '{cor.CorridorId}' width {effectiveWidth:F2}m < {BalanceCatalog.AshCreekMinCorridorWidthMeters:F2}m.");
                }
            }
            else
            {
                minCorridor = 0f;
                report.Failures.Add("No corridors defined on ArenaTopologyDescriptor.");
            }
            report.MinCorridorWidthMeters = minCorridor == float.MaxValue ? 0f : minCorridor;

            float bestRingDiameter = 0f;
            if (descriptor.KitingRings != null)
            {
                for (int r = 0; r < descriptor.KitingRings.Length; r++)
                {
                    ArenaKitingRingDefinition ring = descriptor.KitingRings[r];
                    if (ring.DiameterMeters > bestRingDiameter)
                        bestRingDiameter = ring.DiameterMeters;
                }
            }
            report.CourtyardKitingRingDiameterMeters = bestRingDiameter;
            if (bestRingDiameter < BalanceCatalog.AshCreekMinKitingRingDiameterMeters - 0.01f)
                report.Failures.Add($"Central Power Courtyard kiting ring diameter {bestRingDiameter:F2}m < {BalanceCatalog.AshCreekMinKitingRingDiameterMeters:F2}m.");

            // 5. Exact Scene Entity Counts & Interactable Layer/Collider Checks
            CoopBarricadeWindow[] windows = Object.FindObjectsByType<CoopBarricadeWindow>();
            CoopZombieSpawnPoint[] spawns = Object.FindObjectsByType<CoopZombieSpawnPoint>();
            CoopZoneDoor[] doors = Object.FindObjectsByType<CoopZoneDoor>();
            CoopArenaTrapInteractable[] traps = Object.FindObjectsByType<CoopArenaTrapInteractable>();
            CoopPowerGenerator[] generators = Object.FindObjectsByType<CoopPowerGenerator>();
            CoopPerkMachine[] perks = Object.FindObjectsByType<CoopPerkMachine>();
            CoopOverclockBench[] overclocks = Object.FindObjectsByType<CoopOverclockBench>();
            CoopSupplyBoxAnchor[] boxAnchors = Object.FindObjectsByType<CoopSupplyBoxAnchor>();
            CoopSupplyBox[] supplyBoxes = Object.FindObjectsByType<CoopSupplyBox>();
            CoopRelayNodeInteractable[] relays = Object.FindObjectsByType<CoopRelayNodeInteractable>();
            CoopExfilRadio[] exfils = Object.FindObjectsByType<CoopExfilRadio>();

            report.WindowCount = windows.Length;
            report.SpawnPointCount = spawns.Length;
            report.ZoneDoorCount = descriptor.GetZoneDoorCount();
            report.ShortcutCount = descriptor.GetShortcutCount();
            report.ElectricTrapCount = traps.Length;
            report.PowerGeneratorCount = generators.Length;
            report.PerkPedestalCount = perks.Length;
            report.OverclockStationCount = overclocks.Length;
            report.SupplyBoxAnchorCount = boxAnchors.Length;
            report.RelayNodeCount = relays.Length;
            report.ExfilRadioCount = exfils.Length;

            if (windows.Length != BalanceCatalog.AshCreekBarricadeWindowCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekBarricadeWindowCount} Barricaded Windows, found {windows.Length}.");
            if (spawns.Length != BalanceCatalog.AshCreekBarricadeWindowCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekBarricadeWindowCount} Zombie Spawn Points, found {spawns.Length}.");
            if (doors.Length != BalanceCatalog.AshCreekZoneDoorCount + BalanceCatalog.AshCreekShortcutCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekZoneDoorCount + BalanceCatalog.AshCreekShortcutCount} CoopZoneDoor components (6 doors + 2 shortcuts), found {doors.Length}.");
            if (report.ZoneDoorCount != BalanceCatalog.AshCreekZoneDoorCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekZoneDoorCount} Zone Doors in descriptor, found {report.ZoneDoorCount}.");
            if (report.ShortcutCount != BalanceCatalog.AshCreekShortcutCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekShortcutCount} Shortcuts in descriptor, found {report.ShortcutCount}.");
            if (traps.Length != BalanceCatalog.AshCreekElectricTrapCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekElectricTrapCount} Electric Trap, found {traps.Length}.");
            if (generators.Length != BalanceCatalog.AshCreekPowerGeneratorCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekPowerGeneratorCount} Power Generator, found {generators.Length}.");
            if (perks.Length != BalanceCatalog.AshCreekPerkPedestalCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekPerkPedestalCount} Perk Pedestals, found {perks.Length}.");

            int perkMask = 0;
            for (int i = 0; i < perks.Length; i++)
            {
                if (perks[i] != null)
                    perkMask |= 1 << (int)perks[i].PerkType;
            }
            int distinctPerks = 0;
            for (int b = 0; b < 6; b++)
            {
                if ((perkMask & (1 << b)) != 0)
                    distinctPerks++;
            }
            report.DistinctPerkTypeCount = distinctPerks;
            if (distinctPerks != BalanceCatalog.AshCreekPerkPedestalCount)
                report.Failures.Add($"Expected all 6 distinct PerkTypes, found {distinctPerks}.");

            if (overclocks.Length != BalanceCatalog.AshCreekOverclockStationCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekOverclockStationCount} Overclock Station, found {overclocks.Length}.");
            if (boxAnchors.Length != BalanceCatalog.AshCreekSupplyBoxAnchorCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekSupplyBoxAnchorCount} Mystery Box Anchors, found {boxAnchors.Length}.");
            if (supplyBoxes.Length != 1)
                report.Failures.Add($"Expected 1 CoopSupplyBox, found {supplyBoxes.Length}.");
            if (relays.Length != BalanceCatalog.AshCreekRelayNodeCount)
                report.Failures.Add($"Expected {BalanceCatalog.AshCreekRelayNodeCount} Relay Nodes, found {relays.Length}.");
            if (exfils.Length != 1)
                report.Failures.Add($"Expected 1 Exfil Radio, found {exfils.Length}.");

            CoopInteractable[] allInteractables = Object.FindObjectsByType<CoopInteractable>();
            for (int i = 0; i < allInteractables.Length; i++)
            {
                CoopInteractable inter = allInteractables[i];
                if (inter == null) continue;
                Collider col = inter.GetComponentInChildren<Collider>();
                if (col == null || !col.enabled)
                    report.Failures.Add($"Interactable '{inter.name}' lacks an enabled Collider.");
                else if (col.gameObject.layer == 2 || col.gameObject.layer == CoopWeaponViewModelRig.ViewModelLayer)
                    report.Failures.Add($"Interactable '{inter.name}' Collider is on non-interactable layer {col.gameObject.layer}.");
            }

            // 6. Baked NavMesh & 40-Zombie All-Loop Navigation Verification (WP-05)
            VerifyNavMeshAndLoopPaths(descriptor, doors, windows, spawns, report);

            // 7. CoopPolygonThemeCatalog Swap Anchor Verification (WP-06)
            VerifyPolygonSwapAnchors(descriptor, report);

            report.Passed = report.Failures.Count == 0;
            return report;
        }

        private static void VerifyNavMeshAndLoopPaths(
            ArenaTopologyDescriptor descriptor,
            CoopZoneDoor[] doors,
            CoopBarricadeWindow[] windows,
            CoopZombieSpawnPoint[] spawns,
            TopologyAuditReport report)
        {
            NavMeshSurface navSurface = Object.FindAnyObjectByType<NavMeshSurface>();
            if (navSurface == null || navSurface.navMeshData == null)
            {
                report.Failures.Add("No baked NavMeshSurface / navMeshData found in active scene.");
                return;
            }

            // Temporarily disable door NavMeshObstacles to verify full open-door 6-zone loop continuity,
            // then restore exact obstacle states in finally.
            var obstacles = new List<NavMeshObstacle>(doors.Length);
            var prevEnabled = new List<bool>(doors.Length);
            var prevCarving = new List<bool>(doors.Length);
            try
            {
                for (int i = 0; i < doors.Length; i++)
                {
                    NavMeshObstacle obs = doors[i] != null ? doors[i].NavMeshObstacle : null;
                    if (obs != null)
                    {
                        obstacles.Add(obs);
                        prevEnabled.Add(obs.enabled);
                        prevCarving.Add(obs.carving);
                        obs.carving = false;
                        obs.enabled = false;
                    }
                }

                // Verify all 22 exterior spawn points reach their assigned window exterior point
                var path = new NavMeshPath();
                for (int i = 0; i < spawns.Length; i++)
                {
                    CoopZombieSpawnPoint sp = spawns[i];
                    if (sp == null || sp.Barricade == null)
                    {
                        report.Failures.Add($"SpawnPoint[{i}] missing Barricade reference.");
                        continue;
                    }

                    if (!NavMesh.SamplePosition(sp.transform.position, out NavMeshHit spHit, 2.0f, NavMesh.AllAreas))
                    {
                        report.Failures.Add($"SpawnPoint '{sp.name}' at {sp.transform.position} is not on NavMesh.");
                        continue;
                    }

                    if (!NavMesh.SamplePosition(sp.Barricade.ExteriorPosition, out NavMeshHit extHit, 2.0f, NavMesh.AllAreas))
                    {
                        report.Failures.Add($"Window '{sp.Barricade.name}' ExteriorPosition {sp.Barricade.ExteriorPosition} is not on NavMesh.");
                        continue;
                    }

                    if (!NavMesh.SamplePosition(sp.Barricade.InteriorPosition, out _, 2.0f, NavMesh.AllAreas))
                    {
                        report.Failures.Add($"Window '{sp.Barricade.name}' InteriorPosition {sp.Barricade.InteriorPosition} is not on NavMesh.");
                        continue;
                    }

                    if (!NavMesh.CalculatePath(spHit.position, extHit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                        report.Failures.Add($"SpawnPoint '{sp.name}' cannot complete NavMesh path to window exterior ({path.status}).");
                }

                // Verify Central Power Courtyard kiting ring perimeter (>= 14m) has unobstructed NavMesh around full 360 deg
                if (descriptor.KitingRings != null && descriptor.KitingRings.Length > 0)
                {
                    ArenaKitingRingDefinition ring = descriptor.KitingRings[0];
                    float testRadius = ring.DiameterMeters * 0.5f;
                    Vector3 prevRingPt = Vector3.zero;
                    for (int s = 0; s <= 16; s++)
                    {
                        float angle = (s % 16) * (Mathf.PI * 2f / 16f);
                        Vector3 probe = ring.Center + new Vector3(Mathf.Cos(angle) * testRadius, 0f, Mathf.Sin(angle) * testRadius);
                        if (!NavMesh.SamplePosition(probe, out NavMeshHit ringHit, 1.5f, NavMesh.AllAreas))
                        {
                            report.Failures.Add($"Courtyard kiting ring probe {s} at {probe} failed NavMesh.SamplePosition.");
                            break;
                        }
                        if (s > 0 && (!NavMesh.CalculatePath(prevRingPt, ringHit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete))
                            report.Failures.Add($"Courtyard kiting ring segment {s - 1}->{s} failed PathComplete.");
                        prevRingPt = ringHit.position;
                    }
                }

                // Verify all 40 active zombie agents' loop traversal paths across all 6 zones & shortcuts
                Vector3[] zoneCenters = new Vector3[descriptor.Zones.Length];
                for (int z = 0; z < descriptor.Zones.Length; z++)
                {
                    if (!NavMesh.SamplePosition(descriptor.Zones[z].BoundsCenter, out NavMeshHit zHit, 4.0f, NavMesh.AllAreas))
                        report.Failures.Add($"Zone {z} center {descriptor.Zones[z].BoundsCenter} failed NavMesh.SamplePosition.");
                    else
                        zoneCenters[z] = zHit.position;
                }

                var loopWaypoints = new[]
                {
                    (0, 1), (1, 3), (3, 4), (4, 1), (1, 0),
                    (0, 2), (2, 3), (3, 5), (5, 2), (2, 0),
                    (3, 1), (3, 2), (4, 3), (5, 3)
                };

                const int totalSimulatedZombies = WaveDirectorDomain.MaxActiveCap; // 40 active zombies
                report.NavMeshLoopChecksTotal = totalSimulatedZombies;
                int passed = 0;
                for (int i = 0; i < totalSimulatedZombies; i++)
                {
                    CoopBarricadeWindow startWin = windows[i % windows.Length];
                    var leg = loopWaypoints[i % loopWaypoints.Length];
                    Vector3 startPos = startWin.InteriorPosition;
                    Vector3 targetPos = zoneCenters[leg.Item2];
                    Vector3 loopBackPos = zoneCenters[leg.Item1];

                    bool okA = NavMesh.SamplePosition(startPos, out NavMeshHit sHit, 2.0f, NavMesh.AllAreas)
                        && NavMesh.CalculatePath(sHit.position, targetPos, NavMesh.AllAreas, path)
                        && path.status == NavMeshPathStatus.PathComplete;
                    bool okB = okA
                        && NavMesh.CalculatePath(targetPos, loopBackPos, NavMesh.AllAreas, path)
                        && path.status == NavMeshPathStatus.PathComplete;

                    if (okB)
                        passed++;
                    else
                        report.Failures.Add($"Simulated Zombie[{i}] loop path failed ({leg.Item1}->{leg.Item2}).");
                }
                report.NavMeshLoopChecksPassed = passed;
            }
            finally
            {
                for (int i = 0; i < obstacles.Count; i++)
                {
                    obstacles[i].enabled = prevEnabled[i];
                    obstacles[i].carving = prevCarving[i];
                }
            }
        }

        private static void VerifyPolygonSwapAnchors(ArenaTopologyDescriptor descriptor, TopologyAuditReport report)
        {
            CoopPolygonThemeCatalog catalog = descriptor.ThemeCatalog;
            if (catalog == null)
                return;

            if (catalog.BarricadePlankPrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.BarricadePlankPrefab is null.");
            if (catalog.SupplyBoxPrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.SupplyBoxPrefab is null.");
            if (catalog.PowerGeneratorPrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.PowerGeneratorPrefab is null.");
            if (catalog.OverclockBenchPrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.OverclockBenchPrefab is null.");
            if (catalog.PerkMachinePrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.PerkMachinePrefab is null.");
            if (catalog.WallBuyFramePrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.WallBuyFramePrefab is null.");
            if (catalog.ExfilRadioPrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.ExfilRadioPrefab is null.");
            if (catalog.RelayNodePrefab == null) report.Failures.Add("CoopPolygonThemeCatalog.RelayNodePrefab is null.");

            ArenaPolygonSwapAnchor[] anchors = descriptor.SwapAnchors;
            report.SwapAnchorCount = anchors != null ? anchors.Length : 0;
            if (report.SwapAnchorCount < 40)
            {
                report.Failures.Add($"Expected >= 40 SwapAnchors tagged in ArenaTopologyDescriptor, found {report.SwapAnchorCount}.");
                return;
            }

            for (int i = 0; i < anchors.Length; i++)
            {
                if (anchors[i].TargetTransform == null)
                    report.Failures.Add($"SwapAnchor '{anchors[i].AnchorId}' has null TargetTransform.");
                if (!anchors[i].UsesBottomCenterPivot)
                    report.Failures.Add($"SwapAnchor '{anchors[i].AnchorId}' does not enforce UsesBottomCenterPivot.");
            }
        }

        private static float MeasurePhysicalDoorwayClearance(ArenaCorridorDefinition corridor)
        {
            if (corridor.DoorComponent == null)
                return corridor.WidthMeters;

            Vector3 dir = corridor.EndPoint - corridor.StartPoint;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f)
                return corridor.WidthMeters;

            Vector3 forward = dir.normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            Vector3 center = corridor.DoorComponent.transform.position + Vector3.up * 1.8f;

            float halfRight = ProbeClearHalfWidth(center, right, corridor.DoorComponent.transform);
            float halfLeft = ProbeClearHalfWidth(center, -right, corridor.DoorComponent.transform);
            return halfRight + halfLeft;
        }

        private static float ProbeClearHalfWidth(Vector3 origin, Vector3 dir, Transform ignoredDoorRoot)
        {
            const float maxProbe = 6.0f;
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, maxProbe, ~0, QueryTriggerInteraction.Ignore);
            float nearest = maxProbe;
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform == ignoredDoorRoot || col.transform.IsChildOf(ignoredDoorRoot))
                    continue;
                if (hits[i].distance < nearest)
                    nearest = hits[i].distance;
            }
            return nearest;
        }

        private static Dictionary<int, List<int>> BuildZoneAdjacency(ArenaTopologyDescriptor descriptor)
        {
            var adj = new Dictionary<int, List<int>>(BalanceCatalog.AshCreekZoneCount);
            if (descriptor.Zones != null)
            {
                for (int i = 0; i < descriptor.Zones.Length; i++)
                    adj[descriptor.Zones[i].ZoneId] = new List<int>(4);
            }

            if (descriptor.Corridors != null)
            {
                for (int i = 0; i < descriptor.Corridors.Length; i++)
                {
                    ArenaCorridorDefinition c = descriptor.Corridors[i];
                    if (!adj.ContainsKey(c.FromZoneId)) adj[c.FromZoneId] = new List<int>(4);
                    if (!adj.ContainsKey(c.ToZoneId)) adj[c.ToZoneId] = new List<int>(4);
                    if (!adj[c.FromZoneId].Contains(c.ToZoneId)) adj[c.FromZoneId].Add(c.ToZoneId);
                    if (!adj[c.ToZoneId].Contains(c.FromZoneId)) adj[c.ToZoneId].Add(c.FromZoneId);
                }
            }
            return adj;
        }

        private static int CountReachableZones(Dictionary<int, List<int>> adj, int startZone, int skipEdgeA, int skipEdgeB)
        {
            if (!adj.ContainsKey(startZone))
                return 0;

            var visited = new HashSet<int>();
            var queue = new Queue<int>();
            visited.Add(startZone);
            queue.Enqueue(startZone);

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                List<int> neighbors = adj[cur];
                for (int i = 0; i < neighbors.Count; i++)
                {
                    int next = neighbors[i];
                    if ((cur == skipEdgeA && next == skipEdgeB) || (cur == skipEdgeB && next == skipEdgeA))
                        continue;
                    if (visited.Add(next))
                        queue.Enqueue(next);
                }
            }

            return visited.Count;
        }

        private static string FormatReport(TopologyAuditReport r)
        {
            var sb = new StringBuilder(512);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "[S039][TopologyAudit] {0} | MapId={1} | Zones={2} (Reachable={3}, DeadEnds={4}, Bridges={5}) | MinCorridor={6:F2}m | CourtyardRing={7:F2}m\n" +
                "  Counts: Windows={8}, Spawns={9}, ZoneDoors={10}, Shortcuts={11}, ElectricTrap={12}, PowerGen={13}, Perks={14} ({15} distinct), Overclock={16}, BoxAnchors={17}, Relays={18}, Exfil={19}\n" +
                "  NavMesh40Loops={20}/{21} | SwapAnchors={22} | NonUrpMaterials={23} | MissingScripts={24}",
                r.Passed ? "PASS" : "FAIL",
                r.MapId,
                r.ZoneCount, r.ReachableZoneCount, r.DeadEndZoneCount, r.SingleBridgeCount,
                r.MinCorridorWidthMeters, r.CourtyardKitingRingDiameterMeters,
                r.WindowCount, r.SpawnPointCount, r.ZoneDoorCount, r.ShortcutCount,
                r.ElectricTrapCount, r.PowerGeneratorCount, r.PerkPedestalCount, r.DistinctPerkTypeCount,
                r.OverclockStationCount, r.SupplyBoxAnchorCount, r.RelayNodeCount, r.ExfilRadioCount,
                r.NavMeshLoopChecksPassed, r.NavMeshLoopChecksTotal,
                r.SwapAnchorCount, r.NonUrpMaterialCount, r.MissingScriptCount);

            for (int i = 0; i < r.Failures.Count; i++)
                sb.Append("\n  - FAIL: ").Append(r.Failures[i]);
            return sb.ToString();
        }

        private static void BuildAndBindStationSwapPrefabs(CoopPolygonThemeCatalog catalog)
        {
            Material plankMat = GetOrCreateLitMaterial("LP_PlankWood", catalog.WoodPlankColor, 0.10f);
            Material metalMat = GetOrCreateLitMaterial("LP_Metal", catalog.MetalAccentColor, 0.42f);
            Material boxMat = GetOrCreateLitMaterial("LP_SupplyBox", new Color(0.24f, 0.32f, 0.20f), 0.22f, new Color(0.55f, 0.42f, 0.12f) * 0.35f);
            Material overclockMat = GetOrCreateLitMaterial("LP_Overclock", catalog.OverclockMagentaColor, 0.35f, catalog.OverclockMagentaColor * 0.8f);
            Material exfilMat = GetOrCreateLitMaterial("LP_Exfil", catalog.ExfilGreenColor, 0.30f, catalog.ExfilGreenColor * 0.7f);
            Material perkBaseMat = GetOrCreateLitMaterial("LP_Perk_VanguardRig", CoopPolygonThemeCatalog.GetPerkColor(PerkType.VanguardRig), 0.30f);

            catalog.BarricadePlankPrefab = SaveSculptedBarricadePlankPrefab(plankMat);
            catalog.SupplyBoxPrefab = SaveBottomPivotBoxPrefab("PF_SupplyBox", new Vector3(2.2f, 1.1f, 1.1f), boxMat, centeredY: false);
            catalog.PowerGeneratorPrefab = SaveBottomPivotBoxPrefab("PF_PowerGenerator", new Vector3(2.4f, 2.2f, 1.6f), metalMat, centeredY: false);
            catalog.OverclockBenchPrefab = SaveBottomPivotBoxPrefab("PF_OverclockBench", new Vector3(2.2f, 1.3f, 1.2f), overclockMat, centeredY: false);
            catalog.PerkMachinePrefab = SaveBottomPivotBoxPrefab("PF_PerkMachine", new Vector3(1.1f, 2.5f, 1.0f), perkBaseMat, centeredY: false);
            catalog.WallBuyFramePrefab = SaveBottomPivotBoxPrefab("PF_WallBuyFrame", new Vector3(1.5f, 0.8f, 0.15f), metalMat, centeredY: false);
            catalog.ExfilRadioPrefab = SaveBottomPivotBoxPrefab("PF_ExfilRadio", new Vector3(0.9f, 1.5f, 0.9f), exfilMat, centeredY: false);

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
        }

        public static GameObject RebuildBarricadePlankPrefabAndBindCatalog()
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            Color plankColor = catalog != null ? catalog.WoodPlankColor : new Color(0.42f, 0.28f, 0.16f, 1f);
            Material plankMat = GetOrCreateLitMaterial("LP_PlankWood", plankColor, 0.10f);
            GameObject prefab = SaveSculptedBarricadePlankPrefab(plankMat);
            if (catalog != null)
            {
                catalog.BarricadePlankPrefab = prefab;
                EditorUtility.SetDirty(catalog);
            }
            return prefab;
        }

        private static GameObject SaveSculptedBarricadePlankPrefab(Material woodMat)
        {
            string path = $"{StationsPrefabsDir}/PF_BarricadePlank.prefab";
            const string meshAssetPath = "Assets/LastSignal/Art/LowPolyArena/Meshes/M_BarricadePlank.asset";
            Mesh plankMesh = CoopS013ZombieAuthoringMenu.SaveOrUpdateMeshAsset(
                meshAssetPath,
                CoopProductionMeshFactory.BuildBarricadePlankMesh());

            Material nailMat = GetOrCreateLitMaterial("LP_BarricadeNailIron", new Color(0.18f, 0.19f, 0.21f, 1.0f), 0.38f);
            if (nailMat != null && nailMat.HasProperty("_Metallic"))
                nailMat.SetFloat("_Metallic", 0.78f);

            var root = new GameObject("PF_BarricadePlank");
            try
            {
                var meshGo = new GameObject("Mesh");
                meshGo.transform.SetParent(root.transform, false);
                meshGo.transform.localPosition = Vector3.zero;
                meshGo.transform.localScale = new Vector3(2.0f, 0.16f, 0.12f);

                MeshFilter mf = meshGo.AddComponent<MeshFilter>();
                mf.sharedMesh = plankMesh;

                MeshRenderer mr = meshGo.AddComponent<MeshRenderer>();
                mr.sharedMaterials = woodMat != null && nailMat != null
                    ? new[] { woodMat, nailMat }
                    : (woodMat != null ? new[] { woodMat } : Array.Empty<Material>());

                BoxCollider bc = meshGo.AddComponent<BoxCollider>();
                bc.size = Vector3.one;
                bc.center = Vector3.zero;

                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject SaveBottomPivotBoxPrefab(string prefabName, Vector3 size, Material mat, bool centeredY)
        {
            string path = $"{StationsPrefabsDir}/{prefabName}.prefab";
            var root = new GameObject(prefabName);
            try
            {
                GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mesh.name = "Mesh";
                mesh.transform.SetParent(root.transform, false);
                mesh.transform.localPosition = centeredY ? Vector3.zero : new Vector3(0f, size.y * 0.5f, 0f);
                mesh.transform.localScale = size;
                if (mat != null)
                    mesh.GetComponent<Renderer>().sharedMaterial = mat;
                return PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void CreateZoneFloorSlab(
            string name,
            Transform parent,
            Vector3 centerBottomPos,
            Vector3 size,
            Material mat,
            CoopSurfaceAudioTag surfaceTag,
            int zoneIdx,
            List<ArenaPolygonSwapAnchor> swapAnchors)
        {
            GameObject go = CreateBottomPivotBox(name, parent, centerBottomPos, size, mat, surfaceTag);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = $"Anchor_{name}",
                Category = PolygonSwapAnchorCategory.FloorSlab,
                TargetTransform = go.transform,
                ZoneIndex = zoneIdx,
                GridPositionMeters = centerBottomPos,
                GridExtentsMeters = size,
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "FloorSlab"
            });
        }

        private static void CreateCoverProp(
            string name,
            Transform parent,
            Vector3 centerBottomPos,
            Vector3 size,
            Material mat,
            CoopSurfaceAudioTag surfaceTag,
            int zoneIdx,
            List<ArenaPolygonSwapAnchor> swapAnchors)
        {
            GameObject go = CreateBottomPivotBox(name, parent, centerBottomPos, size, mat, surfaceTag);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = $"Anchor_{name}",
                Category = PolygonSwapAnchorCategory.CoverProp,
                TargetTransform = go.transform,
                ZoneIndex = zoneIdx,
                GridPositionMeters = centerBottomPos,
                GridExtentsMeters = size,
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "CoverProp"
            });
        }

        private static GameObject CreateBottomPivotBox(
            string name,
            Transform parent,
            Vector3 bottomCenterPos,
            Vector3 size,
            Material mat,
            CoopSurfaceAudioTag surfaceTag)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = bottomCenterPos;

            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "Mesh";
            cube.transform.SetParent(root.transform, false);
            cube.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);
            cube.transform.localScale = size;
            if (mat != null)
                cube.GetComponent<Renderer>().sharedMaterial = mat;
            SetAudioSurfaceTag(cube, surfaceTag);
            SetAudioSurfaceTag(root, surfaceTag);
            return root;
        }

        private static void CreateWallSegmentX(
            Transform parent,
            string name,
            float zCenter,
            float xStart,
            float xEnd,
            Material mat,
            int zoneIdx,
            List<ArenaPolygonSwapAnchor> swapAnchors)
        {
            float len = xEnd - xStart;
            if (len <= 0.01f) return;
            Vector3 pos = new Vector3(xStart + len * 0.5f, 0f, zCenter);
            Vector3 size = new Vector3(len, 4.0f, 1.0f);
            GameObject go = CreateBottomPivotBox(name, parent, pos, size, mat, CoopSurfaceAudioTag.Concrete);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = $"Anchor_{name}",
                Category = PolygonSwapAnchorCategory.DividerWall,
                TargetTransform = go.transform,
                ZoneIndex = zoneIdx,
                GridPositionMeters = pos,
                GridExtentsMeters = size,
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "DividerWall"
            });
        }

        private static void CreateWallSegmentZ(
            Transform parent,
            string name,
            float xCenter,
            float zStart,
            float zEnd,
            Material mat,
            int zoneIdx,
            List<ArenaPolygonSwapAnchor> swapAnchors)
        {
            float len = zEnd - zStart;
            if (len <= 0.01f) return;
            Vector3 pos = new Vector3(xCenter, 0f, zStart + len * 0.5f);
            Vector3 size = new Vector3(1.0f, 4.0f, len);
            GameObject go = CreateBottomPivotBox(name, parent, pos, size, mat, CoopSurfaceAudioTag.Concrete);
            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = $"Anchor_{name}",
                Category = PolygonSwapAnchorCategory.DividerWall,
                TargetTransform = go.transform,
                ZoneIndex = zoneIdx,
                GridPositionMeters = pos,
                GridExtentsMeters = size,
                UsesBottomCenterPivot = true,
                CatalogSlotKey = "DividerWall"
            });
        }

        private static void CreateWallAlongX(
            Transform parent,
            string wallName,
            float zCenter,
            float xStart,
            float xEnd,
            float[] windowCenters,
            Material mat,
            List<ArenaPolygonSwapAnchor> swapAnchors)
        {
            const float wallHeight = 4.0f;
            const float wallThickness = 1.0f;
            const float windowWidth = 2.2f;
            const float windowHalf = windowWidth * 0.5f;
            const float sillHeight = 0.45f;
            const float lintelBottom = 2.4f;
            const float lintelHeight = wallHeight - lintelBottom;

            float cursor = xStart;
            int segIndex = 1;
            for (int i = 0; i < windowCenters.Length; i++)
            {
                float c = windowCenters[i];
                float openStart = c - windowHalf;
                float openEnd = c + windowHalf;

                if (openStart - cursor > 0.01f)
                {
                    float len = openStart - cursor;
                    Vector3 pos = new Vector3(cursor + len * 0.5f, 0f, zCenter);
                    Vector3 size = new Vector3(len, wallHeight, wallThickness);
                    GameObject seg = CreateBottomPivotBox($"{wallName}_Seg{segIndex++}", parent, pos, size, mat, CoopSurfaceAudioTag.Concrete);
                    swapAnchors.Add(new ArenaPolygonSwapAnchor
                    {
                        AnchorId = $"Anchor_{seg.name}",
                        Category = PolygonSwapAnchorCategory.PerimeterWall,
                        TargetTransform = seg.transform,
                        ZoneIndex = 0,
                        GridPositionMeters = pos,
                        GridExtentsMeters = size,
                        UsesBottomCenterPivot = true,
                        CatalogSlotKey = "PerimeterWall"
                    });
                }

                CreateBox($"{wallName}_WinSill{i + 1}", parent, new Vector3(c, sillHeight * 0.5f, zCenter), new Vector3(windowWidth, sillHeight, wallThickness), mat);
                CreateBox($"{wallName}_WinLintel{i + 1}", parent, new Vector3(c, lintelBottom + lintelHeight * 0.5f, zCenter), new Vector3(windowWidth, lintelHeight, wallThickness), mat);
                cursor = openEnd;
            }

            if (xEnd - cursor > 0.01f)
            {
                float len = xEnd - cursor;
                Vector3 pos = new Vector3(cursor + len * 0.5f, 0f, zCenter);
                Vector3 size = new Vector3(len, wallHeight, wallThickness);
                GameObject seg = CreateBottomPivotBox($"{wallName}_Seg{segIndex}", parent, pos, size, mat, CoopSurfaceAudioTag.Concrete);
                swapAnchors.Add(new ArenaPolygonSwapAnchor
                {
                    AnchorId = $"Anchor_{seg.name}",
                    Category = PolygonSwapAnchorCategory.PerimeterWall,
                    TargetTransform = seg.transform,
                    ZoneIndex = 0,
                    GridPositionMeters = pos,
                    GridExtentsMeters = size,
                    UsesBottomCenterPivot = true,
                    CatalogSlotKey = "PerimeterWall"
                });
            }
        }

        private static void CreateWallAlongZ(
            Transform parent,
            string wallName,
            float xCenter,
            float zStart,
            float zEnd,
            float[] windowCenters,
            Material mat,
            List<ArenaPolygonSwapAnchor> swapAnchors)
        {
            const float wallHeight = 4.0f;
            const float wallThickness = 1.0f;
            const float windowWidth = 2.2f;
            const float windowHalf = windowWidth * 0.5f;
            const float sillHeight = 0.45f;
            const float lintelBottom = 2.4f;
            const float lintelHeight = wallHeight - lintelBottom;

            float cursor = zStart;
            int segIndex = 1;
            for (int i = 0; i < windowCenters.Length; i++)
            {
                float c = windowCenters[i];
                float openStart = c - windowHalf;
                float openEnd = c + windowHalf;

                if (openStart - cursor > 0.01f)
                {
                    float len = openStart - cursor;
                    Vector3 pos = new Vector3(xCenter, 0f, cursor + len * 0.5f);
                    Vector3 size = new Vector3(wallThickness, wallHeight, len);
                    GameObject seg = CreateBottomPivotBox($"{wallName}_Seg{segIndex++}", parent, pos, size, mat, CoopSurfaceAudioTag.Concrete);
                    swapAnchors.Add(new ArenaPolygonSwapAnchor
                    {
                        AnchorId = $"Anchor_{seg.name}",
                        Category = PolygonSwapAnchorCategory.PerimeterWall,
                        TargetTransform = seg.transform,
                        ZoneIndex = 0,
                        GridPositionMeters = pos,
                        GridExtentsMeters = size,
                        UsesBottomCenterPivot = true,
                        CatalogSlotKey = "PerimeterWall"
                    });
                }

                CreateBox($"{wallName}_WinSill{i + 1}", parent, new Vector3(xCenter, sillHeight * 0.5f, c), new Vector3(wallThickness, sillHeight, windowWidth), mat);
                CreateBox($"{wallName}_WinLintel{i + 1}", parent, new Vector3(xCenter, lintelBottom + lintelHeight * 0.5f, c), new Vector3(wallThickness, lintelHeight, windowWidth), mat);
                cursor = openEnd;
            }

            if (zEnd - cursor > 0.01f)
            {
                float len = zEnd - cursor;
                Vector3 pos = new Vector3(xCenter, 0f, cursor + len * 0.5f);
                Vector3 size = new Vector3(wallThickness, wallHeight, len);
                GameObject seg = CreateBottomPivotBox($"{wallName}_Seg{segIndex}", parent, pos, size, mat, CoopSurfaceAudioTag.Concrete);
                swapAnchors.Add(new ArenaPolygonSwapAnchor
                {
                    AnchorId = $"Anchor_{seg.name}",
                    Category = PolygonSwapAnchorCategory.PerimeterWall,
                    TargetTransform = seg.transform,
                    ZoneIndex = 0,
                    GridPositionMeters = pos,
                    GridExtentsMeters = size,
                    UsesBottomCenterPivot = true,
                    CatalogSlotKey = "PerimeterWall"
                });
            }
        }

        private static CoopZoneDoor CreateZoneDoor(
            Transform parent,
            string goName,
            string zoneId,
            string displayName,
            int costSp,
            Vector3 bottomCenter,
            Quaternion rotation,
            Vector3 barrierScale,
            Material mat)
        {
            var root = new GameObject(goName);
            root.layer = 0;
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(bottomCenter, rotation);

            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.name = "DoorBarrier";
            barrier.layer = 0;
            barrier.transform.SetParent(root.transform, false);
            barrier.transform.localPosition = new Vector3(0f, barrierScale.y * 0.5f, 0f);
            barrier.transform.localScale = barrierScale;
            barrier.GetComponent<Renderer>().sharedMaterial = mat;

            var obstacle = barrier.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;

            var door = root.AddComponent<CoopZoneDoor>();
            door.Configure(zoneId, displayName, costSp, barrier);
            EditorUtility.SetDirty(door);
            return door;
        }

        private static void RegisterDoorAnchorAndCorridor(
            CoopZoneDoor door,
            string corridorId,
            int fromZone,
            int toZone,
            Vector3 startPt,
            Vector3 endPt,
            bool isShortcut,
            List<ArenaPolygonSwapAnchor> swapAnchors,
            List<ArenaCorridorDefinition> corridors)
        {
            corridors.Add(new ArenaCorridorDefinition
            {
                CorridorId = corridorId,
                FromZoneId = fromZone,
                ToZoneId = toZone,
                StartPoint = startPt,
                EndPoint = endPt,
                WidthMeters = BalanceCatalog.AshCreekDoorOpeningWidthMeters,
                IsShortcut = isShortcut,
                DoorCostSp = door.CostSp,
                DoorComponent = door
            });

            swapAnchors.Add(new ArenaPolygonSwapAnchor
            {
                AnchorId = $"Anchor_{door.name}",
                Category = isShortcut ? PolygonSwapAnchorCategory.ShortcutGate : PolygonSwapAnchorCategory.ZoneDoor,
                TargetTransform = door.transform,
                ZoneIndex = toZone,
                GridPositionMeters = door.transform.position,
                GridExtentsMeters = new Vector3(6.0f, 3.6f, 0.5f),
                UsesBottomCenterPivot = true,
                CatalogSlotKey = isShortcut ? "ShortcutGate" : "ZoneDoor"
            });
        }

        private static void CreateBarricadeWindowAndSpawn(
            Transform interactParent,
            Transform spawnParent,
            string socketId,
            string zoneId,
            Vector3 pos,
            Quaternion rot,
            Material frameMat,
            Material plankMat,
            out CoopBarricadeWindow barricade,
            out CoopZombieSpawnPoint spawnPoint)
        {
            var winGo = new GameObject($"Barricade_{socketId}");
            winGo.layer = 0;
            winGo.transform.SetParent(interactParent, false);
            winGo.transform.SetPositionAndRotation(pos, rot);

            var col = winGo.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.2f, 0f);
            col.size = new Vector3(2.2f, 2.4f, 1.2f);
            col.isTrigger = true;

            CreateBox("PostL", winGo.transform, new Vector3(-1.1f, 1.2f, 0f), new Vector3(0.25f, 2.4f, 0.35f), frameMat, local: true);
            CreateBox("PostR", winGo.transform, new Vector3(1.1f, 1.2f, 0f), new Vector3(0.25f, 2.4f, 0.35f), frameMat, local: true);

            var planks = new GameObject[BalanceCatalog.MaxBarricadePlanks];
            for (int i = 0; i < planks.Length; i++)
            {
                planks[i] = CreateBox($"Plank_{i + 1}", winGo.transform,
                    new Vector3(0f, 0.45f + i * 0.28f, 0f),
                    new Vector3(2.0f, 0.16f, 0.12f), plankMat, local: true);
                SetAudioSurfaceTag(planks[i], CoopSurfaceAudioTag.Wood);
            }

            var ext = new GameObject("ExteriorPoint").transform;
            ext.SetParent(winGo.transform, false);
            ext.localPosition = new Vector3(0f, 0f, -1.6f);

            var intr = new GameObject("InteriorPoint").transform;
            intr.SetParent(winGo.transform, false);
            intr.localPosition = new Vector3(0f, 0f, 1.6f);

            var navLink = winGo.AddComponent<NavMeshLink>();
            navLink.startPoint = new Vector3(0f, 0f, -1.6f);
            navLink.endPoint = new Vector3(0f, 0f, 1.6f);
            navLink.width = 1.8f;
            navLink.bidirectional = false;
            navLink.costModifier = 4;

            barricade = winGo.AddComponent<CoopBarricadeWindow>();
            barricade.Configure(socketId, zoneId, ext, intr, planks);
            EditorUtility.SetDirty(barricade);

            var spawnGo = new GameObject($"Spawn_{socketId}");
            spawnGo.transform.SetParent(spawnParent, false);
            spawnGo.transform.position = ext.position - winGo.transform.forward * 3.5f;
            spawnGo.transform.LookAt(winGo.transform.position);
            spawnPoint = spawnGo.AddComponent<CoopZombieSpawnPoint>();
            spawnPoint.Configure(zoneId, barricade);
            EditorUtility.SetDirty(spawnPoint);
        }

        private static GameObject CreateWallBuy(Transform parent, string name, string weaponId, Vector3 bottomPos, Quaternion rot, Material mat)
        {
            var root = new GameObject(name);
            root.layer = 0;
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(bottomPos, rot);

            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.3f, 0f);
            col.size = new Vector3(1.5f, 0.8f, 0.25f);

            GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.name = "WallBuyPlate";
            plate.layer = 2;
            StripColliderImmediate(plate);
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(0f, 1.3f, 0f);
            plate.transform.localScale = new Vector3(1.5f, 0.8f, 0.15f);
            plate.GetComponent<Renderer>().sharedMaterial = mat;
            SetAudioSurfaceTag(plate, CoopSurfaceAudioTag.Metal);

            root.AddComponent<CoopWallBuy>().Configure(weaponId);
            return root;
        }

        private static GameObject CreatePerkMachine(Transform parent, PerkType perk, Vector3 bottomPos, CoopPolygonThemeCatalog catalog)
        {
            Color perkColor = CoopPolygonThemeCatalog.GetPerkColor(perk);
            Material mat = GetOrCreateLitMaterial($"LP_Perk_{perk}", perkColor, 0.30f, perkColor * 0.55f);

            GameObject root = CreateBottomPivotInteractable<CoopPerkMachine>(
                $"PerkMachine_{perk}",
                parent,
                bottomPos,
                new Vector3(1.1f, 2.5f, 1.0f),
                mat);
            root.GetComponent<CoopPerkMachine>().Configure(perk);
            AttachStationAccentLight(root, "PerkAccentLight", perkColor, new Vector3(0f, 1.9f, 0f));
            return root;
        }

        private static GameObject CreateBottomPivotInteractable<T>(
            string name,
            Transform parent,
            Vector3 bottomCenterPos,
            Vector3 size,
            Material mat)
            where T : CoopInteractable
        {
            var root = new GameObject(name);
            root.layer = 0;
            root.transform.SetParent(parent, false);
            root.transform.position = bottomCenterPos;

            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, size.y * 0.5f, 0f);
            col.size = size;

            GameObject mesh = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mesh.name = "Mesh";
            mesh.layer = 2;
            StripColliderImmediate(mesh);
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.localPosition = new Vector3(0f, size.y * 0.5f, 0f);
            mesh.transform.localScale = size;
            mesh.GetComponent<Renderer>().sharedMaterial = mat;

            root.AddComponent<T>();
            return root;
        }

        private static void AttachStationAccentLight(GameObject stationGo, string lightName, Color color, Vector3 localPos)
        {
            if (stationGo == null) return;
            var lightGo = new GameObject(lightName);
            lightGo.layer = 2;
            lightGo.transform.SetParent(stationGo.transform, false);
            lightGo.transform.localPosition = localPos;
            var pointLight = lightGo.AddComponent<Light>();
            pointLight.type = LightType.Point;
            pointLight.color = color;
            pointLight.range = 4.5f;
            pointLight.intensity = 1.8f;
            pointLight.shadows = LightShadows.None;
            pointLight.enabled = false;
        }

        private static CoopPlayerController CreatePlayerRig(
            Vector3 spawnPos,
            Quaternion spawnRot,
            CoopAudioCatalogAsset coopAudioCatalog,
            CoopPolygonThemeCatalog catalog,
            out Transform visualCamRoot,
            out Camera cam,
            out Light flashlight,
            out Transform weaponHolder,
            out CoopFirstPersonWeaponGrip weaponGrip,
            out CoopViewModelCameraRig vmCamRig,
            out CoopPlayerPredictionController predictionCtrl,
            out CoopPriorityAudioDirector priorityAudioDirector,
            out CoopWeaponAudioPresenter weaponAudioPresenter,
            out CoopFootstepAudioPresenter footstepAudioPresenter,
            out CoopCombatAudioBridge audioBridge,
            out CoopVfxPoolManager vfxPoolManager,
            out CoopAmmoModProcessor ammoModProcessor,
            out CoopOverclockUiOverlay overclockOverlay,
            out CoopInteractionSensor interactionSensor)
        {
            var playerGo = new GameObject("CoopPlayer");
            playerGo.transform.SetPositionAndRotation(spawnPos, spawnRot);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = CoopPlayerController.StandingColliderHeight;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, CoopPlayerController.StandingColliderHeight * 0.5f, 0f);

            var visualCamRootGo = new GameObject("VisualCameraRoot");
            visualCamRootGo.transform.SetParent(playerGo.transform, false);
            visualCamRootGo.transform.localPosition = Vector3.zero;
            visualCamRoot = visualCamRootGo.transform;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(visualCamRootGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, CoopPlayerController.StandingEyeHeightMeters, 0f);
            cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 90f;
            cam.nearClipPlane = 0.08f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            camGo.AddComponent<AudioListener>();

            var flashlightGo = new GameObject("PlayerFlashlight");
            flashlightGo.transform.SetParent(camGo.transform, false);
            flashlightGo.transform.localPosition = new Vector3(0.18f, -0.08f, 0.25f);
            flashlight = flashlightGo.AddComponent<Light>();
            flashlight.type = LightType.Spot;
            flashlight.range = 34f;
            flashlight.spotAngle = 54f;
            flashlight.intensity = 28f;
            flashlight.color = new Color(0.96f, 0.97f, 0.92f);
            flashlight.shadows = LightShadows.Soft;
            flashlight.cullingMask &= ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

            var weaponHolderGo = new GameObject("WeaponHolder");
            weaponHolderGo.transform.SetParent(camGo.transform, false);
            weaponHolderGo.transform.localPosition = new Vector3(0.20f, -0.18f, 0.42f);
            weaponHolder = weaponHolderGo.transform;

            vmCamRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            vmCamRig.Configure(cam, 90f);

            weaponGrip = playerGo.AddComponent<CoopFirstPersonWeaponGrip>();
            playerGo.AddComponent<CoopCrowbarSwingPresenter>();
            playerGo.AddComponent<WeaponRuntimeAdapter>();

            var inputBridge = playerGo.AddComponent<CoopInputBridge>();
            inputBridge.ConfigureEditorInput(AssetDatabase.LoadAssetAtPath<Object>(InputActionsPath));

            audioBridge = playerGo.AddComponent<CoopCombatAudioBridge>();
            priorityAudioDirector = playerGo.AddComponent<CoopPriorityAudioDirector>();
            BindSerializedReference(priorityAudioDirector, "_catalog", coopAudioCatalog);
            BindSerializedReference(priorityAudioDirector, "_listenerTransform", camGo.transform);

            weaponAudioPresenter = playerGo.AddComponent<CoopWeaponAudioPresenter>();
            weaponAudioPresenter.Configure(priorityAudioDirector, coopAudioCatalog);
            BindSerializedReference(weaponAudioPresenter, "_director", priorityAudioDirector);
            BindSerializedReference(weaponAudioPresenter, "_catalog", coopAudioCatalog);

            footstepAudioPresenter = playerGo.AddComponent<CoopFootstepAudioPresenter>();
            footstepAudioPresenter.Configure(priorityAudioDirector, coopAudioCatalog);
            BindSerializedReference(footstepAudioPresenter, "_director", priorityAudioDirector);
            BindSerializedReference(footstepAudioPresenter, "_catalog", coopAudioCatalog);

            vfxPoolManager = playerGo.AddComponent<CoopVfxPoolManager>();
            BindSerializedReference(vfxPoolManager, "_themeCatalog", catalog);

            var vfxBridge = playerGo.AddComponent<CoopVfxBridge>();
            vfxBridge.Configure(vfxPoolManager);

            audioBridge.ConfigurePriorityAudio(priorityAudioDirector, weaponAudioPresenter);
            BindSerializedReference(audioBridge, "_listenerTransform", camGo.transform);
            BindSerializedReference(audioBridge, "_priorityDirector", priorityAudioDirector);
            BindSerializedReference(audioBridge, "_weaponPresenter", weaponAudioPresenter);

            var playerCtrl = playerGo.AddComponent<CoopPlayerController>();
            playerCtrl.ConfigureReferences(cam, flashlight, weaponHolder);
            playerCtrl.ConfigureViewModelRig(weaponGrip, vmCamRig);
            predictionCtrl = playerGo.AddComponent<CoopPlayerPredictionController>();
            predictionCtrl.SetVisualCameraRoot(visualCamRoot);
            playerCtrl.ConfigureVisualCameraRoot(visualCamRoot);
            playerCtrl.ConfigurePredictionController(predictionCtrl);

            var healthController = playerGo.AddComponent<CoopPlayerHealthController>();
            healthController.SetAudioDirector(priorityAudioDirector);
            ammoModProcessor = playerGo.AddComponent<CoopAmmoModProcessor>();
            overclockOverlay = playerGo.AddComponent<CoopOverclockUiOverlay>();
            interactionSensor = playerGo.AddComponent<CoopInteractionSensor>();
            return playerCtrl;
        }

        private static int CountMissingScriptsRecursive(GameObject go)
        {
            int count = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                count += CountMissingScriptsRecursive(t.GetChild(i).gameObject);
            return count;
        }

        private static int CountNonUrpMaterialsRecursive(GameObject go, List<string> failures)
        {
            int count = 0;
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                Material[] mats = rend.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material mat = mats[i];
                    if (mat == null || mat.shader == null)
                    {
                        count++;
                        failures.Add($"Renderer '{go.name}' has null material or shader.");
                        continue;
                    }

                    string shaderName = mat.shader.name;
                    if (!shaderName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) &&
                        !shaderName.StartsWith("LastSignal/", StringComparison.Ordinal) &&
                        !shaderName.StartsWith("Shader Graphs/", StringComparison.Ordinal))
                    {
                        count++;
                        failures.Add($"Renderer '{go.name}' uses non-URP shader '{shaderName}' on material '{mat.name}'.");
                    }
                }
            }

            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                count += CountNonUrpMaterialsRecursive(t.GetChild(i).gameObject, failures);
            return count;
        }

        private static GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool local = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            if (local) go.transform.localPosition = pos;
            else go.transform.position = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static Material GetOrCreateLitMaterial(string name, Color color, float smoothness, Color? emission = null)
        {
            string path = $"{ArenaMaterialsDir}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");

            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        private static CoopPolygonThemeCatalog GetOrCreateThemeCatalog()
        {
            CoopPolygonThemeCatalog existing = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (existing != null) return existing;

            var created = ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>();
            AssetDatabase.CreateAsset(created, ThemeCatalogPath);
            AssetDatabase.SaveAssets();
            return created;
        }

        private static void RegisterArenaSceneInBuildSettings(string scenePath)
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => string.IsNullOrEmpty(s.path) || !System.IO.File.Exists(s.path) || s.path == scenePath);
            list.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = list.ToArray();
        }

        private static void SetAudioSurfaceTag(GameObject go, CoopSurfaceAudioTag surface)
        {
            if (go == null) return;
            var tag = go.GetComponent<CoopAudioSurfaceTag>() ?? go.AddComponent<CoopAudioSurfaceTag>();
            tag.Surface = surface;
        }

        private static void AssertAudioCatalogBound(Component component, string label)
        {
            if (component == null)
                throw new InvalidOperationException($"[S039] Missing {label} component while building Ash Creek.");
            var so = new SerializedObject(component);
            SerializedProperty prop = so.FindProperty("_catalog");
            if (prop == null || prop.objectReferenceValue == null)
                throw new InvalidOperationException($"[S039] {label}._catalog serialized reference is null before saving Ash Creek.");
        }

        private static void BindSerializedReference(Component component, string propertyName, Object value)
        {
            if (component == null) return;
            var so = new SerializedObject(component);
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void BindPlayerControllerReferences(
            CoopPlayerController playerCtrl,
            Transform visualCameraRoot,
            Camera cam,
            Light flashlight,
            Transform weaponHolder,
            CoopFirstPersonWeaponGrip weaponGrip,
            CoopViewModelCameraRig vmCamRig,
            CoopHitmarkerPresenter hitmarkerPresenter,
            CoopPlayerPredictionController predictionCtrl)
        {
            if (playerCtrl == null) return;
            var so = new SerializedObject(playerCtrl);
            so.FindProperty("_visualCameraRoot").objectReferenceValue = visualCameraRoot;
            so.FindProperty("_playerCamera").objectReferenceValue = cam;
            so.FindProperty("_flashlight").objectReferenceValue = flashlight;
            so.FindProperty("_weaponHolder").objectReferenceValue = weaponHolder;
            so.FindProperty("_weaponGrip").objectReferenceValue = weaponGrip;
            so.FindProperty("_viewModelCameraRig").objectReferenceValue = vmCamRig;
            so.FindProperty("_hitmarkerPresenter").objectReferenceValue = hitmarkerPresenter;
            so.FindProperty("_predictionController").objectReferenceValue = predictionCtrl;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (predictionCtrl != null)
            {
                var predSo = new SerializedObject(predictionCtrl);
                predSo.FindProperty("_visualCameraRoot").objectReferenceValue = visualCameraRoot;
                predSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void BindHudReferences(
            CoopZombiesHud hud,
            CoopZombieMatchController matchCtrl,
            CoopPlayerController playerCtrl,
            CoopHitmarkerPresenter hitmarkerPresenter)
        {
            if (hud == null) return;
            var so = new SerializedObject(hud);
            so.FindProperty("_match").objectReferenceValue = matchCtrl;
            so.FindProperty("_player").objectReferenceValue = playerCtrl;
            so.FindProperty("_hitmarkerPresenter").objectReferenceValue = hitmarkerPresenter;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void StripColliderImmediate(GameObject go)
        {
            if (go == null) return;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
