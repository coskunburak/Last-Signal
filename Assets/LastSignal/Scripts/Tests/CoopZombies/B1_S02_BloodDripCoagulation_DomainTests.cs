using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class B1_S02_BloodDripCoagulation_DomainTests
    {
        [Test]
        public void IsVerticalWallSurface_DistinguishesWallsFromFloorsAndCeilings()
        {
            Assert.IsTrue(BloodDripAndCoagulationDomain.IsVerticalWallSurface(0.0f));
            Assert.IsTrue(BloodDripAndCoagulationDomain.IsVerticalWallSurface(0.35f));
            Assert.IsTrue(BloodDripAndCoagulationDomain.IsVerticalWallSurface(-0.42f));

            Assert.IsFalse(BloodDripAndCoagulationDomain.IsVerticalWallSurface(1.0f));
            Assert.IsFalse(BloodDripAndCoagulationDomain.IsVerticalWallSurface(-1.0f));
            Assert.IsFalse(BloodDripAndCoagulationDomain.IsVerticalWallSurface(0.65f));
            Assert.IsFalse(BloodDripAndCoagulationDomain.IsVerticalWallSurface(float.NaN));
            Assert.IsFalse(BloodDripAndCoagulationDomain.IsVerticalWallSurface(float.PositiveInfinity));
        }

        [Test]
        public void EvaluateGravityDripProgress01_StartsZero_DeceleratesMonotonically_ReachesOne_GuardsNaN()
        {
            Assert.AreEqual(0f, BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(0f, 2.4f));
            Assert.AreEqual(0f, BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(-1f, 2.4f));
            Assert.AreEqual(0f, BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(float.NaN, 2.4f));
            Assert.AreEqual(0f, BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(1.0f, float.NaN));

            float pQuarter = BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(0.6f, 2.4f);
            float pHalf = BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(1.2f, 2.4f);
            float pThreeQuarter = BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(1.8f, 2.4f);
            float pFull = BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(2.4f, 2.4f);
            float pOver = BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(5.0f, 2.4f);

            Assert.Greater(pQuarter, 0f);
            Assert.Greater(pHalf, pQuarter);
            Assert.Greater(pThreeQuarter, pHalf);
            Assert.AreEqual(1f, pFull, 1e-5f);
            Assert.AreEqual(1f, pOver, 1e-5f);

            // Viscous deceleration: first half gains more than second half
            Assert.Greater(pHalf, 0.5f);
            Assert.Greater(pQuarter, pHalf - pQuarter);
        }

        [Test]
        public void EvaluateCoagulationDryProgress01_HoldsWetThenDriesSmoothly()
        {
            Assert.AreEqual(0f, BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(0f, 12f, 22f));
            Assert.AreEqual(0f, BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(12f, 12f, 22f));
            Assert.AreEqual(0f, BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(float.NaN, 12f, 22f));

            float pEarlyDry = BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(17f, 12f, 22f);
            float pMidDry = BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(23f, 12f, 22f);
            float pLateDry = BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(29f, 12f, 22f);
            float pFullDry = BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(34f, 12f, 22f);

            Assert.Greater(pEarlyDry, 0f);
            Assert.AreEqual(0.5f, pMidDry, 1e-4f);
            Assert.Greater(pLateDry, pMidDry);
            Assert.AreEqual(1f, pFullDry, 1e-5f);
        }

        [Test]
        public void ShouldSpawnWallBasePuddle_RespectsHeightProgressAndSingleShotGuards()
        {
            Assert.IsTrue(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(1.1f, 0.85f, alreadySpawned: false));
            Assert.IsTrue(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(1.85f, 1.0f, alreadySpawned: false));

            Assert.IsFalse(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(1.1f, 0.84f, alreadySpawned: false));
            Assert.IsFalse(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(1.1f, 0.95f, alreadySpawned: true));
            Assert.IsFalse(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(0.05f, 0.95f, alreadySpawned: false));
            Assert.IsFalse(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(2.20f, 0.95f, alreadySpawned: false));
            Assert.IsFalse(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(float.NaN, 0.95f, alreadySpawned: false));
            Assert.IsFalse(BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(1.1f, float.NaN, alreadySpawned: false));
        }
    }
}
