using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S017_Arena_Stations_Perks_Overclock_and_Bleed_VerificationTests
    {
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S017_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo original = CultureInfo.CurrentCulture;
            CultureInfo originalUi = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
                string trHex = _catalog.ComputeChecksum().Hex;

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                string enHex = _catalog.ComputeChecksum().Hex;

                Assert.That(trHex, Is.Not.Null);
                Assert.That(trHex.Length, Is.EqualTo(64), "SHA-256 hex digest must be 64 characters.");
                Assert.That(trHex, Is.EqualTo(enHex));
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
                CultureInfo.CurrentUICulture = originalUi;
            }
        }

        [Test]
        public void S017_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.That(WaveDirectorDomain.ComputeActiveCap(4), Is.LessThanOrEqualTo(WaveDirectorDomain.MaxActiveCap),
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");
        }

        [Test]
        public void S017_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var pid = new MatchPlayerId(1);
            escrow.RegisterPlayer(pid, startingSp: 500);
            var cmd = new CommandId(playerSlot: 1, sequence: 1001L + 16);
            var first = escrow.SpendSignalPoints(cmd, pid, costSp: 250);
            var second = escrow.SpendSignalPoints(cmd, pid, costSp: 250);
            Assert.That(first.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(second.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored),
                "Duplicate CommandId must never double-charge SP.");
            Assert.That(escrow.GetPlayer(pid).SignalPoints, Is.EqualTo(250));
        }

        [Test]
        public void WP01_InteractionPriorityStack_EnforcesReviveOverPowerUpOverBarricadeOverStation_AndGeometryParity()
        {
            ReadOnlySpan<InteractionCandidate> reviveVsBarricade = stackalloc InteractionCandidate[]
            {
                new InteractionCandidate(10, InteractPriority.Barricade, 1.8f, 0.99f, hasLineOfSight: true, isEligible: true),
                new InteractionCandidate(20, InteractPriority.ArenaStation, 1.5f, 0.99f, hasLineOfSight: true, isEligible: true),
                new InteractionCandidate(30, InteractPriority.ReviveTeammate, 2.4f, 0.78f, hasLineOfSight: true, isEligible: true, maxRangeMeters: BalanceCatalog.ReviveInteractRangeMeters)
            };

            InteractionSelectionResult sel1 = InteractionPriorityArbitrator.SelectBest(reviveVsBarricade);
            Assert.That(sel1.TopPriorityStationId, Is.EqualTo(30));
            Assert.That(sel1.TopPriorityTier, Is.EqualTo(InteractPriority.ReviveTeammate));
            Assert.That(sel1.ActiveEStationId, Is.EqualTo(30));
            Assert.That(sel1.ActiveFBarricadeStationId, Is.EqualTo(0), "Revive must strictly block Barricade repair.");

            // PowerUp overrides Barricade & Station regardless of cone dot
            ReadOnlySpan<InteractionCandidate> powerUpVsStation = stackalloc InteractionCandidate[]
            {
                new InteractionCandidate(10, InteractPriority.Barricade, 1.6f, 0.96f, hasLineOfSight: true, isEligible: true),
                new InteractionCandidate(20, InteractPriority.ArenaStation, 1.4f, 0.99f, hasLineOfSight: true, isEligible: true),
                new InteractionCandidate(40, InteractPriority.PowerUpOrb, 1.2f, -0.50f, hasLineOfSight: true, isEligible: true)
            };

            InteractionSelectionResult sel2 = InteractionPriorityArbitrator.SelectBest(powerUpVsStation);
            Assert.That(sel2.TopPriorityStationId, Is.EqualTo(40));
            Assert.That(sel2.TopPriorityTier, Is.EqualTo(InteractPriority.PowerUpOrb));

            // Barricade + Station co-exist cleanly on dedicated [F] and [E] keys
            ReadOnlySpan<InteractionCandidate> barricadeAndStation = stackalloc InteractionCandidate[]
            {
                new InteractionCandidate(10, InteractPriority.Barricade, 1.9f, 0.85f, hasLineOfSight: true, isEligible: true),
                new InteractionCandidate(20, InteractPriority.ArenaStation, 1.4f, 0.95f, hasLineOfSight: true, isEligible: true)
            };

            InteractionSelectionResult sel3 = InteractionPriorityArbitrator.SelectBest(barricadeAndStation);
            Assert.That(sel3.TopPriorityTier, Is.EqualTo(InteractPriority.Barricade));
            Assert.That(sel3.ActiveFBarricadeStationId, Is.EqualTo(10));
            Assert.That(sel3.ActiveEStationId, Is.EqualTo(20));

            // Geometry limits: > 2.65m or < 0.75 dot or obstructed LOS rejected identically for Prompt and Host Authority
            Assert.That(InteractionPriorityArbitrator.ValidateGeometry(2.66f, 2.65f, 0.99f, true), Is.False);
            Assert.That(InteractionPriorityArbitrator.ValidateGeometry(1.50f, 2.65f, 0.74f, true), Is.False);
            Assert.That(InteractionPriorityArbitrator.ValidateGeometry(1.50f, 2.65f, 0.95f, false), Is.False);
            Assert.That(InteractionPriorityArbitrator.ValidateGeometry(2.55f, 2.65f, 0.95f, true, InteractPriority.ReviveTeammate), Is.False);
            Assert.That(InteractionPriorityArbitrator.ValidateGeometry(2.49f, 2.65f, 0.76f, true, InteractPriority.ReviveTeammate), Is.True);
        }

        [Test]
        public void WP02_WP03_PowerGrid_And_AllSixFieldPerks_EnforceCapAndExactMath()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var pid = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(pid, startingSp: 20000);

            // Offline perks rejected
            Assert.That(escrow.PurchasePerk(new CommandId(1, 1), pid, PerkType.VanguardRig).Status, Is.EqualTo(TransactionStatus.PowerOffline));

            // Generator activation idempotent 1500 SP
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 2), pid).Succeeded, Is.True);
            Assert.That(escrow.PowerGridOnline, Is.True);
            Assert.That(ledger.SignalPoints, Is.EqualTo(18500));
            Assert.That(escrow.ActivatePowerGrid(new CommandId(1, 3), pid).Status, Is.EqualTo(TransactionStatus.AlreadyOwned));

            // Buy 4 perks, duplicate rejected, 5th perk rejected at DefaultMaxPerkSlots = 4
            Assert.That(escrow.PurchasePerk(new CommandId(1, 4), pid, PerkType.VanguardRig).Succeeded, Is.True);
            Assert.That(escrow.PurchasePerk(new CommandId(1, 5), pid, PerkType.VanguardRig).Status, Is.EqualTo(TransactionStatus.AlreadyOwned));
            Assert.That(escrow.PurchasePerk(new CommandId(1, 6), pid, PerkType.QuickHands).Succeeded, Is.True);
            Assert.That(escrow.PurchasePerk(new CommandId(1, 7), pid, PerkType.FieldMedic).Succeeded, Is.True);
            Assert.That(escrow.PurchasePerk(new CommandId(1, 8), pid, PerkType.Overdrive).Succeeded, Is.True);
            Assert.That(escrow.PurchasePerk(new CommandId(1, 9), pid, PerkType.DeadEye).Status, Is.EqualTo(TransactionStatus.PerkSlotsFull));

            // QuickHands modifiers: 0.60x reload, 0.60x swap (0.228s), 0.60x barricade repair (0.57s)
            Assert.That(CoopWeaponLoadout.GetEffectiveSwapSeconds(ledger), Is.EqualTo(0.38f * 0.60f).Within(0.0001f));
            Assert.That(CoopWeaponLoadout.GetEffectiveBarricadeRepairSeconds(ledger), Is.EqualTo(0.95f * 0.60f).Within(0.0001f));
            // FieldMedic modifier: 2.0s revive
            Assert.That(CoopWeaponLoadout.GetEffectiveReviveSeconds(ledger), Is.EqualTo(2.0f).Within(0.0001f));
            // HollowPoint armor penetration: 0.40 -> 0.75
            Assert.That(BalanceCatalog.ComputeArmoredTorsoDamageMultiplier(isArmorShredded: false, hasHollowPoint: false), Is.EqualTo(0.40f).Within(0.0001f));
            Assert.That(BalanceCatalog.ComputeArmoredTorsoDamageMultiplier(isArmorShredded: false, hasHollowPoint: true), Is.EqualTo(0.75f).Within(0.0001f));
            Assert.That(BalanceCatalog.ComputeArmoredTorsoDamageMultiplier(isArmorShredded: true, hasHollowPoint: false), Is.EqualTo(1.00f).Within(0.0001f));
            // DeadEye spread & ADS speed
            WeaponBallisticsSpec m9Ballistics = _catalog.GetBallistics(new WeaponId("wpn_m9_9mm"));
            Assert.That(m9Ballistics.GetEffectiveSpreadDegrees(isAiming: false, hasDeadEye: true), Is.EqualTo(1.6f * 0.65f).Within(0.0001f));
            Assert.That(m9Ballistics.GetEffectiveAdsDurationSeconds(hasDeadEye: true), Is.EqualTo(0.14f * 0.70f).Within(0.0001f));
        }

        [Test]
        public void WP04_OverclockT1ToT3_AmmoScaling_ArmorPlates_Lethal_Decoy_AndSoloSelfRevive()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var pid = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(pid, startingSp: 25000);
            escrow.GrantSalvage(pid, 1000);
            escrow.ActivatePowerGrid(new CommandId(1, 1), pid);

            var loadout = new CoopWeaponLoadout(_catalog);
            loadout.EquipOrBuyWeapon(_catalog.Weapons[new WeaponId("wpn_ar556_carbine")], out _);
            WeaponSlotState ar = loadout.ActiveSlot;
            Assert.That(ar.EffectiveMagazineSize, Is.EqualTo(30));
            Assert.That(ar.EffectiveReserveCapacity, Is.EqualTo(240));

            // Tier I -> +25% ammo (38 / 300), 1.75x dmg
            Assert.That(escrow.PurchaseOverclockForSlot(new CommandId(1, 2), pid, ar.OverclockTier, OverclockTier.Tier1).Succeeded, Is.True);
            loadout.SetActiveOverclockTier(OverclockTier.Tier1);
            Assert.That(ar.EffectiveMagazineSize, Is.EqualTo(38));
            Assert.That(ar.EffectiveReserveCapacity, Is.EqualTo(300));
            Assert.That(ar.AmmoInMag, Is.EqualTo(38));

            // Tier II -> +50% ammo (45 / 360), +1 penetration
            Assert.That(escrow.PurchaseOverclockForSlot(new CommandId(1, 3), pid, ar.OverclockTier, OverclockTier.Tier2).Succeeded, Is.True);
            loadout.SetActiveOverclockTier(OverclockTier.Tier2);
            Assert.That(ar.EffectiveMagazineSize, Is.EqualTo(45));
            Assert.That(ar.EffectiveReserveCapacity, Is.EqualTo(360));
            Assert.That(_catalog.GetBallistics(ar.Spec.Id).GetEffectivePenetration(OverclockTier.Tier2), Is.EqualTo(1));

            // Tier III -> +75% ammo (53 / 420), 3.50x dmg
            Assert.That(escrow.PurchaseOverclockForSlot(new CommandId(1, 4), pid, ar.OverclockTier, OverclockTier.Tier3).Succeeded, Is.True);
            loadout.SetActiveOverclockTier(OverclockTier.Tier3);
            Assert.That(ar.EffectiveMagazineSize, Is.EqualTo(53));
            Assert.That(ar.EffectiveReserveCapacity, Is.EqualTo(420));
            Assert.That(BalanceCatalog.GetOverclockDamageMultiplier(OverclockTier.Tier3), Is.EqualTo(3.50f).Within(0.001f));
            Assert.That(BalanceCatalog.GetOverclockWallAmmoCostSp(OverclockTier.Tier3, 1750), Is.EqualTo(4000));

            // Armor Plates (50 Salvage -> 100 AP, duplicate at 100 AP rejected)
            Assert.That(escrow.PurchaseArmorPlates(new CommandId(1, 5), pid, 25f, out float newAp).Succeeded, Is.True);
            Assert.That(newAp, Is.EqualTo(100f));
            Assert.That(escrow.PurchaseArmorPlates(new CommandId(1, 6), pid, 100f, out _).Status, Is.EqualTo(TransactionStatus.AlreadyOwned));

            // Lethal switch Frag -> Molotov (50 Salvage -> 2x)
            Assert.That(escrow.CraftLethalEquipment(new CommandId(1, 7), pid, LethalEquipmentType.Molotov).Succeeded, Is.True);
            Assert.That(ledger.LethalType, Is.EqualTo(LethalEquipmentType.Molotov));
            Assert.That(ledger.LethalCharges, Is.EqualTo(2));

            // Noise Decoy (75 Salvage)
            Assert.That(escrow.CraftNoiseDecoy(new CommandId(1, 8), pid).Succeeded, Is.True);
            Assert.That(ledger.NoiseDecoyCharges, Is.EqualTo(1));

            // Solo Self-Revive (starts at 1, buys 2 more up to max 3/match, 4th rejected)
            Assert.That(ledger.SelfReviveCharges, Is.EqualTo(1));
            Assert.That(escrow.PurchaseSoloSelfRevive(new CommandId(1, 9), pid, isSoloMatch: true).Succeeded, Is.True);
            Assert.That(escrow.PurchaseSoloSelfRevive(new CommandId(1, 10), pid, isSoloMatch: true).Succeeded, Is.True);
            Assert.That(escrow.PurchaseSoloSelfRevive(new CommandId(1, 11), pid, isSoloMatch: true).Status, Is.EqualTo(TransactionStatus.AlreadyOwned));
            Assert.That(ledger.SelfReviveCharges, Is.EqualTo(3));

            // Rejected in Co-op mode
            Assert.That(escrow.PurchaseSoloSelfRevive(new CommandId(1, 12), pid, isSoloMatch: false).Status, Is.EqualTo(TransactionStatus.InvalidState));
        }

        [Test]
        public void WP05_AmmoModProcTracker_EnforcesSpecsCooldownsAndPermanentArmorShatter()
        {
            var tracker = new AmmoModProcTracker(seed: 12345u);
            tracker.SetForceNextProcForTest(true);

            Assert.That(tracker.TryRollProc(AmmoModType.Incendiary, 10.0f, out AmmoModSpec fireSpec), Is.True);
            Assert.That(fireSpec.IcdSeconds, Is.EqualTo(10.0f));
            Assert.That(fireSpec.SecondaryTargets, Is.EqualTo(2));

            // Immediate retry during 10s ICD is blocked even when forced
            tracker.SetForceNextProcForTest(true);
            Assert.That(tracker.TryRollProc(AmmoModType.Incendiary, 15.0f, out _), Is.False);
            Assert.That(tracker.GetCooldownRemaining(AmmoModType.Incendiary, 15.0f), Is.EqualTo(5.0f).Within(0.01f));

            // After ICD expires, proc succeeds
            tracker.SetForceNextProcForTest(true);
            Assert.That(tracker.TryRollProc(AmmoModType.Incendiary, 20.1f, out _), Is.True);

            // Independent per-mod ICDs
            tracker.SetForceNextProcForTest(true);
            Assert.That(tracker.TryRollProc(AmmoModType.ArcChain, 11.0f, out AmmoModSpec arcSpec), Is.True);
            Assert.That(arcSpec.SecondaryTargets, Is.EqualTo(3));
            Assert.That(arcSpec.PrimaryValue, Is.EqualTo(85f));

            // ArmoredRiot permanent shatter stays active past timed duration
            var armor = new ArmoredRiotArmorState();
            armor.ApplyPermanentArmorShatter();
            armor.Tick(30f);
            Assert.That(armor.IsPermanentlyShattered, Is.True);
            Assert.That(armor.IsArmorShredded, Is.True);
            Assert.That(armor.IsTorsoHitMitigated(HitZoneKind.Torso, AmmoModType.None), Is.False);
        }

        [Test]
        public void WP06_PlayerVitals_Enforces50PercentArmor_BleedSuppression_Bandage1500Ms_AndVanguardClamp()
        {
            var vitals = new PlayerVitalsState();
            vitals.SetArmor(50f);

            // 40 dmg at 50 AP -> 20 AP absorbed, 20 HP damage, no bleed
            vitals.ApplyZombieHit(40f, ZombieArchetype.SignalHusk, _catalog, bleedRollSeed: 1u, out ZombieHitResolution hit1);
            Assert.That(hit1.ArmorAbsorbed, Is.EqualTo(20f).Within(0.001f));
            Assert.That(hit1.HealthDamage, Is.EqualTo(20f).Within(0.001f));
            Assert.That(hit1.BleedTriggered, Is.False);
            Assert.That(vitals.CurrentArmor, Is.EqualTo(30f).Within(0.001f));
            Assert.That(vitals.CurrentHp, Is.EqualTo(80f).Within(0.001f));

            // Deplete remaining 30 AP on 80 raw dmg -> 30 AP absorbed, 50 HP dmg, ArmorBroke = true, still no bleed
            vitals.ApplyZombieHit(80f, ZombieArchetype.SignalHusk, _catalog, bleedRollSeed: 2u, out ZombieHitResolution hit2);
            Assert.That(hit2.ArmorAbsorbed, Is.EqualTo(30f).Within(0.001f));
            Assert.That(hit2.HealthDamage, Is.EqualTo(50f).Within(0.001f));
            Assert.That(hit2.ArmorBroke, Is.True);
            Assert.That(hit2.BleedTriggered, Is.False);
            Assert.That(vitals.CurrentArmor, Is.EqualTo(0f).Within(0.001f));
            Assert.That(vitals.CurrentHp, Is.EqualTo(30f).Within(0.001f));

            // Bleed halts natural HP regen even after 5s, ticks -2 HP/s
            vitals.ApplyBleed();
            vitals.TickVitals(5.0f, hasVanguardRig: false, hasFieldMedic: true, isDownedOrDead: false, out bool downed);
            Assert.That(downed, Is.False);
            Assert.That(vitals.CurrentHp, Is.EqualTo(20f).Within(0.001f));

            // Hold [H] Bandage slows movement to 0.5x; non-lethal hit does not reset bandage; sprint cancels; 1.5s completes
            vitals.TickBandage(0.75f, holdBandage: true, isSprinting: false, isDownedOrDead: false, out bool doneHalf);
            Assert.That(doneHalf, Is.False);
            Assert.That(vitals.IsBandaging, Is.True);
            Assert.That(vitals.MoveSpeedMultiplier, Is.EqualTo(0.50f).Within(0.001f));

            vitals.ApplyZombieHit(5f, ZombieArchetype.Shambler, _catalog, bleedRollSeed: 3u, out _);
            Assert.That(vitals.IsBandaging, Is.True, "Non-lethal hit must not cancel active Bandage.");

            vitals.TickBandage(0.75f, holdBandage: true, isSprinting: false, isDownedOrDead: false, out bool doneFull);
            Assert.That(doneFull, Is.True);
            Assert.That(vitals.IsBleeding, Is.False);
            Assert.That(vitals.MoveSpeedMultiplier, Is.EqualTo(1.0f).Within(0.001f));

            // FieldMedic regens at 20 HP/s after 3.0s delay
            vitals.TickVitals(3.0f, hasVanguardRig: false, hasFieldMedic: true, isDownedOrDead: false, out _);
            float hpAt3s = vitals.CurrentHp;
            vitals.TickVitals(1.0f, hasVanguardRig: false, hasFieldMedic: true, isDownedOrDead: false, out _);
            Assert.That(vitals.CurrentHp - hpAt3s, Is.EqualTo(20f).Within(0.01f));

            // VanguardRig +75 boost and perk decay clamp (175 -> 100)
            vitals.SetHealthDirect(50f);
            vitals.SyncVanguardRig(true);
            Assert.That(vitals.MaxHp, Is.EqualTo(175f));
            Assert.That(vitals.CurrentHp, Is.EqualTo(125f));
            vitals.SyncVanguardRig(false);
            Assert.That(vitals.MaxHp, Is.EqualTo(100f));
            Assert.That(vitals.CurrentHp, Is.EqualTo(100f));
        }

        [Test]
        public void WP07_DownedBleedout_PausesWhileBeingRevived_AndResumesNormally()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var pid = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(pid, startingSp: 6000);
            escrow.ActivatePowerGrid(new CommandId(1, 1), pid);
            Assert.That(escrow.PurchasePerk(new CommandId(1, 2), pid, PerkType.QuickHands).Succeeded, Is.True);
            Assert.That(escrow.PurchasePerk(new CommandId(1, 3), pid, PerkType.Overdrive).Succeeded, Is.True);

            escrow.EnterDownedState(pid);
            Assert.That(ledger.IsDowned, Is.True);

            // While actively being revived / self-reviving, bleedout clock & perk decay pause cleanly
            escrow.TickDownedState(pid, 20f, isBeingRevived: true);
            Assert.That(ledger.DownedElapsedSeconds, Is.EqualTo(0f).Within(0.0001f));
            Assert.That(ledger.ActivePerks.Count, Is.EqualTo(2));
            Assert.That(ledger.IsDead, Is.False);

            // Releasing revive resumes normal 45s bleedout & >15s LIFO decay
            escrow.TickDownedState(pid, 16f, isBeingRevived: false);
            Assert.That(ledger.DownedElapsedSeconds, Is.EqualTo(16f).Within(0.0001f));
            Assert.That(ledger.ActivePerks.Count, Is.EqualTo(1));
        }
    }
}
