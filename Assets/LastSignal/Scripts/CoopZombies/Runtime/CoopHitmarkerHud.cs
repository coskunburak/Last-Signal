using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-FEEL-05 WP-03 / WP-05: Zero-GC center-crosshair 4-tick UGUI hitmarker overlay.
    /// Pre-allocates 4 diagonal tick Images once in Configure/EnsureUiBuilt and flashes
    /// crisp White (#FFFFFF, 1.0x, 0.11s) on body hits or Urgent Crimson (#FF2424,
    /// 1.35x -> 1.0x punch, 0.15s) on headshots and fatal kills.
    /// Strictly listens to CoopPlayerController.OnLocalShooterHitConfirmed (owner-scoped).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopHitmarkerHud : MonoBehaviour
    {
        public const int TickCount = 4;
        public const float BodyDecaySeconds = 0.11f;
        public const float CriticalDecaySeconds = 0.15f;
        public const float BodyScale = 1.0f;
        public const float CriticalStartScale = 1.35f;
        public const float CriticalEndScale = 1.0f;
        public const float MaxStepSeconds = 0.05f;

        public static readonly Color BodyWhiteColor = new Color(1.0f, 1.0f, 1.0f, 1.0f);            // #FFFFFF
        public static readonly Color CriticalCrimsonColor = new Color(1.0f, 0.1411765f, 0.1411765f, 1f); // #FF2424

        private static readonly float[] TickAnglesDeg = { 45f, 135f, 225f, 315f };

        [SerializeField] private float _tickOffsetPixels = 10f;
        [SerializeField] private Vector2 _tickSizePixels = new Vector2(10f, 2.5f);

        private readonly RectTransform[] _tickRects = new RectTransform[TickCount];
        private readonly Image[] _tickImages = new Image[TickCount];

        private RectTransform _hudCanvasRoot;
        private RectTransform _hitmarkerRoot;
        private RectTransform _crosshairAnchorTarget;
        private CoopPlayerController _subscribedPlayer;
        private Texture2D _tickTexture;
        private Sprite _tickSprite;
        private bool _uiBuilt;

        private Color _activeColor = BodyWhiteColor;
        private float _durationSec = BodyDecaySeconds;
        private float _remainingSec;
        private float _startScale = BodyScale;
        private float _currentScale = BodyScale;
        private float _currentAlpha;
        private bool _isCriticalHit;
        private int _lastLateUpdateFrame = -1;

        public bool IsVisible => _remainingSec > 0f && _currentAlpha > 0.001f;
        public float RemainingSec => _remainingSec;
        public float DurationSec => _durationSec;
        public float CurrentScale => _currentScale;
        public float CurrentAlpha => _currentAlpha;
        public Color ActiveColor => _activeColor;
        public bool IsCriticalHit => _isCriticalHit;
        public RectTransform HitmarkerRoot => _hitmarkerRoot;
        public int PreallocatedTickCount => _uiBuilt ? TickCount : 0;

        private void OnDisable()
        {
            UnsubscribePlayer();
            Clear();
        }

        private void OnDestroy()
        {
            UnsubscribePlayer();
            Clear();
            CleanupProceduralAssets();
        }

        private void LateUpdate()
        {
            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            TickHitmarker(Time.deltaTime);
        }

        public void Configure(
            RectTransform hudCanvasRoot,
            CoopPlayerController player,
            RectTransform crosshairAnchorTarget = null)
        {
            if (hudCanvasRoot != null)
                _hudCanvasRoot = hudCanvasRoot;
            if (crosshairAnchorTarget != null)
                _crosshairAnchorTarget = crosshairAnchorTarget;

            EnsureUiBuilt();
            SubscribePlayer(player);
        }

        public void TriggerHit(bool isHeadshot, bool isFatal)
        {
            EnsureUiBuilt();

            _isCriticalHit = isHeadshot || isFatal;
            _activeColor = _isCriticalHit ? CriticalCrimsonColor : BodyWhiteColor;
            _durationSec = _isCriticalHit ? CriticalDecaySeconds : BodyDecaySeconds;
            _remainingSec = _durationSec;
            _startScale = _isCriticalHit ? CriticalStartScale : BodyScale;
            _currentScale = _startScale;
            _currentAlpha = 1.0f;

            ApplyVisualState(visible: true);
        }

        public void Clear()
        {
            _remainingSec = 0f;
            _currentScale = BodyScale;
            _currentAlpha = 0f;
            _isCriticalHit = false;
            ApplyVisualState(visible: false);
        }

        public void TickHitmarker(float dt)
        {
            if (!_uiBuilt)
                return;

            if (_remainingSec <= 0f)
                return;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                ? 0f
                : (dt > MaxStepSeconds ? MaxStepSeconds : dt);

            _remainingSec -= safeDt;
            if (_remainingSec <= 0f)
            {
                Clear();
                return;
            }

            float u = _durationSec > 0.0001f
                ? Mathf.Clamp01(1.0f - (_remainingSec / _durationSec))
                : 1.0f;

            _currentScale = Mathf.Lerp(_startScale, CriticalEndScale, u);
            _currentAlpha = Mathf.Clamp01(1.0f - u);

            if (_hitmarkerRoot != null && _crosshairAnchorTarget != null)
                _hitmarkerRoot.anchoredPosition = _crosshairAnchorTarget.anchoredPosition;

            ApplyVisualState(visible: true);
        }

        public void StepForTesting(float dt)
        {
            _lastLateUpdateFrame = Time.frameCount;
            TickHitmarker(dt);
        }

        public Image GetTickImage(int index)
        {
            return (uint)index < TickCount ? _tickImages[index] : null;
        }

        private void HandleLocalShooterHitConfirmed(bool isHeadshot, bool isFatal)
        {
            if (_subscribedPlayer != null && !_subscribedPlayer.IsLocalShooterOwner)
                return;

            TriggerHit(isHeadshot, isFatal);
        }

        private void SubscribePlayer(CoopPlayerController player)
        {
            if (ReferenceEquals(_subscribedPlayer, player))
                return;

            UnsubscribePlayer();
            _subscribedPlayer = player;
            if (_subscribedPlayer != null)
                _subscribedPlayer.OnLocalShooterHitConfirmed += HandleLocalShooterHitConfirmed;
        }

        private void UnsubscribePlayer()
        {
            if (_subscribedPlayer != null)
            {
                _subscribedPlayer.OnLocalShooterHitConfirmed -= HandleLocalShooterHitConfirmed;
                _subscribedPlayer = null;
            }
        }

        private void EnsureUiBuilt()
        {
            if (_uiBuilt && _hitmarkerRoot != null)
                return;

            Transform parent = _hudCanvasRoot != null ? (Transform)_hudCanvasRoot : transform;

            if (_tickSprite == null)
            {
                _tickTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                _tickTexture.hideFlags = HideFlags.HideAndDontSave;
                for (int y = 0; y < 2; y++)
                {
                    for (int x = 0; x < 2; x++)
                        _tickTexture.SetPixel(x, y, Color.white);
                }
                _tickTexture.Apply();

                _tickSprite = Sprite.Create(_tickTexture, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f));
                _tickSprite.hideFlags = HideFlags.HideAndDontSave;
            }

            var rootGo = new GameObject("LocationalHitmarkerRoot", typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            _hitmarkerRoot = rootGo.GetComponent<RectTransform>();
            _hitmarkerRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _hitmarkerRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _hitmarkerRoot.pivot = new Vector2(0.5f, 0.5f);
            _hitmarkerRoot.sizeDelta = new Vector2(64f, 64f);
            _hitmarkerRoot.anchoredPosition = _crosshairAnchorTarget != null ? _crosshairAnchorTarget.anchoredPosition : Vector2.zero;

            for (int i = 0; i < TickCount; i++)
            {
                float angleDeg = TickAnglesDeg[i];
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));

                var tickGo = new GameObject($"HitmarkerTick_{i}", typeof(RectTransform), typeof(Image));
                tickGo.transform.SetParent(_hitmarkerRoot, false);

                RectTransform tickRt = tickGo.GetComponent<RectTransform>();
                tickRt.anchorMin = new Vector2(0.5f, 0.5f);
                tickRt.anchorMax = new Vector2(0.5f, 0.5f);
                tickRt.pivot = new Vector2(0.5f, 0.5f);
                tickRt.sizeDelta = _tickSizePixels;
                tickRt.anchoredPosition = dir * _tickOffsetPixels;
                tickRt.localRotation = Quaternion.Euler(0f, 0f, angleDeg);

                Image img = tickGo.GetComponent<Image>();
                img.sprite = _tickSprite;
                img.raycastTarget = false;
                img.enabled = false;
                img.color = Color.clear;

                _tickRects[i] = tickRt;
                _tickImages[i] = img;
            }

            _uiBuilt = true;
        }

        private void ApplyVisualState(bool visible)
        {
            if (!_uiBuilt)
                return;

            if (_hitmarkerRoot != null)
            {
                if (_crosshairAnchorTarget != null && visible)
                    _hitmarkerRoot.anchoredPosition = _crosshairAnchorTarget.anchoredPosition;

                _hitmarkerRoot.localScale = new Vector3(_currentScale, _currentScale, 1f);
            }

            Color c = _activeColor;
            c.a = visible ? _currentAlpha : 0f;

            for (int i = 0; i < TickCount; i++)
            {
                Image img = _tickImages[i];
                if (img == null)
                    continue;

                img.color = c;
                if (img.enabled != visible)
                    img.enabled = visible;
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
