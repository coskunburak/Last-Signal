using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum QuickMeleePhase : byte
    {
        Ready = 0,
        Windup = 1,
        Active = 2,
        Recovery = 3
    }

    public readonly struct MeleeStrikeResult
    {
        public readonly bool Hit;
        public readonly ushort ZombieId;
        public readonly bool IsKill;
        public readonly float StaggerSeconds;
        public readonly int DamageApplied;
        public readonly int ShoveTargetCount;
        public readonly int SignalPointsAwarded;

        public MeleeStrikeResult(
            bool hit,
            ushort zombieId,
            bool isKill,
            float staggerSeconds,
            int damageApplied = 0,
            int shoveTargetCount = 0,
            int signalPointsAwarded = 0)
        {
            Hit = hit;
            ZombieId = zombieId;
            IsKill = isKill;
            StaggerSeconds = staggerSeconds;
            DamageApplied = damageApplied;
            ShoveTargetCount = shoveTargetCount;
            SignalPointsAwarded = signalPointsAwarded;
        }
    }

    /// <summary>
    /// Pure C# deterministic player stamina state shared by sprint, jump, and quick-melee (LS-DOC-05 / ADR-005).
    /// </summary>
    public sealed class CoopStaminaDomain
    {
        public const float MaxStamina = 100f;
        public const float SprintDrainPerSecond = 18f;
        public const float JumpCost = 10f;
        public const float QuickMeleeCost = BalanceCatalog.QuickMeleeStaminaCost;
        public const float RegenDelaySeconds = 1.25f;
        public const float BaseRegenPerSecond = 22f;
        public const float OverdriveRegenMultiplier = 1.40f;
        public const float ResumeThreshold = 25f;

        public float CurrentStamina { get; private set; } = MaxStamina;
        public float NormalizedStamina => CurrentStamina / MaxStamina;
        public bool IsExhausted { get; private set; }
        public float RegenDelayRemaining { get; private set; }
        public bool CanSprint => !IsExhausted && CurrentStamina > 0f;
        public bool CanQuickMelee => CurrentStamina >= QuickMeleeCost;

        public bool CanSpend(float amount)
        {
            return !float.IsNaN(amount) && !float.IsInfinity(amount) && amount >= 0f && CurrentStamina >= amount;
        }

        public bool TrySpend(float amount)
        {
            if (!CanSpend(amount))
                return false;

            if (amount <= 0f)
                return true;

            CurrentStamina = Math.Max(0f, CurrentStamina - amount);
            RegenDelayRemaining = RegenDelaySeconds;
            if (CurrentStamina <= 0f)
            {
                CurrentStamina = 0f;
                IsExhausted = true;
            }
            return true;
        }

        public bool TrySpendForQuickMelee() => TrySpend(QuickMeleeCost);

        public bool TrySpendForJump() => TrySpend(JumpCost);

        public void Tick(float deltaSeconds, bool isSprinting, bool hasOverdrive)
        {
            Tick(deltaSeconds, isSprinting, hasOverdrive, hasPowerSurge: false);
        }

        public void Tick(float deltaSeconds, bool isSprinting, bool hasOverdrive, bool hasPowerSurge)
        {
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f)
                return;

            if (isSprinting && CanSprint)
            {
                float drain = Math.Min(CurrentStamina, SprintDrainPerSecond * deltaSeconds);
                if (drain > 0f)
                    TrySpend(drain);
                return;
            }

            float delayed = Math.Min(deltaSeconds, RegenDelayRemaining);
            RegenDelayRemaining = Math.Max(0f, RegenDelayRemaining - delayed);

            float regenDt = deltaSeconds - delayed;
            if (regenDt > 0f)
            {
                float rate = hasOverdrive ? BaseRegenPerSecond * OverdriveRegenMultiplier : BaseRegenPerSecond;
                if (hasPowerSurge)
                    rate *= BalanceCatalog.PowerSurgeStaminaRegenMultiplier;
                CurrentStamina = Math.Min(MaxStamina, CurrentStamina + rate * regenDt);
                if (CurrentStamina >= ResumeThreshold)
                    IsExhausted = false;
            }
        }

        public void Restore(float value, bool exhausted = false, float regenDelay = 0f)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                value = MaxStamina;

            CurrentStamina = Math.Max(0f, Math.Min(MaxStamina, value));
            IsExhausted = CurrentStamina <= 0f || (exhausted && CurrentStamina < ResumeThreshold);
            RegenDelayRemaining = float.IsNaN(regenDelay) || float.IsInfinity(regenDelay)
                ? 0f
                : Math.Max(0f, Math.Min(RegenDelaySeconds, regenDelay));
        }

        public void Reset() => Restore(MaxStamina, exhausted: false, regenDelay: 0f);
    }

    /// <summary>
    /// Deterministic quick-melee cooldown (0.75s) and Crowbar swing phase state machine (S009).
    /// </summary>
    public sealed class CoopQuickMeleeState
    {
        public const float CooldownSeconds = BalanceCatalog.QuickMeleeCooldownSeconds;
        public const float VisualSwingSeconds = 0.42f;
        public const float WindupSeconds = 0.08f;
        public const float ActiveSeconds = 0.10f;
        public const float RecoverySeconds = 0.57f;

        public QuickMeleePhase Phase { get; private set; } = QuickMeleePhase.Ready;
        public float CooldownRemaining { get; private set; }
        public float VisualSwingRemaining { get; private set; }
        public bool StrikePending { get; private set; }
        public bool IsSwingVisualActive => VisualSwingRemaining > 0f;
        public float SwingProgress01 => VisualSwingRemaining > 0f
            ? Math.Max(0f, Math.Min(1f, 1f - (VisualSwingRemaining / VisualSwingSeconds)))
            : 0f;
        public ulong SwingSequence { get; private set; }
        public bool CanMelee => CooldownRemaining <= 0f;

        public bool TryBeginSwing(CoopStaminaDomain stamina)
        {
            if (!CanMelee || stamina == null || !stamina.TrySpendForQuickMelee())
                return false;

            SwingSequence++;
            CooldownRemaining = CooldownSeconds;
            VisualSwingRemaining = VisualSwingSeconds;
            StrikePending = true;
            Phase = QuickMeleePhase.Windup;
            return true;
        }

        public void Tick(float deltaSeconds) => Tick(deltaSeconds, out _);

        public bool Tick(float deltaSeconds, out bool triggerStrike)
        {
            triggerStrike = false;
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f)
                return false;

            if (VisualSwingRemaining > 0f)
                VisualSwingRemaining = Math.Max(0f, VisualSwingRemaining - deltaSeconds);

            if (CooldownRemaining > 0f)
                CooldownRemaining = Math.Max(0f, CooldownRemaining - deltaSeconds);

            float elapsed = CooldownSeconds - CooldownRemaining;
            if (StrikePending && elapsed >= WindupSeconds)
            {
                StrikePending = false;
                triggerStrike = true;
            }

            if (CooldownRemaining <= 0f)
            {
                Phase = QuickMeleePhase.Ready;
                return triggerStrike;
            }

            if (elapsed < WindupSeconds)
                Phase = QuickMeleePhase.Windup;
            else if (elapsed < WindupSeconds + ActiveSeconds)
                Phase = QuickMeleePhase.Active;
            else
                Phase = QuickMeleePhase.Recovery;

            return triggerStrike;
        }

        public void CancelVisual()
        {
            VisualSwingRemaining = 0f;
            StrikePending = false;
        }

        public void Reset()
        {
            Phase = QuickMeleePhase.Ready;
            CooldownRemaining = 0f;
            VisualSwingRemaining = 0f;
            StrikePending = false;
            SwingSequence = 0;
        }
    }
}
