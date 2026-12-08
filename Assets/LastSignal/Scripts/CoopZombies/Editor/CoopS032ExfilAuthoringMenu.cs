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
    /// S032 Editor Authoring &amp; Validation Menu:
    /// Creates pre-authored URP 17.5.0 Exfil materials (LP_ExfilPadRing, LP_ExfilBeacon),
    /// binds CoopPolygonThemeCatalog.asset slots, configures ExfilRadioBeacon + 15.0 m ExfilPadPerimeter
    /// with 4 emerald flare beacons, and wires CoopExfilSiegeController + CoopMatchSummaryUi
    /// into CZ_Arena_AshCreek.unity.
    /// </summary>
    public static class CoopS032ExfilAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/15. Build S032 Exfil Siege Pad, Materials & Validate";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";

        public const string ExfilPadRingMatPath = MaterialsDir + "/LP_ExfilPadRing.mat";
        public const string ExfilBeaconMatPath = MaterialsDir + "/LP_ExfilBeacon.mat";

        private static readonly Vector3[] CardinalFlareDirs =
        {
            new Vector3(0f, 0f, 1f),
            new Vector3(0f, 0f, -1f),
            new Vector3(1f, 0f, 0f),
            new Vector3(-1f, 0f, 0f)
        };

        private static readonly string[] CardinalFlareNames =
        {
            "ExfilFlare_N",
            "ExfilFlare_S",
            "ExfilFlare_E",
            "ExfilFlare_W"
        };

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS032Exfil()
        {
            int errorCount = 0;

            CoopPolygonThemeCatalog catalog = BuildExfilAssetsAndBindCatalog(ref errorCount);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S032] Theme catalog not found at {ThemeCatalogPath}.");
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                Debug.LogError($"[CoopZombies][S032] Failed to open scene at {ArenaScenePath}.");
                return;
            }

            GameObject interactablesRoot = GameObject.Find("Interactables_CoopZombies");
            if (interactablesRoot == null)
                interactablesRoot = new GameObject("Interactables_CoopZombies");

            CoopZombieMatchController matchCtrl = Object.FindAnyObjectByType<CoopZombieMatchController>();
            CoopRelayQuestController relayCtrl = Object.FindAnyObjectByType<CoopRelayQuestController>();

            EnsureExfilSiegeInCurrentScene(
                catalog,
                interactablesRoot.transform,
                matchCtrl,
                relayCtrl,
                out CoopExfilSiegeController siegeCtrl,
                out CoopMatchSummaryUi summaryUi,
                out CoopExfilRadio radio,
                ref errorCount);

            ValidateExfilScene(catalog, siegeCtrl, summaryUi, radio, scene, ref errorCount);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ArenaScenePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (errorCount == 0)
            {
                Selection.activeObject = siegeCtrl != null ? (Object)siegeCtrl.gameObject : catalog;
                EditorGUIUtility.PingObject(Selection.activeObject);
                Debug.Log("[CoopZombies][S032] Built & validated URP Exfil materials, CoopPolygonThemeCatalog bindings, ExfilRadioBeacon, 15m ExfilPadPerimeter, CoopExfilSiegeController & CoopMatchSummaryUi in CZ_Arena_AshCreek.unity.");
            }
            else
            {
                Debug.LogError($"[CoopZombies][S032] Validation finished with {errorCount} error(s).");
            }
        }

        public static CoopPolygonThemeCatalog BuildExfilAssetsAndBindCatalog(ref int errorCount)
        {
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
                Debug.LogError("[CoopZombies][S032] Failed to resolve URP 17.5.0 Lit/Unlit shaders.");
                errorCount++;
                return catalog;
            }

            Color emerald = catalog.ExfilGreenColor;
            Material padRingMat = CreateOrUpdateTransparentUnlitMaterial(
                ExfilPadRingMatPath,
                urpUnlit,
                new Color(emerald.r, emerald.g, emerald.b, 0.85f));

            Material beaconMat = CreateOrUpdateLitMaterial(
                ExfilBeaconMatPath,
                urpLit,
                emerald,
                0.45f,
                emerald * 1.4f);

            catalog.ExfilPadRingMaterial = padRingMat;
            catalog.ExfilBeaconMaterial = beaconMat;
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        public static void EnsureExfilSiegeInCurrentScene(
            CoopPolygonThemeCatalog catalog,
            Transform interactablesParent,
            CoopZombieMatchController matchCtrl,
            CoopRelayQuestController relayCtrl,
            out CoopExfilSiegeController siegeCtrl,
            out CoopMatchSummaryUi summaryUi,
            out CoopExfilRadio radio,
            ref int errorCount)
        {
            if (catalog == null || catalog.ExfilPadRingMaterial == null || catalog.ExfilBeaconMaterial == null)
                catalog = BuildExfilAssetsAndBindCatalog(ref errorCount) ?? catalog;

            radio = FindExfilRadio();
            if (radio == null)
            {
                var radioGo = new GameObject("ExfilRadioBeacon");
                if (interactablesParent != null)
                    radioGo.transform.SetParent(interactablesParent, false);
                radioGo.transform.position = new Vector3(0f, 0f, -8f);
                var box = radioGo.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.9f, 0f);
                box.size = new Vector3(1.0f, 1.8f, 1.0f);
                radio = radioGo.AddComponent<CoopExfilRadio>();
            }

            EnsureRadioBeaconVisuals(radio, catalog != null ? catalog.ExfilBeaconMaterial : null);

            GameObject existingPad = GameObject.Find("ExfilPadPerimeter");
            if (existingPad != null)
                Object.DestroyImmediate(existingPad);

            var padGo = new GameObject("ExfilPadPerimeter");
            padGo.layer = 2;
            if (interactablesParent != null)
                padGo.transform.SetParent(interactablesParent, false);

            Vector3 radioPos = radio.transform.position;
            padGo.transform.position = new Vector3(radioPos.x, 0f, radioPos.z);

            var ringLine = padGo.AddComponent<LineRenderer>();
            ringLine.useWorldSpace = false;
            ringLine.loop = true;
            ringLine.startWidth = 0.18f;
            ringLine.endWidth = 0.18f;
            ringLine.positionCount = 48;
            ringLine.shadowCastingMode = ShadowCastingMode.Off;
            ringLine.receiveShadows = false;
            if (catalog != null && catalog.ExfilPadRingMaterial != null)
                ringLine.sharedMaterial = catalog.ExfilPadRingMaterial;

            float radius = BalanceCatalog.ExfilPadRadiusMeters;
            float step = Mathf.PI * 2f / 48;
            for (int i = 0; i < 48; i++)
            {
                float a = i * step;
                ringLine.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0.12f, Mathf.Sin(a) * radius));
            }
            ringLine.enabled = false;

            var flareRenderers = new Renderer[CardinalFlareDirs.Length];
            for (int i = 0; i < CardinalFlareDirs.Length; i++)
            {
                GameObject flareGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                flareGo.name = CardinalFlareNames[i];
                flareGo.layer = 2;
                Collider col = flareGo.GetComponent<Collider>();
                if (col != null)
                    Object.DestroyImmediate(col);
                flareGo.transform.SetParent(padGo.transform, false);
                flareGo.transform.localPosition = CardinalFlareDirs[i] * radius + new Vector3(0f, 0.45f, 0f);
                flareGo.transform.localScale = new Vector3(0.28f, 0.45f, 0.28f);
                Renderer r = flareGo.GetComponent<Renderer>();
                if (r != null)
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    if (catalog != null && catalog.ExfilBeaconMaterial != null)
                        r.sharedMaterial = catalog.ExfilBeaconMaterial;
                    r.enabled = false;
                }
                flareRenderers[i] = r;
            }

            var padLightGo = new GameObject("ExfilPadBeaconLight");
            padLightGo.layer = 2;
            padLightGo.transform.SetParent(padGo.transform, false);
            padLightGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            var padLight = padLightGo.AddComponent<Light>();
            padLight.type = LightType.Point;
            padLight.range = 22.0f;
            padLight.intensity = 2.0f;
            padLight.color = catalog != null ? catalog.ExfilGreenColor : new Color(0.180f, 0.780f, 0.440f, 1f);
            padLight.enabled = false;

            // Idempotently replace CoopExfilSiegeController and CoopMatchSummaryUi
            CoopExfilSiegeController[] existingSieges = Object.FindObjectsByType<CoopExfilSiegeController>(FindObjectsInactive.Include);
            for (int i = 0; i < existingSieges.Length; i++)
            {
                if (existingSieges[i] != null)
                    Object.DestroyImmediate(existingSieges[i].gameObject);
            }

            CoopMatchSummaryUi[] existingSummaries = Object.FindObjectsByType<CoopMatchSummaryUi>(FindObjectsInactive.Include);
            for (int i = 0; i < existingSummaries.Length; i++)
            {
                if (existingSummaries[i] != null)
                    Object.DestroyImmediate(existingSummaries[i].gameObject);
            }

            var summaryGo = new GameObject("CoopMatchSummaryUi");
            summaryUi = summaryGo.AddComponent<CoopMatchSummaryUi>();
            summaryUi.Configure(matchCtrl);

            var summarySo = new SerializedObject(summaryUi);
            summarySo.FindProperty("_match").objectReferenceValue = matchCtrl;
            summarySo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(summaryUi);

            var siegeGo = new GameObject("CoopExfilSiegeController");
