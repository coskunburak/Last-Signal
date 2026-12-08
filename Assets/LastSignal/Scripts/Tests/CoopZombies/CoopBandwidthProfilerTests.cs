using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopBandwidthProfilerTests
    {
        [Test]
        public void WP06_FourPlayersFortyZombies_At30Hz_Exact531BytesAndBelow80KbpsBudget()
        {
            List<PlayerSnapshotState> players = CreateSamplePlayers(CoopSnapshotCodec.MaxPlayers);
            List<ZombieReplicationState> zombies = CreateSampleZombies(CoopSnapshotCodec.MaxZombies);
            byte[] buffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var meter = new CoopBandwidthWindowMeter(capacity: 128, windowSeconds: 1.0);

            for (uint tick = 1u; tick <= 300u; tick++)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, players, zombies, buffer, out int bytesWritten);
                Assert.That(bytesWritten, Is.EqualTo(531));
                meter.RecordPacket(bytesWritten);
                meter.AdvanceTime(CoopSnapshotCodec.FixedTickStepSecondsDouble);
            }

            Assert.That(meter.TotalPackets, Is.EqualTo(300L));
            Assert.That(meter.TotalBytes, Is.EqualTo(300L * 531L));
            Assert.That(meter.LastPayloadBytes, Is.EqualTo(531));
            Assert.That(meter.MinPayloadBytes, Is.EqualTo(531));
            Assert.That(meter.MaxPayloadBytes, Is.EqualTo(531));
            Assert.That(meter.AverageKilobytesPerSecond, Is.GreaterThan(14.0).And.LessThan(17.0));
            Assert.That(meter.RollingKilobytesPerSecond, Is.GreaterThan(14.0).And.LessThan(17.0));
            Assert.That(meter.PeakRollingKilobytesPerSecond, Is.GreaterThan(14.0).And.LessThan(20.0));
            Assert.That(meter.Meets80KbpsBudget, Is.True);

            CultureInfo originalCulture = Thread.CurrentThread.CurrentCulture;
            CultureInfo originalUiCulture = Thread.CurrentThread.CurrentUICulture;
            try
            {
                var trCulture = new CultureInfo("tr-TR");
                Thread.CurrentThread.CurrentCulture = trCulture;
                Thread.CurrentThread.CurrentUICulture = trCulture;
                string trSummary = meter.FormatSummaryInvariant();

                var enCulture = new CultureInfo("en-US");
                Thread.CurrentThread.CurrentCulture = enCulture;
                Thread.CurrentThread.CurrentUICulture = enCulture;
                string enSummary = meter.FormatSummaryInvariant();

                Assert.That(trSummary, Is.EqualTo(enSummary));
                Assert.That(trSummary.Contains("budgetOK=true"), Is.True);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = originalCulture;
                Thread.CurrentThread.CurrentUICulture = originalUiCulture;
            }
        }

        [Test]
        public void WP06_SimulatedImpairment_150msRtt_2PercentLoss_RemainsMonotonicAndWithinBudget()
        {
            List<PlayerSnapshotState> players = CreateSamplePlayers(CoopSnapshotCodec.MaxPlayers);
            List<ZombieReplicationState> zombies = CreateSampleZombies(CoopSnapshotCodec.MaxZombies);
            byte[] buffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var channel = new SimulatedNetworkChannel(rttMs: 150f, jitterMs: 15f, packetLossRate: 0.02f, seed: 2026);
            var filter = new CoopSnapshotSequenceFilter();
            var decodedPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var decodedZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);

            uint previousAcceptedTick = 0u;
            for (uint tick = 1u; tick <= 300u; tick++)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, players, zombies, buffer, out int bytesWritten);
                channel.SendUnreliable(buffer, bytesWritten);
                channel.AdvanceTime(CoopSnapshotCodec.FixedTickStepSecondsDouble);

                while (channel.TryReceive(out byte[] pkt, out int len))
                {
                    CoopSnapshotDecodeStatus status = filter.TryDecodeMonotonic(
                        new ReadOnlySpan<byte>(pkt, 0, len),
                        decodedPlayers,
                        decodedZombies,
                        out uint decodedTick);

                    if (status == CoopSnapshotDecodeStatus.Accepted)
                    {
                        Assert.That(decodedTick, Is.GreaterThan(previousAcceptedTick));
                        previousAcceptedTick = decodedTick;
                    }
                }
            }

            // Drain any remaining packets in flight across the 150ms RTT window.
            for (int i = 0; i < 6; i++)
            {
                channel.AdvanceTime(CoopSnapshotCodec.FixedTickStepSecondsDouble);
                while (channel.TryReceive(out byte[] pkt, out int len))
                {
                    CoopSnapshotDecodeStatus status = filter.TryDecodeMonotonic(
                        new ReadOnlySpan<byte>(pkt, 0, len),
                        decodedPlayers,
                        decodedZombies,
                        out uint decodedTick);

                    if (status == CoopSnapshotDecodeStatus.Accepted)
                    {
                        Assert.That(decodedTick, Is.GreaterThan(previousAcceptedTick));
                        previousAcceptedTick = decodedTick;
                    }
                }
            }

            BandwidthTelemetryReport report = channel.GetTelemetry();
            Assert.That(report.Meets80KbpsBudget, Is.True);
            Assert.That(report.KilobytesPerSecond, Is.LessThan(20.0));
            Assert.That(filter.LastAcceptedTick, Is.GreaterThan(250u));
            Assert.That(filter.TotalGapTicksObserved, Is.GreaterThanOrEqualTo(1L));
            Assert.That(filter.RejectedOutOfOrderCount, Is.GreaterThanOrEqualTo(0L));
        }

        [Test]
        public void WP01_SimulationTickClock_Maintains30HzOver10Minutes_AndClampsHitches()
        {
            var clock = new CoopSimulationTickClock();
            double[] variableDeltas = { 1.0 / 60.0, 1.0 / 144.0, 0.021 };

            double elapsed = 0.0;
            int stepIndex = 0;
            const double targetDurationSeconds = 600.0;

            while (elapsed < targetDurationSeconds)
            {
                double dt = variableDeltas[stepIndex % variableDeltas.Length];
                if (elapsed + dt > targetDurationSeconds)
                    dt = targetDurationSeconds - elapsed;

                elapsed += dt;
                clock.BeginFrame(dt);
                while (clock.TryConsumeTick(out uint _))
                {
                }

                stepIndex++;
            }

            Assert.That(clock.TotalTicksExecuted, Is.EqualTo(18000L).Within(1L));
            Assert.That(clock.TotalClampedFrames, Is.EqualTo(0L));
            Assert.That(clock.TotalDroppedOverflowTicks, Is.EqualTo(0L));
            Assert.That(clock.InterpolationAlpha01, Is.InRange(0f, 1f));

            long ticksBeforeHitch = clock.TotalTicksExecuted;

            // Ignore NaN / negative deltas safely without executing ticks or clamping.
            Assert.That(clock.BeginFrame(double.NaN), Is.EqualTo(0));
            Assert.That(clock.BeginFrame(-0.05), Is.EqualTo(0));
            Assert.That(clock.BeginFrame(double.PositiveInfinity), Is.EqualTo(0));
            Assert.That(clock.TryConsumeTick(out _), Is.False);
            Assert.That(clock.TotalTicksExecuted, Is.EqualTo(ticksBeforeHitch));
            Assert.That(clock.TotalClampedFrames, Is.EqualTo(0L));

            // Feed a 2.0s hitch frame: clamped to MaxDeltaSeconds (0.25s) and capped at MaxTicksPerFrame (4).
            int ready = clock.BeginFrame(2.0);
            Assert.That(clock.TotalClampedFrames, Is.EqualTo(1L));
            Assert.That(ready, Is.LessThanOrEqualTo(clock.MaxTicksPerFrame));
            Assert.That(clock.TotalDroppedOverflowTicks, Is.GreaterThan(0L));

            int consumed = 0;
            while (clock.TryConsumeTick(out uint _))
            {
                consumed++;
            }

            Assert.That(consumed, Is.LessThanOrEqualTo(clock.MaxTicksPerFrame));
            Assert.That(consumed, Is.EqualTo(ready));

            clock.Reset();
            Assert.That(clock.CurrentTick, Is.EqualTo(0u));
            Assert.That(clock.TotalTicksExecuted, Is.EqualTo(0L));
            Assert.That(clock.TotalClampedFrames, Is.EqualTo(0L));
            Assert.That(clock.TotalDroppedOverflowTicks, Is.EqualTo(0L));
        }

        [Test]
        public void WP04_SnapshotSequenceFilter_RejectsDuplicatesStaleAndMalformed_WithoutClobberingState()
        {
            var tick10Players = new List<PlayerSnapshotState>
            {
                new PlayerSnapshotState(1, 12.5f, 1.0f, -4.5f, 45f, 5f, 1, 2, false),
                new PlayerSnapshotState(2, -8.0f, 0.5f, 15.0f, 180f, -10f, 0, 1, true)
            };
            var tick10Zombies = new List<ZombieReplicationState>
            {
                new ZombieReplicationState(101, ZombieArchetype.Shambler, 3f, 0f, -7f, 90f, ZombieAnimState.Walk, DismemberFlags.None, 255),
                new ZombieReplicationState(102, ZombieArchetype.Runner, -14f, 1f, 8f, 270f, ZombieAnimState.Run, DismemberFlags.LArm, 190),
                new ZombieReplicationState(103, ZombieArchetype.Stalker, 22f, 0f, 19f, 0f, ZombieAnimState.Crawl, DismemberFlags.LLeg, 85)
            };

            byte[] buf10 = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(10u, tick10Players, tick10Zombies, buf10, out int len10);

            byte[] buf9 = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(9u, CreateSamplePlayers(1), CreateSampleZombies(1), buf9, out int len9);

            byte[] buf0 = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(0u, CreateSamplePlayers(1), CreateSampleZombies(1), buf0, out int len0);

            byte[] buf12 = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(12u, tick10Players, tick10Zombies, buf12, out int len12);

            byte[] buf14 = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(14u, CreateSamplePlayers(1), CreateSampleZombies(1), buf14, out int len14);

            var filter = new CoopSnapshotSequenceFilter();
            var playersOut = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var zombiesOut = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);

            Assert.That(filter.TryDecodeMonotonic(new ReadOnlySpan<byte>(buf10, 0, len10), playersOut, zombiesOut, out uint tick),
                Is.EqualTo(CoopSnapshotDecodeStatus.Accepted));
            Assert.That(tick, Is.EqualTo(10u));
            Assert.That(filter.LastAcceptedTick, Is.EqualTo(10u));
            Assert.That(playersOut.Count, Is.EqualTo(2));
            Assert.That(zombiesOut.Count, Is.EqualTo(3));

            var snapshotPlayers = new List<PlayerSnapshotState>(playersOut);
            var snapshotZombies = new List<ZombieReplicationState>(zombiesOut);

            // Duplicate tick 10
            Assert.That(filter.TryDecodeMonotonic(new ReadOnlySpan<byte>(buf10, 0, len10), playersOut, zombiesOut, out _),
                Is.EqualTo(CoopSnapshotDecodeStatus.RejectedDuplicate));

            // Stale tick 9
            Assert.That(filter.TryDecodeMonotonic(new ReadOnlySpan<byte>(buf9, 0, len9), playersOut, zombiesOut, out _),
                Is.EqualTo(CoopSnapshotDecodeStatus.RejectedStale));

            // Tick 0 (malformed)
            Assert.That(filter.TryDecodeMonotonic(new ReadOnlySpan<byte>(buf0, 0, len0), playersOut, zombiesOut, out _),
                Is.EqualTo(CoopSnapshotDecodeStatus.Malformed));

            // Truncated tick 12 payload (malformed)
            Assert.That(filter.TryDecodeMonotonic(new ReadOnlySpan<byte>(buf12, 0, CoopSnapshotCodec.HeaderBytes + 5), playersOut, zombiesOut, out _),
                Is.EqualTo(CoopSnapshotDecodeStatus.Malformed));

            Assert.That(filter.LastAcceptedTick, Is.EqualTo(10u));
            Assert.That(filter.RejectedDuplicateCount, Is.EqualTo(1L));
            Assert.That(filter.RejectedStaleCount, Is.EqualTo(1L));
            Assert.That(filter.RejectedOutOfOrderCount, Is.EqualTo(2L));
            Assert.That(filter.RejectedMalformedCount, Is.EqualTo(2L));
            Assert.That(playersOut, Is.EqualTo(snapshotPlayers));
            Assert.That(zombiesOut, Is.EqualTo(snapshotZombies));

            // Jump from tick 10 to tick 14 -> gap of 3 ticks (11, 12, 13)
            Assert.That(filter.TryDecodeMonotonic(new ReadOnlySpan<byte>(buf14, 0, len14), playersOut, zombiesOut, out tick),
                Is.EqualTo(CoopSnapshotDecodeStatus.Accepted));
            Assert.That(tick, Is.EqualTo(14u));
            Assert.That(filter.TotalGapTicksObserved, Is.EqualTo(3L));
            Assert.That(filter.LargestGapObserved, Is.EqualTo(3u));

            filter.Reset();
            Assert.That(filter.HasReceivedSnapshot, Is.False);
            Assert.That(filter.LastAcceptedTick, Is.EqualTo(0u));
            Assert.That(filter.AcceptedCount, Is.EqualTo(0L));
            Assert.That(filter.RejectedOutOfOrderCount, Is.EqualTo(0L));
            Assert.That(filter.RejectedMalformedCount, Is.EqualTo(0L));
            Assert.That(filter.TotalGapTicksObserved, Is.EqualTo(0L));
            Assert.That(filter.LargestGapObserved, Is.EqualTo(0u));
        }

        [Test]
        public void WP02_WP06_EncodeAndMonotonicDecode_ZeroSteadyStateGcAllocations()
        {
            List<PlayerSnapshotState> players = CreateSamplePlayers(CoopSnapshotCodec.MaxPlayers);
            List<ZombieReplicationState> zombies = CreateSampleZombies(CoopSnapshotCodec.MaxZombies);
            byte[] buffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var decodedPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var decodedZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
            var filter = new CoopSnapshotSequenceFilter();

            // Warm up JIT and static initialization before measuring allocations.
            for (uint tick = 1u; tick <= 5u; tick++)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, players, zombies, buffer, out int warmupWritten);
                filter.TryDecodeMonotonic(
                    new ReadOnlySpan<byte>(buffer, 0, warmupWritten),
                    decodedPlayers,
                    decodedZombies,
                    out uint _);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            bool allAccepted = true;
            int lastBytesWritten = 0;

            for (uint tick = 6u; tick <= 305u; tick++)
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, players, zombies, buffer, out int bytesWritten);
                lastBytesWritten = bytesWritten;
                CoopSnapshotDecodeStatus status = filter.TryDecodeMonotonic(
                    new ReadOnlySpan<byte>(buffer, 0, bytesWritten),
                    decodedPlayers,
                    decodedZombies,
                    out uint _);
                if (status != CoopSnapshotDecodeStatus.Accepted)
                    allAccepted = false;
            }

            long after = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(allAccepted, Is.True);
            Assert.That(lastBytesWritten, Is.EqualTo(CoopSnapshotCodec.MaxSnapshotWithHealthBytes));
            Assert.That(after - before, Is.EqualTo(0L));
        }

        private static List<PlayerSnapshotState> CreateSamplePlayers(int count)
        {
            var players = new List<PlayerSnapshotState>(count);
            for (int i = 1; i <= count; i++)
            {
                players.Add(new PlayerSnapshotState(
                    slot: (byte)i,
                    posX: i * 4.5f - 10f,
                    posY: 0.5f,
                    posZ: -i * 3.2f,
                    yawDeg: i * 65f,
                    pitchDeg: -5f + i * 2f,
                    stance: (byte)(i % 3),
                    activeWeaponSlot: (byte)(i % 3),
                    isDowned: i == 4));
            }

            return players;
        }

        private static List<ZombieReplicationState> CreateSampleZombies(int count)
        {
            var zombies = new List<ZombieReplicationState>(count);
            for (int i = 1; i <= count; i++)
            {
                zombies.Add(new ZombieReplicationState(
                    entityId: i,
                    archetype: (ZombieArchetype)(i % 6),
                    posX: (i - 20) * 2.5f,
                    posY: 0.25f,
                    posZ: ((i % 10) - 5) * 3.5f,
                    yawDeg: (i * 23f) % 360f,
                    animState: (ZombieAnimState)(i % 9),
                    dismemberMask: (byte)(i & DismemberFlags.ValidMask),
                    healthRatioByte: (byte)(255 - (i * 3))));
            }

            return zombies;
        }
    }
}
