using System;
using System.Collections.Generic;

namespace LastSignal.CoopZombies.Domain
{
    public enum TransactionStatus
    {
        Committed = 0,
        DuplicateIgnored = 1,
        InsufficientFunds = 2,
        PowerOffline = 3,
        AlreadyOwned = 4,
        PerkSlotsFull = 5,
        ZoneAlreadyUnlocked = 6,
        BarricadeFull = 7,
        InvalidState = 8
    }

    public enum CombatRewardType
    {
        Hit = 0,
        BodyKill = 1,
        HeadshotKill = 2,
        MeleeKill = 3,
        ReviveTeammate = 4,
        RelayQuestStep = 5,
        HeadPopBonus = 6
    }

    public readonly struct TransactionResult
    {
        public TransactionStatus Status { get; }
        public int SignalPointsDelta { get; }
        public int SalvageDelta { get; }
        public bool Succeeded => Status == TransactionStatus.Committed;

        public TransactionResult(TransactionStatus status, int signalPointsDelta = 0, int salvageDelta = 0)
        {
            Status = status;
            SignalPointsDelta = signalPointsDelta;
            SalvageDelta = salvageDelta;
        }
    }

    public sealed class PlayerMatchLedger
    {
        public MatchPlayerId PlayerId { get; }
        public int SignalPoints { get; internal set; }
        public int Salvage { get; internal set; }
        public int BarricadeSpEarnedThisWave { get; internal set; }
        public int MaxPerkSlots { get; internal set; } = BalanceCatalog.DefaultMaxPerkSlots;
        public OverclockTier WeaponOverclockTier { get; internal set; } = OverclockTier.Tier0;
        public AmmoModType WeaponAmmoMod { get; internal set; } = AmmoModType.None;
        public bool IsDowned { get; internal set; }
        public bool IsDead { get; internal set; }
        public float DownedElapsedSeconds { get; internal set; }
        public int PerksDecayedCount { get; internal set; }
        public int NoiseDecoyCharges { get; internal set; }

        private readonly List<PerkType> _activePerks = new List<PerkType>(BalanceCatalog.ExpandedMaxPerkSlots);
        public IReadOnlyList<PerkType> ActivePerks => _activePerks;

        public PlayerMatchLedger(MatchPlayerId playerId, int startingSp = 500)
        {
            PlayerId = playerId;
            SignalPoints = startingSp;
        }

        public bool HasPerk(PerkType perk) => _activePerks.Contains(perk);
        internal void AddPerk(PerkType perk) => _activePerks.Add(perk);
        internal bool RemoveLastPerk()
        {
            if (_activePerks.Count == 0) return false;
            _activePerks.RemoveAt(_activePerks.Count - 1);
            return true;
        }

        internal void Reset(int startingSp)
        {
            SignalPoints = startingSp;
            Salvage = 0;
            BarricadeSpEarnedThisWave = 0;
            MaxPerkSlots = BalanceCatalog.DefaultMaxPerkSlots;
            WeaponOverclockTier = OverclockTier.Tier0;
            WeaponAmmoMod = AmmoModType.None;
            IsDowned = false;
            IsDead = false;
            DownedElapsedSeconds = 0f;
            PerksDecayedCount = 0;
            NoiseDecoyCharges = 0;
            _activePerks.Clear();
        }
    }

    /// <summary>
    /// Host-Authoritative Idempotent Escrow Engine for SP, Salvage, Zone Doors, Power Grid,
    /// Barricades, Field Perks, Overclock Workbench, and Downed Perk Decay (LS-DOC-04/08/09/14).
    /// </summary>
    public sealed class CoopEconomyEscrow
    {
        private readonly BalanceCatalog _catalog;
        private readonly Dictionary<MatchPlayerId, PlayerMatchLedger> _players =
            new Dictionary<MatchPlayerId, PlayerMatchLedger>();
        private readonly HashSet<CommandId> _processedCommands = new HashSet<CommandId>();
        private readonly HashSet<ZoneId> _unlockedZones = new HashSet<ZoneId>();
        private readonly Dictionary<SocketId, int> _barricadePlanks = new Dictionary<SocketId, int>();

        public bool PowerGridOnline { get; private set; }
        public IReadOnlyCollection<ZoneId> UnlockedZones => _unlockedZones;

        public CoopEconomyEscrow(BalanceCatalog catalog)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        }

