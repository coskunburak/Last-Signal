using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S057_PhysicsBallisticsAndImpacts_PlayModeTests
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
            CleanupAutoCreatedSingleton(CoopArterialSprayPool.Instance);
            CleanupAutoCreatedSingleton(CoopBallisticGibPool.Instance);
            CleanupAutoCreatedSingleton(CoopExpandingBloodDecalPool.Instance);
            CleanupAutoCreatedSingleton(CoopGoreCrunchAudioController.Instance);
            CleanupAutoCreatedSingleton(CoopJaggedStumpPool.Instance);
        }

        private static void CleanupAutoCreatedSingleton(Component instance)
        {
            if (instance != null)
                UnityEngine.Object.DestroyImmediate(instance.gameObject);
        }

        private void EnsureAudioListener()
        {
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
            {
                var listenerGo = new GameObject("TestAudioListener");
                listenerGo.AddComponent<AudioListener>();
                _spawned.Add(listenerGo);
            }
        }

        private void SpawnFullBallisticsStack(
            out CoopBallisticProjectilePool projectilePool,
            out CoopBulletImpactDecalPool decalPool,
            out CoopImpactDebrisPool debrisPool,
            out CoopBallisticImpulseDispatcher impulseDispatcher,
            out CoopDestructiblePropRegistry propRegistry,
            out CoopVfxPoolManager vfxPool,
            out CoopPriorityAudioDirector audioDirector,
            out CoopWeaponAudioPresenter audioPresenter)
        {
            EnsureAudioListener();

            var projGo = new GameObject("S057_ProjectilePool");
            _spawned.Add(projGo);
            projectilePool = projGo.AddComponent<CoopBallisticProjectilePool>();
            projectilePool.ResetTelemetryAndPool();

            var decalGo = new GameObject("S057_DecalPool");
            _spawned.Add(decalGo);
            decalPool = decalGo.AddComponent<CoopBulletImpactDecalPool>();
            decalPool.EnsurePrewarmed();
            decalPool.ResetAllDecals();

            var debrisGo = new GameObject("S057_DebrisPool");
            _spawned.Add(debrisGo);
            debrisPool = debrisGo.AddComponent<CoopImpactDebrisPool>();
            debrisPool.EnsurePrewarmed();
            debrisPool.ResetAllDebris();

            var impulseGo = new GameObject("S057_ImpulseDispatcher");
            _spawned.Add(impulseGo);
            impulseDispatcher = impulseGo.AddComponent<CoopBallisticImpulseDispatcher>();
            impulseDispatcher.ResetTelemetry();

            var propRegGo = new GameObject("S057_DestructiblePropRegistry");
            _spawned.Add(propRegGo);
            propRegistry = propRegGo.AddComponent<CoopDestructiblePropRegistry>();

            var vfxGo = new GameObject("S057_VfxPool");
            _spawned.Add(vfxGo);
            vfxPool = vfxGo.AddComponent<CoopVfxPoolManager>();
            vfxPool.Initialize(null);

            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(
                "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset");

            var audioGo = new GameObject("S057_AudioPresenter");
            _spawned.Add(audioGo);
            audioDirector = audioGo.AddComponent<CoopPriorityAudioDirector>();
            audioDirector.Configure(catalog, audioGo.transform);
            audioPresenter = audioGo.AddComponent<CoopWeaponAudioPresenter>();
            audioPresenter.Configure(audioDirector, catalog);
            audioPresenter.ResetSurfaceImpactAudioState();
        }

        private WeaponRuntimeAdapter SpawnShooter(string name, Vector3 pos, BalanceCatalog catalog, string weaponId)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            _spawned.Add(go);
            var adapter = go.AddComponent<WeaponRuntimeAdapter>();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);
            adapter.EquipWeapon(new WeaponId(weaponId), OverclockTier.Tier0, AmmoModType.None, 0);
            return adapter;
        }

        [UnityTest]
        public IEnumerator FourPlayerSquad_DistinctWeaponsInTestBunker_DeliverFullCaliberAndSurfaceDifferentiation()
        {
            SpawnFullBallisticsStack(
                out CoopBallisticProjectilePool projectilePool,
                out CoopBulletImpactDecalPool decalPool,
                out CoopImpactDebrisPool debrisPool,
                out CoopBallisticImpulseDispatcher impulseDispatcher,
                out CoopDestructiblePropRegistry propRegistry,
                out CoopVfxPoolManager vfxPool,
                out CoopPriorityAudioDirector audioDirector,
                out CoopWeaponAudioPresenter audioPresenter);

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 8f);
            floor.transform.localScale = new Vector3(40f, 1f, 30f);
            floor.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(floor);

            // Lane 1 (x = -8): Concrete back wall + WoodenCrate + sleeping Metal Barrel for M870 Pump
            var concreteWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            concreteWall.transform.position = new Vector3(-8f, 1.5f, 3.0f);
            concreteWall.transform.localScale = new Vector3(5f, 5f, 0.5f);
            concreteWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(concreteWall);

            var crateGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crateGo.transform.position = new Vector3(-8f, 0.7f, 2.2f);
            crateGo.transform.localScale = new Vector3(1.4f, 1.4f, 1.4f);
            crateGo.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            var crateProp = crateGo.AddComponent<CoopDestructibleProp>();
            crateProp.Configure(DestructiblePropArchetype.WoodenCrate, propNetId: 101, isAuthoritative: true);
            _spawned.Add(crateGo);

            var barrelGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrelGo.transform.position = new Vector3(-11f, 0.55f, 2.8f);
            barrelGo.transform.localScale = new Vector3(0.75f, 0.55f, 0.75f);
            barrelGo.AddComponent<Rigidbody>();
            var barrelProp = barrelGo.AddComponent<CoopBallisticPhysicsProp>();
            barrelProp.ConfigureProp(BallisticSurfaceKind.Metal, massKg: 12f, impulseMultiplier: 1f, sleepOnStart: true);
            _spawned.Add(barrelGo);

            // Lane 2 (x = -2): Thin 0.08m Wood plank in front of concrete back wall for MK14 Scout
            var woodPlank = GameObject.CreatePrimitive(PrimitiveType.Cube);
            woodPlank.transform.position = new Vector3(-2f, 1.5f, 18f);
            woodPlank.transform.localScale = new Vector3(3f, 3f, 0.08f);
            woodPlank.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            _spawned.Add(woodPlank);

            var backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backWall.transform.position = new Vector3(-2f, 1.5f, 22f);
            backWall.transform.localScale = new Vector3(5f, 5f, 0.5f);
            backWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(backWall);

            // Lane 3 (x = +4): Angled 10-deg Metal plate + catch wall for AR-556 ricochet
            var metalPlate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            metalPlate.transform.position = new Vector3(4f, 1.5f, 18f);
            metalPlate.transform.rotation = Quaternion.Euler(0f, -10f, 0f);
            metalPlate.transform.localScale = new Vector3(0.05f, 4f, 6f);
            metalPlate.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            _spawned.Add(metalPlate);

            float reflRad = 20f * Mathf.Deg2Rad;
            Vector3 reflDir = new Vector3(-Mathf.Sin(reflRad), 0f, Mathf.Cos(reflRad));
            var catchWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            catchWall.transform.position = new Vector3(4f, 1.5f, 18f) + reflDir * 4.5f;
            catchWall.transform.rotation = Quaternion.LookRotation(reflDir, Vector3.up);
            catchWall.transform.localScale = new Vector3(6f, 5f, 0.5f);
            catchWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(catchWall);

            // Lane 4 (x = +10): Shootable LightFixture + GlassPane + ExplosiveBarrel
            var lampGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lampGo.transform.position = new Vector3(10f, 2.4f, 6f);
            var lampLight = lampGo.AddComponent<Light>();
            lampLight.intensity = 2.0f;
            var lampProp = lampGo.AddComponent<CoopDestructibleProp>();
            lampProp.Configure(DestructiblePropArchetype.LightFixture, propNetId: 102, isAuthoritative: true, controlledLight: lampLight);
            _spawned.Add(lampGo);

            var glassGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glassGo.transform.position = new Vector3(13f, 1.5f, 6f);
            glassGo.transform.localScale = new Vector3(2f, 2f, 0.02f);
            glassGo.AddComponent<CoopBallisticSurfaceTag>().Surface = BallisticSurfaceKind.Glass;
            var glassProp = glassGo.AddComponent<CoopDestructibleProp>();
            glassProp.Configure(DestructiblePropArchetype.GlassPane, propNetId: 103, isAuthoritative: true);
            _spawned.Add(glassGo);

            var expBarrelGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            expBarrelGo.transform.position = new Vector3(16f, 0.6f, 6f);
            expBarrelGo.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            var expProp = expBarrelGo.AddComponent<CoopDestructibleProp>();
            expProp.Configure(DestructiblePropArchetype.PressurizedExplosiveBarrel, propNetId: 104, isAuthoritative: true);
            _spawned.Add(expBarrelGo);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponRuntimeAdapter p1M870 = SpawnShooter("P1_M870", new Vector3(-8f, 1.5f, 0f), catalog, "wpn_m870_pump");
            WeaponRuntimeAdapter p2Mk14 = SpawnShooter("P2_MK14", new Vector3(-2f, 1.5f, 0f), catalog, "wpn_mk14_scout");
            WeaponRuntimeAdapter p3Ar556 = SpawnShooter("P3_AR556", new Vector3(4f, 1.5f, 0f), catalog, "wpn_ar556_carbine");
            WeaponRuntimeAdapter p4Arc = SpawnShooter("P4_Arc", new Vector3(10f, 2.4f, 0f), catalog, "wpn_arc_disruptor");

            yield return null;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();
            barrelProp.Body.Sleep();

            // P1: M870 close blast shatters crate (1 shot), then hits concrete wall & sleeping metal barrel
            Assert.That(p1M870.TryFire(1u, new Vector3(-8f, 0.7f, 0f), Vector3.forward, out _), Is.True);
            Assert.That(crateProp.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Physics.SyncTransforms();
            p1M870.TickDriver(2.0f, false);
            Assert.That(p1M870.TryFire(2u, new Vector3(-8f, 1.5f, 0f), Vector3.forward, out _), Is.True);
            p1M870.TickDriver(2.0f, false);
            Assert.That(p1M870.TryFire(3u, new Vector3(-11f, 0.65f, 0.5f), Vector3.forward, out _), Is.True);

            // P2: MK14 Scout penetrates thin wood plank & marks back wall
            Assert.That(p2Mk14.TryFire(4u, new Vector3(-2f, 1.5f, 0f), Vector3.forward, out _), Is.True);

            // P3: AR-556 ricochets off angled metal plate
            Assert.That(p3Ar556.TryFire(5u, new Vector3(4f, 1.5f, 0f), Vector3.forward, out _), Is.True);

            // P4: Arc-Disruptor extinguishes LightFixture lamp with cyan scorch; also shatter GlassPane & ignite Barrel
            Assert.That(p4Arc.TryFire(6u, new Vector3(10f, 2.4f, 0f), Vector3.forward, out _), Is.True);
            p4Arc.TickDriver(2.0f, false);
            Assert.That(p4Arc.TryFire(7u, new Vector3(13f, 1.5f, 0f), Vector3.forward, out _), Is.True);
            p3Ar556.TickDriver(2.0f, false);
            Assert.That(p3Ar556.TryFire(8u, new Vector3(16f, 0.6f, 0f), Vector3.forward, out _), Is.True);

            yield return new WaitForFixedUpdate();

            float barrelSpeed = barrelProp.Body.linearVelocity.magnitude;
            Assert.That(barrelProp.Body.IsSleeping(), Is.False);
            Assert.That(barrelSpeed, Is.GreaterThan(0.1f));
            Assert.That(barrelSpeed, Is.LessThanOrEqualTo(BallisticPropImpulseDomain.MaxPropLinearSpeedMps + 0.01f));

            // Step all systems for 4.8 seconds -> projectiles finish, barrel detonates at 1.8s, all debris expires cleanly
            for (int step = 0; step < 300; step++)
            {
                float dt = 0.016f;
                projectilePool.StepPool(dt);
                decalPool.StepPools(dt);
                debrisPool.StepPool(dt);
                expProp.StepProp(dt);
                vfxPool.StepSimulation(dt);
                audioDirector.StepSimulation(dt);
            }

            Assert.That(projectilePool.TotalMaterialPenetrations, Is.GreaterThanOrEqualTo(1));
            Assert.That(projectilePool.TotalRicochets, Is.GreaterThanOrEqualTo(1));
            Assert.That(lampProp.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(lampLight.enabled, Is.False);
            Assert.That(glassProp.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(expProp.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(decalPool.TotalDecalsPlaced, Is.GreaterThanOrEqualTo(6));
            Assert.That(decalPool.ActiveCoolingDecalCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(debrisPool.TotalChunksSpawned, Is.GreaterThan(10));
            Assert.That(debrisPool.ActiveDebrisCount, Is.EqualTo(0));
            Assert.That(vfxPool.SurfaceEnvironmentVfxCount, Is.GreaterThanOrEqualTo(4));
            Assert.That(audioPresenter.SurfaceImpactAudioCount, Is.GreaterThanOrEqualTo(3));
        }

        [UnityTest]
        public IEnumerator FourPlayerSimultaneousSustainedFire_60Frames_AllocatesZeroBytesPerFrame()
        {
            SpawnFullBallisticsStack(
                out CoopBallisticProjectilePool projectilePool,
                out CoopBulletImpactDecalPool decalPool,
                out CoopImpactDebrisPool debrisPool,
                out CoopBallisticImpulseDispatcher impulseDispatcher,
                out CoopDestructiblePropRegistry propRegistry,
                out CoopVfxPoolManager vfxPool,
                out CoopPriorityAudioDirector audioDirector,
                out CoopWeaponAudioPresenter audioPresenter);

            var concreteWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            concreteWall.transform.position = new Vector3(-6f, 1.5f, 12f);
            concreteWall.transform.localScale = new Vector3(6f, 6f, 1f);
            concreteWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(concreteWall);

            var metalWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            metalWall.transform.position = new Vector3(0f, 1.5f, 12f);
            metalWall.transform.localScale = new Vector3(6f, 6f, 1f);
            metalWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            _spawned.Add(metalWall);

            var woodWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            woodWall.transform.position = new Vector3(6f, 1.5f, 12f);
            woodWall.transform.localScale = new Vector3(6f, 6f, 1f);
            woodWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Wood;
            _spawned.Add(woodWall);

            var barrelGo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrelGo.transform.position = new Vector3(12f, 0.55f, 12f);
            barrelGo.AddComponent<Rigidbody>();
            var barrelProp = barrelGo.AddComponent<CoopBallisticPhysicsProp>();
            barrelProp.ConfigureProp(BallisticSurfaceKind.Metal, massKg: 25f, impulseMultiplier: 0.5f, sleepOnStart: false);
            _spawned.Add(barrelGo);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var l1 = new CoopWeaponLoadout(catalog);
            var l2 = new CoopWeaponLoadout(catalog);
            var l3 = new CoopWeaponLoadout(catalog);
            var l4 = new CoopWeaponLoadout(catalog);

            var p1 = SpawnShooter("P1", new Vector3(-6f, 1.5f, 0f), catalog, "wpn_m870_pump");
            var p2 = SpawnShooter("P2", new Vector3(0f, 1.5f, 0f), catalog, "wpn_compact_45");
            var p3 = SpawnShooter("P3", new Vector3(6f, 1.5f, 0f), catalog, "wpn_ar556_carbine");
            var p4 = SpawnShooter("P4", new Vector3(12f, 0.55f, 0f), catalog, "wpn_mk14_scout");
            p1.BindLoadout(l1, catalog);
            p2.BindLoadout(l2, catalog);
            p3.BindLoadout(l3, catalog);
            p4.BindLoadout(l4, catalog);
            p1.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);
            p2.EquipWeapon(new WeaponId("wpn_compact_45"), OverclockTier.Tier0, AmmoModType.None, 0);
            p3.EquipWeapon(new WeaponId("wpn_ar556_carbine"), OverclockTier.Tier0, AmmoModType.None, 0);
            p4.EquipWeapon(new WeaponId("wpn_mk14_scout"), OverclockTier.Tier0, AmmoModType.None, 0);

            yield return null;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            // 15-frame warmup
            for (int w = 0; w < 15; w++)
            {
                l1.GrantMaxAmmo(); l2.GrantMaxAmmo(); l3.GrantMaxAmmo(); l4.GrantMaxAmmo();
                p1.TickDriver(1.0f, false); p2.TickDriver(0.2f, false); p3.TickDriver(0.2f, false); p4.TickDriver(0.5f, false);
                p1.TryFire((uint)(1 + w * 4), p1.transform.position, Vector3.forward, out _);
                p2.TryFire((uint)(2 + w * 4), p2.transform.position, Vector3.forward, out _);
                p3.TryFire((uint)(3 + w * 4), p3.transform.position, Vector3.forward, out _);
                p4.TryFire((uint)(4 + w * 4), p4.transform.position, Vector3.forward, out _);
                projectilePool.StepPool(0.016f);
                decalPool.StepPools(0.016f);
                debrisPool.StepPool(0.016f);
                vfxPool.StepSimulation(0.016f);
                audioDirector.StepSimulation(0.016f);
            }

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int f = 0; f < 60; f++)
            {
                if ((f % 4) == 0)
                {
                    if (l1.ActiveSlot.AmmoInMag <= 1) l1.GrantMaxAmmo();
                    if (l2.ActiveSlot.AmmoInMag <= 1) l2.GrantMaxAmmo();
                    if (l3.ActiveSlot.AmmoInMag <= 1) l3.GrantMaxAmmo();
                    if (l4.ActiveSlot.AmmoInMag <= 1) l4.GrantMaxAmmo();

                    p1.TickDriver(1.0f, false);
                    p2.TickDriver(0.2f, false);
                    p3.TickDriver(0.2f, false);
                    p4.TickDriver(0.5f, false);

                    p1.TryFire((uint)(100 + f * 4), p1.transform.position, Vector3.forward, out _);
                    p2.TryFire((uint)(101 + f * 4), p2.transform.position, Vector3.forward, out _);
                    p3.TryFire((uint)(102 + f * 4), p3.transform.position, Vector3.forward, out _);
                    p4.TryFire((uint)(103 + f * 4), p4.transform.position, Vector3.forward, out _);
                }

                projectilePool.StepPool(0.016f);
                decalPool.StepPools(0.016f);
                debrisPool.StepPool(0.016f);
                barrelProp.StepSleepCheck(0.016f);
                vfxPool.StepSimulation(0.016f);
                audioDirector.StepSimulation(0.016f);

                Assert.That(decalPool.TotalActiveDecalCount, Is.LessThanOrEqualTo(CoopBulletImpactDecalPool.TotalPoolCapacity));
                Assert.That(debrisPool.ActiveDebrisCount, Is.LessThanOrEqualTo(CoopImpactDebrisPool.DebrisPoolCapacity));
                Assert.That(projectilePool.ActiveProjectileCount, Is.LessThanOrEqualTo(CoopBallisticProjectilePool.ProjectilePoolCapacity));
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "Combined 4-player ballistics, decal, debris, impulse, prop, VFX, and audio stack must allocate 0 bytes/frame.");
        }

        private sealed class HitRecorder : IBallisticSurfaceImpactListener
        {
            public readonly Vector3[] Points = new Vector3[16];
            public readonly BallisticSurfaceKind[] Surfaces = new BallisticSurfaceKind[16];
            public int Count { get; private set; }

            public void Reset() => Count = 0;

            public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
            {
                if (Count < Points.Length)
                {
                    Points[Count] = impact.Point;
                    Surfaces[Count] = impact.SurfaceKind;
                    Count++;
                }
            }
        }

        [UnityTest]
        public IEnumerator ZeroExtraShotBandwidthAndDeterminism_RemoteShotIdReproducesExactPelletImpacts()
        {
            var projGo = new GameObject("NetCheck_ProjectilePool");
            _spawned.Add(projGo);
            var projectilePool = projGo.AddComponent<CoopBallisticProjectilePool>();

            var decalGo = new GameObject("NetCheck_DecalPool");
            _spawned.Add(decalGo);
            var decalPool = decalGo.AddComponent<CoopBulletImpactDecalPool>();

            var debrisGo = new GameObject("NetCheck_DebrisPool");
            _spawned.Add(debrisGo);
            var debrisPool = debrisGo.AddComponent<CoopImpactDebrisPool>();

#if LS_HAS_NGO
            Assert.That(projGo.GetComponent<Unity.Netcode.NetworkObject>(), Is.Null);
            Assert.That(decalGo.GetComponent<Unity.Netcode.NetworkObject>(), Is.Null);
            Assert.That(debrisGo.GetComponent<Unity.Netcode.NetworkObject>(), Is.Null);
            Assert.That(projGo.GetComponents<Unity.Netcode.NetworkBehaviour>().Length, Is.EqualTo(0));
            Assert.That(decalGo.GetComponents<Unity.Netcode.NetworkBehaviour>().Length, Is.EqualTo(0));
            Assert.That(debrisGo.GetComponents<Unity.Netcode.NetworkBehaviour>().Length, Is.EqualTo(0));
#endif
            Assert.That(DestructiblePropStatePacket.WireByteSize, Is.EqualTo(4));

            var concreteWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            concreteWall.transform.position = new Vector3(-1f, 1.5f, 16f);
            concreteWall.transform.localScale = new Vector3(4f, 6f, 1f);
            concreteWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(concreteWall);

            var metalWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            metalWall.transform.position = new Vector3(2f, 1.5f, 16f);
            metalWall.transform.localScale = new Vector3(4f, 6f, 1f);
            metalWall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Metal;
            _spawned.Add(metalWall);

            yield return null;
            Physics.SyncTransforms();

            var recorder = new HitRecorder();
            projectilePool.RegisterImpactListener(recorder);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec m870Spec = catalog.GetBallistics(new WeaponId("wpn_m870_pump"));

            // Host shotId 777u
            projectilePool.LaunchDeterministicVisualShot(
                777u, new Vector3(0f, 1.5f, 0f), Vector3.forward, m870Spec,
                OverclockTier.Tier0, AmmoModType.None, isAiming: false, hasDeadEye: false,
                CoopBallisticProjectilePool.DefaultSafeHitMask, null, isRemoteCosmeticOnly: false);
            for (int s = 0; s < 15; s++)
                projectilePool.StepPool(0.01f);

            int hostCount = recorder.Count;
            Assert.That(hostCount, Is.EqualTo(8));
            var hostPoints = new Vector3[8];
            var hostSurfaces = new BallisticSurfaceKind[8];
            Array.Copy(recorder.Points, hostPoints, 8);
            Array.Copy(recorder.Surfaces, hostSurfaces, 8);

            // Remote client replay with identical shotId 777u
            recorder.Reset();
            projectilePool.LaunchDeterministicVisualShot(
                777u, new Vector3(0f, 1.5f, 0f), Vector3.forward, m870Spec,
                OverclockTier.Tier0, AmmoModType.None, isAiming: false, hasDeadEye: false,
                CoopBallisticProjectilePool.DefaultSafeHitMask, null, isRemoteCosmeticOnly: true);
            for (int s = 0; s < 15; s++)
                projectilePool.StepPool(0.01f);

            Assert.That(recorder.Count, Is.EqualTo(8));
            for (int i = 0; i < 8; i++)
            {
                Assert.That(recorder.Points[i], Is.EqualTo(hostPoints[i]));
                Assert.That(recorder.Surfaces[i], Is.EqualTo(hostSurfaces[i]));
            }
        }

        [UnityTest]
        public IEnumerator QualityTierScaling_HighMediumLow_EnforcesDecalAndDebrisCapsWithoutLeaks()
        {
            EnsureAudioListener();

            var decalGo = new GameObject("Quality_DecalPool");
            _spawned.Add(decalGo);
            var decalPool = decalGo.AddComponent<CoopBulletImpactDecalPool>();
            decalPool.EnsurePrewarmed();
            decalPool.ResetAllDecals();

            var debrisGo = new GameObject("Quality_DebrisPool");
            _spawned.Add(debrisGo);
            var debrisPool = debrisGo.AddComponent<CoopImpactDebrisPool>();
            debrisPool.EnsurePrewarmed();
            debrisPool.ResetAllDebris();

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1.5f, 10f);
            wall.transform.localScale = new Vector3(30f, 12f, 0.5f);
            Collider wallCol = wall.GetComponent<Collider>();
            _spawned.Add(wall);

            yield return null;
            Physics.SyncTransforms();

            decalPool.ApplyQualityPreset(LightingQualityPreset.High);
            debrisPool.ApplyQualityPreset(LightingQualityPreset.High);

            var arId = new WeaponId("wpn_ar556_carbine");
            var arcId = new WeaponId("wpn_arc_disruptor");

            for (int i = 0; i < 95; i++)
            {
                float x = -12f + (i % 20) * 1.2f;
                float y = -2f + (i / 20) * 1.2f;
                bool hot = i < 16;
                var imp = new BallisticSurfaceImpactEvent(
                    (uint)(i + 1), 0, 1, hot ? arcId : arId, OverclockTier.Tier0, AmmoModType.None,
                    new Vector3(x, y, 9.75f), Vector3.back, Vector3.forward, Vector3.zero,
                    9.75f, 90f, 1f, 7f, 36f,
                    hot ? BallisticSurfaceKind.Metal : BallisticSurfaceKind.Concrete,
                    BallisticImpactRole.StandardEmbed, wallCol, null, false);
                decalPool.OnBallisticSurfaceImpact(in imp);
                debrisPool.OnBallisticSurfaceImpact(in imp);
            }

            Assert.That(decalPool.TotalActiveDecalCount, Is.LessThanOrEqualTo(96));
            Assert.That(decalPool.ActiveCoolingDecalCount, Is.EqualTo(16));
            Assert.That(debrisPool.ActiveDebrisCount, Is.EqualTo(64));

            decalPool.ApplyQualityPreset(LightingQualityPreset.Medium);
            debrisPool.ApplyQualityPreset(LightingQualityPreset.Medium);
            Assert.That(decalPool.TotalActiveDecalCount, Is.LessThanOrEqualTo(48));
            Assert.That(decalPool.ActiveCoolingDecalCount, Is.LessThanOrEqualTo(8));
            Assert.That(debrisPool.ActiveDebrisCount, Is.LessThanOrEqualTo(36));

            decalPool.ApplyQualityPreset(LightingQualityPreset.Low);
            debrisPool.ApplyQualityPreset(LightingQualityPreset.Low);
            Assert.That(decalPool.TotalActiveDecalCount, Is.LessThanOrEqualTo(24));
            Assert.That(decalPool.ActiveCoolingDecalCount, Is.EqualTo(0));
            Assert.That(debrisPool.ActiveDebrisCount, Is.LessThanOrEqualTo(16));

            decalPool.ApplyQualityPreset(LightingQualityPreset.High);
            debrisPool.ApplyQualityPreset(LightingQualityPreset.High);
            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator CrossPlatformShaderAtlasAndChecksumIntegrity_ZeroErrors()
        {
            yield return null;

            Shader shader = CoopBulletImpactAssetLibrary.GetBulletImpactShader();
            Assert.That(shader, Is.Not.Null);
            Assert.That(shader.name, Is.EqualTo(CoopBulletImpactAssetLibrary.BulletImpactShaderName));
            Assert.That(shader.isSupported, Is.True);
#if UNITY_EDITOR
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
#endif

            CoopBulletImpactAssetLibrary.PrewarmAll();
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Concrete), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Metal), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Wood), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Glass), Is.Not.Null);
            Assert.That(CoopBulletImpactAssetLibrary.GetTemplateMaterial(BallisticSurfaceKind.Concrete, isSpecialBlast: true), Is.Not.Null);

            string rendererAssetText = File.ReadAllText("Assets/LastSignal/Settings/Rendering/PC_Renderer.asset");
            Assert.That(rendererAssetText, Does.Contain("DecalRendererFeature"));
            Assert.That(rendererAssetText, Does.Contain("technique: 2"));

            CultureInfo origCulture = CultureInfo.CurrentCulture;
            CultureInfo origUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
                CatalogChecksum trChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture;
                CatalogChecksum enChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                Assert.That(trChecksum, Is.EqualTo(enChecksum));
                Assert.That(trChecksum.Hex.Length, Is.EqualTo(64));
            }
            finally
            {
                CultureInfo.CurrentCulture = origCulture;
                CultureInfo.CurrentUICulture = origUiCulture;
            }
        }
    }
}
