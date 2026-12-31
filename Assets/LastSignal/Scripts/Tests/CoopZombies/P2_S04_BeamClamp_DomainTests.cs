using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class P2_S04_BeamClamp_DomainTests
    {
        [Test]
        public void Step_RetractsRapidlyOnCloseWall_AndExpandsSmoothlyInOpenAir()
        {
            var state = new FlashlightBeamClampState();
            state.Reset();

            BeamClampOutput initial = state.Step(0f, hasHit: false, nominalLengthMeters: 8.0f, dt: 0.016f);
            Assert.AreEqual(8.0f, initial.ClampedLengthMeters, 0.001f);

            BeamClampOutput afterOneCloseTick = state.Step(1.8f, hasHit: true, nominalLengthMeters: 8.0f, dt: 0.016f);
            Assert.Less(afterOneCloseTick.ClampedLengthMeters, 6.2f);

            BeamClampOutput settledClose = afterOneCloseTick;
            for (int i = 0; i < 15; i++)
                settledClose = state.Step(1.8f, hasHit: true, nominalLengthMeters: 8.0f, dt: 0.016f);

            Assert.Less(settledClose.ClampedLengthMeters, 1.85f);
            Assert.Less(settledClose.LengthScaleFactor, 0.25f);
            Assert.Less(settledClose.ClampUvMax, 0.25f);

            BeamClampOutput afterOneOpenTick = state.Step(0f, hasHit: false, nominalLengthMeters: 8.0f, dt: 0.016f);
            Assert.Greater(afterOneOpenTick.ClampedLengthMeters, settledClose.ClampedLengthMeters);
            Assert.Less(afterOneOpenTick.ClampedLengthMeters, 4.0f);

            BeamClampOutput settledOpen = afterOneOpenTick;
            for (int i = 0; i < 45; i++)
                settledOpen = state.Step(0f, hasHit: false, nominalLengthMeters: 8.0f, dt: 0.016f);

            Assert.Greater(settledOpen.ClampedLengthMeters, 7.85f);
            Assert.AreEqual(1.0f, settledOpen.LengthScaleFactor, 0.02f);
        }

        [Test]
        public void Step_MapsCloseWallToHighBounceAndSafeForwardOffset()
        {
            var state = new FlashlightBeamClampState();
            state.Reset();

            BeamClampOutput openAir = state.Step(0f, hasHit: false, nominalLengthMeters: 8.0f, dt: 0.016f);

            BeamClampOutput closeWall = openAir;
            for (int i = 0; i < 30; i++)
                closeWall = state.Step(0.90f, hasHit: true, nominalLengthMeters: 8.0f, dt: 0.016f);

            Assert.Greater(closeWall.WallProximityBounce01, 0.90f);
            Assert.Greater(closeWall.WallProximityBounce01, openAir.WallProximityBounce01);
            Assert.That(closeWall.SafeBounceForwardOffsetMeters, Is.InRange(0.18f, 0.65f));
            Assert.Less(closeWall.SafeBounceForwardOffsetMeters, closeWall.ClampedLengthMeters);
        }

        [Test]
        public void Step_SanitizesNaNInfinityAndNegativeInputs()
        {
            var state = new FlashlightBeamClampState();
            state.Reset(float.NaN);

            BeamClampOutput outNan = state.Step(float.NaN, hasHit: true, nominalLengthMeters: float.PositiveInfinity, dt: float.NaN);
            Assert.IsFalse(float.IsNaN(outNan.ClampedLengthMeters));
            Assert.IsFalse(float.IsInfinity(outNan.ClampedLengthMeters));
            Assert.AreEqual(FlashlightBeamClampDomain.DefaultNominalConeLengthMeters, outNan.ClampedLengthMeters, 0.001f);
            Assert.AreEqual(FlashlightBeamClampDomain.BaselineOpenAirBounce, outNan.WallProximityBounce01, 0.001f);

            BeamClampOutput outNeg = state.Step(-3.0f, hasHit: true, nominalLengthMeters: -5.0f, dt: -1.0f);
            Assert.AreEqual(FlashlightBeamClampDomain.DefaultNominalConeLengthMeters, outNeg.ClampedLengthMeters, 0.001f);
            Assert.That(outNeg.LengthScaleFactor, Is.InRange(0.06f, 1.0f));
            Assert.That(outNeg.ClampUvMax, Is.InRange(0.12f, 1.0f));
        }
    }
}
