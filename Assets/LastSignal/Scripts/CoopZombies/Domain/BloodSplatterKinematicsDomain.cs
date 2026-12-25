using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum BloodBurstArchetype : byte
    {
        EntryBackSprayAndExitPlume = 0,
        ArterialWhipArc = 1,
        AsymmetricLateralShear = 2,
        HighVelocityConeBurst = 3,
        HeavyDripCurtain = 4,
        ExplosiveVaporCloud = 5
    }

    public enum BloodParticleRole : byte
    {
        SplashCard = 0,
        FineMist = 1,
        StreakingDrop = 2
    }

    public readonly struct BloodParticleEmissionSample
    {
        public readonly Float3 PositionOffset;
        public readonly Float3 Velocity;
        public readonly float LifetimeSec;
        public readonly float SizeMeters;
        public readonly float RotationRad;
        public readonly float AngularVelocityRad;
        public readonly float ColorTone01;
        public readonly float Alpha;
        public readonly int AtlasTileIndex;
        public readonly BloodParticleRole Role;

        public BloodParticleEmissionSample(
            Float3 positionOffset,
            Float3 velocity,
            float lifetimeSec,
            float sizeMeters,
            float rotationRad,
            float angularVelocityRad,
            float colorTone01,
            float alpha,
            int atlasTileIndex,
            BloodParticleRole role)
        {
            PositionOffset = positionOffset.Sanitized();
            Velocity = velocity.Sanitized();
            LifetimeSec = BloodSplatterKinematicsDomain.SanitizeClamp(lifetimeSec, 0.08f, 2.5f, 0.35f);
            SizeMeters = BloodSplatterKinematicsDomain.SanitizeClamp(sizeMeters, 0.015f, 0.55f, 0.08f);
            RotationRad = float.IsNaN(rotationRad) || float.IsInfinity(rotationRad) ? 0f : rotationRad;
            AngularVelocityRad = float.IsNaN(angularVelocityRad) || float.IsInfinity(angularVelocityRad) ? 0f : angularVelocityRad;
            ColorTone01 = BloodSplatterKinematicsDomain.SanitizeClamp(colorTone01, 0f, 1f, 0.5f);
            Alpha = BloodSplatterKinematicsDomain.SanitizeClamp(alpha, 0.05f, 1f, 0.85f);
            AtlasTileIndex = atlasTileIndex < 0 ? 0 : (atlasTileIndex >= BloodSplatterKinematicsDomain.SplatterAtlasTileCount
                ? atlasTileIndex % BloodSplatterKinematicsDomain.SplatterAtlasTileCount
                : atlasTileIndex);
            Role = role;
        }
    }

    /// <summary>
    /// Pure C# stochastic multi-pattern ballistic blood kinematics solver.
    /// Replaces uniform radial cones with asymmetric shear planes, whip arcs, entry-vs-exit
    /// velocity separation, power-law droplet sizing, and 4x4/2x2 atlas tile selection.
    /// Zero UnityEngine references, zero heap allocations.
    /// </summary>
    public static class BloodSplatterKinematicsDomain
    {
        public const int SplatterAtlasTileCount = 16;
        public const int FloorDecalAtlasTileCount = 4;

        private const float TwoPi = 6.28318530718f;

        public static uint MixSeed(uint baseSeed, int salt)
        {
            uint z = baseSeed ^ ((uint)salt * 0x9E3779B9u);
            if (z == 0u)
                z = 0x6D2B79F5u;
            z ^= z >> 16;
            z *= 0x85EBCA6Bu;
            z ^= z >> 13;
            z *= 0xC2B2AE35u;
            z ^= z >> 16;
            return z == 0u ? 0xA511E9B3u : z;
        }

        public static BloodBurstArchetype SelectArchetype(
            int severityTier,
            uint seed,
            int previousArchetype = -1)
        {
            uint h = MixSeed(seed, severityTier + 17);
            int clampedSeverity = severityTier < 0 ? 0 : (severityTier > 2 ? 2 : severityTier);

            BloodBurstArchetype picked;
            if (clampedSeverity >= 2)
            {
                // Critical kill / head-pop / dismember: rich explosive & arterial whip mix
                int roll = (int)(h % 5u);
                switch (roll)
                {
                    case 0: picked = BloodBurstArchetype.ExplosiveVaporCloud; break;
                    case 1: picked = BloodBurstArchetype.ArterialWhipArc; break;
                    case 2: picked = BloodBurstArchetype.HighVelocityConeBurst; break;
                    case 3: picked = BloodBurstArchetype.EntryBackSprayAndExitPlume; break;
                    default: picked = BloodBurstArchetype.AsymmetricLateralShear; break;
                }
            }
            else if (clampedSeverity == 1)
            {
                int roll = (int)(h % 4u);
                switch (roll)
                {
                    case 0: picked = BloodBurstArchetype.HighVelocityConeBurst; break;
                    case 1: picked = BloodBurstArchetype.ArterialWhipArc; break;
                    case 2: picked = BloodBurstArchetype.EntryBackSprayAndExitPlume; break;
                    default: picked = BloodBurstArchetype.AsymmetricLateralShear; break;
                }
            }
            else
            {
                int roll = (int)(h % 4u);
                switch (roll)
                {
                    case 0: picked = BloodBurstArchetype.EntryBackSprayAndExitPlume; break;
                    case 1: picked = BloodBurstArchetype.AsymmetricLateralShear; break;
                    case 2: picked = BloodBurstArchetype.HeavyDripCurtain; break;
                    default: picked = BloodBurstArchetype.HighVelocityConeBurst; break;
                }
            }

            if ((int)picked == previousArchetype)
            {
                int next = ((int)picked + 1) % 6;
                picked = (BloodBurstArchetype)next;
            }

            return picked;
        }

        public static int GenerateBurstParticles(
            BloodBurstArchetype archetype,
            Float3 surfaceNormal,
            Float3 exitDirection,
            int severityTier,
            uint seed,
            BloodParticleEmissionSample[] outputBuffer)
        {
            if (outputBuffer == null || outputBuffer.Length == 0)
                return 0;

            int clampedSeverity = severityTier < 0 ? 0 : (severityTier > 2 ? 2 : severityTier);
            int targetCount;
            switch (clampedSeverity)
            {
                case 2:
                    targetCount = 44;
                    break;
                case 1:
                    targetCount = 30;
                    break;
                default:
                    targetCount = 20;
                    break;
            }

            if (targetCount > outputBuffer.Length)
                targetCount = outputBuffer.Length;

            Float3 safeNormal = NormalizeOrDefault(surfaceNormal, new Float3(0f, 0f, -1f));
            Float3 safeExit = NormalizeOrDefault(exitDirection, new Float3(-safeNormal.X, -safeNormal.Y * 0.25f, -safeNormal.Z));
            BuildOrthonormalBasis(safeExit, out Float3 right, out Float3 up);

            uint h = MixSeed(seed, (int)archetype * 31 + clampedSeverity * 7);

            // Asymmetric shear plane angle + 2 organic sub-lobe directions so no two bursts match
            float shearAngle = NextFloat01(ref h) * TwoPi;
            Float3 shearAxis = NormalizeOrDefault(right * MathF.Cos(shearAngle) + up * MathF.Sin(shearAngle), right);
            Float3 shearPerp = NormalizeOrDefault(Cross(safeExit, shearAxis), up);

            float lobe1Theta = NextFloat01(ref h) * TwoPi;
            float lobe1Tilt = 0.25f + NextFloat01(ref h) * 0.45f;
            Float3 lobe1Dir = NormalizeOrDefault(
                safeExit + (right * MathF.Cos(lobe1Theta) + up * MathF.Sin(lobe1Theta)) * lobe1Tilt,
                safeExit);

            float lobe2Theta = lobe1Theta + 1.8f + NextFloat01(ref h) * 1.9f;
            float lobe2Tilt = 0.30f + NextFloat01(ref h) * 0.50f;
            Float3 lobe2Dir = NormalizeOrDefault(
                safeExit + (right * MathF.Cos(lobe2Theta) + up * MathF.Sin(lobe2Theta)) * lobe2Tilt,
                safeExit);

            float whipSign = (h & 1u) == 0u ? 1f : -1f;

            for (int i = 0; i < targetCount; i++)
            {
                float uIdx = (i + NextFloat01(ref h)) / targetCount;
                float uAz = NextFloat01(ref h) * TwoPi;
                float uRad = MathF.Sqrt(NextFloat01(ref h));
                float uSpeed = NextFloat01(ref h);
                float uSize = NextFloat01(ref h);
                float uLife = NextFloat01(ref h);
                float uRot = NextFloat01(ref h) * TwoPi;
                float uSpin = (NextFloat01(ref h) * 2f - 1f);
                float uTone = NextFloat01(ref h);
                float uOffset = NextFloat01(ref h);
                int tileRoll = (int)(NextFloat01(ref h) * 4.0f) & 3;

                // ~22% compact entry back-spatter (low speed, small size, keeps camera clear); ~78% strong exit plume
                bool isEntryBackSpray = (i % 5) == 0 && archetype != BloodBurstArchetype.HeavyDripCurtain;

                Float3 spawnOffset;
                Float3 velocity;
                BloodParticleRole role;
                float sizeMeters;
                float lifetimeSec;
                float alpha;
                int tileIndex;

                if (isEntryBackSpray)
                {
                    float spread = 0.25f + uRad * 0.55f;
                    Float3 scatter = (right * MathF.Cos(uAz) + up * MathF.Sin(uAz)) * spread;
                    Float3 dir = NormalizeOrDefault(safeNormal * 0.65f + scatter + new Float3(0f, 0.20f, 0f), safeNormal);
                    float speed = 1.4f + uSpeed * 1.9f;
                    velocity = dir * speed;
                    spawnOffset = dir * (0.02f + uOffset * 0.06f);
                    role = (i & 1) == 0 ? BloodParticleRole.StreakingDrop : BloodParticleRole.SplashCard;
                    sizeMeters = 0.032f + uSize * uSize * 0.062f;
                    lifetimeSec = 0.22f + uLife * 0.18f;
                    alpha = 0.78f + 0.16f * uTone;
                    tileIndex = role == BloodParticleRole.SplashCard ? tileRoll : 12 + tileRoll;
                }
                else
                {
                    Float3 primaryDir = EvaluateArchetypeDirection(
                        archetype,
                        safeExit,
                        shearAxis,
                        shearPerp,
                        lobe1Dir,
                        lobe2Dir,
                        uIdx,
                        uAz,
                        uRad,
                        whipSign,
                        i);

                    // Assign realistic role mix: ~45% streaking droplets, ~35% organic splash ribbons, ~20% fine aerosol mist
                    int rolePick = i % 10;
                    if (rolePick < 2)
                        role = BloodParticleRole.FineMist;
                    else if (rolePick < 6)
                        role = BloodParticleRole.SplashCard;
                    else
                        role = BloodParticleRole.StreakingDrop;

                    float sevScale = 1.0f + clampedSeverity * 0.22f;
                    if (role == BloodParticleRole.FineMist)
                    {
                        float speed = (1.1f + uSpeed * 2.1f) * sevScale;
                        velocity = primaryDir * speed + new Float3(0f, 0.28f * uSize, 0f);
                        spawnOffset = primaryDir * (0.04f + uOffset * 0.14f);
                        // Power-law mist size kept controlled (0.14m .. 0.34m max, never huge blurry clouds)
                        sizeMeters = (0.14f + (uSize * 0.65f + uRad * 0.35f) * 0.18f) * (1.0f + clampedSeverity * 0.12f);
                        lifetimeSec = 0.36f + uLife * 0.30f;
                        alpha = 0.42f + 0.24f * (1f - uSize);
                        tileIndex = 8 + tileRoll; // Row 3 in 4x4 atlas: fine mist puffs
                    }
                    else if (role == BloodParticleRole.SplashCard)
                    {
                        float baseMin = archetype == BloodBurstArchetype.HeavyDripCurtain ? 1.8f : 3.0f;
                        float baseSpan = archetype == BloodBurstArchetype.HeavyDripCurtain ? 2.4f : 4.2f;
                        float speed = (baseMin + uSpeed * baseSpan) * sevScale;
                        velocity = primaryDir * speed;
                        spawnOffset = primaryDir * (0.03f + uOffset * 0.10f);
                        // Power-law organic splash card size (0.07m .. 0.24m)
                        sizeMeters = (0.075f + (uSize * uSize) * 0.165f) * (1.0f + clampedSeverity * 0.10f);
                        lifetimeSec = 0.26f + uLife * 0.26f;
                        alpha = 0.78f + 0.18f * uTone;
                        tileIndex = (archetype == BloodBurstArchetype.ArterialWhipArc || archetype == BloodBurstArchetype.AsymmetricLateralShear)
                            ? (4 + tileRoll) // Row 2: whipped ribbons/jets
                            : tileRoll;      // Row 1: torn bursts
                    }
                    else
                    {
                        float baseMin = archetype == BloodBurstArchetype.HeavyDripCurtain ? 2.2f : 4.2f;
                        float baseSpan = archetype == BloodBurstArchetype.HeavyDripCurtain ? 2.8f : 4.8f;
                        float speed = (baseMin + uSpeed * baseSpan) * sevScale;
                        velocity = primaryDir * speed;
                        spawnOffset = primaryDir * (0.02f + uOffset * 0.08f);
                        // Crisp fast-moving droplets (0.032m .. 0.095m)
                        sizeMeters = 0.032f + (uSize * uSize) * 0.063f;
                        lifetimeSec = 0.30f + uLife * 0.32f;
                        alpha = 0.86f + 0.12f * uTone;
                        tileIndex = (i & 1) == 0 ? (12 + tileRoll) : (4 + tileRoll);
                    }
                }

                outputBuffer[i] = new BloodParticleEmissionSample(
                    spawnOffset,
                    velocity,
                    lifetimeSec,
                    sizeMeters,
                    uRot,
                    uSpin * 4.5f,
                    uTone,
                    alpha,
                    tileIndex,
                    role);
            }

            return targetCount;
        }

        public static int SelectFloorDecalTile(uint seed, bool isDirectionalExit)
        {
            uint h = MixSeed(seed, isDirectionalExit ? 109 : 53);
            if (isDirectionalExit)
                return (h & 1u) == 0u ? 1 : 3;
            return (int)(h % (uint)FloorDecalAtlasTileCount);
        }

        private static Float3 EvaluateArchetypeDirection(
            BloodBurstArchetype archetype,
            Float3 exitDir,
            Float3 shearAxis,
            Float3 shearPerp,
            Float3 lobe1Dir,
            Float3 lobe2Dir,
            float uIdx,
            float uAz,
            float uRad,
            float whipSign,
            int index)
        {
            Float3 chosenBase = (index % 3 == 0) ? lobe2Dir : lobe1Dir;
            BuildOrthonormalBasis(chosenBase, out Float3 bRight, out Float3 bUp);

            switch (archetype)
            {
                case BloodBurstArchetype.ArterialWhipArc:
                {
                    // Sweeping arc across a randomized tilted plane (distinct fan curve)
                    float arcParam = (uIdx - 0.35f) * 1.45f * whipSign;
                    float perpJitter = MathF.Sin(uAz) * uRad * 0.18f;
                    Float3 cand = exitDir * 0.82f + shearAxis * arcParam + shearPerp * perpJitter + new Float3(0f, 0.22f * (1f - uIdx), 0f);
                    return NormalizeOrDefault(cand, exitDir);
                }

                case BloodBurstArchetype.AsymmetricLateralShear:
                {
                    // Concentrated oblique glancing shear off to one side + downward scatter
                    float sideBias = 0.55f + uRad * 0.55f;
                    Float3 jitter = (bRight * MathF.Cos(uAz) + bUp * MathF.Sin(uAz)) * (0.22f * uRad);
                    Float3 cand = exitDir * 0.68f + shearAxis * (sideBias * whipSign) + jitter + new Float3(0f, -0.08f + 0.26f * uRad, 0f);
                    return NormalizeOrDefault(cand, exitDir);
                }

                case BloodBurstArchetype.HeavyDripCurtain:
                {
                    // Gravity-heavy downward & forward-drooping clots
                    Float3 jitter = (bRight * MathF.Cos(uAz) + bUp * MathF.Sin(uAz)) * (0.38f * uRad);
                    Float3 cand = exitDir * 0.72f + jitter + new Float3(0f, -0.24f + 0.18f * (1f - uRad), 0f);
                    return NormalizeOrDefault(cand, exitDir);
                }

                case BloodBurstArchetype.ExplosiveVaporCloud:
                {
                    // Multi-lobe turbulent burst centered on 2 asymmetric lobes
                    float coneSpread = 0.18f + uRad * 0.78f;
                    Float3 offset = (bRight * MathF.Cos(uAz) + bUp * MathF.Sin(uAz)) * coneSpread;
                    Float3 cand = chosenBase * 0.85f + offset + new Float3(0f, 0.26f * (1f - uRad * 0.5f), 0f);
                    return NormalizeOrDefault(cand, chosenBase);
                }

                case BloodBurstArchetype.HighVelocityConeBurst:
                case BloodBurstArchetype.EntryBackSprayAndExitPlume:
                default:
                {
                    float coneSpread = 0.12f + uRad * 0.42f;
                    Float3 offset = (bRight * MathF.Cos(uAz) + bUp * MathF.Sin(uAz)) * coneSpread;
                    Float3 cand = chosenBase + offset + new Float3(0f, 0.10f * uRad, 0f);
                    return NormalizeOrDefault(cand, chosenBase);
                }
            }
        }

        private static Float3 NormalizeOrDefault(Float3 v, Float3 fallback)
        {
            Float3 s = v.Sanitized();
            float magSq = s.MagnitudeSquared;
            if (!IsFinite(magSq) || magSq <= 1e-8f)
                return fallback;
            return s * (1.0f / MathF.Sqrt(magSq));
        }

        private static void BuildOrthonormalBasis(Float3 fwd, out Float3 right, out Float3 up)
        {
            Float3 refUp = MathF.Abs(fwd.Y) < 0.92f
                ? new Float3(0f, 1f, 0f)
                : new Float3(1f, 0f, 0f);
            right = NormalizeOrDefault(Cross(refUp, fwd), new Float3(1f, 0f, 0f));
            up = NormalizeOrDefault(Cross(fwd, right), new Float3(0f, 1f, 0f));
        }

        private static Float3 Cross(Float3 a, Float3 b)
        {
            return new Float3(
                a.Y * b.Z - a.Z * b.Y,
                a.Z * b.X - a.X * b.Z,
                a.X * b.Y - a.Y * b.X);
        }

        private static float NextFloat01(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 65535.0f;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        internal static float SanitizeClamp(float value, float min, float max, float fallback)
        {
            if (!IsFinite(value))
                return fallback;
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
