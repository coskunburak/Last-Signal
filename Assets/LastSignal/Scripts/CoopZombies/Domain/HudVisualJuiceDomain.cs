using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct HudShaderFeedbackState
    {
        public readonly float LowHealthEdgeIntensity01;
        public readonly float LowHealthBlurFactor01;
        public readonly float BannerDissolve01;
        public readonly float RadioGlitchIntensity01;

        public HudShaderFeedbackState(
            float lowHealthEdgeIntensity01,
            float lowHealthBlurFactor01,
            float bannerDissolve01,
            float radioGlitchIntensity01)
        {
            LowHealthEdgeIntensity01 = lowHealthEdgeIntensity01;
            LowHealthBlurFactor01 = lowHealthBlurFactor01;
            BannerDissolve01 = bannerDissolve01;
            RadioGlitchIntensity01 = radioGlitchIntensity01;
        }
    }

    public enum HudParticleBurstKind : byte
    {
        SpHeadshotGoldSparks = 0,
        PowerUpPickupBurst = 1,
        WaveCompleteEmbers = 2,
        ExfilAlertPulse = 3
    }

    /// <summary>
    /// Deterministic HUD shader intensity curves and particle burst rate-limiting.
    /// </summary>
    public sealed class HudVisualJuiceDomain
    {
        public const float LowHealthStartRatio = 0.35f;
        public const float CriticalHealthRatio = 0.15f;
        public const float MinSpSparkIntervalSeconds = 0.12f;
        public const float DefaultRadioGlitchDurationSeconds = 0.28f;
        public const float MaxLowHealthBlurFactor = 0.35f;
        public const float HeartbeatFrequencyHz = 1.6f;
        public const float LowHealthHealDecaySeconds = 0.18f;
        public const float LowHealthMidPeak = 0.50f;
        public const float CriticalPulseMin = 0.45f;
        public const float CriticalPulseMax = 0.85f;
        public const float ReducedFlashCriticalMin = 0.46f;
        public const float ReducedFlashCriticalMax = 0.50f;
        public const float ReducedFlashBlurCap = 0.18f;
        public const float PropertyDirtyThreshold = 0.005f;

        private float _lastSpSparkTime = -10f;
        private float _radioGlitchRemaining;
        private float _radioGlitchDuration = DefaultRadioGlitchDurationSeconds;
        private float _currentLowHealthEdgeIntensity;
        private float _currentLowHealthBlurFactor;

        public void Reset()
        {
            _lastSpSparkTime = -10f;
            _radioGlitchRemaining = 0f;
            _radioGlitchDuration = DefaultRadioGlitchDurationSeconds;
            _currentLowHealthEdgeIntensity = 0f;
            _currentLowHealthBlurFactor = 0f;
        }

        public void TriggerRadioGlitch(float durationSeconds = DefaultRadioGlitchDurationSeconds)
        {
            if (float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) || durationSeconds <= 0f)
                return;

            if (durationSeconds > _radioGlitchRemaining)
            {
                _radioGlitchRemaining = durationSeconds;
                _radioGlitchDuration = durationSeconds;
            }
        }

        public bool TryConsumeSpSparkThrottle(float simTime)
        {
            if (float.IsNaN(simTime) || float.IsInfinity(simTime))
                return false;

            if (simTime - _lastSpSparkTime < MinSpSparkIntervalSeconds)
                return false;

            _lastSpSparkTime = simTime;
            return true;
        }

        public static int GetDefaultBurstCount(HudParticleBurstKind kind)
        {
            switch (kind)
            {
                case HudParticleBurstKind.SpHeadshotGoldSparks:
                    return 10;
                case HudParticleBurstKind.PowerUpPickupBurst:
                    return 16;
                case HudParticleBurstKind.WaveCompleteEmbers:
                    return 20;
                case HudParticleBurstKind.ExfilAlertPulse:
                    return 18;
                default:
                    return 0;
            }
        }

        public HudShaderFeedbackState Step(
            float dt,
            float simTime,
            float healthRatio01,
            float bannerProgress01,
            bool reducedFlash)
        {
            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            float safeSimTime = (float.IsNaN(simTime) || float.IsInfinity(simTime)) ? 0f : simTime;
            float hp = float.IsNaN(healthRatio01) ? 1f : Clamp01(healthRatio01);
            float banner = float.IsNaN(bannerProgress01) ? 0f : Clamp01(bannerProgress01);

            if (hp > LowHealthStartRatio)
            {
                if (_currentLowHealthEdgeIntensity > 0f && safeDt > 0f)
                {
                    float edgeDecay = safeDt / LowHealthHealDecaySeconds;
                    float blurDecay = (MaxLowHealthBlurFactor / LowHealthHealDecaySeconds) * safeDt;
                    _currentLowHealthEdgeIntensity = Math.Max(0f, _currentLowHealthEdgeIntensity - edgeDecay);
                    _currentLowHealthBlurFactor = Math.Max(0f, _currentLowHealthBlurFactor - blurDecay);
                }
                else if (_currentLowHealthEdgeIntensity <= 0f)
                {
                    _currentLowHealthEdgeIntensity = 0f;
                    _currentLowHealthBlurFactor = 0f;
                }
            }
            else if (hp > CriticalHealthRatio)
            {
                float t = (LowHealthStartRatio - hp) / (LowHealthStartRatio - CriticalHealthRatio);
                float edge = t * LowHealthMidPeak;
                float blur = t * (MaxLowHealthBlurFactor * 0.55f);
                if (reducedFlash && blur > ReducedFlashBlurCap)
                    blur = ReducedFlashBlurCap;

                _currentLowHealthEdgeIntensity = Clamp01(edge);
                _currentLowHealthBlurFactor = Clamp01(Math.Min(MaxLowHealthBlurFactor, blur));
            }
            else
            {
                float edge;
                float blur;
                if (reducedFlash)
                {
                    float mild01 = 0.5f + 0.5f * (float)Math.Sin(Math.PI * safeSimTime);
                    edge = ReducedFlashCriticalMin + (ReducedFlashCriticalMax - ReducedFlashCriticalMin) * mild01;
                    blur = ReducedFlashBlurCap;
                }
                else
                {
                    float wave01 = 0.5f + 0.5f * (float)Math.Sin(2.0 * Math.PI * HeartbeatFrequencyHz * safeSimTime);
                    edge = CriticalPulseMin + (CriticalPulseMax - CriticalPulseMin) * wave01;
                    blur = MaxLowHealthBlurFactor * (0.55f + 0.45f * wave01);
                }

                _currentLowHealthEdgeIntensity = Clamp01(edge);
                _currentLowHealthBlurFactor = Clamp01(Math.Min(MaxLowHealthBlurFactor, blur));
            }

            float bannerDissolve = banner * banner * (3f - 2f * banner);

            if (_radioGlitchRemaining > 0f && safeDt > 0f)
                _radioGlitchRemaining = Math.Max(0f, _radioGlitchRemaining - safeDt);

            float radioGlitch;
            if (reducedFlash || _radioGlitchRemaining <= 0f)
            {
                radioGlitch = 0f;
            }
            else
            {
                float duration = _radioGlitchDuration > 0.0001f ? _radioGlitchDuration : DefaultRadioGlitchDurationSeconds;
                float norm = Clamp01(_radioGlitchRemaining / duration);
                float flicker = 0.70f + 0.30f * Math.Abs((float)Math.Sin(2.0 * Math.PI * 18.0 * safeSimTime));
                radioGlitch = Clamp01(norm * flicker);
            }

            return new HudShaderFeedbackState(
                _currentLowHealthEdgeIntensity,
                _currentLowHealthBlurFactor,
                bannerDissolve,
                radioGlitch);
        }

        private static float Clamp01(float value)
        {
            if (value <= 0f)
                return 0f;
            if (value >= 1f)
                return 1f;
            return value;
        }
    }
}
