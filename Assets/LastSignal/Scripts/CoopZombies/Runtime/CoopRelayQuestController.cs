using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S031 Host-Authoritative Guided 3-Step Relay Quest Controller.
    /// Bridges CoopZombieMatchController events (PowerGridChanged, CurrentWave, Exfil) to CoopRelayQuestDomain,
    /// performs zero-alloc 30Hz ring defense simulation, awards +500 SP / +25 Salvage per node,
    /// and replicates quest state via NGO NetworkVariables with full 1P Solo &amp; Late-Join parity.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopRelayQuestController : NetworkBehaviour
#else
    public sealed class CoopRelayQuestController : MonoBehaviour
#endif
    {
        public static CoopRelayQuestController ActiveController { get; private set; }

        [SerializeField] private CoopZombieMatchController _match;
        [SerializeField] private CoopRelayNodeInteractable[] _nodes = new CoopRelayNodeInteractable[BalanceCatalog.RelayNodeCount];

#if LS_HAS_NGO
        public readonly NetworkVariable<byte> NetStage = new NetworkVariable<byte>(
            (byte)RelayQuestStage.AwaitPower,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetAlignedNodesBitmask = new NetworkVariable<byte>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<sbyte> NetActiveNodeIndex = new NetworkVariable<sbyte>(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<ushort> NetActiveProgressBasisPoints = new NetworkVariable<ushort>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NetActiveNodeDefenseState = new NetworkVariable<byte>(
            (byte)RelayNodeDefenseState.LockedPowerOff,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<ushort> NetPauseGraceRemainingCentiseconds = new NetworkVariable<ushort>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<ushort> NetExfilRemainingCentiseconds = new NetworkVariable<ushort>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<uint> NetStateRevision = new NetworkVariable<uint>(
            0u,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private bool _netVarsSubscribed;
#endif

        private readonly CoopRelayQuestDomain _domain = new CoopRelayQuestDomain();

        private CoopZombieMatchController _subscribedMatch;
        private float _resolveTimer;
        private long _localCommandSequence = 100L;
        private int _lastObservedWave = -1;
        private bool _hasPublishedOnce;
        private CoopRelayQuestReplicatedState _lastPublishedSnapshot;
        private float _lastVisualProgressPublished = -1f;

        public CoopRelayQuestDomain Domain => _domain;
        public RelayQuestStage Stage => _domain.Stage;
        public byte AlignedNodesBitmask => _domain.AlignedNodesBitmask;
        public int AlignedNodeCount => _domain.AlignedNodeCount;
        public bool AreAllNodesAligned => _domain.AreAllNodesAligned;
        public int ActiveNodeIndex => _domain.ActiveNodeIndex;
        public float ActiveProgress01 => _domain.ActiveProgress01;
        public float ActivePauseGraceRemainingSeconds => _domain.ActivePauseGraceRemainingSeconds;
        public RelayNodeDefenseState ActiveNodeDefenseState => _domain.ActiveNodeDefenseState;
        public bool IsActiveNodePaused => _domain.IsActiveNodePaused;
        public CoopRelayNodeInteractable[] Nodes => _nodes;

        private void Awake()
        {
            if (ActiveController == null)
                ActiveController = this;
            BindNodesInternal();
        }

        private void OnEnable()
        {
            if (ActiveController == null)
                ActiveController = this;
            ResolveAndBindMatch();
            RefreshAllNodeVisuals();
        }

        private void Start()
        {
            ResolveAndBindMatch();
            RefreshAllNodeVisuals();
        }

        private void OnDisable()
        {
            UnsubscribeMatch();
#if LS_HAS_NGO
            UnsubscribeNetVars();
#endif
        }

#if LS_HAS_NGO
        public override void OnDestroy()
#else
        private void OnDestroy()
#endif
        {
            if (ActiveController == this)
                ActiveController = null;
            UnsubscribeMatch();
#if LS_HAS_NGO
            UnsubscribeNetVars();
            base.OnDestroy();
#endif
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (ActiveController == null || IsOwner || IsServer)
                ActiveController = this;

            SubscribeNetVars();
            ResolveAndBindMatch();

            if (IsServer)
            {
                PublishNetworkState(force: true);
            }
            else
            {
                HydrateDomainFromNetVars(force: true);
                RefreshAllNodeVisuals();
            }
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeNetVars();
            base.OnNetworkDespawn();
        }
#endif

        public void BindMatch(CoopZombieMatchController match)
        {
            _match = match;
            SubscribeMatchIfNeeded();
        }

        public void RegisterNodes(params CoopRelayNodeInteractable[] nodes)
        {
            if (nodes == null)
                return;

            if (_nodes == null || _nodes.Length != BalanceCatalog.RelayNodeCount)
                _nodes = new CoopRelayNodeInteractable[BalanceCatalog.RelayNodeCount];

            for (int i = 0; i < BalanceCatalog.RelayNodeCount; i++)
                _nodes[i] = i < nodes.Length ? nodes[i] : null;

            BindNodesInternal();
            RefreshAllNodeVisuals();
        }

        private void BindNodesInternal()
        {
            if (_nodes == null)
                return;

            for (int i = 0; i < _nodes.Length; i++)
            {
                if (_nodes[i] != null)
                    _nodes[i].BindQuestController(this);
            }
        }

        private void ResolveAndBindMatch()
        {
            if (_match == null)
                _match = CoopZombieMatchController.Instance ?? FindAnyObjectByType<CoopZombieMatchController>();
            SubscribeMatchIfNeeded();
        }

        private void SubscribeMatchIfNeeded()
        {
            if (_match == null || _subscribedMatch == _match)
                return;

            UnsubscribeMatch();
            _subscribedMatch = _match;
            _subscribedMatch.PowerGridChanged += HandlePowerGridChanged;
            _subscribedMatch.BindRelayQuestController(this);

            if (_subscribedMatch.PowerGridOnline)
                HandlePowerGridChanged(true);
        }

        private void UnsubscribeMatch()
        {
            if (_subscribedMatch != null)
            {
                _subscribedMatch.PowerGridChanged -= HandlePowerGridChanged;
                _subscribedMatch = null;
            }
        }

        private void HandlePowerGridChanged(bool online)
        {
            if (!online)
                return;

            if (IsAuthoritativeHost())
            {
                int wave = _subscribedMatch != null ? _subscribedMatch.CurrentWave : 1;
                _domain.OnPowerActivated(wave);
                PublishNetworkState(force: true);
            }
            else if (!_domain.PowerOnline)
            {
                int wave = _subscribedMatch != null ? _subscribedMatch.CurrentWave : 1;
                _domain.OnPowerActivated(wave);
            }

            RefreshAllNodeVisuals();
        }

        public bool IsNodeAligned(int nodeIndex) => _domain.IsNodeAligned(nodeIndex);
        public float GetNodeProgress01(int nodeIndex) => _domain.GetNodeProgress01(nodeIndex);
        public RelayNodeDefenseState GetNodeState(int nodeIndex) => _domain.GetNodeState(nodeIndex);
        public bool CanStartNode(int nodeIndex) => _domain.CanStartRelayNode(nodeIndex);

        public bool RequestStartNode(int nodeIndex, CoopPlayerController requestingPlayer = null)
        {
            CoopZombieMatchController match = _subscribedMatch ?? _match ?? CoopZombieMatchController.Instance;
            if (match == null || !match.PowerGridOnline)
                return false;

            if (!_domain.PowerOnline)
                _domain.OnPowerActivated(match.CurrentWave);

            int slot = Mathf.Clamp(match.LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers);
            long seq = ++_localCommandSequence;

#if LS_HAS_NGO
            if (IsSpawned && !IsServer)
            {
                if (!_domain.CanStartRelayNode(nodeIndex))
                {
                    match.PriorityAudio?.PlayUiDeniedCue();
                    return false;
                }

                RequestStartRelayNodeServerRpc(nodeIndex, slot, seq);
                return true;
            }
#endif

            return ExecuteStartNodeAuthoritative(nodeIndex, new CommandId(slot, seq));
        }

#if LS_HAS_NGO
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestStartRelayNodeServerRpc(int nodeIndex, int playerSlot, long commandSequence)
        {
            int safeSlot = Mathf.Clamp(playerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            ExecuteStartNodeAuthoritative(nodeIndex, new CommandId(safeSlot, commandSequence));
        }
#endif

        private bool ExecuteStartNodeAuthoritative(int nodeIndex, CommandId commandId)
        {
            if (!IsAuthoritativeHost())
                return false;

            CoopZombieMatchController match = _subscribedMatch ?? _match ?? CoopZombieMatchController.Instance;
            if (match != null && match.PowerGridOnline && !_domain.PowerOnline)
                _domain.OnPowerActivated(match.CurrentWave);

            TransactionStatus status = _domain.TryStartRelayNode(commandId, nodeIndex);
            if (status != TransactionStatus.Committed)
            {
                match?.PriorityAudio?.PlayUiDeniedCue();
                return false;
            }

            PublishNetworkState(force: true);
            RefreshAllNodeVisuals();

            if (match != null)
            {
                Vector3 cuePos = GetNodePosition(nodeIndex, match.transform.position);
                CoopPriorityAudioDirector audio = match.PriorityAudio;
                if (audio != null && audio.Catalog != null)
                    audio.PlayStationCue(audio.Catalog.StationPurchaseClips, cuePos);

                match.ShowQuestBanner($"RELAY NODE [{nodeIndex + 1}/{BalanceCatalog.RelayNodeCount}] ALIGNMENT STARTED — HOLD 8M RING", 3.0f);
            }

            return true;
        }

        private void FixedUpdate()
        {
            if (_subscribedMatch == null)
            {
                _resolveTimer += Time.fixedDeltaTime;
                if (_resolveTimer >= 0.5f)
                {
                    _resolveTimer = 0f;
                    ResolveAndBindMatch();
                }
            }

            if (IsAuthoritativeHost())
            {
                SimulateHostTick(Time.fixedDeltaTime, livingPlayersInsideOverride: -1);
            }
            else
            {
                RefreshAllNodeVisuals();
            }
        }

        /// <summary>
        /// Zero-allocation host tick. Evaluates living players inside the active 8m ring,
        /// advances CoopRelayQuestDomain, awards +500 SP / +25 Salvage upon completion, and syncs visuals/NetVars.
        /// </summary>
        public RelayNodeTickResult SimulateHostTick(float deltaSeconds, int livingPlayersInsideOverride = -1)
        {
            using (CoopProfilerMarkers.RelayQuestTick.Auto())
            {
                if (!IsAuthoritativeHost())
                    return default;

                CoopZombieMatchController match = _subscribedMatch ?? _match ?? CoopZombieMatchController.Instance;
                int currentWave = match != null ? match.CurrentWave : 1;

                if (match != null && match.PowerGridOnline && !_domain.PowerOnline)
                    _domain.OnPowerActivated(currentWave);

                if (_lastObservedWave != currentWave)
                {
                    _lastObservedWave = currentWave;
                    _domain.OnWaveChanged(currentWave);
                    PublishNetworkState(force: false);
                }

                if (_domain.Stage != RelayQuestStage.AlignNodes || _domain.ActiveNodeIndex < 0)
                {
                    RefreshAllNodeVisuals();
                    return default;
                }

                int livingInRing = livingPlayersInsideOverride >= 0
                    ? livingPlayersInsideOverride
                    : CountLivingPlayersInsideNodeRing(match, _domain.ActiveNodeIndex);

                RelayNodeTickResult tickResult = _domain.TickDefense(deltaSeconds, livingInRing, currentWave);

                if (tickResult.EnteredPauseGraceThisTick && match != null)
                {
                    match.PriorityAudio?.PlayUiDeniedCue();
                }

                if (tickResult.CompletedThisTick)
                {
                    HandleNodeCompletedAuthoritative(match, tickResult.CompletedNodeIndex, tickResult.AllNodesNowAligned);
                }
                else
                {
                    bool progressDeltaExceeded = Mathf.Abs(_domain.ActiveProgress01 - _lastVisualProgressPublished) >= 0.005f;
                    if (tickResult.EnteredPauseGraceThisTick || tickResult.EnteredDecayThisTick || tickResult.ResumedDefenseThisTick || progressDeltaExceeded)
                        PublishNetworkState(force: false);
                }

                RefreshAllNodeVisuals();
                return tickResult;
            }
        }

        public void NotifyExfilStarted()
        {
            if (!IsAuthoritativeHost())
                return;

            CoopZombieMatchController match = _subscribedMatch ?? _match ?? CoopZombieMatchController.Instance;
            int wave = match != null ? match.CurrentWave : BalanceCatalog.ExfilMinWave;
            if (_domain.TryBeginExfil(wave))
                PublishNetworkState(force: true);
        }

        public void PublishNetworkStateNow(bool force = true)
        {
            if (!IsAuthoritativeHost())
                return;

            PublishNetworkState(force);
            RefreshAllNodeVisuals();
        }

        private void HandleNodeCompletedAuthoritative(CoopZombieMatchController match, int nodeIndex, bool allAligned)
        {
            if (_domain.TryClaimNodeCompletionReward(nodeIndex) && match != null)
            {
                match.AwardRelayNodeCompletionReward(nodeIndex);

                Vector3 cuePos = GetNodePosition(nodeIndex, match.transform.position);
                CoopPriorityAudioDirector audio = match.PriorityAudio;
                if (audio != null && audio.Catalog != null)
                    audio.PlayStationCue(audio.Catalog.PowerGridOnlineClips, cuePos);

                if (allAligned)
                {
                    match.SpawnQuestArcDisruptorDrop(cuePos);
                    string banner = match.CurrentWave >= BalanceCatalog.ExfilMinWave
                        ? "ALL 3 RELAY NODES ONLINE — ARC-RELAY DISRUPTOR DEPLOYED & EXFIL READY!"
                        : "ALL 3 RELAY NODES ONLINE — ARC-RELAY DISRUPTOR DEPLOYED!";
                    match.ShowQuestBanner(banner, 4.5f);
                }
                else
                {
                    match.ShowQuestBanner(
                        string.Format(
                            CultureInfo.InvariantCulture,
                            "RELAY NODE [{0}/{1}] ONLINE — +{2} SP / +{3} SALVAGE",
                            _domain.AlignedNodeCount,
                            BalanceCatalog.RelayNodeCount,
                            BalanceCatalog.RelayRewardSp,
                            BalanceCatalog.RelayRewardSalvage),
                        3.5f);
                }
            }

            PublishNetworkState(force: true);
        }

        private int CountLivingPlayersInsideNodeRing(CoopZombieMatchController match, int nodeIndex)
        {
            if (match == null || nodeIndex < 0 || nodeIndex >= BalanceCatalog.RelayNodeCount)
                return 0;

            CoopRelayNodeInteractable node = GetNode(nodeIndex);
            if (node == null)
                return 0;

            Vector3 nodePos = node.InteractionAnchor != null ? node.InteractionAnchor.position : node.transform.position;
            float radius = node.DefenseRadius;
            float radiusSq = radius * radius;
            int count = 0;

            CoopEconomyEscrow escrow = match.Escrow;
            int localSlot = match.LocalPlayerId.Slot;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                bool isAlive = true;
                if (escrow != null && escrow.TryGetPlayer(new MatchPlayerId(slot), out PlayerMatchLedger ledger))
                {
                    isAlive = !ledger.IsDowned && !ledger.IsDead;
                }
                else if (slot != localSlot && !match.TryGetRemotePlayerHostState(slot, out _))
                {
                    continue;
                }

                if (!isAlive)
                    continue;

                Vector3 playerPos;
                if (slot == localSlot && match.LocalPlayer != null)
                {
                    playerPos = match.LocalPlayer.transform.position;
                }
                else if (match.TryGetRemotePlayerHostState(slot, out CoopRemotePlayerHostState remoteState))
                {
                    if ((remoteState.Flags & PlayerSnapshotFlags.Downed) != 0)
                        continue;
                    playerPos = new Vector3(remoteState.Position.X, remoteState.Position.Y, remoteState.Position.Z);
                }
                else
                {
                    continue;
                }

                float dx = playerPos.x - nodePos.x;
                float dz = playerPos.z - nodePos.z;
                float dy = Mathf.Abs(playerPos.y - nodePos.y);
                if (dx * dx + dz * dz <= radiusSq && dy <= 4.0f)
                    count++;
            }

            return count;
        }

        public CoopRelayNodeInteractable GetNode(int nodeIndex)
        {
            if (_nodes != null && nodeIndex >= 0 && nodeIndex < _nodes.Length)
                return _nodes[nodeIndex];
            return null;
        }

        private Vector3 GetNodePosition(int nodeIndex, Vector3 fallback)
        {
            CoopRelayNodeInteractable node = GetNode(nodeIndex);
            return node != null ? node.transform.position : fallback;
        }

        private void RefreshAllNodeVisuals()
        {
            if (_nodes == null)
                return;

            float now = Time.unscaledTime;
            for (int i = 0; i < _nodes.Length; i++)
            {
                CoopRelayNodeInteractable node = _nodes[i];
                if (node == null)
                    continue;

                node.ApplyVisualState(_domain.GetNodeState(i), _domain.GetNodeProgress01(i), now);
            }
        }

        private bool IsAuthoritativeHost()
        {
#if LS_HAS_NGO
            NetworkManager nm = NetworkManager != null ? NetworkManager : NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
                return nm.IsServer;
#endif
            CoopZombieMatchController match = _subscribedMatch ?? _match ?? CoopZombieMatchController.Instance;
            return match == null || !match.IsRemoteCoopClient;
        }

        private void PublishNetworkState(bool force)
        {
#if LS_HAS_NGO
            if (!IsSpawned || !IsServer)
                return;

            CoopRelayQuestReplicatedState next = _domain.CaptureReplicatedState();
            if (!force && _hasPublishedOnce && next.Equals(_lastPublishedSnapshot))
                return;

            _hasPublishedOnce = true;
            _lastPublishedSnapshot = next;
            _lastVisualProgressPublished = next.ActiveProgress01;

            NetStage.Value = (byte)next.Stage;
            NetAlignedNodesBitmask.Value = next.AlignedNodesBitmask;
            NetActiveNodeIndex.Value = next.ActiveNodeIndex;
            NetActiveProgressBasisPoints.Value = next.ActiveProgressBasisPoints;
            NetActiveNodeDefenseState.Value = (byte)next.ActiveNodeState;
            NetPauseGraceRemainingCentiseconds.Value = next.PauseGraceRemainingCentiseconds;
            NetExfilRemainingCentiseconds.Value = next.ExfilRemainingCentiseconds;
            NetStateRevision.Value = next.Revision;
#else
            _lastVisualProgressPublished = _domain.ActiveProgress01;
#endif
        }

#if LS_HAS_NGO
        private void SubscribeNetVars()
        {
            if (_netVarsSubscribed)
                return;

            NetStage.OnValueChanged += HandleNetStateChangedByte;
            NetAlignedNodesBitmask.OnValueChanged += HandleNetStateChangedByte;
            NetActiveNodeIndex.OnValueChanged += HandleNetStateChangedSByte;
            NetActiveProgressBasisPoints.OnValueChanged += HandleNetStateChangedUShort;
            NetActiveNodeDefenseState.OnValueChanged += HandleNetStateChangedByte;
            NetPauseGraceRemainingCentiseconds.OnValueChanged += HandleNetStateChangedUShort;
            NetExfilRemainingCentiseconds.OnValueChanged += HandleNetStateChangedUShort;
            NetStateRevision.OnValueChanged += HandleNetStateChangedUInt;
            _netVarsSubscribed = true;
        }

        private void UnsubscribeNetVars()
        {
            if (!_netVarsSubscribed)
                return;

            NetStage.OnValueChanged -= HandleNetStateChangedByte;
            NetAlignedNodesBitmask.OnValueChanged -= HandleNetStateChangedByte;
            NetActiveNodeIndex.OnValueChanged -= HandleNetStateChangedSByte;
            NetActiveProgressBasisPoints.OnValueChanged -= HandleNetStateChangedUShort;
            NetActiveNodeDefenseState.OnValueChanged -= HandleNetStateChangedByte;
            NetPauseGraceRemainingCentiseconds.OnValueChanged -= HandleNetStateChangedUShort;
            NetExfilRemainingCentiseconds.OnValueChanged -= HandleNetStateChangedUShort;
            NetStateRevision.OnValueChanged -= HandleNetStateChangedUInt;
            _netVarsSubscribed = false;
        }

        private void HandleNetStateChangedByte(byte previous, byte current) => OnClientNetVarUpdated();
        private void HandleNetStateChangedSByte(sbyte previous, sbyte current) => OnClientNetVarUpdated();
        private void HandleNetStateChangedUShort(ushort previous, ushort current) => OnClientNetVarUpdated();
        private void HandleNetStateChangedUInt(uint previous, uint current) => OnClientNetVarUpdated();

        private void OnClientNetVarUpdated()
        {
            if (IsServer)
                return;

            HydrateDomainFromNetVars(force: false);
            RefreshAllNodeVisuals();
        }

        private void HydrateDomainFromNetVars(bool force)
        {
            var snapshot = new CoopRelayQuestReplicatedState(
                (RelayQuestStage)NetStage.Value,
                NetAlignedNodesBitmask.Value,
                NetActiveNodeIndex.Value,
                NetActiveProgressBasisPoints.Value,
                (RelayNodeDefenseState)NetActiveNodeDefenseState.Value,
                NetPauseGraceRemainingCentiseconds.Value,
                NetExfilRemainingCentiseconds.Value,
                NetStateRevision.Value);

            _domain.ApplyAuthoritativeReplicatedState(in snapshot, force);
        }
#endif
    }
}
