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
    public struct CoopBarricadeNetState : INetworkSerializable, IEquatable<CoopBarricadeNetState>
    {
        public ulong PackedPlankNibbles;
        public ushort RegisteredMask;
        public uint Revision;

        public static CoopBarricadeNetState FromDomain(in CoopBarricadeStateSnapshot src)
        {
            return new CoopBarricadeNetState
            {
                PackedPlankNibbles = src.PackedPlankNibbles,
                RegisteredMask = src.RegisteredMask,
                Revision = src.Revision
            };
        }

        public CoopBarricadeStateSnapshot ToDomain()
        {
            return new CoopBarricadeStateSnapshot(PackedPlankNibbles, RegisteredMask, Revision);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PackedPlankNibbles);
            serializer.SerializeValue(ref RegisteredMask);
            serializer.SerializeValue(ref Revision);
        }

        public bool Equals(CoopBarricadeNetState other)
        {
            return PackedPlankNibbles == other.PackedPlankNibbles
                && RegisteredMask == other.RegisteredMask
                && Revision == other.Revision;
        }

        public override bool Equals(object obj) => obj is CoopBarricadeNetState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PackedPlankNibbles.GetHashCode();
                hash = (hash * 397) ^ RegisteredMask;
                hash = (hash * 397) ^ (int)Revision;
                return hash;
            }
        }
    }

    public struct CoopSupplyBoxNetState : INetworkSerializable, IEquatable<CoopSupplyBoxNetState>
    {
        public byte State;
        public byte ActiveAnchorIndex;
        public byte LockedRollerSlot;
        public byte PendingWeaponIndex;
        public ushort StateRemainingCentiseconds;
        public byte UsesAtCurrentAnchor;
        public byte LastTransition;
        public uint Revision;

        public static CoopSupplyBoxNetState FromDomain(in CoopSupplyBoxReplicatedState src)
        {
            return new CoopSupplyBoxNetState
            {
                State = (byte)src.State,
                ActiveAnchorIndex = src.ActiveAnchorIndex,
                LockedRollerSlot = src.LockedRollerSlot,
                PendingWeaponIndex = src.PendingWeaponIndex,
                StateRemainingCentiseconds = src.StateRemainingCentiseconds,
                UsesAtCurrentAnchor = src.UsesAtCurrentAnchor,
                LastTransition = (byte)src.LastTransition,
                Revision = src.Revision
            };
        }

        public CoopSupplyBoxReplicatedState ToDomain()
        {
            SupplyBoxState state = State <= (byte)SupplyBoxState.Relocating
                ? (SupplyBoxState)State
                : SupplyBoxState.Idle;
            SupplyBoxTransitionEvent transition = LastTransition <= (byte)SupplyBoxTransitionEvent.RollerDisconnectedUnlock
                ? (SupplyBoxTransitionEvent)LastTransition
                : SupplyBoxTransitionEvent.None;

            return new CoopSupplyBoxReplicatedState(
                state,
                ActiveAnchorIndex,
                LockedRollerSlot,
                PendingWeaponIndex,
                StateRemainingCentiseconds,
                UsesAtCurrentAnchor,
                transition,
                Revision);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref State);
            serializer.SerializeValue(ref ActiveAnchorIndex);
            serializer.SerializeValue(ref LockedRollerSlot);
            serializer.SerializeValue(ref PendingWeaponIndex);
            serializer.SerializeValue(ref StateRemainingCentiseconds);
            serializer.SerializeValue(ref UsesAtCurrentAnchor);
            serializer.SerializeValue(ref LastTransition);
            serializer.SerializeValue(ref Revision);
        }

        public bool Equals(CoopSupplyBoxNetState other)
        {
            return State == other.State
                && ActiveAnchorIndex == other.ActiveAnchorIndex
                && LockedRollerSlot == other.LockedRollerSlot
                && PendingWeaponIndex == other.PendingWeaponIndex
                && StateRemainingCentiseconds == other.StateRemainingCentiseconds
                && UsesAtCurrentAnchor == other.UsesAtCurrentAnchor
                && LastTransition == other.LastTransition
                && Revision == other.Revision;
        }

        public override bool Equals(object obj) => obj is CoopSupplyBoxNetState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = State;
                hash = (hash * 397) ^ ActiveAnchorIndex;
                hash = (hash * 397) ^ LockedRollerSlot;
                hash = (hash * 397) ^ PendingWeaponIndex;
                hash = (hash * 397) ^ StateRemainingCentiseconds;
                hash = (hash * 397) ^ UsesAtCurrentAnchor;
                hash = (hash * 397) ^ LastTransition;
                hash = (hash * 397) ^ (int)Revision;
                return hash;
            }
        }
    }

    public struct CoopArenaTrapNetEntry : INetworkSerializable, IEquatable<CoopArenaTrapNetEntry>
    {
        public byte TrapIndex;
        public byte Phase;
        public ushort RemainingCentiseconds;
        public byte ActivatorSlot;
        public byte Flags;

        public static CoopArenaTrapNetEntry FromDomain(in CoopArenaTrapReplicatedEntry src)
        {
            return new CoopArenaTrapNetEntry
            {
                TrapIndex = src.TrapIndex,
                Phase = (byte)src.Phase,
                RemainingCentiseconds = src.RemainingCentiseconds,
                ActivatorSlot = src.ActivatorSlot,
                Flags = src.Flags
            };
        }

        public CoopArenaTrapReplicatedEntry ToDomain()
        {
            CoopArenaTrapPhase phase = Phase <= (byte)CoopArenaTrapPhase.Cooldown
                ? (CoopArenaTrapPhase)Phase
                : CoopArenaTrapPhase.Idle;
            return new CoopArenaTrapReplicatedEntry(TrapIndex, phase, RemainingCentiseconds, ActivatorSlot, Flags);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref TrapIndex);
            serializer.SerializeValue(ref Phase);
            serializer.SerializeValue(ref RemainingCentiseconds);
            serializer.SerializeValue(ref ActivatorSlot);
            serializer.SerializeValue(ref Flags);
        }

        public bool Equals(CoopArenaTrapNetEntry other)
        {
            return TrapIndex == other.TrapIndex
                && Phase == other.Phase
                && RemainingCentiseconds == other.RemainingCentiseconds
                && ActivatorSlot == other.ActivatorSlot
                && Flags == other.Flags;
        }

        public override bool Equals(object obj) => obj is CoopArenaTrapNetEntry other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = TrapIndex;
                hash = (hash * 397) ^ Phase;
                hash = (hash * 397) ^ RemainingCentiseconds;
                hash = (hash * 397) ^ ActivatorSlot;
                hash = (hash * 397) ^ Flags;
                return hash;
            }
        }
    }

    public struct CoopArenaTrapsNetState : INetworkSerializable, IEquatable<CoopArenaTrapsNetState>
    {
        public const int MaxReplicatedTraps = 4;

        public uint Revision;
        public byte TrapCount;
        public CoopArenaTrapNetEntry Trap0;
        public CoopArenaTrapNetEntry Trap1;
        public CoopArenaTrapNetEntry Trap2;
        public CoopArenaTrapNetEntry Trap3;

        public CoopArenaTrapNetEntry GetEntry(int index)
        {
            switch (index)
            {
                case 0: return Trap0;
                case 1: return Trap1;
                case 2: return Trap2;
                case 3: return Trap3;
                default: return default;
            }
        }

        public void SetEntry(int index, in CoopArenaTrapNetEntry entry)
        {
            switch (index)
            {
                case 0: Trap0 = entry; break;
                case 1: Trap1 = entry; break;
                case 2: Trap2 = entry; break;
                case 3: Trap3 = entry; break;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Revision);
            serializer.SerializeValue(ref TrapCount);
            if (TrapCount > MaxReplicatedTraps)
                TrapCount = MaxReplicatedTraps;

            if (TrapCount >= 1) Trap0.NetworkSerialize(serializer);
            if (TrapCount >= 2) Trap1.NetworkSerialize(serializer);
            if (TrapCount >= 3) Trap2.NetworkSerialize(serializer);
            if (TrapCount >= 4) Trap3.NetworkSerialize(serializer);
        }

        public bool PayloadEquals(in CoopArenaTrapsNetState other)
        {
            int count = TrapCount > MaxReplicatedTraps ? MaxReplicatedTraps : TrapCount;
            int otherCount = other.TrapCount > MaxReplicatedTraps ? MaxReplicatedTraps : other.TrapCount;
            if (count != otherCount)
                return false;

            if (count >= 1 && !Trap0.Equals(other.Trap0)) return false;
            if (count >= 2 && !Trap1.Equals(other.Trap1)) return false;
            if (count >= 3 && !Trap2.Equals(other.Trap2)) return false;
            if (count >= 4 && !Trap3.Equals(other.Trap3)) return false;
            return true;
        }

        public bool Equals(CoopArenaTrapsNetState other)
        {
            return Revision == other.Revision && PayloadEquals(in other);
        }

        public override bool Equals(object obj) => obj is CoopArenaTrapsNetState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Revision;
                int count = TrapCount > MaxReplicatedTraps ? MaxReplicatedTraps : TrapCount;
                hash = (hash * 397) ^ count;
                if (count >= 1) hash = (hash * 397) ^ Trap0.GetHashCode();
                if (count >= 2) hash = (hash * 397) ^ Trap1.GetHashCode();
                if (count >= 3) hash = (hash * 397) ^ Trap2.GetHashCode();
                if (count >= 4) hash = (hash * 397) ^ Trap3.GetHashCode();
                return hash;
            }
        }
    }

    public struct CoopPlayerStationUpgradeNetSlot : INetworkSerializable, IEquatable<CoopPlayerStationUpgradeNetSlot>
    {
        public byte PlayerSlot;
        public byte ActiveSlotIndex;
        public byte Slot0WeaponIndex;
        public byte Slot0OverclockTier;
        public byte Slot0AmmoMod;
        public byte Slot1WeaponIndex;
        public byte Slot1OverclockTier;
        public byte Slot1AmmoMod;
        public byte ActivePerksMask;
        public byte MaxPerkSlots;

        public static CoopPlayerStationUpgradeNetSlot FromDomain(in CoopPlayerLoadoutUpgradeSnapshot src)
        {
            return new CoopPlayerStationUpgradeNetSlot
            {
                PlayerSlot = src.PlayerSlot,
                ActiveSlotIndex = src.ActiveSlotIndex,
                Slot0WeaponIndex = src.Slot0WeaponIndex,
                Slot0OverclockTier = src.Slot0OverclockTier,
                Slot0AmmoMod = src.Slot0AmmoMod,
                Slot1WeaponIndex = src.Slot1WeaponIndex,
                Slot1OverclockTier = src.Slot1OverclockTier,
                Slot1AmmoMod = src.Slot1AmmoMod,
                ActivePerksMask = src.ActivePerksMask,
                MaxPerkSlots = src.MaxPerkSlots
            };
        }

        public CoopPlayerLoadoutUpgradeSnapshot ToDomain()
        {
            return new CoopPlayerLoadoutUpgradeSnapshot(
                PlayerSlot,
                ActiveSlotIndex,
                Slot0WeaponIndex,
                Slot0OverclockTier,
                Slot0AmmoMod,
                Slot1WeaponIndex,
                Slot1OverclockTier,
                Slot1AmmoMod,
                ActivePerksMask,
                MaxPerkSlots);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PlayerSlot);
            serializer.SerializeValue(ref ActiveSlotIndex);
            serializer.SerializeValue(ref Slot0WeaponIndex);
            serializer.SerializeValue(ref Slot0OverclockTier);
            serializer.SerializeValue(ref Slot0AmmoMod);
            serializer.SerializeValue(ref Slot1WeaponIndex);
            serializer.SerializeValue(ref Slot1OverclockTier);
            serializer.SerializeValue(ref Slot1AmmoMod);
            serializer.SerializeValue(ref ActivePerksMask);
            serializer.SerializeValue(ref MaxPerkSlots);
        }

        public bool Equals(CoopPlayerStationUpgradeNetSlot other)
        {
            return PlayerSlot == other.PlayerSlot
                && ActiveSlotIndex == other.ActiveSlotIndex
                && Slot0WeaponIndex == other.Slot0WeaponIndex
                && Slot0OverclockTier == other.Slot0OverclockTier
                && Slot0AmmoMod == other.Slot0AmmoMod
                && Slot1WeaponIndex == other.Slot1WeaponIndex
                && Slot1OverclockTier == other.Slot1OverclockTier
                && Slot1AmmoMod == other.Slot1AmmoMod
                && ActivePerksMask == other.ActivePerksMask
                && MaxPerkSlots == other.MaxPerkSlots;
        }

        public override bool Equals(object obj) => obj is CoopPlayerStationUpgradeNetSlot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot;
                hash = (hash * 397) ^ ActiveSlotIndex;
                hash = (hash * 397) ^ Slot0WeaponIndex;
                hash = (hash * 397) ^ Slot0OverclockTier;
                hash = (hash * 397) ^ Slot0AmmoMod;
                hash = (hash * 397) ^ Slot1WeaponIndex;
                hash = (hash * 397) ^ Slot1OverclockTier;
                hash = (hash * 397) ^ Slot1AmmoMod;
                hash = (hash * 397) ^ ActivePerksMask;
                hash = (hash * 397) ^ MaxPerkSlots;
                return hash;
            }
        }
    }

    public struct CoopPlayerStationUpgradesNetState : INetworkSerializable, IEquatable<CoopPlayerStationUpgradesNetState>
    {
        public uint Revision;
        public byte SlotMask;
        public CoopPlayerStationUpgradeNetSlot Slot1;
        public CoopPlayerStationUpgradeNetSlot Slot2;
        public CoopPlayerStationUpgradeNetSlot Slot3;
        public CoopPlayerStationUpgradeNetSlot Slot4;

        public void SetSlot(int slot, in CoopPlayerStationUpgradeNetSlot value)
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

        public bool TryGetSlot(int slot, out CoopPlayerLoadoutUpgradeSnapshot snapshot)
        {
            switch (slot)
            {
                case 1:
                    if ((SlotMask & (1 << 0)) != 0)
                    {
                        snapshot = Slot1.ToDomain();
                        return true;
                    }
                    break;
                case 2:
                    if ((SlotMask & (1 << 1)) != 0)
                    {
                        snapshot = Slot2.ToDomain();
                        return true;
                    }
                    break;
                case 3:
                    if ((SlotMask & (1 << 2)) != 0)
                    {
                        snapshot = Slot3.ToDomain();
                        return true;
                    }
                    break;
                case 4:
                    if ((SlotMask & (1 << 3)) != 0)
                    {
                        snapshot = Slot4.ToDomain();
                        return true;
                    }
                    break;
            }

            snapshot = default;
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

        public bool PayloadEquals(in CoopPlayerStationUpgradesNetState other)
        {
            if (SlotMask != other.SlotMask)
                return false;

            if ((SlotMask & (1 << 0)) != 0 && !Slot1.Equals(other.Slot1)) return false;
            if ((SlotMask & (1 << 1)) != 0 && !Slot2.Equals(other.Slot2)) return false;
            if ((SlotMask & (1 << 2)) != 0 && !Slot3.Equals(other.Slot3)) return false;
            if ((SlotMask & (1 << 3)) != 0 && !Slot4.Equals(other.Slot4)) return false;
            return true;
        }

        public bool Equals(CoopPlayerStationUpgradesNetState other)
        {
            return Revision == other.Revision && PayloadEquals(in other);
        }

        public override bool Equals(object obj) => obj is CoopPlayerStationUpgradesNetState other && Equals(other);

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
    /// S027 Host-Authoritative Replicated Station State &amp; Late-Join Hydration NetworkBehaviour.
    /// Replicates PowerGridOnline, UnlockedZonesMask, Barricades, SupplyBox, ArenaTraps, and
    /// Player Loadout Upgrades (Perks/Overclock/AmmoMod) via 6 server-write NetworkVariables with zero Update() GC.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopStationNetworkState : NetworkBehaviour
#else
    public sealed class CoopStationNetworkState : MonoBehaviour
#endif
    {
        public static CoopStationNetworkState ActiveState { get; private set; }

        private static readonly List<CoopStationNetworkState> SpawnedStates = new List<CoopStationNetworkState>(8);

#if LS_HAS_NGO
        public readonly NetworkVariable<bool> PowerOnline = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<uint> UnlockedZonesMask = new NetworkVariable<uint>(
            0u,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopBarricadeNetState> BarricadeState = new NetworkVariable<CoopBarricadeNetState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopSupplyBoxNetState> SupplyBoxState = new NetworkVariable<CoopSupplyBoxNetState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopArenaTrapsNetState> ArenaTrapsState = new NetworkVariable<CoopArenaTrapsNetState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<CoopPlayerStationUpgradesNetState> PlayerUpgradesState = new NetworkVariable<CoopPlayerStationUpgradesNetState>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private bool _netVarsSubscribed;
        private NetworkManager _subscribedDisconnectNm;
#endif

        private readonly List<CoopZoneDoor> _doors = new List<CoopZoneDoor>(8);
        private readonly List<CoopBarricadeWindow> _barricades = new List<CoopBarricadeWindow>(16);
        private readonly List<CoopArenaTrapInteractable> _traps = new List<CoopArenaTrapInteractable>(4);
        private readonly List<CoopPerkMachine> _perkMachines = new List<CoopPerkMachine>(8);

        private CoopZombieMatchController _boundMatchController;
        private CoopEconomyEscrow _boundEscrow;
        private CoopSupplyBoxService _boundSupplyBox;
        private CoopSupplyBoxInteractable _supplyBoxVisual;
        private CoopPowerGenerator _powerGenerator;
        private CoopOverclockBench _overclockBench;
        private CoopPriorityAudioDirector _audioDirector;
        private readonly Dictionary<ulong, int> _trackedClientSlots = new Dictionary<ulong, int>(4);
        private Func<ulong, int> _clientSlotResolver;
        private Func<int, CoopWeaponLoadout> _loadoutResolver;
        private BalanceCatalog _fallbackCatalog;
        private bool _isStandaloneBound;
        private bool _isStandaloneHost;

        private uint _barricadeRevision;
        private uint _supplyBoxRevision;
        private uint _trapsRevision;
        private uint _upgradesRevision;

        public int StationStateUpdatesApplied { get; private set; }
        public int LateJoinHydrationsCount { get; private set; }
        public int DisconnectRollerUnlocksCount { get; private set; }
        public int SynchronizedRepairAudioPlayedCount { get; private set; }
        public bool HasHydratedClientState { get; private set; }

        public event Action<bool, bool> PowerOnlineReplicated;
        public event Action<uint, bool> UnlockedZonesMaskReplicated;
        public event Action<CoopZoneDoor, bool, bool> ZoneDoorStateReplicated;
        public event Action<CoopBarricadeStateSnapshot, bool> BarricadeStateReplicated;
        public event Action<CoopSupplyBoxReplicatedState, bool> SupplyBoxStateReplicated;
        public event Action<bool> ArenaTrapsStateReplicated;
        public event Action<int, bool> PlayerLoadoutUpgradesReplicated;

#if LS_HAS_NGO
        public static CoopStationNetworkState FindForNetworkManager(NetworkManager nm, bool preferOwner = true)
        {
            if (nm == null)
                return ActiveState;

            CoopStationNetworkState fallback = null;
            for (int i = 0; i < SpawnedStates.Count; i++)
            {
                CoopStationNetworkState candidate = SpawnedStates[i];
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

            if (match != null)
            {
                _boundEscrow = match.Escrow;
                _boundSupplyBox = match.SupplyBox;
                _audioDirector = match.PriorityAudio;
                if (match.ActiveSupplyBox != null)
                    _supplyBoxVisual = match.ActiveSupplyBox;

                SyncStationsFromMatch(match, forceResync: false);
            }

            if (IsAuthoritativeHost())
            {
                CacheConnectedClientSlots();
                PublishAuthoritativeState(force: true);
            }
#if LS_HAS_NGO
            else if (IsSpawned && !IsServer && IsCanonicalClientHydrator() && !HasHydratedClientState)
                HydrateLocalStationsFromCurrentState(isInitialSync: true);
#endif
        }

        public void BindStandalone(
            CoopEconomyEscrow escrow,
            CoopSupplyBoxService supplyBox,
            bool isHost,
            Func<ulong, int> clientSlotResolver = null,
            Func<int, CoopWeaponLoadout> loadoutResolver = null,
            IReadOnlyList<CoopZoneDoor> doors = null,
            IReadOnlyList<CoopBarricadeWindow> barricades = null,
            CoopSupplyBoxInteractable supplyBoxVisual = null,
            IReadOnlyList<CoopArenaTrapInteractable> traps = null,
            CoopPowerGenerator powerGenerator = null,
            IReadOnlyList<CoopPerkMachine> perkMachines = null,
            CoopOverclockBench overclockBench = null,
            CoopPriorityAudioDirector audio = null)
        {
            _boundMatchController = null;
            _boundEscrow = escrow;
            _boundSupplyBox = supplyBox;
            _isStandaloneBound = true;
            _isStandaloneHost = isHost;
            _clientSlotResolver = clientSlotResolver;
            _loadoutResolver = loadoutResolver;
            _supplyBoxVisual = supplyBoxVisual;
            _powerGenerator = powerGenerator;
            _overclockBench = overclockBench;
            _audioDirector = audio;

            CopyStationList(_doors, doors);
            CopyStationList(_barricades, barricades);
            CopyStationList(_traps, traps);
            CopyStationList(_perkMachines, perkMachines);

            EnsureDoorZoneBitsRegistered(escrow);
            EnsureBarricadeIndicesRegistered(escrow);

            if (IsAuthoritativeHost())
            {
                CacheConnectedClientSlots();
                PublishAuthoritativeState(force: true);
            }
#if LS_HAS_NGO
            else if (IsSpawned && !IsServer && IsCanonicalClientHydrator())
                HydrateLocalStationsFromCurrentState(isInitialSync: true);
#endif
        }

        public void ConfigureStations(
            IReadOnlyList<CoopZoneDoor> doors,
            IReadOnlyList<CoopBarricadeWindow> barricades,
            CoopSupplyBoxInteractable supplyBoxVisual,
            IReadOnlyList<CoopArenaTrapInteractable> traps,
            CoopPowerGenerator powerGenerator,
            IReadOnlyList<CoopPerkMachine> perkMachines,
            CoopOverclockBench overclockBench,
            Func<int, CoopWeaponLoadout> loadoutResolver = null,
            CoopPriorityAudioDirector audio = null)
        {
            CopyStationList(_doors, doors);
            CopyStationList(_barricades, barricades);
            CopyStationList(_traps, traps);
            CopyStationList(_perkMachines, perkMachines);

            _supplyBoxVisual = supplyBoxVisual;
            _powerGenerator = powerGenerator;
            _overclockBench = overclockBench;
            if (loadoutResolver != null)
                _loadoutResolver = loadoutResolver;
            if (audio != null)
                _audioDirector = audio;

            CoopEconomyEscrow escrow = ResolveEscrow();
            EnsureDoorZoneBitsRegistered(escrow);
            EnsureBarricadeIndicesRegistered(escrow);

            if (IsAuthoritativeHost())
                PublishAuthoritativeState(force: true);
        }

        public void Unbind()
        {
            _boundMatchController = null;
            _boundEscrow = null;
            _boundSupplyBox = null;
            _supplyBoxVisual = null;
            _powerGenerator = null;
            _overclockBench = null;
            _audioDirector = null;
            _clientSlotResolver = null;
            _loadoutResolver = null;
            _isStandaloneBound = false;
            _isStandaloneHost = false;
            _doors.Clear();
            _barricades.Clear();
            _traps.Clear();
            _perkMachines.Clear();
            _trackedClientSlots.Clear();
        }

        public void ResetMetrics()
        {
            StationStateUpdatesApplied = 0;
            LateJoinHydrationsCount = 0;
            DisconnectRollerUnlocksCount = 0;
            SynchronizedRepairAudioPlayedCount = 0;
            HasHydratedClientState = false;
            _barricadeRevision = 0u;
            _supplyBoxRevision = 0u;
            _trapsRevision = 0u;
            _upgradesRevision = 0u;
        }

        public void PublishAuthoritativeState(bool force = false)
        {
            if (!IsAuthoritativeHost())
                return;

            using (CoopProfilerMarkers.StationStatePublish.Auto())
            {
#if LS_HAS_NGO
                NetworkManager activeNm = ResolveActiveNetworkManager();
                if (activeNm == null || !activeNm.IsListening || !activeNm.IsServer)
                    return;

                CacheConnectedClientSlots();

                CoopEconomyEscrow escrow = ResolveEscrow();
                CoopSupplyBoxService supplyBox = ResolveSupplyBox();
                CoopZombieMatchController match = ResolveMatchController();

                if (!_isStandaloneBound && match != null)
                    SyncTrapsFromMatch(match);

                EnsureDoorZoneBitsRegistered(escrow);
                EnsureBarricadeIndicesRegistered(escrow);

                bool powerOnline = escrow != null && escrow.PowerGridOnline;
                uint zonesMask = escrow != null ? escrow.CaptureUnlockedZonesMask() : 0u;

                CoopBarricadeNetState nextBarricade = BuildBarricadeNetState(escrow, force);
                CoopSupplyBoxNetState nextSupplyBox = BuildSupplyBoxNetState(supplyBox, force);
                CoopArenaTrapsNetState nextTraps = BuildArenaTrapsNetState(match, force);
                CoopPlayerStationUpgradesNetState nextUpgrades = BuildPlayerUpgradesNetState(escrow, force);

                if (IsSpawned && IsServer)
                {
                    PowerOnline.Value = powerOnline;
                    UnlockedZonesMask.Value = zonesMask;
                    BarricadeState.Value = nextBarricade;
                    SupplyBoxState.Value = nextSupplyBox;
                    ArenaTrapsState.Value = nextTraps;
                    PlayerUpgradesState.Value = nextUpgrades;
                }

                for (int i = 0; i < SpawnedStates.Count; i++)
                {
                    CoopStationNetworkState sibling = SpawnedStates[i];
                    if (sibling == null || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != activeNm)
                        continue;

                    sibling._barricadeRevision = _barricadeRevision;
                    sibling._supplyBoxRevision = _supplyBoxRevision;
                    sibling._trapsRevision = _trapsRevision;
                    sibling._upgradesRevision = _upgradesRevision;

                    sibling.PowerOnline.Value = powerOnline;
                    sibling.UnlockedZonesMask.Value = zonesMask;
                    sibling.BarricadeState.Value = nextBarricade;
                    sibling.SupplyBoxState.Value = nextSupplyBox;
                    sibling.ArenaTrapsState.Value = nextTraps;
                    sibling.PlayerUpgradesState.Value = nextUpgrades;
                }
#endif
            }
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            if (!SpawnedStates.Contains(this))
                SpawnedStates.Add(this);

            if (ActiveState == null || IsOwner || IsServer)
                ActiveState = this;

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
                    _boundMatchController.BindStationNetworkState(this);
                else if (_boundEscrow != null || _boundSupplyBox != null || _traps.Count > 0)
                    PublishAuthoritativeState(force: true);
                else
                    CopyPublishedNetVarsFromSiblingServerIfPresent();
            }
            else
            {
                SubscribeNetVarCallbacks();
                AutoBindMatchControllerIfNeeded();

                if (IsCanonicalClientHydrator())
                {
                    if (_boundMatchController != null)
                        _boundMatchController.BindStationNetworkState(this);
                    if (!HasHydratedClientState)
                        HydrateLocalStationsFromCurrentState(isInitialSync: true);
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
            UnsubscribeCallbacksOnly();
            if (ActiveState == this)
                ActiveState = null;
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
            SpawnedStates.Remove(this);
            UnsubscribeCallbacksOnly();
            _trackedClientSlots.Clear();
            if (ActiveState == this)
                ActiveState = null;
        }

        private void UnsubscribeCallbacksOnly()
        {
#if LS_HAS_NGO
            if (_netVarsSubscribed)
            {
                PowerOnline.OnValueChanged -= HandlePowerOnlineChanged;
                UnlockedZonesMask.OnValueChanged -= HandleUnlockedZonesMaskChanged;
                BarricadeState.OnValueChanged -= HandleBarricadeStateChanged;
                SupplyBoxState.OnValueChanged -= HandleSupplyBoxStateChanged;
                ArenaTrapsState.OnValueChanged -= HandleArenaTrapsStateChanged;
                PlayerUpgradesState.OnValueChanged -= HandlePlayerUpgradesStateChanged;
                _netVarsSubscribed = false;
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
            PowerOnlineReplicated = null;
            UnlockedZonesMaskReplicated = null;
            ZoneDoorStateReplicated = null;
            BarricadeStateReplicated = null;
            SupplyBoxStateReplicated = null;
            ArenaTrapsStateReplicated = null;
            PlayerLoadoutUpgradesReplicated = null;
        }

#if LS_HAS_NGO
        private void SubscribeNetVarCallbacks()
        {
            if (_netVarsSubscribed)
                return;

            PowerOnline.OnValueChanged += HandlePowerOnlineChanged;
            UnlockedZonesMask.OnValueChanged += HandleUnlockedZonesMaskChanged;
            BarricadeState.OnValueChanged += HandleBarricadeStateChanged;
            SupplyBoxState.OnValueChanged += HandleSupplyBoxStateChanged;
            ArenaTrapsState.OnValueChanged += HandleArenaTrapsStateChanged;
            PlayerUpgradesState.OnValueChanged += HandlePlayerUpgradesStateChanged;
            _netVarsSubscribed = true;
        }

        private void HandlePowerOnlineChanged(bool previous, bool current)
        {
            if (!IsCanonicalClientHydrator())
                return;
            using (CoopProfilerMarkers.StationStateApply.Auto())
            {
                ApplyPowerOnlineToLocal(current, isInitialSync: false);
            }
        }

        private void HandleUnlockedZonesMaskChanged(uint previous, uint current)
        {
            if (!IsCanonicalClientHydrator())
                return;
            using (CoopProfilerMarkers.StationStateApply.Auto())
            {
                ApplyUnlockedZonesMaskToLocal(current, isInitialSync: false);
            }
        }

        private void HandleBarricadeStateChanged(CoopBarricadeNetState previous, CoopBarricadeNetState current)
        {
            if (!IsCanonicalClientHydrator())
                return;
            using (CoopProfilerMarkers.StationStateApply.Auto())
            {
                ApplyBarricadeStateToLocal(in previous, in current, isInitialSync: false);
            }
        }

        private void HandleSupplyBoxStateChanged(CoopSupplyBoxNetState previous, CoopSupplyBoxNetState current)
        {
            if (!IsCanonicalClientHydrator())
                return;
            using (CoopProfilerMarkers.StationStateApply.Auto())
            {
                ApplySupplyBoxStateToLocal(in previous, in current, isInitialSync: false);
            }
        }

        private void HandleArenaTrapsStateChanged(CoopArenaTrapsNetState previous, CoopArenaTrapsNetState current)
        {
            if (!IsCanonicalClientHydrator())
                return;
            using (CoopProfilerMarkers.StationStateApply.Auto())
            {
                ApplyArenaTrapsStateToLocal(in current, isInitialSync: false);
            }
        }

        private void HandlePlayerUpgradesStateChanged(CoopPlayerStationUpgradesNetState previous, CoopPlayerStationUpgradesNetState current)
        {
            if (!IsCanonicalClientHydrator())
                return;
            using (CoopProfilerMarkers.StationStateApply.Auto())
            {
                ApplyPlayerUpgradesStateToLocal(in current, isInitialSync: false);
            }
        }

        public void HydrateLocalStationsFromCurrentState(bool isInitialSync)
        {
            if (IsServer)
                return;

            using ((isInitialSync ? CoopProfilerMarkers.StationLateJoinHydrate : CoopProfilerMarkers.StationStateApply).Auto())
            {
                ApplyPowerOnlineToLocal(PowerOnline.Value, isInitialSync);
                ApplyUnlockedZonesMaskToLocal(UnlockedZonesMask.Value, isInitialSync);

                CoopBarricadeNetState currentBarricade = BarricadeState.Value;
                ApplyBarricadeStateToLocal(in currentBarricade, in currentBarricade, isInitialSync);

                CoopSupplyBoxNetState currentSupplyBox = SupplyBoxState.Value;
                ApplySupplyBoxStateToLocal(in currentSupplyBox, in currentSupplyBox, isInitialSync);

                CoopArenaTrapsNetState currentTraps = ArenaTrapsState.Value;
                ApplyArenaTrapsStateToLocal(in currentTraps, isInitialSync);

                CoopPlayerStationUpgradesNetState currentUpgrades = PlayerUpgradesState.Value;
                ApplyPlayerUpgradesStateToLocal(in currentUpgrades, isInitialSync);

                HasHydratedClientState = true;
                if (isInitialSync)
                    LateJoinHydrationsCount++;
            }
        }

        private void ApplyPowerOnlineToLocal(bool online, bool isInitialSync)
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            escrow?.SetAuthoritativePowerGridOnline(online);

            _powerGenerator?.ApplyPowerStateVisual(online);
            for (int i = 0; i < _perkMachines.Count; i++)
            {
                if (_perkMachines[i] != null)
                    _perkMachines[i].ApplyPowerStateVisual(online);
            }
            _overclockBench?.ApplyPowerStateVisual(online);

            for (int i = 0; i < _traps.Count; i++)
            {
                CoopArenaTrapInteractable trap = _traps[i];
                if (trap != null)
                {
                    trap.ApplyAuthoritativeState(
                        trap.State,
                        trap.StateRemainingSeconds,
                        online,
                        isInitialSync: true,
                        audio: null,
                        activatorSlot: trap.LastActivatorPlayerSlot);
                }
            }

            PowerOnlineReplicated?.Invoke(online, isInitialSync);
            StationStateUpdatesApplied++;
        }

        private void ApplyUnlockedZonesMaskToLocal(uint mask, bool isInitialSync)
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            if (escrow != null)
            {
                EnsureDoorZoneBitsRegistered(escrow);
                escrow.ApplyAuthoritativeUnlockedZonesMask(mask);
            }

            for (int i = 0; i < _doors.Count; i++)
            {
                CoopZoneDoor door = _doors[i];
                if (door == null)
                    continue;

                int bit = escrow != null
                    ? escrow.RegisterOrResolveZoneBit(door.ZoneId)
                    : (CoopStationZoneMaskCodec.TryGetCanonicalBit(door.ZoneId, out int canonical) ? canonical : -1);
                bool unlocked = bit >= 0 && CoopStationZoneMaskCodec.IsBitSet(mask, bit);
                bool wasUnlocked = door.IsUnlocked;
                door.ApplyAuthoritativeState(unlocked);
                ZoneDoorStateReplicated?.Invoke(door, unlocked, !isInitialSync && !wasUnlocked && unlocked);
            }

            UnlockedZonesMaskReplicated?.Invoke(mask, isInitialSync);
            StationStateUpdatesApplied++;
        }

        private void ApplyBarricadeStateToLocal(
            in CoopBarricadeNetState previous,
            in CoopBarricadeNetState current,
            bool isInitialSync)
        {
            CoopBarricadeStateSnapshot prevSnap = previous.ToDomain();
            CoopBarricadeStateSnapshot nextSnap = current.ToDomain();
            CoopEconomyEscrow escrow = ResolveEscrow();

            if (escrow != null)
            {
                EnsureBarricadeIndicesRegistered(escrow);
                escrow.ApplyAuthoritativeBarricadeStateSnapshot(in nextSnap);
            }

            CoopPriorityAudioDirector audio = ResolveAudio();
            for (int i = 0; i < _barricades.Count; i++)
            {
                CoopBarricadeWindow win = _barricades[i];
                if (win == null)
                    continue;

                int idx = escrow != null
                    ? escrow.RegisterOrResolveBarricadeIndex(win.SocketId)
                    : (CoopBarricadeSocketIndexMap.TryGetCanonicalIndex(win.SocketId, out int canonical) ? canonical : -1);
                if (idx < 0 || !nextSnap.IsRegistered(idx))
                    continue;

                int targetPlanks = nextSnap.GetPlanks(idx);
                int oldPlanks = isInitialSync
                    ? win.CurrentVisualPlankCount
                    : (prevSnap.IsRegistered(idx) ? prevSnap.GetPlanks(idx) : win.CurrentVisualPlankCount);

                win.ApplyAuthoritativePlankCount(targetPlanks, isInitialSync, audio, playRepairAudio: true);
                if (!isInitialSync && targetPlanks > oldPlanks)
                    SynchronizedRepairAudioPlayedCount++;
            }

            BarricadeStateReplicated?.Invoke(nextSnap, isInitialSync);
            StationStateUpdatesApplied++;
        }

        private void ApplySupplyBoxStateToLocal(
            in CoopSupplyBoxNetState previous,
            in CoopSupplyBoxNetState current,
            bool isInitialSync)
        {
            CoopSupplyBoxReplicatedState prevDomain = previous.ToDomain();
            CoopSupplyBoxReplicatedState nextDomain = current.ToDomain();
            CoopSupplyBoxService sb = ResolveSupplyBox();
            SupplyBoxState prevState = sb != null ? sb.State : prevDomain.State;

            sb?.ApplyAuthoritativeState(in nextDomain);

            CoopSupplyBoxInteractable visual = ResolveSupplyBoxVisual();
            visual?.ApplyAuthoritativeVisualSync(
                prevState,
                in nextDomain,
                isInitialSync,
                ResolveAudio(),
                ResolveMatchController());

            SupplyBoxStateReplicated?.Invoke(nextDomain, isInitialSync);
            StationStateUpdatesApplied++;
        }

        private void ApplyArenaTrapsStateToLocal(in CoopArenaTrapsNetState current, bool isInitialSync)
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            bool powerOnline = escrow != null ? escrow.PowerGridOnline : PowerOnline.Value;
            CoopPriorityAudioDirector audio = ResolveAudio();

            int count = current.TrapCount > CoopArenaTrapsNetState.MaxReplicatedTraps
                ? CoopArenaTrapsNetState.MaxReplicatedTraps
                : current.TrapCount;

            for (int i = 0; i < count; i++)
            {
                CoopArenaTrapNetEntry entry = current.GetEntry(i);
                if (entry.TrapIndex >= _traps.Count)
                    continue;

                CoopArenaTrapInteractable trap = _traps[entry.TrapIndex];
                if (trap == null)
                    continue;

                ArenaTrapState targetPhase = entry.Phase <= (byte)ArenaTrapState.Cooldown
                    ? (ArenaTrapState)entry.Phase
                    : ArenaTrapState.Idle;
                float remainingSecs = entry.RemainingCentiseconds / 100f;
                trap.ApplyAuthoritativeState(
                    targetPhase,
                    remainingSecs,
                    powerOnline,
                    isInitialSync,
                    audio,
                    entry.ActivatorSlot);
            }

            ArenaTrapsStateReplicated?.Invoke(isInitialSync);
            StationStateUpdatesApplied++;
        }

        private void ApplyPlayerUpgradesStateToLocal(in CoopPlayerStationUpgradesNetState current, bool isInitialSync)
        {
            CoopEconomyEscrow escrow = ResolveEscrow();
            BalanceCatalog catalog = ResolveCatalog();

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if (!current.TryGetSlot(slot, out CoopPlayerLoadoutUpgradeSnapshot snap))
                    continue;

                CoopWeaponLoadout loadout = ResolveLoadoutForSlot(slot);
                if (loadout != null && catalog != null)
                {
                    bool changed = loadout.ApplyAuthoritativeUpgradeSnapshot(in snap, catalog);
                    if (changed)
                    {
                        if (_boundMatchController != null &&
                            slot == _boundMatchController.LocalPlayerId.Slot &&
                            _boundMatchController.LocalPlayer != null)
                        {
                            _boundMatchController.LocalPlayer.OnActiveWeaponUpgraded();
                        }
                        PlayerLoadoutUpgradesReplicated?.Invoke(slot, isInitialSync);
                    }
                }

                if (escrow != null)
                {
                    var pid = new MatchPlayerId(slot);
                    CoopReplicatedPlayerLedger existing = escrow.CapturePlayerLedgerSnapshot(pid);
                    if (existing.IsRegistered)
                    {
                        if (existing.ActivePerksMask != snap.ActivePerksMask ||
                            existing.MaxPerkSlots != snap.MaxPerkSlots)
                        {
                            var updated = new CoopReplicatedPlayerLedger(
                                existing.PlayerSlot,
                                existing.SignalPoints,
                                existing.Salvage,
                                existing.BarricadeSpEarnedThisWave,
                                snap.ActivePerksMask,
                                snap.MaxPerkSlots,
                                existing.WeaponOverclockTier,
                                existing.WeaponAmmoMod,
                                existing.NoiseDecoyCharges,
                                existing.LethalTypeAndCharges,
                                existing.SelfReviveChargesAndTotal,
                                existing.StateFlags,
                                existing.LedgerRevision);
                            escrow.ApplyAuthoritativeLedgerSnapshot(in updated, force: true);
                        }
                    }
                    else
                    {
                        byte flags = CoopReplicatedPlayerLedger.FlagRegistered;
                        if (PowerOnline.Value)
                            flags |= CoopReplicatedPlayerLedger.FlagPowerGridOnline;
                        var seeded = new CoopReplicatedPlayerLedger(
                            (byte)slot,
                            0,
                            0,
                            0,
                            snap.ActivePerksMask,
                            snap.MaxPerkSlots,
                            0,
                            0,
                            0,
                            0,
                            0,
                            flags,
                            0u);
                        escrow.ApplyAuthoritativeLedgerSnapshot(in seeded, force: true);
                    }
                }
            }

            if (_boundMatchController != null && _boundMatchController.LocalPlayer != null)
                _boundMatchController.LocalPlayer.RefreshPerkStats();

            StationStateUpdatesApplied++;
        }

        private CoopBarricadeNetState BuildBarricadeNetState(CoopEconomyEscrow escrow, bool force)
        {
            if (escrow == null)
            {
                return new CoopBarricadeNetState
                {
                    PackedPlankNibbles = 0UL,
                    RegisteredMask = 0,
                    Revision = _barricadeRevision
                };
            }

            CoopBarricadeStateSnapshot snap = escrow.CaptureBarricadeStateSnapshot();
            CoopBarricadeNetState prev = BarricadeState.Value;
            if (prev.PackedPlankNibbles != snap.PackedPlankNibbles ||
                prev.RegisteredMask != snap.RegisteredMask ||
                (force && _barricadeRevision == 0u))
            {
                _barricadeRevision = Math.Max(_barricadeRevision + 1u, snap.Revision > 0u ? snap.Revision : 1u);
            }

            return new CoopBarricadeNetState
            {
                PackedPlankNibbles = snap.PackedPlankNibbles,
                RegisteredMask = snap.RegisteredMask,
                Revision = _barricadeRevision
            };
        }

        private CoopSupplyBoxNetState BuildSupplyBoxNetState(CoopSupplyBoxService supplyBox, bool force)
        {
            if (supplyBox == null)
                return SupplyBoxState.Value;

            CoopSupplyBoxReplicatedState domainSnap = supplyBox.CaptureReplicatedState(_supplyBoxRevision);
            CoopSupplyBoxNetState candidate = CoopSupplyBoxNetState.FromDomain(in domainSnap);
            CoopSupplyBoxNetState prev = SupplyBoxState.Value;

            bool payloadChanged = prev.State != candidate.State
                || prev.ActiveAnchorIndex != candidate.ActiveAnchorIndex
                || prev.LockedRollerSlot != candidate.LockedRollerSlot
                || prev.PendingWeaponIndex != candidate.PendingWeaponIndex
                || prev.StateRemainingCentiseconds != candidate.StateRemainingCentiseconds
                || prev.UsesAtCurrentAnchor != candidate.UsesAtCurrentAnchor
                || prev.LastTransition != candidate.LastTransition;

            if (payloadChanged || (force && _supplyBoxRevision == 0u))
                _supplyBoxRevision++;

            candidate.Revision = _supplyBoxRevision;
            return candidate;
        }

        private CoopArenaTrapsNetState BuildArenaTrapsNetState(CoopZombieMatchController match, bool force)
        {
            var next = new CoopArenaTrapsNetState();
            int count = Mathf.Min(CoopArenaTrapsNetState.MaxReplicatedTraps, _traps.Count);
            next.TrapCount = (byte)count;

            bool powerSurge = match != null && match.IsPowerSurgeActive;
            for (int i = 0; i < count; i++)
            {
                CoopArenaTrapInteractable trap = _traps[i];
                if (trap == null)
                    continue;

                int centis = Mathf.Clamp(
                    Mathf.RoundToInt(Mathf.Max(0f, trap.StateRemainingSeconds) * 100f),
                    0,
                    ushort.MaxValue);
                var entry = new CoopArenaTrapNetEntry
                {
                    TrapIndex = (byte)i,
                    Phase = (byte)trap.State,
                    RemainingCentiseconds = (ushort)centis,
                    ActivatorSlot = (byte)Mathf.Clamp(trap.LastActivatorPlayerSlot, 0, CoopSnapshotCodec.MaxPlayers),
                    Flags = powerSurge ? CoopArenaTrapReplicatedEntry.FlagPowerSurgeFree : (byte)0
                };
                next.SetEntry(i, in entry);
            }

            CoopArenaTrapsNetState prev = ArenaTrapsState.Value;
            if (!next.PayloadEquals(in prev) || (force && _trapsRevision == 0u))
                _trapsRevision++;

            next.Revision = _trapsRevision;
            return next;
        }

        private CoopPlayerStationUpgradesNetState BuildPlayerUpgradesNetState(CoopEconomyEscrow escrow, bool force)
        {
            var next = new CoopPlayerStationUpgradesNetState();

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                CoopWeaponLoadout loadout = ResolveLoadoutForSlot(slot);
                PlayerMatchLedger ledger = null;
                bool hasLedger = escrow != null && escrow.TryGetPlayer(new MatchPlayerId(slot), out ledger);
                if (loadout == null && !hasLedger)
                    continue;

                CoopPlayerLoadoutUpgradeSnapshot domainSnap;
                if (loadout != null)
                {
                    domainSnap = loadout.CaptureUpgradeSnapshot((byte)slot, ledger);
                }
                else
                {
                    byte perksMask = CoopReplicatedPlayerLedger.EncodePerksMask(ledger.ActivePerks);
                    byte maxPerks = (byte)Math.Max(BalanceCatalog.DefaultMaxPerkSlots, Math.Min(byte.MaxValue, ledger.MaxPerkSlots));
                    domainSnap = new CoopPlayerLoadoutUpgradeSnapshot(
                        (byte)slot,
                        0,
                        CoopPlayerLoadoutUpgradeSnapshot.EmptyWeaponIndex,
                        0,
                        0,
                        CoopPlayerLoadoutUpgradeSnapshot.EmptyWeaponIndex,
                        0,
                        0,
                        perksMask,
                        maxPerks);
                }

                CoopPlayerStationUpgradeNetSlot netSlot = CoopPlayerStationUpgradeNetSlot.FromDomain(in domainSnap);
                next.SetSlot(slot, in netSlot);
            }

            CoopPlayerStationUpgradesNetState prev = PlayerUpgradesState.Value;
            if (!next.PayloadEquals(in prev) || (force && _upgradesRevision == 0u))
                _upgradesRevision++;

            next.Revision = _upgradesRevision;
            return next;
        }

        internal void NotifyDisconnectRollerUnlockedFromResilience()
        {
            DisconnectRollerUnlocksCount++;
        }

        private void HandleServerClientDisconnected(ulong clientId)
        {
            if (!IsSpawned || !IsServer)
                return;

            CoopStationNetworkState canonical = FindForNetworkManager(NetworkManager, preferOwner: true);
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
            if (!resolved && !TryResolveDisconnectedSlot(clientId, out slot))
                return;

            CoopSupplyBoxService sb = ResolveSupplyBox();
            if (sb != null && sb.TryReleaseRollerLockOnDisconnect(new MatchPlayerId(slot)))
            {
                DisconnectRollerUnlocksCount++;
                PublishAuthoritativeState(force: true);
            }
        }

        private void CacheConnectedClientSlots()
        {
#if LS_HAS_NGO
            NetworkManager activeNm = ResolveActiveNetworkManager();
            if (activeNm == null || !activeNm.IsServer)
                return;

            CoopStationNetworkState canonical = FindForNetworkManager(activeNm, preferOwner: true);
            Dictionary<ulong, int> targetCache = canonical != null ? canonical._trackedClientSlots : _trackedClientSlots;

            IReadOnlyList<ulong> connectedIds = activeNm.ConnectedClientsIds;
            if (connectedIds == null)
                return;

            for (int i = 0; i < connectedIds.Count; i++)
            {
                ulong cid = connectedIds[i];
                if (TryResolveDisconnectedSlot(cid, out int resolvedSlot) &&
                    resolvedSlot >= 1 &&
                    resolvedSlot <= CoopSnapshotCodec.MaxPlayers)
                {
                    targetCache[cid] = resolvedSlot;
                }
            }
#endif
        }

        private bool TryResolveDisconnectedSlot(ulong clientId, out int slot)
        {
            Func<ulong, int> resolver = ResolveClientSlotResolver();
            if (resolver != null)
            {
                int custom = resolver(clientId);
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

            CoopZombieMatchController match = ResolveMatchController();
            if (match != null && match.Transport != null &&
                match.Transport.TryGetAssignedSlot(clientId, out int transportSlot) &&
                transportSlot >= 1 && transportSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                slot = transportSlot;
                return true;
            }

            CoopNetworkBootstrap boot = FindBootstrapForNetworkManager(NetworkManager);
            if (boot != null && boot.TryGetAssignedSlot(clientId, out int bootSlot) &&
                bootSlot >= 1 && bootSlot <= CoopSnapshotCodec.MaxPlayers)
            {
                slot = bootSlot;
                return true;
            }

            slot = 0;
            return false;
        }

        private bool IsCanonicalClientHydrator()
        {
            if (IsServer)
                return false;
            if (NetworkManager == null)
                return true;
            CoopStationNetworkState canonical = FindForNetworkManager(NetworkManager, preferOwner: true);
            return canonical == null || canonical == this;
        }

        private void CopyBindingsFromSiblingServerIfNeeded()
        {
            if (NetworkManager == null || _boundEscrow != null || _boundMatchController != null || _isStandaloneBound)
                return;

            for (int i = 0; i < SpawnedStates.Count; i++)
            {
                CoopStationNetworkState sibling = SpawnedStates[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;

                if (sibling._boundMatchController == null && sibling._boundEscrow == null && sibling._boundSupplyBox == null)
                    continue;

                _boundMatchController = sibling._boundMatchController;
                _boundEscrow = sibling._boundEscrow;
                _boundSupplyBox = sibling._boundSupplyBox;
                _supplyBoxVisual = sibling._supplyBoxVisual;
                _powerGenerator = sibling._powerGenerator;
                _overclockBench = sibling._overclockBench;
                _audioDirector = sibling._audioDirector;
                _clientSlotResolver = sibling._clientSlotResolver;
                _loadoutResolver = sibling._loadoutResolver;
                _isStandaloneBound = sibling._isStandaloneBound;
                _isStandaloneHost = sibling._isStandaloneHost;
                CopyStationList(_doors, sibling._doors);
                CopyStationList(_barricades, sibling._barricades);
                CopyStationList(_traps, sibling._traps);
                CopyStationList(_perkMachines, sibling._perkMachines);
                return;
            }
        }

        private void CopyPublishedNetVarsFromSiblingServerIfPresent()
        {
            if (NetworkManager == null)
                return;

            for (int i = 0; i < SpawnedStates.Count; i++)
            {
                CoopStationNetworkState sibling = SpawnedStates[i];
                if (sibling == null || sibling == this || !sibling.IsSpawned || !sibling.IsServer || sibling.NetworkManager != NetworkManager)
                    continue;

                _barricadeRevision = sibling._barricadeRevision;
                _supplyBoxRevision = sibling._supplyBoxRevision;
                _trapsRevision = sibling._trapsRevision;
                _upgradesRevision = sibling._upgradesRevision;

                PowerOnline.Value = sibling.PowerOnline.Value;
                UnlockedZonesMask.Value = sibling.UnlockedZonesMask.Value;
                BarricadeState.Value = sibling.BarricadeState.Value;
                SupplyBoxState.Value = sibling.SupplyBoxState.Value;
                ArenaTrapsState.Value = sibling.ArenaTrapsState.Value;
                PlayerUpgradesState.Value = sibling.PlayerUpgradesState.Value;
                return;
            }
        }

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

        private void AutoBindMatchControllerIfNeeded()
        {
            if (_boundMatchController != null || _isStandaloneBound)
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
            if (_boundSupplyBox == null)
                _boundSupplyBox = candidate.SupplyBox;
            if (_audioDirector == null)
                _audioDirector = candidate.PriorityAudio;
            if (_supplyBoxVisual == null)
                _supplyBoxVisual = candidate.ActiveSupplyBox;
            SyncStationsFromMatch(candidate, forceResync: false);
        }

        private bool IsAuthoritativeHost()
        {
#if LS_HAS_NGO
            if (IsSpawned)
                return IsServer;
#endif
            if (_isStandaloneBound)
                return _isStandaloneHost;
            CoopZombieMatchController match = ResolveMatchController();
            if (match != null)
                return !match.IsRemoteCoopClient;
            return false;
        }

        private CoopEconomyEscrow ResolveEscrow()
        {
            if (_boundEscrow != null)
                return _boundEscrow;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedStates.Count; i++)
                {
                    CoopStationNetworkState candidate = SpawnedStates[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._boundEscrow != null)
                        return candidate._boundEscrow;
                }
            }
#endif
            CoopZombieMatchController match = ResolveMatchController();
            return match != null ? match.Escrow : null;
        }

        private CoopSupplyBoxService ResolveSupplyBox()
        {
            if (_boundSupplyBox != null)
                return _boundSupplyBox;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedStates.Count; i++)
                {
                    CoopStationNetworkState candidate = SpawnedStates[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._boundSupplyBox != null)
                        return candidate._boundSupplyBox;
                }
            }
#endif
            CoopZombieMatchController match = ResolveMatchController();
            return match != null ? match.SupplyBox : null;
        }

        private CoopSupplyBoxInteractable ResolveSupplyBoxVisual()
        {
            if (_supplyBoxVisual != null)
                return _supplyBoxVisual;
            CoopZombieMatchController match = ResolveMatchController();
            return match != null ? match.ActiveSupplyBox : null;
        }

        private CoopZombieMatchController ResolveMatchController()
        {
            if (_boundMatchController != null)
                return _boundMatchController;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedStates.Count; i++)
                {
                    CoopStationNetworkState candidate = SpawnedStates[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._boundMatchController != null)
                        return candidate._boundMatchController;
                }
            }
