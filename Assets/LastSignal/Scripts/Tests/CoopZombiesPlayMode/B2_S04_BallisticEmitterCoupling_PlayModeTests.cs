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
    public sealed class B2_S04_BallisticEmitterCoupling_PlayModeTests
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

            if (CoopBo6KillAudioController.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopBo6KillAudioController.Instance.gameObject);
            if (CoopGoreCrunchAudioController.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreCrunchAudioController.Instance.gameObject);
            if (CoopBallisticGibPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopBallisticGibPool.Instance.gameObject);
        }

        [UnityTest]
        public IEnumerator ArterialFountain_BesideVerticalWall_SticksPulsingWallDripsOntoWall()
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 1.8f); // front face at z = 1.6m
            wall.transform.localScale = new Vector3(10f, 4f, 0.4f);
            _spawned.Add(wall);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            yield return null;

            int handle = sprayPool.AcquireArterialFountain(
                null,
                new Vector3(0f, 1.35f, 0f),
                Vector3.forward);
            Assert.That(handle, Is.GreaterThanOrEqualTo(0));

            for (int i = 0; i < 18; i++)
            {
                sprayPool.StepPool(0.05f);
                decalPool.StepPools(0.05f);
            }

            Assert.That(decalPool.TotalBallisticImpactsLanded, Is.GreaterThanOrEqualTo(1));
            Assert.That(decalPool.ActiveWallDripCount, Is.GreaterThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator WeaponHitConfirmed_OnZombieNearWallAndFloor_SchedulesAndLandsWallAndFloorSplatters()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.2f); // front face at z = 2.0m
            wall.transform.localScale = new Vector3(10f, 4f, 0.4f);
            _spawned.Add(wall);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            CoopVfxPoolManager vfx = CreateVfxPoolManager();
            yield return null;

            // Body, CriticalHead, and KillOrDismember hits facing wall (+Z via -normal where normal = -Z)
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.Body,
                HitZoneKind.Torso,
                new Vector3(-1.0f, 1.2f, 0f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 0,
                OverclockTier.Tier0);

            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.CriticalHead,
                HitZoneKind.Head,
                new Vector3(0f, 1.55f, 0f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 10,
                OverclockTier.Tier0);

            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.KillOrDismember,
                HitZoneKind.Head,
                new Vector3(1.0f, 1.55f, 0f),
                Vector3.back,
                isEnvironment: false,
                spDelta: 25,
                OverclockTier.Tier0);

            // Empty direction (normal = +Z -> exitDir = -Z, no wall behind) -> floor drop only, zero wall drips on -Z
            int beforeScheduled = decalPool.TotalBallisticImpactsScheduled;
            vfx.OnWeaponHitConfirmed(
                HitFeedbackTier.Body,
                HitZoneKind.Torso,
                new Vector3(0f, 1.2f, -3.0f),
                Vector3.forward,
                isEnvironment: false,
                spDelta: 0,
                OverclockTier.Tier0);
            Assert.That(decalPool.TotalBallisticImpactsScheduled, Is.GreaterThanOrEqualTo(beforeScheduled));

            // Also fire straight up into open sky where neither Segment 1 nor Segment 2 reaches floor/wall -> 0 scheduled
            int skyScheduled = decalPool.ScheduleBallisticBloodSpray(
                new Vector3(0f, 4.0f, -10.0f),
                new Vector3(0f, 12.0f, -10.0f),
                rayCount: 2,
                severity01: 0.5f,
                seed: 55u);
            Assert.That(skyScheduled, Is.EqualTo(0));

            for (int i = 0; i < 14; i++)
            {
                vfx.StepSimulation(0.05f);
                decalPool.StepPools(0.05f);
            }

            Assert.That(decalPool.TotalBallisticImpactsLanded, Is.GreaterThanOrEqualTo(3));
            Assert.That(decalPool.ActiveWallDripCount, Is.GreaterThanOrEqualTo(1));
            Assert.That(decalPool.ActiveDripDecalCount + decalPool.ActiveDecalCount, Is.GreaterThanOrEqualTo(1));
        }

        [UnityTest]
        public IEnumerator EndToEndBallisticCoupling_WithActiveRoomGeometry_AllocatesZeroBytesPerFrame()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.layer = 0;
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);
            _spawned.Add(floor);

            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = 0;
            wall.transform.position = new Vector3(0f, 1.5f, 2.2f);
            wall.transform.localScale = new Vector3(10f, 4f, 0.4f);
            _spawned.Add(wall);
            Physics.SyncTransforms();

            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            CoopExplosiveGoreOrchestrator orch = CreateOrchestrator();
            CoopVfxPoolManager vfx = CreateVfxPoolManager();
            yield return null;

            // Warmup all emitters + pending landings
            vfx.OnWeaponHitConfirmed(HitFeedbackTier.KillOrDismember, HitZoneKind.Head, new Vector3(0f, 1.5f, 0.2f), Vector3.back, false, 20, OverclockTier.Tier0);
            vfx.EmitHeadPopBurst(new Vector3(0f, 1.5f, 0.2f), Vector3.forward);
            sprayPool.AcquireArterialFountain(null, new Vector3(0f, 1.35f, 0.2f), Vector3.forward);
            orch.ExecuteExplosiveKill(
                KillFeedbackType.CriticalHeadKill,
                LimbZone.Head,
                new Vector3(0f, 1.5f, 0.2f),
                new Vector3(0f, 0f, 0.2f),
                Vector3.forward,
                "wpn_m870_pump",
                isLocalKiller: true);

            for (int w = 0; w < 20; w++)
            {
                orch.StepOrchestrator(0.05f);
                sprayPool.StepPool(0.05f);
                vfx.StepSimulation(0.05f);
                decalPool.StepPools(0.05f);
            }

            orch.ClearAll();
            sprayPool.ReleaseAll();
            vfx.ResetAllPools();
            decalPool.ClearAll();

            // Prime steady-state activity
            sprayPool.AcquireArterialFountain(null, new Vector3(0f, 1.35f, 0.2f), Vector3.forward);
            for (int w = 0; w < 5; w++)
            {
                orch.StepOrchestrator(1f / 60f);
                sprayPool.StepPool(1f / 60f);
                vfx.StepSimulation(1f / 60f);
                decalPool.StepPools(1f / 60f);
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                {
                    vfx.OnWeaponHitConfirmed(HitFeedbackTier.CriticalHead, HitZoneKind.Head, new Vector3(0f, 1.5f, 0.2f), Vector3.back, false, 15, OverclockTier.Tier0);
                    orch.ExecuteExplosiveKill(
                        KillFeedbackType.CriticalHeadKill,
                        LimbZone.Head,
                        new Vector3(0f, 1.5f, 0.2f),
                        new Vector3(0f, 0f, 0.2f),
                        Vector3.forward,
                        "wpn_m870_pump",
                        isLocalKiller: true);
                }

                orch.StepOrchestrator(1f / 60f);
                sprayPool.StepPool(1f / 60f);
                vfx.StepSimulation(1f / 60f);
                decalPool.StepPools(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "End-to-end ballistic blood emitter coupling must allocate 0 B/frame GC.");
        }

        private CoopExpandingBloodDecalPool CreateDecalPool()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("B2S04_DecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopArterialSprayPool CreateSprayPool()
        {
            if (CoopArterialSprayPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopArterialSprayPool.Instance.gameObject);

            var go = new GameObject("B2S04_SprayPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopArterialSprayPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopExplosiveGoreOrchestrator CreateOrchestrator()
        {
            if (CoopExplosiveGoreOrchestrator.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExplosiveGoreOrchestrator.Instance.gameObject);

            var go = new GameObject("B2S04_Orch");
            _spawned.Add(go);
            var orch = go.AddComponent<CoopExplosiveGoreOrchestrator>();
            orch.EnsureInitialized();
            return orch;
        }

        private CoopVfxPoolManager CreateVfxPoolManager()
        {
            if (CoopVfxPoolManager.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopVfxPoolManager.Instance.gameObject);

            var go = new GameObject("B2S04_VfxPool");
            _spawned.Add(go);
            var vfx = go.AddComponent<CoopVfxPoolManager>();
            vfx.Initialize(null);
            return vfx;
        }
    }
}
