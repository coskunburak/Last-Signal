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
    /// S-CHAR-09 All-Weapons 1P & 3P Grip Calibration PlayMode Verification Suite:
    /// Cycles through ALL 4 canonical weapons (M9, M870, wpn_arc_disruptor, Crowbar) in both
    /// LocalFirstPerson and LocalThirdPersonDebug:
    /// - 0 Console exceptions & 0 legacy flesh-toned renderers
    /// - RightHand within &lt; 0.05m (1P) / &lt; 0.06m (3P) of Grip_R
    /// - Firearms: LeftHand within &lt; 0.06m (1P) / &lt; 0.08m (3P) of Grip_L AND hand Y strictly below Muzzle Y
    /// - Crowbar: single-handed grip (LeftHandIkWeight == 0)
    /// - Firearms in 3P at 0 deg pitch: horizontal barrel and parallel FlashlightSocket
    /// - Steady-state Update() + LateUpdate() allocates 0 B/frame GC.
    /// </summary>
    public sealed class CoopAllWeaponsGripPlayModeTests
    {
        private static readonly string[] AllCanonicalWeapons =
        {
            "wpn_m9_9mm",
            "wpn_m870_pump",
            "wpn_arc_disruptor",
            "wpn_crowbar_melee"
        };

        private readonly List<GameObject> _spawned = new List<GameObject>();
        private readonly List<UnityEngine.Object> _createdAssets = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();

            for (int i = 0; i < _createdAssets.Count; i++)
            {
                if (_createdAssets[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdAssets[i]);
            }
            _createdAssets.Clear();
        }

        [UnityTest]
        public IEnumerator AllFourWeapons_FirstPerson_ZeroClippingClearance_HandLock_AndZeroLegacyFlesh()
        {
            CoopWeaponGripCatalog gripCatalog = LoadOrCreateGripCatalog();

            GameObject camRoot = new GameObject("ViewModelCamera");
            _spawned.Add(camRoot);

            GameObject motionPivot = new GameObject("FP_UnifiedMotionPivot");
            motionPivot.transform.SetParent(camRoot.transform, false);

            GameObject weaponMount = new GameObject("FP_WeaponMount");
            weaponMount.transform.SetParent(motionPivot.transform, false);

            CoopFirstPersonAnimationRigDriver driver = SpawnFirstPersonArmDriver(motionPivot.transform);
            driver.SetGripCatalog(gripCatalog);

            Assert.That(CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(driver.gameObject), Is.False,
                "Legacy flesh-toned arms detected in 1P rig.");

            ViewModelMotionProfile motionProfile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _createdAssets.Add(motionProfile);

            CoopProceduralViewModelAnimator animator = camRoot.AddComponent<CoopProceduralViewModelAnimator>();
            animator.ConfigureBindings(weaponMount.transform, camRoot.transform, null, null, motionPivot.transform);
            animator.SetProfile(motionProfile, null);

            yield return null;
            int initialBuildCount = driver.BuildCount;

            for (int w = 0; w < AllCanonicalWeapons.Length; w++)
            {
                string weaponId = AllCanonicalWeapons[w];
                WeaponGripProfileData calProfile = gripCatalog.ResolveProfile(weaponId);

                GameObject weaponGo = SpawnWeaponObject(weaponId, weaponMount.transform);
                CoopWeaponSocketProfile sockets = CoopWeaponSocketProfile.EnsureOnWeapon(
                    weaponGo,
                    weaponId,
                    recalibrateGripL: true,
                    gripCatalog: gripCatalog,
                    isThirdPerson: false);

                animator.SetProfile(motionProfile, weaponGo.GetComponent<WeaponSocketAuthoring>());
                animator.SetGripCalibrationOverride(in calProfile);
                animator.SetAdsState(false);

                driver.SetWeaponState(weaponId, sockets, weaponGo.transform);
                driver.SetCombatState(0f, FirstPersonReloadStage.Ready, false, false);

                yield return null;
                yield return null;

                Assert.That(driver.BuildCount, Is.EqualTo(initialBuildCount),
                    $"RigBuilder.Build() must not run per-frame on {weaponId}");

                for (int frame = 0; frame < 6; frame++)
                {
                    animator.SetLocomotionState(
                        new Vector3(0.8f, 0f, 3.2f),
                        Vector3.right,
                        isGrounded: true,
                        isSprinting: false,
                        lookDelta: Vector2.zero);
                    animator.TickProceduralMotion(1f / 60f);
                    yield return null;
                }

                float rightDist = Vector3.Distance(driver.RightHandBone.position, sockets.GripR.position);
                Assert.That(rightDist, Is.LessThan(0.05f),
                    $"1P RightHandBone too far from Grip_R on {weaponId}: {rightDist:F3}m");

                if (calProfile.UsesLeftHandSupport)
                {
                    float leftDist = Vector3.Distance(driver.LeftHandBone.position, sockets.GripL.position);
                    Assert.That(leftDist, Is.LessThan(0.06f),
                        $"1P LeftHandBone too far from Grip_L on {weaponId}: {leftDist:F3}m");
                    Assert.That(driver.LeftHandIkConstraint.weight, Is.GreaterThan(0.90f),
                        $"1P LeftHand_IK should be active on firearm {weaponId}");

                    Assert.That(driver.RightHandBone.position.y, Is.LessThan(sockets.Muzzle.position.y),
                        $"1P RightHandBone rose above Muzzle Y plane on {weaponId}");
                    Assert.That(driver.LeftHandBone.position.y, Is.LessThan(sockets.Muzzle.position.y),
                        $"1P LeftHandBone rose above Muzzle Y plane on {weaponId}");

                    // Verify ADS alignment centers sights to X == 0
                    animator.SetAdsState(true);
                    driver.SetCombatState(1f, FirstPersonReloadStage.Ready, false, false);
                    for (int f = 0; f < 30; f++)
                    {
                        animator.SetLocomotionState(Vector3.zero, Vector3.right, true, false, Vector2.zero);
                        animator.TickProceduralMotion(1f / 60f);
                        yield return null;
                    }
                    Assert.That(Mathf.Abs(weaponMount.transform.localPosition.x), Is.LessThan(0.015f),
                        $"1P ADS mount did not center X=0 on {weaponId}");
                    animator.SetAdsState(false);

                    // Verify Active Reload MagOut/MagIn detaches LeftHand_IK -> 0 and Chambered re-locks -> 1
                    driver.SetCombatState(0f, FirstPersonReloadStage.MagOut, true, false);
                    for (int f = 0; f < 25; f++)
                        yield return null;
                    Assert.That(driver.LeftHandIkConstraint.weight, Is.LessThan(0.10f),
                        $"1P LeftHand_IK did not detach during MagOut on {weaponId}");

                    driver.SetCombatState(0f, FirstPersonReloadStage.Chambered, true, false);
                    for (int f = 0; f < 25; f++)
                        yield return null;
                    Assert.That(driver.LeftHandIkConstraint.weight, Is.GreaterThan(0.90f),
                        $"1P LeftHand_IK did not re-lock on Chambered for {weaponId}");
                }
                else
                {
                    Assert.That(driver.LeftHandIkConstraint.weight, Is.LessThan(0.001f),
                        $"1P Crowbar must keep LeftHand_IK weight at 0 (got {driver.LeftHandIkConstraint.weight:F3})");
                }

                // Steady-state 0 B/frame GC check
                yield return null;
                long beforeGc = GC.GetAllocatedBytesForCurrentThread();
                for (int g = 0; g < 10; g++)
                    yield return null;
                long afterGc = GC.GetAllocatedBytesForCurrentThread();
                Assert.That(afterGc - beforeGc, Is.EqualTo(0L),
                    $"1P steady-state Update allocated bytes on {weaponId}");

                UnityEngine.Object.DestroyImmediate(weaponGo);
            }

            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator AllFourWeapons_ThirdPersonDebug_ZeroClippingClearance_LevelBarrel_AndZeroGc()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            CoopPolygonThemeCatalog themeCatalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(themeCatalog, Is.Not.Null);
            CoopWeaponGripCatalog gripCatalog = LoadOrCreateGripCatalog();

            var root = new GameObject("AllWeapons3PHarness");
            _spawned.Add(root);

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(root.transform, false);
            Camera baseCam = camGo.AddComponent<Camera>();

            var fpRoot = new GameObject("WeaponHolder");
            fpRoot.transform.SetParent(camGo.transform, false);
            var fpMuzzle = new GameObject("FpMuzzle").transform;
            fpMuzzle.SetParent(fpRoot.transform, false);

            var spotGo = new GameObject("FlashlightSpot");
            spotGo.transform.SetParent(root.transform, false);
            Light spotLight = spotGo.AddComponent<Light>();
            spotLight.type = LightType.Spot;

            var camCfg = root.AddComponent<CoopCameraStackConfigurator>();
            camCfg.Configure(baseCam, null, camGo.transform, 90f, isLocalOwner: true);

            var bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            Assert.That(bodyCtrl.InitializeBody(themeCatalog, fpRoot.transform, null, null, null, baseCam), Is.True);
            bodyCtrl.SetExternalDualRigVisibilityManaged(true);

            var router = root.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(null, spotLight, fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);

            var vis = root.AddComponent<CoopDualRigVisibilityController>();
            vis.Configure(
                fpRoot.transform,
                bodyCtrl.ThirdPersonBodyRoot,
                camCfg,
                router,
                bodyCtrl.SpawnedBodyInstance.transform);

            vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);
            bool toggledTo3P = vis.ToggleThirdPersonDebug();
            Assert.That(toggledTo3P, Is.True);
            yield return null;

            CoopTacticalAnimationRigDriver rig = bodyCtrl.TacticalRigDriver;
            Assert.That(rig, Is.Not.Null);
            rig.SetGripCatalog(gripCatalog);

            for (int w = 0; w < AllCanonicalWeapons.Length; w++)
            {
                string weaponIdStr = AllCanonicalWeapons[w];
                WeaponId weaponId = new WeaponId(weaponIdStr);
                WeaponGripProfileData calProfile = gripCatalog.ResolveProfile(weaponIdStr);

                GameObject tpWeapon = bodyCtrl.EquipWorldWeapon(weaponId);
                Assert.That(tpWeapon, Is.Not.Null);
                router.UpdateWeaponSockets(fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);
                vis.NotifyHierarchyChanged();

                for (int f = 0; f < 10; f++)
                {
                    bodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.None, 1f / 60f);
                    yield return null;
                }

                CoopWeaponSocketProfile profile = rig.ActiveWeaponProfile;
                Assert.That(profile, Is.Not.Null);
                Assert.That(profile.HasAllCanonicalSockets, Is.True);

                float rightDist = Vector3.Distance(rig.RightHandBone.position, profile.Grip_R.position);
                Assert.That(rightDist, Is.LessThan(0.06f),
                    $"3P RightHandBone detached from Grip_R on {weaponIdStr}: {rightDist:F3}m");

                if (calProfile.UsesLeftHandSupport)
                {
                    float leftDist = Vector3.Distance(rig.LeftHandBone.position, profile.Grip_L.position);
                    Assert.That(leftDist, Is.LessThan(0.08f),
                        $"3P LeftHandBone detached from Grip_L on {weaponIdStr}: {leftDist:F3}m");
                    Assert.That(rig.CurrentLeftHandIkWeight, Is.GreaterThan(0.90f),
                        $"3P LeftHand_IK weight should be active on firearm {weaponIdStr}");

                    Assert.That(rig.RightHandBone.position.y, Is.LessThan(profile.Muzzle.position.y),
                        $"3P RightHandBone rose above Muzzle Y plane on {weaponIdStr}");
                    Assert.That(rig.LeftHandBone.position.y, Is.LessThan(profile.Muzzle.position.y),
                        $"3P LeftHandBone rose above Muzzle Y plane on {weaponIdStr}");

                    Assert.That(Mathf.Abs(profile.Muzzle.forward.y), Is.LessThan(0.03f),
                        $"3P Muzzle not horizontal at 0 deg pitch on {weaponIdStr}: {profile.Muzzle.forward}");
                    Assert.That(Vector3.Dot(profile.FlashlightSocket.forward, profile.Muzzle.forward), Is.GreaterThan(0.99f),
                        $"3P FlashlightSocket not parallel to Muzzle on {weaponIdStr}");
                }
                else
                {
                    Assert.That(rig.CurrentLeftHandIkWeight, Is.LessThan(0.001f),
                        $"3P Crowbar must keep LeftHand_IK weight at 0 (got {rig.CurrentLeftHandIkWeight:F3})");
                }

                Assert.That(router.ActiveSpotLightCount, Is.LessThanOrEqualTo(1));
                Assert.That(CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(bodyCtrl.SpawnedBodyInstance), Is.False);
            }

            int buildsBefore = rig.RigBuildCount;
            yield return null;
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 30; f++)
            {
                bodyCtrl.StepLocalPosture(new Vector3(0.5f, 0f, 3.0f), 7.5f, -10f, ThirdPersonStanceFlags.AimingAds, 1f / 60f);
                rig.TickRigImmediate(1f / 60f);
                router.TickRouterImmediate();
                yield return null;
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(rig.RigBuildCount, Is.EqualTo(buildsBefore));
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "3P steady-state Update + LateUpdate must allocate 0 B/frame.");
            LogAssert.NoUnexpectedReceived();
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator WeaponSwap_PreservesFpViewModelLayer30_AndActiveWeaponVisibility_AcrossAllWeapons()
        {
            CoopDualRigLayers.RefreshCache();
            CoopWeaponGripCatalog gripCatalog = LoadOrCreateGripCatalog();

            GameObject root = new GameObject("WeaponSwapLayerParityHarness");
            _spawned.Add(root);

            GameObject camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(root.transform, false);
            Camera baseCam = camGo.AddComponent<Camera>();

            CoopCameraStackConfigurator camCfg = root.AddComponent<CoopCameraStackConfigurator>();
            camCfg.Configure(baseCam, null, camGo.transform, 90f, isLocalOwner: true);

            GameObject motionPivot = new GameObject("FP_UnifiedMotionPivot");
            motionPivot.transform.SetParent(camGo.transform, false);

            GameObject weaponMount = new GameObject("FP_WeaponMount");
            weaponMount.transform.SetParent(motionPivot.transform, false);

            CoopFirstPersonAnimationRigDriver driver = SpawnFirstPersonArmDriver(motionPivot.transform);
            driver.SetGripCatalog(gripCatalog);

            GameObject tpRoot = new GameObject("ThirdPersonBodyRoot");
            tpRoot.transform.SetParent(root.transform, false);

            CoopDualRigVisibilityController vis = root.AddComponent<CoopDualRigVisibilityController>();
            vis.Configure(
                motionPivot.transform,
                tpRoot.transform,
                camCfg,
                null,
                tpRoot.transform,
                driver.transform,
                weaponMount.transform);
            vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: false);

            ViewModelMotionProfile motionProfile = ScriptableObject.CreateInstance<ViewModelMotionProfile>();
            _createdAssets.Add(motionProfile);

            CoopProceduralViewModelAnimator animator = root.AddComponent<CoopProceduralViewModelAnimator>();
            animator.ConfigureBindings(weaponMount.transform, camGo.transform, null, null, motionPivot.transform);

            string[] swapSequence =
            {
                "wpn_m9_9mm",
                "wpn_m870_pump",
                "wpn_arc_disruptor",
                "wpn_crowbar_melee",
                "wpn_m9_9mm"
            };

            GameObject activeWeapon = null;
            int expectedFpLayer = CoopDualRigLayers.FpViewModelLayer >= 8
                ? CoopDualRigLayers.FpViewModelLayer
                : CoopWeaponViewModelRig.ViewModelLayer;

            for (int i = 0; i < swapSequence.Length; i++)
            {
                string weaponId = swapSequence[i];
                if (activeWeapon != null)
                {
                    activeWeapon.SetActive(false);
                    activeWeapon.transform.SetParent(null, false);
                    UnityEngine.Object.Destroy(activeWeapon);
                }

                activeWeapon = SpawnWeaponObject(weaponId, weaponMount.transform);
                EnsureWeaponHasRenderer(activeWeapon);
                CoopWeaponViewModelRig.ApplyViewModelLayerRecursive(activeWeapon);

                CoopWeaponSocketProfile sockets = CoopWeaponSocketProfile.EnsureOnWeapon(
                    activeWeapon, weaponId, recalibrateGripL: true, gripCatalog: gripCatalog, isThirdPerson: false);
                WeaponGripProfileData calProfile = gripCatalog.ResolveProfile(weaponId);

                driver.SetWeaponState(weaponId, sockets, activeWeapon.transform);
                driver.SetCombatState(0f, FirstPersonReloadStage.Ready, false, false);

                animator.ConfigureBindings(weaponMount.transform, camGo.transform, null, null, motionPivot.transform);
                animator.SetProfile(motionProfile, activeWeapon.GetComponent<WeaponSocketAuthoring>());
                animator.SetGripCalibrationOverride(in calProfile);

                vis.NotifyHierarchyChanged();
                vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: false);

                yield return null;

                Assert.That(motionPivot.activeInHierarchy, Is.True, $"FP_UnifiedMotionPivot inactive after swap to {weaponId}");
                Assert.That(weaponMount.activeInHierarchy, Is.True, $"FP_WeaponMount inactive after swap to {weaponId}");
                Assert.That(activeWeapon.activeInHierarchy, Is.True, $"Active weapon inactive after swap to {weaponId}");
                Assert.That(driver.gameObject.activeInHierarchy, Is.True, $"FP_SyntyArmsRoot inactive after swap to {weaponId}");
                Assert.That(driver.IsVisible, Is.True, $"FP driver IsVisible false after swap to {weaponId}");
                Assert.That(camCfg.ViewModelCamera.enabled, Is.True, $"ViewModelCamera disabled after swap to {weaponId}");
                Assert.That(camCfg.ViewModelCamera.cullingMask, Is.EqualTo(1 << expectedFpLayer));

                AssertLayerAndRenderersEnabled(motionPivot.transform, expectedFpLayer, weaponId);
                AssertLayerAndRenderersEnabled(weaponMount.transform, expectedFpLayer, weaponId);
                AssertLayerAndRenderersEnabled(activeWeapon.transform, expectedFpLayer, weaponId);
                AssertLayerAndRenderersEnabled(driver.transform, expectedFpLayer, weaponId);
            }

            LogAssert.NoUnexpectedReceived();
        }

        [UnityTest]
        public IEnumerator ToggleThirdPersonDebug_1P_3P_1P_AndSwapWhileIn3P_RestoresWeaponAndArmsCleanly()
        {
            CoopDualRigLayers.RefreshCache();
            CoopWeaponGripCatalog gripCatalog = LoadOrCreateGripCatalog();

            GameObject root = new GameObject("Toggle5KeyRestorationHarness");
            _spawned.Add(root);

            GameObject camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(root.transform, false);
            Camera baseCam = camGo.AddComponent<Camera>();

            CoopCameraStackConfigurator camCfg = root.AddComponent<CoopCameraStackConfigurator>();
            camCfg.Configure(baseCam, null, camGo.transform, 90f, isLocalOwner: true);

            GameObject motionPivot = new GameObject("FP_UnifiedMotionPivot");
            motionPivot.transform.SetParent(camGo.transform, false);

            GameObject weaponMount = new GameObject("FP_WeaponMount");
            weaponMount.transform.SetParent(motionPivot.transform, false);

            CoopFirstPersonAnimationRigDriver driver = SpawnFirstPersonArmDriver(motionPivot.transform);
            driver.SetGripCatalog(gripCatalog);

            GameObject weapon1 = SpawnWeaponObject("wpn_m9_9mm", weaponMount.transform);
            EnsureWeaponHasRenderer(weapon1);
            CoopWeaponSocketProfile sockets1 = CoopWeaponSocketProfile.EnsureOnWeapon(
                weapon1, "wpn_m9_9mm", recalibrateGripL: true, gripCatalog: gripCatalog, isThirdPerson: false);
            driver.SetWeaponState("wpn_m9_9mm", sockets1, weapon1.transform);

            GameObject tpRoot = new GameObject("ThirdPersonBodyRoot");
            tpRoot.transform.SetParent(root.transform, false);

            CoopDualRigVisibilityController vis = root.AddComponent<CoopDualRigVisibilityController>();
            vis.Configure(
                motionPivot.transform,
                tpRoot.transform,
                camCfg,
                null,
                tpRoot.transform,
                driver.transform,
                weaponMount.transform);

            vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: false);
            yield return null;

            Assert.That(weaponMount.activeInHierarchy, Is.True);
            Assert.That(driver.IsVisible, Is.True);

            // Press 5 -> switch to 3P debug and simulate explicit deactivation of weaponMount
            Assert.That(vis.ToggleThirdPersonDebug(), Is.True);
            weaponMount.SetActive(false);
            yield return null;

            Assert.That(motionPivot.activeInHierarchy, Is.False);
            Assert.That(weaponMount.activeInHierarchy, Is.False);
            Assert.That(driver.gameObject.activeInHierarchy, Is.False);
            Assert.That(driver.IsVisible, Is.False);
            Assert.That(camCfg.ViewModelCamera.enabled, Is.False);

            // Swap weapon while still in 3P debug mode
            weapon1.SetActive(false);
            weapon1.transform.SetParent(null, false);
            UnityEngine.Object.Destroy(weapon1);

            GameObject weapon2 = SpawnWeaponObject("wpn_m870_pump", weaponMount.transform);
            EnsureWeaponHasRenderer(weapon2);
            CoopWeaponSocketProfile sockets2 = CoopWeaponSocketProfile.EnsureOnWeapon(
                weapon2, "wpn_m870_pump", recalibrateGripL: true, gripCatalog: gripCatalog, isThirdPerson: false);
            driver.SetWeaponState("wpn_m870_pump", sockets2, weapon2.transform);
            driver.SetVisible(vis.CurrentPlan.FpRigActive);
            vis.NotifyHierarchyChanged();
            yield return null;

            Assert.That(weaponMount.activeInHierarchy, Is.False);
            Assert.That(camCfg.ViewModelCamera.enabled, Is.False);

            // Press 5 -> return to 1P
            Assert.That(vis.ToggleThirdPersonDebug(), Is.False);
            yield return null;

            int expectedFpLayer = CoopDualRigLayers.FpViewModelLayer >= 8
                ? CoopDualRigLayers.FpViewModelLayer
                : CoopWeaponViewModelRig.ViewModelLayer;

            Assert.That(motionPivot.activeInHierarchy, Is.True, "FP_UnifiedMotionPivot must reactivate on 5-key return to 1P");
            Assert.That(weaponMount.activeInHierarchy, Is.True, "FP_WeaponMount must reactivate on 5-key return to 1P");
            Assert.That(weapon2.activeInHierarchy, Is.True, "Equipped weapon must reactivate on 5-key return to 1P");
            Assert.That(driver.gameObject.activeInHierarchy, Is.True, "FP_SyntyArmsRoot must reactivate on 5-key return to 1P");
            Assert.That(driver.IsVisible, Is.True, "1P arm driver IsVisible must be restored to true");
            Assert.That(camCfg.ViewModelCamera.enabled, Is.True, "ViewModelCamera must re-enable on 5-key return to 1P");
            AssertLayerAndRenderersEnabled(weapon2.transform, expectedFpLayer, "wpn_m870_pump");

            float rightDist = Vector3.Distance(driver.RightHandBone.position, sockets2.GripR.position);
            Assert.That(rightDist, Is.LessThan(0.05f),
                $"1P RightHandBone must immediately snap back to Grip_R on 3P->1P return (dist={rightDist:F3}m)");

            // Steady-state 0 B/frame GC check after returning to 1P
            long beforeGc = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 10; f++)
                yield return null;
            long afterGc = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterGc - beforeGc, Is.EqualTo(0L), "Steady-state after 5-key 1P->3P->1P must allocate 0 B/frame");

            LogAssert.NoUnexpectedReceived();
        }

        private static void EnsureWeaponHasRenderer(GameObject weaponGo)
        {
            if (weaponGo.GetComponentInChildren<Renderer>(true) != null)
                return;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "FallbackBody";
            Collider col = body.GetComponent<Collider>();
            if (col != null)
                UnityEngine.Object.DestroyImmediate(col);
            body.transform.SetParent(weaponGo.transform, false);
        }

        private static void AssertLayerAndRenderersEnabled(Transform root, int expectedLayer, string weaponId)
        {
            Transform[] nodes = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < nodes.Length; i++)
            {
                Assert.That(nodes[i].gameObject.layer, Is.EqualTo(expectedLayer),
                    $"Node '{nodes[i].name}' had layer {nodes[i].gameObject.layer} instead of {expectedLayer} for {weaponId}");
            }

            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Assert.That(renderers[i].enabled, Is.True,
                    $"Renderer '{renderers[i].name}' disabled for {weaponId}");
            }
        }

        private CoopWeaponGripCatalog LoadOrCreateGripCatalog()
        {
#if UNITY_EDITOR
            CoopWeaponGripCatalog loaded = AssetDatabase.LoadAssetAtPath<CoopWeaponGripCatalog>(
                "Assets/LastSignal/Config/CoopWeaponGripCatalog.asset");
            if (loaded != null)
                return loaded;
#endif
            CoopWeaponGripCatalog created = ScriptableObject.CreateInstance<CoopWeaponGripCatalog>();
            created.PopulateCanonicalDefaults();
            _createdAssets.Add(created);
            return created;
        }

        private GameObject SpawnWeaponObject(string weaponId, Transform parent)
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog themeCatalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            GameObject prefab = themeCatalog != null ? themeCatalog.GetWeaponViewModel(new WeaponId(weaponId)) : null;
            if (prefab != null)
            {
                GameObject instance = UnityEngine.Object.Instantiate(prefab, parent, false);
                instance.name = "VM_" + weaponId;
                return instance;
            }
#endif
            GameObject fallback = new GameObject("VM_" + weaponId);
            fallback.transform.SetParent(parent, false);
            return fallback;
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
