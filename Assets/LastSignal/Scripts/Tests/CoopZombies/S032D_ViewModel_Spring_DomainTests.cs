using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032D_ViewModel_Spring_DomainTests
    {
        private WeaponRecoilSpringDomain _spring;
        private WeaponSpringConfig _rifleCfg;

        [SetUp]
        public void SetUp()
        {
            _spring = new WeaponRecoilSpringDomain();
            _rifleCfg = new WeaponSpringConfig(250f, 23f, -0.060f, 7.0f, 2.2f, 0.45f, 1.0f);
        }

        [Test]
        public void ShotImpulse_KicksBackwardFastAndSettlesWithinHalfSecond()
        {
            _spring.ApplyShotImpulse(_rifleCfg, adsAmount01: 0f, signedJitterNeg1To1: 0.5f);

            _spring.Step(0.015f, _rifleCfg);
            _spring.Step(0.015f, _rifleCfg);
            Assert.Less(_spring.PosZ, -0.02f, "Weapon must kick backward sharply within 30ms.");
            Assert.Greater(_spring.PitchDeg, 1.5f, "Weapon must kick upward in pitch within 30ms.");

            for (int i = 0; i < 35; i++)
                _spring.Step(0.016f, _rifleCfg);

            Assert.Less(Math.Abs(_spring.PosZ), 0.002f, "Spring must settle cleanly within ~0.55s.");
            Assert.Less(Math.Abs(_spring.PitchDeg), 0.15f);
            Assert.Less(Math.Abs(_spring.YawDeg), 0.15f);
            Assert.Less(Math.Abs(_spring.RollDeg), 0.15f);
        }

        [Test]
        public void Spring_RemainsNumericallyStableUnderFrameHitch()
        {
            float[] stepSizes = { 0.004f, 0.008f, 0.016f, 0.050f, 0.100f };
            for (int s = 0; s < stepSizes.Length; s++)
            {
                _spring.Reset();
                _spring.ApplyShotImpulse(_rifleCfg, 0f, -1f);

                for (int i = 0; i < 40; i++)
                    _spring.Step(stepSizes[s], _rifleCfg);

                Assert.IsFalse(float.IsNaN(_spring.PosZ));
                Assert.IsFalse(float.IsInfinity(_spring.PitchDeg));
                Assert.IsFalse(float.IsNaN(_spring.RollDeg));
                Assert.IsFalse(float.IsInfinity(_spring.PosY));
            }

            _spring.Reset();
            _spring.ApplyShotImpulse(_rifleCfg, 0f, -1f);
            for (int i = 0; i < 20; i++)
                _spring.Step(0.100f, _rifleCfg);

            Assert.Less(Math.Abs(_spring.PitchDeg), 1.0f);
        }

        [Test]
        public void AdsMode_ScalesKickDownByAdsFactor()
        {
            var hipSpring = new WeaponRecoilSpringDomain();
            var adsSpring = new WeaponRecoilSpringDomain();

            hipSpring.ApplyShotImpulse(_rifleCfg, 0f, 1f);
            adsSpring.ApplyShotImpulse(_rifleCfg, 1f, 1f);

            hipSpring.Step(0.02f, _rifleCfg);
            adsSpring.Step(0.02f, _rifleCfg);

            Assert.Less(Math.Abs(adsSpring.PosZ), Math.Abs(hipSpring.PosZ) * 0.55f);
            Assert.Less(Math.Abs(adsSpring.PitchDeg), Math.Abs(hipSpring.PitchDeg) * 0.55f);
        }

        [Test]
        public void AllSevenWeaponPresets_ResolveDistinctBallisticProfiles()
        {
            WeaponSpringConfig pistol = WeaponSpringConfig.GetPresetForWeapon(new WeaponId("wpn_m9_9mm"));
            WeaponSpringConfig revolver = WeaponSpringConfig.GetPresetForWeapon(new WeaponId("wpn_357_revolver"));
            WeaponSpringConfig smg = WeaponSpringConfig.GetPresetForWeapon(new WeaponId("wpn_compact_45"));
            WeaponSpringConfig ar = WeaponSpringConfig.GetPresetForWeapon(new WeaponId("wpn_ar556_carbine"));
            WeaponSpringConfig shotgun = WeaponSpringConfig.GetPresetForWeapon(new WeaponId("wpn_m870_pump"));
            WeaponSpringConfig dmr = WeaponSpringConfig.GetPresetForWeapon(new WeaponId("wpn_mk14_scout"));
            WeaponSpringConfig wonder = WeaponSpringConfig.GetPresetForWeapon(new WeaponId("wpn_arc_disruptor"));

            Assert.AreEqual(280f, pistol.Stiffness);
            Assert.AreEqual(0.65f, pistol.CameraPunchScale);
            Assert.AreEqual(320f, smg.Stiffness);
            Assert.AreEqual(0.70f, smg.CameraPunchScale);
            Assert.AreEqual(250f, ar.Stiffness);
            Assert.AreEqual(1.00f, ar.CameraPunchScale);
            Assert.AreEqual(190f, shotgun.Stiffness);
            Assert.AreEqual(13.5f, shotgun.KickPitchDegrees);
            Assert.AreEqual(1.35f, shotgun.CameraPunchScale);
            Assert.AreEqual(220f, dmr.Stiffness);
            Assert.AreEqual(1.15f, dmr.CameraPunchScale);
            Assert.AreEqual(240f, wonder.Stiffness);
            Assert.AreEqual(0.90f, wonder.CameraPunchScale);
            Assert.Greater(revolver.KickPitchDegrees, pistol.KickPitchDegrees);
        }

        [Test]
        public void LandingDipAndSprintTransitionRoll_ApplyBoundedInertiaAndSettleToZero()
        {
            _spring.ApplyLandingDip(-8.5f);
            for (int i = 0; i < 6; i++)
                _spring.Step(0.016f, _rifleCfg);

            Assert.Less(_spring.PosY, -0.015f);
            Assert.GreaterOrEqual(_spring.PosY, -0.045f);

            for (int i = 0; i < 40; i++)
                _spring.Step(0.016f, _rifleCfg);

            Assert.AreEqual(0f, _spring.PosY, 0.001f);

            _spring.ApplySprintTransitionRoll(true);
            _spring.Step(0.016f, _rifleCfg);
            _spring.Step(0.016f, _rifleCfg);
            Assert.Less(_spring.RollDeg, -0.5f);

            for (int i = 0; i < 40; i++)
                _spring.Step(0.016f, _rifleCfg);

            Assert.AreEqual(0f, _spring.RollDeg, 0.05f);
        }
    }
}
