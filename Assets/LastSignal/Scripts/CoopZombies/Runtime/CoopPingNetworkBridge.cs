using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
#if LS_HAS_NGO
    public struct TacticalPingNetMessage : INetworkSerializable, IEquatable<TacticalPingNetMessage>
    {
        public byte PlayerSlot;
        public byte PingType;
        public short QuantizedPosX;
        public short QuantizedPosY;
        public short QuantizedPosZ;
        public ushort TargetEntityId;

        public static TacticalPingNetMessage FromDomain(in TacticalPingPacket src)
        {
            return new TacticalPingNetMessage
            {
                PlayerSlot = src.PlayerSlot,
                PingType = src.PingType,
                QuantizedPosX = src.QuantizedPosX,
                QuantizedPosY = src.QuantizedPosY,
                QuantizedPosZ = src.QuantizedPosZ,
                TargetEntityId = src.TargetEntityId
            };
        }

        public TacticalPingPacket ToDomain()
        {
            return new TacticalPingPacket(
                PlayerSlot,
                PingType,
                QuantizedPosX,
                QuantizedPosY,
                QuantizedPosZ,
                TargetEntityId);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PlayerSlot);
            serializer.SerializeValue(ref PingType);
            serializer.SerializeValue(ref QuantizedPosX);
            serializer.SerializeValue(ref QuantizedPosY);
            serializer.SerializeValue(ref QuantizedPosZ);
            serializer.SerializeValue(ref TargetEntityId);
        }

        public bool Equals(TacticalPingNetMessage other)
        {
            return PlayerSlot == other.PlayerSlot
                && PingType == other.PingType
                && QuantizedPosX == other.QuantizedPosX
                && QuantizedPosY == other.QuantizedPosY
                && QuantizedPosZ == other.QuantizedPosZ
                && TargetEntityId == other.TargetEntityId;
        }

        public override bool Equals(object obj) => obj is TacticalPingNetMessage other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot;
                hash = (hash * 397) ^ PingType;
                hash = (hash * 397) ^ QuantizedPosX;
                hash = (hash * 397) ^ QuantizedPosY;
                hash = (hash * 397) ^ QuantizedPosZ;
                hash = (hash * 397) ^ TargetEntityId;
                return hash;
            }
        }
    }
#endif

    /// <summary>
    /// S035 WP-04: Host-authoritative tactical ping network bridge (max 3 pings / 4.0s per slot).
    /// Isolates Unity NGO 2.12.0 RPCs inside #if LS_HAS_NGO with 100% Solo LocalLoopback parity.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopPingNetworkBridge : NetworkBehaviour
#else
    public sealed class CoopPingNetworkBridge : MonoBehaviour
#endif
    {
        public static CoopPingNetworkBridge ActiveBridge { get; private set; }

        private static readonly List<CoopPingNetworkBridge> SpawnedBridges = new List<CoopPingNetworkBridge>(8);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ActiveBridge = null;
            SpawnedBridges.Clear();
        }

        private readonly TacticalPingRateLimiter _rateLimiter = new TacticalPingRateLimiter();
        private readonly byte[] _wireScratch = new byte[TacticalPingPacket.ByteSize];

        private CoopWorldPingMarkerPool _markerPool;
        private CoopPriorityAudioDirector _audioDirector;
        private CoopZombiesHud _hud;
        private Transform _listenerTransform;
        private Func<ulong, int> _clientSlotResolver;
        private Func<float> _timeProvider;
        private bool _isStandaloneBound;
        private bool _isStandaloneHost;

        public TacticalPingRateLimiter RateLimiter => _rateLimiter;
        public int AcceptedBroadcastCount { get; private set; }
        public int RejectedSpamCount { get; private set; }
        public int ReceivedPingCount { get; private set; }
        public bool HasReceivedPing { get; private set; }
        public TacticalPingPacket LastReceivedPacket { get; private set; }
        public string LastSubtitleEmitted { get; private set; } = string.Empty;

        public event Action<TacticalPingPacket> PingAccepted;
        public event Action<int, float> PingRateLimited;

