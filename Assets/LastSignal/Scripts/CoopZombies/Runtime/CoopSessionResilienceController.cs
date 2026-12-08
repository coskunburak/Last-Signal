using System;
using System.Collections.Generic;
using System.IO;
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
    /// NGO NetworkVariable struct mirroring <see cref="CoopSessionMatchSyncSnapshot"/> for late-join and live match sync.
    /// </summary>
    public struct CoopSessionMatchNetState : INetworkSerializable, IEquatable<CoopSessionMatchNetState>
    {
        public ushort CurrentWave;
        public byte Phase;
        public byte ActivePlayerCount;
        public byte ConnectedSlotMask;
        public bool PowerGridOnline;
        public bool IsLateJoinWindowOpen;
        public uint UnlockedZoneMask;
        public ushort RemainingZombies;
        public uint Revision;

        public static CoopSessionMatchNetState FromDomain(in CoopSessionMatchSyncSnapshot src)
        {
            return new CoopSessionMatchNetState
            {
                CurrentWave = src.CurrentWave,
                Phase = (byte)src.Phase,
                ActivePlayerCount = src.ActivePlayerCount,
                ConnectedSlotMask = src.ConnectedSlotMask,
                PowerGridOnline = src.PowerGridOnline,
                IsLateJoinWindowOpen = src.IsLateJoinWindowOpen,
                UnlockedZoneMask = src.UnlockedZoneMask,
                RemainingZombies = src.RemainingZombies,
                Revision = src.Revision
            };
        }

        public CoopSessionMatchSyncSnapshot ToDomain()
        {
            MatchPhase phase = Phase <= (byte)MatchPhase.SquadWipe
                ? (MatchPhase)Phase
                : MatchPhase.Lobby;

            return new CoopSessionMatchSyncSnapshot(
                CurrentWave,
                phase,
                ActivePlayerCount,
                ConnectedSlotMask,
                PowerGridOnline,
                IsLateJoinWindowOpen,
                UnlockedZoneMask,
                RemainingZombies,
                Revision);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref CurrentWave);
            serializer.SerializeValue(ref Phase);
            serializer.SerializeValue(ref ActivePlayerCount);
            serializer.SerializeValue(ref ConnectedSlotMask);
            serializer.SerializeValue(ref PowerGridOnline);
            serializer.SerializeValue(ref IsLateJoinWindowOpen);
            serializer.SerializeValue(ref UnlockedZoneMask);
            serializer.SerializeValue(ref RemainingZombies);
            serializer.SerializeValue(ref Revision);
        }

        public bool PayloadEquals(in CoopSessionMatchNetState other)
        {
            return CurrentWave == other.CurrentWave
                && Phase == other.Phase
                && ActivePlayerCount == other.ActivePlayerCount
                && ConnectedSlotMask == other.ConnectedSlotMask
                && PowerGridOnline == other.PowerGridOnline
                && IsLateJoinWindowOpen == other.IsLateJoinWindowOpen
                && UnlockedZoneMask == other.UnlockedZoneMask
                && RemainingZombies == other.RemainingZombies;
        }

        public bool Equals(CoopSessionMatchNetState other)
        {
            return Revision == other.Revision && PayloadEquals(in other);
        }

        public override bool Equals(object obj) => obj is CoopSessionMatchNetState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = CurrentWave;
                hash = (hash * 397) ^ Phase;
                hash = (hash * 397) ^ ActivePlayerCount;
                hash = (hash * 397) ^ ConnectedSlotMask;
                hash = (hash * 397) ^ (PowerGridOnline ? 1 : 0);
                hash = (hash * 397) ^ (IsLateJoinWindowOpen ? 1 : 0);
                hash = (hash * 397) ^ (int)UnlockedZoneMask;
                hash = (hash * 397) ^ RemainingZombies;
                hash = (hash * 397) ^ (int)Revision;
                return hash;
            }
        }
    }

    public struct CoopShadowWeaponNetEntry : INetworkSerializable, IEquatable<CoopShadowWeaponNetEntry>
    {
        public byte WeaponIndex;
        public int Kills;
        public int Headshots;

        public static CoopShadowWeaponNetEntry FromDomain(byte weaponIndex, in CoopShadowWeaponMasteryCount src)
        {
            return new CoopShadowWeaponNetEntry
            {
                WeaponIndex = weaponIndex,
                Kills = src.Kills,
                Headshots = src.Headshots
            };
        }

        public CoopShadowWeaponMasteryCount ToDomain()
        {
            return new CoopShadowWeaponMasteryCount(Kills, Headshots);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref WeaponIndex);
            serializer.SerializeValue(ref Kills);
            serializer.SerializeValue(ref Headshots);
        }

        public bool Equals(CoopShadowWeaponNetEntry other)
        {
            return WeaponIndex == other.WeaponIndex
                && Kills == other.Kills
                && Headshots == other.Headshots;
        }

        public override bool Equals(object obj) => obj is CoopShadowWeaponNetEntry other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = WeaponIndex;
                hash = (hash * 397) ^ Kills;
                hash = (hash * 397) ^ Headshots;
                return hash;
            }
        }
    }

    public struct CoopPlayerShadowProgressNetSlot : INetworkSerializable, IEquatable<CoopPlayerShadowProgressNetSlot>
    {
        public byte PlayerSlot;
        public uint Sequence;
        public long EarnedXp;
        public int HighestWaveReached;
        public int RevivesCompleted;
        public byte ActiveWeaponMask;
        public CoopShadowWeaponNetEntry W0;
        public CoopShadowWeaponNetEntry W1;
        public CoopShadowWeaponNetEntry W2;
        public CoopShadowWeaponNetEntry W3;
        public CoopShadowWeaponNetEntry W4;
        public CoopShadowWeaponNetEntry W5;
        public CoopShadowWeaponNetEntry W6;
        public CoopShadowWeaponNetEntry W7;

        public CoopShadowWeaponNetEntry GetWeaponEntry(int index)
        {
            switch (index)
            {
                case 0: return W0;
                case 1: return W1;
                case 2: return W2;
                case 3: return W3;
                case 4: return W4;
                case 5: return W5;
                case 6: return W6;
                case 7: return W7;
                default: return default;
            }
        }

        public void SetWeaponEntry(int index, in CoopShadowWeaponNetEntry entry)
        {
            switch (index)
            {
                case 0: W0 = entry; break;
                case 1: W1 = entry; break;
                case 2: W2 = entry; break;
                case 3: W3 = entry; break;
                case 4: W4 = entry; break;
                case 5: W5 = entry; break;
                case 6: W6 = entry; break;
                case 7: W7 = entry; break;
            }
        }

        public static CoopPlayerShadowProgressNetSlot FromDomain(in CoopPlayerShadowProgressSnapshot src)
        {
            var net = new CoopPlayerShadowProgressNetSlot
            {
                PlayerSlot = src.PlayerSlot,
                Sequence = src.Sequence,
                EarnedXp = src.EarnedXp,
                HighestWaveReached = src.HighestWaveReached,
                RevivesCompleted = src.RevivesCompleted,
                ActiveWeaponMask = src.ActiveWeaponMask
            };

            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                if ((src.ActiveWeaponMask & (1 << i)) != 0)
                    net.SetWeaponEntry(i, CoopShadowWeaponNetEntry.FromDomain((byte)i, src.GetWeapon(i)));
            }

            return net;
        }

        public CoopPlayerShadowProgressSnapshot ToDomain()
        {
            var snap = new CoopPlayerShadowProgressSnapshot(
                PlayerSlot,
                Sequence,
                EarnedXp,
                HighestWaveReached,
                RevivesCompleted);

            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                if ((ActiveWeaponMask & (1 << i)) != 0)
                {
                    CoopShadowWeaponNetEntry entry = GetWeaponEntry(i);
                    int idx = entry.WeaponIndex < CoopSessionResilienceConstants.MaxTrackedWeapons
                        ? entry.WeaponIndex
                        : i;
                    snap.SetWeapon(idx, entry.ToDomain());
                }
            }

            return snap;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PlayerSlot);
            serializer.SerializeValue(ref Sequence);
            serializer.SerializeValue(ref EarnedXp);
            serializer.SerializeValue(ref HighestWaveReached);
            serializer.SerializeValue(ref RevivesCompleted);
            serializer.SerializeValue(ref ActiveWeaponMask);

            if ((ActiveWeaponMask & (1 << 0)) != 0) W0.NetworkSerialize(serializer);
            if ((ActiveWeaponMask & (1 << 1)) != 0) W1.NetworkSerialize(serializer);
            if ((ActiveWeaponMask & (1 << 2)) != 0) W2.NetworkSerialize(serializer);
            if ((ActiveWeaponMask & (1 << 3)) != 0) W3.NetworkSerialize(serializer);
            if ((ActiveWeaponMask & (1 << 4)) != 0) W4.NetworkSerialize(serializer);
            if ((ActiveWeaponMask & (1 << 5)) != 0) W5.NetworkSerialize(serializer);
            if ((ActiveWeaponMask & (1 << 6)) != 0) W6.NetworkSerialize(serializer);
            if ((ActiveWeaponMask & (1 << 7)) != 0) W7.NetworkSerialize(serializer);
        }

        public bool Equals(CoopPlayerShadowProgressNetSlot other)
        {
            if (PlayerSlot != other.PlayerSlot
                || Sequence != other.Sequence
                || EarnedXp != other.EarnedXp
                || HighestWaveReached != other.HighestWaveReached
                || RevivesCompleted != other.RevivesCompleted
                || ActiveWeaponMask != other.ActiveWeaponMask)
            {
                return false;
            }

            if ((ActiveWeaponMask & (1 << 0)) != 0 && !W0.Equals(other.W0)) return false;
            if ((ActiveWeaponMask & (1 << 1)) != 0 && !W1.Equals(other.W1)) return false;
            if ((ActiveWeaponMask & (1 << 2)) != 0 && !W2.Equals(other.W2)) return false;
            if ((ActiveWeaponMask & (1 << 3)) != 0 && !W3.Equals(other.W3)) return false;
            if ((ActiveWeaponMask & (1 << 4)) != 0 && !W4.Equals(other.W4)) return false;
            if ((ActiveWeaponMask & (1 << 5)) != 0 && !W5.Equals(other.W5)) return false;
            if ((ActiveWeaponMask & (1 << 6)) != 0 && !W6.Equals(other.W6)) return false;
            if ((ActiveWeaponMask & (1 << 7)) != 0 && !W7.Equals(other.W7)) return false;
            return true;
        }

        public override bool Equals(object obj) => obj is CoopPlayerShadowProgressNetSlot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot;
                hash = (hash * 397) ^ (int)Sequence;
                hash = (hash * 397) ^ EarnedXp.GetHashCode();
                hash = (hash * 397) ^ HighestWaveReached;
                hash = (hash * 397) ^ RevivesCompleted;
                hash = (hash * 397) ^ ActiveWeaponMask;
                if ((ActiveWeaponMask & (1 << 0)) != 0) hash = (hash * 397) ^ W0.GetHashCode();
                if ((ActiveWeaponMask & (1 << 1)) != 0) hash = (hash * 397) ^ W1.GetHashCode();
                if ((ActiveWeaponMask & (1 << 2)) != 0) hash = (hash * 397) ^ W2.GetHashCode();
                if ((ActiveWeaponMask & (1 << 3)) != 0) hash = (hash * 397) ^ W3.GetHashCode();
                if ((ActiveWeaponMask & (1 << 4)) != 0) hash = (hash * 397) ^ W4.GetHashCode();
                if ((ActiveWeaponMask & (1 << 5)) != 0) hash = (hash * 397) ^ W5.GetHashCode();
                if ((ActiveWeaponMask & (1 << 6)) != 0) hash = (hash * 397) ^ W6.GetHashCode();
                if ((ActiveWeaponMask & (1 << 7)) != 0) hash = (hash * 397) ^ W7.GetHashCode();
                return hash;
            }
        }
    }

    public struct CoopSquadShadowProgressNetState : INetworkSerializable, IEquatable<CoopSquadShadowProgressNetState>
    {
        public uint Revision;
        public byte SlotMask;
        public CoopPlayerShadowProgressNetSlot Slot1;
        public CoopPlayerShadowProgressNetSlot Slot2;
        public CoopPlayerShadowProgressNetSlot Slot3;
        public CoopPlayerShadowProgressNetSlot Slot4;

        public void SetSlot(int slot, in CoopPlayerShadowProgressNetSlot value)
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

        public bool TryGetSlot(int slot, out CoopPlayerShadowProgressSnapshot domainSlot)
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

            if ((SlotMask & (1 << 0)) != 0) Slot1.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 1)) != 0) Slot2.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 2)) != 0) Slot3.NetworkSerialize(serializer);
            if ((SlotMask & (1 << 3)) != 0) Slot4.NetworkSerialize(serializer);
        }

        public bool PayloadEquals(in CoopSquadShadowProgressNetState other)
        {
            if (SlotMask != other.SlotMask)
                return false;

            if ((SlotMask & (1 << 0)) != 0 && !Slot1.Equals(other.Slot1)) return false;
            if ((SlotMask & (1 << 1)) != 0 && !Slot2.Equals(other.Slot2)) return false;
            if ((SlotMask & (1 << 2)) != 0 && !Slot3.Equals(other.Slot3)) return false;
            if ((SlotMask & (1 << 3)) != 0 && !Slot4.Equals(other.Slot4)) return false;
            return true;
        }

        public bool Equals(CoopSquadShadowProgressNetState other)
        {
            return Revision == other.Revision && PayloadEquals(in other);
        }

        public override bool Equals(object obj) => obj is CoopSquadShadowProgressNetState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Revision;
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
    /// S029 Host-Authoritative Disconnect Resilience, Late-Join Hydration (Waves 1..3),
    /// 15s Shadow Progression Checkpoints, and Client Host-Drop MetaProfileStore Flush Controller.
    /// Zero steady-state Update() GC allocations.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopSessionResilienceController : NetworkBehaviour
