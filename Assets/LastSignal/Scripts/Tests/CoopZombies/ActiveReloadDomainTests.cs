using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class ActiveReloadDomainTests
    {
        [Test]
        public void TryActiveReloadInput_Before025SecDebounce_ReturnsIgnoredDebounceWithoutConsumingAttempt()
        {
            ActiveReloadConfig cfg = ActiveReloadConfig.Default;
            var state = new ActiveReloadState();
            state.BeginReload(2.0f);

            state.Step(0.05f);
            state.Step(0.05f); // t = 0.10s < 0.25s

            ActiveReloadOutcome early = state.TryActiveReloadInput(in cfg);
            Assert.That(early, Is.EqualTo(ActiveReloadOutcome.IgnoredDebounce));
            Assert.That(state.AttemptConsumed, Is.False);
            Assert.That(state.IsFumblePaused, Is.False);
        }

        [Test]
        public void TryActiveReloadInput_InsideSweetSpot_ReturnsPerfect_Advances30Pct_AndLocksSingleAttempt()
        {
            ActiveReloadConfig cfg = ActiveReloadConfig.Default;
            var state = new ActiveReloadState();
            state.BeginReload(2.0f, initialNormalizedProgress: 0.70f); // t = 1.40s, p = 0.70 in [0.62..0.78]

            ActiveReloadOutcome result = state.TryActiveReloadInput(in cfg);
            Assert.That(result, Is.EqualTo(ActiveReloadOutcome.Perfect));
            Assert.That(state.AttemptConsumed, Is.True);
            Assert.That(state.NormalizedProgress, Is.EqualTo(1.0f).Within(0.001f));
            Assert.That(state.FumblePenaltyRemainingSec, Is.EqualTo(0f));

            ActiveReloadOutcome secondPress = state.TryActiveReloadInput(in cfg);
            Assert.That(secondPress, Is.EqualTo(ActiveReloadOutcome.IgnoredAlreadyAttempted));
        }

        [Test]
        public void TryActiveReloadInput_OutsideSweetSpotAfterDebounce_ReturnsFumble_Pauses035Sec_AndResumes()
        {
            ActiveReloadConfig cfg = ActiveReloadConfig.Default;
            var state = new ActiveReloadState();
            state.BeginReload(2.0f, initialNormalizedProgress: 0.40f); // t = 0.80s (>= 0.25s), p = 0.40 < 0.62

            ActiveReloadOutcome fumble = state.TryActiveReloadInput(in cfg);
            Assert.That(fumble, Is.EqualTo(ActiveReloadOutcome.Fumble));
            Assert.That(state.AttemptConsumed, Is.True);
            Assert.That(state.FumblePenaltyRemainingSec, Is.EqualTo(0.35f).Within(0.001f));
            Assert.That(state.IsFumblePaused, Is.True);

            float elapsedBeforePause = state.ElapsedSec;
            // Step 7 * 0.05s = 0.35s -> reload progress stays frozen during jam
            for (int i = 0; i < 7; i++)
            {
                bool done = state.Step(0.05f);
                Assert.That(done, Is.False);
                Assert.That(state.ElapsedSec, Is.EqualTo(elapsedBeforePause).Within(0.001f));
            }

            Assert.That(state.IsFumblePaused, Is.False);

            // Second attempt blocked even after jam clears
            Assert.That(state.TryActiveReloadInput(in cfg), Is.EqualTo(ActiveReloadOutcome.IgnoredAlreadyAttempted));

            // Subsequent step advances elapsed cleanly
            state.Step(0.05f);
            Assert.That(state.ElapsedSec, Is.GreaterThan(elapsedBeforePause));
        }

        [Test]
        public void StepAndReset_HandleInvalidDtSpikesAndClearCleanly()
        {
            var state = new ActiveReloadState();
            state.BeginReload(1.0f);

            state.Step(float.NaN);
            state.Step(-0.5f);
            Assert.That(state.ElapsedSec, Is.EqualTo(0f));

            // dt = 1.0s must clamp to 0.05s
            state.Step(1.0f);
            Assert.That(state.ElapsedSec, Is.EqualTo(0.05f).Within(0.001f));

            state.Reset();
            Assert.That(state.IsReloadActive, Is.False);
            Assert.That(state.AttemptConsumed, Is.False);
            Assert.That(state.ElapsedSec, Is.EqualTo(0f));
            Assert.That(state.FumblePenaltyRemainingSec, Is.EqualTo(0f));
        }

        [Test]
        public void LowAmmoCueCalculator_PlaysStrictlyForLast3RoundsWithAscendingPitch()
        {
            Assert.That(LowAmmoCueCalculator.Evaluate(4, 15).ShouldPlay, Is.False);
            Assert.That(LowAmmoCueCalculator.Evaluate(2, 2).ShouldPlay, Is.False,
                "Magazines with capacity < 4 must not trigger Last-3-Rounds cue.");

            LowAmmoCueResult r3 = LowAmmoCueCalculator.Evaluate(3, 15);
            LowAmmoCueResult r2 = LowAmmoCueCalculator.Evaluate(2, 15);
            LowAmmoCueResult r1 = LowAmmoCueCalculator.Evaluate(1, 15);
            LowAmmoCueResult r0 = LowAmmoCueCalculator.Evaluate(0, 15);

            Assert.That(r3.ShouldPlay && r2.ShouldPlay && r1.ShouldPlay && r0.ShouldPlay, Is.True);
            Assert.That(r3.PitchMultiplier, Is.EqualTo(1.00f).Within(0.001f));
            Assert.That(r2.PitchMultiplier, Is.EqualTo(1.12f).Within(0.001f));
            Assert.That(r1.PitchMultiplier, Is.EqualTo(1.26f).Within(0.001f));
            Assert.That(r0.PitchMultiplier, Is.EqualTo(1.38f).Within(0.001f));
            Assert.That(r0.PitchMultiplier, Is.GreaterThan(r1.PitchMultiplier));
            Assert.That(r1.PitchMultiplier, Is.GreaterThan(r2.PitchMultiplier));
            Assert.That(r2.PitchMultiplier, Is.GreaterThan(r3.PitchMultiplier));
        }
    }
}
