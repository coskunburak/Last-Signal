using System;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Immutable per-tick context passed to archetype ability evaluators (S015).
    /// Zero UnityEngine dependencies; zero heap allocations.
    /// </summary>
    public readonly struct ZombieContext
    {
        public int EntityId { get; }
        public ZombieArchetype Archetype { get; }
        public Vec3 SelfPosition { get; }
        public Vec3 TargetPosition { get; }
        public float DistanceToTarget { get; }
        public bool HasLineOfSight { get; }
        public bool IsAlive { get; }
        public bool IsCrawler { get; }
        public bool IsStaggered { get; }
        public bool HasEnteredInterior { get; }
        public bool ObstacleAheadVaultable { get; }
        public bool TargetIsReloading { get; }
        public bool HasAuditoryTarget { get; }
        public Vec3 AuditoryTargetPosition { get; }
        public float CurrentHealthRatio { get; }
        public int CurrentWave { get; }
        public bool IsBlackoutWave { get; }

        public ZombieContext(
            int entityId,
            ZombieArchetype archetype,
            Vec3 selfPosition,
            Vec3 targetPosition,
            float distanceToTarget,
            bool hasLineOfSight = true,
            bool isAlive = true,
            bool isCrawler = false,
            bool isStaggered = false,
            bool hasEnteredInterior = true,
            bool obstacleAheadVaultable = false,
            bool targetIsReloading = false,
            bool hasAuditoryTarget = false,
            Vec3 auditoryTargetPosition = default,
            float currentHealthRatio = 1.0f,
            int currentWave = 1,
            bool isBlackoutWave = false)
        {
            EntityId = entityId;
            Archetype = archetype;
            SelfPosition = selfPosition;
            TargetPosition = targetPosition;
            DistanceToTarget = float.IsNaN(distanceToTarget) || float.IsInfinity(distanceToTarget)
                ? 0f
                : Math.Max(0f, distanceToTarget);
            HasLineOfSight = hasLineOfSight;
            IsAlive = isAlive;
            IsCrawler = isCrawler;
            IsStaggered = isStaggered;
            HasEnteredInterior = hasEnteredInterior;
            ObstacleAheadVaultable = obstacleAheadVaultable;
            TargetIsReloading = targetIsReloading;
            HasAuditoryTarget = hasAuditoryTarget;
            AuditoryTargetPosition = auditoryTargetPosition;
            CurrentHealthRatio = float.IsNaN(currentHealthRatio) || float.IsInfinity(currentHealthRatio)
                ? 1.0f
                : Math.Max(0f, Math.Min(1f, currentHealthRatio));
            CurrentWave = currentWave < 1 ? 1 : currentWave;
            IsBlackoutWave = isBlackoutWave;
        }
    }

    public interface IArchetypeAbility
    {
        bool CanTrigger(in ZombieContext ctx);
        void ExecuteAbility(float dt);
        void OnHeadshotInterrupt();
    }

    /// <summary>
    /// Deterministic bleed proc evaluator, Shambler W4+ speed mix, and Howler/Cryo speed math (BL-CZ-AI).
    /// </summary>
    public static class ArchetypeBleedProcEvaluator
    {
        public static float GetBleedChance(ZombieArchetype archetype, BalanceCatalog catalog)
        {
            if (catalog != null && catalog.Zombies.TryGetValue(archetype, out ZombieArchetypeSpec spec))
                return spec.BleedChance;

            if (catalog != null)
                return 0f;

            switch (archetype)
            {
                case ZombieArchetype.Runner: return 0.15f;
                case ZombieArchetype.Howler: return 0.05f;
                case ZombieArchetype.ArmoredRiot: return 0.10f;
                case ZombieArchetype.Stalker: return 0.20f;
                case ZombieArchetype.SignalHusk: return 0.25f;
                default: return 0.00f;
            }
        }

        public static bool EvaluateBleedProc(
            ZombieArchetype archetype,
            BalanceCatalog catalog,
            float playerArmorPoints,
            uint rollSeed)
        {
            if (float.IsNaN(playerArmorPoints) || playerArmorPoints > 0f)
                return false;

            float chance = GetBleedChance(archetype, catalog);
            if (chance <= 0f)
                return false;
            if (chance >= 1f)
                return true;

            uint state = rollSeed == 0u ? 0x6D2B79F5u : rollSeed;
            return DeterministicBallisticsPrng.NextUnitFloat(ref state) < chance;
        }

        public static float ComputeShamblerMoveSpeed(int wave, int entityId)
        {
            if (wave >= BalanceCatalog.ShamblerFastMixWave && (entityId & 1) == 0)
                return BalanceCatalog.ShamblerFastMoveSpeedMps;
            return 1.8f;
        }

        public static float ComputeHowlerBuffedSpeed(float baseSpeedMps, bool hasHowlerBuff, bool isCryoSlowed)
        {
            if (float.IsNaN(baseSpeedMps) || float.IsInfinity(baseSpeedMps) || baseSpeedMps <= 0f)
                return 0f;

            float speed = hasHowlerBuff
                ? baseSpeedMps * BalanceCatalog.HowlerScreamSpeedBuffMultiplier
                : baseSpeedMps;

            return isCryoSlowed ? speed * 0.5f : speed;
        }
    }

    /// <summary>
    /// Runner low-cover vaulting state machine (1.60m max height, 0.45s duration, 2.50s cooldown).
    /// </summary>
    public sealed class RunnerVaultAbility : IArchetypeAbility
    {
        private const float TimeEpsilon = 1e-5f;

        public bool IsVaulting { get; private set; }
        public float VaultRemainingSeconds { get; private set; }
        public float CooldownRemainingSeconds { get; private set; }
        public bool JustStartedVaultThisTick { get; private set; }
        public bool JustCompletedVaultThisTick { get; private set; }

        public float VaultProgress01
        {
            get
            {
                if (!IsVaulting || BalanceCatalog.RunnerVaultDurationSeconds <= 0f)
                    return 0f;
                float elapsed = BalanceCatalog.RunnerVaultDurationSeconds - VaultRemainingSeconds;
                return Math.Max(0f, Math.Min(1f, elapsed / BalanceCatalog.RunnerVaultDurationSeconds));
            }
        }

        public static bool CanVaultObstacleHeight(float obstacleHeightMeters)
        {
            return !float.IsNaN(obstacleHeightMeters) &&
                   !float.IsInfinity(obstacleHeightMeters) &&
                   obstacleHeightMeters > 0f &&
                   obstacleHeightMeters <= BalanceCatalog.RunnerVaultMaxHeightMeters;
        }

        public bool CanTrigger(in ZombieContext ctx)
        {
            return ctx.Archetype == ZombieArchetype.Runner &&
                   ctx.IsAlive &&
                   !ctx.IsCrawler &&
                   !ctx.IsStaggered &&
                   ctx.HasEnteredInterior &&
                   ctx.ObstacleAheadVaultable &&
                   !IsVaulting &&
                   CooldownRemainingSeconds <= 0f;
        }

        public bool BeginVault()
        {
            if (IsVaulting || CooldownRemainingSeconds > 0f)
                return false;

            IsVaulting = true;
            VaultRemainingSeconds = BalanceCatalog.RunnerVaultDurationSeconds;
            JustStartedVaultThisTick = true;
            JustCompletedVaultThisTick = false;
            return true;
        }

        public void ExecuteAbility(float dt)
        {
            JustStartedVaultThisTick = false;
            JustCompletedVaultThisTick = false;

            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (IsVaulting)
            {
                VaultRemainingSeconds -= dt;
                if (VaultRemainingSeconds <= TimeEpsilon)
                {
                    VaultRemainingSeconds = 0f;
                    IsVaulting = false;
                    CooldownRemainingSeconds = BalanceCatalog.RunnerVaultCooldownSeconds;
                    JustCompletedVaultThisTick = true;
                }
            }
            else if (CooldownRemainingSeconds > 0f)
            {
                CooldownRemainingSeconds = Math.Max(0f, CooldownRemainingSeconds - dt);
            }
        }

        public void OnHeadshotInterrupt()
        {
            if (!IsVaulting)
                return;

            IsVaulting = false;
            VaultRemainingSeconds = 0f;
            CooldownRemainingSeconds = BalanceCatalog.RunnerVaultCooldownSeconds;
        }

        public void Reset()
        {
            IsVaulting = false;
            VaultRemainingSeconds = 0f;
            CooldownRemainingSeconds = 0f;
            JustStartedVaultThisTick = false;
            JustCompletedVaultThisTick = false;
        }
    }

    public enum HowlerScreamPhase : byte
    {
        Ready = 0,
        Telegraphing = 1,
        Cooldown = 2
    }

    /// <summary>
    /// Howler 1.2s telegraphed scream (+25% speed in 15m for 8s) with lethal/headshot cancel counterplay.
    /// </summary>
    public sealed class HowlerScreamAbility : IArchetypeAbility
    {
        private const float TimeEpsilon = 1e-5f;

        public HowlerScreamPhase Phase { get; private set; } = HowlerScreamPhase.Ready;
        public float TelegraphElapsedSeconds { get; private set; }
        public float CooldownRemaining { get; private set; }
        public bool JustStartedTelegraphThisTick { get; private set; }
        public bool JustCompletedScreamThisTick { get; private set; }
        public bool WasInterruptedThisTick { get; private set; }

        public bool IsTelegraphing => Phase == HowlerScreamPhase.Telegraphing;

        public float TelegraphRemainingSeconds =>
            Phase == HowlerScreamPhase.Telegraphing
                ? Math.Max(0f, BalanceCatalog.HowlerScreamTelegraphSeconds - TelegraphElapsedSeconds)
                : 0f;

        public float TelegraphProgress01 =>
            Phase == HowlerScreamPhase.Telegraphing && BalanceCatalog.HowlerScreamTelegraphSeconds > 0f
                ? Math.Max(0f, Math.Min(1f, TelegraphElapsedSeconds / BalanceCatalog.HowlerScreamTelegraphSeconds))
                : 0f;

        public static bool IsWithinBuffRadius(Vec3 howlerPosition, Vec3 allyPosition)
        {
            float radiusSq = BalanceCatalog.HowlerScreamBuffRadiusMeters * BalanceCatalog.HowlerScreamBuffRadiusMeters;
            return (allyPosition - howlerPosition).LengthSq <= radiusSq;
        }

        public bool CanTrigger(in ZombieContext ctx)
        {
            return ctx.Archetype == ZombieArchetype.Howler &&
                   ctx.IsAlive &&
                   !ctx.IsCrawler &&
                   !ctx.IsStaggered &&
                   ctx.HasLineOfSight &&
                   ctx.DistanceToTarget <= BalanceCatalog.HowlerScreamTriggerRangeMeters &&
                   Phase == HowlerScreamPhase.Ready &&
                   CooldownRemaining <= 0f;
        }

        public bool BeginTelegraph()
        {
            if (Phase != HowlerScreamPhase.Ready)
                return false;

            Phase = HowlerScreamPhase.Telegraphing;
            TelegraphElapsedSeconds = 0f;
            JustStartedTelegraphThisTick = true;
            JustCompletedScreamThisTick = false;
            WasInterruptedThisTick = false;
            return true;
        }

        public void ExecuteAbility(float dt)
        {
            JustStartedTelegraphThisTick = false;
            JustCompletedScreamThisTick = false;
            WasInterruptedThisTick = false;

            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (Phase == HowlerScreamPhase.Telegraphing)
            {
                TelegraphElapsedSeconds += dt;
                if (TelegraphElapsedSeconds >= BalanceCatalog.HowlerScreamTelegraphSeconds - TimeEpsilon)
                {
                    TelegraphElapsedSeconds = 0f;
                    Phase = HowlerScreamPhase.Cooldown;
                    CooldownRemaining = BalanceCatalog.HowlerScreamCooldownSeconds;
                    JustCompletedScreamThisTick = true;
                }
            }
            else if (Phase == HowlerScreamPhase.Cooldown)
            {
                CooldownRemaining -= dt;
                if (CooldownRemaining <= TimeEpsilon)
                {
                    CooldownRemaining = 0f;
                    Phase = HowlerScreamPhase.Ready;
                }
            }
        }

        public void OnHeadshotInterrupt()
        {
            if (Phase != HowlerScreamPhase.Telegraphing)
                return;

            TelegraphElapsedSeconds = 0f;
            Phase = HowlerScreamPhase.Cooldown;
            CooldownRemaining = BalanceCatalog.HowlerScreamCooldownSeconds;
            WasInterruptedThisTick = true;
            JustCompletedScreamThisTick = false;
        }

        public void Reset()
        {
            Phase = HowlerScreamPhase.Ready;
            TelegraphElapsedSeconds = 0f;
            CooldownRemaining = 0f;
            JustStartedTelegraphThisTick = false;
            JustCompletedScreamThisTick = false;
            WasInterruptedThisTick = false;
        }
    }

    /// <summary>
    /// ArmoredRiot 60% torso/vest mitigation (0.40x damage) and 6.0s ArmorShred vulnerability window.
    /// </summary>
    public sealed class ArmoredRiotArmorState
    {
        public float ArmorShredRemainingSeconds { get; private set; }
        public bool IsPermanentlyShattered { get; private set; }
        public bool IsArmorShredded => IsPermanentlyShattered || ArmorShredRemainingSeconds > 0f;

        public void Tick(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (ArmorShredRemainingSeconds > 0f)
                ArmorShredRemainingSeconds = Math.Max(0f, ArmorShredRemainingSeconds - dt);
        }

        public void ApplyArmorShred(float durationSeconds = BalanceCatalog.ArmoredRiotArmorShredDurationSeconds)
        {
            if (float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) || durationSeconds <= 0f)
                return;

            if (durationSeconds > ArmorShredRemainingSeconds)
                ArmorShredRemainingSeconds = durationSeconds;
        }

        public void ApplyPermanentArmorShatter()
        {
            IsPermanentlyShattered = true;
        }

        public void Reset()
        {
            ArmorShredRemainingSeconds = 0f;
            IsPermanentlyShattered = false;
        }

        public bool IsTorsoHitMitigated(HitZoneKind zone, AmmoModType ammoMod)
        {
            bool isArmoredZone = zone == HitZoneKind.Torso || zone == HitZoneKind.ArmorVest;
            if (!isArmoredZone)
                return false;

            if (IsArmorShredded || ammoMod == AmmoModType.ArmorShred)
                return false;

            return true;
        }

        public float EvaluateZoneDamageMultiplier(
            HitZoneKind zone,
            AmmoModType ammoMod,
            out bool armorMitigated,
            out bool triggeredShred)
        {
            triggeredShred = false;
            if (ammoMod == AmmoModType.ArmorShred)
            {
                ApplyArmorShred(BalanceCatalog.ArmoredRiotArmorShredDurationSeconds);
                triggeredShred = true;
            }

            bool isArmoredZone = zone == HitZoneKind.Torso || zone == HitZoneKind.ArmorVest;
            if (isArmoredZone)
            {
                if (!IsArmorShredded && ammoMod != AmmoModType.ArmorShred)
                {
                    armorMitigated = true;
                    return BalanceCatalog.ArmoredRiotTorsoMitigation;
                }

                armorMitigated = false;
                return 1.0f;
            }

            armorMitigated = false;
            return CoopDismembermentState.GetZoneDamageMultiplier(zone, isArmoredTorsoMitigated: false);
        }
    }

    /// <summary>
    /// Blackout Stalker flanking, reload-triggered ambush burst, auditory memory (8s), and cyan flashlight glint.
    /// </summary>
    public sealed class StalkerAmbushAbility : IArchetypeAbility
    {
        private const float TimeEpsilon = 1e-5f;
        private const float DegToRad = (float)(Math.PI / 180.0);

        public int FlankSign { get; private set; } = 1;
        public bool IsAmbushActive { get; private set; }
        public float AmbushRemainingSeconds { get; private set; }
        public bool HasAuditoryTarget { get; private set; }
        public Vec3 AuditoryTargetPosition { get; private set; }
        public float AuditoryMemoryAgeSeconds { get; private set; }
        public float FlashlightGlintIntensity01 { get; private set; }

        public float CurrentSpeedMultiplier =>
            IsAmbushActive ? BalanceCatalog.StalkerAmbushSpeedMultiplier : 1.0f;

        public void Configure(int entityId)
        {
            FlankSign = (entityId & 1) == 0 ? 1 : -1;
        }

        public bool CanTrigger(in ZombieContext ctx)
        {
            return ctx.Archetype == ZombieArchetype.Stalker &&
                   ctx.IsAlive &&
                   !ctx.IsCrawler &&
                   !ctx.IsStaggered &&
                   !IsAmbushActive &&
                   (ctx.TargetIsReloading || ctx.HasAuditoryTarget || HasAuditoryTarget);
        }

        public void NotifyAuditoryStimulus(Vec3 position, bool isReload)
        {
            HasAuditoryTarget = true;
            AuditoryTargetPosition = position;
            AuditoryMemoryAgeSeconds = 0f;

            if (isReload)
            {
                IsAmbushActive = true;
                AmbushRemainingSeconds = BalanceCatalog.StalkerAmbushDurationSeconds;
            }
        }

        public bool TriggerAmbush()
        {
            if (IsAmbushActive)
                return false;

            IsAmbushActive = true;
            AmbushRemainingSeconds = BalanceCatalog.StalkerAmbushDurationSeconds;
            return true;
        }

        public void ExecuteAbility(float dt)
        {
            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (IsAmbushActive)
            {
                AmbushRemainingSeconds -= dt;
                if (AmbushRemainingSeconds <= TimeEpsilon)
                {
                    AmbushRemainingSeconds = 0f;
                    IsAmbushActive = false;
                }
            }

            if (HasAuditoryTarget)
            {
                AuditoryMemoryAgeSeconds += dt;
                if (AuditoryMemoryAgeSeconds >= BalanceCatalog.StalkerAuditoryMemorySeconds - TimeEpsilon)
                {
                    HasAuditoryTarget = false;
                    AuditoryTargetPosition = default;
                    AuditoryMemoryAgeSeconds = 0f;
                }
            }
        }

        public void OnHeadshotInterrupt()
        {
            IsAmbushActive = false;
            AmbushRemainingSeconds = 0f;
        }

        public Vec3 ComputeFlankWaypoint(Vec3 selfPos, Vec3 playerPos, Vec3 playerForward)
        {
            float dx = selfPos.X - playerPos.X;
            float dz = selfPos.Z - playerPos.Z;
            float distSq = dx * dx + dz * dz;
            if (distSq <= 6.25f) // <= 2.5m: break flank arc and lunge directly
                return playerPos;

            float dist = (float)Math.Sqrt(distSq);
            float dirX;
            float dirZ;
            if (dist > 1e-4f)
            {
                dirX = dx / dist;
                dirZ = dz / dist;
            }
            else
            {
                float fLen = (float)Math.Sqrt(playerForward.X * playerForward.X + playerForward.Z * playerForward.Z);
                dirX = fLen > 1e-4f ? playerForward.X / fLen : 0f;
                dirZ = fLen > 1e-4f ? playerForward.Z / fLen : 1f;
            }

            float angleRad = FlankSign * BalanceCatalog.StalkerFlankAngleDegrees * DegToRad;
            float cos = (float)Math.Cos(angleRad);
            float sin = (float)Math.Sin(angleRad);
            float rotX = dirX * cos - dirZ * sin;
            float rotZ = dirX * sin + dirZ * cos;

            float flankRadius = Math.Max(1.5f, dist * 0.5f);
            return new Vec3(
                playerPos.X + rotX * flankRadius,
                selfPos.Y,
                playerPos.Z + rotZ * flankRadius);
        }

        public float EvaluateFlashlightGlint(Vec3 stalkerHeadPos, Vec3 lightOrigin, Vec3 lightForward, bool flashlightOn)
        {
            if (!flashlightOn)
            {
                FlashlightGlintIntensity01 = 0f;
                return 0f;
            }

            Vec3 toHead = stalkerHeadPos - lightOrigin;
            float dist = toHead.Length;
            if (dist <= 1e-4f || dist > BalanceCatalog.StalkerFlashlightGlintRangeMeters)
            {
                FlashlightGlintIntensity01 = 0f;
                return 0f;
            }

            Vec3 dirToHead = new Vec3(toHead.X / dist, toHead.Y / dist, toHead.Z / dist);
            Vec3 fwdNorm = lightForward.Normalized();
            float dot = Vec3.Dot(fwdNorm, dirToHead);
            if (dot < BalanceCatalog.StalkerFlashlightGlintMinDot)
            {
                FlashlightGlintIntensity01 = 0f;
                return 0f;
            }

            float coneDenom = Math.Max(1e-4f, 1.0f - BalanceCatalog.StalkerFlashlightGlintMinDot);
            float cone01 = Math.Max(0f, Math.Min(1f, (dot - BalanceCatalog.StalkerFlashlightGlintMinDot) / coneDenom));
            float range01 = Math.Max(0f, Math.Min(1f, 1.0f - (dist / BalanceCatalog.StalkerFlashlightGlintRangeMeters)));
            float intensity = Math.Max(0.05f, Math.Min(1f, (0.2f + 0.8f * cone01) * (0.2f + 0.8f * range01)));

            FlashlightGlintIntensity01 = intensity;
            return intensity;
        }

        public void Reset()
        {
            IsAmbushActive = false;
            AmbushRemainingSeconds = 0f;
            HasAuditoryTarget = false;
            AuditoryTargetPosition = default;
            AuditoryMemoryAgeSeconds = 0f;
            FlashlightGlintIntensity01 = 0f;
        }
    }

    public enum SignalHuskBossPhase : byte
    {
        Chasing = 0,
        ChargeTelegraph = 1,
        Charging = 2,
        WallSlamStunned = 3,
        ShockwaveWindup = 4,
        NoduleStaggered = 5
    }

    /// <summary>
    /// SignalHusk Boss state machine: 1.1s telegraphed charge (7.0 m/s), 2.5s wall-slam stun,
    /// 4.5m shockwave (35 dmg + 8.5 m/s knockback), and 2.0s nodule-break stagger.
    /// </summary>
    public sealed class SignalHuskBossAbility : IArchetypeAbility
    {
        public const float ShockwaveWindupSeconds = 0.50f;
        private const float TimeEpsilon = 1e-5f;

        public SignalHuskBossPhase Phase { get; private set; } = SignalHuskBossPhase.Chasing;
        public float PhaseTimerRemainingSeconds { get; private set; }
        public float ChargeCooldownRemaining { get; private set; }
        public float ShockwaveCooldownRemaining { get; private set; }
        public Vec3 ChargeDirection { get; private set; }

        public bool IsStunnedOrStaggered =>
            Phase == SignalHuskBossPhase.WallSlamStunned || Phase == SignalHuskBossPhase.NoduleStaggered;

        public bool IsCharging => Phase == SignalHuskBossPhase.Charging;
        public bool IsTelegraphingCharge => Phase == SignalHuskBossPhase.ChargeTelegraph;

        public bool JustStartedChargeThisTick { get; private set; }
        public bool JustTriggeredShockwaveThisTick { get; private set; }
        public bool JustWallSlammedThisTick { get; private set; }
        public bool JustHitPlayerDuringChargeThisTick { get; private set; }

        public static bool IsWithinShockwaveRadius(Vec3 bossPosition, Vec3 targetPosition)
        {
            float radiusSq = BalanceCatalog.SignalHuskShockwaveRadiusMeters * BalanceCatalog.SignalHuskShockwaveRadiusMeters;
            return (targetPosition - bossPosition).LengthSq <= radiusSq;
        }

        public float GetCurrentMoveSpeed(float baseMoveSpeedMps = 3.5f)
        {
            switch (Phase)
            {
                case SignalHuskBossPhase.Charging:
                    return BalanceCatalog.SignalHuskChargeSpeedMps;
                case SignalHuskBossPhase.Chasing:
                    return float.IsNaN(baseMoveSpeedMps) || float.IsInfinity(baseMoveSpeedMps) || baseMoveSpeedMps <= 0f
                        ? 0f
                        : baseMoveSpeedMps;
                default:
                    return 0f;
            }
        }

        public bool CanTriggerCharge(in ZombieContext ctx)
        {
            return ctx.Archetype == ZombieArchetype.SignalHusk &&
                   ctx.IsAlive &&
                   !ctx.IsStaggered &&
                   Phase == SignalHuskBossPhase.Chasing &&
                   ChargeCooldownRemaining <= 0f &&
                   ctx.HasLineOfSight &&
                   ctx.DistanceToTarget >= BalanceCatalog.SignalHuskChargeTriggerMinMeters &&
                   ctx.DistanceToTarget <= BalanceCatalog.SignalHuskChargeTriggerMaxMeters;
        }

        public bool CanTriggerShockwave(in ZombieContext ctx)
        {
            return ctx.Archetype == ZombieArchetype.SignalHusk &&
                   ctx.IsAlive &&
                   !ctx.IsStaggered &&
                   Phase == SignalHuskBossPhase.Chasing &&
                   ShockwaveCooldownRemaining <= 0f &&
                   ctx.DistanceToTarget <= BalanceCatalog.SignalHuskShockwaveRadiusMeters;
        }

        public bool CanTrigger(in ZombieContext ctx)
        {
            return CanTriggerShockwave(in ctx) || CanTriggerCharge(in ctx);
        }

        public bool BeginChargeTelegraph(Vec3 directionToTarget)
        {
            if (Phase != SignalHuskBossPhase.Chasing || ChargeCooldownRemaining > 0f)
                return false;

            Vec3 horiz = new Vec3(directionToTarget.X, 0f, directionToTarget.Z);
            ChargeDirection = horiz.LengthSq > 1e-6f ? horiz.Normalized() : directionToTarget.Normalized();
            Phase = SignalHuskBossPhase.ChargeTelegraph;
            PhaseTimerRemainingSeconds = BalanceCatalog.SignalHuskChargeTelegraphSeconds;
            return true;
        }

        public bool BeginShockwaveWindup()
        {
            if (Phase != SignalHuskBossPhase.Chasing || ShockwaveCooldownRemaining > 0f)
                return false;

            Phase = SignalHuskBossPhase.ShockwaveWindup;
            PhaseTimerRemainingSeconds = ShockwaveWindupSeconds;
            return true;
        }

        public void ExecuteAbility(float dt)
        {
            JustStartedChargeThisTick = false;
            JustTriggeredShockwaveThisTick = false;
            JustWallSlammedThisTick = false;
            JustHitPlayerDuringChargeThisTick = false;

            if (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f)
                return;

            if (Phase != SignalHuskBossPhase.ChargeTelegraph &&
                Phase != SignalHuskBossPhase.Charging &&
                ChargeCooldownRemaining > 0f)
            {
                ChargeCooldownRemaining = Math.Max(0f, ChargeCooldownRemaining - dt);
            }

            if (Phase != SignalHuskBossPhase.ShockwaveWindup && ShockwaveCooldownRemaining > 0f)
            {
                ShockwaveCooldownRemaining = Math.Max(0f, ShockwaveCooldownRemaining - dt);
            }

            switch (Phase)
            {
                case SignalHuskBossPhase.ChargeTelegraph:
                    PhaseTimerRemainingSeconds -= dt;
                    if (PhaseTimerRemainingSeconds <= TimeEpsilon)
                    {
                        Phase = SignalHuskBossPhase.Charging;
                        PhaseTimerRemainingSeconds = BalanceCatalog.SignalHuskChargeDurationSeconds;
                        JustStartedChargeThisTick = true;
                    }
                    break;

                case SignalHuskBossPhase.Charging:
                    PhaseTimerRemainingSeconds -= dt;
                    if (PhaseTimerRemainingSeconds <= TimeEpsilon)
                    {
                        Phase = SignalHuskBossPhase.Chasing;
                        PhaseTimerRemainingSeconds = 0f;
                        ChargeCooldownRemaining = BalanceCatalog.SignalHuskChargeCooldownSeconds;
                    }
                    break;

                case SignalHuskBossPhase.WallSlamStunned:
                    PhaseTimerRemainingSeconds -= dt;
                    if (PhaseTimerRemainingSeconds <= TimeEpsilon)
                    {
                        Phase = SignalHuskBossPhase.Chasing;
                        PhaseTimerRemainingSeconds = 0f;
                    }
                    break;

                case SignalHuskBossPhase.ShockwaveWindup:
                    PhaseTimerRemainingSeconds -= dt;
                    if (PhaseTimerRemainingSeconds <= TimeEpsilon)
                    {
                        Phase = SignalHuskBossPhase.Chasing;
                        PhaseTimerRemainingSeconds = 0f;
                        ShockwaveCooldownRemaining = BalanceCatalog.SignalHuskShockwaveCooldownSeconds;
                        JustTriggeredShockwaveThisTick = true;
                    }
                    break;

                case SignalHuskBossPhase.NoduleStaggered:
                    PhaseTimerRemainingSeconds -= dt;
                    if (PhaseTimerRemainingSeconds <= TimeEpsilon)
                    {
                        Phase = SignalHuskBossPhase.Chasing;
                        PhaseTimerRemainingSeconds = 0f;
                    }
                    break;
            }
        }

        public void NotifyWallCollision()
        {
            if (Phase != SignalHuskBossPhase.Charging)
                return;

            Phase = SignalHuskBossPhase.WallSlamStunned;
            PhaseTimerRemainingSeconds = BalanceCatalog.SignalHuskWallSlamStunSeconds;
            ChargeCooldownRemaining = BalanceCatalog.SignalHuskChargeCooldownSeconds;
            JustWallSlammedThisTick = true;
        }

        public void NotifyChargeHitPlayer()
        {
            if (Phase != SignalHuskBossPhase.Charging)
                return;

            Phase = SignalHuskBossPhase.Chasing;
            PhaseTimerRemainingSeconds = 0f;
            ChargeCooldownRemaining = BalanceCatalog.SignalHuskChargeCooldownSeconds;
            JustHitPlayerDuringChargeThisTick = true;
        }

        public void NotifyBossNoduleBroken()
        {
            if (Phase == SignalHuskBossPhase.ChargeTelegraph || Phase == SignalHuskBossPhase.Charging)
                ChargeCooldownRemaining = BalanceCatalog.SignalHuskChargeCooldownSeconds;
            else if (Phase == SignalHuskBossPhase.ShockwaveWindup)
                ShockwaveCooldownRemaining = BalanceCatalog.SignalHuskShockwaveCooldownSeconds;

            Phase = SignalHuskBossPhase.NoduleStaggered;
            PhaseTimerRemainingSeconds = BalanceCatalog.BossNoduleStaggerSeconds;
        }

        public void OnHeadshotInterrupt()
        {
            // SignalHusk boss resists standard headshot interrupts; use Back Nodules or Wall Slams.
        }

        public void Reset()
        {
            Phase = SignalHuskBossPhase.Chasing;
            PhaseTimerRemainingSeconds = 0f;
            ChargeCooldownRemaining = 0f;
            ShockwaveCooldownRemaining = 0f;
            ChargeDirection = default;
            JustStartedChargeThisTick = false;
            JustTriggeredShockwaveThisTick = false;
            JustWallSlammedThisTick = false;
            JustHitPlayerDuringChargeThisTick = false;
        }
    }
}
