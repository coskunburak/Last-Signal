using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
#if LS_HAS_NGO
    /// <summary>
    /// NGO 2.12.0 FastBufferWriter/FastBufferReader ref-extension serializer for Pure C# <see cref="CommandId"/>.
    /// Ensures NetworkBehaviourILPP serializes CommandId directly inside [Rpc] parameters and advances stream Position.
    /// </summary>
    public static class CoopCommandIdNetworkSerializationExtensions
    {
        public static void WriteValueSafe(this ref FastBufferWriter writer, in CommandId value)
        {
            writer.WriteValueSafe(value.PlayerSlot);
            writer.WriteValueSafe(value.Sequence);
        }

        public static void ReadValueSafe(this ref FastBufferReader reader, out CommandId value)
        {
            reader.ReadValueSafe(out int playerSlot);
            reader.ReadValueSafe(out long sequence);
            if (!CommandId.TryCreate(playerSlot, sequence, out value))
                value = default;
        }
    }

    public struct CoopReplicatedLedgerNetSlot : INetworkSerializable, IEquatable<CoopReplicatedLedgerNetSlot>
    {
        public byte PlayerSlot;
        public int SignalPoints;
        public int Salvage;
        public ushort BarricadeSpEarnedThisWave;
        public byte ActivePerksMask;
        public byte MaxPerkSlots;
        public byte WeaponOverclockTier;
        public byte WeaponAmmoMod;
        public byte NoiseDecoyCharges;
        public byte LethalTypeAndCharges;
        public byte SelfReviveChargesAndTotal;
        public byte StateFlags;

        public static CoopReplicatedLedgerNetSlot FromDomain(in CoopReplicatedPlayerLedger src)
        {
            return new CoopReplicatedLedgerNetSlot
            {
                PlayerSlot = src.PlayerSlot,
                SignalPoints = src.SignalPoints,
                Salvage = src.Salvage,
                BarricadeSpEarnedThisWave = src.BarricadeSpEarnedThisWave,
                ActivePerksMask = src.ActivePerksMask,
                MaxPerkSlots = src.MaxPerkSlots,
                WeaponOverclockTier = src.WeaponOverclockTier,
                WeaponAmmoMod = src.WeaponAmmoMod,
                NoiseDecoyCharges = src.NoiseDecoyCharges,
                LethalTypeAndCharges = src.LethalTypeAndCharges,
                SelfReviveChargesAndTotal = src.SelfReviveChargesAndTotal,
                StateFlags = src.StateFlags
            };
        }

        public CoopReplicatedPlayerLedger ToDomain(uint ledgerRevision, bool powerGridOnline)
        {
            byte flags = StateFlags;
            if (powerGridOnline)
                flags |= CoopReplicatedPlayerLedger.FlagPowerGridOnline;
            else
                flags &= unchecked((byte)~CoopReplicatedPlayerLedger.FlagPowerGridOnline);

            return new CoopReplicatedPlayerLedger(
                PlayerSlot,
                SignalPoints,
                Salvage,
                BarricadeSpEarnedThisWave,
                ActivePerksMask,
                MaxPerkSlots,
                WeaponOverclockTier,
                WeaponAmmoMod,
                NoiseDecoyCharges,
                LethalTypeAndCharges,
                SelfReviveChargesAndTotal,
                flags,
                ledgerRevision);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PlayerSlot);
            serializer.SerializeValue(ref SignalPoints);
            serializer.SerializeValue(ref Salvage);
            serializer.SerializeValue(ref BarricadeSpEarnedThisWave);
            serializer.SerializeValue(ref ActivePerksMask);
            serializer.SerializeValue(ref MaxPerkSlots);
            serializer.SerializeValue(ref WeaponOverclockTier);
            serializer.SerializeValue(ref WeaponAmmoMod);
            serializer.SerializeValue(ref NoiseDecoyCharges);
            serializer.SerializeValue(ref LethalTypeAndCharges);
            serializer.SerializeValue(ref SelfReviveChargesAndTotal);
            serializer.SerializeValue(ref StateFlags);
        }

        public bool Equals(CoopReplicatedLedgerNetSlot other)
        {
            return PlayerSlot == other.PlayerSlot
                && SignalPoints == other.SignalPoints
                && Salvage == other.Salvage
                && BarricadeSpEarnedThisWave == other.BarricadeSpEarnedThisWave
                && ActivePerksMask == other.ActivePerksMask
                && MaxPerkSlots == other.MaxPerkSlots
                && WeaponOverclockTier == other.WeaponOverclockTier
                && WeaponAmmoMod == other.WeaponAmmoMod
                && NoiseDecoyCharges == other.NoiseDecoyCharges
                && LethalTypeAndCharges == other.LethalTypeAndCharges
                && SelfReviveChargesAndTotal == other.SelfReviveChargesAndTotal
                && StateFlags == other.StateFlags;
        }

        public override bool Equals(object obj) => obj is CoopReplicatedLedgerNetSlot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot.GetHashCode();
                hash = (hash * 397) ^ SignalPoints;
                hash = (hash * 397) ^ Salvage;
                hash = (hash * 397) ^ BarricadeSpEarnedThisWave;
                hash = (hash * 397) ^ ActivePerksMask;
                hash = (hash * 397) ^ MaxPerkSlots;
                hash = (hash * 397) ^ WeaponOverclockTier;
                hash = (hash * 397) ^ WeaponAmmoMod;
                hash = (hash * 397) ^ NoiseDecoyCharges;
                hash = (hash * 397) ^ LethalTypeAndCharges;
                hash = (hash * 397) ^ SelfReviveChargesAndTotal;
                hash = (hash * 397) ^ StateFlags;
                return hash;
            }
        }
    }

    /// <summary>
    /// Unmanaged 4-slot NetworkVariable payload replicating Host-authoritative SP, Salvage, Perks,
    /// Overclock, Equipment, Downed/Dead flags, and PowerGridOnline across all clients with zero heap allocations.
    /// </summary>
    public struct CoopEconomyLedgerNetState : INetworkSerializable, IEquatable<CoopEconomyLedgerNetState>
    {
        public uint LedgerRevision;
        public byte GlobalFlags;
        public byte SlotMask;
        public CoopReplicatedLedgerNetSlot Slot1;
        public CoopReplicatedLedgerNetSlot Slot2;
        public CoopReplicatedLedgerNetSlot Slot3;
        public CoopReplicatedLedgerNetSlot Slot4;

        public bool PowerGridOnline => (GlobalFlags & 1) != 0;

        public static CoopEconomyLedgerNetState FromEscrow(CoopEconomyEscrow escrow)
        {
            var state = new CoopEconomyLedgerNetState();
            if (escrow == null)
                return state;

            state.LedgerRevision = escrow.LedgerRevision;
            state.GlobalFlags = escrow.PowerGridOnline ? (byte)1 : (byte)0;

            Span<CoopReplicatedPlayerLedger> buffer = stackalloc CoopReplicatedPlayerLedger[CoopSnapshotCodec.MaxPlayers];
            int count = escrow.CaptureAllPlayerLedgerSnapshots(buffer);
            for (int i = 0; i < count; i++)
            {
                ref readonly CoopReplicatedPlayerLedger entry = ref buffer[i];
                if (!entry.IsRegistered)
                    continue;

                CoopReplicatedLedgerNetSlot netSlot = CoopReplicatedLedgerNetSlot.FromDomain(in entry);
                switch (entry.PlayerSlot)
                {
                    case 1:
                        state.SlotMask |= 1 << 0;
                        state.Slot1 = netSlot;
                        break;
                    case 2:
                        state.SlotMask |= 1 << 1;
                        state.Slot2 = netSlot;
                        break;
                    case 3:
                        state.SlotMask |= 1 << 2;
                        state.Slot3 = netSlot;
                        break;
                    case 4:
                        state.SlotMask |= 1 << 3;
                        state.Slot4 = netSlot;
                        break;
                }
            }

            return state;
        }

        public bool TryGetSlot(int slot, out CoopReplicatedPlayerLedger entry)
        {
            switch (slot)
            {
                case 1:
                    if ((SlotMask & (1 << 0)) != 0)
                    {
                        entry = Slot1.ToDomain(LedgerRevision, PowerGridOnline);
                        return true;
                    }
                    break;
                case 2:
                    if ((SlotMask & (1 << 1)) != 0)
                    {
                        entry = Slot2.ToDomain(LedgerRevision, PowerGridOnline);
                        return true;
                    }
                    break;
                case 3:
                    if ((SlotMask & (1 << 2)) != 0)
                    {
                        entry = Slot3.ToDomain(LedgerRevision, PowerGridOnline);
                        return true;
                    }
                    break;
                case 4:
                    if ((SlotMask & (1 << 3)) != 0)
                    {
                        entry = Slot4.ToDomain(LedgerRevision, PowerGridOnline);
                        return true;
                    }
                    break;
            }

            entry = default;
            return false;
        }

        public void ApplyToEscrow(CoopEconomyEscrow escrow, bool force = false)
        {
            if (escrow == null)
                return;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                CoopReplicatedPlayerLedger entry = GetSlotOrUnregistered(slot);
                escrow.ApplyAuthoritativeLedgerSnapshot(in entry, force);
            }
            escrow.SetAuthoritativePowerGridOnline(PowerGridOnline);
        }

        private CoopReplicatedPlayerLedger GetSlotOrUnregistered(int slot)
        {
            if (TryGetSlot(slot, out CoopReplicatedPlayerLedger entry))
                return entry;

            return new CoopReplicatedPlayerLedger(
                (byte)slot,
                0,
                0,
                0,
                0,
                BalanceCatalog.DefaultMaxPerkSlots,
                0,
                0,
                0,
                0,
                0,
                PowerGridOnline ? CoopReplicatedPlayerLedger.FlagPowerGridOnline : (byte)0,
                LedgerRevision);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref LedgerRevision);
            serializer.SerializeValue(ref GlobalFlags);
            serializer.SerializeValue(ref SlotMask);

            if ((SlotMask & (1 << 0)) != 0) Slot1.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 1)) != 0) Slot2.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 2)) != 0) Slot3.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 3)) != 0) Slot4.NetworkSerialize(serializer);
        }

        public bool Equals(CoopEconomyLedgerNetState other)
        {
            if (LedgerRevision != other.LedgerRevision ||
                GlobalFlags != other.GlobalFlags ||
                SlotMask != other.SlotMask)
            {
                return false;
            }

            if ((SlotMask & (1 << 0)) != 0 && !Slot1.Equals(other.Slot1)) return false;
            if ((SlotMask & (1 << 1)) != 0 && !Slot2.Equals(other.Slot2)) return false;
            if ((SlotMask & (1 << 2)) != 0 && !Slot3.Equals(other.Slot3)) return false;
            if ((SlotMask & (1 << 3)) != 0 && !Slot4.Equals(other.Slot4)) return false;
            return true;
        }

        public override bool Equals(object obj) => obj is CoopEconomyLedgerNetState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)LedgerRevision;
                hash = (hash * 397) ^ GlobalFlags;
                hash = (hash * 397) ^ SlotMask;
                if ((SlotMask & (1 << 0)) != 0) hash = (hash * 397) ^ Slot1.GetHashCode();
                if ((SlotMask & (1 << 1)) != 0) hash = (hash * 397) ^ Slot2.GetHashCode();
                if ((SlotMask & (1 << 2)) != 0) hash = (hash * 397) ^ Slot3.GetHashCode();
                if ((SlotMask & (1 << 3)) != 0) hash = (hash * 397) ^ Slot4.GetHashCode();
                return hash;
            }
        }
    }
