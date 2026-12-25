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
    public sealed class CoopProceduralViewModelPlayModeTests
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
        public IEnumerator MotionProfileAssets_M9AndTemplate_ExistAndResolveViaThemeCatalog()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            ViewModelMotionProfile m9 = catalog.GetViewModelMotionProfile(new WeaponId("wpn_m9_9mm"));
            ViewModelMotionProfile carbine = catalog.GetViewModelMotionProfile(new WeaponId("wpn_ar556_carbine"));

            Assert.That(m9, Is.Not.Null, "M9 Tact-9mm ViewModelMotionProfile must resolve via CoopPolygonThemeCatalog.");
            Assert.That(m9.name, Is.EqualTo("VMP_M9_Tact9mm"));
            Assert.That(carbine, Is.Not.Null, "Fallback firearm ViewModelMotionProfile must resolve via CoopPolygonThemeCatalog.");
            Assert.That(carbine, Is.Not.SameAs(m9));
#endif
            yield return null;
        }

        [UnityTest]
        public IEnumerator ProceduralAnimator_AllMotionStates_AllocateZeroBytesInSteadyState()
        {
#if UNITY_EDITOR
            (CoopProceduralViewModelAnimator anim, CoopFirstPersonViewModelRig armsRig, WeaponSocketAuthoring m9Sockets, ViewModelMotionProfile m9Profile, _, _) =
                CreateTestRig("wpn_m9_9mm");

            anim.SetProfile(m9Profile, m9Sockets);
            armsRig.AttachWeapon(m9Sockets);
            yield return null;

            // Warmup all state branches
            anim.SetLocomotionState(new Vector3(4.5f, 0f, 1.2f), Vector3.right, true, false, new Vector2(3f, -1.5f));
            anim.SetAdsState(false);
            anim.TriggerFireRecoil();
            anim.SetReloadStage(2, 0.5f);
            anim.TickProceduralMotion(1f / 60f);
            anim.SetReloadStage(0, 0f);
            anim.TriggerMeleeStrike();
            anim.TickProceduralMotion(1f / 60f);
            anim.ResetAllSprings();
            anim.TickProceduralMotion(1f / 60f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                bool ads = f >= 10 && f < 20;
                bool sprint = f >= 20 && f < 30;
                bool grounded = f != 30;
                int reloadStage = f >= 35 && f < 50 ? ((f - 35) / 3) % 5 : 0;

                anim.SetLocomotionState(new Vector3(3.8f, 0f, 1.4f), Vector3.right, grounded, sprint, new Vector2(2f, -1f));
                anim.SetAdsState(ads);
                if (f == 5 || f == 15) anim.TriggerFireRecoil();
                if (f == 52) anim.TriggerMeleeStrike();
                anim.SetReloadStage(reloadStage, (f % 5) * 0.24f);
                anim.TickProceduralMotion(1f / 60f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopProceduralViewModelAnimator steady-state LateUpdate / TickProceduralMotion must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ProceduralAnimator_AdsAlignment_CentersAdsPivotAndDampensBobAndSway()
        {
#if UNITY_EDITOR
            (CoopProceduralViewModelAnimator anim, CoopFirstPersonViewModelRig armsRig, WeaponSocketAuthoring m9Sockets, ViewModelMotionProfile m9Profile, CoopViewModelCameraRig camRig, _) =
                CreateTestRig("wpn_m9_9mm");

            anim.SetProfile(m9Profile, m9Sockets);
            armsRig.AttachWeapon(m9Sockets);
            yield return null;

            // Measure hip sway/bob variance
            anim.SetAdsState(false);
            float maxHipSwayX = 0f;
            for (int i = 0; i < 30; i++)
            {
                anim.SetLocomotionState(new Vector3(5.4f, 0f, 0f), Vector3.right, true, false, new Vector2(8f, -4f));
                anim.TickProceduralMotion(1f / 60f);
                maxHipSwayX = Mathf.Max(maxHipSwayX, Mathf.Abs(anim.CurrentSwayLocalPosition.x));
            }

            // Engage ADS and settle with zero look/walk input -> AdsPivot centered in ViewModelCamera
            anim.SetAdsState(true);
            anim.SetLocomotionState(Vector3.zero, Vector3.right, true, false, Vector2.zero);
            for (int i = 0; i < 60; i++)
                anim.TickProceduralMotion(1f / 60f);

            Assert.That(anim.AdsBlend01, Is.EqualTo(1f).Within(0.01f));
            Vector3 vmVp = camRig.ViewModelCamera.WorldToViewportPoint(m9Sockets.AdsPivot.position);
            Assert.That(vmVp.x, Is.EqualTo(0.5f).Within(0.005f), "ADS must align AdsPivot X to camera center.");
            Assert.That(vmVp.y, Is.EqualTo(0.5f).Within(0.005f), "ADS must align AdsPivot Y to camera center.");
            Assert.That(vmVp.z, Is.EqualTo(m9Profile.AdsEyeReliefDistance).Within(0.005f), "ADS must align eye relief depth.");

            // Measure ADS sway dampening
            float maxAdsSwayX = 0f;
            for (int i = 0; i < 30; i++)
            {
                anim.SetLocomotionState(new Vector3(5.4f, 0f, 0f), Vector3.right, true, false, new Vector2(8f, -4f));
                anim.TickProceduralMotion(1f / 60f);
                maxAdsSwayX = Mathf.Max(maxAdsSwayX, Mathf.Abs(anim.CurrentSwayLocalPosition.x));
            }

            Assert.That(maxAdsSwayX, Is.LessThan(maxHipSwayX * 0.4f),
                "ADS must dampen mouse sway & bob by profile AdsMotionMultiplier.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ProceduralAnimator_FiveStageReload_DrivesLeftHandIkOverrideToMagazinePivotAndClearsOnReady()
        {
#if UNITY_EDITOR
            (CoopProceduralViewModelAnimator anim, CoopFirstPersonViewModelRig armsRig, WeaponSocketAuthoring m9Sockets, ViewModelMotionProfile m9Profile, _, _) =
                CreateTestRig("wpn_m9_9mm");

            anim.SetProfile(m9Profile, m9Sockets);
            armsRig.AttachWeapon(m9Sockets);
            yield return null;

            // Stage 0: Ready
            anim.SetReloadStage(0, 0f);
            anim.TickProceduralMotion(1f / 60f);
            Assert.That(armsRig.HasLeftHandIkOverride, Is.False);
            Assert.That(Vector3.Distance(armsRig.LeftHandTarget.position, m9Sockets.LeftHandGrip.position), Is.LessThan(0.005f));

            // Stage 1: ReserveLocked
            anim.SetReloadStage(1, 0.8f);
            for (int i = 0; i < 20; i++)
                anim.TickProceduralMotion(1f / 60f);
            Assert.That(armsRig.HasLeftHandIkOverride, Is.True);
            Assert.That(anim.LeftHandOverrideWeight01, Is.GreaterThan(0.4f));

            // Stage 2: MagOut -> left hand locks to MagazinePivot + pull offset
            anim.SetReloadStage(2, 0.9f);
            for (int i = 0; i < 20; i++)
                anim.TickProceduralMotion(1f / 60f);
            Assert.That(anim.LeftHandOverrideWeight01, Is.EqualTo(1f).Within(0.001f));
            Assert.That(armsRig.LeftHandTarget.position.y, Is.LessThan(m9Sockets.MagazinePivot.position.y - 0.05f),
                "MagOut stage must pull left hand downward away from MagazinePivot.");

            // Stage 3: MagIn -> left hand returns up into MagazinePivot
            anim.SetReloadStage(3, 1.0f);
            for (int i = 0; i < 20; i++)
                anim.TickProceduralMotion(1f / 60f);
            Assert.That(Vector3.Distance(armsRig.LeftHandTarget.position, m9Sockets.MagazinePivot.position), Is.LessThan(0.02f),
                "MagIn completion must seat left hand at MagazinePivot.");

            // Stage 4: Chamber -> left hand racks slide then blends back toward LeftHandGrip
            anim.SetReloadStage(4, 0.35f);
            for (int i = 0; i < 10; i++)
                anim.TickProceduralMotion(1f / 60f);
            Assert.That(armsRig.HasLeftHandIkOverride, Is.True);

            // Stage 0: Ready -> override cleared cleanly back to LeftHandGrip
            anim.SetReloadStage(0, 0f);
            for (int i = 0; i < 30; i++)
                anim.TickProceduralMotion(1f / 60f);
            Assert.That(armsRig.HasLeftHandIkOverride, Is.False);
            Assert.That(anim.LeftHandOverrideWeight01, Is.EqualTo(0f));
            Assert.That(Vector3.Distance(armsRig.LeftHandTarget.position, m9Sockets.LeftHandGrip.position), Is.LessThan(0.005f));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ProceduralAnimator_RecoilMeleeAndReducedCameraShake_ScaleAmplitudesAndInterruptSprint()
        {
#if UNITY_EDITOR
            (CoopProceduralViewModelAnimator anim, CoopFirstPersonViewModelRig armsRig, WeaponSocketAuthoring m9Sockets, ViewModelMotionProfile m9Profile, _, _) =
                CreateTestRig("wpn_m9_9mm");

            anim.SetProfile(m9Profile, m9Sockets);
            armsRig.AttachWeapon(m9Sockets);
            yield return null;

            // Normal fire recoil kick
            anim.SetMotionScale(1f);
            anim.TriggerFireRecoil();
            float maxFullRecoilZ = 0f;
            for (int i = 0; i < 12; i++)
            {
                anim.TickProceduralMotion(1f / 60f);
                maxFullRecoilZ = Mathf.Max(maxFullRecoilZ, Mathf.Abs(anim.CurrentRecoilLocalPosition.z));
            }
            Assert.That(maxFullRecoilZ, Is.GreaterThan(0.004f));

            // Reduced Camera Shake scales recoil amplitude down cleanly
            anim.ResetAllSprings();
            anim.SetReducedCameraShake(true);
            anim.TriggerFireRecoil();
            float maxReducedRecoilZ = 0f;
            for (int i = 0; i < 12; i++)
            {
                anim.TickProceduralMotion(1f / 60f);
                maxReducedRecoilZ = Mathf.Max(maxReducedRecoilZ, Mathf.Abs(anim.CurrentRecoilLocalPosition.z));
            }
            Assert.That(maxReducedRecoilZ, Is.LessThan(maxFullRecoilZ * 0.35f),
                "Reduced Camera Shake accessibility toggle must scale recoil kick amplitude.");

            // Melee [V] interrupts sprint
            anim.SetReducedCameraShake(false);
            anim.SetLocomotionState(new Vector3(0f, 0f, 7.5f), Vector3.right, true, true, Vector2.zero);
            for (int i = 0; i < 30; i++)
                anim.TickProceduralMotion(1f / 60f);
            Assert.That(anim.SprintBlend01, Is.GreaterThan(0.75f));

            anim.TriggerMeleeStrike();
            Assert.That(anim.IsMeleeActive, Is.True);
            Assert.That(anim.SprintBlend01, Is.EqualTo(0f).Within(0.001f),
                "TriggerMeleeStrike must interrupt sprint immediately.");

            for (int i = 0; i < 30; i++)
                anim.TickProceduralMotion(1f / 60f);
            Assert.That(anim.IsMeleeActive, Is.False);
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ProceduralAnimator_ProfileSwapAndTeardown_ResetSpringsWithoutExceptions()
        {
#if UNITY_EDITOR
            (CoopProceduralViewModelAnimator anim, CoopFirstPersonViewModelRig armsRig, WeaponSocketAuthoring m9Sockets, ViewModelMotionProfile m9Profile, _, Transform holder) =
                CreateTestRig("wpn_m9_9mm");

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            GameObject arPrefab = catalog.GetWeaponViewModel(new WeaponId("wpn_ar556_carbine"));
            ViewModelMotionProfile arProfile = catalog.GetViewModelMotionProfile(new WeaponId("wpn_ar556_carbine"));

            anim.SetProfile(m9Profile, m9Sockets);
            armsRig.AttachWeapon(m9Sockets);
            anim.SetReloadStage(2, 0.7f);
            anim.TriggerFireRecoil();
            anim.TickProceduralMotion(1f / 60f);
            Assert.That(armsRig.HasLeftHandIkOverride, Is.True);

            // Swap to Slot 2 AR-556
            GameObject arGo = UnityEngine.Object.Instantiate(arPrefab, holder, false);
            _spawned.Add(arGo);
            var arSockets = arGo.GetComponent<WeaponSocketAuthoring>();
            armsRig.AttachWeapon(arSockets);
            anim.SetProfile(arProfile, arSockets);

            Assert.That(anim.ActiveProfile, Is.SameAs(arProfile));
            Assert.That(anim.ActiveReloadStage, Is.EqualTo(0));
            Assert.That(armsRig.HasLeftHandIkOverride, Is.False);
            Assert.That(anim.CurrentRecoilLocalPosition, Is.EqualTo(Vector3.zero));

            anim.SetReloadStage(3, 0.8f);
            anim.TickProceduralMotion(1f / 60f);
            Assert.That(armsRig.HasLeftHandIkOverride, Is.True);

            // Teardown via disable resets springs and clears IK override
            anim.gameObject.SetActive(false);
            Assert.That(armsRig.HasLeftHandIkOverride, Is.False);
            Assert.That(anim.ActiveReloadStage, Is.EqualTo(0));
#endif
            yield return null;
        }

#if UNITY_EDITOR
        private (
            CoopProceduralViewModelAnimator anim,
            CoopFirstPersonViewModelRig armsRig,
            WeaponSocketAuthoring sockets,
            ViewModelMotionProfile profile,
            CoopViewModelCameraRig camRig,
            Transform holder) CreateTestRig(string weaponId)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            var root = new GameObject("SChar02RigHost");
            _spawned.Add(root);

            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(root.transform, false);
            var baseCam = camGo.AddComponent<Camera>();
            var camRig = root.AddComponent<CoopViewModelCameraRig>();
            camRig.Configure(baseCam, 90f);

            var holderGo = new GameObject("WeaponHolder");
            holderGo.transform.SetParent(camGo.transform, false);

            GameObject armsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab, camGo.transform, false);
            var armsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            armsGo.transform.localPosition = armsRig.RigLocalPositionOffset;
            armsGo.transform.localRotation = Quaternion.Euler(armsRig.RigLocalEulerOffset);
            armsGo.transform.localScale = armsRig.RigLocalScale;

            var id = new WeaponId(weaponId);
            GameObject weaponGo = UnityEngine.Object.Instantiate(catalog.GetWeaponViewModel(id), holderGo.transform, false);
            weaponGo.transform.localPosition = Vector3.zero;
            weaponGo.transform.localRotation = Quaternion.identity;
            var sockets = weaponGo.GetComponent<WeaponSocketAuthoring>();
            ViewModelMotionProfile profile = catalog.GetViewModelMotionProfile(id);

            var anim = root.AddComponent<CoopProceduralViewModelAnimator>();
            anim.ConfigureBindings(holderGo.transform, camGo.transform, armsRig);

            return (anim, armsRig, sockets, profile, camRig, holderGo.transform);
        }
#endif
    }
}
