using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S058_LiveArenaPhysicsBallisticsAndFracture_PlayModeTests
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

            CleanupAutoCreatedSingleton(CoopBallisticsRuntimeBootstrap.Instance);
            CleanupAutoCreatedSingleton(CoopBallisticProjectilePool.Instance);
            CleanupAutoCreatedSingleton(CoopBulletImpactDecalPool.Instance);
            CleanupAutoCreatedSingleton(CoopPhysicalChunkPool.Instance);
            CleanupAutoCreatedSingleton(CoopImpactDebrisPool.Instance);
            CleanupAutoCreatedSingleton(CoopBallisticImpulseDispatcher.Instance);
            CleanupAutoCreatedSingleton(CoopDestructiblePropRegistry.Instance);
            CleanupAutoCreatedSingleton(CoopFracturablePropRegistry.Instance);
            CleanupAutoCreatedSingleton(CoopArterialSprayPool.Instance);
            CleanupAutoCreatedSingleton(CoopBallisticGibPool.Instance);
            CleanupAutoCreatedSingleton(CoopExpandingBloodDecalPool.Instance);
            CleanupAutoCreatedSingleton(CoopGoreCrunchAudioController.Instance);
            CleanupAutoCreatedSingleton(CoopJaggedStumpPool.Instance);
            CleanupAutoCreatedSingleton(CoopZombieMatchController.Instance);
        }

        private static void CleanupAutoCreatedSingleton(Component instance)
        {
            if (instance != null)
                UnityEngine.Object.DestroyImmediate(instance.gameObject);
        }

        private WeaponRuntimeAdapter CreateShooterAdapter(BalanceCatalog catalog)
        {
            var go = new GameObject("S058_ShooterHost");
            _spawned.Add(go);
            var adapter = go.AddComponent<WeaponRuntimeAdapter>();
            var loadout = new CoopWeaponLoadout(catalog);
            adapter.BindLoadout(loadout, catalog);
            return adapter;
        }

        [UnityTest, Order(1)]
        public IEnumerator LiveWeaponFiring_ProducesDistinctCaliberDecals_AndPhysicalChunks_ForAllWeapons()
        {
            var bootstrapGo = new GameObject("S058_BootstrapHost");
            _spawned.Add(bootstrapGo);
            CoopBallisticsRuntimeBootstrap.EnsureBootstrapped(bootstrapGo);

            CoopBallisticProjectilePool projectilePool = CoopBallisticProjectilePool.Instance;
            CoopBulletImpactDecalPool decalPool = CoopBulletImpactDecalPool.Instance;
            CoopPhysicalChunkPool chunkPool = CoopPhysicalChunkPool.Instance;
            projectilePool.ResetTelemetryAndPool();
            decalPool.ResetAllDecals();
            chunkPool.ResetAllChunks();

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 2.0f, 10.0f);
            wall.transform.localScale = new Vector3(24f, 6f, 0.5f);
            wall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(wall);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponRuntimeAdapter adapter = CreateShooterAdapter(catalog);

            yield return null;
            Physics.SyncTransforms();

            // 1. M9 9mm (2.5m from wall face Z=9.75)
            adapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.None, 0);
            Assert.That(adapter.TryFire(1u, new Vector3(-8f, 2.0f, 7.25f), Vector3.forward, out _), Is.True);
            float m9Size = decalPool.LastPlacedProjector.size.x;
            Assert.That(decalPool.TotalActiveDecalCount, Is.GreaterThanOrEqualTo(1));

            // 2. AR-556 Carbine
            adapter.EquipWeapon(new WeaponId("wpn_ar556_carbine"), OverclockTier.Tier0, AmmoModType.None, 0);
            int beforeAr = decalPool.TotalActiveDecalCount;
            Assert.That(adapter.TryFire(2u, new Vector3(-5f, 2.0f, 7.25f), Vector3.forward, out _), Is.True);
            Assert.That(decalPool.TotalActiveDecalCount, Is.GreaterThan(beforeAr));

            // 3. MK14 Scout (larger crater than M9)
            adapter.EquipWeapon(new WeaponId("wpn_mk14_scout"), OverclockTier.Tier0, AmmoModType.None, 0);
            int beforeMk14 = decalPool.TotalActiveDecalCount;
            Assert.That(adapter.TryFire(3u, new Vector3(-2f, 2.0f, 7.25f), Vector3.forward, out _), Is.True);
            float mk14Size = decalPool.LastPlacedProjector.size.x;
            Assert.That(decalPool.TotalActiveDecalCount, Is.GreaterThan(beforeMk14));
            Assert.That(mk14Size, Is.GreaterThan(m9Size));

            // 4. Arc-Relay Disruptor (cooling cyan glow decal)
            adapter.EquipWeapon(new WeaponId("wpn_arc_disruptor"), OverclockTier.Tier0, AmmoModType.None, 0);
            int beforeArcCooling = decalPool.ActiveCoolingDecalCount;
            Assert.That(adapter.TryFire(4u, new Vector3(1f, 2.0f, 7.25f), Vector3.forward, out _), Is.True);
            Assert.That(decalPool.ActiveCoolingDecalCount, Is.GreaterThan(beforeArcCooling));

            // 5. M870 Pump at 2.5m (shredded cluster crater >= 0.42m + satellite craters)
            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);
            int beforeCloseM870 = decalPool.TotalActiveDecalCount;
            Assert.That(adapter.TryFire(5u, new Vector3(5f, 2.0f, 7.25f), Vector3.forward, out _), Is.True);
            Assert.That(decalPool.TotalActiveDecalCount, Is.GreaterThan(beforeCloseM870 + 1));
            Assert.That(decalPool.HasActiveDecalWithMinWidth(0.42f), Is.True);

            // 6. M870 Pump at 10.0m (tick past pump fire cadence -> >= 6 spread craters!)
            adapter.TickDriver(1.0f, hasQuickHands: false);
            int beforeFarM870 = decalPool.TotalActiveDecalCount;
            Assert.That(adapter.TryFire(6u, new Vector3(8f, 2.0f, -0.25f), Vector3.forward, out _), Is.True);
            int m870FarDelta = decalPool.TotalActiveDecalCount - beforeFarM870;
            Assert.That(m870FarDelta, Is.GreaterThanOrEqualTo(6));

            // Verify real non-kinematic Rigidbody chunks were spawned and are flying!
            Assert.That(chunkPool.ActiveChunkCount, Is.GreaterThan(0));
            Rigidbody chunkRb = chunkPool.GetActiveChunkRigidbody(0);
            Assert.That(chunkRb, Is.Not.Null);
            Assert.That(chunkRb.isKinematic, Is.False);
            Assert.That(projectilePool.ActiveTracerCount, Is.GreaterThan(0));
        }

        [UnityTest, Order(2)]
        public IEnumerator LocalizedCellFracturing_DifferentiatesM9VsM870_AndTriggersGravityCollapse()
        {
            var bootstrapGo = new GameObject("S058_FractureBootstrapHost");
            _spawned.Add(bootstrapGo);
            CoopBallisticsRuntimeBootstrap.EnsureBootstrapped(bootstrapGo);
            CoopBallisticProjectilePool.Instance.ResetTelemetryAndPool();

            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.25f, 0f);
            floor.transform.localScale = new Vector3(30f, 0.5f, 30f);
            _spawned.Add(floor);

            var crateAGo = new GameObject("CrateA_M9");
            crateAGo.transform.position = new Vector3(-3f, 0f, 5f);
            _spawned.Add(crateAGo);
            var crateA = crateAGo.AddComponent<CoopFracturableProp>();
            crateA.Configure(FracturableMaterialPreset.Wood, new Vector3Int(3, 2, 2), new Vector3(1.2f, 1.0f, 1.0f));
            CoopFracturablePropRegistry.Instance.RegisterProp(crateA);

            var crateBGo = new GameObject("CrateB_M870");
            crateBGo.transform.position = new Vector3(3f, 0f, 5f);
            _spawned.Add(crateBGo);
            var crateB = crateBGo.AddComponent<CoopFracturableProp>();
            crateB.Configure(FracturableMaterialPreset.Wood, new Vector3Int(3, 2, 2), new Vector3(1.2f, 1.0f, 1.0f));
            CoopFracturablePropRegistry.Instance.RegisterProp(crateB);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponRuntimeAdapter adapter = CreateShooterAdapter(catalog);

            yield return null;
            Physics.SyncTransforms();

            // 1. M9 single shot at Crate A -> detaches 1..2 cells cleanly while rest stays intact
            adapter.EquipWeapon(new WeaponId("wpn_m9_9mm"), OverclockTier.Tier0, AmmoModType.None, 0);
            Assert.That(adapter.TryFire(100u, new Vector3(-3f, 0.7f, 2.5f), Vector3.forward, out _), Is.True);
            yield return new WaitForFixedUpdate();

            Assert.That(crateA.IsFractured, Is.True);
            Assert.That(crateA.DetachedCellCount, Is.InRange(1, 2));
            Assert.That(crateA.IntactCellCount, Is.GreaterThanOrEqualTo(10));

            bool foundMovingCell = false;
            for (int i = 0; i < crateA.TotalCellCount; i++)
            {
                Rigidbody rb = crateA.GetCellRigidbody(i);
                if (rb != null && !rb.isKinematic && rb.linearVelocity.sqrMagnitude > 0.1f)
                {
                    foundMovingCell = true;
                    break;
                }
            }
            Assert.That(foundMovingCell, Is.True, "Detached M9 cell must have an active non-kinematic moving Rigidbody.");

            // 2. Close M870 Pump blast at Crate B -> rips out >= 5 cells / triggers structural collapse
            adapter.EquipWeapon(new WeaponId("wpn_m870_pump"), OverclockTier.Tier0, AmmoModType.None, 0);
            Assert.That(adapter.TryFire(101u, new Vector3(3f, 0.55f, 2.8f), Vector3.forward, out _), Is.True);
            yield return new WaitForFixedUpdate();

            Assert.That(crateB.DetachedCellCount >= 5 || crateB.GravityCollapseTriggered, Is.True,
                $"Expected M870 close blast to tear >= 5 cells or trigger collapse, got {crateB.DetachedCellCount}.");

            // 3. ResetForNewMatch restores 100% cleanly with zero leaked children
            int childCountA = crateAGo.transform.childCount;
            int childCountB = crateBGo.transform.childCount;
            crateA.ResetForNewMatch();
            crateB.ResetForNewMatch();

            Assert.That(crateA.DetachedCellCount, Is.EqualTo(0));
            Assert.That(crateA.IntactCellCount, Is.EqualTo(crateA.TotalCellCount));
            Assert.That(crateA.IsFractured, Is.False);
            Assert.That(crateAGo.transform.childCount, Is.EqualTo(childCountA));

            Assert.That(crateB.DetachedCellCount, Is.EqualTo(0));
            Assert.That(crateB.IntactCellCount, Is.EqualTo(crateB.TotalCellCount));
            Assert.That(crateB.IsFractured, Is.False);
            Assert.That(crateBGo.transform.childCount, Is.EqualTo(childCountB));
        }

        [UnityTest, Order(3)]
        public IEnumerator SteadyStateFullPhysicsBallisticsAndFracturing_AllocatesZeroBytesPerFrame()
        {
            var bootstrapGo = new GameObject("S058_GcBootstrapHost");
            _spawned.Add(bootstrapGo);
            CoopBallisticsRuntimeBootstrap.EnsureBootstrapped(bootstrapGo);

            CoopBallisticProjectilePool projectilePool = CoopBallisticProjectilePool.Instance;
            CoopBulletImpactDecalPool decalPool = CoopBulletImpactDecalPool.Instance;
            CoopPhysicalChunkPool chunkPool = CoopPhysicalChunkPool.Instance;
            CoopImpactDebrisPool debrisPool = CoopImpactDebrisPool.Instance;

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0f, 1.5f, 8.0f);
            wall.transform.localScale = new Vector3(14f, 5f, 0.5f);
            wall.AddComponent<CoopAudioSurfaceTag>().Surface = CoopSurfaceAudioTag.Concrete;
            _spawned.Add(wall);

            var crateGo = new GameObject("S058_GcCrate");
            crateGo.transform.position = new Vector3(2.0f, 0f, 5.5f);
            _spawned.Add(crateGo);
            var crate = crateGo.AddComponent<CoopFracturableProp>();
            crate.Configure(FracturableMaterialPreset.Concrete, new Vector3Int(4, 2, 2), new Vector3(2.0f, 1.2f, 0.8f));
            CoopFracturablePropRegistry.Instance.RegisterProp(crate);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponRuntimeAdapter adapter = CreateShooterAdapter(catalog);
            adapter.EquipWeapon(new WeaponId("wpn_ar556_carbine"), OverclockTier.Tier0, AmmoModType.None, 0);

            yield return null;
            Physics.SyncTransforms();

            // Warm up 15 frames with firing, decals, chunks, tracers, and fracturing.
            for (int f = 0; f < 15; f++)
            {
                if (f % 3 == 0)
                    adapter.TryFire((uint)(500 + f), new Vector3(0f, 1.5f, 2.0f), Vector3.forward, out _);
                adapter.TickDriver(0.05f, false);
                projectilePool.StepPool(0.016f);
                decalPool.StepPools(0.016f);
                chunkPool.StepPool(0.016f);
                debrisPool.StepPool(0.016f);
                crate.StepProp(0.016f);
            }

            long memBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f % 4 == 0)
                {
                    adapter.TryFire((uint)(700 + f), new Vector3(0f, 1.5f, 2.0f), Vector3.forward, out _);
                    // Also directly hit crate mid-run to exercise steady-state fracture damage + collapse paths
                    if (f == 12 || f == 24)
                        adapter.TryFire((uint)(800 + f), new Vector3(2.0f, 0.8f, 2.0f), Vector3.forward, out _);
                }

                adapter.TickDriver(0.05f, false);
                projectilePool.StepPool(0.016f);
                decalPool.StepPools(0.016f);
                chunkPool.StepPool(0.016f);
                debrisPool.StepPool(0.016f);
                crate.StepProp(0.016f);
            }
            long memAfter = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(memAfter - memBefore, Is.EqualTo(0L));
        }

        [UnityTest, Order(4)]
        public IEnumerator LiveArenaScene_BootstrapAutoWiresAllBallisticListeners_ZeroNullInstances()
        {
#if UNITY_EDITOR
            AsyncOperation loadOp = EditorSceneManager.LoadSceneAsyncInPlayMode(
                "Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
#else
            AsyncOperation loadOp = SceneManager.LoadSceneAsync("CZ_Arena_AshCreek", LoadSceneMode.Single);
#endif
            Assert.That(loadOp, Is.Not.Null);
            while (!loadOp.isDone)
                yield return null;

            yield return null;
            yield return null;

            try
            {
                Assert.That(CoopBallisticProjectilePool.Instance, Is.Not.Null);
                Assert.That(CoopBulletImpactDecalPool.Instance, Is.Not.Null);
                Assert.That(CoopPhysicalChunkPool.Instance, Is.Not.Null);
                Assert.That(CoopImpactDebrisPool.Instance, Is.Not.Null);
                Assert.That(CoopBallisticImpulseDispatcher.Instance, Is.Not.Null);
                Assert.That(CoopDestructiblePropRegistry.Instance, Is.Not.Null);
                Assert.That(CoopFracturablePropRegistry.Instance, Is.Not.Null);
                Assert.That(CoopBallisticProjectilePool.Instance.RegisteredListenerCount, Is.GreaterThanOrEqualTo(4));
                Assert.That(GameObject.Find("Environment_BallisticsPhysicsTargets"), Is.Not.Null);
                Assert.That(CoopFracturablePropRegistry.Instance.RegisteredPropCount, Is.GreaterThanOrEqualTo(4));
            }
            finally
            {
                // Leave a clean empty scene so any subsequent PlayMode test fixture is unaffected.
                Scene emptyAfter = SceneManager.CreateScene("S058_PostArenaCleanup");
                SceneManager.SetActiveScene(emptyAfter);
            }

            Scene arena = SceneManager.GetSceneByName("CZ_Arena_AshCreek");
            if (arena.IsValid() && arena.isLoaded)
                yield return SceneManager.UnloadSceneAsync(arena);
        }
    }
}