#endif

    /// <summary>
    /// S026 Host-Authoritative CoopEconomyEscrow RPC &amp; Replicated Ledger Adapter.
    /// Routes all SP &amp; Salvage mutations through reliable server RPCs carrying monotonic CommandId(PlayerSlot, Sequence),
    /// rejects duplicate/spoofed commands, and replicates authoritative ledgers via NetworkVariable + transport delta sync.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopEconomyNetworkAdapter : NetworkBehaviour
#else
    public sealed class CoopEconomyNetworkAdapter : MonoBehaviour
#endif
    {
        public static CoopEconomyNetworkAdapter ActiveAdapter { get; private set; }

        private static readonly List<CoopEconomyNetworkAdapter> SpawnedAdapters = new List<CoopEconomyNetworkAdapter>(8);

        private readonly CoopCommandIdGenerator _ownedCommandIdGenerator = new CoopCommandIdGenerator(1);
        private readonly CoopReplicatedPlayerLedger[] _ledgerCaptureScratch = new CoopReplicatedPlayerLedger[CoopSnapshotCodec.MaxPlayers];
        private readonly CoopReplicatedPlayerLedger[] _ledgerDecodeScratch = new CoopReplicatedPlayerLedger[CoopSnapshotCodec.MaxPlayers];
        private readonly byte[] _requestBodyScratch = new byte[CoopTransportFrameCodec.EconomyRequestBodyBytes];
        private readonly byte[] _receiptBodyScratch = new byte[CoopTransportFrameCodec.EconomyReceiptBodyBytes];
        private readonly byte[] _ledgerBodyScratch = new byte[CoopTransportFrameCodec.MaxEconomyLedgerSyncBodyBytes];
        private readonly byte[] _commandTxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];

#if LS_HAS_NGO
        private readonly NetworkVariable<CoopEconomyLedgerNetState> _replicatedLedgerState =
            new NetworkVariable<CoopEconomyLedgerNetState>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        private bool _netVarSubscribed;
