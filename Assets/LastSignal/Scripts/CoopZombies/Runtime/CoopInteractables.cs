using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public abstract class CoopInteractable : MonoBehaviour
    {
        public abstract string GetPrompt(CoopZombieMatchController match, CoopPlayerController player);
        public abstract bool TryInteract(CoopZombieMatchController match, CoopPlayerController player);

        public virtual string GetSecondaryPrompt(CoopZombieMatchController match, CoopPlayerController player) => string.Empty;
        public virtual bool TrySecondaryInteract(CoopZombieMatchController match, CoopPlayerController player) => false;
    }

    public sealed class CoopBarricadeWindow : CoopInteractable
    {
        [SerializeField] private string _socketId = "win_01";
        [SerializeField] private string _zoneId = "courtyard";
        [SerializeField] private Transform _exteriorPoint;
        [SerializeField] private Transform _interiorPoint;
        [SerializeField] private GameObject[] _plankVisuals = Array.Empty<GameObject>();

        private int _cachedPlanks = int.MinValue;
        private string _cachedPrompt = string.Empty;

        public SocketId SocketId => new SocketId(_socketId);
        public ZoneId ZoneId => new ZoneId(_zoneId);
        public Vector3 ExteriorPosition => _exteriorPoint != null ? _exteriorPoint.position : transform.position + transform.forward * 1.4f;
        public Vector3 InteriorPosition => _interiorPoint != null ? _interiorPoint.position : transform.position - transform.forward * 1.6f;

        public void Configure(string socketId, string zoneId, Transform exteriorPoint, Transform interiorPoint, GameObject[] plankVisuals)
        {
            _socketId = socketId;
            _zoneId = zoneId;
            _exteriorPoint = exteriorPoint;
            _interiorPoint = interiorPoint;
            _plankVisuals = plankVisuals ?? Array.Empty<GameObject>();
            _cachedPlanks = int.MinValue;
        }

        public void SyncPlanks(int plankCount)
        {
            for (int i = 0; i < _plankVisuals.Length; i++)
            {
                if (_plankVisuals[i] != null)
                    _plankVisuals[i].SetActive(i < plankCount);
            }
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return string.Empty;
            int planks = match.GetBarricadePlanks(SocketId);
            if (_cachedPlanks != planks)
            {
                _cachedPlanks = planks;
                _cachedPrompt = planks >= BalanceCatalog.MaxBarricadePlanks
                    ? $"Barricade Repaired ({planks}/{BalanceCatalog.MaxBarricadePlanks})"
                    : $"[F] Repair Barricade ({planks}/{BalanceCatalog.MaxBarricadePlanks})  +{BalanceCatalog.BarricadeRepairSpReward} SP";
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return false;
            bool repaired = match.TryRepairBarricade(SocketId);
            if (repaired) SyncPlanks(match.GetBarricadePlanks(SocketId));
            return repaired;
        }
    }

    public sealed class CoopZoneDoor : CoopInteractable
    {
        [SerializeField] private string _zoneId = "north_yard";
        [SerializeField] private string _zoneDisplayName = "North Signal Yard";
        [SerializeField] private int _costSp = 1000;
        [SerializeField] private GameObject _doorBarrierRoot;

        private bool _hasCachedPrompt;
        private bool _cachedUnlocked;
        private string _cachedPrompt = string.Empty;

        public ZoneId ZoneId => new ZoneId(_zoneId);
        public int CostSp => _costSp;
        public bool IsUnlocked { get; private set; }

        public void Configure(string zoneId, string displayName, int costSp, GameObject barrierRoot)
        {
            _zoneId = zoneId;
            _zoneDisplayName = displayName;
            _costSp = costSp;
            _doorBarrierRoot = barrierRoot;
            _hasCachedPrompt = false;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            bool unlocked = IsUnlocked;
            if (!_hasCachedPrompt || _cachedUnlocked != unlocked)
            {
                _hasCachedPrompt = true;
                _cachedUnlocked = unlocked;
                _cachedPrompt = unlocked
                    ? $"{_zoneDisplayName} Unlocked"
                    : $"[F] Open {_zoneDisplayName}  ({CostSp} SP)";
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (IsUnlocked || match == null) return false;
            if (!match.TryUnlockZoneDoor(ZoneId, _zoneDisplayName, _costSp))
                return false;

            IsUnlocked = true;
            if (_doorBarrierRoot != null)
                _doorBarrierRoot.SetActive(false);
            return true;
        }
    }

    public sealed class CoopWallBuy : CoopInteractable
    {
        [SerializeField] private string _weaponId = "wpn_compact_45";

        private bool _hasCachedPrompt;
        private bool _cachedOwned;
        private string _cachedWeaponId;
        private string _cachedPrompt = string.Empty;

        public WeaponId WeaponId => new WeaponId(_weaponId);

        public void Configure(string weaponId)
        {
            _weaponId = weaponId;
            _hasCachedPrompt = false;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || player.Loadout == null) return string.Empty;
            if (!match.Catalog.Weapons.TryGetValue(WeaponId, out WeaponSpec spec))
                return "Unknown Weapon";

            bool owned = player.Loadout.OwnsWeapon(WeaponId);
            if (!_hasCachedPrompt || _cachedOwned != owned || !string.Equals(_cachedWeaponId, _weaponId, StringComparison.Ordinal))
            {
                _hasCachedPrompt = true;
                _cachedOwned = owned;
                _cachedWeaponId = _weaponId;
                int cost = owned ? Math.Max(250, spec.WallBuyCostSp / 2) : spec.WallBuyCostSp;
                string verb = owned ? "Buy Ammo" : $"Buy {spec.DisplayName}";
                _cachedPrompt = $"[F] {verb}  ({cost} SP)";
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.TryBuyWallWeapon(player, WeaponId);
        }
    }

    public sealed class CoopSupplyBox : CoopInteractable
    {
        private static readonly string SupplyBoxPrompt = $"[F] Mystery Supply Box  ({BalanceCatalog.SupplyBoxCostSp} SP)";

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            return SupplyBoxPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.TryRollSupplyBox(player);
        }
    }

    public sealed class CoopPowerGenerator : CoopInteractable
    {
        private static readonly string OnlinePrompt = "Power Grid: ONLINE";
        private static readonly string ActivatePrompt = $"[F] Activate Facility Power Grid  ({BalanceCatalog.GeneratorActivationCostSp} SP)";

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return string.Empty;
            return match.PowerGridOnline ? OnlinePrompt : ActivatePrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryActivatePower();
        }
    }

    public sealed class CoopPerkMachine : CoopInteractable
    {
        [SerializeField] private PerkType _perkType = PerkType.VanguardRig;

        private int _cachedStateKey = int.MinValue;
        private PerkType _cachedPerkType;
        private string _cachedPrompt = string.Empty;

        public PerkType PerkType => _perkType;

        public void Configure(PerkType perkType)
        {
            _perkType = perkType;
            _cachedStateKey = int.MinValue;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null) return string.Empty;
            if (!match.Catalog.Perks.TryGetValue(_perkType, out PerkSpec spec))
                return "Perk Offline";

            int stateKey = !match.PowerGridOnline ? 1 : (match.HasPerk(_perkType) ? 2 : 3);
            if (_cachedStateKey != stateKey || _cachedPerkType != _perkType)
            {
                _cachedStateKey = stateKey;
                _cachedPerkType = _perkType;
                switch (stateKey)
                {
                    case 1:
                        _cachedPrompt = $"{spec.DisplayName} (Requires Power Grid)";
                        break;
                    case 2:
                        _cachedPrompt = $"{spec.DisplayName} Equipped";
                        break;
                    default:
                        _cachedPrompt = $"[F] Drink {spec.DisplayName}  ({spec.CostSp} SP)";
                        break;
                }
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryBuyPerk(_perkType);
        }
    }

    public sealed class CoopOverclockBench : CoopInteractable
    {
        private const string OfflinePrompt = "Overclock Bench (Requires Power Grid)";

        private static readonly AmmoModType[] ModCycle =
        {
            AmmoModType.Incendiary,
            AmmoModType.CryoSlow,
            AmmoModType.ArcChain,
            AmmoModType.ArmorShred
        };

        private int _modIndex;
        private int _cachedPromptState = int.MinValue;
        private string _cachedWeaponId;
        private OverclockTier _cachedTier;
        private string _cachedPrompt = string.Empty;

        private int _cachedModIndex = -1;
        private string _cachedSecondaryPrompt = string.Empty;

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || player.Loadout?.ActiveSlot == null)
                return string.Empty;

            if (!match.PowerGridOnline)
                return OfflinePrompt;

            WeaponSlotState activeSlot = player.Loadout.ActiveSlot;
            string weaponId = activeSlot.Spec.Id.Value;
            OverclockTier current = activeSlot.OverclockTier;
            int promptState = current >= OverclockTier.Tier3 ? 1 : 2;

            if (_cachedPromptState != promptState ||
                _cachedTier != current ||
                !string.Equals(_cachedWeaponId, weaponId, StringComparison.Ordinal))
            {
                _cachedPromptState = promptState;
                _cachedTier = current;
                _cachedWeaponId = weaponId;

                if (promptState == 1)
                {
                    _cachedPrompt = $"{activeSlot.Spec.DisplayName} MAX OVERCLOCK [Tier 3]";
                }
                else
                {
                    OverclockTier next = (OverclockTier)((int)current + 1);
                    BalanceCatalog.GetOverclockCost(next, out int sp, out int salvage);
                    _cachedPrompt = $"[F] Overclock {activeSlot.Spec.DisplayName} -> {next}  ({sp} SP + {salvage} Salvage)";
                }
            }
            return _cachedPrompt;
        }

        public override string GetSecondaryPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || !match.PowerGridOnline) return string.Empty;
            int idx = _modIndex % ModCycle.Length;
            if (_cachedModIndex != idx)
            {
                _cachedModIndex = idx;
                AmmoModType nextMod = ModCycle[idx];
                _cachedSecondaryPrompt = $"[H] Install {nextMod} Ammo Mod  ({BalanceCatalog.AmmoModCostSp} SP + {BalanceCatalog.AmmoModCostSalvage} Salvage)";
            }
            return _cachedSecondaryPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.TryOverclockWeapon(player);
        }

        public override bool TrySecondaryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null) return false;
            AmmoModType mod = ModCycle[_modIndex % ModCycle.Length];
            bool ok = match.TryPurchaseAmmoMod(player, mod);
            if (ok) _modIndex = (_modIndex + 1) % ModCycle.Length;
            return ok;
        }
    }

    public sealed class CoopExfilRadio : CoopInteractable
    {
        private static readonly string LockedPrompt = $"Exfil Radio (Unlocks at Wave {WaveDirectorDomain.ExfilUnlockWave})";
        private const string ReadyPrompt = "[F] Call Emergency Exfil Chopper (60s Siege)";

        private int _cachedExfilSeconds = int.MinValue;
        private string _cachedSiegePrompt = string.Empty;

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return string.Empty;
            if (match.Phase == MatchPhase.ExfilSiege)
            {
                int roundedSec = Mathf.Max(0, Mathf.RoundToInt(match.ExfilRemainingSeconds));
                if (_cachedExfilSeconds != roundedSec)
                {
                    _cachedExfilSeconds = roundedSec;
                    _cachedSiegePrompt = $"EXFIL INBOUND — Hold Courtyard ({roundedSec}s)";
                }
                return _cachedSiegePrompt;
            }
            if (match.CurrentWave < WaveDirectorDomain.ExfilUnlockWave)
                return LockedPrompt;
            return ReadyPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryStartExfil();
        }
    }

    public sealed class CoopZombieSpawnPoint : MonoBehaviour
    {
        [SerializeField] private string _zoneId = "courtyard";
        [SerializeField] private CoopBarricadeWindow _barricade;

        public ZoneId ZoneId => new ZoneId(_zoneId);
        public CoopBarricadeWindow Barricade => _barricade;

        public void Configure(string zoneId, CoopBarricadeWindow barricade)
        {
            _zoneId = zoneId;
            _barricade = barricade;
        }
    }
}
