using System;
using System.IO;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S012 Editor authoring pipeline:
    /// Generates procedural VFX textures under Assets/LastSignal/Art/LowPolyArena/Textures/,
    /// creates URP 17.5.0 Lit/Unlit/Particles/Unlit VFX materials under Assets/LastSignal/Art/LowPolyArena/Materials/,
    /// binds read-only ThirdParty blood splatter texture and directional blood VFX prefab,
    /// and wires all 7 S012 fields onto CoopPolygonThemeCatalog.asset.
    /// </summary>
    public static class CoopS012VfxAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/5. Build S012 Zero-Alloc VFX Assets & Wire Catalog";
        private const string MaterialsDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        private const string TexturesDir = "Assets/LastSignal/Art/LowPolyArena/Textures";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        private const string BloodSplatterTexturePath = "Assets/ThirdParty/VFX/BloodDecals/Textures/Splatter/Blood_Splatter_BaseColor.png";
        private const string BloodBurstPrefabPath = "Assets/ThirdParty/VFX/Free Blood VFX/VFX/Particles/Once/VFX_Splat_Directional_01_Floor_Once.prefab";

        [MenuItem(MenuPath)]
        public static void BuildAndRegisterVfxAssets()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(TexturesDir);
            EnsureFolder("Assets/LastSignal/Config");

            Texture2D muzzleFlashTex = GenerateAndImportTexture(
                $"{TexturesDir}/T_VfxMuzzleFlash.png",
                128,
                SampleMuzzleFlashStarburst);

            Texture2D sparkGlowTex = GenerateAndImportTexture(
                $"{TexturesDir}/T_VfxSparkGlow.png",
                128,
                SampleSparkHotCoreGlow);

            Texture2D softDustTex = GenerateAndImportTexture(
                $"{TexturesDir}/T_VfxSoftDust.png",
                128,
                SampleSoftDustPuff);

            Material casingBrass = CreateOrUpdateLitMaterial(
                $"{MaterialsDir}/LP_VfxCasingBrass.mat",
                new Color(0.84f, 0.66f, 0.24f, 1.0f),
                metallic: 0.85f,
                smoothness: 0.58f);

            Material tracerMat = CreateOrUpdateParticlesUnlitMaterial(
                $"{MaterialsDir}/LP_VfxTracer.mat",
                new Color(1.00f, 1.00f, 1.00f, 0.95f),
                additive: true,
                baseMap: null);

            Material muzzleFlashMat = CreateOrUpdateParticlesUnlitMaterial(
                $"{MaterialsDir}/LP_VfxMuzzleFlash.mat",
                new Color(1.00f, 0.85f, 0.45f, 0.92f),
                additive: true,
                baseMap: muzzleFlashTex);

            Material sparkMat = CreateOrUpdateParticlesUnlitMaterial(
                $"{MaterialsDir}/LP_VfxSpark.mat",
                new Color(1.00f, 0.78f, 0.35f, 1.00f),
                additive: true,
                baseMap: sparkGlowTex);

            Material reducedGoreDustMat = CreateOrUpdateParticlesUnlitMaterial(
                $"{MaterialsDir}/LP_VfxReducedGoreDust.mat",
                new Color(0.42f, 0.40f, 0.38f, 0.80f),
                additive: false,
                baseMap: softDustTex);

            Texture2D bloodSplatterTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BloodSplatterTexturePath);
            if (bloodSplatterTex == null)
                Debug.LogWarning($"[S012] Blood splatter texture not found at {BloodSplatterTexturePath}");

            Material bloodDecalMat = CreateOrUpdateUnlitMaterial(
                $"{MaterialsDir}/LP_BloodDecal_Splatter.mat",
                new Color(0.76f, 0.07f, 0.07f, 0.92f),
                transparent: true,
                additive: false,
                baseMap: bloodSplatterTex);

            GameObject bloodBurstPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BloodBurstPrefabPath);
            if (bloodBurstPrefab == null)
                Debug.LogWarning($"[S012] Blood impact prefab not found at {BloodBurstPrefabPath}");

            CoopPolygonThemeCatalog catalog = GetOrCreateThemeCatalog();
            catalog.BloodImpactVfxPrefab = bloodBurstPrefab;
            catalog.BloodDecalMaterial = bloodDecalMat;
            catalog.TracerMaterial = tracerMat;
            catalog.SparkMaterial = sparkMat;
            catalog.MuzzleFlashMaterial = muzzleFlashMat;
            catalog.CasingBrassMaterial = casingBrass;
            catalog.ReducedGoreDustMaterial = reducedGoreDustMat;

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[S012] Built URP Particles/Unlit VFX materials + procedural textures and wired CoopPolygonThemeCatalog.asset.");
        }

        private static Material CreateOrUpdateLitMaterial(string assetPath, Color baseColor, float metallic, float smoothness)
        {
            Shader litShader = FindUrpShader("Universal Render Pipeline/Lit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(litShader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != litShader)
            {
                mat.shader = litShader;
            }

            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateUnlitMaterial(
            string assetPath,
            Color baseColor,
            bool transparent,
            bool additive,
            Texture2D baseMap)
        {
            Shader unlitShader = FindUrpShader("Universal Render Pipeline/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(unlitShader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != unlitShader)
            {
                mat.shader = unlitShader;
            }

            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", baseMap);

            if (transparent)
            {
                if (mat.HasProperty("_Surface"))
                    mat.SetFloat("_Surface", 1.0f);
                if (mat.HasProperty("_Blend"))
                    mat.SetFloat("_Blend", additive ? 2.0f : 0.0f);
                if (mat.HasProperty("_SrcBlend"))
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend"))
                    mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                if (mat.HasProperty("_ZWrite"))
                    mat.SetFloat("_ZWrite", 0.0f);
                if (mat.HasProperty("_Cull"))
                    mat.SetFloat("_Cull", (float)CullMode.Off);

                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent;
            }
            else
            {
                if (mat.HasProperty("_Surface"))
                    mat.SetFloat("_Surface", 0.0f);
                if (mat.HasProperty("_ZWrite"))
                    mat.SetFloat("_ZWrite", 1.0f);

                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = -1;
            }

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateParticlesUnlitMaterial(
            string assetPath,
            Color baseColor,
            bool additive,
            Texture2D baseMap)
        {
            Shader particlesUnlitShader = FindUrpShader("Universal Render Pipeline/Particles/Unlit");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(particlesUnlitShader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != particlesUnlitShader)
            {
                mat.shader = particlesUnlitShader;
            }

            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", baseMap);

            // _ColorMode = 0 (Multiply) multiplies _BaseMap * _BaseColor * vertexColor
            // so ParticleSystem.EmitParams.startColor and LineRenderer.startColor/endColor render.
            if (mat.HasProperty("_ColorMode"))
                mat.SetFloat("_ColorMode", 0.0f);
            if (mat.HasProperty("_BaseColorAddSubDiff"))
                mat.SetVector("_BaseColorAddSubDiff", Vector4.zero);
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", additive ? 2.0f : 0.0f);
            if (mat.HasProperty("_BlendOp"))
                mat.SetFloat("_BlendOp", (float)BlendOp.Add);
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_SrcBlendAlpha"))
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha"))
                mat.SetFloat("_DstBlendAlpha", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0.0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 0.0f);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_COLOROVERLAY_ON");
            mat.DisableKeyword("_COLORCOLOR_ON");
            mat.DisableKeyword("_COLORADDSUBDIFF_ON");

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D GenerateAndImportTexture(
            string assetPath,
            int size,
            Func<float, float, Color> pixelSampler)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = ((y + 0.5f) / size) * 2.0f - 1.0f;
                int rowOffset = y * size;
                for (int x = 0; x < size; x++)
                {
                    float u = ((x + 0.5f) / size) * 2.0f - 1.0f;
                    pixels[rowOffset + x] = pixelSampler(u, v);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);

            byte[] pngBytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string directory = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            File.WriteAllBytes(assetPath, pngBytes);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }

            Texture2D imported = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (imported == null)
                Debug.LogWarning($"[S012] Failed to import procedural texture at {assetPath}");
            return imported;
        }

        private static Color SampleMuzzleFlashStarburst(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            float theta = Mathf.Atan2(v, u);

            float core = Mathf.Exp(-r * r * 14.0f);
            float majorRays = Mathf.Pow(Mathf.Abs(Mathf.Cos(theta * 2.0f)), 10.0f);
            float minorRays = Mathf.Pow(Mathf.Abs(Mathf.Cos((theta + Mathf.PI * 0.25f) * 2.0f)), 14.0f) * 0.65f;
            float rays = Mathf.Max(majorRays, minorRays) * Mathf.Clamp01(1.0f - r) * Mathf.Exp(-r * 2.2f);
            float edge = Mathf.SmoothStep(1.0f, 0.72f, r);

            float alpha = Mathf.Clamp01((core + rays * 0.95f) * edge);
            return new Color(1.0f, 1.0f, 1.0f, alpha);
        }

        private static Color SampleSparkHotCoreGlow(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            float hotCore = Mathf.Exp(-r * r * 18.0f);
            float halo = Mathf.Pow(Mathf.Clamp01(1.0f - r), 2.2f) * 0.60f;
            float edge = Mathf.SmoothStep(1.0f, 0.78f, r);

            float alpha = Mathf.Clamp01((hotCore + halo) * edge);
            return new Color(1.0f, 1.0f, 1.0f, alpha);
        }

        private static Color SampleSoftDustPuff(float u, float v)
        {
            float r = Mathf.Sqrt(u * u + v * v);
            float density = 0.0f;
            density = Mathf.Max(density, SampleLobe(u, v, 0.00f, 0.00f, 0.62f));
            density = Mathf.Max(density, SampleLobe(u, v, 0.24f, 0.16f, 0.46f) * 0.92f);
            density = Mathf.Max(density, SampleLobe(u, v, -0.26f, 0.12f, 0.45f) * 0.90f);
            density = Mathf.Max(density, SampleLobe(u, v, 0.14f, -0.24f, 0.44f) * 0.88f);
            density = Mathf.Max(density, SampleLobe(u, v, -0.18f, -0.20f, 0.42f) * 0.85f);

            float noise = 0.82f + 0.18f * SampleValueNoise2D(u * 3.5f + 4.2f, v * 3.5f + 7.9f);
            float edge = Mathf.SmoothStep(0.98f, 0.62f, r);
            float alpha = Mathf.Clamp01(density * noise * edge * 0.90f);
            return new Color(0.95f, 0.95f, 0.95f, alpha);
        }

        private static float SampleLobe(float u, float v, float cx, float cy, float radius)
        {
            float dx = u - cx;
            float dy = v - cy;
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float t = Mathf.Clamp01(1.0f - d / radius);
            return t * t * (3.0f - 2.0f * t);
        }

        private static float SampleValueNoise2D(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float sx = fx * fx * (3.0f - 2.0f * fx);
            float sy = fy * fy * (3.0f - 2.0f * fy);

            float n00 = Hash2D(ix, iy);
            float n10 = Hash2D(ix + 1, iy);
            float n01 = Hash2D(ix, iy + 1);
            float n11 = Hash2D(ix + 1, iy + 1);

            float nx0 = Mathf.Lerp(n00, n10, sx);
            float nx1 = Mathf.Lerp(n01, n11, sx);
            return Mathf.Lerp(nx0, nx1, sy);
        }

        private static float Hash2D(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0x00FFFFFFu) / 16777215.0f;
        }

        private static Shader FindUrpShader(string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (shader == null)
                throw new InvalidOperationException($"[S012] Required URP shader not found: {shaderName}");
            return shader;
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
