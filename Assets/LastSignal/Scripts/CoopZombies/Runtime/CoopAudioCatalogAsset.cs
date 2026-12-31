using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Audio;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S011 Priority Audio catalog mapping mixer bus groups, 7 Co-op Zombies weapons,
    /// 4-tier hitmarkers, melee foley, Tier 1 ThreatCritical cues, and surface footsteps.
    /// Zero steady-state allocations on all lookup helpers.
    /// </summary>
    [CreateAssetMenu(menuName = "Last Signal/Coop Zombies/Priority Audio Catalog", fileName = "CoopAudioCatalog")]
    public sealed class CoopAudioCatalogAsset : ScriptableObject
    {
        [Serializable]
        public struct WeaponAudioProfile
        {
            public string WeaponId;
            public float BasePitch;
            public AudioClip[] FirePunchClips;
            public AudioClip[] FireTailClips;
            public AudioClip[] ReloadStartClips;
            public AudioClip[] ReloadMagOutClips;
            public AudioClip[] ReloadMagInClips;
            public AudioClip[] ReloadChamberClips;
            public AudioClip[] EquipClips;
            public AudioClip[] DryFireClips;
        }

        [Header("Mixer & 5-Tier Bus Groups")]
        public AudioMixer MasterMixer;
        public AudioMixerGroup ThreatCriticalGroup;
        public AudioMixerGroup CombatFeedbackGroup;
        public AudioMixerGroup WeaponsPlayerGroup;
        public AudioMixerGroup StationsVoGroup;
        public AudioMixerGroup AmbienceFoleyGroup;

        [Header("Weapons")]
        public WeaponAudioProfile[] Weapons = Array.Empty<WeaponAudioProfile>();

        [Header("4-Tier Hitmarker Audio")]
        public AudioClip[] HitBodyClips = Array.Empty<AudioClip>();
        public AudioClip[] HitArmorClips = Array.Empty<AudioClip>();
        public AudioClip[] HitCriticalClips = Array.Empty<AudioClip>();
        public AudioClip[] HitKillClips = Array.Empty<AudioClip>();

        [Header("S032A Iconic Hitmarker & Kill Chirp Audio")]
        public AudioClip[] BodyTickClips = Array.Empty<AudioClip>();
        public AudioClip[] ArmorClankClips = Array.Empty<AudioClip>();
        public AudioClip[] HeadshotCrackClips = Array.Empty<AudioClip>();
        public AudioClip[] KillChirpStandardClips = Array.Empty<AudioClip>();
        public AudioClip[] KillChirpHeadshotClips = Array.Empty<AudioClip>();
        public AudioClip[] MultiKillAccentClips = Array.Empty<AudioClip>();
        [Range(0.25f, 1.5f)] public float BodyTickGain = 0.85f;
        [Range(0.25f, 1.5f)] public float ArmorClankGain = 0.90f;
        [Range(0.25f, 1.5f)] public float HeadshotCrackGain = 1.0f;
        [Range(0.5f, 1.5f)] public float KillChirpGain = 1.15f;
        [Range(0.25f, 1.5f)] public float MultiKillAccentGain = 0.78f;

        [Header("Quick-Melee Audio")]
        public AudioClip[] MeleeSwingClips = Array.Empty<AudioClip>();
        public AudioClip[] MeleeImpactClips = Array.Empty<AudioClip>();
        public AudioClip[] MeleeKillClips = Array.Empty<AudioClip>();

        [Header("S032C Spatial Flesh & Bone Impact Foley (3D)")]
        public AudioClip[] SpatialFleshImpactClips = Array.Empty<AudioClip>();
        public AudioClip[] SpatialBoneCrackClips = Array.Empty<AudioClip>();
        public AudioClip[] SpatialSkullPopClips = Array.Empty<AudioClip>();

        [Header("S032D Brass Casing Floor-Bounce Foley (Tier 5)")]
        public AudioClip[] CasingBounceClips = Array.Empty<AudioClip>();

        [Header("Threat Critical (Tier 1)")]
        public AudioClip[] HowlerScreamClips = Array.Empty<AudioClip>();
        public AudioClip[] SignalHuskRoarClips = Array.Empty<AudioClip>();
        public AudioClip[] RunnerBreathClips = Array.Empty<AudioClip>();
        public AudioClip[] TeammateDownedClips = Array.Empty<AudioClip>();

        [Header("Surface Footsteps (Tier 5)")]
        public AudioClip[] DefaultFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] AsphaltFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] ConcreteFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] WoodFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] MetalFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] DirtFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] GrassFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] GravelFootstepClips = Array.Empty<AudioClip>();

        [Header("S032E Running Slide Foley (Tier 5)")]
        public AudioClip[] SlideStartClips = Array.Empty<AudioClip>();
        public AudioClip[] SlideScrapeClips = Array.Empty<AudioClip>();

        [Header("Night Ambience & Tension Loops")]
        public AudioClip[] NightAmbienceLoops = Array.Empty<AudioClip>();
        public AudioClip[] TensionMusicLoops = Array.Empty<AudioClip>();

        [Header("Zombie Audio")]
        public AudioClip[] ZombieIdleClips = Array.Empty<AudioClip>();
        public AudioClip[] ZombieAttackClips = Array.Empty<AudioClip>();
        public AudioClip[] ZombieHurtClips = Array.Empty<AudioClip>();
        public AudioClip[] ZombieDeathClips = Array.Empty<AudioClip>();
        public AudioClip[] ZombieBarricadeTearClips = Array.Empty<AudioClip>();
        public AudioClip[] ZombieFootstepClips = Array.Empty<AudioClip>();
        public AudioClip[] ZombieCrawlClips = Array.Empty<AudioClip>();

        [Header("Stations & World Interaction Audio (Tier 4)")]
        public AudioClip[] StationPurchaseClips = Array.Empty<AudioClip>();
        public AudioClip[] PowerGridOnlineClips = Array.Empty<AudioClip>();
        public AudioClip[] DoorUnlockClips = Array.Empty<AudioClip>();
        public AudioClip[] BarricadeRepairClips = Array.Empty<AudioClip>();
        public AudioClip[] BarricadeSlamClips = Array.Empty<AudioClip>();
        public AudioClip[] BarricadeSlideClips = Array.Empty<AudioClip>();
        public AudioClip[] BarricadeNailClackClips = Array.Empty<AudioClip>();

        [Header("S016 Noise Decoy Audio")]
        public AudioClip[] NoiseDecoyPinPullClips = Array.Empty<AudioClip>();
        public AudioClip[] NoiseDecoyImpactClips = Array.Empty<AudioClip>();
        public AudioClip[] NoiseDecoyBeepClips = Array.Empty<AudioClip>();
        public AudioClip[] NoiseDecoyDetonationClips = Array.Empty<AudioClip>();

        [Header("S017 Stations, Perks, Overclock, Ammo Mods & Survival Audio")]
        public AudioClip[] PerkDrinkClips = Array.Empty<AudioClip>();
        public AudioClip[] OverclockUpgradeClips = Array.Empty<AudioClip>();
        public AudioClip[] AmmoModIncendiaryClips = Array.Empty<AudioClip>();
        public AudioClip[] AmmoModCryoClips = Array.Empty<AudioClip>();
        public AudioClip[] AmmoModArcClips = Array.Empty<AudioClip>();
        public AudioClip[] AmmoModArmorShredClips = Array.Empty<AudioClip>();
        public AudioClip[] ArmorBreakClips = Array.Empty<AudioClip>();
        public AudioClip[] ArmorPlatePickupClips = Array.Empty<AudioClip>();
        public AudioClip[] BandageApplyClips = Array.Empty<AudioClip>();
        public AudioClip[] BandageCompleteClips = Array.Empty<AudioClip>();
        public AudioClip[] MolotovShatterClips = Array.Empty<AudioClip>();
        public AudioClip[] ReviveCompleteClips = Array.Empty<AudioClip>();

        [Header("S018 Mystery Supply Box, Power-Ups & Arena Trap Audio")]
        public AudioClip[] SupplyBoxRollClips = Array.Empty<AudioClip>();
        public AudioClip[] SupplyBoxClaimClips = Array.Empty<AudioClip>();
        public AudioClip[] SupplyBoxRelocateClips = Array.Empty<AudioClip>();
        public AudioClip[] PowerUpMaxAmmoClips = Array.Empty<AudioClip>();
        public AudioClip[] PowerUpDoubleSignalClips = Array.Empty<AudioClip>();
        public AudioClip[] PowerUpInstaDismemberClips = Array.Empty<AudioClip>();
        public AudioClip[] PowerUpCarpenterClips = Array.Empty<AudioClip>();
        public AudioClip[] PowerUpPowerSurgeClips = Array.Empty<AudioClip>();
        public AudioClip[] ElectricTrapClips = Array.Empty<AudioClip>();

        [Header("F3-S05 Surface Bullet Impact Audio (Tier 5)")]
        public AudioClip[] ImpactConcreteClips = Array.Empty<AudioClip>();
        public AudioClip[] ImpactMetalClips = Array.Empty<AudioClip>();
        public AudioClip[] ImpactWoodClips = Array.Empty<AudioClip>();
        public AudioClip[] ImpactGlassClips = Array.Empty<AudioClip>();
        public AudioClip[] ImpactDirtClips = Array.Empty<AudioClip>();
        public AudioClip[] ImpactRicochetClips = Array.Empty<AudioClip>();
        public AudioClip[] ImpactGenericClips = Array.Empty<AudioClip>();

        [Header("S032F Dopamine SP Tick & Power-Up Stingers")]
        public AudioClip[] SpRegisterTickClips = Array.Empty<AudioClip>();
        [Range(0.05f, 1.0f)] public float SpTickGain = 0.28f;
        public AudioClip[] PowerUpBassStingerClips = Array.Empty<AudioClip>();
        public AudioClip[] MaxAmmoMagRackClips = Array.Empty<AudioClip>();
        public AudioClip[] PowerUpExpiredClips = Array.Empty<AudioClip>();

        public bool TryGetWeaponProfile(WeaponId weaponId, out WeaponAudioProfile profile)
        {
            return TryGetWeaponProfile(weaponId.Value, out profile);
        }

        public bool TryGetWeaponProfile(string weaponId, out WeaponAudioProfile profile)
        {
            if (Weapons != null && !string.IsNullOrEmpty(weaponId))
            {
                for (int i = 0; i < Weapons.Length; i++)
                {
                    if (string.Equals(Weapons[i].WeaponId, weaponId, StringComparison.Ordinal))
                    {
                        profile = Weapons[i];
                        return true;
                    }
                }
            }

            profile = default;
            return false;
        }

        public AudioMixerGroup GetGroupForTier(AudioPriorityTier tier)
        {
            switch (tier)
            {
                case AudioPriorityTier.ThreatCritical: return ThreatCriticalGroup;
                case AudioPriorityTier.CombatFeedback: return CombatFeedbackGroup;
                case AudioPriorityTier.WeaponsPlayer: return WeaponsPlayerGroup;
                case AudioPriorityTier.StationsVo: return StationsVoGroup;
                case AudioPriorityTier.AmbienceFoley: return AmbienceFoleyGroup;
                default: return WeaponsPlayerGroup;
            }
        }

        public AudioClip[] GetFootstepClips(CoopSurfaceAudioTag surface)
        {
            AudioClip[] selected;
            switch (surface)
            {
                case CoopSurfaceAudioTag.Asphalt: selected = AsphaltFootstepClips; break;
                case CoopSurfaceAudioTag.Concrete: selected = ConcreteFootstepClips; break;
                case CoopSurfaceAudioTag.Wood: selected = WoodFootstepClips; break;
                case CoopSurfaceAudioTag.Metal: selected = MetalFootstepClips; break;
                case CoopSurfaceAudioTag.Dirt: selected = DirtFootstepClips; break;
                case CoopSurfaceAudioTag.Grass: selected = GrassFootstepClips; break;
                case CoopSurfaceAudioTag.Gravel: selected = GravelFootstepClips; break;
                default: selected = DefaultFootstepClips; break;
            }

            if (selected != null && selected.Length > 0)
                return selected;

            return DefaultFootstepClips;
        }

        public AudioClip[] GetSurfaceImpactClips(BallisticSurfaceKind surface, bool isRicochet)
        {
            if (isRicochet && HasValidClip(ImpactRicochetClips))
                return ImpactRicochetClips;

            AudioClip[] selected;
            switch (surface)
            {
                case BallisticSurfaceKind.Metal:
                    selected = ImpactMetalClips;
                    break;
                case BallisticSurfaceKind.Wood:
                    selected = ImpactWoodClips;
                    break;
                case BallisticSurfaceKind.Glass:
                    selected = ImpactGlassClips;
                    break;
                case BallisticSurfaceKind.Dirt:
                    selected = ImpactDirtClips;
                    break;
                case BallisticSurfaceKind.Concrete:
                case BallisticSurfaceKind.Asphalt:
                case BallisticSurfaceKind.Plaster:
                default:
                    selected = ImpactConcreteClips;
                    break;
            }

            if (HasValidClip(selected))
                return selected;

            return ImpactGenericClips;
        }

        public AudioClip[] GetHitmarkerClips(HitFeedbackTier tier)
        {
            switch (tier)
            {
                case HitFeedbackTier.Body: return HitBodyClips;
                case HitFeedbackTier.ArmorDeflect: return HitArmorClips;
                case HitFeedbackTier.CriticalHead: return HitCriticalClips;
                case HitFeedbackTier.KillOrDismember: return HitKillClips;
                default: return Array.Empty<AudioClip>();
            }
        }

        public AudioClip[] GetCombatFeedbackLayerClips(HitConfirmLayer layer)
        {
            switch (layer)
            {
                case HitConfirmLayer.BodyTick:
                    return HasValidClip(BodyTickClips) ? BodyTickClips : HitBodyClips;
                case HitConfirmLayer.ArmorClank:
                    return HasValidClip(ArmorClankClips) ? ArmorClankClips : HitArmorClips;
                case HitConfirmLayer.HeadshotCrack:
                    return HasValidClip(HeadshotCrackClips) ? HeadshotCrackClips : HitCriticalClips;
                case HitConfirmLayer.KillChirpStandard:
                    if (HasValidClip(KillChirpStandardClips)) return KillChirpStandardClips;
                    if (HasValidClip(HitKillClips)) return HitKillClips;
                    return HitCriticalClips;
                case HitConfirmLayer.KillChirpHeadshot:
                    if (HasValidClip(KillChirpHeadshotClips)) return KillChirpHeadshotClips;
                    if (HasValidClip(KillChirpStandardClips)) return KillChirpStandardClips;
                    if (HasValidClip(HitKillClips)) return HitKillClips;
                    return HitCriticalClips;
                case HitConfirmLayer.MultiKillAccent:
                    if (HasValidClip(MultiKillAccentClips)) return MultiKillAccentClips;
                    if (HasValidClip(KillChirpStandardClips)) return KillChirpStandardClips;
                    return HitKillClips;
                default:
                    return Array.Empty<AudioClip>();
            }
        }

        public float GetCombatFeedbackLayerGain(HitConfirmLayer layer)
        {
            switch (layer)
            {
                case HitConfirmLayer.BodyTick: return ClampGain(BodyTickGain, 0.85f);
                case HitConfirmLayer.ArmorClank: return ClampGain(ArmorClankGain, 0.90f);
                case HitConfirmLayer.HeadshotCrack: return ClampGain(HeadshotCrackGain, 1.0f);
                case HitConfirmLayer.KillChirpStandard:
                case HitConfirmLayer.KillChirpHeadshot: return ClampGain(KillChirpGain, 1.15f);
                case HitConfirmLayer.MultiKillAccent: return ClampGain(MultiKillAccentGain, 0.78f);
                default: return 1.0f;
            }
        }

        public bool HasAssignedDedicatedClips(HitConfirmLayer layer)
        {
            switch (layer)
            {
                case HitConfirmLayer.BodyTick: return HasValidClip(BodyTickClips);
                case HitConfirmLayer.ArmorClank: return HasValidClip(ArmorClankClips);
                case HitConfirmLayer.HeadshotCrack: return HasValidClip(HeadshotCrackClips);
                case HitConfirmLayer.KillChirpStandard: return HasValidClip(KillChirpStandardClips);
                case HitConfirmLayer.KillChirpHeadshot: return HasValidClip(KillChirpHeadshotClips);
                case HitConfirmLayer.MultiKillAccent: return HasValidClip(MultiKillAccentClips);
                default: return false;
            }
        }

        private static bool HasValidClip(AudioClip[] clips)
        {
            if (clips == null || clips.Length == 0)
                return false;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i] != null)
                    return true;
            }
            return false;
        }

        private static float ClampGain(float value, float fallback)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
                return fallback;
            return Mathf.Clamp(value, 0.1f, 1.5f);
        }

        public AudioClip[] GetPowerUpClips(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.MaxAmmo: return PowerUpMaxAmmoClips;
                case PowerUpType.DoubleSignal: return PowerUpDoubleSignalClips;
                case PowerUpType.InstaDismember: return PowerUpInstaDismemberClips;
                case PowerUpType.Carpenter: return PowerUpCarpenterClips;
                case PowerUpType.PowerSurge: return PowerUpPowerSurgeClips;
                default: return Array.Empty<AudioClip>();
            }
        }

        public static AudioClip PickClip(AudioClip[] clips, uint seed)
        {
            if (clips == null || clips.Length == 0)
                return null;

            uint hash = DeterministicBallisticsPrng.SplitMix32(seed);
            int start = (int)(hash % (uint)clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                AudioClip candidate = clips[(start + i) % clips.Length];
                if (candidate != null)
                    return candidate;
            }

            return null;
        }
    }
}
