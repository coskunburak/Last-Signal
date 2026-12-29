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
    public sealed class CoopThirdPersonBodyPlayModeTests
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
        public IEnumerator DualRig_IsOwnerTrue_SetsBodyShadowsOnly_FpViewModelOff_AndSupportsDebugToggle()
        {
#if UNITY_EDITOR
            (CoopThirdPersonBodyController bodyCtrl, GameObject fpHolderGo, _, GameObject _) = CreateBodyTestHarness("LocalOwnerBody");
            yield return null;

            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m9_9mm"));
            bodyCtrl.ApplyOwnershipVisibility(isOwner: true);

            Assert.That(bodyCtrl.IsLocalOwner, Is.True);
            Assert.That(bodyCtrl.ThirdPersonBodyRoot.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(bodyCtrl.SpawnedBodyInstance.transform.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(fpHolderGo.activeSelf, Is.True);

            AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.ShadowsOnly);
            AssertRenderersShadowMode(bodyCtrl.WeaponIkDriver.ActiveWeaponRenderers, ShadowCastingMode.ShadowsOnly);
            AssertRenderersShadowMode(bodyCtrl.CachedFirstPersonRenderers, ShadowCastingMode.Off);

            bodyCtrl.ForceVisibleInLocalView = true;
            AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.On);
            AssertRenderersShadowMode(bodyCtrl.WeaponIkDriver.ActiveWeaponRenderers, ShadowCastingMode.On);

            bodyCtrl.ForceVisibleInLocalView = false;
            AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.ShadowsOnly);
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator DualRig_IsOwnerFalse_SetsBodyShadowsOn_ValidUrpShaders_AndDisablesFpViewModel()
        {
#if UNITY_EDITOR
            (CoopThirdPersonBodyController bodyCtrl, GameObject fpHolderGo, _, _) = CreateBodyTestHarness("RemoteTeammateBody");
            yield return null;

            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m870_pump"));
            bodyCtrl.ApplyOwnershipVisibility(isOwner: false);

            Assert.That(bodyCtrl.IsLocalOwner, Is.False);
            Assert.That(fpHolderGo.activeSelf, Is.False);
            AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.On);
            AssertRenderersShadowMode(bodyCtrl.WeaponIkDriver.ActiveWeaponRenderers, ShadowCastingMode.On);

            Renderer[] bodyRenderers = bodyCtrl.CachedBodyRenderers;
            Assert.That(bodyRenderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < bodyRenderers.Length; i++)
            {
                Assert.That(bodyRenderers[i].gameObject.layer, Is.EqualTo(0));
                Material[] mats = bodyRenderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Assert.That(mats[m], Is.Not.Null);
                    Assert.That(mats[m].shader, Is.Not.Null);
                    string shaderName = mats[m].shader.name;
                    bool isUrp = shaderName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal)
                        || shaderName.StartsWith("Shader Graphs/", StringComparison.Ordinal);
                    Assert.That(isUrp, Is.True, $"Expected URP shader on 3P body, got '{shaderName}'.");
                }
            }
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator WeaponSwapAimPitchAndReloadIk_UpdatesRightHandSocketAndBonesCleanly()
        {
#if UNITY_EDITOR
            (CoopThirdPersonBodyController bodyCtrl, _, _, _) = CreateBodyTestHarness("WeaponIkHarness");
            yield return null;

            CoopThirdPersonWeaponIkDriver ik = bodyCtrl.WeaponIkDriver;
            CoopTacticalAnimationRigDriver rig = bodyCtrl.TacticalRigDriver;
            Assert.That(ik, Is.Not.Null);
            Assert.That(rig, Is.Not.Null);
            Assert.That(ik.RightHandBone, Is.Not.Null);
            Assert.That(rig.WeaponAimPivot, Is.Not.Null);
            Assert.That(ik.RightHandWeaponSocket, Is.SameAs(rig.WeaponAimPivot));

            WeaponId[] weapons =
            {
                new WeaponId("wpn_m9_9mm"),
                new WeaponId("wpn_m870_pump"),
                new WeaponId("wpn_arc_disruptor")
            };

            for (int i = 0; i < weapons.Length; i++)
            {
                GameObject wpnGo = bodyCtrl.EquipWorldWeapon(weapons[i]);
                Assert.That(wpnGo, Is.Not.Null);
                Assert.That(wpnGo.transform.IsChildOf(rig.WeaponAimPivot), Is.True);

                Collider[] cols = wpnGo.GetComponentsInChildren<Collider>(true);
                for (int c = 0; c < cols.Length; c++)
                    Assert.That(cols[c].enabled, Is.False);

                Light[] lights = wpnGo.GetComponentsInChildren<Light>(true);
                for (int l = 0; l < lights.Length; l++)
                    Assert.That(lights[l].enabled, Is.False);
            }

            bodyCtrl.StepLocalPosture(new Vector3(0f, 0f, 3f), 7.5f, 60f, ThirdPersonStanceFlags.AimingAds, 1f / 60f);
            ik.ApplyPostureLateUpdateImmediate();

            Assert.That(Mathf.Abs(ik.CurrentAppliedSpinePitchDeg), Is.EqualTo(60f * TacticalRigKinematicsDomain.SpineAimWeight).Within(0.05f));
            Assert.That(Mathf.Abs(ik.CurrentAppliedUpperChestPitchDeg), Is.EqualTo(60f * TacticalRigKinematicsDomain.ChestAimWeight).Within(0.05f));
            Assert.That(Mathf.Abs(ik.CurrentAppliedHeadPitchDeg), Is.EqualTo(60f * TacticalRigKinematicsDomain.HeadAimWeight).Within(0.05f));
            Assert.That(ik.CurrentLeftHandIkWeight, Is.GreaterThan(0.95f));

            for (int f = 0; f < 30; f++)
            {
                bodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.Reloading, 0.02f);
                ik.ApplyPostureLateUpdateImmediate();
            }

            Assert.That(ik.CurrentLeftHandIkWeight, Is.LessThan(0.05f));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator SteadyState_UpdateAndLateUpdate_AllocatesZeroBytesPerFrame()
        {
#if UNITY_EDITOR
            (CoopThirdPersonBodyController localCtrl, _, _, _) = CreateBodyTestHarness("ZeroGcLocal");
            (CoopThirdPersonBodyController remoteCtrl, _, _, _) = CreateBodyTestHarness("ZeroGcRemote");
            remoteCtrl.ApplyOwnershipVisibility(isOwner: false);
            yield return null;

            WeaponId m9 = new WeaponId("wpn_m9_9mm");
            WeaponId m870 = new WeaponId("wpn_m870_pump");
            WeaponId arc = new WeaponId("wpn_arc_disruptor");

            // Pre-warm all pooled weapon slots and branches
            localCtrl.EquipWorldWeapon(m9);
            localCtrl.EquipWorldWeapon(m870);
            localCtrl.EquipWorldWeapon(arc);
            remoteCtrl.EquipWorldWeapon(m9);
            remoteCtrl.EquipWorldWeapon(m870);
            remoteCtrl.EquipWorldWeapon(arc);

            localCtrl.StepLocalPosture(new Vector3(1f, 0f, 3f), 7.5f, 15f, ThirdPersonStanceFlags.AimingAds, 1f / 60f);
            localCtrl.WeaponIkDriver.ApplyPostureLateUpdateImmediate();

            QuantizedThirdPersonPosture warmupPacked = ThirdPersonPostureCodec.Pack(0.5f, 0.8f, 20f, ThirdPersonStanceFlags.Crouching);
            remoteCtrl.ApplyRemoteQuantizedPosture(in warmupPacked, 1f / 60f);
            remoteCtrl.WeaponIkDriver.ApplyPostureLateUpdateImmediate();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                float vx = Mathf.Sin(f * 0.1f) * 4f;
                float vz = Mathf.Cos(f * 0.1f) * 4f;
                ThirdPersonStanceFlags flags = (f % 20 > 10)
                    ? ThirdPersonStanceFlags.Crouching | ThirdPersonStanceFlags.Reloading
                    : ThirdPersonStanceFlags.AimingAds;

                localCtrl.StepLocalPosture(new Vector3(vx, 0f, vz), 7.5f, -20f + f * 0.5f, flags, 1f / 60f);
                localCtrl.WeaponIkDriver.ApplyPostureLateUpdateImmediate();

                QuantizedThirdPersonPosture packed = ThirdPersonPostureCodec.Pack(vx / 7.5f, vz / 7.5f, -20f + f * 0.5f, flags);
                remoteCtrl.ApplyRemoteQuantizedPosture(in packed, 1f / 60f);
                remoteCtrl.WeaponIkDriver.ApplyPostureLateUpdateImmediate();
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "CoopThirdPersonBodyController + CoopThirdPersonWeaponIkDriver steady-state Update + LateUpdate must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Teardown_OnDisable_ResetsPostureAndWeaponCleanly()
        {
#if UNITY_EDITOR
            (CoopThirdPersonBodyController bodyCtrl, _, _, GameObject root) = CreateBodyTestHarness("TeardownHarness");
            yield return null;

            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_arc_disruptor"));
            bodyCtrl.StepLocalPosture(new Vector3(0f, 0f, 5f), 7.5f, 35f, ThirdPersonStanceFlags.AimingAds, 1f / 60f);
            bodyCtrl.WeaponIkDriver.ApplyPostureLateUpdateImmediate();

            Assert.That(bodyCtrl.ActiveWorldWeaponInstance, Is.Not.Null);
            Assert.That(bodyCtrl.WeaponIkDriver.CurrentLeftHandIkWeight, Is.GreaterThan(0.9f));

            root.SetActive(false);

            Assert.That(bodyCtrl.ActiveWorldWeaponInstance, Is.Null);
            Assert.That(bodyCtrl.CurrentSnapshot.LeftHandIkWeight, Is.EqualTo(0f).Within(0.001f));
            Assert.That(bodyCtrl.WeaponIkDriver.CurrentLeftHandIkWeight, Is.EqualTo(0f).Within(0.001f));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator DualRig_ExternalCameraAndSpectator_AutomaticallyShowsFull3PBodyWithZeroGc()
        {
#if UNITY_EDITOR
            var localCamGo = new GameObject("LocalFpCamera");
            _spawned.Add(localCamGo);
            Camera localFpCam = localCamGo.AddComponent<Camera>();

            var externalCamGo = new GameObject("ExternalCamera");
            _spawned.Add(externalCamGo);
            Camera externalCam = externalCamGo.AddComponent<Camera>();

            (CoopThirdPersonBodyController bodyCtrl, _, _, _) = CreateBodyTestHarness("ExternalCamHarness", localFpCam);
            yield return null;

            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m9_9mm"));
            bodyCtrl.ApplyOwnershipVisibility(isOwner: true);
            AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.ShadowsOnly);
            AssertRenderersShadowMode(bodyCtrl.WeaponIkDriver.ActiveWeaponRenderers, ShadowCastingMode.ShadowsOnly);

            // Warmup before GC measurement
            bodyCtrl.PrepareVisibilityForCamera(localFpCam);
            bodyCtrl.PrepareVisibilityForCamera(externalCam);
            bodyCtrl.RestoreVisibilityAfterCamera();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 30; f++)
            {
                bodyCtrl.PrepareVisibilityForCamera(localFpCam);
                AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.ShadowsOnly);

                bodyCtrl.PrepareVisibilityForCamera(externalCam);
                AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.On);
                AssertRenderersShadowMode(bodyCtrl.WeaponIkDriver.ActiveWeaponRenderers, ShadowCastingMode.On);

                bodyCtrl.RestoreVisibilityAfterCamera();
                AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.ShadowsOnly);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                "Per-camera SceneView/External visibility switching must allocate 0 B/frame.");

            bodyCtrl.IsSpectating = true;
            AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.On);
            AssertRenderersShadowMode(bodyCtrl.WeaponIkDriver.ActiveWeaponRenderers, ShadowCastingMode.On);

            bodyCtrl.IsSpectating = false;
            AssertRenderersShadowMode(bodyCtrl.CachedBodyRenderers, ShadowCastingMode.ShadowsOnly);
