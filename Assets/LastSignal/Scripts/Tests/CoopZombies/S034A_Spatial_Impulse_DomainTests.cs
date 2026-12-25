using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034A_Spatial_Impulse_DomainTests
    {
        private SpatialTraumaImpulseDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new SpatialTraumaImpulseDomain();
        }

        [Test]
        public void GetSpec_ReturnsExpectedTunedSpecsForAllSixKinds()
        {
            SpatialImpulseSpec frag = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.FragExplosion);
            Assert.AreEqual(1.00f, frag.BaseAmplitude, 0.0001f);
            Assert.AreEqual(28f, frag.MaxRadiusMeters, 0.0001f);
            Assert.AreEqual(0.42f, frag.DurationSeconds, 0.0001f);
            Assert.AreEqual(0.10f, frag.MinIntervalSeconds, 0.0001f);

            SpatialImpulseSpec molotov = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.MolotovIgnition);
            Assert.AreEqual(0.45f, molotov.BaseAmplitude, 0.0001f);
            Assert.AreEqual(12f, molotov.MaxRadiusMeters, 0.0001f);
            Assert.AreEqual(0.24f, molotov.DurationSeconds, 0.0001f);
            Assert.AreEqual(0.15f, molotov.MinIntervalSeconds, 0.0001f);

            SpatialImpulseSpec husk = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.SignalHuskRoar);
            Assert.AreEqual(0.85f, husk.BaseAmplitude, 0.0001f);
            Assert.AreEqual(32f, husk.MaxRadiusMeters, 0.0001f);
            Assert.AreEqual(0.65f, husk.DurationSeconds, 0.0001f);
            Assert.AreEqual(0.50f, husk.MinIntervalSeconds, 0.0001f);

            SpatialImpulseSpec howler = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.HowlerScream);
            Assert.AreEqual(0.55f, howler.BaseAmplitude, 0.0001f);
            Assert.AreEqual(24f, howler.MaxRadiusMeters, 0.0001f);
            Assert.AreEqual(0.45f, howler.DurationSeconds, 0.0001f);
            Assert.AreEqual(0.35f, howler.MinIntervalSeconds, 0.0001f);

            SpatialImpulseSpec heavyHit = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.ZombieHeavyHit);
            Assert.AreEqual(0.65f, heavyHit.BaseAmplitude, 0.0001f);
            Assert.AreEqual(4f, heavyHit.MaxRadiusMeters, 0.0001f);
            Assert.AreEqual(0.18f, heavyHit.DurationSeconds, 0.0001f);
            Assert.AreEqual(0.12f, heavyHit.MinIntervalSeconds, 0.0001f);

            SpatialImpulseSpec exfil = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.ExfilArrivalRumble);
            Assert.AreEqual(0.50f, exfil.BaseAmplitude, 0.0001f);
            Assert.AreEqual(50f, exfil.MaxRadiusMeters, 0.0001f);
            Assert.AreEqual(0.85f, exfil.DurationSeconds, 0.0001f);
            Assert.AreEqual(0.40f, exfil.MinIntervalSeconds, 0.0001f);
        }

        [Test]
        public void DistanceFalloff_IsStrongNearAndZeroBeyondMaxRadius()
        {
            float zeroGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 0f, 1f, 0f, 1.0f);
            _domain.Reset();
            float nearGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 2f, 1f, 0f, 1.0f);
            _domain.Reset();
            float halfGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 14f, 1f, 0f, 1.0f);
            _domain.Reset();
            float boundaryGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 28f, 1f, 0f, 1.0f);
            _domain.Reset();
            float farGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 30f, 1f, 0f, 1.0f);

            Assert.AreEqual(1.00f, zeroGain, 0.0001f);
            Assert.Greater(zeroGain, nearGain);
            Assert.Greater(nearGain, halfGain);
            Assert.AreEqual(0.25f, halfGain, 0.0001f);
            Assert.AreEqual(0f, boundaryGain);
            Assert.AreEqual(0f, farGain);
        }

        [Test]
        public void PerKindThrottle_BlocksRapidSpamAndAllowsIndependentKinds()
        {
            float first = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 0f, 1f, 0f, 5.0f);
            float throttled = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 0f, 1f, 0f, 5.05f);
            float otherKind = _domain.ComputeAttenuatedGain(SpatialImpulseKind.HowlerScream, 0f, 1f, 0f, 5.05f);
            float afterInterval = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 0f, 1f, 0f, 5.12f);

            Assert.AreEqual(1.00f, first, 0.0001f);
            Assert.AreEqual(0f, throttled);
            Assert.AreEqual(0.55f, otherKind, 0.0001f);
            Assert.AreEqual(1.00f, afterInterval, 0.0001f);
        }

        [Test]
        public void OutOfRangeOrMutedTrigger_DoesNotConsumeThrottleWindow()
        {
            float outOfRange = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 40f, 1f, 0f, 2.0f);
            float muted = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 1f, 0f, 0f, 2.01f);
            float validImmediate = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 0f, 1f, 0f, 2.02f);

            Assert.AreEqual(0f, outOfRange);
            Assert.AreEqual(0f, muted);
            Assert.AreEqual(1.00f, validImmediate, 0.0001f);
        }

        [Test]
        public void AdsAttenuation_Applies055MultiplierAboveHalfAds()
        {
            float hipGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 0f, 1f, 0.25f, 1.0f);
            _domain.Reset();
            float adsGain = _domain.ComputeAttenuatedGain(SpatialImpulseKind.FragExplosion, 0f, 1f, 0.85f, 1.0f);

            Assert.AreEqual(1.00f, hipGain, 0.0001f);
            Assert.AreEqual(0.55f, adsGain, 0.0001f);
        }

        [Test]
        public void ReducedMotionZero_MutesAllCameraTrauma()
        {
            float gain = _domain.ComputeAttenuatedGain(
                SpatialImpulseKind.FragExplosion,
                1f,
                cameraMotionScale01: 0f,
                adsAmount01: 0f,
                simTime: 1.0f);

            Assert.AreEqual(0f, gain);
        }

        [Test]
        public void SoftClamp_NeverExceedsComfortCeiling()
        {
            float linearPos = SpatialTraumaImpulseDomain.SoftClamp(0.04f, SpatialTraumaImpulseDomain.MaxPositionOffsetMeters);
            Assert.AreEqual(0.04f, linearPos, 0.0001f);

            float clampedPos = SpatialTraumaImpulseDomain.SoftClamp(100f, SpatialTraumaImpulseDomain.MaxRotationDegrees);
            Assert.LessOrEqual(clampedPos, SpatialTraumaImpulseDomain.MaxRotationDegrees);
            Assert.Greater(clampedPos, SpatialTraumaImpulseDomain.MaxRotationDegrees * 0.8f);

            float clampedNeg = SpatialTraumaImpulseDomain.SoftClamp(-100f, SpatialTraumaImpulseDomain.MaxPositionOffsetMeters);
            Assert.GreaterOrEqual(clampedNeg, -SpatialTraumaImpulseDomain.MaxPositionOffsetMeters);
            Assert.Less(clampedNeg, -SpatialTraumaImpulseDomain.MaxPositionOffsetMeters * 0.8f);

            Assert.AreEqual(0f, SpatialTraumaImpulseDomain.SoftClamp(float.NaN, 1f));
            Assert.AreEqual(0f, SpatialTraumaImpulseDomain.SoftClamp(5f, 0f));
            Assert.AreEqual(1f, SpatialTraumaImpulseDomain.SoftClamp(float.PositiveInfinity, 1f), 0.0001f);
        }

        [Test]
        public void Reset_ClearsThrottleWindow()
        {
            float first = _domain.ComputeAttenuatedGain(SpatialImpulseKind.SignalHuskRoar, 0f, 1f, 0f, 10.0f);
            Assert.Greater(first, 0f);

            float throttled = _domain.ComputeAttenuatedGain(SpatialImpulseKind.SignalHuskRoar, 0f, 1f, 0f, 10.1f);
            Assert.AreEqual(0f, throttled);

            _domain.Reset();
            float afterReset = _domain.ComputeAttenuatedGain(SpatialImpulseKind.SignalHuskRoar, 0f, 1f, 0f, 10.1f);
            Assert.AreEqual(0.85f, afterReset, 0.0001f);
        }
    }
}
