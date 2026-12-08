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
    public struct CoopPlayerVitalNetSlot : INetworkSerializable, IEquatable<CoopPlayerVitalNetSlot>
    {
        public byte PlayerSlot;
        public byte VitalState;
        public byte HealthByte;
        public byte MaxHealthByte;
        public byte ArmorByte;
        public ushort DownedRemainingCentiseconds;
        public byte ReviveProgressByte;
        public byte PrimaryReviverSlot;
        public byte ActiveReviverMask;
        public byte Flags;
        public byte ActivePerksMask;
        public byte PerksDecayedCount;
        public byte LastDecayedPerkByte;
        public ushort InvulnRemainingCentiseconds;

        public static CoopPlayerVitalNetSlot FromDomain(in CoopPlayerVitalReplicatedSlot src)
        {
            return new CoopPlayerVitalNetSlot
            {
                PlayerSlot = src.PlayerSlot,
                VitalState = (byte)src.VitalState,
                HealthByte = src.HealthByte,
                MaxHealthByte = src.MaxHealthByte,
                ArmorByte = src.ArmorByte,
                DownedRemainingCentiseconds = src.DownedRemainingCentiseconds,
                ReviveProgressByte = src.ReviveProgressByte,
                PrimaryReviverSlot = src.PrimaryReviverSlot,
                ActiveReviverMask = src.ActiveReviverMask,
                Flags = src.Flags,
                ActivePerksMask = src.ActivePerksMask,
                PerksDecayedCount = src.PerksDecayedCount,
                LastDecayedPerkByte = src.LastDecayedPerkByte,
                InvulnRemainingCentiseconds = src.InvulnRemainingCentiseconds
            };
        }

        public CoopPlayerVitalReplicatedSlot ToDomain()
        {
            PlayerVitalState vital = VitalState <= (byte)PlayerVitalState.DeadSpectator
                ? (PlayerVitalState)VitalState
                : PlayerVitalState.Alive;
            return new CoopPlayerVitalReplicatedSlot(
                PlayerSlot,
                vital,
                HealthByte,
                MaxHealthByte,
                ArmorByte,
                DownedRemainingCentiseconds,
                ReviveProgressByte,
                PrimaryReviverSlot,
                ActiveReviverMask,
                Flags,
                ActivePerksMask,
                PerksDecayedCount,
                LastDecayedPerkByte,
                InvulnRemainingCentiseconds);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PlayerSlot);
            serializer.SerializeValue(ref VitalState);
            serializer.SerializeValue(ref HealthByte);
            serializer.SerializeValue(ref MaxHealthByte);
            serializer.SerializeValue(ref ArmorByte);
            serializer.SerializeValue(ref DownedRemainingCentiseconds);
            serializer.SerializeValue(ref ReviveProgressByte);
            serializer.SerializeValue(ref PrimaryReviverSlot);
            serializer.SerializeValue(ref ActiveReviverMask);
            serializer.SerializeValue(ref Flags);
            serializer.SerializeValue(ref ActivePerksMask);
            serializer.SerializeValue(ref PerksDecayedCount);
            serializer.SerializeValue(ref LastDecayedPerkByte);
            serializer.SerializeValue(ref InvulnRemainingCentiseconds);
        }

        public bool Equals(CoopPlayerVitalNetSlot other)
        {
            return PlayerSlot == other.PlayerSlot
                && VitalState == other.VitalState
                && HealthByte == other.HealthByte
                && MaxHealthByte == other.MaxHealthByte
                && ArmorByte == other.ArmorByte
                && DownedRemainingCentiseconds == other.DownedRemainingCentiseconds
                && ReviveProgressByte == other.ReviveProgressByte
                && PrimaryReviverSlot == other.PrimaryReviverSlot
                && ActiveReviverMask == other.ActiveReviverMask
                && Flags == other.Flags
                && ActivePerksMask == other.ActivePerksMask
                && PerksDecayedCount == other.PerksDecayedCount
                && LastDecayedPerkByte == other.LastDecayedPerkByte
                && InvulnRemainingCentiseconds == other.InvulnRemainingCentiseconds;
        }

        public override bool Equals(object obj) => obj is CoopPlayerVitalNetSlot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot;
                hash = (hash * 397) ^ VitalState;
                hash = (hash * 397) ^ HealthByte;
                hash = (hash * 397) ^ MaxHealthByte;
                hash = (hash * 397) ^ ArmorByte;
                hash = (hash * 397) ^ DownedRemainingCentiseconds;
                hash = (hash * 397) ^ ReviveProgressByte;
                hash = (hash * 397) ^ PrimaryReviverSlot;
                hash = (hash * 397) ^ ActiveReviverMask;
                hash = (hash * 397) ^ Flags;
                hash = (hash * 397) ^ ActivePerksMask;
                hash = (hash * 397) ^ PerksDecayedCount;
                hash = (hash * 397) ^ LastDecayedPerkByte;
                hash = (hash * 397) ^ InvulnRemainingCentiseconds;
                return hash;
            }
        }
    }

    public struct CoopSquadVitalsNetState : INetworkSerializable, IEquatable<CoopSquadVitalsNetState>
    {
        public const byte MatchFlagSquadWipe = 1 << 0;
        public const byte MatchFlagSolo = 1 << 1;

        public uint Revision;
        public byte SlotMask;
        public byte MatchFlags;
        public ushort LastRespawnWave;
        public byte LastRespawnSlotMask;
        public CoopPlayerVitalNetSlot Slot1;
        public CoopPlayerVitalNetSlot Slot2;
        public CoopPlayerVitalNetSlot Slot3;
        public CoopPlayerVitalNetSlot Slot4;

        public bool IsSquadWipe => (MatchFlags & MatchFlagSquadWipe) != 0;
        public bool IsSoloMatch => (MatchFlags & MatchFlagSolo) != 0;

        public void SetSlot(int slot, in CoopPlayerVitalNetSlot value)
        {
            switch (slot)
            {
                case 1:
                    SlotMask |= 1 << 0;
                    Slot1 = value;
                    break;
                case 2:
                    SlotMask |= 1 << 1;
                    Slot2 = value;
                    break;
                case 3:
                    SlotMask |= 1 << 2;
                    Slot3 = value;
                    break;
                case 4:
                    SlotMask |= 1 << 3;
                    Slot4 = value;
                    break;
            }
        }

        public bool TryGetSlot(int slot, out CoopPlayerVitalReplicatedSlot domainSlot)
        {
            switch (slot)
            {
                case 1:
                    if ((SlotMask & (1 << 0)) != 0)
                    {
                        domainSlot = Slot1.ToDomain();
                        return true;
                    }
                    break;
                case 2:
                    if ((SlotMask & (1 << 1)) != 0)
                    {
                        domainSlot = Slot2.ToDomain();
                        return true;
                    }
                    break;
                case 3:
                    if ((SlotMask & (1 << 2)) != 0)
                    {
                        domainSlot = Slot3.ToDomain();
                        return true;
                    }
                    break;
                case 4:
                    if ((SlotMask & (1 << 3)) != 0)
                    {
                        domainSlot = Slot4.ToDomain();
                        return true;
                    }
                    break;
            }
            domainSlot = default;
            return false;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Revision);
            serializer.SerializeValue(ref SlotMask);
            serializer.SerializeValue(ref MatchFlags);
            serializer.SerializeValue(ref LastRespawnWave);
            serializer.SerializeValue(ref LastRespawnSlotMask);

            if ((SlotMask & (1 << 0)) != 0) Slot1.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 1)) != 0) Slot2.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 2)) != 0) Slot3.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 3)) != 0) Slot4.NetworkSerialize(serializer);
        }

        public bool PayloadEquals(in CoopSquadVitalsNetState other)
        {
            if (SlotMask != other.SlotMask ||
                MatchFlags != other.MatchFlags ||
                LastRespawnWave != other.LastRespawnWave ||
                LastRespawnSlotMask != other.LastRespawnSlotMask)
            {
                return false;
            }

            if ((SlotMask & (1 << 0)) != 0 && !Slot1.Equals(other.Slot1)) return false;
            if ((SlotMask & (1 << 1)) != 0 && !Slot2.Equals(other.Slot2)) return false;
            if ((SlotMask & (1 << 2)) != 0 && !Slot3.Equals(other.Slot3)) return false;
            if ((SlotMask & (1 << 3)) != 0 && !Slot4.Equals(other.Slot4)) return false;
            return true;
        }

        public bool Equals(CoopSquadVitalsNetState other)
        {
            return Revision == other.Revision && PayloadEquals(in other);
        }

        public override bool Equals(object obj) => obj is CoopSquadVitalsNetState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Revision;
                hash = (hash * 397) ^ SlotMask;
                hash = (hash * 397) ^ MatchFlags;
                hash = (hash * 397) ^ LastRespawnWave;
                hash = (hash * 397) ^ LastRespawnSlotMask;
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
    /// S028 Host-Authoritative Networked Downed, 15s+10s LIFO Perk Decay, 4s/2s Multi-Reviver Arbitration,
    /// Intermission Respawn, and Immediate SquadWipe NetworkBehaviour (WP-01..WP-06).
    /// Zero steady-state Update() GC allocations.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopReviveNetworkController : NetworkBehaviour
