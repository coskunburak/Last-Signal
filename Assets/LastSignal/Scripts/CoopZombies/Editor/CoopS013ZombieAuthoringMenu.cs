using System.IO;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S013 WP-02 Editor Authoring Pipeline:
    /// Builds URP/Lit zombie archetype materials, AC_CoopZombie AnimatorController (Base Layer + Hit Overlay),
    /// and all 6 hybrid zombie prefabs (PF_Zombie_Shambler .. PF_Zombie_SignalHusk) with separated
    /// anatomical hitboxes (CoopZombieHitbox + ZombieHitRegion) and registers them in CoopPolygonThemeCatalog.asset.
    /// Assets/ThirdParty/ is strictly read-only.
    /// </summary>
    public static class CoopS013ZombieAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/6. Build S013 Hybrid Zombie Prefabs & Animator";

        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string MeshesDir = "Assets/LastSignal/Art/LowPolyArena/Meshes";
        private const string SharedMaterialsDir = "Assets/LastSignal/Materials";
        private const string EyeGlowMaterialPath = SharedMaterialsDir + "/M_ZombieEyes_HDR_Red.mat";
        private const string AnimControllerDir = "Assets/LastSignal/Animations/CoopZombies";
        private const string AnimControllerPath = AnimControllerDir + "/AC_CoopZombie.controller";
        private const string PrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/Zombies";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        private const string ZombieModelPath = "Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations/Model/ZombieModel.fbx";
        private const string ZombieTexturePath = "Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations/Materials/ZombieTexture.tga";
        private const string HitUpperBodyMaskPath = "Assets/LastSignal/Animations/Zombie/Controllers/LS_Zombie_HitUpperBody.mask";

        private const string MixamoDir = "Assets/ThirdParty/Animation/mixamo zombie animation";
        private const string IdleClipFbxPath = MixamoDir + "/Zombie Idle.fbx";
        private const string WalkClipFbxPath = MixamoDir + "/Walking.fbx";
        private const string RunClipFbxPath = MixamoDir + "/Zombie Running.fbx";
        private const string CrawlClipFbxPath = MixamoDir + "/Zombie Crawl (1).fbx";
        private const string AttackClipFbxPath = MixamoDir + "/Zombie Attack (2).fbx";
        private const string KickAttackClipFbxPath = MixamoDir + "/Zombie Kicking.fbx";
        private const string HitReactClipFbxPath = MixamoDir + "/Zombie Reaction Hit.fbx";
        private const string TurnClipFbxPath = MixamoDir + "/Zombie Turn.fbx";
        private const string DeathClipFbxPath = MixamoDir + "/Zombie Death (1).fbx";
        private const string DyingClipFbxPath = MixamoDir + "/Zombie Dying (1).fbx";

        [MenuItem(MenuPath)]
        public static void BuildZombiePrefabsAndRegisterCatalog()
        {
            if (!VerifyRequiredSourceAssets())
                return;

            ConfigureMixamoZombieFbxImporters();

            EnsureFolder(MaterialsDir);
            EnsureFolder(MeshesDir);
            EnsureFolder(SharedMaterialsDir);
            EnsureFolder(AnimControllerDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder("Assets/LastSignal/Config");

            GameObject zombieModelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ZombieModelPath);
            Texture2D zombieTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(ZombieTexturePath);
            AvatarMask upperBodyMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(HitUpperBodyMaskPath);
            CoopPolygonThemeCatalog catalog = GetOrCreateThemeCatalog();

            AnimatorController controller = BuildAnimatorController(upperBodyMask, catalog);
            if (controller == null)
            {
                Debug.LogError("[CoopZombies][S013] Failed to create AC_CoopZombie.controller.");
                return;
            }

            Material shamblerMat = CreateOrUpdateZombieMaterial(
                "LP_Zombie_Shambler", zombieTexture, new Color(0.58f, 0.66f, 0.58f, 1f), 0.16f);
            Material runnerMat = CreateOrUpdateZombieMaterial(
                "LP_Zombie_Runner", zombieTexture, new Color(0.78f, 0.44f, 0.40f, 1f), 0.18f);
            Material howlerMat = CreateOrUpdateZombieMaterial(
                "LP_Zombie_Howler", zombieTexture, new Color(0.84f, 0.66f, 0.34f, 1f), 0.22f, new Color(0.55f, 0.36f, 0.06f, 1f));
            Material riotMat = CreateOrUpdateZombieMaterial(
                "LP_Zombie_ArmoredRiot", zombieTexture, new Color(0.36f, 0.44f, 0.56f, 1f), 0.40f);
            Material stalkerMat = CreateOrUpdateZombieMaterial(
                "LP_Zombie_Stalker", zombieTexture, new Color(0.30f, 0.38f, 0.44f, 1f), 0.22f, new Color(0.08f, 0.44f, 0.58f, 1f));
            Material huskMat = CreateOrUpdateZombieMaterial(
                "LP_Zombie_SignalHusk", zombieTexture, new Color(0.74f, 0.28f, 0.36f, 1f), 0.24f, new Color(0.65f, 0.08f, 0.16f, 1f));
            Material eyeGlowMat = CreateOrUpdateEyeGlowMaterial();

            GameObject shamblerPrefab = BuildArchetypePrefab(ZombieArchetype.Shambler, 1.00f, zombieModelAsset, controller, shamblerMat, eyeGlowMat);
            GameObject runnerPrefab = BuildArchetypePrefab(ZombieArchetype.Runner, 0.95f, zombieModelAsset, controller, runnerMat, eyeGlowMat);
            GameObject howlerPrefab = BuildArchetypePrefab(ZombieArchetype.Howler, 1.00f, zombieModelAsset, controller, howlerMat, eyeGlowMat);
            GameObject riotPrefab = BuildArchetypePrefab(ZombieArchetype.ArmoredRiot, 1.12f, zombieModelAsset, controller, riotMat, eyeGlowMat);
            GameObject stalkerPrefab = BuildArchetypePrefab(ZombieArchetype.Stalker, 1.00f, zombieModelAsset, controller, stalkerMat, eyeGlowMat);
            GameObject huskPrefab = BuildArchetypePrefab(ZombieArchetype.SignalHusk, 1.35f, zombieModelAsset, controller, huskMat, eyeGlowMat);

            catalog = GetOrCreateThemeCatalog();
            catalog.ShamblerPrefab = shamblerPrefab;
            catalog.RunnerPrefab = runnerPrefab;
            catalog.HowlerPrefab = howlerPrefab;
            catalog.ArmoredRiotPrefab = riotPrefab;
            catalog.StalkerPrefab = stalkerPrefab;
            catalog.SignalHuskPrefab = huskPrefab;

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Selection.activeObject = catalog;
            EditorGUIUtility.PingObject(catalog);
            Debug.Log("[CoopZombies][S013] Built AC_CoopZombie.controller, 6 archetype materials/prefabs, and registered CoopPolygonThemeCatalog.");
        }

        [MenuItem("Last Signal/Coop Zombies/Rebuild Production Zombie & Pickup Prefabs")]
        public static void RebuildProductionZombieAndPickupPrefabs()
        {
            CoopS015ArchetypesAuthoringMenu.BuildAndValidateS015ArchetypesPrefabs();
            CoopZombieRagdollPrefabBaker.BakeAllZombiePrefabs(out int scannedCount);
            CoopS017StationsAuthoringMenu.BuildEquipmentPrefabsAndBindCatalog();
            CoopS018SupplyBoxAndPowerUpsAuthoringMenu.BuildPowerUpPrefabsAndBindCatalog();
            CoopMapTopologyAuditEditorTool.RebuildBarricadePlankPrefabAndBindCatalog();
            CoopS011AudioAuthoringMenu.BuildPriorityAudioCatalog();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[CoopZombies][Production] Rebuilt all 6 zombie prefabs (ragdolls baked on {scannedCount} prefabs), sculpted ArmorPlate/PowerUp/BarricadePlank prefabs, and bound audio catalog cleanly.");
        }

        [MenuItem("Last Signal/Coop Zombies/17. Update HDR Glowing Eyes on Zombie Prefabs")]
        public static void UpdateZombieEyeGlowPrefabs()
        {
            EnsureFolder(SharedMaterialsDir);
            Material eyeGlowMat = CreateOrUpdateEyeGlowMaterial();

            ZombieArchetype[] archetypes =
            {
                ZombieArchetype.Shambler,
                ZombieArchetype.Runner,
                ZombieArchetype.Howler,
                ZombieArchetype.ArmoredRiot,
                ZombieArchetype.Stalker,
                ZombieArchetype.SignalHusk
            };

            for (int i = 0; i < archetypes.Length; i++)
            {
                ZombieArchetype archetype = archetypes[i];
                string prefabPath = $"{PrefabsDir}/PF_Zombie_{archetype}.prefab";
                GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
                if (contents == null)
                {
                    Debug.LogWarning($"[CoopZombies][WP-01] Could not load prefab at {prefabPath}.");
                    continue;
                }

                try
                {
                    RemoveExistingChildRecursive(contents.transform, "LeftEyeGlow");
                    RemoveExistingChildRecursive(contents.transform, "RightEyeGlow");

                    if (archetype == ZombieArchetype.Stalker)
                    {
                        DisableSignifierRenderer(contents.transform.Find("StalkerEyeGlow_L"));
                        DisableSignifierRenderer(contents.transform.Find("StalkerEyeGlow_R"));
                    }

                    Vector3 savedPos = contents.transform.position;
                    Quaternion savedRot = contents.transform.rotation;
                    contents.transform.position = Vector3.zero;
                    contents.transform.rotation = Quaternion.identity;

                    float rootScale = contents.transform.localScale.x > 0.01f ? contents.transform.localScale.x : 1f;
                    AttachHeadMountedEyeGlowRig(contents, archetype, rootScale, eyeGlowMat);

                    contents.transform.position = savedPos;
                    contents.transform.rotation = savedRot;

                    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CoopZombies][WP-01] Updated HDR glowing eye rigs & CoopZombieEyeGlowController on all 6 zombie prefabs cleanly.");
        }

        private static void RemoveExistingChildRecursive(Transform root, string targetName)
        {
            Transform found = FindChildRecursive(root, targetName);
            while (found != null)
            {
                Object.DestroyImmediate(found.gameObject);
                found = FindChildRecursive(root, targetName);
            }
        }

        private static void DisableSignifierRenderer(Transform tr)
        {
            if (tr == null)
                return;
            Renderer r = tr.GetComponent<Renderer>();
            if (r != null)
                r.enabled = false;
        }

        private static bool VerifyRequiredSourceAssets()
        {
            string[] requiredPaths =
            {
                ZombieModelPath,
                ZombieTexturePath,
                HitUpperBodyMaskPath,
                IdleClipFbxPath,
                WalkClipFbxPath,
                RunClipFbxPath,
                CrawlClipFbxPath,
                AttackClipFbxPath,
                KickAttackClipFbxPath,
                HitReactClipFbxPath,
                TurnClipFbxPath,
                DeathClipFbxPath,
                DyingClipFbxPath
            };

            for (int i = 0; i < requiredPaths.Length; i++)
            {
                string path = requiredPaths[i];
                if (!File.Exists(path))
                {
                    Debug.LogError($"[CoopZombies][S013] Missing required source asset: {path}");
                    return false;
                }
            }

            return true;
        }

        private static void ConfigureMixamoZombieFbxImporters()
        {
            ConfigureMixamoFbx(IdleClipFbxPath, "Mixamo_Zombie_Idle", loopTime: true, useOriginalPositionY: false);
            ConfigureMixamoFbx(WalkClipFbxPath, "Mixamo_Zombie_Walk", loopTime: true, useOriginalPositionY: false);
            ConfigureMixamoFbx(RunClipFbxPath, "Mixamo_Zombie_Run", loopTime: true, useOriginalPositionY: false);
            ConfigureMixamoFbx(CrawlClipFbxPath, "Mixamo_Zombie_Crawl", loopTime: true, useOriginalPositionY: true);
            ConfigureMixamoFbx(AttackClipFbxPath, "Mixamo_Zombie_Attack", loopTime: false, useOriginalPositionY: false);
            ConfigureMixamoFbx(KickAttackClipFbxPath, "Mixamo_Zombie_Kick", loopTime: false, useOriginalPositionY: false);
            ConfigureMixamoFbx(HitReactClipFbxPath, "Mixamo_Zombie_HitReact", loopTime: false, useOriginalPositionY: false);
            ConfigureMixamoFbx(TurnClipFbxPath, "Mixamo_Zombie_Turn", loopTime: false, useOriginalPositionY: false);
            ConfigureMixamoFbx(DeathClipFbxPath, "Mixamo_Zombie_Death", loopTime: false, useOriginalPositionY: true);
            ConfigureMixamoFbx(DyingClipFbxPath, "Mixamo_Zombie_Dying", loopTime: false, useOriginalPositionY: true);
        }

        private static void ConfigureMixamoFbx(string fbxPath, string clipName, bool loopTime, bool useOriginalPositionY)
        {
            ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (importer == null)
                return;

            bool rigChanged = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                rigChanged = true;
            }
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                rigChanged = true;
            }
            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                rigChanged = true;
            }
            if (importer.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                rigChanged = true;
            }

            if (rigChanged)
            {
                importer.SaveAndReimport();
                importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                    return;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations != null && importer.clipAnimations.Length > 0
                ? importer.clipAnimations
                : importer.defaultClipAnimations;

            if (clips == null || clips.Length == 0)
                return;

            bool clipsChanged = importer.clipAnimations == null || importer.clipAnimations.Length == 0;
            for (int i = 0; i < clips.Length; i++)
            {
                ModelImporterClipAnimation clip = clips[i];
                string desiredName = i == 0 ? clipName : $"{clipName}_{i}";
                if (!string.Equals(clip.name, desiredName, System.StringComparison.Ordinal) ||
                    clip.loopTime != loopTime ||
                    clip.loopPose != loopTime ||
                    !clip.lockRootRotation ||
                    !clip.keepOriginalOrientation ||
                    !clip.lockRootHeightY ||
                    clip.keepOriginalPositionY != useOriginalPositionY ||
                    clip.heightFromFeet != !useOriginalPositionY ||
                    clip.lockRootPositionXZ ||
                    !clip.keepOriginalPositionXZ)
                {
                    clip.name = desiredName;
                    clip.loopTime = loopTime;
                    clip.loopPose = loopTime;
                    clip.lockRootRotation = true;
                    clip.keepOriginalOrientation = true;
                    clip.lockRootHeightY = true;
                    clip.keepOriginalPositionY = useOriginalPositionY;
                    clip.heightFromFeet = !useOriginalPositionY;
                    clip.lockRootPositionXZ = false;
                    clip.keepOriginalPositionXZ = true;
                    clips[i] = clip;
                    clipsChanged = true;
                }
            }

            if (clipsChanged)
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
        }

        private static AnimatorController BuildAnimatorController(AvatarMask upperBodyMask, CoopPolygonThemeCatalog catalog)
        {
            if (File.Exists(AnimControllerPath))
                AssetDatabase.DeleteAsset(AnimControllerPath);

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(AnimControllerPath);
            AddFloatParameter(controller, "MoveSpeed", 0f);
            AddFloatParameter(controller, "LocomotionSpeed", 1f);
            AddFloatParameter(controller, "CrawlSpeed", 1f);
            AddFloatParameter(controller, "AttackSpeed", 1.95f);
            AddFloatParameter(controller, "KickSpeed", 2.15f);
            AddFloatParameter(controller, "TurnSpeed", 2.35f);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "TurnMirror",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            AddFloatParameter(controller, "HitReactSpeed", 1.85f);

            AnimationClip idleClip = ExtractClipFromFbx(IdleClipFbxPath);
            AnimationClip walkClip = ExtractClipFromFbx(WalkClipFbxPath);
            AnimationClip runClip = ExtractClipFromFbx(RunClipFbxPath);
            AnimationClip crawlClip = ExtractClipFromFbx(CrawlClipFbxPath);
            AnimationClip attackClip = ExtractClipFromFbx(AttackClipFbxPath);
            AnimationClip kickAttackClip = ExtractClipFromFbx(KickAttackClipFbxPath);
            AnimationClip turnClip = ExtractClipFromFbx(TurnClipFbxPath);
            AnimationClip deathClip = ExtractClipFromFbx(DeathClipFbxPath);
            AnimationClip flyingDeathClip = ExtractClipFromFbx(DyingClipFbxPath);
            AnimationClip hitReactClip = ExtractClipFromFbx(HitReactClipFbxPath);
            AnimationClip tearBarricadeClip = catalog != null && catalog.TearBarricadeClipOverride != null
                ? catalog.TearBarricadeClipOverride
                : attackClip;
            AnimationClip vaultWindowClip = catalog != null && catalog.VaultWindowClipOverride != null
                ? catalog.VaultWindowClipOverride
                : runClip;

            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            AnimatorState idleState = AddState(baseSm, "Idle", idleClip, new Vector3(240f, 0f, 0f));
            baseSm.defaultState = idleState;

            var locomotionTree = new BlendTree
            {
                name = "BT_ZombieLocomotion",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "MoveSpeed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locomotionTree, controller);
            if (idleClip != null) locomotionTree.AddChild(idleClip, 0.0f);
            if (walkClip != null) locomotionTree.AddChild(walkClip, 1.6f);
            if (runClip != null) locomotionTree.AddChild(runClip, 3.8f);

            AnimatorState locomotionState = baseSm.AddState("Locomotion", new Vector3(240f, 70f, 0f));
            locomotionState.motion = locomotionTree;
            locomotionState.writeDefaultValues = true;
            locomotionState.speedParameterActive = true;
            locomotionState.speedParameter = "LocomotionSpeed";

            AnimatorState runState = AddState(baseSm, "Run", runClip, new Vector3(240f, 140f, 0f));
            runState.speedParameterActive = true;
            runState.speedParameter = "LocomotionSpeed";

            AnimatorState crawlState = AddState(baseSm, "Crawl", crawlClip, new Vector3(240f, 210f, 0f));
            crawlState.speedParameterActive = true;
            crawlState.speedParameter = "CrawlSpeed";

            AnimatorState vaultState = AddState(baseSm, "VaultWindow", vaultWindowClip, new Vector3(240f, 280f, 0f));
            vaultState.speed = 1.35f;

            AnimatorState turnState = AddState(baseSm, "Turn", turnClip, new Vector3(240f, 350f, 0f));
            turnState.speedParameterActive = true;
            turnState.speedParameter = "TurnSpeed";
            turnState.mirrorParameterActive = true;
            turnState.mirrorParameter = "TurnMirror";

            AnimatorState attackState = AddState(baseSm, "Attack", attackClip, new Vector3(500f, 0f, 0f));
            attackState.speedParameterActive = true;
            attackState.speedParameter = "AttackSpeed";

            AnimatorState kickState = AddState(baseSm, "KickAttack", kickAttackClip, new Vector3(500f, 70f, 0f));
            kickState.speedParameterActive = true;
            kickState.speedParameter = "KickSpeed";

            AnimatorState altAttackState = AddState(baseSm, "AttackAlternate", attackClip, new Vector3(500f, 140f, 0f));
            altAttackState.mirror = true;
            altAttackState.speedParameterActive = true;
            altAttackState.speedParameter = "AttackSpeed";

            AddState(baseSm, "Death", deathClip, new Vector3(500f, 210f, 0f));
            AddState(baseSm, "FlyingBackDeath", flyingDeathClip, new Vector3(500f, 280f, 0f));

            AnimatorState tearState = AddState(baseSm, "TearBarricade", tearBarricadeClip, new Vector3(500f, 350f, 0f));
            tearState.speed = 1.45f;

            var hitSm = new AnimatorStateMachine
            {
                name = "Hit Overlay",
                hideFlags = HideFlags.HideInHierarchy
            };
            AssetDatabase.AddObjectToAsset(hitSm, controller);

            AnimatorState emptyState = AddState(hitSm, "Empty", null, new Vector3(240f, 0f, 0f), writeDefaultValues: false);
            hitSm.defaultState = emptyState;

            AnimatorState hitReactState = AddState(hitSm, "HitReact", hitReactClip, new Vector3(240f, 90f, 0f), writeDefaultValues: false);
            hitReactState.speedParameterActive = true;
            hitReactState.speedParameter = "HitReactSpeed";

            AnimatorStateTransition exitHit = hitReactState.AddTransition(emptyState);
            exitHit.hasExitTime = true;
            exitHit.exitTime = 0.92f;
            exitHit.duration = 0.10f;
            exitHit.hasFixedDuration = true;

            var hitLayer = new AnimatorControllerLayer
            {
                name = "Hit Overlay",
                stateMachine = hitSm,
                avatarMask = upperBodyMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 0f,
                syncedLayerIndex = -1
            };
            controller.AddLayer(hitLayer);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void AddFloatParameter(AnimatorController controller, string name, float defaultValue)
        {
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = name,
                type = AnimatorControllerParameterType.Float,
                defaultFloat = defaultValue
            });
        }

        private static AnimatorState AddState(
            AnimatorStateMachine sm,
            string name,
            AnimationClip clip,
            Vector3 pos,
            bool writeDefaultValues = true)
        {
            AnimatorState state = sm.AddState(name, pos);
            state.motion = clip;
            state.writeDefaultValues = writeDefaultValues;
            return state;
        }

        private static AnimationClip ExtractClipFromFbx(string fbxPath)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                    return clip;
            }

            Debug.LogWarning($"[CoopZombies][S013] No AnimationClip found inside FBX: {fbxPath}");
            return null;
        }

        private static Material CreateOrUpdateZombieMaterial(
            string matName,
            Texture2D albedoMap,
            Color tint,
            float smoothness,
            Color? emission = null)
        {
            string path = $"{MaterialsDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (shader == null)
                shader = Shader.Find("Standard");

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }

            if (albedoMap != null && mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", albedoMap);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);

            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor"))
                    mat.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateEyeGlowMaterial()
        {
            EnsureFolder(SharedMaterialsDir);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(EyeGlowMaterialPath);
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;

            if (mat == null)
            {
                mat = new Material(shader) { name = "M_ZombieEyes_HDR_Red" };
                AssetDatabase.CreateAsset(mat, EyeGlowMaterialPath);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }

            Color red = new Color(1.0f, 0.102f, 0.102f, 1.0f); // #FF1A1A
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", red.linear * 4.5f);
            mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildArchetypePrefab(
            ZombieArchetype archetype,
            float rootScale,
            GameObject modelAsset,
            AnimatorController controller,
            Material material,
            Material eyeGlowMat)
        {
            string prefabName = $"PF_Zombie_{archetype}";
            string prefabPath = $"{PrefabsDir}/{prefabName}.prefab";

            GameObject instance = PrefabUtility.InstantiatePrefab(modelAsset) as GameObject;
            if (instance == null)
            {
                Debug.LogError($"[CoopZombies][S013] Failed to instantiate ZombieModel for {prefabName}.");
                return null;
            }

            try
            {
                if (PrefabUtility.IsPartOfPrefabInstance(instance))
                    PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                instance.name = prefabName;
                instance.layer = 0;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one * rootScale;

                Animator animator = instance.GetComponentInChildren<Animator>(true);
                if (animator == null)
                    animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                SkinnedMeshRenderer[] renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == null || material == null)
                        continue;

                    int slotCount = Mathf.Max(1, renderers[i].sharedMaterials.Length);
                    var mats = new Material[slotCount];
                    for (int m = 0; m < slotCount; m++)
                        mats[m] = material;
                    renderers[i].sharedMaterials = mats;
                }

                NavMeshAgent navAgent = instance.GetComponent<NavMeshAgent>();
                if (navAgent == null)
                    navAgent = instance.AddComponent<NavMeshAgent>();
                navAgent.radius = 0.35f;
                navAgent.height = 1.8f;
                navAgent.baseOffset = 0f;
                navAgent.autoRepath = false;
                navAgent.stoppingDistance = 0.15f;
                navAgent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

                if (instance.GetComponent<ZombieNavigation>() == null)
                    instance.AddComponent<ZombieNavigation>();

                ZombieHealth health = instance.GetComponent<ZombieHealth>();
                if (health == null)
                    health = instance.AddComponent<ZombieHealth>();
                if (instance.GetComponent<ZombieDismemberment>() == null)
                    instance.AddComponent<ZombieDismemberment>();
                if (instance.GetComponent<CoopZombieAgent>() == null)
                    instance.AddComponent<CoopZombieAgent>();
                if (instance.GetComponent<CoopZombieDeathCollapseDriver>() == null)
                    instance.AddComponent<CoopZombieDeathCollapseDriver>();
                if (instance.GetComponent<CoopZombieHitFlinchDriver>() == null)
                    instance.AddComponent<CoopZombieHitFlinchDriver>();
                if (instance.GetComponent<ZombieRuntimeAdapter>() == null)
                    instance.AddComponent<ZombieRuntimeAdapter>();
                if (instance.GetComponent<CoopDismembermentBridge>() == null)
                    instance.AddComponent<CoopDismembermentBridge>();
                if (instance.GetComponent<CoopArchetypeBehaviors>() == null)
                    instance.AddComponent<CoopArchetypeBehaviors>();
                if (archetype == ZombieArchetype.Stalker && instance.GetComponent<CoopAuditoryMemoryBridge>() == null)
                    instance.AddComponent<CoopAuditoryMemoryBridge>();
                if (archetype == ZombieArchetype.SignalHusk && instance.GetComponent<CoopSignalHuskBossController>() == null)
                    instance.AddComponent<CoopSignalHuskBossController>();

                float torsoProtection = archetype == ZombieArchetype.ArmoredRiot ? 0.45f : 0f;
                AddCapsuleHitbox(
                    instance.transform,
                    "Hitbox_Torso",
                    new Vector3(0f, 1.00f, 0f),
                    radius: 0.26f,
                    height: 0.85f,
                    health,
                    DamageRegion.Body,
                    1.0f,
                    ZombieBodyPart.Torso,
                    torsoProtection);

                AddSphereHitbox(
                    instance.transform,
                    "Hitbox_Head",
                    new Vector3(0f, 1.62f, 0.04f),
                    radius: 0.19f,
                    health,
                    DamageRegion.Head,
                    2.0f,
                    ZombieBodyPart.Head);

                AddCapsuleHitbox(
                    instance.transform,
                    "Hitbox_LeftArm",
                    new Vector3(-0.32f, 1.18f, 0f),
                    radius: 0.10f,
                    height: 0.62f,
                    health,
                    DamageRegion.Body,
                    BalanceCatalog.ArmDamageMultiplier,
                    ZombieBodyPart.LeftArm);

                AddCapsuleHitbox(
                    instance.transform,
                    "Hitbox_RightArm",
                    new Vector3(0.32f, 1.18f, 0f),
                    radius: 0.10f,
                    height: 0.62f,
                    health,
                    DamageRegion.Body,
                    BalanceCatalog.ArmDamageMultiplier,
                    ZombieBodyPart.RightArm);

                AddCapsuleHitbox(
                    instance.transform,
                    "Hitbox_LeftLeg",
                    new Vector3(-0.12f, 0.42f, 0f),
                    radius: 0.12f,
                    height: 0.78f,
                    health,
                    DamageRegion.Body,
                    BalanceCatalog.LegDamageMultiplier,
                    ZombieBodyPart.LeftLeg);

                AddCapsuleHitbox(
                    instance.transform,
                    "Hitbox_RightLeg",
                    new Vector3(0.12f, 0.42f, 0f),
                    radius: 0.12f,
                    height: 0.78f,
                    health,
                    DamageRegion.Body,
                    BalanceCatalog.LegDamageMultiplier,
                    ZombieBodyPart.RightLeg);

                if (archetype == ZombieArchetype.SignalHusk)
                {
                    AddSphereHitbox(
                        instance.transform,
                        "Hitbox_BossNodule",
                        new Vector3(0f, 1.38f, -0.22f),
                        radius: 0.22f,
                        health,
                        DamageRegion.Head,
                        BalanceCatalog.SignalHuskNoduleMultiplier,
                        ZombieBodyPart.Torso);

                    Mesh noduleMesh = SaveOrUpdateMeshAsset(
                        $"{MeshesDir}/M_SignalHuskNodule.asset",
                        CoopProductionMeshFactory.BuildSignalHuskNoduleMesh());
                    Material noduleMat = CreateOrUpdateZombieMaterial(
                        "LP_SignalHusk_Nodule", null, new Color(0.72f, 0.14f, 0.34f, 1f), 0.35f, new Color(1.10f, 0.16f, 0.42f, 1f));
                    Transform chestBone = FindChildRecursive(instance.transform, "B-chest") ?? instance.transform;
                    AttachBoneMountedSignifier(
                        chestBone,
                        instance.transform,
                        "BossNoduleGlow",
                        noduleMesh,
                        new Vector3(0f, 1.36f, -0.20f),
                        Vector3.one,
                        noduleMat);
                }
                else if (archetype == ZombieArchetype.Howler)
                {
                    Mesh throatMesh = SaveOrUpdateMeshAsset(
                        $"{MeshesDir}/M_HowlerThroatSac.asset",
                        CoopProductionMeshFactory.BuildHowlerThroatSacMesh());
                    Material throatMat = CreateOrUpdateZombieMaterial(
                        "LP_Howler_ThroatGlow", null, new Color(0.45f, 0.20f, 0.05f, 1f), 0.35f, new Color(0.35f, 0.16f, 0.03f, 1f));
                    Transform neckBone = FindChildRecursive(instance.transform, "B-neck")
                        ?? FindChildRecursive(instance.transform, "B-chest")
                        ?? instance.transform;
                    AttachBoneMountedSignifier(
                        neckBone,
                        instance.transform,
                        "HowlerThroatGlow",
                        throatMesh,
                        new Vector3(0f, 1.44f, 0.11f),
                        Vector3.one,
                        throatMat);
                }
                else if (archetype == ZombieArchetype.ArmoredRiot)
                {
                    Mesh helmetMesh = SaveOrUpdateMeshAsset(
                        $"{MeshesDir}/M_ZombieRiotHelmet.asset",
                        CoopProductionMeshFactory.BuildRiotHelmetMesh());
                    Mesh vestMesh = SaveOrUpdateMeshAsset(
                        $"{MeshesDir}/M_ZombieRiotVest.asset",
                        CoopProductionMeshFactory.BuildRiotVestMesh());
                    Material armorMat = CreateOrUpdateZombieMaterial(
                        "LP_ArmoredRiot_Plate", null, new Color(0.14f, 0.17f, 0.22f, 1f), 0.32f);
                    Transform headBone = FindChildRecursive(instance.transform, "B-head") ?? instance.transform;
                    Transform chestBone = FindChildRecursive(instance.transform, "B-chest") ?? instance.transform;
                    AttachBoneMountedSignifier(
                        headBone,
                        instance.transform,
                        "RiotHelmetProxy",
                        helmetMesh,
                        new Vector3(0f, 1.64f, 0.01f),
                        Vector3.one,
                        armorMat);
                    AttachBoneMountedSignifier(
                        chestBone,
                        instance.transform,
                        "RiotVestProxy",
                        vestMesh,
                        new Vector3(0f, 1.16f, 0.02f),
                        Vector3.one,
                        armorMat);
                }
                else if (archetype == ZombieArchetype.Stalker)
                {
                    Material eyeMat = CreateOrUpdateZombieMaterial(
                        "LP_Stalker_CyanEye", null, new Color(0.12f, 0.88f, 1.0f, 1f), 0.20f, new Color(0.15f, 0.92f, 1.25f, 1f));
                    Transform headBone = FindChildRecursive(instance.transform, "B-head") ?? instance.transform;
                    AttachBoneMountedPrimitiveSignifier(
                        headBone,
                        instance.transform,
                        "StalkerEyeGlow_L",
                        PrimitiveType.Cube,
                        new Vector3(-0.04f, 1.66f, 0.14f),
                        new Vector3(0.032f, 0.024f, 0.024f),
                        eyeMat,
                        enableRenderer: false);
                    AttachBoneMountedPrimitiveSignifier(
                        headBone,
                        instance.transform,
                        "StalkerEyeGlow_R",
                        PrimitiveType.Cube,
                        new Vector3(0.04f, 1.66f, 0.14f),
                        new Vector3(0.032f, 0.024f, 0.024f),
                        eyeMat,
                        enableRenderer: false);
                }

                AttachHeadMountedEyeGlowRig(instance, archetype, rootScale, eyeGlowMat);

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
                return savedPrefab;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static void AddCapsuleHitbox(
            Transform parent,
            string name,
            Vector3 localPos,
            float radius,
            float height,
            ZombieHealth health,
            DamageRegion region,
            float multiplier,
            ZombieBodyPart bodyPart,
            float protection = 0f)
        {
            var go = new GameObject(name);
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var col = go.AddComponent<CapsuleCollider>();
            col.radius = radius;
            col.height = height;
            col.direction = 1;
            col.isTrigger = false;

            go.AddComponent<CoopZombieHitbox>();
            ZombieHitRegion hitRegion = go.AddComponent<ZombieHitRegion>();
            hitRegion.Configure(health, region, multiplier, col, bodyPart, protection);
        }

        private static void AddSphereHitbox(
            Transform parent,
            string name,
            Vector3 localPos,
            float radius,
            ZombieHealth health,
            DamageRegion region,
            float multiplier,
            ZombieBodyPart bodyPart,
            float protection = 0f)
        {
            var go = new GameObject(name);
            go.layer = 0;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            var col = go.AddComponent<SphereCollider>();
            col.radius = radius;
            col.isTrigger = false;

            go.AddComponent<CoopZombieHitbox>();
            ZombieHitRegion hitRegion = go.AddComponent<ZombieHitRegion>();
            hitRegion.Configure(health, region, multiplier, col, bodyPart, protection);
        }

        private static void AttachHeadMountedEyeGlowRig(
            GameObject instance,
            ZombieArchetype archetype,
            float rootScale,
            Material eyeGlowMat)
        {
            Transform headBone = FindChildRecursive(instance.transform, "B-head");
            Transform parentTransform = headBone != null ? headBone : instance.transform;

            // Compute head eye socket positions in world space relative to B-head pivot + baked orbital mesh surface,
            // then convert to B-head local space. (Zombie root is at origin facing +Z during authoring.)
            Vector3 headWorldPos = headBone != null
                ? headBone.position
                : instance.transform.position + Vector3.up * (1.66f * rootScale);

            float halfIpdWorld = 0.034f * rootScale;
            float eyeRelYFromHead = 0.124f * rootScale;
            float eyeForwardZ = headWorldPos.z + (0.142f * rootScale);

            SkinnedMeshRenderer smr = instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr != null && smr.sharedMesh != null)
            {
                var baked = new Mesh();
                smr.BakeMesh(baked);
                Vector3[] verts = baked.vertices;
                float minEyeY = headWorldPos.y + 0.100f * rootScale;
                float maxEyeY = headWorldPos.y + 0.142f * rootScale;
                float bestFrontZ = float.NegativeInfinity;
                float sumY = 0f;
                int hits = 0;

                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wp = smr.transform.TransformPoint(verts[i]);
                    if (wp.y < minEyeY || wp.y > maxEyeY)
                        continue;

                    float absX = Mathf.Abs(wp.x - headWorldPos.x);
                    if (absX >= 0.022f * rootScale && absX <= 0.052f * rootScale && wp.z > headWorldPos.z)
                    {
                        if (wp.z > bestFrontZ)
                            bestFrontZ = wp.z;
                        sumY += wp.y;
                        hits++;
                    }
                }
                Object.DestroyImmediate(baked);

                if (hits > 0 && bestFrontZ > headWorldPos.z + 0.05f * rootScale)
                {
                    eyeForwardZ = bestFrontZ - (0.004f * rootScale);
                    eyeRelYFromHead = ((sumY / hits) - headWorldPos.y) + (0.010f * rootScale);
                }
            }

            Vector3 eyeCenterWorld = new Vector3(
                headWorldPos.x,
                headWorldPos.y + eyeRelYFromHead,
                eyeForwardZ);

            Renderer leftRend = CreateEyeGlowSphere(
                parentTransform,
                "LeftEyeGlow",
                eyeCenterWorld - Vector3.right * halfIpdWorld,
                0.028f,
                eyeGlowMat);
            Renderer rightRend = CreateEyeGlowSphere(
                parentTransform,
                "RightEyeGlow",
                eyeCenterWorld + Vector3.right * halfIpdWorld,
                0.028f,
                eyeGlowMat);

            CoopZombieEyeGlowController eyeCtrl = instance.GetComponent<CoopZombieEyeGlowController>();
            if (eyeCtrl == null)
                eyeCtrl = instance.AddComponent<CoopZombieEyeGlowController>();
            eyeCtrl.BindEyeRenderers(new[] { leftRend, rightRend });
            eyeCtrl.ConfigureForArchetype(archetype, 1f);
        }

        private static Renderer CreateEyeGlowSphere(
            Transform parentBone,
            string name,
            Vector3 worldPos,
            float localDiameter,
            Material material)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.layer = 0;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);

            go.transform.SetParent(parentBone, false);
            go.transform.localPosition = parentBone.InverseTransformPoint(worldPos);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(localDiameter, localDiameter * 0.85f, localDiameter * 0.9f);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
                if (material != null)
                    rend.sharedMaterial = material;
            }
            return rend;
        }

        private static Transform FindChildRecursive(Transform root, string childName)
        {
            if (root == null)
                return null;
            if (root.name == childName)
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), childName);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static void AttachBoneMountedSignifier(
            Transform targetBone,
            Transform zombieRoot,
            string name,
            Mesh mesh,
            Vector3 rootLocalPos,
            Vector3 localScale,
            Material material,
            bool enableRenderer = true)
        {
            var go = new GameObject(name);
            go.layer = 2; // Ignore Raycast

            Vector3 worldPos = zombieRoot.TransformPoint(rootLocalPos);
            go.transform.SetParent(targetBone, false);
            go.transform.localPosition = targetBone.InverseTransformPoint(worldPos);
            go.transform.localRotation = Quaternion.Inverse(targetBone.rotation) * zombieRoot.rotation;
            go.transform.localScale = CompensateBoneScale(targetBone, zombieRoot, localScale);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer rend = go.AddComponent<MeshRenderer>();
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
            rend.enabled = enableRenderer;
            if (material != null)
                rend.sharedMaterial = material;
        }

        private static void AttachBoneMountedPrimitiveSignifier(
            Transform targetBone,
            Transform zombieRoot,
            string name,
            PrimitiveType primitive,
            Vector3 rootLocalPos,
            Vector3 localScale,
            Material material,
            bool enableRenderer = true)
        {
            var go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.layer = 2; // Ignore Raycast
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);

            Vector3 worldPos = zombieRoot.TransformPoint(rootLocalPos);
            go.transform.SetParent(targetBone, false);
            go.transform.localPosition = targetBone.InverseTransformPoint(worldPos);
            go.transform.localRotation = Quaternion.Inverse(targetBone.rotation) * zombieRoot.rotation;
            go.transform.localScale = CompensateBoneScale(targetBone, zombieRoot, localScale);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
                rend.enabled = enableRenderer;
                if (material != null)
                    rend.sharedMaterial = material;
            }
        }

        private static Vector3 CompensateBoneScale(Transform targetBone, Transform zombieRoot, Vector3 desiredRootRelativeScale)
        {
            Vector3 rootLossy = zombieRoot.lossyScale;
            Vector3 boneLossy = targetBone.lossyScale;
            float rx = Mathf.Abs(boneLossy.x) > 0.0001f ? rootLossy.x / boneLossy.x : 1f;
            float ry = Mathf.Abs(boneLossy.y) > 0.0001f ? rootLossy.y / boneLossy.y : 1f;
            float rz = Mathf.Abs(boneLossy.z) > 0.0001f ? rootLossy.z / boneLossy.z : 1f;
            return new Vector3(
                desiredRootRelativeScale.x * rx,
                desiredRootRelativeScale.y * ry,
                desiredRootRelativeScale.z * rz);
        }

        public static Mesh SaveOrUpdateMeshAsset(string assetPath, Mesh sourceMesh)
        {
            string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(dir))
                EnsureFolder(dir);

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(sourceMesh, assetPath);
                return sourceMesh;
            }

            existing.Clear(keepVertexLayout: false);
            existing.name = sourceMesh.name;
            existing.SetVertices(sourceMesh.vertices);
            existing.subMeshCount = sourceMesh.subMeshCount;
            for (int s = 0; s < sourceMesh.subMeshCount; s++)
                existing.SetTriangles(sourceMesh.GetTriangles(s), s);
            existing.SetNormals(sourceMesh.normals);
            existing.bounds = sourceMesh.bounds;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(sourceMesh);
            return existing;
        }

        private static CoopPolygonThemeCatalog GetOrCreateThemeCatalog()
        {
            CoopPolygonThemeCatalog existing = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (existing != null)
                return existing;

            var created = ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>();
            AssetDatabase.CreateAsset(created, ThemeCatalogPath);
            AssetDatabase.SaveAssets();
            return created;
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
