using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum FlashlightFaultKind : byte
    {
        None = 0,
        MeleeHitJolt = 1,
        BossRoarSurge = 2,
        PowerOutagePulse = 3
    }

    public enum ArenaFogMood : byte
    {
        AshCreekIndustrial = 0,
        PineRidgeForest = 1,
        BlackwaterClinic = 2
    }

    public readonly struct FlashlightOutputState
    {
        public readonly bool IsEnabled;
        public readonly float IntensityMultiplier;
        public readonly float SpotAngleDegrees;
        public readonly float RangeMeters;
        public readonly float VolumetricScatter;

        public FlashlightOutputState(
            bool isEnabled,
            float intensityMultiplier,
            float spotAngleDegrees,
            float rangeMeters,
            float volumetricScatter)
        {
            IsEnabled = isEnabled;
            IntensityMultiplier = intensityMultiplier;
            SpotAngleDegrees = spotAngleDegrees;
            RangeMeters = rangeMeters;
            VolumetricScatter = volumetricScatter;
        }
    }

    public readonly struct ArenaFogProfileSpec
    {
        public readonly float Density;
        public readonly float Anisotropy;
        public readonly float Scattering;
        public readonly float MaxDistanceMeters;

        public ArenaFogProfileSpec(float density, float anisotropy, float scattering, float maxDistanceMeters)
        {
            Density = density;
            Anisotropy = anisotropy;
            Scattering = scattering;
            MaxDistanceMeters = maxDistanceMeters;
        }
    }

    /// <summary>
    /// Deterministic state machine for weapon-mounted tactical flashlight beam focus,
    /// combat fault flicker, photosensitivity safety, and per-map volumetric fog presets.
    /// </summary>
    public sealed class TacticalFlashlightDomain
    {
        public const float HipSpotAngleDegrees = 60f;
        public const float AdsSpotAngleDegrees = 42f;
        public const float HipRangeMeters = 30f;
        public const float AdsRangeMeters = 36f;
        public const float MinToggleCooldownSeconds = 0.12f;
        public const float HipIntensityMultiplier = 1.00f;
        public const float AdsIntensityMultiplier = 1.18f;
        public const float HipVolumetricScatter = 0.85f;
        public const float AdsVolumetricScatter = 1.00f;
        public const float MeleeHitJoltDurationSeconds = 0.18f;
        public const float BossRoarSurgeDurationSeconds = 0.45f;
        public const float PowerOutagePulseDurationSeconds = 0.70f;
        public const float AccessibilityMinIntensityMultiplier = 0.85f;

        private bool _isOn = true;
        private float _lastToggleTime = -10f;
        private FlashlightFaultKind _activeFault = FlashlightFaultKind.None;
        private float _faultStartTime = -1f;
        private float _faultEndTime = -1f;
        private float _faultDuration;

        public bool IsOn => _isOn;
        public FlashlightFaultKind ActiveFault => _activeFault;

        public bool TryToggle(float simTime)
        {
            if (float.IsNaN(simTime) || float.IsInfinity(simTime))
                return false;

            if (simTime - _lastToggleTime < MinToggleCooldownSeconds)
                return false;

            _isOn = !_isOn;
            _lastToggleTime = simTime;
            return true;
        }

        public void SetEnabled(bool enabled)
        {
            _isOn = enabled;
        }

        public void TriggerFault(FlashlightFaultKind kind, float simTime)
        {
            if (float.IsNaN(simTime) || float.IsInfinity(simTime))
                return;

            if (kind == FlashlightFaultKind.None)
            {
                _activeFault = FlashlightFaultKind.None;
                _faultStartTime = -1f;
                _faultEndTime = -1f;
                _faultDuration = 0f;
                return;
            }

            float duration = GetFaultDurationSeconds(kind);
            float candidateEnd = simTime + duration;
            if (_activeFault == FlashlightFaultKind.None || simTime >= _faultEndTime || candidateEnd >= _faultEndTime)
            {
                _activeFault = kind;
                _faultStartTime = simTime;
                _faultDuration = duration;
                _faultEndTime = candidateEnd;
            }
        }

        public FlashlightOutputState Evaluate(
            float simTime,
            float adsAmount01,
            bool disableFlickerAccessibility)
        {
            float ads = Clamp01(adsAmount01);
            float spotAngle = Lerp(HipSpotAngleDegrees, AdsSpotAngleDegrees, ads);
            float range = Lerp(HipRangeMeters, AdsRangeMeters, ads);

            if (!_isOn)
                return new FlashlightOutputState(false, 0f, spotAngle, range, 0f);

            float baseIntensity = Lerp(HipIntensityMultiplier, AdsIntensityMultiplier, ads);
            float baseScatter = Lerp(HipVolumetricScatter, AdsVolumetricScatter, ads);
            float faultFactor = 1f;

            if (_activeFault != FlashlightFaultKind.None && !float.IsNaN(simTime) && !float.IsInfinity(simTime))
            {
                if (simTime >= _faultEndTime)
                {
                    _activeFault = FlashlightFaultKind.None;
                    _faultStartTime = -1f;
                    _faultEndTime = -1f;
                    _faultDuration = 0f;
                }
                else if (simTime >= _faultStartTime && _faultDuration > 0f)
                {
                    float u = Clamp01((simTime - _faultStartTime) / _faultDuration);
                    faultFactor = EvaluateFaultFactor(_activeFault, u, disableFlickerAccessibility);
                }
            }

            float finalIntensity = Clamp(baseIntensity * faultFactor, 0f, 1.25f);
            if (disableFlickerAccessibility && finalIntensity < AccessibilityMinIntensityMultiplier)
                finalIntensity = AccessibilityMinIntensityMultiplier;

            float finalScatter = Clamp01(baseScatter * faultFactor);
            return new FlashlightOutputState(true, finalIntensity, spotAngle, range, finalScatter);
        }

        public static ArenaFogProfileSpec GetFogProfile(ArenaFogMood mood)
        {
            switch (mood)
            {
                case ArenaFogMood.PineRidgeForest:
                    return new ArenaFogProfileSpec(0.034f, 0.68f, 0.90f, 60f);
                case ArenaFogMood.BlackwaterClinic:
                    return new ArenaFogProfileSpec(0.030f, 0.62f, 0.80f, 42f);
                case ArenaFogMood.AshCreekIndustrial:
                default:
                    return new ArenaFogProfileSpec(0.028f, 0.66f, 0.85f, 55f);
            }
        }

        public void Reset(bool startEnabled = true)
        {
            _isOn = startEnabled;
            _lastToggleTime = -10f;
            _activeFault = FlashlightFaultKind.None;
            _faultStartTime = -1f;
            _faultEndTime = -1f;
            _faultDuration = 0f;
        }

        private static float GetFaultDurationSeconds(FlashlightFaultKind kind)
        {
            switch (kind)
            {
                case FlashlightFaultKind.MeleeHitJolt:
                    return MeleeHitJoltDurationSeconds;
                case FlashlightFaultKind.BossRoarSurge:
                    return BossRoarSurgeDurationSeconds;
                case FlashlightFaultKind.PowerOutagePulse:
                    return PowerOutagePulseDurationSeconds;
                default:
                    return 0f;
            }
        }

        private static float EvaluateFaultFactor(FlashlightFaultKind kind, float u, bool disableFlickerAccessibility)
        {
            if (disableFlickerAccessibility)
                return 1.0f - 0.15f * (float)Math.Sin(u * Math.PI);

            switch (kind)
            {
                case FlashlightFaultKind.MeleeHitJolt:
                    if (u < 0.20f)
                        return Lerp(1f, 0.25f, u / 0.20f);
                    if (u < 0.45f)
                        return Lerp(0.25f, 0.35f, (u - 0.20f) / 0.25f);
                    return Lerp(0.35f, 1f, SmoothStep((u - 0.45f) / 0.55f));

                case FlashlightFaultKind.BossRoarSurge:
                {
                    float baseSag = 0.15f * (float)Math.Sin(u * Math.PI);
                    float dip1 = 0.58f * RaisedCosinePulse(u, 0.24f, 0.18f);
                    float dip2 = 0.50f * RaisedCosinePulse(u, 0.70f, 0.18f);
                    return Clamp(1f - baseSag - dip1 - dip2, 0.20f, 1f);
                }

                case FlashlightFaultKind.PowerOutagePulse:
                    if (u < 0.30f)
                        return Lerp(1f, 0.15f, SmoothStep(u / 0.30f));
                    if (u < 0.55f)
                        return 0.15f;
                    return Lerp(0.15f, 1f, SmoothStep((u - 0.55f) / 0.45f));

                default:
                    return 1f;
            }
        }

        private static float RaisedCosinePulse(float u, float center, float halfWidth)
        {
            float d = Math.Abs(u - center);
            if (d >= halfWidth || halfWidth <= 0f)
                return 0f;
            return 0.5f * (1f + (float)Math.Cos((d / halfWidth) * Math.PI));
        }

        private static float SmoothStep(float t)
        {
            float c = Clamp01(t);
            return c * c * (3f - 2f * c);
        }

        private static float Lerp(float a, float b, float t)
        {
            return a + (b - a) * Clamp01(t);
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
                return 0f;
            if (value >= 1f)
                return 1f;
            return value;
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
