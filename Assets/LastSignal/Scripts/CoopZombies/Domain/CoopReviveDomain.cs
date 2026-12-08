using System;

namespace LastSignal.CoopZombies.Domain
{
    public enum CoopReviveEventKind : byte
    {
        None = 0,
        EnteredDowned = 1,
        PerkDecayed = 2,
        ReviveStarted = 3,
        ReviveStopped = 4,
        ReviveCompleted = 5,
        EnteredDeadSpectator = 6,
        IntermissionRespawned = 7,
        SquadWipeTriggered = 8
    }

    public readonly struct CoopReviveEvent
    {
        public CoopReviveEventKind Kind { get; }
        public byte TargetSlot { get; }
        public byte ReviverSlot { get; }
        public int AuxInt { get; }
        public byte PerksDecayedCount { get; }

        public CoopReviveEvent(
            CoopReviveEventKind kind,
            byte targetSlot,
            byte reviverSlot = 0,
            int auxInt = 0,
            byte perksDecayedCount = 0)
        {
            Kind = kind;
            TargetSlot = targetSlot;
            ReviverSlot = reviverSlot;
            AuxInt = auxInt;
            PerksDecayedCount = perksDecayedCount;
        }
    }

    public readonly struct CoopPlayerVitalReplicatedSlot : IEquatable<CoopPlayerVitalReplicatedSlot>
    {
        public const byte FlagRegistered = 1 << 0;
        public const byte FlagBleeding = 1 << 1;
        public const byte FlagBeingRevived = 1 << 2;
        public const byte FlagInvulnerable = 1 << 3;
        public const byte FlagInGraceWindow = 1 << 4;
        public const byte FlagFieldMedicActive = 1 << 5;
        public const byte NoDecayedPerk = 255;

        public byte PlayerSlot { get; }
        public PlayerVitalState VitalState { get; }
        public byte HealthByte { get; }
        public byte MaxHealthByte { get; }
        public byte ArmorByte { get; }
        public ushort DownedRemainingCentiseconds { get; }
        public byte ReviveProgressByte { get; }
        public byte PrimaryReviverSlot { get; }
        public byte ActiveReviverMask { get; }
        public byte Flags { get; }
        public byte ActivePerksMask { get; }
        public byte PerksDecayedCount { get; }
        public byte LastDecayedPerkByte { get; }
        public ushort InvulnRemainingCentiseconds { get; }

        public bool IsRegistered => PlayerSlot >= 1 && PlayerSlot <= CoopSnapshotCodec.MaxPlayers && (Flags & FlagRegistered) != 0;
        public bool IsAlive => IsRegistered && VitalState == PlayerVitalState.Alive;
        public bool IsDowned => IsRegistered && VitalState == PlayerVitalState.Downed;
        public bool IsDeadSpectator => IsRegistered && VitalState == PlayerVitalState.DeadSpectator;
        public bool IsBleeding => (Flags & FlagBleeding) != 0;
        public bool IsBeingRevived => (Flags & FlagBeingRevived) != 0;
        public bool IsInvulnerable => (Flags & FlagInvulnerable) != 0;
        public bool IsInGraceWindow => (Flags & FlagInGraceWindow) != 0;
        public bool HasFieldMedicReviver => (Flags & FlagFieldMedicActive) != 0;
        public float DownedRemainingSeconds => DownedRemainingCentiseconds / 100f;
        public float ReviveProgress01 => ReviveProgressByte / 255f;
        public float InvulnRemainingSeconds => InvulnRemainingCentiseconds / 100f;
        public bool HasLastDecayedPerk => LastDecayedPerkByte != NoDecayedPerk && LastDecayedPerkByte <= (byte)PerkType.QuickHands;
        public PerkType LastDecayedPerk => HasLastDecayedPerk ? (PerkType)LastDecayedPerkByte : PerkType.VanguardRig;
        public int ActiveReviverCount => CountBits4(ActiveReviverMask);

        public CoopPlayerVitalReplicatedSlot(
            byte playerSlot,
            PlayerVitalState vitalState,
            byte healthByte,
            byte maxHealthByte,
            byte armorByte,
            ushort downedRemainingCentiseconds,
            byte reviveProgressByte,
            byte primaryReviverSlot,
            byte activeReviverMask,
            byte flags,
            byte activePerksMask,
            byte perksDecayedCount,
            byte lastDecayedPerkByte,
            ushort invulnRemainingCentiseconds)
        {
            PlayerSlot = playerSlot;
            VitalState = vitalState <= PlayerVitalState.DeadSpectator ? vitalState : PlayerVitalState.Alive;
            HealthByte = healthByte;
            MaxHealthByte = maxHealthByte;
            ArmorByte = armorByte;
            DownedRemainingCentiseconds = downedRemainingCentiseconds;
            ReviveProgressByte = reviveProgressByte;
            PrimaryReviverSlot = primaryReviverSlot;
            ActiveReviverMask = (byte)(activeReviverMask & 0x0F);
            Flags = flags;
            ActivePerksMask = activePerksMask;
            PerksDecayedCount = perksDecayedCount;
            LastDecayedPerkByte = lastDecayedPerkByte;
            InvulnRemainingCentiseconds = invulnRemainingCentiseconds;
        }

        private static int CountBits4(byte mask)
        {
            int count = 0;
            for (int i = 0; i < 4; i++)
            {
                if ((mask & (1 << i)) != 0)
                    count++;
            }
            return count;
        }

        public bool Equals(CoopPlayerVitalReplicatedSlot other)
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

        public override bool Equals(object obj) => obj is CoopPlayerVitalReplicatedSlot other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = PlayerSlot;
                hash = (hash * 397) ^ (int)VitalState;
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

        public static bool operator ==(CoopPlayerVitalReplicatedSlot left, CoopPlayerVitalReplicatedSlot right) => left.Equals(right);
        public static bool operator !=(CoopPlayerVitalReplicatedSlot left, CoopPlayerVitalReplicatedSlot right) => !left.Equals(right);
    }

