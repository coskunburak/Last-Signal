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
    public sealed class CoopVisceralGorePlayModeTests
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
        public IEnumerator GoreVfxPool_25ConsecutiveDecals_WrapsSlot0ViaFifoWithoutAllocations()
        {
            CoopGoreVfxPool pool = CreatePool();
            yield return null;

            for (int i = 0; i < 25; i++)
            {
                int slot = pool.ProjectBloodDecal(new Vector3(i * 0.25f, 1.5f, 0f), Vector3.forward, 1.0f);
                int expected = i % CoopGoreVfxPool.DecalPoolCapacity;
                Assert.That(slot, Is.EqualTo(expected));
            }

            Assert.That(pool.ActiveDecalCount, Is.EqualTo(24));
            Assert.That(pool.LastDecalSlotIndex, Is.EqualTo(0),
                "25th decal must recycle FIFO slot 0 cleanly.");
            Assert.That(pool.TotalDecalsPlaced, Is.EqualTo(25));
        }

        [UnityTest]
        public IEnumerator VisceralGoreController_HeadPopHidesHeadExtinguishesEyesAndPoolRecycleRestoresHead()
        {
            CoopGoreVfxPool pool = CreatePool();
            (CoopVisceralGoreController gore, Transform head, CoopZombieEyeGlowController eyeGlow, CoopProceduralViewModelAnimator vmAnim, CoopLensBloodSplatterHud _) =
                CreateZombieAndShooterRig();
            yield return null;

            DismembermentPlan plan = gore.ExecuteDismemberment(
                ZombieHitZone.Head,
                isFatal: true,
                isLimbSever: false,
                head.position,
                Vector3.forward,
                "wpn_m870_pump",
                isLocalShooter: true,
                localViewModel: vmAnim);

            Assert.That(plan.Mode, Is.EqualTo(DismembermentMode.HeadPopExplosion));
            Assert.That(gore.IsHeadHidden, Is.True);
            Assert.That(head.localScale, Is.EqualTo(Vector3.zero));
            Assert.That(gore.NeckStumpHandle, Is.GreaterThanOrEqualTo(0));
            Assert.That(pool.ActiveStumpCount, Is.EqualTo(1));
            Assert.That(pool.ActiveGibCount, Is.EqualTo(5));
            Assert.That(eyeGlow.IsAliveGlowActive, Is.False);
            Assert.That(eyeGlow.CurrentGlowFactor01, Is.EqualTo(0f));
            Assert.That(vmAnim.IsMicroHitstopActive, Is.True);
            Assert.That(Time.timeScale, Is.EqualTo(1.0f));

            // Zombie pool recycle restores hidden head mesh and detaches stump cleanly
            gore.ResetForPool();
            Assert.That(gore.IsHeadHidden, Is.False);
            Assert.That(head.localScale, Is.EqualTo(Vector3.one));
            Assert.That(gore.NeckStumpHandle, Is.EqualTo(-1));
            Assert.That(pool.ActiveStumpCount, Is.EqualTo(0));
        }

        [UnityTest]
        public IEnumerator ReducedGore_SkipsGibsStumpsAndLensBlood_WhilePreservingMistAndAudio()
        {
            CoopGoreVfxPool pool = CreatePool();
            (CoopVisceralGoreController gore, Transform head, _, CoopProceduralViewModelAnimator vmAnim, CoopLensBloodSplatterHud lensHud) =
                CreateZombieAndShooterRig();
            CoopGoreSettings.SetReducedGore(true, persist: false);
            yield return null;

            DismembermentPlan plan = gore.ExecuteDismemberment(
                ZombieHitZone.Head,
                isFatal: true,
                isLimbSever: false,
                head.position,
                Vector3.forward,
                "wpn_m9_9mm",
                isLocalShooter: true,
                localViewModel: vmAnim);

            Assert.That(plan.GibCount, Is.EqualTo(0));
            Assert.That(plan.LensDropletCount, Is.EqualTo(0));
            Assert.That(pool.ActiveGibCount, Is.EqualTo(0));
            Assert.That(pool.ActiveStumpCount, Is.EqualTo(0));
            Assert.That(lensHud.ActiveDropletCount, Is.EqualTo(0));
            Assert.That(pool.TotalBloodBurstsTriggered, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator SteadyState_GorePoolAndLensSplatter_AllocateZeroBytesPerFrame()
        {
            CoopGoreVfxPool pool = CreatePool();
            (CoopVisceralGoreController gore, Transform head, _, CoopProceduralViewModelAnimator vmAnim, CoopLensBloodSplatterHud lensHud) =
                CreateZombieAndShooterRig();
            yield return null;

            // Warmup JIT & caches
            gore.ExecuteDismemberment(ZombieHitZone.Head, true, false, head.position, Vector3.forward, "wpn_m870_pump", true, vmAnim);
            lensHud.TriggerSplatter(3, 0.85f);
            pool.StepPoolForTesting(1f / 60f);
            lensHud.StepForTesting(1f / 60f);
            gore.ResetForPool();
            pool.ClearAll();
            lensHud.ClearAll();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                if (f == 10)
                {
                    gore.ExecuteDismemberment(ZombieHitZone.Head, true, false, head.position, Vector3.forward, "wpn_m870_pump", true, vmAnim);
                    lensHud.TriggerSplatter(2, 0.70f);
                }

                pool.StepPoolForTesting(1f / 60f);
                lensHud.StepForTesting(1f / 60f);
                vmAnim.TickProceduralMotion(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopGoreVfxPool, CoopVisceralGoreController, and CoopLensBloodSplatterHud steady-state ticks must allocate 0 B/frame GC.");
            Assert.That(Time.timeScale, Is.EqualTo(1.0f));
        }

        private CoopGoreVfxPool CreatePool()
        {
            if (CoopGoreVfxPool.Instance != null)
                UnityEngine.Object.DestroyImmediate(CoopGoreVfxPool.Instance.gameObject);

            var go = new GameObject("SFeel08GorePool");
            _spawned.Add(go);
            var pool = go.AddComponent<CoopGoreVfxPool>();
            pool.EnsurePrewarmed();
            return pool;
        }

        private (
            CoopVisceralGoreController gore,
            Transform head,
            CoopZombieEyeGlowController eyeGlow,
            CoopProceduralViewModelAnimator vmAnim,
            CoopLensBloodSplatterHud lensHud) CreateZombieAndShooterRig()
        {
            var zombieGo = new GameObject("SFeel08Zombie");
            zombieGo.transform.position = new Vector3(0f, 0f, 1.5f);
            _spawned.Add(zombieGo);

            var neck = new GameObject("Neck").transform;
            neck.SetParent(zombieGo.transform, false);
            neck.localPosition = new Vector3(0f, 1.45f, 0f);

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere).transform;
            head.name = "Head";
            head.SetParent(neck, false);
            head.localPosition = new Vector3(0f, 0.18f, 0f);

            var eyeGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eyeGo.name = "LeftEyeGlow";
            eyeGo.transform.SetParent(head, false);
            var eyeGlow = zombieGo.AddComponent<CoopZombieEyeGlowController>();
            eyeGlow.BindEyeRenderers(new[] { eyeGo.GetComponent<Renderer>() });
            eyeGlow.ConfigureForArchetype(ZombieArchetype.Shambler);

            var gore = zombieGo.AddComponent<CoopVisceralGoreController>();
            gore.BindHeadAndNeckForTesting(head, neck, eyeGlow);

            var shooterGo = new GameObject("SFeel08Shooter");
            _spawned.Add(shooterGo);
            var weaponPivot = new GameObject("WeaponPivot").transform;
            weaponPivot.SetParent(shooterGo.transform, false);
            var profile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _spawnedAssets.Add(profile);
            var vmAnim = shooterGo.AddComponent<CoopProceduralViewModelAnimator>();
            vmAnim.ConfigureBindings(weaponPivot, null, null);
            vmAnim.SetProfile(profile, null);

            var canvasGo = new GameObject("SFeel08HudCanvas", typeof(RectTransform), typeof(Canvas));
            _spawned.Add(canvasGo);
            var lensHud = canvasGo.AddComponent<CoopLensBloodSplatterHud>();
            lensHud.Configure(canvasGo.GetComponent<RectTransform>());

            return (gore, head, eyeGlow, vmAnim, lensHud);
        }
    }
}
