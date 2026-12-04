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
    }
}
