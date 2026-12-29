using System;
using System.IO;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S016 Editor Authoring &amp; Validation Menu:
    /// Creates URP 17.5.0 Lit Noise Decoy materials (LP_NoiseDecoy, LP_NoiseDecoyBeacon),
    /// builds PF_Tactical_NoiseDecoy.prefab on Layer 2 with colliders stripped,
    /// binds NoiseDecoyPrefab into CoopPolygonThemeCatalog.asset, and validates S015/S016 assets &amp; arena spawn nodes.
    /// </summary>
    public static class CoopS016FairHordeAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/9. Build S016 Fair Horde & Noise Decoy Assets & Validate";
        private const string EquipmentPrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/Equipment";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string AudioCatalogPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";
        private const string NoiseDecoyPrefabPath = EquipmentPrefabsDir + "/PF_Tactical_NoiseDecoy.prefab";
        public const string NoiseDecoyBeepWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_NoiseDecoy_Beep.wav";

        private static readonly string[] RequiredHitboxNames =
        {
            "Hitbox_Head",
            "Hitbox_Torso",
            "Hitbox_LeftArm",
            "Hitbox_RightArm",
            "Hitbox_LeftLeg",
            "Hitbox_RightLeg"
        };

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS016FairHordeAssets()
        {
            int errorCount = 0;
            GameObject savedDecoyPrefab = BuildNoiseDecoyAssetsAndBindCatalog(ref errorCount);

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S016] Theme catalog not found at {ThemeCatalogPath}.");
                return;
            }

            ValidateNoiseDecoyPrefab(catalog.NoiseDecoyPrefab, ref errorCount);
            ValidateAudioCatalog(ref errorCount);
            ValidateArchetypePrefabs(catalog, ref errorCount);
            ValidateArenaSpawnPoints(ref errorCount);

            if (errorCount == 0)
            {
                Selection.activeObject = savedDecoyPrefab != null ? (Object)savedDecoyPrefab : catalog;
                EditorGUIUtility.PingObject(Selection.activeObject);
                Debug.Log("[CoopZombies][S016] Validated Fair Horde assets, PF_Tactical_NoiseDecoy prefab + cyan Light, LS_SFX_NoiseDecoy_Beep.wav + CoopAudioCatalog bindings, URP/Lit materials, and CZ_Arena_AshCreek scene cleanly.");
            }
            else
            {
                Debug.LogError($"[CoopZombies][S016] Validation finished with {errorCount} error(s).");
            }
        }

        public static GameObject BuildNoiseDecoyAssetsAndBindCatalog()
        {
            int ignoredErrors = 0;
            return BuildNoiseDecoyAssetsAndBindCatalog(ref ignoredErrors);
        }

        private static GameObject BuildNoiseDecoyAssetsAndBindCatalog(ref int errorCount)
        {
            EnsureFolder(EquipmentPrefabsDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/LastSignal/Config");
            EnsureFolder("Assets/LastSignal/Audio");
            EnsureFolder("Assets/LastSignal/Audio/CoopZombies");

            EnsureNoiseDecoyBeepWavImported();

            Shader urpLitShader = ResolveUrpLitShader();
            if (urpLitShader == null || urpLitShader.name != "Universal Render Pipeline/Lit")
            {
                Debug.LogError("[CoopZombies][S016] Failed to resolve 'Universal Render Pipeline/Lit' shader.");
                errorCount++;
            }

            Material bodyMat = CreateOrUpdateLitMaterial(
                "LP_NoiseDecoy",
                urpLitShader,
                new Color(0.18f, 0.21f, 0.24f, 1f),
                0.35f,
                emission: null,
                ref errorCount);

            Material beaconMat = CreateOrUpdateLitMaterial(
                "LP_NoiseDecoyBeacon",
                urpLitShader,
                new Color(0.95f, 0.62f, 0.14f, 1f),
                0.45f,
                emission: new Color(0.22f, 0.74f, 0.97f, 1f) * 1.6f,
                ref errorCount);

            GameObject savedDecoyPrefab = BuildOrUpdateNoiseDecoyPrefab(bodyMat, beaconMat);
            if (savedDecoyPrefab == null)
            {
                Debug.LogError($"[CoopZombies][S016] Failed to build {NoiseDecoyPrefabPath}.");
                errorCount++;
            }

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog != null)
            {
                catalog.NoiseDecoyPrefab = savedDecoyPrefab;
                EditorUtility.SetDirty(catalog);
            }
            else
            {
                Debug.LogError($"[CoopZombies][S016] Theme catalog not found at {ThemeCatalogPath}.");
                errorCount++;
            }

            CoopAudioCatalogAsset audioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogPath);
            if (audioCatalog == null)
            {
                CoopS011AudioAuthoringMenu.BuildPriorityAudioCatalog();
                audioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogPath);
            }
            else
            {
                CoopS011AudioAuthoringMenu.BindNoiseDecoyClips(audioCatalog);
                EditorUtility.SetDirty(audioCatalog);
            }

            if (audioCatalog == null)
            {
                Debug.LogError($"[CoopZombies][S016] Audio catalog not found at {AudioCatalogPath}.");
                errorCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return savedDecoyPrefab;
        }

        public static string EnsureNoiseDecoyBeepWavImported()
        {
            EnsureFolder("Assets/LastSignal/Audio");
            EnsureFolder("Assets/LastSignal/Audio/CoopZombies");

            byte[] expectedWav = GenerateNoiseDecoyBeepWavBytes();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.Combine(projectRoot, NoiseDecoyBeepWavPath);

            bool needsWrite = !File.Exists(fullPath);
            if (!needsWrite)
            {
                byte[] existing = File.ReadAllBytes(fullPath);
                needsWrite = !BytesEqual(existing, expectedWav);
            }

            if (needsWrite)
            {
                File.WriteAllBytes(fullPath, expectedWav);
                AssetDatabase.ImportAsset(NoiseDecoyBeepWavPath, ImportAssetOptions.ForceUpdate);
            }
            else if (AssetDatabase.LoadAssetAtPath<AudioClip>(NoiseDecoyBeepWavPath) == null)
            {
                AssetDatabase.ImportAsset(NoiseDecoyBeepWavPath, ImportAssetOptions.ForceUpdate);
            }

            return NoiseDecoyBeepWavPath;
        }

        private static byte[] GenerateNoiseDecoyBeepWavBytes()
        {
            const int sampleRate = 44100;
            const float durationSeconds = 0.11f;
            int sampleCount = Mathf.RoundToInt(sampleRate * durationSeconds);
            int attackSamples = Mathf.Max(1, Mathf.RoundToInt(0.008f * sampleRate));
            int decaySamples = Mathf.Max(1, Mathf.RoundToInt(0.045f * sampleRate));

            int dataBytes = sampleCount * sizeof(short);
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var bw = new BinaryWriter(ms))
            {
                // RIFF header
                bw.Write((byte)'R'); bw.Write((byte)'I'); bw.Write((byte)'F'); bw.Write((byte)'F');
                bw.Write(36 + dataBytes);
                bw.Write((byte)'W'); bw.Write((byte)'A'); bw.Write((byte)'V'); bw.Write((byte)'E');

                // fmt subchunk (16-bit PCM mono)
                bw.Write((byte)'f'); bw.Write((byte)'m'); bw.Write((byte)'t'); bw.Write((byte)' ');
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * sizeof(short));
                bw.Write((short)sizeof(short));
                bw.Write((short)16);

                // data subchunk
                bw.Write((byte)'d'); bw.Write((byte)'a'); bw.Write((byte)'t'); bw.Write((byte)'a');
                bw.Write(dataBytes);

                for (int i = 0; i < sampleCount; i++)
                {
                    float t = i / (float)sampleRate;
                    float env = 1f;
                    if (i < attackSamples)
                        env = 0.5f * (1f - Mathf.Cos(Mathf.PI * i / attackSamples));
                    else if (i >= sampleCount - decaySamples)
                        env = 0.5f * (1f - Mathf.Cos(Mathf.PI * (sampleCount - 1 - i) / decaySamples));

                    float tone = 0.68f * Mathf.Sin(2f * Mathf.PI * 1480f * t)
                               + 0.32f * Mathf.Sin(2f * Mathf.PI * 2960f * t);
                    float scaled = Mathf.Clamp(env * tone * 0.72f, -1f, 1f);
                    short pcm = (short)Mathf.RoundToInt(scaled * 32767f);
                    bw.Write(pcm);
                }

                bw.Flush();
                return ms.ToArray();
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (ReferenceEquals(a, b))
                return true;
            if (a == null || b == null || a.Length != b.Length)
                return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                    return false;
            }
            return true;
        }

        private static Shader ResolveUrpLitShader()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;
            return shader;
        }

        private static Material CreateOrUpdateLitMaterial(
            string matName,
            Shader urpLitShader,
            Color baseColor,
            float smoothness,
            Color? emission,
            ref int errorCount)
        {
            if (urpLitShader == null)
            {
                errorCount++;
                return null;
            }

            string path = $"{MaterialsDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(urpLitShader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != urpLitShader)
            {
                mat.shader = urpLitShader;
            }

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseColor);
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

        private static GameObject BuildOrUpdateNoiseDecoyPrefab(Material bodyMat, Material beaconMat)
        {
            var root = new GameObject("PF_Tactical_NoiseDecoy");
            root.layer = 2; // Ignore Raycast

            try
            {
                // Beacon sphere added first so GetComponentInChildren<Renderer>(true) finds the pulsing beacon cap.
                GameObject beacon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                beacon.name = "DecoyBeacon";
                beacon.layer = 2;
                StripCollider(beacon);
                beacon.transform.SetParent(root.transform, false);
                beacon.transform.localPosition = new Vector3(0f, 0.22f, 0f);
                beacon.transform.localScale = new Vector3(0.11f, 0.11f, 0.11f);
                Renderer beaconRend = beacon.GetComponent<Renderer>();
                if (beaconRend != null)
                {
                    beaconRend.shadowCastingMode = ShadowCastingMode.Off;
                    if (beaconMat != null)
                        beaconRend.sharedMaterial = beaconMat;
                }

                Light beaconLight = beacon.AddComponent<Light>();
                beaconLight.type = LightType.Point;
                beaconLight.shadows = LightShadows.None;
                beaconLight.range = 6.5f;
                beaconLight.intensity = 2.4f;
                beaconLight.color = new Color(0x22 / 255f, 0xD3 / 255f, 0xEE / 255f, 1f);

                GameObject canister = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                canister.name = "DecoyCanister";
                canister.layer = 2;
                StripCollider(canister);
                canister.transform.SetParent(root.transform, false);
                canister.transform.localPosition = new Vector3(0f, 0.10f, 0f);
                canister.transform.localScale = new Vector3(0.14f, 0.10f, 0.14f);
                Renderer canisterRend = canister.GetComponent<Renderer>();
                if (canisterRend != null)
                {
                    canisterRend.shadowCastingMode = ShadowCastingMode.On;
                    if (bodyMat != null)
                        canisterRend.sharedMaterial = bodyMat;
                }

                return PrefabUtility.SaveAsPrefabAsset(root, NoiseDecoyPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static void StripCollider(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);
        }

        private static void ValidateNoiseDecoyPrefab(GameObject prefab, ref int errorCount)
        {
            if (prefab == null)
            {
                Debug.LogError("[CoopZombies][S016] CoopPolygonThemeCatalog.NoiseDecoyPrefab is null.");
                errorCount++;
                return;
            }

            if (prefab.layer != 2)
            {
                Debug.LogError($"[CoopZombies][S016] {prefab.name} must be on Layer 2 (Ignore Raycast).");
                errorCount++;
            }

            Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
            if (colliders.Length > 0)
            {
                Debug.LogError($"[CoopZombies][S016] {prefab.name} must have 0 colliders so CoopNoiseDecoyThrowable renders cleanly.");
                errorCount++;
            }

            Transform beaconTransform = prefab.transform.Find("DecoyBeacon");
            Light beaconLight = beaconTransform != null ? beaconTransform.GetComponent<Light>() : null;
            if (beaconLight == null || beaconLight.type != LightType.Point || beaconLight.shadows != LightShadows.None)
            {
                Debug.LogError($"[CoopZombies][S016] {prefab.name}/DecoyBeacon must have a non-shadow-casting Point Light.");
                errorCount++;
            }

            ValidateUrpLitMaterials(prefab, "[CoopZombies][S016]", ref errorCount);
        }

        private static void ValidateAudioCatalog(ref int errorCount)
        {
            CoopAudioCatalogAsset audioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogPath);
            if (audioCatalog == null)
            {
                Debug.LogError($"[CoopZombies][S016] CoopAudioCatalog.asset not found at {AudioCatalogPath}.");
                errorCount++;
                return;
            }

            ValidateClipArray(audioCatalog.NoiseDecoyPinPullClips, nameof(audioCatalog.NoiseDecoyPinPullClips), ref errorCount);
            ValidateClipArray(audioCatalog.NoiseDecoyImpactClips, nameof(audioCatalog.NoiseDecoyImpactClips), ref errorCount);
            ValidateClipArray(audioCatalog.NoiseDecoyBeepClips, nameof(audioCatalog.NoiseDecoyBeepClips), ref errorCount);
            ValidateClipArray(audioCatalog.NoiseDecoyDetonationClips, nameof(audioCatalog.NoiseDecoyDetonationClips), ref errorCount);
        }

        private static void ValidateClipArray(AudioClip[] clips, string fieldName, ref int errorCount)
        {
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError($"[CoopZombies][S016] CoopAudioCatalog.{fieldName} is empty.");
                errorCount++;
                return;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null)
                {
                    Debug.LogError($"[CoopZombies][S016] CoopAudioCatalog.{fieldName}[{i}] is null.");
                    errorCount++;
                }
            }
        }

        private static void ValidateArchetypePrefabs(CoopPolygonThemeCatalog catalog, ref int errorCount)
        {
            ValidateArchetypePrefab(ZombieArchetype.Shambler, catalog.ShamblerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.Runner, catalog.RunnerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.Howler, catalog.HowlerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.ArmoredRiot, catalog.ArmoredRiotPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.Stalker, catalog.StalkerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.SignalHusk, catalog.SignalHuskPrefab, ref errorCount);
        }

        private static void ValidateArchetypePrefab(ZombieArchetype archetype, GameObject prefab, ref int errorCount)
        {
            if (prefab == null)
            {
                Debug.LogError($"[CoopZombies][S016] Missing PF_Zombie_{archetype} prefab in CoopPolygonThemeCatalog.");
                errorCount++;
                return;
            }

            if (prefab.GetComponent<CoopZombieAgent>() == null ||
                prefab.GetComponent<ZombieRuntimeAdapter>() == null ||
                prefab.GetComponent<ZombieDismemberment>() == null ||
                prefab.GetComponent<CoopDismembermentBridge>() == null ||
                prefab.GetComponent<CoopArchetypeBehaviors>() == null)
            {
                Debug.LogError($"[CoopZombies][S016] {prefab.name} is missing required S013-S015 zombie components.");
                errorCount++;
            }

            for (int i = 0; i < RequiredHitboxNames.Length; i++)
            {
                Transform child = prefab.transform.Find(RequiredHitboxNames[i]);
                if (child == null || child.GetComponent<CoopZombieHitbox>() == null || child.GetComponent<Collider>() == null)
                {
                    Debug.LogError($"[CoopZombies][S016] {prefab.name} missing valid hitbox {RequiredHitboxNames[i]}.");
                    errorCount++;
                }
            }

            switch (archetype)
            {
                case ZombieArchetype.Howler:
                    if (FindChildRecursive(prefab.transform, "HowlerThroatGlow") == null)
                    {
                        Debug.LogError($"[CoopZombies][S016] {prefab.name} missing HowlerThroatGlow.");
                        errorCount++;
                    }
                    break;

                case ZombieArchetype.ArmoredRiot:
                    if (FindChildRecursive(prefab.transform, "RiotHelmetProxy") == null ||
                        FindChildRecursive(prefab.transform, "RiotVestProxy") == null)
                    {
                        Debug.LogError($"[CoopZombies][S016] {prefab.name} missing RiotHelmetProxy or RiotVestProxy.");
                        errorCount++;
                    }
                    break;

                case ZombieArchetype.Stalker:
                    if (prefab.GetComponent<CoopAuditoryMemoryBridge>() == null ||
                        FindChildRecursive(prefab.transform, "StalkerEyeGlow_L") == null ||
                        FindChildRecursive(prefab.transform, "StalkerEyeGlow_R") == null)
                    {
                        Debug.LogError($"[CoopZombies][S016] {prefab.name} missing CoopAuditoryMemoryBridge or eye glow signifiers.");
                        errorCount++;
                    }
                    break;

                case ZombieArchetype.SignalHusk:
                    Transform nodule = prefab.transform.Find("Hitbox_BossNodule");
                    if (prefab.GetComponent<CoopSignalHuskBossController>() == null ||
                        nodule == null ||
                        nodule.GetComponent<CoopZombieHitbox>() == null)
                    {
                        Debug.LogError($"[CoopZombies][S016] {prefab.name} missing CoopSignalHuskBossController or Hitbox_BossNodule.");
                        errorCount++;
                    }
                    break;
            }

            ValidateUrpLitMaterials(prefab, "[CoopZombies][S016]", ref errorCount);
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null)
                return null;
            if (root.name == targetName)
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static void ValidateUrpLitMaterials(GameObject prefab, string logPrefix, ref int errorCount)
        {
            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            bool hasUrpLit = false;

            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null || mat.shader == null)
                    {
                        Debug.LogError($"{logPrefix} {prefab.name} has null material/shader on {renderers[i].name}.");
                        errorCount++;
                        continue;
                    }

                    if (mat.shader.name == "Standard")
                    {
                        Debug.LogError($"{logPrefix} {prefab.name} uses forbidden Standard shader on {renderers[i].name}.");
                        errorCount++;
                    }
                    else if (mat.shader.name == "Universal Render Pipeline/Lit")
                    {
                        hasUrpLit = true;
                    }
                }
            }

            if (!hasUrpLit)
            {
                Debug.LogError($"{logPrefix} {prefab.name} does not contain any Universal Render Pipeline/Lit material.");
                errorCount++;
            }
        }

        private static int CountValidSpawnPoints(Scene scene, out int totalFound, out int missingZoneCount)
        {
            totalFound = 0;
            missingZoneCount = 0;
            int spawnPointCount = 0;

            if (!scene.IsValid() || !scene.isLoaded)
                return 0;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CoopZombieSpawnPoint[] points = roots[i].GetComponentsInChildren<CoopZombieSpawnPoint>(true);
                for (int p = 0; p < points.Length; p++)
                {
                    if (points[p] == null)
                        continue;

                    totalFound++;
                    if (string.IsNullOrEmpty(points[p].ZoneId.Value))
                        missingZoneCount++;
                    else
                        spawnPointCount++;
                }
            }

            return spawnPointCount;
        }

        private static bool HasAnyDirtyLoadedScene()
        {
            int sceneCount = SceneManager.sceneCount;
            for (int i = 0; i < sceneCount; i++)
            {
                Scene loaded = SceneManager.GetSceneAt(i);
                if (loaded.IsValid() && loaded.isLoaded && loaded.isDirty)
                    return true;
            }
            return false;
        }

        private static void ValidateArenaSpawnPoints(ref int errorCount)
        {
            if (!File.Exists(ArenaScenePath))
            {
                Debug.LogError($"[CoopZombies][S016] Arena scene not found at {ArenaScenePath}.");
                errorCount++;
                return;
            }

            Scene existing = SceneManager.GetSceneByPath(ArenaScenePath);
            bool openedAdditive = false;
            Scene targetScene = existing;

            if (!existing.IsValid() || !existing.isLoaded)
            {
                targetScene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
                openedAdditive = true;
            }

            try
            {
                if (!targetScene.IsValid() || !targetScene.isLoaded)
                {
                    Debug.LogError($"[CoopZombies][S016] Unable to inspect arena scene {ArenaScenePath}.");
                    errorCount++;
                    return;
                }

                int spawnPointCount = CountValidSpawnPoints(targetScene, out int totalFound, out int missingZoneCount);
                InspectArenaSceneComponents(targetScene, out bool hasNoiseBridge, out bool hasOverclockBench, out bool hasBoundAudioCatalogs, out int standardShaderCount);
                bool anyDirty = false;

                if (spawnPointCount < 4 || !hasNoiseBridge || !hasOverclockBench || !hasBoundAudioCatalogs)
                {
                    anyDirty = HasAnyDirtyLoadedScene();
                    if (!anyDirty)
                    {
                        if (openedAdditive && targetScene.IsValid() && targetScene.isLoaded)
                        {
                            EditorSceneManager.CloseScene(targetScene, removeScene: true);
                            openedAdditive = false;
                        }

                        Debug.Log($"[CoopZombies][S016] {ArenaScenePath} needs rebuild (spawns={spawnPointCount}, noiseBridge={hasNoiseBridge}, bench={hasOverclockBench}, audioCatalogs={hasBoundAudioCatalogs}). Rebuilding arena via Menu 1...");
                        CoopZombiesArenaAuthoringMenu.BuildPlayableArena();

                        targetScene = SceneManager.GetSceneByPath(ArenaScenePath);
                        if (!targetScene.IsValid() || !targetScene.isLoaded)
                        {
                            targetScene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
                            openedAdditive = true;
                        }

                        spawnPointCount = CountValidSpawnPoints(targetScene, out totalFound, out missingZoneCount);
                        InspectArenaSceneComponents(targetScene, out hasNoiseBridge, out hasOverclockBench, out hasBoundAudioCatalogs, out standardShaderCount);
                    }
                }

                if (!hasBoundAudioCatalogs)
                {
                    Debug.LogError($"[CoopZombies][S016] {ArenaScenePath} has missing or unbound _catalog on CoopPriorityAudioDirector/CoopWeaponAudioPresenter/CoopFootstepAudioPresenter.");
                    errorCount++;
                }

                if (spawnPointCount < 4)
                {
                    Debug.LogError($"[CoopZombies][S016] {ArenaScenePath} must have >= 4 valid CoopZombieSpawnPoint entries, found={spawnPointCount} (total={totalFound}, missingZone={missingZoneCount}, anyDirty={anyDirty}). Run 'Last Signal/Coop Zombies/1. Build Playable Low-Poly Arena (Ash Creek)' to rebuild.");
                    errorCount++;
                }

                if (!hasNoiseBridge)
                {
                    Debug.LogError($"[CoopZombies][S016] {ArenaScenePath} is missing CoopGameplayNoiseBridge on CoopZombieMatchController.");
                    errorCount++;
                }

                if (!hasOverclockBench)
                {
                    Debug.LogError($"[CoopZombies][S016] {ArenaScenePath} is missing CoopOverclockBench.");
                    errorCount++;
                }

                if (standardShaderCount > 0)
                {
                    Debug.LogError($"[CoopZombies][S016] {ArenaScenePath} has {standardShaderCount} forbidden Standard shader material slot(s).");
                    errorCount++;
                }
            }
            finally
            {
                if (openedAdditive && targetScene.IsValid() && targetScene.isLoaded)
                    EditorSceneManager.CloseScene(targetScene, removeScene: true);
            }
        }

        private static void InspectArenaSceneComponents(
            Scene scene,
            out bool hasNoiseBridge,
            out bool hasOverclockBench,
            out bool hasBoundAudioCatalogs,
            out int standardShaderCount)
        {
            hasNoiseBridge = false;
            hasOverclockBench = false;
            hasBoundAudioCatalogs = false;
            standardShaderCount = 0;

            if (!scene.IsValid() || !scene.isLoaded)
                return;

            bool hasDirector = false;
            bool hasWeaponPresenter = false;
            bool hasFootstepPresenter = false;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null)
                    continue;

                CoopZombieMatchController[] controllers = root.GetComponentsInChildren<CoopZombieMatchController>(true);
                for (int c = 0; c < controllers.Length; c++)
                {
                    if (controllers[c] != null && controllers[c].GetComponent<CoopGameplayNoiseBridge>() != null)
                    {
                        hasNoiseBridge = true;
                        break;
                    }
                }

                if (!hasOverclockBench && root.GetComponentsInChildren<CoopOverclockBench>(true).Length > 0)
                    hasOverclockBench = true;

                CoopPriorityAudioDirector[] directors = root.GetComponentsInChildren<CoopPriorityAudioDirector>(true);
                for (int d = 0; d < directors.Length; d++)
                {
                    if (HasSerializedCatalog(directors[d]))
                        hasDirector = true;
                }

                CoopWeaponAudioPresenter[] weaponPresenters = root.GetComponentsInChildren<CoopWeaponAudioPresenter>(true);
                for (int w = 0; w < weaponPresenters.Length; w++)
                {
                    if (HasSerializedCatalog(weaponPresenters[w]))
                        hasWeaponPresenter = true;
                }

                CoopFootstepAudioPresenter[] footstepPresenters = root.GetComponentsInChildren<CoopFootstepAudioPresenter>(true);
                for (int f = 0; f < footstepPresenters.Length; f++)
                {
                    if (HasSerializedCatalog(footstepPresenters[f]))
                        hasFootstepPresenter = true;
                }

                Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Material[] mats = renderers[r].sharedMaterials;
                    for (int m = 0; m < mats.Length; m++)
                    {
                        Material mat = mats[m];
                        if (mat != null && mat.shader != null && mat.shader.name == "Standard")
                            standardShaderCount++;
                    }
                }
            }

            hasBoundAudioCatalogs = hasDirector && hasWeaponPresenter && hasFootstepPresenter;
        }

        private static bool HasSerializedCatalog(Component component)
        {
            if (component == null)
                return false;
            var so = new SerializedObject(component);
            SerializedProperty prop = so.FindProperty("_catalog");
            return prop != null && prop.objectReferenceValue != null;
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