#else
    public sealed class CoopReviveNetworkController : MonoBehaviour
#endif
    {
        private const float ActivePublishIntervalSeconds = 0.10f; // 10 Hz smooth countdown/revive bar replication

        public static CoopReviveNetworkController ActiveController { get; private set; }

        private static readonly List<CoopReviveNetworkController> SpawnedControllers = new List<CoopReviveNetworkController>(8);

#if LS_HAS_NGO
        public readonly NetworkVariable<CoopSquadVitalsNetState> SquadVitalsState =
            new NetworkVariable<CoopSquadVitalsNetState>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        private bool _netVarSubscribed;
        private NetworkManager _subscribedDisconnectNm;
#endif

        private readonly CoopReviveDomain _domain = new CoopReviveDomain();
        private readonly CoopReviveEvent[] _eventScratch = new CoopReviveEvent[16];
        private readonly CoopPlayerVitalReplicatedSlot[] _prevClientSlots = new CoopPlayerVitalReplicatedSlot[CoopSnapshotCodec.MaxPlayers];
        private readonly Dictionary<ulong, int> _trackedClientSlots = new Dictionary<ulong, int>(4);
        private readonly CoopCommandIdGenerator _ownedCommandIds = new CoopCommandIdGenerator(0);

        private CoopZombieMatchController _boundMatchController;
        private CoopEconomyEscrow _boundEscrow;
        private WaveDirectorDomain _boundWaveDirector;
        private CoopEconomyNetworkAdapter _boundEconomyAdapter;
        private CoopStationNetworkState _boundStationState;
        private Func<ulong, int> _clientSlotResolver;
        private Func<int, Vector3> _playerPositionResolver;
        private bool _isStandaloneBound;
        private bool _isStandaloneHost;
        private bool _isStandaloneSolo;

        private uint _vitalsRevision;
        private float _publishTimer;
        private int _lastSentHoldTargetSlot;
        private bool _lastSentHoldState;
        private bool _hasPrevSquadWipe;
        private int _lastAppliedRespawnWave;
        private byte _lastRespawnSlotMask;
        private bool _clientHydrated;

        public CoopReviveDomain Domain => _domain;
        public bool IsSquadWipe => _domain.IsSquadWipe;
        public int LastRespawnWave => _domain.LastRespawnWave;
        public bool HasHydratedClientState => _clientHydrated;
        public bool IsNetworkedAuthorityActive
        {
            get
            {
#if LS_HAS_NGO
                NetworkManager nm = ResolveActiveNetworkManager();
                if (nm != null && nm.IsListening)
                    return true;
#endif
                return _isStandaloneBound;
            }
        }

        public int ReviveRpcReceivedCount { get; private set; }
        public int ReviveRpcRejectedCount { get; private set; }
        public int StateUpdatesAppliedCount { get; private set; }
        public int PerkDecayEventsObserved { get; private set; }
        public int ReviveCompletedEventsObserved { get; private set; }
        public int SpectatorRespawnEventsObserved { get; private set; }
        public int SquadWipeEventsObserved { get; private set; }
        public int DisconnectEvaluationsCount { get; private set; }

        public event Action<int> PlayerEnteredDowned;
        public event Action<int, int, byte> PlayerPerkDecayed; // (slot, perkIndexOrMinusOne, decayedCount)
        public event Action<int, int, int> PlayerRevived; // (targetSlot, primaryReviverSlot, rewardSp)
        public event Action<int> PlayerEnteredSpectator; // (slot)
        public event Action<int, byte> SpectatorsRespawned; // (waveNumber, slotMask)
        public event Action SquadWipeTriggered;
        public event Action<bool> SquadVitalsUpdated; // (isInitialSync)

#if LS_HAS_NGO
        public static CoopReviveNetworkController FindForNetworkManager(NetworkManager nm, bool preferOwner = true)
        {
            if (nm == null)
                return ActiveController;

            CoopReviveNetworkController fallback = null;
            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                CoopReviveNetworkController candidate = SpawnedControllers[i];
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

        public void BindMatchController(CoopZombieMatchController match)
        {
            _boundMatchController = match;
            _isStandaloneBound = false;
            _isStandaloneHost = false;
            _isStandaloneSolo = false;

            if (match != null)
            {
                _boundEscrow = match.Escrow;
                _boundWaveDirector = match.WaveDirector;
                _boundEconomyAdapter = match.EconomyNetworkAdapter;
                _boundStationState = match.StationNetworkState;
            }

            if (IsAuthoritativeHost())
            {
                SyncSlotsFromEscrow();
                CacheConnectedClientSlots();
                PublishAuthoritativeState(force: true);
            }
#if LS_HAS_NGO
            else if (IsSpawned && !IsServer && IsCanonicalClientHydrator() && !_clientHydrated)
            {
                ApplyNetStateToClientMirror(SquadVitalsState.Value, isInitialSync: true);
            }
#endif
        }

        public void BindStandalone(
            CoopEconomyEscrow escrow,
            WaveDirectorDomain waveDirector,
            bool isHost,
            bool isSoloMatch = false,
            Func<ulong, int> clientSlotResolver = null,
            Func<int, Vector3> playerPositionResolver = null,
            CoopEconomyNetworkAdapter economyAdapter = null,
            CoopStationNetworkState stationState = null)
        {
            _boundMatchController = null;
            _boundEscrow = escrow;
            _boundWaveDirector = waveDirector;
            _isStandaloneBound = true;
            _isStandaloneHost = isHost;
            _isStandaloneSolo = isSoloMatch;
            _clientSlotResolver = clientSlotResolver;
            _playerPositionResolver = playerPositionResolver;
            _boundEconomyAdapter = economyAdapter;
            _boundStationState = stationState;

            if (IsAuthoritativeHost())
            {
                SyncSlotsFromEscrow();
                CacheConnectedClientSlots();
                PublishAuthoritativeState(force: true);
            }
#if LS_HAS_NGO
            else if (IsSpawned && !IsServer && IsCanonicalClientHydrator())
            {
                ApplyNetStateToClientMirror(SquadVitalsState.Value, isInitialSync: true);
            }
#endif
        }

        public void SetPlayerPositionResolver(Func<int, Vector3> resolver)
        {
            _playerPositionResolver = resolver;
        }

        public void ResetSession()
        {
            _domain.Reset();
            Array.Clear(_prevClientSlots, 0, _prevClientSlots.Length);
            _vitalsRevision = 0u;
            _publishTimer = 0f;
            _lastSentHoldTargetSlot = 0;
            _lastSentHoldState = false;
            _hasPrevSquadWipe = false;
            _lastAppliedRespawnWave = 0;
            _lastRespawnSlotMask = 0;
            _clientHydrated = false;
            _ownedCommandIds.ResetAll();
        }

        public void ResetMetrics()
        {
            ReviveRpcReceivedCount = 0;
            ReviveRpcRejectedCount = 0;
            StateUpdatesAppliedCount = 0;
            PerkDecayEventsObserved = 0;
            ReviveCompletedEventsObserved = 0;
            SpectatorRespawnEventsObserved = 0;
            SquadWipeEventsObserved = 0;
            DisconnectEvaluationsCount = 0;
        }

        public void Unbind()
        {
            _boundMatchController = null;
            _boundEscrow = null;
            _boundWaveDirector = null;
            _boundEconomyAdapter = null;
            _boundStationState = null;
            _clientSlotResolver = null;
            _playerPositionResolver = null;
            _isStandaloneBound = false;
            _isStandaloneHost = false;
            _isStandaloneSolo = false;
            _trackedClientSlots.Clear();
        }

        public void RegisterSlot(int slot, bool hasVanguardRig = false)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
                return;

            _domain.RegisterPlayer(slot, hasVanguardRig);
            if (IsAuthoritativeHost())
                PublishAuthoritativeState(force: true);
        }

        public void SyncSlotVitals(int slot, float currentHp, float maxHp, float currentArmor, bool isBleeding, float invulnRemaining)
        {
            if (!IsAuthoritativeHost())
                return;
            _domain.SyncPlayerHealthFromVitals(slot, currentHp, maxHp, currentArmor, isBleeding, invulnRemaining);
        }

        public bool NotifySlotEnteredDowned(int slot)
        {
            if (!IsAuthoritativeHost())
                return false;

            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
                return false;

            bool solo = ResolveIsSoloMatch();
            if (!_domain.TryEnterDowned(slot, escrow, solo, out bool squadWipe))
                return false;

            PlayerEnteredDowned?.Invoke(slot);

            if (squadWipe)
                HandleAuthoritativeSquadWipe();

            PublishEconomyAndStations();
            PublishAuthoritativeState(force: true);
            return true;
        }

        public bool HandleSlotDisconnected(int slot)
        {
            return HandleSlotDisconnected(slot, out _);
        }

        public bool HandleSlotDisconnected(int slot, out bool cancelledActiveRevive)
        {
            cancelledActiveRevive = false;
            if (!IsAuthoritativeHost())
                return false;

            CoopEconomyEscrow escrow = ResolveEscrow();
            bool solo = ResolveIsSoloMatch();
            if (!_domain.UnregisterPlayer(slot, escrow, solo, out bool squadWipe, out cancelledActiveRevive))
                return false;

            DisconnectEvaluationsCount++;
            if (squadWipe)
                HandleAuthoritativeSquadWipe();

            PublishAuthoritativeState(force: true);
            return true;
        }

        public bool SubmitLocalReviveHold(int targetSlot, bool isHolding)
        {
            int normalizedTarget = isHolding ? targetSlot : (_lastSentHoldTargetSlot != 0 ? _lastSentHoldTargetSlot : targetSlot);
            if (!isHolding && !_lastSentHoldState)
                return false;
            if (isHolding && _lastSentHoldState && _lastSentHoldTargetSlot == targetSlot)
                return true;

            if (isHolding && _lastSentHoldState && _lastSentHoldTargetSlot != 0 && _lastSentHoldTargetSlot != targetSlot)
                DispatchSetReviveHold(_lastSentHoldTargetSlot, false);

            _lastSentHoldTargetSlot = isHolding ? targetSlot : 0;
            _lastSentHoldState = isHolding;
            return DispatchSetReviveHold(normalizedTarget, isHolding);
        }

        public void ReleaseLocalReviveHoldIfActive()
        {
            if (_lastSentHoldState)
                SubmitLocalReviveHold(_lastSentHoldTargetSlot, false);
        }

        private bool DispatchSetReviveHold(int targetSlot, bool isHolding)
        {
#if LS_HAS_NGO
            if (IsSpawned && NetworkManager != null && NetworkManager.IsListening)
            {
                SetReviveHoldRpc(targetSlot, isHolding);
                return true;
            }

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            {
                CoopReviveNetworkController spawned = FindForNetworkManager(NetworkManager.Singleton, preferOwner: true);
                if (spawned != null && spawned != this && spawned.IsSpawned)
                {
                    spawned.SetReviveHoldRpc(targetSlot, isHolding);
                    return true;
                }
            }
#endif
            if (IsAuthoritativeHost())
            {
                int localSlot = _boundMatchController != null ? _boundMatchController.LocalPlayerId.Slot : 1;
                return HandleServerReviveHold(localSlot, targetSlot, isHolding);
            }

            return false;
        }

#if LS_HAS_NGO
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        public void SetReviveHoldRpc(int targetSlot, bool isHolding, RpcParams rpcParams = default)
        {
            CoopReviveNetworkController canonical = ResolveCanonicalServerController();
            if (canonical != null && canonical != this)
            {
                canonical.HandleServerReviveHoldForClient(rpcParams.Receive.SenderClientId, targetSlot, isHolding);
                return;
            }
            HandleServerReviveHoldForClient(rpcParams.Receive.SenderClientId, targetSlot, isHolding);
        }
#else
        public void SetReviveHoldRpc(int targetSlot, bool isHolding)
        {
            int localSlot = _boundMatchController != null ? _boundMatchController.LocalPlayerId.Slot : 1;
            HandleServerReviveHold(localSlot, targetSlot, isHolding);
        }
#endif

        public void StepHostSimulation(float dt)
        {
            if (!IsAuthoritativeHost() || float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                return;

            using (CoopProfilerMarkers.ReviveHostTick.Auto())
            {
                CoopEconomyEscrow escrow = ResolveEscrow();
                if (escrow == null)
                    return;

                SyncSlotsFromEscrow();
                EnforceActiveReviveRangeGuards(escrow);

                bool solo = ResolveIsSoloMatch();
                _domain.Tick(
                    dt,
                    escrow,
                    solo,
                    NextCommandIdForSlot,
                    _eventScratch,
                    out int eventCount);

                bool discreteChange = false;
                bool ledgerChanged = false;

                for (int i = 0; i < eventCount; i++)
                {
                    ref readonly CoopReviveEvent evt = ref _eventScratch[i];
                    switch (evt.Kind)
                    {
                        case CoopReviveEventKind.EnteredDowned:
                            discreteChange = true;
                            PlayerEnteredDowned?.Invoke(evt.TargetSlot);
                            break;

                        case CoopReviveEventKind.PerkDecayed:
                            discreteChange = true;
                            ledgerChanged = true;
                            PerkDecayEventsObserved++;
                            PlayerPerkDecayed?.Invoke(evt.TargetSlot, evt.AuxInt, evt.PerksDecayedCount);
                            break;

                        case CoopReviveEventKind.ReviveStarted:
                        case CoopReviveEventKind.ReviveStopped:
                            discreteChange = true;
                            break;

                        case CoopReviveEventKind.ReviveCompleted:
                            discreteChange = true;
                            ledgerChanged = true;
                            ReviveCompletedEventsObserved++;
                            PlayerRevived?.Invoke(evt.TargetSlot, evt.ReviverSlot, evt.AuxInt);
                            ApplyHostLocalPlayerRevived(evt.TargetSlot, evt.ReviverSlot, evt.AuxInt);
                            break;

                        case CoopReviveEventKind.EnteredDeadSpectator:
                            discreteChange = true;
                            ledgerChanged = true;
                            PlayerEnteredSpectator?.Invoke(evt.TargetSlot);
                            break;

                        case CoopReviveEventKind.SquadWipeTriggered:
                            discreteChange = true;
                            HandleAuthoritativeSquadWipe();
                            break;
                    }
                }

                if (ledgerChanged)
                    PublishEconomyAndStations();

                if (discreteChange)
                {
                    _publishTimer = 0f;
                    PublishAuthoritativeState(force: true);
                }
                else if (HasAnyActiveVitalTimer())
                {
                    _publishTimer += dt;
                    if (_publishTimer >= ActivePublishIntervalSeconds)
                    {
                        _publishTimer = 0f;
                        PublishAuthoritativeState(force: false);
                    }
                }
            }
        }

        public int RespawnSpectatorsOnIntermission(int waveNumber)
        {
            if (!IsAuthoritativeHost())
                return 0;

            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
                return 0;

            int count = _domain.HandleIntermissionRespawn(
                waveNumber,
                escrow,
                _eventScratch,
                out int eventCount,
                CoopReviveDomain.IntermissionRespawnSignalPointsFloor);

            if (count <= 0)
                return 0;

            byte respawnMask = 0;
            for (int i = 0; i < eventCount; i++)
            {
                if (_eventScratch[i].Kind == CoopReviveEventKind.IntermissionRespawned &&
                    _eventScratch[i].TargetSlot >= 1 &&
                    _eventScratch[i].TargetSlot <= CoopSnapshotCodec.MaxPlayers)
                {
                    respawnMask |= (byte)(1 << (_eventScratch[i].TargetSlot - 1));
                }
            }

            _lastRespawnSlotMask = respawnMask;
            _lastAppliedRespawnWave = waveNumber;
            SpectatorRespawnEventsObserved++;
            SpectatorsRespawned?.Invoke(waveNumber, respawnMask);
            PublishEconomyAndStations();
            PublishAuthoritativeState(force: true);
            return count;
        }

        public bool TryGetSlotState(int slot, out CoopPlayerVitalReplicatedSlot state)
        {
            if (!IsAuthoritativeHost())
            {
#if LS_HAS_NGO
                if (!_clientHydrated && IsSpawned && SquadVitalsState.Value.Revision > 0u)
                    ApplyNetStateToClientMirror(SquadVitalsState.Value, isInitialSync: true);
#endif
                return _domain.TryGetClientMirrorSlot(slot, out state);
            }

            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers || !_domain.IsSlotRegistered(slot))
            {
                state = default;
                return false;
            }

            state = _domain.CaptureSlotSnapshot(slot, ResolveEscrow());
            return state.IsRegistered;
        }

        public int GetAllSlotStates(Span<CoopPlayerVitalReplicatedSlot> destination)
        {
            if (!IsAuthoritativeHost())
            {
#if LS_HAS_NGO
                if (!_clientHydrated && IsSpawned && SquadVitalsState.Value.Revision > 0u)
                    ApplyNetStateToClientMirror(SquadVitalsState.Value, isInitialSync: true);
#endif
                return _domain.CopyAllClientMirrorSlots(destination);
            }

            CoopEconomyEscrow escrow = ResolveEscrow();
            int written = 0;
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers && written < destination.Length; slot++)
            {
                if (_domain.IsSlotRegistered(slot))
                {
                    CoopPlayerVitalReplicatedSlot snap = _domain.CaptureSlotSnapshot(slot, escrow);
                    if (snap.IsRegistered)
                        destination[written++] = snap;
                }
            }
            return written;
        }

        public void PublishAuthoritativeState(bool force = false)
        {
            if (!IsAuthoritativeHost())
                return;

            using (CoopProfilerMarkers.ReviveStatePublish.Auto())
            {
#if LS_HAS_NGO
                NetworkManager activeNm = ResolveActiveNetworkManager();
                if (activeNm == null || !activeNm.IsListening || !activeNm.IsServer)
                    return;

                SyncSlotsFromEscrow();
                CoopEconomyEscrow escrow = ResolveEscrow();
                CoopSquadVitalsNetState next = BuildSquadVitalsNetState(escrow, force);

                if (IsSpawned && IsServer)
                    SquadVitalsState.Value = next;

                for (int i = 0; i < SpawnedControllers.Count; i++)
                {
                    CoopReviveNetworkController sibling = SpawnedControllers[i];
                    if (sibling == null || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != activeNm)
                        continue;

                    sibling._vitalsRevision = _vitalsRevision;
                    sibling._lastRespawnSlotMask = _lastRespawnSlotMask;
                    sibling.SquadVitalsState.Value = next;
                }
#endif
            }
        }

        private void Update()
        {
            if (!IsAuthoritativeHost())
                return;

            // Standalone bound controllers or match-bound controllers step once per frame on canonical server instance.
#if LS_HAS_NGO
            if (IsSpawned && IsServer && NetworkManager != null)
            {
                CoopReviveNetworkController canonical = ResolveCanonicalServerController();
                if (canonical != null && canonical != this)
                    return;
            }
#endif
            if (_boundMatchController != null || _isStandaloneBound)
                StepHostSimulation(Time.deltaTime);
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            if (!SpawnedControllers.Contains(this))
                SpawnedControllers.Add(this);

            if (ActiveController == null || IsOwner || IsServer)
                ActiveController = this;

            if (IsServer)
            {
                if (_subscribedDisconnectNm == null && NetworkManager != null)
                {
                    _subscribedDisconnectNm = NetworkManager;
                    _subscribedDisconnectNm.OnClientDisconnectCallback += HandleServerClientDisconnected;
                }

                CopyBindingsFromSiblingServerIfNeeded();
                AutoBindMatchControllerIfNeeded();
                CacheConnectedClientSlots();

                if (_boundMatchController != null && IsOwner)
                    _boundMatchController.BindReviveNetworkController(this);
                else if (_boundEscrow != null)
                    PublishAuthoritativeState(force: true);
                else
                    CopyPublishedNetVarFromSiblingServerIfPresent();
            }
            else
            {
                SubscribeNetVarCallbacks();
                AutoBindMatchControllerIfNeeded();

                if (IsCanonicalClientHydrator())
                {
                    if (_boundMatchController != null)
                        _boundMatchController.BindReviveNetworkController(this);
                    if (!_clientHydrated && SquadVitalsState.Value.Revision > 0u)
                        ApplyNetStateToClientMirror(SquadVitalsState.Value, isInitialSync: true);
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            CleanupSpawnedState();
        }
#endif

        private void OnDisable()
        {
            ReleaseLocalReviveHoldIfActive();
            UnsubscribeCallbacksOnly();
            if (ActiveController == this)
                ActiveController = null;
        }

#if LS_HAS_NGO
        public override void OnDestroy()
        {
            CleanupSpawnedState();
            ClearAllEvents();
            Unbind();
            base.OnDestroy();
        }
#else
        private void OnDestroy()
        {
            CleanupSpawnedState();
            ClearAllEvents();
            Unbind();
        }
#endif

        private void CleanupSpawnedState()
        {
            ReleaseLocalReviveHoldIfActive();
            SpawnedControllers.Remove(this);
            UnsubscribeCallbacksOnly();
            _trackedClientSlots.Clear();
            if (ActiveController == this)
                ActiveController = null;
        }

        private void UnsubscribeCallbacksOnly()
        {
#if LS_HAS_NGO
            if (_netVarSubscribed)
            {
                SquadVitalsState.OnValueChanged -= HandleSquadVitalsNetStateChanged;
                _netVarSubscribed = false;
            }

            if (_subscribedDisconnectNm != null)
            {
                _subscribedDisconnectNm.OnClientDisconnectCallback -= HandleServerClientDisconnected;
                _subscribedDisconnectNm = null;
            }
#endif
        }

        private void ClearAllEvents()
        {
            PlayerEnteredDowned = null;
            PlayerPerkDecayed = null;
            PlayerRevived = null;
            PlayerEnteredSpectator = null;
            SpectatorsRespawned = null;
            SquadWipeTriggered = null;
            SquadVitalsUpdated = null;
        }

#if LS_HAS_NGO
        private void SubscribeNetVarCallbacks()
        {
            if (_netVarSubscribed)
                return;

            SquadVitalsState.OnValueChanged += HandleSquadVitalsNetStateChanged;
            _netVarSubscribed = true;
        }

        private void HandleSquadVitalsNetStateChanged(CoopSquadVitalsNetState previous, CoopSquadVitalsNetState current)
        {
            if (!IsCanonicalClientHydrator())
                return;

            using (CoopProfilerMarkers.ReviveStateApply.Auto())
            {
                ApplyNetStateToClientMirror(current, isInitialSync: false);
            }
        }

        private void ApplyNetStateToClientMirror(in CoopSquadVitalsNetState netState, bool isInitialSync)
        {
            _clientHydrated = true;
            StateUpdatesAppliedCount++;

            _domain.SetSquadWipeFlag(netState.IsSquadWipe);
            CoopEconomyEscrow escrow = ResolveEscrow();

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                int idx = slot - 1;
                CoopPlayerVitalReplicatedSlot prev = _prevClientSlots[idx];

                if (!netState.TryGetSlot(slot, out CoopPlayerVitalReplicatedSlot curr) || !curr.IsRegistered)
                {
                    _domain.ClearClientMirrorSlot(slot);
                    _prevClientSlots[idx] = default;
                    continue;
                }

                _domain.ApplyReplicatedSlotSnapshot(in curr);
                _prevClientSlots[idx] = curr;

                // Mirror vital state into local client escrow for HUD & controller parity
                escrow?.ApplyAuthoritativeVitalMirror(in curr);

                if (!isInitialSync && prev.IsRegistered)
                {
                    if (prev.VitalState != PlayerVitalState.Downed && curr.VitalState == PlayerVitalState.Downed)
                    {
                        PlayerEnteredDowned?.Invoke(slot);
                    }
                    else if (curr.VitalState == PlayerVitalState.Downed && curr.PerksDecayedCount > prev.PerksDecayedCount)
                    {
                        PerkDecayEventsObserved++;
                        int perkIdx = curr.HasLastDecayedPerk ? (int)curr.LastDecayedPerk : -1;
                        PlayerPerkDecayed?.Invoke(slot, perkIdx, curr.PerksDecayedCount);
                    }
                    else if (prev.VitalState == PlayerVitalState.Downed && curr.VitalState == PlayerVitalState.Alive)
                    {
                        ReviveCompletedEventsObserved++;
                        int reward = prev.PrimaryReviverSlot == slot && netState.IsSoloMatch ? 0 : BalanceCatalog.ReviveRewardSp;
                        PlayerRevived?.Invoke(slot, prev.PrimaryReviverSlot, reward);
                    }
                    else if (prev.VitalState != PlayerVitalState.DeadSpectator && curr.VitalState == PlayerVitalState.DeadSpectator)
                    {
                        PlayerEnteredSpectator?.Invoke(slot);
                    }
                }
            }

            if (netState.LastRespawnWave > _lastAppliedRespawnWave && netState.LastRespawnSlotMask != 0)
            {
                _lastAppliedRespawnWave = netState.LastRespawnWave;
                _lastRespawnSlotMask = netState.LastRespawnSlotMask;
                if (!isInitialSync)
                {
                    SpectatorRespawnEventsObserved++;
                    SpectatorsRespawned?.Invoke(netState.LastRespawnWave, netState.LastRespawnSlotMask);
                }
            }

            if (netState.IsSquadWipe && (!_hasPrevSquadWipe || !isInitialSync))
            {
                if (!_hasPrevSquadWipe)
                {
                    _hasPrevSquadWipe = true;
                    SquadWipeEventsObserved++;
                    SquadWipeTriggered?.Invoke();
                }
            }
            else if (!netState.IsSquadWipe)
            {
                _hasPrevSquadWipe = false;
            }

            SquadVitalsUpdated?.Invoke(isInitialSync);
        }

        private CoopSquadVitalsNetState BuildSquadVitalsNetState(CoopEconomyEscrow escrow, bool force)
        {
            var next = new CoopSquadVitalsNetState
            {
                LastRespawnWave = (ushort)Math.Max(0, Math.Min(ushort.MaxValue, _domain.LastRespawnWave)),
                LastRespawnSlotMask = _lastRespawnSlotMask
            };

            if (_domain.IsSquadWipe)
                next.MatchFlags |= CoopSquadVitalsNetState.MatchFlagSquadWipe;
            if (ResolveIsSoloMatch())
                next.MatchFlags |= CoopSquadVitalsNetState.MatchFlagSolo;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if (!_domain.IsSlotRegistered(slot))
                    continue;
                CoopPlayerVitalReplicatedSlot snap = _domain.CaptureSlotSnapshot(slot, escrow);
                if (snap.IsRegistered)
                    next.SetSlot(slot, CoopPlayerVitalNetSlot.FromDomain(in snap));
            }

            CoopSquadVitalsNetState prev = SquadVitalsState.Value;
            if (!next.PayloadEquals(in prev) || (force && _vitalsRevision == 0u))
                _vitalsRevision++;

            next.Revision = _vitalsRevision;
            return next;
        }

        private void HandleServerClientDisconnected(ulong clientId)
        {
            if (!IsSpawned || !IsServer)
                return;

            CoopReviveNetworkController canonical = ResolveCanonicalServerController();
            if (canonical != null && canonical != this)
                return;

            CoopSessionResilienceController resilience = CoopSessionResilienceController.FindForNetworkManager(NetworkManager, preferOwner: true);
            if (resilience != null && resilience.IsSessionBound)
                return;

            int slot = 0;
            bool resolved = _trackedClientSlots.TryGetValue(clientId, out slot) &&
                            slot >= 1 &&
                            slot <= CoopSnapshotCodec.MaxPlayers;
            _trackedClientSlots.Remove(clientId);

            if (!resolved && !TryResolveClientSlot(clientId, out slot))
                return;

            HandleSlotDisconnected(slot);
        }

        private void HandleServerReviveHoldForClient(ulong senderClientId, int targetSlot, bool isHolding)
        {
            ReviveRpcReceivedCount++;
            if (!IsAuthoritativeHost())
            {
                ReviveRpcRejectedCount++;
                return;
            }

            if (!TryResolveClientSlot(senderClientId, out int senderSlot))
            {
                ReviveRpcRejectedCount++;
                return;
            }

            HandleServerReviveHold(senderSlot, targetSlot, isHolding);
        }
