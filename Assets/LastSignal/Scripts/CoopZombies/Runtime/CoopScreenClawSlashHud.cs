using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Directional screen-edge crimson claw slash overlay (S-FEEL-02):
    /// - Flashes on direct HP damage (HealthLost > 0) along the hit edge (Top/Front, Right, Bottom/Rear, Left)
    /// - Pre-allocated 4 edge images with procedural claw texture (0 B/frame steady-state GC)
    /// - Respects Reduced Camera Shake / Motion Reduction (0.50x flash alpha).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopScreenClawSlashHud : MonoBehaviour
    {
        public static readonly Color ClawCrimsonColor = new Color(0.95f, 0.10f, 0.12f, 1f);

        private const int SectorCount = 4;

        private readonly ScreenClawSlashState _state = new ScreenClawSlashState();
        private readonly Image[] _sectorImages = new Image[SectorCount];

        private RectTransform _hudCanvasRoot;
        private RectTransform _overlayRoot;
        private CoopPlayerDamageFeedbackBridge _subscribedBridge;
        private CoopMetaProfileService _subscribedMetaService;
        private Transform _headingTransform;
        private Texture2D _clawTexture;
        private Sprite _clawSprite;
        private bool _uiBuilt;
        private bool _reducedMotion;
        private int _lastLateUpdateFrame = -1;

        public bool ReducedMotion => _reducedMotion;
        public RectTransform OverlayRoot => _overlayRoot;

        private void OnEnable()
        {
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge.OnLocalPlayerDamaged += HandleLocalPlayerDamaged;
            }
            SubscribeMetaProfileService();
        }

        private void OnDisable()
        {
            UnsubscribeBridge();
            UnsubscribeMetaProfileService();
            ClearAll();
        }

        private void OnDestroy()
        {
            UnsubscribeBridge();
            UnsubscribeMetaProfileService();
            ClearAll();
            CleanupProceduralAssets();
        }

        private void LateUpdate()
        {
            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            TickClawSlash(Time.deltaTime);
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
            SubscribeMetaProfileService();
        }

        public void SetReducedMotion(bool reduced)
        {
            _reducedMotion = reduced;
        }

        public float GetSectorAlpha(DamageDirectionSector sector) => _state.GetSectorAlpha(sector);

        public Image GetSectorImage(DamageDirectionSector sector)
        {
            int idx = (int)sector;
            return (uint)idx < SectorCount ? _sectorImages[idx] : null;
        }

        public void ClearAll()
        {
            _state.Clear();
            for (int i = 0; i < SectorCount; i++)
            {
                if (_sectorImages[i] != null)
                {
                    _sectorImages[i].enabled = false;
                    _sectorImages[i].color = Color.clear;
                }
            }
        }

        public void TickClawSlash(float dt)
        {
            if (!_uiBuilt)
                return;

            _state.Step(dt, _reducedMotion);

            for (int i = 0; i < SectorCount; i++)
            {
                Image img = _sectorImages[i];
                if (img == null)
                    continue;

                float alpha = _state.GetSectorAlpha((DamageDirectionSector)i);
                if (alpha <= 0.001f)
                {
                    if (img.enabled)
                        img.enabled = false;
                    continue;
                }

                Color c = ClawCrimsonColor;
                c.a = alpha;
                img.color = c;
                if (!img.enabled)
                    img.enabled = true;
            }
        }

        private void HandleLocalPlayerDamaged(PlayerDamageHitEvent hitEvent)
        {
            if (_subscribedBridge != null && !_subscribedBridge.IsActiveLocalOwner)
                return;

            if (hitEvent.HealthLost <= 0f)
                return;

            EnsureUiBuilt();

            DamageDirectionSector sector = DamageDirectionSector.Front;
            if (hitEvent.HasValidAttackerPosition)
            {
                Transform tr = _headingTransform != null
                    ? _headingTransform
                    : (_subscribedBridge != null ? _subscribedBridge.transform : transform);
                Vector3 p = tr.position;
                Vector3 f = tr.forward;
                Vector3 r = tr.right;
                DamageBearingResult bearing = DamageFeedbackDomain.ComputeBearing(
                    new Float3(p.x, p.y, p.z),
                    new Float3(f.x, f.y, f.z),
                    new Float3(r.x, r.y, r.z),
                    hitEvent.AttackerWorldPosition);
                sector = bearing.Sector;
            }

            _state.TriggerHit(sector, hitEvent.HealthLost);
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

        private void UnsubscribeBridge()
        {
            if (_subscribedBridge != null)
            {
                _subscribedBridge.OnLocalPlayerDamaged -= HandleLocalPlayerDamaged;
                _subscribedBridge = null;
            }
        }

        private void SubscribeMetaProfileService()
        {
            CoopMetaProfileService service = CoopMetaProfileService.Instance;
            if (service == null)
                return;

            if (!ReferenceEquals(_subscribedMetaService, service))
            {
                UnsubscribeMetaProfileService();
                _subscribedMetaService = service;
                _subscribedMetaService.AccessibilityChanged += HandleAccessibilityChanged;
            }

            SetReducedMotion(_subscribedMetaService.CurrentProfile.Accessibility.ReducedCameraShake);
        }

        private void UnsubscribeMetaProfileService()
        {
            if (_subscribedMetaService != null)
            {
                _subscribedMetaService.AccessibilityChanged -= HandleAccessibilityChanged;
                _subscribedMetaService = null;
            }
        }

        private void HandleAccessibilityChanged(AccessibilityProfileSettings settings)
        {
            SetReducedMotion(settings.ReducedCameraShake);
        }

        private void EnsureUiBuilt()
        {
            if (_uiBuilt && _overlayRoot != null)
                return;

            if (_hudCanvasRoot == null)
                return;

            EnsureProceduralClawSprite();

            var rootGo = new GameObject("ScreenClawSlashOverlay", typeof(RectTransform));
            rootGo.transform.SetParent(_hudCanvasRoot, false);
            rootGo.transform.SetAsFirstSibling();

            _overlayRoot = rootGo.GetComponent<RectTransform>();
            _overlayRoot.anchorMin = Vector2.zero;
            _overlayRoot.anchorMax = Vector2.one;
            _overlayRoot.offsetMin = Vector2.zero;
            _overlayRoot.offsetMax = Vector2.zero;

            // Front = Top Edge, Right = Right Edge, Rear = Bottom Edge, Left = Left Edge (outer borders only)
            _sectorImages[(int)DamageDirectionSector.Front] = CreateEdgeClawImage(
                "ClawEdge_Top",
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(0f, -54f),
                new Vector2(420f, 110f),
                0f);

            _sectorImages[(int)DamageDirectionSector.Rear] = CreateEdgeClawImage(
                "ClawEdge_Bottom",
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, 54f),
                new Vector2(420f, 110f),
                180f);

            _sectorImages[(int)DamageDirectionSector.Left] = CreateEdgeClawImage(
                "ClawEdge_Left",
                new Vector2(0f, 0.5f),
                new Vector2(0f, 0.5f),
                new Vector2(64f, 0f),
                new Vector2(360f, 110f),
                90f);

            _sectorImages[(int)DamageDirectionSector.Right] = CreateEdgeClawImage(
                "ClawEdge_Right",
                new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(-64f, 0f),
                new Vector2(360f, 110f),
                -90f);

            _uiBuilt = true;
        }

        private Image CreateEdgeClawImage(
            string name,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 anchoredPos,
            Vector2 sizeDelta,
            float rotZDeg)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(_overlayRoot, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            rt.localRotation = Quaternion.Euler(0f, 0f, rotZDeg);

            var img = go.GetComponent<Image>();
            img.sprite = _clawSprite;
            img.type = Image.Type.Simple;
            img.raycastTarget = false;
            img.color = Color.clear;
            img.enabled = false;
            return img;
        }

        private void EnsureProceduralClawSprite()
        {
            if (_clawSprite != null)
                return;

            const int width = 128;
            const int height = 64;
            _clawTexture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
            {
                name = "SFeel02_ClawSlashTex",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave
            };

            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float ny = (y + 0.5f) / height; // 0..1
                for (int x = 0; x < width; x++)
                {
                    float nx = (x + 0.5f) / width; // 0..1
                    float maxSlash = 0f;

                    for (int s = 0; s < 3; s++)
                    {
                        float centerU = 0.28f + s * 0.22f + (ny - 0.5f) * 0.18f;
                        float dist = Mathf.Abs(nx - centerU);
                        float along = 1f - Mathf.Abs(ny * 2f - 1f);
                        float widthAtY = 0.045f * Mathf.Sqrt(Mathf.Clamp01(along));
                        float slash = 1f - Mathf.SmoothStep(widthAtY * 0.25f, Mathf.Max(0.004f, widthAtY), dist);
                        if (slash > maxSlash)
                            maxSlash = slash;
                    }

                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(maxSlash * 0.88f) * 255f);
                    pixels[y * width + x] = new Color32(255, 255, 255, a);
                }
            }

            _clawTexture.SetPixels32(pixels);
            _clawTexture.Apply(updateMipmaps: false, makeNoLongerReadable: true);

            _clawSprite = Sprite.Create(
                _clawTexture,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 0.5f),
                100f);
            _clawSprite.name = "SFeel02_ClawSlashSprite";
            _clawSprite.hideFlags = HideFlags.DontSave;
        }

        private void CleanupProceduralAssets()
        {
            if (_clawSprite != null)
            {
                if (Application.isPlaying) Destroy(_clawSprite);
                else DestroyImmediate(_clawSprite);
                _clawSprite = null;
            }

            if (_clawTexture != null)
            {
                if (Application.isPlaying) Destroy(_clawTexture);
                else DestroyImmediate(_clawTexture);
                _clawTexture = null;
            }
        }
    }
}
