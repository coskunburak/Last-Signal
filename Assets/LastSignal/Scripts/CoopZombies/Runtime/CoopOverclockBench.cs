using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopOverclockBench : CoopInteractable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private const string OfflinePrompt = "Overclock Bench [REQUIRES FACILITY POWER]";
        private const string OpenOverlayPrompt = "[E] Open Signal Overclock Bench";
        private const string CloseOverlayPrompt = "[E] Close Signal Overclock Bench";
        private const string DecoyFullPrompt = "Noise Decoy FULL [2/2]";

        private static readonly AmmoModType[] ModCycle =
        {
            AmmoModType.Incendiary,
            AmmoModType.CryoSlow,
            AmmoModType.ArcChain,
            AmmoModType.ArmorShred
        };

        private int _modIndex;
        private int _cachedDecoyCharges = int.MinValue;
        private string _cachedTertiaryPrompt = string.Empty;
        private Renderer _renderer;
        private Light _accentLight;
        private MaterialPropertyBlock _propBlock;
        private CoopOverclockUiOverlay _overlay;
        private bool _subscribed;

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

        public void ApplyPowerStateVisual(bool powerOnline)
        {
            IsPowerVisualOnline = powerOnline;
            if (_renderer == null)
                _renderer = GetComponentInChildren<Renderer>();
            if (_accentLight == null)
                _accentLight = GetComponentInChildren<Light>(true);

            Color ocColor = new Color(0.753f, 0.267f, 0.898f, 1f);
            if (_renderer != null)
            {
                if (_propBlock == null)
                    _propBlock = new MaterialPropertyBlock();
                _propBlock.SetColor(EmissionColorId, ocColor * (powerOnline ? 1.1f : 0.08f));
                _renderer.SetPropertyBlock(_propBlock);
            }

            if (_accentLight != null)
            {
                _accentLight.color = ocColor;
                _accentLight.enabled = powerOnline;
            }
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.PowerGridOnline && player != null;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || player.Loadout?.ActiveSlot == null)
                return string.Empty;

            if (!match.PowerGridOnline)
                return OfflinePrompt;

            CoopOverclockUiOverlay overlay = ResolveOverlay(player);
            return overlay != null && overlay.IsOpen ? CloseOverlayPrompt : OpenOverlayPrompt;
        }

        public override string GetSecondaryPrompt(CoopZombieMatchController match, CoopPlayerController player) => string.Empty;

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null)
                return false;

            if (!match.PowerGridOnline)
                return false;

            CoopOverclockUiOverlay overlay = ResolveOverlay(player);
            if (overlay != null)
            {
                if (overlay.IsOpen)
                    overlay.Close(restoreCursorLock: true);
                else
                    overlay.Open(this, match, player);
                return true;
            }

            return match.TryOverclockWeapon(player);
        }

        public override bool TrySecondaryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || player == null || !match.PowerGridOnline) return false;
            AmmoModType mod = ModCycle[_modIndex % ModCycle.Length];
            bool ok = match.TryPurchaseAmmoMod(player, mod);
            if (ok) _modIndex = (_modIndex + 1) % ModCycle.Length;
            return ok;
        }

        public override string GetTertiaryPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || !match.PowerGridOnline || player == null)
                return string.Empty;

            int charges = match.GetLocalNoiseDecoyCharges();
            int max = BalanceCatalog.NoiseDecoyMaxCharges;
            if (charges >= max)
                return DecoyFullPrompt;

            if (_cachedDecoyCharges != charges)
            {
                _cachedDecoyCharges = charges;
                _cachedTertiaryPrompt = $"[T] Craft Noise Decoy  ({BalanceCatalog.NoiseDecoySalvageCost} Salvage) [{charges}/{max}]";
            }

            return _cachedTertiaryPrompt;
        }

        public override bool TryTertiaryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && player != null && match.PowerGridOnline && match.TryCraftNoiseDecoy(player);
        }

        private CoopOverclockUiOverlay ResolveOverlay(CoopPlayerController player)
        {
            if (_overlay != null)
                return _overlay;
            if (player != null)
                _overlay = player.GetComponent<CoopOverclockUiOverlay>() ?? player.GetComponentInChildren<CoopOverclockUiOverlay>();
            if (_overlay == null)
                _overlay = FindAnyObjectByType<CoopOverclockUiOverlay>();
            return _overlay;
        }
    }
}