        public PlayerMatchLedger RegisterPlayer(MatchPlayerId playerId, int startingSp = 500)
        {
            if (_players.ContainsKey(playerId))
                throw new InvalidOperationException($"Player {playerId} is already registered.");
            var ledger = new PlayerMatchLedger(playerId, startingSp);
            _players[playerId] = ledger;
            return ledger;
        }

        public PlayerMatchLedger GetPlayer(MatchPlayerId playerId)
        {
            if (!_players.TryGetValue(playerId, out var ledger))
                throw new KeyNotFoundException($"Player {playerId} not registered.");
            return ledger;
        }

        public void RegisterBarricade(SocketId socketId, int initialPlanks = BalanceCatalog.MaxBarricadePlanks)
        {
            int clamped = Math.Max(0, Math.Min(BalanceCatalog.MaxBarricadePlanks, initialPlanks));
            _barricadePlanks[socketId] = clamped;
        }

        public int GetBarricadePlanks(SocketId socketId)
        {
            return _barricadePlanks.TryGetValue(socketId, out int count) ? count : 0;
        }

        public bool DamageBarricade(SocketId socketId)
        {
            if (!_barricadePlanks.TryGetValue(socketId, out int count) || count <= 0)
                return false;
            _barricadePlanks[socketId] = count - 1;
            return true;
        }

        public void OnNewWave()
        {
            foreach (var ledger in _players.Values)
                ledger.BarricadeSpEarnedThisWave = 0;
        }

