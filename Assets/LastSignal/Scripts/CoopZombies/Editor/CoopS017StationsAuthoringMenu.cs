using System;
using System.IO;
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
    /// S017 Editor Authoring &amp; Validation Menu:
    /// Generates 8 procedural 44.1 kHz 16-bit PCM mono WAVs under Assets/LastSignal/Audio/CoopZombies/,
    /// binds all 12 S017 CoopAudioCatalogAsset clip arrays, builds URP 17.5.0 Lit equipment prefabs
    /// (PF_Lethal_FragGrenade, PF_Lethal_Molotov, PF_Pickup_ArmorPlate) on Layer 2 with colliders stripped,
    /// binds them into CoopPolygonThemeCatalog.asset, and validates CZ_Arena_AshCreek.unity.
    /// </summary>
    public static class CoopS017StationsAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/10. Build S017 Arena Stations, Equipment Prefabs, Audio & Validate";
        private const string EquipmentPrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/Equipment";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string MeshesDir = "Assets/LastSignal/Art/LowPolyArena/Meshes";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string AudioCatalogPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";
        private const string CombatFeedbackRoot = "Assets/LastSignal/Audio/CombatFeedback/";
        private const string ZombieSfxRoot = "Assets/ThirdParty/Audio/ZombieHorrorPackageFree/WAV/";

        public const string FragGrenadePrefabPath = EquipmentPrefabsDir + "/PF_Lethal_FragGrenade.prefab";
        public const string MolotovPrefabPath = EquipmentPrefabsDir + "/PF_Lethal_Molotov.prefab";
        public const string ArmorPlatePrefabPath = EquipmentPrefabsDir + "/PF_Pickup_ArmorPlate.prefab";

        public const string PerkJingleWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_PerkJingle.wav";
        public const string OverclockSurgeWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_OverclockSurge.wav";
        public const string BandageCompleteWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_BandageComplete.wav";
        public const string ArmorBreakWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_ArmorBreak.wav";
        public const string AmmoModFireWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_AmmoModFire.wav";
        public const string AmmoModCryoWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_AmmoModCryo.wav";
        public const string AmmoModArcWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_AmmoModArc.wav";
        public const string MolotovShatterWavPath = "Assets/LastSignal/Audio/CoopZombies/LS_SFX_MolotovShatter.wav";

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS017StationsAssets()
        {
            int errorCount = 0;
            BuildEquipmentPrefabsAndBindCatalog(ref errorCount);

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S017] Theme catalog not found at {ThemeCatalogPath}.");
                return;
            }

            ValidateEquipmentPrefab(catalog.FragGrenadePrefab, nameof(catalog.FragGrenadePrefab), ref errorCount);
            ValidateEquipmentPrefab(catalog.MolotovPrefab, nameof(catalog.MolotovPrefab), ref errorCount);
            ValidateEquipmentPrefab(catalog.ArmorPlatePickupPrefab, nameof(catalog.ArmorPlatePickupPrefab), ref errorCount);
            ValidateAudioCatalog(ref errorCount);
            ValidateArenaScene(ref errorCount);

            if (errorCount == 0)
            {
                Selection.activeObject = catalog.FragGrenadePrefab != null ? (Object)catalog.FragGrenadePrefab : catalog;
                EditorGUIUtility.PingObject(Selection.activeObject);
                Debug.Log("[CoopZombies][S017] Validated S017 audio WAVs + CoopAudioCatalog bindings, URP/Lit equipment prefabs (FragGrenade, Molotov, ArmorPlate), CoopPolygonThemeCatalog, and CZ_Arena_AshCreek stations/components cleanly.");
            }
            else
            {
                Debug.LogError($"[CoopZombies][S017] Validation finished with {errorCount} error(s).");
            }
        }

        public static void BuildEquipmentPrefabsAndBindCatalog()
        {
            int ignored = 0;
            BuildEquipmentPrefabsAndBindCatalog(ref ignored);
        }

        private static void BuildEquipmentPrefabsAndBindCatalog(ref int errorCount)
        {
            EnsureFolder(EquipmentPrefabsDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(MeshesDir);
            EnsureFolder("Assets/LastSignal/Config");
            EnsureFolder("Assets/LastSignal/Audio");
            EnsureFolder("Assets/LastSignal/Audio/CoopZombies");

            EnsureS017AudioClipsImported();

            Shader urpLitShader = ResolveUrpLitShader();
            if (urpLitShader == null || urpLitShader.name != "Universal Render Pipeline/Lit")
            {
                Debug.LogError("[CoopZombies][S017] Failed to resolve 'Universal Render Pipeline/Lit' shader.");
                errorCount++;
            }

            Material fragMat = CreateOrUpdateLitMaterial(
                "LP_FragGrenade",
                urpLitShader,
                new Color(0.22f, 0.30f, 0.20f, 1f),
                0.28f,
                emission: null,
                ref errorCount);

            Material molotovMat = CreateOrUpdateLitMaterial(
                "LP_Molotov",
                urpLitShader,
                new Color(0.55f, 0.24f, 0.12f, 1f),
                0.62f,
                emission: new Color(0.95f, 0.42f, 0.10f, 1f) * 0.75f,
                ref errorCount);

            Material armorBodyMat = CreateOrUpdateLitMaterial(
                "LP_ArmorPlate_Body",
                urpLitShader,
                new Color(0.12f, 0.16f, 0.22f, 1f),
                0.38f,
                emission: null,
                ref errorCount);

            Material armorTrimMat = CreateOrUpdateLitMaterial(
                "LP_ArmorPlate",
                urpLitShader,
                new Color(0.16f, 0.58f, 0.86f, 1f),
                0.48f,
                emission: new Color(0.14f, 0.56f, 0.88f, 1f) * 0.45f,
                ref errorCount);

            Mesh armorPlateMesh = SaveOrUpdateMeshAsset(
                $"{MeshesDir}/M_Pickup_SapiArmorPlate.asset",
                CoopProductionMeshFactory.BuildSapiArmorPlatePickupMesh());

            GameObject fragPrefab = BuildFragGrenadePrefab(fragMat);
            GameObject molotovPrefab = BuildMolotovPrefab(molotovMat);
            GameObject armorPlatePrefab = BuildArmorPlatePrefab(armorPlateMesh, armorBodyMat, armorTrimMat);

            if (fragPrefab == null || molotovPrefab == null || armorPlatePrefab == null)
            {
                Debug.LogError("[CoopZombies][S017] Failed to save one or more S017 equipment prefabs.");
                errorCount++;
            }

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog != null)
            {
                catalog.FragGrenadePrefab = fragPrefab;
                catalog.MolotovPrefab = molotovPrefab;
                catalog.ArmorPlatePickupPrefab = armorPlatePrefab;
                EditorUtility.SetDirty(catalog);
            }
            else
            {
                Debug.LogError($"[CoopZombies][S017] Theme catalog not found at {ThemeCatalogPath}.");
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
                BindS017AudioClips(audioCatalog);
                EditorUtility.SetDirty(audioCatalog);
            }

            if (audioCatalog == null)
            {
                Debug.LogError($"[CoopZombies][S017] Audio catalog not found at {AudioCatalogPath}.");
                errorCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void EnsureS017AudioClipsImported()
        {
            EnsureFolder("Assets/LastSignal/Audio");
            EnsureFolder("Assets/LastSignal/Audio/CoopZombies");

            WriteWavIfChanged(PerkJingleWavPath, GeneratePerkJingleWavBytes());
            WriteWavIfChanged(OverclockSurgeWavPath, GenerateOverclockSurgeWavBytes());
            WriteWavIfChanged(BandageCompleteWavPath, GenerateBandageCompleteWavBytes());
            WriteWavIfChanged(ArmorBreakWavPath, GenerateArmorBreakWavBytes());
            WriteWavIfChanged(AmmoModFireWavPath, GenerateAmmoModFireWavBytes());
            WriteWavIfChanged(AmmoModCryoWavPath, GenerateAmmoModCryoWavBytes());
            WriteWavIfChanged(AmmoModArcWavPath, GenerateAmmoModArcWavBytes());
            WriteWavIfChanged(MolotovShatterWavPath, GenerateMolotovShatterWavBytes());
        }

        public static void BindS017AudioClips(CoopAudioCatalogAsset audioCatalog)
        {
            if (audioCatalog == null)
                return;

            EnsureS017AudioClipsImported();

            audioCatalog.PerkDrinkClips = LoadClips(PerkJingleWavPath);
            audioCatalog.OverclockUpgradeClips = LoadClips(OverclockSurgeWavPath);
            audioCatalog.AmmoModIncendiaryClips = LoadClips(AmmoModFireWavPath);
            audioCatalog.AmmoModCryoClips = LoadClips(AmmoModCryoWavPath);
            audioCatalog.AmmoModArcClips = LoadClips(AmmoModArcWavPath);
            audioCatalog.AmmoModArmorShredClips = LoadClips(
                CombatFeedbackRoot + "impactMetal_light_000.ogg",
                CombatFeedbackRoot + "impactMetal_light_001.ogg",
                ArmorBreakWavPath);
            audioCatalog.ArmorBreakClips = LoadClips(ArmorBreakWavPath);
            audioCatalog.ArmorPlatePickupClips = LoadClips(
                CombatFeedbackRoot + "impactMetal_light_002.ogg",
                CombatFeedbackRoot + "impactMetal_light_003.ogg",
                CombatFeedbackRoot + "impactMining_000.ogg");
            audioCatalog.BandageApplyClips = LoadClips(
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_001.wav",
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_002.wav",
                ZombieSfxRoot + "Foley/Foley_Movement_Clothes_A_003.wav");
            audioCatalog.BandageCompleteClips = LoadClips(BandageCompleteWavPath);
            audioCatalog.MolotovShatterClips = LoadClips(MolotovShatterWavPath);
            audioCatalog.ReviveCompleteClips = LoadClips(BandageCompleteWavPath, PerkJingleWavPath);
        }

        private static GameObject BuildFragGrenadePrefab(Material fragMat)
        {
            var root = new GameObject("PF_Lethal_FragGrenade");
            root.layer = 2;

            try
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                body.name = "FragBody";
                body.layer = 2;
                StripCollider(body);
                body.transform.SetParent(root.transform, false);
                body.transform.localPosition = Vector3.zero;
                body.transform.localScale = new Vector3(0.14f, 0.16f, 0.14f);
                ConfigureRenderer(body, fragMat);

                GameObject fuze = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                fuze.name = "FragFuzeCap";
                fuze.layer = 2;
                StripCollider(fuze);
                fuze.transform.SetParent(root.transform, false);
                fuze.transform.localPosition = new Vector3(0f, 0.095f, 0f);
                fuze.transform.localScale = new Vector3(0.05f, 0.03f, 0.05f);
                ConfigureRenderer(fuze, fragMat);

                return PrefabUtility.SaveAsPrefabAsset(root, FragGrenadePrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildMolotovPrefab(Material molotovMat)
        {
            var root = new GameObject("PF_Lethal_Molotov");
            root.layer = 2;

            try
            {
                GameObject bottle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                bottle.name = "MolotovBottle";
                bottle.layer = 2;
                StripCollider(bottle);
                bottle.transform.SetParent(root.transform, false);
                bottle.transform.localPosition = Vector3.zero;
                bottle.transform.localScale = new Vector3(0.10f, 0.12f, 0.10f);
                ConfigureRenderer(bottle, molotovMat);

                GameObject neck = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                neck.name = "MolotovNeck";
                neck.layer = 2;
                StripCollider(neck);
                neck.transform.SetParent(root.transform, false);
                neck.transform.localPosition = new Vector3(0f, 0.135f, 0f);
                neck.transform.localScale = new Vector3(0.045f, 0.055f, 0.045f);
                ConfigureRenderer(neck, molotovMat);

                GameObject wick = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                wick.name = "MolotovWickEmber";
                wick.layer = 2;
                StripCollider(wick);
                wick.transform.SetParent(root.transform, false);
                wick.transform.localPosition = new Vector3(0f, 0.195f, 0f);
                wick.transform.localScale = new Vector3(0.055f, 0.055f, 0.055f);
                ConfigureRenderer(wick, molotovMat);

                return PrefabUtility.SaveAsPrefabAsset(root, MolotovPrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildArmorPlatePrefab(Mesh armorMesh, Material armorBodyMat, Material armorTrimMat)
        {
            var root = new GameObject("PF_Pickup_ArmorPlate");
            root.layer = 2;

            try
            {
                var plate = new GameObject("ArmorPlateBody");
                plate.layer = 2;
                plate.transform.SetParent(root.transform, false);
                plate.transform.localPosition = Vector3.zero;
                plate.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                plate.transform.localScale = Vector3.one;

                MeshFilter mf = plate.AddComponent<MeshFilter>();
                mf.sharedMesh = armorMesh;

                MeshRenderer rend = plate.AddComponent<MeshRenderer>();
                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.sharedMaterials = new[] { armorBodyMat, armorTrimMat };

                return PrefabUtility.SaveAsPrefabAsset(root, ArmorPlatePrefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static Mesh SaveOrUpdateMeshAsset(string assetPath, Mesh sourceMesh)
        {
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

        private static void ConfigureRenderer(GameObject go, Material mat)
        {
            Renderer rend = go.GetComponent<Renderer>();
            if (rend == null)
                return;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            if (mat != null)
                rend.sharedMaterial = mat;
        }

        private static void StripCollider(GameObject go)
        {
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);
        }

        private static void ValidateEquipmentPrefab(GameObject prefab, string fieldName, ref int errorCount)
        {
            if (prefab == null)
            {
                Debug.LogError($"[CoopZombies][S017] CoopPolygonThemeCatalog.{fieldName} is null.");
                errorCount++;
                return;
            }

            if (prefab.layer != 2)
            {
                Debug.LogError($"[CoopZombies][S017] {prefab.name} root must be on Layer 2 (Ignore Raycast).");
                errorCount++;
            }

            Transform[] transforms = prefab.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].gameObject.layer != 2)
                {
                    Debug.LogError($"[CoopZombies][S017] {prefab.name}/{transforms[i].name} must be on Layer 2 (Ignore Raycast).");
                    errorCount++;
                }
            }

            Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
            if (colliders.Length > 0)
            {
                Debug.LogError($"[CoopZombies][S017] {prefab.name} must have 0 colliders, found {colliders.Length}.");
                errorCount++;
            }

            ValidateUrpLitMaterials(prefab, "[CoopZombies][S017]", ref errorCount);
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
                    else
                    {
                        Debug.LogError($"{logPrefix} {prefab.name} material {mat.name} must use 'Universal Render Pipeline/Lit', found '{mat.shader.name}'.");
                        errorCount++;
                    }
                }
            }

            if (!hasUrpLit)
            {
                Debug.LogError($"{logPrefix} {prefab.name} does not contain any Universal Render Pipeline/Lit material.");
                errorCount++;
            }
        }

        private static void ValidateAudioCatalog(ref int errorCount)
        {
            CoopAudioCatalogAsset audioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogPath);
            if (audioCatalog == null)
            {
                Debug.LogError($"[CoopZombies][S017] CoopAudioCatalog.asset not found at {AudioCatalogPath}.");
                errorCount++;
                return;
            }

            ValidateClipArray(audioCatalog.PerkDrinkClips, nameof(audioCatalog.PerkDrinkClips), ref errorCount);
            ValidateClipArray(audioCatalog.OverclockUpgradeClips, nameof(audioCatalog.OverclockUpgradeClips), ref errorCount);
            ValidateClipArray(audioCatalog.AmmoModIncendiaryClips, nameof(audioCatalog.AmmoModIncendiaryClips), ref errorCount);
            ValidateClipArray(audioCatalog.AmmoModCryoClips, nameof(audioCatalog.AmmoModCryoClips), ref errorCount);
            ValidateClipArray(audioCatalog.AmmoModArcClips, nameof(audioCatalog.AmmoModArcClips), ref errorCount);
            ValidateClipArray(audioCatalog.AmmoModArmorShredClips, nameof(audioCatalog.AmmoModArmorShredClips), ref errorCount);
            ValidateClipArray(audioCatalog.ArmorBreakClips, nameof(audioCatalog.ArmorBreakClips), ref errorCount);
            ValidateClipArray(audioCatalog.ArmorPlatePickupClips, nameof(audioCatalog.ArmorPlatePickupClips), ref errorCount);
            ValidateClipArray(audioCatalog.BandageApplyClips, nameof(audioCatalog.BandageApplyClips), ref errorCount);
            ValidateClipArray(audioCatalog.BandageCompleteClips, nameof(audioCatalog.BandageCompleteClips), ref errorCount);
            ValidateClipArray(audioCatalog.MolotovShatterClips, nameof(audioCatalog.MolotovShatterClips), ref errorCount);
            ValidateClipArray(audioCatalog.ReviveCompleteClips, nameof(audioCatalog.ReviveCompleteClips), ref errorCount);
        }

        private static void ValidateClipArray(AudioClip[] clips, string fieldName, ref int errorCount)
        {
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError($"[CoopZombies][S017] CoopAudioCatalog.{fieldName} is empty.");
                errorCount++;
                return;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null)
                {
                    Debug.LogError($"[CoopZombies][S017] CoopAudioCatalog.{fieldName}[{i}] is null.");
                    errorCount++;
                }
            }
        }

        private static void ValidateArenaScene(ref int errorCount)
        {
            if (!File.Exists(ArenaScenePath))
            {
                Debug.LogError($"[CoopZombies][S017] Arena scene not found at {ArenaScenePath}.");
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
                    Debug.LogError($"[CoopZombies][S017] Unable to open {ArenaScenePath}.");
                    errorCount++;
                    return;
                }

                InspectArenaScene(
                    targetScene,
                    out int perkCount,
                    out int perkLightCount,
                    out int genCount,
                    out int benchCount,
                    out int benchLightCount,
                    out int barricadeCount,
                    out bool hasHealth,
                    out bool hasAmmoMod,
                    out bool hasSensor,
                    out bool hasOverlay,
                    out int standardShaderCount);

                bool needsRebuild = perkCount != 6 || perkLightCount != 6 || genCount < 1 || benchCount < 1 ||
                                    benchLightCount < 1 || barricadeCount != 8 || !hasHealth || !hasAmmoMod ||
                                    !hasSensor || !hasOverlay;

                if (needsRebuild && !HasAnyDirtyLoadedScene())
                {
                    if (openedAdditive && targetScene.IsValid() && targetScene.isLoaded)
                    {
                        EditorSceneManager.CloseScene(targetScene, removeScene: true);
                        openedAdditive = false;
                    }

                    Debug.Log($"[CoopZombies][S017] {ArenaScenePath} missing S017 bindings (perks={perkCount}, perkLights={perkLightCount}, benchLights={benchLightCount}, health={hasHealth}, ammoMod={hasAmmoMod}, sensor={hasSensor}, overlay={hasOverlay}). Rebuilding arena...");
                    CoopZombiesArenaAuthoringMenu.BuildPlayableArena();

                    targetScene = SceneManager.GetSceneByPath(ArenaScenePath);
                    if (!targetScene.IsValid() || !targetScene.isLoaded)
                    {
                        targetScene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
                        openedAdditive = true;
                    }

                    InspectArenaScene(
                        targetScene,
                        out perkCount,
                        out perkLightCount,
                        out genCount,
                        out benchCount,
                        out benchLightCount,
                        out barricadeCount,
                        out hasHealth,
                        out hasAmmoMod,
                        out hasSensor,
                        out hasOverlay,
                        out standardShaderCount);
                }

                if (perkCount != 6)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} must have 6 CoopPerkMachine components, found {perkCount}.");
                    errorCount++;
                }
                if (perkLightCount != 6)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} must have Point Light children on all 6 CoopPerkMachines, found {perkLightCount}.");
                    errorCount++;
                }
                if (genCount < 1)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} is missing CoopPowerGenerator.");
                    errorCount++;
                }
                if (benchCount < 1)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} is missing CoopOverclockBench.");
                    errorCount++;
                }
                if (benchLightCount < 1)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} is missing Point Light child on CoopOverclockBench.");
                    errorCount++;
                }
                if (barricadeCount != 8)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} must have 8 CoopBarricadeWindow components, found {barricadeCount}.");
                    errorCount++;
                }
                if (!hasHealth)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} is missing CoopPlayerHealthController on CoopPlayer.");
                    errorCount++;
                }
                if (!hasAmmoMod)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} is missing CoopAmmoModProcessor on CoopPlayer.");
                    errorCount++;
                }
                if (!hasSensor)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} is missing CoopInteractionSensor on CoopPlayer.");
                    errorCount++;
                }
                if (!hasOverlay)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} is missing CoopOverclockUiOverlay on CoopPlayer.");
                    errorCount++;
                }
                if (standardShaderCount > 0)
                {
                    Debug.LogError($"[CoopZombies][S017] {ArenaScenePath} has {standardShaderCount} forbidden Standard shader material slot(s).");
                    errorCount++;
                }
            }
            finally
            {
                if (openedAdditive && targetScene.IsValid() && targetScene.isLoaded)
                    EditorSceneManager.CloseScene(targetScene, removeScene: true);
            }
        }

        private static void InspectArenaScene(
            Scene scene,
            out int perkCount,
            out int perkLightCount,
            out int genCount,
            out int benchCount,
            out int benchLightCount,
            out int barricadeCount,
            out bool hasHealth,
            out bool hasAmmoMod,
            out bool hasSensor,
            out bool hasOverlay,
            out int standardShaderCount)
        {
            perkCount = 0;
            perkLightCount = 0;
            genCount = 0;
            benchCount = 0;
            benchLightCount = 0;
            barricadeCount = 0;
            hasHealth = false;
            hasAmmoMod = false;
            hasSensor = false;
            hasOverlay = false;
            standardShaderCount = 0;

            if (!scene.IsValid() || !scene.isLoaded)
                return;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null)
                    continue;

                CoopPerkMachine[] perks = root.GetComponentsInChildren<CoopPerkMachine>(true);
                perkCount += perks.Length;
                for (int p = 0; p < perks.Length; p++)
                {
                    Light l = perks[p].GetComponentInChildren<Light>(true);
                    if (l != null && l.type == LightType.Point)
                        perkLightCount++;
                }

                genCount += root.GetComponentsInChildren<CoopPowerGenerator>(true).Length;

                CoopOverclockBench[] benches = root.GetComponentsInChildren<CoopOverclockBench>(true);
                benchCount += benches.Length;
                for (int b = 0; b < benches.Length; b++)
                {
                    Light l = benches[b].GetComponentInChildren<Light>(true);
                    if (l != null && l.type == LightType.Point)
                        benchLightCount++;
                }

                barricadeCount += root.GetComponentsInChildren<CoopBarricadeWindow>(true).Length;

                if (root.GetComponentsInChildren<CoopPlayerHealthController>(true).Length > 0) hasHealth = true;
                if (root.GetComponentsInChildren<CoopAmmoModProcessor>(true).Length > 0) hasAmmoMod = true;
                if (root.GetComponentsInChildren<CoopInteractionSensor>(true).Length > 0) hasSensor = true;
                if (root.GetComponentsInChildren<CoopOverclockUiOverlay>(true).Length > 0) hasOverlay = true;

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

        private static void WriteWavIfChanged(string assetPath, byte[] expectedWav)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string fullPath = Path.Combine(projectRoot, assetPath);

            bool needsWrite = !File.Exists(fullPath);
            if (!needsWrite)
            {
                byte[] existing = File.ReadAllBytes(fullPath);
                needsWrite = !BytesEqual(existing, expectedWav);
            }

            if (needsWrite)
            {
                File.WriteAllBytes(fullPath, expectedWav);
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            }
            else if (AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath) == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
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

        private static byte[] EncodeMono16PcmWav(int sampleRate, float[] samples)
        {
            int sampleCount = samples.Length;
            int dataBytes = sampleCount * sizeof(short);
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write((byte)'R'); bw.Write((byte)'I'); bw.Write((byte)'F'); bw.Write((byte)'F');
                bw.Write(36 + dataBytes);
                bw.Write((byte)'W'); bw.Write((byte)'A'); bw.Write((byte)'V'); bw.Write((byte)'E');

                bw.Write((byte)'f'); bw.Write((byte)'m'); bw.Write((byte)'t'); bw.Write((byte)' ');
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * sizeof(short));
                bw.Write((short)sizeof(short));
                bw.Write((short)16);

                bw.Write((byte)'d'); bw.Write((byte)'a'); bw.Write((byte)'t'); bw.Write((byte)'a');
                bw.Write(dataBytes);

                for (int i = 0; i < sampleCount; i++)
                {
                    float clamped = Mathf.Clamp(samples[i], -1f, 1f);
                    bw.Write((short)Mathf.RoundToInt(clamped * 32767f));
                }

                bw.Flush();
                return ms.ToArray();
            }
        }

        private static float PseudoNoise(ref uint seed)
        {
            seed = unchecked(seed * 1664525u + 1013904223u);
            return ((seed >> 8) & 0xFFFFu) / 32767.5f - 1.0f;
        }

        private static float NoteEnvelope(float localT, float noteDuration, float attack = 0.008f)
        {
            if (localT < 0f || localT >= noteDuration)
                return 0f;
            float env = 1f;
            if (localT < attack)
                env *= 0.5f * (1f - Mathf.Cos(Mathf.PI * (localT / attack)));
            float decayT = localT / noteDuration;
            env *= Mathf.Exp(-3.2f * decayT);
            return env;
        }

        private static byte[] GeneratePerkJingleWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.56f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float[] notes = { 523.25f, 659.25f, 783.99f }; // C5 - E5 - G5 cold-synth arpeggio
            const float step = 0.14f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float sum = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float localT = t - n * step;
                    if (localT < 0f) continue;
                    float env = NoteEnvelope(localT, duration - n * step, 0.006f);
                    float f = notes[n];
                    float osc = 0.65f * Mathf.Sin(2f * Mathf.PI * f * localT)
                              + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 2f * localT)
                              + 0.10f * Mathf.Sin(2f * Mathf.PI * f * 3f * localT);
                    sum += env * osc * 0.42f;
                }
                samples[i] = sum;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateOverclockSurgeWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.68f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float phase1 = 0f, phase2 = 0f, phase3 = 0f;

            for (int i = 0; i < count; i++)
            {
                float u = i / (float)count;
                float fBase = Mathf.Lerp(220f, 440f, u * u);
                phase1 += 2f * Mathf.PI * fBase / sampleRate;
                phase2 += 2f * Mathf.PI * (fBase * 1.4983f) / sampleRate;
                phase3 += 2f * Mathf.PI * (fBase * 2.0f) / sampleRate;

                float attack = u < 0.06f ? (u / 0.06f) : 1f;
                float release = u > 0.65f ? Mathf.Pow(1f - (u - 0.65f) / 0.35f, 1.5f) : 1f;
                float sig = 0.45f * Mathf.Sin(phase1) + 0.35f * Mathf.Sin(phase2) + 0.20f * Mathf.Sin(phase3);
                samples[i] = attack * release * sig * 0.72f;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateBandageCompleteWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.38f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0xB41D46Eu;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float rawNoise = PseudoNoise(ref seed);
                lp = Mathf.Lerp(lp, rawNoise, 0.35f);
                float hpZip = rawNoise - lp;
                float zipEnv = t < 0.12f ? Mathf.Sin(Mathf.PI * (t / 0.12f)) : 0f;

                float chime = 0f;
                if (t >= 0.09f)
                {
                    float ct = t - 0.09f;
                    float env1 = NoteEnvelope(ct, 0.29f, 0.004f);
                    chime += env1 * (0.65f * Mathf.Sin(2f * Mathf.PI * 1174.66f * ct) + 0.35f * Mathf.Sin(2f * Mathf.PI * 1760f * ct));
                }
                samples[i] = zipEnv * hpZip * 0.30f + chime * 0.55f;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateArmorBreakWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.32f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0x4A70B4E4u;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;
                float noiseEnv = Mathf.Exp(-24f * t);
                float metallicEnv = Mathf.Exp(-14f * t);
                float noise = PseudoNoise(ref seed) * noiseEnv * 0.55f;
                float metallic = (0.50f * Mathf.Sin(2f * Mathf.PI * 920f * t)
                                + 0.32f * Mathf.Sin(2f * Mathf.PI * 1435f * t)
                                + 0.24f * Mathf.Sin(2f * Mathf.PI * 2180f * t)) * metallicEnv * 0.65f;
                float tailFade = u > 0.85f ? (1f - (u - 0.85f) / 0.15f) : 1f;
                samples[i] = (noise + metallic) * tailFade;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateAmmoModFireWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.35f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0xF1AE017u;
            float lp = 0f;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;
                float n = PseudoNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.14f);
                float freq = Mathf.Lerp(260f, 110f, u);
                phase += 2f * Mathf.PI * freq / sampleRate;
                float env = (u < 0.05f ? u / 0.05f : 1f) * Mathf.Exp(-7.5f * t);
                float crackle = (n > 0.82f ? 0.35f : 0f) * Mathf.Exp(-5f * t);
                samples[i] = env * (0.55f * lp + 0.45f * Mathf.Sin(phase)) + crackle;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateAmmoModCryoWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.36f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0xC470017u;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float env = NoteEnvelope(t, duration, 0.004f);
                float n = PseudoNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.45f);
                float frostNoise = (n - lp) * Mathf.Exp(-12f * t) * 0.28f;
                float crystal = (0.45f * Mathf.Sin(2f * Mathf.PI * 1760f * t)
                               + 0.35f * Mathf.Sin(2f * Mathf.PI * 2637f * t)
                               + 0.25f * Mathf.Sin(2f * Mathf.PI * 3520f * t)) * env * 0.60f;
                samples[i] = crystal + frostNoise;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateAmmoModArcWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.34f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0xA4C017u;
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;
                float freq = Mathf.Lerp(2200f, 380f, Mathf.Sqrt(u));
                float mod = Mathf.Sin(2f * Mathf.PI * 95f * t) * 260f;
                phase += 2f * Mathf.PI * (freq + mod) / sampleRate;
                float env = (u < 0.03f ? u / 0.03f : 1f) * Mathf.Exp(-8.5f * t);
                float spark = PseudoNoise(ref seed) * Mathf.Exp(-16f * t) * 0.30f;
                samples[i] = env * Mathf.Sin(phase) * 0.65f + spark;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateMolotovShatterWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.48f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0x3010707u;
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float n = PseudoNoise(ref seed);
                lp = Mathf.Lerp(lp, n, 0.16f);

                // Crisp glass fracture pings
                float glass = (0.40f * Mathf.Sin(2f * Mathf.PI * 3120f * t)
                             + 0.35f * Mathf.Sin(2f * Mathf.PI * 4480f * t)
                             + 0.25f * Mathf.Sin(2f * Mathf.PI * 5620f * t)) * Mathf.Exp(-26f * t) * 0.65f;
                float shardNoise = (n - lp) * Mathf.Exp(-18f * t) * 0.45f;

                // Ignition flame whoosh
                float whooshEnv = (t < 0.08f ? t / 0.08f : 1f) * Mathf.Exp(-4.5f * Mathf.Max(0f, t - 0.05f));
                float whoosh = lp * whooshEnv * 0.55f;

                samples[i] = glass + shardNoise + whoosh;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static AudioClip[] LoadClips(params string[] paths)
        {
            var list = new System.Collections.Generic.List<AudioClip>(paths.Length);
            for (int i = 0; i < paths.Length; i++)
            {
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
                if (clip != null)
                    list.Add(clip);
            }
            return list.ToArray();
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