#endif
            return null;
        }

        private CoopPriorityAudioDirector ResolveAudio()
        {
            if (_audioDirector != null)
                return _audioDirector;
            CoopZombieMatchController match = ResolveMatchController();
            return match != null ? match.PriorityAudio : null;
        }

        private Func<ulong, int> ResolveClientSlotResolver()
        {
            if (_clientSlotResolver != null)
                return _clientSlotResolver;

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedStates.Count; i++)
                {
                    CoopStationNetworkState candidate = SpawnedStates[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._clientSlotResolver != null)
                        return candidate._clientSlotResolver;
                }
            }
#endif
            return null;
        }

        private CoopWeaponLoadout ResolveLoadoutForSlot(int slot)
        {
            if (_loadoutResolver != null)
                return _loadoutResolver(slot);

#if LS_HAS_NGO
            if (NetworkManager != null)
            {
                for (int i = 0; i < SpawnedStates.Count; i++)
                {
                    CoopStationNetworkState candidate = SpawnedStates[i];
                    if (candidate != null && candidate.NetworkManager == NetworkManager && candidate._loadoutResolver != null)
                        return candidate._loadoutResolver(slot);
                }
            }
#endif
            CoopZombieMatchController match = ResolveMatchController();
            if (match != null)
                return match.GetAuthoritativeLoadoutForSlot(slot);

            return null;
        }

        private BalanceCatalog ResolveCatalog()
        {
            CoopZombieMatchController match = ResolveMatchController();
            if (match != null && match.Catalog != null)
                return match.Catalog;
            if (_fallbackCatalog == null)
                _fallbackCatalog = BalanceCatalog.CreateDefaultV2();
            return _fallbackCatalog;
        }

        internal void SyncStationsFromMatch(CoopZombieMatchController match, bool forceResync)
        {
            if (match == null || _isStandaloneBound)
                return;

            if (match.ActiveSupplyBox != null)
                _supplyBoxVisual = match.ActiveSupplyBox;

            if ((forceResync || _doors.Count == 0) && match.ZoneDoors != null)
                CopyStationList(_doors, match.ZoneDoors);

            if ((forceResync || _barricades.Count == 0) && match.Barricades != null)
                match.CopyBarricadesTo(_barricades);

            if ((forceResync || _traps.Count == 0) && match.ArenaTraps != null)
                CopyStationList(_traps, match.ArenaTraps);

            CoopEconomyEscrow escrow = ResolveEscrow();
            EnsureDoorZoneBitsRegistered(escrow);
            EnsureBarricadeIndicesRegistered(escrow);
        }

        private void SyncTrapsFromMatch(CoopZombieMatchController match)
        {
            if (match == null || match.ArenaTraps == null || _traps.Count > 0)
                return;
            CopyStationList(_traps, match.ArenaTraps);
        }

        private void EnsureDoorZoneBitsRegistered(CoopEconomyEscrow escrow)
        {
            if (escrow == null)
                return;

            for (int i = 0; i < _doors.Count; i++)
            {
                if (_doors[i] != null)
                    escrow.RegisterOrResolveZoneBit(_doors[i].ZoneId);
            }
        }

        private void EnsureBarricadeIndicesRegistered(CoopEconomyEscrow escrow)
        {
            if (escrow == null)
                return;

            for (int i = 0; i < _barricades.Count; i++)
            {
                if (_barricades[i] != null)
                    escrow.RegisterOrResolveBarricadeIndex(_barricades[i].SocketId);
            }
        }

        private static void CopyStationList<T>(List<T> target, IReadOnlyList<T> source) where T : class
        {
            target.Clear();
            if (source == null)
                return;

            for (int i = 0; i < source.Count; i++)
            {
                T item = source[i];
                if (item != null && !target.Contains(item))
                    target.Add(item);
            }
        }
    }
}
