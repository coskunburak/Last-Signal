using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// 6-slot pre-allocated 3D-tracking directional damage arc HUD (S-FEEL-02):
    /// - Subscribes to CoopPlayerDamageFeedbackBridge.OnLocalPlayerDamaged (owner-scoped)
    /// - Recomputes live planar azimuth in LateUpdate() so arcs rotate as the player turns
    /// - Color codes Armor-only (#5CE1FF) vs. Health (#FF2424) hits with 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDirectionalDamageArcHud : MonoBehaviour
    {
        public const int ArcPoolSize = DamageHudDomain.MaxArcSlots;
        public const float DefaultRingRadiusPixels = 125f;
        public static readonly Color ArmorCyanColor = new Color(0.361f, 0.882f, 1.000f, 1f);   // #5CE1FF
        public static readonly Color HealthCrimsonColor = new Color(1.000f, 0.141f, 0.141f, 1f); // #FF2424

        [SerializeField] private float _ringRadiusPixels = DefaultRingRadiusPixels;
        [SerializeField] private Vector2 _arcSizePixels = new Vector2(118f, 34f);

        private readonly DamageArcPoolState _pool = new DamageArcPoolState();
        private readonly RectTransform[] _slotPivots = new RectTransform[ArcPoolSize];
        private readonly Image[] _slotImages = new Image[ArcPoolSize];

        private RectTransform _hudCanvasRoot;
        private RectTransform _ringRoot;
        private CoopPlayerDamageFeedbackBridge _subscribedBridge;
        private Transform _headingTransform;
        private Texture2D _arcTexture;
        private Sprite _arcSprite;
        private bool _uiBuilt;
        private int _lastLateUpdateFrame = -1;

        public int ActiveArcCount => _pool.ActiveCount;
        public float RingRadiusPixels => _ringRadiusPixels;
        public RectTransform RingRoot => _ringRoot;

        private void OnDisable()
        {
            UnsubscribeBridge();
            ClearAll();
        }

        private void OnDestroy()
        {
            UnsubscribeBridge();
            ClearAll();
            CleanupProceduralAssets();
        }

        private void LateUpdate()
        {
            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            TickArcs(Time.deltaTime);
        }

        public void Configure(
            RectTransform hudCanvasRoot,
            CoopPlayerDamageFeedbackBridge bridge,
            Transform headingTransform = null)
        {
            if (hudCanvasRoot != null)
                _hudCanvasRoot = hudCanvasRoot;
            if (headingTransform != null)
                _headingTransform = headingTransform;

            EnsureUiBuilt();
            SubscribeBridge(bridge);
        }

        public DamageArcSlot GetSlotState(int index) => _pool.GetSlot(index);
        public Image GetSlotImage(int index) => (uint)index < ArcPoolSize ? _slotImages[index] : null;
        public RectTransform GetSlotPivot(int index) => (uint)index < ArcPoolSize ? _slotPivots[index] : null;

        public void ClearAll()
        {
            _pool.Clear();
            for (int i = 0; i < ArcPoolSize; i++)
            {
                if (_slotImages[i] != null)
                {
                    _slotImages[i].enabled = false;
                    _slotImages[i].color = Color.clear;
                }
            }
        }

        public void TickArcs(float dt)
        {
            if (!_uiBuilt)
                return;

            if (_pool.ActiveCount <= 0)
                return;

            ResolvePlayerHeading(out Float3 playerPos, out Float3 playerFwd, out Float3 playerRight);
            _pool.Step(dt, playerPos, playerFwd, playerRight);

            for (int i = 0; i < ArcPoolSize; i++)
            {
                ref readonly DamageArcSlot slot = ref _pool.GetSlotRef(i);
                Image img = _slotImages[i];
                RectTransform pivot = _slotPivots[i];
                if (img == null || pivot == null)
                    continue;

                if (!slot.IsActive || slot.CurrentAlpha <= 0.001f)
                {
                    if (img.enabled)
                        img.enabled = false;
                    continue;
                }

                pivot.localRotation = Quaternion.Euler(0f, 0f, slot.CurrentUiRotationZDeg);
                Color c = slot.IsArmorOnly ? ArmorCyanColor : HealthCrimsonColor;
                c.a = slot.CurrentAlpha;
                img.color = c;
                if (!img.enabled)
                    img.enabled = true;
            }
        }

        private void HandleLocalPlayerDamaged(PlayerDamageHitEvent hitEvent)
        {
            if (_subscribedBridge != null && !_subscribedBridge.IsActiveLocalOwner)
                return;

            EnsureUiBuilt();
            ResolvePlayerHeading(out Float3 playerPos, out Float3 playerFwd, out Float3 playerRight);
            int idx = _pool.RegisterHit(in hitEvent, playerPos, playerFwd, playerRight);

            if ((uint)idx < ArcPoolSize && _slotPivots[idx] != null && _slotImages[idx] != null)
            {
                ref readonly DamageArcSlot slot = ref _pool.GetSlotRef(idx);
                _slotPivots[idx].localRotation = Quaternion.Euler(0f, 0f, slot.CurrentUiRotationZDeg);
                Color c = slot.IsArmorOnly ? ArmorCyanColor : HealthCrimsonColor;
                c.a = 0f;
                _slotImages[idx].color = c;
                _slotImages[idx].enabled = false;
            }
        }

        private void ResolvePlayerHeading(out Float3 pos, out Float3 fwd, out Float3 right)
        {
            Transform tr = _headingTransform != null
                ? _headingTransform
                : (_subscribedBridge != null ? _subscribedBridge.transform : transform);
            Vector3 p = tr.position;
            Vector3 f = tr.forward;
            Vector3 r = tr.right;
            pos = new Float3(p.x, p.y, p.z);
            fwd = new Float3(f.x, f.y, f.z);
            right = new Float3(r.x, r.y, r.z);
        }

        private void SubscribeBridge(CoopPlayerDamageFeedbackBridge bridge)
        {
            if (ReferenceEquals(_subscribedBridge, bridge))
                return;

            UnsubscribeBridge();
            _subscribedBridge = bridge;
            if (_subscribedBridge != null && isActiveAndEnabled)
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
        }

        private void OnEnable()
        {
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
            }
        }

        private void UnsubscribeBridge()
        {
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge = null;
            }
        }

        private void EnsureUiBuilt()
        {
            if (_uiBuilt && _ringRoot != null)
                return;

            if (_hudCanvasRoot == null)
                return;

            EnsureProceduralArcSprite();

            var ringGo = new GameObject("DirectionalDamageArcRing", typeof(RectTransform));
            ringGo.transform.SetParent(_hudCanvasRoot, false);
            ringGo.transform.SetAsFirstSibling();

            _ringRoot = ringGo.GetComponent<RectTransform>();
            _ringRoot.anchorMin = new Vector2(0.5f, 0.5f);
            _ringRoot.anchorMax = new Vector2(0.5f, 0.5f);
            _ringRoot.pivot = new Vector2(0.5f, 0.5f);
            _ringRoot.anchoredPosition = Vector2.zero;
            _ringRoot.sizeDelta = new Vector2(_ringRadiusPixels * 2.5f, _ringRadiusPixels * 2.5f);

            for (int i = 0; i < ArcPoolSize; i++)
            {
                var pivotGo = new GameObject("DamageArcSlot", typeof(RectTransform));
                pivotGo.transform.SetParent(_ringRoot, false);
                var pivotRt = pivotGo.GetComponent<RectTransform>();
                pivotRt.anchorMin = new Vector2(0.5f, 0.5f);
                pivotRt.anchorMax = new Vector2(0.5f, 0.5f);
                pivotRt.pivot = new Vector2(0.5f, 0.5f);
                pivotRt.anchoredPosition = Vector2.zero;
                pivotRt.sizeDelta = Vector2.zero;

                var arcGo = new GameObject("ArcVisual", typeof(RectTransform), typeof(Image));
                arcGo.transform.SetParent(pivotRt, false);
                var arcRt = arcGo.GetComponent<RectTransform>();
                arcRt.anchorMin = new Vector2(0.5f, 0.5f);
                arcRt.anchorMax = new Vector2(0.5f, 0.5f);
                arcRt.pivot = new Vector2(0.5f, 0.5f);
                arcRt.anchoredPosition = new Vector2(0f, _ringRadiusPixels);
                arcRt.sizeDelta = _arcSizePixels;

                var img = arcGo.GetComponent<Image>();
                img.sprite = _arcSprite;
                img.type = Image.Type.Simple;
                img.preserveAspect = false;
                img.raycastTarget = false;
                img.color = Color.clear;
                img.enabled = false;

                _slotPivots[i] = pivotRt;
                _slotImages[i] = img;
            }

            _uiBuilt = true;
        }

        private void EnsureProceduralArcSprite()
        {
            if (_arcSprite != null)
                return;

            const int width = 128;
            const int height = 40;
            _arcTexture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "SFeel02_DirectionalArcTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height; // 0 = inner edge, 1 = outer edge
                for (int x = 0; x < width; x++)
                {
                    float u = ((x + 0.5f) / width) * 2f - 1f; // -1..+1
                    float curveOffset = u * u * 0.48f;
                    float bandCenter = 0.62f - curveOffset;
                    float distFromCenter = Mathf.Abs(v - bandCenter);
                    float thickness = Mathf.Lerp(0.24f, 0.08f, u * u);
                    float radialAlpha = 1f - Mathf.SmoothStep(thickness * 0.45f, thickness, distFromCenter);
                    float taperAlpha = 1f - Mathf.SmoothStep(0.55f, 0.98f, Mathf.Abs(u));
                    float alpha = Mathf.Clamp01(radialAlpha * taperAlpha);

                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[y * width + x] = new Color32(255, 255, 255, a);
                }
            }

            _arcTexture.SetPixels32(pixels);
            _arcTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);

            _arcSprite = Sprite.Create(
                _arcTexture,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f);
            _arcSprite.name = "SFeel02_DirectionalArcSprite";
            _arcSprite.hideFlags = HideFlags.DontSave;
        }

        private void CleanupProceduralAssets()
        {
            if (_arcSprite != null)
            {
                if (Application.isPlaying) Destroy(_arcSprite);
                else DestroyImmediate(_arcSprite);
                _arcSprite = null;
            }

            if (_arcTexture != null)
            {
                if (Application.isPlaying) Destroy(_arcTexture);
                else DestroyImmediate(_arcTexture);
                _arcTexture = null;
            }
        }
    }
}
