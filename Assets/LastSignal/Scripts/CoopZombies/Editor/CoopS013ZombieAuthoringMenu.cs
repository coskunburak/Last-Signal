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
        private const string AnimControllerDir = "Assets/LastSignal/Animations/CoopZombies";
        private const string AnimControllerPath = AnimControllerDir + "/AC_CoopZombie.controller";
        private const string PrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/Zombies";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        private const string ZombieModelPath = "Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations/Model/ZombieModel.fbx";
        private const string ZombieTexturePath = "Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations/Materials/ZombieTexture.tga";
        private const string HitUpperBodyMaskPath = "Assets/LastSignal/Animations/Zombie/Controllers/LS_Zombie_HitUpperBody.mask";

        private const string IdleClipFbxPath = "Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations/Animations/Zombie@Idle01.fbx";
        private const string AttackAlternateClipFbxPath = "Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations/Animations/Zombie@Attack01.fbx";
        private const string HitReactClipFbxPath = "Assets/ThirdParty/Animation/KevinIglesias/Zombie Animations/Animations/Zombie@Damage01.fbx";
        private const string WalkClipFbxPath = "Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation/Zombie Walk.fbx";
        private const string RunClipFbxPath = "Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation/Zombie Run.fbx";
        private const string CrawlClipFbxPath = "Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation/Zombie Crawl.fbx";
        private const string AttackClipFbxPath = "Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation/Zombie Attack.fbx";
        private const string DyingClipFbxPath = "Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation/Zombie Dying.fbx";
        private const string DeathClipFbxPath = "Assets/ThirdParty/Animation/AnimationLibraries/Zombie Animation/Zombie Death.fbx";

        [MenuItem(MenuPath)]
        public static void BuildZombiePrefabsAndRegisterCatalog()
        {
            if (!VerifyRequiredSourceAssets())
                return;

            EnsureFolder(MaterialsDir);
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

            GameObject shamblerPrefab = BuildArchetypePrefab(ZombieArchetype.Shambler, 1.00f, zombieModelAsset, controller, shamblerMat);
            GameObject runnerPrefab = BuildArchetypePrefab(ZombieArchetype.Runner, 0.95f, zombieModelAsset, controller, runnerMat);
            GameObject howlerPrefab = BuildArchetypePrefab(ZombieArchetype.Howler, 1.00f, zombieModelAsset, controller, howlerMat);
            GameObject riotPrefab = BuildArchetypePrefab(ZombieArchetype.ArmoredRiot, 1.12f, zombieModelAsset, controller, riotMat);
            GameObject stalkerPrefab = BuildArchetypePrefab(ZombieArchetype.Stalker, 1.00f, zombieModelAsset, controller, stalkerMat);
            GameObject huskPrefab = BuildArchetypePrefab(ZombieArchetype.SignalHusk, 1.35f, zombieModelAsset, controller, huskMat);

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

        private static bool VerifyRequiredSourceAssets()
        {
            string[] requiredPaths =
            {
                ZombieModelPath,
                ZombieTexturePath,
                HitUpperBodyMaskPath,
                IdleClipFbxPath,
                AttackAlternateClipFbxPath,
                HitReactClipFbxPath,
                WalkClipFbxPath,
                RunClipFbxPath,
                CrawlClipFbxPath,
                AttackClipFbxPath,
                DyingClipFbxPath,
                DeathClipFbxPath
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

        private static AnimatorController BuildAnimatorController(AvatarMask upperBodyMask, CoopPolygonThemeCatalog catalog)
        {
            if (File.Exists(AnimControllerPath))
                AssetDatabase.DeleteAsset(AnimControllerPath);

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(AnimControllerPath);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "HitReactSpeed",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });

            AnimationClip idleClip = ExtractClipFromFbx(IdleClipFbxPath);
            AnimationClip walkClip = ExtractClipFromFbx(WalkClipFbxPath);
            AnimationClip runClip = ExtractClipFromFbx(RunClipFbxPath);
            AnimationClip crawlClip = ExtractClipFromFbx(CrawlClipFbxPath);
            AnimationClip attackClip = ExtractClipFromFbx(AttackClipFbxPath);
            AnimationClip attackAltClip = ExtractClipFromFbx(AttackAlternateClipFbxPath);
            AnimationClip deathClip = ExtractClipFromFbx(DyingClipFbxPath);
            AnimationClip flyingDeathClip = ExtractClipFromFbx(DeathClipFbxPath);
            AnimationClip hitReactClip = ExtractClipFromFbx(HitReactClipFbxPath);
            AnimationClip tearBarricadeClip = catalog != null && catalog.TearBarricadeClipOverride != null
                ? catalog.TearBarricadeClipOverride
                : CoopZombieBarricadeClipAuthoring.BuildOrUpdateTearBarricadeClip();
            AnimationClip vaultWindowClip = catalog != null && catalog.VaultWindowClipOverride != null
                ? catalog.VaultWindowClipOverride
                : CoopZombieBarricadeClipAuthoring.BuildOrUpdateVaultWindowClip();

            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            AnimatorState idleState = AddState(baseSm, "Idle", idleClip, new Vector3(240f, 0f, 0f));
            baseSm.defaultState = idleState;

            AddState(baseSm, "Locomotion", walkClip, new Vector3(240f, 70f, 0f));
            AddState(baseSm, "Run", runClip, new Vector3(240f, 140f, 0f));
            AddState(baseSm, "Crawl", crawlClip, new Vector3(240f, 210f, 0f));
            AddState(baseSm, "VaultWindow", vaultWindowClip, new Vector3(240f, 280f, 0f));
            AddState(baseSm, "Attack", attackClip, new Vector3(500f, 0f, 0f));
            AddState(baseSm, "AttackAlternate", attackAltClip, new Vector3(500f, 70f, 0f));
            AddState(baseSm, "Death", deathClip, new Vector3(500f, 140f, 0f));
            AddState(baseSm, "FlyingBackDeath", flyingDeathClip, new Vector3(500f, 210f, 0f));
            AddState(baseSm, "TearBarricade", tearBarricadeClip, new Vector3(500f, 280f, 0f));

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

        private static GameObject BuildArchetypePrefab(
            ZombieArchetype archetype,
            float rootScale,
            GameObject modelAsset,
            AnimatorController controller,
            Material material)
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
                        new Vector3(0f, 1.42f, -0.26f),
                        radius: 0.22f,
                        health,
                        DamageRegion.Head,
                        BalanceCatalog.SignalHuskNoduleMultiplier,
                        ZombieBodyPart.Torso);

                    Transform noduleTr = instance.transform.Find("Hitbox_BossNodule");
                    if (noduleTr != null)
                    {
                        Material noduleMat = CreateOrUpdateZombieMaterial(
                            "LP_SignalHusk_Nodule", null, new Color(0.90f, 0.22f, 0.45f, 1f), 0.35f, new Color(1.45f, 0.22f, 0.58f, 1f));
                        AttachVisualSignifier(noduleTr, "BossNoduleGlow", PrimitiveType.Sphere, Vector3.zero, new Vector3(0.36f, 0.36f, 0.36f), noduleMat);
                    }
                }
                else if (archetype == ZombieArchetype.Howler)
                {
                    Material throatMat = CreateOrUpdateZombieMaterial(
                        "LP_Howler_ThroatGlow", null, new Color(0.95f, 0.58f, 0.12f, 1f), 0.25f, new Color(1.25f, 0.65f, 0.08f, 1f));
                    AttachVisualSignifier(instance.transform, "HowlerThroatGlow", PrimitiveType.Sphere, new Vector3(0f, 1.44f, 0.14f), new Vector3(0.18f, 0.16f, 0.16f), throatMat);
                }
                else if (archetype == ZombieArchetype.ArmoredRiot)
                {
                    Material armorMat = CreateOrUpdateZombieMaterial(
                        "LP_ArmoredRiot_Plate", null, new Color(0.20f, 0.25f, 0.34f, 1f), 0.55f);
                    AttachVisualSignifier(instance.transform, "RiotHelmetProxy", PrimitiveType.Sphere, new Vector3(0f, 1.66f, 0.03f), new Vector3(0.32f, 0.28f, 0.32f), armorMat);
                    AttachVisualSignifier(instance.transform, "RiotVestProxy", PrimitiveType.Cube, new Vector3(0f, 1.08f, 0.02f), new Vector3(0.42f, 0.52f, 0.28f), armorMat);
                }
                else if (archetype == ZombieArchetype.Stalker)
                {
                    Material eyeMat = CreateOrUpdateZombieMaterial(
                        "LP_Stalker_CyanEye", null, new Color(0.12f, 0.88f, 1.0f, 1f), 0.20f, new Color(0.15f, 0.92f, 1.25f, 1f));
                    AttachVisualSignifier(instance.transform, "StalkerEyeGlow_L", PrimitiveType.Cube, new Vector3(-0.08f, 1.66f, 0.14f), new Vector3(0.055f, 0.035f, 0.035f), eyeMat);
                    AttachVisualSignifier(instance.transform, "StalkerEyeGlow_R", PrimitiveType.Cube, new Vector3(0.08f, 1.66f, 0.14f), new Vector3(0.055f, 0.035f, 0.035f), eyeMat);
                }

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

        private static void AttachVisualSignifier(
            Transform parent,
            string name,
            PrimitiveType primitive,
            Vector3 localPos,
            Vector3 localScale,
            Material material)
        {
            var go = GameObject.CreatePrimitive(primitive);
            go.name = name;
            go.layer = 2; // Ignore Raycast
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.shadowCastingMode = ShadowCastingMode.Off;
                if (material != null)
                    rend.sharedMaterial = material;
            }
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
