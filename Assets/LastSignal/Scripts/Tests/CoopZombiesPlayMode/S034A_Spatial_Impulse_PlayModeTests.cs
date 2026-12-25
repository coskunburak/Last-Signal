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
    public sealed class S034A_Spatial_Impulse_PlayModeTests
    {
        private static readonly Vector3 VisualBaseLocalPosition = new Vector3(0f, 1.6f, 0f);

        private GameObject _directorGo;
        private GameObject _rigRootGo;
        private GameObject _cameraGo;
        private GameObject _visualRootGo;
        private CoopSpatialCameraImpulseDirector _director;
        private CoopCameraDynamicsPresenter _presenter;
        private Camera _camera;

        [SetUp]
        public void SetUp()
        {
            CoopSpatialCameraImpulseDirector.ClearAllImpulses();

            _directorGo = new GameObject("S034A_ImpulseDirector");
            _director = _directorGo.AddComponent<CoopSpatialCameraImpulseDirector>();

            _rigRootGo = new GameObject("S034A_RigRoot");
            _rigRootGo.transform.position = Vector3.zero;

            _cameraGo = new GameObject("S034A_PlayerCamera");
            _cameraGo.transform.SetParent(_rigRootGo.transform, false);
            _camera = _cameraGo.AddComponent<Camera>();
            _camera.fieldOfView = 88f;

            _visualRootGo = new GameObject("S034A_VisualCameraRoot");
            _visualRootGo.transform.SetParent(_cameraGo.transform, false);
            _visualRootGo.transform.localPosition = VisualBaseLocalPosition;
            _visualRootGo.transform.localRotation = Quaternion.identity;

            _presenter = _rigRootGo.AddComponent<CoopCameraDynamicsPresenter>();
            _presenter.Configure(null, _camera, _visualRootGo.transform, null);
        }

        [TearDown]
        public void TearDown()
        {
            CoopSpatialCameraImpulseDirector.ClearAllImpulses();
            if (_rigRootGo != null)
                UnityEngine.Object.DestroyImmediate(_rigRootGo);
            if (_directorGo != null)
                UnityEngine.Object.DestroyImmediate(_directorGo);
        }

        [UnityTest]
        public IEnumerator NearImpulse_MovesVisualCameraRoot_WithoutTouchingFov()
        {
            bool triggered = CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.FragExplosion,
                new Vector3(0f, 0f, 3f),
                Vector3.zero);
            Assert.IsTrue(triggered);

            float peakPos = 0f;
            float peakRot = 0f;
            for (int i = 0; i < 8; i++)
            {
                yield return null;
                peakPos = Mathf.Max(peakPos, _presenter.CurrentSpatialImpulsePositionOffset.magnitude);
                peakRot = Mathf.Max(peakRot, _presenter.CurrentSpatialImpulseEulerDegrees.magnitude);
            }

            Assert.Greater(peakPos, 0.0005f);
            Assert.Greater(peakRot, 0.01f);
            Assert.AreEqual(88f, _camera.fieldOfView, 0.001f);
        }

        [UnityTest]
        public IEnumerator DistanceFalloff_NearExceedsMid_AndBeyondMaxRadiusIsZero()
        {
            Assert.IsTrue(CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.FragExplosion,
                new Vector3(0f, 0f, 2f),
                Vector3.zero));

            float nearPeak = 0f;
            for (int i = 0; i < 8; i++)
            {
                yield return null;
                nearPeak = Mathf.Max(nearPeak, _presenter.CurrentSpatialImpulsePositionOffset.magnitude);
            }

            CoopSpatialCameraImpulseDirector.ClearAllImpulses();
            yield return null;

            Assert.IsTrue(CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.FragExplosion,
                new Vector3(0f, 0f, 16f),
                Vector3.zero));

            float midPeak = 0f;
            for (int i = 0; i < 8; i++)
            {
                yield return null;
                midPeak = Mathf.Max(midPeak, _presenter.CurrentSpatialImpulsePositionOffset.magnitude);
            }

            CoopSpatialCameraImpulseDirector.ClearAllImpulses();
            yield return null;

            bool farTriggered = CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.FragExplosion,
                new Vector3(0f, 0f, 32f),
                Vector3.zero);
            Assert.IsFalse(farTriggered);

            float farPeak = 0f;
            for (int i = 0; i < 4; i++)
            {
                yield return null;
                farPeak = Mathf.Max(farPeak, _presenter.CurrentSpatialImpulsePositionOffset.magnitude);
            }

            Assert.Greater(nearPeak, midPeak);
            Assert.Greater(midPeak, 0f);
            Assert.AreEqual(0f, farPeak, 0.00001f);
        }

        [UnityTest]
        public IEnumerator SoftClampCeiling_EnforcedUnderSimultaneousStackedImpulses()
        {
            Vector3 nearPos = new Vector3(0.25f, 0f, 0.5f);
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.FragExplosion, nearPos, Vector3.one);
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.MolotovIgnition, nearPos, Vector3.one);
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.SignalHuskRoar, nearPos, Vector3.one);
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.HowlerScream, nearPos, Vector3.one);
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.ZombieHeavyHit, nearPos, Vector3.one);
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.ExfilArrivalRumble, nearPos, Vector3.one);

            float maxObservedPos = 0f;
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                Vector3 posOffset = _presenter.CurrentSpatialImpulsePositionOffset;
                Vector3 rotOffset = _presenter.CurrentSpatialImpulseEulerDegrees;

                maxObservedPos = Mathf.Max(maxObservedPos, posOffset.magnitude);
                Assert.LessOrEqual(posOffset.magnitude, SpatialTraumaImpulseDomain.MaxPositionOffsetMeters + 0.0001f);
                Assert.LessOrEqual(Mathf.Abs(rotOffset.x), SpatialTraumaImpulseDomain.MaxRotationDegrees + 0.001f);
                Assert.LessOrEqual(Mathf.Abs(rotOffset.y), SpatialTraumaImpulseDomain.MaxRotationDegrees + 0.001f);
                Assert.LessOrEqual(Mathf.Abs(rotOffset.z), SpatialTraumaImpulseDomain.MaxRotationDegrees + 0.001f);
            }

            Assert.Greater(maxObservedPos, 0.001f);
        }

        [UnityTest]
        public IEnumerator OnDisable_ClearsActiveImpulsesImmediately()
        {
            Assert.IsTrue(CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.FragExplosion,
                new Vector3(0f, 0f, 2f),
                Vector3.zero));

            bool observedActive = false;
            for (int i = 0; i < 4; i++)
            {
                yield return null;
                if (_presenter.CurrentSpatialImpulsePositionOffset.sqrMagnitude > 0.0000001f)
                {
                    observedActive = true;
                    break;
                }
            }
            Assert.IsTrue(observedActive);

            _director.enabled = false;
            yield return null;

            Assert.AreEqual(Vector3.zero, _presenter.CurrentSpatialImpulsePositionOffset);
            Assert.AreEqual(Vector3.zero, _presenter.CurrentSpatialImpulseEulerDegrees);
            Assert.AreEqual(VisualBaseLocalPosition, _visualRootGo.transform.localPosition);
        }

        [UnityTest]
        public IEnumerator ReducedMotionZero_MutesSpatialImpulseOffset()
        {
            _presenter.SetCameraMotionScale(0f);
            bool triggered = CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.FragExplosion,
                new Vector3(0f, 0f, 2f),
                Vector3.zero);
            Assert.IsFalse(triggered);

            for (int i = 0; i < 4; i++)
            {
                yield return null;
                Assert.AreEqual(Vector3.zero, _presenter.CurrentSpatialImpulsePositionOffset);
                Assert.AreEqual(Vector3.zero, _presenter.CurrentSpatialImpulseEulerDegrees);
            }
        }

        [UnityTest]
        public IEnumerator SteadyStateSampling_AllocatesZeroBytesPerFrame()
        {
            CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.FragExplosion,
                new Vector3(0f, 0f, 4f),
                Vector3.zero);

            for (int i = 0; i < 10; i++)
                yield return null;

            CoopSpatialCameraImpulseDirector.TryTrigger(
                SpatialImpulseKind.SignalHuskRoar,
                new Vector3(0f, 0f, 5f),
                Vector3.zero);
            yield return null;

            long beforeBytes = GC.GetTotalMemory(false);
            for (int i = 0; i < 30; i++)
                _presenter.TickDynamics(0.016f);
            long afterBytes = GC.GetTotalMemory(false);

            Assert.AreEqual(0L, afterBytes - beforeBytes);
        }
    }
}
