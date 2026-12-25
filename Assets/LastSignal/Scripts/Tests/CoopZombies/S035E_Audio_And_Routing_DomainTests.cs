using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S035E_Audio_And_Routing_DomainTests
    {
        [Test]
        public void EvaluateOcclusion_MapsObstacleHits_ToExactCutoffAndVolumeCurves()
        {
            AcousticOcclusionResult negativeHits = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(-2, 10f, 0);
            Assert.IsTrue(negativeHits.ShouldSampleRay);
            Assert.AreEqual(22000f, negativeHits.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(1.00f, negativeHits.VolumeScale01, 1e-4f);

            AcousticOcclusionResult clear = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(0, 12f, 0);
            Assert.IsTrue(clear.ShouldSampleRay);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearCutoffHz, clear.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearVolumeScale01, clear.VolumeScale01, 1e-4f);

            AcousticOcclusionResult oneWall = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(1, 12f, 3);
            Assert.IsTrue(oneWall.ShouldSampleRay);
            Assert.AreEqual(2600f, oneWall.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(0.58f, oneWall.VolumeScale01, 1e-4f);

            AcousticOcclusionResult twoWalls = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(2, 12f, 11);
            Assert.IsTrue(twoWalls.ShouldSampleRay);
            Assert.AreEqual(950f, twoWalls.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(0.28f, twoWalls.VolumeScale01, 1e-4f);

            AcousticOcclusionResult fourWalls = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(4, 18f, 5);
            Assert.IsTrue(fourWalls.ShouldSampleRay);
            Assert.AreEqual(950f, fourWalls.LowPassCutoffHz, 1e-3f);
            Assert.AreEqual(0.28f, fourWalls.VolumeScale01, 1e-4f);
        }

        [Test]
        public void EvaluateOcclusion_EnforcesMax12SimultaneousVoicesCap()
        {
            Assert.AreEqual(12, AcousticOcclusionAndRoutingDomain.MaxSimultaneousOccludedVoices);

            for (int voiceIndex = 0; voiceIndex < AcousticOcclusionAndRoutingDomain.MaxSimultaneousOccludedVoices; voiceIndex++)
            {
                Assert.IsTrue(
                    AcousticOcclusionAndRoutingDomain.ShouldSampleOcclusionRay(15f, voiceIndex),
                    $"Voice slot {voiceIndex} should be eligible for occlusion raycasting.");

                AcousticOcclusionResult sampled = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(2, 15f, voiceIndex);
                Assert.IsTrue(sampled.ShouldSampleRay);
                Assert.AreEqual(950f, sampled.LowPassCutoffHz, 1e-3f);
            }

            int[] overflowIndices = { -1, 12, 13, 24 };
            for (int i = 0; i < overflowIndices.Length; i++)
            {
                int slot = overflowIndices[i];
                Assert.IsFalse(AcousticOcclusionAndRoutingDomain.ShouldSampleOcclusionRay(10f, slot));

                AcousticOcclusionResult bypassed = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(2, 10f, slot);
                Assert.IsFalse(bypassed.ShouldSampleRay);
                Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearCutoffHz, bypassed.LowPassCutoffHz, 1e-3f);
                Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearVolumeScale01, bypassed.VolumeScale01, 1e-4f);
            }
        }

        [Test]
        public void EvaluateOcclusion_Enforces32MeterCullingDistance()
        {
            Assert.AreEqual(32f, AcousticOcclusionAndRoutingDomain.MaxOcclusionCheckDistanceMeters, 1e-4f);

            Assert.IsTrue(AcousticOcclusionAndRoutingDomain.ShouldSampleOcclusionRay(0f, 0));
            Assert.IsTrue(AcousticOcclusionAndRoutingDomain.ShouldSampleOcclusionRay(16f, 0));
            Assert.IsTrue(AcousticOcclusionAndRoutingDomain.ShouldSampleOcclusionRay(32f, 0));

            float[] outOfRangeDistances = { -0.01f, 32.01f, 64f, float.NaN, float.PositiveInfinity, float.NegativeInfinity };
            for (int i = 0; i < outOfRangeDistances.Length; i++)
            {
                float dist = outOfRangeDistances[i];
                Assert.IsFalse(AcousticOcclusionAndRoutingDomain.ShouldSampleOcclusionRay(dist, 0));

                AcousticOcclusionResult culled = AcousticOcclusionAndRoutingDomain.EvaluateOcclusion(2, dist, 0);
                Assert.IsFalse(culled.ShouldSampleRay);
                Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearCutoffHz, culled.LowPassCutoffHz, 1e-3f);
                Assert.AreEqual(AcousticOcclusionAndRoutingDomain.ClearVolumeScale01, culled.VolumeScale01, 1e-4f);
            }
        }

        [Test]
        public void RoutingAndStaggerHelpers_AreDeterministicAndWithinBudget()
        {
            Assert.AreEqual(0f, AcousticOcclusionAndRoutingDomain.ComputeNormalizedOcclusion01(0), 1e-5f);
            Assert.AreEqual(0.55f, AcousticOcclusionAndRoutingDomain.ComputeNormalizedOcclusion01(1), 1e-5f);
            Assert.AreEqual(1.0f, AcousticOcclusionAndRoutingDomain.ComputeNormalizedOcclusion01(2), 1e-5f);
            Assert.AreEqual(1.0f, AcousticOcclusionAndRoutingDomain.ComputeNormalizedOcclusion01(5), 1e-5f);

            float prevOffset = -1f;
            for (int slot = 0; slot < AcousticOcclusionAndRoutingDomain.MaxSimultaneousOccludedVoices; slot++)
            {
                float offset = AcousticOcclusionAndRoutingDomain.ComputeStaggeredPhaseOffsetSeconds(slot);
                Assert.Greater(offset, prevOffset);
                Assert.Less(offset, AcousticOcclusionAndRoutingDomain.OcclusionSampleIntervalSeconds);
                prevOffset = offset;
            }

            Assert.AreEqual(0f, AcousticOcclusionAndRoutingDomain.ComputeSmoothingAlpha(0f), 1e-6f);
            Assert.AreEqual(0f, AcousticOcclusionAndRoutingDomain.ComputeSmoothingAlpha(-0.1f), 1e-6f);
            float alpha = AcousticOcclusionAndRoutingDomain.ComputeSmoothingAlpha(0.016f);
            Assert.Greater(alpha, 0f);
            Assert.Less(alpha, 1f);

            Assert.AreEqual(ArenaFogMood.AshCreekIndustrial, AcousticOcclusionAndRoutingDomain.GetDefaultFogMood(ArenaMapId.AshCreek));
            Assert.AreEqual(ArenaFogMood.PineRidgeForest, AcousticOcclusionAndRoutingDomain.GetDefaultFogMood(ArenaMapId.PineRidgeMill));
            Assert.AreEqual(ArenaFogMood.BlackwaterClinic, AcousticOcclusionAndRoutingDomain.GetDefaultFogMood(ArenaMapId.BlackwaterClinic));

            Assert.AreEqual("CZ_Arena_AshCreek", AcousticOcclusionAndRoutingDomain.GetCanonicalSceneName(ArenaMapId.AshCreek));
            Assert.AreEqual("CZ_Arena_PineRidgeMill", AcousticOcclusionAndRoutingDomain.GetCanonicalSceneName(ArenaMapId.PineRidgeMill));
            Assert.AreEqual("CZ_Arena_BlackwaterClinic", AcousticOcclusionAndRoutingDomain.GetCanonicalSceneName(ArenaMapId.BlackwaterClinic));
        }
    }
}
