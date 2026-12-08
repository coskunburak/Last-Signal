using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopArenaStationKind : byte
    {
        ZoneDoor = 0,
        WallBuy = 1,
        SupplyBox = 2,
        Barricade = 3,
        PowerGenerator = 4,
        PerkMachine = 5,
        OverclockBench = 6,
        ArenaTrap = 7
    }

    public static class CoopArenaStationCatalog
    {
        public const int StationTypeCount = 8;

        public static bool Classify(CoopInteractable interactable, out CoopArenaStationKind kind)
        {
            if (interactable is CoopZoneDoor) { kind = CoopArenaStationKind.ZoneDoor; return true; }
            if (interactable is CoopWallBuy) { kind = CoopArenaStationKind.WallBuy; return true; }
            if (interactable is CoopSupplyBoxInteractable) { kind = CoopArenaStationKind.SupplyBox; return true; }
            if (interactable is CoopBarricadeWindow) { kind = CoopArenaStationKind.Barricade; return true; }
            if (interactable is CoopPowerGenerator) { kind = CoopArenaStationKind.PowerGenerator; return true; }
            if (interactable is CoopPerkMachine) { kind = CoopArenaStationKind.PerkMachine; return true; }
            if (interactable is CoopOverclockBench) { kind = CoopArenaStationKind.OverclockBench; return true; }
            if (interactable is CoopArenaTrapInteractable) { kind = CoopArenaStationKind.ArenaTrap; return true; }
            kind = default;
            return false;
        }
    }

    public readonly struct InteractPromptState
    {
        public readonly bool IsVisible;
        public readonly bool CanExecute;
        public readonly InteractPriority Priority;
        public readonly int StationNetworkId;
        public readonly int CostSp;
        public readonly int CostSalvage;
        public readonly InteractDeniedReason DeniedReason;
        public readonly string DisplayText;

        public InteractPromptState(
            bool isVisible,
            bool canExecute,
            InteractPriority priority,
            int stationNetworkId,
            int costSp,
            int costSalvage,
            InteractDeniedReason deniedReason,
            string displayText)
        {
            IsVisible = isVisible;
            CanExecute = canExecute;
            Priority = priority;
            StationNetworkId = stationNetworkId;
            CostSp = costSp;
            CostSalvage = costSalvage;
            DeniedReason = deniedReason;
            DisplayText = displayText ?? string.Empty;
        }
    }

    public interface ICoopInteractable
    {
        int StationId { get; }
        InteractPriority Priority { get; }
        float MaxRangeMeters { get; }
        Transform InteractionAnchor { get; }
        InteractPromptState EvaluateForPlayer(CoopZombieMatchController match, CoopPlayerController player);
    }

    /// <summary>
    /// Tier 1 Interactable (ReviveTeammate, 2.50m, Hold E: 4.0s / 2.0s w/ FieldMedic).
    /// Strictly overrides Barricades and Stations in CoopInteractionSensor (REQ-INT-001).
    /// </summary>
    public sealed class CoopDownedTeammateInteractable : CoopInteractable
    {
        [SerializeField] private int _targetPlayerSlot = 2;
        [SerializeField] private string _teammateName = "Squadmate";
        [SerializeField] private bool _isDowned = true;

        private bool _cachedDowned;
        private bool _hasCache;
        private string _cachedPrompt = string.Empty;

        public int TargetPlayerSlot => _targetPlayerSlot;
        public bool IsDowned => _isDowned;
        public override InteractPriority Priority => InteractPriority.ReviveTeammate;
        public override float MaxRangeMeters => BalanceCatalog.ReviveInteractRangeMeters;

        public void Configure(int targetPlayerSlot, string teammateName, bool isDowned)
        {
            _targetPlayerSlot = Mathf.Clamp(targetPlayerSlot, 1, 4);
            _teammateName = string.IsNullOrEmpty(teammateName) ? "Squadmate" : teammateName;
            _isDowned = isDowned;
            _hasCache = false;
        }

        public void SetDownedState(bool downed)
        {
            _isDowned = downed;
            _hasCache = false;
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            return _isDowned && match != null && player != null;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (!_isDowned)
                return string.Empty;

            if (!_hasCache || _cachedDowned != _isDowned)
            {
                _hasCache = true;
                _cachedDowned = _isDowned;
                _cachedPrompt = $"[HOLD E] Revive {_teammateName} (+{BalanceCatalog.ReviveRewardSp} SP)";
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (!_isDowned || match == null)
                return false;

            if (!match.TryCompleteTeammateRevive(_targetPlayerSlot))
                return false;

            _isDowned = false;
            _hasCache = false;
            return true;
        }
    }

    /// <summary>
    /// Tier 2 Interactable hook for squad-wide Power-Up orbs (arbitrated above Barricade &amp; Stations).
    /// </summary>
    public sealed class CoopPowerUpInteractable : CoopInteractable
    {
        [SerializeField] private string _powerUpLabel = "Power-Up Orb";
        [SerializeField] private bool _isAvailable = true;

        public override InteractPriority Priority => InteractPriority.PowerUpOrb;
        public override float MaxRangeMeters => BalanceCatalog.StationInteractRangeMeters;

        public void Configure(string label, bool available = true)
        {
            _powerUpLabel = string.IsNullOrEmpty(label) ? "Power-Up Orb" : label;
            _isAvailable = available;
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player) => _isAvailable;

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            return _isAvailable ? _powerUpLabel : string.Empty;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (!_isAvailable)
                return false;
            _isAvailable = false;
            return true;
        }
    }
}
