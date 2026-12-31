using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class S059_ForensicBloodVariety_DomainTests
    {
        [Test]
        public void ShuffleBagAndMirroring_GuaranteesZeroConsecutiveRepeats_Across16WallHits()
        {
            var bag = default(BloodTileShuffleBag);

            for (int row = 0; row < 4; row++)
            {
                int prevKey = -1;
                int firstHalfMask = 0;
                int secondHalfMask = 0;

                for (int draw = 0; draw < 16; draw++)
                {
                    uint seed = (uint)(101 + row * 97 + draw * 31);
                    bag.NextVariant(row, seed, out int tileIndex, out bool mirrorHorizontal);

                    Assert.GreaterOrEqual(tileIndex, row * 4);
                    Assert.Less(tileIndex, (row + 1) * 4);

                    int variantKey = (tileIndex - row * 4) + (mirrorHorizontal ? 4 : 0);
                    Assert.AreNotEqual(prevKey, variantKey,
                        $"Row {row} draw {draw} repeated consecutive (tile, mirror) variant {variantKey}.");
                    prevKey = variantKey;

                    if (draw < 8)
                        firstHalfMask |= 1 << variantKey;
                    else
                        secondHalfMask |= 1 << variantKey;
                }

                Assert.AreEqual(0xFF, firstHalfMask, $"Row {row} first 8 draws must cover all 8 (tile, mirror) variants.");
                Assert.AreEqual(0xFF, secondHalfMask, $"Row {row} next 8 draws must cover all 8 (tile, mirror) variants.");
            }
        }

        [Test]
        public void SurfaceTensionPhysics_SuppressesDripOnFineMist_AndEnablesStaggeredDripOnHeavySplash()
        {
            var bag = default(BloodTileShuffleBag);

            // Distant light 9mm mist -> Row 0 FineMistRadial, DripMaxReach == 0
            ForensicWallSplatterPlan distantPistol = ForensicBloodDistributionDomain.ResolveWallSplatterPlan(
                severity01: 0.35f,
                impactSpeedMps: 5.5f,
                distanceFromWoundM: 3.4f,
                lateralDotRight: 0.25f,
                isCastOffArc: false,
                isShotgunOrExplosive: false,
                ref bag,
                seed: 1001u);

            Assert.AreEqual(WallBloodArchetypeRow.FineMistRadial, distantPistol.Row);
            Assert.AreEqual(0f, distantPistol.DripMaxReach01, 1e-5f);
            Assert.AreEqual(0, distantPistol.SatelliteMistCount);

            // Close light pistol hit -> Row 0 FineMistRadial, DripMaxReach <= 0.25
            ForensicWallSplatterPlan closePistol = ForensicBloodDistributionDomain.ResolveWallSplatterPlan(
                severity01: 0.40f,
                impactSpeedMps: 6.0f,
                distanceFromWoundM: 1.2f,
                lateralDotRight: -0.4f,
                isCastOffArc: false,
                isShotgunOrExplosive: false,
                ref bag,
                seed: 2002u);

            Assert.AreEqual(WallBloodArchetypeRow.FineMistRadial, closePistol.Row);
            Assert.LessOrEqual(closePistol.DripMaxReach01, 0.25f);

            // Arterial / melee cast-off -> Row 1 CastOffWhipArc
            ForensicWallSplatterPlan castOff = ForensicBloodDistributionDomain.ResolveWallSplatterPlan(
                severity01: 0.50f,
                impactSpeedMps: 7.0f,
                distanceFromWoundM: 1.6f,
                lateralDotRight: 0.75f,
                isCastOffArc: true,
                isShotgunOrExplosive: false,
                ref bag,
                seed: 3003u);

            Assert.AreEqual(WallBloodArchetypeRow.CastOffWhipArc, castOff.Row);
            Assert.GreaterOrEqual(castOff.DripMaxReach01, 0.20f);
            Assert.LessOrEqual(castOff.DripMaxReach01, 0.58f);
            Assert.Greater(castOff.VelocitySkew, 0.20f);

            // Close oblique shotgun blast -> Row 2/3, heavy drip + satellite mist + strong skew
            ForensicWallSplatterPlan shotgun = ForensicBloodDistributionDomain.ResolveWallSplatterPlan(
                severity01: 0.90f,
                impactSpeedMps: 10.5f,
                distanceFromWoundM: 1.1f,
                lateralDotRight: -0.82f,
                isCastOffArc: false,
                isShotgunOrExplosive: true,
                ref bag,
                seed: 4004u);

            Assert.IsTrue(shotgun.Row == WallBloodArchetypeRow.ObliqueSplashFan || shotgun.Row == WallBloodArchetypeRow.HeavyViscousOoze);
            Assert.GreaterOrEqual(shotgun.DripMaxReach01, 0.50f);
            Assert.GreaterOrEqual(shotgun.SatelliteMistCount, 1);
            Assert.Less(shotgun.VelocitySkew, -0.25f);
        }

        [Test]
        public void PerturbSprayVelocity_ProducesAsymmetricJitter_Deterministically()
        {
            var baseVel = new Float3(0f, 0.6f, 8.0f);

            Float3 ray0 = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 0, 4, 0.28f, 999u);
            Assert.AreEqual(baseVel.X, ray0.X, 1e-5f);
            Assert.AreEqual(baseVel.Y, ray0.Y, 1e-5f);
            Assert.AreEqual(baseVel.Z, ray0.Z, 1e-5f);

            Float3 r1a = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 1, 4, 0.28f, 999u);
            Float3 r1b = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 1, 4, 0.28f, 999u);
            Float3 r2 = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 2, 4, 0.28f, 999u);
            Float3 r3 = BallisticBloodSplatterDomain.PerturbSprayVelocity(baseVel, 3, 4, 0.28f, 999u);

            Assert.AreEqual(r1a.X, r1b.X, 1e-5f);
            Assert.AreEqual(r1a.Y, r1b.Y, 1e-5f);
            Assert.AreEqual(r1a.Z, r1b.Z, 1e-5f);

            Assert.Greater((r1a - r2).MagnitudeSquared, 0.2f);
            Assert.Greater((r2 - r3).MagnitudeSquared, 0.2f);
            Assert.Greater(MathF.Abs(r1a.Y - r2.Y), 0.05f);
        }
    }
}
