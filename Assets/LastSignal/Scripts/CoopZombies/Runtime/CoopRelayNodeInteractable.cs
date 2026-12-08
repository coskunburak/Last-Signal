using System.Globalization;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S031 Guided Relay Quest Node Interactable (1..3).
    /// Zero-GC prompt &amp; MaterialPropertyBlock diegetic visual presenter (Emergency Amber -> Active Cyan + Sky-Beam + 8m Ring).
    /// </summary>
    public sealed class CoopRelayNodeInteractable : CoopInteractable
    {
        private const int RingSegmentCount = 48;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color EmergencyAmberColor = new Color(0.851f, 0.608f, 0.149f, 1f);
        private static readonly Color ActiveCyanColor = new Color(0.220f, 0.741f, 0.973f, 1f);
        private static readonly Color LockedDimAmber = new Color(0.32f, 0.22f, 0.08f, 1f);
        private static readonly Color RingCyanColor = new Color(0.220f, 0.741f, 0.973f, 0.85f);
        private static readonly Color RingAmberColor = new Color(0.95f, 0.62f, 0.16f, 0.92f);

        private const string PowerOffPrompt = "Requires Facility Power Grid";
        private const string BusyElsewherePrompt = "Relay Alignment In Progress Elsewhere";
        private const string AlignedPrompt = "Relay Node ONLINE";

        private static readonly string[] ReadyPrompts = BuildReadyPrompts();
        private static readonly string[] DefendingPrompts = BuildPercentPrompts("Aligning Relay Node (", "% — Hold 8m Ring)");
        private static readonly string[] PausedPrompts = BuildPercentPrompts("Relay Paused (", "% — Return to 8m Ring)");

        [SerializeField] private int _nodeIndex;
        [SerializeField] private string _zoneDisplayName = "Outer Perimeter";
        [SerializeField] private float _defenseRadius = BalanceCatalog.RelayDefenseRadiusMeters;
        [SerializeField] private CoopRelayQuestController _questController;
        [SerializeField] private Renderer _consoleRenderer;
        [SerializeField] private Renderer _skyBeamRenderer;
        [SerializeField] private LineRenderer _defenseRingRenderer;
        [SerializeField] private Light _statusBeaconLight;

        private MaterialPropertyBlock _consolePropBlock;
        private MaterialPropertyBlock _beamPropBlock;
        private MaterialPropertyBlock _ringPropBlock;
        private RelayNodeDefenseState _lastVisualState = (RelayNodeDefenseState)255;
        private bool _hasVisualState;
        private float _lastRingRadius = -1f;

        public int NodeIndex => _nodeIndex;
        public string ZoneDisplayName => _zoneDisplayName;
        public float DefenseRadius => _defenseRadius > 0.1f ? _defenseRadius : BalanceCatalog.RelayDefenseRadiusMeters;
        public override int StationId => 31000 + Mathf.Clamp(_nodeIndex, 0, BalanceCatalog.RelayNodeCount - 1);
        public bool IsSkyBeamActive => _skyBeamRenderer != null && _skyBeamRenderer.gameObject.activeSelf;
        public bool IsDefenseRingVisible => _defenseRingRenderer != null && _defenseRingRenderer.enabled;

        private static string[] BuildReadyPrompts()
        {
            var arr = new string[BalanceCatalog.RelayNodeCount];
            for (int i = 0; i < arr.Length; i++)
                arr[i] = string.Format(CultureInfo.InvariantCulture, "[E] Align Relay Node [{0}/{1}]", i + 1, BalanceCatalog.RelayNodeCount);
            return arr;
        }

        private static string[] BuildPercentPrompts(string prefix, string suffix)
        {
            var arr = new string[101];
            for (int i = 0; i <= 100; i++)
                arr[i] = string.Concat(prefix, i.ToString(CultureInfo.InvariantCulture), suffix);
            return arr;
        }

        private void Awake()
        {
            EnsureVisualHelpers();
            RebuildRingGeometryIfNeeded();
            ApplyVisualState(RelayNodeDefenseState.LockedPowerOff, 0f, 0f);
        }

        public void Configure(
            int nodeIndex,
            string zoneDisplayName,
            float defenseRadius,
            CoopRelayQuestController questController,
            Renderer consoleRenderer,
            Renderer skyBeamRenderer,
            LineRenderer defenseRingRenderer,
            Light statusBeaconLight)
        {
            _nodeIndex = Mathf.Clamp(nodeIndex, 0, BalanceCatalog.RelayNodeCount - 1);
            _zoneDisplayName = string.IsNullOrEmpty(zoneDisplayName) ? "Outer Perimeter" : zoneDisplayName;
            _defenseRadius = defenseRadius > 0.1f ? defenseRadius : BalanceCatalog.RelayDefenseRadiusMeters;
            _questController = questController;
            _consoleRenderer = consoleRenderer;
            _skyBeamRenderer = skyBeamRenderer;
            _defenseRingRenderer = defenseRingRenderer;
            _statusBeaconLight = statusBeaconLight;

            EnsureVisualHelpers();
            RebuildRingGeometryIfNeeded(force: true);
            _hasVisualState = false;
            ApplyVisualState(RelayNodeDefenseState.LockedPowerOff, 0f, 0f);
        }

        public void BindQuestController(CoopRelayQuestController questController)
        {
            _questController = questController;
        }

        private CoopRelayQuestController ResolveController()
        {
            if (_questController != null)
                return _questController;
            _questController = CoopRelayQuestController.ActiveController ?? FindAnyObjectByType<CoopRelayQuestController>();
            return _questController;
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || !match.PowerGridOnline)
                return false;

            CoopRelayQuestController ctrl = ResolveController();
            return ctrl != null && ctrl.CanStartNode(_nodeIndex);
        }

        public override InteractPromptState EvaluateForPlayer(CoopZombieMatchController match, CoopPlayerController player)
        {
            string prompt = GetPrompt(match, player);
            bool visible = !string.IsNullOrEmpty(prompt);
            bool canExecute = visible && CanExecute(match, player);

            InteractDeniedReason denied = InteractDeniedReason.None;
            if (!canExecute)
            {
                if (match == null || !match.PowerGridOnline)
                    denied = InteractDeniedReason.RequiresPower;
                else
                {
                    CoopRelayQuestController ctrl = ResolveController();
                    if (ctrl != null && ctrl.IsNodeAligned(_nodeIndex))
                        denied = InteractDeniedReason.AlreadyOwned;
                }
            }

            return new InteractPromptState(
                visible,
                canExecute,
                Priority,
                StationId,
                0,
                0,
                denied,
                prompt);
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || !match.PowerGridOnline)
                return PowerOffPrompt;

            CoopRelayQuestController ctrl = ResolveController();
            if (ctrl == null)
                return ReadyPrompts[Mathf.Clamp(_nodeIndex, 0, ReadyPrompts.Length - 1)];

            RelayNodeDefenseState state = ctrl.GetNodeState(_nodeIndex);
            switch (state)
            {
                case RelayNodeDefenseState.LockedPowerOff:
                    return PowerOffPrompt;

                case RelayNodeDefenseState.Aligned:
                    return AlignedPrompt;

                case RelayNodeDefenseState.Defending:
                {
                    int pct = Mathf.Clamp(Mathf.RoundToInt(ctrl.GetNodeProgress01(_nodeIndex) * 100f), 0, 100);
                    return DefendingPrompts[pct];
                }

                case RelayNodeDefenseState.PausedGrace:
                case RelayNodeDefenseState.Decaying:
                {
                    int pct = Mathf.Clamp(Mathf.RoundToInt(ctrl.GetNodeProgress01(_nodeIndex) * 100f), 0, 100);
                    return PausedPrompts[pct];
                }

                default:
                    if (ctrl.ActiveNodeIndex >= 0 && ctrl.ActiveNodeIndex != _nodeIndex)
                        return BusyElsewherePrompt;
                    return ReadyPrompts[Mathf.Clamp(_nodeIndex, 0, ReadyPrompts.Length - 1)];
            }
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || !match.PowerGridOnline)
                return false;

            CoopRelayQuestController ctrl = ResolveController();
            return ctrl != null && ctrl.RequestStartNode(_nodeIndex, player);
        }

        public void ApplyVisualState(RelayNodeDefenseState state, float progress01, float pulseTime)
        {
            using (CoopProfilerMarkers.RelayQuestVisualSync.Auto())
            {
                EnsureVisualHelpers();
                RebuildRingGeometryIfNeeded();

                bool isPulsing = state == RelayNodeDefenseState.PausedGrace || state == RelayNodeDefenseState.Decaying;
                if (_hasVisualState && _lastVisualState == state && !isPulsing)
                    return;

                _hasVisualState = true;
                _lastVisualState = state;

                Color consoleBase;
                Color consoleEmission;
                bool beamActive = false;
                bool ringActive = false;
                Color ringColor = RingCyanColor;
                Color lightColor = EmergencyAmberColor;
                float lightIntensity = 0.8f;

                switch (state)
                {
                    case RelayNodeDefenseState.LockedPowerOff:
                        consoleBase = LockedDimAmber;
                        consoleEmission = EmergencyAmberColor * 0.20f;
                        lightColor = EmergencyAmberColor;
                        lightIntensity = 0.4f;
                        break;

                    case RelayNodeDefenseState.Ready:
                        consoleBase = EmergencyAmberColor * 0.65f;
                        consoleEmission = EmergencyAmberColor * 0.75f;
                        lightColor = EmergencyAmberColor;
                        lightIntensity = 1.4f;
                        break;

                    case RelayNodeDefenseState.Defending:
                        consoleBase = ActiveCyanColor * 0.85f;
                        consoleEmission = ActiveCyanColor * 1.45f;
                        ringActive = true;
                        ringColor = RingCyanColor;
                        lightColor = ActiveCyanColor;
                        lightIntensity = 2.4f;
                        break;

                    case RelayNodeDefenseState.PausedGrace:
                    case RelayNodeDefenseState.Decaying:
                    {
                        float pulse = 0.55f + 0.45f * Mathf.Sin(pulseTime * 7.5f);
                        consoleBase = EmergencyAmberColor * (0.60f + 0.40f * pulse);
                        consoleEmission = EmergencyAmberColor * (0.80f + 1.10f * pulse);
                        ringActive = true;
                        ringColor = RingAmberColor;
                        lightColor = EmergencyAmberColor;
                        lightIntensity = 1.2f + 1.6f * pulse;
                        break;
                    }

                    case RelayNodeDefenseState.Aligned:
                        consoleBase = ActiveCyanColor;
                        consoleEmission = ActiveCyanColor * 1.85f;
                        beamActive = true;
                        ringActive = false;
                        lightColor = ActiveCyanColor;
                        lightIntensity = 3.0f;
                        break;

                    default:
                        consoleBase = LockedDimAmber;
                        consoleEmission = EmergencyAmberColor * 0.2f;
                        break;
                }

                if (_consoleRenderer != null)
                {
                    _consolePropBlock.SetColor(BaseColorId, consoleBase);
                    _consolePropBlock.SetColor(EmissionColorId, consoleEmission);
                    _consoleRenderer.SetPropertyBlock(_consolePropBlock);
                }

                if (_skyBeamRenderer != null)
                {
                    if (_skyBeamRenderer.gameObject.activeSelf != beamActive)
                        _skyBeamRenderer.gameObject.SetActive(beamActive);

                    if (beamActive)
                    {
                        _beamPropBlock.SetColor(BaseColorId, new Color(ActiveCyanColor.r, ActiveCyanColor.g, ActiveCyanColor.b, 0.42f));
                        _beamPropBlock.SetColor(EmissionColorId, ActiveCyanColor * 2.1f);
                        _skyBeamRenderer.SetPropertyBlock(_beamPropBlock);
                    }
                }

                if (_defenseRingRenderer != null)
                {
                    if (_defenseRingRenderer.enabled != ringActive)
                        _defenseRingRenderer.enabled = ringActive;

                    if (ringActive)
                    {
                        _ringPropBlock.SetColor(BaseColorId, ringColor);
                        _ringPropBlock.SetColor(EmissionColorId, ringColor * 1.4f);
                        _defenseRingRenderer.SetPropertyBlock(_ringPropBlock);
                    }
                }

                if (_statusBeaconLight != null)
                {
                    _statusBeaconLight.color = lightColor;
                    _statusBeaconLight.intensity = lightIntensity;
                    _statusBeaconLight.enabled = lightIntensity > 0.05f;
                }
            }
        }

        private void EnsureVisualHelpers()
        {
            if (_consolePropBlock == null) _consolePropBlock = new MaterialPropertyBlock();
            if (_beamPropBlock == null) _beamPropBlock = new MaterialPropertyBlock();
            if (_ringPropBlock == null) _ringPropBlock = new MaterialPropertyBlock();
        }

        private void RebuildRingGeometryIfNeeded(bool force = false)
        {
            if (_defenseRingRenderer == null)
                return;

            float radius = DefenseRadius;
            if (!force && Mathf.Abs(_lastRingRadius - radius) < 0.001f && _defenseRingRenderer.positionCount == RingSegmentCount)
                return;

            _lastRingRadius = radius;
            _defenseRingRenderer.useWorldSpace = false;
            _defenseRingRenderer.loop = true;
            _defenseRingRenderer.positionCount = RingSegmentCount;

            Vector3 lossy = transform.lossyScale;
            float invScaleX = Mathf.Abs(lossy.x) > 0.001f ? 1f / lossy.x : 1f;
            float invScaleZ = Mathf.Abs(lossy.z) > 0.001f ? 1f / lossy.z : 1f;
            float invScaleY = Mathf.Abs(lossy.y) > 0.001f ? 1f / lossy.y : 1f;
            float yOffset = 0.08f * invScaleY;

            float stepRad = (Mathf.PI * 2f) / RingSegmentCount;
            for (int i = 0; i < RingSegmentCount; i++)
            {
                float angle = i * stepRad;
                float x = Mathf.Cos(angle) * radius * invScaleX;
                float z = Mathf.Sin(angle) * radius * invScaleZ;
                _defenseRingRenderer.SetPosition(i, new Vector3(x, yOffset, z));
            }
        }
    }
}
