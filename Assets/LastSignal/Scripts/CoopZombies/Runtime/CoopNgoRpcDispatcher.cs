using System;
using LastSignal.CoopZombies.Domain;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
#if LS_HAS_NGO
    /// <summary>
    /// Unified NGO 2.12.0 [Rpc] command and heartbeat dispatcher attached to PF_Net_CoopPlayer.
    /// Routes reliable commands and unreliable heartbeats into the active <see cref="NgoTransportAdapter"/>.
    /// </summary>
    public sealed class CoopNgoRpcDispatcher : NetworkBehaviour
    {
        public static CoopNgoRpcDispatcher ActiveDispatcher { get; private set; }

        private NgoTransportAdapter _boundTransport;

        public void BindTransport(NgoTransportAdapter adapter)
        {
            _boundTransport = adapter;
        }

        public override void OnNetworkSpawn()
        {
            if (ActiveDispatcher == null || IsOwner)
                ActiveDispatcher = this;

            if (_boundTransport == null
                && CoopNetworkBootstrap.Instance != null
                && CoopNetworkBootstrap.Instance.ActiveTransport is NgoTransportAdapter adapter)
            {
                _boundTransport = adapter;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (ActiveDispatcher == this)
                ActiveDispatcher = null;

            _boundTransport = null;
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitCommandServerRpc(byte[] commandPayload, RpcParams rpcParams = default)
        {
            if (commandPayload == null
                || commandPayload.Length == 0
                || commandPayload.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
            {
                return;
            }

            ResolveTransport()?.EnqueueCommandFromRpc(rpcParams.Receive.SenderClientId, commandPayload);
        }

        [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Server)]
        public void BroadcastCommandClientRpc(byte[] commandPayload, RpcParams rpcParams = default)
        {
            if (commandPayload == null
                || commandPayload.Length == 0
                || commandPayload.Length > CoopTransportFrameCodec.MaxReliableCommandBytes)
            {
                return;
            }

            ResolveTransport()?.EnqueueCommandFromRpc(NetworkManager.ServerClientId, commandPayload);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Everyone)]
        public void SendHeartbeatServerRpc(uint sequence, int tick, RpcParams rpcParams = default)
        {
            ResolveTransport()?.ReceiveHeartbeatFromRpc(rpcParams.Receive.SenderClientId, sequence, tick);
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable, InvokePermission = RpcInvokePermission.Server)]
        public void BroadcastHeartbeatClientRpc(uint sequence, int tick, RpcParams rpcParams = default)
        {
            ResolveTransport()?.ReceiveHeartbeatFromRpc(NetworkManager.ServerClientId, sequence, tick);
        }

        private NgoTransportAdapter ResolveTransport()
        {
            if (_boundTransport != null)
                return _boundTransport;

            return CoopNetworkBootstrap.Instance != null
                ? CoopNetworkBootstrap.Instance.ActiveTransport as NgoTransportAdapter
                : null;
        }
    }
#endif

    /// <summary>
    /// Transport-agnostic helper routing commands and heartbeats identically across Solo Loopback and NGO.
    /// </summary>
    public static class CoopUnifiedCommandDispatcher
    {
        public static void SendReliableCommand(ICoopNetworkTransport transport, ReadOnlySpan<byte> commandPayload)
        {
            if (transport == null || commandPayload.IsEmpty)
                return;

            transport.SendReliableCommand(commandPayload);
        }

        public static void SendReliableCommandViaRpcOrTransport(
            ICoopNetworkTransport transport,
            ReadOnlySpan<byte> commandPayload)
        {
            if (transport == null || commandPayload.IsEmpty)
                return;

#if LS_HAS_NGO
            if (transport is NgoTransportAdapter
                && CoopNgoRpcDispatcher.ActiveDispatcher != null
                && CoopNgoRpcDispatcher.ActiveDispatcher.IsSpawned
                && commandPayload.Length <= CoopTransportFrameCodec.MaxReliableCommandBytes)
            {
                byte[] copy = commandPayload.ToArray();
                if (transport.IsHost)
                    CoopNgoRpcDispatcher.ActiveDispatcher.BroadcastCommandClientRpc(copy);
                else
                    CoopNgoRpcDispatcher.ActiveDispatcher.SubmitCommandServerRpc(copy);
                return;
            }
#endif

            transport.SendReliableCommand(commandPayload);
        }

        public static void SendHeartbeat(ICoopNetworkTransport transport, int currentTick)
        {
            if (transport == null)
                return;

            transport.SendHeartbeat(currentTick);
        }
    }
}
