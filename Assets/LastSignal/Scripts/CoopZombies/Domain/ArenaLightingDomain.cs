using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum ArenaLightingState : byte
    {
        PowerOff = 0,
        PowerOn = 1,
        Blackout = 2,
        Exfil = 3
    }

    public enum LightingQualityPreset : byte
    {
        Low = 0,
        Medium = 1,
        High = 2
    }

    public readonly struct RgbColor
    {
        public readonly float R;
        public readonly float G;
        public readonly float B;

        public RgbColor(float r, float g, float b)
        {
            R = r;
            G = g;
            B = b;
        }

        public static RgbColor Lerp(RgbColor a, RgbColor b, float t)
        {
            float clamped = ArenaLightingDomain.Clamp01(t);
            return new RgbColor(
                a.R + (b.R - a.R) * clamped,
                a.G + (b.G - a.G) * clamped,
                a.B + (b.B - a.B) * clamped);
        }
    }

    public readonly struct ArenaLightingProfileSpec
    {
        public readonly ArenaLightingState State;
        public readonly float MoonlightIntensity;
        public readonly RgbColor MoonlightColor;
        public readonly float AmbientIntensity;
        public readonly RgbColor AmbientColor;
        public readonly float FogDensity;
        public readonly RgbColor FogColor;
        public readonly float FloodlightIntensityScale;
        public readonly RgbColor FloodlightColor;
        public readonly float FloodlightEmissiveIntensity;
        public readonly float StalkerEyeEmissiveMultiplier;
        public readonly float ExfilBeaconEmissiveMultiplier;
        public readonly float PostExposure;
        public readonly float Contrast;
        public readonly float Saturation;
        public readonly RgbColor ColorFilter;
        public readonly float VignetteIntensity;
        public readonly float VignetteSmoothness;
        public readonly float BloomThreshold;
        public readonly float BloomIntensity;
        public readonly float BloomScatter;

        public ArenaLightingProfileSpec(
            ArenaLightingState state,
            float moonlightIntensity,
            RgbColor moonlightColor,
            float ambientIntensity,
            RgbColor ambientColor,
            float fogDensity,
            RgbColor fogColor,
            float floodlightIntensityScale,
            RgbColor floodlightColor,
            float floodlightEmissiveIntensity,
            float stalkerEyeEmissiveMultiplier,
            float exfilBeaconEmissiveMultiplier,
            float postExposure,
            float contrast,
            float saturation,
            RgbColor colorFilter,
            float vignetteIntensity,
            float vignetteSmoothness,
            float bloomThreshold,
            float bloomIntensity,
            float bloomScatter)
        {
            State = state;
            MoonlightIntensity = moonlightIntensity;
            MoonlightColor = moonlightColor;
            AmbientIntensity = ambientIntensity;
            AmbientColor = ambientColor;
            FogDensity = fogDensity;
            FogColor = fogColor;
            FloodlightIntensityScale = floodlightIntensityScale;
            FloodlightColor = floodlightColor;
            FloodlightEmissiveIntensity = floodlightEmissiveIntensity;
            StalkerEyeEmissiveMultiplier = stalkerEyeEmissiveMultiplier;
            ExfilBeaconEmissiveMultiplier = exfilBeaconEmissiveMultiplier;
            PostExposure = postExposure;
            Contrast = contrast;
            Saturation = saturation;
            ColorFilter = colorFilter;
            VignetteIntensity = vignetteIntensity;
            VignetteSmoothness = vignetteSmoothness;
            BloomThreshold = bloomThreshold;
            BloomIntensity = bloomIntensity;
            BloomScatter = bloomScatter;
        }
    }

    public readonly struct FlashlightQualitySpec
    {
        public readonly LightingQualityPreset Preset;
        public readonly bool LightEnabled;
        public readonly float IntensityMultiplier;
        public readonly float RangeMeters;
        public readonly float SpotAngleDegrees;
        public readonly bool ShadowsEnabled;
        public readonly bool VolumetricFogEnabled;
        public readonly int VolumetricQualityTier;

        public FlashlightQualitySpec(
            LightingQualityPreset preset,
            bool lightEnabled,
            float intensityMultiplier,
            float rangeMeters,
            float spotAngleDegrees,
            bool shadowsEnabled,
            bool volumetricFogEnabled,
            int volumetricQualityTier)
        {
            Preset = preset;
            LightEnabled = lightEnabled;
            IntensityMultiplier = intensityMultiplier;
            RangeMeters = rangeMeters;
            SpotAngleDegrees = spotAngleDegrees;
            ShadowsEnabled = shadowsEnabled;
            VolumetricFogEnabled = volumetricFogEnabled;
            VolumetricQualityTier = volumetricQualityTier;
        }
    }

    /// <summary>
    /// Pure C# deterministic lighting state resolver, profile table, storm/exfil waveform evaluators,
    /// photosensitive safety clamps, and 4-player flashlight cross-quality invariants (S033).
    /// </summary>
    public static class ArenaLightingDomain
    {
        public const int MaxPlayerFlashlights = 4;
        public const float DefaultTransitionDurationSeconds = 1.25f;
        public const float PhotosensitiveBlackoutMinScale = 0.72f;
        public const float PhotosensitiveBlackoutMaxScale = 1.00f;
        public const float PhotosensitiveExfilMinPulse = 0.68f;
        public const float PhotosensitiveExfilMaxPulse = 1.00f;

        private static readonly ArenaLightingProfileSpec PowerOffSpec = new ArenaLightingProfileSpec(
            ArenaLightingState.PowerOff,
            moonlightIntensity: 0.10f,
            moonlightColor: new RgbColor(0.48f, 0.62f, 0.84f),
            ambientIntensity: 0.48f,
            ambientColor: new RgbColor(0.042f, 0.052f, 0.072f), // #0B0D12
            fogDensity: 0.022f,
            fogColor: new RgbColor(0.024f, 0.031f, 0.044f), // #06080B
            floodlightIntensityScale: 0.0f,
            floodlightColor: new RgbColor(0.220f, 0.741f, 0.973f),
            floodlightEmissiveIntensity: 0.10f,
            stalkerEyeEmissiveMultiplier: 2.6f,
            exfilBeaconEmissiveMultiplier: 0.0f,
            postExposure: 0.02f,
            contrast: 14f,
            saturation: -6f,
            colorFilter: new RgbColor(0.95f, 0.97f, 1.00f),
            vignetteIntensity: 0.28f,
            vignetteSmoothness: 0.46f,
            bloomThreshold: 1.10f,
            bloomIntensity: 0.32f,
            bloomScatter: 0.64f);

        private static readonly ArenaLightingProfileSpec PowerOnSpec = new ArenaLightingProfileSpec(
            ArenaLightingState.PowerOn,
            moonlightIntensity: 0.14f,
            moonlightColor: new RgbColor(0.58f, 0.74f, 0.92f),
            ambientIntensity: 0.68f,
            ambientColor: new RgbColor(0.075f, 0.095f, 0.125f), // #131820
            fogDensity: 0.014f,
            fogColor: new RgbColor(0.038f, 0.055f, 0.082f),
            floodlightIntensityScale: 1.0f,
            floodlightColor: new RgbColor(0.220f, 0.741f, 0.973f),
            floodlightEmissiveIntensity: 2.10f,
            stalkerEyeEmissiveMultiplier: 1.9f,
            exfilBeaconEmissiveMultiplier: 0.0f,
            postExposure: 0.12f,
            contrast: 16f,
            saturation: 4f,
            colorFilter: new RgbColor(0.97f, 0.99f, 1.00f),
            vignetteIntensity: 0.22f,
            vignetteSmoothness: 0.34f,
            bloomThreshold: 1.05f,
            bloomIntensity: 0.36f,
            bloomScatter: 0.65f);

        private static readonly ArenaLightingProfileSpec BlackoutSpec = new ArenaLightingProfileSpec(
            ArenaLightingState.Blackout,
            moonlightIntensity: 0.06f,
            moonlightColor: new RgbColor(0.40f, 0.54f, 0.78f),
            ambientIntensity: 0.32f,
            ambientColor: new RgbColor(0.028f, 0.036f, 0.054f), // #07090E
            fogDensity: 0.028f,
            fogColor: new RgbColor(0.018f, 0.024f, 0.036f), // #050609
            floodlightIntensityScale: 0.22f,
            floodlightColor: new RgbColor(0.28f, 0.64f, 0.92f),
            floodlightEmissiveIntensity: 0.45f,
            stalkerEyeEmissiveMultiplier: 4.2f,
            exfilBeaconEmissiveMultiplier: 0.0f,
            postExposure: -0.08f,
            contrast: 18f,
            saturation: -12f,
            colorFilter: new RgbColor(0.88f, 0.92f, 1.00f),
            vignetteIntensity: 0.34f,
            vignetteSmoothness: 0.48f,
            bloomThreshold: 1.05f,
            bloomIntensity: 0.42f,
            bloomScatter: 0.66f);

        private static readonly ArenaLightingProfileSpec ExfilSpec = new ArenaLightingProfileSpec(
            ArenaLightingState.Exfil,
            moonlightIntensity: 0.10f,
            moonlightColor: new RgbColor(0.48f, 0.74f, 0.78f),
            ambientIntensity: 0.46f,
            ambientColor: new RgbColor(0.045f, 0.088f, 0.078f),
            fogDensity: 0.020f,
            fogColor: new RgbColor(0.028f, 0.068f, 0.054f),
            floodlightIntensityScale: 0.65f,
            floodlightColor: new RgbColor(0.18f, 0.88f, 0.44f),
            floodlightEmissiveIntensity: 1.75f,
            stalkerEyeEmissiveMultiplier: 2.4f,
            exfilBeaconEmissiveMultiplier: 2.4f,
            postExposure: -0.04f,
            contrast: 18f,
            saturation: 6f,
            colorFilter: new RgbColor(0.90f, 1.00f, 0.94f),
            vignetteIntensity: 0.30f,
            vignetteSmoothness: 0.36f,
            bloomThreshold: 0.90f,
            bloomIntensity: 0.55f,
            bloomScatter: 0.70f);

        public static ArenaLightingState ResolveState(MatchPhase phase, bool isPowerOn)
        {
            switch (phase)
            {
                case MatchPhase.BlackoutWave:
                    return ArenaLightingState.Blackout;
                case MatchPhase.ExfilSiege:
                case MatchPhase.VictoryExfil:
                    return ArenaLightingState.Exfil;
                default:
                    return isPowerOn ? ArenaLightingState.PowerOn : ArenaLightingState.PowerOff;
            }
        }

        public static ArenaLightingProfileSpec GetProfileSpec(ArenaLightingState state)
        {
            switch (state)
            {
                case ArenaLightingState.PowerOn:
                    return PowerOnSpec;
                case ArenaLightingState.Blackout:
                    return BlackoutSpec;
                case ArenaLightingState.Exfil:
                    return ExfilSpec;
                case ArenaLightingState.PowerOff:
                default:
                    return PowerOffSpec;
            }
        }

        public static float GetStalkerEyeEmissiveMultiplier(ArenaLightingState state)
        {
            return GetProfileSpec(state).StalkerEyeEmissiveMultiplier;
        }

        public static float EvaluateBlackoutFlicker(float timeSeconds, bool reducedMotionOrPhotosensitive)
        {
            float safeTime = SanitizeTime(timeSeconds);
            if (reducedMotionOrPhotosensitive)
            {
                float slowWave = 0.5f + 0.5f * (float)Math.Sin(safeTime * (2.0 * Math.PI * 0.35));
                return Lerp(PhotosensitiveBlackoutMinScale, PhotosensitiveBlackoutMaxScale, slowWave);
            }

            double primary = 0.5 + 0.5 * Math.Sin(safeTime * 11.5);
            double harmonic = 0.5 + 0.5 * Math.Sin(safeTime * 27.3 + 1.1);
            double stormWindow = 0.5 + 0.5 * Math.Sin(safeTime * 2.1);

            float raw = (float)(0.20 + 0.45 * primary + 0.20 * harmonic + 0.15 * stormWindow);
            if (stormWindow < 0.14)
                raw *= 0.45f;

            return Clamp(raw, 0.12f, 1.00f);
        }

        public static float EvaluateExfilStrobe(float timeSeconds, bool reducedMotionOrPhotosensitive)
        {
            float safeTime = SanitizeTime(timeSeconds);
            if (reducedMotionOrPhotosensitive)
            {
                float slowWave = 0.5f + 0.5f * (float)Math.Sin(safeTime * (2.0 * Math.PI * 0.40));
                return Lerp(PhotosensitiveExfilMinPulse, PhotosensitiveExfilMaxPulse, slowWave);
            }

            double phase = (safeTime * 1.8) % 1.0;
            double shaped = 0.5 - 0.5 * Math.Cos(phase * (2.0 * Math.PI));
            double sharpened = shaped * shaped;
            return Clamp((float)(0.15 + 0.85 * sharpened), 0.15f, 1.00f);
        }

        public static FlashlightQualitySpec GetFlashlightQualitySpec(LightingQualityPreset preset, bool isLocalPlayer = true)
        {
            float range = isLocalPlayer ? 30f : 24f;
            float spotAngle = isLocalPlayer ? 60f : 52f;

            switch (preset)
            {
                case LightingQualityPreset.Low:
                    return new FlashlightQualitySpec(
                        LightingQualityPreset.Low,
                        lightEnabled: true,
                        intensityMultiplier: 1.0f,
                        rangeMeters: range,
                        spotAngleDegrees: spotAngle,
                        shadowsEnabled: false,
                        volumetricFogEnabled: false,
                        volumetricQualityTier: 0);

                case LightingQualityPreset.Medium:
                    return new FlashlightQualitySpec(
                        LightingQualityPreset.Medium,
                        lightEnabled: true,
                        intensityMultiplier: 1.0f,
                        rangeMeters: range,
                        spotAngleDegrees: spotAngle,
                        shadowsEnabled: isLocalPlayer,
                        volumetricFogEnabled: true,
                        volumetricQualityTier: 1);

                case LightingQualityPreset.High:
                default:
                    return new FlashlightQualitySpec(
                        LightingQualityPreset.High,
                        lightEnabled: true,
                        intensityMultiplier: 1.0f,
                        rangeMeters: range,
                        spotAngleDegrees: spotAngle,
                        shadowsEnabled: isLocalPlayer,
                        volumetricFogEnabled: true,
                        volumetricQualityTier: 2);
            }
        }

        public static float SmoothStep01(float t)
        {
            float c = Clamp01(t);
            return c * c * (3f - 2f * c);
        }

        public static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
                return 0f;
            if (value >= 1f)
                return 1f;
            return value;
        }

        private static float SanitizeTime(float timeSeconds)
        {
            if (float.IsNaN(timeSeconds) || float.IsInfinity(timeSeconds))
                return 0f;
            return timeSeconds < 0f ? -timeSeconds : timeSeconds;
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Clamp01(t);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (float.IsNaN(value) || value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }
    }
}
