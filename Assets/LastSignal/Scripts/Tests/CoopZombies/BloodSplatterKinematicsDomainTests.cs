using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class BloodSplatterKinematicsDomainTests
    {
        [Test]
        public void SelectArchetype_ConsecutiveSeedsProduceDistinctPatterns_AndHandleInvalidSeverity()
        {
            int prev = -1;
            int distinctCount = 0;
            bool[] seen = new bool[6];

            for (uint s = 1; s <= 12; s++)
            {
                BloodBurstArchetype arch = BloodSplatterKinematicsDomain.SelectArchetype(
                    severityTier: (int)(s % 3u),
                    seed: BloodSplatterKinematicsDomain.MixSeed(0x12345678u, (int)s),
                    previousArchetype: prev);
                Assert.That((int)arch, Is.Not.EqualTo(prev), "Consecutive archetype must not repeat.");
                if (!seen[(int)arch])
                {
                    seen[(int)arch] = true;
                    distinctCount++;
                }
                prev = (int)arch;
            }

            Assert.That(distinctCount, Is.GreaterThanOrEqualTo(4),
                "Across varied hits/kills, at least 4 distinct blood burst archetypes must appear.");
            Assert.That(Enum.IsDefined(typeof(BloodBurstArchetype),
                BloodSplatterKinematicsDomain.SelectArchetype(-5, 0u)), Is.True);
        }

        [Test]
        public void GenerateBurstParticles_BreaksSymmetry_MaintainsExitDominance_CoversAtlasAndPowerLawSizes()
        {
            var bufferA = new BloodParticleEmissionSample[64];
            var bufferB = new BloodParticleEmissionSample[64];
            var exitDir = new Float3(0f, 0f, 1f);
            var normal = new Float3(0f, 0f, -1f);

            int countA = BloodSplatterKinematicsDomain.GenerateBurstParticles(
                BloodBurstArchetype.ArterialWhipArc,
                normal,
                exitDir,
                severityTier: 2,
                seed: 0x11223344u,
                bufferA);

            int countB = BloodSplatterKinematicsDomain.GenerateBurstParticles(
                BloodBurstArchetype.AsymmetricLateralShear,
                normal,
                exitDir,
                severityTier: 2,
                seed: 0x55667788u,
                bufferB);

            Assert.That(countA, Is.InRange(30, 64));
            Assert.That(countB, Is.InRange(30, 64));

            float exitDotSum = 0f;
            float minSize = float.MaxValue;
            float maxSize = 0f;
            bool[] tilesSeen = new bool[BloodSplatterKinematicsDomain.SplatterAtlasTileCount];
            int distinctVelocityVectors = 0;

            for (int i = 0; i < countA; i++)
            {
                BloodParticleEmissionSample s = bufferA[i];
                Assert.That(s.Velocity.IsFinite, Is.True);
                Assert.That(s.PositionOffset.IsFinite, Is.True);
                Assert.That(float.IsNaN(s.SizeMeters) || float.IsInfinity(s.SizeMeters), Is.False);
                Assert.That(s.AtlasTileIndex, Is.InRange(0, BloodSplatterKinematicsDomain.SplatterAtlasTileCount - 1));
                tilesSeen[s.AtlasTileIndex] = true;

                exitDotSum += s.Velocity.Z;
                if (s.SizeMeters < minSize) minSize = s.SizeMeters;
                if (s.SizeMeters > maxSize) maxSize = s.SizeMeters;

                if ((s.Velocity - bufferB[i].Velocity).Magnitude > 0.25f)
                    distinctVelocityVectors++;
            }

            Assert.That(exitDotSum, Is.GreaterThan(0f), "Net burst momentum must fire through exit direction away from shooter.");
            Assert.That(maxSize, Is.GreaterThan(minSize * 2.5f), "Power-law size spread must include crisp micro-droplets and medium splashes.");
            Assert.That(maxSize, Is.LessThanOrEqualTo(0.45f), "Mist/splash sizes must stay controlled rather than giant balloons.");
            Assert.That(distinctVelocityVectors, Is.GreaterThan(countA / 2), "Different archetypes & seeds must emit substantially different bursts.");

            int tileVariety = 0;
            for (int t = 0; t < tilesSeen.Length; t++)
            {
                if (tilesSeen[t]) tileVariety++;
            }
            Assert.That(tileVariety, Is.GreaterThanOrEqualTo(6));
        }

        [Test]
        public void GenerateBurstParticles_GuardsNaN_AndAllocatesZeroBytesInSteadyState()
        {
            var buffer = new BloodParticleEmissionSample[64];
            var nanVec = new Float3(float.NaN, float.PositiveInfinity, float.NegativeInfinity);

            int nanCount = BloodSplatterKinematicsDomain.GenerateBurstParticles(
                BloodBurstArchetype.ExplosiveVaporCloud,
                nanVec,
                nanVec,
                severityTier: 1,
                seed: 0u,
                buffer);
            Assert.That(nanCount, Is.GreaterThan(0));
            for (int i = 0; i < nanCount; i++)
            {
                Assert.That(buffer[i].Velocity.IsFinite, Is.True);
                Assert.That(buffer[i].PositionOffset.IsFinite, Is.True);
            }

            // Warmup all archetypes, severity tiers, and Tier-1 JIT promotion (>30 calls) before measuring steady-state GC.
            for (int w = 0; w < 64; w++)
            {
                uint warmSeed = BloodSplatterKinematicsDomain.MixSeed(0x9E3779B9u, w);
                BloodBurstArchetype warmArch = (BloodBurstArchetype)(w % 6);
                _ = BloodSplatterKinematicsDomain.SelectArchetype(w % 3, warmSeed);
                BloodSplatterKinematicsDomain.GenerateBurstParticles(
                    warmArch, new Float3(0f, 0f, -1f), new Float3(0f, 0f, 1f), w % 3, warmSeed, buffer);
                _ = BloodSplatterKinematicsDomain.SelectFloorDecalTile(warmSeed, (w & 1) == 0);
            }
            _ = GC.GetAllocatedBytesForCurrentThread();

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            int totalEmitted = 0;
            for (int iter = 0; iter < 500; iter++)
            {
                uint seed = BloodSplatterKinematicsDomain.MixSeed(0x9E3779B9u, iter);
                BloodBurstArchetype arch = BloodSplatterKinematicsDomain.SelectArchetype(iter % 3, seed);
                totalEmitted += BloodSplatterKinematicsDomain.GenerateBurstParticles(
                    arch,
                    new Float3(0f, 0f, -1f),
                    new Float3(0f, 0f, 1f),
                    iter % 3,
                    seed,
                    buffer);
                BloodSplatterKinematicsDomain.SelectFloorDecalTile(seed, (iter & 1) == 0);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            long allocated = afterBytes - beforeBytes;

            Assert.That(totalEmitted, Is.GreaterThan(0));
            Assert.That(allocated, Is.EqualTo(0L), $"Expected 0 B allocated, got {allocated} B.");
        }
    }
}
