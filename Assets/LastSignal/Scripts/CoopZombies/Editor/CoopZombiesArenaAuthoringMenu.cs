using System.Collections.Generic;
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

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// One-click Playable Low-Poly POLYGON Co-op Zombies Arena Builder (Ash Creek).
    /// Builds a complete 3-zone round-based arena ready for immediate Play Mode testing
    /// and zero-code Synty POLYGON prefab swapping via CoopPolygonThemeCatalog.
    /// </summary>
    public static class CoopZombiesArenaAuthoringMenu
    {
        private const string MenuRoot = "Last Signal/Coop Zombies/";
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string CoopAudioCatalogPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        private const string ArenaMaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";

        [MenuItem(MenuRoot + "1. Build Playable Low-Poly Arena (Ash Creek)")]
        public static void BuildPlayableArena()
        {
            EnsureFolder("Assets/LastSignal/Scenes/Arena");
            EnsureFolder("Assets/LastSignal/Config");
            EnsureFolder(ArenaMaterialsDir);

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

            Material groundMat = GetOrCreateLitMaterial("LP_Asphalt", catalog.GroundColor, 0.14f);
            Material floorConcreteMat = GetOrCreateLitMaterial("LP_Concrete", catalog.ConcreteColor, 0.18f);
            Material wallDarkMat = GetOrCreateLitMaterial("LP_WallDark", catalog.StructureDarkColor, 0.12f);
            Material plankMat = GetOrCreateLitMaterial("LP_PlankWood", catalog.WoodPlankColor, 0.10f);
            Material metalMat = GetOrCreateLitMaterial("LP_Metal", catalog.MetalAccentColor, 0.42f);
            Material amberMat = GetOrCreateLitMaterial("LP_DoorAmber", catalog.EmergencyAmberColor, 0.25f, catalog.EmergencyAmberColor * 0.45f);
            Material powerCyanMat = GetOrCreateLitMaterial("LP_PowerCyan", catalog.PowerActiveCyanColor, 0.35f, catalog.PowerActiveCyanColor * 1.4f);
            Material boxMat = GetOrCreateLitMaterial("LP_SupplyBox", new Color(0.24f, 0.32f, 0.20f), 0.22f, new Color(0.55f, 0.42f, 0.12f) * 0.35f);
            Material overclockMat = GetOrCreateLitMaterial("LP_Overclock", catalog.OverclockMagentaColor, 0.35f, catalog.OverclockMagentaColor * 0.8f);
            Material exfilMat = GetOrCreateLitMaterial("LP_Exfil", catalog.ExfilGreenColor, 0.30f, catalog.ExfilGreenColor * 0.7f);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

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

            // Main Base Ground (90 x 90m)
            SetAudioSurfaceTag(
                CreateBox("Ground_Base", envRoot.transform, new Vector3(8f, -0.25f, 6f), new Vector3(92f, 0.5f, 92f), groundMat),
                CoopSurfaceAudioTag.Asphalt);

            // Zone Floor Slabs
            SetAudioSurfaceTag(
                CreateBox("Slab_Courtyard", envRoot.transform, new Vector3(0f, 0.01f, -2f), new Vector3(34f, 0.04f, 26f), floorConcreteMat),
                CoopSurfaceAudioTag.Concrete);
            SetAudioSurfaceTag(
                CreateBox("Slab_NorthSignalYard", envRoot.transform, new Vector3(0f, 0.01f, 22f), new Vector3(34f, 0.04f, 20f), floorConcreteMat),
                CoopSurfaceAudioTag.Concrete);
            SetAudioSurfaceTag(
                CreateBox("Slab_EastArmory", envRoot.transform, new Vector3(27f, 0.01f, 1f), new Vector3(18f, 0.04f, 24f), floorConcreteMat),
                CoopSurfaceAudioTag.Concrete);

            // Outer Perimeter Walls with 2.2m x 2.4m Window Openings (sill 0..0.45m, lintel 2.4..4.0m) & Dividing Walls
            CreateWallAlongX(envRoot.transform, "Wall_Courtyard_South", -15.5f, -18f, 18f, new[] { -8f, 8f }, wallDarkMat);
            CreateWallAlongZ(envRoot.transform, "Wall_Courtyard_West", -17.5f, -16f, 33f, new[] { -6f, 4f }, wallDarkMat);

            // North Yard outer wall & East outer wall
            CreateWallAlongX(envRoot.transform, "Wall_North_Top", 32.5f, -18f, 18f, new[] { -8f, 8f }, wallDarkMat);
            CreateBox("Wall_North_East", envRoot.transform, new Vector3(17.5f, 2f, 22f), new Vector3(1f, 4f, 20f), wallDarkMat);
            CreateBox("Wall_EastArmory_North", envRoot.transform, new Vector3(27f, 2f, 13.5f), new Vector3(18f, 4f, 1f), wallDarkMat);
            CreateBox("Wall_EastArmory_South", envRoot.transform, new Vector3(27f, 2f, -11.5f), new Vector3(18f, 4f, 1f), wallDarkMat);
            CreateWallAlongZ(envRoot.transform, "Wall_EastArmory_Far", 36.5f, -12f, 14f, new[] { -4f, 6f }, wallDarkMat);

            // Divider walls with door openings
            CreateBox("Wall_Divider_NorthLeft", envRoot.transform, new Vector3(-10f, 2f, 11.5f), new Vector3(14f, 4f, 1f), wallDarkMat);
            CreateBox("Wall_Divider_NorthRight", envRoot.transform, new Vector3(10f, 2f, 11.5f), new Vector3(14f, 4f, 1f), wallDarkMat);
            CreateBox("Wall_Divider_EastSouth", envRoot.transform, new Vector3(17.5f, 2f, -7.5f), new Vector3(1f, 4f, 15f), wallDarkMat);
            CreateBox("Wall_Divider_EastNorth", envRoot.transform, new Vector3(17.5f, 2f, 8.5f), new Vector3(1f, 4f, 6f), wallDarkMat);

            // Low-Poly Tactical Cover Crates & Walkable Surface Zones
            SetAudioSurfaceTag(
                CreateBox("Cover_CenterTruckCrateA", envRoot.transform, new Vector3(-5.5f, 0.75f, -3.5f), new Vector3(3.0f, 1.5f, 1.8f), metalMat),
                CoopSurfaceAudioTag.Metal);
            SetAudioSurfaceTag(
                CreateBox("Cover_CenterTruckCrateB", envRoot.transform, new Vector3(6.2f, 0.75f, 2.0f), new Vector3(2.4f, 1.5f, 3.2f), metalMat),
                CoopSurfaceAudioTag.Metal);
            SetAudioSurfaceTag(
                CreateBox("Cover_NorthGeneratorHousing", envRoot.transform, new Vector3(-6.0f, 1.1f, 23.0f), new Vector3(4.0f, 2.2f, 3.0f), metalMat),
                CoopSurfaceAudioTag.Metal);
            SetAudioSurfaceTag(
                CreateBox("Cover_ArmoryPlatform", envRoot.transform, new Vector3(28.5f, 0.15f, 1.0f), new Vector3(7.0f, 0.3f, 7.0f), wallDarkMat),
                CoopSurfaceAudioTag.Concrete);
            SetAudioSurfaceTag(
                CreateBox("Deck_CourtyardWood", envRoot.transform, new Vector3(6.0f, 0.04f, -8.5f), new Vector3(6.0f, 0.08f, 4.0f), plankMat),
                CoopSurfaceAudioTag.Wood);

            // Bake NavMesh across Environment_LowPolyArena children (all 3 interior zones + exterior window spawns)
            var navSurface = envRoot.AddComponent<NavMeshSurface>();
            navSurface.collectObjects = CollectObjects.Children;
            navSurface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            navSurface.BuildNavMesh();

            // Buyable Zone Doors
            var interactablesRoot = new GameObject("Interactables_CoopZombies");
            CreateZoneDoor(interactablesRoot.transform, "Door_NorthSignalYard", "north_yard", "North Signal Yard", 1000,
                new Vector3(0f, 1.8f, 11.5f), new Vector3(6.0f, 3.6f, 0.5f), amberMat);
            CreateZoneDoor(interactablesRoot.transform, "Door_EastArmory", "east_armory", "East Armory & Helipad", 1250,
                new Vector3(17.5f, 1.8f, 2.8f), new Vector3(0.5f, 3.6f, 5.4f), amberMat);

            // 8 Barricade Windows + Associated Zombie Spawn Points
            var spawnsRoot = new GameObject("SpawnPoints");
            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_01", "courtyard",
                new Vector3(-16.9f, 0f, -6f), Quaternion.Euler(0f, 90f, 0f), wallDarkMat, plankMat);
            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_02", "courtyard",
                new Vector3(-16.9f, 0f, 4f), Quaternion.Euler(0f, 90f, 0f), wallDarkMat, plankMat);
            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_03", "courtyard",
                new Vector3(-8f, 0f, -14.9f), Quaternion.Euler(0f, 0f, 0f), wallDarkMat, plankMat);
            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_04", "courtyard",
                new Vector3(8f, 0f, -14.9f), Quaternion.Euler(0f, 0f, 0f), wallDarkMat, plankMat);

            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_05", "north_yard",
                new Vector3(-8f, 0f, 31.9f), Quaternion.Euler(0f, 180f, 0f), wallDarkMat, plankMat);
            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_06", "north_yard",
                new Vector3(8f, 0f, 31.9f), Quaternion.Euler(0f, 180f, 0f), wallDarkMat, plankMat);

            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_07", "east_armory",
                new Vector3(35.9f, 0f, -4f), Quaternion.Euler(0f, -90f, 0f), wallDarkMat, plankMat);
            CreateBarricadeWindowAndSpawn(interactablesRoot.transform, spawnsRoot.transform, "win_08", "east_armory",
                new Vector3(35.9f, 0f, 6f), Quaternion.Euler(0f, -90f, 0f), wallDarkMat, plankMat);

            // Wall Buys
            CreateWallBuy(interactablesRoot.transform, "WallBuy_Revolver", "wpn_357_revolver", new Vector3(-13.8f, 1.3f, -14.8f), metalMat);
            CreateWallBuy(interactablesRoot.transform, "WallBuy_Shotgun", "wpn_m870_pump", new Vector3(13.8f, 1.3f, -14.8f), metalMat);
            CreateWallBuy(interactablesRoot.transform, "WallBuy_CompactSMG", "wpn_compact_45", new Vector3(-16.8f, 1.3f, 20f), metalMat);
            CreateWallBuy(interactablesRoot.transform, "WallBuy_AR556", "wpn_ar556_carbine", new Vector3(24f, 1.3f, -10.8f), metalMat);
            CreateWallBuy(interactablesRoot.transform, "WallBuy_MK14", "wpn_mk14_scout", new Vector3(31f, 1.3f, -10.8f), metalMat);

            // Mystery Supply Box (950 SP)
            GameObject boxGo = CreatePropWithInteractable<CoopSupplyBox>("MysterySupplyBox", interactablesRoot.transform,
                new Vector3(12.0f, 0.55f, -7.5f), new Vector3(2.2f, 1.1f, 1.1f), boxMat);
            var boxLightGo = new GameObject("BoxBeacon");
            boxLightGo.transform.SetParent(boxGo.transform, false);
            boxLightGo.transform.localPosition = new Vector3(0f, 1.4f, 0f);
            var boxLight = boxLightGo.AddComponent<Light>();
            boxLight.type = LightType.Point;
            boxLight.color = catalog.EmergencyAmberColor;
            boxLight.range = 7f;
            boxLight.intensity = 2.4f;

            // Power Grid Generator (Zone 2) + Floodlights
            GameObject genGo = CreatePropWithInteractable<CoopPowerGenerator>("PowerGenerator", interactablesRoot.transform,
                new Vector3(0f, 1.1f, 26f), new Vector3(2.4f, 2.2f, 1.6f), metalMat);
            SetAudioSurfaceTag(genGo, CoopSurfaceAudioTag.Metal);
            GameObject powerSignifier = CreateBox("PowerOnlineBeacon", genGo.transform, new Vector3(0f, 2.7f, 0f), new Vector3(0.4f, 0.5f, 0.4f), powerCyanMat);
            powerSignifier.SetActive(false);

            var floodlights = new List<Light>();
            Vector3[] floodCoords =
            {
                new Vector3(0f, 7.5f, -2f),
                new Vector3(0f, 7.5f, 22f),
                new Vector3(27f, 7.5f, 1f)
            };
            for (int i = 0; i < floodCoords.Length; i++)
            {
                var flGo = new GameObject($"FacilityFloodlight_{i + 1}");
                flGo.transform.SetParent(envRoot.transform, false);
                flGo.transform.position = floodCoords[i];
                flGo.transform.LookAt(floodCoords[i] - new Vector3(0f, 7.5f, 0f));
                var spot = flGo.AddComponent<Light>();
                spot.type = LightType.Spot;
                spot.range = 42f;
                spot.spotAngle = 92f;
                spot.intensity = 45f;
                spot.color = new Color(0.84f, 0.93f, 1f);
                spot.enabled = false;
                floodlights.Add(spot);
            }

            // 6 Perk Machines across North Signal Yard & East Armory
            CreatePerkMachine(interactablesRoot.transform, PerkType.VanguardRig, new Vector3(-13.5f, 1.25f, 26f), catalog);
            CreatePerkMachine(interactablesRoot.transform, PerkType.QuickHands, new Vector3(13.5f, 1.25f, 26f), catalog);
            CreatePerkMachine(interactablesRoot.transform, PerkType.Overdrive, new Vector3(20.5f, 1.25f, 11.8f), catalog);
            CreatePerkMachine(interactablesRoot.transform, PerkType.HollowPoint, new Vector3(24.8f, 1.25f, 11.8f), catalog);
            CreatePerkMachine(interactablesRoot.transform, PerkType.FieldMedic, new Vector3(29.1f, 1.25f, 11.8f), catalog);
            CreatePerkMachine(interactablesRoot.transform, PerkType.DeadEye, new Vector3(33.4f, 1.25f, 11.8f), catalog);

            // Overclock Workbench (Pack-a-Punch + Ammo Mod)
            CreatePropWithInteractable<CoopOverclockBench>("OverclockWorkbench", interactablesRoot.transform,
                new Vector3(28.5f, 0.95f, 1.0f), new Vector3(2.2f, 1.3f, 1.2f), overclockMat);

            // Exfil Radio (Wave 15+)
            CreatePropWithInteractable<CoopExfilRadio>("ExfilRadioBeacon", interactablesRoot.transform,
                new Vector3(33.5f, 0.95f, 1.0f), new Vector3(0.9f, 1.5f, 0.9f), exfilMat);

            // Player FPS Rig (New Input System)
            var playerGo = new GameObject("CoopPlayer");
            playerGo.transform.position = new Vector3(0f, 1.05f, -4f);
            var cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = Vector3.zero;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(playerGo.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 90f;
            cam.nearClipPlane = 0.08f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = RenderSettings.fogColor;
            camGo.AddComponent<AudioListener>();

            var flashlightGo = new GameObject("PlayerFlashlight");
            flashlightGo.transform.SetParent(camGo.transform, false);
            flashlightGo.transform.localPosition = new Vector3(0.18f, -0.08f, 0.25f);
            var flashlight = flashlightGo.AddComponent<Light>();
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

            var vmCamRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            vmCamRig.Configure(cam, 90f);

            var weaponGrip = playerGo.AddComponent<CoopFirstPersonWeaponGrip>();
            playerGo.AddComponent<CoopCrowbarSwingPresenter>();
            playerGo.AddComponent<WeaponRuntimeAdapter>();
            var inputBridge = playerGo.AddComponent<CoopInputBridge>();
            inputBridge.ConfigureEditorInput(
                AssetDatabase.LoadAssetAtPath<UnityEngine.Object>("Assets/LastSignal/Settings/Input/InputSystem_Actions.inputactions"));
            var audioBridge = playerGo.AddComponent<CoopCombatAudioBridge>();

            var priorityAudioDirector = playerGo.AddComponent<CoopPriorityAudioDirector>();
            if (Application.isPlaying)
                priorityAudioDirector.Configure(coopAudioCatalog, camGo.transform);
            else
                BindPriorityAudioDirectorReferences(priorityAudioDirector, coopAudioCatalog, camGo.transform);

            var weaponAudioPresenter = playerGo.AddComponent<CoopWeaponAudioPresenter>();
            weaponAudioPresenter.Configure(priorityAudioDirector, coopAudioCatalog);
            BindWeaponAudioPresenterReferences(weaponAudioPresenter, priorityAudioDirector, coopAudioCatalog);

            var footstepAudioPresenter = playerGo.AddComponent<CoopFootstepAudioPresenter>();
            footstepAudioPresenter.Configure(priorityAudioDirector, coopAudioCatalog);
            BindFootstepAudioPresenterReferences(footstepAudioPresenter, priorityAudioDirector, coopAudioCatalog);

            var vfxPoolManager = playerGo.AddComponent<CoopVfxPoolManager>();
            if (Application.isPlaying)
                vfxPoolManager.Initialize(catalog);
            else
                BindVfxPoolCatalog(vfxPoolManager, catalog);

            var vfxBridge = playerGo.AddComponent<CoopVfxBridge>();
            vfxBridge.Configure(vfxPoolManager);

            audioBridge.ConfigurePriorityAudio(priorityAudioDirector, weaponAudioPresenter);
            BindCombatAudioBridgeReferences(audioBridge, camGo.transform, priorityAudioDirector, weaponAudioPresenter);

            var playerCtrl = playerGo.AddComponent<CoopPlayerController>();
            playerCtrl.ConfigureReferences(cam, flashlight, weaponHolderGo.transform);
            playerCtrl.ConfigureViewModelRig(weaponGrip, vmCamRig);

            // Match Controller, Wave Spawn Director, Gameplay Noise Bridge, Hitmarker Presenter & HUD
            var matchGo = new GameObject("CoopZombieMatchController");
            var matchCtrl = matchGo.AddComponent<CoopZombieMatchController>();
            matchCtrl.ConfigureSceneReferences(catalog, floodlights.ToArray(), powerSignifier, playerCtrl);
            var spawnDirector = matchGo.AddComponent<CoopWaveSpawnDirector>();
            spawnDirector.ConfigureAuthority(isHost: true);
            matchGo.AddComponent<CoopGameplayNoiseBridge>();
            var severedLimbPool = matchGo.AddComponent<CoopSeveredLimbPool>();
            if (Application.isPlaying)
                severedLimbPool.Initialize(catalog);
            else
                BindSeveredLimbPoolCatalog(severedLimbPool, catalog);
            var hud = matchGo.AddComponent<CoopZombiesHud>();
            var hitmarkerPresenter = matchGo.AddComponent<CoopHitmarkerPresenter>();

            playerCtrl.ConfigureHitmarkerPresenter(hitmarkerPresenter);
            BindPlayerControllerReferences(playerCtrl, cam, flashlight, weaponHolderGo.transform, weaponGrip, vmCamRig, hitmarkerPresenter);
            hud.ConfigureReferences(matchCtrl, playerCtrl, hitmarkerPresenter);
            BindHudReferences(hud, matchCtrl, playerCtrl, hitmarkerPresenter);

            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            RegisterArenaSceneInBuildSettings(ArenaScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log("[CoopZombies] Built playable Low-Poly POLYGON arena: " + ArenaScenePath + " — Press PLAY in Unity to play Wave 1+!");
        }

        [MenuItem(MenuRoot + "2. Select POLYGON Theme Catalog")]
        public static void SelectThemeCatalog()
        {
            EnsureFolder("Assets/LastSignal/Config");
            CoopPolygonThemeCatalog catalog = GetOrCreateThemeCatalog();
            Selection.activeObject = catalog;
            EditorGUIUtility.PingObject(catalog);
        }

        [MenuItem(MenuRoot + "3. Log NGO (D-002) Package Setup Steps")]
        public static void LogNgoSetupSteps()
        {
            Debug.Log(
                "[D-002 LOCKED: Unity Netcode for GameObjects]\n" +
                "1) Open Window > Package Manager > '+' > Install package by name...\n" +
                "2) Enter: com.unity.netcode.gameobjects (v2.0.0+)\n" +
                "3) Optional for Steam Lobby/Relay: install com.unity.services.multiplayer or Facepunch.Steamworks / Unity Transport.\n" +
                "4) LastSignal.CoopZombies.Runtime automatically enables LS_HAS_NGO and NgoTransportAdapter once installed.");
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

        private static void CreateZoneDoor(
            Transform parent,
            string goName,
            string zoneId,
            string displayName,
            int costSp,
            Vector3 center,
            Vector3 scale,
            Material mat)
        {
            var root = new GameObject(goName);
            root.transform.SetParent(parent, false);
            root.transform.position = center;

            var barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.name = "DoorBarrier";
            barrier.transform.SetParent(root.transform, false);
            barrier.transform.localScale = scale;
            barrier.GetComponent<Renderer>().sharedMaterial = mat;

            var obstacle = barrier.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;

            var door = root.AddComponent<CoopZoneDoor>();
            door.Configure(zoneId, displayName, costSp, barrier);
        }

        private static void CreateBarricadeWindowAndSpawn(
            Transform interactParent,
            Transform spawnParent,
            string socketId,
            string zoneId,
            Vector3 pos,
            Quaternion rot,
            Material frameMat,
            Material plankMat)
        {
            var winGo = new GameObject($"Barricade_{socketId}");
            winGo.transform.SetParent(interactParent, false);
            winGo.transform.SetPositionAndRotation(pos, rot);

            // Interact collider column
            var col = winGo.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.2f, 0f);
            col.size = new Vector3(2.2f, 2.4f, 1.2f);
            col.isTrigger = true;

            // Left / Right Frame Posts
            CreateBox("PostL", winGo.transform, new Vector3(-1.1f, 1.2f, 0f), new Vector3(0.25f, 2.4f, 0.35f), frameMat, local: true);
            CreateBox("PostR", winGo.transform, new Vector3(1.1f, 1.2f, 0f), new Vector3(0.25f, 2.4f, 0.35f), frameMat, local: true);

            // 6 Repairable Planks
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

            var barricade = winGo.AddComponent<CoopBarricadeWindow>();
            barricade.Configure(socketId, zoneId, ext, intr, planks);

            var spawnGo = new GameObject($"Spawn_{socketId}");
            spawnGo.transform.SetParent(spawnParent, false);
            spawnGo.transform.position = ext.position - winGo.transform.forward * 3.5f;
            spawnGo.transform.LookAt(winGo.transform.position);
            var sp = spawnGo.AddComponent<CoopZombieSpawnPoint>();
            sp.Configure(zoneId, barricade);
        }

        private static void CreateWallBuy(Transform parent, string name, string weaponId, Vector3 pos, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(1.5f, 0.8f, 0.15f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            SetAudioSurfaceTag(go, CoopSurfaceAudioTag.Metal);
            go.AddComponent<CoopWallBuy>().Configure(weaponId);
        }

        private static void CreatePerkMachine(Transform parent, PerkType perk, Vector3 pos, CoopPolygonThemeCatalog catalog)
        {
            Material mat = GetOrCreateLitMaterial($"LP_Perk_{perk}", CoopPolygonThemeCatalog.GetPerkColor(perk), 0.30f, CoopPolygonThemeCatalog.GetPerkColor(perk) * 0.55f);
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = $"PerkMachine_{perk}";
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(1.1f, 2.5f, 1.0f);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.AddComponent<CoopPerkMachine>().Configure(perk);
        }

        private static GameObject CreatePropWithInteractable<T>(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
            where T : CoopInteractable
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.AddComponent<T>();
            return go;
        }

        private static void CreateWallAlongX(
            Transform parent,
            string wallName,
            float zCenter,
            float xStart,
            float xEnd,
            float[] windowCenters,
            Material mat)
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
                    CreateBox($"{wallName}_Seg{segIndex++}", parent,
                        new Vector3(cursor + len * 0.5f, wallHeight * 0.5f, zCenter),
                        new Vector3(len, wallHeight, wallThickness), mat);
                }

                CreateBox($"{wallName}_WinSill{i + 1}", parent,
                    new Vector3(c, sillHeight * 0.5f, zCenter),
                    new Vector3(windowWidth, sillHeight, wallThickness), mat);
                CreateBox($"{wallName}_WinLintel{i + 1}", parent,
                    new Vector3(c, lintelBottom + lintelHeight * 0.5f, zCenter),
                    new Vector3(windowWidth, lintelHeight, wallThickness), mat);

                cursor = openEnd;
            }

            if (xEnd - cursor > 0.01f)
            {
                float len = xEnd - cursor;
                CreateBox($"{wallName}_Seg{segIndex}", parent,
                    new Vector3(cursor + len * 0.5f, wallHeight * 0.5f, zCenter),
                    new Vector3(len, wallHeight, wallThickness), mat);
            }
        }

        private static void CreateWallAlongZ(
            Transform parent,
            string wallName,
            float xCenter,
            float zStart,
            float zEnd,
            float[] windowCenters,
            Material mat)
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
                    CreateBox($"{wallName}_Seg{segIndex++}", parent,
                        new Vector3(xCenter, wallHeight * 0.5f, cursor + len * 0.5f),
                        new Vector3(wallThickness, wallHeight, len), mat);
                }

                CreateBox($"{wallName}_WinSill{i + 1}", parent,
                    new Vector3(xCenter, sillHeight * 0.5f, c),
                    new Vector3(wallThickness, sillHeight, windowWidth), mat);
                CreateBox($"{wallName}_WinLintel{i + 1}", parent,
                    new Vector3(xCenter, lintelBottom + lintelHeight * 0.5f, c),
                    new Vector3(wallThickness, lintelHeight, windowWidth), mat);

                cursor = openEnd;
            }

            if (zEnd - cursor > 0.01f)
            {
                float len = zEnd - cursor;
                CreateBox($"{wallName}_Seg{segIndex}", parent,
                    new Vector3(xCenter, wallHeight * 0.5f, cursor + len * 0.5f),
                    new Vector3(wallThickness, wallHeight, len), mat);
            }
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

        private static void BindPriorityAudioDirectorReferences(
            CoopPriorityAudioDirector director,
            CoopAudioCatalogAsset audioCatalog,
            Transform listenerTransform)
        {
            if (director == null) return;
            var so = new SerializedObject(director);
            so.FindProperty("_catalog").objectReferenceValue = audioCatalog;
            so.FindProperty("_listenerTransform").objectReferenceValue = listenerTransform;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindVfxPoolCatalog(
            CoopVfxPoolManager vfxPoolManager,
            CoopPolygonThemeCatalog themeCatalog)
        {
            if (vfxPoolManager == null) return;
            var so = new SerializedObject(vfxPoolManager);
            so.FindProperty("_themeCatalog").objectReferenceValue = themeCatalog;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindSeveredLimbPoolCatalog(
            CoopSeveredLimbPool severedLimbPool,
            CoopPolygonThemeCatalog themeCatalog)
        {
            if (severedLimbPool == null) return;
            var so = new SerializedObject(severedLimbPool);
            so.FindProperty("_themeCatalog").objectReferenceValue = themeCatalog;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindWeaponAudioPresenterReferences(
            CoopWeaponAudioPresenter presenter,
            CoopPriorityAudioDirector director,
            CoopAudioCatalogAsset audioCatalog)
        {
            if (presenter == null) return;
            var so = new SerializedObject(presenter);
            so.FindProperty("_director").objectReferenceValue = director;
            so.FindProperty("_catalog").objectReferenceValue = audioCatalog;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindFootstepAudioPresenterReferences(
            CoopFootstepAudioPresenter presenter,
            CoopPriorityAudioDirector director,
            CoopAudioCatalogAsset audioCatalog)
        {
            if (presenter == null) return;
            var so = new SerializedObject(presenter);
            so.FindProperty("_director").objectReferenceValue = director;
            so.FindProperty("_catalog").objectReferenceValue = audioCatalog;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindCombatAudioBridgeReferences(
            CoopCombatAudioBridge audioBridge,
            Transform listenerTransform,
            CoopPriorityAudioDirector director,
            CoopWeaponAudioPresenter weaponPresenter)
        {
            if (audioBridge == null) return;
            var so = new SerializedObject(audioBridge);
            so.FindProperty("_listenerTransform").objectReferenceValue = listenerTransform;
            so.FindProperty("_priorityDirector").objectReferenceValue = director;
            so.FindProperty("_weaponPresenter").objectReferenceValue = weaponPresenter;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BindPlayerControllerReferences(
            CoopPlayerController playerCtrl,
            Camera cam,
            Light flashlight,
            Transform weaponHolder,
            CoopFirstPersonWeaponGrip weaponGrip,
            CoopViewModelCameraRig vmCamRig,
            CoopHitmarkerPresenter hitmarkerPresenter)
        {
            if (playerCtrl == null) return;
            var so = new SerializedObject(playerCtrl);
            so.FindProperty("_playerCamera").objectReferenceValue = cam;
            so.FindProperty("_flashlight").objectReferenceValue = flashlight;
            so.FindProperty("_weaponHolder").objectReferenceValue = weaponHolder;
            so.FindProperty("_weaponGrip").objectReferenceValue = weaponGrip;
            so.FindProperty("_viewModelCameraRig").objectReferenceValue = vmCamRig;
            so.FindProperty("_hitmarkerPresenter").objectReferenceValue = hitmarkerPresenter;
            so.ApplyModifiedPropertiesWithoutUndo();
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
