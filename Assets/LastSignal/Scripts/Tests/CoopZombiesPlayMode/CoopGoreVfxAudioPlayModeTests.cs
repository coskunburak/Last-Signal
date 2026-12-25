using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopGoreVfxAudioPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<ScriptableObject> _spawnedAssets = new List<ScriptableObject>();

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

            for (int i = 0; i < _spawnedAssets.Count; i++)
            {
                if (_spawnedAssets[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawnedAssets[i]);
            }
            _spawnedAssets.Clear();
        }

        [UnityTest]
        public IEnumerator ExpandingBloodDecalPool_25ConsecutiveDecals_RecyclesSlot0ViaFifo_AndExpandsFloorPool()
        {
            CoopExpandingBloodDecalPool pool = CreateDecalPool();
            yield return null;

            for (int i = 0; i < 25; i++)
            {
                int slot = pool.ProjectWallExitSplatter(new Vector3(i * 0.25f, 1.5f, 0f), Vector3.forward, 1.0f);
                Assert.That(slot, Is.EqualTo(i % CoopExpandingBloodDecalPool.DecalPoolCapacity));
            }

            Assert.That(pool.ActiveDecalCount, Is.EqualTo(24));
            Assert.That(pool.LastDecalSlotIndex, Is.EqualTo(0));
            Assert.That(pool.TotalDecalsPlaced, Is.EqualTo(25));

            int floorSlot = pool.SpawnExpandingFloorPool(new Vector3(0f, 0f, 2f));
            Assert.That(floorSlot, Is.EqualTo(1));
            DecalProjector proj = pool.GetDecalProjector(floorSlot);
            Assert.That(proj, Is.Not.Null);
            Assert.That(proj.size.x, Is.EqualTo(0.50f).Within(0.01f)); // 2 * 0.25m

            for (int i = 0; i < 52; i++)
                pool.StepPools(0.05f);

            Assert.That(pool.GetSlotRadius(floorSlot), Is.EqualTo(1.35f).Within(0.01f));
            Assert.That(proj.size.x, Is.EqualTo(2.70f).Within(0.02f)); // 2 * 1.35m
        }

        [UnityTest]
        public IEnumerator ArterialSprayPool_AttachesToStumpTransform_AndDetachesOnCompletionOrRecycle()
        {
            LogAssert.NoUnexpectedReceived();
            CoopArterialSprayPool sprayPool = CreateSprayPool();
            var stumpGo = new GameObject("TestNeckStump");
            _spawned.Add(stumpGo);
            yield return null;

            int handle = sprayPool.AcquireArterialFountain(stumpGo.transform, stumpGo.transform.position, Vector3.up);
            Assert.That(handle, Is.GreaterThanOrEqualTo(0));
            Assert.That(sprayPool.ActiveFountainCount, Is.EqualTo(1));

            Transform emitterTr = sprayPool.GetEmitterTransform(handle);
            Assert.That(emitterTr, Is.Not.Null);
            Assert.That(ReferenceEquals(emitterTr.parent, stumpGo.transform), Is.True);

            for (int i = 0; i < 27; i++)
                sprayPool.StepPool(0.05f); // > 1.25s

            Assert.That(sprayPool.ActiveFountainCount, Is.EqualTo(0));
            Assert.That(sprayPool.GetEmitterTransform(handle), Is.Null);
        }

        [UnityTest]
        public IEnumerator ReducedGore_SuppressesArterialGibsDecalsAndLensBlood_WhilePreservingMistAndCrunchAudio()
        {
            Gore03Bundle bundle = CreateGore03Bundle();
            CoopGoreSettings.SetReducedGore(true, persist: false);
            yield return null;

            bundle.Controller.ApplyImpact(LimbZone.Head, bundle.Head.position, 192f, 176f, 1.5f, 12f);
            bundle.Controller.TriggerGore03Audiovisuals(
                DismembermentMask.HeadObliterated,
                LimbZone.Head,
                bundle.Head.position,
                Vector3.forward,
                caliberEnergy: 176f,
                isLocalShooter: true,
                localViewModel: bundle.VmAnim);
            bundle.LensHud.TriggerForDistance(1.5f);
            bundle.CrunchAudio.StepAudio(0.025f);

            Assert.That(bundle.SprayPool.ActiveFountainCount, Is.EqualTo(0));
            Assert.That(bundle.GibPool.ActiveGibCount, Is.EqualTo(0));
            Assert.That(bundle.DecalPool.ActiveDecalCount, Is.EqualTo(0));
            Assert.That(bundle.LensHud.ActiveDropletCount, Is.EqualTo(0));
            Assert.That(bundle.SprayPool.TotalReducedMistBursts, Is.GreaterThanOrEqualTo(1));
            Assert.That(bundle.CrunchAudio.TotalCrunchesTriggered, Is.EqualTo(1));
            Assert.That(bundle.CrunchAudio.TotalWetBurstsPlayed, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SteadyState_UpdateAndHeadPopExecution_AllocateZeroBytesPerFrame_AndPreserveTimeScale()
        {
            Gore03Bundle bundle = CreateGore03Bundle();
            yield return null;

            // Warm up JIT & all pools
            bundle.Controller.ApplyImpact(LimbZone.Head, bundle.Head.position, 192f, 176f, 1.5f, 12f);
            bundle.Controller.TriggerGore03Audiovisuals(
                DismembermentMask.HeadObliterated,
                LimbZone.Head,
                bundle.Head.position,
                Vector3.forward,
                176f,
                isLocalShooter: true,
                localViewModel: bundle.VmAnim);
            bundle.LensHud.TriggerForDistance(1.5f);
            bundle.SprayPool.StepPool(0.02f);
            bundle.GibPool.StepPool(0.02f);
            bundle.DecalPool.StepPools(0.02f);
            bundle.CrunchAudio.StepAudio(0.025f);
            bundle.LensHud.StepForTesting(0.02f);
            bundle.Controller.ResetForPool();
            bundle.SprayPool.ReleaseAll();
            bundle.GibPool.ClearAll();
            bundle.DecalPool.ClearAll();
            bundle.CrunchAudio.ClearPending();
            bundle.LensHud.ClearAll();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                {
                    bundle.Controller.ApplyImpact(LimbZone.Head, bundle.Head.position, 192f, 176f, 1.5f, 12f);
                    bundle.Controller.TriggerGore03Audiovisuals(
                        DismembermentMask.HeadObliterated,
                        LimbZone.Head,
                        bundle.Head.position,
                        Vector3.forward,
                        176f,
                        isLocalShooter: true,
                        localViewModel: bundle.VmAnim);
                    bundle.LensHud.TriggerForDistance(1.5f);
                }

                bundle.SprayPool.StepPool(1f / 60f);
                bundle.GibPool.StepPool(1f / 60f);
                bundle.DecalPool.StepPools(1f / 60f);
                bundle.CrunchAudio.StepAudio(1f / 60f);
                bundle.LensHud.StepForTesting(1f / 60f);
                bundle.VmAnim.TickProceduralMotion(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "S-GORE-03 pools, 4-layer crunch audio, lens blood HUD, and head-pop execution must allocate 0 B/frame GC.");
            Assert.That(Time.timeScale, Is.EqualTo(1.0f));
        }

        [UnityTest]
        public IEnumerator DeactivatingOrDestroyingDismemberedZombie_LogsZeroSetParentErrors_AndPoolsSelfHeal()
        {
            LogAssert.NoUnexpectedReceived();
            Gore03Bundle bundle = CreateGore03Bundle();
            yield return null;

            bundle.Controller.ApplyImpact(LimbZone.Head, bundle.Head.position, 192f, 176f, 1.5f, 12f);
            bundle.Controller.TriggerGore03Audiovisuals(
                DismembermentMask.HeadObliterated,
                LimbZone.Head,
                bundle.Head.position,
                Vector3.forward,
                176f,
                isLocalShooter: false,
                localViewModel: null);

            Assert.That(bundle.StumpPool.ActiveStumpCount, Is.EqualTo(1));
            Assert.That(bundle.SprayPool.ActiveFountainCount, Is.EqualTo(1));

            // Directly deactivate without calling ResetForPool() beforehand (triggers OnDisable during deactivation).
            bundle.ZombieGo.SetActive(false);
            yield return null;

            Assert.That(bundle.StumpPool.ActiveStumpCount, Is.EqualTo(0));
            Assert.That(bundle.SprayPool.ActiveFountainCount, Is.EqualTo(0));

            // Acquire on a second zombie, then DestroyImmediate it directly without ResetForPool().
            var zomGo2 = new GameObject("SGore03_Zombie2");
            _spawned.Add(zomGo2);
            var neck2 = new GameObject("B-neck").transform;
            neck2.SetParent(zomGo2.transform, false);
            neck2.localPosition = new Vector3(0f, 1.45f, 0f);
            var head2 = new GameObject("B-head").transform;
            head2.SetParent(neck2, false);
            head2.localPosition = new Vector3(0f, 0.16f, 0f);

            var wound2 = zomGo2.AddComponent<CoopOrganicWoundRenderer>();
            var ctrl2 = zomGo2.AddComponent<CoopOrganicDismembermentController>();
            ctrl2.BindRigForTesting(head2, neck2, null, null, null, null, null, null, wound2, null, bundle.StumpPool);
            ctrl2.ConfigureArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            ctrl2.ApplyImpact(LimbZone.Head, head2.position, 192f, 176f, 1.5f, 12f);
            ctrl2.TriggerGore03Audiovisuals(
                DismembermentMask.HeadObliterated,
                LimbZone.Head,
                head2.position,
                Vector3.forward,
                176f,
                isLocalShooter: false,
                localViewModel: null);

            Assert.That(bundle.StumpPool.ActiveStumpCount, Is.EqualTo(1));
            Assert.That(bundle.SprayPool.ActiveFountainCount, Is.EqualTo(1));

            UnityEngine.Object.DestroyImmediate(zomGo2);
            yield return null;

            Assert.That(bundle.StumpPool.ActiveStumpCount, Is.EqualTo(0));
            Assert.That(bundle.SprayPool.ActiveFountainCount, Is.EqualTo(0));

            // Re-enable first zombie and verify pools self-heal destroyed slots cleanly.
            bundle.ZombieGo.SetActive(true);
            bundle.Controller.ApplyImpact(LimbZone.Head, bundle.Head.position, 192f, 176f, 1.5f, 12f);
            bundle.Controller.TriggerGore03Audiovisuals(
                DismembermentMask.HeadObliterated,
                LimbZone.Head,
                bundle.Head.position,
                Vector3.forward,
                176f,
                isLocalShooter: false,
                localViewModel: null);

            Assert.That(bundle.StumpPool.ActiveStumpCount, Is.EqualTo(1));
            Assert.That(bundle.SprayPool.ActiveFountainCount, Is.EqualTo(1));
        }

        private CoopExpandingBloodDecalPool CreateDecalPool()
        {
            var go = new GameObject("SGore03_DecalPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopExpandingBloodDecalPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private CoopArterialSprayPool CreateSprayPool()
        {
            var go = new GameObject("SGore03_SprayPool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopArterialSprayPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private struct Gore03Bundle
        {
            public GameObject ZombieGo;
            public CoopJaggedStumpPool StumpPool;
            public CoopArterialSprayPool SprayPool;
            public CoopBallisticGibPool GibPool;
            public CoopExpandingBloodDecalPool DecalPool;
            public CoopGoreCrunchAudioController CrunchAudio;
            public CoopOrganicDismembermentController Controller;
            public CoopProceduralViewModelAnimator VmAnim;
            public CoopLensBloodSplatterHud LensHud;
            public Transform Head;
        }

        private Gore03Bundle CreateGore03Bundle()
        {
            CoopArterialSprayPool sprayPool = CreateSprayPool();

            var gibGo = new GameObject("SGore03_GibPool");
            _spawned.Add(gibGo);
            var gibPool = gibGo.AddComponent<CoopBallisticGibPool>();
            gibPool.EnsurePrewarmed();

            CoopExpandingBloodDecalPool decalPool = CreateDecalPool();

            var audioGo = new GameObject("SGore03_CrunchAudio");
            _spawned.Add(audioGo);
            var crunchAudio = audioGo.AddComponent<CoopGoreCrunchAudioController>();
            crunchAudio.EnsureInitialized();

            var stumpGo = new GameObject("SGore03_StumpPool");
            _spawned.Add(stumpGo);
            var stumpPool = stumpGo.AddComponent<CoopJaggedStumpPool>();
            stumpPool.EnsurePrewarmed();

            var zomGo = new GameObject("SGore03_Zombie");
            _spawned.Add(zomGo);
            var neck = new GameObject("B-neck").transform;
            neck.SetParent(zomGo.transform, false);
            neck.localPosition = new Vector3(0f, 1.45f, 0f);
            var head = new GameObject("B-head").transform;
            head.SetParent(neck, false);
            head.localPosition = new Vector3(0f, 0.16f, 0f);

            var wound = zomGo.AddComponent<CoopOrganicWoundRenderer>();
            var ctrl = zomGo.AddComponent<CoopOrganicDismembermentController>();
            ctrl.BindRigForTesting(head, neck, null, null, null, null, null, null, wound, null, stumpPool);
            ctrl.ConfigureArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            var shooterGo = new GameObject("SGore03_Shooter");
            _spawned.Add(shooterGo);
            var pivot = new GameObject("Pivot").transform;
            pivot.SetParent(shooterGo.transform, false);
            var profile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _spawnedAssets.Add(profile);
            var vmAnim = shooterGo.AddComponent<CoopProceduralViewModelAnimator>();
            vmAnim.ConfigureBindings(pivot, null, null);
            vmAnim.SetProfile(profile, null);

            var hudGo = new GameObject("SGore03_Hud", typeof(RectTransform), typeof(Canvas));
            _spawned.Add(hudGo);
            var lensHud = hudGo.AddComponent<CoopLensBloodSplatterHud>();
            lensHud.Configure(hudGo.GetComponent<RectTransform>());

            return new Gore03Bundle
            {
                ZombieGo = zomGo,
                StumpPool = stumpPool,
                SprayPool = sprayPool,
                GibPool = gibPool,
                DecalPool = decalPool,
                CrunchAudio = crunchAudio,
                Controller = ctrl,
                VmAnim = vmAnim,
                LensHud = lensHud,
                Head = head
            };
        }
    }
}
