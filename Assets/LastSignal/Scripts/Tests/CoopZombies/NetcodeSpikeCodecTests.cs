using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class NetcodeSpikeCodecTests
    {
        [Test]
        public void SnapshotCodec_Roundtrips40ZombiesAnd4PlayersWithinPrecisionBounds()
        {
            var players = new List<PlayerSnapshotState>(4);
            for (int p = 1; p <= 4; p++)
            {
                players.Add(new PlayerSnapshotState((byte)p, p * 12.5f - 20f, 1.5f, -15f + p * 4f, p * 75f, -12.5f, 1, 2, p == 4));
            }

            var zombies = new List<ZombieReplicationState>(40);
            for (int i = 1; i <= 40; i++)
            {
                zombies.Add(new ZombieReplicationState(
                    i,
                    (ZombieArchetype)(i % 6),
                    (i - 20) * 3.1f,
                    0.5f,
                    (i % 8) * 6.2f - 24f,
                    (i * 19f) % 360f,
                    ZombieAnimState.Run,
                    (byte)(i % 16),
                    (byte)(150 + (i % 100))));
            }

            byte[] buffer = new byte[7 + CoopSnapshotCodec.MaxPlayers * 11 + CoopSnapshotCodec.MaxZombies * 12];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(1840, players, zombies, buffer, out int bytesWritten);

            Assert.That(bytesWritten, Is.EqualTo(531));

            var decodedPlayers = new List<PlayerSnapshotState>();
            var decodedZombies = new List<ZombieReplicationState>();
            bool ok = CoopSnapshotCodec.TryDecodeSnapshotWithHealth(buffer, bytesWritten, out int tick, decodedPlayers, decodedZombies);

            Assert.That(ok, Is.True);
            Assert.That(tick, Is.EqualTo(1840));
            Assert.That(decodedPlayers.Count, Is.EqualTo(4));
            Assert.That(decodedZombies.Count, Is.EqualTo(40));

            Assert.That(decodedPlayers[3].IsDowned, Is.True);
            Assert.That(Math.Abs(decodedPlayers[0].PosX - players[0].PosX), Is.LessThan(0.01f));
            Assert.That(decodedZombies[19].Archetype, Is.EqualTo(zombies[19].Archetype));
            Assert.That(decodedZombies[19].DismemberMask, Is.EqualTo(zombies[19].DismemberMask));
            Assert.That(Math.Abs(decodedZombies[19].PosX - zombies[19].PosX), Is.LessThan(0.01f));
        }

        [Test]
        public void SimulatedChannel_40ZombiesAt30HzStaysWellBelow80KbpsBudgetWithLoss()
        {
            var channel = new SimulatedNetworkChannel(rttMs: 100f, jitterMs: 12f, packetLossRate: 0.02f, seed: 42);
            var players = new List<PlayerSnapshotState>(4);
            var zombies = new List<ZombieReplicationState>(40);

            for (int p = 1; p <= 4; p++)
                players.Add(new PlayerSnapshotState((byte)p, p * 3f, 0f, -p * 2f, 90f, 0f, 0, 1, false));
            for (int z = 1; z <= 40; z++)
                zombies.Add(new ZombieReplicationState(z, ZombieArchetype.Shambler, z * 1.1f, 0f, z * -0.8f, 180f, ZombieAnimState.Run, 0, 255));

            byte[] buf = new byte[7 + CoopSnapshotCodec.MaxPlayers * 11 + CoopSnapshotCodec.MaxZombies * 12];
            var outP = new List<PlayerSnapshotState>();
            var outZ = new List<ZombieReplicationState>();

            int receivedCount = 0;
            const double tickStep = 1.0 / 30.0;
            for (int tick = 1; tick <= 300; tick++) // 10 seconds @ 30Hz
            {
                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, players, zombies, buf, out int written);
                channel.SendUnreliable(buf, written);
                channel.AdvanceTime(tickStep);
                while (channel.TryReceive(out byte[] pkt, out int len))
                {
                    if (CoopSnapshotCodec.TryDecodeSnapshotWithHealth(pkt, len, out _, outP, outZ))
                        receivedCount++;
                }
            }

            BandwidthTelemetryReport report = channel.GetTelemetry();
            Assert.That(report.TotalPacketsSent, Is.EqualTo(300L));
            Assert.That(report.TotalPacketsDropped, Is.GreaterThanOrEqualTo(1L));
            Assert.That(receivedCount, Is.GreaterThanOrEqualTo(280));
            Assert.That(report.Meets80KbpsBudget, Is.True);
            Assert.That(report.KilobytesPerSecond, Is.LessThan(20.0)); // ~15.56 KB/s expected
        }

        [Test]
        public void SnapshotCodec_FullHorizontalAndVerticalQuantizationSweeps_MeetPrecisionBounds()
        {
            float maxHorizontalError = 0f;
            for (float meters = -CoopSnapshotCodec.ArenaHalfExtentMeters;
                meters <= CoopSnapshotCodec.ArenaHalfExtentMeters;
                meters += 0.037f)
            {
                short quantized = CoopSnapshotCodec.QuantizeHorizontal(meters);
                float dequantized = CoopSnapshotCodec.DequantizeHorizontal(quantized);
                float error = Math.Abs(dequantized - meters);
                if (error > maxHorizontalError)
                    maxHorizontalError = error;
            }

            short maxCornerRaw = CoopSnapshotCodec.QuantizeHorizontal(CoopSnapshotCodec.ArenaHalfExtentMeters);
            short minCornerRaw = CoopSnapshotCodec.QuantizeHorizontal(-CoopSnapshotCodec.ArenaHalfExtentMeters);
            Assert.That(CoopSnapshotCodec.DequantizeHorizontal(maxCornerRaw), Is.EqualTo(CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(CoopSnapshotCodec.DequantizeHorizontal(minCornerRaw), Is.EqualTo(-CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(maxHorizontalError, Is.LessThanOrEqualTo(0.0025f));
            Assert.That(maxHorizontalError, Is.LessThan(0.0049f));

            float maxVerticalError = 0f;
            for (float meters = -CoopSnapshotCodec.VerticalHalfExtentMeters;
                meters <= CoopSnapshotCodec.VerticalHalfExtentMeters;
                meters += 0.017f)
            {
                short quantized = CoopSnapshotCodec.QuantizeVertical(meters);
                float dequantized = CoopSnapshotCodec.DequantizeVertical(quantized);
                float error = Math.Abs(dequantized - meters);
                if (error > maxVerticalError)
                    maxVerticalError = error;
            }

            short maxVertRaw = CoopSnapshotCodec.QuantizeVertical(CoopSnapshotCodec.VerticalHalfExtentMeters);
            short minVertRaw = CoopSnapshotCodec.QuantizeVertical(-CoopSnapshotCodec.VerticalHalfExtentMeters);
            Assert.That(CoopSnapshotCodec.DequantizeVertical(maxVertRaw), Is.EqualTo(CoopSnapshotCodec.VerticalHalfExtentMeters).Within(0.0001f));
            Assert.That(CoopSnapshotCodec.DequantizeVertical(minVertRaw), Is.EqualTo(-CoopSnapshotCodec.VerticalHalfExtentMeters).Within(0.0001f));
            Assert.That(maxVerticalError, Is.LessThanOrEqualTo(0.0010f));
        }

        [Test]
        public void SnapshotCodec_ClampsOutOfRangeCoordinates_AndSafelyHandlesNaNAndInfinity()
        {
            Assert.That(CoopSnapshotCodec.DequantizeHorizontal(CoopSnapshotCodec.QuantizeHorizontal(500f)),
                Is.EqualTo(CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(CoopSnapshotCodec.DequantizeHorizontal(CoopSnapshotCodec.QuantizeHorizontal(-500f)),
                Is.EqualTo(-CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(CoopSnapshotCodec.DequantizeVertical(CoopSnapshotCodec.QuantizeVertical(500f)),
                Is.EqualTo(CoopSnapshotCodec.VerticalHalfExtentMeters).Within(0.0001f));
            Assert.That(CoopSnapshotCodec.DequantizeVertical(CoopSnapshotCodec.QuantizeVertical(-500f)),
                Is.EqualTo(-CoopSnapshotCodec.VerticalHalfExtentMeters).Within(0.0001f));

            Assert.That(CoopSnapshotCodec.DequantizeHorizontal(CoopSnapshotCodec.QuantizeHorizontal(float.NaN)), Is.EqualTo(0f));
            Assert.That(CoopSnapshotCodec.DequantizeHorizontal(CoopSnapshotCodec.QuantizeHorizontal(float.PositiveInfinity)),
                Is.EqualTo(CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(CoopSnapshotCodec.DequantizeHorizontal(CoopSnapshotCodec.QuantizeHorizontal(float.NegativeInfinity)),
                Is.EqualTo(-CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));

            var players = new List<PlayerSnapshotState>
            {
                new PlayerSnapshotState(1, 500f, -500f, float.NaN, float.NaN, float.PositiveInfinity, 1, 2, false),
                new PlayerSnapshotState(2, float.PositiveInfinity, float.NegativeInfinity, -500f, float.NegativeInfinity, float.NegativeInfinity, 2, 1, true),
                new PlayerSnapshotState(3, float.NegativeInfinity, 500f, float.PositiveInfinity, float.PositiveInfinity, float.NaN, 0, 0, false)
            };

            var zombies = new List<ZombieReplicationState>
            {
                new ZombieReplicationState(101, ZombieArchetype.Runner, 500f, -500f, float.NaN, float.NaN, ZombieAnimState.Run, DismemberFlags.None, 200),
                new ZombieReplicationState(102, ZombieArchetype.Howler, float.PositiveInfinity, float.NegativeInfinity, -500f, float.PositiveInfinity, ZombieAnimState.Idle, DismemberFlags.Head, 100)
            };

            byte[] buffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(42u, players, zombies, buffer, out int bytesWritten);

            var decodedPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var decodedZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
            bool ok = CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                new ReadOnlySpan<byte>(buffer, 0, bytesWritten),
                out uint tick,
                decodedPlayers,
                decodedZombies);

            Assert.That(ok, Is.True);
            Assert.That(tick, Is.EqualTo(42u));
            Assert.That(decodedPlayers.Count, Is.EqualTo(3));
            Assert.That(decodedZombies.Count, Is.EqualTo(2));

            for (int i = 0; i < decodedPlayers.Count; i++)
            {
                PlayerSnapshotState p = decodedPlayers[i];
                Assert.That(float.IsNaN(p.PosX) || float.IsInfinity(p.PosX), Is.False);
                Assert.That(float.IsNaN(p.PosY) || float.IsInfinity(p.PosY), Is.False);
                Assert.That(float.IsNaN(p.PosZ) || float.IsInfinity(p.PosZ), Is.False);
                Assert.That(float.IsNaN(p.YawDeg) || float.IsInfinity(p.YawDeg), Is.False);
                Assert.That(float.IsNaN(p.PitchDeg) || float.IsInfinity(p.PitchDeg), Is.False);
                Assert.That(p.PosX, Is.InRange(-CoopSnapshotCodec.ArenaHalfExtentMeters, CoopSnapshotCodec.ArenaHalfExtentMeters));
                Assert.That(p.PosY, Is.InRange(-CoopSnapshotCodec.VerticalHalfExtentMeters, CoopSnapshotCodec.VerticalHalfExtentMeters));
                Assert.That(p.PosZ, Is.InRange(-CoopSnapshotCodec.ArenaHalfExtentMeters, CoopSnapshotCodec.ArenaHalfExtentMeters));
                Assert.That(p.PitchDeg, Is.InRange(-90f, 90f));
            }

            for (int i = 0; i < decodedZombies.Count; i++)
            {
                ZombieReplicationState z = decodedZombies[i];
                Assert.That(float.IsNaN(z.PosX) || float.IsInfinity(z.PosX), Is.False);
                Assert.That(float.IsNaN(z.PosY) || float.IsInfinity(z.PosY), Is.False);
                Assert.That(float.IsNaN(z.PosZ) || float.IsInfinity(z.PosZ), Is.False);
                Assert.That(float.IsNaN(z.YawDeg) || float.IsInfinity(z.YawDeg), Is.False);
                Assert.That(z.PosX, Is.InRange(-CoopSnapshotCodec.ArenaHalfExtentMeters, CoopSnapshotCodec.ArenaHalfExtentMeters));
                Assert.That(z.PosY, Is.InRange(-CoopSnapshotCodec.VerticalHalfExtentMeters, CoopSnapshotCodec.VerticalHalfExtentMeters));
                Assert.That(z.PosZ, Is.InRange(-CoopSnapshotCodec.ArenaHalfExtentMeters, CoopSnapshotCodec.ArenaHalfExtentMeters));
            }

            Assert.That(decodedPlayers[0].PosX, Is.EqualTo(CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(decodedPlayers[0].PosY, Is.EqualTo(-CoopSnapshotCodec.VerticalHalfExtentMeters).Within(0.0001f));
            Assert.That(decodedPlayers[0].PosZ, Is.EqualTo(0f));
            Assert.That(decodedPlayers[1].PosX, Is.EqualTo(CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(decodedPlayers[1].PosY, Is.EqualTo(-CoopSnapshotCodec.VerticalHalfExtentMeters).Within(0.0001f));
            Assert.That(decodedZombies[0].PosX, Is.EqualTo(CoopSnapshotCodec.ArenaHalfExtentMeters).Within(0.0001f));
            Assert.That(decodedZombies[0].PosY, Is.EqualTo(-CoopSnapshotCodec.VerticalHalfExtentMeters).Within(0.0001f));
            Assert.That(decodedZombies[0].PosZ, Is.EqualTo(0f));
        }

        [Test]
        public void SnapshotCodec_YawWraparoundAndPitchBounds_RoundtripWithinQuantizationStep()
        {
            float[] yaws = { -45f, 0f, 360f, 725f };
            float[] expectedYaws = { 315f, 0f, 0f, 5f };
            float[] pitches = { -90f, 0f, 90f, -120f };
            float[] expectedPitches = { -90f, 0f, 90f, -90f };

            var players = new List<PlayerSnapshotState>(4);
            for (int i = 0; i < 4; i++)
            {
                players.Add(new PlayerSnapshotState((byte)(i + 1), 0f, 0f, 0f, yaws[i], pitches[i], 0, 0, false));
            }

            byte[] buffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(77u, players, Array.Empty<ZombieReplicationState>(), buffer, out int bytesWritten);

            var decodedPlayers = new List<PlayerSnapshotState>(4);
            var decodedZombies = new List<ZombieReplicationState>(0);
            bool ok = CoopSnapshotCodec.TryDecodeSnapshotWithHealth(new ReadOnlySpan<byte>(buffer, 0, bytesWritten), out uint tick, decodedPlayers, decodedZombies);

            Assert.That(ok, Is.True);
            Assert.That(tick, Is.EqualTo(77u));
            Assert.That(decodedPlayers.Count, Is.EqualTo(4));

            float maxYawHalfStep = (360f / 255f) * 0.5f + 0.01f;
            float maxPitchHalfStep = (180f / 255f) * 0.5f + 0.01f;

            for (int i = 0; i < 4; i++)
            {
                float yawDelta = Math.Abs(((decodedPlayers[i].YawDeg - expectedYaws[i] + 540f) % 360f) - 180f);
                Assert.That(yawDelta, Is.LessThanOrEqualTo(maxYawHalfStep));
                Assert.That(decodedPlayers[i].PitchDeg, Is.EqualTo(expectedPitches[i]).Within(maxPitchHalfStep));
            }

            // Also verify +120f pitch clamps to +90f.
            var clampPlus = new List<PlayerSnapshotState>
            {
                new PlayerSnapshotState(1, 0f, 0f, 0f, 725f, 120f, 0, 0, false)
            };
            CoopSnapshotCodec.EncodeSnapshotWithHealth(78u, clampPlus, Array.Empty<ZombieReplicationState>(), buffer, out bytesWritten);
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(new ReadOnlySpan<byte>(buffer, 0, bytesWritten), out _, decodedPlayers, decodedZombies), Is.True);
            Assert.That(decodedPlayers[0].PitchDeg, Is.EqualTo(90f).Within(0.0001f));
        }

        [Test]
        public void SnapshotCodec_AllArchetypesAnimStatesDismemberBitsAndHealthBytes_RoundtripExact()
        {
            ZombieArchetype[] archetypes =
            {
                ZombieArchetype.Shambler,
                ZombieArchetype.Runner,
                ZombieArchetype.Howler,
                ZombieArchetype.ArmoredRiot,
                ZombieArchetype.Stalker,
                ZombieArchetype.SignalHusk
            };

            ZombieAnimState[] animStates =
            {
                ZombieAnimState.Idle,
                ZombieAnimState.Walk,
                ZombieAnimState.Run,
                ZombieAnimState.Attack,
                ZombieAnimState.Stagger,
                ZombieAnimState.Crawl,
                ZombieAnimState.Dead,
                ZombieAnimState.TearBarricade,
                ZombieAnimState.SpecialTelegraph,
                ZombieAnimState.KickAttack,
                ZombieAnimState.Turn
            };

            byte[] dismemberBits =
            {
                DismemberFlags.Head,
                DismemberFlags.LArm,
                DismemberFlags.RArm,
                DismemberFlags.LLeg,
                DismemberFlags.RLeg
            };

            Assert.That(archetypes.Length, Is.EqualTo(6));
            Assert.That(animStates.Length, Is.EqualTo(11));
            Assert.That(dismemberBits.Length, Is.EqualTo(5));

            byte[] buffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var batch = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);
            var decodedPlayers = new List<PlayerSnapshotState>(CoopSnapshotCodec.MaxPlayers);
            var decodedZombies = new List<ZombieReplicationState>(CoopSnapshotCodec.MaxZombies);

            uint tick = 100u;
            for (int startHp = 0; startHp < 256; startHp += CoopSnapshotCodec.MaxZombies)
            {
                batch.Clear();
                int count = Math.Min(CoopSnapshotCodec.MaxZombies, 256 - startHp);
                for (int i = 0; i < count; i++)
                {
                    int globalIdx = startHp + i;
                    byte dismemberMask = globalIdx < dismemberBits.Length
                        ? dismemberBits[globalIdx]
                        : (byte)(globalIdx & DismemberFlags.ValidMask);

                    batch.Add(new ZombieReplicationState(
                        entityId: 1000 + globalIdx,
                        archetype: archetypes[globalIdx % archetypes.Length],
                        posX: 1.0f,
                        posY: 0.5f,
                        posZ: -1.0f,
                        yawDeg: 90f,
                        animState: animStates[globalIdx % animStates.Length],
                        dismemberMask: dismemberMask,
                        healthRatioByte: (byte)globalIdx));
                }

                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, Array.Empty<PlayerSnapshotState>(), batch, buffer, out int bytesWritten);
                bool ok = CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                    new ReadOnlySpan<byte>(buffer, 0, bytesWritten),
                    out uint decodedTick,
                    decodedPlayers,
                    decodedZombies);

                Assert.That(ok, Is.True);
                Assert.That(decodedTick, Is.EqualTo(tick));
                Assert.That(decodedZombies.Count, Is.EqualTo(count));

                for (int i = 0; i < count; i++)
                {
                    Assert.That(decodedZombies[i].EntityId, Is.EqualTo(batch[i].EntityId));
                    Assert.That(decodedZombies[i].Archetype, Is.EqualTo(batch[i].Archetype));
                    Assert.That(decodedZombies[i].AnimState, Is.EqualTo(batch[i].AnimState));
                    Assert.That(decodedZombies[i].DismemberMask, Is.EqualTo(batch[i].DismemberMask));
                    Assert.That(decodedZombies[i].HealthRatioByte, Is.EqualTo(batch[i].HealthRatioByte));
                }

                tick++;
            }
        }

        [Test]
        public void SnapshotCodec_MalformedTruncatedWrongVersionOrOversizedPackets_ReturnFalseWithoutClobberingLists()
        {
            var sentinelPlayer = new PlayerSnapshotState(2, 11f, 2f, -9f, 90f, 10f, 1, 3, true);
            var sentinelZombie = new ZombieReplicationState(777, ZombieArchetype.ArmoredRiot, -5f, 0f, 12f, 180f, ZombieAnimState.Attack, DismemberFlags.LArm, 128);

            var playersOut = new List<PlayerSnapshotState> { sentinelPlayer };
            var zombiesOut = new List<ZombieReplicationState> { sentinelZombie };

            // Null and short buffers
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(null, 10, out _, playersOut, zombiesOut), Is.False);
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(new byte[6], 6, out _, playersOut, zombiesOut), Is.False);
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(ReadOnlySpan<byte>.Empty, out uint _, playersOut, zombiesOut), Is.False);

            // Build a valid 1P + 1Z v2 snapshot (7 + 11 + 12 = 30 bytes)
            byte[] validBuffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(
                55u,
                new[] { new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false) },
                new[] { new ZombieReplicationState(1, ZombieArchetype.Shambler, 0f, 0f, 0f, 0f, ZombieAnimState.Idle, 0, 255) },
                validBuffer,
                out int validLen);
            Assert.That(validLen, Is.EqualTo(30));

            // Truncated payload
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                new ReadOnlySpan<byte>(validBuffer, 0, validLen - 1), out _, playersOut, zombiesOut), Is.False);

            // Wrong protocol version (v1 instead of v2)
            byte[] wrongVersion = new byte[validLen];
            Array.Copy(validBuffer, wrongVersion, validLen);
            wrongVersion[6] = CoopSnapshotCodec.ProtocolVersionV1;
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                new ReadOnlySpan<byte>(wrongVersion), out _, playersOut, zombiesOut), Is.False);

            // Oversized player count
            byte[] oversizedPlayers = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            Array.Copy(validBuffer, oversizedPlayers, validLen);
            oversizedPlayers[4] = CoopSnapshotCodec.MaxPlayers + 1;
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                new ReadOnlySpan<byte>(oversizedPlayers), out _, playersOut, zombiesOut), Is.False);

            // Oversized zombie count
            byte[] oversizedZombies = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            Array.Copy(validBuffer, oversizedZombies, validLen);
            oversizedZombies[5] = CoopSnapshotCodec.MaxZombies + 1;
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                new ReadOnlySpan<byte>(oversizedZombies), out _, playersOut, zombiesOut), Is.False);

            // Length exceeding buffer length
            Assert.That(CoopSnapshotCodec.TryDecodeSnapshotWithHealth(validBuffer, validBuffer.Length + 1, out _, playersOut, zombiesOut), Is.False);

            // Existing lists must remain completely intact
            Assert.That(playersOut.Count, Is.EqualTo(1));
            Assert.That(playersOut[0], Is.EqualTo(sentinelPlayer));
            Assert.That(zombiesOut.Count, Is.EqualTo(1));
            Assert.That(zombiesOut[0], Is.EqualTo(sentinelZombie));
        }
    }
}
