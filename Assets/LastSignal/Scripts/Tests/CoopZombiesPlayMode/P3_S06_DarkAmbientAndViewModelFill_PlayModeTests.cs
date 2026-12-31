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
    public sealed class P3_S06_DarkAmbientAndViewModelFill_PlayModeTests
    {
        private GameObject _rigGo;
        private GameObject _cameraGo;
        private Camera _camera;
        private CoopViewModelCameraRig _vmRig;
        private CoopTacticalFlashlightController _controller;

        [SetUp]
        public void SetUp()
        {
            _rigGo = new GameObject("P3_S06_PlayerRig");
            _cameraGo = new GameObject("P3_S06_PlayerCamera");
            _cameraGo.transform.SetParent(_rigGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();

            _vmRig = _rigGo.AddComponent<CoopViewModelCameraRig>();
            _vmRig.Configure(_camera, 90f);

            _controller = _rigGo.AddComponent<CoopTacticalFlashlightController>();
            _controller.Configure(_camera);
        }

        [TearDown]
        public void TearDown()
        {
            if (_rigGo != null)
                UnityEngine.Object.DestroyImmediate(_rigGo);
        }

        [Test]
        public void EnclosedBunkerProfiles_DeliverDeepDarknessAndPreserveStateOrdering()
        {
            ArenaLightingProfileSpec powerOff = ArenaLightingDomain.GetProfileSpec(ArenaLightingState.PowerOff);
            ArenaLightingProfileSpec powerOn = ArenaLightingDomain.GetProfileSpec(ArenaLightingState.PowerOn);
            ArenaLightingProfileSpec blackout = ArenaLightingDomain.GetProfileSpec(ArenaLightingState.Blackout);

            Assert.LessOrEqual(powerOff.AmbientIntensity, 0.55f);
            Assert.Less(blackout.AmbientIntensity, powerOff.AmbientIntensity);
            Assert.Less(powerOff.AmbientIntensity, powerOn.AmbientIntensity);
            Assert.LessOrEqual(powerOff.PostExposure, 0.05f);
            Assert.Greater(blackout.FogDensity, powerOn.FogDensity);
            Assert.Greater(blackout.StalkerEyeEmissiveMultiplier, powerOff.StalkerEyeEmissiveMultiplier);
            Assert.Greater(powerOff.StalkerEyeEmissiveMultiplier, powerOn.StalkerEyeEmissiveMultiplier);
        }

        [UnityTest]
        public IEnumerator ViewModelFillLight_GroundsArmsInDarkness_AndReflectsWarmFlashlightBounce()
        {
            yield return null;

            Light fillLight = _vmRig.ViewModelFillLight;
            Assert.IsNotNull(fillLight);

            // Flashlight OFF -> grounded darkness rim <= 0.10
            _controller.SetEnabled(false);
            _controller.TickFlashlight(0.016f);
            Assert.LessOrEqual(fillLight.intensity, 0.10f);

            // Flashlight ON open air (proximity = 0.15) -> [0.13 .. 0.20]
            _controller.SetEnabled(true);
            _controller.SetWallProximityBounce(0.15f);
            _controller.TickFlashlight(0.016f);
            Assert.That(fillLight.intensity, Is.InRange(0.13f, 0.20f));

            // Flashlight ON close wall (proximity = 1.0) -> > 0.22 and warm tint (r > b)
            _controller.SetWallProximityBounce(1.0f);
            _controller.TickFlashlight(0.016f);
            Assert.Greater(fillLight.intensity, 0.22f);
            Assert.Greater(fillLight.color.r, fillLight.color.b);

            // Steady-state 0 B/frame GC check
            for (int i = 0; i < 10; i++)
                _controller.TickFlashlight(0.016f);
            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                _controller.TickFlashlight(0.016f);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before,
                "Dynamic ViewModel fill light bounce sync must allocate 0 B/frame.");
        }
    }
}
