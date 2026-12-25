using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum HitConfirmLayer : byte
    {
        None = 0,
        BodyTick = 1,
        ArmorClank = 2,
        HeadshotCrack = 3,
        KillChirpStandard = 4,
        KillChirpHeadshot = 5,
        MultiKillAccent = 6
    }

    public readonly struct HitAudioDispatchPlan
    {
        public readonly HitConfirmLayer PrimaryLayer;
        public readonly HitConfirmLayer SecondaryLayer;
        public readonly float PrimaryPitch;
        public readonly float SecondaryPitch;
        public readonly float PrimaryVolume;
        public readonly float SecondaryVolume;
        public readonly float DuckWeaponsDb;
        public readonly float DuckAmbienceDb;
        public readonly float DuckHoldSeconds;
        public readonly HitConfirmLayer AccentLayer;
        public readonly float AccentPitch;
        public readonly float AccentVolume;
        public readonly int MultiKillCount;
        public readonly int RapidHitStreakCount;

        public bool HasAnyAudio =>
            PrimaryLayer != HitConfirmLayer.None ||
            SecondaryLayer != HitConfirmLayer.None ||
            AccentLayer != HitConfirmLayer.None;

        public HitAudioDispatchPlan(
            HitConfirmLayer primaryLayer,
            HitConfirmLayer secondaryLayer,
            float primaryPitch,
            float secondaryPitch,
            float primaryVolume,
            float secondaryVolume,
            float duckWeaponsDb,
            float duckAmbienceDb,
            float duckHoldSeconds)
            : this(
                primaryLayer,
                secondaryLayer,
                primaryPitch,
                secondaryPitch,
                primaryVolume,
                secondaryVolume,
                duckWeaponsDb,
                duckAmbienceDb,
                duckHoldSeconds,
                HitConfirmLayer.None,
                1f,
                0f,
                0,
                0)
        {
        }

        public HitAudioDispatchPlan(
            HitConfirmLayer primaryLayer,
            HitConfirmLayer secondaryLayer,
            float primaryPitch,
            float secondaryPitch,
            float primaryVolume,
            float secondaryVolume,
            float duckWeaponsDb,
            float duckAmbienceDb,
            float duckHoldSeconds,
            HitConfirmLayer accentLayer,
            float accentPitch,
            float accentVolume,
            int multiKillCount,
            int rapidHitStreakCount)
        {
            PrimaryLayer = primaryLayer;
            SecondaryLayer = secondaryLayer;
            PrimaryPitch = primaryPitch;
            SecondaryPitch = secondaryPitch;
            PrimaryVolume = primaryVolume;
            SecondaryVolume = secondaryVolume;
            DuckWeaponsDb = duckWeaponsDb;
            DuckAmbienceDb = duckAmbienceDb;
            DuckHoldSeconds = duckHoldSeconds;
            AccentLayer = accentLayer;
            AccentPitch = accentPitch;
            AccentVolume = accentVolume;
            MultiKillCount = multiKillCount;
            RapidHitStreakCount = rapidHitStreakCount;
        }
    }

    /// <summary>
    /// Deterministic hit/kill audio layering, rapid-hit streak pitch escalation,
    /// multi-kill cadence accenting, and shotgun/explosive anti-clip coalescing (S032A).
    /// Pure C# — zero UnityEngine or PrimeTween dependencies.
    /// </summary>
    public sealed class CombatFeedbackAudioDomain
    {
        public const float RapidHitWindowSeconds = 0.28f;
        public const float PitchStepPerHit = 0.015f;
        public const float MaxStreakPitchBonus = 0.12f;
        public const float MinTickIntervalSeconds = 0.032f;
        public const float KillChirpMinIntervalSeconds = 0.055f;
        public const float MultiKillWindowSeconds = 1.20f;
        public const int MultiKillMinKills = 2;
        public const int MaxMultiKillPitchKills = 5;
        public const float MultiKillPitchStep = 0.04f;
        public const float PitchJitterRange = 0.03f;

        public const float ArmorClankBasePitch = 0.86f;
        public const float BodyTickBasePitch = 1.00f;
        public const float HeadshotCrackBasePitch = 1.20f;
        public const float KillChirpStandardBasePitch = 1.36f;
        public const float KillChirpHeadshotBasePitch = 1.40f;

        public const float BodyTickBaseVolume = 0.85f;
        public const float ArmorClankBaseVolume = 0.90f;
        public const float HeadshotCrackBaseVolume = 1.00f;
        public const float KillChirpStandardBaseVolume = 1.00f;
        public const float KillChirpHeadshotBaseVolume = 1.00f;
        public const float MultiKillAccentBaseVolume = 0.78f;

        private bool _hasAnyHit;
        private bool _hasAnyKill;
        private bool _hasMultiKillAccent;
        private float _lastHitTime;
        private float _lastKillTime;
        private float _lastMultiKillAccentTime;
        private int _rapidHitCount;
        private int _multiKillCount;
        private int _lastNonKillRank;

        public int RapidHitCount => _rapidHitCount;
        public int MultiKillCount => _multiKillCount;
        public float LastHitTime => _hasAnyHit ? _lastHitTime : -10f;
        public float LastKillTime => _hasAnyKill ? _lastKillTime : -10f;

        /// <summary>
        /// Computes a deterministic pitch jitter offset strictly inside [-0.03f, +0.03f]
        /// with zero heap allocations.
        /// </summary>
        public static float ComputeDeterministicJitter(uint deterministicSeed)
        {
            uint hash = DeterministicBallisticsPrng.SplitMix32(deterministicSeed);
            float unit = (hash & 0x00FFFFFFu) / 16777215.0f;
            float offset = (unit * 2.0f - 1.0f) * PitchJitterRange;
            if (offset < -PitchJitterRange) return -PitchJitterRange;
            if (offset > PitchJitterRange) return PitchJitterRange;
            return offset;
        }

        public void Reset()
        {
            _hasAnyHit = false;
            _hasAnyKill = false;
            _hasMultiKillAccent = false;
            _lastHitTime = 0f;
            _lastKillTime = 0f;
            _lastMultiKillAccentTime = 0f;
            _rapidHitCount = 0;
            _multiKillCount = 0;
            _lastNonKillRank = 0;
        }

        public HitAudioDispatchPlan EvaluateHit(
            float simTime,
            bool isHeadshot,
            bool isArmor,
            bool isKill,
            uint deterministicSeed)
        {
            float safeTime = (float.IsNaN(simTime) || float.IsInfinity(simTime)) ? 0f : simTime;

            if (_hasAnyHit && safeTime < _lastHitTime - 0.001f)
            {
                Reset();
            }

            HitConfirmLayer candidatePrimary = isHeadshot
                ? HitConfirmLayer.HeadshotCrack
                : (isArmor ? HitConfirmLayer.ArmorClank : HitConfirmLayer.BodyTick);
            int candidateRank = GetPrimaryRank(candidatePrimary);

            if (!isKill)
            {
                if (_hasAnyHit && (safeTime - _lastHitTime) < MinTickIntervalSeconds && candidateRank <= _lastNonKillRank)
                {
                    return default;
                }

                UpdateRapidHitStreak(safeTime);
                _lastHitTime = safeTime;
                _hasAnyHit = true;
                _lastNonKillRank = candidateRank;

                float streakBonus = ComputeStreakBonus();
                float primaryPitch = ClampPitch(
                    GetBasePitch(candidatePrimary) + streakBonus + ComputeDeterministicJitter(deterministicSeed));

                return new HitAudioDispatchPlan(
                    candidatePrimary,
                    HitConfirmLayer.None,
                    primaryPitch,
                    1.0f,
                    GetBaseVolume(candidatePrimary),
                    0f,
                    0f,
                    0f,
                    0f,
                    HitConfirmLayer.None,
                    1.0f,
                    0f,
                    _multiKillCount,
                    _rapidHitCount);
            }

            // Lethal hits always bypass the non-kill tick coalesce window, while coalescing
            // simultaneous explosive/shotgun multi-kill chirps within KillChirpMinIntervalSeconds.
            if (_hasAnyKill && (safeTime - _lastKillTime) < KillChirpMinIntervalSeconds)
            {
                if ((safeTime - _lastKillTime) <= MultiKillWindowSeconds)
                {
                    _multiKillCount++;
                }

                if (_multiKillCount >= MultiKillMinKills &&
                    (!_hasMultiKillAccent || (safeTime - _lastMultiKillAccentTime) >= KillChirpMinIntervalSeconds))
                {
                    _lastMultiKillAccentTime = safeTime;
                    _hasMultiKillAccent = true;

                    return new HitAudioDispatchPlan(
                        HitConfirmLayer.None,
                        HitConfirmLayer.None,
                        1.0f,
                        1.0f,
                        0f,
                        0f,
                        AudioBusPriorityConfig.KillDuckWeaponsDb,
                        AudioBusPriorityConfig.KillDuckAmbienceDb,
                        AudioBusPriorityConfig.KillDuckHoldSeconds,
                        HitConfirmLayer.MultiKillAccent,
                        ComputeMultiKillAccentPitch(_multiKillCount),
                        MultiKillAccentBaseVolume,
                        _multiKillCount,
                        _rapidHitCount);
                }

                return default;
            }

            UpdateRapidHitStreak(safeTime);
            if (_hasAnyKill && (safeTime - _lastKillTime) <= MultiKillWindowSeconds)
            {
                _multiKillCount++;
            }
            else
            {
                _multiKillCount = 1;
            }

            _lastHitTime = safeTime;
            _hasAnyHit = true;
            _lastKillTime = safeTime;
            _hasAnyKill = true;
            _lastNonKillRank = 3;

            HitConfirmLayer secondaryLayer = isHeadshot
                ? HitConfirmLayer.KillChirpHeadshot
                : HitConfirmLayer.KillChirpStandard;

            float killStreakBonus = ComputeStreakBonus();
            float killPrimaryPitch = ClampPitch(
                GetBasePitch(candidatePrimary) + killStreakBonus + ComputeDeterministicJitter(deterministicSeed));
            float killSecondaryPitch = ClampPitch(
                GetBasePitch(secondaryLayer) + (killStreakBonus * 0.5f) + ComputeDeterministicJitter(deterministicSeed ^ 0x9E3779B9u));

            HitConfirmLayer accentLayer = HitConfirmLayer.None;
            float accentPitch = 1.0f;
            float accentVolume = 0f;
            if (_multiKillCount >= MultiKillMinKills)
            {
                accentLayer = HitConfirmLayer.MultiKillAccent;
                accentPitch = ComputeMultiKillAccentPitch(_multiKillCount);
                accentVolume = MultiKillAccentBaseVolume;
                _lastMultiKillAccentTime = safeTime;
                _hasMultiKillAccent = true;
            }

            return new HitAudioDispatchPlan(
                candidatePrimary,
                secondaryLayer,
                killPrimaryPitch,
                killSecondaryPitch,
                GetBaseVolume(candidatePrimary),
                GetBaseVolume(secondaryLayer),
                AudioBusPriorityConfig.KillDuckWeaponsDb,
                AudioBusPriorityConfig.KillDuckAmbienceDb,
                AudioBusPriorityConfig.KillDuckHoldSeconds,
                accentLayer,
                accentPitch,
                accentVolume,
                _multiKillCount,
                _rapidHitCount);
        }

        private void UpdateRapidHitStreak(float safeTime)
        {
            if (_hasAnyHit && (safeTime - _lastHitTime) <= RapidHitWindowSeconds)
            {
                _rapidHitCount++;
            }
            else
            {
                _rapidHitCount = 0;
            }
        }

        private float ComputeStreakBonus()
        {
            float bonus = _rapidHitCount * PitchStepPerHit;
            return bonus > MaxStreakPitchBonus ? MaxStreakPitchBonus : bonus;
        }

        private static float ComputeMultiKillAccentPitch(int multiKillCount)
        {
            int clampedSteps = Math.Max(0, Math.Min(MaxMultiKillPitchKills - 1, multiKillCount - 1));
            return ClampPitch(1.0f + clampedSteps * MultiKillPitchStep);
        }

        private static int GetPrimaryRank(HitConfirmLayer layer)
        {
            switch (layer)
            {
                case HitConfirmLayer.ArmorClank: return 1;
                case HitConfirmLayer.BodyTick: return 2;
                case HitConfirmLayer.HeadshotCrack: return 3;
                default: return 0;
            }
        }

        private static float GetBasePitch(HitConfirmLayer layer)
        {
            switch (layer)
            {
                case HitConfirmLayer.ArmorClank: return ArmorClankBasePitch;
                case HitConfirmLayer.BodyTick: return BodyTickBasePitch;
                case HitConfirmLayer.HeadshotCrack: return HeadshotCrackBasePitch;
                case HitConfirmLayer.KillChirpStandard: return KillChirpStandardBasePitch;
                case HitConfirmLayer.KillChirpHeadshot: return KillChirpHeadshotBasePitch;
                default: return 1.0f;
            }
        }

        private static float GetBaseVolume(HitConfirmLayer layer)
        {
            switch (layer)
            {
                case HitConfirmLayer.ArmorClank: return ArmorClankBaseVolume;
                case HitConfirmLayer.BodyTick: return BodyTickBaseVolume;
                case HitConfirmLayer.HeadshotCrack: return HeadshotCrackBaseVolume;
                case HitConfirmLayer.KillChirpStandard: return KillChirpStandardBaseVolume;
                case HitConfirmLayer.KillChirpHeadshot: return KillChirpHeadshotBaseVolume;
                case HitConfirmLayer.MultiKillAccent: return MultiKillAccentBaseVolume;
                default: return 0f;
            }
        }

        private static float ClampPitch(float pitch)
        {
            if (float.IsNaN(pitch) || float.IsInfinity(pitch))
                return 1.0f;
            if (pitch < 0.25f) return 0.25f;
            if (pitch > 3.0f) return 3.0f;
            return pitch;
        }
    }
}
