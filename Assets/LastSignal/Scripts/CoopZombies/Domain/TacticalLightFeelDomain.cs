using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct MuzzleStrobeConfig
    {
        public static readonly MuzzleStrobeConfig M9Tact9mm = new MuzzleStrobeConfig(18.0f, 11.0f, 0.060f);
        public static readonly MuzzleStrobeConfig M870Pump = new MuzzleStrobeConfig(34.0f, 16.0f, 0.080f);
        public static readonly MuzzleStrobeConfig StandardRifle = new MuzzleStrobeConfig(24.0f, 13.5f, 0.068f);

        public readonly float PeakIntensity;
        public readonly float RangeMeters;
        public readonly float DurationSec;

        public MuzzleStrobeConfig(float peakIntensity, float rangeMeters, float durationSec)
        {
            PeakIntensity = Float3.IsFiniteScalar(peakIntensity) && peakIntensity > 0f ? peakIntensity : 18.0f;
            RangeMeters = Float3.IsFiniteScalar(rangeMeters) && rangeMeters > 0.1f ? rangeMeters : 11.0f;
            DurationSec = Float3.IsFiniteScalar(durationSec) && durationSec > 0.01f ? durationSec : 0.060f;
        }

        public static MuzzleStrobeConfig ForWeaponId(string weaponId)
        {
            if (string.IsNullOrEmpty(weaponId))
                return M9Tact9mm;

            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
                return M870Pump;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal) ||
                string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal) ||
                string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
            {
                return M9Tact9mm;
            }

            return StandardRifle;
        }
    }

    public struct MuzzleStrobeState
    {
        public const float AttackDurationSec = 0.008f;
        public const float DecayRateK = 4.2f;
        public const float CutoffIntensity = 0.05f;
        public const float ReducedFlashPeakScale = 0.45f;
        public const float MaxStepSeconds = 0.05f;

        public bool IsLightActive;
        public float CurrentIntensity;
        public float CurrentRange;
        public float ElapsedSec;

        private float _effectivePeakIntensity;
        private float _durationSec;

        public void Trigger(in MuzzleStrobeConfig config, bool reducedFlash)
        {
            float scale = reducedFlash ? ReducedFlashPeakScale : 1.0f;
            float peak = Float3.IsFiniteScalar(config.PeakIntensity) ? config.PeakIntensity * scale : 0f;
            float range = Float3.IsFiniteScalar(config.RangeMeters) ? config.RangeMeters : 0f;
            float dur = Float3.IsFiniteScalar(config.DurationSec) ? config.DurationSec : 0f;

            if (peak < CutoffIntensity || range <= 0f || dur <= 0f)
            {
                Reset();
                return;
            }

            _effectivePeakIntensity = peak;
            _durationSec = dur;
            CurrentRange = range;
            ElapsedSec = 0f;
            CurrentIntensity = 0f;
            IsLightActive = true;
        }

        public void Step(float dt)
        {
            if (!IsLightActive)
            {
                CurrentIntensity = 0f;
                return;
            }

            float clampedDt = (!Float3.IsFiniteScalar(dt) || dt <= 0f)
                ? 0f
                : (dt > MaxStepSeconds ? MaxStepSeconds : dt);

            ElapsedSec += clampedDt;
            if (!Float3.IsFiniteScalar(ElapsedSec) || _durationSec <= 0f || ElapsedSec >= _durationSec)
            {
                CurrentIntensity = 0f;
                IsLightActive = false;
                return;
            }

            if (ElapsedSec < AttackDurationSec)
            {
                float attackT = Float3.ClampScalar(ElapsedSec / AttackDurationSec, 0f, 1f);
                CurrentIntensity = _effectivePeakIntensity * attackT;
                return;
            }

            float decayWindow = Math.Max(0.005f, _durationSec - AttackDurationSec);
            float decayProgress = Float3.ClampScalar((ElapsedSec - AttackDurationSec) / decayWindow, 0f, 1f);
            float intensity = _effectivePeakIntensity * (float)Math.Exp(-DecayRateK * decayProgress);

            if (!Float3.IsFiniteScalar(intensity) || intensity < CutoffIntensity)
            {
                CurrentIntensity = 0f;
                IsLightActive = false;
                return;
            }

            CurrentIntensity = intensity;
        }

        public void Reset()
        {
            IsLightActive = false;
            CurrentIntensity = 0f;
            CurrentRange = 0f;
            ElapsedSec = 0f;
            _effectivePeakIntensity = 0f;
            _durationSec = 0f;
        }
    }

    public struct FlashlightFlickerState
    {
        public const float HitFlickerDurationSec = 0.22f;
        public const float LowHpThreshold = 0.30f;
        public const float LowHpMinIntervalSec = 1.4f;
        public const float LowHpMaxIntervalSec = 2.8f;
        public const float LowHpMicroFlickerDurationSec = 0.09f;
        public const float LowHpMicroFlickerMultiplier = 0.65f;
        public const float MinHitFlickerMultiplier = 0.15f;
        public const float ReducedFlashMinMultiplier = 0.55f;
        public const float MaxStepSeconds = 0.05f;

        public float CurrentIntensityMultiplier; // [0.15..1.0]
        public bool TriggeredElectricalClickSfx; // True on exact frame hit-flicker starts

        private bool _initialized;
        private bool _hitActive;
        private float _hitElapsed;
        private float _hitSeverity;
        private bool _hitReducedFlash;
        private bool _pendingClickSfx;

        private bool _microActive;
        private float _microElapsed;
        private float _microCooldown;

        public void TriggerHitFlicker(float severity01, bool reducedFlash)
        {
            if (!_initialized)
                Reset();

            _hitActive = true;
            _hitElapsed = 0f;
            _hitSeverity = Float3.IsFiniteScalar(severity01)
                ? Float3.ClampScalar(severity01, 0.35f, 1.0f)
                : 0.75f;
            _hitReducedFlash = reducedFlash;
            _pendingClickSfx = true;
            TriggeredElectricalClickSfx = true;
        }

        public void Step(float remainingHealthRatio, bool reducedFlash, float dt)
        {
            if (!_initialized)
                Reset();

            TriggeredElectricalClickSfx = _pendingClickSfx;
            _pendingClickSfx = false;

            float clampedDt = (!Float3.IsFiniteScalar(dt) || dt <= 0f)
                ? 0f
                : (dt > MaxStepSeconds ? MaxStepSeconds : dt);

            float hpNorm = Float3.IsFiniteScalar(remainingHealthRatio)
                ? Float3.ClampScalar(remainingHealthRatio, 0f, 1f)
                : 1f;

            float hitMult = 1.0f;
            if (_hitActive)
            {
                _hitElapsed += clampedDt;
                if (!Float3.IsFiniteScalar(_hitElapsed) || _hitElapsed >= HitFlickerDurationSec)
                {
                    _hitActive = false;
                    _hitElapsed = 0f;
                    hitMult = 1.0f;
                }
                else
                {
                    float p = Float3.ClampScalar(_hitElapsed / HitFlickerDurationSec, 0f, 1f);
                    if (reducedFlash || _hitReducedFlash)
                    {
                        hitMult = 1.0f - (1.0f - ReducedFlashMinMultiplier) * (float)Math.Sin(Math.PI * p);
                    }
                    else
                    {
                        float rawNotch = EvaluateThreeNotchStutter(p);
                        hitMult = 1.0f - (1.0f - rawNotch) * _hitSeverity;
                        if (hitMult < MinHitFlickerMultiplier)
                            hitMult = MinHitFlickerMultiplier;
                    }
                }
            }

            float microMult = 1.0f;
            if (hpNorm <= LowHpThreshold && hpNorm > 0f)
            {
                float u = Float3.ClampScalar((LowHpThreshold - hpNorm) / 0.25f, 0f, 1f);
                float interval = LowHpMaxIntervalSec + (LowHpMinIntervalSec - LowHpMaxIntervalSec) * u;

                if (_microActive)
                {
                    _microElapsed += clampedDt;
                    if (!Float3.IsFiniteScalar(_microElapsed) || _microElapsed >= LowHpMicroFlickerDurationSec)
                    {
                        _microActive = false;
                        _microElapsed = 0f;
                        _microCooldown = interval;
                    }
                    else
                    {
                        float mp = Float3.ClampScalar(_microElapsed / LowHpMicroFlickerDurationSec, 0f, 1f);
                        float minDip = reducedFlash ? 0.82f : LowHpMicroFlickerMultiplier;
                        microMult = 1.0f - (1.0f - minDip) * (float)Math.Sin(Math.PI * mp);
                    }
                }
                else
                {
                    _microCooldown -= clampedDt;
                    if (_microCooldown <= 0f || !Float3.IsFiniteScalar(_microCooldown))
                    {
                        _microActive = true;
                        _microElapsed = 0f;
                    }
                }
            }
            else
            {
                _microActive = false;
                _microElapsed = 0f;
                _microCooldown = LowHpMaxIntervalSec;
            }

            float minFloor = (reducedFlash || (_hitActive && _hitReducedFlash))
                ? 0.50f
                : MinHitFlickerMultiplier;
            float combined = hitMult < microMult ? hitMult : microMult;
            CurrentIntensityMultiplier = Float3.ClampScalar(combined, minFloor, 1.0f);
        }

        public void Reset()
        {
            _initialized = true;
            CurrentIntensityMultiplier = 1.0f;
            TriggeredElectricalClickSfx = false;
            _hitActive = false;
            _hitElapsed = 0f;
            _hitSeverity = 1.0f;
            _hitReducedFlash = false;
            _pendingClickSfx = false;
            _microActive = false;
            _microElapsed = 0f;
            _microCooldown = LowHpMaxIntervalSec;
        }

        private static float EvaluateThreeNotchStutter(float p)
        {
            if (p < 0.05f)
            {
                float t = p / 0.05f;
                return 1.0f - 0.85f * t;
            }
            if (p < 0.22f)
                return 0.15f;
            if (p < 0.42f)
                return 0.85f;
            if (p < 0.65f)
                return 0.25f;

            float rec = Float3.ClampScalar((p - 0.65f) / 0.35f, 0f, 1f);
            float smooth = rec * rec * (3f - 2f * rec);
            return 0.25f + 0.75f * smooth;
        }
    }
}
