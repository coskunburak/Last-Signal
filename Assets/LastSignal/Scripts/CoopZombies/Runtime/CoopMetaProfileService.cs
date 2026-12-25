using System;
using System.Collections.Generic;
using System.IO;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.UI;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Runtime persistence, live match progression, cosmetic Armory loadout, and accessibility coordinator
    /// backed by Pure C# MetaProfileStore (S038 WP-01..WP-05).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopMetaProfileService : MonoBehaviour
    {
        public const float ReducedCameraShakeScale = 0.25f;
        public const ulong DefaultLocalSteamId = 76561198000000001UL;

        private static CoopMetaProfileService _instance;

        [SerializeField] private ulong _localSteamIdOverride;
        [SerializeField] private bool _autoBindSceneDependencies = true;

        private readonly Dictionary<string, int> _sessionKills = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _sessionHeadshots = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _flushedKills = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _flushedHeadshots = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _deltaKillsScratch = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _deltaHeadshotsScratch = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly HashSet<string> _committedSessions = new HashSet<string>(StringComparer.Ordinal);

        private MetaProfileStore _store;
        private MetaProfileData _currentProfile;
        private SteamAccountId _accountId = new SteamAccountId(DefaultLocalSteamId);
        private string _profileDirectory = string.Empty;
        private bool _initialized;
        private bool _isSyncingSettings;

        private string _activeSessionId = string.Empty;
        private string _activeMapId = CoopSessionResilienceConstants.DefaultMapId;
        private bool _hasActiveSession;
        private bool _activeSessionCommitted;
        private bool _hasFlushedActiveHostDrop;
        private long _sessionTotalXp;
        private long _flushedXp;
        private int _sessionHighestWave;
        private int _flushedHighestWave;

        private CoopNetworkBootstrap _boundBootstrap;
        private CoopZombieMatchController _boundMatch;
        private CoopSettingsController _boundSettings;
#if LS_HAS_NGO
        private NetworkManager _boundNetworkManager;
#endif

        public static CoopMetaProfileService Instance => _instance;

        public MetaProfileStore Store => _store;
        public MetaProfileData CurrentProfile
        {
            get
            {
                EnsureInitialized();
                return _currentProfile;
            }
        }
        public SteamAccountId AccountId => _accountId;
        public string ProfileDirectory => _profileDirectory;
        public ProfileLoadResult LastLoadResult { get; private set; }
        public MatchOutcomeCommitReceipt LastCommitReceipt { get; private set; }
        public bool LastCommitWasDuplicate { get; private set; }
        public int HostDropFlushCount { get; private set; }
        public bool HasActiveSession => _hasActiveSession;
        public string ActiveSessionId => _activeSessionId;

        public event Action<MetaProfileData> ProfileUpdated;
        public event Action<MetaProfileData> CosmeticLoadoutChanged;
        public event Action<AccessibilityProfileSettings> AccessibilityChanged;
        public event Action<MatchOutcomeCommitReceipt> MatchOutcomeCommitted;
        public event Action<MetaProfileData> HostDropFlushed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        public static float GetCameraMotionScaleForSettings(in AccessibilityProfileSettings settings)
        {
            return settings.ReducedCameraShake ? ReducedCameraShakeScale : 1.0f;
        }

        private void Awake()
        {
            if (_instance == null)
                _instance = this;

            EnsureInitialized();
        }

        private void OnEnable()
        {
            if (_instance == null)
                _instance = this;

            EnsureInitialized();
            BindRuntimeHooks();
            ApplyAccessibilitySettings(_currentProfile.Accessibility, persist: false);
        }

        private void OnDisable()
        {
            UnbindRuntimeHooks();
            if (_instance == this)
                _instance = null;
        }

        private void OnApplicationQuit()
        {
            if (_initialized && _hasActiveSession && !_activeSessionCommitted)
                FlushOnHostDrop();

            UnbindRuntimeHooks();
        }

        private void OnDestroy()
        {
            UnbindRuntimeHooks();
            if (_instance == this)
                _instance = null;

            ProfileUpdated = null;
            CosmeticLoadoutChanged = null;
            AccessibilityChanged = null;
            MatchOutcomeCommitted = null;
            HostDropFlushed = null;
        }

        public void InitializeForTest(
            string profileDirectory,
            SteamAccountId accountId,
            CoopSettingsController settingsController = null,
            bool autoBindSceneDependencies = false)
        {
            UnbindRuntimeHooks();

            _autoBindSceneDependencies = autoBindSceneDependencies;
            _profileDirectory = string.IsNullOrWhiteSpace(profileDirectory)
                ? ResolveDefaultProfileDirectory()
                : profileDirectory;
            _accountId = accountId;
            _boundSettings = settingsController;
            _store = new MetaProfileStore(_profileDirectory, HandleStoreTelemetry);

            _initialized = true;
            ResetSessionTracking();
            _committedSessions.Clear();
            HostDropFlushCount = 0;
            LastCommitWasDuplicate = false;

            LoadOrRecoverProfileInternal();
            if (_boundSettings != null)
                BindSettingsController(_boundSettings);
            ApplyAccessibilitySettings(_currentProfile.Accessibility, persist: false);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;
            if (_localSteamIdOverride != 0UL)
                _accountId = new SteamAccountId(_localSteamIdOverride);
            else
                _accountId = new SteamAccountId(DefaultLocalSteamId);

            if (string.IsNullOrWhiteSpace(_profileDirectory))
                _profileDirectory = ResolveDefaultProfileDirectory();

            _store = new MetaProfileStore(_profileDirectory, HandleStoreTelemetry);
            LoadOrRecoverProfileInternal();
        }

        public ProfileLoadResult ReloadProfile()
        {
            EnsureInitialized();
            LoadOrRecoverProfileInternal();
            ApplyAccessibilitySettings(_currentProfile.Accessibility, persist: false);
            ProfileUpdated?.Invoke(_currentProfile);
            return LastLoadResult;
        }

        public void BeginMatchSession(string sessionId, string mapId = null)
        {
            EnsureInitialized();
            ResetSessionTracking();
            _activeSessionId = string.IsNullOrWhiteSpace(sessionId)
                ? Guid.NewGuid().ToString("N")
                : sessionId.Trim();
            _activeMapId = string.IsNullOrWhiteSpace(mapId)
                ? CoopSessionResilienceConstants.DefaultMapId
                : mapId.Trim();
            _hasActiveSession = true;
        }

        public void RecordPendingProgress(
            long xpDelta,
            string weaponId = null,
            int killsDelta = 0,
            int headshotsDelta = 0,
            int waveReached = 0)
        {
            EnsureInitialized();
            if (!_hasActiveSession)
                BeginMatchSession(Guid.NewGuid().ToString("N"), _activeMapId);

            if (xpDelta > 0L)
                _sessionTotalXp += xpDelta;

            if (waveReached > _sessionHighestWave)
                _sessionHighestWave = waveReached;

            if (!string.IsNullOrWhiteSpace(weaponId))
            {
                string key = weaponId.Trim();
                if (killsDelta > 0)
                {
                    _sessionKills.TryGetValue(key, out int existingKills);
                    _sessionKills[key] = existingKills + killsDelta;
                }
                if (headshotsDelta > 0)
                {
                    _sessionHeadshots.TryGetValue(key, out int existingHs);
                    _sessionHeadshots[key] = existingHs + headshotsDelta;
                }
            }
        }

        public void CommitWaveClearCheckpoint(int clearedWave, long waveClearBonusXp = -1L)
        {
            EnsureInitialized();
            if (clearedWave <= 0)
                return;

            if (!_hasActiveSession)
                BeginMatchSession(Guid.NewGuid().ToString("N"), _activeMapId);

            if (_activeSessionCommitted)
                return;

            long waveXp = waveClearBonusXp >= 0L
                ? waveClearBonusXp
                : WeaponMasteryRules.ComputeWaveClearXp(clearedWave);

            if (waveXp > 0L)
                _sessionTotalXp += waveXp;

            if (clearedWave > _sessionHighestWave)
                _sessionHighestWave = clearedWave;

            FlushPendingDeltaInternal(markHostDropFlushed: false);
        }

        public void CommitMatchOutcome(in MatchOutcomeSummary summary)
        {
            EnsureInitialized();

            string effectiveSessionId = !string.IsNullOrWhiteSpace(summary.SessionId)
                ? summary.SessionId.Trim()
                : _activeSessionId;

            if (!string.IsNullOrEmpty(effectiveSessionId) &&
                (_committedSessions.Contains(effectiveSessionId) || _currentProfile.CommittedSessionIds.Contains(effectiveSessionId)))
            {
                LastCommitWasDuplicate = true;
                LastCommitReceipt = new MatchOutcomeCommitReceipt(
                    summary.IsVictoryExfil,
                    0L,
                    0L,
                    0L,
                    _currentProfile.AccountXp,
                    _currentProfile.AccountLevel,
                    summary.HighestWaveReached,
                    summary.ExfilDurationSeconds,
                    false,
                    summary.IsVictoryExfil ? MetaProfileStore.ResolveExfilBadgeId(summary.MapId) : string.Empty,
                    _currentProfile.Generation);
                return;
            }

            bool matchesActive = _hasActiveSession &&
                                 (string.IsNullOrEmpty(summary.SessionId) ||
                                  string.Equals(summary.SessionId.Trim(), _activeSessionId, StringComparison.Ordinal));

            long? baseXpDeltaOverride = null;
            IReadOnlyDictionary<string, int> killsDeltaOverride = null;
            IReadOnlyDictionary<string, int> headshotsDeltaOverride = null;

            MatchOutcomeSummary effectiveSummary = summary;
            if (matchesActive)
            {
                long totalBase = Math.Max(_sessionTotalXp, summary.BaseEarnedXp);
                long unflushedBase = Math.Max(0L, totalBase - _flushedXp);
                int highestWave = Math.Max(_sessionHighestWave, summary.HighestWaveReached);
                string mapId = string.IsNullOrWhiteSpace(summary.MapId) ? _activeMapId : summary.MapId;

                BuildUnflushedDeltas(summary.WeaponKillsDelta, summary.WeaponHeadshotsDelta);
                baseXpDeltaOverride = unflushedBase;
                killsDeltaOverride = _deltaKillsScratch;
                headshotsDeltaOverride = _deltaHeadshotsScratch;

                effectiveSummary = new MatchOutcomeSummary(
                    effectiveSessionId,
                    mapId,
                    summary.OutcomeType,
                    highestWave,
                    totalBase,
                    summary.ExfilDurationSeconds,
                    summary.WeaponKillsDelta,
                    summary.WeaponHeadshotsDelta);
            }
            else if (!string.IsNullOrEmpty(effectiveSessionId))
            {
                effectiveSummary = new MatchOutcomeSummary(
                    effectiveSessionId,
                    summary.MapId,
                    summary.OutcomeType,
                    summary.HighestWaveReached,
                    summary.BaseEarnedXp,
                    summary.ExfilDurationSeconds,
                    summary.WeaponKillsDelta,
                    summary.WeaponHeadshotsDelta);
            }

            MetaProfileData updated = _store.CommitMatchOutcomeIdempotent(
                _accountId,
                in effectiveSummary,
                out MatchOutcomeCommitReceipt receipt,
                out bool wasDuplicate,
                baseXpDeltaOverride,
                killsDeltaOverride,
                headshotsDeltaOverride);

            _deltaKillsScratch.Clear();
            _deltaHeadshotsScratch.Clear();

            _currentProfile = updated;
            LastCommitReceipt = receipt;
            LastCommitWasDuplicate = wasDuplicate;

            if (!string.IsNullOrEmpty(effectiveSessionId))
                _committedSessions.Add(effectiveSessionId);

            if (matchesActive)
            {
                _activeSessionCommitted = true;
                MarkCurrentSessionWatermarksFlushed();
            }

            if (!wasDuplicate)
            {
                ProfileUpdated?.Invoke(_currentProfile);
                MatchOutcomeCommitted?.Invoke(receipt);
            }
        }

        public void FlushOnHostDrop()
        {
            EnsureInitialized();

            if (_activeSessionCommitted || _hasFlushedActiveHostDrop)
                return;

            if (!string.IsNullOrEmpty(_activeSessionId) && _committedSessions.Contains(_activeSessionId))
                return;

            _hasFlushedActiveHostDrop = true;
            FlushPendingDeltaInternal(markHostDropFlushed: true);
        }

        public bool TryEquipCosmetic(string itemId, string weaponId = null)
        {
            EnsureInitialized();
            if (!ArmoryCosmeticCatalog.TryEquip(_currentProfile, itemId, weaponId))
                return false;

            _store.SaveAtomic(_currentProfile);
            CosmeticLoadoutChanged?.Invoke(_currentProfile);
            ProfileUpdated?.Invoke(_currentProfile);
            return true;
        }

        public void ApplyAccessibilitySettings(in AccessibilityProfileSettings settings, bool persist = true)
        {
            EnsureInitialized();
            AccessibilityProfileSettings sanitized = settings.Sanitize();
            _currentProfile.Accessibility = sanitized;

            if (persist)
                _store.SaveAtomic(_currentProfile);

            // 1. Reduced Gore (never removes Crawlers, hitmarkers, or threat cues).
            CoopGoreSettings.SetReducedGore(sanitized.ReducedGore, persist: false);

            // 2. Sync VideoConfig fields on CoopSettingsController without recursive feedback loops.
            if (!_isSyncingSettings && _boundSettings != null)
            {
                _isSyncingSettings = true;
                try
                {
                    VideoConfig cfg = _boundSettings.CurrentVideoConfig;
                    if (cfg.ReducedGore != sanitized.ReducedGore || cfg.ColorblindMode != sanitized.ColorblindMode)
                    {
                        cfg.ReducedGore = sanitized.ReducedGore;
                        cfg.ColorblindMode = sanitized.ColorblindMode;
                        _boundSettings.ApplyVideoSettings(cfg);
                    }
                }
                finally
                {
                    _isSyncingSettings = false;
                }
            }

            // 3. Colorblind palette propagation (Hitmarkers, Subtitles, Armory, HUD Squad Rings).
            CoopHitmarkerPresenter[] hitmarkers = FindObjectsByType<CoopHitmarkerPresenter>(FindObjectsInactive.Include);
            for (int i = 0; i < hitmarkers.Length; i++)
            {
                if (hitmarkers[i] != null)
                    hitmarkers[i].SetColorblindMode(sanitized.ColorblindMode);
            }

            CoopSubtitlePresenter[] subtitles = FindObjectsByType<CoopSubtitlePresenter>(FindObjectsInactive.Include);
            for (int i = 0; i < subtitles.Length; i++)
            {
                if (subtitles[i] == null) continue;
                subtitles[i].SetColorblindMode(sanitized.ColorblindMode);
                subtitles[i].SetSubtitlesEnabled(sanitized.SubtitlesEnabled);
                subtitles[i].SetUiScale(sanitized.UiScale);
            }

            CoopArmoryUiController[] armories = FindObjectsByType<CoopArmoryUiController>(FindObjectsInactive.Include);
            for (int i = 0; i < armories.Length; i++)
            {
                if (armories[i] == null) continue;
                armories[i].ApplyColorblindPalette(sanitized.ColorblindMode);
                armories[i].SetUiScale(sanitized.UiScale);
            }

            // 4. Reduced Camera Shake propagation (scales weapon punch & explosion impulse trauma).
            float motionScale = GetCameraMotionScaleForSettings(in sanitized);
            CoopCameraDynamicsPresenter[] cameras = FindObjectsByType<CoopCameraDynamicsPresenter>(FindObjectsInactive.Include);
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i] != null)
                    cameras[i].SetCameraMotionScale(motionScale);
            }

            CoopFirstPersonCameraBob[] camBobs = FindObjectsByType<CoopFirstPersonCameraBob>(FindObjectsInactive.Include);
            for (int i = 0; i < camBobs.Length; i++)
            {
                if (camBobs[i] != null)
                    camBobs[i].SetReducedCameraShake(sanitized.ReducedCameraShake);
            }

            CoopScreenClawSlashHud[] clawHuds = FindObjectsByType<CoopScreenClawSlashHud>(FindObjectsInactive.Include);
            for (int i = 0; i < clawHuds.Length; i++)
            {
                if (clawHuds[i] != null)
                    clawHuds[i].SetReducedMotion(sanitized.ReducedCameraShake);
            }

            CoopDamagePostProcessDriver[] ppDrivers = FindObjectsByType<CoopDamagePostProcessDriver>(FindObjectsInactive.Include);
            for (int i = 0; i < ppDrivers.Length; i++)
            {
                if (ppDrivers[i] != null)
                    ppDrivers[i].SetReducedMotion(sanitized.ReducedCameraShake);
            }

            CoopMuzzleStrobeController[] strobes = FindObjectsByType<CoopMuzzleStrobeController>(FindObjectsInactive.Include);
            for (int i = 0; i < strobes.Length; i++)
            {
                if (strobes[i] != null)
                    strobes[i].SetReducedFlash(sanitized.ReducedCameraShake);
            }

            CoopFlashlightFlickerController[] flickers = FindObjectsByType<CoopFlashlightFlickerController>(FindObjectsInactive.Include);
            for (int i = 0; i < flickers.Length; i++)
            {
                if (flickers[i] != null)
                    flickers[i].SetReducedFlash(sanitized.ReducedCameraShake);
            }

            CoopPhysicalCrosshairController[] crosshairs = FindObjectsByType<CoopPhysicalCrosshairController>(FindObjectsInactive.Include);
            for (int i = 0; i < crosshairs.Length; i++)
            {
                if (crosshairs[i] != null)
                    crosshairs[i].SetStaticCenterMode(sanitized.StaticCenterCrosshair);
            }

            if (CoopExplosiveGoreOrchestrator.Instance != null)
                CoopExplosiveGoreOrchestrator.Instance.SetReducedCameraShake(sanitized.ReducedCameraShake);

            // 5. UI Scale & Colorblind Squad Rings on active CoopZombiesHud instances.
            ApplyAccessibilityToActiveHuds(in sanitized);

            AccessibilityChanged?.Invoke(sanitized);
            ProfileUpdated?.Invoke(_currentProfile);
        }

        public void SetReducedGore(bool enabled, bool persist = true)
        {
            AccessibilityProfileSettings s = CurrentProfile.Accessibility;
            s.ReducedGore = enabled;
            ApplyAccessibilitySettings(in s, persist);
        }

        public void SetColorblindMode(ColorblindPaletteMode mode, bool persist = true)
        {
            AccessibilityProfileSettings s = CurrentProfile.Accessibility;
            s.ColorblindMode = mode;
            ApplyAccessibilitySettings(in s, persist);
        }

        public void SetReducedCameraShake(bool enabled, bool persist = true)
        {
            AccessibilityProfileSettings s = CurrentProfile.Accessibility;
            s.ReducedCameraShake = enabled;
            ApplyAccessibilitySettings(in s, persist);
        }

        public void SetUiScale(float uiScale, bool persist = true)
        {
            AccessibilityProfileSettings s = CurrentProfile.Accessibility;
            s.UiScale = uiScale;
            ApplyAccessibilitySettings(in s, persist);
        }

        public void SetSubtitlesEnabled(bool enabled, bool persist = true)
        {
            AccessibilityProfileSettings s = CurrentProfile.Accessibility;
            s.SubtitlesEnabled = enabled;
            ApplyAccessibilitySettings(in s, persist);
        }

        public void SetStaticCenterCrosshair(bool enabled, bool persist = true)
        {
            AccessibilityProfileSettings s = CurrentProfile.Accessibility;
            s.StaticCenterCrosshair = enabled;
            ApplyAccessibilitySettings(in s, persist);
        }

        public void BindRuntimeHooks()
        {
            if (!_autoBindSceneDependencies)
                return;

            if (_boundBootstrap == null)
            {
                CoopNetworkBootstrap boot = CoopNetworkBootstrap.Instance ?? FindAnyObjectByType<CoopNetworkBootstrap>();
                if (boot != null)
                {
                    _boundBootstrap = boot;
                    _boundBootstrap.HostDroppedLocally += HandleHostDroppedLocally;
                }
            }

            if (_boundMatch == null)
            {
                CoopZombieMatchController match = CoopZombieMatchController.Instance ?? FindAnyObjectByType<CoopZombieMatchController>();
                if (match != null)
                {
                    _boundMatch = match;
                    _boundMatch.MatchEnded += HandleMatchEnded;
                }
            }

            if (_boundSettings == null)
                BindSettingsController(CoopSettingsController.Shared);

#if LS_HAS_NGO
            if (_boundNetworkManager == null && NetworkManager.Singleton != null)
            {
                _boundNetworkManager = NetworkManager.Singleton;
                _boundNetworkManager.OnClientDisconnectCallback += HandleNgoClientDisconnected;
            }
#endif
        }

        private void BindSettingsController(CoopSettingsController controller)
        {
            if (controller == null)
                return;

            if (_boundSettings != null && _boundSettings != controller)
                _boundSettings.VideoSettingsApplied -= HandleVideoSettingsApplied;

            _boundSettings = controller;
            _boundSettings.VideoSettingsApplied -= HandleVideoSettingsApplied;
            _boundSettings.VideoSettingsApplied += HandleVideoSettingsApplied;
        }

        private void UnbindRuntimeHooks()
        {
            if (_boundBootstrap != null)
            {
                _boundBootstrap.HostDroppedLocally -= HandleHostDroppedLocally;
                _boundBootstrap = null;
            }

            if (_boundMatch != null)
            {
                _boundMatch.MatchEnded -= HandleMatchEnded;
                _boundMatch = null;
            }

            if (_boundSettings != null)
            {
                _boundSettings.VideoSettingsApplied -= HandleVideoSettingsApplied;
                _boundSettings = null;
            }

#if LS_HAS_NGO
            if (_boundNetworkManager != null)
            {
                _boundNetworkManager.OnClientDisconnectCallback -= HandleNgoClientDisconnected;
                _boundNetworkManager = null;
            }
#endif
        }

        private void HandleHostDroppedLocally(string _)
        {
            FlushOnHostDrop();
        }

        private void HandleMatchEnded(MatchPhase endPhase)
        {
            if (_activeSessionCommitted)
                return;

            CoopZombieMatchController match = _boundMatch ?? CoopZombieMatchController.Instance;
            int waveReached = match != null ? Math.Max(_sessionHighestWave, match.CurrentWave) : _sessionHighestWave;
            float exfilSeconds = match != null && match.ExfilSiegeController != null
                ? match.ExfilSiegeController.ExfilElapsedSeconds
                : 0f;

            MatchOutcomeType outcomeType = endPhase == MatchPhase.VictoryExfil
                ? MatchOutcomeType.VictoryExfil
                : MatchOutcomeType.SquadWipe;

            var summary = new MatchOutcomeSummary(
                _activeSessionId,
                _activeMapId,
                outcomeType,
                waveReached,
                _sessionTotalXp,
                exfilSeconds,
                _sessionKills,
                _sessionHeadshots);
            CommitMatchOutcome(in summary);
        }

        private void HandleVideoSettingsApplied(VideoConfig cfg)
        {
            if (_isSyncingSettings)
                return;

            AccessibilityProfileSettings current = CurrentProfile.Accessibility;
            if (current.ReducedGore == cfg.ReducedGore && current.ColorblindMode == cfg.ColorblindMode)
                return;

            _isSyncingSettings = true;
            try
            {
                current.ReducedGore = cfg.ReducedGore;
                current.ColorblindMode = cfg.ColorblindMode;
                ApplyAccessibilitySettings(in current, persist: true);
            }
            finally
            {
                _isSyncingSettings = false;
            }
        }

