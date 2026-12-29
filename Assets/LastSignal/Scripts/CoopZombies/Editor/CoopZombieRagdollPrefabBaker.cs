using System.Collections.Generic;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// Deterministic EditTime baker that installs the 11-bone Synty/Humanoid PhysX ragdoll rig
    /// + <see cref="CoopRegionalRagdollController"/> onto every zombie prefab in LastSignal.
    /// </summary>
    public static class CoopZombieRagdollPrefabBaker
    {
        private const string ZombiePrefabSearchRoot = "Assets/LastSignal/Prefabs";

        [MenuItem("Tools/LastSignal/BakeZombieRagdollPrefabs")]
        public static void BakeAllZombiePrefabsMenu()
        {
            int bakedCount = BakeAllZombiePrefabs(out int scannedCount);
            Debug.Log($"[CoopZombieRagdollPrefabBaker] Scanned {scannedCount} zombie prefabs, baked/updated {bakedCount} ragdoll rigs.");
        }

        public static int BakeAllZombiePrefabs(out int scannedCount)
        {
            scannedCount = 0;
            int bakedCount = 0;

            string[] searchFolders = AssetDatabase.IsValidFolder(ZombiePrefabSearchRoot)
                ? new[] { ZombiePrefabSearchRoot }
                : new[] { "Assets/LastSignal" };

            string[] guids = AssetDatabase.FindAssets("t:Prefab", searchFolders);
            var processedPaths = new HashSet<string>();

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path) || !processedPaths.Add(path))
                    continue;

                if (!path.Contains("Zombie"))
                    continue;

                GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (asset == null || asset.GetComponent<CoopZombieAgent>() == null)
                    continue;

                scannedCount++;

                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    bool modified = false;
                    if (root.GetComponent<CoopRegionalRagdollController>() == null)
                    {
                        root.AddComponent<CoopRegionalRagdollController>();
                        modified = true;
                    }

                    if (CoopZombieRagdollBuilder.EnsureRagdollRig(root, out bool rigModified, forceReconfigure: true))
                        modified |= rigModified;

                    CoopRegionalRagdollController ragdoll = root.GetComponent<CoopRegionalRagdollController>();
                    if (ragdoll != null)
                        ragdoll.CacheRagdollRig();

                    if (modified)
                    {
                        PrefabUtility.SaveAsPrefabAsset(root, path);
                        bakedCount++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(root);
                }
            }

            if (bakedCount > 0)
                AssetDatabase.SaveAssets();

            return bakedCount;
        }
    }
}
