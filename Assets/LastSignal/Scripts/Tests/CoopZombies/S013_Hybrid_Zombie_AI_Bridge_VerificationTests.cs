using System;
using System.Collections.Generic;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S013_Hybrid_Zombie_AI_Bridge_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S013_BalanceCatalogChecksum_IsLocaleInvariant()
        {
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
        public void S013_CoreInvariant_WaveActiveCapNeverExceeds40()
        {
            Assert.That(WaveDirectorDomain.MaxActiveCap, Is.EqualTo(40));

            for (int playerCount = 1; playerCount <= 4; playerCount++)
            {
                var director = new WaveDirectorDomain(_catalog, playerCount);
                int computedCap = WaveDirectorDomain.CalculateActiveCap(playerCount);

                Assert.That(director.ActiveCap, Is.EqualTo(computedCap));
                Assert.That(computedCap, Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
                Assert.That(computedCap, Is.GreaterThanOrEqualTo(24));
            }

            // Fill wave active zombies to 4-player cap and confirm 41st spawn is blocked.
            var squadDirector = new WaveDirectorDomain(_catalog, playerCount: 4);
            squadDirector.StartMatch();
            // Advance to Wave 5 so total zombies > 40.
            for (int w = 1; w <= 5; w++)
            {
                squadDirector.BeginNextWave();
                if (w < 5)
                {
                    var spawnedIds = new List<int>();
                    while (squadDirector.TrySpawnNext(out int id, out _))
                        spawnedIds.Add(id);

                    while (squadDirector.RemainingTotal > 0)
                    {
                        for (int i = 0; i < spawnedIds.Count; i++)
                            squadDirector.RegisterZombieKilled(spawnedIds[i], out _);
                        spawnedIds.Clear();
                        while (squadDirector.TrySpawnNext(out int id, out _))
                            spawnedIds.Add(id);
                    }
                }
            }

            int spawnedInWave5 = 0;
            while (squadDirector.TrySpawnNext(out _, out _))
                spawnedInWave5++;

            Assert.That(spawnedInWave5, Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
            Assert.That(squadDirector.ActiveCount, Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
        }

        [Test]
        public void S013_AiTimeSliceBuckets_Distribute40ZombiesEvenlyAcross4Buckets()
        {
            var bucketCounts = new int[BalanceCatalog.AiTimeSliceBucketCount];

            for (int entityId = 1; entityId <= WaveDirectorDomain.MaxActiveCap; entityId++)
            {
                int bucket = WaveDirectorDomain.GetAiTimeSliceBucket(entityId);
                Assert.That(bucket, Is.InRange(0, BalanceCatalog.AiTimeSliceBucketCount - 1));
                bucketCounts[bucket]++;
            }

            for (int b = 0; b < BalanceCatalog.AiTimeSliceBucketCount; b++)
                Assert.That(bucketCounts[b], Is.EqualTo(10), $"Bucket {b} must hold 10 of 40 zombies.");

            int cycle = 0;
            cycle = WaveDirectorDomain.AdvanceAiTimeSliceBucket(cycle);
            Assert.That(cycle, Is.EqualTo(1));
            cycle = WaveDirectorDomain.AdvanceAiTimeSliceBucket(cycle);
            Assert.That(cycle, Is.EqualTo(2));
            cycle = WaveDirectorDomain.AdvanceAiTimeSliceBucket(cycle);
            Assert.That(cycle, Is.EqualTo(3));
            cycle = WaveDirectorDomain.AdvanceAiTimeSliceBucket(cycle);
            Assert.That(cycle, Is.EqualTo(0));
        }

        [Test]
        public void S013_BarricadeTearAndStrandedConstants_MatchBalanceSpec()
        {
            Assert.That(BalanceCatalog.BarricadeTearSecondsPerPlank, Is.EqualTo(1.80f).Within(0.0001f));
            Assert.That(BalanceCatalog.BarricadeVaultDurationSeconds, Is.EqualTo(0.65f).Within(0.0001f));
            Assert.That(BalanceCatalog.StrandedDistanceMeters, Is.EqualTo(45.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.StrandedStuckSeconds, Is.EqualTo(12.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.AiTimeSliceBucketCount, Is.EqualTo(4));
            Assert.That(BalanceCatalog.AiTimeSliceTickHz, Is.EqualTo(10.0f).Within(0.0001f));
        }

        [Test]
        public void S013_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var player = new MatchPlayerId(1);
            escrow.RegisterPlayer(player, startingSp: 500);

            var spendCmd = new CommandId(player.Slot, 1013L);
            TransactionResult firstSpend = escrow.SpendSignalPoints(spendCmd, player, 250);
            TransactionResult duplicateSpend = escrow.SpendSignalPoints(spendCmd, player, 250);

            Assert.That(firstSpend.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(firstSpend.Succeeded, Is.True);
            Assert.That(duplicateSpend.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(duplicateSpend.Succeeded, Is.False);
            Assert.That(escrow.GetPlayer(player).SignalPoints, Is.EqualTo(250));

            var killCmd = new CommandId(player.Slot, 1014L);
            TransactionResult firstAward = escrow.AwardCombatAction(killCmd, player, CombatRewardType.HeadshotKill, doubleSignalActive: false);
            TransactionResult duplicateAward = escrow.AwardCombatAction(killCmd, player, CombatRewardType.HeadshotKill, doubleSignalActive: false);

            Assert.That(firstAward.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(firstAward.SignalPointsDelta, Is.EqualTo(BalanceCatalog.HeadshotKillSpReward));
            Assert.That(duplicateAward.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(duplicateAward.SignalPointsDelta, Is.EqualTo(0));
            Assert.That(escrow.GetPlayer(player).SignalPoints, Is.EqualTo(250 + BalanceCatalog.HeadshotKillSpReward));
        }

        [Test]
        public void S013_StrandedZombieRequeue_PreservesExactRemainingHp()
        {
            var director = new WaveDirectorDomain(_catalog, playerCount: 1);
            director.StartMatch();
            director.BeginNextWave();

            Assert.That(director.TrySpawnNext(out int entityId, out QueuedZombieEntry firstSpawn), Is.True);
            float damagedHp = firstSpawn.InitialHealth * 0.37f;

            Assert.That(director.RequeueStrandedZombie(entityId, firstSpawn.Archetype, 0f), Is.False);
            Assert.That(director.RequeueStrandedZombie(99999, firstSpawn.Archetype, damagedHp), Is.False);
            Assert.That(director.RequeueStrandedZombie(entityId, firstSpawn.Archetype, damagedHp), Is.True);
            Assert.That(director.ActiveCount, Is.EqualTo(0));

            bool foundRequeued = false;
            int safety = 0;
            while (director.TrySpawnNext(out int nextId, out QueuedZombieEntry nextEntry) && safety++ < 64)
            {
                if (nextId == entityId)
                {
                    foundRequeued = true;
                    Assert.That(nextEntry.RequeuedEntityId, Is.EqualTo(entityId));
                    Assert.That(nextEntry.Archetype, Is.EqualTo(firstSpawn.Archetype));
                    Assert.That(nextEntry.InitialHealth, Is.EqualTo(damagedHp).Within(0.0001f));
                    break;
                }

                director.RegisterZombieKilled(nextId, out _);
            }

            Assert.That(foundRequeued, Is.True, "Requeued stranded zombie must re-spawn with its original EntityId and exact remaining HP.");
        }

        [Test]
        public void S013_ZombieAnimState_IncludesTearBarricadeAndSpecialTelegraph_Within4Bits()
        {
            Assert.That((int)ZombieAnimState.TearBarricade, Is.EqualTo(7));
            Assert.That((int)ZombieAnimState.SpecialTelegraph, Is.EqualTo(8));

            Array values = Enum.GetValues(typeof(ZombieAnimState));
            for (int i = 0; i < values.Length; i++)
            {
                int raw = Convert.ToInt32(values.GetValue(i), CultureInfo.InvariantCulture);
                Assert.That(raw, Is.InRange(0, 15), "ZombieAnimState must fit within 4 bits (0..15) for CoopSnapshotCodec.");
            }

            var zombies = new List<ZombieReplicationState>
            {
                new ZombieReplicationState(1, ZombieArchetype.Shambler, 1.5f, 0f, -2.5f, 90f, ZombieAnimState.TearBarricade, 0, 200),
                new ZombieReplicationState(2, ZombieArchetype.Howler, -3.5f, 0f, 4.25f, 180f, ZombieAnimState.SpecialTelegraph, 1, 255)
            };

            var buffer = new byte[7 + CoopSnapshotCodec.MaxPlayers * 11 + CoopSnapshotCodec.MaxZombies * 12];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(42, Array.Empty<PlayerSnapshotState>(), zombies, buffer, out int bytesWritten);

            var decodedPlayers = new List<PlayerSnapshotState>();
            var decodedZombies = new List<ZombieReplicationState>();
            bool ok = CoopSnapshotCodec.TryDecodeSnapshotWithHealth(buffer, bytesWritten, out int decodedTick, decodedPlayers, decodedZombies);

            Assert.That(ok, Is.True);
            Assert.That(decodedTick, Is.EqualTo(42));
            Assert.That(decodedZombies.Count, Is.EqualTo(2));
            Assert.That(decodedZombies[0].AnimState, Is.EqualTo(ZombieAnimState.TearBarricade));
            Assert.That(decodedZombies[1].AnimState, Is.EqualTo(ZombieAnimState.SpecialTelegraph));
        }
    }
}
