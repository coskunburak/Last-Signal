using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S-CHAR-07 Editor Pipeline:
    /// 1) Generates looping Unity Humanoid muscle-curve tactical clips under Assets/LastSignal/Art/Animations/Tactical3P/
    ///    (works immediately on build machines without headless Blender installed).
    /// 2) Builds Mask_UpperBody_ArmsAndSpine.mask and AC_CoopPlayer_3P.controller (BaseLocomotion + UpperBodyWeapon).
    /// 3) Audits/provisions TagManager Dual-Rig layers, 4-socket weapon prefabs (CoopWeaponSocketProfile),
    ///    and PF_Survivor_3P_Starter.prefab (never writing inside Assets/ThirdParty/).
    /// </summary>
    public static class CoopTacticalRigEditorUtility
    {
        public const string TacticalAnimDir = "Assets/LastSignal/Art/Animations/Tactical3P";
        public const string UpperBodyMaskPath = TacticalAnimDir + "/Mask_UpperBody_ArmsAndSpine.mask";
        public const string ControllerPath = TacticalAnimDir + "/AC_CoopPlayer_3P.controller";
        public const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";
        public const string WeaponGripCatalogPath = "Assets/LastSignal/Config/CoopWeaponGripCatalog.asset";
        public const string SurvivorPrefabPath = "Assets/LastSignal/Prefabs/Characters/PF_Survivor_3P_Starter.prefab";
        private const string SyntyCharactersFbxPath = "Assets/ThirdParty/Synty/PolygonStarter/Models/Characters.fbx";
        private const string MaleAnimsDir = "Assets/ThirdParty/Animation/HumanSoldierAnimations/Animations/Male";

        private const string MenuGenerateClips = "Last Signal/Character Rig/Generate Humanoid Tactical Clips";
        private const string MenuBuildController = "Last Signal/Character Rig/Build AC_CoopPlayer_3P & UpperBody Mask";
        private const string MenuAuditAndProvision = "Last Signal/Character Rig/Audit & Provision 4-Socket Weapons & 3P Rig";
        private const string MenuAuditFbxPoses = "Last Signal/Character Rig/Audit Tactical FBX Poses";
        private const string MenuRunAll = "Last Signal/Character Rig/Run Full S-CHAR-07 Setup";
        private const string MenuRunAllSChar081 = "Last Signal/Character Rig/Run Full S-CHAR-08.1 Unified POLYGON Setup";
        private const string MenuRunAllSChar09 = "Last Signal/Character Rig/Run Full S-CHAR-09 All-Weapon Grip Setup & Audit";

        private static readonly string[] CanonicalTacticalClipNames =
        {
            "Anim_TP_Pistol_HighReady",
            "Anim_TP_Pistol_ADS",
            "Anim_TP_LongGun_HighReady",
            "Anim_TP_LongGun_ADS",
            "Anim_TP_Crouch_Base"
        };

        private static readonly string[] KeyAuditMuscleNames =
        {
            "Spine Front-Back",
            "Right Arm Front-Back",
            "Right Forearm Stretch",
            "Left Arm Front-Back",
            "Left Forearm Stretch",
            "Left Upper Leg Front-Back"
        };

        private readonly struct MuscleTarget
        {
            public readonly string Name;
            public readonly float BaseValue;
            public readonly float BreathAmplitude;

            public MuscleTarget(string name, float baseValue, float breathAmplitude = 0f)
            {
                Name = name;
                BaseValue = baseValue;
                BreathAmplitude = breathAmplitude;
            }
        }

        [MenuItem(MenuGenerateClips)]
        public static void GenerateHumanoidTacticalClips()
        {
            EnsureFolder(TacticalAnimDir);
            var validMuscles = new HashSet<string>(HumanTrait.MuscleName, StringComparer.Ordinal);

            CreateOrUpdateMuscleClip(
                TacticalAnimDir + "/Anim_TP_Pistol_HighReady.anim",
                validMuscles,
                0.8f,
                new MuscleTarget("Spine Front-Back", 0.12f, 0.02f),
                new MuscleTarget("Chest Front-Back", 0.14f, 0.025f),
                new MuscleTarget("Chest Left-Right", -0.10f),
                new MuscleTarget("Head Nod Down-Up", -0.12f),
                new MuscleTarget("Right Shoulder Down-Up", -0.10f),
                new MuscleTarget("Right Arm Down-Up", -0.15f),
                new MuscleTarget("Right Arm Front-Back", 0.58f),
                new MuscleTarget("Right Forearm Stretch", -0.45f),
                new MuscleTarget("Right Hand Down-Up", 0.12f),
                new MuscleTarget("Left Shoulder Down-Up", -0.08f),
                new MuscleTarget("Left Arm Down-Up", -0.18f),
                new MuscleTarget("Left Arm Front-Back", 0.62f),
                new MuscleTarget("Left Forearm Stretch", -0.48f),
                new MuscleTarget("Left Hand Down-Up", 0.14f));

            CreateOrUpdateMuscleClip(
                TacticalAnimDir + "/Anim_TP_Pistol_ADS.anim",
                validMuscles,
                0.8f,
                new MuscleTarget("Spine Front-Back", 0.16f, 0.01f),
                new MuscleTarget("Chest Front-Back", 0.18f, 0.012f),
                new MuscleTarget("Chest Left-Right", -0.06f),
                new MuscleTarget("Head Nod Down-Up", -0.14f),
                new MuscleTarget("Right Arm Down-Up", 0.04f),
                new MuscleTarget("Right Arm Front-Back", 0.78f),
                new MuscleTarget("Right Forearm Stretch", -0.18f),
                new MuscleTarget("Right Hand Down-Up", 0.08f),
                new MuscleTarget("Left Arm Down-Up", 0.02f),
                new MuscleTarget("Left Arm Front-Back", 0.80f),
                new MuscleTarget("Left Forearm Stretch", -0.22f),
                new MuscleTarget("Left Hand Down-Up", 0.10f));

            CreateOrUpdateMuscleClip(
                TacticalAnimDir + "/Anim_TP_LongGun_HighReady.anim",
                validMuscles,
                0.8f,
                new MuscleTarget("Spine Front-Back", 0.14f, 0.02f),
                new MuscleTarget("Chest Front-Back", 0.16f, 0.02f),
                new MuscleTarget("Chest Left-Right", -0.22f),
                new MuscleTarget("Chest Twist Left-Right", -0.20f),
                new MuscleTarget("Head Nod Down-Up", -0.15f),
                new MuscleTarget("Head Turn Left-Right", 0.25f),
                new MuscleTarget("Right Shoulder Front-Back", 0.15f),
                new MuscleTarget("Right Arm Down-Up", -0.12f),
                new MuscleTarget("Right Arm Front-Back", 0.45f),
                new MuscleTarget("Right Forearm Stretch", -0.72f),
                new MuscleTarget("Left Shoulder Front-Back", 0.25f),
                new MuscleTarget("Left Arm Down-Up", -0.14f),
                new MuscleTarget("Left Arm Front-Back", 0.68f),
                new MuscleTarget("Left Forearm Stretch", -0.52f));

            CreateOrUpdateMuscleClip(
                TacticalAnimDir + "/Anim_TP_LongGun_ADS.anim",
                validMuscles,
                0.8f,
                new MuscleTarget("Spine Front-Back", 0.18f, 0.01f),
                new MuscleTarget("Chest Front-Back", 0.20f, 0.01f),
                new MuscleTarget("Chest Left-Right", -0.18f),
                new MuscleTarget("Chest Twist Left-Right", -0.18f),
                new MuscleTarget("Head Nod Down-Up", -0.18f),
                new MuscleTarget("Head Turn Left-Right", 0.22f),
                new MuscleTarget("Right Shoulder Front-Back", 0.18f),
                new MuscleTarget("Right Arm Down-Up", 0.05f),
                new MuscleTarget("Right Arm Front-Back", 0.56f),
                new MuscleTarget("Right Forearm Stretch", -0.76f),
                new MuscleTarget("Left Shoulder Front-Back", 0.28f),
                new MuscleTarget("Left Arm Down-Up", 0.02f),
                new MuscleTarget("Left Arm Front-Back", 0.78f),
                new MuscleTarget("Left Forearm Stretch", -0.44f));

            CreateOrUpdateMuscleClip(
                TacticalAnimDir + "/Anim_TP_Crouch_Base.anim",
                validMuscles,
                0.8f,
                new MuscleTarget("Spine Front-Back", 0.28f, 0.015f),
                new MuscleTarget("Chest Front-Back", 0.22f, 0.015f),
                new MuscleTarget("Left Upper Leg Front-Back", 0.72f),
                new MuscleTarget("Left Lower Leg Stretch", -0.82f),
                new MuscleTarget("Left Foot Up-Down", 0.32f),
                new MuscleTarget("Right Upper Leg Front-Back", 0.56f),
                new MuscleTarget("Right Lower Leg Stretch", -0.74f),
                new MuscleTarget("Right Foot Up-Down", 0.26f));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[S-CHAR-07] Generated 5 looping Humanoid muscle-curve tactical clips in {TacticalAnimDir}.");
        }

        [MenuItem(MenuBuildController)]
        public static void BuildAnimatorControllerAndMask()
        {
            EnsureFolder(TacticalAnimDir);

            int configuredFbxCount = ConfigureAllTacticalFbxImporters();
            bool allFbxReady = AreAllTacticalFbxClipsAvailable();
            if (!allFbxReady)
            {
                Debug.LogWarning($"[S-CHAR-07] Only {configuredFbxCount}/{CanonicalTacticalClipNames.Length} Blender FBX clips resolved; generating Humanoid .anim fallback for missing clips.");
                GenerateHumanoidTacticalClips();
            }

            AuditTacticalClipsDistinctPoses();

            AvatarMask upperMask = BuildOrUpdateUpperBodyMask();
            BuildOrUpdateController(upperMask);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[S-CHAR-07] Built {UpperBodyMaskPath} and {ControllerPath} (FBX ready: {allFbxReady}).");
        }

        [MenuItem(MenuAuditFbxPoses)]
        public static bool AuditTacticalClipsDistinctPoses()
        {
            ConfigureAllTacticalFbxImporters();

            int count = CanonicalTacticalClipNames.Length;
            var clips = new AnimationClip[count];
            var sources = new bool[count];
            var poseMaps = new Dictionary<string, float>[count];

            bool allValid = true;
            int fbxCount = 0;

            for (int i = 0; i < count; i++)
            {
                string clipName = CanonicalTacticalClipNames[i];
                AnimationClip clip = LoadGeneratedOrFbxClip(clipName, out bool fromFbx);
                clips[i] = clip;
                sources[i] = fromFbx;
                if (fromFbx)
                    fbxCount++;

                var map = new Dictionary<string, float>(StringComparer.Ordinal);
                poseMaps[i] = map;

                if (clip == null)
                {
                    Debug.LogError($"[S-CHAR-07][PoseAudit] Missing clip '{clipName}' (.fbx and .anim fallback both absent).");
                    allValid = false;
                    continue;
                }

                EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
                int nonZeroCurves = 0;
                float poseEnergy = 0f;
                float midTime = clip.length > 0.001f ? clip.length * 0.5f : 0f;

                for (int b = 0; b < bindings.Length; b++)
                {
                    AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, bindings[b]);
                    if (curve == null)
                        continue;

                    float v0 = curve.Evaluate(0f);
                    float vMid = curve.Evaluate(midTime);
                    if (Mathf.Abs(v0) > 0.001f || Mathf.Abs(vMid) > 0.001f)
                        nonZeroCurves++;
                    poseEnergy += Mathf.Abs(v0);

                    string key = bindings[b].path + "|" + bindings[b].propertyName;
                    map[key] = v0;
                }

                string sourceTag = fromFbx ? "FBX" : "ANIM_FALLBACK";
                string keySummary = FormatKeyMusclesSummary(map);
                Debug.Log(string.Format(
                    CultureInfo.InvariantCulture,
                    "[S-CHAR-07][PoseAudit] {0} [{1}]: curves={2}, nonZero={3}, energy={4:F3}, keyMuscles=({5})",
                    clipName,
                    sourceTag,
                    bindings.Length,
                    nonZeroCurves,
                    poseEnergy,
                    keySummary));

                if (bindings.Length == 0 || poseEnergy < 0.01f)
                {
                    Debug.LogError($"[S-CHAR-07][PoseAudit] Clip '{clipName}' [{sourceTag}] appears empty or flat T-pose (curves={bindings.Length}, energy={poseEnergy:F4}).");
                    allValid = false;
                }
            }

            float minPairwiseDiff = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (clips[i] == null)
                    continue;

                for (int j = i + 1; j < count; j++)
                {
                    if (clips[j] == null)
                        continue;

                    float maxDiff = ComputeMaxAbsCurveDiff(poseMaps[i], poseMaps[j]);
                    if (maxDiff < minPairwiseDiff)
                        minPairwiseDiff = maxDiff;

                    if (maxDiff < 0.01f)
                    {
                        Debug.LogError(string.Format(
                            CultureInfo.InvariantCulture,
                            "[S-CHAR-07][PoseAudit] Duplicate/identical pose detected between '{0}' and '{1}' (maxAbsDiff={2:F4}).",
                            CanonicalTacticalClipNames[i],
                            CanonicalTacticalClipNames[j],
                            maxDiff));
                        allValid = false;
                    }
                }
            }

            if (minPairwiseDiff == float.MaxValue)
                minPairwiseDiff = 0f;

            string status = allValid ? "PASS" : "FAIL";
            Debug.Log(string.Format(
                CultureInfo.InvariantCulture,
                "[S-CHAR-07][PoseAudit] {0}: checked={1}, fbxCount={2}, minPairwiseMaxDiff={3:F4}",
                status,
                count,
                fbxCount,
                minPairwiseDiff));

            return allValid;
        }

        public static int ConfigureAllTacticalFbxImporters()
        {
            bool needsInitialRefresh = false;
            for (int i = 0; i < CanonicalTacticalClipNames.Length; i++)
            {
                string fbxPath = TacticalAnimDir + "/" + CanonicalTacticalClipNames[i] + ".fbx";
                if (File.Exists(fbxPath) && AssetImporter.GetAtPath(fbxPath) == null)
                {
                    needsInitialRefresh = true;
                    break;
                }
            }
            if (needsInitialRefresh)
                AssetDatabase.Refresh();

            Avatar syntyAvatar = LoadReadOnlySyntyAvatar();
            int configuredCount = 0;

            for (int i = 0; i < CanonicalTacticalClipNames.Length; i++)
            {
                string clipName = CanonicalTacticalClipNames[i];
                string fbxPath = TacticalAnimDir + "/" + clipName + ".fbx";
                if (!File.Exists(fbxPath))
                    continue;

                if (ConfigureSingleTacticalFbxImporter(fbxPath, clipName, syntyAvatar))
                    configuredCount++;
            }

            return configuredCount;
        }

        private static bool AreAllTacticalFbxClipsAvailable()
        {
            for (int i = 0; i < CanonicalTacticalClipNames.Length; i++)
            {
                string fbxPath = TacticalAnimDir + "/" + CanonicalTacticalClipNames[i] + ".fbx";
                if (TryLoadFbxClip(fbxPath, null) == null)
                    return false;
            }
            return true;
        }

        private static Avatar LoadReadOnlySyntyAvatar()
        {
            if (!File.Exists(SyntyCharactersFbxPath))
                return null;

            Avatar direct = AssetDatabase.LoadAssetAtPath<Avatar>(SyntyCharactersFbxPath);
            if (direct != null)
                return direct;

            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(SyntyCharactersFbxPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Avatar av)
                    return av;
            }
            return null;
        }

        private static bool ConfigureSingleTacticalFbxImporter(string fbxPath, string expectedClipName, Avatar syntyAvatar)
        {
            if (!(AssetImporter.GetAtPath(fbxPath) is ModelImporter importer))
                return false;

            bool needsRigReimport = false;
            if (importer.animationType != ModelImporterAnimationType.Human)
            {
                importer.animationType = ModelImporterAnimationType.Human;
                needsRigReimport = true;
            }

            ModelImporterAvatarSetup desiredSetup = syntyAvatar != null
                ? ModelImporterAvatarSetup.CopyFromOther
                : ModelImporterAvatarSetup.CreateFromThisModel;
            if (importer.avatarSetup != desiredSetup)
            {
                importer.avatarSetup = desiredSetup;
                needsRigReimport = true;
            }

            if (syntyAvatar != null && importer.sourceAvatar != syntyAvatar)
            {
                importer.sourceAvatar = syntyAvatar;
                needsRigReimport = true;
            }

            if (!importer.importAnimation)
            {
                importer.importAnimation = true;
                needsRigReimport = true;
            }

            if (importer.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                needsRigReimport = true;
            }

            if (needsRigReimport)
            {
                importer.SaveAndReimport();
                importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
                if (importer == null)
                    return false;
            }

            bool hasExistingClipOverrides = importer.clipAnimations != null && importer.clipAnimations.Length > 0;
            ModelImporterClipAnimation[] clips = hasExistingClipOverrides
                ? importer.clipAnimations
                : importer.defaultClipAnimations;

            bool needsClipReimport = !hasExistingClipOverrides;
            if (clips != null && clips.Length > 0)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    ModelImporterClipAnimation c = clips[i];
                    bool renameSingleClip = clips.Length == 1 && !string.Equals(c.name, expectedClipName, StringComparison.Ordinal);
                    if (!c.loopTime
                        || !c.loopPose
                        || !c.lockRootRotation
                        || !c.keepOriginalOrientation
                        || !c.lockRootHeightY
                        || !c.keepOriginalPositionY
                        || !c.lockRootPositionXZ
                        || !c.keepOriginalPositionXZ
                        || renameSingleClip)
                    {
                        if (renameSingleClip)
                            c.name = expectedClipName;
                        c.loopTime = true;
                        c.loopPose = true;
                        c.lockRootRotation = true;
                        c.keepOriginalOrientation = true;
                        c.lockRootHeightY = true;
                        c.keepOriginalPositionY = true;
                        c.lockRootPositionXZ = true;
                        c.keepOriginalPositionXZ = true;
                        clips[i] = c;
                        needsClipReimport = true;
                    }
                }

                if (needsClipReimport)
                {
                    importer.clipAnimations = clips;
                    importer.SaveAndReimport();
                }
            }

            return TryLoadFbxClip(fbxPath, null) != null;
        }

        private static string FormatKeyMusclesSummary(Dictionary<string, float> poseMap)
        {
            string summary = string.Empty;
            for (int i = 0; i < KeyAuditMuscleNames.Length; i++)
            {
                string muscle = KeyAuditMuscleNames[i];
                string key = "|" + muscle;
                if (poseMap.TryGetValue(key, out float val))
                {
                    if (summary.Length > 0)
                        summary += ", ";
                    summary += string.Format(CultureInfo.InvariantCulture, "{0}={1:F2}", muscle, val);
                }
            }
            return summary.Length > 0 ? summary : "non-muscle-rig-curves";
        }

        private static float ComputeMaxAbsCurveDiff(Dictionary<string, float> a, Dictionary<string, float> b)
        {
            float maxDiff = 0f;
            foreach (KeyValuePair<string, float> kv in a)
            {
                float bVal = b.TryGetValue(kv.Key, out float found) ? found : 0f;
                float diff = Mathf.Abs(kv.Value - bVal);
                if (diff > maxDiff)
                    maxDiff = diff;
            }
            foreach (KeyValuePair<string, float> kv in b)
            {
                if (!a.ContainsKey(kv.Key))
                {
                    float diff = Mathf.Abs(kv.Value);
                    if (diff > maxDiff)
                        maxDiff = diff;
                }
            }
            return maxDiff;
        }

        [MenuItem(MenuAuditAndProvision)]
        public static void AuditAndProvisionWeaponsAndRig()
        {
            int fpLayer = CoopDualRigLayers.FpViewModelLayer;
            int tpLayer = CoopDualRigLayers.TpLocalBodyLayer;
            if (fpLayer < 8 || tpLayer < 8)
            {
                CoopDualRigLayerSetupUtility.VerifyAndProvisionLayersAndCameraStack();
                CoopDualRigLayers.RefreshCache();
            }

            int provisionedWeapons = 0;
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            CoopWeaponGripCatalog gripCatalog = EnsureWeaponGripCatalogAsset(catalog);
            if (catalog != null && catalog.WeaponViewModels != null)
            {
                for (int i = 0; i < catalog.WeaponViewModels.Length; i++)
                {
                    PolygonWeaponViewEntry entry = catalog.WeaponViewModels[i];
                    if (entry.Prefab == null)
                        continue;

                    string assetPath = AssetDatabase.GetAssetPath(entry.Prefab);
                    if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith("Assets/LastSignal/", StringComparison.Ordinal))
                        continue;

                    GameObject root = PrefabUtility.LoadPrefabContents(assetPath);
                    try
                    {
                        CoopWeaponSocketProfile.EnsureOnWeapon(
                            root,
                            entry.WeaponId,
                            recalibrateGripL: true,
                            gripCatalog: gripCatalog,
                            isThirdPerson: false);
                        PrefabUtility.SaveAsPrefabAsset(root, assetPath);
                        provisionedWeapons++;
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }

            if (File.Exists(SurvivorPrefabPath))
            {
                RuntimeAnimatorController ac = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
                GameObject survivorRoot = PrefabUtility.LoadPrefabContents(SurvivorPrefabPath);
                try
                {
                    if (!survivorRoot.TryGetComponent<Animator>(out var anim))
                        anim = survivorRoot.GetComponentInChildren<Animator>(true);
                    if (anim != null && ac != null)
                    {
                        anim.runtimeAnimatorController = ac;
                        anim.applyRootMotion = false;
                        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    }

                    if (!survivorRoot.TryGetComponent<CoopTacticalAnimationRigDriver>(out var rigDriver))
                        rigDriver = survivorRoot.AddComponent<CoopTacticalAnimationRigDriver>();
                    DestroyChildIfPresent(survivorRoot.transform, "TacticalRig_SCHAR07/RightHandFallbackTarget");
                    DestroyChildIfPresent(survivorRoot.transform, "TacticalRig_SCHAR07/LeftHandFallbackTarget");
                    rigDriver.InitializeRig(anim);

                    PrefabUtility.SaveAsPrefabAsset(survivorRoot, SurvivorPrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(survivorRoot);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[S-CHAR-07] Audited layers (FP={CoopDualRigLayers.FpViewModelLayer}, TP={CoopDualRigLayers.TpLocalBodyLayer}), provisioned 4-socket profiles on {provisionedWeapons} weapon prefabs, and wired {SurvivorPrefabPath}.");
        }

        private static void DestroyChildIfPresent(Transform root, string relativePath)
        {
            Transform found = root.Find(relativePath);
            if (found != null)
                Object.DestroyImmediate(found.gameObject);
        }

        [MenuItem(MenuRunAll)]
        public static void RunAllSChar07SetupBatch()
        {
            BuildAnimatorControllerAndMask();
            AuditAndProvisionWeaponsAndRig();
        }

        [MenuItem(MenuRunAllSChar081)]
        public static void RunAllSChar081UnifiedPolygonSetup()
        {
            CoopFirstPersonRigEditorUtility.BuildFirstPersonArmsPrefabAndAudit();
            BuildAnimatorControllerAndMask();
            AuditAndProvisionWeaponsAndRig();

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            GameObject fpArms = catalog != null ? catalog.GetFirstPersonArmsPrefab() : null;
            if (fpArms == null || CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(fpArms))
                throw new InvalidOperationException("[S-CHAR-08.1] Catalog FirstPersonArmsPrefab audit failed: missing or legacy flesh arms bound.");

            Debug.Log($"[S-CHAR-08.1] Unified POLYGON 1P+3P Setup PASSED cleanly (1P='{fpArms.name}', 3P='{SurvivorPrefabPath}').");
        }

        [MenuItem(MenuRunAllSChar09)]
        public static void RunFullSChar09AllWeaponGripSetupAndAudit()
        {
            CoopFirstPersonRigEditorUtility.BuildFirstPersonArmsPrefabAndAudit();
            BuildAnimatorControllerAndMask();

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            CoopWeaponGripCatalog gripCatalog = EnsureWeaponGripCatalogAsset(catalog);
            AuditAndProvisionWeaponsAndRig();

            int auditedCount = 0;
            int failures = 0;

            if (catalog != null && catalog.WeaponViewModels != null)
            {
                for (int i = 0; i < catalog.WeaponViewModels.Length; i++)
                {
                    PolygonWeaponViewEntry entry = catalog.WeaponViewModels[i];
                    if (entry.Prefab == null)
                        continue;

                    string assetPath = AssetDatabase.GetAssetPath(entry.Prefab);
                    if (string.IsNullOrEmpty(assetPath) || !assetPath.StartsWith("Assets/LastSignal/", StringComparison.Ordinal))
                        continue;

                    WeaponGripProfileData cal = gripCatalog.ResolveProfile(entry.WeaponId);
                    GameObject root = PrefabUtility.LoadPrefabContents(assetPath);
                    try
                    {
                        CoopWeaponSocketProfile profile = CoopWeaponSocketProfile.EnsureOnWeapon(
                            root,
                            entry.WeaponId,
                            recalibrateGripL: true,
                            gripCatalog: gripCatalog,
                            isThirdPerson: false);

                        if (root.TryGetComponent<CoopWeaponViewModelRig>(out var vmRig))
                        {
                            vmRig.HipPositionOffset = new Vector3(
                                cal.FirstPersonHipAnchor.X,
                                cal.FirstPersonHipAnchor.Y,
                                cal.FirstPersonHipAnchor.Z);
                            EditorUtility.SetDirty(vmRig);
                        }

                        PrefabUtility.SaveAsPrefabAsset(root, assetPath);

                        bool isMelee = !cal.UsesLeftHandSupport;
                        float muzzleY = profile.Muzzle != null ? profile.Muzzle.localPosition.y : 0f;
                        float gripRY = profile.Grip_R != null ? profile.Grip_R.localPosition.y : 0f;
                        float gripLY = profile.Grip_L != null ? profile.Grip_L.localPosition.y : 0f;
                        float clearR = muzzleY - gripRY;
                        float clearL = muzzleY - gripLY;
                        bool clearanceOk = isMelee
                            || (WeaponGripCalibrationDomain.IsHandBelowSlideClearance(gripRY, muzzleY, cal.MinSlideClearanceMeters)
                                && WeaponGripCalibrationDomain.IsHandBelowSlideClearance(
                                    gripLY,
                                    muzzleY,
                                    cal.GripClass == WeaponGripClass.Pistol
                                        ? cal.MinSlideClearanceMeters
                                        : WeaponGripCalibrationDomain.DefaultLongGunLeftHandClearanceMeters));

                        bool socketsOk = profile.HasAllCanonicalSockets && clearanceOk;
                        if (!socketsOk)
                            failures++;

                        Debug.Log(string.Format(
                            CultureInfo.InvariantCulture,
                            "[S-CHAR-09][Audit] {0} ({1}): Grip_R={2}, Grip_L={3}, Muzzle={4}, Flashlight={5}, clearR={6:F3}m, clearL={7:F3}m -> {8}",
                            entry.WeaponId,
                            cal.GripClass,
                            profile.Grip_R != null ? profile.Grip_R.localPosition.ToString("F3") : "NULL",
                            profile.Grip_L != null ? profile.Grip_L.localPosition.ToString("F3") : "NULL",
                            profile.Muzzle != null ? profile.Muzzle.localPosition.ToString("F3") : "NULL",
                            profile.FlashlightSocket != null ? profile.FlashlightSocket.localPosition.ToString("F3") : "NULL",
                            clearR,
                            clearL,
                            socketsOk ? "PASS" : "FAIL"));
                        auditedCount++;
                    }
                    finally
                    {
                        PrefabUtility.UnloadPrefabContents(root);
                    }
                }
            }

            UpdateMotionProfileHipOffset("Assets/LastSignal/Config/Weapons/VMP_M9_Tact9mm.asset", WeaponGripCalibrationDomain.M9Profile.FirstPersonHipAnchor);
            UpdateMotionProfileHipOffset("Assets/LastSignal/Config/Weapons/VMP_M870_Pump.asset", WeaponGripCalibrationDomain.M870Profile.FirstPersonHipAnchor);
            UpdateMotionProfileHipOffset("Assets/LastSignal/Config/Weapons/VMP_Rifle_Template.asset", WeaponGripCalibrationDomain.ArcDisruptorProfile.FirstPersonHipAnchor);

            if (File.Exists(CoopFirstPersonRigEditorUtility.ViewModelPrefabPath))
            {
                GameObject fpRoot = PrefabUtility.LoadPrefabContents(CoopFirstPersonRigEditorUtility.ViewModelPrefabPath);
                try
                {
                    if (fpRoot.TryGetComponent<CoopFirstPersonAnimationRigDriver>(out var fpDriver))
                    {
                        fpDriver.SetGripCatalog(gripCatalog);
                        EditorUtility.SetDirty(fpDriver);
                    }
                    PrefabUtility.SaveAsPrefabAsset(fpRoot, CoopFirstPersonRigEditorUtility.ViewModelPrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(fpRoot);
                }
            }

            if (File.Exists(SurvivorPrefabPath))
            {
                GameObject tpRoot = PrefabUtility.LoadPrefabContents(SurvivorPrefabPath);
                try
                {
                    if (tpRoot.TryGetComponent<CoopTacticalAnimationRigDriver>(out var tpDriver))
                    {
                        tpDriver.SetGripCatalog(gripCatalog);
                        EditorUtility.SetDirty(tpDriver);
                    }
                    PrefabUtility.SaveAsPrefabAsset(tpRoot, SurvivorPrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(tpRoot);
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (failures > 0)
                throw new InvalidOperationException($"[S-CHAR-09] All-Weapon Grip Audit FAILED with {failures} weapon(s) failing clearance/socket checks.");

            Debug.Log($"[S-CHAR-09] All-Weapon Grip Setup & Audit PASSED cleanly ({auditedCount} catalog weapons verified, 0 failures).");
        }

        private static CoopWeaponGripCatalog EnsureWeaponGripCatalogAsset(CoopPolygonThemeCatalog themeCatalog)
        {
            EnsureFolder("Assets/LastSignal/Config");
            CoopWeaponGripCatalog gripCatalog = AssetDatabase.LoadAssetAtPath<CoopWeaponGripCatalog>(WeaponGripCatalogPath);
            if (gripCatalog == null)
            {
                gripCatalog = ScriptableObject.CreateInstance<CoopWeaponGripCatalog>();
                gripCatalog.PopulateCanonicalDefaults();
                AssetDatabase.CreateAsset(gripCatalog, WeaponGripCatalogPath);
            }
            else if (gripCatalog.Entries == null || gripCatalog.Entries.Length < 4)
            {
                gripCatalog.PopulateCanonicalDefaults();
            }

            EditorUtility.SetDirty(gripCatalog);

            if (themeCatalog != null && themeCatalog.WeaponGripCatalog != gripCatalog)
            {
                SerializedObject so = new SerializedObject(themeCatalog);
                SerializedProperty prop = so.FindProperty("WeaponGripCatalog");
                if (prop != null)
                {
                    prop.objectReferenceValue = gripCatalog;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(themeCatalog);
                }
            }

            return gripCatalog;
        }

        private static void UpdateMotionProfileHipOffset(string assetPath, Float3 hipAnchor)
        {
            ViewModelMotionProfile profile = AssetDatabase.LoadAssetAtPath<ViewModelMotionProfile>(assetPath);
            if (profile == null)
                return;

            profile.HipPositionOffset = new Vector3(hipAnchor.X, hipAnchor.Y, hipAnchor.Z);
            EditorUtility.SetDirty(profile);
        }

        private static AvatarMask BuildOrUpdateUpperBodyMask()
        {
            if (File.Exists(UpperBodyMaskPath))
                AssetDatabase.DeleteAsset(UpperBodyMaskPath);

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

            AssetDatabase.CreateAsset(mask, UpperBodyMaskPath);
            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static AnimatorController BuildOrUpdateController(AvatarMask upperMask)
        {
            if (File.Exists(ControllerPath))
                AssetDatabase.DeleteAsset(ControllerPath);

            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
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

            AnimatorControllerParameter[] initParams = controller.parameters;
            for (int i = 0; i < initParams.Length; i++)
            {
                if (initParams[i].name == "IsGrounded")
                {
                    initParams[i].defaultBool = true;
                    break;
                }
            }
            controller.parameters = initParams;

            AnimationClip pistolHigh = LoadGeneratedOrFbxClip("Anim_TP_Pistol_HighReady");
            AnimationClip pistolAds = LoadGeneratedOrFbxClip("Anim_TP_Pistol_ADS");
            AnimationClip longGunHigh = LoadGeneratedOrFbxClip("Anim_TP_LongGun_HighReady");
            AnimationClip longGunAds = LoadGeneratedOrFbxClip("Anim_TP_LongGun_ADS");
            AnimationClip crouchBase = LoadGeneratedOrFbxClip("Anim_TP_Crouch_Base");

            AnimationClip idle = TryLoadFbxClip(MaleAnimsDir + "/Idles/HumanM@MilitaryIdle01.fbx", pistolHigh);
            AnimationClip walkF = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Forward.fbx", idle);
            AnimationClip walkFR = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_ForwardRight.fbx", walkF);
            AnimationClip walkR = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Right.fbx", walkF);
            AnimationClip walkBR = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_BackwardRight.fbx", walkF);
            AnimationClip walkB = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Backward.fbx", walkF);
            AnimationClip walkBL = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_BackwardLeft.fbx", walkF);
            AnimationClip walkL = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_Left.fbx", walkF);
            AnimationClip walkFL = TryLoadFbxClip(MaleAnimsDir + "/Movement/Walk/HumanM@Walk01_ForwardLeft.fbx", walkF);
            AnimationClip sprintF = TryLoadFbxClip(MaleAnimsDir + "/Movement/Sprint/HumanM@Sprint01_Forward.fbx", walkF);
            AnimationClip crouchIdle = TryLoadFbxClip(MaleAnimsDir + "/Movement/Crouch/HumanM@Crouch01_Idle.fbx", crouchBase);
            AnimationClip proneIdle = TryLoadFbxClip(MaleAnimsDir + "/Movement/Prone/HumanM@Prone01_Idle01.fbx", crouchBase);

            // Layer 0: BaseLocomotion
            AnimatorControllerLayer[] layers = controller.layers;
            layers[0].name = "BaseLocomotion";
            controller.layers = layers;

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

            AnimatorState crouchState = baseSm.AddState("Crouch", new Vector3(240f, 120f, 0f));
            crouchState.motion = crouchIdle;
            crouchState.writeDefaultValues = true;

            AnimatorState downedState = baseSm.AddState("Downed", new Vector3(500f, 120f, 0f));
            downedState.motion = proneIdle;
            downedState.writeDefaultValues = true;

            AddTransition(locoState, sprintState, 0.12f,
                CondTrue("IsSprinting"), CondFalse("IsCrouching"), CondFalse("IsDowned"));
            AddTransition(sprintState, locoState, 0.12f, CondFalse("IsSprinting"));
            AddTransition(locoState, crouchState, 0.12f, CondTrue("IsCrouching"), CondFalse("IsDowned"));
            AddTransition(crouchState, locoState, 0.12f, CondFalse("IsCrouching"));
            AddTransition(sprintState, crouchState, 0.12f, CondTrue("IsCrouching"));

            AnimatorStateTransition anyToDowned = baseSm.AddAnyStateTransition(downedState);
            anyToDowned.hasExitTime = false;
            anyToDowned.duration = 0.15f;
            anyToDowned.canTransitionToSelf = false;
            anyToDowned.AddCondition(AnimatorConditionMode.If, 0f, "IsDowned");
            AddTransition(downedState, locoState, 0.18f, CondFalse("IsDowned"));

            // Layer 1: UpperBodyWeapon
            controller.AddLayer("UpperBodyWeapon");
            layers = controller.layers;
            layers[1].avatarMask = upperMask;
            layers[1].defaultWeight = 1f;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            controller.layers = layers;

            AnimatorStateMachine upperSm = controller.layers[1].stateMachine;
            AnimatorState pistolHighState = AddClipState(upperSm, "Pistol_HighReady", pistolHigh, new Vector3(240f, 0f, 0f));
            AnimatorState pistolAdsState = AddClipState(upperSm, "Pistol_ADS", pistolAds, new Vector3(520f, 0f, 0f));
            AnimatorState longHighState = AddClipState(upperSm, "LongGun_HighReady", longGunHigh, new Vector3(240f, 130f, 0f));
            AnimatorState longAdsState = AddClipState(upperSm, "LongGun_ADS", longGunAds, new Vector3(520f, 130f, 0f));
            upperSm.defaultState = pistolHighState;

            AddTransition(pistolHighState, pistolAdsState, 0.08f, CondTrue("IsAds"));
            AddTransition(pistolAdsState, pistolHighState, 0.10f, CondFalse("IsAds"));
            AddTransition(longHighState, longAdsState, 0.08f, CondTrue("IsAds"));
            AddTransition(longAdsState, longHighState, 0.10f, CondFalse("IsAds"));

            AddTransition(pistolHighState, longHighState, 0.12f, CondNotEqual("WeaponArchetype", 0));
            AddTransition(pistolAdsState, longAdsState, 0.12f, CondNotEqual("WeaponArchetype", 0));
            AddTransition(longHighState, pistolHighState, 0.12f, CondEqual("WeaponArchetype", 0));
            AddTransition(longAdsState, pistolAdsState, 0.12f, CondEqual("WeaponArchetype", 0));

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void CreateOrUpdateMuscleClip(
            string assetPath,
            HashSet<string> validMuscles,
            float durationSeconds,
            params MuscleTarget[] targets)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (clip == null)
            {
                clip = new AnimationClip { frameRate = 30f };
                AssetDatabase.CreateAsset(clip, assetPath);
            }
            else
            {
                clip.ClearCurves();
                clip.frameRate = 30f;
            }

            for (int i = 0; i < targets.Length; i++)
            {
                MuscleTarget t = targets[i];
                if (!validMuscles.Contains(t.Name))
                {
                    Debug.LogWarning($"[S-CHAR-07] Skipping unknown Humanoid muscle name '{t.Name}'.");
                    continue;
                }

                float mid = Mathf.Clamp(t.BaseValue + t.BreathAmplitude, -1f, 1f);
                float end = Mathf.Clamp(t.BaseValue, -1f, 1f);
                var curve = new AnimationCurve(
                    new Keyframe(0f, end),
                    new Keyframe(durationSeconds * 0.5f, mid),
                    new Keyframe(durationSeconds, end));

                EditorCurveBinding binding = EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), t.Name);
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            settings.loopBlend = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
        }

        private static AnimationClip LoadGeneratedOrFbxClip(string clipBaseName)
        {
            return LoadGeneratedOrFbxClip(clipBaseName, out _);
        }

        private static AnimationClip LoadGeneratedOrFbxClip(string clipBaseName, out bool fromFbx)
        {
            AnimationClip fbxClip = TryLoadFbxClip(TacticalAnimDir + "/" + clipBaseName + ".fbx", null);
            if (fbxClip != null)
            {
                fromFbx = true;
                return fbxClip;
            }

            fromFbx = false;
            return AssetDatabase.LoadAssetAtPath<AnimationClip>(TacticalAnimDir + "/" + clipBaseName + ".anim");
        }

        private static AnimationClip TryLoadFbxClip(string fbxPath, AnimationClip fallback)
        {
            if (!File.Exists(fbxPath))
                return fallback;

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
            for (int i = 0; i < assets.Length; i++)
            {
                if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }

            return fallback;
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

        private static AnimatorCondition CondTrue(string p) => new AnimatorCondition { mode = AnimatorConditionMode.If, parameter = p };
        private static AnimatorCondition CondFalse(string p) => new AnimatorCondition { mode = AnimatorConditionMode.IfNot, parameter = p };
        private static AnimatorCondition CondEqual(string p, int v) => new AnimatorCondition { mode = AnimatorConditionMode.Equals, threshold = v, parameter = p };
        private static AnimatorCondition CondNotEqual(string p, int v) => new AnimatorCondition { mode = AnimatorConditionMode.NotEqual, threshold = v, parameter = p };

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
