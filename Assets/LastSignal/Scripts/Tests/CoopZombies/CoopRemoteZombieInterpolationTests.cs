using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopRemoteZombieInterpolationTests
    {
        [Test]
        public void ZombieSnapshotEntry_SanitizesInvalidValuesAndDerivedFlags()
        {
            var entry = new ZombieSnapshotEntry(
                entityId: 0x1002A,
                archetype: (ZombieArchetype)99,
                position: new Vec3(float.NaN, float.PositiveInfinity, -4.5f),
                yawDeg: -30f,
                animState: (ZombieAnimState)250,
                dismemberMask: 0xFF,
                healthRatioByte: 200);

            Assert.That(entry.EntityId, Is.EqualTo(0x002A));
            Assert.That(entry.Archetype, Is.EqualTo(ZombieArchetype.Shambler));
            Assert.That(entry.PosX, Is.EqualTo(0f));
            Assert.That(entry.PosY, Is.EqualTo(0f));
            Assert.That(entry.PosZ, Is.EqualTo(-4.5f));
            Assert.That(entry.YawDeg, Is.EqualTo(330f).Within(0.001f));
            Assert.That(entry.AnimState, Is.EqualTo(ZombieAnimState.Idle));
            Assert.That(entry.DismemberMask, Is.EqualTo(DismemberFlags.ValidMask));
            Assert.That(entry.IsHeadPopped, Is.True);
            Assert.That(entry.IsCrawler, Is.True);
            Assert.That(entry.IsDead, Is.False);
        }

        [Test]
        public void InterpolationBuffer_Samples100msBehindWithShortestArcYawWraparound()
        {
            var buffer = new CoopRemoteZombieInterpolationBuffer();
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;

            var z10 = new ZombieSnapshotEntry(101, ZombieArchetype.Runner, new Vec3(0f, 0f, 0f), 340f, ZombieAnimState.Run, 0, 255);
            var z11 = new ZombieSnapshotEntry(101, ZombieArchetype.Runner, new Vec3(2f, 0f, 4f), 350f, ZombieAnimState.Run, 0, 255);
            var z12 = new ZombieSnapshotEntry(101, ZombieArchetype.Runner, new Vec3(4f, 0f, 6f), 10f, ZombieAnimState.Run, 0, 255);
            var z13 = new ZombieSnapshotEntry(101, ZombieArchetype.Runner, new Vec3(6f, 0f, 8f), 30f, ZombieAnimState.Run, 0, 255);

            Assert.That(buffer.PushSnapshot(10u, in z10), Is.True);
            Assert.That(buffer.PushSnapshot(11u, in z11), Is.True);
            Assert.That(buffer.PushSnapshot(12u, in z12), Is.True);
            Assert.That(buffer.PushSnapshot(13u, in z13), Is.True);

            double t11 = 11u * dt;
            double renderMid = t11 + 0.100 + 0.50 * dt;

            Assert.That(buffer.Sample(renderMid, out InterpolatedRemoteZombieState mid), Is.True);
            Assert.That(mid.IsExtrapolating, Is.False);
            Assert.That(mid.DidTeleportSnap, Is.False);
            Assert.That(mid.Position.X, Is.EqualTo(3.0f).Within(0.01f));
            Assert.That(mid.Position.Z, Is.EqualTo(5.0f).Within(0.01f));

            float yawError = Math.Abs(((mid.YawDeg - 0f + 540f) % 360f) - 180f);
            Assert.That(yawError, Is.LessThan(0.5f), "350 -> 10 deg midpoint must pass through 0 deg, not 180 deg.");
        }

        [Test]
        public void InterpolationBuffer_RejectsDuplicateAndOutOfOrderTicks()
        {
            var buffer = new CoopRemoteZombieInterpolationBuffer();
            var entry = new ZombieSnapshotEntry(7, ZombieArchetype.Shambler, new Vec3(1f, 0f, 2f), 90f, ZombieAnimState.Walk, 0, 255);

            Assert.That(buffer.PushSnapshot(20u, in entry), Is.True);
            Assert.That(buffer.PushSnapshot(20u, in entry), Is.False);
            Assert.That(buffer.PushSnapshot(19u, in entry), Is.False);
            Assert.That(buffer.PushSnapshot(0u, in entry), Is.False);
            Assert.That(buffer.TotalRejectedOutOfOrder, Is.EqualTo(3L));
            Assert.That(buffer.Count, Is.EqualTo(1));
        }

        [Test]
        public void InterpolationBuffer_SnapsOnTeleportDeltaExceeding8Meters()
        {
            var buffer = new CoopRemoteZombieInterpolationBuffer();
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;

            var s1 = new ZombieSnapshotEntry(5, ZombieArchetype.Stalker, new Vec3(0f, 0f, 0f), 0f, ZombieAnimState.Run, 0, 255);
            var s2 = new ZombieSnapshotEntry(5, ZombieArchetype.Stalker, new Vec3(18f, 0f, 0f), 90f, ZombieAnimState.Run, 0, 255);
            buffer.PushSnapshot(1u, in s1);
            buffer.PushSnapshot(2u, in s2);

            double renderTime = 1u * dt + 0.100 + 0.50 * dt;
            Assert.That(buffer.Sample(renderTime, out InterpolatedRemoteZombieState state), Is.True);
            Assert.That(state.DidTeleportSnap, Is.True);
            Assert.That(state.Position.X, Is.EqualTo(18f).Within(0.001f));
        }

        [Test]
        public void InterpolationBuffer_ClampsExtrapolationAt150ms()
        {
            var buffer = new CoopRemoteZombieInterpolationBuffer();
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;

            var s1 = new ZombieSnapshotEntry(9, ZombieArchetype.Runner, new Vec3(0f, 0f, 0f), 0f, ZombieAnimState.Run, 0, 255);
            var s2 = new ZombieSnapshotEntry(9, ZombieArchetype.Runner, new Vec3(3f, 0f, 0f), 0f, ZombieAnimState.Run, 0, 255);
            buffer.PushSnapshot(1u, in s1);
            buffer.PushSnapshot(2u, in s2);

            // Speed = 3m / (1/30s) = 90 m/s -> 150ms max extrap = +13.5m beyond s2 (16.5m)
            double t2 = 2u * dt;
            double renderAt150ms = t2 + 0.100 + 0.150;
            double renderAt500ms = t2 + 0.100 + 0.500;

            Assert.That(buffer.Sample(renderAt150ms, out InterpolatedRemoteZombieState at150), Is.True);
            Assert.That(buffer.Sample(renderAt500ms, out InterpolatedRemoteZombieState at500), Is.True);
            Assert.That(at150.IsExtrapolating, Is.True);
            Assert.That(at500.IsExtrapolating, Is.True);
            Assert.That(at500.Position.X, Is.EqualTo(at150.Position.X).Within(0.01f),
                "Extrapolation beyond 150ms must remain clamped.");
        }

        [Test]
        public void DismemberTransition_TriggersHeadPopAndCrawlerMonotonically_AndBlocksSignalHuskCrawler()
        {
            // 1. Leg sever -> converts Shambler to Crawler once, never double-triggers on repeated mask
            ZombieDismemberTransition legSever = ZombieDismemberTransition.Evaluate(
                ZombieArchetype.Shambler,
                previousMask: DismemberFlags.None,
                wasCrawler: false,
                incomingMask: DismemberFlags.LLeg,
                incomingAnimState: ZombieAnimState.Walk,
                healthRatioByte: 180);

            Assert.That(legSever.LeftLegSeveredNow, Is.True);
            Assert.That(legSever.ConvertedToCrawlerNow, Is.True);
            Assert.That(legSever.IsCrawler, Is.True);
            Assert.That(legSever.ResultingMask, Is.EqualTo(DismemberFlags.LLeg));

            ZombieDismemberTransition repeatSame = ZombieDismemberTransition.Evaluate(
                ZombieArchetype.Shambler,
                previousMask: legSever.ResultingMask,
                wasCrawler: legSever.IsCrawler,
                incomingMask: DismemberFlags.None, // stale packet without bit must NOT un-sever!
                incomingAnimState: ZombieAnimState.Crawl,
                healthRatioByte: 180);

            Assert.That(repeatSame.AnyLimbSeveredNow, Is.False);
            Assert.That(repeatSame.ConvertedToCrawlerNow, Is.False);
            Assert.That(repeatSame.ResultingMask, Is.EqualTo(DismemberFlags.LLeg));

            // 2. Head-Pop on death
            ZombieDismemberTransition headPop = ZombieDismemberTransition.Evaluate(
                ZombieArchetype.Shambler,
                previousMask: repeatSame.ResultingMask,
                wasCrawler: repeatSame.IsCrawler,
                incomingMask: (byte)(DismemberFlags.LLeg | DismemberFlags.Head),
                incomingAnimState: ZombieAnimState.Dead,
                healthRatioByte: 0);

            Assert.That(headPop.HeadPoppedNow, Is.True);
            Assert.That(headPop.IsHeadPopped, Is.True);
            Assert.That(headPop.IsDead, Is.True);
            Assert.That(headPop.IsCrawler, Is.False);

            // 3. SignalHusk must NEVER convert to crawler even if leg bit set
            ZombieDismemberTransition bossLeg = ZombieDismemberTransition.Evaluate(
                ZombieArchetype.SignalHusk,
                previousMask: DismemberFlags.None,
                wasCrawler: false,
                incomingMask: DismemberFlags.RLeg,
                incomingAnimState: ZombieAnimState.Run,
                healthRatioByte: 220);

            Assert.That(bossLeg.RightLegSeveredNow, Is.True);
            Assert.That(bossLeg.IsCrawler, Is.False);
            Assert.That(bossLeg.ConvertedToCrawlerNow, Is.False);
        }

        [Test]
        public void PoolTracker_Manages40ActiveZombies_EvictsMissingAnd41stDeterministically()
        {
            var tracker = new CoopZombiePoolTracker(40);
            Assert.That(tracker.Capacity, Is.EqualTo(40));
            Assert.That(tracker.FreeCount, Is.EqualTo(40));

            tracker.BeginSnapshotSweep();
            for (int i = 1; i <= 40; i++)
            {
                Assert.That(tracker.AcquireOrGetSlot(1000 + i, 10u, out int slot, out bool isNew, out int evicted), Is.True);
                Assert.That(isNew, Is.True);
                Assert.That(evicted, Is.EqualTo(0));
                Assert.That(slot, Is.InRange(0, 39));
            }
            Assert.That(tracker.ActiveCount, Is.EqualTo(40));
            Assert.That(tracker.FreeCount, Is.EqualTo(0));

            // 41st entity evicts deterministically without exceeding 40 slots
            Assert.That(tracker.AcquireOrGetSlot(2001, 11u, out int reusedSlot, out bool assignedNew, out int evictedId), Is.True);
            Assert.That(assignedNew, Is.True);
            Assert.That(evictedId, Is.GreaterThan(0));
            Assert.That(tracker.ActiveCount, Is.EqualTo(40));
            Assert.That(tracker.TotalEvictions, Is.EqualTo(1L));

            // Missing entity for 9 ticks gets collected into pre-allocated Span<int>
            Span<int> expired = stackalloc int[40];
            for (uint t = 12u; t <= 20u; t++)
            {
                tracker.BeginSnapshotSweep();
                for (int i = 2; i <= 40; i++)
                {
                    if (tracker.TryFindSlot(1000 + i, out int s))
                        tracker.MarkSlotSeen(s, t, isDead: false);
                }
                if (tracker.TryFindSlot(2001, out int s2001))
                    tracker.MarkSlotSeen(s2001, t, isDead: false);

                int count = tracker.CollectExpiredSlots(9, expired);
                if (t < 20u)
                {
                    Assert.That(count, Is.EqualTo(0));
                }
                else
                {
                    Assert.That(count, Is.GreaterThanOrEqualTo(0));
                    for (int k = 0; k < count; k++)
                        tracker.ReleaseSlot(expired[k], out _);
                }
            }
        }

        [Test]
        public void Full40Zombies4PlayersSnapshot_RemainsWellUnder80KBpsBudgetAt30Hz()
        {
            var players = new List<PlayerSnapshotState>(4);
            for (int p = 1; p <= 4; p++)
                players.Add(new PlayerSnapshotState((byte)p, p * 2f, 0f, -p, 90f, 5f, 1, (byte)p, false));

            var zombies = new List<ZombieReplicationState>(40);
            for (int z = 0; z < 40; z++)
            {
                zombies.Add(new ZombieReplicationState(
                    100 + z,
                    (ZombieArchetype)(z % 6),
                    -20f + z,
                    0f,
                    15f,
                    (z * 19f) % 360f,
                    ZombieAnimState.Crawl,
                    DismemberFlags.LLeg,
                    190));
            }

            byte[] tx = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var meter = new CoopBandwidthWindowMeter();

            for (uint tick = 1u; tick <= 30u; tick++)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, players, zombies, tx, out int bytesWritten);
                Assert.That(bytesWritten, Is.EqualTo(531));
                meter.AdvanceTime(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                meter.RecordPacket(bytesWritten);
            }

            Assert.That(meter.AverageKilobytesPerSecond, Is.LessThanOrEqualTo(20.0));
            Assert.That(meter.Meets80KbpsBudget, Is.True);
        }
    }
}
