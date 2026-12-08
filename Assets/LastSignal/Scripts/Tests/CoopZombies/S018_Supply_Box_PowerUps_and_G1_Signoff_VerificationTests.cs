using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S018_Supply_Box_PowerUps_and_G1_Signoff_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S018_BalanceCatalogChecksum_IsLocaleInvariant_AndSensitiveToMutations()
        {
            // Verify canonical S018 constants
            Assert.That(BalanceCatalog.SupplyBoxWonderWeaponWeight, Is.EqualTo(0.12f));
            Assert.That(BalanceCatalog.SupplyBoxCycleDurationSeconds, Is.EqualTo(3.50f));
            Assert.That(BalanceCatalog.SupplyBoxClaimWindowSeconds, Is.EqualTo(8.00f));
            Assert.That(BalanceCatalog.SupplyBoxRelocateMinUses, Is.EqualTo(5));
            Assert.That(BalanceCatalog.SupplyBoxRelocateMaxUses, Is.EqualTo(8));
            Assert.That(BalanceCatalog.SupplyBoxRelocateTransitSeconds, Is.EqualTo(4.00f));

            Assert.That(BalanceCatalog.PowerUpBaseDropChance, Is.EqualTo(0.035f));
            Assert.That(BalanceCatalog.PowerUpPityStepPerKill, Is.EqualTo(0.008f));
            Assert.That(BalanceCatalog.PowerUpMaxDropsPerWaveBase, Is.EqualTo(4));
            Assert.That(BalanceCatalog.PowerUpMaxDropsPerWaveHigh, Is.EqualTo(6));
            Assert.That(BalanceCatalog.PowerUpHighCapStartWave, Is.EqualTo(15));
            Assert.That(BalanceCatalog.PowerUpOrbLifetimeSeconds, Is.EqualTo(30.0f));
            Assert.That(BalanceCatalog.PowerUpOrbBlinkFinalSeconds, Is.EqualTo(6.0f));
            Assert.That(BalanceCatalog.PowerUpPickupRadiusMeters, Is.EqualTo(1.35f));
            Assert.That(BalanceCatalog.PowerUpInteriorClampRadiusMeters, Is.EqualTo(2.50f));
            Assert.That(BalanceCatalog.PowerUpHudBlinkFinalSeconds, Is.EqualTo(5.0f));
            Assert.That(BalanceCatalog.DoubleSignalDurationSeconds, Is.EqualTo(30.0f));
            Assert.That(BalanceCatalog.InstaDismemberDurationSeconds, Is.EqualTo(20.0f));
            Assert.That(BalanceCatalog.InstaDismemberBossDamageMultiplier, Is.EqualTo(2.50f));
            Assert.That(BalanceCatalog.CarpenterRewardSp, Is.EqualTo(200));
            Assert.That(BalanceCatalog.PowerSurgeDurationSeconds, Is.EqualTo(20.0f));
            Assert.That(BalanceCatalog.PowerSurgeStaminaRegenMultiplier, Is.EqualTo(2.0f));

            Assert.That(BalanceCatalog.ArenaTrapCostSp, Is.EqualTo(1000));
            Assert.That(BalanceCatalog.ArenaTrapActiveSeconds, Is.EqualTo(18.0f));
            Assert.That(BalanceCatalog.ArenaTrapCooldownSeconds, Is.EqualTo(45.0f));
            Assert.That(BalanceCatalog.ArenaTrapBossStunSeconds, Is.EqualTo(2.0f));

            CultureInfo original = CultureInfo.CurrentCulture;
            CultureInfo originalUi = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
                string trHex = _catalog.ComputeChecksum().Hex;

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                string enHex = _catalog.ComputeChecksum().Hex;

                Assert.That(trHex, Is.Not.Null);
                Assert.That(trHex.Length, Is.EqualTo(64), "SHA-256 hex digest must be 64 characters.");
                Assert.That(trHex, Is.EqualTo(enHex));

                BalanceCatalog mutated = BalanceCatalog.CreateDefaultV2();
                WeaponSpec arc = mutated.Weapons[new WeaponId("wpn_arc_disruptor")];
                mutated.RegisterWeapon(new WeaponSpec(
                    arc.Id,
                    arc.DisplayName,
                    arc.BodyDamage + 5,
                    arc.HeadshotMultiplier,
                    arc.MagazineSize,
                    arc.ReserveAmmo,
                    arc.ReloadSeconds,
                    arc.WallBuyCostSp,
                    arc.IsWonderWeapon));

                Assert.That(mutated.ComputeChecksum().Hex, Is.Not.EqualTo(enHex));
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
                CultureInfo.CurrentUICulture = originalUi;
            }
        }

        [Test]
        public void S018_WaveDirector_EnforcesActiveCap40_AndSimulates1PlayerWave1To15Exfil()
        {
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap),
                "Active zombie cap must never exceed 40.");

            var director = new WaveDirectorDomain(_catalog, playerCount: 1);
            director.StartMatch(playerCount: 1);

            for (int wave = 1; wave <= 15; wave++)
            {
                director.BeginNextWave();
                Assert.That(director.CurrentWave, Is.EqualTo(wave));
                Assert.That(director.ActiveCap, Is.EqualTo(24));

                bool expectedBlackout = (wave % 5 == 0);
                Assert.That(director.IsBlackoutWave, Is.EqualTo(expectedBlackout));
                Assert.That(director.CanStartExfil, Is.EqualTo(wave >= 15));

                bool sawSignalHusk = false;
                WaveClearReward? clearReward = null;

                while (director.RemainingTotal > 0)
                {
                    if (director.TrySpawnNext(out int entityId, out QueuedZombieEntry entry))
                    {
                        Assert.That(director.ActiveCount, Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
                        if (entry.Archetype == ZombieArchetype.SignalHusk)
                            sawSignalHusk = true;

                        Assert.That(director.RegisterZombieKilled(entityId, out WaveClearReward? reward), Is.True);
                        if (reward.HasValue)
                            clearReward = reward;
                    }
                }

                if (wave == 10 || wave == 15)
                    Assert.That(sawSignalHusk, Is.True, $"Wave {wave} must spawn a SignalHusk boss.");

                Assert.That(clearReward.HasValue, Is.True, $"Wave {wave} must emit WaveClearReward.");
                Assert.That(clearReward.Value.WasBlackoutWave, Is.EqualTo(expectedBlackout));
                Assert.That(clearReward.Value.GrantMaxAmmo, Is.EqualTo(expectedBlackout));
                Assert.That(clearReward.Value.BonusSalvagePerPlayer, Is.EqualTo(expectedBlackout ? 100 : 0));
                Assert.That(director.Phase, Is.EqualTo(MatchPhase.Intermission));
            }

            Assert.That(director.CanStartExfil, Is.True);
            director.BeginExfilSiege();
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.ExfilSiege));
            director.CompleteExfil(continueEndless: false);
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.VictoryExfil));
        }

        [Test]
        public void REQ_VIS_003_WallBuyAR556_WithOverclockT2_KillsWave15ShamblerWithinTwoSeconds()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var pid = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(pid, startingSp: 20000);
            escrow.GrantSalvage(pid, 500);
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 1), pid).Succeeded, Is.True);

            WeaponSpec arSpec = _catalog.Weapons[new WeaponId("wpn_ar556_carbine")];
            Assert.That(escrow.SpendSignalPoints(new CommandId(1, 2), pid, arSpec.WallBuyCostSp).Succeeded, Is.True);

            var loadout = new CoopWeaponLoadout(_catalog);
            loadout.EquipOrBuyWeapon(arSpec, out _);

            Assert.That(escrow.PurchaseOverclockForSlot(new CommandId(1, 3), pid, loadout.ActiveSlot.OverclockTier, OverclockTier.Tier1).Succeeded, Is.True);
            loadout.SetActiveOverclockTier(OverclockTier.Tier1);
            Assert.That(escrow.PurchaseOverclockForSlot(new CommandId(1, 4), pid, loadout.ActiveSlot.OverclockTier, OverclockTier.Tier2).Succeeded, Is.True);
            loadout.SetActiveOverclockTier(OverclockTier.Tier2);

            int wave15ShamblerHp = WaveDirectorDomain.CalculateZombieBaseHealth(15);
            int bodyDamage = loadout.GetEffectiveDamage(isHeadshot: false, ledger);
            Assert.That(bodyDamage, Is.EqualTo(110)); // 44 * 2.50

            const float fireIntervalSeconds = 0.105f;
            int shotsFired = 0;
            int remainingHp = wave15ShamblerHp;
            while (remainingHp > 0)
            {
                Assert.That(loadout.TryConsumeRound(), Is.True);
                remainingHp -= bodyDamage;
                shotsFired++;
            }

            float timeToKillSeconds = (shotsFired - 1) * fireIntervalSeconds;
            Assert.That(timeToKillSeconds, Is.LessThanOrEqualTo(2.0f),
                $"AR-556 Overclock T2 TTK ({timeToKillSeconds:F3}s, {shotsFired} shots) must kill Wave 15 Shambler ({wave15ShamblerHp} HP) in <= 2.0s.");
        }

        [Test]
        public void S018_EscrowIdempotency_RejectsDuplicateCommandsAcrossSpendRefundTrapAndPowerUpRewards()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var pid = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(pid, startingSp: 5000);
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 1), pid).Succeeded, Is.True); // 3500 SP

            var spendCmd = new CommandId(1, 10);
            Assert.That(escrow.SpendSignalPoints(spendCmd, pid, 950).Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(escrow.SpendSignalPoints(spendCmd, pid, 950).Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(ledger.SignalPoints, Is.EqualTo(2550));

            var refundCmd = new CommandId(1, 11);
            Assert.That(escrow.RefundSignalPoints(refundCmd, pid, 950).Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(escrow.RefundSignalPoints(refundCmd, pid, 950).Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(ledger.SignalPoints, Is.EqualTo(3500));

            var trapCmd = new CommandId(1, 12);
            Assert.That(escrow.ActivateArenaTrap(trapCmd, pid, powerSurgeActive: false).Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(escrow.ActivateArenaTrap(trapCmd, pid, powerSurgeActive: false).Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(ledger.SignalPoints, Is.EqualTo(2500));

            var rewardCmd = new CommandId(1, 13);
            Assert.That(escrow.AwardPowerUpReward(rewardCmd, pid, BalanceCatalog.CarpenterRewardSp, doubleSignalActive: true).Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(escrow.AwardPowerUpReward(rewardCmd, pid, BalanceCatalog.CarpenterRewardSp, doubleSignalActive: true).Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(ledger.SignalPoints, Is.EqualTo(2900));
        }
    }
}