        public TransactionResult AwardCombatAction(CommandId commandId, MatchPlayerId playerId, CombatRewardType rewardType, bool doubleSignalActive)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);

            int baseSp;
            switch (rewardType)
            {
                case CombatRewardType.Hit: baseSp = BalanceCatalog.MeleeHitSpReward; break;
                case CombatRewardType.BodyKill: baseSp = BalanceCatalog.BodyKillSpReward; break;
                case CombatRewardType.HeadshotKill: baseSp = BalanceCatalog.HeadshotKillSpReward; break;
                case CombatRewardType.MeleeKill: baseSp = BalanceCatalog.MeleeKillSpReward; break;
                case CombatRewardType.ReviveTeammate: baseSp = 150; break;
                case CombatRewardType.RelayQuestStep: baseSp = 500; break;
                case CombatRewardType.HeadPopBonus: baseSp = BalanceCatalog.HeadPopCritBonusSp; break;
                default: return new TransactionResult(TransactionStatus.InvalidState);
            }

            int awarded = doubleSignalActive ? baseSp * 2 : baseSp;
            ledger.SignalPoints += awarded;
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: awarded);
        }

        public void GrantSalvage(MatchPlayerId playerId, int amount)
        {
            if (amount <= 0) return;
            GetPlayer(playerId).Salvage += amount;
        }

        /// <summary>
        /// Host-authoritative idempotent SP deduction for Wall Buys, Ammo Refills, and Mystery Supply Box.
        /// </summary>
        public TransactionResult SpendSignalPoints(CommandId commandId, MatchPlayerId playerId, int costSp)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (costSp < 0)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < costSp)
                return new TransactionResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints -= costSp;
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp);
        }

        /// <summary>
        /// Repairs 1 plank on socketId up to 6. Awards +15 SP capped at 150 SP/wave (REQ-ECO-001),
        /// while still permitting physical plank repair after the SP cap is reached.
        /// </summary>
        public TransactionResult RepairBarricade(CommandId commandId, MatchPlayerId playerId, SocketId socketId)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (!_barricadePlanks.TryGetValue(socketId, out int planks))
                return new TransactionResult(TransactionStatus.InvalidState);
            if (planks >= BalanceCatalog.MaxBarricadePlanks)
                return new TransactionResult(TransactionStatus.BarricadeFull);

            _barricadePlanks[socketId] = planks + 1;

            int remainingCap = Math.Max(0, BalanceCatalog.BarricadeWaveSpCap - ledger.BarricadeSpEarnedThisWave);
            int spDelta = Math.Min(BalanceCatalog.BarricadeRepairSpReward, remainingCap);
            ledger.BarricadeSpEarnedThisWave += spDelta;
            ledger.SignalPoints += spDelta;

            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: spDelta);
        }

        public TransactionResult UnlockZoneDoor(CommandId commandId, MatchPlayerId playerId, ZoneId zoneId, int costSp)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (costSp < 0)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (_unlockedZones.Contains(zoneId))
                return new TransactionResult(TransactionStatus.ZoneAlreadyUnlocked);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < costSp)
                return new TransactionResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints -= costSp;
            _unlockedZones.Add(zoneId);
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp);
        }

        public TransactionResult ActivatePowerGrid(CommandId commandId, MatchPlayerId playerId, int costSp = BalanceCatalog.GeneratorActivationCostSp)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (costSp < 0)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (PowerGridOnline)
                return new TransactionResult(TransactionStatus.AlreadyOwned);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < costSp)
                return new TransactionResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints -= costSp;
            PowerGridOnline = true;
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp);
        }

        public TransactionResult PurchasePerk(CommandId commandId, MatchPlayerId playerId, PerkType perk)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (!PowerGridOnline)
                return new TransactionResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (ledger.HasPerk(perk))
                return new TransactionResult(TransactionStatus.AlreadyOwned);
            if (ledger.ActivePerks.Count >= ledger.MaxPerkSlots)
                return new TransactionResult(TransactionStatus.PerkSlotsFull);
            if (!_catalog.Perks.TryGetValue(perk, out var spec))
                return new TransactionResult(TransactionStatus.InvalidState);
            if (ledger.SignalPoints < spec.CostSp)
                return new TransactionResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints -= spec.CostSp;
            ledger.AddPerk(perk);
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -spec.CostSp);
        }

        public TransactionResult PurchaseOverclock(CommandId commandId, MatchPlayerId playerId, OverclockTier targetTier)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (!PowerGridOnline)
                return new TransactionResult(TransactionStatus.PowerOffline);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if ((int)targetTier != (int)ledger.WeaponOverclockTier + 1)
                return new TransactionResult(TransactionStatus.InvalidState);

            BalanceCatalog.GetOverclockCost(targetTier, out int costSp, out int costSalvage);
            // Atomic dual-currency check: never deduct SP if Salvage is insufficient
            if (ledger.SignalPoints < costSp || ledger.Salvage < costSalvage)
                return new TransactionResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints -= costSp;
            ledger.Salvage -= costSalvage;
            ledger.WeaponOverclockTier = targetTier;
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: -costSp, salvageDelta: -costSalvage);
        }

        public TransactionResult PurchaseAmmoMod(CommandId commandId, MatchPlayerId playerId, AmmoModType mod)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (!PowerGridOnline)
                return new TransactionResult(TransactionStatus.PowerOffline);
            if (mod == AmmoModType.None)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (ledger.WeaponAmmoMod == mod)
                return new TransactionResult(TransactionStatus.AlreadyOwned);
            if (ledger.SignalPoints < BalanceCatalog.AmmoModCostSp || ledger.Salvage < BalanceCatalog.AmmoModCostSalvage)
                return new TransactionResult(TransactionStatus.InsufficientFunds);

            ledger.SignalPoints -= BalanceCatalog.AmmoModCostSp;
            ledger.Salvage -= BalanceCatalog.AmmoModCostSalvage;
            ledger.WeaponAmmoMod = mod;
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed,
                signalPointsDelta: -BalanceCatalog.AmmoModCostSp,
                salvageDelta: -BalanceCatalog.AmmoModCostSalvage);
        }

        public TransactionResult CraftNoiseDecoy(CommandId commandId, MatchPlayerId playerId)
        {
            if (commandId.Sequence <= 0)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (ledger.NoiseDecoyCharges >= BalanceCatalog.NoiseDecoyMaxCharges)
                return new TransactionResult(TransactionStatus.AlreadyOwned);
            if (ledger.Salvage < BalanceCatalog.NoiseDecoySalvageCost)
                return new TransactionResult(TransactionStatus.InsufficientFunds);

            ledger.Salvage -= BalanceCatalog.NoiseDecoySalvageCost;
            ledger.NoiseDecoyCharges++;
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, salvageDelta: -BalanceCatalog.NoiseDecoySalvageCost);
        }

        public TransactionStatus TryConsumeNoiseDecoy(CommandId commandId, MatchPlayerId playerId)
        {
            if (commandId.Sequence <= 0)
                return TransactionStatus.InvalidState;
            if (_processedCommands.Contains(commandId))
                return TransactionStatus.DuplicateIgnored;
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return TransactionStatus.InvalidState;
            if (ledger.NoiseDecoyCharges <= 0)
                return TransactionStatus.InsufficientFunds;

            ledger.NoiseDecoyCharges--;
            _processedCommands.Add(commandId);
            return TransactionStatus.Committed;
        }

        public bool TryConsumeNoiseDecoy(MatchPlayerId playerId)
        {
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDowned || ledger.IsDead)
                return false;
            if (ledger.NoiseDecoyCharges <= 0)
                return false;

            ledger.NoiseDecoyCharges--;
            return true;
        }

        public void GrantNoiseDecoyCharges(MatchPlayerId playerId, int count)
        {
            if (count <= 0) return;
            if (!_players.TryGetValue(playerId, out var ledger) || ledger.IsDead)
                return;
            int remainingCapacity = BalanceCatalog.NoiseDecoyMaxCharges - ledger.NoiseDecoyCharges;
            if (remainingCapacity <= 0) return;
            ledger.NoiseDecoyCharges += Math.Min(count, remainingCapacity);
        }

        public void RefillLivingSquadTacticalCharges(int chargesToAdd = 1)
        {
            if (chargesToAdd <= 0)
                return;

            foreach (var ledger in _players.Values)
            {
                if (ledger.IsDead)
                    continue;

                int remainingCapacity = BalanceCatalog.NoiseDecoyMaxCharges - ledger.NoiseDecoyCharges;
                if (remainingCapacity > 0)
                    ledger.NoiseDecoyCharges += Math.Min(chargesToAdd, remainingCapacity);
            }
        }

        public void Reset(int startingSp = 500)
        {
            _processedCommands.Clear();
            _unlockedZones.Clear();
            PowerGridOnline = false;

            foreach (var ledger in _players.Values)
                ledger.Reset(startingSp);
        }

        public void EnterDownedState(MatchPlayerId playerId)
        {
            var ledger = GetPlayer(playerId);
            if (ledger.IsDead) return;
            ledger.IsDowned = true;
            ledger.DownedElapsedSeconds = 0f;
            ledger.PerksDecayedCount = 0;
        }

        /// <summary>
        /// Advances downed bleedout timer (45s) and progressive perk decay (>15s: 1 perk per 10s, REQ-SUR-001).
        /// </summary>
        public void TickDownedState(MatchPlayerId playerId, float deltaSeconds)
        {
            if (deltaSeconds < 0f) throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            var ledger = GetPlayer(playerId);
            if (!ledger.IsDowned || ledger.IsDead) return;

            ledger.DownedElapsedSeconds += deltaSeconds;

            if (ledger.DownedElapsedSeconds >= BalanceCatalog.DownedGraceBeforeDecaySeconds)
            {
                float overGrace = ledger.DownedElapsedSeconds - BalanceCatalog.DownedGraceBeforeDecaySeconds;
                int expectedDecayed = 1 + (int)Math.Floor(overGrace / BalanceCatalog.DownedPerkDecayIntervalSeconds);
                while (ledger.PerksDecayedCount < expectedDecayed)
                {
                    ledger.RemoveLastPerk();
                    ledger.PerksDecayedCount++;
                }
            }

            if (ledger.DownedElapsedSeconds >= BalanceCatalog.DownedBleedoutSeconds)
            {
                ledger.IsDowned = false;
                ledger.IsDead = true;
                while (ledger.RemoveLastPerk()) { }
            }
        }

        public TransactionResult RevivePlayer(CommandId commandId, MatchPlayerId rescuerId, MatchPlayerId downedId)
        {
            if (_processedCommands.Contains(commandId))
                return new TransactionResult(TransactionStatus.DuplicateIgnored);
            if (!_players.TryGetValue(rescuerId, out var rescuer) || rescuer.IsDowned || rescuer.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);
            if (!_players.TryGetValue(downedId, out var downed) || !downed.IsDowned || downed.IsDead)
                return new TransactionResult(TransactionStatus.InvalidState);

            downed.IsDowned = false;
            downed.DownedElapsedSeconds = 0f;
            rescuer.SignalPoints += 150;
            _processedCommands.Add(commandId);
            return new TransactionResult(TransactionStatus.Committed, signalPointsDelta: 150);
        }
    }
}
