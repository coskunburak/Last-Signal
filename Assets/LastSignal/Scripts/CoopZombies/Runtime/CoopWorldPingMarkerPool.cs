using System;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    public readonly struct ActivePingMarkerView
    {
        public byte PlayerSlot { get; }
        public TacticalPingType PingType { get; }
        public Vector3 WorldPosition { get; }
        public Vector2 ScreenPosition { get; }
        public float RemainingSeconds { get; }
        public bool IsClampedToEdge { get; }
        public float ChevronAngleDegrees { get; }
        public int DisplayedMeters { get; }
        public ushort TargetEntityId { get; }

        public ActivePingMarkerView(
            byte playerSlot,
            TacticalPingType pingType,
            Vector3 worldPosition,
            Vector2 screenPosition,
            float remainingSeconds,
            bool isClampedToEdge,
            float chevronAngleDegrees,
            int displayedMeters,
            ushort targetEntityId)
        {
            PlayerSlot = playerSlot;
            PingType = pingType;
            WorldPosition = worldPosition;
            ScreenPosition = screenPosition;
            RemainingSeconds = remainingSeconds;
            IsClampedToEdge = isClampedToEdge;
            ChevronAngleDegrees = chevronAngleDegrees;
            DisplayedMeters = displayedMeters;
            TargetEntityId = targetEntityId;
        }
    }

    /// <summary>
    /// S035 WP-03: Pre-warmed 16-slot pooled tactical ping world markers (up to 4 per player, 8.0s lifetime).
    /// Projects world coordinates onto UGUI canvas with screen-edge clamping, rotated directional chevrons,
    /// colorblind-safe distinct shapes + tints, and 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopWorldPingMarkerPool : MonoBehaviour
    {
        public const int PoolCapacity = 16;
        public const int MaxPingsPerPlayer = 4;
        public const float DefaultLifetimeSeconds = 8.0f;
        public const float DefaultEdgePaddingPixels = 48f;
        private const int IconTextureSize = 32;

        public static CoopWorldPingMarkerPool ActiveInstance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            ActiveInstance = null;
        }

        private struct MarkerSlot
        {
            public bool Active;
            public byte PlayerSlot;
            public TacticalPingType PingType;
            public ushort TargetEntityId;
            public Vector3 WorldPosition;
            public Vector2 ScreenPosition;
            public float RemainingSeconds;
            public bool IsClampedToEdge;
            public float ChevronAngleDegrees;
            public int DisplayedMeters;
            public ulong Sequence;

            public GameObject RootGo;
            public RectTransform RootRect;
            public Image IconImage;
            public RectTransform ChevronRect;
            public Image ChevronImage;
            public TextMeshProUGUI DistanceLabel;
        }

        // Colorblind-safe Okabe-Ito inspired high-contrast palette per TacticalPingType
        private static readonly Color[] PingTints =
        {
            new Color(0.95f, 0.28f, 0.24f, 1f), // NeedHelp: Vermilion Red
            new Color(0.20f, 0.72f, 0.96f, 1f), // GroupUp: Sky Cyan
            new Color(0.96f, 0.78f, 0.18f, 1f), // PowerRelay: High-Vis Amber
            new Color(0.22f, 0.82f, 0.56f, 1f), // NeedAmmo: Bluish Green
            new Color(0.96f, 0.52f, 0.14f, 1f), // HighThreat: Signal Orange
            new Color(0.86f, 0.44f, 0.88f, 1f)  // Exfil: Magenta Violet
        };

        [SerializeField] private RectTransform _markerParent;
        [SerializeField] private Camera _projectionCamera;
        [SerializeField] private float _edgePaddingPixels = DefaultEdgePaddingPixels;

        private readonly MarkerSlot[] _slots = new MarkerSlot[PoolCapacity];
        private readonly char[] _meterCharBuffer = new char[8];
        private readonly Texture2D[] _shapeTextures = new Texture2D[TacticalPingInputMath.SliceCount];
        private readonly Sprite[] _shapeSprites = new Sprite[TacticalPingInputMath.SliceCount];
        private Texture2D _chevronTexture;
        private Sprite _chevronSprite;

        private Canvas _ownedCanvas;
        private bool _initialized;
        private ulong _sequenceCounter;
        private int _lastManualStepFrame = -1;

        public int PoolSize => PoolCapacity;
        public int ActiveMarkerCount { get; private set; }
        public int RecycledCount { get; private set; }
        public int ExpiredCount { get; private set; }

        public static Color GetTintColor(TacticalPingType type)
        {
            int idx = (int)type;
            if (idx < 0 || idx >= PingTints.Length)
                return PingTints[(int)TacticalPingType.GroupUp];
            return PingTints[idx];
        }

        public static Sprite GetShapeSpriteStatic(CoopWorldPingMarkerPool pool, TacticalPingType type)
        {
            if (pool == null)
                return null;
            pool.EnsureInitialized();
            int idx = (int)type;
            if (idx < 0 || idx >= pool._shapeSprites.Length)
                return pool._shapeSprites[(int)TacticalPingType.GroupUp];
            return pool._shapeSprites[idx];
        }

        public Sprite GetShapeSprite(TacticalPingType type)
        {
            EnsureInitialized();
            int idx = (int)type;
            if (idx < 0 || idx >= _shapeSprites.Length)
                return _shapeSprites[(int)TacticalPingType.GroupUp];
            return _shapeSprites[idx];
        }

        public void Configure(RectTransform markerParent, Camera projectionCamera = null, float edgePaddingPixels = DefaultEdgePaddingPixels)
        {
            if (markerParent != null)
                _markerParent = markerParent;
            if (projectionCamera != null)
                _projectionCamera = projectionCamera;
            if (!float.IsNaN(edgePaddingPixels) && !float.IsInfinity(edgePaddingPixels) && edgePaddingPixels >= 8f)
                _edgePaddingPixels = edgePaddingPixels;
            EnsureInitialized();
        }

        public void SetProjectionCamera(Camera projectionCamera)
        {
            _projectionCamera = projectionCamera;
        }

        private void Awake()
        {
            ActiveInstance = this;
            EnsureInitialized();
        }

        private void OnEnable()
        {
            if (ActiveInstance == null)
                ActiveInstance = this;
        }

        private void OnDisable()
        {
            if (ActiveInstance == this)
                ActiveInstance = null;
        }

        private void OnDestroy()
        {
            if (ActiveInstance == this)
                ActiveInstance = null;

            for (int i = 0; i < _shapeSprites.Length; i++)
            {
                if (_shapeSprites[i] != null)
                {
                    DestroySafe(_shapeSprites[i]);
                    _shapeSprites[i] = null;
                }
                if (_shapeTextures[i] != null)
                {
                    DestroySafe(_shapeTextures[i]);
                    _shapeTextures[i] = null;
                }
            }

            if (_chevronSprite != null)
            {
                DestroySafe(_chevronSprite);
                _chevronSprite = null;
            }

            if (_chevronTexture != null)
            {
                DestroySafe(_chevronTexture);
                _chevronTexture = null;
            }
        }

        public int AddOrUpdatePing(in TacticalPingPacket packet, float lifetimeSeconds = DefaultLifetimeSeconds)
        {
            EnsureInitialized();

            float safeLifetime = (float.IsNaN(lifetimeSeconds) || float.IsInfinity(lifetimeSeconds) || lifetimeSeconds <= 0.05f)
                ? DefaultLifetimeSeconds
                : lifetimeSeconds;

            byte slotOwner = packet.PlayerSlot < TacticalPingRateLimiter.MaxPlayers ? packet.PlayerSlot : (byte)0;

            int activeForPlayer = 0;
            int oldestForPlayerIdx = -1;
            ulong oldestForPlayerSeq = ulong.MaxValue;

            int firstFreeIdx = -1;
            int oldestGlobalIdx = 0;
            ulong oldestGlobalSeq = ulong.MaxValue;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (!_slots[i].Active)
                {
                    if (firstFreeIdx < 0)
                        firstFreeIdx = i;
                    continue;
                }

                if (_slots[i].Sequence < oldestGlobalSeq)
                {
                    oldestGlobalSeq = _slots[i].Sequence;
                    oldestGlobalIdx = i;
                }

                if (_slots[i].PlayerSlot == slotOwner)
                {
                    activeForPlayer++;
                    if (_slots[i].Sequence < oldestForPlayerSeq)
                    {
                        oldestForPlayerSeq = _slots[i].Sequence;
                        oldestForPlayerIdx = i;
                    }
                }
            }

            int targetIdx;
            if (activeForPlayer >= MaxPingsPerPlayer && oldestForPlayerIdx >= 0)
            {
                targetIdx = oldestForPlayerIdx;
                RecycledCount++;
            }
            else if (firstFreeIdx >= 0)
            {
                targetIdx = firstFreeIdx;
                ActiveMarkerCount++;
            }
            else
            {
                targetIdx = oldestGlobalIdx;
                RecycledCount++;
            }

            ref MarkerSlot slot = ref _slots[targetIdx];
            slot.Active = true;
            slot.PlayerSlot = slotOwner;
            slot.PingType = packet.Type;
            slot.TargetEntityId = packet.TargetEntityId;
            slot.WorldPosition = new Vector3(packet.WorldPosX, packet.WorldPosY, packet.WorldPosZ);
            slot.RemainingSeconds = safeLifetime;
            slot.DisplayedMeters = int.MinValue;
            slot.Sequence = ++_sequenceCounter;

            Color tint = GetTintColor(slot.PingType);
            if (slot.IconImage != null)
            {
                slot.IconImage.sprite = _shapeSprites[(int)slot.PingType];
                slot.IconImage.color = tint;
            }
            if (slot.ChevronImage != null)
                slot.ChevronImage.color = tint;
            if (slot.DistanceLabel != null)
                slot.DistanceLabel.color = tint;
            if (slot.RootGo != null && !slot.RootGo.activeSelf)
                slot.RootGo.SetActive(true);

            ProjectSlot(ref slot, ResolveCamera());
            return targetIdx;
        }

        public void StepMarkers(float dt, Camera projectionCamera = null)
        {
            EnsureInitialized();
            _lastManualStepFrame = Time.frameCount;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            Camera cam = projectionCamera != null ? projectionCamera : ResolveCamera();

            for (int i = 0; i < PoolCapacity; i++)
            {
                ref MarkerSlot slot = ref _slots[i];
                if (!slot.Active)
                    continue;

                slot.RemainingSeconds -= safeDt;
                if (slot.RemainingSeconds <= 0f)
                {
                    DeactivateSlot(ref slot);
                    ExpiredCount++;
                    continue;
                }

                ProjectSlot(ref slot, cam);
            }
        }

        public void ClearAllMarkers()
        {
            for (int i = 0; i < PoolCapacity; i++)
            {
                if (_slots[i].Active)
                    DeactivateSlot(ref _slots[i]);
            }
            ActiveMarkerCount = 0;
        }

        public bool TryGetActiveMarker(int activeIndex, out ActivePingMarkerView view)
        {
            if (activeIndex < 0)
            {
                view = default;
                return false;
            }

            int seen = 0;
            for (int i = 0; i < PoolCapacity; i++)
            {
                if (!_slots[i].Active)
                    continue;

                if (seen == activeIndex)
                {
                    ref readonly MarkerSlot slot = ref _slots[i];
                    view = new ActivePingMarkerView(
                        slot.PlayerSlot,
                        slot.PingType,
                        slot.WorldPosition,
                        slot.ScreenPosition,
                        slot.RemainingSeconds,
                        slot.IsClampedToEdge,
                        slot.ChevronAngleDegrees,
                        slot.DisplayedMeters,
                        slot.TargetEntityId);
                    return true;
                }
                seen++;
            }

            view = default;
            return false;
        }

        private void LateUpdate()
        {
            if (!_initialized || ActiveMarkerCount <= 0)
                return;

            if (_lastManualStepFrame == Time.frameCount)
                return;

            StepMarkers(Time.unscaledDeltaTime, _projectionCamera);
        }

        private void DeactivateSlot(ref MarkerSlot slot)
        {
            if (!slot.Active)
                return;

            slot.Active = false;
            slot.RemainingSeconds = 0f;
            slot.IsClampedToEdge = false;
            slot.DisplayedMeters = int.MinValue;
            if (ActiveMarkerCount > 0)
                ActiveMarkerCount--;

            if (slot.RootGo != null && slot.RootGo.activeSelf)
                slot.RootGo.SetActive(false);
        }

        private void ProjectSlot(ref MarkerSlot slot, Camera cam)
        {
            float screenW = cam != null && cam.pixelWidth > 0 ? cam.pixelWidth : Mathf.Max(640f, Screen.width);
            float screenH = cam != null && cam.pixelHeight > 0 ? cam.pixelHeight : Mathf.Max(360f, Screen.height);

            float pad = Mathf.Clamp(_edgePaddingPixels, 8f, Mathf.Min(screenW, screenH) * 0.4f);
            float minX = pad;
            float maxX = screenW - pad;
            float minY = pad;
            float maxY = screenH - pad;

            Vector2 projected;
            bool clamped;
            int meters = 0;

            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                meters = Mathf.Max(0, Mathf.RoundToInt(Vector3.Distance(camPos, slot.WorldPosition)));
                Vector3 sp = cam.WorldToScreenPoint(slot.WorldPosition);

                bool behind = sp.z < 0f;
                if (behind)
                {
                    sp.x = screenW - sp.x;
                    sp.y = screenH - sp.y;
                }

                bool offscreen = behind || sp.x < minX || sp.x > maxX || sp.y < minY || sp.y > maxY;
                if (offscreen)
                {
                    float cx = screenW * 0.5f;
                    float cy = screenH * 0.5f;
                    float dx = sp.x - cx;
                    float dy = sp.y - cy;
                    if (Mathf.Abs(dx) < 0.001f && Mathf.Abs(dy) < 0.001f)
                        dy = -1f;

                    float halfSpanX = (screenW * 0.5f) - pad;
                    float halfSpanY = (screenH * 0.5f) - pad;
                    float scaleX = Mathf.Abs(dx) > 0.001f ? halfSpanX / Mathf.Abs(dx) : float.MaxValue;
                    float scaleY = Mathf.Abs(dy) > 0.001f ? halfSpanY / Mathf.Abs(dy) : float.MaxValue;
                    float scale = Mathf.Min(scaleX, scaleY);

                    projected = new Vector2(
                        Mathf.Clamp(cx + dx * scale, minX, maxX),
                        Mathf.Clamp(cy + dy * scale, minY, maxY));
                    clamped = true;

                    float angleRad = Mathf.Atan2(dy, dx);
                    slot.ChevronAngleDegrees = (angleRad * Mathf.Rad2Deg) - 90f;
                }
                else
                {
                    projected = new Vector2(sp.x, sp.y);
                    clamped = false;
                    slot.ChevronAngleDegrees = 180f;
                }
            }
            else
            {
                projected = new Vector2(screenW * 0.5f, screenH * 0.5f);
                clamped = false;
                slot.ChevronAngleDegrees = 180f;
            }

            slot.ScreenPosition = projected;
            slot.IsClampedToEdge = clamped;

            if (slot.RootRect != null)
                slot.RootRect.position = new Vector3(projected.x, projected.y, 0f);

            if (slot.ChevronRect != null)
            {
                slot.ChevronRect.gameObject.SetActive(clamped);
                if (clamped)
                    slot.ChevronRect.localRotation = Quaternion.Euler(0f, 0f, slot.ChevronAngleDegrees);
            }

            if (meters != slot.DisplayedMeters)
            {
                slot.DisplayedMeters = meters;
                if (slot.DistanceLabel != null)
                {
                    int len = WriteMetersToCharBuffer(meters, _meterCharBuffer);
                    slot.DistanceLabel.SetCharArray(_meterCharBuffer, 0, len);
                }
            }
        }

        private Camera ResolveCamera()
        {
            if (_projectionCamera != null)
                return _projectionCamera;
            _projectionCamera = Camera.main;
            return _projectionCamera;
        }

        private void EnsureInitialized()
        {
            if (_initialized)
                return;

            BuildProceduralSprites();

            if (_markerParent == null)
            {
                var canvasGo = new GameObject("S035_WorldPingCanvas");
                canvasGo.transform.SetParent(transform, false);
                _ownedCanvas = canvasGo.AddComponent<Canvas>();
                _ownedCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _ownedCanvas.sortingOrder = 45;
                canvasGo.AddComponent<CanvasScaler>();
                _markerParent = canvasGo.GetComponent<RectTransform>();
            }

            bool hasTmpSettings = TMP_Settings.GetSettings() != null;

            for (int i = 0; i < PoolCapacity; i++)
            {
                var rootGo = new GameObject("PingMarker");
                rootGo.transform.SetParent(_markerParent, false);
                var rootRect = rootGo.AddComponent<RectTransform>();
                rootRect.sizeDelta = new Vector2(44f, 44f);
                rootRect.anchorMin = Vector2.zero;
                rootRect.anchorMax = Vector2.zero;
                rootRect.pivot = new Vector2(0.5f, 0.5f);

                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(rootRect, false);
                var iconRect = iconGo.AddComponent<RectTransform>();
                iconRect.sizeDelta = new Vector2(28f, 28f);
                var iconImg = iconGo.AddComponent<Image>();
                iconImg.raycastTarget = false;
                iconImg.sprite = _shapeSprites[0];

                var chevGo = new GameObject("Chevron");
                chevGo.transform.SetParent(rootRect, false);
                var chevRect = chevGo.AddComponent<RectTransform>();
                chevRect.sizeDelta = new Vector2(20f, 20f);
                chevRect.anchoredPosition = new Vector2(0f, 24f);
                var chevImg = chevGo.AddComponent<Image>();
                chevImg.raycastTarget = false;
                chevImg.sprite = _chevronSprite;

                TextMeshProUGUI tmpLabel = null;
                if (hasTmpSettings)
                {
                    var labelGo = new GameObject("Distance");
                    labelGo.transform.SetParent(rootRect, false);
                    var labelRect = labelGo.AddComponent<RectTransform>();
                    labelRect.sizeDelta = new Vector2(72f, 20f);
                    labelRect.anchoredPosition = new Vector2(0f, -24f);
                    tmpLabel = labelGo.AddComponent<TextMeshProUGUI>();
                    tmpLabel.raycastTarget = false;
                    tmpLabel.fontSize = 14f;
                    tmpLabel.alignment = TextAlignmentOptions.Center;
                    int prewarmLen = WriteMetersToCharBuffer(9999, _meterCharBuffer);
                    tmpLabel.SetCharArray(_meterCharBuffer, 0, prewarmLen);
                    tmpLabel.ForceMeshUpdate(true, true);
                }

                rootGo.SetActive(false);

                _slots[i] = new MarkerSlot
                {
                    Active = false,
                    DisplayedMeters = int.MinValue,
                    RootGo = rootGo,
                    RootRect = rootRect,
                    IconImage = iconImg,
                    ChevronRect = chevRect,
                    ChevronImage = chevImg,
                    DistanceLabel = tmpLabel
                };
            }

            _initialized = true;
        }

        private void BuildProceduralSprites()
        {
            for (int i = 0; i < TacticalPingInputMath.SliceCount; i++)
            {
                Texture2D tex = CreateShapeTexture((TacticalPingType)i);
                _shapeTextures[i] = tex;
                _shapeSprites[i] = Sprite.Create(
                    tex,
                    new Rect(0f, 0f, IconTextureSize, IconTextureSize),
                    new Vector2(0.5f, 0.5f),
                    100f);
            }

            _chevronTexture = CreateChevronTexture();
            _chevronSprite = Sprite.Create(
                _chevronTexture,
                new Rect(0f, 0f, IconTextureSize, IconTextureSize),
                new Vector2(0.5f, 0.5f),
                100f);
        }

        private static Texture2D CreateShapeTexture(TacticalPingType type)
        {
            var tex = new Texture2D(IconTextureSize, IconTextureSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (IconTextureSize - 1) * 0.5f;
            for (int y = 0; y < IconTextureSize; y++)
            {
                for (int x = 0; x < IconTextureSize; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    bool filled = EvaluateShapePixel(type, nx, ny);
                    tex.SetPixel(x, y, filled ? Color.white : Color.clear);
                }
            }

            tex.Apply(false, true);
            return tex;
        }

        private static bool EvaluateShapePixel(TacticalPingType type, float nx, float ny)
        {
            float ax = Mathf.Abs(nx);
            float ay = Mathf.Abs(ny);
            float r = Mathf.Sqrt(nx * nx + ny * ny);

            switch (type)
            {
                case TacticalPingType.NeedHelp:
                    // Distinct medical cross
                    return (ax <= 0.25f && ay <= 0.80f) || (ay <= 0.25f && ax <= 0.80f);

                case TacticalPingType.GroupUp:
                    // Hollow/solid diamond chevron
                    return (ax + ay) <= 0.85f && (ax + ay) >= 0.42f;

                case TacticalPingType.PowerRelay:
                    // Lightning bolt silhouette inside hexagonal frame
                    bool hexRing = Mathf.Max(ay, ax * 0.866f + ay * 0.5f) <= 0.88f &&
                                   Mathf.Max(ay, ax * 0.866f + ay * 0.5f) >= 0.64f;
                    bool bolt = (ny > 0f && nx >= -0.15f && nx <= 0.25f - ny * 0.35f) ||
                                (ny <= 0f && nx >= -0.25f - ny * 0.35f && nx <= 0.15f);
                    return hexRing || bolt;

                case TacticalPingType.NeedAmmo:
                    // Three horizontal stacked cartridge bars
                    return ax <= 0.72f && ((ny >= 0.36f && ny <= 0.62f) || (ay <= 0.13f) || (ny <= -0.36f && ny >= -0.62f));

                case TacticalPingType.HighThreat:
                    // Sharp warning triangle
                    return ny >= -0.72f && ny <= 0.82f && ax <= (0.82f - ny) * 0.58f;

                case TacticalPingType.Exfil:
                    // Concentric target ring + center dot
                    return (r <= 0.86f && r >= 0.58f) || r <= 0.24f;

                default:
                    return r <= 0.75f;
            }
        }

        private static Texture2D CreateChevronTexture()
        {
            var tex = new Texture2D(IconTextureSize, IconTextureSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (IconTextureSize - 1) * 0.5f;
            for (int y = 0; y < IconTextureSize; y++)
            {
                for (int x = 0; x < IconTextureSize; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    bool filled = ny >= -0.5f && ny <= 0.85f && Mathf.Abs(nx) <= (0.85f - ny) * 0.7f;
                    tex.SetPixel(x, y, filled ? Color.white : Color.clear);
                }
            }

            tex.Apply(false, true);
            return tex;
        }

        private static int WriteMetersToCharBuffer(int meters, char[] buffer)
        {
            int clamped = meters < 0 ? 0 : (meters > 99999 ? 99999 : meters);
            if (clamped == 0)
            {
                buffer[0] = '0';
                buffer[1] = 'm';
                return 2;
            }

            int digits = 0;
            int value = clamped;
            while (value > 0 && digits < buffer.Length - 1)
            {
                buffer[digits++] = (char)('0' + (value % 10));
                value /= 10;
            }

            for (int i = 0; i < digits / 2; i++)
            {
                char tmp = buffer[i];
                buffer[i] = buffer[digits - 1 - i];
                buffer[digits - 1 - i] = tmp;
            }

            buffer[digits] = 'm';
            return digits + 1;
        }

        private static void DestroySafe(UnityEngine.Object obj)
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
