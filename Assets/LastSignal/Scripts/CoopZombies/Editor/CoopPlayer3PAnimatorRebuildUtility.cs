using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Domain;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Deterministic Editor setup tool rebuilding AC_CoopPlayer_3P.controller (and Female Override)
    /// with 100% coverage of all 213 In-Place Human Soldier clips across Combat, Idles, Misc, Movement, and Social
    /// (excluding only the 62 Root Motion [RM] duplicates for multiplayer CSP/NGO authority).
    /// </summary>
    public static class CoopPlayer3PAnimatorRebuildUtility
    {
        public const string PackRootDir = "Assets/ThirdParty/Animation/HumanSoldierAnimations";
        public const string MaleAnimsDir = PackRootDir + "/Animations/Male";
        public const string FemaleAnimsDir = PackRootDir + "/Animations/Female";
        public const string TacticalAnimDir = "Assets/LastSignal/Art/Animations/Tactical3P";
        public const string UpperBodyMaskPath = TacticalAnimDir + "/Mask_UpperBody_ArmsAndSpine.mask";
        public const string ControllerPath = TacticalAnimDir + "/AC_CoopPlayer_3P.controller";
        public const string FemaleOverridePath = TacticalAnimDir + "/AC_CoopPlayer_3P_Female.overrideController";
        public const string SurvivorPrefabPath = "Assets/LastSignal/Prefabs/Characters/PF_Survivor_3P_Starter.prefab";

        [MenuItem("Tools/LastSignal/RebuildCoopPlayer3PAnimator")]
        public static void RebuildAll()
        {
            EnsureFolder(TacticalAnimDir);

            AuditResult audit = AuditPackClips();
            AvatarMask upperMask = BuildOrUpdateUpperBodyMask();
            var maleToFemaleMap = new Dictionary<AnimationClip, AnimationClip>(256);
            var boundClips = new HashSet<AnimationClip>();

            string tempControllerPath = TacticalAnimDir + "/_Temp_AC_CoopPlayer_3P.controller";
            BuildFullController(tempControllerPath, upperMask, maleToFemaleMap, boundClips);

            // Verify 100% coverage against scanned In-Place clips
            int missingCount = 0;
            for (int i = 0; i < audit.InPlaceFbxPaths.Count; i++)
            {
                string path = audit.InPlaceFbxPaths[i];
                AnimationClip clip = ExtractClipRequired(path);
                if (!boundClips.Contains(clip))
                {
                    Debug.LogError($"[RebuildCoopPlayer3PAnimator] UNBOUND In-Place clip: {path}");
                    missingCount++;
                }
            }

            if (missingCount > 0)
            {
                AssetDatabase.DeleteAsset(tempControllerPath);
                throw new InvalidOperationException($"[RebuildCoopPlayer3PAnimator] Failed 100% coverage audit: {missingCount} unbound In-Place clips.");
            }

            AssetDatabase.SaveAssets();

            // Copy serialized YAML over ControllerPath to preserve its existing .meta GUID cleanly.
            if (File.Exists(ControllerPath))
            {
                File.Copy(tempControllerPath, ControllerPath, overwrite: true);
                AssetDatabase.DeleteAsset(tempControllerPath);
                AssetDatabase.ImportAsset(ControllerPath, ImportAssetOptions.ForceUpdate);
            }
            else
            {
                AssetDatabase.MoveAsset(tempControllerPath, ControllerPath);
                AssetDatabase.ImportAsset(ControllerPath, ImportAssetOptions.ForceUpdate);
            }

            AnimatorController savedController = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            ValidateSavedControllerIntegrity(savedController, audit);

            AnimatorOverrideController femaleOverride = BuildFemaleOverride(savedController, maleToFemaleMap);

            AssetDatabase.SaveAssets();

            RewireSurvivorPrefab(savedController);

            AssetDatabase.SaveAssets();

            Debug.Log(
                $"[RebuildCoopPlayer3PAnimator] PASS: Scanned={audit.TotalMaleFiles}, " +
                $"IntegratedInPlace={boundClips.Count}/{audit.InPlaceFbxPaths.Count}, " +
                $"ExcludedRM={audit.RootMotionFbxPaths.Count}, FemaleOverrides={maleToFemaleMap.Count}, Unused=0. " +
                $"Controller={ControllerPath}, FemaleOverride={femaleOverride.name}");
        }

        private static void ValidateSavedControllerIntegrity(AnimatorController savedController, AuditResult audit)
        {
            if (savedController == null)
                throw new InvalidOperationException("[RebuildCoopPlayer3PAnimator] Saved controller failed to reload from disk.");
            if (savedController.layers == null || savedController.layers.Length != 3)
                throw new InvalidOperationException($"[RebuildCoopPlayer3PAnimator] Expected 3 layers after reload, found {savedController.layers?.Length ?? 0}.");

            AnimatorStateMachine baseSm = savedController.layers[0].stateMachine;
            if (baseSm == null || baseSm.defaultState == null || baseSm.defaultState.name != "Locomotion_Stand")
                throw new InvalidOperationException($"[RebuildCoopPlayer3PAnimator] BaseLocomotion defaultState invalid after reload: '{baseSm?.defaultState?.name ?? "null"}'.");

            var standBt = baseSm.defaultState.motion as BlendTree;
            if (standBt == null || standBt.children == null || standBt.children.Length < 22)
                throw new InvalidOperationException($"[RebuildCoopPlayer3PAnimator] Locomotion_Stand BlendTree missing children after reload ({standBt?.children?.Length ?? 0}).");

            var savedClips = new HashSet<AnimationClip>(savedController.animationClips);
            int reloadedMissing = 0;
            for (int i = 0; i < audit.InPlaceFbxPaths.Count; i++)
            {
                AnimationClip clip = ExtractClipRequired(audit.InPlaceFbxPaths[i]);
                if (!savedClips.Contains(clip))
                    reloadedMissing++;
            }

            if (reloadedMissing > 0)
                throw new InvalidOperationException($"[RebuildCoopPlayer3PAnimator] Post-reload verification found {reloadedMissing} missing In-Place clips on disk.");
        }

        private static void RewireSurvivorPrefab(RuntimeAnimatorController controller)
        {
            if (controller == null || !File.Exists(SurvivorPrefabPath))
                return;

            GameObject root = PrefabUtility.LoadPrefabContents(SurvivorPrefabPath);
            try
            {
                if (!root.TryGetComponent<Animator>(out var anim))
                    anim = root.GetComponentInChildren<Animator>(true);
                if (anim != null)
                {
                    anim.runtimeAnimatorController = controller;
                    anim.applyRootMotion = false;
                    anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    EditorUtility.SetDirty(anim);
                }
                PrefabUtility.SaveAsPrefabAsset(root, SurvivorPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        public struct AuditResult
        {
            public int TotalMaleFiles;
            public List<string> InPlaceFbxPaths;
            public List<string> RootMotionFbxPaths;
        }

        public static AuditResult AuditPackClips()
        {
            var result = new AuditResult
            {
                InPlaceFbxPaths = new List<string>(256),
                RootMotionFbxPaths = new List<string>(64)
            };

            string[] categories = { "Combat", "Idles", "Misc", "Movement", "Social" };
            var inPlaceNames = new HashSet<string>(StringComparer.Ordinal);

            for (int c = 0; c < categories.Length; c++)
            {
                string catDir = MaleAnimsDir + "/" + categories[c];
                if (!Directory.Exists(catDir))
                    throw new DirectoryNotFoundException($"Missing Human Soldier folder: {catDir}");

                string[] files = Directory.GetFiles(catDir, "*.fbx", SearchOption.AllDirectories);
                Array.Sort(files, StringComparer.Ordinal);
                for (int i = 0; i < files.Length; i++)
                {
                    string assetPath = files[i].Replace('\\', '/');
                    result.TotalMaleFiles++;
                    bool isRm = assetPath.Contains("[RM]") || assetPath.Contains("/RootMotion/");
                    if (isRm)
                    {
                        result.RootMotionFbxPaths.Add(assetPath);
                    }
                    else
                    {
                        result.InPlaceFbxPaths.Add(assetPath);
                        inPlaceNames.Add(Path.GetFileName(assetPath));
                        VerifyClipImportSettings(assetPath);
                    }
                }
            }

            // Confirm every [RM] clip has an exact In-Place twin
            for (int i = 0; i < result.RootMotionFbxPaths.Count; i++)
            {
                string rmName = Path.GetFileName(result.RootMotionFbxPaths[i]);
                string expectedIp = rmName.Replace(" [RM]", string.Empty).Replace("[RM]", string.Empty);
                if (!inPlaceNames.Contains(expectedIp))
                    throw new InvalidOperationException($"[RebuildCoopPlayer3PAnimator] Root Motion clip without In-Place twin: {result.RootMotionFbxPaths[i]}");
            }

            return result;
        }

        private static void VerifyClipImportSettings(string fbxPath)
        {
            if (!(AssetImporter.GetAtPath(fbxPath) is ModelImporter importer))
                return;

            bool needsReimport = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                needsReimport = true;
            }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (!clips[i].lockRootRotation || !clips[i].lockRootHeightY || !clips[i].lockRootPositionXZ)
                    {
                        clips[i].lockRootRotation = true;
                        clips[i].lockRootHeightY = true;
                        clips[i].lockRootPositionXZ = true;
                        clips[i].keepOriginalOrientation = true;
                        clips[i].keepOriginalPositionY = true;
                        clips[i].keepOriginalPositionXZ = true;
                        needsReimport = true;
                    }
                }
                if (needsReimport)
                    importer.clipAnimations = clips;
            }

            if (needsReimport)
                importer.SaveAndReimport();
        }

        private static AvatarMask BuildOrUpdateUpperBodyMask()
        {
            AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(UpperBodyMaskPath);
            bool created = false;
            if (mask == null)
            {
                mask = new AvatarMask();
                created = true;
            }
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

            if (created)
                AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static AnimatorController BuildFullController(
            string targetControllerPath,
            AvatarMask upperMask,
            Dictionary<AnimationClip, AnimationClip> maleToFemaleMap,
            HashSet<AnimationClip> boundClips)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(targetControllerPath) != null)
                AssetDatabase.DeleteAsset(targetControllerPath);

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(targetControllerPath);
            AddAllParameters(controller);

            // Helper local function to load Male + Female pair and record in boundClips
            AnimationClip Load(string maleRelPath)
            {
                string mPath = MaleAnimsDir + "/" + maleRelPath;
                string fRel = maleRelPath.Replace("HumanM@", "HumanF@");
                string fPath = FemaleAnimsDir + "/" + fRel;
                AnimationClip m = ExtractClipRequired(mPath);
                AnimationClip f = ExtractClipRequired(fPath);
                boundClips.Add(m);
                if (!maleToFemaleMap.ContainsKey(m))
                    maleToFemaleMap.Add(m, f);
                return m;
            }

            // =================================================================
            // LAYER 0: BaseLocomotion (Full Body)
            // =================================================================
            AnimatorControllerLayer[] initLayers = controller.layers;
            initLayers[0].name = "BaseLocomotion";
            initLayers[0].defaultWeight = 1f;
            controller.layers = initLayers;
            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;

            AnimationClip idleMilitary = Load("Idles/HumanM@MilitaryIdle01.fbx");
            AnimationClip idleRelaxed = Load("Idles/HumanM@Idle01.fbx");
            AnimationClip idleToMil = Load("Idles/HumanM@Idle01-MilitaryIdle01.fbx");
            AnimationClip milToIdle = Load("Idles/HumanM@MilitaryIdle01-Idle01.fbx");
            AnimationClip idleBreak01 = Load("Idles/HumanM@Idle01_Break01.fbx");
            AnimationClip idleWounded = Load("Idles/HumanM@IdleWounded01.fbx");

            // 8-way Walk, 8-way Run, 5-way Sprint
            AnimationClip walkF = Load("Movement/Walk/HumanM@Walk01_Forward.fbx");
            AnimationClip walkFR = Load("Movement/Walk/HumanM@Walk01_ForwardRight.fbx");
            AnimationClip walkR = Load("Movement/Walk/HumanM@Walk01_Right.fbx");
            AnimationClip walkBR = Load("Movement/Walk/HumanM@Walk01_BackwardRight.fbx");
            AnimationClip walkB = Load("Movement/Walk/HumanM@Walk01_Backward.fbx");
            AnimationClip walkBL = Load("Movement/Walk/HumanM@Walk01_BackwardLeft.fbx");
            AnimationClip walkL = Load("Movement/Walk/HumanM@Walk01_Left.fbx");
            AnimationClip walkFL = Load("Movement/Walk/HumanM@Walk01_ForwardLeft.fbx");

            AnimationClip runF = Load("Movement/Run/HumanM@Run01_Forward.fbx");
            AnimationClip runFR = Load("Movement/Run/HumanM@Run01_ForwardRight.fbx");
            AnimationClip runR = Load("Movement/Run/HumanM@Run01_Right.fbx");
            AnimationClip runBR = Load("Movement/Run/HumanM@Run01_BackwardRight.fbx");
            AnimationClip runB = Load("Movement/Run/HumanM@Run01_Backward.fbx");
            AnimationClip runBL = Load("Movement/Run/HumanM@Run01_BackwardLeft.fbx");
            AnimationClip runL = Load("Movement/Run/HumanM@Run01_Left.fbx");
            AnimationClip runFL = Load("Movement/Run/HumanM@Run01_ForwardLeft.fbx");

            AnimationClip sprintF = Load("Movement/Sprint/HumanM@Sprint01_Forward.fbx");
            AnimationClip sprintFR = Load("Movement/Sprint/HumanM@Sprint01_ForwardRight.fbx");
            AnimationClip sprintR = Load("Movement/Sprint/HumanM@Sprint01_Right.fbx");
            AnimationClip sprintL = Load("Movement/Sprint/HumanM@Sprint01_Left.fbx");
            AnimationClip sprintFL = Load("Movement/Sprint/HumanM@Sprint01_ForwardLeft.fbx");

            // 6-way Strafe Walk + 6-way Strafe Run (used in ADS 8-way Blend Tree)
            AnimationClip swFR = Load("Movement/Strafe/StrafeWalk/HumanM@StrafeWalk01_ForwardRight.fbx");
            AnimationClip swR = Load("Movement/Strafe/StrafeWalk/HumanM@StrafeWalk01_Right.fbx");
            AnimationClip swBR = Load("Movement/Strafe/StrafeWalk/HumanM@StrafeWalk01_BackwardRight.fbx");
            AnimationClip swBL = Load("Movement/Strafe/StrafeWalk/HumanM@StrafeWalk01_BackwardLeft.fbx");
            AnimationClip swL = Load("Movement/Strafe/StrafeWalk/HumanM@StrafeWalk01_Left.fbx");
            AnimationClip swFL = Load("Movement/Strafe/StrafeWalk/HumanM@StrafeWalk01_ForwardLeft.fbx");

            AnimationClip srFR = Load("Movement/Strafe/StrafeRun/HumanM@StrafeRun01_ForwardRight.fbx");
            AnimationClip srR = Load("Movement/Strafe/StrafeRun/HumanM@StrafeRun01_Right.fbx");
            AnimationClip srBR = Load("Movement/Strafe/StrafeRun/HumanM@StrafeRun01_BackwardRight.fbx");
            AnimationClip srBL = Load("Movement/Strafe/StrafeRun/HumanM@StrafeRun01_BackwardLeft.fbx");
            AnimationClip srL = Load("Movement/Strafe/StrafeRun/HumanM@StrafeRun01_Left.fbx");
            AnimationClip srFL = Load("Movement/Strafe/StrafeRun/HumanM@StrafeRun01_ForwardLeft.fbx");

            // Crouch Idle + 8-way Crouch Walk + 6-way Crouch Strafe
            AnimationClip crouchIdle = Load("Movement/Crouch/HumanM@Crouch01_Idle.fbx");
            AnimationClip crouchF = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Forward.fbx");
            AnimationClip crouchFR = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_ForwardRight.fbx");
            AnimationClip crouchR = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Right.fbx");
            AnimationClip crouchBR = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_BackwardRight.fbx");
            AnimationClip crouchB = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Backward.fbx");
            AnimationClip crouchBL = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_BackwardLeft.fbx");
            AnimationClip crouchL = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_Left.fbx");
            AnimationClip crouchFL = Load("Movement/Crouch/CrouchWalk/HumanM@Crouch01_Walk_ForwardLeft.fbx");

            AnimationClip csFR = Load("Movement/Crouch/CrouchStrafe/HumanM@CrouchStrafe01_ForwardRight.fbx");
            AnimationClip csR = Load("Movement/Crouch/CrouchStrafe/HumanM@CrouchStrafe01_Right.fbx");
            AnimationClip csBR = Load("Movement/Crouch/CrouchStrafe/HumanM@CrouchStrafe01_BackwardRight.fbx");
            AnimationClip csBL = Load("Movement/Crouch/CrouchStrafe/HumanM@CrouchStrafe01_BackwardLeft.fbx");
            AnimationClip csL = Load("Movement/Crouch/CrouchStrafe/HumanM@CrouchStrafe01_Left.fbx");
            AnimationClip csFL = Load("Movement/Crouch/CrouchStrafe/HumanM@CrouchStrafe01_ForwardLeft.fbx");

            // Jump, Turn, Slide, Roll
            AnimationClip jumpBegin = Load("Movement/Jump/HumanM@Jump01 - Begin.fbx");
            AnimationClip jumpInPlace = Load("Movement/Jump/HumanM@Jump01.fbx");
            AnimationClip fallLoop = Load("Movement/Jump/HumanM@Fall01.fbx");
            AnimationClip jumpLand = Load("Movement/Jump/HumanM@Jump01 - Land.fbx");
            AnimationClip turnL = Load("Movement/Turn/HumanM@Turn01_Left.fbx");
            AnimationClip turnR = Load("Movement/Turn/HumanM@Turn01_Right.fbx");
            AnimationClip runSlide = Load("Movement/HumanM@RunSlide01.fbx");
            AnimationClip rollClip = Load("Movement/HumanM@Roll01.fbx");

            // Prone & Crawling
            AnimationClip proneBegin = Load("Movement/Prone/HumanM@Prone01-Begin.fbx");
            AnimationClip proneIdle = Load("Movement/Prone/HumanM@Prone01_Idle01.fbx");
            AnimationClip proneEnd = Load("Movement/Prone/HumanM@Prone01-End.fbx");
            AnimationClip crawlUnarmedF = Load("Movement/Prone/Crawling/HumanM@Prone01_Crawling01_Forward01.fbx");
            AnimationClip crawlUnarmedB = Load("Movement/Prone/Crawling/HumanM@Prone01_Crawling01_Backward01.fbx");
            AnimationClip crawlArIdle = Load("Combat/Prone/AssaultRifle/HumanM@Prone01_AssaultRifle_Idle01.fbx");
            AnimationClip crawlArF = Load("Movement/Prone/Crawling/HumanM@Prone01_AssaultRifle_Crawling01_Forward01.fbx");
            AnimationClip crawlArB = Load("Movement/Prone/Crawling/HumanM@Prone01_AssaultRifle_Crawling01_Backward01.fbx");
            AnimationClip crawlRifleIdle = Load("Combat/Prone/Rifle/HumanM@Prone01_Rifle_Idle01.fbx");
            AnimationClip crawlRifleF = Load("Movement/Prone/Crawling/HumanM@Prone01_Rifle_Crawling01_Forward01.fbx");
            AnimationClip crawlRifleB = Load("Movement/Prone/Crawling/HumanM@Prone01_Rifle_Crawling01_Backward01.fbx");
            AnimationClip crawlHeavyIdle = Load("Combat/Prone/Bazooka/HumanM@Prone01_Bazooka_Idle01.fbx");
            AnimationClip crawlHeavyF = Load("Movement/Prone/Crawling/HumanM@Prone01_Bazooka_Crawling01_Forward01.fbx");
            AnimationClip crawlHeavyB = Load("Movement/Prone/Crawling/HumanM@Prone01_Bazooka_Crawling01_Backward01.fbx");

            // Stand Locomotion (Idle + 8-way Walk + 8-way Run + 5-way Sprint)
            var standTree = Create2DTree(controller, "BT_Locomotion_Stand");
            standTree.AddChild(idleMilitary, new Vector2(0f, 0f));
            Add8WayRing(standTree, 0.50f, walkF, walkFR, walkR, walkBR, walkB, walkBL, walkL, walkFL);
            Add8WayRing(standTree, 1.00f, runF, runFR, runR, runBR, runB, runBL, runL, runFL);
            standTree.AddChild(sprintF, new Vector2(0f, 1.45f));
            standTree.AddChild(sprintFR, new Vector2(1.02f, 1.02f));
            standTree.AddChild(sprintR, new Vector2(1.45f, 0f));
            standTree.AddChild(sprintL, new Vector2(-1.45f, 0f));
            standTree.AddChild(sprintFL, new Vector2(-1.02f, 1.02f));
            EditorUtility.SetDirty(standTree);

            AnimatorState standState = baseSm.AddState("Locomotion_Stand", new Vector3(260f, 0f, 0f));
            standState.motion = standTree;
            standState.writeDefaultValues = true;
            baseSm.defaultState = standState;
            EditorUtility.SetDirty(baseSm);

            // ADS Locomotion (Idle + 8-way StrafeWalk + 8-way StrafeRun)
            var adsTree = Create2DTree(controller, "BT_Locomotion_ADS");
            adsTree.AddChild(idleMilitary, new Vector2(0f, 0f));
            Add8WayRing(adsTree, 0.50f, walkF, swFR, swR, swBR, walkB, swBL, swL, swFL);
            Add8WayRing(adsTree, 1.00f, runF, srFR, srR, srBR, runB, srBL, srL, srFL);
            EditorUtility.SetDirty(adsTree);

            AnimatorState adsState = baseSm.AddState("Locomotion_ADS", new Vector3(260f, -110f, 0f));
            adsState.motion = adsTree;
            adsState.writeDefaultValues = true;

            AddTransition(standState, adsState, 0.10f,
                CondTrue(CoopPlayerAnimatorParams.IsAiming),
                CondFalse(CoopPlayerAnimatorParams.IsCrouching),
                CondFalse(CoopPlayerAnimatorParams.IsProne),
                CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(adsState, standState, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsAiming));

            // Crouch Locomotion + Crouch ADS Locomotion
            var crouchTree = Create2DTree(controller, "BT_Locomotion_Crouch");
            crouchTree.AddChild(crouchIdle, new Vector2(0f, 0f));
            Add8WayRing(crouchTree, 0.60f, crouchF, crouchFR, crouchR, crouchBR, crouchB, crouchBL, crouchL, crouchFL);
            EditorUtility.SetDirty(crouchTree);

            AnimatorState crouchState = baseSm.AddState("Locomotion_Crouch", new Vector3(560f, 0f, 0f));
            crouchState.motion = crouchTree;
            crouchState.writeDefaultValues = true;

            var crouchAdsTree = Create2DTree(controller, "BT_Locomotion_Crouch_ADS");
            crouchAdsTree.AddChild(crouchIdle, new Vector2(0f, 0f));
            Add8WayRing(crouchAdsTree, 0.60f, crouchF, csFR, csR, csBR, crouchB, csBL, csL, csFL);
            EditorUtility.SetDirty(crouchAdsTree);

            AnimatorState crouchAdsState = baseSm.AddState("Locomotion_Crouch_ADS", new Vector3(560f, -110f, 0f));
            crouchAdsState.motion = crouchAdsTree;
            crouchAdsState.writeDefaultValues = true;

            AddTransition(standState, crouchState, 0.12f, CondTrue(CoopPlayerAnimatorParams.IsCrouching), CondFalse(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(adsState, crouchAdsState, 0.12f, CondTrue(CoopPlayerAnimatorParams.IsCrouching), CondFalse(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(crouchState, standState, 0.12f, CondFalse(CoopPlayerAnimatorParams.IsCrouching));
            AddTransition(crouchAdsState, standState, 0.12f, CondFalse(CoopPlayerAnimatorParams.IsCrouching));
            AddTransition(crouchState, crouchAdsState, 0.10f, CondTrue(CoopPlayerAnimatorParams.IsAiming));
            AddTransition(crouchAdsState, crouchState, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsAiming));

            // Idles SubSM
            AnimatorStateMachine idlesSm = baseSm.AddStateMachine("Idles", new Vector3(-20f, -110f, 0f));
            AnimatorState relaxedIdleState = AddClipState(idlesSm, "Idle_Relaxed", idleRelaxed, new Vector3(240f, 0f, 0f));
            AnimatorState idleToMilState = AddClipState(idlesSm, "Idle_ToMilitary", idleToMil, new Vector3(480f, 0f, 0f));
            AnimatorState milToIdleState = AddClipState(idlesSm, "Military_ToIdle", milToIdle, new Vector3(240f, -90f, 0f));
            AnimatorState idleBreakState = AddClipState(idlesSm, "Idle_Break01", idleBreak01, new Vector3(240f, 90f, 0f));
            AnimatorState woundedIdleState = AddClipState(idlesSm, "Idle_Wounded", idleWounded, new Vector3(240f, 180f, 0f));

            // TurnInPlace SubSM
            AnimatorStateMachine turnSm = baseSm.AddStateMachine("TurnInPlace", new Vector3(-20f, 0f, 0f));
            AnimatorState turnLeftState = AddClipState(turnSm, "Turn_Left", turnL, new Vector3(240f, -40f, 0f));
            AnimatorState turnRightState = AddClipState(turnSm, "Turn_Right", turnR, new Vector3(240f, 60f, 0f));

            // Airborne SubSM
            AnimatorStateMachine airSm = baseSm.AddStateMachine("Airborne", new Vector3(260f, 120f, 0f));
            AnimatorState jumpBeginState = AddClipState(airSm, "Jump_Begin", jumpBegin, new Vector3(220f, 0f, 0f));
            AnimatorState jumpInPlaceState = AddClipState(airSm, "Jump_InPlace", jumpInPlace, new Vector3(220f, 90f, 0f));
            jumpInPlaceState.speed = 1.65f;
            AnimatorState fallState = AddClipState(airSm, "Fall_Loop", fallLoop, new Vector3(460f, 40f, 0f));
            AnimatorState jumpLandState = AddClipState(airSm, "Jump_Land", jumpLand, new Vector3(680f, 40f, 0f));

            // Locomotion_Prone SubSM (Prone & Downed Crawl per WeaponType)
            AnimatorStateMachine proneSm = baseSm.AddStateMachine("Locomotion_Prone", new Vector3(260f, 230f, 0f));
            AnimatorState proneBeginState = AddClipState(proneSm, "Prone_Begin", proneBegin, new Vector3(200f, 0f, 0f));
            proneBeginState.speed = 1.85f;
            AnimatorState proneEndState = AddClipState(proneSm, "Prone_End", proneEnd, new Vector3(720f, 0f, 0f));
            proneEndState.speed = 1.6f;

            AnimatorState crawlUnarmedState = Add1DCrawlState(controller, proneSm, "Prone_Crawl_Unarmed", proneIdle, crawlUnarmedF, crawlUnarmedB, new Vector3(460f, -90f, 0f));
            AnimatorState crawlArState = Add1DCrawlState(controller, proneSm, "Prone_Crawl_AR", crawlArIdle, crawlArF, crawlArB, new Vector3(460f, -10f, 0f));
            AnimatorState crawlRifleState = Add1DCrawlState(controller, proneSm, "Prone_Crawl_Rifle", crawlRifleIdle, crawlRifleF, crawlRifleB, new Vector3(460f, 70f, 0f));
            AnimatorState crawlHeavyState = Add1DCrawlState(controller, proneSm, "Prone_Crawl_Heavy", crawlHeavyIdle, crawlHeavyF, crawlHeavyB, new Vector3(460f, 150f, 0f));

            // FullBodyActions SubSM (RunSlide, Roll, Social FullBody, Death01..05, DeathProne)
            AnimatorStateMachine fullBodySm = baseSm.AddStateMachine("FullBodyActions", new Vector3(560f, 230f, 0f));
            AnimatorState slideState = AddClipState(fullBodySm, "RunSlide", runSlide, new Vector3(220f, -80f, 0f));
            AnimatorState rollState = AddClipState(fullBodySm, "Roll", rollClip, new Vector3(220f, 0f, 0f));
            rollState.speed = 1.95f;

            // Idle transitions & immediate movement/action exits (eliminates gliding during Military<->Idle)
            AddTransition(standState, milToIdleState, 0.15f,
                CondTrue(CoopPlayerAnimatorParams.IsRelaxedIdle),
                CondLess(CoopPlayerAnimatorParams.Speed, 0.10f),
                CondFalse(CoopPlayerAnimatorParams.IsAiming),
                CondFalse(CoopPlayerAnimatorParams.IsReloading));
            AddExitTimeTransition(milToIdleState, relaxedIdleState, 0.90f, 0.10f);

            AnimatorState[] quickBreakIdleStates = { milToIdleState, relaxedIdleState, idleToMilState, idleBreakState };
            for (int i = 0; i < quickBreakIdleStates.Length; i++)
            {
                AnimatorState idleSt = quickBreakIdleStates[i];
                AddTransition(idleSt, standState, 0.08f, CondGreater(CoopPlayerAnimatorParams.Speed, 0.10f));
                AddTransition(idleSt, adsState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsAiming));
                AddTransition(idleSt, standState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsSprinting));
                AddTransition(idleSt, crouchState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsCrouching));
                AddTransition(idleSt, standState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsReloading));
                AddTransition(idleSt, jumpBeginState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJump));
                AddTransition(idleSt, jumpInPlaceState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJumpInPlace));
                AddTransition(idleSt, fallState, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsGrounded), CondFalse(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsProne));
                AddTransition(idleSt, slideState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            }

            AddTransition(relaxedIdleState, idleToMilState, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsRelaxedIdle));
            AddExitTimeTransition(idleToMilState, standState, 0.88f, 0.08f);

            AddTransition(standState, idleBreakState, 0.15f,
                CondTrigger(CoopPlayerAnimatorParams.TrigIdleBreak),
                CondLess(CoopPlayerAnimatorParams.Speed, 0.10f),
                CondFalse(CoopPlayerAnimatorParams.IsAiming),
                CondFalse(CoopPlayerAnimatorParams.IsReloading));
            AddExitTimeTransition(idleBreakState, standState, 0.92f, 0.12f);

            AddTransition(standState, woundedIdleState, 0.15f,
                CondTrue(CoopPlayerAnimatorParams.IsWounded),
                CondLess(CoopPlayerAnimatorParams.Speed, 0.10f),
                CondFalse(CoopPlayerAnimatorParams.IsDowned),
                CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddTransition(woundedIdleState, standState, 0.12f, CondFalse(CoopPlayerAnimatorParams.IsWounded));
            AddTransition(woundedIdleState, standState, 0.08f, CondGreater(CoopPlayerAnimatorParams.Speed, 0.10f));
            AddTransition(woundedIdleState, crouchState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsCrouching));
            AddTransition(woundedIdleState, jumpBeginState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJump));
            AddTransition(woundedIdleState, jumpInPlaceState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJumpInPlace));
            AddTransition(woundedIdleState, fallState, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsGrounded), CondFalse(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsProne));
            AddTransition(woundedIdleState, slideState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsDowned));

            // TurnInPlace transitions + crouch/air/slide exits
            AddTransition(standState, turnLeftState, 0.10f, CondLess(CoopPlayerAnimatorParams.TurnAngle, -35f), CondLess(CoopPlayerAnimatorParams.Speed, 0.12f));
            AddTransition(standState, turnRightState, 0.10f, CondGreater(CoopPlayerAnimatorParams.TurnAngle, 35f), CondLess(CoopPlayerAnimatorParams.Speed, 0.12f));
            AnimatorState[] turnStates = { turnLeftState, turnRightState };
            for (int i = 0; i < turnStates.Length; i++)
            {
                AnimatorState tSt = turnStates[i];
                if (tSt == turnLeftState)
                    AddTransition(tSt, standState, 0.10f, CondGreater(CoopPlayerAnimatorParams.TurnAngle, -15f));
                else
                    AddTransition(tSt, standState, 0.10f, CondLess(CoopPlayerAnimatorParams.TurnAngle, 15f));
                AddTransition(tSt, standState, 0.08f, CondGreater(CoopPlayerAnimatorParams.Speed, 0.12f));
                AddTransition(tSt, crouchState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsCrouching));
                AddTransition(tSt, jumpBeginState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJump));
                AddTransition(tSt, jumpInPlaceState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJumpInPlace));
                AddTransition(tSt, fallState, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsGrounded), CondFalse(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsProne));
                AddTransition(tSt, slideState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            }

            // Airborne transitions from Stand, ADS, Crouch, Crouch_ADS
            AnimatorState[] locoGroundStates = { standState, adsState, crouchState, crouchAdsState };
            for (int i = 0; i < locoGroundStates.Length; i++)
            {
                AnimatorState gSt = locoGroundStates[i];
                AddTransition(gSt, jumpBeginState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJump));
                AddTransition(gSt, jumpInPlaceState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJumpInPlace));
                AddTransition(gSt, fallState, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsGrounded), CondFalse(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsProne));
                if (gSt != slideState)
                    AddTransition(gSt, slideState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            }

            AddExitTimeTransition(jumpBeginState, fallState, 0.45f, 0.08f, CondLess(CoopPlayerAnimatorParams.VerticalVelocity, -0.5f));
            AddExitTimeTransition(jumpBeginState, fallState, 0.80f, 0.08f);
            AddExitTimeTransition(jumpInPlaceState, fallState, 0.80f, 0.08f);

            AddExitTimeTransition(jumpBeginState, jumpLandState, 0.25f, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsGrounded), CondLess(CoopPlayerAnimatorParams.VerticalVelocity, 0.1f));
            AddExitTimeTransition(jumpInPlaceState, jumpLandState, 0.25f, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsGrounded), CondLess(CoopPlayerAnimatorParams.VerticalVelocity, 0.1f));
            AddTransition(jumpBeginState, standState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsGrounded), CondGreater(CoopPlayerAnimatorParams.Speed, 0.20f), CondLess(CoopPlayerAnimatorParams.VerticalVelocity, 0.1f));
            AddTransition(jumpInPlaceState, standState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsGrounded), CondGreater(CoopPlayerAnimatorParams.Speed, 0.20f), CondLess(CoopPlayerAnimatorParams.VerticalVelocity, 0.1f));

            AddTransition(fallState, jumpLandState, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsGrounded));
            AddExitTimeTransition(jumpLandState, standState, 0.80f, 0.10f);
            AddTransition(jumpLandState, standState, 0.08f, CondGreater(CoopPlayerAnimatorParams.Speed, 0.12f));
            AddTransition(jumpLandState, crouchState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsCrouching));
            AddTransition(jumpLandState, adsState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsAiming));
            AddTransition(jumpLandState, jumpBeginState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJump));
            AddTransition(jumpLandState, jumpInPlaceState, 0.06f, CondTrigger(CoopPlayerAnimatorParams.TrigJumpInPlace));
            AddTransition(jumpLandState, slideState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsDowned));

            AnimatorState[] uprightSources =
            {
                standState, adsState, crouchState, crouchAdsState,
                woundedIdleState, relaxedIdleState, milToIdleState, idleToMilState, idleBreakState,
                turnLeftState, turnRightState, jumpLandState
            };
            for (int i = 0; i < uprightSources.Length; i++)
            {
                AddTransition(uprightSources[i], proneBeginState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDead));
                AddTransition(uprightSources[i], proneBeginState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsDead));
            }

            AddTransition(proneBeginState, proneEndState, 0.08f,
                CondFalse(CoopPlayerAnimatorParams.IsProne),
                CondFalse(CoopPlayerAnimatorParams.IsDowned),
                CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddExitTimeTransition(proneBeginState, crawlArState, 0.88f, 0.08f, CondEqual(CoopPlayerAnimatorParams.WeaponType, (int)SoldierWeaponType.AssaultRifle));
            AddExitTimeTransition(proneBeginState, crawlRifleState, 0.88f, 0.08f, CondEqual(CoopPlayerAnimatorParams.WeaponType, (int)SoldierWeaponType.Rifle));
            AddExitTimeTransition(proneBeginState, crawlHeavyState, 0.88f, 0.08f, CondEqual(CoopPlayerAnimatorParams.WeaponType, (int)SoldierWeaponType.Heavy));
            AddExitTimeTransition(proneBeginState, crawlUnarmedState, 0.88f, 0.08f);

            AnimatorState[] crawlStates = { crawlUnarmedState, crawlArState, crawlRifleState, crawlHeavyState };
            for (int i = 0; i < crawlStates.Length; i++)
            {
                AddTransition(crawlStates[i], proneEndState, 0.10f,
                    CondFalse(CoopPlayerAnimatorParams.IsProne),
                    CondFalse(CoopPlayerAnimatorParams.IsDowned),
                    CondFalse(CoopPlayerAnimatorParams.IsDead));
            }
            AddExitTimeTransition(proneEndState, crouchState, 0.88f, 0.10f, CondTrue(CoopPlayerAnimatorParams.IsCrouching));
            AddExitTimeTransition(proneEndState, standState, 0.88f, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsCrouching));

            // FullBodyActions transitions (RunSlide, Roll, Social FullBody, Death01..05, DeathProne)
            AddTransition(slideState, proneBeginState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddTransition(slideState, proneBeginState, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsDowned), CondFalse(CoopPlayerAnimatorParams.IsDead));
            AddTransition(slideState, crouchState, 0.12f, CondFalse(CoopPlayerAnimatorParams.IsSliding), CondTrue(CoopPlayerAnimatorParams.IsCrouching));
            AddTransition(slideState, standState, 0.12f, CondFalse(CoopPlayerAnimatorParams.IsSliding), CondFalse(CoopPlayerAnimatorParams.IsCrouching));

            AddAnyTransition(baseSm, rollState, 0.05f, CondTrigger(CoopPlayerAnimatorParams.TrigRoll));
            AddTransition(rollState, crouchState, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsRolling), CondTrue(CoopPlayerAnimatorParams.IsCrouching));
            AddTransition(rollState, standState, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsRolling), CondFalse(CoopPlayerAnimatorParams.IsCrouching));
            AddExitTimeTransition(rollState, standState, 0.90f, 0.10f);

            AnimationClip saluteUnarmed = Load("Social/HumanM@MilitarySalute01.fbx");
            AnimationClip saluteAr = Load("Social/HumanM@MilitarySalute01_AssaultRifle.fbx");
            AnimationClip saluteRifle = Load("Social/HumanM@MilitarySalute01_Rifle.fbx");
            AnimationClip saluteHeavy = Load("Social/HumanM@MilitarySalute01_Bazooka.fbx");

            AddSocialFbState(baseSm, fullBodySm, "Social_FB_Unarmed", saluteUnarmed, 1, new Vector3(480f, -80f, 0f), standState);
            AddSocialFbState(baseSm, fullBodySm, "Social_FB_AR", saluteAr, 2, new Vector3(480f, -10f, 0f), standState);
            AddSocialFbState(baseSm, fullBodySm, "Social_FB_Rifle", saluteRifle, 3, new Vector3(480f, 60f, 0f), standState);
            AddSocialFbState(baseSm, fullBodySm, "Social_FB_Heavy", saluteHeavy, 4, new Vector3(480f, 130f, 0f), standState);

            AnimationClip death1 = Load("Combat/HumanM@Death01.fbx");
            AnimationClip death2 = Load("Combat/HumanM@Death02.fbx");
            AnimationClip death3 = Load("Combat/HumanM@Death03.fbx");
            AnimationClip death4 = Load("Combat/HumanM@Death04.fbx");
            AnimationClip death5 = Load("Combat/HumanM@Death05.fbx");
            AnimationClip deathProne = Load("Combat/Prone/HumanM@Prone01_Death01.fbx");

            AnimatorState deathProneState = AddClipState(fullBodySm, "Death_Prone", deathProne, new Vector3(220f, 160f, 0f));
            AddDeathTransition(baseSm, deathProneState, standState, isProne: true, isDowned: false, -1);
            AddDeathTransition(baseSm, deathProneState, standState, isProne: false, isDowned: true, -1);
            AddDeathTransition(baseSm, AddClipState(fullBodySm, "Death_01", death1, new Vector3(220f, 230f, 0f)), standState, false, false, 0);
            AddDeathTransition(baseSm, AddClipState(fullBodySm, "Death_02", death2, new Vector3(220f, 290f, 0f)), standState, false, false, 1);
            AddDeathTransition(baseSm, AddClipState(fullBodySm, "Death_03", death3, new Vector3(220f, 350f, 0f)), standState, false, false, 2);
            AddDeathTransition(baseSm, AddClipState(fullBodySm, "Death_04", death4, new Vector3(220f, 410f, 0f)), standState, false, false, 3);
            AddDeathTransition(baseSm, AddClipState(fullBodySm, "Death_05", death5, new Vector3(220f, 470f, 0f)), standState, false, false, 4);

            // =================================================================
            // LAYER 1: UpperBody (Mask_UpperBody_ArmsAndSpine, Override)
            // =================================================================
            var upperSm = new AnimatorStateMachine { name = "SM_UpperBody" };
            AssetDatabase.AddObjectToAsset(upperSm, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = "UpperBody",
                stateMachine = upperSm,
                avatarMask = upperMask,
                blendingMode = AnimatorLayerBlendingMode.Override,
                defaultWeight = 1f,
                syncedLayerIndex = -1
            });

            AnimatorState upperHub = upperSm.AddState("Upper_Hub", new Vector3(0f, 0f, 0f));
            upperHub.motion = Load("Combat/AssaultRifle/HumanM@AssaultRifle_Aim01.fbx");
            upperHub.writeDefaultValues = true;
            upperSm.defaultState = upperHub;

            // Holds (Unarmed, Melee1H, Melee2H, Polearm, Sidearm, SidearmAlt, DualSidearm, AR, Rifle, Heavy)
            AddHoldState(upperSm, upperHub, "Hold_Unarmed", Load("Combat/HumanM@CombatIdle01.fbx"), (int)SoldierWeaponType.Unarmed, null, new Vector3(260f, -240f, 0f));
            AddHoldState(upperSm, upperHub, "Hold_Melee1H", Load("Combat/1H/HumanM@CombatIdle1H01.fbx"), (int)SoldierWeaponType.Melee1H, null, new Vector3(260f, -170f, 0f));
            AddHoldState(upperSm, upperHub, "Hold_Melee2H", Load("Combat/2H/HumanM@CombatIdle2H01.fbx"), (int)SoldierWeaponType.Melee2H, null, new Vector3(260f, -100f, 0f));
            AddHoldState(upperSm, upperHub, "Hold_Polearm", Load("Combat/Polearm/HumanM@CombatIdlePolearm01.fbx"), (int)SoldierWeaponType.Polearm, null, new Vector3(260f, -30f, 0f));

            AddWeaponFamilyStates(upperSm, upperHub, "Sidearm", (int)SoldierWeaponType.Sidearm, 40f,
                Load("Combat/Gun/HumanM@Gun_Aim01.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise01.fbx"),
                Load("Combat/Gun/HumanM@Gun_Aim01_Shoot01.fbx"),
                Load("Combat/Gun/HumanM@Gun_Aim01_Shoot02.fbx"),
                Load("Combat/Gun/HumanM@Gun_Aim01_Shoot03.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise01_Shoot01.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise01_Shoot02.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise01_Shoot03.fbx"),
                Load("Combat/Gun/HumanM@Gun_Reload01.fbx"));

            AddWeaponFamilyStates(upperSm, upperHub, "SidearmAlt", (int)SoldierWeaponType.SidearmAlt, 120f,
                Load("Combat/Gun/HumanM@Gun_Aim02.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise02.fbx"),
                Load("Combat/Gun/HumanM@Gun_Aim02_Shoot01.fbx"),
                Load("Combat/Gun/HumanM@Gun_Aim02_Shoot02.fbx"),
                Load("Combat/Gun/HumanM@Gun_Aim02_Shoot03.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise02_Shoot01.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise02_Shoot02.fbx"),
                Load("Combat/Gun/HumanM@Gun_AimPrecise02_Shoot03.fbx"),
                Load("Combat/Gun/HumanM@Gun_Reload02.fbx"));

            AddWeaponFamilyStates(upperSm, upperHub, "DualSidearm", (int)SoldierWeaponType.DualSidearm, 200f,
                Load("Combat/Gun/HumanM@DualGun_Aim01.fbx"),
                Load("Combat/Gun/HumanM@DualGun_AimPrecise01.fbx"),
                Load("Combat/Gun/HumanM@DualGun_Aim01_Shoot01.fbx"),
                Load("Combat/Gun/HumanM@DualGun_Aim01_Shoot02.fbx"),
                Load("Combat/Gun/HumanM@DualGun_Aim01_Shoot03.fbx"),
                Load("Combat/Gun/HumanM@DualGun_AimPrecise01_Shoot01.fbx"),
                Load("Combat/Gun/HumanM@DualGun_AimPrecise01_Shoot02.fbx"),
                Load("Combat/Gun/HumanM@DualGun_AimPrecise01_Shoot03.fbx"),
                Load("Combat/Gun/HumanM@DualGun_Reload01.fbx"));

            AddWeaponFamilyStates(upperSm, upperHub, "AssaultRifle", (int)SoldierWeaponType.AssaultRifle, 280f,
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_Aim01.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_Aim01_Shoot01.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_Aim01_Shoot02.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_Aim01_Shoot03.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01_Shoot01.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01_Shoot02.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_AimPrecise01_Shoot03.fbx"),
                Load("Combat/AssaultRifle/HumanM@AssaultRifle_Reload01.fbx"));

            AddWeaponFamilyStates(upperSm, upperHub, "Rifle", (int)SoldierWeaponType.Rifle, 360f,
                Load("Combat/Rifle/HumanM@Rifle_Aim01.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_AimPrecise01.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_Aim01_Shoot01.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_Aim01_Shoot02.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_Aim01_Shoot03.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_AimPrecise01_Shoot01.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_AimPrecise01_Shoot02.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_AimPrecise01_Shoot03.fbx"),
                Load("Combat/Rifle/HumanM@Rifle_Reload01.fbx"));

            AddWeaponFamilyStates(upperSm, upperHub, "Heavy", (int)SoldierWeaponType.Heavy, 440f,
                Load("Combat/Bazooka/HumanM@Bazooka_Aim01.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_AimPrecise01.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_Aim01_Shoot01.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_Aim01_Shoot02.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_Aim01_Shoot03.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_AimPrecise01_Shoot01.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_AimPrecise01_Shoot02.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_AimPrecise01_Shoot03.fbx"),
                Load("Combat/Bazooka/HumanM@Bazooka_Reload01.fbx"));

            // Prone UpperBody Combat SubSM (35 clips: 6 Aim, 18 Shoot, 6 Reload, 5 Prone Throw)
            AnimatorStateMachine proneUpperSm = upperSm.AddStateMachine("Prone_Combat", new Vector3(1100f, 0f, 0f));
            AddProneWeaponFamilyStates(upperSm, proneUpperSm, upperHub, "Prone_Sidearm", (int)SoldierWeaponType.Sidearm, 0f,
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim01.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim01_Shoot01.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim01_Shoot02.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim01_Shoot03.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Reload01.fbx"), null);
            AddProneWeaponFamilyStates(upperSm, proneUpperSm, upperHub, "Prone_SidearmAlt", (int)SoldierWeaponType.SidearmAlt, 70f,
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim02.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim02_Shoot01.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim02_Shoot02.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Aim02_Shoot03.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_Gun_Reload02.fbx"), null);
            AddProneWeaponFamilyStates(upperSm, proneUpperSm, upperHub, "Prone_DualSidearm", (int)SoldierWeaponType.DualSidearm, 140f,
                Load("Combat/Prone/Gun/HumanM@Prone01_DualGun_Aim01.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_DualGun_Aim01_Shoot01.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_DualGun_Aim01_Shoot02.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_DualGun_Aim01_Shoot03.fbx"),
                Load("Combat/Prone/Gun/HumanM@Prone01_DualGun_Reload01.fbx"), null);
            AddProneWeaponFamilyStates(upperSm, proneUpperSm, upperHub, "Prone_AR", (int)SoldierWeaponType.AssaultRifle, 210f,
                Load("Combat/Prone/AssaultRifle/HumanM@Prone01_AssaultRifle_Aim01.fbx"),
                Load("Combat/Prone/AssaultRifle/HumanM@Prone01_AssaultRifle_Aim01_Shoot01.fbx"),
                Load("Combat/Prone/AssaultRifle/HumanM@Prone01_AssaultRifle_Aim01_Shoot02.fbx"),
                Load("Combat/Prone/AssaultRifle/HumanM@Prone01_AssaultRifle_Aim01_Shoot03.fbx"),
                Load("Combat/Prone/AssaultRifle/HumanM@Prone01_AssaultRifle_Reload01.fbx"),
                Load("Combat/Prone/AssaultRifle/HumanM@Prone01_AssaultRifle_ThrowGrenade01_L.fbx"));
            AddProneWeaponFamilyStates(upperSm, proneUpperSm, upperHub, "Prone_Rifle", (int)SoldierWeaponType.Rifle, 280f,
                Load("Combat/Prone/Rifle/HumanM@Prone01_Rifle_Aim01.fbx"),
                Load("Combat/Prone/Rifle/HumanM@Prone01_Rifle_Aim01_Shoot01.fbx"),
                Load("Combat/Prone/Rifle/HumanM@Prone01_Rifle_Aim01_Shoot02.fbx"),
                Load("Combat/Prone/Rifle/HumanM@Prone01_Rifle_Aim01_Shoot03.fbx"),
                Load("Combat/Prone/Rifle/HumanM@Prone01_Rifle_Reload01.fbx"),
                Load("Combat/Prone/Rifle/HumanM@Prone01_Rifle_ThrowGrenade01_L.fbx"));
            AddProneWeaponFamilyStates(upperSm, proneUpperSm, upperHub, "Prone_Heavy", (int)SoldierWeaponType.Heavy, 350f,
                Load("Combat/Prone/Bazooka/HumanM@Prone01_Bazooka_Aim01.fbx"),
                Load("Combat/Prone/Bazooka/HumanM@Prone01_Bazooka_Aim01_Shoot01.fbx"),
                Load("Combat/Prone/Bazooka/HumanM@Prone01_Bazooka_Aim01_Shoot02.fbx"),
                Load("Combat/Prone/Bazooka/HumanM@Prone01_Bazooka_Aim01_Shoot03.fbx"),
                Load("Combat/Prone/Bazooka/HumanM@Prone01_Bazooka_Reload01.fbx"),
                Load("Combat/Prone/Bazooka/HumanM@Prone01_Bazooka_ThrowGrenade01_L.fbx"));

            AddProneThrowFallback(upperSm, proneUpperSm, upperHub, "Prone_Throw_R", Load("Combat/Prone/HumanM@Prone01_ThrowGrenade01_R.fbx"), true);
            AddProneThrowFallback(upperSm, proneUpperSm, upperHub, "Prone_Throw_L", Load("Combat/Prone/HumanM@Prone01_ThrowGrenade01_L.fbx"), false);

            // Melee SubSM (5 clips)
            AnimatorStateMachine meleeSm = upperSm.AddStateMachine("Melee", new Vector3(1100f, 120f, 0f));
            AddVariantAction(upperSm, meleeSm, upperHub, "Melee_1H_R", Load("Combat/1H/HumanM@Attack1H01_R.fbx"), "TrigMelee", CoopPlayerAnimatorParams.MeleeVariant, 0, new Vector3(200f, 0f, 0f), canTransitionToSelf: true);
            AddVariantAction(upperSm, meleeSm, upperHub, "Melee_1H_L", Load("Combat/1H/HumanM@Attack1H01_L.fbx"), "TrigMelee", CoopPlayerAnimatorParams.MeleeVariant, 1, new Vector3(200f, 60f, 0f), canTransitionToSelf: true);
            AddVariantAction(upperSm, meleeSm, upperHub, "Melee_2H", Load("Combat/2H/HumanM@Attack2H01.fbx"), "TrigMelee", CoopPlayerAnimatorParams.MeleeVariant, 2, new Vector3(200f, 120f, 0f), canTransitionToSelf: true);
            AddVariantAction(upperSm, meleeSm, upperHub, "Melee_Polearm", Load("Combat/Polearm/HumanM@AttackPolearm01.fbx"), "TrigMelee", CoopPlayerAnimatorParams.MeleeVariant, 3, new Vector3(200f, 180f, 0f), canTransitionToSelf: true);
            AddVariantAction(upperSm, meleeSm, upperHub, "Melee_Shove", Load("Combat/Shield/HumanM@AttackShield01.fbx"), "TrigMelee", CoopPlayerAnimatorParams.MeleeVariant, 4, new Vector3(200f, 240f, 0f), canTransitionToSelf: true);

            // Grenade SubSM (4 clips)
            AnimatorStateMachine grenadeSm = upperSm.AddStateMachine("Grenade", new Vector3(1100f, 220f, 0f));
            AddVariantAction(upperSm, grenadeSm, upperHub, "Throw_Frag_R", Load("Combat/Grenade/HumanM@ThrowGrenade01_R.fbx"), CoopPlayerAnimatorParams.TrigThrowGrenade, CoopPlayerAnimatorParams.ThrowVariant, 0, new Vector3(200f, 0f, 0f), requireNotProne: true);
            AddVariantAction(upperSm, grenadeSm, upperHub, "Throw_Molotov_R", Load("Combat/Grenade/HumanM@ThrowGrenade02_R.fbx"), CoopPlayerAnimatorParams.TrigThrowGrenade, CoopPlayerAnimatorParams.ThrowVariant, 1, new Vector3(200f, 60f, 0f), requireNotProne: true);
            AddVariantAction(upperSm, grenadeSm, upperHub, "Throw_Decoy_L", Load("Combat/Grenade/HumanM@ThrowGrenade01_L.fbx"), CoopPlayerAnimatorParams.TrigThrowGrenade, CoopPlayerAnimatorParams.ThrowVariant, 2, new Vector3(200f, 120f, 0f), requireNotProne: true);
            AddVariantAction(upperSm, grenadeSm, upperHub, "Throw_Short_L", Load("Combat/Grenade/HumanM@ThrowGrenade02_L.fbx"), CoopPlayerAnimatorParams.TrigThrowGrenade, CoopPlayerAnimatorParams.ThrowVariant, 3, new Vector3(200f, 180f, 0f), requireNotProne: true);

            // Equip / Holster SubSM (12 clips)
            AnimatorStateMachine equipSm = upperSm.AddStateMachine("Equip", new Vector3(1100f, 320f, 0f));
            string[] equipPaths =
            {
                "Misc/Unsheathe/HumanM@SheatheBack01_R.fbx",
                "Misc/Unsheathe/HumanM@SheatheBack01_L.fbx",
                "Misc/Unsheathe/HumanM@SheatheBack01_Both.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheBack01_R.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheBack01_L.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheBack01_Both.fbx",
                "Misc/Unsheathe/HumanM@SheatheHips01_R.fbx",
                "Misc/Unsheathe/HumanM@SheatheHips01_L.fbx",
                "Misc/Unsheathe/HumanM@SheatheHips01_Both.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheHips01_R.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheHips01_L.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheHips01_Both.fbx"
            };
            for (int i = 0; i < equipPaths.Length; i++)
            {
                string stName = Path.GetFileNameWithoutExtension(equipPaths[i]).Replace("HumanM@", string.Empty);
                AddVariantAction(upperSm, equipSm, upperHub, stName, Load(equipPaths[i]), CoopPlayerAnimatorParams.TrigEquip, CoopPlayerAnimatorParams.EquipActionId, i + 1, new Vector3(200f, i * 55f, 0f));
            }

            // Misc Interactions SubSM (6 clips)
            AnimatorStateMachine miscSm = upperSm.AddStateMachine("Misc", new Vector3(1100f, 420f, 0f));
            string[] miscPaths =
            {
                "Misc/Unsheathe/HumanM@UnsheatheGeneral01_R.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheGeneral01_L.fbx",
                "Misc/Unsheathe/HumanM@UnsheatheGeneral01_Dual.fbx",
                "Misc/Unsheathe/HumanM@Prone01_UnsheatheGeneral01_R.fbx",
                "Misc/Unsheathe/HumanM@Prone01_UnsheatheGeneral01_L.fbx",
                "Misc/Unsheathe/HumanM@Prone01_UnsheatheGeneral01_Dual.fbx"
            };
            for (int i = 0; i < miscPaths.Length; i++)
            {
                string stName = "Misc_" + Path.GetFileNameWithoutExtension(miscPaths[i]).Replace("HumanM@", string.Empty);
                AddVariantAction(upperSm, miscSm, upperHub, stName, Load(miscPaths[i]), CoopPlayerAnimatorParams.TrigMisc, CoopPlayerAnimatorParams.MiscActionId, i + 1, new Vector3(200f, i * 55f, 0f));
            }

            // Social UpperBody SubSM (4 clips)
            AnimatorStateMachine socialUbSm = upperSm.AddStateMachine("Social_UpperBody", new Vector3(1100f, 520f, 0f));
            AnimatorState[] socialUbStates =
            {
                AddVariantAction(upperSm, socialUbSm, upperHub, "Social_UB_Unarmed", saluteUnarmed, CoopPlayerAnimatorParams.TrigSocial, CoopPlayerAnimatorParams.SocialId, 1, new Vector3(200f, 0f, 0f)),
                AddVariantAction(upperSm, socialUbSm, upperHub, "Social_UB_AR", saluteAr, CoopPlayerAnimatorParams.TrigSocial, CoopPlayerAnimatorParams.SocialId, 2, new Vector3(200f, 60f, 0f)),
                AddVariantAction(upperSm, socialUbSm, upperHub, "Social_UB_Rifle", saluteRifle, CoopPlayerAnimatorParams.TrigSocial, CoopPlayerAnimatorParams.SocialId, 3, new Vector3(200f, 120f, 0f)),
                AddVariantAction(upperSm, socialUbSm, upperHub, "Social_UB_Heavy", saluteHeavy, CoopPlayerAnimatorParams.TrigSocial, CoopPlayerAnimatorParams.SocialId, 4, new Vector3(200f, 180f, 0f))
            };
            for (int i = 0; i < socialUbStates.Length; i++)
            {
                AnimatorState st = socialUbStates[i];
                AddTransition(st, upperHub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsAiming));
                AddTransition(st, upperHub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsSprinting));
                AddTransition(st, upperHub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsReloading));
                AddTransition(st, upperHub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsProne));
                AddTransition(st, upperHub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsDowned));
            }

            // =================================================================
            // LAYER 2: Additive_Reactions (Directional Hit Flinch)
            // =================================================================
            var addSm = new AnimatorStateMachine { name = "SM_AdditiveReactions" };
            AssetDatabase.AddObjectToAsset(addSm, controller);
            controller.AddLayer(new AnimatorControllerLayer
            {
                name = "Additive_Reactions",
                stateMachine = addSm,
                avatarMask = upperMask,
                blendingMode = AnimatorLayerBlendingMode.Additive,
                defaultWeight = 1f,
                syncedLayerIndex = -1
            });

            AnimatorState addIdle = addSm.AddState("Additive_Idle", new Vector3(180f, 0f, 0f));
            addIdle.motion = null;
            addIdle.writeDefaultValues = true;
            addSm.defaultState = addIdle;

            AnimationClip hitCombat = Load("Combat/HumanM@CombatDamage01.fbx");
            AnimationClip hitFront = Load("Combat/HumanM@Damage01.fbx");
            AnimationClip hitBack = Load("Combat/HumanM@Damage02.fbx");
            AnimationClip hitLeft = Load("Combat/HumanM@Damage03.fbx");
            AnimationClip hitRight = Load("Combat/HumanM@Damage04.fbx");
            AnimationClip hitHeavy = Load("Combat/HumanM@Damage05.fbx");
            AnimationClip hitProne = Load("Combat/Prone/HumanM@Prone01_Damage01.fbx");

            AddHitReactState(addSm, addIdle, "HitReact_Prone", hitProne, new Vector3(480f, -60f, 0f), isProne: true, -1);
            AddHitReactState(addSm, addIdle, "HitReact_CombatFlinch", hitCombat, new Vector3(480f, 0f, 0f), false, 0);
            AddHitReactState(addSm, addIdle, "HitReact_Front", hitFront, new Vector3(480f, 60f, 0f), false, 1);
            AddHitReactState(addSm, addIdle, "HitReact_Back", hitBack, new Vector3(480f, 120f, 0f), false, 2);
            AddHitReactState(addSm, addIdle, "HitReact_Left", hitLeft, new Vector3(480f, 180f, 0f), false, 3);
            AddHitReactState(addSm, addIdle, "HitReact_Right", hitRight, new Vector3(480f, 240f, 0f), false, 4);
            AddHitReactState(addSm, addIdle, "HitReact_Heavy", hitHeavy, new Vector3(480f, 300f, 0f), false, 5);

            EditorUtility.SetDirty(baseSm);
            EditorUtility.SetDirty(upperSm);
            EditorUtility.SetDirty(addSm);
            controller.name = "AC_CoopPlayer_3P";
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            return controller;
        }

        private static AnimatorOverrideController BuildFemaleOverride(
            AnimatorController baseController,
            Dictionary<AnimationClip, AnimationClip> maleToFemaleMap)
        {
            AnimatorOverrideController overrideCtrl = AssetDatabase.LoadAssetAtPath<AnimatorOverrideController>(FemaleOverridePath);
            bool created = false;
            if (overrideCtrl == null)
            {
                overrideCtrl = new AnimatorOverrideController(baseController)
                {
                    name = "AC_CoopPlayer_3P_Female"
                };
                created = true;
            }
            else
            {
                overrideCtrl.runtimeAnimatorController = baseController;
            }

            var overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>(maleToFemaleMap.Count);
            overrideCtrl.GetOverrides(overrides);
            for (int i = 0; i < overrides.Count; i++)
            {
                AnimationClip key = overrides[i].Key;
                if (key != null && maleToFemaleMap.TryGetValue(key, out AnimationClip femaleClip) && femaleClip != null)
                    overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(key, femaleClip);
            }
            overrideCtrl.ApplyOverrides(overrides);

            if (created)
                AssetDatabase.CreateAsset(overrideCtrl, FemaleOverridePath);
            EditorUtility.SetDirty(overrideCtrl);
            return overrideCtrl;
        }

        private static void AddAllParameters(AnimatorController c)
        {
            // Legacy/Core parameters preserved for 100% compatibility
            AddFloat(c, "MoveX");
            AddFloat(c, "MoveY");
            AddFloat(c, "MoveSpeed");
            AddFloat(c, "AimPitch");
            AddInt(c, "WeaponArchetype", 0);
            AddBool(c, "IsSprinting", false);
            AddBool(c, "IsCrouching", false);
            AddBool(c, "IsGrounded", true);
            AddBool(c, "IsAds", false);
            AddBool(c, "IsDowned", false);
            AddBool(c, "IsReviving", false);
            AddTrigger(c, "TrigFire");
            AddTrigger(c, "TrigReload");
            AddTrigger(c, "TrigMelee");

            // Full Human Soldier 3P parameters
            AddFloat(c, CoopPlayerAnimatorParams.Speed);
            AddInt(c, CoopPlayerAnimatorParams.Stance, 0);
            AddBool(c, CoopPlayerAnimatorParams.IsAiming, false);
            AddBool(c, CoopPlayerAnimatorParams.IsReloading, false);
            AddFloat(c, "ReloadSpeed", 1.0f);
            AddBool(c, CoopPlayerAnimatorParams.IsProne, false);
            AddBool(c, CoopPlayerAnimatorParams.IsSliding, false);
            AddBool(c, CoopPlayerAnimatorParams.IsRolling, false);
            AddBool(c, CoopPlayerAnimatorParams.IsDead, false);
            AddBool(c, CoopPlayerAnimatorParams.IsWounded, false);
            AddBool(c, CoopPlayerAnimatorParams.IsRelaxedIdle, false);
            AddFloat(c, CoopPlayerAnimatorParams.VerticalVelocity);
            AddInt(c, CoopPlayerAnimatorParams.WeaponType, (int)SoldierWeaponType.Sidearm);
            AddFloat(c, CoopPlayerAnimatorParams.TurnAngle);
            AddInt(c, CoopPlayerAnimatorParams.FireVariant, 0);
            AddInt(c, CoopPlayerAnimatorParams.MeleeVariant, 0);
            AddInt(c, CoopPlayerAnimatorParams.ThrowVariant, 0);
            AddInt(c, CoopPlayerAnimatorParams.DamageDir, 1);
            AddInt(c, CoopPlayerAnimatorParams.DeathVariant, 0);
            AddInt(c, CoopPlayerAnimatorParams.EquipActionId, 0);
            AddInt(c, CoopPlayerAnimatorParams.MiscActionId, 0);
            AddInt(c, CoopPlayerAnimatorParams.SocialId, 0);

            AddTrigger(c, CoopPlayerAnimatorParams.TrigJump);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigJumpInPlace);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigRoll);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigThrowGrenade);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigHitReact);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigDeath);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigRevive);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigEquip);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigMisc);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigSocial);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigSocialFullBody);
            AddTrigger(c, CoopPlayerAnimatorParams.TrigIdleBreak);
        }

        private static BlendTree Create2DTree(AnimatorController c, string name)
        {
            var tree = new BlendTree
            {
                name = name,
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = "MoveX",
                blendParameterY = "MoveY",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(tree, c);
            return tree;
        }

        private static AnimatorState Add1DCrawlState(
            AnimatorController c,
            AnimatorStateMachine sm,
            string stateName,
            AnimationClip idle,
            AnimationClip fwd,
            AnimationClip bwd,
            Vector3 pos)
        {
            var tree = new BlendTree
            {
                name = "BT_" + stateName,
                blendType = BlendTreeType.Simple1D,
                blendParameter = "MoveY",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(tree, c);
            tree.AddChild(bwd, -0.5f);
            tree.AddChild(idle, 0f);
            tree.AddChild(fwd, 0.5f);
            EditorUtility.SetDirty(tree);
            AnimatorState st = sm.AddState(stateName, pos);
            st.motion = tree;
            st.writeDefaultValues = true;
            return st;
        }

        private static void AddHoldState(
            AnimatorStateMachine upperSm,
            AnimatorState hub,
            string name,
            AnimationClip clip,
            int weaponTypeInt,
            AnimationClip adsClip,
            Vector3 pos)
        {
            AnimatorState hip = AddClipState(upperSm, name, clip, pos);
            AddTransition(hub, hip, 0.06f, CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt), CondFalse(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(hip, hub, 0.06f, CondNotEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(hip, hub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsProne));
            AddTransition(hip, hub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsDowned));
        }

        private static void AddWeaponFamilyStates(
            AnimatorStateMachine upperSm,
            AnimatorState hub,
            string familyName,
            int weaponTypeInt,
            float yPos,
            AnimationClip hipClip,
            AnimationClip adsClip,
            AnimationClip hipShoot1,
            AnimationClip hipShoot2,
            AnimationClip hipShoot3,
            AnimationClip adsShoot1,
            AnimationClip adsShoot2,
            AnimationClip adsShoot3,
            AnimationClip reloadClip)
        {
            AnimatorState hip = AddClipState(upperSm, familyName + "_Hip", hipClip, new Vector3(260f, yPos, 0f));
            AnimatorState ads = AddClipState(upperSm, familyName + "_ADS", adsClip, new Vector3(520f, yPos, 0f));

            AddTransition(hub, hip, 0.06f, CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt), CondFalse(CoopPlayerAnimatorParams.IsAiming), CondFalse(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(hub, ads, 0.06f, CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt), CondTrue(CoopPlayerAnimatorParams.IsAiming), CondFalse(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(hip, ads, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsAiming));
            AddTransition(ads, hip, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsAiming));
            AddTransition(hip, hub, 0.06f, CondNotEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(ads, hub, 0.06f, CondNotEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(hip, hub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsProne));
            AddTransition(ads, hub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsProne));
            AddTransition(hip, hub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(ads, hub, 0.06f, CondTrue(CoopPlayerAnimatorParams.IsDowned));

            AnimationClip[] hipShoots = { hipShoot1, hipShoot2, hipShoot3 };
            AnimationClip[] adsShoots = { adsShoot1, adsShoot2, adsShoot3 };
            for (int v = 0; v < 3; v++)
            {
                AnimatorState hShoot = AddClipState(upperSm, $"{familyName}_Hip_Shoot0{v + 1}", hipShoots[v], new Vector3(780f, yPos + v * 20f, 0f));
                AddAnyTransition(upperSm, hShoot, 0.03f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigFire),
                    CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt),
                    CondEqual(CoopPlayerAnimatorParams.FireVariant, v),
                    CondFalse(CoopPlayerAnimatorParams.IsAiming),
                    CondFalse(CoopPlayerAnimatorParams.IsProne),
                    CondFalse(CoopPlayerAnimatorParams.IsDowned));
                AddExitTimeTransition(hShoot, hip, 0.88f, 0.06f);

                AnimatorState aShoot = AddClipState(upperSm, $"{familyName}_ADS_Shoot0{v + 1}", adsShoots[v], new Vector3(940f, yPos + v * 20f, 0f));
                AddAnyTransition(upperSm, aShoot, 0.03f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigFire),
                    CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt),
                    CondEqual(CoopPlayerAnimatorParams.FireVariant, v),
                    CondTrue(CoopPlayerAnimatorParams.IsAiming),
                    CondFalse(CoopPlayerAnimatorParams.IsProne),
                    CondFalse(CoopPlayerAnimatorParams.IsDowned));
                AddExitTimeTransition(aShoot, ads, 0.88f, 0.06f);
            }

            AnimatorState rel = AddClipState(upperSm, familyName + "_Reload", reloadClip, new Vector3(520f, yPos + 40f, 0f));
            rel.speedParameter = "ReloadSpeed";
            rel.speedParameterActive = true;
            AddAnyTransition(upperSm, rel, 0.06f, canTransitionToSelf: false,
                CondTrigger(CoopPlayerAnimatorParams.TrigReload),
                CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt),
                CondFalse(CoopPlayerAnimatorParams.IsProne),
                CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(rel, hub, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsReloading));
            AddTransition(rel, hub, 0.06f, CondNotEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(rel, hub, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsProne));
            AddTransition(rel, hub, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsDowned));
            AddExitTimeTransition(rel, rel, 0.94f, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsReloading));
            AddExitTimeTransition(rel, hub, 0.95f, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsReloading));
        }

        private static void AddProneWeaponFamilyStates(
            AnimatorStateMachine rootUpperSm,
            AnimatorStateMachine proneSm,
            AnimatorState hub,
            string familyName,
            int weaponTypeInt,
            float yPos,
            AnimationClip aimClip,
            AnimationClip shoot1,
            AnimationClip shoot2,
            AnimationClip shoot3,
            AnimationClip reloadClip,
            AnimationClip throwClipOrNull)
        {
            AnimatorState aim = AddClipState(proneSm, familyName + "_Aim", aimClip, new Vector3(200f, yPos, 0f));
            AddTransition(hub, aim, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsProne), CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(hub, aim, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsDowned), CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(aim, hub, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddTransition(aim, hub, 0.08f, CondNotEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));

            AnimationClip[] shoots = { shoot1, shoot2, shoot3 };
            for (int v = 0; v < 3; v++)
            {
                AnimatorState sh = AddClipState(proneSm, $"{familyName}_Shoot0{v + 1}", shoots[v], new Vector3(440f, yPos + v * 18f, 0f));
                AddAnyTransition(rootUpperSm, sh, 0.03f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigFire),
                    CondTrue(CoopPlayerAnimatorParams.IsProne),
                    CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt),
                    CondEqual(CoopPlayerAnimatorParams.FireVariant, v));
                AddAnyTransition(rootUpperSm, sh, 0.03f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigFire),
                    CondTrue(CoopPlayerAnimatorParams.IsDowned),
                    CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt),
                    CondEqual(CoopPlayerAnimatorParams.FireVariant, v));
                AddExitTimeTransition(sh, aim, 0.88f, 0.06f);
            }

            AnimatorState rel = AddClipState(proneSm, familyName + "_Reload", reloadClip, new Vector3(680f, yPos, 0f));
            rel.speedParameter = "ReloadSpeed";
            rel.speedParameterActive = true;
            AddAnyTransition(rootUpperSm, rel, 0.06f, canTransitionToSelf: false,
                CondTrigger(CoopPlayerAnimatorParams.TrigReload),
                CondTrue(CoopPlayerAnimatorParams.IsProne),
                CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddAnyTransition(rootUpperSm, rel, 0.06f, canTransitionToSelf: false,
                CondTrigger(CoopPlayerAnimatorParams.TrigReload),
                CondTrue(CoopPlayerAnimatorParams.IsDowned),
                CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(rel, aim, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsReloading));
            AddTransition(rel, hub, 0.06f, CondNotEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt));
            AddTransition(rel, hub, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsProne), CondFalse(CoopPlayerAnimatorParams.IsDowned));
            AddExitTimeTransition(rel, rel, 0.94f, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsReloading));
            AddExitTimeTransition(rel, aim, 0.95f, 0.08f, CondFalse(CoopPlayerAnimatorParams.IsReloading));

            if (throwClipOrNull != null)
            {
                AnimatorState thr = AddClipState(proneSm, familyName + "_ThrowL", throwClipOrNull, new Vector3(900f, yPos, 0f));
                AddAnyTransition(rootUpperSm, thr, 0.06f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigThrowGrenade),
                    CondTrue(CoopPlayerAnimatorParams.IsProne),
                    CondEqual(CoopPlayerAnimatorParams.WeaponType, weaponTypeInt),
                    CondGreater(CoopPlayerAnimatorParams.ThrowVariant, 1));
                AddExitTimeTransition(thr, aim, 0.90f, 0.08f);
            }
        }

        private static void AddProneThrowFallback(
            AnimatorStateMachine rootUpperSm,
            AnimatorStateMachine proneSm,
            AnimatorState hub,
            string stateName,
            AnimationClip clip,
            bool isRightHandLethal)
        {
            AnimatorState st = AddClipState(proneSm, stateName, clip, new Vector3(900f, isRightHandLethal ? -80f : -140f, 0f));
            if (isRightHandLethal)
            {
                AddAnyTransition(rootUpperSm, st, 0.06f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigThrowGrenade),
                    CondTrue(CoopPlayerAnimatorParams.IsProne),
                    CondLess(CoopPlayerAnimatorParams.ThrowVariant, 2));
            }
            else
            {
                AddAnyTransition(rootUpperSm, st, 0.06f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigThrowGrenade),
                    CondTrue(CoopPlayerAnimatorParams.IsProne),
                    CondLess(CoopPlayerAnimatorParams.WeaponType, (int)SoldierWeaponType.AssaultRifle),
                    CondGreater(CoopPlayerAnimatorParams.ThrowVariant, 1));
            }
            AddExitTimeTransition(st, hub, 0.90f, 0.08f);
        }

        private static AnimatorState AddVariantAction(
            AnimatorStateMachine rootSm,
            AnimatorStateMachine subSm,
            AnimatorState returnTarget,
            string stateName,
            AnimationClip clip,
            string triggerName,
            string intParamName,
            int intValue,
            Vector3 pos,
            bool requireNotProne = false,
            bool canTransitionToSelf = false)
        {
            AnimatorState st = AddClipState(subSm, stateName, clip, pos);
            if (requireNotProne)
            {
                AddAnyTransition(rootSm, st, 0.05f, canTransitionToSelf,
                    CondTrigger(triggerName),
                    CondEqual(intParamName, intValue),
                    CondFalse(CoopPlayerAnimatorParams.IsProne));
            }
            else
            {
                AddAnyTransition(rootSm, st, 0.05f, canTransitionToSelf,
                    CondTrigger(triggerName),
                    CondEqual(intParamName, intValue));
            }
            AddExitTimeTransition(st, returnTarget, 0.92f, 0.08f);
            return st;
        }

        private static void AddSocialFbState(
            AnimatorStateMachine baseSm,
            AnimatorStateMachine fullBodySm,
            string stateName,
            AnimationClip clip,
            int socialId,
            Vector3 pos,
            AnimatorState returnTarget)
        {
            AnimatorState st = AddClipState(fullBodySm, stateName, clip, pos);
            AddAnyTransition(baseSm, st, 0.08f, canTransitionToSelf: false,
                CondTrigger(CoopPlayerAnimatorParams.TrigSocialFullBody),
                CondEqual(CoopPlayerAnimatorParams.SocialId, socialId));
            AddExitTimeTransition(st, returnTarget, 0.92f, 0.10f);
            AddTransition(st, returnTarget, 0.08f, CondGreater(CoopPlayerAnimatorParams.Speed, 0.18f));
            AddTransition(st, returnTarget, 0.08f, CondTrue(CoopPlayerAnimatorParams.IsAiming));
        }

        private static void AddDeathTransition(
            AnimatorStateMachine baseSm,
            AnimatorState deathState,
            AnimatorState reviveTarget,
            bool isProne,
            bool isDowned,
            int variantIndex)
        {
            AnimatorStateTransition t = baseSm.AddAnyStateTransition(deathState);
            t.hasExitTime = false;
            t.duration = 0.08f;
            t.hasFixedDuration = true;
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.TrigDeath);
            if (isProne)
            {
                t.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsProne);
            }
            else if (isDowned)
            {
                t.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsDowned);
            }
            else
            {
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsProne);
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsDowned);
                t.AddCondition(AnimatorConditionMode.Equals, variantIndex, CoopPlayerAnimatorParams.DeathVariant);
            }

            if (reviveTarget != null)
                AddTransition(deathState, reviveTarget, 0.10f, CondFalse(CoopPlayerAnimatorParams.IsDead));
        }

        private static void AddHitReactState(
            AnimatorStateMachine addSm,
            AnimatorState idleState,
            string stateName,
            AnimationClip clip,
            Vector3 pos,
            bool isProne,
            int damageDir)
        {
            AnimatorState st = AddClipState(addSm, stateName, clip, pos);
            if (isProne)
            {
                AddAnyTransition(addSm, st, 0.04f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigHitReact),
                    CondTrue(CoopPlayerAnimatorParams.IsProne));
            }
            else
            {
                AddAnyTransition(addSm, st, 0.04f,
                    CondTrigger(CoopPlayerAnimatorParams.TrigHitReact),
                    CondFalse(CoopPlayerAnimatorParams.IsProne),
                    CondEqual(CoopPlayerAnimatorParams.DamageDir, damageDir));
            }
            AddExitTimeTransition(st, idleState, 0.90f, 0.08f);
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

        private static void AddTransition(AnimatorState from, AnimatorState to, float duration, params AnimatorCondition[] conditions)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.hasFixedDuration = true;
            for (int i = 0; i < conditions.Length; i++)
                t.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].parameter);
        }

        private static void AddAnyTransition(AnimatorStateMachine sm, AnimatorState to, float duration, params AnimatorCondition[] conditions)
        {
            AddAnyTransition(sm, to, duration, canTransitionToSelf: true, conditions);
        }

        private static void AddAnyTransition(AnimatorStateMachine sm, AnimatorState to, float duration, bool canTransitionToSelf, params AnimatorCondition[] conditions)
        {
            AnimatorStateTransition t = sm.AddAnyStateTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            t.hasFixedDuration = true;
            t.canTransitionToSelf = canTransitionToSelf;
            for (int i = 0; i < conditions.Length; i++)
                t.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].parameter);
        }

        private static void AddExitTimeTransition(AnimatorState from, AnimatorState to, float exitTime, float duration, params AnimatorCondition[] conditions)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = true;
            t.exitTime = exitTime;
            t.duration = duration;
            t.hasFixedDuration = true;
            for (int i = 0; i < conditions.Length; i++)
                t.AddCondition(conditions[i].mode, conditions[i].threshold, conditions[i].parameter);
        }

        private static void AddFloat(AnimatorController c, string name, float defaultValue = 0f) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Float, defaultFloat = defaultValue });

        private static void AddInt(AnimatorController c, string name, int def) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Int, defaultInt = def });

        private static void AddBool(AnimatorController c, string name, bool def) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Bool, defaultBool = def });

        private static void AddTrigger(AnimatorController c, string name) =>
            c.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Trigger });

        private static AnimatorCondition CondTrue(string p) => new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = p };
        private static AnimatorCondition CondFalse(string p) => new AnimatorCondition { mode = AnimatorConditionMode.IfNot, parameter = p };
        private static AnimatorCondition CondEqual(string p, int v) => new AnimatorCondition { mode = AnimatorConditionMode.Equals, threshold = v, parameter = p };
        private static AnimatorCondition CondNotEqual(string p, int v) => new AnimatorCondition { mode = AnimatorConditionMode.NotEqual, threshold = v, parameter = p };
        private static AnimatorCondition CondGreater(string p, float v) => new AnimatorCondition { mode = AnimatorConditionMode.Greater, threshold = v, parameter = p };
        private static AnimatorCondition CondLess(string p, float v) => new AnimatorCondition { mode = AnimatorConditionMode.Less, threshold = v, parameter = p };
        private static AnimatorCondition CondTrigger(string p) => new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = p };

        private static AnimationClip ExtractClipRequired(string fbxPath)
        {
            if (!File.Exists(fbxPath))
                throw new FileNotFoundException($"[RebuildCoopPlayer3PAnimator] Missing animation FBX: {fbxPath}");

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }

            throw new InvalidOperationException($"[RebuildCoopPlayer3PAnimator] No AnimationClip sub-asset found in {fbxPath}");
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
