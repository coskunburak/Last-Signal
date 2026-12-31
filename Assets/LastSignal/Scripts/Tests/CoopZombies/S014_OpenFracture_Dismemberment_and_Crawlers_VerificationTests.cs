using System.Collections.Generic;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class S014_OpenFracture_Dismemberment_and_Crawlers_VerificationTests
    {
        private sealed class DummySeveredLimb
        {
            public readonly int Slot;
            public bool Visible;

            public DummySeveredLimb(int slot)
            {
                Slot = slot;
            }
        }

        [Test]
        public void S014_BalanceCatalogChecksum_IsLocaleInvariant()
        {
            CultureInfo origCulture = CultureInfo.CurrentCulture;
            CultureInfo origUiCulture = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
                CatalogChecksum trChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                CatalogChecksum enChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                Assert.That(trChecksum, Is.EqualTo(enChecksum));
                Assert.That(trChecksum.Hex, Is.Not.Null);
                Assert.That(trChecksum.Hex.Length, Is.EqualTo(64));
            }
            finally
            {
                CultureInfo.CurrentCulture = origCulture;
                CultureInfo.CurrentUICulture = origUiCulture;
            }
        }

        [Test]
        public void S014_DismemberFlags_And12ByteSnapshotCodec_RoundTripAllLimbBits()
        {
            Assert.That(DismemberFlags.None, Is.EqualTo((byte)0));
            Assert.That(DismemberFlags.Head, Is.EqualTo((byte)(1 << 0)));
            Assert.That(DismemberFlags.LArm, Is.EqualTo((byte)(1 << 1)));
            Assert.That(DismemberFlags.RArm, Is.EqualTo((byte)(1 << 2)));
            Assert.That(DismemberFlags.LLeg, Is.EqualTo((byte)(1 << 3)));
            Assert.That(DismemberFlags.RLeg, Is.EqualTo((byte)(1 << 4)));
            Assert.That(DismemberFlags.AllArms, Is.EqualTo((byte)(DismemberFlags.LArm | DismemberFlags.RArm)));
            Assert.That(DismemberFlags.AllLegs, Is.EqualTo((byte)(DismemberFlags.LLeg | DismemberFlags.RLeg)));
            Assert.That(DismemberFlags.ValidMask, Is.EqualTo((byte)0x1F));

            byte mask = (byte)(DismemberFlags.Head | DismemberFlags.LArm | DismemberFlags.RLeg);
            Assert.That(DismemberFlags.HasFlag(mask, DismemberFlags.None), Is.False);
            Assert.That(DismemberFlags.HasFlag(mask, DismemberFlags.Head), Is.True);
            Assert.That(DismemberFlags.HasHead(mask), Is.True);
            Assert.That(DismemberFlags.HasAnyArm(mask), Is.True);
            Assert.That(DismemberFlags.HasBothArms(mask), Is.False);
            Assert.That(DismemberFlags.HasBothArms((byte)(mask | DismemberFlags.RArm)), Is.True);
            Assert.That(DismemberFlags.HasAnyLeg(mask), Is.True);
            Assert.That(DismemberFlags.CountSeveredLimbs(mask), Is.EqualTo(3));
            Assert.That(DismemberFlags.CountSeveredLimbs((byte)(DismemberFlags.ValidMask | 0xE0)), Is.EqualTo(5));

            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.Head), Is.EqualTo(DismemberFlags.Head));
            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.LeftArm), Is.EqualTo(DismemberFlags.LArm));
            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.RightArm), Is.EqualTo(DismemberFlags.RArm));
            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.LeftLeg), Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.RightLeg), Is.EqualTo(DismemberFlags.RLeg));
            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.Torso), Is.EqualTo(DismemberFlags.None));
            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.BossNodule), Is.EqualTo(DismemberFlags.None));
            Assert.That(DismemberFlags.FromHitZone(HitZoneKind.ArmorVest), Is.EqualTo(DismemberFlags.None));

            var players = new List<PlayerSnapshotState>
            {
                new PlayerSnapshotState(1, 2f, 0f, -3f, 90f, 0f, 0, 0, false)
            };
            var zombies = new List<ZombieReplicationState>
            {
                new ZombieReplicationState(101, ZombieArchetype.Runner, 5f, 0f, 8f, 45f, ZombieAnimState.Crawl, mask, 128),
                new ZombieReplicationState(102, ZombieArchetype.Shambler, -4f, 0f, 6f, 180f, ZombieAnimState.Dead, DismemberFlags.ValidMask, 0)
            };

            byte[] buffer = new byte[7 + CoopSnapshotCodec.MaxPlayers * 11 + CoopSnapshotCodec.MaxZombies * 12];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(77, players, zombies, buffer, out int bytesWritten);
            Assert.That(bytesWritten, Is.EqualTo(7 + 11 + 2 * 12));

            var outPlayers = new List<PlayerSnapshotState>();
            var outZombies = new List<ZombieReplicationState>();
            bool decoded = CoopSnapshotCodec.TryDecodeSnapshotWithHealth(buffer, bytesWritten, out int tick, outPlayers, outZombies);
            Assert.That(decoded, Is.True);
            Assert.That(tick, Is.EqualTo(77));
            Assert.That(outZombies.Count, Is.EqualTo(2));
            Assert.That(outZombies[0].DismemberMask, Is.EqualTo(mask));
            Assert.That(outZombies[0].AnimState, Is.EqualTo(ZombieAnimState.Crawl));
            Assert.That(outZombies[1].DismemberMask, Is.EqualTo(DismemberFlags.ValidMask));
        }

        [Test]
        public void S014_BalanceConstants_AndZoneMultipliers_MatchSpec()
        {
            Assert.That(BalanceCatalog.ArmDamageMultiplier, Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(BalanceCatalog.LegDamageMultiplier, Is.EqualTo(0.80f).Within(0.0001f));
            Assert.That(BalanceCatalog.ArmSeverThresholdRatio, Is.EqualTo(0.40f).Within(0.0001f));
            Assert.That(BalanceCatalog.LegSeverThresholdRatio, Is.EqualTo(0.45f).Within(0.0001f));
            Assert.That(BalanceCatalog.ArmSeverMeleeReachMultiplier, Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(BalanceCatalog.CrawlerMoveSpeedMps, Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(BalanceCatalog.HeadPopCritBonusSp, Is.EqualTo(40));
            Assert.That(BalanceCatalog.SeveredLimbLifetimeSeconds, Is.EqualTo(12.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.BossNoduleSeverThresholdRatio, Is.EqualTo(0.30f).Within(0.0001f));
            Assert.That(BalanceCatalog.BossNoduleStaggerSeconds, Is.EqualTo(2.0f).Within(0.0001f));
            Assert.That(BalanceCatalog.HeadshotKillSpReward, Is.EqualTo(100));
            Assert.That(BalanceCatalog.VfxSeveredLimbPoolCap, Is.EqualTo(24));

            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.LeftArm, false), Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.RightArm, false), Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.LeftLeg, false), Is.EqualTo(0.80f).Within(0.0001f));
            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.RightLeg, false), Is.EqualTo(0.80f).Within(0.0001f));
            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.BossNodule, false), Is.EqualTo(3.00f).Within(0.0001f));
            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.Torso, true), Is.EqualTo(0.40f).Within(0.0001f));
            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.Torso, false), Is.EqualTo(1.00f).Within(0.0001f));
            Assert.That(CoopDismembermentState.GetZoneDamageMultiplier(HitZoneKind.Head, false), Is.EqualTo(1.00f).Within(0.0001f));
        }

        [Test]
        public void S014_LegSeverAt45Percent_ConvertsToCrawlerAt085Mps_AndHalvesOnCryo()
        {
            var state = new CoopDismembermentState(ZombieArchetype.Runner, 200f);

            // Below 45% threshold (88 / 200 = 44%) -> no sever, no crawler
            DismemberHitOutcome hit1 = state.ApplyHit(HitZoneKind.LeftLeg, 88f);
            Assert.That(hit1.LimbSevered, Is.False);
            Assert.That(hit1.ConvertedToCrawler, Is.False);
            Assert.That(hit1.IsCrawler, Is.False);
            Assert.That(hit1.FeedbackTier, Is.EqualTo(HitFeedbackTier.Body));
            Assert.That(state.GetEffectiveMoveSpeed(5.8f, isCryoSlowed: false), Is.EqualTo(5.8f).Within(0.0001f));

            // Crosses 45% threshold (90 / 200) while alive -> LLeg severed, converted to Crawler at 0.85 m/s
            DismemberHitOutcome hit2 = state.ApplyHit(HitZoneKind.LeftLeg, 2f);
            Assert.That(hit2.Killed, Is.False);
            Assert.That(hit2.LimbSevered, Is.True);
            Assert.That(hit2.NewlySeveredFlag, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(hit2.ConvertedToCrawler, Is.True);
            Assert.That(hit2.IsCrawler, Is.True);
            Assert.That(hit2.FeedbackTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));
            Assert.That(state.LeftLegDamage, Is.EqualTo(90f).Within(0.0001f));
            Assert.That(state.GetEffectiveMoveSpeed(5.8f, isCryoSlowed: false), Is.EqualTo(0.85f).Within(0.0001f));
            Assert.That(state.GetEffectiveMoveSpeed(5.8f, isCryoSlowed: true), Is.EqualTo(0.425f).Within(0.0001f));

            // Severing second leg while already a crawler does not re-trigger ConvertedToCrawler
            DismemberHitOutcome hit3 = state.ApplyHit(HitZoneKind.RightLeg, 90f);
            Assert.That(hit3.Killed, Is.False);
            Assert.That(hit3.LimbSevered, Is.True);
            Assert.That(hit3.NewlySeveredFlag, Is.EqualTo(DismemberFlags.RLeg));
            Assert.That(hit3.ConvertedToCrawler, Is.False);
            Assert.That(hit3.IsCrawler, Is.True);
            Assert.That(state.DismemberMask, Is.EqualTo(DismemberFlags.AllLegs));
        }

        [Test]
        public void S014_FivePercentHpLegKill_SurvivesAtOneHpFloor_UntilBrainDestruction()
        {
            // Case A: Non-brain leg hit when zombie is at 5% HP clamps at 1 HP and keeps zombie alive (Brain-Death Only)
            var stateSmall = new CoopDismembermentState(ZombieArchetype.Shambler, 100f);
            stateSmall.ApplyHit(HitZoneKind.Torso, 95f);
            Assert.That(stateSmall.CurrentHealth, Is.EqualTo(5f).Within(0.0001f));

            DismemberHitOutcome smallLeg = stateSmall.ApplyHit(HitZoneKind.LeftLeg, 5f);
            Assert.That(smallLeg.Killed, Is.False);
            Assert.That(smallLeg.RemainingHealth, Is.EqualTo(CoopDismembermentState.MinNonBrainSurvivalHealth).Within(0.0001f));
            Assert.That(smallLeg.ConvertedToCrawler, Is.False);
            Assert.That(stateSmall.IsDead, Is.False);
            Assert.That(stateSmall.GetEffectiveMoveSpeed(1.8f, false), Is.GreaterThan(0f));

            // Subsequent headshot destroys the brain and kills cleanly
            DismemberHitOutcome headFinish = stateSmall.ApplyHit(HitZoneKind.Head, 5f);
            Assert.That(headFinish.Killed, Is.True);
            Assert.That(headFinish.HeadPopped, Is.True);
            Assert.That(stateSmall.IsDead, Is.True);
            Assert.That(stateSmall.IsCrawler, Is.False);
            Assert.That(stateSmall.GetEffectiveMoveSpeed(1.8f, false), Is.EqualTo(0f));

            // Case B: Overkill leg hit >= 45% threshold on 5%-HP zombie severs leg into living Crawler at 1 HP
            var stateCrawler = new CoopDismembermentState(ZombieArchetype.Shambler, 100f);
            stateCrawler.ApplyHit(HitZoneKind.Torso, 95f);

            DismemberHitOutcome legSever = stateCrawler.ApplyHit(HitZoneKind.RightLeg, 50f);
            Assert.That(legSever.Killed, Is.False);
            Assert.That(legSever.NewlySeveredFlag, Is.EqualTo(DismemberFlags.RLeg));
            Assert.That(legSever.ConvertedToCrawler, Is.True);
            Assert.That(legSever.IsCrawler, Is.True);
            Assert.That(stateCrawler.IsDead, Is.False);
            Assert.That(stateCrawler.CurrentHealth, Is.EqualTo(CoopDismembermentState.MinNonBrainSurvivalHealth).Within(0.0001f));

            // Headshot finishes the Crawler cleanly (IsCrawler -> false on death)
            DismemberHitOutcome crawlerHeadKill = stateCrawler.ApplyHit(HitZoneKind.Head, 10f);
            Assert.That(crawlerHeadKill.Killed, Is.True);
            Assert.That(crawlerHeadKill.HeadPopped, Is.True);
            Assert.That(crawlerHeadKill.IsCrawler, Is.False);
            Assert.That(stateCrawler.IsDead, Is.True);
            Assert.That(stateCrawler.IsCrawler, Is.False);
        }

        [Test]
        public void S014_ArmSeverAt40Percent_ReducesMeleeReachBy15Percent()
        {
            var state = new CoopDismembermentState(ZombieArchetype.Shambler, 100f);
            Assert.That(state.GetEffectiveMeleeReach(2.0f), Is.EqualTo(2.0f).Within(0.0001f));

            // 39% -> no sever
            DismemberHitOutcome hit1 = state.ApplyHit(HitZoneKind.LeftArm, 39f);
            Assert.That(hit1.LimbSevered, Is.False);
            Assert.That(state.GetEffectiveMeleeReach(2.0f), Is.EqualTo(2.0f).Within(0.0001f));

            // +1% -> reaches 40%, severs LArm, melee reach reduced by 15% (0.85x)
            DismemberHitOutcome hit2 = state.ApplyHit(HitZoneKind.LeftArm, 1f);
            Assert.That(hit2.LimbSevered, Is.True);
            Assert.That(hit2.NewlySeveredFlag, Is.EqualTo(DismemberFlags.LArm));
            Assert.That(hit2.ConvertedToCrawler, Is.False);
            Assert.That(hit2.IsCrawler, Is.False);
            Assert.That(hit2.FeedbackTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));
            Assert.That(state.GetEffectiveMeleeReach(2.0f), Is.EqualTo(1.70f).Within(0.0001f));
            Assert.That(CoopDismembermentState.IsZoneAlreadySevered(state.DismemberMask, HitZoneKind.LeftArm), Is.True);
            Assert.That(CoopDismembermentState.IsZoneAlreadySevered(state.DismemberMask, HitZoneKind.RightArm), Is.False);

            // Duplicate hit on already severed arm does not re-fire NewlySeveredFlag
            DismemberHitOutcome hit3 = state.ApplyHit(HitZoneKind.LeftArm, 10f);
            Assert.That(hit3.LimbSevered, Is.False);
            Assert.That(hit3.NewlySeveredFlag, Is.EqualTo(DismemberFlags.None));
        }

        [Test]
        public void S014_LethalHeadPop_Grants40SpBonus_AndCancelsHowlerScream()
        {
            var howler = new CoopDismembermentState(ZombieArchetype.Howler, 110f);

            // Non-lethal headshot does not pop head or cancel scream
            DismemberHitOutcome nonLethal = howler.ApplyHit(HitZoneKind.Head, 60f, wasHowlerTelegraphing: true);
            Assert.That(nonLethal.Killed, Is.False);
            Assert.That(nonLethal.HeadPopped, Is.False);
            Assert.That(nonLethal.HeadPopBonusSp, Is.EqualTo(0));
            Assert.That(nonLethal.CancelledHowlerScream, Is.False);
            Assert.That(nonLethal.FeedbackTier, Is.EqualTo(HitFeedbackTier.CriticalHead));

            // Lethal headshot triggers Head-Pop +40 SP and cancels Howler scream telegraph
            DismemberHitOutcome lethal = howler.ApplyHit(HitZoneKind.Head, 50f, wasHowlerTelegraphing: true);
            Assert.That(lethal.Killed, Is.True);
            Assert.That(lethal.HeadPopped, Is.True);
            Assert.That(howler.IsHeadPopped, Is.True);
            Assert.That(lethal.NewlySeveredFlag, Is.EqualTo(DismemberFlags.Head));
            Assert.That(lethal.HeadPopBonusSp, Is.EqualTo(40));
            Assert.That(lethal.CancelledHowlerScream, Is.True);
            Assert.That(lethal.FeedbackTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));

            // Post-death hit is safely ignored
            DismemberHitOutcome deadHit = howler.ApplyHit(HitZoneKind.Head, 50f, wasHowlerTelegraphing: true);
            Assert.That(deadHit.AppliedDamage, Is.EqualTo(0f));
            Assert.That(deadHit.FeedbackTier, Is.EqualTo(HitFeedbackTier.None));
        }

        [Test]
        public void S014_SignalHuskBoss_IsImmuneToCrawlerConversion_AndStaggersOn30PercentNodules()
        {
            var boss = new CoopDismembermentState(ZombieArchetype.SignalHusk, 1000f);
            Assert.That(boss.CanConvertToCrawler, Is.False);

            // 46% leg hit does not convert SignalHusk to Crawler
            DismemberHitOutcome legHit = boss.ApplyHit(HitZoneKind.LeftLeg, 460f);
            Assert.That(legHit.Killed, Is.False);
            Assert.That(legHit.ConvertedToCrawler, Is.False);
            Assert.That(legHit.IsCrawler, Is.False);
            Assert.That(boss.IsCrawler, Is.False);
            Assert.That(boss.GetEffectiveMoveSpeed(3.5f, false), Is.EqualTo(3.5f).Within(0.0001f));

            // Reset boss for nodule stagger checks (30% = 300 dmg per nodule, up to 2 nodules)
            boss.Reset(ZombieArchetype.SignalHusk, 1000f);

            DismemberHitOutcome n1 = boss.ApplyHit(HitZoneKind.BossNodule, 290f);
            Assert.That(n1.TriggeredBossNoduleStagger, Is.False);
            Assert.That(boss.BossNodulesBroken, Is.EqualTo(0));
            Assert.That(n1.FeedbackTier, Is.EqualTo(HitFeedbackTier.CriticalHead));

            // Crossing 300 (30%) -> nodule 1 broken + stagger
            DismemberHitOutcome n2 = boss.ApplyHit(HitZoneKind.BossNodule, 10f);
            Assert.That(n2.TriggeredBossNoduleStagger, Is.True);
            Assert.That(boss.BossNodulesBroken, Is.EqualTo(1));

            // Crossing 600 (60%) -> nodule 2 broken + stagger
            DismemberHitOutcome n3 = boss.ApplyHit(HitZoneKind.BossNodule, 300f);
            Assert.That(n3.TriggeredBossNoduleStagger, Is.True);
            Assert.That(boss.BossNodulesBroken, Is.EqualTo(2));

            // Further nodule damage does not break a 3rd nodule
            DismemberHitOutcome n4 = boss.ApplyHit(HitZoneKind.BossNodule, 300f);
            Assert.That(n4.TriggeredBossNoduleStagger, Is.False);
            Assert.That(boss.BossNodulesBroken, Is.EqualTo(2));
        }

        [Test]
        public void S014_EconomyEscrow_Headshot100Sp_AndHeadPopBonus40Sp_AreIdempotent()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var escrow = new CoopEconomyEscrow(catalog);
            var p1 = new MatchPlayerId(1);
            escrow.RegisterPlayer(p1, startingSp: 0);

            var hsCmd = new CommandId(1, 1);
            TransactionResult hsRes = escrow.AwardCombatAction(hsCmd, p1, CombatRewardType.HeadshotKill, doubleSignalActive: false);
            TransactionResult hsDup = escrow.AwardCombatAction(hsCmd, p1, CombatRewardType.HeadshotKill, doubleSignalActive: false);
            Assert.That(hsRes.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(hsRes.SignalPointsDelta, Is.EqualTo(100));
            Assert.That(hsDup.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(hsDup.SignalPointsDelta, Is.EqualTo(0));

            var popCmd = new CommandId(1, 2);
            TransactionResult popRes = escrow.AwardCombatAction(popCmd, p1, CombatRewardType.HeadPopBonus, doubleSignalActive: false);
            TransactionResult popDup = escrow.AwardCombatAction(popCmd, p1, CombatRewardType.HeadPopBonus, doubleSignalActive: false);
            Assert.That(popRes.Status, Is.EqualTo(TransactionStatus.Committed));
            Assert.That(popRes.SignalPointsDelta, Is.EqualTo(40));
            Assert.That(popDup.Status, Is.EqualTo(TransactionStatus.DuplicateIgnored));
            Assert.That(popDup.SignalPointsDelta, Is.EqualTo(0));

            var doublePopCmd = new CommandId(1, 3);
            TransactionResult doublePop = escrow.AwardCombatAction(doublePopCmd, p1, CombatRewardType.HeadPopBonus, doubleSignalActive: true);
            Assert.That(doublePop.SignalPointsDelta, Is.EqualTo(80));
            Assert.That(escrow.GetPlayer(p1).SignalPoints, Is.EqualTo(220));
        }

        [Test]
        public void S014_SeveredLimbPool24_EnforcesStrictFifoEviction_And12sAutoDespawn()
        {
            var pool = new CoopRingBufferPool<DummySeveredLimb>(
                BalanceCatalog.VfxSeveredLimbPoolCap,
                slot => new DummySeveredLimb(slot));

            Assert.That(pool.Capacity, Is.EqualTo(24));

            for (int i = 0; i < 24; i++)
            {
                DummySeveredLimb limb = pool.AcquireNext(
                    nowSeconds: i * 0.1f,
                    lifetimeSeconds: BalanceCatalog.SeveredLimbLifetimeSeconds,
                    out int slotIndex,
                    out bool evicted);

                Assert.That(evicted, Is.False);
                Assert.That(slotIndex, Is.EqualTo(i));
                limb.Visible = true;
            }

            Assert.That(pool.ActiveCount, Is.EqualTo(24));
            Assert.That(pool.EvictionCount, Is.EqualTo(0));

            // 25th and 26th acquisitions strictly evict slot 0 then slot 1 (FIFO)
            DummySeveredLimb evicted0 = pool.AcquireNext(3.0f, BalanceCatalog.SeveredLimbLifetimeSeconds, out int slot0, out bool wasEvicted0);
            Assert.That(wasEvicted0, Is.True);
            Assert.That(slot0, Is.EqualTo(0));
            Assert.That(evicted0.Slot, Is.EqualTo(0));

            DummySeveredLimb evicted1 = pool.AcquireNext(3.1f, BalanceCatalog.SeveredLimbLifetimeSeconds, out int slot1, out bool wasEvicted1);
            Assert.That(wasEvicted1, Is.True);
            Assert.That(slot1, Is.EqualTo(1));
            Assert.That(evicted1.Slot, Is.EqualTo(1));
            Assert.That(pool.EvictionCount, Is.EqualTo(2));

            // At t = 14.3s, initial limbs (acquired at 0.2..2.3s + 12s = 12.2..14.3s) expire, while slots 0 & 1 (3.0/3.1 + 12 = 15.0/15.1s) remain active
            int expiredCount = 0;
            pool.TickExpirations(14.3f, limb =>
            {
                limb.Visible = false;
                expiredCount++;
            });
            Assert.That(expiredCount, Is.EqualTo(22));
            Assert.That(pool.ActiveCount, Is.EqualTo(2));

            // At t = 15.1s, remaining 2 limbs expire cleanly
            pool.TickExpirations(15.1f, limb => limb.Visible = false);
            Assert.That(pool.ActiveCount, Is.EqualTo(0));
        }

        [Test]
        public void S014_ApplyRemoteSnapshotMask_SanitizesInvalidBits_ReturnsDelta_AndUpdatesCrawlerAndDeath()
        {
            var clientState = new CoopDismembermentState(ZombieArchetype.Shambler, 100f);

            // Upper bits (0xE0) are sanitized out; LArm arrives
            byte delta1 = clientState.ApplyRemoteSnapshotMask((byte)(DismemberFlags.LArm | 0xE0), isDead: false, out bool conv1);
            Assert.That(delta1, Is.EqualTo(DismemberFlags.LArm));
            Assert.That(conv1, Is.False);
            Assert.That(clientState.DismemberMask, Is.EqualTo(DismemberFlags.LArm));
            Assert.That(clientState.IsCrawler, Is.False);

            // LLeg arrives -> delta is only LLeg, Converts to Crawler
            byte delta2 = clientState.ApplyRemoteSnapshotMask((byte)(DismemberFlags.LArm | DismemberFlags.LLeg), isDead: false, out bool conv2);
            Assert.That(delta2, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(conv2, Is.True);
            Assert.That(clientState.IsCrawler, Is.True);

            // Head arrives with isDead = true -> delta is Head, IsHeadPopped = true, IsDead = true, IsCrawler = false
            byte delta3 = clientState.ApplyRemoteSnapshotMask((byte)(DismemberFlags.LArm | DismemberFlags.LLeg | DismemberFlags.Head), isDead: true, out bool conv3);
            Assert.That(delta3, Is.EqualTo(DismemberFlags.Head));
            Assert.That(conv3, Is.False);
            Assert.That(clientState.IsHeadPopped, Is.True);
            Assert.That(clientState.IsDead, Is.True);
            Assert.That(clientState.IsCrawler, Is.False);

            // SignalHusk never becomes Crawler on remote leg mask
            var clientBoss = new CoopDismembermentState(ZombieArchetype.SignalHusk, 1000f);
            byte bossDelta = clientBoss.ApplyRemoteSnapshotMask(DismemberFlags.AllLegs, isDead: false, out bool bossConv);
            Assert.That(bossDelta, Is.EqualTo(DismemberFlags.AllLegs));
            Assert.That(bossConv, Is.False);
            Assert.That(clientBoss.IsCrawler, Is.False);
        }

        [Test]
        public void BrainDeathOnly_BodyAndLimbHits_NeverKill_SeverAllFourLimbs_AndOnlyHeadDestructionKills()
        {
            var shambler = new CoopDismembermentState(ZombieArchetype.Shambler, 200f);

            // Massive torso & armor hits deal damage down to 1 HP floor but NEVER kill
            DismemberHitOutcome torsoBlast = shambler.ApplyHit(HitZoneKind.Torso, 999f);
            Assert.That(torsoBlast.Killed, Is.False);
            Assert.That(shambler.IsDead, Is.False);
            Assert.That(shambler.CurrentHealth, Is.EqualTo(CoopDismembermentState.MinNonBrainSurvivalHealth).Within(0.0001f));

            DismemberHitOutcome armorHit = shambler.ApplyHit(HitZoneKind.ArmorVest, 500f, armorMitigated: true);
            Assert.That(armorHit.Killed, Is.False);
            Assert.That(shambler.IsDead, Is.False);

            // All 4 limbs can be severed while staying alive as a Crawler
            Assert.That(shambler.ApplyHit(HitZoneKind.LeftArm, 100f).Killed, Is.False);
            Assert.That(shambler.ApplyHit(HitZoneKind.RightArm, 100f).Killed, Is.False);
            DismemberHitOutcome lLeg = shambler.ApplyHit(HitZoneKind.LeftLeg, 100f);
            Assert.That(lLeg.Killed, Is.False);
            Assert.That(lLeg.ConvertedToCrawler, Is.True);
            Assert.That(shambler.ApplyHit(HitZoneKind.RightLeg, 100f).Killed, Is.False);

            Assert.That(shambler.IsDead, Is.False);
            Assert.That(shambler.IsCrawler, Is.True);
            Assert.That(shambler.DismemberMask, Is.EqualTo((byte)(DismemberFlags.AllArms | DismemberFlags.AllLegs)));

            // Only brain destruction kills
            DismemberHitOutcome headKill = shambler.ApplyHit(HitZoneKind.Head, 1f);
            Assert.That(headKill.Killed, Is.True);
            Assert.That(headKill.HeadPopped, Is.True);
            Assert.That(shambler.IsDead, Is.True);
            Assert.That(shambler.IsCrawler, Is.False);

            // SignalHusk boss survives torso damage too, but can die from Head or BossNodule destruction
            var boss = new CoopDismembermentState(ZombieArchetype.SignalHusk, 500f);
            Assert.That(boss.ApplyHit(HitZoneKind.Torso, 1000f).Killed, Is.False);
            Assert.That(boss.CurrentHealth, Is.EqualTo(CoopDismembermentState.MinNonBrainSurvivalHealth).Within(0.0001f));
            DismemberHitOutcome noduleKill = boss.ApplyHit(HitZoneKind.BossNodule, 10f);
            Assert.That(noduleKill.Killed, Is.True);
            Assert.That(boss.IsDead, Is.True);
        }
    }
}
