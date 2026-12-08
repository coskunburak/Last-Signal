using System;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S028_Networked_Downed_Revive_and_Spectator_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "219584014da2dc587b17fa50c609156c03da33a2e28ee814218f9d573c94c52a";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S028_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;

            try
            {
                var trCulture = new CultureInfo("tr-TR");
                Thread.CurrentThread.CurrentCulture = trCulture;
                Thread.CurrentThread.CurrentUICulture = trCulture;
                CatalogChecksum trChecksum = _catalog.ComputeChecksum();

                var enCulture = new CultureInfo("en-US");
                Thread.CurrentThread.CurrentCulture = enCulture;
                Thread.CurrentThread.CurrentUICulture = enCulture;
                CatalogChecksum enChecksum = _catalog.ComputeChecksum();

                Assert.IsNotNull(trChecksum.Hex);
                Assert.AreEqual(64, trChecksum.Hex.Length, "SHA-256 hex digest must be 64 characters.");
                Assert.AreEqual(trChecksum.Hex, enChecksum.Hex);
                Assert.AreEqual(ExpectedBalanceChecksum, trChecksum.Hex);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void S028_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");

            Assert.AreEqual(45f, BalanceCatalog.DownedBleedoutSeconds, 1e-4f);
            Assert.AreEqual(15f, BalanceCatalog.DownedGraceBeforeDecaySeconds, 1e-4f);
            Assert.AreEqual(10f, BalanceCatalog.DownedPerkDecayIntervalSeconds, 1e-4f);
            Assert.AreEqual(4.0f, BalanceCatalog.BaseReviveDurationSeconds, 1e-4f);
            Assert.AreEqual(2.0f, BalanceCatalog.FieldMedicReviveDurationSeconds, 1e-4f);
            Assert.AreEqual(1.50f, BalanceCatalog.PostReviveInvulnerabilitySeconds, 1e-4f);
            Assert.AreEqual(150, BalanceCatalog.ReviveRewardSp);
            Assert.AreEqual(PlayerVitalState.Alive, (PlayerVitalState)0);
            Assert.AreEqual(PlayerVitalState.Downed, (PlayerVitalState)1);
            Assert.AreEqual(PlayerVitalState.DeadSpectator, (PlayerVitalState)2);
        }

        [Test]
        public void S028_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 500);
            escrow.RegisterPlayer(p2, startingSp: 500);
            escrow.EnterDownedState(p2);

            var spendCmd = new CommandId(playerSlot: 1, sequence: 1028L);
            TransactionResult spend1 = escrow.SpendSignalPoints(spendCmd, p1, costSp: 250);
            TransactionResult spend2 = escrow.SpendSignalPoints(spendCmd, p1, costSp: 250);
            Assert.AreEqual(TransactionStatus.Success, spend1.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, spend2.Status,
                "Duplicate CommandId must never double-charge SP.");

            var reviveCmd = new CommandId(playerSlot: 1, sequence: 1029L);
            TransactionResult rev1 = escrow.RevivePlayer(reviveCmd, p1, p2);
            TransactionResult rev2 = escrow.RevivePlayer(reviveCmd, p1, p2);
            Assert.AreEqual(TransactionStatus.Committed, rev1.Status);
            Assert.AreEqual(150, rev1.SignalPointsDelta);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, rev2.Status);
            Assert.AreEqual(400, escrow.GetPlayer(p1).SignalPoints);
            Assert.IsTrue(escrow.ValidateZeroNegativeBalances());
        }

        [Test]
        public void S028_WP01_WP03_AdvanceDownedDecay_Enforces15sGrace_10sLifoDecay_And45sDeadSpectator()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 10000);
            escrow.RegisterPlayer(p2, startingSp: 500);
            escrow.ActivatePowerGrid(new CommandId(1, 1), p1);
            escrow.PurchasePerk(new CommandId(1, 2), p1, PerkType.VanguardRig);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 3), p1, PerkType.QuickHands).Succeeded);
            escrow.PurchasePerk(new CommandId(1, 4), p1, PerkType.HollowPoint);
            escrow.PurchasePerk(new CommandId(1, 5), p1, PerkType.FieldMedic);

            PlayerMatchLedger ledger = escrow.GetPlayer(p1);
            Assert.AreEqual(PlayerVitalState.Alive, ledger.VitalState);

            escrow.EnterDownedState(p1);
            Assert.AreEqual(PlayerVitalState.Downed, ledger.VitalState);
            Assert.IsTrue(ledger.IsInDownedGraceWindow);
            Assert.AreEqual(45f, ledger.DownedRemainingSeconds, 1e-4f);

            // 14.9s: still inside 15s grace -> 0 perks lost
            int lost1 = ledger.AdvanceDownedDecay(14.9f, isBeingRevived: false);
            Assert.AreEqual(0, lost1);
            Assert.AreEqual(4, ledger.ActivePerks.Count);
            Assert.IsTrue(ledger.IsInDownedGraceWindow);

            // +0.2s -> 15.1s: newest perk (FieldMedic) lost LIFO
            int lost2 = ledger.AdvanceDownedDecay(0.2f, isBeingRevived: false);
            Assert.AreEqual(1, lost2);
            Assert.AreEqual(3, ledger.ActivePerks.Count);
            Assert.IsFalse(ledger.HasPerk(PerkType.FieldMedic));
            Assert.IsTrue(ledger.HasLastDecayedPerk);
            Assert.AreEqual(PerkType.FieldMedic, ledger.LastDecayedPerk);

            // +10.0s -> 25.1s: HollowPoint lost
            int lost3 = ledger.AdvanceDownedDecay(10.0f, isBeingRevived: false);
            Assert.AreEqual(1, lost3);
            Assert.AreEqual(2, ledger.ActivePerks.Count);
            Assert.IsFalse(ledger.HasPerk(PerkType.HollowPoint));

            // +10.0s -> 35.1s: QuickHands lost, VanguardRig remains
            int lost4 = ledger.AdvanceDownedDecay(10.0f, isBeingRevived: false);
            Assert.AreEqual(1, lost4);
            Assert.AreEqual(1, ledger.ActivePerks.Count);
            Assert.IsTrue(ledger.HasPerk(PerkType.VanguardRig));

            // +10.0s -> 45.0s clamped bleedout -> DeadSpectator + remaining perks cleared
            int lost5 = ledger.AdvanceDownedDecay(10.0f, isBeingRevived: false);
            Assert.AreEqual(1, lost5);
            Assert.AreEqual(0, ledger.ActivePerks.Count);
            Assert.AreEqual(PlayerVitalState.DeadSpectator, ledger.VitalState);
            Assert.IsTrue(ledger.IsDead);
            Assert.IsFalse(ledger.IsDowned);
            Assert.AreEqual(0f, ledger.DownedRemainingSeconds, 1e-4f);
        }

        [Test]
        public void S028_WP02_BleedoutTimerPauses_WhileTeammateHoldsReviveAt43Seconds()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 500);
            escrow.RegisterPlayer(p2, startingSp: 500);

            var domain = new CoopReviveDomain();
            domain.RegisterPlayer(1);
            domain.RegisterPlayer(2);

            long seq = 1;
            Span<CoopReviveEvent> events = stackalloc CoopReviveEvent[16];

            Assert.IsTrue(domain.TryEnterDowned(2, escrow, isSoloMatch: false, out bool wiped));
            Assert.IsFalse(wiped);

            // Advance P2 to 43.0s elapsed (2.0s remaining before death)
            for (int step = 0; step < 43; step++)
                domain.Tick(1.0f, escrow, false, s => new CommandId(s, seq++), events, out _);

            PlayerMatchLedger p2Ledger = escrow.GetPlayer(p2);
            Assert.AreEqual(PlayerVitalState.Downed, p2Ledger.VitalState);
            Assert.AreEqual(2.0f, p2Ledger.DownedRemainingSeconds, 0.05f);

            // P1 starts holding [E] at 43.0s -> 4.0s standard revive must PAUSE bleedout so P2 does not die at 45s
            Assert.IsTrue(domain.SetReviveHold(1, 2, true, escrow, false));
            bool completed = false;
            for (int tick = 0; tick < 40; tick++)
            {
                domain.Tick(0.1f, escrow, false, s => new CommandId(s, seq++), events, out int evtCount);
                for (int e = 0; e < evtCount; e++)
                {
                    if (events[e].Kind == CoopReviveEventKind.ReviveCompleted)
                        completed = true;
                }
            }

            Assert.IsTrue(completed, "4.0s revive started at 43.0s elapsed must complete without bleedout!");
            Assert.AreEqual(PlayerVitalState.Alive, p2Ledger.VitalState);
            Assert.AreEqual(650, escrow.GetPlayer(p1).SignalPoints, "Primary reviver P1 must receive +150 SP.");

            CoopPlayerVitalReplicatedSlot p2Snap = domain.CaptureSlotSnapshot(2, escrow);
            Assert.IsTrue(p2Snap.IsInvulnerable);
            Assert.AreEqual(BalanceCatalog.PostReviveInvulnerabilitySeconds, p2Snap.InvulnRemainingSeconds, 0.15f);
        }

        [Test]
        public void S028_WP03_VanguardRigDecay_ClampsRevivedMaxHpTo100_AndResetsDecayCounterForSecondDown()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 10000);
            escrow.RegisterPlayer(p2, startingSp: 500);
            escrow.ActivatePowerGrid(new CommandId(1, 1), p1);
            escrow.PurchasePerk(new CommandId(1, 2), p1, PerkType.VanguardRig);

            var domain = new CoopReviveDomain();
            domain.RegisterPlayer(1, hasVanguardRig: true);
            domain.RegisterPlayer(2);

            long seq = 10;
            Span<CoopReviveEvent> events = stackalloc CoopReviveEvent[16];

            domain.TryEnterDowned(1, escrow, false, out _);
            // Advance 16s -> VanguardRig decays
            domain.Tick(16.0f, escrow, false, s => new CommandId(s, seq++), events, out int decayEvts);
            Assert.IsFalse(escrow.GetPlayer(p1).HasPerk(PerkType.VanguardRig));
            Assert.GreaterOrEqual(decayEvts, 1);

            // P2 revives P1 -> MaxHp must be clamped to 100 HP (not 175 HP)
            domain.SetReviveHold(2, 1, true, escrow, false);
            for (int i = 0; i < 40; i++)
                domain.Tick(0.1f, escrow, false, s => new CommandId(s, seq++), events, out _);

            CoopPlayerVitalReplicatedSlot p1Snap = domain.CaptureSlotSnapshot(1, escrow);
            Assert.AreEqual(PlayerVitalState.Alive, p1Snap.VitalState);
            Assert.AreEqual(100, p1Snap.MaxHealthByte);
            Assert.AreEqual(100, p1Snap.HealthByte);
            Assert.AreEqual(0, p1Snap.PerksDecayedCount, "Revive must reset PerksDecayedCount.");

            // Buy QuickHands and go downed a second time -> must get fresh 15s grace window
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 3), p1, PerkType.QuickHands).Succeeded);
            domain.TryEnterDowned(1, escrow, false, out _);
            domain.Tick(14.5f, escrow, false, s => new CommandId(s, seq++), events, out _);
            Assert.IsTrue(escrow.GetPlayer(p1).HasPerk(PerkType.QuickHands),
                "Second downed state must start with a fresh 15s grace window.");
        }

        [Test]
        public void S028_WP04_MultiReviverArbitration_FieldMedic2s_Cap125x_Single150SpPayout_AndPrimaryHandoff()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            var p3 = new MatchPlayerId(3);
            var p4 = new MatchPlayerId(4);
            escrow.RegisterPlayer(p1, startingSp: 10000);
            escrow.RegisterPlayer(p2, startingSp: 500);
            escrow.RegisterPlayer(p3, startingSp: 500);
            escrow.RegisterPlayer(p4, startingSp: 500);
            escrow.ActivatePowerGrid(new CommandId(1, 1), p1);
            escrow.PurchasePerk(new CommandId(1, 2), p1, PerkType.FieldMedic);

            var domain = new CoopReviveDomain();
            domain.RegisterPlayer(1);
            domain.RegisterPlayer(2);
            domain.RegisterPlayer(3);
            domain.RegisterPlayer(4);

            domain.TryEnterDowned(4, escrow, false, out _);

            // Standard 1 reviver (P2): 4.0s
            domain.SetReviveHold(2, 4, true, escrow, false);
            Assert.AreEqual(4.0f, domain.ComputeEffectiveReviveDurationSeconds(4, escrow), 1e-4f);

            // 2 revivers (P2 + P3 without FieldMedic): 4.0 / 1.25 = 3.2s
            domain.SetReviveHold(3, 4, true, escrow, false);
            Assert.AreEqual(3.2f, domain.ComputeEffectiveReviveDurationSeconds(4, escrow), 1e-4f);

            // Add P1 with FieldMedic (3 total revivers): duration uses FieldMedic 2.0s / 1.25 = 1.6s (never faster than 1.25x!)
            domain.SetReviveHold(1, 4, true, escrow, false);
            Assert.AreEqual(1.6f, domain.ComputeEffectiveReviveDurationSeconds(4, escrow), 1e-4f);

            // Primary reviver is P2 (first to hold). Simulate partial progress, then P2 releases -> P3 or P1 inherits primary without resetting progress.
            long seq = 20;
            Span<CoopReviveEvent> events = stackalloc CoopReviveEvent[16];
            domain.Tick(0.8f, escrow, false, s => new CommandId(s, seq++), events, out _);
            float midProgress = domain.GetReviveProgress01(4);
            Assert.Greater(midProgress, 0.40f);

            Assert.IsTrue(domain.SetReviveHold(2, 4, false, escrow, false));
            byte newPrimary = domain.GetPrimaryReviverSlot(4);
            Assert.AreEqual(1, newPrimary, "Lowest remaining active reviver slot must inherit primary.");
            Assert.AreEqual(midProgress, domain.GetReviveProgress01(4), 1e-4f);

            int p1Before = escrow.GetPlayer(p1).SignalPoints;
            int p2Before = escrow.GetPlayer(p2).SignalPoints;
            int p3Before = escrow.GetPlayer(p3).SignalPoints;

            // Complete revive -> ONLY newPrimary (P1) receives +150 SP (single payout, zero double-pay)
            for (int i = 0; i < 12; i++)
                domain.Tick(0.1f, escrow, false, s => new CommandId(s, seq++), events, out _);

            Assert.AreEqual(PlayerVitalState.Alive, escrow.GetPlayer(p4).VitalState);
            Assert.AreEqual(p1Before + 150, escrow.GetPlayer(p1).SignalPoints);
            Assert.AreEqual(p2Before, escrow.GetPlayer(p2).SignalPoints);
            Assert.AreEqual(p3Before, escrow.GetPlayer(p3).SignalPoints);
        }

        [Test]
        public void S028_WP05_SpectatorTargetSelector_AndIntermissionRespawn_500SpFloor_M9Starter()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            var p3 = new MatchPlayerId(3);
            var p4 = new MatchPlayerId(4);
            escrow.RegisterPlayer(p1, startingSp: 10000);
            escrow.RegisterPlayer(p2, startingSp: 120); // below 500 floor
            escrow.RegisterPlayer(p3, startingSp: 1250); // above 500 floor
            escrow.RegisterPlayer(p4, startingSp: 500);

            var domain = new CoopReviveDomain();
            domain.RegisterPlayer(1);
            domain.RegisterPlayer(2);
            domain.RegisterPlayer(3);
            domain.RegisterPlayer(4);

            // P2 and P3 bleed out to DeadSpectator while P1 and P4 remain Alive
            domain.TryEnterDowned(2, escrow, false, out _);
            domain.TryEnterDowned(3, escrow, false, out _);

            long seq = 100;
            Span<CoopReviveEvent> events = stackalloc CoopReviveEvent[16];
            domain.Tick(46.0f, escrow, false, s => new CommandId(s, seq++), events, out _);

            // Also verify Downed teammates are valid Spectator targets (down P4 after the 46s bleedout tick)
            domain.TryEnterDowned(4, escrow, false, out _);

            Assert.IsFalse(domain.IsSquadWipe);
            Assert.AreEqual(PlayerVitalState.DeadSpectator, escrow.GetPlayer(p2).VitalState);
            Assert.AreEqual(PlayerVitalState.DeadSpectator, escrow.GetPlayer(p3).VitalState);

            Span<CoopPlayerVitalReplicatedSlot> snaps = stackalloc CoopPlayerVitalReplicatedSlot[4];
            for (int s = 1; s <= 4; s++)
                snaps[s - 1] = domain.CaptureSlotSnapshot(s, escrow);

            // Spectator cycling from P2's perspective: skips self (2) and dead P3 -> cycles 1 <-> 4
            var selector = new CoopSpectatorTargetSelector();
            Assert.AreEqual(1, selector.SelectInitialTarget(2, snaps));
            Assert.AreEqual(SpectatorCameraMode.TeammateFollow, selector.Mode);
            Assert.AreEqual(4, selector.CycleTarget(2, +1, snaps));
            Assert.AreEqual(1, selector.CycleTarget(2, +1, snaps));
            Assert.AreEqual(4, selector.CycleTarget(2, -1, snaps));

            // If P4 disconnects/dies, ValidateCurrentTarget auto-retargets to P1
            domain.UnregisterPlayer(4, escrow, false, out _);
            snaps[3] = domain.CaptureSlotSnapshot(4, escrow);
            Assert.AreEqual(1, selector.ValidateCurrentTarget(2, snaps));

            // Intermission Respawn restores P2 & P3 with 500 SP floor (120 -> 500, 1250 -> 1250), 0 perks, Tier0 Overclock
            int respawned = domain.HandleIntermissionRespawn(waveNumber: 4, escrow, events, out int respawnEvts);
            Assert.AreEqual(2, respawned);
            Assert.AreEqual(2, respawnEvts);
            Assert.AreEqual(PlayerVitalState.Alive, escrow.GetPlayer(p2).VitalState);
            Assert.AreEqual(PlayerVitalState.Alive, escrow.GetPlayer(p3).VitalState);
            Assert.AreEqual(500, escrow.GetPlayer(p2).SignalPoints);
            Assert.AreEqual(1250, escrow.GetPlayer(p3).SignalPoints);
            Assert.AreEqual(0, escrow.GetPlayer(p2).ActivePerks.Count);
            Assert.AreEqual(OverclockTier.Tier0, escrow.GetPlayer(p2).WeaponOverclockTier);
            Assert.AreEqual(AmmoModType.None, escrow.GetPlayer(p2).WeaponAmmoMod);

            var loadout = new CoopWeaponLoadout(_catalog);
            _catalog.Weapons.TryGetValue(new WeaponId("wpn_ar556_carbine"), out WeaponSpec ar);
            loadout.EquipOrBuyWeapon(ar, out _);
            loadout.ResetToStarter(_catalog, CoopReviveDomain.IntermissionRespawnM9AmmoInMag, CoopReviveDomain.IntermissionRespawnM9ReserveAmmo);
            Assert.AreEqual(CoopWeaponLoadout.StarterWeaponId, loadout.ActiveSlot.Spec.Id);
            Assert.AreEqual(15, loadout.ActiveSlot.AmmoInMag);
            Assert.AreEqual(120, loadout.ActiveSlot.ReserveAmmo);
            Assert.IsNull(loadout.GetSlot(1));
        }

        [Test]
        public void S028_WP06_ImmediateSquadWipe_WhenLastLivingDownedWhileReviving_DisconnectWipe_AndSoloParity()
        {
            // Case A: Last living player (P1) is actively reviving downed P2 when P1 gets downed -> immediate SquadWipe!
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            escrow.RegisterPlayer(p1, startingSp: 500);
            escrow.RegisterPlayer(p2, startingSp: 500);

            var domain = new CoopReviveDomain();
            domain.RegisterPlayer(1);
            domain.RegisterPlayer(2);

            Assert.IsTrue(domain.TryEnterDowned(2, escrow, isSoloMatch: false, out bool wiped1));
            Assert.IsFalse(wiped1);
            Assert.IsTrue(domain.SetReviveHold(1, 2, true, escrow, isSoloMatch: false));
            Assert.IsTrue(domain.IsSlotBeingRevived(2));

            Assert.IsTrue(domain.TryEnterDowned(1, escrow, isSoloMatch: false, out bool wiped2));
            Assert.IsTrue(wiped2, "Downing the last living player mid-revive must trigger immediate SquadWipe.");
            Assert.IsTrue(domain.IsSquadWipe);
            Assert.IsFalse(domain.IsSlotBeingRevived(2), "Downed rescuer must release active revive hold.");

            // Case B: 1 DeadSpectator + 1 Alive + 1 Downed -> Alive disconnects -> immediate SquadWipe
            var escrowB = new CoopEconomyEscrow(_catalog);
            escrowB.RegisterPlayer(new MatchPlayerId(1), startingSp: 500);
            escrowB.RegisterPlayer(new MatchPlayerId(2), startingSp: 500);
            escrowB.RegisterPlayer(new MatchPlayerId(3), startingSp: 500);
            var domainB = new CoopReviveDomain();
            domainB.RegisterPlayer(1);
            domainB.RegisterPlayer(2);
            domainB.RegisterPlayer(3);
            domainB.TryEnterDowned(2, escrowB, false, out _);
            domainB.TryEnterDowned(3, escrowB, false, out _);
            Span<CoopReviveEvent> evts = stackalloc CoopReviveEvent[16];
            domainB.Tick(46f, escrowB, false, s => new CommandId(s, 1L), evts, out _);
            Assert.IsFalse(domainB.IsSquadWipe, "P1 is still alive so squad is NOT wiped.");
            Assert.IsTrue(domainB.UnregisterPlayer(1, escrowB, false, out bool wipeOnDisconnect));
            Assert.IsTrue(wipeOnDisconnect, "Disconnecting the last alive player must trigger immediate SquadWipe.");

            // Case C: 1P Solo with 1 Self-Revive charge -> survives first down, wipes on second down (0 charges)
            var soloEscrow = new CoopEconomyEscrow(_catalog);
            var soloP1 = new MatchPlayerId(1);
            soloEscrow.RegisterPlayer(soloP1, startingSp: 500, isSoloMatch: true);
            var soloDomain = new CoopReviveDomain();
            soloDomain.RegisterPlayer(1);

            Assert.IsTrue(soloDomain.TryEnterDowned(1, soloEscrow, isSoloMatch: true, out bool soloWipe1));
            Assert.IsFalse(soloWipe1, "Solo player with 1 Self-Revive charge must NOT wipe on first down.");
            Assert.IsTrue(soloDomain.SetReviveHold(1, 1, true, soloEscrow, isSoloMatch: true));
            for (int i = 0; i < 40; i++)
                soloDomain.Tick(0.1f, soloEscrow, true, s => new CommandId(s, i + 1L), evts, out _);
            Assert.AreEqual(PlayerVitalState.Alive, soloEscrow.GetPlayer(soloP1).VitalState);
            Assert.AreEqual(0, soloEscrow.GetPlayer(soloP1).SelfReviveCharges);

            Assert.IsTrue(soloDomain.TryEnterDowned(1, soloEscrow, isSoloMatch: true, out bool soloWipe2));
            Assert.IsTrue(soloWipe2, "Solo player with 0 Self-Revive charges must wipe immediately on down.");
        }

        [Test]
        public void S028_REQ_INT_001_RevivePriorityStrictlyOverridesPowerUpBarricadeAndStation()
        {
            Span<InteractionCandidate> candidates = stackalloc InteractionCandidate[4];
            candidates[0] = new InteractionCandidate(10, InteractPriority.ArenaStation, 1.0f, 0.99f, true);
            candidates[1] = new InteractionCandidate(11, InteractPriority.Barricade, 1.0f, 0.99f, true);
            candidates[2] = new InteractionCandidate(12, InteractPriority.PowerUpOrb, 1.0f, 0.99f, true);
            candidates[3] = new InteractionCandidate(13, InteractPriority.ReviveTeammate, 2.4f, 0.80f, true, true, BalanceCatalog.ReviveInteractRangeMeters);

            InteractionSelectionResult result = InteractionPriorityArbitrator.SelectBest(candidates);
            Assert.IsTrue(result.HasSelection);
            Assert.AreEqual(InteractPriority.ReviveTeammate, result.TopPriorityTier);
            Assert.AreEqual(13, result.TopPriorityStationId);
            Assert.AreEqual(13, result.ActiveEStationId);
            Assert.AreEqual(0, result.ActiveFBarricadeStationId, "Revive must lock out Barricades & Stations.");
        }
    }
}