    public enum SpectatorCameraMode : byte
    {
        TeammateFollow = 0,
        FreeOrbit = 1
    }

    /// <summary>
    /// Deterministic zero-allocation Spectator target cycling &amp; fallback selector (WP-05, REQ-VIS-004).
    /// </summary>
    public sealed class CoopSpectatorTargetSelector
    {
        public int CurrentTargetSlot { get; private set; }
        public SpectatorCameraMode Mode { get; private set; } = SpectatorCameraMode.TeammateFollow;

        public void Reset()
        {
            CurrentTargetSlot = 0;
            Mode = SpectatorCameraMode.TeammateFollow;
        }

        public void SetMode(SpectatorCameraMode mode)
        {
            Mode = mode;
        }

        public SpectatorCameraMode ToggleMode(int localSlot, ReadOnlySpan<CoopPlayerVitalReplicatedSlot> slots)
        {
            if (Mode == SpectatorCameraMode.TeammateFollow)
            {
                Mode = SpectatorCameraMode.FreeOrbit;
            }
            else
            {
                Mode = SpectatorCameraMode.TeammateFollow;
                ValidateCurrentTarget(localSlot, slots);
            }
            return Mode;
        }

        public int SelectInitialTarget(int localSlot, ReadOnlySpan<CoopPlayerVitalReplicatedSlot> slots)
        {
            int bestAlive = 0;
            int bestDowned = 0;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if (slot == localSlot)
                    continue;

                if (!TryFindSlot(slots, slot, out CoopPlayerVitalReplicatedSlot s) || !s.IsRegistered)
                    continue;

                if (s.VitalState == PlayerVitalState.Alive && bestAlive == 0)
                    bestAlive = slot;
                else if (s.VitalState == PlayerVitalState.Downed && bestDowned == 0)
                    bestDowned = slot;
            }

            CurrentTargetSlot = bestAlive != 0 ? bestAlive : bestDowned;
            Mode = CurrentTargetSlot != 0 ? SpectatorCameraMode.TeammateFollow : SpectatorCameraMode.FreeOrbit;
            return CurrentTargetSlot;
        }

        public int ValidateCurrentTarget(int localSlot, ReadOnlySpan<CoopPlayerVitalReplicatedSlot> slots)
        {
            if (CurrentTargetSlot >= 1 &&
                CurrentTargetSlot <= CoopSnapshotCodec.MaxPlayers &&
                CurrentTargetSlot != localSlot &&
                TryFindSlot(slots, CurrentTargetSlot, out CoopPlayerVitalReplicatedSlot current) &&
                current.IsRegistered &&
                current.VitalState != PlayerVitalState.DeadSpectator)
            {
                return CurrentTargetSlot;
            }

            return SelectInitialTarget(localSlot, slots);
        }

        public int CycleTarget(int localSlot, int direction, ReadOnlySpan<CoopPlayerVitalReplicatedSlot> slots)
        {
            int step = direction >= 0 ? 1 : -1;
            int startSlot = CurrentTargetSlot >= 1 && CurrentTargetSlot <= CoopSnapshotCodec.MaxPlayers
                ? CurrentTargetSlot
                : localSlot;

            for (int offset = 1; offset <= CoopSnapshotCodec.MaxPlayers; offset++)
            {
                int candidateZero = ((startSlot - 1 + (step * offset)) % CoopSnapshotCodec.MaxPlayers + CoopSnapshotCodec.MaxPlayers) % CoopSnapshotCodec.MaxPlayers;
                int candidateSlot = candidateZero + 1;
                if (candidateSlot == localSlot)
                    continue;

                if (TryFindSlot(slots, candidateSlot, out CoopPlayerVitalReplicatedSlot s) &&
                    s.IsRegistered &&
                    s.VitalState != PlayerVitalState.DeadSpectator)
                {
                    CurrentTargetSlot = candidateSlot;
                    Mode = SpectatorCameraMode.TeammateFollow;
                    return CurrentTargetSlot;
                }
            }

            CurrentTargetSlot = 0;
            Mode = SpectatorCameraMode.FreeOrbit;
            return 0;
        }

        public int CountValidTargets(int localSlot, ReadOnlySpan<CoopPlayerVitalReplicatedSlot> slots)
        {
            int count = 0;
            for (int i = 0; i < slots.Length; i++)
            {
                ref readonly CoopPlayerVitalReplicatedSlot s = ref slots[i];
                if (s.IsRegistered && s.PlayerSlot != localSlot && s.VitalState != PlayerVitalState.DeadSpectator)
                    count++;
            }
            return count;
        }

