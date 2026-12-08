using System;
using System.Globalization;
using System.Reflection;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S022_Client_Side_Prediction_and_Reconciliation_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "219584014da2dc587b17fa50c609156c03da33a2e28ee814218f9d573c94c52a";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S022_BalanceCatalogChecksum_IsLocaleInvariant()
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
        public void S022_CoreInvariant_EnforcesRequirements()
        {
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap));
            Assert.That(CoopPredictionConstants.RingBufferCapacity, Is.EqualTo(64));
            Assert.That(CoopPredictionConstants.RedundantInputFrames, Is.EqualTo(3));
            Assert.That(CoopPredictionConstants.IgnoreThresholdMeters, Is.EqualTo(0.08f).Within(0.0001f));
            Assert.That(CoopPredictionConstants.HardSnapThresholdMeters, Is.EqualTo(2.50f).Within(0.0001f));
            Assert.That(CoopPredictionConstants.VisualSmoothingDurationSeconds, Is.EqualTo(0.08f).Within(0.0001f));
            Assert.That(CoopMovementInputPacketCodec.MaxPacketBytes, Is.EqualTo(42));
            Assert.That(CoopSnapshotCodec.MaxSnapshotWithHealthBytes, Is.EqualTo(531));
        }

        [Test]
        public void S022_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var playerId = new MatchPlayerId(1);
            escrow.RegisterPlayer(playerId, startingSp: 500);

            var commandId = new CommandId(playerId.Slot, 1022L);
            TransactionResult first = escrow.SpendSignalPoints(commandId, playerId, 250);
            TransactionResult second = escrow.SpendSignalPoints(commandId, playerId, 250);

            Assert.That(first.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(second.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(escrow.GetPlayer(playerId).SignalPoints, Is.EqualTo(250));
        }

        [Test]
        public void S022_DomainAssembly_HasZeroEngineOrNetcodeReferences()
        {
            string[] forbiddenPrefixes =
            {
                "UnityEngine",
                "UnityEditor",
                "Unity.Netcode",
                "Unity.Networking"
            };

            Assembly domainAssembly = typeof(CoopClientPredictionEngine).Assembly;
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
