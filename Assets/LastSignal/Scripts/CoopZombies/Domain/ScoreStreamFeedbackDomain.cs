using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Semantic SP event classification driving floating score fountain styling and scale pops.
    /// </summary>
    public enum ScoreEventKind : byte
    {
        BulletHit = 0,
        BodyKill = 1,
        HeadshotKill = 2,
        MeleeKill = 3,
        ObjectiveBonus = 4,
        Spend = 5
    }

    /// <summary>
    /// Deterministic rolling SP counter interpolator + register-tick audio throttle.
    /// Converges smoothly within &lt;= 0.35s and emits ticks only on upward SP increments.
    /// Pure C# — zero engine dependencies.
    /// </summary>
    public sealed class ScoreStreamFeedbackDomain
    {
        public const float MinTickAudioIntervalSeconds = 0.055f;
        public const float CatchupRatePerSecond = 20.0f;
        public const float MinCatchupFloorPerSecond = 120.0f;
        public const float StreakResetWindowSeconds = 0.35f;

        private float _displayedFloat;
        private float _lastTickSoundTime = -10f;
        private float _lastEarnTime = -10f;

        public int AuthoritativeSp { get; private set; }
        public int DisplayedSp { get; private set; }
        public int RapidEarnStreakCount { get; private set; }

        public void SyncImmediate(int sp)
        {
            AuthoritativeSp = sp;
            DisplayedSp = sp;
            _displayedFloat = sp;
            RapidEarnStreakCount = 0;
            _lastTickSoundTime = -10f;
            _lastEarnTime = -10f;
        }

        public void SetAuthoritativeSp(int newSp)
        {
            if (newSp < AuthoritativeSp)
                RapidEarnStreakCount = 0;
            AuthoritativeSp = newSp;
        }

        /// <summary>
        /// Advances rolling display counter; returns true on frames where a subtle SP tick sound should play.
        /// </summary>
        public bool Step(float dt, float simTime)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return false;

            float safeSimTime = (float.IsNaN(simTime) || float.IsInfinity(simTime)) ? 0f : simTime;

            if (DisplayedSp == AuthoritativeSp)
                return false;

            float diff = AuthoritativeSp - _displayedFloat;
            float absDiff = Math.Abs(diff);
            if (absDiff < 1.5f)
            {
                _displayedFloat = AuthoritativeSp;
            }
            else
            {
                float expStep = diff * (1f - (float)Math.Exp(-CatchupRatePerSecond * dt));
                float floorStep = Math.Sign(diff) * MinCatchupFloorPerSecond * dt;
                float chosenStep = Math.Abs(expStep) >= Math.Abs(floorStep) ? expStep : floorStep;
                if (Math.Abs(chosenStep) >= absDiff)
                    _displayedFloat = AuthoritativeSp;
                else
                    _displayedFloat += chosenStep;
            }

            int prevDisplayed = DisplayedSp;
            int nextInt = (int)Math.Round(_displayedFloat);
            DisplayedSp = nextInt;

            if (nextInt > prevDisplayed)
            {
                if ((safeSimTime - _lastEarnTime) <= StreakResetWindowSeconds)
                {
                    if (RapidEarnStreakCount < 16)
                        RapidEarnStreakCount++;
                }
                else
                {
                    RapidEarnStreakCount = 1;
                }
                _lastEarnTime = safeSimTime;

                if ((safeSimTime - _lastTickSoundTime) >= MinTickAudioIntervalSeconds)
                {
                    _lastTickSoundTime = safeSimTime;
                    return true;
                }
            }

            return false;
        }
    }
}
