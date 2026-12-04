using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class S011_ProductionAudio_and_Priority_Voice_Bus_VerificationTests
    {
        [Test]
        public void AudioBusPriorityConfig_DefaultV4_HasExactFiveTierBudgetsAndTotal68Voices()
        {
            AudioBusPriorityConfig config = AudioBusPriorityConfig.CreateDefaultV4();

            Assert.That(config.TotalVoices, Is.EqualTo(68));
            Assert.That(AudioBusPriorityConfig.DefaultPitchVariation, Is.EqualTo(0.04f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.ThreatMinDistanceMeters, Is.EqualTo(2.0f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.ThreatMaxDistanceMeters, Is.EqualTo(35.0f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.DuckHoldSeconds, Is.EqualTo(0.90f).Within(0.0001f));

            AudioBusTierSpec t1 = config.GetSpec(AudioPriorityTier.ThreatCritical);
            Assert.That(t1.BusName, Is.EqualTo("BUS_THREAT_CRITICAL"));
            Assert.That(t1.MaxVoices, Is.EqualTo(12));
            Assert.That(t1.UnityPriority, Is.EqualTo(0));
            Assert.That(t1.CanBeStolenByLowerTier, Is.False);
            Assert.That(t1.DuckAmbienceDb, Is.EqualTo(-6.0f).Within(0.0001f));
            Assert.That(t1.DuckWeaponsDb, Is.EqualTo(-2.0f).Within(0.0001f));
            Assert.That(config.GetTierOffset(AudioPriorityTier.ThreatCritical), Is.EqualTo(0));

            AudioBusTierSpec t2 = config.GetSpec(AudioPriorityTier.CombatFeedback);
            Assert.That(t2.BusName, Is.EqualTo("BUS_COMBAT_FEEDBACK"));
            Assert.That(t2.MaxVoices, Is.EqualTo(16));
            Assert.That(t2.UnityPriority, Is.EqualTo(32));
            Assert.That(t2.CanBeStolenByLowerTier, Is.False);
            Assert.That(t2.DuckAmbienceDb, Is.EqualTo(-2.0f).Within(0.0001f));
            Assert.That(t2.DuckWeaponsDb, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(config.GetTierOffset(AudioPriorityTier.CombatFeedback), Is.EqualTo(12));

            AudioBusTierSpec t3 = config.GetSpec(AudioPriorityTier.WeaponsPlayer);
            Assert.That(t3.BusName, Is.EqualTo("BUS_WEAPONS_PLAYER"));
            Assert.That(t3.MaxVoices, Is.EqualTo(20));
            Assert.That(t3.UnityPriority, Is.EqualTo(96));
            Assert.That(t3.CanBeStolenByLowerTier, Is.False);
            Assert.That(config.GetTierOffset(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(28));

            AudioBusTierSpec t4 = config.GetSpec(AudioPriorityTier.StationsVo);
            Assert.That(t4.BusName, Is.EqualTo("BUS_STATIONS_VO"));
            Assert.That(t4.MaxVoices, Is.EqualTo(8));
            Assert.That(t4.UnityPriority, Is.EqualTo(128));
            Assert.That(t4.CanBeStolenByLowerTier, Is.True);
            Assert.That(config.GetTierOffset(AudioPriorityTier.StationsVo), Is.EqualTo(48));

            AudioBusTierSpec t5 = config.GetSpec(AudioPriorityTier.AmbienceFoley);
            Assert.That(t5.BusName, Is.EqualTo("BUS_AMBIENCE_FOLEY"));
            Assert.That(t5.MaxVoices, Is.EqualTo(12));
            Assert.That(t5.UnityPriority, Is.EqualTo(192));
            Assert.That(t5.CanBeStolenByLowerTier, Is.True);
            Assert.That(config.GetTierOffset(AudioPriorityTier.AmbienceFoley), Is.EqualTo(56));
        }

        [Test]
        public void AudioBusPriorityConfig_DbToLinearAndPitchFactor_AreDeterministicAndClamped()
        {
            Assert.That(AudioBusPriorityConfig.DbToLinearGain(0f), Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(AudioBusPriorityConfig.DbToLinearGain(-6f), Is.EqualTo(0.501187f).Within(0.001f));
            Assert.That(AudioBusPriorityConfig.DbToLinearGain(-2f), Is.EqualTo(0.794328f).Within(0.001f));
            Assert.That(AudioBusPriorityConfig.DbToLinearGain(-80f), Is.EqualTo(0f).Within(0.0001f));

            Assert.That(AudioBusPriorityConfig.ComputePitchFactor(123u, 0f), Is.EqualTo(1f));
            float minSeen = 2f;
            float maxSeen = 0f;
            for (uint seed = 1; seed <= 200; seed++)
            {
                float p1 = AudioBusPriorityConfig.ComputePitchFactor(seed, 0.04f);
                float p2 = AudioBusPriorityConfig.ComputePitchFactor(seed, 0.04f);
                Assert.That(p1, Is.EqualTo(p2));
                Assert.That(p1, Is.InRange(0.96f, 1.04f));
                if (p1 < minSeen) minSeen = p1;
                if (p1 > maxSeen) maxSeen = p1;
            }
            Assert.That(maxSeen - minSeen, Is.GreaterThan(0.04f));
        }

        [Test]
        public void PriorityVoiceBusAllocator_IsolatesPartitions_AndNeverAllowsLowerTierToStealThreatCritical()
        {
            var allocator = new PriorityVoiceBusAllocator();
            Assert.That(allocator.Capacity, Is.EqualTo(68));

            // Fill all 12 ThreatCritical slots [0..11]
            for (int i = 0; i < 12; i++)
            {
                bool ok = allocator.TryAcquireVoice(
                    AudioPriorityTier.ThreatCritical,
                    "threat_cue_" + i,
                    nowSeconds: i * 0.01f,
                    durationSeconds: 5.0f,
                    out int slot,
                    out bool stole);
                Assert.That(ok, Is.True);
                Assert.That(stole, Is.False);
                Assert.That(slot, Is.InRange(0, 11));
                Assert.That(allocator.GetSlotTier(slot), Is.EqualTo(AudioPriorityTier.ThreatCritical));
            }

            // Flood AmbienceFoley (60 cues) and WeaponsPlayer (40 cues)
            for (int i = 0; i < 60; i++)
            {
                Assert.That(
                    allocator.TryAcquireVoice(AudioPriorityTier.AmbienceFoley, "amb_cue", nowSeconds: 1f + i * 0.01f, durationSeconds: 5f, out int slot, out _),
                    Is.True);
                Assert.That(slot, Is.InRange(56, 67));
            }

            for (int i = 0; i < 40; i++)
            {
                Assert.That(
                    allocator.TryAcquireVoice(AudioPriorityTier.WeaponsPlayer, "wpn_cue", nowSeconds: 2f + i * 0.01f, durationSeconds: 5f, out int slot, out _),
                    Is.True);
                Assert.That(slot, Is.InRange(28, 47));
            }

            // All 12 ThreatCritical slots remain untouched and un-dropped
            Assert.That(allocator.GetActiveCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(12));
            Assert.That(allocator.GetDroppedCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(0));
            for (int i = 0; i < 12; i++)
            {
                Assert.That(allocator.IsSlotActive(i), Is.True);
                Assert.That(allocator.GetSlotCueKey(i), Is.EqualTo("threat_cue_" + i));
            }

            Assert.That(allocator.GetActiveCount(AudioPriorityTier.AmbienceFoley), Is.EqualTo(12));
            Assert.That(allocator.GetDroppedCount(AudioPriorityTier.AmbienceFoley), Is.EqualTo(48));
            Assert.That(allocator.GetActiveCount(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(20));
            Assert.That(allocator.GetDroppedCount(AudioPriorityTier.WeaponsPlayer), Is.EqualTo(20));
        }

        [Test]
        public void PriorityVoiceBusAllocator_StealsOldestWithinSameTier_AndMaintainsDuckHoldEnvelope()
        {
            var allocator = new PriorityVoiceBusAllocator();

            for (int i = 0; i < 12; i++)
            {
                allocator.TryAcquireVoice(
                    AudioPriorityTier.ThreatCritical,
                    "howler_" + i,
                    nowSeconds: i * 0.01f,
                    durationSeconds: 0.20f,
                    out _,
                    out _);
            }

            // 13th ThreatCritical voice must steal slot 0 (oldest start = 0.00s)
            bool acquired = allocator.TryAcquireVoice(
                AudioPriorityTier.ThreatCritical,
                "howler_override",
                nowSeconds: 0.12f,
                durationSeconds: 0.20f,
                out int stolenSlot,
                out bool stole);

            Assert.That(acquired, Is.True);
            Assert.That(stole, Is.True);
            Assert.That(stolenSlot, Is.EqualTo(0));
            Assert.That(allocator.GetSlotCueKey(0), Is.EqualTo("howler_override"));
            Assert.That(allocator.GetSlotStartTime(0), Is.EqualTo(0.12f).Within(0.0001f));
            Assert.That(allocator.GetSlotEndTime(0), Is.EqualTo(0.32f).Within(0.0001f));
            Assert.That(allocator.GetDroppedCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(1));
            Assert.That(allocator.TotalStolenCount, Is.EqualTo(1));

            // Ducking active at -6 dB ambience / -2 dB weapons
            Assert.That(allocator.IsThreatDuckingActive, Is.True);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-6.0f)).Within(0.001f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-2.0f)).Within(0.001f));

            // At t = 0.50s, all voices expired (end <= 0.32s), yet DuckHoldSeconds (0.12 + 0.90 = 1.02s) keeps ducking active
            allocator.Tick(0.50f);
            Assert.That(allocator.GetActiveCount(AudioPriorityTier.ThreatCritical), Is.EqualTo(0));
            Assert.That(allocator.IsThreatDuckingActive, Is.True);

            // Past hold window (t = 1.05s) -> ducking releases cleanly back to 1.0x
            allocator.Tick(1.05f);
            Assert.That(allocator.IsThreatDuckingActive, Is.False);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(1.0f).Within(0.0001f));
        }

        [Test]
        public void PriorityVoiceBusAllocator_CombatFeedbackDucksAmbienceOnly_ReleaseAndReset_AndZeroAlloc()
        {
            var allocator = new PriorityVoiceBusAllocator();

            Assert.That(
                allocator.TryAcquireVoice(AudioPriorityTier.CombatFeedback, "hit_crit", nowSeconds: 0f, durationSeconds: 0.15f, out int slot),
                Is.True);
            Assert.That(slot, Is.EqualTo(12));
            Assert.That(allocator.IsThreatDuckingActive, Is.False);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-2.0f)).Within(0.001f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(1.0f).Within(0.0001f));

            Assert.That(allocator.ReleaseSlot(slot), Is.True);
            Assert.That(allocator.ReleaseSlot(slot), Is.False);
            Assert.That(allocator.GetActiveCount(AudioPriorityTier.CombatFeedback), Is.EqualTo(0));

            allocator.Reset();
            Assert.That(allocator.IsThreatDuckingActive, Is.False);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(1.0f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(1.0f));
            Assert.That(allocator.TotalStolenCount, Is.EqualTo(0));

            // Warmup + zero-GC verification
            const string cueKey = "wpn_shot_m9";
            allocator.TryAcquireVoice(AudioPriorityTier.WeaponsPlayer, cueKey, 0f, 0.25f, out _, out _);
            allocator.Tick(0.05f);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 400; i++)
            {
                float t = 1f + i * 0.02f;
                allocator.TryAcquireVoice(AudioPriorityTier.WeaponsPlayer, cueKey, t, 0.50f, out _, out _);
                allocator.Tick(t);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L), $"Expected 0 allocated bytes, got {afterBytes - beforeBytes}.");
        }

        [Test]
        public void AudioBusPriorityConfig_BusConstants_MatchDefaultV4SpecsAndAreDistinct()
        {
            AudioBusPriorityConfig config = AudioBusPriorityConfig.CreateDefaultV4();

            Assert.That(AudioBusPriorityConfig.BusThreatCritical, Is.EqualTo("BUS_THREAT_CRITICAL"));
            Assert.That(AudioBusPriorityConfig.BusCombatFeedback, Is.EqualTo("BUS_COMBAT_FEEDBACK"));
            Assert.That(AudioBusPriorityConfig.BusWeaponsPlayer, Is.EqualTo("BUS_WEAPONS_PLAYER"));
            Assert.That(AudioBusPriorityConfig.BusStationsVo, Is.EqualTo("BUS_STATIONS_VO"));
            Assert.That(AudioBusPriorityConfig.BusAmbienceFoley, Is.EqualTo("BUS_AMBIENCE_FOLEY"));

            Assert.That(config.GetSpec(AudioPriorityTier.ThreatCritical).BusName, Is.EqualTo(AudioBusPriorityConfig.BusThreatCritical));
            Assert.That(config.GetSpec(AudioPriorityTier.CombatFeedback).BusName, Is.EqualTo(AudioBusPriorityConfig.BusCombatFeedback));
            Assert.That(config.GetSpec(AudioPriorityTier.WeaponsPlayer).BusName, Is.EqualTo(AudioBusPriorityConfig.BusWeaponsPlayer));
            Assert.That(config.GetSpec(AudioPriorityTier.StationsVo).BusName, Is.EqualTo(AudioBusPriorityConfig.BusStationsVo));
            Assert.That(config.GetSpec(AudioPriorityTier.AmbienceFoley).BusName, Is.EqualTo(AudioBusPriorityConfig.BusAmbienceFoley));
        }

        [Test]
        public void PriorityVoiceBusAllocator_DuckHoldRecovery_RecoversAcrossThreatAndCombatBoundaries()
        {
            var allocator = new PriorityVoiceBusAllocator();

            // Short ThreatCritical cue (0.20s) + CombatFeedback cue at t = 0.30s (0.15s)
            Assert.That(allocator.TryAcquireVoice(AudioPriorityTier.ThreatCritical, "howler", 0.00f, 0.20f, out _), Is.True);
            Assert.That(allocator.IsThreatDuckingActive, Is.True);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-6.0f)).Within(0.001f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-2.0f)).Within(0.001f));

            Assert.That(allocator.TryAcquireVoice(AudioPriorityTier.CombatFeedback, "hit_crit", 0.30f, 0.15f, out _), Is.True);

            // At t = 0.89s, ThreatCritical hold (0.00 + 0.90 = 0.90s) is still active
            allocator.Tick(0.89f);
            Assert.That(allocator.IsThreatDuckingActive, Is.True);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-6.0f)).Within(0.001f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-2.0f)).Within(0.001f));

            // At t = 0.90s, ThreatCritical hold has ended; CombatFeedback hold (0.30 + 0.90 = 1.20s) keeps ambience at -2 dB while weapons recover to 0 dB
            allocator.Tick(0.90f);
            Assert.That(allocator.IsThreatDuckingActive, Is.False);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(AudioBusPriorityConfig.DbToLinearGain(-2.0f)).Within(0.001f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(1.0f).Within(0.0001f));

            // At t = 1.20s, CombatFeedback hold also ends -> full recovery to 1.0x on all buses
            allocator.Tick(1.20f);
            Assert.That(allocator.IsThreatDuckingActive, Is.False);
            Assert.That(allocator.CurrentAmbienceDuckLinear, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(allocator.CurrentWeaponsDuckLinear, Is.EqualTo(1.0f).Within(0.0001f));
        }
    }
}
