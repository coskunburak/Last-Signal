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
    public sealed class CoopDualRigIsolationPlayModeTests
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
        public IEnumerator DualRigLayers_FpViewModelAndTpLocalBody_ExistAndAreDistinct()
        {
            CoopDualRigLayers.RefreshCache();

            Assert.That(CoopDualRigLayers.FpViewModelLayer, Is.GreaterThanOrEqualTo(8),
                "TagManager must define FP_ViewModel User Layer >= 8.");
            Assert.That(CoopDualRigLayers.TpLocalBodyLayer, Is.GreaterThanOrEqualTo(8),
                "TagManager must define TP_LocalBody User Layer >= 8.");
            Assert.That(CoopDualRigLayers.FpViewModelLayer, Is.Not.EqualTo(CoopDualRigLayers.TpLocalBodyLayer));
            Assert.That(CoopDualRigLayers.LegacyViewModelLayer, Is.EqualTo(29),
                "Legacy Layer 29 ViewModel must remain preserved for S-CHAR-01..05 compatibility.");
            Assert.That(CoopDualRigLayers.IsValid, Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CameraStackConfigurator_MainExcludesDualRigLayers_AndOverlayRendersOnlyFpViewModel()
        {
            CoopDualRigLayers.RefreshCache();

            var root = new GameObject("CameraStackHarness");
            _spawned.Add(root);

            var mainCamGo = new GameObject("MainCamera");
            mainCamGo.transform.SetParent(root.transform, false);
            Camera mainCam = mainCamGo.AddComponent<Camera>();
            mainCam.cullingMask = ~0;

            var cfg = root.AddComponent<CoopCameraStackConfigurator>();
            bool configured = cfg.Configure(mainCam, null, mainCamGo.transform, 90f, isLocalOwner: true);
            Assert.That(configured, Is.True);
            Assert.That(cfg.IsStackConfigured, Is.True);

            // Duplicate configure call must NOT create duplicate cameraStack entries
            cfg.Configure(mainCam, cfg.ViewModelCamera, mainCamGo.transform, 95f, isLocalOwner: true);
            Assert.That(cfg.IsStackConfigured, Is.True);

            Assert.That(mainCam.cullingMask & CoopDualRigLayers.FpViewModelMask, Is.EqualTo(0));
            Assert.That(mainCam.cullingMask & CoopDualRigLayers.TpLocalBodyMask, Is.EqualTo(0));
            Assert.That(cfg.ViewModelCamera.cullingMask, Is.EqualTo(CoopDualRigLayers.FpViewModelMask));
            Assert.That(cfg.ViewModelCamera.nearClipPlane, Is.EqualTo(CoopCameraStackConfigurator.DefaultViewModelNearClip).Within(0.001f));

            UniversalAdditionalCameraData baseData = mainCam.GetUniversalAdditionalCameraData();
            Assert.That(baseData.cameraStack, Has.Count.EqualTo(1));
            Assert.That(baseData.cameraStack[0], Is.SameAs(cfg.ViewModelCamera));

            // Disable removes overlay entry cleanly
            root.SetActive(false);
            Assert.That(baseData.cameraStack.Contains(cfg.ViewModelCamera), Is.False);
            yield return null;
        }

        [UnityTest]
        public IEnumerator VisibilityTruthMatrix_EnforcesLayersShadowsBackOffsetAndSingleFlashlight()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            DualRigHarness h = CreateDualRigHarness("TruthMatrixHarness");
            yield return null;

            // 1. LocalFirstPerson + Flashlight ON
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);
            Assert.That(h.FpRoot.activeSelf, Is.True);
            Assert.That(h.FpArmsGo.activeSelf, Is.True);
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.True);
            AssertLayerRecursive(h.FpRoot.transform, CoopDualRigLayers.FpViewModelLayer);
            AssertLayerRecursive(h.FpArmsGo.transform, CoopDualRigLayers.FpViewModelLayer);
            AssertLayerRecursive(h.BodyCtrl.ThirdPersonBodyRoot, CoopDualRigLayers.TpLocalBodyLayer);
            AssertShadows(h.FpRoot, ShadowCastingMode.Off);
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.ShadowsOnly);
            Assert.That(h.BodyCtrl.SpawnedBodyInstance.transform.localPosition.z,
                Is.EqualTo(DualRigVisibilityDomain.LocalShadowBackOffsetMeters).Within(0.001f));
            Assert.That(h.Router.ActiveSocketSource, Is.EqualTo(FlashlightSocketSource.FirstPersonMuzzle));
            Assert.That(h.Router.IsFpConeActive, Is.True);
            Assert.That(h.Router.IsTpConeActive, Is.False);
            Assert.That(h.Router.ActiveSpotLightCount, Is.EqualTo(1));

            // 2. LocalThirdPersonDebug + Flashlight ON
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            Assert.That(h.FpRoot.activeSelf, Is.False);
            Assert.That(h.FpArmsGo.activeSelf, Is.False);
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.False);
            AssertLayerRecursive(h.BodyCtrl.ThirdPersonBodyRoot, CoopDualRigLayers.DefaultWorldLayer);
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.On);
            Assert.That(h.BodyCtrl.SpawnedBodyInstance.transform.localPosition.z, Is.EqualTo(0f).Within(0.001f));
            Assert.That(h.Router.ActiveSocketSource, Is.EqualTo(FlashlightSocketSource.ThirdPersonWeaponMuzzle));
            Assert.That(h.Router.IsFpConeActive, Is.False);
            Assert.That(h.Router.IsTpConeActive, Is.True);
            Assert.That(h.Router.ActiveSpotLightCount, Is.EqualTo(1));

            // 3. RemoteThirdPerson + Flashlight ON
            h.Vis.ApplyState(isLocalOwner: false, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);
            Assert.That(h.FpRoot.activeSelf, Is.False);
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.False);
            AssertLayerRecursive(h.BodyCtrl.ThirdPersonBodyRoot, CoopDualRigLayers.DefaultWorldLayer);
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.On);
            Assert.That(h.Router.ActiveSocketSource, Is.EqualTo(FlashlightSocketSource.ThirdPersonWeaponMuzzle));
            Assert.That(h.Router.IsFpConeActive, Is.False);
            Assert.That(h.Router.IsTpConeActive, Is.True);
            Assert.That(h.Router.ActiveSpotLightCount, Is.EqualTo(1));

            // 4. DeadOrSpectating
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: true, isFlashlightEnabled: true);
            Assert.That(h.FpRoot.activeSelf, Is.False);
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.False);
            AssertLayerRecursive(h.BodyCtrl.ThirdPersonBodyRoot, CoopDualRigLayers.DefaultWorldLayer);
            AssertShadows(h.BodyCtrl.ThirdPersonBodyRoot.gameObject, ShadowCastingMode.On);
            Assert.That(h.Router.IsFpConeActive, Is.False);
            Assert.That(h.Router.IsTpConeActive, Is.False);
            Assert.That(h.Router.ActiveSpotLightCount, Is.EqualTo(0));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator DynamicWeaponSwap_InheritsExactLayerShadowModeAndMovesTpMuzzleSocket()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            DualRigHarness h = CreateDualRigHarness("WeaponSwapHarness");
            yield return null;

            h.Vis.ApplyState(true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);

            WeaponId[] weapons =
            {
                new WeaponId("wpn_m9_9mm"),
                new WeaponId("wpn_m870_pump"),
                new WeaponId("wpn_arc_disruptor")
            };

            for (int i = 0; i < weapons.Length; i++)
            {
                GameObject wpn = h.BodyCtrl.EquipWorldWeapon(weapons[i]);
                Assert.That(wpn, Is.Not.Null);
                h.Router.UpdateWeaponSockets(h.FpMuzzle, h.BodyCtrl.ActiveWorldWeaponMuzzle);
                h.Vis.NotifyHierarchyChanged();

                AssertLayerRecursive(wpn.transform, CoopDualRigLayers.TpLocalBodyLayer);
                AssertShadows(wpn, ShadowCastingMode.ShadowsOnly);
                Assert.That(h.Router.TpFlashlightSocket, Is.SameAs(h.BodyCtrl.ActiveWorldWeaponMuzzle));
            }

            h.Vis.ApplyState(true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            AssertLayerRecursive(h.BodyCtrl.ActiveWorldWeaponInstance.transform, CoopDualRigLayers.DefaultWorldLayer);
            AssertShadows(h.BodyCtrl.ActiveWorldWeaponInstance, ShadowCastingMode.On);
            Assert.That(h.Router.TpVolumetricCone.transform.IsChildOf(h.BodyCtrl.ActiveWorldWeaponMuzzle), Is.True);
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator SteadyState_UpdateAndLateUpdate_AllocatesZeroBytesPerFrame()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            DualRigHarness h = CreateDualRigHarness("ZeroGcDualRigHarness");
            yield return null;

            h.BodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m9_9mm"));
            h.Router.UpdateWeaponSockets(h.FpMuzzle, h.BodyCtrl.ActiveWorldWeaponMuzzle);
            h.Vis.NotifyHierarchyChanged();
            h.Vis.ApplyState(true, false, false, true);

            // Warmup all branches
            h.BodyCtrl.StepLocalPosture(new Vector3(1f, 0f, 3f), 7.5f, 20f, ThirdPersonStanceFlags.AimingAds, 1f / 60f);
            h.BodyCtrl.WeaponIkDriver.ApplyPostureLateUpdateImmediate();
            h.Router.TickRouterImmediate();
            h.CamCfg.SyncFov(90f, 0.5f, 0.78f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                float pitch = -25f + f * 0.8f;
                ThirdPersonStanceFlags flags = (f % 20 > 10)
                    ? ThirdPersonStanceFlags.Crouching | ThirdPersonStanceFlags.AimingAds
                    : ThirdPersonStanceFlags.AimingAds;

                h.BodyCtrl.StepLocalPosture(new Vector3(1.5f, 0f, 4.0f), 7.5f, pitch, flags, 1f / 60f);
                h.BodyCtrl.WeaponIkDriver.ApplyPostureLateUpdateImmediate();
                h.Router.SetFlickerMultiplier(0.85f + 0.15f * Mathf.Sin(f * 0.2f));
                h.Router.TickRouterImmediate();
                h.CamCfg.SyncFov(90f, (f % 10) * 0.1f, 0.78f);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Dual-Rig visibility, camera stack FOV, flashlight routing, and high-ready 3P IK must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

#if UNITY_EDITOR
        private sealed class DualRigHarness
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

        private DualRigHarness CreateDualRigHarness(string name)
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
            GameObject fpGunCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fpGunCube.transform.SetParent(fpRoot.transform, false);
            UnityEngine.Object.DestroyImmediate(fpGunCube.GetComponent<Collider>());

            var fpMuzzle = new GameObject("FpMuzzle").transform;
            fpMuzzle.SetParent(fpRoot.transform, false);
            fpMuzzle.localPosition = new Vector3(0f, 0f, 0.25f);

            GameObject fpArmsGo = null;
            CoopFirstPersonViewModelRig fpArmsRig = null;
            if (catalog.FirstPersonArmsPrefab != null)
            {
                fpArmsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab, camGo.transform, false);
                fpArmsRig = fpArmsGo.GetComponent<CoopFirstPersonViewModelRig>();
            }
            else
            {
                fpArmsGo = new GameObject("FpArmsFallback");
                fpArmsGo.transform.SetParent(camGo.transform, false);
            }

            var spotGo = new GameObject("FlashlightSpot");
            spotGo.transform.SetParent(root.transform, false);
            Light spotLight = spotGo.AddComponent<Light>();
            spotLight.type = LightType.Spot;

            var camCfg = root.AddComponent<CoopCameraStackConfigurator>();
            camCfg.Configure(baseCam, null, camGo.transform, 90f, isLocalOwner: true);

            var bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            Assert.That(bodyCtrl.InitializeBody(catalog, fpRoot.transform, fpArmsRig, null, null, baseCam), Is.True);
            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m9_9mm"));
            bodyCtrl.SetExternalDualRigVisibilityManaged(true);

            var router = root.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(null, spotLight, fpMuzzle, bodyCtrl.ActiveWorldWeaponMuzzle);

            var vis = root.AddComponent<CoopDualRigVisibilityController>();
            vis.Configure(
                fpRoot.transform,
                bodyCtrl.ThirdPersonBodyRoot,
                camCfg,
                router,
                bodyCtrl.SpawnedBodyInstance.transform,
                fpArmsGo.transform);

            return new DualRigHarness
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

        private static void AssertLayerRecursive(Transform root, int expectedLayer)
        {
            Assert.That(root.gameObject.layer, Is.EqualTo(expectedLayer),
                $"Expected '{root.name}' on layer {expectedLayer}, got {root.gameObject.layer}.");
            for (int i = 0; i < root.childCount; i++)
                AssertLayerRecursive(root.GetChild(i), expectedLayer);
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
