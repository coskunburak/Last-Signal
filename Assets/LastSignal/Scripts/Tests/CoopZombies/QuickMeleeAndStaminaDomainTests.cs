using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class QuickMeleeAndStaminaDomainTests
    {
        [Test]
        public void QuickMelee_CooldownWindow_Is075s_AndBlocksSpamUntilElapsed()
        {
            var stamina = new CoopStaminaDomain();
            var melee = new CoopQuickMeleeState();

            Assert.That(melee.CanMelee, Is.True);
            Assert.That(melee.TryBeginSwing(stamina), Is.True);
            Assert.That(melee.CanMelee, Is.False);
            Assert.That(melee.CooldownRemaining, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(melee.IsSwingVisualActive, Is.True);

            // Spam attempt mid-cooldown must fail without consuming stamina
            float staminaAfterFirst = stamina.CurrentStamina;
            Assert.That(melee.TryBeginSwing(stamina), Is.False);
            Assert.That(stamina.CurrentStamina, Is.EqualTo(staminaAfterFirst).Within(0.0001f));

            // Advance 0.50s -> still in cooldown
            melee.Tick(0.50f);
            Assert.That(melee.CanMelee, Is.False);
            Assert.That(melee.Phase, Is.EqualTo(QuickMeleePhase.Recovery));

            // Advance final 0.25s -> ready again
            melee.Tick(0.25f);
            Assert.That(melee.CanMelee, Is.True);
            Assert.That(melee.Phase, Is.EqualTo(QuickMeleePhase.Ready));
            Assert.That(melee.TryBeginSwing(stamina), Is.True);
        }

        [Test]
        public void StaminaDomain_Spends25PerQuickMelee_ExhaustsAtZero_AndRegensFasterWithOverdrive()
        {
            var stamina = new CoopStaminaDomain();
            Assert.That(stamina.CurrentStamina, Is.EqualTo(100f).Within(0.0001f));

            Assert.That(stamina.TrySpendForQuickMelee(), Is.True);
            Assert.That(stamina.CurrentStamina, Is.EqualTo(75f).Within(0.0001f));
            Assert.That(stamina.TrySpendForQuickMelee(), Is.True);
            Assert.That(stamina.TrySpendForQuickMelee(), Is.True);
            Assert.That(stamina.TrySpendForQuickMelee(), Is.True);
            Assert.That(stamina.CurrentStamina, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(stamina.IsExhausted, Is.True);
            Assert.That(stamina.CanQuickMelee, Is.False);
            Assert.That(stamina.TrySpendForQuickMelee(), Is.False);

            // Overdrive regens 1.40x faster after 1.25s regen delay
            var normal = new CoopStaminaDomain();
            var overdrive = new CoopStaminaDomain();
            normal.TrySpendForQuickMelee();
            overdrive.TrySpendForQuickMelee();

            normal.Tick(2.25f, isSprinting: false, hasOverdrive: false);   // 1.25s delay + 1.0s @ 22/s = 97
            overdrive.Tick(2.25f, isSprinting: false, hasOverdrive: true); // 1.25s delay + 1.0s @ 30.8/s = 100

            Assert.That(normal.CurrentStamina, Is.EqualTo(97f).Within(0.01f));
            Assert.That(overdrive.CurrentStamina, Is.EqualTo(100f).Within(0.01f));
        }

        [Test]
        public void QuickMelee_InterruptsReload_PreservingStage2MagOutAndStage3MagIn()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            WeaponSlotState slot = loadout.ActiveSlot;

            // Consume 15 rounds (dry reload)
            for (int i = 0; i < 15; i++)
                Assert.That(loadout.TryConsumeRound(), Is.True);

            Assert.That(loadout.BeginOrResumeReloadActive(hasQuickHands: false), Is.True);
            // M9 reload = 1.7s -> 0.55s is ~32% (Stage2_MagOut)
            loadout.TickReloadActive(0.55f, hasQuickHands: false, out _);
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));

            loadout.InterruptReloadActive();
            Assert.That(slot.IsReloading, Is.False);
            Assert.That(slot.SavedReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));

            // Resume should skip Stage1 and enter Stage2_MagOut immediately, advancing to Stage3_MagIn
            Assert.That(loadout.BeginOrResumeReloadActive(hasQuickHands: false), Is.True);
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));
            loadout.TickReloadActive(0.55f, hasQuickHands: false, out _);
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagIn));

            loadout.InterruptReloadActive();
            Assert.That(slot.SavedReloadStage, Is.EqualTo(MechanicalReloadStage.MagIn));
        }

        [Test]
        public void EconomyEscrow_Awards130SpOnMeleeKill_260OnDoubleSignal_AndRejectsDuplicateCommand()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var player = new MatchPlayerId(1);
            escrow.RegisterPlayer(player, startingSp: 500);

            var cmd1 = new CommandId(player.Slot, 1);
            TransactionResult r1 = escrow.AwardCombatAction(cmd1, player, CombatRewardType.MeleeKill, doubleSignalActive: false);
            Assert.That(r1.Succeeded, Is.True);
            Assert.That(r1.SignalPointsDelta, Is.EqualTo(130));
            Assert.That(escrow.GetPlayer(player).SignalPoints, Is.EqualTo(630));

            TransactionResult dup = escrow.AwardCombatAction(cmd1, player, CombatRewardType.MeleeKill, doubleSignalActive: false);
            Assert.That(dup.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(escrow.GetPlayer(player).SignalPoints, Is.EqualTo(630));

            var cmd2 = new CommandId(player.Slot, 2);
            TransactionResult r2 = escrow.AwardCombatAction(cmd2, player, CombatRewardType.MeleeKill, doubleSignalActive: true);
            Assert.That(r2.Succeeded, Is.True);
            Assert.That(r2.SignalPointsDelta, Is.EqualTo(260));
            Assert.That(escrow.GetPlayer(player).SignalPoints, Is.EqualTo(890));
        }

        [Test]
        public void BalanceCatalog_MeleeConstants_AreChecksumProtectedAndLocaleInvariant()
        {
            Assert.That(BalanceCatalog.QuickMeleeWeaponId, Is.EqualTo("wpn_crowbar_melee"));
            Assert.That(BalanceCatalog.QuickMeleeDamage, Is.EqualTo(150));
            Assert.That(BalanceCatalog.QuickMeleeCooldownSeconds, Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(BalanceCatalog.QuickMeleeRangeMeters, Is.EqualTo(1.80f).Within(0.0001f));
            Assert.That(BalanceCatalog.MeleeKillSpReward, Is.EqualTo(130));

            CultureInfo orig = CultureInfo.CurrentCulture;
            CultureInfo origUi = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
                CatalogChecksum tr = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                CatalogChecksum en = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                Assert.That(tr, Is.EqualTo(en));
            }
            finally
            {
                CultureInfo.CurrentCulture = orig;
                CultureInfo.CurrentUICulture = origUi;
            }
        }

        [Test]
        public void QuickMeleeState_TriggersStrikeOnceWhenEnteringActivePhase_AndCancelsPendingStrikeOnInterrupt()
        {
            var stamina = new CoopStaminaDomain();
            var melee = new CoopQuickMeleeState();

            Assert.That(melee.TryBeginSwing(stamina), Is.True);
            Assert.That(melee.StrikePending, Is.True);
            Assert.That(melee.Phase, Is.EqualTo(QuickMeleePhase.Windup));

            Assert.That(melee.Tick(0.04f, out bool hit1), Is.False);
            Assert.That(hit1, Is.False);
            Assert.That(melee.StrikePending, Is.True);
            Assert.That(melee.Phase, Is.EqualTo(QuickMeleePhase.Windup));

            Assert.That(melee.Tick(0.05f, out bool hit2), Is.True);
            Assert.That(hit2, Is.True);
            Assert.That(melee.StrikePending, Is.False);
            Assert.That(melee.Phase, Is.EqualTo(QuickMeleePhase.Active));

            Assert.That(melee.Tick(0.12f, out bool hit3), Is.False);
            Assert.That(hit3, Is.False);
            Assert.That(melee.Phase, Is.EqualTo(QuickMeleePhase.Recovery));

            // Finish cooldown, start second swing, cancel during windup -> no phantom delayed strike
            melee.Tick(0.60f);
            Assert.That(melee.CanMelee, Is.True);
            Assert.That(melee.TryBeginSwing(stamina), Is.True);
            Assert.That(melee.Tick(0.03f, out bool hitBeforeCancel), Is.False);
            Assert.That(hitBeforeCancel, Is.False);

            melee.CancelVisual();
            Assert.That(melee.StrikePending, Is.False);
            Assert.That(melee.IsSwingVisualActive, Is.False);
            Assert.That(melee.Tick(0.10f, out bool hitAfterCancel), Is.False);
            Assert.That(hitAfterCancel, Is.False);
        }
    }
}
