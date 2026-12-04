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

        public MatchPlayerId LocalPlayerId { get; } = new MatchPlayerId(1);
        public MatchPhase Phase => WaveDirector != null ? WaveDirector.Phase : MatchPhase.Lobby;
        public int CurrentWave => WaveDirector != null ? WaveDirector.CurrentWave : 0;
        public int ZombiesRemaining => WaveDirector != null ? WaveDirector.RemainingTotal : 0;
        public bool PowerGridOnline => Escrow != null && Escrow.PowerGridOnline;
        public float IntermissionRemainingSeconds { get; private set; }
        public float ExfilRemainingSeconds { get; private set; }

        public string BannerMessage { get; private set; } = string.Empty;
        public float BannerTimer { get; private set; }
        public string RewardToast { get; private set; } = string.Empty;
        public float RewardToastTimer { get; private set; }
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

        private int _serverTick;
        private int _commandCounter;
        private float _tickAccumulator;
        private float _spawnAccumulator;
        private float _lastDamageTime = -99f;
        private int _spawnRoundRobin;
        private int _rngState = 1337;
        private CoopWaveSpawnDirector _spawnDirector;
        private CoopPriorityAudioDirector _priorityAudio;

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

            DiscoverArenaEntities();
            ApplyPowerGridLighting(online: false, blackout: false);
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

            // Health regeneration after 4.5s out of combat
            if (_localPlayer != null && !Escrow.GetPlayer(LocalPlayerId).IsDowned && Time.time - _lastDamageTime >= 4.5f)
                _localPlayer.RegenerateHealth(22f * dt);

            // Wave / Exfil state machine
            if (Phase == MatchPhase.Intermission)
            {
                IntermissionRemainingSeconds -= dt;
                if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame)
                    IntermissionRemainingSeconds = 0f;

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
                bool hasPlayer = _localPlayer != null;
                Vector3 playerPos = hasPlayer ? _localPlayer.transform.position : Vector3.zero;
                _spawnDirector.StepTimeSlicedAi(dt, playerPos, hasPlayer);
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
            SpawnZombieEntity(id, new QueuedZombieEntry(arch, hp, id));
        }

        private void SpawnZombieEntity(int entityId, QueuedZombieEntry entry)
        {
            _eligibleSpawns.Clear();
            for (int i = 0; i < _spawnPoints.Count; i++)
            {
                if (_spawnPoints[i] != null && _unlockedZones.Contains(_spawnPoints[i].ZoneId))
                    _eligibleSpawns.Add(_spawnPoints[i]);
            }
            if (_eligibleSpawns.Count == 0 && _spawnPoints.Count > 0)
                _eligibleSpawns.Add(_spawnPoints[0]);

            Vector3 spawnPos = new Vector3(0f, 0f, 18f);
            Quaternion spawnRot = Quaternion.Euler(0f, 180f, 0f);
            CoopBarricadeWindow barricade = null;

            if (_eligibleSpawns.Count > 0)
            {
                CoopZombieSpawnPoint pt = _eligibleSpawns[_spawnRoundRobin % _eligibleSpawns.Count];
                _spawnRoundRobin++;
                spawnPos = pt.transform.position;
                spawnRot = pt.transform.rotation;
                barricade = pt.Barricade;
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
            agent.Initialize(entityId, entry.Archetype, entry.InitialHealth, spec, this, barricade, playerTr, _themeCatalog);
            _activeAgents.Add(agent);
            _spawnDirector?.RegisterAgent(agent);
        }

        public void RequeueZombie(CoopZombieAgent agent)
        {
            if (agent == null || agent.IsDead) return;
            _activeAgents.Remove(agent);
            _spawnDirector?.UnregisterAgent(agent);
            agent.NotifyDespawning();
            WaveDirector.RequeueStrandedZombie(agent.EntityId, agent.Archetype, agent.CurrentHealth);
            Destroy(agent.gameObject);
        }

        public void NotifyZombieHit(CoopPlayerController attacker, HitFeedbackTier hitTier = HitFeedbackTier.Body)
        {
            var tx = Escrow.AwardCombatAction(NextCommandId(), LocalPlayerId, CombatRewardType.Hit, doubleSignalActive: false);
            if (tx.Succeeded && tx.SignalPointsDelta > 0)
                SpAwarded?.Invoke(tx.SignalPointsDelta, hitTier);
        }

        public void NotifyZombieKilled(CoopZombieAgent agent, bool isHeadshot, bool isMelee, CoopPlayerController attacker)
        {
            _activeAgents.Remove(agent);
            _spawnDirector?.UnregisterAgent(agent);

            CombatRewardType rewardType = isMelee
                ? CombatRewardType.MeleeKill
                : (isHeadshot ? CombatRewardType.HeadshotKill : CombatRewardType.BodyKill);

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

            string tag = isMelee ? "MELEE KILL" : (isHeadshot ? "HEADSHOT" : "KILL");
            ShowRewardToast(salvageDrop > 0
                ? $"{tag}  +{tx.SignalPointsDelta} SP  +{salvageDrop} Salvage"
                : $"{tag}  +{tx.SignalPointsDelta} SP");

            if (Phase != MatchPhase.ExfilSiege && WaveDirector.RegisterZombieKilled(agent.EntityId, out WaveClearReward? reward))
            {
                if (reward.HasValue)
                {
                    if (reward.Value.GrantMaxAmmo && _localPlayer != null)
                        _localPlayer.Loadout.GrantMaxAmmo();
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
            if (_localPlayer == null) return;
            PlayerMatchLedger ledger = Escrow.GetPlayer(LocalPlayerId);
            if (ledger.IsDowned || ledger.IsDead) return;

            _lastDamageTime = Time.time;
            if (_localPlayer.ApplyDamage(amount))
            {
                Escrow.EnterDownedState(LocalPlayerId);
                SetBanner("YOU ARE DOWNED! HOLD [F] FOR FIELD SELF-REVIVE", 5.0f);

                CoopPriorityAudioDirector audio = ResolvePriorityAudio();
                if (audio != null && audio.Catalog != null)
                    audio.PlayThreatCue(audio.Catalog.TeammateDownedClips, _localPlayer.transform.position);
            }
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

            _barricades.Clear();
            CoopBarricadeWindow[] windows = FindObjectsByType<CoopBarricadeWindow>();
            for (int i = 0; i < windows.Length; i++)
                RegisterDynamicBarricade(windows[i]);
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
            _spawnDirector?.ClearAll();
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
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ResetCombatFeedbackAndVfxPools();
            Transport?.Disconnect();
        }
    }
}
