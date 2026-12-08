using System;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopTransportAdapterEditModeTests
    {
        [Test]
        public void S020_LsHasNgoDefine_AndNgoTransportAdapterContract_AreValid()
        {
#if LS_HAS_NGO
            Type adapterType = typeof(NgoTransportAdapter);
            Assert.IsTrue(typeof(ICoopNetworkTransport).IsAssignableFrom(adapterType),
                "NgoTransportAdapter must implement ICoopNetworkTransport.");

            MethodInfo sendSnap = adapterType.GetMethod(
                nameof(NgoTransportAdapter.SendUnreliableSnapshot),
                new[] { typeof(ReadOnlySpan<byte>) });
            MethodInfo sendCmd = adapterType.GetMethod(
                nameof(NgoTransportAdapter.SendReliableCommand),
                new[] { typeof(ReadOnlySpan<byte>) });
            MethodInfo sendHb = adapterType.GetMethod(
                nameof(NgoTransportAdapter.SendHeartbeat),
                new[] { typeof(int) });

            Assert.IsNotNull(sendSnap, "SendUnreliableSnapshot(ReadOnlySpan<byte>) must exist on NgoTransportAdapter.");
            Assert.IsNotNull(sendCmd, "SendReliableCommand(ReadOnlySpan<byte>) must exist on NgoTransportAdapter.");
            Assert.IsNotNull(sendHb, "SendHeartbeat(int) must exist on NgoTransportAdapter.");
#else
            Assert.Fail("LS_HAS_NGO compiler define must be active in S020.");
#endif
        }

        [Test]
        public void S020_LocalLoopbackTransportAdapter_EnforcesZeroSocketSoloParityContract()
        {
            var loopback = new LocalLoopbackTransportAdapter(
                rttMs: 0f,
                jitterMs: 0f,
                packetLossRate: 0f,
                simulatedConnectedPlayers: 1);

            loopback.StartHost();
            Assert.AreEqual(TransportMode.LocalLoopback, loopback.Mode);
            Assert.IsTrue(loopback.IsHost);
            Assert.IsTrue(loopback.IsConnected);
            Assert.AreEqual(1, loopback.ConnectedPlayerCount);
            Assert.AreEqual(0UL, loopback.LocalClientId);
            Assert.AreEqual(1, loopback.LocalPlayerSlot);

            byte[] snapPayload = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
            var players = new[] { new PlayerSnapshotState(1, 3.5f, 0.2f, -4.0f, 90f, 0f, 0, 0, false) };
            var zombies = new[] { new ZombieReplicationState(7, ZombieArchetype.Runner, 10f, 0f, 5f, 180f, ZombieAnimState.Run, 0, 255) };
            CoopSnapshotCodec.EncodeSnapshotWithHealth(12, players, zombies, snapPayload, out int snapLen);

            loopback.SendUnreliableSnapshot(new ReadOnlySpan<byte>(snapPayload, 0, snapLen));
            loopback.Pump(1f / 30f);

            byte[] rxSnap = new byte[CoopTransportFrameCodec.MaxSnapshotFrameBytes];
            Assert.IsTrue(loopback.TryDequeueRawSnapshot(rxSnap, out int bytesRead, out ulong senderClientId));
            Assert.AreEqual(snapLen, bytesRead);
            Assert.AreEqual(0UL, senderClientId);

            byte[] cmdBuf = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            Span<byte> body = stackalloc byte[4];
            CoopTransportFrameCodec.EncodeEscrowSpendBody(250, body, out int bodyLen);
            CoopTransportFrameCodec.EncodeCommandEnvelope(
                CoopReliableCommandKind.EscrowSpend,
                1,
                1001L,
                body.Slice(0, bodyLen),
                cmdBuf,
                out int cmdLen);

            loopback.SendReliableCommand(new ReadOnlySpan<byte>(cmdBuf, 0, cmdLen));

            byte[] rxCmd = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            Assert.IsTrue(loopback.TryDequeueReliableCommand(rxCmd, out int cmdBytesRead, out _));
            Assert.AreEqual(cmdLen, cmdBytesRead);
            Assert.IsTrue(loopback.GetTelemetry().Meets80KbpsBudget);

            CoopTransportPeerEvent? disconnectEvt = null;
            loopback.PeerDisconnected += evt => disconnectEvt = evt;
            loopback.SimulatePeerConnected(99UL, 2);
            Assert.AreEqual(2, loopback.ConnectedPlayerCount);
            loopback.SimulatePeerDisconnect(99UL, CoopDisconnectReason.HeartbeatTimeout, "HeartbeatTimeout");
            Assert.IsTrue(disconnectEvt.HasValue);
            Assert.AreEqual(CoopDisconnectReason.HeartbeatTimeout, disconnectEvt.Value.DisconnectReason);
            Assert.AreEqual(1, loopback.ConnectedPlayerCount);

            loopback.Disconnect();
            Assert.IsFalse(loopback.IsConnected);
        }

        [Test]
        public void S020_CoopNgoRpcDispatcher_DefinesUnifiedNgo2xRpcMethods()
        {
#if LS_HAS_NGO
            Type dispatcherType = typeof(CoopNgoRpcDispatcher);
            Assert.IsTrue(typeof(NetworkBehaviour).IsAssignableFrom(dispatcherType),
                "CoopNgoRpcDispatcher must inherit NetworkBehaviour.");

            AssertRpcMethod(dispatcherType, nameof(CoopNgoRpcDispatcher.SubmitCommandServerRpc), RpcDelivery.Reliable);
            AssertRpcMethod(dispatcherType, nameof(CoopNgoRpcDispatcher.BroadcastCommandClientRpc), RpcDelivery.Reliable);
            AssertRpcMethod(dispatcherType, nameof(CoopNgoRpcDispatcher.SendHeartbeatServerRpc), RpcDelivery.Unreliable);
            AssertRpcMethod(dispatcherType, nameof(CoopNgoRpcDispatcher.BroadcastHeartbeatClientRpc), RpcDelivery.Unreliable);
#else
            Assert.Fail("LS_HAS_NGO compiler define must be active in S020.");
#endif
        }

        [Test]
        public void S020_DomainAssembly_RemainsZeroEngineAndZeroNetcode()
        {
            Assembly domainAsm = typeof(ICoopNetworkTransport).Assembly;
            AssemblyName[] refs = domainAsm.GetReferencedAssemblies();
            for (int i = 0; i < refs.Length; i++)
            {
                string name = refs[i].Name ?? string.Empty;
                Assert.IsFalse(name.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase),
                    $"Domain assembly must not reference {name}.");
                Assert.IsFalse(name.StartsWith("UnityEditor", StringComparison.OrdinalIgnoreCase),
                    $"Domain assembly must not reference {name}.");
                Assert.IsFalse(name.StartsWith("Unity.Netcode", StringComparison.OrdinalIgnoreCase),
                    $"Domain assembly must not reference {name}.");
            }
        }

#if LS_HAS_NGO
        private static void AssertRpcMethod(Type type, string methodName, RpcDelivery expectedDelivery)
        {
            MethodInfo method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(method, $"Missing unified RPC method {methodName} on {type.Name}.");

            var rpcAttr = method.GetCustomAttribute<RpcAttribute>();
            Assert.IsNotNull(rpcAttr, $"{methodName} must carry NGO 2.x [Rpc] attribute.");
            Assert.AreEqual(expectedDelivery, rpcAttr.Delivery, $"{methodName} delivery mismatch.");
        }
#endif
    }
}
