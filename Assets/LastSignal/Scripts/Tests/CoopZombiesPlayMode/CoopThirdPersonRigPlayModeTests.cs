using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Animations;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopThirdPersonRigPlayModeTests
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
        public IEnumerator VisibilityController_ConfigureForLocalOwnerTrue_SetsShadowsOnlyAndEnables1PViewModel()
        {
#if UNITY_EDITOR
            (CoopCharacterVisibilityController vis, CoopFirstPersonViewModelRig fpRig, CoopViewModelCameraSetup camSetup, GameObject holderGo, GameObject tpBody, GameObject tpWeapon) =
                CreateVisibilityTestRig();

            yield return null;

            vis.ConfigureForLocalOwner(true);

            Assert.That(vis.IsLocalOwner, Is.True);
            Assert.That(fpRig.IsVisible, Is.True);
            Assert.That(camSetup.ViewModelCamera.enabled, Is.True);
            Assert.That(holderGo.activeSelf, Is.True);

            Renderer[] bodyRenderers = tpBody.GetComponentsInChildren<Renderer>(true);
            Assert.That(bodyRenderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < bodyRenderers.Length; i++)
                Assert.That(bodyRenderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly));

            Renderer[] weaponRenderers = tpWeapon.GetComponentsInChildren<Renderer>(true);
            Assert.That(weaponRenderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < weaponRenderers.Length; i++)
                Assert.That(weaponRenderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator VisibilityController_ConfigureForLocalOwnerFalse_SetsShadowCastingOnAndDisables1PViewModel()
        {
#if UNITY_EDITOR
            (CoopCharacterVisibilityController vis, CoopFirstPersonViewModelRig fpRig, CoopViewModelCameraSetup camSetup, GameObject holderGo, GameObject tpBody, GameObject tpWeapon) =
                CreateVisibilityTestRig();

            yield return null;

            vis.ConfigureForLocalOwner(false);

            Assert.That(vis.IsLocalOwner, Is.False);
            Assert.That(fpRig.IsVisible, Is.False);
            Assert.That(camSetup.ViewModelCamera.enabled, Is.False);
            Assert.That(holderGo.activeSelf, Is.False);

            Renderer[] bodyRenderers = tpBody.GetComponentsInChildren<Renderer>(true);
            Assert.That(bodyRenderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                Assert.That(bodyRenderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
                Assert.That(bodyRenderers[i].gameObject.layer, Is.EqualTo(0));
            }

            Renderer[] weaponRenderers = tpWeapon.GetComponentsInChildren<Renderer>(true);
            Assert.That(weaponRenderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < weaponRenderers.Length; i++)
            {
                Assert.That(weaponRenderers[i].shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
                Assert.That(weaponRenderers[i].gameObject.layer, Is.EqualTo(0));
            }
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ThirdPersonRig_ApplyLocomotionUpperBodyAndTriggers_AllocateZeroBytesInSteadyState()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.ThirdPersonSurvivorPrefab, Is.Not.Null);

            GameObject tpGo = UnityEngine.Object.Instantiate(catalog.ThirdPersonSurvivorPrefab);
            _spawned.Add(tpGo);
            var rig = tpGo.GetComponent<CoopThirdPersonRigController>();

            GameObject weaponGo = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm")));
            _spawned.Add(weaponGo);
            rig.AttachWorldWeapon(weaponGo.GetComponent<WeaponSocketAuthoring>());
            yield return null;

            // Warmup all branches
            rig.ApplyLocomotion(0.5f, 0.8f, false, false, true);
            rig.ApplyUpperBodyState(-25f, 0, true, false, false);
            rig.TriggerFire();
            rig.TriggerReload();
            rig.TriggerMelee();
            rig.SyncThirdPersonIkImmediate(1f / 60f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                float mx = Mathf.Sin(f * 0.1f);
                float my = Mathf.Cos(f * 0.1f);
                rig.ApplyLocomotion(mx, my, f % 20 > 10, f % 30 > 20, true);
                rig.ApplyUpperBodyState(-45f + f * 1.5f, f % 2, f % 10 < 5, false, false);
                if (f == 10) rig.TriggerFire();
                if (f == 25) rig.TriggerReload();
                if (f == 45) rig.TriggerMelee();
                rig.SyncThirdPersonIkImmediate(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopThirdPersonRigController steady-state locomotion, upper-body IK & triggers must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ThirdPersonRig_AimPitchIk_ClampsVerticalPitchAndMovesAimTargetForRoofVsCrawler()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            GameObject tpGo = UnityEngine.Object.Instantiate(catalog.ThirdPersonSurvivorPrefab);
            _spawned.Add(tpGo);
            var rig = tpGo.GetComponent<CoopThirdPersonRigController>();
            yield return null;

            // Looking UP at roof (-120 deg clamped to -75 deg)
            rig.ApplyUpperBodyState(-120f, 0, true, false, false);
            Assert.That(rig.CurrentClampedAimPitchDegrees, Is.EqualTo(-75f).Within(0.001f));
            float roofAimY = rig.AimTarget.localPosition.y;

            // Looking DOWN at crawler (+120 deg clamped to +75 deg)
            rig.ApplyUpperBodyState(120f, 0, true, false, false);
            Assert.That(rig.CurrentClampedAimPitchDegrees, Is.EqualTo(75f).Within(0.001f));
            float crawlerAimY = rig.AimTarget.localPosition.y;

            Assert.That(roofAimY, Is.GreaterThan(crawlerAimY + 4.0f),
                "AimTarget must move noticeably higher when aiming up at roofs vs down at Crawlers.");
            Assert.That(rig.UpperChestAimIk.weight, Is.GreaterThan(0.2f));
            Assert.That(rig.HeadAimIk.weight, Is.GreaterThan(0.5f));
            Assert.That(rig.UpperBodyLayerWeight, Is.EqualTo(1f).Within(0.001f));

            // Downed suppresses UpperBody weapon layer & Aim Pitch IK weights cleanly
            rig.ApplyUpperBodyState(-30f, 0, false, isDowned: true, isReviving: false);
            Assert.That(rig.UpperBodyLayerWeight, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.UpperChestAimIk.weight, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rig.HeadAimIk.weight, Is.EqualTo(0f).Within(0.001f));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ThirdPersonRig_AttachWorldWeapon_DrivesLeftHandIkAndSuppressesDuringReloadMeleeAndDowned()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            GameObject tpGo = UnityEngine.Object.Instantiate(catalog.ThirdPersonSurvivorPrefab);
            _spawned.Add(tpGo);
            var rig = tpGo.GetComponent<CoopThirdPersonRigController>();

            GameObject weaponGo = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(new WeaponId("wpn_ar556_carbine")));
            _spawned.Add(weaponGo);
            var sockets = weaponGo.GetComponent<WeaponSocketAuthoring>();

            rig.AttachWorldWeapon(sockets);
            yield return null;

            Assert.That(rig.AttachedWorldWeaponSockets, Is.SameAs(sockets));
            Assert.That(weaponGo.transform.parent, Is.SameAs(rig.RightHandWeaponMount));
            Assert.That(weaponGo.layer, Is.EqualTo(0));
            Assert.That(rig.LeftHandIkWeight, Is.EqualTo(1f).Within(0.001f));
            Assert.That(Vector3.Distance(rig.LeftHandTarget.position, sockets.LeftHandGrip.position), Is.LessThan(0.002f));

            rig.TriggerReload();
            Assert.That(rig.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f), "Reload must suppress 3P LeftHand IK.");

            // Let suppress timer expire
            for (int i = 0; i < 85; i++)
                rig.SyncThirdPersonIkImmediate(0.02f);
            Assert.That(rig.LeftHandIkWeight, Is.EqualTo(1f).Within(0.001f), "LeftHand IK must restore after reload.");

            rig.TriggerMelee();
            Assert.That(rig.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f), "Melee must suppress 3P LeftHand IK.");

            rig.ApplyUpperBodyState(0f, 1, false, isDowned: true, isReviving: false);
            Assert.That(rig.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f), "Downed state must suppress 3P LeftHand IK.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ThirdPersonRig_CatalogPrefabAndControllerAssets_MeetUrpHumanoidAndTeardownContracts()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.ThirdPersonSurvivorPrefab, Is.Not.Null);

            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>("Assets/LastSignal/Animation/Mask_UpperBody.mask");
            AnimatorController ac = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/LastSignal/Animation/AC_Survivor_3P.controller");
            Assert.That(mask, Is.Not.Null);
            Assert.That(ac, Is.Not.Null);
            Assert.That(ac.layers.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(ac.layers[1].avatarMask, Is.SameAs(mask));
            Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.Body), Is.True);
            Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg), Is.False);
            Assert.That(mask.GetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg), Is.False);

            GameObject tpGo = UnityEngine.Object.Instantiate(catalog.ThirdPersonSurvivorPrefab);
            _spawned.Add(tpGo);
            var rig = tpGo.GetComponent<CoopThirdPersonRigController>();

            Assert.That(rig, Is.Not.Null);
            Assert.That(rig.Animator, Is.Not.Null);
            Assert.That(rig.Animator.isHuman, Is.True);
            Assert.That(rig.Animator.applyRootMotion, Is.False);
            Assert.That(rig.RigBuilder, Is.Not.Null);
            Assert.That(rig.UpperChestAimIk, Is.Not.Null);
            Assert.That(rig.HeadAimIk, Is.Not.Null);
            Assert.That(rig.LeftHandIk, Is.Not.Null);
            Assert.That(rig.RightHandWeaponMount, Is.Not.Null);

            Renderer[] renderers = tpGo.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < renderers.Length; i++)
            {
                Material mat = renderers[i].sharedMaterial;
                Assert.That(mat, Is.Not.Null);
                Assert.That(mat.shader, Is.Not.Null);
                Assert.That(mat.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            }

            yield return null;

            // Teardown safety check
            tpGo.SetActive(false);
            Assert.That(rig.AttachedWorldWeaponSockets, Is.Null);
            Assert.That(rig.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f));
