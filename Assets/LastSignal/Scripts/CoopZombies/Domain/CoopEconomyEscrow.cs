using System;
using System.Collections.Generic;
using System.Globalization;

namespace LastSignal.CoopZombies.Domain
{
    public enum TransactionStatus
    {
        Committed = 0,
        Success = Committed,
        DuplicateIgnored = 1,
        DuplicateCommand = DuplicateIgnored,
        InsufficientFunds = 2,
        PowerOffline = 3,
        AlreadyOwned = 4,
        PerkSlotsFull = 5,
        ZoneAlreadyUnlocked = 6,
        BarricadeFull = 7,
        InvalidState = 8,
        UnauthorizedSlot = 9,
        TargetLocked = 10
    }

    public enum CoopEconomyActionType : byte
    {
        None = 0,
        SpendSignalPoints = 1,
        UnlockZoneDoor = 2,
        ActivatePowerGrid = 3,
        PurchasePerk = 4,
        PurchaseOverclock = 5,
        PurchaseAmmoMod = 6,
        PurchaseArmorPlates = 7,
        CraftLethalEquipment = 8,
        ConsumeLethalEquipment = 9,
        CraftNoiseDecoy = 10,
        ConsumeNoiseDecoy = 11,
        PurchaseSoloSelfRevive = 12,
        ConsumeSoloSelfRevive = 13,
        RepairBarricade = 14,
        ActivateArenaTrap = 15,
        BuyWallWeapon = 16,
        RollSupplyBox = 17,
        ClaimSupplyBox = 18,
        ReviveTeammate = 19,
        SpendSalvage = 20,
        ClaimQuestWonderWeapon = 21
    }

    public readonly struct CoopEconomyTransactionReceipt
    {
        public CommandId CommandId { get; }
        public byte ActionType { get; }
        public int TargetId { get; }
        public byte PlayerSlot { get; }
        public TransactionStatus Status { get; }
        public int SignalPointsDelta { get; }
        public int SalvageDelta { get; }
        public int ResultingSignalPoints { get; }
        public int ResultingSalvage { get; }
        public int AuxResultData { get; }
        public uint LedgerRevision { get; }
        public bool Succeeded => Status == TransactionStatus.Committed;

        public CoopEconomyTransactionReceipt(
            CommandId commandId,
            byte actionType,
            int targetId,
            byte playerSlot,
            TransactionStatus status,
            int signalPointsDelta,
            int salvageDelta,
            int resultingSignalPoints,
            int resultingSalvage,
            int auxResultData,
            uint ledgerRevision)
        {
            CommandId = commandId;
            ActionType = actionType;
            TargetId = targetId;
            PlayerSlot = playerSlot;
            Status = status;
            SignalPointsDelta = signalPointsDelta;
            SalvageDelta = salvageDelta;
            ResultingSignalPoints = resultingSignalPoints < 0 ? 0 : resultingSignalPoints;
            ResultingSalvage = resultingSalvage < 0 ? 0 : resultingSalvage;
            AuxResultData = auxResultData;
            LedgerRevision = ledgerRevision;
        }
    }

    public readonly struct CoopReplicatedPlayerLedger : IEquatable<CoopReplicatedPlayerLedger>
    {
        public const byte FlagDowned = 1 << 0;
        public const byte FlagDead = 1 << 1;
        public const byte FlagPowerGridOnline = 1 << 2;
        public const byte FlagRegistered = 1 << 3;

        public byte PlayerSlot { get; }
        public int SignalPoints { get; }
        public int Salvage { get; }
        public ushort BarricadeSpEarnedThisWave { get; }
        public byte ActivePerksMask { get; }
        public byte MaxPerkSlots { get; }
        public byte WeaponOverclockTier { get; }
        public byte WeaponAmmoMod { get; }
        public byte NoiseDecoyCharges { get; }
        public byte LethalTypeAndCharges { get; }
        public byte SelfReviveChargesAndTotal { get; }
        public byte StateFlags { get; }
        public uint LedgerRevision { get; }

        public bool IsRegistered => PlayerSlot >= 1 && PlayerSlot <= 4 && (StateFlags & FlagRegistered) != 0;
        public bool IsDowned => (StateFlags & FlagDowned) != 0;
        public bool IsDead => (StateFlags & FlagDead) != 0;
        public bool PowerGridOnline => (StateFlags & FlagPowerGridOnline) != 0;
        public LethalEquipmentType LethalType => (LethalEquipmentType)((LethalTypeAndCharges >> 4) & 0x0F);
        public int LethalCharges => LethalTypeAndCharges & 0x0F;
        public int SelfReviveCharges => SelfReviveChargesAndTotal & 0x0F;
        public int TotalSelfRevivesOwned => (SelfReviveChargesAndTotal >> 4) & 0x0F;
        public OverclockTier OverclockTier => WeaponOverclockTier <= (byte)OverclockTier.Tier3
            ? (OverclockTier)WeaponOverclockTier
            : OverclockTier.Tier0;
        public AmmoModType AmmoMod => WeaponAmmoMod <= (byte)AmmoModType.ArmorShred
            ? (AmmoModType)WeaponAmmoMod
            : AmmoModType.None;

        public CoopReplicatedPlayerLedger(
            byte playerSlot,
            int signalPoints,
            int salvage,
            ushort barricadeSpEarnedThisWave,
            byte activePerksMask,
            byte maxPerkSlots,
            byte weaponOverclockTier,
            byte weaponAmmoMod,
            byte noiseDecoyCharges,
            byte lethalTypeAndCharges,
            byte selfReviveChargesAndTotal,
            byte stateFlags,
            uint ledgerRevision)
        {
            PlayerSlot = playerSlot;
            SignalPoints = signalPoints < 0 ? 0 : signalPoints;
            Salvage = salvage < 0 ? 0 : salvage;
            BarricadeSpEarnedThisWave = barricadeSpEarnedThisWave;
            ActivePerksMask = activePerksMask;
            MaxPerkSlots = maxPerkSlots < BalanceCatalog.DefaultMaxPerkSlots
                ? (byte)BalanceCatalog.DefaultMaxPerkSlots
                : maxPerkSlots;
            WeaponOverclockTier = weaponOverclockTier <= (byte)OverclockTier.Tier3
                ? weaponOverclockTier
                : (byte)OverclockTier.Tier0;
            WeaponAmmoMod = weaponAmmoMod <= (byte)AmmoModType.ArmorShred
                ? weaponAmmoMod
                : (byte)AmmoModType.None;
            NoiseDecoyCharges = noiseDecoyCharges;
            LethalTypeAndCharges = lethalTypeAndCharges;
            SelfReviveChargesAndTotal = selfReviveChargesAndTotal;
            StateFlags = stateFlags;
            LedgerRevision = ledgerRevision;
        }

        public static byte EncodePerksMask(IReadOnlyList<PerkType> perks)
        {
            if (perks == null)
                return 0;

            byte mask = 0;
            for (int i = 0; i < perks.Count; i++)
            {
                int idx = (int)perks[i];
                if (idx >= 0 && idx < 8)
                    mask |= (byte)(1 << idx);
            }
            return mask;
        }

        public static CoopReplicatedPlayerLedger FromLedger(
            PlayerMatchLedger ledger,
            bool powerGridOnline,
            uint ledgerRevision)
        {
            if (ledger == null)
                return default;

            byte perksMask = EncodePerksMask(ledger.ActivePerks);
            byte maxPerks = (byte)Math.Max(BalanceCatalog.DefaultMaxPerkSlots, Math.Min(255, ledger.MaxPerkSlots));
            int clampedBarricadeSp = Math.Max(0, Math.Min(ushort.MaxValue, ledger.BarricadeSpEarnedThisWave));
            byte decoy = (byte)Math.Max(0, Math.Min(255, ledger.NoiseDecoyCharges));
            int lethalCharges = Math.Max(0, Math.Min(15, ledger.LethalCharges));
            byte lethalPacked = (byte)((((int)ledger.LethalType & 0x0F) << 4) | lethalCharges);
            int selfCharges = Math.Max(0, Math.Min(15, ledger.SelfReviveCharges));
            int selfTotal = Math.Max(0, Math.Min(15, ledger.TotalSelfRevivesOwnedThisMatch));
            byte selfPacked = (byte)((selfTotal << 4) | selfCharges);

            byte flags = FlagRegistered;
            if (ledger.IsDowned) flags |= FlagDowned;
            if (ledger.IsDead) flags |= FlagDead;
            if (powerGridOnline) flags |= FlagPowerGridOnline;

            return new CoopReplicatedPlayerLedger(
                (byte)ledger.PlayerId.Slot,
                ledger.SignalPoints,
                ledger.Salvage,
                (ushort)clampedBarricadeSp,
                perksMask,
                maxPerks,
                (byte)ledger.WeaponOverclockTier,
                (byte)ledger.WeaponAmmoMod,
                decoy,
                lethalPacked,
                selfPacked,
                flags,
                ledgerRevision);
        }

        public bool Equals(CoopReplicatedPlayerLedger other)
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
                && StateFlags == other.StateFlags
                && LedgerRevision == other.LedgerRevision;
        }

