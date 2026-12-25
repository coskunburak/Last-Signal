using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Tab-held 4-Player Co-op Scoreboard UGUI/TMP overlay (Kills, Headshots, Revives, SP, Ping ms).
    /// Zero-allocation (0 B/frame) steady state via CoopHudStringCache dirty checks and pre-allocated row structs.
    /// Uses New Input System exclusively (Keyboard.current.tabKey).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopScoreboardOverlay : MonoBehaviour
    {
        public const int MaxPlayers = CoopSnapshotCodec.MaxPlayers;

        private static readonly Color PanelBgColor = new Color(0.04f, 0.06f, 0.09f, 0.90f);
        private static readonly Color HeaderBgColor = new Color(0.08f, 0.12f, 0.16f, 0.95f);
        private static readonly Color RowEvenColor = new Color(0.07f, 0.09f, 0.13f, 0.85f);
        private static readonly Color RowOddColor = new Color(0.05f, 0.07f, 0.10f, 0.85f);
        private static readonly Color LocalRowTint = new Color(0.10f, 0.22f, 0.30f, 0.92f);
        private static readonly Color AccentCyan = new Color(0.22f, 0.74f, 0.97f, 1f);
        private static readonly Color AliveGreen = new Color(0.24f, 0.82f, 0.48f, 1f);
        private static readonly Color DownedAmber = new Color(0.96f, 0.62f, 0.18f, 1f);
        private static readonly Color DeadGray = new Color(0.55f, 0.60f, 0.66f, 1f);
        private static readonly Color SpGold = new Color(0.98f, 0.82f, 0.24f, 1f);
        private static readonly Color TextPrimary = new Color(0.93f, 0.96f, 0.99f, 1f);
        private static readonly Color TextMuted = new Color(0.68f, 0.74f, 0.80f, 1f);

        private static readonly string[] PlayerSlotLabels = { "P1", "P2", "P3", "P4" };

        private sealed class ScoreboardRowWidgets
        {
            public Image Background;
            public TMP_Text SlotText;
            public TMP_Text StatusText;
            public TMP_Text KillsText;
            public TMP_Text HeadshotsText;
            public TMP_Text RevivesText;
            public TMP_Text SpText;
            public TMP_Text PingText;

            public string CachedStatus;
            public int CachedKills = int.MinValue;
            public int CachedHeadshots = int.MinValue;
            public int CachedRevives = int.MinValue;
            public int CachedSp = int.MinValue;
            public int CachedPingMs = int.MinValue;
            public bool CachedIsLocal;
            public bool CachedIsRegistered;
        }

        private GameObject _rootPanel;
        private TMP_Text _headerWaveText;
        private int _cachedHeaderWave = int.MinValue;

        private readonly ScoreboardRowWidgets[] _rows = new ScoreboardRowWidgets[MaxPlayers];
        private readonly CoopPlayerVitalReplicatedSlot[] _slotScratch = new CoopPlayerVitalReplicatedSlot[MaxPlayers];
        private CoopHudStringCache _stringCache;
        private bool _isInitialized;
        private bool _externalForceVisible;
        private bool _isVisible;

        public bool IsInitialized => _isInitialized;
        public bool IsVisible => _isVisible;
        public int PlayerRowCount => MaxPlayers;

        public void Initialize(Canvas parentCanvas, CoopHudStringCache stringCache)
        {
            if (_isInitialized && _rootPanel != null)
                return;

            _stringCache = stringCache ?? new CoopHudStringCache();
            Transform parent = parentCanvas != null ? parentCanvas.transform : transform;
            BuildHierarchy(parent);
            _isInitialized = true;
            SetRootActive(false);
        }

        public void SetExternalVisibilityOverride(bool visible)
        {
            _externalForceVisible = visible;
            UpdateVisibility();
        }

        public void SetVisible(bool visible)
        {
            _externalForceVisible = visible;
            SetRootActive(visible);
        }

        private void OnDisable()
        {
            _externalForceVisible = false;
            if (_rootPanel != null)
                _rootPanel.SetActive(false);
            _isVisible = false;
        }

        /// <summary>
        /// Updates scoreboard visibility from New Input System Tab key (unless externally overridden)
        /// and refreshes dirty row cells with zero steady-state allocations.
        /// </summary>
        public void Tick(CoopZombieMatchController match, CoopPlayerController localPlayer, PlayerMatchLedger localLedger)
        {
            if (!_isInitialized)
                return;

            bool tabHeld = Keyboard.current != null && Keyboard.current.tabKey.isPressed;
            bool shouldShow = _externalForceVisible || tabHeld;
            if (shouldShow != _isVisible)
                SetRootActive(shouldShow);

            if (!_isVisible)
                return;

            Refresh(match, localLedger);
        }

        public void Refresh(CoopZombieMatchController match, PlayerMatchLedger localLedger)
        {
            if (!_isInitialized)
                return;

            int wave = match != null ? match.CurrentWave : 0;
            _stringCache.SetWaveDirty(_headerWaveText, ref _cachedHeaderWave, wave);

            int localSlot = match != null ? match.LocalPlayerId.Slot : 1;
            int slotCount = 0;
            CoopReviveNetworkController reviveNet = match != null ? match.ReviveNetworkController : null;
            if (reviveNet != null)
                slotCount = reviveNet.GetAllSlotStates(_slotScratch);

            ICoopPeerRttProvider rttProvider = match != null ? match.Transport as ICoopPeerRttProvider : null;
            CoopEconomyEscrow escrow = match != null ? match.Escrow : null;

            for (int i = 0; i < MaxPlayers; i++)
            {
                ScoreboardRowWidgets row = _rows[i];
                if (row == null)
                    continue;

                byte slotNumber = (byte)(i + 1);
                bool hasReplicated = TryFindSlot(slotCount, slotNumber, out CoopPlayerVitalReplicatedSlot replicated);
                PlayerMatchLedger ledger = null;
                if (escrow != null)
                {
                    escrow.TryGetPlayer(new MatchPlayerId(slotNumber), out ledger);
                }
                else if (slotNumber == localSlot)
                {
                    ledger = localLedger;
                }

                bool registered = hasReplicated || ledger != null;
                bool isLocal = slotNumber == localSlot;

                if (row.CachedIsRegistered != registered || row.CachedIsLocal != isLocal)
                {
                    row.CachedIsRegistered = registered;
                    row.CachedIsLocal = isLocal;
                    row.Background.color = isLocal
                        ? LocalRowTint
                        : (i % 2 == 0 ? RowEvenColor : RowOddColor);
                    row.SlotText.color = isLocal ? AccentCyan : (registered ? TextPrimary : TextMuted);
                }

                if (!registered)
                {
                    _stringCache.SetStaticTextDirty(row.StatusText, ref row.CachedStatus, "EMPTY");
                    row.StatusText.color = TextMuted;
                    _stringCache.SetIntDirty(row.KillsText, ref row.CachedKills, 0);
                    _stringCache.SetIntDirty(row.HeadshotsText, ref row.CachedHeadshots, 0);
                    _stringCache.SetIntDirty(row.RevivesText, ref row.CachedRevives, 0);
                    _stringCache.SetIntDirty(row.SpText, ref row.CachedSp, 0);
                    _stringCache.SetPingDirty(row.PingText, ref row.CachedPingMs, 0);
                    continue;
                }

                string statusLabel;
                Color statusColor;
                if ((hasReplicated && replicated.IsDeadSpectator) || (ledger != null && ledger.IsDead))
                {
                    statusLabel = "DEAD";
                    statusColor = DeadGray;
                }
                else if ((hasReplicated && replicated.IsDowned) || (ledger != null && ledger.IsDowned))
                {
                    statusLabel = (hasReplicated && replicated.IsBeingRevived) ? "REVIVING" : "DOWNED";
                    statusColor = DownedAmber;
                }
                else
                {
                    statusLabel = "ALIVE";
                    statusColor = AliveGreen;
                }

                _stringCache.SetStaticTextDirty(row.StatusText, ref row.CachedStatus, statusLabel);
                row.StatusText.color = statusColor;

                int kills = ledger != null ? ledger.Kills : 0;
                int headshots = ledger != null ? ledger.Headshots : 0;
                int revives = ledger != null ? ledger.Revives : 0;
                int sp = ledger != null ? ledger.SignalPoints : 0;

                int pingMs = ledger != null ? ledger.PingMs : 0;
                if (rttProvider != null && rttProvider.TryGetPeerRttMs(slotNumber, out float rttMs))
                    pingMs = Mathf.RoundToInt(rttMs);

                _stringCache.SetIntDirty(row.KillsText, ref row.CachedKills, kills);
                _stringCache.SetIntDirty(row.HeadshotsText, ref row.CachedHeadshots, headshots);
                _stringCache.SetIntDirty(row.RevivesText, ref row.CachedRevives, revives);
                _stringCache.SetIntDirty(row.SpText, ref row.CachedSp, sp);
                _stringCache.SetPingDirty(row.PingText, ref row.CachedPingMs, pingMs);
            }
        }

        public void GetRowCachedValues(
            int rowIndex,
            out string status,
            out int kills,
            out int headshots,
            out int revives,
            out int sp,
            out int pingMs)
        {
            if (rowIndex < 0 || rowIndex >= MaxPlayers || _rows[rowIndex] == null)
            {
                status = string.Empty;
                kills = 0;
                headshots = 0;
                revives = 0;
                sp = 0;
                pingMs = 0;
                return;
            }

            ScoreboardRowWidgets row = _rows[rowIndex];
            status = row.CachedStatus ?? string.Empty;
            kills = row.CachedKills == int.MinValue ? 0 : row.CachedKills;
            headshots = row.CachedHeadshots == int.MinValue ? 0 : row.CachedHeadshots;
            revives = row.CachedRevives == int.MinValue ? 0 : row.CachedRevives;
            sp = row.CachedSp == int.MinValue ? 0 : row.CachedSp;
            pingMs = row.CachedPingMs == int.MinValue ? 0 : row.CachedPingMs;
        }

        private bool TryFindSlot(int count, byte slotNumber, out CoopPlayerVitalReplicatedSlot found)
        {
            for (int i = 0; i < count; i++)
            {
                if (_slotScratch[i].IsRegistered && _slotScratch[i].PlayerSlot == slotNumber)
                {
                    found = _slotScratch[i];
                    return true;
                }
            }
            found = default;
            return false;
        }

        private void UpdateVisibility()
        {
            bool tabHeld = Keyboard.current != null && Keyboard.current.tabKey.isPressed;
            SetRootActive(_externalForceVisible || tabHeld);
        }

        private void SetRootActive(bool active)
        {
            _isVisible = active;
            if (_rootPanel != null && _rootPanel.activeSelf != active)
                _rootPanel.SetActive(active);
        }

        private void BuildHierarchy(Transform parent)
        {
            _rootPanel = new GameObject("CoopScoreboardOverlay", typeof(RectTransform), typeof(Image));
            _rootPanel.transform.SetParent(parent, false);
            var rootRt = (RectTransform)_rootPanel.transform;
            rootRt.anchorMin = new Vector2(0.5f, 0.5f);
            rootRt.anchorMax = new Vector2(0.5f, 0.5f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.sizeDelta = new Vector2(760f, 300f);
            rootRt.anchoredPosition = new Vector2(0f, 20f);

            var rootBg = _rootPanel.GetComponent<Image>();
            rootBg.color = PanelBgColor;
            rootBg.raycastTarget = false;

            // Top Accent Line
            CreateBar(_rootPanel.transform, "AccentLine", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(0f, 3f), AccentCyan);

            // Title Header
            var titleBar = CreateRect(_rootPanel.transform, "TitleBar", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -4f), new Vector2(0f, 42f));
            var titleBg = titleBar.gameObject.AddComponent<Image>();
            titleBg.color = HeaderBgColor;
            titleBg.raycastTarget = false;

            CreateText(titleBar, "Title", "SQUAD SCOREBOARD  [TAB]", 18, FontStyles.Bold, TextPrimary, TextAlignmentOptions.MidlineLeft, 18f, 380f);
            _headerWaveText = CreateText(titleBar, "WaveHeader", "WAVE 0", 16, FontStyles.Bold, AccentCyan, TextAlignmentOptions.MidlineRight, -18f, 180f, rightAnchored: true);

            // Column Header Row
            var colHeader = CreateRect(_rootPanel.transform, "ColumnHeader", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -48f), new Vector2(0f, 30f));
            CreateColLabel(colHeader, "ColSlot", "SLOT", 18f, 70f, TextAlignmentOptions.MidlineLeft);
            CreateColLabel(colHeader, "ColStatus", "STATUS", 94f, 110f, TextAlignmentOptions.MidlineLeft);
            CreateColLabel(colHeader, "ColKills", "KILLS", 220f, 90f, TextAlignmentOptions.MidlineRight);
            CreateColLabel(colHeader, "ColHeadshots", "HEADSHOTS", 320f, 110f, TextAlignmentOptions.MidlineRight);
            CreateColLabel(colHeader, "ColRevives", "REVIVES", 440f, 90f, TextAlignmentOptions.MidlineRight);
            CreateColLabel(colHeader, "ColSp", "SP", 540f, 100f, TextAlignmentOptions.MidlineRight);
            CreateColLabel(colHeader, "ColPing", "PING", 650f, 90f, TextAlignmentOptions.MidlineRight);

            // 4 Player Rows
            const float rowHeight = 46f;
            const float startY = -82f;
            for (int i = 0; i < MaxPlayers; i++)
            {
                var rowGo = new GameObject($"Row_P{i + 1}", typeof(RectTransform), typeof(Image));
                rowGo.transform.SetParent(_rootPanel.transform, false);
                var rt = (RectTransform)rowGo.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = new Vector2(0f, startY - (i * (rowHeight + 4f)));
                rt.sizeDelta = new Vector2(-16f, rowHeight);

                var bg = rowGo.GetComponent<Image>();
                bg.color = i % 2 == 0 ? RowEvenColor : RowOddColor;
                bg.raycastTarget = false;

                var row = new ScoreboardRowWidgets
                {
                    Background = bg,
                    SlotText = CreateCell(rt, "Slot", PlayerSlotLabels[i], 10f, 70f, 16, FontStyles.Bold, TextPrimary, TextAlignmentOptions.MidlineLeft),
                    StatusText = CreateCell(rt, "Status", "EMPTY", 86f, 110f, 14, FontStyles.Bold, TextMuted, TextAlignmentOptions.MidlineLeft),
                    KillsText = CreateCell(rt, "Kills", "0", 212f, 90f, 16, FontStyles.Bold, TextPrimary, TextAlignmentOptions.MidlineRight),
                    HeadshotsText = CreateCell(rt, "Headshots", "0", 312f, 110f, 16, FontStyles.Bold, TextPrimary, TextAlignmentOptions.MidlineRight),
                    RevivesText = CreateCell(rt, "Revives", "0", 432f, 90f, 16, FontStyles.Bold, TextPrimary, TextAlignmentOptions.MidlineRight),
                    SpText = CreateCell(rt, "SP", "0", 532f, 100f, 16, FontStyles.Bold, SpGold, TextAlignmentOptions.MidlineRight),
                    PingText = CreateCell(rt, "Ping", "0 ms", 642f, 90f, 14, FontStyles.Normal, TextMuted, TextAlignmentOptions.MidlineRight),
                    CachedStatus = "EMPTY",
                    CachedKills = 0,
                    CachedHeadshots = 0,
                    CachedRevives = 0,
                    CachedSp = 0,
                    CachedPingMs = 0
                };
                _rows[i] = row;
            }
        }

        private static RectTransform CreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return rt;
        }

        private static void CreateBar(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta, Color color)
        {
            var rt = CreateRect(parent, name, anchorMin, anchorMax, anchoredPos, sizeDelta);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
        }

        private static TMP_Text CreateText(
            Transform parent,
            string name,
            string initialText,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment,
            float xOffset,
            float width,
            bool rightAnchored = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            if (rightAnchored)
            {
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 0.5f);
            }
            else
            {
                rt.anchorMin = new Vector2(0f, 0f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 0.5f);
            }
            rt.anchoredPosition = new Vector2(xOffset, 0f);
            rt.sizeDelta = new Vector2(width, 0f);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = initialText;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private static void CreateColLabel(Transform parent, string name, string text, float x, float width, TextAlignmentOptions alignment)
        {
            CreateCell(parent, name, text, x, width, 12, FontStyles.Bold, TextMuted, alignment);
        }

        private static TMP_Text CreateCell(
            Transform parent,
            string name,
            string initialText,
            float x,
            float width,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, 0f);
            rt.sizeDelta = new Vector2(width, 0f);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = initialText;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }
    }
}
