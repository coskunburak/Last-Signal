using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class B4_S06_UnifiedBloodPoolAndQuality_PlayModeTests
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
        public IEnumerator ApplyQualityPreset_EnforcesExactSlotCapsAndImmediateDowngradeCleanup()
        {
            CreateFloor();
            CoopExpandingBloodDecalPool pool = CreateExpandingPool();
            yield return null;

            pool.ApplyQualityPreset(LightingQualityPreset.High);
            Assert.That(pool.CurrentQualityPreset, Is.EqualTo(LightingQualityPreset.High));
            Assert.That(pool.ActiveBudget.TotalMaxActiveDecals, Is.EqualTo(120));

            // Saturate High across all 4 sub-pools
            for (int i = 0; i < 24; i++)
                pool.SpawnExpandingFloorPool(new Vector3(i * 0.4f, 0f, 0f));
            for (int i = 0; i < 24; i++)
                pool.SpawnAnimatedWallDrip(new Vector3(i * 0.4f, 1.2f, 2f), Vector3.back);
            for (int i = 0; i < 36; i++)
                pool.SpawnBleedTrailMark(new Vector3(i * 0.3f, 0f, 1f), Vector3.forward, isCrawlerDrag: true, severity01: 0.9f);
            pool.SpawnGroundBloodSplatterCluster(Vector3.zero, Vector3.forward, 12);
            pool.SpawnGroundBloodSplatterCluster(Vector3.right * 2f, Vector3.forward, 12);

            Assert.That(pool.ActiveDecalCount, Is.EqualTo(24));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(24));
            Assert.That(pool.ActiveBleedTrailCount, Is.EqualTo(36));

            // Downgrade High -> Medium -> immediately enforces caps (16, 20, 12, 12 -> <= 60 total)
            pool.ApplyQualityPreset(LightingQualityPreset.Medium);
            Assert.That(pool.ActiveDecalCount, Is.LessThanOrEqualTo(16));
            Assert.That(pool.ActiveDripDecalCount, Is.LessThanOrEqualTo(20));
            Assert.That(pool.ActiveWallDripCount, Is.LessThanOrEqualTo(12));
            Assert.That(pool.ActiveBleedTrailCount, Is.LessThanOrEqualTo(12));
            Assert.That(pool.TotalActiveDecals, Is.LessThanOrEqualTo(60));

            // Downgrade Medium -> Low -> wall drips & bleed trails immediately cleared, total <= 24
            pool.ApplyQualityPreset(LightingQualityPreset.Low);
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
            Assert.That(pool.ActiveBleedTrailCount, Is.EqualTo(0));
            Assert.That(pool.ActiveDecalCount, Is.LessThanOrEqualTo(12));
            Assert.That(pool.ActiveDripDecalCount, Is.LessThanOrEqualTo(12));
            Assert.That(pool.TotalActiveDecals, Is.LessThanOrEqualTo(24));
            Assert.That(pool.SpawnAnimatedWallDrip(new Vector3(0f, 1.2f, 2f), Vector3.back), Is.EqualTo(-1));
            Assert.That(pool.SpawnBleedTrailMark(Vector3.zero, Vector3.forward, true, 0.9f), Is.EqualTo(-1));

            // Restore High cleanly
            pool.ApplyQualityPreset(LightingQualityPreset.High);
            Assert.That(pool.ActiveBudget.TotalMaxActiveDecals, Is.EqualTo(120));
            Assert.That(pool.SpawnAnimatedWallDrip(new Vector3(0f, 1.2f, 2f), Vector3.back), Is.GreaterThanOrEqualTo(0));
        }

        [UnityTest]
        public IEnumerator CoopGoreVfxPool_DelegatesToExpandingPoolWhenPresent_EliminatingDuplicateProjectors()
        {
            CreateFloor();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.2f);
            wall.transform.localScale = new Vector3(10f, 4f, 0.4f);
            _spawned.Add(wall);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool expandingPool = CreateExpandingPool();
            CoopGoreVfxPool gorePool = CreateGoreVfxPool();
            yield return null;

            int slot = gorePool.ProjectBloodDecal(new Vector3(0f, 1.4f, 0f), Vector3.forward, 1.0f);
            Assert.That(slot, Is.GreaterThanOrEqualTo(0));
            Assert.That(gorePool.TotalDecalsPlaced, Is.EqualTo(1));
            Assert.That(gorePool.ActiveDecalCount, Is.EqualTo(0),
                "CoopGoreVfxPool must delegate into CoopExpandingBloodDecalPool rather than activating duplicate internal projectors.");

            for (int i = 0; i < 10; i++)
                expandingPool.StepPools(0.05f);

            Assert.That(expandingPool.ActiveDecalCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(expandingPool.ActiveWallDripCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(expandingPool.TotalBallisticImpactsLanded, Is.GreaterThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator QualityTierSwitchingAndStepping_AllocatesZeroBytesPerFrame()
        {
            CreateFloor();
            CoopExpandingBloodDecalPool pool = CreateExpandingPool();
            yield return null;

            // Warmup all preset transitions and stepping paths
            pool.ApplyQualityPreset(LightingQualityPreset.High);
            pool.SpawnExpandingFloorPool(Vector3.zero);
            pool.SpawnAnimatedWallDrip(new Vector3(0f, 1.2f, 2f), Vector3.back);
            pool.SpawnBleedTrailMark(Vector3.zero, Vector3.forward, true, 0.9f);
            pool.ApplyQualityPreset(LightingQualityPreset.Medium);
            pool.ApplyQualityPreset(LightingQualityPreset.Low);
            pool.ApplyQualityPreset(LightingQualityPreset.High);
            pool.StepPools(1f / 60f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10) pool.ApplyQualityPreset(LightingQualityPreset.Medium);
                else if (f == 25) pool.ApplyQualityPreset(LightingQualityPreset.Low);
                else if (f == 40) pool.ApplyQualityPreset(LightingQualityPreset.High);

                pool.StepPools(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Quality-tier preset switching and unified blood pool stepping must allocate 0 B/frame GC.");
        }

        private void CreateFloor()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);
            Physics.SyncTransforms();
        }

        private CoopExpandingBloodDecalPool CreateExpandingPool()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("B4S06_ExpandingPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopGoreVfxPool CreateGoreVfxPool()
        {
            if (CoopGoreVfxPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreVfxPool.Instance.gameObject);

            var go = new GameObject("B4S06_GoreVfxPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopGoreVfxPool>();
            pool.EnsurePrewarmed();
            return pool;
        }
    }
}