#else
    public sealed class CoopSessionResilienceController : MonoBehaviour
#endif
    {
        public static CoopSessionResilienceController ActiveController { get; private set; }

        private static readonly List<CoopSessionResilienceController> SpawnedControllers = new List<CoopSessionResilienceController>(8);

        public static bool IsActiveHostDropModalVisible { get; private set; }
        public static CoopHostDropModalData ActiveHostDropModal { get; private set; }
        public static CoopHostDropFlushReceipt LastGlobalHostDropFlushReceipt { get; private set; }
        public static event Action<bool, CoopHostDropModalData> GlobalHostDropModalChanged;

        public static void DismissActiveHostDropModal()
        {
            if (!IsActiveHostDropModalVisible)
                return;

            IsActiveHostDropModalVisible = false;
            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                if (SpawnedControllers[i] != null)
                    SpawnedControllers[i].IsHostDropModalVisible = false;
            }
            if (ActiveController != null)
                ActiveController.IsHostDropModalVisible = false;

            GlobalHostDropModalChanged?.Invoke(false, ActiveHostDropModal);
        }

        public static void ResetGlobalHostDropModal()
        {
            IsActiveHostDropModalVisible = false;
            ActiveHostDropModal = default;
            LastGlobalHostDropFlushReceipt = default;
            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                if (SpawnedControllers[i] != null)
                    SpawnedControllers[i].IsHostDropModalVisible = false;
            }
            if (ActiveController != null)
                ActiveController.IsHostDropModalVisible = false;

            GlobalHostDropModalChanged?.Invoke(false, default);
        }

#if LS_HAS_NGO
        public readonly NetworkVariable<CoopSessionMatchNetState> SessionMatchState =
            new NetworkVariable<CoopSessionMatchNetState>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopSquadShadowProgressNetState> ShadowProgressState =
            new NetworkVariable<CoopSquadShadowProgressNetState>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Server);

        private bool _netVarsSubscribed;
        private NetworkManager _subscribedNm;