#endif

        private ICoopNetworkTransport _boundTransport;
        private CoopEconomyEscrow _boundEscrow;
        private CoopZombieMatchController _boundMatchController;
        private CoopSupplyBoxService _boundSupplyBox;
        private Func<ulong, int> _senderSlotResolver;
        private Func<CommandId, MatchPlayerId, CoopEconomyActionType, int, int, CoopEconomyTransactionReceipt> _customHostExecutor;
        private bool _isStandaloneHostFlag;
        private uint _lastPublishedRevision;

        public CoopEconomyEscrow BoundEscrow => _boundEscrow;
        public ICoopNetworkTransport BoundTransport => _boundTransport;
        public CoopCommandIdGenerator CommandIdGenerator =>
            _boundMatchController != null ? _boundMatchController.CommandIdGenerator : _ownedCommandIdGenerator;

        public long SubmittedTransactionsCount { get; private set; }
        public long HostTransactionsEvaluated { get; private set; }
        public long HostTransactionsCommitted { get; private set; }
        public long HostTransactionsRejected { get; private set; }
        public long DuplicateCommandsRejected { get; private set; }
        public long SpoofedTransactionsRejected { get; private set; }
        public long ReceiptsReceivedCount { get; private set; }
        public long LedgerSyncUpdatesReceived { get; private set; }
        public bool HasReceivedAuthoritativeLedger { get; private set; }
        public CoopEconomyTransactionReceipt LastReceipt { get; private set; }

#if LS_HAS_NGO
        public CoopEconomyLedgerNetState CurrentReplicatedLedgerState => _replicatedLedgerState.Value;
#endif

        public event Action<CoopEconomyTransactionReceipt> TransactionReceiptReceived;
        public event Action<uint> AuthoritativeLedgerSynced;

