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
    public sealed class B1_S02_WallDripSubPool_PlayModeTests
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
        public IEnumerator WallDripSubPool_AlignsWithGravity_AnimatesDripAndDry_AndSpawnsWallBasePuddle()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            _spawned.Add(floor);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.2f);
            wall.transform.localScale = new Vector3(8f, 4f, 0.4f);
            _spawned.Add(wall);

            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            int slot = pool.SpawnAnimatedWallDrip(
                new Vector3(0f, 1.2f, 1.95f),
                new Vector3(0f, 0f, -1f),
                widthMeters: 0.85f,
                severity01: 0.70f);

            Assert.That(slot, Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(1));
            Assert.That(pool.TotalWallDripsPlaced, Is.EqualTo(1));

            DecalProjector proj = pool.GetWallDripProjector(slot);
            Assert.That(proj, Is.Not.Null);
            Assert.That(Vector3.Dot(proj.transform.up, Vector3.up), Is.GreaterThan(0.99f),
                "Wall-drip decal must lock its local +Y up-vector to world gravity.");
            Assert.That(pool.GetWallDripProgress(slot), Is.EqualTo(0f));

            // Step 1.0s -> mid gravity slide
            for (int i = 0; i < 20; i++)
                pool.StepPools(0.05f);

            float midDrip = pool.GetWallDripProgress(slot);
            Assert.That(midDrip, Is.InRange(0.40f, 0.96f),
                $"Expected mid gravity drip progress in (0.40..0.96), was {midDrip:F3}.");

            // Step another 2.8s (3.8s total > MaxWallDripDurationSec) -> drip completes and spawns 1 wall-base puddle
            for (int i = 0; i < 56; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.GetWallDripProgress(slot), Is.GreaterThanOrEqualTo(0.95f));
            Assert.That(pool.TotalWallBasePuddlesSpawned, Is.EqualTo(1));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(1));

            // Step past wet hold (12s) + ~10s drying (3.8s + 18.2s = 22.0s total)
            for (int i = 0; i < 364; i++)
                pool.StepPools(0.05f);

            float dryProgress = pool.GetSlotDryProgress(slot, isWallDrip: true);
            Assert.That(dryProgress, Is.GreaterThan(0.25f),
                $"Wall drip should coagulate visibly after passing wet hold window (was {dryProgress:F3}).");
        }

        [UnityTest]
        public IEnumerator ProjectWallExitSplatter_RequireSolidSurfaceTrue_NeverSpawnsFloatingAirDecals()
        {
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            int slot = pool.ProjectWallExitSplatter(
                new Vector3(0f, 1.5f, 0f),
                Vector3.forward,
                sizeScale: 1.0f,
                requireSolidSurface: true);

            Assert.That(slot, Is.EqualTo(-1));
            Assert.That(pool.ActiveDecalCount, Is.EqualTo(0));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator WallDripAndDryingStepPools_AllocatesZeroBytesPerFrame()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            _spawned.Add(floor);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            // Warm up all code paths including shader property writes and puddle spawn
            for (int i = 0; i < 4; i++)
            {
                pool.SpawnExpandingFloorPool(new Vector3(i * 0.5f, 0.1f, 0f));
                pool.SpawnAnimatedWallDrip(new Vector3(i * 0.5f, 1.2f, 2f), Vector3.back);
            }
            for (int w = 0; w < 80; w++)
                pool.StepPools(0.05f);
            pool.ClearAll();

            for (int i = 0; i < 8; i++)
            {
                pool.SpawnExpandingFloorPool(new Vector3(i * 0.4f, 0.1f, 0f));
                pool.SpawnAnimatedWallDrip(new Vector3(i * 0.4f, 1.2f, 2f), Vector3.back);
            }

            // 5 warmup frames at 60Hz before measuring
            for (int w = 0; w < 5; w++)
                pool.StepPools(1f / 60f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
                pool.StepPools(1f / 60f);
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Wall-drip progression, coagulation drying, and wall-base puddle triggers must allocate 0 B/frame GC.");
        }

        [UnityTest]
        public IEnumerator ReducedGoreToggle_ClearsWallDripsImmediatelyAndBlocksNewSpawns()
        {
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            int slot = pool.SpawnAnimatedWallDrip(new Vector3(0f, 1.2f, 2f), Vector3.back);
            Assert.That(slot, Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(1));

            CoopGoreSettings.SetReducedGore(true, persist: false);
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));

            int blockedSlot = pool.SpawnAnimatedWallDrip(new Vector3(0f, 1.2f, 2f), Vector3.back);
            Assert.That(blockedSlot, Is.EqualTo(-1));
            Assert.That(pool.ActiveWallDripCount, Is.EqualTo(0));
        }

        private CoopExpandingBloodDecalPool CreateDecalPool()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("B1S02_DecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }
    }
}
