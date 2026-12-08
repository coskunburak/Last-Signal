using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopPlayerPredictionTests
    {
        [Test]
        public void RingBuffer_64Slot_WraparoundLookupPruningAndAckLowByteResolution()
        {
            var ring = new CoopPredictionRingBuffer();
            Assert.That(ring.Capacity, Is.EqualTo(64));
            Assert.That(ring.Count, Is.EqualTo(0));

            for (uint tick = 1u; tick <= 100u; tick++)
            {
                var input = new CoopMovementInputFrame(
                    tick,
                    moveX: 0f,
                    moveZ: 1f,
                    yawDeg: (tick * 5f) % 360f,
                    pitchDeg: -5f,
                    flags: CoopMovementInputFlags.Sprint);
                var state = CoopPredictedState.CreateInitial(new Vec3(0f, 0f, tick * 0.25f), input.YawDeg, input.PitchDeg);
                ring.Record(in input, in state);
            }

            Assert.That(ring.Count, Is.EqualTo(64));
            Assert.That(ring.LatestTick, Is.EqualTo(100u));
            Assert.That(ring.OldestBufferedTick, Is.EqualTo(37u));
            Assert.That(ring.OverwriteCount, Is.EqualTo(36L));

            // Old ticks 1..36 were overwritten; 37..100 must exist with exact data.
            Assert.That(ring.TryGet(36u, out _, out _), Is.False);
            Assert.That(ring.TryGet(37u, out CoopMovementInputFrame f37, out CoopPredictedState s37), Is.True);
            Assert.That(f37.Tick, Is.EqualTo(37u));
            Assert.That(s37.Position.Z, Is.EqualTo(37u * 0.25f).Within(0.0001f));

            // Ack low-byte resolution inside 64-tick window (unambiguous since 64 < 256).
            Assert.That(ring.TryResolveAckTickFromLowByte((byte)(95u & 0xFFu), out uint resolved95), Is.True);
            Assert.That(resolved95, Is.EqualTo(95u));

            // Collect last 3 frames in strictly ascending order.
            var recent = new CoopMovementInputFrame[3];
            int recentCount = ring.CollectRecentInputs(recent);
            Assert.That(recentCount, Is.EqualTo(3));
            Assert.That(recent[0].Tick, Is.EqualTo(98u));
            Assert.That(recent[1].Tick, Is.EqualTo(99u));
            Assert.That(recent[2].Tick, Is.EqualTo(100u));

            // Collect unacknowledged frames > 95 -> 96..100 (5 frames).
            var unacked = new CoopMovementInputFrame[64];
            int unackedCount = ring.CollectUnacknowledgedInputs(95u, unacked);
            Assert.That(unackedCount, Is.EqualTo(5));
            for (int i = 0; i < unackedCount; i++)
                Assert.That(unacked[i].Tick, Is.EqualTo(96u + (uint)i));

            // Prune entries < 95.
            int pruned = ring.PruneBefore(95u);
            Assert.That(pruned, Is.EqualTo(58));
            Assert.That(ring.Count, Is.EqualTo(6));
            Assert.That(ring.OldestBufferedTick, Is.EqualTo(95u));
            Assert.That(ring.LastAcknowledgedTick, Is.EqualTo(94u));
        }

        [Test]
        public void RedundantInputPacket_EncodeDecode_Fits42BytesAndSurvives2PercentPacketLoss()
        {
            var engine = new CoopClientPredictionEngine();
            engine.Reset(new Vec3(0f, 0f, 0f));

            var authority = new CoopHostMovementAuthority();
            authority.RegisterSlot(2, new Vec3(0f, 0f, 0f));

            byte[] packetBuffer = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            var decodedFrames = new CoopMovementInputFrame[CoopMovementInputPacketCodec.MaxFramesPerPacket];
            int maxObservedPacketBytes = 0;

            // Simulate 150 ticks (5 seconds @ 30 Hz) with deterministic packet drops including double-drops.
            for (uint tick = 1u; tick <= 150u; tick++)
            {
                var raw = new CoopMovementInputFrame(
                    tick,
                    moveX: (tick % 20 < 10) ? 0.5f : -0.5f,
                    moveZ: 1.0f,
                    yawDeg: (tick * 3f) % 360f,
                    pitchDeg: -10f,
                    flags: (tick % 30 == 5) ? CoopMovementInputFlags.Jump : CoopMovementInputFlags.Sprint);

                engine.RecordAndPredict(in raw);
                Assert.That(engine.TryBuildRedundantInputPacket(2, packetBuffer, out int bytesWritten), Is.True);
                Assert.That(bytesWritten, Is.LessThanOrEqualTo(CoopMovementInputPacketCodec.MaxPacketBytes));
                if (bytesWritten > maxObservedPacketBytes)
                    maxObservedPacketBytes = bytesWritten;

                // Validate codec roundtrip.
                Assert.That(CoopMovementInputPacketCodec.TryDecodePacket(
                    new ReadOnlySpan<byte>(packetBuffer, 0, bytesWritten),
                    out byte slot,
                    decodedFrames,
                    out int frameCount), Is.True);
                Assert.That(slot, Is.EqualTo(2));

                // Drop single packets every 23rd tick and double-consecutive packets at ticks 50..51 & 100..101.
                bool drop = (tick % 23u == 0u) || tick == 50u || tick == 51u || tick == 100u || tick == 101u;
                if (!drop)
                {
                    Assert.That(authority.ProcessRedundantInputPacket(
                        authenticatedSlot: 2,
                        new ReadOnlySpan<byte>(packetBuffer, 0, bytesWritten),
                        out _), Is.True);
                }
            }

            Assert.That(maxObservedPacketBytes, Is.EqualTo(42));
            Assert.That(authority.TryGetAuthoritativeState(2, out CoopPredictedState hostState, out uint lastHostTick), Is.True);
            Assert.That(lastHostTick, Is.EqualTo(150u));
            Assert.That(authority.GetInputsProcessedCount(2), Is.EqualTo(150L),
                "Redundant 3-frame packets must recover 100% of single and double dropped ticks.");

            float posDiff = (engine.CurrentState.Position - hostState.Position).Length;
            Assert.That(posDiff, Is.LessThan(0.001f),
                "Bit-identical quantized inputs must match Host simulation within floating-point epsilon.");

            // Malformed input packet rejection checks.
            byte[] badMagic = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            Assert.That(CoopMovementInputPacketCodec.TryDecodePacket(badMagic, out _, decodedFrames, out _), Is.False);
            Assert.That(CoopMovementInputPacketCodec.TryDecodePacket(new byte[3], out _, decodedFrames, out _), Is.False);
        }

        [Test]
        public void HostAuthority_KinematicParity_And_AntiSpeedhackClamps()
        {
            var authority = new CoopHostMovementAuthority();
            authority.RegisterSlot(2, new Vec3(0f, 0f, 0f));

            // 1. Slot spoofing attempt: packet claims slot 3 on authenticated slot 2 -> rejected!
            var spoofFrames = new[]
            {
                new CoopMovementInputFrame(1u, 0f, 1f, 0f, 0f, CoopMovementInputFlags.Sprint)
            };
            byte[] pkt = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            Assert.That(CoopMovementInputPacketCodec.TryEncodePacket(3, spoofFrames, pkt, out int len), Is.True);
            Assert.That(authority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(pkt, 0, len), out _), Is.False);
            Assert.That(authority.GetSpoofedSlotRejectedCount(2), Is.EqualTo(1L));

            // 2. Client claims Overdrive + non-Downed + huge DeltaTime=0.1s while Host says Downed & no Overdrive.
            authority.SetAuthoritativeModifiers(2, isDowned: true, hasOverdrive: false, hasPowerSurge: false, isBandaging: false);
            var exploitFrames = new[]
            {
                new CoopMovementInputFrame(
                    1u,
                    moveX: 1f,
                    moveZ: 1f,
                    yawDeg: 0f,
                    pitchDeg: 0f,
                    flags: CoopMovementInputFlags.Sprint | CoopMovementInputFlags.HasOverdrive | CoopMovementInputFlags.Jump,
                    deltaTime: 0.1f)
            };
            Assert.That(CoopMovementInputPacketCodec.TryEncodePacket(2, exploitFrames, pkt, out len), Is.True);
            Assert.That(authority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(pkt, 0, len), out int applied), Is.True);
            Assert.That(applied, Is.EqualTo(1));

            Assert.That(authority.TryGetAuthoritativeState(2, out CoopPredictedState downedState, out uint ackTick), Is.True);
            Assert.That(ackTick, Is.EqualTo(1u));
            float expectedMaxDownedDist = CoopMovementTuning.Default.DownedSpeed * CoopSnapshotCodec.FixedTickStepSeconds + 0.001f;
            Assert.That(downedState.Position.Length, Is.LessThanOrEqualTo(expectedMaxDownedDist),
                "Host must ignore spoofed Sprint/Overdrive/DeltaTime flags when player is Downed.");
            Assert.That(downedState.Position.Y, Is.EqualTo(0f).Within(0.0001f),
                "Downed player must not be allowed to jump.");

            // 3. Direct speedhack / teleport displacement clamping via ValidateAndClampMove.
            Vec3 clamped = CoopPlayerKinematicSimulator.ValidateAndClampMove(
                new Vec3(0f, 0f, 0f),
                new Vec3(50f, 0f, 0f),
                CoopSnapshotCodec.FixedTickStepSeconds,
                maxAllowedHorizontalSpeed: 5.4f,
                externalKnockbackHorizSpeed: 0f,
                CoopMovementTuning.Default,
                out CoopSpeedClampResult clampResult);

            Assert.That(clampResult.WasHorizontalClamped, Is.True);
            float maxStep = 5.4f * CoopMovementTuning.Default.SpeedhackToleranceMultiplier * CoopSnapshotCodec.FixedTickStepSeconds;
            Assert.That(clamped.X, Is.EqualTo(maxStep).Within(0.0005f));

            // 4. Arena bounds clamp (+/- 160m).
            Vec3 arenaClamped = CoopPlayerKinematicSimulator.ValidateAndClampMove(
                new Vec3(159.95f, 0f, 0f),
                new Vec3(160.25f, 0f, 0f),
                CoopSnapshotCodec.FixedTickStepSeconds,
                maxAllowedHorizontalSpeed: 10f,
                externalKnockbackHorizSpeed: 0f,
                CoopMovementTuning.Default,
                out CoopSpeedClampResult boundsResult);
            Assert.That(boundsResult.WasBoundsClamped, Is.True);
            Assert.That(arenaClamped.X, Is.EqualTo(CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
        }

        [Test]
        public void Reconciliation_ErrorThresholds_IgnoreBelow8cm_ReplaySmoothBetween8cmAnd250cm_SnapAbove250cm()
        {
            var engine = new CoopClientPredictionEngine();
            engine.Reset(new Vec3(0f, 0f, 0f));

            // Predict ticks 1..5 moving forward.
            for (uint t = 1u; t <= 5u; t++)
            {
                engine.RecordAndPredict(new CoopMovementInputFrame(t, 0f, 1f, 0f, 0f, CoopMovementInputFlags.None));
            }

            Assert.That(engine.History.TryGetState(2u, out CoopPredictedState pred2), Is.True);
            Vec3 prePos = engine.CurrentState.Position;

            // Case A: Error < 0.08m (0.05m) -> Ignore deadzone!
            CoopReconciliationResult ignoreRes = engine.ReconcileWithHost(2u, pred2.Position + new Vec3(0.05f, 0f, 0f));
            Assert.That(ignoreRes.Action, Is.EqualTo(CoopReconciliationAction.IgnoredWithinDeadzone));
            Assert.That(engine.CurrentState.Position, Is.EqualTo(prePos));
            Assert.That(engine.VisualSmoothing.IsSmoothingActive, Is.False);

            // Duplicate / stale ackTick <= 2 must be rejected cleanly.
            CoopReconciliationResult staleRes = engine.ReconcileWithHost(2u, pred2.Position + new Vec3(1.0f, 0f, 0f));
            Assert.That(staleRes.Action, Is.EqualTo(CoopReconciliationAction.None));
            Assert.That(engine.StaleAckRejectedCount, Is.EqualTo(1L));

            // Case B: 0.08m <= Error <= 2.50m (0.60m) -> Replay + Visual Smooth!
            Assert.That(engine.History.TryGetState(3u, out CoopPredictedState pred3), Is.True);
            Vec3 preReplayPos = engine.CurrentState.Position;
            CoopReconciliationResult smoothRes = engine.ReconcileWithHost(3u, pred3.Position + new Vec3(0.60f, 0f, 0f));
            Assert.That(smoothRes.Action, Is.EqualTo(CoopReconciliationAction.ReplayAndSmooth));
            Assert.That(smoothRes.ReplayedTickCount, Is.EqualTo(2), "Ticks 4 and 5 must be replayed after ackTick=3.");
            Assert.That(engine.CurrentState.Position.X, Is.EqualTo(preReplayPos.X + 0.60f).Within(0.002f));
            Assert.That(engine.VisualSmoothing.CurrentWorldOffset.X, Is.EqualTo(-0.60f).Within(0.002f),
                "Visual offset must exactly cancel physics teleport on frame 0.");

            // Case C: Error > 2.50m (2.60m) -> Hard Snap!
            Assert.That(engine.History.TryGetState(4u, out CoopPredictedState pred4), Is.True);
            Vec3 snapTarget = pred4.Position + new Vec3(2.60f, 0f, 0f);
            CoopReconciliationResult snapRes = engine.ReconcileWithHost(4u, snapTarget);
            Assert.That(snapRes.Action, Is.EqualTo(CoopReconciliationAction.HardSnap));
            Assert.That(engine.CurrentState.Position, Is.EqualTo(snapTarget));
            Assert.That(engine.VisualSmoothing.IsSmoothingActive, Is.False);
            Assert.That(engine.History.Count, Is.EqualTo(0));
        }

        [Test]
        public void VisualSmoothingOffset_ConvergesSmoothlyWithin80ms_AndClampsMaxOffset()
        {
            var smoothing = new CoopVisualSmoothingOffset(CoopPredictionConstants.VisualSmoothingDurationSeconds);
            smoothing.AccumulateOffset(new Vec3(-5.0f, 0f, 0f));
            Assert.That(smoothing.CurrentWorldOffset.Length, Is.EqualTo(CoopPredictionConstants.HardSnapThresholdMeters).Within(0.0001f),
                "Accumulated visual smoothing offset must never exceed HardSnapThresholdMeters.");

            smoothing.Reset();
            smoothing.AccumulateOffset(new Vec3(-1.0f, 0f, 0f));
            Assert.That(smoothing.IsSmoothingActive, Is.True);

            // Step 40 ms (half of 0.08s window) -> still visibly smoothing, monotonic decay.
            Vec3 mid = smoothing.Step(0.04f);
            Assert.That(Math.Abs(mid.X), Is.GreaterThan(0.15f).And.LessThan(0.50f));

            // Step remaining 40 ms (total 80 ms) -> >=95% converged.
            Vec3 end = smoothing.Step(0.04f);
            Assert.That(Math.Abs(end.X), Is.LessThanOrEqualTo(0.055f));

            // Continue stepping to reach snap-to-zero epsilon.
            for (int i = 0; i < 10; i++)
                smoothing.Step(0.016f);

            Assert.That(smoothing.IsSmoothingActive, Is.False);
            Assert.That(smoothing.CurrentWorldOffset, Is.EqualTo(new Vec3(0f, 0f, 0f)));
        }

        [Test]
        public void EndToEnd_150msRtt_2PercentLoss_300TickKitingLoop_MaintainsCrispPredictionUnder80Kbps()
        {
            var clientEngine = new CoopClientPredictionEngine();
            clientEngine.Reset(new Vec3(0f, 0f, 0f));

            var hostAuthority = new CoopHostMovementAuthority();
            hostAuthority.RegisterSlot(2, new Vec3(0f, 0f, 0f));

            // 150ms RTT + 12ms jitter + 2% packet loss in BOTH directions.
            var clientToHostPipe = new SimulatedNetworkChannel(rttMs: 150f, jitterMs: 12f, packetLossRate: 0.02f, seed: 4242);
            var hostToClientPipe = new SimulatedNetworkChannel(rttMs: 150f, jitterMs: 12f, packetLossRate: 0.02f, seed: 8484);

            var snapshotFilter = new CoopSnapshotSequenceFilter();
            var rxPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var rxZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
            var snapshotPlayersScratch = new List<PlayerSnapshotState>(1);
            var emptyZombies = new List<ZombieReplicationState>(0);

            byte[] inputTxBuf = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            byte[] snapTxBuf = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            const float dt = CoopSnapshotCodec.FixedTickStepSeconds;

            int totalSnaps = 0;
            for (uint tick = 1u; tick <= 300u; tick++)
            {
                // Legal player kiting (circle-strafe + sprint)
                float yaw = (tick * 4f) % 360f;
                var frame = new CoopMovementInputFrame(
                    tick,
                    moveX: (tick % 60u < 30u) ? 0.6f : -0.6f,
                    moveZ: 1.0f,
                    yawDeg: yaw,
                    pitchDeg: -4f,
                    flags: CoopMovementInputFlags.Sprint);

                clientEngine.RecordAndPredict(in frame);
                Assert.That(clientEngine.TryBuildRedundantInputPacket(2, inputTxBuf, out int inputLen), Is.True);
                clientToHostPipe.SendUnreliable(new ReadOnlySpan<byte>(inputTxBuf, 0, inputLen));

                clientToHostPipe.AdvanceTime(dt);
                hostToClientPipe.AdvanceTime(dt);

                while (clientToHostPipe.TryReceive(out byte[] rxInput, out int rxInputLen))
                {
                    hostAuthority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(rxInput, 0, rxInputLen), out _);
                }

                if (hostAuthority.TryGetAuthoritativeState(2, out CoopPredictedState hostAuth, out uint ackTick))
                {
                    snapshotPlayersScratch.Clear();
                    snapshotPlayersScratch.Add(new PlayerSnapshotState(
                        slot: 2,
                        posX: hostAuth.Position.X,
                        posY: hostAuth.Position.Y,
                        posZ: hostAuth.Position.Z,
                        yawDeg: hostAuth.YawDeg,
                        pitchDeg: hostAuth.PitchDeg,
                        stance: 1,
                        activeWeaponSlot: 0,
                        isDowned: false,
                        ackInputTickLow: (byte)(ackTick & 0xFFu),
                        hasAckInputTick: ackTick > 0u));

                    CoopSnapshotCodec.EncodeSnapshotWithHealth(
                        tick,
                        snapshotPlayersScratch,
                        emptyZombies,
                        snapTxBuf,
                        out int snapLen);
                    Assert.That(snapLen, Is.LessThanOrEqualTo(CoopSnapshotCodec.MaxSnapshotWithHealthBytes));
                    hostToClientPipe.SendUnreliable(new ReadOnlySpan<byte>(snapTxBuf, 0, snapLen));
                }

                while (hostToClientPipe.TryReceive(out byte[] rxSnap, out int rxSnapLen))
                {
                    if (snapshotFilter.TryDecodeMonotonic(
                        new ReadOnlySpan<byte>(rxSnap, 0, rxSnapLen),
                        rxPlayers,
                        rxZombies,
                        out _) == CoopSnapshotDecodeStatus.Accepted &&
                        rxPlayers.Count == 1)
                    {
                        PlayerSnapshotState p = rxPlayers[0];
                        if (p.HasAckInputTick &&
                            clientEngine.History.TryResolveAckTickFromLowByte(p.AckInputTickLow, out uint resolvedAck))
                        {
                            CoopReconciliationResult res = clientEngine.ReconcileWithHost(
                                resolvedAck,
                                new Vec3(p.PosX, p.PosY, p.PosZ));
                            if (res.Action == CoopReconciliationAction.HardSnap)
                                totalSnaps++;
                        }
                    }
                }
            }

            // Drain final in-flight packets over 250ms.
            for (int d = 0; d < 8; d++)
            {
                clientToHostPipe.AdvanceTime(dt);
                hostToClientPipe.AdvanceTime(dt);
                while (clientToHostPipe.TryReceive(out byte[] rxInput, out int rxInputLen))
                    hostAuthority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(rxInput, 0, rxInputLen), out _);
            }

            Assert.That(totalSnaps, Is.EqualTo(0), "Legal kiting under 150ms RTT + 2% loss must cause ZERO hard snaps.");
            Assert.That(hostAuthority.GetSpeedViolationCount(2), Is.EqualTo(0L));
            Assert.That(hostAuthority.GetLastProcessedInputTick(2), Is.EqualTo(300u),
                "All 300 ticks must arrive safely via 3-frame redundant input packets despite 2% loss.");
            Assert.That(clientEngine.LastObservedErrorMeters, Is.LessThan(CoopPredictionConstants.IgnoreThresholdMeters),
                "Quantized snapshot rounding error (~4.9mm) must stay strictly below 0.08m deadzone.");

            BandwidthTelemetryReport clientInTelemetry = clientToHostPipe.GetTelemetry();
            BandwidthTelemetryReport hostOutTelemetry = hostToClientPipe.GetTelemetry();
            double combinedKbps = clientInTelemetry.KilobytesPerSecond + hostOutTelemetry.KilobytesPerSecond;
            Assert.That(combinedKbps, Is.LessThanOrEqualTo(CoopSnapshotCodec.BandwidthBudgetKilobytesPerSecond),
                $"Combined input+snapshot bandwidth ({combinedKbps:F2} KB/s) must remain well under 80 KB/s.");
        }
    }
}
