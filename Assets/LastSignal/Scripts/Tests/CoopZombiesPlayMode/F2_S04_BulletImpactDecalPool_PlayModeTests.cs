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
    public sealed class F2_S04_BulletImpactDecalPool_PlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private CoopBulletImpactDecalPool CreateDecalPool()
        {
            var go = new GameObject("BulletImpactDecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopBulletImpactDecalPool>();
            pool.EnsurePrewarmed();
            pool.ResetAllDecals();
            return pool;
        }

        private static BallisticSurfaceImpactEvent MakeImpact(
            uint shotId,
            int pelletIdx,
            WeaponId weaponId,
            Vector3 point,
            Vector3 normal,
            BallisticSurfaceKind surface,
            BallisticImpactRole role,
            Collider hitCollider,
            Rigidbody rb = null,
            AmmoModType ammoMod = AmmoModType.None)
        {
            return new BallisticSurfaceImpactEvent(
                shotId,
                pelletIdx,
                role == BallisticImpactRole.ShotgunClusterCenter || role == BallisticImpactRole.ShotgunClusterSatellite ? 8 : 1,
                weaponId,
                OverclockTier.Tier0,
                ammoMod,
                point,
                normal,
                Vector3.forward,
                Vector3.zero,
                3.0f,
                90f,
                1.0f,
                5f,
                25f,
                surface,
                role,
                hitCollider,
                rb,
                isRemoteCosmeticOnly: false);
        }

        [UnityTest]
        public IEnumerator ShotgunCloseCluster_SpawnsShreddedBlastDecal_AndSatellites_WithinBudget()
        {
            CoopBulletImpactDecalPool pool = CreateDecalPool();

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1.5f, 5f);
            wall.transform.localScale = new Vector3(8f, 6f, 0.5f);
            Collider wallCol = wall.GetComponent<Collider>();
            _spawned.Add(wall);

            yield return null;
            Physics.SyncTransforms();

            var m870Id = new WeaponId("wpn_m870_pump");
            var centerImpact = MakeImpact(
                100u, 0, m870Id,
                new Vector3(0f, 1.5f, 4.75f),
                Vector3.back,
                BallisticSurfaceKind.Concrete,
                BallisticImpactRole.ShotgunClusterCenter,
                wallCol);
            pool.OnBallisticSurfaceImpact(in centerImpact);

            Assert.That(pool.LastPlacedProjector, Is.Not.Null);
            Assert.That(pool.LastPlacedProjector.size.x, Is.InRange(0.34f, 0.44f));
            Texture baseMap = pool.LastPlacedProjector.material.GetTexture(CoopBulletImpactAssetLibrary.BaseMapId);
            Assert.That(baseMap, Is.Not.Null);
            Assert.That(baseMap.name, Does.Contain("T_LS_BulletImpact_Special"));

            // Inner satellite (< 0.14m from center) must be skipped; outer satellites (>= 0.14m) placed
            var innerSat = MakeImpact(
                100u, 1, m870Id,
                new Vector3(0.05f, 1.5f, 4.75f),
                Vector3.back,
                BallisticSurfaceKind.Concrete,
                BallisticImpactRole.ShotgunClusterSatellite,
                wallCol);
            var outerSat1 = MakeImpact(
                100u, 2, m870Id,
                new Vector3(0.22f, 1.5f, 4.75f),
                Vector3.back,
                BallisticSurfaceKind.Concrete,
                BallisticImpactRole.ShotgunClusterSatellite,
                wallCol);
            var outerSat2 = MakeImpact(
                100u, 3, m870Id,
                new Vector3(-0.24f, 1.5f, 4.75f),
                Vector3.back,
                BallisticSurfaceKind.Concrete,
                BallisticImpactRole.ShotgunClusterSatellite,
                wallCol);

            pool.OnBallisticSurfaceImpact(in innerSat);
            pool.OnBallisticSurfaceImpact(in outerSat1);
            pool.OnBallisticSurfaceImpact(in outerSat2);

            Assert.That(pool.TotalActiveDecalCount, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator EdgeOverhangGuard_ShrinksOrRejectsLargeCraterOnThinPillarEdge()
        {
            CoopBulletImpactDecalPool pool = CreateDecalPool();

            var thinPillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            thinPillar.transform.position = new Vector3(0f, 1.5f, 5f);
            thinPillar.transform.localScale = new Vector3(0.20f, 4.0f, 0.20f);
            Collider pillarCol = thinPillar.GetComponent<Collider>();
            _spawned.Add(thinPillar);

            yield return null;
            Physics.SyncTransforms();

            var m870Id = new WeaponId("wpn_m870_pump");

            // Center hit on 0.20m pillar with 0.38m blast -> shrinks cleanly to fit pillar width
            var centeredHit = MakeImpact(
                200u, 0, m870Id,
                new Vector3(0f, 1.5f, 4.90f),
                Vector3.back,
                BallisticSurfaceKind.Concrete,
                BallisticImpactRole.ShotgunClusterCenter,
                pillarCol);
            pool.OnBallisticSurfaceImpact(in centeredHit);

            Assert.That(pool.TotalEdgeOverhangShrinks, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.LastPlacedProjector, Is.Not.Null);
            Assert.That(pool.LastPlacedProjector.size.x, Is.LessThanOrEqualTo(0.20f));

            // Sharp corner hit right on x = +0.095m edge -> rejected cleanly with zero overhang
            int countBeforeEdgeHit = pool.TotalActiveDecalCount;
            var edgeHit = MakeImpact(
                201u, 0, m870Id,
                new Vector3(0.095f, 1.5f, 4.90f),
                Vector3.back,
                BallisticSurfaceKind.Concrete,
                BallisticImpactRole.ShotgunClusterCenter,
                pillarCol);
            pool.OnBallisticSurfaceImpact(in edgeHit);

            Assert.That(pool.TotalEdgeOverhangRejections, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.TotalActiveDecalCount, Is.EqualTo(countBeforeEdgeHit));
        }

        [UnityTest]
        public IEnumerator CumulativeSpalling_ThreeStackedConcreteHits_UpgradesExistingDecalInsteadOfAllocatingNewSlots()
        {
            CoopBulletImpactDecalPool pool = CreateDecalPool();

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1.5f, 5f);
            wall.transform.localScale = new Vector3(8f, 6f, 0.5f);
            Collider wallCol = wall.GetComponent<Collider>();
            _spawned.Add(wall);

            yield return null;
            Physics.SyncTransforms();

            var m9Id = new WeaponId("wpn_m9_9mm");
            for (uint s = 1; s <= 4; s++)
            {
                var hit = MakeImpact(
                    s, 0, m9Id,
                    new Vector3(0.02f * (s - 1), 1.5f, 4.75f),
                    Vector3.back,
                    BallisticSurfaceKind.Concrete,
                    BallisticImpactRole.StandardEmbed,
                    wallCol);
                pool.OnBallisticSurfaceImpact(in hit);
            }

            Assert.That(pool.ActiveStandardDecalCount, Is.EqualTo(1));
            Assert.That(pool.TotalCumulativeSpallUpgrades, Is.GreaterThanOrEqualTo(1));
            Assert.That(pool.LastPlacedProjector.uvBias, Is.EqualTo(new Vector2(0.5f, 0.5f)));
        }

        [UnityTest]
        public IEnumerator CoolingGlowSubPool_AnimatesArcAndMetalEmberToZero_AndPropTrackingFollowsMovingBox()
        {
            CoopBulletImpactDecalPool pool = CreateDecalPool();

            var movingBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
            movingBox.transform.position = new Vector3(0f, 1.5f, 5f);
            movingBox.transform.localScale = new Vector3(1.5f, 1.5f, 1.5f);
            var rb = movingBox.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            Collider boxCol = movingBox.GetComponent<Collider>();
            _spawned.Add(movingBox);

            yield return null;
            Physics.SyncTransforms();

            var arcId = new WeaponId("wpn_arc_disruptor");
            var arcHit = MakeImpact(
                300u, 0, arcId,
                new Vector3(0f, 1.5f, 4.25f),
                Vector3.back,
                BallisticSurfaceKind.Metal,
                BallisticImpactRole.StandardEmbed,
                boxCol,
                rb);
            pool.OnBallisticSurfaceImpact(in arcHit);

            Assert.That(pool.ActiveCoolingDecalCount, Is.EqualTo(1));
            Material coolingMat = pool.LastPlacedCoolingMaterial;
            Assert.That(coolingMat, Is.Not.Null);
            Assert.That(coolingMat.GetFloat(CoopBulletImpactAssetLibrary.HeatGlowIntensityId), Is.GreaterThan(0.8f));

            // Move & rotate the rigidbody box -> attached decal must follow cleanly
            Transform decalTr = pool.LastPlacedProjector.transform;
            Vector3 initialDecalPos = decalTr.position;
            movingBox.transform.position = new Vector3(2.5f, 2.0f, 6.0f);
            movingBox.transform.Rotate(0f, 45f, 0f, Space.World);
            Physics.SyncTransforms();

            pool.StepPools(0.5f);
            Assert.That(Vector3.Distance(decalTr.position, initialDecalPos), Is.GreaterThan(1.5f));

            // Step past Arc heat glow duration (1.80s) -> intensity cools to 0
            pool.StepPools(1.6f);
            Assert.That(coolingMat.GetFloat(CoopBulletImpactAssetLibrary.HeatGlowIntensityId), Is.EqualTo(0f));

            // Deactivate moving box -> attached decal deactivates cleanly
            movingBox.SetActive(false);
            pool.StepPools(0.016f);
            Assert.That(pool.ActiveCoolingDecalCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator Full96SlotBulletDecalPool_SteppingAndSpawning_AllocatesZeroBytesPerFrame()
        {
            CoopBulletImpactDecalPool pool = CreateDecalPool();

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1.5f, 5f);
            wall.transform.localScale = new Vector3(16f, 8f, 0.5f);
            Collider wallCol = wall.GetComponent<Collider>();
            _spawned.Add(wall);

            yield return null;
            Physics.SyncTransforms();

            var arId = new WeaponId("wpn_ar556_carbine");
            var arcId = new WeaponId("wpn_arc_disruptor");

            // Warmup mixed impacts across standard + cooling slots
            for (int w = 0; w < 10; w++)
            {
                var pos = new Vector3(-4f + w * 0.8f, 1.5f, 4.75f);
                var imp = MakeImpact(
                    (uint)(w + 1), 0, (w & 1) == 0 ? arId : arcId,
                    pos, Vector3.back,
                    (w & 1) == 0 ? BallisticSurfaceKind.Concrete : BallisticSurfaceKind.Metal,
                    BallisticImpactRole.StandardEmbed, wallCol);
                pool.OnBallisticSurfaceImpact(in imp);
                pool.StepPools(0.016f);
            }

            pool.ResetAllDecals();

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int i = 0; i < 60; i++)
            {
                if ((i & 1) == 0)
                {
                    float x = -6f + (i % 15) * 0.8f;
                    float y = 0.5f + (i / 15) * 0.8f;
                    var imp = MakeImpact(
                        (uint)(100 + i), 0, (i % 4) == 0 ? arcId : arId,
                        new Vector3(x, y, 4.75f), Vector3.back,
                        (i % 4) == 0 ? BallisticSurfaceKind.Metal : BallisticSurfaceKind.Concrete,
                        BallisticImpactRole.StandardEmbed, wallCol);
                    pool.OnBallisticSurfaceImpact(in imp);
                }

                pool.StepPools(0.016f);
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "96-slot bullet decal pool spawning and stepping must allocate 0 bytes per frame.");
        }
    }
}
