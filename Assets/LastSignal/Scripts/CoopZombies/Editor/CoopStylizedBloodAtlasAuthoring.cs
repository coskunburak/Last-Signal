using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Generates clean, matte-satin SurrounDead / Synty POLYGON style stylized blood atlases
    /// (512x512 RGBA32 PNG) with solid crimson RGB across transparent pixels (zero white mipmap halos)
    /// and zero baked photographic white specular highlights.
    /// </summary>
    public static class CoopStylizedBloodAtlasAuthoring
    {
        public const string FloorDecalAtlasPath = "Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodFloorDecal_Atlas2x2.png";
        public const string SplatterAtlasPath = "Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodSplatter_Atlas4x4.png";
        public const string BloodDecalMatPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_BloodDecal_Splatter.mat";

        private static readonly Color CoreBurgundy = new Color(0.36f, 0.035f, 0.040f, 1f);   // #5C090A
        private static readonly Color MidCrimson = new Color(0.52f, 0.055f, 0.062f, 1f);     // #850E10
        private static readonly Color EdgeArterial = new Color(0.68f, 0.075f, 0.085f, 1f);   // #AD1316

        [MenuItem("Last Signal/Coop Zombies/21. Generate Stylized POLYGON Blood Atlases (SurrounDead Style)")]
        public static void GenerateAndBakeAtlasesMenu()
        {
            GenerateAndBakeAtlases();
        }

        public static void GenerateAndBakeAtlases()
        {
            EnsureDirectoryForAsset(FloorDecalAtlasPath);
            EnsureDirectoryForAsset(SplatterAtlasPath);

            Texture2D floorTex = BuildFloorDecalAtlas512();
            File.WriteAllBytes(FloorDecalAtlasPath, floorTex.EncodeToPNG());
            Object.DestroyImmediate(floorTex);

            Texture2D splatterTex = BuildParticleSplatterAtlas512();
            File.WriteAllBytes(SplatterAtlasPath, splatterTex.EncodeToPNG());
            Object.DestroyImmediate(splatterTex);

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            ConfigureTextureImporter(FloorDecalAtlasPath);
            ConfigureTextureImporter(SplatterAtlasPath);

            Texture2D importedFloor = AssetDatabase.LoadAssetAtPath<Texture2D>(FloorDecalAtlasPath);
            UpdateBloodDecalMaterial(importedFloor);

            AssetDatabase.SaveAssets();
            Debug.Log("[CoopZombies][Blood] Generated stylized SurrounDead POLYGON blood atlases and updated LP_BloodDecal_Splatter.mat.");
        }

        private static void EnsureDirectoryForAsset(string assetPath)
        {
            string dir = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
        }

        private static void ConfigureTextureImporter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
                return;

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        private static void UpdateBloodDecalMaterial(Texture2D floorAtlas)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(BloodDecalMatPath);
            if (mat == null)
                return;

            if (floorAtlas != null)
            {
                mat.mainTexture = floorAtlas;
                if (mat.HasProperty("_BaseMap"))
                    mat.SetTexture("_BaseMap", floorAtlas);
            }

            Color cleanTint = new Color(1.0f, 1.0f, 1.0f, 0.90f);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", cleanTint);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", cleanTint);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.35f);
            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", 0.0f);

            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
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
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 0.0f);

            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
        }

        private static Texture2D BuildFloorDecalAtlas512()
        {
            const int size = 512;
            const int tileSize = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                int rowOffset = y * size;
                // Unity tex coords: y=0 is bottom row (Tiles 2 BL, 3 BR); y>=256 is top row (Tiles 0 TL, 1 TR)
                int tileRowFromTop = y >= tileSize ? 0 : 1;
                int localY = y % tileSize;

                for (int x = 0; x < size; x++)
                {
                    int tileCol = x < tileSize ? 0 : 1;
                    int tileIndex = tileRowFromTop * 2 + tileCol;
                    int localX = x % tileSize;

                    float nx = ((localX + 0.5f) / tileSize) * 2f - 1f;
                    float ny = ((localY + 0.5f) / tileSize) * 2f - 1f;

                    EvaluateFloorTilePixel(tileIndex, nx, ny, out float alpha, out float tone01);
                    Color c = Color.Lerp(CoreBurgundy, Color.Lerp(MidCrimson, EdgeArterial, tone01), tone01);
                    pixels[rowOffset + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f), 0, 255));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return tex;
        }

        private static Texture2D BuildParticleSplatterAtlas512()
        {
            const int size = 512;
            const int tileSize = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
            var pixels = new Color32[size * size];

            for (int y = 0; y < size; y++)
            {
                int rowOffset = y * size;
                int tileRowFromTop = 3 - (y / tileSize);
                int localY = y % tileSize;

                for (int x = 0; x < size; x++)
                {
                    int tileCol = x / tileSize;
                    int tileIndex = tileRowFromTop * 4 + tileCol;
                    int localX = x % tileSize;

                    float nx = ((localX + 0.5f) / tileSize) * 2f - 1f;
                    float ny = ((localY + 0.5f) / tileSize) * 2f - 1f;

                    EvaluateParticleTilePixel(tileIndex, nx, ny, out float alpha, out float tone01);
                    Color c = Color.Lerp(CoreBurgundy, EdgeArterial, tone01);
                    pixels[rowOffset + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f), 0, 255));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return tex;
        }

        private static void EvaluateFloorTilePixel(int tileIndex, float nx, float ny, out float alpha, out float tone01)
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            float ang = Mathf.Atan2(ny, nx);

            if (r > 0.94f)
            {
                alpha = 0f;
                tone01 = 0.5f;
                return;
            }

            float shapeMask = 0f;
            float coreDist = r;

            switch (tileIndex)
            {
                case 0: // Tile 0 (TL): Asymmetric SurrounDead organic main pool + crisp offset drops
                {
                    float ox = nx - 0.06f;
                    float oy = ny + 0.04f;
                    float r0 = Mathf.Sqrt(ox * ox + oy * oy);
                    float a0 = Mathf.Atan2(oy, ox);
                    float mainRadius = 0.52f
                        + 0.13f * Mathf.Cos(a0 * 2f - 0.6f)
                        + 0.09f * Mathf.Sin(a0 * 3f + 1.4f)
                        + 0.06f * Mathf.Cos(a0 * 5f - 2.1f)
                        + 0.03f * Mathf.Sin(a0 * 8f + 0.7f);
                    shapeMask = SoftShape(r0, mainRadius, 0.018f);
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, 0.62f, 0.36f, 0.085f, 0.016f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, -0.58f, 0.28f, 0.065f, 0.016f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, 0.34f, -0.66f, 0.072f, 0.016f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, -0.42f, -0.58f, 0.050f, 0.015f));
                    coreDist = r0 / Mathf.Max(0.2f, mainRadius);
                    break;
                }
                case 1: // Tile 1 (TR): Directional asymmetric wall/exit splatter streaks
                {
                    float ox = nx + 0.12f;
                    float oy = ny + 0.10f;
                    float r0 = Mathf.Sqrt(ox * ox + oy * oy);
                    float a0 = Mathf.Atan2(oy, ox);
                    float coreRad = 0.28f + 0.06f * Mathf.Sin(a0 * 3f + 0.9f) + 0.04f * Mathf.Cos(a0 * 5f);
                    float streak = SoftShape(r0, coreRad, 0.018f);
                    streak = Mathf.Max(streak, SoftRotatedEllipse(nx - 0.22f, ny - 0.14f, 0.42f, 0.070f, 0.62f, 0.020f));
                    streak = Mathf.Max(streak, SoftRotatedEllipse(nx - 0.08f, ny - 0.30f, 0.34f, 0.052f, 1.04f, 0.018f));
                    streak = Mathf.Max(streak, SoftRotatedEllipse(nx - 0.34f, ny + 0.04f, 0.32f, 0.055f, 0.18f, 0.018f));
                    streak = Mathf.Max(streak, SoftRotatedEllipse(nx - 0.26f, ny + 0.24f, 0.22f, 0.042f, -0.35f, 0.018f));
                    streak = Mathf.Max(streak, SoftCircle(nx, ny, 0.64f, 0.48f, 0.052f, 0.016f));
                    streak = Mathf.Max(streak, SoftCircle(nx, ny, 0.56f, -0.18f, 0.045f, 0.016f));
                    streak = Mathf.Max(streak, SoftCircle(nx, ny, -0.38f, -0.34f, 0.075f, 0.016f));
                    shapeMask = streak;
                    coreDist = Mathf.Clamp01(r0 / 0.72f);
                    break;
                }
                case 2: // Tile 2 (BL): Irregular stylized droplet cluster (non-circular organic blobs)
                {
                    shapeMask = SoftRotatedEllipse(nx + 0.10f, ny - 0.08f, 0.24f, 0.19f, 0.42f, 0.020f);
                    shapeMask = Mathf.Max(shapeMask, SoftRotatedEllipse(nx - 0.32f, ny - 0.24f, 0.16f, 0.12f, -0.7f, 0.018f));
                    shapeMask = Mathf.Max(shapeMask, SoftRotatedEllipse(nx + 0.38f, ny + 0.24f, 0.15f, 0.11f, 0.85f, 0.018f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, 0.24f, -0.34f, 0.105f, 0.016f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, -0.48f, 0.36f, 0.082f, 0.016f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, 0.54f, -0.06f, 0.068f, 0.016f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, -0.02f, 0.54f, 0.062f, 0.016f));
                    coreDist = Mathf.Clamp01(r / 0.58f);
                    break;
                }
                case 3: // Tile 3 (BR): Jagged asymmetric burst puddle (crits/headshots)
                default:
                {
                    float ox = nx + 0.05f;
                    float oy = ny - 0.05f;
                    float r0 = Mathf.Sqrt(ox * ox + oy * oy);
                    float a0 = Mathf.Atan2(oy, ox);
                    float burstRadius = 0.46f
                        + 0.15f * Mathf.Sin(a0 * 2f + 1.1f)
                        + 0.11f * Mathf.Cos(a0 * 3f - 0.7f)
                        + 0.07f * Mathf.Sin(a0 * 5f + 2.4f)
                        + 0.04f * Mathf.Cos(a0 * 7f - 1.5f);
                    shapeMask = SoftShape(r0, burstRadius, 0.018f);
                    shapeMask = Mathf.Max(shapeMask, SoftRotatedEllipse(nx - 0.46f, ny - 0.28f, 0.22f, 0.052f, 0.55f, 0.018f));
                    shapeMask = Mathf.Max(shapeMask, SoftRotatedEllipse(nx + 0.48f, ny - 0.22f, 0.20f, 0.048f, -0.48f, 0.018f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, -0.34f, -0.62f, 0.085f, 0.016f));
                    shapeMask = Mathf.Max(shapeMask, SoftCircle(nx, ny, 0.56f, -0.46f, 0.065f, 0.016f));
                    coreDist = r0 / Mathf.Max(0.2f, burstRadius);
                    break;
                }
            }

            float matteFade = 1f - 0.08f * Mathf.Clamp01(coreDist);
            alpha = shapeMask * matteFade * BorderFade(nx, ny, 0.90f, 0.97f);
            tone01 = GlslSmoothStep(0.15f, 0.85f, coreDist);
        }

        private static void EvaluateParticleTilePixel(int tileIndex, float nx, float ny, out float alpha, out float tone01)
        {
            float r = Mathf.Sqrt(nx * nx + ny * ny);
            float ang = Mathf.Atan2(ny, nx);
            float seedPhase = tileIndex * 1.93f;

            if (tileIndex >= 4 && tileIndex <= 7)
            {
                // Row 1: tapered directional streak droplets
                float stretch = SoftRotatedEllipse(nx, ny, 0.58f, 0.16f, (tileIndex - 5.5f) * 0.45f, 0.03f);
                stretch = Mathf.Max(stretch, SoftCircle(nx, ny, 0.34f, 0.12f, 0.09f, 0.025f));
                alpha = stretch * BorderFade(nx, ny, 0.86f, 0.97f);
                tone01 = Mathf.Clamp01(r * 0.85f);
                return;
            }

            // Rows 0, 2, 3: asymmetric irregular low-poly blood blobs & droplet clusters
            float ox = nx + Mathf.Cos(seedPhase) * 0.07f;
            float oy = ny + Mathf.Sin(seedPhase) * 0.07f;
            float r0 = Mathf.Sqrt(ox * ox + oy * oy);
            float a0 = Mathf.Atan2(oy, ox);
            float radius = 0.42f
                + 0.13f * Mathf.Sin(a0 * 2f + seedPhase)
                + 0.09f * Mathf.Cos(a0 * 3f - seedPhase * 1.3f)
                + 0.05f * Mathf.Sin(a0 * 5f + seedPhase * 0.7f);
            float mask = SoftShape(r0, radius, 0.03f);

            if ((tileIndex & 1) == 1)
            {
                mask = Mathf.Max(mask, SoftCircle(nx, ny, Mathf.Cos(seedPhase) * 0.50f, Mathf.Sin(seedPhase) * 0.50f, 0.13f, 0.025f));
                mask = Mathf.Max(mask, SoftCircle(nx, ny, -Mathf.Sin(seedPhase) * 0.44f, Mathf.Cos(seedPhase) * 0.44f, 0.10f, 0.025f));
            }

            alpha = mask * BorderFade(nx, ny, 0.86f, 0.97f);
            tone01 = GlslSmoothStep(0.15f, 0.85f, r0 / Mathf.Max(0.2f, radius));
        }

        private static float GlslSmoothStep(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float SoftShape(float dist, float radius, float feather)
        {
            return 1f - GlslSmoothStep(radius - feather, radius + feather, dist);
        }

        private static float SoftCircle(float x, float y, float cx, float cy, float radius, float feather)
        {
            float dx = x - cx;
            float dy = y - cy;
            return SoftShape(Mathf.Sqrt(dx * dx + dy * dy), radius, feather);
        }

        private static float SoftRotatedEllipse(float x, float y, float rx, float ry, float rotRad, float feather)
        {
            float c = Mathf.Cos(rotRad);
            float s = Mathf.Sin(rotRad);
            float lx = x * c + y * s;
            float ly = -x * s + y * c;
            float normDist = Mathf.Sqrt((lx / rx) * (lx / rx) + (ly / ry) * (ly / ry));
            return 1f - GlslSmoothStep(1.0f - feather, 1.0f + feather, normDist);
        }

        private static float BorderFade(float nx, float ny, float start, float end)
        {
            float maxCoord = Mathf.Max(Mathf.Abs(nx), Mathf.Abs(ny));
            return 1f - GlslSmoothStep(start, end, maxCoord);
        }
    }
}
