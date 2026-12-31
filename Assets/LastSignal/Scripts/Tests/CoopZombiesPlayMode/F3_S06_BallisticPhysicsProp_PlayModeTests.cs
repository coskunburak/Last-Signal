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
    public sealed class F3_S06_BallisticPhysicsProp_PlayModeTests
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

        private CoopBallisticPhysicsProp SpawnBarrel(string name, Vector3 pos, float massKg)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.position = pos;
            go.transform.localScale = new Vector3(0.75f, 0.55f, 0.75f);
            var rb = go.AddComponent<Rigidbody>();
            var prop = go.AddComponent<CoopBallisticPhysicsProp>();
            prop.ConfigureProp(BallisticSurfaceKind.Metal, massKg, impulseMultiplier: 1.0f, sleepOnStart: true);
            _spawned.Add(go);
            return prop;
        }

        [UnityTest]
        public IEnumerator PhysicsProp_StartsAsleep_WakesOnCaliberImpact_ScalesShotgunAbovePistol_AndResleeps()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 5f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var poolGo = new GameObject("ProjectilePool");
            _spawned.Add(poolGo);
            var pool = poolGo.AddComponent<CoopBallisticProjectilePool>();
            pool.ResetTelemetryAndPool();

            var dispGo = new GameObject("ImpulseDispatcher");
            _spawned.Add(dispGo);
            var dispatcher = dispGo.AddComponent<CoopBallisticImpulseDispatcher>();
            dispatcher.ResetTelemetry();

            CoopBallisticPhysicsProp barrelA = SpawnBarrel("BarrelA_M9", new Vector3(-3f, 0.55f, 5f), 12f);
            CoopBallisticPhysicsProp barrelB = SpawnBarrel("BarrelB_M870", new Vector3(3f, 0.55f, 5f), 12f);

            yield return null;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            // Put both to sleep cleanly after initial frame placement
            barrelA.Body.Sleep();
            barrelB.Body.Sleep();
            Assert.That(barrelA.Body.IsSleeping(), Is.True);
            Assert.That(barrelB.Body.IsSleeping(), Is.True);

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec m9Spec = catalog.GetBallistics(new WeaponId("wpn_m9_9mm"));
            WeaponBallisticsSpec m870Spec = catalog.GetBallistics(new WeaponId("wpn_m870_pump"));

            // Hit Barrel A with M9 (1 pellet, 3.5 N*s) and Barrel B with M870 (8 pellets, 22.4 N*s)
            pool.LaunchDeterministicVisualShot(
                10u, new Vector3(-3f, 0.65f, 1.5f), Vector3.forward, m9Spec,
                OverclockTier.Tier0, AmmoModType.None, isAiming: true, hasDeadEye: false,
                CoopBallisticProjectilePool.DefaultSafeHitMask, instigator: null, isRemoteCosmeticOnly: false);

            pool.LaunchDeterministicVisualShot(
                11u, new Vector3(3f, 0.65f, 1.5f), Vector3.forward, m870Spec,
                OverclockTier.Tier0, AmmoModType.None, isAiming: true, hasDeadEye: false,
                CoopBallisticProjectilePool.DefaultSafeHitMask, instigator: null, isRemoteCosmeticOnly: false);

            for (int step = 0; step < 6; step++)
                pool.StepPool(0.01f);

            yield return new WaitForFixedUpdate();

            float speedA = barrelA.Body.linearVelocity.magnitude;
            float speedB = barrelB.Body.linearVelocity.magnitude;

            Assert.That(barrelA.Body.IsSleeping(), Is.False);
            Assert.That(barrelB.Body.IsSleeping(), Is.False);
            Assert.That(speedA, Is.GreaterThan(0.05f));
            Assert.That(speedB, Is.GreaterThan(speedA));
            Assert.That(speedB, Is.LessThanOrEqualTo(BallisticPropImpulseDomain.MaxPropLinearSpeedMps + 0.01f));

            // Stop Barrel A and verify auto-sleep after quiet duration
            barrelA.Body.linearVelocity = Vector3.zero;
            barrelA.Body.angularVelocity = Vector3.zero;
            for (int s = 0; s < 30; s++)
                barrelA.StepSleepCheck(0.1f);

            Assert.That(barrelA.Body.IsSleeping(), Is.True);
        }

        [UnityTest]
        public IEnumerator AttachedBulletDecal_MovesAndRotatesWithTumblingPhysicsProp()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 5f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var poolGo = new GameObject("ProjectilePool");
            _spawned.Add(poolGo);
            var pool = poolGo.AddComponent<CoopBallisticProjectilePool>();
            pool.ResetTelemetryAndPool();

            var decalGo = new GameObject("DecalPool");
            _spawned.Add(decalGo);
            var decalPool = decalGo.AddComponent<CoopBulletImpactDecalPool>();
            decalPool.EnsurePrewarmed();
            decalPool.ResetAllDecals();

            var dispGo = new GameObject("ImpulseDispatcher");
            _spawned.Add(dispGo);
            dispGo.AddComponent<CoopBallisticImpulseDispatcher>();

            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.transform.position = new Vector3(0f, 0.5f, 5f);
            crate.transform.localScale = new Vector3(1.0f, 1.0f, 1.0f);
            var crateRb = crate.AddComponent<Rigidbody>();
            var prop = crate.AddComponent<CoopBallisticPhysicsProp>();
            prop.ConfigureProp(BallisticSurfaceKind.Wood, massKg: 8f, impulseMultiplier: 1.2f, sleepOnStart: true);
            _spawned.Add(crate);

            yield return null;
            Physics.SyncTransforms();

            // Off-center MK14 Scout shot induces linear push + rotational tumble
            pool.LaunchSingleProjectile(
                50u, 0, 1, new WeaponId("wpn_mk14_scout"), OverclockTier.Tier0, AmmoModType.None,
                new Vector3(0.32f, 0.80f, 1.5f), Vector3.forward, maxRangeMeters: 50f);

            for (int step = 0; step < 6; step++)
                pool.StepPool(0.01f);

            Assert.That(decalPool.TotalActiveDecalCount, Is.EqualTo(1));
            Assert.That(prop.TotalImpulsesReceived, Is.EqualTo(1));

            Vector3 initialCratePos = crate.transform.position;
            Transform decalTr = decalPool.LastPlacedProjector.transform;
            Vector3 initialLocalPos = crate.transform.InverseTransformPoint(decalTr.position);

            for (int f = 0; f < 20; f++)
            {
                yield return new WaitForFixedUpdate();
                decalPool.StepPools(Time.fixedDeltaTime);
            }

            Assert.That(Vector3.Distance(crate.transform.position, initialCratePos), Is.GreaterThan(0.05f));
            Vector3 expectedWorldPoint = crate.transform.TransformPoint(initialLocalPos);
            Assert.That(Vector3.Distance(decalTr.position, expectedWorldPoint), Is.LessThan(0.06f));
        }

        [UnityTest]
        public IEnumerator DispatcherAndSleepingProps_SteadyStateTick_AllocatesZeroBytesPerFrame()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 5f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var poolGo = new GameObject("ProjectilePool");
            _spawned.Add(poolGo);
            var pool = poolGo.AddComponent<CoopBallisticProjectilePool>();
            pool.ResetTelemetryAndPool();

            var dispGo = new GameObject("ImpulseDispatcher");
            _spawned.Add(dispGo);
            var dispatcher = dispGo.AddComponent<CoopBallisticImpulseDispatcher>();

            CoopBallisticPhysicsProp barrel = SpawnBarrel("ZeroGcBarrel", new Vector3(0f, 0.55f, 5f), 12f);
            CoopBallisticPhysicsProp sleepingBarrel = SpawnBarrel("SleepingBarrel", new Vector3(6f, 0.55f, 5f), 12f);
            Collider barrelCol = barrel.GetComponent<Collider>();

            yield return null;
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();
            sleepingBarrel.Body.Sleep();

            var arId = new WeaponId("wpn_ar556_carbine");

            // Warmup
            for (int w = 0; w < 5; w++)
            {
                var imp = new BallisticSurfaceImpactEvent(
                    (uint)(w + 1), 0, 1, arId, OverclockTier.Tier0, AmmoModType.None,
                    barrel.transform.position + new Vector3(0.1f, 0.1f, -0.35f),
                    Vector3.back, Vector3.forward, Vector3.zero, 4.5f, 90f, 1.0f, 7.2f, 36f,
                    BallisticSurfaceKind.Metal, BallisticImpactRole.StandardEmbed,
                    barrelCol, barrel.Body, isRemoteCosmeticOnly: false);
                dispatcher.OnBallisticSurfaceImpact(in imp);
                barrel.StepSleepCheck(0.016f);
            }

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();

            for (int f = 0; f < 60; f++)
            {
                if ((f % 10) == 0)
                {
                    var imp = new BallisticSurfaceImpactEvent(
                        (uint)(100 + f), 0, 1, arId, OverclockTier.Tier0, AmmoModType.None,
                        barrel.transform.position + new Vector3(0.05f, 0.05f, -0.35f),
                        Vector3.back, Vector3.forward, Vector3.zero, 4.5f, 90f, 1.0f, 7.2f, 36f,
                        BallisticSurfaceKind.Metal, BallisticImpactRole.StandardEmbed,
                        barrelCol, barrel.Body, isRemoteCosmeticOnly: false);
                    dispatcher.OnBallisticSurfaceImpact(in imp);
                }

                barrel.StepSleepCheck(0.016f);
                sleepingBarrel.StepSleepCheck(0.016f);
                pool.StepPool(0.016f);
            }

            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L),
                "CoopBallisticImpulseDispatcher and CoopBallisticPhysicsProp must allocate 0 bytes per frame.");
        }
    }
}
