using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S032 Host-Authoritative Wave 15+ Exfil Vote, 90s Siege, SignalHusk Boss Injection,
    /// 15m Green Flare Pad Clearance, Overtime Grace &amp; Safe Endless Fallback Controller.
    /// Zero UnityEngine.Input calls, zero Shader.Find / new Material(), and 0 B/frame hot path.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopExfilSiegeController : NetworkBehaviour
#else
    public sealed class CoopExfilSiegeController : MonoBehaviour
#endif
    {
        public static CoopExfilSiegeController ActiveController { get; private set; }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly ZombieArchetype[] SiegeArchetypeCycle =
        {
            ZombieArchetype.Runner,
            ZombieArchetype.Shambler,
            ZombieArchetype.Howler,
            ZombieArchetype.Runner,
            ZombieArchetype.ArmoredRiot,
            ZombieArchetype.Stalker
        };

        private const float ExfilAcceleratedSpawnIntervalSeconds = 0.78f;
        private const float ChopperApproachAudioIntervalSeconds = 15.0f;
        private const int PadRingSegments = 48;

        [Header("Scene & Runtime References")]
        [SerializeField] private CoopZombieMatchController _match;
        [SerializeField] private CoopRelayQuestController _relayQuest;
        [SerializeField] private CoopExfilRadio _exfilRadio;
        [SerializeField] private Transform _exfilPadCenter;
        [SerializeField] private LineRenderer _exfilPadPerimeterRing;
        [SerializeField] private Renderer[] _exfilFlareRenderers = Array.Empty<Renderer>();
        [SerializeField] private Light _exfilPadBeaconLight;
        [SerializeField] private CoopMatchSummaryUi _matchSummaryUi;

        [Header("S032 Emerald Pad Visuals (#2EC770)")]
        [SerializeField] private Color _exfilEmeraldColor = new Color(0.180f, 0.780f, 0.440f, 1f);
        [SerializeField] private Color _overtimeAmberColor = new Color(0.950f, 0.450f, 0.140f, 1f);

#if LS_HAS_NGO
        public readonly NetworkVariable<bool> ExfilVoteActive = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> VoteRemainingSec = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> YesVotes = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> NoVotes = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<byte> ActiveVotePlayers = new NetworkVariable<byte>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> ExfilRemainingSec = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<float> OvertimeRemainingSec = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<int> RemainingPadZombies = new NetworkVariable<int>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public readonly NetworkVariable<bool> IsOvertimeNet = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        private bool _netVarsSubscribed;
#endif

        private readonly CoopRelayQuestDomain _fallbackDomain = new CoopRelayQuestDomain();
        private readonly Vector3[] _ringPointsScratch = new Vector3[PadRingSegments];
        private MaterialPropertyBlock _mpb;

        private float _siegeSpawnAccumulator;
        private float _approachAudioAccumulator;
        private int _siegeSpawnCursor;
        private int _authoritativePadZombieCount;
        private float _resolveTimer;
        private bool _ringGeometryInitialized;
        private bool _padVisualsVisible;
        private byte _localVotedMask;

        public bool IsVoteActive
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return ExfilVoteActive.Value;
#endif
                return ResolveQuestDomain().IsExfilVoteActive;
            }
        }

        public float VoteRemainingSeconds
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return VoteRemainingSec.Value;
#endif
                return ResolveQuestDomain().ExfilVoteRemainingSeconds;
            }
        }

        public int YesVoteCount
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return YesVotes.Value;
#endif
                return ResolveQuestDomain().ExfilVoteYesCount;
            }
        }

        public int NoVoteCount
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return NoVotes.Value;
#endif
                return ResolveQuestDomain().ExfilVoteNoCount;
            }
        }

        public int ActiveVotePlayerCount
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return ActiveVotePlayers.Value;
#endif
                return ResolveQuestDomain().ExfilVoteActivePlayers;
            }
        }

        public bool IsSiegeActive
        {
            get
            {
                CoopZombieMatchController match = ResolveMatch();
                return match != null && match.Phase == MatchPhase.ExfilSiege;
            }
        }

        public bool IsOvertimeActive
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return IsOvertimeNet.Value;
#endif
                return ResolveQuestDomain().IsExfilOvertimeActive;
            }
        }

        public float ExfilRemainingSeconds
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return ExfilRemainingSec.Value;
#endif
                return ResolveQuestDomain().ExfilRemainingSeconds;
            }
        }

        public float OvertimeRemainingSeconds
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return OvertimeRemainingSec.Value;
#endif
                return ResolveQuestDomain().ExfilOvertimeRemainingSeconds;
            }
        }

        public int RemainingPadZombieCount
        {
            get
            {
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return RemainingPadZombies.Value;
#endif
                return _authoritativePadZombieCount;
            }
        }

        public float ExfilElapsedSeconds => ResolveQuestDomain().ExfilElapsedSeconds;
        public bool HasSpawnedExfilSignalHusk => ResolveQuestDomain().HasSpawnedExfilSignalHusk;
        public bool IsPadPerimeterVisible => _padVisualsVisible;

        public Vector3 ExfilPadCenterPosition
        {
            get
            {
                if (_exfilPadCenter != null)
                    return _exfilPadCenter.position;
                if (_exfilRadio != null)
                    return _exfilRadio.transform.position;
                CoopZombieMatchController match = ResolveMatch();
                return match != null ? match.transform.position : Vector3.zero;
            }
        }

        public bool LocalPlayerHasVoted
        {
            get
            {
                CoopZombieMatchController match = ResolveMatch();
                int slot = match != null ? Mathf.Clamp(match.LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers) : 1;
#if LS_HAS_NGO
                if (IsSpawned && !IsServer)
                    return (_localVotedMask & (1 << (slot - 1))) != 0;
#endif
                return ResolveQuestDomain().HasSlotVoted(slot);
            }
        }

        private void Awake()
        {
            if (ActiveController == null)
                ActiveController = this;
            _mpb = new MaterialPropertyBlock();
            EnsurePadRingGeometry();
            ApplyPadVisuals(active: false, overtime: false, Time.unscaledTime);
        }

        private void OnEnable()
        {
            if (ActiveController == null)
                ActiveController = this;
            ResolveReferences();
            SyncPadVisualMaterialsFromCatalog();
        }

        private void Start()
        {
            ResolveReferences();
            SyncPadVisualMaterialsFromCatalog();
        }

        private void OnDisable()
        {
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
#if LS_HAS_NGO
            UnsubscribeNetVars();
            base.OnDestroy();
#endif
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (ActiveController == null || IsServer || IsOwner)
                ActiveController = this;
            SubscribeNetVars();
            ResolveReferences();
            if (IsServer)
                PublishNetworkState(force: true);
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeNetVars();
            base.OnNetworkDespawn();
        }
