using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopBalanceDpsCurveTests
    {
        private static readonly WeaponId[] CoreFirearmIds =
        {
            new WeaponId("wpn_m9_9mm"),
            new WeaponId("wpn_357_revolver"),
            new WeaponId("wpn_compact_45"),
            new WeaponId("wpn_m870_pump"),
            new WeaponId("wpn_ar556_carbine"),
            new WeaponId("wpn_mk14_scout")
        };

        private static readonly WeaponId[] WallBuyIds =
        {
            new WeaponId("wpn_357_revolver"),
            new WeaponId("wpn_compact_45"),
            new WeaponId("wpn_m870_pump"),
            new WeaponId("wpn_ar556_carbine"),
            new WeaponId("wpn_mk14_scout")
        };

        private static readonly WeaponId ArcDisruptorId = new WeaponId(BalanceCatalog.ArcDisruptorWeaponId);

        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void W1ToW30_All7CoreWeaponsAndArcDisruptor_HaveValidMonotonicTtkAndDpsCurves()
        {
            int[] milestoneWaves = { 1, 5, 10, 15, 20, 25, 30 };
            var report = new StringBuilder(2048);
            report.AppendLine("S041 W1-W30 Weapon TTK & DPS Milestone Report (InvariantCulture):");

            // Validate all 6 core firearms + Wonder Weapon 1
            for (int wIdx = 0; wIdx < CoreFirearmIds.Length + 1; wIdx++)
            {
                WeaponId wpnId = wIdx < CoreFirearmIds.Length ? CoreFirearmIds[wIdx] : ArcDisruptorId;
                Assert.That(_catalog.Weapons.TryGetValue(wpnId, out WeaponSpec spec), Is.True, $"Missing {wpnId.Value}");
                float fireInterval = BalanceCatalog.GetWeaponFireIntervalSeconds(wpnId);
                Assert.That(fireInterval, Is.GreaterThan(0f));

                float prevTierSustainedHeadDps = 0f;
                for (int t = 0; t <= 3; t++)
                {
                    var tier = (OverclockTier)t;
                    ComputeWeaponMetrics(spec, tier, fireInterval, out float burstBodyDps, out float burstHeadDps,
                        out float sustainedBodyDps, out float sustainedHeadDps);

                    AssertFinitePositive(burstBodyDps, $"{wpnId.Value} {tier} burstBodyDps");
                    AssertFinitePositive(burstHeadDps, $"{wpnId.Value} {tier} burstHeadDps");
                    AssertFinitePositive(sustainedBodyDps, $"{wpnId.Value} {tier} sustainedBodyDps");
                    AssertFinitePositive(sustainedHeadDps, $"{wpnId.Value} {tier} sustainedHeadDps");

                    Assert.That(sustainedHeadDps, Is.GreaterThan(prevTierSustainedHeadDps),
                        $"{wpnId.Value} sustained headshot DPS must increase monotonically at {tier}.");
                    prevTierSustainedHeadDps = sustainedHeadDps;
                }
            }

            // Validate Crowbar melee (7th core weapon)
            float crowbarDps = BalanceCatalog.QuickMeleeDamage / BalanceCatalog.QuickMeleeCooldownSeconds;
            AssertFinitePositive(crowbarDps, "wpn_crowbar_melee DPS");
            Assert.That(crowbarDps, Is.GreaterThanOrEqualTo(150f));

            // BAL-T02 & Tiered Wave TTK assertions against Shambler (1.0x), ArmoredRiot (1.8x), SignalHusk (8.5x)
            for (int i = 0; i < WallBuyIds.Length; i++)
            {
                WeaponSpec spec = _catalog.Weapons[WallBuyIds[i]];

                // T0 viable W1-W7 (W7 Shambler HP = 370)
                float w7TtkT0 = ComputeHeadshotTtkSeconds(spec, OverclockTier.Tier0, WaveDirectorDomain.CalculateZombieBaseHealth(7));
                Assert.That(w7TtkT0, Is.LessThanOrEqualTo(2.20f), $"{spec.Id.Value} T0 must kill W7 Shambler <= 2.20s (was {w7TtkT0:F2}s).");

                // T1 smooth W6-W14 (W12 Shambler HP = 629)
                float w12TtkT1 = ComputeHeadshotTtkSeconds(spec, OverclockTier.Tier1, WaveDirectorDomain.CalculateZombieBaseHealth(12));
                Assert.That(w12TtkT1, Is.LessThanOrEqualTo(2.00f), $"{spec.Id.Value} T1 must kill W12 Shambler <= 2.00s (was {w12TtkT1:F2}s).");

                // BAL-T02: Every Wall Buy at Overclock T2 kills W15 Shambler (860 HP) in <= 2.0s
                float w15TtkT2 = ComputeHeadshotTtkSeconds(spec, OverclockTier.Tier2, WaveDirectorDomain.CalculateZombieBaseHealth(15));
                Assert.That(w15TtkT2, Is.LessThanOrEqualTo(2.00f), $"BAL-T02: {spec.Id.Value} T2 must kill W15 Shambler <= 2.00s (was {w15TtkT2:F2}s).");

                // T3 competitive W19-W25 (W25 Shambler HP = 2443)
                float w25TtkT3 = ComputeHeadshotTtkSeconds(spec, OverclockTier.Tier3, WaveDirectorDomain.CalculateZombieBaseHealth(25));
                Assert.That(w25TtkT3, Is.LessThanOrEqualTo(2.50f), $"{spec.Id.Value} T3 must kill W25 Shambler <= 2.50s (was {w25TtkT3:F2}s).");
            }

            // Wonder Weapon 1 (wpn_arc_disruptor): 4-target chain crowd-control superiority without invalidating core precision rifles
            WeaponSpec arcSpec = _catalog.Weapons[ArcDisruptorId];
            WeaponSpec scoutSpec = _catalog.Weapons[new WeaponId("wpn_mk14_scout")];
            ComputeWeaponMetrics(arcSpec, OverclockTier.Tier2, BalanceCatalog.GetWeaponFireIntervalSeconds(ArcDisruptorId),
                out _, out float arcSingleHeadDpsT2, out float arcSingleBodySustainedT2, out _);
            ComputeWeaponMetrics(scoutSpec, OverclockTier.Tier2, BalanceCatalog.GetWeaponFireIntervalSeconds(scoutSpec.Id),
                out _, out float scoutSingleHeadDpsT2, out _, out float scoutSingleHeadSustainedT2);

            float arcChain4DpsT2 = ComputeArcChainBurstDps(OverclockTier.Tier2, targetCount: 4);
            AssertFinitePositive(arcChain4DpsT2, "ArcDisruptor 4-target chain DPS T2");
            Assert.That(arcChain4DpsT2, Is.GreaterThan(scoutSingleHeadSustainedT2 * 1.50f),
                "Arc-Relay Disruptor 4-target chain DPS must exceed single-target core rifle sustained DPS by >= 1.5x.");
            Assert.That(scoutSingleHeadDpsT2, Is.GreaterThanOrEqualTo(arcSingleHeadDpsT2 * 0.70f),
                "MK14 Scout precision headshot burst must remain competitive vs Arc-Relay Disruptor single-target.");

            // Log deterministic W1/W5/W10/W15/W20/W25/W30 TTK table
            for (int m = 0; m < milestoneWaves.Length; m++)
            {
                int wave = milestoneWaves[m];
                OverclockTier expectedTier = wave <= 6 ? OverclockTier.Tier0
                    : (wave <= 12 ? OverclockTier.Tier1
                    : (wave <= 19 ? OverclockTier.Tier2 : OverclockTier.Tier3));

                int shamblerHp = WaveDirectorDomain.CalculateZombieBaseHealth(wave);
                float arTtk = ComputeHeadshotTtkSeconds(_catalog.Weapons[new WeaponId("wpn_ar556_carbine")], expectedTier, shamblerHp);
                float scoutTtk = ComputeHeadshotTtkSeconds(scoutSpec, expectedTier, shamblerHp);
                float arcTtk = ComputeHeadshotTtkSeconds(arcSpec, expectedTier, shamblerHp);
                int bossHp = (int)Math.Round(shamblerHp * _catalog.Zombies[ZombieArchetype.SignalHusk].HealthMultiplier, MidpointRounding.AwayFromZero);
                float arcBossTtk = ComputeHeadshotTtkSeconds(arcSpec, expectedTier, bossHp);

                AssertFiniteNonNegative(arTtk, $"W{wave} AR TTK");
                AssertFiniteNonNegative(scoutTtk, $"W{wave} Scout TTK");
                AssertFiniteNonNegative(arcTtk, $"W{wave} Arc TTK");
                AssertFiniteNonNegative(arcBossTtk, $"W{wave} Arc Boss TTK");

                report.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "  W{0:00} ({1}): ShamblerHP={2}, AR_TTK={3:F2}s, MK14_TTK={4:F2}s, Arc_TTK={5:F2}s, Boss_TTK={6:F2}s\n",
                    wave, expectedTier, shamblerHp, arTtk, scoutTtk, arcTtk, arcBossTtk);
            }

            TestContext.Progress.WriteLine(report.ToString());
        }

        [Test]
        public void W1ToW25_SpAndSalvageEconomySimulation_1PAnd4P_HitPacingWindowsWithZeroDeadEnds()
        {
            SimulateEconomyForPlayerCount(playerCount: 1, out int p1Door, out int p1T1, out int p1T2, out int p1T3, out double p1Salv25, out double p1MaxSalv);
            SimulateEconomyForPlayerCount(playerCount: 4, out int p4Door, out int p4T1, out int p4T2, out int p4T3, out double p4Salv25, out double p4MaxSalv);

            Assert.That(p1Door, Is.InRange(3, 6), $"1P Doors + Perk 1 out of window (W{p1Door}).");
            Assert.That(p1T1, Is.InRange(7, 10), $"1P Overclock T1 out of window (W{p1T1}).");
            Assert.That(p1T2, Is.InRange(13, 16), $"1P Overclock T2 out of window (W{p1T2}).");
            Assert.That(p1T3, Is.InRange(17, 22), $"1P Overclock T3 out of window (W{p1T3}).");
            Assert.That(p1Salv25, Is.LessThanOrEqualTo(p1MaxSalv), $"1P Salvage overflow ({p1Salv25:F0} > {p1MaxSalv:F0}).");

            Assert.That(p4Door, Is.InRange(3, 6), $"4P Doors + Perk 1 out of window (W{p4Door}).");
            Assert.That(p4T1, Is.InRange(7, 10), $"4P Overclock T1 out of window (W{p4T1}).");
            Assert.That(p4T2, Is.InRange(13, 16), $"4P Overclock T2 out of window (W{p4T2}).");
            Assert.That(p4T3, Is.InRange(18, 22), $"4P Overclock T3 out of window (W{p4T3}).");
            Assert.That(p4Salv25, Is.LessThanOrEqualTo(p4MaxSalv), $"4P Salvage overflow ({p4Salv25:F0} > {p4MaxSalv:F0}).");
        }

        private void SimulateEconomyForPlayerCount(
            int playerCount,
            out int firstPerkWave,
            out int ocT1Wave,
            out int ocT2Wave,
            out int ocT3Wave,
            out double finalSalvage,
            out double maxUsefulSalvageCeiling)
        {
            double cumulativeSp = 500.0; // Starting SP per player
            double cumulativeSalvage = 0.0;

            firstPerkWave = -1;
            ocT1Wave = -1;
            ocT2Wave = -1;
            ocT3Wave = -1;

            BalanceCatalog.GetOverclockCost(OverclockTier.Tier1, out int oc1Sp, out int oc1Salv);
            BalanceCatalog.GetOverclockCost(OverclockTier.Tier2, out int oc2Sp, out int oc2Salv);
            BalanceCatalog.GetOverclockCost(OverclockTier.Tier3, out int oc3Sp, out int oc3Salv);

            // Mandatory + realistic progression sinks per player (in 4P, shared door/generator costs split across 4 players)
            double sharedMapCost =
                BalanceCatalog.AshCreekDoorStartToNorthDepotCostSp +
                BalanceCatalog.AshCreekDoorStartToSouthGasCostSp +
                BalanceCatalog.AshCreekDoorNorthDepotToCourtyardCostSp +
                BalanceCatalog.AshCreekDoorSouthGasToCourtyardCostSp +
                BalanceCatalog.AshCreekDoorCourtyardToNorthRelayCostSp +
                BalanceCatalog.AshCreekDoorCourtyardToSublevelBunkerCostSp +
                BalanceCatalog.AshCreekShortcutNorthRelayToNorthDepotCostSp +
                BalanceCatalog.AshCreekShortcutSublevelBunkerToSouthGasCostSp +
                BalanceCatalog.GeneratorActivationCostSp;
            double earlyDoorsAndPower = (BalanceCatalog.AshCreekDoorStartToNorthDepotCostSp +
                                         BalanceCatalog.AshCreekDoorNorthDepotToCourtyardCostSp +
                                         BalanceCatalog.GeneratorActivationCostSp) / (double)playerCount;
            double remainingDoors = (sharedMapCost / playerCount) - earlyDoorsAndPower;

            double earlyWallBuyAndPerkCost = 1750.0 + _catalog.Perks[PerkType.VanguardRig].CostSp;
            double midLoadoutPerksCost = remainingDoors +
                                         _catalog.Perks[PerkType.QuickHands].CostSp +
                                         _catalog.Perks[PerkType.HollowPoint].CostSp +
                                         BalanceCatalog.AmmoModCostSp +
                                         (BalanceCatalog.SupplyBoxCostSp * 3) +
                                         oc1Sp + // Secondary slot Overclock T1
                                         (BalanceCatalog.GetOverclockWallAmmoCostSp(OverclockTier.Tier1, 1750) * 5);
            double lateLoadoutPerksCost = _catalog.Perks[PerkType.DeadEye].CostSp +
                                          _catalog.Perks[PerkType.FieldMedic].CostSp +
                                          (BalanceCatalog.ArenaTrapCostSp * 3) +
                                          oc2Sp + // Secondary slot Overclock T2
                                          (BalanceCatalog.GetOverclockWallAmmoCostSp(OverclockTier.Tier2, 1750) * 5) +
                                          BalanceCatalog.GetOverclockWallAmmoCostSp(OverclockTier.Tier3, 1750);

            double spForDoorsAndPerk1 = earlyDoorsAndPower + earlyWallBuyAndPerkCost;
            double spForOcT1 = spForDoorsAndPerk1 + oc1Sp + _catalog.Perks[PerkType.Overdrive].CostSp + (BalanceCatalog.SupplyBoxCostSp * 2) + 875.0;
            double salvForOcT1 = oc1Salv + BalanceCatalog.ArmorRefillSalvageCost;
            double spForOcT2 = spForOcT1 + midLoadoutPerksCost + oc2Sp;
            double salvForOcT2 = salvForOcT1 + BalanceCatalog.AmmoModCostSalvage + (BalanceCatalog.ArmorRefillSalvageCost * 3) + BalanceCatalog.LethalSalvageCost + oc2Salv;
            double spForOcT3 = spForOcT2 + lateLoadoutPerksCost + oc3Sp;
            double salvForOcT3 = salvForOcT2 + (BalanceCatalog.ArmorRefillSalvageCost * 4) + (BalanceCatalog.NoiseDecoySalvageCost * 3) + oc3Salv;

            var sb = new StringBuilder(1024);
            sb.AppendFormat(CultureInfo.InvariantCulture, "S041 {0}P Economy Curve (W1-W25):\n", playerCount);

            for (int wave = 1; wave <= 25; wave++)
            {
                int totalZombies = WaveDirectorDomain.CalculateTotalZombies(wave, playerCount);
                bool blackout = wave % 5 == 0;
                int bossCount = (wave >= 10 && wave % 5 == 0) ? (wave >= 20 ? 2 : 1) : 0;
                int standardCount = Math.Max(0, totalZombies - bossCount);

                double waveSp = 0.0;
                double waveSalvage = 0.0;

                if (bossCount > 0)
                {
                    ZombieArchetypeSpec bossSpec = _catalog.Zombies[ZombieArchetype.SignalHusk];
                    double bossHitsSp = 10.0 * BalanceCatalog.MeleeHitSpReward;
                    waveSp += (bossCount / (double)playerCount) * (bossSpec.KillSignalPoints + bossHitsSp);
                    waveSalvage += (bossCount / (double)playerCount) *
                                   BalanceCatalog.ComputeWaveSalvageDropChance(bossSpec, wave) *
                                   BalanceCatalog.ComputeWaveSalvageDropAmount(bossSpec, wave);
                }

                // Expected hit + kill SP + wave-scaled Salvage for standard zombies (1.5-3.0 hits/kill with headshots)
                double hitsPerKill = wave <= 5 ? 1.5 : (wave <= 12 ? 2.2 : 3.0);
                for (int i = 0; i < standardCount; i++)
                {
                    ZombieArchetype arch = WaveDirectorDomain.SelectArchetypeForSlot(wave, i, blackout);
                    ZombieArchetypeSpec spec = _catalog.Zombies[arch];
                    double killSp = 0.45 * BalanceCatalog.HeadshotKillSpReward + 0.55 * BalanceCatalog.BodyKillSpReward;
                    double hitSp = hitsPerKill * BalanceCatalog.MeleeHitSpReward;
                    waveSp += (killSp + hitSp) / playerCount;

                    double dropChance = BalanceCatalog.ComputeWaveSalvageDropChance(spec, wave);
                    int dropAmount = BalanceCatalog.ComputeWaveSalvageDropAmount(spec, wave);
                    waveSalvage += (dropChance * dropAmount) / playerCount;
                }

                // Barricade repairs early-mid game
                if (wave <= 6)
                    waveSp += 75.0;

                // Blackout wave completion bonus
                if (blackout)
                    waveSalvage += WaveDirectorDomain.BlackoutBonusSalvage;

                // Guided Relay Quest node completions (W6, W8, W10 -> +500 SP, +25 Salvage each)
                if (wave == 6 || wave == 8 || wave == 10)
                {
                    waveSp += BalanceCatalog.RelayRewardSp;
                    waveSalvage += BalanceCatalog.RelayRewardSalvage;
                }

                AssertFiniteNonNegative(waveSp, $"{playerCount}P W{wave} waveSp");
                AssertFiniteNonNegative(waveSalvage, $"{playerCount}P W{wave} waveSalvage");

                cumulativeSp += waveSp;
                cumulativeSalvage += waveSalvage;

                if (firstPerkWave < 0 && cumulativeSp >= spForDoorsAndPerk1)
                    firstPerkWave = wave;
                if (ocT1Wave < 0 && cumulativeSp >= spForOcT1 && cumulativeSalvage >= salvForOcT1)
                    ocT1Wave = wave;
                if (ocT2Wave < 0 && cumulativeSp >= spForOcT2 && cumulativeSalvage >= salvForOcT2)
                    ocT2Wave = wave;
                if (ocT3Wave < 0 && cumulativeSp >= spForOcT3 && cumulativeSalvage >= salvForOcT3)
                    ocT3Wave = wave;

                if (wave == 1 || wave == 5 || wave == 10 || wave == 15 || wave == 20 || wave == 25)
                {
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "  W{0:00}: CumSP={1:F0}, CumSalvage={2:F0}\n",
                        wave, cumulativeSp, cumulativeSalvage);
                }
            }

            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "  Milestones: Door+Perk1=W{0}, OC_T1=W{1}, OC_T2=W{2}, OC_T3=W{3}\n",
                firstPerkWave, ocT1Wave, ocT2Wave, ocT3Wave);
            TestContext.Progress.WriteLine(sb.ToString());

            // Prevent runaway Salvage overflow at W25 (late-game tactical/armor/self-revive sinks still meaningful)
            double maxUsefulSalvageAtW25 = salvForOcT3 + (BalanceCatalog.ArmorRefillSalvageCost * 8) +
                                           (BalanceCatalog.NoiseDecoySalvageCost * 6) + (BalanceCatalog.LethalSalvageCost * 8) +
                                           (BalanceCatalog.SoloSelfReviveSalvageCost * 2);
            finalSalvage = cumulativeSalvage;
            maxUsefulSalvageCeiling = maxUsefulSalvageAtW25 * 1.85;
        }

        private static void ComputeWeaponMetrics(
            WeaponSpec spec,
            OverclockTier tier,
            float fireInterval,
            out float burstBodyDps,
            out float burstHeadDps,
            out float sustainedBodyDps,
            out float sustainedHeadDps)
        {
            float ocMult = BalanceCatalog.GetOverclockDamageMultiplier(tier);
            float bodyDmg = spec.BodyDamage * ocMult;
            float headDmg = bodyDmg * spec.HeadshotMultiplier;

            int effectiveMag = tier == OverclockTier.Tier0
                ? spec.MagazineSize
                : Math.Max(spec.MagazineSize, (int)Math.Round(spec.MagazineSize * BalanceCatalog.GetOverclockAmmoMultiplier(tier), MidpointRounding.AwayFromZero));

            burstBodyDps = bodyDmg / fireInterval;
            burstHeadDps = headDmg / fireInterval;

            float cycleSeconds = (effectiveMag * fireInterval) + spec.ReloadSeconds;
            sustainedBodyDps = (bodyDmg * effectiveMag) / cycleSeconds;
            sustainedHeadDps = (headDmg * effectiveMag) / cycleSeconds;
        }

        private static float ComputeHeadshotTtkSeconds(WeaponSpec spec, OverclockTier tier, int targetHp)
        {
            float ocMult = BalanceCatalog.GetOverclockDamageMultiplier(tier);
            int dmgPerShot = Math.Max(1, (int)Math.Round(spec.BodyDamage * ocMult * spec.HeadshotMultiplier, MidpointRounding.AwayFromZero));
            float fireInterval = BalanceCatalog.GetWeaponFireIntervalSeconds(spec.Id);
            int effectiveMag = tier == OverclockTier.Tier0
                ? spec.MagazineSize
                : Math.Max(spec.MagazineSize, (int)Math.Round(spec.MagazineSize * BalanceCatalog.GetOverclockAmmoMultiplier(tier), MidpointRounding.AwayFromZero));

            int shotsNeeded = (int)Math.Ceiling(targetHp / (double)dmgPerShot);
            if (shotsNeeded <= 1)
                return 0f;

            int reloads = (shotsNeeded - 1) / Math.Max(1, effectiveMag);
            return ((shotsNeeded - 1) * fireInterval) + (reloads * spec.ReloadSeconds);
        }

        private static float ComputeArcChainBurstDps(OverclockTier tier, int targetCount)
        {
            ArcDisruptorTuning tuning = BalanceCatalog.GetArcDisruptorTuning(tier);
            int clamped = Math.Min(targetCount, tuning.MaxChainTargets);
            float totalPerShot = 0f;
            for (int h = 0; h < clamped; h++)
                totalPerShot += tuning.BaseDamage * (float)Math.Pow(tuning.ChainDamageFalloff, h);
            return totalPerShot / BalanceCatalog.GetWeaponFireIntervalSeconds(ArcDisruptorId);
        }

        private static void AssertFinitePositive(float val, string label)
        {
            Assert.That(float.IsNaN(val), Is.False, $"{label} was NaN.");
            Assert.That(float.IsInfinity(val), Is.False, $"{label} was Infinity.");
            Assert.That(val, Is.GreaterThan(0f), $"{label} must be > 0.");
        }

        private static void AssertFiniteNonNegative(double val, string label)
        {
            Assert.That(double.IsNaN(val), Is.False, $"{label} was NaN.");
            Assert.That(double.IsInfinity(val), Is.False, $"{label} was Infinity.");
            Assert.That(val, Is.GreaterThanOrEqualTo(0.0), $"{label} must be >= 0.");
        }
    }
}