#endif

        public bool HandleServerReviveHold(int reviverSlot, int targetSlot, bool isHolding)
        {
            if (!IsAuthoritativeHost())
            {
                ReviveRpcRejectedCount++;
                return false;
            }

            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
            {
                ReviveRpcRejectedCount++;
                return false;
            }

            bool withinRange = !isHolding || ValidateReviveRange(reviverSlot, targetSlot);
            bool solo = ResolveIsSoloMatch();
            bool accepted = _domain.SetReviveHold(reviverSlot, targetSlot, isHolding, escrow, solo, withinRange);
            if (!accepted && isHolding)
            {
                ReviveRpcRejectedCount++;
                return false;
            }

            if (accepted)
                PublishAuthoritativeState(force: true);
            return accepted;
        }

        private void EnforceActiveReviveRangeGuards(CoopEconomyEscrow escrow)
        {
            if (_playerPositionResolver == null && _boundMatchController == null)
                return;

            for (int targetSlot = 1; targetSlot <= CoopSnapshotCodec.MaxPlayers; targetSlot++)
            {
                byte mask = _domain.GetActiveReviverMask(targetSlot);
                if (mask == 0)
                    continue;

                for (int revSlot = 1; revSlot <= CoopSnapshotCodec.MaxPlayers; revSlot++)
                {
                    if ((mask & (1 << (revSlot - 1))) == 0)
                        continue;

                    if (!ValidateReviveRange(revSlot, targetSlot))
                        _domain.SetReviveHold(revSlot, targetSlot, isHolding: false, escrow, ResolveIsSoloMatch());
                }
            }
        }

        private bool ValidateReviveRange(int reviverSlot, int targetSlot)
        {
            if (reviverSlot == targetSlot)
                return true;

            if (!TryResolvePlayerPosition(reviverSlot, out Vector3 revPos) ||
                !TryResolvePlayerPosition(targetSlot, out Vector3 targetPos))
            {
                return true; // If no position resolver is wired in unit/standalone mode, rely on domain state checks
            }

            float dist = Vector3.Distance(revPos, targetPos);
            return dist <= CoopReviveDomain.ReviveHoldGraceMaxRangeMeters;
        }

        private bool TryResolvePlayerPosition(int slot, out Vector3 position)
        {
            if (_playerPositionResolver != null)
            {
                position = _playerPositionResolver(slot);
                return !float.IsNaN(position.x) && !float.IsInfinity(position.x);
            }

            if (_boundMatchController != null)
            {
                if (slot == _boundMatchController.LocalPlayerId.Slot && _boundMatchController.LocalPlayer != null)
                {
                    position = _boundMatchController.LocalPlayer.transform.position;
                    return true;
                }

                if (_boundMatchController.RemotePlayerManager != null &&
                    _boundMatchController.RemotePlayerManager.TryGetPresenter(slot, out CoopRemotePlayerPresenter presenter) &&
                    presenter != null)
                {
                    position = presenter.transform.position;
                    return true;
                }
            }

            position = Vector3.zero;
            return false;
        }

        private void HandleAuthoritativeSquadWipe()
        {
            SquadWipeEventsObserved++;
            WaveDirectorDomain director = ResolveWaveDirector();
            if (director != null && director.Phase != MatchPhase.SquadWipe)
                director.TriggerSquadWipe();
            SquadWipeTriggered?.Invoke();
        }

        private void ApplyHostLocalPlayerRevived(int targetSlot, int primaryReviverSlot, int rewardSp)
        {
            if (_boundMatchController == null)
                return;

            if (targetSlot == _boundMatchController.LocalPlayerId.Slot && _boundMatchController.LocalPlayer != null)
                _boundMatchController.LocalPlayer.RestoreAfterRevive();

            if (primaryReviverSlot == _boundMatchController.LocalPlayerId.Slot && rewardSp > 0)
                _boundMatchController.NotifyReviveRewardAwarded(rewardSp);
        }

        private void PublishEconomyAndStations()
        {
            _boundEconomyAdapter?.PublishAuthoritativeLedgerSnapshot(force: true);
            _boundStationState?.PublishAuthoritativeState(force: true);
        }

        private void SyncSlotsFromEscrow()
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
                return;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                var pid = new MatchPlayerId(slot);
                if (escrow.TryGetPlayer(pid, out PlayerMatchLedger ledger))
                    _domain.RegisterPlayer(slot, ledger.HasPerk(PerkType.VanguardRig));
            }
        }

        private bool HasAnyActiveVitalTimer()
        {
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if (!_domain.IsSlotRegistered(slot))
                    continue;
                CoopPlayerVitalReplicatedSlot s = _domain.CaptureSlotSnapshot(slot, ResolveEscrow());
                if (s.IsDowned || s.IsInvulnerable || s.ActiveReviverMask != 0)
                    return true;
            }
            return false;
        }

        private CommandId NextCommandIdForSlot(int slot)
        {
            int clamped = slot < 0 ? 0 : (slot > CoopSnapshotCodec.MaxPlayers ? CoopSnapshotCodec.MaxPlayers : slot);
            if (_boundMatchController != null)
                return _boundMatchController.CommandIdGenerator.NextForSlot(clamped);
            return _ownedCommandIds.NextForSlot(clamped);
        }

        private CoopEconomyEscrow ResolveEscrow() =>
            _boundEscrow != null ? _boundEscrow : (_boundMatchController != null ? _boundMatchController.Escrow : null);

        private WaveDirectorDomain ResolveWaveDirector() =>
            _boundWaveDirector != null ? _boundWaveDirector : (_boundMatchController != null ? _boundMatchController.WaveDirector : null);

        private bool ResolveIsSoloMatch() =>
            _boundMatchController != null ? _boundMatchController.IsSoloMatch : _isStandaloneSolo;

        private bool IsAuthoritativeHost()
        {
            if (_isStandaloneBound)
                return _isStandaloneHost;
#if LS_HAS_NGO
            NetworkManager nm = ResolveActiveNetworkManager();
            if (nm != null && nm.IsListening)
                return nm.IsServer;
#endif
            if (_boundMatchController != null)
                return !_boundMatchController.IsRemoteCoopClient;
            return true;
        }

        private void CacheConnectedClientSlots()
        {
#if LS_HAS_NGO
            NetworkManager activeNm = ResolveActiveNetworkManager();
            if (activeNm == null || !activeNm.IsServer)
                return;

            CoopReviveNetworkController canonical = ResolveCanonicalServerController();
            Dictionary<ulong, int> targetCache = canonical != null ? canonical._trackedClientSlots : _trackedClientSlots;

            IReadOnlyList<ulong> connectedIds = activeNm.ConnectedClientsIds;
            if (connectedIds == null)
                return;

            for (int i = 0; i < connectedIds.Count; i++)
            {
                ulong cid = connectedIds[i];
                if (TryResolveClientSlot(cid, out int resolvedSlot) &&
                    resolvedSlot >= 1 &&
                    resolvedSlot <= CoopSnapshotCodec.MaxPlayers)
                {
                    targetCache[cid] = resolvedSlot;
                }
            }
#endif
        }

