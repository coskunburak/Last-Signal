namespace LastSignal.CoopZombies.Domain
{
    public enum StatModifierTarget : byte
    {
        MaxHealth = 0,
        ReloadSpeed = 1,
        FireRate = 2,
        CritMultiplier = 3,
        MoveSpeed = 4
    }

    public enum ElementalModKind : byte
    {
        None = 0,
        Incendiary = 1,
        CryoSlow = 2,
        ChainShock = 3,
        ArmorPiercing = 4
    }

    public readonly struct StatAggregateResult
    {
        public readonly float MaxHealthMultiplier;
        public readonly float ReloadSpeedMultiplier;
        public readonly float FireRateMultiplier;
        public readonly float CritMultiplierBonus;
        public readonly float MoveSpeedMultiplier;

        public StatAggregateResult(float hp, float reload, float fireRate, float crit, float move)
        {
            MaxHealthMultiplier = hp;
            ReloadSpeedMultiplier = reload;
            FireRateMultiplier = fireRate;
            CritMultiplierBonus = crit;
            MoveSpeedMultiplier = move;
        }
    }

    /// <summary>
    /// Pure C# domain enforcing deterministic perk/mod stat caps and elemental internal cooldown gates.
    /// </summary>
    public sealed class ModularModifierPipelineDomain
    {
        public const float MinStatMultiplier = 0.25f;
        public const float MaxHealthCap = 2.50f;
        public const float MaxReloadSpeedCap = 2.00f;
        public const float MaxFireRateCap = 1.65f;
        public const float MaxCritBonusCap = 2.00f;
        public const float MaxMoveSpeedCap = 1.35f;

        public const float IncendiaryCooldownSeconds = 0.50f;
        public const float CryoSlowCooldownSeconds = 0.40f;
        public const float ChainShockCooldownSeconds = 1.50f;
        public const float ArmorPiercingCooldownSeconds = 0.00f;

        private const float CooldownEpsilon = 1e-5f;

        public static StatAggregateResult Identity => new StatAggregateResult(1f, 1f, 1f, 0f, 1f);

        public static StatAggregateResult ClampAggregate(
            float hpMult,
            float reloadMult,
            float fireRateMult,
            float critBonus,
            float moveMult)
        {
            return new StatAggregateResult(
                ClampFinite(hpMult, 1f, MinStatMultiplier, MaxHealthCap),
                ClampFinite(reloadMult, 1f, MinStatMultiplier, MaxReloadSpeedCap),
                ClampFinite(fireRateMult, 1f, MinStatMultiplier, MaxFireRateCap),
                ClampFinite(critBonus, 0f, 0f, MaxCritBonusCap),
                ClampFinite(moveMult, 1f, MinStatMultiplier, MaxMoveSpeedCap));
        }

        public static StatAggregateResult ApplyStatBonus(
            in StatAggregateResult current,
            StatModifierTarget target,
            float additiveBonus)
        {
            float delta = (float.IsNaN(additiveBonus) || float.IsInfinity(additiveBonus)) ? 0f : additiveBonus;
            float hp = current.MaxHealthMultiplier;
            float reload = current.ReloadSpeedMultiplier;
            float fireRate = current.FireRateMultiplier;
            float crit = current.CritMultiplierBonus;
            float move = current.MoveSpeedMultiplier;

            switch (target)
            {
                case StatModifierTarget.MaxHealth:
                    hp += delta;
                    break;
                case StatModifierTarget.ReloadSpeed:
                    reload += delta;
                    break;
                case StatModifierTarget.FireRate:
                    fireRate += delta;
                    break;
                case StatModifierTarget.CritMultiplier:
                    crit += delta;
                    break;
                case StatModifierTarget.MoveSpeed:
                    move += delta;
                    break;
            }

            return ClampAggregate(hp, reload, fireRate, crit, move);
        }

        public static float GetElementalCooldownSeconds(ElementalModKind kind)
        {
            switch (kind)
            {
                case ElementalModKind.Incendiary:
                    return IncendiaryCooldownSeconds;
                case ElementalModKind.CryoSlow:
                    return CryoSlowCooldownSeconds;
                case ElementalModKind.ChainShock:
                    return ChainShockCooldownSeconds;
                case ElementalModKind.ArmorPiercing:
                    return ArmorPiercingCooldownSeconds;
                default:
                    return float.PositiveInfinity;
            }
        }

        public static bool CanTriggerElementalProc(ElementalModKind kind, float lastProcTime, float simTime)
        {
            if (kind == ElementalModKind.None)
                return false;

            if (float.IsNaN(simTime) || float.IsInfinity(simTime))
                return false;

            float cooldown = GetElementalCooldownSeconds(kind);
            if (float.IsPositiveInfinity(cooldown))
                return false;

            if (float.IsNegativeInfinity(lastProcTime))
                return true;

            if (float.IsNaN(lastProcTime) || float.IsPositiveInfinity(lastProcTime))
                return false;

            if (simTime < lastProcTime)
                return false;

            if (cooldown <= 0f)
                return true;

            return (simTime - lastProcTime) >= (cooldown - CooldownEpsilon);
        }

        private static float ClampFinite(float value, float nanDefault, float min, float max)
        {
            if (float.IsNaN(value))
                return nanDefault;
            if (value < min)
                return min;
            if (value > max)
                return max;
            return value;
        }
    }
}
