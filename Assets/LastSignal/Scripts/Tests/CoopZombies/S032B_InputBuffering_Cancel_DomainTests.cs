using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S032B_InputBuffering_Cancel_DomainTests
    {
        private CombatInputBufferDomain _buffer;

        [SetUp]
        public void SetUp()
        {
            _buffer = new CombatInputBufferDomain();
        }

        [Test]
        public void BufferedFire_ConsumesWithin110msAndExpiresAfter()
        {
            _buffer.PushAction(BufferedCombatAction.Fire, simTime: 5.000f, windowSeconds: 0.110f);

            Assert.IsTrue(_buffer.HasBuffered(BufferedCombatAction.Fire, simTime: 5.105f));
            Assert.IsFalse(_buffer.HasBuffered(BufferedCombatAction.Fire, simTime: 5.115f));

            Assert.IsTrue(_buffer.TryConsume(BufferedCombatAction.Fire, simTime: 5.100f, out _));
            Assert.IsFalse(_buffer.TryConsume(BufferedCombatAction.Fire, simTime: 5.101f, out _),
                "Action must only be consumed once.");
        }

        [Test]
        public void ClearAll_PreventsStaleBufferedActionsAfterDownedOrPause()
        {
            _buffer.PushAction(BufferedCombatAction.Fire, 2.0f, 0.110f);
            _buffer.PushAction(BufferedCombatAction.QuickMelee, 2.0f, 0.120f);
            _buffer.PushAction(BufferedCombatAction.WeaponSwap, 2.0f, 0.110f, payload: 1);
            _buffer.ClearAll();

            Assert.IsFalse(_buffer.HasBuffered(BufferedCombatAction.Fire, 2.01f));
            Assert.IsFalse(_buffer.HasBuffered(BufferedCombatAction.QuickMelee, 2.01f));
            Assert.IsFalse(_buffer.HasBuffered(BufferedCombatAction.WeaponSwap, 2.01f));
            Assert.AreEqual(BufferedCombatAction.None, _buffer.PeekHighestPriority(2.01f));
        }

        [Test]
        public void PriorityPreemption_FollowsStrictOrder_QuickMeleeOverSwapOverFireOverAdsOverReload()
        {
            _buffer.PushAction(BufferedCombatAction.Reload, 10.0f, 0.110f);
            _buffer.PushAction(BufferedCombatAction.AimDownSights, 10.0f, 0.110f);
            _buffer.PushAction(BufferedCombatAction.Fire, 10.0f, 0.110f);
            _buffer.PushAction(BufferedCombatAction.WeaponSwap, 10.0f, 0.110f, payload: 1);
            _buffer.PushAction(BufferedCombatAction.QuickMelee, 10.0f, 0.120f);

            Assert.IsTrue(_buffer.HasHigherPriorityBuffered(BufferedCombatAction.Fire, 10.02f));
            Assert.IsFalse(_buffer.HasHigherPriorityBuffered(BufferedCombatAction.QuickMelee, 10.02f));

            Assert.IsTrue(_buffer.TryConsumeHighestPriority(10.02f, out BufferedCombatAction first, out _));
            Assert.AreEqual(BufferedCombatAction.QuickMelee, first);

            Assert.IsTrue(_buffer.TryConsumeHighestPriority(10.03f, out BufferedCombatAction second, out int swapPayload));
            Assert.AreEqual(BufferedCombatAction.WeaponSwap, second);
            Assert.AreEqual(1, swapPayload);

            Assert.IsTrue(_buffer.TryConsumeHighestPriority(10.04f, out BufferedCombatAction third, out _));
            Assert.AreEqual(BufferedCombatAction.Fire, third);

            Assert.IsTrue(_buffer.TryConsumeHighestPriority(10.05f, out BufferedCombatAction fourth, out _));
            Assert.AreEqual(BufferedCombatAction.AimDownSights, fourth);

            Assert.IsTrue(_buffer.TryConsumeHighestPriority(10.06f, out BufferedCombatAction fifth, out _));
            Assert.AreEqual(BufferedCombatAction.Reload, fifth);

            Assert.IsFalse(_buffer.TryConsumeHighestPriority(10.07f, out BufferedCombatAction none, out _));
            Assert.AreEqual(BufferedCombatAction.None, none);
        }

        [Test]
        public void WeaponResponsivenessProfile_ReturnsExpectedSpecsForAllSevenWeapons()
        {
            WeaponResponsivenessSpec m9 = WeaponResponsivenessProfile.GetSpecForWeapon(new WeaponId("wpn_m9_9mm"));
            WeaponResponsivenessSpec rev = WeaponResponsivenessProfile.GetSpecForWeapon(new WeaponId("wpn_357_revolver"));
            WeaponResponsivenessSpec smg = WeaponResponsivenessProfile.GetSpecForWeapon(new WeaponId("wpn_compact_45"));
            WeaponResponsivenessSpec ar = WeaponResponsivenessProfile.GetSpecForWeapon(new WeaponId("wpn_ar556_carbine"));
            WeaponResponsivenessSpec shotty = WeaponResponsivenessProfile.GetSpecForWeapon(new WeaponId("wpn_m870_pump"));
            WeaponResponsivenessSpec dmr = WeaponResponsivenessProfile.GetSpecForWeapon(new WeaponId("wpn_mk14_scout"));
            WeaponResponsivenessSpec wonder = WeaponResponsivenessProfile.GetSpecForWeapon(new WeaponId("wpn_arc_disruptor"));

            Assert.AreEqual(0.11f, m9.SprintToFireSeconds, 0.0001f);
            Assert.AreEqual(0.14f, m9.AdsFromSprintSeconds, 0.0001f);
            Assert.AreEqual(0.70f, m9.ReloadCancelThreshold01, 0.0001f);

            Assert.AreEqual(0.11f, rev.SprintToFireSeconds, 0.0001f);
            Assert.AreEqual(0.13f, smg.SprintToFireSeconds, 0.0001f);
            Assert.AreEqual(0.17f, smg.AdsFromSprintSeconds, 0.0001f);
            Assert.AreEqual(0.72f, smg.ReloadCancelThreshold01, 0.0001f);

            Assert.AreEqual(0.16f, ar.SprintToFireSeconds, 0.0001f);
            Assert.AreEqual(0.21f, ar.AdsFromSprintSeconds, 0.0001f);
            Assert.AreEqual(0.74f, ar.ReloadCancelThreshold01, 0.0001f);

            Assert.AreEqual(0.18f, shotty.SprintToFireSeconds, 0.0001f);
            Assert.AreEqual(0.23f, shotty.AdsFromSprintSeconds, 0.0001f);
            Assert.AreEqual(0.50f, shotty.ReloadCancelThreshold01, 0.0001f);
            Assert.AreEqual(0.12f, shotty.FireBufferWindowSeconds, 0.0001f);

            Assert.AreEqual(0.20f, dmr.SprintToFireSeconds, 0.0001f);
            Assert.AreEqual(0.25f, dmr.AdsFromSprintSeconds, 0.0001f);
            Assert.AreEqual(0.76f, dmr.ReloadCancelThreshold01, 0.0001f);
            Assert.AreEqual(0.20f, wonder.SprintToFireSeconds, 0.0001f);
        }

        [Test]
        public void EvaluateReloadCancel_EnforcesMagInRuleEmptyMagGuardAndPriority()
        {
            WeaponResponsivenessSpec arSpec = WeaponResponsivenessProfile.GetSpecForWeapon("wpn_ar556_carbine");

            var preThresholdFire = CombatInputBufferDomain.EvaluateReloadCancel(
                isReloading: true,
                reloadProgress01: 0.45f,
                ammoInMag: 5,
                isShellByShell: false,
                in arSpec,
                quickMeleePressed: false,
                weaponSwapPressed: false,
                firePressed: true,
                adsPressed: false,
                sprintPressed: false);
            Assert.IsTrue(preThresholdFire.shouldCancel);
            Assert.IsFalse(preThresholdFire.commitReloadAmmo);
            Assert.AreEqual(WeaponCancelReason.FireWithChamberedRound, preThresholdFire.reason);

            var emptyMagFire = CombatInputBufferDomain.EvaluateReloadCancel(
                isReloading: true,
                reloadProgress01: 0.45f,
                ammoInMag: 0,
                isShellByShell: false,
                in arSpec,
                quickMeleePressed: false,
                weaponSwapPressed: false,
                firePressed: true,
                adsPressed: false,
                sprintPressed: false);
            Assert.IsFalse(emptyMagFire.shouldCancel, "Fire with 0 rounds must not abort reload.");
            Assert.AreEqual(WeaponCancelReason.None, emptyMagFire.reason);

            var postThresholdMelee = CombatInputBufferDomain.EvaluateReloadCancel(
                isReloading: true,
                reloadProgress01: 0.78f,
                ammoInMag: 0,
                isShellByShell: false,
                in arSpec,
                quickMeleePressed: true,
                weaponSwapPressed: false,
                firePressed: true,
                adsPressed: false,
                sprintPressed: false);
            Assert.IsTrue(postThresholdMelee.shouldCancel);
            Assert.IsTrue(postThresholdMelee.commitReloadAmmo);
            Assert.AreEqual(WeaponCancelReason.QuickMeleeInterrupt, postThresholdMelee.reason);
        }

        [Test]
        public void LoadoutCancelReload_BeforeThresholdAbortsWithoutAmmoLoss_AfterThresholdCommitsAtomically()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_ar556_carbine")], out _);

            WeaponSlotState slot = loadout.ActiveSlot;
            int fullMag = slot.EffectiveMagazineSize;
            int initialReserve = slot.ReserveAmmo;

            // Fire 10 rounds so tactical reload can trigger (20/30 left in mag)
            for (int i = 0; i < 10; i++)
                Assert.IsTrue(loadout.TryConsumeRound());

            int preReloadMag = slot.AmmoInMag;
            Assert.AreEqual(fullMag - 10, preReloadMag);

            WeaponResponsivenessSpec arSpec = WeaponResponsivenessProfile.GetSpecForWeapon(slot.Spec.Id);

            // Begin tactical reload (2.1 * 0.85 = 1.785s), advance to ~45% (< 0.74)
            Assert.IsTrue(loadout.BeginOrResumeReloadActive(hasQuickHands: false));
            loadout.TickReloadActive(0.80f, hasQuickHands: false, out _);
            Assert.IsTrue(slot.IsReloading);
            Assert.Less(slot.ReloadProgress01, arSpec.ReloadCancelThreshold01);

            Assert.IsTrue(loadout.CancelReload(arSpec.ReloadCancelThreshold01, out bool preCommit));
            Assert.IsFalse(preCommit);
            Assert.IsFalse(slot.IsReloading);
            Assert.AreEqual(preReloadMag, slot.AmmoInMag);
            Assert.AreEqual(initialReserve, slot.ReserveAmmo);

            // Second cancel call while not reloading must be a no-op
            Assert.IsFalse(loadout.CancelReload(arSpec.ReloadCancelThreshold01, out bool duplicatePreCommit));
            Assert.IsFalse(duplicatePreCommit);

            // Resume reload (starts at MagOut 0.25), advance past 0.74 -> cancel commits atomically
            Assert.IsTrue(loadout.BeginOrResumeReloadActive(hasQuickHands: false));
            loadout.TickReloadActive(1.00f, hasQuickHands: false, out _);
            Assert.IsTrue(slot.IsReloading);
            Assert.GreaterOrEqual(slot.ReloadProgress01, arSpec.ReloadCancelThreshold01);

            Assert.IsTrue(loadout.CancelReload(arSpec.ReloadCancelThreshold01, out bool postCommit));
            Assert.IsTrue(postCommit);
            Assert.IsFalse(slot.IsReloading);
            Assert.AreEqual(fullMag, slot.AmmoInMag);
            Assert.AreEqual(initialReserve - 10, slot.ReserveAmmo);

            // Double-commit impossible
            Assert.IsFalse(loadout.CancelReload(arSpec.ReloadCancelThreshold01, out bool secondCommit));
            Assert.IsFalse(secondCommit);
            Assert.AreEqual(initialReserve - 10, slot.ReserveAmmo);
        }

        [Test]
        public void LoadoutCancelReload_PreservesNextAllowedFireTime_PreventingPumpShotgunExploit()
        {
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var loadout = new CoopWeaponLoadout(catalog);
            loadout.EquipOrBuyWeapon(catalog.Weapons[new WeaponId("wpn_m870_pump")], out _);

            const float pumpCycleSeconds = 0.72f;
            float simTime = 12.00f;

            Assert.IsTrue(loadout.TryConsumeRound());
            loadout.RecordActiveShotFired(simTime, pumpCycleSeconds);
            Assert.IsFalse(loadout.CanFireActiveAt(simTime + 0.15f));

            Assert.IsTrue(loadout.BeginOrResumeReloadActive(hasQuickHands: false));
            loadout.TickReloadActive(0.10f, hasQuickHands: false, out _);

            WeaponResponsivenessSpec shottySpec = WeaponResponsivenessProfile.GetSpecForWeapon("wpn_m870_pump");
            Assert.IsTrue(loadout.CancelReload(shottySpec.ReloadCancelThreshold01, simTime + 0.15f, 0.10f, out _));
            Assert.IsFalse(loadout.ActiveSlot.IsReloading);

            // Cycle cooldown 12.72s MUST remain enforced after reload cancel
            Assert.AreEqual(simTime + pumpCycleSeconds, loadout.ActiveNextAllowedFireTime, 0.0001f);
            Assert.IsFalse(loadout.CanFireActiveAt(simTime + 0.30f));
            Assert.IsTrue(loadout.CanFireActiveAt(simTime + pumpCycleSeconds));
        }

        [Test]
        public void BalanceCatalogChecksum_RemainsDeterministicAndUnchanged()
        {
            BalanceCatalog a = BalanceCatalog.CreateDefaultV2();
            BalanceCatalog b = BalanceCatalog.CreateDefaultV2();
            Assert.AreEqual(a.ComputeChecksum(), b.ComputeChecksum());
        }
    }
}
