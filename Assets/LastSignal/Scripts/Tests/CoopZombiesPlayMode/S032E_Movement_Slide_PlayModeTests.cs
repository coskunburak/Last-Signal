using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.PlayModeTests
{
    public sealed class S032E_Movement_Slide_PlayModeTests
    {
        private readonly List<UnityEngine.Object> _created = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }
            _created.Clear();
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }

        private GameObject CreateFloor()
        {
            var floor = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            floor.name = "S032E_Floor";
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(80f, 1f, 80f);
            Physics.SyncTransforms();
            return floor;
        }

        private (CoopPlayerController ctrl, CharacterController cc, Camera cam, CoopCameraDynamicsPresenter camDyn) CreatePlayerRig()
        {
            var root = Track(new GameObject("S032E_Player"));
            root.transform.position = new Vector3(0f, 0.05f, 0f);

            var cc = root.AddComponent<CharacterController>();
            cc.height = CoopPlayerController.StandingColliderHeight;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, CoopPlayerController.StandingColliderHeight * 0.5f, 0f);

            var camRoot = new GameObject("VisualCameraRoot");
            camRoot.transform.SetParent(root.transform, false);

            var camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(camRoot.transform, false);
            camGo.transform.localPosition = new Vector3(0f, CoopPlayerController.StandingEyeHeightMeters, 0f);
            var cam = camGo.AddComponent<Camera>();

            var ctrl = root.AddComponent<CoopPlayerController>();
            typeof(CoopPlayerController)
                .GetField("_playerCamera", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(ctrl, cam);
            ctrl.ConfigureVisualCameraRoot(camRoot.transform);

            var camDyn = ctrl.CameraDynamics ?? root.GetComponent<CoopCameraDynamicsPresenter>() ?? root.AddComponent<CoopCameraDynamicsPresenter>();
            camDyn.Configure(ctrl, cam, camRoot.transform, null);
            typeof(CoopPlayerController)
                .GetField("_cameraDynamics", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(ctrl, camDyn);

            return (ctrl, cc, cam, camDyn);
        }

        private (CoopFirstPersonWeaponGrip grip, Transform pivot) CreateGrip()
        {
            var root = Track(new GameObject("S032E_GripRoot"));
            var pivotGo = new GameObject("WeaponPivot");
            pivotGo.transform.SetParent(root.transform, false);
            var rigGo = new GameObject("WeaponRig");
            rigGo.transform.SetParent(pivotGo.transform, false);
            var rig = rigGo.AddComponent<CoopWeaponViewModelRig>();
            var sightGo = new GameObject("AdsSightAnchor");
            sightGo.transform.SetParent(rigGo.transform, false);
            rig.AdsSightAnchor = sightGo.transform;

            var grip = root.AddComponent<CoopFirstPersonWeaponGrip>();
            var weaponId = new WeaponId("wpn_ar556_carbine");
            grip.BindRig(rig, weaponId, BalanceCatalog.CreateDefaultV2().GetBallistics(weaponId), pivotGo.transform);
            return (grip, pivotGo.transform);
        }

        [Test]
        public void RunningSlide_LowersCharacterControllerTo095m_AndRestoresWhenUnobstructed()
        {
            CreateFloor();
            var (ctrl, cc, _, _) = CreatePlayerRig();

            for (int i = 0; i < 16; i++)
                ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: true, crouchPressed: false, cancelPressed: false, Vector3.forward);

            Assert.That(ctrl.IsSliding, Is.False);
            Assert.That(cc.height, Is.EqualTo(CoopPlayerController.StandingColliderHeight).Within(0.01f));

            ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: true, crouchPressed: true, cancelPressed: false, Vector3.forward);
            Assert.That(ctrl.IsSliding, Is.True);

            for (int i = 0; i < 12; i++)
                ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: false, crouchPressed: false, cancelPressed: false, Vector3.forward);

            Assert.That(cc.height, Is.EqualTo(TacticalMovementDomain.SlideColliderHeight).Within(0.02f));
            Assert.That(cc.center.y, Is.EqualTo(TacticalMovementDomain.SlideColliderHeight * 0.5f).Within(0.02f));
            Assert.That(ctrl.CurrentEyeHeightLocalY, Is.LessThan(0.90f));

            for (int i = 0; i < 40; i++)
                ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: false, crouchPressed: false, cancelPressed: false, Vector3.forward);

            Assert.That(ctrl.IsSliding, Is.False);
            Assert.That(ctrl.IsCrouching, Is.False);
            Assert.That(cc.height, Is.EqualTo(CoopPlayerController.StandingColliderHeight).Within(0.02f));
        }

        [Test]
        public void RunningSlide_BlockedByLowCeiling_ForcesCrouchInsteadOfClipping()
        {
            CreateFloor();
            var (ctrl, cc, _, _) = CreatePlayerRig();

            for (int i = 0; i < 16; i++)
                ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: true, crouchPressed: false, cancelPressed: false, Vector3.forward);

            // Place low ceiling directly over the upcoming slide path at y = 1.45m (bottom at 1.25m).
            var ceiling = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
            ceiling.name = "S032E_LowCeiling";
            ceiling.transform.position = new Vector3(ctrl.transform.position.x, 1.45f, ctrl.transform.position.z + 3.0f);
            ceiling.transform.localScale = new Vector3(8f, 0.4f, 12f);
            Physics.SyncTransforms();

            ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: true, crouchPressed: true, cancelPressed: false, Vector3.forward);
            Assert.That(ctrl.IsSliding, Is.True);

            for (int i = 0; i < 45; i++)
                ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: false, crouchPressed: false, cancelPressed: false, Vector3.forward);

            Assert.That(ctrl.IsSliding, Is.False);
            Assert.That(ctrl.IsCrouching, Is.True, "Low ceiling obstruction must force IsCrouching = true on slide exit.");
            Assert.That(cc.height, Is.LessThanOrEqualTo(CoopPlayerController.CrouchingColliderHeight + 0.05f));
        }

        [Test]
        public void WeaponGrip_AppliesMinus22DegCantDuringSlide_AndSuppressesInAds()
        {
            var (grip, _) = CreateGrip();

            grip.SetSlideState(true);
            for (int i = 0; i < 15; i++)
                grip.TickPose(0.02f, Vector3.forward * 8f, true, false, isAiming: false, false, false, Vector2.zero);

            Assert.That(grip.SlideWeight, Is.EqualTo(1.0f).Within(0.01f));
            Assert.That(grip.CurrentSlideCantRollDegrees, Is.EqualTo(TacticalMovementDomain.WeaponCantRollDegrees).Within(0.5f));

            for (int i = 0; i < 20; i++)
                grip.TickPose(0.02f, Vector3.forward * 5f, true, false, isAiming: true, false, false, Vector2.zero);

            Assert.That(grip.AdsAmount, Is.GreaterThan(0.5f));
            Assert.That(grip.SlideWeight, Is.EqualTo(0f).Within(0.01f));
        }

        [Test]
        public void CameraDynamicsPresenter_SingleWriterFov_BlendsSprintSlideAdsAndLandingDipWithoutNaN()
        {
            CreateFloor();
            var (ctrl, _, cam, camDyn) = CreatePlayerRig();

            ctrl.SetBaseFovDegrees(90f);
            camDyn.TickDynamics(0f);
            Assert.That(cam.fieldOfView, Is.EqualTo(90f).Within(0.1f));

            for (int i = 0; i < 16; i++)
            {
                ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: true, crouchPressed: false, cancelPressed: false, Vector3.forward);
                camDyn.TickDynamics(0.02f);
            }
            Assert.That(cam.fieldOfView, Is.GreaterThan(93f));
            Assert.That(float.IsNaN(cam.fieldOfView), Is.False);

            ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: true, crouchPressed: true, cancelPressed: false, Vector3.forward);
            for (int i = 0; i < 10; i++)
            {
                ctrl.StepTacticalSlide(0.02f, isGrounded: true, isSprinting: false, crouchPressed: false, cancelPressed: false, Vector3.forward);
                camDyn.TickDynamics(0.02f);
            }
            Assert.That(cam.fieldOfView, Is.GreaterThan(95f));
            Assert.That(float.IsNaN(cam.fieldOfView), Is.False);

            camDyn.NotifyLandingImpact(-9.5f);
            camDyn.TickDynamics(0.016f);
            Assert.That(camDyn.CurrentLandingDipY, Is.LessThanOrEqualTo(0f));
        }

        [Test]
        public void CornerGlide_DeflectsGrazingWallHits_AndIgnoresSteepOrHeadOnHits()
        {
            Vector3 desired = new Vector3(0.4f, 0f, 1.0f).normalized * 0.2f;
            Vector3 grazingWallNormal = new Vector3(-1f, 0f, 0.05f).normalized;
            Vector3 deflected = CoopTacticalSlideLocomotion.DeflectHorizontalDisplacement(desired, grazingWallNormal);
            Assert.That(deflected.z, Is.GreaterThan(0.15f));
            Assert.That(Mathf.Abs(deflected.x), Is.LessThan(0.02f));

            Vector3 headOnWallNormal = new Vector3(0f, 0f, -1f);
            Vector3 headOn = CoopTacticalSlideLocomotion.DeflectHorizontalDisplacement(Vector3.forward * 0.2f, headOnWallNormal);
            Assert.That(headOn.sqrMagnitude, Is.EqualTo(0f));

            Vector3 floorNormal = new Vector3(0f, 0.9f, 0.43f).normalized;
            Vector3 steepSlope = CoopTacticalSlideLocomotion.DeflectHorizontalDisplacement(Vector3.forward * 0.2f, floorNormal);
            Assert.That(steepSlope.sqrMagnitude, Is.EqualTo(0f));
        }

        [Test]
        public void SteadyState_ContinuousSprintSlideCancel_AllocatesZeroBytes()
        {
            CreateFloor();
            var (ctrl, _, _, camDyn) = CreatePlayerRig();
            var (grip, _) = CreateGrip();

            // Warmup all code paths before measuring GC.
            for (int cycle = 0; cycle < 2; cycle++)
                RunSlideCycle(ctrl, grip, camDyn);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

            for (int cycle = 0; cycle < 4; cycle++)
                RunSlideCycle(ctrl, grip, camDyn);

            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;
            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B GC across continuous sprint-slide-cancel cycles, got {allocated} B.");
        }

        private static void RunSlideCycle(CoopPlayerController ctrl, CoopFirstPersonWeaponGrip grip, CoopCameraDynamicsPresenter camDyn)
        {
            const float dt = 0.02f;
            for (int i = 0; i < 15; i++)
            {
                ctrl.StepTacticalSlide(dt, true, true, false, false, Vector3.forward);
                grip.SetSlideState(ctrl.IsSliding);
                grip.TickPose(dt, Vector3.forward * 7.8f, true, ctrl.IsSprinting, false, false, false, Vector2.zero);
                camDyn.TickDynamics(dt);
            }

            ctrl.StepTacticalSlide(dt, true, true, true, false, Vector3.forward);
            for (int i = 0; i < 15; i++)
            {
                bool cancel = i == 14;
                ctrl.StepTacticalSlide(dt, true, true, false, cancel, Vector3.forward);
                grip.SetSlideState(ctrl.IsSliding);
                grip.TickPose(dt, Vector3.forward * 9.0f, true, ctrl.IsSprinting, false, false, false, Vector2.zero);
                camDyn.TickDynamics(dt);
            }

            for (int i = 0; i < 32; i++)
            {
                ctrl.StepTacticalSlide(dt, true, true, false, false, Vector3.forward);
                grip.SetSlideState(ctrl.IsSliding);
                grip.TickPose(dt, Vector3.forward * 7.8f, true, ctrl.IsSprinting, false, false, false, Vector2.zero);
                camDyn.TickDynamics(dt);
            }
        }
    }
}