#else
            yield return null;
#endif
        }

#if UNITY_EDITOR
        private (
            CoopThirdPersonBodyController BodyController,
            GameObject FpHolderGo,
            CoopPolygonThemeCatalog Catalog,
            GameObject Root) CreateBodyTestHarness(string name, Camera localFpCamera = null)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null, "Missing CoopPolygonThemeCatalog.asset");
            Assert.That(catalog.ThirdPersonSurvivorPrefab, Is.Not.Null, "Missing ThirdPersonSurvivorPrefab in catalog.");

            var root = new GameObject(name);
            _spawned.Add(root);

            var fpHolderGo = new GameObject("WeaponHolder");
            fpHolderGo.transform.SetParent(root.transform, false);

            GameObject fpCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fpCube.transform.SetParent(fpHolderGo.transform, false);
            UnityEngine.Object.DestroyImmediate(fpCube.GetComponent<Collider>());

            CoopFirstPersonViewModelRig fpArmsRig = null;
            if (catalog.FirstPersonArmsPrefab != null)
            {
                GameObject armsGo = UnityEngine.Object.Instantiate(catalog.FirstPersonArmsPrefab, fpHolderGo.transform, false);
                fpArmsRig = armsGo.GetComponent<CoopFirstPersonViewModelRig>();
            }

            var bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            bool initialized = bodyCtrl.InitializeBody(catalog, fpHolderGo.transform, fpArmsRig, null, null, localFpCamera);
            Assert.That(initialized, Is.True);

            return (bodyCtrl, fpHolderGo, catalog, root);
        }

        private static void AssertRenderersShadowMode(Renderer[] renderers, ShadowCastingMode expected)
        {
            Assert.That(renderers, Is.Not.Null);
            Assert.That(renderers.Length, Is.GreaterThan(0));
            for (int i = 0; i < renderers.Length; i++)
            {
                Assert.That(renderers[i], Is.Not.Null);
                Assert.That(renderers[i].shadowCastingMode, Is.EqualTo(expected));
            }
        }
#endif
    }
}
