using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopSnapshotIntegrationEditModeTests
    {
        [Test]
        public void S021_CoopSnapshotBroadcaster_MatchesAuthoritativeContract()
        {
            Type broadcasterType = typeof(CoopSnapshotBroadcaster);
            Assert.IsTrue(broadcasterType.IsPublic, "CoopSnapshotBroadcaster must be public.");
            Assert.IsTrue(broadcasterType.IsSealed, "CoopSnapshotBroadcaster must be sealed.");
            Assert.IsTrue(typeof(MonoBehaviour).IsAssignableFrom(broadcasterType),
                "CoopSnapshotBroadcaster must inherit MonoBehaviour.");

            FieldInfo txBufferField = broadcasterType.GetField(
                "_txBuffer",
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(txBufferField, "CoopSnapshotBroadcaster must declare private readonly byte[] _txBuffer.");
            Assert.IsTrue(txBufferField.IsPrivate, "_txBuffer must be private.");
            Assert.IsTrue(txBufferField.IsInitOnly, "_txBuffer must be readonly.");
            Assert.AreEqual(typeof(byte[]), txBufferField.FieldType, "_txBuffer must be byte[].");

            MethodInfo tickBroadcastMethod = broadcasterType.GetMethod(
                nameof(CoopSnapshotBroadcaster.TickBroadcast),
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: new[] { typeof(uint) },
                modifiers: null);
            Assert.IsNotNull(tickBroadcastMethod,
                "CoopSnapshotBroadcaster must define public void TickBroadcast(uint serverTick).");
            Assert.AreEqual(typeof(void), tickBroadcastMethod.ReturnType,
                "TickBroadcast(uint serverTick) must return void.");

            var tempGo = new GameObject("S021_EditMode_BroadcasterContract");
            try
            {
                var broadcaster = tempGo.AddComponent<CoopSnapshotBroadcaster>();
                var txBuffer = txBufferField.GetValue(broadcaster) as byte[];
                Assert.IsNotNull(txBuffer, "_txBuffer must be initialized on component creation.");
                Assert.AreEqual(531, txBuffer.Length, "_txBuffer must be pre-allocated to exact 531-byte v2 ceiling.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tempGo);
            }
        }

        [Test]
        public void S021_BroadcasterAndReceiver_RoundTrip531BAndRejectOutOfOrderOverLoopback()
        {
            var loopback = new LocalLoopbackTransportAdapter(
                rttMs: 0f,
                jitterMs: 0f,
                packetLossRate: 0f,
                simulatedConnectedPlayers: 4);
            loopback.StartHost();

            var broadcasterGo = new GameObject("S021_EditMode_Broadcaster");
            var receiverGo = new GameObject("S021_EditMode_Receiver");

            try
            {
                var broadcaster = broadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
                var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();

                broadcaster.Bind(loopback);
                receiver.Bind(loopback);

                var players = BuildSyntheticPlayers(4, posOffset: 0f);
                var zombies = BuildSyntheticZombies(40, posOffset: 0f);

                int bytesSent = broadcaster.TickBroadcast(10u, players, zombies);
                Assert.AreEqual(531, bytesSent, "4P + 40 zombies v2 snapshot must encode to exact 531 bytes.");

                loopback.Pump(1f / 30f);
                int accepted = receiver.PollIncomingSnapshots(1.0 / 30.0);

                Assert.AreEqual(1, accepted);
                Assert.IsTrue(receiver.HasReceivedSnapshot);
                Assert.AreEqual(10u, receiver.LastAcceptedTick);
                Assert.AreEqual(531, receiver.LastAcceptedBytes);
                Assert.AreEqual(4, receiver.LatestPlayers.Count);
                Assert.AreEqual(40, receiver.LatestZombies.Count);

                float expectedPlayer1X = receiver.LatestPlayers[0].PosX;
                int expectedZombie1Id = receiver.LatestZombies[0].EntityId;
                float expectedZombie1X = receiver.LatestZombies[0].PosX;

                byte[] scratch = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];

                var altPlayers = BuildSyntheticPlayers(4, posOffset: 25f);
                var altZombies = BuildSyntheticZombies(40, posOffset: 25f);

                CoopSnapshotCodec.EncodeSnapshotWithHealth(10u, altPlayers, altZombies, new Span<byte>(scratch), out int dupLen);
                CoopSnapshotDecodeStatus dupStatus = receiver.TryIngestRawSnapshot(
                    new ReadOnlySpan<byte>(scratch, 0, dupLen),
                    out _);
                Assert.AreEqual(CoopSnapshotDecodeStatus.RejectedDuplicate, dupStatus);

                CoopSnapshotCodec.EncodeSnapshotWithHealth(9u, altPlayers, altZombies, new Span<byte>(scratch), out int staleLen);
                CoopSnapshotDecodeStatus staleStatus = receiver.TryIngestRawSnapshot(
                    new ReadOnlySpan<byte>(scratch, 0, staleLen),
                    out _);
                Assert.AreEqual(CoopSnapshotDecodeStatus.RejectedStale, staleStatus);

                Assert.AreEqual(2L, receiver.RejectedOutOfOrderCount);
                Assert.AreEqual(10u, receiver.LastAcceptedTick);
                Assert.AreEqual(4, receiver.LatestPlayers.Count);
                Assert.AreEqual(40, receiver.LatestZombies.Count);
                Assert.AreEqual(expectedPlayer1X, receiver.LatestPlayers[0].PosX);
                Assert.AreEqual(expectedZombie1Id, receiver.LatestZombies[0].EntityId);
                Assert.AreEqual(expectedZombie1X, receiver.LatestZombies[0].PosX);
            }
            finally
            {
                loopback.Disconnect();
                UnityEngine.Object.DestroyImmediate(broadcasterGo);
                UnityEngine.Object.DestroyImmediate(receiverGo);
            }
        }

        [Test]
        public void S021_NgoTransportAdapter_SnapshotChannelAndCountersAreDefined()
        {
#if LS_HAS_NGO
            Assert.AreEqual("LS.Coop.Snapshot.v2", NgoTransportAdapter.SnapshotChannelName);

            Type adapterType = typeof(NgoTransportAdapter);
            AssertReadOnlyLongProperty(adapterType, nameof(NgoTransportAdapter.TotalSnapshotPacketsSent));
            AssertReadOnlyLongProperty(adapterType, nameof(NgoTransportAdapter.TotalSnapshotBytesSent));
            AssertReadOnlyLongProperty(adapterType, nameof(NgoTransportAdapter.TotalSnapshotPacketsReceived));
            AssertReadOnlyLongProperty(adapterType, nameof(NgoTransportAdapter.TotalSnapshotBytesReceived));
            AssertReadOnlyLongProperty(adapterType, nameof(NgoTransportAdapter.RejectedSpoofedSnapshotPackets));
#else
            Assert.Fail("LS_HAS_NGO compiler define must be active in S021.");
#endif
        }

        [Test]
        public void S021_MatchController_Fixed30HzStepDrivesBroadcasterWithZeroSteadyStateGc()
        {
            var matchGo = new GameObject("S021_EditMode_MatchController");
            var loopback = new LocalLoopbackTransportAdapter(
                rttMs: 0f,
                jitterMs: 0f,
                packetLossRate: 0f,
                simulatedConnectedPlayers: 1);
            loopback.StartHost();

            try
            {
                var matchController = matchGo.AddComponent<CoopZombieMatchController>();
                matchController.BindTransport(loopback, ownTransportLifetime: true);

                Assert.IsNotNull(matchController.SnapshotBroadcaster);

                // Warm up one fixed 30 Hz step before measuring steady-state GC.
                matchController.StepFixedNetworkSimulation(1f / 30f);

                uint tickBefore = matchController.CurrentServerTick;
                long snapshotsBefore = matchController.SnapshotBroadcaster.TotalSnapshotsSent;

                long gcBefore = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 30; i++)
                {
                    matchController.StepFixedNetworkSimulation(1f / 30f);
                }
                long gcAfter = GC.GetAllocatedBytesForCurrentThread();

                Assert.AreEqual(tickBefore + 30u, matchController.CurrentServerTick,
                    "CurrentServerTick must advance by 30 ticks across 30 fixed 30 Hz steps.");
                Assert.AreEqual(snapshotsBefore + 30L, matchController.SnapshotBroadcaster.TotalSnapshotsSent,
                    "SnapshotBroadcaster.TotalSnapshotsSent must advance by 30 across 30 fixed 30 Hz steps.");
                Assert.AreEqual(0L, gcAfter - gcBefore,
                    "Steady-state 30 Hz StepFixedNetworkSimulation + SnapshotBroadcaster must allocate 0 bytes.");
            }
            finally
            {
                loopback.Disconnect();
                UnityEngine.Object.DestroyImmediate(matchGo);
            }
        }

#if LS_HAS_NGO
        private static void AssertReadOnlyLongProperty(Type type, string propertyName)
        {
            PropertyInfo prop = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(prop, $"Missing public property {propertyName} on {type.Name}.");
            Assert.AreEqual(typeof(long), prop.PropertyType, $"{propertyName} must return long.");
            Assert.IsTrue(prop.CanRead, $"{propertyName} must be readable.");
            Assert.IsNull(prop.GetSetMethod(nonPublic: false), $"{propertyName} must not expose a public setter.");
        }
#endif

        private static List<PlayerSnapshotState> BuildSyntheticPlayers(int count, float posOffset)
        {
            var players = new List<PlayerSnapshotState>(count);
            for (int i = 1; i <= count; i++)
            {
                players.Add(new PlayerSnapshotState(
                    slot: (byte)i,
                    posX: posOffset + i * 2.5f,
                    posY: 0.25f,
                    posZ: -i * 1.5f,
                    yawDeg: (i * 45f) % 360f,
                    pitchDeg: -4f,
                    stance: (byte)(i % 4),
                    activeWeaponSlot: (byte)(i % 3),
                    isDowned: i == 4));
            }
            return players;
        }

        private static List<ZombieReplicationState> BuildSyntheticZombies(int count, float posOffset)
        {
            var zombies = new List<ZombieReplicationState>(count);
            for (int i = 1; i <= count; i++)
            {
                zombies.Add(new ZombieReplicationState(
                    entityId: i,
                    archetype: (ZombieArchetype)(i % 6),
                    posX: posOffset + (i - 20) * 1.5f,
                    posY: 0f,
                    posZ: (i % 8) * 2.25f,
                    yawDeg: (i * 17f) % 360f,
                    animState: ZombieAnimState.Run,
                    dismemberMask: (byte)(i % 16),
                    healthRatioByte: (byte)(150 + (i % 100))));
            }
            return zombies;
        }
    }
}
