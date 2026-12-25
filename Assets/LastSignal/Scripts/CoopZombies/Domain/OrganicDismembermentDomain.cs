using System;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    [Flags]
    public enum DismembermentMask : ushort
    {
        None             = 0,
        HeadMangled      = 1 << 0,
        HeadObliterated  = 1 << 1,
        LeftForearm      = 1 << 2,
        LeftUpperArm     = 1 << 3,
        RightForearm     = 1 << 4,
        RightUpperArm    = 1 << 5,
        LeftLeg          = 1 << 6,
        RightLeg         = 1 << 7,
        TorsoEviscerated = 1 << 8
    }

    public enum LimbZone : byte
    {
        Head = 0,
        LeftUpperArm = 1,
        LeftForearm = 2,
        RightUpperArm = 3,
        RightForearm = 4,
        LeftLeg = 5,
        RightLeg = 6,
        Torso = 7
    }

    public readonly struct LimbDamageResult
    {
        public readonly DismembermentMask NewlySeveredFlags;
        public readonly DismembermentMask FullMask;
        public readonly bool EnteredHeadMangled;
        public readonly bool EnteredHeadObliterated;
        public readonly bool EnteredLegSevered;
        public readonly float WoundRadiusMeters;
        public readonly bool IsFatalFromDismemberment;

        public LimbDamageResult(
            DismembermentMask newlySeveredFlags,
            DismembermentMask fullMask,
            bool enteredHeadMangled,
            bool enteredHeadObliterated,
            bool enteredLegSevered,
            float woundRadiusMeters,
            bool isFatalFromDismemberment)
        {
            NewlySeveredFlags = newlySeveredFlags;
            FullMask = fullMask;
            EnteredHeadMangled = enteredHeadMangled;
            EnteredHeadObliterated = enteredHeadObliterated;
            EnteredLegSevered = enteredLegSevered;
            WoundRadiusMeters = woundRadiusMeters;
            IsFatalFromDismemberment = isFatalFromDismemberment;
        }
    }

    /// <summary>
    /// Deterministic kinetic-energy falloff, wound radius, weapon profile, and archetype limb HP math
    /// for 7-zone organic dismemberment (S-GORE-01). Pure C#, zero engine references, zero allocations.
    /// </summary>
    public static class OrganicDismembermentCalculator
    {
        public const float M9BaseDismemberEnergy = 28.0f;
        public const float M9EffectiveRangeMeters = 20.0f;

        public const float M870PelletDismemberEnergy = 22.0f;
        public const float M870EffectiveRangeMeters = 12.0f;
        public const int M870PelletCount = 8;

        public const float WoundMergeDistanceMeters = 0.12f;
        public const float WoundMergeRadiusExpandMeters = 0.04f;
        public const float WoundMaxMergedRadiusMeters = 0.26f;

        public const byte ArchetypeStandard = 0;
        public const byte ArchetypeStalker = 1;
        public const byte ArchetypeBrute = 2;
        public const byte ArchetypeCrawler = 3;

        private const float MinFalloffFactor = 0.40f;
        private const float MaxFalloffFactor = 1.15f;
        private const float FalloffSlope = 0.55f;

        private const float WoundRadiusBaseMeters = 0.065f;
        private const float WoundRadiusEnergyScale = 0.0018f;
        private const float MinWoundRadiusMeters = 0.07f;
        private const float MaxWoundRadiusMeters = 0.22f;

        public static float ComputeImpactEnergy(
            float baseDismemberEnergy,
            float distanceMeters,
            float effectiveRangeMeters)
        {
            float safeEnergy = IsFinite(baseDismemberEnergy) ? MathF.Max(0f, baseDismemberEnergy) : 0f;
            float safeDistance = IsFinite(distanceMeters) ? MathF.Max(0f, distanceMeters) : 0f;
            float safeRange = (IsFinite(effectiveRangeMeters) && effectiveRangeMeters > 0.001f)
                ? effectiveRangeMeters
                : 1.0f;

            float rawFalloff = MaxFalloffFactor - FalloffSlope * (safeDistance / safeRange);
            float falloff = Clamp(rawFalloff, MinFalloffFactor, MaxFalloffFactor);
            return safeEnergy * falloff;
        }

        public static float ComputeWoundRadiusMeters(float impactEnergy)
        {
            float safeEnergy = IsFinite(impactEnergy) ? MathF.Max(0f, impactEnergy) : 0f;
            float raw = WoundRadiusBaseMeters + WoundRadiusEnergyScale * safeEnergy;
            return Clamp(raw, MinWoundRadiusMeters, MaxWoundRadiusMeters);
        }

        public static void GetArchetypeThresholds(
            byte archetypeId,
            out float headMangledThreshold,
            out float headObliteratedTotalHp,
            out float armHp,
            out float legHp)
        {
            switch (archetypeId)
            {
                case ArchetypeStalker:
                    headMangledThreshold = 20.0f;
                    headObliteratedTotalHp = 42.0f;
                    armHp = 35.0f;
                    legHp = 40.0f;
                    break;

                case ArchetypeBrute:
                    headMangledThreshold = 65.0f;
                    headObliteratedTotalHp = 150.0f;
                    armHp = 120.0f;
                    legHp = 135.0f;
                    break;

                case ArchetypeCrawler:
                    headMangledThreshold = 20.0f;
                    headObliteratedTotalHp = 40.0f;
                    armHp = 32.0f;
                    legHp = 30.0f;
                    break;

                case ArchetypeStandard:
                default:
                    headMangledThreshold = 25.0f;
                    headObliteratedTotalHp = 55.0f;
                    armHp = 45.0f;
                    legHp = 50.0f;
                    break;
            }
        }

        public static byte MapArchetype(ZombieArchetype archetype, bool isCrawler = false)
        {
            if (isCrawler)
                return ArchetypeCrawler;

            switch (archetype)
            {
                case ZombieArchetype.Stalker:
                    return ArchetypeStalker;
                case ZombieArchetype.ArmoredRiot:
                case ZombieArchetype.SignalHusk:
                    return ArchetypeBrute;
                case ZombieArchetype.Shambler:
                case ZombieArchetype.Runner:
                case ZombieArchetype.Howler:
                default:
                    return ArchetypeStandard;
            }
        }

        public static void GetWeaponDismemberProfile(
            string weaponId,
            out float baseEnergy,
            out float effectiveRangeMeters)
        {
            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
            {
                baseEnergy = M9BaseDismemberEnergy;
                effectiveRangeMeters = M9EffectiveRangeMeters;
                return;
            }

            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
            {
                baseEnergy = M870PelletDismemberEnergy;
                effectiveRangeMeters = M870EffectiveRangeMeters;
                return;
            }

            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
            {
                baseEnergy = 58.0f;
                effectiveRangeMeters = 24.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
            {
                baseEnergy = 52.0f;
                effectiveRangeMeters = 32.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
            {
                baseEnergy = 34.0f;
                effectiveRangeMeters = 25.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
            {
                baseEnergy = 24.0f;
                effectiveRangeMeters = 16.0f;
                return;
            }

            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
            {
                baseEnergy = 46.0f;
                effectiveRangeMeters = 18.0f;
                return;
            }

            if (string.Equals(weaponId, BalanceCatalog.QuickMeleeWeaponId, StringComparison.Ordinal))
            {
                baseEnergy = 36.0f;
                effectiveRangeMeters = 2.5f;
                return;
            }

            baseEnergy = M9BaseDismemberEnergy;
            effectiveRangeMeters = M9EffectiveRangeMeters;
        }

        public static string FormatMaskInvariant(DismembermentMask mask)
        {
            return ((ushort)mask).ToString(CultureInfo.InvariantCulture);
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }

    public struct OrganicDismembermentState
    {
        private const float ThresholdEpsilon = 1e-4f;

        public DismembermentMask Mask;
        public float HeadHp, LeftArmHp, RightArmHp, LeftLegHp, RightLegHp;

        private float _headMaxHp;
        private float _headMangledThreshold;
        private float _torsoEviscerateThreshold;
        private float _torsoDamageAccum;
        private byte _archetypeId;
        private bool _initialized;

        public byte ArchetypeId => _archetypeId;
        public bool IsInitialized => _initialized;

        public void InitializeForArchetype(byte archetypeId)
        {
            OrganicDismembermentCalculator.GetArchetypeThresholds(
                archetypeId,
                out float headMangledThreshold,
                out float headObliteratedTotalHp,
                out float armHp,
                out float legHp);

            Mask = DismembermentMask.None;
            HeadHp = headObliteratedTotalHp;
            LeftArmHp = armHp;
            RightArmHp = armHp;
            LeftLegHp = legHp;
            RightLegHp = legHp;

            _headMaxHp = headObliteratedTotalHp;
            _headMangledThreshold = headMangledThreshold;
            _torsoEviscerateThreshold = headObliteratedTotalHp;
            _torsoDamageAccum = 0f;
            _archetypeId = archetypeId;
            _initialized = true;
        }

        public void Reset(byte archetypeId)
        {
            InitializeForArchetype(archetypeId);
        }

        public LimbDamageResult ApplyLimbImpact(
            LimbZone zone,
            float damage,
            float dismemberEnergy,
            float distanceMeters,
            float effectiveRangeMeters)
        {
            return ApplyLimbImpact(
                zone,
                damage,
                dismemberEnergy,
                distanceMeters,
                effectiveRangeMeters,
                allowFatalHeadObliteration: true);
        }

        public LimbDamageResult ApplyLimbImpact(
            LimbZone zone,
            float damage,
            float dismemberEnergy,
            float distanceMeters,
            float effectiveRangeMeters,
            bool allowFatalHeadObliteration)
        {
            if (!_initialized)
                InitializeForArchetype(OrganicDismembermentCalculator.ArchetypeStandard);

            float safeDamage = (!float.IsNaN(damage) && !float.IsInfinity(damage) && damage > 0f)
                ? damage
                : 0f;
            float safeBaseEnergy = (!float.IsNaN(dismemberEnergy) && !float.IsInfinity(dismemberEnergy) && dismemberEnergy > 0f)
                ? dismemberEnergy
                : 0f;

            if (safeDamage <= 0f && safeBaseEnergy <= 0f)
            {
                return new LimbDamageResult(
                    DismembermentMask.None,
                    Mask,
                    enteredHeadMangled: false,
                    enteredHeadObliterated: false,
                    enteredLegSevered: false,
                    woundRadiusMeters: 0f,
                    isFatalFromDismemberment: false);
            }

            float impactEnergy = safeBaseEnergy > 0f
                ? OrganicDismembermentCalculator.ComputeImpactEnergy(safeBaseEnergy, distanceMeters, effectiveRangeMeters)
                : safeDamage;
            float woundRadius = OrganicDismembermentCalculator.ComputeWoundRadiusMeters(impactEnergy);

            DismembermentMask newlySevered = DismembermentMask.None;
            bool enteredHeadMangled = false;
            bool enteredHeadObliterated = false;
            bool enteredLegSevered = false;
            bool isFatalFromDismemberment = false;

            switch (zone)
            {
                case LimbZone.Head:
                {
                    if ((Mask & DismembermentMask.HeadObliterated) == 0)
                    {
                        float minFloor = allowFatalHeadObliteration ? 0f : MathF.Min(1.0f, HeadHp);
                        HeadHp = MathF.Max(minFloor, HeadHp - impactEnergy);
                        float headDamageDealt = _headMaxHp - HeadHp;

                        if (allowFatalHeadObliteration && HeadHp <= ThresholdEpsilon)
                        {
                            HeadHp = 0f;
                            enteredHeadObliterated = true;
                            isFatalFromDismemberment = true;

                            DismembermentMask targetBits = DismembermentMask.HeadObliterated | DismembermentMask.HeadMangled;
                            newlySevered |= DismembermentMask.HeadObliterated;
                            if ((Mask & DismembermentMask.HeadMangled) == 0)
                                newlySevered |= DismembermentMask.HeadMangled;
                            Mask |= targetBits;
                        }
                        else if ((Mask & DismembermentMask.HeadMangled) == 0 &&
                                 headDamageDealt >= _headMangledThreshold - ThresholdEpsilon)
                        {
                            enteredHeadMangled = true;
                            newlySevered |= DismembermentMask.HeadMangled;
                            Mask |= DismembermentMask.HeadMangled;
                        }
                    }
                    break;
                }

                case LimbZone.LeftUpperArm:
                {
                    LeftArmHp = MathF.Max(0f, LeftArmHp - impactEnergy);
                    if (LeftArmHp <= ThresholdEpsilon)
                    {
                        LeftArmHp = 0f;
                        DismembermentMask targetBits = DismembermentMask.LeftUpperArm | DismembermentMask.LeftForearm;
                        DismembermentMask added = targetBits & ~Mask;
                        Mask |= targetBits;
                        newlySevered |= added;
                    }
                    break;
                }

                case LimbZone.LeftForearm:
                {
                    LeftArmHp = MathF.Max(0f, LeftArmHp - impactEnergy);
                    if (LeftArmHp <= ThresholdEpsilon && (Mask & DismembermentMask.LeftForearm) == 0)
                    {
                        LeftArmHp = 0f;
                        Mask |= DismembermentMask.LeftForearm;
                        newlySevered |= DismembermentMask.LeftForearm;
                    }
                    break;
                }

                case LimbZone.RightUpperArm:
                {
                    RightArmHp = MathF.Max(0f, RightArmHp - impactEnergy);
                    if (RightArmHp <= ThresholdEpsilon)
                    {
                        RightArmHp = 0f;
                        DismembermentMask targetBits = DismembermentMask.RightUpperArm | DismembermentMask.RightForearm;
                        DismembermentMask added = targetBits & ~Mask;
                        Mask |= targetBits;
                        newlySevered |= added;
                    }
                    break;
                }

                case LimbZone.RightForearm:
                {
                    RightArmHp = MathF.Max(0f, RightArmHp - impactEnergy);
                    if (RightArmHp <= ThresholdEpsilon && (Mask & DismembermentMask.RightForearm) == 0)
                    {
                        RightArmHp = 0f;
                        Mask |= DismembermentMask.RightForearm;
                        newlySevered |= DismembermentMask.RightForearm;
                    }
                    break;
                }

                case LimbZone.LeftLeg:
                {
                    LeftLegHp = MathF.Max(0f, LeftLegHp - impactEnergy);
                    if (LeftLegHp <= ThresholdEpsilon && (Mask & DismembermentMask.LeftLeg) == 0)
                    {
                        LeftLegHp = 0f;
                        Mask |= DismembermentMask.LeftLeg;
                        newlySevered |= DismembermentMask.LeftLeg;
                        enteredLegSevered = true;
                    }
                    break;
                }

                case LimbZone.RightLeg:
                {
                    RightLegHp = MathF.Max(0f, RightLegHp - impactEnergy);
                    if (RightLegHp <= ThresholdEpsilon && (Mask & DismembermentMask.RightLeg) == 0)
                    {
                        RightLegHp = 0f;
                        Mask |= DismembermentMask.RightLeg;
                        newlySevered |= DismembermentMask.RightLeg;
                        enteredLegSevered = true;
                    }
                    break;
                }

                case LimbZone.Torso:
                default:
                {
                    _torsoDamageAccum += impactEnergy;
                    if ((Mask & DismembermentMask.TorsoEviscerated) == 0 &&
                        _torsoDamageAccum >= _torsoEviscerateThreshold - ThresholdEpsilon)
                    {
                        Mask |= DismembermentMask.TorsoEviscerated;
                        newlySevered |= DismembermentMask.TorsoEviscerated;
                    }
                    break;
                }
            }

            return new LimbDamageResult(
                newlySevered,
                Mask,
                enteredHeadMangled,
                enteredHeadObliterated,
                enteredLegSevered,
                woundRadius,
                isFatalFromDismemberment);
        }
    }
}
