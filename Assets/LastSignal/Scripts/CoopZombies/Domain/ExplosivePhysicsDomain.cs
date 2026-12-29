using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Deterministic evaluation result for an explosive blast acting on a zombie
    /// (S-PHYS-01: radial velocity, tumble angular impulse, multi-limb obliteration mask).
    /// Pure C#, zero UnityEngine/UnityEditor references, zero allocations.
    /// </summary>
    public readonly struct ZombieBlastEvaluation
    {
        public readonly bool InRadius;
        public readonly float NormalizedProximity;
        public readonly float Damage;
        public readonly Float3 LaunchVelocity;
        public readonly Float3 AngularImpulseDegPerSec;
        public readonly DismembermentMask SeverMask;
        public readonly LimbZone PrimaryStruckZone;
        public readonly bool IsFatalOverkill;

        public ZombieBlastEvaluation(
            bool inRadius,
            float normalizedProximity,
            float damage,
            Float3 launchVelocity,
            Float3 angularImpulseDegPerSec,
            DismembermentMask severMask,
            LimbZone primaryStruckZone,
            bool isFatalOverkill)
        {
            InRadius = inRadius;
            NormalizedProximity = normalizedProximity;
            Damage = damage;
            LaunchVelocity = launchVelocity;
            AngularImpulseDegPerSec = angularImpulseDegPerSec;
            SeverMask = severMask;
            PrimaryStruckZone = primaryStruckZone;
            IsFatalOverkill = isFatalOverkill;
        }
    }

    /// <summary>
    /// Deterministic physics & dismemberment plan for any ballistic or melee lethal hit
    /// (M870 shotgun blastback, .357/MK14/Arc impact, rifle spin-drop, melee bash).
    /// </summary>
    public readonly struct BallisticKillRagdollPlan
    {
        public readonly Float3 WholeBodyVelocity;
        public readonly Float3 StruckBoneExtraVelocity;
        public readonly Float3 AngularSpinDegPerSec;
        public readonly float MaxBoneSpeedCapMps;
        public readonly float AutoSleepTimeoutSec;
        public readonly DismembermentMask GuaranteedSeverMask;
        public readonly bool SuppressHeadlessStumble;

        public BallisticKillRagdollPlan(
            Float3 wholeBodyVelocity,
            Float3 struckBoneExtraVelocity,
            Float3 angularSpinDegPerSec,
            float maxBoneSpeedCapMps,
            float autoSleepTimeoutSec,
            DismembermentMask guaranteedSeverMask,
            bool suppressHeadlessStumble)
        {
            WholeBodyVelocity = wholeBodyVelocity;
            StruckBoneExtraVelocity = struckBoneExtraVelocity;
            AngularSpinDegPerSec = angularSpinDegPerSec;
            MaxBoneSpeedCapMps = maxBoneSpeedCapMps;
            AutoSleepTimeoutSec = autoSleepTimeoutSec;
            GuaranteedSeverMask = guaranteedSeverMask;
            SuppressHeadlessStumble = suppressHeadlessStumble;
        }
    }

    /// <summary>
    /// Non-lethal bullet/melee physical knockback result for live zombies.
    /// </summary>
    public readonly struct LiveHitKnockbackResult
    {
        public readonly Float3 ImpulseVelocityXZ;
        public readonly float PeakStaggerSpeedMps;

        public LiveHitKnockbackResult(Float3 impulseVelocityXZ, float peakStaggerSpeedMps)
        {
            ImpulseVelocityXZ = impulseVelocityXZ;
            PeakStaggerSpeedMps = peakStaggerSpeedMps;
        }
    }

    /// <summary>
    /// Pure C# physics & explosive gore domain logic:
    /// - Radial Frag Grenade blast velocity & upward launch arc
    /// - Multi-limb dismemberment & head-obliteration masks by blast proximity
    /// - Secondary shockwave velocity for resting corpses & severed limbs
    /// - Live physical XZ knockback impulse on ballistic/melee hits
    /// Zero engine references, zero allocations.
    /// </summary>
    public static class ExplosivePhysicsDomain
    {
        public const float DefaultFragMaxLaunchSpeedMps = 13.5f;
        public const float DefaultFragUpwardLiftMps = 7.8f;
        public const float MaxSafeLaunchSpeedMps = 16.5f;
        public const float CorpseSecondaryLaunchCapMps = 11.5f;
        public const float MaxLiveKnockbackSpeedMps = 6.5f;

        public static ZombieBlastEvaluation EvaluateZombieBlast(
            in Float3 zombieWorldPos,
            float zombieHeightMeters,
            in Float3 blastCenter,
            float maxDamage,
            float blastRadiusMeters,
            float maxLaunchSpeedMps,
            uint deterministicSeed)
        {
            float safeRadius = IsFinite(blastRadiusMeters) && blastRadiusMeters > 0.01f ? blastRadiusMeters : 6.5f;
            float safeMaxDamage = IsFinite(maxDamage) ? MathF.Max(0f, maxDamage) : 0f;
            float safeHeight = IsFinite(zombieHeightMeters) && zombieHeightMeters > 0.2f ? zombieHeightMeters : 1.75f;
            float safeMaxLaunch = IsFinite(maxLaunchSpeedMps) && maxLaunchSpeedMps > 0.1f
                ? MathF.Min(maxLaunchSpeedMps, MaxSafeLaunchSpeedMps)
                : DefaultFragMaxLaunchSpeedMps;

            Float3 safeZombie = zombieWorldPos.Sanitized();
            Float3 safeCenter = blastCenter.Sanitized();
            Float3 chestPos = new Float3(safeZombie.X, safeZombie.Y + safeHeight * 0.52f, safeZombie.Z);

            float dx = chestPos.X - safeCenter.X;
            float dy = chestPos.Y - safeCenter.Y;
            float dz = chestPos.Z - safeCenter.Z;
            float distSq = dx * dx + dy * dy + dz * dz;
            float radiusSq = safeRadius * safeRadius;

            if (distSq > radiusSq)
            {
                return new ZombieBlastEvaluation(
                    inRadius: false,
                    normalizedProximity: 0f,
                    damage: 0f,
                    launchVelocity: default,
                    angularImpulseDegPerSec: default,
                    severMask: DismembermentMask.None,
                    primaryStruckZone: LimbZone.Torso,
                    isFatalOverkill: false);
            }

            float dist = MathF.Sqrt(MathF.Max(0f, distSq));
            float proximity = Clamp01(1f - (dist / safeRadius));
            float damageFalloff = Clamp01(0.28f + 0.72f * proximity);
            float damage = safeMaxDamage * damageFalloff;

            // Outward horizontal vector + upward lift so blasts fling bodies off the floor
            float horizSq = dx * dx + dz * dz;
            float nx;
            float nz;
            if (horizSq > 0.0004f)
            {
                float invHoriz = 1f / MathF.Sqrt(horizSq);
                nx = dx * invHoriz;
                nz = dz * invHoriz;
            }
            else
            {
                uint dirSeed = deterministicSeed ^ 0x9E3779B9u;
                float angleRad = DeterministicBallisticsPrng.NextUnitFloat(ref dirSeed) * (MathF.PI * 2f);
                nx = MathF.Cos(angleRad);
                nz = MathF.Sin(angleRad);
            }

            float blastCurve = MathF.Pow(proximity, 0.80f);
            float horizSpeed = Lerp(3.8f, safeMaxLaunch * 0.88f, blastCurve);
            float verticalBias = dy > 0.25f ? MathF.Min(dy * 0.65f, 1.8f) : 0f;
            float upwardSpeed = Lerp(2.6f, DefaultFragUpwardLiftMps, blastCurve) + verticalBias;

            Float3 launchVel = new Float3(
                nx * horizSpeed,
                upwardSpeed,
                nz * horizSpeed);
            launchVel = ClampVelocity(launchVel, MaxSafeLaunchSpeedMps);

            // Tumble angular velocity perpendicular to launch direction
            uint spinSeed = deterministicSeed ^ 0x85EBCA6Bu;
            float spinSign = (spinSeed & 1u) == 0u ? 1f : -1f;
            float spinScale = Lerp(220f, 680f, blastCurve);
            Float3 angularDegPerSec = new Float3(
                (-nz * spinScale) + ((DeterministicBallisticsPrng.NextUnitFloat(ref spinSeed) - 0.5f) * 240f),
                spinSign * spinScale * 0.75f,
                (nx * spinScale) + ((DeterministicBallisticsPrng.NextUnitFloat(ref spinSeed) - 0.5f) * 240f));

            DismembermentMask severMask = ResolveBlastDismembermentMask(proximity, deterministicSeed, out LimbZone primaryZone);
            bool isFatalOverkill = proximity >= 0.35f || damage >= 110f;

            return new ZombieBlastEvaluation(
                inRadius: true,
                normalizedProximity: proximity,
                damage: damage,
                launchVelocity: launchVel,
                angularImpulseDegPerSec: angularDegPerSec,
                severMask: severMask,
                primaryStruckZone: primaryZone,
                isFatalOverkill: isFatalOverkill);
        }

        public static DismembermentMask ResolveBlastDismembermentMask(
            float normalizedProximity,
            uint deterministicSeed,
            out LimbZone primaryZone)
        {
            float p = Clamp01(normalizedProximity);
            uint s = deterministicSeed == 0u ? 0xA341316Cu : deterministicSeed;

            if (p >= 0.72f)
            {
                // Epicenter: catastrophic multi-limb tear + head obliteration
                bool tearLeftArm = (s & 1u) == 0u;
                bool tearRightArm = ((s >> 1) & 1u) == 0u || !tearLeftArm;
                DismembermentMask mask = DismembermentMask.HeadObliterated
                    | DismembermentMask.LeftLeg
                    | DismembermentMask.RightLeg;
                if (tearLeftArm)
                    mask |= DismembermentMask.LeftUpperArm;
                if (tearRightArm)
                    mask |= DismembermentMask.RightForearm;

                primaryZone = LimbZone.Head;
                return mask;
            }

            if (p >= 0.44f)
            {
                // Mid blast: leg blow-off + secondary arm/head trauma
                bool leftLeg = (s & 1u) == 0u;
                bool alsoArm = ((s >> 2) & 1u) == 0u;
                DismembermentMask mask = leftLeg ? DismembermentMask.LeftLeg : DismembermentMask.RightLeg;
                if (alsoArm)
                    mask |= ((s >> 3) & 1u) == 0u ? DismembermentMask.LeftForearm : DismembermentMask.RightUpperArm;
                if (((s >> 4) & 3u) == 0u)
                    mask |= DismembermentMask.HeadObliterated;
                else
                    mask |= DismembermentMask.HeadMangled;

                primaryZone = leftLeg ? LimbZone.LeftLeg : LimbZone.RightLeg;
                return mask;
            }

            if (p >= 0.16f)
            {
                // Outer blast: single limb sever or head mangled
                uint roll = (s >> 1) % 4u;
                switch (roll)
                {
                    case 0u:
                        primaryZone = LimbZone.LeftLeg;
                        return DismembermentMask.LeftLeg;
                    case 1u:
                        primaryZone = LimbZone.RightLeg;
                        return DismembermentMask.RightLeg;
                    case 2u:
                        primaryZone = LimbZone.LeftForearm;
                        return DismembermentMask.LeftForearm;
                    default:
                        primaryZone = LimbZone.RightForearm;
                        return DismembermentMask.RightForearm;
                }
            }

            primaryZone = LimbZone.Torso;
            return DismembermentMask.None;
        }

        public static Float3 ComputeCorpseOrLimbBlastVelocity(
            in Float3 targetWorldPos,
            in Float3 blastCenter,
            float blastRadiusMeters,
            float maxLaunchSpeedMps,
            float upwardLiftMps,
            float multiplier = 1.0f)
        {
            float safeRadius = IsFinite(blastRadiusMeters) && blastRadiusMeters > 0.01f ? blastRadiusMeters : 6.5f;
            float safeMult = IsFinite(multiplier) ? MathF.Max(0f, multiplier) : 1.0f;
            if (safeMult <= 0.001f)
                return default;

            Float3 safeTarget = targetWorldPos.Sanitized();
            Float3 safeCenter = blastCenter.Sanitized();
            float dx = safeTarget.X - safeCenter.X;
            float dy = safeTarget.Y - safeCenter.Y;
            float dz = safeTarget.Z - safeCenter.Z;
            float distSq = dx * dx + dy * dy + dz * dz;
            if (distSq > safeRadius * safeRadius)
                return default;

            float dist = MathF.Sqrt(MathF.Max(0f, distSq));
            float proximity = Clamp01(1f - (dist / safeRadius));
            float curve = MathF.Pow(proximity, 0.85f);

            float horizSq = dx * dx + dz * dz;
            float nx = 0f;
            float nz = 1f;
            if (horizSq > 0.0004f)
            {
                float inv = 1f / MathF.Sqrt(horizSq);
                nx = dx * inv;
                nz = dz * inv;
            }

            float safeMax = IsFinite(maxLaunchSpeedMps) && maxLaunchSpeedMps > 0.1f ? maxLaunchSpeedMps : CorpseSecondaryLaunchCapMps;
            float safeLift = IsFinite(upwardLiftMps) ? MathF.Max(0f, upwardLiftMps) : 5.8f;

            float horizSpeed = Lerp(2.2f, safeMax * 0.82f, curve) * safeMult;
            float upSpeed = Lerp(1.8f, safeLift, curve) * safeMult;
            return ClampVelocity(new Float3(nx * horizSpeed, upSpeed, nz * horizSpeed), CorpseSecondaryLaunchCapMps);
        }

        public static LiveHitKnockbackResult ComputeLiveHitKnockback(
            in Float3 impulseDirWorld,
            float damage,
            float caliberBaseSpeedMps,
            HitZoneKind hitZone,
            ZombieArchetype archetype)
        {
            Float3 safeDir = impulseDirWorld.Sanitized();
            float hx = safeDir.X;
            float hz = safeDir.Z;
            float magSq = hx * hx + hz * hz;
            if (magSq < 0.0001f)
                return new LiveHitKnockbackResult(default, 0f);

            float inv = 1f / MathF.Sqrt(magSq);
            hx *= inv;
            hz *= inv;

            float safeDmg = IsFinite(damage) ? MathF.Max(0f, damage) : 0f;
            float safeCaliber = IsFinite(caliberBaseSpeedMps) ? MathF.Max(0f, caliberBaseSpeedMps) : 4.0f;

            float zoneFactor = hitZone switch
            {
                HitZoneKind.Head => 1.25f,
                HitZoneKind.Torso => 1.0f,
                HitZoneKind.LeftLeg => 1.12f,
                HitZoneKind.RightLeg => 1.12f,
                HitZoneKind.ArmorVest => 0.55f,
                _ => 0.90f
            };

            float archetypePoise = archetype switch
            {
                ZombieArchetype.ArmoredRiot => 0.45f,
                ZombieArchetype.Runner => 1.15f,
                ZombieArchetype.Stalker => 1.08f,
                ZombieArchetype.Howler => 1.10f,
                _ => 1.0f
            };

            float rawSpeed = (0.95f + (safeCaliber * 0.24f) + (safeDmg * 0.028f)) * zoneFactor * archetypePoise;
            float clampedSpeed = MathF.Min(MathF.Max(0f, rawSpeed), MaxLiveKnockbackSpeedMps);

            return new LiveHitKnockbackResult(
                new Float3(hx * clampedSpeed, 0f, hz * clampedSpeed),
                clampedSpeed);
        }

        public static BallisticKillRagdollPlan EvaluateBallisticKillRagdoll(
            string weaponId,
            bool isMelee,
            LimbZone struckZone,
            in Float3 hitDirWorld,
            float distanceMeters,
            ZombieArchetype archetype,
            uint deterministicSeed)
        {
            Float3 dir = hitDirWorld.Sanitized();
            float hx = dir.X;
            float hz = dir.Z;
            float horizSq = hx * hx + hz * hz;
            if (horizSq > 0.0001f)
            {
                float invH = 1f / MathF.Sqrt(horizSq);
                hx *= invH;
                hz *= invH;
            }
            else
            {
                hx = 0f;
                hz = 1f;
            }

            float safeDist = IsFinite(distanceMeters) ? MathF.Max(0f, distanceMeters) : 4.0f;
            uint s = deterministicSeed == 0u ? 0x9E3779B9u : deterministicSeed;

            float baseSpeed;
            float baseLift;
            float maxCap;
            float timeoutSec;
            bool suppressStumble;
            DismembermentMask severMask = DismembermentMask.None;

            bool isShotgun = !isMelee && string.Equals(weaponId, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase);
            bool isRevolver = !isMelee && string.Equals(weaponId, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase);
            bool isMk14 = !isMelee && string.Equals(weaponId, "wpn_mk14_scout", StringComparison.OrdinalIgnoreCase);
            bool isArc = !isMelee && string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase);
            bool isRifle = !isMelee && string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.OrdinalIgnoreCase);
            bool isQuickMelee = isMelee || string.Equals(weaponId, "wpn_crowbar_melee", StringComparison.OrdinalIgnoreCase);

            if (isShotgun)
            {
                // Close M870 blasts knock zombies firmly backward and tear limbs/heads at close range without floating skyward
                float falloff = Clamp01((safeDist - 5.0f) / 9.0f);
                baseSpeed = Lerp(5.4f, 3.2f, falloff);
                baseLift = Lerp(1.45f, 0.65f, falloff);
                maxCap = 10.5f;
                timeoutSec = 4.6f;
                suppressStumble = true;

                if (safeDist <= 9.0f)
                {
                    if (struckZone == LimbZone.Head)
                        severMask |= DismembermentMask.HeadObliterated;
                    else if (struckZone == LimbZone.LeftUpperArm || struckZone == LimbZone.LeftForearm)
                        severMask |= DismembermentMask.LeftUpperArm;
                    else if (struckZone == LimbZone.RightUpperArm || struckZone == LimbZone.RightForearm)
                        severMask |= DismembermentMask.RightUpperArm;
                    else if (struckZone == LimbZone.LeftLeg)
                        severMask |= DismembermentMask.LeftLeg;
                    else if (struckZone == LimbZone.RightLeg)
                        severMask |= DismembermentMask.RightLeg;
                    else if (safeDist <= 4.5f)
                        severMask |= (s & 1u) == 0u ? DismembermentMask.LeftUpperArm : DismembermentMask.RightUpperArm;
                }
            }
            else if (isRevolver || isMk14 || isArc)
            {
                float falloff = Clamp01((safeDist - 8.0f) / 14.0f);
                float tierBase = isArc ? 6.4f : (isRevolver ? 6.0f : 5.6f);
                baseSpeed = Lerp(tierBase, tierBase * 0.68f, falloff);
                baseLift = Lerp(2.1f, 1.1f, falloff);
                maxCap = 11.8f;
                timeoutSec = 4.2f;
                suppressStumble = true;

                if (safeDist <= 18.0f)
                {
                    if (struckZone == LimbZone.Head)
                        severMask |= DismembermentMask.HeadObliterated;
                    else if (struckZone == LimbZone.LeftUpperArm)
                        severMask |= DismembermentMask.LeftUpperArm;
                    else if (struckZone == LimbZone.LeftForearm)
                        severMask |= DismembermentMask.LeftForearm;
                    else if (struckZone == LimbZone.RightUpperArm)
                        severMask |= DismembermentMask.RightUpperArm;
                    else if (struckZone == LimbZone.RightForearm)
                        severMask |= DismembermentMask.RightForearm;
                    else if (struckZone == LimbZone.LeftLeg)
                        severMask |= DismembermentMask.LeftLeg;
                    else if (struckZone == LimbZone.RightLeg)
                        severMask |= DismembermentMask.RightLeg;
                }
            }
            else if (isQuickMelee)
            {
                baseSpeed = 5.2f;
                baseLift = 1.6f;
                maxCap = 11.0f;
                timeoutSec = 3.9f;
                suppressStumble = true;

                if (struckZone == LimbZone.Head)
                {
                    severMask |= archetype == ZombieArchetype.ArmoredRiot
                        ? DismembermentMask.HeadMangled
                        : DismembermentMask.HeadObliterated;
                }
            }
            else if (isRifle)
            {
                float falloff = Clamp01((safeDist - 8.0f) / 16.0f);
                baseSpeed = Lerp(3.8f, 2.7f, falloff);
                baseLift = Lerp(1.1f, 0.7f, falloff);
                maxCap = 10.0f;
                timeoutSec = 3.6f;
                suppressStumble = false;

                if (safeDist <= 10.0f && struckZone == LimbZone.Head)
                {
                    severMask |= ((s & 1u) == 0u && archetype != ZombieArchetype.ArmoredRiot)
                        ? DismembermentMask.HeadObliterated
                        : DismembermentMask.HeadMangled;
                }
            }
            else
            {
                // SMG / Pistol / Burn / Elemental / Collapse
                float isSmg = string.Equals(weaponId, "wpn_compact_45", StringComparison.OrdinalIgnoreCase) ? 2.8f : 2.35f;
                baseSpeed = isSmg;
                baseLift = 0.55f;
                maxCap = 9.5f;
                timeoutSec = 3.5f;
                suppressStumble = false;
            }

            float archetypeScale = archetype switch
            {
                ZombieArchetype.ArmoredRiot => 0.68f,
                ZombieArchetype.SignalHusk => 0.52f,
                ZombieArchetype.Runner => 1.08f,
                ZombieArchetype.Stalker => 1.08f,
                ZombieArchetype.Howler => 1.08f,
                _ => 1.0f
            };

            Float3 wholeBodyVel = ClampVelocity(
                new Float3(hx * baseSpeed * archetypeScale, baseLift * archetypeScale, hz * baseSpeed * archetypeScale),
                maxCap);

            // Hit-zone specific snap + asymmetric spin torque
            float extraScale = baseSpeed * 0.48f * archetypeScale;
            Float3 extraVel = new Float3(hx * extraScale, MathF.Max(0.4f, baseLift * 0.35f), hz * extraScale);
            float pitchAxisX = -hz;
            float pitchAxisZ = hx;
            float yawSign = ((s & 1u) == 0u ? 1f : -1f);
            float spinYawDeg;
            float spinPitchDeg;

            switch (struckZone)
            {
                case LimbZone.Head:
                    spinPitchDeg = Lerp(260f, 420f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    spinYawDeg = yawSign * Lerp(90f, 180f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    extraVel = new Float3(hx * extraScale * 1.35f, baseLift * 0.65f + 0.8f, hz * extraScale * 1.35f);
                    break;
                case LimbZone.LeftUpperArm:
                case LimbZone.LeftForearm:
                    spinPitchDeg = Lerp(120f, 240f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    spinYawDeg = Lerp(280f, 480f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    break;
                case LimbZone.RightUpperArm:
                case LimbZone.RightForearm:
                    spinPitchDeg = Lerp(120f, 240f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    spinYawDeg = -Lerp(280f, 480f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    break;
                case LimbZone.LeftLeg:
                case LimbZone.RightLeg:
                    spinPitchDeg = -Lerp(280f, 460f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    spinYawDeg = (struckZone == LimbZone.LeftLeg ? 1f : -1f) * Lerp(140f, 260f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    extraVel = new Float3(hx * extraScale * 1.45f, 0.9f, hz * extraScale * 1.45f);
                    break;
                default:
                    spinPitchDeg = Lerp(160f, 280f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    spinYawDeg = yawSign * Lerp(110f, 220f, DeterministicBallisticsPrng.NextUnitFloat(ref s));
                    break;
            }

            var angularSpinDeg = new Float3(pitchAxisX * spinPitchDeg, spinYawDeg, pitchAxisZ * spinPitchDeg);
            return new BallisticKillRagdollPlan(
                wholeBodyVel,
                extraVel,
                angularSpinDeg,
                maxCap,
                timeoutSec,
                severMask,
                suppressStumble);
        }

        private static Float3 ClampVelocity(Float3 v, float maxSpeed)
        {
            float sq = v.X * v.X + v.Y * v.Y + v.Z * v.Z;
            if (!IsFinite(sq) || sq <= 0f)
                return default;
            if (sq <= maxSpeed * maxSpeed)
                return v;
            float s = maxSpeed / MathF.Sqrt(sq);
            return new Float3(v.X * s, v.Y * s, v.Z * s);
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        private static float Clamp01(float v) => !IsFinite(v) ? 0f : (v < 0f ? 0f : (v > 1f ? 1f : v));
        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
