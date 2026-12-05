using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S015_Six_Infected_Archetypes_Full_Suite_VerificationTests
    {
        [Test]
        public void S015_BalanceCatalogChecksum_IsLocaleInvariant_AndGetZombieSpecFallsBackCleanly()
        {
            Assert.That(BalanceCatalog.ShamblerFastMixWave, Is.EqualTo(4));
            Assert.That(BalanceCatalog.ShamblerFastMoveSpeedMps, Is.EqualTo(2.6f).Within(0.0001f));
            Assert.That(BalanceCatalog.RunnerVaultMaxHeightMeters, Is.EqualTo(1.60f).Within(0.0001f));
            Assert.That(BalanceCatalog.RunnerVaultDurationSeconds, Is.EqualTo(0.45f).Within(0.0001f));
            Assert.That(BalanceCatalog.RunnerVaultCooldownSeconds, Is.EqualTo(2.50f).Within(0.0001f));
            Assert.That(BalanceCatalog.HowlerScreamTriggerRangeMeters, Is.EqualTo(18.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.HowlerScreamTelegraphSeconds, Is.EqualTo(1.20f).Within(0.0001f));
            Assert.That(BalanceCatalog.HowlerScreamBuffRadiusMeters, Is.EqualTo(15.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.HowlerScreamSpeedBuffMultiplier, Is.EqualTo(1.25f).Within(0.0001f));
            Assert.That(BalanceCatalog.HowlerScreamBuffDurationSeconds, Is.EqualTo(8.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.HowlerScreamCooldownSeconds, Is.EqualTo(12.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.ArmoredRiotArmorShredDurationSeconds, Is.EqualTo(6.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.StalkerFlankAngleDegrees, Is.EqualTo(55.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.StalkerAmbushSpeedMultiplier, Is.EqualTo(1.15f).Within(0.0001f));
            Assert.That(BalanceCatalog.StalkerAmbushDurationSeconds, Is.EqualTo(4.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.StalkerAuditoryMemorySeconds, Is.EqualTo(8.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.StalkerFlashlightGlintRangeMeters, Is.EqualTo(28.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.StalkerFlashlightGlintMinDot, Is.EqualTo(0.78f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskChargeTriggerMinMeters, Is.EqualTo(5.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskChargeTriggerMaxMeters, Is.EqualTo(18.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskChargeTelegraphSeconds, Is.EqualTo(1.10f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskChargeSpeedMps, Is.EqualTo(7.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskChargeDurationSeconds, Is.EqualTo(2.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskChargeCooldownSeconds, Is.EqualTo(8.5f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskWallSlamStunSeconds, Is.EqualTo(2.50f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskShockwaveRadiusMeters, Is.EqualTo(4.50f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskShockwaveDamage, Is.EqualTo(35));
            Assert.That(BalanceCatalog.SignalHuskShockwaveKnockbackMps, Is.EqualTo(8.5f).Within(0.0001f));
            Assert.That(BalanceCatalog.SignalHuskShockwaveCooldownSeconds, Is.EqualTo(6.5f).Within(0.0001f));
            Assert.That(BalanceCatalog.BleedDamagePerSecond, Is.EqualTo(2.0f).Within(0.0001f));

            CultureInfo origCulture = CultureInfo.CurrentCulture;
            CultureInfo origUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
                CatalogChecksum trChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                CatalogChecksum enChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                Assert.That(trChecksum, Is.EqualTo(enChecksum));
                Assert.That(trChecksum.Hex, Is.Not.Null);
                Assert.That(trChecksum.Hex.Length, Is.EqualTo(64));
            }
            finally
            {
                CultureInfo.CurrentCulture = origCulture;
                CultureInfo.CurrentUICulture = origUiCulture;
            }

            var partial = new BalanceCatalog();
            Assert.That(partial.GetZombieSpec(ZombieArchetype.Stalker), Is.Null);
            var shambler = new ZombieArchetypeSpec(ZombieArchetype.Shambler, 1, 1.0f, 1.8f, 25, 0f, 60, 0.2f, 10);
            partial.RegisterZombie(shambler);
            Assert.That(partial.GetZombieSpec(ZombieArchetype.Stalker), Is.SameAs(shambler));
        }

        [Test]
        public void S015_AllSixBlCzAiSpecs_MatchCanonicalDesignTable()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            Assert.That(catalog.Zombies.Count, Is.EqualTo(6));

            AssertSpec(catalog.GetZombieSpec(ZombieArchetype.Shambler), ZombieArchetype.Shambler, 1, 1.00f, 1.8f, 25, 0.00f, 60, 0.20f, 10);
            AssertSpec(catalog.GetZombieSpec(ZombieArchetype.Runner), ZombieArchetype.Runner, 3, 0.75f, 5.8f, 20, 0.15f, 70, 0.25f, 10);
            AssertSpec(catalog.GetZombieSpec(ZombieArchetype.Howler), ZombieArchetype.Howler, 5, 1.10f, 3.2f, 25, 0.05f, 90, 0.35f, 15);
            AssertSpec(catalog.GetZombieSpec(ZombieArchetype.ArmoredRiot), ZombieArchetype.ArmoredRiot, 7, 1.80f, 2.6f, 35, 0.10f, 110, 0.50f, 20);
            AssertSpec(catalog.GetZombieSpec(ZombieArchetype.Stalker), ZombieArchetype.Stalker, 5, 0.85f, 6.1f, 30, 0.20f, 80, 0.25f, 10);
            AssertSpec(catalog.GetZombieSpec(ZombieArchetype.SignalHusk), ZombieArchetype.SignalHusk, 10, 8.50f, 3.5f, 55, 0.25f, 500, 1.00f, 75);
        }

        [Test]
        public void S015_WaveDirector_MaxActiveCap40_AndBlackout65Stalker35HowlerMix()
        {
            Assert.That(WaveDirectorDomain.MaxActiveCap, Is.EqualTo(40));
            Assert.That(WaveDirectorDomain.CalculateActiveCap(4), Is.EqualTo(36));

            // Waves 1-2: 100% Shambler
            for (int i = 0; i < 20; i++)
            {
                Assert.That(WaveDirectorDomain.SelectArchetypeForSlot(1, i, false), Is.EqualTo(ZombieArchetype.Shambler));
                Assert.That(WaveDirectorDomain.SelectArchetypeForSlot(2, i, false), Is.EqualTo(ZombieArchetype.Shambler));
            }

            // Waves 3-4: 25% Runner, 75% Shambler
            int w3Runners = 0;
            for (int i = 0; i < 20; i++)
            {
                if (WaveDirectorDomain.SelectArchetypeForSlot(3, i, false) == ZombieArchetype.Runner)
                    w3Runners++;
            }
            Assert.That(w3Runners, Is.EqualTo(5));

            // Blackout (W5, W10, ...): 35% Howler (7/20), 65% Stalker (13/20)
            int blackoutHowlers = 0;
            int blackoutStalkers = 0;
            for (int i = 0; i < 20; i++)
            {
                ZombieArchetype arch = WaveDirectorDomain.SelectArchetypeForSlot(5, i, true);
                if (arch == ZombieArchetype.Howler) blackoutHowlers++;
                else if (arch == ZombieArchetype.Stalker) blackoutStalkers++;
            }
            Assert.That(blackoutHowlers, Is.EqualTo(7));
            Assert.That(blackoutStalkers, Is.EqualTo(13));

            // Wave 6: 15% Howler (3), 25% Runner (5), 60% Shambler (12)
            int w6Howlers = 0, w6Runners = 0, w6Shamblers = 0;
            for (int i = 0; i < 20; i++)
            {
                ZombieArchetype arch = WaveDirectorDomain.SelectArchetypeForSlot(6, i, false);
                if (arch == ZombieArchetype.Howler) w6Howlers++;
                else if (arch == ZombieArchetype.Runner) w6Runners++;
                else if (arch == ZombieArchetype.Shambler) w6Shamblers++;
            }
            Assert.That(w6Howlers, Is.EqualTo(3));
            Assert.That(w6Runners, Is.EqualTo(5));
            Assert.That(w6Shamblers, Is.EqualTo(12));

            // Wave 7+: 15% ArmoredRiot (3), 15% Howler (3), 25% Runner (5), 45% Shambler (9)
            int w7Riot = 0, w7Howler = 0, w7Runner = 0, w7Shambler = 0;
            for (int i = 0; i < 20; i++)
            {
                ZombieArchetype arch = WaveDirectorDomain.SelectArchetypeForSlot(7, i, false);
                if (arch == ZombieArchetype.ArmoredRiot) w7Riot++;
                else if (arch == ZombieArchetype.Howler) w7Howler++;
                else if (arch == ZombieArchetype.Runner) w7Runner++;
                else if (arch == ZombieArchetype.Shambler) w7Shambler++;
            }
            Assert.That(w7Riot, Is.EqualTo(3));
            Assert.That(w7Howler, Is.EqualTo(3));
            Assert.That(w7Runner, Is.EqualTo(5));
            Assert.That(w7Shambler, Is.EqualTo(9));

            // Verify Wave 10 Blackout spawns 1 SignalHusk boss + Howler/Stalker mix
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 1);
            director.StartMatch();
            for (int w = 1; w <= 10; w++)
            {
                director.BeginNextWave();
                int bossSeen = 0;
                int stalkerSeen = 0;
                int howlerSeen = 0;
                while (director.RemainingTotal > 0)
                {
                    if (director.TrySpawnNext(out int id, out QueuedZombieEntry entry))
                    {
                        if (entry.Archetype == ZombieArchetype.SignalHusk) bossSeen++;
                        if (entry.Archetype == ZombieArchetype.Stalker) stalkerSeen++;
                        if (entry.Archetype == ZombieArchetype.Howler) howlerSeen++;
                        director.RegisterZombieKilled(id, out _);
                    }
                }
                if (w == 10)
                {
                    Assert.That(bossSeen, Is.EqualTo(1));
                    Assert.That(stalkerSeen, Is.GreaterThan(0));
                    Assert.That(howlerSeen, Is.GreaterThan(0));
                }
            }
        }

        [Test]
        public void S015_CoopEconomyEscrow_Idempotency_RejectsDuplicateCommands()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var player = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(player, startingSp: 3000);
            escrow.GrantSalvage(player, 100);

            var killCmd = new CommandId(1, 1);
            TransactionResult r1 = escrow.AwardCombatAction(killCmd, player, CombatRewardType.HeadshotKill, false);
            TransactionResult r2 = escrow.AwardCombatAction(killCmd, player, CombatRewardType.HeadshotKill, false);
            Assert.That(r1.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(r1.SignalPointsDelta, Is.EqualTo(100));
            Assert.That(r2.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(r2.SignalPointsDelta, Is.EqualTo(0));
            Assert.That(ledger.SignalPoints, Is.EqualTo(3100));

            var powerCmd = new CommandId(1, 2);
            Assert.That(escrow.ActivatePowerGrid(powerCmd, player).Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(escrow.ActivatePowerGrid(powerCmd, player).Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));

            var modCmd = new CommandId(1, 3);
            TransactionResult mod1 = escrow.PurchaseAmmoMod(modCmd, player, AmmoModType.ArmorShred);
            TransactionResult mod2 = escrow.PurchaseAmmoMod(modCmd, player, AmmoModType.ArmorShred);
            Assert.That(mod1.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(mod2.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(ledger.WeaponAmmoMod, Is.EqualTo(AmmoModType.ArmorShred));
            Assert.That(ledger.SignalPoints, Is.EqualTo(100));
            Assert.That(ledger.Salvage, Is.EqualTo(40));
        }

        [Test]
        public void S015_ShamblerW4FastMix_AndBleedProcTable_BlocksBleedWhenArmorGreaterThanZero()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();

            // W1-3 Shambler always 1.8 m/s; W4+ alternates 2.6 m/s (even id) and 1.8 m/s (odd id)
            Assert.That(ArchetypeBleedProcEvaluator.ComputeShamblerMoveSpeed(1, 2), Is.EqualTo(1.8f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.ComputeShamblerMoveSpeed(3, 4), Is.EqualTo(1.8f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.ComputeShamblerMoveSpeed(4, 2), Is.EqualTo(2.6f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.ComputeShamblerMoveSpeed(4, 3), Is.EqualTo(1.8f).Within(0.0001f));

            // Bleed chances match BL-CZ-AI
            Assert.That(ArchetypeBleedProcEvaluator.GetBleedChance(ZombieArchetype.Shambler, catalog), Is.EqualTo(0.00f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.GetBleedChance(ZombieArchetype.Runner, catalog), Is.EqualTo(0.15f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.GetBleedChance(ZombieArchetype.Howler, catalog), Is.EqualTo(0.05f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.GetBleedChance(ZombieArchetype.ArmoredRiot, catalog), Is.EqualTo(0.10f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.GetBleedChance(ZombieArchetype.Stalker, catalog), Is.EqualTo(0.20f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.GetBleedChance(ZombieArchetype.SignalHusk, catalog), Is.EqualTo(0.25f).Within(0.0001f));

            // AP > 0 blocks bleed 100% of the time
            for (uint seed = 0; seed < 500; seed++)
            {
                Assert.That(ArchetypeBleedProcEvaluator.EvaluateBleedProc(ZombieArchetype.SignalHusk, catalog, 1.0f, seed), Is.False);
                Assert.That(ArchetypeBleedProcEvaluator.EvaluateBleedProc(ZombieArchetype.Shambler, catalog, 0.0f, seed), Is.False);
            }

            // Deterministic PRNG matches across repeated calls and approximates 25% on AP == 0
            bool first = ArchetypeBleedProcEvaluator.EvaluateBleedProc(ZombieArchetype.SignalHusk, catalog, 0f, 42u);
            bool second = ArchetypeBleedProcEvaluator.EvaluateBleedProc(ZombieArchetype.SignalHusk, catalog, 0f, 42u);
            Assert.That(first, Is.EqualTo(second));

            int procs = 0;
            const int trials = 2000;
            for (uint s = 0; s < trials; s++)
            {
                if (ArchetypeBleedProcEvaluator.EvaluateBleedProc(ZombieArchetype.SignalHusk, catalog, 0f, s))
                    procs++;
            }
            float rate = (float)procs / trials;
            Assert.That(rate, Is.InRange(0.20f, 0.30f));
        }

        [Test]
        public void S015_RunnerVaultAbility_RespectsHeight160m_Duration045s_AndCooldown250s()
        {
            Assert.That(RunnerVaultAbility.CanVaultObstacleHeight(1.60f), Is.True);
            Assert.That(RunnerVaultAbility.CanVaultObstacleHeight(1.61f), Is.False);
            Assert.That(RunnerVaultAbility.CanVaultObstacleHeight(0.0f), Is.False);

            var vault = new RunnerVaultAbility();
            var noObstacleCtx = new ZombieContext(1, ZombieArchetype.Runner, default, new Vec3(0f, 0f, 5f), 5f, obstacleAheadVaultable: false);
            var validCtx = new ZombieContext(1, ZombieArchetype.Runner, default, new Vec3(0f, 0f, 5f), 5f, obstacleAheadVaultable: true);
            var crawlerCtx = new ZombieContext(1, ZombieArchetype.Runner, default, new Vec3(0f, 0f, 5f), 5f, isCrawler: true, obstacleAheadVaultable: true);

            Assert.That(vault.CanTrigger(in noObstacleCtx), Is.False);
            Assert.That(vault.CanTrigger(in crawlerCtx), Is.False);
            Assert.That(vault.CanTrigger(in validCtx), Is.True);

            Assert.That(vault.BeginVault(), Is.True);
            Assert.That(vault.IsVaulting, Is.True);
            Assert.That(vault.JustStartedVaultThisTick, Is.True);
            Assert.That(vault.CanTrigger(in validCtx), Is.False);

            vault.ExecuteAbility(0.25f);
            Assert.That(vault.JustStartedVaultThisTick, Is.False);
            Assert.That(vault.IsVaulting, Is.True);
            Assert.That(vault.VaultProgress01, Is.GreaterThan(0.5f));

            vault.ExecuteAbility(0.20f);
            Assert.That(vault.IsVaulting, Is.False);
            Assert.That(vault.JustCompletedVaultThisTick, Is.True);
            Assert.That(vault.CooldownRemainingSeconds, Is.EqualTo(2.50f).Within(0.0001f));
            Assert.That(vault.CanTrigger(in validCtx), Is.False);

            vault.ExecuteAbility(2.40f);
            Assert.That(vault.JustCompletedVaultThisTick, Is.False);
            Assert.That(vault.CooldownRemainingSeconds, Is.GreaterThan(0f));

            vault.ExecuteAbility(0.15f);
            Assert.That(vault.CooldownRemainingSeconds, Is.EqualTo(0f));
            Assert.That(vault.CanTrigger(in validCtx), Is.True);
        }

        [Test]
        public void S015_HowlerScreamAbility_Telegraphs120s_AndBuffsAlliesWithin15mBy25Pct()
        {
            var howler = new HowlerScreamAbility();
            var outOfRangeCtx = new ZombieContext(2, ZombieArchetype.Howler, default, new Vec3(0f, 0f, 18.5f), 18.5f, hasLineOfSight: true);
            var noLosCtx = new ZombieContext(2, ZombieArchetype.Howler, default, new Vec3(0f, 0f, 12f), 12f, hasLineOfSight: false);
            var validCtx = new ZombieContext(2, ZombieArchetype.Howler, default, new Vec3(0f, 0f, 16f), 16f, hasLineOfSight: true);

            Assert.That(howler.CanTrigger(in outOfRangeCtx), Is.False);
            Assert.That(howler.CanTrigger(in noLosCtx), Is.False);
            Assert.That(howler.CanTrigger(in validCtx), Is.True);

            Assert.That(howler.BeginTelegraph(), Is.True);
            Assert.That(howler.Phase, Is.EqualTo(HowlerScreamPhase.Telegraphing));
            Assert.That(howler.JustStartedTelegraphThisTick, Is.True);

            howler.ExecuteAbility(1.10f);
            Assert.That(howler.JustStartedTelegraphThisTick, Is.False);
            Assert.That(howler.Phase, Is.EqualTo(HowlerScreamPhase.Telegraphing));
            Assert.That(howler.JustCompletedScreamThisTick, Is.False);

            howler.ExecuteAbility(0.10f);
            Assert.That(howler.JustCompletedScreamThisTick, Is.True);
            Assert.That(howler.Phase, Is.EqualTo(HowlerScreamPhase.Cooldown));
            Assert.That(howler.CooldownRemaining, Is.EqualTo(12.0f).Within(0.0001f));

            Assert.That(HowlerScreamAbility.IsWithinBuffRadius(new Vec3(0f, 0f, 0f), new Vec3(15f, 0f, 0f)), Is.True);
            Assert.That(HowlerScreamAbility.IsWithinBuffRadius(new Vec3(0f, 0f, 0f), new Vec3(15.1f, 0f, 0f)), Is.False);

            Assert.That(ArchetypeBleedProcEvaluator.ComputeHowlerBuffedSpeed(1.8f, hasHowlerBuff: true, isCryoSlowed: false),
                Is.EqualTo(2.25f).Within(0.0001f));
            Assert.That(ArchetypeBleedProcEvaluator.ComputeHowlerBuffedSpeed(1.8f, hasHowlerBuff: true, isCryoSlowed: true),
                Is.EqualTo(1.125f).Within(0.0001f));

            howler.ExecuteAbility(12.0f);
            Assert.That(howler.Phase, Is.EqualTo(HowlerScreamPhase.Ready));
            Assert.That(howler.JustCompletedScreamThisTick, Is.False);
        }

        [Test]
        public void S015_HowlerHeadshotInterruptAt11s_CancelsScream_AndNeverAppliesBuff()
        {
            var howler = new HowlerScreamAbility();
            Assert.That(howler.BeginTelegraph(), Is.True);

            howler.ExecuteAbility(1.10f);
            Assert.That(howler.IsTelegraphing, Is.True);
            Assert.That(howler.JustCompletedScreamThisTick, Is.False);

            howler.OnHeadshotInterrupt();
            Assert.That(howler.WasInterruptedThisTick, Is.True);
            Assert.That(howler.JustCompletedScreamThisTick, Is.False);
            Assert.That(howler.Phase, Is.EqualTo(HowlerScreamPhase.Cooldown));
            Assert.That(howler.CooldownRemaining, Is.EqualTo(12.0f).Within(0.0001f));

            // Ticking further never triggers buff completion
            howler.ExecuteAbility(0.50f);
            Assert.That(howler.WasInterruptedThisTick, Is.False);
            Assert.That(howler.JustCompletedScreamThisTick, Is.False);
            Assert.That(howler.Phase, Is.EqualTo(HowlerScreamPhase.Cooldown));
        }

        [Test]
        public void S015_ArmoredRiotArmorState_MitigatesTorso60Pct_AndBypassedByArmorShredFor6s()
        {
            var armor = new ArmoredRiotArmorState();
            Assert.That(armor.IsArmorShredded, Is.False);

            // Standard ammo on Torso / ArmorVest -> 60% mitigation (0.40x)
            Assert.That(armor.IsTorsoHitMitigated(HitZoneKind.Torso, AmmoModType.None), Is.True);
            Assert.That(armor.IsTorsoHitMitigated(HitZoneKind.ArmorVest, AmmoModType.Incendiary), Is.True);
            float torsoMult = armor.EvaluateZoneDamageMultiplier(HitZoneKind.Torso, AmmoModType.None, out bool mit1, out bool shred1);
            Assert.That(torsoMult, Is.EqualTo(0.40f).Within(0.0001f));
            Assert.That(mit1, Is.True);
            Assert.That(shred1, Is.False);

            // Head & Legs bypass vest without shredding
            Assert.That(armor.IsTorsoHitMitigated(HitZoneKind.Head, AmmoModType.None), Is.False);
            Assert.That(armor.EvaluateZoneDamageMultiplier(HitZoneKind.Head, AmmoModType.None, out bool mitHead, out bool shredHead),
                Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(mitHead, Is.False);
            Assert.That(shredHead, Is.False);
            Assert.That(armor.EvaluateZoneDamageMultiplier(HitZoneKind.LeftLeg, AmmoModType.None, out bool mitLeg, out _),
                Is.EqualTo(0.80f).Within(0.0001f));
            Assert.That(mitLeg, Is.False);

            // ArmorShred ammo bypasses immediately AND opens 6.0s shred window for follow-up regular shots
            float shredShotMult = armor.EvaluateZoneDamageMultiplier(HitZoneKind.Torso, AmmoModType.ArmorShred, out bool mit2, out bool shred2);
            Assert.That(shredShotMult, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(mit2, Is.False);
            Assert.That(shred2, Is.True);
            Assert.That(armor.IsArmorShredded, Is.True);
            Assert.That(armor.ArmorShredRemainingSeconds, Is.EqualTo(6.0f).Within(0.0001f));

            armor.Tick(3.0f);
            Assert.That(armor.IsArmorShredded, Is.True);
            float followUpMult = armor.EvaluateZoneDamageMultiplier(HitZoneKind.Torso, AmmoModType.None, out bool mit3, out bool shred3);
            Assert.That(followUpMult, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(mit3, Is.False);
            Assert.That(shred3, Is.False);

            // Expire remaining 3.0s -> mitigation returns
            armor.Tick(3.0f);
            Assert.That(armor.IsArmorShredded, Is.False);
            float postExpireMult = armor.EvaluateZoneDamageMultiplier(HitZoneKind.Torso, AmmoModType.None, out bool mit4, out _);
            Assert.That(postExpireMult, Is.EqualTo(0.40f).Within(0.0001f));
            Assert.That(mit4, Is.True);
        }

        [Test]
        public void S015_StalkerAmbush_FlanksAt55Degrees_AuditoryMemory8s_AndReloadAmbush115x()
        {
            var evenStalker = new StalkerAmbushAbility();
            evenStalker.Configure(entityId: 10);
            var oddStalker = new StalkerAmbushAbility();
            oddStalker.Configure(entityId: 11);

            Assert.That(evenStalker.FlankSign, Is.EqualTo(1));
            Assert.That(oddStalker.FlankSign, Is.EqualTo(-1));

            var playerPos = new Vec3(0f, 0f, 0f);
            var playerFwd = new Vec3(0f, 0f, 1f);
            var stalkerPos = new Vec3(0f, 0f, 12f);

            Vec3 wpRight = evenStalker.ComputeFlankWaypoint(stalkerPos, playerPos, playerFwd);
            Vec3 wpLeft = oddStalker.ComputeFlankWaypoint(stalkerPos, playerPos, playerFwd);

            // Symmetric lateral flank at 55 deg around Y
            Assert.That(wpRight.X, Is.EqualTo(-wpLeft.X).Within(0.001f));
            Assert.That(wpRight.Z, Is.EqualTo(wpLeft.Z).Within(0.001f));
            Vec3 dirToSelf = (stalkerPos - playerPos).Normalized();
            Vec3 dirToWp = (wpRight - playerPos).Normalized();
            float cosAngle = Vec3.Dot(dirToSelf, dirToWp);
            float expectedCos55 = (float)Math.Cos(55.0 * Math.PI / 180.0);
            Assert.That(cosAngle, Is.EqualTo(expectedCos55).Within(0.001f));

            // Close range <= 2.5m returns playerPos directly
            Vec3 lungeTarget = evenStalker.ComputeFlankWaypoint(new Vec3(1f, 0f, 1.5f), playerPos, playerFwd);
            Assert.That(lungeTarget, Is.EqualTo(playerPos));

            // Gunfire auditory stimulus sets 8s memory without triggering reload ambush
            evenStalker.NotifyAuditoryStimulus(new Vec3(4f, 0f, 2f), isReload: false);
            Assert.That(evenStalker.HasAuditoryTarget, Is.True);
            Assert.That(evenStalker.IsAmbushActive, Is.False);
            Assert.That(evenStalker.CurrentSpeedMultiplier, Is.EqualTo(1.0f).Within(0.0001f));

            evenStalker.ExecuteAbility(7.9f);
            Assert.That(evenStalker.HasAuditoryTarget, Is.True);
            evenStalker.ExecuteAbility(0.1f);
            Assert.That(evenStalker.HasAuditoryTarget, Is.False);

            // Reload auditory stimulus triggers 4s ambush at 1.15x speed
            evenStalker.NotifyAuditoryStimulus(new Vec3(2f, 0f, 2f), isReload: true);
            Assert.That(evenStalker.IsAmbushActive, Is.True);
            Assert.That(evenStalker.CurrentSpeedMultiplier, Is.EqualTo(1.15f).Within(0.0001f));

            evenStalker.ExecuteAbility(4.0f);
            Assert.That(evenStalker.IsAmbushActive, Is.False);
            Assert.That(evenStalker.CurrentSpeedMultiplier, Is.EqualTo(1.0f).Within(0.0001f));
        }

        [Test]
        public void S015_StalkerFlashlightGlint_ReactsInside28mAndMinDot078()
        {
            var stalker = new StalkerAmbushAbility();
            var origin = new Vec3(0f, 1.6f, 0f);
            var forward = new Vec3(0f, 0f, 1f);

            // Flashlight off -> 0
            Assert.That(stalker.EvaluateFlashlightGlint(new Vec3(0f, 1.4f, 10f), origin, forward, false), Is.EqualTo(0f));

            // Dead center at 10m -> strong glint
            float centerGlint = stalker.EvaluateFlashlightGlint(new Vec3(0f, 1.6f, 10f), origin, forward, true);
            Assert.That(centerGlint, Is.GreaterThan(0.5f));
            Assert.That(centerGlint, Is.LessThanOrEqualTo(1.0f));

            // Out of range (> 28m) -> 0
            Assert.That(stalker.EvaluateFlashlightGlint(new Vec3(0f, 1.6f, 28.5f), origin, forward, true), Is.EqualTo(0f));

            // Outside cone (45 deg -> dot ~ 0.707 < 0.78) -> 0
            Assert.That(stalker.EvaluateFlashlightGlint(new Vec3(10f, 1.6f, 10f), origin, forward, true), Is.EqualTo(0f));

            // Inside cone (35 deg -> dot ~ 0.819 >= 0.78) at 15m -> > 0
            float angle35Rad = (float)(35.0 * Math.PI / 180.0);
            var edgePos = new Vec3((float)Math.Sin(angle35Rad) * 15f, 1.6f, (float)Math.Cos(angle35Rad) * 15f);
            Assert.That(stalker.EvaluateFlashlightGlint(edgePos, origin, forward, true), Is.GreaterThan(0f));
        }

        [Test]
        public void S015_SignalHuskBoss_ChargeTelegraph11s_WallSlamStun25s_AndCooldown85s()
        {
            var boss = new SignalHuskBossAbility();
            var tooCloseCtx = new ZombieContext(99, ZombieArchetype.SignalHusk, default, new Vec3(0f, 0f, 4.0f), 4.0f);
            var tooFarCtx = new ZombieContext(99, ZombieArchetype.SignalHusk, default, new Vec3(0f, 0f, 19.0f), 19.0f);
            var chargeCtx = new ZombieContext(99, ZombieArchetype.SignalHusk, default, new Vec3(0f, 0f, 12.0f), 12.0f);

            Assert.That(boss.CanTriggerCharge(in tooCloseCtx), Is.False);
            Assert.That(boss.CanTriggerCharge(in tooFarCtx), Is.False);
            Assert.That(boss.CanTriggerCharge(in chargeCtx), Is.True);

            Assert.That(boss.BeginChargeTelegraph(new Vec3(0f, 0f, 12f)), Is.True);
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.ChargeTelegraph));
            Assert.That(boss.GetCurrentMoveSpeed(3.5f), Is.EqualTo(0f));

            boss.ExecuteAbility(1.0f);
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.ChargeTelegraph));
            boss.ExecuteAbility(0.10f);
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.Charging));
            Assert.That(boss.JustStartedChargeThisTick, Is.True);
            Assert.That(boss.GetCurrentMoveSpeed(3.5f), Is.EqualTo(7.0f).Within(0.0001f));

            boss.NotifyWallCollision();
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.WallSlamStunned));
            Assert.That(boss.IsStunnedOrStaggered, Is.True);
            Assert.That(boss.JustWallSlammedThisTick, Is.True);
            Assert.That(boss.PhaseTimerRemainingSeconds, Is.EqualTo(2.50f).Within(0.0001f));
            Assert.That(boss.ChargeCooldownRemaining, Is.EqualTo(8.5f).Within(0.0001f));
            Assert.That(boss.GetCurrentMoveSpeed(3.5f), Is.EqualTo(0f));

            boss.ExecuteAbility(2.50f);
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.Chasing));
            Assert.That(boss.IsStunnedOrStaggered, Is.False);
            Assert.That(boss.GetCurrentMoveSpeed(3.5f), Is.EqualTo(3.5f).Within(0.0001f));
        }

        [Test]
        public void S015_SignalHuskBoss_Shockwave45m_AndNoduleBreakStaggersFor20s()
        {
            var boss = new SignalHuskBossAbility();
            var meleeCtx = new ZombieContext(100, ZombieArchetype.SignalHusk, default, new Vec3(0f, 0f, 4.0f), 4.0f);
            Assert.That(boss.CanTriggerShockwave(in meleeCtx), Is.True);
            Assert.That(SignalHuskBossAbility.IsWithinShockwaveRadius(default, new Vec3(4.5f, 0f, 0f)), Is.True);
            Assert.That(SignalHuskBossAbility.IsWithinShockwaveRadius(default, new Vec3(4.6f, 0f, 0f)), Is.False);

            Assert.That(boss.BeginShockwaveWindup(), Is.True);
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.ShockwaveWindup));
            boss.ExecuteAbility(SignalHuskBossAbility.ShockwaveWindupSeconds);
            Assert.That(boss.JustTriggeredShockwaveThisTick, Is.True);
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.Chasing));
            Assert.That(boss.ShockwaveCooldownRemaining, Is.EqualTo(6.5f).Within(0.0001f));

            // Charge interrupted by Back Nodule break (headshots do not interrupt boss)
            boss.Reset();
            Assert.That(boss.BeginChargeTelegraph(new Vec3(1f, 0f, 0f)), Is.True);
            boss.ExecuteAbility(1.10f);
            Assert.That(boss.IsCharging, Is.True);

            boss.OnHeadshotInterrupt();
            Assert.That(boss.IsCharging, Is.True);

            boss.NotifyBossNoduleBroken();
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.NoduleStaggered));
            Assert.That(boss.PhaseTimerRemainingSeconds, Is.EqualTo(2.0f).Within(0.0001f));
            Assert.That(boss.ChargeCooldownRemaining, Is.EqualTo(8.5f).Within(0.0001f));

            boss.ExecuteAbility(2.0f);
            Assert.That(boss.Phase, Is.EqualTo(SignalHuskBossPhase.Chasing));
        }

        [Test]
        public void S015_ArchetypeDomainHotPaths_AllocateZeroBytesOnHeap()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var runner = new RunnerVaultAbility();
            var howler = new HowlerScreamAbility();
            var riot = new ArmoredRiotArmorState();
            var stalker = new StalkerAmbushAbility();
            stalker.Configure(4);
            var boss = new SignalHuskBossAbility();

            var runnerCtx = new ZombieContext(1, ZombieArchetype.Runner, default, new Vec3(0f, 0f, 5f), 5f, obstacleAheadVaultable: true);
            var howlerCtx = new ZombieContext(2, ZombieArchetype.Howler, default, new Vec3(0f, 0f, 10f), 10f);
            var bossCtx = new ZombieContext(3, ZombieArchetype.SignalHusk, default, new Vec3(0f, 0f, 10f), 10f);

            // Warmup JIT & isolate measurement in a NoInlining helper so Release JIT cannot hoist Assert boxing (0L) above `after`
            _ = MeasureHotPathAllocatedBytes(50, runner, howler, riot, stalker, boss, catalog, in runnerCtx, in howlerCtx, in bossCtx);
            long allocated = MeasureHotPathAllocatedBytes(400, runner, howler, riot, stalker, boss, catalog, in runnerCtx, in howlerCtx, in bossCtx);

            Assert.That(allocated, Is.EqualTo(0L));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static long MeasureHotPathAllocatedBytes(
            int iterations,
            RunnerVaultAbility runner,
            HowlerScreamAbility howler,
            ArmoredRiotArmorState riot,
            StalkerAmbushAbility stalker,
            SignalHuskBossAbility boss,
            BalanceCatalog catalog,
            in ZombieContext runnerCtx,
            in ZombieContext howlerCtx,
            in ZombieContext bossCtx)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            RunHotPathBatch(iterations, runner, howler, riot, stalker, boss, catalog, in runnerCtx, in howlerCtx, in bossCtx);
            long after = GC.GetAllocatedBytesForCurrentThread();
            return after - before;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RunHotPathBatch(
            int iterations,
            RunnerVaultAbility runner,
            HowlerScreamAbility howler,
            ArmoredRiotArmorState riot,
            StalkerAmbushAbility stalker,
            SignalHuskBossAbility boss,
            BalanceCatalog catalog,
            in ZombieContext runnerCtx,
            in ZombieContext howlerCtx,
            in ZombieContext bossCtx)
        {
            for (int i = 0; i < iterations; i++)
            {
                runner.CanTrigger(in runnerCtx);
                runner.ExecuteAbility(0.016f);
                howler.CanTrigger(in howlerCtx);
                howler.ExecuteAbility(0.016f);
                riot.EvaluateZoneDamageMultiplier(HitZoneKind.Torso, AmmoModType.None, out _, out _);
                riot.Tick(0.016f);
                stalker.ExecuteAbility(0.016f);
                stalker.ComputeFlankWaypoint(new Vec3(0f, 0f, 10f), default, new Vec3(0f, 0f, 1f));
                stalker.EvaluateFlashlightGlint(new Vec3(0f, 1.5f, 10f), new Vec3(0f, 1.5f, 0f), new Vec3(0f, 0f, 1f), true);
                boss.CanTrigger(in bossCtx);
                boss.ExecuteAbility(0.016f);
                ArchetypeBleedProcEvaluator.EvaluateBleedProc(ZombieArchetype.Stalker, catalog, 0f, (uint)i);
            }
        }

        private static void AssertSpec(
            ZombieArchetypeSpec spec,
            ZombieArchetype expectedArch,
            int firstWave,
            float hpMult,
            float speed,
            int dmg,
            float bleed,
            int sp,
            float salvageChance,
            int salvageAmt)
        {
            Assert.That(spec, Is.Not.Null);
            Assert.That(spec.Archetype, Is.EqualTo(expectedArch));
            Assert.That(spec.FirstWave, Is.EqualTo(firstWave));
            Assert.That(spec.HealthMultiplier, Is.EqualTo(hpMult).Within(0.0001f));
            Assert.That(spec.MoveSpeedMps, Is.EqualTo(speed).Within(0.0001f));
            Assert.That(spec.ContactDamage, Is.EqualTo(dmg));
            Assert.That(spec.BleedChance, Is.EqualTo(bleed).Within(0.0001f));
            Assert.That(spec.KillSignalPoints, Is.EqualTo(sp));
            Assert.That(spec.SalvageDropChance, Is.EqualTo(salvageChance).Within(0.0001f));
            Assert.That(spec.SalvageDropAmount, Is.EqualTo(salvageAmt));
        }
    }
}
