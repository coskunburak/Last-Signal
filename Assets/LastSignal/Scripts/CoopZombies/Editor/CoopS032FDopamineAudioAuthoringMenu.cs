using System;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Enforces ForceToMono and DecompressOnLoad on S032F Sonniss SP tick and Power-Up stinger clips.
    /// </summary>
    public sealed class CoopS032FDopamineAudioPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessAudio()
        {
            if (assetPath.StartsWith(CoopS032FDopamineAudioAuthoringMenu.UiAudioDir, StringComparison.OrdinalIgnoreCase)
                || assetPath.StartsWith(CoopS032FDopamineAudioAuthoringMenu.PowerUpAudioDir, StringComparison.OrdinalIgnoreCase))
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
    /// S032F Editor authoring menu:
    /// Configures importers and binds Sonniss SP register-tick and Power-Up stinger clips onto CoopAudioCatalog.asset.
    /// </summary>
    public static class CoopS032FDopamineAudioAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/8. Wire S032F Dopamine SP Tick & Power-Up Stinger Audio";
        public const string AudioCatalogPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";
        public const string UiAudioDir = "Assets/LastSignal/Audio/CombatFeedback/UI/";
        public const string PowerUpAudioDir = "Assets/LastSignal/Audio/CombatFeedback/PowerUps/";

        private static readonly string[] SpTickPaths =
        {
            UiAudioDir + "S032F_SpTick_01.wav",
            UiAudioDir + "S032F_SpTick_02.wav",
            UiAudioDir + "S032F_SpTick_03.wav",
        };

        private static readonly string[] BassStingerPaths =
        {
            PowerUpAudioDir + "S032F_PowerUp_BassStinger_01.wav",
            PowerUpAudioDir + "S032F_PowerUp_BassStinger_02.wav",
        };

        private static readonly string[] MagRackPaths =
        {
            PowerUpAudioDir + "S032F_PowerUp_MagRackSnap_01.wav",
        };

        private static readonly string[] ExpiredPaths =
        {
            PowerUpAudioDir + "S032F_PowerUp_Expire_01.wav",
            PowerUpAudioDir + "S032F_PowerUp_Expire_02.wav",
        };

        [MenuItem(MenuPath)]
        public static void BuildAndWireS032FAudioAssets()
        {
            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(AudioCatalogPath);
            if (catalog == null)
            {
                Debug.LogWarning($"[S032F] CoopAudioCatalogAsset not found at {AudioCatalogPath}");
                return;
            }

            catalog.SpRegisterTickClips = LoadAndConfigureClips(SpTickPaths);
            catalog.SpTickGain = 0.28f;
            catalog.PowerUpBassStingerClips = LoadAndConfigureClips(BassStingerPaths);
            catalog.MaxAmmoMagRackClips = LoadAndConfigureClips(MagRackPaths);
            catalog.PowerUpExpiredClips = LoadAndConfigureClips(ExpiredPaths);

            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[S032F] Wired Sonniss SP register-tick, Power-Up bass stinger, MaxAmmo mag-rack, and expiry clips into CoopAudioCatalog.asset.");
        }

        private static AudioClip[] LoadAndConfigureClips(string[] paths)
        {
            var clips = new AudioClip[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                if (AssetImporter.GetAtPath(paths[i]) is AudioImporter importer)
                {
                    if (CoopS032FDopamineAudioPostprocessor.ConfigureAudioImporter(importer))
                        importer.SaveAndReimport();
                }

                clips[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[i]);
                if (clips[i] == null)
                    Debug.LogWarning($"[S032F] Audio clip not found at {paths[i]}");
            }
            return clips;
        }
    }
}
