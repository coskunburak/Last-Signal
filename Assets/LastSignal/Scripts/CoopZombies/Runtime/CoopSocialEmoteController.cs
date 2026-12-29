using System;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Co-op Tactical Social / Emote System (Y key + NumPad 1-4):
    /// - Tap [Y]: plays active-weapon-matched Military Salute immediately
    /// - Hold [Y] (>= 0.18s): opens lightweight 4-slice UGUI Radial Emote Wheel
    /// - [NumPad 1-4]: direct shortcuts for all 4 MilitarySalute01 variants
    /// - Cancels cleanly on movement sprint/roll, firing, ADS, reload, melee, throw, or damage.
    /// Zero steady-state Update() GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopSocialEmoteController : MonoBehaviour
    {
        public const float HoldThresholdSeconds = 0.18f;
        public const float DefaultEmoteDurationSeconds = 1.65f;
        public const float WheelRadiusPixels = 110f;
        public const float VirtualPointerSensitivity = 0.0085f;
        private const int SliceCount = 4;

        private static readonly string[] SliceLabels =
        {
            "Salute (Unarmed)",
            "Salute (AR)",
            "Salute (Rifle)",
            "Salute (Heavy)"
        };

        private CoopPlayerController _player;
        private bool _isHoldingInput;
        private float _holdElapsed;
        private bool _isWheelOpen;
        private Vector2 _virtualPointerOffset;
        private int _hoveredIndex = -1;

        private bool _savedCursorLocked;
        private CursorLockMode _savedCursorLockMode;
        private bool _savedCursorVisible;
        private bool _hasSavedCursorState;

        private Canvas _wheelCanvas;
        private RectTransform _wheelRoot;
        private readonly Image[] _sliceImages = new Image[SliceCount];
        private TextMeshProUGUI _centerLabel;
        private bool _uiBuilt;
        private int _lastHighlighted = -1;

        public SocialEmoteId ActiveEmote { get; private set; }
        public float EmoteRemainingSeconds { get; private set; }
        public bool IsEmotePlaying => ActiveEmote != SocialEmoteId.None && EmoteRemainingSeconds > 0f;
        public bool IsWheelOpen => _isWheelOpen;

        public event Action<SocialEmoteId, bool> OnSocialEmoteTriggered;
        public event Action OnSocialEmoteCancelled;

        public void Configure(CoopPlayerController player)
        {
            _player = player;
        }

        private void Awake()
        {
            if (_player == null)
                _player = GetComponent<CoopPlayerController>();
        }

        private void OnDisable()
        {
            CancelWheel();
            CancelActiveEmote();
        }

        public void TickSocial(
            float dt,
            bool cursorLocked,
            bool isBlocked,
            SoldierWeaponType activeWeaponType,
            float horizontalSpeedMps,
            bool isProne,
            bool isDowned)
        {
            if (IsEmotePlaying)
            {
                EmoteRemainingSeconds = Mathf.Max(0f, EmoteRemainingSeconds - Mathf.Max(0f, dt));
                if (EmoteRemainingSeconds <= 0f)
                    ActiveEmote = SocialEmoteId.None;
            }

            if (isBlocked || isDowned)
            {
                CancelWheel();
                if (IsEmotePlaying)
                    CancelActiveEmote();
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            // NumPad 1-4 direct salute triggers
            if (cursorLocked && !_isWheelOpen)
            {
                if (kb.numpad1Key.wasPressedThisFrame)
                    TriggerEmote(SocialEmoteId.SaluteUnarmed, horizontalSpeedMps, isProne);
                else if (kb.numpad2Key.wasPressedThisFrame)
                    TriggerEmote(SocialEmoteId.SaluteAssaultRifle, horizontalSpeedMps, isProne);
                else if (kb.numpad3Key.wasPressedThisFrame)
                    TriggerEmote(SocialEmoteId.SaluteRifle, horizontalSpeedMps, isProne);
                else if (kb.numpad4Key.wasPressedThisFrame)
                    TriggerEmote(SocialEmoteId.SaluteHeavy, horizontalSpeedMps, isProne);
            }

            bool yPressed = kb.yKey.wasPressedThisFrame;
            bool yHeld = kb.yKey.isPressed;
            bool yReleased = kb.yKey.wasReleasedThisFrame;

            if (yPressed && cursorLocked && !_isHoldingInput)
            {
                _isHoldingInput = true;
                _holdElapsed = 0f;
                _virtualPointerOffset = Vector2.zero;
                _hoveredIndex = -1;
            }

            if (_isHoldingInput && yHeld)
            {
                _holdElapsed += Time.unscaledDeltaTime;
                if (!_isWheelOpen && _holdElapsed >= HoldThresholdSeconds)
                    OpenWheel();

                if (_isWheelOpen)
                {
                    Mouse mouse = Mouse.current;
                    if (mouse != null)
                        _virtualPointerOffset = Vector2.ClampMagnitude(_virtualPointerOffset + mouse.delta.ReadValue() * VirtualPointerSensitivity, 1f);
                    UpdateSelectionFromOffset(_virtualPointerOffset);
                }
            }

            if (_isHoldingInput && (yReleased || !yHeld))
            {
                bool wasOpen = _isWheelOpen;
                int chosen = _hoveredIndex;
                _isHoldingInput = false;
                _holdElapsed = 0f;
                _virtualPointerOffset = Vector2.zero;
                _hoveredIndex = -1;

                if (wasOpen)
                {
                    CloseWheel();
                    if (chosen >= 0 && chosen < SliceCount)
                        TriggerEmote((SocialEmoteId)(chosen + 1), horizontalSpeedMps, isProne);
                }
                else
                {
                    SocialEmoteId autoId = SoldierCombatVariantDomain.ResolveAutoSalute(activeWeaponType);
                    TriggerEmote(autoId, horizontalSpeedMps, isProne);
                }
            }
        }

        public void TriggerEmote(SocialEmoteId emoteId, float horizontalSpeedMps = 0f, bool isProne = false)
        {
            if (emoteId == SocialEmoteId.None)
                return;

            ActiveEmote = emoteId;
            EmoteRemainingSeconds = DefaultEmoteDurationSeconds;
            bool fullBody = horizontalSpeedMps <= 0.15f && !isProne;
            OnSocialEmoteTriggered?.Invoke(emoteId, fullBody);
        }

        public void CancelActiveEmote()
        {
            if (ActiveEmote == SocialEmoteId.None && EmoteRemainingSeconds <= 0f)
                return;

            ActiveEmote = SocialEmoteId.None;
            EmoteRemainingSeconds = 0f;
            OnSocialEmoteCancelled?.Invoke();
        }

        public void CancelWheel()
        {
            _isHoldingInput = false;
            _holdElapsed = 0f;
            _virtualPointerOffset = Vector2.zero;
            _hoveredIndex = -1;
            if (_isWheelOpen)
                CloseWheel();
        }

        private void OpenWheel()
        {
            _isWheelOpen = true;
            _hasSavedCursorState = true;
            _savedCursorLocked = _player != null && _player.CursorLocked;
            _savedCursorLockMode = Cursor.lockState;
            _savedCursorVisible = Cursor.visible;

            if (_player != null && _savedCursorLocked)
                _player.SetCursorLock(false);

            EnsureWheelUiBuilt();
            if (_wheelRoot != null)
                _wheelRoot.gameObject.SetActive(true);
            UpdateSelectionFromOffset(_virtualPointerOffset);
        }

        private void CloseWheel()
        {
            _isWheelOpen = false;
            if (_wheelRoot != null)
                _wheelRoot.gameObject.SetActive(false);

            if (_hasSavedCursorState)
            {
                _hasSavedCursorState = false;
                if (_player != null)
                    _player.SetCursorLock(_savedCursorLocked);
                else
                {
                    Cursor.lockState = _savedCursorLockMode;
                    Cursor.visible = _savedCursorVisible;
                }
            }
        }

        private void UpdateSelectionFromOffset(Vector2 offset)
        {
            int idx = -1;
            if (offset.sqrMagnitude >= 0.04f)
            {
                float angle = Mathf.Atan2(offset.x, offset.y) * Mathf.Rad2Deg;
                if (angle < 0f) angle += 360f;
                idx = Mathf.FloorToInt(((angle + 45f) % 360f) / 90f) % SliceCount;
            }

            _hoveredIndex = idx;
            if (_uiBuilt && idx != _lastHighlighted)
            {
                _lastHighlighted = idx;
                for (int i = 0; i < SliceCount; i++)
                {
                    if (_sliceImages[i] != null)
                    {
                        _sliceImages[i].color = i == idx
                            ? new Color(0.22f, 0.74f, 0.97f, 0.92f)
                            : new Color(0.10f, 0.13f, 0.17f, 0.78f);
                    }
                }
                if (_centerLabel != null)
                    _centerLabel.text = idx >= 0 ? SliceLabels[idx] : "Tactical Salute";
            }
        }

        private void EnsureWheelUiBuilt()
        {
            if (_uiBuilt)
                return;

            var canvasGo = new GameObject("SocialEmoteWheelCanvas");
            canvasGo.transform.SetParent(transform, false);
            _wheelCanvas = canvasGo.AddComponent<Canvas>();
            _wheelCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _wheelCanvas.sortingOrder = 61;
            canvasGo.AddComponent<CanvasScaler>();

            var rootGo = new GameObject("SocialWheelRoot");
            rootGo.transform.SetParent(canvasGo.transform, false);
            _wheelRoot = rootGo.AddComponent<RectTransform>();
            _wheelRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _wheelRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _wheelRoot.pivot = new Vector2(0.5f, 0.5f);
            _wheelRoot.sizeDelta = new Vector2(WheelRadiusPixels * 2.4f, WheelRadiusPixels * 2.4f);

            for (int i = 0; i < SliceCount; i++)
            {
                float rad = (i * 90f) * Mathf.Deg2Rad;
                Vector2 pos = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)) * (WheelRadiusPixels * 0.75f);

                var sliceGo = new GameObject("EmoteSlice");
                sliceGo.transform.SetParent(_wheelRoot, false);
                var rect = sliceGo.AddComponent<RectTransform>();
                rect.sizeDelta = new Vector2(88f, 44f);
                rect.anchoredPosition = pos;

                var img = sliceGo.AddComponent<Image>();
                img.raycastTarget = false;
                img.color = new Color(0.10f, 0.13f, 0.17f, 0.78f);
                _sliceImages[i] = img;

                if (TMP_Settings.GetSettings() != null)
                {
                    var lblGo = new GameObject("Label");
                    lblGo.transform.SetParent(rect, false);
                    var lblRect = lblGo.AddComponent<RectTransform>();
                    lblRect.anchorMin = Vector2.zero;
                    lblRect.anchorMax = Vector2.one;
                    lblRect.offsetMin = Vector2.zero;
                    lblRect.offsetMax = Vector2.zero;
                    var tmp = lblGo.AddComponent<TextMeshProUGUI>();
                    tmp.raycastTarget = false;
                    tmp.fontSize = 11f;
                    tmp.alignment = TextAlignmentOptions.Center;
                    tmp.text = SliceLabels[i];
                }
            }

            if (TMP_Settings.GetSettings() != null)
            {
                var centerGo = new GameObject("CenterLabel");
                centerGo.transform.SetParent(_wheelRoot, false);
                var centerRect = centerGo.AddComponent<RectTransform>();
                centerRect.sizeDelta = new Vector2(160f, 28f);
                _centerLabel = centerGo.AddComponent<TextMeshProUGUI>();
                _centerLabel.raycastTarget = false;
                _centerLabel.fontSize = 13f;
                _centerLabel.alignment = TextAlignmentOptions.Center;
            }

            _wheelRoot.gameObject.SetActive(false);
            _uiBuilt = true;
        }
    }
}
