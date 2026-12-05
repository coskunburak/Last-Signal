using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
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
        public ZombieAttackTokenArbitrator AttackTokenArbitrator { get; private set; }
        public CoopSpawnNodeSelector SpawnNodeSelector { get; private set; }
        public ICoopGameplayNoiseBridge NoiseBridge => _noiseBridge;
        public CoopPlayerController LocalPlayer => _localPlayer;
        public bool IsBlackoutActive => Phase == MatchPhase.BlackoutWave;
        public bool IsLastThreeSprintActive => WaveDirector != null && WaveDirector.IsLastThreeSprintActive;
        public int ActiveDecoyCount => _spawnDirector != null ? _spawnDirector.ActiveDecoyCount : 0;

        public MatchPlayerId LocalPlayerId { get; } = new MatchPlayerId(1);
        public MatchPhase Phase => WaveDirector != null ? WaveDirector.Phase : MatchPhase.Lobby;
        public int CurrentWave => WaveDirector != null ? WaveDirector.CurrentWave : 0;
        public int ZombiesRemaining => WaveDirector != null ? WaveDirector.RemainingTotal : 0;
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

        public event Action<int, HitFeedbackTier> SpAwarded;

        private readonly List<CoopZombieSpawnPoint> _spawnPoints = new List<CoopZombieSpawnPoint>();
        private readonly Dictionary<SocketId, CoopBarricadeWindow> _barricades = new Dictionary<SocketId, CoopBarricadeWindow>();
        private readonly List<CoopZombieAgent> _activeAgents = new List<CoopZombieAgent>();
        private readonly List<PlayerSnapshotState> _snapshotPlayers = new List<PlayerSnapshotState>(4);
        private readonly List<ZombieReplicationState> _snapshotZombies = new List<ZombieReplicationState>(40);
        private readonly List<ZombieHitboxFrame> _lagCompFrameBuffer = new List<ZombieHitboxFrame>(40);
        private readonly HashSet<ZoneId> _unlockedZones = new HashSet<ZoneId>();
        private readonly List<CoopZombieSpawnPoint> _eligibleSpawns = new List<CoopZombieSpawnPoint>();
        private readonly CoopNoiseDecoyThrowable[] _decoyPool = new CoopNoiseDecoyThrowable[4];

        private int _serverTick;
        private int _commandCounter;
        private int _decoyPoolCursor;
        private float _tickAccumulator;
        private float _spawnAccumulator;
        private float _lastDamageTime = -99f;
        private int _spawnRoundRobin;
        private int _rngState = 1337;
        private uint _bleedSeed = 101u;
        private CoopWaveSpawnDirector _spawnDirector;
        private CoopPriorityAudioDirector _priorityAudio;
        private CoopSeveredLimbPool _severedLimbPool;
        private CoopVfxPoolManager _vfxPool;
        private ICoopGameplayNoiseBridge _noiseBridge;
        private Func<double> _cachedTimeProvider;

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
        }

        private void Awake()
        {
            Instance = this;

            Catalog = BalanceCatalog.CreateDefaultV2();
            WaveDirector = new WaveDirectorDomain(Catalog, playerCount: 1);
            Escrow = new CoopEconomyEscrow(Catalog);
            SupplyBox = new CoopSupplyBoxService(Catalog, Escrow, seed: Environment.TickCount);
            LagComp = new LagCompensationBuffer(capacityTicks: 24);
            AttackTokenArbitrator = new ZombieAttackTokenArbitrator();
            SpawnNodeSelector = new CoopSpawnNodeSelector();

            Transport = CreatePreferredTransport();
            Transport.StartHost();

            Escrow.RegisterPlayer(LocalPlayerId, startingSp: 500);
            _unlockedZones.Add(new ZoneId("courtyard"));

            if (_localPlayer == null)
                _localPlayer = FindAnyObjectByType<CoopPlayerController>();

            _spawnDirector = GetComponent<CoopWaveSpawnDirector>();
            if (_spawnDirector == null)
                _spawnDirector = FindAnyObjectByType<CoopWaveSpawnDirector>();
            if (_spawnDirector == null)
                _spawnDirector = gameObject.AddComponent<CoopWaveSpawnDirector>();
            _spawnDirector.ConfigureAuthority(isHost: true);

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

            DiscoverArenaEntities();
            ApplyPowerGridLighting(online: false, blackout: false);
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
                _localPlayer.Initialize(this, Catalog);

            ResolvePriorityAudio();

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
                if (Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame)
                    RestartArena();
                return;
            }

            if (Escrow.GetPlayer(LocalPlayerId).IsDowned)
                Escrow.TickDownedState(LocalPlayerId, dt);

            if (Escrow.GetPlayer(LocalPlayerId).IsDead)
            {
                WaveDirector.TriggerSquadWipe();
                ClearAllZombies();
                SetBanner("SQUAD WIPE — PRESS [ENTER] TO RESTART", 999f);
                return;
            }

            // Tactical Bleeding (-2 HP/s) & Health regeneration after 4.5s out of combat
            bool localDowned = Escrow.GetPlayer(LocalPlayerId).IsDowned;
            if (_localPlayer != null && !localDowned)
            {
                if (_localPlayer.IsBleeding)
                {
                    if (_localPlayer.TickBleedDamage(BalanceCatalog.BleedDamagePerSecond * dt))
                    {
                        _localPlayer.ClearBleed();
                        Escrow.EnterDownedState(LocalPlayerId);
                        SetBanner("YOU ARE DOWNED! HOLD [F] FOR FIELD SELF-REVIVE", 5.0f);
                    }
                }
                else if (Time.time - _lastDamageTime >= 4.5f)
                {
                    _localPlayer.RegenerateHealth(22f * dt);
                }
            }

            // Wave / Exfil state machine
            if (Phase == MatchPhase.Intermission)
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
                ExfilRemainingSeconds -= dt;
                TickExfilPressure(dt);
                if (ExfilRemainingSeconds <= 0f)
                {
                    WaveDirector.CompleteExfil(continueEndless: false);
                    ClearAllZombies();
                    SetBanner("EXFIL COMPLETE — SURVIVED TO WAVE " + CurrentWave + " [ENTER TO REPLAY]", 999f);
                    return;
                }
            }

            if (_spawnDirector != null)
            {
                bool hasLivingPlayer = _localPlayer != null && !localDowned;
                Vector3 playerPos = _localPlayer != null ? _localPlayer.transform.position : Vector3.zero;
                _spawnDirector.StepTimeSlicedAi(dt, playerPos, hasLivingPlayer);
                _spawnDirector.TickStrandedMonitor(dt, playerPos, hasLivingPlayer, this);
            }

            TickFixedNetworkSimulation(dt);
        }

        private void StartNextWave()
        {
            Escrow.OnNewWave();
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
            if (Escrow == null || Escrow.TryConsumeNoiseDecoy(NextCommandId(), LocalPlayerId) != TransactionStatus.Committed)
                return false;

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

        public void NotifyZombieHit(CoopPlayerController attacker, HitFeedbackTier hitTier = HitFeedbackTier.Body)
        {
            var tx = Escrow.AwardCombatAction(NextCommandId(), LocalPlayerId, CombatRewardType.Hit, doubleSignalActive: false);
            if (tx.Succeeded && tx.SignalPointsDelta > 0)
                SpAwarded?.Invoke(tx.SignalPointsDelta, hitTier);
        }

        public void NotifyDismembermentFeedback(Vector3 worldPos, bool isHeadPop, bool isCrawlerConversion)
        {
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
            _activeAgents.Remove(agent);
            _spawnDirector?.UnregisterAgent(agent);

            bool headPopped = agent != null && agent.WasHeadPopped;
            CombatRewardType rewardType = isMelee
                ? CombatRewardType.MeleeKill
                : ((isHeadshot || headPopped) ? CombatRewardType.HeadshotKill : CombatRewardType.BodyKill);

            var tx = Escrow.AwardCombatAction(NextCommandId(), LocalPlayerId, rewardType, doubleSignalActive: false);
            if (tx.Succeeded && tx.SignalPointsDelta > 0)
                SpAwarded?.Invoke(tx.SignalPointsDelta, HitFeedbackTier.KillOrDismember);

            ZombieArchetypeSpec spec = Catalog.Zombies[agent.Archetype];
            int salvageDrop = 0;

            if (NextUnitFloat() <= spec.SalvageDropChance)
            {
                salvageDrop = spec.SalvageDropAmount;
                Escrow.GrantSalvage(LocalPlayerId, salvageDrop);
            }

            string tag = isMelee
                ? "MELEE KILL"
                : (headPopped ? "HEAD-POP" : (isHeadshot ? "HEADSHOT" : "KILL"));
            ShowRewardToast(salvageDrop > 0
                ? $"{tag}  +{tx.SignalPointsDelta} SP  +{salvageDrop} Salvage"
                : $"{tag}  +{tx.SignalPointsDelta} SP");

            if (Phase != MatchPhase.ExfilSiege && WaveDirector.RegisterZombieKilled(agent.EntityId, out WaveClearReward? reward))
            {
                if (reward.HasValue)
                {
                    if (reward.Value.GrantMaxAmmo)
                    {
                        if (_localPlayer != null)
                            _localPlayer.Loadout.GrantMaxAmmo();
                        Escrow.RefillLivingSquadTacticalCharges(1);
                    }
                    if (reward.Value.BonusSalvagePerPlayer > 0)
                        Escrow.GrantSalvage(LocalPlayerId, reward.Value.BonusSalvagePerPlayer);

                    ApplyPowerGridLighting(PowerGridOnline, blackout: false);
                    IntermissionRemainingSeconds = 7.0f;
                    SetBanner(reward.Value.GrantMaxAmmo
                        ? $"WAVE {reward.Value.ClearedWave} CLEARED — MAX AMMO + {reward.Value.BonusSalvagePerPlayer} SALVAGE!"
                        : $"WAVE {reward.Value.ClearedWave} CLEARED — INTERMISSION [G TO SKIP]", 4.0f);
                }
            }
        }

        public void NotifyPlayerDamaged(int amount, Vector3 sourcePos)
        {
            NotifyPlayerDamaged(amount, sourcePos, ZombieArchetype.Shambler);
        }

        public void NotifyPlayerDamaged(int amount, Vector3 sourcePos, ZombieArchetype attackerArchetype)
        {
            if (_localPlayer == null) return;
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            if (ledger.IsDowned || ledger.IsDead) return;

            _lastDamageTime = Time.time;

            float armorBeforeHit = _localPlayer.CurrentArmor;
            int hpDamage = amount;
            if (armorBeforeHit > 0f && amount > 0)
            {
                float absorbed = Mathf.Min(armorBeforeHit, amount * 0.5f);
                _localPlayer.SetArmor(armorBeforeHit - absorbed);
                hpDamage = Mathf.Max(1, Mathf.RoundToInt(amount - absorbed));
            }
            else if (amount > 0 && ArchetypeBleedProcEvaluator.EvaluateBleedProc(attackerArchetype, Catalog, armorBeforeHit, ++_bleedSeed))
            {
                _localPlayer.ApplyBleed();
            }

            if (_localPlayer.ApplyDamage(hpDamage))
            {
                _localPlayer.ClearBleed();
                Escrow.EnterDownedState(LocalPlayerId);
                SetBanner("YOU ARE DOWNED! HOLD [F] FOR FIELD SELF-REVIVE", 5.0f);

                CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                if (audio != null && audio.Catalog != null)
                    audio.PlayThreatCue(audio.Catalog.TeammateDownedClips, _localPlayer.transform.position);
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
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            if (!ledger.IsDowned || ledger.IsDead) return false;

            var tx = Escrow.RevivePlayer(NextCommandId(), LocalPlayerId, LocalPlayerId);
            if (!tx.Succeeded) return false;

            if (_localPlayer != null)
                _localPlayer.RestoreAfterRevive();
            SetBanner("BACK IN ACTION!", 2.0f);
            return true;
        }

        public int GetBarricadePlanks(SocketId socketId) => Escrow.GetBarricadePlanks(socketId);

        public void DamageBarricade(SocketId socketId) => Escrow.DamageBarricade(socketId);

        public bool TryRepairBarricade(SocketId socketId)
        {
            var tx = Escrow.RepairBarricade(NextCommandId(), LocalPlayerId, socketId);
            if (!tx.Succeeded) return false;
            if (tx.SignalPointsDelta > 0)
            {
                ShowRewardToast($"+{tx.SignalPointsDelta} SP (REPAIR)");
                SpAwarded?.Invoke(tx.SignalPointsDelta, HitFeedbackTier.None);
            }

            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null)
            {
                Vector3 cuePos = _barricades.TryGetValue(socketId, out CoopBarricadeWindow win) && win != null
                    ? win.transform.position
                    : GetLocalAudioCueOrigin();
                audio.PlayStationCue(audio.Catalog.BarricadeRepairClips, cuePos);
            }
            return true;
        }

        public bool TryUnlockZoneDoor(ZoneId zoneId, string displayName, int costSp)
        {
            var tx = Escrow.UnlockZoneDoor(NextCommandId(), LocalPlayerId, zoneId, costSp);
            if (!tx.Succeeded)
            {
                ShowInsufficientFundsToast(tx.Status, costSp);
                return false;
            }

            _unlockedZones.Add(zoneId);
            SetBanner($"{displayName.ToUpperInvariant()} UNLOCKED", 2.5f);

            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null)
                audio.PlayStationCue(audio.Catalog.DoorUnlockClips, GetLocalAudioCueOrigin());
            return true;
        }

        public bool TryActivatePower()
        {
            var tx = Escrow.ActivatePowerGrid(NextCommandId(), LocalPlayerId);
            if (!tx.Succeeded)
            {
                ShowInsufficientFundsToast(tx.Status, BalanceCatalog.GeneratorActivationCostSp);
                return false;
            }

            ApplyPowerGridLighting(online: true, blackout: Phase == MatchPhase.BlackoutWave);
            SetBanner("POWER GRID ONLINE — PERKS & OVERCLOCK ENABLED", 3.5f);

            CoopPriorityAudioDirector audio = ResolvePriorityAudio();
            if (audio != null && audio.Catalog != null)
                audio.PlayStationCue(audio.Catalog.PowerGridOnlineClips, GetLocalAudioCueOrigin());
            return true;
        }

        public bool HasPerk(PerkType perk) => Escrow.GetPlayer(LocalPlayerId).HasPerk(perk);

        public bool TryBuyPerk(PerkType perk)
        {
            var tx = Escrow.PurchasePerk(NextCommandId(), LocalPlayerId, perk);
            if (!tx.Succeeded)
            {
                if (Catalog.Perks.TryGetValue(perk, out PerkSpec spec))
                    ShowInsufficientFundsToast(tx.Status, spec.CostSp);
                return false;
            }

            if (_localPlayer != null)
                _localPlayer.RefreshPerkStats();

            PlayStationPurchaseCue(GetLocalAudioCueOrigin());
            ShowRewardToast($"PERK EQUIPPED: {Catalog.Perks[perk].DisplayName}");
            return true;
        }

        public bool TryBuyWallWeapon(CoopPlayerController player, WeaponId weaponId)
        {
            if (player == null || !Catalog.Weapons.TryGetValue(weaponId, out WeaponSpec spec))
                return false;

            bool owned = player.Loadout.OwnsWeapon(weaponId);
            int cost = owned ? Math.Max(250, spec.WallBuyCostSp / 2) : spec.WallBuyCostSp;

            var tx = Escrow.SpendSignalPoints(NextCommandId(), LocalPlayerId, cost);
            if (!tx.Succeeded)
            {
                ShowInsufficientFundsToast(tx.Status, cost);
                return false;
            }

            player.Loadout.EquipOrBuyWeapon(spec, out _);
            player.OnWeaponAcquiredFromStation();
            PlayStationPurchaseCue(player.transform.position);
            ShowRewardToast(owned ? $"AMMO REFILLED: {spec.DisplayName}" : $"EQUIPPED: {spec.DisplayName}");
            return true;
        }

        public bool TryRollSupplyBox(CoopPlayerController player)
        {
            if (player == null) return false;
            SupplyBoxRollResult roll = SupplyBox.TryRollBox(NextCommandId(), LocalPlayerId, player.Loadout);
            if (!roll.Succeeded)
            {
                ShowInsufficientFundsToast(roll.Status, BalanceCatalog.SupplyBoxCostSp);
                return false;
            }

            player.OnWeaponAcquiredFromStation();
            PlayStationPurchaseCue(player.transform.position);
            SetBanner($"MYSTERY BOX: {roll.AwardedWeapon.DisplayName.ToUpperInvariant()}", 2.5f);
            return true;
        }

        public bool TryOverclockWeapon(CoopPlayerController player)
        {
            if (player == null || player.Loadout?.ActiveSlot == null) return false;
            OverclockTier current = player.Loadout.ActiveSlot.OverclockTier;
            if (current >= OverclockTier.Tier3) return false;

            OverclockTier next = (OverclockTier)((int)current + 1);
            var tx = Escrow.PurchaseOverclock(NextCommandId(), LocalPlayerId, next);
            if (!tx.Succeeded)
            {
                BalanceCatalog.GetOverclockCost(next, out int sp, out int salv);
                ShowRewardToast(tx.Status == TransactionStatus.PowerOffline
                    ? "POWER GRID OFFLINE"
                    : $"NEED {sp} SP + {salv} SALVAGE");
                return false;
            }

            player.Loadout.SetActiveOverclockTier(next);
            player.OnActiveWeaponUpgraded();
            PlayStationPurchaseCue(player.transform.position);
            ShowRewardToast($"OVERCLOCKED {player.Loadout.ActiveSlot.Spec.DisplayName} [{next}]");
            return true;
        }

        public bool TryPurchaseAmmoMod(CoopPlayerController player, AmmoModType mod)
        {
            if (player == null || player.Loadout?.ActiveSlot == null) return false;
            var tx = Escrow.PurchaseAmmoMod(NextCommandId(), LocalPlayerId, mod);
            if (!tx.Succeeded)
            {
                ShowRewardToast(tx.Status == TransactionStatus.PowerOffline
                    ? "POWER GRID OFFLINE"
                    : $"NEED {BalanceCatalog.AmmoModCostSp} SP + {BalanceCatalog.AmmoModCostSalvage} SALVAGE");
                return false;
            }

            player.Loadout.SetActiveAmmoMod(mod);
            player.OnActiveWeaponUpgraded();
            ShowRewardToast($"AMMO MOD: {mod}");
            return true;
        }

        public bool TryStartExfil()
        {
            if (!WaveDirector.CanStartExfil)
            {
                ShowRewardToast($"EXFIL UNLOCKS AT WAVE {WaveDirectorDomain.ExfilUnlockWave}");
                return false;
            }

            WaveDirector.BeginExfilSiege();
            ExfilRemainingSeconds = 60f;
            SetBanner("EXFIL CHOPPER INBOUND — HOLD FOR 60 SECONDS!", 4.0f);
            return true;
        }

        public PlayerMatchLedger GetLocalLedger() => Escrow.GetPlayer(LocalPlayerId);

        public void RegisterDynamicBarricade(CoopBarricadeWindow window)
        {
            if (window == null) return;
            _barricades[window.SocketId] = window;
            Escrow.RegisterBarricade(window.SocketId, BalanceCatalog.MaxBarricadePlanks);
            window.SyncPlanks(BalanceCatalog.MaxBarricadePlanks);
        }

        private void TickFixedNetworkSimulation(float dt)
        {
            const float step = 1f / 30f;
            _tickAccumulator += dt;
            while (_tickAccumulator >= step)
            {
                _tickAccumulator -= step;
                _serverTick++;

                // Record zombie hitboxes into LagCompensationBuffer (<= 200ms rewind)
                _lagCompFrameBuffer.Clear();
                _snapshotZombies.Clear();
                for (int i = 0; i < _activeAgents.Count && i < CoopSnapshotCodec.MaxZombies; i++)
                {
                    CoopZombieAgent z = _activeAgents[i];
                    if (z == null || z.IsDead) continue;

                    Vector3 b = z.BodyWorldCenter;
                    Vector3 h = z.HeadWorldCenter;
                    _lagCompFrameBuffer.Add(new ZombieHitboxFrame(
                        z.EntityId,
                        new Vec3(b.x, b.y, b.z), 0.38f,
                        new Vec3(h.x, h.y, h.z), 0.24f));

                    byte hpByte = (byte)Mathf.Clamp(Mathf.RoundToInt((z.CurrentHealth / z.MaxHealth) * 255f), 0, 255);
                    _snapshotZombies.Add(new ZombieReplicationState(
                        z.EntityId, z.Archetype,
                        z.transform.position.x, z.transform.position.y, z.transform.position.z,
                        z.transform.eulerAngles.y, z.CurrentAnimState, z.DismemberMask, hpByte));
                }

                LagComp.RecordTick(_serverTick, _lagCompFrameBuffer);

                _snapshotPlayers.Clear();
                if (_localPlayer != null)
                {
                    Vector3 p = _localPlayer.transform.position;
                    _snapshotPlayers.Add(new PlayerSnapshotState(
                        1, p.x, p.y, p.z,
                        _localPlayer.transform.eulerAngles.y, 0f,
                        0, (byte)_localPlayer.Loadout.ActiveSlotIndex,
                        Escrow.GetPlayer(LocalPlayerId).IsDowned));
                }

                Transport.BroadcastSnapshot(_serverTick, _snapshotPlayers, _snapshotZombies);
                Transport.Pump(step);
                while (Transport.TryDequeueReceivedSnapshot(out _, null, null)) { }
                LatestTelemetry = Transport.GetTelemetry();
            }
        }

        private void DiscoverArenaEntities()
        {
            _spawnPoints.Clear();
            _spawnPoints.AddRange(FindObjectsByType<CoopZombieSpawnPoint>());
            SpawnNodeSelector?.ConfigureNodes(_spawnPoints);

            _barricades.Clear();
            CoopBarricadeWindow[] windows = FindObjectsByType<CoopBarricadeWindow>();
            for (int i = 0; i < windows.Length; i++)
                RegisterDynamicBarricade(windows[i]);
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

        private void ApplyPowerGridLighting(bool online, bool blackout)
        {
            bool lightsOn = online && !blackout;
            for (int i = 0; i < _facilityFloodlights.Length; i++)
            {
                if (_facilityFloodlights[i] != null)
                    _facilityFloodlights[i].enabled = lightsOn;
            }

            if (_powerOnlineSignifier != null)
                _powerOnlineSignifier.SetActive(online);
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
        }

        private void RestartArena()
        {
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
        }

        private CommandId NextCommandId() => new CommandId(LocalPlayerId.Slot, ++_commandCounter);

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
            return new LocalLoopbackTransportAdapter(rttMs: 95f, jitterMs: 10f, packetLossRate: 0.01f);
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
            RecycleAllPooledDecoys();
            _noiseBridge?.ResetSession();
            AttackTokenArbitrator?.Reset();
        }

        private void OnDisable()
        {
            RecycleAllPooledDecoys();
            _spawnDirector?.ClearAll();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            SpAwarded = null;
            ResetCombatFeedbackAndVfxPools();
            Transport?.Disconnect();
        }
    }
}
