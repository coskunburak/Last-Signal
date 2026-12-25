using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopPersistentBloodSplatterPlayModeTests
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
        public IEnumerator ExpandingBloodDecalPool_PersistentHoldAndFade_HoldsFullThenFadesToInactive()
        {
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            const float holdSec = 2.0f;
            const float fadeSec = 1.0f;
            int floorSlot = pool.SpawnExpandingFloorPool(
                new Vector3(0f, 0f, 2f),
                minRadiusM: 0.30f,
                maxRadiusM: 1.50f,
                expandDurationSec: 0.5f,
                holdDurationSec: holdSec,
                fadeDurationSec: fadeSec);

            int dripsPlaced = pool.SpawnGroundBloodSplatterCluster(
                new Vector3(0f, 0f, 2f),
                Vector3.forward,
                dropletCount: 4,
                spreadRadiusM: 1.2f,
                holdDurationSec: holdSec,
                fadeDurationSec: fadeSec);

            Assert.That(floorSlot, Is.EqualTo(0));
            Assert.That(dripsPlaced, Is.EqualTo(4));
            Assert.That(pool.ActiveDecalCount, Is.EqualTo(1));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(4));

            DecalProjector floorProj = pool.GetDecalProjector(floorSlot);
            DecalProjector dripProj = pool.GetDripDecalProjector(0);
            Assert.That(floorProj, Is.Not.Null);
            Assert.That(dripProj, Is.Not.Null);

            // Step 1.5s (inside 2.0s hold window) -> stays full alpha
            for (int i = 0; i < 30; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.ActiveDecalCount, Is.EqualTo(1));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(4));
            Assert.That(floorProj.fadeFactor, Is.GreaterThan(0.90f));
            Assert.That(dripProj.fadeFactor, Is.GreaterThan(0.90f));

            // Step another 1.0s (2.5s total -> mid-fade window) -> smoothly fading
            for (int i = 0; i < 20; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.ActiveDecalCount, Is.EqualTo(1));
            Assert.That(floorProj.fadeFactor, Is.InRange(0.15f, 0.35f));
            Assert.That(dripProj.fadeFactor, Is.InRange(0.15f, 0.35f));

            // Step past 3.0s -> fades out completely and frees slots cleanly
            for (int i = 0; i < 15; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.ActiveDecalCount, Is.EqualTo(0));
            Assert.That(pool.ActiveDripDecalCount, Is.EqualTo(0));
            Assert.That(floorProj.enabled, Is.False);
            Assert.That(dripProj.enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator LensBloodSplatterHud_LocksStationaryBehindHud_DissolvesOrganically_AndRespectsReducedGore()
        {
            CoopLensBloodSplatterHud lensHud = CreateLensHudWithSiblingPanel();
            yield return null;

            // Lens blood root must sit at sibling index 0 behind HUD panels and keep zero overlay drift.
            Assert.That(lensHud.OverlayRoot, Is.Not.Null);
            Assert.That(lensHud.OverlayRoot.GetSiblingIndex(), Is.EqualTo(0),
                "Black Ops lens blood overlay must render behind HUD telemetry panels.");
            Assert.That(lensHud.OverlayRoot.anchoredPosition, Is.EqualTo(Vector2.zero));

            // All 20 anchors must sit strictly on outermost bezel edges (x <= 0.04 or x >= 0.96).
            for (int i = 0; i < CoopLensBloodSplatterHud.DropletPoolCapacity; i++)
            {
                RectTransform slotRt = lensHud.GetDropletRect(i);
                Assert.That(slotRt, Is.Not.Null);
                Vector2 anchor = slotRt.anchorMin;
                bool strictlyBezel = anchor.x <= 0.04f || anchor.x >= 0.96f;
                Assert.That(strictlyBezel, Is.True, $"Slot {i} anchor {anchor} is not on outermost bezel edge.");
            }

            // Far kills (>= 2.2m), non-lethal hits/headshots, and PlayerDamaged must NOT splatter camera lens
            LensBloodSplatterPlan midFarPlan = lensHud.TriggerVisceralEvent(BloodSplatterEventKind.HeadPopExplosion, 2.5f);
            Assert.That(midFarPlan.DropletCount, Is.EqualTo(0));
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));

            LensBloodSplatterPlan farPlan = lensHud.TriggerVisceralEvent(BloodSplatterEventKind.HeadPopExplosion, 5.0f);
            Assert.That(farPlan.DropletCount, Is.EqualTo(0));
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));

            LensBloodSplatterPlan hitPlan = lensHud.TriggerVisceralEvent(BloodSplatterEventKind.Hit, 1.0f);
            Assert.That(hitPlan.DropletCount, Is.EqualTo(0));
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));

            LensBloodSplatterPlan headPlan = lensHud.TriggerVisceralEvent(BloodSplatterEventKind.Headshot, 1.0f);
            Assert.That(headPlan.DropletCount, Is.EqualTo(0));
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));

            LensBloodSplatterPlan dmgPlan = lensHud.TriggerVisceralEvent(BloodSplatterEventKind.PlayerDamaged, 0.5f);
            Assert.That(dmgPlan.DropletCount, Is.EqualTo(0));
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));

            // Point-blank kill (< 1.4m) -> 6 droplets, ZERO red rim vignette
            LensBloodSplatterPlan plan = lensHud.TriggerVisceralEvent(BloodSplatterEventKind.HeadPopExplosion, 1.0f);
            Assert.That(plan.DropletCount, Is.EqualTo(6));
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(6));
            Assert.That(lensHud.CurrentPeripheralRimAlpha, Is.EqualTo(0f));

            Image img0 = lensHud.GetDropletImage(0);
            RectTransform rt0 = lensHud.GetDropletRect(0);
            Assert.That(img0, Is.Not.Null);
            Assert.That(rt0, Is.Not.Null);
            Assert.That(img0.enabled, Is.True);
            Assert.That(rt0.anchoredPosition, Is.EqualTo(Vector2.zero));
            float initialAlpha = img0.color.a;
            Assert.That(initialAlpha, Is.LessThanOrEqualTo(0.40f), "Peripheral blood mist must remain translucent.");

            // Step 0.25s (inside 0.42s hold window) -> alpha retained AND anchoredPosition remains strictly zero (no sliding/wobble)
            for (int i = 0; i < 5; i++)
                lensHud.StepForTesting(0.05f);

            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(6));
            Assert.That(img0.color.a, Is.EqualTo(initialAlpha).Within(0.01f));
            Assert.That(lensHud.OverlayRoot.anchoredPosition, Is.EqualTo(Vector2.zero));
            for (int i = 0; i < 6; i++)
            {
                RectTransform activeRt = lensHud.GetDropletRect(i);
                Assert.That(activeRt.anchoredPosition.x, Is.EqualTo(0f).Within(0.001f));
                Assert.That(activeRt.anchoredPosition.y, Is.EqualTo(0f).Within(0.001f));
            }

            // Step another 0.50s (0.75s total -> mid-fade inside 0.72s fade window) -> still locked while fading cleanly
            for (int i = 0; i < 10; i++)
                lensHud.StepForTesting(0.05f);

            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(6));
            Assert.That(img0.color.a, Is.LessThan(initialAlpha));
            Assert.That(rt0.anchoredPosition.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rt0.anchoredPosition.y, Is.EqualTo(0f).Within(0.001f));

            // Toggling ReducedGore mid-splatter clears everything immediately
            CoopGoreSettings.SetReducedGore(true, persist: false);
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));
            Assert.That(lensHud.CurrentPeripheralRimAlpha, Is.EqualTo(0f));
            Assert.That(img0.enabled, Is.False);

            // Re-enable gore, trigger close kill again, and advance past full hold+fade duration
            CoopGoreSettings.SetReducedGore(false, persist: false);
            LensBloodSplatterPlan plan2 = lensHud.TriggerVisceralEvent(BloodSplatterEventKind.StandardKill, 1.1f);
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(plan2.DropletCount));

            int steps = Mathf.CeilToInt((plan2.TotalDurationSec + 0.5f) / 0.05f);
            for (int i = 0; i < steps; i++)
                lensHud.StepForTesting(0.05f);

            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));
            Assert.That(lensHud.CurrentPeripheralRimAlpha, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator SteadyState_PersistentBloodDecalsArterialDripsAndLensSplatter_AllocateZeroBytesPerFrame()
        {
            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            CoopExplosiveGoreOrchestrator orch = CreateOrchestrator();
            CoopLensBloodSplatterHud lensHud = CreateLensHud();
            yield return null;

            // Warmup JIT and caches
            orch.ExecuteExplosiveKill(
                KillFeedbackType.CriticalHeadKill,
                LimbZone.Head,
                new Vector3(0f, 1.5f, 2f),
                new Vector3(0f, 0f, 2f),
                Vector3.forward,
                "wpn_m870_pump",
                isLocalKiller: true,
                distanceMeters: 2.2f);
            decalPool.SpawnGroundBloodSplatterCluster(new Vector3(0f, 0f, 2f), Vector3.forward, 4);
            for (int i = 0; i < 10; i++)
            {
                orch.StepOrchestrator(0.05f);
                sprayPool.StepPool(0.05f);
                decalPool.StepPools(0.05f);
                lensHud.StepForTesting(0.05f);
            }

            orch.ClearAll();
            sprayPool.ReleaseAll();
            decalPool.ClearAll();
            lensHud.ClearAll();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                {
                    orch.ExecuteExplosiveKill(
                        KillFeedbackType.ExplosiveOverkill,
                        LimbZone.Torso,
                        new Vector3(0f, 1.1f, 2f),
                        new Vector3(0f, 0f, 2f),
                        Vector3.forward,
                        "wpn_m870_pump",
                        isLocalKiller: true,
                        distanceMeters: 1.8f);
                }

                orch.StepOrchestrator(1f / 60f);
                sprayPool.StepPool(1f / 60f);
                decalPool.StepPools(1f / 60f);
                lensHud.StepForTesting(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Persistent blood decals, arterial drips, orchestrator waves, and screen lens splatters must allocate 0 B/frame GC.");
        }

        private CoopExpandingBloodDecalPool CreateDecalPool()
        {
            if (CoopExpandingBloodDecalPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExpandingBloodDecalPool.Instance.gameObject);

            var go = new GameObject("TestPersistentDecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopArterialSprayPool CreateSprayPool()
        {
            if (CoopArterialSprayPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopArterialSprayPool.Instance.gameObject);

            var go = new GameObject("TestPersistentSprayPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopArterialSprayPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopExplosiveGoreOrchestrator CreateOrchestrator()
        {
            if (CoopExplosiveGoreOrchestrator.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopExplosiveGoreOrchestrator.Instance.gameObject);

            var go = new GameObject("TestPersistentOrch");
            _spawned.Add(go);
            var orch = go.AddComponent<CoopExplosiveGoreOrchestrator>();
            orch.EnsureInitialized();
            return orch;
        }

        private CoopLensBloodSplatterHud CreateLensHud()
        {
            if (CoopLensBloodSplatterHud.ActiveInstance != null)
                UnityEngine.Object.DestroyImmediate(CoopLensBloodSplatterHud.ActiveInstance.gameObject);

            var go = new GameObject("TestPersistentLensHud", typeof(RectTransform), typeof(Canvas));
            _spawned.Add(go);
            var hud = go.AddComponent<CoopLensBloodSplatterHud>();
            hud.Configure(go.GetComponent<RectTransform>());
            return hud;
        }

        private CoopLensBloodSplatterHud CreateLensHudWithSiblingPanel()
        {
            if (CoopLensBloodSplatterHud.ActiveInstance != null)
                UnityEngine.Object.DestroyImmediate(CoopLensBloodSplatterHud.ActiveInstance.gameObject);

            var go = new GameObject("TestPersistentLensHud", typeof(RectTransform), typeof(Canvas));
            _spawned.Add(go);
            var hudCard = new GameObject("MockHudCard", typeof(RectTransform));
            hudCard.transform.SetParent(go.transform, false);
            var hud = go.AddComponent<CoopLensBloodSplatterHud>();
            hud.Configure(go.GetComponent<RectTransform>());
            return hud;
        }
    }
}
