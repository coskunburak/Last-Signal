using System;
using System.Collections;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class CoopZombieEyeGlowPlayModeTests
    {
        private GameObject _rootGo;
        private int _originalQualityLevel;

        [SetUp]
        public void SetUp()
        {
            _originalQualityLevel = QualitySettings.GetQualityLevel();
        }

        [TearDown]
        public void TearDown()
        {
            if (_rootGo != null)
                UnityEngine.Object.DestroyImmediate(_rootGo);
            QualitySettings.SetQualityLevel(_originalQualityLevel, applyExpensiveChanges: false);
        }

        [UnityTest]
        public IEnumerator PrefabAndRuntimeController_GlowsAliveAcrossPresets_ExtinguishesOnDeath_AndResetsOnRecycle()
        {
#if UNITY_EDITOR
            GameObject shamblerPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/CoopZombies/Zombies/PF_Zombie_Shambler.prefab");
            Assert.IsNotNull(shamblerPrefab, "PF_Zombie_Shambler.prefab must exist.");
            _rootGo = UnityEngine.Object.Instantiate(shamblerPrefab);
#else
            _rootGo = new GameObject("EyeGlowTestZombie");
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                eye.name = side < 0 ? "LeftEyeGlow" : "RightEyeGlow";
                eye.transform.SetParent(_rootGo.transform, false);
            }
            _rootGo.AddComponent<CoopZombieEyeGlowController>();
#endif

            yield return null;

            CoopZombieEyeGlowController eyeCtrl = _rootGo.GetComponent<CoopZombieEyeGlowController>();
            Assert.IsNotNull(eyeCtrl, "Zombie prefab must include CoopZombieEyeGlowController.");
            Assert.AreEqual(2, eyeCtrl.EyeRendererCount);
            Assert.IsTrue(eyeCtrl.IsAliveGlowActive);
            Assert.AreEqual(1f, eyeCtrl.CurrentGlowFactor01, 0.0001f);
            Assert.GreaterOrEqual(eyeCtrl.CurrentAppliedHdrIntensity, 3.5f);

            // REQ-UI-001: Must stay active & visible on Low quality preset.
            QualitySettings.SetQualityLevel(0, applyExpensiveChanges: false);
            eyeCtrl.ConfigureForArchetype(ZombieArchetype.ArmoredRiot, 1f);
            eyeCtrl.ResetForRespawn();
            Assert.IsTrue(eyeCtrl.IsAliveGlowActive);
            Assert.GreaterOrEqual(eyeCtrl.CurrentAppliedHdrIntensity, 3.5f);

            Renderer[] allRenderers = _rootGo.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r != null && (r.name == "LeftEyeGlow" || r.name == "RightEyeGlow"))
                {
                    Assert.IsTrue(r.enabled, "Eye renderer must stay enabled while zombie is alive.");
                    Assert.AreEqual(ShadowCastingMode.Off, r.shadowCastingMode);
                    Assert.IsFalse(r.receiveShadows);
                }
            }

            // Extinguish on death.
            eyeCtrl.TriggerDeathExtinguish(0.18f);
            Assert.IsFalse(eyeCtrl.IsAliveGlowActive);
            eyeCtrl.TickFade(0.10f);
            Assert.Less(eyeCtrl.CurrentGlowFactor01, 0.6f);
            eyeCtrl.TickFade(0.12f);
            Assert.AreEqual(0f, eyeCtrl.CurrentGlowFactor01, 0.0001f);
            Assert.AreEqual(0f, eyeCtrl.CurrentAppliedHdrIntensity, 0.0001f);

            // Reset cleanly on pool recycle.
            eyeCtrl.ResetForRespawn();
            Assert.IsTrue(eyeCtrl.IsAliveGlowActive);
            Assert.AreEqual(1f, eyeCtrl.CurrentGlowFactor01, 0.0001f);
            Assert.GreaterOrEqual(eyeCtrl.CurrentAppliedHdrIntensity, 3.5f);
        }

        [UnityTest]
        public IEnumerator SteadyStateAliveAndFaded_AllocatesZeroBytesPerFrame()
        {
            _rootGo = new GameObject("EyeGlowGcTest");
            for (int side = -1; side <= 1; side += 2)
            {
                GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                eye.name = side < 0 ? "LeftEyeGlow" : "RightEyeGlow";
                eye.transform.SetParent(_rootGo.transform, false);
            }
            CoopZombieEyeGlowController eyeCtrl = _rootGo.AddComponent<CoopZombieEyeGlowController>();
            yield return null;

            eyeCtrl.ConfigureForArchetype(ZombieArchetype.Shambler, 1f);
            eyeCtrl.TriggerDeathExtinguish(0.18f);
            for (int i = 0; i < 5; i++)
                eyeCtrl.TickFade(0.016f);

            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                eyeCtrl.TickFade(0.016f);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before, "CoopZombieEyeGlowController steady-state & fade must allocate 0 B/frame.");
        }
    }
}