#if LS_HAS_NGO
        public static CoopPingNetworkBridge FindForNetworkManager(NetworkManager nm, bool preferOwner = true)
        {
            if (nm == null)
                return ActiveBridge;

            CoopPingNetworkBridge fallback = null;
            for (int i = 0; i < SpawnedBridges.Count; i++)
            {
                CoopPingNetworkBridge candidate = SpawnedBridges[i];
                if (candidate == null || !candidate.IsSpawned || candidate.NetworkManager != nm)
                    continue;

                if (preferOwner && candidate.IsOwner)
                    return candidate;

                if (fallback == null)
                    fallback = candidate;
            }
            return fallback;
        }
#endif

        public void BindStandalone(
            bool isHost,
            Func<ulong, int> clientSlotResolver = null,
            Func<float> timeProvider = null,
            CoopWorldPingMarkerPool markerPool = null,
            CoopPriorityAudioDirector audioDirector = null,
            CoopZombiesHud hud = null,
            Transform listenerTransform = null)
        {
            _isStandaloneBound = true;
            _isStandaloneHost = isHost;
            _clientSlotResolver = clientSlotResolver;
            _timeProvider = timeProvider;
            ConfigurePresentation(markerPool, audioDirector, hud, listenerTransform);
        }

        public void ConfigurePresentation(
            CoopWorldPingMarkerPool markerPool,
            CoopPriorityAudioDirector audioDirector,
            CoopZombiesHud hud,
            Transform listenerTransform = null)
        {
            if (markerPool != null)
                _markerPool = markerPool;
            if (audioDirector != null)
                _audioDirector = audioDirector;
            if (hud != null)
                _hud = hud;
            if (listenerTransform != null)
                _listenerTransform = listenerTransform;
        }

        public void SetTimeProvider(Func<float> timeProvider)
        {
            _timeProvider = timeProvider;
        }

        public void ResetSession()
        {
            _rateLimiter.Reset();
            AcceptedBroadcastCount = 0;
            RejectedSpamCount = 0;
            ReceivedPingCount = 0;
            HasReceivedPing = false;
            LastReceivedPacket = default;
            LastSubtitleEmitted = string.Empty;
        }

        public bool SubmitPing(in TacticalPingPacket packet)
        {
            packet.Serialize(_wireScratch);
            if (!TacticalPingPacket.TryDeserialize(_wireScratch, out TacticalPingPacket validated))
                return false;

#if LS_HAS_NGO
            if (IsSpawned && NetworkManager != null && NetworkManager.IsListening)
            {
                SubmitPingServerRpc(TacticalPingNetMessage.FromDomain(in validated));
                return true;
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                CoopPingNetworkBridge spawned = FindForNetworkManager(NetworkManager.Singleton, preferOwner: true);
                if (spawned != null && spawned != this && spawned.IsSpawned)
                {
                    spawned.SubmitPingServerRpc(TacticalPingNetMessage.FromDomain(in validated));
                    return true;
                }
            }
#endif

            if (IsAuthoritativeHost())
                return HandleServerPingValidation(validated.PlayerSlot, in validated);

            return false;
        }

#if LS_HAS_NGO
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitPingServerRpc(TacticalPingNetMessage netMessage, RpcParams rpcParams = default)
        {
            CoopPingNetworkBridge canonical = ResolveCanonicalServerBridge();
            if (canonical != null && canonical != this)
            {
                canonical.HandleServerRpcFromClient(rpcParams.Receive.SenderClientId, in netMessage);
                return;
            }
            HandleServerRpcFromClient(rpcParams.Receive.SenderClientId, in netMessage);
        }

        [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Reliable)]
        private void BroadcastAcceptedPingClientRpc(TacticalPingNetMessage netMessage)
        {
            CoopPingNetworkBridge target = NetworkManager != null
                ? FindForNetworkManager(NetworkManager, preferOwner: true)
                : this;
            if (target == null)
                target = this;

            TacticalPingPacket packet = netMessage.ToDomain();
            target.DeliverAcceptedPingLocally(in packet);
        }

        private void HandleServerRpcFromClient(ulong senderClientId, in TacticalPingNetMessage netMessage)
        {
            TacticalPingPacket raw = netMessage.ToDomain();
            int authorSlot = raw.PlayerSlot;
            if (TryResolveClientSlotZeroBased(senderClientId, out int resolvedSlot))
                authorSlot = resolvedSlot;

            var sanitized = new TacticalPingPacket(
                (byte)authorSlot,
                raw.PingType,
                raw.QuantizedPosX,
                raw.QuantizedPosY,
                raw.QuantizedPosZ,
                raw.TargetEntityId);

            HandleServerPingValidation(authorSlot, in sanitized);
        }
