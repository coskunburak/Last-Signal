using System;
using System.Collections.Generic;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Cosmetic-only Armory UI &amp; in-match visual applicator (S038 WP-03).
    /// Supports Optic Reticle styles, Weapon Camos (SRP-Batcher compatible via MaterialPropertyBlock),
    /// and Player Titles resolved through CoopPolygonThemeCatalog (D-001) with zero P2W stats.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopArmoryUiController : MonoBehaviour
    {
        private sealed class ArmoryRowWidget
        {
            public string ItemId;
            public GameObject Root;
            public Image Swatch;
            public TMP_Text TitleLabel;
            public TMP_Text RequirementLabel;
            public TMP_Text ActionButtonLabel;
            public Button ActionButton;
            public Button PreviewButton;
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorId = Shader.PropertyToID("_Color");

        private static CoopArmoryUiController _instance;

        [Header("Dependencies (D-001 Theme Indirection)")]
        [SerializeField] private CoopMetaProfileService _profileService;
        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;
        [SerializeField] private string _selectedWeaponId = string.Empty;

        private readonly List<ArmoryCosmeticItem> _categoryBuffer = new List<ArmoryCosmeticItem>(8);
        private readonly List<ArmoryRowWidget> _rowWidgets = new List<ArmoryRowWidget>(8);
        private readonly List<Renderer> _rendererScratch = new List<Renderer>(8);
        private MaterialPropertyBlock _camoMpb;

        private Canvas _armoryCanvas;
        private CanvasScaler _canvasScaler;
        private RectTransform _safeAreaRoot;
        private GameObject _panelRoot;
        private Button _reticleTabBtn;
        private Button _camoTabBtn;
        private Button _titleTabBtn;
        private Button _closeBtn;
        private TMP_Text _headerProfileText;
        private TMP_Text _previewTitleText;
        private TMP_Text _previewDetailText;
        private TMP_Text _statusText;
        private Image _previewSwatch;
        private RectTransform _rowsContainer;

        private Texture2D _whiteTex;
        private Sprite _whiteSprite;
        private bool _uiBuilt;
        private bool _ownsCanvas;
        private bool _subscribedToProfile;
        private float _uiScale = AccessibilityProfileSettings.DefaultUiScale;
        private ColorblindPaletteMode _colorblindMode = ColorblindPaletteMode.Default;

        public static CoopArmoryUiController Instance => _instance;

        public ArmoryCosmeticCategory ActiveCategory { get; private set; } = ArmoryCosmeticCategory.OpticReticle;
        public string PreviewedItemId { get; private set; } = ArmoryCosmeticCatalog.DefaultReticleId;
        public string LastStatusMessage { get; private set; } = string.Empty;
        public bool IsOpen => _panelRoot != null && _panelRoot.activeSelf;
        public CoopPolygonThemeCatalog ThemeCatalog => _themeCatalog;
        public CoopMetaProfileService ProfileService => _profileService;
        public float UiScale => _uiScale;
        public ColorblindPaletteMode ColorblindMode => _colorblindMode;
        public int RenderedRowCount => _rowWidgets.Count;

        public event Action<ArmoryCosmeticItem> CosmeticEquipped;
        public event Action<ArmoryCosmeticItem> CosmeticPreviewed;
        public event Action Closed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        private void Awake()
        {
            if (_instance == null)
                _instance = this;
        }

        private void OnEnable()
        {
            if (_instance == null)
                _instance = this;
            BindProfileServiceEvents();
        }

        private void OnDisable()
        {
            UnbindProfileServiceEvents();
            if (_instance == this)
                _instance = null;
        }

        private void OnDestroy()
        {
            UnbindProfileServiceEvents();
            UnbindUiEvents();
            if (_instance == this)
                _instance = null;

            if (_ownsCanvas && _armoryCanvas != null)
            {
                Destroy(_armoryCanvas.gameObject);
                _armoryCanvas = null;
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

            CosmeticEquipped = null;
            CosmeticPreviewed = null;
            Closed = null;
        }

        public void Initialize(
            CoopMetaProfileService profileService,
            CoopPolygonThemeCatalog themeCatalog = null,
            Transform canvasParent = null)
        {
            if (profileService != null)
                _profileService = profileService;
            else if (_profileService == null)
                _profileService = CoopMetaProfileService.Instance;

            if (themeCatalog != null)
                _themeCatalog = themeCatalog;

            if (_profileService != null)
            {
                _colorblindMode = _profileService.CurrentProfile.Accessibility.ColorblindMode;
                _uiScale = _profileService.CurrentProfile.Accessibility.UiScale;
            }

            EnsureUiBuilt(canvasParent);
            BindProfileServiceEvents();
            RefreshUi();
        }

        public void Open(ArmoryCosmeticCategory initialCategory = ArmoryCosmeticCategory.OpticReticle)
        {
            EnsureUiBuilt(null);
            if (_profileService == null)
                _profileService = CoopMetaProfileService.Instance;
            BindProfileServiceEvents();

            SelectCategory(initialCategory);
            if (_panelRoot != null)
                _panelRoot.SetActive(true);
            RefreshUi();
        }

        public void Close()
        {
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
            Closed?.Invoke();
        }

        public void SelectCategory(ArmoryCosmeticCategory category)
        {
            ActiveCategory = category;
            RefreshUi();
        }

        public void SetSelectedWeaponId(string weaponId)
        {
            _selectedWeaponId = string.IsNullOrWhiteSpace(weaponId) ? string.Empty : weaponId.Trim();
            RefreshUi();
        }

        public void SetUiScale(float scale)
        {
            float sanitized = float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f
                ? AccessibilityProfileSettings.DefaultUiScale
                : Mathf.Clamp(scale, AccessibilityProfileSettings.MinUiScale, AccessibilityProfileSettings.MaxUiScale);
            _uiScale = sanitized;

            if (_canvasScaler != null)
                _canvasScaler.referenceResolution = new Vector2(1920f / sanitized, 1080f / sanitized);
        }

        public void ApplyColorblindPalette(ColorblindPaletteMode mode)
        {
            _colorblindMode =
                (int)mode >= (int)ColorblindPaletteMode.Default && (int)mode <= (int)ColorblindPaletteMode.Tritanopia
                    ? mode
                    : ColorblindPaletteMode.Default;

            if (_uiBuilt)
                RefreshUi();
        }

        public bool TryPreviewItem(string itemId)
        {
            if (!ArmoryCosmeticCatalog.TryGetItem(itemId, out ArmoryCosmeticItem item))
                return false;

            PreviewedItemId = item.Id;
            UpdatePreviewDisplay(item);
            CosmeticPreviewed?.Invoke(item);
            return true;
        }

        public bool TryEquipItem(string itemId, string weaponIdOverride = null)
        {
            CoopMetaProfileService service = ResolveProfileService();
            if (service == null || !ArmoryCosmeticCatalog.TryGetItem(itemId, out ArmoryCosmeticItem item))
                return false;

            string targetWeaponId = weaponIdOverride ?? _selectedWeaponId;
            if (!service.TryEquipCosmetic(item.Id, targetWeaponId))
            {
                SetStatusMessage("Locked: " + item.FormatUnlockRequirement(service.CurrentProfile));
                RefreshUi();
                return false;
            }

            PreviewedItemId = item.Id;
            SetStatusMessage("Equipped " + item.DisplayName + " (Cosmetic Only)");
            RefreshUi();
            CosmeticEquipped?.Invoke(item);
            return true;
        }

        public bool ApplyEquippedCamoToViewModel(CoopWeaponViewModelRig rig, string weaponId = null)
        {
            if (rig == null)
                return false;

            CoopMetaProfileService service = ResolveProfileService();
            string camoId = service != null
                ? service.CurrentProfile.GetEquippedCamoForWeapon(weaponId ?? _selectedWeaponId)
                : ArmoryCosmeticCatalog.DefaultCamoId;

            if (!ArmoryCosmeticCatalog.TryGetItem(camoId, out ArmoryCosmeticItem camoItem))
                ArmoryCosmeticCatalog.TryGetItem(ArmoryCosmeticCatalog.DefaultCamoId, out camoItem);

            Color camoColor = ResolveThemeColor(camoItem != null ? camoItem.ThemeColorKey : "metal");

            _rendererScratch.Clear();
            rig.GetComponentsInChildren(true, _rendererScratch);

            if (string.Equals(camoId, ArmoryCosmeticCatalog.DefaultCamoId, StringComparison.Ordinal))
            {
                for (int i = 0; i < _rendererScratch.Count; i++)
                {
                    Renderer r = _rendererScratch[i];
                    if (r != null)
                        r.SetPropertyBlock(null);
                }
                _rendererScratch.Clear();
                return true;
            }

            if (_camoMpb == null)
                _camoMpb = new MaterialPropertyBlock();

            for (int i = 0; i < _rendererScratch.Count; i++)
            {
                Renderer r = _rendererScratch[i];
                if (r == null)
                    continue;

                _camoMpb.Clear();
                _camoMpb.SetColor(BaseColorId, camoColor);
                _camoMpb.SetColor(LegacyColorId, camoColor);
                r.SetPropertyBlock(_camoMpb);
            }

            _rendererScratch.Clear();
            return true;
        }

        public void GetEquippedReticleVisual(out OpticReticleShape shape, out Color tintColor)
        {
            CoopMetaProfileService service = ResolveProfileService();
            string reticleId = service != null
                ? service.CurrentProfile.EquippedOpticReticleId
                : ArmoryCosmeticCatalog.DefaultReticleId;

            if (!ArmoryCosmeticCatalog.TryGetItem(reticleId, out ArmoryCosmeticItem item))
                ArmoryCosmeticCatalog.TryGetItem(ArmoryCosmeticCatalog.DefaultReticleId, out item);

            shape = item != null ? item.ReticleShape : OpticReticleShape.Dot;

            if (_colorblindMode != ColorblindPaletteMode.Default)
            {
                RgbaColor cb = ArmoryCosmeticCatalog.GetAccessibilityColor(_colorblindMode, AccessibilityUiRole.OpticReticle);
                tintColor = new Color(cb.R, cb.G, cb.B, cb.A);
                return;
            }

            tintColor = ResolveThemeColor(item != null ? item.ThemeColorKey : "cyan");
        }

        public string GetEquippedPlayerTitleText()
        {
            CoopMetaProfileService service = ResolveProfileService();
            string titleId = service != null
                ? service.CurrentProfile.EquippedPlayerTitleId
                : ArmoryCosmeticCatalog.DefaultTitleId;

            if (ArmoryCosmeticCatalog.TryGetItem(titleId, out ArmoryCosmeticItem item) &&
                !string.IsNullOrEmpty(item.TitleDisplayText))
            {
                return item.TitleDisplayText;
            }

            return "SURVIVOR";
        }

        public string GetRowRequirementText(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _rowWidgets.Count || _rowWidgets[rowIndex].RequirementLabel == null)
                return string.Empty;
            return _rowWidgets[rowIndex].RequirementLabel.text;
        }

        public string GetRowItemId(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _rowWidgets.Count)
                return string.Empty;
            return _rowWidgets[rowIndex].ItemId ?? string.Empty;
        }

        public void RefreshUi()
        {
            if (!_uiBuilt)
                return;

            CoopMetaProfileService service = ResolveProfileService();
            MetaProfileData profile = service != null ? service.CurrentProfile : null;

            if (_headerProfileText != null)
            {
                int lvl = profile != null ? profile.AccountLevel : 1;
                long xp = profile != null ? profile.AccountXp : 0L;
                string title = GetEquippedPlayerTitleText();
                _headerProfileText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "ARMORY (COSMETIC ONLY)  |  LVL {0} ({1} XP)  |  [{2}]",
                    lvl,
                    xp,
                    title);
            }

            UpdateTabVisual(_reticleTabBtn, ActiveCategory == ArmoryCosmeticCategory.OpticReticle);
            UpdateTabVisual(_camoTabBtn, ActiveCategory == ArmoryCosmeticCategory.WeaponCamo);
            UpdateTabVisual(_titleTabBtn, ActiveCategory == ArmoryCosmeticCategory.PlayerTitle);

            ArmoryCosmeticCatalog.GetItemsByCategory(ActiveCategory, _categoryBuffer);
            EnsureRowPoolCount(_categoryBuffer.Count);

            for (int i = 0; i < _rowWidgets.Count; i++)
            {
                ArmoryRowWidget row = _rowWidgets[i];
                if (i >= _categoryBuffer.Count)
                {
                    if (row.Root != null)
                        row.Root.SetActive(false);
                    continue;
                }

                ArmoryCosmeticItem item = _categoryBuffer[i];
                row.ItemId = item.Id;
                if (row.Root != null)
                    row.Root.SetActive(true);

                bool unlocked = ArmoryCosmeticCatalog.IsUnlocked(profile, item.Id);
                bool equipped = IsItemEquipped(profile, item);

                if (row.Swatch != null)
                    row.Swatch.color = ResolveDisplayColorForItem(item);

                if (row.TitleLabel != null)
                    row.TitleLabel.text = item.DisplayName;

                if (row.RequirementLabel != null)
                {
                    row.RequirementLabel.text = equipped
                        ? "EQUIPPED (Cosmetic)"
                        : (unlocked ? "Unlocked — Ready to Equip" : item.FormatUnlockRequirement(profile));
                }

                if (row.ActionButtonLabel != null)
                    row.ActionButtonLabel.text = equipped ? "EQUIPPED" : (unlocked ? "EQUIP" : "LOCKED");

                if (row.ActionButton != null)
                    row.ActionButton.interactable = unlocked && !equipped;
            }

            if (ArmoryCosmeticCatalog.TryGetItem(PreviewedItemId, out ArmoryCosmeticItem previewItem))
                UpdatePreviewDisplay(previewItem);
            else if (_categoryBuffer.Count > 0)
                UpdatePreviewDisplay(_categoryBuffer[0]);
        }

        private Color ResolveThemeColor(string themeColorKey)
        {
            if (_themeCatalog != null)
            {
                switch (themeColorKey)
                {
                    case "cyan": return _themeCatalog.PowerActiveCyanColor;
                    case "amber": return _themeCatalog.EmergencyAmberColor;
                    case "overclock_magenta": return _themeCatalog.OverclockMagentaColor;
                    case "exfil_green": return _themeCatalog.ExfilGreenColor;
                    case "concrete": return _themeCatalog.ConcreteColor;
                    case "metal":
                    default:
                        return _themeCatalog.MetalAccentColor;
                }
            }

            switch (themeColorKey)
            {
                case "cyan": return new Color(0.220f, 0.741f, 0.973f, 1f);
                case "amber": return new Color(0.851f, 0.608f, 0.149f, 1f);
                case "overclock_magenta": return new Color(0.753f, 0.267f, 0.898f, 1f);
                case "exfil_green": return new Color(0.180f, 0.780f, 0.440f, 1f);
                case "concrete": return new Color(0.247f, 0.275f, 0.294f, 1f);
                case "metal":
                default:
                    return new Color(0.275f, 0.305f, 0.325f, 1f);
            }
        }

        private Color ResolveDisplayColorForItem(ArmoryCosmeticItem item)
        {
            if (item == null)
                return Color.white;

            if (item.Category == ArmoryCosmeticCategory.OpticReticle && _colorblindMode != ColorblindPaletteMode.Default)
            {
                RgbaColor cb = ArmoryCosmeticCatalog.GetAccessibilityColor(_colorblindMode, AccessibilityUiRole.OpticReticle);
                return new Color(cb.R, cb.G, cb.B, cb.A);
            }

            return ResolveThemeColor(item.ThemeColorKey);
        }

        private bool IsItemEquipped(MetaProfileData profile, ArmoryCosmeticItem item)
        {
            if (profile == null || item == null)
                return false;

            switch (item.Category)
            {
                case ArmoryCosmeticCategory.OpticReticle:
                    return string.Equals(profile.EquippedOpticReticleId, item.Id, StringComparison.Ordinal);
                case ArmoryCosmeticCategory.WeaponCamo:
                    return string.Equals(profile.GetEquippedCamoForWeapon(_selectedWeaponId), item.Id, StringComparison.Ordinal);
                case ArmoryCosmeticCategory.PlayerTitle:
                    return string.Equals(profile.EquippedPlayerTitleId, item.Id, StringComparison.Ordinal);
                default:
                    return false;
            }
        }

        private void UpdatePreviewDisplay(ArmoryCosmeticItem item)
        {
            if (item == null)
                return;

            if (_previewSwatch != null)
                _previewSwatch.color = ResolveDisplayColorForItem(item);

            if (_previewTitleText != null)
                _previewTitleText.text = item.DisplayName;

            if (_previewDetailText != null)
            {
                CoopMetaProfileService service = ResolveProfileService();
                MetaProfileData profile = service != null ? service.CurrentProfile : null;
                string req = item.FormatUnlockRequirement(profile);
                _previewDetailText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Category: {0} | Zero Gameplay Stats | {1}",
                    item.Category,
                    req);
            }
        }

        private void SetStatusMessage(string msg)
        {
            LastStatusMessage = msg ?? string.Empty;
            if (_statusText != null)
                _statusText.text = LastStatusMessage;
        }

        private CoopMetaProfileService ResolveProfileService()
        {
            if (_profileService == null)
                _profileService = CoopMetaProfileService.Instance;
            return _profileService;
        }

        private void BindProfileServiceEvents()
        {
            if (_subscribedToProfile || _profileService == null)
                return;

            _profileService.ProfileUpdated += HandleProfileChanged;
            _profileService.CosmeticLoadoutChanged += HandleProfileChanged;
            _profileService.AccessibilityChanged += HandleAccessibilityChanged;
            _subscribedToProfile = true;
        }

        private void UnbindProfileServiceEvents()
        {
            if (!_subscribedToProfile || _profileService == null)
                return;

            _profileService.ProfileUpdated -= HandleProfileChanged;
            _profileService.CosmeticLoadoutChanged -= HandleProfileChanged;
            _profileService.AccessibilityChanged -= HandleAccessibilityChanged;
            _subscribedToProfile = false;
        }

        private void HandleProfileChanged(MetaProfileData _)
        {
            RefreshUi();
        }

        private void HandleAccessibilityChanged(AccessibilityProfileSettings settings)
        {
            _colorblindMode = settings.ColorblindMode;
            SetUiScale(settings.UiScale);
            RefreshUi();
        }

        private void EnsureUiBuilt(Transform canvasParent)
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

            if (canvasParent == null)
            {
                var canvasGo = new GameObject(
                    "CoopArmoryCanvas",
                    typeof(RectTransform),
                    typeof(Canvas),
                    typeof(CanvasScaler),
                    typeof(GraphicRaycaster));
                canvasGo.transform.SetParent(transform, false);
                _armoryCanvas = canvasGo.GetComponent<Canvas>();
                _armoryCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
                _armoryCanvas.sortingOrder = 125;
                _canvasScaler = canvasGo.GetComponent<CanvasScaler>();
                _canvasScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                _canvasScaler.referenceResolution = new Vector2(1920f / _uiScale, 1080f / _uiScale);
                _canvasScaler.matchWidthOrHeight = 0.5f;
                _ownsCanvas = true;
                canvasParent = _armoryCanvas.transform;
            }
            else
            {
                _armoryCanvas = canvasParent.GetComponentInParent<Canvas>();
                _canvasScaler = _armoryCanvas != null ? _armoryCanvas.GetComponent<CanvasScaler>() : null;
            }

            var safeGo = new GameObject("ArmorySafeArea", typeof(RectTransform));
            safeGo.transform.SetParent(canvasParent, false);
            _safeAreaRoot = (RectTransform)safeGo.transform;
            _safeAreaRoot.anchorMin = Vector2.zero;
            _safeAreaRoot.anchorMax = Vector2.one;
            _safeAreaRoot.offsetMin = new Vector2(24f, 24f);
            _safeAreaRoot.offsetMax = new Vector2(-24f, -24f);

            RectTransform overlay = CreateBox(_safeAreaRoot, "ArmoryModal", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.06f, 0.90f));
            _panelRoot = overlay.gameObject;

            RectTransform card = CreateBox(overlay, "ArmoryCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(960f, 600f), new Color(0.07f, 0.09f, 0.13f, 0.98f));
            _headerProfileText = CreateLabel(card, "Header", "ARMORY (COSMETIC ONLY)", 22f, FontStyles.Bold, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(24f, -20f), new Vector2(-200f, 32f));

            _closeBtn = CreateActionButton(card, "CloseBtn", "CLOSE", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -18f), new Vector2(140f, 36f), Close);

            _reticleTabBtn = CreateActionButton(card, "TabReticles", "OPTIC RETICLES", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -68f), new Vector2(190f, 36f), () => SelectCategory(ArmoryCosmeticCategory.OpticReticle));
            _camoTabBtn = CreateActionButton(card, "TabCamos", "WEAPON CAMOS", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(224f, -68f), new Vector2(190f, 36f), () => SelectCategory(ArmoryCosmeticCategory.WeaponCamo));
            _titleTabBtn = CreateActionButton(card, "TabTitles", "PLAYER TITLES", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(424f, -68f), new Vector2(190f, 36f), () => SelectCategory(ArmoryCosmeticCategory.PlayerTitle));

            RectTransform previewBar = CreateBox(card, "PreviewBar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -118f), new Vector2(-48f, 66f), new Color(0.05f, 0.07f, 0.10f, 1f));
            RectTransform swatchRt = CreateBox(previewBar, "PreviewSwatch", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(40f, 40f), Color.cyan);
            _previewSwatch = swatchRt.GetComponent<Image>();
            _previewTitleText = CreateLabel(previewBar, "PreviewTitle", "Tactical Dot", 17f, FontStyles.Bold, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(68f, -10f), new Vector2(-84f, 24f));
            _previewDetailText = CreateLabel(previewBar, "PreviewDetail", "Cosmetic Only", 13f, FontStyles.Normal, TextAlignmentOptions.Left, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(68f, 10f), new Vector2(-84f, 22f));

            _rowsContainer = CreateBox(card, "RowsContainer", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -64f), new Vector2(-48f, -244f), new Color(0.05f, 0.06f, 0.09f, 0.95f));
            _statusText = CreateLabel(card, "StatusText", "Select a cosmetic item to preview or equip.", 14f, FontStyles.Normal, TextAlignmentOptions.Left, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(24f, 18f), new Vector2(-48f, 26f));

            _panelRoot.SetActive(false);
        }

        private void EnsureRowPoolCount(int desiredCount)
        {
            while (_rowWidgets.Count < desiredCount)
            {
                int idx = _rowWidgets.Count;
                float y = -14f - idx * 66f;
                RectTransform rowRt = CreateBox(
                    _rowsContainer,
                    "ArmoryRow_" + idx.ToString(CultureInfo.InvariantCulture),
                    new Vector2(0f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(0.5f, 1f),
                    new Vector2(0f, y),
                    new Vector2(-24f, 58f),
                    new Color(0.09f, 0.12f, 0.17f, 0.95f));

                RectTransform swatch = CreateBox(rowRt, "Swatch", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 0f), new Vector2(32f, 32f), Color.white);
                TMP_Text title = CreateLabel(rowRt, "Title", string.Empty, 16f, FontStyles.Bold, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(56f, -6f), new Vector2(-340f, 24f));
                TMP_Text req = CreateLabel(rowRt, "Requirement", string.Empty, 13f, FontStyles.Normal, TextAlignmentOptions.Left, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(56f, 6f), new Vector2(-340f, 20f));

                int capturedIdx = idx;
                Button previewBtn = CreateActionButton(rowRt, "PreviewBtn", "PREVIEW", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-156f, 0f), new Vector2(118f, 34f), () =>
                {
                    if (capturedIdx < _rowWidgets.Count)
                        TryPreviewItem(_rowWidgets[capturedIdx].ItemId);
                });
                Button actionBtn = CreateActionButton(rowRt, "EquipBtn", "EQUIP", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(128f, 34f), () =>
                {
                    if (capturedIdx < _rowWidgets.Count)
                        TryEquipItem(_rowWidgets[capturedIdx].ItemId);
                });

                _rowWidgets.Add(new ArmoryRowWidget
                {
                    Root = rowRt.gameObject,
                    Swatch = swatch.GetComponent<Image>(),
                    TitleLabel = title,
                    RequirementLabel = req,
                    ActionButton = actionBtn,
                    ActionButtonLabel = actionBtn.GetComponentInChildren<TMP_Text>(),
                    PreviewButton = previewBtn
                });
            }
        }

        private void UnbindUiEvents()
        {
            if (_reticleTabBtn != null) _reticleTabBtn.onClick.RemoveAllListeners();
            if (_camoTabBtn != null) _camoTabBtn.onClick.RemoveAllListeners();
            if (_titleTabBtn != null) _titleTabBtn.onClick.RemoveAllListeners();
            if (_closeBtn != null) _closeBtn.onClick.RemoveAllListeners();

            for (int i = 0; i < _rowWidgets.Count; i++)
            {
                if (_rowWidgets[i].ActionButton != null)
                    _rowWidgets[i].ActionButton.onClick.RemoveAllListeners();
                if (_rowWidgets[i].PreviewButton != null)
                    _rowWidgets[i].PreviewButton.onClick.RemoveAllListeners();
            }
        }

        private static void UpdateTabVisual(Button btn, bool active)
        {
            if (btn == null) return;
            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = active
                    ? new Color(0.16f, 0.44f, 0.62f, 1f)
                    : new Color(0.12f, 0.16f, 0.21f, 1f);
            }
        }

        private RectTransform CreateBox(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var img = go.GetComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = color;
            return rt;
        }

        private TMP_Text CreateLabel(Transform parent, string name, string text, float size, FontStyles style, TextAlignmentOptions align, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(anchorMin.x, anchorMin.y);
            rt.anchoredPosition = pos;
            rt.sizeDelta = sizeDelta;
            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = new Color(0.94f, 0.96f, 0.98f, 1f);
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private Button CreateActionButton(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Action onClick)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var img = go.GetComponent<Image>();
            img.sprite = _whiteSprite;
            img.color = new Color(0.14f, 0.19f, 0.25f, 1f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            TMP_Text txt = CreateLabel(go.transform, "Label", label, 14f, FontStyles.Bold, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            txt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return btn;
        }
    }
}
