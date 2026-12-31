using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum BallisticSurfaceKind : byte
    {
        Concrete = 0,
        Asphalt = 1,
        Metal = 2,
        Wood = 3,
        Glass = 4,
        Plaster = 5,
        Dirt = 6
    }

    public enum BallisticImpactOutcome : byte
    {
        Embed = 0,
        Ricochet = 1,
        Penetrate = 2
    }

    public readonly struct BallisticSurfacePhysicsProfile
    {
        public BallisticSurfaceKind Surface { get; }
        public float PenetrationResistanceMultiplier { get; }
        public float RicochetAngleMultiplier { get; }
        public float RicochetEnergyRetention { get; }
        public float DebrisCountMultiplier { get; }
        public float DebrisTintR { get; }
        public float DebrisTintG { get; }
        public float DebrisTintB { get; }

        public BallisticSurfacePhysicsProfile(
            BallisticSurfaceKind surface,
            float penetrationResistanceMultiplier,
            float ricochetAngleMultiplier,
            float ricochetEnergyRetention,
            float debrisCountMultiplier,
            float debrisTintR,
            float debrisTintG,
            float debrisTintB)
        {
            Surface = surface;
            PenetrationResistanceMultiplier = penetrationResistanceMultiplier;
            RicochetAngleMultiplier = ricochetAngleMultiplier;
            RicochetEnergyRetention = ricochetEnergyRetention;
            DebrisCountMultiplier = debrisCountMultiplier;
            DebrisTintR = debrisTintR;
            DebrisTintG = debrisTintG;
            DebrisTintB = debrisTintB;
        }
    }

    public static class BallisticMaterialPhysicsDomain
    {
        public static BallisticSurfacePhysicsProfile GetProfile(BallisticSurfaceKind surface)
        {
            switch (surface)
            {
                case BallisticSurfaceKind.Asphalt:
                    return new BallisticSurfacePhysicsProfile(
                        BallisticSurfaceKind.Asphalt, 1.0f, 0.72f, 0.55f, 1.0f, 0.22f, 0.22f, 0.24f);
                case BallisticSurfaceKind.Metal:
                    return new BallisticSurfacePhysicsProfile(
                        BallisticSurfaceKind.Metal, 2.5f, 1.15f, 0.78f, 0.8f, 0.85f, 0.72f, 0.45f);
                case BallisticSurfaceKind.Wood:
                    return new BallisticSurfacePhysicsProfile(
                        BallisticSurfaceKind.Wood, 0.45f, 0f, 0f, 1.4f, 0.55f, 0.38f, 0.22f);
                case BallisticSurfaceKind.Glass:
                    return new BallisticSurfacePhysicsProfile(
                        BallisticSurfaceKind.Glass, 0.10f, 0f, 0f, 1.6f, 0.82f, 0.92f, 0.96f);
                case BallisticSurfaceKind.Plaster:
                    return new BallisticSurfacePhysicsProfile(
                        BallisticSurfaceKind.Plaster, 0.35f, 0f, 0f, 1.3f, 0.86f, 0.84f, 0.78f);
                case BallisticSurfaceKind.Dirt:
                    return new BallisticSurfacePhysicsProfile(
                        BallisticSurfaceKind.Dirt, 1.0f, 0f, 0f, 1.2f, 0.42f, 0.33f, 0.24f);
                case BallisticSurfaceKind.Concrete:
                default:
                    return new BallisticSurfacePhysicsProfile(
                        BallisticSurfaceKind.Concrete, 1.0f, 0.72f, 0.58f, 1.1f, 0.62f, 0.60f, 0.57f);
            }
        }

        public static BallisticSurfaceKind FromAudioSurfaceTag(CoopSurfaceAudioTag audioTag)
        {
            switch (audioTag)
            {
                case CoopSurfaceAudioTag.Asphalt:
                    return BallisticSurfaceKind.Asphalt;
                case CoopSurfaceAudioTag.Wood:
                    return BallisticSurfaceKind.Wood;
                case CoopSurfaceAudioTag.Metal:
                    return BallisticSurfaceKind.Metal;
                case CoopSurfaceAudioTag.Dirt:
                case CoopSurfaceAudioTag.Grass:
                case CoopSurfaceAudioTag.Gravel:
                    return BallisticSurfaceKind.Dirt;
                case CoopSurfaceAudioTag.Concrete:
                case CoopSurfaceAudioTag.Default:
                default:
                    return BallisticSurfaceKind.Concrete;
            }
        }

        public static float ComputeGrazingAngleDegrees(float incomingDotNormal)
        {
            if (float.IsNaN(incomingDotNormal))
                return 90f;

            float cosIncidence = Clamp01(Math.Abs(incomingDotNormal));
            return (float)(Math.Asin(cosIncidence) * (180.0 / Math.PI));
        }

        public static bool ShouldRicochet(
            in WeaponCaliberPhysicsSpec caliber,
            BallisticSurfaceKind surface,
            float grazingAngleDeg,
            float speedRetention01,
            uint seed)
        {
            if (speedRetention01 < 0.45f || float.IsNaN(grazingAngleDeg) || grazingAngleDeg < 0f)
                return false;

            float surfaceMultiplier;
            switch (surface)
            {
                case BallisticSurfaceKind.Metal:
                    surfaceMultiplier = 1.15f;
                    break;
                case BallisticSurfaceKind.Concrete:
                case BallisticSurfaceKind.Asphalt:
                    surfaceMultiplier = 0.72f;
                    break;
                case BallisticSurfaceKind.Glass:
                case BallisticSurfaceKind.Wood:
                case BallisticSurfaceKind.Plaster:
                case BallisticSurfaceKind.Dirt:
                default:
                    return false;
            }

            float maxAngle = caliber.MaxRicochetGrazingAngleDeg * surfaceMultiplier;
            if (maxAngle <= 0f || grazingAngleDeg > maxAngle)
                return false;

            float guaranteedBand = maxAngle * 0.75f;
            if (grazingAngleDeg <= guaranteedBand)
                return true;

            float t = (grazingAngleDeg - guaranteedBand) / (maxAngle - guaranteedBand);
            float probability = 1f - t;
            uint mixed = DeterministicBallisticsPrng.SplitMix32(seed);
            float unit = (mixed & 0x00FFFFFFu) / 16777216f;
            return unit < probability;
        }

        public static float ResolveMaxPenetrationDepthMeters(
            in WeaponCaliberPhysicsSpec caliber,
            BallisticSurfaceKind surface,
            float energyRatio01)
        {
            float clampedEnergy = Clamp01(energyRatio01);
            switch (surface)
            {
                case BallisticSurfaceKind.Glass:
                    return caliber.MaxGlassPenetrationMeters * clampedEnergy;
                case BallisticSurfaceKind.Plaster:
                    return caliber.MaxPlasterPenetrationMeters * clampedEnergy;
                case BallisticSurfaceKind.Wood:
                    return caliber.MaxWoodPenetrationMeters * clampedEnergy;
                case BallisticSurfaceKind.Metal:
                    return caliber.MaxMetalPenetrationMeters * clampedEnergy;
                case BallisticSurfaceKind.Concrete:
                case BallisticSurfaceKind.Asphalt:
                case BallisticSurfaceKind.Dirt:
                default:
                    return 0f;
            }
        }

        public static float ComputePostPenetrationEnergyRatio(
            float incomingEnergy01,
            float measuredThicknessM,
            float maxPenetrationM,
            BallisticSurfaceKind surface)
        {
            float energy = Clamp01(incomingEnergy01);
            if (maxPenetrationM <= 0.000001f)
                return 0f;

            if (surface == BallisticSurfaceKind.Glass)
                return Clamp01(energy * 0.90f);

            float thicknessRatio = Clamp01(Math.Max(0f, measuredThicknessM) / maxPenetrationM);
            return Clamp01(energy * (1f - 0.72f * thicknessRatio));
        }

        public static float ComputeObliqueGougeElongation(float grazingAngleDeg, bool isRicochet)
        {
            float angle = float.IsNaN(grazingAngleDeg)
                ? 90f
                : Math.Max(0f, Math.Min(90f, grazingAngleDeg));
            float obliqueness = 1f - (angle / 90f);

            if (isRicochet)
                return 1.0f + 1.55f * obliqueness;

            return 1.0f + 0.85f * obliqueness * obliqueness;
        }

        private static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0f)
                return 0f;
            if (value >= 1f)
                return 1f;
            return value;
        }
    }
}
