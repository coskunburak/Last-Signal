using System.Collections.Generic;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Enforces S032A AudioImporter presets (Force To Mono, Decompress On Load, PCM/ADPCM, Normalize)
    /// on curated combat feedback WAV clips and rebinds CoopAudioCatalog.asset cleanly.
    /// </summary>
    public static class S032ACombatFeedbackAudioSetup
    {
        private const string CombatFeedbackFolder = "Assets/LastSignal/Audio/CombatFeedback";
        private const string CatalogAssetPath = "Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset";

        [MenuItem("Last Signal/Audio/S032A Reapply Combat Feedback Import & Catalog Bindings")]
        public static void ReapplyImportAndBindings()
        {
            string[] guids = AssetDatabase.FindAssets("S032A_ t:AudioClip", new[] { CombatFeedbackFolder });
            var body = new List<AudioClip>();
            var armor = new List<AudioClip>();
            var head = new List<AudioClip>();
            var killStd = new List<AudioClip>();
            var killHead = new List<AudioClip>();
            var multiKill = new List<AudioClip>();

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path))
                    continue;

                if (AssetImporter.GetAtPath(path) is AudioImporter importer)
                {
                    AudioClip clipPreview = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    bool useAdpcm = clipPreview != null && clipPreview.length > 0.30f;

                    AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                    settings.loadType = AudioClipLoadType.DecompressOnLoad;
                    settings.compressionFormat = useAdpcm ? AudioCompressionFormat.ADPCM : AudioCompressionFormat.PCM;
                    settings.preloadAudioData = true;

                    bool dirty = false;
                    if (!importer.forceToMono)
                    {
                        importer.forceToMono = true;
                        dirty = true;
                    }

                    if (importer.defaultSampleSettings.loadType != settings.loadType ||
                        importer.defaultSampleSettings.compressionFormat != settings.compressionFormat ||
                        importer.defaultSampleSettings.preloadAudioData != settings.preloadAudioData)
                    {
                        importer.defaultSampleSettings = settings;
                        dirty = true;
                    }

                    var serializedImporter = new SerializedObject(importer);
                    SerializedProperty normProp = serializedImporter.FindProperty("m_Normalize");
                    if (normProp != null && !normProp.boolValue)
                    {
                        normProp.boolValue = true;
                        serializedImporter.ApplyModifiedPropertiesWithoutUndo();
                        dirty = true;
                    }

                    if (dirty)
                    {
                        importer.SaveAndReimport();
                    }
                }

                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip == null)
                    continue;

                string name = clip.name;
                if (name.StartsWith("S032A_BodyTick_")) body.Add(clip);
                else if (name.StartsWith("S032A_ArmorClank_")) armor.Add(clip);
                else if (name.StartsWith("S032A_HeadshotCrack_")) head.Add(clip);
                else if (name.StartsWith("S032A_KillChirp_Std_")) killStd.Add(clip);
                else if (name.StartsWith("S032A_KillChirp_Head_")) killHead.Add(clip);
                else if (name.StartsWith("S032A_MultiKillAccent_")) multiKill.Add(clip);
            }

            CoopAudioCatalogAsset catalog = AssetDatabase.LoadAssetAtPath<CoopAudioCatalogAsset>(CatalogAssetPath);
            if (catalog != null)
            {
                Undo.RecordObject(catalog, "S032A Bind Combat Feedback Clips");
                if (body.Count > 0) catalog.BodyTickClips = SortByName(body);
                if (armor.Count > 0) catalog.ArmorClankClips = SortByName(armor);
                if (head.Count > 0) catalog.HeadshotCrackClips = SortByName(head);
                if (killStd.Count > 0) catalog.KillChirpStandardClips = SortByName(killStd);
                if (killHead.Count > 0) catalog.KillChirpHeadshotClips = SortByName(killHead);
                if (multiKill.Count > 0) catalog.MultiKillAccentClips = SortByName(multiKill);
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
            }

            Debug.Log($"[S032A] Configured {guids.Length} combat feedback clips and updated {CatalogAssetPath}.");
        }

        private static AudioClip[] SortByName(List<AudioClip> list)
        {
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list.ToArray();
        }
    }
}
