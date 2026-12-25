using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum AudioPriorityTier : byte
    {
        ThreatCritical = 1,
        CombatFeedback = 2,
        WeaponsPlayer = 3,
        StationsVo = 4,
        AmbienceFoley = 5
    }

    public enum CoopSurfaceAudioTag : byte
    {
        Default = 0,
        Asphalt = 1,
        Concrete = 2,
        Wood = 3,
        Metal = 4,
        Dirt = 5,
        Grass = 6,
        Gravel = 7
    }

    public readonly struct AudioBusTierSpec
    {
        public AudioPriorityTier Tier { get; }
        public string BusName { get; }
        public int MaxVoices { get; }
        public int UnityPriority { get; }
        public bool CanBeStolenByLowerTier { get; }
        public float DuckAmbienceDb { get; }
        public float DuckWeaponsDb { get; }

        public AudioBusTierSpec(
            AudioPriorityTier tier,
            string busName,
            int maxVoices,
            int unityPriority,
            bool canBeStolenByLowerTier,
            float duckAmbienceDb,
            float duckWeaponsDb)
        {
            Tier = tier;
            BusName = busName ?? throw new ArgumentNullException(nameof(busName));
            MaxVoices = Math.Max(0, maxVoices);
            UnityPriority = Math.Max(0, Math.Min(256, unityPriority));
            CanBeStolenByLowerTier = canBeStolenByLowerTier;
            DuckAmbienceDb = duckAmbienceDb;
            DuckWeaponsDb = duckWeaponsDb;
        }
    }

    /// <summary>
    /// 5-tier partitioned audio bus budget configuration and deterministic pitch/gain math (S011).
    /// </summary>
    public sealed class AudioBusPriorityConfig
    {
        public const float DefaultPitchVariation = 0.04f;
        public const float ThreatMinDistanceMeters = 2.0f;
        public const float ThreatMaxDistanceMeters = 35.0f;
        public const float DuckHoldSeconds = 0.90f;

        // S032A transient kill-confirm ducking and dedicated combat-feedback voice constants.
        public const float KillDuckWeaponsDb = -3.5f;
        public const float KillDuckAmbienceDb = -7.0f;
        public const float KillDuckHoldSeconds = 0.075f;
        public const float KillDuckAttackSeconds = 0.010f;
        public const float KillDuckReleaseSeconds = 0.140f;
        public const int CombatFeedbackDedicatedVoiceCount = 4;
        public const int CombatFeedbackDedicatedUnityPriority = 16;
        public const float CombatFeedbackSafetyCeilingDb = -1.0f;

        public const string BusThreatCritical = "BUS_THREAT_CRITICAL";
        public const string BusCombatFeedback = "BUS_COMBAT_FEEDBACK";
        public const string BusWeaponsPlayer = "BUS_WEAPONS_PLAYER";
        public const string BusStationsVo = "BUS_STATIONS_VO";
        public const string BusAmbienceFoley = "BUS_AMBIENCE_FOLEY";

        private const int TierCount = 5;
        private readonly AudioBusTierSpec[] _specs;
        private readonly int[] _offsets;

        public int TotalVoices { get; }

        private AudioBusPriorityConfig(AudioBusTierSpec[] specs)
        {
            _specs = specs;
            _offsets = new int[TierCount];
            int total = 0;
            for (int i = 0; i < TierCount; i++)
            {
                _offsets[i] = total;
                total += _specs[i].MaxVoices;
            }
            TotalVoices = total;
        }

        public static AudioBusPriorityConfig CreateDefaultV4()
        {
            var specs = new AudioBusTierSpec[TierCount]
            {
                new AudioBusTierSpec(AudioPriorityTier.ThreatCritical, BusThreatCritical, 12, 0, false, -6.0f, -2.0f),
                new AudioBusTierSpec(AudioPriorityTier.CombatFeedback, BusCombatFeedback, 16, 32, false, -2.0f, 0f),
                new AudioBusTierSpec(AudioPriorityTier.WeaponsPlayer, BusWeaponsPlayer, 20, 96, false, 0f, 0f),
                new AudioBusTierSpec(AudioPriorityTier.StationsVo, BusStationsVo, 8, 128, true, 0f, 0f),
                new AudioBusTierSpec(AudioPriorityTier.AmbienceFoley, BusAmbienceFoley, 12, 192, true, 0f, 0f)
            };
            return new AudioBusPriorityConfig(specs);
        }

        public static float DbToLinearGain(float db)
        {
            if (float.IsNaN(db) || float.IsPositiveInfinity(db))
                return 1f;
            if (db <= -80f || float.IsNegativeInfinity(db))
                return 0f;
            return (float)Math.Pow(10.0, db / 20.0);
        }

        public static float ComputePitchFactor(uint seed, float variation = DefaultPitchVariation)
        {
            if (float.IsNaN(variation) || float.IsInfinity(variation) || variation <= 0f)
                return 1f;

            float clampedVar = Math.Min(0.5f, variation);
            uint hash = DeterministicBallisticsPrng.SplitMix32(seed);
            float unit = (hash & 0x00FFFFFFu) / 16777215.0f;
            float factor = 1f + (unit * 2f - 1f) * clampedVar;
            float min = 1f - clampedVar;
            float max = 1f + clampedVar;
            if (factor < min) return min;
            if (factor > max) return max;
            return factor;
        }

        public AudioBusTierSpec GetSpec(AudioPriorityTier tier)
        {
            int index = ToTierIndex(tier);
            return _specs[index];
        }

        public int GetTierOffset(AudioPriorityTier tier)
        {
            int index = ToTierIndex(tier);
            return _offsets[index];
        }

        internal static int ToTierIndex(AudioPriorityTier tier)
        {
            int index = (int)tier - 1;
            if (index < 0 || index >= TierCount)
                throw new ArgumentOutOfRangeException(nameof(tier), "AudioPriorityTier must be in ThreatCritical..AmbienceFoley.");
            return index;
        }
    }

    /// <summary>
    /// Pre-allocated partitioned voice allocator with strict per-tier stealing and threat ducking envelope (S011).
    /// Zero steady-state heap allocations.
    /// </summary>
    public sealed class PriorityVoiceBusAllocator
    {
        private const int TierCount = 5;

        private readonly AudioBusPriorityConfig _config;
        private readonly int _capacity;
        private readonly AudioPriorityTier[] _slotTiers;
        private readonly bool[] _slotActive;
        private readonly string[] _slotCueKeys;
        private readonly float[] _slotStartTimes;
        private readonly float[] _slotEndTimes;
        private readonly ulong[] _slotSequences;
        private readonly int[] _activeCounts = new int[TierCount];
        private readonly int[] _droppedCounts = new int[TierCount];

        private ulong _sequenceCounter;
        private float _threatDuckUntilSeconds = float.NegativeInfinity;
        private float _combatDuckUntilSeconds = float.NegativeInfinity;
        private float _lastNowSeconds;

        public int Capacity => _capacity;
        public int TotalStolenCount { get; private set; }
        public bool IsThreatDuckingActive { get; private set; }
        public float CurrentAmbienceDuckLinear { get; private set; } = 1f;
        public float CurrentWeaponsDuckLinear { get; private set; } = 1f;

        public PriorityVoiceBusAllocator(AudioBusPriorityConfig config = null)
        {
            _config = config ?? AudioBusPriorityConfig.CreateDefaultV4();
            _capacity = _config.TotalVoices;

            _slotTiers = new AudioPriorityTier[_capacity];
            _slotActive = new bool[_capacity];
            _slotCueKeys = new string[_capacity];
            _slotStartTimes = new float[_capacity];
            _slotEndTimes = new float[_capacity];
            _slotSequences = new ulong[_capacity];

            for (int t = 1; t <= TierCount; t++)
            {
                var tier = (AudioPriorityTier)t;
                AudioBusTierSpec spec = _config.GetSpec(tier);
                int offset = _config.GetTierOffset(tier);
                for (int i = 0; i < spec.MaxVoices; i++)
                {
                    _slotTiers[offset + i] = tier;
                }
            }
        }

        public bool TryAcquireVoice(
            AudioPriorityTier tier,
            string cueKey,
            float nowSeconds,
            float durationSeconds,
            out int slotIndex)
        {
            return TryAcquireVoice(tier, cueKey, nowSeconds, durationSeconds, out slotIndex, out _);
        }

        public bool TryAcquireVoice(
            AudioPriorityTier tier,
            string cueKey,
            float nowSeconds,
            float durationSeconds,
            out int slotIndex,
            out bool stoleExistingVoice)
        {
            int tierIndex = AudioBusPriorityConfig.ToTierIndex(tier);
            AudioBusTierSpec spec = _config.GetSpec(tier);
            int offset = _config.GetTierOffset(tier);
            int maxVoices = spec.MaxVoices;

            return TryAcquireInRange(
                tier,
                tierIndex,
                offset,
                maxVoices,
                cueKey,
                nowSeconds,
                durationSeconds,
                out slotIndex,
                out stoleExistingVoice);
        }

        /// <summary>
        /// Acquires a voice slot strictly within a reserved subrange of <paramref name="tier"/>'s partition.
        /// Steals only the oldest active voice within that reserved subrange when saturated.
        /// </summary>
        public bool TryAcquireReservedVoice(
            AudioPriorityTier tier,
            int firstReservedSlot,
            int reservedCount,
            string cueKey,
            float nowSeconds,
            float durationSeconds,
            out int slotIndex,
            out bool stoleExistingVoice)
        {
            int tierIndex = AudioBusPriorityConfig.ToTierIndex(tier);
            AudioBusTierSpec spec = _config.GetSpec(tier);
            int offset = _config.GetTierOffset(tier);
            int tierEnd = offset + spec.MaxVoices;

            if (reservedCount <= 0 || firstReservedSlot < offset || firstReservedSlot + reservedCount > tierEnd)
            {
                slotIndex = -1;
                stoleExistingVoice = false;
                _droppedCounts[tierIndex]++;
                return false;
            }

            return TryAcquireInRange(
                tier,
                tierIndex,
                firstReservedSlot,
                reservedCount,
                cueKey,
                nowSeconds,
                durationSeconds,
                out slotIndex,
                out stoleExistingVoice);
        }

        private bool TryAcquireInRange(
            AudioPriorityTier tier,
            int tierIndex,
            int rangeOffset,
            int rangeCount,
            string cueKey,
            float nowSeconds,
            float durationSeconds,
            out int slotIndex,
            out bool stoleExistingVoice)
        {
            if (rangeCount <= 0)
            {
                slotIndex = -1;
                stoleExistingVoice = false;
                _droppedCounts[tierIndex]++;
                return false;
            }

            float safeNow = SanitizeTime(nowSeconds);
            float safeDuration = (float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds))
                ? 0.25f
                : Math.Max(0.01f, durationSeconds);

            int chosen = -1;
            for (int i = 0; i < rangeCount; i++)
            {
                int idx = rangeOffset + i;
                if (!_slotActive[idx])
                {
                    chosen = idx;
                    break;
                }
            }

            if (chosen >= 0)
            {
                stoleExistingVoice = false;
                _activeCounts[tierIndex]++;
            }
            else
            {
                // Partition/subrange is full: steal only the oldest started voice inside this range.
                int oldestIdx = rangeOffset;
                float oldestStart = _slotStartTimes[rangeOffset];
                ulong oldestSeq = _slotSequences[rangeOffset];

                for (int i = 1; i < rangeCount; i++)
                {
                    int idx = rangeOffset + i;
                    float start = _slotStartTimes[idx];
                    ulong seq = _slotSequences[idx];
                    if (start < oldestStart || (start == oldestStart && seq < oldestSeq))
                    {
                        oldestStart = start;
                        oldestSeq = seq;
                        oldestIdx = idx;
                    }
                }

                chosen = oldestIdx;
                stoleExistingVoice = true;
                _droppedCounts[tierIndex]++;
                TotalStolenCount++;
            }

            _sequenceCounter++;
            _slotActive[chosen] = true;
            _slotCueKeys[chosen] = cueKey ?? string.Empty;
            _slotStartTimes[chosen] = safeNow;
            _slotEndTimes[chosen] = safeNow + safeDuration;
            _slotSequences[chosen] = _sequenceCounter;

            _lastNowSeconds = safeNow;
            if (tier == AudioPriorityTier.ThreatCritical)
            {
                float holdUntil = safeNow + AudioBusPriorityConfig.DuckHoldSeconds;
                if (holdUntil > _threatDuckUntilSeconds)
                    _threatDuckUntilSeconds = holdUntil;
            }
            else if (tier == AudioPriorityTier.CombatFeedback)
            {
                float holdUntil = safeNow + AudioBusPriorityConfig.DuckHoldSeconds;
                if (holdUntil > _combatDuckUntilSeconds)
                    _combatDuckUntilSeconds = holdUntil;
            }

            UpdateDucking(safeNow);
            slotIndex = chosen;
            return true;
        }

        public void Tick(float nowSeconds)
        {
            float safeNow = SanitizeTime(nowSeconds);
            _lastNowSeconds = safeNow;

            for (int i = 0; i < _capacity; i++)
            {
                if (!_slotActive[i])
                    continue;

                if (safeNow >= _slotEndTimes[i])
                {
                    _slotActive[i] = false;
                    _slotCueKeys[i] = null;
                    int tierIdx = AudioBusPriorityConfig.ToTierIndex(_slotTiers[i]);
                    if (_activeCounts[tierIdx] > 0)
                        _activeCounts[tierIdx]--;
                }
            }

            UpdateDucking(safeNow);
        }

        public bool ReleaseSlot(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _capacity || !_slotActive[slotIndex])
                return false;

            _slotActive[slotIndex] = false;
            _slotCueKeys[slotIndex] = null;
            int tierIdx = AudioBusPriorityConfig.ToTierIndex(_slotTiers[slotIndex]);
            if (_activeCounts[tierIdx] > 0)
                _activeCounts[tierIdx]--;

            UpdateDucking(_lastNowSeconds);
            return true;
        }

        public void Reset()
        {
            for (int i = 0; i < _capacity; i++)
            {
                _slotActive[i] = false;
                _slotCueKeys[i] = null;
                _slotStartTimes[i] = 0f;
                _slotEndTimes[i] = 0f;
                _slotSequences[i] = 0UL;
            }

            for (int i = 0; i < TierCount; i++)
            {
                _activeCounts[i] = 0;
                _droppedCounts[i] = 0;
            }

            _sequenceCounter = 0UL;
            _threatDuckUntilSeconds = float.NegativeInfinity;
            _combatDuckUntilSeconds = float.NegativeInfinity;
            _lastNowSeconds = 0f;
            TotalStolenCount = 0;
            IsThreatDuckingActive = false;
            CurrentAmbienceDuckLinear = 1f;
            CurrentWeaponsDuckLinear = 1f;
        }

        public int GetActiveCount(AudioPriorityTier tier)
        {
            return _activeCounts[AudioBusPriorityConfig.ToTierIndex(tier)];
        }

        public int GetDroppedCount(AudioPriorityTier tier)
        {
            return _droppedCounts[AudioBusPriorityConfig.ToTierIndex(tier)];
        }

        public AudioPriorityTier GetSlotTier(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return _slotTiers[slotIndex];
        }

        public string GetSlotCueKey(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return _slotCueKeys[slotIndex];
        }

        public bool IsSlotActive(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return _slotActive[slotIndex];
        }

        public float GetSlotStartTime(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return _slotStartTimes[slotIndex];
        }

        public float GetSlotEndTime(int slotIndex)
        {
            ValidateSlotIndex(slotIndex);
            return _slotEndTimes[slotIndex];
        }

        private void UpdateDucking(float nowSeconds)
        {
            bool threatActive = _activeCounts[0] > 0 || nowSeconds < _threatDuckUntilSeconds;
            bool combatActive = _activeCounts[1] > 0 || nowSeconds < _combatDuckUntilSeconds;

            IsThreatDuckingActive = threatActive;

            float ambDb = 0f;
            float wpnDb = 0f;

            if (threatActive)
            {
                AudioBusTierSpec threatSpec = _config.GetSpec(AudioPriorityTier.ThreatCritical);
                ambDb = Math.Min(ambDb, threatSpec.DuckAmbienceDb);
                wpnDb = Math.Min(wpnDb, threatSpec.DuckWeaponsDb);
            }

            if (combatActive)
            {
                AudioBusTierSpec combatSpec = _config.GetSpec(AudioPriorityTier.CombatFeedback);
                ambDb = Math.Min(ambDb, combatSpec.DuckAmbienceDb);
                wpnDb = Math.Min(wpnDb, combatSpec.DuckWeaponsDb);
            }

            CurrentAmbienceDuckLinear = AudioBusPriorityConfig.DbToLinearGain(ambDb);
            CurrentWeaponsDuckLinear = AudioBusPriorityConfig.DbToLinearGain(wpnDb);
        }

        private void ValidateSlotIndex(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= _capacity)
                throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        private static float SanitizeTime(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 0f;
            return value;
        }
    }
}