#if LS_HAS_NGO
        public static CoopEconomyNetworkAdapter FindAdapterForNetworkManager(NetworkManager nm, bool preferOwner = true)
        {
            if (nm == null)
                return ActiveAdapter;

            CoopEconomyNetworkAdapter fallback = null;
            for (int i = 0; i < SpawnedAdapters.Count; i++)
            {
                CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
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

        public void Bind(
            ICoopNetworkTransport transport,
            CoopEconomyEscrow escrow,
            CoopZombieMatchController matchController = null,
            CoopSupplyBoxService supplyBox = null)
        {
            _boundTransport = transport;
            _boundEscrow = escrow;
            _boundMatchController = matchController;
            _boundSupplyBox = supplyBox;

            int resolvedSlot = ResolveLocalSlot();
            _ownedCommandIdGenerator.SetDefaultPlayerSlot(resolvedSlot);

            if (IsAuthoritativeHost() && _boundEscrow != null)
                PublishAuthoritativeLedgerSnapshot(force: true);
        }

        public void ConfigureDirectHostAuthority(
            CoopEconomyEscrow escrow,
            bool isHost,
            ICoopNetworkTransport transport = null,
            CoopSupplyBoxService supplyBox = null,
            Func<ulong, int> senderSlotResolver = null,
            Func<CommandId, MatchPlayerId, CoopEconomyActionType, int, int, CoopEconomyTransactionReceipt> customHostExecutor = null)
        {
            _boundEscrow = escrow;
            _isStandaloneHostFlag = isHost;
            _boundTransport = transport;
            _boundSupplyBox = supplyBox;
            _senderSlotResolver = senderSlotResolver;
            _customHostExecutor = customHostExecutor;
            _ownedCommandIdGenerator.SetDefaultPlayerSlot(ResolveLocalSlot());

#if LS_HAS_NGO
            if (IsSpawned && IsServer && _boundEscrow != null)
                PublishAuthoritativeLedgerSnapshot(force: true);
#endif
        }

        public void SetSenderSlotResolver(Func<ulong, int> resolver)
        {
            _senderSlotResolver = resolver;
        }

        public void Unbind()
        {
            _boundTransport = null;
            _boundEscrow = null;
            _boundMatchController = null;
            _boundSupplyBox = null;
            _senderSlotResolver = null;
            _customHostExecutor = null;
            _isStandaloneHostFlag = false;
        }

        public void ResetMetrics()
        {
            SubmittedTransactionsCount = 0L;
            HostTransactionsEvaluated = 0L;
            HostTransactionsCommitted = 0L;
            HostTransactionsRejected = 0L;
            DuplicateCommandsRejected = 0L;
            SpoofedTransactionsRejected = 0L;
            ReceiptsReceivedCount = 0L;
            LedgerSyncUpdatesReceived = 0L;
            HasReceivedAuthoritativeLedger = false;
            LastReceipt = default;
            _lastPublishedRevision = 0u;
            _ownedCommandIdGenerator.ResetAll();
        }

        public CommandId NextLocalCommandId()
        {
            int slot = ResolveLocalSlot();
            return CommandIdGenerator.NextForSlot(slot);
        }

        public CommandId NextCommandIdForSlot(int playerSlot)
        {
            int clamped = playerSlot < 0 ? 0 : (playerSlot > CoopSnapshotCodec.MaxPlayers ? CoopSnapshotCodec.MaxPlayers : playerSlot);
            return CommandIdGenerator.NextForSlot(clamped);
        }

        public CommandId SubmitLocalTransaction(CoopEconomyActionType actionType, int targetId = 0, int auxParam = 0)
        {
            CommandId cmdId = NextLocalCommandId();
            SubmitTransactionWithCommandId(cmdId, actionType, targetId, auxParam);
            return cmdId;
        }

        public bool SubmitTransactionWithCommandId(
            CommandId cmdId,
            CoopEconomyActionType actionType,
            int targetId = 0,
            int auxParam = 0)
        {
            if (actionType == CoopEconomyActionType.None)
                return false;

            using (CoopProfilerMarkers.EconomyRpcSubmit.Auto())
            {
                SubmittedTransactionsCount++;

#if LS_HAS_NGO
                if (IsSpawned && NetworkManager != null && NetworkManager.IsListening)
                {
                    if (auxParam == 0)
                        SubmitTransactionRpc(cmdId, (byte)actionType, targetId);
                    else
                        SubmitTransactionWithAuxRpc(cmdId, (byte)actionType, targetId, auxParam);
                    return true;
                }

                if (_boundTransport is NgoTransportAdapter && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                {
                    CoopEconomyNetworkAdapter spawnedTarget = FindAdapterForNetworkManager(NetworkManager.Singleton, preferOwner: true);
                    if (spawnedTarget != null && spawnedTarget != this && spawnedTarget.IsSpawned)
                    {
                        if (auxParam == 0)
                            spawnedTarget.SubmitTransactionRpc(cmdId, (byte)actionType, targetId);
                        else
                            spawnedTarget.SubmitTransactionWithAuxRpc(cmdId, (byte)actionType, targetId, auxParam);
                        return true;
                    }
                }
#endif

                if (_boundTransport != null && _boundTransport.IsConnected)
                {
                    if (_boundTransport.IsHost)
                    {
                        HandleServerTransactionSubmission(_boundTransport.LocalClientId, cmdId, (byte)actionType, targetId, auxParam);
                        return true;
                    }

                    CoopTransportFrameCodec.EncodeEconomyRequestBody(
                        (byte)actionType,
                        targetId,
                        auxParam,
                        _requestBodyScratch,
                        out int bodyBytes);
                    CoopTransportFrameCodec.EncodeCommandEnvelope(
                        CoopReliableCommandKind.EconomyTransactionRequest,
                        (byte)cmdId.PlayerSlot,
                        cmdId.Sequence,
                        new ReadOnlySpan<byte>(_requestBodyScratch, 0, bodyBytes),
                        _commandTxScratch,
                        out int totalBytes);
                    _boundTransport.SendReliableCommand(new ReadOnlySpan<byte>(_commandTxScratch, 0, totalBytes));
                    return true;
                }

                HandleServerTransactionSubmission(0UL, cmdId, (byte)actionType, targetId, auxParam);
                return true;
            }
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            if (!SpawnedAdapters.Contains(this))
                SpawnedAdapters.Add(this);

            if (!_netVarSubscribed)
            {
                _replicatedLedgerState.OnValueChanged += HandleLedgerNetStateChanged;
                _netVarSubscribed = true;
            }

            if (ActiveAdapter == null || IsOwner || IsServer)
                ActiveAdapter = this;

            AutoBindMatchControllerIfNeeded();

            if (IsServer && _boundEscrow != null)
            {
                PublishAuthoritativeLedgerSnapshot(force: true);
            }
            else if (!IsServer && _boundEscrow != null && _replicatedLedgerState.Value.LedgerRevision > 0u)
            {
                ApplyNetLedgerStateToLocalEscrow(_replicatedLedgerState.Value, force: true);
            }
        }

        public override void OnNetworkDespawn()
        {
            CleanupSpawnedState();
        }
#endif

        private void OnDisable()
        {
#if LS_HAS_NGO
            if (_netVarSubscribed)
            {
                _replicatedLedgerState.OnValueChanged -= HandleLedgerNetStateChanged;
                _netVarSubscribed = false;
            }
#endif
            if (ActiveAdapter == this)
                ActiveAdapter = null;
        }

#if LS_HAS_NGO
        public override void OnDestroy()
        {
            CleanupSpawnedState();
            TransactionReceiptReceived = null;
            AuthoritativeLedgerSynced = null;
            Unbind();
            base.OnDestroy();
        }
#else
        private void OnDestroy()
        {
            CleanupSpawnedState();
            TransactionReceiptReceived = null;
            AuthoritativeLedgerSynced = null;
            Unbind();
        }
#endif

        private void CleanupSpawnedState()
        {
#if LS_HAS_NGO
            SpawnedAdapters.Remove(this);
            if (_netVarSubscribed)
            {
                _replicatedLedgerState.OnValueChanged -= HandleLedgerNetStateChanged;
                _netVarSubscribed = false;
            }
#endif
            if (ActiveAdapter == this)
                ActiveAdapter = null;
        }

#if LS_HAS_NGO
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitTransactionRpc(CommandId cmdId, byte actionType, int targetId, RpcParams rpcParams = default)
        {
            HandleServerTransactionSubmission(rpcParams.Receive.SenderClientId, cmdId, actionType, targetId, auxParam: 0);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        public void SubmitTransactionWithAuxRpc(CommandId cmdId, byte actionType, int targetId, int auxParam, RpcParams rpcParams = default)
        {
            HandleServerTransactionSubmission(rpcParams.Receive.SenderClientId, cmdId, actionType, targetId, auxParam);
        }

        [Rpc(SendTo.ClientsAndHost, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Server)]
        private void BroadcastTransactionReceiptClientRpc(
            CommandId cmdId,
            byte actionType,
            int targetId,
            byte playerSlot,
            byte statusByte,
            int spDelta,
            int salvageDelta,
            int resultingSp,
            int resultingSalvage,
            int auxResult,
            uint ledgerRevision)
        {
            TransactionStatus status = statusByte <= (byte)TransactionStatus.TargetLocked
                ? (TransactionStatus)statusByte
                : TransactionStatus.InvalidState;

            var receipt = new CoopEconomyTransactionReceipt(
                cmdId,
                actionType,
                targetId,
                playerSlot,
                status,
                spDelta,
                salvageDelta,
                resultingSp,
                resultingSalvage,
                auxResult,
                ledgerRevision);
            ApplyInboundReceipt(in receipt);
        }
#else
        public void SubmitTransactionRpc(CommandId cmdId, byte actionType, int targetId)
        {
            HandleServerTransactionSubmission(0UL, cmdId, actionType, targetId, auxParam: 0);
        }
#endif

        public void HandleInboundReliableCommand(
            ulong senderClientId,
            in CoopTransportCommandHeader header,
            ReadOnlySpan<byte> body)
        {
            switch (header.Kind)
            {
                case CoopReliableCommandKind.EconomyTransactionRequest:
                    if (!IsAuthoritativeHost())
                        return;
                    if (!CoopTransportFrameCodec.TryDecodeEconomyRequestBody(body, out byte actionType, out int targetId, out int auxParam, out _))
                        return;
                    if (!CommandId.TryCreate(header.PlayerSlot, header.CommandSequence, out CommandId requestCmd))
                    {
                        HostTransactionsRejected++;
                        return;
                    }
                    HandleServerTransactionSubmission(senderClientId, requestCmd, actionType, targetId, auxParam);
                    break;

                case CoopReliableCommandKind.EconomyTransactionReceipt:
                    if (_boundTransport != null && !_boundTransport.IsHost && senderClientId != 0UL)
                    {
                        SpoofedTransactionsRejected++;
                        return;
                    }
                    if (!CommandId.TryCreate(header.PlayerSlot, header.CommandSequence, out CommandId receiptCmd))
                        return;
                    if (CoopTransportFrameCodec.TryDecodeEconomyReceiptBody(receiptCmd, body, out CoopEconomyTransactionReceipt receipt))
                        ApplyInboundReceipt(in receipt);
                    break;

                case CoopReliableCommandKind.EconomyLedgerSync:
                    if (IsAuthoritativeHost())
                        return;
                    if (_boundTransport != null && senderClientId != 0UL)
                    {
                        SpoofedTransactionsRejected++;
                        return;
                    }
                    if (CoopTransportFrameCodec.TryDecodeEconomyLedgerSyncBody(
                        body,
                        _ledgerDecodeScratch,
                        out int count,
                        out bool powerOnline,
                        out uint revision))
                    {
                        ApplyDecodedLedgerEntries(_ledgerDecodeScratch, count, powerOnline, revision);
                    }
                    break;
            }
        }

        public void PublishAuthoritativeLedgerSnapshot(bool force = false)
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null || !IsAuthoritativeHost())
                return;

            using (CoopProfilerMarkers.EconomyLedgerSync.Auto())
            {
                uint rev = escrow.LedgerRevision;
                if (!force && rev == _lastPublishedRevision)
                    return;

                _lastPublishedRevision = rev;

#if LS_HAS_NGO
                NetworkManager activeNm = ResolveActiveNetworkManager();
                if (activeNm != null && activeNm.IsListening && activeNm.IsServer)
                {
                    CoopEconomyLedgerNetState netState = CoopEconomyLedgerNetState.FromEscrow(escrow);
                    if (IsSpawned && IsServer)
                        _replicatedLedgerState.Value = netState;

                    for (int i = 0; i < SpawnedAdapters.Count; i++)
                    {
                        CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
                        if (candidate == null || !candidate.IsSpawned || !candidate.IsServer || candidate.NetworkManager != activeNm)
                            continue;

                        if (candidate._boundEscrow == null)
                            candidate._boundEscrow = escrow;
                        candidate._lastPublishedRevision = rev;
                        candidate._replicatedLedgerState.Value = netState;
                    }
                }
#endif

                ICoopNetworkTransport transport = ResolveTransport();
                if (transport is ICoopTargetedCommandTransport targeted &&
                    transport.IsConnected &&
                    transport.IsHost)
                {
                    int count = escrow.CaptureAllPlayerLedgerSnapshots(_ledgerCaptureScratch);
                    CoopTransportFrameCodec.EncodeEconomyLedgerSyncBody(
                        escrow.PowerGridOnline,
                        rev,
                        new ReadOnlySpan<CoopReplicatedPlayerLedger>(_ledgerCaptureScratch, 0, count),
                        _ledgerBodyScratch,
                        out int bodyBytes);
                    CoopTransportFrameCodec.EncodeCommandEnvelope(
                        CoopReliableCommandKind.EconomyLedgerSync,
                        playerSlot: 0,
                        sequence: rev > 0u ? (long)rev : 1L,
                        new ReadOnlySpan<byte>(_ledgerBodyScratch, 0, bodyBytes),
                        _commandTxScratch,
                        out int totalBytes);
                    targeted.BroadcastReliableCommandToClients(new ReadOnlySpan<byte>(_commandTxScratch, 0, totalBytes));
                }
            }
        }

        private void HandleServerTransactionSubmission(
            ulong senderClientId,
            CommandId cmdId,
            byte actionTypeByte,
            int targetId,
            int auxParam)
        {
            if (!IsAuthoritativeHost())
                return;

            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
                return;

            using (CoopProfilerMarkers.EconomyHostEvaluate.Auto())
            {
                if (!TryAuthenticateSenderSlot(senderClientId, out int authSlot))
                {
                    SpoofedTransactionsRejected++;
                    EmitAuthoritativeReceipt(senderClientId, new CoopEconomyTransactionReceipt(
                        cmdId,
                        actionTypeByte,
                        targetId,
                        (byte)Math.Max(0, Math.Min(CoopSnapshotCodec.MaxPlayers, cmdId.PlayerSlot)),
                        TransactionStatus.UnauthorizedSlot,
                        0,
                        0,
                        0,
                        0,
                        0,
                        escrow.LedgerRevision));
                    return;
                }

                if (!cmdId.IsValid)
                {
                    HostTransactionsRejected++;
                    EmitAuthoritativeReceipt(senderClientId, new CoopEconomyTransactionReceipt(
                        cmdId,
                        actionTypeByte,
                        targetId,
                        (byte)authSlot,
                        TransactionStatus.InvalidState,
                        0,
                        0,
                        0,
                        0,
                        0,
                        escrow.LedgerRevision));
                    return;
                }

                bool isHostSystemCommand = authSlot == 1 && cmdId.PlayerSlot == 0;
                if (!isHostSystemCommand && cmdId.PlayerSlot != authSlot)
                {
                    SpoofedTransactionsRejected++;
                    EmitAuthoritativeReceipt(senderClientId, new CoopEconomyTransactionReceipt(
                        cmdId,
                        actionTypeByte,
                        targetId,
                        (byte)authSlot,
                        TransactionStatus.UnauthorizedSlot,
                        0,
                        0,
                        GetPlayerSpSafe(escrow, authSlot),
                        GetPlayerSalvageSafe(escrow, authSlot),
                        0,
                        escrow.LedgerRevision));
                    return;
                }

                int targetSlot = cmdId.PlayerSlot >= 1 ? cmdId.PlayerSlot : authSlot;
                if (escrow.IsCommandProcessed(cmdId))
                {
                    escrow.RecordDuplicateCommandRejected();
                    DuplicateCommandsRejected++;
                    HostTransactionsRejected++;
                    EmitAuthoritativeReceipt(senderClientId, new CoopEconomyTransactionReceipt(
                        cmdId,
                        actionTypeByte,
                        targetId,
                        (byte)targetSlot,
                        TransactionStatus.DuplicateCommand,
                        0,
                        0,
                        GetPlayerSpSafe(escrow, targetSlot),
                        GetPlayerSalvageSafe(escrow, targetSlot),
                        0,
                        escrow.LedgerRevision));
                    return;
                }

                var actionType = (CoopEconomyActionType)actionTypeByte;
                var targetPlayerId = new MatchPlayerId(targetSlot);
                HostTransactionsEvaluated++;

                Func<CommandId, MatchPlayerId, CoopEconomyActionType, int, int, CoopEconomyTransactionReceipt> customExecutor = ResolveCustomHostExecutor();
                CoopZombieMatchController matchCtrl = ResolveMatchController();

                CoopEconomyTransactionReceipt receipt;
                if (customExecutor != null)
                {
                    receipt = customExecutor(cmdId, targetPlayerId, actionType, targetId, auxParam);
                }
                else if (matchCtrl != null)
                {
                    receipt = matchCtrl.ExecuteAuthoritativeEconomyAction(
                        cmdId,
                        targetPlayerId,
                        actionType,
                        targetId,
                        auxParam);
                }
                else
                {
                    receipt = ExecuteDirectOnEscrow(escrow, cmdId, targetPlayerId, actionType, targetId, auxParam);
                }

                if (receipt.Status == TransactionStatus.DuplicateCommand)
                    DuplicateCommandsRejected++;

                if (receipt.Succeeded)
                    HostTransactionsCommitted++;
                else
                {
                    HostTransactionsRejected++;
                    if (receipt.Status == TransactionStatus.TargetLocked)
                        escrow.RecordExternalRejection();
                }

                if (!escrow.ValidateZeroNegativeBalances())
                    Debug.LogError("[CoopEconomyNetworkAdapter] Escrow balance invariant violated (negative balance detected).");

                PublishAuthoritativeLedgerSnapshot(force: receipt.Succeeded);
                if (receipt.Succeeded && matchCtrl == null)
                {
#if LS_HAS_NGO
                    CoopStationNetworkState stationState = CoopStationNetworkState.FindForNetworkManager(ResolveActiveNetworkManager(), preferOwner: false);
                    if (stationState == null)
                        stationState = CoopStationNetworkState.ActiveState;
                    if (stationState != null)
                        stationState.PublishAuthoritativeState(force: true);
#else
                    CoopStationNetworkState.ActiveState?.PublishAuthoritativeState(force: true);
#endif
                }
                EmitAuthoritativeReceipt(senderClientId, in receipt);
            }
        }

        private CoopEconomyTransactionReceipt ExecuteDirectOnEscrow(
            CoopEconomyEscrow escrow,
            CommandId cmdId,
            MatchPlayerId playerId,
            CoopEconomyActionType actionType,
            int targetId,
            int auxParam)
        {
            TransactionResult tx;
            int auxResult = 0;

            switch (actionType)
            {
                case CoopEconomyActionType.SpendSignalPoints:
                    tx = escrow.SpendSignalPoints(cmdId, playerId, targetId);
                    break;

                case CoopEconomyActionType.SpendSalvage:
                    tx = escrow.SpendSalvage(cmdId, playerId, targetId);
                    break;

                case CoopEconomyActionType.UnlockZoneDoor:
                {
                    ZoneId zoneId = ResolveZoneIdForDirectEscrow(targetId);
                    int costSp = auxParam > 0 ? auxParam : CoopEconomyEscrow.DefaultZoneDoorCostSp;
                    tx = escrow.UnlockZoneDoor(cmdId, playerId, zoneId, costSp);
                    break;
                }

                case CoopEconomyActionType.ActivatePowerGrid:
                {
                    int costSp = auxParam > 0 ? auxParam : BalanceCatalog.GeneratorActivationCostSp;
                    tx = escrow.ActivatePowerGrid(cmdId, playerId, costSp);
                    break;
                }

                case CoopEconomyActionType.PurchasePerk:
                    tx = targetId >= 0 && targetId <= (int)PerkType.DeadEye
                        ? escrow.PurchasePerk(cmdId, playerId, (PerkType)targetId)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    break;

                case CoopEconomyActionType.PurchaseOverclock:
                    tx = targetId >= (int)OverclockTier.Tier1 && targetId <= (int)OverclockTier.Tier3
                        ? escrow.PurchaseOverclock(cmdId, playerId, (OverclockTier)targetId)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    break;

                case CoopEconomyActionType.PurchaseAmmoMod:
                    tx = targetId > (int)AmmoModType.None && targetId <= (int)AmmoModType.ArmorShred
                        ? escrow.PurchaseAmmoMod(cmdId, playerId, (AmmoModType)targetId)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    break;

                case CoopEconomyActionType.PurchaseArmorPlates:
                {
                    float currentArmor = auxParam > 0 ? auxParam : 0f;
                    tx = escrow.PurchaseArmorPlates(cmdId, playerId, currentArmor, out float newArmor);
                    auxResult = Mathf.RoundToInt(newArmor);
                    break;
                }

                case CoopEconomyActionType.CraftLethalEquipment:
                    tx = targetId >= 0 && targetId <= (int)LethalEquipmentType.Molotov
                        ? escrow.CraftLethalEquipment(cmdId, playerId, (LethalEquipmentType)targetId)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    break;

                case CoopEconomyActionType.ConsumeLethalEquipment:
                {
                    TransactionStatus st = escrow.TryConsumeLethalEquipment(cmdId, playerId, out LethalEquipmentType consumed);
                    tx = new TransactionResult(st);
                    auxResult = (int)consumed;
                    break;
                }

                case CoopEconomyActionType.CraftNoiseDecoy:
                    tx = escrow.CraftNoiseDecoy(cmdId, playerId);
                    break;

                case CoopEconomyActionType.ConsumeNoiseDecoy:
                    tx = new TransactionResult(escrow.TryConsumeNoiseDecoy(cmdId, playerId));
                    break;

                case CoopEconomyActionType.PurchaseSoloSelfRevive:
                    tx = escrow.PurchaseSoloSelfRevive(cmdId, playerId, auxParam != 0);
                    break;

                case CoopEconomyActionType.ConsumeSoloSelfRevive:
                    tx = new TransactionResult(escrow.TryConsumeSoloSelfRevive(cmdId, playerId));
                    break;

                case CoopEconomyActionType.RepairBarricade:
                {
                    SocketId sock = ResolveBarricadeSocketForDirectEscrow(targetId);
                    tx = escrow.RepairBarricade(cmdId, playerId, sock, doubleSignalActive: false);
                    auxResult = escrow.GetBarricadePlanks(sock);
                    break;
                }

                case CoopEconomyActionType.ActivateArenaTrap:
                    tx = escrow.ActivateArenaTrap(cmdId, playerId, auxParam != 0);
                    break;

                case CoopEconomyActionType.BuyWallWeapon:
                {
                    int costSp = auxParam >= 0 ? auxParam : 0;
                    tx = escrow.SpendSignalPoints(cmdId, playerId, costSp);
                    break;
                }

                case CoopEconomyActionType.RollSupplyBox:
                {
                    CoopSupplyBoxService supplyBox = ResolveSupplyBox();
                    if (supplyBox != null)
                    {
                        var tempLoadout = new CoopWeaponLoadout(BalanceCatalog.CreateDefaultV2());
                        int unlockedAnchors = auxParam > 0 ? auxParam : 1;
                        SupplyBoxBeginRollResult roll = supplyBox.TryBeginRoll(
                            cmdId,
                            playerId,
                            tempLoadout,
                            unlockedAnchors,
                            NextCommandIdForSlot(0));
                        tx = new TransactionResult(
                            roll.Status,
                            signalPointsDelta: roll.Succeeded ? (roll.SignalPointsRefunded - roll.SignalPointsCharged) : 0);
                        auxResult = roll.TriggeredRelocation ? 1 : 0;
                    }
                    else
                    {
                        tx = escrow.SpendSignalPoints(cmdId, playerId, BalanceCatalog.SupplyBoxCostSp);
                    }
                    break;
                }

                case CoopEconomyActionType.ClaimSupplyBox:
                {
                    CoopSupplyBoxService supplyBox = ResolveSupplyBox();
                    if (supplyBox != null)
                    {
                        if (supplyBox.State == SupplyBoxState.Claimable &&
                            supplyBox.HasLockedRoller &&
                            supplyBox.LockedRollerId != playerId)
                        {
                            tx = new TransactionResult(TransactionStatus.TargetLocked);
                        }
                        else
                        {
                            var tempLoadout = new CoopWeaponLoadout(BalanceCatalog.CreateDefaultV2());
                            if (supplyBox.TryClaim(playerId, tempLoadout, out WeaponSpec claimed))
                            {
                                tx = new TransactionResult(TransactionStatus.Committed);
                                auxResult = CoopWeaponIndexMap.ToByte(claimed.Id);
                            }
                            else
                            {
                                tx = new TransactionResult(TransactionStatus.InvalidState);
                            }
                        }
                    }
                    else
                    {
                        tx = new TransactionResult(TransactionStatus.InvalidState);
                    }
                    break;
                }

                case CoopEconomyActionType.ReviveTeammate:
                    tx = targetId >= 1 && targetId <= CoopSnapshotCodec.MaxPlayers
                        ? escrow.RevivePlayer(cmdId, playerId, new MatchPlayerId(targetId))
                        : new TransactionResult(TransactionStatus.InvalidState);
                    break;

                case CoopEconomyActionType.ClaimQuestWonderWeapon:
                {
                    CoopSupplyBoxService supplyBox = ResolveSupplyBox();
                    if (supplyBox != null)
                    {
                        var tempLoadout = new CoopWeaponLoadout(BalanceCatalog.CreateDefaultV2());
                        var arcId = new WeaponId(BalanceCatalog.ArcDisruptorWeaponId);
                        TransactionStatus status = supplyBox.TryAwardQuestWeapon(cmdId, playerId, arcId, tempLoadout, out _);
                        tx = new TransactionResult(status);
                        if (status == TransactionStatus.Committed)
                            auxResult = CoopWeaponIndexMap.ToByte(arcId);
                    }
                    else
                    {
                        tx = new TransactionResult(TransactionStatus.InvalidState);
                    }
                    break;
                }

                default:
                    tx = new TransactionResult(TransactionStatus.InvalidState);
                    break;
            }

            return new CoopEconomyTransactionReceipt(
                cmdId,
                (byte)actionType,
                targetId,
                (byte)playerId.Slot,
                tx.Status,
                tx.SignalPointsDelta,
                tx.SalvageDelta,
                GetPlayerSpSafe(escrow, playerId.Slot),
                GetPlayerSalvageSafe(escrow, playerId.Slot),
                auxResult,
                escrow.LedgerRevision);
        }

        private void EmitAuthoritativeReceipt(ulong senderClientId, in CoopEconomyTransactionReceipt receipt)
        {
#if LS_HAS_NGO
            if (IsSpawned && IsServer)
            {
                BroadcastTransactionReceiptClientRpc(
                    receipt.CommandId,
                    receipt.ActionType,
                    receipt.TargetId,
                    receipt.PlayerSlot,
                    (byte)receipt.Status,
                    receipt.SignalPointsDelta,
                    receipt.SalvageDelta,
                    receipt.ResultingSignalPoints,
                    receipt.ResultingSalvage,
                    receipt.AuxResultData,
                    receipt.LedgerRevision);
                return;
            }
#endif

            if (_boundTransport is ICoopTargetedCommandTransport targeted &&
                _boundTransport.IsConnected &&
                _boundTransport.IsHost)
            {
                CoopTransportFrameCodec.EncodeEconomyReceiptBody(in receipt, _receiptBodyScratch, out int bodyBytes);
                CoopTransportFrameCodec.EncodeCommandEnvelope(
                    CoopReliableCommandKind.EconomyTransactionReceipt,
                    (byte)receipt.CommandId.PlayerSlot,
                    receipt.CommandId.Sequence,
                    new ReadOnlySpan<byte>(_receiptBodyScratch, 0, bodyBytes),
                    _commandTxScratch,
                    out int totalBytes);
                targeted.BroadcastReliableCommandToClients(new ReadOnlySpan<byte>(_commandTxScratch, 0, totalBytes));
            }

            ApplyInboundReceipt(in receipt);
        }

        private void ApplyInboundReceipt(in CoopEconomyTransactionReceipt receipt)
        {
            ReceiptsReceivedCount++;
            LastReceipt = receipt;

            CoopZombieMatchController matchCtrl = ResolveMatchController();
            if (matchCtrl != null)
                matchCtrl.ApplyAuthoritativeEconomyReceipt(in receipt);

            TransactionReceiptReceived?.Invoke(receipt);
        }

#if LS_HAS_NGO
        private void HandleLedgerNetStateChanged(CoopEconomyLedgerNetState previous, CoopEconomyLedgerNetState current)
        {
            if (IsServer)
                return;

            if (!IsOwner && NetworkManager != null)
            {
                CoopEconomyNetworkAdapter ownerAdapter = FindAdapterForNetworkManager(NetworkManager, preferOwner: true);
                if (ownerAdapter != null && ownerAdapter != this && ownerAdapter.IsOwner)
                    return;
            }

            ApplyNetLedgerStateToLocalEscrow(current, force: false);
        }

        private void ApplyNetLedgerStateToLocalEscrow(in CoopEconomyLedgerNetState state, bool force)
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
                return;

            state.ApplyToEscrow(escrow, force);
            HasReceivedAuthoritativeLedger = true;
            LedgerSyncUpdatesReceived++;

            int localSlot = ResolveLocalSlot();
            if (localSlot >= 1 && localSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                long highestSeq = escrow.GetHighestCommittedSequence(localSlot);
                if (highestSeq > 0L)
                    CommandIdGenerator.AdvanceMinimumSequence(localSlot, highestSeq);
            }

            ResolveMatchController()?.OnAuthoritativeLedgerSynced();
            AuthoritativeLedgerSynced?.Invoke(state.LedgerRevision);
        }
#endif

        private void ApplyDecodedLedgerEntries(
            CoopReplicatedPlayerLedger[] entries,
            int count,
            bool powerGridOnline,
            uint revision)
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
                return;

            for (int i = 0; i < count; i++)
                escrow.ApplyAuthoritativeLedgerSnapshot(in entries[i]);

            escrow.SetAuthoritativePowerGridOnline(powerGridOnline);
            HasReceivedAuthoritativeLedger = true;
            LedgerSyncUpdatesReceived++;
            _boundMatchController?.OnAuthoritativeLedgerSynced();
            AuthoritativeLedgerSynced?.Invoke(revision);
        }

        private bool TryAuthenticateSenderSlot(ulong senderClientId, out int slot)
        {
            Func<ulong, int> resolver = ResolveSenderSlotResolver();
            if (resolver != null)
            {
                int custom = resolver(senderClientId);
                if (custom >= 1 && custom <= CoopSnapshotCodec.MaxPlayers)
                {
                    slot = custom;
                    return true;
                }
            }

            ICoopNetworkTransport transport = ResolveTransport();

#if LS_HAS_NGO
            if (IsSpawned && NetworkManager != null)
            {
                if (senderClientId == NetworkManager.ServerClientId)
                {
                    slot = 1;
                    return true;
                }

                if (transport != null && transport.TryGetAssignedSlot(senderClientId, out int boundSlot) &&
                    boundSlot >= 1 && boundSlot <= CoopSnapshotCodec.MaxPlayers)
                {
                    slot = boundSlot;
                    return true;
                }

                CoopNetworkBootstrap boot = FindBootstrapForNetworkManager(NetworkManager);
                if (boot != null && boot.TryGetAssignedSlot(senderClientId, out int bootSlot) &&
                    bootSlot >= 1 && bootSlot <= CoopSnapshotCodec.MaxPlayers)
                {
                    slot = bootSlot;
                    return true;
                }
            }
#endif

            if (transport != null)
            {
                if (transport.IsHost && senderClientId == transport.LocalClientId)
                {
                    slot = 1;
                    return true;
                }

                if (transport.TryGetAssignedSlot(senderClientId, out int assigned) &&
                    assigned >= 1 && assigned <= CoopSnapshotCodec.MaxPlayers)
                {
                    slot = assigned;
                    return true;
                }
            }
            else if (senderClientId == 0UL)
            {
                slot = ResolveLocalSlot();
                return true;
            }

            slot = 0;
            return false;
        }

        private bool IsAuthoritativeHost()
        {
#if LS_HAS_NGO
            if (IsSpawned)
                return IsServer;
#endif
            ICoopNetworkTransport transport = ResolveTransport();
            if (transport != null)
                return transport.IsHost;
            return _isStandaloneHostFlag || ResolveMatchController() != null;
        }

        private int ResolveLocalSlot()
        {
            ICoopNetworkTransport transport = ResolveTransport();
            if (transport != null && transport.LocalPlayerSlot >= 1 && transport.LocalPlayerSlot <= CoopSnapshotCodec.MaxPlayers)
                return transport.LocalPlayerSlot;

            CoopZombieMatchController matchCtrl = ResolveMatchController();
            if (matchCtrl != null)
                return matchCtrl.LocalPlayerId.Slot;

#if LS_HAS_NGO
            if (IsSpawned && NetworkManager != null)
            {
                if (IsServer)
                    return 1;
                CoopNetworkBootstrap boot = FindBootstrapForNetworkManager(NetworkManager);
                if (boot != null && boot.ActiveTransport != null && boot.ActiveTransport.LocalPlayerSlot >= 1)
                    return boot.ActiveTransport.LocalPlayerSlot;
            }
#endif
            return 1;
        }

        private CoopEconomyEscrow ResolveEscrow()
        {
            if (_boundEscrow != null)
                return _boundEscrow;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedAdapters.Count; i++)
                {
                    CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._boundEscrow != null)
                        return candidate._boundEscrow;
                }
            }
