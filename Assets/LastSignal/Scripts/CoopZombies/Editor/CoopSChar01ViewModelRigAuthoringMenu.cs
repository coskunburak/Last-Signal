using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S-CHAR-01 Editor authoring pipeline:
    /// 1) Creates M_WradArms_URPLit.mat (URP/Lit + arm_albedo_pale.png)
    /// 2) Builds PF_1P_WradArms_Rig.prefab from Assets/ThirdParty/WradArms/arms.fbx with RigBuilder + TwoBoneIKConstraints + 30 finger bones
    /// 3) Attaches & calibrates WeaponSocketAuthoring + Elbow Hints + Hip Framing across all 8 weapon ViewModel prefabs
    /// 4) Registers PF_1P_WradArms_Rig into CoopPolygonThemeCatalog.asset (D-001 indirection)
    /// </summary>
    public static class CoopSChar01ViewModelRigAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/S-CHAR-01: Build 1P WradArms Rig, Weapon Sockets & Catalog";
        private const string WradArmsFbxPath = "Assets/ThirdParty/WradArms/arms.fbx";
        private const string WradArmsAlbedoPath = "Assets/ThirdParty/WradArms/arm_albedo_pale.png";
        private const string MaterialsDir = "Assets/LastSignal/Materials";
        private const string ArmsMaterialPath = "Assets/LastSignal/Materials/M_WradArms_URPLit.mat";
        private const string ViewModelPrefabsDir = "Assets/LastSignal/Prefabs/ViewModel";
        private const string ArmsPrefabPath = "Assets/LastSignal/Prefabs/ViewModel/PF_1P_WradArms_Rig.prefab";
        private const string WeaponViewModelsDir = "Assets/LastSignal/Prefabs/CoopZombies/ViewModels";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        // Verified WradArms local wrist-to-palm offset in scaled world meters (wrist.r has +X=palmIn, +Y=fingers; wrist.l has -X=palmIn, +Y=fingers)
        private static readonly Vector3 RightWristToPalmLocal = new Vector3(0.015f, 0.056f, 0.000f);
        private static readonly Vector3 LeftWristToPalmLocal = new Vector3(-0.015f, 0.056f, 0.000f);

        private static readonly (string WeaponId, string PrefabFile)[] WeaponPrefabs =
        {
            ("wpn_m9_9mm", "VM_wpn_m9_9mm.prefab"),
            ("wpn_357_revolver", "VM_wpn_357_revolver.prefab"),
            ("wpn_compact_45", "VM_wpn_compact_45.prefab"),
            ("wpn_m870_pump", "VM_wpn_m870_pump.prefab"),
            ("wpn_ar556_carbine", "VM_wpn_ar556_carbine.prefab"),
            ("wpn_mk14_scout", "VM_wpn_mk14_scout.prefab"),
            ("wpn_arc_disruptor", "VM_wpn_arc_disruptor.prefab"),
            ("wpn_crowbar_melee", "VM_Crowbar_Proxy.prefab"),
        };

        [MenuItem(MenuPath)]
        public static void BuildAllSChar01Assets()
        {
            EnsureFolder(MaterialsDir);
            EnsureFolder(ViewModelPrefabsDir);

            Material armsMat = BuildOrUpdateWradArmsMaterial();
            GameObject armsPrefab = BuildOrUpdateWradArmsRigPrefab(armsMat);
            int updatedWeapons = AttachSocketsToAllWeaponPrefabs();
            RegisterCatalogEntry(armsPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log($"[S-CHAR-01] Built {ArmsMaterialPath}, {ArmsPrefabPath}, calibrated {updatedWeapons} weapon prefabs, and updated {ThemeCatalogPath}.");
        }

        private static Material BuildOrUpdateWradArmsMaterial()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                throw new InvalidOperationException("[S-CHAR-01] Could not find 'Universal Render Pipeline/Lit' shader.");

            Texture2D albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(WradArmsAlbedoPath);
            if (albedo == null)
                throw new InvalidOperationException($"[S-CHAR-01] Missing WradArms albedo texture at {WradArmsAlbedoPath}");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(ArmsMaterialPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = "M_WradArms_URPLit" };
                AssetDatabase.CreateAsset(mat, ArmsMaterialPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", albedo);
            mat.SetColor("_BaseColor", new Color(0.70f, 0.61f, 0.56f, 1f));
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.14f);
            mat.SetFloat("_SpecularHighlights", 1f);
            mat.SetFloat("_EnvironmentReflections", 1f);
            mat.SetFloat("_Surface", 0f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildOrUpdateWradArmsRigPrefab(Material armsMat)
        {
            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(WradArmsFbxPath);
            if (fbxAsset == null)
                throw new InvalidOperationException($"[S-CHAR-01] Missing WradArms FBX at {WradArmsFbxPath}");

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            instance.name = "PF_1P_WradArms_Rig";

            try
            {
                PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

                Collider[] colliders = instance.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                    UnityEngine.Object.DestroyImmediate(colliders[i]);

                Animator animator = instance.GetComponent<Animator>();
                if (animator == null)
                    animator = instance.AddComponent<Animator>();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0)
                    throw new InvalidOperationException("[S-CHAR-01] WradArms FBX has no Renderer components.");

                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    int matCount = Mathf.Max(1, r.sharedMaterials != null ? r.sharedMaterials.Length : 1);
                    var mats = new Material[matCount];
                    for (int m = 0; m < matCount; m++)
                        mats[m] = armsMat;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.allowOcclusionWhenDynamic = false;
                    if (r is SkinnedMeshRenderer smr)
                        smr.updateWhenOffscreen = true;
                }

                Transform bicepR = FindChildRecursive(instance.transform, "bicep.r");
                Transform forearmR = FindChildRecursive(instance.transform, "forearm.r");
                Transform wristR = FindChildRecursive(instance.transform, "wrist.r");
                Transform bicepL = FindChildRecursive(instance.transform, "bicep.l");
                Transform forearmL = FindChildRecursive(instance.transform, "forearm.l");
                Transform wristL = FindChildRecursive(instance.transform, "wrist.l");
                Transform headBone = FindChildRecursive(instance.transform, "head");
                Transform shoulderR = FindChildRecursive(instance.transform, "shoulder.r");
                Transform shoulderL = FindChildRecursive(instance.transform, "shoulder.l");

                if (bicepR == null || forearmR == null || wristR == null ||
                    bicepL == null || forearmL == null || wristL == null)
                {
                    throw new InvalidOperationException("[S-CHAR-01] Failed to locate expected WradArms TwoBoneIK bones (bicep/forearm/wrist .r/.l).");
                }

                Vector3 shoulderMid = (shoulderR != null && shoulderL != null)
                    ? (shoulderR.position + shoulderL.position) * 0.5f
                    : (bicepR.position + bicepL.position) * 0.5f;
                Vector3 wristMid = (wristR.position + wristL.position) * 0.5f;
                Vector3 armsForward = wristMid - shoulderMid;
                armsForward.y = 0f;
                float yawCorrection = 0f;
                if (armsForward.sqrMagnitude > 0.0001f)
                    yawCorrection = Vector3.SignedAngle(armsForward.normalized, Vector3.forward, Vector3.up);

                float armSpan = Vector3.Distance(bicepR.position, wristR.position);
                float normalizedScale = 1f;
                if (armSpan > 3.0f)
                    normalizedScale = 0.52f / armSpan;
                else if (armSpan < 0.10f && armSpan > 0.0001f)
                    normalizedScale = 0.52f / armSpan;

                // Place shoulders comfortably below camera eye level & at camera Z so 1P arms never over-stretch on rifles
                Quaternion yawRot = Quaternion.Euler(0f, yawCorrection, 0f);
                Vector3 anchorRef = headBone != null ? headBone.position : shoulderMid + new Vector3(0f, 0.22f * normalizedScale, 0f);
                Vector3 rigOffset = -(yawRot * (anchorRef * normalizedScale)) + new Vector3(0f, -0.055f, 0.0f);

                Debug.Log($"[S-CHAR-01] WradArms calibration: armSpan={armSpan:F3}, normalizedScale={normalizedScale:F4}, yawCorrection={yawCorrection:F1}, rigOffset={rigOffset:F3}");

                RigBuilder rigBuilder = instance.GetComponent<RigBuilder>() ?? instance.AddComponent<RigBuilder>();
                var ikRigGo = new GameObject("IKRig");
                ikRigGo.transform.SetParent(instance.transform, false);
                Rig ikRig = ikRigGo.AddComponent<Rig>();
                ikRig.weight = 1f;
                rigBuilder.layers = new List<RigLayer> { new RigLayer(ikRig, true) };

                // Right Arm IK
                var rightIkGo = new GameObject("RightArmIK");
                rightIkGo.transform.SetParent(ikRigGo.transform, false);
                var rightHandTarget = new GameObject("RightHandTarget").transform;
                rightHandTarget.SetParent(rightIkGo.transform, false);
                rightHandTarget.SetPositionAndRotation(wristR.position, wristR.rotation);

                var rightElbowHint = new GameObject("RightElbowHint").transform;
                rightElbowHint.SetParent(rightIkGo.transform, false);
                Vector3 rightElbowCamOffset = Quaternion.Inverse(yawRot) * new Vector3(0.30f, -0.26f, -0.08f);
                rightElbowHint.position = forearmR.position + rightElbowCamOffset / normalizedScale;

                TwoBoneIKConstraint rightArmIk = rightIkGo.AddComponent<TwoBoneIKConstraint>();
                rightArmIk.weight = 1f;
                rightArmIk.data = new TwoBoneIKConstraintData
                {
                    root = bicepR,
                    mid = forearmR,
                    tip = wristR,
                    target = rightHandTarget,
                    hint = rightElbowHint,
                    targetPositionWeight = 1f,
                    targetRotationWeight = 1f,
                    hintWeight = 0.85f,
                    maintainTargetPositionOffset = false,
                    maintainTargetRotationOffset = false
                };

                // Left Arm IK
                var leftIkGo = new GameObject("LeftArmIK");
                leftIkGo.transform.SetParent(ikRigGo.transform, false);
                var leftHandTarget = new GameObject("LeftHandTarget").transform;
                leftHandTarget.SetParent(leftIkGo.transform, false);
                leftHandTarget.SetPositionAndRotation(wristL.position, wristL.rotation);

                var leftElbowHint = new GameObject("LeftElbowHint").transform;
                leftElbowHint.SetParent(leftIkGo.transform, false);
                Vector3 leftElbowCamOffset = Quaternion.Inverse(yawRot) * new Vector3(-0.34f, -0.26f, -0.06f);
                leftElbowHint.position = forearmL.position + leftElbowCamOffset / normalizedScale;

                TwoBoneIKConstraint leftArmIk = leftIkGo.AddComponent<TwoBoneIKConstraint>();
                leftArmIk.weight = 1f;
                leftArmIk.data = new TwoBoneIKConstraintData
                {
                    root = bicepL,
                    mid = forearmL,
                    tip = wristL,
                    target = leftHandTarget,
                    hint = leftElbowHint,
                    targetPositionWeight = 1f,
                    targetRotationWeight = 1f,
                    hintWeight = 0.85f,
                    maintainTargetPositionOffset = false,
                    maintainTargetRotationOffset = false
                };

                var vmRig = instance.AddComponent<CoopFirstPersonViewModelRig>();
                vmRig.ConfigureRigReferences(
                    rigBuilder,
                    ikRig,
                    rightArmIk,
                    leftArmIk,
                    rightHandTarget,
                    leftHandTarget,
                    rightElbowHint,
                    leftElbowHint,
                    rigOffset,
                    new Vector3(0f, yawCorrection, 0f),
                    Vector3.one * normalizedScale);

                HandFingerBones rightFingers = CoopFirstPersonViewModelRig.CollectHandFingerBones(wristR, ".r");
                HandFingerBones leftFingers = CoopFirstPersonViewModelRig.CollectHandFingerBones(wristL, ".l");
                vmRig.ConfigureFingerBones(rightFingers, leftFingers);

                CoopWeaponViewModelRig.ApplyViewModelLayerRecursive(instance);

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance, ArmsPrefabPath);
                if (saved == null)
                    throw new InvalidOperationException($"[S-CHAR-01] Failed to save prefab at {ArmsPrefabPath}");

                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        private static int AttachSocketsToAllWeaponPrefabs()
        {
            int count = 0;
            for (int i = 0; i < WeaponPrefabs.Length; i++)
            {
                string weaponId = WeaponPrefabs[i].WeaponId;
                string prefabPath = $"{WeaponViewModelsDir}/{WeaponPrefabs[i].PrefabFile}";
                GameObject contentsRoot = PrefabUtility.LoadPrefabContents(prefabPath);
                if (contentsRoot == null)
                    throw new InvalidOperationException($"[S-CHAR-01] Could not load weapon prefab at {prefabPath}");

                try
                {
                    CoopWeaponViewModelRig vmRig = contentsRoot.GetComponent<CoopWeaponViewModelRig>();
                    ApplyWeaponSocketsToPrefabRoot(contentsRoot, weaponId, vmRig);
                    PrefabUtility.SaveAsPrefabAsset(contentsRoot, prefabPath);
                    count++;
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contentsRoot);
                }
            }
            return count;
        }

        public static WeaponSocketAuthoring ApplyWeaponSocketsToPrefabRoot(
            GameObject root,
            string weaponId,
            CoopWeaponViewModelRig vmRig)
        {
            if (root == null)
                return null;

            Transform rightGrip = EnsureSocketChild(root.transform, "RightHandGrip");
            Transform leftGrip = EnsureSocketChild(root.transform, "LeftHandGrip");
            Transform rightHint = EnsureSocketChild(root.transform, "RightElbowHint");
            Transform leftHint = EnsureSocketChild(root.transform, "LeftElbowHint");
            Transform magPivot = EnsureSocketChild(root.transform, "MagazinePivot");

            // Calibrate true anatomical palm contact point & orientation per weapon class
            WeaponGripPoseType poseType;
            Vector3 rightPalmContact;
            Vector3 rightPalmIn;
            Vector3 rightFingersDir;
            Vector3 leftPalmContact;
            Vector3 leftPalmIn;
            Vector3 leftFingersDir;
            Vector3 rightHintLocalPos;
            Vector3 leftHintLocalPos;
            Vector3 magPos;
            Vector3 hipOffset;
            Vector3 hipEuler;

            if (weaponId == "wpn_m9_9mm" || weaponId == "wpn_357_revolver")
            {
                float s = weaponId == "wpn_357_revolver" ? 1.115f : 1.0f;
                poseType = WeaponGripPoseType.PistolTwoHanded;

                rightPalmContact = new Vector3(0.012f * s, -0.014f * s, -0.046f * s);
                rightPalmIn = new Vector3(-0.94f, 0.08f, -0.32f);
                rightFingersDir = new Vector3(-0.28f, 0.02f, 0.96f);

                leftPalmContact = new Vector3(-0.025f * s, -0.027f * s, -0.030f * s);
                leftPalmIn = new Vector3(0.92f, 0.18f, -0.34f);
                leftFingersDir = new Vector3(0.24f, 0.14f, 0.96f);

                rightHintLocalPos = new Vector3(0.28f, -0.22f, -0.34f);
                leftHintLocalPos = new Vector3(-0.18f, -0.22f, -0.34f);

                magPos = TryFindChildBoundsCenter(root.transform, "Magazine", out Vector3 foundMag)
                    ? foundMag
                    : new Vector3(0f, -0.025f * s, -0.057f * s);

                hipOffset = new Vector3(0.155f, -0.145f, 0.375f);
                hipEuler = new Vector3(1.0f, -5.0f, 0f);
            }
            else if (weaponId == "wpn_m870_pump")
            {
                poseType = WeaponGripPoseType.ShotgunPump;

                // Shotgun trigger is at z = -0.215
                rightPalmContact = new Vector3(0.014f, -0.034f, -0.256f);
                rightPalmIn = new Vector3(-0.94f, 0.08f, -0.32f);
                rightFingersDir = new Vector3(-0.28f, 0.04f, 0.96f);

                // Left hand cups bottom of pump forend collinear with forearm
                leftPalmContact = new Vector3(-0.014f, 0.000f, 0.135f);
                leftPalmIn = new Vector3(0.42f, 0.88f, -0.22f);
                leftFingersDir = new Vector3(0.48f, -0.02f, 0.88f);

                rightHintLocalPos = new Vector3(0.26f, -0.22f, -0.45f);
                leftHintLocalPos = new Vector3(-0.26f, -0.24f, -0.18f);

                magPos = new Vector3(0f, -0.02f, -0.02f);
                hipOffset = new Vector3(0.145f, -0.155f, 0.355f);
                hipEuler = new Vector3(1.5f, -5.0f, 1.0f);
            }
            else if (weaponId == "wpn_crowbar_melee")
            {
                poseType = WeaponGripPoseType.MeleeOneHanded;

                rightPalmContact = new Vector3(0.095f, -0.005f, 0.068f);
                rightPalmIn = new Vector3(-0.92f, 0.12f, 0.36f);
                rightFingersDir = new Vector3(0.20f, -0.10f, 0.97f);

                leftPalmContact = new Vector3(0.042f, -0.010f, 0.165f);
                leftPalmIn = new Vector3(0.85f, 0.45f, 0.24f);
                leftFingersDir = new Vector3(0.45f, -0.82f, 0.34f);

                rightHintLocalPos = new Vector3(0.28f, -0.20f, -0.14f);
                leftHintLocalPos = new Vector3(-0.28f, -0.22f, -0.06f);

                magPos = new Vector3(0.06f, 0f, 0.12f);
                hipOffset = new Vector3(0.16f, -0.16f, 0.30f);
                hipEuler = new Vector3(2f, -4f, 0f);
            }
            else
            {
                // Rifles / SMGs / Wonder Rifle (AR-556, Compact-45, MK14, Arc Disruptor) — MWII C-Clamp!
                poseType = WeaponGripPoseType.RifleCClamp;

                float scaleZ = weaponId == "wpn_compact_45" ? 0.76f
                    : (weaponId == "wpn_mk14_scout" ? 1.12f
                    : (weaponId == "wpn_arc_disruptor" ? 1.03f : 1.0f));

                rightPalmContact = new Vector3(0.014f, -0.032f, -0.092f * scaleZ);
                rightPalmIn = new Vector3(-0.94f, 0.08f, -0.32f);
                rightFingersDir = new Vector3(-0.28f, 0.04f, 0.96f);

                // C-Clamp: Palm cradles left/bottom of handguard collinear with left forearm (zero wrist kink), thumb up-forward on rail
                leftPalmContact = new Vector3(-0.022f, 0.030f, 0.135f * Mathf.Min(scaleZ, 1.06f));
                leftPalmIn = new Vector3(0.78f, 0.34f, -0.52f);
                leftFingersDir = new Vector3(0.55f, 0.14f, 0.82f);

                rightHintLocalPos = new Vector3(0.26f, -0.22f, -0.34f);
                leftHintLocalPos = new Vector3(-0.32f, -0.24f, -0.22f);

                magPos = TryFindChildBoundsCenter(root.transform, "Magazine.001", out Vector3 foundMag)
                    ? foundMag
                    : new Vector3(0f, -0.066f, 0.015f * scaleZ);

                hipOffset = new Vector3(0.145f, -0.155f, 0.355f);
                hipEuler = new Vector3(1.5f, -5.0f, 1.0f);
            }

            Quaternion rightWristRot = BuildRightWristRotation(rightPalmIn, rightFingersDir);
            Vector3 rightWristPos = rightPalmContact - rightWristRot * RightWristToPalmLocal;

            Quaternion leftWristRot = BuildLeftWristRotation(leftPalmIn, leftFingersDir);
            Vector3 leftWristPos = leftPalmContact - leftWristRot * LeftWristToPalmLocal;

            rightGrip.localPosition = rightWristPos;
            rightGrip.localRotation = rightWristRot;
            leftGrip.localPosition = leftWristPos;
            leftGrip.localRotation = leftWristRot;
            rightHint.localPosition = rightHintLocalPos;
            rightHint.localRotation = Quaternion.identity;
            leftHint.localPosition = leftHintLocalPos;
            leftHint.localRotation = Quaternion.identity;
            magPivot.localPosition = magPos;
            magPivot.localRotation = Quaternion.identity;

            Transform muzzle = vmRig != null && vmRig.MuzzleSocket != null
                ? vmRig.MuzzleSocket
                : FindChildRecursive(root.transform, "MuzzleSocket");
            Transform adsPivot = vmRig != null && vmRig.AdsSightAnchor != null
                ? vmRig.AdsSightAnchor
                : FindChildRecursive(root.transform, "AdsSightAnchor");

            WeaponSocketAuthoring sockets = root.GetComponent<WeaponSocketAuthoring>() ?? root.AddComponent<WeaponSocketAuthoring>();
            sockets.GripPoseType = poseType;
            sockets.RightHandGrip = rightGrip;
            sockets.LeftHandGrip = leftGrip;
            sockets.RightElbowHint = rightHint;
            sockets.LeftElbowHint = leftHint;
            sockets.MagazinePivot = magPivot;
            sockets.Muzzle = muzzle;
            sockets.AdsPivot = adsPivot;

            if (vmRig != null)
            {
                vmRig.HipPositionOffset = hipOffset;
                vmRig.HipRotationEuler = hipEuler;
                vmRig.ApplyViewModelLayerRecursive();
            }
            else
            {
                CoopWeaponViewModelRig.ApplyViewModelLayerRecursive(root);
            }

            return sockets;
        }

        /// <summary>
        /// Builds exact WradArms wrist.r orientation: +X = palm inward, +Y = fingers reach, +Z = thumb/index edge.
        /// </summary>
        private static Quaternion BuildRightWristRotation(Vector3 desiredPalmIn, Vector3 desiredFingersDir)
        {
            Vector3 x = desiredPalmIn.normalized;
            Vector3 y = (desiredFingersDir - x * Vector3.Dot(desiredFingersDir, x)).normalized;
            Vector3 z = Vector3.Cross(x, y).normalized;
            return Quaternion.LookRotation(z, y);
        }

        /// <summary>
        /// Builds exact WradArms wrist.l orientation: -X = palm inward (+X = back of hand), +Y = fingers reach, +Z = thumb/index edge.
        /// </summary>
        private static Quaternion BuildLeftWristRotation(Vector3 desiredPalmIn, Vector3 desiredFingersDir)
        {
            Vector3 x = (-desiredPalmIn).normalized;
            Vector3 y = (desiredFingersDir - x * Vector3.Dot(desiredFingersDir, x)).normalized;
            Vector3 z = Vector3.Cross(x, y).normalized;
            return Quaternion.LookRotation(z, y);
        }

        private static void RegisterCatalogEntry(GameObject armsPrefab)
        {
            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
                throw new InvalidOperationException($"[S-CHAR-01] Missing CoopPolygonThemeCatalog at {ThemeCatalogPath}");

            catalog.FirstPersonArmsPrefab = armsPrefab;
            EditorUtility.SetDirty(catalog);
        }

        private static Transform EnsureSocketChild(Transform parent, string socketName)
        {
            Transform existing = parent.Find(socketName);
            if (existing != null)
                return existing;

            var go = new GameObject(socketName);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        private static Transform FindChildRecursive(Transform parent, string exactName)
        {
            if (parent.name == exactName)
                return parent;

            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform found = FindChildRecursive(parent.GetChild(i), exactName);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static bool TryFindChildBoundsCenter(Transform root, string childName, out Vector3 localCenter)
        {
            Transform target = FindChildRecursive(root, childName);
            if (target != null)
            {
                MeshRenderer mr = target.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    localCenter = root.InverseTransformPoint(mr.bounds.center);
                    return true;
                }
                localCenter = root.InverseTransformPoint(target.position);
                return true;
            }
            localCenter = Vector3.zero;
            return false;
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
