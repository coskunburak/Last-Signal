using System;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC pooled cyan electric arc LineRenderer VFX, 60 ms cyan point-light pulse,
    /// and layered spatial zap audio for Wonder Weapon 1 (wpn_arc_disruptor).
    /// Respects ReducedCameraShake / motion-reduction and Low graphics presets (REQ-UI-001, REQ-ENV-001).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopChainArcVfx : MonoBehaviour
    {
        public const int BoltPoolCapacity = 20;
        public const int VerticesPerBolt = 10;
        public const int LightPoolCapacity = 4;
        public const int AudioPoolCapacity = 6;

        public const float DefaultBoltLifetimeSeconds = 0.20f;
        public const float LightPulseDurationSeconds = 0.06f;
        public const float MaxLightIntensity = 3.0f;
        public const float ReducedFlashIntensityScale = 0.35f;

        private static readonly Color CyanCoreColor = new Color(0.00f, 0.898f, 1.00f, 1.0f);     // #00E5FF
        private static readonly Color CyanHighlightColor = new Color(0.361f, 0.949f, 1.00f, 1.0f); // #5CF2FF
        private static readonly int BaseColorShaderId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorShaderId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorShaderId = Shader.PropertyToID("_EmissionColor");

        public static CoopChainArcVfx Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        private sealed class BoltSlot
        {
            public GameObject Root;
            public LineRenderer Line;
            public MaterialPropertyBlock Block;
            public Vector3[] Positions;
            public Vector3 StartPos;
            public Vector3 EndPos;
            public float RemainingSeconds;
            public float DurationSeconds;
            public uint Seed;
            public float BaseWidth;
            public Color Tint;
            public bool Active;
        }

        private sealed class LightSlot
        {
            public GameObject Root;
            public Light PointLight;
            public float RemainingSeconds;
            public float DurationSeconds;
            public float PeakIntensity;
            public bool Active;
        }

        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        private readonly BoltSlot[] _bolts = new BoltSlot[BoltPoolCapacity];
        private readonly LightSlot[] _lights = new LightSlot[LightPoolCapacity];
        private readonly AudioSource[] _audioSources = new AudioSource[AudioPoolCapacity];
        private readonly Vector3[] _packetEndpointsScratch = new Vector3[ArcDisruptorChainPacket.MaxEndpoints];

        private Transform _poolRoot;
        private Material _sharedArcMaterial;
        private bool _ownsSharedMaterial;
        private AudioClip _proceduralZapClip;
        private CoopMetaProfileService _subscribedMetaService;
        private bool _reducedMotion;
        private int _boltCursor;
        private int _lightCursor;
        private int _audioCursor;
        private float _lastFlashPulseTime = -10f;
        private bool _initialized;

        public int ActiveBoltCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _bolts.Length; i++)
                {
                    if (_bolts[i] != null && _bolts[i].Active)
                        count++;
                }
                return count;
            }
        }

        public long TotalChainsPlayed { get; private set; }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            BindMetaProfileService();
        }

        private void OnDisable()
        {
            UnbindMetaProfileService();
            ClearAllActive();
        }

        private void OnDestroy()
        {
            UnbindMetaProfileService();
            ClearAllActive();

            if (ReferenceEquals(Instance, this))
                Instance = null;

            if (_ownsSharedMaterial && _sharedArcMaterial != null)
            {
                if (Application.isPlaying) Destroy(_sharedArcMaterial);
                else DestroyImmediate(_sharedArcMaterial);
                _sharedArcMaterial = null;
                _ownsSharedMaterial = false;
            }

            if (_proceduralZapClip != null)
            {
                if (Application.isPlaying) Destroy(_proceduralZapClip);
                else DestroyImmediate(_proceduralZapClip);
                _proceduralZapClip = null;
            }
        }

        public void SetThemeCatalog(CoopPolygonThemeCatalog themeCatalog)
        {
            _themeCatalog = themeCatalog;
        }

        public void SetReducedMotion(bool reduced)
        {
            _reducedMotion = reduced;
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _initialized = true;

            if (_themeCatalog == null)
                _themeCatalog = CoopZombieMatchController.Instance != null ? CoopZombieMatchController.Instance.ThemeCatalog : null;

            var rootGo = new GameObject("CoopChainArcVfx_Pool");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            ResolveOrCreateSharedMaterial();
            _proceduralZapClip = CreateProceduralZapClip();

            for (int i = 0; i < BoltPoolCapacity; i++)
            {
                var go = new GameObject($"ArcBolt_{i}");
                go.transform.SetParent(_poolRoot, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = VerticesPerBolt;
                lr.numCapVertices = 2;
                lr.numCornerVertices = 2;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.allowOcclusionWhenDynamic = false;
                lr.sharedMaterial = _sharedArcMaterial;
                lr.startWidth = 0.055f;
                lr.endWidth = 0.030f;
                lr.enabled = false;
                go.SetActive(false);

                _bolts[i] = new BoltSlot
                {
                    Root = go,
                    Line = lr,
                    Block = new MaterialPropertyBlock(),
                    Positions = new Vector3[VerticesPerBolt],
                    Active = false
                };
            }

            for (int i = 0; i < LightPoolCapacity; i++)
            {
                var go = new GameObject($"ArcFlashLight_{i}");
                go.transform.SetParent(_poolRoot, false);
                var ptLight = go.AddComponent<Light>();
                ptLight.type = LightType.Point;
                ptLight.color = CyanCoreColor;
                ptLight.range = 6.5f;
                ptLight.intensity = 0f;
                ptLight.shadows = LightShadows.None;
                ptLight.enabled = false;
                go.SetActive(false);

                _lights[i] = new LightSlot
                {
                    Root = go,
                    PointLight = ptLight,
                    Active = false
                };
            }

            for (int i = 0; i < AudioPoolCapacity; i++)
            {
                var go = new GameObject($"ArcZapAudio_{i}");
                go.transform.SetParent(_poolRoot, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1.0f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 1.5f;
                src.maxDistance = 28.0f;
                src.volume = 0.72f;
                _audioSources[i] = src;
            }
        }

        public void PlayPacket(in ArcDisruptorChainPacket packet)
        {
            int count = packet.PointCount;
            if (count < 2)
                return;

            int safeCount = Mathf.Min(count, _packetEndpointsScratch.Length);
            for (int i = 0; i < safeCount; i++)
            {
                Vec3 pt = packet.GetPoint(i);
                _packetEndpointsScratch[i] = new Vector3(pt.X, pt.Y, pt.Z);
            }

            PlayChain(_packetEndpointsScratch, safeCount, packet.OverclockTier, packet.ShotSeed);
        }

        public void PlayChain(Vector3[] endpoints, int endpointCount, OverclockTier tier, uint shotSeed)
        {
            if (endpoints == null || endpointCount < 2)
                return;

            EnsureInitialized();
            TotalChainsPlayed++;

            int clampedCount = Mathf.Min(endpointCount, endpoints.Length);
            float duration = DefaultBoltLifetimeSeconds;
            Color tint = tier >= OverclockTier.Tier2 ? CyanHighlightColor : CyanCoreColor;
            float baseWidth = 0.055f + ((int)tier * 0.008f);

            for (int i = 0; i < clampedCount - 1; i++)
            {
                Vector3 from = endpoints[i];
                Vector3 to = endpoints[i + 1];
                uint hopSeed = DeterministicBallisticsPrng.SplitMix32(shotSeed ^ (uint)((i + 1) * 0x9E3779B9u));
                SpawnBoltSegment(from, to, duration, baseWidth, tint, hopSeed);
            }

            Vector3 impactPos = endpoints[1];
            TriggerLightPulse(impactPos, tier);
            PlaySpatialZapAudio(endpoints[0], impactPos, tier, shotSeed);

            float shakeScale = _reducedMotion ? CoopMetaProfileService.ReducedCameraShakeScale : 1.0f;
            if (shakeScale > 0.05f)
            {
                Vector3 forwardDir = (impactPos - endpoints[0]).sqrMagnitude > 1e-4f
                    ? (impactPos - endpoints[0]).normalized
                    : Vector3.forward;
                CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.MolotovIgnition, impactPos, forwardDir);
            }
        }

        public void ClearAllActive()
        {
            for (int i = 0; i < _bolts.Length; i++)
            {
                BoltSlot slot = _bolts[i];
                if (slot == null)
                    continue;
                slot.Active = false;
                slot.RemainingSeconds = 0f;
                if (slot.Line != null)
                    slot.Line.enabled = false;
                if (slot.Root != null && slot.Root.activeSelf)
                    slot.Root.SetActive(false);
            }

            for (int i = 0; i < _lights.Length; i++)
            {
                LightSlot slot = _lights[i];
                if (slot == null)
                    continue;
                slot.Active = false;
                slot.RemainingSeconds = 0f;
                if (slot.PointLight != null)
                {
                    slot.PointLight.intensity = 0f;
                    slot.PointLight.enabled = false;
                }
                if (slot.Root != null && slot.Root.activeSelf)
                    slot.Root.SetActive(false);
            }

            for (int i = 0; i < _audioSources.Length; i++)
            {
                AudioSource src = _audioSources[i];
                if (src != null && src.isPlaying)
                    src.Stop();
            }
        }

        private void Update()
        {
            StepVisuals(Time.deltaTime);
        }

        public void StepVisuals(float deltaSeconds)
        {
            if (!_initialized || deltaSeconds <= 0f || float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds))
                return;

            using (CoopProfilerMarkers.ArcChainVfxUpdate.Auto())
            {
                for (int i = 0; i < _bolts.Length; i++)
                {
                    BoltSlot slot = _bolts[i];
                    if (slot == null || !slot.Active)
                        continue;

                    slot.RemainingSeconds -= deltaSeconds;
                    if (slot.RemainingSeconds <= 0f)
                    {
                        slot.Active = false;
                        slot.RemainingSeconds = 0f;
                        if (slot.Line != null)
                            slot.Line.enabled = false;
                        if (slot.Root != null)
                            slot.Root.SetActive(false);
                        continue;
                    }

                    float normalizedRemaining = Mathf.Clamp01(slot.RemainingSeconds / Mathf.Max(0.01f, slot.DurationSeconds));
                    float alpha = normalizedRemaining * normalizedRemaining;
                    UpdateBoltGeometry(slot, normalizedRemaining);
                    ApplyBoltMaterialBlock(slot, alpha);
                }

                for (int i = 0; i < _lights.Length; i++)
                {
                    LightSlot slot = _lights[i];
                    if (slot == null || !slot.Active)
                        continue;

                    slot.RemainingSeconds -= deltaSeconds;
                    if (slot.RemainingSeconds <= 0f)
                    {
                        slot.Active = false;
                        slot.RemainingSeconds = 0f;
                        if (slot.PointLight != null)
                        {
                            slot.PointLight.intensity = 0f;
                            slot.PointLight.enabled = false;
                        }
                        if (slot.Root != null)
                            slot.Root.SetActive(false);
                        continue;
                    }

                    float t = Mathf.Clamp01(slot.RemainingSeconds / Mathf.Max(0.01f, slot.DurationSeconds));
                    if (slot.PointLight != null)
                        slot.PointLight.intensity = slot.PeakIntensity * t;
                }
            }
        }

        private void SpawnBoltSegment(Vector3 startPos, Vector3 endPos, float duration, float baseWidth, Color tint, uint seed)
        {
            BoltSlot slot = _bolts[_boltCursor];
            _boltCursor = (_boltCursor + 1) % _bolts.Length;

            slot.StartPos = startPos;
            slot.EndPos = endPos;
            slot.DurationSeconds = duration;
            slot.RemainingSeconds = duration;
            slot.BaseWidth = baseWidth;
            slot.Tint = tint;
            slot.Seed = seed;
            slot.Active = true;

            if (slot.Line != null)
            {
                slot.Line.startWidth = baseWidth;
                slot.Line.endWidth = baseWidth * 0.55f;
                slot.Line.enabled = true;
            }

            if (slot.Root != null && !slot.Root.activeSelf)
                slot.Root.SetActive(true);

            UpdateBoltGeometry(slot, 1.0f);
            ApplyBoltMaterialBlock(slot, 1.0f);
        }

        private static void UpdateBoltGeometry(BoltSlot slot, float normalizedRemaining)
        {
            if (slot.Line == null)
                return;

            Vector3 delta = slot.EndPos - slot.StartPos;
            float length = delta.magnitude;
            Vector3 forward = length > 0.001f ? delta / length : Vector3.forward;
            Vector3 upRef = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > 0.92f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(upRef, forward).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;

            float maxOffset = Mathf.Min(0.32f, length * 0.12f) * (0.4f + 0.6f * normalizedRemaining);
            uint animPhase = (uint)(normalizedRemaining * 6f);
            uint rng = slot.Seed ^ (animPhase * 747796405u);

            slot.Positions[0] = slot.StartPos;
            slot.Positions[VerticesPerBolt - 1] = slot.EndPos;

            for (int v = 1; v < VerticesPerBolt - 1; v++)
            {
                float t = v / (float)(VerticesPerBolt - 1);
                float envelope = Mathf.Sin(t * Mathf.PI);
                float jx = (DeterministicBallisticsPrng.NextUnitFloat(ref rng) * 2f) - 1f;
                float jy = (DeterministicBallisticsPrng.NextUnitFloat(ref rng) * 2f) - 1f;
                Vector3 basePt = Vector3.Lerp(slot.StartPos, slot.EndPos, t);
                slot.Positions[v] = basePt + (right * jx + up * jy) * (maxOffset * envelope);
            }

            slot.Line.SetPositions(slot.Positions);
        }

        private static void ApplyBoltMaterialBlock(BoltSlot slot, float alpha)
        {
            if (slot.Line == null || slot.Block == null)
                return;

            Color c = slot.Tint;
            c.a = alpha;
            Color emission = slot.Tint * (2.6f * alpha);

            slot.Line.GetPropertyBlock(slot.Block);
            slot.Block.SetColor(BaseColorShaderId, c);
            slot.Block.SetColor(ColorShaderId, c);
            slot.Block.SetColor(EmissionColorShaderId, emission);
            slot.Line.SetPropertyBlock(slot.Block);
        }

        private void TriggerLightPulse(Vector3 worldPos, OverclockTier tier)
        {
            float now = Time.unscaledTime;
            if (now - _lastFlashPulseTime < LightPulseDurationSeconds)
                return;
            _lastFlashPulseTime = now;

            LightSlot slot = _lights[_lightCursor];
            _lightCursor = (_lightCursor + 1) % _lights.Length;

            float qualityScale = QualitySettings.GetQualityLevel() <= 0 ? 0.60f : 1.0f;
            float motionScale = _reducedMotion ? ReducedFlashIntensityScale : 1.0f;
            float tierBoost = 1.0f + ((int)tier * 0.12f);

            slot.DurationSeconds = LightPulseDurationSeconds;
            slot.RemainingSeconds = LightPulseDurationSeconds;
            slot.PeakIntensity = Mathf.Min(MaxLightIntensity, 2.2f * tierBoost * qualityScale * motionScale);
            slot.Active = true;

            if (slot.Root != null)
            {
                slot.Root.transform.position = worldPos;
                if (!slot.Root.activeSelf)
                    slot.Root.SetActive(true);
            }

            if (slot.PointLight != null)
            {
                slot.PointLight.color = tier >= OverclockTier.Tier2 ? CyanHighlightColor : CyanCoreColor;
                slot.PointLight.range = QualitySettings.GetQualityLevel() <= 0 ? 4.5f : 6.5f;
                slot.PointLight.intensity = slot.PeakIntensity;
                slot.PointLight.enabled = true;
            }
        }

        private void PlaySpatialZapAudio(Vector3 muzzlePos, Vector3 impactPos, OverclockTier tier, uint shotSeed)
        {
            CoopPriorityAudioDirector audioDirector = CoopPriorityAudioDirector.Instance;
            AudioClip primaryClip = null;
            AudioClip crackleClip = null;

            if (audioDirector != null && audioDirector.Catalog != null)
            {
                primaryClip = CoopAudioCatalogAsset.PickClip(audioDirector.Catalog.AmmoModArcClips, shotSeed);
                crackleClip = CoopAudioCatalogAsset.PickClip(audioDirector.Catalog.ElectricTrapClips, shotSeed ^ 0x45D9F3Bu);
                if (primaryClip != null)
                    audioDirector.PlayAmmoModProc(AmmoModType.ArcChain, muzzlePos);
            }

            if (primaryClip == null)
                primaryClip = _proceduralZapClip;
            if (crackleClip == null)
                crackleClip = _proceduralZapClip;

            uint rng = shotSeed ^ 0x27D4EB2Du;
            float pitchJitter = 0.94f + (DeterministicBallisticsPrng.NextUnitFloat(ref rng) * 0.18f) + ((int)tier * 0.03f);

            PlayPooledAudioClip(primaryClip, muzzlePos, 0.68f, pitchJitter);
            PlayPooledAudioClip(crackleClip, impactPos, 0.56f, pitchJitter * 1.07f);
        }

        private void PlayPooledAudioClip(AudioClip clip, Vector3 worldPos, float volume, float pitch)
        {
            if (clip == null)
                return;

            AudioSource src = _audioSources[_audioCursor];
            _audioCursor = (_audioCursor + 1) % _audioSources.Length;
            if (src == null)
                return;

            src.transform.position = worldPos;
            src.clip = clip;
            src.volume = volume;
            src.pitch = Mathf.Clamp(pitch, 0.80f, 1.35f);
            src.Play();
        }

        private void ResolveOrCreateSharedMaterial()
        {
            if (_sharedArcMaterial != null)
                return;

            if (_themeCatalog != null && _themeCatalog.ArcDisruptorBeamMaterial != null)
            {
                _sharedArcMaterial = _themeCatalog.ArcDisruptorBeamMaterial;
                _ownsSharedMaterial = false;
                return;
            }

            if (_themeCatalog != null && _themeCatalog.ArcBoltPrefab != null)
            {
                Renderer prefabRenderer = _themeCatalog.ArcBoltPrefab.GetComponentInChildren<Renderer>(true);
                if (prefabRenderer != null && prefabRenderer.sharedMaterial != null)
                {
                    _sharedArcMaterial = prefabRenderer.sharedMaterial;
                    _ownsSharedMaterial = false;
                    return;
                }
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null && GraphicsSettings.currentRenderPipeline != null)
                shader = GraphicsSettings.currentRenderPipeline.defaultShader;

            if (shader != null)
            {
                _sharedArcMaterial = new Material(shader);
                _sharedArcMaterial.SetColor(BaseColorShaderId, CyanCoreColor);
                _sharedArcMaterial.SetColor(ColorShaderId, CyanCoreColor);
                _sharedArcMaterial.EnableKeyword("_EMISSION");
                _sharedArcMaterial.SetColor(EmissionColorShaderId, CyanCoreColor * 2.4f);
                _ownsSharedMaterial = true;
            }
        }

        private static AudioClip CreateProceduralZapClip()
        {
            const int sampleRate = 22050;
            const int sampleCount = 3969; // 0.18 s
            var samples = new float[sampleCount];
            uint rng = 0xA4C0041u;
            for (int i = 0; i < sampleCount; i++)
            {
                float t = i / (float)sampleCount;
                float env = (1f - t) * (1f - t);
                float carrier = Mathf.Sin(i * 0.24f) * 0.55f + Mathf.Sin(i * 0.53f) * 0.25f;
                float crackle = ((DeterministicBallisticsPrng.NextUnitFloat(ref rng) * 2f) - 1f) * 0.35f;
                samples[i] = Mathf.Clamp((carrier + crackle) * env * 0.65f, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("ArcDisruptorZap_Procedural", sampleCount, 1, sampleRate, stream: false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void BindMetaProfileService()
        {
            CoopMetaProfileService service = CoopMetaProfileService.Instance;
            if (ReferenceEquals(_subscribedMetaService, service))
            {
                if (service != null && service.CurrentProfile != null)
                    _reducedMotion = service.CurrentProfile.Accessibility.ReducedCameraShake;
                return;
            }

            UnbindMetaProfileService();
            _subscribedMetaService = service;
            if (_subscribedMetaService != null)
            {
                _subscribedMetaService.AccessibilityChanged += HandleAccessibilityChanged;
                if (_subscribedMetaService.CurrentProfile != null)
                    _reducedMotion = _subscribedMetaService.CurrentProfile.Accessibility.ReducedCameraShake;
            }
        }

        private void UnbindMetaProfileService()
        {
            if (_subscribedMetaService != null)
            {
                _subscribedMetaService.AccessibilityChanged -= HandleAccessibilityChanged;
                _subscribedMetaService = null;
            }
        }

        private void HandleAccessibilityChanged(AccessibilityProfileSettings settings)
        {
            _reducedMotion = settings.ReducedCameraShake;
        }
    }
}
