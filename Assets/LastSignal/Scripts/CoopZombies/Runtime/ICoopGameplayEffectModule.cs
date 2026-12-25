using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public interface ICoopGameplayEffectModule
    {
        string DisplayName { get; }
        ElementalModKind ElementalKind { get; }
        void AccumulateStats(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult);
    }

    [Serializable]
    [AddTypeMenu("Stats/Stat Boost")]
    public sealed class StatBoostModule : ICoopGameplayEffectModule
    {
        [SerializeField] private StatModifierTarget _target = StatModifierTarget.MaxHealth;
        [SerializeField] private float _additiveBonus = 0.25f;

        public StatBoostModule()
        {
        }

        public StatBoostModule(StatModifierTarget target, float additiveBonus)
        {
            _target = target;
            _additiveBonus = additiveBonus;
        }

        public StatModifierTarget Target => _target;
        public float AdditiveBonus => _additiveBonus;
        public string DisplayName => $"Stat Boost ({_target})";
        public ElementalModKind ElementalKind => ElementalModKind.None;

        public void AccumulateStats(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult)
        {
            if (float.IsNaN(_additiveBonus) || float.IsInfinity(_additiveBonus))
                return;

            switch (_target)
            {
                case StatModifierTarget.MaxHealth:
                    hpMult += _additiveBonus;
                    break;
                case StatModifierTarget.ReloadSpeed:
                    reloadMult += _additiveBonus;
                    break;
                case StatModifierTarget.FireRate:
                    fireRateMult += _additiveBonus;
                    break;
                case StatModifierTarget.CritMultiplier:
                    critBonus += _additiveBonus;
                    break;
                case StatModifierTarget.MoveSpeed:
                    moveMult += _additiveBonus;
                    break;
            }
        }
    }

    [Serializable]
    [AddTypeMenu("Elemental/Incendiary Burn")]
    public sealed class IncendiaryBurnModule : ICoopGameplayEffectModule
    {
        [SerializeField] private float _burnDps = 22f;
        [SerializeField] private float _durationSeconds = 4.0f;
        [SerializeField] private float _spreadRadiusMeters = 2.5f;
        [SerializeField] private int _maxSpreadTargets = 2;

        public IncendiaryBurnModule()
        {
        }

        public IncendiaryBurnModule(
            float burnDps,
            float durationSeconds,
            float spreadRadiusMeters,
            int maxSpreadTargets)
        {
            _burnDps = burnDps;
            _durationSeconds = durationSeconds;
            _spreadRadiusMeters = spreadRadiusMeters;
            _maxSpreadTargets = maxSpreadTargets;
        }

        public float BurnDps => _burnDps;
        public float DurationSeconds => _durationSeconds;
        public float SpreadRadiusMeters => _spreadRadiusMeters;
        public int MaxSpreadTargets => _maxSpreadTargets;
        public string DisplayName => "Incendiary Burn";
        public ElementalModKind ElementalKind => ElementalModKind.Incendiary;

        public void AccumulateStats(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult)
        {
        }
    }

    [Serializable]
    [AddTypeMenu("Elemental/Cryo Slow")]
    public sealed class CryoSlowModule : ICoopGameplayEffectModule
    {
        [SerializeField] private float _slowFactor01 = 0.50f;
        [SerializeField] private float _durationSeconds = 4.0f;
        [SerializeField] private float _shatterBonusDamageMultiplier = 0.15f;

        public CryoSlowModule()
        {
        }

        public CryoSlowModule(
            float slowFactor01,
            float durationSeconds,
            float shatterBonusDamageMultiplier)
        {
            _slowFactor01 = slowFactor01;
            _durationSeconds = durationSeconds;
            _shatterBonusDamageMultiplier = shatterBonusDamageMultiplier;
        }

        public float SlowFactor01 => _slowFactor01;
        public float DurationSeconds => _durationSeconds;
        public float ShatterBonusDamageMultiplier => _shatterBonusDamageMultiplier;
        public string DisplayName => "Cryo Slow";
        public ElementalModKind ElementalKind => ElementalModKind.CryoSlow;

        public void AccumulateStats(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult)
        {
        }
    }

    [Serializable]
    [AddTypeMenu("Elemental/Chain Shock Arc")]
    public sealed class ChainShockArcModule : ICoopGameplayEffectModule
    {
        [SerializeField] private float _arcDamage = 85f;
        [SerializeField] private float _jumpRadiusMeters = 6.0f;
        [SerializeField] private int _maxJumps = 3;
        [SerializeField] private float _stunDurationSeconds = 1.0f;

        public ChainShockArcModule()
        {
        }

        public ChainShockArcModule(
            float arcDamage,
            float jumpRadiusMeters,
            int maxJumps,
            float stunDurationSeconds)
        {
            _arcDamage = arcDamage;
            _jumpRadiusMeters = jumpRadiusMeters;
            _maxJumps = maxJumps;
            _stunDurationSeconds = stunDurationSeconds;
        }

        public float ArcDamage => _arcDamage;
        public float JumpRadiusMeters => _jumpRadiusMeters;
        public int MaxJumps => _maxJumps;
        public float StunDurationSeconds => _stunDurationSeconds;
        public string DisplayName => "Chain Shock Arc";
        public ElementalModKind ElementalKind => ElementalModKind.ChainShock;

        public void AccumulateStats(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult)
        {
        }
    }

    [Serializable]
    [AddTypeMenu("Elemental/Armor Piercing")]
    public sealed class ArmorPiercingModule : ICoopGameplayEffectModule
    {
        [SerializeField] private float _armorIgnoreRatio01 = 0.75f;
        [SerializeField] private float _bossBonusMultiplier = 0.40f;
        [SerializeField] private bool _shattersRiotArmor = true;

        public ArmorPiercingModule()
        {
        }

        public ArmorPiercingModule(
            float armorIgnoreRatio01,
            float bossBonusMultiplier,
            bool shattersRiotArmor)
        {
            _armorIgnoreRatio01 = armorIgnoreRatio01;
            _bossBonusMultiplier = bossBonusMultiplier;
            _shattersRiotArmor = shattersRiotArmor;
        }

        public float ArmorIgnoreRatio01 => _armorIgnoreRatio01;
        public float BossBonusMultiplier => _bossBonusMultiplier;
        public bool ShattersRiotArmor => _shattersRiotArmor;
        public string DisplayName => "Armor Piercing";
        public ElementalModKind ElementalKind => ElementalModKind.ArmorPiercing;

        public void AccumulateStats(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult)
        {
        }
    }

    [Serializable]
    [AddTypeMenu("Sustain/Vampiric Kill Heal")]
    public sealed class VampiricKillHealModule : ICoopGameplayEffectModule
    {
        [SerializeField] private float _healOnKillAmount = 12f;
        [SerializeField] private float _headshotBonusHeal = 8f;
        [SerializeField] private float _internalCooldownSeconds = 0.50f;

        public VampiricKillHealModule()
        {
        }

        public VampiricKillHealModule(
            float healOnKillAmount,
            float headshotBonusHeal,
            float internalCooldownSeconds)
        {
            _healOnKillAmount = healOnKillAmount;
            _headshotBonusHeal = headshotBonusHeal;
            _internalCooldownSeconds = internalCooldownSeconds;
        }

        public float HealOnKillAmount => _healOnKillAmount;
        public float HeadshotBonusHeal => _headshotBonusHeal;
        public float InternalCooldownSeconds => _internalCooldownSeconds;
        public string DisplayName => "Vampiric Kill Heal";
        public ElementalModKind ElementalKind => ElementalModKind.None;

        public void AccumulateStats(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult)
        {
        }
    }
}
