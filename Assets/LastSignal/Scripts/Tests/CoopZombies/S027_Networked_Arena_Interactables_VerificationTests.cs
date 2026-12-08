using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S027_Networked_Arena_Interactables_VerificationTests
    {
        private const string ExpectedBalanceChecksum = "b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb";
        private BalanceCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _catalog = BalanceCatalog.CreateDefaultV2();
        }

        [Test]
        public void S027_BalanceCatalogChecksum_IsLocaleInvariant()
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
        public void S027_CoreInvariant_EnforcesRequirements()
        {
            var director = new WaveDirectorDomain(_catalog);
            director.StartMatch(playerCount: 4);
            Assert.LessOrEqual(WaveDirectorDomain.ComputeActiveCap(4), WaveDirectorDomain.MaxActiveCap,
                "Active zombie cap must never exceed 40 (531B snapshot & 2.5ms CPU contract).");

            Assert.AreEqual(TransactionStatus.Committed, TransactionStatus.Success);
            Assert.AreEqual(TransactionStatus.DuplicateIgnored, TransactionStatus.DuplicateCommand);
            Assert.AreEqual(16, CoopBarricadeSocketIndexMap.MaxTrackedBarricades);
            Assert.AreEqual(BalanceCatalog.ArenaTrapBossStunSeconds, 2.0f, 1e-4f);
        }

        [Test]
        public void S027_EscrowIdempotency_RejectsDuplicateCommand()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 500);
            var cmd = new CommandId(playerSlot: 1, sequence: 1027L);

            TransactionResult first = escrow.SpendSignalPoints(cmd, p1, costSp: 250);
            TransactionResult second = escrow.SpendSignalPoints(cmd, p1, costSp: 250);

            Assert.AreEqual(TransactionStatus.Success, first.Status);
            Assert.AreEqual(TransactionStatus.DuplicateCommand, second.Status,
                "Duplicate CommandId must never double-charge SP.");
            Assert.AreEqual(250, escrow.GetPlayer(p1).SignalPoints);
            Assert.IsTrue(escrow.ValidateZeroNegativeBalances());
        }

        [Test]
        public void S027_WP01_UnlockedZonesMask_RoundTripsCanonicalAndDynamicZones_Deterministically()
        {
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit("courtyard", out int b0));
            Assert.AreEqual(0, b0);
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit(" north_yard ", out int b1));
            Assert.AreEqual(1, b1);
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit("east_armory", out int b2));
            Assert.AreEqual(2, b2);
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit("west_bunker", out int b3));
            Assert.AreEqual(3, b3);
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit("power_substation", out int b4));
            Assert.AreEqual(4, b4);
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit("helipad", out int b5));
            Assert.AreEqual(5, b5);
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit("zone_6", out int b6));
            Assert.AreEqual(6, b6);
            Assert.IsTrue(CoopStationZoneMaskCodec.TryGetCanonicalBit("zone_31", out int b31));
            Assert.AreEqual(31, b31);

            Assert.IsFalse(CoopStationZoneMaskCodec.TryGetCanonicalBit((string)null, out _));
            Assert.IsFalse(CoopStationZoneMaskCodec.TryGetCanonicalBit("   ", out _));
            Assert.IsFalse(CoopStationZoneMaskCodec.TryGetCanonicalBit("Courtyard", out _));

            uint testMask = CoopStationZoneMaskCodec.SetZoneBit(0u, 1);
            testMask = CoopStationZoneMaskCodec.SetZoneBit(testMask, 6);
            Assert.IsTrue(CoopStationZoneMaskCodec.IsBitSet(testMask, 1));
            Assert.IsTrue(CoopStationZoneMaskCodec.IsBitSet(testMask, 6));
            testMask = CoopStationZoneMaskCodec.ClearZoneBit(testMask, 1);
            Assert.IsFalse(CoopStationZoneMaskCodec.IsBitSet(testMask, 1));
            Assert.IsFalse(CoopStationZoneMaskCodec.IsBitSet(testMask, -1));
            Assert.IsFalse(CoopStationZoneMaskCodec.IsBitSet(testMask, 32));

            var host = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            host.RegisterPlayer(p1, startingSp: 10000);

            var northYard = new ZoneId("north_yard");
            var powerSub = new ZoneId("power_substation");
            var customVault = new ZoneId("sublevel_vault");

            Assert.IsTrue(host.UnlockZoneDoor(new CommandId(1, 1L), p1, northYard, 1000).Succeeded);
            Assert.IsTrue(host.UnlockZoneDoor(new CommandId(1, 2L), p1, powerSub, 1250).Succeeded);
            Assert.IsTrue(host.UnlockZoneDoor(new CommandId(1, 3L), p1, customVault, 1500).Succeeded);

            uint capturedMask = host.CaptureUnlockedZonesMask();
            Assert.IsTrue(CoopStationZoneMaskCodec.IsBitSet(capturedMask, 1));
            Assert.IsTrue(CoopStationZoneMaskCodec.IsBitSet(capturedMask, 4));
            Assert.IsTrue(CoopStationZoneMaskCodec.IsBitSet(capturedMask, 6));
            Assert.IsFalse(CoopStationZoneMaskCodec.IsBitSet(capturedMask, 0));

            var client = new CoopEconomyEscrow(_catalog);
            Assert.AreEqual(6, client.RegisterOrResolveZoneBit(customVault));
            uint revBefore = client.LedgerRevision;
            Assert.IsTrue(client.ApplyAuthoritativeUnlockedZonesMask(capturedMask));
            Assert.AreEqual(revBefore + 1u, client.LedgerRevision);

            Assert.IsTrue(ContainsZone(client.UnlockedZones, northYard));
            Assert.IsTrue(ContainsZone(client.UnlockedZones, powerSub));
            Assert.IsTrue(ContainsZone(client.UnlockedZones, customVault));
            Assert.AreEqual(3, client.UnlockedZones.Count);

            // Idempotent re-apply must not mutate or bump revision
            Assert.IsFalse(client.ApplyAuthoritativeUnlockedZonesMask(capturedMask));
            Assert.AreEqual(revBefore + 1u, client.LedgerRevision);

            // Unregistered custom bit falls back deterministically to zone_6
            var fallbackClient = new CoopEconomyEscrow(_catalog);
            Assert.IsTrue(fallbackClient.ApplyAuthoritativeUnlockedZonesMask(capturedMask));
            Assert.IsTrue(ContainsZone(fallbackClient.UnlockedZones, new ZoneId("zone_6")));
        }

        [Test]
        public void S027_WP02_BarricadePlankStateSnapshot_Packs0To6PlanksAcross16Windows_AndAppliesAuthoritatively()
        {
            Assert.IsTrue(CoopBarricadeSocketIndexMap.TryGetCanonicalIndex(new SocketId("win_01"), out int idx0));
            Assert.AreEqual(0, idx0);
            Assert.IsTrue(CoopBarricadeSocketIndexMap.TryGetCanonicalIndex(new SocketId("win_16"), out int idx15));
            Assert.AreEqual(15, idx15);
            Assert.IsFalse(CoopBarricadeSocketIndexMap.TryGetCanonicalIndex(new SocketId("win_17"), out _));
            Assert.IsFalse(CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(16, out _));

            ulong packedTest = CoopBarricadeStateSnapshot.PackPlanks(0UL, 0, 99);
            packedTest = CoopBarricadeStateSnapshot.PackPlanks(packedTest, 15, -5);
            Assert.AreEqual(BalanceCatalog.MaxBarricadePlanks, CoopBarricadeStateSnapshot.UnpackPlanks(packedTest, 0));
            Assert.AreEqual(0, CoopBarricadeStateSnapshot.UnpackPlanks(packedTest, 15));
            Assert.AreEqual(0, CoopBarricadeStateSnapshot.UnpackPlanks(packedTest, -1));
            Assert.AreEqual(0, CoopBarricadeStateSnapshot.UnpackPlanks(packedTest, 16));

            var host = new CoopEconomyEscrow(_catalog);
            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                Assert.IsTrue(CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(i, out SocketId sock));
                host.RegisterBarricade(sock, i % (BalanceCatalog.MaxBarricadePlanks + 1));
            }

            uint revBeforeDamage = host.LedgerRevision;
            Assert.IsTrue(host.DamageBarricade(new SocketId("win_07"))); // 6 -> 5
            Assert.AreEqual(revBeforeDamage + 1u, host.LedgerRevision);
            Assert.AreEqual(5, host.GetBarricadePlanks(new SocketId("win_07")));

            CoopBarricadeStateSnapshot snap = host.CaptureBarricadeStateSnapshot();
            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                Assert.IsTrue(snap.IsRegistered(i));
                Assert.IsTrue(CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(i, out SocketId sock));
                Assert.AreEqual(host.GetBarricadePlanks(sock), snap.GetPlanks(i));
            }

            var client = new CoopEconomyEscrow(_catalog);
            Assert.IsTrue(client.ApplyAuthoritativeBarricadeStateSnapshot(in snap));
            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                Assert.IsTrue(CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(i, out SocketId sock));
                Assert.AreEqual(host.GetBarricadePlanks(sock), client.GetBarricadePlanks(sock));
            }

            uint clientRevAfterFirst = client.LedgerRevision;
            Assert.IsFalse(client.ApplyAuthoritativeBarricadeStateSnapshot(in snap));
            Assert.AreEqual(clientRevAfterFirst, client.LedgerRevision);

            Assert.IsTrue(client.SetAuthoritativeBarricadePlanks(new SocketId("win_01"), 99));
            Assert.AreEqual(BalanceCatalog.MaxBarricadePlanks, client.GetBarricadePlanks(new SocketId("win_01")));
            Assert.IsFalse(client.SetAuthoritativeBarricadePlanks(new SocketId("win_01"), 6));

            client.ResetBarricadesToMax();
            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                Assert.IsTrue(CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(i, out SocketId sock));
                Assert.AreEqual(BalanceCatalog.MaxBarricadePlanks, client.GetBarricadePlanks(sock));
            }

            // Reset() must preserve _barricadePlanks registration
            host.Reset();
            Assert.AreEqual(5, host.GetBarricadePlanks(new SocketId("win_07")));
        }

        [Test]
        public void S027_WP03_SupplyBoxStateMachine_ReplicatesAll4States_AndDisconnectUnlocksLockedRoller()
        {
            var hostEscrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            var p2 = new MatchPlayerId(2);
            hostEscrow.RegisterPlayer(p1, startingSp: 20000);
            hostEscrow.RegisterPlayer(p2, startingSp: 20000);

            var p1Loadout = new CoopWeaponLoadout(_catalog);
            var hostBox = new CoopSupplyBoxService(_catalog, hostEscrow, seed: 2027);
            hostBox.ConfigureAnchors(totalAnchorCount: 3, initialAnchorIndex: 0);

            var clientEscrow = new CoopEconomyEscrow(_catalog);
            var clientBox = new CoopSupplyBoxService(_catalog, clientEscrow, seed: 1);

            // 1. Idle
            CoopSupplyBoxReplicatedState idleSnap = hostBox.CaptureReplicatedState(1u);
            Assert.AreEqual(SupplyBoxState.Idle, idleSnap.State);
            Assert.IsFalse(idleSnap.HasLockedRoller);
            Assert.IsFalse(idleSnap.HasPendingWeapon);

            // 2. Rolling
            SupplyBoxBeginRollResult roll1 = hostBox.TryBeginRoll(new CommandId(1, 1L), p1, p1Loadout, unlockedAnchorCount: 3);
            Assert.IsTrue(roll1.Succeeded);
            Assert.AreEqual(SupplyBoxState.Rolling, hostBox.State);
            Assert.AreEqual(SupplyBoxTransitionEvent.RollStarted, hostBox.LastTransitionEvent);

            CoopSupplyBoxReplicatedState rollingSnap = hostBox.CaptureReplicatedState(2u);
            Assert.IsTrue(clientBox.ApplyAuthoritativeState(in rollingSnap));
            Assert.AreEqual(SupplyBoxState.Rolling, clientBox.State);
            Assert.IsTrue(clientBox.HasLockedRoller);
            Assert.AreEqual(p1, clientBox.LockedRollerId);
            Assert.AreEqual(hostBox.PendingWeapon, clientBox.PendingWeapon);
            Assert.AreEqual(SupplyBoxTransitionEvent.RollStarted, clientBox.LastTransitionEvent);

            float beforeVisualTick = clientBox.StateRemainingSeconds;
            clientBox.TickClientVisualCountdown(1.0f);
            Assert.AreEqual(Math.Max(0f, beforeVisualTick - 1.0f), clientBox.StateRemainingSeconds, 1e-3f);

            // 3. Claimable
            hostBox.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.1f, out SupplyBoxTickEvent tickEv);
            Assert.AreEqual(SupplyBoxTickEvent.BecameClaimable, tickEv);
            Assert.AreEqual(SupplyBoxState.Claimable, hostBox.State);
            Assert.AreEqual(SupplyBoxTransitionEvent.BecameClaimable, hostBox.LastTransitionEvent);

            CoopSupplyBoxReplicatedState claimableSnap = hostBox.CaptureReplicatedState(3u);
            Assert.IsTrue(clientBox.ApplyAuthoritativeState(in claimableSnap));
            Assert.AreEqual(SupplyBoxState.Claimable, clientBox.State);

            // Disconnect unlocks locked roller immediately
            Assert.IsFalse(hostBox.TryReleaseRollerLockOnDisconnect(p2));
            Assert.IsTrue(hostBox.TryReleaseRollerLockOnDisconnect(p1));
            Assert.AreEqual(SupplyBoxState.Idle, hostBox.State);
            Assert.IsFalse(hostBox.HasLockedRoller);
            Assert.IsNull(hostBox.PendingWeapon);
            Assert.AreEqual(0f, hostBox.StateRemainingSeconds);
            Assert.AreEqual(SupplyBoxTransitionEvent.RollerDisconnectedUnlock, hostBox.LastTransitionEvent);

            CoopSupplyBoxReplicatedState unlockSnap = hostBox.CaptureReplicatedState(4u);
            Assert.IsTrue(clientBox.ApplyAuthoritativeState(in unlockSnap));
            Assert.AreEqual(SupplyBoxState.Idle, clientBox.State);
            Assert.IsFalse(clientBox.HasLockedRoller);
            Assert.AreEqual(SupplyBoxTransitionEvent.RollerDisconnectedUnlock, clientBox.LastTransitionEvent);

            // 4. Relocating (advance uses until RelocateThreshold is reached)
            bool relocated = false;
            long seq = 10L;
            for (int attempt = 0; attempt < BalanceCatalog.SupplyBoxRelocateMaxUses + 2; attempt++)
            {
                SupplyBoxBeginRollResult res = hostBox.TryBeginRoll(
                    new CommandId(2, seq++),
                    p2,
                    new CoopWeaponLoadout(_catalog),
                    unlockedAnchorCount: 3);
                Assert.IsTrue(res.Succeeded);
                if (res.TriggeredRelocation)
                {
                    relocated = true;
                    break;
                }

                hostBox.Tick(BalanceCatalog.SupplyBoxCycleDurationSeconds + 0.1f, out _);
                Assert.IsTrue(hostBox.TryClaim(p2, new CoopWeaponLoadout(_catalog), out _));
                Assert.AreEqual(SupplyBoxTransitionEvent.Claimed, hostBox.LastTransitionEvent);
            }

            Assert.IsTrue(relocated, "SupplyBox must enter Relocating once RelocateThreshold is reached.");
            Assert.AreEqual(SupplyBoxState.Relocating, hostBox.State);
            Assert.AreEqual(SupplyBoxTransitionEvent.RelocationStarted, hostBox.LastTransitionEvent);

            CoopSupplyBoxReplicatedState relocatingSnap = hostBox.CaptureReplicatedState(5u);
            Assert.IsTrue(clientBox.ApplyAuthoritativeState(in relocatingSnap));
            Assert.AreEqual(SupplyBoxState.Relocating, clientBox.State);

            int[] unlockedAnchors = new int[] { 0, 1, 2 };
            hostBox.Tick(BalanceCatalog.SupplyBoxRelocateTransitSeconds + 0.1f, unlockedAnchors, out SupplyBoxTickEvent relocDone);
            Assert.AreEqual(SupplyBoxTickEvent.RelocationCompleted, relocDone);
            Assert.AreEqual(SupplyBoxState.Idle, hostBox.State);
            Assert.AreNotEqual(0, hostBox.ActiveAnchorIndex);
            Assert.AreEqual(SupplyBoxTransitionEvent.RelocationCompleted, hostBox.LastTransitionEvent);

            CoopSupplyBoxReplicatedState relocatedSnap = hostBox.CaptureReplicatedState(6u);
            Assert.IsTrue(clientBox.ApplyAuthoritativeState(in relocatedSnap));
            Assert.AreEqual(hostBox.ActiveAnchorIndex, clientBox.ActiveAnchorIndex);
            Assert.AreEqual(SupplyBoxState.Idle, clientBox.State);
        }

        [Test]
        public void S027_WP04_PlayerLoadoutUpgradeSnapshot_RoundTripsTwoSlots_Perks_Overclock_AndAmmoMods()
        {
            var escrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            PlayerMatchLedger ledger = escrow.RegisterPlayer(p1, startingSp: 25000);
            escrow.GrantSalvage(p1, 5000);
            Assert.IsTrue(escrow.ActivatePowerGrid(new CommandId(1, 1L), p1).Succeeded);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 2L), p1, PerkType.VanguardRig).Succeeded);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 3L), p1, PerkType.QuickHands).Succeeded);
            Assert.IsTrue(escrow.PurchasePerk(new CommandId(1, 4L), p1, PerkType.DeadEye).Succeeded);

            var hostLoadout = new CoopWeaponLoadout(_catalog);
            hostLoadout.SetActiveOverclockTier(OverclockTier.Tier2);
            hostLoadout.SetActiveAmmoMod(AmmoModType.Incendiary);

            WeaponSpec carbine = _catalog.Weapons[new WeaponId("wpn_ar556_carbine")];
            hostLoadout.EquipOrBuyWeapon(carbine, out int slot1Index);
            Assert.AreEqual(1, slot1Index);
            hostLoadout.SetActiveOverclockTier(OverclockTier.Tier1);
            hostLoadout.SetActiveAmmoMod(AmmoModType.CryoSlow);

            CoopPlayerLoadoutUpgradeSnapshot snap = hostLoadout.CaptureUpgradeSnapshot(playerSlot: 1, ledger: ledger);
            Assert.AreEqual(1, snap.PlayerSlot);
            Assert.AreEqual(1, snap.ActiveSlotIndex);
            Assert.AreEqual(CoopWeaponIndexMap.ToByte(CoopWeaponLoadout.StarterWeaponId), snap.Slot0WeaponIndex);
            Assert.AreEqual((byte)OverclockTier.Tier2, snap.Slot0OverclockTier);
            Assert.AreEqual((byte)AmmoModType.Incendiary, snap.Slot0AmmoMod);
            Assert.AreEqual(CoopWeaponIndexMap.ToByte(carbine.Id), snap.Slot1WeaponIndex);
            Assert.AreEqual((byte)OverclockTier.Tier1, snap.Slot1OverclockTier);
            Assert.AreEqual((byte)AmmoModType.CryoSlow, snap.Slot1AmmoMod);
            Assert.IsTrue(snap.HasPerk(PerkType.VanguardRig));
            Assert.IsTrue(snap.HasPerk(PerkType.QuickHands));
            Assert.IsTrue(snap.HasPerk(PerkType.DeadEye));
            Assert.IsFalse(snap.HasPerk(PerkType.FieldMedic));

            var clientLoadout = new CoopWeaponLoadout(_catalog);
            Assert.IsTrue(clientLoadout.ApplyAuthoritativeUpgradeSnapshot(in snap, _catalog));
            Assert.AreEqual(1, clientLoadout.ActiveSlotIndex);
            Assert.AreEqual(CoopWeaponLoadout.StarterWeaponId, clientLoadout.GetSlot(0).Spec.Id);
            Assert.AreEqual(OverclockTier.Tier2, clientLoadout.GetSlot(0).OverclockTier);
            Assert.AreEqual(AmmoModType.Incendiary, clientLoadout.GetSlot(0).AmmoMod);
            Assert.AreEqual(carbine.Id, clientLoadout.GetSlot(1).Spec.Id);
            Assert.AreEqual(OverclockTier.Tier1, clientLoadout.GetSlot(1).OverclockTier);
            Assert.AreEqual(AmmoModType.CryoSlow, clientLoadout.GetSlot(1).AmmoMod);

            // Firing rounds must NOT be wiped by idempotent snapshot re-apply
            int magBeforeShot = clientLoadout.ActiveSlot.AmmoInMag;
            Assert.IsTrue(clientLoadout.TryConsumeRound());
            Assert.AreEqual(magBeforeShot - 1, clientLoadout.ActiveSlot.AmmoInMag);
            Assert.IsFalse(clientLoadout.ApplyAuthoritativeUpgradeSnapshot(in snap, _catalog));
            Assert.AreEqual(magBeforeShot - 1, clientLoadout.ActiveSlot.AmmoInMag);
        }

        [Test]
        public void S027_WP05_ArenaTrapDamageRules_IsStrictlyFriendlyFireSafeForPlayers_KillsStandardZombies_AndStunsBoss()
        {
            var trapEntry = new CoopArenaTrapReplicatedEntry(
                trapIndex: 0,
                phase: CoopArenaTrapPhase.Active,
                remainingCentiseconds: 1800,
                activatorSlot: 1,
                flags: CoopArenaTrapReplicatedEntry.FlagPowerSurgeFree);
            Assert.IsTrue(trapEntry.IsPowerSurgeFree);
            Assert.AreEqual(18.0f, trapEntry.RemainingSeconds, 1e-4f);

            int playerDmg = CoopArenaTrapDamageRules.EvaluateHazardDamage(
                targetIsPlayer: true,
                ZombieArchetype.Shambler,
                zombieCurrentHealth: 100f,
                bossOnCooldown: false,
                out bool playerBossStagger,
                out float playerStaggerSec);
            Assert.AreEqual(0, playerDmg);
            Assert.IsFalse(playerBossStagger);
            Assert.AreEqual(0f, playerStaggerSec);

            ZombieArchetype[] standardArchetypes = new ZombieArchetype[]
            {
                ZombieArchetype.Shambler,
                ZombieArchetype.Runner,
                ZombieArchetype.Howler,
                ZombieArchetype.ArmoredRiot,
                ZombieArchetype.Stalker
            };
            for (int i = 0; i < standardArchetypes.Length; i++)
            {
                float hp = 240.5f + i * 50f;
                int dmg = CoopArenaTrapDamageRules.EvaluateHazardDamage(
                    targetIsPlayer: false,
                    standardArchetypes[i],
                    zombieCurrentHealth: hp,
                    bossOnCooldown: false,
                    out bool stagger,
                    out float staggerSec);
                Assert.GreaterOrEqual(dmg, (int)Math.Ceiling(hp));
                Assert.IsFalse(stagger);
                Assert.AreEqual(0f, staggerSec);
            }

            int bossDmg = CoopArenaTrapDamageRules.EvaluateHazardDamage(
                targetIsPlayer: false,
                ZombieArchetype.SignalHusk,
                zombieCurrentHealth: 4000f,
                bossOnCooldown: false,
                out bool bossStagger,
                out float bossStaggerSec);
            Assert.AreEqual(CoopArenaTrapDamageRules.BossHitDamage, bossDmg);
            Assert.IsTrue(bossStagger);
            Assert.AreEqual(BalanceCatalog.ArenaTrapBossStunSeconds, bossStaggerSec, 1e-4f);

            int bossCooldownDmg = CoopArenaTrapDamageRules.EvaluateHazardDamage(
                targetIsPlayer: false,
                ZombieArchetype.SignalHusk,
                zombieCurrentHealth: 3820f,
                bossOnCooldown: true,
                out bool bossCooldownStagger,
                out float bossCooldownStaggerSec);
            Assert.AreEqual(0, bossCooldownDmg);
            Assert.IsFalse(bossCooldownStagger);
            Assert.AreEqual(0f, bossCooldownStaggerSec);
        }

        [Test]
        public void S027_WP06_Wave2LateJoiner_ApprovalAndFullStationSnapshot_MatchesHostExactState()
        {
            string checksum = _catalog.ComputeChecksum().Hex;
            var approval = new CoopConnectionApprovalEvaluator(checksum);

            byte[] hostPayload = CoopConnectionApprovalCodec.Encode(new CoopConnectionApprovalPayload(
                CoopConnectionApprovalCodec.CurrentProtocolVersion,
                CoopConnectionApprovalCodec.DefaultBuildTag,
                checksum,
                "HostPlayer"));
            CoopConnectionApprovalDecision hostDecision = approval.Evaluate(
                clientId: 0UL,
                rawPayload: hostPayload,
                currentWave: 1,
                isHostLocalClient: true);
            Assert.IsTrue(hostDecision.Approved);
            Assert.AreEqual(1, hostDecision.AssignedSlot);

            // Host progresses station state through Wave 1 -> Wave 2
            var hostEscrow = new CoopEconomyEscrow(_catalog);
            var p1 = new MatchPlayerId(1);
            PlayerMatchLedger hostP1Ledger = hostEscrow.RegisterPlayer(p1, startingSp: 20000, isSoloMatch: false);
            hostEscrow.GrantSalvage(p1, 2000);
            hostEscrow.RegisterBarricade(new SocketId("win_01"), 6);
            hostEscrow.RegisterBarricade(new SocketId("win_04"), 6);
            Assert.IsTrue(hostEscrow.DamageBarricade(new SocketId("win_01")));
            Assert.IsTrue(hostEscrow.DamageBarricade(new SocketId("win_04")));
            Assert.IsTrue(hostEscrow.DamageBarricade(new SocketId("win_04")));

            Assert.IsTrue(hostEscrow.ActivatePowerGrid(new CommandId(1, 1L), p1).Succeeded);
            Assert.IsTrue(hostEscrow.UnlockZoneDoor(new CommandId(1, 2L), p1, new ZoneId("north_yard"), 1000).Succeeded);
            Assert.IsTrue(hostEscrow.UnlockZoneDoor(new CommandId(1, 3L), p1, new ZoneId("east_armory"), 1250).Succeeded);
            Assert.IsTrue(hostEscrow.PurchasePerk(new CommandId(1, 4L), p1, PerkType.VanguardRig).Succeeded);

            var hostP1Loadout = new CoopWeaponLoadout(_catalog);
            hostP1Loadout.EquipOrBuyWeapon(_catalog.Weapons[new WeaponId("wpn_m870_pump")], out _);
            hostP1Loadout.SetActiveOverclockTier(OverclockTier.Tier1);
            hostP1Loadout.SetActiveAmmoMod(AmmoModType.ArcChain);

            var hostBox = new CoopSupplyBoxService(_catalog, hostEscrow, seed: 777);
            hostBox.ConfigureAnchors(totalAnchorCount: 3, initialAnchorIndex: 1);
            Assert.IsTrue(hostBox.TryBeginRoll(new CommandId(1, 5L), p1, hostP1Loadout, unlockedAnchorCount: 3).Succeeded);

            // Wave 2 late joiner connects
            byte[] joinerPayload = CoopConnectionApprovalCodec.Encode(new CoopConnectionApprovalPayload(
                CoopConnectionApprovalCodec.CurrentProtocolVersion,
                CoopConnectionApprovalCodec.DefaultBuildTag,
                checksum,
                "LateJoiner"));
            CoopConnectionApprovalDecision joinerDecision = approval.Evaluate(
                clientId: 42UL,
                rawPayload: joinerPayload,
                currentWave: 2,
                isHostLocalClient: false);
            Assert.IsTrue(joinerDecision.Approved);
            Assert.AreEqual(2, joinerDecision.AssignedSlot);

            var p2 = new MatchPlayerId(joinerDecision.AssignedSlot);
            hostEscrow.RegisterPlayer(p2, startingSp: 500, isSoloMatch: false);

            // Capture full station snapshot
            CoopReplicatedPlayerLedger[] ledgers = new CoopReplicatedPlayerLedger[4];
            int ledgerCount = hostEscrow.CaptureAllPlayerLedgerSnapshots(ledgers);
            Assert.AreEqual(2, ledgerCount);
            uint zonesMask = hostEscrow.CaptureUnlockedZonesMask();
            CoopBarricadeStateSnapshot barricades = hostEscrow.CaptureBarricadeStateSnapshot();
            CoopSupplyBoxReplicatedState boxState = hostBox.CaptureReplicatedState(hostEscrow.LedgerRevision);
            CoopPlayerLoadoutUpgradeSnapshot p1LoadoutSnap = hostP1Loadout.CaptureUpgradeSnapshot(1, hostP1Ledger);

            // Apply on Wave 2 late joiner client
            var clientEscrow = new CoopEconomyEscrow(_catalog);
            for (int i = 0; i < ledgerCount; i++)
                Assert.IsTrue(clientEscrow.ApplyAuthoritativeLedgerSnapshot(in ledgers[i], force: true));
            Assert.IsTrue(clientEscrow.ApplyAuthoritativeUnlockedZonesMask(zonesMask));
            Assert.IsTrue(clientEscrow.ApplyAuthoritativeBarricadeStateSnapshot(in barricades));

            var clientBox = new CoopSupplyBoxService(_catalog, clientEscrow, seed: 1);
            Assert.IsTrue(clientBox.ApplyAuthoritativeState(in boxState));

            var clientP1Loadout = new CoopWeaponLoadout(_catalog);
            Assert.IsTrue(clientP1Loadout.ApplyAuthoritativeUpgradeSnapshot(in p1LoadoutSnap, _catalog));

            // Verify exact host parity
            Assert.IsTrue(clientEscrow.PowerGridOnline);
            Assert.IsTrue(ContainsZone(clientEscrow.UnlockedZones, new ZoneId("north_yard")));
            Assert.IsTrue(ContainsZone(clientEscrow.UnlockedZones, new ZoneId("east_armory")));
            Assert.AreEqual(2, clientEscrow.UnlockedZones.Count);
            Assert.AreEqual(5, clientEscrow.GetBarricadePlanks(new SocketId("win_01")));
            Assert.AreEqual(4, clientEscrow.GetBarricadePlanks(new SocketId("win_04")));
            Assert.IsTrue(clientEscrow.GetPlayer(p1).HasPerk(PerkType.VanguardRig));
            Assert.AreEqual(500, clientEscrow.GetPlayer(p2).SignalPoints);

            Assert.AreEqual(hostBox.State, clientBox.State);
            Assert.AreEqual(hostBox.ActiveAnchorIndex, clientBox.ActiveAnchorIndex);
            Assert.AreEqual(hostBox.LockedRollerId, clientBox.LockedRollerId);
            Assert.AreEqual(hostBox.PendingWeapon, clientBox.PendingWeapon);

            Assert.AreEqual(1, clientP1Loadout.ActiveSlotIndex);
            Assert.AreEqual(new WeaponId("wpn_m870_pump"), clientP1Loadout.GetSlot(1).Spec.Id);
            Assert.AreEqual(OverclockTier.Tier1, clientP1Loadout.GetSlot(1).OverclockTier);
            Assert.AreEqual(AmmoModType.ArcChain, clientP1Loadout.GetSlot(1).AmmoMod);
        }

        private static bool ContainsZone(IReadOnlyCollection<ZoneId> zones, ZoneId target)
        {
            foreach (ZoneId zone in zones)
            {
                if (zone == target)
                    return true;
            }
            return false;
        }
    }
}
