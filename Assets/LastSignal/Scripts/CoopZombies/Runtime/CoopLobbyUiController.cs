using System;
using System.Collections.Generic;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if LS_HAS_NGO
using Unity.Collections;
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    public enum CoopLobbyErrorCode : byte
    {
        None = 0,
        BalanceChecksumMismatch = 1,
        ProtocolVersionMismatch = 2,
        MapIdMismatch = 3,
        MatchFull = 4,
        LobbyNotFound = 5,
        InvalidRoomCode = 6,
        SteamUnavailable = 7,
        DisconnectedFromHost = 8,
        Unknown = 9
    }

    public readonly struct CoopLobbyRejectionModalState
    {
        public bool IsVisible { get; }
        public CoopLobbyErrorCode ErrorCode { get; }
        public string LocalizationKey { get; }
        public string Title { get; }
        public string Message { get; }
        public string LocalChecksumPreview { get; }
        public string RemoteChecksumPreview { get; }

        public CoopLobbyRejectionModalState(
            bool isVisible,
            CoopLobbyErrorCode errorCode,
            string localizationKey,
            string title,
            string message,
            string localChecksumPreview,
            string remoteChecksumPreview)
        {
            IsVisible = isVisible;
            ErrorCode = errorCode;
            LocalizationKey = localizationKey ?? string.Empty;
            Title = title ?? string.Empty;
            Message = message ?? string.Empty;
            LocalChecksumPreview = localChecksumPreview ?? string.Empty;
            RemoteChecksumPreview = remoteChecksumPreview ?? string.Empty;
        }

        public static CoopLobbyRejectionModalState Hidden()
        {
            return new CoopLobbyRejectionModalState(
                false,
                CoopLobbyErrorCode.None,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty,
                string.Empty);
        }
    }

    public struct CoopLobbyMemberSlotState
    {
        public bool Occupied;
        public int PlayerSlot;
        public ulong ClientId;
        public string DisplayName;
        public bool IsHost;
        public bool IsReady;
        public ArenaMapId VotedMap;
    }

    public readonly struct CoopLobbyMatchLaunchConfig
    {
        public bool IsSolo { get; }
        public ArenaMapId SelectedMap { get; }
        public string SceneName { get; }
        public bool HardcoreFriendlyFireEnabled { get; }
        public int PlayerCount { get; }
        public string BalanceChecksum { get; }

        public CoopLobbyMatchLaunchConfig(
            bool isSolo,
            ArenaMapId selectedMap,
            string sceneName,
            bool hardcoreFriendlyFireEnabled,
            int playerCount,
            string balanceChecksum)
        {
            IsSolo = isSolo;
            SelectedMap = selectedMap;
            SceneName = string.IsNullOrWhiteSpace(sceneName) ? "CZ_Arena_AshCreek" : sceneName.Trim();
            HardcoreFriendlyFireEnabled = hardcoreFriendlyFireEnabled;
            PlayerCount = Math.Max(1, Math.Min(4, playerCount));
            BalanceChecksum = balanceChecksum ?? string.Empty;
        }
    }

    /// <summary>
    /// S037 WP-02 &amp; WP-03 Controller:
    /// Manages 1P Solo setup and 1-4P Co-op Lobby Room (Map Vote/Selector, Ready-Up toggles,
    /// Host-authoritative Hardcore Friendly-Fire mutator, #if LS_HAS_NGO CustomMessaging sync,
    /// and BalanceCatalog SHA-256 Checksum Handshake + localized rejection modal).
    /// </summary>
    public sealed class CoopLobbyUiController : MonoBehaviour
    {
        public const int MaxPlayers = 4;
        private const string LobbyStateChannelName = "LastSignal.LobbyStateV1";
        private const int LobbyStateFrameBytes = 1 + 1 + 1 + 1 + (MaxPlayers * 12); // 52 bytes fixed
        private const int LobbyRequestFrameBytes = 4;
        private const byte ReqToggleReady = 1;
        private const byte ReqCastMapVote = 2;

        public static CoopLobbyMatchLaunchConfig ActiveLaunchConfig { get; private set; } =
            new CoopLobbyMatchLaunchConfig(true, ArenaMapId.AshCreek, "CZ_Arena_AshCreek", false, 1, string.Empty);

        public static bool IsHardcoreFriendlyFireActive => ActiveLaunchConfig.HardcoreFriendlyFireEnabled;

        [Header("Dependencies (Cached in Awake)")]
        [SerializeField] private CoopNetworkBootstrap _networkBootstrap;
        [SerializeField] private SteamLobbyManager _steamLobbyManager;
        [SerializeField] private CoopArenaMapCatalog _mapCatalog;
        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        private readonly CoopLobbyMemberSlotState[] _slots = new CoopLobbyMemberSlotState[MaxPlayers];
        private readonly int[] _mapVoteTallyScratch = new int[3];
        private readonly byte[] _txLobbyStateBuffer = new byte[LobbyStateFrameBytes];
        private byte[] _rxScratchBuffer = new byte[LobbyStateFrameBytes];
        private readonly byte[] _txRequestBuffer = new byte[LobbyRequestFrameBytes];
#if LS_HAS_NGO
        private readonly List<ulong> _remoteClientIdsScratch = new List<ulong>(MaxPlayers);
        private NetworkManager _boundNgoManager;
#endif

        private string _localBalanceChecksum = string.Empty;
        private bool _initialized;
        private bool _bootstrapEventsBound;
        private bool _steamEventsBound;
        private bool _ngoMessagingBound;

        private GameObject _lobbyPanelRoot;
        private GameObject _modalOverlayRoot;
        private TMP_Text _lobbyHeaderText;
        private TMP_Text _roomCodeText;
        private TMP_Text _selectedMapText;
        private TMP_Text _checksumBadgeText;
        private readonly TMP_Text[] _slotCardsText = new TMP_Text[MaxPlayers];
        private Button _readyButton;
        private TMP_Text _readyButtonText;
        private Toggle _friendlyFireToggle;
        private Button _launchMatchButton;
        private Button _leaveLobbyButton;
        private readonly Button[] _mapVoteButtons = new Button[3];
        private TMP_Text _modalTitleText;
        private TMP_Text _modalBodyText;
        private TMP_Text _modalChecksumText;
        private Button _modalDismissButton;
        private Sprite _whiteSprite;
        private bool _uiBuilt;
        private bool _suppressUiCallbacks;

        private Action _onLeaveLobbyRequested;
        private Action _onLaunchMatchRequested;

        public bool IsLobbyRoomVisible => _lobbyPanelRoot != null && _lobbyPanelRoot.activeSelf;
        public bool IsSoloMode { get; private set; } = true;
        public bool IsLocalHost { get; private set; } = true;
        public int LocalPlayerSlot { get; private set; } = 1;
        public ArenaMapId SelectedMap { get; private set; } = ArenaMapId.AshCreek;
        public bool HardcoreFriendlyFireEnabled { get; private set; }
        public string ActiveRoomCode { get; private set; } = string.Empty;
        public string LocalBalanceChecksum => _localBalanceChecksum;
        public CoopLobbyRejectionModalState RejectionModalState { get; private set; } = CoopLobbyRejectionModalState.Hidden();
        public bool IsRejectionModalVisible => RejectionModalState.IsVisible;

        public int OccupiedPlayerCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (_slots[i].Occupied)
                        count++;
                }
                return count;
            }
        }

        public bool AreAllOccupiedPlayersReady
        {
            get
            {
                int occupied = 0;
                for (int i = 0; i < _slots.Length; i++)
                {
                    if (!_slots[i].Occupied)
                        continue;
                    occupied++;
                    if (!_slots[i].IsReady)
                        return false;
                }
                return occupied > 0;
            }
        }

        public bool CanLaunchMatch => IsLocalHost && OccupiedPlayerCount >= 1 && (IsSoloMode || AreAllOccupiedPlayersReady);

        public event Action LobbyStateChanged;
        public event Action<CoopLobbyRejectionModalState> RejectionModalShown;
        public event Action RejectionModalDismissed;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            BindBootstrapAndSteamEvents();
        }

        private void OnDisable()
        {
            UnbindBootstrapAndSteamEvents();
            UnbindNetworkEvents();
        }

        private void OnDestroy()
        {
            UnbindBootstrapAndSteamEvents();
            UnbindNetworkEvents();
            UnbindUiEvents();

            LobbyStateChanged = null;
            RejectionModalShown = null;
            RejectionModalDismissed = null;

            if (_whiteSprite != null)
            {
                if (_whiteSprite.texture != null)
                    Destroy(_whiteSprite.texture);
                Destroy(_whiteSprite);
                _whiteSprite = null;
            }
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            _localBalanceChecksum = BalanceCatalog.CreateDefaultV2().ComputeChecksum().Hex;

            if (_networkBootstrap == null)
                _networkBootstrap = GetComponent<CoopNetworkBootstrap>() ?? CoopNetworkBootstrap.Instance;
            if (_steamLobbyManager == null)
                _steamLobbyManager = GetComponent<SteamLobbyManager>() ?? FindAnyObjectByType<SteamLobbyManager>();

            ResetSlotsInternal();
        }

        public void ConfigureDependencies(
            CoopNetworkBootstrap networkBootstrap,
            SteamLobbyManager steamLobbyManager,
            CoopArenaMapCatalog mapCatalog = null,
            CoopPolygonThemeCatalog themeCatalog = null)
        {
            if (networkBootstrap != null && networkBootstrap != _networkBootstrap)
            {
                UnbindBootstrapAndSteamEvents();
                _networkBootstrap = networkBootstrap;
            }

            if (steamLobbyManager != null && steamLobbyManager != _steamLobbyManager)
            {
                UnbindBootstrapAndSteamEvents();
                _steamLobbyManager = steamLobbyManager;
            }

            if (mapCatalog != null)
                _mapCatalog = mapCatalog;
            if (themeCatalog != null)
                _themeCatalog = themeCatalog;

            EnsureInitialized();
            if (isActiveAndEnabled)
                BindBootstrapAndSteamEvents();
        }

        public void SetCallbacks(Action onLaunchMatchRequested, Action onLeaveLobbyRequested)
        {
            _onLaunchMatchRequested = onLaunchMatchRequested;
            _onLeaveLobbyRequested = onLeaveLobbyRequested;
        }

        public void BuildOrBindUi(Transform parentCanvasRoot)
        {
            EnsureInitialized();
            if (_uiBuilt || parentCanvasRoot == null)
                return;

            _uiBuilt = true;
            if (_whiteSprite == null)
            {
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                _whiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            }

            // Lobby Room Panel
            _lobbyPanelRoot = CreateBox(
                parentCanvasRoot,
                "CoopLobbyRoomPanel",
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                new Vector2(1040f, 620f),
                new Color(0.06f, 0.08f, 0.11f, 0.96f)).gameObject;

            _lobbyHeaderText = CreateLabel(
                _lobbyPanelRoot.transform,
                "LobbyHeader",
                "CO-OP LOBBY ROOM (1-4P)",
                24f,
                FontStyles.Bold,
                TextAlignmentOptions.Left,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(28f, -24f),
                new Vector2(520f, 34f));

            _roomCodeText = CreateLabel(
                _lobbyPanelRoot.transform,
                "RoomCodeLabel",
                "ROOM CODE: LOCAL",
                16f,
                FontStyles.Bold,
                TextAlignmentOptions.Right,
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-28f, -28f),
                new Vector2(360f, 28f));

            _checksumBadgeText = CreateLabel(
                _lobbyPanelRoot.transform,
                "ChecksumLabel",
                "BALANCE SHA-256: " + FormatShortChecksum(_localBalanceChecksum),
                12f,
                FontStyles.Normal,
                TextAlignmentOptions.Left,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(28f, -58f),
                new Vector2(520f, 22f));

            // 4 Squad Slot Cards
            for (int i = 0; i < MaxPlayers; i++)
            {
                float y = -104f - (i * 86f);
                RectTransform card = CreateBox(
                    _lobbyPanelRoot.transform,
                    "SlotCard_" + (i + 1).ToString(CultureInfo.InvariantCulture),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(28f, y),
                    new Vector2(520f, 74f),
                    new Color(0.10f, 0.13f, 0.18f, 0.95f));

                _slotCardsText[i] = CreateLabel(
                    card,
                    "SlotText",
                    "SLOT P" + (i + 1).ToString(CultureInfo.InvariantCulture) + " — OPEN",
                    16f,
                    FontStyles.Bold,
                    TextAlignmentOptions.Left,
                    Vector2.zero,
                    Vector2.one,
                    new Vector2(18f, 0f),
                    new Vector2(-36f, 0f));
                _slotCardsText[i].rectTransform.pivot = new Vector2(0.5f, 0.5f);
            }

            // Right Side: Map Vote / Mutator / Ready Controls
            RectTransform rightPanel = CreateBox(
                _lobbyPanelRoot.transform,
                "LobbySettingsPanel",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-28f, -104f),
                new Vector2(440f, 332f),
                new Color(0.08f, 0.11f, 0.15f, 0.95f));

            _selectedMapText = CreateLabel(
                rightPanel,
                "SelectedMapLabel",
                "ACTIVE MAP: ASH CREEK",
                17f,
                FontStyles.Bold,
                TextAlignmentOptions.Left,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(18f, -20f),
                new Vector2(-36f, 28f));

            _mapVoteButtons[0] = CreateButton(rightPanel, "VoteAshCreekBtn", "VOTE: ASH CREEK", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -64f), new Vector2(404f, 40f), () => CastMapVote(ArenaMapId.AshCreek));
            _mapVoteButtons[1] = CreateButton(rightPanel, "VotePineRidgeBtn", "VOTE: PINE RIDGE MILL", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -112f), new Vector2(404f, 40f), () => CastMapVote(ArenaMapId.PineRidgeMill));
            _mapVoteButtons[2] = CreateButton(rightPanel, "VoteBlackwaterBtn", "VOTE: BLACKWATER CLINIC", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -160f), new Vector2(404f, 40f), () => CastMapVote(ArenaMapId.BlackwaterClinic));

            // Hardcore Friendly-Fire Toggle (Host-authoritative)
            CreateLabel(
                rightPanel,
                "FriendlyFireLabel",
                "Hardcore Friendly-Fire (Host Only)",
                15f,
                FontStyles.Normal,
                TextAlignmentOptions.Left,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(18f, -226f),
                new Vector2(310f, 28f));

            _friendlyFireToggle = CreateToggle(
                rightPanel,
                "FriendlyFireToggle",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-18f, -224f),
                new Vector2(58f, 28f),
                OnFriendlyFireToggleChanged);

            _readyButton = CreateButton(
                rightPanel,
                "ReadyToggleBtn",
                "READY UP",
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(18f, 18f),
                new Vector2(-36f, 46f),
                () => ToggleLocalReady());
            _readyButtonText = _readyButton.GetComponentInChildren<TMP_Text>();

            // Bottom Action Bar
            _leaveLobbyButton = CreateButton(
                _lobbyPanelRoot.transform,
                "LeaveLobbyBtn",
                "LEAVE LOBBY",
                new Vector2(0f, 0f),
                new Vector2(0f, 0f),
                new Vector2(28f, 24f),
                new Vector2(220f, 48f),
                () => _onLeaveLobbyRequested?.Invoke());

            _launchMatchButton = CreateButton(
                _lobbyPanelRoot.transform,
                "LaunchMatchBtn",
                "DEPLOY TO ARENA",
                new Vector2(1f, 0f),
                new Vector2(1f, 0f),
                new Vector2(-28f, 24f),
                new Vector2(280f, 48f),
                () => _onLaunchMatchRequested?.Invoke());

            _lobbyPanelRoot.SetActive(false);

            // Localized Rejection Modal Overlay (WP-03)
            _modalOverlayRoot = CreateBox(
                parentCanvasRoot,
                "ChecksumRejectionModal",
                Vector2.zero,
                Vector2.one,
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                Vector2.zero,
                new Color(0.02f, 0.02f, 0.03f, 0.88f)).gameObject;

            RectTransform modalCard = CreateBox(
                _modalOverlayRoot.transform,
                "ModalCard",
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                new Vector2(680f, 320f),
                new Color(0.11f, 0.07f, 0.08f, 0.98f));

            _modalTitleText = CreateLabel(
                modalCard,
                "ModalTitle",
                "CONNECTION REJECTED",
                22f,
                FontStyles.Bold,
                TextAlignmentOptions.Center,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(24f, -26f),
                new Vector2(-48f, 34f));

            _modalBodyText = CreateLabel(
                modalCard,
                "ModalMessage",
                string.Empty,
                16f,
                FontStyles.Normal,
                TextAlignmentOptions.Center,
                new Vector2(0f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(28f, 16f),
                new Vector2(-56f, 110f));
            _modalBodyText.textWrappingMode = TextWrappingModes.Normal;

            _modalChecksumText = CreateLabel(
                modalCard,
                "ModalChecksumPreview",
                string.Empty,
                13f,
                FontStyles.Normal,
                TextAlignmentOptions.Center,
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(28f, 84f),
                new Vector2(-56f, 32f));

            _modalDismissButton = CreateButton(
                modalCard,
                "ModalDismissBtn",
                "OK",
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(0f, 22f),
                new Vector2(200f, 44f),
                DismissRejectionModal);

            _modalOverlayRoot.SetActive(false);
            RefreshUiVisuals();
        }

        public void ShowLobbyRoom()
        {
            if (_lobbyPanelRoot != null)
                _lobbyPanelRoot.SetActive(true);
            RefreshUiVisuals();
        }

        public void HideLobbyRoom()
        {
            if (_lobbyPanelRoot != null)
                _lobbyPanelRoot.SetActive(false);
        }

        public void ConfigureSoloSession(ArenaMapId map, bool hardcoreFriendlyFire = false)
        {
            EnsureInitialized();
            ResetSlotsInternal();

            IsSoloMode = true;
            IsLocalHost = true;
            LocalPlayerSlot = 1;
            SelectedMap = map;
            HardcoreFriendlyFireEnabled = hardcoreFriendlyFire;
            ActiveRoomCode = "SOLO";

            _slots[0] = new CoopLobbyMemberSlotState
            {
                Occupied = true,
                PlayerSlot = 1,
                ClientId = 0UL,
                DisplayName = "P1 (SOLO)",
                IsHost = true,
                IsReady = true,
                VotedMap = map
            };

            PublishLaunchConfig();
            RefreshUiVisuals();
            LobbyStateChanged?.Invoke();
        }

        public void EnterHostLobby(string roomCode, ArenaMapId initialMap = ArenaMapId.AshCreek)
        {
            EnsureInitialized();
            ResetSlotsInternal();

            IsSoloMode = false;
            IsLocalHost = true;
            LocalPlayerSlot = 1;
            SelectedMap = initialMap;
            HardcoreFriendlyFireEnabled = false;
            ActiveRoomCode = string.IsNullOrWhiteSpace(roomCode) ? "LOCAL" : roomCode.Trim();

            ulong hostClientId = 0UL;
#if LS_HAS_NGO
            if (_networkBootstrap != null && _networkBootstrap.NetworkManager != null)
                hostClientId = NetworkManager.ServerClientId;
#endif

            _slots[0] = new CoopLobbyMemberSlotState
            {
                Occupied = true,
                PlayerSlot = 1,
                ClientId = hostClientId,
                DisplayName = "P1 (HOST)",
                IsHost = true,
                IsReady = false,
                VotedMap = initialMap
            };

            BindNetworkEvents();
            PublishLaunchConfig();
            RefreshUiVisuals();
            BroadcastLobbyStateIfHost();
            LobbyStateChanged?.Invoke();
        }

        public void EnterClientLobby(ulong localClientId, int assignedSlot, string roomCode)
        {
            EnsureInitialized();
            ResetSlotsInternal();

            int safeSlot = Mathf.Clamp(assignedSlot, 1, MaxPlayers);
            IsSoloMode = false;
            IsLocalHost = false;
            LocalPlayerSlot = safeSlot;
            ActiveRoomCode = string.IsNullOrWhiteSpace(roomCode) ? "REMOTE" : roomCode.Trim();

            _slots[safeSlot - 1] = new CoopLobbyMemberSlotState
            {
                Occupied = true,
                PlayerSlot = safeSlot,
                ClientId = localClientId,
                DisplayName = "P" + safeSlot.ToString(CultureInfo.InvariantCulture),
                IsHost = false,
                IsReady = false,
                VotedMap = SelectedMap
            };

            BindNetworkEvents();
            PublishLaunchConfig();
            RefreshUiVisuals();
            LobbyStateChanged?.Invoke();
        }

        public void ResetLobbyState()
        {
            EnsureInitialized();
            ResetSlotsInternal();
            IsSoloMode = true;
            IsLocalHost = true;
            LocalPlayerSlot = 1;
            SelectedMap = ArenaMapId.AshCreek;
            HardcoreFriendlyFireEnabled = false;
            ActiveRoomCode = string.Empty;
            DismissRejectionModal();
            PublishLaunchConfig();
            RefreshUiVisuals();
            LobbyStateChanged?.Invoke();
        }

        public CoopLobbyMemberSlotState GetSlotState(int playerSlot)
        {
            if (playerSlot < 1 || playerSlot > MaxPlayers)
                return default;
            return _slots[playerSlot - 1];
        }

        public void SetSlotOccupiedForLobby(int playerSlot, ulong clientId, bool isHost, string displayName = null)
        {
            if (playerSlot < 1 || playerSlot > MaxPlayers)
                return;

            int idx = playerSlot - 1;
            _slots[idx] = new CoopLobbyMemberSlotState
            {
                Occupied = true,
                PlayerSlot = playerSlot,
                ClientId = clientId,
                DisplayName = string.IsNullOrWhiteSpace(displayName)
                    ? ("P" + playerSlot.ToString(CultureInfo.InvariantCulture) + (isHost ? " (HOST)" : string.Empty))
                    : displayName.Trim(),
                IsHost = isHost,
                IsReady = false,
                VotedMap = SelectedMap
            };

            PublishLaunchConfig();
            RefreshUiVisuals();
            BroadcastLobbyStateIfHost();
            LobbyStateChanged?.Invoke();
        }

        public void ClearSlotForLobby(int playerSlot)
        {
            if (playerSlot < 1 || playerSlot > MaxPlayers)
                return;

            int idx = playerSlot - 1;
            _slots[idx] = new CoopLobbyMemberSlotState
            {
                Occupied = false,
                PlayerSlot = playerSlot,
                ClientId = 0UL,
                DisplayName = string.Empty,
                IsHost = false,
                IsReady = false,
                VotedMap = ArenaMapId.AshCreek
            };

            RecomputeMapVoteWinner();
            PublishLaunchConfig();
            RefreshUiVisuals();
            BroadcastLobbyStateIfHost();
            LobbyStateChanged?.Invoke();
        }

        public bool ToggleLocalReady()
        {
            EnsureInitialized();
            if (LocalPlayerSlot < 1 || LocalPlayerSlot > MaxPlayers)
                return false;

            bool targetReady = !_slots[LocalPlayerSlot - 1].IsReady;
            if (IsLocalHost || IsSoloMode)
                return SetSlotReady(LocalPlayerSlot, targetReady);

            SendClientLobbyRequest(ReqToggleReady, (byte)LocalPlayerSlot, targetReady ? (byte)1 : (byte)0);
            _slots[LocalPlayerSlot - 1].IsReady = targetReady;
            RefreshUiVisuals();
            LobbyStateChanged?.Invoke();
            return true;
        }

        public bool SetSlotReady(int playerSlot, bool ready)
        {
            if (playerSlot < 1 || playerSlot > MaxPlayers)
                return false;

            int idx = playerSlot - 1;
            if (!_slots[idx].Occupied)
                return false;

            _slots[idx].IsReady = ready;
            RefreshUiVisuals();
            BroadcastLobbyStateIfHost();
            LobbyStateChanged?.Invoke();
            return true;
        }

        public void CastMapVote(ArenaMapId map)
        {
            EnsureInitialized();
            if (IsLocalHost || IsSoloMode)
            {
                SetSlotMapVote(LocalPlayerSlot, map);
                return;
            }

            if (LocalPlayerSlot >= 1 && LocalPlayerSlot <= MaxPlayers)
                _slots[LocalPlayerSlot - 1].VotedMap = map;

            SendClientLobbyRequest(ReqCastMapVote, (byte)LocalPlayerSlot, (byte)map);
            RefreshUiVisuals();
            LobbyStateChanged?.Invoke();
        }

        public bool SetSlotMapVote(int playerSlot, ArenaMapId map)
        {
            if (playerSlot < 1 || playerSlot > MaxPlayers)
                return false;

            int idx = playerSlot - 1;
            if (!_slots[idx].Occupied)
                return false;

            _slots[idx].VotedMap = map;
            RecomputeMapVoteWinner();
            _steamLobbyManager?.SetActiveMapId(ResolveMapIdToken(SelectedMap));
            PublishLaunchConfig();
            RefreshUiVisuals();
            BroadcastLobbyStateIfHost();
            LobbyStateChanged?.Invoke();
            return true;
        }

        public bool SetSelectedMap(ArenaMapId map)
        {
            if (!IsLocalHost && !IsSoloMode)
                return false;

            SelectedMap = map;
            if (LocalPlayerSlot >= 1 && LocalPlayerSlot <= MaxPlayers && _slots[LocalPlayerSlot - 1].Occupied)
                _slots[LocalPlayerSlot - 1].VotedMap = map;

            _steamLobbyManager?.SetActiveMapId(ResolveMapIdToken(SelectedMap));
            PublishLaunchConfig();
            RefreshUiVisuals();
            BroadcastLobbyStateIfHost();
            LobbyStateChanged?.Invoke();
            return true;
        }

        public bool SetHardcoreFriendlyFire(bool enabled)
        {
            if (!IsLocalHost && !IsSoloMode)
            {
                Debug.LogWarning("[CoopLobbyUiController] Non-host attempted to change Hardcore Friendly-Fire mutator; rejected.");
                return false;
            }

            HardcoreFriendlyFireEnabled = enabled;
            PublishLaunchConfig();
            RefreshUiVisuals();
            BroadcastLobbyStateIfHost();
            LobbyStateChanged?.Invoke();
            return true;
        }

        public CoopLobbyMatchLaunchConfig BuildLaunchConfig()
        {
            string sceneName = ResolveSceneName(SelectedMap);
            int count = Math.Max(1, OccupiedPlayerCount);
            return new CoopLobbyMatchLaunchConfig(
                IsSoloMode,
                SelectedMap,
                sceneName,
                HardcoreFriendlyFireEnabled,
                count,
                _localBalanceChecksum);
        }

        public bool ValidateRemoteHandshake(
            string remoteBalanceChecksum,
            ushort remoteProtocolVersion = CoopConnectionApprovalCodec.CurrentProtocolVersion,
            string remoteBuildTag = CoopConnectionApprovalCodec.DefaultBuildTag)
        {
            EnsureInitialized();
            string cleanRemote = string.IsNullOrWhiteSpace(remoteBalanceChecksum)
                ? string.Empty
                : remoteBalanceChecksum.Trim().ToLowerInvariant();

            if (remoteProtocolVersion != CoopConnectionApprovalCodec.CurrentProtocolVersion ||
                (!string.IsNullOrEmpty(remoteBuildTag) &&
                 !string.Equals(remoteBuildTag.Trim(), CoopConnectionApprovalCodec.DefaultBuildTag, StringComparison.Ordinal)))
            {
                TeardownPartialClientSession();
                ShowRejectionModal(
                    CoopLobbyErrorCode.ProtocolVersionMismatch,
                    "UI.LOBBY.ERR_PROTOCOL_MISMATCH",
                    "ProtocolMismatch",
                    cleanRemote);
                return false;
            }

            if (cleanRemote.Length != 64 ||
                !string.Equals(cleanRemote, _localBalanceChecksum, StringComparison.OrdinalIgnoreCase))
            {
                TeardownPartialClientSession();
                ShowRejectionModal(
                    CoopLobbyErrorCode.BalanceChecksumMismatch,
                    "UI.LOBBY.ERR_CHECKSUM_MISMATCH",
                    "BalanceChecksumMismatch",
                    cleanRemote);
                return false;
            }

            return true;
        }

        public void ShowRejectionModal(
            CoopLobbyErrorCode errorCode,
            string localizationKey,
            string diagnosticDetail = null,
            string remoteChecksum = null)
        {
            EnsureInitialized();
            string resolvedKey = string.IsNullOrWhiteSpace(localizationKey)
                ? ResolveLocalizationKey(errorCode)
                : localizationKey.Trim();

            string title = ResolveLocalizedTitle(errorCode);
            string body = ResolveLocalizedBody(errorCode, diagnosticDetail);

            RejectionModalState = new CoopLobbyRejectionModalState(
                isVisible: true,
                errorCode: errorCode,
                localizationKey: resolvedKey,
                title: title,
                message: body,
                localChecksumPreview: FormatShortChecksum(_localBalanceChecksum),
                remoteChecksumPreview: FormatShortChecksum(remoteChecksum));

            RefreshRejectionModalUi();
            RejectionModalShown?.Invoke(RejectionModalState);
        }

        public void DismissRejectionModal()
        {
            if (!RejectionModalState.IsVisible)
            {
                if (_modalOverlayRoot != null)
                    _modalOverlayRoot.SetActive(false);
                return;
            }

            RejectionModalState = CoopLobbyRejectionModalState.Hidden();
            if (_modalOverlayRoot != null)
                _modalOverlayRoot.SetActive(false);

            RejectionModalDismissed?.Invoke();
        }

        public void BindNetworkEvents()
        {
#if LS_HAS_NGO
            if (_ngoMessagingBound)
                return;

            NetworkManager nm = _networkBootstrap != null ? _networkBootstrap.NetworkManager : NetworkManager.Singleton;
            if (nm == null || !nm.IsListening || nm.CustomMessagingManager == null)
                return;

            nm.CustomMessagingManager.RegisterNamedMessageHandler(LobbyStateChannelName, HandleNamedLobbyMessage);
            _boundNgoManager = nm;
            _ngoMessagingBound = true;
#endif
        }

        public void UnbindNetworkEvents()
        {
#if LS_HAS_NGO
            if (!_ngoMessagingBound)
                return;

            if (_boundNgoManager != null && _boundNgoManager.CustomMessagingManager != null)
                _boundNgoManager.CustomMessagingManager.UnregisterNamedMessageHandler(LobbyStateChannelName);

            _boundNgoManager = null;
            _ngoMessagingBound = false;
#endif
        }

        private void BindBootstrapAndSteamEvents()
        {
            if (!_bootstrapEventsBound && _networkBootstrap != null)
            {
                _networkBootstrap.ClientApprovedAndAssignedSlot += HandleBootstrapClientApproved;
                _networkBootstrap.ClientRejected += HandleBootstrapClientRejected;
                _networkBootstrap.ClientDisconnected += HandleBootstrapClientDisconnected;
                _networkBootstrap.SessionStateChanged += HandleBootstrapSessionStateChanged;
                _bootstrapEventsBound = true;
            }

            if (!_steamEventsBound && _steamLobbyManager != null)
            {
                _steamLobbyManager.LobbyCreated += HandleSteamLobbyCreated;
                _steamLobbyManager.LobbyJoined += HandleSteamLobbyJoined;
                _steamLobbyManager.LobbyJoinFailed += HandleSteamLobbyJoinFailed;
                _steamLobbyManager.LobbyLeft += HandleSteamLobbyLeft;
                _steamEventsBound = true;
            }
        }

        private void UnbindBootstrapAndSteamEvents()
        {
            if (_bootstrapEventsBound && _networkBootstrap != null)
            {
                _networkBootstrap.ClientApprovedAndAssignedSlot -= HandleBootstrapClientApproved;
                _networkBootstrap.ClientRejected -= HandleBootstrapClientRejected;
                _networkBootstrap.ClientDisconnected -= HandleBootstrapClientDisconnected;
                _networkBootstrap.SessionStateChanged -= HandleBootstrapSessionStateChanged;
            }
            _bootstrapEventsBound = false;

            if (_steamEventsBound && _steamLobbyManager != null)
            {
                _steamLobbyManager.LobbyCreated -= HandleSteamLobbyCreated;
                _steamLobbyManager.LobbyJoined -= HandleSteamLobbyJoined;
                _steamLobbyManager.LobbyJoinFailed -= HandleSteamLobbyJoinFailed;
                _steamLobbyManager.LobbyLeft -= HandleSteamLobbyLeft;
            }
            _steamEventsBound = false;
        }

        private void HandleBootstrapSessionStateChanged(CoopNetworkSessionState state)
        {
            if (state == CoopNetworkSessionState.HostRunning || state == CoopNetworkSessionState.ClientConnected)
                BindNetworkEvents();
            else if (state == CoopNetworkSessionState.Idle || state == CoopNetworkSessionState.ShuttingDown)
                UnbindNetworkEvents();
        }

        private void HandleBootstrapClientApproved(ulong clientId, int assignedSlot)
        {
            if (IsSoloMode || assignedSlot < 1 || assignedSlot > MaxPlayers)
                return;

            bool isHost = assignedSlot == 1;
            SetSlotOccupiedForLobby(assignedSlot, clientId, isHost);
        }

        private void HandleBootstrapClientRejected(ulong clientId, string reason)
        {
            if (_networkBootstrap != null && _networkBootstrap.SessionState == CoopNetworkSessionState.HostRunning)
                return;

            ShowRejectionFromReasonString(reason);
        }

        private void HandleBootstrapClientDisconnected(ulong clientId)
        {
            if (_networkBootstrap == null)
                return;

            if (_networkBootstrap.SessionState == CoopNetworkSessionState.HostRunning)
            {
                for (int i = 0; i < MaxPlayers; i++)
                {
                    if (_slots[i].Occupied && _slots[i].ClientId == clientId && !_slots[i].IsHost)
                    {
                        ClearSlotForLobby(_slots[i].PlayerSlot);
                        break;
                    }
                }
                return;
            }

            string reason = _networkBootstrap.LastDisconnectReason;
            if (!string.IsNullOrEmpty(reason) &&
                !string.Equals(reason, "DisconnectedFromHost", StringComparison.OrdinalIgnoreCase))
            {
                ShowRejectionFromReasonString(reason);
            }
        }

        private void HandleSteamLobbyCreated(CoopLobbyMetadata metadata)
        {
            EnterHostLobby(metadata.RoomCode, ResolveMapIdFromToken(metadata.MapId));
        }

        private void HandleSteamLobbyJoined(CoopLobbyMetadata metadata)
        {
            if (!ValidateRemoteHandshake(metadata.BalanceChecksum, metadata.ProtocolVersion, metadata.BuildTag))
                return;

            SelectedMap = ResolveMapIdFromToken(metadata.MapId);
            ActiveRoomCode = metadata.RoomCode;
            RefreshUiVisuals();
        }

        private void HandleSteamLobbyJoinFailed(CoopLobbyValidationResult result)
        {
            TeardownPartialClientSession();
            CoopLobbyErrorCode code = MapSteamFailureReason(result.FailureReason);
            ShowRejectionModal(code, result.LocalizationKey, result.DiagnosticDetail);
        }

        private void HandleSteamLobbyLeft(ulong lobbyId)
        {
            if (!IsSoloMode)
                ResetLobbyState();
        }

        private void ShowRejectionFromReasonString(string reason)
        {
            if (string.IsNullOrEmpty(reason))
                return;

            if (reason.IndexOf("BalanceChecksumMismatch", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ShowRejectionModal(CoopLobbyErrorCode.BalanceChecksumMismatch, "UI.LOBBY.ERR_CHECKSUM_MISMATCH", reason);
            }
            else if (reason.IndexOf("ProtocolMismatch", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ShowRejectionModal(CoopLobbyErrorCode.ProtocolVersionMismatch, "UI.LOBBY.ERR_PROTOCOL_MISMATCH", reason);
            }
            else if (reason.IndexOf("MatchFull", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ShowRejectionModal(CoopLobbyErrorCode.MatchFull, "UI.LOBBY.ERR_LOBBY_FULL", reason);
            }
            else if (reason.IndexOf("LateJoinWindowClosed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     reason.IndexOf("SessionNotAccepting", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ShowRejectionModal(CoopLobbyErrorCode.DisconnectedFromHost, "UI.LOBBY.ERR_SESSION_CLOSED", reason);
            }
            else
            {
                ShowRejectionModal(CoopLobbyErrorCode.DisconnectedFromHost, "UI.LOBBY.ERR_DISCONNECTED", reason);
            }
        }

        private void TeardownPartialClientSession()
        {
            UnbindNetworkEvents();
            if (_networkBootstrap != null && _networkBootstrap.SessionState != CoopNetworkSessionState.HostRunning)
                _networkBootstrap.ShutdownSession();

            if (_steamLobbyManager != null && _steamLobbyManager.IsInLobby && !IsLocalHost)
                _steamLobbyManager.LeaveLobby();
        }

        private void BroadcastLobbyStateIfHost()
        {
#if LS_HAS_NGO
            if (!IsLocalHost || IsSoloMode)
                return;

            NetworkManager nm = _boundNgoManager != null ? _boundNgoManager : (_networkBootstrap != null ? _networkBootstrap.NetworkManager : null);
            if (nm == null || !nm.IsListening || !nm.IsServer || nm.CustomMessagingManager == null)
                return;

            _remoteClientIdsScratch.Clear();
            IReadOnlyList<ulong> ids = nm.ConnectedClientsIds;
            for (int i = 0; i < ids.Count; i++)
            {
                if (ids[i] != nm.LocalClientId)
                    _remoteClientIdsScratch.Add(ids[i]);
            }

            if (_remoteClientIdsScratch.Count == 0)
                return;

            int offset = 0;
            _txLobbyStateBuffer[offset++] = 1; // FrameKind: HostSnapshot
            _txLobbyStateBuffer[offset++] = (byte)SelectedMap;
            _txLobbyStateBuffer[offset++] = HardcoreFriendlyFireEnabled ? (byte)1 : (byte)0;
            _txLobbyStateBuffer[offset++] = MaxPlayers;

            for (int i = 0; i < MaxPlayers; i++)
            {
                ref readonly CoopLobbyMemberSlotState slot = ref _slots[i];
                _txLobbyStateBuffer[offset++] = slot.Occupied ? (byte)1 : (byte)0;
                _txLobbyStateBuffer[offset++] = (byte)slot.PlayerSlot;
                _txLobbyStateBuffer[offset++] = slot.IsHost ? (byte)1 : (byte)0;
                _txLobbyStateBuffer[offset++] = slot.IsReady ? (byte)1 : (byte)0;
                _txLobbyStateBuffer[offset++] = (byte)slot.VotedMap;
                _txLobbyStateBuffer[offset++] = 0;
                _txLobbyStateBuffer[offset++] = 0;
                _txLobbyStateBuffer[offset++] = 0;
                WriteUInt32(_txLobbyStateBuffer, offset, (uint)(slot.ClientId & 0xFFFFFFFFUL));
                offset += 4;
            }

            using (var writer = new FastBufferWriter(LobbyStateFrameBytes, Allocator.Temp))
            {
                writer.WriteBytesSafe(_txLobbyStateBuffer, LobbyStateFrameBytes, 0);
                nm.CustomMessagingManager.SendNamedMessage(
                    LobbyStateChannelName,
                    _remoteClientIdsScratch,
                    writer,
                    NetworkDelivery.ReliableSequenced);
            }
#endif
        }

        private void SendClientLobbyRequest(byte requestType, byte slot, byte value)
        {
#if LS_HAS_NGO
            NetworkManager nm = _boundNgoManager != null ? _boundNgoManager : (_networkBootstrap != null ? _networkBootstrap.NetworkManager : null);
            if (nm == null || !nm.IsListening || nm.IsServer || nm.CustomMessagingManager == null)
                return;

            _txRequestBuffer[0] = 2; // FrameKind: ClientRequest
            _txRequestBuffer[1] = requestType;
            _txRequestBuffer[2] = slot;
            _txRequestBuffer[3] = value;

            using (var writer = new FastBufferWriter(LobbyRequestFrameBytes, Allocator.Temp))
            {
                writer.WriteBytesSafe(_txRequestBuffer, LobbyRequestFrameBytes, 0);
                nm.CustomMessagingManager.SendNamedMessage(
                    LobbyStateChannelName,
                    NetworkManager.ServerClientId,
                    writer,
                    NetworkDelivery.ReliableSequenced);
            }
#endif
        }

#if LS_HAS_NGO
        private void HandleNamedLobbyMessage(ulong senderClientId, FastBufferReader reader)
        {
            int len = reader.Length - reader.Position;
            if (len <= 0 || len > _rxScratchBuffer.Length)
                return;

            reader.ReadBytesSafe(ref _rxScratchBuffer, len, 0);
            byte frameKind = _rxScratchBuffer[0];

            if (frameKind == 1 && !IsLocalHost && len >= LobbyStateFrameBytes)
            {
                ApplyHostSnapshotFromBytes();
            }
            else if (frameKind == 2 && IsLocalHost && len >= LobbyRequestFrameBytes)
            {
                byte reqType = _rxScratchBuffer[1];
                byte reqSlot = _rxScratchBuffer[2];
                byte reqValue = _rxScratchBuffer[3];
                HandleClientLobbyRequestOnHost(senderClientId, reqType, reqSlot, reqValue);
            }
        }

        private void ApplyHostSnapshotFromBytes()
        {
            int offset = 1;
            SelectedMap = (ArenaMapId)Math.Min((int)_rxScratchBuffer[offset++], 2);
            HardcoreFriendlyFireEnabled = _rxScratchBuffer[offset++] != 0;
            offset++; // count

            for (int i = 0; i < MaxPlayers; i++)
            {
                bool occupied = _rxScratchBuffer[offset++] != 0;
                int slotNum = _rxScratchBuffer[offset++];
                bool isHost = _rxScratchBuffer[offset++] != 0;
                bool isReady = _rxScratchBuffer[offset++] != 0;
                ArenaMapId votedMap = (ArenaMapId)Math.Min((int)_rxScratchBuffer[offset++], 2);
                offset += 3;
                uint clientLow = ReadUInt32(_rxScratchBuffer, offset);
                offset += 4;

                _slots[i] = new CoopLobbyMemberSlotState
                {
                    Occupied = occupied,
                    PlayerSlot = slotNum >= 1 && slotNum <= MaxPlayers ? slotNum : (i + 1),
                    ClientId = clientLow,
                    DisplayName = occupied
                        ? ("P" + (i + 1).ToString(CultureInfo.InvariantCulture) + (isHost ? " (HOST)" : string.Empty))
                        : string.Empty,
                    IsHost = isHost,
                    IsReady = isReady,
                    VotedMap = votedMap
                };
            }

            PublishLaunchConfig();
            RefreshUiVisuals();
            LobbyStateChanged?.Invoke();
        }

        private void HandleClientLobbyRequestOnHost(ulong senderClientId, byte reqType, byte reqSlot, byte reqValue)
        {
            int resolvedSlot = 0;
            if (_networkBootstrap != null && _networkBootstrap.TryGetAssignedSlot(senderClientId, out int approvedSlot))
                resolvedSlot = approvedSlot;
            else if (reqSlot >= 1 && reqSlot <= MaxPlayers && _slots[reqSlot - 1].Occupied)
                resolvedSlot = reqSlot;

            if (resolvedSlot < 1 || resolvedSlot > MaxPlayers)
                return;

            if (reqType == ReqToggleReady)
                SetSlotReady(resolvedSlot, reqValue != 0);
            else if (reqType == ReqCastMapVote && reqValue <= (byte)ArenaMapId.BlackwaterClinic)
                SetSlotMapVote(resolvedSlot, (ArenaMapId)reqValue);
        }
#endif

        private void RecomputeMapVoteWinner()
        {
            _mapVoteTallyScratch[0] = 0;
            _mapVoteTallyScratch[1] = 0;
            _mapVoteTallyScratch[2] = 0;

            for (int i = 0; i < MaxPlayers; i++)
            {
                if (!_slots[i].Occupied)
                    continue;
                int mapIdx = (int)_slots[i].VotedMap;
                if ((uint)mapIdx < (uint)_mapVoteTallyScratch.Length)
                    _mapVoteTallyScratch[mapIdx]++;
            }

            int bestIdx = (int)ArenaMapId.AshCreek;
            int bestVotes = -1;
            for (int m = 0; m < _mapVoteTallyScratch.Length; m++)
            {
                if (_mapVoteTallyScratch[m] > bestVotes)
                {
                    bestVotes = _mapVoteTallyScratch[m];
                    bestIdx = m;
                }
                else if (_mapVoteTallyScratch[m] == bestVotes && _slots[0].Occupied && (int)_slots[0].VotedMap == m)
                {
                    // Host vote breaks ties deterministically.
                    bestIdx = m;
                }
            }

            SelectedMap = (ArenaMapId)bestIdx;
        }

        private void PublishLaunchConfig()
        {
            ActiveLaunchConfig = BuildLaunchConfig();
        }

        private string ResolveSceneName(ArenaMapId map)
        {
            if (_mapCatalog != null && _mapCatalog.TryResolveSceneName(map, out string catalogScene) && !string.IsNullOrWhiteSpace(catalogScene))
                return catalogScene;

            switch (map)
            {
                case ArenaMapId.PineRidgeMill:
                    return Application.CanStreamedLevelBeLoaded("CZ_Arena_PineRidgeMill") ? "CZ_Arena_PineRidgeMill" : "CZ_Arena_AshCreek";
                case ArenaMapId.BlackwaterClinic:
                    return Application.CanStreamedLevelBeLoaded("CZ_Arena_BlackwaterClinic") ? "CZ_Arena_BlackwaterClinic" : "CZ_Arena_AshCreek";
                default:
                    return "CZ_Arena_AshCreek";
            }
        }

        private void ResetSlotsInternal()
        {
            for (int i = 0; i < MaxPlayers; i++)
            {
                _slots[i] = new CoopLobbyMemberSlotState
                {
                    Occupied = false,
                    PlayerSlot = i + 1,
                    ClientId = 0UL,
                    DisplayName = string.Empty,
                    IsHost = false,
                    IsReady = false,
                    VotedMap = ArenaMapId.AshCreek
                };
            }
        }

        private void OnFriendlyFireToggleChanged(bool desired)
        {
            if (_suppressUiCallbacks)
                return;

            if (!SetHardcoreFriendlyFire(desired))
            {
                _suppressUiCallbacks = true;
                if (_friendlyFireToggle != null)
                    _friendlyFireToggle.isOn = HardcoreFriendlyFireEnabled;
                _suppressUiCallbacks = false;
            }
        }

        private void RefreshUiVisuals()
        {
            if (!_uiBuilt)
                return;

            _suppressUiCallbacks = true;
            try
            {
                if (_lobbyHeaderText != null)
                {
                    _lobbyHeaderText.text = IsSoloMode
                        ? "SOLO DEPLOYMENT SETUP (1P LOCAL)"
                        : "CO-OP LOBBY ROOM (1-4P)";
                }

                if (_roomCodeText != null)
                {
                    _roomCodeText.text = string.IsNullOrEmpty(ActiveRoomCode)
                        ? "ROOM CODE: LOCAL"
                        : "ROOM CODE: " + ActiveRoomCode;
                }

                if (_selectedMapText != null)
                    _selectedMapText.text = "ACTIVE MAP: " + ResolveMapDisplayName(SelectedMap);

                if (_checksumBadgeText != null)
                    _checksumBadgeText.text = "BALANCE SHA-256: " + FormatShortChecksum(_localBalanceChecksum);

                for (int i = 0; i < MaxPlayers; i++)
                {
                    if (_slotCardsText[i] == null)
                        continue;

                    ref readonly CoopLobbyMemberSlotState slot = ref _slots[i];
                    if (!slot.Occupied)
                    {
                        _slotCardsText[i].text = "SLOT P" + (i + 1).ToString(CultureInfo.InvariantCulture) + " — OPEN";
                    }
                    else
                    {
                        string readyTag = slot.IsReady ? "[READY]" : "[NOT READY]";
                        string voteTag = ResolveMapDisplayName(slot.VotedMap);
                        _slotCardsText[i].text = slot.DisplayName + "   " + readyTag + "   VOTE: " + voteTag;
                    }
                }

                if (_friendlyFireToggle != null)
                {
                    _friendlyFireToggle.isOn = HardcoreFriendlyFireEnabled;
                    _friendlyFireToggle.interactable = IsLocalHost || IsSoloMode;
                }

                if (_readyButtonText != null && LocalPlayerSlot >= 1 && LocalPlayerSlot <= MaxPlayers)
                {
                    bool localReady = _slots[LocalPlayerSlot - 1].IsReady;
                    _readyButtonText.text = localReady ? "READY (CLICK TO UNREADY)" : "READY UP";
                }

                if (_launchMatchButton != null)
                    _launchMatchButton.interactable = CanLaunchMatch;
            }
            finally
            {
                _suppressUiCallbacks = false;
            }

            RefreshRejectionModalUi();
        }

        private void RefreshRejectionModalUi()
        {
            if (!_uiBuilt || _modalOverlayRoot == null)
                return;

            if (!RejectionModalState.IsVisible)
            {
                _modalOverlayRoot.SetActive(false);
                return;
            }

            if (_modalTitleText != null) _modalTitleText.text = RejectionModalState.Title;
            if (_modalBodyText != null) _modalBodyText.text = RejectionModalState.Message;
            if (_modalChecksumText != null)
            {
                _modalChecksumText.text = string.IsNullOrEmpty(RejectionModalState.RemoteChecksumPreview)
                    ? ("LOCAL SHA-256: " + RejectionModalState.LocalChecksumPreview)
                    : ("LOCAL: " + RejectionModalState.LocalChecksumPreview + "  |  HOST: " + RejectionModalState.RemoteChecksumPreview);
            }

            _modalOverlayRoot.SetActive(true);
        }

        private void UnbindUiEvents()
        {
            if (_readyButton != null) _readyButton.onClick.RemoveAllListeners();
            if (_launchMatchButton != null) _launchMatchButton.onClick.RemoveAllListeners();
            if (_leaveLobbyButton != null) _leaveLobbyButton.onClick.RemoveAllListeners();
            if (_modalDismissButton != null) _modalDismissButton.onClick.RemoveAllListeners();
            if (_friendlyFireToggle != null) _friendlyFireToggle.onValueChanged.RemoveAllListeners();
            for (int i = 0; i < _mapVoteButtons.Length; i++)
            {
                if (_mapVoteButtons[i] != null)
                    _mapVoteButtons[i].onClick.RemoveAllListeners();
            }
        }

        private static bool IsTurkishLocaleActive()
        {
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("tr", StringComparison.OrdinalIgnoreCase);
        }

        private static string ResolveLocalizationKey(CoopLobbyErrorCode code)
        {
            switch (code)
            {
                case CoopLobbyErrorCode.BalanceChecksumMismatch: return "UI.LOBBY.ERR_CHECKSUM_MISMATCH";
                case CoopLobbyErrorCode.ProtocolVersionMismatch: return "UI.LOBBY.ERR_PROTOCOL_MISMATCH";
                case CoopLobbyErrorCode.MapIdMismatch: return "UI.LOBBY.ERR_MAP_MISMATCH";
                case CoopLobbyErrorCode.MatchFull: return "UI.LOBBY.ERR_LOBBY_FULL";
                case CoopLobbyErrorCode.LobbyNotFound: return "UI.LOBBY.ERR_LOBBY_NOT_FOUND";
                case CoopLobbyErrorCode.InvalidRoomCode: return "UI.LOBBY.ERR_INVALID_ROOM_CODE";
                case CoopLobbyErrorCode.SteamUnavailable: return "UI.LOBBY.ERR_STEAM_UNAVAILABLE";
                case CoopLobbyErrorCode.DisconnectedFromHost: return "UI.LOBBY.ERR_DISCONNECTED";
                default: return "UI.LOBBY.ERR_JOIN_FAILED";
            }
        }

        private static string ResolveLocalizedTitle(CoopLobbyErrorCode code)
        {
            bool tr = IsTurkishLocaleActive();
            switch (code)
            {
                case CoopLobbyErrorCode.BalanceChecksumMismatch:
                    return tr ? "DENGE SÜRÜMÜ UYUŞMAZLIĞI" : "BALANCE CHECKSUM MISMATCH";
                case CoopLobbyErrorCode.ProtocolVersionMismatch:
                    return tr ? "PROTOKOL SÜRÜMÜ UYUŞMAZLIĞI" : "PROTOCOL VERSION MISMATCH";
                case CoopLobbyErrorCode.MatchFull:
                    return tr ? "ODA DOLU" : "LOBBY FULL";
                default:
                    return tr ? "BAĞLANTI REDDEDİLDİ" : "CONNECTION REJECTED";
            }
        }

        private static string ResolveLocalizedBody(CoopLobbyErrorCode code, string detail)
        {
            bool tr = IsTurkishLocaleActive();
            switch (code)
            {
                case CoopLobbyErrorCode.BalanceChecksumMismatch:
                    return tr
                        ? "Sunucu BalanceCatalog SHA-256 doğrulama özeti yerel sürümünüzle eşleşmiyor. Oyun dosyalarınızı güncelleyin veya doğrulayın."
                        : "Host BalanceCatalog SHA-256 checksum does not match your local build. Verify game files or update to the same version.";
                case CoopLobbyErrorCode.ProtocolVersionMismatch:
                    return tr
                        ? "Sunucu farklı bir ağ protokolü veya derleme etiketi çalıştırıyor."
                        : "Host is running an incompatible build or netcode protocol version.";
                case CoopLobbyErrorCode.MapIdMismatch:
                    return tr
                        ? "Sunucu şu anda farklı bir arena haritası çalıştırıyor."
                        : "Host selected a different arena map than your active selection.";
                case CoopLobbyErrorCode.MatchFull:
                    return tr ? "Bu Co-op odası zaten 4/4 dolu." : "This Co-op lobby is already full (4/4).";
                case CoopLobbyErrorCode.InvalidRoomCode:
                    return tr
                        ? "Geçersiz oda kodu. 6 karakterli geçerli bir kod girin."
                        : "Invalid room code. Enter a valid 6-character code.";
                case CoopLobbyErrorCode.LobbyNotFound:
                    return tr
                        ? "Bu oda koduna ait aktif bir Co-op lobisi bulunamadı."
                        : "No active Co-op lobby was found for that room code.";
                case CoopLobbyErrorCode.SteamUnavailable:
                    return tr
                        ? "Steam istemcisi kullanılamıyor. Tek oyunculu yerel moda geçebilir veya Steam'i başlatabilirsiniz."
                        : "Steam client is unavailable. Launch Steam for online Co-op or use Play Solo.";
                default:
                    return string.IsNullOrWhiteSpace(detail)
                        ? (tr ? "Sunucu bağlantısı kesildi." : "Disconnected from host lobby.")
                        : detail;
            }
        }

        private static CoopLobbyErrorCode MapSteamFailureReason(CoopLobbyJoinFailureReason reason)
        {
            switch (reason)
            {
                case CoopLobbyJoinFailureReason.BalanceChecksumMismatch: return CoopLobbyErrorCode.BalanceChecksumMismatch;
                case CoopLobbyJoinFailureReason.ProtocolVersionMismatch: return CoopLobbyErrorCode.ProtocolVersionMismatch;
                case CoopLobbyJoinFailureReason.MapIdMismatch: return CoopLobbyErrorCode.MapIdMismatch;
                case CoopLobbyJoinFailureReason.LobbyFull: return CoopLobbyErrorCode.MatchFull;
                case CoopLobbyJoinFailureReason.LobbyNotFound: return CoopLobbyErrorCode.LobbyNotFound;
                case CoopLobbyJoinFailureReason.InvalidRoomCode: return CoopLobbyErrorCode.InvalidRoomCode;
                case CoopLobbyJoinFailureReason.SteamUnavailable: return CoopLobbyErrorCode.SteamUnavailable;
                default: return CoopLobbyErrorCode.Unknown;
            }
        }

        private static string ResolveMapIdToken(ArenaMapId map)
        {
            switch (map)
            {
                case ArenaMapId.PineRidgeMill: return "map_pine_ridge_mill";
                case ArenaMapId.BlackwaterClinic: return "map_blackwater_clinic";
                default: return CoopSessionResilienceConstants.DefaultMapId;
            }
        }

        private static ArenaMapId ResolveMapIdFromToken(string mapId)
        {
            if (string.IsNullOrWhiteSpace(mapId))
                return ArenaMapId.AshCreek;
            if (mapId.IndexOf("pine", StringComparison.OrdinalIgnoreCase) >= 0)
                return ArenaMapId.PineRidgeMill;
            if (mapId.IndexOf("blackwater", StringComparison.OrdinalIgnoreCase) >= 0)
                return ArenaMapId.BlackwaterClinic;
            return ArenaMapId.AshCreek;
        }

        private static string ResolveMapDisplayName(ArenaMapId map)
        {
            switch (map)
            {
                case ArenaMapId.PineRidgeMill: return "PINE RIDGE MILL";
                case ArenaMapId.BlackwaterClinic: return "BLACKWATER CLINIC";
                default: return "ASH CREEK";
            }
        }

        private static string FormatShortChecksum(string fullHex)
        {
            if (string.IsNullOrWhiteSpace(fullHex))
                return "NONE";
            string trimmed = fullHex.Trim();
            return trimmed.Length <= 12 ? trimmed : trimmed.Substring(0, 12) + "...";
        }

        private static void WriteUInt32(byte[] dst, int offset, uint value)
        {
            dst[offset] = (byte)(value & 0xFFu);
            dst[offset + 1] = (byte)((value >> 8) & 0xFFu);
            dst[offset + 2] = (byte)((value >> 16) & 0xFFu);
            dst[offset + 3] = (byte)((value >> 24) & 0xFFu);
        }

        private static uint ReadUInt32(byte[] src, int offset)
        {
            return (uint)src[offset]
                | ((uint)src[offset + 1] << 8)
                | ((uint)src[offset + 2] << 16)
                | ((uint)src[offset + 3] << 24);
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
            tmp.color = new Color(0.95f, 0.97f, 0.99f, 1f);
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private Button CreateButton(Transform parent, string name, string label, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Action onClick)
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
            img.color = new Color(0.14f, 0.22f, 0.30f, 1f);

            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick?.Invoke());

            var txt = CreateLabel(go.transform, "Label", label, 15f, FontStyles.Bold, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            txt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return btn;
        }

        private Toggle CreateToggle(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size, Action<bool> onChanged)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Toggle));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = anchorMax;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            RectTransform bg = CreateBox(go.transform, "Background", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.16f, 0.19f, 0.23f, 1f));
            RectTransform check = CreateBox(bg, "Checkmark", new Vector2(0.15f, 0.15f), new Vector2(0.85f, 0.85f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.92f, 0.36f, 0.22f, 1f));

            var toggle = go.GetComponent<Toggle>();
            toggle.targetGraphic = bg.GetComponent<Image>();
            toggle.graphic = check.GetComponent<Image>();
            toggle.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return toggle;
        }
    }
}
