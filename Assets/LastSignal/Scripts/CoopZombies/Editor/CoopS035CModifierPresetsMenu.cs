using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEditor;
using UnityEngine;

namespace LastSignal.CoopZombies.Editor
{
    /// <summary>
    /// S035C Editor preset generator creating starter Perk and Pack-a-Punch modifier assets
    /// under Assets/LastSignal/Data/Modifiers/.
    /// </summary>
    public static class CoopS035CModifierPresetsMenu
    {
        public const string ModifiersDir = "Assets/LastSignal/Data/Modifiers";
        private const string MenuPath = "Last Signal/Coop Zombies/S035C Generate Starter Modifier Presets";

        [MenuItem(MenuPath)]
        public static void GenerateStarterPresets()
        {
            EnsureFolderChain();

            CreateOrUpdatePreset(
                "Perk_Vitals.asset",
                "perk_vitals",
                "Vitals Surge",
                CoopModifierCategory.Perk,
                2500,
                new List<ICoopGameplayEffectModule>
                {
                    new StatBoostModule(StatModifierTarget.MaxHealth, 0.50f),
                    new VampiricKillHealModule(10f, 5f, 0.50f)
                });

            CreateOrUpdatePreset(
                "Perk_SpeedReload.asset",
                "perk_speed_reload",
                "Speed Reload",
                CoopModifierCategory.Perk,
                3000,
                new List<ICoopGameplayEffectModule>
                {
                    new StatBoostModule(StatModifierTarget.ReloadSpeed, 0.50f),
                    new StatBoostModule(StatModifierTarget.MoveSpeed, 0.10f)
                });

            CreateOrUpdatePreset(
                "PaP_ChainShock.asset",
                "pap_chain_shock",
                "Pack-a-Punch: Chain Shock",
                CoopModifierCategory.PackAPunchAmmoMod,
                2000,
                new List<ICoopGameplayEffectModule>
                {
                    new ChainShockArcModule(85f, 6.0f, 3, 1.0f),
                    new StatBoostModule(StatModifierTarget.FireRate, 0.15f)
                });

            CreateOrUpdatePreset(
                "PaP_Incendiary.asset",
                "pap_incendiary",
                "Pack-a-Punch: Incendiary",
                CoopModifierCategory.PackAPunchAmmoMod,
                2000,
                new List<ICoopGameplayEffectModule>
                {
                    new IncendiaryBurnModule(28f, 4.0f, 2.75f, 2),
                    new ArmorPiercingModule(0.50f, 0.25f, false)
                });

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[S035C] Generated 4 starter CoopGameplayModifierAsset presets in {ModifiersDir}.");
        }

        private static void CreateOrUpdatePreset(
            string fileName,
            string modifierId,
            string displayName,
            CoopModifierCategory category,
            int pointCost,
            List<ICoopGameplayEffectModule> modules)
        {
            string assetPath = $"{ModifiersDir}/{fileName}";
            CoopGameplayModifierAsset asset = AssetDatabase.LoadAssetAtPath<CoopGameplayModifierAsset>(assetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CoopGameplayModifierAsset>();
                AssetDatabase.CreateAsset(asset, assetPath);
            }

            asset.ConfigureMetadata(modifierId, displayName, category, pointCost);
            asset.SetModules(modules);
            EditorUtility.SetDirty(asset);
        }

        private static void EnsureFolderChain()
        {
            EnsureSubFolder("Assets", "LastSignal");
            EnsureSubFolder("Assets/LastSignal", "Data");
            EnsureSubFolder("Assets/LastSignal/Data", "Modifiers");
        }

        private static void EnsureSubFolder(string parent, string child)
        {
            string combined = $"{parent}/{child}";
            if (!AssetDatabase.IsValidFolder(combined))
                AssetDatabase.CreateFolder(parent, child);
        }
    }
}
