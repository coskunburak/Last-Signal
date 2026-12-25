using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopPowerGenerator : CoopInteractable
    {
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly string OnlinePrompt = "Power Grid: ONLINE";
        private static readonly string ActivatePrompt = $"[E] Activate Facility Power Grid  ({BalanceCatalog.GeneratorActivationCostSp} SP)";
        private static readonly string NeedSpPrompt = $"[NEED {BalanceCatalog.GeneratorActivationCostSp} SP] Facility Power Grid";

        private Renderer _renderer;
        private MaterialPropertyBlock _propBlock;
        private bool _hasSubscribed;

        public bool IsPowerVisualOnline { get; private set; }

        private void Awake()
        {
            _renderer = GetComponentInChildren<Renderer>();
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
            if (match != null && !_hasSubscribed)
            {
                match.PowerGridChanged += ApplyPowerStateVisual;
                _hasSubscribed = true;
                ApplyPowerStateVisual(match.PowerGridOnline);
            }
        }

        private void OnDisable()
        {
            if (_hasSubscribed && CoopZombieMatchController.Instance != null)
                CoopZombieMatchController.Instance.PowerGridChanged -= ApplyPowerStateVisual;
            _hasSubscribed = false;
        }

        public void ApplyPowerStateVisual(bool online)
        {
            IsPowerVisualOnline = online;
            if (_renderer == null)
                _renderer = GetComponentInChildren<Renderer>();
            if (_renderer == null)
                return;
            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            Color emission = online
                ? new Color(0.22f, 0.74f, 0.97f, 1f) * 1.4f
                : new Color(0.85f, 0.45f, 0.10f, 1f) * 0.25f;
            _propBlock.SetColor(EmissionColorId, emission);
            _renderer.SetPropertyBlock(_propBlock);
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || match.PowerGridOnline)
                return false;
            return match.GetLocalLedger().SignalPoints >= BalanceCatalog.GeneratorActivationCostSp;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return string.Empty;
            if (match.PowerGridOnline) return OnlinePrompt;
            return match.GetLocalLedger().SignalPoints >= BalanceCatalog.GeneratorActivationCostSp
                ? ActivatePrompt
                : NeedSpPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return false;
            bool activated = match.TryActivatePower();
            if (activated)
            {
                ApplyPowerStateVisual(true);
                CoopLightingController.Instance?.SyncFromMatchState(match.Phase, isPowerOn: true);
            }
            return activated;
        }
    }
}
