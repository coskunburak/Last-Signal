using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopMatchSummaryData
    {
        public bool IsVictory { get; set; }
        public int WaveReached { get; set; }
        public int TotalKills { get; set; }
        public int TotalHeadshots { get; set; }
        public float ExfilDurationSeconds { get; set; }
        public long BaseXp { get; set; }
        public long BonusXp { get; set; }
        public long TotalEarnedXp { get; set; }
        public long AccountTotalXp { get; set; }
        public int AccountLevel { get; set; }
        public bool IsNewFastestExfil { get; set; }
        public string ExfilBadgeId { get; set; } = string.Empty;
        public string[] WeaponMasteryLines { get; set; } = Array.Empty<string>();
    }

    /// <summary>
    /// S032 Post-Match Summary Screen for VictoryExfil (1.5x XP, Fastest Exfil, Mastery) and SquadWipe (1.0x XP).
    /// Zero UnityEngine.Input calls, cached formatted lines (0 B/frame steady-state OnGUI),
    /// clean cursor unlock/relock, and safe CZ_MainMenu_Lobby fallback when build scene is not registered.
    /// </summary>
    public sealed class CoopMatchSummaryUi : MonoBehaviour
    {
        public static CoopMatchSummaryUi ActiveInstance { get; private set; }

        public const string LobbySceneName = "CZ_MainMenu_Lobby";
        public const string VictoryHeaderLabel = "EXFIL SUCCESSFUL";
        public const string SquadWipeHeaderLabel = "SQUAD WIPED";

        private static readonly Color EmeraldHeaderColor = new Color(0.180f, 0.780f, 0.440f, 1f); // #2EC770
        private static readonly Color WipeHeaderColor = new Color(0.880f, 0.240f, 0.200f, 1f);
        private static readonly Color BackdropColor = new Color(0.03f, 0.04f, 0.06f, 0.84f);
        private static readonly Color CardBgColor = new Color(0.08f, 0.10f, 0.13f, 0.96f);

        [SerializeField] private CoopZombieMatchController _match;

        private GUIStyle _headerStyle;
        private GUIStyle _sectionStyle;
        private GUIStyle _bodyStyle;
        private GUIStyle _buttonStyle;
        private Texture2D _solidTex;

        private string _waveLine = string.Empty;
        private string _combatLine = string.Empty;
        private string _exfilLine = string.Empty;
        private string _xpLine = string.Empty;
        private string _accountLine = string.Empty;
        private string _badgeLine = string.Empty;

        public bool IsVisible { get; private set; }
        public CoopMatchSummaryData CurrentData { get; private set; }
        public string HeaderText { get; private set; } = string.Empty;
        public bool LastLobbyFallbackUsed { get; private set; }

        private void Awake()
        {
            if (ActiveInstance == null)
                ActiveInstance = this;
            if (_match == null)
                _match = CoopZombieMatchController.Instance ?? FindAnyObjectByType<CoopZombieMatchController>();
            if (_match != null)
                _match.BindMatchSummaryUi(this);
        }

        private void OnEnable()
        {
            if (ActiveInstance == null)
                ActiveInstance = this;
        }

        private void OnDisable()
        {
            IsVisible = false;
            if (ActiveInstance == this)
                ActiveInstance = null;
        }

        private void OnDestroy()
        {
            IsVisible = false;
            if (ActiveInstance == this)
                ActiveInstance = null;
            if (_solidTex != null)
            {
                Destroy(_solidTex);
                _solidTex = null;
            }
        }

        public void Configure(CoopZombieMatchController match)
        {
            _match = match;
            if (_match != null)
                _match.BindMatchSummaryUi(this);
        }

        public static bool CanLoadLobbyScene()
        {
            return Application.CanStreamedLevelBeLoaded(LobbySceneName);
        }

        public void ShowSummary(CoopMatchSummaryData data)
        {
            CurrentData = data ?? new CoopMatchSummaryData();
            HeaderText = CurrentData.IsVictory ? VictoryHeaderLabel : SquadWipeHeaderLabel;

            _waveLine = string.Format(
                CultureInfo.InvariantCulture,
                "WAVE REACHED: {0}",
                Math.Max(1, CurrentData.WaveReached));

            _combatLine = string.Format(
                CultureInfo.InvariantCulture,
                "TOTAL KILLS: {0}   |   HEADSHOTS: {1}",
                CurrentData.TotalKills,
                CurrentData.TotalHeadshots);

            if (CurrentData.IsVictory && CurrentData.ExfilDurationSeconds > 0f)
            {
                _exfilLine = CurrentData.IsNewFastestExfil
                    ? string.Format(CultureInfo.InvariantCulture, "EXFIL TIME: {0:F1}s  [NEW FASTEST RECORD]", CurrentData.ExfilDurationSeconds)
                    : string.Format(CultureInfo.InvariantCulture, "EXFIL TIME: {0:F1}s", CurrentData.ExfilDurationSeconds);
            }
            else
            {
                _exfilLine = CurrentData.IsVictory ? "EXFIL COMPLETED" : "EXTRACTION FAILED — SQUAD ELIMINATED";
            }

            if (CurrentData.IsVictory)
            {
                _xpLine = string.Format(
                    CultureInfo.InvariantCulture,
                    "XP EARNED: +{0} XP  (Base {1} + 1.5x Exfil Bonus +{2})",
                    CurrentData.TotalEarnedXp,
                    CurrentData.BaseXp,
                    CurrentData.BonusXp);
            }
            else
            {
                _xpLine = string.Format(
                    CultureInfo.InvariantCulture,
                    "XP EARNED: +{0} XP  (1.0x Base)",
                    CurrentData.TotalEarnedXp);
            }

            _accountLine = string.Format(
                CultureInfo.InvariantCulture,
                "ACCOUNT LEVEL: {0}   |   TOTAL PROFILE XP: {1}",
                Math.Max(1, CurrentData.AccountLevel),
                CurrentData.AccountTotalXp);

            _badgeLine = CurrentData.IsVictory && !string.IsNullOrEmpty(CurrentData.ExfilBadgeId)
                ? $"BADGE UNLOCKED: {CurrentData.ExfilBadgeId}"
                : string.Empty;

            IsVisible = true;
            LastLobbyFallbackUsed = false;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            _match?.LocalPlayer?.SetCursorLock(false);
        }

        public void Hide(bool restoreCursorLock = false)
        {
            IsVisible = false;
            if (restoreCursorLock)
            {
                if (_match != null && _match.LocalPlayer != null)
                {
                    _match.LocalPlayer.SetCursorLock(true);
                }
                else
                {
                    Cursor.lockState = CursorLockMode.Locked;
                    Cursor.visible = false;
                }
            }
        }

        public void TriggerRetry()
        {
            Hide(restoreCursorLock: true);
            CoopZombieMatchController target = _match ?? CoopZombieMatchController.Instance;
            target?.RetryMatchClean();
        }

        public void TriggerReturnToLobby()
        {
            bool canLoad = CanLoadLobbyScene();
            LastLobbyFallbackUsed = !canLoad;
            Hide(restoreCursorLock: false);
            CoopZombieMatchController target = _match ?? CoopZombieMatchController.Instance;
            target?.ReturnToLobbyOrSafeFallback();
        }

        private void Update()
        {
            if (!IsVisible)
                return;

            if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.rKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)
            {
                TriggerRetry();
            }
            else if (kb.lKey.wasPressedThisFrame)
            {
                TriggerReturnToLobby();
            }
        }

        private void OnGUI()
        {
            if (!IsVisible || CurrentData == null || Event.current == null)
                return;

            EnsureStyles();

            float w = Screen.width;
            float h = Screen.height;
            DrawRect(new Rect(0f, 0f, w, h), BackdropColor);

            int masteryCount = CurrentData.WeaponMasteryLines != null ? Mathf.Min(CurrentData.WeaponMasteryLines.Length, 4) : 0;
            float cardW = Mathf.Min(640f, w - 40f);
            float cardH = 340f + masteryCount * 22f + (string.IsNullOrEmpty(_badgeLine) ? 0f : 24f);
            float x = (w - cardW) * 0.5f;
            float y = (h - cardH) * 0.5f;

            DrawRect(new Rect(x, y, cardW, cardH), CardBgColor);

            Color accent = CurrentData.IsVictory ? EmeraldHeaderColor : WipeHeaderColor;
            DrawRect(new Rect(x, y, cardW, 56f), accent);
            GUI.Label(new Rect(x + 16f, y + 8f, cardW - 32f, 40f), HeaderText, _headerStyle);

            float cursorY = y + 72f;
            GUI.Label(new Rect(x + 24f, cursorY, cardW - 48f, 26f), _waveLine, _sectionStyle);
            cursorY += 28f;
            GUI.Label(new Rect(x + 24f, cursorY, cardW - 48f, 24f), _combatLine, _bodyStyle);
            cursorY += 26f;
            GUI.Label(new Rect(x + 24f, cursorY, cardW - 48f, 24f), _exfilLine, _bodyStyle);
            cursorY += 30f;

            GUI.color = CurrentData.IsVictory ? EmeraldHeaderColor : Color.white;
            GUI.Label(new Rect(x + 24f, cursorY, cardW - 48f, 26f), _xpLine, _sectionStyle);
            GUI.color = Color.white;
            cursorY += 26f;

            GUI.Label(new Rect(x + 24f, cursorY, cardW - 48f, 24f), _accountLine, _bodyStyle);
            cursorY += 26f;

            if (!string.IsNullOrEmpty(_badgeLine))
            {
                GUI.color = EmeraldHeaderColor;
                GUI.Label(new Rect(x + 24f, cursorY, cardW - 48f, 24f), _badgeLine, _bodyStyle);
                GUI.color = Color.white;
                cursorY += 26f;
            }

            if (masteryCount > 0)
            {
                cursorY += 6f;
                GUI.Label(new Rect(x + 24f, cursorY, cardW - 48f, 22f), "WEAPON MASTERY PROGRESS:", _sectionStyle);
                cursorY += 24f;
                for (int i = 0; i < masteryCount; i++)
                {
                    GUI.Label(new Rect(x + 32f, cursorY, cardW - 64f, 20f), CurrentData.WeaponMasteryLines[i], _bodyStyle);
                    cursorY += 21f;
                }
            }

            float btnW = (cardW - 72f) * 0.5f;
            float btnY = y + cardH - 58f;
            if (GUI.Button(new Rect(x + 24f, btnY, btnW, 38f), "RETRY MATCH [R]", _buttonStyle))
                TriggerRetry();
            if (GUI.Button(new Rect(x + 48f + btnW, btnY, btnW, 38f), "RETURN TO LOBBY [L]", _buttonStyle))
                TriggerReturnToLobby();
        }

        private void EnsureStyles()
        {
            if (_solidTex == null)
            {
                _solidTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _solidTex.SetPixel(0, 0, Color.white);
                _solidTex.Apply();
            }

            if (_headerStyle == null)
            {
                _headerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 24,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                _headerStyle.normal.textColor = Color.white;
            }

            if (_sectionStyle == null)
            {
                _sectionStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleLeft
                };
                _sectionStyle.normal.textColor = new Color(0.92f, 0.96f, 1.0f, 1f);
            }

            if (_bodyStyle == null)
            {
                _bodyStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    alignment = TextAnchor.MiddleLeft
                };
                _bodyStyle.normal.textColor = new Color(0.84f, 0.89f, 0.94f, 1f);
            }

            if (_buttonStyle == null)
            {
                _buttonStyle = new GUIStyle(GUI.skin.button)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold
                };
            }
        }

        private void DrawRect(Rect rect, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(rect, _solidTex);
            GUI.color = Color.white;
        }
    }
}
