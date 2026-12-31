using System;
using System.Collections;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class CoopThirdPersonCameraAndAimPlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private Keyboard _virtualKeyboard;
        private Keyboard _disabledHostKeyboard;
        private bool _hasSavedUpdateMode;
        private InputSettings.UpdateMode _savedUpdateMode;
        private InputSettings.BackgroundBehavior _savedBackgroundBehavior;

        [TearDown]
        public void TearDown()
        {
            if (_hasSavedUpdateMode)
            {
                InputSystem.settings.updateMode = _savedUpdateMode;
                InputSystem.settings.backgroundBehavior = _savedBackgroundBehavior;
                _hasSavedUpdateMode = false;
            }

            if (_virtualKeyboard != null)
            {
                InputSystem.RemoveDevice(_virtualKeyboard);
                _virtualKeyboard = null;
            }

            if (_disabledHostKeyboard != null)
            {
                InputSystem.EnableDevice(_disabledHostKeyboard);
                _disabledHostKeyboard.MakeCurrent();
                _disabledHostKeyboard = null;
            }

            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        [UnityTest]
        public IEnumerator ThirdPersonCamera_OverTheShoulderFraming_AdsZoom_WallSphereCollision_AndZeroSteadyStateGc()
        {
#if UNITY_EDITOR
            TpsHarness h = CreateTpsHarness("TpsFramingHarness");
            yield return null;

            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);

            ThirdPersonCameraConfig cfg = h.TpsCam.Config;
            for (int i = 0; i < 40; i++)
            {
                var hipInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f);
                h.TpsCam.StepThirdPersonCameraWithInput(in hipInput);
            }

            Vector3 camLocalFromPlayer = h.Root.transform.InverseTransformPoint(h.MainCam.transform.position);
            Assert.That(camLocalFromPlayer.x, Is.GreaterThan(0.25f), "Camera must be framed over the right shoulder.");
            Assert.That(camLocalFromPlayer.z, Is.LessThan(-1.4f), "Camera must sit behind the character in hipfire.");
            float hipFov = h.MainCam.fieldOfView;
            float hipDist = Vector3.Distance(h.TpsCam.CurrentPivotWorldPos, h.MainCam.transform.position);

            // Pitch up/down responsiveness in TPS
            var pitchUpInput = new ThirdPersonCameraInput(1f / 60f, -32f, 0f, false, false, false, false, false, 78f);
            h.TpsCam.StepThirdPersonCameraWithInput(in pitchUpInput);
            Assert.That(h.TpsCam.LastSolveResult.ClampedPitchDegrees, Is.EqualTo(-32f).Within(0.01f));
            Assert.That(h.MainCam.transform.forward.y, Is.GreaterThan(0.45f), "Pitching up in TPS must tilt camera forward upward.");

            // Left/Right shoulder swap (Left Alt in runtime)
            h.TpsCam.SetShoulderSide(rightShoulder: false);
            for (int i = 0; i < 45; i++)
            {
                var leftInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f, false, h.TpsCam.ShoulderSideSign);
                h.TpsCam.StepThirdPersonCameraWithInput(in leftInput);
            }
            Vector3 leftCamLocal = h.Root.transform.InverseTransformPoint(h.MainCam.transform.position);
            Assert.That(leftCamLocal.x, Is.LessThan(-0.25f), "Shoulder swap must frame camera over the left shoulder.");

            h.TpsCam.SetShoulderSide(rightShoulder: true);
            for (int i = 0; i < 45; i++)
            {
                var rightInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f, false, h.TpsCam.ShoulderSideSign);
                h.TpsCam.StepThirdPersonCameraWithInput(in rightInput);
            }

            // Back-wall collision pull-in via SphereCast
            GameObject backWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backWall.name = "BackWallBlocker";
            backWall.transform.position = h.TpsCam.CurrentPivotWorldPos - Vector3.forward * 1.15f;
            backWall.transform.localScale = new Vector3(4f, 4f, 0.3f);
            _spawned.Add(backWall);
            Physics.SyncTransforms();

            for (int i = 0; i < 45; i++)
            {
                var wallInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f);
                h.TpsCam.StepThirdPersonCameraWithInput(in wallInput);
            }
            float wallFrontZ = backWall.transform.position.z + 0.15f;
            Assert.That(h.MainCam.transform.position.z, Is.GreaterThan(wallFrontZ - 0.05f),
                "Sphere collision must prevent the TPS camera from clipping behind the back wall.");
            Assert.That(h.MainCam.nearClipPlane, Is.LessThanOrEqualTo(0.06f));

            // Ultra-close crate/wall behind pivot (< 0.42m): camera never clamps past wall into geometry, and 3P body hides via ShadowsOnly
            backWall.transform.position = h.TpsCam.CurrentPivotWorldPos - Vector3.forward * 0.37f;
            Physics.SyncTransforms();
            for (int i = 0; i < 45; i++)
            {
                var tightWallInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f);
                h.TpsCam.StepThirdPersonCameraWithInput(in tightWallInput);
            }
            float tightWallFrontZ = backWall.transform.position.z + 0.15f;
            Assert.That(h.MainCam.transform.position.z, Is.GreaterThanOrEqualTo(tightWallFrontZ - 0.02f),
                "Camera must stay strictly in front of ultra-close crates without clamping backward into them.");
            Assert.That(h.Vis.IsCameraTooCloseHideBody, Is.True);
            Assert.That(h.BodyCtrl.CachedBodyRenderers[0].shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly));

            // Destroy wall and confirm 3P body visibly restores cleanly once distance clears >= 0.48m
            UnityEngine.Object.DestroyImmediate(backWall);
            Physics.SyncTransforms();
            for (int i = 0; i < 45; i++)
            {
                var clearInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f);
                h.TpsCam.StepThirdPersonCameraWithInput(in clearInput);
            }
            Assert.That(h.Vis.IsCameraTooCloseHideBody, Is.False);
            Assert.That(h.BodyCtrl.CachedBodyRenderers[0].shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));

            // 3P OTS ADS (RMB in SurrounDead): stays in 3P, zooms closer & tightens FOV
            for (int i = 0; i < 45; i++)
            {
                var adsInput = new ThirdPersonCameraInput(1f / 60f, 0f, 1f, false, false, false, false, false, 78f, wantsFirstPersonAds: false);
                h.TpsCam.StepThirdPersonCameraWithInput(in adsInput);
            }
            Assert.That(h.TpsCam.CurrentViewPhase, Is.EqualTo(ThirdPersonCameraViewPhase.ThirdPersonAds));
            Assert.That(h.TpsCam.IsThirdPersonCameraControllingPose, Is.True);
            float adsDist = Vector3.Distance(h.TpsCam.CurrentPivotWorldPos, h.MainCam.transform.position);
            Assert.That(adsDist, Is.LessThan(hipDist - 0.6f), "3P OTS ADS must pull camera closer over the shoulder.");
            Assert.That(adsDist, Is.LessThan(1.25f), "SurrounDead 3P OTS ADS distance must tighten to close shoulder framing.");
            Assert.That(h.MainCam.fieldOfView, Is.LessThan(hipFov - 10f), "3P OTS ADS must tighten camera FOV.");

            // Steady-state 0 B/frame GC
            var steadyInput = new ThirdPersonCameraInput(1f / 60f, 5f, 0.25f, false, false, false, false, false, 78f);
            h.TpsCam.StepThirdPersonCameraWithInput(in steadyInput);

            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
                h.TpsCam.StepThirdPersonCameraWithInput(in steadyInput);
            long allocAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(allocAfter - allocBefore, Is.EqualTo(0L),
                "60 consecutive TPS camera updates must allocate 0 bytes.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator Surroundead3P_OrbitCamera_OrientToMovement_CombatLock_CrosshairTightening_AndFreeLook()
        {
#if UNITY_EDITOR
            TpsHarness h = CreateTpsHarness("Surroundead3PHarness");
            yield return null;

            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            h.MainCam.transform.localPosition = new Vector3(0f, 0.04f, 0.02f);
            h.MainCam.transform.localRotation = Quaternion.Euler(-8f, 0f, 0f);
            h.MainCam.fieldOfView = 78f;

            var crosshair = h.Root.AddComponent<CoopPhysicalCrosshairController>();
            crosshair.ConfigureCamera(h.MainCam);
            var canvasGo = new GameObject("CrosshairHudCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(h.Root.transform, false);
            var xhairGo = new GameObject("CrosshairRoot", typeof(RectTransform), typeof(CanvasGroup));
            xhairGo.transform.SetParent(canvasGo.transform, false);
            var xhairRt = xhairGo.GetComponent<RectTransform>();
            var xhairCg = xhairGo.GetComponent<CanvasGroup>();
            crosshair.ConfigureHudWidgets(xhairRt, xhairCg, null, null, null, null, canvasGo.GetComponent<RectTransform>());
            crosshair.SetWeaponMuzzle(h.FpMuzzle, null);

            // 1. Independent orbit camera: rotating camera 180 deg while idle must NOT rotate character body, and shoulder pivot must stay camera-relative
            h.TpsCam.InitializeOrbitYaw(0f);
            h.TpsCam.AddOrbitYawDelta(180f);
            for (int i = 0; i < 40; i++)
            {
                var orbitHipInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f, wantsFirstPersonAds: false);
                h.TpsCam.StepThirdPersonCameraWithInput(in orbitHipInput);
            }

            Assert.That(ThirdPersonCameraDomain.DeltaAngleDegrees(h.Root.transform.eulerAngles.y, 0f), Is.EqualTo(0f).Within(0.01f),
                "Orbiting camera in Free-Roam idle must leave character facing untouched.");
            Assert.That(h.TpsCam.CameraYawDegrees, Is.EqualTo(180f).Within(0.01f));
            Vector3 orbitedCamLocal = h.Root.transform.InverseTransformPoint(h.MainCam.transform.position);
            Assert.That(orbitedCamLocal.z, Is.GreaterThan(1.4f), "180 deg orbited camera must sit in front of the character looking back.");
            Assert.That(orbitedCamLocal.x, Is.LessThan(-0.22f), "Camera right shoulder offset must follow camera yaw (-X in body space when orbited 180 deg).");

            // Reset orbit back to 0 deg and verify 1P-parity tactical 3P orientation & Free-Look rules
            h.TpsCam.InitializeOrbitYaw(0f);
            Assert.That(ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(0f, 0f, 0f, isFreeLooking: false, isCombatLocked: false, isProne: false, out float idleYaw, out _), Is.True);
            Assert.That(idleYaw, Is.EqualTo(0f).Within(0.01f));
            Assert.That(ThirdPersonCameraDomain.ResolveSurroundeadBodyOrientation(0f, 0f, 0f, 0f, -1f, isCombatLocked: false, isProne: false, out float sYaw, out _), Is.True);
            Assert.That(sYaw, Is.EqualTo(0f).Within(0.01f), "Pressing S in 3P must stay facing camera yaw (0 deg) just like 1P.");
            Assert.That(ThirdPersonCameraDomain.ResolveSurroundeadBodyOrientation(0f, 0f, 0f, -1f, 0f, isCombatLocked: false, isProne: false, out float aYaw, out _), Is.True);
            Assert.That(aYaw, Is.EqualTo(0f).Within(0.01f), "Pressing A in 3P must stay facing camera yaw (0 deg) while strafing.");
            Assert.That(ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(0f, 90f, 0f, isFreeLooking: true, isCombatLocked: false, isProne: false, out float freeYaw, out _), Is.False);
            Assert.That(freeYaw, Is.EqualTo(0f).Within(0.01f), "Free-Look must hold movement basis yaw until combat-locked.");
            Assert.That(ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(0f, 45f, 0f, isFreeLooking: true, isCombatLocked: true, isProne: false, out float combatYaw, out _), Is.True);
            Assert.That(combatYaw, Is.EqualTo(45f).Within(0.01f), "Combat Lock must always orient body toward camera yaw regardless of Free-Look or WASD.");

            // Free-Look (Left Alt): camera orbits freely while MovementBasisYawDegrees stays anchored & crosshair subtly dims
            h.TpsCam.SetFreeLookState(true);
            h.TpsCam.AddOrbitYawDelta(90f);
            Assert.That(h.TpsCam.IsFreeLooking, Is.True);
            Assert.That(h.TpsCam.MovementBasisYawDegrees, Is.EqualTo(0f).Within(0.01f));
            crosshair.SetThirdPersonMode(true);
            crosshair.SetThirdPersonFreeLook(true);
            crosshair.TickProjection(1f / 60f);
            Assert.That(crosshair.CurrentCrosshairAlpha, Is.EqualTo(0.35f).Within(0.01f));

            h.TpsCam.SetFreeLookState(false);
            h.TpsCam.InitializeOrbitYaw(0f);
            crosshair.SetThirdPersonFreeLook(false);

            // 2. 3P Hipfire: center-screen crosshair MUST be visible, dynamic, and converge past behind-shoulder blockers
            var hipInput = new ThirdPersonCameraInput(0f, 0f, 0f, false, false, false, false, false, 78f, wantsFirstPersonAds: false);
            h.TpsCam.StepThirdPersonCameraWithInput(in hipInput);
            crosshair.SetThirdPersonMode(h.TpsCam.IsThirdPersonCameraControllingPose);
            crosshair.SetLocomotionAndAdsState(0f, 0f, true);
            crosshair.TickProjection(0f);
            float hipSpread = crosshair.CurrentDynamicSpreadPixels;

            Assert.That(h.TpsCam.CurrentViewPhase, Is.EqualTo(ThirdPersonCameraViewPhase.ThirdPersonHip));
            Assert.That(crosshair.IsThirdPersonMode, Is.True);
            Assert.That(crosshair.CurrentCrosshairAlpha, Is.EqualTo(1f).Within(0.001f), "SurrounDead 3P hipfire must show center-screen crosshair.");
            Assert.That(xhairCg.alpha, Is.EqualTo(1f).Within(0.001f));
            Assert.That(xhairRt.anchoredPosition, Is.EqualTo(Vector2.zero));

            Vector3 pivot = h.TpsCam.CurrentPivotWorldPos;
            GameObject behindShoulderBlocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            behindShoulderBlocker.transform.position = pivot - Vector3.forward * 0.65f + Vector3.right * 0.05f;
            behindShoulderBlocker.transform.localScale = new Vector3(0.45f, 0.45f, 0.25f);
            _spawned.Add(behindShoulderBlocker);

            Vector3 forwardTargetCenter = h.MainCam.transform.position + h.MainCam.transform.forward * 20f;
            GameObject distantTarget = GameObject.CreatePrimitive(PrimitiveType.Cube);
            distantTarget.transform.position = forwardTargetCenter;
            distantTarget.transform.localScale = new Vector3(1.2f, 1.8f, 0.6f);
            _spawned.Add(distantTarget);
            Physics.SyncTransforms();

            h.TpsCam.StepThirdPersonCameraWithInput(in hipInput);
            h.BodyCtrl.StepLocalPosture(Vector3.zero, 7.83f, 0f, ThirdPersonStanceFlags.None, 1f / 60f);
            h.BodyCtrl.TacticalRigDriver.TickRigImmediate(1f / 60f);

            Assert.That(h.TpsCam.CurrentAimWorldPoint.z, Is.GreaterThan(15f));
            Ray shotRay = h.TpsCam.ComputeAimConvergedShotRay(h.MainCam.transform.position, h.MainCam.transform.forward);
            bool hitTarget = Physics.Raycast(shotRay, out RaycastHit hit, 50f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            Assert.That(hitTarget, Is.True);
            Assert.That(hit.collider.gameObject, Is.SameAs(distantTarget));

            // 3. Hold RMB (3P OTS ADS): STAYS in 3rd-person (1P ViewModel remains off, 3P body remains visible), tightens camera + crosshair
            UnityEngine.Object.DestroyImmediate(behindShoulderBlocker);
            Physics.SyncTransforms();
            for (int i = 0; i < 40; i++)
            {
                var adsInput = new ThirdPersonCameraInput(1f / 60f, -4f, 1f, false, false, false, false, false, 78f, wantsFirstPersonAds: false);
                h.TpsCam.StepThirdPersonCameraWithInput(in adsInput);
            }
            crosshair.SetThirdPersonMode(h.TpsCam.IsThirdPersonCameraControllingPose);
            crosshair.SetLocomotionAndAdsState(1f, 0f, true);
            crosshair.TickProjection(0f);
            float adsSpread = crosshair.CurrentDynamicSpreadPixels;

            Assert.That(h.TpsCam.CurrentViewPhase, Is.EqualTo(ThirdPersonCameraViewPhase.ThirdPersonAds));
            Assert.That(h.TpsCam.IsFirstPersonAdsOverrideActive, Is.False, "SurrounDead 3P ADS must remain in 3rd-person.");
            Assert.That(h.TpsCam.IsThirdPersonCameraControllingPose, Is.True);
            Assert.That(h.Vis.IsThirdPersonDebugActive, Is.True);
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.False, "1P ViewModelCamera must remain disabled during 3P OTS ADS.");
            Assert.That(h.FpWeaponGo.activeSelf, Is.False);
            Assert.That(h.BodyCtrl.CachedBodyRenderers[0].shadowCastingMode, Is.EqualTo(ShadowCastingMode.On));
            Assert.That(crosshair.CurrentCrosshairAlpha, Is.EqualTo(1f).Within(0.001f), "3P OTS ADS must keep tightened crosshair visible.");
            Assert.That(adsSpread, Is.LessThan(hipSpread * 0.6f), "3P OTS ADS must tighten crosshair spread significantly.");
            Assert.That(Vector3.Distance(h.TpsCam.CurrentPivotWorldPos, h.MainCam.transform.position), Is.LessThan(1.25f));

            // 4. Strong off-axis obstacle convergence must stay yaw-clamped (<= 20 deg) so spine/weapon never whips sideways
            h.BodyCtrl.TacticalRigDriver.SetWorldAimTargetOverride(true, h.Root.transform.position + h.Root.transform.forward * 2.8f + h.Root.transform.right * 3.0f + Vector3.up * 1.4f);
            h.BodyCtrl.TacticalRigDriver.TickRigImmediate(1f / 60f);
            Vector3 pivotFwdFlat = h.BodyCtrl.TacticalRigDriver.WeaponAimPivot.forward;
            pivotFwdFlat.y = 0f;
            float yawOffset = Vector3.Angle(h.Root.transform.forward, pivotFwdFlat.normalized);
            Assert.That(yawOffset, Is.LessThanOrEqualTo(20f), "3P WeaponAimPivot horizontal yaw deviation must be clamped to avoid spine twisting.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ToggleView_WithVKey_RestoresFirstPersonCameraAndRigCleanly_AndQuickMeleeMovedToC()
        {
#if UNITY_EDITOR
            TpsHarness h = CreateTpsHarness("TpsToggleHarness");
            yield return null;

            _savedUpdateMode = InputSystem.settings.updateMode;
            _savedBackgroundBehavior = InputSystem.settings.backgroundBehavior;
            _hasSavedUpdateMode = true;
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;

            Keyboard existingKb = Keyboard.current;
            _virtualKeyboard = InputSystem.AddDevice<Keyboard>();
            InputSystem.EnableDevice(_virtualKeyboard);
            if (existingKb != null && existingKb != _virtualKeyboard && existingKb.enabled)
            {
                _disabledHostKeyboard = existingKb;
                InputSystem.DisableDevice(existingKb);
            }
            _virtualKeyboard.MakeCurrent();
            yield return null;

            // Establish 1P baseline
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);
            h.Player.SetBaseFovDegrees(78f);
            h.MainCam.transform.localPosition = new Vector3(0f, 0.05f, 0.02f);
            h.MainCam.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
            h.MainCam.fieldOfView = 78f;

            Vector3 savedLocalPos = h.MainCam.transform.localPosition;
            Quaternion savedLocalRot = h.MainCam.transform.localRotation;

            // Press V -> enters 3P (let Unity PlayerLoop advance InputSystem + MonoBehaviour.Update together)
            InputSystem.QueueStateEvent(_virtualKeyboard, new KeyboardState(Key.V));
            yield return null;

            Assert.That(h.Vis.IsThirdPersonDebugActive, Is.True, "Pressing V must toggle 3rd-person view ON.");
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            var activeInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f);
            h.TpsCam.StepThirdPersonCameraWithInput(in activeInput);

            Assert.That(h.TpsCam.IsThirdPersonActive, Is.True);
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.False, "1P ViewModelCamera must disable in 3P.");
            Assert.That(h.FpWeaponGo.activeSelf, Is.False, "1P Weapon holder must hide in 3P.");
            Renderer bodyRend = h.BodyCtrl.CachedBodyRenderers[0];
            Assert.That(bodyRend.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), "3P body must render in 3P.");

            // Check that pressing V does NOT fire QuickMelee anymore, and pressing C DOES fire QuickMelee.
            CombatActionFrameInput vMeleeSample = CoopCombatActionStateCoordinator.SampleDeviceInput(
                1f / 60f, true, false, false, false, true, false, false, 0f);
            Assert.That(vMeleeSample.QuickMeleePressedThisFrame, Is.False, "V key must not trigger QuickMelee.");

            InputSystem.QueueStateEvent(_virtualKeyboard, new KeyboardState());
            yield return null;

            InputSystem.QueueStateEvent(_virtualKeyboard, new KeyboardState(Key.C));
            InputSystem.Update();
            CombatActionFrameInput cMeleeSample = CoopCombatActionStateCoordinator.SampleDeviceInput(
                1f / 60f, true, false, false, false, true, false, false, 0f);
            Assert.That(cMeleeSample.QuickMeleePressedThisFrame, Is.True, "C key must trigger QuickMelee.");

            InputSystem.QueueStateEvent(_virtualKeyboard, new KeyboardState());
            yield return null;

            // Press V again -> restores 1P
            InputSystem.QueueStateEvent(_virtualKeyboard, new KeyboardState(Key.V));
            yield return null;

            Assert.That(h.Vis.IsThirdPersonDebugActive, Is.False, "Pressing V again must toggle back to 1st-person view.");
            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: false, isDeadOrSpectating: false, isFlashlightEnabled: true);
            h.TpsCam.StepThirdPersonCameraImmediate(1f / 60f);

            Assert.That(h.TpsCam.IsThirdPersonActive, Is.False);
            Assert.That(Vector3.Distance(h.MainCam.transform.localPosition, savedLocalPos), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(h.MainCam.transform.localRotation, savedLocalRot), Is.LessThan(0.05f));
            Assert.That(h.MainCam.fieldOfView, Is.EqualTo(78f).Within(0.05f));
            Assert.That(h.CamCfg.ViewModelCamera.enabled, Is.True);
            Assert.That(bodyRend.shadowCastingMode, Is.EqualTo(ShadowCastingMode.ShadowsOnly));
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ThirdPersonLocomotion_SprintAndLateralTurns_ReleaseIkAndTrackAnimatedRightHand()
        {
#if UNITY_EDITOR
            TpsHarness h = CreateTpsHarness("TpsLocomotionHandTrackHarness");
            yield return null;

            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            h.BodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m870_pump"));
            h.Vis.NotifyHierarchyChanged();
            CoopTacticalAnimationRigDriver rig = h.BodyCtrl.TacticalRigDriver;
            Animator anim = h.BodyCtrl.BodyAnimator;
            int upperIdx = anim.GetLayerIndex("UpperBody");
            Assert.That(rig, Is.Not.Null);
            Assert.That(upperIdx, Is.GreaterThanOrEqualTo(0));

            // 1. Stationary Ready Idle -> IK locked on grip, SpineAim active, UpperBody layer at 1.0
            for (int i = 0; i < 4; i++)
            {
                h.BodyCtrl.StepLocalPosture(Vector3.zero, 7.83f, 0f, ThirdPersonStanceFlags.None, 1f / 60f);
                yield return null;
            }
            Assert.That(rig.RightHandIk.weight, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.LeftHandIk.weight, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.SpineAimConstraint.weight, Is.GreaterThan(0.1f));
            Assert.That(anim.GetLayerWeight(upperIdx), Is.GreaterThanOrEqualTo(0.99f));

            // 2. Shift Sprint -> UpperBody & SpineAim release so Sprint arm/torso plays, both hands STAY gripped on weapon across chest (> 0.90m high), and 1P/3P share exact CarryRotationEuler
            for (int i = 0; i < 15; i++)
                h.BodyCtrl.StepLocalPosture(Vector3.forward * 7.83f, 7.83f, 0f, ThirdPersonStanceFlags.Sprinting, 0.05f);
            yield return null;

            Assert.That(rig.SpineAimConstraint.weight, Is.EqualTo(0f).Within(0.01f), "SpineAim must release during Shift sprint.");
            Assert.That(rig.RightHandIk.weight, Is.EqualTo(1f).Within(0.01f), "RightHand IK must remain gripped during Shift sprint carry.");
            Assert.That(rig.LeftHandIk.weight, Is.EqualTo(1f).Within(0.01f), "LeftHand IK must remain gripped on foregrip across chest during Shift sprint carry.");
            Assert.That(anim.GetLayerWeight(upperIdx), Is.EqualTo(0f).Within(0.01f), "UpperBody layer must drop to 0 so Sprint torso animation plays freely.");
            Assert.That(rig.CurrentSprintCarryBlend01, Is.GreaterThanOrEqualTo(0.95f));
            Assert.That(anim.GetFloat("MoveY"), Is.GreaterThan(1.25f), "Sprint locomotion must reach the 1.45 Sprint Blend Tree ring.");
            Assert.That(rig.WeaponAimPivot.position.y, Is.GreaterThan(h.Root.transform.position.y + 0.90f),
                "Sprint carry weapon must stay across the chest instead of dangling down by the knees.");

            TacticalSprintCarryPose shotgun1pPose = TacticalSprintCarryDomain.ResolveForWeaponId("wpn_m870_pump");
            TacticalSprintCarryPose shotgun3pPose = TacticalSprintCarryDomain.ResolveForGripClass(rig.ActiveGripProfile.GripClass);
            Assert.That(shotgun1pPose.CarryRotationEuler.X, Is.EqualTo(shotgun3pPose.CarryRotationEuler.X));
            Assert.That(shotgun1pPose.CarryRotationEuler.Y, Is.EqualTo(shotgun3pPose.CarryRotationEuler.Y));
            Assert.That(shotgun1pPose.CarryRotationEuler.Z, Is.EqualTo(shotgun3pPose.CarryRotationEuler.Z));

            // 3. Free-Roam diagonal/forward walking in 3P -> drives pure forward Blend Tree (MoveX ~ 0, no double-rotation) & releases SpineAim/UpperBody
            ThirdPersonPostureSnapshot diagFreeSnap = default;
            for (int i = 0; i < 15; i++)
                diagFreeSnap = h.BodyCtrl.StepLocalPosture(new Vector3(3.8f, 0f, 3.8f), 7.83f, 0f, ThirdPersonStanceFlags.None, 0.05f, isThirdPersonFreeRoam: true);
            yield return null;

            Assert.That(Mathf.Abs(diagFreeSnap.SmoothedMoveX), Is.LessThan(0.05f), "Free-Roam diagonal turns must project purely forward to avoid double-rotation.");
            Assert.That(diagFreeSnap.SmoothedMoveY, Is.GreaterThan(0.45f));
            Assert.That(rig.SpineAimConstraint.weight, Is.EqualTo(0f).Within(0.01f), "Free-Roam walking without aiming/firing must release SpineAim.");
            Assert.That(anim.GetLayerWeight(upperIdx), Is.EqualTo(0f).Within(0.01f), "UpperBody layer must stay 0 during SurrounDead Free-Roam movement.");
            Assert.That(rig.CurrentChestFollowBlend01, Is.GreaterThanOrEqualTo(0.95f));
            Assert.That(rig.RightHandIk.weight, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.LeftHandIk.weight, Is.EqualTo(1f).Within(0.01f));

            // 4. Lateral A/D combat strafe -> activates 8-way Strafe Blend Tree (IsAiming) while keeping hands aligned cleanly
            for (int i = 0; i < 15; i++)
                h.BodyCtrl.StepLocalPosture(new Vector3(-3.8f, 0f, 3.8f), 7.83f, 0f, ThirdPersonStanceFlags.None, 0.05f, isThirdPersonCombatStrafe: true);
            yield return null;

            Assert.That(anim.GetBool(CoopPlayerAnimatorParams.IsAiming), Is.True, "3P Combat Lock diagonals must route through 8-way Strafe Blend Tree.");
            Assert.That(rig.SpineAimConstraint.weight, Is.EqualTo(0f).Within(0.01f), "Lateral strafe without firing must release SpineAim so hands follow torso turn.");
            Assert.That(anim.GetLayerWeight(upperIdx), Is.EqualTo(0f).Within(0.01f), "UpperBody layer must stay 0 during free lateral strafing.");
            Assert.That(rig.CurrentChestFollowBlend01, Is.GreaterThanOrEqualTo(0.95f));
            Assert.That(rig.RightHandIk.weight, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.LeftHandIk.weight, Is.EqualTo(1f).Within(0.01f));

            // 5. Firing during movement -> immediately restores SpineAim & UpperBody back onto aim target
            h.BodyCtrl.TriggerFire();
            h.BodyCtrl.StepLocalPosture(Vector3.left * 5.4f, 7.83f, 0f, ThirdPersonStanceFlags.None, 0.1f);
            yield return null;

            Assert.That(rig.SpineAimConstraint.weight, Is.GreaterThan(0.1f), "Firing during movement must restore aim constraints.");
            Assert.That(anim.GetLayerWeight(upperIdx), Is.GreaterThanOrEqualTo(0.95f), "Firing during movement must re-engage UpperBody aim layer.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ThirdPersonLocomotion_BackwardAndDiagonalBackpedal_KeepsForwardFacing_PlaysBackwardClips_AndZeroGc()
        {
#if UNITY_EDITOR
            TpsHarness h = CreateTpsHarness("TpsBackwardParityHarness");
            yield return null;

            h.Vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);
            h.BodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m870_pump"));
            h.Vis.NotifyHierarchyChanged();
            h.TpsCam.InitializeOrbitYaw(0f);

            CoopTacticalAnimationRigDriver rig = h.BodyCtrl.TacticalRigDriver;
            Animator anim = h.BodyCtrl.BodyAnimator;
            int upperIdx = anim.GetLayerIndex("UpperBody");
            Assert.That(rig, Is.Not.Null);
            Assert.That(anim, Is.Not.Null);
            Assert.That(upperIdx, Is.GreaterThanOrEqualTo(0));

            var hipInput = new ThirdPersonCameraInput(1f / 60f, 0f, 0f, false, false, false, false, false, 78f);
            h.TpsCam.StepThirdPersonCameraWithInput(in hipInput);

            // 1. Standing Backward (S): character stays aligned with camera yaw and plays backward locomotion clip
            bool shouldAlign = ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(
                h.Root.transform.eulerAngles.y,
                h.TpsCam.CameraYawDegrees,
                h.TpsCam.MovementBasisYawDegrees,
                h.TpsCam.IsFreeLooking,
                isCombatLocked: false,
                isProne: false,
                out float targetYaw,
                out _);
            Assert.That(shouldAlign, Is.True);
            h.Root.transform.rotation = Quaternion.Euler(0f, targetYaw, 0f);
            Vector3 camForwardXz = Vector3.ProjectOnPlane(h.MainCam.transform.forward, Vector3.up).normalized;
            Assert.That(Vector3.Dot(h.Root.transform.forward, camForwardXz), Is.GreaterThan(0.99f),
                "Standing backward in 3P must keep character facing forward along camera aim.");

            for (int i = 0; i < 20; i++)
            {
                h.BodyCtrl.StepLocalPosture(
                    -h.Root.transform.forward * 5.4f,
                    7.83f,
                    0f,
                    ThirdPersonStanceFlags.None,
                    0.05f,
                    isThirdPersonFreeRoam: false,
                    isThirdPersonCombatStrafe: true);
                anim.Update(0.05f);
            }
            yield return null;

            Assert.That(anim.GetFloat("MoveY"), Is.LessThan(-0.85f));
            Assert.That(Mathf.Abs(anim.GetFloat("MoveX")), Is.LessThan(0.05f));
            Assert.That(anim.GetBool(CoopPlayerAnimatorParams.IsAiming), Is.True);
            AssertAnimatorClipContains(anim, 0, "Backward", "Standing backward movement in 3P must play backward clip.");
            Assert.That(anim.GetLayerWeight(upperIdx), Is.GreaterThanOrEqualTo(0.95f));
            Assert.That(rig.SpineAimConstraint.weight, Is.GreaterThan(0.1f));
            Assert.That(rig.RightHandIk.weight, Is.EqualTo(1f).Within(0.01f));
            Assert.That(rig.LeftHandIk.weight, Is.EqualTo(1f).Within(0.01f));

            // 2. Diagonal Backward (S + A): drives negative MoveX and MoveY and plays BackwardLeft strafe clip
            Vector3 backLeftVel = new Vector3(-3.82f, 0f, -3.82f);
            for (int i = 0; i < 20; i++)
            {
                h.BodyCtrl.StepLocalPosture(
                    backLeftVel,
                    7.83f,
                    0f,
                    ThirdPersonStanceFlags.None,
                    0.05f,
                    isThirdPersonFreeRoam: false,
                    isThirdPersonCombatStrafe: true);
                anim.Update(0.05f);
            }
            yield return null;

            Assert.That(anim.GetFloat("MoveX"), Is.LessThan(-0.55f));
            Assert.That(anim.GetFloat("MoveY"), Is.LessThan(-0.55f));
            Assert.That(anim.GetBool(CoopPlayerAnimatorParams.IsAiming), Is.True);
            AssertAnimatorClipContains(anim, 0, "BackwardLeft", "Diagonal S+A movement in 3P must play BackwardLeft clip.");

            // 3. Crouch Backward (Ctrl + S): drives IsCrouching + negative MoveY and plays Crouch01_Walk_Backward
            for (int i = 0; i < 24; i++)
            {
                h.BodyCtrl.StepLocalPosture(
                    new Vector3(0f, 0f, -2.7f),
                    7.83f,
                    0f,
                    ThirdPersonStanceFlags.Crouching,
                    0.05f,
                    isThirdPersonFreeRoam: false,
                    isThirdPersonCombatStrafe: true);
                anim.Update(0.05f);
            }
            yield return null;

            Assert.That(anim.GetBool("IsCrouching"), Is.True);
            Assert.That(anim.GetFloat("MoveY"), Is.LessThan(-0.45f));
            AssertAnimatorClipContains(anim, 0, "Crouch01_Walk_Backward", "Crouching backward movement in 3P must play Crouch01_Walk_Backward.");

            // 4. Prone Backward (Z + S): drives IsProne + negative MoveY while keeping root aligned with camera yaw
            for (int i = 0; i < 24; i++)
            {
                h.BodyCtrl.StepLocalPosture(
                    new Vector3(0f, 0f, -1.6f),
                    7.83f,
                    0f,
                    ThirdPersonStanceFlags.Prone,
                    0.05f,
                    isThirdPersonFreeRoam: false,
                    isThirdPersonCombatStrafe: true);
                anim.Update(0.05f);
            }
            yield return null;

            Assert.That(anim.GetBool(CoopPlayerAnimatorParams.IsProne), Is.True);
            Assert.That(anim.GetFloat("MoveY"), Is.LessThan(-0.15f));
            Assert.That(ThirdPersonCameraDomain.DeltaAngleDegrees(h.Root.transform.eulerAngles.y, 0f), Is.EqualTo(0f).Within(0.01f));

            // 5. Steady-state 0 B/frame GC across 60 consecutive backward/diagonal StepLocalPosture steps
            h.BodyCtrl.StepLocalPosture(
                -h.Root.transform.forward * 5.4f,
                7.83f,
                0f,
                ThirdPersonStanceFlags.None,
                1f / 60f,
                isThirdPersonFreeRoam: false,
                isThirdPersonCombatStrafe: true);

            long beforeGc = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 60; i++)
            {
                Vector3 vel = (i % 2 == 0) ? (-h.Root.transform.forward * 5.4f) : backLeftVel;
                h.BodyCtrl.StepLocalPosture(
                    vel,
                    7.83f,
                    0f,
                    ThirdPersonStanceFlags.None,
                    1f / 60f,
                    isThirdPersonFreeRoam: false,
                    isThirdPersonCombatStrafe: true);
            }
            long afterGc = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterGc - beforeGc, Is.EqualTo(0L),
                "60 consecutive 3P backward/diagonal posture updates must allocate 0 bytes.");
