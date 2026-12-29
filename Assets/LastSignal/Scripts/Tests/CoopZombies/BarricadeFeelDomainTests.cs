using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class BarricadeFeelDomainTests
    {
        [Test]
        public void ComputeCrookedPlankLayout_ProducesNonParallelCrookedAndDiagonalAngles()
        {
            uint seedA = BarricadeFeelDomain.HashSocketId("win_01");
            uint seedB = BarricadeFeelDomain.HashSocketId("win_02");

            int diagonalCrossBraceCount = 0;
            var zLayers = new float[6];

            for (int i = 0; i < 6; i++)
            {
                BarricadePlankLayoutOffset plank = BarricadeFeelDomain.ComputeCrookedPlankLayout(seedA, i, 6);
                BarricadePlankLayoutOffset repeat = BarricadeFeelDomain.ComputeCrookedPlankLayout(seedA, i, 6);

                Assert.AreEqual(plank.OffsetX, repeat.OffsetX, 0.0001f);
                Assert.AreEqual(plank.OffsetY, repeat.OffsetY, 0.0001f);
                Assert.AreEqual(plank.OffsetZ, repeat.OffsetZ, 0.0001f);
                Assert.AreEqual(plank.RollDegZ, repeat.RollDegZ, 0.0001f);

                float absRoll = Math.Abs(plank.RollDegZ);
                Assert.GreaterOrEqual(absRoll, 4.0f, $"Plank {i} must not sit flat horizontal.");
                Assert.LessOrEqual(absRoll, 18.0f, $"Plank {i} tilt must stay realistic inside frame.");
                if (absRoll >= 11.0f)
                    diagonalCrossBraceCount++;

                Assert.GreaterOrEqual(plank.OffsetZ, -0.058f);
                Assert.LessOrEqual(plank.OffsetZ, 0.064f);
                zLayers[i] = plank.OffsetZ;
            }

            Assert.GreaterOrEqual(diagonalCrossBraceCount, 2,
                "Expected at least two prominent diagonal cross-brace planks per window.");

            for (int i = 0; i < 6; i++)
            {
                for (int j = i + 1; j < 6; j++)
                {
                    Assert.GreaterOrEqual(
                        Math.Abs(zLayers[i] - zLayers[j]),
                        0.004f,
                        $"Planks {i} and {j} must not occupy coplanar Z depth.");
                }
            }

            BarricadePlankLayoutOffset w1 = BarricadeFeelDomain.ComputeCrookedPlankLayout(seedA, 2, 6);
            BarricadePlankLayoutOffset w2 = BarricadeFeelDomain.ComputeCrookedPlankLayout(seedB, 2, 6);
            Assert.AreNotEqual(w1.RollDegZ, w2.RollDegZ, "Different window socket IDs should vary plank orientation.");
        }

        [Test]
        public void EvaluateRepairFlyIn_AcceleratesBeforeImpactAndBouncesAfterImpact()
        {
            BarricadeFeelDomain.EvaluateRepairFlyIn(0f, out float startAlpha, out float startZ, out float startRoll, out bool startImpact);
            Assert.IsFalse(startImpact);
            Assert.AreEqual(0f, startAlpha, 0.0001f);
            Assert.AreEqual(0f, startZ, 0.0001f);
            Assert.AreEqual(0f, startRoll, 0.0001f);

            BarricadeFeelDomain.EvaluateRepairFlyIn(0.28f, out float midAlpha, out float midZ, out float _, out bool midImpact);
            Assert.IsFalse(midImpact);
            Assert.Less(midAlpha, 0.25f, "Magnetic pull-in should accelerate sharply instead of easing out early.");
            Assert.AreEqual(0f, midZ, 0.0001f);

            BarricadeFeelDomain.EvaluateRepairFlyIn(0.62f, out float postAlpha, out float postZ, out float _, out bool postImpact);
            Assert.IsTrue(postImpact);
            Assert.AreEqual(1f, postAlpha, 0.0001f);
            Assert.Greater(Math.Abs(postZ), 0.001f, "Slam impact must produce measurable Z over-travel recoil.");

            BarricadeFeelDomain.EvaluateRepairFlyIn(1f, out float endAlpha, out float endZ, out float endRoll, out bool endImpact);
            Assert.IsTrue(endImpact);
            Assert.AreEqual(1f, endAlpha, 0.0001f);
            Assert.AreEqual(0f, endZ, 0.0001f);
            Assert.AreEqual(0f, endRoll, 0.0001f);
        }

        [Test]
        public void ComputeRepairSlamPitch_EscalatesFromFirstToFinalPlankWithinBounds()
        {
            uint seed = BarricadeFeelDomain.HashSocketId("win_03");
            float first = BarricadeFeelDomain.ComputeRepairSlamPitch(1, 6, seed);
            float mid = BarricadeFeelDomain.ComputeRepairSlamPitch(3, 6, seed);
            float last = BarricadeFeelDomain.ComputeRepairSlamPitch(6, 6, seed);

            Assert.Greater(mid, first);
            Assert.Greater(last, mid);
            Assert.GreaterOrEqual(first, 0.85f);
            Assert.LessOrEqual(last, 1.20f);
        }

        [Test]
        public void ComputeRepairCameraKick_RespectsDistanceMotionScaleAndFinalSealBoost()
        {
            BarricadeFeelDomain.ComputeRepairCameraKick(2, 6, 1f, 1f, 1.2f, out float pMid, out float rMid);
            BarricadeFeelDomain.ComputeRepairCameraKick(6, 6, 1f, 1f, 1.2f, out float pSeal, out float rSeal);
            Assert.Less(pMid, 0f);
            Assert.Greater(rMid, 0f);
            Assert.Greater(Math.Abs(pSeal), Math.Abs(pMid), "6/6 final seal slam must kick harder than mid-plank repair.");
            Assert.Greater(Math.Abs(rSeal), Math.Abs(rMid));

            BarricadeFeelDomain.ComputeRepairCameraKick(6, 6, 1f, 0f, 1.2f, out float pZeroScale, out float rZeroScale);
            Assert.AreEqual(0f, pZeroScale);
            Assert.AreEqual(0f, rZeroScale);

            BarricadeFeelDomain.ComputeRepairCameraKick(6, 6, 1f, 1f, 6.0f, out float pFar, out float rFar);
            Assert.AreEqual(0f, pFar);
            Assert.AreEqual(0f, rFar);
        }

        [Test]
        public void SpatialTraumaImpulseDomain_SupportsBarricadeSlamAndTearSpecs()
        {
            var domain = new SpatialTraumaImpulseDomain();

            SpatialImpulseSpec slam = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.BarricadePlankSlam);
            SpatialImpulseSpec tear = SpatialTraumaImpulseDomain.GetSpec(SpatialImpulseKind.BarricadePlankTear);

            Assert.Greater(slam.BaseAmplitude, 0f);
            Assert.Greater(tear.BaseAmplitude, slam.BaseAmplitude);
            Assert.Greater(tear.MaxRadiusMeters, slam.MaxRadiusMeters);

            float nearSlam = domain.ComputeAttenuatedGain(SpatialImpulseKind.BarricadePlankSlam, 1.0f, 1f, 0f, 10.0f);
            float farSlam = domain.ComputeAttenuatedGain(SpatialImpulseKind.BarricadePlankSlam, 8.0f, 1f, 0f, 11.0f);
            float mutedTear = domain.ComputeAttenuatedGain(SpatialImpulseKind.BarricadePlankTear, 0.5f, 0f, 0f, 10.0f);

            Assert.Greater(nearSlam, 0f);
            Assert.AreEqual(0f, farSlam);
            Assert.AreEqual(0f, mutedTear);
        }
    }
}
