using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class B2_S03_BallisticSurfaceBridge_PlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            CoopGoreSettings.ResetForTests();
        }

        [TearDown]
        public void TearDown()
        {
            CoopGoreSettings.ResetForTests();
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator BallisticSpray_HitsVerticalWallAfterExactFlightDelay_AndSpawnsAnimatedWallDrip()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.4f); // front face at z = 2.2m
            wall.transform.localScale = new Vector3(10f, 4f, 0.4f);
            _spawned.Add(wall);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            int scheduled = pool.ScheduleBallisticBloodSpray(
                new Vector3(0f, 1.4f, 0f),
                new Vector3(0f, 0.1f, 8.0f),
                rayCount: 3,
                severity01: 0.70f,
                seed: 777u);

            Assert.That(scheduled, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.ActivePendingImpactCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0),
                "Decal must wait for ballistic particle flight arrival instead of appearing on frame 0.");

            // Step 0.01s -> still in flight
            pool.StepPools(0.01f);
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));

            // Step 0.40s -> exceeds ~0.275s flight time and lands on wall face
            for (int i = 0; i < 8; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.TotalBallisticImpactsLanded, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.ActiveWallDripCount, Is.GreaterThanOrEqualTo(1));

            DecalProjector proj = pool.GetWallDripProjector(pool.LastWallDripSlotIndex);
            Assert.That(proj, Is.Not.Null);
            Assert.That(proj.transform.position.z, Is.InRange(2.0f, 2.3f));
        }

        [UnityTest]
        public IEnumerator BallisticSpray_HitsFloorAlongParabolicDropArc_WithObliqueDirectionalElongation()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            int scheduled = pool.ScheduleBallisticBloodSpray(
                new Vector3(0f, 1.2f, 0f),
                new Vector3(0f, 0f, 5.0f),
                rayCount: 1,
                severity01: 0.65f,
                seed: 42u);

            Assert.That(scheduled, Is.EqualTo(1));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(0));

            // Step 0.65s -> reaches floor along Segment 2 drop arc
            for (int i = 0; i < 13; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.TotalBallisticImpactsLanded, Is.EqualTo(1));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(1));

            DecalProjector proj = pool.GetDripDecalProjector(pool.LastDripDecalSlotIndex);
            Assert.That(proj, Is.Not.Null);
            Assert.That(proj.size.y, Is.GreaterThan(proj.size.x * 1.2f),
                $"Oblique floor blood splatter must elongate along spray direction (x={proj.size.x:F3}, y={proj.size.y:F3}).");
        }

        [UnityTest]
        public IEnumerator BallisticSpray_InEmptyVoid_SchedulesZeroFloatingDecals()
        {
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            int scheduled = pool.ScheduleBallisticBloodSpray(
                new Vector3(0f, 1.4f, 0f),
                new Vector3(0f, 0.2f, 8.0f),
                rayCount: 4,
                severity01: 0.80f,
                seed: 99u);

            Assert.That(scheduled, Is.EqualTo(0));
            Assert.That(pool.ActivePendingImpactCount, Is.EqualTo(0));
            Assert.That(pool.ActiveDecalCount, Is.EqualTo(0));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator ReducedGore_CancelsInFlightPendingImpactsBeforeLanding()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.4f);
            wall.transform.localScale = new Vector3(10f, 4f, 0.4f);
            _spawned.Add(wall);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            int scheduled = pool.ScheduleBallisticBloodSpray(
                new Vector3(0f, 1.4f, 0f),
                new Vector3(0f, 0f, 8.0f),
                rayCount: 3,
                severity01: 0.70f,
                seed: 101u);

            Assert.That(scheduled, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.ActivePendingImpactCount, Is.GreaterThanOrEqualTo(1));

            CoopGoreSettings.SetReducedGore(true, persist: false);
            Assert.That(pool.ActivePendingImpactCount, Is.EqualTo(0));

            for (int i = 0; i < 10; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.TotalBallisticImpactsLanded, Is.EqualTo(0));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator BallisticSchedulingAndLanding_AllocatesZeroBytesPerFrame()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.4f);
            wall.transform.localScale = new Vector3(10f, 4f, 0.4f);
            _spawned.Add(wall);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            // Warmup scheduling + wall/floor landings
            for (int w = 0; w < 10; w++)
            {
                pool.ScheduleBallisticBloodSpray(new Vector3(0f, 1.4f, 0f), new Vector3(0f, 0.1f, 8.0f), 3, 0.7f, (uint)(w + 1));
                pool.ScheduleBallisticBloodSpray(new Vector3(0f, 1.2f, 0f), new Vector3(0f, 0f, -4.5f), 2, 0.6f, (uint)(w + 100));
                for (int s = 0; s < 15; s++)
                    pool.StepPools(0.05f);
            }
            pool.ClearAll();

            // 10 warmup frames
            for (int w = 0; w < 10; w++)
            {
                pool.ScheduleBallisticBloodSpray(new Vector3(0f, 1.4f, 0f), new Vector3(0f, 0.1f, 8.0f), 3, 0.7f, (uint)(w + 200));
                pool.StepPools(1f / 60f);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if ((f % 4) == 0)
                {
                    pool.ScheduleBallisticBloodSpray(
                        new Vector3(0f, 1.4f, 0f),
                        (f & 4) == 0 ? new Vector3(0f, 0.1f, 8.0f) : new Vector3(0f, 0f, -4.5f),
                        rayCount: 3,
                        severity01: 0.7f,
                        seed: (uint)(f + 300));
                }
                pool.StepPools(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Ballistic trajectory raycasting, scheduling, and delayed surface landings must allocate 0 B/frame GC.");
        }

        private CoopExpandingBloodDecalPool CreateDecalPool()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("B2S03_DecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }
    }
}
