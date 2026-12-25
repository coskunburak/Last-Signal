using System;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S035_Six_Way_Tactical_Ping_Wheel_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S035_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo prev = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string checksumEn = _catalog.ComputeChecksum().Hex;

                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string checksumTr = _catalog.ComputeChecksum().Hex;

                Assert.IsNotNull(checksumEn);
                Assert.AreEqual(64, checksumEn.Length, "SHA-256 hex digest must be 64 characters.");
                Assert.AreEqual(checksumEn, checksumTr, "Checksum must be identical across en-US and tr-TR locales.");
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = prev;
            }
        }

        [Test]
        public void S035_TacticalPingPacket_RoundTripsExact10Bytes_AndQuantizesAccurately()
        {
            Assert.AreEqual(10, TacticalPingPacket.ByteSize);

            TacticalPingPacket original = TacticalPingPacket.FromWorldPosition(
                playerSlot: 2,
                type: TacticalPingType.HighThreat,
                worldX: -124.55f,
                worldY: 18.20f,
                worldZ: 310.85f,
                targetEntityId: 4219);

            byte[] wire = new byte[TacticalPingPacket.ByteSize];
            int bytesWritten = original.Serialize(wire);
            Assert.AreEqual(10, bytesWritten);

            bool parsed = TacticalPingPacket.TryDeserialize(wire, out TacticalPingPacket decoded);
            Assert.IsTrue(parsed);
            Assert.AreEqual(original, decoded);
            Assert.AreEqual(2, decoded.PlayerSlot);
            Assert.AreEqual(TacticalPingType.HighThreat, decoded.Type);
            Assert.AreEqual((ushort)4219, decoded.TargetEntityId);
            Assert.That(decoded.WorldPosX, Is.EqualTo(-124.55f).Within(TacticalPingPacket.QuantizationStepMeters));
            Assert.That(decoded.WorldPosY, Is.EqualTo(18.20f).Within(TacticalPingPacket.QuantizationStepMeters));
            Assert.That(decoded.WorldPosZ, Is.EqualTo(310.85f).Within(TacticalPingPacket.QuantizationStepMeters));

            TacticalPingPacket clamped = TacticalPingPacket.FromWorldPosition(
                playerSlot: 0,
                type: TacticalPingType.Exfil,
                worldX: 5000f,
                worldY: -5000f,
                worldZ: float.NaN,
                targetEntityId: 0);
            Assert.AreEqual(short.MaxValue, clamped.QuantizedPosX);
            Assert.AreEqual(short.MinValue, clamped.QuantizedPosY);
            Assert.AreEqual(0, clamped.QuantizedPosZ);

            Assert.IsFalse(TacticalPingPacket.TryDeserialize(new byte[9], out _), "Short buffer (<10B) must fail.");

            byte[] badSlot = new byte[10];
            badSlot[0] = 4;
            Assert.IsFalse(TacticalPingPacket.TryDeserialize(badSlot, out _), "PlayerSlot >= 4 must fail.");

            byte[] badType = new byte[10];
            badType[1] = 6;
            Assert.IsFalse(TacticalPingPacket.TryDeserialize(badType, out _), "PingType > 5 must fail.");
        }

        [Test]
        public void S035_TacticalPingRateLimiter_Enforces3Per4SecondsPerSlot()
        {
            var limiter = new TacticalPingRateLimiter();

            Assert.IsTrue(limiter.TryConsume(0, 10.0f));
            Assert.IsTrue(limiter.TryConsume(0, 11.2f));
            Assert.IsTrue(limiter.TryConsume(0, 12.5f));
            Assert.AreEqual(0, limiter.GetRemainingQuota(0, 13.0f));
            Assert.IsFalse(limiter.TryConsume(0, 13.9f), "4th ping within 4.0s must be rejected.");
            Assert.That(limiter.GetCooldownRemainingSeconds(0, 13.5f), Is.EqualTo(0.5f).Within(0.01f));

            Assert.IsTrue(limiter.TryConsume(1, 13.9f), "Rate limit must be tracked independently per player slot.");
            Assert.IsFalse(limiter.TryConsume(-1, 13.9f));
            Assert.IsFalse(limiter.TryConsume(4, 13.9f));

            Assert.IsTrue(limiter.TryConsume(0, 14.0f), "Ping must succeed once oldest timestamp reaches 4.0s age.");
            Assert.IsFalse(limiter.TryConsume(0, 14.1f), "Slot 0 is full again (11.2, 12.5, 14.0).");
            Assert.IsTrue(limiter.TryConsume(0, 15.2f), "11.2 expired at 15.2.");
        }

        [Test]
        public void S035_TacticalPingInputMath_Enforces018sThreshold_Deadzone_AndAll6Slices()
        {
            Assert.IsFalse(TacticalPingInputMath.IsHoldGesture(0.179f));
            Assert.IsTrue(TacticalPingInputMath.IsHoldGesture(0.18f));
            Assert.IsTrue(TacticalPingInputMath.IsHoldGesture(0.35f));

            Assert.IsFalse(TacticalPingInputMath.TrySelectRadialSlice(0f, 0f, out _));
            Assert.IsFalse(TacticalPingInputMath.TrySelectRadialSlice(0.15f, 0.15f, out _), "r=0.212 < 0.22 deadzone.");

            TacticalPingType[] expectedOrder =
            {
                TacticalPingType.NeedHelp,
                TacticalPingType.GroupUp,
                TacticalPingType.PowerRelay,
                TacticalPingType.NeedAmmo,
                TacticalPingType.HighThreat,
                TacticalPingType.Exfil
            };

            for (int i = 0; i < expectedOrder.Length; i++)
            {
                double rad = TacticalPingInputMath.GetSliceCenterAngleDegrees(expectedOrder[i]) * (Math.PI / 180.0);
                float ox = (float)Math.Sin(rad) * 0.8f;
                float oy = (float)Math.Cos(rad) * 0.8f;

                Assert.IsTrue(TacticalPingInputMath.TrySelectRadialSlice(ox, oy, out TacticalPingType selected));
                Assert.AreEqual(expectedOrder[i], selected);
            }

            Assert.AreEqual(TacticalPingCompassDirection.N, TacticalPingInputMath.ComputeCompassDirection(0f, 10f));
            Assert.AreEqual(TacticalPingCompassDirection.NE, TacticalPingInputMath.ComputeCompassDirection(10f, 10f));
            Assert.AreEqual(TacticalPingCompassDirection.E, TacticalPingInputMath.ComputeCompassDirection(10f, 0f));
            Assert.AreEqual(TacticalPingCompassDirection.SE, TacticalPingInputMath.ComputeCompassDirection(10f, -10f));
            Assert.AreEqual(TacticalPingCompassDirection.S, TacticalPingInputMath.ComputeCompassDirection(0f, -10f));
            Assert.AreEqual(TacticalPingCompassDirection.SW, TacticalPingInputMath.ComputeCompassDirection(-10f, -10f));
            Assert.AreEqual(TacticalPingCompassDirection.W, TacticalPingInputMath.ComputeCompassDirection(-10f, 0f));
            Assert.AreEqual(TacticalPingCompassDirection.NW, TacticalPingInputMath.ComputeCompassDirection(-10f, 10f));

            string sub = TacticalPingInputMath.GetPrebakedSubtitle(1, TacticalPingCompassDirection.NE, TacticalPingType.Exfil);
            Assert.AreEqual("[P2 · NE] EXFIL", sub);
            Assert.AreNotEqual(
                TacticalPingInputMath.GetCalloutPitch(TacticalPingType.NeedHelp),
                TacticalPingInputMath.GetCalloutPitch(TacticalPingType.HighThreat));
        }

        [Test]
        public void S035_CoreInvariant_WaveDirectorActiveCap_NeverExceeds40()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(
                WaveDirectorDomain.ComputeActiveCap(4),
                WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S035_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var player = new MatchPlayerId(1);
            escrow.RegisterPlayer(player, startingSp: 500, isSoloMatch: false);

            var cmd = new CommandId(playerSlot: 1, sequence: 1035L);
            TransactionResult first = escrow.SpendSignalPoints(cmd, player, costSp: 250);
            TransactionResult second = escrow.SpendSignalPoints(cmd, player, costSp: 250);

            Assert.AreEqual(TransactionStatus.Success, first.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, second.Status,
                "Duplicate CommandId must never double-charge SP.");
            Assert.AreEqual(250, escrow.GetPlayer(player).SignalPoints);
        }
    }
}
