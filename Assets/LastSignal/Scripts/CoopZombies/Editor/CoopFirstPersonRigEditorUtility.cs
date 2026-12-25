using System;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S-CHAR-08 Editor pipeline:
    /// 1) Configures Assets/LastSignal/Art/ViewModels/VM_SyntyArms_Starter.fbx (Generic rig, no animations/materials).
    /// 2) Creates/updates M_SyntyArms_1P_URPLit.mat (URP/Lit + PolygonStarter_01.png).
    /// 3) Builds PF_VM_SyntyArms_Starter.prefab with CoopFirstPersonAnimationRigDriver, RigBuilder,
    ///    RightHand_IK / LeftHand_IK TwoBoneIKConstraints, FP_ViewModel layer, and ShadowCastingMode.Off.
    /// 4) Wires PF_VM_SyntyArms_Starter.prefab into CoopPolygonThemeCatalog.asset.FirstPersonArmsPrefab (D-001).
    /// </summary>
    public static class CoopFirstPersonRigEditorUtility
    {
        public const string MenuPath = "Last Signal/Character Rig/Build 1P Synty ViewModel Prefab & Audit";
        public const string SourceFbxPath = "Assets/LastSignal/Art/ViewModels/VM_SyntyArms_Starter.fbx";
        public const string StarterTexturePath = "Assets/ThirdParty/Synty/PolygonStarter/Textures/PolygonStarter_01.png";
        public const string MaterialsDir = "Assets/LastSignal/Materials";
        public const string ArmMaterialPath = "Assets/LastSignal/Materials/M_SyntyArms_1P_URPLit.mat";
        public const string ViewModelsPrefabDir = "Assets/LastSignal/Prefabs/ViewModels";
        public const string ViewModelPrefabPath = "Assets/LastSignal/Prefabs/ViewModels/PF_SyntyArms_1P_Starter.prefab";
        public const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        [MenuItem(MenuPath)]
        public static void BuildFirstPersonArmsPrefabAndAudit()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(ViewModelsPrefabDir);
            int fpLayer = EnsureLayerExists(CoopFirstPersonAnimationRigDriver.FirstPersonLayerName);

            ConfigureArmsModelImporter();
            Material armMaterial = BuildOrUpdateArmMaterial();
            GameObject prefab = BuildOrUpdateViewModelPrefab(armMaterial, fpLayer);
            BindIntoThemeCatalog(prefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            AuditBuiltPrefab(prefab);
        }

        private static void ConfigureArmsModelImporter()
        {
            ModelImporter importer = AssetImporter.GetAtPath(SourceFbxPath) as ModelImporter;
            if (importer == null)
                throw new InvalidOperationException($"[S-CHAR-08.1] Missing 1P arms FBX at '{SourceFbxPath}'. Run Tools/Blender/extract_synty_1p_arms.py first.");

            bool dirty = false;
            if (importer.animationType != ModelImporterAnimationType.Generic)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                dirty = true;
            }

            if (importer.importAnimation)
            {
                importer.importAnimation = false;
                dirty = true;
            }

            if (importer.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                dirty = true;
            }

            if (Mathf.Abs(importer.globalScale - 1f) > 0.0001f)
            {
                importer.globalScale = 1f;
                dirty = true;
            }

            if (!importer.useFileScale)
            {
                importer.useFileScale = true;
                dirty = true;
            }

            if (dirty)
                importer.SaveAndReimport();
        }

        private static Material BuildOrUpdateArmMaterial()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                throw new InvalidOperationException("[S-CHAR-08.1] Missing 'Universal Render Pipeline/Lit' shader.");

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog != null && catalog.ThirdPersonBodyMaterialOverride != null && catalog.ThirdPersonBodyMaterialOverride.shader == urpLit)
                return catalog.ThirdPersonBodyMaterialOverride;

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(StarterTexturePath);
            if (albedo == null)
                throw new InvalidOperationException($"[S-CHAR-08] Missing texture at '{StarterTexturePath}'.");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(ArmMaterialPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = "M_SyntyArms_1P_URPLit" };
                AssetDatabase.CreateAsset(mat, ArmMaterialPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", albedo);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.22f);
            mat.SetFloat("_Surface", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildOrUpdateViewModelPrefab(Material armMaterial, int fpLayer)
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SourceFbxPath);
            if (fbxAsset == null)
                throw new InvalidOperationException($"[S-CHAR-08] Failed to load FBX asset at '{SourceFbxPath}'.");

            GameObject instance = PrefabUtility.InstantiatePrefab(fbxAsset) as GameObject;
            if (instance == null)
                throw new InvalidOperationException($"[S-CHAR-08] Failed to instantiate FBX asset '{SourceFbxPath}'.");

            try
            {
                instance.name = "PF_SyntyArms_1P_Starter";
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.transform.localScale = Vector3.one;

                SetLayerRecursively(instance.transform, fpLayer);

                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r == null)
                        continue;

                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    Material[] mats = r.sharedMaterials;
                    if (mats == null || mats.Length == 0)
                        r.sharedMaterials = new[] { armMaterial };
                    else
                    {
                        for (int m = 0; m < mats.Length; m++)
                            mats[m] = armMaterial;
                        r.sharedMaterials = mats;
                    }

                    if (r is SkinnedMeshRenderer smr)
                        smr.updateWhenOffscreen = true;
                }

                if (!instance.TryGetComponent(out CoopFirstPersonAnimationRigDriver driver))
                    driver = instance.AddComponent<CoopFirstPersonAnimationRigDriver>();

                driver.ConfigureForEditorAuthoring();

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(instance, ViewModelPrefabPath);
                if (savedPrefab == null)
                    throw new InvalidOperationException($"[S-CHAR-08] Failed to save prefab at '{ViewModelPrefabPath}'.");

                return savedPrefab;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static void BindIntoThemeCatalog(GameObject prefab)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
                throw new InvalidOperationException($"[S-CHAR-08] Missing CoopPolygonThemeCatalog at '{ThemeCatalogPath}'.");

            if (prefab == null || CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(prefab))
                throw new InvalidOperationException("[S-CHAR-08.1] Refusing to bind null or legacy flesh-arm prefab into CoopPolygonThemeCatalog.");

            SerializedObject so = new SerializedObject(catalog);
            SerializedProperty armsProp = so.FindProperty("FirstPersonArmsPrefab");
            if (armsProp == null)
                throw new InvalidOperationException("[S-CHAR-08] 'FirstPersonArmsPrefab' property not found on CoopPolygonThemeCatalog.");

            armsProp.objectReferenceValue = prefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(catalog);
        }

        private static void AuditBuiltPrefab(GameObject prefab)
        {
            CoopFirstPersonAnimationRigDriver driver = prefab.GetComponent<CoopFirstPersonAnimationRigDriver>();
            RigBuilder rigBuilder = prefab.GetComponent<RigBuilder>();
            SkinnedMeshRenderer smr = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);

            int vertices = smr != null && smr.sharedMesh != null ? smr.sharedMesh.vertexCount : 0;
            bool hasBones = driver != null && driver.RightHandBone != null && driver.LeftHandBone != null;
            int rigLayers = rigBuilder != null && rigBuilder.layers != null ? rigBuilder.layers.Count : 0;
            bool isLegacy = CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(prefab);

            if (isLegacy || vertices <= 0 || !hasBones || rigLayers < 1)
                throw new InvalidOperationException($"[S-CHAR-08.1] Prefab audit failed on '{ViewModelPrefabPath}': isLegacy={isLegacy}, verts={vertices}, hasBones={hasBones}, rigLayers={rigLayers}");

            Debug.Log(
                $"[S-CHAR-08.1] Built & verified '{ViewModelPrefabPath}' (verts={vertices}, rigLayers={rigLayers}, " +
                $"rightHand='{driver.RightHandBone.name}', leftHand='{driver.LeftHandBone.name}') and bound into '{ThemeCatalogPath}'.");
        }

        private static int EnsureLayerExists(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0)
                return existing;

            UnityEngine.Object[] tagManagerAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (tagManagerAssets != null && tagManagerAssets.Length > 0)
            {
                SerializedObject tagManager = new SerializedObject(tagManagerAssets[0]);
                SerializedProperty layersProp = tagManager.FindProperty("layers");
                if (layersProp != null)
                {
                    for (int i = 8; i < layersProp.arraySize; i++)
                    {
                        SerializedProperty sp = layersProp.GetArrayElementAtIndex(i);
                        if (string.IsNullOrEmpty(sp.stringValue))
                        {
                            sp.stringValue = layerName;
                            tagManager.ApplyModifiedPropertiesWithoutUndo();
                            return i;
                        }
                    }
                }
            }

            return 0;
        }

        private static void EnsureFolder(string assetPath)
        {
            string[] parts = assetPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
                SetLayerRecursively(root.GetChild(i), layer);
        }
    }
}