        private static bool TryFindSlot(ReadOnlySpan<CoopPlayerVitalReplicatedSlot> slots, int slot, out CoopPlayerVitalReplicatedSlot found)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].PlayerSlot == slot)
                {
                    found = slots[i];
                    return true;
                }
            }
            found = default;
            return false;
        }
    }

    /// <summary>
    /// Host-Authoritative Pure C# Downed, 15s+10s LIFO Perk Decay, 4s/2s Multi-Reviver Arbitration,
    /// Intermission Respawn, and Immediate SquadWipe Domain State Machine (S028 WP-01..WP-06).
    /// Zero heap allocations per tick.
    /// </summary>
    public sealed class CoopReviveDomain
    {
        public const float MultiReviverMaxAssistMultiplier = 1.25f;
        public const float ReviveHoldGraceMaxRangeMeters = 2.75f;
        public const float ReviveBreakGraceSeconds = 0.25f;
        public const float ReviveProgressDecayRatePerSecond = 0.75f;
        private const float ReviveCompletionEpsilon = 1e-4f;
        public const int IntermissionRespawnSignalPointsFloor = 500;
        public const int IntermissionRespawnM9AmmoInMag = 15;
        public const int IntermissionRespawnM9ReserveAmmo = 120;

        private struct SlotRuntimeState
        {
            public bool Registered;
            public PlayerVitalState VitalState;
            public float CurrentHp;
            public float MaxHp;
            public float CurrentArmor;
            public bool IsBleeding;
            public float InvulnRemainingSeconds;
            public float ReviveProgress01;
            public byte ActiveReviverMask;
            public byte PrimaryReviverSlot;
            public byte LastPerksDecayedCount;
            public bool WasBeingRevived;
        }

        private readonly SlotRuntimeState[] _slots = new SlotRuntimeState[CoopSnapshotCodec.MaxPlayers];
        private readonly CoopPlayerVitalReplicatedSlot[] _clientMirror = new CoopPlayerVitalReplicatedSlot[CoopSnapshotCodec.MaxPlayers];
        private readonly bool[] _clientMirrorValid = new bool[CoopSnapshotCodec.MaxPlayers];

        public bool IsSquadWipe { get; private set; }
        public int LastRespawnWave { get; private set; }

        public void Reset()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i] = default;
                _clientMirror[i] = default;
                _clientMirrorValid[i] = false;
            }
            IsSquadWipe = false;
            LastRespawnWave = 0;
        }

        public bool IsSlotRegistered(int slot)
        {
            return IsValidSlot(slot) && _slots[slot - 1].Registered;
        }

        public void RegisterPlayer(int slot, bool hasVanguardRig = false)
        {
            if (!IsValidSlot(slot))
                return;

            ref SlotRuntimeState state = ref _slots[slot - 1];
            float maxHp = hasVanguardRig ? BalanceCatalog.VanguardRigMaxHp : BalanceCatalog.BaseMaxHp;
            if (!state.Registered)
            {
                state = new SlotRuntimeState
                {
                    Registered = true,
                    VitalState = PlayerVitalState.Alive,
                    CurrentHp = maxHp,
                    MaxHp = maxHp,
                    CurrentArmor = 0f,
                    IsBleeding = false,
                    InvulnRemainingSeconds = 0f,
                    ReviveProgress01 = 0f,
                    ActiveReviverMask = 0,
                    PrimaryReviverSlot = 0,
                    LastPerksDecayedCount = 0,
                    WasBeingRevived = false
                };
            }
            else
            {
                state.MaxHp = maxHp;
                if (state.CurrentHp <= 0f && state.VitalState == PlayerVitalState.Alive)
                    state.CurrentHp = maxHp;
            }
        }

        public bool UnregisterPlayer(int slot, CoopEconomyEscrow escrow, bool isSoloMatch, out bool triggeredSquadWipe)
        {
            return UnregisterPlayer(slot, escrow, isSoloMatch, out triggeredSquadWipe, out _);
        }

        public bool UnregisterPlayer(
            int slot,
            CoopEconomyEscrow escrow,
            bool isSoloMatch,
            out bool triggeredSquadWipe,
            out bool cancelledActiveRevive)
        {
            triggeredSquadWipe = false;
            cancelledActiveRevive = false;
            if (!IsValidSlot(slot))
                return false;

            ref SlotRuntimeState state = ref _slots[slot - 1];
            if (!state.Registered)
                return false;

            byte reviverBit = (byte)(1 << (slot - 1));
            bool wasRevivingOther = false;
            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                if (i + 1 == slot)
                    continue;
                if (_slots[i].Registered && (_slots[i].ActiveReviverMask & reviverBit) != 0)
                {
                    wasRevivingOther = true;
                    break;
                }
            }

            bool wasDownedBeingRevived = state.VitalState == PlayerVitalState.Downed && state.ActiveReviverMask != 0;
            cancelledActiveRevive = wasRevivingOther || wasDownedBeingRevived;

            ClearOutgoingReviveHoldsBy(slot);
            state = default;
            _clientMirror[slot - 1] = default;
            _clientMirrorValid[slot - 1] = false;

            if (!IsSquadWipe && EvaluateSquadWipe(escrow, isSoloMatch))
            {
                IsSquadWipe = true;
                triggeredSquadWipe = true;
            }
            return true;
        }

        public void SyncPlayerHealthFromVitals(
            int slot,
            float currentHp,
            float maxHp,
            float currentArmor,
            bool isBleeding,
            float invulnRemainingSeconds)
        {
            if (!IsValidSlot(slot))
                return;

            ref SlotRuntimeState state = ref _slots[slot - 1];
            if (!state.Registered)
                RegisterPlayer(slot, maxHp > BalanceCatalog.BaseMaxHp + 1f);

            if (!float.IsNaN(maxHp) && !float.IsInfinity(maxHp) && maxHp > 0f)
                state.MaxHp = maxHp;
            if (!float.IsNaN(currentHp) && !float.IsInfinity(currentHp))
                state.CurrentHp = Math.Max(0f, Math.Min(state.MaxHp, currentHp));
            if (!float.IsNaN(currentArmor) && !float.IsInfinity(currentArmor))
                state.CurrentArmor = Math.Max(0f, Math.Min(BalanceCatalog.MaxArmorPoints, currentArmor));
            state.IsBleeding = state.VitalState == PlayerVitalState.Alive && isBleeding;
            if (!float.IsNaN(invulnRemainingSeconds) && !float.IsInfinity(invulnRemainingSeconds))
                state.InvulnRemainingSeconds = Math.Max(state.InvulnRemainingSeconds, Math.Max(0f, invulnRemainingSeconds));
        }

        public bool TryEnterDowned(
            int slot,
            CoopEconomyEscrow escrow,
            bool isSoloMatch,
            out bool triggeredSquadWipe)
        {
            triggeredSquadWipe = false;
            if (!IsValidSlot(slot) || escrow == null)
                return false;

            RegisterPlayer(slot);
            ref SlotRuntimeState state = ref _slots[slot - 1];
            if (state.VitalState == PlayerVitalState.DeadSpectator)
                return false;

            // If this player was reviving someone else when downed, release their hold immediately (primary handoff if applicable).
            ClearOutgoingReviveHoldsBy(slot);

            var pid = new MatchPlayerId(slot);
            PlayerMatchLedger ledger = escrow.GetPlayer(pid);

            if (isSoloMatch && ledger.SelfReviveCharges <= 0)
            {
                escrow.EnterDownedState(pid);
                escrow.TickDownedState(pid, BalanceCatalog.DownedBleedoutSeconds + 1f, isBeingRevived: false);
                state.VitalState = PlayerVitalState.DeadSpectator;
                state.CurrentHp = 0f;
                state.IsBleeding = false;
                state.ReviveProgress01 = 0f;
                state.ActiveReviverMask = 0;
                state.PrimaryReviverSlot = 0;
                IsSquadWipe = true;
                triggeredSquadWipe = true;
                return true;
            }

            if (state.VitalState != PlayerVitalState.Downed)
            {
                escrow.EnterDownedState(pid);
                state.VitalState = PlayerVitalState.Downed;
                state.CurrentHp = 0f;
                state.IsBleeding = false;
                state.InvulnRemainingSeconds = 0f;
                state.ReviveProgress01 = 0f;
                state.ActiveReviverMask = 0;
                state.PrimaryReviverSlot = 0;
                state.LastPerksDecayedCount = 0;
                state.WasBeingRevived = false;
            }

            if (!IsSquadWipe && EvaluateSquadWipe(escrow, isSoloMatch))
            {
                IsSquadWipe = true;
                triggeredSquadWipe = true;
            }

            return true;
        }

        public bool SetReviveHold(
            int reviverSlot,
            int targetSlot,
            bool isHolding,
            CoopEconomyEscrow escrow,
            bool isSoloMatch,
            bool withinRangeAndLos = true)
        {
            if (!IsValidSlot(reviverSlot) || escrow == null)
                return false;

            if (!isHolding)
            {
                if (targetSlot == 0)
                    return ClearOutgoingReviveHoldsBy(reviverSlot);
                if (!IsValidSlot(targetSlot))
                    return false;
                return RemoveReviverFromTarget(reviverSlot, ref _slots[targetSlot - 1]);
            }

            if (!withinRangeAndLos || !IsValidSlot(targetSlot))
                return false;

            ref SlotRuntimeState reviver = ref _slots[reviverSlot - 1];
            ref SlotRuntimeState target = ref _slots[targetSlot - 1];
            if (!reviver.Registered || !target.Registered)
                return false;

            var targetPid = new MatchPlayerId(targetSlot);
            var reviverPid = new MatchPlayerId(reviverSlot);
            if (!escrow.HasPlayer(targetPid) || !escrow.HasPlayer(reviverPid))
                return false;

            PlayerMatchLedger targetLedger = escrow.GetPlayer(targetPid);
            if (!targetLedger.IsDowned || targetLedger.IsDead)
                return false;

            target.VitalState = PlayerVitalState.Downed;

            if (reviverSlot == targetSlot)
            {
                if (!isSoloMatch || targetLedger.SelfReviveCharges <= 0)
                    return false;
            }
            else
            {
                PlayerMatchLedger reviverLedger = escrow.GetPlayer(reviverPid);
                if (reviverLedger.IsDowned || reviverLedger.IsDead || reviver.VitalState != PlayerVitalState.Alive)
                    return false;
            }

            // A reviver can only hold on one target at a time.
            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                if (i + 1 != targetSlot)
                    RemoveReviverFromTarget(reviverSlot, ref _slots[i]);
            }

            byte bit = (byte)(1 << (reviverSlot - 1));
            bool changed = (target.ActiveReviverMask & bit) == 0;
            target.ActiveReviverMask |= bit;
            if (target.PrimaryReviverSlot == 0 || (target.ActiveReviverMask & (1 << (target.PrimaryReviverSlot - 1))) == 0)
                target.PrimaryReviverSlot = (byte)reviverSlot;

            return changed || target.PrimaryReviverSlot == reviverSlot;
        }

        public byte GetActiveReviverMask(int targetSlot)
        {
            return IsValidSlot(targetSlot) ? _slots[targetSlot - 1].ActiveReviverMask : (byte)0;
        }

        public byte GetPrimaryReviverSlot(int targetSlot)
        {
            return IsValidSlot(targetSlot) ? _slots[targetSlot - 1].PrimaryReviverSlot : (byte)0;
        }

        public float GetReviveProgress01(int targetSlot)
        {
            return IsValidSlot(targetSlot) ? _slots[targetSlot - 1].ReviveProgress01 : 0f;
        }

        public bool IsSlotBeingRevived(int targetSlot)
        {
            return IsValidSlot(targetSlot) && _slots[targetSlot - 1].ActiveReviverMask != 0;
        }

        public bool HasAnyFieldMedicReviver(int targetSlot, CoopEconomyEscrow escrow)
        {
            if (!IsValidSlot(targetSlot) || escrow == null)
                return false;

            byte mask = _slots[targetSlot - 1].ActiveReviverMask;
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if ((mask & (1 << (slot - 1))) == 0)
                    continue;
                var pid = new MatchPlayerId(slot);
                if (escrow.HasPlayer(pid) && escrow.GetPlayer(pid).HasPerk(PerkType.FieldMedic))
                    return true;
            }
            return false;
        }

        public float ComputeEffectiveReviveDurationSeconds(int targetSlot, CoopEconomyEscrow escrow)
        {
            if (!IsValidSlot(targetSlot))
                return BalanceCatalog.BaseReviveDurationSeconds;

            byte mask = _slots[targetSlot - 1].ActiveReviverMask;
            int count = 0;
            bool hasFieldMedic = false;
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if ((mask & (1 << (slot - 1))) == 0)
                    continue;
                count++;
                if (escrow != null)
                {
                    var pid = new MatchPlayerId(slot);
                    if (escrow.HasPlayer(pid) && escrow.GetPlayer(pid).HasPerk(PerkType.FieldMedic))
                        hasFieldMedic = true;
                }
            }

            float baseDuration = hasFieldMedic
                ? BalanceCatalog.FieldMedicReviveDurationSeconds
                : BalanceCatalog.BaseReviveDurationSeconds;
            if (count >= 2)
                baseDuration /= MultiReviverMaxAssistMultiplier;
            return baseDuration;
        }

        public void Tick(
            float dt,
            CoopEconomyEscrow escrow,
            bool isSoloMatch,
            Func<int, CommandId> nextCommandId,
            Span<CoopReviveEvent> eventsOut,
            out int eventCount)
        {
            eventCount = 0;
            if (escrow == null || float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                return;

            // 1. Validate all active revivers before advancing downed timers
            for (int targetIdx = 0; targetIdx < CoopSnapshotCodec.MaxPlayers; targetIdx++)
            {
                ref SlotRuntimeState target = ref _slots[targetIdx];
                if (!target.Registered || target.ActiveReviverMask == 0)
                    continue;

                int targetSlot = targetIdx + 1;
                for (int revSlot = 1; revSlot <= CoopSnapshotCodec.MaxPlayers; revSlot++)
                {
                    byte bit = (byte)(1 << (revSlot - 1));
                    if ((target.ActiveReviverMask & bit) == 0)
                        continue;

                    ref SlotRuntimeState revState = ref _slots[revSlot - 1];
                    var revPid = new MatchPlayerId(revSlot);
                    bool selfAllowed = revSlot == targetSlot && isSoloMatch &&
                        escrow.HasPlayer(revPid) && escrow.GetPlayer(revPid).SelfReviveCharges > 0;
                    bool teammateAllowed = revSlot != targetSlot &&
                        revState.Registered &&
                        revState.VitalState == PlayerVitalState.Alive &&
                        escrow.HasPlayer(revPid) &&
                        !escrow.GetPlayer(revPid).IsDowned &&
                        !escrow.GetPlayer(revPid).IsDead;

                    if (!selfAllowed && !teammateAllowed)
                        RemoveReviverFromTarget(revSlot, ref target);
                }
            }

            // 2. Step each slot's downed decay, revive hold, and post-revive invuln
            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                ref SlotRuntimeState state = ref _slots[i];
                if (!state.Registered)
                    continue;

                byte slot = (byte)(i + 1);
                var pid = new MatchPlayerId(slot);
                if (!escrow.HasPlayer(pid))
                    continue;

                PlayerMatchLedger ledger = escrow.GetPlayer(pid);
                if (state.InvulnRemainingSeconds > 0f && dt > 0f)
                    state.InvulnRemainingSeconds = Math.Max(0f, state.InvulnRemainingSeconds - dt);

                // Sync state from authoritative ledger if externally entered Downed/Dead
                if (ledger.IsDead && state.VitalState != PlayerVitalState.DeadSpectator)
                {
                    state.VitalState = PlayerVitalState.DeadSpectator;
                    state.CurrentHp = 0f;
                    state.IsBleeding = false;
                    state.ActiveReviverMask = 0;
                    state.PrimaryReviverSlot = 0;
                    state.ReviveProgress01 = 0f;
                    state.WasBeingRevived = false;
                    PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(CoopReviveEventKind.EnteredDeadSpectator, slot));
                    continue;
                }

                if (ledger.IsDowned && state.VitalState == PlayerVitalState.Alive)
                {
                    state.VitalState = PlayerVitalState.Downed;
                    state.CurrentHp = 0f;
                    state.IsBleeding = false;
                    state.LastPerksDecayedCount = (byte)Math.Min(255, ledger.PerksDecayedCount);
                    PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(CoopReviveEventKind.EnteredDowned, slot));
                }
                else if (!ledger.IsDowned && !ledger.IsDead && state.VitalState == PlayerVitalState.Downed)
                {
                    // Externally revived
                    state.VitalState = PlayerVitalState.Alive;
                    state.MaxHp = ledger.HasPerk(PerkType.VanguardRig) ? BalanceCatalog.VanguardRigMaxHp : BalanceCatalog.BaseMaxHp;
                    state.CurrentHp = state.MaxHp;
                    state.CurrentArmor = 0f;
                    state.IsBleeding = false;
                    state.ReviveProgress01 = 0f;
                    state.ActiveReviverMask = 0;
                    state.PrimaryReviverSlot = 0;
                    state.WasBeingRevived = false;
                }

                if (state.VitalState != PlayerVitalState.Downed)
                    continue;

                bool beingRevived = state.ActiveReviverMask != 0;
                if (beingRevived && !state.WasBeingRevived)
                    PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(CoopReviveEventKind.ReviveStarted, slot, state.PrimaryReviverSlot));
                else if (!beingRevived && state.WasBeingRevived)
                    PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(CoopReviveEventKind.ReviveStopped, slot, state.PrimaryReviverSlot));
                state.WasBeingRevived = beingRevived;

                if (!beingRevived)
                {
                    if (dt > 0f && state.ReviveProgress01 > 0f)
                        state.ReviveProgress01 = Math.Max(0f, state.ReviveProgress01 - dt * ReviveProgressDecayRatePerSecond);

                    if (dt > 0f)
                    {
                        escrow.TickDownedStateWithLossCount(
                            pid,
                            dt,
                            isBeingRevived: false,
                            out int perksLost,
                            out PerkType lastLostPerk,
                            out bool hasLastLost);

                        state.MaxHp = ledger.HasPerk(PerkType.VanguardRig)
                            ? BalanceCatalog.VanguardRigMaxHp
                            : BalanceCatalog.BaseMaxHp;

                        if (ledger.IsDead)
                        {
                            state.VitalState = PlayerVitalState.DeadSpectator;
                            state.CurrentHp = 0f;
                            state.IsBleeding = false;
                            state.ActiveReviverMask = 0;
                            state.PrimaryReviverSlot = 0;
                            state.ReviveProgress01 = 0f;
                            state.WasBeingRevived = false;
                            state.LastPerksDecayedCount = (byte)Math.Min(255, ledger.PerksDecayedCount);
                            PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(
                                CoopReviveEventKind.EnteredDeadSpectator,
                                slot,
                                0,
                                auxInt: perksLost,
                                perksDecayedCount: state.LastPerksDecayedCount));
                        }
                        else if (perksLost > 0)
                        {
                            state.LastPerksDecayedCount = (byte)Math.Min(255, ledger.PerksDecayedCount);
                            PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(
                                CoopReviveEventKind.PerkDecayed,
                                slot,
                                0,
                                auxInt: hasLastLost ? (int)lastLostPerk : -1,
                                perksDecayedCount: state.LastPerksDecayedCount));
                        }
                    }
                    continue;
                }

                // Being actively revived -> bleedout timer paused
                escrow.TickDownedState(pid, dt, isBeingRevived: true);

                float duration = ComputeEffectiveReviveDurationSeconds(slot, escrow);
                if (dt > 0f)
                    state.ReviveProgress01 = Math.Min(1f, state.ReviveProgress01 + (dt / Math.Max(0.1f, duration)));

                if (state.ReviveProgress01 >= 1.0f - ReviveCompletionEpsilon)
                {
                    byte primarySlot = state.PrimaryReviverSlot;
                    if (primarySlot < 1 || primarySlot > CoopSnapshotCodec.MaxPlayers)
                        primarySlot = ResolveLowestActiveReviverSlot(state.ActiveReviverMask);

                    CommandId cmd = nextCommandId != null
                        ? nextCommandId(primarySlot)
                        : new CommandId(primarySlot, 1L);

                    bool committed = false;
                    int rewardSp = 0;
                    if (isSoloMatch && primarySlot == slot)
                    {
                        committed = escrow.TryConsumeSoloSelfRevive(cmd, pid) == TransactionStatus.Committed;
                    }
                    else if (primarySlot >= 1 && primarySlot <= CoopSnapshotCodec.MaxPlayers)
                    {
                        TransactionResult tx = escrow.RevivePlayer(cmd, new MatchPlayerId(primarySlot), pid);
                        committed = tx.Succeeded;
                        rewardSp = tx.SignalPointsDelta;
                    }

                    if (committed)
                    {
                        float revivedMaxHp = ledger.HasPerk(PerkType.VanguardRig)
                            ? BalanceCatalog.VanguardRigMaxHp
                            : BalanceCatalog.BaseMaxHp;
                        state.VitalState = PlayerVitalState.Alive;
                        state.MaxHp = revivedMaxHp;
                        state.CurrentHp = revivedMaxHp;
                        state.CurrentArmor = 0f;
                        state.IsBleeding = false;
                        state.InvulnRemainingSeconds = BalanceCatalog.PostReviveInvulnerabilitySeconds;
                        state.ReviveProgress01 = 0f;
                        state.ActiveReviverMask = 0;
                        state.PrimaryReviverSlot = 0;
                        state.LastPerksDecayedCount = 0;
                        state.WasBeingRevived = false;

                        PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(
                            CoopReviveEventKind.ReviveCompleted,
                            slot,
                            primarySlot,
                            auxInt: rewardSp));
                    }
                }
            }

            if (!IsSquadWipe && EvaluateSquadWipe(escrow, isSoloMatch))
            {
                IsSquadWipe = true;
                PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(CoopReviveEventKind.SquadWipeTriggered, 0));
            }
        }

        public int HandleIntermissionRespawn(
            int waveNumber,
            CoopEconomyEscrow escrow,
            Span<CoopReviveEvent> eventsOut,
            out int eventCount,
            int minSignalPointsFloor = IntermissionRespawnSignalPointsFloor)
        {
            eventCount = 0;
            if (escrow == null)
                return 0;

            Span<byte> respawnedSlots = stackalloc byte[CoopSnapshotCodec.MaxPlayers];
            int count = escrow.RespawnDeadSpectatorsOnIntermission(respawnedSlots, minSignalPointsFloor);
            if (count <= 0)
                return 0;

            LastRespawnWave = waveNumber;
            for (int i = 0; i < count; i++)
            {
                byte slot = respawnedSlots[i];
                if (!IsValidSlot(slot))
                    continue;

                ref SlotRuntimeState state = ref _slots[slot - 1];
                state.Registered = true;
                state.VitalState = PlayerVitalState.Alive;
                state.MaxHp = BalanceCatalog.BaseMaxHp;
                state.CurrentHp = BalanceCatalog.BaseMaxHp;
                state.CurrentArmor = 0f;
                state.IsBleeding = false;
                state.InvulnRemainingSeconds = 0f;
                state.ReviveProgress01 = 0f;
                state.ActiveReviverMask = 0;
                state.PrimaryReviverSlot = 0;
                state.LastPerksDecayedCount = 0;
                state.WasBeingRevived = false;

                PushEvent(eventsOut, ref eventCount, new CoopReviveEvent(
                    CoopReviveEventKind.IntermissionRespawned,
                    slot,
                    0,
                    auxInt: waveNumber));
            }

            return count;
        }

        public bool EvaluateSquadWipe(CoopEconomyEscrow escrow, bool isSoloMatch)
        {
            if (escrow == null)
                return false;

            int registeredCount = 0;
            int aliveCount = 0;
            int soloDownedWithSelfRevive = 0;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if (!_slots[slot - 1].Registered)
                    continue;

                var pid = new MatchPlayerId(slot);
                if (!escrow.HasPlayer(pid))
                    continue;

                registeredCount++;
                PlayerMatchLedger ledger = escrow.GetPlayer(pid);
                if (!ledger.IsDowned && !ledger.IsDead)
                {
                    aliveCount++;
                }
                else if (isSoloMatch && ledger.IsDowned && !ledger.IsDead && ledger.SelfReviveCharges > 0)
                {
                    soloDownedWithSelfRevive++;
                }
            }

            return registeredCount > 0 && aliveCount == 0 && soloDownedWithSelfRevive == 0;
        }

        public CoopPlayerVitalReplicatedSlot CaptureSlotSnapshot(int slot, CoopEconomyEscrow escrow)
        {
            if (!IsValidSlot(slot) || !_slots[slot - 1].Registered)
                return default;

            ref readonly SlotRuntimeState state = ref _slots[slot - 1];
            var pid = new MatchPlayerId(slot);
            PlayerMatchLedger ledger = escrow != null && escrow.HasPlayer(pid) ? escrow.GetPlayer(pid) : null;

            PlayerVitalState vitalState = ledger != null ? ledger.VitalState : state.VitalState;
            float remainingSec = ledger != null ? ledger.DownedRemainingSeconds : 0f;
            ushort remainingCs = (ushort)Math.Max(0, Math.Min(ushort.MaxValue, (int)Math.Round(remainingSec * 100f)));
            ushort invulnCs = (ushort)Math.Max(0, Math.Min(ushort.MaxValue, (int)Math.Round(state.InvulnRemainingSeconds * 100f)));

            byte hpByte = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(state.CurrentHp)));
            byte maxHpByte = (byte)Math.Max(1, Math.Min(255, (int)Math.Round(state.MaxHp)));
            byte armorByte = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(state.CurrentArmor)));
            byte revProgressByte = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(state.ReviveProgress01 * 255f)));

            byte flags = CoopPlayerVitalReplicatedSlot.FlagRegistered;
            if (state.IsBleeding && vitalState == PlayerVitalState.Alive)
                flags |= CoopPlayerVitalReplicatedSlot.FlagBleeding;
            if (state.ActiveReviverMask != 0 && vitalState == PlayerVitalState.Downed)
                flags |= CoopPlayerVitalReplicatedSlot.FlagBeingRevived;
            if (state.InvulnRemainingSeconds > 0f && vitalState == PlayerVitalState.Alive)
                flags |= CoopPlayerVitalReplicatedSlot.FlagInvulnerable;
            if (ledger != null && ledger.IsInDownedGraceWindow)
                flags |= CoopPlayerVitalReplicatedSlot.FlagInGraceWindow;
            if (HasAnyFieldMedicReviver(slot, escrow))
                flags |= CoopPlayerVitalReplicatedSlot.FlagFieldMedicActive;

            byte perksMask = ledger != null
                ? CoopReplicatedPlayerLedger.EncodePerksMask(ledger.ActivePerks)
                : (byte)0;
            byte decayedCount = ledger != null
                ? (byte)Math.Max(0, Math.Min(255, ledger.PerksDecayedCount))
                : state.LastPerksDecayedCount;
            byte lastDecayedByte = ledger != null && ledger.HasLastDecayedPerk
                ? (byte)ledger.LastDecayedPerk
                : CoopPlayerVitalReplicatedSlot.NoDecayedPerk;

            return new CoopPlayerVitalReplicatedSlot(
                (byte)slot,
                vitalState,
                hpByte,
                maxHpByte,
                armorByte,
                remainingCs,
                revProgressByte,
                state.PrimaryReviverSlot,
                state.ActiveReviverMask,
                flags,
                perksMask,
                decayedCount,
                lastDecayedByte,
                invulnCs);
        }

        public void ApplyReplicatedSlotSnapshot(in CoopPlayerVitalReplicatedSlot snapshot)
        {
            if (!IsValidSlot(snapshot.PlayerSlot))
                return;

            int idx = snapshot.PlayerSlot - 1;
            if (!snapshot.IsRegistered)
            {
                _clientMirror[idx] = default;
                _clientMirrorValid[idx] = false;
                return;
            }

            _clientMirror[idx] = snapshot;
            _clientMirrorValid[idx] = true;
        }

        public void ClearClientMirrorSlot(int slot)
        {
            if (!IsValidSlot(slot))
                return;
            _clientMirror[slot - 1] = default;
            _clientMirrorValid[slot - 1] = false;
        }

        public bool TryGetClientMirrorSlot(int slot, out CoopPlayerVitalReplicatedSlot snapshot)
        {
            if (IsValidSlot(slot) && _clientMirrorValid[slot - 1])
            {
                snapshot = _clientMirror[slot - 1];
                return true;
            }
            snapshot = default;
            return false;
        }

        public int CopyAllClientMirrorSlots(Span<CoopPlayerVitalReplicatedSlot> destination)
        {
            int written = 0;
            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers && written < destination.Length; i++)
            {
                if (_clientMirrorValid[i])
                    destination[written++] = _clientMirror[i];
            }
            return written;
        }

        public void SetSquadWipeFlag(bool isSquadWipe)
        {
            IsSquadWipe = isSquadWipe;
        }

        private bool ClearOutgoingReviveHoldsBy(int reviverSlot)
        {
            if (!IsValidSlot(reviverSlot))
                return false;

            bool anyRemoved = false;
            for (int i = 0; i < CoopSnapshotCodec.MaxPlayers; i++)
            {
                if (RemoveReviverFromTarget(reviverSlot, ref _slots[i]))
                    anyRemoved = true;
            }
            return anyRemoved;
        }

        private static bool RemoveReviverFromTarget(int reviverSlot, ref SlotRuntimeState target)
        {
            if (!IsValidSlot(reviverSlot))
                return false;

            byte bit = (byte)(1 << (reviverSlot - 1));
            if ((target.ActiveReviverMask & bit) == 0)
                return false;

            target.ActiveReviverMask &= (byte)~bit;
            if (target.PrimaryReviverSlot == reviverSlot)
                target.PrimaryReviverSlot = ResolveLowestActiveReviverSlot(target.ActiveReviverMask);
            return true;
        }

        private static byte ResolveLowestActiveReviverSlot(byte mask)
        {
            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                if ((mask & (1 << (slot - 1))) != 0)
                    return (byte)slot;
            }
            return 0;
        }

        private static bool IsValidSlot(int slot) => slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers;

        private static void PushEvent(Span<CoopReviveEvent> eventsOut, ref int eventCount, in CoopReviveEvent evt)
        {
            if (eventCount < eventsOut.Length)
                eventsOut[eventCount++] = evt;
        }
    }
}
