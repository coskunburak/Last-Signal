using System.IO;
using LastSignal.CoopZombies.Editor;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    public sealed class B1_S01_WetDripBloodShader_EditModeTests
    {
        private static readonly string[] RequiredShaderProperties =
        {
            "_BaseMap",
            "_WallDripAtlas",
            "_FreshCoreColor",
            "_FreshEdgeColor",
            "_DryCoreColor",
            "_DryEdgeColor",
            "_WetSmoothness",
            "_DrySmoothness",
            "_DryProgress",
            "_EnableWallDrip",
            "_DripProgress",
            "_DripSoftness",
            "_MeniscusNormalStrength",
            "_AlphaCutoff",
            "_Opacity",
            "_AtlasGridSize",
            "_WarpStrength",
            "_WarpScale",
            "_EdgeBreakupStrength",
            "_DripMaxReach",
            "_VelocitySkew",
            "_OrganicSeedOffset"
        };

        [Test]
        public void WetDripDecalShader_CompilesCleanlyOnCurrentApi_AndExposesAllProperties()
        {
            Shader shader = Shader.Find(CoopBloodAssetLibrary.WetDripDecalShaderName);
            Assert.IsNotNull(shader, $"Shader '{CoopBloodAssetLibrary.WetDripDecalShaderName}' was not found.");
            Assert.IsTrue(shader.isSupported, "WetDripDecal shader is not supported on the active graphics API.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "WetDripDecal shader reported compilation errors.");

            for (int i = 0; i < RequiredShaderProperties.Length; i++)
            {
                string propName = RequiredShaderProperties[i];
                Assert.GreaterOrEqual(
                    shader.FindPropertyIndex(propName),
                    0,
                    $"WetDripDecal shader missing expected property '{propName}'.");
            }

            Shader litParticle = Shader.Find(CoopBloodAssetLibrary.LitBloodParticleShaderName);
            Assert.IsNotNull(litParticle, $"Shader '{CoopBloodAssetLibrary.LitBloodParticleShaderName}' was not found.");
            Assert.IsTrue(litParticle.isSupported);
            Assert.IsFalse(ShaderUtil.ShaderHasError(litParticle), "LitParticle shader reported compilation errors.");

            string wetSrc = File.ReadAllText(Path.GetFullPath("Assets/LastSignal/Shaders/VFX/Blood/LS_BloodDecal_WetDrip.shader"));
            string litSrc = File.ReadAllText(Path.GetFullPath("Assets/LastSignal/Shaders/VFX/Blood/LS_LitBloodParticle.shader"));
            Assert.IsTrue(wetSrc.Contains("#pragma editor_sync_compilation"), "LS_BloodDecal_WetDrip must enforce #pragma editor_sync_compilation to prevent cyan async shader boxes.");
            Assert.IsTrue(litSrc.Contains("#pragma editor_sync_compilation"), "LS_LitBloodParticle must enforce #pragma editor_sync_compilation to prevent cyan async shader boxes.");

            ShaderVariantCollection svc = AssetDatabase.LoadAssetAtPath<ShaderVariantCollection>(CoopBloodDecalAuthoringMenu.BloodShaderVariantsAssetPath);
            Assert.IsNotNull(svc, $"Missing prewarmed ShaderVariantCollection at '{CoopBloodDecalAuthoringMenu.BloodShaderVariantsAssetPath}'.");
            Assert.Greater(svc.variantCount, 0, "SVC_LS_BloodPipeline must contain blood decal and particle shader variants.");

            Material testMat = new Material(shader);
            try
            {
                Assert.GreaterOrEqual(testMat.FindPass("DBufferProjector"), 0, "Missing DBufferProjector pass.");
                Assert.GreaterOrEqual(testMat.FindPass("DecalScreenSpaceProjector"), 0, "Missing DecalScreenSpaceProjector pass.");
            }
            finally
            {
                Object.DestroyImmediate(testMat);
            }
        }

        [Test]
        public void WallDripAtlas4x4_Is1024Linear_HasZeroBorders_AndValidMonotonicDripRamps()
        {
            Texture2D assetTex = AssetDatabase.LoadAssetAtPath<Texture2D>(CoopBloodDecalAuthoringMenu.WallDripAtlasAssetPath);
            Assert.IsNotNull(assetTex, $"Atlas asset missing at '{CoopBloodDecalAuthoringMenu.WallDripAtlasAssetPath}'.");
            Assert.AreEqual(1024, assetTex.width, "Wall-drip atlas width must be 1024.");
            Assert.AreEqual(1024, assetTex.height, "Wall-drip atlas height must be 1024.");

            var importer = AssetImporter.GetAtPath(CoopBloodDecalAuthoringMenu.WallDripAtlasAssetPath) as TextureImporter;
            Assert.IsNotNull(importer, "TextureImporter missing for WallDripAtlas.");
            Assert.IsFalse(importer.sRGBTexture, "WallDripAtlas MUST have sRGBTexture = false (linear data texture).");
            Assert.AreEqual(TextureWrapMode.Clamp, importer.wrapMode, "WallDripAtlas wrapMode must be Clamp.");

            byte[] pngBytes = File.ReadAllBytes(Path.GetFullPath(CoopBloodDecalAuthoringMenu.WallDripAtlasAssetPath));
            var readableTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                Assert.IsTrue(readableTex.LoadImage(pngBytes, false), "Failed to decode WallDripAtlas PNG bytes.");
                Assert.AreEqual(1024, readableTex.width);
                Assert.AreEqual(1024, readableTex.height);

                Color32[] pixels = readableTex.GetPixels32();
                const int tileSize = 256;
                const int borderPx = 6;

                for (int tileY = 0; tileY < 4; tileY++)
                {
                    for (int tileX = 0; tileX < 4; tileX++)
                    {
                        int ox = tileX * tileSize;
                        int oy = tileY * tileSize;

                        int upperRedCount = 0;
                        float minLowerG = float.MaxValue;
                        float maxLowerG = 0f;
                        int lowerDripPixelCount = 0;

                        for (int ly = 0; ly < tileSize; ly++)
                        {
                            for (int lx = 0; lx < tileSize; lx++)
                            {
                                Color32 c = pixels[(oy + ly) * 1024 + (ox + lx)];

                                if (lx < borderPx || lx >= tileSize - borderPx ||
                                    ly < borderPx || ly >= tileSize - borderPx)
                                {
                                    Assert.AreEqual(0, c.r, $"Tile ({tileX},{tileY}) border R non-zero at ({lx},{ly}).");
                                    Assert.AreEqual(0, c.g, $"Tile ({tileX},{tileY}) border G non-zero at ({lx},{ly}).");
                                    Assert.AreEqual(0, c.b, $"Tile ({tileX},{tileY}) border B non-zero at ({lx},{ly}).");
                                    Assert.AreEqual(0, c.a, $"Tile ({tileX},{tileY}) border A non-zero at ({lx},{ly}).");
                                    continue;
                                }

                                if (ly >= tileSize / 2 && c.r > 20)
                                    upperRedCount++;

                                if (ly < tileSize / 2 && c.a > 30 && c.g > 0)
                                {
                                    float g01 = c.g / 255f;
                                    if (g01 < minLowerG)
                                        minLowerG = g01;
                                    if (g01 > maxLowerG)
                                        maxLowerG = g01;
                                    lowerDripPixelCount++;
                                }
                            }
                        }

                        Assert.Greater(upperRedCount, 100, $"Tile ({tileX},{tileY}) lacks upper-half impact splatter pixels (R).");
                        Assert.Greater(lowerDripPixelCount, 50, $"Tile ({tileX},{tileY}) lacks lower-half drip streak pixels (G+A).");
                        Assert.LessOrEqual(minLowerG, 0.12f, $"Tile ({tileX},{tileY}) drip ramp G should start near 0.0-0.1 in lower half.");
                        Assert.GreaterOrEqual(maxLowerG, 0.88f, $"Tile ({tileX},{tileY}) drip ramp G should reach >= 0.9 near streak tips.");
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(readableTex);
            }
        }

        [Test]
        public void CalibratedBloodMaterials_AreDarkWetBurgundy_NotMattePink()
        {
            Material lpMat = AssetDatabase.LoadAssetAtPath<Material>(CoopBloodDecalAuthoringMenu.LowPolyBloodSplatterMaterialPath);
            Assert.IsNotNull(lpMat, $"Missing '{CoopBloodDecalAuthoringMenu.LowPolyBloodSplatterMaterialPath}'.");
            Assert.GreaterOrEqual(lpMat.GetFloat("_Smoothness"), 0.80f, "LP_BloodDecal_Splatter must be wet glossy (>= 0.80).");
            Color lpColor = lpMat.GetColor("_BaseColor");
            Assert.Less(lpColor.r, 0.45f, "LP_BloodDecal_Splatter red channel too bright (cartoon sticker).");
            Assert.Less(lpColor.g, 0.08f, "LP_BloodDecal_Splatter green channel too high (pink tint).");
            Assert.IsFalse(lpMat.IsKeywordEnabled("_SPECULARHIGHLIGHTS_OFF"), "Specular highlights must be enabled on LP_BloodDecal_Splatter.");

            Material floorMat = AssetDatabase.LoadAssetAtPath<Material>(CoopBloodDecalAuthoringMenu.FloorDecalMaterialAssetPath);
            Assert.IsNotNull(floorMat, $"Missing '{CoopBloodDecalAuthoringMenu.FloorDecalMaterialAssetPath}'.");
            Assert.AreEqual(CoopBloodAssetLibrary.WetDripDecalShaderName, floorMat.shader.name);
            Assert.AreEqual(0.0f, floorMat.GetFloat("_EnableWallDrip"), 0.001f);
            Assert.GreaterOrEqual(floorMat.GetFloat("_WetSmoothness"), 0.90f);
            Assert.IsNotNull(floorMat.GetTexture("_BaseMap"), "Floor wet decal material missing _BaseMap.");

            Material wallMat = AssetDatabase.LoadAssetAtPath<Material>(CoopBloodDecalAuthoringMenu.WallDripDecalMaterialAssetPath);
            Assert.IsNotNull(wallMat, $"Missing '{CoopBloodDecalAuthoringMenu.WallDripDecalMaterialAssetPath}'.");
            Assert.AreEqual(CoopBloodAssetLibrary.WetDripDecalShaderName, wallMat.shader.name);
            Assert.AreEqual(1.0f, wallMat.GetFloat("_EnableWallDrip"), 0.001f);
            Assert.GreaterOrEqual(wallMat.GetFloat("_WetSmoothness"), 0.90f);
            Assert.IsNotNull(wallMat.GetTexture("_WallDripAtlas"), "Wall-drip decal material missing _WallDripAtlas.");

            Assert.IsNotNull(CoopBloodAssetLibrary.GetWallDripAtlas4x4(), "CoopBloodAssetLibrary.GetWallDripAtlas4x4() returned null.");
            Assert.IsNotNull(CoopBloodAssetLibrary.GetFloorDecalAtlas4x4(), "CoopBloodAssetLibrary.GetFloorDecalAtlas4x4() returned null.");
            Assert.IsNotNull(CoopBloodAssetLibrary.GetWallDripAtlas2x2(), "CoopBloodAssetLibrary.GetWallDripAtlas2x2() returned null.");
            Assert.IsNotNull(CoopBloodAssetLibrary.GetWetBloodDecalShader(), "CoopBloodAssetLibrary.GetWetBloodDecalShader() returned null.");
            Assert.IsNotNull(CoopBloodAssetLibrary.GetFloorDecalMaterialTemplate(), "CoopBloodAssetLibrary.GetFloorDecalMaterialTemplate() returned null.");
            Assert.IsNotNull(CoopBloodAssetLibrary.GetWallDripDecalMaterialTemplate(), "CoopBloodAssetLibrary.GetWallDripDecalMaterialTemplate() returned null.");

            Material runtimeFloor = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial("Test_RuntimeFloor", isWallDrip: false);
            Material runtimeWall = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial("Test_RuntimeWall", isWallDrip: true);
            try
            {
                Assert.IsNotNull(runtimeFloor);
                Assert.IsNotNull(runtimeWall);
                Assert.AreEqual(0.0f, runtimeFloor.GetFloat("_EnableWallDrip"), 0.001f);
                Assert.AreEqual(1.0f, runtimeWall.GetFloat("_EnableWallDrip"), 0.001f);
            }
            finally
            {
                if (runtimeFloor != null) Object.DestroyImmediate(runtimeFloor);
                if (runtimeWall != null) Object.DestroyImmediate(runtimeWall);
            }
        }
    }
}
