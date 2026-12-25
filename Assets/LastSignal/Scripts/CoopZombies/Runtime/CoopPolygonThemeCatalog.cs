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

    [Serializable]
    public struct PolygonViewModelMotionEntry
    {
        public string WeaponId;
        public ViewModelMotionProfile Profile;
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

        [Header("S-CHAR-01 First-Person ViewModel Arms (D-001 Indirection)")]
        public GameObject FirstPersonArmsPrefab;

        [Header("S-CHAR-03 Third-Person Humanoid Character (D-001 Indirection)")]
        public GameObject ThirdPersonSurvivorPrefab;

        [Header("S-CHAR-06 Third-Person URP Material Override (D-001)")]
        public Material ThirdPersonBodyMaterialOverride;

        [Header("S-CHAR-02 ViewModel Motion Profiles (D-001 Indirection)")]
        public ViewModelMotionProfile DefaultFirearmMotionProfile;
        public PolygonViewModelMotionEntry[] ViewModelMotionProfiles = Array.Empty<PolygonViewModelMotionEntry>();

        [Header("S-CHAR-09 Per-Weapon 1P & 3P Grip Calibration Catalog (D-001)")]
        public CoopWeaponGripCatalog WeaponGripCatalog;

        [Header("S-FEEL-01 Directional Damage Feedback")]
        public DamageFeedbackProfile DefaultDamageFeedbackProfile;

        [Header("S016 Tactical Equipment Prefabs (Optional Swap)")]
        public GameObject NoiseDecoyPrefab;

        [Header("S017 Lethal & Survival Prefabs (Optional Swap)")]
        public GameObject FragGrenadePrefab;
        public GameObject MolotovPrefab;
        public GameObject ArmorPlatePickupPrefab;

        [Header("S018 Power-Up Orb Prefabs (Optional Swap)")]
        public GameObject PowerUpMaxAmmoPrefab;
        public GameObject PowerUpDoubleSignalPrefab;
        public GameObject PowerUpInstaDismemberPrefab;
        public GameObject PowerUpCarpenterPrefab;
        public GameObject PowerUpPowerSurgePrefab;

        [Header("S019 Network Bootstrap & Entity Prefabs")]
        public GameObject NetworkBootstrapPrefab;
        public GameObject NetworkPlayerPrefab;
        public GameObject ArcBoltPrefab;

        [Header("Optional Custom / Mixamo Barricade Clip Overrides")]
        public AnimationClip TearBarricadeClipOverride;
        public AnimationClip VaultWindowClipOverride;

        [Header("Human Soldier Primary Player Animation Suite (Priority #1)")]
        public RuntimeAnimatorController PlayerSoldierAnimatorController;
        public RuntimeAnimatorController PlayerSoldierFemaleOverrideController;
        public GameObject PlayerSoldierBodyMalePrefab;
        public GameObject PlayerSoldierBodyFemalePrefab;

        [Header("S024 Remote Player 3P Visual Overrides")]
        public Material TeammateFlashlightConeMaterial;

        [Header("S031 Guided Relay Quest Assets (Optional Swap)")]
        public GameObject RelayNodePrefab;
        public Material RelaySkyBeamMaterial;
        public Material RelayRingMaterial;

        [Header("S032 Wave 15+ Exfil Siege & Pad Assets (Optional Swap)")]
        public Material ExfilPadRingMaterial;
        public Material ExfilBeaconMaterial;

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

        [Header("S032D Flipbook Muzzle Smoke Assets")]
        public Material MuzzleSmokePuffMaterial;
        public Material MuzzleSmokeWispMaterial;

        [Header("S041 Wonder Weapon 1 Assets (Optional Swap — D-001)")]
        public GameObject ArcDisruptorDropPrefab;
        public Material ArcDisruptorBeamMaterial;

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

        public GameObject GetArcDisruptorDropPrefab()
        {
            if (ArcDisruptorDropPrefab != null)
                return ArcDisruptorDropPrefab;
            return GetWeaponViewModel(new WeaponId(BalanceCatalog.ArcDisruptorWeaponId));
        }

        public GameObject GetFirstPersonArmsPrefab() => FirstPersonArmsPrefab;

        public GameObject GetThirdPersonSurvivorPrefab() => ThirdPersonSurvivorPrefab;

        public Material GetThirdPersonBodyMaterialOverride() => ThirdPersonBodyMaterialOverride;

        public CoopWeaponGripCatalog GetWeaponGripCatalog() => WeaponGripCatalog;

        public ViewModelMotionProfile GetViewModelMotionProfile(WeaponId weaponId)
        {
            if (ViewModelMotionProfiles != null)
            {
                for (int i = 0; i < ViewModelMotionProfiles.Length; i++)
                {
                    if (string.Equals(ViewModelMotionProfiles[i].WeaponId, weaponId.Value, StringComparison.OrdinalIgnoreCase)
                        && ViewModelMotionProfiles[i].Profile != null)
                    {
                        return ViewModelMotionProfiles[i].Profile;
                    }
                }
            }
            return DefaultFirearmMotionProfile;
        }

        public GameObject GetPlayerSoldierBodyPrefab(bool useFemaleVariant = false)
        {
            if (useFemaleVariant && PlayerSoldierBodyFemalePrefab != null)
                return PlayerSoldierBodyFemalePrefab;
            return PlayerSoldierBodyMalePrefab;
        }

        public RuntimeAnimatorController GetPlayerSoldierAnimatorController(bool useFemaleVariant = false)
        {
            if (useFemaleVariant && PlayerSoldierFemaleOverrideController != null)
                return PlayerSoldierFemaleOverrideController;
            return PlayerSoldierAnimatorController;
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

        public GameObject GetPowerUpPrefab(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.MaxAmmo: return PowerUpMaxAmmoPrefab;
                case PowerUpType.DoubleSignal: return PowerUpDoubleSignalPrefab;
                case PowerUpType.InstaDismember: return PowerUpInstaDismemberPrefab;
                case PowerUpType.Carpenter: return PowerUpCarpenterPrefab;
                case PowerUpType.PowerSurge: return PowerUpPowerSurgePrefab;
                default: return null;
            }
        }

        public static Color GetPowerUpColor(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.MaxAmmo: return new Color(0.20f, 0.68f, 1.00f, 1f);
                case PowerUpType.DoubleSignal: return new Color(0.98f, 0.76f, 0.16f, 1f);
                case PowerUpType.InstaDismember: return new Color(0.94f, 0.18f, 0.22f, 1f);
                case PowerUpType.Carpenter: return new Color(0.18f, 0.84f, 0.44f, 1f);
                case PowerUpType.PowerSurge: return new Color(0.58f, 0.36f, 0.98f, 1f);
                default: return Color.white;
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
                    _cachedUrpShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (_cachedUrpShader == null)
                    _cachedUrpShader = Shader.Find("Hidden/InternalErrorShader");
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
