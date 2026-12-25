using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S008 Editor ViewModel authoring pipeline:
    /// Generates normalized Layer 29 wrapper prefabs for all 7 BalanceCatalog MRPoly weapons
    /// plus procedural URP Lit VM_Crowbar_Proxy.prefab (wpn_crowbar_melee), strips colliders,
    /// calibrates sockets, and registers all 8 entries into CoopPolygonThemeCatalog.asset.
    /// </summary>
    public static class CoopS008ViewModelAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/2. Build S008 MRPoly ViewModels & Register Catalog";
        private const string ViewModelsDir = "Assets/LastSignal/Prefabs/CoopZombies/ViewModels";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string CrowbarMeshAssetPath = "Assets/LastSignal/Art/Weapons/CrowbarLowPoly/Crowbar.obj";
        private const string CrowbarAlbedoAssetPath = "Assets/LastSignal/Art/Weapons/CrowbarLowPoly/Crowbar_Albedo.png";
        private const string CrowbarMaterialAssetPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_CrowbarLowPoly.mat";
        private const string MrPolyRoot = "Assets/ThirdParty/Weapons/MRPoly/Low Poly Weapons Set/Prefabs/";
        private const string MrPolyModelsRoot = "Assets/ThirdParty/Weapons/MRPoly/Low Poly Weapons Set/Models/";
        private const string MrPolyMaterialsRoot = "Assets/ThirdParty/Weapons/MRPoly/Low Poly Weapons Set/Materials/";

        private readonly struct WeaponViewModelSpec
        {
            public readonly string WeaponId;
            public readonly string SourcePrefabPath;
            public readonly string SourceFbxPath;
            public readonly string[] VariantMaterialFiles;
            public readonly float TargetLength;
            public readonly float ZScaleMultiplier;
            public readonly Vector3 HipPositionOffset;
            public readonly float AdsSightDistance;
            public readonly float AdsZoomMultiplier;
            public readonly float MuzzleHeightRatio;
            public readonly float SightHeightRatio;
            public readonly float SightZRatio;

            public WeaponViewModelSpec(
                string weaponId,
                string sourceRelativePath,
                string sourceFbxFile,
                string[] variantMaterialFiles,
                float targetLength,
                float zScaleMultiplier,
                Vector3 hipPositionOffset,
                float adsSightDistance,
                float adsZoomMultiplier,
                float muzzleHeightRatio,
                float sightHeightRatio,
                float sightZRatio)
            {
                WeaponId = weaponId;
                SourcePrefabPath = MrPolyRoot + sourceRelativePath;
                SourceFbxPath = MrPolyModelsRoot + sourceFbxFile;
                VariantMaterialFiles = variantMaterialFiles;
                TargetLength = targetLength;
                ZScaleMultiplier = zScaleMultiplier;
                HipPositionOffset = hipPositionOffset;
                AdsSightDistance = adsSightDistance;
                AdsZoomMultiplier = adsZoomMultiplier;
                MuzzleHeightRatio = muzzleHeightRatio;
                SightHeightRatio = sightHeightRatio;
                SightZRatio = sightZRatio;
            }
        }

        private static readonly WeaponViewModelSpec[] FirearmSpecs =
        {
            new WeaponViewModelSpec(
                "wpn_m9_9mm",
                "Tactical Pistol/Tactical Pistol (Black).prefab",
                "Tactical Pistol.fbx",
                new[] { "Color_Black_Metal_01_Mat.mat", "Color_Black_Metal_02_Mat.mat", "Color_Black_01_Mat.mat" },
                0.26f, 1.00f, new Vector3(0.19f, -0.17f, 0.40f), 0.24f, 0.86f,
                0.840f, 0.985f, 0.24f),
            new WeaponViewModelSpec(
                "wpn_357_revolver",
                "Tactical Pistol/Tactical Pistol (Gold).prefab",
                "Tactical Pistol.fbx",
                new[] { "Color_Gold_Metal_01_Mat.mat", "Color_Gold_Metal_02_Mat.mat", "Color_Black_01_Mat.mat" },
                0.29f, 1.00f, new Vector3(0.19f, -0.17f, 0.40f), 0.24f, 0.84f,
                0.840f, 0.985f, 0.24f),
            new WeaponViewModelSpec(
                "wpn_compact_45",
                "Assault Rifle/Assault Rifle (Black-White).prefab",
                "Assault Rifle.fbx",
                new[] { "Color_Black_Metal_01_Mat.mat", "Color_White_Metal_01_Mat.mat", "Color_Gray_Metal_01_Mat.mat", "Color_Black_01_Mat.mat" },
                0.66f, 0.78f, new Vector3(0.21f, -0.18f, 0.42f), 0.24f, 0.80f,
                0.664f, 0.893f, 0.28f),
            new WeaponViewModelSpec(
                "wpn_m870_pump",
                "Pump Shotgun/Pump Shotgun (Black).prefab",
                "Pump Shotgun.fbx",
                new[] { "Color_Black_Metal_01_Mat.mat", "Color_Black_Metal_02_Mat.mat", "Color_Gray_Metal_01_Mat.mat" },
                0.74f, 1.00f, new Vector3(0.21f, -0.19f, 0.44f), 0.25f, 0.82f,
                0.755f, 0.945f, 0.34f),
            new WeaponViewModelSpec(
                "wpn_ar556_carbine",
                "Assault Rifle/Assault Rifle (Black-Orange).prefab",
                "Assault Rifle.fbx",
                new[] { "Color_Black_Metal_01_Mat.mat", "Color_Orange_Metal_01_Mat.mat", "Color_Black_Metal_02_Mat.mat", "Color_Black_01_Mat.mat" },
                0.68f, 1.00f, new Vector3(0.21f, -0.18f, 0.43f), 0.24f, 0.74f,
                0.664f, 0.893f, 0.28f),
            new WeaponViewModelSpec(
                "wpn_mk14_scout",
                "Assault Rifle/Assault Rifle (Brown-Gold).prefab",
                "Assault Rifle.fbx",
                new[] { "Color_Brown_Metal_01_Mat.mat", "Color_Gold_Metal_01_Mat.mat", "Color_Brown_Metal_02_Mat.mat", "Color_Black_01_Mat.mat" },
                0.68f, 1.12f, new Vector3(0.21f, -0.18f, 0.44f), 0.24f, 0.66f,
                0.664f, 0.893f, 0.28f),
            new WeaponViewModelSpec(
                "wpn_arc_disruptor",
                "Assault Rifle/Assault Rifle (Blue).prefab",
                "Assault Rifle.fbx",
                new[] { "Color_Blue_Metal_01_Mat.mat", "Color_Blue_Metal_02_Mat.mat", "Color_Gray_Metal_01_Mat.mat", "Glass_01_Mat.mat" },
                0.70f, 1.00f, new Vector3(0.21f, -0.18f, 0.43f), 0.24f, 0.74f,
                0.664f, 0.893f, 0.28f),
        };

        [MenuItem(MenuPath)]
        public static void BuildAndRegisterAllViewModels()
        {
            EnsureFolder(ViewModelsDir);
            EnsureFolder("Assets/LastSignal/Config");
            EnsureFolder(MaterialsDir);

            var entries = new List<PolygonWeaponViewEntry>(FirearmSpecs.Length + 1);

            for (int i = 0; i < FirearmSpecs.Length; i++)
            {
                GameObject prefabAsset = BuildNormalizedFirearmViewModel(FirearmSpecs[i]);
                entries.Add(new PolygonWeaponViewEntry
                {
                    WeaponId = FirearmSpecs[i].WeaponId,
                    Prefab = prefabAsset
                });
            }

            GameObject crowbarAsset = BuildCrowbarProxyViewModel();
            entries.Add(new PolygonWeaponViewEntry
            {
                WeaponId = "wpn_crowbar_melee",
                Prefab = crowbarAsset
            });

            CoopPolygonThemeCatalog catalog = GetOrCreateThemeCatalog();
            catalog.WeaponViewModels = entries.ToArray();
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[CoopZombies][S008] Built and registered {entries.Count} Layer {CoopWeaponViewModelRig.ViewModelLayer} ViewModel prefabs into {ThemeCatalogPath}.");
        }

        private static GameObject BuildNormalizedFirearmViewModel(WeaponViewModelSpec spec)
        {
            GameObject sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>(spec.SourcePrefabPath);
            bool usedFbxFallback = false;
            if (sourceAsset == null)
            {
                sourceAsset = AssetDatabase.LoadAssetAtPath<GameObject>(spec.SourceFbxPath);
                usedFbxFallback = sourceAsset != null;
            }
            if (sourceAsset == null)
                throw new InvalidOperationException($"[S008] Missing MRPoly source prefab and FBX: {spec.SourcePrefabPath} / {spec.SourceFbxPath}");

            var root = new GameObject($"VM_{spec.WeaponId}");
            try
            {
                var modelPivot = new GameObject("ModelPivot");
                modelPivot.transform.SetParent(root.transform, false);

                GameObject instance = UnityEngine.Object.Instantiate(sourceAsset, modelPivot.transform, false);
                instance.name = "MRPolyMesh";
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;

                if (usedFbxFallback || HasMissingOrErrorMaterials(instance))
                    ApplyVariantMaterials(instance, spec.VariantMaterialFiles);

                StripAllCollidersImmediate(root);

                Bounds localBounds = ComputeLocalMeshBounds(root.transform);
                if (localBounds.size.x > localBounds.size.z * 1.25f)
                {
                    modelPivot.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    localBounds = ComputeLocalMeshBounds(root.transform);
                }

                float lengthZ = Mathf.Max(0.05f, localBounds.size.z);
                float uniformScale = spec.TargetLength / lengthZ;
                modelPivot.transform.localScale = new Vector3(
                    uniformScale,
                    uniformScale,
                    uniformScale * spec.ZScaleMultiplier);

                localBounds = ComputeLocalMeshBounds(root.transform);
                modelPivot.transform.localPosition = new Vector3(
                    -localBounds.center.x,
                    -localBounds.center.y,
                    -localBounds.center.z + localBounds.extents.z * 0.15f);

                localBounds = ComputeLocalMeshBounds(root.transform);

                float boreY = Mathf.Lerp(localBounds.min.y, localBounds.max.y, spec.MuzzleHeightRatio);

                var muzzle = new GameObject("MuzzleSocket").transform;
                muzzle.SetParent(root.transform, false);
                muzzle.localPosition = new Vector3(
                    0f,
                    boreY,
                    localBounds.max.z);

                var eject = new GameObject("EjectionPort").transform;
                eject.SetParent(root.transform, false);
                eject.localPosition = new Vector3(
                    localBounds.max.x + 0.004f,
                    boreY,
                    Mathf.Lerp(localBounds.min.z, localBounds.max.z, 0.56f));

                var sight = new GameObject("AdsSightAnchor").transform;
                sight.SetParent(root.transform, false);
                sight.localPosition = new Vector3(
                    0f,
                    Mathf.Lerp(localBounds.min.y, localBounds.max.y, spec.SightHeightRatio),
                    Mathf.Lerp(localBounds.min.z, localBounds.max.z, spec.SightZRatio));
                sight.localRotation = Quaternion.identity;

                var rig = root.AddComponent<CoopWeaponViewModelRig>();
                rig.MuzzleSocket = muzzle;
                rig.EjectionPort = eject;
                rig.AdsSightAnchor = sight;
                rig.HipPositionOffset = spec.HipPositionOffset;
                rig.HipRotationEuler = Vector3.zero;
                rig.AdsSightDistance = spec.AdsSightDistance;
                rig.AdsZoomMultiplier = spec.AdsZoomMultiplier;
                rig.BaseViewScale = Vector3.one;
                CoopSChar01ViewModelRigAuthoringMenu.ApplyWeaponSocketsToPrefabRoot(root, spec.WeaponId, rig);
                rig.ApplyViewModelLayerRecursive();

                string prefabPath = $"{ViewModelsDir}/VM_{spec.WeaponId}.prefab";
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (saved == null)
                    throw new InvalidOperationException($"[S008] Failed to save ViewModel prefab: {prefabPath}");
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static GameObject BuildCrowbarProxyViewModel()
        {
            var root = new GameObject("VM_Crowbar_Proxy");
            try
            {
                GameObject importedCrowbar = AssetDatabase.LoadAssetAtPath<GameObject>(CrowbarMeshAssetPath);
                if (importedCrowbar != null)
                {
                    Material crowbarMat = GetOrCreateCrowbarMaterial();
                    var meshRoot = UnityEngine.Object.Instantiate(importedCrowbar, root.transform, false);
                    meshRoot.name = "MeshRoot";
                    meshRoot.transform.localPosition = Vector3.zero;
                    meshRoot.transform.localRotation = Quaternion.identity;
                    meshRoot.transform.localScale = Vector3.one;

                    StripAllCollidersImmediate(meshRoot);
                    Renderer[] renderers = meshRoot.GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        Renderer r = renderers[i];
                        int slotCount = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                        var mats = new Material[slotCount];
                        for (int s = 0; s < slotCount; s++)
                            mats[s] = crowbarMat;
                        r.sharedMaterials = mats;
                    }

                    Bounds rawBounds = ComputeLocalMeshBounds(root.transform);
                    Vector3 rawSize = rawBounds.size;
                    float maxAxis = Mathf.Max(0.001f, Mathf.Max(rawSize.x, Mathf.Max(rawSize.y, rawSize.z)));
                    if (rawSize.x >= rawSize.y && rawSize.x >= rawSize.z)
                        meshRoot.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    else if (rawSize.y >= rawSize.x && rawSize.y >= rawSize.z)
                        meshRoot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

                    float uniformScale = 0.62f / maxAxis;
                    meshRoot.transform.localScale = Vector3.one * uniformScale;

                    Bounds alignedBounds = ComputeLocalMeshBounds(root.transform);
                    Vector3 offset = new Vector3(
                        -alignedBounds.center.x,
                        -alignedBounds.center.y,
                        -0.06f - alignedBounds.min.z);
                    meshRoot.transform.localPosition += offset;
                }
                else
                {
                    Material steelMat = GetOrCreateLitMaterial("LP_CrowbarSteel", new Color(0.32f, 0.36f, 0.40f), 0.55f);
                    Material redMat = GetOrCreateLitMaterial("LP_CrowbarGripRed", new Color(0.72f, 0.16f, 0.14f), 0.25f);
                    CreatePrimitivePart("Shaft", root.transform, new Vector3(0f, 0f, 0.16f), Vector3.zero, new Vector3(0.032f, 0.032f, 0.56f), steelMat);
                    CreatePrimitivePart("GripSleeve", root.transform, new Vector3(0f, 0f, -0.02f), Vector3.zero, new Vector3(0.038f, 0.038f, 0.18f), redMat);
                    CreatePrimitivePart("PryHead", root.transform, new Vector3(0f, 0.035f, 0.45f), new Vector3(26f, 0f, 0f), new Vector3(0.034f, 0.09f, 0.11f), steelMat);
                    CreatePrimitivePart("PryTip", root.transform, new Vector3(0f, 0.075f, 0.50f), new Vector3(-18f, 0f, 0f), new Vector3(0.028f, 0.022f, 0.09f), steelMat);
                    StripAllCollidersImmediate(root);
                }

                var muzzle = new GameObject("MuzzleSocket").transform;
                muzzle.SetParent(root.transform, false);
                muzzle.localPosition = new Vector3(0f, 0.05f, 0.52f);

                var eject = new GameObject("EjectionPort").transform;
                eject.SetParent(root.transform, false);
                eject.localPosition = new Vector3(0.03f, 0.02f, 0.16f);

                var sight = new GameObject("AdsSightAnchor").transform;
                sight.SetParent(root.transform, false);
                sight.localPosition = new Vector3(0f, 0.05f, 0.05f);
                sight.localRotation = Quaternion.identity;

                var rig = root.AddComponent<CoopWeaponViewModelRig>();
                rig.MuzzleSocket = muzzle;
                rig.EjectionPort = eject;
                rig.AdsSightAnchor = sight;
                rig.HipPositionOffset = new Vector3(0.24f, -0.20f, 0.36f);
                rig.HipRotationEuler = new Vector3(-18f, -12f, 14f);
                rig.AdsSightDistance = 0.24f;
                rig.BaseViewScale = Vector3.one;
                CoopSChar01ViewModelRigAuthoringMenu.ApplyWeaponSocketsToPrefabRoot(root, "wpn_crowbar_melee", rig);
                rig.ApplyViewModelLayerRecursive();

                string prefabPath = $"{ViewModelsDir}/VM_Crowbar_Proxy.prefab";
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (saved == null)
                    throw new InvalidOperationException($"[S008] Failed to save Crowbar proxy prefab: {prefabPath}");
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CreatePrimitivePart(
            string name,
            Transform parent,
            Vector3 localPos,
            Vector3 localEuler,
            Vector3 localScale,
            Material mat)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPos;
            part.transform.localRotation = Quaternion.Euler(localEuler);
            part.transform.localScale = localScale;
            if (mat != null)
                part.GetComponent<Renderer>().sharedMaterial = mat;
        }

        private static bool HasMissingOrErrorMaterials(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                if (mats == null || mats.Length == 0)
                    return true;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null || mats[m].shader == null || mats[m].shader.name == "Hidden/InternalErrorShader")
                        return true;
                }
            }
            return false;
        }

        private static void ApplyVariantMaterials(GameObject root, string[] materialFiles)
        {
            if (materialFiles == null || materialFiles.Length == 0)
                throw new InvalidOperationException("[S008] VariantMaterialFiles must not be empty.");

            var loaded = new Material[materialFiles.Length];
            for (int i = 0; i < materialFiles.Length; i++)
            {
                string path = MrPolyMaterialsRoot + materialFiles[i];
                loaded[i] = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (loaded[i] == null)
                    throw new InvalidOperationException($"[S008] Missing MRPoly URP material: {path}");
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                int slotCount = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                var assigned = new Material[slotCount];
                for (int s = 0; s < slotCount; s++)
                    assigned[s] = loaded[s % loaded.Length];
                r.sharedMaterials = assigned;
            }
        }

        private static void StripAllCollidersImmediate(GameObject root)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] != null)
                    UnityEngine.Object.DestroyImmediate(colliders[i]);
            }
        }

        private static Bounds ComputeLocalMeshBounds(Transform root)
        {
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            Matrix4x4 worldToRoot = root.worldToLocalMatrix;
            bool hasBounds = false;
            Bounds combined = new Bounds(Vector3.zero, Vector3.zero);

            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null)
                    continue;

                Matrix4x4 localToRoot = worldToRoot * mf.transform.localToWorldMatrix;
                Bounds mb = mf.sharedMesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;

                for (int sx = -1; sx <= 1; sx += 2)
                {
                    for (int sy = -1; sy <= 1; sy += 2)
                    {
                        for (int sz = -1; sz <= 1; sz += 2)
                        {
                            Vector3 corner = localToRoot.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                            if (!hasBounds)
                            {
                                combined = new Bounds(corner, Vector3.zero);
                                hasBounds = true;
                            }
                            else
                            {
                                combined.Encapsulate(corner);
                            }
                        }
                    }
                }
            }

            if (!hasBounds)
                combined = new Bounds(Vector3.zero, new Vector3(0.08f, 0.12f, 0.35f));

            return combined;
        }

        private static CoopPolygonThemeCatalog GetOrCreateThemeCatalog()
        {
            CoopPolygonThemeCatalog existing = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (existing != null)
                return existing;

            var created = ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>();
            AssetDatabase.CreateAsset(created, ThemeCatalogPath);
            return created;
        }

        private static Material GetOrCreateCrowbarMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(CrowbarMaterialAssetPath);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Universal Render Pipeline/Simple Lit");
                if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                    shader = GraphicsSettings.currentRenderPipeline.defaultShader;
                if (shader == null)
                    shader = Shader.Find("Standard");

                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, CrowbarMaterialAssetPath);
            }

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(CrowbarAlbedoAssetPath);
            if (albedo != null)
                mat.SetTexture("_BaseMap", albedo);
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", 0.55f);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.42f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateLitMaterial(string name, Color color, float smoothness)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (shader == null)
                shader = Shader.Find("Standard");

            var mat = new Material(shader);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(mat, path);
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
