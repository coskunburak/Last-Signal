using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum PowerUpType : byte
    {
        MaxAmmo = 0,
        DoubleSignal = 1,
        InstaDismember = 2,
        Carpenter = 3,
        PowerSurge = 4
    }

    /// <summary>
    /// Host-authoritative 5-item shuffle-bag power-up pool with pity escalation,
    /// anti-repeat seam guard, and wave drop caps (BL-CZ-PWR).
    /// </summary>
    public sealed class CoopPowerUpDropPool
    {
        private const int BagSize = 5;

        private readonly PowerUpType[] _bag = new PowerUpType[BagSize];
        private Random _rng;
        private int _bagIndex;
        private int _killsSinceLastDrop;
        private int _dropsThisWave;
        private PowerUpType _lastDropped;
        private bool _hasLastDropped;

        public int KillsSinceLastDrop => _killsSinceLastDrop;
        public int DropsThisWave => _dropsThisWave;
        public PowerUpType LastDropped => _lastDropped;
        public bool HasLastDropped => _hasLastDropped;

        public CoopPowerUpDropPool(int seed = 2026)
        {
            _rng = new Random(seed);
            RefillAndShuffleBag();
        }

        public static int GetMaxDropsForWave(int currentWave)
        {
            return currentWave >= BalanceCatalog.PowerUpHighCapStartWave
                ? BalanceCatalog.PowerUpMaxDropsPerWaveHigh
                : BalanceCatalog.PowerUpMaxDropsPerWaveBase;
        }

        public float GetCurrentDropChance()
        {
            return Math.Min(1.0f, BalanceCatalog.PowerUpBaseDropChance + _killsSinceLastDrop * BalanceCatalog.PowerUpPityStepPerKill);
        }

        public bool TryRollDrop(int currentWave, out PowerUpType droppedType)
        {
            if (_dropsThisWave >= GetMaxDropsForWave(currentWave))
            {
                droppedType = default;
                return false;
            }

            float chance = GetCurrentDropChance();
            if (_rng.NextDouble() >= chance)
            {
                _killsSinceLastDrop++;
                droppedType = default;
                return false;
            }

            droppedType = DrawNextFromBag();
            _killsSinceLastDrop = 0;
            _dropsThisWave++;
            return true;
        }

        public PowerUpType ForceDrawNext()
        {
            return DrawNextFromBag();
        }

        public void ResetWaveCounter()
        {
            _dropsThisWave = 0;
        }

        public void ResetAll(int? seed = null)
        {
            if (seed.HasValue)
                _rng = new Random(seed.Value);

            _killsSinceLastDrop = 0;
            _dropsThisWave = 0;
            _lastDropped = PowerUpType.MaxAmmo;
            _hasLastDropped = false;
            RefillAndShuffleBag();
        }

        private PowerUpType DrawNextFromBag()
        {
            if (_bagIndex >= BagSize)
                RefillAndShuffleBag();

            PowerUpType drawn = _bag[_bagIndex++];
            _lastDropped = drawn;
            _hasLastDropped = true;
            return drawn;
        }

        private void RefillAndShuffleBag()
        {
            _bag[0] = PowerUpType.MaxAmmo;
            _bag[1] = PowerUpType.DoubleSignal;
            _bag[2] = PowerUpType.InstaDismember;
            _bag[3] = PowerUpType.Carpenter;
            _bag[4] = PowerUpType.PowerSurge;

            // In-place Fisher-Yates shuffle
            for (int i = BagSize - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                PowerUpType tmp = _bag[i];
                _bag[i] = _bag[j];
                _bag[j] = tmp;
            }

            // Anti-repeat seam guard across bag boundaries
            if (_hasLastDropped && _bag[0] == _lastDropped)
            {
                int swapIdx = 1 + _rng.Next(BagSize - 1);
                PowerUpType tmp = _bag[0];
                _bag[0] = _bag[swapIdx];
                _bag[swapIdx] = tmp;
            }

            _bagIndex = 0;
        }
    }

    /// <summary>
    /// Zero-GC fixed-array tracker for active timed Power-Up buffs (DoubleSignal, InstaDismember, PowerSurge).
    /// </summary>
    public sealed class CoopActivePowerUpState
    {
        public const int PowerUpTypeCount = 5;

        private readonly double[] _endTimes = new double[PowerUpTypeCount];
        private readonly bool[] _active = new bool[PowerUpTypeCount];

        public static float GetDefaultDurationSeconds(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.DoubleSignal: return BalanceCatalog.DoubleSignalDurationSeconds;
                case PowerUpType.InstaDismember: return BalanceCatalog.InstaDismemberDurationSeconds;
                case PowerUpType.PowerSurge: return BalanceCatalog.PowerSurgeDurationSeconds;
                default: return 0f;
            }
        }

        public static bool IsTimedBuff(PowerUpType type)
        {
            return type == PowerUpType.DoubleSignal ||
                   type == PowerUpType.InstaDismember ||
                   type == PowerUpType.PowerSurge;
        }

        public void Activate(PowerUpType type, double currentServerTime, double? explicitServerEndTime = null)
        {
            if (!IsTimedBuff(type))
                return;
            if (double.IsNaN(currentServerTime) || double.IsInfinity(currentServerTime))
                return;

            int idx = (int)type;
            double endTime = explicitServerEndTime.HasValue
                ? explicitServerEndTime.Value
                : currentServerTime + GetDefaultDurationSeconds(type);

            if (double.IsNaN(endTime) || double.IsInfinity(endTime))
                return;

            _active[idx] = true;
            _endTimes[idx] = endTime;
        }

        public bool IsActive(PowerUpType type, double now)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= PowerUpTypeCount || double.IsNaN(now))
                return false;

            return _active[idx] && now < _endTimes[idx];
        }

        public float GetRemainingSeconds(PowerUpType type, double now)
        {
            if (!IsActive(type, now))
                return 0f;

            double remaining = _endTimes[(int)type] - now;
            return remaining > 0.0 ? (float)remaining : 0f;
        }

        public bool IsHudBlinking(PowerUpType type, double now)
        {
            if (!IsActive(type, now))
                return false;

            return GetRemainingSeconds(type, now) <= BalanceCatalog.PowerUpHudBlinkFinalSeconds;
        }

        public void Tick(double now, Action<PowerUpType> onExpired = null)
        {
            if (double.IsNaN(now))
                return;

            for (int i = 0; i < PowerUpTypeCount; i++)
            {
                if (_active[i] && now >= _endTimes[i])
                {
                    _active[i] = false;
                    _endTimes[i] = 0.0;
                    onExpired?.Invoke((PowerUpType)i);
                }
            }
        }

        public void ClearAll()
        {
            for (int i = 0; i < PowerUpTypeCount; i++)
            {
                _active[i] = false;
                _endTimes[i] = 0.0;
            }
        }
    }

    /// <summary>
    /// Validates whether a Power-Up orb can spawn safely inside the playable arena interior (BL-CZ-PWR).
    /// </summary>
    public static class PowerUpSpawnEligibilityEvaluator
    {
        public static bool CanSpawnPowerUp(
            bool hasEnteredArena,
            bool hasValidInteriorNavMesh,
            float clampDistanceMeters,
            bool isOnInteriorSideOfWindows,
            bool isReachableFromLivingPlayer)
        {
            if (!hasEnteredArena ||
                !hasValidInteriorNavMesh ||
                float.IsNaN(clampDistanceMeters) ||
                float.IsInfinity(clampDistanceMeters) ||
                clampDistanceMeters < 0f ||
                clampDistanceMeters > BalanceCatalog.PowerUpInteriorClampRadiusMeters ||
                !isOnInteriorSideOfWindows ||
                !isReachableFromLivingPlayer)
            {
                return false;
            }

            return true;
        }
    }
}
