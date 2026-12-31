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
    public sealed class P1_S02_FlashlightDynamics_PlayModeTests
    {
        private GameObject _rigGo;
        private GameObject _cameraGo;
        private Camera _camera;
        private GameObject _fpSocket;
        private GameObject _tpSocket;
        private CoopTacticalFlashlightController _controller;
        private CoopDualRigFlashlightRouter _router;

        [SetUp]
        public void SetUp()
        {
            _rigGo = new GameObject("P1_S02_PlayerRig");
            _cameraGo = new GameObject("P1_S02_PlayerCamera");
            _cameraGo.transform.SetParent(_rigGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();

            _fpSocket = new GameObject("FP_FlashlightSocket");
            _fpSocket.transform.SetParent(_cameraGo.transform, false);

            _tpSocket = new GameObject("TP_FlashlightSocket");
            _tpSocket.transform.SetParent(_rigGo.transform, false);

            _controller = _rigGo.AddComponent<CoopTacticalFlashlightController>();
            _controller.Configure(_camera);

            _router = _rigGo.AddComponent<CoopDualRigFlashlightRouter>();
            _router.Configure(_controller, _controller.SpotLight, _fpSocket.transform, _tpSocket.transform);
        }

        [TearDown]
        public void TearDown()
        {
            if (_rigGo != null)
                UnityEngine.Object.DestroyImmediate(_rigGo);
        }

        [UnityTest]
        public IEnumerator RoutedExternalSocket_PreservesAngularLag_AndClampsExtreme90DegreeFlick()
        {
            var fpPlan = new DualRigVisibilityPlan(
                fpRigActive: true,
                fpShadowPolicy: RigShadowPolicy.Off,
                tpRigActive: true,
                tpUseLocalHiddenLayer: true,
                tpShadowPolicy: RigShadowPolicy.ShadowsOnly,
                activeFlashlightSource: FlashlightSocketSource.FirstPersonMuzzle,
                fpConeMeshActive: true,
                tpConeMeshActive: false);

            _router.ApplyVisibilityPlan(in fpPlan, isFlashlightEnabled: true);
            yield return null;

            _controller.SetAdsOverride(0f);
            _fpSocket.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            _controller.TickFlashlight(0.016f);
            _router.TickRouterImmediate();

            float angleDiff = Quaternion.Angle(_controller.SpotLight.transform.rotation, _fpSocket.transform.rotation);
            Assert.Greater(angleDiff, 0.5f, "Routed flashlight must lag behind sudden 90-degree socket flick.");
            Assert.LessOrEqual(
                angleDiff,
                TacticalFlashlightDynamicsState.HipMaxDeviationDegrees + 0.5f,
                "Extreme flick lag must clamp within HipMaxDeviationDegrees.");

            for (int i = 0; i < 35; i++)
            {
                _controller.TickFlashlight(0.016f);
                _router.TickRouterImmediate();
            }

            float settledDiff = Quaternion.Angle(_controller.SpotLight.transform.rotation, _fpSocket.transform.rotation);
            Assert.Less(settledDiff, 0.5f, "Routed flashlight must converge onto target socket within 35 ticks.");
        }

        [UnityTest]
        public IEnumerator DualRigRouter_ModeSwitch_SnapsImmediatelyWithoutSweeping()
        {
            var fpPlan = new DualRigVisibilityPlan(
                fpRigActive: true,
                fpShadowPolicy: RigShadowPolicy.Off,
                tpRigActive: true,
                tpUseLocalHiddenLayer: true,
                tpShadowPolicy: RigShadowPolicy.ShadowsOnly,
                activeFlashlightSource: FlashlightSocketSource.FirstPersonMuzzle,
                fpConeMeshActive: true,
                tpConeMeshActive: false);

            _fpSocket.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
            _router.ApplyVisibilityPlan(in fpPlan, isFlashlightEnabled: true);
            yield return null;

            _tpSocket.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            var tpPlan = new DualRigVisibilityPlan(
                fpRigActive: false,
                fpShadowPolicy: RigShadowPolicy.Off,
                tpRigActive: true,
                tpUseLocalHiddenLayer: false,
                tpShadowPolicy: RigShadowPolicy.On,
                activeFlashlightSource: FlashlightSocketSource.ThirdPersonWeaponMuzzle,
                fpConeMeshActive: false,
                tpConeMeshActive: true);

            _router.ApplyVisibilityPlan(in tpPlan, isFlashlightEnabled: true);

            float angleOnSwitch = Quaternion.Angle(_controller.SpotLight.transform.rotation, _tpSocket.transform.rotation);
            Assert.Less(angleOnSwitch, 1.0f, "Switching FP<->TP socket must snap immediately without sweeping across screen.");
        }

        [UnityTest]
        public IEnumerator SteadyStateRoutedTick_WithLagAndSway_AllocatesZeroBytesPerFrame()
        {
            var fpPlan = new DualRigVisibilityPlan(
                fpRigActive: true,
                fpShadowPolicy: RigShadowPolicy.Off,
                tpRigActive: true,
                tpUseLocalHiddenLayer: true,
                tpShadowPolicy: RigShadowPolicy.ShadowsOnly,
                activeFlashlightSource: FlashlightSocketSource.FirstPersonMuzzle,
                fpConeMeshActive: true,
                tpConeMeshActive: false);

            _router.ApplyVisibilityPlan(in fpPlan, isFlashlightEnabled: true);
            yield return null;

            for (int i = 0; i < 10; i++)
            {
                _controller.TickFlashlight(0.016f);
                _router.TickRouterImmediate();
            }

            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                _controller.TickFlashlight(0.016f);
                _router.TickRouterImmediate();
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before,
                "Routed flashlight lag + micro-sway steady-state tick must allocate 0 B/frame.");
        }
    }
}
