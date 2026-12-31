using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-03 WP-03 + Visceral Blood Persistence: Pre-warmed 24-slot FIFO ring-buffer of URP DecalProjectors
    /// with glossy crimson wet-blood material + 36-slot pre-warmed ground drip/splatter sub-pool.
    /// Holds blood pools &amp; drip splatters on floors/walls over configurable durations and fades smoothly
    /// with 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopExpandingBloodDecalPool : MonoBehaviour
    {
        public const int DecalPoolCapacity = 24;
        public const int DripDecalPoolCapacity = 96;
        public const int WallDripDecalPoolCapacity = 24;
        public const int BleedTrailDecalPoolCapacity = 36;
        public const int PendingImpactQueueCapacity = 64;
        public const float WallDecalMaxDistanceMeters = 5.5f;
        public const float FloorDecalMaxDistanceMeters = 4.0f;
        private const float DecalProjectionDepthMeters = 0.45f;
        private const float CorpseProjectionDepthMeters = 0.65f;
        private const float DefaultBaseFadeFactor = 0.98f;
        private const float DecalStartAngleFadeDeg = 35.0f;
        private const float DecalEndAngleFadeDeg = 65.0f;
        private const float MaterialFloatWriteEpsilon = 0.008f;

        private static readonly int DryProgressId = Shader.PropertyToID("_DryProgress");
        private static readonly int DripProgressId = Shader.PropertyToID("_DripProgress");
        private static readonly int EnableWallDripId = Shader.PropertyToID("_EnableWallDrip");
        private static readonly int AtlasGridSizeId = Shader.PropertyToID("_AtlasGridSize");
        private static readonly int DripMaxReachId = Shader.PropertyToID("_DripMaxReach");
        private static readonly int VelocitySkewId = Shader.PropertyToID("_VelocitySkew");
        private static readonly int OrganicSeedOffsetId = Shader.PropertyToID("_OrganicSeedOffset");

        private struct DecalSlot
        {
            public GameObject Go;
            public Transform Tr;
            public DecalProjector Projector;
            public Material SlotMaterial;
            public bool Active;
            public bool IsExpanding;
            public bool IsAccumulating;
            public bool IsFloorPool;
            public float AgeSec;
            public float HoldDurationSec;
            public float FadeDurationSec;
            public float BaseFadeFactor;
            public float ExpandElapsedSec;
            public float ExpandDurationSec;
            public float MinRadiusM;
            public float MaxRadiusM;
            public float CurrentRadiusM;
            public float ProjectionDepthM;
            public float WetHoldSec;
            public float DryDurationSec;
            public float CurrentDryProgress;
            public float LastAppliedDry;
            public float OvalAspectY;
            public int TileIndex;
            public bool MirrorHorizontal;
            public float OrganicSeedOffset;
        }

        private struct WallDripSlot
        {
            public GameObject Go;
            public Transform Tr;
            public DecalProjector Projector;
            public Material SlotMaterial;
            public bool Active;
            public float AgeSec;
            public float HoldDurationSec;
            public float FadeDurationSec;
            public float BaseFadeFactor;
            public float DripDurationSec;
            public float WetHoldSec;
            public float DryDurationSec;
            public float CurrentDripProgress;
            public float LastAppliedDrip;
            public float CurrentDryProgress;
            public float LastAppliedDry;
            public bool HasFloorBelow;
            public bool WallBasePuddleSpawned;
            public Vector3 FloorPuddlePos;
            public Vector3 FloorPuddleNormal;
            public float HeightAboveFloorM;
            public int TileIndex;
            public bool MirrorHorizontal;
            public float DripMaxReach01;
            public float VelocitySkew;
            public float OrganicSeedOffset;
        }

        private struct PendingBallisticImpact
        {
            public bool Active;
            public float RemainingDelaySec;
            public Vector3 HitPos;
            public Vector3 HitNormal;
            public Vector3 ImpactVelocityDir;
            public Vector3 ImpactVelocity;
            public BloodSurfaceKind SurfaceKind;
            public float BaseSizeM;
            public float Severity01;
            public float DistanceFromWoundM;
            public bool IsCastOffArc;
            public bool IsShotgunOrExplosive;
            public float HoldDurationSec;
            public float FadeDurationSec;
        }

        public static CoopExpandingBloodDecalPool Instance { get; private set; }

        private readonly DecalSlot[] _decals = new DecalSlot[DecalPoolCapacity];
        private readonly DecalSlot[] _dripDecals = new DecalSlot[DripDecalPoolCapacity];
        private readonly WallDripSlot[] _wallDrips = new WallDripSlot[WallDripDecalPoolCapacity];
        private readonly DecalSlot[] _bleedTrails = new DecalSlot[BleedTrailDecalPoolCapacity];
        private readonly PendingBallisticImpact[] _pendingImpacts = new PendingBallisticImpact[PendingImpactQueueCapacity];
        private readonly RaycastHit[] _rayHits = new RaycastHit[4];

        [SerializeField] private LightingQualityPreset _qualityPreset = LightingQualityPreset.High;
        private BloodQualityBudgetSpec _activeBudget = BloodQualityBudgetDomain.GetBudget(LightingQualityPreset.High);

        private Transform _poolRoot;
        private Material _decalMaterial;
        private Material _dripDecalMaterial;
        private Texture2D _decalTex;
        private Texture2D _dripDecalTex;
        private bool _prewarmed;
        private bool _hasWetDripShaderProps;
        private bool _hasForensicShaderProps;
        private int _nextSlotIndex;
        private int _nextDripSlotIndex;
        private int _nextWallDripSlotIndex;
        private int _nextBleedTrailSlotIndex;
        private int _nextPendingImpactIndex;
        private int _lastManualFrame = -1;
        private int _surfaceLayerMask = ~((1 << 2) | (1 << 29));
        private uint _dripRngSeed = 0x9E3779B9u;
        private uint _organicSeedCounter = 1u;
        private BloodTileShuffleBag _wallShuffleBag;
        private BloodTileShuffleBag _floorShuffleBag;
        private Vector3 _lastPhysicalWallDripPos;
        private float _lastPhysicalWallDripTime = -10f;
        private bool _hasLastPhysicalWallDrip;

        public bool IsPrewarmed => _prewarmed;
        public LightingQualityPreset CurrentQualityPreset => _qualityPreset;
        public BloodQualityBudgetSpec ActiveBudget => _activeBudget;
        public int ActiveDecalCount { get; private set; }
        public int ActiveDripDecalCount { get; private set; }
        public int ActiveWallDripCount { get; private set; }
        public int ActiveBleedTrailCount { get; private set; }
        public int TotalActiveDecals => ActiveDecalCount + ActiveDripDecalCount + ActiveWallDripCount + ActiveBleedTrailCount;
        public int ActivePendingImpactCount { get; private set; }
        public int LastDecalSlotIndex { get; private set; } = -1;
        public int LastDripDecalSlotIndex { get; private set; } = -1;
        public int LastWallDripSlotIndex { get; private set; } = -1;
        public int LastBleedTrailSlotIndex { get; private set; } = -1;
        public int TotalDecalsPlaced { get; private set; }
        public int TotalDripDecalsPlaced { get; private set; }
        public int TotalWallDripsPlaced { get; private set; }
        public int TotalBleedTrailsPlaced { get; private set; }
        public int TotalWallBasePuddlesSpawned { get; private set; }
        public int TotalBallisticImpactsScheduled { get; private set; }
        public int TotalBallisticImpactsLanded { get; private set; }
        public int TotalPhysicsFloorAccumulations { get; private set; }
        public int TotalPhysicsWallImpacts { get; private set; }
        public int TotalPhysicalParticleImpacts { get; private set; }

        public static CoopExpandingBloodDecalPool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopExpandingBloodDecalPool>();
            if (Instance == null)
            {
                var go = new GameObject("CoopExpandingBloodDecalPool");
                Instance = go.AddComponent<CoopExpandingBloodDecalPool>();
            }
            Instance.EnsurePrewarmed();
            return Instance;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            else if (!ReferenceEquals(Instance, this))
            {
                Destroy(gameObject);
                return;
            }

            EnsurePrewarmed();
        }

        private void OnEnable()
        {
            CoopGoreSettings.ReducedGoreChanged += HandleReducedGoreChanged;
        }

        private void OnDisable()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ClearAll();
        }

        private void OnDestroy()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ClearAll();
            CleanupAssets();
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }

        private void Update()
        {
            if (_lastManualFrame == Time.frameCount)
                return;

            StepPools(Time.deltaTime);
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;

            _activeBudget = BloodQualityBudgetDomain.GetBudget(_qualityPreset);
            BuildDecalMaterials();

            var rootGo = new GameObject("ExpandingBloodDecalPoolRoot");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            Texture2D loadedFloorAtlas = CoopBloodAssetLibrary.GetFloorDecalAtlas4x4();
            Texture2D slotFallbackTex = loadedFloorAtlas != null ? loadedFloorAtlas : _decalTex;

            for (int i = 0; i < DecalPoolCapacity; i++)
            {
                var go = new GameObject("BloodDecalSlot_" + i);
                go.transform.SetParent(_poolRoot, false);

                Material slotMat = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(
                    "BloodDecalSlotMat_" + i,
                    isWallDrip: false,
                    fallbackTex: slotFallbackTex);

                var proj = go.AddComponent<DecalProjector>();
                proj.material = slotMat;
                proj.pivot = Vector3.zero;
                proj.startAngleFade = DecalStartAngleFadeDeg;
                proj.endAngleFade = DecalEndAngleFadeDeg;
                proj.size = new Vector3(0.95f, 0.95f, DecalProjectionDepthMeters);
                proj.fadeFactor = DefaultBaseFadeFactor;
                proj.drawDistance = 65f;
                proj.enabled = false;
                go.SetActive(false);

                _decals[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    SlotMaterial = slotMat,
                    Active = false,
                    IsExpanding = false,
                    BaseFadeFactor = DefaultBaseFadeFactor,
                    ProjectionDepthM = DecalProjectionDepthMeters,
                    WetHoldSec = BloodDripAndCoagulationDomain.DefaultWetHoldBeforeDryingSec,
                    DryDurationSec = BloodDripAndCoagulationDomain.DefaultCoagulationDurationSec,
                    OvalAspectY = 1.0f
                };
            }

            for (int i = 0; i < DripDecalPoolCapacity; i++)
            {
                var go = new GameObject("BloodDripDecalSlot_" + i);
                go.transform.SetParent(_poolRoot, false);

                Material dripSlotMat = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(
                    "BloodDripDecalSlotMat_" + i,
                    isWallDrip: false,
                    fallbackTex: slotFallbackTex);

                var proj = go.AddComponent<DecalProjector>();
                proj.material = dripSlotMat;
                proj.pivot = Vector3.zero;
                proj.startAngleFade = DecalStartAngleFadeDeg;
                proj.endAngleFade = DecalEndAngleFadeDeg;
                proj.size = new Vector3(0.45f, 0.45f, DecalProjectionDepthMeters);
                proj.fadeFactor = DefaultBaseFadeFactor;
                proj.drawDistance = 65f;
                proj.enabled = false;
                go.SetActive(false);

                _dripDecals[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    SlotMaterial = dripSlotMat,
                    Active = false,
                    IsExpanding = false,
                    BaseFadeFactor = DefaultBaseFadeFactor,
                    ProjectionDepthM = DecalProjectionDepthMeters,
                    OvalAspectY = 1.0f
                };
            }

            for (int i = 0; i < WallDripDecalPoolCapacity; i++)
            {
                var go = new GameObject("BloodWallDripSlot_" + i);
                go.transform.SetParent(_poolRoot, false);

                Material wallMat = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(
                    "BloodWallDripSlotMat_" + i,
                    isWallDrip: true,
                    fallbackTex: slotFallbackTex);

                var proj = go.AddComponent<DecalProjector>();
                proj.material = wallMat;
                proj.pivot = Vector3.zero;
                proj.startAngleFade = DecalStartAngleFadeDeg;
                proj.endAngleFade = DecalEndAngleFadeDeg;
                proj.size = new Vector3(0.85f, 1.50f, DecalProjectionDepthMeters);
                proj.fadeFactor = DefaultBaseFadeFactor;
                proj.drawDistance = 55f;
                proj.enabled = false;
                go.SetActive(false);

                _wallDrips[i] = new WallDripSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    SlotMaterial = wallMat,
                    Active = false,
                    BaseFadeFactor = DefaultBaseFadeFactor,
                    DripDurationSec = BloodDripAndCoagulationDomain.DefaultWallDripDurationSec,
                    WetHoldSec = BloodDripAndCoagulationDomain.DefaultWetHoldBeforeDryingSec,
                    DryDurationSec = BloodDripAndCoagulationDomain.DefaultCoagulationDurationSec,
                    DripMaxReach01 = 1.0f
                };
            }

            for (int i = 0; i < BleedTrailDecalPoolCapacity; i++)
            {
                var go = new GameObject("BloodBleedTrailSlot_" + i);
                go.transform.SetParent(_poolRoot, false);

                Material bleedSlotMat = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(
                    "BloodBleedTrailSlotMat_" + i,
                    isWallDrip: false,
                    fallbackTex: slotFallbackTex);

                var proj = go.AddComponent<DecalProjector>();
                proj.material = bleedSlotMat;
                proj.pivot = Vector3.zero;
                proj.startAngleFade = DecalStartAngleFadeDeg;
                proj.endAngleFade = DecalEndAngleFadeDeg;
                proj.size = new Vector3(0.32f, 0.40f, DecalProjectionDepthMeters);
                proj.fadeFactor = DefaultBaseFadeFactor;
                proj.drawDistance = 45f;
                proj.enabled = false;
                go.SetActive(false);

                _bleedTrails[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    SlotMaterial = bleedSlotMat,
                    Active = false,
                    IsExpanding = false,
                    BaseFadeFactor = DefaultBaseFadeFactor,
                    ProjectionDepthM = DecalProjectionDepthMeters,
                    OvalAspectY = 1.0f
                };
            }

            ActiveDecalCount = 0;
            ActiveDripDecalCount = 0;
            ActiveWallDripCount = 0;
            ActiveBleedTrailCount = 0;
            LastDecalSlotIndex = -1;
            LastDripDecalSlotIndex = -1;
            LastWallDripSlotIndex = -1;
            LastBleedTrailSlotIndex = -1;
            _nextSlotIndex = 0;
            _nextDripSlotIndex = 0;
            _nextWallDripSlotIndex = 0;
            _nextBleedTrailSlotIndex = 0;
            _prewarmed = true;
        }

        public void ApplyQualityPreset(LightingQualityPreset preset)
        {
            _qualityPreset = preset;
            _activeBudget = BloodQualityBudgetDomain.GetBudget(preset);

            if (!_prewarmed)
                return;

            int primaryCap = Mathf.Clamp(_activeBudget.MaxPrimaryDecals, 0, DecalPoolCapacity);
            for (int i = primaryCap; i < DecalPoolCapacity; i++)
            {
                if (_decals[i].Active)
                    DeactivateSlot(ref _decals[i], isDripPool: false);
            }
            _nextSlotIndex = primaryCap > 0 ? (_nextSlotIndex % primaryCap) : 0;

            int dripCap = Mathf.Clamp(_activeBudget.MaxDripDecals, 0, DripDecalPoolCapacity);
            for (int i = dripCap; i < DripDecalPoolCapacity; i++)
            {
                if (_dripDecals[i].Active)
                    DeactivateSlot(ref _dripDecals[i], isDripPool: true);
            }
            _nextDripSlotIndex = dripCap > 0 ? (_nextDripSlotIndex % dripCap) : 0;

            int wallCap = _activeBudget.WallDripsEnabled
                ? Mathf.Clamp(_activeBudget.MaxWallDripDecals, 0, WallDripDecalPoolCapacity)
                : 0;
            for (int i = wallCap; i < WallDripDecalPoolCapacity; i++)
            {
                if (_wallDrips[i].Active)
                    DeactivateWallDripSlot(ref _wallDrips[i]);
            }
            _nextWallDripSlotIndex = wallCap > 0 ? (_nextWallDripSlotIndex % wallCap) : 0;

            int bleedCap = _activeBudget.BleedTrailsEnabled
                ? Mathf.Clamp(_activeBudget.MaxBleedTrailDecals, 0, BleedTrailDecalPoolCapacity)
                : 0;
            for (int i = bleedCap; i < BleedTrailDecalPoolCapacity; i++)
            {
                if (_bleedTrails[i].Active)
                    DeactivateBleedTrailSlot(ref _bleedTrails[i]);
            }
            _nextBleedTrailSlotIndex = bleedCap > 0 ? (_nextBleedTrailSlotIndex % bleedCap) : 0;
        }

        private float ResolveHoldDuration(float requestedHoldSec)
        {
            if (float.IsNaN(requestedHoldSec) || float.IsInfinity(requestedHoldSec) || requestedHoldSec < 0f)
            {
                return _qualityPreset switch
                {
                    LightingQualityPreset.Low => 45.0f,
                    LightingQualityPreset.Medium => 90.0f,
                    _ => VisceralBloodPersistenceDomain.DefaultFloorHoldSec
                };
            }
            return requestedHoldSec;
        }

        private float ResolveFadeDuration(float requestedFadeSec)
        {
            if (float.IsNaN(requestedFadeSec) || float.IsInfinity(requestedFadeSec) || requestedFadeSec < 0f)
            {
                return _qualityPreset switch
                {
                    LightingQualityPreset.Low => 12.0f,
                    LightingQualityPreset.Medium => 20.0f,
                    _ => VisceralBloodPersistenceDomain.DefaultFloorFadeSec
                };
            }
            return requestedFadeSec > 0.05f ? requestedFadeSec : 1.0f;
        }

        public int ProjectWallExitSplatter(
            Vector3 impactWorldPos,
            Vector3 bulletDirWorld,
            float sizeScale = 1.0f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec,
            bool requireSolidSurface = false)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            Vector3 dir = bulletDirWorld.sqrMagnitude > 0.0001f ? bulletDirWorld.normalized : Vector3.forward;

            Vector3 decalPos;
            Quaternion decalRot;
            float width;

            float safeScale = (!float.IsNaN(sizeScale) && !float.IsInfinity(sizeScale) && sizeScale > 0.1f)
                ? sizeScale
                : 1.0f;

            if (TryFindNonZombieSurface(impactWorldPos, dir, WallDecalMaxDistanceMeters, out Vector3 hitPos, out Vector3 hitNormal))
            {
                float rollDeg = NextDripFloat01() * 360f;
                decalPos = hitPos + hitNormal * 0.02f;
                decalRot = Quaternion.LookRotation(-hitNormal, Vector3.up) * Quaternion.Euler(0f, 0f, rollDeg);
                width = 0.95f * safeScale;

                if (BloodDripAndCoagulationDomain.IsVerticalWallSurface(hitNormal.y))
                {
                    SpawnAnimatedWallDrip(
                        hitPos,
                        hitNormal,
                        widthMeters: 0.90f * safeScale,
                        severity01: Mathf.Clamp01(safeScale * 0.70f),
                        holdDurationSec: holdDurationSec,
                        fadeDurationSec: fadeDurationSec,
                        incomingVelocity: dir * 7.5f,
                        distanceFromWoundM: Vector3.Distance(impactWorldPos, hitPos));
                }
            }
            else
            {
                if (requireSolidSurface)
                    return -1;

                Vector3 floorProbe = impactWorldPos + new Vector3(dir.x, 0f, dir.z) * 1.15f + Vector3.up * 0.65f;
                if (TryFindNonZombieSurface(floorProbe, Vector3.down, FloorDecalMaxDistanceMeters, out Vector3 floorPos, out Vector3 floorNormal))
                {
                    float rollDeg = NextDripFloat01() * 360f;
                    decalPos = floorPos + floorNormal * 0.02f;
                    decalRot = Quaternion.LookRotation(-floorNormal, Vector3.forward) * Quaternion.Euler(0f, 0f, rollDeg);
                }
                else
                {
                    decalPos = new Vector3(floorProbe.x, Mathf.Max(0.02f, impactWorldPos.y - 1.0f), floorProbe.z);
                    decalRot = Quaternion.Euler(90f, NextDripFloat01() * 360f, 0f);
                }
                width = 0.65f * safeScale;
            }

            return AcquireNextFifoSlot(
                decalPos,
                decalRot,
                width * 0.5f,
                width * 0.5f,
                0f,
                holdDurationSec,
                fadeDurationSec,
                isExpanding: false,
                floorRow: FloorBloodArchetypeRow.DirectionalCometSpray);
        }

        /// <summary>
        /// Stamps a gravity-locked animated wall blood splatter that slides downward via shader
        /// _DripProgress, coagulates over time via _DryProgress, obeys surface-tension drip reach
        /// and velocity skew, and spawns a glossy wall-base floor puddle + composite satellite mist.
        /// </summary>
        public int SpawnAnimatedWallDrip(
            Vector3 hitWorldPos,
            Vector3 hitWorldNormal,
            float widthMeters = 0.85f,
            float severity01 = 0.65f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec,
            Vector3 incomingVelocity = default,
            float distanceFromWoundM = 1.5f,
            bool isCastOffArc = false,
            bool isShotgunOrExplosive = false,
            bool allowSatellites = true)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled || !_activeBudget.WallDripsEnabled || _activeBudget.MaxWallDripDecals <= 0)
                return -1;

            if (!BloodDripAndCoagulationDomain.IsVerticalWallSurface(hitWorldNormal.y))
                return -1;

            Vector3 n = hitWorldNormal.sqrMagnitude > 0.0001f ? hitWorldNormal.normalized : Vector3.back;
            Vector3 wallUp = Vector3.ProjectOnPlane(Vector3.up, n);
            if (wallUp.sqrMagnitude < 0.0001f)
                wallUp = Vector3.up;
            else
                wallUp.Normalize();

            Vector3 wallRight = Vector3.Cross(wallUp, n);
            if (wallRight.sqrMagnitude < 0.0001f)
                wallRight = Vector3.right;
            else
                wallRight.Normalize();

            float impactSpeedMps = incomingVelocity.magnitude;
            float lateralDotRight = impactSpeedMps > 0.01f
                ? Vector3.Dot(incomingVelocity / impactSpeedMps, wallRight)
                : 0f;

            uint planSeed = NextOrganicSeed();
            ForensicWallSplatterPlan plan = ForensicBloodDistributionDomain.ResolveWallSplatterPlan(
                severity01,
                impactSpeedMps,
                distanceFromWoundM,
                lateralDotRight,
                isCastOffArc,
                isShotgunOrExplosive,
                ref _wallShuffleBag,
                planSeed);

            float clampedRollDeg = Mathf.Clamp(plan.RollTiltDegrees, -6.5f, 6.5f);
            Quaternion wallRot = Quaternion.LookRotation(-n, wallUp) * Quaternion.AngleAxis(clampedRollDeg, Vector3.forward);

            float safeWidth = (!float.IsNaN(widthMeters) && !float.IsInfinity(widthMeters) && widthMeters > 0.01f)
                ? Mathf.Clamp(widthMeters, 0.32f, 2.20f)
                : 0.85f;
            float aspect = BloodDripAndCoagulationDomain.ResolveWallDripAspectRatio(severity01);
            float finalWidth = Mathf.Clamp(safeWidth * plan.ScaleMultiplier * plan.AspectRatioX, 0.24f, 2.50f);
            float finalHeight = Mathf.Clamp(safeWidth * aspect * plan.ScaleMultiplier, 0.34f, 3.60f);
            float verticalShift = plan.DripMaxReach01 > 0.05f ? 0.24f : 0.08f;
            Vector3 decalPos = hitWorldPos + n * 0.035f - wallUp * (finalHeight * verticalShift);

            Vector3 floorHit = default;
            Vector3 floorNorm = Vector3.up;
            bool hasFloorBelow = plan.DripMaxReach01 >= 0.35f && TryFindNonZombieSurface(
                hitWorldPos + n * 0.12f,
                Vector3.down,
                BloodDripAndCoagulationDomain.WallBasePuddleMaxHeightMeters + 0.10f,
                out floorHit,
                out floorNorm);

            int wallCap = Mathf.Clamp(_activeBudget.MaxWallDripDecals, 1, WallDripDecalPoolCapacity);
            int slotIndex = _nextWallDripSlotIndex % wallCap;
            _nextWallDripSlotIndex = (slotIndex + 1) % wallCap;

            ref WallDripSlot slot = ref _wallDrips[slotIndex];
            if (!slot.Active)
                ActiveWallDripCount++;

            float safeHold = ResolveHoldDuration(holdDurationSec);
            float safeFade = ResolveFadeDuration(fadeDurationSec);

            slot.Active = true;
            slot.AgeSec = 0f;
            slot.HoldDurationSec = safeHold;
            slot.FadeDurationSec = safeFade > 0.05f ? safeFade : 1.0f;
            slot.BaseFadeFactor = DefaultBaseFadeFactor;
            slot.DripDurationSec = plan.DripDurationSeconds;
            slot.WetHoldSec = BloodDripAndCoagulationDomain.DefaultWetHoldBeforeDryingSec;
            slot.DryDurationSec = BloodDripAndCoagulationDomain.DefaultCoagulationDurationSec;
            slot.CurrentDripProgress = 0f;
            slot.LastAppliedDrip = 0f;
            slot.CurrentDryProgress = 0f;
            slot.LastAppliedDry = 0f;
            slot.HasFloorBelow = hasFloorBelow;
            slot.WallBasePuddleSpawned = false;
            slot.FloorPuddlePos = floorHit;
            slot.FloorPuddleNormal = floorNorm;
            slot.HeightAboveFloorM = hasFloorBelow ? (hitWorldPos.y - floorHit.y) : 0f;
            slot.TileIndex = plan.TileIndex;
            slot.MirrorHorizontal = plan.MirrorHorizontal;
            slot.DripMaxReach01 = plan.DripMaxReach01;
            slot.VelocitySkew = plan.VelocitySkew;
            slot.OrganicSeedOffset = plan.OrganicSeedOffset;

            slot.Tr.SetPositionAndRotation(decalPos, wallRot);
            if (slot.Projector != null)
            {
                slot.Projector.pivot = Vector3.zero;
                slot.Projector.startAngleFade = DecalStartAngleFadeDeg;
                slot.Projector.endAngleFade = DecalEndAngleFadeDeg;
                slot.Projector.size = new Vector3(finalWidth, finalHeight, DecalProjectionDepthMeters);
                slot.Projector.fadeFactor = slot.BaseFadeFactor;
                Vector4 st = CoopBloodAssetLibrary.ComputeTileST(
                    plan.TileIndex,
                    CoopBloodAssetLibrary.AtlasColumns,
                    CoopBloodAssetLibrary.AtlasRows,
                    plan.MirrorHorizontal);
                slot.Projector.uvScale = new Vector2(st.x, st.y);
                slot.Projector.uvBias = new Vector2(st.z, st.w);
                slot.Projector.enabled = true;
            }

            if (_hasWetDripShaderProps && slot.SlotMaterial != null)
            {
                slot.SlotMaterial.SetFloat(EnableWallDripId, 1.0f);
                slot.SlotMaterial.SetFloat(DripProgressId, 0.0f);
                slot.SlotMaterial.SetFloat(DryProgressId, 0.0f);
                if (_hasForensicShaderProps)
                {
                    slot.SlotMaterial.SetFloat(AtlasGridSizeId, 4.0f);
                    slot.SlotMaterial.SetFloat(DripMaxReachId, plan.DripMaxReach01);
                    slot.SlotMaterial.SetFloat(VelocitySkewId, plan.VelocitySkew);
                    slot.SlotMaterial.SetFloat(OrganicSeedOffsetId, plan.OrganicSeedOffset);
                }
            }

            slot.Go.SetActive(true);
            LastWallDripSlotIndex = slotIndex;
            TotalWallDripsPlaced++;

            bool hasPhysicsContext = incomingVelocity.sqrMagnitude > 0.01f || isShotgunOrExplosive || isCastOffArc;
            if (allowSatellites && hasPhysicsContext && plan.SatelliteMistCount > 0)
            {
                float primarySign = Mathf.Abs(lateralDotRight) > 0.08f
                    ? Mathf.Sign(lateralDotRight)
                    : (NextDripFloat01() >= 0.5f ? 1.0f : -1.0f);

                for (int s = 0; s < plan.SatelliteMistCount; s++)
                {
                    float latSign = (s == 0) ? primarySign : -primarySign;
                    float latOffset = latSign * Mathf.Lerp(0.28f, 0.78f, NextDripFloat01());
                    float vertOffset = Mathf.Lerp(-0.22f, 0.34f, NextDripFloat01());
                    Vector3 satProbeOrigin = hitWorldPos + n * 0.16f + wallRight * latOffset + wallUp * vertOffset;

                    if (!TryFindNonZombieSurface(satProbeOrigin, -n, 0.55f, out Vector3 satHit, out Vector3 satNorm))
                        continue;
                    if (!BloodDripAndCoagulationDomain.IsVerticalWallSurface(satNorm.y))
                        continue;

                    float satScale = Mathf.Lerp(0.38f, 0.56f, NextDripFloat01());
                    SpawnAnimatedWallDrip(
                        satHit,
                        satNorm,
                        widthMeters: safeWidth * satScale,
                        severity01: 0.15f,
                        holdDurationSec: holdDurationSec,
                        fadeDurationSec: fadeDurationSec,
                        incomingVelocity: incomingVelocity,
                        distanceFromWoundM: 4.0f,
                        isCastOffArc: false,
                        isShotgunOrExplosive: false,
                        allowSatellites: false);
                }
            }

            return slotIndex;
        }

        public int SpawnExpandingFloorPool(
            Vector3 corpseWorldPos,
            float minRadiusM = GoreAudioVfxDomain.DefaultBloodPoolMinRadiusM,
            float maxRadiusM = GoreAudioVfxDomain.DefaultBloodPoolMaxRadiusM,
            float expandDurationSec = GoreAudioVfxDomain.DefaultBloodPoolDurationSec,
            float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            Vector3 probeOrigin = corpseWorldPos + Vector3.up * 0.45f;
            Vector3 floorPos;
            Quaternion floorRot;

            if (TryFindNonZombieSurface(probeOrigin, Vector3.down, FloorDecalMaxDistanceMeters, out Vector3 hitPos, out Vector3 hitNormal))
            {
                floorPos = hitPos + hitNormal * 0.03f;
                floorRot = Quaternion.LookRotation(-hitNormal, Vector3.forward) * Quaternion.Euler(0f, 0f, NextDripFloat01() * 360f);
            }
            else
            {
                floorPos = new Vector3(corpseWorldPos.x, corpseWorldPos.y + 0.03f, corpseWorldPos.z);
                floorRot = Quaternion.Euler(90f, NextDripFloat01() * 360f, 0f);
            }

            int slot = AcquireNextFifoSlot(
                floorPos,
                floorRot,
                minRadiusM,
                maxRadiusM,
                expandDurationSec,
                holdDurationSec,
                fadeDurationSec,
                isExpanding: true,
                floorRow: FloorBloodArchetypeRow.ExpandingCorpsePool);
            if (slot >= 0)
                _decals[slot].IsFloorPool = true;
            return slot;
        }

        /// <summary>
        /// Accumulates blood physically onto the floor where an arterial droplet/gib/runoff hits.
        /// Merges into nearby active floor pools via area conservation so puddles grow naturally under pouring blood.
        /// </summary>
        public int AccumulateFloorBloodAtHit(
            Vector3 hitPoint,
            Vector3 hitNormal,
            float addedAreaM2,
            float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec)
        {
            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            EnsurePrewarmed();

            Vector3 safeNormal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;
            float safeArea = (!float.IsNaN(addedAreaM2) && !float.IsInfinity(addedAreaM2) && addedAreaM2 > 0.001f)
                ? Mathf.Max(0.012f, addedAreaM2)
                : 0.012f;
            float safeHold = ResolveHoldDuration(holdDurationSec);
            float effectiveFade = ResolveFadeDuration(fadeDurationSec);

            int primaryCap = Mathf.Clamp(_activeBudget.MaxPrimaryDecals, 0, DecalPoolCapacity);
            float mergeSq = PhysicsBloodStreamDomain.FloorMergeRadiusM * PhysicsBloodStreamDomain.FloorMergeRadiusM;
            int bestSlotIndex = -1;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < primaryCap; i++)
            {
                ref DecalSlot candidate = ref _decals[i];
                if (!candidate.Active || !candidate.IsFloorPool || candidate.Tr == null)
                    continue;

                Vector3 slotPos = candidate.Tr.position;
                if (Mathf.Abs(slotPos.y - hitPoint.y) > PhysicsBloodStreamDomain.FloorMergeMaxHeightDeltaM)
                    continue;

                float dx = slotPos.x - hitPoint.x;
                float dz = slotPos.z - hitPoint.z;
                float distSq = dx * dx + dz * dz;
                if (distSq <= mergeSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestSlotIndex = i;
                }
            }

            if (bestSlotIndex < 0 && primaryCap > 0 && ActiveDecalCount >= primaryCap)
            {
                const float fallbackMergeRadiusM = 2.20f;
                const float fallbackMergeSq = fallbackMergeRadiusM * fallbackMergeRadiusM;
                float bestFallbackDistSq = float.MaxValue;

                for (int i = 0; i < primaryCap; i++)
                {
                    ref DecalSlot candidate = ref _decals[i];
                    if (!candidate.Active || !candidate.IsFloorPool || candidate.Tr == null)
                        continue;

                    Vector3 slotPos = candidate.Tr.position;
                    if (Mathf.Abs(slotPos.y - hitPoint.y) > PhysicsBloodStreamDomain.FloorMergeMaxHeightDeltaM)
                        continue;

                    float dx = slotPos.x - hitPoint.x;
                    float dz = slotPos.z - hitPoint.z;
                    float distSq = dx * dx + dz * dz;
                    if (distSq <= fallbackMergeSq && distSq < bestFallbackDistSq)
                    {
                        bestFallbackDistSq = distSq;
                        bestSlotIndex = i;
                    }
                }

                if (bestSlotIndex < 0 && safeArea < 0.085f)
                {
                    return StampPhysicsFloorDroplet(
                        hitPoint,
                        safeNormal,
                        Vector3.zero,
                        Mathf.Clamp(safeArea * 14f, 0.78f, 1.20f),
                        safeHold,
                        effectiveFade);
                }
            }

            if (bestSlotIndex >= 0)
            {
                ref DecalSlot merged = ref _decals[bestSlotIndex];
                merged.MaxRadiusM = PhysicsBloodStreamDomain.ComputeAccumulatedPoolRadius(merged.MaxRadiusM, safeArea);
                merged.IsAccumulating = true;
                merged.IsExpanding = false;
                merged.AgeSec = 0f;
                merged.HoldDurationSec = Mathf.Max(merged.HoldDurationSec, safeHold);
                merged.FadeDurationSec = Mathf.Max(merged.FadeDurationSec, effectiveFade);
                merged.CurrentDryProgress = 0f;
                merged.LastAppliedDry = 0f;
                if (_hasWetDripShaderProps && merged.SlotMaterial != null)
                    merged.SlotMaterial.SetFloat(DryProgressId, 0.0f);

                Vector3 targetPos = hitPoint + safeNormal * 0.025f;
                Vector3 curPos = merged.Tr.position;
                merged.Tr.position = new Vector3(
                    Mathf.Lerp(curPos.x, targetPos.x, 0.10f),
                    curPos.y,
                    Mathf.Lerp(curPos.z, targetPos.z, 0.10f));

                if (merged.Projector != null)
                    merged.Projector.fadeFactor = merged.BaseFadeFactor;

                TotalPhysicsFloorAccumulations++;
                return bestSlotIndex;
            }

            float targetRadius = PhysicsBloodStreamDomain.ComputeAccumulatedPoolRadius(0f, safeArea);
            float initialRadius = Mathf.Max(0.095f, targetRadius * 0.68f);
            Quaternion rot = Quaternion.LookRotation(-safeNormal, Vector3.forward) * Quaternion.Euler(0f, 0f, NextDripFloat01() * 360f);
            int slotIdx = AcquireNextFifoSlot(
                hitPoint + safeNormal * 0.025f,
                rot,
                initialRadius,
                targetRadius,
                0f,
                safeHold,
                effectiveFade,
                isExpanding: false,
                floorRow: FloorBloodArchetypeRow.ExpandingCorpsePool);

            if (slotIdx >= 0)
            {
                _decals[slotIdx].IsAccumulating = true;
                _decals[slotIdx].IsFloorPool = true;
            }

            TotalPhysicsFloorAccumulations++;
            return slotIdx;
        }

        /// <summary>
        /// Stamps a directional blood splatter onto a wall or prop exactly at a physical packet/gib impact point.
        /// </summary>
        public int StampPhysicsWallOrPropSplatter(
            Vector3 hitPoint,
            Vector3 hitNormal,
            Vector3 impactVelocity,
            float sizeScale = 1.0f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DripSplatterHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DripSplatterFadeSec)
        {
            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            EnsurePrewarmed();

            Vector3 safeNormal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.forward;
            float safeScale = (!float.IsNaN(sizeScale) && !float.IsInfinity(sizeScale) && sizeScale > 0.1f)
                ? sizeScale
                : 1.0f;
            float safeHold = ResolveHoldDuration(holdDurationSec);
            float effectiveFade = ResolveFadeDuration(fadeDurationSec);

            Vector3 planarVel = Vector3.ProjectOnPlane(impactVelocity, safeNormal);
            Vector3 upRef = planarVel.sqrMagnitude > 0.01f
                ? planarVel.normalized
                : (Mathf.Abs(safeNormal.y) < 0.92f ? Vector3.up : Vector3.forward);
            Quaternion rot = Quaternion.LookRotation(-safeNormal, upRef);

            float baseSize = (0.34f + NextDripFloat01() * 0.28f) * safeScale;
            float grazingSpeed = planarVel.magnitude;
            float stretch = Mathf.Clamp(1.0f + grazingSpeed * 0.07f, 1.0f, 1.45f);
            float height = baseSize * stretch;

            int slotIdx = AcquireNextDripFifoSlot(
                hitPoint + safeNormal * 0.02f,
                rot,
                baseSize,
                safeHold,
                effectiveFade,
                floorRow: FloorBloodArchetypeRow.ChaoticScatterField);

            if (slotIdx >= 0 && _dripDecals[slotIdx].Projector != null)
            {
                _dripDecals[slotIdx].Projector.pivot = Vector3.zero;
                _dripDecals[slotIdx].Projector.startAngleFade = DecalStartAngleFadeDeg;
                _dripDecals[slotIdx].Projector.endAngleFade = DecalEndAngleFadeDeg;
                _dripDecals[slotIdx].Projector.size = new Vector3(baseSize, height, DecalProjectionDepthMeters);
            }

            TotalPhysicsWallImpacts++;
            return slotIdx;
        }

        /// <summary>
        /// Routes a real physics collision (from Unity ParticleSystem OnParticleCollision or ballistic
        /// droplet impact) into wet floor accumulation, animated wall gravity drips, or ceiling drops.
        /// </summary>
        public int HandlePhysicalBloodParticleImpact(
            Vector3 hitPos,
            Vector3 hitNormal,
            Vector3 impactVelocity,
            float volumeAreaM2 = 0.042f,
            float sizeScale = 0.78f,
            bool preferAnimatedWallDrip = true,
            float distanceFromWoundM = 1.5f,
            bool isCastOffArc = false,
            bool isShotgunOrExplosive = false)
        {
            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            EnsurePrewarmed();
            TotalPhysicalParticleImpacts++;

            Vector3 safeNormal = hitNormal.sqrMagnitude > 0.0001f ? hitNormal.normalized : Vector3.up;
            float safeVol = (!float.IsNaN(volumeAreaM2) && !float.IsInfinity(volumeAreaM2) && volumeAreaM2 > 0.002f)
                ? volumeAreaM2
                : 0.042f;
            float safeScale = (!float.IsNaN(sizeScale) && !float.IsInfinity(sizeScale) && sizeScale > 0.1f)
                ? sizeScale
                : 0.78f;

            // 1. Floor or gently sloped surface -> grow active floor puddle nearby or stamp velocity-stretched splatter
            if (safeNormal.y >= 0.55f)
            {
                if (safeVol >= 0.018f || HasActiveFloorPoolNear(hitPos))
                {
                    return AccumulateFloorBloodAtHit(
                        hitPos,
                        safeNormal,
                        safeVol,
                        holdDurationSec: -1f,
                        fadeDurationSec: -1f);
                }

                return StampPhysicsFloorDroplet(
                    hitPos,
                    safeNormal,
                    impactVelocity,
                    safeScale,
                    holdDurationSec: -1f,
                    fadeDurationSec: -1f);
            }

            // 2. Vertical wall / crate / pillar -> gravity wall drip (rate-limited) + oblique wall splatter
            if (BloodDripAndCoagulationDomain.IsVerticalWallSurface(safeNormal.y))
            {
                float now = Time.unscaledTime;
                bool canSpawnWallDrip = preferAnimatedWallDrip
                    && _activeBudget.WallDripsEnabled
                    && _activeBudget.MaxWallDripDecals > 0
                    && (!_hasLastPhysicalWallDrip
                        || (now - _lastPhysicalWallDripTime) >= 0.14f
                        || (hitPos - _lastPhysicalWallDripPos).sqrMagnitude >= 0.22f * 0.22f);

                if (canSpawnWallDrip)
                {
                    _hasLastPhysicalWallDrip = true;
                    _lastPhysicalWallDripPos = hitPos;
                    _lastPhysicalWallDripTime = now;

                    TotalPhysicsWallImpacts++;
                    return SpawnAnimatedWallDrip(
                        hitPos,
                        safeNormal,
                        widthMeters: Mathf.Clamp(0.62f * safeScale, 0.38f, 1.35f),
                        severity01: Mathf.Clamp01(0.45f + safeScale * 0.45f),
                        holdDurationSec: -1f,
                        fadeDurationSec: -1f,
                        incomingVelocity: impactVelocity,
                        distanceFromWoundM: distanceFromWoundM,
                        isCastOffArc: isCastOffArc,
                        isShotgunOrExplosive: isShotgunOrExplosive);
                }

                return StampPhysicsWallOrPropSplatter(
                    hitPos,
                    safeNormal,
                    impactVelocity,
                    safeScale,
                    holdDurationSec: -1f,
                    fadeDurationSec: -1f);
            }

            // 3. Ceiling -> stamp ceiling splatter and drip physically downward onto the floor below
            int ceilSlot = StampPhysicsWallOrPropSplatter(
                hitPos,
                safeNormal,
                impactVelocity,
                safeScale * 0.85f,
                holdDurationSec: -1f,
                fadeDurationSec: -1f);

            CoopArterialSprayPool.Instance?.SpawnDrippingBloodPacket(
                hitPos + safeNormal * 0.05f,
                Vector3.down * 0.40f,
                safeVol * 0.80f,
                holdSec: -1f,
                fadeSec: -1f,
                sizeScale: safeScale * 0.72f,
                isWallRunoff: true);

            return ceilSlot;
        }

        private bool HasActiveFloorPoolNear(Vector3 hitPoint)
        {
            float mergeSq = PhysicsBloodStreamDomain.FloorMergeRadiusM * PhysicsBloodStreamDomain.FloorMergeRadiusM;
            for (int i = 0; i < DecalPoolCapacity; i++)
            {
                ref DecalSlot candidate = ref _decals[i];
                if (!candidate.Active || !candidate.IsFloorPool || candidate.Tr == null)
                    continue;

                Vector3 slotPos = candidate.Tr.position;
                if (Mathf.Abs(slotPos.y - hitPoint.y) > PhysicsBloodStreamDomain.FloorMergeMaxHeightDeltaM)
                    continue;

                float dx = slotPos.x - hitPoint.x;
                float dz = slotPos.z - hitPoint.z;
                if ((dx * dx + dz * dz) <= mergeSq)
                    return true;
            }
            return false;
        }

        private int StampPhysicsFloorDroplet(
            Vector3 hitPoint,
            Vector3 hitNormal,
            Vector3 impactVelocity,
            float sizeScale,
            float holdDurationSec,
            float fadeDurationSec)
        {
            float safeHold = ResolveHoldDuration(holdDurationSec);
            float safeFade = ResolveFadeDuration(fadeDurationSec);

            int dripCap = Mathf.Clamp(_activeBudget.MaxDripDecals, 0, DripDecalPoolCapacity);
            const float dripMergeRadiusM = 0.48f;
            const float dripMergeSq = dripMergeRadiusM * dripMergeRadiusM;
            int bestDripIdx = -1;
            float bestDistSq = float.MaxValue;

            for (int i = 0; i < dripCap; i++)
            {
                ref DecalSlot candidate = ref _dripDecals[i];
                if (!candidate.Active || candidate.Tr == null)
                    continue;

                Vector3 slotPos = candidate.Tr.position;
                if (Mathf.Abs(slotPos.y - hitPoint.y) > PhysicsBloodStreamDomain.FloorMergeMaxHeightDeltaM)
                    continue;

                float dx = slotPos.x - hitPoint.x;
                float dz = slotPos.z - hitPoint.z;
                float distSq = dx * dx + dz * dz;
                if (distSq <= dripMergeSq && distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestDripIdx = i;
                }
            }

            if (bestDripIdx >= 0)
            {
                ref DecalSlot existing = ref _dripDecals[bestDripIdx];
                existing.AgeSec = 0f;
                existing.HoldDurationSec = Mathf.Max(existing.HoldDurationSec, safeHold);
                existing.FadeDurationSec = Mathf.Max(existing.FadeDurationSec, safeFade);

                if (existing.Projector != null)
                {
                    Vector3 curSize = existing.Projector.size;
                    existing.Projector.size = new Vector3(
                        Mathf.Min(curSize.x + 0.055f * sizeScale, 0.85f),
                        Mathf.Min(curSize.y + 0.065f * sizeScale, 1.05f),
                        DecalProjectionDepthMeters);
                    existing.Projector.fadeFactor = existing.BaseFadeFactor;
                }

                TotalPhysicsFloorAccumulations++;
                return bestDripIdx;
            }

            Vector3 planarVel = Vector3.ProjectOnPlane(impactVelocity, hitNormal);
            Vector3 upRef = planarVel.sqrMagnitude > 0.01f
                ? planarVel.normalized
                : Quaternion.Euler(0f, NextDripFloat01() * 360f, 0f) * Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(-hitNormal, upRef);

            float width = (0.18f + NextDripFloat01() * 0.14f) * sizeScale;
            float stretch = Mathf.Clamp(1.0f + planarVel.magnitude * 0.08f, 1.0f, 1.65f);
            float height = width * stretch;

            int slotIdx = AcquireNextDripFifoSlot(
                hitPoint + hitNormal * 0.022f,
                rot,
                width,
                safeHold,
                safeFade,
                floorRow: FloorBloodArchetypeRow.DirectionalCometSpray);

            if (slotIdx >= 0 && _dripDecals[slotIdx].Projector != null)
            {
                _dripDecals[slotIdx].Projector.pivot = Vector3.zero;
                _dripDecals[slotIdx].Projector.startAngleFade = DecalStartAngleFadeDeg;
                _dripDecals[slotIdx].Projector.endAngleFade = DecalEndAngleFadeDeg;
                _dripDecals[slotIdx].Projector.size = new Vector3(width, height, DecalProjectionDepthMeters);
            }

            TotalPhysicsFloorAccumulations++;
            return slotIdx;
        }

        /// <summary>
        /// Spawns persistent ground blood splatter droplets scattered around an impact, explosive burst,
        /// falling gib bounce, or arterial spray arc. Zero runtime heap allocations.
        /// </summary>
        public int SpawnGroundBloodSplatterCluster(
            Vector3 originWorldPos,
            Vector3 sprayDirWorld,
            int dropletCount,
            float spreadRadiusM = 1.35f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DripSplatterHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DripSplatterFadeSec)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled || dropletCount <= 0)
                return 0;

            int count = dropletCount > 12 ? 12 : dropletCount;
            float safeSpread = (!float.IsNaN(spreadRadiusM) && !float.IsInfinity(spreadRadiusM) && spreadRadiusM > 0.05f)
                ? Mathf.Min(spreadRadiusM, 4.2f)
                : 1.25f;

            Vector3 horizontalDir = new Vector3(sprayDirWorld.x, 0f, sprayDirWorld.z);
            if (horizontalDir.sqrMagnitude > 0.0001f)
                horizontalDir.Normalize();
            else
                horizontalDir = Vector3.forward;

            float safeHold = ResolveHoldDuration(holdDurationSec);
            float safeFade = ResolveFadeDuration(fadeDurationSec);
            int placed = 0;

            for (int i = 0; i < count; i++)
            {
                float angleRad = NextDripFloat01() * (Mathf.PI * 2f);
                float radialFrac = 0.20f + NextDripFloat01() * 0.80f;
                float forwardBias = NextDripFloat01() * (safeSpread * 0.75f);
                Vector3 scatterOffset = new Vector3(
                    Mathf.Cos(angleRad) * safeSpread * radialFrac,
                    0f,
                    Mathf.Sin(angleRad) * safeSpread * radialFrac) + horizontalDir * forwardBias;

                Vector3 probeOrigin = originWorldPos + scatterOffset + Vector3.up * 0.75f;
                Vector3 decalPos;
                Quaternion decalRot;
                float yawRoll = NextDripFloat01() * 360f;

                if (TryFindNonZombieSurface(probeOrigin, Vector3.down, 4.8f, out Vector3 hitPos, out Vector3 hitNormal))
                {
                    decalPos = hitPos + hitNormal * 0.02f;
                    decalRot = Quaternion.LookRotation(-hitNormal, Vector3.forward) * Quaternion.Euler(0f, 0f, yawRoll);
                }
                else
                {
                    decalPos = new Vector3(probeOrigin.x, Mathf.Max(0.02f, originWorldPos.y - 0.5f), probeOrigin.z);
                    decalRot = Quaternion.Euler(90f, yawRoll, 0f);
                }

                float sizeRoll = NextDripFloat01();
                float sizeM = 0.32f + (sizeRoll * sizeRoll) * 0.58f;
                AcquireNextDripFifoSlot(
                    decalPos,
                    decalRot,
                    sizeM,
                    safeHold,
                    safeFade > 0.05f ? safeFade : 1.0f,
                    floorRow: FloorBloodArchetypeRow.ChaoticScatterField);
                placed++;
            }

            return placed;
        }

        /// <summary>
        /// Sprays a cone fan of directional blood splatters onto walls, pillars, crates, and props
        /// behind an impact or dismemberment with zero heap allocations. Skips empty air misses.
        /// </summary>
        public int SpawnDirectionalWallAndPropSplatterCluster(
            Vector3 originWorldPos,
            Vector3 sprayDirWorld,
            int rayCount,
            float maxRangeM = WallDecalMaxDistanceMeters,
            float coneHalfAngleDeg = 24f,
            float sizeScale = 1.0f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DripSplatterHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DripSplatterFadeSec)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled || rayCount <= 0)
                return 0;

            int count = rayCount > 6 ? 6 : rayCount;
            float safeRange = (!float.IsNaN(maxRangeM) && !float.IsInfinity(maxRangeM) && maxRangeM > 0.25f)
                ? Mathf.Min(maxRangeM, WallDecalMaxDistanceMeters)
                : WallDecalMaxDistanceMeters;
            float safeScale = (!float.IsNaN(sizeScale) && !float.IsInfinity(sizeScale) && sizeScale > 0.1f)
                ? sizeScale
                : 1.0f;
            float safeHold = ResolveHoldDuration(holdDurationSec);
            float fadeSec = ResolveFadeDuration(fadeDurationSec);

            Vector3 baseDir = sprayDirWorld.sqrMagnitude > 0.0001f ? sprayDirWorld.normalized : Vector3.forward;
            int placed = 0;

            for (int i = 0; i < count; i++)
            {
                float yaw = (NextDripFloat01() * 2f - 1f) * coneHalfAngleDeg;
                float pitch = (NextDripFloat01() * 2f - 1f) * (coneHalfAngleDeg * 0.55f);
                Vector3 rayDir = (Quaternion.Euler(pitch, yaw, 0f) * baseDir).normalized;

                if (!TryFindNonZombieSurface(originWorldPos, rayDir, safeRange, out Vector3 hitPos, out Vector3 hitNormal))
                    continue;

                Vector3 decalPos = hitPos + hitNormal * 0.02f;
                Quaternion decalRot = Quaternion.LookRotation(-hitNormal, Vector3.up) * Quaternion.Euler(0f, 0f, NextDripFloat01() * 360f);
                float sizeM = (0.42f + NextDripFloat01() * 0.43f) * safeScale;

                AcquireNextDripFifoSlot(
                    decalPos,
                    decalRot,
                    sizeM,
                    safeHold,
                    fadeSec,
                    floorRow: FloorBloodArchetypeRow.ChaoticScatterField);
                placed++;
            }

            return placed;
        }

        /// <summary>
        /// Projects a clean top-down URP ScreenSpace blood decal centered on a zombie corpse so fallen
        /// bodies and underlying floor tiles stain evenly with zero horizontal grazing smearing.
        /// </summary>
        public int SpawnCorpseBloodSplatter(
            Vector3 bodyWorldPos,
            Vector3 impactDirWorld,
            float radiusM = 0.72f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            Camera mainCam = Camera.main;
            if (mainCam != null && Vector3.SqrMagnitude(bodyWorldPos - mainCam.transform.position) < 0.75f * 0.75f)
                return -1;

            float safeRadius = (!float.IsNaN(radiusM) && !float.IsInfinity(radiusM) && radiusM > 0.1f)
                ? Mathf.Clamp(radiusM, 0.45f, 0.85f)
                : 0.72f;
            float sizeM = safeRadius * 2.0f;
            float safeHold = ResolveHoldDuration(holdDurationSec);
            float fadeSec = ResolveFadeDuration(fadeDurationSec);

            Quaternion topDownRot = Quaternion.LookRotation(Vector3.down, Vector3.forward)
                * Quaternion.Euler(0f, 0f, NextDripFloat01() * 360f);
            return AcquireNextDripFifoSlot(bodyWorldPos, topDownRot, sizeM, safeHold, fadeSec, CorpseProjectionDepthMeters);
        }

        /// <summary>
        /// Probes 2-segment parabolic ballistic trajectories from a wound spray event and enqueues
        /// delayed surface impacts matching exact airborne particle arrival times with zero GC.
        /// </summary>
        public int ScheduleBallisticBloodSpray(
            Vector3 originWorldPos,
            Vector3 primarySprayVelocity,
            int rayCount = 3,
            float severity01 = 0.65f,
            uint seed = 0u,
            float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec,
            bool isCastOffArc = false,
            bool isShotgunOrExplosive = false)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled || !_activeBudget.BallisticSplatterEnabled || rayCount <= 0)
                return 0;

            int maxRays = _qualityPreset == LightingQualityPreset.Low
                ? 1
                : BallisticBloodSplatterDomain.MaxRaysPerSprayEvent;
            int clampedRays = rayCount > maxRays ? maxRays : rayCount;
            float safeSev = (!float.IsNaN(severity01) && !float.IsInfinity(severity01))
                ? Mathf.Clamp01(severity01)
                : 0.65f;
            float safeHold = ResolveHoldDuration(holdDurationSec);
            float effectiveFade = ResolveFadeDuration(fadeDurationSec);

            uint resolvedSeed = seed != 0u ? seed : (_dripRngSeed + (uint)TotalBallisticImpactsScheduled + 1u);
            var originF3 = new Float3(originWorldPos.x, originWorldPos.y, originWorldPos.z);
            var velF3 = new Float3(primarySprayVelocity.x, primarySprayVelocity.y, primarySprayVelocity.z);
            int scheduled = 0;

            for (int r = 0; r < clampedRays; r++)
            {
                Float3 rayVel = BallisticBloodSplatterDomain.PerturbSprayVelocity(
                    velF3,
                    r,
                    clampedRays,
                    coneSpreadRad: 0.28f,
                    resolvedSeed);

                BallisticBloodSplatterDomain.BuildTwoSegmentArc(originF3, rayVel, out var seg1, out var seg2);

                Vector3 hitPos = default;
                Vector3 hitNormal = Vector3.up;
                float segStartTime = seg1.StartTimeSec;
                float segEndTime = seg1.EndTimeSec;
                float segDist = 0f;
                Vector3 probeStart = Vector3.zero;
                bool hit = false;

                Vector3 start1 = new Vector3(seg1.StartPos.X, seg1.StartPos.Y, seg1.StartPos.Z);
                Vector3 end1 = new Vector3(seg1.EndPos.X, seg1.EndPos.Y, seg1.EndPos.Z);
                Vector3 delta1 = end1 - start1;
                float rawDist1 = delta1.magnitude;
                if (rawDist1 > 0.001f)
                {
                    Vector3 dir1 = delta1 / rawDist1;
                    float clampedDist1 = Mathf.Min(rawDist1, BallisticBloodSplatterDomain.MaxBallisticWallRangeMeters);
                    float effectiveEnd1 = seg1.StartTimeSec + (seg1.EndTimeSec - seg1.StartTimeSec) * (clampedDist1 / rawDist1);
                    if (TryFindNonZombieSurface(start1, dir1, clampedDist1, out hitPos, out hitNormal))
                    {
                        hit = true;
                        probeStart = start1;
                        segDist = clampedDist1;
                        segStartTime = seg1.StartTimeSec;
                        segEndTime = effectiveEnd1;
                    }
                }

                if (!hit)
                {
                    Vector3 start2 = new Vector3(seg2.StartPos.X, seg2.StartPos.Y, seg2.StartPos.Z);
                    Vector3 end2 = new Vector3(seg2.EndPos.X, seg2.EndPos.Y, seg2.EndPos.Z);
                    Vector3 delta2 = end2 - start2;
                    float dist2 = delta2.magnitude;
                    if (dist2 > 0.001f)
                    {
                        Vector3 dir2 = delta2 / dist2;
                        if (TryFindNonZombieSurface(start2, dir2, dist2, out hitPos, out hitNormal))
                        {
                            hit = true;
                            probeStart = start2;
                            segDist = dist2;
                            segStartTime = seg2.StartTimeSec;
                            segEndTime = seg2.EndTimeSec;
                        }
                    }
                }

                if (!hit)
                    continue;

                float hitFraction = segDist > 1e-4f
                    ? Mathf.Clamp01(Vector3.Distance(probeStart, hitPos) / segDist)
                    : 0f;
                float arrivalDelay = BallisticBloodSplatterDomain.ComputeImpactArrivalDelaySec(
                    segStartTime,
                    segEndTime,
                    hitFraction);
                Float3 impactVelF3 = BallisticBloodSplatterDomain.EvaluateParabolicVelocity(rayVel, arrivalDelay);
                var impactVel = new Vector3(impactVelF3.X, impactVelF3.Y, impactVelF3.Z);
                var impactVelDir = impactVel.sqrMagnitude > 0.0001f
                    ? impactVel.normalized
                    : Vector3.down;

                BloodSurfaceKind surfaceKind = BallisticBloodSplatterDomain.ClassifySurface(hitNormal.y);
                float baseSizeM = Mathf.Lerp(0.34f, 0.76f, safeSev);
                float distanceFromWoundM = Vector3.Distance(originWorldPos, hitPos);

                EnqueuePendingImpact(
                    arrivalDelay,
                    hitPos,
                    hitNormal,
                    impactVelDir,
                    impactVel,
                    surfaceKind,
                    baseSizeM,
                    safeSev,
                    distanceFromWoundM,
                    isCastOffArc,
                    isShotgunOrExplosive,
                    safeHold,
                    effectiveFade);
                CoopArterialSprayPool.Instance?.EmitVisualBloodStreamDroplet(
                    originWorldPos,
                    new Vector3(rayVel.X, rayVel.Y, rayVel.Z),
                    Mathf.Lerp(0.65f, 0.95f, safeSev));
                scheduled++;
            }

            return scheduled;
        }

        /// <summary>
        /// Stamps a wounded bleed droplet or crawler drag smear onto solid floor beneath a zombie.
        /// Returns -1 without spawning if no floor exists below or Reduced Gore is enabled.
        /// </summary>
        public int SpawnBleedTrailMark(
            Vector3 zombieWorldPos,
            Vector3 moveDirWorld,
            bool isCrawlerDrag,
            float severity01,
            float lateralJitterSign = 0f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DripSplatterHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DripSplatterFadeSec)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled || !_activeBudget.BleedTrailsEnabled || _activeBudget.MaxBleedTrailDecals <= 0)
                return -1;

            Vector3 flatMove = new Vector3(moveDirWorld.x, 0f, moveDirWorld.z);
            if (flatMove.sqrMagnitude > 0.0001f)
                flatMove.Normalize();
            else
                flatMove = Vector3.forward;

            Vector3 lateralOffset = isCrawlerDrag
                ? Vector3.zero
                : Vector3.Cross(Vector3.up, flatMove) * (lateralJitterSign * 0.13f);

            Vector3 probeOrigin = zombieWorldPos + lateralOffset + Vector3.up * 0.45f;
            if (!TryFindNonZombieSurface(probeOrigin, Vector3.down, 2.2f, out Vector3 hitPos, out Vector3 hitNormal))
                return -1;

            float safeSev = (!float.IsNaN(severity01) && !float.IsInfinity(severity01))
                ? Mathf.Clamp01(severity01)
                : 0.65f;

            Quaternion rot;
            float width;
            float length;

            if (isCrawlerDrag)
            {
                Vector3 projectedMove = Vector3.ProjectOnPlane(flatMove, hitNormal);
                if (projectedMove.sqrMagnitude > 0.0001f)
                    projectedMove.Normalize();
                else
                    projectedMove = flatMove;

                rot = Quaternion.LookRotation(-hitNormal, projectedMove);
                width = Mathf.Lerp(0.32f, 0.44f, safeSev);
                length = width * Mathf.Lerp(1.85f, 2.35f, safeSev);
            }
            else
            {
                rot = Quaternion.LookRotation(-hitNormal, Vector3.forward)
                    * Quaternion.Euler(0f, 0f, NextDripFloat01() * 360f);
                float size = Mathf.Lerp(0.20f, 0.34f, safeSev);
                width = size;
                length = size * 1.15f;
            }

            int bleedCap = Mathf.Clamp(_activeBudget.MaxBleedTrailDecals, 1, BleedTrailDecalPoolCapacity);
            int slotIndex = _nextBleedTrailSlotIndex % bleedCap;
            _nextBleedTrailSlotIndex = (slotIndex + 1) % bleedCap;

            ref DecalSlot slot = ref _bleedTrails[slotIndex];
            if (!slot.Active)
                ActiveBleedTrailCount++;

            float safeHold = ResolveHoldDuration(holdDurationSec);
            float safeFade = ResolveFadeDuration(fadeDurationSec);

            FloorBloodArchetypeRow bleedRow = isCrawlerDrag
                ? FloorBloodArchetypeRow.CrawlerDragSmear
                : FloorBloodArchetypeRow.ChaoticScatterField;
            ForensicFloorSplatterPlan plan = ForensicBloodDistributionDomain.ResolveFloorSplatterPlan(
                bleedRow,
                ref _floorShuffleBag,
                NextOrganicSeed());

            slot.Active = true;
            slot.IsExpanding = false;
            slot.IsAccumulating = false;
            slot.IsFloorPool = false;
            slot.AgeSec = 0f;
            slot.HoldDurationSec = safeHold;
            slot.FadeDurationSec = safeFade > 0.05f ? safeFade : 1.0f;
            slot.BaseFadeFactor = DefaultBaseFadeFactor;
            slot.ProjectionDepthM = DecalProjectionDepthMeters;
            slot.OvalAspectY = 1.0f;
            slot.TileIndex = plan.TileIndex;
            slot.MirrorHorizontal = plan.MirrorHorizontal;
            slot.OrganicSeedOffset = plan.OrganicSeedOffset;

            slot.Tr.SetPositionAndRotation(hitPos + hitNormal * 0.02f, rot);
            if (slot.Projector != null)
            {
                slot.Projector.pivot = Vector3.zero;
                slot.Projector.startAngleFade = DecalStartAngleFadeDeg;
                slot.Projector.endAngleFade = DecalEndAngleFadeDeg;
                slot.Projector.size = new Vector3(width, length, DecalProjectionDepthMeters);
                slot.Projector.fadeFactor = slot.BaseFadeFactor;
                Vector4 st = CoopBloodAssetLibrary.ComputeTileST(
                    plan.TileIndex,
                    CoopBloodAssetLibrary.AtlasColumns,
                    CoopBloodAssetLibrary.AtlasRows,
                    plan.MirrorHorizontal);
                slot.Projector.uvScale = new Vector2(st.x, st.y);
                slot.Projector.uvBias = new Vector2(st.z, st.w);
                slot.Projector.enabled = true;
            }
            if (_hasForensicShaderProps && slot.SlotMaterial != null)
            {
                slot.SlotMaterial.SetFloat(AtlasGridSizeId, 4.0f);
                slot.SlotMaterial.SetFloat(OrganicSeedOffsetId, plan.OrganicSeedOffset);
            }
            slot.Go.SetActive(true);

            LastBleedTrailSlotIndex = slotIndex;
            TotalBleedTrailsPlaced++;
            return slotIndex;
        }

        public void StepPools(float dt)
        {
            _lastManualFrame = Time.frameCount;
            if (!_prewarmed || (ActiveDecalCount <= 0 && ActiveDripDecalCount <= 0 && ActiveWallDripCount <= 0 && ActiveBleedTrailCount <= 0 && ActivePendingImpactCount <= 0))
                return;

            float clampedDt = VisceralBloodPersistenceDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            if (ActivePendingImpactCount > 0)
                StepPendingImpacts(clampedDt);

            if (ActiveDecalCount > 0)
            {
                for (int i = 0; i < DecalPoolCapacity; i++)
                {
                    ref DecalSlot slot = ref _decals[i];
                    if (!slot.Active)
                        continue;

                    slot.AgeSec += clampedDt;
                    float alpha01 = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(
                        slot.AgeSec,
                        slot.HoldDurationSec,
                        slot.FadeDurationSec);

                    if (alpha01 <= 0.0001f)
                    {
                        DeactivateSlot(ref slot, isDripPool: false);
                        continue;
                    }

                    if (slot.IsExpanding)
                    {
                        slot.ExpandElapsedSec += clampedDt;
                        float radius = GoreAudioVfxDomain.EvaluateBloodPoolRadius(
                            slot.ExpandElapsedSec,
                            slot.ExpandDurationSec,
                            slot.MinRadiusM,
                            slot.MaxRadiusM);

                        slot.CurrentRadiusM = radius;
                        if (slot.Projector != null)
                        {
                            float diameter = radius * 2.0f;
                            float aspectY = slot.OvalAspectY > 0.1f ? slot.OvalAspectY : 1.0f;
                            float depth = slot.ProjectionDepthM > 0.1f ? slot.ProjectionDepthM : DecalProjectionDepthMeters;
                            slot.Projector.pivot = Vector3.zero;
                            slot.Projector.size = new Vector3(diameter, diameter * aspectY, depth);
                        }

                        if (slot.ExpandElapsedSec >= slot.ExpandDurationSec)
                            slot.IsExpanding = false;
                    }
                    else if (slot.IsAccumulating)
                    {
                        float nextRadius = Mathf.MoveTowards(
                            slot.CurrentRadiusM,
                            slot.MaxRadiusM,
                            PhysicsBloodStreamDomain.PoolGrowthRateMps * clampedDt);
                        slot.CurrentRadiusM = nextRadius;
                        if (slot.Projector != null)
                        {
                            float diameter = nextRadius * 2.0f;
                            float aspectY = slot.OvalAspectY > 0.1f ? slot.OvalAspectY : 1.0f;
                            float depth = slot.ProjectionDepthM > 0.1f ? slot.ProjectionDepthM : DecalProjectionDepthMeters;
                            slot.Projector.pivot = Vector3.zero;
                            slot.Projector.size = new Vector3(diameter, diameter * aspectY, depth);
                        }

                        if (Mathf.Abs(slot.MaxRadiusM - nextRadius) <= 0.001f)
                            slot.IsAccumulating = false;
                    }

                    float dry = BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(
                        slot.AgeSec,
                        slot.WetHoldSec,
                        slot.DryDurationSec);
                    slot.CurrentDryProgress = dry;
                    if (_hasWetDripShaderProps && slot.SlotMaterial != null
                        && (Mathf.Abs(dry - slot.LastAppliedDry) > MaterialFloatWriteEpsilon
                            || (dry >= 0.999f && slot.LastAppliedDry < 1.0f)))
                    {
                        slot.SlotMaterial.SetFloat(DryProgressId, dry);
                        slot.LastAppliedDry = dry;
                    }

                    if (slot.Projector != null)
                        slot.Projector.fadeFactor = slot.BaseFadeFactor * alpha01;
                }
            }

            if (ActiveDripDecalCount > 0)
            {
                for (int i = 0; i < DripDecalPoolCapacity; i++)
                {
                    ref DecalSlot slot = ref _dripDecals[i];
                    if (!slot.Active)
                        continue;

                    slot.AgeSec += clampedDt;
                    float alpha01 = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(
                        slot.AgeSec,
                        slot.HoldDurationSec,
                        slot.FadeDurationSec);

                    if (alpha01 <= 0.0001f)
                    {
                        DeactivateSlot(ref slot, isDripPool: true);
                        continue;
                    }

                    if (slot.Projector != null)
                        slot.Projector.fadeFactor = slot.BaseFadeFactor * alpha01;
                }
            }

            if (ActiveWallDripCount > 0)
            {
                for (int i = 0; i < WallDripDecalPoolCapacity; i++)
                {
                    ref WallDripSlot slot = ref _wallDrips[i];
                    if (!slot.Active)
                        continue;

                    slot.AgeSec += clampedDt;
                    float alpha01 = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(
                        slot.AgeSec,
                        slot.HoldDurationSec,
                        slot.FadeDurationSec);

                    if (alpha01 <= 0.0001f)
                    {
                        DeactivateWallDripSlot(ref slot);
                        continue;
                    }

                    float drip = BloodDripAndCoagulationDomain.EvaluateGravityDripProgress01(
                        slot.AgeSec,
                        slot.DripDurationSec);
                    slot.CurrentDripProgress = drip;

                    float dry = BloodDripAndCoagulationDomain.EvaluateCoagulationDryProgress01(
                        slot.AgeSec,
                        slot.WetHoldSec,
                        slot.DryDurationSec);
                    slot.CurrentDryProgress = dry;

                    if (_hasWetDripShaderProps && slot.SlotMaterial != null)
                    {
                        if (Mathf.Abs(drip - slot.LastAppliedDrip) > MaterialFloatWriteEpsilon
                            || (drip >= 0.999f && slot.LastAppliedDrip < 1.0f))
                        {
                            slot.SlotMaterial.SetFloat(DripProgressId, drip);
                            slot.LastAppliedDrip = drip;
                        }

                        if (Mathf.Abs(dry - slot.LastAppliedDry) > MaterialFloatWriteEpsilon
                            || (dry >= 0.999f && slot.LastAppliedDry < 1.0f))
                        {
                            slot.SlotMaterial.SetFloat(DryProgressId, dry);
                            slot.LastAppliedDry = dry;
                        }
                    }

                    if (slot.HasFloorBelow
                        && BloodDripAndCoagulationDomain.ShouldSpawnWallBasePuddle(
                            slot.HeightAboveFloorM,
                            drip,
                            slot.WallBasePuddleSpawned))
                    {
                        slot.WallBasePuddleSpawned = true;
                        TotalWallBasePuddlesSpawned++;
                        Quaternion puddleRot = Quaternion.LookRotation(-slot.FloorPuddleNormal, Vector3.forward)
                            * Quaternion.Euler(0f, 0f, NextDripFloat01() * 360f);
                        float puddleSize = 0.42f + NextDripFloat01() * 0.18f;
                        AcquireNextDripFifoSlot(
                            slot.FloorPuddlePos + slot.FloorPuddleNormal * 0.025f,
                            puddleRot,
                            puddleSize,
                            slot.HoldDurationSec,
                            slot.FadeDurationSec);
                    }

                    if (slot.Projector != null)
                        slot.Projector.fadeFactor = slot.BaseFadeFactor * alpha01;
                }
            }

            if (ActiveBleedTrailCount > 0)
            {
                for (int i = 0; i < BleedTrailDecalPoolCapacity; i++)
                {
                    ref DecalSlot slot = ref _bleedTrails[i];
                    if (!slot.Active)
                        continue;

                    slot.AgeSec += clampedDt;
                    float alpha01 = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(
                        slot.AgeSec,
                        slot.HoldDurationSec,
                        slot.FadeDurationSec);

                    if (alpha01 <= 0.0001f)
                    {
                        DeactivateBleedTrailSlot(ref slot);
                        continue;
                    }

                    if (slot.Projector != null)
                        slot.Projector.fadeFactor = slot.BaseFadeFactor * alpha01;
                }
            }
        }

        public DecalProjector GetBleedTrailProjector(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= BleedTrailDecalPoolCapacity)
                return null;
            return _bleedTrails[slotIndex].Projector;
        }

        public DecalProjector GetDecalProjector(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DecalPoolCapacity)
                return null;
            return _decals[slotIndex].Projector;
        }

        public DecalProjector GetDripDecalProjector(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DripDecalPoolCapacity)
                return null;
            return _dripDecals[slotIndex].Projector;
        }

        public DecalProjector GetWallDripProjector(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= WallDripDecalPoolCapacity)
                return null;
            return _wallDrips[slotIndex].Projector;
        }

        public float GetWallDripProgress(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= WallDripDecalPoolCapacity || !_wallDrips[slotIndex].Active)
                return 0f;
            return _wallDrips[slotIndex].CurrentDripProgress;
        }

        public float GetSlotDryProgress(int slotIndex, bool isWallDrip)
        {
            if (!_prewarmed || slotIndex < 0)
                return 0f;

            if (isWallDrip)
            {
                if (slotIndex >= WallDripDecalPoolCapacity || !_wallDrips[slotIndex].Active)
                    return 0f;
                return _wallDrips[slotIndex].CurrentDryProgress;
            }

            if (slotIndex >= DecalPoolCapacity || !_decals[slotIndex].Active)
                return 0f;
            return _decals[slotIndex].CurrentDryProgress;
        }

        public Material GetWallDripMaterial(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= WallDripDecalPoolCapacity)
                return null;
            return _wallDrips[slotIndex].SlotMaterial;
        }

        public Material GetDecalMaterial(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DecalPoolCapacity)
                return null;
            return _decals[slotIndex].SlotMaterial;
        }

        public Material GetDripDecalMaterial(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DripDecalPoolCapacity)
                return null;
            return _dripDecals[slotIndex].SlotMaterial;
        }

        public Material GetBleedTrailMaterial(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= BleedTrailDecalPoolCapacity)
                return null;
            return _bleedTrails[slotIndex].SlotMaterial;
        }

        public int GetWallDripTileIndex(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= WallDripDecalPoolCapacity)
                return -1;
            return _wallDrips[slotIndex].TileIndex;
        }

        public int GetDecalTileIndex(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DecalPoolCapacity)
                return -1;
            return _decals[slotIndex].TileIndex;
        }

        public int GetDripDecalTileIndex(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DripDecalPoolCapacity)
                return -1;
            return _dripDecals[slotIndex].TileIndex;
        }

        public int GetBleedTrailTileIndex(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= BleedTrailDecalPoolCapacity)
                return -1;
            return _bleedTrails[slotIndex].TileIndex;
        }

        public float GetWallDripMaxReach(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= WallDripDecalPoolCapacity || !_wallDrips[slotIndex].Active)
                return 0f;
            return _wallDrips[slotIndex].DripMaxReach01;
        }

        public float GetWallDripVelocitySkew(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= WallDripDecalPoolCapacity || !_wallDrips[slotIndex].Active)
                return 0f;
            return _wallDrips[slotIndex].VelocitySkew;
        }

        public float GetSlotRadius(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DecalPoolCapacity || !_decals[slotIndex].Active)
                return 0f;
            return _decals[slotIndex].CurrentRadiusM;
        }

        public float GetDecalHoldDurationSec(int slotIndex, bool isDripPool)
        {
            if (!_prewarmed || slotIndex < 0)
                return 0f;
            if (isDripPool)
            {
                if (slotIndex >= DripDecalPoolCapacity || !_dripDecals[slotIndex].Active)
                    return 0f;
                return _dripDecals[slotIndex].HoldDurationSec;
            }
            if (slotIndex >= DecalPoolCapacity || !_decals[slotIndex].Active)
                return 0f;
            return _decals[slotIndex].HoldDurationSec;
        }

        public void ClearAll()
        {
            if (!_prewarmed)
                return;

            for (int i = 0; i < DecalPoolCapacity; i++)
            {
                ref DecalSlot slot = ref _decals[i];
                slot.Active = false;
                slot.IsExpanding = false;
                slot.IsAccumulating = false;
                slot.IsFloorPool = false;
                slot.AgeSec = 0f;
                slot.ExpandElapsedSec = 0f;
                slot.CurrentRadiusM = 0f;
                slot.CurrentDryProgress = 0f;
                slot.LastAppliedDry = 0f;
                if (slot.Projector != null)
                    slot.Projector.enabled = false;
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            for (int i = 0; i < DripDecalPoolCapacity; i++)
            {
                ref DecalSlot slot = ref _dripDecals[i];
                slot.Active = false;
                slot.IsExpanding = false;
                slot.IsAccumulating = false;
                slot.IsFloorPool = false;
                slot.AgeSec = 0f;
                slot.ExpandElapsedSec = 0f;
                slot.CurrentRadiusM = 0f;
                if (slot.Projector != null)
                    slot.Projector.enabled = false;
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            for (int i = 0; i < WallDripDecalPoolCapacity; i++)
            {
                ref WallDripSlot slot = ref _wallDrips[i];
                slot.Active = false;
                slot.AgeSec = 0f;
                slot.CurrentDripProgress = 0f;
                slot.LastAppliedDrip = 0f;
                slot.CurrentDryProgress = 0f;
                slot.LastAppliedDry = 0f;
                slot.HasFloorBelow = false;
                slot.WallBasePuddleSpawned = false;
                slot.HeightAboveFloorM = 0f;
                if (slot.Projector != null)
                    slot.Projector.enabled = false;
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            for (int i = 0; i < BleedTrailDecalPoolCapacity; i++)
            {
                ref DecalSlot slot = ref _bleedTrails[i];
                slot.Active = false;
                slot.AgeSec = 0f;
                if (slot.Projector != null)
                    slot.Projector.enabled = false;
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            for (int i = 0; i < PendingImpactQueueCapacity; i++)
                _pendingImpacts[i].Active = false;

            ActiveDecalCount = 0;
            ActiveDripDecalCount = 0;
            ActiveWallDripCount = 0;
            ActiveBleedTrailCount = 0;
            ActivePendingImpactCount = 0;
            LastDecalSlotIndex = -1;
            LastDripDecalSlotIndex = -1;
            LastWallDripSlotIndex = -1;
            LastBleedTrailSlotIndex = -1;
            _nextSlotIndex = 0;
            _nextDripSlotIndex = 0;
            _nextWallDripSlotIndex = 0;
            _nextBleedTrailSlotIndex = 0;
            _nextPendingImpactIndex = 0;
            _hasLastPhysicalWallDrip = false;
            _lastPhysicalWallDripTime = -10f;
        }

        private void EnqueuePendingImpact(
            float delaySec,
            Vector3 hitPos,
            Vector3 hitNormal,
            Vector3 impactVelocityDir,
            Vector3 impactVelocity,
            BloodSurfaceKind surfaceKind,
            float baseSizeM,
            float severity01,
            float distanceFromWoundM,
            bool isCastOffArc,
            bool isShotgunOrExplosive,
            float holdDurationSec,
            float fadeDurationSec)
        {
            int idx = _nextPendingImpactIndex;
            _nextPendingImpactIndex = (_nextPendingImpactIndex + 1) % PendingImpactQueueCapacity;

            ref PendingBallisticImpact slot = ref _pendingImpacts[idx];
            if (!slot.Active)
                ActivePendingImpactCount++;

            slot.Active = true;
            slot.RemainingDelaySec = delaySec;
            slot.HitPos = hitPos;
            slot.HitNormal = hitNormal;
            slot.ImpactVelocityDir = impactVelocityDir;
            slot.ImpactVelocity = impactVelocity;
            slot.SurfaceKind = surfaceKind;
            slot.BaseSizeM = baseSizeM;
            slot.Severity01 = severity01;
            slot.DistanceFromWoundM = distanceFromWoundM;
            slot.IsCastOffArc = isCastOffArc;
            slot.IsShotgunOrExplosive = isShotgunOrExplosive;
            slot.HoldDurationSec = holdDurationSec;
            slot.FadeDurationSec = fadeDurationSec;

            TotalBallisticImpactsScheduled++;
        }

        private void StepPendingImpacts(float dt)
        {
            for (int i = 0; i < PendingImpactQueueCapacity; i++)
            {
                ref PendingBallisticImpact slot = ref _pendingImpacts[i];
                if (!slot.Active)
                    continue;

                slot.RemainingDelaySec -= dt;
                if (slot.RemainingDelaySec > 0f)
                    continue;

                PendingBallisticImpact landed = slot;
                slot.Active = false;
                if (ActivePendingImpactCount > 0)
                    ActivePendingImpactCount--;
                TotalBallisticImpactsLanded++;

                BallisticObliqueStretch stretch = BallisticBloodSplatterDomain.ComputeObliqueStretch(
                    new Float3(landed.ImpactVelocityDir.x, landed.ImpactVelocityDir.y, landed.ImpactVelocityDir.z),
                    new Float3(landed.HitNormal.x, landed.HitNormal.y, landed.HitNormal.z),
                    landed.BaseSizeM);

                switch (landed.SurfaceKind)
                {
                    case BloodSurfaceKind.VerticalWall:
                    {
                        SpawnAnimatedWallDrip(
                            landed.HitPos,
                            landed.HitNormal,
                            widthMeters: stretch.WidthMeters * 1.15f,
                            severity01: landed.Severity01,
                            holdDurationSec: landed.HoldDurationSec,
                            fadeDurationSec: landed.FadeDurationSec,
                            incomingVelocity: landed.ImpactVelocity,
                            distanceFromWoundM: landed.DistanceFromWoundM,
                            isCastOffArc: landed.IsCastOffArc,
                            isShotgunOrExplosive: landed.IsShotgunOrExplosive);
                        break;
                    }

                    case BloodSurfaceKind.Ceiling:
                    {
                        float stainSize = Mathf.Min(0.45f, landed.BaseSizeM * 0.85f);
                        Quaternion ceilRot = Quaternion.LookRotation(-landed.HitNormal, Vector3.forward)
                            * Quaternion.Euler(0f, 0f, NextDripFloat01() * 360f);
                        AcquireNextDripFifoSlot(
                            landed.HitPos + landed.HitNormal * 0.02f,
                            ceilRot,
                            stainSize,
                            landed.HoldDurationSec,
                            landed.FadeDurationSec,
                            floorRow: FloorBloodArchetypeRow.ChaoticScatterField);

                        if (TryFindNonZombieSurface(
                            landed.HitPos + landed.HitNormal * 0.08f,
                            Vector3.down,
                            5.0f,
                            out Vector3 dropPos,
                            out Vector3 dropNorm))
                        {
                            EnqueuePendingImpact(
                                0.28f,
                                dropPos,
                                dropNorm,
                                Vector3.down,
                                Vector3.down * 2.5f,
                                BloodSurfaceKind.Floor,
                                landed.BaseSizeM * 0.65f,
                                Mathf.Min(0.45f, landed.Severity01),
                                landed.DistanceFromWoundM + 1.0f,
                                isCastOffArc: false,
                                isShotgunOrExplosive: false,
                                landed.HoldDurationSec,
                                landed.FadeDurationSec);
                        }
                        break;
                    }

                    case BloodSurfaceKind.Floor:
                    default:
                    {
                        Vector3 planarDir = Vector3.ProjectOnPlane(landed.ImpactVelocityDir, landed.HitNormal);
                        Vector3 upRef = planarDir.sqrMagnitude > 0.0001f ? planarDir.normalized : Vector3.forward;
                        Quaternion floorRot = Quaternion.LookRotation(-landed.HitNormal, upRef);
                        Vector3 pos = landed.HitPos + landed.HitNormal * 0.022f;

                        float w = Mathf.Min(stretch.WidthMeters, 0.30f);
                        float l = Mathf.Min(stretch.LengthMeters, 0.46f);
                        if (stretch.LengthMeters > stretch.WidthMeters && l <= w)
                            l = Mathf.Min(w * (stretch.LengthMeters / Mathf.Max(0.05f, stretch.WidthMeters)), 0.56f);

                        int dIdx = AcquireNextDripFifoSlot(
                            pos,
                            floorRot,
                            w,
                            landed.HoldDurationSec,
                            landed.FadeDurationSec,
                            floorRow: FloorBloodArchetypeRow.DirectionalCometSpray);
                        if (dIdx >= 0 && _dripDecals[dIdx].Projector != null)
                        {
                            _dripDecals[dIdx].Projector.size = new Vector3(
                                w,
                                l,
                                DecalProjectionDepthMeters);
                        }
                        break;
                    }
                }
            }
        }

        private int AcquireNextFifoSlot(
            Vector3 worldPos,
            Quaternion worldRot,
            float minRadiusM,
            float maxRadiusM,
            float expandDurationSec,
            float holdDurationSec,
            float fadeDurationSec,
            bool isExpanding,
            FloorBloodArchetypeRow floorRow = FloorBloodArchetypeRow.ChaoticScatterField)
        {
            int primaryCap = Mathf.Clamp(_activeBudget.MaxPrimaryDecals, 0, DecalPoolCapacity);
            if (primaryCap <= 0)
                return -1;

            int slotIndex = _nextSlotIndex % primaryCap;
            _nextSlotIndex = (slotIndex + 1) % primaryCap;

            ref DecalSlot slot = ref _decals[slotIndex];
            if (!slot.Active)
                ActiveDecalCount++;

            float safeHold = ResolveHoldDuration(holdDurationSec);
            float safeFade = ResolveFadeDuration(fadeDurationSec);

            ForensicFloorSplatterPlan plan = ForensicBloodDistributionDomain.ResolveFloorSplatterPlan(
                floorRow,
                ref _floorShuffleBag,
                NextOrganicSeed());

            slot.Active = true;
            slot.IsExpanding = isExpanding;
            slot.IsAccumulating = false;
            slot.IsFloorPool = false;
            slot.AgeSec = 0f;
            slot.HoldDurationSec = safeHold;
            slot.FadeDurationSec = safeFade;
            slot.BaseFadeFactor = DefaultBaseFadeFactor;
            slot.ExpandElapsedSec = 0f;
            slot.ExpandDurationSec = expandDurationSec;
            slot.MinRadiusM = minRadiusM;
            slot.MaxRadiusM = maxRadiusM;
            slot.CurrentRadiusM = minRadiusM;
            slot.ProjectionDepthM = DecalProjectionDepthMeters;
            slot.WetHoldSec = BloodDripAndCoagulationDomain.DefaultWetHoldBeforeDryingSec;
            slot.DryDurationSec = BloodDripAndCoagulationDomain.DefaultCoagulationDurationSec;
            slot.CurrentDryProgress = 0f;
            slot.LastAppliedDry = 0f;
            slot.OvalAspectY = floorRow == FloorBloodArchetypeRow.ExpandingCorpsePool ? plan.AspectRatioX : 1.0f;
            slot.TileIndex = plan.TileIndex;
            slot.MirrorHorizontal = plan.MirrorHorizontal;
            slot.OrganicSeedOffset = plan.OrganicSeedOffset;

            if (_hasWetDripShaderProps && slot.SlotMaterial != null)
            {
                slot.SlotMaterial.SetFloat(DryProgressId, 0.0f);
                if (_hasForensicShaderProps)
                {
                    slot.SlotMaterial.SetFloat(AtlasGridSizeId, 4.0f);
                    slot.SlotMaterial.SetFloat(OrganicSeedOffsetId, plan.OrganicSeedOffset);
                }
            }

            slot.Tr.SetPositionAndRotation(worldPos, worldRot);
            if (slot.Projector != null)
            {
                float diameter = minRadiusM * 2.0f;
                slot.Projector.pivot = Vector3.zero;
                slot.Projector.startAngleFade = DecalStartAngleFadeDeg;
                slot.Projector.endAngleFade = DecalEndAngleFadeDeg;
                slot.Projector.size = new Vector3(diameter, diameter * slot.OvalAspectY, DecalProjectionDepthMeters);
                slot.Projector.fadeFactor = slot.BaseFadeFactor;
                Vector4 st = CoopBloodAssetLibrary.ComputeTileST(
                    plan.TileIndex,
                    CoopBloodAssetLibrary.AtlasColumns,
                    CoopBloodAssetLibrary.AtlasRows,
                    plan.MirrorHorizontal);
                slot.Projector.uvScale = new Vector2(st.x, st.y);
                slot.Projector.uvBias = new Vector2(st.z, st.w);
                slot.Projector.enabled = true;
            }
            slot.Go.SetActive(true);

            LastDecalSlotIndex = slotIndex;
            TotalDecalsPlaced++;
            return slotIndex;
        }

        private int AcquireNextDripFifoSlot(
            Vector3 worldPos,
            Quaternion worldRot,
            float sizeM,
            float holdDurationSec,
            float fadeDurationSec,
            float projectionDepthM = DecalProjectionDepthMeters,
            FloorBloodArchetypeRow floorRow = FloorBloodArchetypeRow.ChaoticScatterField)
        {
            int dripCap = Mathf.Clamp(_activeBudget.MaxDripDecals, 0, DripDecalPoolCapacity);
            if (dripCap <= 0)
                return -1;

            int slotIndex = _nextDripSlotIndex % dripCap;
            _nextDripSlotIndex = (slotIndex + 1) % dripCap;

            ref DecalSlot slot = ref _dripDecals[slotIndex];
            if (!slot.Active)
                ActiveDripDecalCount++;

            ForensicFloorSplatterPlan plan = ForensicBloodDistributionDomain.ResolveFloorSplatterPlan(
                floorRow,
                ref _floorShuffleBag,
                NextOrganicSeed());

            slot.Active = true;
            slot.IsExpanding = false;
            slot.AgeSec = 0f;
            slot.HoldDurationSec = ResolveHoldDuration(holdDurationSec);
            slot.FadeDurationSec = ResolveFadeDuration(fadeDurationSec);
            slot.BaseFadeFactor = DefaultBaseFadeFactor;
            slot.ExpandElapsedSec = 0f;
            slot.ExpandDurationSec = 0f;
            slot.MinRadiusM = sizeM * 0.5f;
            slot.MaxRadiusM = sizeM * 0.5f;
            slot.CurrentRadiusM = sizeM * 0.5f;
            slot.ProjectionDepthM = projectionDepthM;
            slot.OvalAspectY = 1.0f;
            slot.TileIndex = plan.TileIndex;
            slot.MirrorHorizontal = plan.MirrorHorizontal;
            slot.OrganicSeedOffset = plan.OrganicSeedOffset;

            if (_hasForensicShaderProps && slot.SlotMaterial != null)
            {
                slot.SlotMaterial.SetFloat(AtlasGridSizeId, 4.0f);
                slot.SlotMaterial.SetFloat(OrganicSeedOffsetId, plan.OrganicSeedOffset);
            }

            slot.Tr.SetPositionAndRotation(worldPos, worldRot);
            if (slot.Projector != null)
            {
                slot.Projector.pivot = Vector3.zero;
                slot.Projector.startAngleFade = DecalStartAngleFadeDeg;
                slot.Projector.endAngleFade = DecalEndAngleFadeDeg;
                slot.Projector.size = new Vector3(sizeM, sizeM, projectionDepthM);
                slot.Projector.fadeFactor = slot.BaseFadeFactor;
                Vector4 st = CoopBloodAssetLibrary.ComputeTileST(
                    plan.TileIndex,
                    CoopBloodAssetLibrary.AtlasColumns,
                    CoopBloodAssetLibrary.AtlasRows,
                    plan.MirrorHorizontal);
                slot.Projector.uvScale = new Vector2(st.x, st.y);
                slot.Projector.uvBias = new Vector2(st.z, st.w);
                slot.Projector.enabled = true;
            }
            slot.Go.SetActive(true);

            LastDripDecalSlotIndex = slotIndex;
            TotalDripDecalsPlaced++;
            return slotIndex;
        }

        private void DeactivateSlot(ref DecalSlot slot, bool isDripPool)
        {
            slot.Active = false;
            slot.IsExpanding = false;
            slot.IsAccumulating = false;
            slot.IsFloorPool = false;
            slot.AgeSec = 0f;
            if (slot.Projector != null)
                slot.Projector.enabled = false;
            if (slot.Go != null)
                slot.Go.SetActive(false);

            if (isDripPool)
            {
                if (ActiveDripDecalCount > 0)
                    ActiveDripDecalCount--;
            }
            else
            {
                if (ActiveDecalCount > 0)
                    ActiveDecalCount--;
            }
        }

        private void DeactivateWallDripSlot(ref WallDripSlot slot)
        {
            slot.Active = false;
            slot.AgeSec = 0f;
            slot.HasFloorBelow = false;
            slot.WallBasePuddleSpawned = false;
            slot.HeightAboveFloorM = 0f;
            if (slot.Projector != null)
                slot.Projector.enabled = false;
            if (slot.Go != null)
                slot.Go.SetActive(false);
            if (ActiveWallDripCount > 0)
                ActiveWallDripCount--;
        }

        private void DeactivateBleedTrailSlot(ref DecalSlot slot)
        {
            slot.Active = false;
            slot.AgeSec = 0f;
            if (slot.Projector != null)
                slot.Projector.enabled = false;
            if (slot.Go != null)
                slot.Go.SetActive(false);
            if (ActiveBleedTrailCount > 0)
                ActiveBleedTrailCount--;
        }

        private bool TryFindNonZombieSurface(
            Vector3 origin,
            Vector3 dir,
            float maxDistance,
            out Vector3 hitPos,
            out Vector3 hitNormal)
        {
            int count = Physics.RaycastNonAlloc(
                origin,
                dir,
                _rayHits,
                maxDistance,
                _surfaceLayerMask,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            hitPos = default;
            hitNormal = Vector3.up;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                Collider col = _rayHits[i].collider;
                if (col == null || col.isTrigger)
                    continue;
                if (col.GetComponentInParent<CoopZombieAgent>() != null || col.TryGetComponent<CoopZombieHitbox>(out _))
                    continue;

                if (_rayHits[i].distance < bestDist)
                {
                    bestDist = _rayHits[i].distance;
                    hitPos = _rayHits[i].point;
                    hitNormal = _rayHits[i].normal;
                    found = true;
                }
            }

            return found;
        }

        private uint NextOrganicSeed()
        {
            _organicSeedCounter++;
            return BloodSplatterKinematicsDomain.MixSeed(_dripRngSeed ^ _organicSeedCounter, (int)_organicSeedCounter);
        }

        private float NextDripFloat01()
        {
            _dripRngSeed ^= _dripRngSeed << 13;
            _dripRngSeed ^= _dripRngSeed >> 17;
            _dripRngSeed ^= _dripRngSeed << 5;
            return (_dripRngSeed & 0xFFFFu) / 65535.0f;
        }

        private void HandleReducedGoreChanged(bool reduced)
        {
            if (reduced)
                ClearAll();
        }

        private void BuildDecalMaterials()
        {
            Texture2D loadedFloorAtlas = CoopBloodAssetLibrary.GetFloorDecalAtlas4x4();
            if (loadedFloorAtlas != null)
            {
                _decalTex = null;
                _dripDecalTex = null;
            }
            else
            {
                _decalTex = BuildPoolSplatterTexture(128, "SGore03_BloodPoolTex", isDripCluster: false);
                _dripDecalTex = BuildPoolSplatterTexture(128, "Visceral_BloodDripClusterTex", isDripCluster: true);
            }

            Texture2D poolTex = loadedFloorAtlas != null ? loadedFloorAtlas : _decalTex;
            Texture2D dripTex = loadedFloorAtlas != null ? loadedFloorAtlas : _dripDecalTex;
            _decalMaterial = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(
                "SGore03_ExpandingWetBloodDecal",
                isWallDrip: false,
                fallbackTex: poolTex);
            _dripDecalMaterial = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(
                "Visceral_GroundBloodDripDecal",
                isWallDrip: false,
                fallbackTex: dripTex);
            _hasWetDripShaderProps = _decalMaterial != null
                && _decalMaterial.HasProperty(DryProgressId)
                && _decalMaterial.HasProperty(DripProgressId)
                && _decalMaterial.HasProperty(EnableWallDripId);
            _hasForensicShaderProps = _decalMaterial != null
                && _decalMaterial.HasProperty(AtlasGridSizeId)
                && _decalMaterial.HasProperty(DripMaxReachId)
                && _decalMaterial.HasProperty(VelocitySkewId)
                && _decalMaterial.HasProperty(OrganicSeedOffsetId);
        }

        private static Texture2D BuildPoolSplatterTexture(int size, string texName, bool isDripCluster)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = texName,
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x - half) / half;
                    float ny = (y - half) / half;
                    float r = Mathf.Sqrt(nx * nx + ny * ny);
                    float angle = Mathf.Atan2(ny, nx);

                    float alpha;
                    if (!isDripCluster)
                    {
                        float edge = 0.56f
                            + 0.14f * Mathf.Sin(angle * 5f + 0.4f)
                            + 0.09f * Mathf.Cos(angle * 3f)
                            + 0.05f * Mathf.Sin(angle * 9f);
                        alpha = r < edge ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1.0f - (r / edge)) * 1.35f)) : 0f;
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, 0.62f, 0.34f, 0.11f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, -0.58f, 0.42f, 0.10f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, 0.45f, -0.62f, 0.12f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, -0.52f, -0.55f, 0.09f));
                    }
                    else
                    {
                        alpha = SplatterDrop(nx, ny, 0.04f, 0.06f, 0.32f);
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, -0.36f, 0.28f, 0.20f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, 0.42f, 0.18f, 0.16f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, -0.22f, -0.38f, 0.18f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, 0.32f, -0.34f, 0.14f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, -0.60f, -0.06f, 0.11f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, 0.58f, -0.14f, 0.10f));
                        alpha = Mathf.Max(alpha, SplatterDrop(nx, ny, 0.05f, 0.58f, 0.12f));
                    }

                    // Deep crimson core transitioning to bright wet arterial rim so dark rooms show clear red blood.
                    float coreT = Mathf.Clamp01(r / 0.55f);
                    float red = Mathf.Lerp(0.46f, 0.78f, coreT);
                    float green = Mathf.Lerp(0.014f, 0.042f, coreT);
                    float blue = Mathf.Lerp(0.018f, 0.044f, coreT);
                    tex.SetPixel(x, y, new Color(red, green, blue, Mathf.Clamp01(alpha)));
                }
            }
            tex.Apply();
            return tex;
        }

        private static float SplatterDrop(float nx, float ny, float cx, float cy, float radius)
        {
            float dx = nx - cx;
            float dy = ny - cy;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            return r < radius ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1.0f - (r / radius)) * 1.4f)) : 0f;
        }

        private void CleanupAssets()
        {
            for (int i = 0; i < DecalPoolCapacity; i++)
                DestroyUnityObj(ref _decals[i].SlotMaterial);
            for (int i = 0; i < DripDecalPoolCapacity; i++)
                DestroyUnityObj(ref _dripDecals[i].SlotMaterial);
            for (int i = 0; i < WallDripDecalPoolCapacity; i++)
                DestroyUnityObj(ref _wallDrips[i].SlotMaterial);
            for (int i = 0; i < BleedTrailDecalPoolCapacity; i++)
                DestroyUnityObj(ref _bleedTrails[i].SlotMaterial);

            DestroyUnityObj(ref _decalMaterial);
            DestroyUnityObj(ref _dripDecalMaterial);
            DestroyUnityObj(ref _decalTex);
            DestroyUnityObj(ref _dripDecalTex);
            _hasWetDripShaderProps = false;
            _hasForensicShaderProps = false;
            _prewarmed = false;
        }

        private static void DestroyUnityObj<T>(ref T obj) where T : Object
        {
            if (obj == null)
                return;
            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
            obj = null;
        }
    }
}
