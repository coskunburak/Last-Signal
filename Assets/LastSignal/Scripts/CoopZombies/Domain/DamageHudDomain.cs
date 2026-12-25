using System;

namespace LastSignal.CoopZombies.Domain
{
    public struct DamageArcSlot
    {
        public bool IsActive;
        public Float3 AttackerWorldPosition;
        public float ElapsedSec;
        public float DurationSec;
        public bool IsArmorOnly;
        public float CurrentAlpha;
        public float CurrentUiRotationZDeg;
        public bool HasValidAttackerPosition;
        public uint SequenceId;
    }

    public struct LowHpPostProcessOutput
    {
        public float VignetteIntensity;        // Additive/target crimson vignette
        public float ChromaticAberration;      // Instant hit spike [0..0.28]
        public float SaturationOffset;         // [0..-28]
        public float ActiveVolumeWeight;       // [0..1]
        public bool IsCriticalLowHp;
    }

    public static class DamageHudDomain
    {
        public const int MaxArcSlots = 6;
        public const float DefaultArcDurationSec = 1.15f;
        public const float ArcAttackDurationSec = 0.04f;
        public const float ArcHoldEndSec = 0.24f;
        public const float ClawFlashDurationSec = 0.22f;
        public const float ClawAttackDurationSec = 0.03f;
        public const float HitFlashDurationSec = 0.20f;
        public const float NormalHitChromaticAberrationPeak = 0.28f;
        public const float ReducedMotionChromaticAberrationMax = 0.08f;
        public const float ReducedMotionClawAlphaScale = 0.50f;
        public const float ReducedMotionHeartbeatAmpScale = 0.35f;
        public const float LowHpThreshold = 0.35f;
        public const float MaxStepSeconds = 0.05f;
        public const float VolumeFadeOutRatePerSec = 4.5f;
        public const float TwoPi = 6.283185307179586f;

        public static float ClampDt(float dt)
        {
            if (!Float3.IsFiniteScalar(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepSeconds ? MaxStepSeconds : dt;
        }

        public static float ComputeUiRotationZDeg(
            Float3 playerPos,
            Float3 playerForward,
            Float3 playerRight,
            Float3 attackerPos)
        {
            DamageBearingResult bearing = DamageFeedbackDomain.ComputeBearing(
                playerPos,
                playerForward,
                playerRight,
                attackerPos);
            return Float3.ClampScalar(-bearing.SignedAngleDeg, -180f, 180f);
        }

        public static float ComputeArcAlpha(float elapsedSec, float durationSec)
        {
            if (!Float3.IsFiniteScalar(elapsedSec) || !Float3.IsFiniteScalar(durationSec))
                return 0f;
            if (elapsedSec < 0f || durationSec <= 0f || elapsedSec >= durationSec)
                return 0f;

            if (elapsedSec < ArcAttackDurationSec)
                return Float3.ClampScalar(elapsedSec / ArcAttackDurationSec, 0f, 1f);

            if (elapsedSec <= ArcHoldEndSec)
                return 1.0f;

            float fadeWindow = Math.Max(0.01f, durationSec - ArcHoldEndSec);
            float t = Float3.ClampScalar((elapsedSec - ArcHoldEndSec) / fadeWindow, 0f, 1f);
            float inv = 1f - t;
            return inv * inv;
        }

        public static float ComputeHeartbeatWave(float phaseRad)
        {
            if (!Float3.IsFiniteScalar(phaseRad))
                return 0f;

            float s1 = Math.Max(0f, (float)Math.Sin(phaseRad));
            float s2 = Math.Max(0f, (float)Math.Sin(phaseRad - 0.85));

            float p1 = s1 * s1 * s1;
            p1 *= p1;

            float p2 = s2 * s2 * s2;
            p2 *= p2;

            return Float3.ClampScalar(p1 + 0.55f * p2, 0f, 1f);
        }
    }

    public sealed class DamageArcPoolState
    {
        private readonly DamageArcSlot[] _slots = new DamageArcSlot[DamageHudDomain.MaxArcSlots];

        public int Capacity => _slots.Length;
        public int ActiveCount { get; private set; }

        public DamageArcSlot GetSlot(int index)
        {
            if ((uint)index >= (uint)_slots.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _slots[index];
        }

        public ref readonly DamageArcSlot GetSlotRef(int index)
        {
            if ((uint)index >= (uint)_slots.Length)
                throw new ArgumentOutOfRangeException(nameof(index));
            return ref _slots[index];
        }

        public int RegisterHit(
            in PlayerDamageHitEvent hitEvent,
            Float3 playerPos,
            Float3 playerForward,
            Float3 playerRight,
            float durationSec = DamageHudDomain.DefaultArcDurationSec)
        {
            float safeDuration = Float3.IsFiniteScalar(durationSec) && durationSec > 0.05f
                ? durationSec
                : DamageHudDomain.DefaultArcDurationSec;

            int targetIndex = -1;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].IsActive)
                {
                    targetIndex = i;
                    break;
                }
            }

            if (targetIndex < 0)
            {
                targetIndex = 0;
                float oldestElapsed = _slots[0].ElapsedSec;
                uint oldestSeq = _slots[0].SequenceId;
                for (int i = 1; i < _slots.Length; i++)
                {
                    float e = _slots[i].ElapsedSec;
                    if (e > oldestElapsed || (e == oldestElapsed && _slots[i].SequenceId < oldestSeq))
                    {
                        oldestElapsed = e;
                        oldestSeq = _slots[i].SequenceId;
                        targetIndex = i;
                    }
                }
            }

            bool isArmorOnly = hitEvent.ArmorAbsorbed > 0f && hitEvent.HealthLost <= 0f;
            float uiRot = hitEvent.HasValidAttackerPosition
                ? DamageHudDomain.ComputeUiRotationZDeg(playerPos, playerForward, playerRight, hitEvent.AttackerWorldPosition)
                : 0f;

            _slots[targetIndex] = new DamageArcSlot
            {
                IsActive = true,
                AttackerWorldPosition = hitEvent.AttackerWorldPosition,
                ElapsedSec = 0f,
                DurationSec = safeDuration,
                IsArmorOnly = isArmorOnly,
                CurrentAlpha = 0f,
                CurrentUiRotationZDeg = uiRot,
                HasValidAttackerPosition = hitEvent.HasValidAttackerPosition,
                SequenceId = hitEvent.SequenceId
            };

            RecountActive();
            return targetIndex;
        }

