using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S012 Zero-Allocation VFX &amp; Casing Pool Manager.
    /// Pre-warms 5 fixed-capacity CoopRingBufferPools (casings, muzzle/tracers, sparks, blood bursts, blood decals)
    /// using Layer 2, ShadowCastingMode.Off, sharedMaterial + pre-allocated MaterialPropertyBlocks,
    /// RaycastNonAlloc, and ParticleSystem.Emit for 0 B/frame steady-state GC.
    /// </summary>
    public sealed class CoopVfxPoolManager : MonoBehaviour, ICoopShotFeedbackSink, IBallisticSurfaceImpactListener
    {
        public const int MaxCasings = BalanceCatalog.VfxCasingPoolCap;
        public const int MaxMuzzleTracers = BalanceCatalog.VfxMuzzleTracerPoolCap;
        public const int MaxSparkBursts = BalanceCatalog.VfxSparkBurstPoolCap;
        public const int MaxBloodImpacts = BalanceCatalog.VfxBloodBurstPoolCap;
        public const int MaxBloodDecals = BalanceCatalog.VfxBloodDecalPoolCap;
        public const int MaxSeveredLimbs = BalanceCatalog.VfxSeveredLimbPoolCap;
        public const int ExplosionPoolCapacity = 4;
        public const int MaxMuzzleSmokePuffParticles = 16;
        public const int MaxMuzzleSmokeWispParticles = 24;
        public const int MaxMuzzleSmokeParticles = MaxMuzzleSmokeWispParticles;
        public const int MuzzleSmokePuffTilesX = 16;
        public const int MuzzleSmokePuffTilesY = 4;
        public const int MuzzleSmokeWispTilesX = 20;
        public const int MuzzleSmokeWispTilesY = 4;
        public const float MuzzleSmokeBarrelHeatWindowSeconds = 0.9f;
        public const string MuzzleSmokePuffMaterialAssetPath = "Assets/LastSignal/Art/VFX/Materials/M_MuzzleSmoke_Puff_URP.mat";
        public const string MuzzleSmokeWispMaterialAssetPath = "Assets/LastSignal/Art/VFX/Materials/M_MuzzleSmoke_Wisp_URP.mat";
        private const string MuzzleSmokePuffTextureAssetPath = "Assets/ThirdParty/VFX/Flipbooks/DiscSmoke01-flipbooks/DiscSmoke01_16x4.tga";
        private const string MuzzleSmokeWispTextureAssetPath = "Assets/ThirdParty/VFX/Flipbooks/CandleSmoke01-flipbooks/CandleSmoke01_20x4.tga";
        public const float CasingBounceAudioCooldownSeconds = 0.090f;

        private const int VfxLayer = 2; // Ignore Raycast
        private const int ProbeLayerMask = ~((1 << 2) | (1 << 29));
        private const float CasingLifetimeSeconds = 2.5f;
        private const float MuzzleFlashDurationSeconds = 0.045f;
        private const float TracerDurationSeconds = 0.060f;
        private const float SparkDurationSeconds = 0.35f;
        private const float BloodBurstDurationSeconds = 3.4f;
        private const float DustBurstDurationSeconds = 0.45f;
        private const float BloodDecalDurationSeconds = 150.0f;
        private const float SeveredLimbDurationSeconds = 12.0f;
        private const float ExplosionDurationSeconds = 0.38f;
        public const float ExitWoundMaxDistanceMeters = 5.0f;
        public const float ExitWoundSurfaceOffsetMeters = 0.015f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseMapStId = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int MainTexStId = Shader.PropertyToID("_MainTex_ST");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static readonly Color BrassTracerColor = new Color(1.000f, 0.820f, 0.420f, 1.0f);
        private static readonly Color Tier1MagentaColor = new Color(0.753f, 0.267f, 0.898f, 1.0f); // #C044E5
        private static readonly Color Tier2BrightMagentaColor = new Color(0.950f, 0.350f, 1.000f, 1.0f);
        private static readonly Color Tier3OverdriveColor = new Color(0.550f, 0.720f, 1.000f, 1.0f);
        private static readonly Color ArcElectricCyanColor = new Color(0.180f, 0.860f, 1.000f, 1.0f);
        private static readonly Color ArmorRicochetColor = new Color(1.000f, 0.620f, 0.160f, 1.0f);
        private static readonly Color ArmorRicochetCoreColor = new Color(1.000f, 0.900f, 0.650f, 1.0f);
        private static readonly Color EnvSparkColor = new Color(0.900f, 0.800f, 0.580f, 1.0f);
        private static readonly Color WoodSplinterDarkColor = new Color(0.38f, 0.25f, 0.14f, 1.0f);
        private static readonly Color WoodSplinterLightColor = new Color(0.64f, 0.48f, 0.30f, 1.0f);
        private static readonly Color WoodSawdustColor = new Color(0.76f, 0.66f, 0.50f, 0.85f);
        private static readonly Color CrimsonBloodColor = new Color(0.78f, 0.70f, 0.70f, 0.94f);
        private static readonly Color BrightArterialBloodColor = new Color(0.98f, 0.92f, 0.92f, 0.96f);
        private static readonly Color DeepBloodMistColor = new Color(0.66f, 0.56f, 0.56f, 0.72f);
        private static readonly Color ReducedGoreDustColor = new Color(0.360f, 0.340f, 0.320f, 0.85f);
        private static readonly Color BloodDecalBaseColor = new Color(0.32f, 0.032f, 0.038f, 0.92f);
        private static readonly Color ExplosionFlashBaseColor = new Color(1.000f, 0.720f, 0.250f, 0.90f);
        private static readonly Color ExplosionRingBaseColor = new Color(0.950f, 0.820f, 0.450f, 0.85f);
        private static readonly Color IncendiaryFlameColor = new Color(1.000f, 0.420f, 0.080f, 1.0f);
        private static readonly Color CryoFrostColor = new Color(0.450f, 0.880f, 1.000f, 1.0f);
        private static readonly Color ArmorShredSparkColor = new Color(0.950f, 0.820f, 0.300f, 1.0f);
        private static readonly Color CasingBrassColor = new Color(0.880f, 0.690f, 0.250f, 1.0f);
        private static readonly Color CasingShotgunCrimsonColor = new Color(0.760f, 0.100f, 0.120f, 1.0f);
        private static readonly Color MuzzleSmokeFlashGlowColor = new Color(1.000f, 0.886f, 0.722f, 1.0f);
        private static readonly Color MuzzleSmokeNeutralGreyColor = new Color(0.784f, 0.769f, 0.737f, 1.0f);
        private static readonly Vector3 BrassCasingScale = new Vector3(0.008f, 0.011f, 0.008f);
        private static readonly Vector3 ShotgunHullScale = new Vector3(0.011f, 0.016f, 0.011f);

        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        [Header("S032D Flipbook Muzzle Smoke Materials")]
        [SerializeField] private Material _muzzleSmokePuffMaterial;
        [SerializeField] private Material _muzzleSmokeWispMaterial;

        private sealed class CasingSlot
        {
            public GameObject Root;
            public Transform Transform;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock Block;
            public Vector3 Velocity;
            public Vector3 AngularVelocity;
            public float GroundY;
            public Vector3 GroundNormal;
            public bool HasBounced;
            public bool Settled;
        }

        private sealed class MuzzleTracerSlot
        {
            public GameObject Root;
            public GameObject FlashQuad;
            public Transform FlashTransform;
            public MeshRenderer FlashRenderer;
            public MaterialPropertyBlock FlashBlock;
            public LineRenderer TracerLine;
            public MaterialPropertyBlock TracerBlock;
            public float FlashRemaining;
            public float TracerRemaining;
            public Color Tint;
        }

        private sealed class SparkBurstSlot
        {
            public GameObject Root;
            public ParticleSystem Ps;
            public ParticleSystemRenderer Renderer;
            public MaterialPropertyBlock Block;
        }

        private sealed class BloodBurstSlot
        {
            public GameObject Root;
            public GameObject PrefabRoot;
            public ParticleSystem[] PrefabParticles;
            public Renderer[] PrefabRenderers;
            public ParticleSystem BloodPs;
            public ParticleSystemRenderer BloodRenderer;
            public ParticleSystem BloodStreamPs;
            public ParticleSystemRenderer BloodStreamRenderer;
            public ParticleSystem DustPs;
            public ParticleSystemRenderer DustRenderer;
            public MaterialPropertyBlock Block;
            public bool IsCrimson;
        }

        private sealed class BloodDecalSlot
        {
            public GameObject Root;
            public Transform Transform;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock Block;
            public float SpawnTime;
            public float LastAlpha;
        }

        private sealed class SeveredLimbSlot
        {
            public GameObject LimbRoot;
        }

        private sealed class ExplosionSlot
        {
            public GameObject Root;
            public Transform FlashTransform;
            public MeshRenderer FlashRenderer;
            public MaterialPropertyBlock FlashBlock;
            public Transform RingTransform;
            public MeshRenderer RingRenderer;
            public MaterialPropertyBlock RingBlock;
            public float TargetRadiusMeters;
            public float Elapsed;
        }

        private CoopRingBufferPool<CasingSlot> _casingPool;
        private CoopRingBufferPool<MuzzleTracerSlot> _tracerPool;
        private CoopRingBufferPool<SparkBurstSlot> _sparkPool;
        private CoopRingBufferPool<BloodBurstSlot> _bloodBurstPool;
        private CoopRingBufferPool<BloodDecalSlot> _bloodDecalPool;
        private CoopRingBufferPool<SeveredLimbSlot> _severedLimbPool;
        private CoopRingBufferPool<ExplosionSlot> _explosionPool;

        private Action<CasingSlot> _onCasingExpired;
        private Action<MuzzleTracerSlot> _onTracerExpired;
        private Action<SparkBurstSlot> _onSparkExpired;
        private Action<BloodBurstSlot> _onBloodBurstExpired;
        private Action<BloodDecalSlot> _onBloodDecalExpired;
        private Action<SeveredLimbSlot> _onSeveredLimbExpired;
        private Action<ExplosionSlot> _onExplosionExpired;

        private readonly RaycastHit[] _casingHits = new RaycastHit[8];
        private readonly RaycastHit[] _decalProbes = new RaycastHit[8];
        private readonly RaycastHit[] _exitWoundProbe = new RaycastHit[1];
        private readonly BloodParticleEmissionSample[] _bloodSampleBuffer = new BloodParticleEmissionSample[64];
        private uint _decalRollSeed = 0x51A7F00Du;
        private uint _bloodBurstSeed = 0x7A4D2E19u;
        private uint _ballisticSeed = 0x7A31C5E9u;
        private int _lastBloodArchetype = -1;
        private Color _activeDecalTint = BloodDecalBaseColor;

        private Vector3 _localPlayerVelocity;
        private float _localAdsAmount01;
        private float _lastCasingBounceAudioTime = -10f;
        private float _lastShotSimulatedTime = -10f;
        private int _rapidShotHeatCount;
        private bool _isLowQualityPreset;
        private bool _lastFiredWasShotgunOrHeavy;
        private ParticleSystem _muzzleSmokePuffPs;
        private ParticleSystemRenderer _muzzleSmokePuffRenderer;
        private ParticleSystem _muzzleSmokeWispPs;
        private ParticleSystemRenderer _muzzleSmokeWispRenderer;
        private ParticleSystem.EmitParams _puffEmitParams;
        private ParticleSystem.EmitParams _wispEmitParams;

        private Material _casingMat;
        private Material _tracerMat;
        private Material _muzzleMat;
        private Material _muzzleSmokePuffMat;
        private Material _muzzleSmokeWispMat;
        private Material _sparkMat;
        private Material _bloodParticleMat;
        private Material _dustMat;
        private Material _decalMat;
        private Material _explosionFlashMat;
        private Material _explosionRingMat;

        private Material _ownedCasingMat;
        private Material _ownedTracerMat;
        private Material _ownedMuzzleMat;
        private Material _ownedMuzzleSmokePuffMat;
        private Material _ownedMuzzleSmokeWispMat;
        private Material _ownedSparkMat;
        private Material _ownedBloodParticleMat;
        private Texture2D _ownedBloodParticleTex;
        private Material _ownedDustMat;
        private Material _ownedDecalMat;
        private Material _ownedExplosionFlashMat;
        private Material _ownedExplosionRingMat;
        private Mesh _shockwaveRingMesh;

        private CoopPolygonThemeCatalog _initializedCatalog;
        private GameObject _currentBloodPrefab;
        private bool _isSubscribed;
        private int _lastManualStepFrame = -1;

        public static CoopVfxPoolManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticInstance()
        {
            Instance = null;
        }

        public int ActiveCasings => _casingPool != null ? _casingPool.ActiveCount : 0;
        public int ActiveMuzzleTracers => _tracerPool != null ? _tracerPool.ActiveCount : 0;
        public int ActiveSparkBursts => _sparkPool != null ? _sparkPool.ActiveCount : 0;
        public int ActiveBloodImpacts => _bloodBurstPool != null ? _bloodBurstPool.ActiveCount : 0;
        public int ActiveBloodDecals => _bloodDecalPool != null ? _bloodDecalPool.ActiveCount : 0;
        public int EvictedBloodDecals => _bloodDecalPool != null ? _bloodDecalPool.EvictionCount : 0;
        public int ActiveSeveredLimbCount => _severedLimbPool != null ? _severedLimbPool.ActiveCount : 0;
        public int EvictedSeveredLimbs => _severedLimbPool != null ? _severedLimbPool.EvictionCount : 0;
        public int ActiveExplosionBursts => _explosionPool != null ? _explosionPool.ActiveCount : 0;
        public ParticleSystem MuzzleSmokePuffParticleSystem => _muzzleSmokePuffPs;
        public ParticleSystem MuzzleSmokeWispParticleSystem => _muzzleSmokeWispPs;
        public ParticleSystem MuzzleSmokeParticleSystem => _muzzleSmokePuffPs;
        public int ActiveMuzzleSmokePuffParticles => _muzzleSmokePuffPs != null ? _muzzleSmokePuffPs.particleCount : 0;
        public int ActiveMuzzleSmokeWispParticles => _muzzleSmokeWispPs != null ? _muzzleSmokeWispPs.particleCount : 0;
        public int ActiveMuzzleSmokeParticles => ActiveMuzzleSmokePuffParticles + ActiveMuzzleSmokeWispParticles;
        public int CasingFloorBounceCount { get; private set; }
        public Color LastCasingColor { get; private set; }
        public float LastMuzzleSmokeAlpha { get; private set; }
        public float LastMuzzleSmokePuffAlpha { get; private set; }
        public float LastMuzzleSmokeWispAlpha { get; private set; }
        public int RapidShotHeatCount => _rapidShotHeatCount;
        public bool IsLowQualityPreset => _isLowQualityPreset;
        public Color LastTracerColor { get; private set; }
        public bool LastImpactUsedReducedGoreDust { get; private set; }
        public bool LastSparkWasArmorRicochet { get; private set; }
        public int ExitWoundDecalCount { get; private set; }
        public int HeadPopBloodBurstCount { get; private set; }
        public int SurfaceEnvironmentVfxCount { get; private set; }
        public BallisticSurfaceKind LastEnvironmentVfxSurface { get; private set; }
        public bool IsInitialized { get; private set; }
        public float SimulatedTime { get; private set; }

        private void Awake()
        {
            Instance = this;
            Initialize(_themeCatalog);
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;

            if (!IsInitialized)
                Initialize(_themeCatalog);

            SubscribeEvents();
            CoopBallisticProjectilePool.Instance?.RegisterImpactListener(this);
            if (CoopGoreSettings.ReducedGoreEnabled)
                ClearCrimsonBloodOnly();
        }

        private void OnDisable()
        {
            CoopBallisticProjectilePool.Instance?.UnregisterImpactListener(this);
            UnsubscribeEvents();
            ResetAllPools();
            if (Instance == this)
                Instance = null;
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            if (Instance == this)
                Instance = null;
            ReleaseOwnedMaterial(ref _ownedCasingMat);
            ReleaseOwnedMaterial(ref _ownedTracerMat);
            ReleaseOwnedMaterial(ref _ownedMuzzleMat);
            ReleaseOwnedMaterial(ref _ownedMuzzleSmokePuffMat);
            ReleaseOwnedMaterial(ref _ownedMuzzleSmokeWispMat);
            ReleaseOwnedMaterial(ref _ownedSparkMat);
            ReleaseOwnedMaterial(ref _ownedBloodParticleMat);
            if (_ownedBloodParticleTex != null)
            {
                if (Application.isPlaying)
                    Destroy(_ownedBloodParticleTex);
                else
                    DestroyImmediate(_ownedBloodParticleTex);
                _ownedBloodParticleTex = null;
            }
            ReleaseOwnedMaterial(ref _ownedDustMat);
            ReleaseOwnedMaterial(ref _ownedDecalMat);
            ReleaseOwnedMaterial(ref _ownedExplosionFlashMat);
            ReleaseOwnedMaterial(ref _ownedExplosionRingMat);
            if (_shockwaveRingMesh != null)
            {
                if (Application.isPlaying)
                    Destroy(_shockwaveRingMesh);
                else
                    DestroyImmediate(_shockwaveRingMesh);
                _shockwaveRingMesh = null;
            }
        }

        private void Update()
        {
            if (_lastManualStepFrame == Time.frameCount)
                return;

            StepSimulationInternal(Time.deltaTime);
        }

        public void Initialize(CoopPolygonThemeCatalog catalog)
        {
            if (IsInitialized)
            {
                if (catalog == null)
                    return;
                if (ReferenceEquals(_initializedCatalog, catalog) && ReferenceEquals(_currentBloodPrefab, catalog.BloodImpactVfxPrefab))
                    return;

                ApplyCatalogAssets(catalog);
                return;
            }

            _themeCatalog = catalog;
            _initializedCatalog = catalog;
            _currentBloodPrefab = catalog != null ? catalog.BloodImpactVfxPrefab : null;
            ResolveMaterials(catalog);
            CacheExpirationCallbacks();

            var casingsRoot = CreateContainer("CasingsPool");
            var tracersRoot = CreateContainer("MuzzleTracersPool");
            var sparksRoot = CreateContainer("SparkBurstsPool");
            var bloodBurstsRoot = CreateContainer("BloodBurstsPool");
            var bloodDecalsRoot = CreateContainer("BloodDecalsPool");
            var explosionsRoot = CreateContainer("ExplosionsPool");
            _shockwaveRingMesh = CreateShockwaveRingMesh();
            CreateMuzzleSmokeEmitters();

            string[] qualityNames = QualitySettings.names;
            int qualityLevel = QualitySettings.GetQualityLevel();
            if (qualityNames != null && qualityLevel >= 0 && qualityLevel < qualityNames.Length)
            {
                string qualityName = qualityNames[qualityLevel];
                _isLowQualityPreset = string.Equals(qualityName, "Low", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(qualityName, "Very Low", StringComparison.OrdinalIgnoreCase);
            }

            _casingPool = new CoopRingBufferPool<CasingSlot>(MaxCasings, i => CreateCasingSlot(casingsRoot, i));
            _tracerPool = new CoopRingBufferPool<MuzzleTracerSlot>(MaxMuzzleTracers, i => CreateMuzzleTracerSlot(tracersRoot, i));
            _sparkPool = new CoopRingBufferPool<SparkBurstSlot>(MaxSparkBursts, i => CreateSparkBurstSlot(sparksRoot, i));
            _bloodBurstPool = new CoopRingBufferPool<BloodBurstSlot>(MaxBloodImpacts, i => CreateBloodBurstSlot(bloodBurstsRoot, _currentBloodPrefab, i));
            _bloodDecalPool = new CoopRingBufferPool<BloodDecalSlot>(MaxBloodDecals, i => CreateBloodDecalSlot(bloodDecalsRoot, i));
            _severedLimbPool = new CoopRingBufferPool<SeveredLimbSlot>(MaxSeveredLimbs, _ => new SeveredLimbSlot());
            _explosionPool = new CoopRingBufferPool<ExplosionSlot>(ExplosionPoolCapacity, i => CreateExplosionSlot(explosionsRoot, i));

            IsInitialized = true;
            if (isActiveAndEnabled)
                SubscribeEvents();
        }

        public void StepSimulation(float dt)
        {
            _lastManualStepFrame = Time.frameCount;
            StepSimulationInternal(dt);
        }

        private void StepSimulationInternal(float dt)
        {
            if (!IsInitialized || float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                return;

            float clampedDt = dt > 0.05f ? 0.05f : dt;
            SimulatedTime += dt;

            _casingPool.TickExpirations(SimulatedTime, _onCasingExpired);
            _tracerPool.TickExpirations(SimulatedTime, _onTracerExpired);
            _sparkPool.TickExpirations(SimulatedTime, _onSparkExpired);
            _bloodBurstPool.TickExpirations(SimulatedTime, _onBloodBurstExpired);
            _bloodDecalPool.TickExpirations(SimulatedTime, _onBloodDecalExpired);
            _severedLimbPool.TickExpirations(SimulatedTime, _onSeveredLimbExpired);
            _explosionPool.TickExpirations(SimulatedTime, _onExplosionExpired);

            StepCasings(clampedDt);
            StepTracers(clampedDt);
            StepBloodDecals();
            StepExplosions(clampedDt);
        }

        public void ResetAllPools()
        {
            if (!IsInitialized)
                return;

            _casingPool.ClearAll(_onCasingExpired);
            _tracerPool.ClearAll(_onTracerExpired);
            _sparkPool.ClearAll(_onSparkExpired);
            _bloodBurstPool.ClearAll(_onBloodBurstExpired);
            _bloodDecalPool.ClearAll(_onBloodDecalExpired);
            _severedLimbPool.ClearAll(_onSeveredLimbExpired);
            _explosionPool.ClearAll(_onExplosionExpired);

            if (_muzzleSmokePuffPs != null)
                _muzzleSmokePuffPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            if (_muzzleSmokeWispPs != null)
                _muzzleSmokeWispPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            _rapidShotHeatCount = 0;
            _lastShotSimulatedTime = -10f;
            _lastCasingBounceAudioTime = -10f;
            _lastFiredWasShotgunOrHeavy = false;
            CasingFloorBounceCount = 0;
            LastMuzzleSmokeAlpha = 0f;
            LastMuzzleSmokePuffAlpha = 0f;
            LastMuzzleSmokeWispAlpha = 0f;
            LastImpactUsedReducedGoreDust = false;
            LastSparkWasArmorRicochet = false;
            ExitWoundDecalCount = 0;
            HeadPopBloodBurstCount = 0;
            SurfaceEnvironmentVfxCount = 0;
        }

        public void SetLocalShooterContext(Vector3 playerVelocity, float adsAmount01)
        {
            _localPlayerVelocity = playerVelocity;
            _localAdsAmount01 = Mathf.Clamp01(adsAmount01);
        }

        private float EffectiveBloodDecalDurationSeconds => _isLowQualityPreset ? 60.0f : BloodDecalDurationSeconds;

        public void SetLowQualityPreset(bool isLowQuality)
        {
            _isLowQualityPreset = isLowQuality;
            if (isLowQuality && _muzzleSmokeWispPs != null)
                _muzzleSmokeWispPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        public void SpawnExplosionBurst(Vector3 worldPos, float radiusMeters)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            float safeRadius = (float.IsNaN(radiusMeters) || float.IsInfinity(radiusMeters) || radiusMeters <= 0f)
                ? BalanceCatalog.NoiseDecoyDetonationRadiusMeters
                : Mathf.Clamp(radiusMeters, 0.5f, 25f);

            ExplosionSlot slot = _explosionPool.AcquireNext(SimulatedTime, ExplosionDurationSeconds, out _);
            slot.TargetRadiusMeters = safeRadius;
            slot.Elapsed = 0f;
            slot.Root.transform.SetPositionAndRotation(worldPos, Quaternion.identity);

            float initialFlashScale = safeRadius * 0.30f;
            slot.FlashTransform.localScale = new Vector3(initialFlashScale, initialFlashScale, initialFlashScale);
            slot.FlashBlock.SetColor(BaseColorId, ExplosionFlashBaseColor);
            slot.FlashBlock.SetColor(ColorId, ExplosionFlashBaseColor);
            slot.FlashRenderer.SetPropertyBlock(slot.FlashBlock);

            float initialRingRadius = safeRadius * 0.15f;
            slot.RingTransform.localScale = new Vector3(initialRingRadius, 1f, initialRingRadius);
            slot.RingBlock.SetColor(BaseColorId, ExplosionRingBaseColor);
            slot.RingBlock.SetColor(ColorId, ExplosionRingBaseColor);
            slot.RingRenderer.SetPropertyBlock(slot.RingBlock);

            slot.Root.SetActive(true);

            // 3 radial mechanical spark bursts (respects Reduced Gore: no blood/gore emitted).
            SpawnSparkBurst(worldPos + new Vector3(0.35f, 0.25f, 0.0f), new Vector3(0.75f, 0.66f, 0.0f).normalized, isArmorRicochet: true);
            SpawnSparkBurst(worldPos + new Vector3(-0.25f, 0.25f, 0.28f), new Vector3(-0.58f, 0.66f, 0.48f).normalized, isArmorRicochet: true);
            SpawnSparkBurst(worldPos + new Vector3(-0.18f, 0.25f, -0.30f), new Vector3(-0.42f, 0.68f, -0.60f).normalized, isArmorRicochet: true);

            SpatialImpulseKind impulseKind = safeRadius <= 3.5f
                ? SpatialImpulseKind.MolotovIgnition
                : SpatialImpulseKind.FragExplosion;
            CoopSpatialCameraImpulseDirector.TryTrigger(impulseKind, worldPos, Vector3.zero);
        }

        public void SpawnArcChainBeam(Vector3 fromWorldPos, Vector3 toWorldPos)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            MuzzleTracerSlot slot = _tracerPool.AcquireNext(SimulatedTime, 0.14f, out _);
            slot.FlashRemaining = 0f;
            slot.FlashQuad.SetActive(false);
            slot.TracerRemaining = 0.14f;
            slot.Tint = ArcElectricCyanColor;

            slot.TracerLine.SetPosition(0, fromWorldPos);
            slot.TracerLine.SetPosition(1, toWorldPos);
            slot.TracerBlock.SetColor(BaseColorId, ArcElectricCyanColor);
            slot.TracerBlock.SetColor(ColorId, ArcElectricCyanColor);
            slot.TracerLine.SetPropertyBlock(slot.TracerBlock);
            slot.TracerLine.enabled = true;
            slot.Root.SetActive(true);
        }

        public void SpawnAmmoModProcVfx(AmmoModType mod, Vector3 worldPos)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            Color burstColor;
            switch (mod)
            {
                case AmmoModType.Incendiary: burstColor = IncendiaryFlameColor; break;
                case AmmoModType.CryoSlow: burstColor = CryoFrostColor; break;
                case AmmoModType.ArcChain: burstColor = ArcElectricCyanColor; break;
                case AmmoModType.ArmorShred: burstColor = ArmorShredSparkColor; break;
                default: return;
            }

            SparkBurstSlot slot = _sparkPool.AcquireNext(SimulatedTime, SparkDurationSeconds, out _);
            slot.Root.transform.position = worldPos;
            slot.Root.SetActive(true);
            slot.Ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            EmitRadialBurst(slot.Ps, worldPos, Vector3.up, 7, 3.6f, 0.30f, 0.08f, burstColor);
        }

        public bool RegisterSeveredLimbSlot(GameObject limbRoot = null, float lifetimeSeconds = SeveredLimbDurationSeconds)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            if (CoopGoreSettings.ReducedGoreEnabled)
            {
                if (limbRoot != null)
                    limbRoot.SetActive(false);
                return false;
            }

            if (limbRoot != null)
            {
                for (int i = 0; i < MaxSeveredLimbs; i++)
                {
                    if (!_severedLimbPool.IsSlotActive(i))
                        continue;

                    SeveredLimbSlot existing = _severedLimbPool.GetItem(i);
                    if (ReferenceEquals(existing.LimbRoot, limbRoot))
                    {
                        existing.LimbRoot = null;
                        _severedLimbPool.DeactivateSlot(i);
                    }
                }
            }

            SeveredLimbSlot slot = _severedLimbPool.AcquireNext(SimulatedTime, lifetimeSeconds, out bool evictedOldest);
            if (evictedOldest && slot.LimbRoot != null && !ReferenceEquals(slot.LimbRoot, limbRoot))
                slot.LimbRoot.SetActive(false);

            slot.LimbRoot = limbRoot;
            if (limbRoot != null)
                limbRoot.SetActive(true);
            return true;
        }

        public bool EvictOldestSeveredLimb()
        {
            if (!IsInitialized || _severedLimbPool == null)
                return false;

            return _severedLimbPool.DeactivateOldest(_onSeveredLimbExpired);
        }

        public void OnWeaponFired(
            WeaponId weaponId,
            OverclockTier overclockTier,
            Vector3 muzzleOrigin,
            Vector3 shotDirection,
            Vector3 endPoint,
            Transform ejectionPort,
            uint shotId)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            Vector3 dir = shotDirection.sqrMagnitude > 0.0001f ? shotDirection.normalized : Vector3.forward;
            Vector3 safeEnd = (endPoint - muzzleOrigin).sqrMagnitude > 0.0001f
                ? endPoint
                : muzzleOrigin + dir * 35f;

            _lastFiredWasShotgunOrHeavy = IsHeavySmokeWeapon(weaponId);
            SpawnCasing(weaponId, muzzleOrigin, dir, ejectionPort);
            SpawnMuzzleAndTracer(weaponId, overclockTier, muzzleOrigin, dir, safeEnd);
            EmitMuzzleSmoke(weaponId, muzzleOrigin, dir);
        }

        public void OnWeaponHitConfirmed(
            HitFeedbackTier tier,
            HitZoneKind zone,
            Vector3 hitPoint,
            Vector3 hitNormal,
            bool isEnvironment,
            int spDelta,
            OverclockTier overclockTier)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            Vector3 normal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;

            if (tier == HitFeedbackTier.ArmorDeflect)
            {
                LastSparkWasArmorRicochet = true;
                SpawnSparkBurst(hitPoint, normal, isArmorRicochet: true);
                return;
            }

            if (isEnvironment)
            {
                LastSparkWasArmorRicochet = false;
                SpawnSparkBurst(hitPoint, normal, isArmorRicochet: false);
                return;
            }

            if (tier == HitFeedbackTier.None)
                return;

            if (CoopGoreSettings.ReducedGoreEnabled)
            {
                LastImpactUsedReducedGoreDust = true;
                SpawnReducedGoreDustBurst(hitPoint, normal);
                return;
            }

            LastImpactUsedReducedGoreDust = false;
            SpawnCrimsonBloodBurst(hitPoint, normal, tier);
            if (CoopExpandingBloodDecalPool.Instance == null)
                SpawnBloodDecal(hitPoint, normal, tier);
            if (tier == HitFeedbackTier.CriticalHead || tier == HitFeedbackTier.KillOrDismember)
                TrySpawnExitWoundDecal(hitPoint, -normal, tier == HitFeedbackTier.KillOrDismember);

            switch (tier)
            {
                case HitFeedbackTier.Body:
                    TryScheduleBallisticSpray(hitPoint, -normal, 1, 5.8f, 0.35f, isCastOffArc: false, isShotgunOrExplosive: _lastFiredWasShotgunOrHeavy);
                    CoopArterialSprayPool.Instance?.SpawnBallisticSprayBurst(hitPoint, -normal, 3, isCriticalOrSever: false, holdSec: -1f, fadeSec: -1f);
                    break;
                case HitFeedbackTier.CriticalHead:
                    TryScheduleBallisticSpray(hitPoint, -normal, 1, 8.0f, 0.72f, isCastOffArc: false, isShotgunOrExplosive: _lastFiredWasShotgunOrHeavy);
                    CoopArterialSprayPool.Instance?.SpawnBallisticSprayBurst(hitPoint, -normal, 5, isCriticalOrSever: true, holdSec: -1f, fadeSec: -1f);
                    break;
                case HitFeedbackTier.KillOrDismember:
                    TryScheduleBallisticSpray(hitPoint, -normal, 2, 9.5f, 1.0f, isCastOffArc: false, isShotgunOrExplosive: _lastFiredWasShotgunOrHeavy);
                    CoopArterialSprayPool.Instance?.SpawnBallisticSprayBurst(hitPoint, -normal, 8, isCriticalOrSever: true, holdSec: -1f, fadeSec: -1f);
                    break;
            }
        }

        public void SpawnDismembermentBloodFountain(Vector3 worldPos, Vector3 shotDirection, bool isHeadPop)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            if (CoopGoreSettings.ReducedGoreEnabled)
            {
                LastImpactUsedReducedGoreDust = true;
                SpawnReducedGoreDustBurst(worldPos, Vector3.up);
                return;
            }

            LastImpactUsedReducedGoreDust = false;
            if (isHeadPop)
                HeadPopBloodBurstCount++;

            Vector3 burstNormal = shotDirection.sqrMagnitude > 0.0001f ? shotDirection.normalized : Vector3.up;
            SpawnCrimsonBloodBurst(worldPos, Vector3.up, HitFeedbackTier.KillOrDismember);
            CoopArterialSprayPool.Instance?.SpawnBallisticSprayBurst(
                worldPos,
                burstNormal,
                isHeadPop ? 10 : 8,
                isCriticalOrSever: true);
            TrySpawnExitWoundDecal(worldPos, burstNormal, isKillOrHeadPop: true);
            TryScheduleBallisticSpray(
                worldPos,
                burstNormal,
                isHeadPop ? 4 : 2,
                isHeadPop ? 9.2f : 7.0f,
                isHeadPop ? 1.0f : 0.78f,
                isCastOffArc: !isHeadPop,
                isShotgunOrExplosive: isHeadPop);
        }

        /// <summary>
        /// S032C WP-03: Emits a directional 16-particle arterial head-pop fountain + 1 floor blood decal
        /// via RaycastNonAlloc, or swaps cleanly to ReducedGoreDustColor sparks when Reduced Gore is enabled.
        /// </summary>
        public void EmitHeadPopBurst(Vector3 headWorldPos, Vector3 bulletDirectionWorld)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            Vector3 dir = bulletDirectionWorld.sqrMagnitude > 0.0001f ? bulletDirectionWorld.normalized : Vector3.forward;

            if (CoopGoreSettings.ReducedGoreEnabled)
            {
                LastImpactUsedReducedGoreDust = true;
                SpawnReducedGoreDustBurst(headWorldPos, Vector3.up);
                return;
            }

            LastImpactUsedReducedGoreDust = false;
            HeadPopBloodBurstCount++;

            BloodBurstSlot slot = _bloodBurstPool.AcquireNext(SimulatedTime, BloodBurstDurationSeconds, out _);
            slot.IsCrimson = true;
            slot.Root.transform.SetPositionAndRotation(headWorldPos, SafeLookRotation(Vector3.up));
            slot.Root.SetActive(true);

            if (slot.DustPs != null)
            {
                slot.DustPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                slot.DustPs.gameObject.SetActive(false);
            }

            if (slot.PrefabRoot != null)
            {
                slot.PrefabRoot.SetActive(true);
                if (slot.PrefabParticles != null)
                {
                    for (int i = 0; i < slot.PrefabParticles.Length; i++)
                    {
                        ParticleSystem ps = slot.PrefabParticles[i];
                        if (ps == null)
                            continue;
                        ps.Clear(false);
                        ps.Play(false);
                    }
                }
            }

            Vector3 fountainAxis = (Vector3.up * 0.72f + dir * 0.68f).normalized;
            EmitStochasticBloodSlot(slot, headWorldPos, Vector3.up, fountainAxis, severityTier: 2, forcedArchetype: BloodBurstArchetype.ExplosiveVaporCloud);

            if (CoopExpandingBloodDecalPool.Instance == null)
                SpawnBloodDecal(headWorldPos, Vector3.up, HitFeedbackTier.KillOrDismember);
            TryScheduleBallisticSpray(headWorldPos, dir, 4, 9.6f, 1.0f, isCastOffArc: false, isShotgunOrExplosive: true);
        }

        private void TryScheduleBallisticSpray(
            Vector3 hitPoint,
            Vector3 exitDirection,
            int rayCount,
            float exitSpeedMps,
            float severity01,
            bool isCastOffArc = false,
            bool isShotgunOrExplosive = false)
        {
            CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;
            if (decalPool == null || CoopGoreSettings.ReducedGoreEnabled)
                return;

            Vector3 dir = exitDirection.sqrMagnitude > 0.0001f ? exitDirection.normalized : Vector3.forward;
            Vector3 velocity = dir * exitSpeedMps + Vector3.up * (0.45f + 0.65f * severity01);
            _ballisticSeed = BloodSplatterKinematicsDomain.MixSeed(_ballisticSeed, rayCount * 17 + 5);
            decalPool.ScheduleBallisticBloodSpray(
                hitPoint,
                velocity,
                rayCount,
                severity01,
                _ballisticSeed,
                holdDurationSec: -1f,
                fadeDurationSec: -1f,
                isCastOffArc: isCastOffArc,
                isShotgunOrExplosive: isShotgunOrExplosive);
        }

        public bool TrySpawnExitWoundDecal(Vector3 hitPoint, Vector3 shotDirection, bool isKillOrHeadPop)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            if (CoopGoreSettings.ReducedGoreEnabled)
                return false;

            Vector3 dir = shotDirection.sqrMagnitude > 0.0001f ? shotDirection.normalized : Vector3.forward;
            int enemyLayer = LayerMask.NameToLayer("EnemyHitRegion");
            if (enemyLayer < 0)
                enemyLayer = 8;
            int exitMask = ProbeLayerMask & ~(1 << enemyLayer);

            int hitCount = Physics.RaycastNonAlloc(
                hitPoint,
                dir,
                _exitWoundProbe,
                ExitWoundMaxDistanceMeters,
                exitMask,
                QueryTriggerInteraction.Ignore);

            if (hitCount <= 0)
                return false;

            RaycastHit hit = _exitWoundProbe[0];
            if (!IsStaticWorldSurfaceCollider(hit.collider, hit.rigidbody))
                return false;

            Vector3 decalNormal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal.normalized : -dir;
            Vector3 decalPoint = hit.point + decalNormal * ExitWoundSurfaceOffsetMeters;
            float minScale = isKillOrHeadPop ? 0.85f : 0.55f;
            float maxScale = isKillOrHeadPop ? 1.15f : 0.88f;

            CoopExpandingBloodDecalPool unifiedPool = CoopExpandingBloodDecalPool.Instance;
            if (unifiedPool == null)
            {
                ProjectBloodDecalOnSurface(decalPoint, decalNormal, minScale, maxScale);
            }
            else if (BloodDripAndCoagulationDomain.IsVerticalWallSurface(decalNormal.y))
            {
                unifiedPool.HandlePhysicalBloodParticleImpact(
                    hit.point,
                    decalNormal,
                    dir * 8.0f,
                    volumeAreaM2: isKillOrHeadPop ? 0.048f : 0.032f,
                    sizeScale: isKillOrHeadPop ? 1.00f : 0.76f,
                    preferAnimatedWallDrip: true,
                    distanceFromWoundM: hit.distance,
                    isCastOffArc: false,
                    isShotgunOrExplosive: isKillOrHeadPop || _lastFiredWasShotgunOrHeavy);
            }
            ExitWoundDecalCount++;
            return true;
        }

        public void OnReloadStageEntered(WeaponId weaponId, MechanicalReloadStage stage, bool isEmptyReload)
        {
        }

        public void OnWeaponDryFire(WeaponId weaponId)
        {
        }

        public void OnWeaponEquipped(WeaponId weaponId)
        {
        }

        private void SpawnCasing(WeaponId weaponId, Vector3 muzzleOrigin, Vector3 shotDir, Transform ejectionPort)
        {
            Vector3 spawnPos;
            Quaternion spawnRot;
            Vector3 ejectRight;
            Vector3 ejectUp;
            Vector3 ejectForward;

            if (ejectionPort != null)
            {
                ejectRight = ejectionPort.right;
                ejectUp = ejectionPort.up;
                ejectForward = ejectionPort.forward;
                spawnPos = ejectionPort.position + ejectRight * 0.06f;
                spawnRot = ejectionPort.rotation;
            }
            else
            {
                ejectForward = shotDir.sqrMagnitude > 0.0001f ? shotDir.normalized : Vector3.forward;
                ejectRight = Vector3.Cross(Vector3.up, ejectForward);
                if (ejectRight.sqrMagnitude < 0.0001f)
                    ejectRight = Vector3.right;
                else
                    ejectRight.Normalize();
                ejectUp = Vector3.Cross(ejectForward, ejectRight).normalized;

                spawnPos = muzzleOrigin + ejectRight * 0.06f + ejectUp * 0.02f - ejectForward * 0.18f;
                spawnRot = SafeLookRotation(ejectForward);
            }

            bool isShotgunShell = string.Equals(weaponId.Value, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase);
            Color casingColor = isShotgunShell ? CasingShotgunCrimsonColor : CasingBrassColor;
            LastCasingColor = casingColor;

            CasingSlot slot = _casingPool.AcquireNext(SimulatedTime, CasingLifetimeSeconds, out _);
            slot.Transform.SetPositionAndRotation(spawnPos, spawnRot);
            slot.Transform.localScale = isShotgunShell ? ShotgunHullScale : BrassCasingScale;
            slot.Block.SetColor(BaseColorId, casingColor);
            slot.Block.SetColor(ColorId, casingColor);
            slot.Renderer.SetPropertyBlock(slot.Block);

            float rightSpeed = UnityEngine.Random.Range(1.8f, 2.6f);
            float upSpeed = UnityEngine.Random.Range(1.1f, 1.7f);
            float fwdSpeed = UnityEngine.Random.Range(-0.3f, 0.4f);
            slot.Velocity = ejectRight * rightSpeed
                + ejectUp * upSpeed
                + ejectForward * fwdSpeed
                + _localPlayerVelocity * 0.5f;

            float spinSignX = UnityEngine.Random.value >= 0.5f ? 1f : -1f;
            float spinSignY = UnityEngine.Random.value >= 0.5f ? 1f : -1f;
            slot.AngularVelocity = new Vector3(
                UnityEngine.Random.Range(380f, 720f) * spinSignX,
                UnityEngine.Random.Range(380f, 720f) * spinSignY,
                0f);

            int hitCount = Physics.RaycastNonAlloc(
                spawnPos + Vector3.up * 0.05f,
                Vector3.down,
                _casingHits,
                25f,
                ProbeLayerMask,
                QueryTriggerInteraction.Ignore);

            if (TrySelectClosestCasingHit(hitCount, out RaycastHit groundHit))
            {
                slot.GroundY = groundHit.point.y;
                slot.GroundNormal = groundHit.normal;
            }
            else
            {
                slot.GroundY = spawnPos.y - 1.5f;
                slot.GroundNormal = Vector3.up;
            }

            slot.HasBounced = false;
            slot.Settled = false;
            slot.Root.layer = VfxLayer;
            slot.Root.SetActive(true);
        }

        private void EmitMuzzleSmoke(WeaponId weaponId, Vector3 muzzleOrigin, Vector3 shotDir)
        {
            if (SimulatedTime - _lastShotSimulatedTime <= MuzzleSmokeBarrelHeatWindowSeconds)
            {
                if (_rapidShotHeatCount < 12)
                    _rapidShotHeatCount++;
            }
            else
            {
                _rapidShotHeatCount = 1;
            }
            _lastShotSimulatedTime = SimulatedTime;

            bool isAds = _localAdsAmount01 > 0.5f;
            Vector3 dir = shotDir.sqrMagnitude > 0.0001f ? shotDir.normalized : Vector3.forward;

            // Layer A: Instant Gunpowder Puff (DiscSmoke01) on every shot, kept lightweight even on Low preset.
            if (_muzzleSmokePuffPs != null)
            {
                float puffAlpha = isAds ? 0.15f : 0.36f;
                LastMuzzleSmokePuffAlpha = puffAlpha;
                LastMuzzleSmokeAlpha = puffAlpha;

                float scaleJitter = UnityEngine.Random.Range(0.92f, 1.08f);
                _puffEmitParams.position = isAds ? muzzleOrigin + dir * 0.08f : muzzleOrigin;
                _puffEmitParams.velocity = dir * UnityEngine.Random.Range(1.15f, 1.55f) + _localPlayerVelocity * 0.25f;
                _puffEmitParams.startLifetime = UnityEngine.Random.Range(0.20f, 0.30f);
                _puffEmitParams.startSize3D = new Vector3(0.72f * scaleJitter, 1.18f * scaleJitter, 1f);
                _puffEmitParams.rotation = UnityEngine.Random.Range(-25f, 25f);
                _puffEmitParams.startColor = new Color(1f, 1f, 1f, puffAlpha);
                _muzzleSmokePuffPs.Emit(_puffEmitParams, 1);
            }

            // Layer B: Lingering Hot-Barrel Wisp (CandleSmoke01) on rapid fire >= 2 shots or heavy Shotgun/DMR shots.
            if (!_isLowQualityPreset
                && _muzzleSmokeWispPs != null
                && (_rapidShotHeatCount >= 2 || IsHeavySmokeWeapon(weaponId)))
            {
                float wispAlpha = isAds ? 0.13f : 0.32f;
                LastMuzzleSmokeWispAlpha = wispAlpha;

                float scaleJitter = UnityEngine.Random.Range(0.92f, 1.08f);
                _wispEmitParams.position = muzzleOrigin + dir * (isAds ? 0.09f : 0.04f);
                _wispEmitParams.velocity = Vector3.up * UnityEngine.Random.Range(0.20f, 0.32f)
                    + dir * 0.18f
                    + _localPlayerVelocity * 0.12f;
                _wispEmitParams.startLifetime = UnityEngine.Random.Range(0.68f, 0.98f);
                _wispEmitParams.startSize3D = new Vector3(0.55f * scaleJitter, 1.32f * scaleJitter, 1f);
                _wispEmitParams.rotation = UnityEngine.Random.Range(-15f, 15f);
                _wispEmitParams.startColor = new Color(1f, 1f, 1f, wispAlpha);
                _muzzleSmokeWispPs.Emit(_wispEmitParams, 1);
            }
        }

        private static bool IsHeavySmokeWeapon(WeaponId weaponId)
        {
            string id = weaponId.Value;
            return string.Equals(id, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "wpn_mk14_scout", StringComparison.OrdinalIgnoreCase);
        }

        private void SpawnMuzzleAndTracer(
            WeaponId weaponId,
            OverclockTier overclockTier,
            Vector3 muzzleOrigin,
            Vector3 dir,
            Vector3 endPoint)
        {
            Color tint = ResolveTracerColor(weaponId, overclockTier);
            LastTracerColor = tint;

            MuzzleTracerSlot slot = _tracerPool.AcquireNext(SimulatedTime, TracerDurationSeconds, out _);
            slot.Tint = tint;
            slot.FlashRemaining = MuzzleFlashDurationSeconds;
            slot.TracerRemaining = TracerDurationSeconds;

            slot.FlashTransform.SetPositionAndRotation(
                muzzleOrigin + dir * 0.03f,
                SafeLookRotation(dir) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f)));
            slot.FlashBlock.SetColor(BaseColorId, tint);
            slot.FlashBlock.SetColor(ColorId, tint);
            slot.FlashRenderer.SetPropertyBlock(slot.FlashBlock);
            slot.FlashQuad.SetActive(true);

            slot.TracerLine.startColor = tint;
            slot.TracerLine.endColor = tint;
            slot.TracerLine.SetPosition(0, muzzleOrigin);
            slot.TracerLine.SetPosition(1, endPoint);
            slot.TracerBlock.SetColor(BaseColorId, tint);
            slot.TracerBlock.SetColor(ColorId, tint);
            slot.TracerLine.SetPropertyBlock(slot.TracerBlock);
            slot.TracerLine.enabled = true;

            slot.Root.SetActive(true);
        }

        public void SpawnBarricadeWoodImpactBurst(Vector3 hitPoint, Vector3 hitNormal, bool isTear)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            if (_sparkPool == null)
                return;

            Vector3 normal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;
            SparkBurstSlot slot = _sparkPool.AcquireNext(SimulatedTime, SparkDurationSeconds, out _);
            slot.Root.SetActive(true);
            slot.Ps.Clear(false);

            int count = isTear ? 14 : 9;
            slot.Block.SetColor(BaseColorId, WoodSplinterLightColor);
            slot.Block.SetColor(ColorId, WoodSplinterLightColor);
            slot.Renderer.SetPropertyBlock(slot.Block);

            Vector3 tangentA = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up);
            if (tangentA.sqrMagnitude < 0.0001f)
                tangentA = Vector3.right;
            else
                tangentA.Normalize();
            Vector3 tangentB = Vector3.Cross(normal, tangentA);

            ParticleSystem.EmitParams emit = default;
            emit.position = hitPoint + normal * 0.02f;
            emit.applyShapeToPosition = false;

            float spread = isTear ? 0.78f : 0.62f;
            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                Vector3 velDir = (normal + (tangentA * Mathf.Cos(angle) + tangentB * Mathf.Sin(angle)) * spread).normalized;
                float speed = (isTear ? 3.2f : 2.2f) + (i % 4) * 0.65f;

                emit.velocity = velDir * speed;
                emit.startLifetime = isTear ? (0.28f + (i % 3) * 0.04f) : (0.22f + (i % 3) * 0.03f);
                emit.startSize = (i % 3 == 2) ? (isTear ? 0.062f : 0.052f) : (isTear ? 0.046f : 0.034f);
                emit.startColor = (i % 3) == 0
                    ? WoodSplinterDarkColor
                    : ((i % 3) == 1 ? WoodSplinterLightColor : WoodSawdustColor);
                slot.Ps.Emit(emit, 1);
            }

            slot.Ps.Play(false);
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            PresentBallisticEnvironmentImpact(in impact);
        }

        public void PresentBallisticEnvironmentImpact(in BallisticSurfaceImpactEvent impact)
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            if (_sparkPool == null)
                return;

            Vector3 normal = impact.Normal.sqrMagnitude > 0.0001f ? impact.Normal.normalized : Vector3.up;
            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                impact.WeaponId, impact.OverclockTier, impact.AmmoMod);

            LastEnvironmentVfxSurface = impact.SurfaceKind;
            SurfaceEnvironmentVfxCount++;

            if (impact.SurfaceKind == BallisticSurfaceKind.Wood)
            {
                SpawnBarricadeWoodImpactBurst(
                    impact.Point,
                    impact.Role == BallisticImpactRole.PenetrationExit && impact.IncomingDirection.sqrMagnitude > 0.0001f
                        ? impact.IncomingDirection.normalized
                        : normal,
                    isTear: impact.Role == BallisticImpactRole.ShotgunClusterCenter || impact.Role == BallisticImpactRole.PenetrationExit);
                return;
            }

            bool isArc = caliber.IsEnergyScorch || impact.AmmoMod == AmmoModType.ArcChain;
            bool isRicochet = impact.Role == BallisticImpactRole.RicochetGouge;
            bool isMetal = impact.SurfaceKind == BallisticSurfaceKind.Metal;

            SparkBurstSlot slot = _sparkPool.AcquireNext(SimulatedTime, SparkDurationSeconds, out _);
            slot.Root.SetActive(true);
            slot.Ps.Clear(false);

            Vector3 burstDir = isRicochet && impact.ReflectedDirection.sqrMagnitude > 0.0001f
                ? impact.ReflectedDirection.normalized
                : (impact.Role == BallisticImpactRole.PenetrationExit && impact.IncomingDirection.sqrMagnitude > 0.0001f
                    ? impact.IncomingDirection.normalized
                    : normal);

            Color primary;
            Color secondary;
            int count;
            float speedMin;
            float speedMax;
            float sizeMin;
            float sizeMax;
            float spread;

            if (isArc)
            {
                primary = ArcElectricCyanColor;
                secondary = Color.white;
                count = 10;
                speedMin = 2.8f;
                speedMax = 6.2f;
                sizeMin = 0.040f;
                sizeMax = 0.072f;
                spread = 0.65f;
            }
            else if (isRicochet || isMetal)
            {
                primary = ArmorRicochetColor;
                secondary = ArmorRicochetCoreColor;
                count = isRicochet ? 12 : 8;
                speedMin = isRicochet ? 4.8f : 3.2f;
                speedMax = isRicochet ? 8.6f : 5.8f;
                sizeMin = 0.032f;
                sizeMax = 0.056f;
                spread = isRicochet ? 0.34f : 0.52f;
            }
            else if (impact.SurfaceKind == BallisticSurfaceKind.Glass)
            {
                primary = new Color(0.84f, 0.95f, 1.0f, 0.88f);
                secondary = Color.white;
                count = 9;
                speedMin = 2.2f;
                speedMax = 4.6f;
                sizeMin = 0.035f;
                sizeMax = 0.065f;
                spread = 0.62f;
            }
            else
            {
                // Concrete / Asphalt / Plaster / Dirt dust puff
                primary = impact.SurfaceKind == BallisticSurfaceKind.Plaster
                    ? new Color(0.80f, 0.78f, 0.74f, 0.85f)
                    : (impact.SurfaceKind == BallisticSurfaceKind.Dirt
                        ? new Color(0.45f, 0.36f, 0.26f, 0.85f)
                        : ReducedGoreDustColor);
                secondary = new Color(0.64f, 0.62f, 0.58f, 0.75f);
                count = impact.Role == BallisticImpactRole.ShotgunClusterCenter ? 14 : 7;
                speedMin = 1.4f;
                speedMax = 3.6f;
                sizeMin = 0.055f;
                sizeMax = 0.115f;
                spread = 0.72f;
            }

            slot.Block.SetColor(BaseColorId, primary);
            slot.Block.SetColor(ColorId, primary);
            slot.Renderer.SetPropertyBlock(slot.Block);

            Vector3 tangentA = Vector3.Cross(burstDir, Mathf.Abs(burstDir.y) > 0.9f ? Vector3.right : Vector3.up);
            if (tangentA.sqrMagnitude < 0.0001f)
                tangentA = Vector3.right;
            else
                tangentA.Normalize();
            Vector3 tangentB = Vector3.Cross(burstDir, tangentA);

            ParticleSystem.EmitParams emit = default;
            emit.position = impact.Point + normal * 0.02f;
            emit.applyShapeToPosition = false;

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                Vector3 velDir = (burstDir + (tangentA * Mathf.Cos(angle) + tangentB * Mathf.Sin(angle)) * spread).normalized;
                float t = (i % 4) / 3f;
                emit.velocity = velDir * Mathf.Lerp(speedMin, speedMax, t);
                emit.startLifetime = isRicochet || isMetal ? 0.24f : 0.34f;
                emit.startSize = Mathf.Lerp(sizeMin, sizeMax, (i % 3) * 0.5f);
                emit.startColor = (i & 1) == 0 ? primary : secondary;
                slot.Ps.Emit(emit, 1);
            }

            slot.Ps.Play(false);
        }

        private void SpawnSparkBurst(Vector3 hitPoint, Vector3 normal, bool isArmorRicochet)
        {
            SparkBurstSlot slot = _sparkPool.AcquireNext(SimulatedTime, SparkDurationSeconds, out _);
            slot.Root.SetActive(true);
            slot.Ps.Clear(false);

            int count = isArmorRicochet ? 10 : 8;
            Color primary = isArmorRicochet ? ArmorRicochetColor : EnvSparkColor;
            Color secondary = isArmorRicochet ? ArmorRicochetCoreColor : EnvSparkColor;

            slot.Block.SetColor(BaseColorId, primary);
            slot.Block.SetColor(ColorId, primary);
            slot.Renderer.SetPropertyBlock(slot.Block);

            Vector3 tangentA = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up);
            if (tangentA.sqrMagnitude < 0.0001f)
                tangentA = Vector3.right;
            else
                tangentA.Normalize();
            Vector3 tangentB = Vector3.Cross(normal, tangentA);

            ParticleSystem.EmitParams emit = default;
            emit.position = hitPoint + normal * 0.02f;
            emit.applyShapeToPosition = false;

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                float spread = isArmorRicochet ? 0.65f : 0.45f;
                Vector3 velDir = (normal + (tangentA * Mathf.Cos(angle) + tangentB * Mathf.Sin(angle)) * spread).normalized;
                float speed = (isArmorRicochet ? 5.2f : 3.4f) + (i % 3) * 0.9f;

                emit.velocity = velDir * speed;
                emit.startLifetime = isArmorRicochet ? 0.28f : 0.22f;
                emit.startSize = isArmorRicochet ? 0.055f : 0.04f;
                emit.startColor = (i & 1) == 0 ? primary : secondary;
                slot.Ps.Emit(emit, 1);
            }

            slot.Ps.Play(false);
        }

        private void SpawnCrimsonBloodBurst(Vector3 hitPoint, Vector3 normal, HitFeedbackTier tier = HitFeedbackTier.Body)
        {
            BloodBurstSlot slot = _bloodBurstPool.AcquireNext(SimulatedTime, BloodBurstDurationSeconds, out _);
            slot.IsCrimson = true;
            slot.Root.transform.SetPositionAndRotation(hitPoint, SafeLookRotation(normal));
            slot.Root.SetActive(true);

            if (slot.DustPs != null)
            {
                slot.DustPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                slot.DustPs.gameObject.SetActive(false);
            }

            if (slot.PrefabRoot != null)
            {
                slot.PrefabRoot.SetActive(true);
                if (slot.PrefabParticles != null)
                {
                    for (int i = 0; i < slot.PrefabParticles.Length; i++)
                    {
                        ParticleSystem ps = slot.PrefabParticles[i];
                        if (ps == null)
                            continue;
                        ps.Clear(false);
                        ps.Play(false);
                    }
                }
            }

            int severity = tier == HitFeedbackTier.KillOrDismember ? 2 : (tier == HitFeedbackTier.CriticalHead ? 1 : 0);
            Vector3 exitDir = -normal;
            EmitStochasticBloodSlot(slot, hitPoint, normal, exitDir, severity);
        }

        private void EmitStochasticBloodSlot(
            BloodBurstSlot slot,
            Vector3 originWorldPos,
            Vector3 surfaceNormal,
            Vector3 exitDirection,
            int severityTier,
            BloodBurstArchetype? forcedArchetype = null)
        {
            _bloodBurstSeed = BloodSplatterKinematicsDomain.MixSeed(_bloodBurstSeed, severityTier + 31);
            BloodBurstArchetype archetype = forcedArchetype
                ?? BloodSplatterKinematicsDomain.SelectArchetype(severityTier, _bloodBurstSeed, _lastBloodArchetype);
            _lastBloodArchetype = (int)archetype;

            int count = BloodSplatterKinematicsDomain.GenerateBurstParticles(
                archetype,
                new Float3(surfaceNormal.x, surfaceNormal.y, surfaceNormal.z),
                new Float3(exitDirection.x, exitDirection.y, exitDirection.z),
                severityTier,
                _bloodBurstSeed,
                _bloodSampleBuffer);

            if (slot.BloodPs != null)
            {
                slot.BloodPs.gameObject.SetActive(true);
                slot.BloodPs.Clear(false);
            }
            if (slot.BloodStreamPs != null)
            {
                slot.BloodStreamPs.gameObject.SetActive(true);
                slot.BloodStreamPs.Clear(false);
            }

            ParticleSystem.EmitParams emit = default;
            emit.applyShapeToPosition = false;

            for (int i = 0; i < count; i++)
            {
                BloodParticleEmissionSample s = _bloodSampleBuffer[i];
                emit.position = originWorldPos + new Vector3(s.PositionOffset.X, s.PositionOffset.Y, s.PositionOffset.Z);
                emit.velocity = new Vector3(s.Velocity.X, s.Velocity.Y, s.Velocity.Z);
                emit.startLifetime = s.LifetimeSec;
                emit.startSize = s.SizeMeters;
                emit.rotation = s.RotationRad * Mathf.Rad2Deg;
                emit.angularVelocity = s.AngularVelocityRad * Mathf.Rad2Deg;
                emit.startColor = CoopBloodAssetLibrary.EvaluateArterialColor(s.ColorTone01, s.Alpha);
                // Select exact cell inside 4x4 atlas texture sheet
                float normalizedTile = (s.AtlasTileIndex + 0.1f) / BloodSplatterKinematicsDomain.SplatterAtlasTileCount;

                if (s.Role == BloodParticleRole.StreakingDrop && slot.BloodStreamPs != null)
                {
                    emit.rotation = 0f;
                    emit.angularVelocity = 0f;
                    slot.BloodStreamPs.Emit(emit, 1);
                }
                else if (slot.BloodPs != null)
                {
                    var texAnim = slot.BloodPs.textureSheetAnimation;
                    texAnim.startFrame = new ParticleSystem.MinMaxCurve(normalizedTile);
                    slot.BloodPs.Emit(emit, 1);
                }
            }

            if (slot.BloodPs != null)
            {
                var texAnimReset = slot.BloodPs.textureSheetAnimation;
                texAnimReset.startFrame = new ParticleSystem.MinMaxCurve(0f, 15.99f / 16.0f);
                slot.BloodPs.Play(false);
            }
            if (slot.BloodStreamPs != null)
                slot.BloodStreamPs.Play(false);
        }

        private void SpawnReducedGoreDustBurst(Vector3 hitPoint, Vector3 normal)
        {
            BloodBurstSlot slot = _bloodBurstPool.AcquireNext(SimulatedTime, DustBurstDurationSeconds, out _);
            slot.IsCrimson = false;
            slot.Root.transform.SetPositionAndRotation(hitPoint, SafeLookRotation(normal));
            slot.Root.SetActive(true);

            if (slot.PrefabRoot != null)
                slot.PrefabRoot.SetActive(false);

            if (slot.BloodPs != null)
            {
                slot.BloodPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                slot.BloodPs.gameObject.SetActive(false);
            }
            if (slot.BloodStreamPs != null)
            {
                slot.BloodStreamPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                slot.BloodStreamPs.gameObject.SetActive(false);
            }

            if (slot.DustPs != null)
            {
                slot.DustPs.gameObject.SetActive(true);
                slot.DustPs.Clear(false);

                slot.Block.SetColor(BaseColorId, ReducedGoreDustColor);
                slot.Block.SetColor(ColorId, ReducedGoreDustColor);
                slot.DustRenderer.SetPropertyBlock(slot.Block);

                EmitRadialBurst(slot.DustPs, hitPoint, normal, 8, 1.8f, 0.32f, 0.11f, ReducedGoreDustColor);
                slot.DustPs.Play(false);
            }
        }

        private void SpawnBloodDecal(Vector3 hitPoint, Vector3 hitNormal, HitFeedbackTier tier = HitFeedbackTier.Body)
        {
            Vector3 decalPoint;
            Vector3 decalNormal;

            if (TryFindDecalSurface(hitPoint, hitNormal, out decalPoint, out decalNormal))
            {
                decalPoint += decalNormal * 0.008f;
            }
            else
            {
                decalPoint = new Vector3(hitPoint.x, 0.008f, hitPoint.z);
                decalNormal = Vector3.up;
            }

            float minSize = tier == HitFeedbackTier.KillOrDismember ? 0.20f : (tier == HitFeedbackTier.CriticalHead ? 0.24f : 0.20f);
            float maxSize = tier == HitFeedbackTier.KillOrDismember ? 0.32f : (tier == HitFeedbackTier.CriticalHead ? 0.36f : 0.30f);
            ProjectBloodDecalOnSurface(decalPoint, decalNormal, minSize, maxSize);
        }

        private void ProjectBloodDecalOnSurface(Vector3 decalPoint, Vector3 decalNormal, float minSize, float maxSize)
        {
            Vector3 tangent = Vector3.Cross(decalNormal, Mathf.Abs(decalNormal.y) > 0.9f ? Vector3.right : Vector3.up);
            if (tangent.sqrMagnitude < 0.0001f)
                tangent = Vector3.right;
            else
                tangent.Normalize();

            Quaternion baseRot = Quaternion.LookRotation(-decalNormal, tangent);
            float rollDeg = DeterministicBallisticsPrng.NextUnitFloat(ref _decalRollSeed) * 360f;
            Quaternion spin = Quaternion.AngleAxis(rollDeg, decalNormal);
            float size = Mathf.Lerp(minSize, maxSize, DeterministicBallisticsPrng.NextUnitFloat(ref _decalRollSeed));

            BloodDecalSlot slot = _bloodDecalPool.AcquireNext(SimulatedTime, EffectiveBloodDecalDurationSeconds, out _);
            slot.SpawnTime = SimulatedTime;
            slot.LastAlpha = 1.0f;
            slot.Transform.SetPositionAndRotation(decalPoint, spin * baseRot);
            slot.Transform.localScale = new Vector3(size, size, 1f);

            int tileIdx = BloodSplatterKinematicsDomain.SelectFloorDecalTile(_decalRollSeed, Mathf.Abs(decalNormal.y) < 0.65f);
            Vector4 tileST = CoopBloodAssetLibrary.ComputeTileST(tileIdx, 2, 2);
            slot.Block.SetVector(BaseMapStId, tileST);
            slot.Block.SetVector(MainTexStId, tileST);
            slot.Block.SetColor(BaseColorId, _activeDecalTint);
            slot.Block.SetColor(ColorId, _activeDecalTint);
            slot.Renderer.SetPropertyBlock(slot.Block);
            slot.Root.SetActive(true);
        }

        private bool TryFindDecalSurface(Vector3 hitPoint, Vector3 hitNormal, out Vector3 point, out Vector3 normal)
        {
            int downCount = Physics.RaycastNonAlloc(
                hitPoint + Vector3.up * 0.15f,
                Vector3.down,
                _decalProbes,
                3.5f,
                ProbeLayerMask,
                QueryTriggerInteraction.Ignore);

            if (TrySelectBestSurfaceHit(downCount, requireUpward: true, out RaycastHit bestDown))
            {
                point = bestDown.point;
                normal = bestDown.normal;
                return true;
            }

            Vector3 probeDir = hitNormal.sqrMagnitude > 0.0001f ? -hitNormal.normalized : Vector3.down;
            int wallCount = Physics.RaycastNonAlloc(
                hitPoint - probeDir * 0.15f,
                probeDir,
                _decalProbes,
                2.5f,
                ProbeLayerMask,
                QueryTriggerInteraction.Ignore);

            if (TrySelectBestSurfaceHit(wallCount, requireUpward: false, out RaycastHit bestWall))
            {
                point = bestWall.point;
                normal = bestWall.normal;
                return true;
            }

            point = default;
            normal = Vector3.up;
            return false;
        }

        private bool TrySelectBestSurfaceHit(int hitCount, bool requireUpward, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _decalProbes[i];
                if (!IsStaticWorldSurfaceCollider(candidate.collider, candidate.rigidbody))
                    continue;
                if (requireUpward && candidate.normal.y < 0.5f)
                    continue;

                if (candidate.distance < bestDist)
                {
                    bestDist = candidate.distance;
                    bestHit = candidate;
                    found = true;
                }
            }

            return found;
        }

        private void StepCasings(float dt)
        {
            if (_casingPool.ActiveCount == 0 || dt <= 0f)
                return;

            for (int i = 0; i < MaxCasings; i++)
            {
                if (!_casingPool.IsSlotActive(i))
                    continue;

                CasingSlot slot = _casingPool.GetItem(i);
                if (slot.Settled)
                    continue;

                slot.Velocity += Physics.gravity * dt;
                Vector3 nextPos = slot.Transform.position + slot.Velocity * dt;
                float floorY = slot.GroundY + 0.004f;

                if (slot.Velocity.y < 0f && nextPos.y <= floorY)
                {
                    nextPos.y = floorY;
                    slot.Transform.position = nextPos;

                    if (!slot.HasBounced)
                    {
                        slot.HasBounced = true;
                        slot.Velocity = new Vector3(
                            slot.Velocity.x * 0.42f,
                            Mathf.Abs(slot.Velocity.y) * 0.32f,
                            slot.Velocity.z * 0.42f);
                        slot.AngularVelocity *= 0.45f;
                        CasingFloorBounceCount++;

                        if (SimulatedTime - _lastCasingBounceAudioTime >= CasingBounceAudioCooldownSeconds)
                        {
                            _lastCasingBounceAudioTime = SimulatedTime;
                            CoopPriorityAudioDirector.Instance?.PlayCasingBounce(nextPos, SimulatedTime);
                        }
                    }
                    else
                    {
                        Vector3 normal = slot.GroundNormal.sqrMagnitude > 0.001f ? slot.GroundNormal : Vector3.up;
                        Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.x) > 0.9f ? Vector3.forward : Vector3.right).normalized;
                        slot.Transform.rotation = Quaternion.FromToRotation(slot.Transform.up, tangent) * slot.Transform.rotation;
                        slot.Velocity = Vector3.zero;
                        slot.AngularVelocity = Vector3.zero;
                        slot.Settled = true;
                    }
                    continue;
                }

                slot.Transform.position = nextPos;
                slot.Transform.Rotate(slot.AngularVelocity.x * dt, slot.AngularVelocity.y * dt, 0f);
            }
        }

        private bool TrySelectClosestCasingHit(int hitCount, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _casingHits[i];
                if (!IsStaticWorldSurfaceCollider(candidate.collider, candidate.rigidbody))
                    continue;

                if (candidate.distance < bestDist)
                {
                    bestDist = candidate.distance;
                    bestHit = candidate;
                    found = true;
                }
            }

            return found;
        }

        private static bool IsStaticWorldSurfaceCollider(Collider col, Rigidbody rb)
        {
            if (col == null || col.isTrigger || col is CharacterController || rb != null)
                return false;

            if (col.TryGetComponent<CoopZombieHitbox>(out _))
                return false;

            Transform parent = col.transform.parent;
            while (parent != null)
            {
                if (parent.TryGetComponent<CoopZombieHitbox>(out _) || parent.TryGetComponent<CoopZombieAgent>(out _))
                    return false;
                parent = parent.parent;
            }

            return true;
        }

        public static Quaternion SafeLookRotation(Vector3 forward)
        {
            if (forward.sqrMagnitude <= 0.000001f)
                return Quaternion.identity;

            Vector3 dir = forward.normalized;
            Vector3 up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.98f
                ? Vector3.forward
                : Vector3.up;
            return Quaternion.LookRotation(dir, up);
        }

        private void StepTracers(float dt)
        {
            if (_tracerPool.ActiveCount == 0 || dt <= 0f)
                return;

            for (int i = 0; i < MaxMuzzleTracers; i++)
            {
                if (!_tracerPool.IsSlotActive(i))
                    continue;

                MuzzleTracerSlot slot = _tracerPool.GetItem(i);
                if (slot.FlashQuad.activeSelf)
                {
                    slot.FlashRemaining -= dt;
                    if (slot.FlashRemaining <= 0f)
                        slot.FlashQuad.SetActive(false);
                }

                slot.TracerRemaining -= dt;
                float alpha = Mathf.Clamp01(slot.TracerRemaining / TracerDurationSeconds);
                Color faded = slot.Tint;
                faded.a *= alpha;
                slot.TracerBlock.SetColor(BaseColorId, faded);
                slot.TracerBlock.SetColor(ColorId, faded);
                slot.TracerLine.SetPropertyBlock(slot.TracerBlock);
            }
        }

        private void StepBloodDecals()
        {
            if (_bloodDecalPool.ActiveCount == 0)
                return;

            for (int i = 0; i < MaxBloodDecals; i++)
            {
                if (!_bloodDecalPool.IsSlotActive(i))
                    continue;

                BloodDecalSlot slot = _bloodDecalPool.GetItem(i);
                float remaining = _bloodDecalPool.GetExpiry(i) - SimulatedTime;
                float remRatio = Mathf.Clamp01(remaining / EffectiveBloodDecalDurationSeconds);
                float alpha = remRatio < 0.40f ? (remRatio / 0.40f) : 1.0f;

                if (Mathf.Approximately(slot.LastAlpha, alpha))
                    continue;

                slot.LastAlpha = alpha;
                Color c = _activeDecalTint;
                c.a *= alpha;
                slot.Block.SetColor(BaseColorId, c);
                slot.Block.SetColor(ColorId, c);
                slot.Renderer.SetPropertyBlock(slot.Block);
            }
        }

        private void StepExplosions(float dt)
        {
            if (_explosionPool == null || _explosionPool.ActiveCount == 0 || dt <= 0f)
                return;

            for (int i = 0; i < ExplosionPoolCapacity; i++)
            {
                if (!_explosionPool.IsSlotActive(i))
                    continue;

                ExplosionSlot slot = _explosionPool.GetItem(i);
                slot.Elapsed += dt;
                float t = Mathf.Clamp01(slot.Elapsed / ExplosionDurationSeconds);
                float easeOut = 1f - (1f - t) * (1f - t);

                float flashScale = slot.TargetRadiusMeters * Mathf.Lerp(0.30f, 0.95f, easeOut);
                slot.FlashTransform.localScale = new Vector3(flashScale, flashScale, flashScale);
                float flashAlpha = (1f - t) * (1f - t);
                Color flashColor = ExplosionFlashBaseColor;
                flashColor.a *= flashAlpha;
                slot.FlashBlock.SetColor(BaseColorId, flashColor);
                slot.FlashBlock.SetColor(ColorId, flashColor);
                slot.FlashRenderer.SetPropertyBlock(slot.FlashBlock);

                float ringRadius = slot.TargetRadiusMeters * Mathf.Lerp(0.15f, 1.0f, easeOut);
                slot.RingTransform.localScale = new Vector3(ringRadius, 1f, ringRadius);
                float ringAlpha = 1f - t;
                Color ringColor = ExplosionRingBaseColor;
                ringColor.a *= ringAlpha;
                slot.RingBlock.SetColor(BaseColorId, ringColor);
                slot.RingBlock.SetColor(ColorId, ringColor);
                slot.RingRenderer.SetPropertyBlock(slot.RingBlock);
            }
        }

        private void ClearCrimsonBloodOnly()
        {
            if (!IsInitialized)
                return;

            _bloodDecalPool.ClearAll(_onBloodDecalExpired);
            _severedLimbPool.ClearAll(_onSeveredLimbExpired);

            for (int i = 0; i < MaxBloodImpacts; i++)
            {
                if (!_bloodBurstPool.IsSlotActive(i))
                    continue;

                BloodBurstSlot slot = _bloodBurstPool.GetItem(i);
                if (slot.IsCrimson && _bloodBurstPool.DeactivateSlot(i))
                    _onBloodBurstExpired(slot);
            }
        }

        private void OnReducedGoreChanged(bool reducedEnabled)
        {
            if (reducedEnabled)
                ClearCrimsonBloodOnly();
        }

        private void OnSceneUnloaded(Scene scene)
        {
            ResetAllPools();
        }

        private void SubscribeEvents()
        {
            if (_isSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged += OnReducedGoreChanged;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            _isSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_isSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged -= OnReducedGoreChanged;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            _isSubscribed = false;
        }

        private void CacheExpirationCallbacks()
        {
            _onCasingExpired = slot =>
            {
                slot.Velocity = Vector3.zero;
                slot.AngularVelocity = Vector3.zero;
                slot.HasBounced = false;
                slot.Settled = false;
                if (slot.Root != null)
                    slot.Root.SetActive(false);
            };

            _onTracerExpired = slot =>
            {
                if (slot.FlashQuad != null)
                    slot.FlashQuad.SetActive(false);
                if (slot.TracerLine != null)
                    slot.TracerLine.enabled = false;
                if (slot.Root != null)
                    slot.Root.SetActive(false);
            };

            _onSparkExpired = slot =>
            {
                if (slot.Ps != null)
                    slot.Ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (slot.Root != null)
                    slot.Root.SetActive(false);
            };

            _onBloodBurstExpired = slot =>
            {
                slot.IsCrimson = false;
                if (slot.PrefabParticles != null)
                {
                    for (int i = 0; i < slot.PrefabParticles.Length; i++)
                    {
                        if (slot.PrefabParticles[i] != null)
                            slot.PrefabParticles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    }
                }
                if (slot.PrefabRoot != null)
                    slot.PrefabRoot.SetActive(false);
                if (slot.BloodPs != null)
                    slot.BloodPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (slot.BloodStreamPs != null)
                    slot.BloodStreamPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (slot.DustPs != null)
                    slot.DustPs.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (slot.Root != null)
                    slot.Root.SetActive(false);
            };

            _onBloodDecalExpired = slot =>
            {
                slot.LastAlpha = -1.0f;
                if (slot.Root != null)
                    slot.Root.SetActive(false);
            };

            _onSeveredLimbExpired = slot =>
            {
                if (slot.LimbRoot != null)
                    slot.LimbRoot.SetActive(false);
                slot.LimbRoot = null;
            };

            _onExplosionExpired = slot =>
            {
                slot.Elapsed = 0f;
                slot.TargetRadiusMeters = 0f;
                if (slot.Root != null)
                    slot.Root.SetActive(false);
            };
        }

        private void ApplyCatalogAssets(CoopPolygonThemeCatalog catalog)
        {
            _themeCatalog = catalog;
            _initializedCatalog = catalog;
            ResolveMaterials(catalog);

            GameObject nextBloodPrefab = catalog.BloodImpactVfxPrefab;
            bool bloodPrefabChanged = !ReferenceEquals(_currentBloodPrefab, nextBloodPrefab);
            if (bloodPrefabChanged)
            {
                _bloodBurstPool.ClearAll(_onBloodBurstExpired);
                _currentBloodPrefab = nextBloodPrefab;
            }

            for (int i = 0; i < MaxCasings; i++)
                _casingPool.GetItem(i).Renderer.sharedMaterial = _casingMat;

            for (int i = 0; i < MaxMuzzleTracers; i++)
            {
                MuzzleTracerSlot slot = _tracerPool.GetItem(i);
                slot.FlashRenderer.sharedMaterial = _muzzleMat;
                slot.TracerLine.sharedMaterial = _tracerMat;
            }

            for (int i = 0; i < MaxSparkBursts; i++)
                _sparkPool.GetItem(i).Renderer.sharedMaterial = _sparkMat;

            for (int i = 0; i < MaxBloodImpacts; i++)
            {
                BloodBurstSlot slot = _bloodBurstPool.GetItem(i);
                if (slot.BloodRenderer != null)
                    slot.BloodRenderer.sharedMaterial = _bloodParticleMat != null ? _bloodParticleMat : _sparkMat;
                if (slot.BloodStreamRenderer != null)
                    slot.BloodStreamRenderer.sharedMaterial = _bloodParticleMat != null ? _bloodParticleMat : _sparkMat;
                if (slot.DustRenderer != null)
                    slot.DustRenderer.sharedMaterial = _dustMat;

                if (bloodPrefabChanged)
                {
                    if (slot.PrefabRoot != null)
                    {
                        if (Application.isPlaying)
                            Destroy(slot.PrefabRoot);
                        else
                            DestroyImmediate(slot.PrefabRoot);
                        slot.PrefabRoot = null;
                        slot.PrefabParticles = null;
                        slot.PrefabRenderers = null;
                    }

                    if (nextBloodPrefab != null)
                        AttachBloodPrefabToSlot(slot, nextBloodPrefab);
                }
                else if (slot.PrefabRoot == null && nextBloodPrefab != null)
                {
                    AttachBloodPrefabToSlot(slot, nextBloodPrefab);
                }
            }

            for (int i = 0; i < MaxBloodDecals; i++)
                _bloodDecalPool.GetItem(i).Renderer.sharedMaterial = _decalMat;

            if (_explosionPool != null)
            {
                for (int i = 0; i < ExplosionPoolCapacity; i++)
                {
                    ExplosionSlot slot = _explosionPool.GetItem(i);
                    if (slot.FlashRenderer != null)
                        slot.FlashRenderer.sharedMaterial = _explosionFlashMat;
                    if (slot.RingRenderer != null)
                        slot.RingRenderer.sharedMaterial = _explosionRingMat;
                }
            }

            if (_muzzleSmokePuffRenderer != null)
                _muzzleSmokePuffRenderer.sharedMaterial = _muzzleSmokePuffMat;
            if (_muzzleSmokeWispRenderer != null)
                _muzzleSmokeWispRenderer.sharedMaterial = _muzzleSmokeWispMat;
        }

        private void ResolveMaterials(CoopPolygonThemeCatalog catalog)
        {
            _casingMat = catalog != null && catalog.CasingBrassMaterial != null
                ? catalog.CasingBrassMaterial
                : GetOrCreateOwnedLitMaterial(ref _ownedCasingMat, catalog, new Color(0.84f, 0.66f, 0.24f, 1f), 0.55f);

            _tracerMat = catalog != null && catalog.TracerMaterial != null
                ? catalog.TracerMaterial
                : GetOrCreateOwnedUnlitMaterial(ref _ownedTracerMat, catalog, Color.white);

            _muzzleMat = catalog != null && catalog.MuzzleFlashMaterial != null
                ? catalog.MuzzleFlashMaterial
                : GetOrCreateOwnedUnlitMaterial(ref _ownedMuzzleMat, catalog, new Color(1f, 0.85f, 0.45f, 0.92f));

            _muzzleSmokePuffMat = ResolveMuzzleSmokeMaterial(
                _muzzleSmokePuffMaterial,
                catalog != null ? catalog.MuzzleSmokePuffMaterial : null,
                MuzzleSmokePuffMaterialAssetPath,
                MuzzleSmokePuffTextureAssetPath,
                ref _ownedMuzzleSmokePuffMat);

            _muzzleSmokeWispMat = ResolveMuzzleSmokeMaterial(
                _muzzleSmokeWispMaterial,
                catalog != null ? catalog.MuzzleSmokeWispMaterial : null,
                MuzzleSmokeWispMaterialAssetPath,
                MuzzleSmokeWispTextureAssetPath,
                ref _ownedMuzzleSmokeWispMat);

            _sparkMat = catalog != null && catalog.SparkMaterial != null
                ? catalog.SparkMaterial
                : GetOrCreateOwnedUnlitMaterial(ref _ownedSparkMat, catalog, new Color(1f, 0.78f, 0.35f, 1f));

            _bloodParticleMat = GetOrCreateOwnedBloodParticleMaterial(ref _ownedBloodParticleMat, ref _ownedBloodParticleTex);

            _dustMat = catalog != null && catalog.ReducedGoreDustMaterial != null
                ? catalog.ReducedGoreDustMaterial
                : GetOrCreateOwnedUnlitMaterial(ref _ownedDustMat, catalog, ReducedGoreDustColor);

            _decalMat = catalog != null && catalog.BloodDecalMaterial != null
                ? catalog.BloodDecalMaterial
                : GetOrCreateOwnedBloodDecalMaterial(ref _ownedDecalMat);
            _activeDecalTint = BloodDecalBaseColor;

            _explosionFlashMat = GetOrCreateOwnedTransparentUnlitMaterial(ref _ownedExplosionFlashMat, ExplosionFlashBaseColor);
            _explosionRingMat = GetOrCreateOwnedTransparentUnlitMaterial(ref _ownedExplosionRingMat, ExplosionRingBaseColor);
        }

        private Material GetOrCreateOwnedLitMaterial(
            ref Material ownedSlot,
            CoopPolygonThemeCatalog catalog,
            Color baseColor,
            float smoothness)
        {
            if (ownedSlot != null)
                return ownedSlot;

            if (catalog != null)
            {
                ownedSlot = catalog.CreateRuntimeLitMaterial(baseColor, smoothness);
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null);
                ownedSlot = new Material(shader);
                ownedSlot.SetColor(BaseColorId, baseColor);
            }

            return ownedSlot;
        }

        private Material ResolveMuzzleSmokeMaterial(
            Material serializedField,
            Material catalogMaterial,
            string matAssetPath,
            string texAssetPath,
            ref Material ownedFallbackSlot)
        {
            if (serializedField != null)
                return serializedField;
            if (catalogMaterial != null)
                return catalogMaterial;

#if UNITY_EDITOR
            Material editorAssetMat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
            if (editorAssetMat != null)
                return editorAssetMat;
#endif

            return GetOrCreateOwnedMuzzleSmokeFallbackMaterial(ref ownedFallbackSlot, texAssetPath);
        }

        private static Material GetOrCreateOwnedMuzzleSmokeFallbackMaterial(ref Material ownedSlot, string texAssetPath)
        {
            if (ownedSlot != null)
                return ownedSlot;

            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null);

            ownedSlot = new Material(shader);
            Texture2D flipbookTex = null;