#endif

        private readonly CoopShadowProgressLedger _shadowLedger = new CoopShadowProgressLedger();
        private readonly Dictionary<ulong, int> _trackedClientSlots = new Dictionary<ulong, int>(4);
        private readonly HashSet<ulong> _handledDisconnectedClientIds = new HashSet<ulong>();

        private CoopZombieMatchController _boundMatchController;
        private CoopNetworkBootstrap _boundBootstrap;
        private CoopNetworkBootstrap _subscribedBootstrap;
        private WaveDirectorDomain _boundWaveDirector;
        private CoopEconomyEscrow _boundEscrow;
        private CoopSupplyBoxService _boundSupplyBox;
        private CoopStationNetworkState _boundStationState;
        private CoopReviveNetworkController _boundReviveController;
        private CoopEconomyNetworkAdapter _boundEconomyAdapter;
        private Func<ulong, int> _clientSlotResolver;
        private Func<int, CoopWeaponLoadout> _lateJoinLoadoutInitializer;

        private bool _isStandaloneBound;
        private bool _isStandaloneHost;
        private bool _wasClientSession;
        private int _cachedLocalSlot;

        private float _configuredCheckpointIntervalSeconds = CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds;
        private float _customCheckpointAccumSeconds;
        private uint _matchStateRevision;
        private uint _shadowProgressRevision;

        private string _profileDirectory;
        private SteamAccountId _localAccountId;
        private string _mapId = CoopSessionResilienceConstants.DefaultMapId;
        private bool _autoFlushOnWaveClear = true;
        private bool _hasConfiguredPersistence;
        private bool _hasConfiguredAccountId;
        private MetaProfileStore _profileStore;
        private int _lastClientAutoFlushedWave;
        private int _lastHostAutoFlushedWave;

        public CoopShadowProgressLedger ShadowLedger => _shadowLedger;
        public int LocalSlot => ResolveLocalSlot();
        public bool IsSessionBound => _boundMatchController != null || _isStandaloneBound;
        public CoopSessionMatchSyncSnapshot LatestMatchSyncSnapshot { get; private set; }

        public int ClientDropsHandledCount { get; private set; }
        public int WaveDirectorDisconnectScalesCount { get; private set; }
        public int LastWaveQueueTrimmedCount { get; private set; }
        public int SupplyBoxUnlocksOnDisconnectCount { get; private set; }
        public int ActiveRevivesCancelledOnDisconnectCount { get; private set; }
        public int LateJoinPlayersHydratedHostCount { get; private set; }
        public int LateJoinStateHydrationsCount { get; private set; }
        public int ShadowCheckpointsPublishedCount { get; private set; }
        public int ShadowCheckpointsReceivedCount { get; private set; }
        public int HostDropsHandledCount { get; private set; }
        public bool HasHydratedClientState { get; private set; }
        public bool HasFlushedCurrentSessionHostDrop { get; private set; }
        public CoopHostDropModalData LocalHostDropModal { get; private set; }
        public bool IsHostDropModalVisible { get; private set; }
        public CoopHostDropFlushReceipt LastHostDropFlushReceipt { get; private set; }
        public bool HasCommittedCurrentMatchOutcome { get; private set; }
        public MatchOutcomeCommitReceipt LastMatchOutcomeReceipt { get; private set; }
        public CoopMatchSummaryData LastMatchSummaryData { get; private set; }
        public string ConfiguredProfileDirectory => _profileDirectory;
        public MetaProfileStore ProfileStore => _profileStore;

        public event Action<CoopSessionMatchSyncSnapshot, bool> SessionMatchStateSynced;
        public event Action<int> ShadowCheckpointApplied;
        public event Action<CoopHostDropModalData, CoopHostDropFlushReceipt> HostDropHandled;
        public event Action<ulong, int> ClientDroppedHandled;
        public event Action<ulong, int> LateJoinPlayerHydrated;

