using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopPowerUpPityPoolTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void ShuffleBag_10000Rolls_EnforcesUniform20PercentDistribution_AndNeverRepeatsConsecutively()
        {
            var pool = new CoopPowerUpDropPool(seed: 2026);
            int[] counts = new int[5];

            PowerUpType previous = default;
            bool hasPrevious = false;
            int maxConsecutiveRun = 0;
            int currentRun = 0;

            for (int i = 0; i < 10000; i++)
            {
                PowerUpType drawn = pool.ForceDrawNext();
                counts[(int)drawn]++;

                if (hasPrevious && drawn == previous)
                {
                    currentRun++;
                }
                else
                {
                    currentRun = 1;
                    previous = drawn;
                    hasPrevious = true;
                }

                if (currentRun > maxConsecutiveRun)
                    maxConsecutiveRun = currentRun;
            }

            Assert.That(maxConsecutiveRun, Is.LessThanOrEqualTo(1),
                "Anti-repeat seam guard must guarantee zero consecutive identical drops.");

            for (int i = 0; i < counts.Length; i++)
            {
                Assert.That(counts[i], Is.InRange(1900, 2100),
                    $"PowerUpType {(PowerUpType)i} count {counts[i]} outside [19.0%, 21.0%] range.");
            }
        }

        [Test]
        public void PityPool_EscalatesDropChance_EnforcesWaveCaps4And6_AndResetsWaveCounter()
        {
            var pool = new CoopPowerUpDropPool(seed: 42);

            Assert.That(CoopPowerUpDropPool.GetMaxDropsForWave(1), Is.EqualTo(4));
            Assert.That(CoopPowerUpDropPool.GetMaxDropsForWave(14), Is.EqualTo(4));
            Assert.That(CoopPowerUpDropPool.GetMaxDropsForWave(15), Is.EqualTo(6));
            Assert.That(CoopPowerUpDropPool.GetMaxDropsForWave(25), Is.EqualTo(6));
            Assert.That(pool.GetCurrentDropChance(), Is.EqualTo(0.035f).Within(0.0001f));

            // Roll until first failure/success to verify pity escalation and reset
            int wave1Drops = 0;
            bool sawEscalation = false;
            float prevChance = pool.GetCurrentDropChance();

            for (int kill = 0; kill < 500; kill++)
            {
                if (pool.TryRollDrop(currentWave: 1, out _))
                {
                    wave1Drops++;
                    Assert.That(pool.KillsSinceLastDrop, Is.EqualTo(0));
                    Assert.That(pool.GetCurrentDropChance(), Is.EqualTo(0.035f).Within(0.0001f));
                }
                else if (wave1Drops < 4)
                {
                    float nextChance = pool.GetCurrentDropChance();
                    Assert.That(nextChance, Is.EqualTo(Math.Min(1.0f, prevChance + 0.008f)).Within(0.0001f));
                    sawEscalation = true;
                }

                prevChance = pool.GetCurrentDropChance();
            }

            Assert.That(sawEscalation, Is.True);
            Assert.That(wave1Drops, Is.EqualTo(4));
            Assert.That(pool.DropsThisWave, Is.EqualTo(4));

            // Additional kills in Wave 1 must be blocked at cap 4
            for (int i = 0; i < 50; i++)
                Assert.That(pool.TryRollDrop(currentWave: 1, out _), Is.False);

            // ResetWaveCounter opens drops for Wave 15 with cap 6
            pool.ResetWaveCounter();
            Assert.That(pool.DropsThisWave, Is.EqualTo(0));

            int wave15Drops = 0;
            for (int kill = 0; kill < 1000; kill++)
            {
                if (pool.TryRollDrop(currentWave: 15, out _))
                    wave15Drops++;
            }

            Assert.That(wave15Drops, Is.EqualTo(6));
            Assert.That(pool.DropsThisWave, Is.EqualTo(6));

            pool.ResetAll(seed: 123);
            Assert.That(pool.KillsSinceLastDrop, Is.EqualTo(0));
            Assert.That(pool.DropsThisWave, Is.EqualTo(0));
            Assert.That(pool.HasLastDropped, Is.False);
        }

        [Test]
        public void ActivePowerUpState_TracksTimedBuffs_RefreshesWithoutStacking_ExpiresAndBlinksFinal5Seconds()
        {
            Assert.That(CoopActivePowerUpState.GetDefaultDurationSeconds(PowerUpType.DoubleSignal), Is.EqualTo(30.0f));
            Assert.That(CoopActivePowerUpState.GetDefaultDurationSeconds(PowerUpType.InstaDismember), Is.EqualTo(20.0f));
            Assert.That(CoopActivePowerUpState.GetDefaultDurationSeconds(PowerUpType.PowerSurge), Is.EqualTo(20.0f));
            Assert.That(CoopActivePowerUpState.GetDefaultDurationSeconds(PowerUpType.MaxAmmo), Is.EqualTo(0f));
            Assert.That(CoopActivePowerUpState.GetDefaultDurationSeconds(PowerUpType.Carpenter), Is.EqualTo(0f));
            Assert.That(CoopActivePowerUpState.IsTimedBuff(PowerUpType.DoubleSignal), Is.True);
            Assert.That(CoopActivePowerUpState.IsTimedBuff(PowerUpType.MaxAmmo), Is.False);
            Assert.That(CoopActivePowerUpState.IsTimedBuff(PowerUpType.Carpenter), Is.False);

            var state = new CoopActivePowerUpState();
            state.Activate(PowerUpType.MaxAmmo, 100.0);
            state.Activate(PowerUpType.Carpenter, 100.0);
            Assert.That(state.IsActive(PowerUpType.MaxAmmo, 100.0), Is.False);
            Assert.That(state.IsActive(PowerUpType.Carpenter, 100.0), Is.False);

            // DoubleSignal 30s
            state.Activate(PowerUpType.DoubleSignal, 100.0);
            Assert.That(state.IsActive(PowerUpType.DoubleSignal, 100.0), Is.True);
            Assert.That(state.GetRemainingSeconds(PowerUpType.DoubleSignal, 100.0), Is.EqualTo(30.0f).Within(0.001f));
            Assert.That(state.IsHudBlinking(PowerUpType.DoubleSignal, 124.0), Is.False);
            Assert.That(state.IsHudBlinking(PowerUpType.DoubleSignal, 125.0), Is.True);

            // Refresh resets end-time cleanly to +30s without stacking
            state.Activate(PowerUpType.DoubleSignal, 126.0);
            Assert.That(state.GetRemainingSeconds(PowerUpType.DoubleSignal, 126.0), Is.EqualTo(30.0f).Within(0.001f));
            Assert.That(state.IsHudBlinking(PowerUpType.DoubleSignal, 126.0), Is.False);

            // InstaDismember 20s & PowerSurge 20s
            state.Activate(PowerUpType.InstaDismember, 126.0);
            state.Activate(PowerUpType.PowerSurge, 126.0);
            Assert.That(state.GetRemainingSeconds(PowerUpType.InstaDismember, 126.0), Is.EqualTo(20.0f).Within(0.001f));
            Assert.That(state.GetRemainingSeconds(PowerUpType.PowerSurge, 126.0), Is.EqualTo(20.0f).Within(0.001f));

            int expiredCount = 0;
            PowerUpType lastExpired = default;
            state.Tick(146.0, t =>
            {
                expiredCount++;
                lastExpired = t;
            });

            Assert.That(expiredCount, Is.EqualTo(2));
            Assert.That(state.IsActive(PowerUpType.InstaDismember, 146.0), Is.False);
            Assert.That(state.IsActive(PowerUpType.PowerSurge, 146.0), Is.False);
            Assert.That(state.IsActive(PowerUpType.DoubleSignal, 146.0), Is.True);
            Assert.That(lastExpired == PowerUpType.InstaDismember || lastExpired == PowerUpType.PowerSurge, Is.True);

            state.Tick(156.0, t =>
            {
                expiredCount++;
                lastExpired = t;
            });
            Assert.That(expiredCount, Is.EqualTo(3));
            Assert.That(lastExpired, Is.EqualTo(PowerUpType.DoubleSignal));
            Assert.That(state.IsActive(PowerUpType.DoubleSignal, 156.0), Is.False);

            state.Activate(PowerUpType.PowerSurge, 200.0);
            state.ClearAll();
            Assert.That(state.IsActive(PowerUpType.PowerSurge, 200.0), Is.False);
        }

        [Test]
        public void SupplyBox_StateMachine_CycleClaimSinkDisconnectRelocation_AndWonderWeight()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 20000);
            escrow.RegisterPlayer(p2, startingSp: 20000);

            var loadout1 = new CoopWeaponLoadout(_catalog);
            var loadout2 = new CoopWeaponLoadout(_catalog);
            var box = new CoopSupplyBoxService(_catalog, escrow, seed: 77);
            box.ConfigureAnchors(totalAnchorCount: 4, initialAnchorIndex: 0);

            Assert.That(box.RelocateThreshold, Is.InRange(5, 8));
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Idle));

            // 1. Begin roll -> 3.5s cycle -> 8.0s claim -> claim equips weapon
            SupplyBoxBeginRollResult roll1 = box.TryBeginRoll(new CommandId(1, 1), p1, loadout1, unlockedAnchorCount: 3);
            Assert.That(roll1.Succeeded, Is.True);
            Assert.That(roll1.TriggeredRelocation, Is.False);
            Assert.That(roll1.SignalPointsCharged, Is.EqualTo(950));
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Rolling));
            Assert.That(box.StateRemainingSeconds, Is.EqualTo(3.50f).Within(0.001f));
            Assert.That(box.LockedRollerId, Is.EqualTo(p1));
            Assert.That(box.HasLockedRoller, Is.True);

            // Concurrent roll rejected
            SupplyBoxBeginRollResult concurrent = box.TryBeginRoll(new CommandId(2, 1), p2, loadout2, unlockedAnchorCount: 3);
            Assert.That(concurrent.Status, Is.EqualTo(TransactionStatus.InvalidState));
            Assert.That(escrow.GetPlayer(p2).SignalPoints, Is.EqualTo(20000));

            box.Tick(2.0f, out SupplyBoxTickEvent evMid);
            Assert.That(evMid, Is.EqualTo(SupplyBoxTickEvent.None));
            box.Tick(1.5f, out SupplyBoxTickEvent evClaimable);
            Assert.That(evClaimable, Is.EqualTo(SupplyBoxTickEvent.BecameClaimable));
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Claimable));
            Assert.That(box.StateRemainingSeconds, Is.EqualTo(8.00f).Within(0.001f));

            // Non-roller rejected
            Assert.That(box.TryClaim(p2, loadout2, out _), Is.False);
            // Roller claims successfully
            Assert.That(box.TryClaim(p1, loadout1, out WeaponSpec claimed1), Is.True);
            Assert.That(claimed1, Is.Not.Null);
            Assert.That(loadout1.OwnsWeapon(claimed1.Id), Is.True);
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Idle));
            Assert.That(box.HasLockedRoller, Is.False);

            // 2. Unclaimed sink-back after 8.0s
            SupplyBoxBeginRollResult roll2 = box.TryBeginRoll(new CommandId(2, 2), p2, loadout2, unlockedAnchorCount: 3);
            Assert.That(roll2.Succeeded, Is.True);
            box.Tick(3.5f, out _);
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Claimable));
            box.Tick(8.0f, out SupplyBoxTickEvent evExpired);
            Assert.That(evExpired, Is.EqualTo(SupplyBoxTickEvent.ClaimExpired));
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Idle));
            Assert.That(box.PendingWeapon, Is.Null);

            // 3. Disconnect releases lock
            SupplyBoxBeginRollResult roll3 = box.TryBeginRoll(new CommandId(1, 3), p1, loadout1, unlockedAnchorCount: 3);
            Assert.That(roll3.Succeeded, Is.True);
            box.OnRollerDisconnected(p1);
            Assert.That(box.HasLockedRoller, Is.False);
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Idle));

            // 4. Exhaust threshold (5..8 uses) and verify relocation with 950 SP refund & 4.0s transit
            long seq = 10;
            while (box.UsesAtCurrentAnchor < box.RelocateThreshold)
            {
                SupplyBoxBeginRollResult fillRoll = box.TryBeginRoll(new CommandId(2, ++seq), p2, loadout2, unlockedAnchorCount: 3);
                Assert.That(fillRoll.Succeeded, Is.True);
                Assert.That(fillRoll.TriggeredRelocation, Is.False);
                box.Tick(3.5f, out _);
                box.Tick(8.0f, out _);
            }

            int spBeforeReloc = escrow.GetPlayer(p2).SignalPoints;
            SupplyBoxBeginRollResult relocRoll = box.TryBeginRoll(new CommandId(2, ++seq), p2, loadout2, unlockedAnchorCount: 2);
            Assert.That(relocRoll.Succeeded, Is.True);
            Assert.That(relocRoll.TriggeredRelocation, Is.True);
            Assert.That(relocRoll.SignalPointsCharged, Is.EqualTo(950));
            Assert.That(relocRoll.SignalPointsRefunded, Is.EqualTo(950));
            Assert.That(escrow.GetPlayer(p2).SignalPoints, Is.EqualTo(spBeforeReloc),
                "Relocation trigger must refund the 950 SP roll fee.");
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Relocating));
            Assert.That(box.StateRemainingSeconds, Is.EqualTo(4.00f).Within(0.001f));

            ReadOnlySpan<int> unlockedAnchors = stackalloc int[] { 0, 2 };
            box.Tick(4.0f, unlockedAnchors, out SupplyBoxTickEvent evReloc);
            Assert.That(evReloc, Is.EqualTo(SupplyBoxTickEvent.RelocationCompleted));
            Assert.That(box.State, Is.EqualTo(SupplyBoxState.Idle));
            Assert.That(box.ActiveAnchorIndex, Is.EqualTo(2));
            Assert.That(box.UsesAtCurrentAnchor, Is.EqualTo(0));
            Assert.That(box.RelocateThreshold, Is.InRange(5, 8));

            // 5. 5,000-roll Wonder Weapon weight (~12%, [10%, 14%]) & owned-weapon exclusion
            var distEscrow = new CoopEconomyEscrow(_catalog);
            var dp = new MatchPlayerId(1);
            distEscrow.RegisterPlayer(dp, startingSp: 10_000_000);
            var distBox = new CoopSupplyBoxService(_catalog, distEscrow, seed: 2026);
            int wonderCount = 0;

            for (int i = 1; i <= 5000; i++)
            {
                var l = new CoopWeaponLoadout(_catalog);
                l.EquipOrBuyWeapon(_catalog.Weapons[new WeaponId("wpn_357_revolver")], out _);
                SupplyBoxRollResult res = distBox.TryRollBox(new CommandId(1, i), dp, l);
                Assert.That(res.Succeeded, Is.True);
                Assert.That(res.AwardedWeapon.Id.Value, Is.Not.EqualTo("wpn_m9_9mm"));
                Assert.That(res.AwardedWeapon.Id.Value, Is.Not.EqualTo("wpn_357_revolver"));
                if (res.AwardedWeapon.IsWonderWeapon)
                    wonderCount++;
            }

            Assert.That(wonderCount, Is.InRange(500, 700),
                $"5,000-roll Wonder Weapon count {wonderCount} outside [10%, 14%] band.");

            // Owned Wonder Weapon excluded
            for (int i = 5001; i <= 5200; i++)
            {
                var l = new CoopWeaponLoadout(_catalog);
                l.EquipOrBuyWeapon(_catalog.Weapons[new WeaponId("wpn_arc_disruptor")], out _);
                SupplyBoxRollResult res = distBox.TryRollBox(new CommandId(1, i), dp, l);
                Assert.That(res.Succeeded, Is.True);
                Assert.That(res.AwardedWeapon.IsWonderWeapon, Is.False);
            }
        }

        [Test]
        public void SpawnEligibilityEvaluator_EnforcesInteriorNavMeshAndClampBounds()
        {
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, 0f, true, true), Is.True);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, 2.50f, true, true), Is.True);

            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(false, true, 1.0f, true, true), Is.False);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, false, 1.0f, true, true), Is.False);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, -0.01f, true, true), Is.False);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, 2.51f, true, true), Is.False);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, float.NaN, true, true), Is.False);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, float.PositiveInfinity, true, true), Is.False);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, 1.0f, false, true), Is.False);
            Assert.That(PowerUpSpawnEligibilityEvaluator.CanSpawnPowerUp(true, true, 1.0f, true, false), Is.False);
        }

        [Test]
        public void EscrowAndStamina_S018Extensions_EnforceDoubleSignal_Trap_Barricades_Refund_AndPowerSurge()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(p1, startingSp: 2000);

            var sockA = new SocketId("win_a");
            var sockB = new SocketId("win_b");
            escrow.RegisterBarricade(sockA, initialPlanks: 0);
            escrow.RegisterBarricade(sockB, initialPlanks: 6);

            // DoubleSignal doubles combat, revive, Carpenter, and barricade rewards (barricade capped at 150/wave)
            Assert.That(escrow.AwardCombatAction(new CommandId(1, 1), p1, CombatRewardType.BodyKill, doubleSignalActive: true).SignalPointsDelta, Is.EqualTo(120));
            Assert.That(escrow.AwardCombatAction(new CommandId(1, 2), p1, CombatRewardType.ReviveTeammate, doubleSignalActive: true).SignalPointsDelta, Is.EqualTo(300));
            Assert.That(escrow.AwardPowerUpReward(new CommandId(1, 3), p1, BalanceCatalog.CarpenterRewardSp, doubleSignalActive: true).SignalPointsDelta, Is.EqualTo(400));

            for (int i = 0; i < 5; i++)
            {
                TransactionResult rep = escrow.RepairBarricade(new CommandId(1, 10 + i), p1, sockA, doubleSignalActive: true);
                Assert.That(rep.Succeeded, Is.True);
                Assert.That(rep.SignalPointsDelta, Is.EqualTo(30));
            }
            // 6th repair hits 150 SP wave cap -> +0 SP, plank still repaired to 6
            TransactionResult cappedRep = escrow.RepairBarricade(new CommandId(1, 15), p1, sockA, doubleSignalActive: true);
            Assert.That(cappedRep.Succeeded, Is.True);
            Assert.That(cappedRep.SignalPointsDelta, Is.EqualTo(0));
            Assert.That(escrow.GetBarricadePlanks(sockA), Is.EqualTo(6));
            Assert.That(ledger.BarricadeSpEarnedThisWave, Is.EqualTo(150));

            // RepairAllBarricadesToMax repairs damaged barricades only
            escrow.DamageBarricade(sockA);
            escrow.DamageBarricade(sockA);
            escrow.DamageBarricade(sockB);
            Assert.That(escrow.RepairAllBarricadesToMax(), Is.EqualTo(2));
            Assert.That(escrow.GetBarricadePlanks(sockA), Is.EqualTo(6));
            Assert.That(escrow.GetBarricadePlanks(sockB), Is.EqualTo(6));
            Assert.That(escrow.RepairAllBarricadesToMax(), Is.EqualTo(0));

            // Arena Trap requires PowerGridOnline, 0 SP under PowerSurge, 1000 SP normally
            Assert.That(escrow.ActivateArenaTrap(new CommandId(1, 20), p1, powerSurgeActive: false).Status, Is.EqualTo(TransactionStatus.PowerOffline));
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 21), p1).Succeeded, Is.True);

            int spBeforeTrap = ledger.SignalPoints;
            TransactionResult surgeTrap = escrow.ActivateArenaTrap(new CommandId(1, 22), p1, powerSurgeActive: true);
            Assert.That(surgeTrap.Succeeded, Is.True);
            Assert.That(surgeTrap.SignalPointsDelta, Is.EqualTo(0));
            Assert.That(ledger.SignalPoints, Is.EqualTo(spBeforeTrap));

            TransactionResult paidTrap = escrow.ActivateArenaTrap(new CommandId(1, 23), p1, powerSurgeActive: false);
            Assert.That(paidTrap.Succeeded, Is.True);
            Assert.That(paidTrap.SignalPointsDelta, Is.EqualTo(-1000));
            Assert.That(ledger.SignalPoints, Is.EqualTo(spBeforeTrap - 1000));

            // RefundSignalPoints idempotency
            TransactionResult refund1 = escrow.RefundSignalPoints(new CommandId(1, 30), p1, 950);
            TransactionResult refundDup = escrow.RefundSignalPoints(new CommandId(1, 30), p1, 950);
            Assert.That(refund1.Succeeded, Is.True);
            Assert.That(refund1.SignalPointsDelta, Is.EqualTo(950));
            Assert.That(refundDup.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(ledger.SignalPoints, Is.EqualTo(spBeforeTrap - 50));

            // CoopStaminaDomain PowerSurge +100% regen (2.0x)
            var stamina = new CoopStaminaDomain();
            stamina.Restore(20f, exhausted: true, regenDelay: 0f);
            stamina.Tick(1.0f, isSprinting: false, hasOverdrive: false, hasPowerSurge: true);
            Assert.That(stamina.CurrentStamina, Is.EqualTo(20f + 44f).Within(0.001f));
            Assert.That(stamina.IsExhausted, Is.False);
        }
    }
}
