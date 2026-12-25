using System;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S041_Wonder_Weapon1_and_Balance_Pass_VerificationTests
    {
        public const string ExpectedS041BalanceChecksumHex = "8a158b5d99b212ca25129b05069b9568fe6c63c88035484b6fbaf9303096adf7";

        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S041_BalanceCatalogChecksum_Is64CharHexAndLocaleInvariant()
        {
            string baseChecksum = _catalog.ComputeChecksum().Hex;
            Assert.IsNotNull(baseChecksum);
            Assert.AreEqual(64, baseChecksum.Length, "SHA-256 hex digest must be 64 characters.");
            Assert.AreEqual(ExpectedS041BalanceChecksumHex, baseChecksum);

            CultureInfo original = Thread.CurrentThread.CurrentCulture;
            CultureInfo originalUi = Thread.CurrentThread.CurrentUICulture;
            try
            {
                string[] cultures = { "tr-TR", "en-US", "de-DE" };
                for (int i = 0; i < cultures.Length; i++)
                {
                    CultureInfo ci = CultureInfo.GetCultureInfo(cultures[i]);
                    Thread.CurrentThread.CurrentCulture = ci;
                    Thread.CurrentThread.CurrentUICulture = ci;
                    Assert.AreEqual(baseChecksum, BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex);
                }

                Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
                Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
                Assert.AreEqual(baseChecksum, BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = original;
                Thread.CurrentThread.CurrentUICulture = originalUi;
            }
        }

        [Test]
        public void S041_CoreInvariant_WaveDirectorActiveCap_NeverExceeds40()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S041_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var cmd = new CommandId(playerId.Slot, sequence: 1001L + 41);
            TransactionStatus first = escrow.SpendSignalPoints(cmd, playerId, 250).Status;
            TransactionStatus second = escrow.SpendSignalPoints(cmd, playerId, 250).Status;

            Assert.AreEqual(TransactionStatus.Committed, first);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, second, "Duplicate CommandId must never double-charge SP.");
            Assert.AreEqual(250, escrow.GetPlayer(playerId).SignalPoints);
        }

        [Test]
        public void S041_ArcDisruptorChainSolver_Chains4TargetsWithin7p5m_With1p2sStunAndFalloff()
        {
            ArcDisruptorTuning tuning = BalanceCatalog.GetArcDisruptorTuning(OverclockTier.Tier0);
            Assert.AreEqual(140f, tuning.BaseDamage, 1e-4f);
            Assert.AreEqual(4, tuning.MaxChainTargets);
            Assert.AreEqual(7.5f, tuning.ChainRadiusMeters, 1e-4f);
            Assert.AreEqual(1.2f, tuning.StunSeconds, 1e-4f);
            Assert.AreEqual(0.12f, tuning.SupplyBoxWeightRatio, 1e-5f);

            var candidates = new[]
            {
                new ArcChainCandidate(10, 0f, 0f, 0f, isAlive: true, isBoss: false),
                new ArcChainCandidate(20, 4.0f, 0f, 0f, isAlive: true, isBoss: false),
                new ArcChainCandidate(30, 8.5f, 0f, 0f, isAlive: true, isBoss: false),  // 4.5m from #20
                new ArcChainCandidate(40, 14.0f, 0f, 0f, isAlive: true, isBoss: false), // 5.5m from #30
                new ArcChainCandidate(50, 18.0f, 0f, 0f, isAlive: true, isBoss: false), // 5th zombie -> beyond T0 cap of 4
                new ArcChainCandidate(60, 50.0f, 0f, 0f, isAlive: true, isBoss: false)  // out of 7.5m range
            };

            Span<ArcChainHopResult> hops = stackalloc ArcChainHopResult[8];
            Span<int> visited = stackalloc int[8];
            int count = ArcDisruptorChainSolver.SolveChain(10, candidates, in tuning, hops, visited);

            Assert.AreEqual(4, count);
            Assert.AreEqual(0, hops[0].TargetIndex);
            Assert.AreEqual(140f, hops[0].DamageDealt, 1e-3f);
            Assert.AreEqual(1.2f, hops[0].StunDurationSec, 1e-4f);

            Assert.AreEqual(1, hops[1].TargetIndex);
            Assert.AreEqual(140f * 0.85f, hops[1].DamageDealt, 1e-2f);
            Assert.AreEqual(1.2f, hops[1].StunDurationSec, 1e-4f);

            Assert.AreEqual(2, hops[2].TargetIndex);
            Assert.AreEqual(140f * 0.85f * 0.85f, hops[2].DamageDealt, 1e-2f);

            Assert.AreEqual(3, hops[3].TargetIndex);
            Assert.AreEqual(140f * 0.85f * 0.85f * 0.85f, hops[3].DamageDealt, 1e-2f);
        }

        [Test]
        public void S041_ArcDisruptorChainSolver_GuardsEdgeCases_DeduplicatesMultiColliderAndExcludesDeadAndNaN()
        {
            ArcDisruptorTuning tuning = BalanceCatalog.GetArcDisruptorTuning(OverclockTier.Tier0);
            var candidates = new[]
            {
                // Multi-collider entries for EntityId 100 (Head + Torso + Arm at exact 0m overlap)
                new ArcChainCandidate(100, 0f, 0f, 0f, isAlive: true, isBoss: false),
                new ArcChainCandidate(100, 0f, 0.5f, 0f, isAlive: true, isBoss: false),
                // Dead zombie closer than living target -> must be skipped
                new ArcChainCandidate(101, 1.0f, 0f, 0f, isAlive: false, isBoss: false),
                // NaN position -> must be skipped safely
                new ArcChainCandidate(102, float.NaN, 0f, 0f, isAlive: true, isBoss: false),
                // Living target at exact 0m distance from #100 -> valid, zero NaN
                new ArcChainCandidate(103, 0f, 0f, 0f, isAlive: true, isBoss: false),
                // SignalHusk Boss within range -> reduced stun (0.35x)
                new ArcChainCandidate(104, 3.0f, 0f, 0f, isAlive: true, isBoss: true)
            };

            Span<ArcChainHopResult> hops = stackalloc ArcChainHopResult[8];
            Span<int> visited = stackalloc int[8];
            int count = ArcDisruptorChainSolver.SolveChain(100, candidates, in tuning, hops, visited);

            // Only 3 distinct living finite entities exist: 100, 103, 104
            Assert.AreEqual(3, count);
            Assert.AreEqual(100, candidates[hops[0].TargetIndex].EntityId);
            Assert.AreEqual(103, candidates[hops[1].TargetIndex].EntityId);
            Assert.AreEqual(104, candidates[hops[2].TargetIndex].EntityId);
            Assert.IsFalse(float.IsNaN(hops[1].DamageDealt));
            Assert.AreEqual(1.2f * BalanceCatalog.ArcDisruptorBossStunScale, hops[2].StunDurationSec, 1e-4f);
        }

        [Test]
        public void S041_ArcDisruptorOverclockT1ToT3_ScalesMonotonically()
        {
            ArcDisruptorTuning t0 = BalanceCatalog.GetArcDisruptorTuning(OverclockTier.Tier0);
            ArcDisruptorTuning t1 = BalanceCatalog.GetArcDisruptorTuning(OverclockTier.Tier1);
            ArcDisruptorTuning t2 = BalanceCatalog.GetArcDisruptorTuning(OverclockTier.Tier2);
            ArcDisruptorTuning t3 = BalanceCatalog.GetArcDisruptorTuning(OverclockTier.Tier3);

            Assert.Greater(t1.BaseDamage, t0.BaseDamage);
            Assert.Greater(t2.BaseDamage, t1.BaseDamage);
            Assert.Greater(t3.BaseDamage, t2.BaseDamage);

            Assert.GreaterOrEqual(t1.MaxChainTargets, t0.MaxChainTargets);
            Assert.Greater(t2.MaxChainTargets, t1.MaxChainTargets);
            Assert.Greater(t3.MaxChainTargets, t2.MaxChainTargets);

            Assert.Greater(t1.ChainRadiusMeters, t0.ChainRadiusMeters);
            Assert.Greater(t2.ChainRadiusMeters, t1.ChainRadiusMeters);
            Assert.Greater(t3.ChainRadiusMeters, t2.ChainRadiusMeters);

            Assert.Greater(t1.StunSeconds, t0.StunSeconds);
            Assert.Greater(t2.StunSeconds, t1.StunSeconds);
            Assert.Greater(t3.StunSeconds, t2.StunSeconds);
        }

        [Test]
        public void S041_SupplyBox_12PercentWeightInvariant_AndQuestDropIdempotency()
        {
            Assert.IsTrue(CoopSupplyBoxService.ValidateWonderWeaponWeightInvariant(_catalog));
            Assert.AreEqual(0.12f, BalanceCatalog.SupplyBoxWonderWeaponWeight, 1e-5f);

            // Statistical 12% weight validation across 20,000 rolls
            int wonderRolls = 0;
            const int totalRolls = 20000;
            var escrow = new CoopEconomyEscrow(_catalog);
            var pid = new MatchPlayerId(1);
            escrow.RegisterPlayer(pid, startingSp: 50_000_000);
            var box = new CoopSupplyBoxService(_catalog, escrow, seed: 4141);

            for (int i = 0; i < totalRolls; i++)
            {
                var loadout = new CoopWeaponLoadout(_catalog);
                SupplyBoxRollResult res = box.TryRollBox(new CommandId(1, i + 1), pid, loadout);
                Assert.IsTrue(res.Succeeded);
                if (res.AwardedWeapon.IsWonderWeapon)
                    wonderRolls++;
            }

            double rate = wonderRolls / (double)totalRolls;
            Assert.That(rate, Is.InRange(0.105, 0.135), $"Expected ~12% Wonder Weapon weight, got {rate:P2}.");

            // Owned exclusion + Quest drop idempotency
            var questLoadout = new CoopWeaponLoadout(_catalog);
            var arcId = new WeaponId(BalanceCatalog.ArcDisruptorWeaponId);
            var questCmd = new CommandId(1, 777001L);

            Assert.AreEqual(TransactionStatus.Committed, box.TryAwardQuestWeapon(questCmd, pid, arcId, questLoadout, out bool firstRefill));
            Assert.IsFalse(firstRefill);
            Assert.IsTrue(questLoadout.IsArcDisruptorEquipped);

            Assert.AreEqual(TransactionStatus.DuplicateCommand, box.TryAwardQuestWeapon(questCmd, pid, arcId, questLoadout, out _));

            // Refill when already holding Arc-Relay Disruptor with a new CommandId
            Assert.AreEqual(TransactionStatus.Committed, box.TryAwardQuestWeapon(new CommandId(1, 777002L), pid, arcId, questLoadout, out bool secondRefill));
            Assert.IsTrue(secondRefill);
        }

        [Test]
        public void S041_ArcChainVfxPacket_RoundTripsCompactlyWithinBandwidthBudget()
        {
            var packet = new ArcDisruptorChainPacket(
                shooterSlot: 2,
                overclockTier: OverclockTier.Tier2,
                shotSeed: 0x12345678u,
                pointCount: 6,
                point0: new Vec3(1.5f, 1.4f, -3.2f),
                point1: new Vec3(12.0f, 1.0f, 4.5f),
                point2: new Vec3(16.2f, 1.0f, 6.8f),
                point3: new Vec3(21.4f, 1.0f, 9.1f),
                point4: new Vec3(24.0f, 1.0f, 12.6f),
                point5: new Vec3(27.5f, 1.0f, 15.0f));

            Span<byte> buf = stackalloc byte[CoopTransportFrameCodec.ArcChainVfxMaxBodyBytes];
            CoopTransportFrameCodec.EncodeArcChainVfxBody(in packet, buf, out int bytesWritten);
            Assert.LessOrEqual(bytesWritten, CoopTransportFrameCodec.ArcChainVfxMaxBodyBytes);
            Assert.AreEqual(7 + (6 * 6), bytesWritten);

            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeArcChainVfxBody(buf.Slice(0, bytesWritten), out ArcDisruptorChainPacket decoded));
            Assert.AreEqual(packet.ShooterSlot, decoded.ShooterSlot);
            Assert.AreEqual(packet.OverclockTier, decoded.OverclockTier);
            Assert.AreEqual(packet.ShotSeed, decoded.ShotSeed);
            Assert.AreEqual(packet.PointCount, decoded.PointCount);
            Assert.That(decoded.Point0.X, Is.EqualTo(packet.Point0.X).Within(0.02f));
            Assert.That(decoded.Point5.Z, Is.EqualTo(packet.Point5.Z).Within(0.02f));
        }
    }
}
