using System;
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
    public sealed class CoopVfxPoolManager : MonoBehaviour, ICoopShotFeedbackSink
    {
        public const int MaxCasings = BalanceCatalog.VfxCasingPoolCap;
        public const int MaxMuzzleTracers = BalanceCatalog.VfxMuzzleTracerPoolCap;
        public const int MaxSparkBursts = BalanceCatalog.VfxSparkBurstPoolCap;
        public const int MaxBloodImpacts = BalanceCatalog.VfxBloodBurstPoolCap;
        public const int MaxBloodDecals = BalanceCatalog.VfxBloodDecalPoolCap;
        public const int MaxSeveredLimbs = BalanceCatalog.VfxSeveredLimbPoolCap;
        public const int ExplosionPoolCapacity = 4;

        private const int VfxLayer = 2; // Ignore Raycast
        private const int ProbeLayerMask = ~((1 << 2) | (1 << 29));
        private const float CasingLifetimeSeconds = 2.5f;
        private const float MuzzleFlashDurationSeconds = 0.045f;
        private const float TracerDurationSeconds = 0.060f;
        private const float SparkDurationSeconds = 0.35f;
        private const float BloodBurstDurationSeconds = 2.0f;
        private const float DustBurstDurationSeconds = 0.45f;
        private const float BloodDecalDurationSeconds = 12.0f;
        private const float SeveredLimbDurationSeconds = 12.0f;
        private const float ExplosionDurationSeconds = 0.38f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static readonly Color BrassTracerColor = new Color(1.000f, 0.820f, 0.420f, 1.0f);
        private static readonly Color Tier1MagentaColor = new Color(0.753f, 0.267f, 0.898f, 1.0f); // #C044E5
        private static readonly Color Tier2BrightMagentaColor = new Color(0.950f, 0.350f, 1.000f, 1.0f);
        private static readonly Color Tier3OverdriveColor = new Color(0.550f, 0.720f, 1.000f, 1.0f);
        private static readonly Color ArcElectricCyanColor = new Color(0.180f, 0.860f, 1.000f, 1.0f);
        private static readonly Color ArmorRicochetColor = new Color(1.000f, 0.620f, 0.160f, 1.0f);
        private static readonly Color ArmorRicochetCoreColor = new Color(1.000f, 0.900f, 0.650f, 1.0f);
        private static readonly Color EnvSparkColor = new Color(0.900f, 0.800f, 0.580f, 1.0f);
        private static readonly Color CrimsonBloodColor = new Color(0.680f, 0.040f, 0.050f, 0.95f);
        private static readonly Color ReducedGoreDustColor = new Color(0.360f, 0.340f, 0.320f, 0.85f);
        private static readonly Color BloodDecalBaseColor = new Color(0.780f, 0.070f, 0.070f, 0.92f);
        private static readonly Color ExplosionFlashBaseColor = new Color(1.000f, 0.720f, 0.250f, 0.90f);
        private static readonly Color ExplosionRingBaseColor = new Color(0.950f, 0.820f, 0.450f, 0.85f);
        private static readonly Color IncendiaryFlameColor = new Color(1.000f, 0.420f, 0.080f, 1.0f);
        private static readonly Color CryoFrostColor = new Color(0.450f, 0.880f, 1.000f, 1.0f);
        private static readonly Color ArmorShredSparkColor = new Color(0.950f, 0.820f, 0.300f, 1.0f);

        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        private sealed class CasingSlot
        {
            public GameObject Root;
            public Transform Transform;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock Block;
            public Vector3 Velocity;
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

        private readonly RaycastHit[] _casingHits = new RaycastHit[4];
        private readonly RaycastHit[] _decalProbes = new RaycastHit[8];

        private Material _casingMat;
        private Material _tracerMat;
        private Material _muzzleMat;
        private Material _sparkMat;
        private Material _dustMat;
        private Material _decalMat;
        private Material _explosionFlashMat;
        private Material _explosionRingMat;

        private Material _ownedCasingMat;
        private Material _ownedTracerMat;
        private Material _ownedMuzzleMat;
        private Material _ownedSparkMat;
        private Material _ownedDustMat;
        private Material _ownedDecalMat;
        private Material _ownedExplosionFlashMat;
        private Material _ownedExplosionRingMat;
        private Mesh _shockwaveRingMesh;

        private CoopPolygonThemeCatalog _initializedCatalog;
        private GameObject _currentBloodPrefab;
        private bool _isSubscribed;
        private int _lastManualStepFrame = -1;

        public int ActiveCasings => _casingPool != null ? _casingPool.ActiveCount : 0;
        public int ActiveMuzzleTracers => _tracerPool != null ? _tracerPool.ActiveCount : 0;
        public int ActiveSparkBursts => _sparkPool != null ? _sparkPool.ActiveCount : 0;
        public int ActiveBloodImpacts => _bloodBurstPool != null ? _bloodBurstPool.ActiveCount : 0;
        public int ActiveBloodDecals => _bloodDecalPool != null ? _bloodDecalPool.ActiveCount : 0;
        public int EvictedBloodDecals => _bloodDecalPool != null ? _bloodDecalPool.EvictionCount : 0;
        public int ActiveSeveredLimbCount => _severedLimbPool != null ? _severedLimbPool.ActiveCount : 0;
        public int EvictedSeveredLimbs => _severedLimbPool != null ? _severedLimbPool.EvictionCount : 0;
        public int ActiveExplosionBursts => _explosionPool != null ? _explosionPool.ActiveCount : 0;
        public Color LastTracerColor { get; private set; }
        public bool LastImpactUsedReducedGoreDust { get; private set; }
        public bool LastSparkWasArmorRicochet { get; private set; }
        public bool IsInitialized { get; private set; }
        public float SimulatedTime { get; private set; }

        private void Awake()
        {
            Initialize(_themeCatalog);
        }

        private void OnEnable()
        {
            if (!IsInitialized)
                Initialize(_themeCatalog);

            SubscribeEvents();
            if (CoopGoreSettings.ReducedGoreEnabled)
                ClearCrimsonBloodOnly();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            ResetAllPools();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            ReleaseOwnedMaterial(ref _ownedCasingMat);
            ReleaseOwnedMaterial(ref _ownedTracerMat);
            ReleaseOwnedMaterial(ref _ownedMuzzleMat);
            ReleaseOwnedMaterial(ref _ownedSparkMat);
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

            LastImpactUsedReducedGoreDust = false;
            LastSparkWasArmorRicochet = false;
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

            SpawnCasing(muzzleOrigin, dir, ejectionPort);
            SpawnMuzzleAndTracer(weaponId, overclockTier, muzzleOrigin, dir, safeEnd);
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
            SpawnCrimsonBloodBurst(hitPoint, normal);
            SpawnBloodDecal(hitPoint, normal);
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

        private void SpawnCasing(Vector3 muzzleOrigin, Vector3 shotDir, Transform ejectionPort)
        {
            Vector3 spawnPos;
            Quaternion spawnRot;
            Vector3 ejectRight;

            if (ejectionPort != null)
            {
                spawnPos = ejectionPort.position;
                spawnRot = ejectionPort.rotation;
                ejectRight = ejectionPort.right;
            }
            else
            {
                ejectRight = Vector3.Cross(Vector3.up, shotDir);
                if (ejectRight.sqrMagnitude < 0.0001f)
                    ejectRight = Vector3.right;
                else
                    ejectRight.Normalize();

                spawnPos = muzzleOrigin + ejectRight * 0.08f - shotDir * 0.12f;
                spawnRot = SafeLookRotation(shotDir);
            }

            CasingSlot slot = _casingPool.AcquireNext(SimulatedTime, CasingLifetimeSeconds, out _);
            slot.Transform.SetPositionAndRotation(spawnPos, spawnRot);
            slot.Velocity = ejectRight * 1.4f + Vector3.up * 0.85f;
            slot.Settled = false;
            slot.Root.SetActive(true);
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

        private void SpawnCrimsonBloodBurst(Vector3 hitPoint, Vector3 normal)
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
                return;
            }

            if (slot.BloodPs != null)
            {
                slot.BloodPs.gameObject.SetActive(true);
                slot.BloodPs.Clear(false);

                slot.Block.SetColor(BaseColorId, CrimsonBloodColor);
                slot.Block.SetColor(ColorId, CrimsonBloodColor);
                slot.BloodRenderer.SetPropertyBlock(slot.Block);

                EmitRadialBurst(slot.BloodPs, hitPoint, normal, 12, 3.2f, 0.35f, 0.07f, CrimsonBloodColor);
                slot.BloodPs.Play(false);
            }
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

        private void SpawnBloodDecal(Vector3 hitPoint, Vector3 hitNormal)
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

            Vector3 tangent = Vector3.Cross(decalNormal, Mathf.Abs(decalNormal.y) > 0.9f ? Vector3.right : Vector3.up);
            if (tangent.sqrMagnitude < 0.0001f)
                tangent = Vector3.right;
            else
                tangent.Normalize();

            Quaternion baseRot = Quaternion.LookRotation(-decalNormal, tangent);
            Quaternion spin = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), decalNormal);
            float size = UnityEngine.Random.Range(0.45f, 0.72f);

            BloodDecalSlot slot = _bloodDecalPool.AcquireNext(SimulatedTime, BloodDecalDurationSeconds, out _);
            slot.SpawnTime = SimulatedTime;
            slot.LastAlpha = 1.0f;
            slot.Transform.SetPositionAndRotation(decalPoint, spin * baseRot);
            slot.Transform.localScale = new Vector3(size, size, 1f);
            slot.Block.SetColor(BaseColorId, BloodDecalBaseColor);
            slot.Block.SetColor(ColorId, BloodDecalBaseColor);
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
                Vector3 motion = slot.Velocity * dt;
                float dist = motion.magnitude;

                if (dist > 0.0001f)
                {
                    int hitCount = Physics.RaycastNonAlloc(
                        slot.Transform.position,
                        motion / dist,
                        _casingHits,
                        dist + 0.006f,
                        ProbeLayerMask,
                        QueryTriggerInteraction.Ignore);

                    if (TrySelectClosestCasingHit(hitCount, out RaycastHit hit))
                    {
                        slot.Transform.position = hit.point + hit.normal * 0.004f;
                        Vector3 tangent = Vector3.Cross(hit.normal, Mathf.Abs(hit.normal.x) > 0.9f ? Vector3.forward : Vector3.right).normalized;
                        slot.Transform.rotation = Quaternion.FromToRotation(slot.Transform.up, tangent) * slot.Transform.rotation;
                        slot.Velocity = Vector3.zero;
                        slot.Settled = true;
                        continue;
                    }
                }

                slot.Transform.position += motion;
                slot.Transform.Rotate(180f * dt, 340f * dt, 0f);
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
                float remRatio = Mathf.Clamp01(remaining / BloodDecalDurationSeconds);
                float alpha = remRatio < 0.30f ? (remRatio / 0.30f) : 1.0f;

                if (Mathf.Approximately(slot.LastAlpha, alpha))
                    continue;

                slot.LastAlpha = alpha;
                Color c = BloodDecalBaseColor;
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
                    slot.BloodRenderer.sharedMaterial = _sparkMat;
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

            _sparkMat = catalog != null && catalog.SparkMaterial != null
                ? catalog.SparkMaterial
                : GetOrCreateOwnedUnlitMaterial(ref _ownedSparkMat, catalog, new Color(1f, 0.78f, 0.35f, 1f));

            _dustMat = catalog != null && catalog.ReducedGoreDustMaterial != null
                ? catalog.ReducedGoreDustMaterial
                : GetOrCreateOwnedUnlitMaterial(ref _ownedDustMat, catalog, ReducedGoreDustColor);

            _decalMat = catalog != null && catalog.BloodDecalMaterial != null
                ? catalog.BloodDecalMaterial
                : GetOrCreateOwnedUnlitMaterial(ref _ownedDecalMat, catalog, BloodDecalBaseColor);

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

        private Material GetOrCreateOwnedTransparentUnlitMaterial(ref Material ownedSlot, Color baseColor)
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
                ownedSlot.SetFloat("_Blend", 2.0f);
            if (ownedSlot.HasProperty("_SrcBlend"))
                ownedSlot.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (ownedSlot.HasProperty("_DstBlend"))
                ownedSlot.SetFloat("_DstBlend", (float)BlendMode.One);
            if (ownedSlot.HasProperty("_ZWrite"))
                ownedSlot.SetFloat("_ZWrite", 0.0f);
            if (ownedSlot.HasProperty("_Cull"))
                ownedSlot.SetFloat("_Cull", (float)CullMode.Off);

            ownedSlot.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            ownedSlot.SetOverrideTag("RenderType", "Transparent");
            ownedSlot.renderQueue = (int)RenderQueue.Transparent;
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

            var bloodGo = new GameObject("BloodParticles");
            bloodGo.layer = VfxLayer;
            bloodGo.transform.SetParent(root.transform, false);
            ParticleSystem bloodPs = ConfigureBurstParticleSystem(bloodGo, _sparkMat, 0.38f, 0.07f, 1.1f);
            var bloodRenderer = bloodPs.GetComponent<ParticleSystemRenderer>();
            bloodGo.SetActive(false);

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
                DustPs = dustPs,
                DustRenderer = dustRenderer,
                Block = new MaterialPropertyBlock(),
            };

            if (bloodPrefab != null)
                AttachBloodPrefabToSlot(slot, bloodPrefab);

            root.SetActive(false);
            return slot;
        }

        private void AttachBloodPrefabToSlot(BloodBurstSlot slot, GameObject bloodPrefab)
        {
            GameObject instance = Instantiate(bloodPrefab, slot.Root.transform, false);
            instance.name = "BloodPrefabBurst";
            SetLayerRecursive(instance.transform, VfxLayer);

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                    renderers[i].receiveShadows = false;
                }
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
            float gravityModifier)
        {
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = 16;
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
