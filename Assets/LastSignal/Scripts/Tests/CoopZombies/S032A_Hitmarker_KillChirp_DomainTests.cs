using System;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032A_Hitmarker_KillChirp_DomainTests
    {
        private CombatFeedbackAudioDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new CombatFeedbackAudioDomain();
        }

        [Test]
        public void HeadshotKill_DispatchesDualLayerCrackAndChirpWithDucking()
        {
            HitAudioDispatchPlan plan = _domain.EvaluateHit(
                simTime: 10.0f,
                isHeadshot: true,
                isArmor: false,
                isKill: true,
                deterministicSeed: 42u);

            Assert.That(plan.PrimaryLayer, Is.EqualTo(HitConfirmLayer.HeadshotCrack));
            Assert.That(plan.SecondaryLayer, Is.EqualTo(HitConfirmLayer.KillChirpHeadshot));
            Assert.That(plan.AccentLayer, Is.EqualTo(HitConfirmLayer.None));
            Assert.That(plan.DuckWeaponsDb, Is.EqualTo(AudioBusPriorityConfig.KillDuckWeaponsDb).Within(0.0001f));
            Assert.That(plan.DuckAmbienceDb, Is.EqualTo(AudioBusPriorityConfig.KillDuckAmbienceDb).Within(0.0001f));
            Assert.That(plan.DuckHoldSeconds, Is.EqualTo(AudioBusPriorityConfig.KillDuckHoldSeconds).Within(0.0001f));
        }

        [Test]
        public void ShotgunPelletBurst_CoalescesNonKillTicksWithin32ms()
        {
            HitAudioDispatchPlan first = _domain.EvaluateHit(1.000f, false, false, false, 1u);
            HitAudioDispatchPlan second = _domain.EvaluateHit(1.010f, false, false, false, 2u);
            HitAudioDispatchPlan third = _domain.EvaluateHit(1.033f, false, false, false, 3u);

            Assert.That(first.PrimaryLayer, Is.EqualTo(HitConfirmLayer.BodyTick));
            Assert.That(second.PrimaryLayer, Is.EqualTo(HitConfirmLayer.None));
            Assert.That(second.HasAnyAudio, Is.False);
            Assert.That(third.PrimaryLayer, Is.EqualTo(HitConfirmLayer.BodyTick));
        }

        [Test]
        public void KillShot_NeverSwallowedByNonKillThrottle()
        {
            _domain.EvaluateHit(1.000f, false, false, false, 1u);
            HitAudioDispatchPlan lethal = _domain.EvaluateHit(1.005f, false, false, true, 2u);

            Assert.That(lethal.PrimaryLayer, Is.EqualTo(HitConfirmLayer.BodyTick));
            Assert.That(lethal.SecondaryLayer, Is.EqualTo(HitConfirmLayer.KillChirpStandard));
            Assert.That(lethal.DuckWeaponsDb, Is.LessThan(0f));
        }

        [Test]
        public void RapidHits_EscalatePitchAndClampAtMaxBonus()
        {
            float firstPitch = _domain.EvaluateHit(1.00f, false, false, false, 7u).PrimaryPitch;
            float laterPitch = firstPitch;
            for (int i = 1; i <= 12; i++)
            {
                laterPitch = _domain.EvaluateHit(1.00f + i * 0.08f, false, false, false, 7u).PrimaryPitch;
            }

            Assert.That(laterPitch, Is.GreaterThan(firstPitch));
            Assert.That(
                laterPitch - firstPitch,
                Is.LessThanOrEqualTo(CombatFeedbackAudioDomain.MaxStreakPitchBonus + 0.065f));
            Assert.That(_domain.RapidHitCount, Is.EqualTo(12));
        }

        [Test]
        public void MultiKillWindow_TriggersAccentAndEscalatesPitchUpToFiveKills_AndCoalescesGrenadeBurst()
        {
            HitAudioDispatchPlan kill1 = _domain.EvaluateHit(2.00f, false, false, true, 10u);
            HitAudioDispatchPlan kill2 = _domain.EvaluateHit(2.25f, false, false, true, 11u);
            HitAudioDispatchPlan kill5 = default;
            for (int k = 3; k <= 6; k++)
            {
                kill5 = _domain.EvaluateHit(2.25f + (k - 2) * 0.10f, false, false, true, (uint)(10 + k));
            }

            Assert.That(kill1.AccentLayer, Is.EqualTo(HitConfirmLayer.None));
            Assert.That(kill2.AccentLayer, Is.EqualTo(HitConfirmLayer.MultiKillAccent));
            Assert.That(kill2.AccentPitch, Is.EqualTo(1.04f).Within(0.0001f));
            Assert.That(kill5.AccentPitch, Is.EqualTo(1.16f).Within(0.0001f));

            // Simultaneous grenade burst inside KillChirpMinIntervalSeconds (55 ms) must not stack KillChirp
            _domain.Reset();
            HitAudioDispatchPlan grenadeKill1 = _domain.EvaluateHit(5.000f, false, false, true, 1u);
            HitAudioDispatchPlan grenadeKill2 = _domain.EvaluateHit(5.002f, false, false, true, 2u);
            HitAudioDispatchPlan grenadeKill3 = _domain.EvaluateHit(5.004f, false, false, true, 3u);

            Assert.That(grenadeKill1.SecondaryLayer, Is.EqualTo(HitConfirmLayer.KillChirpStandard));
            Assert.That(grenadeKill2.SecondaryLayer, Is.EqualTo(HitConfirmLayer.None));
            Assert.That(grenadeKill2.AccentLayer, Is.EqualTo(HitConfirmLayer.MultiKillAccent));
            Assert.That(grenadeKill3.HasAnyAudio, Is.False);
        }

        [Test]
        public void DeterministicSeed_RepeatableWithinJitterBounds_AndZeroGcAlloc()
        {
            float j1 = CombatFeedbackAudioDomain.ComputeDeterministicJitter(12345u);
            float j2 = CombatFeedbackAudioDomain.ComputeDeterministicJitter(12345u);
            Assert.That(j1, Is.EqualTo(j2));
            Assert.That(j1, Is.InRange(-CombatFeedbackAudioDomain.PitchJitterRange, CombatFeedbackAudioDomain.PitchJitterRange));

            MeasureEvaluateHitAllocatedBytes(_domain, 64);
            _domain.Reset();

            long allocatedBytes = MeasureEvaluateHitAllocatedBytes(_domain, 600);
            Assert.That(allocatedBytes, Is.EqualTo(0L), $"Expected 0 allocated bytes, got {allocatedBytes}.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureEvaluateHitAllocatedBytes(CombatFeedbackAudioDomain domain, int iterations)
        {
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            RunEvaluateHitHotLoop(domain, iterations);
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            return afterBytes - beforeBytes;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunEvaluateHitHotLoop(CombatFeedbackAudioDomain domain, int iterations)
        {
            for (int i = 0; i < iterations; i++)
            {
                float simTime = 20.0f + (i / 2) * 0.05f + (i % 2) * 0.005f;
                domain.EvaluateHit(
                    simTime,
                    isHeadshot: (i % 3) == 0,
                    isArmor: (i % 5) == 0,
                    isKill: (i % 4) == 0,
                    deterministicSeed: (uint)i);
            }
        }

        [Test]
        public void AudioBusPriorityConfig_KillDuckConstants_AndReservedVoiceSlots_MatchS032ASpec()
        {
            Assert.That(AudioBusPriorityConfig.KillDuckWeaponsDb, Is.EqualTo(-3.5f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.KillDuckAmbienceDb, Is.EqualTo(-7.0f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.KillDuckHoldSeconds, Is.EqualTo(0.075f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.KillDuckAttackSeconds, Is.EqualTo(0.010f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.KillDuckReleaseSeconds, Is.EqualTo(0.140f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.CombatFeedbackDedicatedVoiceCount, Is.EqualTo(4));
            Assert.That(AudioBusPriorityConfig.CombatFeedbackDedicatedUnityPriority, Is.EqualTo(16));

            var allocator = new PriorityVoiceBusAllocator();
            Assert.That(allocator.Capacity, Is.EqualTo(68));

            for (int i = 0; i < 6; i++)
            {
                bool ok = allocator.TryAcquireReservedVoice(
                    AudioPriorityTier.CombatFeedback,
                    firstReservedSlot: 24,
                    reservedCount: 4,
                    cueKey: "CombatTest",
                    nowSeconds: i * 0.01f,
                    durationSeconds: 0.25f,
                    out int slot,
                    out bool stole);

                Assert.That(ok, Is.True);
                Assert.That(slot, Is.InRange(24, 27));
                Assert.That(stole, Is.EqualTo(i >= 4));
            }
        }

        [Test]
        public void Reset_ClearsStreakAndMultiKillState()
        {
            _domain.EvaluateHit(1.0f, false, false, true, 1u);
            _domain.EvaluateHit(1.2f, false, false, true, 2u);
            Assert.That(_domain.MultiKillCount, Is.EqualTo(2));
            Assert.That(_domain.RapidHitCount, Is.EqualTo(1));

            _domain.Reset();
            Assert.That(_domain.MultiKillCount, Is.EqualTo(0));
            Assert.That(_domain.RapidHitCount, Is.EqualTo(0));

            HitAudioDispatchPlan postResetKill = _domain.EvaluateHit(1.3f, false, false, true, 3u);
            Assert.That(postResetKill.AccentLayer, Is.EqualTo(HitConfirmLayer.None));
            Assert.That(postResetKill.MultiKillCount, Is.EqualTo(1));
        }
    }
}
