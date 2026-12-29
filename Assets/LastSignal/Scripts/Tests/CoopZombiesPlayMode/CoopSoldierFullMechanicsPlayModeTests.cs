using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class CoopSoldierFullMechanicsPlayModeTests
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
        public IEnumerator EightWayDiagonals_And_FullPostureStances_MapCleanlyTo3PAnimator()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            var root = new GameObject("SoldierFullMechanicsHarness");
            _spawned.Add(root);
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();

            var bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            Assert.That(bodyCtrl.InitializeBody(catalog, null, null, null, null, cam), Is.True);
            yield return null;

            Animator anim = bodyCtrl.BodyAnimator;
            Assert.That(anim, Is.Not.Null);

            // Verify all 4 diagonals (FL, FR, BL, BR) across Stand, ADS, Crouch
            Vector3[] diagDirs =
            {
                new Vector3(0.707f, 0f, 0.707f),   // W+D (FR)
                new Vector3(-0.707f, 0f, 0.707f),  // W+A (FL)
                new Vector3(0.707f, 0f, -0.707f),  // S+D (BR)
                new Vector3(-0.707f, 0f, -0.707f)  // S+A (BL)
            };

            ThirdPersonStanceFlags[] modes =
            {
                ThirdPersonStanceFlags.None,
                ThirdPersonStanceFlags.AimingAds,
                ThirdPersonStanceFlags.Crouching,
                ThirdPersonStanceFlags.Crouching | ThirdPersonStanceFlags.AimingAds
            };

            for (int m = 0; m < modes.Length; m++)
            {
                for (int d = 0; d < diagDirs.Length; d++)
                {
                    Vector3 vel = diagDirs[d] * 5.4f;
                    ThirdPersonPostureSnapshot snap = bodyCtrl.StepLocalPosture(vel, 7.83f, 0f, modes[m], 0.05f);
                    Assert.That(Mathf.Sign(snap.SmoothedMoveX), Is.EqualTo(Mathf.Sign(vel.x)));
                    Assert.That(Mathf.Sign(snap.SmoothedMoveY), Is.EqualTo(Mathf.Sign(vel.z)));
                }
            }

            // Exercise discrete action triggers (Fire, Reload, Melee, Throw, Roll, Jump, HitReact, Equip, Misc, Social, IdleBreak, Death, Revive)
            bodyCtrl.SetExtendedAnimatorState(SoldierWeaponType.AssaultRifle, 4.5f, 60f, true, true, false, false, false);
            bodyCtrl.StepLocalPosture(Vector3.forward * 4f, 7.83f, 10f, ThirdPersonStanceFlags.Prone, 1f / 60f);
            bodyCtrl.TriggerFire(2);
            bodyCtrl.TriggerReload();
            bodyCtrl.TriggerMelee(4);
            bodyCtrl.TriggerThrowGrenade(1);
            bodyCtrl.TriggerJump(true);
            bodyCtrl.TriggerRoll();
            bodyCtrl.TriggerHitReact(3);
            bodyCtrl.TriggerEquip(4);
            bodyCtrl.TriggerMisc(3);
            bodyCtrl.TriggerSocial(2, fullBody: true);
            bodyCtrl.TriggerIdleBreak();
            bodyCtrl.TriggerDeath(2);
            bodyCtrl.TriggerRevive();
            yield return null;

            LogAssert.NoUnexpectedReceived();
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ProneCeilingObstruction_And_CameraNearClipSafety_WorksWithoutFloorClipping()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0f, -0.5f, 0f);
            floor.transform.localScale = new Vector3(20f, 1f, 20f);
            _spawned.Add(floor);

            var lowCeiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            lowCeiling.transform.position = new Vector3(0f, 1.35f, 0f);
            lowCeiling.transform.localScale = new Vector3(4f, 0.2f, 4f);
            _spawned.Add(lowCeiling);

            var playerGo = new GameObject("ProneTestPlayer");
            playerGo.transform.position = new Vector3(0f, 0.02f, 0f);
            _spawned.Add(playerGo);
            CharacterController cc = playerGo.AddComponent<CharacterController>();
            cc.height = 1.80f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.radius = 0.35f;

            var camGo = new GameObject("PlayerCam");
            camGo.transform.SetParent(playerGo.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.12f;

            var proneCtrl = playerGo.AddComponent<CoopProneAndPostureController>();
            Physics.SyncTransforms();
            yield return new WaitForFixedUpdate();

            // Enter Prone
            bool toggledOn = proneCtrl.TryToggleProne(
                playerGo.transform, cc, cam,
                isDowned: false, isDead: false, isGrounded: true, isSliding: false, isRolling: false,
                out _);
            Assert.That(toggledOn, Is.True);
            Assert.That(proneCtrl.IsProne, Is.True);
            Assert.That(cam.nearClipPlane, Is.LessThanOrEqualTo(PronePostureDomain.ProneSafeNearClipPlane + 0.001f));

            float safeEyeY = proneCtrl.ComputeSafeProneEyeHeight(playerGo.transform, cc);
            Assert.That(safeEyeY, Is.GreaterThanOrEqualTo(PronePostureDomain.ProneEyeHeightMeters));

            // Attempt exit under 1.25m low ceiling -> must step to Crouch (1.15m) instead of Standing (1.80m)!
            bool exited = proneCtrl.TryExitProne(playerGo.transform, cc, out bool exitToCrouch);
            Assert.That(exited, Is.True);
            Assert.That(exitToCrouch, Is.True, "Low ceiling must force Prone -> Crouch instead of Stand.");
            Assert.That(cam.nearClipPlane, Is.EqualTo(0.12f).Within(0.001f), "Original nearClipPlane must restore on exit.");
        }

        [UnityTest]
        public IEnumerator TacticalRoll_Drives3PRoll_WhileKeeping1PCameraFreeOf360Spin()
        {
            var go = new GameObject("RollTestPlayer");
            _spawned.Add(go);
            var rollCtrl = go.AddComponent<CoopTacticalRollController>();
            var stamina = new CoopStaminaDomain();
            yield return null;

            bool started = rollCtrl.TryStartRoll(
                Vector3.right, Vector3.forward, Vector3.right,
                stamina, isGrounded: true, isDowned: false, isDead: false, isSliding: false);
            Assert.That(started, Is.True);
            Assert.That(rollCtrl.IsRolling, Is.True);
            Assert.That(stamina.CurrentStamina, Is.EqualTo(CoopStaminaDomain.MaxStamina - TacticalRollDomain.RollStaminaCost).Within(0.01f));

            float maxDip = 0f;
            float maxAbsTilt = 0f;
            for (int i = 0; i < 40; i++)
            {
                TacticalRollSnapshot snap = rollCtrl.StepRoll(0.02f, 5.4f, out _);
                maxDip = Mathf.Max(maxDip, snap.CameraEyeDipOffsetMeters);
                maxAbsTilt = Mathf.Max(maxAbsTilt, Mathf.Abs(snap.CameraTiltRollDegrees));
                Assert.That(Mathf.Abs(snap.CameraTiltRollDegrees), Is.LessThanOrEqualTo(TacticalRollDomain.MaxCameraTiltRollDegrees + 0.01f),
                    "1P Camera must NEVER rotate 360 deg during Tactical Roll.");
            }

            Assert.That(maxDip, Is.GreaterThan(0.30f));
            Assert.That(maxAbsTilt, Is.GreaterThan(2f).And.LessThanOrEqualTo(12.01f));
            Assert.That(rollCtrl.IsRolling, Is.False);
            Assert.That(rollCtrl.CameraEyeDipOffsetMeters, Is.EqualTo(0f).Within(0.001f));
            Assert.That(rollCtrl.CameraTiltRollDegrees, Is.EqualTo(0f).Within(0.001f));
        }

        [Test]
        public void TurnInPlace_CoyoteJump_SocialCancel_And_CombatVariants_BehaveDeterministically()
        {
            // Turn-in-place +-45 deg threshold
            var turn = new TurnInPlaceDomain();
            turn.Reset(0f);
            turn.Step(60f, 0f, canTurnInPlace: true, dt: 0.016f);
            Assert.That(turn.ActiveTurnDirection, Is.EqualTo(1));
            for (int i = 0; i < 40; i++)
                turn.Step(60f, 0f, canTurnInPlace: true, dt: 0.02f);
            Assert.That(turn.ActiveTurnDirection, Is.EqualTo(0));
            Assert.That(Mathf.Abs(turn.VisualYawLagDegrees), Is.LessThan(4f));

            // Coyote time jump
            var coyote = new CoyoteJumpDomain();
            coyote.Reset();
            coyote.Step(0.05f, isGrounded: false, jumpPressedThisFrame: true);
            Assert.That(coyote.TryConsumeJump(isGrounded: false, horizontalSpeedMps: 0f, out bool isInPlace), Is.True);
            Assert.That(isInPlace, Is.True);

            // Social emote cancel
            var socialGo = new GameObject("SocialTest");
            _spawned.Add(socialGo);
            var social = socialGo.AddComponent<CoopSocialEmoteController>();
            social.TriggerEmote(SocialEmoteId.SaluteAssaultRifle, horizontalSpeedMps: 0f, isProne: false);
            Assert.That(social.IsEmotePlaying, Is.True);
            social.CancelActiveEmote();
            Assert.That(social.IsEmotePlaying, Is.False);

            // Combat variants
            byte meleeToggle = 0;
            Assert.That(SoldierCombatVariantDomain.ResolveMeleeVariant(SoldierWeaponType.Sidearm, false, false, ref meleeToggle), Is.EqualTo(0));
            Assert.That(SoldierCombatVariantDomain.ResolveMeleeVariant(SoldierWeaponType.Sidearm, false, false, ref meleeToggle), Is.EqualTo(1));
            Assert.That(SoldierCombatVariantDomain.ResolveMeleeVariant(SoldierWeaponType.AssaultRifle, false, false, ref meleeToggle), Is.EqualTo(2));
            Assert.That(SoldierCombatVariantDomain.ResolveMeleeVariant(SoldierWeaponType.Rifle, true, false, ref meleeToggle), Is.EqualTo(3));
            Assert.That(SoldierCombatVariantDomain.ResolveMeleeVariant(SoldierWeaponType.Sidearm, false, true, ref meleeToggle), Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator SteadyState_ExtendedControllers_AllocateZeroBytesPerFrame()
        {
#if UNITY_EDITOR
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            var root = new GameObject("ZeroGcExtendedHarness");
            _spawned.Add(root);
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(root.transform, false);
            Camera cam = camGo.AddComponent<Camera>();

            var bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            Assert.That(bodyCtrl.InitializeBody(catalog, null, null, null, null, cam), Is.True);
            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_ar556_carbine"));

            var roll = root.AddComponent<CoopTacticalRollController>();
            var turn = root.AddComponent<CoopTurnInPlaceDriver>();
            var swap = root.AddComponent<CoopWeaponSwapAndMiscDriver>();
            var idle = root.AddComponent<CoopIdleVariationDriver>();
            swap.Configure(bodyCtrl);
            yield return null;

            // Warmup
            bodyCtrl.SetExtendedAnimatorState(SoldierWeaponType.AssaultRifle, 0f, 0f, false, false, false, false, false);
            bodyCtrl.StepLocalPosture(Vector3.forward * 3f, 7.83f, 5f, ThirdPersonStanceFlags.None, 1f / 60f);

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int f = 0; f < 60; f++)
            {
                roll.StepRoll(1f / 60f, 5.4f, out _);
                turn.StepTurn(10f, 3f, true, 1f / 60f, bodyCtrl.ThirdPersonBodyRoot);
                swap.TickSwap(1f / 60f);
                idle.StepIdle(1f / 60f, 3f, true, false, false, false, false, false, false, false);
                bodyCtrl.SetExtendedAnimatorState(SoldierWeaponType.AssaultRifle, 0f, turn.TurnAngleParamDegrees, false, false, idle.IsRelaxedIdle, false, false);
                bodyCtrl.StepLocalPosture(Vector3.forward * 3f, 7.83f, 5f, ThirdPersonStanceFlags.None, 1f / 60f);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(after - before, Is.EqualTo(0L), "Extended controllers + StepLocalPosture must allocate 0 B/frame.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator ProneAndDowned_Drop3PBodyToFloor_AndKeepWeaponAndFlashlightGroundedAtHand()
        {
#if UNITY_EDITOR
            CoopDualRigLayers.RefreshCache();
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(
                "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset");
            Assert.That(catalog, Is.Not.Null);

            var root = new GameObject("ProneDownedGroundedRigHarness");
            _spawned.Add(root);

            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(root.transform, false);
            Camera baseCam = camGo.AddComponent<Camera>();

            var fpRoot = new GameObject("WeaponHolder");
            fpRoot.transform.SetParent(camGo.transform, false);
            var fpMuzzle = new GameObject("FpMuzzle").transform;
            fpMuzzle.SetParent(fpRoot.transform, false);

            var spotGo = new GameObject("FlashlightSpot");
            spotGo.transform.SetParent(root.transform, false);
            Light spotLight = spotGo.AddComponent<Light>();
            spotLight.type = LightType.Spot;

            var camCfg = root.AddComponent<CoopCameraStackConfigurator>();
            camCfg.Configure(baseCam, null, camGo.transform, 90f, isLocalOwner: true);

            var bodyCtrl = root.AddComponent<CoopThirdPersonBodyController>();
            Assert.That(bodyCtrl.InitializeBody(catalog, fpRoot.transform, null, null, null, baseCam), Is.True);
            bodyCtrl.SetExternalDualRigVisibilityManaged(true);

            var router = root.AddComponent<CoopDualRigFlashlightRouter>();
            router.Configure(null, spotLight, fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);

            var vis = root.AddComponent<CoopDualRigVisibilityController>();
            vis.Configure(
                fpRoot.transform,
                bodyCtrl.ThirdPersonBodyRoot,
                camCfg,
                router,
                bodyCtrl.SpawnedBodyInstance.transform);

            yield return null;

            CoopTacticalAnimationRigDriver rig = bodyCtrl.TacticalRigDriver;
            Animator anim = bodyCtrl.BodyAnimator;
            Transform hips = anim.GetBoneTransform(HumanBodyBones.Hips);
            Assert.That(hips, Is.Not.Null);

            vis.ApplyState(isLocalOwner: true, isThirdPersonDebugActive: true, isDeadOrSpectating: false, isFlashlightEnabled: true);

            // 1. Standing baseline -> weapon pivot & spotlight stay at chest/shoulder height (~1.30m)
            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m9_9mm"));
            router.UpdateWeaponSockets(fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);
            vis.NotifyHierarchyChanged();
            bodyCtrl.SetExtendedAnimatorState(SoldierWeaponType.Sidearm, 0f, 0f, false, false, false, false, false);
            for (int f = 0; f < 10; f++)
            {
                bodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.None, 1f / 30f);
                yield return null;
            }
            Assert.That(rig.WeaponAimPivot.position.y, Is.GreaterThan(1.15f));
            Assert.That(spotLight.transform.position.y, Is.GreaterThan(1.15f));

            // 2. Prone across Sidearm, Shotgun, and Assault Rifle -> body drops to floor AND weapon/light track hand!
            var proneWeapons = new (string id, SoldierWeaponType wt)[]
            {
                ("wpn_m9_9mm", SoldierWeaponType.Sidearm),
                ("wpn_m870_pump", SoldierWeaponType.Rifle),
                ("wpn_arc_disruptor", SoldierWeaponType.AssaultRifle)
            };

            for (int w = 0; w < proneWeapons.Length; w++)
            {
                bodyCtrl.EquipWorldWeapon(new WeaponId(proneWeapons[w].id));
                router.UpdateWeaponSockets(fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);
                vis.NotifyHierarchyChanged();
                bodyCtrl.SetExtendedAnimatorState(proneWeapons[w].wt, 0f, 0f, false, false, false, false, false);

                float proneElapsed = 0f;
                while (proneElapsed < 2.5f)
                {
                    float dt = Time.deltaTime;
                    proneElapsed += dt;
                    bodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.Prone, dt);
                    yield return null;
                    if (hips.position.y < 0.35f && proneElapsed >= 0.70f)
                        break;
                }

                CoopWeaponSocketProfile profile = rig.ActiveWeaponProfile;
                Assert.That(hips.position.y, Is.LessThan(0.45f), $"3P hips must lie near floor in Prone ({proneWeapons[w].id}).");
                Assert.That(rig.WeaponAimPivot.position.y, Is.InRange(0.12f, 0.45f), $"Weapon pivot floated in Prone ({proneWeapons[w].id}).");
                Assert.That(spotLight.transform.position.y, Is.LessThan(0.45f), $"Flashlight SpotLight floated in Prone ({proneWeapons[w].id}).");
                Assert.That(Vector3.Distance(spotLight.transform.position, profile.FlashlightSocket.position), Is.LessThan(0.02f));
                Assert.That(profile.Muzzle.forward.z, Is.GreaterThan(0.70f), $"Prone weapon/light must shine forward ({proneWeapons[w].id}).");
            }

            // 3. Standing ADS + Wounded -> Downed -> must drop cleanly to Prone/Downed on floor with M9 & light grounded!
            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_arc_disruptor"));
            router.UpdateWeaponSockets(fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);
            vis.NotifyHierarchyChanged();
            bodyCtrl.SetExtendedAnimatorState(SoldierWeaponType.AssaultRifle, 0f, 0f, false, isWounded: true, false, false, false);
            float standElapsed = 0f;
            while (standElapsed < 2.5f)
            {
                float dt = Time.deltaTime;
                standElapsed += dt;
                bodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.AimingAds, dt);
                yield return null;
                if (hips.position.y > 0.78f && standElapsed >= 0.65f)
                    break;
            }
            Assert.That(hips.position.y, Is.GreaterThan(0.75f));

            // Now enter Downed (Sidearm)
            bodyCtrl.EquipWorldWeapon(new WeaponId("wpn_m9_9mm"));
            router.UpdateWeaponSockets(fpMuzzle, bodyCtrl.ActiveWorldWeaponFlashlightSocket);
            vis.NotifyHierarchyChanged();
            bodyCtrl.SetExtendedAnimatorState(SoldierWeaponType.Sidearm, 0f, 0f, false, isWounded: false, false, false, false);
            float downedElapsed = 0f;
            while (downedElapsed < 2.5f)
            {
                float dt = Time.deltaTime;
                downedElapsed += dt;
                bodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.Downed, dt);
                yield return null;
                if (hips.position.y < 0.35f && downedElapsed >= 0.70f)
                    break;
            }

            CoopWeaponSocketProfile downedProfile = rig.ActiveWeaponProfile;
            Assert.That(hips.position.y, Is.LessThan(0.45f), "3P hips must drop to floor from ADS/Wounded when Downed.");
            Assert.That(rig.WeaponAimPivot.position.y, Is.InRange(0.12f, 0.45f), "3P Downed weapon pivot must NOT float at standing height.");
            Assert.That(spotLight.transform.position.y, Is.LessThan(0.45f), "3P Downed Flashlight SpotLight must NOT float at standing height.");
            Assert.That(downedProfile.Muzzle.forward.z, Is.GreaterThan(0.70f));

            // 4. Revive recovery back to Standing
            float reviveElapsed = 0f;
            while (reviveElapsed < 2.5f)
            {
                float dt = Time.deltaTime;
                reviveElapsed += dt;
                bodyCtrl.StepLocalPosture(Vector3.zero, 7.5f, 0f, ThirdPersonStanceFlags.None, dt);
                yield return null;
                if (hips.position.y > 0.78f && reviveElapsed >= 0.70f)
                    break;
            }
            Assert.That(hips.position.y, Is.GreaterThan(0.75f), "3P hips must recover back to standing after revive.");
            Assert.That(rig.WeaponAimPivot.position.y, Is.GreaterThan(1.15f), "3P weapon pivot must recover to standing height after revive.");
#else
            yield return null;
#endif
        }

        [UnityTest]
        public IEnumerator TacticalRoll_1PCameraDynamicsAndWeaponGrip_ApplyBoundedTiltAndTuck_Without360Spin()
        {
            var root = new GameObject("Roll1PVisualTestRoot");
            _spawned.Add(root);

            var pitchPivot = new GameObject("CameraPitchPivot").transform;
            pitchPivot.SetParent(root.transform, false);
            var visualRoot = new GameObject("VisualCameraRoot").transform;
            visualRoot.SetParent(pitchPivot, false);
            var cam = visualRoot.gameObject.AddComponent<Camera>();

            var holder = new GameObject("WeaponHolder").transform;
            holder.SetParent(visualRoot, false);
            var grip = holder.gameObject.AddComponent<CoopFirstPersonWeaponGrip>();
            var m9Id = new WeaponId("wpn_m9_9mm");
            grip.BindRig(null, m9Id, BalanceCatalog.CreateDefaultV2().GetBallistics(m9Id), holder);
            yield return null;

            // Baseline hip position
            grip.TickPose(0.1f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            float baselineY = grip.CurrentLocalPosition.y;

            // Peak roll tuck (progress = 0.5 -> sin(pi*0.5) = 1.0)
            grip.SetRollState(true, 0.5f, 1f);
            for (int i = 0; i < 10; i++)
                grip.TickPose(0.02f, Vector3.forward * 7f, true, false, false, false, false, Vector2.zero);

            Assert.That(grip.CurrentRollTuckWeight, Is.GreaterThan(0.5f));
            Assert.That(grip.CurrentLocalPosition.y, Is.LessThan(baselineY - 0.12f),
                "1P weapon grip must tuck noticeably downward during Tactical Roll.");

            // Roll controller bounded tilt/nod check (must never spin 360 deg)
            var rollCtrl = root.AddComponent<CoopTacticalRollController>();
            bool started = rollCtrl.TryStartRoll(Vector3.right, Vector3.forward, Vector3.right, null, true, false, false, false);
            Assert.That(started, Is.True);

            float maxTilt = 0f;
            float maxNod = 0f;
            for (int i = 0; i < 35; i++)
            {
                rollCtrl.StepRoll(0.02f, 5.4f, out _);
                maxTilt = Mathf.Max(maxTilt, Mathf.Abs(rollCtrl.CameraTiltRollDegrees));
                maxNod = Mathf.Max(maxNod, rollCtrl.CameraPitchNodDegrees);
                Assert.That(Mathf.Abs(rollCtrl.CameraTiltRollDegrees), Is.LessThanOrEqualTo(TacticalRollDomain.MaxCameraTiltRollDegrees + 0.01f));
                Assert.That(rollCtrl.CameraPitchNodDegrees, Is.LessThanOrEqualTo(9f));
            }
            Assert.That(maxTilt, Is.GreaterThan(4f), "1P roll must produce visible bounded tilt.");
            Assert.That(maxNod, Is.GreaterThan(3f), "1P roll must produce visible bounded forward pitch nod.");

            // Clean recovery back to 0 + zero-GC verification
            grip.SetRollState(false, 0f, 1f);
            for (int i = 0; i < 20; i++)
                grip.TickPose(0.02f, Vector3.zero, true, false, false, false, false, Vector2.zero);
            Assert.That(grip.CurrentRollTuckWeight, Is.LessThan(0.01f));

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 30; i++)
                grip.TickPose(1f / 60f, Vector3.forward, true, false, false, false, false, Vector2.zero);
            long after = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L));
        }
    }
}
