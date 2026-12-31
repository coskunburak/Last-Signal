using LastSignal.CoopZombies.Runtime;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// P5-S09 Pre-Synty Architectural Lighting Showcase Corner (Environment_LightingShowcase_Temp).
    /// Builds 5 deterministic, idempotent, 1-click removable lighting validation vignettes inside the
    /// South-West Courtyard pocket of CZ_Arena_AshCreek while preserving S039 topology and NavMesh invariants.
    /// </summary>
    public static class CoopLightingShowcaseCornerUtility
    {
        public const string ShowcaseRootName = "Environment_LightingShowcase_Temp";
        public const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";

        private const string BunkerConcreteMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_BunkerConcrete.mat";
        private const string ConcreteMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_Concrete.mat";
        private const string PlankWoodMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_PlankWood.mat";
        private const string MetalMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_Metal.mat";
        private const string DoorAmberMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_DoorAmber.mat";
        private const string WallDarkMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_WallDark.mat";
        private const string StalkerCyanEyeMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_Stalker_CyanEye.mat";
        private const string ShamblerRedEyeMatPath = "Assets/LastSignal/Materials/M_ZombieEyes_HDR_Red.mat";

        private const StaticEditorFlags ShowcaseStaticFlags =
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.OccludeeStatic |
            StaticEditorFlags.OccluderStatic;

        private struct MaterialSet
        {
            public Material BunkerConcrete;
            public Material Concrete;
            public Material PlankWood;
            public Material Metal;
            public Material DoorAmber;
            public Material WallDark;
            public Material StalkerCyanEye;
            public Material ShamblerRedEye;
        }

        [MenuItem("Last Signal/Coop Zombies/19. Build Lighting Showcase Corner (Pre-Synty Temp)")]
        public static void BuildShowcaseMenu()
        {
            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[CoopZombies][P5-S09] Failed to open scene at {ArenaScenePath}.");
                return;
            }

            BuildOrUpdateShowcaseInActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[CoopZombies][P5-S09] Built '{ShowcaseRootName}' and saved {ArenaScenePath}.");
        }

        [MenuItem("Last Signal/Coop Zombies/20. Remove Temp Lighting Showcase Corner (SyntyPass Ready)")]
        public static void RemoveShowcaseMenu()
        {
            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[CoopZombies][P5-S09] Failed to open scene at {ArenaScenePath}.");
                return;
            }

            bool removed = RemoveShowcaseInActiveScene();
            if (removed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ArenaScenePath);
                AssetDatabase.SaveAssets();
            }

            Debug.Log($"[CoopZombies][P5-S09] RemoveShowcase completed (removed={removed}) in {ArenaScenePath}.");
        }

        /// <summary>
        /// Idempotently creates or rebuilds Environment_LightingShowcase_Temp at the active scene root.
        /// </summary>
        public static GameObject BuildOrUpdateShowcaseInActiveScene()
        {
            RemoveShowcaseInActiveScene();

            MaterialSet materials = LoadMaterials();
            var root = new GameObject(ShowcaseRootName);
            GameObjectUtility.SetStaticEditorFlags(root, ShowcaseStaticFlags);

            NavMeshModifier modifier = root.AddComponent<NavMeshModifier>();
            modifier.overrideArea = false;
            modifier.ignoreFromBuild = true;

            BuildPillar(root.transform, "Pillar_SW_A", new Vector3(-14.2f, 0f, -11.4f), materials);
            BuildPillar(root.transform, "Pillar_SW_B", new Vector3(-11.4f, 0f, -13.8f), materials);
            BuildSlattedBarricade(root.transform, materials);
            BuildCrateAndBarrelCluster(root.transform, materials);
            BuildCornerConduitFixture(root.transform, materials);
            BuildHorrorSilhouettes(root.transform, materials);

            EditorUtility.SetDirty(root);
            return root;
        }

        /// <summary>
        /// Removes all Environment_LightingShowcase_Temp instances from the active scene.
        /// </summary>
        public static bool RemoveShowcaseInActiveScene()
        {
            bool removedAny = false;
            GameObject existing = GameObject.Find(ShowcaseRootName);
            while (existing != null)
            {
                Object.DestroyImmediate(existing);
                removedAny = true;
                existing = GameObject.Find(ShowcaseRootName);
            }

            return removedAny;
        }

        private static MaterialSet LoadMaterials()
        {
            Material fallbackConcrete = LoadRequiredMaterial(BunkerConcreteMatPath);
            return new MaterialSet
            {
                BunkerConcrete = fallbackConcrete,
                Concrete = LoadRequiredMaterial(ConcreteMatPath) ?? fallbackConcrete,
                PlankWood = LoadRequiredMaterial(PlankWoodMatPath) ?? fallbackConcrete,
                Metal = LoadRequiredMaterial(MetalMatPath) ?? fallbackConcrete,
                DoorAmber = LoadRequiredMaterial(DoorAmberMatPath) ?? fallbackConcrete,
                WallDark = LoadRequiredMaterial(WallDarkMatPath) ?? fallbackConcrete,
                StalkerCyanEye = LoadRequiredMaterial(StalkerCyanEyeMatPath) ?? fallbackConcrete,
                ShamblerRedEye = LoadRequiredMaterial(ShamblerRedEyeMatPath) ?? fallbackConcrete
            };
        }

        private static Material LoadRequiredMaterial(string assetPath)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
                Debug.LogError($"[CoopZombies][P5-S09] Missing expected material at '{assetPath}'.");
            return mat;
        }

        private static void BuildPillar(Transform root, string name, Vector3 position, in MaterialSet materials)
        {
            var pillar = new GameObject(name);
            pillar.transform.SetParent(root, false);
            pillar.transform.localPosition = position;
            GameObjectUtility.SetStaticEditorFlags(pillar, ShowcaseStaticFlags);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Plinth",
                pillar.transform,
                new Vector3(0f, 0.17f, 0f),
                new Vector3(0.78f, 0.34f, 0.78f),
                Quaternion.identity,
                materials.BunkerConcrete);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Shaft",
                pillar.transform,
                new Vector3(0f, 2.04f, 0f),
                new Vector3(0.54f, 3.40f, 0.54f),
                Quaternion.identity,
                materials.Concrete);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Capital",
                pillar.transform,
                new Vector3(0f, 3.88f, 0f),
                new Vector3(0.76f, 0.28f, 0.76f),
                Quaternion.identity,
                materials.BunkerConcrete);
        }

        private static void BuildSlattedBarricade(Transform root, in MaterialSet materials)
        {
            var barricade = new GameObject("Barricade_SlattedGrate");
            barricade.transform.SetParent(root, false);
            barricade.transform.localPosition = new Vector3(-12.6f, 0f, -10.6f);
            barricade.transform.localRotation = Quaternion.Euler(0f, 35f, 0f);
            GameObjectUtility.SetStaticEditorFlags(barricade, ShowcaseStaticFlags);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Frame_PostLeft",
                barricade.transform,
                new Vector3(-0.90f, 0.925f, 0f),
                new Vector3(0.10f, 1.85f, 0.12f),
                Quaternion.identity,
                materials.Metal);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Frame_PostRight",
                barricade.transform,
                new Vector3(0.90f, 0.925f, 0f),
                new Vector3(0.10f, 1.85f, 0.12f),
                Quaternion.identity,
                materials.Metal);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Frame_BottomBrace",
                barricade.transform,
                new Vector3(0f, 0.06f, 0f),
                new Vector3(1.70f, 0.12f, 0.12f),
                Quaternion.identity,
                materials.Metal);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Frame_TopBrace",
                barricade.transform,
                new Vector3(0f, 1.79f, 0f),
                new Vector3(1.70f, 0.12f, 0.12f),
                Quaternion.identity,
                materials.Metal);

            float[] slatHeights = { 0.28f, 0.52f, 0.76f, 1.00f, 1.24f, 1.48f };
            for (int i = 0; i < slatHeights.Length; i++)
            {
                Material slatMat = (i % 2 == 0) ? materials.PlankWood : materials.Metal;
                CreateStructuralPrimitive(
                    PrimitiveType.Cube,
                    $"Slat_0{i + 1}",
                    barricade.transform,
                    new Vector3(0f, slatHeights[i], 0f),
                    new Vector3(1.70f, 0.08f, 0.08f),
                    Quaternion.identity,
                    slatMat);
            }
        }

        private static void BuildCrateAndBarrelCluster(Transform root, in MaterialSet materials)
        {
            var cluster = new GameObject("Props_CrateAndBarrel");
            cluster.transform.SetParent(root, false);
            cluster.transform.localPosition = new Vector3(-15.5f, 0f, -13.5f);
            GameObjectUtility.SetStaticEditorFlags(cluster, ShowcaseStaticFlags);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Crate_Large",
                cluster.transform,
                new Vector3(0f, 0.45f, 0f),
                new Vector3(0.90f, 0.90f, 0.90f),
                Quaternion.Euler(0f, 14f, 0f),
                materials.PlankWood);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Crate_Medium",
                cluster.transform,
                new Vector3(0.76f, 0.34f, -0.30f),
                new Vector3(0.68f, 0.68f, 0.68f),
                Quaternion.Euler(0f, -22f, 0f),
                materials.Concrete);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Crate_Small",
                cluster.transform,
                new Vector3(-0.08f, 1.16f, 0.06f),
                new Vector3(0.52f, 0.52f, 0.52f),
                Quaternion.Euler(0f, -18f, 0f),
                materials.PlankWood);

            CreateStructuralPrimitive(
                PrimitiveType.Cylinder,
                "MetalDrum_Upright",
                cluster.transform,
                new Vector3(-0.40f, 0.475f, 0.85f),
                new Vector3(0.60f, 0.475f, 0.60f),
                Quaternion.identity,
                materials.Metal);

            CreateStructuralPrimitive(
                PrimitiveType.Cylinder,
                "MetalDrum_Tipped",
                cluster.transform,
                new Vector3(0.48f, 0.30f, 0.92f),
                new Vector3(0.60f, 0.475f, 0.60f),
                Quaternion.Euler(0f, 28f, 90f),
                materials.Metal);
        }

        private static void BuildCornerConduitFixture(Transform root, in MaterialSet materials)
        {
            var fixture = new GameObject("Fixture_CornerConduit");
            fixture.transform.SetParent(root, false);
            fixture.transform.localPosition = new Vector3(-16.55f, 0f, -14.55f);
            GameObjectUtility.SetStaticEditorFlags(fixture, ShowcaseStaticFlags);

            CreateStructuralPrimitive(
                PrimitiveType.Cylinder,
                "Conduit_VerticalPipe",
                fixture.transform,
                new Vector3(0f, 1.975f, 0f),
                new Vector3(0.10f, 1.975f, 0.10f),
                Quaternion.identity,
                materials.Metal);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Conduit_JunctionBox",
                fixture.transform,
                new Vector3(0.06f, 1.55f, 0.06f),
                new Vector3(0.26f, 0.34f, 0.22f),
                Quaternion.identity,
                materials.Metal);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Conduit_AmberStrip",
                fixture.transform,
                new Vector3(0.14f, 1.55f, 0.14f),
                new Vector3(0.12f, 0.22f, 0.04f),
                Quaternion.Euler(0f, -45f, 0f),
                materials.DoorAmber);

            var lightGo = new GameObject("CornerConduit_AmberAccentLight");
            lightGo.transform.SetParent(fixture.transform, false);
            lightGo.transform.localPosition = new Vector3(0.30f, 1.72f, 0.30f);

            Light accentLight = lightGo.AddComponent<Light>();
            accentLight.type = LightType.Point;
            accentLight.color = new Color(1.0f, 0.68f, 0.32f, 1.0f);
            accentLight.range = 4.2f;
            accentLight.intensity = 1.4f;
            accentLight.shadows = LightShadows.None;
            accentLight.cullingMask = ResolveShowcaseLightCullingMask();
        }

        private static void BuildHorrorSilhouettes(Transform root, in MaterialSet materials)
        {
            BuildSilhouette(
                root,
                "TargetSilhouette_Stalker",
                new Vector3(-15.3f, 0f, -10.2f),
                Quaternion.Euler(0f, 48f, 0f),
                torsoCenterY: 0.72f,
                torsoScale: new Vector3(0.40f, 0.72f, 0.26f),
                shouldersPos: new Vector3(0f, 1.32f, 0f),
                shouldersScale: new Vector3(0.58f, 0.18f, 0.26f),
                headPos: new Vector3(0f, 1.62f, 0.02f),
                headScale: new Vector3(0.24f, 0.32f, 0.24f),
                eyeCenterY: 1.65f,
                eyeOffsetZ: 0.146f,
                materials.WallDark,
                materials.StalkerCyanEye);

            BuildSilhouette(
                root,
                "TargetSilhouette_Shambler",
                new Vector3(-13.7f, 0f, -13.9f),
                Quaternion.Euler(0f, 32f, 0f),
                torsoCenterY: 0.54f,
                torsoScale: new Vector3(0.42f, 0.54f, 0.28f),
                shouldersPos: new Vector3(0f, 0.96f, 0.04f),
                shouldersScale: new Vector3(0.56f, 0.18f, 0.28f),
                headPos: new Vector3(0f, 1.24f, 0.10f),
                headScale: new Vector3(0.24f, 0.28f, 0.24f),
                eyeCenterY: 1.26f,
                eyeOffsetZ: 0.226f,
                materials.WallDark,
                materials.ShamblerRedEye);
        }

        private static void BuildSilhouette(
            Transform root,
            string name,
            Vector3 position,
            Quaternion rotation,
            float torsoCenterY,
            Vector3 torsoScale,
            Vector3 shouldersPos,
            Vector3 shouldersScale,
            Vector3 headPos,
            Vector3 headScale,
            float eyeCenterY,
            float eyeOffsetZ,
            Material bodyMat,
            Material eyeMat)
        {
            var silhouette = new GameObject(name);
            silhouette.transform.SetParent(root, false);
            silhouette.transform.localPosition = position;
            silhouette.transform.localRotation = rotation;
            GameObjectUtility.SetStaticEditorFlags(silhouette, ShowcaseStaticFlags);

            CreateStructuralPrimitive(
                PrimitiveType.Capsule,
                "Torso",
                silhouette.transform,
                new Vector3(0f, torsoCenterY, 0f),
                torsoScale,
                Quaternion.identity,
                bodyMat);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Shoulders",
                silhouette.transform,
                shouldersPos,
                shouldersScale,
                Quaternion.identity,
                bodyMat);

            CreateStructuralPrimitive(
                PrimitiveType.Cube,
                "Head",
                silhouette.transform,
                headPos,
                headScale,
                Quaternion.identity,
                bodyMat);

            CreateEyeQuad("Eye_Left", silhouette.transform, new Vector3(-0.048f, eyeCenterY, eyeOffsetZ), eyeMat);
            CreateEyeQuad("Eye_Right", silhouette.transform, new Vector3(0.048f, eyeCenterY, eyeOffsetZ), eyeMat);
        }

        private static GameObject CreateStructuralPrimitive(
            PrimitiveType primitiveType,
            string name,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Quaternion localRotation,
            Material material)
        {
            GameObject go = GameObject.CreatePrimitive(primitiveType);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation;
            go.transform.localScale = localScale;
            GameObjectUtility.SetStaticEditorFlags(go, ShowcaseStaticFlags);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = material;
                rend.shadowCastingMode = ShadowCastingMode.On;
                rend.receiveShadows = true;
            }

            Collider existingCollider = go.GetComponent<Collider>();
            if (existingCollider != null && !(existingCollider is BoxCollider))
            {
                Object.DestroyImmediate(existingCollider);
                go.AddComponent<BoxCollider>();
            }
            else if (existingCollider == null)
            {
                go.AddComponent<BoxCollider>();
            }

            return go;
        }

        private static void CreateEyeQuad(string name, Transform parent, Vector3 localPosition, Material eyeMaterial)
        {
            GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Quad);
            eye.name = name;
            eye.transform.SetParent(parent, false);
            eye.transform.localPosition = localPosition;
            eye.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            eye.transform.localScale = new Vector3(0.045f, 0.022f, 1f);
            GameObjectUtility.SetStaticEditorFlags(eye, ShowcaseStaticFlags);

            Collider col = eye.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);

            Renderer rend = eye.GetComponent<Renderer>();
            if (rend != null)
            {
                rend.sharedMaterial = eyeMaterial;
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;
            }
        }

        private static int ResolveShowcaseLightCullingMask()
        {
            CoopDualRigLayers.RefreshCache();
            int excludedMask = CoopDualRigLayers.FpViewModelMask | CoopDualRigLayers.LegacyViewModelMask;

            int legacyLayer = LayerMask.NameToLayer(CoopDualRigLayers.LegacyViewModelLayerName);
            if (legacyLayer >= 0)
                excludedMask |= 1 << legacyLayer;

            int fpLayer = LayerMask.NameToLayer(CoopDualRigLayers.FpViewModelLayerName);
            if (fpLayer >= 0)
                excludedMask |= 1 << fpLayer;

            return ~excludedMask;
        }
    }
}
