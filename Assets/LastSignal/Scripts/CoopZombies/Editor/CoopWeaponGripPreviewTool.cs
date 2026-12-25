using System;
using System.IO;
using System.Text;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.SceneManagement;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Diagnostic and offscreen render verification tool for 1P WradArms and 3P Survivor weapon grips.
    /// Logs exact bone axes, wrist-to-palm offsets, finger curl directions, and weapon mesh geometry,
    /// and renders high-contrast PNGs into the agent scratch folder for visual inspection.
    /// </summary>
    public static class CoopWeaponGripPreviewTool
    {
        private const string WradArmsFbxPath = "Assets/ThirdParty/WradArms/arms.fbx";
        private const string StarterCharPrefabPath = "Assets/ThirdParty/Synty/PolygonStarter/Prefabs/Characters/SM_Chr_Male_01.prefab";
        private const string RifleAimClipPath = "Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Male/Combat/AssaultRifle/HumanM@AssaultRifle_Aim01.fbx";
        private const string PistolAimClipPath = "Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Male/Combat/Gun/HumanM@Gun_Aim01.fbx";
        private const string CatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string WeaponViewModelsDir = "Assets/LastSignal/Prefabs/CoopZombies/ViewModels";

        private const string PreviewOutputDir =
            "/Users/burakcoskun/.gemini/antigravity/brain/b46bcbe8-033d-45a5-a1f5-ed4ab1965794/scratch";

        private static readonly string[] WeaponPrefabFiles =
        {
            "VM_wpn_m9_9mm.prefab",
            "VM_wpn_357_revolver.prefab",
            "VM_wpn_compact_45.prefab",
            "VM_wpn_m870_pump.prefab",
            "VM_wpn_ar556_carbine.prefab",
            "VM_wpn_mk14_scout.prefab",
            "VM_wpn_arc_disruptor.prefab",
            "VM_Crowbar_Proxy.prefab",
        };

        [MenuItem("Last Signal/Coop Zombies/Tools/Dump Rig Axes & Weapon Geometry")]
        public static void DumpRigAndWeaponGeometry()
        {
            var sb = new StringBuilder(8192);
            sb.AppendLine("=== COOP WEAPON GRIP GEOMETRY & BONE AXIS DUMP ===");

            DumpWradArmsAxes(sb);
            DumpThirdPersonStarterAxes(sb);
            DumpAllWeaponGeometries(sb);

            Debug.Log(sb.ToString());
        }

        [MenuItem("Last Signal/Coop Zombies/Tools/Render Arena Reference Shot (Metal GPU)")]
        public static void RenderArenaReferenceShot()
        {
            Directory.CreateDirectory(PreviewOutputDir);

            // Rebuild authored ViewModel rigs, motion profiles, shaders/materials, sconces, and CZ_Arena_AshCreek lighting
            CoopSChar01ViewModelRigAuthoringMenu.BuildAllSChar01Assets();
            CoopSChar02MotionProfileAuthoringMenu.BuildAllSChar02Assets();
            CoopS033LightingAuthoringMenu.BuildAndValidateS033Lighting();

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(CatalogPath);
            if (catalog == null)
                throw new InvalidOperationException($"[GripPreview] Missing catalog at {CatalogPath}");

            Scene arenaScene = EditorSceneManager.OpenScene(CoopS033LightingAuthoringMenu.ArenaScenePath, OpenSceneMode.Single);
            if (!arenaScene.IsValid())
                throw new InvalidOperationException("[GripPreview] Failed to open CZ_Arena_AshCreek.unity.");

            CoopPlayerController player = UnityEngine.Object.FindAnyObjectByType<CoopPlayerController>();
            CoopLightingController lightingCtrl = UnityEngine.Object.FindAnyObjectByType<CoopLightingController>();
            Camera mainCam = player != null && player.ViewCamera != null ? player.ViewCamera : Camera.main;
            if (player == null || mainCam == null)
                throw new InvalidOperationException("[GripPreview] Missing CoopPlayerController / Main Camera in CZ_Arena_AshCreek.");

            Transform camTr = mainCam.transform;
            Transform weaponHolder = camTr.Find("WeaponHolder");
            if (weaponHolder == null)
            {
                weaponHolder = new GameObject("WeaponHolder").transform;
                weaponHolder.SetParent(camTr, false);
            }

            // Aim directly down the courtyard toward North Doorway & flanking emergency sconces
            player.transform.position = new Vector3(0f, 0.05f, -4.0f);
            player.transform.rotation = Quaternion.identity;
            camTr.localRotation = Quaternion.Euler(4.0f, 0f, 0f);

            GameObject armsGo = (GameObject)PrefabUtility.InstantiatePrefab(catalog.FirstPersonArmsPrefab, arenaScene);
            armsGo.transform.SetParent(camTr, false);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            armsGo.transform.localPosition = armsRig.RigLocalPositionOffset;
            armsGo.transform.localRotation = Quaternion.Euler(armsRig.RigLocalEulerOffset);
            armsGo.transform.localScale = armsRig.RigLocalScale;

            GameObject pistolPrefab = catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm"));
            GameObject pistolGo = (GameObject)PrefabUtility.InstantiatePrefab(pistolPrefab, arenaScene);
            pistolGo.transform.SetParent(weaponHolder, false);
            var sockets = pistolGo.GetComponent<WeaponSocketAuthoring>();
            ViewModelMotionProfile m9Profile = catalog.GetViewModelMotionProfile(new WeaponId("wpn_m9_9mm"));

            Vector3 hipPos = m9Profile != null ? m9Profile.HipPositionOffset : new Vector3(0.165f, -0.160f, 0.385f);
            Vector3 hipEuler = m9Profile != null ? m9Profile.HipRotationEuler : new Vector3(1.5f, -6.5f, 0f);
            weaponHolder.localPosition = hipPos;
            weaponHolder.localRotation = Quaternion.Euler(hipEuler);

            var vmCamRig = player.GetComponent<CoopViewModelCameraRig>();
            if (vmCamRig != null)
            {
                vmCamRig.Configure(mainCam, 90f);
                vmCamRig.SyncFov(90f, 0f);
                vmCamRig.SetOverlayActive(true);
            }

            var flashlightCtrl = player.GetComponent<CoopTacticalFlashlightController>();
            if (flashlightCtrl != null)
            {
                flashlightCtrl.Configure(mainCam, player);
                flashlightCtrl.SetAdsOverride(0f);
                flashlightCtrl.TickFlashlight(0f);
            }

            armsRig.AttachWeapon(sockets);
            armsRig.SetVisible(true);
            armsRig.SyncIkTargetsImmediate();
            if (armsRig.RigBuilder != null)
            {
                armsRig.RigBuilder.Build();
                armsRig.RigBuilder.Evaluate(0.016f);
            }
            armsRig.ApplyFingerPoseImmediate();

            try
            {
                if (lightingCtrl != null)
                {
                    lightingCtrl.BindCameraForViaScripting(mainCam, mainCam.transform);
                    lightingCtrl.TransitionTo(ArenaLightingState.PowerOff, 0f);
                    lightingCtrl.TickLighting(0f);
                }
                DynamicGI.UpdateEnvironment();
                CaptureCameraToPng(mainCam, Path.Combine(PreviewOutputDir, "arena_power_off_preview.png"), 1280, 720);

                if (lightingCtrl != null)
                {
                    lightingCtrl.TransitionTo(ArenaLightingState.PowerOn, 0f);
                    lightingCtrl.TickLighting(0f);
                }
                DynamicGI.UpdateEnvironment();
                CaptureCameraToPng(mainCam, Path.Combine(PreviewOutputDir, "arena_power_on_preview.png"), 1280, 720);

                // ADS shot in PowerOff using a fresh arms instance so EditMode RigBuilder PlayableGraph binds cleanly at ADS pose
                if (lightingCtrl != null)
                {
                    lightingCtrl.TransitionTo(ArenaLightingState.PowerOff, 0f);
                    lightingCtrl.TickLighting(0f);
                }
                DynamicGI.UpdateEnvironment();
                if (sockets != null && sockets.AdsPivot != null)
                {
                    armsRig.DetachWeapon();
                    UnityEngine.Object.DestroyImmediate(armsGo);
                    armsGo = (GameObject)PrefabUtility.InstantiatePrefab(catalog.FirstPersonArmsPrefab, arenaScene);
                    armsGo.transform.SetParent(camTr, false);
                    armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
                    armsGo.transform.localPosition = armsRig.RigLocalPositionOffset;
                    armsGo.transform.localRotation = Quaternion.Euler(armsRig.RigLocalEulerOffset);
                    armsGo.transform.localScale = armsRig.RigLocalScale;

                    float eyeRelief = m9Profile != null ? m9Profile.AdsEyeReliefDistance : 0.24f;
                    Quaternion invAdsRot = Quaternion.Inverse(sockets.AdsPivot.localRotation);
                    Vector3 adsLocalOffset = -(invAdsRot * sockets.AdsPivot.localPosition);
                    weaponHolder.localRotation = invAdsRot;
                    weaponHolder.localPosition = new Vector3(0f, 0f, eyeRelief) + adsLocalOffset;
                    vmCamRig?.SyncFov(90f, 1f);
                    if (flashlightCtrl != null)
                    {
                        flashlightCtrl.SetAdsOverride(1f);
                        flashlightCtrl.TickFlashlight(0f);
                    }
                    armsRig.AttachWeapon(sockets);
                    armsRig.SetVisible(true);
                    armsRig.SyncIkTargetsImmediate();
                    if (armsRig.RigBuilder != null)
                    {
                        armsRig.RigBuilder.Build();
                        armsRig.RigBuilder.Evaluate(0.016f);
                    }
                    armsRig.ApplyFingerPoseImmediate();
                    CaptureCameraToPng(mainCam, Path.Combine(PreviewOutputDir, "arena_pistol_ads_preview.png"), 1280, 720);
                }

                Debug.Log($"[GripPreview] Rendered Arena composite previews (PowerOff/PowerOn/ADS) to {PreviewOutputDir}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(pistolGo);
                if (armsGo != null)
                    UnityEngine.Object.DestroyImmediate(armsGo);
            }
        }

        [MenuItem("Last Signal/Coop Zombies/Tools/Render Blackout Eyes & Exit Preview (Metal GPU)")]
        public static void RenderBlackoutEyesAndExitPreview()
        {
            Directory.CreateDirectory(PreviewOutputDir);

            // Rebuild glowing eye zombie rigs and S033 production lighting/EXIT signs without altering 1P ViewModel framing.
            CoopS013ZombieAuthoringMenu.UpdateZombieEyeGlowPrefabs();
            CoopS033LightingAuthoringMenu.BuildAndValidateS033Lighting();

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(CatalogPath);
            if (catalog == null)
                throw new InvalidOperationException($"[GripPreview] Missing catalog at {CatalogPath}");

            Scene arenaScene = EditorSceneManager.OpenScene(CoopS033LightingAuthoringMenu.ArenaScenePath, OpenSceneMode.Single);
            if (!arenaScene.IsValid())
                throw new InvalidOperationException("[GripPreview] Failed to open CZ_Arena_AshCreek.unity.");

            CoopPlayerController player = UnityEngine.Object.FindAnyObjectByType<CoopPlayerController>();
            CoopLightingController lightingCtrl = UnityEngine.Object.FindAnyObjectByType<CoopLightingController>();
            Camera mainCam = player != null && player.ViewCamera != null ? player.ViewCamera : Camera.main;
            if (player == null || mainCam == null)
                throw new InvalidOperationException("[GripPreview] Missing CoopPlayerController / Main Camera in CZ_Arena_AshCreek.");

            Transform camTr = mainCam.transform;
            Transform weaponHolder = camTr.Find("WeaponHolder");
            if (weaponHolder == null)
            {
                weaponHolder = new GameObject("WeaponHolder").transform;
                weaponHolder.SetParent(camTr, false);
            }

            player.transform.position = new Vector3(0f, 0.05f, -4.0f);
            player.transform.rotation = Quaternion.identity;
            camTr.localRotation = Quaternion.Euler(2.0f, 0f, 0f);

            GameObject armsGo = (GameObject)PrefabUtility.InstantiatePrefab(catalog.FirstPersonArmsPrefab, arenaScene);
            armsGo.transform.SetParent(camTr, false);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            armsGo.transform.localPosition = armsRig.RigLocalPositionOffset;
            armsGo.transform.localRotation = Quaternion.Euler(armsRig.RigLocalEulerOffset);
            armsGo.transform.localScale = armsRig.RigLocalScale;

            GameObject pistolPrefab = catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm"));
            GameObject pistolGo = (GameObject)PrefabUtility.InstantiatePrefab(pistolPrefab, arenaScene);
            pistolGo.transform.SetParent(weaponHolder, false);
            var sockets = pistolGo.GetComponent<WeaponSocketAuthoring>();
            ViewModelMotionProfile m9Profile = catalog.GetViewModelMotionProfile(new WeaponId("wpn_m9_9mm"));
            weaponHolder.localPosition = m9Profile != null ? m9Profile.HipPositionOffset : new Vector3(0.155f, -0.145f, 0.375f);
            weaponHolder.localRotation = Quaternion.Euler(m9Profile != null ? m9Profile.HipRotationEuler : new Vector3(1.0f, -5.0f, 0f));

            var vmCamRig = player.GetComponent<CoopViewModelCameraRig>();
            if (vmCamRig != null)
            {
                vmCamRig.Configure(mainCam, 90f);
                vmCamRig.SyncFov(90f, 0f);
                vmCamRig.SetOverlayActive(true);
            }

            var flashlightCtrl = player.GetComponent<CoopTacticalFlashlightController>();
            if (flashlightCtrl != null)
            {
                flashlightCtrl.Configure(mainCam, player);
                flashlightCtrl.SetAdsOverride(0f);
                flashlightCtrl.TickFlashlight(0f);
            }

            armsRig.AttachWeapon(sockets);
            armsRig.SetVisible(true);
            armsRig.SyncIkTargetsImmediate();
            if (armsRig.RigBuilder != null)
            {
                armsRig.RigBuilder.Build();
                armsRig.RigBuilder.Evaluate(0.016f);
            }
            armsRig.ApplyFingerPoseImmediate();

            var spawnedZombies = new System.Collections.Generic.List<GameObject>(3);
            try
            {
                SpawnPreviewZombie(catalog.ShamblerPrefab, ZombieArchetype.Shambler, new Vector3(-1.15f, 0.05f, 3.8f), arenaScene, spawnedZombies);
                SpawnPreviewZombie(catalog.StalkerPrefab, ZombieArchetype.Stalker, new Vector3(0.05f, 0.05f, 6.2f), arenaScene, spawnedZombies);
                SpawnPreviewZombie(catalog.RunnerPrefab, ZombieArchetype.Runner, new Vector3(1.25f, 0.05f, 8.0f), arenaScene, spawnedZombies);

                if (lightingCtrl != null)
                {
                    lightingCtrl.BindCameraForViaScripting(mainCam, mainCam.transform);
                    lightingCtrl.TransitionTo(ArenaLightingState.PowerOff, 0f);
                    lightingCtrl.TickLighting(0f);
                    lightingCtrl.TransitionTo(ArenaLightingState.Blackout, 0f);
                    lightingCtrl.TickLighting(0.25f);
                }
                DynamicGI.UpdateEnvironment();
                CaptureCameraToPng(mainCam, Path.Combine(PreviewOutputDir, "arena_blackout_eyes_preview.png"), 1280, 720);

                // Close-up head shot on zombies to verify millimeter-accurate eye socket placement on B-head
                vmCamRig?.SetOverlayActive(false);
                player.transform.position = new Vector3(-0.55f, 0.05f, 2.0f);
                camTr.localRotation = Quaternion.Euler(0f, -16f, 0f);
                flashlightCtrl?.TickFlashlight(0f);
                CaptureCameraToPng(mainCam, Path.Combine(PreviewOutputDir, "arena_zombie_eyes_closeup.png"), 960, 540);
                Debug.Log($"[GripPreview] Rendered Blackout + Glowing Zombie Eyes previews to {PreviewOutputDir}.");
            }
            finally
            {
                for (int i = 0; i < spawnedZombies.Count; i++)
                {
                    if (spawnedZombies[i] != null)
                        UnityEngine.Object.DestroyImmediate(spawnedZombies[i]);
                }
                UnityEngine.Object.DestroyImmediate(pistolGo);
                if (armsGo != null)
                    UnityEngine.Object.DestroyImmediate(armsGo);
            }
        }

        private static void SpawnPreviewZombie(
            GameObject prefab,
            ZombieArchetype archetype,
            Vector3 worldPos,
            Scene scene,
            System.Collections.Generic.List<GameObject> spawned)
        {
            if (prefab == null)
                return;

            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            CoopZombieEyeGlowController eyeCtrl = go.GetComponent<CoopZombieEyeGlowController>();
            if (eyeCtrl != null)
            {
                eyeCtrl.ConfigureForArchetype(archetype, 1f);
                eyeCtrl.ResetForRespawn();
            }
            spawned.Add(go);
        }

        [MenuItem("Last Signal/Coop Zombies/Tools/Build Grips & Render Preview PNGs")]
        public static void BuildAllAndRenderGripPreviews()
        {
            CoopSChar01ViewModelRigAuthoringMenu.BuildAllSChar01Assets();
            CoopSChar02MotionProfileAuthoringMenu.BuildAllSChar02Assets();
            CoopSChar03ThirdPersonRigAuthoringMenu.BuildAllSChar03Assets();
            RenderGripPreviews();
        }

        [MenuItem("Last Signal/Coop Zombies/Tools/Render Grip Preview PNGs")]
        public static void RenderGripPreviews()
        {
            Directory.CreateDirectory(PreviewOutputDir);

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(CatalogPath);
            if (catalog == null)
                throw new InvalidOperationException($"[GripPreview] Missing catalog at {CatalogPath}");

            Scene previewScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            SceneManager.SetActiveScene(previewScene);

            try
            {
                SetupPreviewLighting(previewScene);

                // 1P Renders
                Render1PWeaponPreview(catalog, "wpn_ar556_carbine", isAds: false, isSideView: false, "grip_1p_rifle_hip.png");
                Render1PWeaponPreview(catalog, "wpn_ar556_carbine", isAds: false, isSideView: true, "grip_1p_rifle_side.png");
                Render1PWeaponPreview(catalog, "wpn_ar556_carbine", isAds: true, isSideView: false, "grip_1p_rifle_ads.png");
                Render1PWeaponPreview(catalog, "wpn_m9_9mm", isAds: false, isSideView: false, "grip_1p_pistol_hip.png");
                Render1PWeaponPreview(catalog, "wpn_m9_9mm", isAds: false, isSideView: true, "grip_1p_pistol_side.png");
                Render1PWeaponPreview(catalog, "wpn_m870_pump", isAds: false, isSideView: false, "grip_1p_shotgun_hip.png");

                // 3P Renders
                Render3PWeaponPreview(catalog, "wpn_ar556_carbine", weaponArchetype: 1, "grip_3p_rifle_side.png");
                Render3PWeaponPreview(catalog, "wpn_m9_9mm", weaponArchetype: 0, "grip_3p_pistol_side.png");

                Debug.Log($"[GripPreview] Rendered all preview PNGs to {PreviewOutputDir}");
            }
            catch (Exception)
            {
                throw;
            }
        }

        private static void SetupPreviewLighting(Scene scene)
        {
            CreateDirLight(scene, "KeyLight", new Vector3(32f, 28f, 0f), Color.white, 1.65f);
            CreateDirLight(scene, "LeftFillLight", new Vector3(25f, -45f, 0f), new Color(0.92f, 0.94f, 1.0f), 1.15f);
            CreateDirLight(scene, "RimLight", new Vector3(18f, 165f, 0f), new Color(1.0f, 0.95f, 0.90f), 0.75f);
        }

        private static void CreateDirLight(Scene scene, string name, Vector3 euler, Color color, float intensity)
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.rotation = Quaternion.Euler(euler);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.cullingMask = ~0;
            light.shadows = LightShadows.None;
        }

        private static void Render1PWeaponPreview(
            CoopPolygonThemeCatalog catalog,
            string weaponId,
            bool isAds,
            bool isSideView,
            string fileName)
        {
            if (catalog.FirstPersonArmsPrefab == null)
                throw new InvalidOperationException("[GripPreview] Catalog missing FirstPersonArmsPrefab.");

            GameObject weaponPrefab = catalog.GetWeaponViewModel(new WeaponId(weaponId));
            if (weaponPrefab == null)
                throw new InvalidOperationException($"[GripPreview] Missing weapon prefab for {weaponId}");

            var camRoot = new GameObject("Preview1PCam");
            Scene camScene = SceneManager.GetActiveScene();
            SceneManager.MoveGameObjectToScene(camRoot, camScene);
            camRoot.transform.position = Vector3.zero;
            camRoot.transform.rotation = Quaternion.identity;

            Camera povCam = camRoot.AddComponent<Camera>();
            povCam.clearFlags = CameraClearFlags.SolidColor;
            povCam.backgroundColor = new Color(0.13f, 0.15f, 0.19f, 1f);
            povCam.nearClipPlane = 0.015f;
            povCam.farClipPlane = 10f;
            povCam.fieldOfView = 58f;
            povCam.cullingMask = (1 << CoopWeaponViewModelRig.ViewModelLayer) | 1;

            var weaponHolder = new GameObject("WeaponHolder").transform;
            weaponHolder.SetParent(camRoot.transform, false);

            GameObject armsGo = (GameObject)PrefabUtility.InstantiatePrefab(catalog.FirstPersonArmsPrefab, camScene);
            armsGo.transform.SetParent(camRoot.transform, false);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            armsGo.transform.localPosition = armsRig.RigLocalPositionOffset;
            armsGo.transform.localRotation = Quaternion.Euler(armsRig.RigLocalEulerOffset);
            armsGo.transform.localScale = armsRig.RigLocalScale;

            GameObject weaponGo = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefab, camScene);
            weaponGo.transform.SetParent(weaponHolder, false);
            var vmRig = weaponGo.GetComponent<CoopWeaponViewModelRig>();
            var sockets = weaponGo.GetComponent<WeaponSocketAuthoring>();
            ViewModelMotionProfile profile = catalog.GetViewModelMotionProfile(new WeaponId(weaponId));

            Vector3 hipPos = profile != null ? profile.HipPositionOffset
                : (vmRig != null ? vmRig.HipPositionOffset : new Vector3(0.20f, -0.18f, 0.42f));
            Vector3 hipEuler = profile != null ? profile.HipRotationEuler
                : (vmRig != null ? vmRig.HipRotationEuler : Vector3.zero);

            if (isAds && sockets != null && sockets.AdsPivot != null)
            {
                float eyeRelief = profile != null ? profile.AdsEyeReliefDistance
                    : (vmRig != null ? vmRig.AdsSightDistance : 0.24f);
                Quaternion invAdsRot = Quaternion.Inverse(sockets.AdsPivot.localRotation);
                Vector3 adsLocalOffset = -(invAdsRot * sockets.AdsPivot.localPosition);
                weaponHolder.localRotation = invAdsRot;
                weaponHolder.localPosition = new Vector3(0f, 0f, eyeRelief) + adsLocalOffset;
                povCam.fieldOfView = 46f;
            }
            else
            {
                weaponHolder.localPosition = hipPos;
                weaponHolder.localRotation = Quaternion.Euler(hipEuler);
            }

            // Force Awake & Evaluate TwoBoneIK
            armsRig.AttachWeapon(sockets);
            armsRig.SetVisible(true);
            armsRig.SyncIkTargetsImmediate();
            if (armsRig.RigBuilder != null)
            {
                armsRig.RigBuilder.Build();
                armsRig.RigBuilder.Evaluate(0.016f);
            }
            armsRig.ApplyFingerPoseImmediate();

            Camera renderCam = povCam;
            GameObject sideCamGo = null;
            if (isSideView)
            {
                sideCamGo = new GameObject("PreviewSideCam");
                SceneManager.MoveGameObjectToScene(sideCamGo, camScene);
                Vector3 focus = weaponHolder.position + new Vector3(-0.04f, -0.02f, 0.04f);
                sideCamGo.transform.position = focus + new Vector3(-0.44f, 0.14f, 0.08f);
                sideCamGo.transform.LookAt(focus, Vector3.up);
                renderCam = sideCamGo.AddComponent<Camera>();
                renderCam.clearFlags = CameraClearFlags.SolidColor;
                renderCam.backgroundColor = new Color(0.13f, 0.15f, 0.19f, 1f);
                renderCam.nearClipPlane = 0.015f;
                renderCam.farClipPlane = 10f;
                renderCam.fieldOfView = 42f;
                renderCam.cullingMask = (1 << CoopWeaponViewModelRig.ViewModelLayer) | 1;
            }

            try
            {
                CaptureCameraToPng(renderCam, Path.Combine(PreviewOutputDir, fileName), 1024, 768);
            }
            finally
            {
                if (sideCamGo != null)
                    UnityEngine.Object.DestroyImmediate(sideCamGo);
                UnityEngine.Object.DestroyImmediate(camRoot);
            }
        }

        private static void Render3PWeaponPreview(
            CoopPolygonThemeCatalog catalog,
            string weaponId,
            int weaponArchetype,
            string fileName)
        {
            if (catalog.ThirdPersonSurvivorPrefab == null)
                throw new InvalidOperationException("[GripPreview] Catalog missing ThirdPersonSurvivorPrefab.");

            GameObject weaponPrefab = catalog.GetWeaponViewModel(new WeaponId(weaponId));
            if (weaponPrefab == null)
                throw new InvalidOperationException($"[GripPreview] Missing weapon prefab for {weaponId}");

            Scene scene = SceneManager.GetActiveScene();
            GameObject tpGo = (GameObject)PrefabUtility.InstantiatePrefab(catalog.ThirdPersonSurvivorPrefab, scene);
            tpGo.transform.position = Vector3.zero;
            tpGo.transform.rotation = Quaternion.identity;

            var tpRig = tpGo.GetComponent<CoopThirdPersonRigController>();
            GameObject weaponGo = (GameObject)PrefabUtility.InstantiatePrefab(weaponPrefab, scene);
            var sockets = weaponGo.GetComponent<WeaponSocketAuthoring>();

            // Build RigBuilder BEFORE setting Animator parameters (Build() rebinds Animator), then step Animator cleanly
            tpRig.AttachWorldWeapon(sockets);
            if (tpRig.RigBuilder != null)
                tpRig.RigBuilder.Build();
            tpRig.ApplyLocomotion(0f, 0f, false, false, true);
            tpRig.ApplyUpperBodyState(0f, weaponArchetype, isAds: true, isDowned: false, isReviving: false);
            if (tpRig.Animator != null)
            {
                for (int step = 0; step < 15; step++)
                {
                    tpRig.SyncThirdPersonIkImmediate(0f);
                    tpRig.Animator.Update(0.05f);
                }
            }
            tpRig.SyncThirdPersonIkImmediate(0f);

            Transform hips = tpRig.Animator != null ? tpRig.Animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            Transform head = tpRig.Animator != null ? tpRig.Animator.GetBoneTransform(HumanBodyBones.Head) : null;
            Transform rightShoulder = tpRig.Animator != null ? tpRig.Animator.GetBoneTransform(HumanBodyBones.RightShoulder) : null;
            Transform rightHand = tpRig.Animator != null ? tpRig.Animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            Transform leftHand = tpRig.Animator != null ? tpRig.Animator.GetBoneTransform(HumanBodyBones.LeftHand) : null;
            float leftHandDist = (leftHand != null && sockets != null && sockets.LeftHandGrip != null)
                ? Vector3.Distance(leftHand.position, sockets.LeftHandGrip.position)
                : -1f;
            Debug.Log($"[GripPreview 3P] {weaponId} (arch={weaponArchetype}): Hips={(hips ? hips.position.ToString("F3") : "null")}, " +
                $"Head={(head ? head.position.ToString("F3") : "null")}, Shoulder={(rightShoulder ? rightShoulder.position.ToString("F3") : "null")}, " +
                $"RHand={(rightHand ? rightHand.position.ToString("F3") : "null")}, LHand={(leftHand ? leftHand.position.ToString("F3") : "null")}, " +
                $"LHandDist={leftHandDist:F4}, Wpn={(weaponGo ? weaponGo.transform.position.ToString("F3") : "null")}, WpnFwd={(weaponGo ? weaponGo.transform.forward.ToString("F3") : "null")}");

            var sideCamGo = new GameObject("Preview3PSideCam");
            SceneManager.MoveGameObjectToScene(sideCamGo, scene);
            // Right-side profile matching reference Image 2 dynamically framed around RightShoulder + torso
            Vector3 focus = rightShoulder != null
                ? rightShoulder.position + new Vector3(0f, -0.06f, 0.16f)
                : new Vector3(0f, 1.24f, 0.16f);
            sideCamGo.transform.position = focus + new Vector3(1.55f, 0.02f, 0.04f);
            sideCamGo.transform.LookAt(focus, Vector3.up);
            Camera cam = sideCamGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.14f, 0.16f, 0.20f, 1f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 20f;
            cam.fieldOfView = 38f;
            cam.cullingMask = ~0;

            try
            {
                CaptureCameraToPng(cam, Path.Combine(PreviewOutputDir, fileName), 1024, 768);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sideCamGo);
                UnityEngine.Object.DestroyImmediate(tpGo);
                if (weaponGo != null)
                    UnityEngine.Object.DestroyImmediate(weaponGo);
            }
        }

        private static void CaptureCameraToPng(Camera cam, string filePath, int width, int height)
        {
            RenderTexture rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            RenderTexture prevActive = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            byte[] png = tex.EncodeToPNG();
            File.WriteAllBytes(filePath, png);

            cam.targetTexture = null;
            RenderTexture.active = prevActive;
            RenderTexture.ReleaseTemporary(rt);
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void DumpWradArmsAxes(StringBuilder sb)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(WradArmsFbxPath);
            if (fbx == null)
            {
                sb.AppendLine("[ERROR] Missing WradArms FBX.");
                return;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            try
            {
                Transform bicepR = FindChildRecursive(inst.transform, "bicep.r");
                Transform forearmR = FindChildRecursive(inst.transform, "forearm.r");
                Transform wristR = FindChildRecursive(inst.transform, "wrist.r");
                Transform socketR = FindChildRecursive(inst.transform, "socket.r");
                Transform bicepL = FindChildRecursive(inst.transform, "bicep.l");
                Transform forearmL = FindChildRecursive(inst.transform, "forearm.l");
                Transform wristL = FindChildRecursive(inst.transform, "wrist.l");
                Transform socketL = FindChildRecursive(inst.transform, "socket.l");

                float armSpan = Vector3.Distance(bicepR.position, wristR.position);
                float normalizedScale = armSpan > 3.0f ? 0.52f / armSpan : 1f;

                sb.AppendLine($"--- WRAD ARMS (armSpan={armSpan:F4}, scale={normalizedScale:F5}) ---");
                DumpBoneAxes(sb, "bicep.r", bicepR);
                DumpBoneAxes(sb, "forearm.r", forearmR);
                DumpBoneAxes(sb, "wrist.r", wristR);
                DumpBoneAxes(sb, "socket.r", socketR);
                DumpBoneAxes(sb, "bicep.l", bicepL);
                DumpBoneAxes(sb, "forearm.l", forearmL);
                DumpBoneAxes(sb, "wrist.l", wristL);
                DumpBoneAxes(sb, "socket.l", socketL);

                LogHandGeometry(sb, "RIGHT", wristR, socketR, normalizedScale);
                LogHandGeometry(sb, "LEFT", wristL, socketL, normalizedScale);
                LogFingerCurlAxes(sb, "RIGHT", wristR, ".r");
                LogFingerCurlAxes(sb, "LEFT", wristL, ".l");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        private static void LogHandGeometry(StringBuilder sb, string label, Transform wrist, Transform socket, float scale)
        {
            string suffix = label == "RIGHT" ? ".r" : ".l";
            Transform idx1 = FindChildRecursive(wrist, "finger_index1" + suffix);
            Transform mid1 = FindChildRecursive(wrist, "finger_middle1" + suffix);
            Transform pnk1 = FindChildRecursive(wrist, "finger_pinky1" + suffix);
            Transform thm1 = FindChildRecursive(wrist, "finger_thumb1" + suffix);

            Vector3 wristToSocketLocal = socket != null ? wrist.InverseTransformPoint(socket.position) : Vector3.zero;
            Vector3 wristToMidLocal = mid1 != null ? wrist.InverseTransformPoint(mid1.position) : Vector3.zero;
            Vector3 wristToThumbLocal = thm1 != null ? wrist.InverseTransformPoint(thm1.position) : Vector3.zero;
            Vector3 wristToIdxLocal = idx1 != null ? wrist.InverseTransformPoint(idx1.position) : Vector3.zero;
            Vector3 wristToPnkLocal = pnk1 != null ? wrist.InverseTransformPoint(pnk1.position) : Vector3.zero;

            // Compute palm center as midpoint of index1..pinky1 (proximal knuckles) projected 35% back toward wrist
            Vector3 knuckleMidLocal = (wristToIdxLocal + wristToMidLocal + wristToPnkLocal) / 3f;
            Vector3 palmCenterLocal = knuckleMidLocal * 0.65f;

            sb.AppendLine($"[{label} HAND LOCAL IN WRIST] " +
                $"socketLocal={wristToSocketLocal:F4} (scaled={wristToSocketLocal * scale:F4}), " +
                $"knuckleMidLocal={knuckleMidLocal:F4} (scaled={knuckleMidLocal * scale:F4}), " +
                $"palmCenterLocal={palmCenterLocal:F4} (scaled={palmCenterLocal * scale:F4}), " +
                $"mid1Dir={wristToMidLocal.normalized:F4}, thumb1Local={wristToThumbLocal:F4} (dir={wristToThumbLocal.normalized:F4}), " +
                $"idxToPnk={(wristToPnkLocal - wristToIdxLocal).normalized:F4}");
        }

        private static void LogFingerCurlAxes(StringBuilder sb, string label, Transform wrist, string suffix)
        {
            Transform socket = FindChildRecursive(wrist, "socket" + suffix);
            string[] names = { "finger_index", "finger_middle", "finger_ring", "finger_pinky", "finger_thumb" };
            for (int i = 0; i < names.Length; i++)
            {
                Transform b1 = FindChildRecursive(wrist, names[i] + "1" + suffix);
                Transform b2 = FindChildRecursive(wrist, names[i] + "2" + suffix);
                Transform b3 = FindChildRecursive(wrist, names[i] + "3" + suffix);
                if (b1 == null || b2 == null)
                    continue;

                Vector3 boneDirLocal = b1.InverseTransformPoint(b2.position).normalized;
                Vector3 palmPosInB1 = socket != null ? b1.InverseTransformPoint(socket.position) : b1.InverseTransformPoint(wrist.position);
                sb.AppendLine($"  [{label} FINGER] {names[i]}1: pos={b1.position:F3} localEuler={b1.localEulerAngles:F1} " +
                    $"b1->b2(in b1)={boneDirLocal:F3} socketInB1={palmPosInB1.normalized:F3} " +
                    $"localAxesInWrist: R={wrist.InverseTransformDirection(b1.right):F3} U={wrist.InverseTransformDirection(b1.up):F3} F={wrist.InverseTransformDirection(b1.forward):F3}");
                if (b3 != null)
                {
                    Vector3 b2ToB3 = b2.InverseTransformPoint(b3.position).normalized;
                    Vector3 palmInB2 = socket != null ? b2.InverseTransformPoint(socket.position) : b2.InverseTransformPoint(wrist.position);
                    sb.AppendLine($"    {names[i]}2: b2->b3(in b2)={b2ToB3:F3} socketInB2={palmInB2.normalized:F3}");
                }
            }
        }

        private static void DumpThirdPersonStarterAxes(StringBuilder sb)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StarterCharPrefabPath);
            if (prefab == null)
            {
                sb.AppendLine("[ERROR] Missing Starter char.");
                return;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                Animator anim = inst.GetComponent<Animator>();
                Log3PPoseSummary(sb, "BindPose", anim);

                AnimationClip idleClip = ExtractFirstClip("Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Male/Idles/HumanM@MilitaryIdle01.fbx");
                if (idleClip != null)
                {
                    idleClip.SampleAnimation(inst, 0f);
                    Log3PPoseSummary(sb, "MilitaryIdle01", anim);
                }

                AnimationClip preciseClip = ExtractFirstClip("Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Male/Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01.fbx");
                if (preciseClip != null)
                {
                    preciseClip.SampleAnimation(inst, 0f);
                    Log3PPoseSummary(sb, "AssaultRifle_AimPrecise01", anim);
                }

                AnimationClip rifleClip = ExtractFirstClip(RifleAimClipPath);
                if (rifleClip != null)
                    rifleClip.SampleAnimation(inst, 0f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(inst);
            }

            // Probe PF_Survivor_3P_Starter Animator vs RigBuilder Hips height
            GameObject starter3P = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/LastSignal/Prefabs/Characters/PF_Survivor_3P_Starter.prefab");
            if (starter3P != null)
            {
                GameObject p = (GameObject)PrefabUtility.InstantiatePrefab(starter3P);
                try
                {
                    var ctrl = p.GetComponent<CoopThirdPersonRigController>();
                    ctrl.Animator.Rebind();
                    ctrl.ApplyLocomotion(0f, 0f, false, false, true);
                    ctrl.ApplyUpperBodyState(0f, 1, true, false, false);
                    for (int s = 0; s < 10; s++) ctrl.Animator.Update(0.05f);
                    Log3PPoseSummary(sb, "Starter_AnimOnly", ctrl.Animator);

                    ctrl.IkRig.weight = 0f;
                    ctrl.RigBuilder.Build();
                    for (int s = 0; s < 5; s++) ctrl.Animator.Update(0.05f);
                    Log3PPoseSummary(sb, "Starter_RigWeight0", ctrl.Animator);

                    ctrl.IkRig.weight = 1f;
                    ctrl.RigBuilder.Evaluate(0.016f);
                    Log3PPoseSummary(sb, "Starter_RigWeight1", ctrl.Animator);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(p);
                }
            }
        }

        private static void DumpAllWeaponGeometries(StringBuilder sb)
        {
            sb.AppendLine("--- WEAPON PREFAB GEOMETRY ---");
            for (int i = 0; i < WeaponPrefabFiles.Length; i++)
            {
                string path = $"{WeaponViewModelsDir}/{WeaponPrefabFiles[i]}";
                GameObject contents = PrefabUtility.LoadPrefabContents(path);
                if (contents == null)
                    continue;
                try
                {
                    sb.AppendLine($"WEAPON: {WeaponPrefabFiles[i]}");
                    Matrix4x4 worldToRoot = contents.transform.worldToLocalMatrix;
                    MeshFilter[] filters = contents.GetComponentsInChildren<MeshFilter>(true);

                    Bounds total = default;
                    bool hasTotal = false;

                    for (int f = 0; f < filters.Length; f++)
                    {
                        Mesh mesh = filters[f].sharedMesh;
                        if (mesh == null)
                            continue;
                        Matrix4x4 toRoot = worldToRoot * filters[f].transform.localToWorldMatrix;
                        Vector3[] verts = mesh.vertices;
                        Bounds part = default;
                        for (int v = 0; v < verts.Length; v++)
                        {
                            Vector3 p = toRoot.MultiplyPoint3x4(verts[v]);
                            if (v == 0) part = new Bounds(p, Vector3.zero);
                            else part.Encapsulate(p);

                            if (!hasTotal) { total = new Bounds(p, Vector3.zero); hasTotal = true; }
                            else total.Encapsulate(p);
                        }
                        sb.AppendLine($"  Part [{filters[f].name}] min={part.min:F4} max={part.max:F4} center={part.center:F4}");
                    }

                    sb.AppendLine($"  TOTAL ROOT BOUNDS: min={total.min:F4} max={total.max:F4} size={total.size:F4}");

                    // 8 Z-slices from min.z to max.z
                    if (hasTotal && total.size.z > 0.01f)
                    {
                        int slices = 8;
                        for (int s = 0; s < slices; s++)
                        {
                            float z0 = Mathf.Lerp(total.min.z, total.max.z, s / (float)slices);
                            float z1 = Mathf.Lerp(total.min.z, total.max.z, (s + 1) / (float)slices);
                            Bounds sliceBounds = default;
                            bool hasSlice = false;
                            for (int f = 0; f < filters.Length; f++)
                            {
                                Mesh mesh = filters[f].sharedMesh;
                                if (mesh == null) continue;
                                Matrix4x4 toRoot = worldToRoot * filters[f].transform.localToWorldMatrix;
                                Vector3[] verts = mesh.vertices;
                                for (int v = 0; v < verts.Length; v++)
                                {
                                    Vector3 p = toRoot.MultiplyPoint3x4(verts[v]);
                                    if (p.z >= z0 && p.z <= z1)
                                    {
                                        if (!hasSlice) { sliceBounds = new Bounds(p, Vector3.zero); hasSlice = true; }
                                        else sliceBounds.Encapsulate(p);
                                    }
                                }
                            }
                            if (hasSlice)
                            {
                                sb.AppendLine($"    Slice[{s}] z=[{z0:F3}..{z1:F3}] x=[{sliceBounds.min.x:F3}..{sliceBounds.max.x:F3}] y=[{sliceBounds.min.y:F3}..{sliceBounds.max.y:F3}]");
                            }
                        }
                    }

                    var sockets = contents.GetComponent<WeaponSocketAuthoring>();
                    if (sockets != null)
                    {
                        sb.AppendLine($"  Existing Sockets: R={(sockets.RightHandGrip ? sockets.RightHandGrip.localPosition.ToString("F4") : "null")} " +
                            $"L={(sockets.LeftHandGrip ? sockets.LeftHandGrip.localPosition.ToString("F4") : "null")} " +
                            $"ADS={(sockets.AdsPivot ? sockets.AdsPivot.localPosition.ToString("F4") : "null")} " +
                            $"Muzzle={(sockets.Muzzle ? sockets.Muzzle.localPosition.ToString("F4") : "null")}");
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
        }

        private static void Log3PPoseSummary(StringBuilder sb, string label, Animator anim)
        {
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            Transform rShoulder = anim.GetBoneTransform(HumanBodyBones.RightShoulder);
            Transform rHand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            Transform lHand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            sb.AppendLine($"  [3P {label}] Hips={(hips ? hips.position.ToString("F3") : "null")}, " +
                $"Chest={(chest ? chest.position.ToString("F3") : "null")} fwd={(chest ? chest.forward.ToString("F3") : "null")}, " +
                $"Head={(head ? head.position.ToString("F3") : "null")}, " +
                $"RShoulder={(rShoulder ? rShoulder.position.ToString("F3") : "null")}, " +
                $"RHand={(rHand ? rHand.position.ToString("F3") : "null")}, " +
                $"LHand={(lHand ? lHand.position.ToString("F3") : "null")}");
        }

        private static void DumpBoneAxes(StringBuilder sb, string label, Transform t)
        {
            if (t == null)
            {
                sb.AppendLine($"  {label}: NULL");
                return;
            }
            sb.AppendLine($"  {label}: worldPos={t.position:F4} localPos={t.localPosition:F4} worldRot={t.rotation.eulerAngles:F1} " +
                $"R={t.right:F3} U={t.up:F3} F={t.forward:F3}");
        }

        private static Transform FindChildRecursive(Transform parent, string exactName)
        {
            if (parent == null) return null;
            if (parent.name == exactName) return parent;
            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform found = FindChildRecursive(parent.GetChild(i), exactName);
                if (found != null) return found;
            }
            return null;
        }

        private static AnimationClip ExtractFirstClip(string fbxPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }
            return null;
        }
    }
}
