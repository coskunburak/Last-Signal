using System;

namespace LastSignal.CoopZombies.Domain
{
    public readonly struct AmmoModSpec
    {
        public readonly AmmoModType Type;
        public readonly float ProcChance;
        public readonly float IcdSeconds;
        public readonly float DurationSeconds;
        public readonly float PrimaryValue;
        public readonly int SecondaryTargets;
        public readonly float RadiusMeters;

        public AmmoModSpec(
            AmmoModType type,
            float procChance,
            float icdSeconds,
            float durationSeconds,
            float primaryValue,
            int secondaryTargets,
            float radiusMeters)
        {
            Type = type;
            ProcChance = procChance;
            IcdSeconds = icdSeconds;
            DurationSeconds = durationSeconds;
            PrimaryValue = primaryValue;
            SecondaryTargets = secondaryTargets;
            RadiusMeters = radiusMeters;
        }
    }

    public static class AmmoModCatalog
    {
        public static AmmoModSpec GetSpec(AmmoModType mod)
        {
            switch (mod)
            {
                case AmmoModType.Incendiary:
                    return new AmmoModSpec(
                        AmmoModType.Incendiary,
                        BalanceCatalog.IncendiaryProcChance,
                        BalanceCatalog.IncendiaryIcdSeconds,
                        BalanceCatalog.IncendiaryBurnDurationSeconds,
                        BalanceCatalog.IncendiaryBurnDpsRatio,
                        BalanceCatalog.IncendiarySpreadTargets,
                        BalanceCatalog.IncendiarySpreadRadiusMeters);

                case AmmoModType.CryoSlow:
                    return new AmmoModSpec(
                        AmmoModType.CryoSlow,
                        BalanceCatalog.CryoSlowProcChance,
                        BalanceCatalog.CryoSlowIcdSeconds,
                        BalanceCatalog.CryoSlowDurationSeconds,
                        BalanceCatalog.CryoShatterDamageBonus,
                        0,
                        0f);

                case AmmoModType.ArcChain:
                    return new AmmoModSpec(
                        AmmoModType.ArcChain,
                        BalanceCatalog.ArcChainProcChance,
                        BalanceCatalog.ArcChainIcdSeconds,
                        BalanceCatalog.ArcChainStunSeconds,
                        BalanceCatalog.ArcChainBonusDamage,
                        BalanceCatalog.ArcChainMaxTargets,
                        BalanceCatalog.ArcChainRadiusMeters);

                case AmmoModType.ArmorShred:
                    return new AmmoModSpec(
                        AmmoModType.ArmorShred,
                        BalanceCatalog.ArmorShredProcChance,
                        BalanceCatalog.ArmorShredIcdSeconds,
                        0f,
                        BalanceCatalog.ArmorShredBossBonusMultiplier,
                        0,
                        0f);

                default:
                    return default;
            }
        }
    }

    /// <summary>
    /// Deterministic, zero-alloc per-weapon Ammo Mod ICD &amp; proc tracker (S017 WP-05).
    /// </summary>
    public sealed class AmmoModProcTracker
    {
        private const float TimeEpsilon = 1e-4f;
        private readonly float[] _nextReadyTime = new float[5];
        private uint _rngState;
        private float _lastEvaluatedTime = float.NegativeInfinity;
        private bool _forceNextProcForTest;

        public AmmoModProcTracker(uint seed = 0x517A017u)
        {
            _rngState = seed == 0u ? 0x517A017u : seed;
            Reset(seed);
        }

        public void SetForceNextProcForTest(bool force) => _forceNextProcForTest = force;

        public void Reset(uint seed = 0x517A017u)
        {
            _rngState = seed == 0u ? 0x517A017u : seed;
            _lastEvaluatedTime = float.NegativeInfinity;
            _forceNextProcForTest = false;
            for (int i = 0; i < _nextReadyTime.Length; i++)
                _nextReadyTime[i] = float.NegativeInfinity;
        }

        public float GetCooldownRemaining(AmmoModType mod, float nowSeconds)
        {
            int idx = (int)mod;
            if (idx <= 0 || idx >= _nextReadyTime.Length)
                return 0f;
            if (float.IsNaN(nowSeconds) || float.IsInfinity(nowSeconds))
                return 0f;

            float readyAt = _nextReadyTime[idx];
            if (float.IsNegativeInfinity(readyAt) || nowSeconds >= readyAt)
                return 0f;

            return readyAt - nowSeconds;
        }

        public bool TryRollProc(AmmoModType mod, float nowSeconds, out AmmoModSpec spec)
        {
            spec = AmmoModCatalog.GetSpec(mod);
            int idx = (int)mod;
            if (idx <= 0 || idx >= _nextReadyTime.Length || spec.Type == AmmoModType.None)
                return false;

            if (float.IsNaN(nowSeconds) || float.IsInfinity(nowSeconds) || nowSeconds < 0f)
                return false;

            if (!float.IsNegativeInfinity(_lastEvaluatedTime) && nowSeconds < _lastEvaluatedTime - TimeEpsilon)
            {
                for (int i = 0; i < _nextReadyTime.Length; i++)
                    _nextReadyTime[i] = float.NegativeInfinity;
            }
            _lastEvaluatedTime = nowSeconds;

            float readyAt = _nextReadyTime[idx];
            if (!float.IsNegativeInfinity(readyAt) && nowSeconds + TimeEpsilon < readyAt)
                return false;

            bool triggered;
            if (_forceNextProcForTest)
            {
                _forceNextProcForTest = false;
                triggered = true;
            }
            else
            {
                float roll = DeterministicBallisticsPrng.NextUnitFloat(ref _rngState);
                triggered = roll < spec.ProcChance;
            }

            if (!triggered)
                return false;

            _nextReadyTime[idx] = nowSeconds + spec.IcdSeconds;
            return true;
        }
    }
}