#endif

        public void ConfigureReferences(
            CoopZombieMatchController match,
            CoopRelayQuestController relayQuest,
            CoopExfilRadio radio,
            Transform padCenter,
            LineRenderer perimeterRing,
            Renderer[] flareRenderers,
            Light padLight,
            CoopMatchSummaryUi summaryUi = null)
        {
            _match = match;
            _relayQuest = relayQuest;
            _exfilRadio = radio;
            _exfilPadCenter = padCenter;
            _exfilPadPerimeterRing = perimeterRing;
            _exfilFlareRenderers = flareRenderers ?? Array.Empty<Renderer>();
            _exfilPadBeaconLight = padLight;
            if (summaryUi != null)
                _matchSummaryUi = summaryUi;

            _ringGeometryInitialized = false;
            EnsurePadRingGeometry();
            SyncPadVisualMaterialsFromCatalog();

            if (_match != null)
                _match.BindExfilSiegeController(this);
            if (_match != null && _matchSummaryUi != null)
                _match.BindMatchSummaryUi(_matchSummaryUi);
        }

        public void ResetForMatchRetry()
        {
            _siegeSpawnAccumulator = 0f;
            _approachAudioAccumulator = 0f;
            _siegeSpawnCursor = 0;
            _authoritativePadZombieCount = 0;
            _localVotedMask = 0;
            _fallbackDomain.Reset();
            ApplyPadVisuals(active: false, overtime: false, Time.unscaledTime);
            PublishNetworkState(force: true);
        }

        public void StartExfilVote(int initiatorSlot)
        {
            TryStartExfilVote(initiatorSlot);
        }

        public bool TryStartExfilVote(int initiatorSlot)
        {
            CoopZombieMatchController match = ResolveMatch();
            if (match == null)
                return false;

            int safeSlot = Mathf.Clamp(initiatorSlot, 1, CoopSnapshotCodec.MaxPlayers);

#if LS_HAS_NGO
            if (IsSpawned && !IsServer)
            {
                if (IsVoteActive || match.Phase == MatchPhase.ExfilSiege || match.CurrentWave < BalanceCatalog.ExfilUnlockWave)
                {
                    match.PriorityAudio?.PlayUiDeniedCue();
                    return false;
                }

                _localVotedMask |= (byte)(1 << (safeSlot - 1));
                RequestStartExfilVoteServerRpc(safeSlot);
                return true;
            }
#endif

            return ExecuteStartVoteAuthoritative(safeSlot);
        }

        public void CastVote(int slot, bool accept)
        {
            TryCastVote(slot, accept);
        }

        public bool TryCastVote(int slot, bool accept)
        {
            CoopZombieMatchController match = ResolveMatch();
            if (match == null)
                return false;

            int safeSlot = Mathf.Clamp(slot, 1, CoopSnapshotCodec.MaxPlayers);

#if LS_HAS_NGO
            if (IsSpawned && !IsServer)
            {
                if (!IsVoteActive || LocalPlayerHasVoted)
                    return false;
                _localVotedMask |= (byte)(1 << (safeSlot - 1));
                SubmitExfilVoteServerRpc(safeSlot, accept);
                return true;
            }
#endif

            return ExecuteCastVoteAuthoritative(safeSlot, accept);
        }

