using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class BallisticsAndSpreadDomainTests
    {
        [Test]
        public void DefaultBallisticsSpecs_CoverAllSevenWeapons_AndChecksumIsLocaleInvariant()
        {
            CultureInfo originalCulture = CultureInfo.CurrentCulture;
            CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;

            try
            {
                var tr = new CultureInfo("tr-TR");
                CultureInfo.CurrentCulture = tr;
                CultureInfo.CurrentUICulture = tr;
                BalanceCatalog trCatalog = BalanceCatalog.CreateDefaultV2();
                CatalogChecksum trChecksum = trCatalog.ComputeChecksum();

                var en = new CultureInfo("en-US");
                CultureInfo.CurrentCulture = en;
                CultureInfo.CurrentUICulture = en;
                BalanceCatalog enCatalog = BalanceCatalog.CreateDefaultV2();
                CatalogChecksum enChecksum = enCatalog.ComputeChecksum();

                Assert.That(trCatalog.Ballistics.Count, Is.EqualTo(7));
                Assert.That(trChecksum, Is.EqualTo(enChecksum));
                Assert.That(trChecksum.Hex.Length, Is.EqualTo(64));

                // Mutating a single ballistics spec must mutate the catalog checksum
                WeaponBallisticsSpec m9 = enCatalog.GetBallistics(new WeaponId("wpn_m9_9mm"));
                enCatalog.RegisterBallistics(new WeaponBallisticsSpec(
                    m9.WeaponId,
                    m9.HipfireSpreadDegrees + 0.5f,
                    m9.AdsSpreadDegrees,
                    m9.RecoilPitchDegrees,
                    m9.RecoilYawDegrees,
                    m9.RecoilRecoveryPerSecond,
                    m9.MaxRangeMeters,
                    m9.PelletCount,
                    m9.PenetrationCount));
                Assert.That(enCatalog.ComputeChecksum(), Is.Not.EqualTo(trChecksum));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
                CultureInfo.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void ShotgunPelletSpread_IsDeterministicForSameShotId()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec pump = catalog.GetBallistics(new WeaponId("wpn_m870_pump"));
            Assert.That(pump.PelletCount, Is.EqualTo(8));

            float spreadDeg = pump.GetEffectiveSpreadDegrees(isAiming: false, hasDeadEye: false);
            for (int p = 0; p < pump.PelletCount; p++)
            {
                DeterministicBallisticsPrng.ComputePelletSpreadRadians(42u, p, spreadDeg, out float y1, out float p1);
                DeterministicBallisticsPrng.ComputePelletSpreadRadians(42u, p, spreadDeg, out float y2, out float p2);
                Assert.That(y1, Is.EqualTo(y2));
                Assert.That(p1, Is.EqualTo(p2));
            }
        }

        [Test]
        public void ShotgunPelletSpread_DiffersAcrossDistinctShotIds()
        {
            DeterministicBallisticsPrng.ComputePelletSpreadRadians(100u, 0, 3.8f, out float y1, out float p1);
            DeterministicBallisticsPrng.ComputePelletSpreadRadians(101u, 0, 3.8f, out float y2, out float p2);

            bool differs = Math.Abs(y1 - y2) > 0.0001f || Math.Abs(p1 - p2) > 0.0001f;
            Assert.That(differs, Is.True);
        }

        [Test]
        public void DeadEye_Applies065xSpreadMultiplier()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec carbine = catalog.GetBallistics(new WeaponId("wpn_ar556_carbine"));

            float baseHip = carbine.GetEffectiveSpreadDegrees(isAiming: false, hasDeadEye: false);
            float deadEyeHip = carbine.GetEffectiveSpreadDegrees(isAiming: false, hasDeadEye: true);

            Assert.That(Math.Abs(deadEyeHip - (baseHip * 0.65f)), Is.LessThan(0.0001f));
        }

        [Test]
        public void Penetration_IsEnabledForMk14Scout_AndOverclockTier2Plus()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec m9 = catalog.GetBallistics(new WeaponId("wpn_m9_9mm"));
            WeaponBallisticsSpec mk14 = catalog.GetBallistics(new WeaponId("wpn_mk14_scout"));

            Assert.That(m9.GetEffectivePenetration(OverclockTier.Tier0), Is.EqualTo(0));
            Assert.That(m9.GetEffectivePenetration(OverclockTier.Tier1), Is.EqualTo(0));
            Assert.That(m9.GetEffectivePenetration(OverclockTier.Tier2), Is.EqualTo(1));
            Assert.That(m9.GetEffectivePenetration(OverclockTier.Tier3), Is.EqualTo(1));

            Assert.That(mk14.GetEffectivePenetration(OverclockTier.Tier0), Is.EqualTo(1));
            Assert.That(mk14.GetEffectivePenetration(OverclockTier.Tier2), Is.EqualTo(2));
        }
    }
}
