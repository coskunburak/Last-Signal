using System;
using System.Globalization;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S023_Host_LagCompensation_and_Hitbox_History_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S023_BalanceCatalogChecksum_IsLocaleInvariant()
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
        public void S023_CoreInvariant_EnforcesRequirements()
        {
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
            Assert.That(LagCompensationBuffer.MaxRewindSeconds, Is.EqualTo(0.200f).Within(0.0001f));
            Assert.That(LagCompensationBuffer.DefaultCapacityTicks, Is.EqualTo(16));
            Assert.That(LagCompensationBuffer.MaxZombiesPerTick, Is.EqualTo(40));
            Assert.That(CoopWeaponIndexMap.WeaponCount, Is.EqualTo(7));
            Assert.That(
                CoopTransportFrameCodec.CommandHeaderBytes + CoopTransportFrameCodec.FireCommandBodyBytes,
                Is.LessThanOrEqualTo(CoopTransportFrameCodec.MaxReliableCommandBytes));
            Assert.That(
                CoopTransportFrameCodec.CommandHeaderBytes + CoopTransportFrameCodec.HitConfirmBodyBytes,
                Is.LessThanOrEqualTo(CoopTransportFrameCodec.MaxReliableCommandBytes));
            Assert.That(
                CoopTransportFrameCodec.CommandHeaderBytes + CoopTransportFrameCodec.LimbSeverBodyBytes,
                Is.LessThanOrEqualTo(CoopTransportFrameCodec.MaxReliableCommandBytes));
        }

        [Test]
        public void S023_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var commandId = new CommandId(playerId.Slot, 1023L);
            TransactionResult first = escrow.SpendSignalPoints(commandId, playerId, 250);
            TransactionResult second = escrow.SpendSignalPoints(commandId, playerId, 250);

            Assert.That(first.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(second.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(escrow.GetPlayer(playerId).SignalPoints, Is.EqualTo(250));
        }

        [Test]
        public void S023_DomainAssembly_HasZeroEngineOrNetcodeReferences()
        {
            string[] forbiddenPrefixes =
            {
                "UnityEngine",
                "UnityEditor",
                "Unity.Netcode",
                "Unity.Networking"
            };

            Assembly domainAssembly = typeof(LagCompensationBuffer).Assembly;
            AssemblyName[] references = domainAssembly.GetReferencedAssemblies();

            for (int i = 0; i < references.Length; i++)
            {
                string name = references[i].Name ?? string.Empty;
                for (int j = 0; j < forbiddenPrefixes.Length; j++)
                {
                    Assert.That(
                        name.StartsWith(forbiddenPrefixes[j], StringComparison.OrdinalIgnoreCase),
                        Is.False,
                        $"Forbidden reference '{name}' found in {domainAssembly.GetName().Name}.");
                }
            }
        }
    }
}