#if LS_HAS_NGO
        public static CoopSessionResilienceController FindForNetworkManager(NetworkManager nm, bool preferOwner = true)
        {
            if (nm == null)
                return ActiveController;

            CoopSessionResilienceController fallback = null;
            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                CoopSessionResilienceController candidate = SpawnedControllers[i];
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

        public void BindMatchController(CoopZombieMatchController match, CoopNetworkBootstrap bootstrap = null)
        {
            _boundMatchController = match;
            _isStandaloneBound = false;
            _isStandaloneHost = false;

            if (match != null)
            {
                _boundWaveDirector = match.WaveDirector;
                _boundEscrow = match.Escrow;
                _boundSupplyBox = match.SupplyBox;
                _boundStationState = match.StationNetworkState;
                _boundReviveController = match.ReviveNetworkController;
                _boundEconomyAdapter = match.EconomyNetworkAdapter;
                _cachedLocalSlot = Mathf.Clamp(match.LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers);
            }

            CoopNetworkBootstrap resolvedBoot = bootstrap != null ? bootstrap : ResolveBootstrap();
            BindBootstrapSubscription(resolvedBoot);

            if (IsAuthoritativeHost())
            {
                _wasClientSession = false;
                CacheConnectedClientSlots();
                SyncSlotsFromEscrow();
                PublishSessionMatchState(force: true);
                PublishShadowProgress(force: true);
            }
#if LS_HAS_NGO
            else if (IsSpawned && !IsServer)
            {
                _wasClientSession = true;
                CacheLocalClientSlot();
                if (IsCanonicalClientHydrator() && !HasHydratedClientState)
                {
                    if (SessionMatchState.Value.Revision > 0u)
                        ApplySessionMatchState(SessionMatchState.Value, isInitialSync: true);
                    if (ShadowProgressState.Value.Revision > 0u)
                        ApplyShadowProgress(ShadowProgressState.Value, isInitialSync: true);
                }
            }
#endif
        }

        public void BindStandalone(
            CoopNetworkBootstrap bootstrap,
            WaveDirectorDomain waveDirector,
            CoopEconomyEscrow escrow,
            CoopSupplyBoxService supplyBox,
            bool isHost,
            Func<ulong, int> clientSlotResolver = null,
            CoopStationNetworkState stationState = null,
            CoopReviveNetworkController reviveController = null,
            CoopEconomyNetworkAdapter economyAdapter = null,
            Func<int, CoopWeaponLoadout> lateJoinLoadoutInitializer = null)
        {
            _boundMatchController = null;
            _boundWaveDirector = waveDirector;
            _boundEscrow = escrow;
            _boundSupplyBox = supplyBox;
            _boundStationState = stationState;
            _boundReviveController = reviveController;
            _boundEconomyAdapter = economyAdapter;
            _clientSlotResolver = clientSlotResolver;
            _lateJoinLoadoutInitializer = lateJoinLoadoutInitializer;
            _isStandaloneBound = true;
            _isStandaloneHost = isHost;
            _wasClientSession = !isHost;

            BindBootstrapSubscription(bootstrap != null ? bootstrap : ResolveBootstrap());

            if (IsAuthoritativeHost())
            {
                _cachedLocalSlot = 1;
                CacheConnectedClientSlots();
                SyncSlotsFromEscrow();
                PublishAllAuthoritativeState(force: true);
            }
            else
            {
                CacheLocalClientSlot();
#if LS_HAS_NGO
                if (IsSpawned && !IsServer && IsCanonicalClientHydrator())
                {
                    if (SessionMatchState.Value.Revision > 0u)
                        ApplySessionMatchState(SessionMatchState.Value, isInitialSync: true);
                    if (ShadowProgressState.Value.Revision > 0u)
                        ApplyShadowProgress(ShadowProgressState.Value, isInitialSync: true);
                }
#endif
            }
        }

        public void ConfigureLocalProfilePersistence(
            string profileDirectory,
            SteamAccountId accountId,
            string mapId = CoopSessionResilienceConstants.DefaultMapId,
            bool autoFlushOnWaveClear = true)
        {
            if (!string.IsNullOrWhiteSpace(profileDirectory))
                _profileDirectory = profileDirectory.Trim();

            if (accountId.IsValid)
            {
                _localAccountId = accountId;
                _hasConfiguredAccountId = true;
            }

            _mapId = string.IsNullOrWhiteSpace(mapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : mapId.Trim();
            _autoFlushOnWaveClear = autoFlushOnWaveClear;
            _hasConfiguredPersistence = true;

            if (!string.IsNullOrWhiteSpace(_profileDirectory))
                _profileStore = new MetaProfileStore(_profileDirectory);
        }

        public void ConfigureShadowCheckpointInterval(float intervalSeconds)
        {
            if (float.IsNaN(intervalSeconds) || float.IsInfinity(intervalSeconds) || intervalSeconds <= 0f)
            {
                _configuredCheckpointIntervalSeconds = CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds;
                _customCheckpointAccumSeconds = 0f;
                return;
            }

            _configuredCheckpointIntervalSeconds = intervalSeconds;
            _customCheckpointAccumSeconds = 0f;
        }

        public void ResetSession()
        {
            _shadowLedger.Reset();
            _trackedClientSlots.Clear();
            _handledDisconnectedClientIds.Clear();
            _customCheckpointAccumSeconds = 0f;
            _matchStateRevision = 0u;
            _shadowProgressRevision = 0u;
            _lastClientAutoFlushedWave = 0;
            _lastHostAutoFlushedWave = 0;
            HasHydratedClientState = false;
            HasFlushedCurrentSessionHostDrop = false;
            HasCommittedCurrentMatchOutcome = false;
            LocalHostDropModal = default;
            IsHostDropModalVisible = false;
            LastHostDropFlushReceipt = default;
            LastMatchOutcomeReceipt = default;
            LastMatchSummaryData = null;
            LatestMatchSyncSnapshot = default;
        }

        public void ResetMetrics()
        {
            ClientDropsHandledCount = 0;
            WaveDirectorDisconnectScalesCount = 0;
            LastWaveQueueTrimmedCount = 0;
            SupplyBoxUnlocksOnDisconnectCount = 0;
            ActiveRevivesCancelledOnDisconnectCount = 0;
            LateJoinPlayersHydratedHostCount = 0;
            LateJoinStateHydrationsCount = 0;
            ShadowCheckpointsPublishedCount = 0;
            ShadowCheckpointsReceivedCount = 0;
            HostDropsHandledCount = 0;
        }

        public void Unbind()
        {
            UnsubscribeBootstrapEvents();
            _boundMatchController = null;
            _boundBootstrap = null;
            _boundWaveDirector = null;
            _boundEscrow = null;
            _boundSupplyBox = null;
            _boundStationState = null;
            _boundReviveController = null;
            _boundEconomyAdapter = null;
            _clientSlotResolver = null;
            _lateJoinLoadoutInitializer = null;
            _isStandaloneBound = false;
            _isStandaloneHost = false;
            _trackedClientSlots.Clear();
            _handledDisconnectedClientIds.Clear();
        }

        public void RegisterSlot(int slot)
        {
            if (!IsValidSlot(slot))
                return;

            _shadowLedger.RegisterSlot(slot);
            if (IsAuthoritativeHost())
                PublishSessionMatchState(force: true);
        }

        public void UnregisterSlot(int slot)
        {
            if (!IsValidSlot(slot))
                return;

            _shadowLedger.UnregisterSlot(slot);
            if (IsAuthoritativeHost())
                PublishSessionMatchState(force: true);
        }

        public void RecordAuthoritativeKill(int slot, string weaponId, bool isHeadshot = false, bool isMelee = false)
        {
            if (!IsAuthoritativeHost() || !IsValidSlot(slot))
                return;

            _shadowLedger.RecordKill(slot, weaponId, isHeadshot, isMelee);
        }

        public void RecordAuthoritativeRevive(int reviverSlot)
        {
            if (!IsAuthoritativeHost() || !IsValidSlot(reviverSlot))
                return;

            _shadowLedger.RecordRevive(reviverSlot);
        }

        public void RecordAuthoritativeWaveCleared(int clearedWave)
        {
            if (!IsAuthoritativeHost() || clearedWave <= 0)
                return;

            SyncSlotsFromEscrow();
            if (!_shadowLedger.RecordWaveCleared(clearedWave))
                return;

            _customCheckpointAccumSeconds = 0f;
            PublishShadowProgress(force: true);
            PublishSessionMatchState(force: true);

            if (_autoFlushOnWaveClear && _hasConfiguredPersistence && clearedWave > _lastHostAutoFlushedWave)
            {
                int hostSlot = ResolveLocalSlot();
                CoopPlayerShadowProgressSnapshot hostSnap = _shadowLedger.CaptureSlotSnapshot(hostSlot);
                if (hostSnap.Sequence > 0u && _shadowLedger.ApplyAuthoritativeCheckpoint(in hostSnap))
                {
                    if (TryFlushShadowProgressToStore(out CoopHostDropFlushReceipt receipt))
                    {
                        _lastHostAutoFlushedWave = clearedWave;
                        LastHostDropFlushReceipt = receipt;
                    }
                }
            }
        }

        public void StepHostSimulation(float dt)
        {
            if (!IsAuthoritativeHost() || float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                return;

            SyncSlotsFromEscrow();

            bool checkpointReached = false;
            bool usingCustomInterval = !Mathf.Approximately(
                _configuredCheckpointIntervalSeconds,
                CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds);

            if (usingCustomInterval && _configuredCheckpointIntervalSeconds > 0f)
            {
                _customCheckpointAccumSeconds += dt;
                while (_customCheckpointAccumSeconds >= _configuredCheckpointIntervalSeconds)
                {
                    _customCheckpointAccumSeconds -= _configuredCheckpointIntervalSeconds;
                    if (_shadowLedger.TickCheckpointTimer(CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds))
                        checkpointReached = true;
                }
            }
            else
            {
                checkpointReached = _shadowLedger.TickCheckpointTimer(dt);
            }

            if (checkpointReached)
                PublishShadowProgress(force: true);

            PublishSessionMatchState(force: false);
        }

        public void HandleClientDropped(ulong clientId) => HandleClientDropped(clientId, knownSlotHint: 0);

        public void HandleClientDropped(ulong clientId, int knownSlotHint)
        {
            if (!IsAuthoritativeHost())
                return;

#if LS_HAS_NGO
            if (IsSpawned && IsServer)
            {
                CoopSessionResilienceController canonical = ResolveCanonicalServerController();
                if (canonical != null && canonical != this)
                {
                    canonical.HandleClientDropped(clientId, knownSlotHint);
                    return;
                }
            }

            NetworkManager nm = ResolveActiveNetworkManager();
            if (nm != null && clientId == NetworkManager.ServerClientId)
                return;
#endif
            if (!_handledDisconnectedClientIds.Add(clientId))
                return;

            using (CoopProfilerMarkers.ResilienceClientDrop.Auto())
            {
                int slot = 0;
                bool resolved = _trackedClientSlots.TryGetValue(clientId, out slot) && IsValidSlot(slot);
                _trackedClientSlots.Remove(clientId);
                if (!resolved && IsValidSlot(knownSlotHint))
                {
                    slot = knownSlotHint;
                    resolved = true;
                }
                if (!resolved && !TryResolveClientSlot(clientId, out slot))
                    slot = 0;

                ClientDropsHandledCount++;

                CoopSupplyBoxService supplyBox = ResolveSupplyBox();
                CoopStationNetworkState stationState = ResolveStationState();
                CoopReviveNetworkController revive = ResolveReviveController();
                CoopEconomyEscrow escrow = ResolveEscrow();
                CoopEconomyNetworkAdapter economyAdapter = ResolveEconomyAdapter();

                if (IsValidSlot(slot))
                {
                    var playerId = new MatchPlayerId(slot);

                    if (supplyBox != null && supplyBox.TryReleaseRollerLockOnDisconnect(playerId))
                    {
                        SupplyBoxUnlocksOnDisconnectCount++;
                        stationState?.NotifyDisconnectRollerUnlockedFromResilience();
                    }

                    if (revive != null && revive.HandleSlotDisconnected(slot, out bool cancelledActiveRevive))
                    {
                        if (cancelledActiveRevive)
                            ActiveRevivesCancelledOnDisconnectCount++;
                    }

                    if (escrow != null && escrow.HasPlayer(playerId))
                        escrow.UnregisterPlayer(playerId);

                    _shadowLedger.UnregisterSlot(slot);
                }

                WaveDirectorDomain waveDirector = ResolveWaveDirector();
                if (waveDirector != null)
                {
                    int remainingPlayers = ResolveRemainingConnectedPlayerCount(escrow);
                    if (waveDirector.TryOnPlayerDisconnected(remainingPlayers, out int trimmed))
                    {
                        WaveDirectorDisconnectScalesCount++;
                        LastWaveQueueTrimmedCount = trimmed;
                    }
                }

                PublishSessionMatchState(force: true);
                PublishShadowProgress(force: true);
                stationState?.PublishAuthoritativeState(force: true);
                economyAdapter?.PublishAuthoritativeLedgerSnapshot(force: true);
                revive?.PublishAuthoritativeState(force: true);

                ClientDroppedHandled?.Invoke(clientId, slot);
            }
        }

        public void HandleHostDroppedLocally() => HandleHostDroppedLocally(null);

        public void HandleHostDroppedLocally(string disconnectReason)
        {
            if (IsAuthoritativeHost() && !_wasClientSession)
                return;

            if (HasFlushedCurrentSessionHostDrop)
                return;

            HasFlushedCurrentSessionHostDrop = true;
            HostDropsHandledCount++;

            CoopHostDropFlushReceipt receipt = default;
            using (CoopProfilerMarkers.ResilienceHostDropFlush.Auto())
            {
                TryFlushShadowProgressToStore(out receipt);
            }

            CoopHostDropModalData modal = CoopHostDropModalData.FromReceipt(
                in receipt,
                CoopSessionResilienceConstants.DefaultHostDropModalTitle,
                CoopSessionResilienceConstants.DefaultHostDropModalMessage);

            LastHostDropFlushReceipt = receipt;
            LocalHostDropModal = modal;
            IsHostDropModalVisible = true;

            LastGlobalHostDropFlushReceipt = receipt;
            ActiveHostDropModal = modal;
            IsActiveHostDropModalVisible = true;

            GlobalHostDropModalChanged?.Invoke(true, modal);
            HostDropHandled?.Invoke(modal, receipt);

            _boundMatchController?.OnHostDroppedCleanTransition(in modal);
        }

        public void PublishAllAuthoritativeState(bool force = false)
        {
            if (!IsAuthoritativeHost())
                return;

            PublishSessionMatchState(force);
            PublishShadowProgress(force);
            ResolveStationState()?.PublishAuthoritativeState(force);
            ResolveEconomyAdapter()?.PublishAuthoritativeLedgerSnapshot(force);
            ResolveReviveController()?.PublishAuthoritativeState(force);
        }

        public void PublishSessionMatchState(bool force = false)
        {
            if (!IsAuthoritativeHost())
                return;

            using (CoopProfilerMarkers.ResilienceStatePublish.Auto())
            {
                WaveDirectorDomain waveDirector = ResolveWaveDirector();
                CoopEconomyEscrow escrow = ResolveEscrow();
                byte connectedMask = CaptureConnectedSlotMask(escrow);

                CoopSessionMatchSyncSnapshot domainCandidate = CoopSessionMatchSyncSnapshot.Capture(
                    waveDirector,
                    escrow,
                    connectedMask,
                    _matchStateRevision);

#if LS_HAS_NGO
                NetworkManager activeNm = ResolveActiveNetworkManager();
                if (activeNm == null || !activeNm.IsListening || !activeNm.IsServer)
                {
                    LatestMatchSyncSnapshot = domainCandidate;
                    return;
                }

                CoopSessionMatchNetState prev = SessionMatchState.Value;
                CoopSessionMatchNetState next = CoopSessionMatchNetState.FromDomain(in domainCandidate);

                if (!next.PayloadEquals(in prev) || (force && _matchStateRevision == 0u))
                    _matchStateRevision++;

                next.Revision = _matchStateRevision;
                LatestMatchSyncSnapshot = next.ToDomain();

                if (IsSpawned && IsServer)
                    SessionMatchState.Value = next;

                for (int i = 0; i < SpawnedControllers.Count; i++)
                {
                    CoopSessionResilienceController sibling = SpawnedControllers[i];
                    if (sibling == null || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != activeNm)
                        continue;

                    sibling._matchStateRevision = _matchStateRevision;
                    sibling.LatestMatchSyncSnapshot = LatestMatchSyncSnapshot;
                    sibling.SessionMatchState.Value = next;
                }
#else
                LatestMatchSyncSnapshot = domainCandidate;
#endif
            }
        }

        public void PublishShadowProgress(bool force = false)
        {
            if (!IsAuthoritativeHost())
                return;

            using (CoopProfilerMarkers.ResilienceStatePublish.Auto())
            {
#if LS_HAS_NGO
                NetworkManager activeNm = ResolveActiveNetworkManager();
                if (activeNm == null || !activeNm.IsListening || !activeNm.IsServer)
                    return;

                CoopEconomyEscrow escrow = ResolveEscrow();
                var next = new CoopSquadShadowProgressNetState();

                for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                {
                    CoopPlayerShadowProgressSnapshot snap = _shadowLedger.CaptureSlotSnapshot(slot);
                    bool activeInEscrow = escrow != null && escrow.HasPlayer(new MatchPlayerId(slot));
                    if (snap.Sequence == 0u && !activeInEscrow)
                        continue;

                    next.SetSlot(slot, CoopPlayerShadowProgressNetSlot.FromDomain(in snap));
                }

                CoopSquadShadowProgressNetState prev = ShadowProgressState.Value;
                bool payloadChanged = !next.PayloadEquals(in prev);
                if (!payloadChanged && !force)
                    return;

                if (payloadChanged || (force && _shadowProgressRevision == 0u) || force)
                    _shadowProgressRevision++;

                next.Revision = _shadowProgressRevision;
                ShadowCheckpointsPublishedCount++;

                if (IsSpawned && IsServer)
                    ShadowProgressState.Value = next;

                for (int i = 0; i < SpawnedControllers.Count; i++)
                {
                    CoopSessionResilienceController sibling = SpawnedControllers[i];
                    if (sibling == null || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != activeNm)
                        continue;

                    sibling._shadowProgressRevision = _shadowProgressRevision;
                    sibling.ShadowProgressState.Value = next;
                }
#endif
            }
        }

        private void Update()
        {
            if (!IsAuthoritativeHost())
                return;

#if LS_HAS_NGO
            if (IsSpawned && IsServer && NetworkManager != null)
            {
                CoopSessionResilienceController canonical = ResolveCanonicalServerController();
                if (canonical != null && canonical != this)
                    return;
            }
#endif
            if (_boundMatchController == null && _isStandaloneBound)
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
                _wasClientSession = false;
                _cachedLocalSlot = 1;

                if (_subscribedNm == null && NetworkManager != null)
                {
                    _subscribedNm = NetworkManager;
                    _subscribedNm.OnClientConnectedCallback += HandleServerClientConnected;
                    _subscribedNm.OnClientDisconnectCallback += HandleServerClientDisconnected;
                }

                CopyBindingsFromSiblingServerIfNeeded();
                AutoBindMatchControllerIfNeeded();
                if (_boundBootstrap == null)
                    BindBootstrapSubscription(ResolveBootstrap());

                CacheConnectedClientSlots();
                SyncSlotsFromEscrow();

                if (_boundMatchController != null && IsOwner)
                    _boundMatchController.BindSessionResilienceController(this);
                else if (_boundEscrow != null || _boundWaveDirector != null)
                    PublishAllAuthoritativeState(force: true);
                else
                    CopyPublishedNetVarsFromSiblingServerIfPresent();
            }
            else
            {
                _wasClientSession = true;
                CacheLocalClientSlot();
                SubscribeNetVarCallbacks();
                CopyBindingsFromSiblingClientIfNeeded();
                AutoBindMatchControllerIfNeeded();
                if (_boundBootstrap == null)
                    BindBootstrapSubscription(ResolveBootstrap());

                if (IsCanonicalClientHydrator())
                {
                    if (_boundMatchController != null)
                        _boundMatchController.BindSessionResilienceController(this);
                    if (SessionMatchState.Value.Revision > 0u)
                        ApplySessionMatchState(SessionMatchState.Value, isInitialSync: true);
                    if (ShadowProgressState.Value.Revision > 0u)
                        ApplyShadowProgress(ShadowProgressState.Value, isInitialSync: true);
                }
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_wasClientSession &&
                !HasFlushedCurrentSessionHostDrop &&
                _boundBootstrap != null &&
                _boundBootstrap.WasUnexpectedHostDrop)
            {
                HandleHostDroppedLocally(_boundBootstrap.LastDisconnectReason);
            }

            CleanupSpawnedState(keepBootstrapSubscription: true);
        }
#endif

        private void OnDisable()
        {
            UnsubscribeNgoCallbacksOnly();
            if (ActiveController == this)
                ActiveController = null;
        }

#if LS_HAS_NGO
        public override void OnDestroy()
        {
            CleanupSpawnedState(keepBootstrapSubscription: false);
            ClearAllEvents();
            Unbind();
            base.OnDestroy();
        }
#else
        private void OnDestroy()
        {
            CleanupSpawnedState(keepBootstrapSubscription: false);
            ClearAllEvents();
            Unbind();
        }
#endif

        private void CleanupSpawnedState(bool keepBootstrapSubscription)
        {
            SpawnedControllers.Remove(this);
            UnsubscribeNgoCallbacksOnly();
            if (!keepBootstrapSubscription)
                UnsubscribeBootstrapEvents();
            _trackedClientSlots.Clear();
            if (ActiveController == this)
                ActiveController = null;
        }

        private void UnsubscribeNgoCallbacksOnly()
        {
#if LS_HAS_NGO
            if (_netVarsSubscribed)
            {
                SessionMatchState.OnValueChanged -= HandleSessionMatchStateChanged;
                ShadowProgressState.OnValueChanged -= HandleShadowProgressStateChanged;
                _netVarsSubscribed = false;
            }

            if (_subscribedNm != null)
            {
                _subscribedNm.OnClientConnectedCallback -= HandleServerClientConnected;
                _subscribedNm.OnClientDisconnectCallback -= HandleServerClientDisconnected;
                _subscribedNm = null;
            }
#endif
        }

        private void ClearAllEvents()
        {
            SessionMatchStateSynced = null;
            ShadowCheckpointApplied = null;
            HostDropHandled = null;
            ClientDroppedHandled = null;
            LateJoinPlayerHydrated = null;
        }

        private void BindBootstrapSubscription(CoopNetworkBootstrap bootstrap)
        {
            if (ReferenceEquals(_subscribedBootstrap, bootstrap))
            {
                _boundBootstrap = bootstrap;
                return;
            }

            UnsubscribeBootstrapEvents();
            _boundBootstrap = bootstrap;
            if (_boundBootstrap != null)
            {
                _subscribedBootstrap = _boundBootstrap;
                _subscribedBootstrap.HostDroppedLocally += HandleBootstrapHostDroppedLocally;
                _subscribedBootstrap.ClientApprovedAndAssignedSlot += HandleBootstrapClientApproved;
            }
        }

        private void UnsubscribeBootstrapEvents()
        {
            if (_subscribedBootstrap != null)
            {
                _subscribedBootstrap.HostDroppedLocally -= HandleBootstrapHostDroppedLocally;
                _subscribedBootstrap.ClientApprovedAndAssignedSlot -= HandleBootstrapClientApproved;
                _subscribedBootstrap = null;
            }
        }

        private void HandleBootstrapHostDroppedLocally(string reason)
        {
            HandleHostDroppedLocally(reason);
        }

        private void HandleBootstrapClientApproved(ulong clientId, int slot)
        {
            if (!IsAuthoritativeHost() || !IsValidSlot(slot))
                return;

            _handledDisconnectedClientIds.Remove(clientId);
            _trackedClientSlots[clientId] = slot;
        }

#if LS_HAS_NGO
        private void SubscribeNetVarCallbacks()
        {
            if (_netVarsSubscribed)
                return;

            SessionMatchState.OnValueChanged += HandleSessionMatchStateChanged;
            ShadowProgressState.OnValueChanged += HandleShadowProgressStateChanged;
            _netVarsSubscribed = true;
        }

        private void HandleSessionMatchStateChanged(CoopSessionMatchNetState previous, CoopSessionMatchNetState current)
        {
            if (!IsCanonicalClientHydrator())
                return;

            ApplySessionMatchState(current, isInitialSync: !HasHydratedClientState);
        }

        private void HandleShadowProgressStateChanged(CoopSquadShadowProgressNetState previous, CoopSquadShadowProgressNetState current)
        {
            if (!IsCanonicalClientHydrator())
                return;

            ApplyShadowProgress(current, isInitialSync: false);
        }

        private void ApplySessionMatchState(in CoopSessionMatchNetState netState, bool isInitialSync)
        {
            if (netState.Revision == 0u)
                return;

            using (CoopProfilerMarkers.ResilienceStateApply.Auto())
            {
                CoopSessionMatchSyncSnapshot snap = netState.ToDomain();
                LatestMatchSyncSnapshot = snap;
                HasHydratedClientState = true;
                LateJoinStateHydrationsCount++;

                CoopEconomyEscrow escrow = ResolveEscrow();
                if (escrow != null)
                {
                    escrow.SetAuthoritativePowerGridOnline(snap.PowerGridOnline);
                    escrow.ApplyAuthoritativeUnlockedZonesMask(snap.UnlockedZoneMask);
                }

                SessionMatchStateSynced?.Invoke(snap, isInitialSync);
            }
        }

        private void ApplyShadowProgress(in CoopSquadShadowProgressNetState netState, bool isInitialSync)
        {
            if (netState.Revision == 0u)
                return;

            using (CoopProfilerMarkers.ResilienceStateApply.Auto())
            {
                int localSlot = ResolveLocalSlot();
                if (!IsValidSlot(localSlot))
                    return;

                if (!netState.TryGetSlot(localSlot, out CoopPlayerShadowProgressSnapshot snapshot))
                    return;

                if (!_shadowLedger.ApplyAuthoritativeCheckpoint(in snapshot))
                    return;

                ShadowCheckpointsReceivedCount++;
                ShadowCheckpointApplied?.Invoke(localSlot);

                if (_autoFlushOnWaveClear &&
                    _hasConfiguredPersistence &&
                    snapshot.HighestWaveReached > _lastClientAutoFlushedWave)
                {
                    if (TryFlushShadowProgressToStore(out CoopHostDropFlushReceipt waveReceipt))
                    {
                        _lastClientAutoFlushedWave = snapshot.HighestWaveReached;
                        LastHostDropFlushReceipt = waveReceipt;
                    }
                }
            }
        }

        private void HandleServerClientConnected(ulong clientId)
        {
            if (!IsSpawned || !IsServer)
                return;

            CoopSessionResilienceController canonical = ResolveCanonicalServerController();
            if (canonical != null && canonical != this)
                return;

            if (NetworkManager != null && clientId == NetworkManager.ServerClientId)
            {
                _trackedClientSlots[clientId] = 1;
                _shadowLedger.RegisterSlot(1);
                return;
            }

            _handledDisconnectedClientIds.Remove(clientId);

            if (!TryResolveClientSlot(clientId, out int slot) || !IsValidSlot(slot))
                return;

            _trackedClientSlots[clientId] = slot;

            CoopEconomyEscrow escrow = ResolveEscrow();
            WaveDirectorDomain waveDirector = ResolveWaveDirector();
            CoopReviveNetworkController revive = ResolveReviveController();
            CoopStationNetworkState stationState = ResolveStationState();
            CoopEconomyNetworkAdapter economyAdapter = ResolveEconomyAdapter();

            var playerId = new MatchPlayerId(slot);
            if (escrow != null && !escrow.HasPlayer(playerId))
                escrow.RegisterPlayer(playerId, startingSp: 500, isSoloMatch: false);

            if (_lateJoinLoadoutInitializer != null)
                _lateJoinLoadoutInitializer(slot);
            else if (_boundMatchController != null)
                _boundMatchController.GetAuthoritativeLoadoutForSlot(slot);

            revive?.RegisterSlot(slot);
            _shadowLedger.RegisterSlot(slot);

            if (waveDirector != null)
            {
                int totalPlayers = ResolveConnectedPlayerCount(escrow);
                waveDirector.OnPlayerConnected(totalPlayers);

                if (waveDirector.CurrentWave >= 1 && waveDirector.CurrentWave <= CoopConnectionApprovalCodec.MaxLateJoinWave)
                {
                    LateJoinPlayersHydratedHostCount++;
                    LateJoinPlayerHydrated?.Invoke(clientId, slot);
                }
            }

            PublishSessionMatchState(force: true);
            PublishShadowProgress(force: true);
            stationState?.PublishAuthoritativeState(force: true);
            economyAdapter?.PublishAuthoritativeLedgerSnapshot(force: true);
            revive?.PublishAuthoritativeState(force: true);
        }

        private void HandleServerClientDisconnected(ulong clientId)
        {
            if (!IsSpawned || !IsServer)
                return;

            CoopSessionResilienceController canonical = ResolveCanonicalServerController();
            if (canonical != null && canonical != this)
                return;

            HandleClientDropped(clientId);
        }
#endif

        public bool CommitFinalMatchOutcome(
            bool isVictoryExfil,
            int waveReached,
            float exfilDurationSeconds,
            out MatchOutcomeCommitReceipt receipt,
            out CoopMatchSummaryData summaryData)
        {
            if (HasCommittedCurrentMatchOutcome)
            {
                receipt = LastMatchOutcomeReceipt;
                summaryData = LastMatchSummaryData;
                return false;
            }

            receipt = default;
            summaryData = null;

            try
            {
                EnsurePersistenceStoreConfigured();
                if (IsAuthoritativeHost())
                {
                    SyncSlotsFromEscrow();
                    int localSlot = ResolveLocalSlot();
                    CoopPlayerShadowProgressSnapshot hostSnap = _shadowLedger.CaptureSlotSnapshot(localSlot);
                    if (hostSnap.Sequence > 0u)
                        _shadowLedger.ApplyAuthoritativeCheckpoint(in hostSnap);
                }

                _shadowLedger.CommitMatchOutcomeToStore(
                    _profileStore,
                    _localAccountId,
                    _mapId,
                    isVictoryExfil,
                    waveReached,
                    exfilDurationSeconds,
                    out receipt,
                    out int totalKills,
                    out int totalHeadshots,
                    out _,
                    out IReadOnlyDictionary<string, int> weaponKills,
                    out IReadOnlyDictionary<string, int> weaponHeadshots);

                var masteryLines = new List<string>(weaponKills.Count);
                foreach (var kv in weaponKills)
                {
                    if (kv.Value <= 0)
                        continue;
                    weaponHeadshots.TryGetValue(kv.Key, out int hs);
                    masteryLines.Add($"{kv.Key}: {kv.Value} kills ({hs} HS)");
                }
                masteryLines.Sort(StringComparer.Ordinal);

                summaryData = new CoopMatchSummaryData
                {
                    IsVictory = isVictoryExfil,
                    WaveReached = Math.Max(1, waveReached),
                    TotalKills = totalKills,
                    TotalHeadshots = totalHeadshots,
                    ExfilDurationSeconds = receipt.ExfilDurationSeconds,
                    BaseXp = receipt.BaseXp,
                    BonusXp = receipt.BonusXp,
                    TotalEarnedXp = receipt.FinalXp,
                    AccountTotalXp = receipt.AccountXpAfter,
                    AccountLevel = receipt.AccountLevelAfter,
                    IsNewFastestExfil = receipt.NewFastestExfilRecord,
                    ExfilBadgeId = receipt.ExfilBadgeId,
                    WeaponMasteryLines = masteryLines.ToArray()
                };

                HasCommittedCurrentMatchOutcome = true;
                LastMatchOutcomeReceipt = receipt;
                LastMatchSummaryData = summaryData;
                return true;
            }
            catch (IOException ex)
            {
                Debug.LogWarning($"[CoopSessionResilience] Failed to commit match outcome to MetaProfileStore: {ex.Message}");
                return false;
            }
        }

        private bool TryFlushShadowProgressToStore(out CoopHostDropFlushReceipt receipt)
        {
            receipt = default;
            try
            {
                EnsurePersistenceStoreConfigured();
                return _shadowLedger.FlushPendingToStore(_profileStore, _localAccountId, _mapId, out receipt);
            }
            catch (IOException ex)
            {
                Debug.LogWarning($"[CoopSessionResilience] Failed to flush shadow progress to MetaProfileStore: {ex.Message}");
                return false;
            }
        }

        private void EnsurePersistenceStoreConfigured()
        {
            if (string.IsNullOrWhiteSpace(_profileDirectory))
                _profileDirectory = Path.Combine(Application.persistentDataPath, "CoopZombies", "Profiles");

            if (_profileStore == null)
                _profileStore = new MetaProfileStore(_profileDirectory);

            if (!_hasConfiguredAccountId || !_localAccountId.IsValid)
            {
                int slot = Mathf.Max(1, ResolveLocalSlot());
                _localAccountId = new SteamAccountId(76561198000000001UL + (ulong)slot);
                _hasConfiguredAccountId = true;
            }

            if (string.IsNullOrWhiteSpace(_mapId))
                _mapId = CoopSessionResilienceConstants.DefaultMapId;
        }

        private void SyncSlotsFromEscrow()
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow == null)
                return;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if (escrow.HasPlayer(new MatchPlayerId(slot)))
                    _shadowLedger.RegisterSlot(slot);
            }
        }

        private byte CaptureConnectedSlotMask(CoopEconomyEscrow escrow)
        {
            byte mask = 0;
            if (escrow != null)
            {
                for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                {
                    if (escrow.HasPlayer(new MatchPlayerId(slot)))
                        mask |= (byte)(1 << (slot - 1));
                }
            }

            if (IsAuthoritativeHost())
                mask |= 1 << 0;

            foreach (KeyValuePair<ulong, int> kvp in _trackedClientSlots)
            {
                if (IsValidSlot(kvp.Value))
                    mask |= (byte)(1 << (kvp.Value - 1));
            }

            return mask;
        }

        private int ResolveConnectedPlayerCount(CoopEconomyEscrow escrow)
        {
            int count = 0;
            if (escrow != null)
            {
                for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                {
                    if (escrow.HasPlayer(new MatchPlayerId(slot)))
                        count++;
                }
            }

            int trackedCount = 1 + CountTrackedNonHostClients();
            int best = count > trackedCount ? count : trackedCount;
            return Mathf.Clamp(best, 1, CoopSnapshotCodec.MaxPlayers);
        }

        private int ResolveRemainingConnectedPlayerCount(CoopEconomyEscrow escrow)
        {
            if (escrow != null)
            {
                int count = 0;
                for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                {
                    if (escrow.HasPlayer(new MatchPlayerId(slot)))
                        count++;
                }
                return Mathf.Clamp(count, 1, CoopSnapshotCodec.MaxPlayers);
            }

            return Mathf.Clamp(1 + CountTrackedNonHostClients(), 1, CoopSnapshotCodec.MaxPlayers);
        }

        private int CountTrackedNonHostClients()
        {
            int count = 0;
            foreach (KeyValuePair<ulong, int> kvp in _trackedClientSlots)
            {
#if LS_HAS_NGO
                if (NetworkManager != null && kvp.Key == NetworkManager.ServerClientId)
                    continue;
#endif
                if (kvp.Value > 1)
                    count++;
            }
            return count;
        }

        private void CacheConnectedClientSlots()
        {
#if LS_HAS_NGO
            NetworkManager activeNm = ResolveActiveNetworkManager();
            if (activeNm == null || !activeNm.IsServer)
                return;

            CoopSessionResilienceController canonical = ResolveCanonicalServerController();
            Dictionary<ulong, int> targetCache = canonical != null ? canonical._trackedClientSlots : _trackedClientSlots;

            IReadOnlyList<ulong> connectedIds = activeNm.ConnectedClientsIds;
            if (connectedIds == null)
                return;

            for (int i = 0; i < connectedIds.Count; i++)
            {
                ulong cid = connectedIds[i];
                if (TryResolveClientSlot(cid, out int resolvedSlot) && IsValidSlot(resolvedSlot))
                {
                    targetCache[cid] = resolvedSlot;
                    _shadowLedger.RegisterSlot(resolvedSlot);
                }
            }
#endif
        }

        private void CacheLocalClientSlot()
        {
            int resolved = ResolveLocalSlotUncached();
            if (IsValidSlot(resolved))
                _cachedLocalSlot = resolved;
        }

        private int ResolveLocalSlot()
        {
            int resolved = ResolveLocalSlotUncached();
            if (IsValidSlot(resolved))
            {
                _cachedLocalSlot = resolved;
                return resolved;
            }

            return IsValidSlot(_cachedLocalSlot) ? _cachedLocalSlot : 1;
        }

        private int ResolveLocalSlotUncached()
        {
            if (_boundMatchController != null)
            {
                if (_boundMatchController.Transport != null && _boundMatchController.Transport.LocalPlayerSlot > 0)
                    return Mathf.Clamp(_boundMatchController.Transport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
                return Mathf.Clamp(_boundMatchController.LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers);
            }

#if LS_HAS_NGO
            NetworkManager nm = ResolveActiveNetworkManager();
            if (nm != null && nm.IsListening)
            {
                if (nm.IsServer || nm.LocalClientId == NetworkManager.ServerClientId)
                    return 1;

                if (_clientSlotResolver != null)
                {
                    int custom = _clientSlotResolver(nm.LocalClientId);
                    if (IsValidSlot(custom))
                        return custom;
                }

                CoopNetworkBootstrap boot = ResolveBootstrap();
                if (boot != null && boot.ActiveTransport != null && boot.ActiveTransport.LocalPlayerSlot > 0)
                    return Mathf.Clamp(boot.ActiveTransport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);

                if (nm.LocalClientId > 0UL)
                    return (int)(((nm.LocalClientId - 1UL) % 3UL) + 2UL);
            }
#endif
            if (_isStandaloneBound && _isStandaloneHost)
                return 1;

            return 0;
        }

        private bool TryResolveClientSlot(ulong clientId, out int slot)
        {
            if (_clientSlotResolver != null)
            {
                int custom = _clientSlotResolver(clientId);
                if (IsValidSlot(custom))
                {
                    slot = custom;
                    return true;
                }
            }

#if LS_HAS_NGO
            if (NetworkManager != null && clientId == NetworkManager.ServerClientId)
            {
                slot = 1;
                return true;
            }
#endif

            if (_boundMatchController != null && _boundMatchController.Transport != null &&
                _boundMatchController.Transport.TryGetAssignedSlot(clientId, out int transportSlot) &&
                IsValidSlot(transportSlot))
            {
                slot = transportSlot;
                return true;
            }

            CoopNetworkBootstrap boot = ResolveBootstrap();
            if (boot != null && boot.TryGetAssignedSlot(clientId, out int bootSlot) && IsValidSlot(bootSlot))
            {
                slot = bootSlot;
                return true;
            }

#if LS_HAS_NGO
            if (NetworkManager != null && clientId != NetworkManager.ServerClientId)
            {
                slot = (int)(((clientId - 1UL) % 3UL) + 2UL);
                return true;
            }
#endif
            slot = 0;
            return false;
        }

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
            return false;
        }

        private WaveDirectorDomain ResolveWaveDirector() =>
            _boundWaveDirector != null ? _boundWaveDirector : (_boundMatchController != null ? _boundMatchController.WaveDirector : null);

        private CoopEconomyEscrow ResolveEscrow() =>
            _boundEscrow != null ? _boundEscrow : (_boundMatchController != null ? _boundMatchController.Escrow : null);

        private CoopSupplyBoxService ResolveSupplyBox() =>
            _boundSupplyBox != null ? _boundSupplyBox : (_boundMatchController != null ? _boundMatchController.SupplyBox : null);

        private CoopStationNetworkState ResolveStationState()
        {
            if (_boundStationState != null)
                return _boundStationState;
            if (_boundMatchController != null && _boundMatchController.StationNetworkState != null)
                return _boundMatchController.StationNetworkState;
#if LS_HAS_NGO
            NetworkManager nm = ResolveActiveNetworkManager();
            if (nm != null)
                return CoopStationNetworkState.FindForNetworkManager(nm, preferOwner: true);
#endif
            return CoopStationNetworkState.ActiveState;
        }

        private CoopReviveNetworkController ResolveReviveController()
        {
            if (_boundReviveController != null)
                return _boundReviveController;
            if (_boundMatchController != null && _boundMatchController.ReviveNetworkController != null)
                return _boundMatchController.ReviveNetworkController;
#if LS_HAS_NGO
            NetworkManager nm = ResolveActiveNetworkManager();
            if (nm != null)
                return CoopReviveNetworkController.FindForNetworkManager(nm, preferOwner: true);
#endif
            return CoopReviveNetworkController.ActiveController;
        }

        private CoopEconomyNetworkAdapter ResolveEconomyAdapter()
        {
            if (_boundEconomyAdapter != null)
                return _boundEconomyAdapter;
            if (_boundMatchController != null && _boundMatchController.EconomyNetworkAdapter != null)
                return _boundMatchController.EconomyNetworkAdapter;
#if LS_HAS_NGO
            NetworkManager nm = ResolveActiveNetworkManager();
            if (nm != null)
                return CoopEconomyNetworkAdapter.FindAdapterForNetworkManager(nm, preferOwner: true);
#endif
            return CoopEconomyNetworkAdapter.ActiveAdapter;
        }

        private CoopNetworkBootstrap ResolveBootstrap()
        {
            if (_boundBootstrap != null)
                return _boundBootstrap;
#if LS_HAS_NGO
            return FindBootstrapForNetworkManager(ResolveActiveNetworkManager());
#else
            return CoopNetworkBootstrap.Instance;
#endif
        }