#if LS_HAS_NGO
        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestStartExfilVoteServerRpc(int initiatorSlot)
        {
            ExecuteStartVoteAuthoritative(Mathf.Clamp(initiatorSlot, 1, CoopSnapshotCodec.MaxPlayers));
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitExfilVoteServerRpc(int slot, bool accept)
        {
            ExecuteCastVoteAuthoritative(Mathf.Clamp(slot, 1, CoopSnapshotCodec.MaxPlayers), accept);
        }
#endif

        private bool ExecuteStartVoteAuthoritative(int initiatorSlot)
        {
            if (!IsAuthoritativeHost())
                return false;

            CoopZombieMatchController match = ResolveMatch();
            if (match == null || match.WaveDirector == null)
                return false;

            CoopRelayQuestDomain domain = ResolveQuestDomain();
            if (match.PowerGridOnline && !domain.PowerOnline)
                domain.OnPowerActivated(match.CurrentWave);

            if (!domain.AreAllNodesAligned)
            {
                match.ShowQuestBanner(
                    $"EXFIL LOCKED — ALIGN {BalanceCatalog.RelayNodeCount} RELAY NODES ({domain.AlignedNodeCount}/{BalanceCatalog.RelayNodeCount})",
                    3.0f);
                match.PriorityAudio?.PlayUiDeniedCue();
                return false;
            }

            if (!match.WaveDirector.CanStartExfil || !domain.CanTriggerExfil(match.CurrentWave))
            {
                match.ShowQuestBanner($"EXFIL UNLOCKS AT WAVE {BalanceCatalog.ExfilUnlockWave}", 3.0f);
                match.PriorityAudio?.PlayUiDeniedCue();
                return false;
            }

            int activePlayers = ResolveActiveSquadPlayerCount(match);
            ExfilVoteState state = domain.StartVote(match.CurrentWave, initiatorSlot, activePlayers);

            if (state.Status == ExfilVoteStatus.Accepted)
            {
                HandleVoteAcceptedAuthoritative(match, domain);
                return true;
            }

            if (state.IsActive)
            {
                PlayExfilRadioCallAudio(match);
                match.ShowQuestBanner(
                    $"EXFIL VOTE INITIATED — [F1/Y] ACCEPT  |  [F2/N] DECLINE ({Mathf.CeilToInt(state.RemainingSeconds)}s)",
                    3.5f);
                _relayQuest?.PublishNetworkStateNow(force: true);
                PublishNetworkState(force: true);
                return true;
            }

            return false;
        }

        private bool ExecuteCastVoteAuthoritative(int slot, bool accept)
        {
            if (!IsAuthoritativeHost())
                return false;

            CoopZombieMatchController match = ResolveMatch();
            if (match == null || match.WaveDirector == null)
                return false;

            CoopRelayQuestDomain domain = ResolveQuestDomain();
            if (!domain.IsExfilVoteActive || domain.HasSlotVoted(slot))
                return false;

            ExfilVoteState state = domain.CastVote(slot, accept, match.CurrentWave);

            if (state.Status == ExfilVoteStatus.Accepted)
            {
                HandleVoteAcceptedAuthoritative(match, domain);
                return true;
            }

            if (state.Status == ExfilVoteStatus.DeclinedToEndless)
            {
                HandleVoteDeclinedAuthoritative(match, domain);
                return true;
            }

            _relayQuest?.PublishNetworkStateNow(force: true);
            PublishNetworkState(force: true);
            return true;
        }

        private void Update()
        {
            if (IsVoteActive && !LocalPlayerHasVoted)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    CoopZombieMatchController match = ResolveMatch();
                    int localSlot = match != null ? Mathf.Clamp(match.LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers) : 1;
                    if (kb.f1Key.wasPressedThisFrame || kb.yKey.wasPressedThisFrame)
                    {
                        CastVote(localSlot, accept: true);
                    }
                    else if (kb.f2Key.wasPressedThisFrame || kb.nKey.wasPressedThisFrame)
                    {
                        CastVote(localSlot, accept: false);
                    }
                }
            }

            bool siegeVisualActive = IsSiegeActive;
            if (siegeVisualActive || _padVisualsVisible)
                ApplyPadVisuals(siegeVisualActive, IsOvertimeActive, Time.unscaledTime);
        }

        private void FixedUpdate()
        {
            if (_match == null)
            {
                _resolveTimer += Time.fixedDeltaTime;
                if (_resolveTimer >= 0.5f)
                {
                    _resolveTimer = 0f;
                    ResolveReferences();
                }
            }

            if (IsAuthoritativeHost())
                SimulateHostTick(Time.fixedDeltaTime, padZombieOverride: -1);
        }

        public ExfilSiegeTickResult SimulateHostTick(float deltaSeconds, int padZombieOverride = -1)
        {
            using (CoopProfilerMarkers.ExfilSiegeTick.Auto())
            {
                if (!IsAuthoritativeHost() || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds < 0f)
                    return default;

                CoopZombieMatchController match = ResolveMatch();
                if (match == null || match.WaveDirector == null)
                    return default;

                CoopRelayQuestDomain domain = ResolveQuestDomain();

                if (domain.IsExfilVoteActive)
                {
                    ExfilVoteState voteState = domain.TickVote(deltaSeconds, match.CurrentWave);
                    if (voteState.Status == ExfilVoteStatus.Accepted)
                    {
                        HandleVoteAcceptedAuthoritative(match, domain);
                    }
                    else if (voteState.Status == ExfilVoteStatus.DeclinedToEndless)
                    {
                        HandleVoteDeclinedAuthoritative(match, domain);
                    }
                    else
                    {
                        PublishNetworkState(force: false);
                    }
                    return default;
                }

                if (match.Phase != MatchPhase.ExfilSiege)
                {
                    _authoritativePadZombieCount = 0;
                    return default;
                }

                int padZombies = padZombieOverride >= 0
                    ? padZombieOverride
                    : CountRemainingZombiesInExfilPad(match);
                _authoritativePadZombieCount = padZombies;

                ExfilSiegeTickResult result = domain.TickExfilTimer(deltaSeconds, padZombies);
                match.SyncExfilRemainingSeconds(domain.ExfilRemainingSeconds);

                if (result.ShouldSpawnExfilSignalHusk)
                {
                    match.SpawnExfilSiegeZombie(ZombieArchetype.SignalHusk);
                    match.ShowQuestBanner("WARNING: SIGNAL HUSK BREACHING EXFIL PAD!", 4.0f);
                    PlayBossBreachAudio(match);
                }

                if (!domain.IsExfilOvertimeActive && result.Outcome == ExfilTickOutcome.Active)
                {
                    TickAcceleratedSiegeSpawning(match, deltaSeconds);
                    TickChopperApproachAudio(match, deltaSeconds);
                }

                if (result.EnteredOvertimeThisTick)
                {
                    match.ShowQuestBanner(
                        $"EXFIL OVERTIME ({BalanceCatalog.ExfilOvertimeGraceSeconds:0}s) — CLEAR REMAINING ZOMBIES FROM PAD!",
                        4.5f);
                    match.PriorityAudio?.PlayUiDeniedCue();
                }

                if (result.VictoryTriggeredThisTick)
                {
                    _authoritativePadZombieCount = 0;
                    ApplyPadVisuals(active: false, overtime: false, Time.unscaledTime);
                    _relayQuest?.PublishNetworkStateNow(force: true);
                    PublishNetworkState(force: true);
                    match.CompleteExfilVictory(domain.ExfilElapsedSeconds);
                    return result;
                }

                if (result.TimedOutToEndlessThisTick)
                {
                    _authoritativePadZombieCount = 0;
                    ApplyPadVisuals(active: false, overtime: false, Time.unscaledTime);
                    _relayQuest?.PublishNetworkStateNow(force: true);
                    PublishNetworkState(force: true);
                    match.HandleExfilTimeoutEndlessFallback();
                    return result;
                }

                PublishNetworkState(force: false);
                return result;
            }
        }

        private void HandleVoteAcceptedAuthoritative(CoopZombieMatchController match, CoopRelayQuestDomain domain)
        {
            _localVotedMask = 0;
            _siegeSpawnAccumulator = 0f;
            _approachAudioAccumulator = 0f;
            _siegeSpawnCursor = 0;
            _authoritativePadZombieCount = 0;

            if (match.WaveDirector.CanStartExfil)
                match.WaveDirector.EnterExfilSiege();

            match.SyncExfilRemainingSeconds(domain.ExfilRemainingSeconds);
            ApplyPadVisuals(active: true, overtime: false, Time.unscaledTime);
            PlayExfilRadioCallAudio(match);

            match.ShowQuestBanner(
                $"EXFIL CHOPPER INBOUND — HOLD PAD FOR {BalanceCatalog.ExfilSiegeDurationSeconds:0} SECONDS!",
                4.5f);

            _relayQuest?.PublishNetworkStateNow(force: true);
            PublishNetworkState(force: true);
        }

        private void HandleVoteDeclinedAuthoritative(CoopZombieMatchController match, CoopRelayQuestDomain domain)
        {
            _localVotedMask = 0;
            domain.ResetExfilToUnlockedForEndless();
            match.PriorityAudio?.PlayUiDeniedCue();
            match.HandleExfilVoteDeclinedEndless();
            _relayQuest?.PublishNetworkStateNow(force: true);
            PublishNetworkState(force: true);
        }

        private void TickAcceleratedSiegeSpawning(CoopZombieMatchController match, float dt)
        {
            int cap = match.WaveDirector != null
                ? Mathf.Min(match.WaveDirector.ActiveCap, WaveDirectorDomain.MaxActiveCap)
                : WaveDirectorDomain.MaxActiveCap;

            if (match.ActiveAgents.Count >= cap)
                return;

            _siegeSpawnAccumulator += dt;
            if (_siegeSpawnAccumulator < ExfilAcceleratedSpawnIntervalSeconds)
                return;

            _siegeSpawnAccumulator = 0f;
            ZombieArchetype archetype = SiegeArchetypeCycle[_siegeSpawnCursor % SiegeArchetypeCycle.Length];
            _siegeSpawnCursor++;
            match.SpawnExfilSiegeZombie(archetype);
        }

        private void TickChopperApproachAudio(CoopZombieMatchController match, float dt)
        {
            _approachAudioAccumulator += dt;
            if (_approachAudioAccumulator < ChopperApproachAudioIntervalSeconds)
                return;

            _approachAudioAccumulator = 0f;
            CoopPriorityAudioDirector audio = match.PriorityAudio;
            if (audio != null && audio.Catalog != null &&
                audio.Catalog.HowlerScreamClips != null &&
                audio.Catalog.HowlerScreamClips.Length > 0)
            {
                audio.PlayThreatCue(audio.Catalog.HowlerScreamClips, ExfilPadCenterPosition);
            }
        }

        public int CountRemainingZombiesInExfilPad(CoopZombieMatchController match = null)
        {
            using (CoopProfilerMarkers.ExfilPadScan.Auto())
            {
                CoopZombieMatchController targetMatch = match ?? ResolveMatch();
                if (targetMatch == null)
                    return 0;

                IReadOnlyList<CoopZombieAgent> agents = targetMatch.ActiveAgents;
                if (agents == null || agents.Count == 0)
                    return 0;

                Vector3 center = ExfilPadCenterPosition;
                float radiusSq = BalanceCatalog.ExfilPadRadiusMeters * BalanceCatalog.ExfilPadRadiusMeters;
                int count = 0;

                for (int i = 0; i < agents.Count; i++)
                {
                    CoopZombieAgent agent = agents[i];
                    if (agent == null || agent.IsDead)
                        continue;

                    Vector3 pos = agent.transform.position;
                    float dx = pos.x - center.x;
                    float dz = pos.z - center.z;
                    float dy = Mathf.Abs(pos.y - center.y);
                    if (dx * dx + dz * dz <= radiusSq && dy <= 6.0f)
                        count++;
                }

                return count;
            }
        }

        private int ResolveActiveSquadPlayerCount(CoopZombieMatchController match)
        {
            if (match.Escrow != null)
            {
                int count = 0;
                for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                {
                    if (match.Escrow.HasPlayer(new MatchPlayerId(slot)))
                        count++;
                }
                if (count >= 1)
                    return count;
            }
            return match.WaveDirector != null ? Mathf.Clamp(match.WaveDirector.PlayerCount, 1, CoopSnapshotCodec.MaxPlayers) : 1;
        }

        private void PlayExfilRadioCallAudio(CoopZombieMatchController match)
        {
            CoopPriorityAudioDirector audio = match.PriorityAudio;
            if (audio == null || audio.Catalog == null)
                return;

            AudioClip[] clips = audio.Catalog.StationPurchaseClips != null && audio.Catalog.StationPurchaseClips.Length > 0
                ? audio.Catalog.StationPurchaseClips
                : audio.Catalog.PowerGridOnlineClips;
            if (clips != null && clips.Length > 0)
                audio.PlayStationCue(clips, ExfilPadCenterPosition);
        }

        private void PlayBossBreachAudio(CoopZombieMatchController match)
        {
            CoopPriorityAudioDirector audio = match.PriorityAudio;
            if (audio == null || audio.Catalog == null)
                return;

            AudioClip[] clips = audio.Catalog.SignalHuskRoarClips != null && audio.Catalog.SignalHuskRoarClips.Length > 0
                ? audio.Catalog.SignalHuskRoarClips
                : audio.Catalog.HowlerScreamClips;
            if (clips != null && clips.Length > 0)
                audio.PlayThreatCue(clips, ExfilPadCenterPosition);
        }

        private void EnsurePadRingGeometry()
        {
            if (_ringGeometryInitialized || _exfilPadPerimeterRing == null)
                return;

            _exfilPadPerimeterRing.useWorldSpace = false;
            _exfilPadPerimeterRing.loop = true;
            _exfilPadPerimeterRing.positionCount = PadRingSegments;
            _exfilPadPerimeterRing.shadowCastingMode = ShadowCastingMode.Off;
            _exfilPadPerimeterRing.receiveShadows = false;

            float radius = BalanceCatalog.ExfilPadRadiusMeters;
            float step = Mathf.PI * 2f / PadRingSegments;
            for (int i = 0; i < PadRingSegments; i++)
            {
                float angle = i * step;
                _ringPointsScratch[i] = new Vector3(Mathf.Cos(angle) * radius, 0.12f, Mathf.Sin(angle) * radius);
            }
            _exfilPadPerimeterRing.SetPositions(_ringPointsScratch);
            _ringGeometryInitialized = true;
        }

        private void SyncPadVisualMaterialsFromCatalog()
        {
            CoopZombieMatchController match = ResolveMatch();
            CoopPolygonThemeCatalog catalog = match != null ? match.ThemeCatalog : null;
            if (catalog == null)
                return;

            if (_exfilPadPerimeterRing != null && catalog.ExfilPadRingMaterial != null)
                _exfilPadPerimeterRing.sharedMaterial = catalog.ExfilPadRingMaterial;

            if (_exfilFlareRenderers != null && catalog.ExfilBeaconMaterial != null)
            {
                for (int i = 0; i < _exfilFlareRenderers.Length; i++)
                {
                    if (_exfilFlareRenderers[i] != null && _exfilFlareRenderers[i].sharedMaterial == null)
                        _exfilFlareRenderers[i].sharedMaterial = catalog.ExfilBeaconMaterial;
                }
            }
        }

        private void ApplyPadVisuals(bool active, bool overtime, float unscaledTime)
        {
            _padVisualsVisible = active;
            Color pulseColor = overtime ? _overtimeAmberColor : _exfilEmeraldColor;
            float pulse = 0.65f + 0.35f * Mathf.Sin(unscaledTime * (overtime ? 8.0f : 4.5f));

            if (_exfilPadPerimeterRing != null)
            {
                _exfilPadPerimeterRing.enabled = active;
                if (active)
                {
                    if (_mpb == null)
                        _mpb = new MaterialPropertyBlock();
                    _exfilPadPerimeterRing.GetPropertyBlock(_mpb);
                    _mpb.SetColor(BaseColorId, new Color(pulseColor.r, pulseColor.g, pulseColor.b, 0.85f * pulse));
                    _exfilPadPerimeterRing.SetPropertyBlock(_mpb);
                }
            }

            if (_exfilFlareRenderers != null)
            {
                for (int i = 0; i < _exfilFlareRenderers.Length; i++)
                {
                    Renderer rend = _exfilFlareRenderers[i];
                    if (rend == null)
                        continue;

                    if (rend.enabled != active)
                        rend.enabled = active;

                    if (active)
                    {
                        if (_mpb == null)
                            _mpb = new MaterialPropertyBlock();
                        rend.GetPropertyBlock(_mpb);
                        _mpb.SetColor(BaseColorId, pulseColor);
                        _mpb.SetColor(EmissionColorId, pulseColor * (1.8f * pulse));
                        rend.SetPropertyBlock(_mpb);
                    }
                }
            }

            if (_exfilPadBeaconLight != null)
            {
                _exfilPadBeaconLight.enabled = active;
                if (active)
                {
                    _exfilPadBeaconLight.color = pulseColor;
                    _exfilPadBeaconLight.intensity = 2.0f + 1.6f * pulse;
                }
            }
        }

        private void ResolveReferences()
        {
            if (_match == null)
                _match = CoopZombieMatchController.Instance ?? FindAnyObjectByType<CoopZombieMatchController>();
            if (_relayQuest == null)
                _relayQuest = CoopRelayQuestController.ActiveController ?? FindAnyObjectByType<CoopRelayQuestController>();
            if (_exfilRadio == null)
                _exfilRadio = FindAnyObjectByType<CoopExfilRadio>();
            if (_matchSummaryUi == null)
                _matchSummaryUi = CoopMatchSummaryUi.ActiveInstance ?? FindAnyObjectByType<CoopMatchSummaryUi>();

            if (_match != null)
                _match.BindExfilSiegeController(this);
            if (_match != null && _matchSummaryUi != null)
                _match.BindMatchSummaryUi(_matchSummaryUi);
        }

        private CoopZombieMatchController ResolveMatch()
        {
            if (_match == null)
                _match = CoopZombieMatchController.Instance;
            return _match;
        }

        private CoopRelayQuestDomain ResolveQuestDomain()
        {
            if (_relayQuest == null)
                _relayQuest = CoopRelayQuestController.ActiveController;
            return _relayQuest != null ? _relayQuest.Domain : _fallbackDomain;
        }

        private bool IsAuthoritativeHost()
        {
#if LS_HAS_NGO
            NetworkManager nm = NetworkManager != null ? NetworkManager : NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
                return nm.IsServer;
#endif
            CoopZombieMatchController match = ResolveMatch();
            return match == null || !match.IsRemoteCoopClient;
        }

        private void PublishNetworkState(bool force)
        {
#if LS_HAS_NGO
            if (!IsSpawned || !IsServer)
                return;

            CoopRelayQuestDomain domain = ResolveQuestDomain();
            bool voteActive = domain.IsExfilVoteActive;
            float voteSec = domain.ExfilVoteRemainingSeconds;
            byte yes = (byte)Mathf.Clamp(domain.ExfilVoteYesCount, 0, 4);
            byte no = (byte)Mathf.Clamp(domain.ExfilVoteNoCount, 0, 4);
            byte activePlayers = (byte)Mathf.Clamp(domain.ExfilVoteActivePlayers, 0, 4);
            float exfilSec = domain.ExfilRemainingSeconds;
            float overtimeSec = domain.ExfilOvertimeRemainingSeconds;
            int padCount = _authoritativePadZombieCount;
            bool isOvertime = domain.IsExfilOvertimeActive;

            if (force || ExfilVoteActive.Value != voteActive) ExfilVoteActive.Value = voteActive;
            if (force || Mathf.Abs(VoteRemainingSec.Value - voteSec) >= 0.05f) VoteRemainingSec.Value = voteSec;
            if (force || YesVotes.Value != yes) YesVotes.Value = yes;
            if (force || NoVotes.Value != no) NoVotes.Value = no;
            if (force || ActiveVotePlayers.Value != activePlayers) ActiveVotePlayers.Value = activePlayers;
            if (force || Mathf.Abs(ExfilRemainingSec.Value - exfilSec) >= 0.05f) ExfilRemainingSec.Value = exfilSec;
            if (force || Mathf.Abs(OvertimeRemainingSec.Value - overtimeSec) >= 0.05f) OvertimeRemainingSec.Value = overtimeSec;
            if (force || RemainingPadZombies.Value != padCount) RemainingPadZombies.Value = padCount;
            if (force || IsOvertimeNet.Value != isOvertime) IsOvertimeNet.Value = isOvertime;
#endif
        }

#if LS_HAS_NGO
        private void SubscribeNetVars()
        {
            if (_netVarsSubscribed)
                return;
            ExfilVoteActive.OnValueChanged += HandleVoteActiveChanged;
            _netVarsSubscribed = true;
        }

        private void UnsubscribeNetVars()
        {
            if (!_netVarsSubscribed)
                return;
            ExfilVoteActive.OnValueChanged -= HandleVoteActiveChanged;
            _netVarsSubscribed = false;
        }

        private void HandleVoteActiveChanged(bool previous, bool current)
        {
            if (!current)
                _localVotedMask = 0;
        }
#endif
    }
}
