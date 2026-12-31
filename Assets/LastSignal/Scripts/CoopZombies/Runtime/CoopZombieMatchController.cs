using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Host-Authoritative Co-op Zombies match controller (Wave Director + Economy Escrow + Lag Compensation + 30Hz Snapshots).
    /// Bridges Pure C# Domain rules to Unity Runtime scene entities and POLYGON visual swap catalog.
    /// </summary>
    public sealed class CoopZombieMatchController : MonoBehaviour
    {
        public static CoopZombieMatchController Instance { get; private set; }

        [Header("Low-Poly POLYGON Theme & Lighting")]
        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;
        [SerializeField] private Light[] _facilityFloodlights = Array.Empty<Light>();
        [SerializeField] private GameObject _powerOnlineSignifier;
        [SerializeField] private CoopPlayerController _localPlayer;

        public BalanceCatalog Catalog { get; private set; }
        public WaveDirectorDomain WaveDirector { get; private set; }
        public CoopEconomyEscrow Escrow { get; private set; }
        public CoopSupplyBoxService SupplyBox { get; private set; }
        public LagCompensationBuffer LagComp { get; private set; }
        public ICoopNetworkTransport Transport { get; private set; }
        public CoopPolygonThemeCatalog ThemeCatalog => _themeCatalog;
        public CoopWaveSpawnDirector SpawnDirector => _spawnDirector;
        public CoopSeveredLimbPool SeveredLimbPool => _severedLimbPool;
        public CoopPowerUpManager PowerUpManager => _powerUpManager;
        public CoopSupplyBoxInteractable ActiveSupplyBox => _activeSupplyBox;
        public IReadOnlyList<CoopZoneDoor> ZoneDoors => _zoneDoors;
        public IReadOnlyDictionary<SocketId, CoopBarricadeWindow> Barricades => _barricades;
        public IReadOnlyList<CoopArenaTrapInteractable> ArenaTraps => _arenaTraps;
        public IReadOnlyCollection<ZoneId> UnlockedZones => _unlockedZones;
        public CoopStationNetworkState StationNetworkState => _stationNetworkState;
        public CoopRelayQuestController RelayQuestController => ResolveRelayQuestController();
        public CoopExfilSiegeController ExfilSiegeController => ResolveExfilSiegeController();
        public CoopMatchSummaryUi MatchSummaryUi => ResolveMatchSummaryUi();
        public CoopReviveNetworkController ReviveNetworkController => _reviveNetworkController;
        public CoopSessionResilienceController SessionResilienceController => _sessionResilienceController;
        public CoopSpectatorCamera SpectatorCamera => _spectatorCamera;
        public CoopPriorityAudioDirector PriorityAudio => ResolvePriorityAudio();
        public bool IsDoubleSignalActive => _powerUpManager != null && _powerUpManager.IsDoubleSignalActive;
        public bool IsInstaDismemberActive => _powerUpManager != null && _powerUpManager.IsInstaDismemberActive;
        public bool IsPowerSurgeActive => _powerUpManager != null && _powerUpManager.IsPowerSurgeActive;
        public ZombieAttackTokenArbitrator AttackTokenArbitrator { get; private set; }
        public CoopSpawnNodeSelector SpawnNodeSelector { get; private set; }
        public ICoopGameplayNoiseBridge NoiseBridge => _noiseBridge;
        public CoopPlayerController LocalPlayer => _localPlayer;
        public CoopLightingController LightingController => _lightingController;
        public bool IsBlackoutActive => Phase == MatchPhase.BlackoutWave;
        public bool IsLastThreeSprintActive => WaveDirector != null && WaveDirector.IsLastThreeSprintActive;
        public int ActiveDecoyCount => _spawnDirector != null ? _spawnDirector.ActiveDecoyCount : 0;
        public bool IsSoloMatch => WaveDirector == null || WaveDirector.PlayerCount <= 1;
        public IReadOnlyList<CoopZombieAgent> ActiveAgents => _activeAgents;
        public float CurrentFloodlightIntensityScale { get; private set; }
        public float CurrentFogDensityTarget { get; private set; } = 0.018f;
        public Vector3 InteriorNavMeshReferencePoint => _interiorReferencePoint;
        public bool HasInteriorNavMeshReferencePoint => _hasInteriorReferencePoint;

        public event Action<bool> PowerGridChanged;

        public MatchPlayerId LocalPlayerId { get; private set; } = new MatchPlayerId(1);
        public CoopCommandIdGenerator CommandIdGenerator => _commandIdGenerator;
        public CoopEconomyNetworkAdapter EconomyNetworkAdapter => _economyNetworkAdapter;
        public MatchPhase Phase => IsRemoteCoopClient && _sessionResilienceController != null && _sessionResilienceController.HasHydratedClientState
            ? _sessionResilienceController.LatestMatchSyncSnapshot.Phase
            : (WaveDirector != null ? WaveDirector.Phase : MatchPhase.Lobby);
        public int CurrentWave => IsRemoteCoopClient && _sessionResilienceController != null && _sessionResilienceController.HasHydratedClientState
            ? _sessionResilienceController.LatestMatchSyncSnapshot.CurrentWave
            : (WaveDirector != null ? WaveDirector.CurrentWave : 0);
        public int ZombiesRemaining => IsRemoteCoopClient && _sessionResilienceController != null && _sessionResilienceController.HasHydratedClientState
            ? _sessionResilienceController.LatestMatchSyncSnapshot.RemainingZombies
            : (WaveDirector != null ? WaveDirector.RemainingTotal : 0);
        public bool PowerGridOnline => Escrow != null && Escrow.PowerGridOnline;
        public float IntermissionRemainingSeconds { get; private set; }
        public float ExfilRemainingSeconds { get; private set; }
        public int LastIntermissionSkipFrame { get; private set; } = -1;

        public string BannerMessage { get; private set; } = string.Empty;
        public float BannerTimer { get; private set; }
        public string RewardToast { get; private set; } = string.Empty;
        public float RewardToastTimer { get; private set; }
        public string ThreatSubtitleMessage { get; private set; } = string.Empty;
        public float ThreatSubtitleTimer { get; private set; }
        public BandwidthTelemetryReport LatestTelemetry { get; private set; }
        public int ConnectedRemotePeerCount => _connectedPeerSlots.Count;
        public CoopTransportPeerEvent LastDisconnectEvent { get; private set; }
        public int TotalDisconnectEventsHandled { get; private set; }
        public long LastInboundCommandSequence { get; private set; }
        public int InboundCommandsProcessed { get; private set; }
        public uint CurrentServerTick => _simClock.CurrentTick;
        public uint CurrentSimulationTick => _simClock.CurrentTick;
        public float SimulationTickStepSeconds => (float)_simClock.FixedStepSeconds;
        public CoopSimulationTickClock SimulationClock => _simClock;
        public CoopSnapshotBroadcaster SnapshotBroadcaster => _snapshotBroadcaster;
        public CoopSnapshotReceiver SnapshotReceiver => _snapshotReceiver;
        public CoopHostMovementAuthority HostMovementAuthority => _hostMovementAuthority;
        public CoopHostLagCompValidator LagCompValidator { get; private set; }
        public CoopWeaponNetworkBridge WeaponNetworkBridge => _weaponNetworkBridge;
        public CoopRemotePlayerManager RemotePlayerManager => _remotePlayerManager;
        public CoopZombiePoolManager ZombiePoolManager => _zombiePoolManager;
        public bool IsRemoteCoopClient => Transport != null && Transport.IsConnected && !Transport.IsHost;

        public event Action<int, HitFeedbackTier> SpAwarded;
        public event Action<CoopTransportPeerEvent> PlayerPeerConnected;
        public event Action<CoopTransportPeerEvent> PlayerPeerDisconnected;
        public event Action<MatchPhase> MatchEnded;
        public event Action EndlessFallbackTriggered;

        private readonly List<CoopZombieSpawnPoint> _spawnPoints = new List<CoopZombieSpawnPoint>();
        private readonly Dictionary<SocketId, CoopBarricadeWindow> _barricades = new Dictionary<SocketId, CoopBarricadeWindow>();
        private readonly List<CoopZombieAgent> _activeAgents = new List<CoopZombieAgent>();
        private readonly CoopSimulationTickClock _simClock = new CoopSimulationTickClock(CoopSnapshotCodec.FixedTickRateHz);
        private readonly CoopHostMovementAuthority _hostMovementAuthority = new CoopHostMovementAuthority();
        private readonly CoopCommandIdGenerator _commandIdGenerator = new CoopCommandIdGenerator(1);
        private readonly byte[] _inputRxBuffer = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
        private readonly HashSet<ZoneId> _unlockedZones = new HashSet<ZoneId>();
        private readonly List<CoopZoneDoor> _zoneDoors = new List<CoopZoneDoor>(8);
        private readonly Dictionary<int, CoopZoneDoor> _zoneDoorsByTargetId = new Dictionary<int, CoopZoneDoor>(8);
        private readonly Dictionary<int, SocketId> _barricadeSocketByTargetId = new Dictionary<int, SocketId>(16);
        private readonly Dictionary<int, CoopWeaponLoadout> _remotePlayerLoadouts = new Dictionary<int, CoopWeaponLoadout>(4);
        private readonly List<CoopZombieSpawnPoint> _eligibleSpawns = new List<CoopZombieSpawnPoint>();
        private readonly CoopNoiseDecoyThrowable[] _decoyPool = new CoopNoiseDecoyThrowable[4];
        private readonly CoopFragGrenadeThrowable[] _fragPool = new CoopFragGrenadeThrowable[4];
        private readonly CoopMolotovThrowable[] _molotovPool = new CoopMolotovThrowable[4];
        private readonly CoopArmorPlatePickup[] _armorPickupPool = new CoopArmorPlatePickup[6];
        private readonly List<CoopArenaTrapInteractable> _arenaTraps = new List<CoopArenaTrapInteractable>(8);
        private readonly int[] _unlockedAnchorIndicesBuffer = new int[16];
        private readonly Dictionary<ulong, int> _connectedPeerSlots = new Dictionary<ulong, int>(4);
        private readonly byte[] _commandTxBuffer = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
        private readonly byte[] _commandRxBuffer = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
        private bool _ownsTransportLifetime;
        private bool _transportBound;

        private int _commandCounter;
        private int _decoyPoolCursor;
        private int _fragPoolCursor;
        private int _molotovPoolCursor;
        private int _armorPickupCursor;
        private float _spawnAccumulator;
        private int _spawnRoundRobin;
        private int _rngState = 1337;
        private float _floodlightTargetScale;
        private bool _blackoutFlickerActive;
        private bool _deadEyeHighlightActive;
        private readonly float[] _floodlightBaseIntensities = new float[16];
        private CoopWaveSpawnDirector _spawnDirector;
        private CoopPriorityAudioDirector _priorityAudio;
        private CoopSeveredLimbPool _severedLimbPool;
        private CoopPowerUpManager _powerUpManager;
        private CoopSupplyBoxInteractable _activeSupplyBox;
        private CoopQuestWeaponDropPickup _questArcDropPickup;
        private bool _questArcDropSpawned;
        private CoopVfxPoolManager _vfxPool;
        private CoopSnapshotBroadcaster _snapshotBroadcaster;
        private CoopSnapshotReceiver _snapshotReceiver;
        private CoopWeaponNetworkBridge _weaponNetworkBridge;
        private CoopRemotePlayerManager _remotePlayerManager;
        private CoopZombiePoolManager _zombiePoolManager;
        private CoopEconomyNetworkAdapter _economyNetworkAdapter;
        private CoopStationNetworkState _stationNetworkState;
        private CoopRelayQuestController _relayQuestController;
        private CoopExfilSiegeController _exfilSiegeController;
        private CoopLightingController _lightingController;
        private CoopMatchSummaryUi _matchSummaryUi;
        private bool _matchEndSummaryHandled;
        private CoopReviveNetworkController _reviveNetworkController;
        private CoopSessionResilienceController _sessionResilienceController;
        private CoopSpectatorCamera _spectatorCamera;
        private CoopWorldPingMarkerPool _pingMarkerPool;
        private CoopPingNetworkBridge _pingNetworkBridge;
        private CoopPingWheelController _pingWheelController;
        private readonly CoopPlayerVitalReplicatedSlot[] _reviveSlotScratch = new CoopPlayerVitalReplicatedSlot[CoopSnapshotCodec.MaxPlayers];
        private CoopNetworkBootstrap _observedBootstrap;
        private bool _lastReplicatedPowerGridOnline;
        private bool _isDestroying;
        private ICoopGameplayNoiseBridge _noiseBridge;
        private Func<double> _cachedTimeProvider;
        private Vector3 _interiorReferencePoint = new Vector3(0f, 0f, -4f);
        private bool _hasInteriorReferencePoint;
        private float _nextInteriorRefUpdateTime;

        public void ConfigureSceneReferences(
            CoopPolygonThemeCatalog catalog,
            Light[] floodlights,
            GameObject powerOnlineSignifier,
            CoopPlayerController localPlayer)
        {
            _themeCatalog = catalog;
            _facilityFloodlights = floodlights ?? Array.Empty<Light>();
            _powerOnlineSignifier = powerOnlineSignifier;
            _localPlayer = localPlayer;
            if (Transport != null)
            {
                BindRemotePlayerManager();
                BindZombiePoolManager();
            }
        }

        private void Awake()
        {
            Instance = this;

            Catalog = BalanceCatalog.CreateDefaultV2();
            WaveDirector = new WaveDirectorDomain(Catalog, playerCount: 1);
            Escrow = new CoopEconomyEscrow(Catalog);
            SupplyBox = new CoopSupplyBoxService(Catalog, Escrow, seed: Environment.TickCount);
            LagComp = new LagCompensationBuffer(capacityTicks: LagCompensationBuffer.DefaultCapacityTicks);
            LagCompValidator = new CoopHostLagCompValidator(
                LagComp,
                Catalog,
                this,
                FindActiveAgentByEntityId,
                () => _simClock.CurrentTick);
            AttackTokenArbitrator = new ZombieAttackTokenArbitrator();
            SpawnNodeSelector = new CoopSpawnNodeSelector();

            EnsureSnapshotComponents();
            BindBootstrapEvents();

            if (CoopNetworkBootstrap.Instance != null && CoopNetworkBootstrap.Instance.ActiveTransport != null)
            {
                BindTransport(CoopNetworkBootstrap.Instance.ActiveTransport, ownTransportLifetime: false);
            }
            else
            {
                ICoopNetworkTransport preferred = CreatePreferredTransport();
                preferred.StartHost();
                BindTransport(preferred, ownTransportLifetime: true);
            }

            if (!Escrow.HasPlayer(LocalPlayerId))
                Escrow.RegisterPlayer(LocalPlayerId, startingSp: 500);
            _unlockedZones.Add(new ZoneId("courtyard"));

            if (_localPlayer == null)
                _localPlayer = FindAnyObjectByType<CoopPlayerController>();
            BindLocalPredictionToTransport();

            _spawnDirector = GetComponent<CoopWaveSpawnDirector>();
            if (_spawnDirector == null)
                _spawnDirector = FindAnyObjectByType<CoopWaveSpawnDirector>();
            if (_spawnDirector == null)
                _spawnDirector = gameObject.AddComponent<CoopWaveSpawnDirector>();
            _spawnDirector.ConfigureAuthority(isHost: Transport == null || Transport.IsHost);

            _cachedTimeProvider = () => Time.timeAsDouble;

            _noiseBridge = ResolveGameplayNoiseBridge();
            _spawnDirector.SetNoiseBridge(_noiseBridge);
            _noiseBridge?.InitializeSession(_cachedTimeProvider);

            _severedLimbPool = GetComponent<CoopSeveredLimbPool>();
            if (_severedLimbPool == null)
                _severedLimbPool = FindAnyObjectByType<CoopSeveredLimbPool>();
            if (_severedLimbPool == null)
                _severedLimbPool = gameObject.AddComponent<CoopSeveredLimbPool>();
            _severedLimbPool.Initialize(_themeCatalog);

            _powerUpManager = GetComponent<CoopPowerUpManager>();
            if (_powerUpManager == null)
                _powerUpManager = FindAnyObjectByType<CoopPowerUpManager>();
            if (_powerUpManager == null)
                _powerUpManager = gameObject.AddComponent<CoopPowerUpManager>();
            _powerUpManager.Initialize(this, _themeCatalog, seed: Environment.TickCount);

            DiscoverArenaEntities();
            CacheFloodlightBaseIntensities();
            _lightingController = GetComponent<CoopLightingController>() ?? FindAnyObjectByType<CoopLightingController>();
            ApplyPowerGridLighting(online: false, blackout: false, instant: true);
            CoopBallisticsRuntimeBootstrap.EnsureBootstrapped(gameObject);
        }

        public void SetGameplayNoiseBridge(ICoopGameplayNoiseBridge bridge)
        {
            _noiseBridge = bridge;
            _spawnDirector?.SetNoiseBridge(bridge);
            if (_cachedTimeProvider == null)
                _cachedTimeProvider = () => Time.timeAsDouble;
            _noiseBridge?.InitializeSession(_cachedTimeProvider);

            if (_noiseBridge != null)
            {
                for (int i = 0; i < _activeAgents.Count; i++)
                {
                    if (_activeAgents[i] != null && !_activeAgents[i].IsDead)
                        _noiseBridge.RegisterZombieAgent(_activeAgents[i]);
                }
            }
        }

        private void Start()
        {
            if (_localPlayer != null)
            {
                _localPlayer.Initialize(this, Catalog);
                BindLocalPredictionToTransport();
                if (Transport != null)
                {
                    BindRemotePlayerManager();
                    BindZombiePoolManager();
                }
            }

            ResolvePriorityAudio();
            EnsureTacticalPingWired();

            WaveDirector.StartMatch();
            IntermissionRemainingSeconds = 2.0f;
            SetBanner("HOLD ASH CREEK COURTYARD — SURVIVE", 3.5f);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (BannerTimer > 0f) BannerTimer -= dt;
            if (RewardToastTimer > 0f) RewardToastTimer -= dt;
            if (ThreatSubtitleTimer > 0f) ThreatSubtitleTimer -= dt;

            if (Phase == MatchPhase.SquadWipe || Phase == MatchPhase.VictoryExfil)
            {
                _spectatorCamera?.Deactivate();
                EnsureMatchEndedHandled(Phase, ExfilSiegeController != null ? ExfilSiegeController.ExfilElapsedSeconds : 0f);
                CoopMatchSummaryUi summaryUi = ResolveMatchSummaryUi();
                if (summaryUi == null || !summaryUi.IsVisible)
                {
                    if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
                        RetryMatchClean();
                }
                return;
            }

            PlayerMatchLedger localLedger = Escrow.GetPlayer(LocalPlayerId);
            if (!IsRemoteCoopClient && _reviveNetworkController != null && _localPlayer != null)
            {
                _reviveNetworkController.SyncSlotVitals(
                    LocalPlayerId.Slot,
                    _localPlayer.CurrentHealth,
                    _localPlayer.MaxHealth,
                    _localPlayer.CurrentArmor,
                    _localPlayer.IsBleeding,
                    _localPlayer.HealthController != null ? _localPlayer.HealthController.State.PostReviveInvulnRemaining : 0f);
            }

            bool squadWiped = (_reviveNetworkController != null && _reviveNetworkController.IsSquadWipe) ||
                              (IsSoloMatch && localLedger.IsDead);
            if (squadWiped)
            {
                HandleSquadWipeTransition();
                return;
            }

            if (localLedger.IsDead)
            {
                EnsureLocalSpectatorCameraActive();
            }
            else if (_spectatorCamera != null && _spectatorCamera.IsActive)
            {
                _spectatorCamera.Deactivate();
            }

            // S017 Three-Layer Survivability (HP + 50% Armor + -2 HP/s Bleed + 4.5s/3.0s FieldMedic Regen)
            bool localDowned = localLedger.IsDowned;
            bool localDead = localLedger.IsDead;
            if (_localPlayer != null && !localDowned && !localDead)
            {
                if (_localPlayer.HealthController != null)
                {
                    _localPlayer.HealthController.TickVitals(
                        dt,
                        HasPerk(PerkType.VanguardRig),
                        HasPerk(PerkType.FieldMedic),
                        isDownedOrDead: false,
                        out bool downedByBleed);
                    if (downedByBleed)
                        HandleLocalPlayerEnteredDowned();
                }
                else if (_localPlayer.IsBleeding)
                {
                    if (_localPlayer.TickBleedDamage(BalanceCatalog.BleedDamagePerSecond * dt))
                    {
                        _localPlayer.ClearBleed();
                        HandleLocalPlayerEnteredDowned();
                    }
                }
            }

            if (_localPlayer != null && !localDowned && !localDead && Time.unscaledTime >= _nextInteriorRefUpdateTime)
            {
                _nextInteriorRefUpdateTime = Time.unscaledTime + 0.5f;
                if (NavMesh.SamplePosition(_localPlayer.transform.position, out NavMeshHit interiorHit, 2.0f, NavMesh.AllAreas)
                    && IsPositionOnInteriorSideOfBarricades(interiorHit.position))
                {
                    _interiorReferencePoint = interiorHit.position;
                    _hasInteriorReferencePoint = true;
                }
            }

            UpdateLightingTransition(dt);

            bool isAuthoritativeHost = Transport == null || Transport.IsHost;
            if (isAuthoritativeHost)
            {
                // Wave / Exfil state machine
                if (Phase == MatchPhase.Intermission || Phase == MatchPhase.EndlessMode)
                {
                    IntermissionRemainingSeconds -= dt;
                    if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
                    {
                        IntermissionRemainingSeconds = 0f;
                        LastIntermissionSkipFrame = Time.frameCount;
                    }

                    if (IntermissionRemainingSeconds <= 0f)
                        StartNextWave();
                }
                else if (Phase == MatchPhase.Spawning || Phase == MatchPhase.Active || Phase == MatchPhase.BlackoutWave)
                {
                    TickSpawning(dt);
                }
                else if (Phase == MatchPhase.ExfilSiege)
                {
                    if (ResolveExfilSiegeController() == null)
                    {
                        ExfilRemainingSeconds -= dt;
                        TickExfilPressure(dt);
                        if (ExfilRemainingSeconds <= 0f)
                        {
                            CompleteExfilVictory(BalanceCatalog.ExfilSiegeDurationSeconds);
                            return;
                        }
                    }
                }

                if (_spawnDirector != null)
                {
                    bool hasLivingPlayer = ResolvePrimaryLivingPlayerTarget(out Vector3 playerPos);
                    _spawnDirector.StepTimeSlicedAi(dt, playerPos, hasLivingPlayer);
                    _spawnDirector.TickStrandedMonitor(dt, playerPos, hasLivingPlayer, this);
                }

                _sessionResilienceController?.StepHostSimulation(dt);
            }

            TickFixedNetworkSimulation(dt);
        }

        private void StartNextWave()
        {
            Escrow.OnNewWave();
            _powerUpManager?.OnNewWave();
            WaveDirector.BeginNextWave();

            bool blackout = Phase == MatchPhase.BlackoutWave;
            ApplyPowerGridLighting(PowerGridOnline, blackout);

            if (blackout)
                SetBanner($"WAVE {CurrentWave} — BLACKOUT! STALKERS INBOUND", 3.5f);
            else if (CurrentWave % 5 == 0 && CurrentWave >= 10)
                SetBanner($"WAVE {CurrentWave} — SIGNAL HUSK DETECTED", 3.5f);
            else
                SetBanner($"WAVE {CurrentWave}", 2.6f);
        }

        private void TickSpawning(float dt)
        {
            if (WaveDirector.PendingInQueue <= 0) return;

            float interval = Mathf.Max(0.45f, 1.45f - CurrentWave * 0.045f);
            _spawnAccumulator += dt;
            if (_spawnAccumulator < interval) return;
            _spawnAccumulator = 0f;

            if (WaveDirector.TrySpawnNext(out int entityId, out QueuedZombieEntry entry))
                SpawnZombieEntity(entityId, entry);
        }

        private void TickExfilPressure(float dt)
        {
            if (_activeAgents.Count >= 18) return;
            _spawnAccumulator += dt;
            if (_spawnAccumulator < 1.15f) return;
            _spawnAccumulator = 0f;

            int baseHp = WaveDirectorDomain.CalculateZombieBaseHealth(Math.Max(1, CurrentWave));
            ZombieArchetype arch = (_activeAgents.Count % 3 == 0) ? ZombieArchetype.Runner : ZombieArchetype.Shambler;
            float hp = baseHp * Catalog.Zombies[arch].HealthMultiplier;
            int id = 90000 + (++_commandCounter);
            SpawnZombieEntity(id, new QueuedZombieEntry(arch, hp, requeuedEntityId: 0, originalMaxHealth: hp, isRequeued: false));
        }

        private void SpawnZombieEntity(int entityId, QueuedZombieEntry entry)
        {
            Vector3 spawnPos = new Vector3(0f, 0f, 18f);
            Quaternion spawnRot = Quaternion.Euler(0f, 180f, 0f);
            CoopBarricadeWindow barricade = null;

            CoopZombieSpawnPoint selectedPoint = null;
            if (SpawnNodeSelector != null && SpawnNodeSelector.NodeCount > 0)
            {
                int unlockedZonesMask = CoopSpawnNodeSelector.BuildUnlockedZonesMask(_unlockedZones);
                Span<PlayerViewFrustum> frustums = stackalloc PlayerViewFrustum[1];
                int frustumCount = 0;
                if (_localPlayer != null)
                {
                    Transform eyeTr = _localPlayer.ViewCamera != null
                        ? _localPlayer.ViewCamera.transform
                        : _localPlayer.transform;
                    Vector3 pPos = _localPlayer.transform.position;
                    float feetY = _localPlayer.ViewCamera != null
                        ? eyeTr.position.y - 1.55f
                        : pPos.y - 0.90f;
                    Vector3 pFwd = eyeTr.forward;
                    frustums[0] = new PlayerViewFrustum(
                        new Vec3(pPos.x, feetY, pPos.z),
                        new Vec3(pFwd.x, pFwd.y, pFwd.z));
                    frustumCount = 1;
                }

                ReadOnlySpan<PlayerViewFrustum> frustumSpan = frustumCount > 0
                    ? frustums.Slice(0, 1)
                    : ReadOnlySpan<PlayerViewFrustum>.Empty;

                selectedPoint = entry.IsRequeued && _localPlayer != null
                    ? SpawnNodeSelector.SelectNearestValidNodeToPoint(unlockedZonesMask, frustumSpan, _localPlayer.transform.position, out _)
                    : SpawnNodeSelector.SelectValidSpawnPoint(unlockedZonesMask, frustumSpan, out _);
            }

            if (selectedPoint == null && _spawnPoints.Count > 0)
            {
                _eligibleSpawns.Clear();
                for (int i = 0; i < _spawnPoints.Count; i++)
                {
                    if (_spawnPoints[i] != null && _unlockedZones.Contains(_spawnPoints[i].ZoneId))
                        _eligibleSpawns.Add(_spawnPoints[i]);
                }
                if (_eligibleSpawns.Count == 0)
                    _eligibleSpawns.Add(_spawnPoints[0]);

                selectedPoint = _eligibleSpawns[_spawnRoundRobin % _eligibleSpawns.Count];
                _spawnRoundRobin++;
            }

            if (selectedPoint != null)
            {
                spawnPos = selectedPoint.transform.position;
                spawnRot = selectedPoint.transform.rotation;
                barricade = selectedPoint.Barricade;
            }

            GameObject prefab = _themeCatalog != null ? _themeCatalog.GetZombiePrefab(entry.Archetype) : null;
            GameObject zGo = prefab != null
                ? Instantiate(prefab, spawnPos, spawnRot)
                : new GameObject($"Zombie_{entry.Archetype}_{entityId}");

            zGo.transform.SetPositionAndRotation(spawnPos, spawnRot);

            CoopZombieAgent agent = zGo.GetComponent<CoopZombieAgent>();
            if (agent == null) agent = zGo.AddComponent<CoopZombieAgent>();

            ZombieArchetypeSpec spec = Catalog.Zombies[entry.Archetype];
            Transform playerTr = _localPlayer != null ? _localPlayer.transform : transform;
            float maxHp = entry.OriginalMaxHealth > 0f ? entry.OriginalMaxHealth : entry.InitialHealth;
            agent.Initialize(entityId, entry.Archetype, maxHp, spec, this, barricade, playerTr, _themeCatalog, entry.InitialHealth);
            if (entry.IsRequeued && (entry.PreservedDismemberMask != 0 || entry.PreservedIsCrawler || entry.PreservedBossNodulesBroken > 0))
                agent.RestorePreservedDismemberState(entry.PreservedDismemberMask, entry.PreservedIsCrawler, entry.PreservedBossNodulesBroken);

            _activeAgents.Add(agent);
            _spawnDirector?.RegisterAgent(agent);
        }

        public void RequeueZombie(CoopZombieAgent agent)
        {
            if (agent == null || agent.IsDead) return;

            bool requeued = WaveDirector.RequeueStrandedZombie(
                agent.EntityId,
                agent.Archetype,
                agent.CurrentHealth,
                agent.DismemberMask,
                agent.IsCrawler,
                agent.BossNodulesBroken);

            if (!requeued)
            {
                // Exfil siege entities use synthetic IDs outside WaveDirector: warp them cleanly if needed rather than deleting.
                if (Phase == MatchPhase.ExfilSiege && SpawnNodeSelector != null && SpawnNodeSelector.NodeCount > 0 && _localPlayer != null)
                {
                    int unlockedZonesMask = CoopSpawnNodeSelector.BuildUnlockedZonesMask(_unlockedZones);
                    Transform eyeTr = _localPlayer.ViewCamera != null ? _localPlayer.ViewCamera.transform : _localPlayer.transform;
                    Vector3 pPos = _localPlayer.transform.position;
                    float feetY = _localPlayer.ViewCamera != null ? eyeTr.position.y - 1.55f : pPos.y - 0.90f;
                    Span<PlayerViewFrustum> frustums = stackalloc PlayerViewFrustum[1];
                    frustums[0] = new PlayerViewFrustum(new Vec3(pPos.x, feetY, pPos.z), new Vec3(eyeTr.forward.x, eyeTr.forward.y, eyeTr.forward.z));
                    CoopZombieSpawnPoint node = SpawnNodeSelector.SelectNearestValidNodeToPoint(unlockedZonesMask, frustums, pPos, out _);
                    if (node != null)
                        agent.transform.SetPositionAndRotation(node.transform.position, node.transform.rotation);
                }
                return;
            }

            _activeAgents.Remove(agent);
            _spawnDirector?.UnregisterAgent(agent);
            agent.NotifyDespawning();
            Destroy(agent.gameObject);
        }

        public bool TryAcquireZombieAttackToken(int playerSlot, float currentTime)
        {
            return AttackTokenArbitrator == null || AttackTokenArbitrator.TryAcquireAttackToken(playerSlot, currentTime);
        }

        public int GetLocalNoiseDecoyCharges()
        {
            if (Escrow == null) return 0;
            return Escrow.GetPlayer(LocalPlayerId).NoiseDecoyCharges;
        }

        public bool TryCraftNoiseDecoy(CoopPlayerController player)
        {
            if (Escrow == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.CraftNoiseDecoy);
                return false;
            }

            var tx = Escrow.CraftNoiseDecoy(NextCommandId(), LocalPlayerId);
            if (!tx.Succeeded)
            {
                if (tx.Status == TransactionStatus.AlreadyOwned)
                    ShowRewardToast($"NOISE DECOY FULL ({BalanceCatalog.NoiseDecoyMaxCharges}/{BalanceCatalog.NoiseDecoyMaxCharges})");
                else if (tx.Status == TransactionStatus.InsufficientFunds)
                    ShowRewardToast($"NEED {BalanceCatalog.NoiseDecoySalvageCost} SALVAGE");
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            Vector3 cuePos = player != null ? player.transform.position : GetLocalAudioCueOrigin();
            PlayStationPurchaseCue(cuePos);
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            ShowRewardToast($"NOISE DECOY CRAFTED ({ledger.NoiseDecoyCharges}/{BalanceCatalog.NoiseDecoyMaxCharges})");
            return true;
        }

        public bool TryThrowNoiseDecoy(
            CoopPlayerController player,
            Vector3 origin,
            Vector3 direction,
            out CoopNoiseDecoyThrowable spawned)
        {
            spawned = null;
            if (Escrow == null)
                return false;

            if (IsRemoteCoopClient)
            {
                if (Escrow.GetPlayer(LocalPlayerId).NoiseDecoyCharges <= 0)
                    return false;
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.ConsumeNoiseDecoy);
                return false;
            }

            if (Escrow.TryConsumeNoiseDecoy(NextCommandId(), LocalPlayerId) != TransactionStatus.Committed)
                return false;

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();

            Vector3 launchVelocity = direction.sqrMagnitude > 2.0f
                ? direction
                : (direction.sqrMagnitude > 0.0001f ? direction.normalized * 14f + Vector3.up * 3.5f : Vector3.zero);

            spawned = AcquirePooledDecoy();
            spawned.Launch(
                origin,
                launchVelocity,
                this,
                _themeCatalog,
                ResolvePriorityAudio(),
                _noiseBridge,
                _spawnDirector,
                (ulong)LocalPlayerId.Slot,
                player,
                ResolveVfxPool(player));
            return true;
        }

        private CoopNoiseDecoyThrowable AcquirePooledDecoy()
        {
            for (int i = 0; i < _decoyPool.Length; i++)
            {
                int idx = (_decoyPoolCursor + i) % _decoyPool.Length;
                CoopNoiseDecoyThrowable slot = _decoyPool[idx];
                if (slot != null && !slot.gameObject.activeSelf)
                {
                    _decoyPoolCursor = (idx + 1) % _decoyPool.Length;
                    return slot;
                }
            }

            for (int i = 0; i < _decoyPool.Length; i++)
            {
                if (_decoyPool[i] == null)
                {
                    var decoyGo = new GameObject($"NoiseDecoy_Pooled_{i}");
                    _decoyPool[i] = decoyGo.AddComponent<CoopNoiseDecoyThrowable>();
                    _decoyPoolCursor = (i + 1) % _decoyPool.Length;
                    return _decoyPool[i];
                }
            }

            CoopNoiseDecoyThrowable recycled = _decoyPool[_decoyPoolCursor];
            recycled.ForceCancelAndRecycle();
            _decoyPoolCursor = (_decoyPoolCursor + 1) % _decoyPool.Length;
            return recycled;
        }

        private CoopVfxPoolManager ResolveVfxPool(CoopPlayerController player)
        {
            if (_vfxPool != null)
                return _vfxPool;

            if (player != null)
                _vfxPool = player.GetComponent<CoopVfxPoolManager>();
            if (_vfxPool == null && _localPlayer != null)
                _vfxPool = _localPlayer.GetComponent<CoopVfxPoolManager>();
            if (_vfxPool == null)
                _vfxPool = FindAnyObjectByType<CoopVfxPoolManager>();
            return _vfxPool;
        }

        public CoopZombieAgent FindActiveAgentByEntityId(int entityId)
        {
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                CoopZombieAgent candidate = _activeAgents[i];
                if (candidate != null && candidate.EntityId == entityId)
                    return candidate;
            }
            return null;
        }

        public void NotifyZombieHit(CoopPlayerController attacker, HitFeedbackTier hitTier = HitFeedbackTier.Body)
        {
            NotifyZombieHitForSlot(attacker, hitTier, attackerSlot: -1);
        }

        public int NotifyZombieHitForSlot(CoopPlayerController attacker, HitFeedbackTier hitTier, int attackerSlot)
        {
            if (IsRemoteCoopClient || Escrow == null)
                return 0;

            MatchPlayerId targetPlayerId = ResolveTargetPlayerId(attackerSlot);
            var tx = Escrow.AwardCombatAction(NextHostCommandId(), targetPlayerId, CombatRewardType.Hit, doubleSignalActive: IsDoubleSignalActive);
            if (tx.Succeeded)
            {
                _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
                if (tx.SignalPointsDelta > 0 && targetPlayerId.Slot == LocalPlayerId.Slot)
                    SpAwarded?.Invoke(tx.SignalPointsDelta, hitTier);
            }
            return tx.Succeeded ? tx.SignalPointsDelta : 0;
        }

        public void NotifyDismembermentFeedback(Vector3 worldPos, bool isHeadPop, bool isCrawlerConversion)
        {
            NotifyDismembermentFeedback(worldPos, isHeadPop, isCrawlerConversion, Vector3.forward);
        }

        public void NotifyDismembermentFeedback(Vector3 worldPos, bool isHeadPop, bool isCrawlerConversion, Vector3 shotDirection)
        {
            ResolveVfxPool(_localPlayer)?.SpawnDismembermentBloodFountain(worldPos, shotDirection, isHeadPop);

            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio == null || audio.Catalog == null)
                return;

            if (isHeadPop)
            {
                AudioClip[] headClips = audio.Catalog.HitKillClips != null && audio.Catalog.HitKillClips.Length > 0
                    ? audio.Catalog.HitKillClips
                    : audio.Catalog.ZombieDeathClips;
                audio.PlayZombieAudio(headClips, worldPos, AudioPriorityTier.CombatFeedback);
            }
            else if (isCrawlerConversion)
            {
                AudioClip[] crawlClips = audio.Catalog.ZombieCrawlClips != null && audio.Catalog.ZombieCrawlClips.Length > 0
                    ? audio.Catalog.ZombieCrawlClips
                    : audio.Catalog.ZombieHurtClips;
                audio.PlayZombieAudio(crawlClips, worldPos, AudioPriorityTier.CombatFeedback);
            }
            else
            {
                audio.PlayZombieAudio(audio.Catalog.ZombieHurtClips, worldPos, AudioPriorityTier.CombatFeedback);
            }
        }

        public void NotifyZombieKilled(CoopZombieAgent agent, bool isHeadshot, bool isMelee, CoopPlayerController attacker)
        {
            NotifyZombieKilledForSlot(agent, isHeadshot, isMelee, attacker, attackerSlot: -1);
        }

        public int NotifyZombieKilledForSlot(CoopZombieAgent agent, bool isHeadshot, bool isMelee, CoopPlayerController attacker, int attackerSlot)
        {
            if (agent == null) return 0;

            _activeAgents.Remove(agent);
            _spawnDirector?.UnregisterAgent(agent);

            if (IsRemoteCoopClient || Escrow == null)
                return 0;

            MatchPlayerId targetPlayerId = ResolveTargetPlayerId(attackerSlot);
            bool isLocalShooter = targetPlayerId.Slot == LocalPlayerId.Slot;

            bool headPopped = agent != null && agent.WasHeadPopped;
            CombatRewardType rewardType = isMelee
                ? CombatRewardType.MeleeKill
                : ((isHeadshot || headPopped) ? CombatRewardType.HeadshotKill : CombatRewardType.BodyKill);

            var tx = Escrow.AwardCombatAction(NextHostCommandId(), targetPlayerId, rewardType, doubleSignalActive: IsDoubleSignalActive);
            if (tx.Succeeded && tx.SignalPointsDelta > 0 && isLocalShooter)
                SpAwarded?.Invoke(tx.SignalPointsDelta, HitFeedbackTier.KillOrDismember);

            string killWeaponId = ResolveKillWeaponIdForSlot(targetPlayerId.Slot, attacker, isMelee);
            _sessionResilienceController?.RecordAuthoritativeKill(
                targetPlayerId.Slot,
                killWeaponId,
                isHeadshot || headPopped,
                isMelee);

            ZombieArchetypeSpec spec = Catalog.Zombies[agent.Archetype];
            int salvageDrop = 0;

            float waveSalvageChance = BalanceCatalog.ComputeWaveSalvageDropChance(spec, CurrentWave);
            if (NextUnitFloat() <= waveSalvageChance)
            {
                salvageDrop = BalanceCatalog.ComputeWaveSalvageDropAmount(spec, CurrentWave);
                Escrow.GrantSalvage(NextHostCommandId(), targetPlayerId, salvageDrop);
            }

            if (isLocalShooter)
            {
                string tag = isMelee
                    ? "MELEE KILL"
                    : (headPopped ? "HEAD-POP" : (isHeadshot ? "HEADSHOT" : "KILL"));
                ShowRewardToast(salvageDrop > 0
                    ? $"{tag}  +{tx.SignalPointsDelta} SP  +{salvageDrop} Salvage"
                    : $"{tag}  +{tx.SignalPointsDelta} SP");
            }

            if (Phase != MatchPhase.ExfilSiege)
                _powerUpManager?.TryRollAndSpawnFromKill(agent, CurrentWave, out _);

            if (Phase != MatchPhase.ExfilSiege && WaveDirector.RegisterZombieKilled(agent.EntityId, out WaveClearReward? reward))
            {
                if (reward.HasValue)
                {
                    if (reward.Value.GrantMaxAmmo)
                    {
                        if (_localPlayer != null)
                        {
                            _localPlayer.Loadout.GrantMaxAmmo();
                            _localPlayer.OnMaxAmmoGranted();
                        }
                        Escrow.RefillLivingSquadEquipmentForMaxAmmo();
                    }
                    if (reward.Value.BonusSalvagePerPlayer > 0)
                    {
                        for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                        {
                            var pid = new MatchPlayerId(slot);
                            if (Escrow.HasPlayer(pid))
                                Escrow.GrantSalvage(NextHostCommandId(), pid, reward.Value.BonusSalvagePerPlayer);
                        }
                    }

                    ApplyPowerGridLighting(PowerGridOnline, blackout: false);
                    IntermissionRemainingSeconds = 7.0f;
                    int respawnedCount = RespawnSpectatorsOnIntermission();
                    _sessionResilienceController?.RecordAuthoritativeWaveCleared(reward.Value.ClearedWave);
                    SetBanner(reward.Value.GrantMaxAmmo
                        ? $"WAVE {reward.Value.ClearedWave} CLEARED — MAX AMMO + {reward.Value.BonusSalvagePerPlayer} SALVAGE!"
                        : (respawnedCount > 0
                            ? $"WAVE {reward.Value.ClearedWave} CLEARED — SQUAD RESPAWNED! INTERMISSION [G TO SKIP]"
                            : $"WAVE {reward.Value.ClearedWave} CLEARED — INTERMISSION [G TO SKIP]"), 4.0f);
                }
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();

            // Drop +25 AP Armor Plate pickup (100% ArmoredRiot / SignalHusk, 15% specials)
            if (agent != null)
            {
                float armorDropChance = (agent.Archetype == ZombieArchetype.ArmoredRiot || agent.Archetype == ZombieArchetype.SignalHusk)
                    ? 1.0f
                    : (agent.Archetype == ZombieArchetype.Shambler ? 0.0f : 0.15f);
                if (armorDropChance > 0f && NextUnitFloat() <= armorDropChance)
                    SpawnArmorPlateDrop(agent.transform.position);
            }

            return tx.Succeeded ? tx.SignalPointsDelta : 0;
        }

        private MatchPlayerId ResolveTargetPlayerId(int attackerSlot)
        {
            if (attackerSlot >= 1 && attackerSlot <= CoopSnapshotCodec.MaxPlayers && Escrow != null)
            {
                var candidate = new MatchPlayerId(attackerSlot);
                if (Escrow.HasPlayer(candidate))
                    return candidate;
            }
            return LocalPlayerId;
        }

        private string ResolveKillWeaponIdForSlot(int slot, CoopPlayerController attacker, bool isMelee)
        {
            if (isMelee)
                return CoopSessionResilienceConstants.MeleeWeaponMasteryId;

            if (attacker != null && attacker.Loadout != null && attacker.Loadout.ActiveSlot != null)
                return attacker.Loadout.ActiveSlot.Spec.Id.Value;

            CoopWeaponLoadout loadout = GetAuthoritativeLoadoutForSlot(slot);
            if (loadout != null && loadout.ActiveSlot != null)
                return loadout.ActiveSlot.Spec.Id.Value;

            return CoopWeaponLoadout.StarterWeaponId.Value;
        }

        public void NotifyPlayerDamaged(int amount, Vector3 sourcePos)
        {
            NotifyPlayerDamaged(amount, sourcePos, ZombieArchetype.Shambler);
        }

        public void NotifyPlayerDamaged(int amount, Vector3 sourcePos, ZombieArchetype attackerArchetype)
        {
            NotifyPlayerDamaged(amount, sourcePos, attackerArchetype, 0f);
        }

        public void NotifyPlayerDamaged(int amount, Vector3 sourcePos, ZombieArchetype attackerArchetype, float knockbackSpeedMps)
        {
            if (_localPlayer == null) return;
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            if (ledger.IsDowned || ledger.IsDead) return;

            bool enteredDowned = false;
            float armorAbsorbed = 0f;
            float healthLost = 0f;
            bool isArmorBreak = false;
            if (_localPlayer.HealthController != null)
            {
                ZombieHitResolution res = _localPlayer.HealthController.ApplyZombieHit(amount, attackerArchetype, Catalog);
                if (res.IgnoredByInvulnerability)
                    return;
                enteredDowned = res.EnteredDowned;
                armorAbsorbed = res.ArmorAbsorbed;
                healthLost = res.HealthDamage;
                isArmorBreak = res.ArmorBroke;
            }
            else
            {
                float armorBeforeHit = _localPlayer.CurrentArmor;
                int hpDamage = amount;
                if (armorBeforeHit > 0f && amount > 0)
                {
                    armorAbsorbed = Mathf.Min(armorBeforeHit, amount * 0.5f);
                    float remainingArmor = Mathf.Max(0f, armorBeforeHit - armorAbsorbed);
                    _localPlayer.SetArmor(remainingArmor);
                    isArmorBreak = remainingArmor <= 0f;
                    hpDamage = Mathf.Max(1, Mathf.RoundToInt(amount - armorAbsorbed));
                }
                healthLost = hpDamage;
                enteredDowned = _localPlayer.ApplyDamage(hpDamage);
            }

            float maxHp = Mathf.Max(1f, _localPlayer.MaxHealth);
            float remainingHpRatio = Mathf.Clamp01(_localPlayer.CurrentHealth / maxHp);
            _localPlayer.NotifyDamageFeedbackReceived(
                sourcePos,
                amount,
                armorAbsorbed,
                healthLost,
                remainingHpRatio,
                isArmorBreak,
                hasValidAttackerPosition: true);

            if (enteredDowned)
            {
                _localPlayer.DamageFeedbackBridge?.ResetFeedbackState();
                _localPlayer.ClearBleed();
                HandleLocalPlayerEnteredDowned();

                CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                if (audio != null && audio.Catalog != null)
                    audio.PlayThreatCue(audio.Catalog.TeammateDownedClips, _localPlayer.transform.position);
            }
            else if (knockbackSpeedMps > 0.01f)
            {
                Vector3 pushDir = _localPlayer.transform.position - sourcePos;
                pushDir.y = 0f;
                if (pushDir.sqrMagnitude > 0.0001f)
                    _localPlayer.ApplyExternalKnockback(pushDir.normalized * knockbackSpeedMps);
            }
        }

        private void HandleLocalPlayerEnteredDowned()
        {
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            if (_reviveNetworkController != null && !IsRemoteCoopClient)
            {
                _reviveNetworkController.NotifySlotEnteredDowned(LocalPlayerId.Slot);
                if (_reviveNetworkController.IsSquadWipe || (IsSoloMatch && ledger.SelfReviveCharges <= 0))
                {
                    HandleSquadWipeTransition("SQUAD WIPE — NO SELF-REVIVES REMAINING");
                    return;
                }
            }
            else if (IsSoloMatch && ledger.SelfReviveCharges <= 0)
            {
                Escrow.EnterDownedState(LocalPlayerId);
                Escrow.TickDownedState(LocalPlayerId, BalanceCatalog.DownedBleedoutSeconds + 1f);
                HandleSquadWipeTransition("SQUAD WIPE — NO SELF-REVIVES REMAINING");
                return;
            }
            else
            {
                Escrow.EnterDownedState(LocalPlayerId);
            }

            if (IsSoloMatch)
                DisperseNearbyZombiesForSelfRevive();

            SetBanner(IsSoloMatch
                ? $"YOU ARE DOWNED! HOLD [E] FOR SELF-REVIVE ({ledger.SelfReviveCharges} LEFT)"
                : "YOU ARE DOWNED! HOLD ON — AWAITING TEAMMATE REVIVE", 5.0f);
        }

        public int RespawnSpectatorsOnIntermission()
        {
            if (IsRemoteCoopClient)
                return 0;

            bool localWasDead = Escrow != null && Escrow.HasPlayer(LocalPlayerId) && Escrow.GetPlayer(LocalPlayerId).IsDead;
            int count = _reviveNetworkController != null
                ? _reviveNetworkController.RespawnSpectatorsOnIntermission(CurrentWave)
                : (Escrow != null ? Escrow.RespawnDeadSpectatorsOnIntermission() : 0);

            if (count > 0 && localWasDead && Escrow != null && !Escrow.GetPlayer(LocalPlayerId).IsDead)
                ApplyLocalPlayerIntermissionRespawn(CurrentWave);

            return count;
        }

        internal void NotifyReviveRewardAwarded(int rewardSp)
        {
            if (rewardSp <= 0)
                return;

            SpAwarded?.Invoke(rewardSp, HitFeedbackTier.None);
            ShowRewardToast($"TEAMMATE REVIVED  +{rewardSp} SP");
            ResolvePriorityAudio()?.PlayReviveComplete(GetLocalAudioCueOrigin());
        }

        private void ApplyLocalPlayerIntermissionRespawn(int waveNumber)
        {
            _spectatorCamera?.Deactivate();
            if (_localPlayer != null)
                _localPlayer.ExitSpectatorAndRespawn(ResolveActiveZoneRespawnPoint());
            SetBanner($"WAVE {waveNumber} INTERMISSION — BACK IN ACTION!", 3.5f);
        }

        private Vector3 ResolveActiveZoneRespawnPoint()
        {
            if (_hasInteriorReferencePoint)
                return _interiorReferencePoint;

            for (int i = 0; i < _spawnPoints.Count; i++)
            {
                CoopZombieSpawnPoint sp = _spawnPoints[i];
                if (sp != null)
                    return sp.transform.position;
            }

            return _localPlayer != null ? _localPlayer.transform.position : Vector3.zero;
        }

        private void EnsureLocalSpectatorCameraActive()
        {
            if (_spectatorCamera == null || _spectatorCamera.IsActive)
                return;

            Camera cam = _localPlayer != null ? _localPlayer.ViewCamera : Camera.main;
            if (cam == null)
                return;

            Vector3 fallbackAnchor = _localPlayer != null ? _localPlayer.transform.position : transform.position;
            _spectatorCamera.Activate(
                cam,
                LocalPlayerId.Slot,
                _reviveNetworkController,
                _remotePlayerManager,
                fallbackAnchor);
            SetBanner("BLEEDOUT — SPECTATING SQUAD (RESPAWN NEXT INTERMISSION)", 4.5f);
        }

        private bool ResolvePrimaryLivingPlayerTarget(out Vector3 position)
        {
            if (_localPlayer != null && Escrow != null && Escrow.HasPlayer(LocalPlayerId))
            {
                PlayerMatchLedger localLedger = Escrow.GetPlayer(LocalPlayerId);
                if (!localLedger.IsDowned && !localLedger.IsDead)
                {
                    position = _localPlayer.transform.position;
                    return true;
                }
            }

            if (_remotePlayerManager != null && Escrow != null)
            {
                for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
                {
                    if (slot == LocalPlayerId.Slot)
                        continue;
                    var pid = new MatchPlayerId(slot);
                    if (Escrow.HasPlayer(pid))
                    {
                        PlayerMatchLedger remoteLedger = Escrow.GetPlayer(pid);
                        if (!remoteLedger.IsDowned && !remoteLedger.IsDead &&
                            _remotePlayerManager.TryGetPresenter(slot, out CoopRemotePlayerPresenter presenter) &&
                            presenter != null)
                        {
                            position = presenter.transform.position;
                            return true;
                        }
                    }
                }
            }

            position = _localPlayer != null ? _localPlayer.transform.position : Vector3.zero;
            return false;
        }

        private void DisperseNearbyZombiesForSelfRevive()
        {
            if (_localPlayer == null)
                return;

            Vector3 pPos = _localPlayer.transform.position;
            float radius = BalanceCatalog.SoloSelfReviveDisperseRadiusMeters;
            float radiusSq = radius * radius;
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                CoopZombieAgent z = _activeAgents[i];
                if (z == null || z.IsDead)
                    continue;
                Vector3 delta = z.transform.position - pPos;
                delta.y = 0f;
                if (delta.sqrMagnitude <= radiusSq)
                {
                    Vector3 pushDir = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector3.forward;
                    z.ApplyShoveStagger(BalanceCatalog.SoloSelfReviveDisperseDurationSeconds, pushDir, pushDistanceMeters: 2.0f);
                }
            }
        }

        public void NotifyPlayerAuditoryEvent(Vector3 position, float radiusMeters, float intensity, bool isReload)
        {
            _spawnDirector?.BroadcastAuditoryEvent(position, radiusMeters, intensity, isReload);
        }

        public void SetThreatSubtitle(string text, float duration)
        {
            ThreatSubtitleMessage = text ?? string.Empty;
            ThreatSubtitleTimer = duration;
        }

        public void EmitDirectionalThreatSubtitle(string baseTag, Vector3 sourcePos)
        {
            if (string.IsNullOrEmpty(baseTag))
                return;

            string msg = baseTag;
            if (_localPlayer != null)
            {
                Vector3 toSource = sourcePos - _localPlayer.transform.position;
                toSource.y = 0f;
                if (toSource.sqrMagnitude > 0.01f)
                {
                    float rightDot = Vector3.Dot(_localPlayer.transform.right, toSource.normalized);
                    if (string.Equals(baseTag, "HOWLER SCREAM", StringComparison.Ordinal))
                    {
                        msg = rightDot > 0.30f ? "[HOWLER SCREAM -> RIGHT]"
                            : (rightDot < -0.30f ? "[HOWLER SCREAM <- LEFT]" : "[HOWLER SCREAM ^ AHEAD]");
                    }
                    else if (string.Equals(baseTag, "[SIGNAL HUSK CHARGE]", StringComparison.Ordinal))
                    {
                        msg = rightDot > 0.30f ? "[SIGNAL HUSK CHARGE -> RIGHT]"
                            : (rightDot < -0.30f ? "[SIGNAL HUSK CHARGE <- LEFT]" : "[SIGNAL HUSK CHARGE]");
                    }
                }
            }

            SetThreatSubtitle(msg, 1.5f);
        }

        public void NotifyBarricadeTorn(Vector3 pos)
        {
            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null)
                audio.PlayZombieAudio(audio.Catalog.ZombieBarricadeTearClips, pos);
        }

        public bool TrySelfRevive()
        {
            if (Escrow == null) return false;
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            if (!ledger.IsDowned || ledger.IsDead) return false;

            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    IsSoloMatch ? CoopEconomyActionType.ConsumeSoloSelfRevive : CoopEconomyActionType.ReviveTeammate,
                    LocalPlayerId.Slot);
                return false;
            }

            TransactionStatus status = IsSoloMatch
                ? Escrow.TryConsumeSoloSelfRevive(NextCommandId(), LocalPlayerId)
                : Escrow.RevivePlayer(NextCommandId(), LocalPlayerId, LocalPlayerId).Status;
            if (status != TransactionStatus.Committed)
                return false;

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            if (_localPlayer != null)
                _localPlayer.RestoreAfterRevive();
            SetBanner("BACK IN ACTION!", 2.0f);
            return true;
        }

        public bool TryCompleteTeammateRevive(int targetPlayerSlot)
        {
            if (targetPlayerSlot < 1 || targetPlayerSlot > 4 || targetPlayerSlot == LocalPlayerId.Slot)
                return false;

            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.ReviveTeammate, targetPlayerSlot);
                return false;
            }

            var targetId = new MatchPlayerId(targetPlayerSlot);
            TransactionResult tx;
            try
            {
                tx = Escrow.RevivePlayer(NextCommandId(), LocalPlayerId, targetId);
            }
            catch
            {
                tx = Escrow.AwardCombatAction(NextCommandId(), LocalPlayerId, CombatRewardType.ReviveTeammate, doubleSignalActive: IsDoubleSignalActive);
            }

            if (!tx.Succeeded)
            {
                tx = Escrow.AwardCombatAction(NextCommandId(), LocalPlayerId, CombatRewardType.ReviveTeammate, doubleSignalActive: IsDoubleSignalActive);
                if (!tx.Succeeded)
                    return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            if (tx.SignalPointsDelta > 0)
            {
                SpAwarded?.Invoke(tx.SignalPointsDelta, HitFeedbackTier.None);
                ShowRewardToast($"TEAMMATE REVIVED  +{tx.SignalPointsDelta} SP");
            }
            ResolvePriorityAudio()?.PlayReviveComplete(GetLocalAudioCueOrigin());
            return true;
        }

        public int GetBarricadePlanks(SocketId socketId) => Escrow.GetBarricadePlanks(socketId);

        public void DamageBarricade(SocketId socketId)
        {
            if (Escrow == null)
                return;
            if (Escrow.DamageBarricade(socketId))
                PublishStationNetworkState(force: true);
        }

        public bool TryRepairBarricade(SocketId socketId)
        {
            if (Escrow == null) return false;
            if (IsRemoteCoopClient)
            {
                int targetId = CoopEconomyTargetId.FromSocketId(socketId);
                _barricadeSocketByTargetId[targetId] = socketId;
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.RepairBarricade, targetId);
                return false;
            }

            var tx = Escrow.RepairBarricade(NextCommandId(), LocalPlayerId, socketId, IsDoubleSignalActive);
            if (!tx.Succeeded) return false;
            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            PublishStationNetworkState(force: true);
            if (tx.SignalPointsDelta > 0)
            {
                ShowRewardToast($"+{tx.SignalPointsDelta} SP (REPAIR)");
                SpAwarded?.Invoke(tx.SignalPointsDelta, HitFeedbackTier.None);
            }

            bool hasRegisteredWindow = _barricades.TryGetValue(socketId, out CoopBarricadeWindow win) && win != null;
            if (!hasRegisteredWindow)
            {
                CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                if (audio != null && audio.Catalog != null)
                    audio.PlayStationCue(audio.Catalog.BarricadeRepairClips, GetLocalAudioCueOrigin());
            }
            return true;
        }

        public bool TryUnlockZoneDoor(ZoneId zoneId, string displayName, int costSp)
        {
            if (Escrow == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.UnlockZoneDoor,
                    CoopEconomyTargetId.FromZoneId(zoneId),
                    costSp);
                return false;
            }

            var tx = Escrow.UnlockZoneDoor(NextCommandId(), LocalPlayerId, zoneId, costSp);
            if (!tx.Succeeded)
            {
                ShowInsufficientFundsToast(tx.Status, costSp);
                return false;
            }

            _unlockedZones.Add(zoneId);
            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            PublishStationNetworkState(force: true);
            SetBanner($"{displayName.ToUpperInvariant()} UNLOCKED", 2.5f);

            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null)
                audio.PlayStationCue(audio.Catalog.DoorUnlockClips, GetLocalAudioCueOrigin());
            return true;
        }

        public bool TryActivatePower()
        {
            if (Escrow == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.ActivatePowerGrid,
                    0,
                    BalanceCatalog.GeneratorActivationCostSp);
                return false;
            }

            var tx = Escrow.ActivatePowerGrid(NextCommandId(), LocalPlayerId);
            if (!tx.Succeeded)
            {
                ShowInsufficientFundsToast(tx.Status, BalanceCatalog.GeneratorActivationCostSp);
                return false;
            }

            _lastReplicatedPowerGridOnline = true;
            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            ApplyPowerGridLighting(online: true, blackout: Phase == MatchPhase.BlackoutWave);
            PowerGridChanged?.Invoke(true);
            PublishStationNetworkState(force: true);
            SetBanner("POWER GRID ONLINE — PERKS & OVERCLOCK ENABLED", 3.5f);

            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null)
                audio.PlayStationCue(audio.Catalog.PowerGridOnlineClips, GetLocalAudioCueOrigin());
            return true;
        }

        public bool HasPerk(PerkType perk) => Escrow.GetPlayer(LocalPlayerId).HasPerk(perk);

        public bool TryBuyPerk(PerkType perk)
        {
            if (Escrow == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.PurchasePerk, (int)perk);
                return false;
            }

            var tx = Escrow.PurchasePerk(NextCommandId(), LocalPlayerId, perk);
            if (!tx.Succeeded)
            {
                if (Catalog.Perks.TryGetValue(perk, out PerkSpec spec))
                    ShowInsufficientFundsToast(tx.Status, spec.CostSp);
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            if (_localPlayer != null)
            {
                _localPlayer.RefreshPerkStats();
                _localPlayer.BeginPerkDrinkPresentation(perk);
            }
            PublishStationNetworkState(force: true);

            PlayStationPurchaseCue(GetLocalAudioCueOrigin());
            ShowRewardToast($"PERK EQUIPPED: {Catalog.Perks[perk].DisplayName}");
            return true;
        }

        public bool TryBuyWallWeapon(CoopPlayerController player, WeaponId weaponId)
        {
            if (player == null || !Catalog.Weapons.TryGetValue(weaponId, out WeaponSpec spec))
                return false;

            int slotIdx = player.Loadout.FindSlotIndex(weaponId);
            bool owned = slotIdx >= 0;
            OverclockTier tier = owned ? player.Loadout.GetSlot(slotIdx).OverclockTier : OverclockTier.Tier0;
            int cost = owned
                ? BalanceCatalog.GetOverclockWallAmmoCostSp(tier, spec.WallBuyCostSp)
                : spec.WallBuyCostSp;

            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.BuyWallWeapon,
                    CoopWeaponIndexMap.ToByte(weaponId),
                    cost);
                return false;
            }

            var tx = Escrow.SpendSignalPoints(NextCommandId(), LocalPlayerId, cost);
            if (!tx.Succeeded)
            {
                ShowInsufficientFundsToast(tx.Status, cost);
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            player.Loadout.EquipOrBuyWeapon(spec, out _);
            player.OnWeaponAcquiredFromStation();
            PublishStationNetworkState(force: true);
            PlayStationPurchaseCue(player.transform.position);
            ShowRewardToast(owned ? $"AMMO REFILLED: {spec.DisplayName}" : $"EQUIPPED: {spec.DisplayName}");
            return true;
        }

        public bool TryRollSupplyBox(CoopPlayerController player)
        {
            if (player == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.RollSupplyBox, 0, 1);
                return false;
            }

            SupplyBoxRollResult roll = SupplyBox.TryRollBox(NextCommandId(), LocalPlayerId, player.Loadout);
            if (!roll.Succeeded)
            {
                ShowInsufficientFundsToast(roll.Status, BalanceCatalog.SupplyBoxCostSp);
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            player.OnWeaponAcquiredFromStation();
            PublishStationNetworkState(force: true);
            PlayStationPurchaseCue(player.transform.position);
            SetBanner($"MYSTERY BOX: {roll.AwardedWeapon.DisplayName.ToUpperInvariant()}", 2.5f);
            return true;
        }

        public SupplyBoxBeginRollResult TryBeginSupplyBoxRoll(CoopPlayerController player, CoopSupplyBoxInteractable box)
        {
            if (player == null || SupplyBox == null)
                return new SupplyBoxBeginRollResult(TransactionStatus.InvalidState, false, null, 0, 0);

            int unlockedAnchorCount = box != null && box.Anchors != null && box.Anchors.Length > 0
                ? GetUnlockedSupplyBoxAnchorIndices(box.Anchors, _unlockedAnchorIndicesBuffer)
                : 1;

            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.RollSupplyBox, 1, unlockedAnchorCount);
                return new SupplyBoxBeginRollResult(TransactionStatus.InvalidState, false, null, 0, 0);
            }

            SupplyBoxBeginRollResult res = SupplyBox.TryBeginRoll(
                NextCommandId(),
                LocalPlayerId,
                player.Loadout,
                unlockedAnchorCount,
                NextHostCommandId());

            if (!res.Succeeded)
            {
                ShowInsufficientFundsToast(res.Status, BalanceCatalog.SupplyBoxCostSp);
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return res;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            PublishStationNetworkState(force: true);
            if (res.TriggeredRelocation)
                SetBanner("MYSTERY BOX RELOCATING! 950 SP REFUNDED", 3.0f);

            return res;
        }

        public bool TryClaimSupplyBoxWeapon(CoopPlayerController player, CoopSupplyBoxInteractable box)
        {
            if (player == null || SupplyBox == null)
                return false;

            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.ClaimSupplyBox);
                return false;
            }

            if (!SupplyBox.TryClaim(LocalPlayerId, player.Loadout, out WeaponSpec claimed))
                return false;

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            player.OnWeaponAcquiredFromStation();
            PublishStationNetworkState(force: true);
            SetBanner($"MYSTERY BOX: {claimed.DisplayName.ToUpperInvariant()}", 2.5f);
            return true;
        }

        public CoopQuestWeaponDropPickup SpawnQuestArcDisruptorDrop(Vector3 worldPos)
        {
            if (IsRemoteCoopClient || _questArcDropSpawned)
                return _questArcDropPickup;

            _questArcDropSpawned = true;
            if (_questArcDropPickup == null)
            {
                var go = new GameObject("CoopQuest_ArcDisruptorDrop");
                _questArcDropPickup = go.AddComponent<CoopQuestWeaponDropPickup>();
            }

            _questArcDropPickup.InitializeDrop(worldPos, _themeCatalog);
            return _questArcDropPickup;
        }

        public bool TryClaimQuestArcDisruptor(CoopPlayerController player, CoopQuestWeaponDropPickup pickup)
        {
            if (player == null || SupplyBox == null)
                return false;

            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.ClaimQuestWonderWeapon);
                return false;
            }

            if (pickup != null && pickup.IsClaimed)
                return false;

            var arcId = new WeaponId(BalanceCatalog.ArcDisruptorWeaponId);
            TransactionStatus status = SupplyBox.TryAwardQuestWeapon(
                NextCommandId(),
                LocalPlayerId,
                arcId,
                player.Loadout,
                out bool wasRefill);

            if (status != TransactionStatus.Committed)
            {
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            if (!wasRefill && pickup != null)
                pickup.MarkClaimed();

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            player.OnWeaponAcquiredFromStation();
            PublishStationNetworkState(force: true);
            PlayStationPurchaseCue(player.transform.position);
            SetBanner(
                wasRefill ? "ARC-RELAY DISRUPTOR: AMMO REFILLED" : "ARC-RELAY DISRUPTOR ACQUIRED!",
                3.0f);
            return true;
        }

        public int GetUnlockedSupplyBoxAnchorIndices(CoopSupplyBoxAnchor[] anchors, Span<int> buffer)
        {
            if (anchors == null || anchors.Length == 0 || buffer.Length == 0)
                return 0;

            int count = 0;
            for (int i = 0; i < anchors.Length && count < buffer.Length; i++)
            {
                CoopSupplyBoxAnchor anchor = anchors[i];
                if (anchor != null && _unlockedZones.Contains(anchor.ZoneId))
                    buffer[count++] = i;
            }

            if (count == 0)
                buffer[count++] = 0;

            return count;
        }

        public int[] GetUnlockedSupplyBoxAnchorIndices(out int count)
        {
            count = _activeSupplyBox != null && _activeSupplyBox.Anchors != null && _activeSupplyBox.Anchors.Length > 0
                ? GetUnlockedSupplyBoxAnchorIndices(_activeSupplyBox.Anchors, _unlockedAnchorIndicesBuffer)
                : 0;
            return _unlockedAnchorIndicesBuffer;
        }

        public void RepairAllArenaBarricadesVisuals()
        {
            int windowIndex = 0;
            foreach (CoopBarricadeWindow win in _barricades.Values)
            {
                if (win == null)
                    continue;
                win.ClearTearStrain();
                win.TriggerCarpenterCascadeRepair(
                    BalanceCatalog.MaxBarricadePlanks,
                    windowIndex * BarricadeFeelDomain.CarpenterWindowStaggerSeconds);
                windowIndex++;
            }
            PublishStationNetworkState(force: true);
        }

        public void AwardPowerUpSp(int baseSp)
        {
            if (IsRemoteCoopClient || Escrow == null || baseSp <= 0)
                return;

            var tx = Escrow.AwardPowerUpReward(NextHostCommandId(), LocalPlayerId, baseSp, IsDoubleSignalActive);
            if (tx.Succeeded && tx.SignalPointsDelta > 0)
            {
                _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
                SpAwarded?.Invoke(tx.SignalPointsDelta, HitFeedbackTier.None);
                ShowRewardToast($"+{tx.SignalPointsDelta} SP (POWER-UP)");
            }
        }

        public void OnPowerSurgeActivated()
        {
            for (int i = 0; i < _arenaTraps.Count; i++)
            {
                if (_arenaTraps[i] != null)
                    _arenaTraps[i].ClearCooldownForPowerSurge();
            }
            PublishStationNetworkState(force: true);
        }

        public bool TryActivateArenaTrap(CoopArenaTrapInteractable trap)
        {
            if (trap == null || trap.State != ArenaTrapState.Idle)
            {
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            if (IsRemoteCoopClient)
            {
                int trapIndex = _arenaTraps.IndexOf(trap);
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.ActivateArenaTrap,
                    trapIndex >= 0 ? trapIndex : 0,
                    IsPowerSurgeActive ? 1 : 0);
                return false;
            }

            var tx = Escrow.ActivateArenaTrap(NextCommandId(), LocalPlayerId, IsPowerSurgeActive);
            if (!tx.Succeeded)
            {
                ShowInsufficientFundsToast(tx.Status, BalanceCatalog.ArenaTrapCostSp);
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            trap.BeginActive(LocalPlayerId.Slot);
            PublishStationNetworkState(force: true);
            ResolvePriorityAudio()?.PlayTrapActivation(trap.HazardCenter.position);
            ShowRewardToast(IsPowerSurgeActive
                ? $"{trap.TrapName.ToUpperInvariant()} [FREE — POWER SURGE]"
                : $"{trap.TrapName.ToUpperInvariant()} ACTIVATED");
            return true;
        }

        public bool IsPositionOnInteriorSideOfBarricades(Vector3 worldPos)
        {
            foreach (CoopBarricadeWindow win in _barricades.Values)
            {
                if (win == null)
                    continue;

                Vector3 delta = worldPos - win.transform.position;
                delta.y = 0f;
                if (delta.sqrMagnitude > 36.0f) // 6.0m check radius
                    continue;

                Vector3 toInterior = win.InteriorPosition - win.ExteriorPosition;
                toInterior.y = 0f;
                if (toInterior.sqrMagnitude > 0.0001f)
                {
                    float dot = Vector3.Dot(delta, toInterior.normalized);
                    if (dot <= -0.15f)
                        return false;
                }
            }
            return true;
        }

        public void RegisterSupplyBox(CoopSupplyBoxInteractable box)
        {
            if (ReferenceEquals(_activeSupplyBox, box))
                return;

            if (_activeSupplyBox != null)
                _activeSupplyBox.HostTickTransitionOccurred -= HandleSupplyBoxHostTickTransition;

            _activeSupplyBox = box;

            if (_activeSupplyBox != null)
                _activeSupplyBox.HostTickTransitionOccurred += HandleSupplyBoxHostTickTransition;

            _stationNetworkState?.SyncStationsFromMatch(this, forceResync: true);
        }

        public void RegisterArenaTrap(CoopArenaTrapInteractable trap)
        {
            if (trap != null && !_arenaTraps.Contains(trap))
            {
                _arenaTraps.Add(trap);
                trap.HostStateChanged += NotifyArenaTrapStateChanged;
                _stationNetworkState?.SyncStationsFromMatch(this, forceResync: true);
            }
        }

        public void UnregisterArenaTrap(CoopArenaTrapInteractable trap)
        {
            if (trap != null)
            {
                trap.HostStateChanged -= NotifyArenaTrapStateChanged;
                _arenaTraps.Remove(trap);
            }
        }

        private void HandleSupplyBoxHostTickTransition(SupplyBoxTickEvent tickEvent)
        {
            NotifySupplyBoxStateChanged();
        }

        public void SetBannerPublic(string text, float duration) => SetBanner(text, duration);

        public void ShowRewardToastPublic(string text) => ShowRewardToast(text);

        public bool TryOverclockWeapon(CoopPlayerController player)
        {
            if (player == null || player.Loadout?.ActiveSlot == null) return false;
            OverclockTier current = player.Loadout.ActiveSlot.OverclockTier;
            if (current >= OverclockTier.Tier3)
            {
                ShowRewardToast("MAX OVERCLOCK [TIER 3]");
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            OverclockTier next = (OverclockTier)((int)current + 1);
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.PurchaseOverclock,
                    (int)next,
                    (int)current);
                return false;
            }

            var tx = Escrow.PurchaseOverclockForSlot(NextCommandId(), LocalPlayerId, current, next);
            if (!tx.Succeeded)
            {
                BalanceCatalog.GetOverclockCost(next, out int sp, out int salv);
                ShowRewardToast(tx.Status == TransactionStatus.PowerOffline
                    ? "POWER GRID OFFLINE"
                    : $"NEED {sp} SP + {salv} SALVAGE");
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            player.Loadout.SetActiveOverclockTier(next);
            player.OnActiveWeaponUpgraded();
            PublishStationNetworkState(force: true);
            ResolvePriorityAudio()?.PlayOverclockUpgrade(player.transform.position);
            ShowRewardToast($"OVERCLOCKED {player.Loadout.ActiveSlot.Spec.DisplayName} [{next}]");
            return true;
        }

        public bool TryPurchaseAmmoMod(CoopPlayerController player, AmmoModType mod)
        {
            if (player == null || player.Loadout?.ActiveSlot == null) return false;
            AmmoModType currentMod = player.Loadout.ActiveSlot.AmmoMod;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.PurchaseAmmoMod,
                    (int)mod,
                    (int)currentMod);
                return false;
            }

            var tx = Escrow.PurchaseAmmoModForSlot(NextCommandId(), LocalPlayerId, currentMod, mod);
            if (!tx.Succeeded)
            {
                if (tx.Status == TransactionStatus.AlreadyOwned)
                    ShowRewardToast($"AMMO MOD ALREADY SOCKETED: {mod}");
                else
                {
                    ShowRewardToast(tx.Status == TransactionStatus.PowerOffline
                        ? "POWER GRID OFFLINE"
                        : $"NEED {BalanceCatalog.AmmoModCostSp} SP + {BalanceCatalog.AmmoModCostSalvage} SALVAGE");
                }
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            player.Loadout.SetActiveAmmoMod(mod);
            player.OnActiveWeaponUpgraded();
            PublishStationNetworkState(force: true);
            PlayStationPurchaseCue(player.transform.position);
            ShowRewardToast($"AMMO MOD: {mod}");
            return true;
        }

        public bool TryBuyArmorPlates(CoopPlayerController player)
        {
            if (player == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.PurchaseArmorPlates,
                    0,
                    Mathf.RoundToInt(player.CurrentArmor));
                return false;
            }

            var tx = Escrow.PurchaseArmorPlates(NextCommandId(), LocalPlayerId, player.CurrentArmor, out float newArmor);
            if (!tx.Succeeded)
            {
                ShowRewardToast(tx.Status == TransactionStatus.AlreadyOwned
                    ? "ARMOR FULL (100/100)"
                    : (tx.Status == TransactionStatus.PowerOffline
                        ? "POWER GRID OFFLINE"
                        : $"NEED {BalanceCatalog.ArmorRefillSalvageCost} SALVAGE"));
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            player.SetArmor(newArmor);
            ResolvePriorityAudio()?.PlayArmorPlatePickup(player.transform.position);
            ShowRewardToast("ARMOR REFILLED (100 AP)");
            return true;
        }

        public bool TryCollectArmorPlate(CoopPlayerController player, float amount)
        {
            if (player == null || player.CurrentArmor >= BalanceCatalog.MaxArmorPoints - 1e-3f)
                return false;

            if (player.HealthController != null)
                player.HealthController.AddArmor(amount);
            else
                player.SetArmor(player.CurrentArmor + amount);

            ShowRewardToast($"+{Mathf.RoundToInt(amount)} AP ARMOR PLATE");
            return true;
        }

        public bool TryCraftLethalEquipment(CoopPlayerController player, LethalEquipmentType lethalType)
        {
            if (player == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.CraftLethalEquipment,
                    (int)lethalType);
                return false;
            }

            var tx = Escrow.CraftLethalEquipment(NextCommandId(), LocalPlayerId, lethalType);
            if (!tx.Succeeded)
            {
                ShowRewardToast(tx.Status == TransactionStatus.AlreadyOwned
                    ? $"{lethalType} FULL (2/2)"
                    : (tx.Status == TransactionStatus.PowerOffline
                        ? "POWER GRID OFFLINE"
                        : $"NEED {BalanceCatalog.LethalSalvageCost} SALVAGE"));
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            PlayStationPurchaseCue(player.transform.position);
            ShowRewardToast($"EQUIPPED: {lethalType} (2/2)");
            return true;
        }

        public bool TryThrowLethalEquipment(
            CoopPlayerController player,
            Vector3 origin,
            Vector3 launchVelocity,
            out GameObject spawnedGo)
        {
            spawnedGo = null;
            if (Escrow == null)
                return false;

            if (IsRemoteCoopClient)
            {
                if (Escrow.GetPlayer(LocalPlayerId).LethalCharges <= 0)
                    return false;
                _economyNetworkAdapter?.SubmitLocalTransaction(CoopEconomyActionType.ConsumeLethalEquipment);
                return false;
            }

            if (Escrow.TryConsumeLethalEquipment(NextCommandId(), LocalPlayerId, out LethalEquipmentType type) != TransactionStatus.Committed)
                return false;

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            if (type == LethalEquipmentType.Molotov)
            {
                CoopMolotovThrowable molotov = AcquirePooledMolotov();
                molotov.Launch(origin, launchVelocity, this, _themeCatalog, ResolvePriorityAudio(), ResolveVfxPool(player), player);
                spawnedGo = molotov.gameObject;
                return true;
            }

            CoopFragGrenadeThrowable frag = AcquirePooledFrag();
            frag.Launch(origin, launchVelocity, this, _themeCatalog, ResolvePriorityAudio(), ResolveVfxPool(player), player);
            spawnedGo = frag.gameObject;
            return true;
        }

        public bool TryBuySoloSelfRevive(CoopPlayerController player)
        {
            if (player == null) return false;
            if (IsRemoteCoopClient)
            {
                _economyNetworkAdapter?.SubmitLocalTransaction(
                    CoopEconomyActionType.PurchaseSoloSelfRevive,
                    0,
                    IsSoloMatch ? 1 : 0);
                return false;
            }

            var tx = Escrow.PurchaseSoloSelfRevive(NextCommandId(), LocalPlayerId, IsSoloMatch);
            if (!tx.Succeeded)
            {
                if (!IsSoloMatch)
                    ShowRewardToast("SOLO SELF-REVIVE IS 1P SOLO ONLY");
                else if (tx.Status == TransactionStatus.AlreadyOwned)
                    ShowRewardToast("SELF-REVIVE MAX (3/3)");
                else if (tx.Status == TransactionStatus.PowerOffline)
                    ShowRewardToast("POWER GRID OFFLINE");
                else
                    ShowRewardToast($"NEED {BalanceCatalog.SoloSelfReviveSalvageCost} SALVAGE");
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
            PlayStationPurchaseCue(player.transform.position);
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            ShowRewardToast($"SOLO SELF-REVIVE CRAFTED ({ledger.SelfReviveCharges}/3)");
            return true;
        }

        public void NotifyInteractionDenied()
        {
            ResolvePriorityAudio()?.PlayUiDeniedCue();
        }

        public void UpdateDeadEyeWeakpointHighlights(bool active)
        {
            if (_deadEyeHighlightActive == active && !active)
                return;

            _deadEyeHighlightActive = active;
            for (int i = 0; i < _activeAgents.Count; i++)
            {
                CoopZombieAgent z = _activeAgents[i];
                if (z != null && !z.IsDead)
                    z.SetDeadEyeWeakpointHighlight(active);
            }
        }

        public bool TryStartExfil()
        {
            CoopExfilSiegeController siege = ResolveExfilSiegeController();
            if (siege != null)
                return siege.TryStartExfilVote(LocalPlayerId.Slot);

            CoopRelayQuestController relay = ResolveRelayQuestController();
            if (relay != null && !relay.AreAllNodesAligned)
            {
                ShowRewardToast($"EXFIL LOCKED — ALIGN {BalanceCatalog.RelayNodeCount} RELAY NODES ({relay.AlignedNodeCount}/{BalanceCatalog.RelayNodeCount})");
                ResolvePriorityAudio()?.PlayUiDeniedCue();
                return false;
            }

            if (!WaveDirector.CanStartExfil)
            {
                ShowRewardToast($"EXFIL UNLOCKS AT WAVE {BalanceCatalog.ExfilUnlockWave}");
                return false;
            }

            WaveDirector.EnterExfilSiege();
            _lightingController?.TransitionTo(ArenaLightingState.Exfil, ArenaLightingDomain.DefaultTransitionDurationSeconds);
            ExfilRemainingSeconds = BalanceCatalog.ExfilSiegeDurationSeconds;
            relay?.NotifyExfilStarted();
            SetBanner($"EXFIL CHOPPER INBOUND — HOLD FOR {BalanceCatalog.ExfilSiegeDurationSeconds:0} SECONDS!", 4.0f);
            return true;
        }

        public void BindExfilSiegeController(CoopExfilSiegeController controller)
        {
            _exfilSiegeController = controller;
        }

        public void BindMatchSummaryUi(CoopMatchSummaryUi summaryUi)
        {
            _matchSummaryUi = summaryUi;
        }

        public void SyncExfilRemainingSeconds(float seconds)
        {
            ExfilRemainingSeconds = Mathf.Max(0f, seconds);
        }

        public bool SpawnExfilSiegeZombie(ZombieArchetype archetype)
        {
            if (IsRemoteCoopClient || WaveDirector == null || Catalog == null)
                return false;

            int cap = Mathf.Min(WaveDirector.ActiveCap, WaveDirectorDomain.MaxActiveCap);
            if (_activeAgents.Count >= cap)
                return false;

            int baseHp = WaveDirectorDomain.CalculateZombieBaseHealth(Math.Max(1, CurrentWave));
            float mult = Catalog.Zombies.TryGetValue(archetype, out ZombieArchetypeSpec spec)
                ? spec.HealthMultiplier
                : 1.0f;
            float hp = baseHp * mult;
            int id = 90000 + (++_commandCounter);
            SpawnZombieEntity(id, new QueuedZombieEntry(archetype, hp, requeuedEntityId: 0, originalMaxHealth: hp, isRequeued: false));
            return true;
        }

        public void CompleteExfilVictory(float exfilDurationSeconds)
        {
            if (!IsRemoteCoopClient && WaveDirector != null && WaveDirector.Phase == MatchPhase.ExfilSiege)
                WaveDirector.CompleteExfilVictory();
            _lightingController?.TransitionTo(ArenaLightingState.Exfil, ArenaLightingDomain.DefaultTransitionDurationSeconds);

            _spectatorCamera?.Deactivate();
            ClearAllZombies();
            SetBanner("EXFIL SUCCESSFUL — SURVIVED TO WAVE " + Math.Max(1, CurrentWave), 6.0f);

            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null && audio.Catalog.PowerGridOnlineClips != null && audio.Catalog.PowerGridOnlineClips.Length > 0)
                audio.PlayStationCue(audio.Catalog.PowerGridOnlineClips, GetLocalAudioCueOrigin());

            EnsureMatchEndedHandled(MatchPhase.VictoryExfil, exfilDurationSeconds);
            MatchEnded?.Invoke(MatchPhase.VictoryExfil);
        }

        public void HandleExfilTimeoutEndlessFallback()
        {
            if (!IsRemoteCoopClient && WaveDirector != null && WaveDirector.Phase == MatchPhase.ExfilSiege)
                WaveDirector.FallbackToEndlessFromExfil();

            ExfilRemainingSeconds = 0f;
            ClearAllZombies();
            IntermissionRemainingSeconds = 7.0f;
            ApplyPowerGridLighting(PowerGridOnline, blackout: false);
            ResolvePriorityAudio()?.PlayUiDeniedCue();
            SetBanner("EXFIL CHOPPER ABORTED — ENDLESS MODE ACTIVE", 5.0f);
            EndlessFallbackTriggered?.Invoke();
        }

        public void HandleExfilVoteDeclinedEndless()
        {
            if (!IsRemoteCoopClient && WaveDirector != null && WaveDirector.CanStartExfil)
                WaveDirector.EnterEndlessModeFromVote();

            if (Phase == MatchPhase.EndlessMode)
                IntermissionRemainingSeconds = Mathf.Max(IntermissionRemainingSeconds, 3.0f);

            SetBanner("EXFIL DECLINED — ENDLESS MODE ACTIVE", 4.0f);
        }

        private CoopExfilSiegeController ResolveExfilSiegeController()
        {
            if (_exfilSiegeController != null)
                return _exfilSiegeController;
            _exfilSiegeController = CoopExfilSiegeController.ActiveController ?? GetComponent<CoopExfilSiegeController>() ?? FindAnyObjectByType<CoopExfilSiegeController>();
            return _exfilSiegeController;
        }

        private CoopMatchSummaryUi ResolveMatchSummaryUi()
        {
            if (_matchSummaryUi != null)
                return _matchSummaryUi;
            _matchSummaryUi = CoopMatchSummaryUi.ActiveInstance ?? GetComponent<CoopMatchSummaryUi>() ?? FindAnyObjectByType<CoopMatchSummaryUi>();
            return _matchSummaryUi;
        }

        private void HandleSquadWipeTransition(string customBanner = "SQUAD WIPE — MISSION FAILED")
        {
            _spectatorCamera?.Deactivate();
            if (!IsRemoteCoopClient && WaveDirector != null && WaveDirector.Phase != MatchPhase.SquadWipe && WaveDirector.Phase != MatchPhase.VictoryExfil)
                WaveDirector.TriggerSquadWipe();
            ClearAllZombies();
            SetBanner(customBanner, 6.0f);
            EnsureMatchEndedHandled(MatchPhase.SquadWipe, 0f);
            MatchEnded?.Invoke(MatchPhase.SquadWipe);
        }

        private void EnsureMatchEndedHandled(MatchPhase endPhase, float exfilDurationSeconds)
        {
            if (_matchEndSummaryHandled)
                return;
            _matchEndSummaryHandled = true;

            bool isVictory = endPhase == MatchPhase.VictoryExfil;
            int waveReached = Math.Max(1, CurrentWave);
            CoopMatchSummaryData summaryData = null;

            if (_sessionResilienceController != null)
            {
                _sessionResilienceController.CommitFinalMatchOutcome(
                    isVictory,
                    waveReached,
                    exfilDurationSeconds,
                    out _,
                    out summaryData);
            }

            if (summaryData == null)
            {
                summaryData = new CoopMatchSummaryData
                {
                    IsVictory = isVictory,
                    WaveReached = waveReached,
                    ExfilDurationSeconds = isVictory ? exfilDurationSeconds : 0f,
                    AccountLevel = 1
                };
            }

            CoopMatchSummaryUi summaryUi = ResolveMatchSummaryUi();
            if (summaryUi != null)
                summaryUi.ShowSummary(summaryData);
            else
                _localPlayer?.SetCursorLock(false);
        }

        public void RetryMatchClean()
        {
            _matchEndSummaryHandled = false;
            ResolveMatchSummaryUi()?.Hide(restoreCursorLock: true);
            ResolveExfilSiegeController()?.ResetForMatchRetry();
            _sessionResilienceController?.ResetSession();
            RestartArena();
        }

        public void ReturnToLobbyOrSafeFallback()
        {
            _matchEndSummaryHandled = false;
            ResolveMatchSummaryUi()?.Hide(restoreCursorLock: false);
            ResolveExfilSiegeController()?.ResetForMatchRetry();
            _spectatorCamera?.Deactivate();
            ClearAllZombies();
            ResetCombatFeedbackAndVfxPools();

            if (CoopMatchSummaryUi.CanLoadLobbyScene())
            {
                SceneManager.LoadScene(CoopMatchSummaryUi.LobbySceneName);
                return;
            }

            Debug.Log("[CoopZombies][S032] CZ_MainMenu_Lobby is not in build settings; falling back cleanly to match retry.");
            RetryMatchClean();
        }

        public void BindRelayQuestController(CoopRelayQuestController controller)
        {
            _relayQuestController = controller;
        }

        private CoopRelayQuestController ResolveRelayQuestController()
        {
            if (_relayQuestController != null)
                return _relayQuestController;
            _relayQuestController = CoopRelayQuestController.ActiveController ?? GetComponent<CoopRelayQuestController>() ?? FindAnyObjectByType<CoopRelayQuestController>();
            return _relayQuestController;
        }

        public void ShowQuestBanner(string text, float duration)
        {
            SetBanner(text, duration);
        }

        public int AwardRelayNodeCompletionReward(int nodeIndex)
        {
            if (Escrow == null || IsRemoteCoopClient)
                return 0;

            int rewardedCount = 0;
            int localSpDelta = 0;
            bool doubleSignal = IsDoubleSignalActive;

            for (int slot = 1; slot <= CoopSnapshotCodec.MaxPlayers; slot++)
            {
                var pid = new MatchPlayerId(slot);
                if (!Escrow.TryGetPlayer(pid, out PlayerMatchLedger ledger) || ledger.IsDead)
                    continue;

                var spCmd = new CommandId(0, 900_000L + (long)nodeIndex * 16L + slot);
                var spTx = Escrow.AwardCombatAction(spCmd, pid, CombatRewardType.RelayQuestStep, doubleSignal);
                var salvageCmd = new CommandId(0, 900_100L + (long)nodeIndex * 16L + slot);
                var salvageTx = Escrow.GrantSalvage(salvageCmd, pid, BalanceCatalog.RelayRewardSalvage);

                if (spTx.Succeeded || salvageTx.Succeeded)
                    rewardedCount++;

                if (pid == LocalPlayerId && spTx.Succeeded)
                    localSpDelta = spTx.SignalPointsDelta;
            }

            if (rewardedCount > 0)
            {
                _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
                if (localSpDelta > 0)
                    SpAwarded?.Invoke(localSpDelta, HitFeedbackTier.CriticalHead);
                ShowRewardToast($"+{BalanceCatalog.RelayRewardSp} SP  +{BalanceCatalog.RelayRewardSalvage} SALVAGE");
            }

            return rewardedCount;
        }

        public PlayerMatchLedger GetLocalLedger() => Escrow?.GetPlayer(LocalPlayerId);

        public void RegisterDynamicBarricade(CoopBarricadeWindow window)
        {
            if (window == null) return;
            _barricades[window.SocketId] = window;
            _barricadeSocketByTargetId[CoopEconomyTargetId.FromSocketId(window.SocketId)] = window.SocketId;
            Escrow.RegisterBarricade(window.SocketId, BalanceCatalog.MaxBarricadePlanks);
            window.SyncPlanks(BalanceCatalog.MaxBarricadePlanks);
            _stationNetworkState?.SyncStationsFromMatch(this, forceResync: true);
        }

        public void RegisterDynamicZoneDoor(CoopZoneDoor door)
        {
            if (door == null) return;
            if (!_zoneDoors.Contains(door))
                _zoneDoors.Add(door);
            _zoneDoorsByTargetId[door.StableTargetId] = door;
            _stationNetworkState?.SyncStationsFromMatch(this, forceResync: true);
        }

        public void RegisterDynamicAgent(CoopZombieAgent agent)
        {
            if (agent == null || agent.IsDead) return;
            if (!_activeAgents.Contains(agent))
                _activeAgents.Add(agent);
            _spawnDirector?.RegisterAgent(agent);
        }

        public void BindTransport(ICoopNetworkTransport transport, bool ownTransportLifetime = false)
        {
            if (ReferenceEquals(Transport, transport))
            {
                _ownsTransportLifetime = ownTransportLifetime;
                if (Transport != null && !_transportBound)
                {
                    Transport.PeerConnected += HandleTransportPeerConnected;
                    Transport.PeerDisconnected += HandleTransportPeerDisconnected;
                    Transport.PeerRejected += HandleTransportPeerRejected;
                    _transportBound = true;
                }
                EnsureSnapshotComponents();
                SyncLocalPlayerSlotFromTransport();
                _snapshotBroadcaster?.Bind(Transport, this);
                _snapshotReceiver?.Bind(Transport);
                _economyNetworkAdapter?.Bind(Transport, Escrow, this, SupplyBox);
                _weaponNetworkBridge?.Bind(
                    Transport,
                    LagCompValidator,
                    this,
                    _localPlayer,
                    _localPlayer != null ? _localPlayer.HitmarkerPresenter : null);
                _spawnDirector?.ConfigureAuthority(isHost: Transport == null || Transport.IsHost);
                BindLocalPredictionToTransport();
                BindRemotePlayerManager();
                BindZombiePoolManager();
                return;
            }

            ICoopNetworkTransport previousTransport = Transport;
            bool previousOwned = _ownsTransportLifetime;
            UnbindTransport();
            if (previousOwned && previousTransport != null && !ReferenceEquals(previousTransport, transport))
                previousTransport.Disconnect();

            Transport = transport;
            _ownsTransportLifetime = ownTransportLifetime;
            EnsureSnapshotComponents();
            _simClock.Reset();
            _hostMovementAuthority.ResetAll();
            _snapshotBroadcaster?.ResetMetrics();
            _snapshotBroadcaster?.ClearRemotePlayers();
            _snapshotReceiver?.ResetState();
            _economyNetworkAdapter?.ResetMetrics();
            _weaponNetworkBridge?.ResetSession();
            _remotePlayerManager?.DespawnAll();
            _zombiePoolManager?.RecycleAllPuppets();
            LagComp?.Clear();

            if (Transport != null)
            {
                Transport.PeerConnected += HandleTransportPeerConnected;
                Transport.PeerDisconnected += HandleTransportPeerDisconnected;
                Transport.PeerRejected += HandleTransportPeerRejected;
                _transportBound = true;
                SyncLocalPlayerSlotFromTransport();
                _spawnDirector?.ConfigureAuthority(isHost: Transport.IsHost);
                if (!Transport.IsHost)
                    ClearAllZombies();
                _snapshotBroadcaster?.Bind(Transport, this);
                _snapshotReceiver?.Bind(Transport);
                _economyNetworkAdapter?.Bind(Transport, Escrow, this, SupplyBox);
                _weaponNetworkBridge?.Bind(
                    Transport,
                    LagCompValidator,
                    this,
                    _localPlayer,
                    _localPlayer != null ? _localPlayer.HitmarkerPresenter : null);
                BindRemotePlayerManager();
                BindZombiePoolManager();
                if (Transport.IsHost)
                {
                    Vector3 hostSpawn = _localPlayer != null ? _localPlayer.transform.position : Vector3.zero;
                    float hostYaw = _localPlayer != null ? _localPlayer.transform.eulerAngles.y : 0f;
                    _hostMovementAuthority.RegisterSlot(LocalPlayerId.Slot, new Vec3(hostSpawn.x, hostSpawn.y, hostSpawn.z), hostYaw, floorHeightY: 0f);
                    PublishStationNetworkState(force: true);
                }
            }

            BindLocalPredictionToTransport();
        }

        private void UnbindTransport()
        {
            if (_transportBound && Transport != null)
            {
                Transport.PeerConnected -= HandleTransportPeerConnected;
                Transport.PeerDisconnected -= HandleTransportPeerDisconnected;
                Transport.PeerRejected -= HandleTransportPeerRejected;
            }
            _snapshotBroadcaster?.Unbind();
            _snapshotReceiver?.Unbind();
            _economyNetworkAdapter?.Unbind();
            _weaponNetworkBridge?.Unbind();
            _remotePlayerManager?.Unbind();
            _zombiePoolManager?.Unbind();
            _localPlayer?.PredictionController?.UnbindTransport();
            _localPlayer?.PredictionController?.UnbindSnapshotReceiver();
            _transportBound = false;
        }

        private void SyncLocalPlayerSlotFromTransport()
        {
            if (Transport == null || !Transport.IsConnected)
                return;

            int resolved = Transport.LocalPlayerSlot;
            if (resolved < 1 || resolved > CoopSnapshotCodec.MaxPlayers)
                return;

            if (LocalPlayerId.Slot != resolved)
            {
                LocalPlayerId = new MatchPlayerId(resolved);
                _commandIdGenerator.SetDefaultPlayerSlot(resolved);
                _remotePlayerManager?.SetLocalPlayerSlot(resolved);
            }

            if (Escrow != null && !Escrow.HasPlayer(LocalPlayerId))
            {
                bool isSolo = Transport.Mode == TransportMode.LocalLoopback && Transport.ConnectedPlayerCount <= 1;
                Escrow.RegisterPlayer(LocalPlayerId, startingSp: 500, isSoloMatch: isSolo);
            }
        }

        private int ResolveLocalPlayerSlot()
        {
            if (Transport != null && Transport.LocalPlayerSlot > 0)
                return Mathf.Clamp(Transport.LocalPlayerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            return Mathf.Clamp(LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers);
        }

        private void BindRemotePlayerManager()
        {
            if (_remotePlayerManager == null)
                return;

            if (Transport != null)
            {
                _remotePlayerManager.Bind(
                    _snapshotReceiver,
                    _weaponNetworkBridge,
                    _themeCatalog,
                    ResolveVfxPool(_localPlayer),
                    Catalog,
                    ResolveLocalPlayerSlot());
            }
            else
            {
                _remotePlayerManager.Unbind();
            }
        }

        private void BindZombiePoolManager()
        {
            if (_zombiePoolManager == null)
                return;

            if (Transport != null)
            {
                _zombiePoolManager.Bind(
                    _snapshotReceiver,
                    _weaponNetworkBridge,
                    _themeCatalog,
                    ResolveVfxPool(_localPlayer),
                    _severedLimbPool,
                    acceptSnapshots: !Transport.IsHost);
            }
            else
            {
                _zombiePoolManager.SetAcceptSnapshots(false);
                _zombiePoolManager.Unbind();
            }
        }

        internal void NotifyHostZombieLimbSevered(
            CoopZombieAgent agent,
            in DismemberHitOutcome outcome,
            Vector3 hitPoint,
            Vector3 hitDirection)
        {
            if (agent == null || _weaponNetworkBridge == null || Transport == null || !Transport.IsConnected || !Transport.IsHost)
                return;

            _weaponNetworkBridge.BroadcastHostLimbSever(
                agent.EntityId,
                outcome.ResultingDismemberMask,
                outcome.ConvertedToCrawler,
                outcome.Zone,
                hitPoint,
                hitDirection);
        }

        private void BindLocalPredictionToTransport()
        {
            CoopPlayerPredictionController pred = _localPlayer != null ? _localPlayer.PredictionController : null;
            if (pred == null)
                return;

            if (Transport != null)
            {
                byte localSlot = (byte)Mathf.Clamp(
                    Transport.LocalPlayerSlot > 0 ? Transport.LocalPlayerSlot : LocalPlayerId.Slot,
                    1,
                    CoopSnapshotCodec.MaxPlayers);
                pred.BindTransport(Transport, localSlot);
                pred.BindSnapshotReceiver(_snapshotReceiver);
            }
            else
            {
                pred.UnbindTransport();
                pred.UnbindSnapshotReceiver();
            }
        }

        public uint GetLastProcessedInputTick(int playerSlot)
        {
            return _hostMovementAuthority.GetLastProcessedInputTick(playerSlot);
        }

        public bool TryGetRemotePlayerHostState(int slot, out CoopRemotePlayerHostState state)
        {
            if (!_hostMovementAuthority.TryGetRemoteHostState(slot, out CoopRemotePlayerHostState raw))
            {
                state = default;
                return false;
            }

            if (Escrow == null)
            {
                state = raw;
                return true;
            }

            var playerId = new MatchPlayerId(slot);
            if (!Escrow.HasPlayer(playerId))
            {
                state = raw;
                return true;
            }

            PlayerMatchLedger ledger = Escrow.GetPlayer(playerId);
            bool isDowned = ledger.IsDowned || (raw.Flags & PlayerSnapshotFlags.Downed) != 0;
            bool isDead = ledger.IsDead;
            OverclockTier ocTier = (int)ledger.WeaponOverclockTier > (int)raw.OverclockTier
                ? ledger.WeaponOverclockTier
                : raw.OverclockTier;

            PlayerSnapshotStance stance = isDead ? PlayerSnapshotStance.Airborne : raw.Stance;
            PlayerSnapshotFlags flags = raw.Flags;
            if (isDowned || isDead)
                flags |= PlayerSnapshotFlags.Downed;
            if (isDead)
                flags &= ~(PlayerSnapshotFlags.Bleeding | PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads | PlayerSnapshotFlags.Reloading);

            state = new CoopRemotePlayerHostState(
                raw.Slot,
                raw.Position,
                raw.YawDeg,
                raw.PitchDeg,
                stance,
                raw.WeaponIndex,
                ocTier,
                flags,
                raw.LastProcessedInputTick,
                raw.IsGrounded,
                raw.IsSprinting);
            return true;
        }

        private void EnsureSnapshotComponents()
        {
            if (_snapshotBroadcaster == null)
            {
                _snapshotBroadcaster = GetComponent<CoopSnapshotBroadcaster>();
                if (_snapshotBroadcaster == null)
                    _snapshotBroadcaster = gameObject.AddComponent<CoopSnapshotBroadcaster>();
            }
            _snapshotBroadcaster.SetPlayerAckInputTickProvider(GetLastProcessedInputTick);
            _snapshotBroadcaster.SetRemoteHostStateProvider(TryGetRemotePlayerHostState);

            if (_snapshotReceiver == null)
            {
                _snapshotReceiver = GetComponent<CoopSnapshotReceiver>();
                if (_snapshotReceiver == null)
                    _snapshotReceiver = gameObject.AddComponent<CoopSnapshotReceiver>();
            }

            if (_weaponNetworkBridge == null)
            {
                _weaponNetworkBridge = GetComponent<CoopWeaponNetworkBridge>();
                if (_weaponNetworkBridge == null)
                    _weaponNetworkBridge = gameObject.AddComponent<CoopWeaponNetworkBridge>();
            }

            if (_remotePlayerManager == null)
            {
                _remotePlayerManager = GetComponent<CoopRemotePlayerManager>();
                if (_remotePlayerManager == null)
                    _remotePlayerManager = gameObject.AddComponent<CoopRemotePlayerManager>();
            }

            if (_zombiePoolManager == null)
            {
                _zombiePoolManager = GetComponent<CoopZombiePoolManager>();
                if (_zombiePoolManager == null)
                    _zombiePoolManager = gameObject.AddComponent<CoopZombiePoolManager>();
            }
            if (_economyNetworkAdapter == null)
            {
                _economyNetworkAdapter = GetComponent<CoopEconomyNetworkAdapter>();
                if (_economyNetworkAdapter == null)
                    _economyNetworkAdapter = gameObject.AddComponent<CoopEconomyNetworkAdapter>();
            }
            if (_stationNetworkState == null)
            {
                _stationNetworkState = GetComponent<CoopStationNetworkState>();
                if (_stationNetworkState == null)
                    _stationNetworkState = gameObject.AddComponent<CoopStationNetworkState>();
            }
            BindStationNetworkState(_stationNetworkState);
            if (_reviveNetworkController == null)
            {
                _reviveNetworkController = GetComponent<CoopReviveNetworkController>();
                if (_reviveNetworkController == null)
                    _reviveNetworkController = gameObject.AddComponent<CoopReviveNetworkController>();
            }
            BindReviveNetworkController(_reviveNetworkController);
            if (_sessionResilienceController == null)
            {
                _sessionResilienceController = GetComponent<CoopSessionResilienceController>();
                if (_sessionResilienceController == null)
                    _sessionResilienceController = gameObject.AddComponent<CoopSessionResilienceController>();
            }
            BindSessionResilienceController(_sessionResilienceController);
            if (_spectatorCamera == null)
            {
                _spectatorCamera = GetComponent<CoopSpectatorCamera>();
                if (_spectatorCamera == null)
                    _spectatorCamera = gameObject.AddComponent<CoopSpectatorCamera>();
            }
            EnsureTacticalPingWired();
            if (LagCompValidator == null && LagComp != null)
            {
                LagCompValidator = new CoopHostLagCompValidator(
                    LagComp,
                    Catalog,
                    this,
                    FindActiveAgentByEntityId,
                    () => _simClock.CurrentTick);
            }
            _weaponNetworkBridge.SetLocalPlayer(_localPlayer, _localPlayer != null ? _localPlayer.HitmarkerPresenter : null);
        }

        public CoopWeaponLoadout GetAuthoritativeLoadoutForSlot(int slot) => ResolveAuthoritativeLoadoutForSlot(slot);

        private void EnsureTacticalPingWired()
        {
            if (_pingMarkerPool == null)
            {
                _pingMarkerPool = GetComponent<CoopWorldPingMarkerPool>()
                    ?? FindAnyObjectByType<CoopWorldPingMarkerPool>()
                    ?? gameObject.AddComponent<CoopWorldPingMarkerPool>();
            }

            if (_pingNetworkBridge == null)
            {
                _pingNetworkBridge = GetComponent<CoopPingNetworkBridge>()
                    ?? FindAnyObjectByType<CoopPingNetworkBridge>()
                    ?? gameObject.AddComponent<CoopPingNetworkBridge>();
            }

            Camera cam = _localPlayer != null && _localPlayer.ViewCamera != null
                ? _localPlayer.ViewCamera
                : Camera.main;
            Transform listener = cam != null
                ? cam.transform
                : (_localPlayer != null ? _localPlayer.transform : transform);
            CoopZombiesHud hud = FindAnyObjectByType<CoopZombiesHud>();
            CoopPriorityAudioDirector audioDirector = ResolvePriorityAudio();

            _pingMarkerPool.Configure(null, cam);
            _pingNetworkBridge.BindStandalone(
                isHost: Transport == null || Transport.IsHost,
                markerPool: _pingMarkerPool,
                audioDirector: audioDirector,
                hud: hud,
                listenerTransform: listener);

            if (_pingWheelController == null)
            {
                GameObject wheelHost = _localPlayer != null ? _localPlayer.gameObject : gameObject;
                _pingWheelController = wheelHost.GetComponent<CoopPingWheelController>()
                    ?? FindAnyObjectByType<CoopPingWheelController>()
                    ?? wheelHost.AddComponent<CoopPingWheelController>();
            }

            _pingWheelController.Configure(
                cam,
                _localPlayer,
                _pingNetworkBridge,
                _pingMarkerPool,
                localPlayerSlot: Mathf.Clamp(LocalPlayerId.Slot, 0, TacticalPingRateLimiter.MaxPlayers - 1));
        }

        internal void CopyBarricadesTo(List<CoopBarricadeWindow> target)
        {
            if (target == null)
                return;
            target.Clear();
            foreach (CoopBarricadeWindow win in _barricades.Values)
            {
                if (win != null && !target.Contains(win))
                    target.Add(win);
            }
        }

        public void BindStationNetworkState(CoopStationNetworkState state)
        {
            if (_stationNetworkState != null && !ReferenceEquals(_stationNetworkState, state))
            {
                _stationNetworkState.PowerOnlineReplicated -= HandleStationPowerOnlineReplicated;
                _stationNetworkState.UnlockedZonesMaskReplicated -= HandleStationUnlockedZonesMaskReplicated;
            }

            _stationNetworkState = state;
            if (_stationNetworkState != null)
            {
                _stationNetworkState.PowerOnlineReplicated -= HandleStationPowerOnlineReplicated;
                _stationNetworkState.UnlockedZonesMaskReplicated -= HandleStationUnlockedZonesMaskReplicated;
                _stationNetworkState.PowerOnlineReplicated += HandleStationPowerOnlineReplicated;
                _stationNetworkState.UnlockedZonesMaskReplicated += HandleStationUnlockedZonesMaskReplicated;
                _stationNetworkState.BindMatchController(this);
            }
        }

        public void BindReviveNetworkController(CoopReviveNetworkController controller)
        {
            if (_reviveNetworkController != null && !ReferenceEquals(_reviveNetworkController, controller))
                UnsubscribeReviveNetworkController(_reviveNetworkController);

            _reviveNetworkController = controller;
            if (_reviveNetworkController != null)
            {
                UnsubscribeReviveNetworkController(_reviveNetworkController);
                _reviveNetworkController.PlayerPerkDecayed += HandleRevivePerkDecayed;
                _reviveNetworkController.PlayerRevived += HandleReviveCompleted;
                _reviveNetworkController.PlayerEnteredSpectator += HandleReviveEnteredSpectator;
                _reviveNetworkController.SpectatorsRespawned += HandleReviveSpectatorsRespawned;
                _reviveNetworkController.SquadWipeTriggered += HandleReviveSquadWipeTriggered;
                _reviveNetworkController.BindMatchController(this);
            }
        }

        public void BindSessionResilienceController(CoopSessionResilienceController controller)
        {
            _sessionResilienceController = controller;
            if (_sessionResilienceController != null)
                _sessionResilienceController.BindMatchController(this, _observedBootstrap);
        }

        private void UnsubscribeReviveNetworkController(CoopReviveNetworkController controller)
        {
            if (controller == null)
                return;
            controller.PlayerPerkDecayed -= HandleRevivePerkDecayed;
            controller.PlayerRevived -= HandleReviveCompleted;
            controller.PlayerEnteredSpectator -= HandleReviveEnteredSpectator;
            controller.SpectatorsRespawned -= HandleReviveSpectatorsRespawned;
            controller.SquadWipeTriggered -= HandleReviveSquadWipeTriggered;
        }

        private void HandleRevivePerkDecayed(int slot, int perkIdx, byte decayedCount)
        {
            if (slot == LocalPlayerId.Slot && _localPlayer != null)
            {
                _localPlayer.RefreshPerkStats();
                ShowRewardToast("PERK LOST TO BLEEDOUT DECAY!");
            }
        }

        private void HandleReviveCompleted(int targetSlot, int reviverSlot, int rewardSp)
        {
            if (!IsRemoteCoopClient)
                _sessionResilienceController?.RecordAuthoritativeRevive(reviverSlot);

            if (targetSlot == LocalPlayerId.Slot && _localPlayer != null)
            {
                _localPlayer.RestoreAfterRevive();
                SetBanner("BACK IN ACTION!", 2.5f);
            }
            if (IsRemoteCoopClient && reviverSlot == LocalPlayerId.Slot && rewardSp > 0)
                NotifyReviveRewardAwarded(rewardSp);
        }

        private void HandleReviveEnteredSpectator(int slot)
        {
            if (slot == LocalPlayerId.Slot)
                EnsureLocalSpectatorCameraActive();
        }

        private void HandleReviveSpectatorsRespawned(int waveNumber, byte slotMask)
        {
            int bit = 1 << (LocalPlayerId.Slot - 1);
            if ((slotMask & bit) != 0)
                ApplyLocalPlayerIntermissionRespawn(waveNumber);
        }

        private void HandleReviveSquadWipeTriggered()
        {
            HandleSquadWipeTransition();
        }

        internal void PublishStationNetworkState(bool force = false)
        {
            if (_isDestroying || IsRemoteCoopClient)
                return;

            if (_stationNetworkState != null)
            {
                _stationNetworkState.PublishAuthoritativeState(force);
                return;
            }

#if LS_HAS_NGO
            CoopStationNetworkState active = CoopStationNetworkState.ActiveState;
            if (active != null)
                active.PublishAuthoritativeState(force);
#endif
        }

        internal void NotifySupplyBoxStateChanged()
        {
            if (_isDestroying || IsRemoteCoopClient)
                return;
            PublishStationNetworkState(force: true);
        }

        internal void NotifyArenaTrapStateChanged(CoopArenaTrapInteractable trap, bool forceImmediate)
        {
            if (_isDestroying || IsRemoteCoopClient)
                return;
            PublishStationNetworkState(force: forceImmediate);
        }

        private void HandleStationPowerOnlineReplicated(bool online, bool isInitialSync)
        {
            if (!IsRemoteCoopClient)
                return;
            ApplyAuthoritativePowerGridState(online, isInitialSync);
        }

        private void HandleStationUnlockedZonesMaskReplicated(uint mask, bool isInitialSync)
        {
            if (!IsRemoteCoopClient)
                return;

            for (int i = 0; i < _zoneDoors.Count; i++)
            {
                CoopZoneDoor door = _zoneDoors[i];
                if (door == null)
                    continue;

                int bit = Escrow != null
                    ? Escrow.RegisterOrResolveZoneBit(door.ZoneId)
                    : (CoopStationZoneMaskCodec.TryGetCanonicalBit(door.ZoneId, out int canonical) ? canonical : -1);
                bool unlocked = bit >= 0 && CoopStationZoneMaskCodec.IsBitSet(mask, bit);
                if (unlocked)
                    ApplyAuthoritativeUnlockedZoneFromNetwork(door.ZoneId, door, isInitialSync);
                else if (door.IsUnlocked)
                {
                    door.ResetLockState();
                    _unlockedZones.Remove(door.ZoneId);
                }
            }

            for (int bit = 0; bit < CoopStationZoneMaskCodec.MaxZoneBits; bit++)
            {
                if (!CoopStationZoneMaskCodec.IsBitSet(mask, bit))
                    continue;

                if (CoopStationZoneMaskCodec.TryGetCanonicalZoneId(bit, out ZoneId canonicalZone))
                    _unlockedZones.Add(canonicalZone);
            }
        }

        internal void ApplyAuthoritativePowerGridState(bool online, bool isInitialSync)
        {
            Escrow?.SetAuthoritativePowerGridOnline(online);
            bool changed = _lastReplicatedPowerGridOnline != online;
            _lastReplicatedPowerGridOnline = online;

            ApplyPowerGridLighting(online: online, blackout: Phase == MatchPhase.BlackoutWave, instant: isInitialSync);
            if (changed || isInitialSync)
                PowerGridChanged?.Invoke(online);

            if (!isInitialSync && changed && online)
            {
                SetBanner("POWER GRID ONLINE — PERKS & OVERCLOCK ENABLED", 3.5f);
                CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                if (audio != null && audio.Catalog != null)
                    audio.PlayStationCue(audio.Catalog.PowerGridOnlineClips, GetLocalAudioCueOrigin());
            }
        }

        internal void ApplyAuthoritativeUnlockedZoneFromNetwork(ZoneId zoneId, CoopZoneDoor door, bool isInitialSync)
        {
            bool wasAlreadyUnlocked = _unlockedZones.Contains(zoneId) && (door == null || door.IsUnlocked);
            _unlockedZones.Add(zoneId);
            Escrow?.SyncAuthoritativeUnlockedZone(zoneId);
            if (door != null)
                door.ApplyAuthoritativeState(true);

            if (!isInitialSync && !wasAlreadyUnlocked)
            {
                string displayName = door != null && !string.IsNullOrEmpty(door.ZoneDisplayName)
                    ? door.ZoneDisplayName
                    : zoneId.Value;
                SetBanner($"{displayName.ToUpperInvariant()} UNLOCKED", 2.5f);

                CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                if (audio != null && audio.Catalog != null)
                {
                    Vector3 cuePos = door != null ? door.transform.position : GetLocalAudioCueOrigin();
                    audio.PlayStationCue(audio.Catalog.DoorUnlockClips, cuePos);
                }
            }
        }

        private void BindBootstrapEvents()
        {
            CoopNetworkBootstrap bootstrap = CoopNetworkBootstrap.Instance;
            if (ReferenceEquals(_observedBootstrap, bootstrap))
                return;

            UnbindBootstrapEvents();
            if (bootstrap != null)
            {
                _observedBootstrap = bootstrap;
                _observedBootstrap.SessionStateChanged += HandleBootstrapSessionStateChanged;
                _observedBootstrap.HostDroppedLocally += HandleBootstrapHostDroppedLocally;
            }
        }

        private void UnbindBootstrapEvents()
        {
            if (_observedBootstrap != null)
            {
                _observedBootstrap.SessionStateChanged -= HandleBootstrapSessionStateChanged;
                _observedBootstrap.HostDroppedLocally -= HandleBootstrapHostDroppedLocally;
                _observedBootstrap = null;
            }
        }

        private void HandleBootstrapHostDroppedLocally(string reason)
        {
            _sessionResilienceController?.HandleHostDroppedLocally(reason);
        }

        private void HandleBootstrapSessionStateChanged(CoopNetworkSessionState nextState)
        {
            if (_observedBootstrap == null)
                return;

            if (nextState == CoopNetworkSessionState.Idle)
            {
                _remotePlayerManager?.DespawnAll();
                _zombiePoolManager?.RecycleAllPuppets();
                if (!_ownsTransportLifetime && Transport != null)
                {
                    UnbindTransport();
                    Transport = null;
                    _snapshotBroadcaster?.ResetMetrics();
                    _snapshotBroadcaster?.ClearRemotePlayers();
                    _snapshotReceiver?.ResetState();
                }
                return;
            }

            if ((nextState == CoopNetworkSessionState.HostRunning ||
                 nextState == CoopNetworkSessionState.ClientConnecting ||
                 nextState == CoopNetworkSessionState.ClientConnected ||
                 nextState == CoopNetworkSessionState.SoloLoopback) &&
                _observedBootstrap.ActiveTransport != null &&
                !ReferenceEquals(Transport, _observedBootstrap.ActiveTransport))
            {
                BindTransport(_observedBootstrap.ActiveTransport, ownTransportLifetime: false);
            }
        }

        public void SubmitReliableCommand(CoopReliableCommandKind kind, ReadOnlySpan<byte> body)
        {
            if (Transport == null || !Transport.IsConnected)
                return;

            long seq = ++_commandCounter;
            byte slot = (byte)Mathf.Clamp(Transport.LocalPlayerSlot > 0 ? Transport.LocalPlayerSlot : LocalPlayerId.Slot, 1, CoopSnapshotCodec.MaxPlayers);
            CoopTransportFrameCodec.EncodeCommandEnvelope(kind, slot, seq, body, _commandTxBuffer, out int totalBytes);
            Transport.SendReliableCommand(new ReadOnlySpan<byte>(_commandTxBuffer, 0, totalBytes));
        }

        private void DrainInboundReliableCommands()
        {
            if (Transport == null)
                return;

            while (Transport.TryDequeueReliableCommand(_commandRxBuffer, out int bytesRead, out ulong senderClientId))
            {
                if (bytesRead <= 0)
                    continue;

                var span = new ReadOnlySpan<byte>(_commandRxBuffer, 0, bytesRead);
                if (!CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader header, out ReadOnlySpan<byte> body))
                    continue;

                if (header.Kind == CoopReliableCommandKind.Fire ||
                    header.Kind == CoopReliableCommandKind.HitConfirm ||
                    header.Kind == CoopReliableCommandKind.LimbSever ||
                    header.Kind == CoopReliableCommandKind.ArcChainVfx)
                {
                    LastInboundCommandSequence = header.CommandSequence;
                    InboundCommandsProcessed++;
                    _weaponNetworkBridge?.HandleInboundReliableCommand(senderClientId, in header, body);
                }
                else if (header.Kind == CoopReliableCommandKind.EconomyTransactionRequest ||
                         header.Kind == CoopReliableCommandKind.EconomyTransactionReceipt ||
                         header.Kind == CoopReliableCommandKind.EconomyLedgerSync)
                {
                    LastInboundCommandSequence = header.CommandSequence;
                    InboundCommandsProcessed++;
                    _economyNetworkAdapter?.HandleInboundReliableCommand(senderClientId, in header, body);
                }
                else if (header.Kind == CoopReliableCommandKind.EscrowSpend && Transport.IsHost)
                {
                    if (senderClientId != Transport.LocalClientId
                        && (!Transport.TryGetAssignedSlot(senderClientId, out int authSlot) || authSlot != header.PlayerSlot))
                    {
                        continue;
                    }

                    LastInboundCommandSequence = header.CommandSequence;
                    InboundCommandsProcessed++;

                    if (header.PlayerSlot >= 1
                        && header.PlayerSlot <= CoopSnapshotCodec.MaxPlayers
                        && header.CommandSequence > 0L
                        && CoopTransportFrameCodec.TryDecodeEscrowSpendBody(body, out int amountSp))
                    {
                        var cmdId = new CommandId(header.PlayerSlot, header.CommandSequence);
                        var playerId = new MatchPlayerId(header.PlayerSlot);
                        if (Escrow != null && Escrow.HasPlayer(playerId))
                        {
                            TransactionResult tx = Escrow.SpendSignalPoints(cmdId, playerId, amountSp);
                            if (tx.Succeeded)
                                _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot();
                        }
                    }
                }
                else
                {
                    LastInboundCommandSequence = header.CommandSequence;
                    InboundCommandsProcessed++;
                }
            }
        }

        private void HandleTransportPeerConnected(CoopTransportPeerEvent evt)
        {
            if (evt.IsLocalClient || (Transport != null && evt.ClientId == Transport.LocalClientId && Transport.IsHost))
                return;

            int slot = Mathf.Clamp(evt.AssignedSlot > 0 ? evt.AssignedSlot : 2, 1, CoopSnapshotCodec.MaxPlayers);
            _connectedPeerSlots[evt.ClientId] = slot;

            Vector3 peerSpawn = new Vector3((slot - 2.5f) * 1.6f, 0.05f, -4.0f);
            float peerYaw = 0f;
#if LS_HAS_NGO
            if (Transport != null && Transport.IsHost)
            {
                Unity.Netcode.NetworkManager nm = _observedBootstrap != null && _observedBootstrap.NetworkManager != null
                    ? _observedBootstrap.NetworkManager
                    : Unity.Netcode.NetworkManager.Singleton;
                if (nm != null &&
                    nm.ConnectedClients != null &&
                    nm.ConnectedClients.TryGetValue(evt.ClientId, out Unity.Netcode.NetworkClient netClient) &&
                    netClient != null &&
                    netClient.PlayerObject != null)
                {
                    peerSpawn = netClient.PlayerObject.transform.position;
                    peerYaw = netClient.PlayerObject.transform.eulerAngles.y;
                    _snapshotBroadcaster?.RegisterRemotePlayer(slot, netClient.PlayerObject.transform);
                }
            }
#endif
            if (Transport != null && Transport.IsHost)
                _hostMovementAuthority.RegisterSlot(slot, new Vec3(peerSpawn.x, peerSpawn.y, peerSpawn.z), peerYaw, floorHeightY: 0f);
            _remotePlayerManager?.SetLocalPlayerSlot(ResolveLocalPlayerSlot());

            var playerId = new MatchPlayerId(slot);
            if (Escrow != null && !Escrow.HasPlayer(playerId))
                Escrow.RegisterPlayer(playerId, startingSp: 500, isSoloMatch: false);

            if (Catalog != null && !_remotePlayerLoadouts.ContainsKey(slot))
                _remotePlayerLoadouts[slot] = new CoopWeaponLoadout(Catalog);

            _reviveNetworkController?.RegisterSlot(slot);
            _sessionResilienceController?.RegisterSlot(slot);

            _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot(force: true);
            PublishStationNetworkState(force: true);

            int totalPlayers = Mathf.Clamp(1 + _connectedPeerSlots.Count, 1, CoopSnapshotCodec.MaxPlayers);
            WaveDirector?.OnPlayerConnected(totalPlayers);
            _sessionResilienceController?.PublishAllAuthoritativeState(force: true);
            ShowRewardToast($"SQUAD MEMBER P{slot} CONNECTED");
            PlayerPeerConnected?.Invoke(evt);
        }

        public CoopEconomyTransactionReceipt ExecuteAuthoritativeEconomyAction(
            CommandId commandId,
            MatchPlayerId playerId,
            CoopEconomyActionType actionType,
            int targetId,
            int auxParam = 0)
        {
            if (Escrow == null)
            {
                return new CoopEconomyTransactionReceipt(
                    commandId,
                    (byte)actionType,
                    targetId,
                    (byte)playerId.Slot,
                    TransactionStatus.InvalidState,
                    0,
                    0,
                    0,
                    0,
                    0,
                    0u);
            }

            TransactionResult tx;
            int auxResult = 0;

            switch (actionType)
            {
                case CoopEconomyActionType.SpendSignalPoints:
                    tx = Escrow.SpendSignalPoints(commandId, playerId, targetId);
                    break;

                case CoopEconomyActionType.SpendSalvage:
                    tx = Escrow.SpendSalvage(commandId, playerId, targetId);
                    break;

                case CoopEconomyActionType.UnlockZoneDoor:
                {
                    CoopZoneDoor door = null;
                    _zoneDoorsByTargetId.TryGetValue(targetId, out door);
                    ZoneId zoneId = door != null ? door.ZoneId : new ZoneId("zone_" + targetId);
                    int costSp = door != null ? door.CostSp : (auxParam > 0 ? auxParam : CoopEconomyEscrow.DefaultZoneDoorCostSp);
                    tx = Escrow.UnlockZoneDoor(commandId, playerId, zoneId, costSp);
                    if (tx.Succeeded)
                    {
                        _unlockedZones.Add(zoneId);
                        if (door != null)
                        {
                            door.ApplyAuthoritativeUnlock();
                            if (playerId.Slot == LocalPlayerId.Slot)
                                SetBanner($"{door.ZoneDisplayName.ToUpperInvariant()} UNLOCKED", 2.5f);
                        }
                    }
                    break;
                }

                case CoopEconomyActionType.ActivatePowerGrid:
                {
                    int costSp = auxParam > 0 ? auxParam : BalanceCatalog.GeneratorActivationCostSp;
                    tx = Escrow.ActivatePowerGrid(commandId, playerId, costSp);
                    if (tx.Succeeded)
                    {
                        _lastReplicatedPowerGridOnline = true;
                        ApplyPowerGridLighting(online: true, blackout: Phase == MatchPhase.BlackoutWave);
                        PowerGridChanged?.Invoke(true);
                    }
                    break;
                }

                case CoopEconomyActionType.PurchasePerk:
                    tx = targetId >= 0 && targetId <= (int)PerkType.DeadEye
                        ? Escrow.PurchasePerk(commandId, playerId, (PerkType)targetId)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    if (tx.Succeeded && playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                    {
                        _localPlayer.RefreshPerkStats();
                        _localPlayer.BeginPerkDrinkPresentation((PerkType)targetId);
                    }
                    break;

                case CoopEconomyActionType.PurchaseOverclock:
                {
                    OverclockTier targetTier = targetId >= (int)OverclockTier.Tier1 && targetId <= (int)OverclockTier.Tier3
                        ? (OverclockTier)targetId
                        : OverclockTier.Tier0;
                    CoopWeaponLoadout loadout = ResolveAuthoritativeLoadoutForSlot(playerId.Slot);
                    OverclockTier currentTier = loadout?.ActiveSlot != null
                        ? loadout.ActiveSlot.OverclockTier
                        : (OverclockTier)Mathf.Clamp(auxParam, 0, (int)OverclockTier.Tier3);
                    tx = targetTier != OverclockTier.Tier0
                        ? Escrow.PurchaseOverclockForSlot(commandId, playerId, currentTier, targetTier)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    if (tx.Succeeded)
                    {
                        loadout?.SetActiveOverclockTier(targetTier);
                        if (playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                            _localPlayer.OnActiveWeaponUpgraded();
                    }
                    break;
                }

                case CoopEconomyActionType.PurchaseAmmoMod:
                {
                    AmmoModType mod = targetId > (int)AmmoModType.None && targetId <= (int)AmmoModType.ArmorShred
                        ? (AmmoModType)targetId
                        : AmmoModType.None;
                    CoopWeaponLoadout loadout = ResolveAuthoritativeLoadoutForSlot(playerId.Slot);
                    AmmoModType currentMod = loadout?.ActiveSlot != null
                        ? loadout.ActiveSlot.AmmoMod
                        : (AmmoModType)Mathf.Clamp(auxParam, 0, (int)AmmoModType.ArmorShred);
                    tx = mod != AmmoModType.None
                        ? Escrow.PurchaseAmmoModForSlot(commandId, playerId, currentMod, mod)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    if (tx.Succeeded)
                    {
                        loadout?.SetActiveAmmoMod(mod);
                        if (playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                            _localPlayer.OnActiveWeaponUpgraded();
                    }
                    break;
                }

                case CoopEconomyActionType.PurchaseArmorPlates:
                {
                    float currentArmor = playerId.Slot == LocalPlayerId.Slot && _localPlayer != null
                        ? _localPlayer.CurrentArmor
                        : Mathf.Clamp(auxParam, 0f, BalanceCatalog.MaxArmorPoints);
                    tx = Escrow.PurchaseArmorPlates(commandId, playerId, currentArmor, out float newArmor);
                    auxResult = Mathf.RoundToInt(newArmor);
                    if (tx.Succeeded && playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                        _localPlayer.SetArmor(newArmor);
                    break;
                }

                case CoopEconomyActionType.CraftLethalEquipment:
                    tx = targetId >= 0 && targetId <= (int)LethalEquipmentType.Molotov
                        ? Escrow.CraftLethalEquipment(commandId, playerId, (LethalEquipmentType)targetId)
                        : new TransactionResult(TransactionStatus.InvalidState);
                    break;

                case CoopEconomyActionType.ConsumeLethalEquipment:
                {
                    TransactionStatus status = Escrow.TryConsumeLethalEquipment(commandId, playerId, out LethalEquipmentType consumed);
                    tx = new TransactionResult(status);
                    auxResult = (int)consumed;
                    break;
                }

                case CoopEconomyActionType.CraftNoiseDecoy:
                    tx = Escrow.CraftNoiseDecoy(commandId, playerId);
                    break;

                case CoopEconomyActionType.ConsumeNoiseDecoy:
                    tx = new TransactionResult(Escrow.TryConsumeNoiseDecoy(commandId, playerId));
                    break;

                case CoopEconomyActionType.PurchaseSoloSelfRevive:
                    tx = Escrow.PurchaseSoloSelfRevive(commandId, playerId, IsSoloMatch);
                    break;

                case CoopEconomyActionType.ConsumeSoloSelfRevive:
                    tx = new TransactionResult(Escrow.TryConsumeSoloSelfRevive(commandId, playerId));
                    if (tx.Succeeded && playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                        _localPlayer.RestoreAfterRevive();
                    break;

                case CoopEconomyActionType.RepairBarricade:
                {
                    if (!_barricadeSocketByTargetId.TryGetValue(targetId, out SocketId sockId))
                    {
                        bool resolvedCanonical = false;
                        if (targetId >= 0 && CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(targetId, out SocketId byIndex))
                        {
                            sockId = byIndex;
                            resolvedCanonical = true;
                        }
                        else
                        {
                            for (int i = 0; i < CoopBarricadeSocketIndexMap.MaxTrackedBarricades; i++)
                            {
                                if (CoopBarricadeSocketIndexMap.TryGetCanonicalSocketId(i, out SocketId candidate) &&
                                    CoopEconomyTargetId.FromSocketId(candidate) == targetId)
                                {
                                    sockId = candidate;
                                    resolvedCanonical = true;
                                    break;
                                }
                            }
                        }

                        if (!resolvedCanonical)
                        {
                            tx = new TransactionResult(TransactionStatus.InvalidState);
                            break;
                        }
                    }

                    tx = Escrow.RepairBarricade(commandId, playerId, sockId, IsDoubleSignalActive);
                    if (tx.Succeeded)
                    {
                        auxResult = Escrow.GetBarricadePlanks(sockId);
                        if (_barricades.TryGetValue(sockId, out CoopBarricadeWindow win) && win != null)
                            win.ApplyAuthoritativePlankCount(auxResult, isInitialSync: false, ResolvePriorityAudio(), playRepairAudio: true);
                    }
                    break;
                }

                case CoopEconomyActionType.ActivateArenaTrap:
                {
                    CoopArenaTrapInteractable trap = targetId >= 0 && targetId < _arenaTraps.Count ? _arenaTraps[targetId] : null;
                    if (trap != null && trap.State != ArenaTrapState.Idle)
                    {
                        tx = new TransactionResult(TransactionStatus.TargetLocked);
                        break;
                    }
                    tx = Escrow.ActivateArenaTrap(commandId, playerId, IsPowerSurgeActive);
                    if (tx.Succeeded && trap != null)
                    {
                        trap.BeginActive(playerId.Slot);
                        ResolvePriorityAudio()?.PlayTrapActivation(trap.HazardCenter.position);
                    }
                    break;
                }

                case CoopEconomyActionType.BuyWallWeapon:
                {
                    WeaponId weaponId = CoopWeaponIndexMap.FromByte((byte)(targetId & 0x07));
                    if (!Catalog.Weapons.TryGetValue(weaponId, out WeaponSpec spec))
                    {
                        tx = new TransactionResult(TransactionStatus.InvalidState);
                        break;
                    }
                    CoopWeaponLoadout loadout = ResolveAuthoritativeLoadoutForSlot(playerId.Slot);
                    int slotIdx = loadout != null ? loadout.FindSlotIndex(weaponId) : -1;
                    bool owned = slotIdx >= 0;
                    OverclockTier tier = owned ? loadout.GetSlot(slotIdx).OverclockTier : OverclockTier.Tier0;
                    int cost = owned
                        ? BalanceCatalog.GetOverclockWallAmmoCostSp(tier, spec.WallBuyCostSp)
                        : spec.WallBuyCostSp;
                    tx = Escrow.SpendSignalPoints(commandId, playerId, cost);
                    if (tx.Succeeded && loadout != null)
                    {
                        loadout.EquipOrBuyWeapon(spec, out _);
                        if (playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                            _localPlayer.OnWeaponAcquiredFromStation();
                    }
                    break;
                }

                case CoopEconomyActionType.RollSupplyBox:
                {
                    CoopWeaponLoadout loadout = ResolveAuthoritativeLoadoutForSlot(playerId.Slot);
                    if (SupplyBox == null || loadout == null)
                    {
                        tx = Escrow.SpendSignalPoints(commandId, playerId, BalanceCatalog.SupplyBoxCostSp);
                        break;
                    }

                    int unlockedAnchors = auxParam > 0
                        ? auxParam
                        : (_activeSupplyBox != null && _activeSupplyBox.Anchors != null && _activeSupplyBox.Anchors.Length > 0
                            ? GetUnlockedSupplyBoxAnchorIndices(_activeSupplyBox.Anchors, _unlockedAnchorIndicesBuffer)
                            : 1);
                    SupplyBoxBeginRollResult roll = SupplyBox.TryBeginRoll(
                        commandId,
                        playerId,
                        loadout,
                        unlockedAnchors,
                        NextHostCommandId());
                    tx = new TransactionResult(
                        roll.Status,
                        signalPointsDelta: roll.Succeeded ? (roll.SignalPointsRefunded - roll.SignalPointsCharged) : 0);
                    auxResult = roll.TriggeredRelocation ? 1 : 0;
                    break;
                }

                case CoopEconomyActionType.ClaimSupplyBox:
                {
                    if (SupplyBox != null &&
                        SupplyBox.State == SupplyBoxState.Claimable &&
                        SupplyBox.HasLockedRoller &&
                        SupplyBox.LockedRollerId != playerId)
                    {
                        tx = new TransactionResult(TransactionStatus.TargetLocked);
                        break;
                    }

                    CoopWeaponLoadout loadout = ResolveAuthoritativeLoadoutForSlot(playerId.Slot);
                    if (SupplyBox != null && loadout != null && SupplyBox.TryClaim(playerId, loadout, out WeaponSpec claimed))
                    {
                        tx = new TransactionResult(TransactionStatus.Committed);
                        auxResult = CoopWeaponIndexMap.ToByte(claimed.Id);
                        if (playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                            _localPlayer.OnWeaponAcquiredFromStation();
                    }
                    else
                    {
                        tx = new TransactionResult(TransactionStatus.InvalidState);
                    }
                    break;
                }

                case CoopEconomyActionType.ReviveTeammate:
                    tx = targetId >= 1 && targetId <= CoopSnapshotCodec.MaxPlayers
                        ? Escrow.RevivePlayer(commandId, playerId, new MatchPlayerId(targetId))
                        : new TransactionResult(TransactionStatus.InvalidState);
                    if (tx.Succeeded && targetId == LocalPlayerId.Slot && _localPlayer != null)
                        _localPlayer.RestoreAfterRevive();
                    break;

                case CoopEconomyActionType.ClaimQuestWonderWeapon:
                {
                    CoopWeaponLoadout loadout = ResolveAuthoritativeLoadoutForSlot(playerId.Slot);
                    var arcId = new WeaponId(BalanceCatalog.ArcDisruptorWeaponId);
                    if (SupplyBox != null && loadout != null)
                    {
                        TransactionStatus questStatus = SupplyBox.TryAwardQuestWeapon(
                            commandId,
                            playerId,
                            arcId,
                            loadout,
                            out bool wasRefill);
                        tx = new TransactionResult(questStatus);
                        if (questStatus == TransactionStatus.Committed)
                        {
                            auxResult = CoopWeaponIndexMap.ToByte(arcId);
                            if (!wasRefill && _questArcDropPickup != null)
                                _questArcDropPickup.MarkClaimed();
                            if (playerId.Slot == LocalPlayerId.Slot && _localPlayer != null)
                                _localPlayer.OnWeaponAcquiredFromStation();
                        }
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

            if (tx.Succeeded)
                PublishStationNetworkState(force: true);

            int sp = Escrow.TryGetPlayer(playerId, out PlayerMatchLedger ledger) ? ledger.SignalPoints : 0;
            int salvage = ledger != null ? ledger.Salvage : 0;

            return new CoopEconomyTransactionReceipt(
                commandId,
                (byte)actionType,
                targetId,
                (byte)playerId.Slot,
                tx.Status,
                tx.SignalPointsDelta,
                tx.SalvageDelta,
                sp,
                salvage,
                auxResult,
                Escrow.LedgerRevision);
        }

        internal void ApplyAuthoritativeEconomyReceipt(in CoopEconomyTransactionReceipt receipt)
        {
            if (!IsRemoteCoopClient)
                return;

            var action = (CoopEconomyActionType)receipt.ActionType;
            bool isLocalActor = receipt.PlayerSlot == LocalPlayerId.Slot;

            if (!receipt.Succeeded)
            {
                if (isLocalActor)
                {
                    ShowInsufficientFundsToast(receipt.Status, 0);
                    ResolvePriorityAudio()?.PlayUiDeniedCue();
                }
                return;
            }

            switch (action)
            {
                case CoopEconomyActionType.UnlockZoneDoor:
                    if (_zoneDoorsByTargetId.TryGetValue(receipt.TargetId, out CoopZoneDoor door) && door != null)
                    {
                        door.ApplyAuthoritativeUnlock();
                        _unlockedZones.Add(door.ZoneId);
                        Escrow?.SyncAuthoritativeUnlockedZone(door.ZoneId);
                        SetBanner($"{door.ZoneDisplayName.ToUpperInvariant()} UNLOCKED", 2.5f);
                        CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                        if (audio != null && audio.Catalog != null)
                            audio.PlayStationCue(audio.Catalog.DoorUnlockClips, GetLocalAudioCueOrigin());
                    }
                    break;

                case CoopEconomyActionType.ActivatePowerGrid:
                    Escrow?.SetAuthoritativePowerGridOnline(true);
                    if (!_lastReplicatedPowerGridOnline)
                    {
                        _lastReplicatedPowerGridOnline = true;
                        ApplyPowerGridLighting(online: true, blackout: Phase == MatchPhase.BlackoutWave);
                        PowerGridChanged?.Invoke(true);
                        SetBanner("POWER GRID ONLINE — PERKS & OVERCLOCK ENABLED", 3.5f);
                        CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                        if (audio != null && audio.Catalog != null)
                            audio.PlayStationCue(audio.Catalog.PowerGridOnlineClips, GetLocalAudioCueOrigin());
                    }
                    break;

                case CoopEconomyActionType.PurchasePerk:
                    if (isLocalActor && _localPlayer != null)
                    {
                        _localPlayer.RefreshPerkStats();
                        if (receipt.TargetId >= 0 && receipt.TargetId <= (int)PerkType.DeadEye)
                            _localPlayer.BeginPerkDrinkPresentation((PerkType)receipt.TargetId);
                        PlayStationPurchaseCue(GetLocalAudioCueOrigin());
                    }
                    break;

                case CoopEconomyActionType.PurchaseOverclock:
                    if (isLocalActor && _localPlayer != null && receipt.TargetId >= (int)OverclockTier.Tier1 && receipt.TargetId <= (int)OverclockTier.Tier3)
                    {
                        _localPlayer.Loadout?.SetActiveOverclockTier((OverclockTier)receipt.TargetId);
                        _localPlayer.OnActiveWeaponUpgraded();
                        ResolvePriorityAudio()?.PlayOverclockUpgrade(_localPlayer.transform.position);
                    }
                    break;

                case CoopEconomyActionType.PurchaseAmmoMod:
                    if (isLocalActor && _localPlayer != null && receipt.TargetId > (int)AmmoModType.None && receipt.TargetId <= (int)AmmoModType.ArmorShred)
                    {
                        _localPlayer.Loadout?.SetActiveAmmoMod((AmmoModType)receipt.TargetId);
                        _localPlayer.OnActiveWeaponUpgraded();
                        PlayStationPurchaseCue(_localPlayer.transform.position);
                    }
                    break;

                case CoopEconomyActionType.PurchaseArmorPlates:
                    if (isLocalActor && _localPlayer != null)
                    {
                        _localPlayer.SetArmor(receipt.AuxResultData > 0 ? receipt.AuxResultData : BalanceCatalog.MaxArmorPoints);
                        ResolvePriorityAudio()?.PlayArmorPlatePickup(_localPlayer.transform.position);
                    }
                    break;

                case CoopEconomyActionType.BuyWallWeapon:
                case CoopEconomyActionType.ClaimSupplyBox:
                case CoopEconomyActionType.ClaimQuestWonderWeapon:
                    if (_questArcDropPickup != null && action == CoopEconomyActionType.ClaimQuestWonderWeapon)
                        _questArcDropPickup.MarkClaimed();
                    if (isLocalActor && _localPlayer != null)
                    {
                        int weaponIdx = action == CoopEconomyActionType.BuyWallWeapon ? receipt.TargetId : receipt.AuxResultData;
                        WeaponId wpnId = CoopWeaponIndexMap.FromByte((byte)(weaponIdx & 0x07));
                        if (Catalog != null && Catalog.Weapons.TryGetValue(wpnId, out WeaponSpec spec))
                        {
                            _localPlayer.Loadout?.EquipOrBuyWeapon(spec, out _);
                            _localPlayer.OnWeaponAcquiredFromStation();
                            PlayStationPurchaseCue(_localPlayer.transform.position);
                        }
                    }
                    break;

                case CoopEconomyActionType.RepairBarricade:
                    if (_barricadeSocketByTargetId.TryGetValue(receipt.TargetId, out SocketId sock) &&
                        _barricades.TryGetValue(sock, out CoopBarricadeWindow win) &&
                        win != null &&
                        Escrow != null)
                    {
                        if (receipt.AuxResultData > 0)
                            Escrow.SetAuthoritativeBarricadePlanks(sock, receipt.AuxResultData);
                        int planks = receipt.AuxResultData > 0 ? receipt.AuxResultData : Escrow.GetBarricadePlanks(sock);
                        win.ApplyAuthoritativePlankCount(planks, isInitialSync: false, ResolvePriorityAudio(), playRepairAudio: true);
                    }
                    break;

                case CoopEconomyActionType.ActivateArenaTrap:
                    if (receipt.TargetId >= 0 && receipt.TargetId < _arenaTraps.Count && _arenaTraps[receipt.TargetId] != null)
                        _arenaTraps[receipt.TargetId].BeginActive(receipt.PlayerSlot);
                    break;

                case CoopEconomyActionType.ConsumeSoloSelfRevive:
                case CoopEconomyActionType.ReviveTeammate:
                    if (_localPlayer != null &&
                        ((action == CoopEconomyActionType.ConsumeSoloSelfRevive && isLocalActor) ||
                         (action == CoopEconomyActionType.ReviveTeammate && receipt.TargetId == LocalPlayerId.Slot)))
                    {
                        _localPlayer.RestoreAfterRevive();
                    }
                    break;
            }
        }

        internal void OnAuthoritativeLedgerSynced()
        {
            if (Escrow != null && Escrow.PowerGridOnline != _lastReplicatedPowerGridOnline)
            {
                _lastReplicatedPowerGridOnline = Escrow.PowerGridOnline;
                ApplyPowerGridLighting(_lastReplicatedPowerGridOnline, Phase == MatchPhase.BlackoutWave);
                PowerGridChanged?.Invoke(_lastReplicatedPowerGridOnline);
            }

            _localPlayer?.RefreshPerkStats();
        }

        private CoopWeaponLoadout ResolveAuthoritativeLoadoutForSlot(int slot)
        {
            if (slot == LocalPlayerId.Slot && _localPlayer != null && _localPlayer.Loadout != null)
                return _localPlayer.Loadout;

            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers || Catalog == null)
                return null;

            if (!_remotePlayerLoadouts.TryGetValue(slot, out CoopWeaponLoadout loadout))
            {
                loadout = new CoopWeaponLoadout(Catalog);
                _remotePlayerLoadouts[slot] = loadout;
            }
            return loadout;
        }

        private void HandleTransportPeerDisconnected(CoopTransportPeerEvent evt)
        {
            LastDisconnectEvent = evt;
            TotalDisconnectEventsHandled++;

            bool isLocalClientLost = evt.IsLocalClient
                || (Transport != null && !Transport.IsHost && (evt.ClientId == 0UL || evt.ClientId == Transport.LocalClientId));
            if (isLocalClientLost)
            {
                bool isUnexpectedHostDropReason =
                    evt.DisconnectReason == CoopDisconnectReason.HostShutdown ||
                    evt.DisconnectReason == CoopDisconnectReason.HeartbeatTimeout ||
                    evt.DisconnectReason == CoopDisconnectReason.TransportFailure ||
                    evt.DisconnectReason == CoopDisconnectReason.GracefulDisconnect;
                bool notIntentionalShutdown = _observedBootstrap == null ||
                    _observedBootstrap.SessionState != CoopNetworkSessionState.ShuttingDown;

                _connectedPeerSlots.Clear();
                _hostMovementAuthority.ResetAll();
                _snapshotBroadcaster?.ClearRemotePlayers();
                _snapshotReceiver?.ResetState();
                _remotePlayerManager?.DespawnAll();
                _zombiePoolManager?.RecycleAllPuppets();
                WaveDirector?.OnPlayerDisconnected(1);
                string localMsg = evt.DisconnectReason == CoopDisconnectReason.HostShutdown
                    ? "HOST ENDED SESSION"
                    : "CONNECTION LOST";
                SetBanner(localMsg, 4.0f);
                ShowRewardToast(localMsg);
                _spectatorCamera?.Deactivate();
                _reviveNetworkController?.ResetSession();
                ResetCombatFeedbackAndVfxPools();

                if (isUnexpectedHostDropReason && notIntentionalShutdown)
                    _sessionResilienceController?.HandleHostDroppedLocally(evt.DetailReason);
            }
            else
            {
                _connectedPeerSlots.Remove(evt.ClientId);
                int slot = evt.AssignedSlot;
                if (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers)
                {
                    if (slot != ResolveLocalPlayerSlot())
                        _remotePlayerManager?.DespawnRemotePlayer(slot);
                    if (slot != LocalPlayerId.Slot)
                    {
                        _hostMovementAuthority.UnregisterSlot(slot);
                        _snapshotBroadcaster?.UnregisterRemotePlayer(slot);
                        _weaponNetworkBridge?.OnPeerDisconnected(slot);
                        _remotePlayerLoadouts.Remove(slot);
                    }
                }

                if (_sessionResilienceController != null)
                {
                    _sessionResilienceController.HandleClientDropped(evt.ClientId, evt.AssignedSlot);
                }
                else
                {
                    if (slot >= 1 && slot <= CoopSnapshotCodec.MaxPlayers && slot != LocalPlayerId.Slot)
                    {
                        var playerId = new MatchPlayerId(slot);
                        _reviveNetworkController?.HandleSlotDisconnected(slot);
                        SupplyBox?.OnRollerDisconnected(playerId);
                        _questArcDropPickup?.ReleasePendingClaimLockForSlot(slot);
                        if (Escrow != null && Escrow.HasPlayer(playerId))
                            Escrow.UnregisterPlayer(playerId);
                        _economyNetworkAdapter?.PublishAuthoritativeLedgerSnapshot(force: true);
                        PublishStationNetworkState(force: true);
                    }

                    int remainingPlayers = Mathf.Clamp(1 + _connectedPeerSlots.Count, 1, CoopSnapshotCodec.MaxPlayers);
                    WaveDirector?.OnPlayerDisconnected(remainingPlayers);
                }

                int remainingConnected = Mathf.Clamp(1 + _connectedPeerSlots.Count, 1, CoopSnapshotCodec.MaxPlayers);
                if (WaveDirector != null && WaveDirector.PlayerCount > remainingConnected)
                    WaveDirector.OnPlayerDisconnected(remainingConnected);

                string remoteMsg = evt.DisconnectReason == CoopDisconnectReason.HeartbeatTimeout
                    ? "SQUAD MEMBER TIMED OUT"
                    : (evt.DisconnectReason == CoopDisconnectReason.TransportFailure
                        ? "CONNECTION LOST"
                        : "SQUAD MEMBER DISCONNECTED");
                SetBanner(remoteMsg, 3.0f);
                ShowRewardToast(remoteMsg);
            }

            PlayerPeerDisconnected?.Invoke(evt);
        }

        private void HandleTransportPeerRejected(CoopTransportPeerEvent evt)
        {
            LastDisconnectEvent = evt;
            ShowRewardToast("CONNECTION REJECTED");
        }

        public int StepFixedNetworkSimulation(float dt)
        {
            TickFixedNetworkSimulation(dt);
            return _simClock.CurrentTick > 0u ? unchecked((int)_simClock.CurrentTick) : 0;
        }

        private void TickFixedNetworkSimulation(float dt)
        {
            if (!ReferenceEquals(_observedBootstrap, CoopNetworkBootstrap.Instance))
                BindBootstrapEvents();

            if (_observedBootstrap != null &&
                _observedBootstrap.ActiveTransport != null &&
                !ReferenceEquals(Transport, _observedBootstrap.ActiveTransport))
            {
                BindTransport(_observedBootstrap.ActiveTransport, ownTransportLifetime: false);
            }

            SyncLocalPlayerSlotFromTransport();

            using (CoopProfilerMarkers.HostTick.Auto())
            {
                _simClock.BeginFrame(dt);
                float fixedStep = (float)_simClock.FixedStepSeconds;

                while (_simClock.TryConsumeTick(out uint serverTick))
                {
                    bool isHost = Transport == null || Transport.IsHost;
                    if (isHost)
                    {
                        DrainInboundMovementInputs();

                        // Record up to 40 standing/crawler anatomical zombie hitboxes into LagCompensationBuffer (<= 200ms rewind)
                        LagCompValidator?.RecordHostTick(serverTick, _activeAgents);

                        _snapshotBroadcaster?.TickBroadcast(serverTick);
                    }
                    else if (_localPlayer != null &&
                             _localPlayer.PredictionController != null &&
                             _localPlayer.PredictionController.IsRemoteClientPredictionActive)
                    {
                        CoopMovementInputFrame inputFrame = _localPlayer.CaptureMovementInputFrame(
                            serverTick,
                            fixedStep,
                            consumeLatchedJump: true);
                        _localPlayer.PredictionController.RecordAndPredict(in inputFrame);
                        _localPlayer.PredictionController.SendRedundantInputsIfReady();
                    }

                    Transport?.Pump(fixedStep);
                    DrainInboundReliableCommands();
                    _snapshotReceiver?.PollIncomingSnapshots(_simClock.FixedStepSeconds);

                    if (Transport != null)
                    {
                        LatestTelemetry = _snapshotBroadcaster != null && isHost
                            ? _snapshotBroadcaster.GetBandwidthReport()
                            : Transport.GetTelemetry();
                    }
                }
            }
        }

        private void DrainInboundMovementInputs()
        {
            if (Transport == null || !Transport.IsHost)
                return;

            using (CoopProfilerMarkers.HostInputProcess.Auto())
            {
                while (Transport.TryDequeueRawInput(_inputRxBuffer, out int bytesRead, out ulong senderClientId))
                {
                    if (bytesRead <= 0)
                        continue;

                    int authenticatedSlot;
                    if (Transport.TryGetAssignedSlot(senderClientId, out int assignedSlot) &&
                        assignedSlot >= 1 &&
                        assignedSlot <= CoopSnapshotCodec.MaxPlayers)
                    {
                        authenticatedSlot = assignedSlot;
                    }
                    else if (_connectedPeerSlots.TryGetValue(senderClientId, out int mappedSlot) &&
                             mappedSlot >= 1 &&
                             mappedSlot <= CoopSnapshotCodec.MaxPlayers)
                    {
                        authenticatedSlot = mappedSlot;
                    }
                    else if (senderClientId == Transport.LocalClientId)
                    {
                        authenticatedSlot = LocalPlayerId.Slot;
                    }
                    else
                    {
                        continue;
                    }

                    if (!_hostMovementAuthority.IsSlotRegistered(authenticatedSlot))
                        _hostMovementAuthority.RegisterSlot(authenticatedSlot, default, 0f, floorHeightY: 0f);

                    var playerId = new MatchPlayerId(authenticatedSlot);
                    bool isDowned = false;
                    bool hasOverdrive = false;
                    if (Escrow != null && Escrow.HasPlayer(playerId))
                    {
                        PlayerMatchLedger ledger = Escrow.GetPlayer(playerId);
                        isDowned = ledger.IsDowned;
                        hasOverdrive = ledger.HasPerk(PerkType.Overdrive);
                    }

                    bool isBandaging = authenticatedSlot == LocalPlayerId.Slot && _localPlayer != null && _localPlayer.IsBandaging;
                    bool isBleeding = authenticatedSlot == LocalPlayerId.Slot && _localPlayer != null && _localPlayer.IsBleeding;
                    _hostMovementAuthority.SetAuthoritativeModifiers(
                        authenticatedSlot,
                        isDowned,
                        hasOverdrive,
                        IsPowerSurgeActive,
                        isBandaging);
                    _hostMovementAuthority.SetAuthoritativeBleeding(authenticatedSlot, isBleeding);

                    if (_hostMovementAuthority.ProcessRedundantInputPacket(
                        authenticatedSlot,
                        new ReadOnlySpan<byte>(_inputRxBuffer, 0, bytesRead),
                        out int framesApplied) &&
                        framesApplied > 0 &&
                        _hostMovementAuthority.TryGetAuthoritativeState(authenticatedSlot, out CoopPredictedState authState, out _))
                    {
#if LS_HAS_NGO
                        Unity.Netcode.NetworkManager nm = _observedBootstrap != null && _observedBootstrap.NetworkManager != null
                            ? _observedBootstrap.NetworkManager
                            : Unity.Netcode.NetworkManager.Singleton;
                        if (nm != null &&
                            nm.ConnectedClients != null &&
                            nm.ConnectedClients.TryGetValue(senderClientId, out Unity.Netcode.NetworkClient netClient) &&
                            netClient != null &&
                            netClient.PlayerObject != null)
                        {
                            Transform remoteTr = netClient.PlayerObject.transform;
                            remoteTr.position = new Vector3(authState.Position.X, authState.Position.Y, authState.Position.Z);
                            remoteTr.rotation = Quaternion.Euler(0f, authState.YawDeg, 0f);
                        }
#endif
                    }
                }
            }
        }

        private void DiscoverArenaEntities()
        {
            _spawnPoints.Clear();
            _spawnPoints.AddRange(FindObjectsByType<CoopZombieSpawnPoint>());
            SpawnNodeSelector?.ConfigureNodes(_spawnPoints);

            _barricades.Clear();
            _barricadeSocketByTargetId.Clear();
            CoopBarricadeWindow[] windows = FindObjectsByType<CoopBarricadeWindow>();
            for (int i = 0; i < windows.Length; i++)
                RegisterDynamicBarricade(windows[i]);

            _zoneDoors.Clear();
            _zoneDoorsByTargetId.Clear();
            CoopZoneDoor[] doors = FindObjectsByType<CoopZoneDoor>();
            for (int i = 0; i < doors.Length; i++)
                RegisterDynamicZoneDoor(doors[i]);

            RegisterSupplyBox(FindAnyObjectByType<CoopSupplyBoxInteractable>());

            for (int i = _arenaTraps.Count - 1; i >= 0; i--)
                UnregisterArenaTrap(_arenaTraps[i]);
            _arenaTraps.Clear();
            CoopArenaTrapInteractable[] traps = FindObjectsByType<CoopArenaTrapInteractable>();
            for (int i = 0; i < traps.Length; i++)
                RegisterArenaTrap(traps[i]);

            _stationNetworkState?.SyncStationsFromMatch(this, forceResync: true);

            InitializeInteriorReferencePoint();
        }

        private void InitializeInteriorReferencePoint()
        {
            if (_localPlayer != null
                && NavMesh.SamplePosition(_localPlayer.transform.position, out NavMeshHit playerHit, 3.0f, NavMesh.AllAreas)
                && IsPositionOnInteriorSideOfBarricades(playerHit.position))
            {
                _interiorReferencePoint = playerHit.position;
                _hasInteriorReferencePoint = true;
                return;
            }

            foreach (CoopBarricadeWindow win in _barricades.Values)
            {
                if (win == null)
                    continue;
                if (NavMesh.SamplePosition(win.InteriorPosition, out NavMeshHit winHit, 3.0f, NavMesh.AllAreas))
                {
                    _interiorReferencePoint = winHit.position;
                    _hasInteriorReferencePoint = true;
                    return;
                }
            }

            Vector3 defaultSpawn = new Vector3(0f, 0f, -4f);
            if (NavMesh.SamplePosition(defaultSpawn, out NavMeshHit defaultHit, 4.0f, NavMesh.AllAreas))
            {
                _interiorReferencePoint = defaultHit.position;
                _hasInteriorReferencePoint = true;
            }
        }

        private ICoopGameplayNoiseBridge ResolveGameplayNoiseBridge()
        {
            ICoopGameplayNoiseBridge bridge = GetComponent<ICoopGameplayNoiseBridge>()
                ?? GetComponentInChildren<ICoopGameplayNoiseBridge>(true);

            if (bridge == null && _localPlayer != null)
            {
                bridge = _localPlayer.GetComponent<ICoopGameplayNoiseBridge>()
                    ?? _localPlayer.GetComponentInChildren<ICoopGameplayNoiseBridge>(true);
            }

            if (bridge == null)
            {
                MonoBehaviour[] behaviours = FindObjectsByType<MonoBehaviour>();
                for (int i = 0; i < behaviours.Length; i++)
                {
                    if (behaviours[i] is ICoopGameplayNoiseBridge found)
                    {
                        bridge = found;
                        break;
                    }
                }
            }

            return bridge;
        }

        private void CacheFloodlightBaseIntensities()
        {
            if (_facilityFloodlights == null)
                return;
            for (int i = 0; i < _facilityFloodlights.Length && i < _floodlightBaseIntensities.Length; i++)
            {
                _floodlightBaseIntensities[i] = _facilityFloodlights[i] != null && _facilityFloodlights[i].intensity > 0.1f
                    ? _facilityFloodlights[i].intensity
                    : 45f;
            }
        }

        private void ApplyPowerGridLighting(bool online, bool blackout, bool instant = false)
        {
            _blackoutFlickerActive = online && blackout;
            _floodlightTargetScale = online ? (blackout ? 0.15f : 1.0f) : 0.0f;
            CurrentFogDensityTarget = blackout ? 0.032f : (online ? 0.012f : 0.018f);

            if (instant)
            {
                CurrentFloodlightIntensityScale = _floodlightTargetScale;
                RenderSettings.fogDensity = CurrentFogDensityTarget;
                ApplyFloodlightScale(CurrentFloodlightIntensityScale);
            }

            if (_powerOnlineSignifier != null)
                _powerOnlineSignifier.SetActive(online);
            if (_lightingController != null)
                _lightingController.SyncFromMatchState(blackout ? MatchPhase.BlackoutWave : Phase, online, instant ? 0f : ArenaLightingDomain.DefaultTransitionDurationSeconds);
        }

        private void UpdateLightingTransition(float dt)
        {
            if (_lightingController != null)
                return;
            float step = Mathf.Min(1f, dt / 1.25f);
            CurrentFloodlightIntensityScale = Mathf.MoveTowards(CurrentFloodlightIntensityScale, _floodlightTargetScale, step);
            RenderSettings.fogDensity = Mathf.MoveTowards(RenderSettings.fogDensity, CurrentFogDensityTarget, step * 0.02f);

            float effectiveScale = CurrentFloodlightIntensityScale;
            if (_blackoutFlickerActive)
                effectiveScale *= 0.75f + 0.25f * Mathf.Sin(Time.time * 19f);

            ApplyFloodlightScale(effectiveScale);
        }

        private void ApplyFloodlightScale(float scale)
        {
            if (_facilityFloodlights == null)
                return;

            bool anyEnabled = scale > 0.005f;
            for (int i = 0; i < _facilityFloodlights.Length; i++)
            {
                Light fl = _facilityFloodlights[i];
                if (fl == null)
                    continue;
                fl.enabled = anyEnabled;
                if (anyEnabled)
                {
                    float baseInt = i < _floodlightBaseIntensities.Length && _floodlightBaseIntensities[i] > 0.1f
                        ? _floodlightBaseIntensities[i]
                        : 45f;
                    fl.intensity = baseInt * scale;
                    fl.color = new Color(0.220f, 0.741f, 0.973f);
                }
            }
        }

        private CoopFragGrenadeThrowable AcquirePooledFrag()
        {
            for (int i = 0; i < _fragPool.Length; i++)
            {
                int idx = (_fragPoolCursor + i) % _fragPool.Length;
                if (_fragPool[idx] != null && !_fragPool[idx].gameObject.activeSelf)
                {
                    _fragPoolCursor = (idx + 1) % _fragPool.Length;
                    return _fragPool[idx];
                }
            }
            for (int i = 0; i < _fragPool.Length; i++)
            {
                if (_fragPool[i] == null)
                {
                    var go = new GameObject($"FragGrenade_Pooled_{i}");
                    _fragPool[i] = go.AddComponent<CoopFragGrenadeThrowable>();
                    _fragPoolCursor = (i + 1) % _fragPool.Length;
                    return _fragPool[i];
                }
            }
            CoopFragGrenadeThrowable recycled = _fragPool[_fragPoolCursor];
            recycled.ForceCancelAndRecycle();
            _fragPoolCursor = (_fragPoolCursor + 1) % _fragPool.Length;
            return recycled;
        }

        private CoopMolotovThrowable AcquirePooledMolotov()
        {
            for (int i = 0; i < _molotovPool.Length; i++)
            {
                int idx = (_molotovPoolCursor + i) % _molotovPool.Length;
                if (_molotovPool[idx] != null && !_molotovPool[idx].gameObject.activeSelf)
                {
                    _molotovPoolCursor = (idx + 1) % _molotovPool.Length;
                    return _molotovPool[idx];
                }
            }
            for (int i = 0; i < _molotovPool.Length; i++)
            {
                if (_molotovPool[i] == null)
                {
                    var go = new GameObject($"Molotov_Pooled_{i}");
                    _molotovPool[i] = go.AddComponent<CoopMolotovThrowable>();
                    _molotovPoolCursor = (i + 1) % _molotovPool.Length;
                    return _molotovPool[i];
                }
            }
            CoopMolotovThrowable recycled = _molotovPool[_molotovPoolCursor];
            recycled.ForceCancelAndRecycle();
            _molotovPoolCursor = (_molotovPoolCursor + 1) % _molotovPool.Length;
            return recycled;
        }

        private void SpawnArmorPlateDrop(Vector3 worldPos)
        {
            CoopArmorPlatePickup slot = null;
            for (int i = 0; i < _armorPickupPool.Length; i++)
            {
                int idx = (_armorPickupCursor + i) % _armorPickupPool.Length;
                if (_armorPickupPool[idx] != null && !_armorPickupPool[idx].gameObject.activeSelf)
                {
                    _armorPickupCursor = (idx + 1) % _armorPickupPool.Length;
                    slot = _armorPickupPool[idx];
                    break;
                }
            }
            if (slot == null)
            {
                for (int i = 0; i < _armorPickupPool.Length; i++)
                {
                    if (_armorPickupPool[i] == null)
                    {
                        var go = new GameObject($"ArmorPlate_Pooled_{i}");
                        _armorPickupPool[i] = go.AddComponent<CoopArmorPlatePickup>();
                        _armorPickupCursor = (i + 1) % _armorPickupPool.Length;
                        slot = _armorPickupPool[i];
                        break;
                    }
                }
            }
            if (slot == null)
            {
                slot = _armorPickupPool[_armorPickupCursor];
                slot.ForceRecycle();
                _armorPickupCursor = (_armorPickupCursor + 1) % _armorPickupPool.Length;
            }
            slot.Spawn(worldPos, this, _themeCatalog);
        }

        private void ClearAllZombies()
        {
            for (int i = _activeAgents.Count - 1; i >= 0; i--)
            {
                CoopZombieAgent agent = _activeAgents[i];
                if (agent != null)
                {
                    agent.NotifyDespawning();
                    Destroy(agent.gameObject);
                }
            }
            _activeAgents.Clear();
            RecycleAllPooledDecoys();
            _spawnDirector?.ClearAll();
            _severedLimbPool?.ClearAllLimbs();
            AttackTokenArbitrator?.Reset();
        }

        private void RecycleAllPooledDecoys()
        {
            for (int i = 0; i < _decoyPool.Length; i++)
            {
                if (_decoyPool[i] != null)
                    _decoyPool[i].ForceCancelAndRecycle();
            }
            for (int i = 0; i < _fragPool.Length; i++)
            {
                if (_fragPool[i] != null)
                    _fragPool[i].ForceCancelAndRecycle();
            }
            for (int i = 0; i < _molotovPool.Length; i++)
            {
                if (_molotovPool[i] != null)
                    _molotovPool[i].ForceCancelAndRecycle();
            }
            for (int i = 0; i < _armorPickupPool.Length; i++)
            {
                if (_armorPickupPool[i] != null)
                    _armorPickupPool[i].ForceRecycle();
            }
        }

        public void OnHostDroppedCleanTransition(in CoopHostDropModalData modal)
        {
            _spectatorCamera?.Deactivate();
            ClearAllZombies();
            _zombiePoolManager?.RecycleAllPuppets();
            _remotePlayerManager?.DespawnAll();
            _localPlayer?.SetCursorLock(false);
            string banner = string.IsNullOrEmpty(modal.Title)
                ? "HOST DISCONNECTED — RETURN TO LOBBY"
                : $"{modal.Title} — RETURN TO LOBBY";
            SetBanner(banner, 6.0f);
        }

        private void RestartArena()
        {
            _spectatorCamera?.Deactivate();
            _reviveNetworkController?.ResetSession();
            ResetCombatFeedbackAndVfxPools();

            Scene active = SceneManager.GetActiveScene();
            if (active.buildIndex >= 0)
            {
                SceneManager.LoadScene(active.buildIndex);
            }
            else if (!string.IsNullOrEmpty(active.path))
            {
                SceneManager.LoadScene(active.name);
            }
            else
            {
                ClearAllZombies();
                int playerCount = WaveDirector != null ? WaveDirector.PlayerCount : 1;
                WaveDirector = new WaveDirectorDomain(Catalog, playerCount);
                WaveDirector.StartMatch(playerCount);
                ExfilRemainingSeconds = 0f;
                IntermissionRemainingSeconds = 3.0f;
                _relayQuestController?.Domain.Reset();
                _relayQuestController?.PublishNetworkStateNow(force: true);
                _localPlayer?.SetCursorLock(true);
            }
        }

        private CommandId NextCommandId() => _commandIdGenerator.NextForSlot(LocalPlayerId.Slot);
        private CommandId NextHostCommandId() => _commandIdGenerator.NextForSlot(0);

        private float NextUnitFloat()
        {
            _rngState = unchecked(_rngState * 1664525 + 1013904223);
            return ((_rngState >> 8) & 0xFFFF) / 65535f;
        }

        private void SetBanner(string text, float duration)
        {
            BannerMessage = text;
            BannerTimer = duration;
        }

        private void ShowRewardToast(string text)
        {
            RewardToast = text;
            RewardToastTimer = 1.6f;
        }

        private void ShowInsufficientFundsToast(TransactionStatus status, int neededSp)
        {
            if (status == TransactionStatus.PowerOffline)
                ShowRewardToast("POWER GRID OFFLINE");
            else if (status == TransactionStatus.InsufficientFunds)
                ShowRewardToast($"INSUFFICIENT SP ({neededSp} SP NEEDED)");
            else if (status == TransactionStatus.AlreadyOwned)
                ShowRewardToast("ALREADY OWNED");
            else if (status == TransactionStatus.PerkSlotsFull)
                ShowRewardToast("MAX PERK SLOTS FULL");
        }

        private static ICoopNetworkTransport CreatePreferredTransport()
        {
#if LS_HAS_NGO
            if (Unity.Netcode.NetworkManager.Singleton != null && Unity.Netcode.NetworkManager.Singleton.IsListening)
                return new NgoTransportAdapter();
#endif
            return new LocalLoopbackTransportAdapter(rttMs: 0f, jitterMs: 0f, packetLossRate: 0f, simulatedConnectedPlayers: 1);
        }

        private CoopPriorityAudioDirector ResolvePriorityAudio()
        {
            if (_priorityAudio != null)
                return _priorityAudio;

            if (_localPlayer != null)
            {
                _priorityAudio = _localPlayer.GetComponent<CoopPriorityAudioDirector>()
                    ?? _localPlayer.GetComponentInChildren<CoopPriorityAudioDirector>();
            }

            if (_priorityAudio == null)
                _priorityAudio = GetComponent<CoopPriorityAudioDirector>() ?? FindAnyObjectByType<CoopPriorityAudioDirector>();

            return _priorityAudio;
        }

        private Vector3 GetLocalAudioCueOrigin()
        {
            return _localPlayer != null ? _localPlayer.transform.position : transform.position;
        }

        private void PlayStationPurchaseCue(Vector3 position)
        {
            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null)
                audio.PlayStationCue(audio.Catalog.StationPurchaseClips, position);
        }

        private void ResetCombatFeedbackAndVfxPools()
        {
            if (_localPlayer != null)
            {
                _localPlayer.GetComponent<CoopVfxPoolManager>()?.ResetAllPools();
                _localPlayer.GetComponent<ICoopVfxSessionResettable>()?.ResetAllVfxSessions();
                _localPlayer.HitmarkerPresenter?.ResetAllFeedback();
            }

            CoopHitmarkerPresenter localPresenter = GetComponent<CoopHitmarkerPresenter>();
            if (localPresenter != null && (_localPlayer == null || !ReferenceEquals(localPresenter, _localPlayer.HitmarkerPresenter)))
                localPresenter.ResetAllFeedback();

            _priorityAudio?.ResetAllVoices();
            _severedLimbPool?.ClearAllLimbs();
            _powerUpManager?.ResetSession();
            _activeSupplyBox?.ResetBoxState();
            for (int i = 0; i < _arenaTraps.Count; i++)
            {
                if (_arenaTraps[i] != null)
                    _arenaTraps[i].ResetState();
            }
            for (int i = 0; i < _zoneDoors.Count; i++)
            {
                if (_zoneDoors[i] != null)
                    _zoneDoors[i].ResetLockState();
            }
            _unlockedZones.Clear();
            _unlockedZones.Add(new ZoneId("courtyard"));
            _lastReplicatedPowerGridOnline = false;
            RecycleAllPooledDecoys();
            _noiseBridge?.ResetSession();
            AttackTokenArbitrator?.Reset();
            if (!_isDestroying && !IsRemoteCoopClient)
                PublishStationNetworkState(force: true);
        }

        private void OnEnable()
        {
            BindBootstrapEvents();
            if (_observedBootstrap != null)
                HandleBootstrapSessionStateChanged(_observedBootstrap.SessionState);

            if (Transport != null && !_transportBound)
                BindTransport(Transport, _ownsTransportLifetime);

            if (_stationNetworkState != null)
            {
                _stationNetworkState.PowerOnlineReplicated -= HandleStationPowerOnlineReplicated;
                _stationNetworkState.UnlockedZonesMaskReplicated -= HandleStationUnlockedZonesMaskReplicated;
                _stationNetworkState.PowerOnlineReplicated += HandleStationPowerOnlineReplicated;
                _stationNetworkState.UnlockedZonesMaskReplicated += HandleStationUnlockedZonesMaskReplicated;
            }
            if (_reviveNetworkController != null)
                BindReviveNetworkController(_reviveNetworkController);
            if (_sessionResilienceController != null)
                BindSessionResilienceController(_sessionResilienceController);

            if (_activeSupplyBox != null)
            {
                _activeSupplyBox.HostTickTransitionOccurred -= HandleSupplyBoxHostTickTransition;
                _activeSupplyBox.HostTickTransitionOccurred += HandleSupplyBoxHostTickTransition;
            }

            for (int i = 0; i < _arenaTraps.Count; i++)
            {
                CoopArenaTrapInteractable trap = _arenaTraps[i];
                if (trap != null)
                {
                    trap.HostStateChanged -= NotifyArenaTrapStateChanged;
                    trap.HostStateChanged += NotifyArenaTrapStateChanged;
                }
            }
        }

        private void OnDisable()
        {
            UnbindBootstrapEvents();
            UnbindTransport();
            if (_stationNetworkState != null)
            {
                _stationNetworkState.PowerOnlineReplicated -= HandleStationPowerOnlineReplicated;
                _stationNetworkState.UnlockedZonesMaskReplicated -= HandleStationUnlockedZonesMaskReplicated;
            }
            UnsubscribeReviveNetworkController(_reviveNetworkController);
            _spectatorCamera?.Deactivate();
            if (_activeSupplyBox != null)
                _activeSupplyBox.HostTickTransitionOccurred -= HandleSupplyBoxHostTickTransition;
            for (int i = 0; i < _arenaTraps.Count; i++)
            {
                if (_arenaTraps[i] != null)
                    _arenaTraps[i].HostStateChanged -= NotifyArenaTrapStateChanged;
            }
            _remotePlayerManager?.Unbind();
            _remotePlayerManager?.DespawnAll();
            _zombiePoolManager?.Unbind();
            _zombiePoolManager?.RecycleAllPuppets();
            RecycleAllPooledDecoys();
            _powerUpManager?.RecycleAllOrbs();
            _spawnDirector?.ClearAll();
        }

        private void OnDestroy()
        {
            _isDestroying = true;
            if (Instance == this) Instance = null;
            UnbindBootstrapEvents();
            UnbindTransport();
            if (_stationNetworkState != null)
            {
                _stationNetworkState.PowerOnlineReplicated -= HandleStationPowerOnlineReplicated;
                _stationNetworkState.UnlockedZonesMaskReplicated -= HandleStationUnlockedZonesMaskReplicated;
                _stationNetworkState = null;
            }
            if (_reviveNetworkController != null)
            {
                UnsubscribeReviveNetworkController(_reviveNetworkController);
                _reviveNetworkController = null;
            }
            _sessionResilienceController = null;
            _spectatorCamera?.Deactivate();
            if (_activeSupplyBox != null)
                _activeSupplyBox.HostTickTransitionOccurred -= HandleSupplyBoxHostTickTransition;
            for (int i = 0; i < _arenaTraps.Count; i++)
            {
                if (_arenaTraps[i] != null)
                    _arenaTraps[i].HostStateChanged -= NotifyArenaTrapStateChanged;
            }
            _remotePlayerManager?.Unbind();
            _remotePlayerManager?.DespawnAll();
            _zombiePoolManager?.Unbind();
            _zombiePoolManager?.RecycleAllPuppets();
            SpAwarded = null;
            PowerGridChanged = null;
            PlayerPeerConnected = null;
            PlayerPeerDisconnected = null;
            ClearAllZombies();
            _spectatorCamera?.Deactivate();
            _reviveNetworkController?.ResetSession();
            ResetCombatFeedbackAndVfxPools();
            if (_ownsTransportLifetime)
                Transport?.Disconnect();
        }
    }
}
