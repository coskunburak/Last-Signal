using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    /// <summary>
    /// Canonical constants and weapon mastery index mapping for S029 disconnect resilience &amp; late-join sync.
    /// Pure C# Domain (no UnityEngine / NGO references, zero allocations).
    /// </summary>
    public static class CoopSessionResilienceConstants
    {
        public const float ShadowCheckpointIntervalSeconds = 15.0f;
        public const float HostDropTimeoutSeconds = 10.0f;
        public const int MaxTrackedWeapons = 8;
        public const int MeleeWeaponMasteryIndex = 7;
        public const string MeleeWeaponMasteryId = "wpn_crowbar_melee";
        public const string DefaultMapId = "map_ash_creek";
        public const string DefaultHostDropModalTitle = "HOST DISCONNECTED";
        public const string DefaultHostDropModalMessage = "Host disconnected — your earned XP and Weapon Mastery have been saved.";

        public const int BodyKillXp = 25;
        public const int HeadshotKillXp = 40;
        public const int MeleeKillXp = 35;
        public const int ReviveXp = 50;
        public const int WaveClearBaseXp = 100;
        public const int WaveClearPerWaveXp = 25;

        public static byte ResolveMasteryWeaponIndex(string weaponId, bool isMelee = false)
        {
            if (isMelee)
                return MeleeWeaponMasteryIndex;

            if (string.IsNullOrWhiteSpace(weaponId))
                return 0;

            switch (weaponId.Trim())
            {
                case "wpn_m9_9mm": return 0;
                case "wpn_357_revolver": return 1;
                case "wpn_compact_45": return 2;
                case "wpn_m870_pump": return 3;
                case "wpn_ar556_carbine": return 4;
                case "wpn_mk14_scout": return 5;
                case "wpn_arc_disruptor": return 6;
                case MeleeWeaponMasteryId: return MeleeWeaponMasteryIndex;
                default: return 0;
            }
        }

        public static string ResolveMasteryWeaponId(byte index)
        {
            switch (index)
            {
                case 0: return "wpn_m9_9mm";
                case 1: return "wpn_357_revolver";
                case 2: return "wpn_compact_45";
                case 3: return "wpn_m870_pump";
                case 4: return "wpn_ar556_carbine";
                case 5: return "wpn_mk14_scout";
                case 6: return "wpn_arc_disruptor";
                case MeleeWeaponMasteryIndex: return MeleeWeaponMasteryId;
                default: return "wpn_m9_9mm";
            }
        }
    }

    /// <summary>
    /// Unmanaged-compatible authoritative match synchronization snapshot sent to late-joining peers (Waves 1..3).
    /// </summary>
    public readonly struct CoopSessionMatchSyncSnapshot : IEquatable<CoopSessionMatchSyncSnapshot>
    {
        public ushort CurrentWave { get; }
        public MatchPhase Phase { get; }
        public byte ActivePlayerCount { get; }
        public byte ConnectedSlotMask { get; }
        public bool PowerGridOnline { get; }
        public bool IsLateJoinWindowOpen { get; }
        public uint UnlockedZoneMask { get; }
        public ushort RemainingZombies { get; }
        public uint Revision { get; }

        public CoopSessionMatchSyncSnapshot(
            ushort currentWave,
            MatchPhase phase,
            byte activePlayerCount,
            byte connectedSlotMask,
            bool powerGridOnline,
            bool isLateJoinWindowOpen,
            uint unlockedZoneMask,
            ushort remainingZombies,
            uint revision)
        {
            CurrentWave = currentWave;
            Phase = (int)phase >= (int)MatchPhase.Lobby && (int)phase <= (int)MatchPhase.SquadWipe
                ? phase
                : MatchPhase.Lobby;
            ActivePlayerCount = activePlayerCount > CoopSnapshotCodec.MaxPlayers
                ? (byte)CoopSnapshotCodec.MaxPlayers
                : activePlayerCount;
            ConnectedSlotMask = (byte)(connectedSlotMask & 0x0F);
            PowerGridOnline = powerGridOnline;
            IsLateJoinWindowOpen = isLateJoinWindowOpen;
            UnlockedZoneMask = unlockedZoneMask;
            RemainingZombies = remainingZombies;
            Revision = revision;
        }

        public static CoopSessionMatchSyncSnapshot Capture(
            WaveDirectorDomain waveDirector,
            CoopEconomyEscrow escrow,
            byte connectedSlotMask,
            uint revision)
        {
            ushort wave = waveDirector != null ? (ushort)Math.Max(0, Math.Min(ushort.MaxValue, waveDirector.CurrentWave)) : (ushort)0;
            MatchPhase phase = waveDirector != null ? waveDirector.Phase : MatchPhase.Lobby;
            byte playerCount = waveDirector != null ? (byte)Math.Max(0, Math.Min(CoopSnapshotCodec.MaxPlayers, waveDirector.PlayerCount)) : (byte)0;
            bool lateJoinOpen = waveDirector != null && waveDirector.IsLateJoinWindowOpen;
            ushort remaining = waveDirector != null ? (ushort)Math.Max(0, Math.Min(ushort.MaxValue, waveDirector.RemainingTotal)) : (ushort)0;

            bool powerOnline = escrow != null && escrow.PowerGridOnline;
            uint zoneMask = escrow != null ? escrow.CaptureUnlockedZonesMask() : 0U;

            return new CoopSessionMatchSyncSnapshot(
                wave,
                phase,
                playerCount,
                connectedSlotMask,
                powerOnline,
                lateJoinOpen,
                zoneMask,
                remaining,
                revision);
        }

        public bool Equals(CoopSessionMatchSyncSnapshot other)
        {
            return CurrentWave == other.CurrentWave
                && Phase == other.Phase
                && ActivePlayerCount == other.ActivePlayerCount
                && ConnectedSlotMask == other.ConnectedSlotMask
                && PowerGridOnline == other.PowerGridOnline
                && IsLateJoinWindowOpen == other.IsLateJoinWindowOpen
                && UnlockedZoneMask == other.UnlockedZoneMask
                && RemainingZombies == other.RemainingZombies
                && Revision == other.Revision;
        }

        public override bool Equals(object obj) => obj is CoopSessionMatchSyncSnapshot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = CurrentWave;
                hash = (hash * 397) ^ (int)Phase;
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

        public static bool operator ==(CoopSessionMatchSyncSnapshot left, CoopSessionMatchSyncSnapshot right) => left.Equals(right);
        public static bool operator !=(CoopSessionMatchSyncSnapshot left, CoopSessionMatchSyncSnapshot right) => !left.Equals(right);
    }

    /// <summary>
    /// Unmanaged per-weapon kill and headshot tally for shadow checkpoint replication.
    /// </summary>
    public readonly struct CoopShadowWeaponMasteryCount : IEquatable<CoopShadowWeaponMasteryCount>
    {
        public int Kills { get; }
        public int Headshots { get; }

        public bool IsEmpty => Kills <= 0 && Headshots <= 0;

        public CoopShadowWeaponMasteryCount(int kills, int headshots)
        {
            Kills = kills < 0 ? 0 : kills;
            Headshots = headshots < 0 ? 0 : headshots;
        }

        public bool Equals(CoopShadowWeaponMasteryCount other) => Kills == other.Kills && Headshots == other.Headshots;
        public override bool Equals(object obj) => obj is CoopShadowWeaponMasteryCount other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (Kills * 397) ^ Headshots;
            }
        }

        public static bool operator ==(CoopShadowWeaponMasteryCount left, CoopShadowWeaponMasteryCount right) => left.Equals(right);
        public static bool operator !=(CoopShadowWeaponMasteryCount left, CoopShadowWeaponMasteryCount right) => !left.Equals(right);
    }

    /// <summary>
    /// Unmanaged-compatible replicated shadow checkpoint snapshot for one player slot (inline W0..W7 weapon tallies).
    /// </summary>
    public struct CoopPlayerShadowProgressSnapshot : IEquatable<CoopPlayerShadowProgressSnapshot>
    {
        public byte PlayerSlot { get; set; }
        public uint Sequence { get; set; }
        public long EarnedXp { get; set; }
        public int HighestWaveReached { get; set; }
        public int RevivesCompleted { get; set; }
        public byte ActiveWeaponMask { get; set; }

        public CoopShadowWeaponMasteryCount W0 { get; set; }
        public CoopShadowWeaponMasteryCount W1 { get; set; }
        public CoopShadowWeaponMasteryCount W2 { get; set; }
        public CoopShadowWeaponMasteryCount W3 { get; set; }
        public CoopShadowWeaponMasteryCount W4 { get; set; }
        public CoopShadowWeaponMasteryCount W5 { get; set; }
        public CoopShadowWeaponMasteryCount W6 { get; set; }
        public CoopShadowWeaponMasteryCount W7 { get; set; }

        public int TotalKills => W0.Kills + W1.Kills + W2.Kills + W3.Kills + W4.Kills + W5.Kills + W6.Kills + W7.Kills;
        public int TotalHeadshots => W0.Headshots + W1.Headshots + W2.Headshots + W3.Headshots + W4.Headshots + W5.Headshots + W6.Headshots + W7.Headshots;

        public CoopPlayerShadowProgressSnapshot(
            byte playerSlot,
            uint sequence,
            long earnedXp,
            int highestWaveReached,
            int revivesCompleted)
        {
            PlayerSlot = playerSlot;
            Sequence = sequence;
            EarnedXp = earnedXp < 0L ? 0L : earnedXp;
            HighestWaveReached = highestWaveReached < 0 ? 0 : highestWaveReached;
            RevivesCompleted = revivesCompleted < 0 ? 0 : revivesCompleted;
            ActiveWeaponMask = 0;
            W0 = default;
            W1 = default;
            W2 = default;
            W3 = default;
            W4 = default;
            W5 = default;
            W6 = default;
            W7 = default;
        }

        public CoopShadowWeaponMasteryCount GetWeapon(int index)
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

        public void SetWeapon(int index, CoopShadowWeaponMasteryCount counts)
        {
            if (index < 0 || index >= CoopSessionResilienceConstants.MaxTrackedWeapons)
                return;

            switch (index)
            {
                case 0: W0 = counts; break;
                case 1: W1 = counts; break;
                case 2: W2 = counts; break;
                case 3: W3 = counts; break;
                case 4: W4 = counts; break;
                case 5: W5 = counts; break;
                case 6: W6 = counts; break;
                case 7: W7 = counts; break;
            }

            byte bit = (byte)(1 << index);
            if (!counts.IsEmpty)
                ActiveWeaponMask |= bit;
            else
                ActiveWeaponMask &= (byte)~bit;
        }

        public bool Equals(CoopPlayerShadowProgressSnapshot other)
        {
            return PlayerSlot == other.PlayerSlot
                && Sequence == other.Sequence
                && EarnedXp == other.EarnedXp
                && HighestWaveReached == other.HighestWaveReached
                && RevivesCompleted == other.RevivesCompleted
                && ActiveWeaponMask == other.ActiveWeaponMask
                && W0.Equals(other.W0)
                && W1.Equals(other.W1)
                && W2.Equals(other.W2)
                && W3.Equals(other.W3)
                && W4.Equals(other.W4)
                && W5.Equals(other.W5)
                && W6.Equals(other.W6)
                && W7.Equals(other.W7);
        }

        public override bool Equals(object obj) => obj is CoopPlayerShadowProgressSnapshot other && Equals(other);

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
                hash = (hash * 397) ^ W0.GetHashCode();
                hash = (hash * 397) ^ W1.GetHashCode();
                hash = (hash * 397) ^ W2.GetHashCode();
                hash = (hash * 397) ^ W3.GetHashCode();
                hash = (hash * 397) ^ W4.GetHashCode();
                hash = (hash * 397) ^ W5.GetHashCode();
                hash = (hash * 397) ^ W6.GetHashCode();
                hash = (hash * 397) ^ W7.GetHashCode();
                return hash;
            }
        }

        public static bool operator ==(CoopPlayerShadowProgressSnapshot left, CoopPlayerShadowProgressSnapshot right) => left.Equals(right);
        public static bool operator !=(CoopPlayerShadowProgressSnapshot left, CoopPlayerShadowProgressSnapshot right) => !left.Equals(right);
    }

    /// <summary>
    /// Receipt produced when flushing client shadow progress to MetaProfileStore on Host disconnect.
    /// </summary>
    public readonly struct CoopHostDropFlushReceipt
    {
        public bool Flushed { get; }
        public ulong SteamId { get; }
        public long FlushedXpDelta { get; }
        public int FlushedKillsDelta { get; }
        public int FlushedHeadshotsDelta { get; }
        public int HighestWaveRecorded { get; }
        public long ResultingAccountXp { get; }
        public int ResultingAccountLevel { get; }
        public uint WatermarkSequence { get; }
        public long ResultingProfileGeneration { get; }

        public CoopHostDropFlushReceipt(
            bool flushed,
            ulong steamId,
            long flushedXpDelta,
            int flushedKillsDelta,
            int flushedHeadshotsDelta,
            int highestWaveRecorded,
            long resultingAccountXp,
            int resultingAccountLevel,
            uint watermarkSequence,
            long resultingProfileGeneration)
        {
            Flushed = flushed;
            SteamId = steamId;
            FlushedXpDelta = flushedXpDelta;
            FlushedKillsDelta = flushedKillsDelta;
            FlushedHeadshotsDelta = flushedHeadshotsDelta;
            HighestWaveRecorded = highestWaveRecorded;
            ResultingAccountXp = resultingAccountXp;
            ResultingAccountLevel = resultingAccountLevel;
            WatermarkSequence = watermarkSequence;
            ResultingProfileGeneration = resultingProfileGeneration;
        }
    }

    /// <summary>
    /// UI-facing presentation payload for the Host Disconnect recovery modal.
    /// </summary>
    public readonly struct CoopHostDropModalData
    {
        public string Title { get; }
        public string Message { get; }
        public long SavedXpDelta { get; }
        public int SavedKillsDelta { get; }
        public int SavedHeadshotsDelta { get; }
        public long TotalAccountXp { get; }
        public int AccountLevel { get; }
        public bool HasSavedProgress => SavedXpDelta > 0L || SavedKillsDelta > 0 || SavedHeadshotsDelta > 0;

        public CoopHostDropModalData(
            string title,
            string message,
            long savedXpDelta,
            int savedKillsDelta,
            int savedHeadshotsDelta,
            long totalAccountXp,
            int accountLevel)
        {
            Title = string.IsNullOrWhiteSpace(title)
                ? CoopSessionResilienceConstants.DefaultHostDropModalTitle
                : title;
            Message = string.IsNullOrWhiteSpace(message)
                ? CoopSessionResilienceConstants.DefaultHostDropModalMessage
                : message;
            SavedXpDelta = savedXpDelta;
            SavedKillsDelta = savedKillsDelta;
            SavedHeadshotsDelta = savedHeadshotsDelta;
            TotalAccountXp = totalAccountXp;
            AccountLevel = accountLevel;
        }

        public static CoopHostDropModalData FromReceipt(
            in CoopHostDropFlushReceipt receipt,
            string title = null,
            string message = null)
        {
            return new CoopHostDropModalData(
                title,
                message,
                receipt.FlushedXpDelta,
                receipt.FlushedKillsDelta,
                receipt.FlushedHeadshotsDelta,
                receipt.ResultingAccountXp,
                receipt.ResultingAccountLevel);
        }
    }

    /// <summary>
    /// Zero-allocation Host + Client shadow progression ledger for 15s periodic checkpoints,
    /// wave-clear checkpoints, monotonic client shadow guards, and idempotent MetaProfileStore flushes (REQ-SAV-001).
    /// </summary>
    public sealed class CoopShadowProgressLedger
    {
        private struct SlotShadowState
        {
            public bool Active;
            public uint Sequence;
            public long EarnedXp;
            public int HighestWaveReached;
            public int RevivesCompleted;
            public int[] WeaponKills;
            public int[] WeaponHeadshots;
        }

        private readonly SlotShadowState[] _slots = new SlotShadowState[CoopSnapshotCodec.MaxPlayers];

        private readonly int[] _clientKillsByWeapon = new int[CoopSessionResilienceConstants.MaxTrackedWeapons];
        private readonly int[] _clientHeadshotsByWeapon = new int[CoopSessionResilienceConstants.MaxTrackedWeapons];
        private readonly int[] _flushedKillsByWeapon = new int[CoopSessionResilienceConstants.MaxTrackedWeapons];
        private readonly int[] _flushedHeadshotsByWeapon = new int[CoopSessionResilienceConstants.MaxTrackedWeapons];

        private readonly Dictionary<string, int> _clientWeaponKillsView =
            new Dictionary<string, int>(CoopSessionResilienceConstants.MaxTrackedWeapons, StringComparer.Ordinal);
        private readonly Dictionary<string, int> _clientWeaponHeadshotsView =
            new Dictionary<string, int>(CoopSessionResilienceConstants.MaxTrackedWeapons, StringComparer.Ordinal);
        private readonly Dictionary<string, int> _flushKillsDeltaScratch =
            new Dictionary<string, int>(CoopSessionResilienceConstants.MaxTrackedWeapons, StringComparer.Ordinal);
        private readonly Dictionary<string, int> _flushHeadshotsDeltaScratch =
            new Dictionary<string, int>(CoopSessionResilienceConstants.MaxTrackedWeapons, StringComparer.Ordinal);

        private float _checkpointTimerSeconds;
        private long _flushedXpWatermark;
        private int _flushedHighestWave;

        public float CheckpointTimerSeconds => _checkpointTimerSeconds;
        public uint HostCheckpointSequence { get; private set; }
        public byte ClientShadowSlot { get; private set; }
        public uint ClientAppliedSequence { get; private set; }
        public long ClientShadowXp { get; private set; }
        public int ClientShadowHighestWave { get; private set; }
        public int ClientShadowRevives { get; private set; }
        public uint FlushedWatermarkSequence { get; private set; }
        public long FlushedXpWatermark => _flushedXpWatermark;

        public CoopShadowProgressLedger()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i] = new SlotShadowState
                {
                    WeaponKills = new int[CoopSessionResilienceConstants.MaxTrackedWeapons],
                    WeaponHeadshots = new int[CoopSessionResilienceConstants.MaxTrackedWeapons]
                };
            }
        }

        public void RegisterSlot(int slot)
        {
            if (!IsValidSlot(slot))
                return;

            _slots[slot - 1].Active = true;
        }

        public void UnregisterSlot(int slot)
        {
            if (!IsValidSlot(slot))
                return;

            _slots[slot - 1].Active = false;
        }

        public void ResetSlot(int slot)
        {
            if (!IsValidSlot(slot))
                return;

            ref SlotShadowState state = ref _slots[slot - 1];
            state.Active = false;
            state.Sequence = 0U;
            state.EarnedXp = 0L;
            state.HighestWaveReached = 0;
            state.RevivesCompleted = 0;
            Array.Clear(state.WeaponKills, 0, state.WeaponKills.Length);
            Array.Clear(state.WeaponHeadshots, 0, state.WeaponHeadshots.Length);
        }

        public void Reset()
        {
            for (int i = 0; i < _slots.Length; i++)
                ResetSlot(i + 1);

            Array.Clear(_clientKillsByWeapon, 0, _clientKillsByWeapon.Length);
            Array.Clear(_clientHeadshotsByWeapon, 0, _clientHeadshotsByWeapon.Length);
            Array.Clear(_flushedKillsByWeapon, 0, _flushedKillsByWeapon.Length);
            Array.Clear(_flushedHeadshotsByWeapon, 0, _flushedHeadshotsByWeapon.Length);

            _clientWeaponKillsView.Clear();
            _clientWeaponHeadshotsView.Clear();
            _flushKillsDeltaScratch.Clear();
            _flushHeadshotsDeltaScratch.Clear();

            _checkpointTimerSeconds = 0f;
            HostCheckpointSequence = 0U;
            ClientShadowSlot = 0;
            ClientAppliedSequence = 0U;
            ClientShadowXp = 0L;
            ClientShadowHighestWave = 0;
            ClientShadowRevives = 0;
            FlushedWatermarkSequence = 0U;
            _flushedXpWatermark = 0L;
            _flushedHighestWave = 0;
        }

        public bool RecordKill(int slot, string weaponId, bool isHeadshot = false, bool isMelee = false)
        {
            if (!IsValidSlot(slot))
                return false;

            ref SlotShadowState state = ref _slots[slot - 1];
            state.Active = true;

            byte weaponIdx = CoopSessionResilienceConstants.ResolveMasteryWeaponIndex(weaponId, isMelee);
            state.WeaponKills[weaponIdx]++;
            if (isHeadshot)
                state.WeaponHeadshots[weaponIdx]++;

            int xpAward = isMelee
                ? CoopSessionResilienceConstants.MeleeKillXp
                : (isHeadshot ? CoopSessionResilienceConstants.HeadshotKillXp : CoopSessionResilienceConstants.BodyKillXp);
            state.EarnedXp += xpAward;
            state.Sequence++;
            return true;
        }

        public bool RecordRevive(int reviverSlot)
        {
            if (!IsValidSlot(reviverSlot))
                return false;

            ref SlotShadowState state = ref _slots[reviverSlot - 1];
            state.Active = true;
            state.RevivesCompleted++;
            state.EarnedXp += CoopSessionResilienceConstants.ReviveXp;
            state.Sequence++;
            return true;
        }

        public bool RecordWaveCleared(int clearedWave)
        {
            if (clearedWave <= 0)
                return false;

            _checkpointTimerSeconds = 0f;
            HostCheckpointSequence++;

            int xpAward = CoopSessionResilienceConstants.WaveClearBaseXp +
                          (clearedWave * CoopSessionResilienceConstants.WaveClearPerWaveXp);

            for (int i = 0; i < _slots.Length; i++)
            {
                ref SlotShadowState state = ref _slots[i];
                if (!state.Active)
                    continue;

                state.EarnedXp += xpAward;
                if (clearedWave > state.HighestWaveReached)
                    state.HighestWaveReached = clearedWave;
                state.Sequence++;
            }

            return true;
        }

        public bool RecordWaveCleared(int slot, int clearedWave)
        {
            if (!IsValidSlot(slot) || clearedWave <= 0)
                return false;

            ref SlotShadowState state = ref _slots[slot - 1];
            state.Active = true;
            state.EarnedXp += CoopSessionResilienceConstants.WaveClearBaseXp +
                              (clearedWave * CoopSessionResilienceConstants.WaveClearPerWaveXp);
            if (clearedWave > state.HighestWaveReached)
                state.HighestWaveReached = clearedWave;
            state.Sequence++;
            return true;
        }

        public bool TickCheckpointTimer(float deltaSeconds)
        {
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f)
                return false;

            _checkpointTimerSeconds += deltaSeconds;
            if (_checkpointTimerSeconds < CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds)
                return false;

            while (_checkpointTimerSeconds >= CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds)
                _checkpointTimerSeconds -= CoopSessionResilienceConstants.ShadowCheckpointIntervalSeconds;

            HostCheckpointSequence++;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Active)
                    _slots[i].Sequence++;
            }

            return true;
        }

        public CoopPlayerShadowProgressSnapshot CaptureSlotSnapshot(int slot)
        {
            if (!IsValidSlot(slot))
                return default;

            ref readonly SlotShadowState state = ref _slots[slot - 1];
            var snapshot = new CoopPlayerShadowProgressSnapshot(
                (byte)slot,
                state.Sequence,
                state.EarnedXp,
                state.HighestWaveReached,
                state.RevivesCompleted);

            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                int kills = state.WeaponKills[i];
                int headshots = state.WeaponHeadshots[i];
                if (kills > 0 || headshots > 0)
                    snapshot.SetWeapon(i, new CoopShadowWeaponMasteryCount(kills, headshots));
            }

            return snapshot;
        }

        public bool ApplyAuthoritativeCheckpoint(in CoopPlayerShadowProgressSnapshot snapshot)
        {
            if (!IsValidSlot(snapshot.PlayerSlot))
                return false;
            if (snapshot.Sequence == 0U || snapshot.Sequence <= ClientAppliedSequence)
                return false;

            ClientShadowSlot = snapshot.PlayerSlot;
            ClientAppliedSequence = snapshot.Sequence;

            if (snapshot.EarnedXp > ClientShadowXp)
                ClientShadowXp = snapshot.EarnedXp;
            if (snapshot.HighestWaveReached > ClientShadowHighestWave)
                ClientShadowHighestWave = snapshot.HighestWaveReached;
            if (snapshot.RevivesCompleted > ClientShadowRevives)
                ClientShadowRevives = snapshot.RevivesCompleted;

            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                CoopShadowWeaponMasteryCount count = snapshot.GetWeapon(i);
                if (count.Kills > _clientKillsByWeapon[i])
                {
                    _clientKillsByWeapon[i] = count.Kills;
                    _clientWeaponKillsView[CoopSessionResilienceConstants.ResolveMasteryWeaponId((byte)i)] = count.Kills;
                }
                if (count.Headshots > _clientHeadshotsByWeapon[i])
                {
                    _clientHeadshotsByWeapon[i] = count.Headshots;
                    _clientWeaponHeadshotsView[CoopSessionResilienceConstants.ResolveMasteryWeaponId((byte)i)] = count.Headshots;
                }
            }

            return true;
        }

        public int GetClientShadowWeaponKills(string weaponId, bool isMelee = false)
        {
            byte idx = CoopSessionResilienceConstants.ResolveMasteryWeaponIndex(weaponId, isMelee);
            return _clientKillsByWeapon[idx];
        }

        public IReadOnlyDictionary<string, int> GetClientShadowWeaponKills() => _clientWeaponKillsView;

        public int GetClientShadowWeaponHeadshots(string weaponId, bool isMelee = false)
        {
            byte idx = CoopSessionResilienceConstants.ResolveMasteryWeaponIndex(weaponId, isMelee);
            return _clientHeadshotsByWeapon[idx];
        }

        public IReadOnlyDictionary<string, int> GetClientShadowWeaponHeadshots() => _clientWeaponHeadshotsView;

        public bool FlushPendingToStore(
            MetaProfileStore store,
            SteamAccountId accountId,
            string mapId,
            out CoopHostDropFlushReceipt receipt)
        {
            if (store == null)
                throw new ArgumentNullException(nameof(store));

            string effectiveMapId = string.IsNullOrWhiteSpace(mapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : mapId.Trim();

            long xpDelta = Math.Max(0L, ClientShadowXp - _flushedXpWatermark);
            _flushKillsDeltaScratch.Clear();
            _flushHeadshotsDeltaScratch.Clear();

            int totalKillsDelta = 0;
            int totalHeadshotsDelta = 0;
            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                int killsDelta = Math.Max(0, _clientKillsByWeapon[i] - _flushedKillsByWeapon[i]);
                if (killsDelta > 0)
                {
                    _flushKillsDeltaScratch[CoopSessionResilienceConstants.ResolveMasteryWeaponId((byte)i)] = killsDelta;
                    totalKillsDelta += killsDelta;
                }

                int headshotsDelta = Math.Max(0, _clientHeadshotsByWeapon[i] - _flushedHeadshotsByWeapon[i]);
                if (headshotsDelta > 0)
                {
                    _flushHeadshotsDeltaScratch[CoopSessionResilienceConstants.ResolveMasteryWeaponId((byte)i)] = headshotsDelta;
                    totalHeadshotsDelta += headshotsDelta;
                }
            }

            bool waveImproved = ClientShadowHighestWave > _flushedHighestWave;
            if (ClientAppliedSequence <= FlushedWatermarkSequence ||
                (xpDelta == 0L && totalKillsDelta == 0 && totalHeadshotsDelta == 0 && !waveImproved))
            {
                _flushKillsDeltaScratch.Clear();
                _flushHeadshotsDeltaScratch.Clear();

                ProfileLoadResult current = store.LoadOrRecover(accountId);
                receipt = new CoopHostDropFlushReceipt(
                    flushed: false,
                    accountId.Value,
                    0L,
                    0,
                    0,
                    _flushedHighestWave,
                    current.Profile.AccountXp,
                    current.Profile.AccountLevel,
                    FlushedWatermarkSequence,
                    current.Profile.Generation);
                return false;
            }

            MetaProfileData updated = store.FlushHostDropProgress(
                accountId,
                xpDelta,
                _flushKillsDeltaScratch,
                _flushHeadshotsDeltaScratch,
                effectiveMapId,
                ClientShadowHighestWave);

            FlushedWatermarkSequence = ClientAppliedSequence;
            _flushedXpWatermark = ClientShadowXp;
            if (ClientShadowHighestWave > _flushedHighestWave)
                _flushedHighestWave = ClientShadowHighestWave;

            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                if (_clientKillsByWeapon[i] > _flushedKillsByWeapon[i])
                    _flushedKillsByWeapon[i] = _clientKillsByWeapon[i];
                if (_clientHeadshotsByWeapon[i] > _flushedHeadshotsByWeapon[i])
                    _flushedHeadshotsByWeapon[i] = _clientHeadshotsByWeapon[i];
            }

            _flushKillsDeltaScratch.Clear();
            _flushHeadshotsDeltaScratch.Clear();

            receipt = new CoopHostDropFlushReceipt(
                flushed: true,
                accountId.Value,
                xpDelta,
                totalKillsDelta,
                totalHeadshotsDelta,
                _flushedHighestWave,
                updated.AccountXp,
                updated.AccountLevel,
                FlushedWatermarkSequence,
                updated.Generation);
            return true;
        }

        public bool CommitMatchOutcomeToStore(
            MetaProfileStore store,
            SteamAccountId accountId,
            string mapId,
            bool isVictoryExfil,
            int waveReached,
            float exfilDurationSeconds,
            out MatchOutcomeCommitReceipt receipt,
            out int totalMatchKills,
            out int totalMatchHeadshots,
            out long totalMatchBaseXp,
            out IReadOnlyDictionary<string, int> totalMatchWeaponKills,
            out IReadOnlyDictionary<string, int> totalMatchWeaponHeadshots)
        {
            if (store == null)
                throw new ArgumentNullException(nameof(store));

            string effectiveMapId = string.IsNullOrWhiteSpace(mapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : mapId.Trim();

            long unflushedXpDelta = Math.Max(0L, ClientShadowXp - _flushedXpWatermark);
            _flushKillsDeltaScratch.Clear();
            _flushHeadshotsDeltaScratch.Clear();

            totalMatchKills = 0;
            totalMatchHeadshots = 0;
            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                totalMatchKills += _clientKillsByWeapon[i];
                totalMatchHeadshots += _clientHeadshotsByWeapon[i];

                int killsDelta = Math.Max(0, _clientKillsByWeapon[i] - _flushedKillsByWeapon[i]);
                if (killsDelta > 0)
                    _flushKillsDeltaScratch[CoopSessionResilienceConstants.ResolveMasteryWeaponId((byte)i)] = killsDelta;

                int headshotsDelta = Math.Max(0, _clientHeadshotsByWeapon[i] - _flushedHeadshotsByWeapon[i]);
                if (headshotsDelta > 0)
                    _flushHeadshotsDeltaScratch[CoopSessionResilienceConstants.ResolveMasteryWeaponId((byte)i)] = headshotsDelta;
            }

            totalMatchBaseXp = Math.Max(0L, ClientShadowXp);
            long totalFinalXp = CoopRelayQuestDomain.ComputeExfilMatchXp(totalMatchBaseXp, isVictoryExfil);
            long totalBonusXp = Math.Max(0L, totalFinalXp - totalMatchBaseXp);
            int effectiveHighestWave = Math.Max(ClientShadowHighestWave, waveReached);

            store.CommitMatchOutcome(
                accountId,
                baseXpToAdd: unflushedXpDelta,
                isVictoryExfil,
                exfilBonusXpOverride: totalBonusXp,
                _flushKillsDeltaScratch,
                _flushHeadshotsDeltaScratch,
                effectiveMapId,
                effectiveHighestWave,
                exfilDurationSeconds,
                out MatchOutcomeCommitReceipt rawReceipt);

            FlushedWatermarkSequence = ClientAppliedSequence;
            _flushedXpWatermark = ClientShadowXp;
            if (effectiveHighestWave > _flushedHighestWave)
                _flushedHighestWave = effectiveHighestWave;

            for (int i = 0; i < CoopSessionResilienceConstants.MaxTrackedWeapons; i++)
            {
                if (_clientKillsByWeapon[i] > _flushedKillsByWeapon[i])
                    _flushedKillsByWeapon[i] = _clientKillsByWeapon[i];
                if (_clientHeadshotsByWeapon[i] > _flushedHeadshotsByWeapon[i])
                    _flushedHeadshotsByWeapon[i] = _clientHeadshotsByWeapon[i];
            }

            _flushKillsDeltaScratch.Clear();
            _flushHeadshotsDeltaScratch.Clear();

            receipt = rawReceipt.WithDisplayXpBreakdown(totalMatchBaseXp, totalFinalXp, totalBonusXp);
            totalMatchWeaponKills = _clientWeaponKillsView;
            totalMatchWeaponHeadshots = _clientWeaponHeadshotsView;
            return true;
        }

        private static bool IsValidSlot(int slot) => slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers;
    }
}
