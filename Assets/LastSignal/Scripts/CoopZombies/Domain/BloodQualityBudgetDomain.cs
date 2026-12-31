using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct BloodQualityBudgetSpec
    {
        public readonly LightingQualityPreset Preset;
        public readonly int MaxPrimaryDecals;
        public readonly int MaxDripDecals;
        public readonly int MaxWallDripDecals;
        public readonly int MaxBleedTrailDecals;
        public readonly float DefaultHoldDurationSec;
        public readonly float DefaultFadeDurationSec;
        public readonly bool WallDripsEnabled;
        public readonly bool BleedTrailsEnabled;
        public readonly bool BallisticSplatterEnabled;

        public int TotalMaxActiveDecals =>
            MaxPrimaryDecals + MaxDripDecals + MaxWallDripDecals + MaxBleedTrailDecals;

        public BloodQualityBudgetSpec(
            LightingQualityPreset preset,
            int maxPrimaryDecals,
            int maxDripDecals,
            int maxWallDripDecals,
            int maxBleedTrailDecals,
            float defaultHoldDurationSec,
            float defaultFadeDurationSec,
            bool wallDripsEnabled,
            bool bleedTrailsEnabled,
            bool ballisticSplatterEnabled)
        {
            Preset = preset;
            MaxPrimaryDecals = maxPrimaryDecals;
            MaxDripDecals = maxDripDecals;
            MaxWallDripDecals = maxWallDripDecals;
            MaxBleedTrailDecals = maxBleedTrailDecals;
            DefaultHoldDurationSec = defaultHoldDurationSec;
            DefaultFadeDurationSec = defaultFadeDurationSec;
            WallDripsEnabled = wallDripsEnabled;
            BleedTrailsEnabled = bleedTrailsEnabled;
            BallisticSplatterEnabled = ballisticSplatterEnabled;
        }
    }

    /// <summary>
    /// Pure C# quality-tier cap and battlefield persistence resolver for unified blood decals.
    /// Zero UnityEngine references, zero allocations.
    /// </summary>
    public static class BloodQualityBudgetDomain
    {
        public static BloodQualityBudgetSpec GetBudget(LightingQualityPreset preset)
        {
            switch (preset)
            {
                case LightingQualityPreset.Low:
                    return new BloodQualityBudgetSpec(
                        LightingQualityPreset.Low,
                        maxPrimaryDecals: 12,
                        maxDripDecals: 12,
                        maxWallDripDecals: 0,
                        maxBleedTrailDecals: 0,
                        defaultHoldDurationSec: 15.0f,
                        defaultFadeDurationSec: 5.0f,
                        wallDripsEnabled: false,
                        bleedTrailsEnabled: false,
                        ballisticSplatterEnabled: true);

                case LightingQualityPreset.Medium:
                    return new BloodQualityBudgetSpec(
                        LightingQualityPreset.Medium,
                        maxPrimaryDecals: 16,
                        maxDripDecals: 20,
                        maxWallDripDecals: 12,
                        maxBleedTrailDecals: 12,
                        defaultHoldDurationSec: 30.0f,
                        defaultFadeDurationSec: 10.0f,
                        wallDripsEnabled: true,
                        bleedTrailsEnabled: true,
                        ballisticSplatterEnabled: true);

                case LightingQualityPreset.High:
                default:
                    return new BloodQualityBudgetSpec(
                        LightingQualityPreset.High,
                        maxPrimaryDecals: 24,
                        maxDripDecals: 36,
                        maxWallDripDecals: 24,
                        maxBleedTrailDecals: 36,
                        defaultHoldDurationSec: 45.0f,
                        defaultFadeDurationSec: 15.0f,
                        wallDripsEnabled: true,
                        bleedTrailsEnabled: true,
                        ballisticSplatterEnabled: true);
            }
        }
    }
}
