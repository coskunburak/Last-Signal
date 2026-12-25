using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopPhysicalCrosshairPlayModeTests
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
        public IEnumerator MuzzleRotation_DisplacesHudCrosshairWithinDeadzoneAndStaticCenterLocksToZero()
        {
            (CoopPhysicalCrosshairController ctrl, Transform muzzle, RectTransform root, CanvasGroup cg, _, _) =
                CreateCrosshairHarness();

            yield return null;

            // Rotate muzzle right by 8 degrees -> crosshair shifts right cleanly within deadzone
            muzzle.localRotation = Quaternion.Euler(0f, 8f, 0f);
            ctrl.SetLocomotionAndAdsState(adsAlpha: 0f, normalizedMoveSpeed: 0f, isGrounded: true);
            for (int i = 0; i < 45; i++)
                ctrl.TickProjection(1f / 60f);

            Assert.That(ctrl.CurrentScreenOffsetNormalized.x, Is.GreaterThan(0.01f));
            Assert.That(ctrl.CurrentScreenOffsetNormalized.magnitude, Is.LessThanOrEqualTo(0.045f));
            Assert.That(root.anchoredPosition.x, Is.GreaterThan(15f));
            Assert.That(cg.alpha, Is.EqualTo(1f).Within(0.01f));

            // Static center mode locks anchoredPosition immediately to (0, 0)
            ctrl.SetStaticCenterMode(true);
            Assert.That(root.anchoredPosition.x, Is.EqualTo(0f).Within(0.001f));
            Assert.That(root.anchoredPosition.y, Is.EqualTo(0f).Within(0.001f));

            // Disable static center and engage ADS -> offset collapses to (0, 0) and alpha fades to 0
            ctrl.SetStaticCenterMode(false);
            ctrl.SetLocomotionAndAdsState(adsAlpha: 1f, normalizedMoveSpeed: 0f, isGrounded: true);
            for (int i = 0; i < 45; i++)
                ctrl.TickProjection(1f / 60f);

            Assert.That(root.anchoredPosition.magnitude, Is.LessThan(0.5f));
            Assert.That(cg.alpha, Is.EqualTo(0f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator PhysicalCrosshairAndGaitDriver_AllocateZeroBytesInSteadyState()
        {
            (CoopPhysicalCrosshairController ctrl, Transform muzzle, _, _, _, Camera cam) =
                CreateCrosshairHarness();

            var gaitHost = new GameObject("GaitHost");
            _spawned.Add(gaitHost);
            var gait = gaitHost.AddComponent<CoopGaitCadenceDriver>();
            var camBobPivot = new GameObject("CameraBobPivot");
            camBobPivot.transform.SetParent(cam.transform.parent, false);
            var camBob = camBobPivot.AddComponent<CoopFirstPersonCameraBob>();
            camBob.Configure(camBobPivot.transform, gait);

            yield return null;

            // Warmup all branches
            muzzle.localRotation = Quaternion.Euler(2f, -3f, 0f);
            ctrl.AddFireSpreadImpulse(6f);
            GaitStepOutput warmOut = gait.StepGait(new Vector3(0f, 0f, 4.2f), Vector3.forward, Vector3.right, true, false, false, 0f, 1f / 60f);
            camBob.ApplyGaitStepOutput(in warmOut);
            camBob.TickCameraBob(1f / 60f);
            ctrl.SetLocomotionAndAdsState(0f, warmOut.NormalizedSpreadContribution, true);
            ctrl.TickProjection(1f / 60f);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                GaitStepOutput stepOut = gait.StepGait(new Vector3(1.2f, 0f, 4.0f), Vector3.forward, Vector3.right, true, false, false, 0f, 1f / 60f);
                camBob.ApplyGaitStepOutput(in stepOut);
                camBob.TickCameraBob(1f / 60f);
                ctrl.SetLocomotionAndAdsState(0f, stepOut.NormalizedSpreadContribution, true);
                ctrl.TickProjection(1f / 60f);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L),
                "CoopGaitCadenceDriver, CoopFirstPersonCameraBob, and CoopPhysicalCrosshairController must allocate 0 B/frame in steady state.");
        }

        [UnityTest]
        public IEnumerator CameraBob_ReducedCameraShakeScalesTo25PercentAndTeardownIsClean()
        {
            var parent = new GameObject("LookRoot");
            _spawned.Add(parent);
            parent.transform.localRotation = Quaternion.Euler(15f, 45f, 0f);

            var bobPivot = new GameObject("HeadBobPivot");
            bobPivot.transform.SetParent(parent.transform, false);
            var bob = bobPivot.AddComponent<CoopFirstPersonCameraBob>();
            bob.Configure(bobPivot.transform);

            yield return null;

            var gaitOut = new GaitStepOutput
            {
                CameraVerticalOffset = -0.032f,
                CameraLateralOffset = 0.018f,
                CameraPitchOffsetDeg = 0.55f,
                CameraRotOffsetDeg = new Float3(0.55f, 0f, 0.78f),
                NormalizedSpreadContribution = 1.0f
            };
            bob.ApplyGaitStepOutput(in gaitOut);
            for (int i = 0; i < 30; i++)
                bob.TickCameraBob(1f / 60f);

            float fullY = Mathf.Abs(bob.CurrentVerticalOffset);
            float fullRoll = Mathf.Abs(bob.CurrentRollDegrees);
            Assert.That(fullY, Is.GreaterThan(0.02f));
            Assert.That(fullRoll, Is.GreaterThan(0.4f));
            Assert.That(parent.transform.localRotation.eulerAngles.y, Is.EqualTo(45f).Within(0.01f),
                "CameraBob must never mutate parent yaw/pitch look transform.");

            bob.SetReducedCameraShake(true);
            for (int i = 0; i < 45; i++)
                bob.TickCameraBob(1f / 60f);

            float reducedY = Mathf.Abs(bob.CurrentVerticalOffset);
            float reducedRoll = Mathf.Abs(bob.CurrentRollDegrees);
            Assert.That(reducedY, Is.EqualTo(fullY * CoopFirstPersonCameraBob.ReducedCameraShakeScale).Within(0.002f));
            Assert.That(reducedRoll, Is.EqualTo(fullRoll * CoopFirstPersonCameraBob.ReducedCameraShakeScale).Within(0.06f));
            Assert.That(reducedY, Is.GreaterThan(0.004f), "25% reduced motion must remain subtly readable.");

            // Teardown via OnDisable executes cleanly with zero exceptions
            bobPivot.SetActive(false);
            Assert.That(bobPivot.transform.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(bobPivot.transform.localRotation, Is.EqualTo(Quaternion.identity));
        }

        [UnityTest]
        public IEnumerator WeaponMotionProfiles_M9AndM870_HaveCalibratedSChar05Values()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            ViewModelMotionProfile m9 = catalog.GetViewModelMotionProfile(new WeaponId("wpn_m9_9mm"));
            ViewModelMotionProfile m870 = catalog.GetViewModelMotionProfile(new WeaponId("wpn_m870_pump"));

            Assert.That(m9, Is.Not.Null);
            Assert.That(m870, Is.Not.Null);
            Assert.That(m870.name, Is.EqualTo("VMP_M870_Pump"));

            Assert.That(m9.CrosshairDeadzoneRadiusNorm, Is.EqualTo(0.040f).Within(0.001f));
            Assert.That(m870.CrosshairDeadzoneRadiusNorm, Is.EqualTo(0.052f).Within(0.001f));
            Assert.That(m9.StrideLengthWalk, Is.GreaterThanOrEqualTo(2.20f));
            Assert.That(m870.StrideLengthWalk, Is.GreaterThanOrEqualTo(2.20f));
            Assert.That(m870.GaitWeaponBobAmpX, Is.GreaterThan(m9.GaitWeaponBobAmpX));
            Assert.That(m870.GaitWeaponSpringFrequencyHz, Is.LessThan(m9.GaitWeaponSpringFrequencyHz));
            Assert.That(m870.GaitWeaponPhaseLagCycles, Is.GreaterThan(m9.GaitWeaponPhaseLagCycles));
            Assert.That(Mathf.Abs(m870.HeelStrikeImpulsePos.y), Is.GreaterThan(Mathf.Abs(m9.HeelStrikeImpulsePos.y)));
            Assert.That(m870.MuzzleAimWeight, Is.EqualTo(0.90f).Within(0.001f));
#endif
            yield return null;
        }

        private (
            CoopPhysicalCrosshairController ctrl,
            Transform muzzle,
            RectTransform root,
            CanvasGroup cg,
            Transform[] bars,
            Camera cam) CreateCrosshairHarness()
        {
            var rig = new GameObject("CrosshairRig");
            _spawned.Add(rig);

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(rig.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 90f;

            var muzzleGo = new GameObject("Muzzle");
            muzzleGo.transform.SetParent(camGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0.15f, -0.14f, 0.45f);

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            canvasGo.transform.SetParent(rig.transform, false);
            var canvasRt = (RectTransform)canvasGo.transform;
            canvasRt.sizeDelta = new Vector2(1920f, 1080f);

            var rootGo = new GameObject("PhysicalCrosshairRoot", typeof(RectTransform), typeof(CanvasGroup));
            rootGo.transform.SetParent(canvasGo.transform, false);
            var rootRt = (RectTransform)rootGo.transform;
            var cg = rootGo.GetComponent<CanvasGroup>();

            RectTransform MakeBar(string name)
            {
                var go = new GameObject(name, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(rootGo.transform, false);
                return (RectTransform)go.transform;
            }

            var top = MakeBar("Top");
            var bot = MakeBar("Bottom");
            var left = MakeBar("Left");
            var right = MakeBar("Right");

            var ctrl = rig.AddComponent<CoopPhysicalCrosshairController>();
            ctrl.ConfigureCamera(cam);
            ctrl.ConfigureHudWidgets(rootRt, cg, top, bot, left, right, canvasRt);
            ctrl.SetWeaponMuzzle(muzzleGo.transform, null);

            return (ctrl, muzzleGo.transform, rootRt, cg, new Transform[] { top, bot, left, right }, cam);
        }
    }
}
