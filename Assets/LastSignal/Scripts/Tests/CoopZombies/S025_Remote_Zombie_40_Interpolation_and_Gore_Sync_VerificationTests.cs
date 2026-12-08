using System;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S025_Remote_Zombie_40_Interpolation_and_Gore_Sync_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S025_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;

            try
            {
                var trCulture = new CultureInfo("tr-TR");
                Thread.CurrentThread.CurrentCulture = trCulture;
                Thread.CurrentThread.CurrentUICulture = trCulture;
                CatalogChecksum trChecksum = _catalog.ComputeChecksum();

                var enCulture = new CultureInfo("en-US");
                Thread.CurrentThread.CurrentCulture = enCulture;
                Thread.CurrentThread.CurrentUICulture = enCulture;
                CatalogChecksum enChecksum = _catalog.ComputeChecksum();

                Assert.That(trChecksum.Hex, Is.Not.Null);
                Assert.That(trChecksum.Hex.Length, Is.EqualTo(64));
                Assert.That(trChecksum.Hex, Is.EqualTo(enChecksum.Hex));
                Assert.That(trChecksum.Hex, Is.EqualTo(ExpectedBalanceChecksum));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void S025_CoreInvariant_EnforcesRequirements()
        {
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.LessThanOrEqualTo(40));
            Assert.That(CoopSnapshotCodec.MaxZombies, Is.EqualTo(40));
            Assert.That(CoopSnapshotCodec.ZombieStrideBytes, Is.EqualTo(12));
            Assert.That(CoopSnapshotCodec.MaxSnapshotWithHealthBytes, Is.EqualTo(531));
            Assert.That(
                CoopRemoteZombieInterpolationConstants.PreWarmedPoolCapacity,
                Is.EqualTo(40));
            Assert.That(
                CoopRemoteZombieInterpolationConstants.DefaultInterpolationDelaySeconds,
                Is.EqualTo(0.100).Within(1e-9));
            Assert.That(
                CoopRemoteZombieInterpolationConstants.MaxExtrapolationSeconds,
                Is.EqualTo(0.150).Within(1e-9));
            Assert.That(
                CoopRemoteZombieInterpolationConstants.TeleportSnapDistanceMeters,
                Is.EqualTo(8.0f).Within(0.0001f));
        }

        [Test]
        public void S025_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var commandId = new CommandId(playerId.Slot, 1025L);
            TransactionResult first = escrow.SpendSignalPoints(commandId, playerId, 250);
            TransactionResult second = escrow.SpendSignalPoints(commandId, playerId, 250);

            Assert.That(first.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(second.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(escrow.GetPlayer(playerId).SignalPoints, Is.EqualTo(250));
        }

        [Test]
        public void S025_ZombieSnapshotEntry_12ByteQuantizationRoundTrip_PreservesAllFields()
        {
            byte[] wire = new byte[CoopSnapshotCodec.ZombieStrideBytes];
            ZombieArchetype[] archetypes =
            {
                ZombieArchetype.Shambler,
                ZombieArchetype.Runner,
                ZombieArchetype.Howler,
                ZombieArchetype.ArmoredRiot,
                ZombieArchetype.Stalker,
                ZombieArchetype.SignalHusk
            };
            ZombieAnimState[] animStates =
            {
                ZombieAnimState.Idle,
                ZombieAnimState.Walk,
                ZombieAnimState.Run,
                ZombieAnimState.Attack,
                ZombieAnimState.Stagger,
                ZombieAnimState.Crawl,
                ZombieAnimState.Dead,
                ZombieAnimState.TearBarricade,
                ZombieAnimState.SpecialTelegraph
            };

            for (int i = 0; i < 40; i++)
            {
                ZombieArchetype arch = archetypes[i % archetypes.Length];
                ZombieAnimState anim = animStates[i % animStates.Length];
                byte mask = (byte)((1 << (i % 5)) & DismemberFlags.ValidMask);
                byte hp = (byte)(i == 39 ? 0 : 120 + (i % 130));

                var entry = new ZombieSnapshotEntry(
                    entityId: 1000 + i,
                    archetype: arch,
                    position: new Vec3(-35.5f + i * 1.75f, 0.25f + (i % 3) * 0.5f, 22.0f - i * 1.1f),
                    yawDeg: (i * 29.5f) % 360f,
                    animState: anim,
                    dismemberMask: mask,
                    healthRatioByte: hp);

                Assert.That(CoopSnapshotCodec.TryEncodeZombieEntry12B(in entry, wire), Is.True);
                Assert.That(CoopSnapshotCodec.TryDecodeZombieEntry12B(wire, out ZombieSnapshotEntry decoded), Is.True);

                Assert.That(decoded.EntityId, Is.EqualTo(entry.EntityId));
                Assert.That(decoded.Archetype, Is.EqualTo(arch));
                Assert.That(decoded.AnimState, Is.EqualTo(anim));
                Assert.That(decoded.DismemberMask, Is.EqualTo(mask));
                Assert.That(decoded.HealthRatioByte, Is.EqualTo(hp));
                Assert.That(decoded.PosX, Is.EqualTo(entry.PosX).Within(0.01f));
                Assert.That(decoded.PosY, Is.EqualTo(entry.PosY).Within(0.01f));
                Assert.That(decoded.PosZ, Is.EqualTo(entry.PosZ).Within(0.01f));
            }
        }
    }
}
