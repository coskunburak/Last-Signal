using System;
using System.Collections.Generic;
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
    /// S018 Editor Authoring &amp; Validation Menu:
    /// Generates 9 procedural 44.1 kHz 16-bit PCM mono WAVs under Assets/LastSignal/Audio/CoopZombies/,
    /// binds all 9 S018 CoopAudioCatalogAsset clip arrays, builds 5 URP 17.5.0 Lit Power-Up orb prefabs
    /// under Assets/LastSignal/Prefabs/CoopZombies/PowerUps/ on Layer 2 with zero colliders,
    /// binds them into CoopPolygonThemeCatalog.asset, and validates CZ_Arena_AshCreek.unity
    /// (CoopPowerUpManager, CoopSupplyBox with 4 anchors, CoopArenaTrapInteractable).
    /// </summary>
    public static class CoopS018SupplyBoxAndPowerUpsAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/11. Build S018 Supply Box, Power-Ups, Audio & Validate";
        private const string PowerUpsPrefabsDir = "Assets/LastSignal/Prefabs/CoopZombies/PowerUps";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string MeshesDir = "Assets/LastSignal/Art/LowPolyArena/Meshes";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string AudioCatalogPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        private const string ArenaScenePath = "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity";
        private const string AudioOutputDir = "Assets/LastSignal/Audio/CoopZombies";

        public const string MaxAmmoPrefabPath = PowerUpsPrefabsDir + "/PF_PowerUp_MaxAmmo.prefab";
        public const string DoubleSignalPrefabPath = PowerUpsPrefabsDir + "/PF_PowerUp_DoubleSignal.prefab";
        public const string InstaDismemberPrefabPath = PowerUpsPrefabsDir + "/PF_PowerUp_InstaDismember.prefab";
        public const string CarpenterPrefabPath = PowerUpsPrefabsDir + "/PF_PowerUp_Carpenter.prefab";
        public const string PowerSurgePrefabPath = PowerUpsPrefabsDir + "/PF_PowerUp_PowerSurge.prefab";

        public const string SupplyBoxRollWavPath = AudioOutputDir + "/LS_SFX_SupplyBox_Roll.wav";
        public const string SupplyBoxClaimWavPath = AudioOutputDir + "/LS_SFX_SupplyBox_Claim.wav";
        public const string SupplyBoxRelocateWavPath = AudioOutputDir + "/LS_SFX_SupplyBox_Relocate.wav";
        public const string PowerUpMaxAmmoWavPath = AudioOutputDir + "/LS_SFX_PowerUp_MaxAmmo.wav";
        public const string PowerUpDoubleSignalWavPath = AudioOutputDir + "/LS_SFX_PowerUp_DoubleSignal.wav";
        public const string PowerUpInstaDismemberWavPath = AudioOutputDir + "/LS_SFX_PowerUp_InstaDismember.wav";
        public const string PowerUpCarpenterWavPath = AudioOutputDir + "/LS_SFX_PowerUp_Carpenter.wav";
        public const string PowerUpPowerSurgeWavPath = AudioOutputDir + "/LS_SFX_PowerUp_PowerSurge.wav";
        public const string ElectricTrapHumWavPath = AudioOutputDir + "/LS_SFX_ElectricTrap_Hum.wav";

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS018Assets()
        {
            int errorCount = 0;
            BuildPowerUpPrefabsAndBindCatalog(ref errorCount);

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S018] Theme catalog not found at {ThemeCatalogPath}.");
                return;
            }

            ValidatePowerUpPrefab(catalog.PowerUpMaxAmmoPrefab, nameof(catalog.PowerUpMaxAmmoPrefab), ref errorCount);
            ValidatePowerUpPrefab(catalog.PowerUpDoubleSignalPrefab, nameof(catalog.PowerUpDoubleSignalPrefab), ref errorCount);
            ValidatePowerUpPrefab(catalog.PowerUpInstaDismemberPrefab, nameof(catalog.PowerUpInstaDismemberPrefab), ref errorCount);
            ValidatePowerUpPrefab(catalog.PowerUpCarpenterPrefab, nameof(catalog.PowerUpCarpenterPrefab), ref errorCount);
            ValidatePowerUpPrefab(catalog.PowerUpPowerSurgePrefab, nameof(catalog.PowerUpPowerSurgePrefab), ref errorCount);

            ValidateAudioCatalog(ref errorCount);
            ValidateArenaScene(ref errorCount);

            if (errorCount == 0)
            {
                Selection.activeObject = catalog.PowerUpMaxAmmoPrefab != null ? (Object)catalog.PowerUpMaxAmmoPrefab : catalog;
                EditorGUIUtility.PingObject(Selection.activeObject);
                Debug.Log("[CoopZombies][S018] Validated 9 S018 WAVs + CoopAudioCatalog bindings, 5 URP/Lit Power-Up orb prefabs + CoopPolygonThemeCatalog, and CZ_Arena_AshCreek (CoopPowerUpManager, CoopSupplyBox w/ 4 anchors, CoopArenaTrapInteractable) cleanly.");
            }
            else
            {
                Debug.LogError($"[CoopZombies][S018] Validation finished with {errorCount} error(s).");
            }
        }

        public static void BuildPowerUpPrefabsAndBindCatalog()
        {
            int ignored = 0;
            BuildPowerUpPrefabsAndBindCatalog(ref ignored);
        }

        private static void BuildPowerUpPrefabsAndBindCatalog(ref int errorCount)
        {
            EnsureFolder("Assets/LastSignal/Prefabs");
            EnsureFolder("Assets/LastSignal/Prefabs/CoopZombies");
            EnsureFolder(PowerUpsPrefabsDir);
            EnsureFolder(MaterialsDir);
            EnsureFolder(MeshesDir);
            EnsureFolder("Assets/LastSignal/Config");
            EnsureFolder("Assets/LastSignal/Audio");
            EnsureFolder(AudioOutputDir);

            EnsureS018AudioClipsImported();

            Shader urpLitShader = ResolveUrpLitShader();
            if (urpLitShader == null || urpLitShader.name != "Universal Render Pipeline/Lit")
            {
                Debug.LogError("[CoopZombies][S018] Failed to resolve 'Universal Render Pipeline/Lit' shader.");
                errorCount++;
            }

            Color maxAmmoColor = new Color(0.20f, 0.68f, 1.00f, 1f);       // Electric Blue
            Color doubleSignalColor = new Color(0.98f, 0.76f, 0.16f, 1f);  // Gold Amber
            Color instaDismemberColor = new Color(0.94f, 0.18f, 0.22f, 1f);// Crimson Red
            Color carpenterColor = new Color(0.18f, 0.84f, 0.44f, 1f);     // Emerald Green
            Color powerSurgeColor = new Color(0.58f, 0.36f, 0.98f, 1f);    // Violet Cyan

            Material maxAmmoMat = CreateOrUpdateLitMaterial("LP_PowerUp_MaxAmmo", urpLitShader, maxAmmoColor, 0.70f, maxAmmoColor * 1.55f, ref errorCount);
            Material doubleSignalMat = CreateOrUpdateLitMaterial("LP_PowerUp_DoubleSignal", urpLitShader, doubleSignalColor, 0.70f, doubleSignalColor * 1.55f, ref errorCount);
            Material instaDismemberMat = CreateOrUpdateLitMaterial("LP_PowerUp_InstaDismember", urpLitShader, instaDismemberColor, 0.70f, instaDismemberColor * 1.55f, ref errorCount);
            Material carpenterMat = CreateOrUpdateLitMaterial("LP_PowerUp_Carpenter", urpLitShader, carpenterColor, 0.70f, carpenterColor * 1.55f, ref errorCount);
            Material powerSurgeMat = CreateOrUpdateLitMaterial("LP_PowerUp_PowerSurge", urpLitShader, powerSurgeColor, 0.70f, new Color(0.36f, 0.86f, 1.00f, 1f) * 1.55f, ref errorCount);

            Material maxAmmoBeamMat = CreateOrUpdateTransparentLitMaterial("LP_PowerUp_MaxAmmo_Beam", urpLitShader, maxAmmoColor, ref errorCount);
            Material doubleSignalBeamMat = CreateOrUpdateTransparentLitMaterial("LP_PowerUp_DoubleSignal_Beam", urpLitShader, doubleSignalColor, ref errorCount);
            Material instaDismemberBeamMat = CreateOrUpdateTransparentLitMaterial("LP_PowerUp_InstaDismember_Beam", urpLitShader, instaDismemberColor, ref errorCount);
            Material carpenterBeamMat = CreateOrUpdateTransparentLitMaterial("LP_PowerUp_Carpenter_Beam", urpLitShader, carpenterColor, ref errorCount);
            Material powerSurgeBeamMat = CreateOrUpdateTransparentLitMaterial("LP_PowerUp_PowerSurge_Beam", urpLitShader, new Color(0.36f, 0.86f, 1.00f, 1f), ref errorCount);

            Mesh coreMesh = SaveOrUpdateMeshAsset($"{MeshesDir}/M_PowerUp_Core.asset", CoopProductionMeshFactory.BuildPowerUpCoreMesh());
            Mesh ringMesh = SaveOrUpdateMeshAsset($"{MeshesDir}/M_PowerUp_Ring.asset", CoopProductionMeshFactory.BuildPowerUpRingMesh());
            Mesh beamMesh = SaveOrUpdateMeshAsset($"{MeshesDir}/M_PowerUp_Beam.asset", CoopProductionMeshFactory.BuildPowerUpBeamMesh());

            GameObject maxAmmoPrefab = BuildPowerUpOrbPrefab("PF_PowerUp_MaxAmmo", MaxAmmoPrefabPath, coreMesh, ringMesh, beamMesh, maxAmmoMat, maxAmmoBeamMat, maxAmmoColor);
            GameObject doubleSignalPrefab = BuildPowerUpOrbPrefab("PF_PowerUp_DoubleSignal", DoubleSignalPrefabPath, coreMesh, ringMesh, beamMesh, doubleSignalMat, doubleSignalBeamMat, doubleSignalColor);
            GameObject instaDismemberPrefab = BuildPowerUpOrbPrefab("PF_PowerUp_InstaDismember", InstaDismemberPrefabPath, coreMesh, ringMesh, beamMesh, instaDismemberMat, instaDismemberBeamMat, instaDismemberColor);
            GameObject carpenterPrefab = BuildPowerUpOrbPrefab("PF_PowerUp_Carpenter", CarpenterPrefabPath, coreMesh, ringMesh, beamMesh, carpenterMat, carpenterBeamMat, carpenterColor);
            GameObject powerSurgePrefab = BuildPowerUpOrbPrefab("PF_PowerUp_PowerSurge", PowerSurgePrefabPath, coreMesh, ringMesh, beamMesh, powerSurgeMat, powerSurgeBeamMat, powerSurgeColor);

            if (maxAmmoPrefab == null || doubleSignalPrefab == null || instaDismemberPrefab == null ||
                carpenterPrefab == null || powerSurgePrefab == null)
            {
                Debug.LogError("[CoopZombies][S018] Failed to save one or more S018 Power-Up prefabs.");
                errorCount++;
            }

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog != null)
            {
                catalog.PowerUpMaxAmmoPrefab = maxAmmoPrefab;
                catalog.PowerUpDoubleSignalPrefab = doubleSignalPrefab;
                catalog.PowerUpInstaDismemberPrefab = instaDismemberPrefab;
                catalog.PowerUpCarpenterPrefab = carpenterPrefab;
                catalog.PowerUpPowerSurgePrefab = powerSurgePrefab;
                EditorUtility.SetDirty(catalog);
            }
            else
            {
                Debug.LogError($"[CoopZombies][S018] Theme catalog not found at {ThemeCatalogPath}.");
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
                BindS018AudioClips(audioCatalog);
                EditorUtility.SetDirty(audioCatalog);
            }

            if (audioCatalog == null)
            {
                Debug.LogError($"[CoopZombies][S018] Audio catalog not found at {AudioCatalogPath}.");
                errorCount++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        public static void EnsureS018AudioClipsImported()
        {
            EnsureFolder("Assets/LastSignal/Audio");
            EnsureFolder(AudioOutputDir);

            WriteWavIfChanged(SupplyBoxRollWavPath, GenerateSupplyBoxRollWavBytes());
            WriteWavIfChanged(SupplyBoxClaimWavPath, GenerateSupplyBoxClaimWavBytes());
            WriteWavIfChanged(SupplyBoxRelocateWavPath, GenerateSupplyBoxRelocateWavBytes());
            WriteWavIfChanged(PowerUpMaxAmmoWavPath, GeneratePowerUpMaxAmmoWavBytes());
            WriteWavIfChanged(PowerUpDoubleSignalWavPath, GeneratePowerUpDoubleSignalWavBytes());
            WriteWavIfChanged(PowerUpInstaDismemberWavPath, GeneratePowerUpInstaDismemberWavBytes());
            WriteWavIfChanged(PowerUpCarpenterWavPath, GeneratePowerUpCarpenterWavBytes());
            WriteWavIfChanged(PowerUpPowerSurgeWavPath, GeneratePowerUpPowerSurgeWavBytes());
            WriteWavIfChanged(ElectricTrapHumWavPath, GenerateElectricTrapHumWavBytes());
        }

        public static void BindS018AudioClips(CoopAudioCatalogAsset audioCatalog)
        {
            if (audioCatalog == null)
                return;

            EnsureS018AudioClipsImported();

            audioCatalog.SupplyBoxRollClips = LoadClips(SupplyBoxRollWavPath);
            audioCatalog.SupplyBoxClaimClips = LoadClips(SupplyBoxClaimWavPath);
            audioCatalog.SupplyBoxRelocateClips = LoadClips(SupplyBoxRelocateWavPath);
            audioCatalog.PowerUpMaxAmmoClips = LoadClips(PowerUpMaxAmmoWavPath);
            audioCatalog.PowerUpDoubleSignalClips = LoadClips(PowerUpDoubleSignalWavPath);
            audioCatalog.PowerUpInstaDismemberClips = LoadClips(PowerUpInstaDismemberWavPath);
            audioCatalog.PowerUpCarpenterClips = LoadClips(PowerUpCarpenterWavPath);
            audioCatalog.PowerUpPowerSurgeClips = LoadClips(PowerUpPowerSurgeWavPath);
            audioCatalog.ElectricTrapClips = LoadClips(ElectricTrapHumWavPath);
        }

        private static GameObject BuildPowerUpOrbPrefab(
            string prefabName,
            string prefabPath,
            Mesh coreMesh,
            Mesh ringMesh,
            Mesh beamMesh,
            Material orbMat,
            Material beamMat,
            Color lightColor)
        {
            var root = new GameObject(prefabName);
            root.layer = 2;

            try
            {
                // Sculpted faceted octahedral energy core
                var core = new GameObject("OrbCore");
                core.layer = 2;
                core.transform.SetParent(root.transform, false);
                core.transform.localPosition = Vector3.zero;
                core.transform.localScale = Vector3.one;
                core.AddComponent<MeshFilter>().sharedMesh = coreMesh;
                ConfigureRenderer(core, orbMat);

                // Sculpted octagonal orbital containment ring
                var diamond = new GameObject("OrbDiamond");
                diamond.layer = 2;
                diamond.transform.SetParent(root.transform, false);
                diamond.transform.localPosition = Vector3.zero;
                diamond.transform.localRotation = Quaternion.Euler(22f, 0f, 18f);
                diamond.transform.localScale = Vector3.one;
                diamond.AddComponent<MeshFilter>().sharedMesh = ringMesh;
                ConfigureRenderer(diamond, orbMat);

                // 1.8m sleek translucent vertical light beam (scale.y=0.90 * height 2.0m = 1.8m)
                var pillar = new GameObject("LightPillar");
                pillar.layer = 2;
                pillar.transform.SetParent(root.transform, false);
                pillar.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                pillar.transform.localScale = new Vector3(0.075f, 0.90f, 0.075f);
                pillar.AddComponent<MeshFilter>().sharedMesh = beamMesh;
                ConfigureRenderer(pillar, beamMat != null ? beamMat : orbMat);

                var lightGo = new GameObject("OrbPointLight");
                lightGo.layer = 2;
                lightGo.transform.SetParent(root.transform, false);
                lightGo.transform.localPosition = Vector3.zero;
                Light pointLight = lightGo.AddComponent<Light>();
                pointLight.type = LightType.Point;
                pointLight.color = lightColor;
                pointLight.range = 4.5f;
                pointLight.intensity = 2.0f;
                pointLight.shadows = LightShadows.None;

                return PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        private static Material CreateOrUpdateTransparentLitMaterial(
            string matName,
            Shader urpLitShader,
            Color color,
            ref int errorCount)
        {
            Material mat = CreateOrUpdateLitMaterial(
                matName,
                urpLitShader,
                new Color(color.r, color.g, color.b, 0.22f),
                0.20f,
                color * 0.65f,
                ref errorCount);
            if (mat == null)
                return null;

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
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
            Renderer rend = go.GetComponent<Renderer>() ?? go.AddComponent<MeshRenderer>();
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

        private static void ValidatePowerUpPrefab(GameObject prefab, string fieldName, ref int errorCount)
        {
            if (prefab == null)
            {
                Debug.LogError($"[CoopZombies][S018] CoopPolygonThemeCatalog.{fieldName} is null.");
                errorCount++;
                return;
            }

            if (prefab.layer != 2)
            {
                Debug.LogError($"[CoopZombies][S018] {prefab.name} root must be on Layer 2 (Ignore Raycast).");
                errorCount++;
            }

            Transform[] transforms = prefab.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                if (transforms[i].gameObject.layer != 2)
                {
                    Debug.LogError($"[CoopZombies][S018] {prefab.name}/{transforms[i].name} must be on Layer 2 (Ignore Raycast).");
                    errorCount++;
                }
            }

            Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
            if (colliders.Length > 0)
            {
                Debug.LogError($"[CoopZombies][S018] {prefab.name} must have 0 colliders, found {colliders.Length}.");
                errorCount++;
            }

            Transform core = prefab.transform.Find("OrbCore");
            Transform pillar = prefab.transform.Find("LightPillar");
            if (core == null)
            {
                Debug.LogError($"[CoopZombies][S018] {prefab.name} is missing OrbCore child.");
                errorCount++;
            }
            if (pillar == null)
            {
                Debug.LogError($"[CoopZombies][S018] {prefab.name} is missing LightPillar child.");
                errorCount++;
            }
            else if (Mathf.Abs(pillar.localScale.y * 2f - 1.8f) > 0.05f)
            {
                Debug.LogError($"[CoopZombies][S018] {prefab.name}/LightPillar must be 1.8m tall (scale.y=0.90), found height {pillar.localScale.y * 2f:F2}m.");
                errorCount++;
            }

            ValidateUrpLitMaterials(prefab, ref errorCount);
        }

        private static void ValidateUrpLitMaterials(GameObject prefab, ref int errorCount)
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
                        Debug.LogError($"[CoopZombies][S018] {prefab.name} has null material/shader on {renderers[i].name}.");
                        errorCount++;
                        continue;
                    }

                    if (mat.shader.name == "Standard")
                    {
                        Debug.LogError($"[CoopZombies][S018] {prefab.name} uses forbidden Standard shader on {renderers[i].name}.");
                        errorCount++;
                    }
                    else if (mat.shader.name == "Universal Render Pipeline/Lit")
                    {
                        hasUrpLit = true;
                    }
                    else
                    {
                        Debug.LogError($"[CoopZombies][S018] {prefab.name} material {mat.name} must use 'Universal Render Pipeline/Lit', found '{mat.shader.name}'.");
                        errorCount++;
                    }
                }
            }

            if (!hasUrpLit)
            {
                Debug.LogError($"[CoopZombies][S018] {prefab.name} does not contain any Universal Render Pipeline/Lit material.");
                errorCount++;
            }
        }

        private static void ValidateAudioCatalog(ref int errorCount)
        {
            CoopAudioCatalogAsset audioCatalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogPath);
            if (audioCatalog == null)
            {
                Debug.LogError($"[CoopZombies][S018] CoopAudioCatalog.asset not found at {AudioCatalogPath}.");
                errorCount++;
                return;
            }

            ValidateClipArray(audioCatalog.SupplyBoxRollClips, nameof(audioCatalog.SupplyBoxRollClips), ref errorCount);
            ValidateClipArray(audioCatalog.SupplyBoxClaimClips, nameof(audioCatalog.SupplyBoxClaimClips), ref errorCount);
            ValidateClipArray(audioCatalog.SupplyBoxRelocateClips, nameof(audioCatalog.SupplyBoxRelocateClips), ref errorCount);
            ValidateClipArray(audioCatalog.PowerUpMaxAmmoClips, nameof(audioCatalog.PowerUpMaxAmmoClips), ref errorCount);
            ValidateClipArray(audioCatalog.PowerUpDoubleSignalClips, nameof(audioCatalog.PowerUpDoubleSignalClips), ref errorCount);
            ValidateClipArray(audioCatalog.PowerUpInstaDismemberClips, nameof(audioCatalog.PowerUpInstaDismemberClips), ref errorCount);
            ValidateClipArray(audioCatalog.PowerUpCarpenterClips, nameof(audioCatalog.PowerUpCarpenterClips), ref errorCount);
            ValidateClipArray(audioCatalog.PowerUpPowerSurgeClips, nameof(audioCatalog.PowerUpPowerSurgeClips), ref errorCount);
            ValidateClipArray(audioCatalog.ElectricTrapClips, nameof(audioCatalog.ElectricTrapClips), ref errorCount);
        }

        private static void ValidateClipArray(AudioClip[] clips, string fieldName, ref int errorCount)
        {
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError($"[CoopZombies][S018] CoopAudioCatalog.{fieldName} is empty.");
                errorCount++;
                return;
            }

            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] == null)
                {
                    Debug.LogError($"[CoopZombies][S018] CoopAudioCatalog.{fieldName}[{i}] is null.");
                    errorCount++;
                }
            }
        }

        private static void ValidateArenaScene(ref int errorCount)
        {
            if (!File.Exists(ArenaScenePath))
            {
                Debug.LogError($"[CoopZombies][S018] Arena scene not found at {ArenaScenePath}.");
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
                    Debug.LogError($"[CoopZombies][S018] Unable to open {ArenaScenePath}.");
                    errorCount++;
                    return;
                }

                InspectArenaScene(
                    targetScene,
                    out int powerUpMgrCount,
                    out int supplyBoxCount,
                    out int boxAnchorCount,
                    out int trapCount,
                    out int missingScriptCount,
                    out int standardShaderCount);

                bool needsRebuild = powerUpMgrCount < 1 || supplyBoxCount < 1 || boxAnchorCount != 4 || trapCount < 1;
                if (needsRebuild && !HasAnyDirtyLoadedScene())
                {
                    if (openedAdditive && targetScene.IsValid() && targetScene.isLoaded)
                    {
                        EditorSceneManager.CloseScene(targetScene, removeScene: true);
                        openedAdditive = false;
                    }

                    Debug.Log($"[CoopZombies][S018] {ArenaScenePath} missing S018 bindings (powerUpMgr={powerUpMgrCount}, supplyBox={supplyBoxCount}, anchors={boxAnchorCount}, traps={trapCount}). Rebuilding arena...");
                    CoopZombiesArenaAuthoringMenu.BuildPlayableArena();

                    targetScene = SceneManager.GetSceneByPath(ArenaScenePath);
                    if (!targetScene.IsValid() || !targetScene.isLoaded)
                    {
                        targetScene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Additive);
                        openedAdditive = true;
                    }

                    InspectArenaScene(
                        targetScene,
                        out powerUpMgrCount,
                        out supplyBoxCount,
                        out boxAnchorCount,
                        out trapCount,
                        out missingScriptCount,
                        out standardShaderCount);
                }

                if (powerUpMgrCount < 1)
                {
                    Debug.LogError($"[CoopZombies][S018] {ArenaScenePath} is missing CoopPowerUpManager.");
                    errorCount++;
                }
                if (supplyBoxCount < 1)
                {
                    Debug.LogError($"[CoopZombies][S018] {ArenaScenePath} is missing CoopSupplyBox.");
                    errorCount++;
                }
                if (boxAnchorCount != 4)
                {
                    Debug.LogError($"[CoopZombies][S018] {ArenaScenePath} must have 4 CoopSupplyBoxAnchor components, found {boxAnchorCount}.");
                    errorCount++;
                }
                if (trapCount < 1)
                {
                    Debug.LogError($"[CoopZombies][S018] {ArenaScenePath} is missing CoopArenaTrapInteractable.");
                    errorCount++;
                }
                if (missingScriptCount > 0)
                {
                    Debug.LogError($"[CoopZombies][S018] {ArenaScenePath} has {missingScriptCount} missing script behaviour(s).");
                    errorCount++;
                }
                if (standardShaderCount > 0)
                {
                    Debug.LogError($"[CoopZombies][S018] {ArenaScenePath} has {standardShaderCount} forbidden Standard shader material slot(s).");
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
            out int powerUpMgrCount,
            out int supplyBoxCount,
            out int boxAnchorCount,
            out int trapCount,
            out int missingScriptCount,
            out int standardShaderCount)
        {
            powerUpMgrCount = 0;
            supplyBoxCount = 0;
            boxAnchorCount = 0;
            trapCount = 0;
            missingScriptCount = 0;
            standardShaderCount = 0;

            if (!scene.IsValid() || !scene.isLoaded)
                return;

            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                GameObject root = roots[i];
                if (root == null)
                    continue;

                powerUpMgrCount += root.GetComponentsInChildren<CoopPowerUpManager>(true).Length;

                CoopSupplyBox[] boxes = root.GetComponentsInChildren<CoopSupplyBox>(true);
                supplyBoxCount += boxes.Length;
                for (int b = 0; b < boxes.Length; b++)
                {
                    if (boxes[b] != null && boxes[b].Anchors != null)
                        boxAnchorCount = Math.Max(boxAnchorCount, boxes[b].Anchors.Length);
                }
                int sceneAnchors = root.GetComponentsInChildren<CoopSupplyBoxAnchor>(true).Length;
                if (boxAnchorCount == 0 && sceneAnchors > 0)
                    boxAnchorCount = sceneAnchors;

                trapCount += root.GetComponentsInChildren<CoopArenaTrapInteractable>(true).Length;

                MonoBehaviour[] behaviours = root.GetComponentsInChildren<MonoBehaviour>(true);
                for (int m = 0; m < behaviours.Length; m++)
                {
                    if (behaviours[m] == null)
                        missingScriptCount++;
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

        private static float NoteEnvelope(float localT, float noteDuration, float attack = 0.006f)
        {
            if (localT < 0f || localT >= noteDuration)
                return 0f;
            float env = 1f;
            if (localT < attack)
                env *= 0.5f * (1f - Mathf.Cos(Mathf.PI * (localT / attack)));
            float decayT = localT / noteDuration;
            env *= Mathf.Exp(-3.4f * decayT);
            return env;
        }

        private static byte[] GenerateSupplyBoxRollWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.72f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float[] notes = { 329.63f, 392.00f, 440.00f, 523.25f, 587.33f, 659.25f };
            uint seed = 0xB0705018u;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float sum = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float localT = t - n * 0.105f;
                    if (localT < 0f) continue;
                    float env = NoteEnvelope(localT, 0.22f, 0.004f);
                    float f = notes[n];
                    sum += env * (0.7f * Mathf.Sin(2f * Mathf.PI * f * localT) + 0.3f * Mathf.Sin(2f * Mathf.PI * f * 2f * localT)) * 0.36f;
                }
                float click = t < 0.045f ? PseudoNoise(ref seed) * Mathf.Exp(-45f * t) * 0.35f : 0f;
                samples[i] = sum + click;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateSupplyBoxClaimWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.42f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0xC1A13018u;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float latch = PseudoNoise(ref seed) * Mathf.Exp(-36f * t) * 0.35f;
                float chime1 = NoteEnvelope(t, duration, 0.004f) * Mathf.Sin(2f * Mathf.PI * 587.33f * t) * 0.45f;
                float chime2 = t >= 0.07f ? NoteEnvelope(t - 0.07f, duration - 0.07f, 0.004f) * Mathf.Sin(2f * Mathf.PI * 880.00f * (t - 0.07f)) * 0.48f : 0f;
                samples[i] = latch + chime1 + chime2;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateSupplyBoxRelocateWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.78f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float phase1 = 0f;
            float phase2 = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;
                float f = Mathf.Lerp(620f, 165f, u * u);
                phase1 += 2f * Mathf.PI * f / sampleRate;
                phase2 += 2f * Mathf.PI * (f * 1.414f) / sampleRate;
                float env = (u < 0.05f ? u / 0.05f : 1f) * (u > 0.7f ? (1f - (u - 0.7f) / 0.3f) : 1f);
                samples[i] = env * (0.58f * Mathf.Sin(phase1) + 0.32f * Mathf.Sin(phase2)) * 0.72f;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GeneratePowerUpMaxAmmoWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.54f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float[] notes = { 440.00f, 554.37f, 659.25f, 880.00f };

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float sum = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float localT = t - n * 0.08f;
                    if (localT < 0f) continue;
                    float env = NoteEnvelope(localT, duration - n * 0.08f, 0.004f);
                    sum += env * (0.72f * Mathf.Sin(2f * Mathf.PI * notes[n] * localT) + 0.28f * Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * localT)) * 0.38f;
                }
                samples[i] = sum;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GeneratePowerUpDoubleSignalWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.56f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float[] notes = { 523.25f, 783.99f, 1046.50f };

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float sum = 0f;
                for (int n = 0; n < notes.Length; n++)
                {
                    float localT = t - n * 0.11f;
                    if (localT < 0f) continue;
                    float env = NoteEnvelope(localT, duration - n * 0.11f, 0.005f);
                    sum += env * (0.65f * Mathf.Sin(2f * Mathf.PI * notes[n] * localT) + 0.35f * Mathf.Sin(2f * Mathf.PI * notes[n] * 1.5f * localT)) * 0.42f;
                }
                samples[i] = sum;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GeneratePowerUpInstaDismemberWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.58f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float phase = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;
                float f = Mathf.Lerp(145f, 92f, u);
                phase += 2f * Mathf.PI * f / sampleRate;
                float sub = Mathf.Sin(phase) * Mathf.Exp(-3.8f * t) * 0.60f;
                float edge = Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 220f * t)) * Mathf.Exp(-9f * t) * 0.25f;
                float tail = u > 0.85f ? (1f - (u - 0.85f) / 0.15f) : 1f;
                samples[i] = (sub + edge) * tail;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GeneratePowerUpCarpenterWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.52f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0xCA49E17Eu;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float sum = 0f;
                for (int hit = 0; hit < 3; hit++)
                {
                    float localT = t - hit * 0.12f;
                    if (localT < 0f) continue;
                    float thud = Mathf.Exp(-26f * localT) * (0.55f * Mathf.Sin(2f * Mathf.PI * (240f + hit * 55f) * localT) + 0.45f * PseudoNoise(ref seed));
                    sum += thud * 0.52f;
                }
                if (t >= 0.28f)
                {
                    float ct = t - 0.28f;
                    sum += NoteEnvelope(ct, duration - 0.28f, 0.004f) * Mathf.Sin(2f * Mathf.PI * 659.25f * ct) * 0.45f;
                }
                samples[i] = sum;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GeneratePowerUpPowerSurgeWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.60f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            float phase = 0f;
            uint seed = 0x50185018u;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;
                float f = Mathf.Lerp(320f, 1320f, u * u) + Mathf.Sin(2f * Mathf.PI * 42f * t) * 85f;
                phase += 2f * Mathf.PI * f / sampleRate;
                float env = (u < 0.04f ? u / 0.04f : 1f) * Mathf.Exp(-3.2f * t);
                float arc = PseudoNoise(ref seed) * Mathf.Exp(-11f * t) * 0.22f;
                samples[i] = env * Mathf.Sin(phase) * 0.62f + arc;
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static byte[] GenerateElectricTrapHumWavBytes()
        {
            const int sampleRate = 44100;
            const float duration = 0.65f;
            int count = Mathf.RoundToInt(sampleRate * duration);
            var samples = new float[count];
            uint seed = 0xE1EC018u;

            for (int i = 0; i < count; i++)
            {
                float t = i / (float)sampleRate;
                float u = t / duration;
                float env = (u < 0.05f ? u / 0.05f : 1f) * (u > 0.85f ? (1f - (u - 0.85f) / 0.15f) : 1f);
                float buzz = 0.45f * Mathf.Sin(2f * Mathf.PI * 120f * t)
                           + 0.28f * Mathf.Sin(2f * Mathf.PI * 240f * t)
                           + 0.18f * Mathf.Sin(2f * Mathf.PI * 360f * t);
                float crackle = PseudoNoise(ref seed) * (0.14f + 0.12f * Mathf.Sin(2f * Mathf.PI * 28f * t));
                samples[i] = env * (buzz * 0.60f + crackle);
            }
            return EncodeMono16PcmWav(sampleRate, samples);
        }

        private static AudioClip[] LoadClips(params string[] paths)
        {
            var list = new List<AudioClip>(paths.Length);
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
