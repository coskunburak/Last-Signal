using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if LS_HAS_NGO
using Unity.Netcode;
#endif
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S031 Editor Authoring &amp; Validation Menu:
    /// Creates pre-authored URP 17.5.0 materials (RelayNodeChassis, RelaySkyBeam, RelayDefenseRing),
    /// builds PF_RelayNode.prefab, binds CoopPolygonThemeCatalog.asset slots,
    /// and places RelayNode_0..2 + CoopRelayQuestController into CZ_Arena_AshCreek.unity.
    /// </summary>
    public static class CoopS031RelayAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/14. Build S031 Relay Quest Nodes, Materials & Validate";
        private const string StationsPrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/Stations";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";

        public const string RelayNodePrefabPath = StationsPrefabsDir + "/PF_RelayNode.prefab";
        public const string RelayChassisMatPath = MaterialsDir + "/LP_RelayNodeChassis.mat";
        public const string RelaySkyBeamMatPath = MaterialsDir + "/LP_RelaySkyBeam.mat";
        public const string RelayRingMatPath = MaterialsDir + "/LP_RelayDefenseRing.mat";

        private static readonly (string Name, string ZoneLabel, Vector3 Position)[] CanonicalNodes =
        {
            ("RelayNode_0", "North Depot", new Vector3(11.5f, 0f, 22.5f)),
            ("RelayNode_1", "South Loading Bay", new Vector3(-1.5f, 0f, -11.5f)),
            ("RelayNode_2", "East Perimeter", new Vector3(28.5f, 0f, -6.5f))
        };

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS031RelayQuest()
        {
            int errorCount = 0;

            CoopPolygonThemeCatalog catalog = BuildRelayAssetsAndBindCatalog(ref errorCount);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S031] Theme catalog not found at {ThemeCatalogPath}.");
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[CoopZombies][S031] Failed to open scene at {ArenaScenePath}.");
                return;
            }

            GameObject interactablesRoot = GameObject.Find("Interactables_CoopZombies");
            if (interactablesRoot == null)
            {
                interactablesRoot = new GameObject("Interactables_CoopZombies");
            }

            CoopZombieMatchController matchCtrl = Object.FindAnyObjectByType<CoopZombieMatchController>();
            CoopRelayQuestController controller = EnsureRelayQuestInCurrentScene(catalog, interactablesRoot.transform, matchCtrl);

            ValidateRelayScene(catalog, controller, scene, ref errorCount);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (errorCount == 0)
            {
                Selection.activeObject = controller != null ? (Object)controller.gameObject : catalog;
                EditorGUIUtility.PingObject(Selection.activeObject);
                Debug.Log("[CoopZombies][S031] Built & validated URP RelayNode materials, PF_RelayNode.prefab, CoopPolygonThemeCatalog bindings, and 3 Relay Nodes + CoopRelayQuestController in CZ_Arena_AshCreek.unity.");
            }
            else
            {
                Debug.LogError($"[CoopZombies][S031] Validation finished with {errorCount} error(s).");
            }
        }

        public static CoopPolygonThemeCatalog BuildRelayAssetsAndBindCatalog(ref int errorCount)
        {
            EnsureFolder(StationsPrefabsDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/LastSignal/Config");

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                errorCount++;
                return null;
            }

            Shader urpLit = ResolveShader("Universal Render Pipeline/Lit");
            Shader urpUnlit = ResolveShader("Universal Render Pipeline/Unlit");
            if (urpLit == null || urpUnlit == null)
            {
                Debug.LogError("[CoopZombies][S031] Failed to resolve URP 17.5.0 Lit/Unlit shaders.");
                errorCount++;
                return catalog;
            }

            Material chassisMat = CreateOrUpdateLitMaterial(
                RelayChassisMatPath,
                urpLit,
                catalog.MetalAccentColor,
                0.35f,
                catalog.EmergencyAmberColor * 0.45f);

            Material beamMat = CreateOrUpdateTransparentUnlitMaterial(
                RelaySkyBeamMatPath,
                urpUnlit,
                new Color(catalog.PowerActiveCyanColor.r, catalog.PowerActiveCyanColor.g, catalog.PowerActiveCyanColor.b, 0.42f),
                additive: true);

            Material ringMat = CreateOrUpdateTransparentUnlitMaterial(
                RelayRingMatPath,
                urpUnlit,
                new Color(catalog.PowerActiveCyanColor.r, catalog.PowerActiveCyanColor.g, catalog.PowerActiveCyanColor.b, 0.85f),
                additive: false);

            GameObject relayPrefab = BuildRelayNodePrefab(chassisMat, beamMat, ringMat);
            if (relayPrefab == null)
            {
                Debug.LogError("[CoopZombies][S031] Failed to save PF_RelayNode.prefab.");
                errorCount++;
            }

            catalog.RelayNodePrefab = relayPrefab;
            catalog.RelaySkyBeamMaterial = beamMat;
            catalog.RelayRingMaterial = ringMat;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        public static CoopRelayQuestController EnsureRelayQuestInCurrentScene(
            CoopPolygonThemeCatalog catalog,
            Transform interactablesParent,
            CoopZombieMatchController matchCtrl)
        {
            int ignored = 0;
            if (catalog == null || catalog.RelayNodePrefab == null || catalog.RelaySkyBeamMaterial == null || catalog.RelayRingMaterial == null)
                catalog = BuildRelayAssetsAndBindCatalog(ref ignored) ?? catalog;

            // Remove existing relay objects to keep re-runs 100% idempotent with zero duplicates.
            CoopRelayNodeInteractable[] existingNodes = Object.FindObjectsByType<CoopRelayNodeInteractable>(FindObjectsInactive.Include);
            for (int i = 0; i < existingNodes.Length; i++)
            {
                if (existingNodes[i] != null)
                    Object.DestroyImmediate(existingNodes[i].gameObject);
            }

            CoopRelayQuestController[] existingControllers = Object.FindObjectsByType<CoopRelayQuestController>(FindObjectsInactive.Include);
            for (int i = 0; i < existingControllers.Length; i++)
            {
                if (existingControllers[i] != null)
                    Object.DestroyImmediate(existingControllers[i].gameObject);
            }

            var ctrlGo = new GameObject("CoopRelayQuestController");
#if LS_HAS_NGO
            ctrlGo.AddComponent<NetworkObject>();
#endif
            var controller = ctrlGo.AddComponent<CoopRelayQuestController>();

            var spawnedNodes = new CoopRelayNodeInteractable[BalanceCatalog.RelayNodeCount];
            for (int i = 0; i < CanonicalNodes.Length; i++)
            {
                var spec = CanonicalNodes[i];
                GameObject nodeGo = catalog != null && catalog.RelayNodePrefab != null
                    ? PrefabUtility.InstantiatePrefab(catalog.RelayNodePrefab) as GameObject
                    : null;

                if (nodeGo == null)
                {
                    nodeGo = new GameObject(spec.Name);
                    nodeGo.AddComponent<CoopRelayNodeInteractable>();
                }

                nodeGo.name = spec.Name;
                if (interactablesParent != null)
                    nodeGo.transform.SetParent(interactablesParent, false);
                nodeGo.transform.position = spec.Position;
                nodeGo.transform.rotation = Quaternion.identity;

                CoopRelayNodeInteractable node = nodeGo.GetComponent<CoopRelayNodeInteractable>();
                Transform consoleT = nodeGo.transform.Find("RelayConsoleCore");
                Transform beamT = nodeGo.transform.Find("RelaySkyBeam");
                Transform ringT = nodeGo.transform.Find("DefenseRing");
                Transform lightT = nodeGo.transform.Find("StatusBeaconLight");

                node.Configure(
                    i,
                    spec.ZoneLabel,
                    BalanceCatalog.RelayDefenseRadiusMeters,
                    controller,
                    consoleT != null ? consoleT.GetComponent<Renderer>() : nodeGo.GetComponentInChildren<Renderer>(),
                    beamT != null ? beamT.GetComponent<Renderer>() : null,
                    ringT != null ? ringT.GetComponent<LineRenderer>() : null,
                    lightT != null ? lightT.GetComponent<Light>() : null);

                EditorUtility.SetDirty(node);
                spawnedNodes[i] = node;
            }

            controller.BindMatch(matchCtrl);
            controller.RegisterNodes(spawnedNodes);

            var ctrlSo = new SerializedObject(controller);
            ctrlSo.FindProperty("_match").objectReferenceValue = matchCtrl;
            SerializedProperty nodesProp = ctrlSo.FindProperty("_nodes");
            nodesProp.arraySize = spawnedNodes.Length;
            for (int i = 0; i < spawnedNodes.Length; i++)
                nodesProp.GetArrayElementAtIndex(i).objectReferenceValue = spawnedNodes[i];
            ctrlSo.ApplyModifiedPropertiesWithoutUndo();

            if (matchCtrl != null)
                matchCtrl.BindRelayQuestController(controller);

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static GameObject BuildRelayNodePrefab(Material chassisMat, Material beamMat, Material ringMat)
        {
            var root = new GameObject("PF_RelayNode");
            root.layer = 0;

            try
            {
                var collider = root.AddComponent<BoxCollider>();
                collider.center = new Vector3(0f, 1.0f, 0f);
                collider.size = new Vector3(1.1f, 2.0f, 1.1f);

                // Base pedestal + console + antenna mast
                GameObject basePedestal = GameObject.CreatePrimitive(PrimitiveType.Cube);
                basePedestal.name = "RelayPedestal";
                basePedestal.layer = 2;
                StripColliderImmediate(basePedestal);
                basePedestal.transform.SetParent(root.transform, false);
                basePedestal.transform.localPosition = new Vector3(0f, 0.45f, 0f);
                basePedestal.transform.localScale = new Vector3(0.95f, 0.90f, 0.95f);
                ConfigureRenderer(basePedestal, chassisMat, ShadowCastingMode.On);

                GameObject consoleCore = GameObject.CreatePrimitive(PrimitiveType.Cube);
                consoleCore.name = "RelayConsoleCore";
                consoleCore.layer = 2;
                StripColliderImmediate(consoleCore);
                consoleCore.transform.SetParent(root.transform, false);
                consoleCore.transform.localPosition = new Vector3(0f, 1.25f, 0f);
                consoleCore.transform.localScale = new Vector3(0.62f, 0.65f, 0.62f);
                ConfigureRenderer(consoleCore, chassisMat, ShadowCastingMode.On);

                GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                mast.name = "RelayAntennaMast";
                mast.layer = 2;
                StripColliderImmediate(mast);
                mast.transform.SetParent(root.transform, false);
                mast.transform.localPosition = new Vector3(0f, 2.35f, 0f);
                mast.transform.localScale = new Vector3(0.14f, 0.85f, 0.14f);
                ConfigureRenderer(mast, chassisMat, ShadowCastingMode.Off);

                // Sky-Beam child (Layer 2, collider stripped, disabled until node alignment completes)
                GameObject beamGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                beamGo.name = "RelaySkyBeam";
                beamGo.layer = 2;
                StripColliderImmediate(beamGo);
                beamGo.transform.SetParent(root.transform, false);
                beamGo.transform.localPosition = new Vector3(0f, 22.0f, 0f);
                beamGo.transform.localScale = new Vector3(0.42f, 20.0f, 0.42f);
                ConfigureRenderer(beamGo, beamMat, ShadowCastingMode.Off);
                beamGo.SetActive(false);

                // 8.0m Defense Ring child (Layer 2, LineRenderer)
                var ringGo = new GameObject("DefenseRing");
                ringGo.layer = 2;
                ringGo.transform.SetParent(root.transform, false);
                ringGo.transform.localPosition = Vector3.zero;
                var line = ringGo.AddComponent<LineRenderer>();
                line.useWorldSpace = false;
                line.loop = true;
                line.startWidth = 0.14f;
                line.endWidth = 0.14f;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sharedMaterial = ringMat;
                line.enabled = false;

                var lightGo = new GameObject("StatusBeaconLight");
                lightGo.layer = 2;
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 1.75f, 0f);
                var beaconLight = lightGo.AddComponent<Light>();
                beaconLight.type = LightType.Point;
                beaconLight.range = 7.5f;
                beaconLight.intensity = 0.8f;

                var interactable = root.AddComponent<CoopRelayNodeInteractable>();
                interactable.Configure(
                    0,
                    "Outer Perimeter",
                    BalanceCatalog.RelayDefenseRadiusMeters,
                    null,
                    consoleCore.GetComponent<Renderer>(),
                    beamGo.GetComponent<Renderer>(),
                    line,
                    beaconLight);

                return PrefabUtility.SaveAsPrefabAsset(root, RelayNodePrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void ValidateRelayScene(
            CoopPolygonThemeCatalog catalog,
            CoopRelayQuestController controller,
            Scene scene,
            ref int errorCount)
        {
            if (catalog.RelayNodePrefab == null || catalog.RelaySkyBeamMaterial == null || catalog.RelayRingMaterial == null)
            {
                Debug.LogError("[CoopZombies][S031] CoopPolygonThemeCatalog is missing one or more S031 Relay slots.");
                errorCount++;
            }

            if (controller == null || controller.Nodes == null || controller.Nodes.Length != BalanceCatalog.RelayNodeCount)
            {
                Debug.LogError("[CoopZombies][S031] CoopRelayQuestController missing or does not reference 3 Relay Nodes.");
                errorCount++;
            }
            else
            {
                for (int i = 0; i < controller.Nodes.Length; i++)
                {
                    if (controller.Nodes[i] == null)
                    {
                        Debug.LogError($"[CoopZombies][S031] RelayNode[{i}] reference is null on CoopRelayQuestController.");
                        errorCount++;
                    }
                }
            }

            int missingScripts = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
                missingScripts += CountMissingScriptsRecursive(roots[i]);

            if (missingScripts > 0)
            {
                Debug.LogError($"[CoopZombies][S031] Detected {missingScripts} missing script component(s) in {scene.name}.");
                errorCount++;
            }
        }

        private static int CountMissingScriptsRecursive(GameObject go)
        {
            int count = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go);
            Transform t = go.transform;
            for (int i = 0; i < t.childCount; i++)
                count += CountMissingScriptsRecursive(t.GetChild(i).gameObject);
            return count;
        }

        private static Shader ResolveShader(string shaderName)
        {
            Shader s = Shader.Find(shaderName);
            if (s == null && GraphicsSettings.currentRenderPipeline != null)
                s = GraphicsSettings.currentRenderPipeline.defaultShader;
            return s;
        }

        private static Material CreateOrUpdateLitMaterial(
            string path,
            Shader shader,
            Color baseColor,
            float smoothness,
            Color emissionColor)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateTransparentUnlitMaterial(
            string path,
            Shader unlitShader,
            Color baseColor,
            bool additive)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(unlitShader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != unlitShader)
            {
                mat.shader = unlitShader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ConfigureRenderer(GameObject go, Material mat, ShadowCastingMode shadowMode)
        {
            Renderer rend = go.GetComponent<Renderer>();
            if (rend == null)
                return;
            rend.shadowCastingMode = shadowMode;
            if (mat != null)
                rend.sharedMaterial = mat;
        }

        private static void StripColliderImmediate(GameObject go)
        {
            if (go == null)
                return;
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
