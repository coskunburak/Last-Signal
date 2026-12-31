using System;
using System.Collections;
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
    [TestFixture]
    public sealed class P4_S08_SsaoShadowAndQuality_PlayModeTests
    {
        private GameObject _rootGo;
        private VolumeProfile _volumetricProfile;

        [TearDown]
        public void TearDown()
        {
            if (_rootGo != null)
                UnityEngine.Object.DestroyImmediate(_rootGo);
            if (_volumetricProfile != null)
                UnityEngine.Object.DestroyImmediate(_volumetricProfile);
        }

        [Test]
        public void UrpAssets_ConfigureSyntyCalibratedSsaoAndTightShadowDistance()
        {
#if UNITY_EDITOR
            const string rendererPath = "Assets/LastSignal/Settings/Rendering/PC_Renderer.asset";
            const string rpAssetPath = "Assets/LastSignal/Settings/Rendering/PC_RPAsset.asset";

            UnityEngine.Object[] rendererAssets = AssetDatabase.LoadAllAssetsAtPath(rendererPath);
            UnityEngine.Object ssaoFeature = null;
            for (int i = 0; i < rendererAssets.Length; i++)
            {
                if (rendererAssets[i] != null && rendererAssets[i].GetType().Name == "ScreenSpaceAmbientOcclusion")
                {
                    ssaoFeature = rendererAssets[i];
                    break;
                }
            }

            Assert.IsNotNull(ssaoFeature, "PC_Renderer.asset must contain ScreenSpaceAmbientOcclusion.");
            using (var so = new SerializedObject(ssaoFeature))
            {
                SerializedProperty activeProp = so.FindProperty("m_Active");
                Assert.IsNotNull(activeProp);
                Assert.IsTrue(activeProp.boolValue);

                SerializedProperty intensityProp = so.FindProperty("m_Settings.Intensity");
                SerializedProperty radiusProp = so.FindProperty("m_Settings.Radius");
                SerializedProperty downsampleProp = so.FindProperty("m_Settings.Downsample");

                Assert.IsNotNull(intensityProp);
                Assert.IsNotNull(radiusProp);
                Assert.IsNotNull(downsampleProp);

                Assert.GreaterOrEqual(intensityProp.floatValue, 0.85f);
                Assert.GreaterOrEqual(radiusProp.floatValue, 0.45f);
                if (downsampleProp.propertyType == SerializedPropertyType.Boolean)
                    Assert.IsFalse(downsampleProp.boolValue);
                else
                    Assert.AreEqual(0, downsampleProp.intValue);
            }

            UniversalRenderPipelineAsset rpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(rpAssetPath);
            Assert.IsNotNull(rpAsset);
            Assert.LessOrEqual(rpAsset.shadowDistance, 80f);
            Assert.IsTrue(rpAsset.supportsCameraDepthTexture);

            using (var rpSo = new SerializedObject(rpAsset))
            {
                SerializedProperty cookiesProp = rpSo.FindProperty("m_SupportsLightCookies");
                Assert.IsNotNull(cookiesProp);
                Assert.IsTrue(cookiesProp.boolValue);
            }
#endif
        }

        [UnityTest]
        public IEnumerator FlashlightShadowCalibration_UsesTightBiasNormalBiasAndNearPlane()
        {
            _rootGo = new GameObject("P4_S08_ShadowCalibrationRig");
            var camGo = new GameObject("P4_S08_Camera");
            camGo.transform.SetParent(_rootGo.transform, false);
            Camera cam = camGo.AddComponent<Camera>();

            var controller = _rootGo.AddComponent<CoopTacticalFlashlightController>();
            controller.Configure(cam);
            yield return null;

            Light spot = controller.SpotLight;
            Assert.IsNotNull(spot);
            Assert.LessOrEqual(spot.shadowBias, 0.03f);
            Assert.LessOrEqual(spot.shadowNormalBias, 0.22f);
            Assert.LessOrEqual(spot.shadowNearPlane, 0.25f);
            Assert.LessOrEqual(CoopTacticalFlashlightController.DefaultVolumetricBaseScattering, 0.65f);
        }

        [UnityTest]
        public IEnumerator QualityTierMatrix_ScalesShadowTiersBounceDustAndVolumetricFog_WithZeroGc()
        {
            _rootGo = new GameObject("P4_S08_QualityMatrixRoot");
            var camGo = new GameObject("P4_S08_Camera");
            camGo.transform.SetParent(_rootGo.transform, false);
            Camera cam = camGo.AddComponent<Camera>();

            var volGo = new GameObject("P4_S08_Atmosphere");
            volGo.transform.SetParent(_rootGo.transform, false);
            Volume vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            _volumetricProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            vol.sharedProfile = _volumetricProfile;
            var atmosphere = volGo.AddComponent<CoopVolumetricAtmosphereDirector>();
            atmosphere.ConfigureVolume(vol, ensureFogOverride: true);

            var lighting = _rootGo.AddComponent<CoopLightingController>();
            lighting.ConfigureRig(cam, null, null, null, null, null, null, atmosphere);

            var flashlight = _rootGo.AddComponent<CoopTacticalFlashlightController>();
            flashlight.Configure(cam);

            var remoteGo = new GameObject("P4_S08_RemoteFlashlight");
            remoteGo.transform.SetParent(_rootGo.transform, false);
            Light remoteSpot = remoteGo.AddComponent<Light>();
            remoteSpot.type = LightType.Spot;
            remoteSpot.intensity = 18f;
            remoteGo.AddComponent<UniversalAdditionalLightData>();
            lighting.RegisterPlayerFlashlight(remoteSpot, isLocalPlayer: false);

            yield return null;
            flashlight.TickFlashlight(0.016f);

            var localUrpData = flashlight.SpotLight.GetComponent<UniversalAdditionalLightData>();
            Assert.IsNotNull(localUrpData);

            // Low
            lighting.ApplyQualityPreset(LightingQualityPreset.Low);
            flashlight.ApplyQualityPreset(LightingQualityPreset.Low);
            flashlight.TickFlashlight(0.016f);
            Assert.IsTrue(flashlight.SpotLight.enabled);
            Assert.AreEqual(LightShadows.None, flashlight.SpotLight.shadows);
            Assert.AreEqual(LightShadows.None, remoteSpot.shadows);
            Assert.IsFalse(flashlight.BounceFillLight.enabled);
            Assert.IsFalse(flashlight.DustMotesPresenter.IsEmitting);
            Assert.IsFalse(atmosphere.IsFogEnabled);

            // Medium
            lighting.ApplyQualityPreset(LightingQualityPreset.Medium);
            flashlight.ApplyQualityPreset(LightingQualityPreset.Medium);
            flashlight.TickFlashlight(0.016f);
            Assert.AreEqual(LightShadows.Soft, flashlight.SpotLight.shadows);
            Assert.AreEqual(UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium, localUrpData.additionalLightsShadowResolutionTier);
            Assert.AreEqual(LightShadows.None, remoteSpot.shadows);
            Assert.IsTrue(flashlight.BounceFillLight.enabled);
            Assert.IsTrue(flashlight.DustMotesPresenter.IsEmitting);
            Assert.AreEqual(14, flashlight.DustMotesPresenter.CurrentMaxParticles);
            Assert.IsTrue(atmosphere.IsFogEnabled);

            // High
            lighting.ApplyQualityPreset(LightingQualityPreset.High);
            flashlight.ApplyQualityPreset(LightingQualityPreset.High);
            flashlight.TickFlashlight(0.016f);
            Assert.AreEqual(LightShadows.Soft, flashlight.SpotLight.shadows);
            Assert.AreEqual(UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierHigh, localUrpData.additionalLightsShadowResolutionTier);
            Assert.AreEqual(LightShadows.None, remoteSpot.shadows);
            Assert.IsTrue(flashlight.BounceFillLight.enabled);
            Assert.IsTrue(flashlight.DustMotesPresenter.IsEmitting);
            Assert.AreEqual(26, flashlight.DustMotesPresenter.CurrentMaxParticles);
            Assert.IsTrue(atmosphere.IsFogEnabled);

            // Back to Low
            lighting.ApplyQualityPreset(LightingQualityPreset.Low);
            flashlight.ApplyQualityPreset(LightingQualityPreset.Low);
            flashlight.TickFlashlight(0.016f);
            Assert.AreEqual(LightShadows.None, flashlight.SpotLight.shadows);
            Assert.IsFalse(flashlight.BounceFillLight.enabled);
            Assert.IsFalse(flashlight.DustMotesPresenter.IsEmitting);
            Assert.IsFalse(atmosphere.IsFogEnabled);

            for (int i = 0; i < 10; i++)
            {
                lighting.TickLighting(0.016f);
                flashlight.TickFlashlight(0.016f);
                atmosphere.TickTransition(0.016f);
            }
            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                lighting.TickLighting(0.016f);
                flashlight.TickFlashlight(0.016f);
                atmosphere.TickTransition(0.016f);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.AreEqual(0L, after - before);
        }
    }
}
