using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class PlayerAnimNetStateTests
    {
        [Test]
        public void WireSizeBytes_AndStructLayout_AreWithin16ByteBudget()
        {
            Assert.That(PlayerAnimNetState.WireSizeBytes, Is.EqualTo(9));
            Assert.That(PlayerAnimNetState.WireSizeBytes, Is.LessThanOrEqualTo(16));
            // 30 Hz * 9 bytes = 270 B/s per player -> well under 80 KB/s even for 4P
            Assert.That(PlayerAnimNetState.WireSizeBytes * 30 * 4, Is.LessThan(80 * 1024));
        }

        [Test]
        public void QuantizeAxis_ClampsBoundsAndPreservesRoundTripPrecision()
        {
            Assert.That(PlayerAnimNetState.QuantizeAxis(-2.5f), Is.EqualTo((sbyte)-100));
            Assert.That(PlayerAnimNetState.QuantizeAxis(2.5f), Is.EqualTo((sbyte)100));
            Assert.That(PlayerAnimNetState.DequantizeAxis(-120), Is.EqualTo(-1f).Within(0.0001f));
            Assert.That(PlayerAnimNetState.DequantizeAxis(120), Is.EqualTo(1f).Within(0.0001f));

            float[] samples = { -1f, -0.75f, -0.33f, 0f, 0.42f, 0.87f, 1f };
            for (int i = 0; i < samples.Length; i++)
            {
                sbyte q = PlayerAnimNetState.QuantizeAxis(samples[i]);
                float dq = PlayerAnimNetState.DequantizeAxis(q);
                Assert.That(dq, Is.EqualTo(samples[i]).Within(0.01f));
            }
        }

        [Test]
        public void QuantizePitch_ClampsBoundsAndPreservesRoundTripPrecision()
        {
            Assert.That(PlayerAnimNetState.QuantizePitch(-150f), Is.EqualTo((short)-9000));
            Assert.That(PlayerAnimNetState.QuantizePitch(150f), Is.EqualTo((short)9000));
            Assert.That(PlayerAnimNetState.DequantizePitch(-12000), Is.EqualTo(-90f).Within(0.0001f));
            Assert.That(PlayerAnimNetState.DequantizePitch(12000), Is.EqualTo(90f).Within(0.0001f));

            float[] samples = { -75f, -45.5f, -12.34f, 0f, 18.75f, 64.12f, 75f };
            for (int i = 0; i < samples.Length; i++)
            {
                short q = PlayerAnimNetState.QuantizePitch(samples[i]);
                float dq = PlayerAnimNetState.DequantizePitch(q);
                Assert.That(dq, Is.EqualTo(samples[i]).Within(0.01f));
            }
        }

        [Test]
        public void QuantizeHelpers_SanitizeNaNAndInfinityToZero()
        {
            Assert.That(PlayerAnimNetState.QuantizeAxis(float.NaN), Is.EqualTo((sbyte)0));
            Assert.That(PlayerAnimNetState.QuantizeAxis(float.PositiveInfinity), Is.EqualTo((sbyte)0));
            Assert.That(PlayerAnimNetState.QuantizeAxis(float.NegativeInfinity), Is.EqualTo((sbyte)0));

            Assert.That(PlayerAnimNetState.QuantizePitch(float.NaN), Is.EqualTo((short)0));
            Assert.That(PlayerAnimNetState.QuantizePitch(float.PositiveInfinity), Is.EqualTo((short)0));
            Assert.That(PlayerAnimNetState.QuantizePitch(float.NegativeInfinity), Is.EqualTo((short)0));
        }

        [Test]
        public void EqualityAndHashCode_DetectAllFieldChanges()
        {
            var a = new PlayerAnimNetState
            {
                MoveXQuantized = 50,
                MoveYQuantized = -25,
                AimPitchCentideg = -3250,
                WeaponSlot = 4,
                ActionCounter = 12,
                LastActionType = PlayerAnimNetState.ActionFire,
                Flags = (ushort)(PlayerAnimFlags.Grounded | PlayerAnimFlags.Ads)
            };
            var b = a;

            Assert.That(a == b, Is.True);
            Assert.That(a.Equals(b), Is.True);
            Assert.That(a.GetHashCode(), Is.EqualTo(b.GetHashCode()));
            Assert.That(a.HasFlag(PlayerAnimFlags.Ads), Is.True);
            Assert.That(a.HasFlag(PlayerAnimFlags.Downed), Is.False);

            b.ActionCounter = 13;
            Assert.That(a != b, Is.True);

            b = a;
            b.Flags = (ushort)PlayerAnimFlags.Downed;
            Assert.That(a != b, Is.True);
        }

        [Test]
        public void ActionCounter_Wraparound255To0_DetectsNewerAndRejectsDuplicatesOrStale()
        {
            byte c = 254;
            byte cNext1 = PlayerAnimNetState.AdvanceActionCounter(c); // 255
            byte cNext2 = PlayerAnimNetState.AdvanceActionCounter(cNext1); // 0
            byte cNext3 = PlayerAnimNetState.AdvanceActionCounter(cNext2); // 1

            Assert.That(cNext1, Is.EqualTo((byte)255));
            Assert.That(cNext2, Is.EqualTo((byte)0));
            Assert.That(cNext3, Is.EqualTo((byte)1));

            Assert.That(PlayerAnimNetState.IsActionCounterNewer(255, 254), Is.True);
            Assert.That(PlayerAnimNetState.IsActionCounterNewer(0, 255), Is.True);
            Assert.That(PlayerAnimNetState.IsActionCounterNewer(1, 255), Is.True);
            Assert.That(PlayerAnimNetState.ComputeActionDelta(1, 254), Is.EqualTo((byte)3));

            // Duplicate & stale checks across wraparound
            Assert.That(PlayerAnimNetState.IsActionCounterNewer(0, 0), Is.False);
            Assert.That(PlayerAnimNetState.IsActionCounterNewer(255, 0), Is.False);
            Assert.That(PlayerAnimNetState.IsActionCounterNewer(254, 1), Is.False);
        }
    }
}
