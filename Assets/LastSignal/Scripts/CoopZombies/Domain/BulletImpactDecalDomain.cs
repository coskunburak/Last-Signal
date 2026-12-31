using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum BulletDecalRole : byte
    {
        StandardEmbed = 0,
        RicochetGouge = 1,
        PenetrationEntry = 2,
        PenetrationExit = 3,
        ShotgunClusterCenter = 4,
        ShotgunClusterSatellite = 5
    }

    public enum BulletDecalAtlasCategory : byte
    {
        Concrete = 0,
        Metal = 1,
        Wood = 2,
        SpecialBlast = 3,
        Glass = 4
    }

    public readonly struct BulletDecalBudgetSpec
    {
        public LightingQualityPreset Preset { get; }
        public int MaxStandardDecals { get; }
        public int MaxCoolingGlowDecals { get; }
        public float HoldDurationSec { get; }
        public float FadeDurationSec { get; }
        public bool CoolingGlowEnabled { get; }

        public int TotalDecalBudget => MaxStandardDecals + MaxCoolingGlowDecals;

        public BulletDecalBudgetSpec(
            LightingQualityPreset preset,
            int maxStandardDecals,
            int maxCoolingGlowDecals,
            float holdDurationSec,
            float fadeDurationSec,
            bool coolingGlowEnabled)
        {
            Preset = preset;
            MaxStandardDecals = maxStandardDecals;
            MaxCoolingGlowDecals = maxCoolingGlowDecals;
            HoldDurationSec = holdDurationSec;
            FadeDurationSec = fadeDurationSec;
            CoolingGlowEnabled = coolingGlowEnabled;
        }
    }

    public readonly struct BulletDecalPlan
    {
        public BulletDecalAtlasCategory AtlasCategory { get; }
        public int TileIndex { get; }
        public float WidthMeters { get; }
        public float LengthMeters { get; }
        public bool UseCoolingSlot { get; }
        public float HeatGlowDurationSec { get; }
        public bool IsCyanArcGlow { get; }

        public BulletDecalPlan(
            BulletDecalAtlasCategory atlasCategory,
            int tileIndex,
            float widthMeters,
            float lengthMeters,
            bool useCoolingSlot,
            float heatGlowDurationSec,
            bool isCyanArcGlow)
        {
            AtlasCategory = atlasCategory;
            TileIndex = tileIndex;
            WidthMeters = widthMeters;
            LengthMeters = lengthMeters;
            UseCoolingSlot = useCoolingSlot;
            HeatGlowDurationSec = heatGlowDurationSec;
            IsCyanArcGlow = isCyanArcGlow;
        }
    }

    public static class BulletImpactDecalDomain
    {
        public const float CumulativeSpallRadiusMeters = 0.14f;
        public const int CumulativeSpallThresholdHits = 3;
        public const float CumulativeSpallExpansionFactor = 1.28f;
        public const float CumulativeSpallMaxDiameterMeters = 0.26f;
        public const float ShotgunSatelliteMinDistanceFromCenterMeters = 0.14f;
        public const int CumulativeConcreteSpallTileIndex = 3;

        public static BulletDecalBudgetSpec GetQualityBudget(LightingQualityPreset preset)
        {
            switch (preset)
            {
                case LightingQualityPreset.Low:
                    return new BulletDecalBudgetSpec(
                        LightingQualityPreset.Low,
                        maxStandardDecals: 24,
                        maxCoolingGlowDecals: 0,
                        holdDurationSec: 12f,
                        fadeDurationSec: 4f,
                        coolingGlowEnabled: false);

                case LightingQualityPreset.Medium:
                    return new BulletDecalBudgetSpec(
                        LightingQualityPreset.Medium,
                        maxStandardDecals: 40,
                        maxCoolingGlowDecals: 8,
                        holdDurationSec: 25f,
                        fadeDurationSec: 8f,
                        coolingGlowEnabled: true);

                case LightingQualityPreset.High:
                default:
                    return new BulletDecalBudgetSpec(
                        LightingQualityPreset.High,
                        maxStandardDecals: 80,
                        maxCoolingGlowDecals: 16,
                        holdDurationSec: 40f,
                        fadeDurationSec: 10f,
                        coolingGlowEnabled: true);
            }
        }

        public static BulletDecalPlan ResolveDecalPlan(
            in WeaponCaliberPhysicsSpec caliber,
            BallisticSurfaceKind surface,
            BulletDecalRole role,
            float grazingAngleDeg,
            uint seed,
            AmmoModType ammoMod = AmmoModType.None)
        {
            bool isCyanArc = caliber.IsEnergyScorch || ammoMod == AmmoModType.ArcChain;
            bool hasHotAmmoMod = ammoMod == AmmoModType.Incendiary || ammoMod == AmmoModType.ArcChain;
            float glowDuration = caliber.HeatGlowDurationSec;

            if (caliber.IsEnergyScorch)
            {
                float arcDiam = Math.Max(0.18f, caliber.BaseDecalRadiusMeters * 2.2f);
                return new BulletDecalPlan(
                    BulletDecalAtlasCategory.SpecialBlast,
                    tileIndex: 3,
                    widthMeters: arcDiam,
                    lengthMeters: arcDiam,
                    useCoolingSlot: true,
                    heatGlowDurationSec: Math.Max(1.5f, glowDuration),
                    isCyanArcGlow: true);
            }

            if (role == BulletDecalRole.ShotgunClusterCenter)
            {
                float clusterDiam = 0.435f;
                bool useCooling = glowDuration > 0.1f || hasHotAmmoMod;
                return new BulletDecalPlan(
                    BulletDecalAtlasCategory.SpecialBlast,
                    tileIndex: (int)(seed & 1u),
                    widthMeters: clusterDiam,
                    lengthMeters: clusterDiam,
                    useCoolingSlot: useCooling,
                    heatGlowDurationSec: glowDuration,
                    isCyanArcGlow: isCyanArc);
            }

            if (role == BulletDecalRole.ShotgunClusterSatellite)
            {
                float satDiam = 0.068f + ((seed & 3u) * 0.003f);
                return new BulletDecalPlan(
                    MapSurfaceToAtlasCategory(surface),
                    tileIndex: (int)(seed & 1u),
                    widthMeters: satDiam,
                    lengthMeters: satDiam,
                    useCoolingSlot: false,
                    heatGlowDurationSec: 0f,
                    isCyanArcGlow: false);
            }

            if (role == BulletDecalRole.RicochetGouge)
            {
                float gougeWidth = Math.Max(0.06f, caliber.BaseDecalRadiusMeters * 1.4f);
                float elongation = BallisticMaterialPhysicsDomain.ComputeObliqueGougeElongation(
                    grazingAngleDeg, isRicochet: true);
                float gougeLength = gougeWidth * elongation;
                bool useCooling = surface == BallisticSurfaceKind.Metal || glowDuration > 0.1f || hasHotAmmoMod;
                return new BulletDecalPlan(
                    BulletDecalAtlasCategory.SpecialBlast,
                    tileIndex: 2,
                    widthMeters: gougeWidth,
                    lengthMeters: gougeLength,
                    useCoolingSlot: useCooling,
                    heatGlowDurationSec: useCooling ? Math.Max(0.45f, glowDuration) : 0f,
                    isCyanArcGlow: isCyanArc);
            }

            BulletDecalAtlasCategory category = MapSurfaceToAtlasCategory(surface);
            float baseDiameter = Math.Max(0.06f, caliber.BaseDecalRadiusMeters * 2f);
            if (role == BulletDecalRole.PenetrationExit)
                baseDiameter *= 1.40f;

            int tile = SelectTileForCaliberAndSurface(in caliber, category, seed);
            bool useStandardCooling =
                (surface == BallisticSurfaceKind.Metal && glowDuration > 0.1f) ||
                hasHotAmmoMod;

            return new BulletDecalPlan(
                category,
                tileIndex: tile,
                widthMeters: baseDiameter,
                lengthMeters: baseDiameter,
                useCoolingSlot: useStandardCooling,
                heatGlowDurationSec: useStandardCooling ? Math.Max(0.45f, glowDuration) : 0f,
                isCyanArcGlow: isCyanArc);
        }

        public static BulletDecalAtlasCategory MapSurfaceToAtlasCategory(BallisticSurfaceKind surface)
        {
            switch (surface)
            {
                case BallisticSurfaceKind.Metal:
                    return BulletDecalAtlasCategory.Metal;
                case BallisticSurfaceKind.Wood:
                    return BulletDecalAtlasCategory.Wood;
                case BallisticSurfaceKind.Glass:
                    return BulletDecalAtlasCategory.Glass;
                case BallisticSurfaceKind.Concrete:
                case BallisticSurfaceKind.Asphalt:
                case BallisticSurfaceKind.Plaster:
                case BallisticSurfaceKind.Dirt:
                default:
                    return BulletDecalAtlasCategory.Concrete;
            }
        }

        public static float EvaluateHeatGlow01(float ageSec, float glowDurationSec)
        {
            if (float.IsNaN(ageSec) || float.IsNaN(glowDurationSec) || glowDurationSec <= 0.0001f)
                return 0f;
            if (ageSec <= 0f)
                return 1f;
            if (ageSec >= glowDurationSec)
                return 0f;

            float remaining01 = 1f - (ageSec / glowDurationSec);
            return (float)Math.Pow(remaining01, 2.1);
        }

        public static float EvaluateFadeFactor01(float ageSec, float holdDurationSec, float fadeDurationSec)
        {
            if (float.IsNaN(ageSec) || ageSec <= 0f)
                return 1f;
            if (ageSec <= holdDurationSec)
                return 1f;
            if (fadeDurationSec <= 0.0001f)
                return 0f;

            float t = (ageSec - holdDurationSec) / fadeDurationSec;
            if (t >= 1f)
                return 0f;
            return 1f - t;
        }

        public static bool IsSpallEligibleSurface(BallisticSurfaceKind surface)
        {
            return surface == BallisticSurfaceKind.Concrete ||
                   surface == BallisticSurfaceKind.Asphalt ||
                   surface == BallisticSurfaceKind.Plaster;
        }

        public static float ComputeUpgradedSpallDiameter(float currentDiameter)
        {
            if (float.IsNaN(currentDiameter) || currentDiameter <= 0f)
                return 0.14f;
            return Math.Min(CumulativeSpallMaxDiameterMeters, currentDiameter * CumulativeSpallExpansionFactor);
        }

        public static void GetAtlasTileUvBias(int tileIndex, out float biasX, out float biasY)
        {
            int clamped = tileIndex & 3;
            biasX = (clamped & 1) != 0 ? 0.5f : 0f;
            biasY = (clamped & 2) != 0 ? 0.5f : 0f;
        }

        private static int SelectTileForCaliberAndSurface(
            in WeaponCaliberPhysicsSpec caliber,
            BulletDecalAtlasCategory category,
            uint seed)
        {
            if (category == BulletDecalAtlasCategory.Concrete || category == BulletDecalAtlasCategory.Metal)
            {
                switch (caliber.CaliberClass)
                {
                    case WeaponCaliberClass.LightPistol9mm:
                    case WeaponCaliberClass.Shotgun12GaugeBuckshot:
                        return 0;
                    case WeaponCaliberClass.HeavySubsonic45:
                    case WeaponCaliberClass.IntermediateRifle556:
                        return 1;
                    case WeaponCaliberClass.Magnum357:
                    case WeaponCaliberClass.BattleRifle762:
                        return 2;
                    default:
                        return (int)(seed & 3u);
                }
            }

            return (int)(seed & 3u);
        }
    }
}
