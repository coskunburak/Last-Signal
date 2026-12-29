using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC HDR glowing zombie eye controller mounted on zombie prefabs.
    /// Caches eye Renderers + a single MaterialPropertyBlock in Awake() to drive
    /// per-archetype HDR emission (piercing fog/darkness on all quality tiers),
    /// extinguishes cleanly upon zombie death, and resets cleanly on pool recycle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieEyeGlowController : MonoBehaviour
    {
        public const float DefaultDeathFadeSeconds = 0.18f;
        public const float MinIntensityMultiplier = 0.25f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private static readonly Color StandardRedColor = new Color(1.0f, 0.102f, 0.102f, 1.0f);     // #FF1A1A
        private static readonly Color BruteAmberColor = new Color(1.0f, 0.416f, 0.0f, 1.0f);        // #FF6A00
        private static readonly Color HowlerToxicColor = new Color(1.0f, 0.231f, 0.122f, 1.0f);     // #FF3B1F
        private static readonly Color SignalHuskBossColor = new Color(1.0f, 0.165f, 0.051f, 1.0f);  // #FF2A0D

        [Header("Eye Glow Bindings")]
        [SerializeField] private Renderer[] _eyeRenderers = Array.Empty<Renderer>();
        [SerializeField] private ZombieArchetype _archetype = ZombieArchetype.Shambler;
        [SerializeField] private float _baseHdrIntensity = 4.2f;
        [SerializeField] private float _intensityMultiplier = 1.0f;

        private MaterialPropertyBlock _mpb;
        private Color _activeBaseColor = StandardRedColor;
        private bool _isHeadPopped;
        private bool _isFadingOut;
        private float _fadeElapsed;
        private float _fadeDuration;
        private bool _usesUnlitShader;
        private byte _extinguishedEyeMask;

        public bool IsAliveGlowActive { get; private set; }
        public float CurrentGlowFactor01 { get; private set; }
        public float CurrentAppliedHdrIntensity { get; private set; }
        public int EyeRendererCount => _eyeRenderers != null ? _eyeRenderers.Length : 0;
        public ZombieArchetype Archetype => _archetype;

        public int LitEyeCount
        {
            get
            {
                if (_eyeRenderers == null || _isHeadPopped || !IsAliveGlowActive || CurrentGlowFactor01 <= 0.0001f)
                    return 0;

                int lit = 0;
                for (int i = 0; i < _eyeRenderers.Length && i < 8; i++)
                {
                    Renderer r = _eyeRenderers[i];
                    if (r != null && r.enabled && ((_extinguishedEyeMask & (1 << i)) == 0))
                        lit++;
                }
                return lit;
            }
        }

        public bool IsEyeExtinguished(int eyeIndex)
        {
            if (eyeIndex < 0 || eyeIndex >= 8)
                return false;
            return _isHeadPopped || ((_extinguishedEyeMask & (1 << eyeIndex)) != 0);
        }

        public bool OwnsRenderer(Renderer candidate)
        {
            if (candidate == null || _eyeRenderers == null)
                return false;

            for (int i = 0; i < _eyeRenderers.Length; i++)
            {
                if (_eyeRenderers[i] == candidate)
                    return true;
            }
            return false;
        }

        private void Awake()
        {
            EnsureInitialized();
            DiscoverEyeRenderersIfNeeded();
            SanitizeEyeRendererFlags();
            UpdateArchetypePalette(_archetype);
            CurrentGlowFactor01 = 1f;
            IsAliveGlowActive = true;
            ApplyPropertyBlock();
        }

        private void OnEnable()
        {
            ResetForRespawn();
        }

        private void OnDisable()
        {
            _isFadingOut = false;
        }

        private void Update()
        {
            if (!_isFadingOut)
                return;

            TickFade(Time.deltaTime);
        }

        public void BindEyeRenderers(Renderer[] eyeRenderers)
        {
            EnsureInitialized();
            _eyeRenderers = eyeRenderers ?? Array.Empty<Renderer>();
            SanitizeEyeRendererFlags();
            ApplyPropertyBlock();
        }

        public void ConfigureForArchetype(ZombieArchetype archetype, float intensityMultiplier = 1f)
        {
            EnsureInitialized();
            DiscoverEyeRenderersIfNeeded();
            _archetype = archetype;
            _intensityMultiplier = SanitizeMultiplier(intensityMultiplier);
            UpdateArchetypePalette(archetype);
            ApplyPropertyBlock();
        }

        public void SetIntensityMultiplier(float multiplier)
        {
            EnsureInitialized();
            _intensityMultiplier = SanitizeMultiplier(multiplier);
            if (IsAliveGlowActive)
                ApplyPropertyBlock();
        }

        public void TriggerDeathExtinguish(float fadeDurationSeconds = DefaultDeathFadeSeconds)
        {
            EnsureInitialized();
            IsAliveGlowActive = false;

            if (float.IsNaN(fadeDurationSeconds) || float.IsInfinity(fadeDurationSeconds) || fadeDurationSeconds <= 0.001f)
            {
                _isFadingOut = false;
                CurrentGlowFactor01 = 0f;
                ApplyPropertyBlock();
                return;
            }

            _isFadingOut = true;
            _fadeElapsed = 0f;
            _fadeDuration = fadeDurationSeconds;
        }

        public void TickFade(float dt)
        {
            if (!_isFadingOut)
                return;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            _fadeElapsed += safeDt;
            float t = _fadeDuration > 0.0001f ? Mathf.Clamp01(_fadeElapsed / _fadeDuration) : 1f;
            CurrentGlowFactor01 = 1f - t;

            if (t >= 1f)
            {
                CurrentGlowFactor01 = 0f;
                _isFadingOut = false;
            }

            ApplyPropertyBlock();
        }

        public void SetHeadPopped(bool headPopped)
        {
            EnsureInitialized();
            _isHeadPopped = headPopped;
            DiscoverEyeRenderersIfNeeded();
            if (_eyeRenderers != null)
            {
                bool showRenderers = !headPopped;
                for (int i = 0; i < _eyeRenderers.Length; i++)
                {
                    Renderer r = _eyeRenderers[i];
                    if (r != null && r.enabled != showRenderers)
                        r.enabled = showRenderers;
                }
            }

            if (headPopped)
            {
                _isFadingOut = false;
                IsAliveGlowActive = false;
                CurrentGlowFactor01 = 0f;
            }
            ApplyPropertyBlock();
        }

        public void ExtinguishSingleEye(bool preferRightEye = false)
        {
            EnsureInitialized();
            DiscoverEyeRenderersIfNeeded();
            if (_eyeRenderers == null || _eyeRenderers.Length == 0)
                return;

            string preferredName = preferRightEye ? "RightEyeGlow" : "LeftEyeGlow";
            int targetIndex = -1;

            for (int i = 0; i < _eyeRenderers.Length && i < 8; i++)
            {
                Renderer r = _eyeRenderers[i];
                if (r == null)
                    continue;
                if (string.Equals(r.name, preferredName, StringComparison.Ordinal) &&
                    ((_extinguishedEyeMask & (1 << i)) == 0))
                {
                    targetIndex = i;
                    break;
                }
            }

            if (targetIndex < 0)
            {
                for (int i = 0; i < _eyeRenderers.Length && i < 8; i++)
                {
                    if (_eyeRenderers[i] != null && ((_extinguishedEyeMask & (1 << i)) == 0))
                    {
                        targetIndex = i;
                        break;
                    }
                }
            }

            if (targetIndex < 0)
                return;

            _extinguishedEyeMask |= (byte)(1 << targetIndex);
            ApplyPropertyBlock();
        }

        public void RestoreAllEyes()
        {
            EnsureInitialized();
            _extinguishedEyeMask = 0;
            ApplyPropertyBlock();
        }

        public void ResetForRespawn()
        {
            EnsureInitialized();
            DiscoverEyeRenderersIfNeeded();
            SanitizeEyeRendererFlags();
            _isHeadPopped = false;
            _isFadingOut = false;
            _fadeElapsed = 0f;
            _extinguishedEyeMask = 0;
            CurrentGlowFactor01 = 1f;
            IsAliveGlowActive = true;
            UpdateArchetypePalette(_archetype);

            if (_eyeRenderers != null)
            {
                for (int i = 0; i < _eyeRenderers.Length; i++)
                {
                    Renderer r = _eyeRenderers[i];
                    if (r == null)
                        continue;
                    r.enabled = true;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }

            ApplyPropertyBlock();
        }

        private void EnsureInitialized()
        {
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();
        }

        private void DiscoverEyeRenderersIfNeeded()
        {
            if (_eyeRenderers != null && _eyeRenderers.Length > 0)
            {
                for (int i = 0; i < _eyeRenderers.Length; i++)
                {
                    if (_eyeRenderers[i] != null)
                        return;
                }
            }

            Transform[] transforms = GetComponentsInChildren<Transform>(true);
            int foundCount = 0;
            Renderer first = null;
            Renderer second = null;
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform tr = transforms[i];
                if (tr == null)
                    continue;

                if (string.Equals(tr.name, "LeftEyeGlow", StringComparison.Ordinal) ||
                    string.Equals(tr.name, "RightEyeGlow", StringComparison.Ordinal) ||
                    string.Equals(tr.name, "EyeGlow", StringComparison.Ordinal))
                {
                    Renderer r = tr.GetComponent<Renderer>();
                    if (r == null)
                        continue;

                    if (foundCount == 0)
                        first = r;
                    else if (foundCount == 1)
                        second = r;
                    foundCount++;
                }
            }

            if (foundCount >= 2)
                _eyeRenderers = new[] { first, second };
            else if (foundCount == 1)
                _eyeRenderers = new[] { first };
            else
                _eyeRenderers = Array.Empty<Renderer>();
        }

        private void SanitizeEyeRendererFlags()
        {
            _usesUnlitShader = false;
            if (_eyeRenderers == null)
                return;

            for (int i = 0; i < _eyeRenderers.Length; i++)
            {
                Renderer r = _eyeRenderers[i];
                if (r == null)
                    continue;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                Material mat = r.sharedMaterial;
                if (mat != null && mat.shader != null && mat.shader.name.IndexOf("Unlit", StringComparison.OrdinalIgnoreCase) >= 0)
                    _usesUnlitShader = true;
            }
        }

        private void UpdateArchetypePalette(ZombieArchetype archetype)
        {
            switch (archetype)
            {
                case ZombieArchetype.ArmoredRiot:
                    _activeBaseColor = BruteAmberColor;
                    _baseHdrIntensity = 4.0f;
                    break;
                case ZombieArchetype.Howler:
                    _activeBaseColor = HowlerToxicColor;
                    _baseHdrIntensity = 4.2f;
                    break;
                case ZombieArchetype.SignalHusk:
                    _activeBaseColor = SignalHuskBossColor;
                    _baseHdrIntensity = 4.5f;
                    break;
                case ZombieArchetype.Stalker:
                    _activeBaseColor = StandardRedColor;
                    _baseHdrIntensity = 4.4f;
                    break;
                case ZombieArchetype.Shambler:
                case ZombieArchetype.Runner:
                default:
                    _activeBaseColor = StandardRedColor;
                    _baseHdrIntensity = 4.2f;
                    break;
            }
        }

        private static float SanitizeMultiplier(float multiplier)
        {
            if (float.IsNaN(multiplier) || float.IsInfinity(multiplier))
                return 1f;
            return Mathf.Max(MinIntensityMultiplier, multiplier);
        }

        private void ApplyPropertyBlock()
        {
            if (_mpb == null || _eyeRenderers == null || _eyeRenderers.Length == 0)
            {
                CurrentAppliedHdrIntensity = 0f;
                return;
            }

            float effectiveFactor = _isHeadPopped ? 0f : Mathf.Clamp01(CurrentGlowFactor01);
            float hdrIntensity = effectiveFactor > 0.0001f ? _baseHdrIntensity * _intensityMultiplier * effectiveFactor : 0f;
            CurrentAppliedHdrIntensity = hdrIntensity;
            bool showRenderers = !_isHeadPopped && (IsAliveGlowActive || effectiveFactor > 0.0001f);

            Color linearColor = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? _activeBaseColor.linear
                : _activeBaseColor;
            Color darkSocket = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? new Color(0.08f, 0.02f, 0.02f, 1f).linear
                : new Color(0.08f, 0.02f, 0.02f, 1f);

            Color hdrValue = hdrIntensity > 0f ? linearColor * hdrIntensity : darkSocket;
            Color litBaseColor = hdrIntensity > 0f ? linearColor * 0.35f : darkSocket;
            Color emissionValue = hdrIntensity > 0f ? linearColor * hdrIntensity : Color.black;

            for (int i = 0; i < _eyeRenderers.Length; i++)
            {
                Renderer r = _eyeRenderers[i];
                if (r == null)
                    continue;

                bool eyeExtinguished = i < 8 && ((_extinguishedEyeMask & (1 << i)) != 0);
                if (r.enabled != showRenderers)
                    r.enabled = showRenderers;

                Color appliedBase = eyeExtinguished
                    ? darkSocket
                    : (_usesUnlitShader ? hdrValue : litBaseColor);
                Color appliedEmission = eyeExtinguished ? Color.black : emissionValue;

                r.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, appliedBase);
                if (!_usesUnlitShader)
                    _mpb.SetColor(EmissionColorId, appliedEmission);
                r.SetPropertyBlock(_mpb);
            }
        }
    }
}
