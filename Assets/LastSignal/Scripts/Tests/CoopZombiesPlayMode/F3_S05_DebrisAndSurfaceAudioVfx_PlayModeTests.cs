using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class F3_S05_DebrisAndSurfaceAudioVfx_PlayModeTests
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

        private static BallisticSurfaceImpactEvent MakeImpact(
            uint shotId,
            int pelletIdx,
            WeaponId weaponId,
            Vector3 point,
            Vector3 normal,
            Vector3 incomingDir,
            Vector3 reflectedDir,
            BallisticSurfaceKind surface,
            BallisticImpactRole role)
        {
            return new BallisticSurfaceImpactEvent(
                shotId,
                pelletIdx,
                8,
                weaponId,
                OverclockTier.Tier0,
                AmmoModType.None,
                point,
                normal,
                incomingDir,
                reflectedDir,
                5.0f,
                90f,
                1.0f,
                5f,
                25f,
                surface,
                role,
                hitCollider: null,
                attachedRigidbody: null,
                isRemoteCosmeticOnly: false);
        }

        [UnityTest]
        public IEnumerator DebrisPool_EjectsSurfaceAppropriateChunks_BouncesOnFloor_AndExpiresCleanly()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var poolGo = new GameObject("ImpactDebrisPool");
            _spawned.Add(poolGo);
            var pool = poolGo.AddComponent<CoopImpactDebrisPool>();
            pool.EnsurePrewarmed();
            pool.ResetAllDebris();

            yield return null;
            Physics.SyncTransforms();

            // 1. Concrete chip chunks
            var concreteHit = MakeImpact(
                1u, 0, new WeaponId("wpn_ar556_carbine"),
                new Vector3(0f, 1.4f, 0f), Vector3.back, Vector3.forward, Vector3.zero,
                BallisticSurfaceKind.Concrete, BallisticImpactRole.StandardEmbed);
            pool.OnBallisticSurfaceImpact(in concreteHit);
            Assert.That(pool.LastSpawnedMeshKind, Is.EqualTo(DebrisMeshKind.Chip));
            Assert.That(pool.LastImpactSpawnedCount, Is.EqualTo(3));

            // 2. Wood PenetrationExit splinters (5 chunks)
            var woodExit = MakeImpact(
                2u, 0, new WeaponId("wpn_ar556_carbine"),
                new Vector3(2f, 1.4f, 0f), Vector3.forward, Vector3.forward, Vector3.zero,
                BallisticSurfaceKind.Wood, BallisticImpactRole.PenetrationExit);
            pool.OnBallisticSurfaceImpact(in woodExit);
            Assert.That(pool.LastSpawnedMeshKind, Is.EqualTo(DebrisMeshKind.Splinter));
            Assert.That(pool.LastImpactSpawnedCount, Is.EqualTo(5));

            // 3. Metal RicochetGouge hot spark needles (4 chunks)
            var metalRicochet = MakeImpact(
                3u, 0, new WeaponId("wpn_m9_9mm"),
                new Vector3(-2f, 1.4f, 0f), Vector3.left, Vector3.forward, new Vector3(-0.35f, 0.1f, 0.93f),
                BallisticSurfaceKind.Metal, BallisticImpactRole.RicochetGouge);
            pool.OnBallisticSurfaceImpact(in metalRicochet);
            Assert.That(pool.LastSpawnedMeshKind, Is.EqualTo(DebrisMeshKind.Splinter));
            Assert.That(pool.LastImpactSpawnedCount, Is.EqualTo(4));

            // 4. ShotgunClusterCenter (7 chunks)
            var shotgunBlast = MakeImpact(
                4u, 0, new WeaponId("wpn_m870_pump"),
                new Vector3(4f, 1.4f, 0f), Vector3.back, Vector3.forward, Vector3.zero,
                BallisticSurfaceKind.Concrete, BallisticImpactRole.ShotgunClusterCenter);
            pool.OnBallisticSurfaceImpact(in shotgunBlast);
            Assert.That(pool.LastImpactSpawnedCount, Is.EqualTo(7));
            Assert.That(pool.ActiveDebrisCount, Is.EqualTo(19));

            // Step over 3.5 seconds -> chunks bounce on floor and expire cleanly to 0
            for (int step = 0; step < 220; step++)
                pool.StepPool(0.016f);

            Assert.That(pool.TotalFloorBounces, Is.GreaterThan(0));
            Assert.That(pool.ActiveDebrisCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator SurfaceAudioPresenter_RoutesConcreteMetalWood_AndThrottles8PelletShotgunToSingleCue()
        {
            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(
                "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.ImpactConcreteClips.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(catalog.ImpactMetalClips.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(catalog.ImpactWoodClips.Length, Is.GreaterThanOrEqualTo(4));

            var audioGo = new GameObject("AudioHost");
            _spawned.Add(audioGo);
            var director = audioGo.AddComponent<CoopPriorityAudioDirector>();
            director.Configure(catalog, audioGo.transform);
            var presenter = audioGo.AddComponent<CoopWeaponAudioPresenter>();
            presenter.Configure(director, catalog);
            presenter.ResetSurfaceImpactAudioState();

            yield return null;

            // Dispatch 8 shotgun pellets with identical ShotId -> throttled to 1 cue!
            var m870Id = new WeaponId("wpn_m870_pump");
            var clusterCenter = MakeImpact(
                100u, 0, m870Id,
                new Vector3(0f, 1.5f, 4f), Vector3.back, Vector3.forward, Vector3.zero,
                BallisticSurfaceKind.Concrete, BallisticImpactRole.ShotgunClusterCenter);
            presenter.OnBallisticSurfaceImpact(in clusterCenter);

            for (int p = 1; p < 8; p++)
            {
                var sat = MakeImpact(
                    100u, p, m870Id,
                    new Vector3(0.2f * p, 1.5f, 4f), Vector3.back, Vector3.forward, Vector3.zero,
                    BallisticSurfaceKind.Concrete, BallisticImpactRole.ShotgunClusterSatellite);
                presenter.OnBallisticSurfaceImpact(in sat);
            }

            Assert.That(presenter.SurfaceImpactAudioCount, Is.EqualTo(1));
            Assert.That(presenter.LastSurfaceAudioKind, Is.EqualTo(BallisticSurfaceKind.Concrete));

            // Metal RicochetGouge -> routes Metal with crisp >= 1.25x pitch
            var metalRicochet = MakeImpact(
                101u, 0, new WeaponId("wpn_m9_9mm"),
                new Vector3(1f, 1.5f, 4f), Vector3.left, Vector3.forward, new Vector3(-0.35f, 0f, 0.93f),
                BallisticSurfaceKind.Metal, BallisticImpactRole.RicochetGouge);
            presenter.OnBallisticSurfaceImpact(in metalRicochet);
            Assert.That(presenter.SurfaceImpactAudioCount, Is.EqualTo(2));
            Assert.That(presenter.LastSurfaceAudioKind, Is.EqualTo(BallisticSurfaceKind.Metal));
            Assert.That(presenter.LastSurfaceAudioPitch, Is.GreaterThanOrEqualTo(1.25f));

            // Wood hit -> routes Wood
            var woodHit = MakeImpact(
                102u, 0, new WeaponId("wpn_ar556_carbine"),
                new Vector3(-1f, 1.5f, 4f), Vector3.back, Vector3.forward, Vector3.zero,
                BallisticSurfaceKind.Wood, BallisticImpactRole.StandardEmbed);
            presenter.OnBallisticSurfaceImpact(in woodHit);
            Assert.That(presenter.SurfaceImpactAudioCount, Is.EqualTo(3));
            Assert.That(presenter.LastSurfaceAudioKind, Is.EqualTo(BallisticSurfaceKind.Wood));
        }

        [UnityTest]
        public IEnumerator DebrisAndSurfaceVfxAudio_SteadyState60Frames_AllocatesZeroBytesPerFrame()
        {
            var debrisGo = new GameObject("DebrisHost");
            _spawned.Add(debrisGo);
            var debrisPool = debrisGo.AddComponent<CoopImpactDebrisPool>();
            debrisPool.EnsurePrewarmed();

            var vfxGo = new GameObject("VfxHost");
            _spawned.Add(vfxGo);
            var vfxPool = vfxGo.AddComponent<CoopVfxPoolManager>();
            vfxPool.Initialize(null);

            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(
                "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset");
            var audioGo = new GameObject("AudioHost");
            _spawned.Add(audioGo);
            var director = audioGo.AddComponent<CoopPriorityAudioDirector>();
            director.Configure(catalog, audioGo.transform);
            var audioPresenter = audioGo.AddComponent<CoopWeaponAudioPresenter>();
            audioPresenter.Configure(director, catalog);

            yield return null;

            var surfaces = new[]
            {
                BallisticSurfaceKind.Concrete,
                BallisticSurfaceKind.Metal,
                BallisticSurfaceKind.Wood,
                BallisticSurfaceKind.Glass
            };
            var arId = new WeaponId("wpn_ar556_carbine");
            var arcId = new WeaponId("wpn_arc_disruptor");

            // Warmup all 3 subsystems
            for (int w = 0; w < 8; w++)
            {
                var imp = MakeImpact(
                    (uint)(w + 1), 0, (w & 1) == 0 ? arId : arcId,
                    new Vector3(w, 1.5f, 4f), Vector3.back, Vector3.forward, Vector3.back,
                    surfaces[w % surfaces.Length],
                    w == 1 ? BallisticImpactRole.RicochetGouge : BallisticImpactRole.StandardEmbed);
                debrisPool.OnBallisticSurfaceImpact(in imp);
                vfxPool.OnBallisticSurfaceImpact(in imp);
                audioPresenter.OnBallisticSurfaceImpact(in imp);
                debrisPool.StepPool(0.016f);
                vfxPool.StepSimulation(0.016f);
                director.StepSimulation(0.016f);
            }

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int f = 0; f < 60; f++)
            {
                if (f < 20)
                {
                    var imp = MakeImpact(
                        (uint)(100 + f), 0, (f % 3 == 0) ? arcId : arId,
                        new Vector3((f % 5) - 2f, 1.5f, 5f), Vector3.back, Vector3.forward, Vector3.back,
                        surfaces[f % surfaces.Length],
                        (f % 4 == 1) ? BallisticImpactRole.RicochetGouge : BallisticImpactRole.StandardEmbed);
                    debrisPool.OnBallisticSurfaceImpact(in imp);
                    vfxPool.OnBallisticSurfaceImpact(in imp);
                    audioPresenter.OnBallisticSurfaceImpact(in imp);
                }

                debrisPool.StepPool(0.016f);
                vfxPool.StepSimulation(0.016f);
                director.StepSimulation(0.016f);
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "Debris pool, surface VFX, and surface audio routing must allocate 0 bytes per frame.");
        }
    }
}
