using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class WaveDirectorDomainTests
    {
        [Test]
        public void CalculateTotalZombies_MatchesBlCzWaveCurve()
        {
            Assert.That(WaveDirectorDomain.CalculateTotalZombies(1, 1), Is.EqualTo(10));
            Assert.That(WaveDirectorDomain.CalculateTotalZombies(5, 1), Is.EqualTo(30));
            Assert.That(WaveDirectorDomain.CalculateTotalZombies(10, 1), Is.EqualTo(56));
            Assert.That(WaveDirectorDomain.CalculateTotalZombies(20, 1), Is.EqualTo(113));

            Assert.That(WaveDirectorDomain.CalculateTotalZombies(1, 4), Is.EqualTo(24));
            Assert.That(WaveDirectorDomain.CalculateTotalZombies(5, 4), Is.EqualTo(70));
            Assert.That(WaveDirectorDomain.CalculateTotalZombies(10, 4), Is.EqualTo(131));
            Assert.That(WaveDirectorDomain.CalculateTotalZombies(20, 4), Is.EqualTo(265));
        }

        [Test]
        public void CalculateActiveCap_Respects40ZombieCeiling()
        {
            Assert.That(WaveDirectorDomain.CalculateActiveCap(1), Is.EqualTo(24));
            Assert.That(WaveDirectorDomain.CalculateActiveCap(2), Is.EqualTo(28));
            Assert.That(WaveDirectorDomain.CalculateActiveCap(3), Is.EqualTo(32));
            Assert.That(WaveDirectorDomain.CalculateActiveCap(4), Is.EqualTo(36));
        }

        [Test]
        public void CalculateZombieBaseHealth_CapsAt5500InLateWaves()
        {
            Assert.That(WaveDirectorDomain.CalculateZombieBaseHealth(1), Is.EqualTo(100));
            Assert.That(WaveDirectorDomain.CalculateZombieBaseHealth(5), Is.EqualTo(280));
            Assert.That(WaveDirectorDomain.CalculateZombieBaseHealth(9), Is.EqualTo(460));
            Assert.That(WaveDirectorDomain.CalculateZombieBaseHealth(10), Is.EqualTo(511));
            Assert.That(WaveDirectorDomain.CalculateZombieBaseHealth(60), Is.EqualTo(5500));
        }

        [Test]
        public void BlackoutWave_EveryFifthWaveGrantsMaxAmmoAndSalvage()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 2);
            director.StartMatch();

            WaveClearReward? lastReward = null;
            for (int wave = 1; wave <= 5; wave++)
            {
                director.BeginNextWave();
                while (director.RemainingTotal > 0)
                {
                    if (director.TrySpawnNext(out int entityId, out _))
                    {
                        director.RegisterZombieKilled(entityId, out lastReward);
                    }
                }
            }

            Assert.That(lastReward.HasValue, Is.True);
            Assert.That(lastReward.Value.ClearedWave, Is.EqualTo(5));
            Assert.That(lastReward.Value.WasBlackoutWave, Is.True);
            Assert.That(lastReward.Value.GrantMaxAmmo, Is.True);
            Assert.That(lastReward.Value.BonusSalvagePerPlayer, Is.EqualTo(WaveDirectorDomain.BlackoutBonusSalvage));
        }

        [Test]
        public void RequeueStrandedZombie_PreservesHpAndTotalWaveBudget()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 1);
            director.StartMatch();
            director.BeginNextWave();

            int initialTotal = director.RemainingTotal;
            Assert.That(director.TrySpawnNext(out int id, out var spawned), Is.True);
            Assert.That(director.ActiveCount, Is.EqualTo(1));

            bool requeued = director.RequeueStrandedZombie(id, spawned.Archetype, remainingHp: 37.5f);
            Assert.That(requeued, Is.True);
            Assert.That(director.ActiveCount, Is.EqualTo(0));
            Assert.That(director.RemainingTotal, Is.EqualTo(initialTotal));

            // Drain queue until our requeued entity comes back out
            bool foundRequeued = false;
            for (int i = 0; i < initialTotal + 2; i++)
            {
                if (director.TrySpawnNext(out int nextId, out var nextEntry) && nextId == id)
                {
                    Assert.That(nextEntry.InitialHealth, Is.EqualTo(37.5f));
                    foundRequeued = true;
                    break;
                }
            }
            Assert.That(foundRequeued, Is.True);
        }

        [Test]
        public void ClientDisconnect_ScalesRemainingQueueWithoutSoftlock()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 4);
            director.StartMatch();
            director.BeginNextWave(); // 24 zombies for 4P

            int beforeDisconnect = director.PendingInQueue;
            director.OnPlayerDisconnected(remainingPlayers: 2);

            Assert.That(director.PlayerCount, Is.EqualTo(2));
            Assert.That(director.PendingInQueue, Is.LessThan(beforeDisconnect));
            Assert.That(director.PendingInQueue, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void ExfilSiege_RequiresWave15OrHigher()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var director = new WaveDirectorDomain(catalog, playerCount: 1);
            director.StartMatch();
            director.BeginNextWave(); // Wave 1

            Assert.That(director.CanStartExfil, Is.False);
            Assert.Throws<InvalidOperationException>(() => director.BeginExfilSiege());
        }
    }
}
