using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class WeaponAdsDurationDomainTests
    {
        [Test]
        public void DefaultBallistics_ProvideClampedAdsDurationForAllSevenWeapons()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();

            Assert.That(catalog.GetBallistics(new WeaponId("wpn_m9_9mm")).AdsDurationSeconds, Is.EqualTo(0.14f).Within(0.0001f));
            Assert.That(catalog.GetBallistics(new WeaponId("wpn_357_revolver")).AdsDurationSeconds, Is.EqualTo(0.17f).Within(0.0001f));
            Assert.That(catalog.GetBallistics(new WeaponId("wpn_compact_45")).AdsDurationSeconds, Is.EqualTo(0.15f).Within(0.0001f));
            Assert.That(catalog.GetBallistics(new WeaponId("wpn_m870_pump")).AdsDurationSeconds, Is.EqualTo(0.21f).Within(0.0001f));
            Assert.That(catalog.GetBallistics(new WeaponId("wpn_ar556_carbine")).AdsDurationSeconds, Is.EqualTo(0.19f).Within(0.0001f));
            Assert.That(catalog.GetBallistics(new WeaponId("wpn_mk14_scout")).AdsDurationSeconds, Is.EqualTo(0.24f).Within(0.0001f));
            Assert.That(catalog.GetBallistics(new WeaponId("wpn_arc_disruptor")).AdsDurationSeconds, Is.EqualTo(0.20f).Within(0.0001f));

            foreach (var kvp in catalog.Ballistics)
            {
                Assert.That(kvp.Value.AdsDurationSeconds, Is.GreaterThanOrEqualTo(0.14f));
                Assert.That(kvp.Value.AdsDurationSeconds, Is.LessThanOrEqualTo(0.24f));
            }
        }

        [Test]
        public void WeaponBallisticsSpec_ClampsAdsDurationToRange_AndDefaultsTo018()
        {
            var defaultSpec = new WeaponBallisticsSpec(new WeaponId("wpn_test"), 1f, 0.2f, 1f, 0.2f, 8f, 60f, 1, 0);
            var tooFast = new WeaponBallisticsSpec(new WeaponId("wpn_fast"), 1f, 0.2f, 1f, 0.2f, 8f, 60f, 1, 0, 0.05f);
            var tooSlow = new WeaponBallisticsSpec(new WeaponId("wpn_slow"), 1f, 0.2f, 1f, 0.2f, 8f, 60f, 1, 0, 0.90f);

            Assert.That(defaultSpec.AdsDurationSeconds, Is.EqualTo(0.18f).Within(0.0001f));
            Assert.That(tooFast.AdsDurationSeconds, Is.EqualTo(0.14f).Within(0.0001f));
            Assert.That(tooSlow.AdsDurationSeconds, Is.EqualTo(0.24f).Within(0.0001f));
        }

        [Test]
        public void DeadEye_ScalesAdsDurationBy070x_ForAllCatalogWeapons()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();

            foreach (var kvp in catalog.Ballistics)
            {
                float baseAds = kvp.Value.GetEffectiveAdsDurationSeconds(hasDeadEye: false);
                float deadEyeAds = kvp.Value.GetEffectiveAdsDurationSeconds(hasDeadEye: true);

                Assert.That(baseAds, Is.EqualTo(kvp.Value.AdsDurationSeconds).Within(0.0001f));
                Assert.That(deadEyeAds, Is.EqualTo(kvp.Value.AdsDurationSeconds * 0.70f).Within(0.0001f));
            }
        }

        [Test]
        public void ComputeChecksum_IncludesAdsDuration_AndIsInvariantAcrossTurkishAndUsCultures()
        {
            CultureInfo originalCulture = CultureInfo.CurrentCulture;
            CultureInfo originalUiCulture = CultureInfo.CurrentUICulture;

            try
            {
                var tr = new CultureInfo("tr-TR");
                CultureInfo.CurrentCulture = tr;
                CultureInfo.CurrentUICulture = tr;
                CatalogChecksum trChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                var en = new CultureInfo("en-US");
                CultureInfo.CurrentCulture = en;
                CultureInfo.CurrentUICulture = en;
                BalanceCatalog mutated = BalanceCatalog.CreateDefaultV2();
                CatalogChecksum enChecksum = mutated.ComputeChecksum();

                Assert.That(trChecksum, Is.EqualTo(enChecksum));

                WeaponBallisticsSpec m9 = mutated.GetBallistics(new WeaponId("wpn_m9_9mm"));
                mutated.RegisterBallistics(new WeaponBallisticsSpec(
                    m9.WeaponId,
                    m9.HipfireSpreadDegrees,
                    m9.AdsSpreadDegrees,
                    m9.RecoilPitchDegrees,
                    m9.RecoilYawDegrees,
                    m9.RecoilRecoveryPerSecond,
                    m9.MaxRangeMeters,
                    m9.PelletCount,
                    m9.PenetrationCount,
                    0.22f));

                Assert.That(mutated.ComputeChecksum(), Is.Not.EqualTo(enChecksum));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
                CultureInfo.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void WeaponBallisticsSpec_NaNAndUnknownWeaponFallback_DefaultTo018Seconds()
        {
            var nanSpec = new WeaponBallisticsSpec(new WeaponId("wpn_nan"), 1f, 0.2f, 1f, 0.2f, 8f, 60f, 1, 0, float.NaN);
            Assert.That(nanSpec.AdsDurationSeconds, Is.EqualTo(0.18f).Within(0.0001f));

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec unknown = catalog.GetBallistics(new WeaponId("wpn_unknown"));
            Assert.That(unknown.AdsDurationSeconds, Is.EqualTo(0.18f).Within(0.0001f));
            Assert.That(unknown.GetEffectiveAdsDurationSeconds(hasDeadEye: true), Is.EqualTo(0.18f * 0.70f).Within(0.0001f));
        }
    }
}
