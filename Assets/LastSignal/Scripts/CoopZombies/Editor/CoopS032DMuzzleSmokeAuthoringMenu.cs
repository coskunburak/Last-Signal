using System;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Enforces Clamp wrap mode, embedded alpha preservation, mipmaps, and target max texture size
    /// on the CC0 Unity Labs Houdini muzzle-smoke flipbooks (DiscSmoke01 16x4 and CandleSmoke01 20x4).
    /// </summary>
    public sealed class CoopS032DMuzzleSmokeFlipbookPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (string.Equals(assetPath, CoopS032DMuzzleSmokeAuthoringMenu.PuffFlipbookPath, StringComparison.OrdinalIgnoreCase))
            {
                ConfigureImporter((TextureImporter)assetImporter, 2048);
            }
            else if (string.Equals(assetPath, CoopS032DMuzzleSmokeAuthoringMenu.WispFlipbookPath, StringComparison.OrdinalIgnoreCase))
            {
                ConfigureImporter((TextureImporter)assetImporter, 1024);
            }
        }

        internal static bool ConfigureImporter(TextureImporter importer, int maxTextureSize)
        {
            if (importer == null)
                return false;

            bool changed = false;
            if (importer.textureType != TextureImporterType.Default)
            {
                importer.textureType = TextureImporterType.Default;
                changed = true;
            }
            if (!importer.sRGBTexture)
            {
                importer.sRGBTexture = true;
                changed = true;
            }
            if (importer.alphaSource != TextureImporterAlphaSource.FromInput)
            {
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                changed = true;
            }
            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                changed = true;
            }
            if (importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                changed = true;
            }
            if (importer.filterMode != FilterMode.Bilinear)
            {
                importer.filterMode = FilterMode.Bilinear;
                changed = true;
            }
            if (!importer.mipmapEnabled)
            {
                importer.mipmapEnabled = true;
                changed = true;
            }
            if (importer.maxTextureSize != maxTextureSize)
            {
                importer.maxTextureSize = maxTextureSize;
                changed = true;
            }

            return changed;
        }
    }

    /// <summary>
    /// S032D Editor authoring helper:
    /// Configures DiscSmoke01_16x4.tga and CandleSmoke01_20x4.tga importers,
    /// binds them to persistent URP Particles/Unlit materials with Flipbook Blending and Soft Particles enabled,
    /// and wires CoopPolygonThemeCatalog.asset plus any CoopVfxPoolManager instances in open scenes.
    /// </summary>
    public static class CoopS032DMuzzleSmokeAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/6. Build S032D Flipbook Muzzle Smoke Assets & Wire Catalog";
        private const string MaterialsDir = "Assets/LastSignal/Art/VFX/Materials";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        public const string PuffFlipbookPath = "Assets/ThirdParty/VFX/Flipbooks/DiscSmoke01-flipbooks/DiscSmoke01_16x4.tga";
        public const string WispFlipbookPath = "Assets/ThirdParty/VFX/Flipbooks/CandleSmoke01-flipbooks/CandleSmoke01_20x4.tga";
        public const string PuffMaterialPath = MaterialsDir + "/M_MuzzleSmoke_Puff_URP.mat";
        public const string WispMaterialPath = MaterialsDir + "/M_MuzzleSmoke_Wisp_URP.mat";

        [MenuItem(MenuPath)]
        public static void BuildAndWireMuzzleSmokeAssets()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder("Assets/LastSignal/Config");

            Texture2D puffTex = ConfigureAndLoadFlipbook(PuffFlipbookPath, 2048);
            Texture2D wispTex = ConfigureAndLoadFlipbook(WispFlipbookPath, 1024);

            Material puffMat = CreateOrUpdateSmokeMaterial(PuffMaterialPath, puffTex);
            Material wispMat = CreateOrUpdateSmokeMaterial(WispMaterialPath, wispTex);

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<CoopPolygonThemeCatalog>();
                AssetDatabase.CreateAsset(catalog, ThemeCatalogPath);
            }

            catalog.MuzzleSmokePuffMaterial = puffMat;
            catalog.MuzzleSmokeWispMaterial = wispMat;
            EditorUtility.SetDirty(catalog);

            CoopVfxPoolManager[] sceneManagers = UnityEngine.Object.FindObjectsByType<CoopVfxPoolManager>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);

            for (int i = 0; i < sceneManagers.Length; i++)
            {
                CoopVfxPoolManager mgr = sceneManagers[i];
                if (mgr == null)
                    continue;

                var so = new SerializedObject(mgr);
                SerializedProperty puffProp = so.FindProperty("_muzzleSmokePuffMaterial");
                SerializedProperty wispProp = so.FindProperty("_muzzleSmokeWispMaterial");
                if (puffProp != null)
                    puffProp.objectReferenceValue = puffMat;
                if (wispProp != null)
                    wispProp.objectReferenceValue = wispMat;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(mgr);

                if (mgr.gameObject.scene.IsValid())
                    EditorSceneManager.MarkSceneDirty(mgr.gameObject.scene);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[S032D] Built URP Particles/Unlit flipbook muzzle smoke materials and wired catalog/scene references.");
        }

        private static Texture2D ConfigureAndLoadFlipbook(string assetPath, int maxTextureSize)
        {
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                if (CoopS032DMuzzleSmokeFlipbookPostprocessor.ConfigureImporter(importer, maxTextureSize))
                    importer.SaveAndReimport();
            }

            Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (tex == null)
                Debug.LogWarning($"[S032D] Flipbook texture not found at {assetPath}");
            return tex;
        }

        private static Material CreateOrUpdateSmokeMaterial(string assetPath, Texture2D flipbookTexture)
        {
            Shader shader = FindParticlesUnlitShader();
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            mat.mainTexture = flipbookTexture;
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", flipbookTexture);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_BaseColorAddSubDiff"))
                mat.SetVector("_BaseColorAddSubDiff", Vector4.zero);
            if (mat.HasProperty("_EmissionColor"))
                mat.SetColor("_EmissionColor", new Color(0f, 0f, 0f, 1f));

            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
            if (mat.HasProperty("_BlendOp"))
                mat.SetFloat("_BlendOp", (float)BlendOp.Add);
            if (mat.HasProperty("_ColorMode"))
                mat.SetFloat("_ColorMode", 0.0f);
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha"))
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha"))
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0.0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 0.0f);

            if (mat.HasProperty("_FlipbookBlending"))
                mat.SetFloat("_FlipbookBlending", 1.0f);
            if (mat.HasProperty("_FlipbookMode"))
                mat.SetFloat("_FlipbookMode", 1.0f);

            const float nearFade = 0.02f;
            const float farFade = 0.15f;
            if (mat.HasProperty("_SoftParticlesEnabled"))
                mat.SetFloat("_SoftParticlesEnabled", 1.0f);
            if (mat.HasProperty("_SoftParticlesNearFadeDistance"))
                mat.SetFloat("_SoftParticlesNearFadeDistance", nearFade);
            if (mat.HasProperty("_SoftParticlesFarFadeDistance"))
                mat.SetFloat("_SoftParticlesFarFadeDistance", farFade);
            if (mat.HasProperty("_SoftParticleFadeParams"))
                mat.SetVector("_SoftParticleFadeParams", new Vector4(nearFade, 1.0f / (farFade - nearFade), 0f, 0f));

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_FLIPBOOKBLENDING_ON");
            mat.EnableKeyword("_SOFTPARTICLES_ON");

            mat.DisableKeyword("_FLIPBOOKBLENDING_OFF");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.DisableKeyword("_COLOROVERLAY_ON");
            mat.DisableKeyword("_COLORCOLOR_ON");
            mat.DisableKeyword("_COLORADDSUBDIFF_ON");

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Shader FindParticlesUnlitShader()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (shader == null)
                throw new InvalidOperationException("[S032D] Required URP shader not found: Universal Render Pipeline/Particles/Unlit");
            return shader;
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