#if LS_HAS_NGO
        private bool TryResolveClientSlot(ulong clientId, out int slot)
        {
            if (_clientSlotResolver != null)
            {
                int custom = _clientSlotResolver(clientId);
                if (custom >= 1 && custom <= CoopSnapshotCodec.MaxPlayers)
                {
                    slot = custom;
                    return true;
                }
            }

            if (NetworkManager != null && clientId == NetworkManager.ServerClientId)
            {
                slot = 1;
                return true;
            }

            if (_boundMatchController != null && _boundMatchController.Transport != null &&
                _boundMatchController.Transport.TryGetAssignedSlot(clientId, out int transportSlot) &&
                transportSlot >= 1 &&
                transportSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                slot = transportSlot;
                return true;
            }

            CoopNetworkBootstrap boot = FindBootstrapForNetworkManager(NetworkManager);
            if (boot != null && boot.TryGetAssignedSlot(clientId, out int bootSlot) &&
                bootSlot >= 1 &&
                bootSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                slot = bootSlot;
                return true;
            }

            slot = 0;
            return false;
        }

        private NetworkManager ResolveActiveNetworkManager() =>
            NetworkManager != null ? NetworkManager : NetworkManager.Singleton;

        private CoopReviveNetworkController ResolveCanonicalServerController()
        {
            NetworkManager nm = ResolveActiveNetworkManager();
            return nm != null ? FindForNetworkManager(nm, preferOwner: true) : ActiveController;
        }

        private bool IsCanonicalClientHydrator()
        {
            if (IsServer)
                return false;
            if (NetworkManager == null)
                return true;
            CoopReviveNetworkController canonical = FindForNetworkManager(NetworkManager, preferOwner: true);
            return canonical == null || canonical == this;
        }

        private void CopyBindingsFromSiblingServerIfNeeded()
        {
            if (NetworkManager == null || _boundEscrow != null || _boundMatchController != null || _isStandaloneBound)
                return;

            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                CoopReviveNetworkController sibling = SpawnedControllers[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;
                if (sibling._boundMatchController == null && sibling._boundEscrow == null)
                    continue;

                _boundMatchController = sibling._boundMatchController;
                _boundEscrow = sibling._boundEscrow;
                _boundWaveDirector = sibling._boundWaveDirector;
                _boundEconomyAdapter = sibling._boundEconomyAdapter;
                _boundStationState = sibling._boundStationState;
                _clientSlotResolver = sibling._clientSlotResolver;
                _playerPositionResolver = sibling._playerPositionResolver;
                _isStandaloneBound = sibling._isStandaloneBound;
                _isStandaloneHost = sibling._isStandaloneHost;
                _isStandaloneSolo = sibling._isStandaloneSolo;
                return;
            }
        }

        private void CopyPublishedNetVarFromSiblingServerIfPresent()
        {
            if (NetworkManager == null)
                return;

            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                CoopReviveNetworkController sibling = SpawnedControllers[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;
                if (sibling.SquadVitalsState.Value.Revision == 0u)
                    continue;

                _vitalsRevision = sibling._vitalsRevision;
                _lastRespawnSlotMask = sibling._lastRespawnSlotMask;
                SquadVitalsState.Value = sibling.SquadVitalsState.Value;
                return;
            }
        }

        private void AutoBindMatchControllerIfNeeded()
        {
            if (_boundMatchController != null || _isStandaloneBound)
                return;

            CoopZombieMatchController match = CoopZombieMatchController.Instance;
            if (match == null)
                return;

            if (NetworkManager != null && CoopNetworkBootstrap.Instance != null)
            {
                NetworkManager singletonBootNm = CoopNetworkBootstrap.Instance.NetworkManager;
                if (singletonBootNm != null && singletonBootNm != NetworkManager)
                    return;
            }

            _boundMatchController = match;
            _boundEscrow = match.Escrow;
            _boundWaveDirector = match.WaveDirector;
            _boundEconomyAdapter = match.EconomyNetworkAdapter;
            _boundStationState = match.StationNetworkState;
            match.BindReviveNetworkController(this);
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
