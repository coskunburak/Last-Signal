using System;
using System.Collections;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using LastSignal.Rendering;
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
    [TestFixture]
    public sealed class P4_S07_PostProcessingAndDithering_PlayModeTests
    {
        private GameObject _rootGo;

        [TearDown]
        public void TearDown()
        {
            if (_rootGo != null)
                UnityEngine.Object.DestroyImmediate(_rootGo);
        }

        [Test]
        public void DefaultVolumeProfile_HasZeroNullOrCorruptedTestComponents()
        {
#if UNITY_EDITOR
            const string path = "Assets/LastSignal/Settings/Rendering/DefaultVolumeProfile.asset";
            string rawYaml = File.ReadAllText(path);
            Assert.IsFalse(rawYaml.Contains("m_Script: {fileID: 0}"), "DefaultVolumeProfile.asset must contain zero missing-script entries.");

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            Assert.IsNotNull(profile);

            UnityEngine.Object[] allAssets = AssetDatabase.LoadAllAssetsAtPath(path);
            for (int i = 0; i < allAssets.Length; i++)
            {
                UnityEngine.Object asset = allAssets[i];
                Assert.IsNotNull(asset, $"Sub-asset {i} in DefaultVolumeProfile.asset loaded as null.");
                Type t = asset.GetType();
                string ns = t.Namespace ?? string.Empty;
                Assert.IsFalse(ns.Contains("Tests"), $"Forbidden test namespace '{ns}' on '{asset.name}'.");
                Assert.IsFalse(asset.name.StartsWith("CopyPasteTestComponent", StringComparison.Ordinal));
                Assert.AreNotEqual("TestAnimationCurveVolumeComponent", t.Name);
                Assert.AreNotEqual("VolumeComponentSupportedEverywhere", t.Name);
                Assert.AreNotEqual("OasisFogVolumeComponent", t.Name);
                Assert.AreNotEqual("OutlineVolumeComponent", t.Name);
            }

            for (int i = 0; i < profile.components.Count; i++)
                Assert.IsNotNull(profile.components[i]);

            Assert.IsTrue(profile.TryGet(out Tonemapping tonemapping) && tonemapping.active);
            Assert.IsTrue(tonemapping.mode.overrideState && tonemapping.mode.value == TonemappingMode.ACES);
#endif
        }

        [Test]
        public void AllLightingVolumeProfiles_ConfigureAcesHighQualityBloomAndSplitToning()
        {
#if UNITY_EDITOR
            var checks = new (string Path, ArenaLightingState State)[]
            {
                ("Assets/LastSignal/Settings/Rendering/LightingProfiles/V_AshCreek_Production.asset", ArenaLightingState.PowerOff),
                ("Assets/LastSignal/Settings/Rendering/LightingProfiles/VP_S033_PowerOff.asset", ArenaLightingState.PowerOff),
                ("Assets/LastSignal/Settings/Rendering/LightingProfiles/VP_S033_PowerOn.asset", ArenaLightingState.PowerOn),
                ("Assets/LastSignal/Settings/Rendering/LightingProfiles/VP_S033_Blackout.asset", ArenaLightingState.Blackout),
                ("Assets/LastSignal/Settings/Rendering/LightingProfiles/VP_S033_Exfil.asset", ArenaLightingState.Exfil),
            };

            for (int i = 0; i < checks.Length; i++)
            {
                VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(checks[i].Path);
                Assert.IsNotNull(profile, $"Missing VolumeProfile at {checks[i].Path}.");

                Assert.IsTrue(profile.TryGet(out Tonemapping tonemapping) && tonemapping.active);
                Assert.AreEqual(TonemappingMode.ACES, tonemapping.mode.value);

                Assert.IsTrue(profile.TryGet(out Bloom bloom) && bloom.active);
                Assert.IsTrue(bloom.highQualityFiltering.overrideState && bloom.highQualityFiltering.value,
                    $"{checks[i].Path} must enable Bloom highQualityFiltering.");
                Assert.GreaterOrEqual(bloom.threshold.value, 0.85f);

                Assert.IsTrue(profile.TryGet(out SplitToning splitToning) && splitToning.active);
                Assert.IsTrue(splitToning.shadows.overrideState);
                Assert.IsTrue(splitToning.highlights.overrideState);
                Assert.IsTrue(splitToning.balance.overrideState);

                ArenaLightingProfileSpec spec = ArenaLightingDomain.GetProfileSpec(checks[i].State);
                Assert.IsTrue(profile.TryGet(out ColorAdjustments ca) && ca.active);
                Assert.AreEqual(spec.PostExposure, ca.postExposure.value, 0.0001f);
            }
#endif
        }

        [UnityTest]
        public IEnumerator CameraBinding_EnforcesDitheringStopNaNAndViaScriptingZeroGc()
        {
            yield return null;

            _rootGo = new GameObject("P4_S07_CameraAuditRoot");
            var camGo = new GameObject("P4_S07_Camera");
            camGo.transform.SetParent(_rootGo.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.allowHDR = false;

            bool adapterOk = RenderPipelineAdapter.ConfigureCameraVolumeViaScripting(cam, cam.transform);
            CoopLightingController controller = _rootGo.AddComponent<CoopLightingController>();
            bool controllerOk = controller.BindCameraForViaScripting(cam, cam.transform);

            if (VolumeManager.instance != null && VolumeManager.instance.isInitialized)
            {
                Assert.IsTrue(adapterOk);
                Assert.IsTrue(controllerOk);
            }

            UniversalAdditionalCameraData data = cam.GetUniversalAdditionalCameraData();
            Assert.IsNotNull(data);
            Assert.IsTrue(cam.allowHDR);
            Assert.IsTrue(data.renderPostProcessing);
            Assert.IsTrue(data.dithering);
            Assert.IsTrue(data.stopNaN);

            for (int i = 0; i < 10; i++)
                controller.TickLighting(0.016f);
            yield return null;

            int beforeUpdates = controller.VolumeStackUpdateCount;
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                controller.TickLighting(0.016f);
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(beforeUpdates, controller.VolumeStackUpdateCount);
            Assert.AreEqual(0L, afterBytes - beforeBytes);
        }
    }
}
