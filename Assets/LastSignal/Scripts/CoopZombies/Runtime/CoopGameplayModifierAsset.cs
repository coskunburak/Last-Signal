using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopModifierCategory : byte
    {
        Perk = 0,
        PackAPunchAmmoMod = 1,
        WaveModifier = 2
    }

    /// <summary>
    /// Designer-authored Perk, Pack-a-Punch Ammo Mod, or Wave Modifier asset composed of polymorphic
    /// [SerializeReference, SubclassSelector] gameplay effect modules.
    /// </summary>
    [CreateAssetMenu(
        fileName = "NewCoopGameplayModifier",
        menuName = "Last Signal/Coop Zombies/Gameplay Modifier Asset")]
    public sealed class CoopGameplayModifierAsset : ScriptableObject
    {
        [SerializeField] private string _modifierId = string.Empty;
        [SerializeField] private string _displayName = string.Empty;
        [SerializeField] private CoopModifierCategory _category = CoopModifierCategory.Perk;
        [SerializeField] private int _pointCost = 2000;

        [SerializeReference, SubclassSelector]
        private List<ICoopGameplayEffectModule> _modules = new List<ICoopGameplayEffectModule>();

        public string ModifierId => _modifierId;
        public string DisplayName => _displayName;
        public CoopModifierCategory Category => _category;
        public int PointCost => _pointCost;
        public IReadOnlyList<ICoopGameplayEffectModule> Modules => _modules;

        public void ConfigureMetadata(
            string modifierId,
            string displayName,
            CoopModifierCategory category,
            int pointCost)
        {
            _modifierId = modifierId ?? string.Empty;
            _displayName = displayName ?? string.Empty;
            _category = category;
            _pointCost = pointCost < 0 ? 0 : pointCost;
        }

        public void SetModules(List<ICoopGameplayEffectModule> modules)
        {
            _modules = modules ?? new List<ICoopGameplayEffectModule>();
        }

        public void AddModule(ICoopGameplayEffectModule module)
        {
            if (module == null)
                return;

            if (_modules == null)
                _modules = new List<ICoopGameplayEffectModule>();

            _modules.Add(module);
        }

        public StatAggregateResult EvaluateStatAggregate()
        {
            float hpMult = 1f;
            float reloadMult = 1f;
            float fireRateMult = 1f;
            float critBonus = 0f;
            float moveMult = 1f;

            AccumulateInto(ref hpMult, ref reloadMult, ref fireRateMult, ref critBonus, ref moveMult);
            return ModularModifierPipelineDomain.ClampAggregate(
                hpMult,
                reloadMult,
                fireRateMult,
                critBonus,
                moveMult);
        }

        public static StatAggregateResult EvaluateCombinedStats(IReadOnlyList<CoopGameplayModifierAsset> modifiers)
        {
            float hpMult = 1f;
            float reloadMult = 1f;
            float fireRateMult = 1f;
            float critBonus = 0f;
            float moveMult = 1f;

            if (modifiers != null)
            {
                for (int i = 0; i < modifiers.Count; i++)
                {
                    CoopGameplayModifierAsset asset = modifiers[i];
                    if (asset == null)
                        continue;

                    asset.AccumulateInto(
                        ref hpMult,
                        ref reloadMult,
                        ref fireRateMult,
                        ref critBonus,
                        ref moveMult);
                }
            }

            return ModularModifierPipelineDomain.ClampAggregate(
                hpMult,
                reloadMult,
                fireRateMult,
                critBonus,
                moveMult);
        }

        public ElementalModKind GetPrimaryElementalKind()
        {
            if (_modules == null)
                return ElementalModKind.None;

            for (int i = 0; i < _modules.Count; i++)
            {
                ICoopGameplayEffectModule module = _modules[i];
                if (module != null && module.ElementalKind != ElementalModKind.None)
                    return module.ElementalKind;
            }

            return ElementalModKind.None;
        }

        public bool TryGetModule<TModule>(out TModule result) where TModule : class, ICoopGameplayEffectModule
        {
            if (_modules != null)
            {
                for (int i = 0; i < _modules.Count; i++)
                {
                    if (_modules[i] is TModule typed)
                    {
                        result = typed;
                        return true;
                    }
                }
            }

            result = null;
            return false;
        }

        private void AccumulateInto(
            ref float hpMult,
            ref float reloadMult,
            ref float fireRateMult,
            ref float critBonus,
            ref float moveMult)
        {
            if (_modules == null)
                return;

            for (int i = 0; i < _modules.Count; i++)
            {
                ICoopGameplayEffectModule module = _modules[i];
                if (module == null)
                    continue;

                module.AccumulateStats(
                    ref hpMult,
                    ref reloadMult,
                    ref fireRateMult,
                    ref critBonus,
                    ref moveMult);
            }
        }
    }
}
