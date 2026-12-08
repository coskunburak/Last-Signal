using System;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S026_Host_Authoritative_Escrow_RPCs_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S026_BalanceCatalogChecksum_IsLocaleInvariant()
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

                Assert.IsNotNull(trChecksum.Hex);
                Assert.AreEqual(64, trChecksum.Hex.Length, "SHA-256 hex digest must be 64 characters.");
                Assert.AreEqual(trChecksum.Hex, enChecksum.Hex);
                Assert.AreEqual(ExpectedBalanceChecksum, trChecksum.Hex);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void S026_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");

            Assert.AreEqual(TransactionStatus.Committed, TransactionStatus.Success);
            Assert.AreEqual(TransactionStatus.DuplicateIgnored, TransactionStatus.DuplicateCommand);

            int doorIdA = CoopEconomyTargetId.FromZoneId(new ZoneId("north_yard"));
            int doorIdB = CoopEconomyTargetId.FromZoneId(new ZoneId("north_yard"));
            Assert.AreNotEqual(0, doorIdA);
            Assert.AreEqual(doorIdA, doorIdB);
        }

        [Test]
        public void S026_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 500);
            var cmd = new CommandId(playerSlot: 1, sequence: 1001L + 25L);
            TransactionResult first = escrow.SpendSignalPoints(cmd, p1, costSp: 250);
            TransactionResult second = escrow.SpendSignalPoints(cmd, p1, costSp: 250);
            Assert.AreEqual(TransactionStatus.Success, first.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, second.Status,
                "Duplicate CommandId must never double-charge SP.");
            Assert.AreEqual(250, escrow.GetPlayer(p1).SignalPoints);
            Assert.IsTrue(escrow.ValidateZeroNegativeBalances());
        }

        [Test]
        public void S026_EconomyWireFrames_StayCompactAndRoundTripDeterministically()
        {
            byte[] reqBody = new byte[CoopTransportFrameCodec.EconomyRequestBodyBytes];
            CoopTransportFrameCodec.EncodeEconomyRequestBody(
                (byte)CoopEconomyActionType.UnlockZoneDoor,
                CoopEconomyTargetId.FromKey("north_yard"),
                CoopEconomyEscrow.DefaultZoneDoorCostSp,
                reqBody,
                out int reqBytes,
                flags: 3);
            Assert.AreEqual(CoopTransportFrameCodec.EconomyRequestBodyBytes, reqBytes);

            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeEconomyRequestBody(
                reqBody,
                out byte decodedAction,
                out int decodedTarget,
                out int decodedAux,
                out byte decodedFlags));
            Assert.AreEqual((byte)CoopEconomyActionType.UnlockZoneDoor, decodedAction);
            Assert.AreEqual(CoopEconomyTargetId.FromKey("north_yard"), decodedTarget);
            Assert.AreEqual(CoopEconomyEscrow.DefaultZoneDoorCostSp, decodedAux);
            Assert.AreEqual(3, decodedFlags);

            var receipt = new CoopEconomyTransactionReceipt(
                new CommandId(2, 42L),
                (byte)CoopEconomyActionType.PurchaseOverclock,
                (int)OverclockTier.Tier1,
                2,
                TransactionStatus.Committed,
                -2500,
                -50,
                1500,
                75,
                1,
                19u);

            byte[] receiptBody = new byte[CoopTransportFrameCodec.EconomyReceiptBodyBytes];
            CoopTransportFrameCodec.EncodeEconomyReceiptBody(in receipt, receiptBody, out int receiptBytes);
            Assert.AreEqual(CoopTransportFrameCodec.EconomyReceiptBodyBytes, receiptBytes);

            Assert.IsTrue(CoopTransportFrameCodec.TryDecodeEconomyReceiptBody(
                receipt.CommandId,
                receiptBody,
                out CoopEconomyTransactionReceipt decodedReceipt));
            Assert.AreEqual(receipt.CommandId, decodedReceipt.CommandId);
            Assert.AreEqual(receipt.Status, decodedReceipt.Status);
            Assert.AreEqual(receipt.SignalPointsDelta, decodedReceipt.SignalPointsDelta);
            Assert.AreEqual(receipt.SalvageDelta, decodedReceipt.SalvageDelta);
            Assert.AreEqual(receipt.ResultingSignalPoints, decodedReceipt.ResultingSignalPoints);
            Assert.AreEqual(receipt.ResultingSalvage, decodedReceipt.ResultingSalvage);
            Assert.AreEqual(receipt.LedgerRevision, decodedReceipt.LedgerRevision);
        }
    }
}
