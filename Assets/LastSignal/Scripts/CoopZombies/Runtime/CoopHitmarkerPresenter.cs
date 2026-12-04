using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC combat feedback presenter: dynamic crosshair bloom, 4-tier geometric hitmarkers,
    /// colorblind palette overrides, and pooled floating +SP delta toasts (S010).
    /// </summary>
    public sealed class CoopHitmarkerPresenter : MonoBehaviour
    {
        public const string ColorblindModePrefKey = "LastSignal.HitmarkerColorblindMode";

        private static readonly Dictionary<int, string> SpToastLabels = BuildSpToastLabelCache();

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

        private Texture2D _solidTex;
        private GUIStyle _fallbackToastStyle;
        private bool _initialized;

        private void Awake()
        {
            EnsureInitialized();
            EnsureTexture();
        }

        private void OnDestroy()
        {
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
            if (tier == HitFeedbackTier.None)
                return;

            ActiveTier = tier;
            HitmarkerDurationSeconds = HitFeedbackTierResolver.GetDurationSeconds(tier);
            HitmarkerRemainingSeconds = HitmarkerDurationSeconds;
            HitmarkerScale = GetInitialScaleForTier(tier);
        }

        public void NotifySpAwarded(int spDelta, HitFeedbackTier tier)
        {
            if (spDelta <= 0)
                return;

            ToastBuffer.Push(spDelta, tier);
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
                        ActiveTier = HitFeedbackTier.None;
                        HitmarkerDurationSeconds = 0f;
                        HitmarkerScale = 1f;
                    }
                    else if (HitmarkerDurationSeconds > 0f)
                    {
                        float elapsed01 = 1f - (HitmarkerRemainingSeconds / HitmarkerDurationSeconds);
                        float startScale = GetInitialScaleForTier(ActiveTier);
                        HitmarkerScale = Mathf.Lerp(startScale, 1.0f, elapsed01);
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
            ActiveTier = HitFeedbackTier.None;
            HitmarkerRemainingSeconds = 0f;
            HitmarkerDurationSeconds = 0f;
            HitmarkerScale = 1f;
            Bloom.Reset();
            ToastBuffer.Clear();
        }

        public static string GetCachedSpToastLabel(int spDelta)
        {
            if (spDelta <= 0)
                return "+0 SP";

            if (SpToastLabels.TryGetValue(spDelta, out string cached))
                return cached;

            string created = $"+{spDelta} SP";
            SpToastLabels[spDelta] = created;
            return created;
        }

        private static Dictionary<int, string> BuildSpToastLabelCache()
        {
            var cache = new Dictionary<int, string>(256);
            for (int delta = 5; delta <= 1000; delta += 5)
                cache[delta] = $"+{delta} SP";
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
                case HitFeedbackTier.KillOrDismember: return 1.38f;
                case HitFeedbackTier.CriticalHead: return 1.26f;
                case HitFeedbackTier.ArmorDeflect: return 1.18f;
                case HitFeedbackTier.Body: return 1.15f;
                default: return 1.0f;
            }
        }

        private void RenderCrosshair(float cx, float cy)
        {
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
            float tailWindow = Mathf.Max(0.01f, HitmarkerDurationSeconds * 0.45f);
            float fade = Mathf.Clamp01(HitmarkerRemainingSeconds / tailWindow);
            c.a *= fade;
            GUI.color = c;

            float s = HitmarkerScale;
            Vector2 pivot = new Vector2(cx, cy);
            Matrix4x4 prevMatrix = GUI.matrix;

            switch (shape)
            {
                case HitmarkerShapeKind.Plus:
                    DrawFourTicks(cx, cy, 4.5f * s, 6.5f * s, 2.0f);
                    break;

                case HitmarkerShapeKind.Chevron:
                    DrawChevrons(cx, cy, 7.5f * s, 7.0f * s, 2.2f);
                    break;

                case HitmarkerShapeKind.CrossX:
                    GUIUtility.RotateAroundPivot(45f, pivot);
                    DrawFourTicks(cx, cy, 5.0f * s, 8.5f * s, 2.5f);
                    GUI.matrix = prevMatrix;
                    break;

                case HitmarkerShapeKind.BoldCrossX:
                    GUIUtility.RotateAroundPivot(45f, pivot);
                    DrawFourTicks(cx, cy, 5.5f * s, 10.5f * s, 3.2f);
                    DrawFourTicks(cx, cy, 18.0f * s, 4.5f * s, 2.2f);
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

        private void RenderFloatingSpToasts(float cx, float cy, GUIStyle toastStyle)
        {
            if (ToastBuffer.ActiveCount == 0)
                return;

            GUIStyle style = toastStyle;
            if (style == null)
            {
                if (_fallbackToastStyle == null)
                {
                    _fallbackToastStyle = new GUIStyle(GUI.skin.label)
                    {
                        fontSize = 15,
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = Color.white }
                    };
                }
                style = _fallbackToastStyle;
            }

            int cap = ToastBuffer.Capacity;
            for (int i = 0; i < cap; i++)
            {
                FloatingSpToastEntry entry = ToastBuffer.GetEntry(i);
                if (!entry.Active)
                    continue;

                float u = Mathf.Clamp01(entry.AgeSeconds / Mathf.Max(0.01f, entry.DurationSeconds));
                float alpha = u < 0.60f ? 1f : Mathf.Clamp01((1f - u) / 0.40f);
                float yOffset = -30f - (u * 36f);
                float x = cx + entry.HorizontalJitterPx - 70f;
                float y = cy + yOffset - 12f;

                Color labelColor;
                if (entry.Tier == HitFeedbackTier.KillOrDismember || entry.Tier == HitFeedbackTier.CriticalHead)
                {
                    labelColor = GetDisplayColorForTier(entry.Tier);
                }
                else
                {
                    labelColor = new Color(0.98f, 0.84f, 0.24f, 1f);
                }

                labelColor.a *= alpha;
                GUI.color = labelColor;
                GUI.Label(new Rect(x, y, 140f, 24f), GetCachedSpToastLabel(entry.SpDelta), style);
            }
        }
    }
}
