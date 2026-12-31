using System;
using System.Collections;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class P1_S01_FlashlightOptics_PlayModeTests
    {
        private GameObject _rigGo;
        private GameObject _cameraGo;
        private Camera _camera;
        private CoopTacticalFlashlightController _controller;

        [SetUp]
        public void SetUp()
        {
            _rigGo = new GameObject("P1_S01_PlayerRig");
            _cameraGo = new GameObject("P1_S01_PlayerCamera");
            _cameraGo.transform.SetParent(_rigGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();

            _controller = _rigGo.AddComponent<CoopTacticalFlashlightController>();
            _controller.Configure(_camera);
        }

        [TearDown]
        public void TearDown()
        {
            if (_rigGo != null)
                UnityEngine.Object.DestroyImmediate(_rigGo);
        }

        [UnityTest]
        public IEnumerator BounceFillLight_IsNonShadowPointLight_ExcludesViewModel_AndPreservesSingleSpotLightInvariant()
        {
            yield return null;

            Light bounce = _controller.BounceFillLight;
            Assert.IsNotNull(bounce);
            Assert.AreEqual(LightType.Point, bounce.type);
            Assert.AreEqual(LightShadows.None, bounce.shadows);

            int legacyVmMask = 1 << CoopViewModelCameraSetup.ResolveViewModelLayer();
            Assert.AreEqual(0, bounce.cullingMask & legacyVmMask,
                "Bounce fill light must exclude the legacy ViewModel layer.");

            if (CoopDualRigLayers.FpViewModelLayer >= 0)
            {
                Assert.AreEqual(0, bounce.cullingMask & CoopDualRigLayers.FpViewModelMask,
                    "Bounce fill light must exclude FP_ViewModel layer.");
            }

            Assert.IsNull(bounce.GetComponent("VolumetricAdditionalLight"),
                "Bounce fill PointLight must not carry VolumetricAdditionalLight.");

            Light[] allLights = _rigGo.GetComponentsInChildren<Light>(true);
            int spotLightCount = 0;
            for (int i = 0; i < allLights.Length; i++)
            {
                if (allLights[i] != null && allLights[i].type == LightType.Spot)
                    spotLightCount++;
            }

            Assert.AreEqual(1, spotLightCount,
                "Player rig must maintain strictly one SpotLight.");
        }

        [UnityTest]
        public IEnumerator BounceFillLight_RespondsToWallProximity_Ads_Toggle_FaultFlicker_AndQualityPresets()
        {
            yield return null;

            Light bounce = _controller.BounceFillLight;
            Light spot = _controller.SpotLight;
            Assert.IsNotNull(bounce);
            Assert.IsNotNull(spot);

            // Wall proximity scaling & NaN fallback
            _controller.SetAdsOverride(0f);
            _controller.SetWallProximityBounce(0f);
            _controller.TickFlashlight(0.016f);
            float farBounceIntensity = bounce.intensity;

            _controller.SetWallProximityBounce(1f, 0.30f);
            _controller.TickFlashlight(0.016f);
            float nearBounceIntensity = bounce.intensity;
            Assert.Greater(nearBounceIntensity, farBounceIntensity);

            _controller.SetWallProximityBounce(float.NaN, float.NaN);
            Assert.AreEqual(0.25f, _controller.WallProximityBounceFactor, 0.0001f);

            // ADS tightening vs hip at equal proximity
            _controller.SetWallProximityBounce(0.5f);
            _controller.SetAdsOverride(0f);
            _controller.TickFlashlight(0.016f);
            float hipBounceIntensity = bounce.intensity;

            _controller.SetAdsOverride(1f);
            _controller.TickFlashlight(0.016f);
            float adsBounceIntensity = bounce.intensity;
            Assert.Less(adsBounceIntensity, hipBounceIntensity);

            // Fault flicker coupling and recovery
            _controller.SetAdsOverride(0f);
            _controller.TickFlashlight(0.016f);
            float baselineBounce = bounce.intensity;

            _controller.DisableFlickerAccessibility = false;
            _controller.TriggerFault(FlashlightFaultKind.MeleeHitJolt, simTime: 2.0f);
            _controller.TickFlashlight(0.036f);
            Assert.Less(bounce.intensity, baselineBounce * 0.40f);

            _controller.TickFlashlight(0.20f);
            Assert.AreEqual(baselineBounce, bounce.intensity, 0.05f);

            // Toggle off/on
            Assert.IsTrue(_controller.TryToggle(5.0f));
            Assert.IsFalse(spot.enabled);
            Assert.IsFalse(bounce.enabled);

            Assert.IsTrue(_controller.TryToggle(5.2f));
            Assert.IsTrue(spot.enabled);
            Assert.IsTrue(bounce.enabled);

            // Quality presets: Low disables bounce while keeping SpotLight enabled
            _controller.ApplyQualityPreset(LightingQualityPreset.Low);
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(spot.enabled);
            Assert.IsFalse(bounce.enabled);

            _controller.ApplyQualityPreset(LightingQualityPreset.High);
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(spot.enabled);
            Assert.IsTrue(bounce.enabled);

            // Remote suppression disables bounce while keeping SpotLight enabled
            _controller.SetBounceFillSuppressed(true);
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(spot.enabled);
            Assert.IsFalse(bounce.enabled);

            _controller.SetBounceFillSuppressed(false);
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(bounce.enabled);
        }

        [UnityTest]
        public IEnumerator SteadyStateTick_With512CookieAndBounceLight_AllocatesZeroBytesPerFrame()
        {
            yield return null;

            for (int i = 0; i < 10; i++)
            {
                _controller.SetWallProximityBounce(0.4f, 0.5f);
                _controller.TickFlashlight(0.016f);
            }

            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                _controller.SetWallProximityBounce(0.4f, 0.5f);
                _controller.TickFlashlight(0.016f);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before,
                "512 cookie + bounce PointLight steady-state tick must allocate 0 B/frame.");
        }
    }
}
