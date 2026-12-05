using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Domain;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Authors production Unity Humanoid muscle-curve animations for Black Ops Zombies-style
    /// barricade plank tearing (1.80s synced 1:1 to BarricadeTearSecondsPerPlank) and
    /// window sill vaulting (0.65s synced to BarricadeVaultDurationSeconds).
    /// </summary>
    public static class CoopZombieBarricadeClipAuthoring
    {
        public const string TearBarricadeClipPath = "Assets/LastSignal/Animations/CoopZombies/LS_Zombie_TearBarricade.anim";
        public const string VaultWindowClipPath = "Assets/LastSignal/Animations/CoopZombies/LS_Zombie_VaultWindow.anim";

        private static readonly string[] FingerNames = { "Thumb", "Index", "Middle", "Ring", "Little" };

        public static AnimationClip BuildOrUpdateTearBarricadeClip()
        {
            float duration = Mathf.Max(0.2f, BalanceCatalog.BarricadeTearSecondsPerPlank);
            AnimationClip clip = PrepareClipAsset(TearBarricadeClipPath, "LS_Zombie_TearBarricade", loopTime: true);
            HashSet<string> validMuscles = new HashSet<string>(HumanTrait.MuscleName, StringComparer.Ordinal);

            // 5-beat 1.80s cycle: reach forward -> right wrench -> left yank -> peak snap heave -> fling & reset
            float t0 = 0.00f;
            float t1 = duration * (0.28f / 1.80f);
            float t2 = duration * (0.72f / 1.80f);
            float t3 = duration * (1.12f / 1.80f);
            float t4 = duration * (1.48f / 1.80f);
            float t5 = duration;

            // Root translation & slight aggressive torso twist/lean
            SetCurve(clip, validMuscles, "RootT.x", isRoot: true,
                K(t0, 0.00f), K(t1, 0.00f), K(t2, 0.05f), K(t3, -0.06f), K(t4, -0.02f), K(t5, 0.00f));
            SetCurve(clip, validMuscles, "RootT.y", isRoot: true,
                K(t0, 0.88f), K(t1, 0.86f), K(t2, 0.83f), K(t3, 0.82f), K(t4, 0.84f), K(t5, 0.88f));
            SetCurve(clip, validMuscles, "RootT.z", isRoot: true,
                K(t0, 0.04f), K(t1, 0.14f), K(t2, -0.03f), K(t3, -0.04f), K(t4, -0.12f), K(t5, 0.04f));

            SetRootRotationCurve(clip,
                new (float t, Vector3 euler)[]
                {
                    (t0, new Vector3(5f, 0f, 0f)),
                    (t1, new Vector3(12f, 2f, 0f)),
                    (t2, new Vector3(-4f, 14f, -4f)),
                    (t3, new Vector3(-2f, -15f, 4f)),
                    (t4, new Vector3(-12f, 10f, -3f)),
                    (t5, new Vector3(5f, 0f, 0f))
                });

            // Spine & Chest: lunge forward to grab -> wrench right -> yank left -> arch back at snap -> fling right
            SetCurve(clip, validMuscles, "Spine Front-Back", false,
                K(t0, -0.18f), K(t1, -0.34f), K(t2, 0.08f), K(t3, 0.05f), K(t4, 0.36f), K(t5, -0.18f));
            SetCurve(clip, validMuscles, "Spine Left-Right", false,
                K(t0, 0.00f), K(t1, 0.02f), K(t2, 0.22f), K(t3, -0.24f), K(t4, 0.16f), K(t5, 0.00f));
            SetCurve(clip, validMuscles, "Spine Twist Left-Right", false,
                K(t0, 0.00f), K(t1, 0.04f), K(t2, 0.28f), K(t3, -0.30f), K(t4, 0.24f), K(t5, 0.00f));

            SetCurve(clip, validMuscles, "Chest Front-Back", false,
                K(t0, -0.16f), K(t1, -0.30f), K(t2, 0.12f), K(t3, 0.10f), K(t4, 0.40f), K(t5, -0.16f));
            SetCurve(clip, validMuscles, "Chest Left-Right", false,
                K(t0, 0.00f), K(t1, 0.02f), K(t2, 0.20f), K(t3, -0.22f), K(t4, 0.18f), K(t5, 0.00f));
            SetCurve(clip, validMuscles, "Chest Twist Left-Right", false,
                K(t0, 0.00f), K(t1, 0.05f), K(t2, 0.32f), K(t3, -0.34f), K(t4, 0.30f), K(t5, 0.00f));

            // Head & Jaw: feral snarl peaking as plank rips loose
            SetCurve(clip, validMuscles, "Neck Nod Down-Up", false,
                K(t0, 0.05f), K(t1, 0.12f), K(t2, -0.05f), K(t3, -0.02f), K(t4, 0.20f), K(t5, 0.05f));
            SetCurve(clip, validMuscles, "Head Nod Down-Up", false,
                K(t0, 0.08f), K(t1, 0.16f), K(t2, -0.10f), K(t3, -0.06f), K(t4, 0.28f), K(t5, 0.08f));
            SetCurve(clip, validMuscles, "Head Tilt Left-Right", false,
                K(t0, -0.06f), K(t1, 0.08f), K(t2, 0.24f), K(t3, -0.26f), K(t4, 0.18f), K(t5, -0.06f));
            SetCurve(clip, validMuscles, "Head Turn Left-Right", false,
                K(t0, 0.00f), K(t1, -0.04f), K(t2, -0.14f), K(t3, 0.16f), K(t4, 0.10f), K(t5, 0.00f));
            SetCurve(clip, validMuscles, "Jaw Close", false,
                K(t0, 0.20f), K(t1, -0.15f), K(t2, -0.45f), K(t3, -0.35f), K(t4, -0.75f), K(t5, 0.20f));

            // Shoulders & Arms: forward double-hand reach -> violent alternating pry/pull -> fling aside
            SetCurve(clip, validMuscles, "Left Shoulder Down-Up", false,
                K(t0, 0.15f), K(t1, 0.28f), K(t2, 0.08f), K(t3, 0.36f), K(t4, 0.24f), K(t5, 0.15f));
            SetCurve(clip, validMuscles, "Left Shoulder Front-Back", false,
                K(t0, 0.25f), K(t1, 0.65f), K(t2, 0.15f), K(t3, -0.45f), K(t4, -0.25f), K(t5, 0.25f));
            SetCurve(clip, validMuscles, "Left Arm Down-Up", false,
                K(t0, 0.28f), K(t1, 0.42f), K(t2, 0.22f), K(t3, 0.34f), K(t4, 0.18f), K(t5, 0.28f));
            SetCurve(clip, validMuscles, "Left Arm Front-Back", false,
                K(t0, 0.42f), K(t1, 0.84f), K(t2, 0.45f), K(t3, -0.18f), K(t4, 0.05f), K(t5, 0.42f));
            SetCurve(clip, validMuscles, "Left Arm Twist In-Out", false,
                K(t0, 0.10f), K(t1, 0.25f), K(t2, -0.20f), K(t3, 0.32f), K(t4, -0.10f), K(t5, 0.10f));
            SetCurve(clip, validMuscles, "Left Forearm Stretch", false,
                K(t0, 0.20f), K(t1, 0.88f), K(t2, 0.35f), K(t3, -0.62f), K(t4, 0.10f), K(t5, 0.20f));
            SetCurve(clip, validMuscles, "Left Forearm Twist In-Out", false,
                K(t0, -0.15f), K(t1, 0.20f), K(t2, -0.25f), K(t3, 0.35f), K(t4, 0.00f), K(t5, -0.15f));
            SetCurve(clip, validMuscles, "Left Hand Down-Up", false,
                K(t0, 0.05f), K(t1, -0.20f), K(t2, -0.35f), K(t3, 0.20f), K(t4, 0.10f), K(t5, 0.05f));

            SetCurve(clip, validMuscles, "Right Shoulder Down-Up", false,
                K(t0, 0.18f), K(t1, 0.32f), K(t2, 0.40f), K(t3, 0.12f), K(t4, 0.46f), K(t5, 0.18f));
            SetCurve(clip, validMuscles, "Right Shoulder Front-Back", false,
                K(t0, 0.30f), K(t1, 0.70f), K(t2, -0.50f), K(t3, 0.15f), K(t4, -0.60f), K(t5, 0.30f));
            SetCurve(clip, validMuscles, "Right Arm Down-Up", false,
                K(t0, 0.30f), K(t1, 0.46f), K(t2, 0.36f), K(t3, 0.24f), K(t4, 0.48f), K(t5, 0.30f));
            SetCurve(clip, validMuscles, "Right Arm Front-Back", false,
                K(t0, 0.45f), K(t1, 0.86f), K(t2, -0.22f), K(t3, 0.42f), K(t4, -0.38f), K(t5, 0.45f));
            SetCurve(clip, validMuscles, "Right Arm Twist In-Out", false,
                K(t0, 0.12f), K(t1, 0.28f), K(t2, 0.36f), K(t3, -0.18f), K(t4, -0.42f), K(t5, 0.12f));
            SetCurve(clip, validMuscles, "Right Forearm Stretch", false,
                K(t0, 0.25f), K(t1, 0.90f), K(t2, -0.66f), K(t3, 0.28f), K(t4, 0.72f), K(t5, 0.25f));
            SetCurve(clip, validMuscles, "Right Forearm Twist In-Out", false,
                K(t0, -0.15f), K(t1, 0.18f), K(t2, 0.35f), K(t3, -0.20f), K(t4, -0.35f), K(t5, -0.15f));
            SetCurve(clip, validMuscles, "Right Hand Down-Up", false,
                K(t0, 0.05f), K(t1, -0.22f), K(t2, 0.25f), K(t3, -0.30f), K(t4, 0.40f), K(t5, 0.05f));

            // Stance bracing in legs: weight shifts back/forth as plank snaps
            SetCurve(clip, validMuscles, "Left Upper Leg Front-Back", false,
                K(t0, 0.24f), K(t1, 0.34f), K(t2, 0.16f), K(t3, 0.28f), K(t4, 0.08f), K(t5, 0.24f));
            SetCurve(clip, validMuscles, "Left Upper Leg In-Out", false,
                K(t0, 0.12f), K(t1, 0.14f), K(t2, 0.18f), K(t3, 0.10f), K(t4, 0.16f), K(t5, 0.12f));
            SetCurve(clip, validMuscles, "Left Lower Leg Stretch", false,
                K(t0, 0.45f), K(t1, 0.28f), K(t2, 0.55f), K(t3, 0.22f), K(t4, 0.62f), K(t5, 0.45f));
            SetCurve(clip, validMuscles, "Left Foot Up-Down", false,
                K(t0, -0.10f), K(t1, -0.18f), K(t2, 0.05f), K(t3, -0.15f), K(t4, 0.08f), K(t5, -0.10f));

            SetCurve(clip, validMuscles, "Right Upper Leg Front-Back", false,
                K(t0, -0.16f), K(t1, -0.10f), K(t2, -0.28f), K(t3, -0.14f), K(t4, -0.34f), K(t5, -0.16f));
            SetCurve(clip, validMuscles, "Right Upper Leg In-Out", false,
                K(t0, 0.12f), K(t1, 0.14f), K(t2, 0.18f), K(t3, 0.12f), K(t4, 0.18f), K(t5, 0.12f));
            SetCurve(clip, validMuscles, "Right Lower Leg Stretch", false,
                K(t0, 0.52f), K(t1, 0.46f), K(t2, 0.24f), K(t3, 0.50f), K(t4, 0.20f), K(t5, 0.52f));
            SetCurve(clip, validMuscles, "Right Foot Up-Down", false,
                K(t0, -0.14f), K(t1, -0.10f), K(t2, -0.22f), K(t3, -0.12f), K(t4, -0.20f), K(t5, -0.14f));

            // Fingers: splay open while reaching -> clamp -0.88 onto wood -> release on fling
            ApplyFingerCurlCurves(clip, validMuscles, "Left",
                K(t0, 0.55f), K(t1, -0.88f), K(t2, -0.88f), K(t3, -0.88f), K(t4, 0.40f), K(t5, 0.55f));
            ApplyFingerCurlCurves(clip, validMuscles, "Right",
                K(t0, 0.55f), K(t1, -0.88f), K(t2, -0.88f), K(t3, -0.88f), K(t4, 0.65f), K(t5, 0.55f));

            FinalizeClipSettings(clip, duration, loopTime: true);
            AssetDatabase.SaveAssets();
            return clip;
        }

        public static AnimationClip BuildOrUpdateVaultWindowClip()
        {
            float duration = Mathf.Max(0.2f, BalanceCatalog.BarricadeVaultDurationSeconds);
            AnimationClip clip = PrepareClipAsset(VaultWindowClipPath, "LS_Zombie_VaultWindow", loopTime: false);
            HashSet<string> validMuscles = new HashSet<string>(HumanTrait.MuscleName, StringComparer.Ordinal);

            float t0 = 0.00f;
            float t1 = duration * (0.16f / 0.65f);
            float t2 = duration * (0.44f / 0.65f);
            float t3 = duration;

            // Pelvis lifts smoothly as feet clear the 0.45m sill then settles into heavy crouch landing
            SetCurve(clip, validMuscles, "RootT.x", isRoot: true,
                K(t0, 0.00f), K(t1, -0.04f), K(t2, 0.04f), K(t3, 0.00f));
            SetCurve(clip, validMuscles, "RootT.y", isRoot: true,
                K(t0, 0.86f), K(t1, 0.96f), K(t2, 1.08f), K(t3, 0.84f));
            SetCurve(clip, validMuscles, "RootT.z", isRoot: true,
                K(t0, 0.00f), K(t1, 0.06f), K(t2, 0.08f), K(t3, 0.02f));

            SetRootRotationCurve(clip,
                new (float t, Vector3 euler)[]
                {
                    (t0, new Vector3(14f, 0f, 0f)),
                    (t1, new Vector3(24f, -6f, -3f)),
                    (t2, new Vector3(18f, 8f, 4f)),
                    (t3, new Vector3(8f, 0f, 0f))
                });

            SetCurve(clip, validMuscles, "Spine Front-Back", false,
                K(t0, -0.25f), K(t1, -0.48f), K(t2, -0.35f), K(t3, -0.22f));
            SetCurve(clip, validMuscles, "Chest Front-Back", false,
                K(t0, -0.22f), K(t1, -0.42f), K(t2, -0.30f), K(t3, -0.18f));
            SetCurve(clip, validMuscles, "Chest Twist Left-Right", false,
                K(t0, 0.00f), K(t1, -0.20f), K(t2, 0.22f), K(t3, 0.00f));
            SetCurve(clip, validMuscles, "Head Nod Down-Up", false,
                K(t0, 0.12f), K(t1, 0.26f), K(t2, 0.18f), K(t3, 0.08f));
            SetCurve(clip, validMuscles, "Jaw Close", false,
                K(t0, -0.25f), K(t1, -0.55f), K(t2, -0.45f), K(t3, -0.20f));

            // Hands plant down on window sill then push off forward on landing
            SetCurve(clip, validMuscles, "Left Shoulder Front-Back", false,
                K(t0, 0.35f), K(t1, 0.50f), K(t2, -0.15f), K(t3, 0.20f));
            SetCurve(clip, validMuscles, "Left Arm Down-Up", false,
                K(t0, 0.18f), K(t1, -0.18f), K(t2, 0.10f), K(t3, 0.22f));
            SetCurve(clip, validMuscles, "Left Arm Front-Back", false,
                K(t0, 0.55f), K(t1, 0.42f), K(t2, -0.10f), K(t3, 0.35f));
            SetCurve(clip, validMuscles, "Left Forearm Stretch", false,
                K(t0, 0.55f), K(t1, 0.82f), K(t2, 0.25f), K(t3, 0.35f));

            SetCurve(clip, validMuscles, "Right Shoulder Front-Back", false,
                K(t0, 0.35f), K(t1, 0.48f), K(t2, -0.20f), K(t3, 0.20f));
            SetCurve(clip, validMuscles, "Right Arm Down-Up", false,
                K(t0, 0.18f), K(t1, -0.16f), K(t2, 0.14f), K(t3, 0.22f));
            SetCurve(clip, validMuscles, "Right Arm Front-Back", false,
                K(t0, 0.55f), K(t1, 0.38f), K(t2, -0.12f), K(t3, 0.35f));
            SetCurve(clip, validMuscles, "Right Forearm Stretch", false,
                K(t0, 0.55f), K(t1, 0.80f), K(t2, 0.28f), K(t3, 0.35f));

            // Alternating high-knee clamber over 0.45m sill -> heavy bent-knee landing
            SetCurve(clip, validMuscles, "Left Upper Leg Front-Back", false,
                K(t0, 0.15f), K(t1, 0.82f), K(t2, 0.45f), K(t3, 0.22f));
            SetCurve(clip, validMuscles, "Left Upper Leg In-Out", false,
                K(t0, 0.10f), K(t1, 0.26f), K(t2, 0.18f), K(t3, 0.12f));
            SetCurve(clip, validMuscles, "Left Lower Leg Stretch", false,
                K(t0, 0.50f), K(t1, -0.62f), K(t2, 0.15f), K(t3, 0.28f));

            SetCurve(clip, validMuscles, "Right Upper Leg Front-Back", false,
                K(t0, -0.10f), K(t1, -0.20f), K(t2, 0.84f), K(t3, 0.08f));
            SetCurve(clip, validMuscles, "Right Upper Leg In-Out", false,
                K(t0, 0.10f), K(t1, 0.14f), K(t2, 0.28f), K(t3, 0.12f));
            SetCurve(clip, validMuscles, "Right Lower Leg Stretch", false,
                K(t0, 0.55f), K(t1, 0.40f), K(t2, -0.65f), K(t3, 0.24f));

            ApplyFingerCurlCurves(clip, validMuscles, "Left",
                K(t0, 0.30f), K(t1, -0.45f), K(t2, 0.15f), K(t3, 0.25f));
            ApplyFingerCurlCurves(clip, validMuscles, "Right",
                K(t0, 0.30f), K(t1, -0.45f), K(t2, 0.15f), K(t3, 0.25f));

            FinalizeClipSettings(clip, duration, loopTime: false);
            AssetDatabase.SaveAssets();
            return clip;
        }

        private static AnimationClip PrepareClipAsset(string assetPath, string clipName, bool loopTime)
        {
            string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(dir) && !AssetDatabase.IsValidFolder(dir))
            {
                string[] parts = dir.Split('/');
                string curr = parts[0];
                for (int i = 1; i < parts.Length; i++)
                {
                    string next = curr + "/" + parts[i];
                    if (!AssetDatabase.IsValidFolder(next))
                        AssetDatabase.CreateFolder(curr, parts[i]);
                    curr = next;
                }
            }

            if (File.Exists(assetPath))
                AssetDatabase.DeleteAsset(assetPath);

            var clip = new AnimationClip
            {
                name = clipName,
                frameRate = 30f
            };

            AssetDatabase.CreateAsset(clip, assetPath);

            float duration = loopTime
                ? Mathf.Max(0.2f, BalanceCatalog.BarricadeTearSecondsPerPlank)
                : Mathf.Max(0.2f, BalanceCatalog.BarricadeVaultDurationSeconds);
            FinalizeClipSettings(clip, duration, loopTime);
            return clip;
        }

        private static void FinalizeClipSettings(AnimationClip clip, float duration, bool loopTime)
        {
            var settings = new AnimationClipSettings
            {
                loopTime = loopTime,
                loopBlend = loopTime,
                loopBlendOrientation = true,
                loopBlendPositionY = true,
                loopBlendPositionXZ = true,
                keepOriginalOrientation = true,
                keepOriginalPositionY = true,
                keepOriginalPositionXZ = true,
                heightFromFeet = false,
                mirror = false,
                startTime = 0f,
                stopTime = Mathf.Max(0.2f, duration)
            };
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
        }

        private static Keyframe K(float time, float value) => new Keyframe(time, value);

        private static void SetCurve(
            AnimationClip clip,
            HashSet<string> validMuscles,
            string attributeName,
            bool isRoot,
            params Keyframe[] keys)
        {
            if (!isRoot && !validMuscles.Contains(attributeName))
                return;

            var curve = new AnimationCurve(keys);
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }

            var binding = EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), attributeName);
            AnimationUtility.SetEditorCurve(clip, binding, curve);
        }

        private static void SetRootRotationCurve(AnimationClip clip, (float t, Vector3 euler)[] poses)
        {
            var keysX = new Keyframe[poses.Length];
            var keysY = new Keyframe[poses.Length];
            var keysZ = new Keyframe[poses.Length];
            var keysW = new Keyframe[poses.Length];

            Quaternion prev = Quaternion.identity;
            for (int i = 0; i < poses.Length; i++)
            {
                Quaternion q = Quaternion.Euler(poses[i].euler);
                if (i > 0 && Quaternion.Dot(prev, q) < 0f)
                    q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
                prev = q;

                float t = poses[i].t;
                keysX[i] = new Keyframe(t, q.x);
                keysY[i] = new Keyframe(t, q.y);
                keysZ[i] = new Keyframe(t, q.z);
                keysW[i] = new Keyframe(t, q.w);
            }

            SetCurve(clip, null, "RootQ.x", isRoot: true, keysX);
            SetCurve(clip, null, "RootQ.y", isRoot: true, keysY);
            SetCurve(clip, null, "RootQ.z", isRoot: true, keysZ);
            SetCurve(clip, null, "RootQ.w", isRoot: true, keysW);
        }

        private static void ApplyFingerCurlCurves(
            AnimationClip clip,
            HashSet<string> validMuscles,
            string side,
            params Keyframe[] keys)
        {
            for (int f = 0; f < FingerNames.Length; f++)
            {
                string finger = FingerNames[f];
                for (int phalanx = 1; phalanx <= 3; phalanx++)
                {
                    string dotted = $"{side}Hand.{finger}.{phalanx} Stretched";
                    SetCurve(clip, validMuscles, dotted, isRoot: true, keys);
                }
            }
        }
    }
}
