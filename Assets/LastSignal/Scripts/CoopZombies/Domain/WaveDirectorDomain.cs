using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public enum MatchPhase
    {
        Lobby = 0,
        Intermission = 1,
        Spawning = 2,
        Active = 3,
        BlackoutWave = 4,
        ExfilSiege = 5,
        VictoryExfil = 6,
        EndlessMode = 7,
        SquadWipe = 8
    }

    public readonly struct QueuedZombieEntry
    {
        public ZombieArchetype Archetype { get; }
        public float InitialHealth { get; }
        public int RequeuedEntityId { get; }
        public byte PreservedDismemberMask { get; }
        public bool PreservedIsCrawler { get; }
        public float OriginalMaxHealth { get; }
        public byte PreservedBossNodulesBroken { get; }
        public bool IsRequeued { get; }

        public QueuedZombieEntry(
            ZombieArchetype archetype,
            float initialHealth,
            int requeuedEntityId = 0,
            byte preservedDismemberMask = 0,
            bool preservedIsCrawler = false,
            float originalMaxHealth = 0f,
            byte preservedBossNodulesBroken = 0,
            bool isRequeued = false)
        {
            Archetype = archetype;
            InitialHealth = initialHealth;
            RequeuedEntityId = requeuedEntityId;
            PreservedDismemberMask = preservedDismemberMask;
            PreservedIsCrawler = preservedIsCrawler;
            OriginalMaxHealth = originalMaxHealth > 0f && !float.IsNaN(originalMaxHealth) && !float.IsInfinity(originalMaxHealth)
                ? originalMaxHealth
                : initialHealth;
            PreservedBossNodulesBroken = preservedBossNodulesBroken;
            IsRequeued = isRequeued || requeuedEntityId > 0;
        }
    }

    public readonly struct WaveClearReward
    {
        public int ClearedWave { get; }
        public bool WasBlackoutWave { get; }
        public bool GrantMaxAmmo { get; }
        public int BonusSalvagePerPlayer { get; }

        public WaveClearReward(int clearedWave, bool wasBlackoutWave, bool grantMaxAmmo, int bonusSalvagePerPlayer)
        {
            ClearedWave = clearedWave;
            WasBlackoutWave = wasBlackoutWave;
            GrantMaxAmmo = grantMaxAmmo;
            BonusSalvagePerPlayer = bonusSalvagePerPlayer;
        }
    }

    /// <summary>
    /// Host-Authoritative Pure C# Wave Director (LS-DOC-11, LS-DOC-12, LS-DOC-23).
    /// Handles scaling math, Blackout waves, Signal Husk boss spawns, client disconnect scaling,
    /// and stranded zombie HP-preserving re-queue (REQ-AI-003).
    /// </summary>
    public sealed class WaveDirectorDomain
    {
        private struct ActiveZombieRecord
        {
            public ZombieArchetype Archetype;
            public float MaxHealth;
            public float CurrentHealth;
            public byte BossNodulesBroken;
        }

        public const int MaxActiveCap = 40;
        public const int ExfilUnlockWave = 15;
        public const int BlackoutBonusSalvage = 100;

        private readonly BalanceCatalog _catalog;
        private readonly Queue<QueuedZombieEntry> _spawnQueue = new Queue<QueuedZombieEntry>();
        private readonly Queue<QueuedZombieEntry> _requeueQueue = new Queue<QueuedZombieEntry>();
        private readonly Dictionary<int, ActiveZombieRecord> _activeZombies = new Dictionary<int, ActiveZombieRecord>();
        private readonly List<QueuedZombieEntry> _trimScratch = new List<QueuedZombieEntry>(64);
        private int _nextEntityId = 1;

        public MatchPhase Phase { get; private set; } = MatchPhase.Lobby;
        public int CurrentWave { get; private set; }
        public int PlayerCount { get; private set; }
        public int LastDisconnectTrimmedCount { get; private set; }
        public int DisconnectScaleCount { get; private set; }
        public bool IsEndlessModeSelected { get; private set; }
        public bool IsLateJoinWindowOpen =>
            CurrentWave <= CoopConnectionApprovalCodec.MaxLateJoinWave &&
            Phase != MatchPhase.SquadWipe &&
            Phase != MatchPhase.VictoryExfil;
        public int ActiveCap => CalculateActiveCap(PlayerCount);
        public int PendingInQueue => _requeueQueue.Count + _spawnQueue.Count;
        public int RequeuedPendingCount => _requeueQueue.Count;
        public int ActiveCount => _activeZombies.Count;
        public int RemainingTotal => PendingInQueue + ActiveCount;
        public bool IsBlackoutWave => CurrentWave > 0 && CurrentWave % 5 == 0;
        public bool CanStartExfil => CurrentWave >= ExfilUnlockWave &&
            (Phase == MatchPhase.Intermission ||
             Phase == MatchPhase.Active ||
             Phase == MatchPhase.Spawning ||
             Phase == MatchPhase.BlackoutWave ||
             Phase == MatchPhase.EndlessMode);
        public bool IsLastThreeSprintActive =>
            _spawnQueue.Count == 0 &&
            RemainingTotal > 0 &&
            RemainingTotal <= BalanceCatalog.LastThreeSprintThreshold &&
            (Phase == MatchPhase.Spawning || Phase == MatchPhase.Active || Phase == MatchPhase.BlackoutWave);

        public WaveDirectorDomain(BalanceCatalog catalog, int playerCount = 1)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            if (playerCount < 1 || playerCount > 4)
                throw new ArgumentOutOfRangeException(nameof(playerCount), "PlayerCount must be 1..4.");
            PlayerCount = playerCount;
        }

        public static int CalculateTotalZombies(int wave, int playerCount)
        {
            if (wave < 1) throw new ArgumentOutOfRangeException(nameof(wave), "Wave must be >= 1.");
            if (playerCount < 1 || playerCount > 4)
                throw new ArgumentOutOfRangeException(nameof(playerCount), "PlayerCount must be 1..4.");

            double baseCount = 6.0 + (4.0 * wave) + (0.35 * Math.Pow(wave, 1.45));
            double scaled = baseCount * (1.0 + 0.45 * (playerCount - 1));
            return (int)Math.Round(scaled, MidpointRounding.AwayFromZero);
        }

        public static int CalculateActiveCap(int playerCount)
        {
            if (playerCount < 1 || playerCount > 4)
                throw new ArgumentOutOfRangeException(nameof(playerCount), "PlayerCount must be 1..4.");
            int cap = 24 + 4 * (playerCount - 1);
            return cap > MaxActiveCap ? MaxActiveCap : cap;
        }

        public static int ComputeActiveCap(int playerCount) => CalculateActiveCap(playerCount);

        public static int CalculateZombieBaseHealth(int wave)
        {
            if (wave < 1) throw new ArgumentOutOfRangeException(nameof(wave), "Wave must be >= 1.");
            if (wave <= 9)
                return 100 + 45 * (wave - 1);

            double hp = 100 + 45 * 8; // 460 at wave 9
            for (int w = 10; w <= wave; w++)
            {
                hp = w <= 30 ? hp * 1.11 : Math.Min(hp * 1.05, 5500.0);
            }
            return (int)Math.Round(hp, MidpointRounding.AwayFromZero);
        }

        public void StartMatch()
        {
            if (Phase != MatchPhase.Lobby)
                throw new InvalidOperationException("Match can only start from Lobby.");
            CurrentWave = 0;
            _requeueQueue.Clear();
            _spawnQueue.Clear();
            _activeZombies.Clear();
            LastDisconnectTrimmedCount = 0;
            DisconnectScaleCount = 0;
            IsEndlessModeSelected = false;
            Phase = MatchPhase.Intermission;
        }

        public void StartMatch(int playerCount)
        {
            if (playerCount < 1 || playerCount > 4)
                throw new ArgumentOutOfRangeException(nameof(playerCount), "PlayerCount must be 1..4.");
            if (Phase != MatchPhase.Lobby)
                throw new InvalidOperationException("Match can only start from Lobby.");
            PlayerCount = playerCount;
            StartMatch();
        }

        public void BeginNextWave()
        {
            if (Phase != MatchPhase.Intermission && Phase != MatchPhase.EndlessMode)
                throw new InvalidOperationException($"Cannot begin wave from phase {Phase}.");

            CurrentWave++;
            _requeueQueue.Clear();
            _spawnQueue.Clear();
            _activeZombies.Clear();

            int total = CalculateTotalZombies(CurrentWave, PlayerCount);
            int baseHp = CalculateZombieBaseHealth(CurrentWave);
            bool blackout = IsBlackoutWave;

            // Inject Signal Husk Boss on waves 10, 15, 20, etc.
            int bossCount = (CurrentWave >= 10 && CurrentWave % 5 == 0) ? (CurrentWave >= 20 ? 2 : 1) : 0;
            for (int b = 0; b < bossCount; b++)
            {
                var bossSpec = _catalog.Zombies[ZombieArchetype.SignalHusk];
                _spawnQueue.Enqueue(new QueuedZombieEntry(ZombieArchetype.SignalHusk, baseHp * bossSpec.HealthMultiplier));
            }

            int remaining = Math.Max(0, total - bossCount);
            for (int i = 0; i < remaining; i++)
            {
                ZombieArchetype arch = SelectArchetypeForSlot(CurrentWave, i, blackout);
                float mult = _catalog.Zombies[arch].HealthMultiplier;
                _spawnQueue.Enqueue(new QueuedZombieEntry(arch, baseHp * mult));
            }

            Phase = blackout ? MatchPhase.BlackoutWave : MatchPhase.Spawning;
        }

        public static ZombieArchetype SelectArchetypeForSlot(int wave, int index, bool blackout)
        {
            int safeIndex = index < 0 ? 0 : index;

            if (blackout)
                return (safeIndex % 20) < 7 ? ZombieArchetype.Howler : ZombieArchetype.Stalker;

            if (wave <= 2)
                return ZombieArchetype.Shambler;

            if (wave <= 4)
                return (safeIndex % 4 == 1) ? ZombieArchetype.Runner : ZombieArchetype.Shambler;

            if (wave <= 6)
            {
                int slot = safeIndex % 20;
                if (slot < 3) return ZombieArchetype.Howler;
                if (slot < 8) return ZombieArchetype.Runner;
                return ZombieArchetype.Shambler;
            }

            {
                int slot = safeIndex % 20;
                if (slot < 3) return ZombieArchetype.ArmoredRiot;
                if (slot < 6) return ZombieArchetype.Howler;
                if (slot < 11) return ZombieArchetype.Runner;
                return ZombieArchetype.Shambler;
            }
        }

        private bool IsActiveCombatPhase() =>
            Phase == MatchPhase.Spawning ||
            Phase == MatchPhase.Active ||
            Phase == MatchPhase.BlackoutWave ||
            Phase == MatchPhase.ExfilSiege;

        public bool TrySpawnNext(out int entityId, out QueuedZombieEntry entry)
        {
            if (!IsActiveCombatPhase() ||
                (_requeueQueue.Count == 0 && _spawnQueue.Count == 0) ||
                _activeZombies.Count >= ActiveCap)
            {
                entityId = 0;
                entry = default;
                return false;
            }

            entry = _requeueQueue.Count > 0 ? _requeueQueue.Dequeue() : _spawnQueue.Dequeue();
            entityId = entry.RequeuedEntityId > 0 ? entry.RequeuedEntityId : _nextEntityId++;
            _activeZombies[entityId] = new ActiveZombieRecord
            {
                Archetype = entry.Archetype,
                MaxHealth = entry.OriginalMaxHealth > 0f ? entry.OriginalMaxHealth : entry.InitialHealth,
                CurrentHealth = entry.InitialHealth,
                BossNodulesBroken = entry.PreservedBossNodulesBroken
            };

            if (_spawnQueue.Count == 0 && Phase == MatchPhase.Spawning)
                Phase = MatchPhase.Active;

            return true;
        }

        /// <summary>
        /// Re-queues a zombie stranded >45m or unreachable for 12s while preserving remaining HP,
        /// original max HP, dismemberment mask, crawler state, and boss nodule breaks without triggering Intermission (REQ-AI-003, S016).
        /// </summary>
        public bool RequeueStrandedZombie(
            int entityId,
            ZombieArchetype archetype,
            float remainingHp,
            byte dismemberMask = 0,
            bool isCrawler = false,
            byte bossNodulesBroken = 0)
        {
            if (!IsActiveCombatPhase() ||
                float.IsNaN(remainingHp) ||
                float.IsInfinity(remainingHp) ||
                remainingHp <= 0f ||
                !_activeZombies.TryGetValue(entityId, out ActiveZombieRecord record))
            {
                return false;
            }

            _activeZombies.Remove(entityId);

            float clampedHp = Math.Min(remainingHp, record.MaxHealth);
            bool safeCrawler = record.Archetype == ZombieArchetype.SignalHusk ? false : isCrawler;
            byte preservedNodules = Math.Max(record.BossNodulesBroken, bossNodulesBroken);

            _requeueQueue.Enqueue(new QueuedZombieEntry(
                record.Archetype,
                clampedHp,
                entityId,
                dismemberMask,
                safeCrawler,
                record.MaxHealth,
                preservedNodules,
                isRequeued: true));
            return true;
        }

        public bool RegisterZombieKilled(int entityId, out WaveClearReward? clearReward)
        {
            clearReward = null;
            if (!_activeZombies.Remove(entityId))
                return false;

            if (Phase == MatchPhase.SquadWipe ||
                Phase == MatchPhase.VictoryExfil ||
                Phase == MatchPhase.Lobby ||
                Phase == MatchPhase.Intermission)
            {
                return true;
            }

            if (RemainingTotal == 0 && Phase != MatchPhase.ExfilSiege)
            {
                bool blackout = IsBlackoutWave;
                clearReward = new WaveClearReward(
                    CurrentWave,
                    blackout,
                    grantMaxAmmo: blackout,
                    bonusSalvagePerPlayer: blackout ? BlackoutBonusSalvage : 0);
                Phase = MatchPhase.Intermission;
            }
            return true;
        }

        /// <summary>
        /// Updates active player count upward when a peer joins the match (1..4).
        /// </summary>
        public void OnPlayerConnected(int totalPlayers)
        {
            if (totalPlayers < 1 || totalPlayers > 4)
                throw new ArgumentOutOfRangeException(nameof(totalPlayers), "TotalPlayers must be 1..4.");
            if (totalPlayers > PlayerCount)
                PlayerCount = totalPlayers;
        }

        /// <summary>
        /// Dynamically scales down remaining unspawned queue on client disconnect without softlocking (REQ-NET-002).
        /// </summary>
        public bool TryOnPlayerDisconnected(int remainingPlayers, out int removedFromQueue)
        {
            if (remainingPlayers < 1 || remainingPlayers > 4)
                throw new ArgumentOutOfRangeException(nameof(remainingPlayers), "RemainingPlayers must be 1..4.");
            if (remainingPlayers >= PlayerCount)
            {
                removedFromQueue = 0;
                LastDisconnectTrimmedCount = 0;
                return false;
            }

            double ratio = (1.0 + 0.45 * (remainingPlayers - 1)) / (1.0 + 0.45 * (PlayerCount - 1));
            PlayerCount = remainingPlayers;

            if (_spawnQueue.Count > 1)
            {
                int beforeCount = _spawnQueue.Count;
                int targetQueue = Math.Max(1, (int)Math.Round(beforeCount * ratio, MidpointRounding.AwayFromZero));

                _trimScratch.Clear();
                while (_trimScratch.Count < targetQueue && _spawnQueue.Count > 0)
                    _trimScratch.Add(_spawnQueue.Dequeue());

                _spawnQueue.Clear();
                for (int i = 0; i < _trimScratch.Count; i++)
                    _spawnQueue.Enqueue(_trimScratch[i]);
                _trimScratch.Clear();

                removedFromQueue = beforeCount - _spawnQueue.Count;
                LastDisconnectTrimmedCount = removedFromQueue;
            }
            else
            {
                removedFromQueue = 0;
                LastDisconnectTrimmedCount = 0;
            }

            DisconnectScaleCount++;
            return true;
        }

        /// <summary>
        /// Dynamically scales down remaining unspawned queue on client disconnect without softlocking (REQ-NET-002).
        /// </summary>
        public void OnPlayerDisconnected(int remainingPlayers) => TryOnPlayerDisconnected(remainingPlayers, out _);

        public void BeginExfilSiege()
        {
            if (!CanStartExfil)
                throw new InvalidOperationException($"Exfil requires wave >= {ExfilUnlockWave} and active/intermission/endless state.");
            Phase = MatchPhase.ExfilSiege;
        }

        public void EnterExfilSiege() => BeginExfilSiege();

        public void CompleteExfilVictory()
        {
            if (Phase != MatchPhase.ExfilSiege)
                throw new InvalidOperationException("Exfil victory can only complete from ExfilSiege.");
            Phase = MatchPhase.VictoryExfil;
            _requeueQueue.Clear();
            _spawnQueue.Clear();
            _activeZombies.Clear();
        }

        public void FallbackToEndlessFromExfil()
        {
            if (Phase != MatchPhase.ExfilSiege)
                throw new InvalidOperationException("Exfil endless fallback can only trigger from ExfilSiege.");
            IsEndlessModeSelected = true;
            _requeueQueue.Clear();
            _spawnQueue.Clear();
            _activeZombies.Clear();
            Phase = MatchPhase.EndlessMode;
        }

        public void EnterEndlessModeFromVote()
        {
            if (!CanStartExfil)
                throw new InvalidOperationException("Endless vote transition requires exfil-eligible phase at wave >= 15.");
            IsEndlessModeSelected = true;
            if (Phase == MatchPhase.Intermission)
                Phase = MatchPhase.EndlessMode;
        }

        public void CompleteExfil(bool continueEndless)
        {
            if (continueEndless)
                FallbackToEndlessFromExfil();
            else
                CompleteExfilVictory();
        }

        public void TriggerSquadWipe()
        {
            if (Phase == MatchPhase.VictoryExfil)
                return;
            Phase = MatchPhase.SquadWipe;
            _requeueQueue.Clear();
            _spawnQueue.Clear();
            _activeZombies.Clear();
        }

        public static int GetAiTimeSliceBucket(int entityId) =>
            (entityId & 0x7FFFFFFF) % BalanceCatalog.AiTimeSliceBucketCount;

        public static int AdvanceAiTimeSliceBucket(int currentBucket) =>
            (currentBucket + 1) % BalanceCatalog.AiTimeSliceBucketCount;
    }
}