        public override bool Equals(object obj) => obj is CoopReplicatedPlayerLedger other && Equals(other);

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
                hash = (hash * 397) ^ (int)LedgerRevision;
                return hash;
            }
        }

        public static bool operator ==(CoopReplicatedPlayerLedger left, CoopReplicatedPlayerLedger right) => left.Equals(right);
        public static bool operator !=(CoopReplicatedPlayerLedger left, CoopReplicatedPlayerLedger right) => !left.Equals(right);
    }

    /// <summary>
    /// Deterministic bitmask codec for Ash Creek station zones (bits 0..5) and dynamic/fallback zones (bits 6..31).
    /// </summary>
    public static class CoopStationZoneMaskCodec
    {
        public const int MaxZoneBits = 32;
        public const int CanonicalNamedZoneCount = 6;

        private static readonly string[] CanonicalZoneNames = BuildCanonicalZoneNames();
        private static readonly ZoneId[] CanonicalZoneIds = BuildCanonicalZoneIds(CanonicalZoneNames);

        private static string[] BuildCanonicalZoneNames()
        {
            var names = new string[MaxZoneBits];
            names[0] = "courtyard";
            names[1] = "north_yard";
            names[2] = "east_armory";
            names[3] = "west_bunker";
            names[4] = "power_substation";
            names[5] = "helipad";
            for (int i = CanonicalNamedZoneCount; i < MaxZoneBits; i++)
                names[i] = string.Format(CultureInfo.InvariantCulture, "zone_{0}", i);
            return names;
        }

        private static ZoneId[] BuildCanonicalZoneIds(string[] names)
        {
            var ids = new ZoneId[MaxZoneBits];
            for (int i = 0; i < MaxZoneBits; i++)
                ids[i] = new ZoneId(names[i]);
            return ids;
        }

        public static bool TryGetCanonicalBit(string zoneId, out int bitIndex)
        {
            if (string.IsNullOrWhiteSpace(zoneId))
            {
                bitIndex = -1;
                return false;
            }

            string trimmed = zoneId.Trim();
            for (int i = 0; i < MaxZoneBits; i++)
            {
                if (string.Equals(trimmed, CanonicalZoneNames[i], StringComparison.Ordinal))
                {
                    bitIndex = i;
                    return true;
                }
            }

            bitIndex = -1;
            return false;
        }

        public static bool TryGetCanonicalBit(ZoneId zoneId, out int bitIndex)
        {
            return TryGetCanonicalBit(zoneId.Value, out bitIndex);
        }

        public static bool TryGetCanonicalZoneId(int bitIndex, out ZoneId zoneId)
        {
            if (bitIndex < 0 || bitIndex >= MaxZoneBits)
            {
                zoneId = default;
                return false;
            }

            zoneId = CanonicalZoneIds[bitIndex];
            return true;
        }

        public static uint SetZoneBit(uint mask, int bitIndex)
        {
            if (bitIndex < 0 || bitIndex >= MaxZoneBits)
                return mask;
            return mask | (1u << bitIndex);
        }

        public static uint ClearZoneBit(uint mask, int bitIndex)
        {
            if (bitIndex < 0 || bitIndex >= MaxZoneBits)
                return mask;
            return mask & ~(1u << bitIndex);
        }

        public static bool IsBitSet(uint mask, int bitIndex)
        {
            if (bitIndex < 0 || bitIndex >= MaxZoneBits)
                return false;
            return (mask & (1u << bitIndex)) != 0u;
        }
    }

    /// <summary>
    /// Deterministic mapping for up to 16 barricade window sockets ("win_01".."win_16" -> 0..15).
    /// </summary>
    public static class CoopBarricadeSocketIndexMap
    {
        public const int MaxTrackedBarricades = 16;

        private static readonly string[] CanonicalSocketNames = BuildCanonicalSocketNames();
        private static readonly SocketId[] CanonicalSocketIds = BuildCanonicalSocketIds(CanonicalSocketNames);

        private static string[] BuildCanonicalSocketNames()
        {
            var names = new string[MaxTrackedBarricades];
            for (int i = 0; i < MaxTrackedBarricades; i++)
                names[i] = string.Format(CultureInfo.InvariantCulture, "win_{0:D2}", i + 1);
            return names;
        }

        private static SocketId[] BuildCanonicalSocketIds(string[] names)
        {
            var ids = new SocketId[MaxTrackedBarricades];
            for (int i = 0; i < MaxTrackedBarricades; i++)
                ids[i] = new SocketId(names[i]);
            return ids;
        }

        public static bool TryGetCanonicalIndex(SocketId socketId, out int index)
        {
            if (string.IsNullOrWhiteSpace(socketId.Value))
            {
                index = -1;
                return false;
            }

            string trimmed = socketId.Value.Trim();
            for (int i = 0; i < MaxTrackedBarricades; i++)
            {
                if (string.Equals(trimmed, CanonicalSocketNames[i], StringComparison.Ordinal))
                {
                    index = i;
                    return true;
                }
            }

            index = -1;
            return false;
        }

        public static bool TryGetCanonicalSocketId(int index, out SocketId socketId)
        {
            if (index < 0 || index >= MaxTrackedBarricades)
            {
                socketId = default;
                return false;
            }

            socketId = CanonicalSocketIds[index];
            return true;
        }
    }

    /// <summary>
    /// Compact 14-byte replicated snapshot of up to 16 barricade plank counts (4-bit nibbles, 0..6 planks).
    /// </summary>
    public readonly struct CoopBarricadeStateSnapshot : IEquatable<CoopBarricadeStateSnapshot>
    {
        public ulong PackedPlankNibbles { get; }
        public ushort RegisteredMask { get; }
        public uint Revision { get; }

        public CoopBarricadeStateSnapshot(ulong packedPlankNibbles, ushort registeredMask, uint revision)
        {
            PackedPlankNibbles = SanitizeNibbles(packedPlankNibbles);
            RegisteredMask = registeredMask;
            Revision = revision;
        }

        private static ulong SanitizeNibbles(ulong rawPacked)
        {
            ulong sanitized = 0UL;
            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                int shift = i * 4;
                int nibble = (int)((rawPacked >> shift) & 0xFUL);
                int clamped = nibble > BalanceCatalog.MaxBarricadePlanks ? BalanceCatalog.MaxBarricadePlanks : nibble;
                sanitized |= ((ulong)(uint)clamped << shift);
            }
            return sanitized;
        }

        public bool IsRegistered(int index)
        {
            if (index < 0 || index >= CoopBarricadeSocketIndexMap.MaxTrackedBarricades)
                return false;
            return (RegisteredMask & (1 << index)) != 0;
        }

        public int GetPlanks(int index)
        {
            return UnpackPlanks(PackedPlankNibbles, index);
        }

        public static ulong PackPlanks(ulong currentPacked, int index, int planks)
        {
            if (index < 0 || index >= CoopBarricadeSocketIndexMap.MaxTrackedBarricades)
                return currentPacked;

            int clamped = Math.Max(0, Math.Min(BalanceCatalog.MaxBarricadePlanks, planks));
            int shift = index * 4;
            ulong clearMask = ~(0xFUL << shift);
            return (currentPacked & clearMask) | ((ulong)(uint)clamped << shift);
        }

        public static int UnpackPlanks(ulong packed, int index)
        {
            if (index < 0 || index >= CoopBarricadeSocketIndexMap.MaxTrackedBarricades)
                return 0;

            int nibble = (int)((packed >> (index * 4)) & 0xFUL);
            return nibble > BalanceCatalog.MaxBarricadePlanks ? BalanceCatalog.MaxBarricadePlanks : nibble;
        }

        public bool Equals(CoopBarricadeStateSnapshot other)
        {
            return PackedPlankNibbles == other.PackedPlankNibbles
                && RegisteredMask == other.RegisteredMask
                && Revision == other.Revision;
        }

        public override bool Equals(object obj) => obj is CoopBarricadeStateSnapshot other && Equals(other);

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

        public static bool operator ==(CoopBarricadeStateSnapshot left, CoopBarricadeStateSnapshot right) => left.Equals(right);
        public static bool operator !=(CoopBarricadeStateSnapshot left, CoopBarricadeStateSnapshot right) => !left.Equals(right);
    }

    public enum CombatRewardType
    {
        Hit = 0,
        BodyKill = 1,
        HeadshotKill = 2,
        MeleeKill = 3,
        ReviveTeammate = 4,
        RelayQuestStep = 5,
        HeadPopBonus = 6
    }

    public enum LethalEquipmentType : byte
    {
        FragGrenade = 0,
        Molotov = 1
    }

    public readonly struct TransactionResult
    {
        public TransactionStatus Status { get; }
        public int SignalPointsDelta { get; }
        public int SalvageDelta { get; }
        public bool Succeeded => Status == TransactionStatus.Committed;

        public TransactionResult(TransactionStatus status, int signalPointsDelta = 0, int salvageDelta = 0)
        {
            Status = status;
            SignalPointsDelta = signalPointsDelta;
            SalvageDelta = salvageDelta;
        }
    }

    public enum PlayerVitalState : byte
    {
        Alive = 0,
        Downed = 1,
        DeadSpectator = 2
    }

    public sealed class PlayerMatchLedger
    {
        public MatchPlayerId PlayerId { get; }
        public int SignalPoints { get; internal set; }
        public int Salvage { get; internal set; }
        public int BarricadeSpEarnedThisWave { get; internal set; }
        public int MaxPerkSlots { get; internal set; } = BalanceCatalog.DefaultMaxPerkSlots;
        public OverclockTier WeaponOverclockTier { get; internal set; } = OverclockTier.Tier0;
        public AmmoModType WeaponAmmoMod { get; internal set; } = AmmoModType.None;
        public bool IsDowned { get; internal set; }
        public bool IsDead { get; internal set; }
        public PlayerVitalState VitalState => IsDead
            ? PlayerVitalState.DeadSpectator
            : (IsDowned ? PlayerVitalState.Downed : PlayerVitalState.Alive);
        public float DownedElapsedSeconds { get; internal set; }
        public float DownedRemainingSeconds => IsDowned && !IsDead
            ? Math.Max(0f, BalanceCatalog.DownedBleedoutSeconds - DownedElapsedSeconds)
            : 0f;
        public bool IsInDownedGraceWindow => IsDowned && !IsDead && DownedElapsedSeconds < BalanceCatalog.DownedGraceBeforeDecaySeconds;
        public int PerksDecayedCount { get; internal set; }
        public PerkType LastDecayedPerk { get; internal set; }
        public bool HasLastDecayedPerk { get; internal set; }
        public int NoiseDecoyCharges { get; internal set; }
        public LethalEquipmentType LethalType { get; internal set; } = LethalEquipmentType.FragGrenade;
        public int LethalCharges { get; internal set; } = BalanceCatalog.LethalMaxCharges;
        public int SelfReviveCharges { get; internal set; } = BalanceCatalog.SoloSelfReviveStartCharges;
        public int TotalSelfRevivesOwnedThisMatch { get; internal set; } = BalanceCatalog.SoloSelfReviveStartCharges;
        public int Kills { get; internal set; }
        public int Headshots { get; internal set; }
        public int Revives { get; internal set; }
        public int PingMs { get; internal set; }

        private readonly List<PerkType> _activePerks = new List<PerkType>(BalanceCatalog.ExpandedMaxPerkSlots);
        public IReadOnlyList<PerkType> ActivePerks => _activePerks;

        public PlayerMatchLedger(MatchPlayerId playerId, int startingSp = 500)
        {
            PlayerId = playerId;
            SignalPoints = startingSp;
        }

        public bool HasPerk(PerkType perk) => _activePerks.Contains(perk);
        internal void AddPerk(PerkType perk) => _activePerks.Add(perk);

        internal bool RemoveLastPerk() => TryRemoveLastPerk(out _);

        internal bool TryRemoveLastPerk(out PerkType removed)
        {
            if (_activePerks.Count == 0)
            {
                removed = default;
                return false;
            }
            int lastIdx = _activePerks.Count - 1;
            removed = _activePerks[lastIdx];
            _activePerks.RemoveAt(lastIdx);
            return true;
        }

        /// <summary>
        /// Advances 45s Downed bleedout and 15s grace + 10s LIFO perk decay (REQ-SUR-001).
        /// Pauses completely when isBeingRevived is true. Returns number of perks removed in this step.
        /// </summary>
        public int AdvanceDownedDecay(float deltaSeconds, bool isBeingRevived)
        {
            if (deltaSeconds < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds))
                return 0;
            if (isBeingRevived || !IsDowned || IsDead)
                return 0;

            int perksLost = 0;
            DownedElapsedSeconds += deltaSeconds;

            if (DownedElapsedSeconds >= BalanceCatalog.DownedGraceBeforeDecaySeconds)
            {
                float overGrace = DownedElapsedSeconds - BalanceCatalog.DownedGraceBeforeDecaySeconds;
                int expectedDecayed = 1 + (int)Math.Floor((overGrace + 1e-5f) / BalanceCatalog.DownedPerkDecayIntervalSeconds);
                while (PerksDecayedCount < expectedDecayed)
                {
                    if (TryRemoveLastPerk(out PerkType removed))
                    {
                        LastDecayedPerk = removed;
                        HasLastDecayedPerk = true;
                        perksLost++;
                    }
                    PerksDecayedCount++;
                }
            }

            if (DownedElapsedSeconds >= BalanceCatalog.DownedBleedoutSeconds)
            {
                DownedElapsedSeconds = BalanceCatalog.DownedBleedoutSeconds;
                IsDowned = false;
                IsDead = true;
                while (TryRemoveLastPerk(out PerkType removed))
                {
                    LastDecayedPerk = removed;
                    HasLastDecayedPerk = true;
                    perksLost++;
                }
            }

            return perksLost;
        }

        public void CompleteRevive()
        {
            IsDowned = false;
            DownedElapsedSeconds = 0f;
            PerksDecayedCount = 0;
            HasLastDecayedPerk = false;
        }

        public void RecordKill(bool isHeadshot)
        {
            Kills++;
            if (isHeadshot)
                Headshots++;
        }

        public void RecordRevive()
        {
            Revives++;
        }

        public void SetPingMs(int pingMs)
        {
            PingMs = pingMs < 0 ? 0 : pingMs;
        }

        internal bool PrepareForIntermissionRespawn(int minSignalPointsFloor = 500)
        {
            if (!IsDead)
                return false;

            IsDead = false;
            IsDowned = false;
            DownedElapsedSeconds = 0f;
            PerksDecayedCount = 0;
            HasLastDecayedPerk = false;
            _activePerks.Clear();
            WeaponOverclockTier = OverclockTier.Tier0;
            WeaponAmmoMod = AmmoModType.None;
            if (SignalPoints < minSignalPointsFloor)
                SignalPoints = minSignalPointsFloor;
            return true;
        }

        internal void ReplacePerksFromMask(byte perksMask)
        {
            _activePerks.Clear();
            int maxAllowed = Math.Max(BalanceCatalog.DefaultMaxPerkSlots, Math.Min(BalanceCatalog.ExpandedMaxPerkSlots, MaxPerkSlots));
            for (int i = 0; i < 8 && _activePerks.Count < maxAllowed; i++)
            {
                if ((perksMask & (1 << i)) != 0)
                    _activePerks.Add((PerkType)i);
            }
        }

        public void Reset(int startingSp)
        {
            SignalPoints = startingSp;
            Salvage = 0;
            BarricadeSpEarnedThisWave = 0;
            MaxPerkSlots = BalanceCatalog.DefaultMaxPerkSlots;
            WeaponOverclockTier = OverclockTier.Tier0;
            WeaponAmmoMod = AmmoModType.None;
            IsDowned = false;
            IsDead = false;
            DownedElapsedSeconds = 0f;
            PerksDecayedCount = 0;
            HasLastDecayedPerk = false;
            NoiseDecoyCharges = 0;
            LethalType = LethalEquipmentType.FragGrenade;
            LethalCharges = BalanceCatalog.LethalMaxCharges;
            SelfReviveCharges = BalanceCatalog.SoloSelfReviveStartCharges;
            TotalSelfRevivesOwnedThisMatch = BalanceCatalog.SoloSelfReviveStartCharges;
            Kills = 0;
            Headshots = 0;
            Revives = 0;
            PingMs = 0;
            _activePerks.Clear();
        }

        internal void Reset(int startingSp, bool isSoloMatch)
        {
            Reset(startingSp);
            SelfReviveCharges = isSoloMatch ? BalanceCatalog.SoloSelfReviveStartCharges : 0;
            TotalSelfRevivesOwnedThisMatch = SelfReviveCharges;
        }
    }

    /// <summary>
    /// Host-Authoritative Idempotent Escrow Engine for SP, Salvage, Zone Doors, Power Grid,
    /// Barricades, Field Perks, Overclock Workbench, and Downed Perk Decay (LS-DOC-04/08/09/14).
    /// </summary>
    public sealed class CoopEconomyEscrow
    {
        public const int DefaultZoneDoorCostSp = 1000;

        private readonly BalanceCatalog _catalog;
        private readonly Dictionary<MatchPlayerId, PlayerMatchLedger> _players =
            new Dictionary<MatchPlayerId, PlayerMatchLedger>();
        private readonly HashSet<CommandId> _processedCommands = new HashSet<CommandId>();
        private readonly HashSet<ZoneId> _unlockedZones = new HashSet<ZoneId>();
        private readonly Dictionary<SocketId, int> _barricadePlanks = new Dictionary<SocketId, int>();
        private readonly List<SocketId> _barricadeKeysScratch = new List<SocketId>(32);
        private readonly Dictionary<ZoneId, int> _zoneToBit = new Dictionary<ZoneId, int>();
        private readonly ZoneId[] _bitToZone = new ZoneId[CoopStationZoneMaskCodec.MaxZoneBits];
        private readonly bool[] _bitOccupied = new bool[CoopStationZoneMaskCodec.MaxZoneBits];
        private readonly List<ZoneId> _zoneScratch = new List<ZoneId>(CoopStationZoneMaskCodec.MaxZoneBits);
        private readonly Dictionary<SocketId, int> _socketToIndex = new Dictionary<SocketId, int>();
        private readonly SocketId[] _indexToSocket = new SocketId[CoopBarricadeSocketIndexMap.MaxTrackedBarricades];
        private readonly bool[] _socketOccupied = new bool[CoopBarricadeSocketIndexMap.MaxTrackedBarricades];
        private readonly long[] _highestCommittedSequence = new long[5];
        private uint _ledgerRevision;
        private uint _lastAppliedRemoteRevision;

        public bool PowerGridOnline { get; private set; }
        public IReadOnlyCollection<ZoneId> UnlockedZones => _unlockedZones;
        public uint LedgerRevision => _ledgerRevision;
        public long TotalCommittedTransactions { get; private set; }
        public long TotalDuplicateCommandsRejected { get; private set; }
        public long TotalRejectedTransactions { get; private set; }

        public CoopEconomyEscrow(BalanceCatalog catalog)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public bool IsCommandProcessed(CommandId commandId)
        {
            return commandId.IsValid && _processedCommands.Contains(commandId);
        }

        public long GetHighestCommittedSequence(int playerSlot)
        {
            if (playerSlot < 0 || playerSlot >= _highestCommittedSequence.Length)
                return 0L;
            return _highestCommittedSequence[playerSlot];
        }

        public void RecordDuplicateCommandRejected()
        {
            TotalDuplicateCommandsRejected++;
        }

        public void RecordExternalRejection()
        {
            TotalRejectedTransactions++;
        }

        public bool ValidateZeroNegativeBalances()
        {
            foreach (var ledger in _players.Values)
            {
                if (ledger.SignalPoints < 0 ||
                    ledger.Salvage < 0 ||
                    ledger.NoiseDecoyCharges < 0 ||
                    ledger.LethalCharges < 0 ||
                    ledger.SelfReviveCharges < 0 ||
                    ledger.BarricadeSpEarnedThisWave < 0)
                {
                    return false;
                }
            }
            return true;
        }

        public CoopReplicatedPlayerLedger CapturePlayerLedgerSnapshot(MatchPlayerId playerId)
        {
            if (!_players.TryGetValue(playerId, out var ledger))
                return default;
            return CoopReplicatedPlayerLedger.FromLedger(ledger, PowerGridOnline, _ledgerRevision);
        }

        public int CaptureAllPlayerLedgerSnapshots(Span<CoopReplicatedPlayerLedger> destination)
        {
            int written = 0;
            for (int slot = 1; slot <= 4 && written < destination.Length; slot++)
            {
                var pid = new MatchPlayerId(slot);
                if (_players.TryGetValue(pid, out var ledger))
                {
                    destination[written++] = CoopReplicatedPlayerLedger.FromLedger(ledger, PowerGridOnline, _ledgerRevision);
                }
            }
            return written;
        }

        public bool ApplyAuthoritativeLedgerSnapshot(in CoopReplicatedPlayerLedger snapshot, bool force = false)
        {
            if (snapshot.PlayerSlot < 1 || snapshot.PlayerSlot > 4)
                return false;

            if (!force && snapshot.LedgerRevision != 0u && snapshot.LedgerRevision < _lastAppliedRemoteRevision)
                return false;

            var pid = new MatchPlayerId(snapshot.PlayerSlot);
            if (!snapshot.IsRegistered)
            {
                _players.Remove(pid);
                if (snapshot.LedgerRevision > _lastAppliedRemoteRevision)
                    _lastAppliedRemoteRevision = snapshot.LedgerRevision;
                if (snapshot.LedgerRevision > _ledgerRevision)
                    _ledgerRevision = snapshot.LedgerRevision;
                return true;
            }

            if (!_players.TryGetValue(pid, out var ledger))
            {
                ledger = new PlayerMatchLedger(pid, snapshot.SignalPoints);
                _players[pid] = ledger;
            }

            ledger.SignalPoints = Math.Max(0, snapshot.SignalPoints);
            ledger.Salvage = Math.Max(0, snapshot.Salvage);
            ledger.BarricadeSpEarnedThisWave = snapshot.BarricadeSpEarnedThisWave;
            ledger.MaxPerkSlots = Math.Max(BalanceCatalog.DefaultMaxPerkSlots, (int)snapshot.MaxPerkSlots);
            ledger.WeaponOverclockTier = snapshot.OverclockTier;
            ledger.WeaponAmmoMod = snapshot.AmmoMod;
            ledger.IsDowned = snapshot.IsDowned;
            ledger.IsDead = snapshot.IsDead;
            ledger.NoiseDecoyCharges = snapshot.NoiseDecoyCharges;
            ledger.LethalType = snapshot.LethalType;
            ledger.LethalCharges = snapshot.LethalCharges;
            ledger.SelfReviveCharges = snapshot.SelfReviveCharges;
            ledger.TotalSelfRevivesOwnedThisMatch = snapshot.TotalSelfRevivesOwned;
            ledger.ReplacePerksFromMask(snapshot.ActivePerksMask);

            PowerGridOnline = snapshot.PowerGridOnline;
            if (snapshot.LedgerRevision > _lastAppliedRemoteRevision)
                _lastAppliedRemoteRevision = snapshot.LedgerRevision;
            if (snapshot.LedgerRevision > _ledgerRevision)
                _ledgerRevision = snapshot.LedgerRevision;
            return true;
        }

        public void SyncAuthoritativeUnlockedZone(ZoneId zoneId)
        {
            RegisterOrResolveZoneBit(zoneId);
            if (_unlockedZones.Add(zoneId))
                _ledgerRevision++;
        }

        public int RegisterOrResolveZoneBit(ZoneId zoneId)
        {
            if (string.IsNullOrWhiteSpace(zoneId.Value))
                return -1;

            if (_zoneToBit.TryGetValue(zoneId, out int existingBit))
                return existingBit;

            if (CoopStationZoneMaskCodec.TryGetCanonicalBit(zoneId, out int canonicalBit))
            {
                if (!_bitOccupied[canonicalBit] || _bitToZone[canonicalBit] == zoneId)
                {
                    _bitOccupied[canonicalBit] = true;
                    _bitToZone[canonicalBit] = zoneId;
                    _zoneToBit[zoneId] = canonicalBit;
                    return canonicalBit;
                }
            }

            for (int i = CoopStationZoneMaskCodec.CanonicalNamedZoneCount; i < CoopStationZoneMaskCodec.MaxZoneBits; i++)
            {
                if (!_bitOccupied[i])
                {
                    _bitOccupied[i] = true;
                    _bitToZone[i] = zoneId;
                    _zoneToBit[zoneId] = i;
                    return i;
                }
            }

            return -1;
        }

        public uint CaptureUnlockedZonesMask()
        {
            uint mask = 0u;
            foreach (ZoneId zoneId in _unlockedZones)
            {
                int bit = RegisterOrResolveZoneBit(zoneId);
                if (bit >= 0)
                    mask = CoopStationZoneMaskCodec.SetZoneBit(mask, bit);
            }
            return mask;
        }

        public bool ApplyAuthoritativeUnlockedZonesMask(uint mask)
        {
            _zoneScratch.Clear();
            for (int i = 0; i < CoopStationZoneMaskCodec.MaxZoneBits; i++)
            {
                if (!CoopStationZoneMaskCodec.IsBitSet(mask, i))
                    continue;

                ZoneId resolved;
                if (_bitOccupied[i])
                {
                    resolved = _bitToZone[i];
                }
                else if (CoopStationZoneMaskCodec.TryGetCanonicalZoneId(i, out ZoneId canonical))
                {
                    resolved = canonical;
                    RegisterOrResolveZoneBit(resolved);
                }
                else
                {
                    continue;
                }

                if (!_zoneScratch.Contains(resolved))
                    _zoneScratch.Add(resolved);
            }

            bool changed = _zoneScratch.Count != _unlockedZones.Count;
            if (!changed)
            {
                for (int i = 0; i < _zoneScratch.Count; i++)
                {
                    if (!_unlockedZones.Contains(_zoneScratch[i]))
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed)
                return false;

            _unlockedZones.Clear();
            for (int i = 0; i < _zoneScratch.Count; i++)
                _unlockedZones.Add(_zoneScratch[i]);
            _ledgerRevision++;
            return true;
        }

        public void SetAuthoritativePowerGridOnline(bool online)
        {
            if (PowerGridOnline != online)
            {
                PowerGridOnline = online;
                _ledgerRevision++;
            }
        }

        private bool TryValidateCommand(CommandId commandId, out TransactionStatus failureStatus)
        {
            if (!commandId.IsValid)
            {
                TotalRejectedTransactions++;
                failureStatus = TransactionStatus.InvalidState;
                return false;
            }

            if (_processedCommands.Contains(commandId))
            {
                TotalDuplicateCommandsRejected++;
                failureStatus = TransactionStatus.DuplicateCommand;
                return false;
            }

            failureStatus = TransactionStatus.Committed;
            return true;
        }

        private TransactionStatus Reject(TransactionStatus status)
        {
            TotalRejectedTransactions++;
            return status;
        }

        private TransactionResult RejectResult(TransactionStatus status)
        {
            TotalRejectedTransactions++;
            return new TransactionResult(status);
        }

        private void CommitCommand(CommandId commandId)
        {
            _processedCommands.Add(commandId);
            if (commandId.PlayerSlot >= 0 &&
                commandId.PlayerSlot < _highestCommittedSequence.Length &&
                commandId.Sequence > _highestCommittedSequence[commandId.PlayerSlot])
            {
                _highestCommittedSequence[commandId.PlayerSlot] = commandId.Sequence;
            }
            TotalCommittedTransactions++;
            _ledgerRevision++;
        }

        private static int SafeAddNonNegative(int current, int delta)
        {
            long sum = (long)Math.Max(0, current) + delta;
            if (sum <= 0L)
                return 0;
            if (sum >= int.MaxValue)
                return int.MaxValue;
            return (int)sum;
        }

        public PlayerMatchLedger RegisterPlayer(MatchPlayerId playerId, int startingSp = 500)
        {
            return RegisterPlayer(playerId, startingSp, isSoloMatch: true);
        }

        public PlayerMatchLedger RegisterPlayer(MatchPlayerId playerId, int startingSp, bool isSoloMatch)
        {
            if (_players.ContainsKey(playerId))
                throw new InvalidOperationException($"Player {playerId} is already registered.");
            int clampedStartSp = Math.Max(0, startingSp);
            var ledger = new PlayerMatchLedger(playerId, clampedStartSp);
            if (!isSoloMatch)
            {
                ledger.SelfReviveCharges = 0;
                ledger.TotalSelfRevivesOwnedThisMatch = 0;
            }
            _players[playerId] = ledger;
            _ledgerRevision++;
            return ledger;
        }

        public PlayerMatchLedger GetPlayer(MatchPlayerId playerId)
        {
            if (!_players.TryGetValue(playerId, out var ledger))
                throw new KeyNotFoundException($"Player {playerId} not registered.");
            return ledger;
        }

        public bool HasPlayer(MatchPlayerId playerId)
        {
            return _players.ContainsKey(playerId);
        }

        public bool TryGetPlayer(MatchPlayerId playerId, out PlayerMatchLedger ledger)
        {
            return _players.TryGetValue(playerId, out ledger);
        }

        public bool UnregisterPlayer(MatchPlayerId playerId)
        {
            if (_players.Remove(playerId))
            {
                _ledgerRevision++;
                return true;
            }
            return false;
        }

        public int RegisterOrResolveBarricadeIndex(SocketId socketId)
        {
            if (string.IsNullOrWhiteSpace(socketId.Value))
                return -1;

            if (_socketToIndex.TryGetValue(socketId, out int existingIndex))
                return existingIndex;

            if (CoopBarricadeSocketIndexMap.TryGetCanonicalIndex(socketId, out int canonicalIndex))
            {
                if (!_socketOccupied[canonicalIndex] || _indexToSocket[canonicalIndex] == socketId)
                {
                    _socketOccupied[canonicalIndex] = true;
                    _indexToSocket[canonicalIndex] = socketId;
                    _socketToIndex[socketId] = canonicalIndex;
                    return canonicalIndex;
                }
            }

            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                if (!_socketOccupied[i])
                {
                    _socketOccupied[i] = true;
                    _indexToSocket[i] = socketId;
                    _socketToIndex[socketId] = i;
                    return i;
                }
            }

            return -1;
        }

        public void RegisterBarricade(SocketId socketId, int initialPlanks = BalanceCatalog.MaxBarricadePlanks)
        {
            int clamped = Math.Max(0, Math.Min(BalanceCatalog.MaxBarricadePlanks, initialPlanks));
            _barricadePlanks[socketId] = clamped;
            RegisterOrResolveBarricadeIndex(socketId);
        }

        public int GetBarricadePlanks(SocketId socketId)
        {
            return _barricadePlanks.TryGetValue(socketId, out int count) ? count : 0;
        }

        public bool DamageBarricade(SocketId socketId)
        {
            if (!_barricadePlanks.TryGetValue(socketId, out int count) || count <= 0)
                return false;
            _barricadePlanks[socketId] = count - 1;
            _ledgerRevision++;
            return true;
        }

        public bool SetAuthoritativeBarricadePlanks(SocketId socketId, int planks)
        {
            int clamped = Math.Max(0, Math.Min(BalanceCatalog.MaxBarricadePlanks, planks));
            RegisterOrResolveBarricadeIndex(socketId);
            if (_barricadePlanks.TryGetValue(socketId, out int current) && current == clamped)
                return false;

            _barricadePlanks[socketId] = clamped;
            _ledgerRevision++;
            return true;
        }

        public CoopBarricadeStateSnapshot CaptureBarricadeStateSnapshot()
        {
            ulong packed = 0UL;
            ushort registeredMask = 0;

            foreach (var kvp in _barricadePlanks)
            {
                int index = RegisterOrResolveBarricadeIndex(kvp.Key);
                if (index < 0 || index >= CoopBarricadeSocketIndexMap.MaxTrackedBarricades)
                    continue;

                registeredMask |= (ushort)(1 << index);
                packed = CoopBarricadeStateSnapshot.PackPlanks(packed, index, kvp.Value);
            }

            return new CoopBarricadeStateSnapshot(packed, registeredMask, _ledgerRevision);
        }

        public bool ApplyAuthoritativeBarricadeStateSnapshot(in CoopBarricadeStateSnapshot snapshot)
        {
            bool changed = false;

            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
            {
                if (!snapshot.IsRegistered(i))
                    continue;

                SocketId socketId;
                if (_socketOccupied[i])
                {
                    socketId = _indexToSocket[i];
                }
                else if (CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(i, out SocketId canonical))
                {
                    socketId = canonical;
                    _socketOccupied[i] = true;
                    _indexToSocket[i] = socketId;
                    _socketToIndex[socketId] = i;
                }
                else
                {
                    continue;
                }

                int targetPlanks = snapshot.GetPlanks(i);
                if (!_barricadePlanks.TryGetValue(socketId, out int currentPlanks) || currentPlanks != targetPlanks)
                {
                    _barricadePlanks[socketId] = targetPlanks;
                    changed = true;
                }
            }

            if (changed)
                _ledgerRevision++;

            return changed;
        }

        public void ResetBarricadesToMax()
        {
            RepairAllBarricadesToMax();
        }

        public void OnNewWave()
        {
            foreach (var ledger in _players.Values)
                ledger.BarricadeSpEarnedThisWave = 0;
            _ledgerRevision++;
        }

        public TransactionResult AwardCombatAction(CommandId commandId, MatchPlayerId playerId, CombatRewardType rewardType, bool doubleSignalActive)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);

            int baseSp;
            switch (rewardType)
            {
                case CombatRewardType.Hit: baseSp = BalanceCatalog.MeleeHitSpReward; break;
                case CombatRewardType.BodyKill: baseSp = BalanceCatalog.BodyKillSpReward; break;
                case CombatRewardType.HeadshotKill: baseSp = BalanceCatalog.HeadshotKillSpReward; break;
                case CombatRewardType.MeleeKill: baseSp = BalanceCatalog.MeleeKillSpReward; break;
                case CombatRewardType.ReviveTeammate: baseSp = 150; break;
                case CombatRewardType.RelayQuestStep: baseSp = BalanceCatalog.RelayRewardSp; break;
                case CombatRewardType.HeadPopBonus: baseSp = BalanceCatalog.HeadPopCritBonusSp; break;
                default: return RejectResult(TransactionStatus.InvalidState);
            }

            int awarded = doubleSignalActive ? baseSp * 2 : baseSp;
            int before = ledger.SignalPoints;
            ledger.SignalPoints = SafeAddNonNegative(before, awarded);
            int actualDelta = ledger.SignalPoints - before;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: actualDelta);
        }

        public void GrantSalvage(MatchPlayerId playerId, int amount)
        {
            if (amount <= 0) return;
            var ledger = GetPlayer(playerId);
            ledger.Salvage = SafeAddNonNegative(ledger.Salvage, amount);
            _ledgerRevision++;
        }

        public TransactionResult GrantSalvage(CommandId commandId, MatchPlayerId playerId, int amount)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (amount <= 0)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);

            int before = ledger.Salvage;
            ledger.Salvage = SafeAddNonNegative(before, amount);
            int actualDelta = ledger.Salvage - before;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, salvageDelta: actualDelta);
        }

        public TransactionResult SpendSalvage(CommandId commandId, MatchPlayerId playerId, int costSalvage)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (costSalvage < 0)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.Salvage < costSalvage)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.Salvage = Math.Max(0, ledger.Salvage - costSalvage);
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, salvageDelta: -costSalvage);
        }

        /// <summary>
        /// Host-authoritative idempotent SP deduction for Wall Buys, Ammo Refills, and Mystery Supply Box.
        /// </summary>
        public TransactionResult SpendSignalPoints(CommandId commandId, MatchPlayerId playerId, int costSp)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (costSp < 0)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < costSp)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - costSp);
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp);
        }

        public TransactionResult RefundSignalPoints(CommandId commandId, MatchPlayerId playerId, int amountSp)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (amountSp <= 0)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);

            int before = ledger.SignalPoints;
            ledger.SignalPoints = SafeAddNonNegative(before, amountSp);
            int actualDelta = ledger.SignalPoints - before;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: actualDelta);
        }

        public TransactionResult AwardPowerUpReward(CommandId commandId, MatchPlayerId playerId, int baseSp, bool doubleSignalActive)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (baseSp < 0)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);

            int awarded = doubleSignalActive ? baseSp * 2 : baseSp;
            int before = ledger.SignalPoints;
            ledger.SignalPoints = SafeAddNonNegative(before, awarded);
            int actualDelta = ledger.SignalPoints - before;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: actualDelta);
        }

        public int RepairAllBarricadesToMax()
        {
            _barricadeKeysScratch.Clear();
            foreach (var kvp in _barricadePlanks)
            {
                if (kvp.Value < BalanceCatalog.MaxBarricadePlanks)
                    _barricadeKeysScratch.Add(kvp.Key);
            }

            for (int i = 0; i < _barricadeKeysScratch.Count; i++)
                _barricadePlanks[_barricadeKeysScratch[i]] = BalanceCatalog.MaxBarricadePlanks;

            if (_barricadeKeysScratch.Count > 0)
                _ledgerRevision++;

            return _barricadeKeysScratch.Count;
        }

        public TransactionResult ActivateArenaTrap(CommandId commandId, MatchPlayerId playerId, bool powerSurgeActive)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);

            int costSp = powerSurgeActive ? 0 : BalanceCatalog.ArenaTrapCostSp;
            if (ledger.SignalPoints < costSp)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - costSp);
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp);
        }

        /// <summary>
        /// Repairs 1 plank on socketId up to 6. Awards +15 SP capped at 150 SP/wave (REQ-ECO-001),
        /// while still permitting physical plank repair after the SP cap is reached.
        /// </summary>
        public TransactionResult RepairBarricade(CommandId commandId, MatchPlayerId playerId, SocketId socketId)
        {
            return RepairBarricade(commandId, playerId, socketId, doubleSignalActive: false);
        }

        public TransactionResult RepairBarricade(CommandId commandId, MatchPlayerId playerId, SocketId socketId, bool doubleSignalActive)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_barricadePlanks.TryGetValue(socketId, out int planks))
                return RejectResult(TransactionStatus.InvalidState);
            if (planks >= BalanceCatalog.MaxBarricadePlanks)
                return RejectResult(TransactionStatus.BarricadeFull);

            _barricadePlanks[socketId] = planks + 1;

            int baseReward = doubleSignalActive ? BalanceCatalog.BarricadeRepairSpReward * 2 : BalanceCatalog.BarricadeRepairSpReward;
            int remainingCap = Math.Max(0, BalanceCatalog.BarricadeWaveSpCap - ledger.BarricadeSpEarnedThisWave);
            int spDelta = Math.Min(baseReward, remainingCap);
            ledger.BarricadeSpEarnedThisWave += spDelta;
            int before = ledger.SignalPoints;
            ledger.SignalPoints = SafeAddNonNegative(before, spDelta);
            int actualDelta = ledger.SignalPoints - before;

            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: actualDelta);
        }

        public TransactionResult UnlockZoneDoor(CommandId commandId, MatchPlayerId playerId, ZoneId zoneId, int costSp)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (costSp < 0)
                return RejectResult(TransactionStatus.InvalidState);
            if (_unlockedZones.Contains(zoneId))
                return RejectResult(TransactionStatus.ZoneAlreadyUnlocked);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < costSp)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - costSp);
            _unlockedZones.Add(zoneId);
            RegisterOrResolveZoneBit(zoneId);
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp);
        }

        public TransactionResult ActivatePowerGrid(CommandId commandId, MatchPlayerId playerId, int costSp = BalanceCatalog.GeneratorActivationCostSp)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (costSp < 0)
                return RejectResult(TransactionStatus.InvalidState);
            if (PowerGridOnline)
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < costSp)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - costSp);
            PowerGridOnline = true;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp);
        }

        public TransactionResult PurchasePerk(CommandId commandId, MatchPlayerId playerId, PerkType perk)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.HasPerk(perk))
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (ledger.ActivePerks.Count >= ledger.MaxPerkSlots)
                return RejectResult(TransactionStatus.PerkSlotsFull);
            if (!_catalog.Perks.TryGetValue(perk, out var spec))
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < spec.CostSp)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - spec.CostSp);
            ledger.AddPerk(perk);
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -spec.CostSp);
        }

        public TransactionResult PurchaseOverclock(CommandId commandId, MatchPlayerId playerId, OverclockTier targetTier)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if ((int)targetTier != (int)ledger.WeaponOverclockTier + 1)
                return RejectResult(TransactionStatus.InvalidState);

            BalanceCatalog.GetOverclockCost(targetTier, out int costSp, out int costSalvage);
            // Atomic dual-currency check: never deduct SP if Salvage is insufficient
            if (ledger.SignalPoints < costSp || ledger.Salvage < costSalvage)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - costSp);
            ledger.Salvage = Math.Max(0, ledger.Salvage - costSalvage);
            ledger.WeaponOverclockTier = targetTier;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp, salvageDelta: -costSalvage);
        }

        public TransactionResult PurchaseAmmoMod(CommandId commandId, MatchPlayerId playerId, AmmoModType mod)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (mod == AmmoModType.None)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.WeaponAmmoMod == mod)
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (ledger.SignalPoints < BalanceCatalog.AmmoModCostSp || ledger.Salvage < BalanceCatalog.AmmoModCostSalvage)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - BalanceCatalog.AmmoModCostSp);
            ledger.Salvage = Math.Max(0, ledger.Salvage - BalanceCatalog.AmmoModCostSalvage);
            ledger.WeaponAmmoMod = mod;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed,
                signalPointsDelta: -BalanceCatalog.AmmoModCostSp,
                salvageDelta: -BalanceCatalog.AmmoModCostSalvage);
        }

        public TransactionResult PurchaseOverclockForSlot(
            CommandId commandId,
            MatchPlayerId playerId,
            OverclockTier currentSlotTier,
            OverclockTier targetTier)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if ((int)targetTier != (int)currentSlotTier + 1 || targetTier > OverclockTier.Tier3)
                return RejectResult(TransactionStatus.InvalidState);

            BalanceCatalog.GetOverclockCost(targetTier, out int costSp, out int costSalvage);
            if (ledger.SignalPoints < costSp || ledger.Salvage < costSalvage)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - costSp);
            ledger.Salvage = Math.Max(0, ledger.Salvage - costSalvage);
            ledger.WeaponOverclockTier = targetTier;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp, salvageDelta: -costSalvage);
        }

        public TransactionResult PurchaseAmmoModForSlot(
            CommandId commandId,
            MatchPlayerId playerId,
            AmmoModType currentSlotMod,
            AmmoModType targetMod)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (targetMod == AmmoModType.None)
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (currentSlotMod == targetMod)
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (ledger.SignalPoints < BalanceCatalog.AmmoModCostSp || ledger.Salvage < BalanceCatalog.AmmoModCostSalvage)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints = Math.Max(0, ledger.SignalPoints - BalanceCatalog.AmmoModCostSp);
            ledger.Salvage = Math.Max(0, ledger.Salvage - BalanceCatalog.AmmoModCostSalvage);
            ledger.WeaponAmmoMod = targetMod;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed,
                signalPointsDelta: -BalanceCatalog.AmmoModCostSp,
                salvageDelta: -BalanceCatalog.AmmoModCostSalvage);
        }

        public TransactionResult PurchaseArmorPlates(
            CommandId commandId,
            MatchPlayerId playerId,
            float currentArmorPoints,
            out float newArmorPoints)
        {
            newArmorPoints = currentArmorPoints;
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (currentArmorPoints >= BalanceCatalog.MaxArmorPoints - 1e-3f)
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (ledger.Salvage < BalanceCatalog.ArmorRefillSalvageCost)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.Salvage = Math.Max(0, ledger.Salvage - BalanceCatalog.ArmorRefillSalvageCost);
            newArmorPoints = BalanceCatalog.MaxArmorPoints;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, salvageDelta: -BalanceCatalog.ArmorRefillSalvageCost);
        }

        public TransactionResult CraftLethalEquipment(CommandId commandId, MatchPlayerId playerId, LethalEquipmentType lethalType)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.LethalType == lethalType && ledger.LethalCharges >= BalanceCatalog.LethalMaxCharges)
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (ledger.Salvage < BalanceCatalog.LethalSalvageCost)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.Salvage = Math.Max(0, ledger.Salvage - BalanceCatalog.LethalSalvageCost);
            ledger.LethalType = lethalType;
            ledger.LethalCharges = BalanceCatalog.LethalMaxCharges;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, salvageDelta: -BalanceCatalog.LethalSalvageCost);
        }

        public TransactionStatus TryConsumeLethalEquipment(CommandId commandId, MatchPlayerId playerId, out LethalEquipmentType consumedType)
        {
            consumedType = LethalEquipmentType.FragGrenade;
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return cmdErr;
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return Reject(TransactionStatus.InvalidState);
            if (ledger.LethalCharges <= 0)
                return Reject(TransactionStatus.InsufficientFunds);

            ledger.LethalCharges--;
            consumedType = ledger.LethalType;
            CommitCommand(commandId);
            return TransactionStatus.Committed;
        }

        public TransactionResult PurchaseSoloSelfRevive(CommandId commandId, MatchPlayerId playerId, bool isSoloMatch)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!isSoloMatch)
                return RejectResult(TransactionStatus.InvalidState);
            if (!PowerGridOnline)
                return RejectResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.TotalSelfRevivesOwnedThisMatch >= BalanceCatalog.SoloSelfReviveMaxChargesPerMatch ||
                ledger.SelfReviveCharges >= BalanceCatalog.SoloSelfReviveMaxChargesPerMatch)
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (ledger.Salvage < BalanceCatalog.SoloSelfReviveSalvageCost)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.Salvage = Math.Max(0, ledger.Salvage - BalanceCatalog.SoloSelfReviveSalvageCost);
            ledger.SelfReviveCharges++;
            ledger.TotalSelfRevivesOwnedThisMatch++;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, salvageDelta: -BalanceCatalog.SoloSelfReviveSalvageCost);
        }

        public TransactionStatus TryConsumeSoloSelfRevive(CommandId commandId, MatchPlayerId playerId)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return cmdErr;
            if (!_players.TryGetValue(playerId, out var ledger) || !ledger.IsDowned || ledger.IsDead)
                return Reject(TransactionStatus.InvalidState);
            if (ledger.SelfReviveCharges <= 0)
                return Reject(TransactionStatus.InsufficientFunds);

            ledger.SelfReviveCharges--;
            ledger.CompleteRevive();
            CommitCommand(commandId);
            return TransactionStatus.Committed;
        }

        public TransactionResult CraftNoiseDecoy(CommandId commandId, MatchPlayerId playerId)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return RejectResult(TransactionStatus.InvalidState);
            if (ledger.NoiseDecoyCharges >= BalanceCatalog.NoiseDecoyMaxCharges)
                return RejectResult(TransactionStatus.AlreadyOwned);
            if (ledger.Salvage < BalanceCatalog.NoiseDecoySalvageCost)
                return RejectResult(TransactionStatus.InsufficientFunds);

            ledger.Salvage = Math.Max(0, ledger.Salvage - BalanceCatalog.NoiseDecoySalvageCost);
            ledger.NoiseDecoyCharges++;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, salvageDelta: -BalanceCatalog.NoiseDecoySalvageCost);
        }

        public TransactionStatus TryConsumeNoiseDecoy(CommandId commandId, MatchPlayerId playerId)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return cmdErr;
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return Reject(TransactionStatus.InvalidState);
            if (ledger.NoiseDecoyCharges <= 0)
                return Reject(TransactionStatus.InsufficientFunds);

            ledger.NoiseDecoyCharges--;
            CommitCommand(commandId);
            return TransactionStatus.Committed;
        }

        public bool TryConsumeNoiseDecoy(MatchPlayerId playerId)
        {
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return false;
            if (ledger.NoiseDecoyCharges <= 0)
                return false;

            ledger.NoiseDecoyCharges--;
            _ledgerRevision++;
            return true;
        }

        public void GrantNoiseDecoyCharges(MatchPlayerId playerId, int count)
        {
            if (count <= 0) return;
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDead)
                return;
            int remainingCapacity = BalanceCatalog.NoiseDecoyMaxCharges - ledger.NoiseDecoyCharges;
            if (remainingCapacity <= 0) return;
            ledger.NoiseDecoyCharges += Math.Min(count, remainingCapacity);
            _ledgerRevision++;
        }

        public void RefillLivingSquadTacticalCharges(int chargesToAdd = 1)
        {
            if (chargesToAdd <= 0)
                return;

            bool changed = false;
            foreach (var ledger in _players.Values)
            {
                if (ledger.IsDead)
                    continue;

                int remainingCapacity = BalanceCatalog.NoiseDecoyMaxCharges - ledger.NoiseDecoyCharges;
                if (remainingCapacity > 0)
                {
                    ledger.NoiseDecoyCharges += Math.Min(chargesToAdd, remainingCapacity);
                    changed = true;
                }

                int remainingLethal = BalanceCatalog.LethalMaxCharges - ledger.LethalCharges;
                if (remainingLethal > 0)
                {
                    ledger.LethalCharges += Math.Min(chargesToAdd, remainingLethal);
                    changed = true;
                }
            }
            if (changed)
                _ledgerRevision++;
        }

        public void RefillLivingSquadEquipmentForMaxAmmo()
        {
            bool changed = false;
            foreach (var ledger in _players.Values)
            {
                if (ledger.IsDead)
                    continue;

                ledger.NoiseDecoyCharges = BalanceCatalog.NoiseDecoyMaxCharges;
                ledger.LethalCharges = BalanceCatalog.LethalMaxCharges;
                changed = true;
            }
            if (changed)
                _ledgerRevision++;
        }

        public void Reset(int startingSp = 500)
        {
            _processedCommands.Clear();
            _unlockedZones.Clear();
            Array.Clear(_highestCommittedSequence, 0, _highestCommittedSequence.Length);
            PowerGridOnline = false;
            TotalCommittedTransactions = 0L;
            TotalDuplicateCommandsRejected = 0L;
            TotalRejectedTransactions = 0L;
            _ledgerRevision = 0u;
            _lastAppliedRemoteRevision = 0u;

            int clampedStartSp = Math.Max(0, startingSp);
            foreach (var ledger in _players.Values)
                ledger.Reset(clampedStartSp);
        }

        public void EnterDownedState(MatchPlayerId playerId)
        {
            var ledger = GetPlayer(playerId);
            if (ledger.IsDead) return;
            ledger.IsDowned = true;
            ledger.DownedElapsedSeconds = 0f;
            ledger.PerksDecayedCount = 0;
            ledger.HasLastDecayedPerk = false;
            _ledgerRevision++;
        }

        /// <summary>
        /// Advances downed bleedout timer (45s) and progressive perk decay (>15s: 1 perk per 10s, REQ-SUR-001).
        /// </summary>
        public void TickDownedState(MatchPlayerId playerId, float deltaSeconds)
        {
            TickDownedState(playerId, deltaSeconds, isBeingRevived: false);
        }

        /// <summary>
        /// Advances downed bleedout timer (45s) and progressive perk decay unless paused by an active revive/self-revive.
        /// </summary>
        public void TickDownedState(MatchPlayerId playerId, float deltaSeconds, bool isBeingRevived)
        {
            TickDownedStateWithLossCount(playerId, deltaSeconds, isBeingRevived, out _, out _, out _);
        }

        public bool TickDownedStateWithLossCount(
            MatchPlayerId playerId,
            float deltaSeconds,
            bool isBeingRevived,
            out int perksLost,
            out PerkType lastLostPerk,
            out bool hasLastLostPerk)
        {
            perksLost = 0;
            lastLostPerk = default;
            hasLastLostPerk = false;

            if (deltaSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (isBeingRevived) return false;

            var ledger = GetPlayer(playerId);
            if (!ledger.IsDowned || ledger.IsDead) return false;

            bool wasDead = ledger.IsDead;
            perksLost = ledger.AdvanceDownedDecay(deltaSeconds, isBeingRevived: false);
            hasLastLostPerk = perksLost > 0 && ledger.HasLastDecayedPerk;
            if (hasLastLostPerk)
                lastLostPerk = ledger.LastDecayedPerk;

            bool transitionedDead = !wasDead && ledger.IsDead;
            if (perksLost > 0 || transitionedDead)
            {
                _ledgerRevision++;
                return true;
            }
            return false;
        }

        public TransactionResult RevivePlayer(CommandId commandId, MatchPlayerId rescuerId, MatchPlayerId downedId)
        {
            if (!TryValidateCommand(commandId, out TransactionStatus cmdErr))
                return new TransactionResult(cmdErr);
            if (!_players.TryGetValue(rescuerId, out var rescuer))
                return RejectResult(TransactionStatus.InvalidState);
            if (rescuerId != downedId && (rescuer.IsDowned || rescuer.IsDead))
                return RejectResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(downedId, out var downed) || !downed.IsDowned || downed.IsDead)
                return RejectResult(TransactionStatus.InvalidState);

            downed.CompleteRevive();
            int rewardSp = rescuerId == downedId ? 0 : BalanceCatalog.ReviveRewardSp;
            int before = rescuer.SignalPoints;
            if (rewardSp > 0)
                rescuer.SignalPoints = SafeAddNonNegative(before, rewardSp);
            int actualDelta = rescuer.SignalPoints - before;
            CommitCommand(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: actualDelta);
        }

        public int RespawnDeadSpectatorsOnIntermission(int minSignalPointsFloor = 500)
        {
            Span<byte> scratch = stackalloc byte[CoopSnapshotCodec.MaxPlayers];
            return RespawnDeadSpectatorsOnIntermission(scratch, minSignalPointsFloor);
        }

        public int RespawnDeadSpectatorsOnIntermission(Span<byte> respawnedSlotsOut, int minSignalPointsFloor = 500)
        {
            int count = 0;
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                var pid = new MatchPlayerId(slot);
                if (_players.TryGetValue(pid, out var ledger) && ledger.PrepareForIntermissionRespawn(minSignalPointsFloor))
                {
                    if (count < respawnedSlotsOut.Length)
                        respawnedSlotsOut[count] = (byte)slot;
                    count++;
                }
            }

            if (count > 0)
                _ledgerRevision++;

            return count;
        }

        public void ApplyAuthoritativeVitalMirror(in CoopPlayerVitalReplicatedSlot vitalSlot)
        {
            if (!vitalSlot.IsRegistered)
                return;

            var pid = new MatchPlayerId(vitalSlot.PlayerSlot);
            if (!_players.TryGetValue(pid, out var ledger))
                return;

            ledger.IsDowned = vitalSlot.IsDowned;
            ledger.IsDead = vitalSlot.IsDeadSpectator;
            ledger.DownedElapsedSeconds = vitalSlot.IsDowned
                ? Math.Max(0f, BalanceCatalog.DownedBleedoutSeconds - vitalSlot.DownedRemainingSeconds)
                : 0f;
            ledger.PerksDecayedCount = vitalSlot.PerksDecayedCount;
            ledger.ReplacePerksFromMask(vitalSlot.ActivePerksMask);
            if (vitalSlot.HasLastDecayedPerk)
            {
                ledger.LastDecayedPerk = vitalSlot.LastDecayedPerk;
                ledger.HasLastDecayedPerk = true;
            }
            else if (!vitalSlot.IsDowned && !vitalSlot.IsDeadSpectator)
            {
                ledger.HasLastDecayedPerk = false;
            }
        }
    }
}
