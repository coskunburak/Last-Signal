using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum ZombieMeleePhase : byte
    {
        Idle = 0,
        Windup = 1,
        Recovery = 2
    }

    public readonly struct ZombieMeleeArchetypeConfig
    {
        public static readonly ZombieMeleeArchetypeConfig Standard = new ZombieMeleeArchetypeConfig(2.00f, 0.32f, 2.15f, 0.55f);
        public static readonly ZombieMeleeArchetypeConfig Stalker = new ZombieMeleeArchetypeConfig(1.95f, 0.26f, 2.05f, 0.42f);
        public static readonly ZombieMeleeArchetypeConfig Brute = new ZombieMeleeArchetypeConfig(2.35f, 0.42f, 2.50f, 0.75f);
        public static readonly ZombieMeleeArchetypeConfig Crawler = new ZombieMeleeArchetypeConfig(1.75f, 0.30f, 1.85f, 0.50f);

        public readonly float TriggerRangeMeters;
        public readonly float WindupDurationSec;
        public readonly float MeleeReachMeters;
        public readonly float RecoveryDurationSec;

        public ZombieMeleeArchetypeConfig(
            float triggerRangeMeters,
            float windupDurationSec,
            float meleeReachMeters,
            float recoveryDurationSec)
        {
            TriggerRangeMeters = SanitizePositive(triggerRangeMeters, 2.00f);
            WindupDurationSec = SanitizePositive(windupDurationSec, 0.32f);
            MeleeReachMeters = SanitizePositive(meleeReachMeters, 2.15f);
            RecoveryDurationSec = SanitizePositive(recoveryDurationSec, 0.55f);
        }

        public static ZombieMeleeArchetypeConfig ForPresetId(byte presetId)
        {
            switch (presetId)
            {
                case 1: return Stalker;
                case 2: return Brute;
                case 3: return Crawler;
                default: return Standard;
            }
        }

        public static ZombieMeleeArchetypeConfig ForArchetype(ZombieArchetype archetype, bool isCrawler)
        {
            if (isCrawler)
                return Crawler;

            switch (archetype)
            {
                case ZombieArchetype.Stalker:
                case ZombieArchetype.Runner:
                    return Stalker;
                case ZombieArchetype.ArmoredRiot:
                case ZombieArchetype.SignalHusk:
                    return Brute;
                default:
                    return Standard;
            }
        }

        private static float SanitizePositive(float value, float fallback)
        {
            if (!Float3.IsFiniteScalar(value) || value <= 0.01f)
                return fallback;
            return value;
        }
    }

    public readonly struct ZombieMeleeStepResult
    {
        public readonly ZombieMeleePhase CurrentPhase;
        public readonly bool StartedTelegraph;   // True on exact frame Windup begins (play 3D snarl + anim)
        public readonly bool TriggeredImpactHit; // True on exact impact frame if dist <= MeleeReach
        public readonly bool TriggeredWhiff;     // True on exact impact frame if player dodged out of reach

        public ZombieMeleeStepResult(
            ZombieMeleePhase currentPhase,
            bool startedTelegraph,
            bool triggeredImpactHit,
            bool triggeredWhiff)
        {
            CurrentPhase = currentPhase;
            StartedTelegraph = startedTelegraph;
            TriggeredImpactHit = triggeredImpactHit;
            TriggeredWhiff = triggeredWhiff;
        }
    }

    public struct ZombieMeleeWindupState
    {
        public const float MaxStepSeconds = 0.05f;

        public ZombieMeleePhase Phase;
        public float PhaseElapsedSec;

        public ZombieMeleeStepResult Step(
            in ZombieMeleeArchetypeConfig config,
            float distanceToTargetMeters,
            bool isTargetAlive,
            bool isZombieAlive,
            float dt)
        {
            if (!isZombieAlive)
            {
                CancelAndReset();
                return new ZombieMeleeStepResult(ZombieMeleePhase.Idle, false, false, false);
            }

            float clampedDt = (!Float3.IsFiniteScalar(dt) || dt <= 0f)
                ? 0f
                : (dt > MaxStepSeconds ? MaxStepSeconds : dt);

            float safeDist = (!Float3.IsFiniteScalar(distanceToTargetMeters) || distanceToTargetMeters < 0f)
                ? float.MaxValue
                : distanceToTargetMeters;

            switch (Phase)
            {
                case ZombieMeleePhase.Idle:
                    if (isTargetAlive && safeDist <= config.TriggerRangeMeters)
                    {
                        Phase = ZombieMeleePhase.Windup;
                        PhaseElapsedSec = 0f;
                        return new ZombieMeleeStepResult(ZombieMeleePhase.Windup, true, false, false);
                    }
                    return new ZombieMeleeStepResult(ZombieMeleePhase.Idle, false, false, false);

                case ZombieMeleePhase.Windup:
                    PhaseElapsedSec += clampedDt;
                    if (!Float3.IsFiniteScalar(PhaseElapsedSec))
                        PhaseElapsedSec = 0f;

                    if (PhaseElapsedSec >= config.WindupDurationSec)
                    {
                        bool hit = isTargetAlive && safeDist <= config.MeleeReachMeters;
                        Phase = ZombieMeleePhase.Recovery;
                        PhaseElapsedSec = 0f;
                        return new ZombieMeleeStepResult(ZombieMeleePhase.Recovery, false, hit, !hit);
                    }
                    return new ZombieMeleeStepResult(ZombieMeleePhase.Windup, false, false, false);

                case ZombieMeleePhase.Recovery:
                    PhaseElapsedSec += clampedDt;
                    if (!Float3.IsFiniteScalar(PhaseElapsedSec))
                        PhaseElapsedSec = 0f;

                    if (PhaseElapsedSec >= config.RecoveryDurationSec)
                    {
                        Phase = ZombieMeleePhase.Idle;
                        PhaseElapsedSec = 0f;
                    }
                    return new ZombieMeleeStepResult(Phase, false, false, false);

                default:
                    CancelAndReset();
                    return new ZombieMeleeStepResult(ZombieMeleePhase.Idle, false, false, false);
            }
        }

        public void CancelAndReset()
        {
            Phase = ZombieMeleePhase.Idle;
            PhaseElapsedSec = 0f;
        }
    }

    public struct AudioDuckingState
    {
        public const float NormalCutoffHz = 22000f;
        public const float HeavyHitCutoffHz = 1400f;
        public const float HeavyHitAttackSec = 0.03f;
        public const float HeavyHitRecoverySec = 0.35f;
        public const float HeavyHitDamageThreshold = 25f;
        public const float CriticalHpThreshold = 0.25f;
        public const float CriticalHpCeilingHz = 3800f;
        public const float MaxStepSeconds = 0.05f;

        public float CurrentCutoffHz;
        public bool IsShockDuckActive => _shockActive;

        private bool _initialized;
        private bool _shockActive;
        private float _shockElapsed;
        private float _shockStartCutoffHz;
        private float _criticalCeilingHz;

        public bool TryTriggerHeavyHit(float damageAmount, bool isArmorBreak)
        {
            if (!_initialized)
                Reset();

            if (!Float3.IsFiniteScalar(damageAmount))
                return false;

            if (damageAmount < HeavyHitDamageThreshold && !isArmorBreak)
                return false;

            _shockActive = true;
            _shockElapsed = 0f;
            _shockStartCutoffHz = Float3.ClampScalar(CurrentCutoffHz, HeavyHitCutoffHz, NormalCutoffHz);
            return true;
        }

        public float Step(float dt, float remainingHealthRatio)
        {
            if (!_initialized)
                Reset();

            float clampedDt = (!Float3.IsFiniteScalar(dt) || dt <= 0f)
                ? 0f
                : (dt > MaxStepSeconds ? MaxStepSeconds : dt);

            float hpNorm = Float3.IsFiniteScalar(remainingHealthRatio)
                ? Float3.ClampScalar(remainingHealthRatio, 0f, 1f)
                : 1f;

            float urgency = Float3.ClampScalar((CriticalHpThreshold - hpNorm) / CriticalHpThreshold, 0f, 1f);
            float criticalTargetHz = NormalCutoffHz + (CriticalHpCeilingHz - NormalCutoffHz) * urgency;
            float ceilingBlend = Float3.ClampScalar(clampedDt * 6.0f, 0f, 1f);
            _criticalCeilingHz += (criticalTargetHz - _criticalCeilingHz) * ceilingBlend;
            if (Math.Abs(criticalTargetHz - _criticalCeilingHz) < 1f)
                _criticalCeilingHz = criticalTargetHz;

            float shockCutoffHz = _criticalCeilingHz;
            if (_shockActive)
            {
                _shockElapsed += clampedDt;
                if (!Float3.IsFiniteScalar(_shockElapsed))
                    _shockElapsed = HeavyHitAttackSec + HeavyHitRecoverySec;

                if (_shockElapsed <= HeavyHitAttackSec)
                {
                    float t = Float3.ClampScalar(_shockElapsed / HeavyHitAttackSec, 0f, 1f);
                    shockCutoffHz = _shockStartCutoffHz + (HeavyHitCutoffHz - _shockStartCutoffHz) * t;
                }
                else
                {
                    float recElapsed = _shockElapsed - HeavyHitAttackSec;
                    if (recElapsed >= HeavyHitRecoverySec)
                    {
                        _shockActive = false;
                        shockCutoffHz = _criticalCeilingHz;
                    }
                    else
                    {
                        float t = Float3.ClampScalar(recElapsed / HeavyHitRecoverySec, 0f, 1f);
                        float easeOut = 1f - (1f - t) * (1f - t);
                        shockCutoffHz = HeavyHitCutoffHz + (_criticalCeilingHz - HeavyHitCutoffHz) * easeOut;
                    }
                }
            }

            float targetCutoff = shockCutoffHz < _criticalCeilingHz ? shockCutoffHz : _criticalCeilingHz;
            CurrentCutoffHz = Float3.ClampScalar(targetCutoff, HeavyHitCutoffHz, NormalCutoffHz);
            return CurrentCutoffHz;
        }

        public void Reset()
        {
            _initialized = true;
            _shockActive = false;
            _shockElapsed = 0f;
            _shockStartCutoffHz = NormalCutoffHz;
            _criticalCeilingHz = NormalCutoffHz;
            CurrentCutoffHz = NormalCutoffHz;
        }
    }
}