#endif
            if (_boundMatchController != null)
                return _boundMatchController.Escrow;
            return CoopZombieMatchController.Instance != null ? CoopZombieMatchController.Instance.Escrow : null;
        }

        private ICoopNetworkTransport ResolveTransport()
        {
            if (_boundTransport != null)
                return _boundTransport;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedAdapters.Count; i++)
                {
                    CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._boundTransport != null)
                        return candidate._boundTransport;
                }

                CoopNetworkBootstrap boot = FindBootstrapForNetworkManager(NetworkManager);
                if (boot != null && boot.ActiveTransport != null)
                    return boot.ActiveTransport;
            }
#endif
            return _boundMatchController != null ? _boundMatchController.Transport : null;
        }

        private CoopZombieMatchController ResolveMatchController()
        {
            if (_boundMatchController != null)
                return _boundMatchController;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedAdapters.Count; i++)
                {
                    CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._boundMatchController != null)
                        return candidate._boundMatchController;
                }
            }
#endif
            return null;
        }

        private CoopSupplyBoxService ResolveSupplyBox()
        {
            if (_boundSupplyBox != null)
                return _boundSupplyBox;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedAdapters.Count; i++)
                {
                    CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._boundSupplyBox != null)
                        return candidate._boundSupplyBox;
                }
            }
