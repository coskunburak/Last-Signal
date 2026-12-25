using System;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    public enum ThreatDirectionSector : byte
    {
        Ahead = 0,
        Right = 1,
        Behind = 2,
        Left = 3
    }

    public enum ThreatCueKind : byte
    {
        Howler = 0,
        Stalker = 1,
        Brute = 2,
        Bomber = 3,
        SignalHusk = 4,
        ArmoredRiot = 5,
        Runner = 6
    }

    /// <summary>
    /// Zero-allocation directional threat subtitle presenter (S038 WP-04).
    /// Renders pooled directional cues such as [HOWLER -> RIGHT] and [BRUTE -> BEHIND]
    /// using pre-allocated char[] buffers and TMP_Text.SetCharArray with 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopSubtitlePresenter : MonoBehaviour
    {
        public const int MaxSubtitleSlots = 4;
        public const int SlotCharBufferCapacity = 64;

        private static readonly string[] ThreatLabels =
        {
            "HOWLER",
            "STALKER",
            "BRUTE",
            "BOMBER",
            "SIGNAL HUSK",
            "ARMORED RIOT",
            "RUNNER"
        };

        private static readonly string[] DirectionLabels =
        {
            "AHEAD",
            "RIGHT",
            "BEHIND",
            "LEFT"
        };

        private sealed class SubtitleSlot
        {
            public readonly char[] CharBuffer = new char[SlotCharBufferCapacity];
            public int CharLength;
            public string ThreatLabel = string.Empty;
            public Vector3 WorldPosition;
            public Transform TrackedTransform;
            public float RemainingSeconds;
            public ThreatDirectionSector LastDirection;
            public bool Active;
            public bool Dirty;
            public GameObject Root;
            public Image Background;
            public Image AccentBar;
            public TMP_Text Label;
        }

        private static CoopSubtitlePresenter _instance;

        [SerializeField] private Transform _listenerTransform;
        [SerializeField] private Canvas _subtitleCanvas;
        [SerializeField] private bool _subtitlesEnabled = true;
        [SerializeField] private ColorblindPaletteMode _colorblindMode = ColorblindPaletteMode.Default;
        [SerializeField, Range(AccessibilityProfileSettings.MinUiScale, AccessibilityProfileSettings.MaxUiScale)]
        private float _uiScale = AccessibilityProfileSettings.DefaultUiScale;

        private readonly SubtitleSlot[] _slots = new SubtitleSlot[MaxSubtitleSlots];
        private CanvasScaler _canvasScaler;
        private RectTransform _safeAreaRoot;
        private RectTransform _slotStackRoot;
        private Texture2D _whiteTex;
        private Sprite _whiteSprite;
        private bool _uiBuilt;
        private bool _ownsCanvas;
        private int _lastManualTickFrame = -1;
        private int _lastScreenWidth = -1;
        private int _lastScreenHeight = -1;
        private Rect _lastSafeArea;

        public static CoopSubtitlePresenter Instance => _instance;

        public bool SubtitlesEnabled => _subtitlesEnabled;
        public ColorblindPaletteMode ColorblindMode => _colorblindMode;
        public float UiScale => _uiScale;
        public Canvas SubtitleCanvas => _subtitleCanvas;
        public RectTransform SafeAreaRoot => _safeAreaRoot;
        public RectTransform SlotStackRoot => _slotStackRoot;

        public int ActiveSlotCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < MaxSubtitleSlots; i++)
                {
                    if (_slots[i] != null && _slots[i].Active)
                        count++;
                }
                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        public static ThreatDirectionSector ComputeDirectionSector(
            Vector3 listenerForward,
            Vector3 listenerRight,
            Vector3 listenerPosition,
            Vector3 threatWorldPosition)
        {
            Vector3 toThreat = threatWorldPosition - listenerPosition;
            toThreat.y = 0f;
            float sqrMag = toThreat.sqrMagnitude;
            if (sqrMag <= 0.0001f)
                return ThreatDirectionSector.Ahead;

            Vector3 dir = toThreat / Mathf.Sqrt(sqrMag);

            Vector3 fwd = listenerForward;
            fwd.y = 0f;
            float fwdSqr = fwd.sqrMagnitude;
            fwd = fwdSqr > 0.0001f ? fwd / Mathf.Sqrt(fwdSqr) : Vector3.forward;

            Vector3 right = listenerRight;
            right.y = 0f;
            float rightSqr = right.sqrMagnitude;
            right = rightSqr > 0.0001f ? right / Mathf.Sqrt(rightSqr) : Vector3.Cross(Vector3.up, fwd);

            float fwdDot = Vector3.Dot(fwd, dir);
            float rightDot = Vector3.Dot(right, dir);

            if (Mathf.Abs(rightDot) >= Mathf.Abs(fwdDot))
                return rightDot >= 0f ? ThreatDirectionSector.Right : ThreatDirectionSector.Left;

            return fwdDot >= 0f ? ThreatDirectionSector.Ahead : ThreatDirectionSector.Behind;
        }

        public static int FormatDirectionalSubtitle(
            char[] destination,
            string threatLabel,
            ThreatDirectionSector direction)
        {
            if (destination == null || destination.Length == 0)
                return 0;

            string safeThreat = string.IsNullOrEmpty(threatLabel) ? "THREAT" : threatLabel;
            int dirIdx = (int)direction;
            string dirLabel = dirIdx >= 0 && dirIdx < DirectionLabels.Length ? DirectionLabels[dirIdx] : "AHEAD";

            int pos = 0;
            pos = AppendChar(destination, pos, '[');
            pos = AppendString(destination, pos, safeThreat);
            pos = AppendString(destination, pos, " -> ");
            pos = AppendString(destination, pos, dirLabel);
            pos = AppendChar(destination, pos, ']');
            return pos;
        }

        private static int AppendChar(char[] destination, int pos, char c)
        {
            if (pos < destination.Length)
                destination[pos++] = c;
            return pos;
        }

        private static int AppendString(char[] destination, int pos, string value)
        {
            if (string.IsNullOrEmpty(value))
                return pos;

            int len = value.Length;
            for (int i = 0; i < len && pos < destination.Length; i++)
                destination[pos++] = value[i];
            return pos;
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            if (_instance == null)
                _instance = this;
            EnsureInitialized();
            if (_listenerTransform == null && Camera.main != null)
                _listenerTransform = Camera.main.transform;
        }

        private void Update()
        {
            if (_lastManualTickFrame == Time.frameCount)
                return;

            TickSubtitles(Time.unscaledDeltaTime);
        }

        private void OnDisable()
        {
            ClearAllSubtitles();
            if (_instance == this)
                _instance = null;
        }

        private void OnDestroy()
        {
            if (_instance == this)
                _instance = null;

            CleanupProceduralAssets();
        }

        public void EnsureInitialized()
        {
            for (int i = 0; i < MaxSubtitleSlots; i++)
            {
                if (_slots[i] == null)
                    _slots[i] = new SubtitleSlot();
            }

            if (!_uiBuilt)
                BuildUiHierarchy();

            ApplyPaletteToSlots();
            ApplyScaleAndSafeArea(force: true);
            ApplyVisibilityState();
        }

        public void SetListenerTransform(Transform listener)
        {
            _listenerTransform = listener;
        }

        public void SetSubtitlesEnabled(bool enabled)
        {
            _subtitlesEnabled = enabled;
            EnsureInitialized();
            ApplyVisibilityState();
        }

        public void SetColorblindMode(ColorblindPaletteMode mode)
        {
            ColorblindPaletteMode valid =
                (int)mode >= (int)ColorblindPaletteMode.Default && (int)mode <= (int)ColorblindPaletteMode.Tritanopia
                    ? mode
                    : ColorblindPaletteMode.Default;

            _colorblindMode = valid;
            EnsureInitialized();
            ApplyPaletteToSlots();
        }

        public void SetUiScale(float scale)
        {
            float sanitized = float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f
                ? AccessibilityProfileSettings.DefaultUiScale
                : Mathf.Clamp(scale, AccessibilityProfileSettings.MinUiScale, AccessibilityProfileSettings.MaxUiScale);

            _uiScale = sanitized;
            EnsureInitialized();
            ApplyScaleAndSafeArea(force: true);
        }

        public void ApplySafeArea(Rect safeArea, Vector2 screenSize)
        {
            EnsureInitialized();
            if (_safeAreaRoot == null || screenSize.x <= 1f || screenSize.y <= 1f)
                return;

            float minX = Mathf.Clamp01(safeArea.x / screenSize.x);
            float minY = Mathf.Clamp01(safeArea.y / screenSize.y);
            float maxX = Mathf.Clamp01((safeArea.x + safeArea.width) / screenSize.x);
            float maxY = Mathf.Clamp01((safeArea.y + safeArea.height) / screenSize.y);

            if (maxX <= minX)
            {
                minX = 0f;
                maxX = 1f;
            }
            if (maxY <= minY)
            {
                minY = 0f;
                maxY = 1f;
            }

            _safeAreaRoot.anchorMin = new Vector2(minX, minY);
            _safeAreaRoot.anchorMax = new Vector2(maxX, maxY);
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;
        }

        public int ShowThreatCue(
            ThreatCueKind kind,
            Vector3 threatWorldPosition,
            float durationSeconds = 2.0f,
            Transform trackedTransform = null)
        {
            int idx = (int)kind;
            string label = idx >= 0 && idx < ThreatLabels.Length ? ThreatLabels[idx] : "HOWLER";
            return ShowThreatCue(label, threatWorldPosition, durationSeconds, trackedTransform);
        }

        public int ShowThreatCue(
            string threatLabel,
            Vector3 threatWorldPosition,
            float durationSeconds = 2.0f,
            Transform trackedTransform = null)
        {
            EnsureInitialized();
            if (_listenerTransform == null && Camera.main != null)
                _listenerTransform = Camera.main.transform;

            string safeLabel = string.IsNullOrEmpty(threatLabel) ? "THREAT" : threatLabel;
            float safeDuration = durationSeconds > 0.05f ? durationSeconds : 2.0f;

            int targetIdx = -1;
            for (int i = 0; i < MaxSubtitleSlots; i++)
            {
                if (_slots[i].Active && string.Equals(_slots[i].ThreatLabel, safeLabel, StringComparison.Ordinal))
                {
                    targetIdx = i;
                    break;
                }
            }

            if (targetIdx < 0)
            {
                for (int i = 0; i < MaxSubtitleSlots; i++)
                {
                    if (!_slots[i].Active)
                    {
                        targetIdx = i;
                        break;
                    }
                }
            }

            if (targetIdx < 0)
            {
                float minRem = float.MaxValue;
                targetIdx = 0;
                for (int i = 0; i < MaxSubtitleSlots; i++)
                {
                    if (_slots[i].RemainingSeconds < minRem)
                    {
                        minRem = _slots[i].RemainingSeconds;
                        targetIdx = i;
                    }
                }
            }

            SubtitleSlot slot = _slots[targetIdx];
            slot.Active = true;
            slot.ThreatLabel = safeLabel;
            slot.WorldPosition = trackedTransform != null ? trackedTransform.position : threatWorldPosition;
            slot.TrackedTransform = trackedTransform;
            slot.RemainingSeconds = safeDuration;
            slot.Dirty = true;

            ThreatDirectionSector sector = ComputeCurrentSector(slot.WorldPosition);
            slot.LastDirection = sector;
            slot.Dirty = false;
            slot.CharLength = FormatDirectionalSubtitle(slot.CharBuffer, slot.ThreatLabel, sector);

            if (slot.Label != null)
                slot.Label.SetCharArray(slot.CharBuffer, 0, slot.CharLength);
            if (slot.Root != null)
                slot.Root.SetActive(_subtitlesEnabled);

            return targetIdx;
        }

        public void TickSubtitles(float dt)
        {
            _lastManualTickFrame = Time.frameCount;
            if (!_uiBuilt)
                return;

            ApplyScaleAndSafeArea(force: false);

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            for (int i = 0; i < MaxSubtitleSlots; i++)
            {
                SubtitleSlot slot = _slots[i];
                if (slot == null || !slot.Active)
                    continue;

                slot.RemainingSeconds -= safeDt;
                if (slot.RemainingSeconds <= 0f)
                {
                    slot.Active = false;
                    slot.TrackedTransform = null;
                    slot.RemainingSeconds = 0f;
                    if (slot.Root != null && slot.Root.activeSelf)
                        slot.Root.SetActive(false);
                    continue;
                }

                if (!_subtitlesEnabled)
                {
                    if (slot.Root != null && slot.Root.activeSelf)
                        slot.Root.SetActive(false);
                    continue;
                }

                if (slot.Root != null && !slot.Root.activeSelf)
                    slot.Root.SetActive(true);

                if (slot.TrackedTransform != null)
                    slot.WorldPosition = slot.TrackedTransform.position;

                ThreatDirectionSector sector = ComputeCurrentSector(slot.WorldPosition);
                if (slot.Dirty || sector != slot.LastDirection)
                {
                    slot.LastDirection = sector;
                    slot.Dirty = false;
                    slot.CharLength = FormatDirectionalSubtitle(slot.CharBuffer, slot.ThreatLabel, sector);
                    if (slot.Label != null)
                        slot.Label.SetCharArray(slot.CharBuffer, 0, slot.CharLength);
                }
            }
        }

        public void ClearAllSubtitles()
        {
            for (int i = 0; i < MaxSubtitleSlots; i++)
            {
                SubtitleSlot slot = _slots[i];
                if (slot == null)
                    continue;
                slot.Active = false;
                slot.TrackedTransform = null;
                slot.RemainingSeconds = 0f;
                slot.CharLength = 0;
                if (slot.Root != null && slot.Root.activeSelf)
                    slot.Root.SetActive(false);
            }
        }

        public int CopySlotText(int slotIndex, char[] destination)
        {
            if (slotIndex < 0 || slotIndex >= MaxSubtitleSlots || destination == null)
                return 0;

            SubtitleSlot slot = _slots[slotIndex];
            if (slot == null || !slot.Active || slot.CharLength <= 0)
                return 0;

            int count = Math.Min(slot.CharLength, destination.Length);
            for (int i = 0; i < count; i++)
                destination[i] = slot.CharBuffer[i];
            return count;
        }

        public string GetSlotTextForDiagnostics(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= MaxSubtitleSlots)
                return string.Empty;

            SubtitleSlot slot = _slots[slotIndex];
            if (slot == null || !slot.Active || slot.CharLength <= 0)
                return string.Empty;

            return new string(slot.CharBuffer, 0, slot.CharLength);
        }

        private ThreatDirectionSector ComputeCurrentSector(Vector3 threatWorldPos)
        {
            if (_listenerTransform != null)
            {
                return ComputeDirectionSector(
                    _listenerTransform.forward,
                    _listenerTransform.right,
                    _listenerTransform.position,
                    threatWorldPos);
            }

            return ComputeDirectionSector(Vector3.forward, Vector3.right, Vector3.zero, threatWorldPos);
        }

        private void ApplyScaleAndSafeArea(bool force)
        {
            if (_canvasScaler != null)
            {
                float scale = Mathf.Clamp(
                    _uiScale,
                    AccessibilityProfileSettings.MinUiScale,
                    AccessibilityProfileSettings.MaxUiScale);
                Vector2 targetRef = new Vector2(1920f / scale, 1080f / scale);
                if (force || (_canvasScaler.referenceResolution - targetRef).sqrMagnitude > 0.01f)
                    _canvasScaler.referenceResolution = targetRef;
            }

            int w = Screen.width;
            int h = Screen.height;
            Rect safe = Screen.safeArea;
            if (force || w != _lastScreenWidth || h != _lastScreenHeight || safe != _lastSafeArea)
            {
                _lastScreenWidth = w;
                _lastScreenHeight = h;
                _lastSafeArea = safe;
                ApplySafeArea(safe, new Vector2(w, h));
            }
        }

        private void ApplyVisibilityState()
        {
            if (_slotStackRoot != null)
                _slotStackRoot.gameObject.SetActive(_subtitlesEnabled);

            for (int i = 0; i < MaxSubtitleSlots; i++)
            {
                SubtitleSlot slot = _slots[i];
                if (slot?.Root != null)
                    slot.Root.SetActive(_subtitlesEnabled && slot.Active);
            }
        }

        private void ApplyPaletteToSlots()
        {
            RgbaColor accentRgba = ArmoryCosmeticCatalog.GetAccessibilityColor(_colorblindMode, AccessibilityUiRole.ThreatSubtitleAccent);
            RgbaColor bgRgba = ArmoryCosmeticCatalog.GetAccessibilityColor(_colorblindMode, AccessibilityUiRole.ThreatSubtitleBackground);
            var accentColor = new Color(accentRgba.R, accentRgba.G, accentRgba.B, accentRgba.A);
            var bgColor = new Color(bgRgba.R, bgRgba.G, bgRgba.B, bgRgba.A);

            for (int i = 0; i < MaxSubtitleSlots; i++)
            {
                SubtitleSlot slot = _slots[i];
                if (slot == null)
                    continue;
                if (slot.Background != null)
                    slot.Background.color = bgColor;
                if (slot.AccentBar != null)
                    slot.AccentBar.color = accentColor;
                if (slot.Label != null)
                    slot.Label.color = accentColor;
            }
        }

        private void BuildUiHierarchy()
        {
            if (_uiBuilt)
                return;
            _uiBuilt = true;

            if (_whiteSprite == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
                _whiteSprite = Sprite.Create(_whiteTex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            }

            if (_subtitleCanvas == null)
            {
                var canvasGo = new GameObject(
                    "CoopSubtitleCanvas",
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler));
                canvasGo.transform.SetParent(transform, false);
                _subtitleCanvas = canvasGo.GetComponent<Canvas>();
                _subtitleCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _subtitleCanvas.sortingOrder = 115;
                _canvasScaler = canvasGo.GetComponent<CanvasScaler>();
                _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                _canvasScaler.referenceResolution = new Vector2(1920f, 1080f);
                _canvasScaler.matchWidthOrHeight = 0.5f;
                _ownsCanvas = true;
            }
            else
            {
                _canvasScaler = _subtitleCanvas.GetComponent<CanvasScaler>();
            }

            var safeGo = new GameObject("SubtitleSafeArea", typeof(RectTransform));
            safeGo.transform.SetParent(_subtitleCanvas.transform, false);
            _safeAreaRoot = (RectTransform)safeGo.transform;
            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = Vector2.zero;
            _safeAreaRoot.offsetMax = Vector2.zero;

            var stackGo = new GameObject("DirectionalSubtitleStack", typeof(RectTransform));
            stackGo.transform.SetParent(_safeAreaRoot, false);
            _slotStackRoot = (RectTransform)stackGo.transform;
            _slotStackRoot.anchorMin = new Vector2(0.5f, 0f);
            _slotStackRoot.anchorMax = new Vector2(0.5f, 0f);
            _slotStackRoot.pivot = new Vector2(0.5f, 0f);
            _slotStackRoot.anchoredPosition = new Vector2(0f, 152f);
            _slotStackRoot.sizeDelta = new Vector2(520f, MaxSubtitleSlots * 36f);

            for (int i = 0; i < MaxSubtitleSlots; i++)
            {
                float y = i * 36f;
                var rowGo = new GameObject($"SubtitleSlot_{i}", typeof(RectTransform), typeof(Image));
                rowGo.transform.SetParent(_slotStackRoot, false);
                var rt = (RectTransform)rowGo.transform;
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, y);
                rt.sizeDelta = new Vector2(520f, 32f);

                var bg = rowGo.GetComponent<Image>();
                bg.sprite = _whiteSprite;
                bg.raycastTarget = false;

                var accentGo = new GameObject("Accent", typeof(RectTransform), typeof(Image));
                accentGo.transform.SetParent(rowGo.transform, false);
                var accentRt = (RectTransform)accentGo.transform;
                accentRt.anchorMin = new Vector2(0f, 0f);
                accentRt.anchorMax = new Vector2(0f, 1f);
                accentRt.pivot = new Vector2(0f, 0.5f);
                accentRt.offsetMin = Vector2.zero;
                accentRt.offsetMax = new Vector2(5f, 0f);
                var accentImg = accentGo.GetComponent<Image>();
                accentImg.sprite = _whiteSprite;
                accentImg.raycastTarget = false;

                var labelGo = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelGo.transform.SetParent(rowGo.transform, false);
                var labelRt = (RectTransform)labelGo.transform;
                labelRt.anchorMin = Vector2.zero;
                labelRt.anchorMax = Vector2.one;
                labelRt.offsetMin = new Vector2(12f, 0f);
                labelRt.offsetMax = new Vector2(-12f, 0f);

                var tmp = labelGo.GetComponent<TextMeshProUGUI>();
                tmp.fontSize = 16f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.raycastTarget = false;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;

                rowGo.SetActive(false);

                SubtitleSlot slot = _slots[i];
                slot.Root = rowGo;
                slot.Background = bg;
                slot.AccentBar = accentImg;
                slot.Label = tmp;
            }
        }

        private void CleanupProceduralAssets()
        {
            if (_ownsCanvas && _subtitleCanvas != null)
            {
                Destroy(_subtitleCanvas.gameObject);
                _subtitleCanvas = null;
            }

            if (_whiteSprite != null)
            {
                Destroy(_whiteSprite);
                _whiteSprite = null;
            }

            if (_whiteTex != null)
            {
                Destroy(_whiteTex);
                _whiteTex = null;
            }
        }
    }
}
