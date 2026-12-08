using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopPerkMachine : CoopInteractable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private PerkType _perkType = PerkType.VanguardRig;

        private int _cachedStateKey = int.MinValue;
        private PerkType _cachedPerkType;
        private int _cachedSp = int.MinValue;
        private string _cachedPrompt = string.Empty;
        private Renderer _renderer;
        private Light _accentLight;
        private MaterialPropertyBlock _propBlock;
        private bool _subscribed;

        public PerkType PerkType => _perkType;
        public bool IsPowerVisualOnline { get; private set; }

        private void Awake()
        {
            _renderer = GetComponentInChildren<Renderer>();
            _accentLight = GetComponentInChildren<Light>(true);
            _propBlock = new MaterialPropertyBlock();
            ApplyPowerStateVisual(false);
        }

        private void OnEnable()
        {
            EnsureMatchSubscription();
        }

        private void Start()
        {
            EnsureMatchSubscription();
        }

        private void EnsureMatchSubscription()
        {
            CoopZombieMatchController match = CoopZombieMatchController.Instance;
            if (match != null && !_subscribed)
            {
                match.PowerGridChanged += ApplyPowerStateVisual;
                _subscribed = true;
                ApplyPowerStateVisual(match.PowerGridOnline);
            }
        }

        private void OnDisable()
        {
            if (_subscribed && CoopZombieMatchController.Instance != null)
                CoopZombieMatchController.Instance.PowerGridChanged -= ApplyPowerStateVisual;
            _subscribed = false;
        }

        public void Configure(PerkType perkType)
        {
            _perkType = perkType;
            _cachedStateKey = int.MinValue;
            ApplyPowerStateVisual(CoopZombieMatchController.Instance != null && CoopZombieMatchController.Instance.PowerGridOnline);
        }

        public void ApplyPowerStateVisual(bool powerOnline)
        {
            IsPowerVisualOnline = powerOnline;
            if (_renderer == null)
                _renderer = GetComponentInChildren<Renderer>();
            if (_accentLight == null)
                _accentLight = GetComponentInChildren<Light>(true);

            Color perkColor = CoopPolygonThemeCatalog.GetPerkColor(_perkType);
            if (_renderer != null)
            {
                if (_propBlock == null)
                    _propBlock = new MaterialPropertyBlock();
                _propBlock.SetColor(EmissionColorId, perkColor * (powerOnline ? 0.95f : 0.06f));
                _renderer.SetPropertyBlock(_propBlock);
            }

            if (_accentLight != null)
            {
                _accentLight.color = perkColor;
                _accentLight.enabled = powerOnline;
            }
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || !match.PowerGridOnline)
                return false;
            if (!match.Catalog.Perks.TryGetValue(_perkType, out PerkSpec spec))
                return false;

            PlayerMatchLedger ledger = match.GetLocalLedger();
            if (ledger.HasPerk(_perkType) || ledger.ActivePerks.Count >= ledger.MaxPerkSlots)
                return false;

            return ledger.SignalPoints >= spec.CostSp;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null) return string.Empty;
            if (!match.Catalog.Perks.TryGetValue(_perkType, out PerkSpec spec))
                return "Perk Offline";

            PlayerMatchLedger ledger = match.GetLocalLedger();
            int stateKey;
            if (!match.PowerGridOnline)
                stateKey = 1;
            else if (ledger.HasPerk(_perkType))
                stateKey = 2;
            else if (ledger.ActivePerks.Count >= ledger.MaxPerkSlots)
                stateKey = 3;
            else if (ledger.SignalPoints < spec.CostSp)
                stateKey = 4;
            else
                stateKey = 5;

            if (_cachedStateKey != stateKey || _cachedPerkType != _perkType || (stateKey == 3 && _cachedSp != ledger.MaxPerkSlots))
            {
                _cachedStateKey = stateKey;
                _cachedPerkType = _perkType;
                _cachedSp = ledger.MaxPerkSlots;
                switch (stateKey)
                {
                    case 1:
                        _cachedPrompt = $"{spec.DisplayName} [REQUIRES FACILITY POWER]";
                        break;
                    case 2:
                        _cachedPrompt = $"{spec.DisplayName} Equipped";
                        break;
                    case 3:
                        _cachedPrompt = $"{spec.DisplayName} [PERK SLOTS FULL {ledger.ActivePerks.Count}/{ledger.MaxPerkSlots}]";
                        break;
                    case 4:
                        _cachedPrompt = $"{spec.DisplayName} [NEED {spec.CostSp} SP]";
                        break;
                    default:
                        _cachedPrompt = $"[E] Drink {spec.DisplayName}  ({spec.CostSp} SP)";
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
}
