using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class S032B_InputBuffering_Cancel_PlayModeTests
    {
        private readonly List<GameObject> _spawned = new List<GameObject>();
        private BalanceCatalog _catalog;
        private CoopWeaponLoadout _loadout;
        private CoopCombatActionStateCoordinator _coordinator;
        private CoopFirstPersonWeaponGrip _grip;
        private Transform _weaponPivot;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
            _loadout = new CoopWeaponLoadout(_catalog);
            _loadout.EquipOrBuyWeapon(_catalog.Weapons[new WeaponId("wpn_ar556_carbine")], out _);

            var host = new GameObject("S032B_CombatCoordinatorHost");
            _spawned.Add(host);
            _coordinator = host.AddComponent<CoopCombatActionStateCoordinator>();
            _grip = host.AddComponent<CoopFirstPersonWeaponGrip>();

            var pivotGo = new GameObject("WeaponPivot");
            pivotGo.transform.SetParent(host.transform, false);
            _weaponPivot = pivotGo.transform;
            _grip.BindRig(null, new WeaponId("wpn_ar556_carbine"), _catalog.GetBallistics(new WeaponId("wpn_ar556_carbine")), _weaponPivot);
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] != null)
                    UnityEngine.Object.DestroyImmediate(_spawned[i]);
            }
            _spawned.Clear();
        }

        private static CombatActionFrameInput MakeInput(
            float dt = 0.02f,
            bool sprintHeld = false,
            bool moveForward = false,
            bool firePressed = false,
            bool fireHeld = false,
            bool adsPressed = false,
            bool adsHeld = false,
            bool reloadPressed = false,
            bool quickMeleePressed = false,
            bool isAutoWeapon = true,
            bool isBlocked = false,
            bool cursorLocked = true)
        {
            return new CombatActionFrameInput(
                deltaTime: dt,
                cursorLocked: cursorLocked,
                isBlocked: isBlocked,
                isQuickMeleeSwinging: false,
                canSwapWeapon: true,
                canSprintStamina: true,
                sprintWantsMoveForward: moveForward,
                sprintHeld: sprintHeld,
                firePressedThisFrame: firePressed,
                fireHeld: fireHeld,
                adsPressedThisFrame: adsPressed,
                adsHeld: adsHeld,
                reloadPressedThisFrame: reloadPressed,
                quickMeleePressedThisFrame: quickMeleePressed,
                swapSlot0Pressed: false,
                swapSlot1Pressed: false,
                cycleSlotPressed: false,
                isAutoWeapon: isAutoWeapon,
                currentFireCooldown: 0f);
        }

        [Test]
        public void SprintToFire_AutoTriggersOnExactSprintOutCompletionFrame()
        {
            // Enter sprint cleanly
            CombatActionFrameResult sprintResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true),
                _loadout,
                _grip);
            Assert.IsTrue(sprintResult.ShouldSprint);
            Assert.IsFalse(sprintResult.ExecuteFire);

            // Tap Fire during sprint (then release mouse button immediately)
            // AR SprintToFireSeconds = 0.16s
            CombatActionFrameResult tapResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true, firePressed: true, fireHeld: false),
                _loadout,
                _grip);
            Assert.IsFalse(tapResult.ShouldSprint);
            Assert.IsFalse(tapResult.ExecuteFire, "Must wait out sprint-to-fire duration before firing.");
            Assert.IsTrue(_coordinator.IsInSprintOut);

            // Step through 0.14s (total 0.14s < 0.16s) -> still in sprint-out
            for (int i = 0; i < 7; i++)
            {
                CombatActionFrameResult midResult = _coordinator.TickCombatStep(
                    MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true),
                    _loadout,
                    _grip);
                Assert.IsFalse(midResult.ExecuteFire);
            }

            // Final 0.02s step reaches 0.16s -> auto-consumes buffered Fire on exact completion frame
            CombatActionFrameResult readyResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true),
                _loadout,
                _grip);
            Assert.IsTrue(readyResult.ExecuteFire, "Buffered Fire must auto-trigger on exact sprint-out completion frame.");
            Assert.IsFalse(_coordinator.IsInSprintOut);
        }

        [Test]
        public void AdsFromSprint_ExitsSprintAndBlendsSimultaneously()
        {
            _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true),
                _loadout,
                _grip);

            CombatActionFrameResult adsResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true, adsPressed: true, adsHeld: true),
                _loadout,
                _grip);

            Assert.IsFalse(adsResult.ShouldSprint);
            Assert.IsTrue(adsResult.ShouldAim, "ADS must begin immediately on sprint exit without waiting for sprint-out.");
            Assert.IsTrue(_coordinator.IsAdsFromSprintTransition);
            Assert.AreEqual(0.21f, _coordinator.EffectiveAdsDurationOverride, 0.0001f);

            _grip.SetSprintOutState(_coordinator.SprintOutProgress01, _coordinator.EffectiveAdsDurationOverride);
            _grip.TickPose(0.05f, Vector3.forward * 5f, true, false, adsResult.ShouldAim, false, false, Vector2.zero);
            Assert.Greater(_grip.AdsAmount, 0f);
        }

        [Test]
        public void ReloadAt30Percent_QuickMeleeCancelsImmediatelyWithoutAmmoLoss()
        {
            for (int i = 0; i < 5; i++)
                Assert.IsTrue(_loadout.TryConsumeRound());

            int preReloadMag = _loadout.ActiveSlot.AmmoInMag;
            int preReloadReserve = _loadout.ActiveSlot.ReserveAmmo;

            Assert.IsTrue(_loadout.BeginOrResumeReloadActive(hasQuickHands: false));
            _loadout.TickReloadActive(0.55f, hasQuickHands: false, out _); // ~30.8% (< 0.74)
            Assert.IsTrue(_loadout.ActiveSlot.IsReloading);

            CombatActionFrameResult meleeCancel = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, quickMeleePressed: true),
                _loadout,
                _grip);

            Assert.IsTrue(meleeCancel.ExecuteQuickMelee);
            Assert.AreEqual(WeaponCancelReason.QuickMeleeInterrupt, meleeCancel.CancelReason);
            Assert.IsFalse(meleeCancel.CancelCommittedAmmo);
            Assert.IsFalse(_loadout.ActiveSlot.IsReloading);
            Assert.AreEqual(preReloadMag, _loadout.ActiveSlot.AmmoInMag);
            Assert.AreEqual(preReloadReserve, _loadout.ActiveSlot.ReserveAmmo);
        }

        [Test]
        public void ReloadAt80Percent_FireWithChamberedRoundCancelsAndCommitsAmmo()
        {
            int fullMag = _loadout.ActiveSlot.EffectiveMagazineSize;
            for (int i = 0; i < 6; i++)
                Assert.IsTrue(_loadout.TryConsumeRound());

            int initialReserve = _loadout.ActiveSlot.ReserveAmmo;
            Assert.IsTrue(_loadout.BeginOrResumeReloadActive(hasQuickHands: false));
            _loadout.TickReloadActive(1.45f, hasQuickHands: false, out _); // ~81.2% (>= 0.74)
            Assert.IsTrue(_loadout.ActiveSlot.IsReloading);
            Assert.GreaterOrEqual(_loadout.ActiveSlot.ReloadProgress01, 0.74f);

            CombatActionFrameResult fireCancel = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, firePressed: true, fireHeld: true),
                _loadout,
                _grip);

            Assert.AreEqual(WeaponCancelReason.FireWithChamberedRound, fireCancel.CancelReason);
            Assert.IsTrue(fireCancel.CancelCommittedAmmo);
            Assert.IsFalse(fireCancel.ExecuteFire, "Chamber-settle 0.10s floor prevents instant post-commit frame-0 fire exploit.");
            Assert.IsFalse(_loadout.ActiveSlot.IsReloading);
            Assert.AreEqual(fullMag, _loadout.ActiveSlot.AmmoInMag);
            Assert.AreEqual(initialReserve - 6, _loadout.ActiveSlot.ReserveAmmo);

            CombatActionFrameResult settledFire = default;
            for (int i = 0; i < 5; i++)
            {
                settledFire = _coordinator.TickCombatStep(
                    MakeInput(dt: 0.02f, firePressed: false, fireHeld: false),
                    _loadout,
                    _grip);
            }
            Assert.IsTrue(settledFire.ExecuteFire, "Buffered Fire must fire automatically once 0.10s chamber settle completes.");
        }

        [Test]
        public void EmptyMagReload_FireDoesNotAbortReload()
        {
            int magSize = _loadout.ActiveSlot.EffectiveMagazineSize;
            for (int i = 0; i < magSize; i++)
                Assert.IsTrue(_loadout.TryConsumeRound());

            Assert.AreEqual(0, _loadout.ActiveSlot.AmmoInMag);
            Assert.IsTrue(_loadout.BeginOrResumeReloadActive(hasQuickHands: false));
            _loadout.TickReloadActive(0.80f, hasQuickHands: false, out _);
            Assert.IsTrue(_loadout.ActiveSlot.IsReloading);

            CombatActionFrameResult result = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, firePressed: true, fireHeld: true),
                _loadout,
                _grip);

            Assert.AreEqual(WeaponCancelReason.None, result.CancelReason);
            Assert.IsFalse(result.ExecuteFire);
            Assert.IsTrue(_loadout.ActiveSlot.IsReloading, "Pressing Fire with 0 ammo in mag must NOT abort active reload.");
        }

        [Test]
        public void ContinuousFireHold_AutoFiresOnFrameZeroAfterReloadForAutoOnly()
        {
            // Full-auto AR holding Fire across reload completion -> fires frame 0
            _loadout.TryConsumeRound();
            _loadout.BeginOrResumeReloadActive(hasQuickHands: false);
            _loadout.TickReloadActive(1.75f, hasQuickHands: false, out _);
            Assert.IsTrue(_loadout.ActiveSlot.IsReloading);

            _loadout.TickReloadActive(0.10f, hasQuickHands: false, out _);
            Assert.IsFalse(_loadout.ActiveSlot.IsReloading);

            CombatActionFrameResult autoResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, firePressed: false, fireHeld: true, isAutoWeapon: true),
                _loadout,
                _grip);
            Assert.IsTrue(autoResult.ExecuteFire, "Full-auto weapon must fire on frame 0 when Fire is held across reload.");

            // Semi-auto Pistol holding Fire without fresh click or buffer -> does NOT fire
            _loadout.EquipOrBuyWeapon(_catalog.Weapons[new WeaponId("wpn_m9_9mm")], out _);
            CombatActionFrameResult semiHoldResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, firePressed: false, fireHeld: true, isAutoWeapon: false),
                _loadout,
                _grip);
            Assert.IsFalse(semiHoldResult.ExecuteFire, "Semi-auto weapon must require fresh click or buffered press.");
        }

        [Test]
        public void DownedOrPauseBlocked_ClearsBufferedInputsPreventingStaleShot()
        {
            _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true),
                _loadout,
                _grip);

            // Buffer Fire while sprinting
            _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, sprintHeld: true, moveForward: true, firePressed: true, fireHeld: false),
                _loadout,
                _grip);

            // Player enters Downed or Pause UI opens
            CombatActionFrameResult blockedResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, isBlocked: true, cursorLocked: false),
                _loadout,
                _grip);
            Assert.IsFalse(blockedResult.ExecuteFire);

            // Revive / close menu after sprint-out time -> stale buffered Fire MUST NOT execute
            CombatActionFrameResult resumedResult = _coordinator.TickCombatStep(
                MakeInput(dt: 0.02f, isBlocked: false, cursorLocked: true),
                _loadout,
                _grip);
            Assert.IsFalse(resumedResult.ExecuteFire);
        }

        [Test]
        public void SteadyStateCoordinatorAndGripTick_AllocatesZeroBytesPerFrame()
        {
            CombatActionFrameInput steadyInput = MakeInput(dt: 0.016f, adsHeld: true);

            // Warmup JIT and caches
            for (int i = 0; i < 10; i++)
            {
                CombatActionFrameResult warm = _coordinator.TickCombatStep(in steadyInput, _loadout, _grip);
                _grip.SetSprintOutState(_coordinator.SprintOutProgress01, _coordinator.EffectiveAdsDurationOverride);
                _grip.TickPose(0.016f, Vector3.zero, true, warm.ShouldSprint, warm.ShouldAim, false, false, Vector2.zero);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 120; i++)
            {
                CombatActionFrameResult res = _coordinator.TickCombatStep(in steadyInput, _loadout, _grip);
                _grip.SetSprintOutState(_coordinator.SprintOutProgress01, _coordinator.EffectiveAdsDurationOverride);
                _grip.TickPose(0.016f, Vector3.zero, true, res.ShouldSprint, res.ShouldAim, false, false, Vector2.zero);
            }
            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.AreEqual(0L, after - before, "Steady-state coordinator + grip ticks must allocate 0 B/frame.");
        }
    }
}
