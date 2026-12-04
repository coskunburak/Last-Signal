using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    public enum BenchmarkLightingMode
    {
        PowerOffFlashlights = 0,
        PowerOnFloodlights = 1,
        BlackoutStormSurge = 2
    }

    /// <summary>
    /// S002 Art Benchmark Controller (D-001): compares dark/flashlight, powered floodlight,
    /// and Wave-5 Blackout fog lighting with 40 zombie proxies & rain in URP 17.5.0.
    /// </summary>
    public sealed class ArtBenchmarkController : MonoBehaviour
    {
        [SerializeField] private Light directionalMoonLight;
        [SerializeField] private Light[] playerFlashlights = Array.Empty<Light>();
        [SerializeField] private Light[] facilityFloodlights = Array.Empty<Light>();
        [SerializeField] private Light[] emergencyAmberLights = Array.Empty<Light>();
        [SerializeField] private GameObject zombieCrowdRoot;
        [SerializeField] private ParticleSystem rainSystem;

        private readonly List<float> _frameTimesMs = new List<float>(600);
        private BenchmarkLightingMode _mode = BenchmarkLightingMode.PowerOffFlashlights;
        private bool _crowdVisible = true;
        private string _lastExportPath = string.Empty;

        public void Configure(
            Light moonLight,
            Light[] flashlights,
            Light[] floodlights,
            Light[] amberLights,
            GameObject crowdRoot,
            ParticleSystem rain)
        {
            directionalMoonLight = moonLight;
            playerFlashlights = flashlights ?? Array.Empty<Light>();
            facilityFloodlights = floodlights ?? Array.Empty<Light>();
            emergencyAmberLights = amberLights ?? Array.Empty<Light>();
            zombieCrowdRoot = crowdRoot;
            rainSystem = rain;
        }

        private void Start()
        {
            ApplyMode(BenchmarkLightingMode.PowerOffFlashlights);
        }

        private void Update()
        {
            if (Keyboard.current != null)
            {
                if (Keyboard.current.f1Key.wasPressedThisFrame) ApplyMode(BenchmarkLightingMode.PowerOffFlashlights);
                if (Keyboard.current.f2Key.wasPressedThisFrame) ApplyMode(BenchmarkLightingMode.PowerOnFloodlights);
                if (Keyboard.current.f3Key.wasPressedThisFrame) ApplyMode(BenchmarkLightingMode.BlackoutStormSurge);
                if (Keyboard.current.f4Key.wasPressedThisFrame) ToggleCrowd();
                if (Keyboard.current.f5Key.wasPressedThisFrame) ExportBenchmarkReceipt();
            }

            _frameTimesMs.Add(Time.unscaledDeltaTime * 1000f);
            if (_frameTimesMs.Count > 1800) _frameTimesMs.RemoveAt(0);

            if (_mode == BenchmarkLightingMode.BlackoutStormSurge)
            {
                float flicker = 0.2f + Mathf.PerlinNoise(Time.time * 11f, 1.7f) * 1.4f;
                for (int i = 0; i < emergencyAmberLights.Length; i++)
                {
                    if (emergencyAmberLights[i] != null) emergencyAmberLights[i].intensity = flicker;
                }
            }
        }

        public void ApplyMode(BenchmarkLightingMode mode)
        {
            _mode = mode;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;

            bool powerOn = mode == BenchmarkLightingMode.PowerOnFloodlights;
            bool blackout = mode == BenchmarkLightingMode.BlackoutStormSurge;

            if (directionalMoonLight != null)
                directionalMoonLight.intensity = blackout ? 0.08f : (powerOn ? 0.28f : 0.16f);

            for (int i = 0; i < playerFlashlights.Length; i++)
            {
                if (playerFlashlights[i] != null)
                    playerFlashlights[i].enabled = !powerOn || i == 0;
            }

            for (int i = 0; i < facilityFloodlights.Length; i++)
            {
                if (facilityFloodlights[i] != null)
                    facilityFloodlights[i].enabled = powerOn;
            }

            for (int i = 0; i < emergencyAmberLights.Length; i++)
            {
                if (emergencyAmberLights[i] != null)
                {
                    emergencyAmberLights[i].enabled = !powerOn;
                    emergencyAmberLights[i].intensity = 1.6f;
                }
            }

            RenderSettings.fogColor = blackout
                ? new Color(0.18f, 0.22f, 0.24f)
                : new Color(0.353f, 0.420f, 0.439f); // #5A6B70 Cold Fog
            RenderSettings.fogDensity = blackout ? 0.042f : (powerOn ? 0.016f : 0.025f);

            if (rainSystem != null)
            {
                var emission = rainSystem.emission;
                emission.rateOverTime = blackout ? 1400f : 700f;
            }
        }

        public void ToggleCrowd()
        {
            _crowdVisible = !_crowdVisible;
            if (zombieCrowdRoot != null) zombieCrowdRoot.SetActive(_crowdVisible);
        }

        public void ExportBenchmarkReceipt()
        {
            float p95 = ComputeP95FrameMs();
            float fps = Time.unscaledDeltaTime > 0.0001f ? 1f / Time.unscaledDeltaTime : 0f;
            string dir = Path.Combine(Application.dataPath, "..", "Docs", "Implementation", "S002-CoopV2", "Evidence");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"ArtBenchmark_{_mode}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.json");
            string json = string.Format(
                CultureInfo.InvariantCulture,
                "{{\n" +
                "  \"timestampUtc\": \"{0}\",\n" +
                "  \"lightingMode\": \"{1}\",\n" +
                "  \"crowd40ZombiesVisible\": {2},\n" +
                "  \"instantFps\": {3:F1},\n" +
                "  \"p95FrameMs\": {4:F2},\n" +
                "  \"meets1667msBudget\": {5}\n" +
                "}}\n",
                DateTime.UtcNow.ToString("O"),
                _mode,
                _crowdVisible ? "true" : "false",
                fps,
                p95,
                p95 <= 16.67f ? "true" : "false");
            File.WriteAllText(file, json);
            _lastExportPath = file;
            Debug.Log($"[S002 Art Benchmark] Exported receipt to {file}");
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
            float fps = Time.unscaledDeltaTime > 0.0001f ? 1f / Time.unscaledDeltaTime : 0f;
            GUILayout.BeginArea(new Rect(16, 16, 420, 210), GUI.skin.box);
            GUILayout.Label("<b>LAST SIGNAL v2.0 — S002 Art Benchmark (D-001 / URP 17.5.0)</b>");
            GUILayout.Label($"Mode: {_mode} | 40-Zombie Crowd: {(_crowdVisible ? "ON" : "OFF")}");
            GUILayout.Label($"FPS: {fps:F1} | p95: {ComputeP95FrameMs():F2} ms (Target <= 16.67 ms)");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Power Off [F1]")) ApplyMode(BenchmarkLightingMode.PowerOffFlashlights);
            if (GUILayout.Button("Power On [F2]")) ApplyMode(BenchmarkLightingMode.PowerOnFloodlights);
            if (GUILayout.Button("Blackout [F3]")) ApplyMode(BenchmarkLightingMode.BlackoutStormSurge);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Toggle 40Z [F4]")) ToggleCrowd();
            if (GUILayout.Button("Export Receipt [F5]")) ExportBenchmarkReceipt();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_lastExportPath))
                GUILayout.Label("Saved: " + Path.GetFileName(_lastExportPath));
            GUILayout.EndArea();
        }
    }
}
