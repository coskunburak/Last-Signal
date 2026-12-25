using System;
using System.Collections;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S034D_Volumetric_Flashlight_PlayModeTests
    {
        private GameObject _rigGo;
        private GameObject _cameraGo;
        private Camera _camera;
        private CoopTacticalFlashlightController _controller;

        private GameObject _volumeGo;
        private Volume _volume;
        private VolumeProfile _runtimeProfile;
        private CoopVolumetricAtmosphereDirector _atmosphereDirector;

        [SetUp]
        public void SetUp()
        {
            _rigGo = new GameObject("S034D_PlayerRig");
            _cameraGo = new GameObject("S034D_PlayerCamera");
            _cameraGo.transform.SetParent(_rigGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();

            _controller = _rigGo.AddComponent<CoopTacticalFlashlightController>();
            _controller.Configure(_camera);

            _volumeGo = new GameObject("S034D_AtmosphereVolume");
            _volume = _volumeGo.AddComponent<Volume>();
            _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            _volume.sharedProfile = _runtimeProfile;
            _atmosphereDirector = _volumeGo.AddComponent<CoopVolumetricAtmosphereDirector>();
            _atmosphereDirector.ConfigureVolume(_volume, ensureFogOverride: true);
        }

        [TearDown]
        public void TearDown()
        {
            if (_rigGo != null)
                UnityEngine.Object.DestroyImmediate(_rigGo);
            if (_volumeGo != null)
                UnityEngine.Object.DestroyImmediate(_volumeGo);
            if (_runtimeProfile != null)
                UnityEngine.Object.DestroyImmediate(_runtimeProfile);
        }

        [UnityTest]
        public IEnumerator Controller_CreatesSpotLight_ProceduralCookie_AndVolumetricAdditionalLight()
        {
            yield return null;

            Light spot = _controller.SpotLight;
            Assert.IsNotNull(spot);
            Assert.AreEqual(LightType.Spot, spot.type);
            Assert.AreEqual(LightShadows.Soft, spot.shadows);
            Assert.IsNotNull(spot.cookie);
            Assert.AreEqual(CoopFlashlightCookieFactory.CookieResolution, spot.cookie.width);
            Assert.AreEqual(CoopFlashlightCookieFactory.CookieResolution, spot.cookie.height);
            Assert.AreEqual(TextureWrapMode.Clamp, spot.cookie.wrapMode);
            Assert.AreEqual(FilterMode.Bilinear, spot.cookie.filterMode);
            Assert.IsTrue(_controller.HasVolumetricAdditionalLight);
            Assert.IsNotNull(spot.GetComponent("VolumetricAdditionalLight"));
            Assert.AreEqual(0f, CoopFlashlightCookieFactory.EvaluateRadialIntensity(0.97f), 0.0001f);
            Assert.That(spot.range, Is.InRange(28f, 32f));
            Assert.That(spot.spotAngle, Is.InRange(58f, 65f));
            Assert.That(spot.innerSpotAngle, Is.InRange(22f, 26f));
            int vmMask = 1 << CoopViewModelCameraSetup.ResolveViewModelLayer();
            Assert.AreEqual(0, spot.cullingMask & vmMask, "Flashlight must exclude ViewModel layer to prevent point-blank arm blowout.");
            Assert.IsTrue(_controller.HasVolumetricConeRenderer);
            Assert.IsNotNull(_controller.VolumetricConeRenderer);
            Assert.AreEqual(0, _controller.VolumetricConeRenderer.gameObject.layer);
        }

        [UnityTest]
        public IEnumerator Controller_ToggleAndAdsFocus_UpdateBeamParameters()
        {
            yield return null;

            Assert.IsTrue(_controller.IsOn);
            Assert.IsTrue(_controller.SpotLight.enabled);

            _controller.SetAdsOverride(0f);
            _controller.TickFlashlight(0.016f);
            float hipAngle = _controller.SpotLight.spotAngle;
            float hipRange = _controller.SpotLight.range;
            float hipIntensity = _controller.SpotLight.intensity;

            _controller.SetAdsOverride(1f);
            _controller.TickFlashlight(0.016f);
            float adsAngle = _controller.SpotLight.spotAngle;
            float adsRange = _controller.SpotLight.range;
            float adsIntensity = _controller.SpotLight.intensity;

            Assert.Less(adsAngle, hipAngle);
            Assert.Greater(adsRange, hipRange);
            Assert.Greater(adsIntensity, hipIntensity);

            Assert.IsTrue(_controller.TryToggle(1.0f));
            Assert.IsFalse(_controller.IsOn);
            Assert.IsFalse(_controller.SpotLight.enabled);
            Assert.AreEqual(0f, _controller.VolumetricScattering, 0.0001f);

            Assert.IsFalse(_controller.TryToggle(1.05f));
            Assert.IsTrue(_controller.TryToggle(1.20f));
            Assert.IsTrue(_controller.IsOn);
            Assert.IsTrue(_controller.SpotLight.enabled);
        }

        [UnityTest]
        public IEnumerator Controller_FaultFlicker_AndAccessibilityClamp_ModulateIntensity()
        {
            yield return null;

            _controller.SetAdsOverride(0f);
            _controller.TickFlashlight(0.016f);
            float baselineIntensity = _controller.SpotLight.intensity;

            _controller.DisableFlickerAccessibility = false;
            _controller.TriggerFault(FlashlightFaultKind.MeleeHitJolt, simTime: 2.0f);
            _controller.TickFlashlight(0.036f);
            float dipIntensity = _controller.SpotLight.intensity;
            Assert.Less(dipIntensity, baselineIntensity * 0.40f);

            _controller.TickFlashlight(0.20f);
            Assert.AreEqual(baselineIntensity, _controller.SpotLight.intensity, 0.1f);

            _controller.DisableFlickerAccessibility = true;
            _controller.TriggerFault(FlashlightFaultKind.PowerOutagePulse, simTime: 3.0f);
            _controller.TickFlashlight(0.35f);
            Assert.GreaterOrEqual(_controller.LastOutput.IntensityMultiplier, 0.85f);
            Assert.GreaterOrEqual(_controller.SpotLight.intensity, baselineIntensity * 0.85f - 0.01f);
        }

        [UnityTest]
        public IEnumerator Controller_AngularLag_SmoothlyTracksCameraRotationAndOffset()
        {
            yield return null;

            _controller.TickFlashlight(0.016f);
            _cameraGo.transform.rotation = Quaternion.Euler(0f, 60f, 0f);
            _controller.TickFlashlight(0.016f);

            float angleAfterOneStep = Quaternion.Angle(_controller.SpotLight.transform.rotation, _cameraGo.transform.rotation);
            Assert.Greater(angleAfterOneStep, 5f);
            Assert.Less(angleAfterOneStep, 60f);

            for (int i = 0; i < 40; i++)
                _controller.TickFlashlight(0.016f);

            float settledAngle = Quaternion.Angle(_controller.SpotLight.transform.rotation, _cameraGo.transform.rotation);
            Assert.Less(settledAngle, 0.5f);

            Vector3 expectedWorldPos = _cameraGo.transform.TransformPoint(CoopTacticalFlashlightController.WeaponRailCameraOffset);
            Assert.Less(Vector3.Distance(_controller.SpotLight.transform.position, expectedWorldPos), 0.001f);
        }

        [UnityTest]
        public IEnumerator Controller_OnDestroy_DestroysProceduralCookieCleanly()
        {
            yield return null;

            Texture2D cookie = _controller.CookieTexture;
            Assert.IsNotNull(cookie);
            Assert.IsTrue(cookie != null);

            UnityEngine.Object.DestroyImmediate(_rigGo);
            _rigGo = null;
            yield return null;

            Assert.IsTrue(cookie == null);
        }

        [UnityTest]
        public IEnumerator AtmosphereDirector_AppliesMoods_Transitions_AndQualityTiers()
        {
            yield return null;

            Assert.IsTrue(_atmosphereDirector.HasCachedFogComponent);

            _atmosphereDirector.ApplyArenaMood(ArenaFogMood.BlackwaterClinic, 0f);
            Assert.AreEqual(ArenaFogMood.BlackwaterClinic, _atmosphereDirector.ActiveMood);
            Assert.AreEqual(0.030f, _atmosphereDirector.CurrentDensity, 0.0001f);
            Assert.AreEqual(42f, _atmosphereDirector.CurrentMaxDistance, 0.01f);

            _atmosphereDirector.ApplyArenaMood(ArenaFogMood.PineRidgeForest, 1.0f);
            Assert.IsTrue(_atmosphereDirector.IsTransitioning);
            _atmosphereDirector.TickTransition(0.5f);
            Assert.Greater(_atmosphereDirector.CurrentMaxDistance, 42f);
            Assert.Less(_atmosphereDirector.CurrentMaxDistance, 60f);

            _atmosphereDirector.TickTransition(0.6f);
            Assert.IsFalse(_atmosphereDirector.IsTransitioning);
            Assert.AreEqual(60f, _atmosphereDirector.CurrentMaxDistance, 0.01f);

            _atmosphereDirector.SetQualityTier(1);
            Assert.IsTrue(_atmosphereDirector.IsFogEnabled);
            Assert.LessOrEqual(_atmosphereDirector.CurrentMaxDistance, 45f);

            _atmosphereDirector.SetQualityTier(0);
            Assert.IsFalse(_atmosphereDirector.IsFogEnabled);
        }

        [UnityTest]
        public IEnumerator SteadyStateTick_AllocatesZeroBytesPerFrame()
        {
            yield return null;

            _controller.SetAdsOverride(0.5f);
            for (int i = 0; i < 10; i++)
            {
                _controller.TickFlashlight(0.016f);
                _atmosphereDirector.TickTransition(0.016f);
            }
            yield return null;

            long beforeBytes = GC.GetTotalMemory(false);
            for (int i = 0; i < 60; i++)
            {
                _controller.TickFlashlight(0.016f);
                _atmosphereDirector.TickTransition(0.016f);
            }
            long afterBytes = GC.GetTotalMemory(false);

            Assert.AreEqual(0L, afterBytes - beforeBytes);
        }

        [UnityTest]
        public IEnumerator Controller_TickFlashlight_SteadyStateAllocatesZeroBytes()
        {
            yield return null;

            for (int i = 0; i < 10; i++)
                _controller.TickFlashlight(1f / 60f);

            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                _controller.TickFlashlight(1f / 60f);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before, "Volumetric cone and flashlight steady-state tick must allocate 0 B/frame.");
        }
    }
}
