using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LastSignal.CoopZombies.Domain
{
    public enum ZombieArchetype
    {
        Shambler = 0,
        Runner = 1,
        Howler = 2,
        ArmoredRiot = 3,
        Stalker = 4,
        SignalHusk = 5
    }

    public enum PerkType
    {
        VanguardRig = 0,
        QuickHands = 1,
        FieldMedic = 2,
        Overdrive = 3,
        HollowPoint = 4,
        DeadEye = 5
    }

    public enum AmmoModType
    {
        None = 0,
        Incendiary = 1,
        CryoSlow = 2,
        ArcChain = 3,
        ArmorShred = 4
    }

    public enum OverclockTier
    {
        Tier0 = 0,
        Tier1 = 1,
        Tier2 = 2,
        Tier3 = 3
    }

    public enum HitFeedbackTier : byte
    {
        None = 0,
        Body = 1,
        ArmorDeflect = 2,
        CriticalHead = 3,
        KillOrDismember = 4
    }

    public enum HitZoneKind : byte
    {
        Torso = 0,
        Head = 1,
        LeftArm = 2,
        RightArm = 3,
        LeftLeg = 4,
        RightLeg = 5,
        BossNodule = 6,
        ArmorVest = 7
    }

    public enum ColorblindPaletteMode : byte
    {
        Default = 0,
        Protanopia = 1,
        Deuteranopia = 2,
        Tritanopia = 3
    }

    public sealed class ZombieArchetypeSpec
    {
        public ZombieArchetype Archetype { get; }
        public int FirstWave { get; }
        public float HealthMultiplier { get; }
        public float MoveSpeedMps { get; }
        public int ContactDamage { get; }
        public float BleedChance { get; }
        public int KillSignalPoints { get; }
        public float SalvageDropChance { get; }
        public int SalvageDropAmount { get; }

        public ZombieArchetypeSpec(
            ZombieArchetype archetype,
            int firstWave,
            float healthMultiplier,
            float moveSpeedMps,
            int contactDamage,
            float bleedChance,
            int killSignalPoints,
            float salvageDropChance,
            int salvageDropAmount)
        {
            Archetype = archetype;
            FirstWave = firstWave;
            HealthMultiplier = healthMultiplier;
            MoveSpeedMps = moveSpeedMps;
            ContactDamage = contactDamage;
            BleedChance = bleedChance;
            KillSignalPoints = killSignalPoints;
            SalvageDropChance = salvageDropChance;
            SalvageDropAmount = salvageDropAmount;
        }
    }

    public sealed class WeaponSpec
    {
        public WeaponId Id { get; }
        public string DisplayName { get; }
        public int BodyDamage { get; }
        public float HeadshotMultiplier { get; }
        public int MagazineSize { get; }
        public int ReserveAmmo { get; }
        public float ReloadSeconds { get; }
        public int WallBuyCostSp { get; }
        public bool IsWonderWeapon { get; }

        public WeaponSpec(
            WeaponId id,
            string displayName,
            int bodyDamage,
            float headshotMultiplier,
            int magazineSize,
            int reserveAmmo,
            float reloadSeconds,
            int wallBuyCostSp,
            bool isWonderWeapon)
        {
            Id = id;
            DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
            BodyDamage = bodyDamage;
            HeadshotMultiplier = headshotMultiplier;
            MagazineSize = magazineSize;
            ReserveAmmo = reserveAmmo;
            ReloadSeconds = reloadSeconds;
            WallBuyCostSp = wallBuyCostSp;
            IsWonderWeapon = isWonderWeapon;
        }
    }

    public sealed class PerkSpec
    {
        public PerkType Type { get; }
        public string DisplayName { get; }
        public int CostSp { get; }

        public PerkSpec(PerkType type, string displayName, int costSp)
        {
            Type = type;
            DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
            CostSp = costSp;
        }
    }

    public readonly struct WeaponBallisticsSpec
    {
        public WeaponId WeaponId { get; }
        public float HipfireSpreadDegrees { get; }
        public float AdsSpreadDegrees { get; }
        public float RecoilPitchDegrees { get; }
        public float RecoilYawDegrees { get; }
        public float RecoilRecoveryPerSecond { get; }
        public float MaxRangeMeters { get; }
        public int PelletCount { get; }
        public int PenetrationCount { get; }
        public float AdsDurationSeconds { get; }

        public WeaponBallisticsSpec(
            WeaponId weaponId,
            float hipfireSpreadDegrees,
            float adsSpreadDegrees,
            float recoilPitchDegrees,
            float recoilYawDegrees,
            float recoilRecoveryPerSecond,
            float maxRangeMeters,
            int pelletCount,
            int penetrationCount,
            float adsDurationSeconds = 0.18f)
        {
            WeaponId = weaponId;
            HipfireSpreadDegrees = Math.Max(0f, hipfireSpreadDegrees);
            AdsSpreadDegrees = Math.Max(0f, adsSpreadDegrees);
            RecoilPitchDegrees = Math.Max(0f, recoilPitchDegrees);
            RecoilYawDegrees = Math.Max(0f, recoilYawDegrees);
            RecoilRecoveryPerSecond = Math.Max(0.1f, recoilRecoveryPerSecond);
            MaxRangeMeters = Math.Max(1f, maxRangeMeters);
            PelletCount = Math.Max(1, pelletCount);
            PenetrationCount = Math.Max(0, penetrationCount);
            AdsDurationSeconds = float.IsNaN(adsDurationSeconds)
                ? 0.18f
                : Math.Max(0.14f, Math.Min(0.24f, adsDurationSeconds));
        }

        public float GetEffectiveSpreadDegrees(bool isAiming, bool hasDeadEye)
        {
            float baseSpread = isAiming ? AdsSpreadDegrees : HipfireSpreadDegrees;
            return hasDeadEye ? baseSpread * 0.65f : baseSpread;
        }

        public float GetEffectiveAdsDurationSeconds(bool hasDeadEye)
        {
            return hasDeadEye ? AdsDurationSeconds * 0.70f : AdsDurationSeconds;
        }

        public int GetEffectivePenetration(OverclockTier tier)
        {
            return PenetrationCount + (tier >= OverclockTier.Tier2 ? 1 : 0);
        }
    }

    public static class DeterministicBallisticsPrng
    {
        private const float DegToRad = (float)(Math.PI / 180.0);

        public static uint SplitMix32(uint state)
        {
            state += 0x9E3779B9u;
            uint z = state;
            z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
            z = (z ^ (z >> 13)) * 0xC2B2AE35u;
            return z ^ (z >> 16);
        }

        public static float NextUnitFloat(ref uint state)
        {
            state = SplitMix32(state);
            return (state & 0x00FFFFFFu) / 16777216.0f;
        }

        public static void ComputePelletSpreadRadians(
            uint shotId,
            int pelletIndex,
            float spreadDegrees,
            out float yawRad,
            out float pitchRad)
        {
            if (spreadDegrees <= 0f)
            {
                yawRad = 0f;
                pitchRad = 0f;
                return;
            }

            uint seed = (shotId * 747796405u) ^ ((uint)(pelletIndex + 1) * 2891336453u) ^ 0xA5A5A5A5u;
            float u1 = NextUnitFloat(ref seed);
            float u2 = NextUnitFloat(ref seed);

            double angle = u1 * Math.PI * 2.0;
            double radius = Math.Sqrt(u2) * (spreadDegrees * DegToRad);
            yawRad = (float)(Math.Cos(angle) * radius);
            pitchRad = (float)(Math.Sin(angle) * radius);
        }
    }

    /// <summary>
    /// Pure C# specification of an arena zone for deterministic topology validation (S039 / REQ-MAP-001).
    /// </summary>
    public sealed class ArenaZoneConfigSpec
    {
        public int ZoneIndex { get; }
        public string ZoneId { get; }
        public string DisplayName { get; }
        public bool StartsUnlocked { get; }
        public int BarricadeWindowCount { get; }
        public IReadOnlyList<int> ConnectedZoneIndices { get; }

        public ArenaZoneConfigSpec(
            int zoneIndex,
            string zoneId,
            string displayName,
            bool startsUnlocked,
            int barricadeWindowCount,
            int[] connectedZoneIndices)
        {
            ZoneIndex = zoneIndex;
            ZoneId = zoneId ?? throw new ArgumentNullException(nameof(zoneId));
            DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
            StartsUnlocked = startsUnlocked;
            BarricadeWindowCount = Math.Max(0, barricadeWindowCount);
            if (connectedZoneIndices == null)
                throw new ArgumentNullException(nameof(connectedZoneIndices));
            var copy = new int[connectedZoneIndices.Length];
            Array.Copy(connectedZoneIndices, copy, connectedZoneIndices.Length);
            ConnectedZoneIndices = Array.AsReadOnly(copy);
        }
    }

    /// <summary>
    /// Pure C# specification of a purchasable arena zone door or loop shortcut (S039 / REQ-MAP-001).
    /// </summary>
    public sealed class ArenaDoorConfigSpec
    {
        public string DoorId { get; }
        public string DisplayName { get; }
        public int FromZoneIndex { get; }
        public int ToZoneIndex { get; }
        public string TargetZoneId { get; }
        public int CostSp { get; }
        public bool IsShortcut { get; }
        public float OpeningWidthMeters { get; }

        public ArenaDoorConfigSpec(
            string doorId,
            string displayName,
            int fromZoneIndex,
            int toZoneIndex,
            string targetZoneId,
            int costSp,
            bool isShortcut,
            float openingWidthMeters)
        {
            DoorId = doorId ?? throw new ArgumentNullException(nameof(doorId));
            DisplayName = displayName ?? throw new ArgumentNullException(nameof(displayName));
            FromZoneIndex = fromZoneIndex;
            ToZoneIndex = toZoneIndex;
            TargetZoneId = targetZoneId ?? throw new ArgumentNullException(nameof(targetZoneId));
            CostSp = Math.Max(0, costSp);
            IsShortcut = isShortcut;
            OpeningWidthMeters = Math.Max(0f, openingWidthMeters);
        }
    }

    public readonly struct ArcDisruptorTuning
    {
        public readonly float BaseDamage;
        public readonly int MaxChainTargets;
        public readonly float ChainRadiusMeters;
        public readonly float StunSeconds;
        public readonly float ChainDamageFalloff;
        public readonly float SupplyBoxWeightRatio;

        public ArcDisruptorTuning(
            float baseDamage,
            int maxChainTargets,
            float chainRadiusMeters,
            float stunSeconds,
            float chainDamageFalloff,
            float supplyBoxWeightRatio)
        {
            BaseDamage = baseDamage;
            MaxChainTargets = maxChainTargets;
            ChainRadiusMeters = chainRadiusMeters;
            StunSeconds = stunSeconds;
            ChainDamageFalloff = chainDamageFalloff;
            SupplyBoxWeightRatio = supplyBoxWeightRatio;
        }
    }

    public readonly struct ArcChainHopResult
    {
        public readonly int TargetIndex;
        public readonly float DamageDealt;
        public readonly float StunDurationSec;
        public readonly byte HopOrder;

        public ArcChainHopResult(
            int targetIndex,
            float damageDealt,
            float stunDurationSec,
            byte hopOrder)
        {
            TargetIndex = targetIndex;
            DamageDealt = damageDealt;
            StunDurationSec = stunDurationSec;
            HopOrder = hopOrder;
        }
    }

    /// <summary>
    /// Canonical BL-CZ-* balance catalog for Last Signal v2.0 (LS-DOC-23).
    /// Deterministic ComputeChecksum() guards Host/Client parity on lobby join (REQ-DAT-002).
    /// </summary>
    public sealed class BalanceCatalog
    {
        public const int MaxBarricadePlanks = 6;
        public const int BarricadeRepairSpReward = 15;
        public const int BarricadeWaveSpCap = 150;
        public const int SupplyBoxCostSp = 950;
        public const int GeneratorActivationCostSp = 1500;
        public const int AmmoModCostSp = 1500;
        public const int AmmoModCostSalvage = 60;
        public const int DefaultMaxPerkSlots = 4;
        public const int ExpandedMaxPerkSlots = 6;
        public const float DownedBleedoutSeconds = 45f;
        public const float DownedGraceBeforeDecaySeconds = 15f;
        public const float DownedPerkDecayIntervalSeconds = 10f;

        public const string QuickMeleeWeaponId = "wpn_crowbar_melee";
        public const int QuickMeleeDamage = 150;
        public const float QuickMeleeCooldownSeconds = 0.75f;
        public const float QuickMeleeRangeMeters = 1.80f;
        public const float QuickMeleeConeMinDot = 0.50f;
        public const float QuickMeleeStaminaCost = 25f;
        public const float QuickMeleeShoveStaggerSeconds = 0.65f;
        public const int MeleeHitSpReward = 10;
        public const int BodyKillSpReward = 60;
        public const int HeadshotKillSpReward = 100;
        public const int MeleeKillSpReward = 130;

        // S010 Hit Feedback & Damage Zones
        public const float ArmoredRiotTorsoMitigation = 0.40f;
        public const float SignalHuskNoduleMultiplier = 3.00f;
        public const float HitmarkerBodySeconds = 0.10f;
        public const float HitmarkerArmorSeconds = 0.12f;
        public const float HitmarkerCritSeconds = 0.14f;
        public const float HitmarkerKillSeconds = 0.18f;

        // S012 Zero-Alloc VFX & Casing Pool Capacities
        public const int VfxCasingPoolCap = 48;
        public const int VfxMuzzleTracerPoolCap = 24;
        public const int VfxSparkBurstPoolCap = 32;
        public const int VfxBloodBurstPoolCap = 32;
        public const int VfxBloodDecalPoolCap = 64;
        public const int VfxSeveredLimbPoolCap = 24;

        // S013 Host-Authoritative AI, Barricade Breach & Time-Sliced Tick Constants
        public const float BarricadeTearSecondsPerPlank = 1.80f;
        public const float BarricadeVaultDurationSeconds = 0.65f;
        public const float StrandedDistanceMeters = 45.0f;
        public const float StrandedStuckSeconds = 12.0f;
        public const int AiTimeSliceBucketCount = 4;
        public const float AiTimeSliceTickHz = 10.0f;

        // S014 OpenFracture Limb Dismemberment, Head-Pop & Deliberate Crawler Conversion (BL-CZ-CMB-03..05, LS-DOC-10 Sec 4)
        public const float ArmDamageMultiplier = 0.85f;
        public const float LegDamageMultiplier = 0.80f;
        public const float ArmSeverThresholdRatio = 0.40f;
        public const float LegSeverThresholdRatio = 0.45f;
        public const float ArmSeverMeleeReachMultiplier = 0.85f;
        public const float CrawlerMoveSpeedMps = 0.85f;
        public const int HeadPopCritBonusSp = 40;
        public const float SeveredLimbLifetimeSeconds = 12.0f;
        public const float BossNoduleSeverThresholdRatio = 0.30f;
        public const float BossNoduleStaggerSeconds = 2.0f;

        // S015 Six Infected Archetypes Full Suite (BL-CZ-AI, LS-DOC-10/11/12)
        public const int ShamblerFastMixWave = 4;
        public const float ShamblerFastMoveSpeedMps = 2.6f;
        public const float RunnerVaultMaxHeightMeters = 1.60f;
        public const float RunnerVaultDurationSeconds = 0.45f;
        public const float RunnerVaultCooldownSeconds = 2.50f;
        public const float HowlerScreamTriggerRangeMeters = 18.0f;
        public const float HowlerScreamTelegraphSeconds = 1.20f;
        public const float HowlerScreamBuffRadiusMeters = 15.0f;
        public const float HowlerScreamSpeedBuffMultiplier = 1.25f;
        public const float HowlerScreamBuffDurationSeconds = 8.0f;
        public const float HowlerScreamCooldownSeconds = 12.0f;
        public const float ArmoredRiotArmorShredDurationSeconds = 6.0f;
        public const float StalkerFlankAngleDegrees = 55.0f;
        public const float StalkerAmbushSpeedMultiplier = 1.15f;
        public const float StalkerAmbushDurationSeconds = 4.0f;
        public const float StalkerAuditoryMemorySeconds = 8.0f;
        public const float StalkerFlashlightGlintRangeMeters = 28.0f;
        public const float StalkerFlashlightGlintMinDot = 0.78f;
        public const float SignalHuskChargeTriggerMinMeters = 5.0f;
        public const float SignalHuskChargeTriggerMaxMeters = 18.0f;
        public const float SignalHuskChargeTelegraphSeconds = 1.10f;
        public const float SignalHuskChargeSpeedMps = 7.0f;
        public const float SignalHuskChargeDurationSeconds = 2.0f;
        public const float SignalHuskChargeCooldownSeconds = 8.5f;
        public const float SignalHuskWallSlamStunSeconds = 2.50f;
        public const float SignalHuskShockwaveRadiusMeters = 4.50f;
        public const int SignalHuskShockwaveDamage = 35;
        public const float SignalHuskShockwaveKnockbackMps = 8.5f;
        public const float SignalHuskShockwaveCooldownSeconds = 6.5f;
        public const float BleedDamagePerSecond = 2.0f;

        // S016 Fair Horde Arbitration & Noise Decoy (BL-CZ-AI / BL-CZ-GADGET)
        public const float AttackTokenCooldownSeconds = 0.25f;
        public const float StrandedMonitorIntervalSeconds = 2.0f;
        public const float StrandedMinDisplacementMeters = 0.40f;
        public const float SpawnMinDistanceMeters = 8.0f;
        public const float DefaultSpawnMinDistanceMeters = SpawnMinDistanceMeters;
        public const float SpawnFrustumGuardRangeMeters = 18.0f;
        public const float DefaultSpawnFrustumGuardRangeMeters = SpawnFrustumGuardRangeMeters;
        public const float SpawnFrustumHalfAngleDegrees = 35.0f; // 70 deg full cone
        public const int LastThreeSprintThreshold = 3;
        public const float LastThreeSprintSpeedMps = 3.6f;
        public const float DefaultLastThreeSprintSpeedMps = LastThreeSprintSpeedMps;
        public const float DefaultCrawlerMoveSpeedMps = CrawlerMoveSpeedMps;
        public const int NoiseDecoySalvageCost = 75;
        public const int NoiseDecoyMaxCharges = 2;
        public const float NoiseDecoyRadiusMeters = 18.0f;
        public const float NoiseDecoyDurationSeconds = 6.0f;
        public const int NoiseDecoyDetonationDamage = 120;
        public const float NoiseDecoyDetonationRadiusMeters = 5.5f;
        public const float NoiseDecoyNavMeshClampMeters = 3.0f;
        public const float NoiseDecoyAccelerateBeepFinalSeconds = 1.5f;
        public const float DownedPlayerThreatWeight = 0.05f;
        public const float DefaultDownedPlayerThreatWeight = DownedPlayerThreatWeight;

        // S017 Arena Interactables, Power Grid, 6 Field Perks, Overclock, Ammo Mods, Lethal & Armor/Bleed (BL-CZ-INT / PRK / SUR / LDT / MOD)
        public const float StationInteractRangeMeters = 2.65f;
        public const float ReviveInteractRangeMeters = 2.50f;
        public const float InteractViewConeMinDot = 0.75f;
        public const float BarricadeRepairHoldSeconds = 0.95f;
        public const float BarricadeRepairQuickHandsMultiplier = 0.60f;
        public const float BarricadeVaultRepairGraceSeconds = 0.50f;
        public const float OverclockOverlayMaxDistanceMeters = 3.0f;

        public const float BaseMaxHp = 100f;
        public const float VanguardRigMaxHp = 175f;
        public const float WeaponSwapDurationSeconds = 0.38f;
        public const float QuickHandsMultiplier = 0.60f;
        public const float BaseReviveDurationSeconds = 4.0f;
        public const float FieldMedicReviveDurationSeconds = 2.0f;
        public const float HpRegenDelayBaseSeconds = 4.5f;
        public const float HpRegenDelayFieldMedicSeconds = 3.0f;
        public const float HpRegenRatePerSecond = 20.0f;
        public const float OverdriveMoveSpeedMultiplier = 1.12f;
        public const float HollowPointArmorPenetration = 0.35f;
        public const float PerkDrinkDurationSeconds = 1.60f;

        public const float MaxArmorPoints = 100f;
        public const float ArmorMeleeMitigationRatio = 0.50f;
        public const float ArmorPlatePickupAmount = 25f;
        public const int ArmorRefillSalvageCost = 50;
        public const float BandageDurationSeconds = 1.50f;
        public const float BandageMoveSpeedMultiplier = 0.50f;
        public const float PostReviveInvulnerabilitySeconds = 1.50f;
        public const int ReviveRewardSp = 150;
        public const int SoloSelfReviveStartCharges = 1;
        public const int SoloSelfReviveMaxChargesPerMatch = 3;
        public const int SoloSelfReviveSalvageCost = 150;
        public const float SoloSelfReviveDisperseRadiusMeters = 6.0f;
        public const float SoloSelfReviveDisperseDurationSeconds = 5.0f;

        public const int LethalSalvageCost = 50;
        public const int LethalMaxCharges = 2;
        public const int FragBaseDamage = 260;
        public const float FragBlastRadiusMeters = 5.5f;
        public const float FragFuseSeconds = 3.0f;
        public const int FragWaveScaleStep = 5;
        public const float FragWaveScaleBonus = 0.10f;
        public const float MolotovDps = 45f;
        public const float MolotovDurationSeconds = 7.0f;
        public const float MolotovRadiusMeters = 4.0f;

        public const float IncendiaryProcChance = 0.20f;
        public const float IncendiaryIcdSeconds = 10.0f;
        public const float IncendiaryBurnDurationSeconds = 4.0f;
        public const float IncendiaryBurnDpsRatio = 0.35f;
        public const int IncendiarySpreadTargets = 2;
        public const float IncendiarySpreadRadiusMeters = 3.5f;

        public const float CryoSlowProcChance = 0.25f;
        public const float CryoSlowIcdSeconds = 6.0f;
        public const float CryoSlowDurationSeconds = 4.0f;
        public const float CryoShatterDamageBonus = 0.15f;

        public const float ArcChainProcChance = 0.15f;
        public const float ArcChainIcdSeconds = 12.0f;
        public const int ArcChainMaxTargets = 3;
        public const float ArcChainRadiusMeters = 6.5f;
        public const float ArcChainStunSeconds = 1.0f;
        public const float ArcChainBonusDamage = 85f;

        public const float ArmorShredProcChance = 0.30f;
        public const float ArmorShredIcdSeconds = 4.0f;
        public const float ArmorShredBossBonusMultiplier = 1.40f;

        // S018 Mystery Supply Box, 5 Power-Up Orbs & Shuffle-Bag Pity Pool, Powered Arena Trap (BL-CZ-WPN / PWR / TRP)
        public const float SupplyBoxWonderWeaponWeight = 0.12f;
        public const float SupplyBoxCycleDurationSeconds = 3.50f;
        public const float SupplyBoxClaimWindowSeconds = 8.00f;
        public const int SupplyBoxRelocateMinUses = 5;
        public const int SupplyBoxRelocateMaxUses = 8;
        public const float SupplyBoxRelocateTransitSeconds = 4.00f;

        public const float PowerUpBaseDropChance = 0.035f;
        public const float PowerUpPityStepPerKill = 0.008f;
        public const int PowerUpMaxDropsPerWaveBase = 4;
        public const int PowerUpMaxDropsPerWaveHigh = 6;
        public const int PowerUpHighCapStartWave = 15;
        public const float PowerUpOrbLifetimeSeconds = 30.0f;
        public const float PowerUpOrbBlinkFinalSeconds = 6.0f;
        public const float PowerUpPickupRadiusMeters = 1.35f;
        public const float PowerUpInteriorClampRadiusMeters = 2.50f;
        public const float PowerUpHudBlinkFinalSeconds = 5.0f;
        public const float DoubleSignalDurationSeconds = 30.0f;
        public const float InstaDismemberDurationSeconds = 20.0f;
        public const float InstaDismemberBossDamageMultiplier = 2.50f;
        public const int CarpenterRewardSp = 200;
        public const float PowerSurgeDurationSeconds = 20.0f;
        public const float PowerSurgeStaminaRegenMultiplier = 2.0f;

        public const int ArenaTrapCostSp = 1000;
        public const float ArenaTrapActiveSeconds = 18.0f;
        public const float ArenaTrapCooldownSeconds = 45.0f;
        public const float ArenaTrapBossStunSeconds = 2.0f;

        // S031 Guided 3-Step Relay Quest & Wave 15+ Exfil Contract (BL-CZ-QST-01..04)
        public const int RelayNodeCount = 3;
        public const float RelayDefenseRadiusMeters = 8.0f;
        public const float RelayDefenseDurationSeconds = 20.0f;
        public const float RelayExtraTeammateSpeedBonus = 0.15f;
        public const float RelayPauseGraceSeconds = 8.0f;
        public const float RelayDecayRatePerSecond = 0.03f;
        public const int RelayRewardSp = 500;
        public const int RelayRewardSalvage = 25;
        public const int ExfilMinWave = 15;
        public const int ExfilUnlockWave = ExfilMinWave;
        public const float ExfilVoteDurationSeconds = 15.0f;
        public const float ExfilSiegeDurationSeconds = 90.0f;
        public const float ExfilOvertimeGraceSeconds = 15.0f;
        public const float ExfilSignalHuskSpawnAtRemainingSeconds = 60.0f;
        public const float ExfilPadRadiusMeters = 15.0f;
        public const float ExfilXpMultiplier = 1.50f;
        public const float ExfilVictoryXpMultiplier = ExfilXpMultiplier;

        // S039 Map 1 (Ash Creek Relay Station) 6-Zone Topology & Door/Spawn Config (REQ-MAP-001)
        public const string AshCreekMapId = "map_ash_creek";
        public const float AshCreekArenaExtentMeters = 140.0f;
        public const float AshCreekMinCorridorWidthMeters = 4.5f;
        public const float AshCreekMinKitingRingDiameterMeters = 14.0f;
        public const float AshCreekDoorOpeningWidthMeters = 6.0f;

        public const int AshCreekZoneCount = 6;
        public const int AshCreekBarricadeWindowCount = 22;
        public const int AshCreekZoneDoorCount = 6;
        public const int AshCreekShortcutCount = 2;
        public const int AshCreekElectricTrapCount = 1;
        public const int AshCreekPowerGeneratorCount = 1;
        public const int AshCreekPerkPedestalCount = 6;
        public const int AshCreekOverclockStationCount = 1;
        public const int AshCreekSupplyBoxAnchorCount = 4;
        public const int AshCreekRelayNodeCount = 3;

        public const string AshCreekZone0Id = "courtyard";
        public const string AshCreekZone1Id = "north_depot";
        public const string AshCreekZone2Id = "south_gas";
        public const string AshCreekZone3Id = "power_courtyard";
        public const string AshCreekZone3SouthGateId = "power_courtyard_gate_s";
        public const string AshCreekZone4Id = "north_relay_exfil";
        public const string AshCreekZone5Id = "sublevel_bunker";
        public const string AshCreekShortcutNorthId = "shortcut_north_relay_depot";
        public const string AshCreekShortcutSouthId = "shortcut_bunker_south_gas";

        public const int AshCreekDoorStartToNorthDepotCostSp = 1000;
        public const int AshCreekDoorStartToSouthGasCostSp = 1000;
        public const int AshCreekDoorNorthDepotToCourtyardCostSp = 1500;
        public const int AshCreekDoorSouthGasToCourtyardCostSp = 1500;
        public const int AshCreekDoorCourtyardToNorthRelayCostSp = 1750;
        public const int AshCreekDoorCourtyardToSublevelBunkerCostSp = 1750;
        public const int AshCreekShortcutNorthRelayToNorthDepotCostSp = 900;
        public const int AshCreekShortcutSublevelBunkerToSouthGasCostSp = 900;

        // S041 Wonder Weapon 1 (Arc-Relay Disruptor) & W1-W25 Balance Constants (BL-CZ-WPN / REQ-VIS-003)
        public const string ArcDisruptorWeaponId = "wpn_arc_disruptor";
        public const float ArcDisruptorBaseDamage = 140f;
        public const int ArcDisruptorMaxChainTargets = 4;
        public const int ArcDisruptorT1MaxChainTargets = 4;
        public const int ArcDisruptorT2MaxChainTargets = 5;
        public const int ArcDisruptorT3MaxChainTargets = 6;
        public const float ArcDisruptorChainRadiusMeters = 7.5f;
        public const float ArcDisruptorT1ChainRadiusMeters = 8.25f;
        public const float ArcDisruptorT2ChainRadiusMeters = 9.0f;
        public const float ArcDisruptorT3ChainRadiusMeters = 10.0f;
        public const float ArcDisruptorStunSeconds = 1.2f;
        public const float ArcDisruptorT1StunSeconds = 1.35f;
        public const float ArcDisruptorT2StunSeconds = 1.50f;
        public const float ArcDisruptorT3StunSeconds = 1.65f;
        public const float ArcDisruptorChainDamageFalloff = 0.85f;
        public const float ArcDisruptorT1ChainDamageFalloff = 0.88f;
        public const float ArcDisruptorT2ChainDamageFalloff = 0.90f;
        public const float ArcDisruptorT3ChainDamageFalloff = 0.92f;
        public const float ArcDisruptorBossStunScale = 0.35f;

        public const float FireIntervalM9Seconds = 0.18f;
        public const float FireIntervalRevolver357Seconds = 0.34f;
        public const float FireIntervalCompact45Seconds = 0.085f;
        public const float FireIntervalM870PumpSeconds = 0.68f;
        public const float FireIntervalAr556CarbineSeconds = 0.105f;
        public const float FireIntervalMk14ScoutSeconds = 0.26f;
        public const float FireIntervalArcDisruptorSeconds = 0.28f;

        public const int WaveSalvageEscalationStartWave = 5;
        public const int WaveSalvageEscalationPeakWave = 15;
        public const int WaveSalvageTaperWave = 20;
        public const float WaveSalvageEarlyScale = 0.55f;
        public const float WaveSalvageMidPeakScale = 0.80f;
        public const float WaveSalvageLateTaperScale = 0.35f;
        public const float WaveSalvageMaxChanceCap = 0.95f;
        public const int WaveSalvageMidTierWave = 10;
        public const int WaveSalvageMidTierAmountBonus = 0;
        public const int WaveSalvageHighTierWave = 15;
        public const int WaveSalvageHighTierAmountBonus = 1;

        private readonly Dictionary<ZombieArchetype, ZombieArchetypeSpec> _zombies =
            new Dictionary<ZombieArchetype, ZombieArchetypeSpec>();
        private readonly Dictionary<WeaponId, WeaponSpec> _weapons =
            new Dictionary<WeaponId, WeaponSpec>();
        private readonly Dictionary<PerkType, PerkSpec> _perks =
            new Dictionary<PerkType, PerkSpec>();
        private readonly Dictionary<WeaponId, WeaponBallisticsSpec> _ballistics =
            new Dictionary<WeaponId, WeaponBallisticsSpec>();
        private readonly List<ArenaZoneConfigSpec> _ashCreekZones = new List<ArenaZoneConfigSpec>(AshCreekZoneCount);
        private readonly List<ArenaDoorConfigSpec> _ashCreekDoors = new List<ArenaDoorConfigSpec>(AshCreekZoneDoorCount + AshCreekShortcutCount);

        public IReadOnlyDictionary<ZombieArchetype, ZombieArchetypeSpec> Zombies => _zombies;
        public IReadOnlyDictionary<WeaponId, WeaponSpec> Weapons => _weapons;
        public IReadOnlyDictionary<PerkType, PerkSpec> Perks => _perks;
        public IReadOnlyDictionary<WeaponId, WeaponBallisticsSpec> Ballistics => _ballistics;
        public IReadOnlyList<ArenaZoneConfigSpec> AshCreekZones => _ashCreekZones;
        public IReadOnlyList<ArenaDoorConfigSpec> AshCreekDoors => _ashCreekDoors;

        public void RegisterZombie(ZombieArchetypeSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            _zombies[spec.Archetype] = spec;
        }

        public void RegisterWeapon(WeaponSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            _weapons[spec.Id] = spec;
        }

        public void RegisterPerk(PerkSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            _perks[spec.Type] = spec;
        }

        public void RegisterBallistics(WeaponBallisticsSpec spec)
        {
            _ballistics[spec.WeaponId] = spec;
        }

        public void RegisterAshCreekZone(ArenaZoneConfigSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            for (int i = 0; i < _ashCreekZones.Count; i++)
            {
                if (_ashCreekZones[i].ZoneIndex == spec.ZoneIndex)
                {
                    _ashCreekZones[i] = spec;
                    return;
                }
            }
            _ashCreekZones.Add(spec);
        }

        public void RegisterAshCreekDoor(ArenaDoorConfigSpec spec)
        {
            if (spec == null) throw new ArgumentNullException(nameof(spec));
            for (int i = 0; i < _ashCreekDoors.Count; i++)
            {
                if (string.Equals(_ashCreekDoors[i].DoorId, spec.DoorId, StringComparison.Ordinal))
                {
                    _ashCreekDoors[i] = spec;
                    return;
                }
            }
            _ashCreekDoors.Add(spec);
        }

        public int GetAshCreekTotalWindowCount()
        {
            int total = 0;
            for (int i = 0; i < _ashCreekZones.Count; i++)
                total += _ashCreekZones[i].BarricadeWindowCount;
            return total;
        }

        public int GetAshCreekZoneDoorCount()
        {
            int count = 0;
            for (int i = 0; i < _ashCreekDoors.Count; i++)
            {
                if (!_ashCreekDoors[i].IsShortcut)
                    count++;
            }
            return count;
        }

        public int GetAshCreekShortcutCount()
        {
            int count = 0;
            for (int i = 0; i < _ashCreekDoors.Count; i++)
            {
                if (_ashCreekDoors[i].IsShortcut)
                    count++;
            }
            return count;
        }

        public WeaponBallisticsSpec GetBallistics(WeaponId weaponId)
        {
            if (_ballistics.TryGetValue(weaponId, out WeaponBallisticsSpec spec))
                return spec;
            return new WeaponBallisticsSpec(weaponId, 1.5f, 0.35f, 1.0f, 0.35f, 8.0f, 85f, 1, 0);
        }

        public ZombieArchetypeSpec GetZombieSpec(ZombieArchetype archetype)
        {
            if (_zombies.TryGetValue(archetype, out ZombieArchetypeSpec spec))
                return spec;
            if (_zombies.TryGetValue(ZombieArchetype.Shambler, out ZombieArchetypeSpec fallback))
                return fallback;
            return null;
        }

        public static float GetOverclockDamageMultiplier(OverclockTier tier)
        {
            switch (tier)
            {
                case OverclockTier.Tier1: return 1.75f;
                case OverclockTier.Tier2: return 2.50f;
                case OverclockTier.Tier3: return 3.50f;
                default: return 1.00f;
            }
        }

        public static float GetOverclockAmmoMultiplier(OverclockTier tier)
        {
            switch (tier)
            {
                case OverclockTier.Tier1: return 1.25f;
                case OverclockTier.Tier2: return 1.50f;
                case OverclockTier.Tier3: return 1.75f;
                default: return 1.00f;
            }
        }

        public static int GetOverclockWallAmmoCostSp(OverclockTier tier, int baseWallBuyCostSp)
        {
            switch (tier)
            {
                case OverclockTier.Tier1: return 1500;
                case OverclockTier.Tier2: return 2500;
                case OverclockTier.Tier3: return 4000;
                default: return Math.Max(250, baseWallBuyCostSp / 2);
            }
        }

        public static float ComputeArmoredTorsoDamageMultiplier(bool isArmorShredded, bool hasHollowPoint)
        {
            if (isArmorShredded)
                return 1.0f;

            if (hasHollowPoint)
                return Math.Min(1.0f, ArmoredRiotTorsoMitigation + HollowPointArmorPenetration);

            return ArmoredRiotTorsoMitigation;
        }

        public static int ComputeScaledFragDamage(int currentWave)
        {
            int safeWave = Math.Max(1, currentWave);
            int tier = safeWave / FragWaveScaleStep;
            float scaled = FragBaseDamage * (1.0f + tier * FragWaveScaleBonus);
            return Math.Max(FragBaseDamage, (int)Math.Round(scaled, MidpointRounding.AwayFromZero));
        }

        public static void GetOverclockCost(OverclockTier targetTier, out int costSp, out int costSalvage)
        {
            switch (targetTier)
            {
                case OverclockTier.Tier1:
                    costSp = 2500;
                    costSalvage = 50;
                    return;
                case OverclockTier.Tier2:
                    costSp = 6000;
                    costSalvage = 120;
                    return;
                case OverclockTier.Tier3:
                    costSp = 12000;
                    costSalvage = 240;
                    return;
                default:
                    throw new ArgumentOutOfRangeException(nameof(targetTier), "Target overclock tier must be Tier1..Tier3.");
            }
        }

        public static ArcDisruptorTuning GetArcDisruptorTuning(OverclockTier tier = OverclockTier.Tier0)
        {
            float baseDamage = ArcDisruptorBaseDamage * GetOverclockDamageMultiplier(tier);
            switch (tier)
            {
                case OverclockTier.Tier1:
                    return new ArcDisruptorTuning(
                        baseDamage,
                        ArcDisruptorT1MaxChainTargets,
                        ArcDisruptorT1ChainRadiusMeters,
                        ArcDisruptorT1StunSeconds,
                        ArcDisruptorT1ChainDamageFalloff,
                        SupplyBoxWonderWeaponWeight);
                case OverclockTier.Tier2:
                    return new ArcDisruptorTuning(
                        baseDamage,
                        ArcDisruptorT2MaxChainTargets,
                        ArcDisruptorT2ChainRadiusMeters,
                        ArcDisruptorT2StunSeconds,
                        ArcDisruptorT2ChainDamageFalloff,
                        SupplyBoxWonderWeaponWeight);
                case OverclockTier.Tier3:
                    return new ArcDisruptorTuning(
                        baseDamage,
                        ArcDisruptorT3MaxChainTargets,
                        ArcDisruptorT3ChainRadiusMeters,
                        ArcDisruptorT3StunSeconds,
                        ArcDisruptorT3ChainDamageFalloff,
                        SupplyBoxWonderWeaponWeight);
                default:
                    return new ArcDisruptorTuning(
                        baseDamage,
                        ArcDisruptorMaxChainTargets,
                        ArcDisruptorChainRadiusMeters,
                        ArcDisruptorStunSeconds,
                        ArcDisruptorChainDamageFalloff,
                        SupplyBoxWonderWeaponWeight);
            }
        }

        public static float GetWeaponFireIntervalSeconds(WeaponId weaponId)
        {
            switch (weaponId.Value)
            {
                case "wpn_compact_45": return FireIntervalCompact45Seconds;
                case "wpn_ar556_carbine": return FireIntervalAr556CarbineSeconds;
                case "wpn_m870_pump": return FireIntervalM870PumpSeconds;
                case "wpn_357_revolver": return FireIntervalRevolver357Seconds;
                case "wpn_mk14_scout": return FireIntervalMk14ScoutSeconds;
                case ArcDisruptorWeaponId: return FireIntervalArcDisruptorSeconds;
                case "wpn_m9_9mm": return FireIntervalM9Seconds;
                default: return FireIntervalM9Seconds;
            }
        }

        public static float ComputeWaveSalvageDropChance(ZombieArchetypeSpec spec, int wave)
        {
            if (spec == null)
                return 0f;
            if (spec.SalvageDropChance >= 1f)
                return 1f;

            float scale;
            if (wave < WaveSalvageEscalationStartWave)
            {
                scale = WaveSalvageEarlyScale;
            }
            else if (wave <= WaveSalvageEscalationPeakWave)
            {
                float t = (wave - WaveSalvageEscalationStartWave) / (float)Math.Max(1, WaveSalvageEscalationPeakWave - WaveSalvageEscalationStartWave);
                scale = WaveSalvageEarlyScale + (WaveSalvageMidPeakScale - WaveSalvageEarlyScale) * t;
            }
            else
            {
                float t = Math.Min(1f, (wave - WaveSalvageEscalationPeakWave) / (float)Math.Max(1, WaveSalvageTaperWave - WaveSalvageEscalationPeakWave));
                scale = WaveSalvageMidPeakScale + (WaveSalvageLateTaperScale - WaveSalvageMidPeakScale) * t;
            }

            float scaled = spec.SalvageDropChance * scale;
            return Math.Max(0f, Math.Min(WaveSalvageMaxChanceCap, scaled));
        }

        public static int ComputeWaveSalvageDropAmount(ZombieArchetypeSpec spec, int wave)
        {
            if (spec == null)
                return 0;
            int amount = spec.SalvageDropAmount;
            if (wave >= WaveSalvageHighTierWave)
                amount += WaveSalvageHighTierAmountBonus;
            else if (wave >= WaveSalvageMidTierWave)
                amount += WaveSalvageMidTierAmountBonus;
            return Math.Max(0, amount);
        }

        public static BalanceCatalog CreateDefaultV2()
        {
            var cat = new BalanceCatalog();

            // BL-CZ-AI (6 Infected Archetypes)
            cat.RegisterZombie(new ZombieArchetypeSpec(ZombieArchetype.Shambler, 1, 1.00f, 1.8f, 25, 0.00f, 60, 0.20f, 10));
            cat.RegisterZombie(new ZombieArchetypeSpec(ZombieArchetype.Runner, 3, 0.75f, 5.8f, 20, 0.15f, 70, 0.25f, 10));
            cat.RegisterZombie(new ZombieArchetypeSpec(ZombieArchetype.Howler, 5, 1.10f, 3.2f, 25, 0.05f, 90, 0.35f, 15));
            cat.RegisterZombie(new ZombieArchetypeSpec(ZombieArchetype.ArmoredRiot, 7, 1.80f, 2.6f, 35, 0.10f, 110, 0.50f, 20));
            cat.RegisterZombie(new ZombieArchetypeSpec(ZombieArchetype.Stalker, 5, 0.85f, 6.1f, 30, 0.20f, 80, 0.25f, 10));
            cat.RegisterZombie(new ZombieArchetypeSpec(ZombieArchetype.SignalHusk, 10, 8.50f, 3.5f, 55, 0.25f, 500, 1.00f, 75));

            // BL-CZ-WPN (Demo 7 Ranged + 1 Wonder Weapon; melee handled by melee specs)
            cat.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_m9_9mm"), "M9 Tact-9mm", 34, 2.2f, 15, 120, 1.6f, 0, false));
            cat.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_357_revolver"), "357 Signal Revolver", 100, 2.8f, 6, 72, 2.1f, 750, false));
            cat.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_compact_45"), "Compact-45 SMG", 30, 1.9f, 32, 288, 1.85f, 1250, false));
            cat.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_m870_pump"), "M870 Pump", 200, 1.65f, 8, 72, 2.4f, 1500, false));
            cat.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_ar556_carbine"), "AR-556 Carbine", 44, 2.1f, 30, 240, 2.1f, 1750, false));
            cat.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_mk14_scout"), "MK14 Scout", 96, 2.5f, 14, 112, 2.15f, 2000, false));
            cat.RegisterWeapon(new WeaponSpec(new WeaponId("wpn_arc_disruptor"), "Arc-Relay Disruptor", 140, 2.0f, 12, 72, 2.5f, 0, true));

            // BL-CZ-ECO (6 Field Perks)
            cat.RegisterPerk(new PerkSpec(PerkType.VanguardRig, "Vanguard Rig", 2500));
            cat.RegisterPerk(new PerkSpec(PerkType.QuickHands, "Quick-Hands", 2000));
            cat.RegisterPerk(new PerkSpec(PerkType.FieldMedic, "Field Medic", 1500));
            cat.RegisterPerk(new PerkSpec(PerkType.Overdrive, "Overdrive", 2000));
            cat.RegisterPerk(new PerkSpec(PerkType.HollowPoint, "Hollow-Point", 2250));
            cat.RegisterPerk(new PerkSpec(PerkType.DeadEye, "Dead-Eye", 1500));

            // BL-CZ-WPN Ballistics (Hip/ADS Spread, Recoil, Range, Pellets, Penetration, ADS Duration)
            cat.RegisterBallistics(new WeaponBallisticsSpec(new WeaponId("wpn_m9_9mm"), 1.6f, 0.35f, 1.1f, 0.35f, 9.0f, 75f, 1, 0, 0.14f));
            cat.RegisterBallistics(new WeaponBallisticsSpec(new WeaponId("wpn_357_revolver"), 1.8f, 0.20f, 3.1f, 0.70f, 7.5f, 90f, 1, 0, 0.17f));
            cat.RegisterBallistics(new WeaponBallisticsSpec(new WeaponId("wpn_compact_45"), 2.6f, 0.75f, 0.9f, 0.55f, 10.0f, 65f, 1, 0, 0.15f));
            cat.RegisterBallistics(new WeaponBallisticsSpec(new WeaponId("wpn_m870_pump"), 3.8f, 2.20f, 3.6f, 0.90f, 7.0f, 42f, 8, 0, 0.21f));
            cat.RegisterBallistics(new WeaponBallisticsSpec(new WeaponId("wpn_ar556_carbine"), 2.1f, 0.45f, 1.35f, 0.45f, 8.5f, 95f, 1, 0, 0.19f));
            cat.RegisterBallistics(new WeaponBallisticsSpec(new WeaponId("wpn_mk14_scout"), 1.5f, 0.12f, 2.5f, 0.40f, 8.0f, 125f, 1, 1, 0.24f));
            cat.RegisterBallistics(new WeaponBallisticsSpec(new WeaponId("wpn_arc_disruptor"), 1.2f, 0.25f, 1.4f, 0.30f, 9.5f, 85f, 1, 1, 0.20f));

            // S039 Map 1 (Ash Creek Relay Station) 6-Zone Topology & Door/Spawn Config (REQ-MAP-001)
            cat.RegisterAshCreekZone(new ArenaZoneConfigSpec(0, AshCreekZone0Id, "Start Outpost", true, 4, new[] { 1, 2 }));
            cat.RegisterAshCreekZone(new ArenaZoneConfigSpec(1, AshCreekZone1Id, "North Depot & Market", false, 4, new[] { 0, 3, 4 }));
            cat.RegisterAshCreekZone(new ArenaZoneConfigSpec(2, AshCreekZone2Id, "South Gas & Garage", false, 4, new[] { 0, 3, 5 }));
            cat.RegisterAshCreekZone(new ArenaZoneConfigSpec(3, AshCreekZone3Id, "Central Power Courtyard", false, 4, new[] { 1, 2, 4, 5 }));
            cat.RegisterAshCreekZone(new ArenaZoneConfigSpec(4, AshCreekZone4Id, "North Relay & Exfil Pad", false, 3, new[] { 3, 1 }));
            cat.RegisterAshCreekZone(new ArenaZoneConfigSpec(5, AshCreekZone5Id, "Sublevel Signal Bunker", false, 3, new[] { 3, 2 }));

            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("door_z0_z1", "North Depot & Market", 0, 1, AshCreekZone1Id, AshCreekDoorStartToNorthDepotCostSp, false, AshCreekDoorOpeningWidthMeters));
            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("door_z0_z2", "South Gas & Garage", 0, 2, AshCreekZone2Id, AshCreekDoorStartToSouthGasCostSp, false, AshCreekDoorOpeningWidthMeters));
            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("door_z1_z3", "Central Power Courtyard (North)", 1, 3, AshCreekZone3Id, AshCreekDoorNorthDepotToCourtyardCostSp, false, AshCreekDoorOpeningWidthMeters));
            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("door_z2_z3", "Central Power Courtyard (South)", 2, 3, AshCreekZone3SouthGateId, AshCreekDoorSouthGasToCourtyardCostSp, false, AshCreekDoorOpeningWidthMeters));
            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("door_z3_z4", "North Relay & Exfil Pad", 3, 4, AshCreekZone4Id, AshCreekDoorCourtyardToNorthRelayCostSp, false, AshCreekDoorOpeningWidthMeters));
            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("door_z3_z5", "Sublevel Signal Bunker", 3, 5, AshCreekZone5Id, AshCreekDoorCourtyardToSublevelBunkerCostSp, false, AshCreekDoorOpeningWidthMeters));
            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("shortcut_z4_z1", "North Relay Shortcut", 4, 1, AshCreekShortcutNorthId, AshCreekShortcutNorthRelayToNorthDepotCostSp, true, AshCreekDoorOpeningWidthMeters));
            cat.RegisterAshCreekDoor(new ArenaDoorConfigSpec("shortcut_z5_z2", "Sublevel Bunker Shortcut", 5, 2, AshCreekShortcutSouthId, AshCreekShortcutSublevelBunkerToSouthGasCostSp, true, AshCreekDoorOpeningWidthMeters));

            return cat;
        }

        public CatalogChecksum ComputeChecksum()
        {
            var sb = new StringBuilder(1024);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "LS-CZ-V2|{0}|{1}|{2}|{3}|{4}|{5}|{6}\n",
                MaxBarricadePlanks, BarricadeRepairSpReward, BarricadeWaveSpCap,
                SupplyBoxCostSp, GeneratorActivationCostSp, AmmoModCostSp, AmmoModCostSalvage);

            var zombieKeys = new List<ZombieArchetype>(_zombies.Keys);
            zombieKeys.Sort();
            for (int i = 0; i < zombieKeys.Count; i++)
            {
                var z = _zombies[zombieKeys[i]];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "Z:{0}|{1}|{2:F4}|{3:F4}|{4}|{5:F4}|{6}|{7:F4}|{8}\n",
                    (int)z.Archetype, z.FirstWave, z.HealthMultiplier, z.MoveSpeedMps,
                    z.ContactDamage, z.BleedChance, z.KillSignalPoints, z.SalvageDropChance, z.SalvageDropAmount);
            }

            var weaponKeys = new List<WeaponId>(_weapons.Keys);
            weaponKeys.Sort((a, b) => string.CompareOrdinal(a.Value, b.Value));
            for (int i = 0; i < weaponKeys.Count; i++)
            {
                var w = _weapons[weaponKeys[i]];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "W:{0}|{1}|{2:F4}|{3}|{4}|{5:F4}|{6}|{7}\n",
                    w.Id.Value, w.BodyDamage, w.HeadshotMultiplier, w.MagazineSize,
                    w.ReserveAmmo, w.ReloadSeconds, w.WallBuyCostSp, w.IsWonderWeapon ? 1 : 0);
            }

            var perkKeys = new List<PerkType>(_perks.Keys);
            perkKeys.Sort();
            for (int i = 0; i < perkKeys.Count; i++)
            {
                var p = _perks[perkKeys[i]];
                sb.AppendFormat(CultureInfo.InvariantCulture, "P:{0}|{1}\n", (int)p.Type, p.CostSp);
            }

            var ballisticsKeys = new List<WeaponId>(_ballistics.Keys);
            ballisticsKeys.Sort((a, b) => string.CompareOrdinal(a.Value, b.Value));
            for (int i = 0; i < ballisticsKeys.Count; i++)
            {
                var b = _ballistics[ballisticsKeys[i]];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "B:{0}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6:F4}|{7}|{8}|{9:F4}\n",
                    b.WeaponId.Value, b.HipfireSpreadDegrees, b.AdsSpreadDegrees,
                    b.RecoilPitchDegrees, b.RecoilYawDegrees, b.RecoilRecoveryPerSecond,
                    b.MaxRangeMeters, b.PelletCount, b.PenetrationCount, b.AdsDurationSeconds);
            }

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "M:{0}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6}\n",
                QuickMeleeDamage, QuickMeleeCooldownSeconds, QuickMeleeRangeMeters,
                QuickMeleeConeMinDot, QuickMeleeStaminaCost, QuickMeleeShoveStaggerSeconds,
                MeleeKillSpReward);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "F:{0:F4}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}\n",
                ArmoredRiotTorsoMitigation, SignalHuskNoduleMultiplier,
                HitmarkerBodySeconds, HitmarkerArmorSeconds, HitmarkerCritSeconds, HitmarkerKillSeconds);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "V:{0}|{1}|{2}|{3}|{4}|{5}\n",
                VfxCasingPoolCap, VfxMuzzleTracerPoolCap, VfxSparkBurstPoolCap,
                VfxBloodBurstPoolCap, VfxBloodDecalPoolCap, VfxSeveredLimbPoolCap);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "A:{0:F4}|{1:F4}|{2:F4}|{3:F4}|{4}|{5:F4}\n",
                BarricadeTearSecondsPerPlank, BarricadeVaultDurationSeconds,
                StrandedDistanceMeters, StrandedStuckSeconds,
                AiTimeSliceBucketCount, AiTimeSliceTickHz);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "D:{0:F4}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6}|{7:F4}|{8:F4}|{9:F4}\n",
                ArmDamageMultiplier, LegDamageMultiplier,
                ArmSeverThresholdRatio, LegSeverThresholdRatio,
                ArmSeverMeleeReachMultiplier, CrawlerMoveSpeedMps,
                HeadPopCritBonusSp, SeveredLimbLifetimeSeconds,
                BossNoduleSeverThresholdRatio, BossNoduleStaggerSeconds);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "S:{0}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6:F4}|{7:F4}|{8:F4}|{9:F4}|{10:F4}|{11:F4}|{12:F4}|{13:F4}|{14:F4}|{15:F4}|{16:F4}|{17:F4}|{18:F4}|{19:F4}|{20:F4}|{21:F4}|{22:F4}|{23:F4}|{24:F4}|{25:F4}|{26}|{27:F4}|{28:F4}|{29:F4}\n",
                ShamblerFastMixWave, ShamblerFastMoveSpeedMps,
                RunnerVaultMaxHeightMeters, RunnerVaultDurationSeconds, RunnerVaultCooldownSeconds,
                HowlerScreamTriggerRangeMeters, HowlerScreamTelegraphSeconds, HowlerScreamBuffRadiusMeters,
                HowlerScreamSpeedBuffMultiplier, HowlerScreamBuffDurationSeconds, HowlerScreamCooldownSeconds,
                ArmoredRiotArmorShredDurationSeconds,
                StalkerFlankAngleDegrees, StalkerAmbushSpeedMultiplier, StalkerAmbushDurationSeconds,
                StalkerAuditoryMemorySeconds, StalkerFlashlightGlintRangeMeters, StalkerFlashlightGlintMinDot,
                SignalHuskChargeTriggerMinMeters, SignalHuskChargeTriggerMaxMeters, SignalHuskChargeTelegraphSeconds,
                SignalHuskChargeSpeedMps, SignalHuskChargeDurationSeconds, SignalHuskChargeCooldownSeconds,
                SignalHuskWallSlamStunSeconds, SignalHuskShockwaveRadiusMeters, SignalHuskShockwaveDamage,
                SignalHuskShockwaveKnockbackMps, SignalHuskShockwaveCooldownSeconds, BleedDamagePerSecond);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "H:{0:F4}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6}|{7:F4}|{8}|{9}|{10:F4}|{11:F4}|{12}|{13:F4}|{14:F4}|{15:F4}|{16:F4}\n",
                AttackTokenCooldownSeconds, StrandedMonitorIntervalSeconds, StrandedMinDisplacementMeters,
                SpawnMinDistanceMeters, SpawnFrustumGuardRangeMeters, SpawnFrustumHalfAngleDegrees,
                LastThreeSprintThreshold, LastThreeSprintSpeedMps,
                NoiseDecoySalvageCost, NoiseDecoyMaxCharges, NoiseDecoyRadiusMeters, NoiseDecoyDurationSeconds,
                NoiseDecoyDetonationDamage, NoiseDecoyDetonationRadiusMeters, NoiseDecoyNavMeshClampMeters,
                NoiseDecoyAccelerateBeepFinalSeconds, DownedPlayerThreatWeight);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "I:{0:F4}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6:F4}|{7:F4}|{8:F4}|{9:F4}|{10:F4}|{11:F4}|{12:F4}|{13:F4}|{14:F4}|{15:F4}|{16:F4}|{17:F4}\n",
                StationInteractRangeMeters, ReviveInteractRangeMeters, InteractViewConeMinDot,
                BarricadeRepairHoldSeconds, BarricadeRepairQuickHandsMultiplier, BarricadeVaultRepairGraceSeconds,
                OverclockOverlayMaxDistanceMeters, BaseMaxHp, VanguardRigMaxHp,
                WeaponSwapDurationSeconds, QuickHandsMultiplier, BaseReviveDurationSeconds,
                FieldMedicReviveDurationSeconds, HpRegenDelayBaseSeconds, HpRegenDelayFieldMedicSeconds,
                HpRegenRatePerSecond, OverdriveMoveSpeedMultiplier, HollowPointArmorPenetration);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "O:{0:F4}|{1:F4}|{2:F4}|{3}|{4:F4}|{5:F4}|{6:F4}|{7}|{8}|{9}|{10}|{11:F4}|{12:F4}|{13}|{14:F4}|{15:F4}|{16:F4}|{17}|{18:F4}|{19:F4}|{20:F4}|{21:F4}|{22:F4}|{23:F4}|{24:F4}|{25:F4}|{26}|{27:F4}|{28:F4}|{29:F4}|{30:F4}\n",
                MaxArmorPoints, ArmorMeleeMitigationRatio, ArmorPlatePickupAmount, ArmorRefillSalvageCost,
                BandageDurationSeconds, BandageMoveSpeedMultiplier, PostReviveInvulnerabilitySeconds,
                ReviveRewardSp, SoloSelfReviveStartCharges, SoloSelfReviveMaxChargesPerMatch, SoloSelfReviveSalvageCost,
                SoloSelfReviveDisperseRadiusMeters, SoloSelfReviveDisperseDurationSeconds,
                LethalSalvageCost, FragBaseDamage, FragBlastRadiusMeters, FragFuseSeconds, FragWaveScaleStep,
                FragWaveScaleBonus, MolotovDps, MolotovDurationSeconds, MolotovRadiusMeters,
                IncendiaryProcChance, IncendiaryIcdSeconds, IncendiaryBurnDurationSeconds, IncendiaryBurnDpsRatio,
                IncendiarySpreadTargets, CryoSlowProcChance, CryoSlowIcdSeconds, ArcChainProcChance, ArmorShredProcChance);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "U:{0:F4}|{1:F4}|{2:F4}|{3}|{4}|{5:F4}|{6:F4}|{7:F4}|{8}|{9}|{10}|{11:F4}|{12:F4}|{13:F4}|{14:F4}|{15:F4}|{16:F4}|{17:F4}|{18:F4}|{19}|{20:F4}|{21:F4}|{22}|{23:F4}|{24:F4}|{25:F4}\n",
                SupplyBoxWonderWeaponWeight, SupplyBoxCycleDurationSeconds, SupplyBoxClaimWindowSeconds,
                SupplyBoxRelocateMinUses, SupplyBoxRelocateMaxUses, SupplyBoxRelocateTransitSeconds,
                PowerUpBaseDropChance, PowerUpPityStepPerKill,
                PowerUpMaxDropsPerWaveBase, PowerUpMaxDropsPerWaveHigh, PowerUpHighCapStartWave,
                PowerUpOrbLifetimeSeconds, PowerUpOrbBlinkFinalSeconds, PowerUpPickupRadiusMeters,
                PowerUpInteriorClampRadiusMeters, PowerUpHudBlinkFinalSeconds,
                DoubleSignalDurationSeconds, InstaDismemberDurationSeconds, InstaDismemberBossDamageMultiplier,
                CarpenterRewardSp, PowerSurgeDurationSeconds, PowerSurgeStaminaRegenMultiplier,
                ArenaTrapCostSp, ArenaTrapActiveSeconds, ArenaTrapCooldownSeconds, ArenaTrapBossStunSeconds);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "Q:{0}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6}|{7}|{8}|{9:F4}|{10:F4}|{11:F4}\n",
                RelayNodeCount, RelayDefenseRadiusMeters, RelayDefenseDurationSeconds,
                RelayExtraTeammateSpeedBonus, RelayPauseGraceSeconds, RelayDecayRatePerSecond,
                RelayRewardSp, RelayRewardSalvage, ExfilMinWave,
                ExfilSiegeDurationSeconds, ExfilOvertimeGraceSeconds, ExfilXpMultiplier);

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "E:{0}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5:F4}|{6:F4}\n",
                ExfilUnlockWave, ExfilVoteDurationSeconds, ExfilSiegeDurationSeconds,
                ExfilOvertimeGraceSeconds, ExfilSignalHuskSpawnAtRemainingSeconds,
                ExfilPadRadiusMeters, ExfilVictoryXpMultiplier);

            GetOverclockCost(OverclockTier.Tier1, out int oc1Sp, out int oc1Salv);
            GetOverclockCost(OverclockTier.Tier2, out int oc2Sp, out int oc2Salv);
            GetOverclockCost(OverclockTier.Tier3, out int oc3Sp, out int oc3Salv);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "R:{0:F4}|{1}|{2}|{3}|{4}|{5:F4}|{6:F4}|{7:F4}|{8:F4}|{9:F4}|{10:F4}|{11:F4}|{12:F4}|{13:F4}|{14:F4}|{15:F4}|{16:F4}|{17:F4}|{18:F4}|{19:F4}|{20:F4}|{21:F4}|{22:F4}|{23:F4}|{24:F4}|{25}|{26}|{27}|{28}|{29}|{30}|{31}|{32}|{33}|{34}|{35}|{36}|{37}|{38}|{39:F4}|{40:F4}|{41}|{42}|{43}|{44}|{45}\n",
                ArcDisruptorBaseDamage,
                ArcDisruptorMaxChainTargets, ArcDisruptorT1MaxChainTargets, ArcDisruptorT2MaxChainTargets, ArcDisruptorT3MaxChainTargets,
                ArcDisruptorChainRadiusMeters, ArcDisruptorT1ChainRadiusMeters, ArcDisruptorT2ChainRadiusMeters, ArcDisruptorT3ChainRadiusMeters,
                ArcDisruptorStunSeconds, ArcDisruptorT1StunSeconds, ArcDisruptorT2StunSeconds, ArcDisruptorT3StunSeconds,
                ArcDisruptorChainDamageFalloff, ArcDisruptorT1ChainDamageFalloff, ArcDisruptorT2ChainDamageFalloff, ArcDisruptorT3ChainDamageFalloff,
                ArcDisruptorBossStunScale,
                FireIntervalM9Seconds, FireIntervalRevolver357Seconds, FireIntervalCompact45Seconds,
                FireIntervalM870PumpSeconds, FireIntervalAr556CarbineSeconds, FireIntervalMk14ScoutSeconds, FireIntervalArcDisruptorSeconds,
                oc1Sp, oc1Salv, oc2Sp, oc2Salv, oc3Sp, oc3Salv,
                AshCreekDoorStartToNorthDepotCostSp, AshCreekDoorStartToSouthGasCostSp,
                AshCreekDoorNorthDepotToCourtyardCostSp, AshCreekDoorSouthGasToCourtyardCostSp,
                AshCreekDoorCourtyardToNorthRelayCostSp, AshCreekDoorCourtyardToSublevelBunkerCostSp,
                AshCreekShortcutNorthRelayToNorthDepotCostSp, AshCreekShortcutSublevelBunkerToSouthGasCostSp,
                WaveSalvageEscalationStartWave, WaveSalvageMidPeakScale, WaveSalvageLateTaperScale,
                WaveSalvageMidTierWave, WaveSalvageMidTierAmountBonus, WaveSalvageHighTierWave, WaveSalvageHighTierAmountBonus);

            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                    hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return new CatalogChecksum(hex.ToString());
            }
        }

        /// <summary>
        /// Locale-invariant SHA-256 checksum covering Map 1 (Ash Creek) zone, door, shortcut,
        /// and spawn topology configuration while preserving ComputeChecksum() G2 parity.
        /// </summary>
        public CatalogChecksum ComputeAshCreekTopologyChecksum()
        {
            var sb = new StringBuilder(1024);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "LS-CZ-MAP1-S039|{0}|{1:F4}|{2:F4}|{3:F4}|{4:F4}|{5}|{6}|{7}|{8}|{9}|{10}|{11}|{12}|{13}|{14}\n",
                AshCreekMapId,
                AshCreekArenaExtentMeters,
                AshCreekMinCorridorWidthMeters,
                AshCreekMinKitingRingDiameterMeters,
                AshCreekDoorOpeningWidthMeters,
                AshCreekZoneCount,
                AshCreekBarricadeWindowCount,
                AshCreekZoneDoorCount,
                AshCreekShortcutCount,
                AshCreekElectricTrapCount,
                AshCreekPowerGeneratorCount,
                AshCreekPerkPedestalCount,
                AshCreekOverclockStationCount,
                AshCreekSupplyBoxAnchorCount,
                AshCreekRelayNodeCount);

            var zones = new List<ArenaZoneConfigSpec>(_ashCreekZones);
            zones.Sort((a, b) => a.ZoneIndex.CompareTo(b.ZoneIndex));
            for (int i = 0; i < zones.Count; i++)
            {
                ArenaZoneConfigSpec z = zones[i];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "AZ:{0}|{1}|{2}|{3}|",
                    z.ZoneIndex,
                    z.ZoneId,
                    z.StartsUnlocked ? 1 : 0,
                    z.BarricadeWindowCount);

                for (int c = 0; c < z.ConnectedZoneIndices.Count; c++)
                {
                    if (c > 0) sb.Append(',');
                    sb.Append(z.ConnectedZoneIndices[c].ToString(CultureInfo.InvariantCulture));
                }
                sb.Append('\n');
            }

            var doors = new List<ArenaDoorConfigSpec>(_ashCreekDoors);
            doors.Sort((a, b) => string.CompareOrdinal(a.DoorId, b.DoorId));
            for (int i = 0; i < doors.Count; i++)
            {
                ArenaDoorConfigSpec d = doors[i];
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "AD:{0}|{1}|{2}|{3}|{4}|{5}|{6:F4}\n",
                    d.DoorId,
                    d.FromZoneIndex,
                    d.ToZoneIndex,
                    d.TargetZoneId,
                    d.CostSp,
                    d.IsShortcut ? 1 : 0,
                    d.OpeningWidthMeters);
            }

            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                var hex = new StringBuilder(64);
                for (int i = 0; i < hash.Length; i++)
                    hex.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return new CatalogChecksum(hex.ToString());
            }
        }
    }
}
