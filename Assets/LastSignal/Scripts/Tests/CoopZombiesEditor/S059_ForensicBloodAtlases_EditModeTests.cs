using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Editor;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    public sealed class S059_ForensicBloodAtlases_EditModeTests
    {
        [Test]
        public void ForensicAtlases4x4_Are1024x1024_Have16DistinctTiles_AndZeroBleedBorders()
        {
            VerifyAtlas16DistinctTiles(CoopBloodDecalAuthoringMenu.WallDripAtlasAssetPath, "WallDripAtlas4x4");
            VerifyAtlas16DistinctTiles(CoopBloodDecalAuthoringMenu.FloorDecalAtlasAssetPath, "FloorDecalAtlas4x4");

            // Verify mirrored ComputeTileST keeps warped localUV [0.015..0.985] strictly inside its own cell.
            for (int tile = 0; tile < CoopBloodAssetLibrary.TotalTilesPerAtlas; tile++)
            {
                int col = tile % 4;
                int rowTop = tile / 4;
                float expectedMinX = col * 0.25f;
                float expectedMaxX = (col + 1) * 0.25f;
                float expectedMinY = (3 - rowTop) * 0.25f;
                float expectedMaxY = expectedMinY + 0.25f;

                for (int m = 0; m < 2; m++)
                {
                    bool mirrored = m == 1;
                    Vector4 st = CoopBloodAssetLibrary.ComputeTileST(tile, 4, 4, mirrored);
                    float uA = 0.015f * st.x + st.z;
                    float uB = 0.985f * st.x + st.z;
                    float vA = 0.015f * st.y + st.w;
                    float vB = 0.985f * st.y + st.w;

                    float minU = Mathf.Min(uA, uB);
                    float maxU = Mathf.Max(uA, uB);
                    Assert.GreaterOrEqual(minU, expectedMinX + 0.002f, $"Tile {tile} mirror={mirrored} leaked left border.");
                    Assert.LessOrEqual(maxU, expectedMaxX - 0.002f, $"Tile {tile} mirror={mirrored} leaked right border.");
                    Assert.GreaterOrEqual(vA, expectedMinY + 0.002f, $"Tile {tile} mirror={mirrored} leaked bottom border.");
                    Assert.LessOrEqual(vB, expectedMaxY - 0.002f, $"Tile {tile} mirror={mirrored} leaked top border.");
                }
            }
        }

        private static void VerifyAtlas16DistinctTiles(string assetPath, string label)
        {
            Texture2D assetTex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            Assert.IsNotNull(assetTex, $"{label} missing at '{assetPath}'.");
            Assert.AreEqual(1024, assetTex.width, $"{label} width must be 1024.");
            Assert.AreEqual(1024, assetTex.height, $"{label} height must be 1024.");

            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            Assert.IsNotNull(importer, $"{label} TextureImporter missing.");
            Assert.IsFalse(importer.sRGBTexture, $"{label} must be linear (sRGBTexture == false).");
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression, $"{label} must be uncompressed.");
            Assert.AreEqual(TextureWrapMode.Clamp, importer.wrapMode, $"{label} wrapMode must be Clamp.");
            Assert.AreEqual(FilterMode.Bilinear, importer.filterMode, $"{label} filterMode must be Bilinear.");

            byte[] pngBytes = File.ReadAllBytes(Path.GetFullPath(assetPath));
            var readableTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                Assert.IsTrue(readableTex.LoadImage(pngBytes, false), $"Failed to decode PNG for {label}.");
                Assert.AreEqual(1024, readableTex.width);
                Assert.AreEqual(1024, readableTex.height);

                Color32[] pixels = readableTex.GetPixels32();
                const int tileSize = 256;
                const int borderPx = 6;
                var tileChecksums = new HashSet<ulong>();

                for (int row = 0; row < 4; row++)
                {
                    for (int col = 0; col < 4; col++)
                    {
                        int ox = col * tileSize;
                        int oy = row * tileSize;
                        int nonEmptyPixels = 0;
                        ulong hash = 14695981039346656037UL;

                        for (int ly = 0; ly < tileSize; ly++)
                        {
                            for (int lx = 0; lx < tileSize; lx++)
                            {
                                Color32 c = pixels[(oy + ly) * 1024 + (ox + lx)];

                                if (lx < borderPx || lx >= tileSize - borderPx ||
                                    ly < borderPx || ly >= tileSize - borderPx)
                                {
                                    Assert.AreEqual(0, c.r, $"{label} tile ({col},{row}) border R != 0 at ({lx},{ly}).");
                                    Assert.AreEqual(0, c.g, $"{label} tile ({col},{row}) border G != 0 at ({lx},{ly}).");
                                    Assert.AreEqual(0, c.b, $"{label} tile ({col},{row}) border B != 0 at ({lx},{ly}).");
                                    Assert.AreEqual(0, c.a, $"{label} tile ({col},{row}) border A != 0 at ({lx},{ly}).");
                                    continue;
                                }

                                if (c.a > 20 || c.r > 20)
                                    nonEmptyPixels++;

                                unchecked
                                {
                                    hash ^= c.r; hash *= 1099511628211UL;
                                    hash ^= c.g; hash *= 1099511628211UL;
                                    hash ^= c.b; hash *= 1099511628211UL;
                                    hash ^= c.a; hash *= 1099511628211UL;
                                }
                            }
                        }

                        Assert.Greater(nonEmptyPixels, 150, $"{label} tile ({col},{row}) appears empty ({nonEmptyPixels} active pixels).");
                        Assert.IsTrue(tileChecksums.Add(hash), $"{label} tile ({col},{row}) duplicated another tile's pixel content.");
                    }
                }

                Assert.AreEqual(16, tileChecksums.Count, $"{label} must contain 16 genuinely distinct tiles.");
            }
            finally
            {
                Object.DestroyImmediate(readableTex);
            }
        }
    }
}