#endif

        public bool HandleServerPingValidation(int authorSlot, in TacticalPingPacket packet)
        {
            if (!IsAuthoritativeHost())
                return false;

            if (authorSlot < 0 || authorSlot >= TacticalPingRateLimiter.MaxPlayers ||
                packet.PingType > (byte)TacticalPingType.Exfil)
            {
                RejectedSpamCount++;
                return false;
            }

            float now = ResolveNowSeconds();
            if (!_rateLimiter.TryConsume(authorSlot, now))
            {
                RejectedSpamCount++;
                float cooldown = _rateLimiter.GetCooldownRemainingSeconds(authorSlot, now);
                PingRateLimited?.Invoke(authorSlot, cooldown);
                if (!IsRemoteOnlyServerRejected(authorSlot))
                    _audioDirector?.PlayUiDeniedCue();
                return false;
            }

            AcceptedBroadcastCount++;

            var authoritativePacket = new TacticalPingPacket(
                (byte)authorSlot,
                packet.PingType,
                packet.QuantizedPosX,
                packet.QuantizedPosY,
                packet.QuantizedPosZ,
                packet.TargetEntityId);

#if LS_HAS_NGO
            if (IsSpawned && IsServer && NetworkManager != null && NetworkManager.IsListening)
            {
                BroadcastAcceptedPingClientRpc(TacticalPingNetMessage.FromDomain(in authoritativePacket));
                return true;
            }
#endif

            DeliverAcceptedPingLocally(in authoritativePacket);
            return true;
        }

        public void DeliverAcceptedPingLocally(in TacticalPingPacket packet)
        {
            ReceivedPingCount++;
            HasReceivedPing = true;
            LastReceivedPacket = packet;

            if (!_isStandaloneBound)
                AutoBindScenePresentationIfNeeded();

            _markerPool?.AddOrUpdatePing(in packet, CoopWorldPingMarkerPool.DefaultLifetimeSeconds);

            var worldPos = new Vector3(packet.WorldPosX, packet.WorldPosY, packet.WorldPosZ);
            _audioDirector?.PlayTacticalPingCallout(packet.Type, worldPos);

            Vector3 listenerPos = _listenerTransform != null
                ? _listenerTransform.position
                : (Camera.main != null ? Camera.main.transform.position : transform.position);
            TacticalPingCompassDirection dir = TacticalPingInputMath.ComputeCompassDirection(
                worldPos.x - listenerPos.x,
                worldPos.z - listenerPos.z);

            string subtitle = TacticalPingInputMath.GetPrebakedSubtitle(packet.PlayerSlot, dir, packet.Type);
            LastSubtitleEmitted = subtitle;
            _hud?.ShowPingSubtitle(subtitle, CoopWorldPingMarkerPool.GetTintColor(packet.Type));

            PingAccepted?.Invoke(packet);
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            if (!SpawnedBridges.Contains(this))
                SpawnedBridges.Add(this);

            if (ActiveBridge == null || IsOwner || IsServer)
                ActiveBridge = this;

            if (IsServer)
                CopyBindingsFromSiblingServerIfNeeded();

            if (!_isStandaloneBound)
                AutoBindScenePresentationIfNeeded();
        }

        public override void OnNetworkDespawn()
        {
            CleanupSpawnedState();
        }
#endif

        private void Awake()
        {
            if (ActiveBridge == null)
                ActiveBridge = this;
        }

        private void OnDisable()
        {
            if (ActiveBridge == this)
                ActiveBridge = null;
        }

