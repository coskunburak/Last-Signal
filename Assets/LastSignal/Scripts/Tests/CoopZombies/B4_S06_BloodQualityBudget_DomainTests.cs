using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class B4_S06_BloodQualityBudget_DomainTests
    {
        [Test]
        public void GetBudget_EnforcesMonotonicCapsAndPersistenceAcrossLowMediumHigh()
        {
            BloodQualityBudgetSpec low = BloodQualityBudgetDomain.GetBudget(LightingQualityPreset.Low);
            BloodQualityBudgetSpec med = BloodQualityBudgetDomain.GetBudget(LightingQualityPreset.Medium);
            BloodQualityBudgetSpec high = BloodQualityBudgetDomain.GetBudget(LightingQualityPreset.High);

            Assert.AreEqual(24, low.TotalMaxActiveDecals);
            Assert.AreEqual(12, low.MaxPrimaryDecals);
            Assert.AreEqual(12, low.MaxDripDecals);
            Assert.AreEqual(0, low.MaxWallDripDecals);
            Assert.AreEqual(0, low.MaxBleedTrailDecals);
            Assert.AreEqual(15.0f, low.DefaultHoldDurationSec, 1e-4f);
            Assert.AreEqual(5.0f, low.DefaultFadeDurationSec, 1e-4f);
            Assert.IsFalse(low.WallDripsEnabled);
            Assert.IsFalse(low.BleedTrailsEnabled);
            Assert.IsTrue(low.BallisticSplatterEnabled);

            Assert.AreEqual(60, med.TotalMaxActiveDecals);
            Assert.AreEqual(16, med.MaxPrimaryDecals);
            Assert.AreEqual(20, med.MaxDripDecals);
            Assert.AreEqual(12, med.MaxWallDripDecals);
            Assert.AreEqual(12, med.MaxBleedTrailDecals);
            Assert.AreEqual(30.0f, med.DefaultHoldDurationSec, 1e-4f);
            Assert.AreEqual(10.0f, med.DefaultFadeDurationSec, 1e-4f);
            Assert.IsTrue(med.WallDripsEnabled);
            Assert.IsTrue(med.BleedTrailsEnabled);

            Assert.AreEqual(120, high.TotalMaxActiveDecals);
            Assert.AreEqual(24, high.MaxPrimaryDecals);
            Assert.AreEqual(36, high.MaxDripDecals);
            Assert.AreEqual(24, high.MaxWallDripDecals);
            Assert.AreEqual(36, high.MaxBleedTrailDecals);
            Assert.AreEqual(45.0f, high.DefaultHoldDurationSec, 1e-4f);
            Assert.AreEqual(15.0f, high.DefaultFadeDurationSec, 1e-4f);
            Assert.IsTrue(high.WallDripsEnabled);
            Assert.IsTrue(high.BleedTrailsEnabled);

            Assert.Less(low.TotalMaxActiveDecals, med.TotalMaxActiveDecals);
            Assert.Less(med.TotalMaxActiveDecals, high.TotalMaxActiveDecals);
            Assert.Less(low.DefaultHoldDurationSec, med.DefaultHoldDurationSec);
            Assert.Less(med.DefaultHoldDurationSec, high.DefaultHoldDurationSec);
        }
    }
}
