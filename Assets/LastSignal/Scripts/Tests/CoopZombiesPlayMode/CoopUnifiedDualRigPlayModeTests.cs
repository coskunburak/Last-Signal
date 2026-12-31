using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    /// <summary>
    /// S-CHAR-08 PlayMode Verification Suite:
    /// - 1P Synty Arm Driver solves RightHand_IK -> Grip_R and LeftHand_IK -> Grip_L across weapon swaps
    ///   (M9 -> M870 -> wpn_arc_disruptor) with BuildCount == 1 (never rebuilding per frame).
    /// - 5-Stage Reload detaches/lowers LeftHand_IK at MagOut and restores it at Ready.
    /// - DualRigVisibilityController F5/5 toggle isolates FP_ViewModel & TP_LocalBody cleanly with <= 1 SpotLight
    ///   and 0 B steady-state GC allocation across frames.
    /// - Pistol Grip_R palm seat and tight Grip_L wrap calibration are idempotent.
    /// </summary>
    public sealed class CoopUnifiedDualRigPlayModeTests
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
        public IEnumerator FirstPersonSyntyDriver_WeaponCycleM9M870Arc_SolvesBothHandsAndZeroBuildPerFrame()
        {
            GameObject camRoot = new GameObject("FP_CameraRoot");
            _spawned.Add(camRoot);

            CoopFirstPersonAnimationRigDriver driver = SpawnFirstPersonArmDriver(camRoot.transform);
            yield return null;

            Assert.That(driver.IsRigReady, Is.True);
            int initialBuildCount = driver.BuildCount;
            Assert.That(initialBuildCount, Is.EqualTo(1));

            string[] weaponIds = { "wpn_m9_9mm", "wpn_m870_pump", "wpn_arc_disruptor" };
            for (int i = 0; i < weaponIds.Length; i++)
            {
                GameObject weaponGo = new GameObject("VM_" + weaponIds[i]);
                weaponGo.transform.SetParent(camRoot.transform, false);
                weaponGo.transform.localPosition = new Vector3(0.14f, -0.15f, 0.34f);

                CoopWeaponSocketProfile profile = CoopWeaponSocketProfile.EnsureOnWeapon(
                    weaponGo,
                    weaponIds[i],
                    recalibrateGripL: true);

                driver.SetWeaponState(weaponIds[i], profile, weaponGo.transform);
                driver.SetCombatState(0f, FirstPersonReloadStage.Ready, false, false);

                yield return null;
                yield return null;

                Assert.That(driver.BuildCount, Is.EqualTo(initialBuildCount),
                    $"RigBuilder.Build() must not run per-frame during weapon cycle ({weaponIds[i]}).");
                Assert.That(Vector3.Distance(driver.RightHandIkTarget.position, profile.GripR.position),
                    Is.LessThan(0.01f));
                Assert.That(Vector3.Distance(driver.LeftHandIkTarget.position, profile.GripL.position),
                    Is.LessThan(0.01f));
                Assert.That(driver.RightHandIkConstraint.weight, Is.GreaterThan(0.95f));
                Assert.That(driver.LeftHandIkConstraint.weight, Is.GreaterThan(0.95f));

                // Verify 5-stage reload MagOut drops LeftHand_IK weight cleanly, then Ready restores it.
                driver.SetCombatState(0f, FirstPersonReloadStage.MagOut, true, false);
                float magOutElapsed = 0f;
                int magOutFrames = 0;
                while (magOutElapsed < 0.35f && magOutFrames < 1200)
                {
                    yield return null;
                    magOutElapsed += Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
                    magOutFrames++;
                }

                Assert.That(driver.LeftHandIkConstraint.weight, Is.LessThan(0.35f));

                driver.SetCombatState(0f, FirstPersonReloadStage.Ready, false, false);
                float readyElapsed = 0f;
                int readyFrames = 0;
                while (readyElapsed < 0.35f && readyFrames < 1200)
                {
                    yield return null;
                    readyElapsed += Mathf.Clamp(Time.deltaTime, 0f, 0.05f);
                    readyFrames++;
                }

                Assert.That(driver.LeftHandIkConstraint.weight, Is.GreaterThan(0.90f));

                UnityEngine.Object.DestroyImmediate(weaponGo);
            }
        }

        [UnityTest]
        public IEnumerator DualRigVisibilityAndFlashlight_F5ToggleAndSingleSpotLight_ZeroGcSteadyState()
        {
            CoopDualRigLayers.RefreshCache();

            GameObject root = new GameObject("DualRigUnifiedHarness");
            _spawned.Add(root);

            GameObject fpWeaponRoot = new GameObject("WeaponHolder");
            fpWeaponRoot.transform.SetParent(root.transform, false);
            GameObject fpMeshGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fpMeshGo.transform.SetParent(fpWeaponRoot.transform, false);

            GameObject fpArmsGo = SpawnFirstPersonArmDriver(root.transform).gameObject;

            GameObject tpRoot = new GameObject("ThirdPersonBodyRoot");
            tpRoot.transform.SetParent(root.transform, false);
            GameObject tpMeshGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            tpMeshGo.transform.SetParent(tpRoot.transform, false);

            GameObject fpSocket = new GameObject("FP_FlashlightSocket");
            fpSocket.transform.SetParent(fpWeaponRoot.transform, false);
            GameObject tpSocket = new GameObject("TP_FlashlightSocket");
            tpSocket.transform.SetParent(tpRoot.transform, false);
            tpSocket.transform.localPosition = new Vector3(0.15f, 1.32f, 0.40f);

            GameObject lightGo = new GameObject("UnifiedSpotLight");
            lightGo.transform.SetParent(root.transform, false);
            Light spotLight = lightGo.AddComponent<Light>();
            spotLight.type = LightType.Spot;

            CoopDualRigFlashlightRouter router = root.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(null, spotLight, fpSocket.transform, tpSocket.transform);

            CoopDualRigVisibilityController visibility = root.AddComponent<CoopDualRigVisibilityController>();
            visibility.Configure(
                fpWeaponRoot.transform,
                tpRoot.transform,
                null,
                router,
                tpRoot.transform,
                fpArmsGo.transform);

            visibility.ApplyState(
                isLocalOwner: true,
                isThirdPersonDebugActive: false,
                isDeadOrSpectating: false,
                isFlashlightEnabled: true);

            yield return null;

            Assert.That(fpWeaponRoot.activeSelf, Is.True);
            Assert.That(fpArmsGo.activeSelf, Is.True);
            Assert.That(CountActiveSpotLights(root), Is.LessThanOrEqualTo(1));

            // Toggle into 3P inspection mode via public ToggleThirdPersonDebug()
            bool now3P = visibility.ToggleThirdPersonDebug();
            Assert.That(now3P, Is.True);
            yield return null;

            Assert.That(fpWeaponRoot.activeSelf, Is.False);
            Assert.That(fpArmsGo.activeSelf, Is.False);
            Assert.That(CountActiveSpotLights(root), Is.LessThanOrEqualTo(1));

            // Warm-up steady-state Update/Router ticks, then assert 0 B/frame main-thread GC allocation.
            for (int w = 0; w < 5; w++)
                yield return null;

            router.TickRouterImmediate();
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                router.TickRouterImmediate();
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Steady-state Dual-Rig Update loop must allocate 0 B/frame.");
        }

        [Test]
        public void WeaponSocketProfile_PistolPalmSeatCalibration_IsIdempotentAndTightWrap()
        {
            GameObject pistol = new GameObject("TestPistol_M9");
            _spawned.Add(pistol);

            CoopWeaponSocketProfile first = CoopWeaponSocketProfile.EnsureOnWeapon(
                pistol,
                "wpn_m9_9mm",
                recalibrateGripL: true);

            Vector3 calibratedGripR = first.GripR.localPosition;
            Vector3 calibratedGripL = first.GripL.localPosition;

            CoopWeaponSocketProfile second = CoopWeaponSocketProfile.EnsureOnWeapon(
                pistol,
                "wpn_m9_9mm",
                recalibrateGripL: true);

            Assert.That(Vector3.Distance(second.GripR.localPosition, calibratedGripR), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(second.GripL.localPosition, calibratedGripL), Is.LessThan(0.0001f));
            Assert.That(Vector3.Distance(second.GripL.localPosition, second.GripR.localPosition), Is.LessThan(0.045f));
        }

        private CoopFirstPersonAnimationRigDriver SpawnFirstPersonArmDriver(Transform parent)
        {
#if UNITY_EDITOR
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/ViewModels/PF_SyntyArms_1P_Starter.prefab");
            if (prefab != null)
            {
                GameObject instance = UnityEngine.Object.Instantiate(prefab, parent, false);
                CoopFirstPersonAnimationRigDriver existing = instance.GetComponent<CoopFirstPersonAnimationRigDriver>();
                if (existing != null)
                {
                    existing.InitializeRigIfNeeded();
                    return existing;
                }
                UnityEngine.Object.DestroyImmediate(instance);
            }
#endif
            // Fallback synthetic Synty-named hierarchy for isolated PlayMode test environments.
            GameObject rigRoot = new GameObject("Synthetic_VM_SyntyArms");
            rigRoot.transform.SetParent(parent, false);

            CreateArmChain(rigRoot.transform, "L", new Vector3(-0.19f, 0f, 0f), new Vector3(-0.19f, -0.26f, 0.05f), new Vector3(-0.15f, -0.18f, 0.30f));
            CreateArmChain(rigRoot.transform, "R", new Vector3(0.19f, 0f, 0f), new Vector3(0.19f, -0.26f, 0.05f), new Vector3(0.15f, -0.18f, 0.30f));

            CoopFirstPersonAnimationRigDriver driver = rigRoot.AddComponent<CoopFirstPersonAnimationRigDriver>();
            driver.InitializeRigIfNeeded();
            return driver;
        }

        private static void CreateArmChain(
            Transform root,
            string side,
            Vector3 shoulderPos,
            Vector3 elbowPos,
            Vector3 handPos)
        {
            Transform clavicle = new GameObject("Clavicle_" + side).transform;
            clavicle.SetParent(root, false);
            clavicle.localPosition = shoulderPos * 0.4f;

            Transform shoulder = new GameObject("Shoulder_" + side).transform;
            shoulder.SetParent(clavicle, false);
            shoulder.position = root.TransformPoint(shoulderPos);

            Transform elbow = new GameObject("Elbow_" + side).transform;
            elbow.SetParent(shoulder, false);
            elbow.position = root.TransformPoint(elbowPos);

            Transform hand = new GameObject("Hand_" + side).transform;
            hand.SetParent(elbow, false);
            hand.position = root.TransformPoint(handPos);

            Transform finger = new GameObject(side == "R" ? "Finger_01.001" : "Finger_01").transform;
            finger.SetParent(hand, false);
            finger.localPosition = new Vector3(0f, 0f, 0.06f);

            Transform thumb = new GameObject(side == "R" ? "Thumb_01.001" : "Thumb_01").transform;
            thumb.SetParent(hand, false);
            thumb.localPosition = new Vector3(0f, 0.03f, 0.03f);
        }

        private static int CountActiveSpotLights(GameObject root)
        {
            Light[] lights = root.GetComponentsInChildren<Light>(false);
            int count = 0;
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].enabled && lights[i].type == LightType.Spot)
                    count++;
            }
            return count;
        }
    }
}
