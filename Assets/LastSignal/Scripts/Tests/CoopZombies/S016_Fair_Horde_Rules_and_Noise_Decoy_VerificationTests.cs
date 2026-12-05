using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S016_Fair_Horde_Rules_and_Noise_Decoy_VerificationTests
    {
        [Test]
        public void S016_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            Assert.That(BalanceCatalog.AttackTokenCooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(BalanceCatalog.StrandedMonitorIntervalSeconds, Is.EqualTo(2.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.StrandedMinDisplacementMeters, Is.EqualTo(0.40f).Within(0.0001f));
            Assert.That(BalanceCatalog.SpawnMinDistanceMeters, Is.EqualTo(8.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.SpawnFrustumGuardRangeMeters, Is.EqualTo(18.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.SpawnFrustumHalfAngleDegrees, Is.EqualTo(35.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.LastThreeSprintThreshold, Is.EqualTo(3));
            Assert.That(BalanceCatalog.LastThreeSprintSpeedMps, Is.EqualTo(3.6f).Within(0.0001f));
            Assert.That(BalanceCatalog.NoiseDecoySalvageCost, Is.EqualTo(75));
            Assert.That(BalanceCatalog.NoiseDecoyMaxCharges, Is.EqualTo(2));
            Assert.That(BalanceCatalog.NoiseDecoyRadiusMeters, Is.EqualTo(18.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.NoiseDecoyDurationSeconds, Is.EqualTo(6.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.NoiseDecoyDetonationDamage, Is.EqualTo(120));
            Assert.That(BalanceCatalog.NoiseDecoyDetonationRadiusMeters, Is.EqualTo(5.5f).Within(0.0001f));
            Assert.That(BalanceCatalog.NoiseDecoyNavMeshClampMeters, Is.EqualTo(3.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.NoiseDecoyAccelerateBeepFinalSeconds, Is.EqualTo(1.5f).Within(0.0001f));
            Assert.That(BalanceCatalog.DownedPlayerThreatWeight, Is.EqualTo(0.05f).Within(0.0001f));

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
        }

        [Test]
        public void S016_CoreInvariant_EnforcesRequirements()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog);
            Assert.That(director.PlayerCount, Is.EqualTo(1));

            director.StartMatch(4);
            Assert.That(director.PlayerCount, Is.EqualTo(4));
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.Intermission));
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.EqualTo(36));

            Assert.Throws<InvalidOperationException>(() => director.StartMatch(2));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveDirectorDomain(catalog).StartMatch(0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new WaveDirectorDomain(catalog).StartMatch(5));
        }

        [Test]
        public void S016_EscrowIdempotency_CraftNoiseDecoyRejectsDuplicateAndRespects75SalvageAndMax2Charges()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(p1, startingSp: 500);
            escrow.GrantSalvage(p1, 200);

            var cmd1 = new CommandId(1, 1);
            TransactionResult r1 = escrow.CraftNoiseDecoy(cmd1, p1);
            Assert.That(r1.Succeeded, Is.True);
            Assert.That(r1.SalvageDelta, Is.EqualTo(-75));
            Assert.That(ledger.Salvage, Is.EqualTo(125));
            Assert.That(ledger.NoiseDecoyCharges, Is.EqualTo(1));

            // Duplicate command replay must be ignored cleanly
            TransactionResult r1Dup = escrow.CraftNoiseDecoy(cmd1, p1);
            Assert.That(r1Dup.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(ledger.Salvage, Is.EqualTo(125));
            Assert.That(ledger.NoiseDecoyCharges, Is.EqualTo(1));

            // Second craft succeeds -> reaches MaxCharges (2), 50 Salvage remaining
            TransactionResult r2 = escrow.CraftNoiseDecoy(new CommandId(1, 2), p1);
            Assert.That(r2.Succeeded, Is.True);
            Assert.That(ledger.Salvage, Is.EqualTo(50));
            Assert.That(ledger.NoiseDecoyCharges, Is.EqualTo(2));

            // Third craft blocked by AlreadyOwned cap (2)
            TransactionResult r3 = escrow.CraftNoiseDecoy(new CommandId(1, 3), p1);
            Assert.That(r3.Status, Is.EqualTo(TransactionStatus.AlreadyOwned));
            Assert.That(ledger.Salvage, Is.EqualTo(50));

            // Consume 1 charge, now insufficient Salvage (50 < 75)
            Assert.That(escrow.TryConsumeNoiseDecoy(p1), Is.True);
            Assert.That(ledger.NoiseDecoyCharges, Is.EqualTo(1));

            TransactionResult r4 = escrow.CraftNoiseDecoy(new CommandId(1, 4), p1);
            Assert.That(r4.Status, Is.EqualTo(TransactionStatus.InsufficientFunds));
            Assert.That(ledger.Salvage, Is.EqualTo(50));
            Assert.That(ledger.NoiseDecoyCharges, Is.EqualTo(1));
        }

        [Test]
        public void S016_Escrow_NoiseDecoyConsumeAndGrant_ClampsMaxChargesAndBlocksDownedOrDeadPlayers()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            PlayerMatchLedger l1 = escrow.RegisterPlayer(p1);

            escrow.GrantNoiseDecoyCharges(p1, 5);
            Assert.That(l1.NoiseDecoyCharges, Is.EqualTo(BalanceCatalog.NoiseDecoyMaxCharges));

            escrow.GrantNoiseDecoyCharges(p1, 0);
            escrow.GrantNoiseDecoyCharges(p1, -2);
            Assert.That(l1.NoiseDecoyCharges, Is.EqualTo(BalanceCatalog.NoiseDecoyMaxCharges));

            // Downed player cannot craft or consume decoys
            escrow.GrantSalvage(p1, 150);
            Assert.That(escrow.TryConsumeNoiseDecoy(p1), Is.True);
            escrow.EnterDownedState(p1);

            Assert.That(escrow.TryConsumeNoiseDecoy(p1), Is.False);
            Assert.That(escrow.CraftNoiseDecoy(new CommandId(1, 10), p1).Status, Is.EqualTo(TransactionStatus.InvalidState));

            // Unregistered player fails cleanly
            Assert.That(escrow.TryConsumeNoiseDecoy(p2), Is.False);
            Assert.That(escrow.CraftNoiseDecoy(new CommandId(2, 1), p2).Status, Is.EqualTo(TransactionStatus.InvalidState));
        }

        [Test]
        public void S016_ZombieAttackToken_Enforces025sPerPlayerSlotCooldownAndTracksGrantedDenied()
        {
            var tokens = new ZombieAttackTokenState();
            Assert.That(tokens.CooldownSeconds, Is.EqualTo(0.25f).Within(0.0001f));

            // First attack on slot 0 at t=1.00s succeeds
            Assert.That(tokens.TryAcquireAttackToken(0, 1.00f), Is.True);
            Assert.That(tokens.GrantedCount, Is.EqualTo(1));
            Assert.That(tokens.DeniedCount, Is.EqualTo(0));

            // Simultaneous attack on slot 0 at t=1.10s is denied, cooldown remaining = 0.15s
            Assert.That(tokens.TryAcquireAttackToken(0, 1.10f), Is.False);
            Assert.That(tokens.GetCooldownRemaining(0, 1.10f), Is.EqualTo(0.15f).Within(0.0001f));
            Assert.That(tokens.GrantedCount, Is.EqualTo(1));
            Assert.That(tokens.DeniedCount, Is.EqualTo(1));

            // Independent slot 1 at t=1.10s is NOT blocked by slot 0's cooldown
            Assert.That(tokens.TryAcquireAttackToken(1, 1.10f), Is.True);
            Assert.That(tokens.GrantedCount, Is.EqualTo(2));

            // Slot 0 becomes available again at t=1.25s
            Assert.That(tokens.GetCooldownRemaining(0, 1.25f), Is.EqualTo(0f).Within(0.0001f));
            Assert.That(tokens.TryAcquireAttackToken(0, 1.25f), Is.True);
            Assert.That(tokens.GrantedCount, Is.EqualTo(3));
            Assert.That(tokens.DeniedCount, Is.EqualTo(1));
        }

        [Test]
        public void S016_ZombieAttackToken_GuardsInvalidSlotsAndNaNInfinity_AndSupportsResetPlayer()
        {
            var tokens = new ZombieAttackTokenState();

            Assert.That(tokens.TryAcquireAttackToken(-1, 1.0f), Is.False);
            Assert.That(tokens.TryAcquireAttackToken(4, 1.0f), Is.False);
            Assert.That(tokens.TryAcquireAttackToken(0, float.NaN), Is.False);
            Assert.That(tokens.TryAcquireAttackToken(0, float.PositiveInfinity), Is.False);
            Assert.That(tokens.GetCooldownRemaining(-1, 1.0f), Is.EqualTo(0f));
            Assert.That(tokens.GetCooldownRemaining(4, 1.0f), Is.EqualTo(0f));
            Assert.That(tokens.GetCooldownRemaining(0, float.NaN), Is.EqualTo(0f));
            Assert.That(tokens.GrantedCount, Is.EqualTo(0));
            Assert.That(tokens.DeniedCount, Is.EqualTo(2)); // Only valid slot 0 NaN/Infinity calls increment DeniedCount

            // Slot 2 acquires at t=5.0f then ResetPlayer(2) clears only slot 2
            Assert.That(tokens.TryAcquireAttackToken(2, 5.0f), Is.True);
            Assert.That(tokens.TryAcquireAttackToken(3, 5.0f), Is.True);
            tokens.ResetPlayer(2);
            Assert.That(tokens.GetCooldownRemaining(2, 5.05f), Is.EqualTo(0f));
            Assert.That(tokens.GetCooldownRemaining(3, 5.05f), Is.EqualTo(0.20f).Within(0.0001f));
            Assert.That(tokens.TryAcquireAttackToken(2, 5.05f), Is.True);

            tokens.Reset();
            Assert.That(tokens.GrantedCount, Is.EqualTo(0));
            Assert.That(tokens.DeniedCount, Is.EqualTo(0));
            Assert.That(tokens.GetCooldownRemaining(3, 5.05f), Is.EqualTo(0f));
        }

        [Test]
        public void S016_StrandedZombieRequeue_PreservesExact42HpAndDismemberCrawlerStateWithoutTriggeringIntermission()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 1);
            director.StartMatch();
            director.BeginNextWave(); // 10 zombies in wave 1

            // Spawn and kill 9 zombies so 1 active zombie remains and _spawnQueue is EMPTY
            int lastEntityId = 0;
            QueuedZombieEntry lastEntry = default;
            for (int i = 0; i < 10; i++)
            {
                Assert.That(director.TrySpawnNext(out int id, out QueuedZombieEntry entry), Is.True);
                if (i < 9)
                {
                    Assert.That(director.RegisterZombieKilled(id, out _), Is.True);
                }
                else
                {
                    lastEntityId = id;
                    lastEntry = entry;
                }
            }

            Assert.That(director.PendingInQueue, Is.EqualTo(0));
            Assert.That(director.ActiveCount, Is.EqualTo(1));
            Assert.That(director.RemainingTotal, Is.EqualTo(1));
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.Active));

            const byte preservedMask = 0x15; // e.g. LeftArm + LeftLeg + RightLeg bits
            bool requeued = director.RequeueStrandedZombie(
                lastEntityId,
                lastEntry.Archetype,
                remainingHp: 42f,
                dismemberMask: preservedMask,
                isCrawler: true);

            Assert.That(requeued, Is.True);
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.Active)); // Never Intermission
            Assert.That(director.ActiveCount, Is.EqualTo(0));
            Assert.That(director.PendingInQueue, Is.EqualTo(1));
            Assert.That(director.RemainingTotal, Is.EqualTo(1));

            Assert.That(director.TrySpawnNext(out int respawnedId, out QueuedZombieEntry respawned), Is.True);
            Assert.That(respawnedId, Is.EqualTo(lastEntityId));
            Assert.That(respawned.InitialHealth, Is.EqualTo(42f).Within(0.0001f));
            Assert.That(respawned.PreservedDismemberMask, Is.EqualTo(preservedMask));
            Assert.That(respawned.PreservedIsCrawler, Is.True);
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.Active));
        }

        [Test]
        public void S016_StrandedZombieEvaluator_DetectsOver45mOrStuck12sUnder040mDisplacement()
        {
            // >45m triggers requeue for both standing zombies and crawlers
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(45.1f, 5.0f, 0f, isAlive: true, isCrawler: false), Is.True);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(46.0f, 5.0f, 0f, isAlive: true, isCrawler: true), Is.True);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(45.0f, 5.0f, 0f, isAlive: true, isCrawler: false), Is.False);

            // Stuck >=12s with displacement <0.40m triggers requeue for both standing zombies and crawlers
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(12.0f, 0.39f, 12.0f, isAlive: true, isCrawler: false), Is.True);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(12.0f, 0.10f, 12.5f, isAlive: true, isCrawler: true), Is.True);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(12.0f, 0.40f, 12.0f, isAlive: true, isCrawler: false), Is.False);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(12.0f, 0.10f, 11.9f, isAlive: true, isCrawler: false), Is.False);

            // Dead or NaN never triggers requeue
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(60.0f, 0.0f, 20.0f, isAlive: false, isCrawler: false), Is.False);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(float.NaN, 0.5f, 1.0f, isAlive: true, isCrawler: false), Is.False);
        }

        [Test]
        public void S016_SpawnNodeFilterDomain_BlocksWithin8mAndInside18mForwardFrustumUnlessOccluded()
        {
            var frustum = new PlayerViewFrustum(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 1f), coneDegrees: 70.0f);

            // Within 8m: always blocked even behind player and occluded
            Assert.That(SpawnNodeFilterDomain.IsWithinMinDistance(new Vec3(0f, 0f, -8.0f), frustum.Position), Is.True);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByPlayer(new Vec3(0f, 0f, -6.0f), in frustum, hasUnobstructedLos: false), Is.True);

            // 12m directly ahead: inside 18m frustum -> blocked when LOS unobstructed, allowed when occluded
            var ahead12m = new Vec3(0f, 0f, 12.0f);
            Assert.That(SpawnNodeFilterDomain.IsWithinMinDistance(ahead12m, frustum.Position), Is.False);
            Assert.That(SpawnNodeFilterDomain.IsInsideForwardFrustum(ahead12m, in frustum), Is.True);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByPlayer(ahead12m, in frustum, hasUnobstructedLos: true), Is.True);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByPlayer(ahead12m, in frustum, hasUnobstructedLos: false), Is.False);

            // 12m behind player or outside 35deg half-angle -> not in frustum, not blocked
            var behind12m = new Vec3(0f, 0f, -12.0f);
            Assert.That(SpawnNodeFilterDomain.IsInsideForwardFrustum(behind12m, in frustum), Is.False);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByPlayer(behind12m, in frustum, hasUnobstructedLos: true), Is.False);

            var edgeOutsideCone = new Vec3(10.0f, 0f, 10.0f); // 45 deg > 35 deg half-angle, ~14.14m
            Assert.That(SpawnNodeFilterDomain.IsInsideForwardFrustum(edgeOutsideCone, in frustum), Is.False);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByPlayer(edgeOutsideCone, in frustum, hasUnobstructedLos: true), Is.False);

            // Beyond 18m directly ahead -> not in frustum guard range
            var ahead18_5m = new Vec3(0f, 0f, 18.5f);
            Assert.That(SpawnNodeFilterDomain.IsInsideForwardFrustum(ahead18_5m, in frustum), Is.False);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByPlayer(ahead18_5m, in frustum, hasUnobstructedLos: true), Is.False);
        }

        [Test]
        public void S016_SpawnNodeFilterDomain_ZoneBitMasksAreDeterministicAndNonColliding()
        {
            int courtyardBit = SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("courtyard"));
            int northBit = SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("north_yard"));
            int armoryBit = SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("east_armory"));

            Assert.That(courtyardBit, Is.EqualTo(0));
            Assert.That(northBit, Is.EqualTo(1));
            Assert.That(armoryBit, Is.EqualTo(2));

            int customBitA = SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("substation_west"));
            int customBitB = SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("substation_west"));
            Assert.That(customBitA, Is.EqualTo(customBitB));
            Assert.That(customBitA, Is.InRange(3, 30));

            int unlockedMask = SpawnNodeFilterDomain.GetZoneBitMask(new ZoneId("courtyard")) |
                               SpawnNodeFilterDomain.GetZoneBitMask(new ZoneId("east_armory"));
            Assert.That(SpawnNodeFilterDomain.IsZoneUnlocked(unlockedMask, courtyardBit), Is.True);
            Assert.That(SpawnNodeFilterDomain.IsZoneUnlocked(unlockedMask, northBit), Is.False);
            Assert.That(SpawnNodeFilterDomain.IsZoneUnlocked(unlockedMask, armoryBit), Is.True);
            Assert.That(SpawnNodeFilterDomain.IsZoneUnlocked(unlockedMask, -1), Is.False);
            Assert.That(SpawnNodeFilterDomain.IsZoneUnlocked(unlockedMask, 31), Is.False);
        }

        [Test]
        public void S016_LastThreeSprint_AcceleratesStandingZombiesTo36Mps_WhileStrictlyExemptingCrawlersAndBoss()
        {
            // Eligible: queue empty, remaining 1..3, alive, standing, non-boss
            Assert.That(LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(3, 0, ZombieArchetype.Shambler, isAlive: true, isCrawler: false), Is.True);
            Assert.That(LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(1, 0, ZombieArchetype.ArmoredRiot, isAlive: true, isCrawler: false), Is.True);

            // Ineligible when queue non-empty, >3 remaining, dead, crawler, or SignalHusk boss
            Assert.That(LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(4, 0, ZombieArchetype.Shambler, isAlive: true, isCrawler: false), Is.False);
            Assert.That(LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(2, 1, ZombieArchetype.Shambler, isAlive: true, isCrawler: false), Is.False);
            Assert.That(LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(2, 0, ZombieArchetype.Shambler, isAlive: false, isCrawler: false), Is.False);
            Assert.That(LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(2, 0, ZombieArchetype.Shambler, isAlive: true, isCrawler: true), Is.False);
            Assert.That(LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(1, 0, ZombieArchetype.SignalHusk, isAlive: true, isCrawler: false), Is.False);

            // Speed math: Shambler 1.8 -> 3.6, Runner 5.8 stays 5.8, Crawler 0.85 stays 0.85
            Assert.That(LastThreeSprintEvaluator.ComputeEffectiveBaseSpeed(1.8f, lastThreeActive: true, isCrawler: false), Is.EqualTo(3.6f).Within(0.0001f));
            Assert.That(LastThreeSprintEvaluator.ComputeEffectiveBaseSpeed(5.8f, lastThreeActive: true, isCrawler: false), Is.EqualTo(5.8f).Within(0.0001f));
            Assert.That(LastThreeSprintEvaluator.ComputeEffectiveBaseSpeed(0.85f, lastThreeActive: true, isCrawler: true), Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(LastThreeSprintEvaluator.ComputeEffectiveBaseSpeed(1.8f, lastThreeActive: false, isCrawler: false), Is.EqualTo(1.8f).Within(0.0001f));
        }

        [Test]
        public void S016_WaveDirector_IsLastThreeSprintActive_RequiresEmptyQueueAnd1To3Remaining()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 1);
            director.StartMatch();
            Assert.That(director.IsLastThreeSprintActive, Is.False);

            director.BeginNextWave(); // 10 zombies
            Assert.That(director.IsLastThreeSprintActive, Is.False);

            // Spawn and kill 7 zombies -> 3 left in queue, 0 active => still false because queue not empty
            for (int i = 0; i < 7; i++)
            {
                Assert.That(director.TrySpawnNext(out int id, out _), Is.True);
                Assert.That(director.RegisterZombieKilled(id, out _), Is.True);
            }
            Assert.That(director.RemainingTotal, Is.EqualTo(3));
            Assert.That(director.PendingInQueue, Is.EqualTo(3));
            Assert.That(director.IsLastThreeSprintActive, Is.False);

            // Spawn remaining 3 -> queue empty, 3 active => true!
            for (int i = 0; i < 3; i++)
                Assert.That(director.TrySpawnNext(out _, out _), Is.True);

            Assert.That(director.PendingInQueue, Is.EqualTo(0));
            Assert.That(director.RemainingTotal, Is.EqualTo(3));
            Assert.That(director.IsLastThreeSprintActive, Is.True);
        }

        [Test]
        public void S016_NoiseDecoyDomainState_18mRadius_6sDuration_1500msAcceleratedBeep_AndIgnoresSignalHuskBoss()
        {
            var decoy = new NoiseDecoyDomainState();
            var lurePos = new Vec3(10f, 0f, 10f);
            decoy.Activate(lurePos);

            Assert.That(decoy.IsActive, Is.True);
            Assert.That(decoy.RemainingSeconds, Is.EqualTo(6.0f).Within(0.0001f));
            Assert.That(decoy.IsAcceleratedBeepPhase, Is.False);

            // Lure & detonation radii
            Assert.That(NoiseDecoyDomainState.IsWithinLureRadius(lurePos, new Vec3(28f, 0f, 10f)), Is.True);
            Assert.That(NoiseDecoyDomainState.IsWithinLureRadius(lurePos, new Vec3(28.1f, 0f, 10f)), Is.False);
            Assert.That(NoiseDecoyDomainState.IsWithinDetonationRadius(lurePos, new Vec3(15.5f, 0f, 10f)), Is.True);
            Assert.That(NoiseDecoyDomainState.IsWithinDetonationRadius(lurePos, new Vec3(15.6f, 0f, 10f)), Is.False);

            // Archetype immunity: attracts Shambler/Runner/Howler/Riot/Stalker, ignores SignalHusk Boss
            Assert.That(NoiseDecoyDomainState.CanAttractArchetype(ZombieArchetype.Shambler), Is.True);
            Assert.That(NoiseDecoyDomainState.CanAttractArchetype(ZombieArchetype.Runner), Is.True);
            Assert.That(NoiseDecoyDomainState.CanAttractArchetype(ZombieArchetype.SignalHusk), Is.False);

            // Normal phase beep at 0.85s
            decoy.Tick(0.85f);
            Assert.That(decoy.JustEmittedBeepThisTick, Is.True);
            Assert.That(decoy.JustDetonatedThisTick, Is.False);
            Assert.That(decoy.IsAcceleratedBeepPhase, Is.False);

            // Advance to t=4.50s (Remaining = 1.50s -> accelerated beep phase starts)
            decoy.Tick(3.65f);
            Assert.That(decoy.RemainingSeconds, Is.EqualTo(1.50f).Within(0.001f));
            Assert.That(decoy.IsAcceleratedBeepPhase, Is.True);

            // Accelerated beep fires every 0.25s
            decoy.Tick(0.25f);
            Assert.That(decoy.JustEmittedBeepThisTick, Is.True);
            Assert.That(decoy.JustDetonatedThisTick, Is.False);

            // Advance remaining 1.25s -> detonates at 6.0s total
            decoy.Tick(1.25f);
            Assert.That(decoy.JustDetonatedThisTick, Is.True);
            Assert.That(decoy.IsActive, Is.False);
            Assert.That(decoy.RemainingSeconds, Is.EqualTo(0f));

            decoy.Reset();
            Assert.That(decoy.IsActive, Is.False);
            Assert.That(decoy.JustDetonatedThisTick, Is.False);
        }

        [Test]
        public void S016_FairHordeDomainHotPaths_AllocateZeroBytesOnHeap()
        {
            var attackTokens = new ZombieAttackTokenState();
            var decoy = new NoiseDecoyDomainState();
            decoy.Activate(new Vec3(5f, 0f, 5f));
            var frustum = new PlayerViewFrustum(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 1f), 70.0f);
            var nodeCandidate = new SpawnNodeCandidate(0, 1, new Vec3(12f, 0f, 12f));
            var courtyardZone = new ZoneId("courtyard");
            var customZone = new ZoneId("sector_b");
            var zombiePos = new Vec3(6f, 0f, 6f);

            var catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 1);
            director.StartMatch();
            director.BeginNextWave();
            Assert.That(director.TrySpawnNext(out int trackedEntityId, out QueuedZombieEntry trackedEntry), Is.True);

            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 500);
            var decoyCmd = new CommandId(1, 1);
            escrow.GrantNoiseDecoyCharges(p1, 1);
            Assert.That(escrow.TryConsumeNoiseDecoy(decoyCmd, p1), Is.EqualTo(TransactionStatus.Committed));
            var sock = new SocketId("win_01");
            escrow.RegisterBarricade(sock, 6);

            // Warmup JIT & isolate measurement in a NoInlining helper so Release JIT cannot hoist Assert boxing above `after`
            _ = MeasureHotPathAllocatedBytes(
                50, attackTokens, decoy, in frustum, in nodeCandidate, courtyardZone, customZone, zombiePos,
                director, ref trackedEntityId, ref trackedEntry, escrow, p1, decoyCmd, sock);
            long allocated = MeasureHotPathAllocatedBytes(
                400, attackTokens, decoy, in frustum, in nodeCandidate, courtyardZone, customZone, zombiePos,
                director, ref trackedEntityId, ref trackedEntry, escrow, p1, decoyCmd, sock);

            Assert.That(allocated, Is.EqualTo(0L));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static long MeasureHotPathAllocatedBytes(
            int iterations,
            ZombieAttackTokenState attackTokens,
            NoiseDecoyDomainState decoy,
            in PlayerViewFrustum frustum,
            in SpawnNodeCandidate candidate,
            ZoneId courtyardZone,
            ZoneId customZone,
            Vec3 zombiePos,
            WaveDirectorDomain director,
            ref int trackedEntityId,
            ref QueuedZombieEntry trackedEntry,
            CoopEconomyEscrow escrow,
            MatchPlayerId playerId,
            CommandId duplicateDecoyCmd,
            SocketId barricadeSocket)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            RunHotPathBatch(
                iterations, attackTokens, decoy, in frustum, in candidate, courtyardZone, customZone, zombiePos,
                director, ref trackedEntityId, ref trackedEntry, escrow, playerId, duplicateDecoyCmd, barricadeSocket);
            long after = GC.GetAllocatedBytesForCurrentThread();
            return after - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunHotPathBatch(
            int iterations,
            ZombieAttackTokenState attackTokens,
            NoiseDecoyDomainState decoy,
            in PlayerViewFrustum frustum,
            in SpawnNodeCandidate candidate,
            ZoneId courtyardZone,
            ZoneId customZone,
            Vec3 zombiePos,
            WaveDirectorDomain director,
            ref int trackedEntityId,
            ref QueuedZombieEntry trackedEntry,
            CoopEconomyEscrow escrow,
            MatchPlayerId playerId,
            CommandId duplicateDecoyCmd,
            SocketId barricadeSocket)
        {
            Span<PlayerViewFrustum> players = stackalloc PlayerViewFrustum[2];
            players[0] = frustum;
            players[1] = new PlayerViewFrustum(new Vec3(30f, 0f, 30f), new Vec3(0f, 0f, -1f), 70.0f);

            Span<bool> losFlags = stackalloc bool[2];
            losFlags[0] = true;
            losFlags[1] = false;

            Span<SpawnNodeCandidate> candidates = stackalloc SpawnNodeCandidate[2];
            candidates[0] = candidate;
            candidates[1] = new SpawnNodeCandidate(1, 1, new Vec3(0f, 0f, -15f));

            Span<PlayerTargetCandidate> targetCandidates = stackalloc PlayerTargetCandidate[2];
            targetCandidates[0] = new PlayerTargetCandidate(playerId, new Vec3(10f, 0f, 10f), isAlive: true, isDowned: false);
            targetCandidates[1] = new PlayerTargetCandidate(new MatchPlayerId(2), new Vec3(1f, 0f, 1f), isAlive: true, isDowned: true);

            for (int i = 0; i < iterations; i++)
            {
                float simTime = i * 0.05f;
                int slot = i & 3;
                attackTokens.TryAcquireAttackToken(slot, simTime);
                attackTokens.GetCooldownRemaining(slot, simTime);
                attackTokens.TryAcquireAttackToken(playerId, simTime);

                StrandedZombieEvaluator.ShouldRequeue(22.5f, 0.15f, 12.5f, isAlive: true, isCrawler: false);

                SpawnNodeFilterDomain.IsWithinMinDistance(candidate.Position, frustum.Position);
                SpawnNodeFilterDomain.IsInsideForwardFrustum(candidate.Position, in frustum);
                SpawnNodeFilterDomain.IsBlockedByPlayer(candidate.Position, in frustum, hasUnobstructedLos: true);
                SpawnNodeFilterDomain.IsBlockedByAnyPlayer(candidate.Position, players, losFlags);
                SpawnNodeFilterDomain.SelectFirstValidCandidateIndex(1, candidates, players, losFlags, i);
                int zBit = SpawnNodeFilterDomain.GetZoneBitIndex(courtyardZone);
                int cMask = SpawnNodeFilterDomain.GetZoneBitMask(customZone);
                SpawnNodeFilterDomain.IsZoneUnlocked(cMask | (1 << zBit), zBit);
                SpawnNodeFilterDomain.IsZoneMaskUnlocked(cMask | (1 << zBit), cMask);

                bool l3 = LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(2, 0, ZombieArchetype.Shambler, isAlive: true, isCrawler: false);
                LastThreeSprintEvaluator.ComputeEffectiveBaseSpeed(ZombieArchetype.Shambler, 1.8f, l3, isCrawler: false);
                LastThreeSprintEvaluator.ComputeFinalMoveSpeed(ZombieArchetype.Shambler, 1.8f, l3, isCrawler: false, isCryoSlowed: true, howlerSpeedMultiplier: 1.25f);

                decoy.Tick(0.016f);
                if (!decoy.IsActive)
                    decoy.Activate(candidate.Position);
                NoiseDecoyDomainState.CanAttractArchetype(ZombieArchetype.Shambler);
                NoiseDecoyDomainState.IsWithinLureRadius(decoy.LurePosition, zombiePos);
                NoiseDecoyDomainState.IsWithinDetonationRadius(decoy.LurePosition, zombiePos);

                DownedPlayerThreatEvaluator.SelectBestTargetIndex(zombiePos, targetCandidates);

                director.RequeueStrandedZombie(trackedEntityId, trackedEntry.Archetype, 40f, 0, false, 0);
                director.TrySpawnNext(out trackedEntityId, out trackedEntry);
                _ = director.IsLastThreeSprintActive;
                _ = WaveDirectorDomain.GetAiTimeSliceBucket(trackedEntityId);

                escrow.GrantNoiseDecoyCharges(playerId, 1);
                escrow.RefillLivingSquadTacticalCharges(1);
                escrow.TryConsumeNoiseDecoy(playerId);
                escrow.TryConsumeNoiseDecoy(duplicateDecoyCmd, playerId);
                escrow.DamageBarricade(barricadeSocket);
                escrow.GetBarricadePlanks(barricadeSocket);
            }
        }

        [Test]
        public void S016_ZombieAttackToken_HandlesIeee754BoundaryAndClockRollbackAndMatchPlayerId()
        {
            var tokens = new ZombieAttackTokenState();

            // IEEE-754 boundary: 0.10f -> 0.35f -> 0.60f -> 10.10f -> 10.35f
            Assert.That(tokens.TryAcquireAttackToken(0, 0.10f), Is.True);
            Assert.That(tokens.GetCooldownRemaining(0, 0.35f), Is.EqualTo(0f));
            Assert.That(tokens.TryAcquireAttackToken(0, 0.35f), Is.True);
            Assert.That(tokens.GetCooldownRemaining(0, 0.60f), Is.EqualTo(0f));
            Assert.That(tokens.TryAcquireAttackToken(0, 0.60f), Is.True);

            Assert.That(tokens.TryAcquireAttackToken(1, 10.10f), Is.True);
            Assert.That(tokens.GetCooldownRemaining(1, 10.35f), Is.EqualTo(0f));
            Assert.That(tokens.TryAcquireAttackToken(1, 10.35f), Is.True);

            // Clock rollback/wrap grants immediately and re-anchors timestamp
            Assert.That(tokens.TryAcquireAttackToken(0, 10.0f), Is.True);
            Assert.That(tokens.GetCooldownRemaining(0, 0.2f), Is.EqualTo(0f));
            Assert.That(tokens.TryAcquireAttackToken(0, 0.5f), Is.True);
            Assert.That(tokens.GetCooldownRemaining(0, 0.5f), Is.EqualTo(0.25f).Within(0.0001f));
            Assert.That(tokens.TryAcquireAttackToken(0, 0.6f), Is.False);

            // 1-based MatchPlayerId overloads + default(MatchPlayerId) guard
            var p4 = new MatchPlayerId(4);
            Assert.That(tokens.TryAcquireAttackToken(p4, 2.00f), Is.True);
            Assert.That(tokens.TryAcquireAttackToken(p4, 2.10f), Is.False);
            Assert.That(tokens.GetCooldownRemaining(p4, 2.10f), Is.EqualTo(0.15f).Within(0.0001f));
            tokens.ResetPlayer(p4);
            Assert.That(tokens.GetCooldownRemaining(p4, 2.10f), Is.EqualTo(0f));
            Assert.That(tokens.TryAcquireAttackToken(p4, 2.10f), Is.True);

            Assert.That(tokens.TryAcquireAttackToken(default(MatchPlayerId), 3.0f), Is.False);
            Assert.That(tokens.GetCooldownRemaining(default(MatchPlayerId), 3.0f), Is.EqualTo(0f));
            tokens.ResetPlayer(default(MatchPlayerId));
        }

        [Test]
        public void S016_ZombieAttackToken_TwentyZombieTwoSecondBurstCap_MaxEightHits()
        {
            var tokens = new ZombieAttackTokenState();
            int grantedHits = 0;

            // 20 zombies try to strike player slot 0 every 0.05s across [0.00s, 1.95s] (2.0s window)
            for (int tick = 0; tick < 40; tick++)
            {
                float t = tick * 0.05f;
                for (int z = 0; z < 20; z++)
                {
                    if (tokens.TryAcquireAttackToken(0, t))
                        grantedHits++;
                }
            }

            Assert.That(grantedHits, Is.EqualTo(8));
            Assert.That(tokens.GrantedCount, Is.EqualTo(8));
            Assert.That(tokens.DeniedCount, Is.EqualTo((40 * 20) - 8));
        }

        [Test]
        public void S016_WaveDirector_RequeuePriorityAndDisconnectSurvivalAndMaxHpBossNodulesPreservation()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 4);
            director.StartMatch();

            // Advance to Wave 10 where SignalHusk boss spawns at front of queue
            for (int w = 1; w <= 9; w++)
            {
                director.BeginNextWave();
                while (director.RemainingTotal > 0)
                {
                    if (director.TrySpawnNext(out int id, out _))
                        director.RegisterZombieKilled(id, out _);
                }
            }

            director.BeginNextWave(); // Wave 10, 4P -> SignalHusk + many standard zombies
            Assert.That(director.CurrentWave, Is.EqualTo(10));

            Assert.That(director.TrySpawnNext(out int bossId, out QueuedZombieEntry bossEntry), Is.True);
            Assert.That(bossEntry.Archetype, Is.EqualTo(ZombieArchetype.SignalHusk));
            float expectedBossMaxHp = bossEntry.InitialHealth;
            Assert.That(bossEntry.OriginalMaxHealth, Is.EqualTo(expectedBossMaxHp).Within(0.001f));

            // Also spawn one Shambler so _spawnQueue still has plenty of zombies left
            Assert.That(director.TrySpawnNext(out int gruntId, out QueuedZombieEntry gruntEntry), Is.True);

            // Requeue boss with damaged HP, 1 nodule broken, and an illegal isCrawler=true attempt
            Assert.That(director.RequeueStrandedZombie(
                bossId,
                ZombieArchetype.SignalHusk,
                remainingHp: 1200f,
                dismemberMask: 0,
                isCrawler: true,
                bossNodulesBroken: 1), Is.True);

            Assert.That(director.RequeuedPendingCount, Is.EqualTo(1));

            // Client disconnect trims ONLY _spawnQueue, never _requeueQueue!
            int spawnQueueBefore = director.PendingInQueue - director.RequeuedPendingCount;
            director.OnPlayerDisconnected(remainingPlayers: 1);
            int spawnQueueAfter = director.PendingInQueue - director.RequeuedPendingCount;
            Assert.That(director.RequeuedPendingCount, Is.EqualTo(1));
            Assert.That(spawnQueueAfter, Is.LessThan(spawnQueueBefore));

            // Requeued SignalHusk MUST spawn BEFORE _spawnQueue entries!
            Assert.That(director.TrySpawnNext(out int respawnedBossId, out QueuedZombieEntry respawnedBoss), Is.True);
            Assert.That(respawnedBossId, Is.EqualTo(bossId));
            Assert.That(respawnedBoss.IsRequeued, Is.True);
            Assert.That(respawnedBoss.InitialHealth, Is.EqualTo(1200f).Within(0.001f));
            Assert.That(respawnedBoss.OriginalMaxHealth, Is.EqualTo(expectedBossMaxHp).Within(0.001f));
            Assert.That(respawnedBoss.PreservedBossNodulesBroken, Is.EqualTo(1));
            Assert.That(respawnedBoss.PreservedIsCrawler, Is.False); // SignalHusk cannot become a crawler

            // Second requeue even with higher remainingHp clamps to OriginalMaxHealth and retains BossNodulesBroken=1
            Assert.That(director.RequeueStrandedZombie(
                respawnedBossId,
                ZombieArchetype.SignalHusk,
                remainingHp: expectedBossMaxHp + 5000f,
                dismemberMask: 0,
                isCrawler: false,
                bossNodulesBroken: 0), Is.True);

            Assert.That(director.TrySpawnNext(out int secondRespawnId, out QueuedZombieEntry secondRespawn), Is.True);
            Assert.That(secondRespawnId, Is.EqualTo(bossId));
            Assert.That(secondRespawn.InitialHealth, Is.EqualTo(expectedBossMaxHp).Within(0.001f));
            Assert.That(secondRespawn.OriginalMaxHealth, Is.EqualTo(expectedBossMaxHp).Within(0.001f));
            Assert.That(secondRespawn.PreservedBossNodulesBroken, Is.EqualTo(1));

            // Cleanup gruntId
            Assert.That(director.RegisterZombieKilled(gruntId, out _), Is.True);
        }

        [Test]
        public void S016_WaveDirector_IsLastThreeSprintActive_NoFlickerDuringRequeue_AndLifecycleSafety()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 1);
            director.StartMatch();
            director.BeginNextWave(); // 10 zombies

            int z1 = 0, z2 = 0;
            QueuedZombieEntry e1 = default;
            for (int i = 0; i < 10; i++)
            {
                Assert.That(director.TrySpawnNext(out int id, out QueuedZombieEntry entry), Is.True);
                if (i < 8)
                {
                    Assert.That(director.RegisterZombieKilled(id, out _), Is.True);
                }
                else if (i == 8)
                {
                    z1 = id;
                    e1 = entry;
                }
                else
                {
                    z2 = id;
                }
            }

            Assert.That(director.RemainingTotal, Is.EqualTo(2));
            Assert.That(director.IsLastThreeSprintActive, Is.True);

            // Requeue z1 into _requeueQueue -> _spawnQueue is still empty, so IsLastThreeSprintActive stays true without flicker!
            Assert.That(director.RequeueStrandedZombie(z1, e1.Archetype, 50f), Is.True);
            Assert.That(director.RequeuedPendingCount, Is.EqualTo(1));
            Assert.That(director.IsLastThreeSprintActive, Is.True);

            // TriggerSquadWipe clears both queues and active zombies, and blocks spawning/requeueing
            director.TriggerSquadWipe();
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.SquadWipe));
            Assert.That(director.PendingInQueue, Is.EqualTo(0));
            Assert.That(director.ActiveCount, Is.EqualTo(0));
            Assert.That(director.TrySpawnNext(out _, out _), Is.False);
            Assert.That(director.RequeueStrandedZombie(z2, ZombieArchetype.Shambler, 50f), Is.False);
            Assert.That(director.RegisterZombieKilled(z2, out WaveClearReward? wipeReward), Is.False);
            Assert.That(wipeReward, Is.Null);
            Assert.That(director.Phase, Is.EqualTo(MatchPhase.SquadWipe));

            // EndlessMode transition safety
            var endlessDirector = new WaveDirectorDomain(catalog, playerCount: 1);
            endlessDirector.StartMatch();
            for (int w = 1; w <= 15; w++)
            {
                endlessDirector.BeginNextWave();
                while (endlessDirector.RemainingTotal > 0)
                {
                    if (endlessDirector.TrySpawnNext(out int id, out _))
                        endlessDirector.RegisterZombieKilled(id, out _);
                }
            }
            Assert.That(endlessDirector.CanStartExfil, Is.True);
            endlessDirector.BeginExfilSiege();
            endlessDirector.CompleteExfil(continueEndless: true);
            Assert.That(endlessDirector.Phase, Is.EqualTo(MatchPhase.EndlessMode));
            endlessDirector.BeginNextWave();
            Assert.That(endlessDirector.CurrentWave, Is.EqualTo(16));
            Assert.That(endlessDirector.Phase, Is.EqualTo(MatchPhase.Spawning));
        }

        [Test]
        public void S016_StrandedZombieEvaluator_GuardsInfinityAndNegativeDisplacement_Allows300sCrawlerWithin45m()
        {
            // +Infinity distance or stuck time must NOT trigger requeue
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(float.PositiveInfinity, 5.0f, 0f, isAlive: true, isCrawler: false), Is.False);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(10.0f, 0.1f, float.PositiveInfinity, isAlive: true, isCrawler: false), Is.False);
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(10.0f, float.PositiveInfinity, 20.0f, isAlive: true, isCrawler: false), Is.False);

            // Negative displacement must NOT trigger stuck requeue
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(10.0f, -0.5f, 30.0f, isAlive: true, isCrawler: false), Is.False);

            // 300s+ stuck crawler within 45m with <0.40m displacement MUST trigger requeue
            Assert.That(StrandedZombieEvaluator.ShouldRequeue(20.0f, 0.15f, 305.0f, isAlive: true, isCrawler: true), Is.True);
        }

        [Test]
        public void S016_SpawnNodeFilterDomain_MultiPlayerAndDefaultStructsAndZoneMap()
        {
            // default(PlayerViewFrustum) has zero Forward -> must NOT block 360 degrees via frustum
            PlayerViewFrustum defaultFrustum = default;
            var node12m = new Vec3(0f, 0f, 12f);
            Assert.That(SpawnNodeFilterDomain.IsInsideForwardFrustum(node12m, in defaultFrustum), Is.False);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByPlayer(node12m, in defaultFrustum, hasUnobstructedLos: true), Is.False);

            // default(ZoneId) returns -1 bit index and 0 mask
            ZoneId defaultZone = default;
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(defaultZone), Is.EqualTo(-1));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitMask(defaultZone), Is.EqualTo(0));
            Assert.That(SpawnNodeFilterDomain.IsZoneMaskUnlocked(int.MaxValue, 0), Is.False);

            // Collision-free 0..7 map + 8..30 fallback
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("courtyard")), Is.EqualTo(0));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("north_yard")), Is.EqualTo(1));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("east_armory")), Is.EqualTo(2));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("west_garage")), Is.EqualTo(3));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("radio_tower")), Is.EqualTo(4));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("basement")), Is.EqualTo(5));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("roof")), Is.EqualTo(6));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("tunnel")), Is.EqualTo(7));
            Assert.That(SpawnNodeFilterDomain.GetZoneBitIndex(new ZoneId("custom_bunker_x")), Is.InRange(8, 30));

            // 0..4 players multi-frustum filter
            int unlockedMask = SpawnNodeFilterDomain.GetZoneBitMask(new ZoneId("courtyard")) |
                               SpawnNodeFilterDomain.GetZoneBitMask(new ZoneId("north_yard"));
            int lockedMask = SpawnNodeFilterDomain.GetZoneBitMask(new ZoneId("basement"));

            Span<SpawnNodeCandidate> candidates = stackalloc SpawnNodeCandidate[4];
            candidates[0] = new SpawnNodeCandidate(0, lockedMask, new Vec3(0f, 0f, -20f));   // locked zone
            candidates[1] = new SpawnNodeCandidate(1, unlockedMask, new Vec3(0f, 0f, 5f));   // within 8m of P1
            candidates[2] = new SpawnNodeCandidate(2, unlockedMask, new Vec3(0f, 0f, 14f));  // in P1 forward frustum with LOS
            candidates[3] = new SpawnNodeCandidate(3, unlockedMask, new Vec3(0f, 0f, -15f)); // behind P1, outside 8m

            Span<bool> candidateLos = stackalloc bool[4];
            candidateLos[0] = false;
            candidateLos[1] = false;
            candidateLos[2] = true;
            candidateLos[3] = true;

            // 0 players: candidate 1 (within 8m of origin, unlocked) is valid!
            Assert.That(
                SpawnNodeFilterDomain.SelectFirstValidCandidateIndex(unlockedMask, candidates, ReadOnlySpan<PlayerViewFrustum>.Empty, candidateLos),
                Is.EqualTo(1));

            // 4 players: P1 at origin facing +Z blocks candidates 1 & 2, so candidate 3 is selected
            Span<PlayerViewFrustum> fourPlayers = stackalloc PlayerViewFrustum[4];
            fourPlayers[0] = new PlayerViewFrustum(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 1f), 70f);
            fourPlayers[1] = new PlayerViewFrustum(new Vec3(40f, 0f, 0f), new Vec3(1f, 0f, 0f), 70f);
            fourPlayers[2] = new PlayerViewFrustum(new Vec3(-40f, 0f, 0f), new Vec3(-1f, 0f, 0f), 70f);
            fourPlayers[3] = new PlayerViewFrustum(new Vec3(0f, 0f, 40f), new Vec3(0f, 0f, 1f), 70f);

            Span<bool> perPlayerLos = stackalloc bool[4];
            perPlayerLos[0] = true;
            Assert.That(SpawnNodeFilterDomain.IsBlockedByAnyPlayer(candidates[2].Position, fourPlayers, perPlayerLos), Is.True);
            Assert.That(SpawnNodeFilterDomain.IsBlockedByAnyPlayer(candidates[3].Position, fourPlayers, perPlayerLos), Is.False);

            Assert.That(
                SpawnNodeFilterDomain.SelectFirstValidCandidateIndex(unlockedMask, candidates, fourPlayers, candidateLos, startOffset: 0),
                Is.EqualTo(3));
        }

        [Test]
        public void S016_LastThreeSprintEvaluator_ComputeFinalMoveSpeed_CryoSlowAndHowlerAndBossAndCrawler()
        {
            // Last-Three Shambler (1.8 -> 3.6) + CryoSlow (0.5x) = 1.8 m/s
            Assert.That(
                LastThreeSprintEvaluator.ComputeFinalMoveSpeed(ZombieArchetype.Shambler, 1.8f, lastThreeActive: true, isCrawler: false, isCryoSlowed: true, howlerSpeedMultiplier: 1.0f),
                Is.EqualTo(1.8f).Within(0.0001f));

            // Last-Three Shambler + Howler buff (1.25x) + CryoSlow (0.5x) = 3.6 * 1.25 * 0.5 = 2.25 m/s
            Assert.That(
                LastThreeSprintEvaluator.ComputeFinalMoveSpeed(ZombieArchetype.Shambler, 1.8f, lastThreeActive: true, isCrawler: false, isCryoSlowed: true, howlerSpeedMultiplier: 1.25f),
                Is.EqualTo(2.25f).Within(0.0001f));

            // SignalHusk boss is immune to Last-Three sprint (stays 3.5 m/s)
            Assert.That(
                LastThreeSprintEvaluator.ComputeEffectiveBaseSpeed(ZombieArchetype.SignalHusk, 3.5f, lastThreeActive: true, isCrawler: false),
                Is.EqualTo(3.5f).Within(0.0001f));

            // Crawler ignores Last-Three and Howler buff, but still receives CryoSlow
            Assert.That(
                LastThreeSprintEvaluator.ComputeFinalMoveSpeed(ZombieArchetype.Runner, 5.8f, lastThreeActive: true, isCrawler: true, isCryoSlowed: false, howlerSpeedMultiplier: 1.25f),
                Is.EqualTo(BalanceCatalog.DefaultCrawlerMoveSpeedMps).Within(0.0001f));
            Assert.That(
                LastThreeSprintEvaluator.ComputeFinalMoveSpeed(ZombieArchetype.Runner, 5.8f, lastThreeActive: true, isCrawler: true, isCryoSlowed: true, howlerSpeedMultiplier: 1.25f),
                Is.EqualTo(BalanceCatalog.DefaultCrawlerMoveSpeedMps * 0.5f).Within(0.0001f));
        }

        [Test]
        public void S016_Escrow_IdempotentConsume_RefillSquad_NegativeCostGuards_AndReset()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            var p3 = new MatchPlayerId(3);
            PlayerMatchLedger l1 = escrow.RegisterPlayer(p1, startingSp: 5000);
            PlayerMatchLedger l2 = escrow.RegisterPlayer(p2, startingSp: 2000);
            escrow.GrantNoiseDecoyCharges(p1, 1);

            // CommandId sequence <= 0 rejected cleanly
            Assert.That(escrow.CraftNoiseDecoy(default(CommandId), p1).Status, Is.EqualTo(TransactionStatus.InvalidState));
            Assert.That(escrow.TryConsumeNoiseDecoy(default(CommandId), p1), Is.EqualTo(TransactionStatus.InvalidState));

            // Idempotent consume
            var consumeCmd = new CommandId(1, 10);
            Assert.That(escrow.TryConsumeNoiseDecoy(consumeCmd, p1), Is.EqualTo(TransactionStatus.Committed));
            Assert.That(l1.NoiseDecoyCharges, Is.EqualTo(0));
            Assert.That(escrow.TryConsumeNoiseDecoy(consumeCmd, p1), Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(escrow.TryConsumeNoiseDecoy(new CommandId(1, 11), p1), Is.EqualTo(TransactionStatus.InsufficientFunds));

            // GrantNoiseDecoyCharges silently ignores missing/dead/<=0
            escrow.GrantNoiseDecoyCharges(p3, 2); // unregistered, no throw
            escrow.EnterDownedState(p2);
            escrow.TickDownedState(p2, 50f); // P2 is now dead
            Assert.That(l2.IsDead, Is.True);
            escrow.GrantNoiseDecoyCharges(p2, 2);
            Assert.That(l2.NoiseDecoyCharges, Is.EqualTo(0));

            // RefillLivingSquadTacticalCharges refills living p1 up to max 2 while skipping dead p2
            escrow.RefillLivingSquadTacticalCharges(1);
            Assert.That(l1.NoiseDecoyCharges, Is.EqualTo(1));
            Assert.That(l2.NoiseDecoyCharges, Is.EqualTo(0));
            escrow.RefillLivingSquadTacticalCharges(5);
            Assert.That(l1.NoiseDecoyCharges, Is.EqualTo(BalanceCatalog.NoiseDecoyMaxCharges));

            // Negative cost guards
            Assert.That(escrow.UnlockZoneDoor(new CommandId(1, 20), p1, new ZoneId("north_yard"), -100).Status, Is.EqualTo(TransactionStatus.InvalidState));
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 21), p1, -100).Status, Is.EqualTo(TransactionStatus.InvalidState));

            // Unlock zone, power grid, grant salvage & perks, then Reset()
            var unlockCmd = new CommandId(1, 22);
            Assert.That(escrow.UnlockZoneDoor(unlockCmd, p1, new ZoneId("north_yard"), 500).Succeeded, Is.True);
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 23), p1).Succeeded, Is.True);
            Assert.That(escrow.PurchasePerk(new CommandId(1, 24), p1, PerkType.QuickHands).Succeeded, Is.True);
            escrow.GrantSalvage(p1, 90);

            escrow.Reset();
            Assert.That(escrow.PowerGridOnline, Is.False);
            Assert.That(escrow.UnlockedZones.Count, Is.EqualTo(0));
            Assert.That(l1.SignalPoints, Is.EqualTo(500));
            Assert.That(l1.Salvage, Is.EqualTo(0));
            Assert.That(l1.ActivePerks.Count, Is.EqualTo(0));
            Assert.That(l1.NoiseDecoyCharges, Is.EqualTo(0));
            Assert.That(l2.IsDead, Is.False);
            Assert.That(l2.IsDowned, Is.False);
            // Processed commands cleared -> previous unlockCmd can execute again
            Assert.That(escrow.UnlockZoneDoor(unlockCmd, p1, new ZoneId("north_yard"), 500).Succeeded, Is.True);
        }

        [Test]
        public void S016_NoiseDecoyDomainState_DriftFree60HzAnd30HzTick_AndSanitizesNaNInfinity()
        {
            var decoy60 = new NoiseDecoyDomainState();
            decoy60.Activate(new Vec3(float.NaN, float.PositiveInfinity, 5f));
            Assert.That(decoy60.LurePosition.X, Is.EqualTo(0f));
            Assert.That(decoy60.LurePosition.Y, Is.EqualTo(0f));
            Assert.That(decoy60.LurePosition.Z, Is.EqualTo(5f));

            // Bad dt guards clear flags without advancing
            decoy60.Tick(0f);
            decoy60.Tick(-0.5f);
            decoy60.Tick(float.NaN);
            decoy60.Tick(float.PositiveInfinity);
            Assert.That(decoy60.ElapsedSeconds, Is.EqualTo(0f));
            Assert.That(decoy60.JustEmittedBeepThisTick, Is.False);
            Assert.That(decoy60.JustDetonatedThisTick, Is.False);

            int beeps60 = 0;
            int detonations60 = 0;
            for (int i = 0; i < 360; i++)
            {
                decoy60.Tick(1f / 60f);
                if (decoy60.JustEmittedBeepThisTick) beeps60++;
                if (decoy60.JustDetonatedThisTick) detonations60++;
            }

            var decoy30 = new NoiseDecoyDomainState();
            decoy30.Activate(new Vec3(0f, 0f, 5f));
            int beeps30 = 0;
            int detonations30 = 0;
            for (int i = 0; i < 180; i++)
            {
                decoy30.Tick(1f / 30f);
                if (decoy30.JustEmittedBeepThisTick) beeps30++;
                if (decoy30.JustDetonatedThisTick) detonations30++;
            }

            Assert.That(detonations60, Is.EqualTo(1));
            Assert.That(detonations30, Is.EqualTo(1));
            Assert.That(beeps60, Is.EqualTo(10));
            Assert.That(beeps30, Is.EqualTo(10));
        }

        [Test]
        public void S016_DownedPlayerThreatEvaluator_PrioritizesStandingOverDownedAndHandlesAllDead()
        {
            var zPos = new Vec3(0f, 0f, 0f);
            Span<PlayerTargetCandidate> players = stackalloc PlayerTargetCandidate[3];
            players[0] = new PlayerTargetCandidate(new MatchPlayerId(1), new Vec3(1f, 0f, 0f), isAlive: true, isDowned: true);   // score = 0.05 / 2 = 0.025
            players[1] = new PlayerTargetCandidate(new MatchPlayerId(2), new Vec3(10f, 0f, 0f), isAlive: true, isDowned: false); // score = 1.0 / 11 = 0.0909
            players[2] = new PlayerTargetCandidate(new MatchPlayerId(3), new Vec3(0.5f, 0f, 0f), isAlive: false, isDowned: false); // dead

            Assert.That(DownedPlayerThreatEvaluator.SelectBestTargetIndex(zPos, players), Is.EqualTo(1));

            // If standing player is dead, zombie targets downed player
            players[1] = new PlayerTargetCandidate(new MatchPlayerId(2), new Vec3(10f, 0f, 0f), isAlive: false, isDowned: false);
            Assert.That(DownedPlayerThreatEvaluator.SelectBestTargetIndex(zPos, players), Is.EqualTo(0));

            // If all dead or empty span, returns -1
            players[0] = new PlayerTargetCandidate(new MatchPlayerId(1), new Vec3(1f, 0f, 0f), isAlive: false, isDowned: false);
            Assert.That(DownedPlayerThreatEvaluator.SelectBestTargetIndex(zPos, players), Is.EqualTo(-1));
            Assert.That(DownedPlayerThreatEvaluator.SelectBestTargetIndex(zPos, ReadOnlySpan<PlayerTargetCandidate>.Empty), Is.EqualTo(-1));
        }

        [Test]
        public void S016_CoopDismembermentState_ForceCrawlerState_PreservesCrawlerWithoutLegMaskExceptBoss()
        {
            var shambler = new CoopDismembermentState(ZombieArchetype.Shambler, 100f);
            shambler.ForceCrawlerState(true);
            Assert.That(shambler.IsCrawler, Is.True);
            Assert.That(shambler.GetEffectiveMoveSpeed(1.8f, isCryoSlowed: false), Is.EqualTo(BalanceCatalog.CrawlerMoveSpeedMps).Within(0.0001f));

            var boss = new CoopDismembermentState(ZombieArchetype.SignalHusk, 850f);
            boss.ForceCrawlerState(true);
            Assert.That(boss.IsCrawler, Is.False);
        }
    }
}
