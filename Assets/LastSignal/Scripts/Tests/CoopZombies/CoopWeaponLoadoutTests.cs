using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class CoopWeaponLoadoutTests
    {
        [Test]
        public void ClassicTwoSlotLoadout_StartsWithM9AndFillsThenReplacesActiveSlot()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);

            Assert.That(loadout.ActiveSlotIndex, Is.EqualTo(0));
            Assert.That(loadout.ActiveSlot.Spec.Id.Value, Is.EqualTo("wpn_m9_9mm"));
            Assert.That(loadout.GetSlot(1), Is.Null);

            // Buying second weapon fills Slot 1
            bool refillOnly = loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_m870_pump")], out int slotIdx);
            Assert.That(refillOnly, Is.False);
            Assert.That(slotIdx, Is.EqualTo(1));
            Assert.That(loadout.ActiveSlotIndex, Is.EqualTo(1));
            Assert.That(loadout.OwnsWeapon(new WeaponId("wpn_m9_9mm")), Is.True);
            Assert.That(loadout.OwnsWeapon(new WeaponId("wpn_m870_pump")), Is.True);

            // Fire a shot from Slot 1, then re-buying same weapon refills ammo instead of replacing Slot 0
            Assert.That(loadout.TryConsumeRound(), Is.True);
            Assert.That(loadout.ActiveSlot.AmmoInMag, Is.EqualTo(7));
            bool refilled = loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_m870_pump")], out int refillSlot);
            Assert.That(refilled, Is.True);
            Assert.That(refillSlot, Is.EqualTo(1));
            Assert.That(loadout.ActiveSlot.AmmoInMag, Is.EqualTo(8));

            // Buying a third unique weapon while Slot 1 is active replaces Slot 1 while keeping M9 in Slot 0
            loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_ar556_carbine")], out int replacedIdx);
            Assert.That(replacedIdx, Is.EqualTo(1));
            Assert.That(loadout.GetSlot(0).Spec.Id.Value, Is.EqualTo("wpn_m9_9mm"));
            Assert.That(loadout.GetSlot(1).Spec.Id.Value, Is.EqualTo("wpn_ar556_carbine"));
        }

        [Test]
        public void PerksAndOverclock_ScaleReloadSpeedAndHeadshotDamageAccurately()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var pid = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(pid, startingSp: 20000);

            var loadout = new CoopWeaponLoadout(catalog);
            // AR-556 Carbine: BodyDamage = 44, HeadshotMultiplier = 2.1, ReloadSeconds = 2.1
            loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_ar556_carbine")], out _);
            Assert.That(System.Math.Abs(loadout.GetEffectiveReloadSeconds(ledger) - 2.1f), Is.LessThan(0.001f));
            Assert.That(loadout.GetEffectiveDamage(isHeadshot: true, ledger), Is.EqualTo(92)); // round(44 * 2.1) = 92

            escrow.ActivatePowerGrid(new CommandId(1, 1), pid);
            escrow.PurchasePerk(new CommandId(1, 2), pid, PerkType.QuickHands);
            escrow.PurchasePerk(new CommandId(1, 3), pid, PerkType.HollowPoint);
            loadout.SetActiveOverclockTier(OverclockTier.Tier1); // 1.75x damage

            // Reload 2.1 * 0.60 = 1.26s
            Assert.That(System.Math.Abs(loadout.GetEffectiveReloadSeconds(ledger) - 1.26f), Is.LessThan(0.001f));
            // Headshot damage = 44 * 1.75 * (2.1 * 1.25) = 202.125 -> 202
            Assert.That(loadout.GetEffectiveDamage(isHeadshot: true, ledger), Is.EqualTo(202));
        }

        [Test]
        public void MysterySupplyBox_Deducts950SpIdempotentlyAndExcludesOwnedWeapons()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var pid = new MatchPlayerId(1);
            escrow.RegisterPlayer(pid, startingSp: 1500);

            var loadout = new CoopWeaponLoadout(catalog);
            var box = new CoopSupplyBoxService(catalog, escrow, seed: 77);

            SupplyBoxRollResult roll = box.TryRollBox(new CommandId(1, 100), pid, loadout);
            Assert.That(roll.Succeeded, Is.True);
            Assert.That(roll.SignalPointsSpent, Is.EqualTo(BalanceCatalog.SupplyBoxCostSp));
            Assert.That(roll.AwardedWeapon.Id.Value, Is.Not.EqualTo("wpn_m9_9mm"));
            Assert.That(escrow.GetPlayer(pid).SignalPoints, Is.EqualTo(550));

            // Duplicate command is ignored and second roll fails with InsufficientFunds (550 < 950)
            SupplyBoxRollResult dup = box.TryRollBox(new CommandId(1, 100), pid, loadout);
            Assert.That(dup.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));

            SupplyBoxRollResult broke = box.TryRollBox(new CommandId(1, 101), pid, loadout);
            Assert.That(broke.Status, Is.EqualTo(TransactionStatus.InsufficientFunds));
        }
    }
}
