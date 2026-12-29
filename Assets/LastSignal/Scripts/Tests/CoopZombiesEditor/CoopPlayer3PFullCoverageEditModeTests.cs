using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopPlayer3PFullCoverageEditModeTests
    {
        [Test]
        public void RebuildCoopPlayer3PAnimator_BindsAll213InPlaceMaleClips_ZeroUnused_And213FemaleOverrides()
        {
            CoopPlayer3PAnimatorRebuildUtility.RebuildAll();

            CoopPlayer3PAnimatorRebuildUtility.AuditResult audit = CoopPlayer3PAnimatorRebuildUtility.AuditPackClips();
            Assert.AreEqual(275, audit.TotalMaleFiles, "Expected 275 total Male FBX files.");
            Assert.AreEqual(213, audit.InPlaceFbxPaths.Count, "Expected 213 In-Place Male FBX files.");
            Assert.AreEqual(62, audit.RootMotionFbxPaths.Count, "Expected 62 Root Motion [RM] twin files.");

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                CoopPlayer3PAnimatorRebuildUtility.ControllerPath);
            Assert.IsNotNull(controller, "AC_CoopPlayer_3P.controller must exist.");
            Assert.AreEqual(3, controller.layers.Length, "AC_CoopPlayer_3P must have BaseLocomotion, UpperBody, Additive_Reactions.");
            Assert.AreEqual("BaseLocomotion", controller.layers[0].name);
            Assert.AreEqual("UpperBody", controller.layers[1].name);
            Assert.IsNotNull(controller.layers[1].avatarMask);
            Assert.AreEqual("Additive_Reactions", controller.layers[2].name);
            Assert.AreEqual(AnimatorLayerBlendingMode.Additive, controller.layers[2].blendingMode);

            var boundClips = new HashSet<AnimationClip>(controller.animationClips);
            int unusedCount = 0;
            for (int i = 0; i < audit.InPlaceFbxPaths.Count; i++)
            {
                string path = audit.InPlaceFbxPaths[i];
                AnimationClip clip = LoadFirstClip(path);
                Assert.IsNotNull(clip, $"Missing clip inside {path}");
                if (!boundClips.Contains(clip))
                    unusedCount++;
            }
            Assert.AreEqual(0, unusedCount, "Zero In-Place Male clips may remain unused in AC_CoopPlayer_3P.controller.");

            AnimatorOverrideController femaleOverride = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(
                CoopPlayer3PAnimatorRebuildUtility.FemaleOverridePath);
            Assert.IsNotNull(femaleOverride, "AC_CoopPlayer_3P_Female.overrideController must exist.");
            var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
            femaleOverride.GetOverrides(pairs);
            Assert.GreaterOrEqual(pairs.Count, 213, "Female override must cover all 213 Male clips.");
            for (int i = 0; i < pairs.Count; i++)
                Assert.IsNotNull(pairs[i].Value, $"Female override clip missing for {pairs[i].Key?.name}");

            GameObject survivorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                CoopPlayer3PAnimatorRebuildUtility.SurvivorPrefabPath);
            Assert.IsNotNull(survivorPrefab, "PF_Survivor_3P_Starter.prefab must exist.");
            Animator prefabAnim = survivorPrefab.GetComponentInChildren<Animator>(true);
            Assert.IsNotNull(prefabAnim);
            Assert.AreSame(controller, prefabAnim.runtimeAnimatorController,
                "PF_Survivor_3P_Starter.prefab Animator must reference rebuilt AC_CoopPlayer_3P.controller.");
        }

        [Test]
        public void AC_CoopPlayer_3P_HasRequiredParametersAnd8WayBlendTrees()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                CoopPlayer3PAnimatorRebuildUtility.ControllerPath);
            if (controller == null)
            {
                CoopPlayer3PAnimatorRebuildUtility.RebuildAll();
                controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(
                    CoopPlayer3PAnimatorRebuildUtility.ControllerPath);
            }
            Assert.IsNotNull(controller);

            var paramNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (AnimatorControllerParameter p in controller.parameters)
                paramNames.Add(p.name);

            string[] required =
            {
                "MoveX", "MoveY", "MoveSpeed", "Speed", "Stance", "IsAiming", "IsSprinting",
                "IsCrouching", "IsProne", "IsSliding", "IsRolling", "IsGrounded", "IsDowned",
                "IsDead", "IsWounded", "IsRelaxedIdle", "VerticalVelocity", "AimPitch",
                "WeaponType", "TurnAngle", "FireVariant", "MeleeVariant", "ThrowVariant",
                "DamageDir", "DeathVariant", "EquipActionId", "MiscActionId", "SocialId",
                "TrigFire", "TrigReload", "TrigMelee", "TrigThrowGrenade", "TrigJump",
                "TrigJumpInPlace", "TrigRoll", "TrigHitReact", "TrigDeath", "TrigRevive",
                "TrigEquip", "TrigMisc", "TrigSocial", "TrigSocialFullBody", "TrigIdleBreak"
            };
            for (int i = 0; i < required.Length; i++)
                Assert.IsTrue(paramNames.Contains(required[i]), $"Missing Animator parameter '{required[i]}'");

            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            Assert.IsNotNull(baseSm.defaultState, "BaseLocomotion defaultState must not be null.");
            Assert.AreEqual("Locomotion_Stand", baseSm.defaultState.name, "BaseLocomotion defaultState must be Locomotion_Stand.");
            AssertBlendTreeHasChildren(baseSm, "Locomotion_Stand", 22);
            AssertBlendTreeHasChildren(baseSm, "Locomotion_ADS", 17);
            AssertBlendTreeHasChildren(baseSm, "Locomotion_Crouch", 9);
            AssertBlendTreeHasChildren(baseSm, "Locomotion_Crouch_ADS", 9);
        }

        private static void AssertBlendTreeHasChildren(AnimatorStateMachine sm, string stateName, int expectedMinChildren)
        {
            foreach (ChildAnimatorState cs in sm.states)
            {
                if (cs.state.name == stateName)
                {
                    var bt = cs.state.motion as BlendTree;
                    Assert.IsNotNull(bt, $"{stateName} must use a BlendTree.");
                    Assert.AreEqual(BlendTreeType.FreeformDirectional2D, bt.blendType, $"{stateName} must be 2D Freeform Directional.");
                    Assert.GreaterOrEqual(bt.children.Length, expectedMinChildren, $"{stateName} child count too low.");
                    return;
                }
            }
            Assert.Fail($"State '{stateName}' not found on BaseLocomotion.");
        }

        private static AnimationClip LoadFirstClip(string fbxPath)
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }
            return null;
        }
    }
}
