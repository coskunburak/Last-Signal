using System;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034C_Kinetic_Callout_DomainTests
    {
        private KineticCalloutDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new KineticCalloutDomain();
        }

        [Test]
        public void HigherPriorityCallout_PreemptsLowerPriorityImmediately()
        {
            var streak = new CalloutRequest(
                CalloutPriority.KillStreak,
                KineticTextStyle.PunchPop,
                KineticCalloutTemplateId.KillStreakTriple,
                numericArg: 3,
                holdSeconds: 1.2f);
            var exfil = new CalloutRequest(
                CalloutPriority.ExfilCritical,
                KineticTextStyle.ImpactShake,
                KineticCalloutTemplateId.ExfilSiegeActive,
                holdSeconds: 2.4f);

            _domain.Enqueue(in streak);
            _domain.Step(0.016f, out _);
            Assert.That(_domain.HasActive, Is.True);
            Assert.That(_domain.Active.Priority, Is.EqualTo(CalloutPriority.KillStreak));

            _domain.Enqueue(in exfil);
            Assert.That(_domain.Active.Priority, Is.EqualTo(CalloutPriority.ExfilCritical),
                "Critical Exfil alert must immediately preempt a KillStreak banner.");
            Assert.That(_domain.QueuedCount, Is.EqualTo(0),
                "Transient KillStreak must not be re-queued after preemption.");
        }

        [Test]
        public void HigherPriorityPreemption_RequeuesNonTransientCallout()
        {
            var powerUp = new CalloutRequest(
                CalloutPriority.PowerUp,
                KineticTextStyle.PunchPop,
                KineticCalloutTemplateId.PowerUpMaxAmmo,
                holdSeconds: 1.6f);
            var wave = new CalloutRequest(
                CalloutPriority.WaveTransition,
                KineticTextStyle.SignalWave,
                KineticCalloutTemplateId.Wave,
                numericArg: 5,
                holdSeconds: 2.0f);

            _domain.Enqueue(in powerUp);
            Assert.That(_domain.Active.TemplateId, Is.EqualTo(KineticCalloutTemplateId.PowerUpMaxAmmo));

            _domain.Enqueue(in wave);
            Assert.That(_domain.Active.Priority, Is.EqualTo(CalloutPriority.WaveTransition));
            Assert.That(_domain.QueuedCount, Is.EqualTo(1));
            Assert.That(_domain.GetQueuedAt(0).TemplateId, Is.EqualTo(KineticCalloutTemplateId.PowerUpMaxAmmo));

            bool popped = _domain.Step(2.05f, out CalloutRequest newlyActivated);
            Assert.That(popped, Is.True);
            Assert.That(newlyActivated.TemplateId, Is.EqualTo(KineticCalloutTemplateId.PowerUpMaxAmmo));
            Assert.That(_domain.Active.TemplateId, Is.EqualTo(KineticCalloutTemplateId.PowerUpMaxAmmo));
        }

        [Test]
        public void EqualPriorityCallouts_DequeueInStrictFifoOrder()
        {
            var first = new CalloutRequest(CalloutPriority.RelayQuest, KineticTextStyle.RadioTypewriter, KineticCalloutTemplateId.RelayNodeOnline, 1, 1.0f);
            var second = new CalloutRequest(CalloutPriority.RelayQuest, KineticTextStyle.RadioTypewriter, KineticCalloutTemplateId.RelayNodeOnline, 2, 1.0f);
            var third = new CalloutRequest(CalloutPriority.RelayQuest, KineticTextStyle.RadioTypewriter, KineticCalloutTemplateId.RelayNodeOnline, 3, 1.0f);

            _domain.Enqueue(in first);
            _domain.Enqueue(in second);
            _domain.Enqueue(in third);

            Assert.That(_domain.Active.NumericArg, Is.EqualTo(1));
            Assert.That(_domain.QueuedCount, Is.EqualTo(2));

            Assert.That(_domain.Step(1.05f, out CalloutRequest act2), Is.True);
            Assert.That(act2.NumericArg, Is.EqualTo(2));

            Assert.That(_domain.Step(1.05f, out CalloutRequest act3), Is.True);
            Assert.That(act3.NumericArg, Is.EqualTo(3));

            Assert.That(_domain.Step(1.05f, out _), Is.False);
            Assert.That(_domain.HasActive, Is.False);
        }

        [Test]
        public void QueueOverflow_DropsLowestPriorityAndNeverDropsExfil()
        {
            _domain.Enqueue(new CalloutRequest(CalloutPriority.ExfilCritical, KineticTextStyle.ImpactShake, KineticCalloutTemplateId.ExfilSiegeActive, 0, 2.0f));
            _domain.Enqueue(new CalloutRequest(CalloutPriority.PowerUp, KineticTextStyle.PunchPop, KineticCalloutTemplateId.PowerUpMaxAmmo, 0, 1.0f));
            _domain.Enqueue(new CalloutRequest(CalloutPriority.PowerUp, KineticTextStyle.PunchPop, KineticCalloutTemplateId.PowerUpCarpenter, 0, 1.0f));
            _domain.Enqueue(new CalloutRequest(CalloutPriority.RelayQuest, KineticTextStyle.RadioTypewriter, KineticCalloutTemplateId.RelayNodeOnline, 1, 1.0f));
            _domain.Enqueue(new CalloutRequest(CalloutPriority.KillStreak, KineticTextStyle.PunchPop, KineticCalloutTemplateId.KillStreakDouble, 2, 1.0f));

            Assert.That(_domain.QueuedCount, Is.EqualTo(KineticCalloutDomain.QueueCapacity));

            var wave = new CalloutRequest(CalloutPriority.WaveTransition, KineticTextStyle.SignalWave, KineticCalloutTemplateId.Wave, 15, 2.0f);
            bool acceptedWave = _domain.Enqueue(in wave);
            Assert.That(acceptedWave, Is.True);
            Assert.That(_domain.QueuedCount, Is.EqualTo(KineticCalloutDomain.QueueCapacity));
            Assert.That(_domain.GetQueuedAt(0).Priority, Is.EqualTo(CalloutPriority.WaveTransition));

            bool containsKillStreak = false;
            for (int i = 0; i < _domain.QueuedCount; i++)
            {
                if (_domain.GetQueuedAt(i).Priority == CalloutPriority.KillStreak)
                    containsKillStreak = true;
            }
            Assert.That(containsKillStreak, Is.False, "Lowest-priority KillStreak should be evicted on overflow.");

            var lowRelay = new CalloutRequest(CalloutPriority.PowerUp, KineticTextStyle.PunchPop, KineticCalloutTemplateId.PowerUpPowerSurge, 0, 1.0f);
            bool acceptedEqualOrLower = _domain.Enqueue(in lowRelay);
            Assert.That(acceptedEqualOrLower, Is.False, "Queue full with >= PowerUp priority should reject another PowerUp.");

            var secondExfil = new CalloutRequest(CalloutPriority.ExfilCritical, KineticTextStyle.ImpactShake, KineticCalloutTemplateId.ExfilExtractNow, 0, 2.0f);
            Assert.That(_domain.Enqueue(in secondExfil), Is.True, "Critical Exfil must evict a lower-priority queued item and never be dropped.");
        }

        [Test]
        public void RapidKillStreakSpam_CoalescesInQueueToHighestStreakTier()
        {
            _domain.Enqueue(new CalloutRequest(CalloutPriority.WaveTransition, KineticTextStyle.SignalWave, KineticCalloutTemplateId.Wave, 3, 2.0f));

            _domain.Enqueue(new CalloutRequest(CalloutPriority.KillStreak, KineticTextStyle.PunchPop, KineticCalloutTemplateId.KillStreakDouble, 2, 1.2f));
            _domain.Enqueue(new CalloutRequest(CalloutPriority.KillStreak, KineticTextStyle.PunchPop, KineticCalloutTemplateId.KillStreakTriple, 3, 1.2f));
            _domain.Enqueue(new CalloutRequest(CalloutPriority.KillStreak, KineticTextStyle.ImpactShake, KineticCalloutTemplateId.KillStreakOverkill, 5, 1.2f));

            Assert.That(_domain.QueuedCount, Is.EqualTo(1));
            Assert.That(_domain.GetQueuedAt(0).TemplateId, Is.EqualTo(KineticCalloutTemplateId.KillStreakOverkill));
            Assert.That(_domain.GetQueuedAt(0).NumericArg, Is.EqualTo(5));
        }

        [Test]
        public void Step_SanitizesNonFiniteAndNegativeDeltaTime()
        {
            _domain.Enqueue(new CalloutRequest(CalloutPriority.PowerUp, KineticTextStyle.PunchPop, KineticCalloutTemplateId.PowerUpMaxAmmo, 0, 1.0f));
            float before = _domain.ActiveRemainingSeconds;

            _domain.Step(float.NaN, out _);
            _domain.Step(float.PositiveInfinity, out _);
            _domain.Step(-0.5f, out _);

            Assert.That(_domain.HasActive, Is.True);
            Assert.That(_domain.ActiveRemainingSeconds, Is.EqualTo(before).Within(0.0001f));
        }

        [Test]
        public void Clear_ResetsActiveAndQueueState()
        {
            _domain.Enqueue(new CalloutRequest(CalloutPriority.WaveTransition, KineticTextStyle.SignalWave, KineticCalloutTemplateId.Wave, 1, 2.0f));
            _domain.Enqueue(new CalloutRequest(CalloutPriority.PowerUp, KineticTextStyle.PunchPop, KineticCalloutTemplateId.PowerUpMaxAmmo, 0, 1.6f));
            Assert.That(_domain.HasActive, Is.True);
            Assert.That(_domain.QueuedCount, Is.EqualTo(1));

            _domain.Clear();

            Assert.That(_domain.HasActive, Is.False);
            Assert.That(_domain.QueuedCount, Is.EqualTo(0));
            Assert.That(_domain.ActiveRemainingSeconds, Is.EqualTo(0f));
        }

        [Test]
        public void TemplateHelpers_CoverAllPowerUpsAndKillStreaks()
        {
            Assert.That(KineticCalloutTemplateId.GetPowerUpTemplateId(PowerUpType.MaxAmmo), Is.EqualTo(KineticCalloutTemplateId.PowerUpMaxAmmo));
            Assert.That(KineticCalloutTemplateId.GetPowerUpTemplateId(PowerUpType.InstaDismember), Is.EqualTo(KineticCalloutTemplateId.PowerUpInstaDismember));
            Assert.That(KineticCalloutTemplateId.GetPowerUpTemplateId(PowerUpType.DoubleSignal), Is.EqualTo(KineticCalloutTemplateId.PowerUpDoubleSignal));
            Assert.That(KineticCalloutTemplateId.GetPowerUpTemplateId(PowerUpType.PowerSurge), Is.EqualTo(KineticCalloutTemplateId.PowerUpPowerSurge));
            Assert.That(KineticCalloutTemplateId.GetPowerUpTemplateId(PowerUpType.Carpenter), Is.EqualTo(KineticCalloutTemplateId.PowerUpCarpenter));

            Assert.That(KineticCalloutTemplateId.GetPowerUpStyle(PowerUpType.InstaDismember), Is.EqualTo(KineticTextStyle.ImpactShake));
            Assert.That(KineticCalloutTemplateId.GetPowerUpStyle(PowerUpType.DoubleSignal), Is.EqualTo(KineticTextStyle.SignalWave));
            Assert.That(KineticCalloutTemplateId.GetPowerUpStyle(PowerUpType.MaxAmmo), Is.EqualTo(KineticTextStyle.PunchPop));

            Assert.That(KineticCalloutTemplateId.GetKillStreakTemplateId(2), Is.EqualTo(KineticCalloutTemplateId.KillStreakDouble));
            Assert.That(KineticCalloutTemplateId.GetKillStreakTemplateId(3), Is.EqualTo(KineticCalloutTemplateId.KillStreakTriple));
            Assert.That(KineticCalloutTemplateId.GetKillStreakTemplateId(5), Is.EqualTo(KineticCalloutTemplateId.KillStreakOverkill));
        }

        [Test]
        public void SteadyStateOperations_AllocateZeroBytes()
        {
            MeasureSteadyStateAllocatedBytes(_domain, 8);
            _domain.Clear();

            long allocated = MeasureSteadyStateAllocatedBytes(_domain, 100);
            Assert.That(allocated, Is.EqualTo(0L));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureSteadyStateAllocatedBytes(KineticCalloutDomain domain, int iterations)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            RunSteadyStateLoop(domain, iterations);
            long after = GC.GetAllocatedBytesForCurrentThread();
            return after - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunSteadyStateLoop(KineticCalloutDomain domain, int iterations)
        {
            var reqWave = new CalloutRequest(CalloutPriority.WaveTransition, KineticTextStyle.SignalWave, KineticCalloutTemplateId.Wave, 10, 0.5f);
            var reqPower = new CalloutRequest(CalloutPriority.PowerUp, KineticTextStyle.PunchPop, KineticCalloutTemplateId.PowerUpMaxAmmo, 0, 0.5f);
            var reqStreak = new CalloutRequest(CalloutPriority.KillStreak, KineticTextStyle.PunchPop, KineticCalloutTemplateId.KillStreakDouble, 2, 0.5f);

            for (int i = 0; i < iterations; i++)
            {
                domain.Enqueue(in reqStreak);
                domain.Enqueue(in reqPower);
                domain.Enqueue(in reqWave);
                domain.Step(0.6f, out _);
                domain.Step(0.6f, out _);
                domain.Step(0.6f, out _);
                domain.Clear();
            }
        }
    }
}