#if LS_HAS_NGO
            siegeGo.AddComponent<NetworkObject>();
#endif
            siegeCtrl = siegeGo.AddComponent<CoopExfilSiegeController>();
            siegeCtrl.ConfigureReferences(
                matchCtrl,
                relayCtrl,
                radio,
                padGo.transform,
                ringLine,
                flareRenderers,
                padLight,
                summaryUi);

            var siegeSo = new SerializedObject(siegeCtrl);
            siegeSo.FindProperty("_match").objectReferenceValue = matchCtrl;
            siegeSo.FindProperty("_relayQuest").objectReferenceValue = relayCtrl;
            siegeSo.FindProperty("_exfilRadio").objectReferenceValue = radio;
            siegeSo.FindProperty("_exfilPadCenter").objectReferenceValue = padGo.transform;
            siegeSo.FindProperty("_exfilPadPerimeterRing").objectReferenceValue = ringLine;
            SerializedProperty flaresProp = siegeSo.FindProperty("_exfilFlareRenderers");
            flaresProp.arraySize = flareRenderers.Length;
            for (int i = 0; i < flareRenderers.Length; i++)
                flaresProp.GetArrayElementAtIndex(i).objectReferenceValue = flareRenderers[i];
            siegeSo.FindProperty("_exfilPadBeaconLight").objectReferenceValue = padLight;
            siegeSo.FindProperty("_matchSummaryUi").objectReferenceValue = summaryUi;
            siegeSo.ApplyModifiedPropertiesWithoutUndo();

            if (matchCtrl != null)
            {
                matchCtrl.BindExfilSiegeController(siegeCtrl);
                matchCtrl.BindMatchSummaryUi(summaryUi);
                EditorUtility.SetDirty(matchCtrl);
            }

            EditorUtility.SetDirty(radio);
            EditorUtility.SetDirty(siegeCtrl);
        }

        private static CoopExfilRadio FindExfilRadio()
        {
            GameObject named = GameObject.Find("ExfilRadioBeacon");
            if (named != null)
            {
                CoopExfilRadio comp = named.GetComponent<CoopExfilRadio>();
                if (comp != null)
                    return comp;
            }
            return Object.FindAnyObjectByType<CoopExfilRadio>();
        }

        private static void EnsureRadioBeaconVisuals(CoopExfilRadio radio, Material beaconMat)
        {
            if (radio == null)
                return;

            Renderer beaconRend = radio.GetComponentInChildren<Renderer>();
            if (beaconRend == null)
            {
                GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                orb.name = "ExfilBeaconIndicator";
                orb.layer = 2;
                Collider col = orb.GetComponent<Collider>();
                if (col != null)
                    Object.DestroyImmediate(col);
                orb.transform.SetParent(radio.transform, false);
                orb.transform.localPosition = new Vector3(0f, 1.85f, 0f);
                orb.transform.localScale = new Vector3(0.32f, 0.32f, 0.32f);
                beaconRend = orb.GetComponent<Renderer>();
            }

            if (beaconRend != null && beaconMat != null)
                beaconRend.sharedMaterial = beaconMat;

            Light beaconLight = radio.GetComponentInChildren<Light>();
            if (beaconLight == null)
            {
                var lightGo = new GameObject("ExfilRadioBeaconLight");
                lightGo.layer = 2;
                lightGo.transform.SetParent(radio.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 2.0f, 0f);
                beaconLight = lightGo.AddComponent<Light>();
                beaconLight.type = LightType.Point;
                beaconLight.range = 6.5f;
            }

            radio.ConfigureVisuals(beaconRend, beaconLight);

            var radioSo = new SerializedObject(radio);
            radioSo.FindProperty("_beaconRenderer").objectReferenceValue = beaconRend;
            radioSo.FindProperty("_beaconLight").objectReferenceValue = beaconLight;
            radioSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ValidateExfilScene(
            CoopPolygonThemeCatalog catalog,
            CoopExfilSiegeController siegeCtrl,
            CoopMatchSummaryUi summaryUi,
            CoopExfilRadio radio,
            Scene scene,
            ref int errorCount)
        {
            if (catalog.ExfilPadRingMaterial == null || catalog.ExfilBeaconMaterial == null)
            {
                Debug.LogError("[CoopZombies][S032] CoopPolygonThemeCatalog is missing ExfilPadRingMaterial or ExfilBeaconMaterial.");
                errorCount++;
            }

            if (radio == null)
            {
                Debug.LogError("[CoopZombies][S032] ExfilRadioBeacon / CoopExfilRadio is missing in scene.");
                errorCount++;
            }

            if (siegeCtrl == null)
            {
                Debug.LogError("[CoopZombies][S032] CoopExfilSiegeController is missing in scene.");
                errorCount++;
            }

            if (summaryUi == null)
            {
                Debug.LogError("[CoopZombies][S032] CoopMatchSummaryUi is missing in scene.");
                errorCount++;
            }

            int missingScripts = 0;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
                missingScripts += CountMissingScriptsRecursive(roots[i]);

            if (missingScripts > 0)
            {
                Debug.LogError($"[CoopZombies][S032] Detected {missingScripts} missing script component(s) in {scene.name}.");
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
            Color baseColor)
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
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_Cull", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(mat);
            return mat;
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
