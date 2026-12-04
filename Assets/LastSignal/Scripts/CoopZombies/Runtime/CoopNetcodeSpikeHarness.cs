using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S002 Netcode Spike Harness (D-002): simulates 40 active zombies + 2-4 players at 30 Hz
    /// over LocalLoopback (0ms or 100ms RTT + 2% loss), measures FPS/p95/KBps, and exports JSON receipts.
    /// </summary>
    public sealed class CoopNetcodeSpikeHarness : MonoBehaviour
    {
        [Header("Spike Parameters (S002 / REQ-NET-001)")]
        [SerializeField] private int simulatedPlayers = 4;
        [SerializeField] private int zombieCount = 40;
        [SerializeField] private float tickRateHz = 30f;
        [SerializeField] private bool simulateImpairment = true;
        [SerializeField] private float rttMs = 100f;
        [SerializeField] private float packetLossRate = 0.02f;

        private readonly List<Transform> _hostZombieProxies = new List<Transform>(40);
        private readonly List<Transform> _clientZombieProxies = new List<Transform>(40);
        private readonly List<PlayerSnapshotState> _playerSnaps = new List<PlayerSnapshotState>(4);
        private readonly List<ZombieReplicationState> _zombieSnaps = new List<ZombieReplicationState>(40);
        private readonly List<PlayerSnapshotState> _decodedPlayers = new List<PlayerSnapshotState>(4);
        private readonly List<ZombieReplicationState> _decodedZombies = new List<ZombieReplicationState>(40);
        private readonly Dictionary<int, Vector3> _clientTargetPos = new Dictionary<int, Vector3>(40);
        private readonly List<float> _frameTimesMs = new List<float>(600);

        private LocalLoopbackTransportAdapter _transport;
        private LagCompensationBuffer _lagComp;
        private float _tickAccumulator;
        private int _serverTick;
        private string _lastExportPath = string.Empty;

        private void Start()
        {
            _transport = new LocalLoopbackTransportAdapter(
                simulateImpairment ? rttMs : 0f,
                simulateImpairment ? 12f : 0f,
                simulateImpairment ? packetLossRate : 0f);
            _transport.StartHost();
            _lagComp = new LagCompensationBuffer(16);

            BuildProxyVisuals();
        }

        private void BuildProxyVisuals()
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            var hostMat = litShader != null ? new Material(litShader) : null;
            if (hostMat != null) hostMat.color = new Color(0.62f, 0.24f, 0.14f); // Rust Host truth

            var clientMat = litShader != null ? new Material(litShader) : null;
            if (clientMat != null) clientMat.color = new Color(0.25f, 0.56f, 0.45f); // Cold Green Client interp

            for (int i = 0; i < zombieCount; i++)
            {
                float angle = (i / (float)zombieCount) * Mathf.PI * 2f;
                float radius = 14f + (i % 4) * 3.5f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 0.9f, Mathf.Sin(angle) * radius);

                var hGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                hGo.name = $"HostZombie_{i + 1:00}";
                hGo.transform.SetParent(transform, false);
                hGo.transform.position = pos;
                Destroy(hGo.GetComponent<Collider>());
                if (hostMat != null) hGo.GetComponent<Renderer>().sharedMaterial = hostMat;
                _hostZombieProxies.Add(hGo.transform);

                var cGo = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                cGo.name = $"ClientZombie_{i + 1:00}";
                cGo.transform.SetParent(transform, false);
                cGo.transform.position = pos;
                cGo.transform.localScale = new Vector3(0.82f, 0.95f, 0.82f);
                Destroy(cGo.GetComponent<Collider>());
                if (clientMat != null) cGo.GetComponent<Renderer>().sharedMaterial = clientMat;
                _clientZombieProxies.Add(cGo.transform);
                _clientTargetPos[i + 1] = pos;
            }
        }

        private void Update()
        {
            if (Keyboard.current != null)
            {
                if (Keyboard.current.f6Key.wasPressedThisFrame) ToggleImpairment();
                if (Keyboard.current.f7Key.wasPressedThisFrame) ExportTelemetryReceipt();
            }

            _frameTimesMs.Add(Time.unscaledDeltaTime * 1000f);
            if (_frameTimesMs.Count > 1800) _frameTimesMs.RemoveAt(0);

            // Move Host zombies smoothly on kiting ring
            float t = Time.time;
            for (int i = 0; i < _hostZombieProxies.Count; i++)
            {
                float angle = (i / (float)zombieCount) * Mathf.PI * 2f + t * 0.42f;
                float radius = 14f + (i % 4) * 3.5f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 0.9f, Mathf.Sin(angle) * radius);
                _hostZombieProxies[i].position = pos;
                _hostZombieProxies[i].rotation = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg, 0f);
            }

            // Fixed 30Hz network tick
            float tickStep = 1f / Mathf.Max(10f, tickRateHz);
            _tickAccumulator += Time.deltaTime;
            while (_tickAccumulator >= tickStep)
            {
                _tickAccumulator -= tickStep;
                StepNetworkTick(tickStep);
            }

            // Client interpolation toward latest decoded snapshot
            for (int i = 0; i < _clientZombieProxies.Count; i++)
            {
                if (_clientTargetPos.TryGetValue(i + 1, out Vector3 target))
                {
                    _clientZombieProxies[i].position = Vector3.Lerp(
                        _clientZombieProxies[i].position,
                        target,
                        Time.deltaTime * 14f);
                }
            }
        }

        private void StepNetworkTick(float tickStep)
        {
            _serverTick++;
            _playerSnaps.Clear();
            for (int p = 1; p <= Mathf.Clamp(simulatedPlayers, 1, 4); p++)
            {
                _playerSnaps.Add(new PlayerSnapshotState(
                    (byte)p, Mathf.Cos(Time.time + p) * 4f, 0f, Mathf.Sin(Time.time + p) * 4f,
                    (Time.time * 40f) % 360f, 0f, 0, 1, false));
            }

            _zombieSnaps.Clear();
            var hitboxes = new List<ZombieHitboxFrame>(_hostZombieProxies.Count);
            for (int i = 0; i < _hostZombieProxies.Count; i++)
            {
                Vector3 p = _hostZombieProxies[i].position;
                float yaw = _hostZombieProxies[i].eulerAngles.y;
                _zombieSnaps.Add(new ZombieReplicationState(
                    i + 1,
                    (ZombieArchetype)(i % 4),
                    p.x, p.y, p.z, yaw,
                    ZombieAnimState.Run,
                    0, 255));
                hitboxes.Add(new ZombieHitboxFrame(
                    i + 1,
                    new Vec3(p.x, p.y, p.z), 0.45f,
                    new Vec3(p.x, p.y + 0.75f, p.z), 0.22f));
            }

            _lagComp.RecordTick(_serverTick, hitboxes);
            _transport.BroadcastSnapshot(_serverTick, _playerSnaps, _zombieSnaps);
            _transport.Pump(tickStep);

            while (_transport.TryDequeueReceivedSnapshot(out _, _decodedPlayers, _decodedZombies))
            {
                for (int i = 0; i < _decodedZombies.Count; i++)
                {
                    var z = _decodedZombies[i];
                    _clientTargetPos[z.EntityId] = new Vector3(z.PosX, z.PosY, z.PosZ);
                }
            }
        }

        public void ToggleImpairment()
        {
            simulateImpairment = !simulateImpairment;
            _transport.SimulatedRttMs = simulateImpairment ? rttMs : 0f;
            _transport.SimulatedPacketLoss = simulateImpairment ? packetLossRate : 0f;
        }

        public void ExportTelemetryReceipt()
        {
            BandwidthTelemetryReport tel = _transport.GetTelemetry();
            float p95 = ComputeP95FrameMs();
            string dir = Path.Combine(Application.dataPath, "..", "Docs", "Implementation", "S002-CoopV2", "Evidence");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"NetcodeSpike_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");
            string json = string.Format(
                CultureInfo.InvariantCulture,
                "{{\n" +
                "  \"timestampUtc\": \"{0}\",\n" +
                "  \"transportMode\": \"{1}\",\n" +
                "  \"simulatedPlayers\": {2},\n" +
                "  \"activeZombies\": {3},\n" +
                "  \"tickRateHz\": {4:F1},\n" +
                "  \"impairmentEnabled\": {5},\n" +
                "  \"rttMs\": {6:F1},\n" +
                "  \"packetLossRate\": {7:F3},\n" +
                "  \"elapsedSeconds\": {8:F2},\n" +
                "  \"wireKilobytesPerSecond\": {9:F2},\n" +
                "  \"meets80KbpsBudget\": {10},\n" +
                "  \"packetsSent\": {11},\n" +
                "  \"packetsDropped\": {12},\n" +
                "  \"p95FrameMs\": {13:F2}\n" +
                "}}\n",
                DateTime.UtcNow.ToString("O"),
                _transport.Mode,
                simulatedPlayers,
                zombieCount,
                tickRateHz,
                simulateImpairment ? "true" : "false",
                _transport.SimulatedRttMs,
                _transport.SimulatedPacketLoss,
                tel.ElapsedSeconds,
                tel.KilobytesPerSecond,
                tel.Meets80KbpsBudget ? "true" : "false",
                tel.TotalPacketsSent,
                tel.TotalPacketsDropped,
                p95);
            File.WriteAllText(file, json);
            _lastExportPath = file;
            Debug.Log($"[S002 Netcode Spike] Exported receipt to {file}");
        }

        private float ComputeP95FrameMs()
        {
            if (_frameTimesMs.Count == 0) return 0f;
            var sorted = new List<float>(_frameTimesMs);
            sorted.Sort();
            int idx = Mathf.Clamp((int)(sorted.Count * 0.95f), 0, sorted.Count - 1);
            return sorted[idx];
        }

        private void OnGUI()
        {
            if (_transport == null) return;
            BandwidthTelemetryReport tel = _transport.GetTelemetry();
            float fps = Time.unscaledDeltaTime > 0.0001f ? 1f / Time.unscaledDeltaTime : 0f;

            GUILayout.BeginArea(new Rect(16, 16, 400, 260), GUI.skin.box);
            GUILayout.Label("<b>LAST SIGNAL v2.0 — S002 Netcode Spike (D-002)</b>");
            GUILayout.Label($"Transport: {_transport.Mode} | Players: {simulatedPlayers} | Zombies: {zombieCount}");
            GUILayout.Label($"Impairment: {(simulateImpairment ? $"{rttMs}ms RTT / {packetLossRate * 100f:F1}% Loss" : "0ms LAN")} [F6]");
            GUILayout.Label($"Wire Throughput: {tel.KilobytesPerSecond:F2} KB/s (Budget <= 80 KB/s: {(tel.Meets80KbpsBudget ? "PASS" : "FAIL")})");
            GUILayout.Label($"Packets Sent: {tel.TotalPacketsSent} | Dropped: {tel.TotalPacketsDropped}");
            GUILayout.Label($"FPS: {fps:F1} | p95: {ComputeP95FrameMs():F2} ms");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Toggle 100ms Loss [F6]")) ToggleImpairment();
            if (GUILayout.Button("Export Receipt [F7]")) ExportTelemetryReceipt();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_lastExportPath))
                GUILayout.Label("Saved: " + Path.GetFileName(_lastExportPath));
            GUILayout.EndArea();
        }
    }
}
