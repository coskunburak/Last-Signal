using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopHeadBobPlayModeTests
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
        public IEnumerator IsolatedHeadBobPivot_WalkActivelyMovesPivot_AndMouseLookNeverOverwrites()
        {
            var playerGo = new GameObject("HeadBobTestPlayer");
            _spawned.Add(playerGo);
            playerGo.AddComponent<CharacterController>();

            var visualRoot = new GameObject("VisualCameraRoot");
            visualRoot.transform.SetParent(playerGo.transform, false);

            var mainCamGo = new GameObject("Main Camera");
            mainCamGo.transform.SetParent(visualRoot.transform, false);
            mainCamGo.transform.localPosition = new Vector3(0f, CoopPlayerController.StandingEyeHeightMeters, 0f);
            var mainCam = mainCamGo.AddComponent<Camera>();

            var vmRig = playerGo.AddComponent<CoopViewModelCameraRig>();
            vmRig.Configure(mainCam, 90f);

            var gaitDriver = playerGo.AddComponent<CoopGaitCadenceDriver>();
            var ctrl = playerGo.AddComponent<CoopPlayerController>();
            typeof(CoopPlayerController).GetField("_playerCamera", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(ctrl, mainCam);
            typeof(CoopPlayerController).GetField("_gaitCadenceDriver", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(ctrl, gaitDriver);
            ctrl.ConfigureVisualCameraRoot(visualRoot.transform);
            ctrl.ConfigureViewModelRig(null, vmRig);
            ctrl.EnsureHeadBobHierarchy();

            Transform pitchPivot = ctrl.CameraPitchPivot;
            Transform headBobPivot = ctrl.HeadBobPivot;
            CoopFirstPersonCameraBob bob = ctrl.FirstPersonCameraBob;

            Assert.That(pitchPivot, Is.Not.Null);
            Assert.That(headBobPivot, Is.Not.Null);
            Assert.That(bob, Is.Not.Null);
            Assert.That(headBobPivot.parent, Is.SameAs(pitchPivot));
            Assert.That(mainCam.transform.parent, Is.SameAs(headBobPivot));
            Assert.That(vmRig.ViewModelCamera.transform.parent, Is.SameAs(mainCam.transform));
            Assert.That(pitchPivot.localPosition.y, Is.EqualTo(CoopPlayerController.StandingEyeHeightMeters).Within(0.001f));
            Assert.That(mainCam.transform.localPosition, Is.EqualTo(Vector3.zero));
            Assert.That(mainCam.transform.localRotation, Is.EqualTo(Quaternion.identity));

            yield return null;

            float maxY = 0f;
            float minY = 0f;
            float maxAbsX = 0f;
            float maxPitch = 0f;
            float maxAbsRoll = 0f;

            for (int i = 0; i < 60; i++)
            {
                // Simulate look pitch changes on CameraPitchPivot every frame
                pitchPivot.localRotation = Quaternion.Euler(-12f + i * 0.25f, 0f, 0f);

                GaitStepOutput outp = gaitDriver.StepGait(
                    new Vector3(0.8f, 0f, 5.2f),
                    Vector3.forward,
                    Vector3.right,
                    isGrounded: true,
                    isCrouching: false,
                    isSprinting: false,
                    adsAlpha: 0f,
                    dt: 1f / 60f);
                bob.ApplyGaitStepOutput(in outp, isSliding: false, adsAlpha: 0f);
                bob.TickCameraBob(1f / 60f);

                minY = Mathf.Min(minY, headBobPivot.localPosition.y);
                maxY = Mathf.Max(maxY, headBobPivot.localPosition.y);
                maxAbsX = Mathf.Max(maxAbsX, Mathf.Abs(headBobPivot.localPosition.x));
                maxPitch = Mathf.Max(maxPitch, bob.CurrentPitchDegrees);
                maxAbsRoll = Mathf.Max(maxAbsRoll, Mathf.Abs(bob.CurrentRollDegrees));
            }

            Assert.That(minY, Is.LessThan(-0.022f), "HeadBobPivot must dip clearly downward on heel-strike.");
            Assert.That(maxAbsX, Is.GreaterThan(0.010f), "HeadBobPivot must transfer lateral weight.");
            Assert.That(maxPitch, Is.GreaterThan(0.35f), "HeadBobPivot must nod subtly on heel-strike.");
            Assert.That(maxAbsRoll, Is.GreaterThan(0.45f), "HeadBobPivot must micro-roll toward planted foot.");
            Assert.That(mainCam.transform.localPosition, Is.EqualTo(Vector3.zero), "Main Camera localPosition must stay isolated at zero.");
            Assert.That(mainCam.transform.localRotation, Is.EqualTo(Quaternion.identity), "Main Camera localRotation must stay isolated at identity.");
        }

        [UnityTest]
        public IEnumerator HeadBobAndGaitStack_SteadyStateZeroAllocGC()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            var host = new GameObject("ZeroGcHeadBobHost");
            _spawned.Add(host);

            var pitchPivot = new GameObject("CameraPitchPivot");
            pitchPivot.transform.SetParent(host.transform, false);
            var bobPivot = new GameObject("HeadBobPivot");
            bobPivot.transform.SetParent(pitchPivot.transform, false);
            var camGo = new GameObject("Main Camera");
            camGo.transform.SetParent(bobPivot.transform, false);
            var cam = camGo.AddComponent<Camera>();
            var holder = new GameObject("WeaponHolder");
            holder.transform.SetParent(camGo.transform, false);

            var gait = host.AddComponent<CoopGaitCadenceDriver>();
            var bob = bobPivot.AddComponent<CoopFirstPersonCameraBob>();
            bob.Configure(bobPivot.transform, gait);
            var anim = host.AddComponent<CoopProceduralViewModelAnimator>();
            anim.ConfigureBindings(holder.transform, cam.transform, null);
            anim.ConfigureGaitDriver(gait);
            anim.SetProfile(catalog.GetViewModelMotionProfile(new WeaponId("wpn_m870_pump")), null);

            yield return null;

            // Warmup
            for (int i = 0; i < 10; i++)
            {
                GaitStepOutput g = gait.StepGait(new Vector3(0.5f, 0f, 5.4f), Vector3.forward, Vector3.right, true, false, false, 0f, 1f / 60f);
                bob.ApplyGaitStepOutput(in g);
                bob.TickCameraBob(1f / 60f);
                anim.SetLocomotionState(new Vector3(0.5f, 0f, 5.4f), Vector3.right, true, false, new Vector2(1f, -0.5f));
                anim.ApplyGaitStepOutput(in g);
                anim.TickProceduralMotion(1f / 60f);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                GaitStepOutput g = gait.StepGait(new Vector3(0.5f, 0f, 5.4f), Vector3.forward, Vector3.right, true, false, false, 0f, 1f / 60f);
                bob.ApplyGaitStepOutput(in g);
                bob.TickCameraBob(1f / 60f);
                anim.SetLocomotionState(new Vector3(0.5f, 0f, 5.4f), Vector3.right, true, false, new Vector2(1f, -0.5f));
                anim.ApplyGaitStepOutput(in g);
                anim.TickProceduralMotion(1f / 60f);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ReducedCameraShake_ScalesHeadBobAmplitudeTo25Percent()
        {
            var root = new GameObject("ReducedBobHost");
            _spawned.Add(root);
            var bobPivot = new GameObject("HeadBobPivot");
            bobPivot.transform.SetParent(root.transform, false);

            var gait = root.AddComponent<CoopGaitCadenceDriver>();
            var bob = bobPivot.AddComponent<CoopFirstPersonCameraBob>();
            bob.Configure(bobPivot.transform, gait);

            yield return null;

            float peakFullY = 0f;
            bob.SetReducedCameraShake(false);
            for (int i = 0; i < 80; i++)
            {
                GaitStepOutput g = gait.StepGait(Vector3.forward * 5.4f, Vector3.forward, Vector3.right, true, false, false, 0f, 1f / 60f);
                bob.ApplyGaitStepOutput(in g);
                bob.TickCameraBob(1f / 60f);
                peakFullY = Mathf.Max(peakFullY, Mathf.Abs(bob.CurrentVerticalOffset));
            }

            gait.ResetGait();
            bob.ResetBob();
            bob.SetReducedCameraShake(true);

            float peakReducedY = 0f;
            for (int i = 0; i < 80; i++)
            {
                GaitStepOutput g = gait.StepGait(Vector3.forward * 5.4f, Vector3.forward, Vector3.right, true, false, false, 0f, 1f / 60f);
                bob.ApplyGaitStepOutput(in g);
                bob.TickCameraBob(1f / 60f);
                peakReducedY = Mathf.Max(peakReducedY, Mathf.Abs(bob.CurrentVerticalOffset));
            }

            Assert.That(peakReducedY, Is.EqualTo(peakFullY * CoopFirstPersonCameraBob.ReducedCameraShakeScale).Within(0.003f));
        }

        [UnityTest]
        public IEnumerator OnFootstepPlanted_SynchronizesWithCoopFootstepAudioPresenter()
        {
            var host = new GameObject("FootstepSyncHost");
            _spawned.Add(host);

            var gait = host.AddComponent<CoopGaitCadenceDriver>();
            var audioPresenter = host.AddComponent<CoopFootstepAudioPresenter>();
            audioPresenter.BindGaitDriver(gait);

            yield return null;

            int eventCount = 0;
            gait.OnFootstepPlanted += (_, _) => eventCount++;

            for (int i = 0; i < 120; i++) // 2.0s at 5.4 m/s -> 3 footsteps
            {
                gait.StepGait(Vector3.forward * 5.4f, Vector3.forward, Vector3.right, true, false, false, 0f, 1f / 60f);
            }

            Assert.That(eventCount, Is.EqualTo(3));
            Assert.That(audioPresenter.FootstepCount, Is.EqualTo(eventCount),
                "Bound CoopFootstepAudioPresenter must emit exactly 1:1 with OnFootstepPlanted.");
        }
    }
}