#if LS_HAS_NGO
        private void HandleNgoClientDisconnected(ulong clientId)
        {
            if (_boundNetworkManager == null)
                return;

            if (!_boundNetworkManager.IsServer &&
                (clientId == _boundNetworkManager.LocalClientId || clientId == NetworkManager.ServerClientId))
            {
                FlushOnHostDrop();
            }
        }
#endif

        private void FlushPendingDeltaInternal(bool markHostDropFlushed)
        {
            long xpDelta = Math.Max(0L, _sessionTotalXp - _flushedXp);
            BuildUnflushedDeltas(null, null);
            bool waveImproved = _sessionHighestWave > _flushedHighestWave;

            if (xpDelta > 0L || _deltaKillsScratch.Count > 0 || _deltaHeadshotsScratch.Count > 0 || waveImproved)
            {
                _currentProfile = _store.FlushHostDropProgress(
                    _accountId,
                    xpDelta,
                    _deltaKillsScratch,
                    _deltaHeadshotsScratch,
                    _activeMapId,
                    _sessionHighestWave);
            }

            _deltaKillsScratch.Clear();
            _deltaHeadshotsScratch.Clear();
            MarkCurrentSessionWatermarksFlushed();

            if (markHostDropFlushed)
            {
                HostDropFlushCount++;
                HostDropFlushed?.Invoke(_currentProfile);
            }

            ProfileUpdated?.Invoke(_currentProfile);
        }

        private void BuildUnflushedDeltas(
            IReadOnlyDictionary<string, int> extraKills,
            IReadOnlyDictionary<string, int> extraHeadshots)
        {
            _deltaKillsScratch.Clear();
            _deltaHeadshotsScratch.Clear();

            foreach (var kv in _sessionKills)
            {
                _flushedKills.TryGetValue(kv.Key, out int flushed);
                int delta = Math.Max(0, kv.Value - flushed);
                if (delta > 0)
                    _deltaKillsScratch[kv.Key] = delta;
            }

            if (extraKills != null)
            {
                foreach (var kv in extraKills)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0) continue;
                    string key = kv.Key.Trim();
                    _flushedKills.TryGetValue(key, out int flushed);
                    int targetTotal = Math.Max(_sessionKills.TryGetValue(key, out int tracked) ? tracked : 0, kv.Value);
                    int delta = Math.Max(0, targetTotal - flushed);
                    if (delta > 0)
                        _deltaKillsScratch[key] = delta;
                }
            }

            foreach (var kv in _sessionHeadshots)
            {
                _flushedHeadshots.TryGetValue(kv.Key, out int flushed);
                int delta = Math.Max(0, kv.Value - flushed);
                if (delta > 0)
                    _deltaHeadshotsScratch[kv.Key] = delta;
            }

            if (extraHeadshots != null)
            {
                foreach (var kv in extraHeadshots)
                {
                    if (string.IsNullOrWhiteSpace(kv.Key) || kv.Value <= 0) continue;
                    string key = kv.Key.Trim();
                    _flushedHeadshots.TryGetValue(key, out int flushed);
                    int targetTotal = Math.Max(_sessionHeadshots.TryGetValue(key, out int tracked) ? tracked : 0, kv.Value);
                    int delta = Math.Max(0, targetTotal - flushed);
                    if (delta > 0)
                        _deltaHeadshotsScratch[key] = delta;
                }
            }
        }

        private void MarkCurrentSessionWatermarksFlushed()
        {
            _flushedXp = Math.Max(_flushedXp, _sessionTotalXp);
            _flushedHighestWave = Math.Max(_flushedHighestWave, _sessionHighestWave);

            foreach (var kv in _sessionKills)
            {
                _flushedKills.TryGetValue(kv.Key, out int existing);
                if (kv.Value > existing)
                    _flushedKills[kv.Key] = kv.Value;
            }

            foreach (var kv in _sessionHeadshots)
            {
                _flushedHeadshots.TryGetValue(kv.Key, out int existing);
                if (kv.Value > existing)
                    _flushedHeadshots[kv.Key] = kv.Value;
            }
        }

        private void ResetSessionTracking()
        {
            _activeSessionId = string.Empty;
            _hasActiveSession = false;
            _activeSessionCommitted = false;
            _hasFlushedActiveHostDrop = false;
            _sessionTotalXp = 0L;
            _flushedXp = 0L;
            _sessionHighestWave = 0;
            _flushedHighestWave = 0;
            _sessionKills.Clear();
            _sessionHeadshots.Clear();
            _flushedKills.Clear();
            _flushedHeadshots.Clear();
            _deltaKillsScratch.Clear();
            _deltaHeadshotsScratch.Clear();
        }

        private void LoadOrRecoverProfileInternal()
        {
            LastLoadResult = _store.LoadOrRecover(_accountId);
            _currentProfile = LastLoadResult.Profile ?? new MetaProfileData { SteamId = _accountId.Value };
            _currentProfile.Accessibility = _currentProfile.Accessibility.Sanitize();

            if (LastLoadResult.Status == ProfileLoadStatus.RecoveredFromBackupQuarantinedPrimary)
            {
                Debug.LogWarning(
                    "[CoopMetaProfileService] Primary profile corrupted/missing; recovered from .bak (" +
                    LastLoadResult.TelemetryCode + ").");
            }
            else if (LastLoadResult.TelemetryCode == "META_PROFILE_BOTH_CORRUPT_RESET_DEFAULT")
            {
                Debug.LogWarning(
                    "[CoopMetaProfileService] Both primary and .bak profiles unreadable; initialized clean default profile.");
            }
        }

        private void ApplyAccessibilityToActiveHuds(in AccessibilityProfileSettings settings)
        {
            CoopZombiesHud[] huds = FindObjectsByType<CoopZombiesHud>(FindObjectsInactive.Include);

            RgbaColor healthyRgba = ArmoryCosmeticCatalog.GetAccessibilityColor(settings.ColorblindMode, AccessibilityUiRole.SquadHealthyRing);
            RgbaColor lowRgba = ArmoryCosmeticCatalog.GetAccessibilityColor(settings.ColorblindMode, AccessibilityUiRole.SquadLowHealthRing);
            var healthyColor = new Color(healthyRgba.R, healthyRgba.G, healthyRgba.B, healthyRgba.A);
            var lowColor = new Color(lowRgba.R, lowRgba.G, lowRgba.B, lowRgba.A);

            for (int i = 0; i < huds.Length; i++)
            {
                CoopZombiesHud hud = huds[i];
                if (hud == null || hud.HudCanvas == null)
                    continue;

                CanvasScaler scaler = hud.HudCanvas.GetComponent<CanvasScaler>();
                if (scaler != null)
                {
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                    scaler.referenceResolution = new Vector2(1920f / settings.UiScale, 1080f / settings.UiScale);
                    scaler.matchWidthOrHeight = 0.5f;
                }

                Transform canvasRoot = hud.HudCanvas.transform;
                for (int c = 1; c <= CoopZombiesHud.MaxTeammateCards; c++)
                {
                    Transform card = canvasRoot.Find("SquadCard_" + c.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    if (card == null)
                        continue;

                    Transform ringFillTr = card.Find("RingBg/RingFill");
                    if (ringFillTr != null)
                    {
                        Image ringImg = ringFillTr.GetComponent<Image>();
                        if (ringImg != null)
                            ringImg.color = ringImg.fillAmount < 0.35f ? lowColor : healthyColor;
                    }

                    Transform barFillTr = card.Find("BarBg/Fill");
                    if (barFillTr != null)
                    {
                        Image barImg = barFillTr.GetComponent<Image>();
                        if (barImg != null)
                            barImg.color = barImg.fillAmount < 0.35f ? lowColor : healthyColor;
                    }
                }
            }
        }

        private static string ResolveDefaultProfileDirectory()
        {
            return Path.Combine(Application.persistentDataPath, "CoopZombies", "Profiles");
        }

        private static void HandleStoreTelemetry(string telemetryCode)
        {
            Debug.LogWarning("[MetaProfileStore] Telemetry: " + telemetryCode);
        }
    }
}
