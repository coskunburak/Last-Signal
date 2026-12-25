using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC kinetic zombie mechanics for Mixamo <c>Zombie Kicking.fbx</c> (Heavy Breach, Close-Quarters Push Kick),
    /// <c>Zombie Attack (2).fbx</c> (Committed Dual-Hand Alternation &amp; Running Lunge Strike),
    /// and <c>Zombie Turn.fbx</c> (Mirrored Sharp Pivot / Flank-Turn). Drives authoritative state transitions
    /// without allocations across 1P Solo and #if LS_HAS_NGO Co-op.
    /// </summary>
    public sealed class CoopZombieKineticMechanics
    {
        public const float TurnTriggerAngleDegrees = 75f;
        public const float TurnDurationSeconds = 0.48f;
        public const float TurnCooldownSeconds = 3.50f;
        public const float AttackAnimHoldSeconds = 0.88f;
        public const float KickAnimHoldSeconds = 0.95f;
        public const float BarricadeKickLeadSeconds = 0.55f;
        public const float StandardKickDamageMultiplier = 1.20f;
        public const float HeavyKickDamageMultiplier = 1.30f;
        public const float StandardKickKnockbackMps = 3.8f;
        public const float HeavyKickKnockbackMps = 5.5f;
        public const float StandardMeleeImpactDelaySeconds = 0.36f;
        public const float KickMeleeImpactDelaySeconds = 0.40f;
        public const float MeleeImpactRangeGraceMeters = 0.55f;
        public const float CloseQuartersKickRangeMeters = 1.15f;
        public const float CloseQuartersKickCooldownSeconds = 2.60f;
        public const float LungeMinRangeMeters = 1.80f;
        public const float LungeMaxRangeMeters = 2.65f;
        public const float LungeMaxAngleDegrees = 35f;
        public const float LungeDurationSeconds = 0.28f;
        public const float LungeSpeedMps = 4.20f;
        public const float LungeCooldownSeconds = 3.20f;

        private float _turnTimer;
        private float _turnCooldown;
        private Quaternion _turnStartRot;
        private Quaternion _turnTargetRot;
        private bool _isTurning;
        private bool _turnMirror;
        private float _attackHoldTimer;
        private float _kickHoldTimer;
        private float _closeKickCooldown;
        private float _lungeTimer;
        private float _lungeCooldown;
        private Vector3 _lungeDir;
        private bool _hasPendingMeleeStrike;
        private float _pendingMeleeTimer;
        private int _pendingMeleeDamage;
        private float _pendingMeleeKnockbackMps;
        private bool _pendingMeleeIsKick;

        public bool IsTurning => _isTurning;
        public bool TurnMirror => _turnMirror;
        public bool IsAttackHoldActive => _attackHoldTimer > 0f;
        public bool IsKickHoldActive => _kickHoldTimer > 0f;
        public bool IsAttackCommitActive => _attackHoldTimer > 0f || _kickHoldTimer > 0f || _hasPendingMeleeStrike;
        public bool IsLunging => _lungeTimer > 0f;
        public float TurnCooldownRemaining => _turnCooldown;
        public float CloseKickCooldownRemaining => _closeKickCooldown;
        public float LungeCooldownRemaining => _lungeCooldown;
        public bool HasPendingMeleeStrike => _hasPendingMeleeStrike;
        public float PendingMeleeTimeRemaining => _pendingMeleeTimer;
        public int AttackSequenceId { get; private set; }
        public bool UseAlternateSwipe { get; private set; }

        public static bool ShouldTriggerHeavyKick(ZombieArchetype archetype, bool isCrawler, int upcomingMeleeStrikeIndex)
        {
            if (isCrawler)
                return false;

            if (archetype == ZombieArchetype.ArmoredRiot || archetype == ZombieArchetype.SignalHusk)
                return (upcomingMeleeStrikeIndex % 2) == 1;

            return (upcomingMeleeStrikeIndex % 3) == 2;
        }

        public static void GetKickProfile(ZombieArchetype archetype, out float damageMultiplier, out float knockbackSpeedMps)
        {
            if (archetype == ZombieArchetype.ArmoredRiot || archetype == ZombieArchetype.SignalHusk)
            {
                damageMultiplier = HeavyKickDamageMultiplier;
                knockbackSpeedMps = HeavyKickKnockbackMps;
                return;
            }

            damageMultiplier = StandardKickDamageMultiplier;
            knockbackSpeedMps = StandardKickKnockbackMps;
        }

        public static bool ShouldUseBarricadeBreachKick(
            ZombieArchetype archetype,
            bool isCrawler,
            int tearCycleIndex,
            float currentTearTimer,
            float tearDurationSeconds)
        {
            return ShouldUseBarricadeBreachKick(
                archetype,
                isCrawler,
                tearCycleIndex,
                currentTearTimer,
                tearDurationSeconds,
                remainingPlanks: -1);
        }

        public static bool ShouldUseBarricadeBreachKick(
            ZombieArchetype archetype,
            bool isCrawler,
            int tearCycleIndex,
            float currentTearTimer,
            float tearDurationSeconds,
            int remainingPlanks)
        {
            if (isCrawler)
                return false;

            bool eligible = remainingPlanks == 1
                            || archetype == ZombieArchetype.ArmoredRiot
                            || archetype == ZombieArchetype.SignalHusk
                            || ((tearCycleIndex & 1) == 1);
            if (!eligible)
                return false;

            float leadThreshold = Mathf.Max(0.15f, tearDurationSeconds - BarricadeKickLeadSeconds);
            return currentTearTimer >= leadThreshold;
        }

        public static float ComputeHorizontalSignedAngleDegrees(Vector3 currentForward, Vector3 toTarget)
        {
            Vector3 fwdXZ = new Vector3(currentForward.x, 0f, currentForward.z);
            Vector3 dirXZ = new Vector3(toTarget.x, 0f, toTarget.z);
            if (fwdXZ.sqrMagnitude < 0.0001f || dirXZ.sqrMagnitude < 0.0001f)
                return 0f;

            return Vector3.SignedAngle(fwdXZ, dirXZ, Vector3.up);
        }

        public void Reset()
        {
            _turnTimer = 0f;
            _turnCooldown = 0f;
            _turnStartRot = Quaternion.identity;
            _turnTargetRot = Quaternion.identity;
            _isTurning = false;
            _turnMirror = false;
            _attackHoldTimer = 0f;
            _kickHoldTimer = 0f;
            _closeKickCooldown = 0f;
            _lungeTimer = 0f;
            _lungeCooldown = 0f;
            _lungeDir = Vector3.zero;
            AttackSequenceId = 0;
            UseAlternateSwipe = false;
            CancelPendingMeleeStrike();
        }

        public bool ShouldTriggerCloseQuartersKick(ZombieArchetype archetype, bool isCrawler, float distToTarget)
        {
            if (isCrawler || _closeKickCooldown > 0f)
                return false;

            return distToTarget <= CloseQuartersKickRangeMeters;
        }

        public void MarkCloseQuartersKickUsed()
        {
            _closeKickCooldown = CloseQuartersKickCooldownSeconds;
        }

        public void StartAttackCommit(bool isKick, float holdDuration = -1f)
        {
            AttackSequenceId++;
            CancelTurn();

            if (isKick)
            {
                float d = holdDuration > 0f ? holdDuration : KickAnimHoldSeconds;
                _kickHoldTimer = Mathf.Max(_kickHoldTimer, d);
                _attackHoldTimer = 0f;
            }
            else
            {
                float d = holdDuration > 0f ? holdDuration : AttackAnimHoldSeconds;
                _attackHoldTimer = Mathf.Max(_attackHoldTimer, d);
                _kickHoldTimer = 0f;
                UseAlternateSwipe = !UseAlternateSwipe;
            }
        }

        public void CancelAttackCommit()
        {
            _attackHoldTimer = 0f;
            _kickHoldTimer = 0f;
            _lungeTimer = 0f;
            CancelPendingMeleeStrike();
        }

        public void SchedulePendingMeleeStrike(int damage, float knockbackSpeedMps, bool isKick)
        {
            _hasPendingMeleeStrike = true;
            _pendingMeleeTimer = isKick ? KickMeleeImpactDelaySeconds : StandardMeleeImpactDelaySeconds;
            _pendingMeleeDamage = damage;
            _pendingMeleeKnockbackMps = knockbackSpeedMps;
            _pendingMeleeIsKick = isKick;
        }

        public void CancelPendingMeleeStrike()
        {
            _hasPendingMeleeStrike = false;
            _pendingMeleeTimer = 0f;
            _pendingMeleeDamage = 0;
            _pendingMeleeKnockbackMps = 0f;
            _pendingMeleeIsKick = false;
        }

        public bool TickPendingMeleeStrike(float dt, out int damage, out float knockbackSpeedMps, out bool isKick)
        {
            if (!_hasPendingMeleeStrike)
            {
                damage = 0;
                knockbackSpeedMps = 0f;
                isKick = false;
                return false;
            }

            if (dt > 0f)
                _pendingMeleeTimer -= dt;

            if (_pendingMeleeTimer <= 0f)
            {
                damage = _pendingMeleeDamage;
                knockbackSpeedMps = _pendingMeleeKnockbackMps;
                isKick = _pendingMeleeIsKick;
                CancelPendingMeleeStrike();
                return true;
            }

            damage = 0;
            knockbackSpeedMps = 0f;
            isKick = false;
            return false;
        }

        public void StartKickHold(float duration = KickAnimHoldSeconds)
        {
            _kickHoldTimer = Mathf.Max(_kickHoldTimer, duration);
            CancelTurn();
        }

        public void CancelTurn()
        {
            _isTurning = false;
            _turnTimer = 0f;
        }

        public bool TryBeginRunningLunge(
            Transform zombieTransform,
            Vector3 targetWorldPos,
            bool isCrawler,
            float currentMoveSpeed,
            float distToTarget,
            float meleeReachMeters)
        {
            if (isCrawler || _isTurning || IsAttackCommitActive || _lungeCooldown > 0f || zombieTransform == null)
                return false;

            if (currentMoveSpeed < 3.45f)
                return false;

            if (distToTarget <= meleeReachMeters || distToTarget > LungeMaxRangeMeters)
                return false;

            Vector3 toTarget = targetWorldPos - zombieTransform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f)
                return false;

            float absAngle = Mathf.Abs(ComputeHorizontalSignedAngleDegrees(zombieTransform.forward, toTarget));
            if (absAngle > LungeMaxAngleDegrees)
                return false;

            _lungeDir = toTarget.normalized;
            _lungeTimer = LungeDurationSeconds;
            _lungeCooldown = LungeCooldownSeconds;
            return true;
        }

        public bool TickLungeDisplacement(float dt, out Vector3 displacement)
        {
            if (_lungeTimer <= 0f || dt <= 0f)
            {
                displacement = Vector3.zero;
                return false;
            }

            float stepDt = Mathf.Min(dt, _lungeTimer);
            float progress = 1f - Mathf.Clamp01(_lungeTimer / LungeDurationSeconds);
            float easeOut = Mathf.Lerp(1.15f, 0.35f, progress);
            _lungeTimer = Mathf.Max(0f, _lungeTimer - dt);

            displacement = _lungeDir * (LungeSpeedMps * easeOut * stepDt);
            return true;
        }

        public bool TryBeginSharpTurn(
            Transform zombieTransform,
            Vector3 targetWorldPos,
            bool isCrawler,
            float distToTarget,
            float meleeReachMeters)
        {
            if (isCrawler || _isTurning || _turnCooldown > 0f || zombieTransform == null)
                return false;

            if (distToTarget <= meleeReachMeters * 0.95f)
                return false;

            Vector3 toTarget = targetWorldPos - zombieTransform.position;
            float signedAngle = ComputeHorizontalSignedAngleDegrees(zombieTransform.forward, toTarget);
            if (Mathf.Abs(signedAngle) < TurnTriggerAngleDegrees)
                return false;

            toTarget.y = 0f;
            if (toTarget.sqrMagnitude < 0.0001f)
                return false;

            _turnStartRot = zombieTransform.rotation;
            _turnTargetRot = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
            _turnMirror = signedAngle < 0f;
            _turnTimer = TurnDurationSeconds;
            _turnCooldown = TurnCooldownSeconds;
            _isTurning = true;
            return true;
        }

        public void TickTimers(float dt)
        {
            if (dt <= 0f)
                return;

            if (_turnCooldown > 0f)
                _turnCooldown = Mathf.Max(0f, _turnCooldown - dt);

            if (_attackHoldTimer > 0f)
                _attackHoldTimer = Mathf.Max(0f, _attackHoldTimer - dt);

            if (_kickHoldTimer > 0f)
                _kickHoldTimer = Mathf.Max(0f, _kickHoldTimer - dt);

            if (_closeKickCooldown > 0f)
                _closeKickCooldown = Mathf.Max(0f, _closeKickCooldown - dt);

            if (_lungeCooldown > 0f)
                _lungeCooldown = Mathf.Max(0f, _lungeCooldown - dt);
        }

        public bool TickTurnRotation(Transform zombieTransform, float dt)
        {
            if (!_isTurning)
                return false;

            if (dt > 0f)
                _turnTimer = Mathf.Max(0f, _turnTimer - dt);

            float t = 1f - Mathf.Clamp01(_turnTimer / TurnDurationSeconds);
            float smoothT = t * t * (3f - 2f * t);
            if (zombieTransform != null)
                zombieTransform.rotation = Quaternion.Slerp(_turnStartRot, _turnTargetRot, smoothT);

            if (_turnTimer <= 0f)
                _isTurning = false;

            return _isTurning;
        }
    }
}
