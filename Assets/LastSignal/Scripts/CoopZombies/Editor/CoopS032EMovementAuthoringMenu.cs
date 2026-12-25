using System;
using System.IO;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Enforces DecompressOnLoad and ForceToMono on S032E Sonniss slide foley clips
    /// imported under Assets/LastSignal/Audio/CombatFeedback/Movement/.
    /// </summary>
    public sealed class CoopS032ESlideAudioPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            if (assetPath.StartsWith(CoopS032EMovementAuthoringMenu.MovementAudioDir, StringComparison.OrdinalIgnoreCase))
            {
                ConfigureAudioImporter((AudioImporter)assetImporter);
            }
        }

        internal static bool ConfigureAudioImporter(AudioImporter importer)
        {
            if (importer == null)
                return false;

            bool changed = false;
            if (!importer.forceToMono)
            {
                importer.forceToMono = true;
                changed = true;
            }

            AudioImporterSampleSettings settings = importer.defaultSampleSettings;
            if (settings.loadType != AudioClipLoadType.DecompressOnLoad)
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                importer.defaultSampleSettings = settings;
                changed = true;
            }

            return changed;
        }
    }

    /// <summary>
    /// S032E Editor authoring menu:
    /// Configures Running Slide (1).fbx (Humanoid, Root Transform Y/XZ/Rotation baked into pose, Loop=OFF),
    /// wires IsSliding -> RunningSlide transitions on AC_CoopPlayer_Soldier.controller,
    /// and binds Sonniss slide foley clips into CoopAudioCatalog.asset.
    /// </summary>
    public static class CoopS032EMovementAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/7. Wire S032E Running Slide Anim & Sonniss Foley";
        public const string RunningSlideFbxPath = "Assets/LastSignal/Animations/Running Slide (1).fbx";
        public const string ControllerAssetPath = "Assets/LastSignal/Animations/CoopPlayer/AC_CoopPlayer_Soldier.controller";
        public const string AudioCatalogPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        public const string MovementAudioDir = "Assets/LastSignal/Audio/CombatFeedback/Movement/";

        private static readonly string[] SlideStartClipPaths =
        {
            MovementAudioDir + "S032E_SlideStart_Cloth_01.wav",
            MovementAudioDir + "S032E_SlideStart_Cloth_02.wav",
        };

        private static readonly string[] SlideScrapeClipPaths =
        {
            MovementAudioDir + "S032E_SlideScrape_Gravel_01.wav",
            MovementAudioDir + "S032E_SlideScrape_Concrete_02.wav",
        };

        [MenuItem(MenuPath)]
        public static void BuildAndWireS032EAssets()
        {
            AnimationClip slideClip = ConfigureAndLoadSlideClip();
            WireAnimatorController(slideClip);
            WireAudioCatalog();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[S032E] Wired Running Slide (1).fbx, IsSliding state in AC_CoopPlayer_Soldier.controller, and Sonniss slide foley clips.");
        }

        private static AnimationClip ConfigureAndLoadSlideClip()
        {
            if (!File.Exists(RunningSlideFbxPath))
            {
                Debug.LogWarning($"[S032E] Running Slide FBX not found at {RunningSlideFbxPath}");
                return null;
            }

            if (AssetImporter.GetAtPath(RunningSlideFbxPath) is ModelImporter importer)
            {
                bool needsReimport = false;
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    importer.animationType = ModelImporterAnimationType.Human;
                    needsReimport = true;
                }
                if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    needsReimport = true;
                }
                if (!importer.importAnimation)
                {
                    importer.importAnimation = true;
                    needsReimport = true;
                }

                ModelImporterClipAnimation[] clips = importer.clipAnimations != null && importer.clipAnimations.Length > 0
                    ? importer.clipAnimations
                    : importer.defaultClipAnimations;

                if (clips != null && clips.Length > 0)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        ModelImporterClipAnimation c = clips[i];
                        if (c.loopTime || !c.lockRootRotation || !c.keepOriginalOrientation
                            || !c.lockRootHeightY || !c.keepOriginalPositionY
                            || !c.lockRootPositionXZ || !c.keepOriginalPositionXZ)
                        {
                            c.loopTime = false;
                            c.lockRootRotation = true;
                            c.keepOriginalOrientation = true;
                            c.lockRootHeightY = true;
                            c.keepOriginalPositionY = true;
                            c.lockRootPositionXZ = true;
                            c.keepOriginalPositionXZ = true;
                            clips[i] = c;
                            needsReimport = true;
                        }
                    }
                    importer.clipAnimations = clips;
                }

                if (needsReimport)
                    importer.SaveAndReimport();
            }

            UnityEngine.Object[] all = AssetDatabase.LoadAllAssetsAtPath(RunningSlideFbxPath);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] is AnimationClip clip && !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                    return clip;
            }

            Debug.LogWarning($"[S032E] No AnimationClip found inside {RunningSlideFbxPath}");
            return null;
        }

        private static void WireAnimatorController(AnimationClip slideClip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerAssetPath);
            if (controller == null)
            {
                Debug.LogWarning($"[S032E] AnimatorController not found at {ControllerAssetPath}");
                return;
            }

            EnsureBoolParameter(controller, CoopPlayerAnimatorParams.IsSliding, false);

            AnimatorStateMachine baseSm = controller.layers[0].stateMachine;
            AnimatorState standState = FindState(baseSm, "Stand_Locomotion");
            AnimatorState crouchState = FindState(baseSm, "Crouch_Locomotion");
            if (standState == null || crouchState == null)
            {
                Debug.LogWarning("[S032E] Expected Stand_Locomotion and Crouch_Locomotion states in Layer 0.");
                return;
            }

            AnimatorState slideState = FindState(baseSm, "RunningSlide");
            if (slideState == null)
            {
                slideState = baseSm.AddState("RunningSlide", new Vector3(540f, -120f, 0f));
            }
            slideState.motion = slideClip;
            slideState.writeDefaultValues = true;

            RemoveTransitionsTo(standState, slideState);
            RemoveAllTransitions(slideState);

            AnimatorStateTransition standToSlide = standState.AddTransition(slideState);
            standToSlide.hasExitTime = false;
            standToSlide.duration = 0.08f;
            standToSlide.hasFixedDuration = true;
            standToSlide.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsSliding);
            standToSlide.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsDowned);

            AnimatorStateTransition slideToCrouch = slideState.AddTransition(crouchState);
            slideToCrouch.hasExitTime = false;
            slideToCrouch.duration = 0.14f;
            slideToCrouch.hasFixedDuration = true;
            slideToCrouch.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsSliding);
            slideToCrouch.AddCondition(AnimatorConditionMode.If, 0f, CoopPlayerAnimatorParams.IsCrouching);

            AnimatorStateTransition slideToStand = slideState.AddTransition(standState);
            slideToStand.hasExitTime = false;
            slideToStand.duration = 0.14f;
            slideToStand.hasFixedDuration = true;
            slideToStand.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsSliding);
            slideToStand.AddCondition(AnimatorConditionMode.IfNot, 0f, CoopPlayerAnimatorParams.IsCrouching);

            EditorUtility.SetDirty(controller);
        }

        private static void WireAudioCatalog()
        {
            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogPath);
            if (catalog == null)
            {
                Debug.LogWarning($"[S032E] CoopAudioCatalogAsset not found at {AudioCatalogPath}");
                return;
            }

            catalog.SlideStartClips = LoadAndConfigureClips(SlideStartClipPaths);
            catalog.SlideScrapeClips = LoadAndConfigureClips(SlideScrapeClipPaths);
            EditorUtility.SetDirty(catalog);
        }

        private static AudioClip[] LoadAndConfigureClips(string[] paths)
        {
            var result = new AudioClip[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                if (AssetImporter.GetAtPath(paths[i]) is AudioImporter importer)
                {
                    if (CoopS032ESlideAudioPostprocessor.ConfigureAudioImporter(importer))
                        importer.SaveAndReimport();
                }

                result[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
                if (result[i] == null)
                    Debug.LogWarning($"[S032E] Slide audio clip not found at {paths[i]}");
            }
            return result;
        }

        private static void EnsureBoolParameter(AnimatorController controller, string paramName, bool defaultVal)
        {
            AnimatorControllerParameter[] parameters = controller.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (string.Equals(parameters[i].name, paramName, StringComparison.Ordinal))
                    return;
            }
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = paramName,
                type = AnimatorControllerParameterType.Bool,
                defaultBool = defaultVal
            });
        }

        private static AnimatorState FindState(AnimatorStateMachine sm, string stateName)
        {
            ChildAnimatorState[] states = sm.states;
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i].state != null && string.Equals(states[i].state.name, stateName, StringComparison.Ordinal))
                    return states[i].state;
            }
            return null;
        }

        private static void RemoveTransitionsTo(AnimatorState from, AnimatorState target)
        {
            AnimatorStateTransition[] transitions = from.transitions;
            for (int i = transitions.Length - 1; i >= 0; i--)
            {
                if (transitions[i].destinationState == target)
                    from.RemoveTransition(transitions[i]);
            }
        }

        private static void RemoveAllTransitions(AnimatorState state)
        {
            AnimatorStateTransition[] transitions = state.transitions;
            for (int i = transitions.Length - 1; i >= 0; i--)
                state.RemoveTransition(transitions[i]);
        }
    }
}
