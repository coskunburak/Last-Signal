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
    /// P3-S05 Deterministic Enclosed Bunker Ceiling & Perimeter Light-Seal System (pre-SyntyPass).
    /// Builds two-sided shadow-casting roof slabs, overhead structural beams, perimeter fascia,
    /// and exterior window awning visors outside Environment_LowPolyArena so NavMesh baking stays clean,
    /// and supports 1-click clean removal when SyntyPass modular ceilings arrive.
    /// </summary>
    public static class CoopBunkerCeilingAuthoringUtility
    {
        public const string CeilingRootName = "Environment_BunkerCeiling_Temp";
        public const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";

        private const string BunkerConcreteMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_BunkerConcrete.mat";
        private const string WallDarkMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_WallDark.mat";
        private const string MetalMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_Metal.mat";

        private const StaticEditorFlags CeilingStaticFlags =
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.OccludeeStatic |
            StaticEditorFlags.OccluderStatic;

        [MenuItem("Last Signal/Coop Zombies/17. Build Enclosed Bunker Ceiling (Pre-Synty Temp)")]
        public static void BuildTempCeilingMenu()
        {
            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[CoopZombies][P3-S05] Failed to open scene at {ArenaScenePath}.");
                return;
            }

            BuildOrUpdateTempCeilingInActiveScene();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[CoopZombies][P3-S05] Built '{CeilingRootName}' and saved {ArenaScenePath}.");
        }

        [MenuItem("Last Signal/Coop Zombies/18. Remove Temp Bunker Ceiling (SyntyPass Ready)")]
        public static void RemoveTempCeilingMenu()
        {
            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[CoopZombies][P3-S05] Failed to open scene at {ArenaScenePath}.");
                return;
            }

            bool removed = RemoveTempCeilingInActiveScene();
            if (removed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, ArenaScenePath);
                AssetDatabase.SaveAssets();
            }

            Debug.Log($"[CoopZombies][P3-S05] RemoveTempCeiling completed (removed={removed}) in {ArenaScenePath}.");
        }

        public static GameObject BuildOrUpdateTempCeilingInActiveScene()
        {
            RemoveTempCeilingInActiveScene();

            Material concreteMat = ResolveMatteConcreteMaterial();
            Material metalMat = AssetDatabase.LoadAssetAtPath<Material>(MetalMatPath) ?? concreteMat;

            var root = new GameObject(CeilingRootName);
            GameObjectUtility.SetStaticEditorFlags(root, CeilingStaticFlags);

            NavMeshModifier rootModifier = root.AddComponent<NavMeshModifier>();
            rootModifier.overrideArea = false;
            rootModifier.ignoreFromBuild = true;

            BuildRoofSlabs(root.transform, concreteMat);
            BuildCeilingBeams(root.transform, metalMat);
            BuildPerimeterLightSeal(root.transform, concreteMat);
            BuildWindowLightBaffles(root.transform, metalMat);

            EditorUtility.SetDirty(root);
            return root;
        }

        public static bool RemoveTempCeilingInActiveScene()
        {
            bool removedAny = false;
            GameObject existing = GameObject.Find(CeilingRootName);
            while (existing != null)
            {
                Object.DestroyImmediate(existing);
                removedAny = true;
                existing = GameObject.Find(CeilingRootName);
            }
            return removedAny;
        }

        private static void BuildRoofSlabs(Transform root, Material concreteMat)
        {
            var group = new GameObject("RoofSlabs");
            group.transform.SetParent(root, false);

            CreateCeilingBox(
                "RoofSlab_MainWest",
                group.transform,
                new Vector3(0f, 4.22f, 8.50f),
                new Vector3(36.50f, 0.40f, 49.50f),
                Quaternion.identity,
                concreteMat,
                ShadowCastingMode.TwoSided,
                keepCollider: true,
                addNavMeshIgnore: true);

            CreateCeilingBox(
                "RoofSlab_EastArmory",
                group.transform,
                new Vector3(27.25f, 4.22f, 1.00f),
                new Vector3(20.00f, 0.40f, 26.50f),
                Quaternion.identity,
                concreteMat,
                ShadowCastingMode.TwoSided,
                keepCollider: true,
                addNavMeshIgnore: true);
        }

        private static void BuildCeilingBeams(Transform root, Material metalMat)
        {
            var group = new GameObject("CeilingBeams");
            group.transform.SetParent(root, false);

            float[] courtyardZ = { -11.5f, -5.5f, 0.5f, 6.5f };
            for (int i = 0; i < courtyardZ.Length; i++)
            {
                CreateCeilingBox(
                    $"Beam_Courtyard_{i + 1}",
                    group.transform,
                    new Vector3(0f, 3.86f, courtyardZ[i]),
                    new Vector3(34.0f, 0.32f, 0.42f),
                    Quaternion.identity,
                    metalMat,
                    ShadowCastingMode.On,
                    keepCollider: false,
                    addNavMeshIgnore: false);
            }

            float[] northYardZ = { 16.5f, 22.5f, 28.5f };
            for (int i = 0; i < northYardZ.Length; i++)
            {
                CreateCeilingBox(
                    $"Beam_NorthYard_{i + 1}",
                    group.transform,
                    new Vector3(0f, 3.86f, northYardZ[i]),
                    new Vector3(34.0f, 0.32f, 0.42f),
                    Quaternion.identity,
                    metalMat,
                    ShadowCastingMode.On,
                    keepCollider: false,
                    addNavMeshIgnore: false);
            }

            float[] eastArmoryX = { 21.5f, 27.0f, 32.5f };
            for (int i = 0; i < eastArmoryX.Length; i++)
            {
                CreateCeilingBox(
                    $"Beam_EastArmory_{i + 1}",
                    group.transform,
                    new Vector3(eastArmoryX[i], 3.86f, 1.0f),
                    new Vector3(0.42f, 0.32f, 24.0f),
                    Quaternion.identity,
                    metalMat,
                    ShadowCastingMode.On,
                    keepCollider: false,
                    addNavMeshIgnore: false);
            }
        }

        private static void BuildPerimeterLightSeal(Transform root, Material concreteMat)
        {
            var group = new GameObject("PerimeterLightSeal");
            group.transform.SetParent(root, false);

            var specs = new (string Name, Vector3 Pos, Vector3 Scale)[]
            {
                ("Fascia_Courtyard_South",     new Vector3(0f,     4.10f, -15.95f), new Vector3(36.50f, 0.50f, 0.45f)),
                ("Fascia_West_Full",           new Vector3(-17.95f, 4.10f, 8.50f),  new Vector3(0.45f,  0.50f, 49.50f)),
                ("Fascia_North_Top",           new Vector3(0f,     4.10f, 32.95f),  new Vector3(36.50f, 0.50f, 0.45f)),
                ("Fascia_North_East",          new Vector3(17.95f, 4.10f, 23.25f),  new Vector3(0.45f,  0.50f, 19.80f)),
                ("Fascia_Courtyard_EastSouth", new Vector3(17.95f, 4.10f, -13.75f), new Vector3(0.45f,  0.50f, 5.00f)),
                ("Fascia_EastArmory_North",    new Vector3(27.25f, 4.10f, 13.95f),  new Vector3(19.60f, 0.50f, 0.45f)),
                ("Fascia_EastArmory_South",    new Vector3(27.25f, 4.10f, -11.95f), new Vector3(19.60f, 0.50f, 0.45f)),
                ("Fascia_EastArmory_Far",      new Vector3(36.95f, 4.10f, 1.00f),   new Vector3(0.45f,  0.50f, 26.50f)),
            };

            for (int i = 0; i < specs.Length; i++)
            {
                CreateCeilingBox(
                    specs[i].Name,
                    group.transform,
                    specs[i].Pos,
                    specs[i].Scale,
                    Quaternion.identity,
                    concreteMat,
                    ShadowCastingMode.TwoSided,
                    keepCollider: false,
                    addNavMeshIgnore: false);
            }
        }

        private static void BuildWindowLightBaffles(Transform root, Material metalMat)
        {
            var group = new GameObject("WindowLightBaffles");
            group.transform.SetParent(root, false);

            var visors = new (string Name, Vector3 Pos, Vector3 Outward)[]
            {
                ("Visor_South_W1", new Vector3(-8f,    2.65f, -16.45f), new Vector3(0f, 0f, -1f)),
                ("Visor_South_W2", new Vector3(8f,     2.65f, -16.45f), new Vector3(0f, 0f, -1f)),
                ("Visor_West_W1",  new Vector3(-18.45f, 2.65f, -6f),    new Vector3(-1f, 0f, 0f)),
                ("Visor_West_W2",  new Vector3(-18.45f, 2.65f, 4f),     new Vector3(-1f, 0f, 0f)),
                ("Visor_North_W1", new Vector3(-8f,    2.65f, 33.45f),  new Vector3(0f, 0f, 1f)),
                ("Visor_North_W2", new Vector3(8f,     2.65f, 33.45f),  new Vector3(0f, 0f, 1f)),
                ("Visor_East_W1",  new Vector3(37.45f, 2.65f, -4f),     new Vector3(1f, 0f, 0f)),
                ("Visor_East_W2",  new Vector3(37.45f, 2.65f, 6f),      new Vector3(1f, 0f, 0f)),
            };

            Vector3 visorScale = new Vector3(2.8f, 0.14f, 1.1f);
            for (int i = 0; i < visors.Length; i++)
            {
                Quaternion rot = Quaternion.LookRotation(visors[i].Outward, Vector3.up) * Quaternion.Euler(15f, 0f, 0f);
                CreateCeilingBox(
                    visors[i].Name,
                    group.transform,
                    visors[i].Pos,
                    visorScale,
                    rot,
                    metalMat,
                    ShadowCastingMode.TwoSided,
                    keepCollider: false,
                    addNavMeshIgnore: false);
            }
        }

        private static GameObject CreateCeilingBox(
            string name,
            Transform parent,
            Vector3 position,
            Vector3 scale,
            Quaternion rotation,
            Material material,
            ShadowCastingMode shadowMode,
            bool keepCollider,
            bool addNavMeshIgnore)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;

            GameObjectUtility.SetStaticEditorFlags(go, CeilingStaticFlags);

            if (!keepCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null)
                    Object.DestroyImmediate(col);
            }

            if (addNavMeshIgnore)
            {
                NavMeshModifier modifier = go.AddComponent<NavMeshModifier>();
                modifier.overrideArea = false;
                modifier.ignoreFromBuild = true;
            }

            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = shadowMode;
                renderer.receiveShadows = true;
            }

            return go;
        }

        private static Material ResolveMatteConcreteMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(BunkerConcreteMatPath)
                ?? AssetDatabase.LoadAssetAtPath<Material>(WallDarkMatPath);

            if (mat != null && mat.HasFloat("_Smoothness") && mat.GetFloat("_Smoothness") > 0.18f)
            {
                mat.SetFloat("_Smoothness", 0.15f);
                EditorUtility.SetDirty(mat);
            }

            return mat;
        }
    }
}
