using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S035C_Modular_Pipeline_DomainTests
    {
        [Test]
        public void ClampAggregate_EnforcesHardAntiExploitCaps_OnReloadFireRateAndMoveSpeed()
        {
            StatAggregateResult clamped = ModularModifierPipelineDomain.ClampAggregate(
                hpMult: 9.0f,
                reloadMult: 4.5f,
                fireRateMult: 3.25f,
                critBonus: 5.0f,
                moveMult: 2.8f);

            Assert.AreEqual(ModularModifierPipelineDomain.MaxHealthCap, clamped.MaxHealthMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxReloadSpeedCap, clamped.ReloadSpeedMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxFireRateCap, clamped.FireRateMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxCritBonusCap, clamped.CritMultiplierBonus, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxMoveSpeedCap, clamped.MoveSpeedMultiplier, 1e-5f);
        }

        [Test]
        public void ClampAggregate_SanitizesNaNInfinityAndSubMinimumValues()
        {
            StatAggregateResult fromNaN = ModularModifierPipelineDomain.ClampAggregate(
                hpMult: float.NaN,
                reloadMult: float.NaN,
                fireRateMult: float.NaN,
                critBonus: float.NaN,
                moveMult: float.NaN);

            Assert.AreEqual(1.0f, fromNaN.MaxHealthMultiplier, 1e-5f);
            Assert.AreEqual(1.0f, fromNaN.ReloadSpeedMultiplier, 1e-5f);
            Assert.AreEqual(1.0f, fromNaN.FireRateMultiplier, 1e-5f);
            Assert.AreEqual(0.0f, fromNaN.CritMultiplierBonus, 1e-5f);
            Assert.AreEqual(1.0f, fromNaN.MoveSpeedMultiplier, 1e-5f);

            StatAggregateResult fromLow = ModularModifierPipelineDomain.ClampAggregate(
                hpMult: -10f,
                reloadMult: 0f,
                fireRateMult: 0.05f,
                critBonus: -0.5f,
                moveMult: float.NegativeInfinity);

            Assert.AreEqual(ModularModifierPipelineDomain.MinStatMultiplier, fromLow.MaxHealthMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MinStatMultiplier, fromLow.ReloadSpeedMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MinStatMultiplier, fromLow.FireRateMultiplier, 1e-5f);
            Assert.AreEqual(0.0f, fromLow.CritMultiplierBonus, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MinStatMultiplier, fromLow.MoveSpeedMultiplier, 1e-5f);

            StatAggregateResult fromPosInf = ModularModifierPipelineDomain.ClampAggregate(
                hpMult: float.PositiveInfinity,
                reloadMult: float.PositiveInfinity,
                fireRateMult: float.PositiveInfinity,
                critBonus: float.PositiveInfinity,
                moveMult: float.PositiveInfinity);

            Assert.AreEqual(ModularModifierPipelineDomain.MaxHealthCap, fromPosInf.MaxHealthMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxReloadSpeedCap, fromPosInf.ReloadSpeedMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxFireRateCap, fromPosInf.FireRateMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxCritBonusCap, fromPosInf.CritMultiplierBonus, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxMoveSpeedCap, fromPosInf.MoveSpeedMultiplier, 1e-5f);
        }

        [Test]
        public void ClampAggregate_PreservesValidInRangeValues()
        {
            StatAggregateResult valid = ModularModifierPipelineDomain.ClampAggregate(
                hpMult: 1.50f,
                reloadMult: 1.45f,
                fireRateMult: 1.20f,
                critBonus: 0.75f,
                moveMult: 1.15f);

            Assert.AreEqual(1.50f, valid.MaxHealthMultiplier, 1e-5f);
            Assert.AreEqual(1.45f, valid.ReloadSpeedMultiplier, 1e-5f);
            Assert.AreEqual(1.20f, valid.FireRateMultiplier, 1e-5f);
            Assert.AreEqual(0.75f, valid.CritMultiplierBonus, 1e-5f);
            Assert.AreEqual(1.15f, valid.MoveSpeedMultiplier, 1e-5f);
        }

        [Test]
        public void ApplyStatBonus_AccumulatesAndClampsDeterministically()
        {
            StatAggregateResult state = ModularModifierPipelineDomain.Identity;
            state = ModularModifierPipelineDomain.ApplyStatBonus(in state, StatModifierTarget.MaxHealth, 0.50f);
            state = ModularModifierPipelineDomain.ApplyStatBonus(in state, StatModifierTarget.ReloadSpeed, 1.50f);
            state = ModularModifierPipelineDomain.ApplyStatBonus(in state, StatModifierTarget.FireRate, 0.90f);
            state = ModularModifierPipelineDomain.ApplyStatBonus(in state, StatModifierTarget.CritMultiplier, 0.60f);
            state = ModularModifierPipelineDomain.ApplyStatBonus(in state, StatModifierTarget.MoveSpeed, 0.50f);
            state = ModularModifierPipelineDomain.ApplyStatBonus(in state, StatModifierTarget.MoveSpeed, float.NaN);

            Assert.AreEqual(1.50f, state.MaxHealthMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxReloadSpeedCap, state.ReloadSpeedMultiplier, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxFireRateCap, state.FireRateMultiplier, 1e-5f);
            Assert.AreEqual(0.60f, state.CritMultiplierBonus, 1e-5f);
            Assert.AreEqual(ModularModifierPipelineDomain.MaxMoveSpeedCap, state.MoveSpeedMultiplier, 1e-5f);
        }

        [Test]
        public void CanTriggerElementalProc_EnforcesPerElementInternalCooldowns()
        {
            Assert.IsFalse(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.None, float.NegativeInfinity, 10f));
            Assert.IsFalse(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.Incendiary, 1.0f, float.NaN));
            Assert.IsFalse(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.Incendiary, 2.0f, 1.5f));

            Assert.IsTrue(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.Incendiary, float.NegativeInfinity, 0.0f));
            Assert.IsFalse(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.Incendiary, 1.0f, 1.49f));
            Assert.IsTrue(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.Incendiary, 1.0f, 1.50f));

            Assert.IsFalse(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.CryoSlow, 1.0f, 1.39f));
            Assert.IsTrue(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.CryoSlow, 1.0f, 1.40f));

            Assert.IsFalse(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.ChainShock, 10.0f, 11.49f));
            Assert.IsTrue(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.ChainShock, 10.0f, 11.50f));

            Assert.IsTrue(ModularModifierPipelineDomain.CanTriggerElementalProc(ElementalModKind.ArmorPiercing, 5.0f, 5.0f));
        }
    }
}