        public void Step(float dt, Float3 playerPos, Float3 playerForward, Float3 playerRight)
        {
            float clampedDt = DamageHudDomain.ClampDt(dt);
            int active = 0;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].IsActive)
                    continue;

                _slots[i].ElapsedSec += clampedDt;
                if (_slots[i].ElapsedSec >= _slots[i].DurationSec)
                {
                    _slots[i].IsActive = false;
                    _slots[i].CurrentAlpha = 0f;
                    continue;
                }

                _slots[i].CurrentAlpha = DamageHudDomain.ComputeArcAlpha(_slots[i].ElapsedSec, _slots[i].DurationSec);
                _slots[i].CurrentUiRotationZDeg = _slots[i].HasValidAttackerPosition
                    ? DamageHudDomain.ComputeUiRotationZDeg(playerPos, playerForward, playerRight, _slots[i].AttackerWorldPosition)
                    : 0f;
                active++;
            }

            ActiveCount = active;
        }

        public void Clear()
        {
            for (int i = 0; i < _slots.Length; i++)
                _slots[i] = default;
            ActiveCount = 0;
        }

        private void RecountActive()
        {
            int count = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].IsActive)
                    count++;
            }
            ActiveCount = count;
        }
    }

    public sealed class ScreenClawSlashState
    {
        private const int SectorCount = 4;

        private readonly float[] _remainingSec = new float[SectorCount];
        private readonly float[] _durationSec = new float[SectorCount];
        private readonly float[] _alphas = new float[SectorCount];

        public void TriggerHit(
            DamageDirectionSector sector,
            float healthLost,
            float durationSec = DamageHudDomain.ClawFlashDurationSec)
        {
            if (!Float3.IsFiniteScalar(healthLost) || healthLost <= 0f)
                return;

            int idx = (int)sector;
            if ((uint)idx >= SectorCount)
                idx = 0;

            float safeDuration = Float3.IsFiniteScalar(durationSec) && durationSec > 0.04f
                ? durationSec
                : DamageHudDomain.ClawFlashDurationSec;

            _durationSec[idx] = safeDuration;
            _remainingSec[idx] = safeDuration;
            _alphas[idx] = 0f;
        }

        public bool Step(float dt, bool reducedMotion)
        {
            float clampedDt = DamageHudDomain.ClampDt(dt);
            float alphaScale = reducedMotion ? DamageHudDomain.ReducedMotionClawAlphaScale : 1.0f;
            bool anyActive = false;

            for (int i = 0; i < SectorCount; i++)
            {
                float rem = _remainingSec[i];
                if (rem <= 0f)
                {
                    _alphas[i] = 0f;
                    continue;
                }

                rem -= clampedDt;
                if (rem <= 0f || !Float3.IsFiniteScalar(rem))
                {
                    _remainingSec[i] = 0f;
                    _alphas[i] = 0f;
                    continue;
                }

                _remainingSec[i] = rem;
                float dur = Math.Max(0.04f, _durationSec[i]);
                float elapsed = Math.Max(0f, dur - rem);

                float env;
                if (elapsed < DamageHudDomain.ClawAttackDurationSec)
                {
                    env = Float3.ClampScalar(elapsed / DamageHudDomain.ClawAttackDurationSec, 0f, 1f);
                }
                else
                {
                    float fadeWindow = Math.Max(0.01f, dur - DamageHudDomain.ClawAttackDurationSec);
                    float t = Float3.ClampScalar((elapsed - DamageHudDomain.ClawAttackDurationSec) / fadeWindow, 0f, 1f);
                    float inv = 1f - t;
                    env = inv * inv;
                }

                _alphas[i] = Float3.ClampScalar(env * alphaScale, 0f, 1f);
                anyActive = true;
            }

            return anyActive;
        }

        public float GetSectorAlpha(DamageDirectionSector sector)
        {
            int idx = (int)sector;
            if ((uint)idx >= SectorCount)
                return 0f;
            return _alphas[idx];
        }

        public void Clear()
        {
            for (int i = 0; i < SectorCount; i++)
            {
                _remainingSec[i] = 0f;
                _durationSec[i] = 0f;
                _alphas[i] = 0f;
            }
        }
    }

    public struct DamagePostProcessState
    {
        private float _hitFlashRemaining;
        private float _hitFlashDuration;
        private float _heartbeatPhaseRad;
        private float _currentVolumeWeight;
        private LowHpPostProcessOutput _lastOutput;

        public LowHpPostProcessOutput CurrentOutput => _lastOutput;

        public void TriggerHitFlash(float durationSec = DamageHudDomain.HitFlashDurationSec)
        {
            float safeDuration = Float3.IsFiniteScalar(durationSec) && durationSec > 0.02f
                ? durationSec
                : DamageHudDomain.HitFlashDurationSec;
            _hitFlashDuration = safeDuration;
            _hitFlashRemaining = safeDuration;
            _currentVolumeWeight = 1.0f;
        }

        public LowHpPostProcessOutput Step(float dt, float remainingHealthRatio, bool reducedMotion)
        {
            float clampedDt = DamageHudDomain.ClampDt(dt);
            float hpNorm = Float3.IsFiniteScalar(remainingHealthRatio)
                ? Float3.ClampScalar(remainingHealthRatio, 0f, 1f)
                : 1f;

            float flashNorm = 0f;
            if (_hitFlashRemaining > 0f && _hitFlashDuration > 0f)
            {
                _hitFlashRemaining -= clampedDt;
                if (_hitFlashRemaining <= 0f || !Float3.IsFiniteScalar(_hitFlashRemaining))
                {
                    _hitFlashRemaining = 0f;
                    flashNorm = 0f;
                }
                else
                {
                    flashNorm = Float3.ClampScalar(_hitFlashRemaining / _hitFlashDuration, 0f, 1f);
                }
            }

            float u = Float3.ClampScalar((DamageHudDomain.LowHpThreshold - hpNorm) / DamageHudDomain.LowHpThreshold, 0f, 1f);
            bool isCriticalLowHp = hpNorm <= DamageHudDomain.LowHpThreshold;

            if (u > 0f)
            {
                float freq = 1.15f + 0.70f * u;
                _heartbeatPhaseRad += DamageHudDomain.TwoPi * freq * clampedDt;
                if (!Float3.IsFiniteScalar(_heartbeatPhaseRad))
                    _heartbeatPhaseRad = 0f;
                while (_heartbeatPhaseRad >= DamageHudDomain.TwoPi)
                    _heartbeatPhaseRad -= DamageHudDomain.TwoPi;
            }
            else
            {
                _heartbeatPhaseRad = 0f;
            }

            float heartbeatWave = u > 0f ? DamageHudDomain.ComputeHeartbeatWave(_heartbeatPhaseRad) : 0f;
            float pulseScale = reducedMotion ? DamageHudDomain.ReducedMotionHeartbeatAmpScale : 1.0f;
            float maxCa = reducedMotion
                ? DamageHudDomain.ReducedMotionChromaticAberrationMax
                : DamageHudDomain.NormalHitChromaticAberrationPeak;

            float baseHitFlashVignette = (reducedMotion ? 0.14f : 0.24f) * flashNorm;
            float vignette = Float3.ClampScalar(
                baseHitFlashVignette + (0.24f * u) + (0.09f * u * heartbeatWave * pulseScale),
                0f,
                0.75f);
            float chromaticAberration = Float3.ClampScalar(maxCa * flashNorm, 0f, maxCa);
            float saturationOffset = u > 0f ? Float3.ClampScalar(-28.0f * u, -28.0f, 0f) : 0f;

            bool needsVolume = flashNorm > 0.001f || u > 0.001f;
            if (needsVolume)
            {
                _currentVolumeWeight = flashNorm > 0.001f
                    ? 1.0f
                    : Math.Min(1.0f, _currentVolumeWeight + clampedDt * 8.0f);
            }
            else if (_currentVolumeWeight > 0f)
            {
                _currentVolumeWeight = Math.Max(0f, _currentVolumeWeight - clampedDt * DamageHudDomain.VolumeFadeOutRatePerSec);
            }

            _lastOutput = new LowHpPostProcessOutput
            {
                VignetteIntensity = vignette,
                ChromaticAberration = chromaticAberration,
                SaturationOffset = saturationOffset,
                ActiveVolumeWeight = Float3.ClampScalar(_currentVolumeWeight, 0f, 1f),
                IsCriticalLowHp = isCriticalLowHp
            };
            return _lastOutput;
        }

        public void Reset()
        {
            _hitFlashRemaining = 0f;
            _hitFlashDuration = DamageHudDomain.HitFlashDurationSec;
            _heartbeatPhaseRad = 0f;
            _currentVolumeWeight = 0f;
            _lastOutput = default;
        }
    }
}
