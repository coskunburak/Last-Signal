using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class P2_S04_BeamClampAndDust_PlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private GameObject _rigGo;
        private GameObject _cameraGo;
        private Camera _camera;
        private CoopTacticalFlashlightController _controller;

        [SetUp]
        public void SetUp()
        {
            _rigGo = new GameObject("P2_S04_PlayerRig");
            _cameraGo = new GameObject("P2_S04_PlayerCamera");
            _cameraGo.transform.SetParent(_rigGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();

            _controller = _rigGo.AddComponent<CoopTacticalFlashlightController>();
            _controller.Configure(_camera);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();

            if (_rigGo != null)
                UnityEngine.Object.DestroyImmediate(_rigGo);
        }

        [UnityTest]
        public IEnumerator SphereCastClamp_ShortensConeBeforeWallCollider_AndBoostsBounceIntensity()
        {
            yield return null;

            for (int i = 0; i < 15; i++)
                _controller.TickFlashlight(0.016f);

            float openBaselineBounce = _controller.BounceFillLight.intensity;
            Assert.Greater(_controller.LastBeamClampOutput.ClampedLengthMeters, 7.5f);

            Transform beamTransform = _controller.SpotLight.transform;
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "P2_S04_TestWall";
            wall.transform.localScale = new Vector3(4f, 4f, 1f);
            wall.transform.position = beamTransform.position + beamTransform.forward * 2.5f;
            wall.transform.rotation = beamTransform.rotation;
            _spawned.Add(wall);
            Physics.SyncTransforms();

            for (int i = 0; i < 20; i++)
                _controller.TickFlashlight(0.016f);

            Assert.Less(_controller.LastBeamClampOutput.ClampedLengthMeters, 2.1f);
            Assert.Less(_controller.VolumetricConeRenderer.transform.localScale.z, 0.35f);
            Assert.Greater(_controller.BounceFillLight.intensity, openBaselineBounce);
        }

        [UnityTest]
        public IEnumerator SphereCastClamp_IgnoresSelfPlayerColliders()
        {
            yield return null;

            Transform beamTransform = _controller.SpotLight.transform;
            GameObject selfArmor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            selfArmor.name = "P2_S04_SelfCollider";
            selfArmor.transform.SetParent(_rigGo.transform, false);
            selfArmor.transform.localScale = new Vector3(1.5f, 1.5f, 0.4f);
            selfArmor.transform.position = beamTransform.position + beamTransform.forward * 0.5f;
            Physics.SyncTransforms();

            for (int i = 0; i < 10; i++)
                _controller.TickFlashlight(0.016f);

            Assert.Greater(_controller.LastBeamClampOutput.ClampedLengthMeters, 7.5f);
        }

        [UnityTest]
        public IEnumerator DustMotesPresenter_RespectsLocalOwnership_WallClamp_Toggle_AndQualityPresets()
        {
            yield return null;

            CoopFlashlightDustMotesPresenter motes = _controller.DustMotesPresenter;
            Assert.IsNotNull(motes);

            // High preset in open air emits with maxParticles = 26
            _controller.ApplyQualityPreset(LightingQualityPreset.High);
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(motes.IsEmitting);
            Assert.AreEqual(26, motes.CurrentMaxParticles);

            // Medium preset emits with maxParticles = 14
            _controller.ApplyQualityPreset(LightingQualityPreset.Medium);
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(motes.IsEmitting);
            Assert.AreEqual(14, motes.CurrentMaxParticles);

            // Low preset stops emission
            _controller.ApplyQualityPreset(LightingQualityPreset.Low);
            _controller.TickFlashlight(0.016f);
            Assert.IsFalse(motes.IsEmitting);
            Assert.AreEqual(0, motes.CurrentMaxParticles);

            // Restore High, test toggle OFF -> ON
            _controller.ApplyQualityPreset(LightingQualityPreset.High);
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(motes.IsEmitting);

            Assert.IsTrue(_controller.TryToggle(5.0f));
            Assert.IsFalse(motes.IsEmitting);

            Assert.IsTrue(_controller.TryToggle(5.2f));
            _controller.TickFlashlight(0.016f);
            Assert.IsTrue(motes.IsEmitting);

            // Close wall (< 1.8m) suppresses dust emission
            Transform beamTransform = _controller.SpotLight.transform;
            GameObject closeWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            closeWall.name = "P2_S04_CloseWall";
            closeWall.transform.localScale = new Vector3(4f, 4f, 1f);
            closeWall.transform.position = beamTransform.position + beamTransform.forward * 1.7f;
            closeWall.transform.rotation = beamTransform.rotation;
            _spawned.Add(closeWall);
            Physics.SyncTransforms();

            for (int i = 0; i < 20; i++)
                _controller.TickFlashlight(0.016f);

            Assert.Less(_controller.LastBeamClampOutput.ClampedLengthMeters, 1.8f);
            Assert.IsFalse(motes.IsEmitting);

            UnityEngine.Object.DestroyImmediate(closeWall);
            _spawned.Clear();
            Physics.SyncTransforms();

            for (int i = 0; i < 30; i++)
                _controller.TickFlashlight(0.016f);

            Assert.Greater(_controller.LastBeamClampOutput.ClampedLengthMeters, 1.8f);
            Assert.IsTrue(motes.IsEmitting);

            // Remote player never emits dust motes
            _controller.SetRemotePlayerMode(true);
            _controller.TickFlashlight(0.016f);
            Assert.IsFalse(motes.IsEmitting);
        }

        [UnityTest]
        public IEnumerator SteadyStateClampAndDustTick_AllocatesZeroBytesPerFrame()
        {
            yield return null;

            Transform beamTransform = _controller.SpotLight.transform;
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "P2_S04_SteadyWall";
            wall.transform.localScale = new Vector3(4f, 4f, 1f);
            wall.transform.position = beamTransform.position + beamTransform.forward * 3.5f;
            wall.transform.rotation = beamTransform.rotation;
            _spawned.Add(wall);
            Physics.SyncTransforms();

            for (int i = 0; i < 10; i++)
                _controller.TickFlashlight(0.016f);

            yield return null;

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                _controller.TickFlashlight(0.016f);
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before,
                "SphereCastNonAlloc beam clamping and dust motes steady-state tick must allocate 0 B/frame.");
        }
    }
}
