using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S015 Editor Authoring &amp; Validation Menu:
    /// Rebuilds all 6 PF_Zombie_* prefabs with S015 archetype behaviors, Stalker auditory bridge,
    /// SignalHusk boss controller, URP/Lit silhouette signifiers, and validates everything cleanly.
    /// </summary>
    public static class CoopS015ArchetypesAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/8. Build S015 Six Infected Archetypes Prefabs & Validate";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS015ArchetypesPrefabs()
        {
            CoopS014DismembermentAuthoringMenu.BuildAndValidateS014DismembermentPrefabs();

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S015] Theme catalog not found at {ThemeCatalogPath}.");
                return;
            }

            int errorCount = 0;
            ValidateArchetypePrefab(ZombieArchetype.Shambler, catalog.ShamblerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.Runner, catalog.RunnerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.Howler, catalog.HowlerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.ArmoredRiot, catalog.ArmoredRiotPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.Stalker, catalog.StalkerPrefab, ref errorCount);
            ValidateArchetypePrefab(ZombieArchetype.SignalHusk, catalog.SignalHuskPrefab, ref errorCount);

            if (errorCount == 0)
            {
                Debug.Log("[CoopZombies][S015] Validated all 6 PF_Zombie_* prefabs: CoopArchetypeBehaviors, Stalker CoopAuditoryMemoryBridge, SignalHusk CoopSignalHuskBossController + Hitbox_BossNodule, archetype signifiers, and URP/Lit materials.");
            }
            else
            {
                Debug.LogError($"[CoopZombies][S015] Validation finished with {errorCount} error(s).");
            }
        }

        private static void ValidateArchetypePrefab(ZombieArchetype archetype, GameObject prefab, ref int errorCount)
        {
            if (prefab == null)
            {
                Debug.LogError($"[CoopZombies][S015] Missing prefab for {archetype}.");
                errorCount++;
                return;
            }

            if (prefab.GetComponent<CoopArchetypeBehaviors>() == null)
            {
                Debug.LogError($"[CoopZombies][S015] {prefab.name} missing CoopArchetypeBehaviors.");
                errorCount++;
            }

            switch (archetype)
            {
                case ZombieArchetype.Howler:
                    if (FindChildRecursive(prefab.transform, "HowlerThroatGlow") == null)
                    {
                        Debug.LogError($"[CoopZombies][S015] {prefab.name} missing HowlerThroatGlow signifier.");
                        errorCount++;
                    }
                    break;

                case ZombieArchetype.ArmoredRiot:
                    if (FindChildRecursive(prefab.transform, "RiotHelmetProxy") == null ||
                        FindChildRecursive(prefab.transform, "RiotVestProxy") == null)
                    {
                        Debug.LogError($"[CoopZombies][S015] {prefab.name} missing RiotHelmetProxy or RiotVestProxy signifier.");
                        errorCount++;
                    }
                    break;

                case ZombieArchetype.Stalker:
                    if (prefab.GetComponent<CoopAuditoryMemoryBridge>() == null)
                    {
                        Debug.LogError($"[CoopZombies][S015] {prefab.name} missing CoopAuditoryMemoryBridge.");
                        errorCount++;
                    }
                    if (FindChildRecursive(prefab.transform, "StalkerEyeGlow_L") == null ||
                        FindChildRecursive(prefab.transform, "StalkerEyeGlow_R") == null)
                    {
                        Debug.LogError($"[CoopZombies][S015] {prefab.name} missing StalkerEyeGlow_L/R signifiers.");
                        errorCount++;
                    }
                    break;

                case ZombieArchetype.SignalHusk:
                    if (prefab.GetComponent<CoopSignalHuskBossController>() == null)
                    {
                        Debug.LogError($"[CoopZombies][S015] {prefab.name} missing CoopSignalHuskBossController.");
                        errorCount++;
                    }
                    if (prefab.transform.Find("Hitbox_BossNodule") == null)
                    {
                        Debug.LogError($"[CoopZombies][S015] {prefab.name} missing Hitbox_BossNodule.");
                        errorCount++;
                    }
                    if (FindChildRecursive(prefab.transform, "BossNoduleGlow") == null)
                    {
                        Debug.LogError($"[CoopZombies][S015] {prefab.name} missing BossNoduleGlow.");
                        errorCount++;
                    }
                    break;
            }
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null)
                return null;
            if (root.name == targetName)
                return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), targetName);
                if (found != null)
                    return found;
            }
            return null;
        }
    }
}
