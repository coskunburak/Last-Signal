using System;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Profiling;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-steady-state-allocation performance overlay stub toggled via F4 (New Input System).
    /// </summary>
    public sealed class CoopPerfOverlayStub : MonoBehaviour
    {
        public static readonly ProfilerMarker HostTick = new ProfilerMarker("LastSignal.Coop.HostTick");
        public static readonly ProfilerMarker SnapshotEncode = new ProfilerMarker("LastSignal.Coop.SnapshotEncode");
        public static readonly ProfilerMarker LagCompRewind = new ProfilerMarker("LastSignal.Coop.LagCompRewind");
        public static readonly ProfilerMarker ZombieAiBucket = new ProfilerMarker("LastSignal.Coop.ZombieAiBucket");
        public static readonly ProfilerMarker BallisticsQuery = new ProfilerMarker("LastSignal.Coop.BallisticsQuery");
        public static readonly ProfilerMarker HudDirtyRefresh = new ProfilerMarker("LastSignal.Coop.HudDirtyRefresh");

        private const float RefreshIntervalSeconds = 0.25f;

        [SerializeField] private bool _startVisible = false;

        private readonly StringBuilder _sb = new StringBuilder(128);
        private readonly GUIContent _content = new GUIContent();
        private GUIStyle _boxStyle;

        private bool _isVisible;
        private float _smoothedFrameTimeMs = 16.67f;
        private float _refreshTimer;
        private int _lastGcGen0Count;

        public bool IsVisible => _isVisible;

        private void Awake()
        {
            _isVisible = _startVisible;
            _lastGcGen0Count = GC.CollectionCount(0);
            _refreshTimer = _isVisible ? RefreshIntervalSeconds : 0f;
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f4Key.wasPressedThisFrame)
            {
                _isVisible = !_isVisible;
                if (_isVisible)
                {
                    _refreshTimer = RefreshIntervalSeconds;
                }
            }

            float dt = Time.unscaledDeltaTime;
            float frameMs = dt * 1000f;
            _smoothedFrameTimeMs = (_smoothedFrameTimeMs * 0.9f) + (frameMs * 0.1f);

            if (!_isVisible)
            {
                return;
            }

            _refreshTimer += dt;
            if (_refreshTimer < RefreshIntervalSeconds)
            {
                return;
            }

            _refreshTimer -= RefreshIntervalSeconds;
            RefreshOverlayText();
        }

        private void RefreshOverlayText()
        {
            int frameTenths = Mathf.RoundToInt(_smoothedFrameTimeMs * 10f);
            int frameWhole = frameTenths / 10;
            int frameFrac = frameTenths % 10;

            int fps = _smoothedFrameTimeMs > 0.01f
                ? Mathf.RoundToInt(1000f / _smoothedFrameTimeMs)
                : 0;

            long totalAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
            long allocTenthsMb = (totalAllocatedBytes * 10L) / (1024L * 1024L);
            long allocWholeMb = allocTenthsMb / 10L;
            long allocFracMb = allocTenthsMb % 10L;

            int currentGc0 = GC.CollectionCount(0);
            int gcDelta = currentGc0 - _lastGcGen0Count;
            _lastGcGen0Count = currentGc0;

            _sb.Clear();
            _sb.Append("CZ PERF [F4]\n");
            _sb.Append("Frame: ").Append(frameWhole).Append('.').Append(frameFrac).Append(" ms (")
               .Append(fps).Append(" FPS)\n");
            _sb.Append("Alloc: ").Append(allocWholeMb).Append('.').Append(allocFracMb).Append(" MB\n");
            _sb.Append("GC0 d: ").Append(gcDelta);

            _content.text = _sb.ToString();
        }

        private void OnGUI()
        {
            if (!_isVisible)
            {
                return;
            }

            if (_boxStyle == null)
            {
                _boxStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.UpperLeft,
                    fontSize = 12
                };
            }

            GUI.Box(new Rect(Screen.width - 252f, 12f, 240f, 88f), _content, _boxStyle);
        }
    }
}
