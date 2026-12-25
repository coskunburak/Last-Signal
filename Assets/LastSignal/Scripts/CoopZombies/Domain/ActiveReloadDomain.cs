using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum ActiveReloadOutcome : byte
    {
        None = 0,
        IgnoredDebounce = 1,
        IgnoredAlreadyAttempted = 2,
        Perfect = 3,
        Fumble = 4
    }

    public readonly struct ActiveReloadConfig
    {
        public readonly float DebounceSec;
        public readonly float SweetSpotMinNorm;
        public readonly float SweetSpotMaxNorm;
        public readonly float PerfectTimeSkipNorm;
        public readonly float FumblePenaltySec;

        public static readonly ActiveReloadConfig Default =
            new ActiveReloadConfig(0.25f, 0.62f, 0.78f, 0.30f, 0.35f);

        public ActiveReloadConfig(
            float debounceSec,
            float sweetSpotMinNorm,
            float sweetSpotMaxNorm,
            float perfectTimeSkipNorm,
            float fumblePenaltySec)
        {
            DebounceSec = SanitizeNonNegative(debounceSec);
            float minNorm = ClampScalar(SanitizeNonNegative(sweetSpotMinNorm), 0f, 1f);
            float maxNorm = ClampScalar(SanitizeNonNegative(sweetSpotMaxNorm), minNorm, 1f);
            SweetSpotMinNorm = minNorm;
            SweetSpotMaxNorm = maxNorm;
            PerfectTimeSkipNorm = ClampScalar(SanitizeNonNegative(perfectTimeSkipNorm), 0f, 1f);
            FumblePenaltySec = SanitizeNonNegative(fumblePenaltySec);
        }

        private static float SanitizeNonNegative(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return 0f;
            return value;
        }

        private static float ClampScalar(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    /// <summary>
    /// Pure C# tactical 5-stage active reload timing, start debounce guard,
    /// sweet-spot evaluation, single-attempt locking, and fumble jam state machine (S-FEEL-07).
    /// </summary>
    public struct ActiveReloadState
    {
        public const float MaxStepSeconds = 0.05f;

        public bool IsReloadActive;
        public bool AttemptConsumed;
        public float ElapsedSec;
        public float TotalDurationSec;
        public float FumblePenaltyRemainingSec;
        public ActiveReloadOutcome LastOutcome;

        public bool IsFumblePaused => IsReloadActive && FumblePenaltyRemainingSec > 0f;

        public float NormalizedProgress
        {
            get
            {
                if (float.IsNaN(TotalDurationSec) || float.IsInfinity(TotalDurationSec) || TotalDurationSec <= 0.001f)
                    return 0f;
                if (float.IsNaN(ElapsedSec) || float.IsInfinity(ElapsedSec) || ElapsedSec <= 0f)
                    return 0f;

                float p = ElapsedSec / TotalDurationSec;
                if (p < 0f) return 0f;
                if (p > 1f) return 1f;
                return p;
            }
        }

        public void BeginReload(float totalDurationSec)
        {
            BeginReload(totalDurationSec, 0f);
        }

        public void BeginReload(float totalDurationSec, float initialNormalizedProgress)
        {
            AttemptConsumed = false;
            FumblePenaltyRemainingSec = 0f;
            LastOutcome = ActiveReloadOutcome.None;

            if (float.IsNaN(totalDurationSec) || float.IsInfinity(totalDurationSec) || totalDurationSec <= 0.001f)
            {
                IsReloadActive = false;
                TotalDurationSec = 0f;
                ElapsedSec = 0f;
                return;
            }

            float initNorm = (float.IsNaN(initialNormalizedProgress) || float.IsInfinity(initialNormalizedProgress))
                ? 0f
                : ClampScalar(initialNormalizedProgress, 0f, 1f);

            IsReloadActive = true;
            TotalDurationSec = totalDurationSec;
            ElapsedSec = totalDurationSec * initNorm;
        }

        public ActiveReloadOutcome TryActiveReloadInput(in ActiveReloadConfig config)
        {
            SanitizeState();
            if (!IsReloadActive || TotalDurationSec <= 0.001f)
                return ActiveReloadOutcome.None;

            if (AttemptConsumed)
            {
                LastOutcome = ActiveReloadOutcome.IgnoredAlreadyAttempted;
                return ActiveReloadOutcome.IgnoredAlreadyAttempted;
            }

            if (ElapsedSec < config.DebounceSec)
                return ActiveReloadOutcome.IgnoredDebounce;

            AttemptConsumed = true;
            float p = NormalizedProgress;
            if (p >= config.SweetSpotMinNorm && p <= config.SweetSpotMaxNorm)
            {
                LastOutcome = ActiveReloadOutcome.Perfect;
                ElapsedSec = Math.Min(TotalDurationSec, ElapsedSec + config.PerfectTimeSkipNorm * TotalDurationSec);
                return ActiveReloadOutcome.Perfect;
            }

            LastOutcome = ActiveReloadOutcome.Fumble;
            FumblePenaltyRemainingSec = config.FumblePenaltySec;
            return ActiveReloadOutcome.Fumble;
        }

        public bool Step(float dt)
        {
            SanitizeState();
            if (!IsReloadActive)
                return false;

            if (TotalDurationSec <= 0.001f)
            {
                IsReloadActive = false;
                return true;
            }

            float clampedDt = ClampDt(dt);
            if (clampedDt <= 0f)
                return false;

            if (FumblePenaltyRemainingSec > 0f)
            {
                FumblePenaltyRemainingSec -= clampedDt;
                if (FumblePenaltyRemainingSec < 0f)
                    FumblePenaltyRemainingSec = 0f;
                return false;
            }

            ElapsedSec = Math.Min(TotalDurationSec, ElapsedSec + clampedDt);
            if (ElapsedSec >= TotalDurationSec)
            {
                IsReloadActive = false;
                return true;
            }

            return false;
        }

        public void Reset()
        {
            IsReloadActive = false;
            AttemptConsumed = false;
            ElapsedSec = 0f;
            TotalDurationSec = 0f;
            FumblePenaltyRemainingSec = 0f;
            LastOutcome = ActiveReloadOutcome.None;
        }

        private void SanitizeState()
        {
            ElapsedSec = SanitizeNonNegative(ElapsedSec);
            TotalDurationSec = SanitizeNonNegative(TotalDurationSec);
            FumblePenaltyRemainingSec = SanitizeNonNegative(FumblePenaltyRemainingSec);
            if (TotalDurationSec > 0f && ElapsedSec > TotalDurationSec)
                ElapsedSec = TotalDurationSec;
        }

        private static float ClampDt(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return 0f;
            return dt > MaxStepSeconds ? MaxStepSeconds : dt;
        }

        private static float SanitizeNonNegative(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                return 0f;
            return value;
        }

        private static float ClampScalar(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public readonly struct LowAmmoCueResult
    {
        public readonly bool ShouldPlay;
        public readonly float PitchMultiplier;
        public readonly float VolumeScale;

        public LowAmmoCueResult(bool shouldPlay, float pitchMultiplier, float volumeScale)
        {
            ShouldPlay = shouldPlay;
            PitchMultiplier = pitchMultiplier;
            VolumeScale = volumeScale;
        }
    }

    /// <summary>
    /// Evaluates ascending-pitch metallic magazine-follower ping parameters on the final 3 rounds (S-FEEL-07).
    /// </summary>
    public static class LowAmmoCueCalculator
    {
        public static LowAmmoCueResult Evaluate(int roundsRemainingAfterShot, int magCapacity)
        {
            if (magCapacity < 4 || roundsRemainingAfterShot < 0 || roundsRemainingAfterShot > 3)
                return default;

            switch (roundsRemainingAfterShot)
            {
                case 3: return new LowAmmoCueResult(true, 1.00f, 0.45f);
                case 2: return new LowAmmoCueResult(true, 1.12f, 0.65f);
                case 1: return new LowAmmoCueResult(true, 1.26f, 0.85f);
                case 0: return new LowAmmoCueResult(true, 1.38f, 1.00f);
                default: return default;
            }
        }
    }
}
