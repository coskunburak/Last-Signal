using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    [Serializable]
    public struct PolygonWeaponViewEntry
    {
        public string WeaponId;
        public GameObject Prefab;
    }

    /// <summary>
    /// Low-Poly POLYGON art-direction catalog (D-001 Locked: Path A).
    /// Allows zero-code drag-and-drop swapping from built-in low-poly proxies to Synty POLYGON Apocalypse/War/City prefabs.
    /// </summary>
    [CreateAssetMenu(menuName = "Last Signal/Coop Zombies/POLYGON Theme Catalog", fileName = "CoopPolygonThemeCatalog")]
    public sealed class CoopPolygonThemeCatalog : ScriptableObject
    {
        [Header("Zombie Archetype Prefabs (Optional Synty POLYGON Swap)")]
        public GameObject ShamblerPrefab;
        public GameObject RunnerPrefab;
        public GameObject HowlerPrefab;
        public GameObject ArmoredRiotPrefab;
        public GameObject StalkerPrefab;
        public GameObject SignalHuskPrefab;

        [Header("Arena Prop Prefabs (Optional Synty POLYGON Swap)")]
        public GameObject BarricadePlankPrefab;
        public GameObject SupplyBoxPrefab;
        public GameObject PowerGeneratorPrefab;
        public GameObject OverclockBenchPrefab;
        public GameObject PerkMachinePrefab;
        public GameObject WallBuyFramePrefab;
        public GameObject ExfilRadioPrefab;

        [Header("Weapon ViewModel Prefabs (Optional Low-Poly Swap)")]
        public PolygonWeaponViewEntry[] WeaponViewModels = Array.Empty<PolygonWeaponViewEntry>();

        [Header("S016 Tactical Equipment Prefabs (Optional Swap)")]
        public GameObject NoiseDecoyPrefab;

        [Header("Optional Custom / Mixamo Barricade Clip Overrides")]
        public AnimationClip TearBarricadeClipOverride;
        public AnimationClip VaultWindowClipOverride;

        [Header("Cold Tactical Low-Poly Palette (D-001 / REQ-ART-002)")]
        public Color GroundColor = new Color(0.145f, 0.169f, 0.184f, 1f);
        public Color ConcreteColor = new Color(0.247f, 0.275f, 0.294f, 1f);
        public Color StructureDarkColor = new Color(0.180f, 0.200f, 0.220f, 1f);
        public Color WoodPlankColor = new Color(0.420f, 0.290f, 0.180f, 1f);
        public Color MetalAccentColor = new Color(0.275f, 0.305f, 0.325f, 1f);
        public Color EmergencyAmberColor = new Color(0.851f, 0.608f, 0.149f, 1f);
        public Color PowerActiveCyanColor = new Color(0.220f, 0.741f, 0.973f, 1f);
        public Color OverclockMagentaColor = new Color(0.753f, 0.267f, 0.898f, 1f);
        public Color ExfilGreenColor = new Color(0.180f, 0.780f, 0.440f, 1f);

        [Header("S012 Zero-Alloc VFX Assets (Optional Theme Swap)")]
        public GameObject BloodImpactVfxPrefab;
        public Material BloodDecalMaterial;
        public Material TracerMaterial;
        public Material SparkMaterial;
        public Material MuzzleFlashMaterial;
        public Material CasingBrassMaterial;
        public Material ReducedGoreDustMaterial;

        private Shader _cachedUrpShader;
        private Shader _cachedUrpUnlitShader;

        public GameObject GetZombiePrefab(ZombieArchetype archetype)
        {
            switch (archetype)
            {
                case ZombieArchetype.Runner: return RunnerPrefab != null ? RunnerPrefab : ShamblerPrefab;
                case ZombieArchetype.Howler: return HowlerPrefab != null ? HowlerPrefab : ShamblerPrefab;
                case ZombieArchetype.ArmoredRiot: return ArmoredRiotPrefab != null ? ArmoredRiotPrefab : ShamblerPrefab;
                case ZombieArchetype.Stalker: return StalkerPrefab != null ? StalkerPrefab : ShamblerPrefab;
                case ZombieArchetype.SignalHusk: return SignalHuskPrefab != null ? SignalHuskPrefab : ShamblerPrefab;
                default: return ShamblerPrefab;
            }
        }

        public GameObject GetWeaponViewModel(WeaponId weaponId)
        {
            if (WeaponViewModels == null) return null;
            for (int i = 0; i < WeaponViewModels.Length; i++)
            {
                if (string.Equals(WeaponViewModels[i].WeaponId, weaponId.Value, StringComparison.OrdinalIgnoreCase))
                    return WeaponViewModels[i].Prefab;
            }
            return null;
        }

        public Color GetZombieColor(ZombieArchetype archetype)
        {
            switch (archetype)
            {
                case ZombieArchetype.Runner: return new Color(0.52f, 0.24f, 0.22f, 1f);
                case ZombieArchetype.Howler: return new Color(0.68f, 0.52f, 0.18f, 1f);
                case ZombieArchetype.ArmoredRiot: return new Color(0.24f, 0.30f, 0.38f, 1f);
                case ZombieArchetype.Stalker: return new Color(0.18f, 0.20f, 0.24f, 1f);
                case ZombieArchetype.SignalHusk: return new Color(0.58f, 0.14f, 0.32f, 1f);
                default: return new Color(0.32f, 0.42f, 0.34f, 1f);
            }
        }

        public static Color GetPerkColor(PerkType perk)
        {
            switch (perk)
            {
                case PerkType.VanguardRig: return new Color(0.84f, 0.20f, 0.22f, 1f);
                case PerkType.QuickHands: return new Color(0.18f, 0.72f, 0.42f, 1f);
                case PerkType.FieldMedic: return new Color(0.22f, 0.66f, 0.92f, 1f);
                case PerkType.Overdrive: return new Color(0.95f, 0.78f, 0.18f, 1f);
                case PerkType.HollowPoint: return new Color(0.88f, 0.42f, 0.14f, 1f);
                case PerkType.DeadEye: return new Color(0.68f, 0.30f, 0.88f, 1f);
                default: return Color.gray;
            }
        }

        public Material CreateRuntimeLitMaterial(Color baseColor, float smoothness = 0.18f, Color? emission = null)
        {
            if (_cachedUrpShader == null)
            {
                _cachedUrpShader = Shader.Find("Universal Render Pipeline/Lit");
                if (_cachedUrpShader == null && GraphicsSettings.currentRenderPipeline != null)
                    _cachedUrpShader = GraphicsSettings.currentRenderPipeline.defaultShader;
                if (_cachedUrpShader == null)
                    _cachedUrpShader = Shader.Find("Standard");
            }

            var mat = new Material(_cachedUrpShader);
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            return mat;
        }

        public Material CreateRuntimeUnlitMaterial(Color baseColor)
        {
            if (_cachedUrpUnlitShader == null)
                _cachedUrpUnlitShader = Shader.Find("Universal Render Pipeline/Unlit");

            if (_cachedUrpUnlitShader == null)
                return CreateRuntimeLitMaterial(baseColor, 0.1f);

            var mat = new Material(_cachedUrpUnlitShader);
            mat.SetColor("_BaseColor", baseColor);
            return mat;
        }
    }
}
