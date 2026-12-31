using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum WeaponCaliberClass : byte
    {
        LightPistol9mm = 0,
        HeavySubsonic45 = 1,
        Magnum357 = 2,
        Shotgun12GaugeBuckshot = 3,
        IntermediateRifle556 = 4,
        BattleRifle762 = 5,
        DirectedEnergyArc = 6
    }

    public readonly struct WeaponCaliberPhysicsSpec
    {
        public WeaponCaliberClass CaliberClass { get; }
        public float MuzzleVelocityMps { get; }
        public float AirDragCoefficient { get; }
        public float GravityScale { get; }
        public float KineticImpulsePerPelletNs { get; }
        public float StructuralPropDamagePerPellet { get; }
        public float MaxWoodPenetrationMeters { get; }
        public float MaxMetalPenetrationMeters { get; }
        public float MaxPlasterPenetrationMeters { get; }
        public float MaxGlassPenetrationMeters { get; }
        public float MaxRicochetGrazingAngleDeg { get; }
        public float BaseDecalRadiusMeters { get; }
        public float ShotgunClusterMaxRangeMeters { get; }
        public float ShotgunClusterBlastRadiusMeters { get; }
        public float HeatGlowDurationSec { get; }
        public bool IsShotgunBuckshot { get; }
        public bool IsEnergyScorch { get; }
        public int BaseDebrisChunkCount { get; }

        public float ProjectileMassKg => MuzzleVelocityMps > 0.001f
            ? KineticImpulsePerPelletNs / MuzzleVelocityMps
            : 0f;

        public WeaponCaliberPhysicsSpec(
            WeaponCaliberClass caliberClass,
            float muzzleVelocityMps,
            float airDragCoefficient,
            float gravityScale,
            float kineticImpulsePerPelletNs,
            float structuralPropDamagePerPellet,
            float maxWoodPenetrationMeters,
            float maxMetalPenetrationMeters,
            float maxPlasterPenetrationMeters,
            float maxGlassPenetrationMeters,
            float maxRicochetGrazingAngleDeg,
            float baseDecalRadiusMeters,
            float shotgunClusterMaxRangeMeters,
            float shotgunClusterBlastRadiusMeters,
            float heatGlowDurationSec,
            bool isShotgunBuckshot,
            bool isEnergyScorch,
            int baseDebrisChunkCount)
        {
            CaliberClass = caliberClass;
            MuzzleVelocityMps = muzzleVelocityMps;
            AirDragCoefficient = airDragCoefficient;
            GravityScale = gravityScale;
            KineticImpulsePerPelletNs = kineticImpulsePerPelletNs;
            StructuralPropDamagePerPellet = structuralPropDamagePerPellet;
            MaxWoodPenetrationMeters = maxWoodPenetrationMeters;
            MaxMetalPenetrationMeters = maxMetalPenetrationMeters;
            MaxPlasterPenetrationMeters = maxPlasterPenetrationMeters;
            MaxGlassPenetrationMeters = maxGlassPenetrationMeters;
            MaxRicochetGrazingAngleDeg = maxRicochetGrazingAngleDeg;
            BaseDecalRadiusMeters = baseDecalRadiusMeters;
            ShotgunClusterMaxRangeMeters = shotgunClusterMaxRangeMeters;
            ShotgunClusterBlastRadiusMeters = shotgunClusterBlastRadiusMeters;
            HeatGlowDurationSec = heatGlowDurationSec;
            IsShotgunBuckshot = isShotgunBuckshot;
            IsEnergyScorch = isEnergyScorch;
            BaseDebrisChunkCount = baseDebrisChunkCount;
        }
    }

    public static class WeaponImpactCaliberDomain
    {
        public static WeaponCaliberPhysicsSpec Resolve(
            WeaponId weaponId,
            OverclockTier overclockTier = OverclockTier.Tier0,
            AmmoModType ammoMod = AmmoModType.None)
        {
            WeaponCaliberClass caliberClass;
            float muzzleVelocityMps;
            float airDragCoefficient;
            float gravityScale;
            float kineticImpulseNs;
            float structuralPropDamage;
            float woodPenM;
            float metalPenM;
            float plasterPenM;
            float glassPenM;
            float ricochetDeg;
            float baseDecalRadiusM;
            float clusterMaxRangeM = 0f;
            float clusterBlastRadiusM = 0f;
            float heatGlowSec;
            bool isShotgun = false;
            bool isEnergy = false;
            int baseDebrisCount;

            switch (weaponId.Value)
            {
                case "wpn_compact_45":
                    caliberClass = WeaponCaliberClass.HeavySubsonic45;
                    muzzleVelocityMps = 290f;
                    airDragCoefficient = 0.0028f;
                    gravityScale = 1f;
                    kineticImpulseNs = 4.4f;
                    structuralPropDamage = 24f;
                    woodPenM = 0.08f;
                    metalPenM = 0f;
                    plasterPenM = 0.12f;
                    glassPenM = 0.25f;
                    ricochetDeg = 24f;
                    baseDecalRadiusM = 0.060f;
                    heatGlowSec = 0f;
                    baseDebrisCount = 2;
                    break;

                case "wpn_357_revolver":
                    caliberClass = WeaponCaliberClass.Magnum357;
                    muzzleVelocityMps = 460f;
                    airDragCoefficient = 0.0018f;
                    gravityScale = 1f;
                    kineticImpulseNs = 11.5f;
                    structuralPropDamage = 65f;
                    woodPenM = 0.18f;
                    metalPenM = 0.012f;
                    plasterPenM = 0.24f;
                    glassPenM = 0.40f;
                    ricochetDeg = 14f;
                    baseDecalRadiusM = 0.090f;
                    heatGlowSec = 0.45f;
                    baseDebrisCount = 4;
                    break;

                case "wpn_m870_pump":
                    caliberClass = WeaponCaliberClass.Shotgun12GaugeBuckshot;
                    muzzleVelocityMps = 390f;
                    airDragCoefficient = 0.0055f;
                    gravityScale = 1f;
                    kineticImpulseNs = 2.8f;
                    structuralPropDamage = 18f;
                    woodPenM = 0.07f;
                    metalPenM = 0f;
                    plasterPenM = 0.11f;
                    glassPenM = 0.30f;
                    ricochetDeg = 22f;
                    baseDecalRadiusM = 0.044f;
                    clusterMaxRangeM = 4.5f;
                    clusterBlastRadiusM = 0.19f;
                    heatGlowSec = 0.20f;
                    isShotgun = true;
                    baseDebrisCount = 2;
                    break;

                case "wpn_ar556_carbine":
                    caliberClass = WeaponCaliberClass.IntermediateRifle556;
                    muzzleVelocityMps = 860f;
                    airDragCoefficient = 0.0010f;
                    gravityScale = 1f;
                    kineticImpulseNs = 7.2f;
                    structuralPropDamage = 36f;
                    woodPenM = 0.22f;
                    metalPenM = 0.018f;
                    plasterPenM = 0.28f;
                    glassPenM = 0.45f;
                    ricochetDeg = 12f;
                    baseDecalRadiusM = 0.070f;
                    heatGlowSec = 0.70f;
                    baseDebrisCount = 3;
                    break;

                case "wpn_mk14_scout":
                    caliberClass = WeaponCaliberClass.BattleRifle762;
                    muzzleVelocityMps = 840f;
                    airDragCoefficient = 0.0009f;
                    gravityScale = 1f;
                    kineticImpulseNs = 14.5f;
                    structuralPropDamage = 78f;
                    woodPenM = 0.36f;
                    metalPenM = 0.030f;
                    plasterPenM = 0.42f;
                    glassPenM = 0.55f;
                    ricochetDeg = 10f;
                    baseDecalRadiusM = 0.105f;
                    heatGlowSec = 0.85f;
                    baseDebrisCount = 5;
                    break;

                case "wpn_arc_disruptor":
                    caliberClass = WeaponCaliberClass.DirectedEnergyArc;
                    muzzleVelocityMps = 620f;
                    airDragCoefficient = 0.0004f;
                    gravityScale = 0.05f;
                    kineticImpulseNs = 9.0f;
                    structuralPropDamage = 95f;
                    woodPenM = 0.15f;
                    metalPenM = 0.025f;
                    plasterPenM = 0.22f;
                    glassPenM = 0.50f;
                    ricochetDeg = 8f;
                    baseDecalRadiusM = 0.118f;
                    heatGlowSec = 1.80f;
                    isEnergy = true;
                    baseDebrisCount = 3;
                    break;

                case "wpn_m9_9mm":
                default:
                    caliberClass = WeaponCaliberClass.LightPistol9mm;
                    muzzleVelocityMps = 360f;
                    airDragCoefficient = 0.0022f;
                    gravityScale = 1f;
                    kineticImpulseNs = 3.5f;
                    structuralPropDamage = 22f;
                    woodPenM = 0.06f;
                    metalPenM = 0f;
                    plasterPenM = 0.10f;
                    glassPenM = 0.25f;
                    ricochetDeg = 20f;
                    baseDecalRadiusM = 0.050f;
                    heatGlowSec = 0f;
                    baseDebrisCount = 2;
                    break;
            }

            if (overclockTier >= OverclockTier.Tier1)
            {
                int tier = (int)overclockTier;
                kineticImpulseNs *= 1f + 0.20f * tier;
                float penScale = 1f + 0.25f * tier;
                woodPenM *= penScale;
                metalPenM *= penScale;
                plasterPenM *= penScale;
                glassPenM *= penScale;
                heatGlowSec += 0.35f;
            }

            if (ammoMod == AmmoModType.Incendiary && heatGlowSec < 1.25f)
                heatGlowSec = 1.25f;
            else if (ammoMod == AmmoModType.ArcChain && heatGlowSec < 0.90f)
                heatGlowSec = 0.90f;

            return new WeaponCaliberPhysicsSpec(
                caliberClass,
                muzzleVelocityMps,
                airDragCoefficient,
                gravityScale,
                kineticImpulseNs,
                structuralPropDamage,
                woodPenM,
                metalPenM,
                plasterPenM,
                glassPenM,
                ricochetDeg,
                baseDecalRadiusM,
                clusterMaxRangeM,
                clusterBlastRadiusM,
                heatGlowSec,
                isShotgun,
                isEnergy,
                baseDebrisCount);
        }
    }
}
