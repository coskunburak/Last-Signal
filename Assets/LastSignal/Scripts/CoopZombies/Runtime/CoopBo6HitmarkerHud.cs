using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-04 WP-03: High-contrast Crimson-Gold Critical Kill Double-X hitmarker
    /// (1.55x -> 1.0x scale punch, 12 deg micro-twist, 0.18s decay) + pre-allocated 4-slot
    /// pooled "+115 CRITICAL" / "+90 KILL" micro-pop HUD drifting upward 24 px over 0.75s
    /// near the lower-right reticle periphery with strictly 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBo6HitmarkerHud : MonoBehaviour
    {
        public const int TickCount = 4;
        public const int PopPoolCapacity = 4;
        public const float CriticalDecaySeconds = Bo6KillFeelDomain.CriticalHitmarkerDecaySec; // 0.18s
        public const float StandardDecaySeconds = 0.14f;
        public const float PopDurationSeconds = 0.75f;
        public const float PopDriftPixels = 24.0f;
        public const float MaxStepSeconds = Bo6KillFeelDomain.MaxStepDtSec;

        public static readonly Color CriticalCrimsonColor = new Color(1.0f, 0.1411765f, 0.1411765f, 1f); // #FF2424
        public static readonly Color CriticalGoldColor = new Color(1.0f, 0.8196079f, 0.4000000f, 1f);    // #FFD166
        public static readonly Color StandardWhiteColor = new Color(1.0f, 1.0f, 1.0f, 1f);               // #FFFFFF
        public static readonly Vector2 PopBaseOffsetPixels = new Vector2(54f, -34f);

        private static readonly float[] TickAnglesDeg = { 45f, 135f, 225f, 315f };

        private static readonly char[] SuffixCritical = { ' ', 'C', 'R', 'I', 'T', 'I', 'C', 'A', 'L' };
        private static readonly char[] SuffixKill = { ' ', 'K', 'I', 'L', 'L' };
        private static readonly char[] SuffixSever = { ' ', 'S', 'E', 'V', 'E', 'R' };

        private struct PopSlot
        {
            public GameObject Go;
            public RectTransform Rect;
            public TextMeshProUGUI Text;
            public Vector2 StartPos;
            public Color BaseColor;
            public float ElapsedSec;
            public float CurrentAlpha;
            public bool Active;
        }

        public static CoopBo6HitmarkerHud ActiveInstance { get; private set; }

        [SerializeField] private float _outerTickOffsetPixels = 11f;
        [SerializeField] private Vector2 _outerTickSizePixels = new Vector2(12f, 3.0f);
        [SerializeField] private float _innerTickOffsetPixels = 6.5f;
        [SerializeField] private Vector2 _innerTickSizePixels = new Vector2(7.5f, 2.2f);

        private readonly RectTransform[] _outerRects = new RectTransform[TickCount];
        private readonly Image[] _outerImages = new Image[TickCount];
        private readonly RectTransform[] _innerRects = new RectTransform[TickCount];
        private readonly Image[] _innerImages = new Image[TickCount];
        private readonly PopSlot[] _popSlots = new PopSlot[PopPoolCapacity];
        private readonly char[] _popCharBuffer = new char[32];
        private readonly char[] _digitScratch = new char[12];

        private RectTransform _hudCanvasRoot;
        private RectTransform _hitmarkerRoot;
        private RectTransform _crosshairAnchorTarget;
        private Texture2D _tickTexture;
        private Sprite _tickSprite;
        private bool _uiBuilt;

        private Color _activeOuterColor = CriticalCrimsonColor;
        private float _durationSec = CriticalDecaySeconds;
        private float _remainingSec;
        private float _startScale = 1.0f;
        private float _currentScale = 1.0f;
        private float _startTwistDeg;
        private float _currentTwistDeg;
        private float _currentAlpha;
        private bool _isDoubleXActive;
        private int _nextPopIndex;
        private int _lastLateUpdateFrame = -1;

        public bool IsVisible => _remainingSec > 0f && _currentAlpha > 0.001f;
        public bool IsDoubleXActive => _isDoubleXActive;
        public float RemainingSec => _remainingSec;
        public float DurationSec => _durationSec;
        public float CurrentScale => _currentScale;
        public float CurrentTwistDeg => _currentTwistDeg;
        public float CurrentAlpha => _currentAlpha;
        public int ActivePopCount { get; private set; }
        public int PreallocatedPopCapacity => _uiBuilt ? PopPoolCapacity : 0;
        public int TotalKillsDisplayed { get; private set; }
        public int TotalPopsTriggered { get; private set; }
        public RectTransform HitmarkerRoot => _hitmarkerRoot;

        private void Awake()
        {
            if (ActiveInstance == null)
                ActiveInstance = this;
        }

        private void OnDisable()
        {
            ClearAll();
        }

        private void OnDestroy()
        {
            ClearAll();
            CleanupProceduralAssets();
            if (ReferenceEquals(ActiveInstance, this))
                ActiveInstance = null;
        }

        private void LateUpdate()
        {
            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            TickHud(Time.deltaTime);
        }

        public void Configure(RectTransform hudCanvasRoot, RectTransform crosshairAnchorTarget = null)
        {
            if (hudCanvasRoot != null)
                _hudCanvasRoot = hudCanvasRoot;
            if (crosshairAnchorTarget != null)
                _crosshairAnchorTarget = crosshairAnchorTarget;

            EnsureUiBuilt();
            if (ActiveInstance == null)
                ActiveInstance = this;
        }

        public void TriggerKillFeedback(in Bo6KillConfirmOutput output, int scorePoints = 0)
        {
            EnsureUiBuilt();

            bool isCrit = output.FeedbackType == KillFeedbackType.CriticalHeadKill ||
                          output.FeedbackType == KillFeedbackType.ExplosiveOverkill;
            bool isLimbSever = output.FeedbackType == KillFeedbackType.LimbSeverKill;

            _isDoubleXActive = isCrit;
            _activeOuterColor = CriticalCrimsonColor;
            _durationSec = isCrit ? CriticalDecaySeconds : StandardDecaySeconds;
            _remainingSec = _durationSec;
            _startScale = output.HitmarkerScalePunch >= 1.0f ? output.HitmarkerScalePunch : 1.25f;
            _currentScale = _startScale;
            _startTwistDeg = output.HitmarkerTwistDeg;
            _currentTwistDeg = _startTwistDeg;
            _currentAlpha = 1.0f;

            ApplyHitmarkerVisualState(visible: true);

            int resolvedPoints = scorePoints > 0
                ? scorePoints
                : (isCrit ? 115 : (isLimbSever ? 100 : 90));

            SpawnPopLabel(resolvedPoints, output.FeedbackType);
            TotalKillsDisplayed++;
        }

        public void TickHud(float dt)
        {
            if (!_uiBuilt)
                return;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                ? 0f
                : (dt > MaxStepSeconds ? MaxStepSeconds : dt);

            if (_remainingSec > 0f)
            {
                _remainingSec -= safeDt;
                if (_remainingSec <= 0f)
                {
                    _remainingSec = 0f;
                    _currentScale = 1.0f;
                    _currentTwistDeg = 0f;
                    _currentAlpha = 0f;
                    _isDoubleXActive = false;
                    ApplyHitmarkerVisualState(visible: false);
                }
                else
                {
                    float u = _durationSec > 0.0001f
                        ? Mathf.Clamp01(1.0f - (_remainingSec / _durationSec))
                        : 1.0f;
                    float easeOut = 1.0f - ((1.0f - u) * (1.0f - u));

                    _currentScale = Mathf.Lerp(_startScale, 1.0f, easeOut);
                    _currentTwistDeg = Mathf.Lerp(_startTwistDeg, 0f, easeOut);
                    _currentAlpha = u > 0.55f ? Mathf.Clamp01(1.0f - ((u - 0.55f) / 0.45f)) : 1.0f;
                    ApplyHitmarkerVisualState(visible: true);
                }
            }

            if (ActivePopCount > 0)
            {
                for (int i = 0; i < PopPoolCapacity; i++)
                {
                    ref PopSlot slot = ref _popSlots[i];
                    if (!slot.Active)
                        continue;

                    slot.ElapsedSec += safeDt;
                    if (slot.ElapsedSec >= PopDurationSeconds)
                    {
                        slot.Active = false;
                        slot.CurrentAlpha = 0f;
                        if (slot.Text != null)
                            slot.Text.enabled = false;
                        if (slot.Go != null && slot.Go.activeSelf)
                            slot.Go.SetActive(false);
                        if (ActivePopCount > 0)
                            ActivePopCount--;
                        continue;
                    }

                    float u = Mathf.Clamp01(slot.ElapsedSec / PopDurationSeconds);
                    float driftEase = 1.0f - ((1.0f - u) * (1.0f - u));
                    float alpha = u > 0.50f ? Mathf.Clamp01(1.0f - ((u - 0.50f) / 0.50f)) : 1.0f;
                    slot.CurrentAlpha = alpha;

                    if (slot.Rect != null)
                        slot.Rect.anchoredPosition = slot.StartPos + new Vector2(0f, PopDriftPixels * driftEase);

                    if (slot.Text != null)
                    {
                        Color c = slot.BaseColor;
                        c.a = alpha;
                        slot.Text.color = c;
                    }
                }
            }
        }

        public void StepForTesting(float dt)
        {
            _lastLateUpdateFrame = Time.frameCount;
            TickHud(dt);
        }

        public void ClearAll()
        {
            _remainingSec = 0f;
            _currentScale = 1.0f;
            _currentTwistDeg = 0f;
            _currentAlpha = 0f;
            _isDoubleXActive = false;
            ApplyHitmarkerVisualState(visible: false);

            if (_uiBuilt)
            {
                for (int i = 0; i < PopPoolCapacity; i++)
                {
                    ref PopSlot slot = ref _popSlots[i];
                    slot.Active = false;
                    slot.ElapsedSec = 0f;
                    slot.CurrentAlpha = 0f;
                    if (slot.Text != null)
                        slot.Text.enabled = false;
                    if (slot.Go != null && slot.Go.activeSelf)
                        slot.Go.SetActive(false);
                }
            }
            ActivePopCount = 0;
        }

        public Image GetOuterTickImage(int index) => (uint)index < TickCount ? _outerImages[index] : null;
        public Image GetInnerTickImage(int index) => (uint)index < TickCount ? _innerImages[index] : null;
        public bool IsPopSlotActive(int index) => (uint)index < PopPoolCapacity && _popSlots[index].Active;
        public float GetPopSlotAlpha(int index) => (uint)index < PopPoolCapacity ? _popSlots[index].CurrentAlpha : 0f;
        public Vector2 GetPopSlotPosition(int index) =>
            (uint)index < PopPoolCapacity && _popSlots[index].Rect != null
                ? _popSlots[index].Rect.anchoredPosition
                : Vector2.zero;

        private void SpawnPopLabel(int points, KillFeedbackType feedbackType)
        {
            int idx = _nextPopIndex;
            _nextPopIndex = (_nextPopIndex + 1) % PopPoolCapacity;

            ref PopSlot slot = ref _popSlots[idx];
            if (!slot.Active)
                ActivePopCount++;

            Vector2 anchorCenter = _crosshairAnchorTarget != null ? _crosshairAnchorTarget.anchoredPosition : Vector2.zero;
            int stackJitter = (TotalPopsTriggered % 2) == 0 ? 0 : -14;

            slot.Active = true;
            slot.ElapsedSec = 0f;
            slot.CurrentAlpha = 1.0f;
            slot.StartPos = anchorCenter + PopBaseOffsetPixels + new Vector2(0f, stackJitter);

            bool isCrit = feedbackType == KillFeedbackType.CriticalHeadKill ||
                          feedbackType == KillFeedbackType.ExplosiveOverkill;
            slot.BaseColor = isCrit
                ? CriticalGoldColor
                : (feedbackType == KillFeedbackType.LimbSeverKill
                    ? new Color(1.0f, 0.56f, 0.34f, 1f)
                    : StandardWhiteColor);

            char[] suffix = isCrit
                ? SuffixCritical
                : (feedbackType == KillFeedbackType.LimbSeverKill ? SuffixSever : SuffixKill);

            int len = FormatScoreIntoCharBuffer(points, suffix);

            if (slot.Rect != null)
                slot.Rect.anchoredPosition = slot.StartPos;
            if (slot.Go != null && !slot.Go.activeSelf)
                slot.Go.SetActive(true);
            if (slot.Text != null)
            {
                slot.Text.color = slot.BaseColor;
                slot.Text.SetCharArray(_popCharBuffer, 0, len);
                slot.Text.enabled = true;
            }

            TotalPopsTriggered++;
        }

        private int FormatScoreIntoCharBuffer(int points, char[] suffix)
        {
            int safePoints = points < 0 ? 0 : points;
            int pos = 0;
            _popCharBuffer[pos++] = '+';

            if (safePoints == 0)
            {
                _popCharBuffer[pos++] = '0';
            }
            else
            {
                int digitCount = 0;
                int val = safePoints;
                while (val > 0 && digitCount < _digitScratch.Length)
                {
                    _digitScratch[digitCount++] = (char)('0' + (val % 10));
                    val /= 10;
                }
                for (int i = digitCount - 1; i >= 0 && pos < _popCharBuffer.Length; i--)
                    _popCharBuffer[pos++] = _digitScratch[i];
            }

            for (int i = 0; i < suffix.Length && pos < _popCharBuffer.Length; i++)
                _popCharBuffer[pos++] = suffix[i];

            return pos;
        }

        private void EnsureUiBuilt()
        {
            if (_uiBuilt && _hitmarkerRoot != null)
                return;

            Transform parent = _hudCanvasRoot != null ? (Transform)_hudCanvasRoot : transform;

            if (_tickSprite == null)
            {
                _tickTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = "SGore04_HitmarkerTickTex",
                    hideFlags = HideFlags.HideAndDontSave
                };
                for (int y = 0; y < 2; y++)
                {
                    for (int x = 0; x < 2; x++)
                        _tickTexture.SetPixel(x, y, Color.white);
                }
                _tickTexture.Apply();

                _tickSprite = Sprite.Create(_tickTexture, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f));
                _tickSprite.hideFlags = HideFlags.HideAndDontSave;
            }

            var rootGo = new GameObject("Bo6KillHitmarkerRoot", typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            _hitmarkerRoot = rootGo.GetComponent<RectTransform>();
            _hitmarkerRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _hitmarkerRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _hitmarkerRoot.pivot = new Vector2(0.5f, 0.5f);
            _hitmarkerRoot.sizeDelta = new Vector2(72f, 72f);
            _hitmarkerRoot.anchoredPosition = _crosshairAnchorTarget != null ? _crosshairAnchorTarget.anchoredPosition : Vector2.zero;

            for (int i = 0; i < TickCount; i++)
            {
                float angleDeg = TickAnglesDeg[i];
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

                CreateTickImage(
                    _hitmarkerRoot,
                    "Bo6OuterTick_" + i,
                    dir * _outerTickOffsetPixels,
                    _outerTickSizePixels,
                    angleDeg,
                    out _outerRects[i],
                    out _outerImages[i]);

                CreateTickImage(
                    _hitmarkerRoot,
                    "Bo6InnerTick_" + i,
                    dir * _innerTickOffsetPixels,
                    _innerTickSizePixels,
                    angleDeg,
                    out _innerRects[i],
                    out _innerImages[i]);
            }

            int prewarmLen = FormatScoreIntoCharBuffer(115, SuffixCritical);
            for (int i = 0; i < PopPoolCapacity; i++)
            {
                var popGo = new GameObject("Bo6KillPop_" + i, typeof(RectTransform), typeof(TextMeshProUGUI));
                popGo.transform.SetParent(parent, false);

                var popRt = (RectTransform)popGo.transform;
                popRt.anchorMin = new Vector2(0.5f, 0.5f);
                popRt.anchorMax = new Vector2(0.5f, 0.5f);
                popRt.pivot = new Vector2(0f, 0.5f);
                popRt.anchoredPosition = PopBaseOffsetPixels;
                popRt.sizeDelta = new Vector2(180f, 28f);

                var tmp = popGo.GetComponent<TextMeshProUGUI>();
                tmp.fontSize = 16f;
                tmp.fontStyle = FontStyles.Bold;
                tmp.alignment = TextAlignmentOptions.MidlineLeft;
                tmp.raycastTarget = false;
                tmp.textWrappingMode = TextWrappingModes.NoWrap;
                tmp.color = CriticalGoldColor;
                tmp.SetCharArray(_popCharBuffer, 0, prewarmLen);
                tmp.enabled = false;
                popGo.SetActive(false);

                _popSlots[i] = new PopSlot
                {
                    Go = popGo,
                    Rect = popRt,
                    Text = tmp,
                    StartPos = PopBaseOffsetPixels,
                    BaseColor = CriticalGoldColor,
                    ElapsedSec = 0f,
                    CurrentAlpha = 0f,
                    Active = false
                };
            }

            _uiBuilt = true;
            ActivePopCount = 0;
        }

        private void CreateTickImage(
            RectTransform root,
            string name,
            Vector2 anchoredPos,
            Vector2 size,
            float angleDeg,
            out RectTransform rt,
            out Image img)
        {
            var tickGo = new GameObject(name, typeof(RectTransform), typeof(Image));
            tickGo.transform.SetParent(root, false);

            rt = tickGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            rt.anchoredPosition = anchoredPos;
            rt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);

            img = tickGo.GetComponent<Image>();
            img.sprite = _tickSprite;
            img.raycastTarget = false;
            img.enabled = false;
            img.color = Color.clear;
        }

        private void ApplyHitmarkerVisualState(bool visible)
        {
            if (!_uiBuilt)
                return;

            if (_hitmarkerRoot != null)
            {
                if (_crosshairAnchorTarget != null && visible)
                    _hitmarkerRoot.anchoredPosition = _crosshairAnchorTarget.anchoredPosition;

                _hitmarkerRoot.localScale = new Vector3(_currentScale, _currentScale, 1f);
                _hitmarkerRoot.localRotation = Quaternion.Euler(0f, 0f, _currentTwistDeg);
            }

            Color outerCol = _activeOuterColor;
            outerCol.a = visible ? _currentAlpha : 0f;

            Color innerCol = CriticalGoldColor;
            bool showInner = visible && _isDoubleXActive;
            innerCol.a = showInner ? _currentAlpha : 0f;

            for (int i = 0; i < TickCount; i++)
            {
                Image outer = _outerImages[i];
                if (outer != null)
                {
                    outer.color = outerCol;
                    if (outer.enabled != visible)
                        outer.enabled = visible;
                }

                Image inner = _innerImages[i];
                if (inner != null)
                {
                    inner.color = innerCol;
                    if (inner.enabled != showInner)
                        inner.enabled = showInner;
                }
            }
        }

        private void CleanupProceduralAssets()
        {
            if (_tickSprite != null)
            {
                if (Application.isPlaying)
                    Destroy(_tickSprite);
                else
                    DestroyImmediate(_tickSprite);
                _tickSprite = null;
            }

            if (_tickTexture != null)
            {
                if (Application.isPlaying)
                    Destroy(_tickTexture);
                else
                    DestroyImmediate(_tickTexture);
                _tickTexture = null;
            }
        }
    }
}
