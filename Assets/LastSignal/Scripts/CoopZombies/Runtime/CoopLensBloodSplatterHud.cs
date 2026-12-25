using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Photorealistic, zero-GC close-proximity camera-lens blood splatter &amp; viscous rivulet overlay.
    /// Completely independent of low-HP/player damage red screen vignettes:
    /// - 20 pre-allocated outer-perimeter slots across 4 high-detail liquid-blood-on-glass archetypes
    ///   (crisp meniscus edges, dark arterial maroon core, translucent ruby trails, wet glass specular catchlights)
    /// - Keeps the central crosshair aim zone [0.34..0.66] x [0.34..0.66] completely clear
    /// - Snaps into place on impact, runs down the lens with realistic rivulet stretch &amp; coagulation, and fades cleanly
    /// - Respects Reduced Gore accessibility toggle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopLensBloodSplatterHud : MonoBehaviour
    {
        public const int DropletPoolCapacity = 20;
        public const float SlideDistancePixels = 0.0f;

        private static readonly int LensGlintDirId = Shader.PropertyToID("_LensGlintDir");

        private enum BloodGlassArchetype : byte
        {
            ArterialBurst = 0,
            ViscousRivulet = 1,
            FineDropletSpray = 2,
            ObliqueCastOff = 3
        }

        private struct DropletSlot
        {
            public RectTransform Rect;
            public Image Image;
            public BloodGlassArchetype Archetype;
            public Vector2 BaseAnchor;
            public Vector2 BaseSize;
            public Vector3 BaseScale;
            public float BaseRotationDeg;
            public float OpticalDefocus;
            public float PeakAlpha;
            public float ElapsedSec;
            public float HoldSec;
            public float FadeSec;
            public bool Active;
        }

        // Outermost peripheral bezel & extreme corner anchors (x <= 0.04 or x >= 0.96) so misty spray frames the edges cleanly.
        private static readonly Vector2[] OuterAnchors =
        {
            new Vector2(0.01f, 0.90f),
            new Vector2(0.99f, 0.88f),
            new Vector2(0.01f, 0.14f),
            new Vector2(0.99f, 0.16f),
            new Vector2(0.02f, 0.72f),
            new Vector2(0.98f, 0.68f),
            new Vector2(0.02f, 0.34f),
            new Vector2(0.98f, 0.32f),
            new Vector2(0.03f, 0.95f),
            new Vector2(0.97f, 0.94f),
            new Vector2(0.03f, 0.06f),
            new Vector2(0.97f, 0.07f),
            new Vector2(0.00f, 0.52f),
            new Vector2(1.00f, 0.50f),
            new Vector2(0.04f, 0.82f),
            new Vector2(0.96f, 0.80f),
            new Vector2(0.04f, 0.22f),
            new Vector2(0.96f, 0.20f),
            new Vector2(0.03f, 0.44f),
            new Vector2(0.97f, 0.42f)
        };

        public static CoopLensBloodSplatterHud ActiveInstance { get; private set; }

        private readonly DropletSlot[] _slots = new DropletSlot[DropletPoolCapacity];
        private RectTransform _hudCanvasRoot;
        private RectTransform _overlayRoot;
        private Material _lensBloodMat;
        private Camera _cachedCamera;
        private bool _usesBlackOpsShader;
        private float _lastCamYawDeg;
        private float _lastCamPitchDeg;
        private Vector3 _lastCamPos;
        private bool _hasLastCamSample;
        private float _inertiaX;
        private float _inertiaY;

        private Texture2D _burstTex;
        private Sprite _burstSprite;
        private Texture2D _rivuletTex;
        private Sprite _rivuletSprite;
        private Texture2D _sprayTex;
        private Sprite _spraySprite;
        private Texture2D _castOffTex;
        private Sprite _castOffSprite;

        private bool _uiBuilt;
        private int _nextSlotIndex;
        private int _lastLateUpdateFrame = -1;

        public RectTransform OverlayRoot => _overlayRoot;
        public int ActiveDropletCount { get; private set; }
        public int TriggerCount { get; private set; }
        public float CurrentPeripheralRimAlpha => 0f;

        private void Awake()
        {
            if (ActiveInstance == null)
                ActiveInstance = this;
        }

        private void OnEnable()
        {
            if (ActiveInstance == null)
                ActiveInstance = this;
            CoopGoreSettings.ReducedGoreChanged += HandleReducedGoreChanged;
        }

        private void OnDisable()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ClearAll();
            if (ReferenceEquals(ActiveInstance, this))
                ActiveInstance = null;
        }

        private void OnDestroy()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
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

            TickSplatter(Time.deltaTime);
        }

        public void Configure(RectTransform hudCanvasRoot)
        {
            if (hudCanvasRoot != null)
                _hudCanvasRoot = hudCanvasRoot;

            EnsureUiBuilt();
            if (_overlayRoot != null)
                _overlayRoot.SetAsFirstSibling();
        }

        /// <summary>
        /// Kept for API compatibility; camera-lens zombie blood splatter intentionally does NOT
        /// subscribe to player damage events so it never conflates with low-HP red screen vignettes.
        /// </summary>
        public void BindDamageFeedbackBridge(CoopPlayerDamageFeedbackBridge bridge)
        {
        }

        public PointBlankLensBloodPlan TriggerForDistance(float distanceMeters)
        {
            PointBlankLensBloodPlan plan = GoreAudioVfxDomain.EvaluatePointBlankLensBlood(
                distanceMeters,
                CoopGoreSettings.ReducedGoreEnabled);
            if (plan.DropletCount > 0)
            {
                TriggerSplatter(
                    plan.DropletCount,
                    plan.Intensity,
                    VisceralBloodPersistenceDomain.DefaultLensHoldSec,
                    VisceralBloodPersistenceDomain.DefaultLensFadeSec,
                    VisceralBloodPersistenceDomain.BaseLensDripSpeedPxPerSec,
                    0f);
            }
            return plan;
        }

        public LensBloodSplatterPlan TriggerVisceralEvent(
            BloodSplatterEventKind kind,
            float distanceMeters,
            float horizontalBias = 0f)
        {
            LensBloodSplatterPlan plan = VisceralBloodPersistenceDomain.EvaluateLensSplatter(
                kind,
                distanceMeters,
                CoopGoreSettings.ReducedGoreEnabled);
            if (plan.DropletCount > 0)
            {
                TriggerSplatter(
                    plan.DropletCount,
                    plan.Intensity,
                    plan.HoldDurationSec,
                    plan.FadeDurationSec,
                    plan.DripSpeedPxPerSec,
                    horizontalBias);
            }
            return plan;
        }

        public void TriggerSplatter(int dropletCount, float intensity)
        {
            TriggerSplatter(
                dropletCount,
                intensity,
                VisceralBloodPersistenceDomain.DefaultLensHoldSec,
                VisceralBloodPersistenceDomain.DefaultLensFadeSec,
                VisceralBloodPersistenceDomain.BaseLensDripSpeedPxPerSec,
                0f);
        }

        public void TriggerSplatter(
            int dropletCount,
            float intensity,
            float holdDurationSec,
            float fadeDurationSec,
            float dripSpeedPxPerSec,
            float horizontalBias = 0f)
        {
            if (CoopGoreSettings.ReducedGoreEnabled || dropletCount <= 0 || intensity <= 0.001f)
                return;

            EnsureUiBuilt();
            if (_cachedCamera == null || !_cachedCamera.isActiveAndEnabled)
                _cachedCamera = Camera.main;
            if (!_hasLastCamSample && _cachedCamera != null)
            {
                Vector3 initEuler = _cachedCamera.transform.eulerAngles;
                _lastCamYawDeg = initEuler.y;
                _lastCamPitchDeg = initEuler.x;
                _lastCamPos = _cachedCamera.transform.position;
                _hasLastCamSample = true;
            }

            int count = dropletCount > DropletPoolCapacity ? DropletPoolCapacity : dropletCount;
            float clampedIntensity = Mathf.Clamp01(intensity);
            float safeHold = VisceralBloodPersistenceDomain.SanitizeNonNegative(holdDurationSec);
            float safeFade = VisceralBloodPersistenceDomain.SanitizeNonNegative(fadeDurationSec);

            bool hasBias = !float.IsNaN(horizontalBias) && !float.IsInfinity(horizontalBias) && Mathf.Abs(horizontalBias) > 0.15f;
            float biasSign = hasBias ? Mathf.Sign(horizontalBias) : 0f;
            int biasedBudget = hasBias ? Mathf.CeilToInt(count * 0.70f) : 0;

            for (int i = 0; i < count; i++)
            {
                bool requireMatchingSide = i < biasedBudget;
                int idx = AcquireNextSlotIndex(requireMatchingSide, biasSign);

                ref DropletSlot slot = ref _slots[idx];
                if (!slot.Active)
                    ActiveDropletCount++;

                slot.Active = true;
                slot.ElapsedSec = 0f;
                slot.HoldSec = safeHold;
                slot.FadeSec = safeFade > 0.01f ? safeFade : 0.25f;
                slot.PeakAlpha = Mathf.Clamp(0.36f * clampedIntensity, 0.18f, 0.38f);

                float snap = VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(0f);
                if (slot.Rect != null)
                {
                    slot.Rect.anchoredPosition = Vector2.zero;
                    slot.Rect.localScale = new Vector3(slot.BaseScale.x * snap, slot.BaseScale.y * snap, 1f);
                }

                if (slot.Image != null)
                {
                    slot.Image.color = _usesBlackOpsShader
                        ? new Color(0f, 0.55f, slot.OpticalDefocus, slot.PeakAlpha)
                        : new Color(0.86f, 0.80f, 0.80f, slot.PeakAlpha);
                    slot.Image.enabled = true;
                }
            }

            TriggerCount++;
        }

        public void TickSplatter(float dt)
        {
            if (!_uiBuilt || ActiveDropletCount <= 0)
                return;

            float safeDt = VisceralBloodPersistenceDomain.ClampDt(dt);
            if (safeDt <= 0f)
                return;

            float yawDeg = 0f;
            float pitchDeg = 0f;
            float yawDeltaDeg = 0f;
            float pitchDeltaDeg = 0f;
            float angularSpeed = 0f;
            float moveSpeed = 0f;

            if (_cachedCamera != null)
            {
                Transform camTf = _cachedCamera.transform;
                Vector3 euler = camTf.eulerAngles;
                Vector3 camPos = camTf.position;
                yawDeg = euler.y;
                pitchDeg = euler.x;

                if (_hasLastCamSample)
                {
                    yawDeltaDeg = Mathf.DeltaAngle(_lastCamYawDeg, yawDeg);
                    pitchDeltaDeg = Mathf.DeltaAngle(_lastCamPitchDeg, pitchDeg);
                    angularSpeed = (Mathf.Abs(yawDeltaDeg) + Mathf.Abs(pitchDeltaDeg)) / safeDt;
                    moveSpeed = (camPos - _lastCamPos).magnitude / safeDt;
                }

                _lastCamYawDeg = yawDeg;
                _lastCamPitchDeg = pitchDeg;
                _lastCamPos = camPos;
                _hasLastCamSample = true;
            }

            if (_overlayRoot != null)
            {
                _inertiaX = 0f;
                _inertiaY = 0f;
                _overlayRoot.anchoredPosition = Vector2.zero;
            }

            if (_usesBlackOpsShader && _lensBloodMat != null)
            {
                LensGlintVector glint = VisceralBloodPersistenceDomain.ComputeCameraGlintDirection(yawDeg, pitchDeg);
                _lensBloodMat.SetVector(LensGlintDirId, new Vector4(glint.X, glint.Y, glint.Z, 0f));
            }

            float moveDissolveMult = VisceralBloodPersistenceDomain.EvaluateMovementDissipationMultiplier(angularSpeed, moveSpeed);

            for (int i = 0; i < DropletPoolCapacity; i++)
            {
                ref DropletSlot slot = ref _slots[i];
                if (!slot.Active)
                    continue;

                float dtScale = slot.ElapsedSec >= slot.HoldSec * 0.5f ? moveDissolveMult : 1.0f;
                slot.ElapsedSec += safeDt * dtScale;
                float alpha01 = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(
                    slot.ElapsedSec,
                    slot.HoldSec,
                    slot.FadeSec);

                if (alpha01 <= 0.0001f)
                {
                    slot.Active = false;
                    slot.ElapsedSec = 0f;
                    if (slot.Image != null)
                        slot.Image.enabled = false;
                    if (slot.Rect != null)
                    {
                        slot.Rect.anchoredPosition = Vector2.zero;
                        slot.Rect.localScale = slot.BaseScale;
                    }
                    ActiveDropletCount = Mathf.Max(0, ActiveDropletCount - 1);
                    continue;
                }

                float snapScale = VisceralBloodPersistenceDomain.EvaluateImpactSnapScale(slot.ElapsedSec);

                if (slot.Rect != null)
                {
                    // Droplets stay locked to their bezel anchors; visor inertia rides softly on _overlayRoot.
                    slot.Rect.anchoredPosition = Vector2.zero;
                    slot.Rect.localScale = new Vector3(
                        slot.BaseScale.x * snapScale,
                        slot.BaseScale.y * snapScale,
                        1.0f);
                }

                if (slot.Image != null)
                {
                    if (_usesBlackOpsShader)
                    {
                        float dryDissolve01 = VisceralBloodPersistenceDomain.EvaluateBlackOpsDryDissolve01(
                            slot.ElapsedSec,
                            slot.HoldSec,
                            slot.FadeSec);
                        float wetGlint01 = Mathf.Lerp(0.55f, 0.10f, dryDissolve01);
                        slot.Image.color = new Color(dryDissolve01, wetGlint01, slot.OpticalDefocus, slot.PeakAlpha * alpha01);
                    }
                    else
                    {
                        slot.Image.color = new Color(0.86f, 0.80f, 0.80f, slot.PeakAlpha * alpha01);
                    }
                }
            }

            if (ActiveDropletCount == 0)
            {
                _inertiaX = 0f;
                _inertiaY = 0f;
                _hasLastCamSample = false;
                if (_overlayRoot != null)
                    _overlayRoot.anchoredPosition = Vector2.zero;
            }
        }

        public void StepForTesting(float dt)
        {
            _lastLateUpdateFrame = Time.frameCount;
            TickSplatter(dt);
        }

        public void ClearAll()
        {
            _inertiaX = 0f;
            _inertiaY = 0f;
            _hasLastCamSample = false;
            if (_overlayRoot != null)
                _overlayRoot.anchoredPosition = Vector2.zero;

            if (!_uiBuilt)
            {
                ActiveDropletCount = 0;
                return;
            }

            for (int i = 0; i < DropletPoolCapacity; i++)
            {
                _slots[i].Active = false;
                _slots[i].ElapsedSec = 0f;
                if (_slots[i].Rect != null)
                {
                    _slots[i].Rect.anchoredPosition = Vector2.zero;
                    _slots[i].Rect.localScale = _slots[i].BaseScale;
                }
                if (_slots[i].Image != null)
                    _slots[i].Image.enabled = false;
            }
            ActiveDropletCount = 0;
        }

        public Image GetDropletImage(int index)
        {
            return (uint)index < DropletPoolCapacity ? _slots[index].Image : null;
        }

        public RectTransform GetDropletRect(int index)
        {
            return (uint)index < DropletPoolCapacity ? _slots[index].Rect : null;
        }

        private int AcquireNextSlotIndex(bool requireMatchingSide, float biasSign)
        {
            if (requireMatchingSide)
            {
                for (int step = 0; step < DropletPoolCapacity; step++)
                {
                    int candidate = (_nextSlotIndex + step) % DropletPoolCapacity;
                    float sideOffset = _slots[candidate].BaseAnchor.x - 0.5f;
                    if (sideOffset * biasSign >= -0.05f)
                    {
                        _nextSlotIndex = (candidate + 1) % DropletPoolCapacity;
                        return candidate;
                    }
                }
            }

            int idx = _nextSlotIndex;
            _nextSlotIndex = (_nextSlotIndex + 1) % DropletPoolCapacity;
            return idx;
        }

        private void HandleReducedGoreChanged(bool reduced)
        {
            if (reduced)
                ClearAll();
        }

        private void EnsureUiBuilt()
        {
            if (_uiBuilt && _overlayRoot != null)
                return;

            Transform parent = _hudCanvasRoot != null ? (Transform)_hudCanvasRoot : transform;

            EnsureProceduralSpritesBuilt();

            if (_lensBloodMat == null)
            {
                _lensBloodMat = CoopBloodAssetLibrary.CreateBlackOpsLensBloodMaterial("LastSignal_BlackOpsLensBloodMat");
                _usesBlackOpsShader = _lensBloodMat != null;
            }

            var rootGo = new GameObject("LensBloodSplatterRoot", typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            _overlayRoot = rootGo.GetComponent<RectTransform>();
            _overlayRoot.SetAsFirstSibling();
            _overlayRoot.anchorMin = Vector2.zero;
            _overlayRoot.anchorMax = Vector2.one;
            _overlayRoot.offsetMin = Vector2.zero;
            _overlayRoot.offsetMax = Vector2.zero;

            for (int i = 0; i < DropletPoolCapacity; i++)
            {
                Vector2 anchor = OuterAnchors[i];
                BloodGlassArchetype archetype = (BloodGlassArchetype)(i % 4);
                // Use feathery fine-mist bokeh spray across all peripheral slots (zero solid windshield blobs).
                Sprite chosenSprite = _spraySprite != null ? _spraySprite : _burstSprite;
                float sideSize = 260f + (i & 3) * 52f;
                Vector2 dropSize = new Vector2(sideSize, sideSize * (0.94f + (i & 1) * 0.14f));
                Vector2 pivot = new Vector2(0.5f, 0.5f);
                float opticalDefocus = 0.85f + (i & 1) * 0.15f;
                float rotDeg = (i * 47f) % 360f;

                var go = new GameObject($"LensDroplet_{i}", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(_overlayRoot, false);

                Vector3 baseScale = new Vector3((i & 1) == 0 ? 1f : -1f, 1f, 1f);

                RectTransform rt = go.GetComponent<RectTransform>();
                rt.anchorMin = anchor;
                rt.anchorMax = anchor;
                rt.pivot = pivot;
                rt.sizeDelta = dropSize;
                rt.anchoredPosition = Vector2.zero;
                rt.localScale = baseScale;
                rt.localRotation = Quaternion.Euler(0f, 0f, rotDeg);

                Image img = go.GetComponent<Image>();
                img.sprite = chosenSprite;
                if (_lensBloodMat != null)
                    img.material = _lensBloodMat;
                img.raycastTarget = false;
                img.enabled = false;
                img.color = Color.clear;

                _slots[i] = new DropletSlot
                {
                    Rect = rt,
                    Image = img,
                    Archetype = archetype,
                    BaseAnchor = anchor,
                    BaseSize = dropSize,
                    BaseScale = baseScale,
                    BaseRotationDeg = rotDeg,
                    OpticalDefocus = opticalDefocus
                };
            }

            _uiBuilt = true;
        }

        private void EnsureProceduralSpritesBuilt()
        {
            Texture2D lensAtlas = CoopBloodAssetLibrary.GetLensAtlas2x2();
            if (lensAtlas != null)
            {
                float halfW = lensAtlas.width * 0.5f;
                float halfH = lensAtlas.height * 0.5f;

                if (_burstSprite == null)
                {
                    _burstSprite = Sprite.Create(lensAtlas, new Rect(0f, halfH, halfW, halfH), new Vector2(0.5f, 0.5f));
                    _burstSprite.hideFlags = HideFlags.HideAndDontSave;
                }
                if (_rivuletSprite == null)
                {
                    _rivuletSprite = Sprite.Create(lensAtlas, new Rect(halfW, halfH, halfW, halfH), new Vector2(0.5f, 0.72f));
                    _rivuletSprite.hideFlags = HideFlags.HideAndDontSave;
                }
                if (_spraySprite == null)
                {
                    _spraySprite = Sprite.Create(lensAtlas, new Rect(0f, 0f, halfW, halfH), new Vector2(0.5f, 0.5f));
                    _spraySprite.hideFlags = HideFlags.HideAndDontSave;
                }
                if (_castOffSprite == null)
                {
                    _castOffSprite = Sprite.Create(lensAtlas, new Rect(halfW, 0f, halfW, halfH), new Vector2(0.5f, 0.5f));
                    _castOffSprite.hideFlags = HideFlags.HideAndDontSave;
                }
                return;
            }

            if (_burstSprite == null)
            {
                _burstTex = BuildArterialBurstTexture(256);
                _burstSprite = Sprite.Create(_burstTex, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f));
                _burstSprite.hideFlags = HideFlags.HideAndDontSave;
            }

            if (_rivuletSprite == null)
            {
                _rivuletTex = BuildViscousRivuletTexture(192, 384);
                _rivuletSprite = Sprite.Create(_rivuletTex, new Rect(0f, 0f, 192f, 384f), new Vector2(0.5f, 0.72f));
                _rivuletSprite.hideFlags = HideFlags.HideAndDontSave;
            }

            if (_spraySprite == null)
            {
                _sprayTex = BuildFineDropletSprayTexture(256);
                _spraySprite = Sprite.Create(_sprayTex, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f));
                _spraySprite.hideFlags = HideFlags.HideAndDontSave;
            }

            if (_castOffSprite == null)
            {
                _castOffTex = BuildObliqueCastOffTexture(256);
                _castOffSprite = Sprite.Create(_castOffTex, new Rect(0f, 0f, 256f, 256f), new Vector2(0.5f, 0.5f));
                _castOffSprite.hideFlags = HideFlags.HideAndDontSave;
            }
        }

        private static Texture2D BuildArterialBurstTexture(int size)
        {
            int len = size * size;
            float[] height = new float[len];
            float[] thin = new float[len];
            float half = (size - 1) * 0.5f;

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ang = Mathf.Atan2(ny, nx);
                    float r = Mathf.Sqrt(nx * nx + ny * ny);

                    float n = ValueNoise2D(nx * 5.5f + 2.1f, ny * 5.5f - 1.3f);
                    float lobeEdge = 0.34f
                        + 0.11f * Mathf.Sin(ang * 5f + 0.5f)
                        + 0.08f * Mathf.Cos(ang * 8f - 0.4f)
                        + (n - 0.5f) * 0.16f;

                    float h = r < lobeEdge ? Mathf.Pow(1.0f - (r / lobeEdge), 0.58f) : 0f;
                    float t = h > 0f && h < 0.35f ? 0.45f : 0.08f;

                    // 16 sharp cast-off spines
                    for (int s = 0; s < 16; s++)
                    {
                        float spineAng = s * (Mathf.PI * 2f / 16f) + 0.18f * Mathf.Sin(s * 3.7f);
                        float maxReach = 0.46f + (s % 4) * 0.12f;
                        float cs = Mathf.Cos(spineAng);
                        float sn = Mathf.Sin(spineAng);
                        float proj = nx * cs + ny * sn;
                        float perp = Mathf.Abs(-nx * sn + ny * cs);
                        if (proj > 0.16f && proj < maxReach)
                        {
                            float taper = 1.0f - (proj - 0.16f) / (maxReach - 0.16f);
                            float width = 0.028f * taper + 0.005f;
                            if (perp < width)
                            {
                                float sh = Mathf.Sqrt(1.0f - (perp / width) * (perp / width)) * taper * 0.85f;
                                if (sh > h)
                                {
                                    h = sh;
                                    t = Mathf.Max(t, 0.55f * (1f - taper));
                                }
                            }
                        }
                    }

                    // 18 crisp glossy satellite micro-droplets
                    uint seed = 0x51A7F00Du;
                    for (int d = 0; d < 18; d++)
                    {
                        float da = NextUnit(ref seed) * Mathf.PI * 2f;
                        float dr = 0.46f + NextUnit(ref seed) * 0.42f;
                        float rad = 0.028f + NextUnit(ref seed) * 0.048f;
                        float dh = EvaluateDomeDrop(nx, ny, Mathf.Cos(da) * dr, Mathf.Sin(da) * dr, rad);
                        if (dh > h)
                        {
                            h = dh;
                            t = 0.10f;
                        }
                    }

                    int idx = y * size + x;
                    height[idx] = h;
                    thin[idx] = t;
                }
            }

            return BakeBloodTexture(size, size, height, thin, "LastSignal_PhotorealArterialBurstTex");
        }

        private static Texture2D BuildViscousRivuletTexture(int width, int heightPx)
        {
            int len = width * heightPx;
            float[] height = new float[len];
            float[] thin = new float[len];
            float halfW = (width - 1) * 0.5f;
            float halfH = (heightPx - 1) * 0.5f;

            for (int y = 0; y < heightPx; y++)
            {
                float ny = (y - halfH) / halfH; // -1 bottom, +1 top
                for (int x = 0; x < width; x++)
                {
                    float nx = (x - halfW) / halfW;

                    // Top origin smear
                    float hTop = EvaluateDomeDrop(nx * 0.82f, (ny - 0.56f) * 1.45f, 0f, 0f, 0.42f) * 0.88f;

                    // Meandering gravity track connecting top smear down to heavy bead
                    float wander = 0.09f * Mathf.Sin(ny * 7.5f + 0.6f) + 0.04f * Mathf.Cos(ny * 14f);
                    float uTrack = Mathf.InverseLerp(-0.68f, 0.56f, ny);
                    float halfTrackW = Mathf.Lerp(0.18f, 0.09f, Mathf.Sin(uTrack * Mathf.PI * 0.85f));
                    float dx = Mathf.Abs(nx - wander) / Mathf.Max(0.03f, halfTrackW);
                    float hTrack = (ny >= -0.68f && ny <= 0.58f && dx < 1.0f)
                        ? Mathf.Sqrt(1.0f - dx * dx) * 0.62f
                        : 0f;

                    // Heavy glossy teardrop bead pooling at the bottom tip
                    float beadCx = 0.09f * Mathf.Sin(-0.68f * 7.5f + 0.6f);
                    float hBead = EvaluateDomeDrop(nx - beadCx, (ny + 0.69f) * 1.38f, 0f, 0f, 0.29f) * 1.12f;

                    // Secondary thin side rivulet + clinging droplets
                    float sideDx = Mathf.Abs(nx - (0.36f + 0.03f * Mathf.Cos(ny * 9f))) / 0.065f;
                    float hSide = (ny >= -0.32f && ny <= 0.48f && sideDx < 1.0f)
                        ? Mathf.Sqrt(1.0f - sideDx * sideDx) * 0.55f
                        : 0f;
                    float hSideBead = EvaluateDomeDrop(nx - 0.36f, (ny + 0.34f) * 1.35f, 0f, 0f, 0.12f);

                    float h = Mathf.Max(Mathf.Max(hTop, hTrack), Mathf.Max(hBead, Mathf.Max(hSide, hSideBead)));
                    float t = (h == hTrack || h == hSide) ? 0.68f : 0.08f;

                    int idx = y * width + x;
                    height[idx] = Mathf.Clamp01(h);
                    thin[idx] = t;
                }
            }

            return BakeBloodTexture(width, heightPx, height, thin, "LastSignal_PhotorealViscousRivuletTex");
        }

        private static Texture2D BuildFineDropletSprayTexture(int size)
        {
            int len = size * size;
            float[] height = new float[len];
            float[] thin = new float[len];
            float half = (size - 1) * 0.5f;

            // Pre-generate 30 crisp droplets once
            float[] cx = new float[30];
            float[] cy = new float[30];
            float[] cr = new float[30];
            uint seed = 0x91827365u;
            for (int i = 0; i < 30; i++)
            {
                float a = NextUnit(ref seed) * Mathf.PI * 2f;
                float dist = Mathf.Sqrt(NextUnit(ref seed)) * 0.80f;
                cx[i] = Mathf.Cos(a) * dist * 0.92f;
                cy[i] = Mathf.Sin(a) * dist * 0.92f;
                cr[i] = i < 6 ? (0.085f + NextUnit(ref seed) * 0.045f) : (0.028f + NextUnit(ref seed) * 0.050f);
            }

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float h = 0f;
                    for (int i = 0; i < 30; i++)
                    {
                        float dh = EvaluateDomeDrop(nx, ny, cx[i], cy[i], cr[i]);
                        if (dh > h)
                            h = dh;
                    }

                    int idx = y * size + x;
                    height[idx] = h;
                    thin[idx] = 0.08f;
                }
            }

            return BakeBloodTexture(size, size, height, thin, "LastSignal_PhotorealFineSprayTex");
        }

        private static Texture2D BuildObliqueCastOffTexture(int size)
        {
            int len = size * size;
            float[] height = new float[len];
            float[] thin = new float[len];
            float half = (size - 1) * 0.5f;

            float[] ox = { -0.34f, -0.10f, 0.14f, 0.34f, -0.22f, 0.06f };
            float[] oy = { 0.24f, 0.08f, -0.06f, -0.22f, -0.30f, 0.34f };
            float[] lenArr = { 0.42f, 0.52f, 0.44f, 0.34f, 0.36f, 0.32f };
            float[] widArr = { 0.065f, 0.080f, 0.068f, 0.055f, 0.058f, 0.050f };
            float[] angArr = { 0.52f, 0.42f, 0.34f, 0.48f, 0.60f, 0.36f };

            float[] dx = new float[12];
            float[] dy = new float[12];
            float[] dr = new float[12];
            uint seed = 0xCAFEBABEu;
            for (int d = 0; d < 12; d++)
            {
                dx[d] = (NextUnit(ref seed) * 2f - 1f) * 0.78f;
                dy[d] = (NextUnit(ref seed) * 2f - 1f) * 0.78f;
                dr[d] = 0.025f + NextUnit(ref seed) * 0.045f;
            }

            for (int y = 0; y < size; y++)
            {
                float ny = (y - half) / half;
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float h = 0f;
                    float t = 0.20f;

                    for (int s = 0; s < 6; s++)
                    {
                        float px = nx - ox[s];
                        float py = ny - oy[s];
                        float cs = Mathf.Cos(angArr[s]);
                        float sn = Mathf.Sin(angArr[s]);
                        float along = (px * cs + py * sn) / lenArr[s];
                        float perp = Mathf.Abs(-px * sn + py * cs);
                        if (along >= -0.25f && along <= 1.0f)
                        {
                            float wScale = along < 0.0f ? Mathf.Sqrt(1.0f - (along / 0.25f) * (along / 0.25f)) : (1.0f - along * 0.85f);
                            float w = widArr[s] * Mathf.Max(0.05f, wScale);
                            if (perp < w)
                            {
                                float sh = Mathf.Sqrt(1.0f - (perp / w) * (perp / w)) * (along < 0.1f ? 1.0f : (1.0f - along * 0.55f));
                                if (sh > h)
                                {
                                    h = sh;
                                    t = along > 0.25f ? 0.65f : 0.12f;
                                }
                            }
                        }
                    }

                    for (int d = 0; d < 12; d++)
                    {
                        float dh = EvaluateDomeDrop(nx, ny, dx[d], dy[d], dr[d]);
                        if (dh > h)
                        {
                            h = dh;
                            t = 0.08f;
                        }
                    }

                    int idx = y * size + x;
                    height[idx] = Mathf.Clamp01(h);
                    thin[idx] = t;
                }
            }

            return BakeBloodTexture(size, size, height, thin, "LastSignal_PhotorealCastOffTex");
        }

        /// <summary>
        /// Converts a scalar liquid heightfield + thinness mask into an RGBA32 wet-blood-on-glass texture:
        /// - Razor-sharp surface-tension meniscus alpha
        /// - Dark wine-black outer meniscus rim (#1A0103)
        /// - Deep coagulated arterial maroon interior (#380205..#580408)
        /// - Translucent ruby crimson thin trails (#8C090D)
        /// - Directional wet-glass Phong specular catchlights from central-difference height normals.
        /// </summary>
        private static Texture2D BakeBloodTexture(int width, int heightPx, float[] height, float[] thin, string texName)
        {
            var tex = new Texture2D(width, heightPx, TextureFormat.RGBA32, false)
            {
                name = texName,
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            Color[] pixels = new Color[width * heightPx];
            // Upper-left key light for glossy wet-glass catchlight
            const float lx = -0.55f;
            const float ly = 0.72f;
            const float lz = 0.42f;
            float invLenL = 1.0f / Mathf.Sqrt(lx * lx + ly * ly + lz * lz);
            float nLx = lx * invLenL;
            float nLy = ly * invLenL;
            float nLz = lz * invLenL;

            // Half-vector with view (0, 0, 1)
            float hx = nLx;
            float hy = nLy;
            float hz = nLz + 1.0f;
            float invLenH = 1.0f / Mathf.Sqrt(hx * hx + hy * hy + hz * hz);
            hx *= invLenH;
            hy *= invLenH;
            hz *= invLenH;

            for (int y = 0; y < heightPx; y++)
            {
                int yUp = y + 1 < heightPx ? y + 1 : y;
                int yDn = y > 0 ? y - 1 : y;
                for (int x = 0; x < width; x++)
                {
                    int idx = y * width + x;
                    float h = height[idx];
                    if (h <= 0.015f)
                    {
                        pixels[idx] = Color.clear;
                        continue;
                    }

                    int xRt = x + 1 < width ? x + 1 : x;
                    int xLt = x > 0 ? x - 1 : x;
                    float dHdx = (height[y * width + xRt] - height[y * width + xLt]) * 10.5f;
                    float dHdy = (height[yUp * width + x] - height[yDn * width + x]) * 10.5f;
                    float invN = 1.0f / Mathf.Sqrt(dHdx * dHdx + dHdy * dHdy + 1.0f);
                    float nx = -dHdx * invN;
                    float ny = -dHdy * invN;
                    float nz = invN;

                    // Crisp high-surface-tension meniscus cutoff
                    float alphaMask = Mathf.SmoothStep(0.015f, 0.14f, h);
                    float thinMask = thin[idx];

                    // Dark meniscus rim -> thick arterial maroon -> translucent ruby trail
                    float rimT = Mathf.SmoothStep(0.04f, 0.34f, h);
                    float thickT = Mathf.SmoothStep(0.42f, 0.92f, h);

                    // Wine-black meniscus (#1A0103) -> deep crimson body (#6E060A) -> coagulated maroon core (#360205)
                    float r = Mathf.Lerp(0.102f, 0.44f, rimT);
                    float g = Mathf.Lerp(0.004f, 0.022f, rimT);
                    float b = Mathf.Lerp(0.012f, 0.028f, rimT);

                    r = Mathf.Lerp(r, 0.22f, thickT * (1.0f - thinMask));
                    g = Mathf.Lerp(g, 0.010f, thickT * (1.0f - thinMask));
                    b = Mathf.Lerp(b, 0.016f, thickT * (1.0f - thinMask));

                    // Thin translucent ruby highlight in trailing streaks
                    r = Mathf.Lerp(r, 0.58f, thinMask * 0.72f);
                    g = Mathf.Lerp(g, 0.036f, thinMask * 0.72f);
                    b = Mathf.Lerp(b, 0.045f, thinMask * 0.72f);

                    // Glossy wet-glass specular catchlight
                    float nDotH = Mathf.Max(0f, nx * hx + ny * hy + nz * hz);
                    float spec = Mathf.Pow(nDotH, 34.0f) * Mathf.SmoothStep(0.16f, 0.48f, h);
                    r = Mathf.Clamp01(r + spec * 0.76f);
                    g = Mathf.Clamp01(g + spec * 0.54f);
                    b = Mathf.Clamp01(b + spec * 0.56f);

                    // Meniscus rim is crisp & nearly opaque; thick pools dark opaque; thin trails subtly see-through
                    float outAlpha = alphaMask * Mathf.Lerp(0.95f, 0.72f, thinMask * (1.0f - rimT * 0.3f));
                    outAlpha = Mathf.Clamp01(Mathf.Max(outAlpha, spec * 0.90f));
                    pixels[idx] = new Color(r, g, b, outAlpha);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private static float EvaluateDomeDrop(float nx, float ny, float cx, float cy, float radius)
        {
            float dx = nx - cx;
            float dy = ny - cy;
            float rSq = dx * dx + dy * dy;
            float radSq = radius * radius;
            if (rSq >= radSq)
                return 0f;
            return Mathf.Sqrt(1.0f - (rSq / radSq));
        }

        private static float ValueNoise2D(float x, float y)
        {
            int ix = Mathf.FloorToInt(x);
            int iy = Mathf.FloorToInt(y);
            float fx = x - ix;
            float fy = y - iy;
            float u = fx * fx * (3f - 2f * fx);
            float v = fy * fy * (3f - 2f * fy);

            float a = Hash2D(ix, iy);
            float b = Hash2D(ix + 1, iy);
            float c = Hash2D(ix, iy + 1);
            float d = Hash2D(ix + 1, iy + 1);

            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        private static float Hash2D(int x, int y)
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFu) / 65535.0f;
        }

        private static float NextUnit(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 65535.0f;
        }

        private void CleanupProceduralAssets()
        {
            DestroyProceduralAsset(ref _lensBloodMat);
            _usesBlackOpsShader = false;
            DestroyProceduralAsset(ref _burstSprite);
            DestroyProceduralAsset(ref _burstTex);
            DestroyProceduralAsset(ref _rivuletSprite);
            DestroyProceduralAsset(ref _rivuletTex);
            DestroyProceduralAsset(ref _spraySprite);
            DestroyProceduralAsset(ref _sprayTex);
            DestroyProceduralAsset(ref _castOffSprite);
            DestroyProceduralAsset(ref _castOffTex);
        }

        private static void DestroyProceduralAsset<T>(ref T asset) where T : UnityEngine.Object
        {
            if (asset == null)
                return;
            if (Application.isPlaying)
                Destroy(asset);
            else
                DestroyImmediate(asset);
            asset = null;
        }
    }
}
