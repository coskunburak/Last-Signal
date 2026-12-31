using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class F2_S04_BulletDecalLogic_DomainTests
    {
        [Test]
        public void ResolveDecalPlan_DifferentiatesAllSevenWeapons_ShotgunCluster_Ricochet_AndArcScorch()
        {
            WeaponCaliberPhysicsSpec m9 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_m9_9mm"));
            WeaponCaliberPhysicsSpec compact45 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_compact_45"));
            WeaponCaliberPhysicsSpec revolver = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_357_revolver"));
            WeaponCaliberPhysicsSpec m870 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_m870_pump"));
            WeaponCaliberPhysicsSpec ar556 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_ar556_carbine"));
            WeaponCaliberPhysicsSpec mk14 = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_mk14_scout"));
            WeaponCaliberPhysicsSpec arc = WeaponImpactCaliberDomain.Resolve(new WeaponId("wpn_arc_disruptor"));

            BulletDecalPlan m9Plan = BulletImpactDecalDomain.ResolveDecalPlan(
                in m9, BallisticSurfaceKind.Concrete, BulletDecalRole.StandardEmbed, 90f, 1u);
            BulletDecalPlan compactPlan = BulletImpactDecalDomain.ResolveDecalPlan(
                in compact45, BallisticSurfaceKind.Concrete, BulletDecalRole.StandardEmbed, 90f, 2u);
            BulletDecalPlan revolverPlan = BulletImpactDecalDomain.ResolveDecalPlan(
                in revolver, BallisticSurfaceKind.Concrete, BulletDecalRole.StandardEmbed, 90f, 3u);
            BulletDecalPlan arPlan = BulletImpactDecalDomain.ResolveDecalPlan(
                in ar556, BallisticSurfaceKind.Metal, BulletDecalRole.StandardEmbed, 90f, 4u);
            BulletDecalPlan mk14Entry = BulletImpactDecalDomain.ResolveDecalPlan(
                in mk14, BallisticSurfaceKind.Wood, BulletDecalRole.PenetrationEntry, 90f, 5u);
            BulletDecalPlan mk14Exit = BulletImpactDecalDomain.ResolveDecalPlan(
                in mk14, BallisticSurfaceKind.Wood, BulletDecalRole.PenetrationExit, 90f, 5u);

            Assert.That(m9Plan.TileIndex, Is.EqualTo(0));
            Assert.That(compactPlan.TileIndex, Is.EqualTo(1));
            Assert.That(revolverPlan.TileIndex, Is.EqualTo(2));
            Assert.That(mk14Entry.WidthMeters, Is.GreaterThan(m9Plan.WidthMeters));
            Assert.That(mk14Exit.WidthMeters, Is.GreaterThan(mk14Entry.WidthMeters * 1.30f));
            Assert.That(arPlan.UseCoolingSlot, Is.True);
            Assert.That(arPlan.AtlasCategory, Is.EqualTo(BulletDecalAtlasCategory.Metal));

            BulletDecalPlan clusterCenter = BulletImpactDecalDomain.ResolveDecalPlan(
                in m870, BallisticSurfaceKind.Concrete, BulletDecalRole.ShotgunClusterCenter, 90f, 10u);
            BulletDecalPlan clusterSat = BulletImpactDecalDomain.ResolveDecalPlan(
                in m870, BallisticSurfaceKind.Concrete, BulletDecalRole.ShotgunClusterSatellite, 90f, 11u);
            Assert.That(clusterCenter.AtlasCategory, Is.EqualTo(BulletDecalAtlasCategory.SpecialBlast));
            Assert.That(clusterCenter.TileIndex == 0 || clusterCenter.TileIndex == 1, Is.True);
            Assert.That(clusterCenter.WidthMeters, Is.InRange(0.34f, 0.44f));
            Assert.That(clusterSat.WidthMeters, Is.LessThan(0.08f));

            BulletDecalPlan ricochet = BulletImpactDecalDomain.ResolveDecalPlan(
                in ar556, BallisticSurfaceKind.Metal, BulletDecalRole.RicochetGouge, 12f, 20u);
            Assert.That(ricochet.AtlasCategory, Is.EqualTo(BulletDecalAtlasCategory.SpecialBlast));
            Assert.That(ricochet.TileIndex, Is.EqualTo(2));
            Assert.That(ricochet.LengthMeters, Is.GreaterThan(ricochet.WidthMeters * 2.0f));
            Assert.That(ricochet.UseCoolingSlot, Is.True);

            BulletDecalPlan arcPlan = BulletImpactDecalDomain.ResolveDecalPlan(
                in arc, BallisticSurfaceKind.Concrete, BulletDecalRole.StandardEmbed, 90f, 30u);
            Assert.That(arcPlan.AtlasCategory, Is.EqualTo(BulletDecalAtlasCategory.SpecialBlast));
            Assert.That(arcPlan.TileIndex, Is.EqualTo(3));
            Assert.That(arcPlan.UseCoolingSlot, Is.True);
            Assert.That(arcPlan.IsCyanArcGlow, Is.True);
        }

        [Test]
        public void EvaluateHeatGlow01_DecaysMonotonicallyToZero_AndGuardsNaN()
        {
            float t0 = BulletImpactDecalDomain.EvaluateHeatGlow01(0f, 1.5f);
            float tMid = BulletImpactDecalDomain.EvaluateHeatGlow01(0.75f, 1.5f);
            float tEnd = BulletImpactDecalDomain.EvaluateHeatGlow01(1.5f, 1.5f);
            float tPast = BulletImpactDecalDomain.EvaluateHeatGlow01(3.0f, 1.5f);

            Assert.That(t0, Is.EqualTo(1.0f).Within(0.0001f));
            Assert.That(tMid, Is.LessThan(t0));
            Assert.That(tMid, Is.GreaterThan(0f));
            Assert.That(tEnd, Is.EqualTo(0f));
            Assert.That(tPast, Is.EqualTo(0f));

            Assert.That(BulletImpactDecalDomain.EvaluateHeatGlow01(float.NaN, 1.0f), Is.EqualTo(0f));
            Assert.That(BulletImpactDecalDomain.EvaluateHeatGlow01(0.5f, float.NaN), Is.EqualTo(0f));
            Assert.That(BulletImpactDecalDomain.EvaluateHeatGlow01(0.5f, 0f), Is.EqualTo(0f));
        }

        [Test]
        public void QualityBudget_ScalesMonotonicallyAcrossLowMediumHigh()
        {
            BulletDecalBudgetSpec low = BulletImpactDecalDomain.GetQualityBudget(LightingQualityPreset.Low);
            BulletDecalBudgetSpec med = BulletImpactDecalDomain.GetQualityBudget(LightingQualityPreset.Medium);
            BulletDecalBudgetSpec high = BulletImpactDecalDomain.GetQualityBudget(LightingQualityPreset.High);

            Assert.That(low.TotalDecalBudget, Is.EqualTo(24));
            Assert.That(low.CoolingGlowEnabled, Is.False);
            Assert.That(med.TotalDecalBudget, Is.EqualTo(48));
            Assert.That(med.CoolingGlowEnabled, Is.True);
            Assert.That(high.TotalDecalBudget, Is.EqualTo(96));
            Assert.That(high.MaxStandardDecals, Is.EqualTo(80));
            Assert.That(high.MaxCoolingGlowDecals, Is.EqualTo(16));

            Assert.That(high.TotalDecalBudget, Is.GreaterThan(med.TotalDecalBudget));
            Assert.That(med.TotalDecalBudget, Is.GreaterThan(low.TotalDecalBudget));
        }
    }
}
