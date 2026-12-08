using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopExfilRadio : CoopInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly string WaveLockedPrompt = $"Exfil Radio (Unlocks at Wave {BalanceCatalog.ExfilUnlockWave})";
        private static readonly string[] RelayLockedPrompts = BuildRelayLockedPrompts();
        private const string ReadyPrompt = "[E] Call Emergency Exfil (90s Siege)";

        [Header("S032 Exfil Beacon Visuals")]
        [SerializeField] private Renderer _beaconRenderer;
        [SerializeField] private Light _beaconLight;
        [SerializeField] private Color _lockedColor = new Color(0.55f, 0.38f, 0.12f, 1f);
        [SerializeField] private Color _readyEmeraldColor = new Color(0.180f, 0.780f, 0.440f, 1f); // #2EC770
        [SerializeField] private Color _overtimeAlertColor = new Color(0.95f, 0.45f, 0.14f, 1f);

        private MaterialPropertyBlock _mpb;
        private int _cachedExfilSeconds = int.MinValue;
        private string _cachedSiegePrompt = string.Empty;
        private int _cachedVoteSeconds = int.MinValue;
        private string _cachedVotePrompt = string.Empty;
        private int _cachedOvertimeSeconds = int.MinValue;
        private int _cachedOvertimeZombies = int.MinValue;
        private string _cachedOvertimePrompt = string.Empty;

        private static string[] BuildRelayLockedPrompts()
        {
            var arr = new string[BalanceCatalog.RelayNodeCount + 1];
            for (int i = 0; i <= BalanceCatalog.RelayNodeCount; i++)
                arr[i] = $"Exfil Locked — Align {BalanceCatalog.RelayNodeCount} Relay Nodes ({i}/{BalanceCatalog.RelayNodeCount})";
            return arr;
        }

        private void Awake()
        {
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();
        }

        public void ConfigureVisuals(Renderer beaconRenderer, Light beaconLight)
        {
            _beaconRenderer = beaconRenderer;
            _beaconLight = beaconLight;
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();
            UpdateBeaconVisual(Time.unscaledTime);
        }

        private void Update()
        {
            if (_beaconRenderer == null && _beaconLight == null)
                return;
            UpdateBeaconVisual(Time.unscaledTime);
        }

        private void UpdateBeaconVisual(float unscaledTime)
        {
            CoopZombieMatchController match = CoopZombieMatchController.Instance;
            CoopExfilSiegeController siege = match != null
                ? match.ExfilSiegeController
                : CoopExfilSiegeController.ActiveController;
            CoopRelayQuestController relay = match != null
                ? match.RelayQuestController
                : CoopRelayQuestController.ActiveController;

            bool isSiege = match != null && match.Phase == MatchPhase.ExfilSiege;
            bool isOvertime = isSiege && siege != null && siege.IsOvertimeActive;
            bool isVoting = siege != null && siege.IsVoteActive;
            bool isReady = match != null
                && match.PowerGridOnline
                && match.CurrentWave >= BalanceCatalog.ExfilUnlockWave
                && (relay == null || relay.AreAllNodesAligned)
                && match.Phase != MatchPhase.VictoryExfil
                && match.Phase != MatchPhase.SquadWipe;

            Color targetColor;
            float emissionIntensity;
            float lightIntensity;

            if (isOvertime)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(unscaledTime * 8.0f);
                targetColor = _overtimeAlertColor;
                emissionIntensity = 1.6f + 1.8f * pulse;
                lightIntensity = 1.8f + 1.5f * pulse;
            }
            else if (isSiege || isVoting || isReady)
            {
                float speed = isSiege ? 5.5f : (isVoting ? 4.2f : 2.6f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(unscaledTime * speed);
                targetColor = _readyEmeraldColor;
                emissionIntensity = (isSiege ? 1.8f : 1.0f) + 1.4f * pulse;
                lightIntensity = (isSiege ? 1.8f : 1.1f) + 1.1f * pulse;
            }
            else
            {
                targetColor = _lockedColor;
                emissionIntensity = 0.25f;
                lightIntensity = 0.35f;
            }

            if (_beaconRenderer != null)
            {
                if (_mpb == null)
                    _mpb = new MaterialPropertyBlock();
                _beaconRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, targetColor);
                _mpb.SetColor(EmissionColorId, targetColor * emissionIntensity);
                _beaconRenderer.SetPropertyBlock(_mpb);
            }

            if (_beaconLight != null)
            {
                _beaconLight.color = targetColor;
                _beaconLight.intensity = lightIntensity;
                _beaconLight.enabled = true;
            }
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null ||
                match.Phase == MatchPhase.ExfilSiege ||
                match.Phase == MatchPhase.VictoryExfil ||
                match.Phase == MatchPhase.SquadWipe ||
                match.CurrentWave < BalanceCatalog.ExfilUnlockWave)
            {
                return false;
            }

            CoopExfilSiegeController siege = match.ExfilSiegeController ?? CoopExfilSiegeController.ActiveController;
            if (siege != null && siege.IsVoteActive)
                return false;

            CoopRelayQuestController relay = match.RelayQuestController;
            return relay == null || relay.AreAllNodesAligned;
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null)
                return string.Empty;

            CoopExfilSiegeController siege = match.ExfilSiegeController ?? CoopExfilSiegeController.ActiveController;

            if (match.Phase == MatchPhase.ExfilSiege)
            {
                if (siege != null && siege.IsOvertimeActive)
                {
                    int padLeft = Mathf.Max(0, siege.RemainingPadZombieCount);
                    int overtimeSec = Mathf.Max(0, Mathf.CeilToInt(siege.OvertimeRemainingSeconds));
                    if (_cachedOvertimeZombies != padLeft || _cachedOvertimeSeconds != overtimeSec)
                    {
                        _cachedOvertimeZombies = padLeft;
                        _cachedOvertimeSeconds = overtimeSec;
                        _cachedOvertimePrompt = $"OVERTIME — Clear Exfil Pad ({padLeft} left, {overtimeSec}s)";
                    }
                    return _cachedOvertimePrompt;
                }

                float remaining = siege != null ? siege.ExfilRemainingSeconds : match.ExfilRemainingSeconds;
                int roundedSec = Mathf.Max(0, Mathf.CeilToInt(remaining));
                if (_cachedExfilSeconds != roundedSec)
                {
                    _cachedExfilSeconds = roundedSec;
                    _cachedSiegePrompt = $"EXFIL INBOUND — Hold Pad ({roundedSec}s)";
                }
                return _cachedSiegePrompt;
            }

            if (siege != null && siege.IsVoteActive)
            {
                int voteSec = Mathf.Max(0, Mathf.CeilToInt(siege.VoteRemainingSeconds));
                if (_cachedVoteSeconds != voteSec)
                {
                    _cachedVoteSeconds = voteSec;
                    _cachedVotePrompt = $"Exfil Vote Active ({voteSec}s)";
                }
                return _cachedVotePrompt;
            }

            CoopRelayQuestController relay = match.RelayQuestController;
            if (relay != null && !relay.AreAllNodesAligned)
            {
                int aligned = Mathf.Clamp(relay.AlignedNodeCount, 0, BalanceCatalog.RelayNodeCount);
                return RelayLockedPrompts[aligned];
            }

            if (match.CurrentWave < BalanceCatalog.ExfilUnlockWave)
                return WaveLockedPrompt;

            return ReadyPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            return match != null && match.TryStartExfil();
        }
    }
}
