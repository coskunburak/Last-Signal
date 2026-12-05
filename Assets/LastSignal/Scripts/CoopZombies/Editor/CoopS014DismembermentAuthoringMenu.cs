using LastSignal.CoopZombies.Bridge;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S014 Editor Authoring & Validation Menu:
    /// Rebuilds all 6 PF_Zombie_* prefabs with 6-zone anatomical hitboxes + ZombieDismemberment
    /// + CoopDismembermentBridge, registers them in CoopPolygonThemeCatalog.asset, and validates
    /// components, hitboxes, SignalHusk BossNodule, and URP/Lit materials.
    /// </summary>
    public static class CoopS014DismembermentAuthoringMenu
    {
        private const string MenuPath = "Last Signal/Coop Zombies/7. Build S014 Dismemberment Hitboxes & Prefabs";
        private const string ThemeCatalogPath = "Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset";

        private static readonly string[] RequiredHitboxNames =
        {
            "Hitbox_Head",
            "Hitbox_Torso",
            "Hitbox_LeftArm",
            "Hitbox_RightArm",
            "Hitbox_LeftLeg",
            "Hitbox_RightLeg"
        };

        [MenuItem(MenuPath)]
        public static void BuildAndValidateS014DismembermentPrefabs()
        {
            CoopS013ZombieAuthoringMenu.BuildZombiePrefabsAndRegisterCatalog();

            CoopPolygonThemeCatalog catalog = AssetDatabase.LoadAssetAtPath<CoopPolygonThemeCatalog>(ThemeCatalogPath);
            if (catalog == null)
            {
                Debug.LogError($"[CoopZombies][S014] Theme catalog not found at {ThemeCatalogPath}.");
                return;
            }

            int errorCount = 0;
            ValidatePrefab(ZombieArchetype.Shambler, catalog.ShamblerPrefab, ref errorCount);
            ValidatePrefab(ZombieArchetype.Runner, catalog.RunnerPrefab, ref errorCount);
            ValidatePrefab(ZombieArchetype.Howler, catalog.HowlerPrefab, ref errorCount);
            ValidatePrefab(ZombieArchetype.ArmoredRiot, catalog.ArmoredRiotPrefab, ref errorCount);
            ValidatePrefab(ZombieArchetype.Stalker, catalog.StalkerPrefab, ref errorCount);
            ValidatePrefab(ZombieArchetype.SignalHusk, catalog.SignalHuskPrefab, ref errorCount);

            if (errorCount == 0)
            {
                Debug.Log("[CoopZombies][S014] Validated all 6 PF_Zombie_* prefabs: 6 anatomical hitboxes (+BossNodule on SignalHusk), ZombieDismemberment, CoopDismembermentBridge, ZombieRuntimeAdapter, CoopZombieAgent, and URP/Lit materials.");
            }
            else
            {
                Debug.LogError($"[CoopZombies][S014] Validation finished with {errorCount} error(s).");
            }
        }

        private static void ValidatePrefab(ZombieArchetype archetype, GameObject prefab, ref int errorCount)
        {
            if (prefab == null)
            {
                Debug.LogError($"[CoopZombies][S014] Missing prefab for {archetype} in CoopPolygonThemeCatalog.");
                errorCount++;
                return;
            }

            if (prefab.GetComponent<CoopZombieAgent>() == null)
            {
                Debug.LogError($"[CoopZombies][S014] {prefab.name} missing CoopZombieAgent.");
                errorCount++;
            }
            if (prefab.GetComponent<ZombieRuntimeAdapter>() == null)
            {
                Debug.LogError($"[CoopZombies][S014] {prefab.name} missing ZombieRuntimeAdapter.");
                errorCount++;
            }
            if (prefab.GetComponent<ZombieDismemberment>() == null)
            {
                Debug.LogError($"[CoopZombies][S014] {prefab.name} missing ZombieDismemberment.");
                errorCount++;
            }
            if (prefab.GetComponent<CoopDismembermentBridge>() == null)
            {
                Debug.LogError($"[CoopZombies][S014] {prefab.name} missing CoopDismembermentBridge.");
                errorCount++;
            }

            for (int i = 0; i < RequiredHitboxNames.Length; i++)
            {
                ValidateHitboxChild(prefab, RequiredHitboxNames[i], ref errorCount);
            }

            if (archetype == ZombieArchetype.SignalHusk)
                ValidateHitboxChild(prefab, "Hitbox_BossNodule", ref errorCount);

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            bool hasUrpLit = false;
            for (int i = 0; i < renderers.Length; i++)
            {
                Material[] mats = renderers[i].sharedMaterials;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat == null || mat.shader == null)
                    {
                        Debug.LogError($"[CoopZombies][S014] {prefab.name} has null material/shader on {renderers[i].name}.");
                        errorCount++;
                        continue;
                    }
                    if (mat.shader.name == "Standard")
                    {
                        Debug.LogError($"[CoopZombies][S014] {prefab.name} uses forbidden Standard shader on {renderers[i].name}.");
                        errorCount++;
                    }
                    else if (mat.shader.name == "Universal Render Pipeline/Lit")
                    {
                        hasUrpLit = true;
                    }
                }
            }

            if (!hasUrpLit)
            {
                Debug.LogError($"[CoopZombies][S014] {prefab.name} does not have any Universal Render Pipeline/Lit material.");
                errorCount++;
            }
        }

        private static void ValidateHitboxChild(GameObject prefab, string childName, ref int errorCount)
        {
            Transform child = prefab.transform.Find(childName);
            if (child == null)
            {
                Debug.LogError($"[CoopZombies][S014] {prefab.name} missing hitbox child {childName}.");
                errorCount++;
                return;
            }

            if (child.GetComponent<CoopZombieHitbox>() == null || child.GetComponent<Collider>() == null)
            {
                Debug.LogError($"[CoopZombies][S014] {prefab.name}/{childName} missing CoopZombieHitbox or Collider.");
                errorCount++;
            }
        }
    }
}