#else
            yield return null;
#endif
        }

#if UNITY_EDITOR
        private (
            CoopCharacterVisibilityController vis,
            CoopFirstPersonViewModelRig fpRig,
            CoopViewModelCameraSetup camSetup,
            GameObject holderGo,
            GameObject tpBody,
            GameObject tpWeapon) CreateVisibilityTestRig()
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            var root = new GameObject("VisibilityParityTestRoot");
            _spawned.Add(root);

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(root.transform, false);
            var baseCam = camGo.AddComponent<Camera>();

            var camRig = root.AddComponent<CoopViewModelCameraRig>();
            var camSetup = root.AddComponent<CoopViewModelCameraSetup>();
            camSetup.Configure(baseCam, 90f);

            var holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(camGo.transform, false);

            GameObject fpArms = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab, camGo.transform, false);
            var fpRig = fpArms.GetComponent<CoopFirstPersonViewModelRig>();

            GameObject tpBody = UnityEngine.Object.Instantiate(catalog.ThirdPersonSurvivorPrefab, root.transform, false);
            var tpRig = tpBody.GetComponent<CoopThirdPersonRigController>();

            GameObject tpWeapon = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(new WeaponId("wpn_m9_9mm")));
            tpRig.AttachWorldWeapon(tpWeapon.GetComponent<WeaponSocketAuthoring>());

            var vis = root.AddComponent<CoopCharacterVisibilityController>();
            vis.ConfigureReferences(fpRig, camSetup, camRig, holderGo, tpBody.transform, tpWeapon.transform);

            return (vis, fpRig, camSetup, holderGo, tpBody, tpWeapon);
        }
#endif
    }
}
