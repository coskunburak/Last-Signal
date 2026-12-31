using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class B2_S03_BallisticBloodTrajectory_DomainTests
    {
        [Test]
        public void EvaluateParabolicPosition_FollowsGravityCurve_AndHandlesInvalidInputs()
        {
            var p0 = new Float3(1f, 2f, 3f);
            var v0 = new Float3(2f, 4f, -3f);

            Float3 atZero = BallisticBloodSplatterDomain.EvaluateParabolicPosition(p0, v0, 0f);
            Assert.AreEqual(p0.X, atZero.X, 1e-5f);
            Assert.AreEqual(p0.Y, atZero.Y, 1e-5f);
            Assert.AreEqual(p0.Z, atZero.Z, 1e-5f);

            Float3 atNeg = BallisticBloodSplatterDomain.EvaluateParabolicPosition(p0, v0, -1f);
            Assert.AreEqual(p0.Y, atNeg.Y, 1e-5f);

            Float3 atNaN = BallisticBloodSplatterDomain.EvaluateParabolicPosition(p0, v0, float.NaN);
            Assert.AreEqual(p0.Y, atNaN.Y, 1e-5f);

            const float t = 0.5f;
            Float3 atHalf = BallisticBloodSplatterDomain.EvaluateParabolicPosition(p0, v0, t);
            float expectedY = 2f + 4f * t - 0.5f * BallisticBloodSplatterDomain.GravityMps2 * t * t;
            Assert.AreEqual(1f + 2f * t, atHalf.X, 1e-5f);
            Assert.AreEqual(expectedY, atHalf.Y, 1e-5f);
            Assert.AreEqual(3f - 3f * t, atHalf.Z, 1e-5f);
        }

        [Test]
        public void ComputeObliqueStretch_ElongatesGrazingImpacts_AndKeepsPerpendicularHitsCompact()
        {
            var normalUp = new Float3(0f, 1f, 0f);
            var perpVel = new Float3(0f, -1f, 0f);
            var grazingVel = new Float3(0f, -0.08f, 1f);

            BallisticObliqueStretch perp = BallisticBloodSplatterDomain.ComputeObliqueStretch(perpVel, normalUp, 0.50f);
            BallisticObliqueStretch grazing = BallisticBloodSplatterDomain.ComputeObliqueStretch(grazingVel, normalUp, 0.50f);

            Assert.Less(perp.AspectRatio, 1.15f);
            Assert.Greater(grazing.AspectRatio, 2.0f);
            Assert.LessOrEqual(grazing.AspectRatio, BallisticBloodSplatterDomain.MaxObliqueElongationAspect + 1e-4f);
            Assert.Greater(grazing.LengthMeters, grazing.WidthMeters * 2.0f);
            Assert.Less(grazing.WidthMeters, perp.WidthMeters);
        }

        [Test]
        public void ClassifySurface_SeparatesFloorWallAndCeilingAccurately()
        {
            Assert.AreEqual(BloodSurfaceKind.Floor, BallisticBloodSplatterDomain.ClassifySurface(1.0f));
            Assert.AreEqual(BloodSurfaceKind.Floor, BallisticBloodSplatterDomain.ClassifySurface(0.65f));
            Assert.AreEqual(BloodSurfaceKind.VerticalWall, BallisticBloodSplatterDomain.ClassifySurface(0.0f));
            Assert.AreEqual(BloodSurfaceKind.VerticalWall, BallisticBloodSplatterDomain.ClassifySurface(0.42f));
            Assert.AreEqual(BloodSurfaceKind.VerticalWall, BallisticBloodSplatterDomain.ClassifySurface(-0.42f));
            Assert.AreEqual(BloodSurfaceKind.Ceiling, BallisticBloodSplatterDomain.ClassifySurface(-0.85f));
            Assert.AreEqual(BloodSurfaceKind.Ceiling, BallisticBloodSplatterDomain.ClassifySurface(-1.0f));
            Assert.AreEqual(BloodSurfaceKind.Floor, BallisticBloodSplatterDomain.ClassifySurface(float.NaN));
        }

        [Test]
        public void PerturbSprayVelocity_IsDeterministic_AndSpreadsAcrossCone()
        {
            var baseVel = new Float3(0f, 0.5f, 8.0f);

            Float3 r0a = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 0, 4, 0.28f, 12345u);
            Float3 r0b = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 0, 4, 0.28f, 12345u);
            Assert.AreEqual(baseVel.X, r0a.X, 1e-5f);
            Assert.AreEqual(baseVel.Y, r0a.Y, 1e-5f);
            Assert.AreEqual(baseVel.Z, r0a.Z, 1e-5f);
            Assert.AreEqual(r0a.Z, r0b.Z, 1e-5f);

            Float3 r1a = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 1, 4, 0.28f, 12345u);
            Float3 r1b = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 1, 4, 0.28f, 12345u);
            Float3 r2 = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 2, 4, 0.28f, 12345u);

            Assert.AreEqual(r1a.X, r1b.X, 1e-5f);
            Assert.AreEqual(r1a.Y, r1b.Y, 1e-5f);
            Assert.AreEqual(r1a.Z, r1b.Z, 1e-5f);

            float diffSq = (r1a - r2).MagnitudeSquared;
            Assert.Greater(diffSq, 0.1f, "Flanking ballistic rays must spread distinctly across the spray cone.");
        }
    }
}
