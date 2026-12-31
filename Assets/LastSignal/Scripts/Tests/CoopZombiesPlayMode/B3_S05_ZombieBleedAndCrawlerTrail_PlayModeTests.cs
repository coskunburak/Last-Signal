using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class B3_S05_ZombieBleedAndCrawlerTrail_PlayModeTests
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
        public IEnumerator WoundedAndCrawlerMovement_DepositsFloorBleedAndElongatedCrawlerDragMarks()
        {
            CreateFloor();
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            CoopZombieBleedTrailEmitter emitter = CreateEmitter(new Vector3(0f, 0f, 0f));
            yield return null;

            // Healthy (1.0 HP) moving 3m -> 0 marks
            Vector3 pos = Vector3.zero;
            for (int i = 0; i < 15; i++)
            {
                pos += new Vector3(0f, 0f, 0.2f);
                emitter.StepTrail(pos, 0.15f, healthRatio01: 1.0f, isDead: false, isCrawler: false, dismemberMask: 0);
            }
            Assert.That(pool.ActiveBleedTrailCount, Is.EqualTo(0));

            // Wounded (0.45 HP) moving 2.0m in 0.2m increments -> >= 2 compact marks
            for (int i = 0; i < 10; i++)
            {
                pos += new Vector3(0f, 0f, 0.2f);
                emitter.StepTrail(pos, 0.15f, healthRatio01: 0.45f, isDead: false, isCrawler: false, dismemberMask: 0);
            }
            Assert.That(pool.ActiveBleedTrailCount, Is.GreaterThanOrEqualTo(2));

            // Crawler moving 1.5m along +Z -> elongated drag decals (size.y > size.x * 1.5f)
            int countBeforeCrawl = pool.TotalBleedTrailsPlaced;
            for (int i = 0; i < 8; i++)
            {
                pos += new Vector3(0f, 0f, 0.2f);
                emitter.StepTrail(pos, 0.16f, healthRatio01: 0.35f, isDead: false, isCrawler: true, dismemberMask: 0);
            }

            Assert.That(pool.TotalBleedTrailsPlaced, Is.GreaterThan(countBeforeCrawl));
            DecalProjector dragProj = pool.GetBleedTrailProjector(pool.LastBleedTrailSlotIndex);
            Assert.That(dragProj, Is.Not.Null);
            Assert.That(dragProj.size.y, Is.GreaterThan(dragProj.size.x * 1.5f),
                $"Crawler drag smear must elongate along crawl travel (x={dragProj.size.x:F3}, y={dragProj.size.y:F3}).");
            Assert.That(Vector3.Dot(dragProj.transform.up, Vector3.forward), Is.GreaterThan(0.95f));
        }

        [UnityTest]
        public IEnumerator TeleportReset_NeverPaintsStreakAcrossMap()
        {
            CreateFloor();
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            CoopZombieBleedTrailEmitter emitter = CreateEmitter(new Vector3(0f, 0f, 0f));
            yield return null;

            emitter.ResetTrail(new Vector3(0f, 0f, 20f));
            bool emitted = emitter.StepTrail(new Vector3(0f, 0f, 20f), 0.15f, 0.25f, false, true, 0);
            Assert.That(emitted, Is.False);
            Assert.That(pool.ActiveBleedTrailCount, Is.EqualTo(0));
            Assert.That(pool.TotalBleedTrailsPlaced, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator CorpseCollapse_SpawnsSingleExpandingFloorPool()
        {
            CreateFloor();
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            CoopZombieBleedTrailEmitter emitter = CreateEmitter(new Vector3(0f, 0f, 0f));
            yield return null;

            emitter.NotifyCorpseCollapsed(new Vector3(0f, 0f, 0f));
            emitter.NotifyCorpseCollapsed(new Vector3(0f, 0f, 0f));

            Assert.That(pool.TotalDecalsPlaced, Is.EqualTo(1));
            Assert.That(pool.ActiveDecalCount, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator FortyWoundedAndCrawlerZombies_SteadyStateBleedTick_AllocatesZeroBytesPerFrame()
        {
            CreateFloor();
            CoopExpandingBloodDecalPool pool = CreateDecalPool();

            const int zombieCount = 40;
            var emitters = new CoopZombieBleedTrailEmitter[zombieCount];
            var positions = new Vector3[zombieCount];
            for (int i = 0; i < zombieCount; i++)
            {
                positions[i] = new Vector3((i % 8) * 1.5f - 5f, 0f, (i / 8) * 1.5f - 3f);
                emitters[i] = CreateEmitter(positions[i]);
            }
            yield return null;

            // Warmup all 40 emitters and pool stepping
            for (int w = 0; w < 10; w++)
            {
                for (int i = 0; i < zombieCount; i++)
                {
                    positions[i].z += 0.12f;
                    emitters[i].StepTrail(positions[i], 0.05f, 0.35f, false, (i & 1) == 0, 0);
                }
                pool.StepPools(0.05f);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                for (int i = 0; i < zombieCount; i++)
                {
                    positions[i].z += 0.06f;
                    emitters[i].StepTrail(positions[i], 1f / 60f, 0.35f, false, (i & 1) == 0, 0);
                }
                pool.StepPools(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "40 wounded & crawler bleed trail emitters + pool step must allocate 0 B/frame GC.");
        }

        private void CreateFloor()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(60f, 1f, 60f);
            _spawned.Add(floor);
            Physics.SyncTransforms();
        }

        private CoopExpandingBloodDecalPool CreateDecalPool()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("B3S05_DecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopZombieBleedTrailEmitter CreateEmitter(Vector3 startPos)
        {
            var go = new GameObject("B3S05_ZombieEmitter");
            go.transform.position = startPos;
            _spawned.Add(go);
            var emitter = go.AddComponent<CoopZombieBleedTrailEmitter>();
            emitter.ResetTrail(startPos);
            return emitter;
        }
    }
}