#endif
            CoopZombieMatchController matchCtrl = ResolveMatchController();
            return matchCtrl != null ? matchCtrl.SupplyBox : null;
        }

        private Func<ulong, int> ResolveSenderSlotResolver()
        {
            if (_senderSlotResolver != null)
                return _senderSlotResolver;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedAdapters.Count; i++)
                {
                    CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._senderSlotResolver != null)
                        return candidate._senderSlotResolver;
                }
            }
#endif
            return null;
        }

        private Func<CommandId, MatchPlayerId, CoopEconomyActionType, int, int, CoopEconomyTransactionReceipt> ResolveCustomHostExecutor()
        {
            if (_customHostExecutor != null)
                return _customHostExecutor;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedAdapters.Count; i++)
                {
                    CoopEconomyNetworkAdapter candidate = SpawnedAdapters[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._customHostExecutor != null)
                        return candidate._customHostExecutor;
                }
            }
#endif
            return null;
        }

        private void AutoBindMatchControllerIfNeeded()
        {
            if (_boundMatchController != null)
                return;

            CoopZombieMatchController candidate = CoopZombieMatchController.Instance;
            if (candidate == null)
                return;

#if LS_HAS_NGO
            if (NetworkManager != null && CoopNetworkBootstrap.Instance != null)
            {
                NetworkManager singletonBootNm = CoopNetworkBootstrap.Instance.NetworkManager;
                if (singletonBootNm != null && singletonBootNm != NetworkManager)
                    return;
            }
#endif
            _boundMatchController = candidate;
            if (_boundEscrow == null)
                _boundEscrow = candidate.Escrow;
            if (_boundTransport == null)
                _boundTransport = candidate.Transport;
            if (_boundSupplyBox == null)
                _boundSupplyBox = candidate.SupplyBox;
        }

