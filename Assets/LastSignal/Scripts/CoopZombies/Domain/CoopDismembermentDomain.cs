using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Authoritative result of applying a single zone hit to a zombie's dismemberment & crawler state (S014).
    /// </summary>
    public readonly struct DismemberHitOutcome
    {
        public HitZoneKind Zone { get; }
        public float AppliedDamage { get; }
        public float RemainingHealth { get; }
        public bool Killed { get; }
        public byte NewlySeveredFlag { get; }
        public byte ResultingDismemberMask { get; }
        public bool ConvertedToCrawler { get; }
        public bool IsCrawler { get; }
        public bool HeadPopped { get; }
        public int HeadPopBonusSp { get; }
        public bool TriggeredBossNoduleStagger { get; }
        public bool CancelledHowlerScream { get; }
        public HitFeedbackTier FeedbackTier { get; }

        public bool LimbSevered => NewlySeveredFlag != DismemberFlags.None;

        public DismemberHitOutcome(
            HitZoneKind zone,
            float appliedDamage,
            float remainingHealth,
            bool killed,
            byte newlySeveredFlag,
            byte resultingDismemberMask,
            bool convertedToCrawler,
            bool isCrawler,
            bool headPopped,
            int headPopBonusSp,
            bool triggeredBossNoduleStagger,
            bool cancelledHowlerScream,
            HitFeedbackTier feedbackTier)
        {
            Zone = zone;
            AppliedDamage = appliedDamage;
            RemainingHealth = remainingHealth;
            Killed = killed;
            NewlySeveredFlag = newlySeveredFlag;
            ResultingDismemberMask = resultingDismemberMask;
            ConvertedToCrawler = convertedToCrawler;
            IsCrawler = isCrawler;
            HeadPopped = headPopped;
            HeadPopBonusSp = headPopBonusSp;
            TriggeredBossNoduleStagger = triggeredBossNoduleStagger;
            CancelledHowlerScream = cancelledHowlerScream;
            FeedbackTier = feedbackTier;
        }
    }

    /// <summary>
    /// Pure C# host-authoritative & client-replicated zombie dismemberment, Head-Pop, and Crawler state (S014).
    /// </summary>
    public sealed class CoopDismembermentState
    {
        public const float MinNonBrainSurvivalHealth = 1.0f;
        private const float ThresholdEpsilon = 1e-5f;
        private const int MaxBossNodules = 2;

        public static bool CanZoneCauseBrainDeath(HitZoneKind zone, ZombieArchetype archetype)
        {
            if (zone == HitZoneKind.Head)
                return true;
            if (zone == HitZoneKind.BossNodule && archetype == ZombieArchetype.SignalHusk)
                return true;
            return false;
        }

        private float _leftArmDamage;
        private float _rightArmDamage;
        private float _leftLegDamage;
        private float _rightLegDamage;

        public ZombieArchetype Archetype { get; private set; }
        public float MaxHealth { get; private set; }
        public float CurrentHealth { get; private set; }
        public byte DismemberMask { get; private set; }
        public bool IsCrawler { get; private set; }
        public bool IsHeadPopped { get; private set; }
        public bool IsDead { get; private set; }
        public bool CanConvertToCrawler => Archetype != ZombieArchetype.SignalHusk;

        public float LeftArmDamage => _leftArmDamage;
        public float RightArmDamage => _rightArmDamage;
        public float LeftLegDamage => _leftLegDamage;
        public float RightLegDamage => _rightLegDamage;
        public float BossNoduleDamage { get; private set; }
        public int BossNodulesBroken { get; private set; }

        public CoopDismembermentState()
        {
            Reset(ZombieArchetype.Shambler, 100f);
        }

        public CoopDismembermentState(ZombieArchetype archetype, float maxHealth)
        {
            Reset(archetype, maxHealth);
        }

        public void Reset(ZombieArchetype archetype, float maxHealth)
        {
            float safeMaxHp = (float.IsNaN(maxHealth) || float.IsInfinity(maxHealth) || maxHealth <= 0f)
                ? 1f
                : maxHealth;

            Archetype = archetype;
            MaxHealth = safeMaxHp;
            CurrentHealth = safeMaxHp;
            DismemberMask = DismemberFlags.None;
            IsCrawler = false;
            IsHeadPopped = false;
            IsDead = false;

            _leftArmDamage = 0f;
            _rightArmDamage = 0f;
            _leftLegDamage = 0f;
            _rightLegDamage = 0f;
            BossNoduleDamage = 0f;
            BossNodulesBroken = 0;
        }

        public static float GetZoneDamageMultiplier(HitZoneKind zone, bool isArmoredTorsoMitigated)
        {
            switch (zone)
            {
                case HitZoneKind.LeftArm:
                case HitZoneKind.RightArm:
                    return BalanceCatalog.ArmDamageMultiplier;

                case HitZoneKind.LeftLeg:
                case HitZoneKind.RightLeg:
                    return BalanceCatalog.LegDamageMultiplier;

                case HitZoneKind.BossNodule:
                    return BalanceCatalog.SignalHuskNoduleMultiplier;

                case HitZoneKind.ArmorVest:
                    return BalanceCatalog.ArmoredRiotTorsoMitigation;

                case HitZoneKind.Torso:
                    return isArmoredTorsoMitigated ? BalanceCatalog.ArmoredRiotTorsoMitigation : 1.0f;

                case HitZoneKind.Head:
                default:
                    return 1.0f;
            }
        }

        public static bool IsZoneAlreadySevered(byte dismemberMask, HitZoneKind zone)
        {
            byte flag = DismemberFlags.FromHitZone(zone);
            return flag != DismemberFlags.None && DismemberFlags.HasFlag(dismemberMask, flag);
        }

        public float GetEffectiveMoveSpeed(float baseArchetypeSpeedMps, bool isCryoSlowed)
        {
            if (IsDead)
                return 0f;

            float safeBase = (float.IsNaN(baseArchetypeSpeedMps) || float.IsInfinity(baseArchetypeSpeedMps) || baseArchetypeSpeedMps <= 0f)
                ? 0f
                : baseArchetypeSpeedMps;

            float speed = IsCrawler ? BalanceCatalog.CrawlerMoveSpeedMps : safeBase;
            return isCryoSlowed ? speed * 0.5f : speed;
        }

        public float GetEffectiveMeleeReach(float baseMeleeReachMeters)
        {
            float safeReach = (float.IsNaN(baseMeleeReachMeters) || float.IsInfinity(baseMeleeReachMeters) || baseMeleeReachMeters <= 0f)
                ? 0f
                : baseMeleeReachMeters;

            return DismemberFlags.HasAnyArm(DismemberMask)
                ? safeReach * BalanceCatalog.ArmSeverMeleeReachMultiplier
                : safeReach;
        }

        public DismemberHitOutcome ApplyHit(
            HitZoneKind zone,
            float finalDamage,
            bool armorMitigated = false,
            bool wasHowlerTelegraphing = false)
        {
            if (IsDead || float.IsNaN(finalDamage) || float.IsInfinity(finalDamage) || finalDamage <= 0f)
            {
                return new DismemberHitOutcome(
                    zone,
                    appliedDamage: 0f,
                    remainingHealth: CurrentHealth,
                    killed: false,
                    newlySeveredFlag: DismemberFlags.None,
                    resultingDismemberMask: DismemberMask,
                    convertedToCrawler: false,
                    isCrawler: IsCrawler,
                    headPopped: false,
                    headPopBonusSp: 0,
                    triggeredBossNoduleStagger: false,
                    cancelledHowlerScream: false,
                    feedbackTier: HitFeedbackTier.None);
            }

            bool canKill = CanZoneCauseBrainDeath(zone, Archetype);
            bool killed;
            if (canKill)
            {
                CurrentHealth = Math.Max(0f, CurrentHealth - finalDamage);
                killed = CurrentHealth <= 0f;
            }
            else
            {
                float surviveFloor = Math.Min(MaxHealth, MinNonBrainSurvivalHealth);
                CurrentHealth = Math.Max(surviveFloor, CurrentHealth - finalDamage);
                killed = false;
            }

            byte newlySevered = DismemberFlags.None;
            bool headPopped = false;
            int headPopBonusSp = 0;
            bool cancelledHowlerScream = false;
            bool convertedToCrawler = false;
            bool triggeredBossNoduleStagger = false;

            if (zone == HitZoneKind.Head && killed && !DismemberFlags.HasHead(DismemberMask))
            {
                DismemberMask |= DismemberFlags.Head;
                newlySevered |= DismemberFlags.Head;
                IsHeadPopped = true;
                headPopped = true;
                headPopBonusSp = BalanceCatalog.HeadPopCritBonusSp;
                cancelledHowlerScream = Archetype == ZombieArchetype.Howler && wasHowlerTelegraphing;
            }
            else if (zone == HitZoneKind.LeftLeg || zone == HitZoneKind.RightLeg)
            {
                float legThreshold = BalanceCatalog.LegSeverThresholdRatio * MaxHealth;
                bool legSevered = zone == HitZoneKind.LeftLeg
                    ? TrySeverLimb(ref _leftLegDamage, finalDamage, legThreshold, DismemberFlags.LLeg, ref newlySevered)
                    : TrySeverLimb(ref _rightLegDamage, finalDamage, legThreshold, DismemberFlags.RLeg, ref newlySevered);

                if (legSevered && !killed && CanConvertToCrawler && !IsCrawler)
                {
                    IsCrawler = true;
                    convertedToCrawler = true;
                }
            }
            else if (zone == HitZoneKind.LeftArm || zone == HitZoneKind.RightArm)
            {
                float armThreshold = BalanceCatalog.ArmSeverThresholdRatio * MaxHealth;
                if (zone == HitZoneKind.LeftArm)
                    TrySeverLimb(ref _leftArmDamage, finalDamage, armThreshold, DismemberFlags.LArm, ref newlySevered);
                else
                    TrySeverLimb(ref _rightArmDamage, finalDamage, armThreshold, DismemberFlags.RArm, ref newlySevered);
            }
            else if (zone == HitZoneKind.BossNodule && Archetype == ZombieArchetype.SignalHusk)
            {
                BossNoduleDamage += finalDamage;
                float noduleThreshold = BalanceCatalog.BossNoduleSeverThresholdRatio * MaxHealth;
                while (BossNodulesBroken < MaxBossNodules &&
                       BossNoduleDamage >= (BossNodulesBroken + 1) * noduleThreshold - ThresholdEpsilon)
                {
                    BossNodulesBroken++;
                    if (!killed)
                        triggeredBossNoduleStagger = true;
                }
            }

            if (killed)
            {
                IsDead = true;
                IsCrawler = false;
            }

            HitFeedbackTier feedbackTier = HitFeedbackTierResolver.Resolve(
                hit: true,
                killedOrDismembered: killed || newlySevered != DismemberFlags.None || headPopped,
                zone: zone,
                armorMitigated: armorMitigated);

            return new DismemberHitOutcome(
                zone: zone,
                appliedDamage: finalDamage,
                remainingHealth: CurrentHealth,
                killed: killed,
                newlySeveredFlag: newlySevered,
                resultingDismemberMask: DismemberMask,
                convertedToCrawler: convertedToCrawler,
                isCrawler: IsCrawler,
                headPopped: headPopped,
                headPopBonusSp: headPopBonusSp,
                triggeredBossNoduleStagger: triggeredBossNoduleStagger,
                cancelledHowlerScream: cancelledHowlerScream,
                feedbackTier: feedbackTier);
        }

        public byte ApplyRemoteSnapshotMask(byte remoteMask, bool isDead, out bool convertedToCrawler)
        {
            byte sanitized = (byte)(remoteMask & DismemberFlags.ValidMask);
            byte newlySevered = (byte)(sanitized & ~DismemberMask);

            DismemberMask = (byte)(DismemberMask | sanitized);
            if (DismemberFlags.HasHead(DismemberMask))
                IsHeadPopped = true;

            if (isDead)
            {
                IsDead = true;
                IsCrawler = false;
                convertedToCrawler = false;
            }
            else
            {
                bool shouldBeCrawler = CanConvertToCrawler && DismemberFlags.HasAnyLeg(DismemberMask);
                convertedToCrawler = !IsCrawler && shouldBeCrawler;
                if (shouldBeCrawler)
                    IsCrawler = true;
            }

            return newlySevered;
        }

        public void ForceCrawlerState(bool isCrawler = true)
        {
            if (IsDead || !CanConvertToCrawler)
                return;

            if (isCrawler)
                IsCrawler = true;
            else if (!DismemberFlags.HasAnyLeg(DismemberMask))
                IsCrawler = false;
        }

        private bool TrySeverLimb(
            ref float accumulatedDamage,
            float damage,
            float threshold,
            byte flag,
            ref byte newlySevered)
        {
            accumulatedDamage += damage;
            if (!DismemberFlags.HasFlag(DismemberMask, flag) && accumulatedDamage >= threshold - ThresholdEpsilon)
            {
                DismemberMask |= flag;
                newlySevered |= flag;
                return true;
            }
            return false;
        }
    }
}