#if LS_HAS_NGO
        private NetworkManager ResolveActiveNetworkManager() =>
            NetworkManager != null ? NetworkManager : NetworkManager.Singleton;

        private CoopSessionResilienceController ResolveCanonicalServerController()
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
            CoopSessionResilienceController canonical = FindForNetworkManager(NetworkManager, preferOwner: true);
            return canonical == null || canonical == this;
        }

        private void CopyBindingsFromSiblingServerIfNeeded()
        {
            if (NetworkManager == null || _boundEscrow != null || _boundMatchController != null || _isStandaloneBound)
                return;

            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                CoopSessionResilienceController sibling = SpawnedControllers[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;
                if (sibling._boundMatchController == null && sibling._boundEscrow == null && sibling._boundWaveDirector == null)
                    continue;

                _boundMatchController = sibling._boundMatchController;
                _boundWaveDirector = sibling._boundWaveDirector;
                _boundEscrow = sibling._boundEscrow;
                _boundSupplyBox = sibling._boundSupplyBox;
                _boundStationState = sibling._boundStationState;
                _boundReviveController = sibling._boundReviveController;
                _boundEconomyAdapter = sibling._boundEconomyAdapter;
                _clientSlotResolver = sibling._clientSlotResolver;
                _lateJoinLoadoutInitializer = sibling._lateJoinLoadoutInitializer;
                _isStandaloneBound = sibling._isStandaloneBound;
                _isStandaloneHost = sibling._isStandaloneHost;
                _configuredCheckpointIntervalSeconds = sibling._configuredCheckpointIntervalSeconds;
                if (sibling._boundBootstrap != null)
                    BindBootstrapSubscription(sibling._boundBootstrap);
                return;
            }
        }

        private void CopyBindingsFromSiblingClientIfNeeded()
        {
            if (NetworkManager == null || _boundEscrow != null || _boundMatchController != null || _isStandaloneBound)
                return;

            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                CoopSessionResilienceController sibling = SpawnedControllers[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;
                if (sibling._boundMatchController == null && sibling._boundEscrow == null && sibling._boundWaveDirector == null)
                    continue;

                _boundMatchController = sibling._boundMatchController;
                _boundWaveDirector = sibling._boundWaveDirector;
                _boundEscrow = sibling._boundEscrow;
                _boundSupplyBox = sibling._boundSupplyBox;
                _boundStationState = sibling._boundStationState;
                _boundReviveController = sibling._boundReviveController;
                _boundEconomyAdapter = sibling._boundEconomyAdapter;
                _clientSlotResolver = sibling._clientSlotResolver;
                _isStandaloneBound = sibling._isStandaloneBound;
                _isStandaloneHost = sibling._isStandaloneHost;
                if (sibling._boundBootstrap != null)
                    BindBootstrapSubscription(sibling._boundBootstrap);
                return;
            }
        }

        private void CopyPublishedNetVarsFromSiblingServerIfPresent()
        {
            if (NetworkManager == null)
                return;

            for (int i = 0; i < SpawnedControllers.Count; i++)
            {
                CoopSessionResilienceController sibling = SpawnedControllers[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;
                if (sibling.SessionMatchState.Value.Revision == 0u && sibling.ShadowProgressState.Value.Revision == 0u)
                    continue;

                _matchStateRevision = sibling._matchStateRevision;
                _shadowProgressRevision = sibling._shadowProgressRevision;
                LatestMatchSyncSnapshot = sibling.LatestMatchSyncSnapshot;
                SessionMatchState.Value = sibling.SessionMatchState.Value;
                ShadowProgressState.Value = sibling.ShadowProgressState.Value;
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
            _boundWaveDirector = match.WaveDirector;
            _boundEscrow = match.Escrow;
            _boundSupplyBox = match.SupplyBox;
            _boundStationState = match.StationNetworkState;
            _boundReviveController = match.ReviveNetworkController;
            _boundEconomyAdapter = match.EconomyNetworkAdapter;
            match.BindSessionResilienceController(this);
        }

        private static CoopNetworkBootstrap FindBootstrapForNetworkManager(NetworkManager nm)
        {
            if (nm == null)
                return CoopNetworkBootstrap.Instance;

            if (CoopNetworkBootstrap.Instance != null && CoopNetworkBootstrap.Instance.NetworkManager == nm)
                return CoopNetworkBootstrap.Instance;

            CoopNetworkBootstrap direct = nm.GetComponent<CoopNetworkBootstrap>();
            if (direct != null)
                return direct;

            CoopNetworkBootstrap[] all = FindObjectsByType<CoopNetworkBootstrap>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null && all[i].NetworkManager == nm)
                    return all[i];
            }
            return CoopNetworkBootstrap.Instance;
        }
#endif

        private static bool IsValidSlot(int slot) => slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers;
    }
}
