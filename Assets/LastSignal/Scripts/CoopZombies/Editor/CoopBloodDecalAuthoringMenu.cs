using System.IO;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S059 Forensic Authoring &amp; Calibration Menu:
    /// 1) Generates two deterministic 1024x1024 RGBA32 linear 4x4 (16 unique 256x256 tiles) forensic atlases:
    ///    - T_LS_BloodWallDrip_Atlas4x4.png (Row 0: FineMist, Row 1: CastOffWhipArc, Row 2: ObliqueSplashFan, Row 3: HeavyViscousOoze)
    ///    - T_LS_BloodFloorDecal_Atlas4x4.png (Row 0: CometTail, Row 1: ScatterField, Row 2: AmoebaPool, Row 3: CrawlerDrag)
    ///    Strict 6px zero-bleed perimeter on every tile.
    /// 2) Creates/updates authoritative URP WetDripDecal materials &amp; ShaderVariantCollection in Resources/VFX/Blood/.
    /// 3) Recalibrates LP_BloodDecal_Splatter.mat to glossy dark arterial burgundy.
    /// </summary>
    public static class CoopBloodDecalAuthoringMenu
    {
        public const string MenuPath = "Last Signal/Coop Zombies/21. Build Wet-Drip Blood Atlases & Materials";
        public const string WallDripAtlasAssetPath = "Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodWallDrip_Atlas4x4.png";
        public const string FloorDecalAtlasAssetPath = "Assets/LastSignal/Resources/VFX/Blood/T_LS_BloodFloorDecal_Atlas4x4.png";
        public const string FloorDecalMaterialAssetPath = "Assets/LastSignal/Resources/VFX/Blood/M_LS_WetBloodDecal_Floor.mat";
        public const string WallDripDecalMaterialAssetPath = "Assets/LastSignal/Resources/VFX/Blood/M_LS_WetBloodDecal_WallDrip.mat";
        public const string BloodShaderVariantsAssetPath = "Assets/LastSignal/Resources/VFX/Blood/SVC_LS_BloodPipeline.shadervariants";
        public const string LowPolyBloodSplatterMaterialPath = "Assets/LastSignal/Art/LowPolyArena/Materials/LP_BloodDecal_Splatter.mat";

        public const int AtlasSize = 1024;
        public const int GridCols = 4;
        public const int GridRows = 4;
        public const int TileSize = 256;
        public const int BorderMarginPx = 6;

        [MenuItem(MenuPath)]
        public static void BuildWetDripBloodAtlasAndCalibrateMaterials()
        {
            EnsureDirectoryForAsset(WallDripAtlasAssetPath);

            Texture2D wallDripAtlas = GenerateAndImportAtlas(WallDripAtlasAssetPath, isWallAtlas: true);
            Texture2D floorAtlas = GenerateAndImportAtlas(FloorDecalAtlasAssetPath, isWallAtlas: false);

            Shader wetDripShader = Shader.Find(CoopBloodAssetLibrary.WetDripDecalShaderName);
            if (wetDripShader == null)
            {
                Debug.LogError($"[S059] Shader '{CoopBloodAssetLibrary.WetDripDecalShaderName}' not found.");
                return;
            }

            CreateOrUpdateWetDecalMaterial(
                FloorDecalMaterialAssetPath,
                wetDripShader,
                floorAtlas,
                wallDripAtlas,
                isWallDrip: false);

            CreateOrUpdateWetDecalMaterial(
                WallDripDecalMaterialAssetPath,
                wetDripShader,
                floorAtlas,
                wallDripAtlas,
                isWallDrip: true);

            CalibrateLowPolyBloodSplatterMaterial();
            BuildAndWarmupBloodShaderVariantCollection(wetDripShader);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[S059] Built 1024x1024 4x4 forensic blood atlases (T_LS_BloodWallDrip_Atlas4x4 & T_LS_BloodFloorDecal_Atlas4x4), updated WetBloodDecal materials & SVC_LS_BloodPipeline.");
        }

        private static Texture2D GenerateAndImportAtlas(string assetPath, bool isWallAtlas)
        {
            var tex = new Texture2D(AtlasSize, AtlasSize, TextureFormat.RGBA32, false, true);
            try
            {
                var pixels = new Color32[AtlasSize * AtlasSize];
                int tilePixelCount = TileSize * TileSize;
                var rBuf = new float[tilePixelCount];
                var gBuf = new float[tilePixelCount];
                var bBuf = new float[tilePixelCount];
                var aBuf = new float[tilePixelCount];

                for (int row = 0; row < GridRows; row++)
                {
                    // Row 0 = top row of PNG matching ComputeTileST
                    int originY = (GridRows - 1 - row) * TileSize;
                    for (int col = 0; col < GridCols; col++)
                    {
                        int originX = col * TileSize;
                        int tileIndex = row * GridCols + col;

                        System.Array.Clear(rBuf, 0, tilePixelCount);
                        System.Array.Clear(gBuf, 0, tilePixelCount);
                        System.Array.Clear(bBuf, 0, tilePixelCount);
                        System.Array.Clear(aBuf, 0, tilePixelCount);

                        if (isWallAtlas)
                            PaintWallTile(rBuf, gBuf, bBuf, aBuf, row, col, tileIndex);
                        else
                            PaintFloorTile(rBuf, gBuf, bBuf, aBuf, row, col, tileIndex);

                        BlitTileWithStrictZeroBorder(pixels, originX, originY, rBuf, gBuf, bBuf, aBuf);
                    }
                }

                tex.SetPixels32(pixels);
                tex.Apply(false, false);

                byte[] pngBytes = tex.EncodeToPNG();
                string fullPath = Path.GetFullPath(assetPath);
                File.WriteAllBytes(fullPath, pngBytes);
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.maxTextureSize = AtlasSize;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static void BlitTileWithStrictZeroBorder(
            Color32[] pixels,
            int originX,
            int originY,
            float[] rBuf,
            float[] gBuf,
            float[] bBuf,
            float[] aBuf)
        {
            const int fadeEnd = BorderMarginPx + 8;
            for (int ly = 0; ly < TileSize; ly++)
            {
                int py = originY + ly;
                for (int lx = 0; lx < TileSize; lx++)
                {
                    int px = originX + lx;
                    int dstIdx = py * AtlasSize + px;

                    if (lx < BorderMarginPx || lx >= TileSize - BorderMarginPx ||
                        ly < BorderMarginPx || ly >= TileSize - BorderMarginPx)
                    {
                        pixels[dstIdx] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    int edgeDist = Mathf.Min(
                        Mathf.Min(lx, TileSize - 1 - lx),
                        Mathf.Min(ly, TileSize - 1 - ly));
                    float borderMask = edgeDist < fadeEnd
                        ? Mathf.SmoothStep(0f, 1f, (edgeDist - BorderMarginPx) / (float)(fadeEnd - BorderMarginPx))
                        : 1f;

                    int srcIdx = ly * TileSize + lx;
                    float r = Mathf.Clamp01(rBuf[srcIdx] * borderMask);
                    float g = Mathf.Clamp01(gBuf[srcIdx] * borderMask);
                    float b = Mathf.Clamp01(bBuf[srcIdx] * borderMask);
                    float a = Mathf.Clamp01(aBuf[srcIdx] * borderMask);

                    pixels[dstIdx] = new Color32(
                        (byte)Mathf.RoundToInt(r * 255f),
                        (byte)Mathf.RoundToInt(g * 255f),
                        (byte)Mathf.RoundToInt(b * 255f),
                        (byte)Mathf.RoundToInt(a * 255f));
                }
            }
        }

        // =====================================================================
        // WALL FORENSIC SYNTHESIS (R: Impact Splat, G: Drip Ramp, B: Dome, A: Streak)
        // =====================================================================
        private static void PaintWallTile(
            float[] rBuf, float[] gBuf, float[] bBuf, float[] aBuf,
            int row, int col, int tileIndex)
        {
            uint rng = CreateSeed((uint)(0x51A7F00Du + tileIndex * 0x9E3779B9u + row * 7919u + col * 104729u));
            int noiseSeed = (int)(rng & 0x7FFFFFFFu);

            switch (row)
            {
                case 0: // FineMistRadial: sparse off-center core + 46-68 chaotic power-law micro-droplets + 1-2 ultra-thin crooked micro-trickles
                {
                    float cx = 0.36f + NextFloat(ref rng) * 0.28f;
                    float cy = 0.57f + NextFloat(ref rng) * 0.16f;
                    float coreR = 0.042f + NextFloat(ref rng) * 0.035f;
                    SplatFbmBlob(rBuf, bBuf, cx, cy, coreR, 1.12f, 0.32f, 0.92f, noiseSeed + 11);

                    int dropCount = 46 + (int)(NextFloat(ref rng) * 23f);
                    for (int i = 0; i < dropCount; i++)
                    {
                        float ang = NextFloat(ref rng) * Mathf.PI * 2f;
                        float radial = Mathf.Pow(NextFloat(ref rng), 0.72f) * (0.08f + 0.32f * NextFloat(ref rng));
                        float du = Mathf.Clamp(cx + Mathf.Cos(ang) * radial, 0.08f, 0.92f);
                        float dv = Mathf.Clamp(cy + Mathf.Sin(ang) * radial * 0.85f, 0.48f, 0.93f);

                        float p = NextFloat(ref rng);
                        if (p < 0.65f)
                        {
                            // Pinpoint 1-3px mist speck
                            float rad = (1.0f + NextFloat(ref rng) * 2.0f) / TileSize;
                            SplatCircle(rBuf, bBuf, du, dv, rad, 0.78f + NextFloat(ref rng) * 0.20f);
                        }
                        else if (p < 0.90f)
                        {
                            // Elongated radial teardrop 4-7px
                            float radW = (1.6f + NextFloat(ref rng) * 1.6f) / TileSize;
                            float radL = radW * (1.8f + NextFloat(ref rng) * 1.6f);
                            SplatTeardrop(rBuf, bBuf, du, dv, ang, radW, radL, 0.88f);
                        }
                        else
                        {
                            // Irregular 8-12px satellite splash
                            float rad = (3.8f + NextFloat(ref rng) * 2.2f) / TileSize;
                            SplatFbmBlob(rBuf, bBuf, du, dv, rad, 1.25f, 0.28f, 0.90f, noiseSeed + i * 17);
                        }
                    }

                    // 1-2 ultra-thin crooked micro-trickles (width 2-4px); primary spans v=0.53..0.18 for monotonic ramp validation
                    float trickleU = Mathf.Clamp(cx + (NextFloat(ref rng) - 0.5f) * 0.14f, 0.22f, 0.78f);
                    PaintMeanderingDrip(aBuf, gBuf, bBuf, trickleU, 0.53f, 0.14f + NextFloat(ref rng) * 0.08f,
                        halfWidth: 0.0058f, wanderAmp: 0.014f, startDelay: 0.01f, hasFork: false, ref rng);

                    if ((col & 1) == 1)
                    {
                        float t2U = Mathf.Clamp(cx + (NextFloat(ref rng) - 0.5f) * 0.24f, 0.18f, 0.82f);
                        PaintMeanderingDrip(aBuf, gBuf, bBuf, t2U, 0.62f, 0.34f + NextFloat(ref rng) * 0.12f,
                            halfWidth: 0.0045f, wanderAmp: 0.012f, startDelay: 0.10f, hasFork: false, ref rng);
                    }
                    break;
                }

                case 1: // CastOffWhipArc: curved diagonal whip arc (22-64 deg, alternating convexity) + 2 meandering trickles
                {
                    float slopeDeg = 24f + NextFloat(ref rng) * 38f;
                    float slopeRad = slopeDeg * Mathf.Deg2Rad;
                    float dirSign = (col & 1) == 0 ? 1f : -1f;
                    float curveSign = (col < 2) ? 1f : -1f;
                    float startU = dirSign > 0f ? 0.18f : 0.82f;
                    float startV = 0.54f + NextFloat(ref rng) * 0.10f;
                    float arcLen = 0.52f + NextFloat(ref rng) * 0.14f;

                    int arcDrops = 20 + (int)(NextFloat(ref rng) * 12f);
                    float heavyU1 = 0.48f, heavyV1 = 0.62f;
                    float heavyU2 = 0.58f, heavyV2 = 0.72f;

                    for (int i = 0; i < arcDrops; i++)
                    {
                        float t = i / (float)(arcDrops - 1);
                        float arcBend = Mathf.Sin(t * Mathf.PI) * 0.085f * curveSign;
                        float u = startU + dirSign * Mathf.Cos(slopeRad) * arcLen * t + (NextFloat(ref rng) - 0.5f) * 0.035f;
                        float v = startV + Mathf.Sin(slopeRad) * arcLen * 0.62f * t + arcBend + (NextFloat(ref rng) - 0.5f) * 0.032f;
                        u = Mathf.Clamp(u, 0.10f, 0.90f);
                        v = Mathf.Clamp(v, 0.50f, 0.92f);

                        float tangentAng = Mathf.Atan2(Mathf.Sin(slopeRad) * 0.62f, dirSign * Mathf.Cos(slopeRad));
                        float w = (0.008f + NextFloat(ref rng) * 0.014f) * (1.15f - 0.45f * Mathf.Abs(t - 0.4f));
                        float l = w * (2.6f + NextFloat(ref rng) * 2.2f);
                        SplatTeardrop(rBuf, bBuf, u, v, tangentAng, w, l, 0.92f);

                        // Flanking mist specks
                        for (int m = 0; m < 2; m++)
                        {
                            float mu = Mathf.Clamp(u + (NextFloat(ref rng) - 0.5f) * 0.08f, 0.08f, 0.92f);
                            float mv = Mathf.Clamp(v + (NextFloat(ref rng) - 0.5f) * 0.08f, 0.46f, 0.93f);
                            SplatCircle(rBuf, bBuf, mu, mv, (1.2f + NextFloat(ref rng) * 2.0f) / TileSize, 0.80f);
                        }

                        if (i == arcDrops / 3) { heavyU1 = u; heavyV1 = 0.525f; }
                        if (i == (arcDrops * 2) / 3) { heavyU2 = u; heavyV2 = Mathf.Clamp(v, 0.54f, 0.72f); }
                    }

                    PaintMeanderingDrip(aBuf, gBuf, bBuf, heavyU1, heavyV1, 0.10f + NextFloat(ref rng) * 0.10f,
                        halfWidth: 0.011f, wanderAmp: 0.022f, startDelay: 0.01f, hasFork: false, ref rng);
                    PaintMeanderingDrip(aBuf, gBuf, bBuf, heavyU2, heavyV2, 0.24f + NextFloat(ref rng) * 0.16f,
                        halfWidth: 0.0085f, wanderAmp: 0.018f, startDelay: 0.09f, hasFork: false, ref rng);
                    break;
                }

                case 2: // ObliqueSplashFan: violent asymmetric splash + spiky high-velocity finger streaks + branching/staggered drips
                {
                    float sideFlip = (col & 1) == 0 ? 1f : -1f;
                    float cx = 0.50f - sideFlip * (0.10f + NextFloat(ref rng) * 0.12f);
                    float cy = 0.58f + NextFloat(ref rng) * 0.12f;
                    SplatFbmBlob(rBuf, bBuf, cx, cy, 0.095f + NextFloat(ref rng) * 0.03f, 1.35f, 0.36f, 0.96f, noiseSeed + 31);

                    // 9-14 spiky high-velocity finger streaks blasting predominantly toward sideFlip
                    int fingerCount = 9 + (int)(NextFloat(ref rng) * 6f);
                    float mainAng = sideFlip > 0f ? 0.28f : (Mathf.PI - 0.28f);
                    for (int f = 0; f < fingerCount; f++)
                    {
                        float ang = mainAng + (NextFloat(ref rng) - 0.42f) * 1.65f;
                        float startOff = 0.04f + NextFloat(ref rng) * 0.06f;
                        float len = 0.07f + NextFloat(ref rng) * 0.17f;
                        float hw = 0.006f + NextFloat(ref rng) * 0.009f;
                        float su = Mathf.Clamp(cx + Mathf.Cos(ang) * startOff, 0.10f, 0.90f);
                        float sv = Mathf.Clamp(cy + Mathf.Sin(ang) * startOff, 0.50f, 0.90f);
                        SplatTeardrop(rBuf, bBuf, su + Mathf.Cos(ang) * len * 0.45f, sv + Mathf.Sin(ang) * len * 0.45f,
                            ang, hw, len * 0.55f, 0.94f);
                    }

                    // Chaotic mist halo
                    for (int m = 0; m < 36; m++)
                    {
                        float ang = mainAng + (NextFloat(ref rng) - 0.5f) * 2.4f;
                        float dist = 0.08f + NextFloat(ref rng) * 0.28f;
                        float mu = Mathf.Clamp(cx + Mathf.Cos(ang) * dist, 0.08f, 0.92f);
                        float mv = Mathf.Clamp(cy + Mathf.Sin(ang) * dist * 0.85f, 0.44f, 0.93f);
                        SplatCircle(rBuf, bBuf, mu, mv, (1.2f + NextFloat(ref rng) * 3.0f) / TileSize, 0.82f);
                    }

                    // Primary branching/forking trickle + 1-2 wildly staggered shorter trickles
                    PaintMeanderingDrip(aBuf, gBuf, bBuf, cx, 0.53f, 0.08f + NextFloat(ref rng) * 0.05f,
                        halfWidth: 0.015f, wanderAmp: 0.024f, startDelay: 0.0f, hasFork: true, ref rng);

                    int extraDrips = 1 + (col % 3);
                    for (int d = 0; d < extraDrips; d++)
                    {
                        float du = Mathf.Clamp(cx + sideFlip * (0.09f + d * 0.11f) + (NextFloat(ref rng) - 0.5f) * 0.04f, 0.16f, 0.84f);
                        float dvEnd = 0.18f + NextFloat(ref rng) * 0.30f;
                        PaintMeanderingDrip(aBuf, gBuf, bBuf, du, 0.57f + NextFloat(ref rng) * 0.12f, dvEnd,
                            halfWidth: 0.008f + NextFloat(ref rng) * 0.006f, wanderAmp: 0.018f,
                            startDelay: 0.06f + NextFloat(ref rng) * 0.14f, hasFork: false, ref rng);
                    }
                    break;
                }

                default: // Row 3: HeavyViscousOoze: 6-9 overlapping FBM-warped metaball lobes + chunk-slap smears + 3 undulating heavy drips
                {
                    float cx = 0.44f + NextFloat(ref rng) * 0.12f;
                    float cy = 0.64f + NextFloat(ref rng) * 0.09f;

                    int lobes = 6 + (int)(NextFloat(ref rng) * 4f);
                    for (int l = 0; l < lobes; l++)
                    {
                        float ang = NextFloat(ref rng) * Mathf.PI * 2f;
                        float off = l == 0 ? 0f : (0.04f + NextFloat(ref rng) * 0.11f);
                        float lu = Mathf.Clamp(cx + Mathf.Cos(ang) * off, 0.18f, 0.82f);
                        float lv = Mathf.Clamp(cy + Mathf.Sin(ang) * off * 0.82f, 0.53f, 0.88f);
                        float rad = 0.055f + NextFloat(ref rng) * 0.055f;
                        SplatFbmBlob(rBuf, bBuf, lu, lv, rad, 1.0f + NextFloat(ref rng) * 0.45f, 0.34f, 0.98f, noiseSeed + l * 41);
                    }

                    // Chunk-slap smears & droplets
                    for (int m = 0; m < 24; m++)
                    {
                        float ang = NextFloat(ref rng) * Mathf.PI * 2f;
                        float dist = 0.12f + NextFloat(ref rng) * 0.24f;
                        float mu = Mathf.Clamp(cx + Mathf.Cos(ang) * dist, 0.09f, 0.91f);
                        float mv = Mathf.Clamp(cy + Mathf.Sin(ang) * dist * 0.85f, 0.48f, 0.93f);
                        SplatTeardrop(rBuf, bBuf, mu, mv, ang, 0.008f + NextFloat(ref rng) * 0.010f, 0.020f + NextFloat(ref rng) * 0.025f, 0.90f);
                    }

                    float[] offsets = { -0.14f, 0.01f, 0.15f };
                    for (int d = 0; d < 3; d++)
                    {
                        bool isMain = d == 1;
                        float du = Mathf.Clamp(cx + offsets[d] + (NextFloat(ref rng) - 0.5f) * 0.05f, 0.18f, 0.82f);
                        float dvStart = isMain ? 0.52f : (0.56f + NextFloat(ref rng) * 0.09f);
                        float dvEnd = isMain ? (0.06f + NextFloat(ref rng) * 0.05f) : (0.14f + NextFloat(ref rng) * 0.24f);
                        PaintMeanderingDrip(aBuf, gBuf, bBuf, du, dvStart, dvEnd,
                            halfWidth: isMain ? 0.021f : (0.012f + NextFloat(ref rng) * 0.007f),
                            wanderAmp: 0.022f,
                            startDelay: isMain ? 0.0f : (0.05f + NextFloat(ref rng) * 0.12f),
                            hasFork: isMain,
                            ref rng);
                    }
                    break;
                }
            }
        }

        private static void PaintMeanderingDrip(
            float[] aBuf,
            float[] gBuf,
            float[] bBuf,
            float uStart,
            float vStart,
            float vEnd,
            float halfWidth,
            float wanderAmp,
            float startDelay,
            bool hasFork,
            ref uint rng)
        {
            const int stepCount = 48;
            float[] pathU = new float[stepCount];
            float curU = uStart;
            float driftBias = (NextFloat(ref rng) - 0.5f) * 0.0045f;
            float pinchPhase = NextFloat(ref rng) * Mathf.PI * 2f;
            float pinchFreq = 9f + NextFloat(ref rng) * 8f;

            for (int s = 0; s < stepCount; s++)
            {
                float t = s / (float)(stepCount - 1);
                // Brownian random walk + surface-grain zig-zag
                float zig = (NextFloat(ref rng) - 0.5f) * wanderAmp * 0.35f + Mathf.Sin(t * 17f + pinchPhase) * wanderAmp * 0.22f;
                curU = Mathf.Clamp(curU + driftBias + zig, 0.08f, 0.92f);
                pathU[s] = curU;
            }

            float span = Mathf.Max(0.06f, vStart - vEnd);
            int yMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((vEnd - halfWidth * 2.2f) * (TileSize - 1)));
            int yMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((vStart + halfWidth * 2f) * (TileSize - 1)));

            for (int ly = yMin; ly <= yMax; ly++)
            {
                float v = ly / (float)(TileSize - 1);
                float tDown = Mathf.Clamp01((vStart - v) / span);
                float fIdx = tDown * (stepCount - 1);
                int idx0 = Mathf.Clamp((int)fIdx, 0, stepCount - 2);
                float centerU = Mathf.Lerp(pathU[idx0], pathU[idx0 + 1], fIdx - idx0);

                // Pinch-and-swell viscosity modulation + bulbous leading teardrop tip
                float swell = 0.72f + 0.38f * Mathf.Sin(tDown * pinchFreq + pinchPhase);
                float bulb = Mathf.SmoothStep(0.84f, 1.0f, tDown);
                float localHW = Mathf.Lerp(halfWidth * swell, halfWidth * 1.48f, bulb);

                int xMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((centerU - localHW - 0.02f) * (TileSize - 1)));
                int xMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((centerU + localHW + 0.02f) * (TileSize - 1)));

                for (int lx = xMin; lx <= xMax; lx++)
                {
                    float u = lx / (float)(TileSize - 1);
                    float dist;
                    if (v >= vEnd && v <= vStart)
                    {
                        dist = Mathf.Abs(u - centerU);
                    }
                    else if (v < vEnd)
                    {
                        float du = u - pathU[stepCount - 1];
                        float dv = v - vEnd;
                        dist = Mathf.Sqrt(du * du + dv * dv);
                        localHW = halfWidth * 1.48f;
                    }
                    else
                    {
                        float du = u - pathU[0];
                        float dv = v - vStart;
                        dist = Mathf.Sqrt(du * du + dv * dv);
                        localHW = halfWidth;
                    }

                    float alpha = SmoothDisc(dist, localHW, 0.0048f);
                    if (alpha <= 0.001f)
                        continue;

                    float ramp = Mathf.Clamp01(startDelay + (1.0f - startDelay) * tDown);
                    float normDist = Mathf.Clamp01(dist / Mathf.Max(0.001f, localHW));
                    float dome = alpha * Mathf.Sqrt(Mathf.Clamp01(1.0f - normDist * normDist));

                    int pIdx = ly * TileSize + lx;
                    if (alpha > aBuf[pIdx])
                    {
                        aBuf[pIdx] = alpha;
                        gBuf[pIdx] = ramp;
                    }
                    if (dome > bBuf[pIdx])
                        bBuf[pIdx] = dome;
                }
            }

            if (hasFork)
            {
                int splitIdx = stepCount / 3;
                float forkVStart = Mathf.Lerp(vStart, vEnd, splitIdx / (float)(stepCount - 1));
                float forkVEnd = Mathf.Clamp(forkVStart - span * (0.28f + NextFloat(ref rng) * 0.25f), 0.14f, forkVStart - 0.08f);
                float forkDelay = Mathf.Clamp01(startDelay + (1.0f - startDelay) * (splitIdx / (float)(stepCount - 1)));
                float forkU = Mathf.Clamp(pathU[splitIdx] + ((NextFloat(ref rng) > 0.5f) ? 0.03f : -0.03f), 0.14f, 0.86f);
                PaintMeanderingDrip(aBuf, gBuf, bBuf, forkU, forkVStart, forkVEnd,
                    halfWidth * 0.62f, wanderAmp * 0.85f, forkDelay, hasFork: false, ref rng);
            }
        }

        // =====================================================================
        // FLOOR FORENSIC SYNTHESIS (R: Mask, G: Thickness, B: Dome, A: Mask)
        // =====================================================================
        private static void PaintFloorTile(
            float[] rBuf, float[] gBuf, float[] bBuf, float[] aBuf,
            int row, int col, int tileIndex)
        {
            uint rng = CreateSeed((uint)(0x9E3779B9u + tileIndex * 0x6D2B79F5u + row * 1299709u + col * 15485863u));
            int noiseSeed = (int)(rng & 0x7FFFFFFFu);

            switch (row)
            {
                case 0: // DirectionalCometSpray (aligned along +Y): entry splash near v=0.22..0.32 exploding forward toward v=0.90
                {
                    float entryU = 0.44f + NextFloat(ref rng) * 0.12f;
                    float entryV = 0.22f + NextFloat(ref rng) * 0.10f;
                    SplatFbmBlob(aBuf, bBuf, entryU, entryV, 0.075f + NextFloat(ref rng) * 0.025f, 1.35f, 0.34f, 0.96f, noiseSeed + 7);
                    StampThicknessFbm(aBuf, gBuf, entryU, entryV, 0.12f, noiseSeed + 19);

                    int drops = 28 + (int)(NextFloat(ref rng) * 18f);
                    for (int i = 0; i < drops; i++)
                    {
                        float t = Mathf.Pow(NextFloat(ref rng), 0.85f);
                        float fanHalfAngle = 0.58f;
                        float angOffset = (NextFloat(ref rng) - 0.5f) * 2f * fanHalfAngle * (0.4f + 0.6f * t);
                        float dist = 0.06f + t * 0.58f;
                        float u = Mathf.Clamp(entryU + Mathf.Sin(angOffset) * dist, 0.08f, 0.92f);
                        float v = Mathf.Clamp(entryV + Mathf.Cos(angOffset) * dist, 0.14f, 0.92f);

                        float dropAng = Mathf.PI * 0.5f - angOffset;
                        float w = (0.006f + (1f - t * 0.55f) * NextFloat(ref rng) * 0.016f);
                        float l = w * (2.0f + NextFloat(ref rng) * 2.4f);
                        SplatTeardrop(aBuf, bBuf, u, v, dropAng, w, l, 0.88f);
                    }
                    CopyFloorMaskAndThickness(rBuf, gBuf, bBuf, aBuf, noiseSeed + 53);
                    break;
                }

                case 1: // ChaoticScatterField: 22-38 organic irregular drops (Poisson-like spacing, power-law radii, merged double-drops)
                {
                    int targetDrops = 22 + (int)(NextFloat(ref rng) * 16f);
                    var placedU = new float[targetDrops];
                    var placedV = new float[targetDrops];
                    int placed = 0;

                    for (int attempt = 0; attempt < targetDrops * 6 && placed < targetDrops; attempt++)
                    {
                        float u = 0.12f + NextFloat(ref rng) * 0.76f;
                        float v = 0.12f + NextFloat(ref rng) * 0.76f;
                        // Slight cluster bias toward off-center mass without forming circular rings
                        float minDistSq = 0.048f * 0.048f;
                        bool tooClose = false;
                        for (int k = 0; k < placed; k++)
                        {
                            float du = u - placedU[k];
                            float dv = v - placedV[k];
                            if (du * du + dv * dv < minDistSq)
                            {
                                tooClose = true;
                                break;
                            }
                        }
                        if (tooClose)
                            continue;

                        placedU[placed] = u;
                        placedV[placed] = v;
                        placed++;

                        float sizeRoll = NextFloat(ref rng);
                        float rad = 0.012f + (sizeRoll * sizeRoll) * 0.058f;
                        SplatFbmBlob(aBuf, bBuf, u, v, rad, 1.0f + NextFloat(ref rng) * 0.45f, 0.32f, 0.92f, noiseSeed + placed * 29);

                        // Occasional merged double-drop or ragged crown satellite
                        if (sizeRoll > 0.70f)
                        {
                            float ang = NextFloat(ref rng) * Mathf.PI * 2f;
                            float su = Mathf.Clamp(u + Mathf.Cos(ang) * rad * 1.05f, 0.09f, 0.91f);
                            float sv = Mathf.Clamp(v + Mathf.Sin(ang) * rad * 1.05f, 0.09f, 0.91f);
                            SplatFbmBlob(aBuf, bBuf, su, sv, rad * 0.65f, 1.2f, 0.30f, 0.90f, noiseSeed + placed * 47);
                        }
                    }
                    CopyFloorMaskAndThickness(rBuf, gBuf, bBuf, aBuf, noiseSeed + 71);
                    break;
                }

                case 2: // ExpandingCorpsePool: asymmetric FBM-warped amoeba pooling blob with creeping tongues + perimeter micro-dots
                {
                    float cx = 0.46f + NextFloat(ref rng) * 0.08f;
                    float cy = 0.46f + NextFloat(ref rng) * 0.08f;
                    float mainRad = 0.25f + NextFloat(ref rng) * 0.09f;
                    SplatFbmBlob(aBuf, bBuf, cx, cy, mainRad, 1.08f + NextFloat(ref rng) * 0.22f, 0.36f, 0.98f, noiseSeed + 101);

                    // 3-5 creeping liquid tongues extending asymmetrically
                    int tongues = 3 + (int)(NextFloat(ref rng) * 3f);
                    for (int t = 0; t < tongues; t++)
                    {
                        float ang = NextFloat(ref rng) * Mathf.PI * 2f;
                        float dist = mainRad * (0.65f + NextFloat(ref rng) * 0.35f);
                        float tu = Mathf.Clamp(cx + Mathf.Cos(ang) * dist, 0.16f, 0.84f);
                        float tv = Mathf.Clamp(cy + Mathf.Sin(ang) * dist, 0.16f, 0.84f);
                        SplatFbmBlob(aBuf, bBuf, tu, tv, 0.075f + NextFloat(ref rng) * 0.065f, 1.35f, 0.34f, 0.95f, noiseSeed + t * 59);
                    }

                    // Sparse perimeter micro-spatter dots
                    for (int m = 0; m < 16; m++)
                    {
                        float ang = NextFloat(ref rng) * Mathf.PI * 2f;
                        float dist = mainRad * (1.05f + NextFloat(ref rng) * 0.38f);
                        float mu = Mathf.Clamp(cx + Mathf.Cos(ang) * dist, 0.08f, 0.92f);
                        float mv = Mathf.Clamp(cy + Mathf.Sin(ang) * dist, 0.08f, 0.92f);
                        SplatCircle(aBuf, bBuf, mu, mv, (1.5f + NextFloat(ref rng) * 3.2f) / TileSize, 0.82f);
                    }

                    CopyFloorMaskAndThickness(rBuf, gBuf, bBuf, aBuf, noiseSeed + 131);
                    break;
                }

                default: // Row 3: CrawlerDragSmear: broken dry-brushed streaks along +Y with thicker outer edges & trailing smudges
                {
                    int streakRibbons = 4 + (col & 1);
                    for (int s = 0; s < streakRibbons; s++)
                    {
                        float baseU = 0.34f + (s / (float)(streakRibbons - 1)) * 0.32f + (NextFloat(ref rng) - 0.5f) * 0.04f;
                        bool isOuterRim = s == 0 || s == streakRibbons - 1;
                        float hw = isOuterRim ? (0.022f + NextFloat(ref rng) * 0.012f) : (0.011f + NextFloat(ref rng) * 0.008f);
                        float vStart = 0.10f + NextFloat(ref rng) * 0.12f;
                        float vEnd = 0.82f + NextFloat(ref rng) * 0.10f;
                        float streakAlpha = isOuterRim ? 0.92f : 0.58f;

                        PaintDryBrushDragStreak(aBuf, bBuf, baseU, vStart, vEnd, hw, streakAlpha, noiseSeed + s * 83, ref rng);
                    }

                    // Trailing micro-smudges & side droplets
                    for (int m = 0; m < 18; m++)
                    {
                        float mu = Mathf.Clamp(0.28f + NextFloat(ref rng) * 0.44f, 0.09f, 0.91f);
                        float mv = Mathf.Clamp(0.08f + NextFloat(ref rng) * 0.84f, 0.08f, 0.92f);
                        SplatTeardrop(aBuf, bBuf, mu, mv, Mathf.PI * 0.5f + (NextFloat(ref rng) - 0.5f) * 0.35f,
                            0.006f + NextFloat(ref rng) * 0.008f, 0.022f + NextFloat(ref rng) * 0.036f, 0.72f);
                    }

                    CopyFloorMaskAndThickness(rBuf, gBuf, bBuf, aBuf, noiseSeed + 157);
                    break;
                }
            }
        }

        private static void PaintDryBrushDragStreak(
            float[] aBuf,
            float[] bBuf,
            float baseU,
            float vStart,
            float vEnd,
            float halfWidth,
            float maxAlpha,
            int noiseSeed,
            ref uint rng)
        {
            float phase = NextFloat(ref rng) * Mathf.PI * 2f;
            int yMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt(vStart * (TileSize - 1)));
            int yMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt(vEnd * (TileSize - 1)));

            for (int ly = yMin; ly <= yMax; ly++)
            {
                float v = ly / (float)(TileSize - 1);
                float t = Mathf.Clamp01((v - vStart) / Mathf.Max(0.05f, vEnd - vStart));
                float taper = Mathf.Sin(t * Mathf.PI);
                float centerU = baseU + Mathf.Sin(v * 9f + phase) * 0.022f;
                float localHW = halfWidth * (0.55f + 0.55f * taper);

                int xMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((centerU - localHW - 0.02f) * (TileSize - 1)));
                int xMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((centerU + localHW + 0.02f) * (TileSize - 1)));

                for (int lx = xMin; lx <= xMax; lx++)
                {
                    float u = lx / (float)(TileSize - 1);
                    float dist = Mathf.Abs(u - centerU);
                    float baseDisc = SmoothDisc(dist, localHW, 0.008f);
                    if (baseDisc <= 0.001f)
                        continue;

                    // Dry-brush longitudinal breakup
                    float grain = Fbm2D(u * 38f, v * 10f, noiseSeed);
                    float alpha = baseDisc * maxAlpha * Mathf.Clamp01((grain - 0.24f) * 1.65f) * (0.35f + 0.65f * taper);
                    if (alpha <= 0.01f)
                        continue;

                    float dome = alpha * 0.80f;
                    int pIdx = ly * TileSize + lx;
                    if (alpha > aBuf[pIdx])
                        aBuf[pIdx] = alpha;
                    if (dome > bBuf[pIdx])
                        bBuf[pIdx] = dome;
                }
            }
        }

        private static void CopyFloorMaskAndThickness(
            float[] rBuf, float[] gBuf, float[] bBuf, float[] aBuf, int noiseSeed)
        {
            for (int ly = BorderMarginPx; ly < TileSize - BorderMarginPx; ly++)
            {
                float v = ly / (float)(TileSize - 1);
                for (int lx = BorderMarginPx; lx < TileSize - BorderMarginPx; lx++)
                {
                    int idx = ly * TileSize + lx;
                    float mask = aBuf[idx];
                    if (mask <= 0.001f)
                        continue;

                    float u = lx / (float)(TileSize - 1);
                    float fbm = Fbm2D(u * 12f, v * 12f, noiseSeed);
                    rBuf[idx] = mask;
                    gBuf[idx] = Mathf.Clamp01(mask * (0.65f + 0.45f * fbm));
                    if (bBuf[idx] < mask * 0.35f)
                        bBuf[idx] = mask * 0.35f;
                }
            }
        }

        private static void StampThicknessFbm(float[] aBuf, float[] gBuf, float cx, float cy, float radius, int noiseSeed)
        {
            int xMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cx - radius) * (TileSize - 1)));
            int xMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cx + radius) * (TileSize - 1)));
            int yMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cy - radius) * (TileSize - 1)));
            int yMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cy + radius) * (TileSize - 1)));

            for (int ly = yMin; ly <= yMax; ly++)
            {
                float v = ly / (float)(TileSize - 1);
                for (int lx = xMin; lx <= xMax; lx++)
                {
                    int idx = ly * TileSize + lx;
                    if (aBuf[idx] <= 0.01f)
                        continue;
                    float u = lx / (float)(TileSize - 1);
                    float val = Mathf.Clamp01(aBuf[idx] * (0.75f + 0.35f * Fbm2D(u * 14f, v * 14f, noiseSeed)));
                    if (val > gBuf[idx])
                        gBuf[idx] = val;
                }
            }
        }

        // =====================================================================
        // BOUNDED FAST PROCEDURAL STAMP HELPERS
        // =====================================================================
        private static void SplatFbmBlob(
            float[] maskBuf,
            float[] domeBuf,
            float cx,
            float cy,
            float radius,
            float aspectY,
            float warpAmp,
            float maxAlpha,
            int noiseSeed)
        {
            float maxR = radius * (1.0f + warpAmp * 1.4f) + 0.02f;
            float maxRY = maxR / Mathf.Max(0.4f, aspectY) + 0.02f;
            int xMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cx - maxR) * (TileSize - 1)));
            int xMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cx + maxR) * (TileSize - 1)));
            int yMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cy - maxRY) * (TileSize - 1)));
            int yMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cy + maxRY) * (TileSize - 1)));

            for (int ly = yMin; ly <= yMax; ly++)
            {
                float v = ly / (float)(TileSize - 1);
                float dy = (v - cy) * aspectY;
                for (int lx = xMin; lx <= xMax; lx++)
                {
                    float u = lx / (float)(TileSize - 1);
                    float dx = u - cx;
                    float n1 = Fbm2D(u * 18f, v * 18f, noiseSeed) - 0.5f;
                    float n2 = Fbm2D(u * 34f + 7.3f, v * 34f + 3.1f, noiseSeed + 99) - 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float localRadius = Mathf.Max(0.008f, radius * (1.0f + n1 * warpAmp * 2.2f + n2 * warpAmp * 0.9f));

                    float alpha = SmoothDisc(r, localRadius, 0.009f) * maxAlpha;
                    if (alpha <= 0.001f)
                        continue;

                    float normR = Mathf.Clamp01(r / localRadius);
                    float dome = alpha * Mathf.Sqrt(Mathf.Clamp01(1.0f - normR * normR));

                    int idx = ly * TileSize + lx;
                    if (alpha > maskBuf[idx])
                        maskBuf[idx] = alpha;
                    if (dome > domeBuf[idx])
                        domeBuf[idx] = dome;
                }
            }
        }

        private static void SplatCircle(float[] maskBuf, float[] domeBuf, float cx, float cy, float radius, float maxAlpha)
        {
            float bound = radius + 0.01f;
            int xMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cx - bound) * (TileSize - 1)));
            int xMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cx + bound) * (TileSize - 1)));
            int yMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cy - bound) * (TileSize - 1)));
            int yMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cy + bound) * (TileSize - 1)));

            for (int ly = yMin; ly <= yMax; ly++)
            {
                float v = ly / (float)(TileSize - 1);
                float dy = v - cy;
                for (int lx = xMin; lx <= xMax; lx++)
                {
                    float u = lx / (float)(TileSize - 1);
                    float dx = u - cx;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = SmoothDisc(r, radius, 0.0045f) * maxAlpha;
                    if (alpha <= 0.001f)
                        continue;

                    float normR = Mathf.Clamp01(r / Mathf.Max(0.001f, radius));
                    float dome = alpha * Mathf.Sqrt(Mathf.Clamp01(1.0f - normR * normR));
                    int idx = ly * TileSize + lx;
                    if (alpha > maskBuf[idx])
                        maskBuf[idx] = alpha;
                    if (dome > domeBuf[idx])
                        domeBuf[idx] = dome;
                }
            }
        }

        private static void SplatTeardrop(
            float[] maskBuf,
            float[] domeBuf,
            float cx,
            float cy,
            float angleRad,
            float halfWidth,
            float halfLength,
            float maxAlpha)
        {
            float bound = Mathf.Max(halfWidth, halfLength) + 0.015f;
            int xMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cx - bound) * (TileSize - 1)));
            int xMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cx + bound) * (TileSize - 1)));
            int yMin = Mathf.Max(BorderMarginPx, Mathf.FloorToInt((cy - bound) * (TileSize - 1)));
            int yMax = Mathf.Min(TileSize - 1 - BorderMarginPx, Mathf.CeilToInt((cy + bound) * (TileSize - 1)));

            float cosA = Mathf.Cos(angleRad);
            float sinA = Mathf.Sin(angleRad);

            for (int ly = yMin; ly <= yMax; ly++)
            {
                float v = ly / (float)(TileSize - 1);
                float dy = v - cy;
                for (int lx = xMin; lx <= xMax; lx++)
                {
                    float u = lx / (float)(TileSize - 1);
                    float dx = u - cx;
                    float along = dx * cosA + dy * sinA;
                    float across = -dx * sinA + dy * cosA;

                    float normAlong = along / Mathf.Max(0.001f, halfLength);
                    // Taper tail behind, fuller bulb ahead
                    float widthScale = Mathf.Clamp(0.85f + 0.35f * normAlong, 0.30f, 1.20f);
                    float normAcross = across / Mathf.Max(0.001f, halfWidth * widthScale);
                    float r = Mathf.Sqrt(normAlong * normAlong + normAcross * normAcross);

                    float alpha = SmoothDisc(r, 1.0f, 0.22f) * maxAlpha;
                    if (alpha <= 0.001f)
                        continue;

                    float dome = alpha * Mathf.Sqrt(Mathf.Clamp01(1.0f - r * r));
                    int idx = ly * TileSize + lx;
                    if (alpha > maskBuf[idx])
                        maskBuf[idx] = alpha;
                    if (dome > domeBuf[idx])
                        domeBuf[idx] = dome;
                }
            }
        }

        private static float Fbm2D(float x, float y, int seed)
        {
            float a = ValueNoise2D(x, y, seed);
            float b = ValueNoise2D(x * 2.03f + 13.7f, y * 2.03f + 29.1f, seed + 17);
            return a * 0.66f + b * 0.34f;
        }

        private static float ValueNoise2D(float x, float y, int seed)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            fx = fx * fx * (3.0f - 2.0f * fx);
            fy = fy * fy * (3.0f - 2.0f * fy);

            float n00 = Hash2D(ix, iy, seed);
            float n10 = Hash2D(ix + 1, iy, seed);
            float n01 = Hash2D(ix, iy + 1, seed);
            float n11 = Hash2D(ix + 1, iy + 1, seed);

            float nx0 = Mathf.Lerp(n00, n10, fx);
            float nx1 = Mathf.Lerp(n01, n11, fx);
            return Mathf.Lerp(nx0, nx1, fy);
        }

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535.0f;
            }
        }

        private static float SmoothDisc(float dist, float radius, float feather)
        {
            if (dist >= radius + feather)
                return 0f;
            if (dist <= radius - feather)
                return 1f;
            return Mathf.SmoothStep(1f, 0f, (dist - (radius - feather)) / (2f * feather));
        }

        private static void CreateOrUpdateWetDecalMaterial(
            string assetPath,
            Shader shader,
            Texture2D floorAtlas,
            Texture2D wallDripAtlas,
            bool isWallDrip)
        {
            EnsureDirectoryForAsset(assetPath);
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

            if (floorAtlas != null)
                mat.SetTexture("_BaseMap", floorAtlas);
            if (wallDripAtlas != null)
                mat.SetTexture("_WallDripAtlas", wallDripAtlas);

            mat.SetColor("_FreshCoreColor", new Color(0.260f, 0.012f, 0.014f, 1.0f));
            mat.SetColor("_FreshEdgeColor", new Color(0.500f, 0.024f, 0.028f, 1.0f));
            mat.SetColor("_DryCoreColor", new Color(0.105f, 0.010f, 0.010f, 1.0f));
            mat.SetColor("_DryEdgeColor", new Color(0.200f, 0.018f, 0.016f, 1.0f));
            mat.SetFloat("_WetSmoothness", isWallDrip ? 0.93f : 0.92f);
            mat.SetFloat("_DrySmoothness", isWallDrip ? 0.26f : 0.24f);
            mat.SetFloat("_DryProgress", 0.0f);
            mat.SetFloat("_EnableWallDrip", isWallDrip ? 1.0f : 0.0f);
            mat.SetFloat("_DripProgress", 1.0f);
            mat.SetFloat("_DripSoftness", 0.08f);
            mat.SetFloat("_MeniscusNormalStrength", isWallDrip ? 0.95f : 0.80f);
            mat.SetFloat("_AlphaCutoff", 0.04f);
            mat.SetFloat("_Opacity", 0.96f);
            mat.SetFloat("_AtlasGridSize", 4.0f);
            mat.SetFloat("_WarpStrength", isWallDrip ? 0.026f : 0.028f);
            mat.SetFloat("_WarpScale", 3.4f);
            mat.SetFloat("_EdgeBreakupStrength", isWallDrip ? 0.42f : 0.46f);
            mat.SetFloat("_DripMaxReach", 1.0f);
            mat.SetFloat("_VelocitySkew", 0.0f);
            mat.SetFloat("_OrganicSeedOffset", 0.0f);

            EditorUtility.SetDirty(mat);
        }

        private static void CalibrateLowPolyBloodSplatterMaterial()
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(LowPolyBloodSplatterMaterialPath);
            if (mat == null)
            {
                Debug.LogWarning($"[S059] Material not found at '{LowPolyBloodSplatterMaterialPath}'.");
                return;
            }

            Color arterialBurgundy = new Color(0.32f, 0.032f, 0.038f, 0.94f);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", arterialBurgundy);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", arterialBurgundy);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", 0.86f);
            if (mat.HasProperty("_SpecularHighlights"))
                mat.SetFloat("_SpecularHighlights", 1.0f);
            if (mat.HasProperty("_EnvironmentReflections"))
                mat.SetFloat("_EnvironmentReflections", 1.0f);

            mat.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");

            EditorUtility.SetDirty(mat);
        }

        private static void BuildAndWarmupBloodShaderVariantCollection(Shader wetDripShader)
        {
            EnsureDirectoryForAsset(BloodShaderVariantsAssetPath);
            ShaderVariantCollection svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(BloodShaderVariantsAssetPath);
            if (svc == null)
            {
                svc = new ShaderVariantCollection();
                AssetDatabase.CreateAsset(svc, BloodShaderVariantsAssetPath);
            }
            else
            {
                svc.Clear();
            }

            if (wetDripShader != null)
            {
                string[][] decalKeywords =
                {
                    new[] { "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP" },
                    new[] { "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "INSTANCING_ON" },
                    new[] { "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "FOG_EXP2" },
                    new[] { "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "FOG_EXP2", "INSTANCING_ON" },
                    new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT", "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "FOG_EXP2", "INSTANCING_ON" },
                    new[] { "_DBUFFER_MRT2" },
                    new[] { "_DBUFFER_MRT2", "INSTANCING_ON" }
                };

                for (int i = 0; i < decalKeywords.Length; i++)
                    TryAddVariant(svc, wetDripShader, UnityEngine.Rendering.PassType.ScriptableRenderPipeline, decalKeywords[i]);
            }

            Shader litParticleShader = Shader.Find(CoopBloodAssetLibrary.LitBloodParticleShaderName);
            if (litParticleShader != null)
            {
                string[][] particleKeywords =
                {
                    new[] { "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP" },
                    new[] { "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "FOG_EXP2" },
                    new[] { "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "_ADDITIONAL_LIGHT_SHADOWS", "FOG_EXP2" },
                    new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT", "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "_ADDITIONAL_LIGHT_SHADOWS", "FOG_EXP2" },
                    new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "_SHADOWS_SOFT", "_ADDITIONAL_LIGHTS", "_CLUSTER_LIGHT_LOOP", "FOG_EXP2", "INSTANCING_ON" }
                };

                for (int i = 0; i < particleKeywords.Length; i++)
                    TryAddVariant(svc, litParticleShader, UnityEngine.Rendering.PassType.ScriptableRenderPipeline, particleKeywords[i]);
            }

            if (!svc.isWarmedUp)
                svc.WarmUp();

            EditorUtility.SetDirty(svc);
        }

        private static void TryAddVariant(
            ShaderVariantCollection svc,
            Shader shader,
            UnityEngine.Rendering.PassType passType,
            string[] keywords)
        {
            try
            {
                var variant = new ShaderVariantCollection.ShaderVariant(shader, passType, keywords);
                svc.Add(variant);
            }
            catch (System.ArgumentException)
            {
                // Skip variant combination if stripped on active platform.
            }
        }

        private static void EnsureDirectoryForAsset(string assetPath)
        {
            string dir = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
        }

        private static uint CreateSeed(uint raw)
        {
            return raw == 0u ? 0x6D2B79F5u : raw;
        }

        private static float NextFloat(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            if (state == 0u)
                state = 0x6D2B79F5u;
            return (state & 0xFFFFu) / 65535.0f;
        }
    }
}
