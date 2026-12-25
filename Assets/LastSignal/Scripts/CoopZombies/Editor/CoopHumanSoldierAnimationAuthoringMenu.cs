using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Production Editor pipeline authoring the Primary #1 Human Soldier Player Animation Suite:
    /// 3-layer AnimatorController (<c>AC_CoopPlayer_Soldier</c>), Female AnimatorOverrideController,
    /// URP 17.5.0 Lit soldier materials &amp; prefabs, and <c>CoopPolygonThemeCatalog</c> registration.
    /// </summary>
    public static class CoopHumanSoldierAnimationAuthoringMenu
    {
        public const string PackRootDir = "Assets/ThirdParty/Animation/HumanSoldierAnimations";
        public const string MaleAnimsDir = PackRootDir + "/Animations/Male";
        public const string FemaleAnimsDir = PackRootDir + "/Animations/Female";
        public const string MaskedPosesDir = PackRootDir + "/Animations/Masked Poses";
        public const string ModelsDir = PackRootDir + "/Models";
        public const string UpperMaskPath = ModelsDir + "/Avatar Masks/Human Body Upper Mask.mask";
        public const string HandsMaskPath = ModelsDir + "/Avatar Masks/Hands/Human Hands Mask.mask";
        public const string MaleModelPath = ModelsDir + "/HumanM_Model.fbx";
        public const string FemaleModelPath = ModelsDir + "/HumanF_Model.fbx";

        public const string OutputAnimDir = "Assets/LastSignal/Animations/CoopPlayer";
        public const string ControllerAssetPath = OutputAnimDir + "/AC_CoopPlayer_Soldier.controller";
        public const string FemaleOverrideAssetPath = OutputAnimDir + "/AC_CoopPlayer_Soldier_Female.overrideController";
        public const string OutputMaterialDir = "Assets/LastSignal/Art/LowPolyArena/Materials";
        public const string MaleMaterialPath = OutputMaterialDir + "/LP_Player_Soldier_M.mat";
        public const string FemaleMaterialPath = OutputMaterialDir + "/LP_Player_Soldier_F.mat";
        public const string OutputPrefabDir = "Assets/LastSignal/Prefabs/CoopZombies/Player";
        public const string MalePrefabPath = OutputPrefabDir + "/PF_Player_SoldierBody_M.prefab";
        public const string FemalePrefabPath = OutputPrefabDir + "/PF_Player_SoldierBody_F.prefab";
        public const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        [MenuItem("Last Signal/Coop Zombies/Build Human Soldier Player Animation Suite (Production)")]
        public static void BuildHumanSoldierAnimationSuite()
        {
            EnsureFolderHierarchy(OutputAnimDir);
            EnsureFolderHierarchy(OutputMaterialDir);
            EnsureFolderHierarchy(OutputPrefabDir);

            AvatarMask upperMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperMaskPath);
            AvatarMask handsMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(HandsMaskPath);
            GameObject maleModel = AssetDatabase.LoadAssetAtPath<GameObject>(MaleModelPath);
            GameObject femaleModel = AssetDatabase.LoadAssetAtPath<GameObject>(FemaleModelPath);

            if (upperMask == null || handsMask == null || maleModel == null || femaleModel == null)
            {
                throw new InvalidOperationException(
                    "[CoopZombies][HumanSoldier] Missing base Human Soldier masks or models under Assets/ThirdParty/Animation/HumanSoldierAnimations/Models/.");
            }

            var maleToFemaleClipMap = new Dictionary<AnimationClip, AnimationClip>(64);
            AnimatorController controller = BuildSoldierAnimatorController(upperMask, handsMask, maleToFemaleClipMap);
            AnimatorOverrideController femaleOverride = BuildFemaleOverrideController(controller, maleToFemaleClipMap);

            Material maleMat = CreateOrUpdateUrpLitMaterial(
                MaleMaterialPath,
                new Color(0.24f, 0.30f, 0.27f, 1f),
                smoothness: 0.22f);
            Material femaleMat = CreateOrUpdateUrpLitMaterial(
                FemaleMaterialPath,
                new Color(0.28f, 0.32f, 0.30f, 1f),
                smoothness: 0.24f);

            GameObject malePrefab = BuildSoldierBodyPrefab(
                "PF_Player_SoldierBody_M",
                MalePrefabPath,
                maleModel,
                controller,
                maleMat);
            GameObject femalePrefab = BuildSoldierBodyPrefab(
                "PF_Player_SoldierBody_F",
                FemalePrefabPath,
                femaleModel,
                femaleOverride,
                femaleMat);

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog != null)
            {
                catalog.PlayerSoldierAnimatorController = controller;
                catalog.PlayerSoldierFemaleOverrideController = femaleOverride;
                catalog.PlayerSoldierBodyMalePrefab = malePrefab;
                catalog.PlayerSoldierBodyFemalePrefab = femalePrefab;
                EditorUtility.SetDirty(catalog);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[CoopZombies][HumanSoldier] Built AC_CoopPlayer_Soldier.controller, Female override, URP Lit materials, and Soldier body prefabs.");
        }

        private static AnimatorController BuildSoldierAnimatorController(
            AvatarMask upperMask,
            AvatarMask handsMask,
            Dictionary<AnimationClip, AnimationClip> maleToFemaleClipMap)
        {
            if (File.Exists(ControllerAssetPath))
                AssetDatabase.DeleteAsset(ControllerAssetPath);

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerAssetPath);
            AddAllParameters(controller);

            // Load clips and populate M->F map atomically.
            AnimationClip idleMilitary = LoadPair(MaleAnimsDir + "/Idles/HumanM@MilitaryIdle01.fbx", FemaleAnimsDir + "/Idles/HumanF@MilitaryIdle01.fbx", maleToFemaleClipMap);
            AnimationClip idleWounded = LoadPair(MaleAnimsDir + "/Idles/HumanM@IdleWounded01.fbx", FemaleAnimsDir + "/Idles/HumanF@IdleWounded01.fbx", maleToFemaleClipMap);

            // 8-way Walk, 8-way Run, 5-way Sprint
            AnimationClip walkF = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Forward.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_Forward.fbx", maleToFemaleClipMap);
            AnimationClip walkFR = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_ForwardRight.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_ForwardRight.fbx", maleToFemaleClipMap);
            AnimationClip walkR = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Right.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_Right.fbx", maleToFemaleClipMap);
            AnimationClip walkBR = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_BackwardRight.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_BackwardRight.fbx", maleToFemaleClipMap);
            AnimationClip walkB = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Backward.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_Backward.fbx", maleToFemaleClipMap);
            AnimationClip walkBL = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_BackwardLeft.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_BackwardLeft.fbx", maleToFemaleClipMap);
            AnimationClip walkL = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Left.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_Left.fbx", maleToFemaleClipMap);
            AnimationClip walkFL = LoadPair(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_ForwardLeft.fbx", FemaleAnimsDir + "/Movement/Walk/HumanF@Walk01_ForwardLeft.fbx", maleToFemaleClipMap);

            AnimationClip runF = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_Forward.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_Forward.fbx", maleToFemaleClipMap);
            AnimationClip runFR = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_ForwardRight.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_ForwardRight.fbx", maleToFemaleClipMap);
            AnimationClip runR = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_Right.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_Right.fbx", maleToFemaleClipMap);
            AnimationClip runBR = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_BackwardRight.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_BackwardRight.fbx", maleToFemaleClipMap);
            AnimationClip runB = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_Backward.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_Backward.fbx", maleToFemaleClipMap);
            AnimationClip runBL = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_BackwardLeft.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_BackwardLeft.fbx", maleToFemaleClipMap);
            AnimationClip runL = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_Left.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_Left.fbx", maleToFemaleClipMap);
            AnimationClip runFL = LoadPair(MaleAnimsDir + "/Movement/Run/HumanM@Run01_ForwardLeft.fbx", FemaleAnimsDir + "/Movement/Run/HumanF@Run01_ForwardLeft.fbx", maleToFemaleClipMap);

            AnimationClip sprintF = LoadPair(MaleAnimsDir + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx", FemaleAnimsDir + "/Movement/Sprint/HumanF@Sprint01_Forward.fbx", maleToFemaleClipMap);
            AnimationClip sprintFR = LoadPair(MaleAnimsDir + "/Movement/Sprint/HumanM@Sprint01_ForwardRight.fbx", FemaleAnimsDir + "/Movement/Sprint/HumanF@Sprint01_ForwardRight.fbx", maleToFemaleClipMap);
            AnimationClip sprintR = LoadPair(MaleAnimsDir + "/Movement/Sprint/HumanM@Sprint01_Right.fbx", FemaleAnimsDir + "/Movement/Sprint/HumanF@Sprint01_Right.fbx", maleToFemaleClipMap);
            AnimationClip sprintL = LoadPair(MaleAnimsDir + "/Movement/Sprint/HumanM@Sprint01_Left.fbx", FemaleAnimsDir + "/Movement/Sprint/HumanF@Sprint01_Left.fbx", maleToFemaleClipMap);
            AnimationClip sprintFL = LoadPair(MaleAnimsDir + "/Movement/Sprint/HumanM@Sprint01_ForwardLeft.fbx", FemaleAnimsDir + "/Movement/Sprint/HumanF@Sprint01_ForwardLeft.fbx", maleToFemaleClipMap);

            // Crouch
            AnimationClip crouchIdle = LoadPair(MaleAnimsDir + "/Movement/Crouch/HumanM@Crouch01_Idle.fbx", FemaleAnimsDir + "/Movement/Crouch/HumanF@Crouch01_Idle.fbx", maleToFemaleClipMap);
            AnimationClip crouchF = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Forward.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_Forward.fbx", maleToFemaleClipMap);
            AnimationClip crouchFR = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_ForwardRight.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_ForwardRight.fbx", maleToFemaleClipMap);
            AnimationClip crouchR = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Right.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_Right.fbx", maleToFemaleClipMap);
            AnimationClip crouchBR = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_BackwardRight.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_BackwardRight.fbx", maleToFemaleClipMap);
            AnimationClip crouchB = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Backward.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_Backward.fbx", maleToFemaleClipMap);
            AnimationClip crouchBL = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_BackwardLeft.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_BackwardLeft.fbx", maleToFemaleClipMap);
            AnimationClip crouchL = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Left.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_Left.fbx", maleToFemaleClipMap);
            AnimationClip crouchFL = LoadPair(MaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_ForwardLeft.fbx", FemaleAnimsDir + "/Movement/Crouch/CrouchWalk/HumanF@Crouch01_Walk_ForwardLeft.fbx", maleToFemaleClipMap);

            // Jump & Fall
            AnimationClip jumpBegin = LoadPair(MaleAnimsDir + "/Movement/Jump/HumanM@Jump01 - Begin.fbx", FemaleAnimsDir + "/Movement/Jump/HumanF@Jump01 - Begin.fbx", maleToFemaleClipMap);
            AnimationClip fallLoop = LoadPair(MaleAnimsDir + "/Movement/Jump/HumanM@Fall01.fbx", FemaleAnimsDir + "/Movement/Jump/HumanF@Fall01.fbx", maleToFemaleClipMap);
            AnimationClip jumpLand = LoadPair(MaleAnimsDir + "/Movement/Jump/HumanM@Jump01 - Land.fbx", FemaleAnimsDir + "/Movement/Jump/HumanF@Jump01 - Land.fbx", maleToFemaleClipMap);

            // Downed Prone & Crawl
            AnimationClip proneBegin = LoadPair(MaleAnimsDir + "/Movement/Prone/HumanM@Prone01-Begin.fbx", FemaleAnimsDir + "/Movement/Prone/HumanF@Prone01-Begin.fbx", maleToFemaleClipMap);
            AnimationClip proneIdle = LoadPair(MaleAnimsDir + "/Movement/Prone/HumanM@Prone01_Idle01.fbx", FemaleAnimsDir + "/Movement/Prone/HumanF@Prone01_Idle01.fbx", maleToFemaleClipMap);
            AnimationClip proneEnd = LoadPair(MaleAnimsDir + "/Movement/Prone/HumanM@Prone01-End.fbx", FemaleAnimsDir + "/Movement/Prone/HumanF@Prone01-End.fbx", maleToFemaleClipMap);
            AnimationClip crawlF = LoadPair(MaleAnimsDir + "/Movement/Prone/Crawling/HumanM@Prone01_Crawling01_Forward01.fbx", FemaleAnimsDir + "/Movement/Prone/Crawling/HumanF@Prone01_Crawling01_Forward01.fbx", maleToFemaleClipMap);
            AnimationClip crawlB = LoadPair(MaleAnimsDir + "/Movement/Prone/Crawling/HumanM@Prone01_Crawling01_Backward01.fbx", FemaleAnimsDir + "/Movement/Prone/Crawling/HumanF@Prone01_Crawling01_Backward01.fbx", maleToFemaleClipMap);

            // Death & Hit React
            AnimationClip deathStand = LoadPair(MaleAnimsDir + "/Combat/HumanM@Death01.fbx", FemaleAnimsDir + "/Combat/HumanF@Death01.fbx", maleToFemaleClipMap);
            AnimationClip deathProne = LoadPair(MaleAnimsDir + "/Combat/Prone/HumanM@Prone01_Death01.fbx", FemaleAnimsDir + "/Combat/Prone/HumanF@Prone01_Death01.fbx", maleToFemaleClipMap);
            AnimationClip hitReact = LoadPair(MaleAnimsDir + "/Combat/HumanM@CombatDamage01.fbx", FemaleAnimsDir + "/Combat/HumanF@CombatDamage01.fbx", maleToFemaleClipMap);

            // Upper-body Holds, Aim, Fire, Reload & Actions
            AnimationClip holdUnarmed = LoadPair(MaleAnimsDir + "/Combat/HumanM@CombatIdle01.fbx", FemaleAnimsDir + "/Combat/HumanF@CombatIdle01.fbx", maleToFemaleClipMap);

            AnimationClip sidearmHip = LoadPair(MaleAnimsDir + "/Combat/Gun/HumanM@Gun_Aim01.fbx", FemaleAnimsDir + "/Combat/Gun/HumanF@Gun_Aim01.fbx", maleToFemaleClipMap);
            AnimationClip sidearmAds = LoadPair(MaleAnimsDir + "/Combat/Gun/HumanM@Gun_AimPrecise01.fbx", FemaleAnimsDir + "/Combat/Gun/HumanF@Gun_AimPrecise01.fbx", maleToFemaleClipMap);
            AnimationClip sidearmFire = LoadPair(MaleAnimsDir + "/Combat/Gun/HumanM@Gun_Aim01_Shoot01.fbx", FemaleAnimsDir + "/Combat/Gun/HumanF@Gun_Aim01_Shoot01.fbx", maleToFemaleClipMap);
            AnimationClip sidearmReload = LoadPair(MaleAnimsDir + "/Combat/Gun/HumanM@Gun_Reload01.fbx", FemaleAnimsDir + "/Combat/Gun/HumanF@Gun_Reload01.fbx", maleToFemaleClipMap);

            AnimationClip arHip = LoadPair(MaskedPosesDir + "/HumanM@WeaponHold_AssaultRifle01.fbx", MaskedPosesDir + "/HumanF@WeaponHold_AssaultRifle01.fbx", maleToFemaleClipMap);
            AnimationClip arAds = LoadPair(MaleAnimsDir + "/Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01.fbx", FemaleAnimsDir + "/Combat/AssaultRifle/HumanF@AssaultRifle_AimPrecise01.fbx", maleToFemaleClipMap);
            AnimationClip arFire = LoadPair(MaleAnimsDir + "/Combat/AssaultRifle/HumanM@AssaultRifle_Aim01_Shoot01.fbx", FemaleAnimsDir + "/Combat/AssaultRifle/HumanF@AssaultRifle_Aim01_Shoot01.fbx", maleToFemaleClipMap);
            AnimationClip arReload = LoadPair(MaleAnimsDir + "/Combat/AssaultRifle/HumanM@AssaultRifle_Reload01.fbx", FemaleAnimsDir + "/Combat/AssaultRifle/HumanF@AssaultRifle_Reload01.fbx", maleToFemaleClipMap);

            AnimationClip rifleHip = LoadPair(MaskedPosesDir + "/HumanM@WeaponHold_Rifle01.fbx", MaskedPosesDir + "/HumanF@WeaponHold_Rifle01.fbx", maleToFemaleClipMap);
            AnimationClip rifleAds = LoadPair(MaleAnimsDir + "/Combat/Rifle/HumanM@Rifle_AimPrecise01.fbx", FemaleAnimsDir + "/Combat/Rifle/HumanF@Rifle_AimPrecise01.fbx", maleToFemaleClipMap);
            AnimationClip rifleFire = LoadPair(MaleAnimsDir + "/Combat/Rifle/HumanM@Rifle_Aim01_Shoot01.fbx", FemaleAnimsDir + "/Combat/Rifle/HumanF@Rifle_Aim01_Shoot01.fbx", maleToFemaleClipMap);
            AnimationClip rifleReload = LoadPair(MaleAnimsDir + "/Combat/Rifle/HumanM@Rifle_Reload01.fbx", FemaleAnimsDir + "/Combat/Rifle/HumanF@Rifle_Reload01.fbx", maleToFemaleClipMap);

            AnimationClip heavyHip = LoadPair(MaskedPosesDir + "/HumanM@WeaponHold_Bazooka01.fbx", MaskedPosesDir + "/HumanF@WeaponHold_Bazooka01.fbx", maleToFemaleClipMap);
            AnimationClip heavyAds = LoadPair(MaleAnimsDir + "/Combat/Bazooka/HumanM@Bazooka_AimPrecise01.fbx", FemaleAnimsDir + "/Combat/Bazooka/HumanF@Bazooka_AimPrecise01.fbx", maleToFemaleClipMap);
            AnimationClip heavyFire = LoadPair(MaleAnimsDir + "/Combat/Bazooka/HumanM@Bazooka_Aim01_Shoot01.fbx", FemaleAnimsDir + "/Combat/Bazooka/HumanF@Bazooka_Aim01_Shoot01.fbx", maleToFemaleClipMap);
            AnimationClip heavyReload = LoadPair(MaleAnimsDir + "/Combat/Bazooka/HumanM@Bazooka_Reload01.fbx", FemaleAnimsDir + "/Combat/Bazooka/HumanF@Bazooka_Reload01.fbx", maleToFemaleClipMap);

            AnimationClip throwGrenade = LoadPair(MaleAnimsDir + "/Combat/Grenade/HumanM@ThrowGrenade01_R.fbx", FemaleAnimsDir + "/Combat/Grenade/HumanF@ThrowGrenade01_R.fbx", maleToFemaleClipMap);
            AnimationClip quickMelee = LoadPair(MaleAnimsDir + "/Combat/1H/HumanM@Attack1H01_R.fbx", FemaleAnimsDir + "/Combat/1H/HumanF@Attack1H01_R.fbx", maleToFemaleClipMap);
            AnimationClip weaponSwap = LoadPair(MaleAnimsDir + "/Misc/Unsheathe/HumanM@UnsheatheBack01_R.fbx", FemaleAnimsDir + "/Misc/Unsheathe/HumanF@UnsheatheBack01_R.fbx", maleToFemaleClipMap);
            AnimationClip handsGrip = ExtractClipRequired(MaskedPosesDir + "/Human@ObjectGripHands01.fbx");

            // =================================================================
            // LAYER 0: Base Locomotion
            // =================================================================
            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            var standTree = new BlendTree
            {
                name = "BT_StandLocomotion",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = CoopPlayerAnimatorParams.MoveX,
                blendParameterY = CoopPlayerAnimatorParams.MoveY,
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(standTree, controller);

            standTree.AddChild(idleMilitary, new Vector2(0f, 0f));
            Add8WayRing(standTree, 0.50f, walkF, walkFR, walkR, walkBR, walkB, walkBL, walkL, walkFL);
            Add8WayRing(standTree, 1.00f, runF, runFR, runR, runBR, runB, runBL, runL, runFL);
            standTree.AddChild(sprintF, new Vector2(0f, 1.45f));
            standTree.AddChild(sprintFR, new Vector2(1.02f, 1.02f));
            standTree.AddChild(sprintR, new Vector2(1.45f, 0f));
            standTree.AddChild(sprintL, new Vector2(-1.45f, 0f));
            standTree.AddChild(sprintFL, new Vector2(-1.02f, 1.02f));

            AnimatorState standState = baseSm.AddState("Stand_Locomotion", new Vector3(260f, 0f, 0f));
            standState.motion = standTree;
            standState.writeDefaultValues = true;
            baseSm.defaultState = standState;

            AnimatorState woundedIdleState = AddClipState(baseSm, "Wounded_Idle", idleWounded, new Vector3(260f, -90f, 0f));
            AddTransition(standState, woundedIdleState, 0.15f,
                CondTrue(CoopPlayerAnimatorParams.IsBleeding),
                CondLess(CoopPlayerAnimatorParams.SpeedNormalized, 0.12f),
                CondFalse(CoopPlayerAnimatorParams.IsDowned),
                CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddTransition(woundedIdleState, standState, 0.12f, CondFalse(CoopPlayerAnimatorParams.IsBleeding));
            AddTransition(woundedIdleState, standState, 0.10f, CondGreater(CoopPlayerAnimatorParams.SpeedNormalized, 0.15f));

            var crouchTree = new BlendTree
            {
                name = "BT_CrouchLocomotion",
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = CoopPlayerAnimatorParams.MoveX,
                blendParameterY = CoopPlayerAnimatorParams.MoveY,
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(crouchTree, controller);
            crouchTree.AddChild(crouchIdle, new Vector2(0f, 0f));
            Add8WayRing(crouchTree, 0.60f, crouchF, crouchFR, crouchR, crouchBR, crouchB, crouchBL, crouchL, crouchFL);

            AnimatorState crouchState = baseSm.AddState("Crouch_Locomotion", new Vector3(540f, 0f, 0f));
            crouchState.motion = crouchTree;
            crouchState.writeDefaultValues = true;
            AddTransition(standState, crouchState, 0.12f, CondTrue(CoopPlayerAnimatorParams.IsCrouching), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(crouchState, standState, 0.12f, CondFalse(CoopPlayerAnimatorParams.IsCrouching));

            if (File.Exists(CoopS032EMovementAuthoringMenu.RunningSlideFbxPath))
            {
                AnimationClip runningSlideClip = ExtractClipRequired(CoopS032EMovementAuthoringMenu.RunningSlideFbxPath);
                AnimatorState slideState = AddClipState(baseSm, "RunningSlide", runningSlideClip, new Vector3(540f, -120f, 0f));
                AddTransition(standState, slideState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsDowned));
                AddTransition(slideState, crouchState, 0.14f, CondFalse(CoopPlayerAnimatorParams.IsSliding), CondTrue(CoopPlayerAnimatorParams.IsCrouching));
                AddTransition(slideState, standState, 0.14f, CondFalse(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsCrouching));
            }

            // Jump -> Fall -> Land
            AnimatorState jumpBeginState = AddClipState(baseSm, "Jump_Begin", jumpBegin, new Vector3(260f, 120f, 0f));
            AnimatorState fallState = AddClipState(baseSm, "Fall_Loop", fallLoop, new Vector3(480f, 120f, 0f));
            AnimatorState jumpLandState = AddClipState(baseSm, "Jump_Land", jumpLand, new Vector3(680f, 120f, 0f));

            AddTransition(standState, jumpBeginState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJump));
            AddTransition(standState, fallState, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsGrounded), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddExitTimeTransition(jumpBeginState, fallState, 0.85f, 0.08f);
            AddTransition(fallState, jumpLandState, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsGrounded));
            AddExitTimeTransition(jumpLandState, standState, 0.85f, 0.10f);

            // Downed Prone & Crawl
            var crawlTree = new BlendTree
            {
                name = "BT_DownedProneCrawl",
                blendType = BlendTreeType.Simple1D,
                blendParameter = CoopPlayerAnimatorParams.MoveY,
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(crawlTree, controller);
            crawlTree.AddChild(crawlB, -0.5f);
            crawlTree.AddChild(proneIdle, 0f);
            crawlTree.AddChild(crawlF, 0.5f);

            AnimatorState proneBeginState = AddClipState(baseSm, "Prone_Begin", proneBegin, new Vector3(260f, 230f, 0f));
            AnimatorState downedCrawlState = baseSm.AddState("Downed_Prone_Crawl", new Vector3(500f, 230f, 0f));
            downedCrawlState.motion = crawlTree;
            downedCrawlState.writeDefaultValues = true;
            AnimatorState proneEndState = AddClipState(baseSm, "Prone_End", proneEnd, new Vector3(740f, 230f, 0f));

            AddTransition(standState, proneBeginState, 0.10f, CondTrue(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddTransition(crouchState, proneBeginState, 0.10f, CondTrue(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddExitTimeTransition(proneBeginState, downedCrawlState, 0.90f, 0.10f);
            AddTransition(downedCrawlState, proneEndState, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddExitTimeTransition(proneEndState, standState, 0.90f, 0.10f);

            // Death
            AnimatorState deadStandState = AddClipState(baseSm, "Dead_Stand", deathStand, new Vector3(260f, 330f, 0f));
            AnimatorState deadProneState = AddClipState(baseSm, "Dead_Prone", deathProne, new Vector3(500f, 330f, 0f));
            AnimatorStateTransition anyDeadStand = baseSm.AddAnyStateTransition(deadStandState);
            anyDeadStand.duration = 0.08f;
            anyDeadStand.canTransitionToSelf = false;
            anyDeadStand.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsDead);
            anyDeadStand.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsDowned);

            AnimatorStateTransition anyDeadProne = baseSm.AddAnyStateTransition(deadProneState);
            anyDeadProne.duration = 0.08f;
            anyDeadProne.canTransitionToSelf = false;
            anyDeadProne.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsDead);
            anyDeadProne.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsDowned);

            // =================================================================
            // LAYER 1: UpperBody_Combat
            // =================================================================
            var upperSm = new AnimatorStateMachine { name = "SM_UpperBodyCombat" };
            AssetDatabase.AddObjectToAsset(upperSm, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = "UpperBody_Combat",
                stateMachine = upperSm,
                avatarMask = upperMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 1f,
                syncedLayerIndex = -1
            });

            AnimatorState hubState = upperSm.AddState("Combat_Hub", new Vector3(120f, 0f, 0f));
            hubState.motion = arHip;
            hubState.writeDefaultValues = true;
            upperSm.defaultState = hubState;

            AnimatorState holdUnarmedState = AddClipState(upperSm, "Hold_Unarmed", holdUnarmed, new Vector3(380f, -120f, 0f));
            AnimatorState holdSidearmHip = AddClipState(upperSm, "Hold_Sidearm_Hip", sidearmHip, new Vector3(380f, -40f, 0f));
            AnimatorState holdSidearmAds = AddClipState(upperSm, "Hold_Sidearm_ADS", sidearmAds, new Vector3(640f, -40f, 0f));
            AnimatorState holdArHip = AddClipState(upperSm, "Hold_AssaultRifle_Hip", arHip, new Vector3(380f, 40f, 0f));
            AnimatorState holdArAds = AddClipState(upperSm, "Hold_AssaultRifle_ADS", arAds, new Vector3(640f, 40f, 0f));
            AnimatorState holdRifleHip = AddClipState(upperSm, "Hold_Rifle_Hip", rifleHip, new Vector3(380f, 120f, 0f));
            AnimatorState holdRifleAds = AddClipState(upperSm, "Hold_Rifle_ADS", rifleAds, new Vector3(640f, 120f, 0f));
            AnimatorState holdHeavyHip = AddClipState(upperSm, "Hold_Heavy_Hip", heavyHip, new Vector3(380f, 200f, 0f));
            AnimatorState holdHeavyAds = AddClipState(upperSm, "Hold_Heavy_ADS", heavyAds, new Vector3(640f, 200f, 0f));

            WireWeaponHoldPair(hubState, holdUnarmedState, null, (int)CoopSoldierWeaponClass.Unarmed);
            WireWeaponHoldPair(hubState, holdSidearmHip, holdSidearmAds, (int)CoopSoldierWeaponClass.Sidearm);
            WireWeaponHoldPair(hubState, holdArHip, holdArAds, (int)CoopSoldierWeaponClass.AssaultRifle);
            WireWeaponHoldPair(hubState, holdRifleHip, holdRifleAds, (int)CoopSoldierWeaponClass.Rifle);
            WireWeaponHoldPair(hubState, holdHeavyHip, holdHeavyAds, (int)CoopSoldierWeaponClass.Heavy);

            // Discrete Combat Action States
            AddWeaponActionTrigger(upperSm, "Fire_Sidearm", sidearmFire, new Vector3(920f, -40f, 0f), CoopPlayerAnimatorParams.TrigFire, (int)CoopSoldierWeaponClass.Sidearm, hubState);
            AddWeaponActionTrigger(upperSm, "Fire_AssaultRifle", arFire, new Vector3(920f, 40f, 0f), CoopPlayerAnimatorParams.TrigFire, (int)CoopSoldierWeaponClass.AssaultRifle, hubState);
            AddWeaponActionTrigger(upperSm, "Fire_Rifle", rifleFire, new Vector3(920f, 120f, 0f), CoopPlayerAnimatorParams.TrigFire, (int)CoopSoldierWeaponClass.Rifle, hubState);
            AddWeaponActionTrigger(upperSm, "Fire_Heavy", heavyFire, new Vector3(920f, 200f, 0f), CoopPlayerAnimatorParams.TrigFire, (int)CoopSoldierWeaponClass.Heavy, hubState);

            AddWeaponActionTrigger(upperSm, "Reload_Sidearm", sidearmReload, new Vector3(1160f, -40f, 0f), CoopPlayerAnimatorParams.TrigReload, (int)CoopSoldierWeaponClass.Sidearm, hubState);
            AddWeaponActionTrigger(upperSm, "Reload_AssaultRifle", arReload, new Vector3(1160f, 40f, 0f), CoopPlayerAnimatorParams.TrigReload, (int)CoopSoldierWeaponClass.AssaultRifle, hubState);
            AddWeaponActionTrigger(upperSm, "Reload_Rifle", rifleReload, new Vector3(1160f, 120f, 0f), CoopPlayerAnimatorParams.TrigReload, (int)CoopSoldierWeaponClass.Rifle, hubState);
            AddWeaponActionTrigger(upperSm, "Reload_Heavy", heavyReload, new Vector3(1160f, 200f, 0f), CoopPlayerAnimatorParams.TrigReload, (int)CoopSoldierWeaponClass.Heavy, hubState);

            AddGlobalActionTrigger(upperSm, "Throw_Grenade", throwGrenade, new Vector3(920f, 300f, 0f), CoopPlayerAnimatorParams.TrigThrowGrenade, hubState);
            AddGlobalActionTrigger(upperSm, "Quick_Melee", quickMelee, new Vector3(920f, 370f, 0f), CoopPlayerAnimatorParams.TrigQuickMelee, hubState);
            AddGlobalActionTrigger(upperSm, "Weapon_Swap", weaponSwap, new Vector3(1160f, 300f, 0f), CoopPlayerAnimatorParams.TrigWeaponSwap, hubState);
            AddGlobalActionTrigger(upperSm, "Hit_React", hitReact, new Vector3(1160f, 370f, 0f), CoopPlayerAnimatorParams.TrigHitReact, hubState);

            // =================================================================
            // LAYER 2: Hands_Grip
            // =================================================================
            var handsSm = new AnimatorStateMachine { name = "SM_HandsGrip" };
            AssetDatabase.AddObjectToAsset(handsSm, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = "Hands_Grip",
                stateMachine = handsSm,
                avatarMask = handsMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 1f,
                syncedLayerIndex = -1
            });

            AnimatorState gripState = AddClipState(handsSm, "Hands_WeaponGrip", handsGrip, new Vector3(240f, 0f, 0f));
            handsSm.defaultState = gripState;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimatorOverrideController BuildFemaleOverrideController(
            AnimatorController baseController,
            Dictionary<AnimationClip, AnimationClip> maleToFemaleClipMap)
        {
            if (File.Exists(FemaleOverrideAssetPath))
                AssetDatabase.DeleteAsset(FemaleOverrideAssetPath);

            var overrideCtrl = new AnimatorOverrideController(baseController)
            {
                name = "AC_CoopPlayer_Soldier_Female"
            };

            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(maleToFemaleClipMap.Count);
            overrideCtrl.GetOverrides(overrides);
            for (int i = 0; i < overrides.Count; i++)
            {
                AnimationClip key = overrides[i].Key;
                if (key != null && maleToFemaleClipMap.TryGetValue(key, out AnimationClip femaleClip) && femaleClip != null)
                    overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(key, femaleClip);
            }
            overrideCtrl.ApplyOverrides(overrides);

            AssetDatabase.CreateAsset(overrideCtrl, FemaleOverrideAssetPath);
            EditorUtility.SetDirty(overrideCtrl);
            return overrideCtrl;
        }

        private static GameObject BuildSoldierBodyPrefab(
            string prefabName,
            string prefabPath,
            GameObject modelAsset,
            RuntimeAnimatorController controller,
            Material material)
        {
            GameObject instance = PrefabUtility.InstantiatePrefab(modelAsset) as GameObject;
            if (instance == null)
                throw new InvalidOperationException($"[CoopZombies][HumanSoldier] Failed to instantiate model: {modelAsset.name}");

            try
            {
                if (PrefabUtility.IsPartOfPrefabInstance(instance))
                    PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                instance.name = prefabName;
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;

                Animator animator = instance.GetComponentInChildren<Animator>(true);
                if (animator == null)
                    animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                SkinnedMeshRenderer[] renderers = instance.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] == null || material == null) continue;
                    int slotCount = Mathf.Max(1, renderers[i].sharedMaterials.Length);
                    var mats = new Material[slotCount];
                    for (int m = 0; m < slotCount; m++)
                        mats[m] = material;
                    renderers[i].sharedMaterials = mats;
                }

                Transform rightHand = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
                Transform weaponSocket = null;
                if (rightHand != null)
                {
                    var socketGo = new GameObject("RightHandWeaponSocket");
                    socketGo.transform.SetParent(rightHand, false);
                    socketGo.transform.localPosition = new Vector3(0.02f, 0.04f, 0.02f);
                    socketGo.transform.localRotation = Quaternion.identity;
                    weaponSocket = socketGo.transform;
                }

                Transform aimBone = animator.isHuman
                    ? (animator.GetBoneTransform(HumanBodyBones.UpperChest)
                        ?? animator.GetBoneTransform(HumanBodyBones.Chest)
                        ?? animator.GetBoneTransform(HumanBodyBones.Spine))
                    : null;

                var driver = instance.AddComponent<CoopPlayerAnimatorDriver>();
                driver.Configure(animator, aimBone, weaponSocket);

                return PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        private static Material CreateOrUpdateUrpLitMaterial(string assetPath, Color baseColor, float smoothness)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (shader == null)
                throw new InvalidOperationException("[CoopZombies][HumanSoldier] URP/Lit shader could not be resolved.");

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void AddAllParameters(AnimatorController controller)
        {
            AddFloat(controller, CoopPlayerAnimatorParams.MoveX);
            AddFloat(controller, CoopPlayerAnimatorParams.MoveY);
            AddFloat(controller, CoopPlayerAnimatorParams.SpeedNormalized);
            AddFloat(controller, CoopPlayerAnimatorParams.AimPitchNormalized);

            AddInt(controller, CoopPlayerAnimatorParams.WeaponClass, (int)CoopSoldierWeaponClass.AssaultRifle);
            AddInt(controller, CoopPlayerAnimatorParams.Posture, (int)CoopSoldierPosture.Standing);
            AddInt(controller, CoopPlayerAnimatorParams.DamageVariant, 0);
            AddInt(controller, CoopPlayerAnimatorParams.DeathVariant, 0);

            AddBool(controller, CoopPlayerAnimatorParams.IsAiming, false);
            AddBool(controller, CoopPlayerAnimatorParams.IsSprinting, false);
            AddBool(controller, CoopPlayerAnimatorParams.IsReloading, false);
            AddBool(controller, CoopPlayerAnimatorParams.IsGrounded, true);
            AddBool(controller, CoopPlayerAnimatorParams.IsDowned, false);
            AddBool(controller, CoopPlayerAnimatorParams.IsDead, false);
            AddBool(controller, CoopPlayerAnimatorParams.IsBleeding, false);
            AddBool(controller, CoopPlayerAnimatorParams.IsCrouching, false);
            AddBool(controller, CoopPlayerAnimatorParams.IsSliding, false);

            AddTrigger(controller, CoopPlayerAnimatorParams.TrigFire);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigReload);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigThrowGrenade);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigQuickMelee);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigWeaponSwap);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigHitReact);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigDeath);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigRevive);
            AddTrigger(controller, CoopPlayerAnimatorParams.TrigJump);
        }

        private static void AddFloat(AnimatorController c, string name) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Float });

        private static void AddInt(AnimatorController c, string name, int def) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Int, defaultInt = def });

        private static void AddBool(AnimatorController c, string name, bool def) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Bool, defaultBool = def });

        private static void AddTrigger(AnimatorController c, string name) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Trigger });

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
            float diag = radius * 0.7071f;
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
            AnimatorState state = sm.AddState(name, pos);
            state.motion = clip;
            state.writeDefaultValues = true;
            return state;
        }

        private static void WireWeaponHoldPair(
            AnimatorState hubState,
            AnimatorState hipState,
            AnimatorState adsState,
            int weaponClassInt)
        {
            AnimatorStateTransition fromHubToHip = hubState.AddTransition(hipState);
            fromHubToHip.hasExitTime = false;
            fromHubToHip.duration = 0.06f;
            fromHubToHip.hasFixedDuration = true;
            fromHubToHip.AddCondition(AnimatorConditionMode.Equals, weaponClassInt, CoopPlayerAnimatorParams.WeaponClass);
            if (adsState != null)
                fromHubToHip.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsAiming);

            AnimatorStateTransition hipToHub = hipState.AddTransition(hubState);
            hipToHub.hasExitTime = false;
            hipToHub.duration = 0.06f;
            hipToHub.hasFixedDuration = true;
            hipToHub.AddCondition(AnimatorConditionMode.NotEqual, weaponClassInt, CoopPlayerAnimatorParams.WeaponClass);

            if (adsState != null)
            {
                AnimatorStateTransition fromHubToAds = hubState.AddTransition(adsState);
                fromHubToAds.hasExitTime = false;
                fromHubToAds.duration = 0.06f;
                fromHubToAds.hasFixedDuration = true;
                fromHubToAds.AddCondition(AnimatorConditionMode.Equals, weaponClassInt, CoopPlayerAnimatorParams.WeaponClass);
                fromHubToAds.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsAiming);

                AnimatorStateTransition hipToAds = hipState.AddTransition(adsState);
                hipToAds.hasExitTime = false;
                hipToAds.duration = 0.08f;
                hipToAds.hasFixedDuration = true;
                hipToAds.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsAiming);

                AnimatorStateTransition adsToHip = adsState.AddTransition(hipState);
                adsToHip.hasExitTime = false;
                adsToHip.duration = 0.08f;
                adsToHip.hasFixedDuration = true;
                adsToHip.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsAiming);

                AnimatorStateTransition adsToHub = adsState.AddTransition(hubState);
                adsToHub.hasExitTime = false;
                adsToHub.duration = 0.06f;
                adsToHub.hasFixedDuration = true;
                adsToHub.AddCondition(AnimatorConditionMode.NotEqual, weaponClassInt, CoopPlayerAnimatorParams.WeaponClass);
            }
        }

        private static void AddWeaponActionTrigger(
            AnimatorStateMachine sm,
            string stateName,
            AnimationClip clip,
            Vector3 pos,
            string triggerName,
            int weaponClassInt,
            AnimatorState returnTarget)
        {
            AnimatorState state = AddClipState(sm, stateName, clip, pos);
            AnimatorStateTransition enter = sm.AddAnyStateTransition(state);
            enter.duration = 0.05f;
            enter.canTransitionToSelf = true;
            enter.AddCondition(AnimatorConditionMode.If, 0f, triggerName);
            enter.AddCondition(AnimatorConditionMode.Equals, weaponClassInt, CoopPlayerAnimatorParams.WeaponClass);
            AddExitTimeTransition(state, returnTarget, 0.90f, 0.08f);
        }

        private static void AddGlobalActionTrigger(
            AnimatorStateMachine sm,
            string stateName,
            AnimationClip clip,
            Vector3 pos,
            string triggerName,
            AnimatorState returnTarget)
        {
            AnimatorState state = AddClipState(sm, stateName, clip, pos);
            AnimatorStateTransition enter = sm.AddAnyStateTransition(state);
            enter.duration = 0.05f;
            enter.canTransitionToSelf = true;
            enter.AddCondition(AnimatorConditionMode.If, 0f, triggerName);
            AddExitTimeTransition(state, returnTarget, 0.90f, 0.08f);
        }

        private static void AddTransition(
            AnimatorState from,
            AnimatorState to,
            float duration,
            params AnimatorCondition[] conditions)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.hasFixedDuration = true;
            for (int i = 0; i < conditions.Length; i++)
                t.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].parameter);
        }

        private static void AddExitTimeTransition(AnimatorState from, AnimatorState to, float exitTime, float duration)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = duration;
            t.hasFixedDuration = true;
        }

        private static AnimatorCondition CondTrue(string p) => new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = p };
        private static AnimatorCondition CondFalse(string p) => new AnimatorCondition { mode = AnimatorConditionMode.IfNot, parameter = p };
        private static AnimatorCondition CondTrigger(string p) => new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = p };
        private static AnimatorCondition CondGreater(string p, float v) => new AnimatorCondition { mode = AnimatorConditionMode.Greater, threshold = v, parameter = p };
        private static AnimatorCondition CondLess(string p, float v) => new AnimatorCondition { mode = AnimatorConditionMode.Less, threshold = v, parameter = p };

        private static AnimationClip LoadPair(
            string maleFbxPath,
            string femaleFbxPath,
            Dictionary<AnimationClip, AnimationClip> maleToFemaleMap)
        {
            AnimationClip maleClip = ExtractClipRequired(maleFbxPath);
            AnimationClip femaleClip = ExtractClipRequired(femaleFbxPath);
            maleToFemaleMap[maleClip] = femaleClip;
            return maleClip;
        }

        private static AnimationClip ExtractClipRequired(string fbxPath)
        {
            if (!File.Exists(fbxPath))
                throw new InvalidOperationException($"[CoopZombies][HumanSoldier] Missing required animation FBX: {fbxPath}");

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }

            throw new InvalidOperationException($"[CoopZombies][HumanSoldier] No AnimationClip found inside FBX: {fbxPath}");
        }

        private static void EnsureFolderHierarchy(string assetFolderPath)
        {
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
