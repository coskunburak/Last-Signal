using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S024 Bucket C Unity 6 MPPM Auto-Role Session Bootstrapper & Live Network Simulator Toggle.
    /// Zero extra asmdef dependencies: detects Unity.Multiplayer.Playmode.CurrentPlayer via cached reflection.
    /// Preserves 100% SoloLoopback parity outside MPPM unless Host/Client tags or [F9] are invoked.
    /// </summary>
    public sealed class CoopMppmSessionBootstrapper : MonoBehaviour
    {
        private const string CurrentPlayerTypeName = "Unity.Multiplayer.Playmode.CurrentPlayer";

        [Header("MPPM Session Wiring")]
        [SerializeField] private bool _autoStartInMppm = true;
        [SerializeField] private string _hostAddress = "127.0.0.1";
        [SerializeField] private ushort _port = 7777;
        [SerializeField] private float _clientRetryIntervalSeconds = 0.6f;
        [SerializeField] private int _maxClientRetryAttempts = 15;
        [SerializeField] private bool _applyBucketCSimulatorWhenTagged = true;
        [SerializeField] private bool _enableEditorHotkeys = true;
        [SerializeField] private CoopNetworkBandwidthAuditor _bandwidthAuditor;

        private string[] _mppmTags = Array.Empty<string>();
        private CoopNetworkBootstrap _bootstrap;
        private CoopZombieMatchController _matchController;
        private bool _isMainEditor = true;
        private bool _mppmDetected;
        private bool _isClientRetryActive;
        private int _clientRetryCount;
        private float _nextRetryTime;
        private bool _showTelemetryHud;
        private float _nextHudRefreshTime;
        private string _cachedHudText = string.Empty;
        private string _lastProofExportStatus = string.Empty;
        private GUIStyle _hudBoxStyle;

        public bool MppmPackageDetected => _mppmDetected;
        public bool IsMainEditor => _isMainEditor;
        public bool IsVirtualPlayer => _mppmDetected && !_isMainEditor;
        public bool IsTelemetryHudVisible => _showTelemetryHud;
        public int ActiveMppmTagCount => _mppmTags != null ? _mppmTags.Length : 0;
        public string LastProofExportStatus => _lastProofExportStatus;

        private void Awake()
        {
            DetectMppmEnvironment();
            _matchController = GetComponent<CoopZombieMatchController>() ?? CoopZombieMatchController.Instance;
            if (_bandwidthAuditor == null)
                _bandwidthAuditor = GetComponent<CoopNetworkBandwidthAuditor>();
        }

        private void Start()
        {
            if (!_autoStartInMppm || Application.isBatchMode)
                return;

            CoopNetworkBootstrap bootstrap = ResolveBootstrap();
            if (bootstrap == null)
                return;

            if (_applyBucketCSimulatorWhenTagged && (HasTag("NetSim") || HasTag("BucketC") || HasTag("SlowNetwork")))
            {
                CoopNetworkSimulationProfile profile = CoopNetworkSimulationProfile.BucketCStandard;
                bootstrap.ConfigureNetworkSimulation(in profile);
            }

            if (IsVirtualPlayer || HasTag("Client"))
            {
                BeginClientAutoConnect(bootstrap);
            }
            else if (HasTag("Host") || HasTag("MPPM"))
            {
                if (bootstrap.SessionState == CoopNetworkSessionState.Idle ||
                    bootstrap.SessionState == CoopNetworkSessionState.SoloLoopback)
                {
                    bootstrap.StartCoopHost(_port);
                }
            }
        }

        private void Update()
        {
            HandleHotkeys();
            TickClientRetry();
        }

        public bool HasTag(string tag)
        {
            if (string.IsNullOrEmpty(tag) || _mppmTags == null)
                return false;

            for (int i = 0; i < _mppmTags.Length; i++)
            {
                if (string.Equals(_mppmTags[i], tag, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public void ToggleNetworkSimulator()
        {
            CoopNetworkBootstrap bootstrap = ResolveBootstrap();
            if (bootstrap == null)
                return;

            CoopNetworkSimulationProfile current = bootstrap.NetworkSimulationProfile;
            CoopNetworkSimulationProfile next = current.Enabled
                ? CoopNetworkSimulationProfile.Disabled
                : CoopNetworkSimulationProfile.BucketCStandard;
            bootstrap.ConfigureNetworkSimulation(in next);
            _cachedHudText = string.Empty;
        }

        public void ToggleTelemetryHud()
        {
            _showTelemetryHud = !_showTelemetryHud;
            if (_showTelemetryHud)
                RefreshHudText(force: true);
        }

        public bool ExportLiveBandwidthProof(string outputRelativePath = "Docs/06_Implementation_Records/S030_MPPM_4P_Stress_Test_and_G2_Signoff/Evidence/S030_LiveMPPM_Bandwidth_Proof.json")
        {
            CoopNetworkBootstrap boot = ResolveBootstrap();
            CoopZombieMatchController match = _matchController != null ? _matchController : CoopZombieMatchController.Instance;
            ICoopNetworkTransport transport = boot != null ? boot.ActiveTransport : match?.Transport;
            CoopNetworkSimulationProfile sim = boot != null ? boot.NetworkSimulationProfile : CoopNetworkSimulationProfile.Disabled;
            int peers = transport != null ? Math.Max(1, transport.ConnectedPlayerCount) : 1;

            try
            {
                string fullPath = Path.IsPathRooted(outputRelativePath)
                    ? outputRelativePath
                    : Path.Combine(Directory.GetCurrentDirectory(), outputRelativePath);

                if (_bandwidthAuditor != null && _bandwidthAuditor.IsSamplingActive)
                {
                    bool written = _bandwidthAuditor.WriteProofReceiptJson(
                        fullPath,
                        sim.Enabled ? sim.RttMs : 0f,
                        sim.Enabled ? sim.JitterMs : 0f,
                        sim.Enabled ? sim.PacketLossRate : 0f,
                        peers,
                        "S030-LiveMPPM");
                    _lastProofExportStatus = written ? "Exported (Auditor)" : "Export Failed";
                    RefreshHudText(force: true);
                    return written;
                }

                BandwidthTelemetryReport report = transport != null ? transport.GetTelemetry() : default;
                int lastSnapBytes = match != null && match.SnapshotBroadcaster != null
                    ? match.SnapshotBroadcaster.LastBytesWritten
                    : (match != null && match.SnapshotReceiver != null ? match.SnapshotReceiver.LastAcceptedBytes : 0);

                var snapshot = new CoopNetworkBandwidthSnapshot(
                    report.ElapsedSeconds,
                    report.TotalBytesSent,
                    0L,
                    report.KilobytesPerSecond,
                    report.KilobytesPerSecond,
                    report.KilobytesPerSecond,
                    report.KilobytesPerSecond,
                    report.KilobytesPerSecond,
                    report.KilobytesPerSecond,
                    lastSnapBytes,
                    report.TotalPacketsDropped,
                    0L,
                    0L,
                    0L,
                    0L,
                    0L);

                string dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(fullPath, snapshot.ToJsonInvariant(
                    "S030-LiveMPPM",
                    sim.Enabled ? sim.RttMs : 0f,
                    sim.Enabled ? sim.JitterMs : 0f,
                    sim.Enabled ? sim.PacketLossRate : 0f,
                    peers));

                _lastProofExportStatus = "Exported (Transport)";
                RefreshHudText(force: true);
                return true;
            }
            catch (Exception ex)
            {
                _lastProofExportStatus = "Export Error";
                Debug.LogWarning($"[CoopMppmSessionBootstrapper] ExportLiveBandwidthProof failed: {ex.Message}");
                return false;
            }
        }

        private void HandleHotkeys()
        {
            if (!_enableEditorHotkeys)
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.f9Key.wasPressedThisFrame && _isMainEditor)
            {
                CoopNetworkBootstrap bootstrap = ResolveBootstrap();
                if (bootstrap != null &&
                    (bootstrap.SessionState == CoopNetworkSessionState.Idle ||
                     bootstrap.SessionState == CoopNetworkSessionState.SoloLoopback))
                {
                    bootstrap.StartCoopHost(_port);
                    _cachedHudText = string.Empty;
                }
            }

            if (kb.f10Key.wasPressedThisFrame)
                ToggleNetworkSimulator();

            if (kb.f11Key.wasPressedThisFrame)
                ToggleTelemetryHud();

            if (kb.f12Key.wasPressedThisFrame)
                ExportLiveBandwidthProof();
        }

        private void BeginClientAutoConnect(CoopNetworkBootstrap bootstrap)
        {
            _isClientRetryActive = true;
            _clientRetryCount = 0;
            _nextRetryTime = 0f;
            AttemptClientConnect(bootstrap);
        }

        private void TickClientRetry()
        {
            if (!_isClientRetryActive)
                return;

            CoopNetworkBootstrap bootstrap = ResolveBootstrap();
            if (bootstrap == null)
                return;

            if (bootstrap.SessionState == CoopNetworkSessionState.ClientConnected ||
                bootstrap.SessionState == CoopNetworkSessionState.HostRunning)
            {
                _isClientRetryActive = false;
                return;
            }

            if (bootstrap.SessionState == CoopNetworkSessionState.ClientConnecting)
                return;

            if (Time.unscaledTime < _nextRetryTime)
                return;

            if (_clientRetryCount >= _maxClientRetryAttempts)
            {
                _isClientRetryActive = false;
                return;
            }

            AttemptClientConnect(bootstrap);
        }

        private void AttemptClientConnect(CoopNetworkBootstrap bootstrap)
        {
            _clientRetryCount++;
            _nextRetryTime = Time.unscaledTime + Mathf.Max(0.2f, _clientRetryIntervalSeconds);
            string addr = string.IsNullOrWhiteSpace(_hostAddress) ? "127.0.0.1" : _hostAddress.Trim();
            bootstrap.StartCoopClient(addr, _port);
        }

        private CoopNetworkBootstrap ResolveBootstrap()
        {
            if (_bootstrap == null)
                _bootstrap = CoopNetworkBootstrap.Instance ?? FindAnyObjectByType<CoopNetworkBootstrap>();
            return _bootstrap;
        }

        private void DetectMppmEnvironment()
        {
            _mppmDetected = false;
            _isMainEditor = true;
            _mppmTags = Array.Empty<string>();

#if UNITY_EDITOR
            try
            {
                Type currentPlayerType = null;
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    currentPlayerType = assemblies[i].GetType(CurrentPlayerTypeName, throwOnError: false);
                    if (currentPlayerType != null)
                        break;
                }

                if (currentPlayerType == null)
                    return;

                _mppmDetected = true;

                PropertyInfo isMainProp = currentPlayerType.GetProperty("IsMainEditor", BindingFlags.Public | BindingFlags.Static);
                if (isMainProp != null && isMainProp.PropertyType == typeof(bool))
                    _isMainEditor = (bool)isMainProp.GetValue(null);

                MethodInfo readTagsMethod = currentPlayerType.GetMethod("ReadOnlyTags", BindingFlags.Public | BindingFlags.Static);
                if (readTagsMethod != null && readTagsMethod.GetParameters().Length == 0)
                {
                    object rawTags = readTagsMethod.Invoke(null, null);
                    if (rawTags is string[] tagArr && tagArr.Length > 0)
                    {
                        _mppmTags = tagArr;
                    }
                    else if (rawTags is IReadOnlyList<string> tagList && tagList.Count > 0)
                    {
                        var copy = new string[tagList.Count];
                        for (int t = 0; t < tagList.Count; t++)
                            copy[t] = tagList[t];
                        _mppmTags = copy;
                    }
                }
            }
            catch (Exception)
            {
                _mppmDetected = false;
                _isMainEditor = true;
                _mppmTags = Array.Empty<string>();
            }
#endif
        }

        private void OnGUI()
        {
            if (!_showTelemetryHud)
                return;

            RefreshHudText(force: false);
            if (string.IsNullOrEmpty(_cachedHudText))
                return;

            if (_hudBoxStyle == null)
            {
                _hudBoxStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.UpperLeft,
                    fontSize = 12
                };
                _hudBoxStyle.normal.textColor = Color.white;
            }

            GUI.Box(new Rect(14f, 14f, 540f, 148f), _cachedHudText, _hudBoxStyle);
        }

        private void RefreshHudText(bool force)
        {
            if (!force && Time.unscaledTime < _nextHudRefreshTime && !string.IsNullOrEmpty(_cachedHudText))
                return;

            _nextHudRefreshTime = Time.unscaledTime + 0.25f;

            CoopNetworkBootstrap boot = ResolveBootstrap();
            CoopZombieMatchController match = _matchController != null ? _matchController : CoopZombieMatchController.Instance;
            ICoopNetworkTransport transport = boot != null ? boot.ActiveTransport : match?.Transport;

            string stateLabel = boot != null ? boot.SessionState.ToString() : "NoBootstrap";
            int slot = transport != null ? transport.LocalPlayerSlot : 1;
            int peers = transport != null ? transport.ConnectedPlayerCount : 1;
            int wave = match != null ? match.CurrentWave : 0;
            string phase = match != null ? match.Phase.ToString() : "None";
            double liveKbps = transport != null ? transport.GetTelemetry().KilobytesPerSecond : 0.0;
            double peakKbps = _bandwidthAuditor != null && _bandwidthAuditor.IsSamplingActive
                ? Math.Max(liveKbps, Math.Max(_bandwidthAuditor.LastSampleHostKBps, _bandwidthAuditor.LastSamplePeakClientKBps))
                : liveKbps;
            bool budgetOk = peakKbps <= CoopG2GateThresholds.MaxBandwidthKilobytesPerSecond;
            int snapBytes = match != null && match.SnapshotBroadcaster != null && match.SnapshotBroadcaster.LastBytesWritten > 0
                ? match.SnapshotBroadcaster.LastBytesWritten
                : (match != null && match.SnapshotReceiver != null ? match.SnapshotReceiver.LastAcceptedBytes : 0);

            int remotePuppets = match != null && match.RemotePlayerManager != null
                ? match.RemotePlayerManager.GetActivePresenterCount()
                : 0;
            int remoteZombies = match != null && match.ZombiePoolManager != null
                ? match.ZombiePoolManager.ActiveZombiePuppetCount
                : 0;
            int remoteCrawlers = match != null && match.ZombiePoolManager != null
                ? match.ZombiePoolManager.CountActiveCrawlers()
                : 0;
            float lastRewindMs = match != null && match.LagCompValidator != null
                ? match.LagCompValidator.LastRewindSeconds * 1000f
                : 0f;
            bool zeroNeg = match == null || match.Escrow == null || match.Escrow.ValidateZeroNegativeBalances();
            int discScales = match != null && match.SessionResilienceController != null
                ? match.SessionResilienceController.WaveDirectorDisconnectScalesCount
                : 0;
            int shadowSyncs = match != null && match.SessionResilienceController != null
                ? match.SessionResilienceController.ShadowCheckpointsPublishedCount
                : 0;

            CoopNetworkSimulationProfile sim = boot != null
                ? boot.NetworkSimulationProfile
                : CoopNetworkSimulationProfile.Disabled;

            long totalFlashes = 0L;
            if (match != null && match.RemotePlayerManager != null)
            {
                for (int s = 1; s <= CoopSnapshotCodec.MaxPlayers; s++)
                {
                    if (match.RemotePlayerManager.TryGetPresenter(s, out CoopRemotePlayerPresenter presenter))
                        totalFlashes += presenter.MuzzleFlashCount;
                }
            }

            string exportNote = string.IsNullOrEmpty(_lastProofExportStatus) ? "Idle" : _lastProofExportStatus;
            _cachedHudText = string.Format(
                CultureInfo.InvariantCulture,
                "[S030 Gate G2 MPPM Bucket C HUD]  [F9] Host  [F10] NetSim  [F11] Hide  [F12] Export Proof\n" +
                "Role: {0} | State: {1} | Slot: P{2} | Peers: {3}/4 | Wave: {4} ({5})\n" +
                "NetSim: {6} ({7:F0}ms RTT / {8:F1}% Loss) | BW: {9:F2} / Peak {10:F2} / 80 KB/s [{11}] | Snap: {12}/{13}B\n" +
                "3P Puppets: {14} (Flashes: {15}) | Zombies: {16}/40 (Crawlers: {17}) | LagRewind: {18:F1}/200ms\n" +
                "Escrow ZeroNeg: {19} | DiscScales: {20} | ShadowSyncs: {21} | Proof: {22}",
                IsVirtualPlayer ? "VirtualClient" : "MainEditor",
                stateLabel,
                slot,
                peers,
                wave,
                phase,
                sim.Enabled ? "ON" : "OFF",
                sim.RttMs,
                sim.PacketLossRate * 100f,
                liveKbps,
                peakKbps,
                budgetOk ? "PASS" : "OVER",
                snapBytes,
                CoopG2GateThresholds.MaxSnapshotWithHealthBytes,
                remotePuppets,
                totalFlashes,
                remoteZombies,
                remoteCrawlers,
                lastRewindMs,
                zeroNeg ? "OK" : "FAIL",
                discScales,
                shadowSyncs,
                exportNote);
        }

        private void OnDisable()
        {
            _isClientRetryActive = false;
        }

        private void OnDestroy()
        {
            _isClientRetryActive = false;
            _bootstrap = null;
            _matchController = null;
            _bandwidthAuditor = null;
        }
    }
}
