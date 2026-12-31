using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class F1_S02_SteppedBallisticsRicochetPenetration_PlayModeTests
    {
        private sealed class CapturingImpactListener : IBallisticSurfaceImpactListener
        {
            public readonly BallisticSurfaceImpactEvent[] Events = new BallisticSurfaceImpactEvent[64];
            public int Count { get; private set; }

            public void Clear()
            {
                Count = 0;
            }

            public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
            {
                if (Count < Events.Length)
                    Events[Count++] = impact;
            }
        }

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

        private CoopBallisticProjectilePool CreatePool(CapturingImpactListener listener)
        {
            var poolGo = new GameObject("BallisticProjectilePool");
            _spawned.Add(poolGo);
            var pool = poolGo.AddComponent<CoopBallisticProjectilePool>();
            pool.ResetTelemetryAndPool();
            pool.RegisterImpactListener(listener);
            return pool;
        }

        private static void StepUntilIdle(CoopBallisticProjectilePool pool, float dt = 0.01f, int maxSteps = 200)
        {
            for (int i = 0; i < maxSteps && pool.ActiveProjectileCount > 0; i++)
                pool.StepPool(dt);
        }

        [UnityTest]
        public IEnumerator SteppedProjectile_ExperiencesRealGravityDrop_OverLongDistance()
        {
            var listener = new CapturingImpactListener();
            CoopBallisticProjectilePool pool = CreatePool(listener);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1.6f, 40f);
            wall.transform.localScale = new Vector3(10f, 10f, 1f);
            wall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(wall);

            yield return null;
            Physics.SyncTransforms();

            pool.LaunchSingleProjectile(
                1u,
                0,
                1,
                new WeaponId("wpn_compact_45"),
                OverclockTier.Tier0,
                AmmoModType.None,
                new Vector3(0f, 1.6f, 0f),
                Vector3.forward,
                maxRangeMeters: 65f);

            StepUntilIdle(pool);

            Assert.That(listener.Count, Is.EqualTo(1));
            Assert.That(listener.Events[0].Role, Is.EqualTo(BallisticImpactRole.StandardEmbed));
            Assert.That(listener.Events[0].Point.y, Is.LessThan(1.52f));
        }

        [UnityTest]
        public IEnumerator LowAngleMetalHit_TriggersRicochetGouge_AndStrikesSecondaryWall()
        {
            var listener = new CapturingImpactListener();
            CoopBallisticProjectilePool pool = CreatePool(listener);

            // Metal plate angled 10 degrees relative to +Z ray (grazing angle = 10 deg -> reflects along (-sin 20, 0, cos 20))
            var metalPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            metalPlate.transform.position = new Vector3(0f, 1.6f, 5f);
            metalPlate.transform.rotation = Quaternion.Euler(0f, -10f, 0f);
            metalPlate.transform.localScale = new Vector3(0.05f, 4f, 6f);
            metalPlate.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            _spawned.Add(metalPlate);

            float reflAngleRad = 20f * Mathf.Deg2Rad;
            Vector3 approxReflDir = new Vector3(-Mathf.Sin(reflAngleRad), 0f, Mathf.Cos(reflAngleRad));
            var catchWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            catchWall.transform.position = new Vector3(0f, 1.6f, 5f) + approxReflDir * 4.5f;
            catchWall.transform.rotation = Quaternion.LookRotation(approxReflDir, Vector3.up);
            catchWall.transform.localScale = new Vector3(6f, 6f, 0.5f);
            catchWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(catchWall);

            yield return null;
            Physics.SyncTransforms();

            pool.LaunchSingleProjectile(
                10u,
                0,
                1,
                new WeaponId("wpn_m9_9mm"),
                OverclockTier.Tier0,
                AmmoModType.None,
                new Vector3(0f, 1.6f, 0f),
                Vector3.forward,
                maxRangeMeters: 75f);

            StepUntilIdle(pool);

            Assert.That(pool.TotalRicochets, Is.EqualTo(1));
            Assert.That(listener.Count, Is.EqualTo(2));
            Assert.That(listener.Events[0].Role, Is.EqualTo(BallisticImpactRole.RicochetGouge));
            Assert.That(listener.Events[0].SurfaceKind, Is.EqualTo(BallisticSurfaceKind.Metal));
            Assert.That(listener.Events[0].GrazingAngleDeg, Is.LessThan(15f));
            Assert.That(listener.Events[1].Role, Is.EqualTo(BallisticImpactRole.StandardEmbed));
            Assert.That(listener.Events[1].HitCollider, Is.EqualTo(catchWall.GetComponent<Collider>()));
        }

        [UnityTest]
        public IEnumerator RifleAndMagnum_PenetrateThinWoodPlankAndGlass_EmitEntryAndExit_WhileStoppingOnThickConcrete()
        {
            var listener = new CapturingImpactListener();
            CoopBallisticProjectilePool pool = CreatePool(listener);

            // 1. AR-556 through 0.08m Wood plank into back concrete wall
            var woodPlank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            woodPlank.transform.position = new Vector3(0f, 1.6f, 4f);
            woodPlank.transform.localScale = new Vector3(4f, 4f, 0.08f);
            woodPlank.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            _spawned.Add(woodPlank);

            var backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backWall.transform.position = new Vector3(0f, 1.6f, 7f);
            backWall.transform.localScale = new Vector3(6f, 6f, 0.5f);
            backWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(backWall);

            yield return null;
            Physics.SyncTransforms();

            pool.LaunchSingleProjectile(
                20u,
                0,
                1,
                new WeaponId("wpn_ar556_carbine"),
                OverclockTier.Tier0,
                AmmoModType.None,
                new Vector3(0f, 1.6f, 0f),
                Vector3.forward,
                maxRangeMeters: 95f);

            StepUntilIdle(pool);

            Assert.That(pool.TotalMaterialPenetrations, Is.EqualTo(1));
            Assert.That(listener.Count, Is.EqualTo(3));
            Assert.That(listener.Events[0].Role, Is.EqualTo(BallisticImpactRole.PenetrationEntry));
            Assert.That(listener.Events[0].SurfaceKind, Is.EqualTo(BallisticSurfaceKind.Wood));
            Assert.That(listener.Events[1].Role, Is.EqualTo(BallisticImpactRole.PenetrationExit));
            Assert.That(listener.Events[1].SurfaceKind, Is.EqualTo(BallisticSurfaceKind.Wood));
            Assert.That(listener.Events[2].Role, Is.EqualTo(BallisticImpactRole.StandardEmbed));
            Assert.That(listener.Events[2].HitCollider, Is.EqualTo(backWall.GetComponent<Collider>()));

            // 2. M9 through 0.02m Glass pane retains >= 0.85 energy
            woodPlank.SetActive(false);
            var glassPane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glassPane.transform.position = new Vector3(0f, 1.6f, 4f);
            glassPane.transform.localScale = new Vector3(4f, 4f, 0.02f);
            glassPane.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Glass;
            _spawned.Add(glassPane);
            Physics.SyncTransforms();

            pool.ResetTelemetryAndPool();
            listener.Clear();

            pool.LaunchSingleProjectile(
                21u,
                0,
                1,
                new WeaponId("wpn_m9_9mm"),
                OverclockTier.Tier0,
                AmmoModType.None,
                new Vector3(0f, 1.6f, 0f),
                Vector3.forward,
                maxRangeMeters: 75f);

            StepUntilIdle(pool);

            Assert.That(pool.TotalMaterialPenetrations, Is.EqualTo(1));
            Assert.That(listener.Count, Is.EqualTo(3));
            Assert.That(listener.Events[0].Role, Is.EqualTo(BallisticImpactRole.PenetrationEntry));
            Assert.That(listener.Events[1].Role, Is.EqualTo(BallisticImpactRole.PenetrationExit));
            Assert.That(listener.Events[1].EnergyRatio01, Is.GreaterThanOrEqualTo(0.85f));
            Assert.That(listener.Events[2].Role, Is.EqualTo(BallisticImpactRole.StandardEmbed));

            // 3. MK14 stops cleanly on 1.0m thick Concrete wall
            glassPane.SetActive(false);
            var thickConcrete = GameObject.CreatePrimitive(PrimitiveType.Cube);
            thickConcrete.transform.position = new Vector3(0f, 1.6f, 4f);
            thickConcrete.transform.localScale = new Vector3(4f, 4f, 1.0f);
            thickConcrete.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(thickConcrete);
            Physics.SyncTransforms();

            pool.ResetTelemetryAndPool();
            listener.Clear();

            pool.LaunchSingleProjectile(
                22u,
                0,
                1,
                new WeaponId("wpn_mk14_scout"),
                OverclockTier.Tier0,
                AmmoModType.None,
                new Vector3(0f, 1.6f, 0f),
                Vector3.forward,
                maxRangeMeters: 125f);

            StepUntilIdle(pool);

            Assert.That(pool.TotalMaterialPenetrations, Is.EqualTo(0));
            Assert.That(listener.Count, Is.EqualTo(1));
            Assert.That(listener.Events[0].Role, Is.EqualTo(BallisticImpactRole.StandardEmbed));
            Assert.That(listener.Events[0].HitCollider, Is.EqualTo(thickConcrete.GetComponent<Collider>()));
        }

        [UnityTest]
        public IEnumerator CloseRangeShotgunM870_GroupsIntoClusterCenterAndSatellites()
        {
            var listener = new CapturingImpactListener();
            CoopBallisticProjectilePool pool = CreatePool(listener);

            var host = new GameObject("ShotgunClusterHost");
            _spawned.Add(host);
            var adapter = host.AddComponent<WeaponRuntimeAdapter>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);
            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 0f, 2.5f);
            wall.transform.localScale = new Vector3(8f, 8f, 1f);
            wall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(wall);

            yield return null;
            Physics.SyncTransforms();

            Assert.That(adapter.TryFire(50u, Vector3.zero, Vector3.forward, out _), Is.True);

            int centers = 0;
            int satellites = 0;
            for (int i = 0; i < listener.Count; i++)
            {
                if (listener.Events[i].Role == BallisticImpactRole.ShotgunClusterCenter)
                    centers++;
                else if (listener.Events[i].Role == BallisticImpactRole.ShotgunClusterSatellite)
                    satellites++;
            }

            Assert.That(centers, Is.EqualTo(1));
            Assert.That(satellites, Is.EqualTo(7));

            // Move wall to 10m (> 4.5m cluster range) -> individual StandardEmbed impacts
            wall.transform.position = new Vector3(0f, 0f, 10.0f);
            Physics.SyncTransforms();
            listener.Clear();
            adapter.TickDriver(2.0f, hasQuickHands: false);

            Assert.That(adapter.TryFire(51u, Vector3.zero, Vector3.forward, out _), Is.True);

            int embeds = 0;
            int clusterAny = 0;
            for (int i = 0; i < listener.Count; i++)
            {
                if (listener.Events[i].Role == BallisticImpactRole.StandardEmbed)
                    embeds++;
                else if (listener.Events[i].Role == BallisticImpactRole.ShotgunClusterCenter ||
                         listener.Events[i].Role == BallisticImpactRole.ShotgunClusterSatellite)
                    clusterAny++;
            }

            Assert.That(clusterAny, Is.EqualTo(0));
            Assert.That(embeds, Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator FullSteppedBallisticsRicochetAndPenetration_AllocatesZeroBytesPerFrame()
        {
            var listener = new CapturingImpactListener();
            CoopBallisticProjectilePool pool = CreatePool(listener);

            var metalPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            metalPlate.transform.position = new Vector3(-4f, 1.6f, 5f);
            metalPlate.transform.rotation = Quaternion.Euler(0f, -10f, 0f);
            metalPlate.transform.localScale = new Vector3(0.05f, 4f, 6f);
            metalPlate.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            _spawned.Add(metalPlate);

            var woodPlank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            woodPlank.transform.position = new Vector3(4f, 1.6f, 5f);
            woodPlank.transform.localScale = new Vector3(4f, 4f, 0.08f);
            woodPlank.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            _spawned.Add(woodPlank);

            var backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backWall.transform.position = new Vector3(0f, 1.6f, 12f);
            backWall.transform.localScale = new Vector3(24f, 8f, 1f);
            backWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(backWall);

            yield return null;
            Physics.SyncTransforms();

            var m9Id = new WeaponId("wpn_m9_9mm");
            var arId = new WeaponId("wpn_ar556_carbine");
            Vector3 metalOrigin = new Vector3(-4f, 1.6f, 0f);
            Vector3 woodOrigin = new Vector3(4f, 1.6f, 0f);

            // Warmup 10 shots
            for (int w = 0; w < 10; w++)
            {
                if ((w & 1) == 0)
                    pool.LaunchSingleProjectile((uint)(w + 1), 0, 1, m9Id, OverclockTier.Tier0, AmmoModType.None, metalOrigin, Vector3.forward, 75f);
                else
                    pool.LaunchSingleProjectile((uint)(w + 1), 0, 1, arId, OverclockTier.Tier0, AmmoModType.None, woodOrigin, Vector3.forward, 95f);
                StepUntilIdle(pool);
            }

            pool.ResetTelemetryAndPool();
            listener.Clear();

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int f = 0; f < 60; f++)
            {
                if ((f & 1) == 0)
                    pool.LaunchSingleProjectile((uint)(100 + f), 0, 1, m9Id, OverclockTier.Tier0, AmmoModType.None, metalOrigin, Vector3.forward, 75f);
                else
                    pool.LaunchSingleProjectile((uint)(100 + f), 0, 1, arId, OverclockTier.Tier0, AmmoModType.None, woodOrigin, Vector3.forward, 95f);

                pool.StepPool(0.016f);
                if ((f % 6) == 5)
                    listener.Clear();
            }
            StepUntilIdle(pool, 0.016f, 120);

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "96-slot stepped ballistics, ricochets, and material penetrations must allocate 0 bytes per frame.");
            Assert.That(pool.TotalRicochets, Is.GreaterThan(0));
            Assert.That(pool.TotalMaterialPenetrations, Is.GreaterThan(0));
        }
    }
}