#if LS_HAS_NGO
        private NetworkManager ResolveActiveNetworkManager()
        {
            if (IsSpawned && NetworkManager != null)
                return NetworkManager;
            if (CoopNetworkBootstrap.Instance != null && CoopNetworkBootstrap.Instance.NetworkManager != null)
                return CoopNetworkBootstrap.Instance.NetworkManager;
            return NetworkManager.Singleton;
        }

        private static CoopNetworkBootstrap FindBootstrapForNetworkManager(NetworkManager nm)
        {
            if (nm == null)
                return CoopNetworkBootstrap.Instance;

            if (CoopNetworkBootstrap.Instance != null && CoopNetworkBootstrap.Instance.NetworkManager == nm)
                return CoopNetworkBootstrap.Instance;

            return nm.GetComponent<CoopNetworkBootstrap>();
        }
#endif

        private static ZoneId ResolveZoneIdForDirectEscrow(int targetId)
        {
            for (int i = 0; i < CoopStationZoneMaskCodec.MaxZoneBits; i++)
            {
                if (CoopStationZoneMaskCodec.TryGetCanonicalZoneId(i, out ZoneId candidate) &&
                    CoopEconomyTargetId.FromZoneId(candidate) == targetId)
                {
                    return candidate;
                }
            }
            return new ZoneId("zone_" + targetId);
        }

        private static SocketId ResolveBarricadeSocketForDirectEscrow(int targetId)
        {
            if (targetId >= 0 && CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(targetId, out SocketId byIndex))
                return byIndex;

            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                if (CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(i, out SocketId candidate) &&
                    CoopEconomyTargetId.FromSocketId(candidate) == targetId)
                {
                    return candidate;
                }
            }

            return new SocketId("win_" + Math.Max(1, targetId + 1).ToString("D2"));
        }

        private static int GetPlayerSpSafe(CoopEconomyEscrow escrow, int slot)
        {
            if (escrow == null || slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return 0;
            return escrow.TryGetPlayer(new MatchPlayerId(slot), out PlayerMatchLedger ledger) ? ledger.SignalPoints : 0;
        }

        private static int GetPlayerSalvageSafe(CoopEconomyEscrow escrow, int slot)
        {
            if (escrow == null || slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return 0;
            return escrow.TryGetPlayer(new MatchPlayerId(slot), out PlayerMatchLedger ledger) ? ledger.Salvage : 0;
        }
    }
}
