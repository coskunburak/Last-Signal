using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    /// <summary>
    /// S-CHAR-08.1 Unified POLYGON 1P ViewModel PlayMode Verification Suite:
    /// - Zero Legacy Flesh Arms guard (rejects WradArms / CoopFirstPersonViewModelRig & verifies FP_ViewModel layer + ShadowCastingMode.Off).
    /// - 1P Motion & Recoil Coupling across 15 frames of walk bob + sway + firing recoil on FP_UnifiedMotionPivot
    ///   (proving POLYGON arms and weapon move identically with both hands locked to Grip_R / Grip_L).
    /// - Weapon cycle M9 -> M870 -> wpn_arc_disruptor with 0 B steady-state GC allocation.
    /// </summary>
    public sealed class CoopUnified1PViewModelPlayModeTests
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

        [Test]
        public void ZeroLegacyFleshArmsGuard_RejectsWradArms_AndEnforcesFpViewModelLayer()
        {
            GameObject fakeLegacy = new GameObject("PF_1P_WradArms_Rig");
            _spawned.Add(fakeLegacy);
            fakeLegacy.AddComponent<CoopFirstPersonViewModelRig>();
            Assert.That(CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(fakeLegacy), Is.True);

            GameObject camRoot = new GameObject("ViewModelCamera");
            _spawned.Add(camRoot);
            CoopDualRigLayers.RefreshCache();

            CoopFirstPersonAnimationRigDriver driver = SpawnFirstPersonArmDriver(camRoot.transform);
            Assert.That(CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(driver.gameObject), Is.False);
            Assert.That(driver.GetComponentInChildren<CoopFirstPersonViewModelRig>(true), Is.Null);

            if (CoopDualRigLayers.FpViewModelLayer >= 0)
                Assert.That(driver.gameObject.layer, Is.EqualTo(CoopDualRigLayers.FpViewModelLayer));

            Renderer[] renderers = driver.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Assert.That(renderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off));
                Assert.That(renderers[i].receiveShadows, Is.False);
            }
        }

        [UnityTest]
        public IEnumerator MotionAndRecoilCoupling_MovesArmsAndWeaponAsUnifiedUnit_For15Frames()
        {
            GameObject camRoot = new GameObject("ViewModelCamera");
            _spawned.Add(camRoot);

            GameObject motionPivot = new GameObject("FP_UnifiedMotionPivot");
            motionPivot.transform.SetParent(camRoot.transform, false);

            GameObject weaponMount = new GameObject("FP_WeaponMount");
            weaponMount.transform.SetParent(motionPivot.transform, false);

            CoopFirstPersonAnimationRigDriver driver = SpawnFirstPersonArmDriver(motionPivot.transform);
            ViewModelMotionProfile profileAsset = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            CoopProceduralViewModelAnimator animator = camRoot.AddComponent<CoopProceduralViewModelAnimator>();
            animator.ConfigureBindings(weaponMount.transform, camRoot.transform, null, null, motionPivot.transform);
            animator.SetProfile(profileAsset, null);

            string[] weapons = { "wpn_m9_9mm", "wpn_m870_pump", "wpn_arc_disruptor" };
            for (int w = 0; w < weapons.Length; w++)
            {
                GameObject weaponGo = new GameObject("VM_" + weapons[w]);
                weaponGo.transform.SetParent(weaponMount.transform, false);
                CoopWeaponSocketProfile sockets = CoopWeaponSocketProfile.EnsureOnWeapon(
                    weaponGo, weapons[w], recalibrateGripL: true);

                driver.SetWeaponState(weapons[w], sockets, weaponGo.transform);
                driver.SetCombatState(0f, FirstPersonReloadStage.Ready, false, false);

                yield return null;

                for (int frame = 0; frame < 15; frame++)
                {
                    if (frame % 4 == 0)
                        animator.TriggerFireRecoil();

                    animator.SetLocomotionState(
                        new Vector3(1.5f, 0f, 4.5f),
                        Vector3.right,
                        isGrounded: true,
                        isSprinting: false,
                        lookDelta: new Vector2(Mathf.Sin(frame) * 6f, Mathf.Cos(frame) * 4f));
                    animator.TickProceduralMotion(1f / 60f);

                    yield return null;

                    Assert.That(Vector3.Distance(driver.RightHandBone.position, sockets.GripR.position),
                        Is.LessThan(0.04f),
                        $"1P Right hand drifted from Grip_R on {weapons[w]} frame {frame}");
                    Assert.That(Vector3.Distance(driver.LeftHandBone.position, sockets.GripL.position),
                        Is.LessThan(0.06f),
                        $"1P Left hand drifted from Grip_L on {weapons[w]} frame {frame}");
                }

                // Steady-state 0 B/frame GC check over 10 frames on active weapon.
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int g = 0; g < 10; g++)
                    yield return null;
                long after = GC.GetAllocatedBytesForCurrentThread();
                Assert.That(after - before, Is.EqualTo(0L),
                    $"1P Unified Motion + IK driver allocated bytes on {weapons[w]}.");

                UnityEngine.Object.DestroyImmediate(weaponGo);
            }

            UnityEngine.Object.DestroyImmediate(profileAsset);
        }

        private CoopFirstPersonAnimationRigDriver SpawnFirstPersonArmDriver(Transform parent)
        {
#if UNITY_EDITOR
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/LastSignal/Prefabs/ViewModels/PF_SyntyArms_1P_Starter.prefab");
            if (prefab != null && !CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(prefab))
            {
                GameObject instance = UnityEngine.Object.Instantiate(prefab, parent, false);
                instance.name = "FP_SyntyArmsRoot";
                CoopFirstPersonAnimationRigDriver existing = instance.GetComponent<CoopFirstPersonAnimationRigDriver>();
                if (existing != null)
                {
                    existing.InitializeRigIfNeeded();
                    return existing;
                }
                UnityEngine.Object.DestroyImmediate(instance);
            }
#endif
            GameObject rigRoot = new GameObject("FP_SyntyArmsRoot");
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

            Transform index = new GameObject(side == "R" ? "IndexFinger_01.001" : "IndexFinger_01").transform;
            index.SetParent(hand, false);
            index.localPosition = new Vector3(0f, 0.015f, 0.06f);

            Transform finger = new GameObject(side == "R" ? "Finger_01.001" : "Finger_01").transform;
            finger.SetParent(hand, false);
            finger.localPosition = new Vector3(0f, -0.015f, 0.06f);
        }
    }
}
