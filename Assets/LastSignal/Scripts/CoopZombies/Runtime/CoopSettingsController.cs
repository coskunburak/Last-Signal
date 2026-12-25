using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using LastSignal.CoopZombies.Domain;
using TMPro;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace LastSignal.CoopZombies.Runtime
{
    public enum AudioBusKind : byte
    {
        Master = 0,
        Sfx = 1,
        Music = 2,
        VoiceDialogue = 3,
        Ambient = 4
    }

    [Serializable]
    public struct VideoConfig : IEquatable<VideoConfig>
    {
        public float FieldOfViewDegrees;
        public int QualityLevelIndex;
        public bool EnableStpUpscaling;
        public float RenderScale;
        public bool VSyncEnabled;
        public int TargetFrameRate;
        public FullScreenMode FullScreenMode;
        public bool ReducedGore;
        public ColorblindPaletteMode ColorblindMode;

        public static VideoConfig CreateDefault()
        {
            return new VideoConfig
            {
                FieldOfViewDegrees = 90f,
                QualityLevelIndex = 0,
                EnableStpUpscaling = false,
                RenderScale = 1.0f,
                VSyncEnabled = true,
                TargetFrameRate = 0,
                FullScreenMode = FullScreenMode.FullScreenWindow,
                ReducedGore = false,
                ColorblindMode = ColorblindPaletteMode.Default
            };
        }

        public bool Equals(VideoConfig other)
        {
            return FieldOfViewDegrees.Equals(other.FieldOfViewDegrees)
                && QualityLevelIndex == other.QualityLevelIndex
                && EnableStpUpscaling == other.EnableStpUpscaling
                && RenderScale.Equals(other.RenderScale)
                && VSyncEnabled == other.VSyncEnabled
                && TargetFrameRate == other.TargetFrameRate
                && FullScreenMode == other.FullScreenMode
                && ReducedGore == other.ReducedGore
                && ColorblindMode == other.ColorblindMode;
        }

        public override bool Equals(object obj) => obj is VideoConfig other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = FieldOfViewDegrees.GetHashCode();
                hash = (hash * 397) ^ QualityLevelIndex;
                hash = (hash * 397) ^ EnableStpUpscaling.GetHashCode();
                hash = (hash * 397) ^ RenderScale.GetHashCode();
                hash = (hash * 397) ^ VSyncEnabled.GetHashCode();
                hash = (hash * 397) ^ TargetFrameRate;
                hash = (hash * 397) ^ (int)FullScreenMode;
                hash = (hash * 397) ^ ReducedGore.GetHashCode();
                hash = (hash * 397) ^ (int)ColorblindMode;
                return hash;
            }
        }
    }

    [Serializable]
    public struct AudioBusVolumes : IEquatable<AudioBusVolumes>
    {
        public float Master;
        public float Sfx;
        public float Music;
        public float VoiceDialogue;
        public float Ambient;

        public static AudioBusVolumes CreateDefault()
        {
            return new AudioBusVolumes
            {
                Master = 1.0f,
                Sfx = 1.0f,
                Music = 0.85f,
                VoiceDialogue = 1.0f,
                Ambient = 0.90f
            };
        }

        public static float LinearToDecibels(float linear01)
        {
            float clamped = Mathf.Clamp01(float.IsNaN(linear01) || float.IsInfinity(linear01) ? 0f : linear01);
            if (clamped <= 0.0001f)
                return -80f;
            return Mathf.Clamp(20f * Mathf.Log10(clamped), -80f, 0f);
        }

        public float GetBus(AudioBusKind bus)
        {
            switch (bus)
            {
                case AudioBusKind.Master: return Master;
                case AudioBusKind.Sfx: return Sfx;
                case AudioBusKind.Music: return Music;
                case AudioBusKind.VoiceDialogue: return VoiceDialogue;
                case AudioBusKind.Ambient: return Ambient;
                default: return 1.0f;
            }
        }

        public void SetBus(AudioBusKind bus, float value)
        {
            float clamped = Mathf.Clamp01(float.IsNaN(value) || float.IsInfinity(value) ? 1f : value);
            switch (bus)
            {
                case AudioBusKind.Master: Master = clamped; break;
                case AudioBusKind.Sfx: Sfx = clamped; break;
                case AudioBusKind.Music: Music = clamped; break;
                case AudioBusKind.VoiceDialogue: VoiceDialogue = clamped; break;
                case AudioBusKind.Ambient: Ambient = clamped; break;
            }
        }

        public bool Equals(AudioBusVolumes other)
        {
            return Master.Equals(other.Master)
                && Sfx.Equals(other.Sfx)
                && Music.Equals(other.Music)
                && VoiceDialogue.Equals(other.VoiceDialogue)
                && Ambient.Equals(other.Ambient);
        }

        public override bool Equals(object obj) => obj is AudioBusVolumes other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Master.GetHashCode();
                hash = (hash * 397) ^ Sfx.GetHashCode();
                hash = (hash * 397) ^ Music.GetHashCode();
                hash = (hash * 397) ^ VoiceDialogue.GetHashCode();
                hash = (hash * 397) ^ Ambient.GetHashCode();
                return hash;
            }
        }
    }

    /// <summary>
    /// S037 Authoritative Settings Controller:
    /// Manages Video (FOV, Quality, URP 17.5.0 STP Upscaling, Accessibility),
    /// Audio across 5 mixer buses (Master, Effects, Music, Voice, Ambience),
    /// and New Input System rebind overrides persisted via CultureInfo.InvariantCulture and Path.Combine.
    /// </summary>
    public sealed class CoopSettingsController : IDisposable
    {
        public const float MinFovDegrees = 75f;
        public const float MaxFovDegrees = 105f;
        public const float MinRenderScale = 0.50f;
        public const float MaxStpRenderScale = 1.00f;
        public const float MaxStandardRenderScale = 2.00f;

        public const string MasterVolumeParam = "MasterVolume";
        public const string SfxVolumeParam = "EffectsVolume";
        public const string MusicVolumeParam = "MusicVolume";
        public const string VoiceVolumeParam = "VoiceVolume";
        public const string AmbientVolumeParam = "AmbienceVolume";

        private const string SettingsFileName = "settings.json";
        private const string RebindsFileName = "input_rebinds.json";

        private static CoopSettingsController _shared;

        public static CoopSettingsController Shared
        {
            get
            {
                if (_shared == null)
                    _shared = new CoopSettingsController();
                return _shared;
            }
        }

        private readonly string _settingsDirectory;
        private readonly string _settingsFilePath;
        private readonly string _inputRebindsFilePath;

        private AudioMixer _audioMixer;
        private InputActionAsset _inputActions;
        private UniversalRenderPipelineAsset _urpAssetOverride;
        private InputActionRebindingExtensions.RebindingOperation _activeRebindOp;
        private Action<bool, string> _pendingRebindCallback;
        private VideoConfig _currentVideoConfig;
        private AudioBusVolumes _currentAudioVolumes;
        private string _lastSavedRebindsJson = "{}";
        private string _activeRebindActionName = string.Empty;
        private bool _disposed;

        public VideoConfig CurrentVideoConfig => _currentVideoConfig;
        public AudioBusVolumes CurrentAudioVolumes => _currentAudioVolumes;
        public string SettingsDirectory => _settingsDirectory;
        public string SettingsFilePath => _settingsFilePath;
        public string InputRebindsFilePath => _inputRebindsFilePath;
        public string LastSavedRebindsJson => _lastSavedRebindsJson;
        public bool IsRebinding => _activeRebindOp != null;
        public string ActiveRebindActionName => _activeRebindActionName;
        public AudioMixer BoundAudioMixer => _audioMixer;
        public InputActionAsset BoundInputActions => _inputActions;
        public bool LastAppliedStpEnabled { get; private set; }
        public float LastAppliedRenderScale { get; private set; } = 1.0f;

        public event Action<VideoConfig> VideoSettingsApplied;
        public event Action<AudioBusVolumes> AudioSettingsApplied;
        public event Action<string> InputRebindsChanged;
        public event Action<bool, string> RebindCompleted;

        public CoopSettingsController()
            : this(Path.Combine(Application.persistentDataPath, "LastSignal", "Settings"))
        {
        }

        public CoopSettingsController(
            string settingsDirectory,
            AudioMixer audioMixer = null,
            InputActionAsset inputActions = null,
            UniversalRenderPipelineAsset urpAssetOverride = null)
        {
            _settingsDirectory = string.IsNullOrWhiteSpace(settingsDirectory)
                ? Path.Combine(Application.persistentDataPath, "LastSignal", "Settings")
                : settingsDirectory;
            _settingsFilePath = Path.Combine(_settingsDirectory, SettingsFileName);
            _inputRebindsFilePath = Path.Combine(_settingsDirectory, RebindsFileName);
            _currentVideoConfig = VideoConfig.CreateDefault();
            _currentAudioVolumes = AudioBusVolumes.CreateDefault();
            _audioMixer = audioMixer;
            _inputActions = inputActions;
            _urpAssetOverride = urpAssetOverride;
        }

        public void BindDependencies(
            AudioMixer audioMixer,
            InputActionAsset inputActions,
            UniversalRenderPipelineAsset urpAssetOverride = null)
        {
            if (audioMixer != null)
                _audioMixer = audioMixer;
            if (inputActions != null)
                _inputActions = inputActions;
            if (urpAssetOverride != null)
                _urpAssetOverride = urpAssetOverride;
        }

        public void ApplyVideoSettings(VideoConfig cfg)
        {
            float clampedFov = float.IsNaN(cfg.FieldOfViewDegrees) || float.IsInfinity(cfg.FieldOfViewDegrees)
                ? 90f
                : Mathf.Clamp(cfg.FieldOfViewDegrees, MinFovDegrees, MaxFovDegrees);

            int qualityCount = QualitySettings.names != null ? QualitySettings.names.Length : 0;
            int clampedQuality = qualityCount > 0
                ? Mathf.Clamp(cfg.QualityLevelIndex, 0, qualityCount - 1)
                : Mathf.Max(0, cfg.QualityLevelIndex);

            float maxScale = cfg.EnableStpUpscaling ? MaxStpRenderScale : MaxStandardRenderScale;
            float rawScale = float.IsNaN(cfg.RenderScale) || float.IsInfinity(cfg.RenderScale) ? 1.0f : cfg.RenderScale;
            float clampedScale = Mathf.Clamp(rawScale, MinRenderScale, maxScale);

            cfg.FieldOfViewDegrees = clampedFov;
            cfg.QualityLevelIndex = clampedQuality;
            cfg.RenderScale = clampedScale;
            cfg.TargetFrameRate = cfg.TargetFrameRate <= 0 ? 0 : Mathf.Clamp(cfg.TargetFrameRate, 30, 360);

            if (qualityCount > 0 && QualitySettings.GetQualityLevel() != clampedQuality)
                QualitySettings.SetQualityLevel(clampedQuality, applyExpensiveChanges: true);

            QualitySettings.vSyncCount = cfg.VSyncEnabled ? 1 : 0;
            if (!Application.isBatchMode)
            {
                Application.targetFrameRate = cfg.VSyncEnabled ? -1 : cfg.TargetFrameRate;
            }

            UniversalRenderPipelineAsset urpAsset = ResolveActiveUrpAsset();
            if (urpAsset != null)
            {
                urpAsset.renderScale = clampedScale;
#if ENABLE_UPSCALER_FRAMEWORK
                urpAsset.upscalerName = cfg.EnableStpUpscaling ? global::STPIUpscaler.upscalerName : string.Empty;
#else
                urpAsset.upscalingFilter = cfg.EnableStpUpscaling
                    ? UpscalingFilterSelection.STP
                    : UpscalingFilterSelection.Auto;
#endif
                LastAppliedStpEnabled = urpAsset.isStpUsed || cfg.EnableStpUpscaling;
                LastAppliedRenderScale = urpAsset.renderScale;
            }
            else
            {
                LastAppliedStpEnabled = cfg.EnableStpUpscaling;
                LastAppliedRenderScale = clampedScale;
            }

            ApplyActiveCameraFov(clampedFov);

            // Accessibility parity: Reduced Gore & Colorblind palette never strip Crawlers, hitmarkers, or threat audio cues.
            CoopGoreSettings.SetReducedGore(cfg.ReducedGore, persist: false);
            CoopHitmarkerPresenter[] hitmarkers = UnityEngine.Object.FindObjectsByType<CoopHitmarkerPresenter>(FindObjectsInactive.Include);
            for (int i = 0; i < hitmarkers.Length; i++)
            {
                if (hitmarkers[i] != null)
                    hitmarkers[i].SetColorblindMode(cfg.ColorblindMode);
            }

            _currentVideoConfig = cfg;
            VideoSettingsApplied?.Invoke(cfg);
        }

        public void ApplyAudioSettings(AudioBusVolumes volumes)
        {
            volumes.Master = Mathf.Clamp01(volumes.Master);
            volumes.Sfx = Mathf.Clamp01(volumes.Sfx);
            volumes.Music = Mathf.Clamp01(volumes.Music);
            volumes.VoiceDialogue = Mathf.Clamp01(volumes.VoiceDialogue);
            volumes.Ambient = Mathf.Clamp01(volumes.Ambient);

            _currentAudioVolumes = volumes;
            ApplyMixerBus(MasterVolumeParam, volumes.Master);
            ApplyMixerBus(SfxVolumeParam, volumes.Sfx);
            ApplyMixerBus(MusicVolumeParam, volumes.Music);
            ApplyMixerBus(VoiceVolumeParam, volumes.VoiceDialogue);
            ApplyMixerBus(AmbientVolumeParam, volumes.Ambient);

            AudioListener.volume = volumes.Master;
            AudioSettingsApplied?.Invoke(volumes);
        }

        public void SetAudioBusVolume(AudioBusKind bus, float linear01)
        {
            AudioBusVolumes updated = _currentAudioVolumes;
            updated.SetBus(bus, linear01);
            ApplyAudioSettings(updated);
        }

        public float GetAudioBusVolume(AudioBusKind bus)
        {
            return _currentAudioVolumes.GetBus(bus);
        }

        public void SaveInputRebindsJson()
        {
            string json = _inputActions != null
                ? _inputActions.SaveBindingOverridesAsJson()
                : "{}";

            if (string.IsNullOrWhiteSpace(json))
                json = "{}";

            WriteTextAtomically(_inputRebindsFilePath, json);
            _lastSavedRebindsJson = json;
            InputRebindsChanged?.Invoke(json);
        }

        public bool LoadInputRebindsJson()
        {
            if (!File.Exists(_inputRebindsFilePath))
                return false;

            try
            {
                string json = File.ReadAllText(_inputRebindsFilePath, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json))
                    return false;

                _lastSavedRebindsJson = json;
                if (_inputActions != null)
                    _inputActions.LoadBindingOverridesFromJson(json);

                InputRebindsChanged?.Invoke(json);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CoopSettingsController] Failed to load input rebinds JSON: " + ex.Message);
                return false;
            }
        }

        public void ResetAllInputRebinds()
        {
            CancelInteractiveRebind();
            if (_inputActions != null)
                _inputActions.RemoveAllBindingOverrides();

            SaveInputRebindsJson();
        }

        public bool ApplyBindingOverrideDirect(string actionName, int bindingIndex, string overridePath)
        {
            if (_inputActions == null || string.IsNullOrWhiteSpace(actionName) || string.IsNullOrWhiteSpace(overridePath))
                return false;

            InputAction action = ResolveInputAction(actionName);
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
                return false;

            action.ApplyBindingOverride(bindingIndex, overridePath.Trim());
            return true;
        }

        public string GetBindingDisplayString(string actionName, int bindingIndex = 0)
        {
            if (_inputActions == null || string.IsNullOrWhiteSpace(actionName))
                return "Unbound";

            InputAction action = ResolveInputAction(actionName);
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
                return "Unbound";

            string display = action.GetBindingDisplayString(bindingIndex);
            return string.IsNullOrEmpty(display) ? "Unbound" : display;
        }

        public int FindPreferredKeyboardBindingIndex(string actionName)
        {
            if (_inputActions == null || string.IsNullOrWhiteSpace(actionName))
                return -1;

            InputAction action = ResolveInputAction(actionName);
            if (action == null)
                return -1;

            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite || b.isPartOfComposite)
                    continue;
                string path = b.effectivePath ?? b.path ?? string.Empty;
                if (path.IndexOf("<Keyboard>", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    path.IndexOf("<Mouse>", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return i;
                }
            }

            for (int i = 0; i < action.bindings.Count; i++)
            {
                if (!action.bindings[i].isComposite)
                    return i;
            }

            return -1;
        }

        public bool StartInteractiveRebind(string actionName, int bindingIndex = 0, Action<bool, string> onFinished = null)
        {
            if (_disposed || _inputActions == null || string.IsNullOrWhiteSpace(actionName))
                return false;

            InputAction action = ResolveInputAction(actionName);
            if (action == null || bindingIndex < 0 || bindingIndex >= action.bindings.Count)
                return false;

            CancelInteractiveRebind();

            bool wasEnabled = action.enabled;
            if (wasEnabled)
                action.Disable();

            _activeRebindActionName = action.name;
            _pendingRebindCallback = onFinished;

            _activeRebindOp = action.PerformInteractiveRebinding(bindingIndex)
                .WithControlsExcluding("Mouse/position")
                .WithControlsExcluding("Mouse/delta")
                .WithCancelingThrough("<Keyboard>/escape")
                .OnCancel(op =>
                {
                    FinishRebindOperation(action, wasEnabled, succeeded: false, op);
                })
                .OnComplete(op =>
                {
                    FinishRebindOperation(action, wasEnabled, succeeded: true, op);
                });

            _activeRebindOp.Start();
            return true;
        }

        public void CancelInteractiveRebind()
        {
            if (_activeRebindOp == null)
                return;

            var op = _activeRebindOp;
            _activeRebindOp = null;
            _activeRebindActionName = string.Empty;
            var cb = _pendingRebindCallback;
            _pendingRebindCallback = null;

            op.Cancel();
            op.Dispose();
            cb?.Invoke(false, string.Empty);
        }

        public bool SaveSettingsJson()
        {
            try
            {
                string json = SerializeSettingsInvariant(_currentVideoConfig, _currentAudioVolumes);
                WriteTextAtomically(_settingsFilePath, json);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CoopSettingsController] Failed to save settings JSON: " + ex.Message);
                return false;
            }
        }

        public bool LoadSettingsJson(bool applyLoaded = true)
        {
            if (!File.Exists(_settingsFilePath))
                return false;

            try
            {
                string json = File.ReadAllText(_settingsFilePath, Encoding.UTF8);
                if (!TryDeserializeSettingsInvariant(json, out VideoConfig video, out AudioBusVolumes audio))
                    return false;

                _currentVideoConfig = video;
                _currentAudioVolumes = audio;

                if (applyLoaded)
                {
                    ApplyVideoSettings(video);
                    ApplyAudioSettings(audio);
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[CoopSettingsController] Failed to load settings JSON: " + ex.Message);
                return false;
            }
        }

        public void LoadAllAndApply()
        {
            if (!LoadSettingsJson(applyLoaded: true))
            {
                ApplyVideoSettings(_currentVideoConfig);
                ApplyAudioSettings(_currentAudioVolumes);
            }

            LoadInputRebindsJson();
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            CancelInteractiveRebind();
            VideoSettingsApplied = null;
            AudioSettingsApplied = null;
            InputRebindsChanged = null;
            RebindCompleted = null;
        }

        private void FinishRebindOperation(
            InputAction action,
            bool restoreEnabled,
            bool succeeded,
            InputActionRebindingExtensions.RebindingOperation op)
        {
            string completedAction = _activeRebindActionName;
            _activeRebindOp = null;
            _activeRebindActionName = string.Empty;

            if (restoreEnabled && action != null && !action.enabled)
                action.Enable();

            op?.Dispose();

            if (succeeded)
                SaveInputRebindsJson();

            var cb = _pendingRebindCallback;
            _pendingRebindCallback = null;
            cb?.Invoke(succeeded, completedAction);
            RebindCompleted?.Invoke(succeeded, completedAction);
        }

        private InputAction ResolveInputAction(string actionName)
        {
            if (_inputActions == null || string.IsNullOrWhiteSpace(actionName))
                return null;

            string trimmed = actionName.Trim();
            InputAction direct = _inputActions.FindAction(trimmed, throwIfNotFound: false);
            if (direct != null)
                return direct;

            return _inputActions.FindAction("Player/" + trimmed, throwIfNotFound: false);
        }

        private UniversalRenderPipelineAsset ResolveActiveUrpAsset()
        {
            if (_urpAssetOverride != null)
                return _urpAssetOverride;

            if (QualitySettings.renderPipeline is UniversalRenderPipelineAsset qualityUrp)
                return qualityUrp;

            return GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        }

        private static void ApplyActiveCameraFov(float fovDegrees)
        {
            CoopPlayerController[] players = UnityEngine.Object.FindObjectsByType<CoopPlayerController>(FindObjectsInactive.Exclude);

            bool appliedToPlayer = false;
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null)
                {
                    players[i].SetBaseFovDegrees(fovDegrees);
                    appliedToPlayer = true;
                }
            }

            if (!appliedToPlayer && Camera.main != null)
                Camera.main.fieldOfView = fovDegrees;
        }

        private void ApplyMixerBus(string exposedParam, float linear01)
        {
            if (_audioMixer == null || string.IsNullOrEmpty(exposedParam))
                return;

            _audioMixer.SetFloat(exposedParam, AudioBusVolumes.LinearToDecibels(linear01));
        }

        private static void WriteTextAtomically(string targetPath, string content)
        {
            string directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            string tempPath = targetPath + ".tmp";
            File.WriteAllText(tempPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            if (File.Exists(targetPath))
                File.Delete(targetPath);

            File.Move(tempPath, targetPath);
        }

        private static string SerializeSettingsInvariant(in VideoConfig video, in AudioBusVolumes audio)
        {
            var sb = new StringBuilder(512);
            sb.Append("{\n");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fov\": {0:F2},\n", video.FieldOfViewDegrees);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"quality\": {0},\n", video.QualityLevelIndex);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"stp\": {0},\n", video.EnableStpUpscaling ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"renderScale\": {0:F3},\n", video.RenderScale);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"vsync\": {0},\n", video.VSyncEnabled ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"targetFps\": {0},\n", video.TargetFrameRate);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"fullScreenMode\": {0},\n", (int)video.FullScreenMode);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"reducedGore\": {0},\n", video.ReducedGore ? "true" : "false");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"colorblindMode\": {0},\n", (int)video.ColorblindMode);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"masterVol\": {0:F4},\n", audio.Master);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"sfxVol\": {0:F4},\n", audio.Sfx);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"musicVol\": {0:F4},\n", audio.Music);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"voiceVol\": {0:F4},\n", audio.VoiceDialogue);
            sb.AppendFormat(CultureInfo.InvariantCulture, "  \"ambientVol\": {0:F4}\n", audio.Ambient);
            sb.Append("}\n");
            return sb.ToString();
        }

        private static bool TryDeserializeSettingsInvariant(string json, out VideoConfig video, out AudioBusVolumes audio)
        {
            video = VideoConfig.CreateDefault();
            audio = AudioBusVolumes.CreateDefault();
            if (string.IsNullOrWhiteSpace(json))
                return false;

            if (TryExtractFloat(json, "fov", out float fov)) video.FieldOfViewDegrees = fov;
            if (TryExtractInt(json, "quality", out int quality)) video.QualityLevelIndex = quality;
            if (TryExtractBool(json, "stp", out bool stp)) video.EnableStpUpscaling = stp;
            if (TryExtractFloat(json, "renderScale", out float scale)) video.RenderScale = scale;
            if (TryExtractBool(json, "vsync", out bool vsync)) video.VSyncEnabled = vsync;
            if (TryExtractInt(json, "targetFps", out int fps)) video.TargetFrameRate = fps;
            if (TryExtractInt(json, "fullScreenMode", out int fsMode)) video.FullScreenMode = (FullScreenMode)fsMode;
            if (TryExtractBool(json, "reducedGore", out bool gore)) video.ReducedGore = gore;
            if (TryExtractInt(json, "colorblindMode", out int cbMode))
            {
                video.ColorblindMode = cbMode >= (int)ColorblindPaletteMode.Default && cbMode <= (int)ColorblindPaletteMode.Tritanopia
                    ? (ColorblindPaletteMode)cbMode
                    : ColorblindPaletteMode.Default;
            }

            if (TryExtractFloat(json, "masterVol", out float mVol)) audio.Master = mVol;
            if (TryExtractFloat(json, "sfxVol", out float sVol)) audio.Sfx = sVol;
            if (TryExtractFloat(json, "musicVol", out float muVol)) audio.Music = muVol;
            if (TryExtractFloat(json, "voiceVol", out float vVol)) audio.VoiceDialogue = vVol;
            if (TryExtractFloat(json, "ambientVol", out float aVol)) audio.Ambient = aVol;
            return true;
        }

        private static bool TryExtractRawValue(string json, string key, out string rawValue)
        {
            rawValue = string.Empty;
            string needle = "\"" + key + "\"";
            int keyIdx = json.IndexOf(needle, StringComparison.Ordinal);
            if (keyIdx < 0)
                return false;

            int colonIdx = json.IndexOf(':', keyIdx + needle.Length);
            if (colonIdx < 0)
                return false;

            int start = colonIdx + 1;
            while (start < json.Length && char.IsWhiteSpace(json[start]))
                start++;

            int end = start;
            while (end < json.Length && json[end] != ',' && json[end] != '}' && json[end] != '\n' && json[end] != '\r')
                end++;

            if (end <= start)
                return false;

            rawValue = json.Substring(start, end - start).Trim();
            return rawValue.Length > 0;
        }

        private static bool TryExtractFloat(string json, string key, out float value)
        {
            value = 0f;
            return TryExtractRawValue(json, key, out string raw)
                && float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryExtractInt(string json, string key, out int value)
        {
            value = 0;
            return TryExtractRawValue(json, key, out string raw)
                && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static bool TryExtractBool(string json, string key, out bool value)
        {
            value = false;
            if (!TryExtractRawValue(json, key, out string raw))
                return false;

            if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
            {
                value = true;
                return true;
            }
            if (string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase))
            {
                value = false;
                return true;
            }
            return false;
        }
    }

    public enum SettingsTabKind : byte
    {
        Video = 0,
        Audio = 1,
        Controls = 2
    }

    /// <summary>
    /// Responsive UGUI/TMP Settings Panel with Video, Audio (5 Buses), and New Input System Rebind tabs.
    /// Zero per-frame allocations (no Update loop; purely event-driven).
    /// </summary>
    public sealed class CoopSettingsUiPanel : MonoBehaviour
    {
        private static readonly string[] RebindableActionNames =
        {
            "Attack",
            "Aim",
            "Reload",
            "Interact",
            "Sprint",
            "Crouch",
            "Jump",
            "QuickMelee",
            "ToggleFlashlight",
            "TacticalPing",
            "Pause"
        };

        private static readonly string[] RebindableActionLabels =
        {
            "Fire / Primary",
            "Aim Down Sights",
            "Reload",
            "Interact / Revive",
            "Sprint / Slide",
            "Crouch",
            "Jump / Vault",
            "Quick Melee",
            "Flashlight",
            "Tactical Ping",
            "Pause Menu"
        };

        private sealed class RebindRowWidget
        {
            public string ActionName;
            public int BindingIndex;
            public Button BindButton;
            public TMP_Text KeyLabel;
        }

        private CoopSettingsController _controller;
        private GameObject _panelRoot;
        private GameObject _videoTabRoot;
        private GameObject _audioTabRoot;
        private GameObject _controlsTabRoot;
        private Button _videoTabButton;
        private Button _audioTabButton;
        private Button _controlsTabButton;
        private Button _closeButton;
        private Button _applySaveButton;
        private Button _resetBindsButton;

        private Slider _fovSlider;
        private TMP_Text _fovValueText;
        private Button _qualityCycleButton;
        private TMP_Text _qualityValueText;
        private Toggle _stpToggle;
        private Slider _renderScaleSlider;
        private TMP_Text _renderScaleValueText;
        private Toggle _vsyncToggle;
        private Toggle _reducedGoreToggle;
        private Button _colorblindCycleButton;
        private TMP_Text _colorblindValueText;

        private readonly Slider[] _busSliders = new Slider[5];
        private readonly TMP_Text[] _busValueTexts = new TMP_Text[5];
        private readonly List<RebindRowWidget> _rebindRows = new List<RebindRowWidget>(12);
        private TMP_Text _rebindStatusText;
        private Sprite _whiteSprite;
        private bool _uiBuilt;
        private bool _suppressUiCallbacks;
        private Action _onCloseRequested;

        public bool IsOpen => _panelRoot != null && _panelRoot.activeSelf;
        public SettingsTabKind ActiveTab { get; private set; } = SettingsTabKind.Video;

        public void Initialize(CoopSettingsController controller, Transform canvasRoot, Action onCloseRequested)
        {
            _controller = controller ?? CoopSettingsController.Shared;
            _onCloseRequested = onCloseRequested;

            if (!_uiBuilt && canvasRoot != null)
                BuildUi(canvasRoot);

            SyncControlsFromController();
        }

        public void Open(SettingsTabKind initialTab = SettingsTabKind.Video)
        {
            if (!_uiBuilt && transform is RectTransform)
                BuildUi(transform);

            if (_controller == null)
                _controller = CoopSettingsController.Shared;

            SyncControlsFromController();
            SelectTab(initialTab);

            if (_panelRoot != null)
                _panelRoot.SetActive(true);
        }

        public void Close()
        {
            _controller?.CancelInteractiveRebind();
            if (_panelRoot != null)
                _panelRoot.SetActive(false);
        }

        public void SelectTab(SettingsTabKind tab)
        {
            ActiveTab = tab;
            if (_videoTabRoot != null) _videoTabRoot.SetActive(tab == SettingsTabKind.Video);
            if (_audioTabRoot != null) _audioTabRoot.SetActive(tab == SettingsTabKind.Audio);
            if (_controlsTabRoot != null) _controlsTabRoot.SetActive(tab == SettingsTabKind.Controls);

            UpdateTabButtonVisual(_videoTabButton, tab == SettingsTabKind.Video);
            UpdateTabButtonVisual(_audioTabButton, tab == SettingsTabKind.Audio);
            UpdateTabButtonVisual(_controlsTabButton, tab == SettingsTabKind.Controls);
        }

        private void OnDisable()
        {
            _controller?.CancelInteractiveRebind();
        }

        private void OnDestroy()
        {
            UnbindUiEvents();
            if (_whiteSprite != null)
            {
                if (_whiteSprite.texture != null)
                    Destroy(_whiteSprite.texture);
                Destroy(_whiteSprite);
                _whiteSprite = null;
            }
        }

        private void BuildUi(Transform parent)
        {
            if (_uiBuilt)
                return;

            _uiBuilt = true;
            if (_whiteSprite == null)
            {
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();
                _whiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f));
            }

            _panelRoot = CreateBox(parent, "SettingsModalOverlay", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.05f, 0.88f)).gameObject;
            RectTransform card = CreateBox(_panelRoot.transform, "SettingsCard", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(920f, 620f), new Color(0.07f, 0.09f, 0.12f, 0.98f));

            CreateLabel(card, "Title", "SETTINGS", 26f, FontStyles.Bold, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -24f), new Vector2(360f, 36f));

            _videoTabButton = CreateActionButton(card, "VideoTabBtn", "VIDEO", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -72f), new Vector2(160f, 38f), () => SelectTab(SettingsTabKind.Video));
            _audioTabButton = CreateActionButton(card, "AudioTabBtn", "AUDIO (5 BUS)", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(198f, -72f), new Vector2(180f, 38f), () => SelectTab(SettingsTabKind.Audio));
            _controlsTabButton = CreateActionButton(card, "ControlsTabBtn", "CONTROLS", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(388f, -72f), new Vector2(160f, 38f), () => SelectTab(SettingsTabKind.Controls));

            _applySaveButton = CreateActionButton(card, "SaveSettingsBtn", "APPLY & SAVE", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-216f, 22f), new Vector2(180f, 40f), OnApplyAndSaveClicked);
            _closeButton = CreateActionButton(card, "CloseSettingsBtn", "BACK", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 22f), new Vector2(170f, 40f), OnCloseClicked);

            RectTransform contentArea = CreateBox(card, "ContentArea", new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -22f), new Vector2(-56f, -196f), new Color(0.05f, 0.07f, 0.10f, 0.95f));
            BuildVideoTab(contentArea);
            BuildAudioTab(contentArea);
            BuildControlsTab(contentArea);

            _panelRoot.SetActive(false);
        }

        private void BuildVideoTab(Transform parent)
        {
            _videoTabRoot = CreateContainer(parent, "VideoTab").gameObject;

            float y = -28f;
            CreateSliderRow(_videoTabRoot.transform, "FOV", "Field of View", 75f, 105f, y, out _fovSlider, out _fovValueText, OnFovChanged);
            y -= 58f;
            CreateCycleRow(_videoTabRoot.transform, "Quality", "Graphics Quality", y, out _qualityCycleButton, out _qualityValueText, OnCycleQualityClicked);
            y -= 58f;
            CreateToggleRow(_videoTabRoot.transform, "STP", "URP STP Upscaling", y, out _stpToggle, OnStpToggled);
            y -= 58f;
            CreateSliderRow(_videoTabRoot.transform, "RenderScale", "Render Scale", 0.50f, 1.50f, y, out _renderScaleSlider, out _renderScaleValueText, OnRenderScaleChanged);
            y -= 58f;
            CreateToggleRow(_videoTabRoot.transform, "VSync", "VSync", y, out _vsyncToggle, OnVSyncToggled);
            y -= 58f;
            CreateToggleRow(_videoTabRoot.transform, "ReducedGore", "Reduced Gore (Accessibility)", y, out _reducedGoreToggle, OnReducedGoreToggled);
            y -= 58f;
            CreateCycleRow(_videoTabRoot.transform, "Colorblind", "Colorblind Palette", y, out _colorblindCycleButton, out _colorblindValueText, OnCycleColorblindClicked);
        }

        private void BuildAudioTab(Transform parent)
        {
            _audioTabRoot = CreateContainer(parent, "AudioTab").gameObject;
            string[] labels =
            {
                "Master Bus (MasterVolume)",
                "Combat & SFX Bus (EffectsVolume)",
                "Music Bus (MusicVolume)",
                "Voice & Dialogue Bus (VoiceVolume)",
                "Ambient Bus (AmbienceVolume)"
            };

            float y = -34f;
            for (int i = 0; i < 5; i++)
            {
                int busIndex = i;
                CreateSliderRow(
                    _audioTabRoot.transform,
                    "AudioBus_" + i.ToString(CultureInfo.InvariantCulture),
                    labels[i],
                    0f,
                    1f,
                    y,
                    out _busSliders[i],
                    out _busValueTexts[i],
                    val => OnAudioBusSliderChanged((AudioBusKind)busIndex, val));
                y -= 66f;
            }
        }

        private void BuildControlsTab(Transform parent)
        {
            _controlsTabRoot = CreateContainer(parent, "ControlsTab").gameObject;
            _rebindStatusText = CreateLabel(
                _controlsTabRoot.transform,
                "RebindStatus",
                "Select an action to rebind (New Input System). Press Esc to cancel.",
                14f,
                FontStyles.Normal,
                TextAlignmentOptions.Left,
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(20f, -14f),
                new Vector2(-240f, 28f));

            _resetBindsButton = CreateActionButton(
                _controlsTabRoot.transform,
                "ResetRebindsBtn",
                "RESET DEFAULTS",
                new Vector2(1f, 1f),
                new Vector2(1f, 1f),
                new Vector2(-20f, -12f),
                new Vector2(180f, 32f),
                OnResetRebindsClicked);

            _rebindRows.Clear();
            float y = -52f;
            for (int i = 0; i < RebindableActionNames.Length; i++)
            {
                string actionName = RebindableActionNames[i];
                string labelText = RebindableActionLabels[i];

                CreateLabel(
                    _controlsTabRoot.transform,
                    "ActionLabel_" + actionName,
                    labelText,
                    15f,
                    FontStyles.Normal,
                    TextAlignmentOptions.Left,
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(24f, y),
                    new Vector2(380f, 28f));

                int rowIdx = _rebindRows.Count;
                Button btn = CreateActionButton(
                    _controlsTabRoot.transform,
                    "RebindBtn_" + actionName,
                    "...",
                    new Vector2(1f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(-24f, y),
                    new Vector2(220f, 28f),
                    () => OnRebindButtonClicked(rowIdx));

                TMP_Text btnLabel = btn.GetComponentInChildren<TMP_Text>();
                _rebindRows.Add(new RebindRowWidget
                {
                    ActionName = actionName,
                    BindingIndex = 0,
                    BindButton = btn,
                    KeyLabel = btnLabel
                });

                y -= 32f;
            }
        }

        private void SyncControlsFromController()
        {
            if (!_uiBuilt || _controller == null)
                return;

            _suppressUiCallbacks = true;
            try
            {
                VideoConfig v = _controller.CurrentVideoConfig;
                if (_fovSlider != null) _fovSlider.value = v.FieldOfViewDegrees;
                if (_fovValueText != null) _fovValueText.text = Mathf.RoundToInt(v.FieldOfViewDegrees).ToString(CultureInfo.InvariantCulture);
                if (_qualityValueText != null) _qualityValueText.text = ResolveQualityName(v.QualityLevelIndex);
                if (_stpToggle != null) _stpToggle.isOn = v.EnableStpUpscaling;
                if (_renderScaleSlider != null) _renderScaleSlider.value = v.RenderScale;
                if (_renderScaleValueText != null) _renderScaleValueText.text = v.RenderScale.ToString("F2", CultureInfo.InvariantCulture);
                if (_vsyncToggle != null) _vsyncToggle.isOn = v.VSyncEnabled;
                if (_reducedGoreToggle != null) _reducedGoreToggle.isOn = v.ReducedGore;
                if (_colorblindValueText != null) _colorblindValueText.text = v.ColorblindMode.ToString();

                AudioBusVolumes a = _controller.CurrentAudioVolumes;
                for (int i = 0; i < 5; i++)
                {
                    float val = a.GetBus((AudioBusKind)i);
                    if (_busSliders[i] != null) _busSliders[i].value = val;
                    if (_busValueTexts[i] != null)
                        _busValueTexts[i].text = Mathf.RoundToInt(val * 100f).ToString(CultureInfo.InvariantCulture) + "%";
                }

                RefreshRebindLabels();
            }
            finally
            {
                _suppressUiCallbacks = false;
            }
        }

        private void RefreshRebindLabels()
        {
            for (int i = 0; i < _rebindRows.Count; i++)
            {
                RebindRowWidget row = _rebindRows[i];
                int idx = _controller.FindPreferredKeyboardBindingIndex(row.ActionName);
                row.BindingIndex = idx >= 0 ? idx : 0;
                if (row.KeyLabel != null)
                    row.KeyLabel.text = _controller.GetBindingDisplayString(row.ActionName, row.BindingIndex);
            }
        }

        private void OnFovChanged(float value)
        {
            if (_suppressUiCallbacks) return;
            VideoConfig cfg = _controller.CurrentVideoConfig;
            cfg.FieldOfViewDegrees = value;
            _controller.ApplyVideoSettings(cfg);
            if (_fovValueText != null)
                _fovValueText.text = Mathf.RoundToInt(cfg.FieldOfViewDegrees).ToString(CultureInfo.InvariantCulture);
        }

        private void OnCycleQualityClicked()
        {
            string[] names = QualitySettings.names;
            int count = names != null && names.Length > 0 ? names.Length : 1;
            VideoConfig cfg = _controller.CurrentVideoConfig;
            cfg.QualityLevelIndex = (cfg.QualityLevelIndex + 1) % count;
            _controller.ApplyVideoSettings(cfg);
            if (_qualityValueText != null)
                _qualityValueText.text = ResolveQualityName(cfg.QualityLevelIndex);
        }

        private void OnStpToggled(bool enabled)
        {
            if (_suppressUiCallbacks) return;
            VideoConfig cfg = _controller.CurrentVideoConfig;
            cfg.EnableStpUpscaling = enabled;
            if (enabled && cfg.RenderScale > 1.0f)
                cfg.RenderScale = 0.85f;
            _controller.ApplyVideoSettings(cfg);
            SyncControlsFromController();
        }

        private void OnRenderScaleChanged(float value)
        {
            if (_suppressUiCallbacks) return;
            VideoConfig cfg = _controller.CurrentVideoConfig;
            cfg.RenderScale = value;
            _controller.ApplyVideoSettings(cfg);
            if (_renderScaleValueText != null)
                _renderScaleValueText.text = _controller.CurrentVideoConfig.RenderScale.ToString("F2", CultureInfo.InvariantCulture);
        }

        private void OnVSyncToggled(bool enabled)
        {
            if (_suppressUiCallbacks) return;
            VideoConfig cfg = _controller.CurrentVideoConfig;
            cfg.VSyncEnabled = enabled;
            _controller.ApplyVideoSettings(cfg);
        }

        private void OnReducedGoreToggled(bool enabled)
        {
            if (_suppressUiCallbacks) return;
            VideoConfig cfg = _controller.CurrentVideoConfig;
            cfg.ReducedGore = enabled;
            _controller.ApplyVideoSettings(cfg);
        }

        private void OnCycleColorblindClicked()
        {
            VideoConfig cfg = _controller.CurrentVideoConfig;
            cfg.ColorblindMode = (ColorblindPaletteMode)(((int)cfg.ColorblindMode + 1) % 4);
            _controller.ApplyVideoSettings(cfg);
            if (_colorblindValueText != null)
                _colorblindValueText.text = cfg.ColorblindMode.ToString();
        }

        private void OnAudioBusSliderChanged(AudioBusKind bus, float value)
        {
            if (_suppressUiCallbacks) return;
            _controller.SetAudioBusVolume(bus, value);
            int idx = (int)bus;
            if (idx >= 0 && idx < _busValueTexts.Length && _busValueTexts[idx] != null)
                _busValueTexts[idx].text = Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        }

        private void OnRebindButtonClicked(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _rebindRows.Count || _controller == null)
                return;

            RebindRowWidget row = _rebindRows[rowIndex];
            if (row.KeyLabel != null)
                row.KeyLabel.text = "<Press Key...>";
            if (_rebindStatusText != null)
                _rebindStatusText.text = "Listening for new input for " + row.ActionName + " (Esc cancels)...";

            bool started = _controller.StartInteractiveRebind(row.ActionName, row.BindingIndex, (succeeded, actionName) =>
            {
                if (_rebindStatusText != null)
                {
                    _rebindStatusText.text = succeeded
                        ? "Saved binding for " + actionName + "."
                        : "Rebind cancelled.";
                }
                RefreshRebindLabels();
            });

            if (!started)
            {
                if (_rebindStatusText != null)
                    _rebindStatusText.text = "Bind InputActionAsset to enable live rebinding.";
                RefreshRebindLabels();
            }
        }

        private void OnResetRebindsClicked()
        {
            _controller?.ResetAllInputRebinds();
            RefreshRebindLabels();
            if (_rebindStatusText != null)
                _rebindStatusText.text = "Restored default input bindings.";
        }

        private void OnApplyAndSaveClicked()
        {
            _controller?.SaveSettingsJson();
            _controller?.SaveInputRebindsJson();
            OnCloseClicked();
        }

        private void OnCloseClicked()
        {
            Close();
            _onCloseRequested?.Invoke();
        }

        private void UnbindUiEvents()
        {
            if (_videoTabButton != null) _videoTabButton.onClick.RemoveAllListeners();
            if (_audioTabButton != null) _audioTabButton.onClick.RemoveAllListeners();
            if (_controlsTabButton != null) _controlsTabButton.onClick.RemoveAllListeners();
            if (_closeButton != null) _closeButton.onClick.RemoveAllListeners();
            if (_applySaveButton != null) _applySaveButton.onClick.RemoveAllListeners();
            if (_resetBindsButton != null) _resetBindsButton.onClick.RemoveAllListeners();
            if (_fovSlider != null) _fovSlider.onValueChanged.RemoveAllListeners();
            if (_qualityCycleButton != null) _qualityCycleButton.onClick.RemoveAllListeners();
            if (_stpToggle != null) _stpToggle.onValueChanged.RemoveAllListeners();
            if (_renderScaleSlider != null) _renderScaleSlider.onValueChanged.RemoveAllListeners();
            if (_vsyncToggle != null) _vsyncToggle.onValueChanged.RemoveAllListeners();
            if (_reducedGoreToggle != null) _reducedGoreToggle.onValueChanged.RemoveAllListeners();
            if (_colorblindCycleButton != null) _colorblindCycleButton.onClick.RemoveAllListeners();

            for (int i = 0; i < _busSliders.Length; i++)
            {
                if (_busSliders[i] != null)
                    _busSliders[i].onValueChanged.RemoveAllListeners();
            }

            for (int i = 0; i < _rebindRows.Count; i++)
            {
                if (_rebindRows[i].BindButton != null)
                    _rebindRows[i].BindButton.onClick.RemoveAllListeners();
            }
        }

        private static string ResolveQualityName(int index)
        {
            string[] names = QualitySettings.names;
            if (names != null && index >= 0 && index < names.Length)
                return names[index];
            return "Level " + index.ToString(CultureInfo.InvariantCulture);
        }

        private static void UpdateTabButtonVisual(Button btn, bool active)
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

        private static RectTransform CreateContainer(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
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

            var txt = CreateLabel(go.transform, "Label", label, 15f, FontStyles.Bold, TextAlignmentOptions.Center, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            txt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return btn;
        }

        private void CreateSliderRow(Transform parent, string key, string label, float min, float max, float y, out Slider slider, out TMP_Text valueText, Action<float> onChanged)
        {
            CreateLabel(parent, key + "_Label", label, 16f, FontStyles.Normal, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, y), new Vector2(360f, 30f));

            var sliderGo = new GameObject(key + "_Slider", typeof(RectTransform), typeof(Slider));
            sliderGo.transform.SetParent(parent, false);
            var srt = (RectTransform)sliderGo.transform;
            srt.anchorMin = new Vector2(1f, 1f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.pivot = new Vector2(1f, 1f);
            srt.anchoredPosition = new Vector2(-110f, y);
            srt.sizeDelta = new Vector2(280f, 24f);

            RectTransform bg = CreateBox(sliderGo.transform, "Background", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.15f, 0.18f, 0.22f, 1f));
            RectTransform fill = CreateBox(bg, "Fill", Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.22f, 0.74f, 0.97f, 1f));
            RectTransform handle = CreateBox(sliderGo.transform, "Handle", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 24f), Color.white);

            slider = sliderGo.GetComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.onValueChanged.AddListener(v => onChanged?.Invoke(v));

            valueText = CreateLabel(parent, key + "_Value", "0", 15f, FontStyles.Bold, TextAlignmentOptions.Right, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, y), new Vector2(72f, 28f));
            valueText.rectTransform.pivot = new Vector2(1f, 1f);
        }

        private void CreateToggleRow(Transform parent, string key, string label, float y, out Toggle toggle, Action<bool> onChanged)
        {
            CreateLabel(parent, key + "_Label", label, 16f, FontStyles.Normal, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, y), new Vector2(420f, 30f));

            var toggleGo = new GameObject(key + "_Toggle", typeof(RectTransform), typeof(Toggle));
            toggleGo.transform.SetParent(parent, false);
            var trt = (RectTransform)toggleGo.transform;
            trt.anchorMin = new Vector2(1f, 1f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.pivot = new Vector2(1f, 1f);
            trt.anchoredPosition = new Vector2(-24f, y);
            trt.sizeDelta = new Vector2(64f, 28f);

            RectTransform bg = CreateBox(toggleGo.transform, "Background", Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.16f, 0.19f, 0.23f, 1f));
            RectTransform check = CreateBox(bg, "Checkmark", new Vector2(0.15f, 0.15f), new Vector2(0.85f, 0.85f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.22f, 0.74f, 0.97f, 1f));

            toggle = toggleGo.GetComponent<Toggle>();
            toggle.targetGraphic = bg.GetComponent<Image>();
            toggle.graphic = check.GetComponent<Image>();
            toggle.onValueChanged.AddListener(v => onChanged?.Invoke(v));
        }

        private void CreateCycleRow(Transform parent, string key, string label, float y, out Button button, out TMP_Text valueText, Action onClick)
        {
            CreateLabel(parent, key + "_Label", label, 16f, FontStyles.Normal, TextAlignmentOptions.Left, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, y), new Vector2(360f, 30f));
            button = CreateActionButton(parent, key + "_Btn", "DEFAULT", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, y), new Vector2(220f, 30f), onClick);
            valueText = button.GetComponentInChildren<TMP_Text>();
        }
    }
}
