using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    /// <summary>
    /// S-CHAR-07 PlayMode Verification Suite:
    /// - Crash recovery for FpVolumetricCone missing MeshFilter + shared procedural cone mesh
    /// - Weapon cycling (M9 -> M870 -> wpn_arc_disruptor) with 0 Console exceptions
    /// - LocalFirstPerson URP Base+Overlay stack & TP_LocalBody ShadowsOnly
    /// - LocalThirdPersonDebug & RemoteThirdPerson: FpRoot inactive, 3D weapon active with 4-socket profile,
    ///   LeftHand_IK bound to ActiveTpWeapon.Grip_L, flashlight cone < 0.05m from FlashlightSocket, <= 1 SpotLight
    /// - Steady-state 0 B/frame GC and zero RigBuilder.Build() calls per frame.
    /// </summary>
    public sealed class CoopTacticalRigPlayModeTests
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
        public IEnumerator SpawnAndWeaponCycle_FixesFpVolumetricConeMissingMeshFilter_WithZeroExceptions()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            RigHarness h = CreateRigHarness("CrashRecoveryHarness", preCreateBrokenCone: true);
            yield return null;

            WeaponId[] weapons =
            {
                new WeaponId("wpn_m9_9mm"),
                new WeaponId("wpn_m870_pump"),
                new WeaponId("wpn_arc_disruptor")
            };

            for (int i = 0; i < weapons.Length; i++)
            {
                GameObject tpWpn = h.BodyCtrl.EquipWorldWeapon(weapons[i]);
                Assert.That(tpWpn, Is.Not.Null);
                Assert.That(tpWpn.activeInHierarchy, Is.True);

                CoopWeaponSocketProfile profile = tpWpn.GetComponent<CoopWeaponSocketProfile>();
                Assert.That(profile, Is.Not.Null);
                Assert.That(profile.HasAllCanonicalSockets, Is.True);
                Assert.That(profile.Grip_R, Is.Not.Null);
                Assert.That(profile.Grip_L, Is.Not.Null);
                Assert.That(profile.Muzzle, Is.Not.Null);
                Assert.That(profile.FlashlightSocket, Is.Not.Null);

                h.Router.UpdateWeaponSockets(h.FpMuzzle, h.BodyCtrl.ActiveWorldWeaponFlashlightSocket);
                h.Vis.NotifyHierarchyChanged();
            }

            Assert.That(h.Router.FpVolumetricCone, Is.Not.Null);
            Assert.That(h.Router.FpVolumetricCone.TryGetComponent<MeshFilter>(out var mf), Is.True);
            Assert.That(mf.sharedMesh, Is.Not.Null);
            Assert.That(mf.sharedMesh, Is.SameAs(CoopDualRigFlashlightRouter.SharedProceduralConeMesh));
            LogAssert.NoUnexpectedReceived();
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator LocalFirstPerson_EnforcesViewModelCameraStack_FpLayer_AndTpShadowsOnly()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            RigHarness h = CreateRigHarness("LocalFpHarness", preCreateBrokenCone: false);
            yield return null;

            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);

            Assert.That(h.CamCfg.IsStackConfigured, Is.True);
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.True);
            Assert.That(h.CamCfg.ViewModelCamera.nearClipPlane, Is.EqualTo(CoopCameraStackConfigurator.DefaultViewModelNearClip).Within(0.001f));
            Assert.That(h.CamCfg.BaseCamera.cullingMask & CoopDualRigLayers.FpViewModelMask, Is.EqualTo(0));
            Assert.That(h.CamCfg.BaseCamera.cullingMask & CoopDualRigLayers.TpLocalBodyMask, Is.EqualTo(0));
            Assert.That(h.CamCfg.ViewModelCamera.cullingMask, Is.EqualTo(CoopDualRigLayers.FpViewModelMask));

            UniversalAdditionalCameraData baseData = h.CamCfg.BaseCamera.GetUniversalAdditionalCameraData();
            Assert.That(baseData, Is.Not.Null);
            Assert.That(baseData.cameraStack, Has.Count.EqualTo(1));
            Assert.That(baseData.cameraStack[0], Is.SameAs(h.CamCfg.ViewModelCamera));

            Assert.That(h.FpRoot.activeSelf, Is.True);
            Assert.That(h.FpRoot.layer, Is.EqualTo(CoopDualRigLayers.FpViewModelLayer));
            Assert.That(h.BodyCtrl.ThirdPersonBodyRoot.gameObject.layer, Is.EqualTo(CoopDualRigLayers.TpLocalBodyLayer));
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.ShadowsOnly);
            Assert.That(h.Router.ActiveSpotLightCount, Is.LessThanOrEqualTo(1));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator LocalFirstPerson_Reveals3PBodyForSceneViewCamera_AndRestoresShadowsOnlyForGameCamera()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            RigHarness h = CreateRigHarness("SceneViewRevealHarness", preCreateBrokenCone: false);
            yield return null;

            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.ShadowsOnly);

            var sceneCamGo = new GameObject("MockSceneViewCamera");
            _spawned.Add(sceneCamGo);
            Camera sceneCam = sceneCamGo.AddComponent<Camera>();
            sceneCam.cameraType = CameraType.SceneView;

            h.Vis.PrepareVisibilityForCamera(sceneCam);
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.On);

            h.Vis.RestoreVisibilityAfterCamera();
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.ShadowsOnly);
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator LocalThirdPersonDebug_And_RemoteThirdPerson_HidesFpArms_BindsLeftHandIk_AndSnapsFlashlightCone()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            RigHarness h = CreateRigHarness("ThirdPersonRigHarness", preCreateBrokenCone: false);
            yield return null;

            h.BodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m870_pump"));
            h.Router.UpdateWeaponSockets(h.FpMuzzle, h.BodyCtrl.ActiveWorldWeaponFlashlightSocket);
            h.Vis.NotifyHierarchyChanged();

            CoopTacticalAnimationRigDriver rig = h.BodyCtrl.TacticalRigDriver;
            Assert.That(rig, Is.Not.Null);
            Assert.That(rig.ActiveWeaponProfile, Is.Not.Null);

            // 1. LocalThirdPersonDebug (F5 QA)
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            h.BodyCtrl.StepLocalPosture(new Vector3(0f, 0f, 2f), 7.5f, -15f, ThirdPersonStanceFlags.AimingAds, 1f / 60f);
            rig.TickRigImmediate(1f / 60f);

            Assert.That(h.FpRoot.activeInHierarchy, Is.False);
            Assert.That(h.FpArmsGo.activeInHierarchy, Is.False);
            Assert.That(h.BodyCtrl.ActiveWorldWeaponInstance.activeInHierarchy, Is.True);
            Assert.That(rig.LeftHandIk.data.target, Is.SameAs(rig.LeftHandIkTarget));
            Assert.That(rig.RightHandIk.data.target, Is.SameAs(rig.RightHandIkTarget));
            Assert.That(Vector3.Distance(rig.RightHandIkTarget.position, rig.ActiveWeaponProfile.Grip_R.position), Is.LessThan(0.005f));
            Assert.That(Vector3.Distance(rig.LeftHandIkTarget.position, rig.ActiveWeaponProfile.Grip_L.position), Is.LessThan(0.005f));
            Assert.That(h.Router.ActiveSpotLightCount, Is.LessThanOrEqualTo(1));
            Assert.That(h.Router.TpVolumetricCone, Is.Not.Null);
            Assert.That(
                Vector3.Distance(h.Router.TpVolumetricCone.transform.position, rig.ActiveWeaponProfile.FlashlightSocket.position),
                Is.LessThan(0.05f));

            // 2. Reloading ramps LeftHand_IK weight cleanly to 0
            for (int f = 0; f < 10; f++)
            {
                h.BodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.Reloading, 0.02f);
                rig.TickRigImmediate(0.02f);
            }
            Assert.That(rig.CurrentLeftHandIkWeight, Is.LessThan(0.05f));

            // 3. RemoteThirdPerson (!IsOwner)
            h.Vis.ApplyState(isLocalOwner: false, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);
            Assert.That(h.FpRoot.activeInHierarchy, Is.False);
            Assert.That(h.FpArmsGo.activeInHierarchy, Is.False);
            Assert.That(h.BodyCtrl.ActiveWorldWeaponInstance.activeInHierarchy, Is.True);
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.On);
            Assert.That(h.Router.ActiveSpotLightCount, Is.LessThanOrEqualTo(1));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator LevelAimAndPhysicalHandGrip_AcrossWeaponCycle_MeetsStrictGeometryThresholds()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            RigHarness h = CreateRigHarness("PhysicalHandGripHarness", preCreateBrokenCone: false);
            yield return null;

            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            CoopTacticalAnimationRigDriver rig = h.BodyCtrl.TacticalRigDriver;
            Assert.That(rig, Is.Not.Null);
            Assert.That(rig.RightHandBone, Is.Not.Null);
            Assert.That(rig.LeftHandBone, Is.Not.Null);

            WeaponId[] weapons =
            {
                new WeaponId("wpn_m9_9mm"),
                new WeaponId("wpn_m870_pump"),
                new WeaponId("wpn_arc_disruptor")
            };

            for (int w = 0; w < weapons.Length; w++)
            {
                GameObject tpWpn = h.BodyCtrl.EquipWorldWeapon(weapons[w]);
                Assert.That(tpWpn, Is.Not.Null);
                h.Router.UpdateWeaponSockets(h.FpMuzzle, h.BodyCtrl.ActiveWorldWeaponFlashlightSocket);
                h.Vis.NotifyHierarchyChanged();

                for (int frame = 0; frame < 10; frame++)
                {
                    h.BodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.None, 1f / 60f);
                    yield return null;
                }

                CoopWeaponSocketProfile profile = rig.ActiveWeaponProfile;
                Assert.That(profile, Is.Not.Null);
                Assert.That(profile.HasAllCanonicalSockets, Is.True);

                // 1. Level Barrel & Flashlight Check (0 deg gameplay pitch -> horizontal forward)
                Assert.That(Mathf.Abs(profile.Muzzle.forward.y), Is.LessThan(0.03f),
                    $"Expected dead horizontal muzzle for {weapons[w].Value}, got forward={profile.Muzzle.forward}");
                Assert.That(Vector3.Dot(profile.Muzzle.forward, h.Root.transform.forward), Is.GreaterThan(0.98f),
                    $"Expected muzzle aligned with player forward for {weapons[w].Value}");
                Assert.That(Vector3.Dot(profile.FlashlightSocket.forward, profile.Muzzle.forward), Is.GreaterThan(0.99f),
                    $"Expected FlashlightSocket parallel to Muzzle for {weapons[w].Value}");

                // 2. Both Synty Hands Physically On Weapon Check & Unbroken Forearm-Wrist Alignment
                float rightHandDist = Vector3.Distance(rig.RightHandBone.position, profile.Grip_R.position);
                float leftHandDist = Vector3.Distance(rig.LeftHandBone.position, profile.Grip_L.position);
                Assert.That(rightHandDist, Is.LessThan(0.06f),
                    $"Right hand detached from Grip_R on {weapons[w].Value}: dist={rightHandDist:F3}m");
                Assert.That(leftHandDist, Is.LessThan(0.08f),
                    $"Left hand detached from Grip_L on {weapons[w].Value}: dist={leftHandDist:F3}m");

                if (rig.RightLowerArmBone != null)
                {
                    Vector3 forearmToHand = (rig.RightHandBone.position - rig.RightLowerArmBone.position).normalized;
                    float wristDot = Vector3.Dot(forearmToHand, profile.Muzzle.forward);
                    Assert.That(wristDot, Is.GreaterThan(0.55f),
                        $"Hooked/bent 3P right wrist detected on {weapons[w].Value}: forearmToHand dot muzzle={wristDot:F3}");
                }
            }
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator SteadyState_UpdateAndLateUpdate_AllocatesZeroBytes_AndNeverRebuildsRig()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            RigHarness h = CreateRigHarness("ZeroGcRigHarness", preCreateBrokenCone: false);
            yield return null;

            h.BodyCtrl.EquipWorldWeapon(new WeaponId("wpn_arc_disruptor"));
            h.Router.UpdateWeaponSockets(h.FpMuzzle, h.BodyCtrl.ActiveWorldWeaponFlashlightSocket);
            h.Vis.NotifyHierarchyChanged();
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);

            CoopTacticalAnimationRigDriver rig = h.BodyCtrl.TacticalRigDriver;
            int buildsBeforeSteadyState = rig.RigBuildCount;

            // Warmup
            h.BodyCtrl.StepLocalPosture(new Vector3(1f, 0f, 3f), 7.5f, -15f, ThirdPersonStanceFlags.AimingAds, 1f / 60f);
            rig.TickRigImmediate(1f / 60f);
            h.Router.TickRouterImmediate();
            h.CamCfg.SyncFov(90f, 0.5f, 0.78f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                float pitch = -25f + f * 0.8f;
                ThirdPersonStanceFlags flags = (f % 20 > 10)
                    ? ThirdPersonStanceFlags.Crouching | ThirdPersonStanceFlags.AimingAds
                    : ThirdPersonStanceFlags.AimingAds;

                h.BodyCtrl.StepLocalPosture(new Vector3(1.2f, 0f, 3.8f), 7.5f, pitch, flags, 1f / 60f);
                rig.TickRigImmediate(1f / 60f);
                h.Router.SetFlickerMultiplier(0.9f);
                h.Router.TickRouterImmediate();
                h.CamCfg.SyncFov(90f, (f % 10) * 0.1f, 0.78f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(rig.RigBuildCount, Is.EqualTo(buildsBeforeSteadyState),
                "RigBuilder.Build() must NEVER be called during steady-state Update/LateUpdate.");
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopTacticalAnimationRigDriver + DualRig router steady-state must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

#if UNITY_EDITOR
        private sealed class RigHarness
        {
            public GameObject Root;
            public GameObject FpRoot;
            public GameObject FpArmsGo;
            public Transform FpMuzzle;
            public CoopCameraStackConfigurator CamCfg;
            public CoopDualRigFlashlightRouter Router;
            public CoopDualRigVisibilityController Vis;
            public CoopThirdPersonBodyController BodyCtrl;
        }

        private RigHarness CreateRigHarness(string name, bool preCreateBrokenCone)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.ThirdPersonSurvivorPrefab, Is.Not.Null);

            var root = new GameObject(name);
            _spawned.Add(root);

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(root.transform, false);
            Camera baseCam = camGo.AddComponent<Camera>();

            var fpRoot = new GameObject("WeaponHolder");
            fpRoot.transform.SetParent(camGo.transform, false);
            GameObject fpCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fpCube.transform.SetParent(fpRoot.transform, false);
            UnityEngine.Object.DestroyImmediate(fpCube.GetComponent<Collider>());

            var fpMuzzle = new GameObject("FpMuzzle").transform;
            fpMuzzle.SetParent(fpRoot.transform, false);
            fpMuzzle.localPosition = new Vector3(0f, 0f, 0.25f);

            if (preCreateBrokenCone)
            {
                // Reproduce exact S-CHAR-07 crash condition: FpVolumetricCone exists WITHOUT MeshFilter
                var brokenCone = new GameObject("FpVolumetricCone");
                brokenCone.transform.SetParent(fpMuzzle, false);
                brokenCone.AddComponent<MeshRenderer>();
            }

            var fpArmsGo = new GameObject("FpArmsStub");
            fpArmsGo.transform.SetParent(camGo.transform, false);

            var spotGo = new GameObject("FlashlightSpot");
            spotGo.transform.SetParent(root.transform, false);
            Light spotLight = spotGo.AddComponent<Light>();
            spotLight.type = LightType.Spot;

            var camCfg = root.AddComponent<CoopCameraStackConfigurator>();
            camCfg.Configure(baseCam, null, camGo.transform, 90f, isLocalOwner: true);

            var bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            Assert.That(bodyCtrl.InitializeBody(catalog, fpRoot.transform, null, null, null, baseCam), Is.True);
            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m9_9mm"));
            bodyCtrl.SetExternalDualRigVisibilityManaged(true);

            var router = root.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(null, spotLight, fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);

            var vis = root.AddComponent<CoopDualRigVisibilityController>();
            vis.Configure(
                fpRoot.transform,
                bodyCtrl.ThirdPersonBodyRoot,
                camCfg,
                router,
                bodyCtrl.SpawnedBodyInstance.transform,
                fpArmsGo.transform);

            return new RigHarness
            {
                Root = root,
                FpRoot = fpRoot,
                FpArmsGo = fpArmsGo,
                FpMuzzle = fpMuzzle,
                CamCfg = camCfg,
                Router = router,
                Vis = vis,
                BodyCtrl = bodyCtrl
            };
        }

        private static void AssertShadows(GameObject root, ShadowCastingMode expectedMode)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            Assert.That(renderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].name.Contains("VolumetricCone"))
                    continue;
                Assert.That(renderers[i].shadowCastingMode, Is.EqualTo(expectedMode),
                    $"Expected '{renderers[i].name}' shadowCastingMode={expectedMode}, got {renderers[i].shadowCastingMode}.");
            }
        }
#endif
    }
}
