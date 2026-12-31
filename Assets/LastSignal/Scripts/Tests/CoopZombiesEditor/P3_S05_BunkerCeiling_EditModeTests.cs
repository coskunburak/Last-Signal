using System.Reflection;
using LastSignal.CoopZombies.Editor;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class P3_S05_BunkerCeiling_EditModeTests
    {
        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.OpenScene(CoopBunkerCeilingAuthoringUtility.ArenaScenePath, OpenSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.OpenScene(CoopBunkerCeilingAuthoringUtility.ArenaScenePath, OpenSceneMode.Single);
        }

        [Test]
        public void BunkerCeiling_CoversAllThreeZonesWithZeroSkyGaps()
        {
            GameObject ceilingRoot = CoopBunkerCeilingAuthoringUtility.BuildOrUpdateTempCeilingInActiveScene();
            Assert.IsNotNull(ceilingRoot);
            Physics.SyncTransforms();

            Vector2[] probesXZ =
            {
                // Zone 0 — Courtyard
                new Vector2(-12f, -10f),
                new Vector2(0f, -2f),
                new Vector2(12f, 6f),
                new Vector2(-12f, 6f),
                // Zone 1 — North Signal Yard
                new Vector2(-10f, 16f),
                new Vector2(0f, 22f),
                new Vector2(10f, 28f),
                new Vector2(0f, 30f),
                // Zone 2 — East Armory
                new Vector2(21f, -7f),
                new Vector2(27f, 1f),
                new Vector2(33f, 9f),
                new Vector2(33f, -7f)
            };

            for (int i = 0; i < probesXZ.Length; i++)
            {
                Vector3 origin = new Vector3(probesXZ[i].x, 1.65f, probesXZ[i].y);
                bool hit = Physics.Raycast(origin, Vector3.up, out RaycastHit hitInfo, 10f);
                Assert.IsTrue(hit, $"Upward raycast probe {i} at ({probesXZ[i].x}, {probesXZ[i].y}) missed ceiling.");
                Assert.IsTrue(
                    hitInfo.collider.transform.IsChildOf(ceilingRoot.transform),
                    $"Probe {i} hit '{hitInfo.collider.name}' instead of '{CoopBunkerCeilingAuthoringUtility.CeilingRootName}'.");
            }
        }

        [Test]
        public void BunkerCeiling_EnforcesClearance_TwoSidedShadows_AndNavMeshIsolation()
        {
            GameObject ceilingRoot = CoopBunkerCeilingAuthoringUtility.BuildOrUpdateTempCeilingInActiveScene();
            Assert.IsNotNull(ceilingRoot);
            Assert.IsNull(ceilingRoot.transform.parent, "Ceiling root must sit at scene root outside Environment_LowPolyArena.");

            GameObject arenaEnv = GameObject.Find("Environment_LowPolyArena");
            if (arenaEnv != null)
                Assert.IsFalse(ceilingRoot.transform.IsChildOf(arenaEnv.transform));

            Transform roofSlabs = ceilingRoot.transform.Find("RoofSlabs");
            Assert.IsNotNull(roofSlabs);
            Assert.GreaterOrEqual(roofSlabs.childCount, 2);

            for (int i = 0; i < roofSlabs.childCount; i++)
            {
                Transform slab = roofSlabs.GetChild(i);
                Renderer rend = slab.GetComponent<Renderer>();
                Assert.IsNotNull(rend);
                Assert.AreEqual(ShadowCastingMode.TwoSided, rend.shadowCastingMode);
                Assert.IsTrue(rend.receiveShadows);

                BoxCollider box = slab.GetComponent<BoxCollider>();
                Assert.IsNotNull(box);
                Assert.IsTrue(box.enabled);

                Component modifier = slab.GetComponent("NavMeshModifier");
                Assert.IsNotNull(modifier);
                PropertyInfo ignoreProp = modifier.GetType().GetProperty("ignoreFromBuild");
                Assert.IsNotNull(ignoreProp);
                Assert.IsTrue((bool)ignoreProp.GetValue(modifier));
            }

            string[] interiorGroups = { "RoofSlabs", "CeilingBeams", "PerimeterLightSeal" };
            for (int g = 0; g < interiorGroups.Length; g++)
            {
                Transform group = ceilingRoot.transform.Find(interiorGroups[g]);
                Assert.IsNotNull(group, $"Missing group '{interiorGroups[g]}'.");
                Renderer[] renderers = group.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < renderers.Length; r++)
                {
                    Assert.GreaterOrEqual(
                        renderers[r].bounds.min.y,
                        3.60f,
                        $"Ceiling element '{renderers[r].name}' min.y ({renderers[r].bounds.min.y:F2}m) violates 3.60m clearance.");
                }
            }
        }

        [Test]
        public void BunkerCeiling_IsIdempotent_AndSupportsOneClickCleanRemoval()
        {
            GameObject first = CoopBunkerCeilingAuthoringUtility.BuildOrUpdateTempCeilingInActiveScene();
            int firstCount = first.GetComponentsInChildren<Transform>(true).Length;

            GameObject second = CoopBunkerCeilingAuthoringUtility.BuildOrUpdateTempCeilingInActiveScene();
            int secondCount = second.GetComponentsInChildren<Transform>(true).Length;

            Assert.AreEqual(firstCount, secondCount, "Building ceiling twice must produce identical hierarchy count.");

            bool removed = CoopBunkerCeilingAuthoringUtility.RemoveTempCeilingInActiveScene();
            Assert.IsTrue(removed);
            Assert.IsNull(GameObject.Find(CoopBunkerCeilingAuthoringUtility.CeilingRootName));
        }
    }
}
