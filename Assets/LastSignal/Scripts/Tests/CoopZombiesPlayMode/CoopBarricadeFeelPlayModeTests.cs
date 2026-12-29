using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class CoopBarricadeFeelPlayModeTests
    {
        private readonly List<Object> _spawned = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            CoopSpatialCameraImpulseDirector.ClearAllImpulses();
            for (int i = _spawned.Count - 1; i >= 0; i--)
            {
                if (_spawned[i] != null)
                    Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private T Track<T>(T obj) where T : Object
        {
            _spawned.Add(obj);
            return obj;
        }

        private static CoopBarricadeWindow CreateTestBarricadeWindow(
            List<Object> tracker,
            string socketId,
            Vector3 position,
            out GameObject[] planks)
        {
            var winGo = new GameObject($"TestBarricade_{socketId}");
            winGo.transform.position = position;
            tracker.Add(winGo);

            planks = new GameObject[BalanceCatalog.MaxBarricadePlanks];
            for (int i = 0; i < planks.Length; i++)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = $"Plank_{i + 1}";
                cube.transform.SetParent(winGo.transform, false);
                cube.transform.localPosition = new Vector3(0f, 0.45f + i * 0.28f, 0f);
                cube.transform.localRotation = Quaternion.identity;
                cube.transform.localScale = new Vector3(2.0f, 0.16f, 0.12f);
                planks[i] = cube;
            }

            var ext = new GameObject("ExteriorPoint").transform;
            ext.SetParent(winGo.transform, false);
            ext.localPosition = new Vector3(0f, 0f, -1.6f);

            var intr = new GameObject("InteriorPoint").transform;
            intr.SetParent(winGo.transform, false);
            intr.localPosition = new Vector3(0f, 0f, 1.6f);

            var window = winGo.AddComponent<CoopBarricadeWindow>();
            window.Configure(socketId, "courtyard", ext, intr, planks);
            return window;
        }

        [UnityTest]
        public IEnumerator BarricadeWindow_AppliesCrookedLayoutAndSculptedMeshAtRuntime()
        {
            CoopBarricadeWindow window = CreateTestBarricadeWindow(_spawned, "win_01", Vector3.zero, out GameObject[] planks);
            yield return null;

            Assert.IsTrue(window.HasAppliedAsymmetricLayout);

            float minZ = float.MaxValue;
            float maxZ = float.MinValue;
            int diagonalCount = 0;

            for (int i = 0; i < planks.Length; i++)
            {
                MeshFilter mf = planks[i].GetComponent<MeshFilter>();
                Assert.IsNotNull(mf);
                Assert.IsNotNull(mf.sharedMesh);
                Assert.AreEqual("M_BarricadePlank", mf.sharedMesh.name,
                    "Built-in Cube plank must upgrade to sculpted 2-submesh M_BarricadePlank.");
                Assert.AreEqual(2, mf.sharedMesh.subMeshCount);

                Assert.IsTrue(window.TryGetPlankRestPose(i, out Vector3 restPos, out Quaternion restRot, out Vector3 _));
                float roll = Mathf.DeltaAngle(0f, restRot.eulerAngles.z);
                float absRoll = Mathf.Abs(roll);
                Assert.GreaterOrEqual(absRoll, 4.0f, $"Plank {i} must visibly tilt instead of lying flat.");
                if (absRoll >= 11.0f)
                    diagonalCount++;

                if (restPos.z < minZ) minZ = restPos.z;
                if (restPos.z > maxZ) maxZ = restPos.z;
            }

            Assert.GreaterOrEqual(diagonalCount, 2, "At least two diagonal cross-brace planks expected.");
            Assert.Greater(maxZ - minZ, 0.06f, "Overlapping crooked planks must separate across Z depth layers.");
        }

        [UnityTest]
        public IEnumerator BarricadeRepair_FiresImpactTimedCameraImpulseAndNeighborRattle()
        {
            var directorGo = Track(new GameObject("SpatialImpulseDirector"));
            CoopSpatialCameraImpulseDirector impulseDirector = directorGo.AddComponent<CoopSpatialCameraImpulseDirector>();

            int slamEvents = 0;
            void OnImpulse(SpatialImpulseKind kind, Vector3 _)
            {
                if (kind == SpatialImpulseKind.BarricadePlankSlam)
                    slamEvents++;
            }

            CoopSpatialCameraImpulseDirector.ImpulseTriggered += OnImpulse;
            try
            {
                CoopBarricadeWindow window = CreateTestBarricadeWindow(_spawned, "win_02", new Vector3(0f, 0f, 2f), out GameObject[] planks);
                window.SyncPlanks(2);
                yield return null;

                window.TriggerPlankRepaired(3);
                Assert.AreEqual(0, window.SlamImpactCount, "Slam impact must NOT fire prematurely at grab/pull-in start.");
                Assert.AreEqual(0, slamEvents);

                // Wait past exact slam impact moment (t = 0.56 * 0.34s ~ 0.19s)
                Vector3 neighborRestPos = planks[0].transform.localPosition;
                bool sawNeighborRattle = false;
                float waited = 0f;
                while ((window.SlamImpactCount == 0 || (!sawNeighborRattle && waited < 0.45f)) && waited < 0.60f)
                {
                    yield return null;
                    waited += Time.deltaTime;
                    if (window.SlamImpactCount > 0 && Vector3.Distance(planks[0].transform.localPosition, neighborRestPos) > 0.0002f)
                        sawNeighborRattle = true;
                }

                Assert.AreEqual(1, window.SlamImpactCount, "Slam impact must fire when plank contacts frame jamb.");
                Assert.AreEqual(1, slamEvents, "Spatial camera impulse must fire synchronously at slam impact.");
                Assert.IsTrue(sawNeighborRattle, "Plank slam impact must propagate rattle motion to neighbor planks.");

                // Wait out animation completion and verify zero impulse leaks when UseSpatialImpulse is false
                while (window.ActiveFlyInPlankCount > 0 && waited < 1.0f)
                {
                    yield return null;
                    waited += Time.deltaTime;
                }

                impulseDirector.UseSpatialImpulse = false;
                window.TriggerPlankRepaired(4);
                waited = 0f;
                while (window.SlamImpactCount < 2 && waited < 0.60f)
                {
                    yield return null;
                    waited += Time.deltaTime;
                }

                Assert.AreEqual(2, window.SlamImpactCount);
                Assert.AreEqual(1, slamEvents, "Muted spatial impulse must not fire when disabled.");
            }
            finally
            {
                CoopSpatialCameraImpulseDirector.ImpulseTriggered -= OnImpulse;
            }
        }

        [UnityTest]
        public IEnumerator CarpenterCascade_SetsAuthoritativeCountImmediatelyAndAnimatesSlams()
        {
            CoopBarricadeWindow window = CreateTestBarricadeWindow(_spawned, "win_04", Vector3.zero, out GameObject[] planks);
            window.SyncPlanks(3);
            yield return null;

            window.TriggerCarpenterCascadeRepair(BalanceCatalog.MaxBarricadePlanks, initialDelaySeconds: 0.02f);

            Assert.AreEqual(BalanceCatalog.MaxBarricadePlanks, window.CurrentVisualPlankCount,
                "Carpenter repair must update authoritative visual plank count immediately.");
            for (int i = 0; i < planks.Length; i++)
                Assert.IsTrue(planks[i].activeSelf, $"Plank {i} must remain active during Carpenter repair.");

            Assert.AreEqual(3, window.ActiveFlyInPlankCount,
                "Only the 3 missing planks should animate staggered Carpenter fly-ins.");

            float waited = 0f;
            while (window.SlamImpactCount < 3 && waited < 1.5f)
            {
                yield return null;
                waited += Time.deltaTime;
            }

            Assert.AreEqual(3, window.SlamImpactCount,
                "All 3 staggered Carpenter planks must complete their slam impacts.");
        }
    }
}
