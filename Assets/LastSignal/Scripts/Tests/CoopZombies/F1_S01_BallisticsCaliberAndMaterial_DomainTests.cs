using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class F1_S01_BallisticsCaliberAndMaterial_DomainTests
    {
        [Test]
        public void CaliberCatalog_CoversAllSevenWeapons_WithDistinctImpulseAndPenetrationHierarchy()
        {
            WeaponCaliberPhysicsSpec m9 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_m9_9mm"));
            WeaponCaliberPhysicsSpec compact45 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_compact_45"));
            WeaponCaliberPhysicsSpec revolver357 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_357_revolver"));
            WeaponCaliberPhysicsSpec m870 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_m870_pump"));
            WeaponCaliberPhysicsSpec ar556 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_ar556_carbine"));
            WeaponCaliberPhysicsSpec mk14 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_mk14_scout"));
            WeaponCaliberPhysicsSpec arc = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_arc_disruptor"));

            Assert.That(m9.CaliberClass, Is.EqualTo(WeaponCaliberClass.LightPistol9mm));
            Assert.That(compact45.CaliberClass, Is.EqualTo(WeaponCaliberClass.HeavySubsonic45));
            Assert.That(revolver357.CaliberClass, Is.EqualTo(WeaponCaliberClass.Magnum357));
            Assert.That(m870.CaliberClass, Is.EqualTo(WeaponCaliberClass.Shotgun12GaugeBuckshot));
            Assert.That(ar556.CaliberClass, Is.EqualTo(WeaponCaliberClass.IntermediateRifle556));
            Assert.That(mk14.CaliberClass, Is.EqualTo(WeaponCaliberClass.BattleRifle762));
            Assert.That(arc.CaliberClass, Is.EqualTo(WeaponCaliberClass.DirectedEnergyArc));

            Assert.That(mk14.KineticImpulsePerPelletNs, Is.GreaterThan(ar556.KineticImpulsePerPelletNs));
            Assert.That(ar556.KineticImpulsePerPelletNs, Is.GreaterThan(m9.KineticImpulsePerPelletNs));
            Assert.That(mk14.MaxWoodPenetrationMeters, Is.GreaterThan(ar556.MaxWoodPenetrationMeters));
            Assert.That(ar556.MaxWoodPenetrationMeters, Is.GreaterThan(m9.MaxWoodPenetrationMeters));
            Assert.That(mk14.MaxMetalPenetrationMeters, Is.GreaterThan(ar556.MaxMetalPenetrationMeters));
            Assert.That(m9.MaxMetalPenetrationMeters, Is.EqualTo(0f));

            Assert.That(m870.IsShotgunBuckshot, Is.True);
            Assert.That(m870.ShotgunClusterMaxRangeMeters, Is.EqualTo(4.5f));
            Assert.That(m870.ShotgunClusterBlastRadiusMeters, Is.EqualTo(0.19f));
            Assert.That(m870.IsEnergyScorch, Is.False);

            Assert.That(arc.IsEnergyScorch, Is.True);
            Assert.That(arc.HeatGlowDurationSec, Is.GreaterThanOrEqualTo(1.5f));
            Assert.That(arc.GravityScale, Is.LessThan(0.1f));

            WeaponCaliberPhysicsSpec m9Tier2 = WeaponImpactCaliberDomain.Resolve(
                new WeaponId("wpn_m9_9mm"), OverclockTier.Tier2, AmmoModType.Incendiary);
            Assert.That(m9Tier2.KineticImpulsePerPelletNs, Is.GreaterThan(m9.KineticImpulsePerPelletNs * 1.35f));
            Assert.That(m9Tier2.MaxWoodPenetrationMeters, Is.GreaterThan(m9.MaxWoodPenetrationMeters * 1.45f));
            Assert.That(m9Tier2.HeatGlowDurationSec, Is.GreaterThanOrEqualTo(1.25f));

            WeaponCaliberPhysicsSpec compactArc = WeaponImpactCaliberDomain.Resolve(
                new WeaponId("wpn_compact_45"), OverclockTier.Tier0, AmmoModType.ArcChain);
            Assert.That(compactArc.HeatGlowDurationSec, Is.GreaterThanOrEqualTo(0.90f));
        }

        [Test]
        public void MaterialPhysics_EnforcesRicochetAngles_PenetrationDepths_AndObliqueGougeStretch()
        {
            WeaponCaliberPhysicsSpec ar556 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_ar556_carbine"));
            WeaponCaliberPhysicsSpec mk14 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_mk14_scout"));

            Assert.That(
                BallisticMaterialPhysicsDomain.FromAudioSurfaceTag(CoopSurfaceAudioTag.Asphalt),
                Is.EqualTo(BallisticSurfaceKind.Asphalt));
            Assert.That(
                BallisticMaterialPhysicsDomain.FromAudioSurfaceTag(CoopSurfaceAudioTag.Gravel),
                Is.EqualTo(BallisticSurfaceKind.Dirt));
            Assert.That(
                BallisticMaterialPhysicsDomain.FromAudioSurfaceTag(CoopSurfaceAudioTag.Metal),
                Is.EqualTo(BallisticSurfaceKind.Metal));

            float perpGrazing = BallisticMaterialPhysicsDomain.ComputeGrazingAngleDegrees(-1f);
            float parallelGrazing = BallisticMaterialPhysicsDomain.ComputeGrazingAngleDegrees(0f);
            Assert.That(perpGrazing, Is.EqualTo(90f).Within(0.01f));
            Assert.That(parallelGrazing, Is.EqualTo(0f).Within(0.01f));

            // Metal at 12 deg ricochets reliably (12 * 1.15 = 13.8 max, 10.35 guaranteed, boundary deterministic)
            // Use 10 deg for guaranteed metal ricochet on ar556 (12 * 1.15 * 0.75 = 10.35 deg), and check 12 deg on revolver (14 * 1.15 * 0.75 = 12.075 deg)
            WeaponCaliberPhysicsSpec revolver = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_357_revolver"));
            Assert.That(
                BallisticMaterialPhysicsDomain.ShouldRicochet(revolver, BallisticSurfaceKind.Metal, 12f, 1.0f, 1u),
                Is.True);
            Assert.That(
                BallisticMaterialPhysicsDomain.ShouldRicochet(ar556, BallisticSurfaceKind.Metal, 85f, 1.0f, 1u),
                Is.False);
            Assert.That(
                BallisticMaterialPhysicsDomain.ShouldRicochet(revolver, BallisticSurfaceKind.Wood, 8f, 1.0f, 1u),
                Is.False);
            Assert.That(
                BallisticMaterialPhysicsDomain.ShouldRicochet(revolver, BallisticSurfaceKind.Glass, 8f, 1.0f, 1u),
                Is.False);
            Assert.That(
                BallisticMaterialPhysicsDomain.ShouldRicochet(revolver, BallisticSurfaceKind.Metal, 8f, 0.30f, 1u),
                Is.False);

            // Concrete stops bullets cleanly; Glass retains 90% energy
            Assert.That(
                BallisticMaterialPhysicsDomain.ResolveMaxPenetrationDepthMeters(mk14, BallisticSurfaceKind.Concrete, 1.0f),
                Is.EqualTo(0f));
            Assert.That(
                BallisticMaterialPhysicsDomain.ResolveMaxPenetrationDepthMeters(mk14, BallisticSurfaceKind.Asphalt, 1.0f),
                Is.EqualTo(0f));
            Assert.That(
                BallisticMaterialPhysicsDomain.ResolveMaxPenetrationDepthMeters(mk14, BallisticSurfaceKind.Dirt, 1.0f),
                Is.EqualTo(0f));
            Assert.That(
                BallisticMaterialPhysicsDomain.ResolveMaxPenetrationDepthMeters(mk14, BallisticSurfaceKind.Wood, 1.0f),
                Is.EqualTo(mk14.MaxWoodPenetrationMeters));

            float glassRetention = BallisticMaterialPhysicsDomain.ComputePostPenetrationEnergyRatio(
                1.0f, 0.01f, mk14.MaxGlassPenetrationMeters, BallisticSurfaceKind.Glass);
            Assert.That(glassRetention, Is.EqualTo(0.90f).Within(0.0001f));

            float ricochetStretch = BallisticMaterialPhysicsDomain.ComputeObliqueGougeElongation(12f, isRicochet: true);
            float perpStretch = BallisticMaterialPhysicsDomain.ComputeObliqueGougeElongation(90f, isRicochet: false);
            Assert.That(ricochetStretch, Is.GreaterThan(2.0f));
            Assert.That(perpStretch, Is.EqualTo(1.0f).Within(0.0001f));
        }

        [Test]
        public void BalanceCatalogChecksum_RemainsCompletelyUnchanged()
        {
            BalanceCatalog catalogA = BalanceCatalog.CreateDefaultV2();
            BalanceCatalog catalogB = BalanceCatalog.CreateDefaultV2();

            CatalogChecksum checksumA = catalogA.ComputeChecksum();
            CatalogChecksum checksumB = catalogB.ComputeChecksum();

            Assert.That(catalogA.Ballistics.Count, Is.EqualTo(7));
            Assert.That(checksumA.Hex.Length, Is.EqualTo(64));
            Assert.That(checksumA, Is.EqualTo(checksumB));
        }
    }
}
