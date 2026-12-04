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

        public QueuedZombieEntry(ZombieArchetype archetype, float initialHealth, int requeuedEntityId = 0)
        {
            Archetype = archetype;
            InitialHealth = initialHealth;
            RequeuedEntityId = requeuedEntityId;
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
        public const int MaxActiveCap = 40;
        public const int ExfilUnlockWave = 15;
        public const int BlackoutBonusSalvage = 100;

        private readonly BalanceCatalog _catalog;
        private readonly Queue<QueuedZombieEntry> _spawnQueue = new Queue<QueuedZombieEntry>();
        private readonly Dictionary<int, float> _activeZombiesHp = new Dictionary<int, float>();
        private int _nextEntityId = 1;

        public MatchPhase Phase { get; private set; } = MatchPhase.Lobby;
        public int CurrentWave { get; private set; }
        public int PlayerCount { get; private set; }
        public int ActiveCap => CalculateActiveCap(PlayerCount);
        public int PendingInQueue => _spawnQueue.Count;
        public int ActiveCount => _activeZombiesHp.Count;
        public int RemainingTotal => _spawnQueue.Count + _activeZombiesHp.Count;
        public bool IsBlackoutWave => CurrentWave > 0 && CurrentWave % 5 == 0;
        public bool CanStartExfil => CurrentWave >= ExfilUnlockWave &&
            (Phase == MatchPhase.Intermission || Phase == MatchPhase.Active || Phase == MatchPhase.Spawning || Phase == MatchPhase.BlackoutWave);

        public WaveDirectorDomain(BalanceCatalog catalog, int playerCount)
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
            _spawnQueue.Clear();
            _activeZombiesHp.Clear();
            Phase = MatchPhase.Intermission;
        }

        public void BeginNextWave()
        {
            if (Phase != MatchPhase.Intermission && Phase != MatchPhase.EndlessMode)
                throw new InvalidOperationException($"Cannot begin wave from phase {Phase}.");

            CurrentWave++;
            _spawnQueue.Clear();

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

        private static ZombieArchetype SelectArchetypeForSlot(int wave, int index, bool blackout)
        {
            if (blackout)
                return (index % 4 == 0 && wave >= 10) ? ZombieArchetype.Runner : ZombieArchetype.Stalker;

            if (wave >= 7 && index % 9 == 4)
                return ZombieArchetype.ArmoredRiot;
            if (wave >= 5 && index % 11 == 5)
                return ZombieArchetype.Howler;
            if (wave >= 3 && index % 4 == 1)
                return ZombieArchetype.Runner;

            return ZombieArchetype.Shambler;
        }

        public bool TrySpawnNext(out int entityId, out QueuedZombieEntry entry)
        {
            if (_spawnQueue.Count == 0 || _activeZombiesHp.Count >= ActiveCap)
            {
                entityId = 0;
                entry = default;
                return false;
            }

            entry = _spawnQueue.Dequeue();
            entityId = entry.RequeuedEntityId > 0 ? entry.RequeuedEntityId : _nextEntityId++;
            _activeZombiesHp[entityId] = entry.InitialHealth;

            if (_spawnQueue.Count == 0 && Phase == MatchPhase.Spawning)
                Phase = MatchPhase.Active;

            return true;
        }

        /// <summary>
        /// Re-queues a zombie stranded >45m or unreachable for 12s while preserving remaining HP (REQ-AI-003).
        /// </summary>
        public bool RequeueStrandedZombie(int entityId, ZombieArchetype archetype, float remainingHp)
        {
            if (remainingHp <= 0f || !_activeZombiesHp.Remove(entityId))
                return false;

            _spawnQueue.Enqueue(new QueuedZombieEntry(archetype, remainingHp, entityId));
            return true;
        }

        public bool RegisterZombieKilled(int entityId, out WaveClearReward? clearReward)
        {
            clearReward = null;
            if (!_activeZombiesHp.Remove(entityId))
                return false;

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
        /// Dynamically scales down remaining unspawned queue on client disconnect without softlocking (REQ-NET-002).
        /// </summary>
        public void OnPlayerDisconnected(int remainingPlayers)
        {
            if (remainingPlayers < 1 || remainingPlayers > 4)
                throw new ArgumentOutOfRangeException(nameof(remainingPlayers), "RemainingPlayers must be 1..4.");
            if (remainingPlayers >= PlayerCount)
                return;

            double ratio = (1.0 + 0.45 * (remainingPlayers - 1)) / (1.0 + 0.45 * (PlayerCount - 1));
            PlayerCount = remainingPlayers;

            if (_spawnQueue.Count > 1)
            {
                int targetQueue = Math.Max(1, (int)Math.Round(_spawnQueue.Count * ratio, MidpointRounding.AwayFromZero));
                var trimmed = new Queue<QueuedZombieEntry>(targetQueue);
                while (trimmed.Count < targetQueue && _spawnQueue.Count > 0)
                    trimmed.Enqueue(_spawnQueue.Dequeue());
                _spawnQueue.Clear();
                while (trimmed.Count > 0)
                    _spawnQueue.Enqueue(trimmed.Dequeue());
            }
        }

        public void BeginExfilSiege()
        {
            if (!CanStartExfil)
                throw new InvalidOperationException($"Exfil requires wave >= {ExfilUnlockWave} and active/intermission state.");
            Phase = MatchPhase.ExfilSiege;
        }

        public void CompleteExfil(bool continueEndless)
        {
            if (Phase != MatchPhase.ExfilSiege)
                throw new InvalidOperationException("Exfil can only complete from ExfilSiege.");
            Phase = continueEndless ? MatchPhase.EndlessMode : MatchPhase.VictoryExfil;
        }

        public void TriggerSquadWipe()
        {
            Phase = MatchPhase.SquadWipe;
            _spawnQueue.Clear();
        }

        public static int GetAiTimeSliceBucket(int entityId) =>
            (entityId & 0x7FFFFFFF) % BalanceCatalog.AiTimeSliceBucketCount;

        public static int AdvanceAiTimeSliceBucket(int currentBucket) =>
            (currentBucket + 1) % BalanceCatalog.AiTimeSliceBucketCount;
    }
}
