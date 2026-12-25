using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using PrimeTween;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC combat feedback presenter: dynamic crosshair bloom, 4-tier geometric hitmarkers
    /// driven by zero-allocation PrimeTween 2-stage punch curves, Double-X kill ring + headshot
    /// micro-kick, colorblind palette overrides, and pooled floating +SP delta toasts (S010/S032A).
    /// </summary>
    public sealed class CoopHitmarkerPresenter : MonoBehaviour
    {
        public const string ColorblindModePrefKey = "LastSignal.HitmarkerColorblindMode";

        private static readonly Dictionary<int, string> SpToastLabels = BuildSpToastLabelCache();

        // Pre-cached non-allocating callbacks for PrimeTween target-passing overloads (0 B/frame GC).
        private static readonly Action<CoopHitmarkerPresenter, float> ApplyScaleCallback =
            (target, value) => target.HitmarkerScale = value;
        private static readonly Action<CoopHitmarkerPresenter, float> ApplyAlphaCallback =
            (target, value) => target._hitmarkerAlpha = value;
        private static readonly Action<CoopHitmarkerPresenter, float> ApplyKillRingScaleCallback =
            (target, value) => target._killRingScale = value;
        private static readonly Action<CoopHitmarkerPresenter, float> ApplyMicroKickAngleCallback =
            (target, value) => target._hitmarkerMicroKickDeg = value;

        [SerializeField] private ColorblindPaletteMode _paletteMode = ColorblindPaletteMode.Default;

        public CrosshairBloomDomain Bloom { get; } = new CrosshairBloomDomain();
        public FloatingSpToastBuffer ToastBuffer { get; } = new FloatingSpToastBuffer(FloatingSpToastBuffer.DefaultCapacity);

        public HitFeedbackTier ActiveTier { get; private set; }
        public ColorblindPaletteMode PaletteMode
        {
            get
            {
                EnsureInitialized();
                return _paletteMode;
            }
        }
        public int ActiveSpToastCount => ToastBuffer.ActiveCount;
        public float HitmarkerRemainingSeconds { get; private set; }
        public float HitmarkerDurationSeconds { get; private set; }
        public float HitmarkerScale { get; private set; } = 1f;
        public float HitmarkerAlpha => _hitmarkerAlpha;
        public float KillRingScale => _killRingScale;
        public float HitmarkerMicroKickDegrees => _hitmarkerMicroKickDeg;
        public bool ActiveHitWasHeadshot { get; private set; }
        public bool SuppressLegacyOnGuiCrosshair { get; set; }
        public bool HasActiveTweens =>
            _punchInTween.isAlive ||
            _settleTween.isAlive ||
            _alphaTween.isAlive ||
            _killRingTween.isAlive ||
            _microKickTween.isAlive;

        private Texture2D _solidTex;
        private GUIStyle _fallbackToastStyle;
        private GUIStyle _toastStyleHit;
        private GUIStyle _toastStyleKill;
        private GUIStyle _toastStyleHeavy;
        private bool _initialized;
        private float _hitmarkerAlpha;
        private float _killRingScale = 1f;
        private float _hitmarkerMicroKickDeg;
        private Tween _punchInTween;
        private Tween _settleTween;
        private Tween _alphaTween;
        private Tween _killRingTween;
        private Tween _microKickTween;

        private void Awake()
        {
            EnsureInitialized();
            EnsureTexture();
        }

        private void OnDisable()
        {
            StopActiveTweens();
        }

        private void OnDestroy()
        {
            StopActiveTweens();
            if (_solidTex != null)
            {
                if (Application.isPlaying)
                    Destroy(_solidTex);
                else
                    DestroyImmediate(_solidTex);
                _solidTex = null;
            }
        }

        public void SetColorblindMode(ColorblindPaletteMode mode)
        {
            ColorblindPaletteMode valid =
                (int)mode >= (int)ColorblindPaletteMode.Default && (int)mode <= (int)ColorblindPaletteMode.Tritanopia
                    ? mode
                    : ColorblindPaletteMode.Default;

            _paletteMode = valid;
            _initialized = true;
            PlayerPrefs.SetInt(ColorblindModePrefKey, (int)valid);
            PlayerPrefs.Save();
        }

        public ColorblindPaletteMode CycleColorblindMode()
        {
            EnsureInitialized();
            int next = ((int)_paletteMode + 1) % 4;
            ColorblindPaletteMode nextMode = (ColorblindPaletteMode)next;
            SetColorblindMode(nextMode);
            return nextMode;
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            if (PlayerPrefs.HasKey(ColorblindModePrefKey))
            {
                int saved = PlayerPrefs.GetInt(ColorblindModePrefKey, (int)_paletteMode);
                if (saved >= (int)ColorblindPaletteMode.Default && saved <= (int)ColorblindPaletteMode.Tritanopia)
                    _paletteMode = (ColorblindPaletteMode)saved;
            }
        }

        public void NotifyHit(HitFeedbackTier tier)
        {
            NotifyHit(tier, tier == HitFeedbackTier.CriticalHead);
        }

        public void NotifyHit(HitFeedbackTier tier, bool isHeadshot)
        {
            if (tier == HitFeedbackTier.None)
                return;

            StopActiveTweens();

            ActiveTier = tier;
            ActiveHitWasHeadshot = isHeadshot || tier == HitFeedbackTier.CriticalHead;
            _hitmarkerAlpha = 1f;
            _killRingScale = 1f;
            _hitmarkerMicroKickDeg = (tier == HitFeedbackTier.KillOrDismember && ActiveHitWasHeadshot) ? 18f : 0f;

            float punchInDur;
            float settleDur;
            float fadeDur;
            float peakScale;
            float settleScale;

            switch (tier)
            {
                case HitFeedbackTier.KillOrDismember:
                    peakScale = 1.65f;
                    settleScale = 1.15f;
                    punchInDur = 0.055f;
                    settleDur = 0.125f;
                    fadeDur = 0.090f;
                    break;
                case HitFeedbackTier.CriticalHead:
                    peakScale = 1.42f;
                    settleScale = 1.00f;
                    punchInDur = 0.045f;
                    settleDur = 0.085f;
                    fadeDur = 0.070f;
                    break;
                case HitFeedbackTier.ArmorDeflect:
                    peakScale = 1.22f;
                    settleScale = 1.00f;
                    punchInDur = 0.040f;
                    settleDur = 0.070f;
                    fadeDur = 0.060f;
                    break;
                default:
                    peakScale = 1.28f;
                    settleScale = 1.00f;
                    punchInDur = 0.035f;
                    settleDur = 0.060f;
                    fadeDur = 0.060f;
                    break;
            }

            float holdEnd = punchInDur + settleDur;
            HitmarkerDurationSeconds = holdEnd + fadeDur;
            HitmarkerRemainingSeconds = HitmarkerDurationSeconds;
            HitmarkerScale = 1.0f;

            if (Application.isPlaying)
            {
                _punchInTween = Tween.Custom(
                    this,
                    1.0f,
                    peakScale,
                    punchInDur,
                    ApplyScaleCallback,
                    Ease.OutBack);

                _settleTween = Tween.Custom(
                    this,
                    peakScale,
                    settleScale,
                    settleDur,
                    ApplyScaleCallback,
                    Ease.OutQuad,
                    startDelay: punchInDur);

                _alphaTween = Tween.Custom(
                    this,
                    1.0f,
                    0.0f,
                    fadeDur,
                    ApplyAlphaCallback,
                    Ease.Linear,
                    startDelay: holdEnd);

                if (tier == HitFeedbackTier.KillOrDismember)
                {
                    _killRingTween = Tween.Custom(
                        this,
                        1.0f,
                        1.65f,
                        holdEnd,
                        ApplyKillRingScaleCallback,
                        Ease.OutCubic);

                    if (ActiveHitWasHeadshot)
                    {
                        _microKickTween = Tween.Custom(
                            this,
                            18f,
                            0f,
                            0.140f,
                            ApplyMicroKickAngleCallback,
                            Ease.OutBack);
                    }
                }
            }
            else
            {
                HitmarkerScale = peakScale;
                if (tier == HitFeedbackTier.KillOrDismember)
                    _killRingScale = 1.65f;
            }
        }

        public void NotifySpAwarded(int spDelta, HitFeedbackTier tier)
        {
            if (spDelta == 0)
                return;

            ScoreEventKind inferredKind = spDelta < 0
                ? ScoreEventKind.Spend
                : (tier == HitFeedbackTier.CriticalHead
                    ? ScoreEventKind.HeadshotKill
                    : (tier == HitFeedbackTier.KillOrDismember ? ScoreEventKind.BodyKill : ScoreEventKind.BulletHit));

            NotifySpAwarded(spDelta, tier, inferredKind, isDoubleSignal: false);
        }

        public void NotifySpAwarded(int spDelta, HitFeedbackTier tier, ScoreEventKind eventKind, bool isDoubleSignal = false)
        {
            if (spDelta == 0)
                return;

            float duration = eventKind == ScoreEventKind.BulletHit ? 0.55f : 0.85f;
            ToastBuffer.Push(spDelta, tier, eventKind, isDoubleSignal, duration);
        }

        public void NotifyShotFired(float recoilPitch, float spreadDeg, bool isAiming)
        {
            Bloom.NotifyShot(recoilPitch, spreadDeg, isAiming);
        }

        public void TickFeedback(
            float dt,
            WeaponBallisticsSpec spec,
            bool isAiming,
            bool hasDeadEye,
            float adsAmount01,
            float horizontalSpeedMps,
            bool isSprinting,
            bool isGrounded)
        {
            if (!float.IsNaN(dt) && !float.IsInfinity(dt) && dt > 0f)
            {
                if (HitmarkerRemainingSeconds > 0f)
                {
                    HitmarkerRemainingSeconds = Mathf.Max(0f, HitmarkerRemainingSeconds - dt);
                    if (HitmarkerRemainingSeconds <= 0f)
                    {
                        StopActiveTweens();
                        ActiveTier = HitFeedbackTier.None;
                        ActiveHitWasHeadshot = false;
                        HitmarkerDurationSeconds = 0f;
                        HitmarkerScale = 1f;
                        _hitmarkerAlpha = 0f;
                        _killRingScale = 1f;
                        _hitmarkerMicroKickDeg = 0f;
                    }
                    else if (!HasActiveTweens && HitmarkerDurationSeconds > 0f)
                    {
                        float elapsed01 = 1f - (HitmarkerRemainingSeconds / HitmarkerDurationSeconds);
                        float startScale = GetInitialScaleForTier(ActiveTier);
                        float settleScale = ActiveTier == HitFeedbackTier.KillOrDismember ? 1.15f : 1.0f;
                        HitmarkerScale = Mathf.Lerp(startScale, settleScale, elapsed01);
                        _hitmarkerAlpha = elapsed01 < 0.65f ? 1f : Mathf.Clamp01((1f - elapsed01) / 0.35f);
                    }
                }

                ToastBuffer.Tick(dt);
            }

            bool hasActiveHitmarker = HitmarkerRemainingSeconds > 0f && ActiveTier != HitFeedbackTier.None;
            Bloom.Tick(
                dt,
                spec,
                isAiming,
                hasDeadEye,
                adsAmount01,
                horizontalSpeedMps,
                isSprinting,
                isGrounded,
                hasActiveHitmarker);
        }

        public Color GetActiveDisplayColor()
        {
            return GetDisplayColorForTier(ActiveTier);
        }

        public Color GetDisplayColorForTier(HitFeedbackTier tier)
        {
            EnsureInitialized();
            RgbaColor c = HitFeedbackTierResolver.GetTierColor(tier, _paletteMode);
            return new Color(c.R, c.G, c.B, c.A);
        }

        public void RenderOverlay(float screenW, float screenH, GUIStyle toastStyle)
        {
            EnsureInitialized();
            EnsureTexture();
            float cx = screenW * 0.5f;
            float cy = screenH * 0.5f;

            RenderCrosshair(cx, cy);
            RenderHitmarker(cx, cy);
            RenderFloatingSpToasts(cx, cy, toastStyle);

            GUI.color = Color.white;
        }

        public void ResetAllFeedback()
        {
            StopActiveTweens();
            ActiveTier = HitFeedbackTier.None;
            ActiveHitWasHeadshot = false;
            HitmarkerRemainingSeconds = 0f;
            HitmarkerDurationSeconds = 0f;
            HitmarkerScale = 1f;
            _hitmarkerAlpha = 0f;
            _killRingScale = 1f;
            _hitmarkerMicroKickDeg = 0f;
            Bloom.Reset();
            ToastBuffer.Clear();
        }

        private void StopActiveTweens()
        {
            if (_punchInTween.isAlive) _punchInTween.Stop();
            if (_settleTween.isAlive) _settleTween.Stop();
            if (_alphaTween.isAlive) _alphaTween.Stop();
            if (_killRingTween.isAlive) _killRingTween.Stop();
            if (_microKickTween.isAlive) _microKickTween.Stop();
        }

        public static string GetCachedSpToastLabel(int spDelta)
        {
            if (spDelta == 0)
                return "+0 SP";

            if (SpToastLabels.TryGetValue(spDelta, out string cached))
                return cached;

            string created = spDelta > 0 ? $"+{spDelta} SP" : $"-{-spDelta} SP";
            SpToastLabels[spDelta] = created;
            return created;
        }

        private static Dictionary<int, string> BuildSpToastLabelCache()
        {
            var cache = new Dictionary<int, string>(256);
            for (int delta = 5; delta <= 1000; delta += 5)
                cache[delta] = $"+{delta} SP";

            cache[230] = "+230 SP";
            cache[260] = "+260 SP";
            cache[1500] = "+1500 SP";
            cache[2000] = "+2000 SP";

            for (int spend = 250; spend <= 2500; spend += 250)
                cache[-spend] = $"-{spend} SP";

            return cache;
        }

        private void EnsureTexture()
        {
            if (_solidTex != null)
                return;

            _solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _solidTex.hideFlags = HideFlags.HideAndDontSave;
            _solidTex.SetPixel(0, 0, Color.white);
            _solidTex.Apply();
        }

        private static float GetInitialScaleForTier(HitFeedbackTier tier)
        {
            switch (tier)
            {
                case HitFeedbackTier.KillOrDismember: return 1.65f;
                case HitFeedbackTier.CriticalHead: return 1.42f;
                case HitFeedbackTier.ArmorDeflect: return 1.22f;
                case HitFeedbackTier.Body: return 1.28f;
                default: return 1.0f;
            }
        }

        private void RenderCrosshair(float cx, float cy)
        {
            if (SuppressLegacyOnGuiCrosshair)
                return;

            float alpha = Bloom.CrosshairAlpha;
            if (alpha <= 0.04f)
                return;

            float gap = Bloom.GapPixels;
            const float segLen = 7f;
            const float segThick = 2f;

            GUI.color = new Color(0.92f, 0.96f, 1.0f, alpha);
            GUI.DrawTexture(new Rect(cx - gap - segLen, cy - segThick * 0.5f, segLen, segThick), _solidTex);
            GUI.DrawTexture(new Rect(cx + gap, cy - segThick * 0.5f, segLen, segThick), _solidTex);
            GUI.DrawTexture(new Rect(cx - segThick * 0.5f, cy - gap - segLen, segThick, segLen), _solidTex);
            GUI.DrawTexture(new Rect(cx - segThick * 0.5f, cy + gap, segThick, segLen), _solidTex);
        }

        private void RenderHitmarker(float cx, float cy)
        {
            if (HitmarkerRemainingSeconds <= 0f || ActiveTier == HitFeedbackTier.None)
                return;

            HitmarkerShapeKind shape = HitFeedbackTierResolver.GetShape(ActiveTier);
            if (shape == HitmarkerShapeKind.None)
                return;

            Color c = GetActiveDisplayColor();
            float fade = Mathf.Clamp01(_hitmarkerAlpha);
            if (fade <= 0.001f)
                return;
            c.a *= fade;
            GUI.color = c;

            float s = HitmarkerScale;
            Vector2 pivot = new Vector2(cx, cy);
            Matrix4x4 prevMatrix = GUI.matrix;

            switch (shape)
            {
                case HitmarkerShapeKind.Plus:
                    // S032A Body Hit: Crisp 45-deg White X
                    GUIUtility.RotateAroundPivot(45f, pivot);
                    DrawFourTicks(cx, cy, 4.5f * s, 7.5f * s, 2.2f);
                    GUI.matrix = prevMatrix;
                    break;

                case HitmarkerShapeKind.Chevron:
                    // S032A Armor Hit: Shield-accented X (distinct chevrons + inner diagonal ticks)
                    DrawChevrons(cx, cy, 7.5f * s, 7.0f * s, 2.2f);
                    GUIUtility.RotateAroundPivot(45f, pivot);
                    DrawFourTicks(cx, cy, 3.5f * s, 4.5f * s, 1.8f);
                    GUI.matrix = prevMatrix;
                    break;

                case HitmarkerShapeKind.CrossX:
                    // S032A Headshot (Non-Kill): Sharp Gold X + 45-deg accent ticks + cardinal notches
                    GUIUtility.RotateAroundPivot(45f, pivot);
                    DrawFourTicks(cx, cy, 5.0f * s, 9.5f * s, 2.6f);
                    DrawFourTicks(cx, cy, 15.5f * s, 3.5f * s, 1.8f);
                    GUI.matrix = prevMatrix;
                    DrawFourTicks(cx, cy, 12.0f * s, 3.0f * s, 1.5f);
                    break;

                case HitmarkerShapeKind.BoldCrossX:
                    // S032A Kill Confirm: Double-X expanding ring + optional headshot micro-kick
                    GUIUtility.RotateAroundPivot(45f + _hitmarkerMicroKickDeg, pivot);
                    DrawFourTicks(cx, cy, 5.5f * s, 10.5f * s, 3.2f);
                    float ringScale = _killRingScale;
                    Color outerColor = c;
                    outerColor.a *= 0.85f;
                    GUI.color = outerColor;
                    DrawFourTicks(cx, cy, 14.5f * ringScale, 7.5f * ringScale, 2.4f);
                    GUI.matrix = prevMatrix;
                    break;
            }
        }

        private void DrawFourTicks(float cx, float cy, float gap, float len, float thick)
        {
            GUI.DrawTexture(new Rect(cx - gap - len, cy - thick * 0.5f, len, thick), _solidTex);
            GUI.DrawTexture(new Rect(cx + gap, cy - thick * 0.5f, len, thick), _solidTex);
            GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy - gap - len, thick, len), _solidTex);
            GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy + gap, thick, len), _solidTex);
        }

        private void DrawChevrons(float cx, float cy, float offsetX, float armLen, float thick)
        {
            Matrix4x4 prev = GUI.matrix;

            // Left chevron "<"
            Vector2 leftPivot = new Vector2(cx - offsetX, cy);
            GUIUtility.RotateAroundPivot(-40f, leftPivot);
            GUI.DrawTexture(new Rect(leftPivot.x, leftPivot.y - thick * 0.5f, armLen, thick), _solidTex);
            GUI.matrix = prev;

            GUIUtility.RotateAroundPivot(40f, leftPivot);
            GUI.DrawTexture(new Rect(leftPivot.x, leftPivot.y - thick * 0.5f, armLen, thick), _solidTex);
            GUI.matrix = prev;

            // Right chevron ">"
            Vector2 rightPivot = new Vector2(cx + offsetX, cy);
            GUIUtility.RotateAroundPivot(40f, rightPivot);
            GUI.DrawTexture(new Rect(rightPivot.x - armLen, rightPivot.y - thick * 0.5f, armLen, thick), _solidTex);
            GUI.matrix = prev;

            GUIUtility.RotateAroundPivot(-40f, rightPivot);
            GUI.DrawTexture(new Rect(rightPivot.x - armLen, rightPivot.y - thick * 0.5f, armLen, thick), _solidTex);
            GUI.matrix = prev;
        }

        private void EnsureToastStyles(GUIStyle baseStyle)
        {
            if (_toastStyleHit != null)
                return;

            GUIStyle template = baseStyle != null ? baseStyle : (_fallbackToastStyle ?? GUI.skin.label);
            _toastStyleHit = new GUIStyle(template)
            {
                fontSize = 14,
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };
            _toastStyleKill = new GUIStyle(template)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            _toastStyleHeavy = new GUIStyle(template)
            {
                fontSize = 20,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
        }

        private void RenderFloatingSpToasts(float cx, float cy, GUIStyle toastStyle)
        {
            if (ToastBuffer.ActiveCount == 0)
                return;

            if (toastStyle == null && _fallbackToastStyle == null)
            {
                _fallbackToastStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white }
                };
            }
            EnsureToastStyles(toastStyle);

            Matrix4x4 prevMatrix = GUI.matrix;
            int cap = ToastBuffer.Capacity;
            for (int i = 0; i < cap; i++)
            {
                FloatingSpToastEntry entry = ToastBuffer.GetEntry(i);
                if (!entry.Active)
                    continue;

                float u = Mathf.Clamp01(entry.AgeSeconds / Mathf.Max(0.01f, entry.DurationSeconds));
                float alpha = u < 0.60f ? 1f : Mathf.Clamp01((1f - u) / 0.40f);
                float driftDir = entry.EventKind == ScoreEventKind.Spend ? 1f : -1f;
                float yOffset = driftDir * (28f + u * 38f);
                float xDrift = entry.EventKind == ScoreEventKind.BulletHit ? u * 10f : 0f;
                float x = cx + entry.HorizontalJitterPx + xDrift - 70f;
                float y = cy + yOffset - 14f;

                GUIStyle activeStyle;
                Color labelColor;
                float popScale = 1f;
                bool drawShadow = false;

                switch (entry.EventKind)
                {
                    case ScoreEventKind.HeadshotKill:
                        activeStyle = _toastStyleHeavy;
                        labelColor = new Color(1.00f, 0.94f, 0.44f, 1f);
                        popScale = u < 0.18f ? Mathf.Lerp(1.40f, 1.0f, u / 0.18f) : 1.0f;
                        drawShadow = true;
                        break;
                    case ScoreEventKind.MeleeKill:
                        activeStyle = _toastStyleHeavy;
                        labelColor = new Color(1.00f, 0.36f, 0.20f, 1f);
                        popScale = u < 0.18f ? Mathf.Lerp(1.35f, 1.0f, u / 0.18f) : 1.0f;
                        drawShadow = true;
                        break;
                    case ScoreEventKind.ObjectiveBonus:
                        activeStyle = _toastStyleHeavy;
                        labelColor = new Color(0.22f, 0.88f, 1.00f, 1f);
                        popScale = u < 0.18f ? Mathf.Lerp(1.30f, 1.0f, u / 0.18f) : 1.0f;
                        drawShadow = true;
                        break;
                    case ScoreEventKind.BodyKill:
                        activeStyle = _toastStyleKill;
                        labelColor = entry.IsDoubleSignal ? new Color(1.00f, 0.88f, 0.26f, 1f) : new Color(1.00f, 0.82f, 0.24f, 1f);
                        popScale = u < 0.18f ? Mathf.Lerp(1.25f, 1.0f, u / 0.18f) : 1.0f;
                        break;
                    case ScoreEventKind.Spend:
                        activeStyle = _toastStyleKill;
                        labelColor = new Color(0.96f, 0.34f, 0.34f, 1f);
                        break;
                    default:
                        activeStyle = _toastStyleHit;
                        labelColor = entry.IsDoubleSignal ? new Color(1.00f, 0.90f, 0.48f, 1f) : new Color(0.92f, 0.94f, 0.97f, 1f);
                        break;
                }

                string label = GetCachedSpToastLabel(entry.SpDelta);
                Rect rect = new Rect(x, y, 140f, 28f);
                if (!Mathf.Approximately(popScale, 1f))
                {
                    Vector2 pivot = new Vector2(rect.x + rect.width * 0.5f, rect.y + rect.height * 0.5f);
                    GUIUtility.ScaleAroundPivot(new Vector2(popScale, popScale), pivot);
                }

                if (drawShadow)
                {
                    GUI.color = new Color(0f, 0f, 0f, alpha * 0.80f);
                    GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), label, activeStyle);
                }

                labelColor.a *= alpha;
                GUI.color = labelColor;
                GUI.Label(rect, label, activeStyle);
                GUI.matrix = prevMatrix;
            }
        }
    }
}
