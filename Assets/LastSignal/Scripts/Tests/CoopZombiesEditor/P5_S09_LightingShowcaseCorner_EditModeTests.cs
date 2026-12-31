using System.Reflection;
using LastSignal.CoopZombies.Editor;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class P5_S09_LightingShowcaseCorner_EditModeTests
    {
        private static readonly Vector2 SouthWindowPosXZ = new Vector2(-8.0f, -15.5f);
        private static readonly Vector2 WestWindowPosXZ = new Vector2(-17.5f, -6.0f);

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.OpenScene(CoopLightingShowcaseCornerUtility.ArenaScenePath, OpenSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.OpenScene(CoopLightingShowcaseCornerUtility.ArenaScenePath, OpenSceneMode.Single);
        }

        [Test]
        public void ShowcaseCorner_StaysStrictlyInsideSafeSouthWestPocket_WithWindowClearance()
        {
            GameObject root = CoopLightingShowcaseCornerUtility.BuildOrUpdateShowcaseInActiveScene();
            Assert.IsNotNull(root);
            Assert.IsNull(root.transform.parent, "Showcase root must sit at scene root outside Environment_LowPolyArena.");

            GameObject arenaEnv = GameObject.Find("Environment_LowPolyArena");
            if (arenaEnv != null)
                Assert.IsFalse(root.transform.IsChildOf(arenaEnv.transform));

            Component modifier = root.GetComponent("NavMeshModifier");
            Assert.IsNotNull(modifier, "Showcase root should carry NavMeshModifier so NavMesh baking ignores temp props.");
            PropertyInfo ignoreProp = modifier.GetType().GetProperty("ignoreFromBuild");
            Assert.IsNotNull(ignoreProp);
            Assert.IsTrue((bool)ignoreProp.GetValue(modifier));

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Assert.Greater(renderers.Length, 0);

            for (int i = 0; i < renderers.Length; i++)
            {
                Bounds bounds = renderers[i].bounds;
                Assert.GreaterOrEqual(bounds.min.x, -17.0f, $"{renderers[i].name} min.x={bounds.min.x:F3} escapes pocket.");
                Assert.LessOrEqual(bounds.max.x, -10.2f, $"{renderers[i].name} max.x={bounds.max.x:F3} escapes pocket.");
                Assert.GreaterOrEqual(bounds.min.z, -15.0f, $"{renderers[i].name} min.z={bounds.min.z:F3} escapes pocket.");
                Assert.LessOrEqual(bounds.max.z, -8.2f, $"{renderers[i].name} max.z={bounds.max.z:F3} escapes pocket.");
                Assert.GreaterOrEqual(bounds.min.y, -0.05f, $"{renderers[i].name} min.y={bounds.min.y:F3} below floor tolerance.");
                Assert.LessOrEqual(bounds.max.y, 4.10f, $"{renderers[i].name} max.y={bounds.max.y:F3} exceeds ceiling.");

                float southDist = HorizontalDistanceToBounds(bounds, SouthWindowPosXZ);
                Assert.GreaterOrEqual(southDist, 2.0f, $"{renderers[i].name} too close to South window ({southDist:F2}m).");

                float westDist = HorizontalDistanceToBounds(bounds, WestWindowPosXZ);
                Assert.GreaterOrEqual(westDist, 2.0f, $"{renderers[i].name} too close to West window ({westDist:F2}m).");
            }
        }

        [Test]
        public void ShowcaseCorner_EnforcesShadowCasters_AndNonShadowAccentLight()
        {
            GameObject root = CoopLightingShowcaseCornerUtility.BuildOrUpdateShowcaseInActiveScene();
            Assert.IsNotNull(root);

            string[] structuralGroupNames =
            {
                "Pillar_SW_A",
                "Pillar_SW_B",
                "Barricade_SlattedGrate",
                "Props_CrateAndBarrel"
            };

            for (int g = 0; g < structuralGroupNames.Length; g++)
            {
                Transform group = root.transform.Find(structuralGroupNames[g]);
                Assert.IsNotNull(group, $"Missing structural group '{structuralGroupNames[g]}'.");

                Renderer[] renderers = group.GetComponentsInChildren<Renderer>(true);
                Assert.Greater(renderers.Length, 0);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Assert.AreEqual(ShadowCastingMode.On, renderers[r].shadowCastingMode, renderers[r].name);
                    Assert.IsTrue(renderers[r].receiveShadows, renderers[r].name);
                    Assert.IsNotNull(renderers[r].sharedMaterial, renderers[r].name);

                    BoxCollider box = renderers[r].GetComponent<BoxCollider>();
                    Assert.IsNotNull(box, $"{renderers[r].name} must carry a BoxCollider.");
                    Assert.IsTrue(box.enabled, renderers[r].name);
                }
            }

            string[] silhouetteNames = { "TargetSilhouette_Stalker", "TargetSilhouette_Shambler" };
            for (int s = 0; s < silhouetteNames.Length; s++)
            {
                Transform silhouette = root.transform.Find(silhouetteNames[s]);
                Assert.IsNotNull(silhouette, $"Missing silhouette '{silhouetteNames[s]}'.");

                Renderer[] renderers = silhouette.GetComponentsInChildren<Renderer>(true);
                Assert.GreaterOrEqual(renderers.Length, 5);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Assert.IsNotNull(renderers[r].sharedMaterial, renderers[r].name);
                    if (renderers[r].name.StartsWith("Eye_"))
                    {
                        Assert.AreEqual(ShadowCastingMode.Off, renderers[r].shadowCastingMode, renderers[r].name);
                        Assert.IsFalse(renderers[r].receiveShadows, renderers[r].name);
                    }
                    else
                    {
                        Assert.AreEqual(ShadowCastingMode.On, renderers[r].shadowCastingMode, renderers[r].name);
                        Assert.IsTrue(renderers[r].receiveShadows, renderers[r].name);
                        Assert.IsNotNull(renderers[r].GetComponent<BoxCollider>(), renderers[r].name);
                    }
                }
            }

            Transform conduitFixture = root.transform.Find("Fixture_CornerConduit");
            Assert.IsNotNull(conduitFixture);
            Light accentLight = conduitFixture.GetComponentInChildren<Light>(true);
            Assert.IsNotNull(accentLight);
            Assert.AreEqual(LightType.Point, accentLight.type);
            Assert.AreEqual(LightShadows.None, accentLight.shadows);
            Assert.AreEqual(4.2f, accentLight.range, 0.01f);
            Assert.AreEqual(1.4f, accentLight.intensity, 0.01f);

            CoopDualRigLayers.RefreshCache();
            if (CoopDualRigLayers.FpViewModelMask != 0)
                Assert.AreEqual(0, accentLight.cullingMask & CoopDualRigLayers.FpViewModelMask);
            if (CoopDualRigLayers.LegacyViewModelMask != 0)
                Assert.AreEqual(0, accentLight.cullingMask & CoopDualRigLayers.LegacyViewModelMask);
        }

        [Test]
        public void ShowcaseCorner_IsIdempotent_AndSupportsOneClickRemoval()
        {
            GameObject first = CoopLightingShowcaseCornerUtility.BuildOrUpdateShowcaseInActiveScene();
            int firstCount = first.GetComponentsInChildren<Transform>(true).Length;

            GameObject second = CoopLightingShowcaseCornerUtility.BuildOrUpdateShowcaseInActiveScene();
            int secondCount = second.GetComponentsInChildren<Transform>(true).Length;

            Assert.AreEqual(firstCount, secondCount);

            bool removedFirst = CoopLightingShowcaseCornerUtility.RemoveShowcaseInActiveScene();
            Assert.IsTrue(removedFirst);
            Assert.IsNull(GameObject.Find(CoopLightingShowcaseCornerUtility.ShowcaseRootName));

            bool removedSecond = CoopLightingShowcaseCornerUtility.RemoveShowcaseInActiveScene();
            Assert.IsFalse(removedSecond);

            EditorSceneManager.OpenScene(CoopLightingShowcaseCornerUtility.ArenaScenePath, OpenSceneMode.Single);
            Assert.IsNotNull(
                GameObject.Find(CoopLightingShowcaseCornerUtility.ShowcaseRootName),
                "Saved CZ_Arena_AshCreek.unity should have Environment_LightingShowcase_Temp authored.");
        }

        private static float HorizontalDistanceToBounds(Bounds bounds, Vector2 pointXZ)
        {
            float clampedX = Mathf.Clamp(pointXZ.x, bounds.min.x, bounds.max.x);
            float clampedZ = Mathf.Clamp(pointXZ.y, bounds.min.z, bounds.max.z);
            return Vector2.Distance(new Vector2(clampedX, clampedZ), pointXZ);
        }
    }
}
