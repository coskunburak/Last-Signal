using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class MechanicalReloadDomainTests
    {
        [Test]
        public void DryReload_ProgressesThroughAllFiveStages_AndRefillsMagazine()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            WeaponSlotState slot = loadout.ActiveSlot; // M9: 15 mag, 1.7s reload

            for (int i = 0; i < 15; i++)
                Assert.That(loadout.TryConsumeRound(), Is.True);
            Assert.That(slot.AmmoInMag, Is.EqualTo(0));

            Assert.That(loadout.BeginOrResumeReloadActive(hasQuickHands: false), Is.True);
            Assert.That(slot.IsReloading, Is.True);
            Assert.That(slot.IsTacticalReload, Is.False);
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.ReserveLocked));

            loadout.TickReloadActive(0.45f, hasQuickHands: false, out _); // ~26.5% -> MagOut
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));

            loadout.TickReloadActive(0.55f, hasQuickHands: false, out _); // ~58.8% -> MagIn
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagIn));

            loadout.TickReloadActive(0.50f, hasQuickHands: false, out _); // ~88.2% -> Chambered
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.Chambered));

            bool completed = loadout.TickReloadActive(0.30f, hasQuickHands: false, out int loaded);
            Assert.That(completed, Is.True);
            Assert.That(loaded, Is.EqualTo(15));
            Assert.That(slot.AmmoInMag, Is.EqualTo(15));
            Assert.That(slot.ReserveAmmo, Is.EqualTo(105));
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.Ready));
        }

        [Test]
        public void InterruptReload_PreservesMagOutAndMagInStages_ForResume()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            WeaponSlotState slot = loadout.ActiveSlot;

            for (int i = 0; i < 15; i++)
                loadout.TryConsumeRound();

            loadout.BeginOrResumeReloadActive(hasQuickHands: false);
            loadout.TickReloadActive(0.50f, hasQuickHands: false, out _); // ~29.4% -> MagOut
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));

            loadout.InterruptReloadActive();
            Assert.That(slot.IsReloading, Is.False);
            Assert.That(slot.SavedReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));

            // Resuming jumps back to MagOut (25% progress) and finishes faster than full 1.7s
            loadout.BeginOrResumeReloadActive(hasQuickHands: false);
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagOut));
            Assert.That(slot.ReloadProgress01, Is.EqualTo(0.25f));

            loadout.TickReloadActive(0.55f, hasQuickHands: false, out _); // 0.25 + 0.323 = 0.573 -> MagIn
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagIn));

            loadout.InterruptReloadActive();
            Assert.That(slot.SavedReloadStage, Is.EqualTo(MechanicalReloadStage.MagIn));

            loadout.BeginOrResumeReloadActive(hasQuickHands: false);
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagIn));
            Assert.That(slot.ReloadProgress01, Is.EqualTo(0.55f));
        }

        [Test]
        public void InterruptReload_DuringReserveLocked_ResetsToReady()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            WeaponSlotState slot = loadout.ActiveSlot;

            loadout.TryConsumeRound();
            loadout.BeginOrResumeReloadActive(hasQuickHands: false);
            loadout.TickReloadActive(0.10f, hasQuickHands: false, out _); // < 25%
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.ReserveLocked));

            loadout.InterruptReloadActive();
            Assert.That(slot.SavedReloadStage, Is.EqualTo(MechanicalReloadStage.Ready));
            Assert.That(slot.ReloadProgress01, Is.EqualTo(0f));
        }

        [Test]
        public void TacticalReload_SkipsChamberedStage_AndApplies15PercentTimeReduction()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            WeaponSlotState slot = loadout.ActiveSlot; // M9: 1.7s * 0.85 = 1.445s

            loadout.TryConsumeRound(); // 14 left in mag -> tactical reload
            Assert.That(loadout.BeginOrResumeReloadActive(hasQuickHands: false), Is.True);
            Assert.That(slot.IsTacticalReload, Is.True);

            loadout.TickReloadActive(1.30f, hasQuickHands: false, out _); // ~90% progress
            Assert.That(slot.ActiveReloadStage, Is.EqualTo(MechanicalReloadStage.MagIn));
            Assert.That(slot.ActiveReloadStage, Is.Not.EqualTo(MechanicalReloadStage.Chambered));

            bool completed = loadout.TickReloadActive(0.20f, hasQuickHands: false, out int loaded);
            Assert.That(completed, Is.True);
            Assert.That(loaded, Is.EqualTo(1));
            Assert.That(slot.AmmoInMag, Is.EqualTo(15));
        }

        [Test]
        public void Shotgun_LoadsShellByShell_AndSupportsFireCancel()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_m870_pump")], out _);
            WeaponSlotState slot = loadout.ActiveSlot; // 8 shells, 2.6s -> 0.325s per shell

            for (int i = 0; i < 4; i++)
                loadout.TryConsumeRound();
            Assert.That(slot.AmmoInMag, Is.EqualTo(4));
            Assert.That(slot.IsShellByShell, Is.True);

            loadout.BeginOrResumeReloadActive(hasQuickHands: false);
            bool finishedYet = loadout.TickReloadActive(0.66f, hasQuickHands: false, out int shellsLoaded);
            Assert.That(finishedYet, Is.False);
            Assert.That(shellsLoaded, Is.EqualTo(2));
            Assert.That(slot.AmmoInMag, Is.EqualTo(6));

            bool fireCancelled = loadout.TryFireCancelReloadActive();
            Assert.That(fireCancelled, Is.True);
            Assert.That(slot.IsReloading, Is.False);
            Assert.That(slot.AmmoInMag, Is.EqualTo(6));
            Assert.That(loadout.TryConsumeRound(), Is.True);
            Assert.That(slot.AmmoInMag, Is.EqualTo(5));
        }

        [Test]
        public void QuickHands_Applies060xStageDurationMultiplier()
        {
            float baseTime = 2.0f;
            float quickDry = WeaponSlotState.ComputeReloadDuration(baseTime, isTactical: false, hasQuickHands: true);
            float quickTac = WeaponSlotState.ComputeReloadDuration(baseTime, isTactical: true, hasQuickHands: true);

            Assert.That(Math.Abs(quickDry - 1.20f), Is.LessThan(0.0001f));
            Assert.That(Math.Abs(quickTac - 1.02f), Is.LessThan(0.0001f));

            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            for (int i = 0; i < 15; i++)
                loadout.TryConsumeRound();

            // M9 dry reload 1.7s * 0.60 = 1.02s
            loadout.BeginOrResumeReloadActive(hasQuickHands: true);
            bool done = loadout.TickReloadActive(1.03f, hasQuickHands: true, out int loaded);
            Assert.That(done, Is.True);
            Assert.That(loaded, Is.EqualTo(15));
        }
    }
}
