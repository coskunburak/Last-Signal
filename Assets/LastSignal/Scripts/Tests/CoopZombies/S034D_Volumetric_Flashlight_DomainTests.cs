using NUnit.Framework;
using LastSignal.CoopZombies.Domain;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S034D_Volumetric_Flashlight_DomainTests
    {
        private TacticalFlashlightDomain _domain;

        [SetUp]
        public void SetUp()
        {
            _domain = new TacticalFlashlightDomain();
        }

        [Test]
        public void TryToggle_RespectsDebounceCooldown()
        {
            Assert.IsTrue(_domain.IsOn);
            Assert.IsTrue(_domain.TryToggle(1.00f));
            Assert.IsFalse(_domain.IsOn);
            Assert.IsFalse(_domain.TryToggle(1.05f));
            Assert.IsFalse(_domain.IsOn);
            Assert.IsTrue(_domain.TryToggle(1.20f));
            Assert.IsTrue(_domain.IsOn);
        }

        [Test]
        public void SetEnabled_AndReset_RestoreDefaults()
        {
            _domain.SetEnabled(false);
            Assert.IsFalse(_domain.IsOn);

            _domain.TriggerFault(FlashlightFaultKind.PowerOutagePulse, simTime: 2.0f);
            _domain.Reset(startEnabled: true);

            Assert.IsTrue(_domain.IsOn);
            Assert.AreEqual(FlashlightFaultKind.None, _domain.ActiveFault);
            FlashlightOutputState output = _domain.Evaluate(2.10f, adsAmount01: 0f, disableFlickerAccessibility: false);
            Assert.AreEqual(1.00f, output.IntensityMultiplier, 0.0001f);
        }

        [Test]
        public void Evaluate_WhenDisabled_OutputsZeroIntensityAndScatter()
        {
            _domain.SetEnabled(false);
            FlashlightOutputState output = _domain.Evaluate(1.0f, adsAmount01: 0.5f, disableFlickerAccessibility: false);

            Assert.IsFalse(output.IsEnabled);
            Assert.AreEqual(0f, output.IntensityMultiplier, 0.0001f);
            Assert.AreEqual(0f, output.VolumetricScatter, 0.0001f);
        }

        [Test]
        public void Evaluate_TightensBeamAndExtendsRangeInAds()
        {
            FlashlightOutputState hip = _domain.Evaluate(1.0f, adsAmount01: 0f, disableFlickerAccessibility: false);
            FlashlightOutputState ads = _domain.Evaluate(1.0f, adsAmount01: 1f, disableFlickerAccessibility: false);

            Assert.IsTrue(hip.IsEnabled);
            Assert.IsTrue(ads.IsEnabled);
            Assert.AreEqual(TacticalFlashlightDomain.HipSpotAngleDegrees, hip.SpotAngleDegrees, 0.001f);
            Assert.AreEqual(TacticalFlashlightDomain.AdsSpotAngleDegrees, ads.SpotAngleDegrees, 0.001f);
            Assert.AreEqual(TacticalFlashlightDomain.HipRangeMeters, hip.RangeMeters, 0.001f);
            Assert.AreEqual(TacticalFlashlightDomain.AdsRangeMeters, ads.RangeMeters, 0.001f);
            Assert.Less(ads.SpotAngleDegrees, hip.SpotAngleDegrees);
            Assert.Greater(ads.RangeMeters, hip.RangeMeters);
            Assert.Greater(ads.IntensityMultiplier, hip.IntensityMultiplier);
            Assert.Greater(ads.VolumetricScatter, hip.VolumetricScatter);
        }

        [Test]
        public void TriggerFault_MeleeHitJolt_DipsSharplyAndRecovers()
        {
            _domain.TriggerFault(FlashlightFaultKind.MeleeHitJolt, simTime: 2.00f);

            FlashlightOutputState peakDip = _domain.Evaluate(2.036f, adsAmount01: 0f, disableFlickerAccessibility: false);
            FlashlightOutputState recovered = _domain.Evaluate(2.20f, adsAmount01: 0f, disableFlickerAccessibility: false);

            Assert.Less(peakDip.IntensityMultiplier, 0.35f);
            Assert.AreEqual(1.00f, recovered.IntensityMultiplier, 0.001f);
            Assert.AreEqual(FlashlightFaultKind.None, _domain.ActiveFault);
        }

        [Test]
        public void TriggerFault_BossRoarSurge_ProducesTwoDistinctDips()
        {
            _domain.TriggerFault(FlashlightFaultKind.BossRoarSurge, simTime: 3.00f);

            FlashlightOutputState firstDip = _domain.Evaluate(3.108f, adsAmount01: 0f, disableFlickerAccessibility: false);
            FlashlightOutputState midRecover = _domain.Evaluate(3.216f, adsAmount01: 0f, disableFlickerAccessibility: false);
            FlashlightOutputState secondDip = _domain.Evaluate(3.315f, adsAmount01: 0f, disableFlickerAccessibility: false);
            FlashlightOutputState end = _domain.Evaluate(3.50f, adsAmount01: 0f, disableFlickerAccessibility: false);

            Assert.Less(firstDip.IntensityMultiplier, 0.50f);
            Assert.Greater(midRecover.IntensityMultiplier, firstDip.IntensityMultiplier + 0.25f);
            Assert.Less(secondDip.IntensityMultiplier, 0.55f);
            Assert.AreEqual(1.00f, end.IntensityMultiplier, 0.001f);
        }

        [Test]
        public void TriggerFault_PowerOutagePulse_DimsToBrownoutAndRecovers()
        {
            _domain.TriggerFault(FlashlightFaultKind.PowerOutagePulse, simTime: 4.00f);

            FlashlightOutputState brownout = _domain.Evaluate(4.28f, adsAmount01: 0f, disableFlickerAccessibility: false);
            FlashlightOutputState recovered = _domain.Evaluate(4.75f, adsAmount01: 0f, disableFlickerAccessibility: false);

            Assert.AreEqual(0.15f, brownout.IntensityMultiplier, 0.01f);
            Assert.AreEqual(1.00f, recovered.IntensityMultiplier, 0.001f);
        }

        [Test]
        public void AccessibilityDisableFlicker_PreventsDeepStrobeDip()
        {
            _domain.TriggerFault(FlashlightFaultKind.MeleeHitJolt, simTime: 2.0f);
            FlashlightOutputState safeJolt = _domain.Evaluate(2.05f, adsAmount01: 0f, disableFlickerAccessibility: true);
            Assert.GreaterOrEqual(safeJolt.IntensityMultiplier, 0.85f);

            _domain.TriggerFault(FlashlightFaultKind.PowerOutagePulse, simTime: 5.0f);
            for (int i = 0; i <= 14; i++)
            {
                float t = 5.0f + i * 0.05f;
                FlashlightOutputState safeOutage = _domain.Evaluate(t, adsAmount01: 0f, disableFlickerAccessibility: true);
                Assert.GreaterOrEqual(safeOutage.IntensityMultiplier, 0.85f);
            }
        }

        [Test]
        public void GetFogProfile_ReturnsCalibratedProfilesForAllArenaMoods()
        {
            ArenaFogProfileSpec ash = TacticalFlashlightDomain.GetFogProfile(ArenaFogMood.AshCreekIndustrial);
            ArenaFogProfileSpec pine = TacticalFlashlightDomain.GetFogProfile(ArenaFogMood.PineRidgeForest);
            ArenaFogProfileSpec clinic = TacticalFlashlightDomain.GetFogProfile(ArenaFogMood.BlackwaterClinic);

            Assert.AreEqual(0.028f, ash.Density, 0.0001f);
            Assert.AreEqual(0.66f, ash.Anisotropy, 0.0001f);
            Assert.AreEqual(55f, ash.MaxDistanceMeters, 0.001f);

            Assert.AreEqual(0.034f, pine.Density, 0.0001f);
            Assert.AreEqual(0.68f, pine.Anisotropy, 0.0001f);
            Assert.AreEqual(60f, pine.MaxDistanceMeters, 0.001f);

            Assert.AreEqual(0.030f, clinic.Density, 0.0001f);
            Assert.AreEqual(0.62f, clinic.Anisotropy, 0.0001f);
            Assert.AreEqual(42f, clinic.MaxDistanceMeters, 0.001f);

            Assert.LessOrEqual(ash.MaxDistanceMeters, 60f);
            Assert.LessOrEqual(pine.MaxDistanceMeters, 60f);
            Assert.LessOrEqual(clinic.MaxDistanceMeters, 60f);
        }
    }
}