#if UNITY_EDITOR
            flipbookTex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(texAssetPath);
#endif
            ConfigureFlipbookSmokeMaterial(ownedSlot, flipbookTex);
            return ownedSlot;
        }

        private static void ConfigureFlipbookSmokeMaterial(Material mat, Texture2D flipbookTex)
        {
            if (mat == null)
                return;

            mat.mainTexture = flipbookTex;
            if (mat.HasProperty(BaseMapId))
                mat.SetTexture(BaseMapId, flipbookTex);
            if (mat.HasProperty(BaseColorId))
                mat.SetColor(BaseColorId, Color.white);
            if (mat.HasProperty(ColorId))
                mat.SetColor(ColorId, Color.white);
            if (mat.HasProperty("_BaseColorAddSubDiff"))
                mat.SetVector("_BaseColorAddSubDiff", Vector4.zero);
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
            if (mat.HasProperty("_BlendOp"))
                mat.SetFloat("_BlendOp", (float)BlendOp.Add);
            if (mat.HasProperty("_ColorMode"))
                mat.SetFloat("_ColorMode", 0.0f);
            if (mat.HasProperty("_SrcBlend"))
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend"))
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha"))
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha"))
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0.0f);
            if (mat.HasProperty("_Cull"))
                mat.SetFloat("_Cull", (float)CullMode.Off);
            if (mat.HasProperty("_AlphaClip"))
                mat.SetFloat("_AlphaClip", 0.0f);
            if (mat.HasProperty("_FlipbookBlending"))
                mat.SetFloat("_FlipbookBlending", 1.0f);
            if (mat.HasProperty("_FlipbookMode"))
                mat.SetFloat("_FlipbookMode", 1.0f);

            const float nearFade = 0.02f;
            const float farFade = 0.15f;
            if (mat.HasProperty("_SoftParticlesEnabled"))
                mat.SetFloat("_SoftParticlesEnabled", 1.0f);
            if (mat.HasProperty("_SoftParticlesNearFadeDistance"))
                mat.SetFloat("_SoftParticlesNearFadeDistance", nearFade);
            if (mat.HasProperty("_SoftParticlesFarFadeDistance"))
                mat.SetFloat("_SoftParticlesFarFadeDistance", farFade);
            if (mat.HasProperty("_SoftParticleFadeParams"))
                mat.SetVector("_SoftParticleFadeParams", new Vector4(nearFade, 1.0f / (farFade - nearFade), 0f, 0f));

            mat.DisableKeyword("_FLIPBOOKBLENDING_OFF");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.DisableKeyword("_ALPHAMODULATE_ON");
            mat.DisableKeyword("_COLOROVERLAY_ON");
            mat.DisableKeyword("_COLORCOLOR_ON");
            mat.DisableKeyword("_COLORADDSUBDIFF_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.EnableKeyword("_FLIPBOOKBLENDING_ON");
            mat.EnableKeyword("_SOFTPARTICLES_ON");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        private Material GetOrCreateOwnedTransparentUnlitMaterial(ref Material ownedSlot, Color baseColor, bool alphaBlend = false)
        {
            if (ownedSlot != null)
                return ownedSlot;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null);

            ownedSlot = new Material(shader);
            ownedSlot.SetColor(BaseColorId, baseColor);
            if (ownedSlot.HasProperty("_Surface"))
                ownedSlot.SetFloat("_Surface", 1.0f);
            if (ownedSlot.HasProperty("_Blend"))
                ownedSlot.SetFloat("_Blend", alphaBlend ? 0.0f : 2.0f);
            if (ownedSlot.HasProperty("_SrcBlend"))
                ownedSlot.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (ownedSlot.HasProperty("_DstBlend"))
                ownedSlot.SetFloat("_DstBlend", (float)(alphaBlend ? BlendMode.OneMinusSrcAlpha : BlendMode.One));
            if (ownedSlot.HasProperty("_ZWrite"))
                ownedSlot.SetFloat("_ZWrite", 0.0f);
            if (ownedSlot.HasProperty("_Cull"))
                ownedSlot.SetFloat("_Cull", (float)CullMode.Off);

            ownedSlot.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ownedSlot.SetOverrideTag("RenderType", "Transparent");
            ownedSlot.renderQueue = (int)RenderQueue.Transparent;
            return ownedSlot;
        }

        private static Material GetOrCreateOwnedBloodParticleMaterial(ref Material ownedMat, ref Texture2D ownedTex)
        {
            if (ownedMat != null)
                return ownedMat;

            Texture2D atlasTex = CoopBloodAssetLibrary.GetSplatterAtlas4x4();
            if (atlasTex == null)
            {
                if (ownedTex == null)
                    ownedTex = CoopBloodAssetLibrary.BuildFallbackSplatterAtlas();
                atlasTex = ownedTex;
            }

            ownedMat = CoopBloodAssetLibrary.CreateLitBloodParticleMaterial(
                "Visceral_LitBloodParticleMat",
                atlasTex,
                smoothness: 0.88f,
                ambientFloor: 0.20f);
            return ownedMat;
        }

        private static Material GetOrCreateOwnedBloodDecalMaterial(ref Material ownedSlot)
        {
            if (ownedSlot != null)
                return ownedSlot;

            Texture2D decalAtlas = CoopBloodAssetLibrary.GetFloorDecalAtlas2x2();
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null);

            ownedSlot = new Material(shader)
            {
                name = "Visceral_FloorBloodQuadDecalMat",
                hideFlags = HideFlags.HideAndDontSave
            };
            if (decalAtlas != null)
            {
                ownedSlot.mainTexture = decalAtlas;
                if (ownedSlot.HasProperty(BaseMapId))
                    ownedSlot.SetTexture(BaseMapId, decalAtlas);
            }
            if (ownedSlot.HasProperty(BaseColorId))
                ownedSlot.SetColor(BaseColorId, BloodDecalBaseColor);
            if (ownedSlot.HasProperty("_Metallic"))
                ownedSlot.SetFloat("_Metallic", 0.0f);
            if (ownedSlot.HasProperty("_Smoothness"))
                ownedSlot.SetFloat("_Smoothness", 0.86f);
            if (ownedSlot.HasProperty("_SpecularHighlights"))
                ownedSlot.SetFloat("_SpecularHighlights", 1.0f);
            if (ownedSlot.HasProperty("_EnvironmentReflections"))
                ownedSlot.SetFloat("_EnvironmentReflections", 1.0f);
            ownedSlot.DisableKeyword("_SPECULARHIGHLIGHTS_OFF");
            ownedSlot.DisableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            CoopBloodAssetLibrary.ConfigureTransparentRenderState(ownedSlot);
            return ownedSlot;
        }

        private Material GetOrCreateOwnedUnlitMaterial(
            ref Material ownedSlot,
            CoopPolygonThemeCatalog catalog,
            Color baseColor)
        {
            if (ownedSlot != null)
                return ownedSlot;

            if (catalog != null)
            {
                ownedSlot = catalog.CreateRuntimeUnlitMaterial(baseColor);
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Universal Render Pipeline/Lit")
                    ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null);
                ownedSlot = new Material(shader);
                ownedSlot.SetColor(BaseColorId, baseColor);
            }

            return ownedSlot;
        }

        private Transform CreateContainer(string containerName)
        {
            var go = new GameObject(containerName);
            go.layer = VfxLayer;
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        private void CreateMuzzleSmokeEmitters()
        {
            _puffEmitParams = default;
            _puffEmitParams.applyShapeToPosition = false;
            _wispEmitParams = default;
            _wispEmitParams.applyShapeToPosition = false;

            var flipbookStreams = new List<ParticleSystemVertexStream>(6)
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Normal,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
            };

            CreateMuzzleSmokePuffEmitter(flipbookStreams);
            CreateMuzzleSmokeWispEmitter(flipbookStreams);
        }

        private void CreateMuzzleSmokePuffEmitter(List<ParticleSystemVertexStream> flipbookStreams)
        {
            var go = new GameObject("MuzzleSmokePuffEmitter");
            go.layer = VfxLayer;
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = MaxMuzzleSmokePuffParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.25f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.gravityModifier = -0.02f;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = false;

            var limitVelocity = ps.limitVelocityOverLifetime;
            limitVelocity.enabled = true;
            limitVelocity.limit = 0.15f;
            limitVelocity.dampen = 0.22f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.055f, 0f, 0.22f),
                new Keyframe(0.45f, 0.125f, 0.10f, 0.10f),
                new Keyframe(1f, 0.155f, 0.02f, 0f)));

            var textureSheet = ps.textureSheetAnimation;
            textureSheet.enabled = true;
            textureSheet.mode = ParticleSystemAnimationMode.Grid;
            textureSheet.numTilesX = MuzzleSmokePuffTilesX;
            textureSheet.numTilesY = MuzzleSmokePuffTilesY;
            textureSheet.animation = ParticleSystemAnimationType.WholeSheet;
            textureSheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            textureSheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            textureSheet.cycleCount = 1;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(MuzzleSmokeFlashGlowColor, 0f),
                    new GradientColorKey(MuzzleSmokeNeutralGreyColor, 0.15f),
                    new GradientColorKey(MuzzleSmokeNeutralGreyColor, 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.10f),
                    new GradientAlphaKey(0.45f, 0.55f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _muzzleSmokePuffMat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.pivot = new Vector3(0f, 0.30f, 0f);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetActiveVertexStreams(flipbookStreams);

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _muzzleSmokePuffPs = ps;
            _muzzleSmokePuffRenderer = renderer;
        }

        private void CreateMuzzleSmokeWispEmitter(List<ParticleSystemVertexStream> flipbookStreams)
        {
            var go = new GameObject("MuzzleSmokeWispEmitter");
            go.layer = VfxLayer;
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = MaxMuzzleSmokeWispParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 0.82f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.gravityModifier = -0.02f;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = false;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.065f, 0f, 0.18f),
                new Keyframe(1f, 0.185f, 0.06f, 0f)));

            var textureSheet = ps.textureSheetAnimation;
            textureSheet.enabled = true;
            textureSheet.mode = ParticleSystemAnimationMode.Grid;
            textureSheet.numTilesX = MuzzleSmokeWispTilesX;
            textureSheet.numTilesY = MuzzleSmokeWispTilesY;
            textureSheet.animation = ParticleSystemAnimationType.WholeSheet;
            textureSheet.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            textureSheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
            textureSheet.cycleCount = 1;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(MuzzleSmokeNeutralGreyColor, 0f),
                    new GradientColorKey(MuzzleSmokeNeutralGreyColor, 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.90f, 0.12f),
                    new GradientAlphaKey(0.55f, 0.55f),
                    new GradientAlphaKey(0f, 1f),
                });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(grad);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.075f;
            noise.frequency = 1.6f;
            noise.scrollSpeed = 0.4f;
            noise.octaveCount = 2;
            noise.quality = ParticleSystemNoiseQuality.Medium;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _muzzleSmokeWispMat;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.pivot = new Vector3(0f, 0.35f, 0f);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.SetActiveVertexStreams(flipbookStreams);

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            _muzzleSmokeWispPs = ps;
            _muzzleSmokeWispRenderer = renderer;
        }

        private CasingSlot CreateCasingSlot(Transform parent, int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = $"Casing_{index}";
            go.layer = VfxLayer;
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(0.008f, 0.011f, 0.008f);
            StripCollider(go);

            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = _casingMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            go.SetActive(false);
            return new CasingSlot
            {
                Root = go,
                Transform = go.transform,
                Renderer = r,
                Block = new MaterialPropertyBlock(),
            };
        }

        private MuzzleTracerSlot CreateMuzzleTracerSlot(Transform parent, int index)
        {
            var root = new GameObject($"MuzzleTracer_{index}");
            root.layer = VfxLayer;
            root.transform.SetParent(parent, false);

            var flashQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flashQuad.name = "Flash";
            flashQuad.layer = VfxLayer;
            flashQuad.transform.SetParent(root.transform, false);
            flashQuad.transform.localScale = new Vector3(0.14f, 0.14f, 1f);
            StripCollider(flashQuad);

            var flashRenderer = flashQuad.GetComponent<MeshRenderer>();
            flashRenderer.sharedMaterial = _muzzleMat;
            flashRenderer.shadowCastingMode = ShadowCastingMode.Off;
            flashRenderer.receiveShadows = false;
            flashQuad.SetActive(false);

            var line = root.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = 0.022f;
            line.endWidth = 0.008f;
            line.sharedMaterial = _tracerMat;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;

            root.SetActive(false);
            return new MuzzleTracerSlot
            {
                Root = root,
                FlashQuad = flashQuad,
                FlashTransform = flashQuad.transform,
                FlashRenderer = flashRenderer,
                FlashBlock = new MaterialPropertyBlock(),
                TracerLine = line,
                TracerBlock = new MaterialPropertyBlock(),
            };
        }

        private SparkBurstSlot CreateSparkBurstSlot(Transform parent, int index)
        {
            var root = new GameObject($"SparkBurst_{index}");
            root.layer = VfxLayer;
            root.transform.SetParent(parent, false);

            var ps = ConfigureBurstParticleSystem(root, _sparkMat, 0.28f, 0.045f, 0.8f);
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            root.SetActive(false);

            return new SparkBurstSlot
            {
                Root = root,
                Ps = ps,
                Renderer = renderer,
                Block = new MaterialPropertyBlock(),
            };
        }

        private BloodBurstSlot CreateBloodBurstSlot(Transform parent, GameObject bloodPrefab, int index)
        {
            var root = new GameObject($"BloodBurst_{index}");
            root.layer = VfxLayer;
            root.transform.SetParent(parent, false);

            Material activeBloodMat = _bloodParticleMat != null ? _bloodParticleMat : _sparkMat;

            var bloodGo = new GameObject("BloodParticles");
            bloodGo.layer = VfxLayer;
            bloodGo.transform.SetParent(root.transform, false);
            ParticleSystem bloodPs = ConfigureBurstParticleSystem(bloodGo, activeBloodMat, 1.65f, 0.14f, 1.45f, maxParticles: 128);
            CoopBloodAssetLibrary.ConfigureTextureSheet4x4(bloodPs);
            CoopBloodAssetLibrary.ApplyOrganicSizeOverLifetime(bloodPs, 0.78f);
            CoopBloodAssetLibrary.ApplyAirDrag(bloodPs, 2.2f, 0.18f);
            AttachPhysicsBloodRelay(bloodGo, bloodPs, volumeAreaPerHitM2: 0.018f, dropletSizeScale: 0.80f, minImpactIntervalSec: 0.008f);
            var bloodRenderer = bloodPs.GetComponent<ParticleSystemRenderer>();
            if (bloodRenderer != null)
            {
                bloodRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            }
            bloodGo.SetActive(false);

            var streamGo = new GameObject("BloodStreamDroplets");
            streamGo.layer = VfxLayer;
            streamGo.transform.SetParent(root.transform, false);
            ParticleSystem streamPs = ConfigureBurstParticleSystem(streamGo, activeBloodMat, 1.95f, 0.06f, 1.65f, maxParticles: 128);
            CoopBloodAssetLibrary.ConfigureTextureSheet4x4(streamPs);
            CoopBloodAssetLibrary.ApplyOrganicSizeOverLifetime(streamPs, 0.72f);
            AttachPhysicsBloodRelay(streamGo, streamPs, volumeAreaPerHitM2: 0.022f, dropletSizeScale: 0.88f, minImpactIntervalSec: 0.008f);
            var streamRenderer = streamPs.GetComponent<ParticleSystemRenderer>();
            if (streamRenderer != null)
            {
                streamRenderer.renderMode = ParticleSystemRenderMode.Stretch;
                streamRenderer.velocityScale = 0.045f;
                streamRenderer.lengthScale = 2.05f;
            }
            streamGo.SetActive(false);

            var dustGo = new GameObject("ReducedGoreDustParticles");
            dustGo.layer = VfxLayer;
            dustGo.transform.SetParent(root.transform, false);
            ParticleSystem dustPs = ConfigureBurstParticleSystem(dustGo, _dustMat, 0.35f, 0.11f, 0.15f);
            var dustRenderer = dustPs.GetComponent<ParticleSystemRenderer>();
            dustGo.SetActive(false);

            var slot = new BloodBurstSlot
            {
                Root = root,
                BloodPs = bloodPs,
                BloodRenderer = bloodRenderer,
                BloodStreamPs = streamPs,
                BloodStreamRenderer = streamRenderer,
                DustPs = dustPs,
                DustRenderer = dustRenderer,
                Block = new MaterialPropertyBlock(),
            };

            if (bloodPrefab != null)
                AttachBloodPrefabToSlot(slot, bloodPrefab);

            root.SetActive(false);
            return slot;
        }

        private static void AttachPhysicsBloodRelay(
            GameObject hostGo,
            ParticleSystem ps,
            float volumeAreaPerHitM2,
            float dropletSizeScale,
            float minImpactIntervalSec)
        {
            if (hostGo == null || ps == null)
                return;

            int collisionMask = ProbeLayerMask & ~((1 << 2) | (1 << 8) | (1 << 9) | (1 << 29) | (1 << 30) | (1 << 31));
            var relay = hostGo.GetComponent<CoopPhysicsBloodCollisionRelay>();
            if (relay == null)
                relay = hostGo.AddComponent<CoopPhysicsBloodCollisionRelay>();
            relay.Configure(
                ps,
                collisionMask,
                volumeAreaPerHitM2,
                dropletSizeScale,
                minImpactIntervalSec,
                preferAnimatedWallDrip: true,
                bounce: 0.015f,
                dampen: 0.94f,
                lifetimeLoss: 0.84f);
        }

        private void AttachBloodPrefabToSlot(BloodBurstSlot slot, GameObject bloodPrefab)
        {
            GameObject instance = Instantiate(bloodPrefab, slot.Root.transform, false);
            instance.name = "BloodPrefabBurst";
            SetLayerRecursive(instance.transform, VfxLayer);

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer rend = renderers[i];
                if (rend == null)
                    continue;

                rend.shadowCastingMode = ShadowCastingMode.Off;
                rend.receiveShadows = false;

                Material sharedMat = rend.sharedMaterial;
                string shaderName = sharedMat != null && sharedMat.shader != null ? sharedMat.shader.name : string.Empty;
                if (sharedMat == null || shaderName.StartsWith("Vefects/", StringComparison.OrdinalIgnoreCase))
                    rend.enabled = false;
            }

            ParticleSystem[] systems = instance.GetComponentsInChildren<ParticleSystem>(true);
            for (int i = 0; i < systems.Length; i++)
            {
                ParticleSystem ps = systems[i];
                if (ps == null)
                    continue;
                var main = ps.main;
                main.playOnAwake = false;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                Renderer psRend = ps.GetComponent<Renderer>();
                if (psRend != null && !psRend.enabled)
                {
                    var emission = ps.emission;
                    emission.enabled = false;
                    continue;
                }

                AttachPhysicsBloodRelay(ps.gameObject, ps, volumeAreaPerHitM2: 0.036f, dropletSizeScale: 0.78f, minImpactIntervalSec: 0.040f);
            }

            instance.SetActive(false);
            slot.PrefabRoot = instance;
            slot.PrefabRenderers = renderers;
            slot.PrefabParticles = systems;
        }

        private BloodDecalSlot CreateBloodDecalSlot(Transform parent, int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = $"BloodDecal_{index}";
            go.layer = VfxLayer;
            go.transform.SetParent(parent, false);
            StripCollider(go);

            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = _decalMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = false;

            go.SetActive(false);
            return new BloodDecalSlot
            {
                Root = go,
                Transform = go.transform,
                Renderer = r,
                Block = new MaterialPropertyBlock(),
                LastAlpha = -1.0f,
            };
        }

        private ExplosionSlot CreateExplosionSlot(Transform parent, int index)
        {
            var root = new GameObject($"ExplosionBurst_{index}");
            root.layer = VfxLayer;
            root.transform.SetParent(parent, false);

            var flashGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flashGo.name = "FlashSphere";
            flashGo.layer = VfxLayer;
            flashGo.transform.SetParent(root.transform, false);
            StripCollider(flashGo);
            var flashRend = flashGo.GetComponent<MeshRenderer>();
            flashRend.sharedMaterial = _explosionFlashMat;
            flashRend.shadowCastingMode = ShadowCastingMode.Off;
            flashRend.receiveShadows = false;

            var ringGo = new GameObject("ShockwaveRing");
            ringGo.layer = VfxLayer;
            ringGo.transform.SetParent(root.transform, false);
            ringGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            var ringFilter = ringGo.AddComponent<MeshFilter>();
            ringFilter.sharedMesh = _shockwaveRingMesh;
            var ringRend = ringGo.AddComponent<MeshRenderer>();
            ringRend.sharedMaterial = _explosionRingMat;
            ringRend.shadowCastingMode = ShadowCastingMode.Off;
            ringRend.receiveShadows = false;

            root.SetActive(false);
            return new ExplosionSlot
            {
                Root = root,
                FlashTransform = flashGo.transform,
                FlashRenderer = flashRend,
                FlashBlock = new MaterialPropertyBlock(),
                RingTransform = ringGo.transform,
                RingRenderer = ringRend,
                RingBlock = new MaterialPropertyBlock(),
            };
        }

        private static Mesh CreateShockwaveRingMesh()
        {
            const int segments = 24;
            const float innerRadius = 0.72f;
            const float outerRadius = 1.0f;

            var vertices = new Vector3[segments * 2];
            var uvs = new Vector2[segments * 2];
            var triangles = new int[segments * 6];

            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int v = i * 2;
                vertices[v] = new Vector3(cos * innerRadius, 0f, sin * innerRadius);
                vertices[v + 1] = new Vector3(cos * outerRadius, 0f, sin * outerRadius);
                uvs[v] = new Vector2(i / (float)segments, 0f);
                uvs[v + 1] = new Vector2(i / (float)segments, 1f);

                int nextV = ((i + 1) % segments) * 2;
                int t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 1;
                triangles[t + 2] = nextV + 1;
                triangles[t + 3] = v;
                triangles[t + 4] = nextV + 1;
                triangles[t + 5] = nextV;
            }

            var mesh = new Mesh
            {
                name = "CoopVfxShockwaveRing"
            };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static ParticleSystem ConfigureBurstParticleSystem(
            GameObject go,
            Material material,
            float startLifetime,
            float startSize,
            float gravityModifier,
            int maxParticles = 64)
        {
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = startLifetime;
            main.startSpeed = 0f;
            main.startSize = startSize;
            main.gravityModifier = gravityModifier;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = false;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static void EmitRadialBurst(
            ParticleSystem ps,
            Vector3 origin,
            Vector3 normal,
            int count,
            float baseSpeed,
            float lifetime,
            float size,
            Color color)
        {
            Vector3 tangentA = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.9f ? Vector3.right : Vector3.up);
            if (tangentA.sqrMagnitude < 0.0001f)
                tangentA = Vector3.right;
            else
                tangentA.Normalize();
            Vector3 tangentB = Vector3.Cross(normal, tangentA);

            ParticleSystem.EmitParams emit = default;
            emit.position = origin + normal * 0.02f;
            emit.applyShapeToPosition = false;
            emit.startLifetime = lifetime;
            emit.startSize = size;
            emit.startColor = color;

            for (int i = 0; i < count; i++)
            {
                float angle = (i / (float)count) * Mathf.PI * 2f;
                Vector3 velDir = (normal * 0.7f + (tangentA * Mathf.Cos(angle) + tangentB * Mathf.Sin(angle)) * 0.65f).normalized;
                emit.velocity = velDir * (baseSpeed + (i % 3) * 0.55f);
                ps.Emit(emit, 1);
            }
        }

        private static Color ResolveTracerColor(WeaponId weaponId, OverclockTier overclockTier)
        {
            if (string.Equals(weaponId.Value, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase))
                return ArcElectricCyanColor;

            switch (overclockTier)
            {
                case OverclockTier.Tier1: return Tier1MagentaColor;
                case OverclockTier.Tier2: return Tier2BrightMagentaColor;
                case OverclockTier.Tier3: return Tier3OverdriveColor;
                default: return BrassTracerColor;
            }
        }

        private static void StripCollider(GameObject go)
        {
            var col = go.GetComponent<Collider>();
            if (col == null)
                return;

            col.enabled = false;
            if (Application.isPlaying)
                Destroy(col);
            else
                DestroyImmediate(col);
        }

        private static void SetLayerRecursive(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
                SetLayerRecursive(root.GetChild(i), layer);
        }

        private static void ReleaseOwnedMaterial(ref Material mat)
        {
            if (mat == null)
                return;

            if (Application.isPlaying)
                Destroy(mat);
            else
                DestroyImmediate(mat);
            mat = null;
        }
    }
}
