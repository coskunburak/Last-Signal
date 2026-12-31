using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Editor;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    public sealed class F2_S03_BulletImpactShaderAndAtlas_EditModeTests
    {
        private static readonly string[] AtlasPrefixes =
        {
            "Concrete",
            "Metal",
            "Wood",
            "Special",
            "Glass"
        };

        private static readonly string[] MaterialNames =
        {
            "M_LS_BulletImpact_Concrete",
            "M_LS_BulletImpact_Metal",
            "M_LS_BulletImpact_Wood",
            "M_LS_BulletImpact_SpecialBlast",
            "M_LS_BulletImpact_GlassCrack"
        };

        [Test]
        public void BulletImpactDBufferShader_CompilesWithZeroErrors_AndExposesAllProperties()
        {
            Shader shader = Shader.Find(CoopBulletImpactAssetLibrary.BulletImpactShaderName);
            Assert.That(shader, Is.Not.Null, "BulletImpactDBuffer shader must exist.");
            Assert.That(shader.isSupported, Is.True, "BulletImpactDBuffer shader must be supported on active graphics API.");
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, "BulletImpactDBuffer shader must compile with 0 errors.");

            Assert.That(shader.FindPropertyIndex("_BaseMap"), Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.FindPropertyIndex("_NormalMap"), Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.FindPropertyIndex("_MaskMap"), Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.FindPropertyIndex("_NormalStrength"), Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.FindPropertyIndex("_SmoothnessMin"), Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.FindPropertyIndex("_SmoothnessMax"), Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.FindPropertyIndex("_HeatGlowColor"), Is.GreaterThanOrEqualTo(0));
            Assert.That(shader.FindPropertyIndex("_HeatGlowIntensity"), Is.GreaterThanOrEqualTo(0));

            var tempMat = new Material(shader);
            try
            {
                Assert.That(tempMat.FindPass("DBufferProjector"), Is.GreaterThanOrEqualTo(0));
                Assert.That(tempMat.FindPass("DecalProjectorForwardEmissive"), Is.GreaterThanOrEqualTo(0));
                Assert.That(tempMat.FindPass("DecalScreenSpaceProjector"), Is.GreaterThanOrEqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(tempMat);
            }
        }

        [Test]
        public void AllFiveProceduralImpactAtlases_ExistAt512x512_WithValidNormalAndLinearImporters_AndZeroTileBorders()
        {
            for (int a = 0; a < AtlasPrefixes.Length; a++)
            {
                string prefix = AtlasPrefixes[a];
                string albedoPath = $"{CoopBulletImpactAuthoringMenu.OutputDir}/T_LS_BulletImpact_{prefix}_Albedo2x2.png";
                string normalPath = $"{CoopBulletImpactAuthoringMenu.OutputDir}/T_LS_BulletImpact_{prefix}_Normal2x2.png";
                string maskPath   = $"{CoopBulletImpactAuthoringMenu.OutputDir}/T_LS_BulletImpact_{prefix}_Mask2x2.png";

                Assert.That(File.Exists(albedoPath), Is.True, $"Missing albedo atlas: {albedoPath}");
                Assert.That(File.Exists(normalPath), Is.True, $"Missing normal atlas: {normalPath}");
                Assert.That(File.Exists(maskPath), Is.True, $"Missing mask atlas: {maskPath}");

                var albedoImporter = AssetImporter.GetAtPath(albedoPath) as TextureImporter;
                var normalImporter = AssetImporter.GetAtPath(normalPath) as TextureImporter;
                var maskImporter = AssetImporter.GetAtPath(maskPath) as TextureImporter;

                Assert.That(albedoImporter, Is.Not.Null);
                Assert.That(albedoImporter.sRGBTexture, Is.True);
                Assert.That(albedoImporter.alphaIsTransparency, Is.True);
                Assert.That(albedoImporter.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));

                Assert.That(normalImporter, Is.Not.Null);
                Assert.That(normalImporter.textureType, Is.EqualTo(TextureImporterType.NormalMap));
                Assert.That(normalImporter.sRGBTexture, Is.False);
                Assert.That(normalImporter.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));

                Assert.That(maskImporter, Is.Not.Null);
                Assert.That(maskImporter.sRGBTexture, Is.False);
                Assert.That(maskImporter.wrapMode, Is.EqualTo(TextureWrapMode.Clamp));

                ValidateRawPngQuadrantsAndBorders(albedoPath, normalPath, maskPath, prefix);
            }
        }

        [Test]
        public void AllFiveTemplateDecalMaterials_BindValidShaderAndTextures()
        {
            for (int i = 0; i < MaterialNames.Length; i++)
            {
                string matPath = $"{CoopBulletImpactAuthoringMenu.OutputDir}/{MaterialNames[i]}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                Assert.That(mat, Is.Not.Null, $"Missing material: {matPath}");
                Assert.That(mat.shader, Is.Not.Null);
                Assert.That(mat.shader.name, Is.EqualTo(CoopBulletImpactAssetLibrary.BulletImpactShaderName));
                Assert.That(mat.GetTexture(CoopBulletImpactAssetLibrary.BaseMapId), Is.Not.Null);
                Assert.That(mat.GetTexture(CoopBulletImpactAssetLibrary.NormalMapId), Is.Not.Null);
                Assert.That(mat.GetTexture(CoopBulletImpactAssetLibrary.MaskMapId), Is.Not.Null);
            }

            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Concrete), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Metal), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Wood), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Glass), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Concrete, isSpecialBlast: true), Is.Not.Null);
        }

        private static void ValidateRawPngQuadrantsAndBorders(
            string albedoPath,
            string normalPath,
            string maskPath,
            string prefix)
        {
            var albedoTex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: false);
            var normalTex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: true);
            var maskTex   = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: false, linear: true);
            try
            {
                Assert.That(albedoTex.LoadImage(File.ReadAllBytes(albedoPath)), Is.True);
                Assert.That(normalTex.LoadImage(File.ReadAllBytes(normalPath)), Is.True);
                Assert.That(maskTex.LoadImage(File.ReadAllBytes(maskPath)), Is.True);

                Assert.That(albedoTex.width, Is.EqualTo(512));
                Assert.That(albedoTex.height, Is.EqualTo(512));
                Assert.That(normalTex.width, Is.EqualTo(512));
                Assert.That(normalTex.height, Is.EqualTo(512));
                Assert.That(maskTex.width, Is.EqualTo(512));
                Assert.That(maskTex.height, Is.EqualTo(512));

                Color32[] albedo = albedoTex.GetPixels32();
                Color32[] normals = normalTex.GetPixels32();
                Color32[] masks = maskTex.GetPixels32();

                for (int tileIndex = 0; tileIndex < 4; tileIndex++)
                {
                    int originX = (tileIndex & 1) * 256;
                    int originY = ((tileIndex >> 1) & 1) * 256;
                    int nonZeroAlphaCount = 0;
                    int nonFlatNormalCount = 0;
                    int emissiveCount = 0;

                    for (int ly = 0; ly < 256; ly++)
                    {
                        for (int lx = 0; lx < 256; lx++)
                        {
                            int idx = (originY + ly) * 512 + (originX + lx);
                            Color32 a = albedo[idx];
                            Color32 n = normals[idx];
                            Color32 m = masks[idx];

                            if (lx < 4 || lx >= 252 || ly < 4 || ly >= 252)
                            {
                                Assert.That(a.a, Is.EqualTo(0), $"{prefix} tile {tileIndex} border pixel ({lx},{ly}) must have 0 alpha.");
                            }
                            else
                            {
                                if (a.a > 16)
                                    nonZeroAlphaCount++;
                                if (Mathf.Abs(n.r - 128) > 8 || Mathf.Abs(n.g - 128) > 8)
                                    nonFlatNormalCount++;
                                if (m.g > 64)
                                    emissiveCount++;
                            }
                        }
                    }

                    Assert.That(nonZeroAlphaCount, Is.GreaterThan(150), $"{prefix} tile {tileIndex} albedo quadrant is empty.");
                    Assert.That(nonFlatNormalCount, Is.GreaterThan(100), $"{prefix} tile {tileIndex} normal quadrant is flat.");
                    if (prefix == "Special" && tileIndex == 3)
                        Assert.That(emissiveCount, Is.GreaterThan(100), "Special tile 3 (Arc/Incendiary scorch) must contain emissive core mask.");
                }
            }
            finally
            {
                Object.DestroyImmediate(albedoTex);
                Object.DestroyImmediate(normalTex);
                Object.DestroyImmediate(maskTex);
            }
        }
    }
}
