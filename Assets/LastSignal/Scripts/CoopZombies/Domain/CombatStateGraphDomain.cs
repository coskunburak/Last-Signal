using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum WeaponCycleState : byte
    {
        Equip = 0,
        Ready = 1,
        Firing = 2,
        Reloading = 3,
        MeleeBash = 4,
        SprintLowered = 5
    }

    public enum BossPhaseState : byte
    {
        Stalk = 0,
        BreachBarricade = 1,
        TelegraphRoar = 2,
        EnragedRush = 3,
        MicroStagger = 4,
        Dead = 5
    }

    public readonly struct WeaponTransitionContext
    {
        public readonly bool FireBuffered;
        public readonly bool ReloadBuffered;
        public readonly bool MeleeBuffered;
        public readonly bool IsSprinting;
        public readonly int AmmoInMag;
        public readonly int ReserveAmmo;
        public readonly float StateElapsedSeconds;
        public readonly float ReloadDurationSeconds;

        public WeaponTransitionContext(
            bool fire,
            bool reload,
            bool melee,
            bool sprinting,
            int ammo,
            int reserve,
            float elapsed,
            float reloadDur)
        {
            FireBuffered = fire;
            ReloadBuffered = reload;
            MeleeBuffered = melee;
            IsSprinting = sprinting;
            AmmoInMag = ammo;
            ReserveAmmo = reserve;
            StateElapsedSeconds = elapsed;
            ReloadDurationSeconds = reloadDur;
        }
    }

    public sealed class CombatStateGraphDomain
    {
        public const float ReloadCancelGraceSeconds = 0.08f;
        public const float BossEnrageHpThreshold = 0.40f;
        public const float DefaultEquipDurationSeconds = 0.25f;
        public const float DefaultFireRecoverySeconds = 0.09f;
        public const float DefaultMeleeDurationSeconds = 0.35f;
        public const float DefaultReloadDurationSeconds = 1.60f;

        private static bool IsFiniteNonNegative(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        }

        public static bool CanSprintCancelReload(in WeaponTransitionContext ctx)
        {
            return ctx.IsSprinting
                && ctx.AmmoInMag > 0
                && IsFiniteNonNegative(ctx.StateElapsedSeconds)
                && ctx.StateElapsedSeconds >= ReloadCancelGraceSeconds;
        }

        public static bool CanFireCancelReload(in WeaponTransitionContext ctx)
        {
            return ctx.FireBuffered
                && ctx.AmmoInMag > 0
                && IsFiniteNonNegative(ctx.StateElapsedSeconds)
                && ctx.StateElapsedSeconds >= ReloadCancelGraceSeconds;
        }

        public static bool CanMeleeInterrupt(WeaponCycleState currentState, in WeaponTransitionContext ctx)
        {
            if (!ctx.MeleeBuffered)
                return false;

            switch (currentState)
            {
                case WeaponCycleState.Ready:
                case WeaponCycleState.Firing:
                case WeaponCycleState.SprintLowered:
                    return true;
                case WeaponCycleState.Reloading:
                    return IsFiniteNonNegative(ctx.StateElapsedSeconds)
                        && ctx.StateElapsedSeconds >= ReloadCancelGraceSeconds;
                case WeaponCycleState.Equip:
                case WeaponCycleState.MeleeBash:
                default:
                    return false;
            }
        }

        public static bool CanStartReload(in WeaponTransitionContext ctx, int magCapacity = int.MaxValue)
        {
            if (!ctx.ReloadBuffered || ctx.ReserveAmmo <= 0)
                return false;

            return magCapacity <= 0 || ctx.AmmoInMag < magCapacity;
        }

        public static bool IsReloadComplete(in WeaponTransitionContext ctx)
        {
            if (float.IsNaN(ctx.StateElapsedSeconds) || float.IsNaN(ctx.ReloadDurationSeconds))
                return false;

            if (ctx.ReloadDurationSeconds <= 0f)
                return true;

            return IsFiniteNonNegative(ctx.StateElapsedSeconds)
                && ctx.StateElapsedSeconds >= ctx.ReloadDurationSeconds;
        }

        public static bool CanFireFromReady(in WeaponTransitionContext ctx)
        {
            return ctx.FireBuffered && ctx.AmmoInMag > 0 && !ctx.IsSprinting;
        }

        public static bool IsCombatGroupState(WeaponCycleState state)
        {
            return state == WeaponCycleState.Ready
                || state == WeaponCycleState.Firing
                || state == WeaponCycleState.Reloading
                || state == WeaponCycleState.MeleeBash;
        }

        public static WeaponCycleState ResolveNextWeaponState(
            WeaponCycleState currentState,
            in WeaponTransitionContext ctx,
            int magCapacity = int.MaxValue,
            float equipDuration = DefaultEquipDurationSeconds,
            float fireRecoveryDuration = DefaultFireRecoverySeconds,
            float meleeDuration = DefaultMeleeDurationSeconds)
        {
            float elapsed = IsFiniteNonNegative(ctx.StateElapsedSeconds) ? ctx.StateElapsedSeconds : 0f;

            switch (currentState)
            {
                case WeaponCycleState.Equip:
                    return elapsed >= Math.Max(0f, equipDuration)
                        ? WeaponCycleState.Ready
                        : WeaponCycleState.Equip;

                case WeaponCycleState.MeleeBash:
                    return elapsed >= Math.Max(0f, meleeDuration)
                        ? WeaponCycleState.Ready
                        : WeaponCycleState.MeleeBash;

                case WeaponCycleState.SprintLowered:
                    if (CanMeleeInterrupt(WeaponCycleState.SprintLowered, in ctx))
                        return WeaponCycleState.MeleeBash;

                    return !ctx.IsSprinting
                        ? WeaponCycleState.Ready
                        : WeaponCycleState.SprintLowered;

                case WeaponCycleState.Reloading:
                    if (IsReloadComplete(in ctx))
                        return WeaponCycleState.Ready;
                    if (CanMeleeInterrupt(WeaponCycleState.Reloading, in ctx))
                        return WeaponCycleState.MeleeBash;
                    if (CanFireCancelReload(in ctx))
                        return WeaponCycleState.Firing;
                    if (CanSprintCancelReload(in ctx))
                        return WeaponCycleState.SprintLowered;
                    return WeaponCycleState.Reloading;

                case WeaponCycleState.Firing:
                    if (CanMeleeInterrupt(WeaponCycleState.Firing, in ctx))
                        return WeaponCycleState.MeleeBash;

                    if (elapsed >= Math.Max(0f, fireRecoveryDuration))
                    {
                        if (ctx.IsSprinting)
                            return WeaponCycleState.SprintLowered;
                        if (CanStartReload(in ctx, magCapacity))
                            return WeaponCycleState.Reloading;
                        if (!ctx.FireBuffered || ctx.AmmoInMag <= 0)
                            return WeaponCycleState.Ready;
                    }
                    return WeaponCycleState.Firing;

                case WeaponCycleState.Ready:
                default:
                    if (CanMeleeInterrupt(WeaponCycleState.Ready, in ctx))
                        return WeaponCycleState.MeleeBash;
                    if (CanFireFromReady(in ctx))
                        return WeaponCycleState.Firing;
                    if (ctx.IsSprinting)
                        return WeaponCycleState.SprintLowered;
                    if (CanStartReload(in ctx, magCapacity))
                        return WeaponCycleState.Reloading;
                    return WeaponCycleState.Ready;
            }
        }

        public static bool IsBossEnraged(float hpRatio01)
        {
            return !float.IsNaN(hpRatio01) && hpRatio01 > 0f && hpRatio01 <= BossEnrageHpThreshold;
        }

        public static BossPhaseState EvaluateBossPhase(
            float hpRatio01,
            bool inBarricadeRange,
            bool staggered,
            bool roarCooldownReady)
        {
            if (float.IsNaN(hpRatio01) || hpRatio01 <= 0f)
                return BossPhaseState.Dead;

            if (staggered)
                return BossPhaseState.MicroStagger;

            if (hpRatio01 <= BossEnrageHpThreshold)
                return BossPhaseState.EnragedRush;

            if (roarCooldownReady)
                return BossPhaseState.TelegraphRoar;

            if (inBarricadeRange)
                return BossPhaseState.BreachBarricade;

            return BossPhaseState.Stalk;
        }
    }
}