#else
            yield return null;
#endif
        }

        private static void AssertAnimatorClipContains(Animator anim, int layerIndex, string substring, string message)
        {
            AnimatorClipInfo[] clips = anim.GetCurrentAnimatorClipInfo(layerIndex);
            bool found = false;
            for (int i = 0; i < clips.Length; i++)
            {
                AnimationClip clip = clips[i].clip;
                if (clip != null && clip.name.IndexOf(substring, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    found = true;
                    break;
                }
            }
            Assert.That(found, Is.True, message);
        }

#if UNITY_EDITOR
        private TpsHarness CreateTpsHarness(string name)
        {
            CoopDualRigLayers.RefreshCache();
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            GameObject root = new GameObject(name);
            _spawned.Add(root);

            GameObject camPivot = new GameObject("CameraPitchPivot");
            camPivot.transform.SetParent(root.transform, false);
            camPivot.transform.localPosition = new Vector3(0f, 1.6f, 0f);

            GameObject mainCamGo = new GameObject("MainCamera");
            mainCamGo.tag = "MainCamera";
            mainCamGo.transform.SetParent(camPivot.transform, false);
            Camera mainCam = mainCamGo.AddComponent<Camera>();
            mainCam.fieldOfView = 78f;
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
                mainCamGo.AddComponent<AudioListener>();

            GameObject vmCamGo = new GameObject("ViewModelCamera");
            vmCamGo.transform.SetParent(mainCamGo.transform, false);
            Camera vmCam = vmCamGo.AddComponent<Camera>();
            UniversalAdditionalCameraData vmData = vmCam.GetUniversalAdditionalCameraData();
            vmData.renderType = CameraRenderType.Overlay;
            UniversalAdditionalCameraData mainData = mainCam.GetUniversalAdditionalCameraData();
            if (!mainData.cameraStack.Contains(vmCam))
                mainData.cameraStack.Add(vmCam);

            GameObject fpHolder = new GameObject("FP_WeaponHolder");
            fpHolder.transform.SetParent(mainCamGo.transform, false);
            GameObject fpMuzzle = new GameObject("FP_Muzzle");
            fpMuzzle.transform.SetParent(fpHolder.transform, false);
            fpMuzzle.transform.localPosition = new Vector3(0f, 0f, 0.5f);

            GameObject lightGo = new GameObject("FlashlightSpot");
            lightGo.transform.SetParent(mainCamGo.transform, false);
            Light spot = lightGo.AddComponent<Light>();
            spot.type = LightType.Spot;

            CoopFirstPersonWeaponGrip weaponGrip = root.AddComponent<CoopFirstPersonWeaponGrip>();
            CoopPlayerController player = root.AddComponent<CoopPlayerController>();
            player.enabled = false; // Harness drives TPS camera deterministically without requiring match services.

            CoopThirdPersonBodyController bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            Assert.That(bodyCtrl.InitializeBody(catalog, null, null, null, null, mainCam), Is.True);
            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_ar556_carbine"));

            CoopCameraStackConfigurator camCfg = root.AddComponent<CoopCameraStackConfigurator>();
            camCfg.Configure(mainCam, vmCam, mainCam.transform, 78f, isLocalOwner: true);

            CoopDualRigFlashlightRouter router = root.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(null, spot, fpMuzzle.transform, bodyCtrl.ActiveWorldWeaponFlashlightSocket);

            CoopDualRigVisibilityController vis = root.AddComponent<CoopDualRigVisibilityController>();
            vis.Configure(
                fpHolder.transform,
                bodyCtrl.ThirdPersonBodyRoot,
                camCfg,
                router,
                bodyCtrl.SpawnedBodyInstance != null ? bodyCtrl.SpawnedBodyInstance.transform : bodyCtrl.ThirdPersonBodyRoot,
                null,
                fpHolder.transform);

            CoopThirdPersonCameraController tpsCam = root.AddComponent<CoopThirdPersonCameraController>();
            tpsCam.Configure(player, mainCam, bodyCtrl, vis);

            return new TpsHarness
            {
                Root = root,
                Player = player,
                MainCam = mainCam,
                BodyCtrl = bodyCtrl,
                CamCfg = camCfg,
                Vis = vis,
                TpsCam = tpsCam,
                FpWeaponGo = fpHolder,
                FpMuzzle = fpMuzzle.transform,
                WeaponGrip = weaponGrip
            };
        }

        private sealed class TpsHarness
        {
            public GameObject Root;
            public CoopPlayerController Player;
            public Camera MainCam;
            public CoopThirdPersonBodyController BodyCtrl;
            public CoopCameraStackConfigurator CamCfg;
            public CoopDualRigVisibilityController Vis;
            public CoopThirdPersonCameraController TpsCam;
            public GameObject FpWeaponGo;
            public Transform FpMuzzle;
            public CoopFirstPersonWeaponGrip WeaponGrip;
        }
#endif
    }
}
