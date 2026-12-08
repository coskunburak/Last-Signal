using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public enum RelayQuestStage : byte
    {
        AwaitPower = 0,
        AlignNodes = 1,
        AwaitWave15 = 2,
        ExfilUnlocked = 3,
        ExfilInProgress = 4,
        ExfilCompleted = 5
    }

    public enum RelayNodeDefenseState : byte
    {
        LockedPowerOff = 0,
        Ready = 1,
        Defending = 2,
        PausedGrace = 3,
        Decaying = 4,
        Aligned = 5
    }

    public readonly struct CoopRelayQuestReplicatedState : IEquatable<CoopRelayQuestReplicatedState>
    {
        public RelayQuestStage Stage { get; }
        public byte AlignedNodesBitmask { get; }
        public sbyte ActiveNodeIndex { get; }
        public ushort ActiveProgressBasisPoints { get; }
        public RelayNodeDefenseState ActiveNodeState { get; }
        public ushort PauseGraceRemainingCentiseconds { get; }
        public ushort ExfilRemainingCentiseconds { get; }
        public uint Revision { get; }

        public float ActiveProgress01 => ActiveProgressBasisPoints / 10000f;
        public float PauseGraceRemainingSeconds => PauseGraceRemainingCentiseconds / 100f;
        public float ExfilRemainingSeconds => ExfilRemainingCentiseconds / 100f;

        public int AlignedCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
                {
                    if ((AlignedNodesBitmask & (1 << i)) != 0)
                        count++;
                }
                return count;
            }
        }

        public bool AreAllNodesAligned => AlignedCount >= BalanceCatalog.RelayNodeCount;

        public bool IsNodeAligned(int nodeIndex)
        {
            if (nodeIndex < 0 || nodeIndex >= BalanceCatalog.RelayNodeCount)
                return false;
            return (AlignedNodesBitmask & (1 << nodeIndex)) != 0;
        }

        public CoopRelayQuestReplicatedState(
            RelayQuestStage stage,
            byte alignedNodesBitmask,
            sbyte activeNodeIndex,
            ushort activeProgressBasisPoints,
            RelayNodeDefenseState activeNodeState,
            ushort pauseGraceRemainingCentiseconds,
            ushort exfilRemainingCentiseconds,
            uint revision)
        {
            Stage = stage <= RelayQuestStage.ExfilCompleted ? stage : RelayQuestStage.AwaitPower;
            AlignedNodesBitmask = (byte)(alignedNodesBitmask & 0x07);
            ActiveNodeIndex = activeNodeIndex >= 0 && activeNodeIndex < BalanceCatalog.RelayNodeCount
                ? activeNodeIndex
                : (sbyte)-1;
            ActiveProgressBasisPoints = activeProgressBasisPoints > 10000 ? (ushort)10000 : activeProgressBasisPoints;
            ActiveNodeState = activeNodeState <= RelayNodeDefenseState.Aligned
                ? activeNodeState
                : RelayNodeDefenseState.LockedPowerOff;
            PauseGraceRemainingCentiseconds = pauseGraceRemainingCentiseconds;
            ExfilRemainingCentiseconds = exfilRemainingCentiseconds;
            Revision = revision;
        }

        public bool Equals(CoopRelayQuestReplicatedState other)
        {
            return Stage == other.Stage
                && AlignedNodesBitmask == other.AlignedNodesBitmask
                && ActiveNodeIndex == other.ActiveNodeIndex
                && ActiveProgressBasisPoints == other.ActiveProgressBasisPoints
                && ActiveNodeState == other.ActiveNodeState
                && PauseGraceRemainingCentiseconds == other.PauseGraceRemainingCentiseconds
                && ExfilRemainingCentiseconds == other.ExfilRemainingCentiseconds
                && Revision == other.Revision;
        }

        public override bool Equals(object obj) => obj is CoopRelayQuestReplicatedState other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = (int)Stage;
                hash = (hash * 397) ^ AlignedNodesBitmask;
                hash = (hash * 397) ^ ActiveNodeIndex;
                hash = (hash * 397) ^ ActiveProgressBasisPoints;
                hash = (hash * 397) ^ (int)ActiveNodeState;
                hash = (hash * 397) ^ PauseGraceRemainingCentiseconds;
                hash = (hash * 397) ^ ExfilRemainingCentiseconds;
                hash = (hash * 397) ^ (int)Revision;
                return hash;
            }
        }

        public static bool operator ==(CoopRelayQuestReplicatedState left, CoopRelayQuestReplicatedState right) => left.Equals(right);
        public static bool operator !=(CoopRelayQuestReplicatedState left, CoopRelayQuestReplicatedState right) => !left.Equals(right);
    }

    public readonly struct RelayNodeTickResult
    {
        public bool CompletedThisTick { get; }
        public int CompletedNodeIndex { get; }
        public bool EnteredPauseGraceThisTick { get; }
        public bool EnteredDecayThisTick { get; }
        public bool ResumedDefenseThisTick { get; }
        public bool AllNodesNowAligned { get; }

        public RelayNodeTickResult(
            bool completedThisTick,
            int completedNodeIndex,
            bool enteredPauseGraceThisTick,
            bool enteredDecayThisTick,
            bool resumedDefenseThisTick,
            bool allNodesNowAligned)
        {
            CompletedThisTick = completedThisTick;
            CompletedNodeIndex = completedNodeIndex;
            EnteredPauseGraceThisTick = enteredPauseGraceThisTick;
            EnteredDecayThisTick = enteredDecayThisTick;
            ResumedDefenseThisTick = resumedDefenseThisTick;
            AllNodesNowAligned = allNodesNowAligned;
        }
    }

    public enum ExfilVoteStatus : byte
    {
        None = 0,
        Active = 1,
        Accepted = 2,
        DeclinedToEndless = 3
    }

    public enum ExfilTickOutcome : byte
    {
        None = 0,
        Active = 1,
        EnteredOvertime = 2,
        OvertimeActive = 3,
        VictoryExfil = 4,
        TimedOutToEndless = 5
    }

    public readonly struct ExfilVoteState
    {
        public ExfilVoteStatus Status { get; }
        public int InitiatorSlot { get; }
        public int ActivePlayerCount { get; }
        public int YesVotes { get; }
        public int NoVotes { get; }
        public float RemainingSeconds { get; }
        public byte VotedYesMask { get; }
        public byte VotedNoMask { get; }
        public bool IsActive => Status == ExfilVoteStatus.Active;

        public ExfilVoteState(
            ExfilVoteStatus status,
            int initiatorSlot,
            int activePlayerCount,
            int yesVotes,
            int noVotes,
            float remainingSeconds,
            byte votedYesMask,
            byte votedNoMask)
        {
            Status = status;
            InitiatorSlot = initiatorSlot;
            ActivePlayerCount = activePlayerCount;
            YesVotes = yesVotes;
            NoVotes = noVotes;
            RemainingSeconds = remainingSeconds;
            VotedYesMask = votedYesMask;
            VotedNoMask = votedNoMask;
        }
    }

    public readonly struct ExfilSiegeTickResult
    {
        public ExfilTickOutcome Outcome { get; }
        public bool ShouldSpawnExfilSignalHusk { get; }
        public bool EnteredOvertimeThisTick { get; }
        public bool VictoryTriggeredThisTick { get; }
        public bool TimedOutToEndlessThisTick { get; }
        public float ExfilRemainingSeconds { get; }
        public float OvertimeRemainingSeconds { get; }
        public int RemainingPadZombies { get; }

        public ExfilSiegeTickResult(
            ExfilTickOutcome outcome,
            bool shouldSpawnExfilSignalHusk,
            bool enteredOvertimeThisTick,
            bool victoryTriggeredThisTick,
            bool timedOutToEndlessThisTick,
            float exfilRemainingSeconds,
            float overtimeRemainingSeconds,
            int remainingPadZombies)
        {
            Outcome = outcome;
            ShouldSpawnExfilSignalHusk = shouldSpawnExfilSignalHusk;
            EnteredOvertimeThisTick = enteredOvertimeThisTick;
            VictoryTriggeredThisTick = victoryTriggeredThisTick;
            TimedOutToEndlessThisTick = timedOutToEndlessThisTick;
            ExfilRemainingSeconds = exfilRemainingSeconds;
            OvertimeRemainingSeconds = overtimeRemainingSeconds;
            RemainingPadZombies = remainingPadZombies;
        }
    }

    /// <summary>
    /// Pure C# Host-Authoritative state machine for the S031 3-Step Guided Relay Quest:
    /// Power Grid Online -> 3x 20s Relay Node Defenses (8m ring, +15%/teammate, 8s pause grace, -3%/s decay) -> Wave 15+ Exfil.
    /// Zero UnityEngine references and zero steady-state tick allocations.
    /// </summary>
    public sealed class CoopRelayQuestDomain
    {
        private const byte AllNodesMask = (1 << BalanceCatalog.RelayNodeCount) - 1;
        private const float CompletionEpsilon = 1e-5f;

        private readonly BalanceCatalog _catalog;
        private readonly float[] _nodeProgress01 = new float[BalanceCatalog.RelayNodeCount];
        private readonly float[] _nodePauseGraceElapsed = new float[BalanceCatalog.RelayNodeCount];
        private readonly RelayNodeDefenseState[] _nodeStates = new RelayNodeDefenseState[BalanceCatalog.RelayNodeCount];
        private readonly bool[] _rewardClaimed = new bool[BalanceCatalog.RelayNodeCount];
        private readonly HashSet<CommandId> _processedStartCommands = new HashSet<CommandId>();

        public RelayQuestStage Stage { get; private set; }
        public byte AlignedNodesBitmask { get; private set; }
        public bool PowerOnline { get; private set; }
        public int ActiveNodeIndex { get; private set; } = -1;
        public float ExfilRemainingSeconds { get; private set; }
        public bool SecretEasterEggCompleted { get; private set; }
        public uint StateRevision { get; private set; }

        public ExfilVoteStatus ExfilVoteStatus { get; private set; }
        public bool IsExfilVoteActive => ExfilVoteStatus == ExfilVoteStatus.Active;
        public float ExfilVoteRemainingSeconds { get; private set; }
        public int ExfilVoteActivePlayers { get; private set; }
        public int ExfilVoteInitiatorSlot { get; private set; }
        public int ExfilVoteYesCount { get; private set; }
        public int ExfilVoteNoCount { get; private set; }
        public byte ExfilVoteYesMask { get; private set; }
        public byte ExfilVoteNoMask { get; private set; }
        public bool IsExfilOvertimeActive { get; private set; }
        public float ExfilOvertimeRemainingSeconds { get; private set; }
        public bool HasSpawnedExfilSignalHusk { get; private set; }
        public float ExfilElapsedSeconds { get; private set; }

        public ExfilVoteState CurrentExfilVoteState => new ExfilVoteState(
            ExfilVoteStatus,
            ExfilVoteInitiatorSlot,
            ExfilVoteActivePlayers,
            ExfilVoteYesCount,
            ExfilVoteNoCount,
            ExfilVoteRemainingSeconds,
            ExfilVoteYesMask,
            ExfilVoteNoMask);

        public bool AreAllNodesAligned => (AlignedNodesBitmask & AllNodesMask) == AllNodesMask;

        public int AlignedNodeCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
                {
                    if ((AlignedNodesBitmask & (1 << i)) != 0)
                        count++;
                }
                return count;
            }
        }

        public float ActiveProgress01 => ActiveNodeIndex >= 0 && ActiveNodeIndex < BalanceCatalog.RelayNodeCount
            ? _nodeProgress01[ActiveNodeIndex]
            : 0f;

        public float ActivePauseGraceElapsedSeconds => ActiveNodeIndex >= 0 && ActiveNodeIndex < BalanceCatalog.RelayNodeCount
            ? _nodePauseGraceElapsed[ActiveNodeIndex]
            : 0f;

        public float ActivePauseGraceRemainingSeconds
        {
            get
            {
                if (ActiveNodeIndex < 0 || ActiveNodeIndex >= BalanceCatalog.RelayNodeCount)
                    return 0f;
                return Math.Max(0f, BalanceCatalog.RelayPauseGraceSeconds - _nodePauseGraceElapsed[ActiveNodeIndex]);
            }
        }

        public RelayNodeDefenseState ActiveNodeDefenseState => ActiveNodeIndex >= 0 && ActiveNodeIndex < BalanceCatalog.RelayNodeCount
            ? _nodeStates[ActiveNodeIndex]
            : RelayNodeDefenseState.LockedPowerOff;

        public bool IsActiveNodePaused => ActiveNodeIndex >= 0
            && (ActiveNodeDefenseState == RelayNodeDefenseState.PausedGrace
                || ActiveNodeDefenseState == RelayNodeDefenseState.Decaying);

        public CoopRelayQuestDomain(BalanceCatalog catalog = null)
        {
            _catalog = catalog ?? BalanceCatalog.CreateDefaultV2();
            Reset();
        }

        public void Reset()
        {
            Stage = RelayQuestStage.AwaitPower;
            AlignedNodesBitmask = 0;
            PowerOnline = false;
            ActiveNodeIndex = -1;
            ExfilRemainingSeconds = 0f;
            SecretEasterEggCompleted = false;
            ExfilVoteStatus = ExfilVoteStatus.None;
            ExfilVoteRemainingSeconds = 0f;
            ExfilVoteActivePlayers = 0;
            ExfilVoteInitiatorSlot = 0;
            ExfilVoteYesCount = 0;
            ExfilVoteNoCount = 0;
            ExfilVoteYesMask = 0;
            ExfilVoteNoMask = 0;
            IsExfilOvertimeActive = false;
            ExfilOvertimeRemainingSeconds = 0f;
            HasSpawnedExfilSignalHusk = false;
            ExfilElapsedSeconds = 0f;
            _processedStartCommands.Clear();

            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
            {
                _nodeProgress01[i] = 0f;
                _nodePauseGraceElapsed[i] = 0f;
                _nodeStates[i] = RelayNodeDefenseState.LockedPowerOff;
                _rewardClaimed[i] = false;
            }

            StateRevision++;
        }

        public static bool IsValidNodeIndex(int nodeIndex)
        {
            return nodeIndex >= 0 && nodeIndex < BalanceCatalog.RelayNodeCount;
        }

        public bool IsNodeAligned(int nodeIndex)
        {
            return IsValidNodeIndex(nodeIndex) && (AlignedNodesBitmask & (1 << nodeIndex)) != 0;
        }

        public float GetNodeProgress01(int nodeIndex)
        {
            return IsValidNodeIndex(nodeIndex) ? _nodeProgress01[nodeIndex] : 0f;
        }

        public RelayNodeDefenseState GetNodeState(int nodeIndex)
        {
            return IsValidNodeIndex(nodeIndex) ? _nodeStates[nodeIndex] : RelayNodeDefenseState.LockedPowerOff;
        }

        public float GetNodePauseGraceRemainingSeconds(int nodeIndex)
        {
            if (!IsValidNodeIndex(nodeIndex))
                return 0f;
            return Math.Max(0f, BalanceCatalog.RelayPauseGraceSeconds - _nodePauseGraceElapsed[nodeIndex]);
        }

        public bool CanStartRelayNode(int nodeIndex)
        {
            if (!PowerOnline || !IsValidNodeIndex(nodeIndex))
                return false;
            if (IsNodeAligned(nodeIndex))
                return false;
            if (ActiveNodeIndex >= 0)
                return false;
            return Stage == RelayQuestStage.AlignNodes;
        }

        public void OnPowerActivated(int currentWave = 1)
        {
            if (PowerOnline)
                return;

            PowerOnline = true;
            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
            {
                if (!IsNodeAligned(i))
                    _nodeStates[i] = RelayNodeDefenseState.Ready;
            }

            if (Stage == RelayQuestStage.AwaitPower)
            {
                Stage = AreAllNodesAligned
                    ? (currentWave >= BalanceCatalog.ExfilMinWave ? RelayQuestStage.ExfilUnlocked : RelayQuestStage.AwaitWave15)
                    : RelayQuestStage.AlignNodes;
            }

            StateRevision++;
        }

        public void OnWaveChanged(int currentWave)
        {
            if (AreAllNodesAligned && Stage == RelayQuestStage.AwaitWave15 && currentWave >= BalanceCatalog.ExfilMinWave)
            {
                Stage = RelayQuestStage.ExfilUnlocked;
                StateRevision++;
            }
        }

        public TransactionStatus TryStartRelayNode(int nodeIndex)
        {
            return TryStartRelayNodeCore(nodeIndex);
        }

        public TransactionStatus TryStartRelayNode(CommandId commandId, int nodeIndex)
        {
            if (!commandId.IsValid)
                return TransactionStatus.InvalidState;
            if (_processedStartCommands.Contains(commandId))
                return TransactionStatus.DuplicateCommand;

            TransactionStatus status = TryStartRelayNodeCore(nodeIndex);
            if (status == TransactionStatus.Committed)
                _processedStartCommands.Add(commandId);
            return status;
        }

        private TransactionStatus TryStartRelayNodeCore(int nodeIndex)
        {
            if (!IsValidNodeIndex(nodeIndex))
                return TransactionStatus.InvalidState;
            if (!PowerOnline)
                return TransactionStatus.PowerOffline;
            if (IsNodeAligned(nodeIndex) || Stage != RelayQuestStage.AlignNodes)
                return TransactionStatus.InvalidState;
            if (ActiveNodeIndex >= 0)
                return ActiveNodeIndex == nodeIndex ? TransactionStatus.InvalidState : TransactionStatus.TargetLocked;

            ActiveNodeIndex = nodeIndex;
            _nodePauseGraceElapsed[nodeIndex] = 0f;
            _nodeStates[nodeIndex] = RelayNodeDefenseState.Defending;
            StateRevision++;
            return TransactionStatus.Committed;
        }

        public static float ComputeFillRateMultiplier(int livingPlayersInsideRing)
        {
            if (livingPlayersInsideRing <= 0)
                return 0f;

            int clampedPlayers = Math.Min(4, livingPlayersInsideRing);
            return 1.0f + (clampedPlayers - 1) * BalanceCatalog.RelayExtraTeammateSpeedBonus;
        }

        /// <summary>
        /// Advances active relay node progress. Progress belongs to the node & squad,
        /// never to the player who initiated it, so initiator downed/bleedout never resets progress.
        /// </summary>
        public RelayNodeTickResult TickDefense(float deltaSeconds, int livingPlayersInsideRing, int currentWave = 1)
        {
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f)
                return default;
            if (!PowerOnline || Stage != RelayQuestStage.AlignNodes || !IsValidNodeIndex(ActiveNodeIndex))
                return default;

            int idx = ActiveNodeIndex;
            if (IsNodeAligned(idx))
            {
                ActiveNodeIndex = -1;
                return default;
            }

            RelayNodeDefenseState prevState = _nodeStates[idx];

            if (livingPlayersInsideRing > 0)
            {
                bool resumed = prevState == RelayNodeDefenseState.PausedGrace || prevState == RelayNodeDefenseState.Decaying;
                _nodePauseGraceElapsed[idx] = 0f;
                _nodeStates[idx] = RelayNodeDefenseState.Defending;

                float multiplier = ComputeFillRateMultiplier(livingPlayersInsideRing);
                float nextProgress = _nodeProgress01[idx] + (deltaSeconds / BalanceCatalog.RelayDefenseDurationSeconds) * multiplier;

                if (nextProgress >= 1.0f - CompletionEpsilon)
                {
                    CompleteNodeInternal(idx, currentWave);
                    return new RelayNodeTickResult(
                        completedThisTick: true,
                        completedNodeIndex: idx,
                        enteredPauseGraceThisTick: false,
                        enteredDecayThisTick: false,
                        resumedDefenseThisTick: resumed,
                        allNodesNowAligned: AreAllNodesAligned);
                }

                _nodeProgress01[idx] = nextProgress;
                StateRevision++;
                return new RelayNodeTickResult(
                    completedThisTick: false,
                    completedNodeIndex: -1,
                    enteredPauseGraceThisTick: false,
                    enteredDecayThisTick: false,
                    resumedDefenseThisTick: resumed,
                    allNodesNowAligned: false);
            }

            // Ring is empty: 8.0s solo pause grace (0% decay), followed by -3%/s decay.
            float prevGrace = _nodePauseGraceElapsed[idx];
            float nextGrace = prevGrace + deltaSeconds;
            _nodePauseGraceElapsed[idx] = nextGrace;

            if (nextGrace <= BalanceCatalog.RelayPauseGraceSeconds + CompletionEpsilon)
            {
                _nodeStates[idx] = RelayNodeDefenseState.PausedGrace;
                bool enteredPause = prevState == RelayNodeDefenseState.Defending;
                StateRevision++;
                return new RelayNodeTickResult(
                    completedThisTick: false,
                    completedNodeIndex: -1,
                    enteredPauseGraceThisTick: enteredPause,
                    enteredDecayThisTick: false,
                    resumedDefenseThisTick: false,
                    allNodesNowAligned: false);
            }

            float decaySeconds = nextGrace - Math.Max(prevGrace, BalanceCatalog.RelayPauseGraceSeconds);
            if (decaySeconds > 0f)
            {
                _nodeProgress01[idx] = Math.Max(0f, _nodeProgress01[idx] - BalanceCatalog.RelayDecayRatePerSecond * decaySeconds);
            }

            _nodeStates[idx] = RelayNodeDefenseState.Decaying;
            bool enteredDecay = prevState != RelayNodeDefenseState.Decaying;
            StateRevision++;
            return new RelayNodeTickResult(
                completedThisTick: false,
                completedNodeIndex: -1,
                enteredPauseGraceThisTick: prevState == RelayNodeDefenseState.Defending,
                enteredDecayThisTick: enteredDecay,
                resumedDefenseThisTick: false,
                allNodesNowAligned: false);
        }

        public bool TryCompleteRelayNode(int nodeIndex, int currentWave = 1)
        {
            if (!PowerOnline || !IsValidNodeIndex(nodeIndex) || IsNodeAligned(nodeIndex))
                return false;

            CompleteNodeInternal(nodeIndex, currentWave);
            return true;
        }

        private void CompleteNodeInternal(int nodeIndex, int currentWave)
        {
            AlignedNodesBitmask |= (byte)(1 << nodeIndex);
            _nodeProgress01[nodeIndex] = 1.0f;
            _nodePauseGraceElapsed[nodeIndex] = 0f;
            _nodeStates[nodeIndex] = RelayNodeDefenseState.Aligned;

            if (ActiveNodeIndex == nodeIndex)
                ActiveNodeIndex = -1;

            if (AreAllNodesAligned)
            {
                Stage = currentWave >= BalanceCatalog.ExfilMinWave
                    ? RelayQuestStage.ExfilUnlocked
                    : RelayQuestStage.AwaitWave15;
            }
            else if (Stage == RelayQuestStage.AwaitPower)
            {
                Stage = RelayQuestStage.AlignNodes;
            }

            StateRevision++;
        }

        public bool TryClaimNodeCompletionReward(int nodeIndex)
        {
            if (!IsValidNodeIndex(nodeIndex) || !IsNodeAligned(nodeIndex) || _rewardClaimed[nodeIndex])
                return false;

            _rewardClaimed[nodeIndex] = true;
            return true;
        }

        public bool HasSlotVoted(int slot)
        {
            if (slot < 1 || slot > 4)
                return false;
            byte bit = (byte)(1 << (slot - 1));
            return ((ExfilVoteYesMask | ExfilVoteNoMask) & bit) != 0;
        }

        public bool CanTriggerExfil(int currentWave)
        {
            return PowerOnline
                && AreAllNodesAligned
                && currentWave >= BalanceCatalog.ExfilUnlockWave
                && !IsExfilVoteActive
                && (Stage == RelayQuestStage.AwaitWave15 || Stage == RelayQuestStage.ExfilUnlocked);
        }

        public ExfilVoteState StartVote(int currentWave, int initiatorSlot, int activePlayerCount)
        {
            if (!CanTriggerExfil(currentWave))
                return CurrentExfilVoteState;

            if (activePlayerCount <= 1)
            {
                int safeSlot = initiatorSlot >= 1 && initiatorSlot <= 4 ? initiatorSlot : 1;
                ExfilVoteActivePlayers = 1;
                ExfilVoteInitiatorSlot = safeSlot;
                ExfilVoteYesCount = 1;
                ExfilVoteNoCount = 0;
                ExfilVoteYesMask = (byte)(1 << (safeSlot - 1));
                ExfilVoteNoMask = 0;
                ExfilVoteRemainingSeconds = 0f;
                ExfilVoteStatus = ExfilVoteStatus.Accepted;
                TryBeginExfil(currentWave);
                return CurrentExfilVoteState;
            }

            if (initiatorSlot < 1 || initiatorSlot > 4)
                return CurrentExfilVoteState;

            int clampedPlayers = Math.Min(4, activePlayerCount);
            ExfilVoteActivePlayers = clampedPlayers;
            ExfilVoteInitiatorSlot = initiatorSlot;
            ExfilVoteYesCount = 1;
            ExfilVoteNoCount = 0;
            ExfilVoteYesMask = (byte)(1 << (initiatorSlot - 1));
            ExfilVoteNoMask = 0;
            ExfilVoteRemainingSeconds = BalanceCatalog.ExfilVoteDurationSeconds;
            ExfilVoteStatus = ExfilVoteStatus.Active;
            StateRevision++;
            return CurrentExfilVoteState;
        }

        public ExfilVoteState CastVote(int slot, bool accept, int currentWave)
        {
            if (!IsExfilVoteActive || slot < 1 || slot > 4)
                return CurrentExfilVoteState;

            byte bit = (byte)(1 << (slot - 1));
            if (((ExfilVoteYesMask | ExfilVoteNoMask) & bit) != 0)
                return CurrentExfilVoteState;

            if (accept)
            {
                ExfilVoteYesMask |= bit;
                ExfilVoteYesCount++;
            }
            else
            {
                ExfilVoteNoMask |= bit;
                ExfilVoteNoCount++;
            }

            if (ExfilVoteYesCount > ExfilVoteActivePlayers / 2)
            {
                ExfilVoteStatus = ExfilVoteStatus.Accepted;
                ExfilVoteRemainingSeconds = 0f;
                TryBeginExfil(currentWave);
            }
            else if (ExfilVoteNoCount >= (ExfilVoteActivePlayers + 1) / 2)
            {
                ExfilVoteStatus = ExfilVoteStatus.DeclinedToEndless;
                ExfilVoteRemainingSeconds = 0f;
                Stage = RelayQuestStage.ExfilUnlocked;
                StateRevision++;
            }
            else
            {
                StateRevision++;
            }

            return CurrentExfilVoteState;
        }

        public ExfilVoteState TickVote(float deltaSeconds, int currentWave)
        {
            if (!IsExfilVoteActive || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds <= 0f)
                return CurrentExfilVoteState;

            ExfilVoteRemainingSeconds = Math.Max(0f, ExfilVoteRemainingSeconds - deltaSeconds);
            if (ExfilVoteRemainingSeconds <= 0f)
            {
                if (ExfilVoteYesCount > ExfilVoteNoCount)
                {
                    ExfilVoteStatus = ExfilVoteStatus.Accepted;
                    TryBeginExfil(currentWave);
                }
                else
                {
                    ExfilVoteStatus = ExfilVoteStatus.DeclinedToEndless;
                    Stage = RelayQuestStage.ExfilUnlocked;
                    StateRevision++;
                }
                return CurrentExfilVoteState;
            }

            StateRevision++;
            return CurrentExfilVoteState;
        }

        public bool TryBeginExfil(int currentWave)
        {
            if (!CanTriggerExfil(currentWave))
                return false;

            Stage = RelayQuestStage.ExfilInProgress;
            ExfilRemainingSeconds = BalanceCatalog.ExfilSiegeDurationSeconds;
            IsExfilOvertimeActive = false;
            ExfilOvertimeRemainingSeconds = 0f;
            HasSpawnedExfilSignalHusk = false;
            ExfilElapsedSeconds = 0f;
            StateRevision++;
            return true;
        }

        public ExfilSiegeTickResult TickExfilTimer(float deltaSeconds, int remainingExfilZombies)
        {
            if (Stage != RelayQuestStage.ExfilInProgress)
                return default;
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds < 0f)
                return default;

            int safePadZombies = Math.Max(0, remainingExfilZombies);
            ExfilElapsedSeconds += deltaSeconds;

            if (!IsExfilOvertimeActive)
            {
                ExfilRemainingSeconds = Math.Max(0f, ExfilRemainingSeconds - deltaSeconds);

                bool spawnBoss = false;
                if (!HasSpawnedExfilSignalHusk &&
                    ExfilRemainingSeconds <= BalanceCatalog.ExfilSignalHuskSpawnAtRemainingSeconds + CompletionEpsilon)
                {
                    HasSpawnedExfilSignalHusk = true;
                    spawnBoss = true;
                }

                if (ExfilRemainingSeconds <= 0f)
                {
                    if (safePadZombies <= 0)
                    {
                        Stage = RelayQuestStage.ExfilCompleted;
                        StateRevision++;
                        return new ExfilSiegeTickResult(
                            ExfilTickOutcome.VictoryExfil,
                            spawnBoss,
                            enteredOvertimeThisTick: false,
                            victoryTriggeredThisTick: true,
                            timedOutToEndlessThisTick: false,
                            ExfilRemainingSeconds,
                            ExfilOvertimeRemainingSeconds,
                            safePadZombies);
                    }

                    IsExfilOvertimeActive = true;
                    ExfilOvertimeRemainingSeconds = BalanceCatalog.ExfilOvertimeGraceSeconds;
                    StateRevision++;
                    return new ExfilSiegeTickResult(
                        ExfilTickOutcome.EnteredOvertime,
                        spawnBoss,
                        enteredOvertimeThisTick: true,
                        victoryTriggeredThisTick: false,
                        timedOutToEndlessThisTick: false,
                        ExfilRemainingSeconds,
                        ExfilOvertimeRemainingSeconds,
                        safePadZombies);
                }

                StateRevision++;
                return new ExfilSiegeTickResult(
                    ExfilTickOutcome.Active,
                    spawnBoss,
                    enteredOvertimeThisTick: false,
                    victoryTriggeredThisTick: false,
                    timedOutToEndlessThisTick: false,
                    ExfilRemainingSeconds,
                    ExfilOvertimeRemainingSeconds,
                    safePadZombies);
            }

            if (safePadZombies <= 0)
            {
                IsExfilOvertimeActive = false;
                ExfilOvertimeRemainingSeconds = 0f;
                Stage = RelayQuestStage.ExfilCompleted;
                StateRevision++;
                return new ExfilSiegeTickResult(
                    ExfilTickOutcome.VictoryExfil,
                    shouldSpawnExfilSignalHusk: false,
                    enteredOvertimeThisTick: false,
                    victoryTriggeredThisTick: true,
                    timedOutToEndlessThisTick: false,
                    ExfilRemainingSeconds,
                    ExfilOvertimeRemainingSeconds,
                    safePadZombies);
            }

            ExfilOvertimeRemainingSeconds = Math.Max(0f, ExfilOvertimeRemainingSeconds - deltaSeconds);
            if (ExfilOvertimeRemainingSeconds <= 0f)
            {
                ResetExfilToUnlockedForEndless();
                return new ExfilSiegeTickResult(
                    ExfilTickOutcome.TimedOutToEndless,
                    shouldSpawnExfilSignalHusk: false,
                    enteredOvertimeThisTick: false,
                    victoryTriggeredThisTick: false,
                    timedOutToEndlessThisTick: true,
                    ExfilRemainingSeconds,
                    ExfilOvertimeRemainingSeconds,
                    safePadZombies);
            }

            StateRevision++;
            return new ExfilSiegeTickResult(
                ExfilTickOutcome.OvertimeActive,
                shouldSpawnExfilSignalHusk: false,
                enteredOvertimeThisTick: false,
                victoryTriggeredThisTick: false,
                timedOutToEndlessThisTick: false,
                ExfilRemainingSeconds,
                ExfilOvertimeRemainingSeconds,
                safePadZombies);
        }

        public void ResetExfilToUnlockedForEndless()
        {
            IsExfilOvertimeActive = false;
            ExfilRemainingSeconds = 0f;
            ExfilOvertimeRemainingSeconds = 0f;
            HasSpawnedExfilSignalHusk = false;
            ExfilVoteStatus = ExfilVoteStatus.None;
            ExfilVoteRemainingSeconds = 0f;
            ExfilVoteYesCount = 0;
            ExfilVoteNoCount = 0;
            ExfilVoteYesMask = 0;
            ExfilVoteNoMask = 0;
            if (AreAllNodesAligned)
                Stage = RelayQuestStage.ExfilUnlocked;
            StateRevision++;
        }

        public static long ComputeExfilMatchXp(long baseEarnedXp, bool isVictoryExfil)
        {
            if (baseEarnedXp <= 0L)
                return 0L;
            if (!isVictoryExfil)
                return baseEarnedXp;
            return (long)Math.Round(baseEarnedXp * (double)BalanceCatalog.ExfilVictoryXpMultiplier, MidpointRounding.AwayFromZero);
        }

        public CoopRelayQuestReplicatedState CaptureReplicatedState()
        {
            sbyte active = ActiveNodeIndex >= 0 && ActiveNodeIndex < BalanceCatalog.RelayNodeCount
                ? (sbyte)ActiveNodeIndex
                : (sbyte)-1;

            ushort progressBp = active >= 0
                ? (ushort)Math.Max(0, Math.Min(10000, (int)Math.Round(_nodeProgress01[active] * 10000f, MidpointRounding.AwayFromZero)))
                : (ushort)0;

            RelayNodeDefenseState activeState = active >= 0
                ? _nodeStates[active]
                : (PowerOnline ? RelayNodeDefenseState.Ready : RelayNodeDefenseState.LockedPowerOff);

            ushort graceCs = active >= 0
                ? (ushort)Math.Max(0, Math.Min(ushort.MaxValue, (int)Math.Round(ActivePauseGraceRemainingSeconds * 100f, MidpointRounding.AwayFromZero)))
                : (ushort)0;

            ushort exfilCs = (ushort)Math.Max(0, Math.Min(ushort.MaxValue, (int)Math.Round(ExfilRemainingSeconds * 100f, MidpointRounding.AwayFromZero)));

            return new CoopRelayQuestReplicatedState(
                Stage,
                AlignedNodesBitmask,
                active,
                progressBp,
                activeState,
                graceCs,
                exfilCs,
                StateRevision);
        }

        public bool ApplyAuthoritativeReplicatedState(in CoopRelayQuestReplicatedState snapshot, bool force = false)
        {
            if (!force && snapshot.Revision != 0u && snapshot.Revision < StateRevision)
                return false;

            Stage = snapshot.Stage;
            AlignedNodesBitmask = snapshot.AlignedNodesBitmask;
            PowerOnline = snapshot.Stage != RelayQuestStage.AwaitPower || snapshot.AlignedNodesBitmask != 0 || snapshot.ActiveNodeIndex >= 0;
            ActiveNodeIndex = snapshot.ActiveNodeIndex;
            ExfilRemainingSeconds = snapshot.ExfilRemainingSeconds;

            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
            {
                if (IsNodeAligned(i))
                {
                    _nodeProgress01[i] = 1.0f;
                    _nodePauseGraceElapsed[i] = 0f;
                    _nodeStates[i] = RelayNodeDefenseState.Aligned;
                }
                else if (i == ActiveNodeIndex)
                {
                    _nodeProgress01[i] = snapshot.ActiveProgress01;
                    _nodeStates[i] = snapshot.ActiveNodeState;
                    _nodePauseGraceElapsed[i] = Math.Max(0f, BalanceCatalog.RelayPauseGraceSeconds - snapshot.PauseGraceRemainingSeconds);
                }
                else
                {
                    _nodeStates[i] = PowerOnline ? RelayNodeDefenseState.Ready : RelayNodeDefenseState.LockedPowerOff;
                }
            }

            StateRevision = snapshot.Revision;
            return true;
        }
    }
}
