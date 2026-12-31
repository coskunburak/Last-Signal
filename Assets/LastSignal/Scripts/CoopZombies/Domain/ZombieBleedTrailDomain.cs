using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct BleedTrailStepDecision
    {
        public readonly bool ShouldEmit;
        public readonly bool IsCrawlerDrag;
        public readonly float Severity01;
        public readonly float LateralJitterSign;

        public BleedTrailStepDecision(
            bool shouldEmit,
            bool isCrawlerDrag,
            float severity01,
            float lateralJitterSign)
        {
            ShouldEmit = shouldEmit;
            IsCrawlerDrag = isCrawlerDrag;
            Severity01 = severity01;
            LateralJitterSign = lateralJitterSign;
        }
    }

    public struct ZombieBleedTrailState
    {
        private float _accumulatedDistanceM;
        private float _cooldownSec;
        private int _stepCounter;

        public float AccumulatedDistanceMeters => _accumulatedDistanceM;

        public void Reset()
        {
            _accumulatedDistanceM = 0f;
            _cooldownSec = 0f;
            _stepCounter = 0;
        }

        public BleedTrailStepDecision Step(
            float horizontalDistanceMovedM,
            float dt,
            float healthRatio01,
            bool isDead,
            bool isCrawler,
            byte dismemberMask,
            bool reducedGore)
        {
            float safeDt = ZombieBleedTrailDomain.IsFinite(dt) && dt > 0f ? dt : 0f;
            if (_cooldownSec > 0f)
                _cooldownSec = MathF.Max(0f, _cooldownSec - safeDt);

            if (!ZombieBleedTrailDomain.IsEligibleToBleed(healthRatio01, isDead, isCrawler, dismemberMask, reducedGore))
            {
                _accumulatedDistanceM = 0f;
                return default;
            }

            if (!ZombieBleedTrailDomain.IsFinite(horizontalDistanceMovedM) || horizontalDistanceMovedM <= 0f)
                return default;

            if (horizontalDistanceMovedM > ZombieBleedTrailDomain.MaxValidStepDistanceMeters)
            {
                _accumulatedDistanceM = 0f;
                return default;
            }

            _accumulatedDistanceM += horizontalDistanceMovedM;
            float spacing = ZombieBleedTrailDomain.ResolveSpacingMeters(healthRatio01, isCrawler, dismemberMask);

            if (_accumulatedDistanceM >= spacing && _cooldownSec <= 0f)
            {
                _accumulatedDistanceM = 0f;
                _cooldownSec = ZombieBleedTrailDomain.MinEmitCooldownSeconds;
                _stepCounter++;

                float safeHp = ZombieBleedTrailDomain.IsFinite(healthRatio01) ? healthRatio01 : 0.5f;
                float severity = isCrawler
                    ? 0.90f
                    : (dismemberMask != 0 ? 0.80f : ZombieBleedTrailDomain.Clamp01(1.0f - safeHp));
                float jitterSign = (_stepCounter & 1) == 0 ? 1.0f : -1.0f;

                return new BleedTrailStepDecision(true, isCrawler, severity, jitterSign);
            }

            return default;
        }
    }

    /// <summary>
    /// Pure C# distance-stepped solver for wounded zombie bleed trails and crawler drag smears.
    /// Zero UnityEngine references, zero allocations.
    /// </summary>
    public static class ZombieBleedTrailDomain
    {
        public const float WoundedHealthRatioThreshold = 0.60f;
        public const float CriticalHealthRatioThreshold = 0.25f;
        public const float WoundedDropSpacingMeters = 0.65f;
        public const float CriticalDropSpacingMeters = 0.45f;
        public const float CrawlerDragSpacingMeters = 0.35f;
        public const float MaxValidStepDistanceMeters = 2.50f;
        public const float MinEmitCooldownSeconds = 0.14f;

        public static bool IsEligibleToBleed(
            float healthRatio01,
            bool isDead,
            bool isCrawler,
            byte dismemberMask,
            bool reducedGore)
        {
            if (isDead || reducedGore)
                return false;

            if (isCrawler || dismemberMask != 0)
                return true;

            return IsFinite(healthRatio01)
                && healthRatio01 > 0f
                && healthRatio01 <= WoundedHealthRatioThreshold;
        }

        public static float ResolveSpacingMeters(
            float healthRatio01,
            bool isCrawler,
            byte dismemberMask)
        {
            if (isCrawler)
                return CrawlerDragSpacingMeters;

            if (dismemberMask != 0 || (IsFinite(healthRatio01) && healthRatio01 <= CriticalHealthRatioThreshold))
                return CriticalDropSpacingMeters;

            return WoundedDropSpacingMeters;
        }

        internal static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        internal static float Clamp01(float v)
        {
            if (!IsFinite(v) || v <= 0f) return 0f;
            if (v >= 1f) return 1f;
            return v;
        }
    }
}