#if LS_HAS_NGO
        public override void OnDestroy()
        {
            CleanupSpawnedState();
            ClearEvents();
            base.OnDestroy();
        }
#else
        private void OnDestroy()
        {
            CleanupSpawnedState();
            ClearEvents();
        }
#endif

        private void CleanupSpawnedState()
        {
            SpawnedBridges.Remove(this);
            if (ActiveBridge == this)
                ActiveBridge = null;
        }

        private void ClearEvents()
        {
            PingAccepted = null;
            PingRateLimited = null;
        }

        private float ResolveNowSeconds()
        {
            return _timeProvider != null ? _timeProvider() : Time.unscaledTime;
        }

        private bool IsAuthoritativeHost()
        {
            if (_isStandaloneBound)
                return _isStandaloneHost;
#if LS_HAS_NGO
            NetworkManager nm = NetworkManager != null ? NetworkManager : NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
                return nm.IsServer;
#endif
            return true;
        }

        private bool IsRemoteOnlyServerRejected(int authorSlot)
        {
#if LS_HAS_NGO
            if (IsSpawned && NetworkManager != null && NetworkManager.IsListening && authorSlot != 0)
                return true;
#endif
            return false;
        }

        private void AutoBindScenePresentationIfNeeded()
        {
            if (_markerPool == null)
                _markerPool = CoopWorldPingMarkerPool.ActiveInstance;
            if (_audioDirector == null)
                _audioDirector = CoopPriorityAudioDirector.Instance;
            if (_hud == null)
                _hud = FindAnyObjectByType<CoopZombiesHud>();
        }

#if LS_HAS_NGO
        private CoopPingNetworkBridge ResolveCanonicalServerBridge()
        {
            NetworkManager nm = NetworkManager != null ? NetworkManager : NetworkManager.Singleton;
            return nm != null ? FindForNetworkManager(nm, preferOwner: true) : ActiveBridge;
        }

        private bool TryResolveClientSlotZeroBased(ulong clientId, out int slotZeroBased)
        {
            if (_clientSlotResolver != null)
            {
                int custom = _clientSlotResolver(clientId);
                if (custom >= 1 && custom <= CoopSnapshotCodec.MaxPlayers)
                {
                    slotZeroBased = custom - 1;
                    return true;
                }
            }

            if (NetworkManager != null && clientId == NetworkManager.ServerClientId)
            {
                slotZeroBased = 0;
                return true;
            }

            CoopZombieMatchController match = CoopZombieMatchController.Instance;
            if (match != null && match.Transport != null &&
                match.Transport.TryGetAssignedSlot(clientId, out int transportSlot) &&
                transportSlot >= 1 && transportSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                slotZeroBased = transportSlot - 1;
                return true;
            }

            CoopNetworkBootstrap boot = FindBootstrapForNetworkManager(NetworkManager);
            if (boot != null && boot.TryGetAssignedSlot(clientId, out int bootSlot) &&
                bootSlot >= 1 && bootSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                slotZeroBased = bootSlot - 1;
                return true;
            }

            slotZeroBased = 0;
            return false;
        }

        private void CopyBindingsFromSiblingServerIfNeeded()
        {
            if (NetworkManager == null || _isStandaloneBound)
                return;

            for (int i = 0; i < SpawnedBridges.Count; i++)
            {
                CoopPingNetworkBridge sibling = SpawnedBridges[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;
                if (!sibling._isStandaloneBound)
                    continue;

                _isStandaloneBound = sibling._isStandaloneBound;
                _isStandaloneHost = sibling._isStandaloneHost;
                _clientSlotResolver = sibling._clientSlotResolver;
                _timeProvider = sibling._timeProvider;
                return;
            }
        }

        private static CoopNetworkBootstrap FindBootstrapForNetworkManager(NetworkManager nm)
        {
            if (nm == null)
                return CoopNetworkBootstrap.Instance;

            CoopNetworkBootstrap[] all = FindObjectsByType<CoopNetworkBootstrap>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].NetworkManager == nm)
                    return all[i];
            }
            return CoopNetworkBootstrap.Instance;
        }
#endif
    }
}
