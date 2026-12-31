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
    public sealed class F1_S01_MultiPelletEnvCapture_PlayModeTests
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

        [UnityTest]
        public IEnumerator ShotgunM870Pump_CapturesAll8PelletEnvironmentHitsWithSurfaceTagsAndColliderRefs()
        {
            var host = new GameObject("ShotgunCaptureHost");
            _spawned.Add(host);
            var adapter = host.AddComponent<WeaponRuntimeAdapter>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);
            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);

            // Wide concrete back wall catching all pellets on the left/background
            var concreteWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            concreteWall.transform.position = new Vector3(0f, 0f, 12f);
            concreteWall.transform.localScale = new Vector3(12f, 12f, 1f);
            concreteWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(concreteWall);

            // Wood crate with Rigidbody positioned to catch a subset of the 8-pellet cone
            var woodCrate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            woodCrate.transform.position = new Vector3(0.45f, 0f, 9f);
            woodCrate.transform.localScale = new Vector3(2.2f, 4f, 1f);
            woodCrate.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            var crateBody = woodCrate.AddComponent<Rigidbody>();
            crateBody.isKinematic = true;
            _spawned.Add(woodCrate);

            yield return null;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            adapter.SetAiming(false);
            Assert.That(adapter.TryFire(777u, Vector3.zero, Vector3.forward, out _), Is.True);

            CoopBallisticsResolver ballistics = adapter.Ballistics;
            Assert.That(ballistics.LastShotHitEnvironment, Is.True);
            Assert.That(ballistics.LastEnvironmentHitCount, Is.EqualTo(8));

            var firstShotPoints = new Vector3[8];
            var firstShotSurfaces = new BallisticSurfaceKind[8];
            bool sawDistinctPoint = false;

            for (int i = 0; i < 8; i++)
            {
                BallisticEnvironmentHit envHit = ballistics.GetEnvironmentHit(i);
                Assert.That(envHit.PelletIndex, Is.EqualTo(i));
                Assert.That(envHit.ShotId, Is.EqualTo(777u));
                Assert.That(envHit.WeaponId.Value, Is.EqualTo("wpn_m870_pump"));
                Assert.That(envHit.HitCollider, Is.Not.Null);
                Assert.That(envHit.SurfaceKind == BallisticSurfaceKind.Concrete || envHit.SurfaceKind == BallisticSurfaceKind.Wood, Is.True);

                if (envHit.SurfaceKind == BallisticSurfaceKind.Wood)
                    Assert.That(envHit.AttachedRigidbody, Is.EqualTo(crateBody));

                firstShotPoints[i] = envHit.Point;
                firstShotSurfaces[i] = envHit.SurfaceKind;
                if (i > 0 && (envHit.Point - firstShotPoints[0]).sqrMagnitude > 0.0001f)
                    sawDistinctPoint = true;
            }
            Assert.That(sawDistinctPoint, Is.True);

            // Re-fire with identical shotId 777u -> deterministic hit coordinates and surface tags
            adapter.TickDriver(2.0f, hasQuickHands: false);
            Assert.That(adapter.TryFire(777u, Vector3.zero, Vector3.forward, out _), Is.True);
            Assert.That(ballistics.LastEnvironmentHitCount, Is.EqualTo(8));
            for (int i = 0; i < 8; i++)
            {
                BallisticEnvironmentHit repeatHit = ballistics.GetEnvironmentHit(i);
                Assert.That(repeatHit.Point, Is.EqualTo(firstShotPoints[i]));
                Assert.That(repeatHit.SurfaceKind, Is.EqualTo(firstShotSurfaces[i]));
            }

            // Verify explicit CoopBallisticSurfaceTag glass override on single-shot target
            var glassPane = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glassPane.transform.position = new Vector3(0f, 0f, 4f);
            glassPane.transform.localScale = new Vector3(4f, 4f, 0.2f);
            glassPane.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Glass;
            _spawned.Add(glassPane);
            Physics.SyncTransforms();

            adapter.TickDriver(2.0f, hasQuickHands: false);
            Assert.That(adapter.TryFire(778u, Vector3.zero, Vector3.forward, out _), Is.True);
            Assert.That(ballistics.LastEnvironmentHitCount, Is.EqualTo(8));
            Assert.That(ballistics.GetEnvironmentHit(0).SurfaceKind, Is.EqualTo(BallisticSurfaceKind.Glass));
        }

        [UnityTest]
        public IEnumerator MultiPelletEnvCapture_60FullAutoAndShotgunShots_AllocatesZeroBytes()
        {
            var host = new GameObject("ZeroGcEnvHost");
            _spawned.Add(host);
            var adapter = host.AddComponent<WeaponRuntimeAdapter>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);

            var concreteCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            concreteCube.transform.position = new Vector3(-3f, 0f, 10f);
            concreteCube.transform.localScale = new Vector3(4f, 6f, 1f);
            concreteCube.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(concreteCube);

            var metalCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            metalCube.transform.position = new Vector3(1f, 0f, 10f);
            metalCube.transform.localScale = new Vector3(4f, 6f, 1f);
            metalCube.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            _spawned.Add(metalCube);

            var woodCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            woodCube.transform.position = new Vector3(5f, 0f, 10f);
            woodCube.transform.localScale = new Vector3(4f, 6f, 1f);
            woodCube.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            _spawned.Add(woodCube);

            var glassCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glassCube.transform.position = new Vector3(0f, 0f, 12f);
            glassCube.transform.localScale = new Vector3(16f, 8f, 1f);
            glassCube.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Glass;
            _spawned.Add(glassCube);

            var aimDirections = new[]
            {
                new Vector3(-3f, 0f, 10f).normalized,
                new Vector3(1f, 0f, 10f).normalized,
                new Vector3(5f, 0f, 10f).normalized,
                Vector3.forward
            };

            // Warmup both weapons in loadout & physics caches before measuring steady-state GC
            adapter.EquipWeapon(new WeaponId("wpn_compact_45"), OverclockTier.Tier0, AmmoModType.None, 0);
            yield return null;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            for (int w = 0; w < 4; w++)
            {
                adapter.TickDriver(1.5f, hasQuickHands: false);
                adapter.TryFire((uint)(10 + w), Vector3.zero, aimDirections[w % aimDirections.Length], out _);
            }

            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);
            for (int w = 0; w < 4; w++)
            {
                adapter.TickDriver(1.5f, hasQuickHands: false);
                adapter.TryFire((uint)(20 + w), Vector3.zero, aimDirections[w % aimDirections.Length], out _);
            }
            loadout.GrantMaxAmmo();

            var compactId = new WeaponId("wpn_compact_45");
            var shotgunId = new WeaponId("wpn_m870_pump");

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            // 30 shotgun shots
            for (int i = 0; i < 30; i++)
            {
                if (loadout.ActiveSlot.AmmoInMag == 0)
                    loadout.GrantMaxAmmo();

                adapter.TickDriver(1.5f, hasQuickHands: false);
                bool fired = adapter.TryFire((uint)(100 + i), Vector3.zero, aimDirections[i % aimDirections.Length], out _);
                Assert.That(fired, Is.True);
                Assert.That(adapter.Ballistics.LastEnvironmentHitCount, Is.EqualTo(8));
            }

            // Switch to full-auto and fire 30 shots
            adapter.EquipWeapon(compactId, OverclockTier.Tier0, AmmoModType.None, 0);
            for (int i = 0; i < 30; i++)
            {
                if (loadout.ActiveSlot.AmmoInMag == 0)
                    loadout.GrantMaxAmmo();

                adapter.TickDriver(0.20f, hasQuickHands: false);
                bool fired = adapter.TryFire((uint)(200 + i), Vector3.zero, aimDirections[i % aimDirections.Length], out _);
                Assert.That(fired, Is.True);
                Assert.That(adapter.Ballistics.LastEnvironmentHitCount, Is.EqualTo(1));
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "Multi-pellet environment hit capture must allocate 0 bytes across 60 shotgun and full-auto shots.");
            Assert.That(shotgunId.Value, Is.EqualTo("wpn_m870_pump"));
        }
    }
}
