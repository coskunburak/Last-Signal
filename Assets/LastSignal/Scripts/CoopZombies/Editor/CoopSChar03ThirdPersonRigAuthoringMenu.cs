using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S-CHAR-03 Editor authoring pipeline:
    /// 1) Creates M_Survivor_3P_Starter_URPLit.mat (URP/Lit + PolygonStarter_01.png)
    /// 2) Creates Mask_UpperBody.mask (Spine/Chest/Shoulders/Arms/Hands/Head enabled; Pelvis/Legs disabled)
    /// 3) Builds AC_Survivor_3P.controller (Base 8-way Locomotion + Sprint/Crouch/Airborne/Downed/Reviving & UpperBody layer)
    /// 4) Builds PF_Survivor_3P_Starter.prefab from POLYGON Starter Pack SM_Chr_Male_01 with RigBuilder,
    ///    UpperChest & Head Aim Pitch MultiAimConstraints, RightHandWeaponMount, and LeftHandWeaponIK TwoBoneIKConstraint
    /// 5) Registers PF_Survivor_3P_Starter.prefab in CoopPolygonThemeCatalog.asset (D-001 indirection)
    /// </summary>
    public static class CoopSChar03ThirdPersonRigAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/S-CHAR-03: Build 3P Survivor Prefab, AC_Survivor_3P & Mask";
        private const string StarterCharPrefabPath = "Assets/ThirdParty/Synty/PolygonStarter/Prefabs/Characters/SM_Chr_Male_01.prefab";
        private const string StarterTexturePath = "Assets/ThirdParty/Synty/PolygonStarter/Textures/PolygonStarter_01.png";
        private const string MaleAnimsDir = "Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Male";
        private const string MaskedPosesDir = "Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Masked Poses";

        private const string MaterialsDir = "Assets/LastSignal/Materials";
        private const string SurvivorMatPath = "Assets/LastSignal/Materials/M_Survivor_3P_Starter_URPLit.mat";
        private const string AnimationDir = "Assets/LastSignal/Animation";
        private const string UpperMaskPath = "Assets/LastSignal/Animation/Mask_UpperBody.mask";
        private const string ControllerPath = "Assets/LastSignal/Animation/AC_Survivor_3P.controller";
        private const string CharactersPrefabDir = "Assets/LastSignal/Prefabs/Characters";
        private const string SurvivorPrefabPath = "Assets/LastSignal/Prefabs/Characters/PF_Survivor_3P_Starter.prefab";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        [MenuItem(MenuPath)]
        public static void BuildAllSChar03Assets()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(AnimationDir);
            EnsureFolder(CharactersPrefabDir);

            Material mat = BuildOrUpdateSurvivorMaterial();
            AvatarMask upperMask = BuildOrUpdateUpperBodyMask();
            AnimatorController controller = BuildOrUpdateAnimatorController(upperMask);
            GameObject survivorPrefab = BuildOrUpdateSurvivorPrefab(mat, controller);
            RegisterCatalogEntry(survivorPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[S-CHAR-03] Built {SurvivorMatPath}, {UpperMaskPath}, {ControllerPath}, {SurvivorPrefabPath}, and updated {ThemeCatalogPath}.");
        }

        private static Material BuildOrUpdateSurvivorMaterial()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                throw new InvalidOperationException("[S-CHAR-03] Missing 'Universal Render Pipeline/Lit' shader.");

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(StarterTexturePath);
            if (albedo == null)
                throw new InvalidOperationException($"[S-CHAR-03] Missing POLYGON Starter texture at {StarterTexturePath}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(SurvivorMatPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = "M_Survivor_3P_Starter_URPLit" };
                AssetDatabase.CreateAsset(mat, SurvivorMatPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", albedo);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.22f);
            mat.SetFloat("_Surface", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static AvatarMask BuildOrUpdateUpperBodyMask()
        {
            if (File.Exists(UpperMaskPath))
                AssetDatabase.DeleteAsset(UpperMaskPath);

            var mask = new AvatarMask();
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Root, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightLeg, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFootIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFootIK, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftHandIK, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightHandIK, true);

            AssetDatabase.CreateAsset(mask, UpperMaskPath);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static AnimatorController BuildOrUpdateAnimatorController(AvatarMask upperMask)
        {
            if (File.Exists(ControllerPath))
                AssetDatabase.DeleteAsset(ControllerPath);

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            // Parameters matching CoopThirdPersonRigController StringToHash IDs
            controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveY", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveSpeed", AnimatorControllerParameterType.Float);
            controller.AddParameter("AimPitch", AnimatorControllerParameterType.Float);
            controller.AddParameter("WeaponArchetype", AnimatorControllerParameterType.Int);
            controller.AddParameter("IsSprinting", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsCrouching", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsAds", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsDowned", AnimatorControllerParameterType.Bool);
            controller.AddParameter("IsReviving", AnimatorControllerParameterType.Bool);
            controller.AddParameter("TrigFire", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TrigReload", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TrigMelee", AnimatorControllerParameterType.Trigger);

            // Default IsGrounded to true so fresh instances stay standing instead of transitioning into Fall01
            AnimatorControllerParameter[] initParams = controller.parameters;
            for (int p = 0; p < initParams.Length; p++)
            {
                if (initParams[p].name == "IsGrounded")
                {
                    initParams[p].defaultBool = true;
                    break;
                }
            }
            controller.parameters = initParams;

            // Load clips
            AnimationClip idle = ExtractClip(MaleAnimsDir + "/Idles/HumanM@MilitaryIdle01.fbx");
            AnimationClip walkF = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Forward.fbx");
            AnimationClip walkFR = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_ForwardRight.fbx");
            AnimationClip walkR = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Right.fbx");
            AnimationClip walkBR = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_BackwardRight.fbx");
            AnimationClip walkB = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Backward.fbx");
            AnimationClip walkBL = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_BackwardLeft.fbx");
            AnimationClip walkL = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Left.fbx");
            AnimationClip walkFL = ExtractClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_ForwardLeft.fbx");

            AnimationClip sprintF = ExtractClip(MaleAnimsDir + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx");
            AnimationClip crouchIdle = ExtractClip(MaleAnimsDir + "/Movement/Crouch/HumanM@Crouch01_Idle.fbx");
            AnimationClip crouchF = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Forward.fbx");
            AnimationClip crouchFR = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_ForwardRight.fbx");
            AnimationClip crouchR = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Right.fbx");
            AnimationClip crouchBR = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_BackwardRight.fbx");
            AnimationClip crouchB = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Backward.fbx");
            AnimationClip crouchBL = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_BackwardLeft.fbx");
            AnimationClip crouchL = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Left.fbx");
            AnimationClip crouchFL = ExtractClip(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_ForwardLeft.fbx");

            AnimationClip fall = ExtractClip(MaleAnimsDir + "/Movement/Jump/HumanM@Fall01.fbx");
            AnimationClip proneIdle = ExtractClip(MaleAnimsDir + "/Movement/Prone/HumanM@Prone01_Idle01.fbx");
            AnimationClip proneCrawl = ExtractClip(MaleAnimsDir + "/Movement/Prone/Crawling/HumanM@Prone01_Crawling01_Forward01.fbx");

            AnimationClip pistolIdle = ExtractClip(MaleAnimsDir + "/Combat/Gun/HumanM@Gun_Aim01.fbx");
            AnimationClip pistolFire = ExtractClip(MaleAnimsDir + "/Combat/Gun/HumanM@Gun_Aim01_Shoot01.fbx");
            AnimationClip pistolReload = ExtractClip(MaleAnimsDir + "/Combat/Gun/HumanM@Gun_Reload01.fbx");

            AnimationClip rifleIdle = ExtractClip(MaleAnimsDir + "/Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01.fbx");
            AnimationClip rifleFire = ExtractClip(MaleAnimsDir + "/Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01_Shoot01.fbx");
            AnimationClip rifleReload = ExtractClip(MaleAnimsDir + "/Combat/AssaultRifle/HumanM@AssaultRifle_Reload01.fbx");
            AnimationClip meleeStrike = ExtractClip(MaleAnimsDir + "/Combat/1H/HumanM@Attack1H01_R.fbx");

            // Layer 0: Base Locomotion
            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            var locoTree = new BlendTree
            {
                name = "BT_8WayLocomotion",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveY",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(locoTree, controller);
            locoTree.AddChild(idle, new Vector2(0f, 0f));
            Add8WayRing(locoTree, 1f, walkF, walkFR, walkR, walkBR, walkB, walkBL, walkL, walkFL);

            AnimatorState locoState = baseSm.AddState("Locomotion", new Vector3(240f, 0f, 0f));
            locoState.motion = locoTree;
            locoState.writeDefaultValues = true;
            baseSm.defaultState = locoState;

            AnimatorState sprintState = baseSm.AddState("Sprint", new Vector3(500f, 0f, 0f));
            sprintState.motion = sprintF;
            sprintState.writeDefaultValues = true;

            var crouchTree = new BlendTree
            {
                name = "BT_Crouch8Way",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveY",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(crouchTree, controller);
            crouchTree.AddChild(crouchIdle, new Vector2(0f, 0f));
            Add8WayRing(crouchTree, 1f, crouchF, crouchFR, crouchR, crouchBR, crouchB, crouchBL, crouchL, crouchFL);

            AnimatorState crouchState = baseSm.AddState("Crouch", new Vector3(240f, 110f, 0f));
            crouchState.motion = crouchTree;
            crouchState.writeDefaultValues = true;

            AnimatorState airborneState = baseSm.AddState("Airborne", new Vector3(500f, 110f, 0f));
            airborneState.motion = fall;
            airborneState.writeDefaultValues = true;

            var downedTree = new BlendTree
            {
                name = "BT_DownedCrawl",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "MoveSpeed",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(downedTree, controller);
            downedTree.AddChild(proneIdle, 0f);
            downedTree.AddChild(proneCrawl, 0.5f);

            AnimatorState downedState = baseSm.AddState("Downed", new Vector3(240f, 220f, 0f));
            downedState.motion = downedTree;
            downedState.writeDefaultValues = true;

            AnimatorState revivingState = baseSm.AddState("Reviving", new Vector3(500f, 220f, 0f));
            revivingState.motion = crouchIdle;
            revivingState.writeDefaultValues = true;

            // Base Layer Transitions
            AddTransition(locoState, sprintState, 0.12f,
                CondTrue("IsSprinting"), CondFalse("IsCrouching"), CondTrue("IsGrounded"), CondFalse("IsDowned"));
            AddTransition(sprintState, locoState, 0.12f, CondFalse("IsSprinting"));
            AddTransition(sprintState, crouchState, 0.12f, CondTrue("IsCrouching"));

            AddTransition(locoState, crouchState, 0.12f, CondTrue("IsCrouching"), CondFalse("IsDowned"));
            AddTransition(crouchState, locoState, 0.12f, CondFalse("IsCrouching"));

            AddTransition(locoState, airborneState, 0.08f, CondFalse("IsGrounded"), CondFalse("IsDowned"));
            AddTransition(sprintState, airborneState, 0.08f, CondFalse("IsGrounded"), CondFalse("IsDowned"));
            AddTransition(airborneState, locoState, 0.10f, CondTrue("IsGrounded"));

            AnimatorStateTransition anyToDowned = baseSm.AddAnyStateTransition(downedState);
            anyToDowned.hasExitTime = false;
            anyToDowned.duration = 0.15f;
            anyToDowned.canTransitionToSelf = false;
            anyToDowned.AddCondition(AnimatorConditionMode.If, 0f, "IsDowned");
            AddTransition(downedState, locoState, 0.18f, CondFalse("IsDowned"));

            AddTransition(locoState, revivingState, 0.12f, CondTrue("IsReviving"), CondFalse("IsDowned"));
            AddTransition(crouchState, revivingState, 0.12f, CondTrue("IsReviving"), CondFalse("IsDowned"));
            AddTransition(revivingState, locoState, 0.12f, CondFalse("IsReviving"));

            // Layer 1: UpperBody Override with Mask_UpperBody
            controller.AddLayer("UpperBody");
            AnimatorControllerLayer[] layers = controller.layers;
            layers[1].avatarMask = upperMask;
            layers[1].defaultWeight = 1f;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;

            AnimatorStateMachine upperSm = controller.layers[1].stateMachine;
            AnimatorState pistolIdleState = AddClipState(upperSm, "Pistol_Idle", pistolIdle, new Vector3(240f, 0f, 0f));
            AnimatorState rifleIdleState = AddClipState(upperSm, "Rifle_Idle", rifleIdle, new Vector3(240f, 110f, 0f));
            upperSm.defaultState = pistolIdleState;

            AddTransition(pistolIdleState, rifleIdleState, 0.12f, CondNotEqual("WeaponArchetype", 0));
            AddTransition(rifleIdleState, pistolIdleState, 0.12f, CondEqual("WeaponArchetype", 0));

            AnimatorState pistolFireState = AddClipState(upperSm, "Pistol_Fire", pistolFire, new Vector3(500f, -40f, 0f));
            AnimatorState rifleFireState = AddClipState(upperSm, "Rifle_Fire", rifleFire, new Vector3(500f, 40f, 0f));
            AnimatorState pistolReloadState = AddClipState(upperSm, "Pistol_Reload", pistolReload, new Vector3(500f, 120f, 0f));
            AnimatorState rifleReloadState = AddClipState(upperSm, "Rifle_Reload", rifleReload, new Vector3(500f, 200f, 0f));
            AnimatorState meleeState = AddClipState(upperSm, "Melee_Strike", meleeStrike, new Vector3(500f, 280f, 0f));

            AddAnyStateTrigger(upperSm, pistolFireState, pistolIdleState, "TrigFire", CondEqual("WeaponArchetype", 0));
            AddAnyStateTrigger(upperSm, rifleFireState, rifleIdleState, "TrigFire", CondNotEqual("WeaponArchetype", 0));
            AddAnyStateTrigger(upperSm, pistolReloadState, pistolIdleState, "TrigReload", CondEqual("WeaponArchetype", 0));
            AddAnyStateTrigger(upperSm, rifleReloadState, rifleIdleState, "TrigReload", CondNotEqual("WeaponArchetype", 0));
            AddAnyStateTrigger(upperSm, meleeState, pistolIdleState, "TrigMelee");

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static GameObject BuildOrUpdateSurvivorPrefab(Material mat, AnimatorController controller)
        {
            GameObject sourcePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StarterCharPrefabPath);
            if (sourcePrefab == null)
                throw new InvalidOperationException($"[S-CHAR-03] Missing POLYGON Starter character at {StarterCharPrefabPath}");

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
            instance.name = "PF_Survivor_3P_Starter";

            try
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                // Strip colliders and normalize Layer 0 + URP Lit material
                Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                    Object.DestroyImmediate(colliders[i]);

                Transform[] allTransforms = instance.GetComponentsInChildren<Transform>(true);
                for (int i = 0; i < allTransforms.Length; i++)
                    allTransforms[i].gameObject.layer = 0;

                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0)
                    throw new InvalidOperationException("[S-CHAR-03] POLYGON Starter character has no Renderer components.");

                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    int count = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                    var mats = new Material[count];
                    for (int m = 0; m < count; m++)
                        mats[m] = mat;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.receiveShadows = true;
                    if (r is SkinnedMeshRenderer smr)
                        smr.updateWhenOffscreen = true;
                }

                Animator animator = instance.GetComponent<Animator>() ?? instance.GetComponentInChildren<Animator>(true);
                if (animator == null)
                    throw new InvalidOperationException("[S-CHAR-03] Missing Animator on POLYGON Starter character.");
                if (!animator.isHuman || animator.avatar == null)
                    throw new InvalidOperationException("[S-CHAR-03] POLYGON Starter character Animator must use a valid Humanoid Avatar.");

                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                Transform upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest)
                    ?? animator.GetBoneTransform(HumanBodyBones.Chest);
                Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
                Transform leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                Transform leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                Transform leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
                Transform rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

                if (upperChest == null || head == null || leftUpperArm == null || leftLowerArm == null || leftHand == null || rightHand == null)
                    throw new InvalidOperationException("[S-CHAR-03] Failed to resolve required Humanoid bones on POLYGON Starter character.");

                // Calibrate RightHandWeaponMount & LeftHandIK rotation offset from sampled shouldered rifle aim pose
                (Vector3 mountLocalPos, Quaternion mountLocalRot, Vector3 leftHandRotOffsetEuler) =
                    CalibrateWeaponMountFromPose(sourcePrefab, MaleAnimsDir + "/Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01.fbx");

                var rightMountGo = new GameObject("RightHandWeaponMount");
                rightMountGo.transform.SetParent(rightHand, false);
                rightMountGo.transform.localPosition = mountLocalPos;
                rightMountGo.transform.localRotation = mountLocalRot;

                // RigBuilder + Aim & Left-Hand IK Rig
                RigBuilder rigBuilder = animator.gameObject.GetComponent<RigBuilder>() ?? animator.gameObject.AddComponent<RigBuilder>();
                var ikRigGo = new GameObject("AimAndHandIKRig");
                ikRigGo.transform.SetParent(animator.transform, false);
                Rig ikRig = ikRigGo.AddComponent<Rig>();
                ikRig.weight = 1f;
                rigBuilder.layers = new List<RigLayer> { new RigLayer(ikRig, true) };

                var aimTarget = new GameObject("AimTarget").transform;
                aimTarget.SetParent(ikRigGo.transform, false);
                aimTarget.localPosition = new Vector3(0f, 1.38f, 4.0f);

                var aimSources = new WeightedTransformArray(1);
                aimSources[0] = new WeightedTransform(aimTarget, 1f);

                MultiAimConstraintData.Axis chestAimAxis = ResolveClosestConstraintAxis(upperChest, Vector3.forward);
                MultiAimConstraintData.Axis chestUpAxis = ResolveClosestConstraintAxis(upperChest, Vector3.up);
                MultiAimConstraintData.Axis headAimAxis = ResolveClosestConstraintAxis(head, Vector3.forward);
                MultiAimConstraintData.Axis headUpAxis = ResolveClosestConstraintAxis(head, Vector3.up);
                Debug.Log($"[S-CHAR-03] Aim axes: UpperChest(aim={chestAimAxis}, up={chestUpAxis}), Head(aim={headAimAxis}, up={headUpAxis})");

                var chestAimGo = new GameObject("UpperChestAimIK");
                chestAimGo.transform.SetParent(ikRigGo.transform, false);
                MultiAimConstraint upperChestAim = chestAimGo.AddComponent<MultiAimConstraint>();
                upperChestAim.weight = 0.55f;
                upperChestAim.data = new MultiAimConstraintData
                {
                    constrainedObject = upperChest,
                    sourceObjects = aimSources,
                    aimAxis = chestAimAxis,
                    upAxis = chestUpAxis,
                    worldUpType = MultiAimConstraintData.WorldUpType.SceneUp,
                    limits = new Vector2(-75f, 75f),
                    maintainOffset = true,
                    constrainedXAxis = true,
                    constrainedYAxis = true,
                    constrainedZAxis = true
                };

                var headAimGo = new GameObject("HeadAimIK");
                headAimGo.transform.SetParent(ikRigGo.transform, false);
                MultiAimConstraint headAim = headAimGo.AddComponent<MultiAimConstraint>();
                headAim.weight = 0.85f;
                headAim.data = new MultiAimConstraintData
                {
                    constrainedObject = head,
                    sourceObjects = aimSources,
                    aimAxis = headAimAxis,
                    upAxis = headUpAxis,
                    worldUpType = MultiAimConstraintData.WorldUpType.SceneUp,
                    limits = new Vector2(-75f, 75f),
                    maintainOffset = true,
                    constrainedXAxis = true,
                    constrainedYAxis = true,
                    constrainedZAxis = true
                };

                var leftIkGo = new GameObject("LeftHandWeaponIK");
                leftIkGo.transform.SetParent(ikRigGo.transform, false);
                var leftHandTarget = new GameObject("LeftHandTarget").transform;
                leftHandTarget.SetParent(leftIkGo.transform, false);
                leftHandTarget.SetPositionAndRotation(leftHand.position, leftHand.rotation);

                var leftElbowHint = new GameObject("LeftElbowHint").transform;
                leftElbowHint.SetParent(leftIkGo.transform, false);
                leftElbowHint.position = leftLowerArm.position + new Vector3(-0.25f, -0.20f, -0.10f);

                TwoBoneIKConstraint leftHandIk = leftIkGo.AddComponent<TwoBoneIKConstraint>();
                leftHandIk.weight = 0f;
                leftHandIk.data = new TwoBoneIKConstraintData
                {
                    root = leftUpperArm,
                    mid = leftLowerArm,
                    tip = leftHand,
                    target = leftHandTarget,
                    hint = leftElbowHint,
                    targetPositionWeight = 1f,
                    targetRotationWeight = 1f,
                    hintWeight = 0.70f,
                    maintainTargetPositionOffset = false,
                    maintainTargetRotationOffset = false
                };

                var rigController = instance.GetComponent<CoopThirdPersonRigController>() ?? instance.AddComponent<CoopThirdPersonRigController>();
                rigController.ConfigureRigReferences(
                    animator,
                    rigBuilder,
                    ikRig,
                    upperChestAim,
                    headAim,
                    aimTarget,
                    leftHandIk,
                    leftHandTarget,
                    leftElbowHint,
                    rightMountGo.transform,
                    leftHandRotOffsetEuler);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, SurvivorPrefabPath);
                if (saved == null)
                    throw new InvalidOperationException($"[S-CHAR-03] Failed to save prefab at {SurvivorPrefabPath}");
                return saved;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static void RegisterCatalogEntry(GameObject survivorPrefab)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
                throw new InvalidOperationException($"[S-CHAR-03] Missing CoopPolygonThemeCatalog at {ThemeCatalogPath}");

            catalog.ThirdPersonSurvivorPrefab = survivorPrefab;
            EditorUtility.SetDirty(catalog);
        }

        private static void Add8WayRing(
            BlendTree tree,
            float radius,
            AnimationClip f,
            AnimationClip fr,
            AnimationClip r,
            AnimationClip br,
            AnimationClip b,
            AnimationClip bl,
            AnimationClip l,
            AnimationClip fl)
        {
            float diag = radius * 0.70710678f;
            tree.AddChild(f, new Vector2(0f, radius));
            tree.AddChild(fr, new Vector2(diag, diag));
            tree.AddChild(r, new Vector2(radius, 0f));
            tree.AddChild(br, new Vector2(diag, -diag));
            tree.AddChild(b, new Vector2(0f, -radius));
            tree.AddChild(bl, new Vector2(-diag, -diag));
            tree.AddChild(l, new Vector2(-radius, 0f));
            tree.AddChild(fl, new Vector2(-diag, diag));
        }

        private static AnimatorState AddClipState(AnimatorStateMachine sm, string name, AnimationClip clip, Vector3 pos)
        {
            AnimatorState s = sm.AddState(name, pos);
            s.motion = clip;
            s.writeDefaultValues = true;
            return s;
        }

        private static void AddAnyStateTrigger(
            AnimatorStateMachine sm,
            AnimatorState target,
            AnimatorState returnState,
            string triggerParam,
            params AnimatorCondition[] extraConditions)
        {
            AnimatorStateTransition enter = sm.AddAnyStateTransition(target);
            enter.hasExitTime = false;
            enter.duration = 0.05f;
            enter.hasFixedDuration = true;
            enter.canTransitionToSelf = true;
            enter.AddCondition(AnimatorConditionMode.If, 0f, triggerParam);
            for (int i = 0; i < extraConditions.Length; i++)
                enter.AddCondition(extraConditions[i].mode, extraConditions[i].threshold, extraConditions[i].parameter);

            AnimatorStateTransition exit = target.AddTransition(returnState);
            exit.hasExitTime = true;
            exit.exitTime = 0.90f;
            exit.duration = 0.08f;
            exit.hasFixedDuration = true;
        }

        private static void AddTransition(AnimatorState from, AnimatorState to, float duration, params AnimatorCondition[] conditions)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.hasFixedDuration = true;
            for (int i = 0; i < conditions.Length; i++)
                t.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].parameter);
        }

        private static AnimatorCondition CondTrue(string p) => new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = p };
        private static AnimatorCondition CondFalse(string p) => new AnimatorCondition { mode = AnimatorConditionMode.IfNot, parameter = p };
        private static AnimatorCondition CondEqual(string p, int v) => new AnimatorCondition { mode = AnimatorConditionMode.Equals, threshold = v, parameter = p };
        private static AnimatorCondition CondNotEqual(string p, int v) => new AnimatorCondition { mode = AnimatorConditionMode.NotEqual, threshold = v, parameter = p };

        private static MultiAimConstraintData.Axis ResolveClosestConstraintAxis(Transform bone, Vector3 desiredWorldDir)
        {
            Vector3 target = desiredWorldDir.normalized;
            MultiAimConstraintData.Axis bestAxis = MultiAimConstraintData.Axis.Z;
            float bestDot = -2f;

            EvaluateAxis(bone.right, MultiAimConstraintData.Axis.X);
            EvaluateAxis(-bone.right, MultiAimConstraintData.Axis.X_NEG);
            EvaluateAxis(bone.up, MultiAimConstraintData.Axis.Y);
            EvaluateAxis(-bone.up, MultiAimConstraintData.Axis.Y_NEG);
            EvaluateAxis(bone.forward, MultiAimConstraintData.Axis.Z);
            EvaluateAxis(-bone.forward, MultiAimConstraintData.Axis.Z_NEG);

            return bestAxis;

            void EvaluateAxis(Vector3 axisWorld, MultiAimConstraintData.Axis axisEnum)
            {
                float dot = Vector3.Dot(axisWorld.normalized, target);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    bestAxis = axisEnum;
                }
            }
        }

        private static (Vector3 MountLocalPos, Quaternion MountLocalRot, Vector3 LeftHandOffsetEuler)
            CalibrateWeaponMountFromPose(GameObject sourcePrefab, string clipFbxPath)
        {
            GameObject probe = (GameObject)PrefabUtility.InstantiatePrefab(sourcePrefab);
            try
            {
                probe.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                AnimationClip clip = ExtractClip(clipFbxPath);
                clip.SampleAnimation(probe, 0f);

                Animator probeAnim = probe.GetComponent<Animator>();
                Transform rHand = probeAnim.GetBoneTransform(HumanBodyBones.RightHand);

                // Weapon (+Z forward, +Y up, +X right) aligns straight along world (+Z, +Y, +X)
                // Apply +13 deg yaw so barrel aligns straight forward (+Z) when UpperChestAimIK turns slightly inward,
                // and seat stock into right shoulder pocket.
                Quaternion mountLocalRot = Quaternion.Inverse(rHand.rotation) * Quaternion.Euler(2f, 13f, 0f);

                // RightHand bone origin is at the wrist; seat RightHandGrip inside palm & slightly back toward shoulder pocket
                Vector3 mountLocalPos = rHand.InverseTransformVector(new Vector3(0.015f, -0.012f, -0.015f));

                // LeftHand SM_Chr_Male_01 bone axes (-X fingers, -Y palmIn, +Z thumb) vs WradArms wrist.l (+Y fingers, -X palmIn, +Z thumb)
                // Verify directly against sampled pose: target = weaponLeftGrip * offset == lHand.rotation
                var leftHandOffsetEuler = new Vector3(0f, 0f, -90f);
                return (mountLocalPos, mountLocalRot, leftHandOffsetEuler);
            }
            finally
            {
                Object.DestroyImmediate(probe);
            }
        }

        private static AnimationClip ExtractClip(string fbxPath)
        {
            if (!File.Exists(fbxPath))
                throw new InvalidOperationException($"[S-CHAR-03] Missing animation FBX at {fbxPath}");

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }

            throw new InvalidOperationException($"[S-CHAR-03] No AnimationClip sub-asset found in {fbxPath}");
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            if (AssetDatabase.IsValidFolder(assetFolderPath))
                return;

            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }
    }
}
