using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class BalanceCatalogChecksumLocaleTests
    {
        [Test]
        public void ComputeChecksum_IsIdentical_AcrossTurkishAndUsCultures()
        {
            CultureInfo originalCulture = CultureInfo.CurrentCulture;
            CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;

            try
            {
                var trCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentCulture = trCulture;
                CultureInfo.CurrentUICulture = trCulture;
                CatalogChecksum trChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                var enCulture = new CultureInfo("en-US");
                CultureInfo.CurrentCulture = enCulture;
                CultureInfo.CurrentUICulture = enCulture;
                CatalogChecksum enChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                Assert.That(trChecksum, Is.EqualTo(enChecksum));
                Assert.That(trChecksum.Hex, Is.Not.Null);
                Assert.That(trChecksum.Hex.Length, Is.EqualTo(64));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
                CultureInfo.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void ComputeChecksum_Changes_WhenSingleWeaponDamageMutates()
        {
            BalanceCatalog baseline = BalanceCatalog.CreateDefaultV2();
            BalanceCatalog mutated = BalanceCatalog.CreateDefaultV2();

            var m9Id = new WeaponId("wpn_m9_9mm");
            WeaponSpec originalM9 = mutated.Weapons[m9Id];
            mutated.RegisterWeapon(new WeaponSpec(
                originalM9.Id,
                originalM9.DisplayName,
                originalM9.BodyDamage + 1,
                originalM9.HeadshotMultiplier,
                originalM9.MagazineSize,
                originalM9.ReserveAmmo,
                originalM9.ReloadSeconds,
                originalM9.WallBuyCostSp,
                originalM9.IsWonderWeapon));

            Assert.That(mutated.ComputeChecksum(), Is.Not.EqualTo(baseline.ComputeChecksum()));
        }
    }
}
