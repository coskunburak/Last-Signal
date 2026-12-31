using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// 96-slot zero-GC stepped ballistic projectile pool supporting gravity drop, quadratic air drag,
    /// low-angle metal/concrete ricochet, thin-cover penetration (entry+exit), close-range shotgun clustering,
    /// and a 48-slot pre-warmed LineRenderer physical tracer pool.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBallisticProjectilePool : MonoBehaviour
    {
        public const int ProjectilePoolCapacity = 96;
        public const int TracerPoolCapacity = 48;
        public const int MaxImpactListeners = 12;
        public const float MaxProjectileLifetimeSec = 1.60f;
        public const float MaxStepDtSec = 0.05f;
        public const int MaxBouncesPerProjectile = 1;
        public const int MaxMaterialPenetrationsPerProjectile = 2;
        public const float CloseRangeImmediateThresholdMeters = 14.0f;
        public const float ShotgunClusterRadiusLimitMeters = 0.65f;
        public const float ShotgunClusterLiveRangeMeters = 5.0f;
        public const int DefaultSafeHitMask = ~(1 << 2) & ~(1 << 29);

        private struct TracerSlot
        {
            public bool Active;
            public GameObject Go;
            public LineRenderer Line;
            public float AgeSec;
            public float DurationSec;
            public float BaseStartWidth;
            public float BaseEndWidth;
        }

        private struct ProjectileSlot
        {
            public bool Active;
            public uint ShotId;
            public int PelletIndex;
            public int TotalPelletsInShot;
            public WeaponId WeaponId;
            public OverclockTier OverclockTier;
            public AmmoModType AmmoMod;
            public WeaponCaliberPhysicsSpec Caliber;
            public Vector3 Position;
            public Vector3 Velocity;
            public float EnergyRatio01;
            public float AgeSec;
            public float DistanceTraveled;
            public float MaxRangeMeters;
            public int BouncesRemaining;
            public int PenetrationsRemaining;
            public int HitMask;
            public GameObject Instigator;
            public Collider IgnoreCollider;
            public bool IsRemoteCosmeticOnly;
            public uint LaunchSequence;
        }

        private readonly ProjectileSlot[] _slots = new ProjectileSlot[ProjectilePoolCapacity];
        private readonly TracerSlot[] _tracers = new TracerSlot[TracerPoolCapacity];
        private readonly IBallisticSurfaceImpactListener[] _listeners = new IBallisticSurfaceImpactListener[MaxImpactListeners];
        private readonly RaycastHit[] _stepHits = new RaycastHit[8];
        private readonly RaycastHit[] _reverseHits = new RaycastHit[4];
        private readonly BallisticEnvironmentHit[] _shotgunScratch = new BallisticEnvironmentHit[16];
        private readonly bool[] _shotgunClusterFlags = new bool[16];

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private CoopWeaponNetworkBridge _boundBridge;
        private BalanceCatalog _remoteCatalog;
        private byte _localPlayerSlot;
        private bool _steppedExternally;
        private bool _tracersPrewarmed;
        private int _tracerCursor;
        private Material _tracerMaterial;
        private uint _launchSequenceCounter;

        // Staging state for synchronous WeaponRuntimeAdapter handoff (zero Bridge reference needed).
        private uint _stagedShotId;
        private Vector3 _stagedMuzzleOrigin;
        private WeaponBallisticsSpec _stagedBallistics;
        private OverclockTier _stagedOverclockTier;
        private AmmoModType _stagedAmmoMod;
        private int _stagedHitMask;
        private GameObject _stagedInstigator;
        private int _stagedEnvHitCount;

        public static CoopBallisticProjectilePool Instance { get; private set; }

        public int ActiveProjectileCount { get; private set; }
        public int ActiveTracerCount { get; private set; }
        public int TotalProjectilesLaunched { get; private set; }
        public int TotalSurfaceImpactsEmitted { get; private set; }
        public int TotalRicochets { get; private set; }
        public int TotalMaterialPenetrations { get; private set; }
        public int RegisteredListenerCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _listeners.Length; i++)
                {
                    if (_listeners[i] != null)
                        count++;
                }
                return count;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Instance = null;
        }

        private void Awake()
        {
            if (Instance == null)
                Instance = this;
            EnsurePrewarmed();
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;
            EnsurePrewarmed();
        }

        private void OnDestroy()
        {
            UnbindNetworkBridge();
            Array.Clear(_listeners, 0, _listeners.Length);
            if (_tracerMaterial != null)
            {
                Destroy(_tracerMaterial);
                _tracerMaterial = null;
            }
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (ActiveTracerCount > 0)
                StepTracersInternal(Time.deltaTime);
        }

        private void FixedUpdate()
        {
            if (_steppedExternally)
            {
                _steppedExternally = false;
                return;
            }

            if (ActiveProjectileCount > 0)
                StepPoolInternal(Time.fixedDeltaTime);
        }

        public void EnsurePrewarmed()
        {
            if (_tracersPrewarmed)
                return;
            _tracersPrewarmed = true;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                            ?? Shader.Find("Sprites/Default")
                            ?? Shader.Find("Unlit/Color");
            if (shader != null)
            {
                _tracerMaterial = new Material(shader)
                {
                    name = "M_LS_BallisticTracer",
                    hideFlags = HideFlags.DontSave
                };
                if (_tracerMaterial.HasProperty(BaseColorId))
                    _tracerMaterial.SetColor(BaseColorId, Color.white);
            }

            for (int i = 0; i < _tracers.Length; i++)
            {
                var go = new GameObject($"BallisticTracer_{i:00}");
                go.layer = 2;
                go.transform.SetParent(transform, false);

                var line = go.AddComponent<LineRenderer>();
                line.positionCount = 2;
                line.useWorldSpace = true;
                line.numCapVertices = 0;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.lightProbeUsage = LightProbeUsage.Off;
                line.reflectionProbeUsage = ReflectionProbeUsage.Off;
                if (_tracerMaterial != null)
                    line.sharedMaterial = _tracerMaterial;
                line.enabled = false;
                go.SetActive(false);

                _tracers[i] = new TracerSlot
                {
                    Active = false,
                    Go = go,
                    Line = line
                };
            }
        }

        public void ResetTelemetryAndPool()
        {
            Array.Clear(_slots, 0, _slots.Length);
            ActiveProjectileCount = 0;
            for (int i = 0; i < _tracers.Length; i++)
                DeactivateTracerSlot(ref _tracers[i]);
            _tracerCursor = 0;
            TotalProjectilesLaunched = 0;
            TotalSurfaceImpactsEmitted = 0;
            TotalRicochets = 0;
            TotalMaterialPenetrations = 0;
            _stagedEnvHitCount = 0;
        }

        public void RegisterListener(IBallisticSurfaceImpactListener listener)
        {
            RegisterImpactListener(listener);
        }

        public void RegisterImpactListener(IBallisticSurfaceImpactListener listener)
        {
            if (listener == null)
                return;

            for (int i = 0; i < _listeners.Length; i++)
            {
                if (ReferenceEquals(_listeners[i], listener))
                    return;
            }

            for (int i = 0; i < _listeners.Length; i++)
            {
                if (_listeners[i] == null)
                {
                    _listeners[i] = listener;
                    return;
                }
            }
        }

        public void UnregisterImpactListener(IBallisticSurfaceImpactListener listener)
        {
            if (listener == null)
                return;

            for (int i = 0; i < _listeners.Length; i++)
            {
                if (ReferenceEquals(_listeners[i], listener))
                    _listeners[i] = null;
            }
        }

        public void BindNetworkBridge(
            CoopWeaponNetworkBridge bridge,
            BalanceCatalog catalog = null,
            byte localPlayerSlot = 0)
        {
            UnbindNetworkBridge();
            if (bridge == null)
                return;

            _boundBridge = bridge;
            _remoteCatalog = catalog ?? BalanceCatalog.CreateDefaultV2();
            _localPlayerSlot = localPlayerSlot;
            _boundBridge.RemoteShotObserved += OnRemoteShotObserved;
        }

        public void UnbindNetworkBridge()
        {
            if (_boundBridge != null)
            {
                _boundBridge.RemoteShotObserved -= OnRemoteShotObserved;
                _boundBridge = null;
            }
        }

        public void BeginResolvedShot(
            uint shotId,
            Vector3 muzzleOrigin,
            WeaponBallisticsSpec ballistics,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            int hitMask,
            GameObject instigator,
            int environmentHitCount)
        {
            _stagedShotId = shotId;
            _stagedMuzzleOrigin = muzzleOrigin;
            _stagedBallistics = ballistics;
            _stagedOverclockTier = overclockTier;
            _stagedAmmoMod = ammoMod;
            _stagedHitMask = hitMask == 0 ? DefaultSafeHitMask : hitMask;
            _stagedInstigator = instigator;
            _stagedEnvHitCount = Mathf.Clamp(environmentHitCount, 0, _shotgunScratch.Length);
        }

        public void StageResolvedEnvironmentHit(int index, in BallisticEnvironmentHit hit)
        {
            if ((uint)index >= (uint)_stagedEnvHitCount)
                return;
            _shotgunScratch[index] = hit;
            _shotgunClusterFlags[index] = false;
        }

        public void CommitResolvedShot()
        {
            if (_stagedEnvHitCount <= 0)
                return;

            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                _stagedBallistics.WeaponId,
                _stagedOverclockTier,
                _stagedAmmoMod);

            int totalPellets = _stagedBallistics.PelletCount > 0 ? _stagedBallistics.PelletCount : 1;

            if (caliber.IsShotgunBuckshot && _stagedEnvHitCount >= 4)
            {
                TryEmitShotgunCluster(in caliber, totalPellets);
            }

            for (int i = 0; i < _stagedEnvHitCount; i++)
            {
                if (_shotgunClusterFlags[i])
                    continue;

                BallisticEnvironmentHit envHit = _shotgunScratch[i];
                if (envHit.HitCollider == null)
                    continue;

                if (envHit.DistanceMeters <= CloseRangeImmediateThresholdMeters)
                {
                    ProcessImmediateCloseRangeHit(in envHit, in caliber, totalPellets);
                }
                else
                {
                    Vector3 dir = envHit.IncomingDirection.sqrMagnitude > 0.000001f
                        ? envHit.IncomingDirection.normalized
                        : Vector3.forward;

                    LaunchSingleProjectile(
                        _stagedShotId,
                        envHit.PelletIndex,
                        totalPellets,
                        _stagedBallistics.WeaponId,
                        _stagedOverclockTier,
                        _stagedAmmoMod,
                        in caliber,
                        _stagedMuzzleOrigin,
                        dir,
                        _stagedBallistics.MaxRangeMeters,
                        _stagedHitMask,
                        _stagedInstigator,
                        isRemoteCosmeticOnly: false);
                }
            }

            _stagedEnvHitCount = 0;
        }

        public void EmitFallbackEnvironmentHit(
            uint shotId,
            int pelletIndex,
            int totalPellets,
            WeaponId weaponId,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            Vector3 muzzleOrigin,
            Vector3 incomingDirection,
            in RaycastHit hit)
        {
            if (hit.collider == null)
                return;

            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(weaponId, overclockTier, ammoMod);
            Vector3 dir = incomingDirection.sqrMagnitude > 0.000001f ? incomingDirection.normalized : Vector3.forward;
            BallisticSurfaceKind surface = CoopBallisticSurfaceTag.Resolve(hit.collider);
            float grazingDeg = BallisticMaterialPhysicsDomain.ComputeGrazingAngleDegrees(Vector3.Dot(dir, hit.normal));

            SpawnTracerSegment(muzzleOrigin, hit.point, in caliber, isRicochet: false, ammoMod);

            var ev = new BallisticSurfaceImpactEvent(
                shotId,
                pelletIndex,
                Mathf.Max(1, totalPellets),
                weaponId,
                overclockTier,
                ammoMod,
                hit.point,
                hit.normal,
                dir,
                Vector3.zero,
                hit.distance,
                grazingDeg,
                1f,
                caliber.KineticImpulsePerPelletNs,
                caliber.StructuralPropDamagePerPellet,
                surface,
                BallisticImpactRole.StandardEmbed,
                hit.collider,
                hit.collider.attachedRigidbody,
                isRemoteCosmeticOnly: false);
            EmitSurfaceImpact(in ev);
        }

        public void LaunchDeterministicVisualShot(
            uint shotId,
            Vector3 muzzleOrigin,
            Vector3 aimDirection,
            WeaponBallisticsSpec spec,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            bool isAiming,
            bool hasDeadEye,
            int hitMask,
            GameObject instigator,
            bool isRemoteCosmeticOnly)
        {
            Vector3 forward = aimDirection.sqrMagnitude > 0.000001f ? aimDirection.normalized : Vector3.forward;
            BuildBasis(forward, out Vector3 right, out Vector3 up);

            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                spec.WeaponId, overclockTier, ammoMod);
            int pellets = spec.PelletCount > 0 ? spec.PelletCount : 1;
            float spreadDeg = spec.GetEffectiveSpreadDegrees(isAiming, hasDeadEye);
            int resolvedMask = hitMask == 0 ? DefaultSafeHitMask : hitMask;

            for (int p = 0; p < pellets; p++)
            {
                Vector3 pelletDir = forward;
                if (spreadDeg > 0f)
                {
                    DeterministicBallisticsPrng.ComputePelletSpreadRadians(
                        shotId, p, spreadDeg, out float yawRad, out float pitchRad);
                    pelletDir = (forward + right * yawRad + up * pitchRad).normalized;
                }

                LaunchSingleProjectile(
                    shotId,
                    p,
                    pellets,
                    spec.WeaponId,
                    overclockTier,
                    ammoMod,
                    in caliber,
                    muzzleOrigin,
                    pelletDir,
                    spec.MaxRangeMeters,
                    resolvedMask,
                    instigator,
                    isRemoteCosmeticOnly);
            }
        }

        public void LaunchSingleProjectile(
            uint shotId,
            int pelletIndex,
            int totalPelletsInShot,
            WeaponId weaponId,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            Vector3 origin,
            Vector3 direction,
            float maxRangeMeters,
            int hitMask = DefaultSafeHitMask,
            GameObject instigator = null,
            bool isRemoteCosmeticOnly = false)
        {
            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(weaponId, overclockTier, ammoMod);
            LaunchSingleProjectile(
                shotId,
                pelletIndex,
                totalPelletsInShot,
                weaponId,
                overclockTier,
                ammoMod,
                in caliber,
                origin,
                direction,
                maxRangeMeters,
                hitMask == 0 ? DefaultSafeHitMask : hitMask,
                instigator,
                isRemoteCosmeticOnly);
        }

        public void StepPool(float dt)
        {
            _steppedExternally = true;
            StepPoolInternal(dt);
            if (ActiveTracerCount > 0)
                StepTracersInternal(dt);
        }

        private void LaunchSingleProjectile(
            uint shotId,
            int pelletIndex,
            int totalPelletsInShot,
            WeaponId weaponId,
            OverclockTier overclockTier,
            AmmoModType ammoMod,
            in WeaponCaliberPhysicsSpec caliber,
            Vector3 origin,
            Vector3 direction,
            float maxRangeMeters,
            int hitMask,
            GameObject instigator,
            bool isRemoteCosmeticOnly,
            float initialEnergy01 = 1f,
            float initialDistance = 0f,
            float initialSpeedScale = 1f,
            int bouncesRemaining = MaxBouncesPerProjectile,
            int penetrationsRemaining = MaxMaterialPenetrationsPerProjectile,
            Collider ignoreCollider = null)
        {
            int slotIndex = AllocateSlotIndex();
            bool wasActive = _slots[slotIndex].Active;

            Vector3 dir = direction.sqrMagnitude > 0.000001f ? direction.normalized : Vector3.forward;
            float speed = caliber.MuzzleVelocityMps * Mathf.Max(0.1f, initialSpeedScale);

            _slots[slotIndex] = new ProjectileSlot
            {
                Active = true,
                ShotId = shotId,
                PelletIndex = pelletIndex,
                TotalPelletsInShot = Mathf.Max(1, totalPelletsInShot),
                WeaponId = weaponId,
                OverclockTier = overclockTier,
                AmmoMod = ammoMod,
                Caliber = caliber,
                Position = origin,
                Velocity = dir * speed,
                EnergyRatio01 = Mathf.Clamp01(initialEnergy01),
                AgeSec = 0f,
                DistanceTraveled = Mathf.Max(0f, initialDistance),
                MaxRangeMeters = Mathf.Max(1f, maxRangeMeters),
                BouncesRemaining = bouncesRemaining,
                PenetrationsRemaining = penetrationsRemaining,
                HitMask = hitMask == 0 ? DefaultSafeHitMask : hitMask,
                Instigator = instigator,
                IgnoreCollider = ignoreCollider,
                IsRemoteCosmeticOnly = isRemoteCosmeticOnly,
                LaunchSequence = ++_launchSequenceCounter
            };

            if (!wasActive)
                ActiveProjectileCount++;
            TotalProjectilesLaunched++;
        }

        private int AllocateSlotIndex()
        {
            int oldestIndex = 0;
            uint oldestSeq = uint.MaxValue;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Active)
                    return i;

                if (_slots[i].LaunchSequence < oldestSeq)
                {
                    oldestSeq = _slots[i].LaunchSequence;
                    oldestIndex = i;
                }
            }

            return oldestIndex;
        }

        private void TryEmitShotgunCluster(in WeaponCaliberPhysicsSpec caliber, int totalPellets)
        {
            float clusterMaxRange = Mathf.Max(caliber.ShotgunClusterMaxRangeMeters, ShotgunClusterLiveRangeMeters);
            Vector3 sumPoints = Vector3.zero;
            Vector3 sumNormals = Vector3.zero;
            Vector3 refNormal = Vector3.zero;
            int qualifyingCount = 0;

            for (int i = 0; i < _stagedEnvHitCount; i++)
            {
                BallisticEnvironmentHit h = _shotgunScratch[i];
                if (h.HitCollider == null || h.DistanceMeters > clusterMaxRange)
                    continue;

                if (qualifyingCount == 0)
                {
                    refNormal = h.Normal;
                    sumPoints += h.Point;
                    sumNormals += h.Normal;
                    qualifyingCount = 1;
                }
                else if (Vector3.Dot(h.Normal, refNormal) > 0.90f)
                {
                    sumPoints += h.Point;
                    sumNormals += h.Normal;
                    qualifyingCount++;
                }
            }

            if (qualifyingCount < 4)
                return;

            Vector3 centroid = sumPoints / qualifyingCount;
            Vector3 avgNormal = sumNormals.sqrMagnitude > 0.0001f ? sumNormals.normalized : refNormal;
            float maxDistSq = ShotgunClusterRadiusLimitMeters * ShotgunClusterRadiusLimitMeters;

            int closestIdx = -1;
            float closestDistSq = float.MaxValue;
            int verifiedCount = 0;

            for (int i = 0; i < _stagedEnvHitCount; i++)
            {
                BallisticEnvironmentHit h = _shotgunScratch[i];
                if (h.HitCollider == null || h.DistanceMeters > clusterMaxRange)
                    continue;
                if (Vector3.Dot(h.Normal, refNormal) <= 0.90f)
                    continue;

                float distSq = (h.Point - centroid).sqrMagnitude;
                if (distSq > maxDistSq)
                    continue;

                verifiedCount++;
                if (distSq < closestDistSq)
                {
                    closestDistSq = distSq;
                    closestIdx = i;
                }
            }

            if (verifiedCount < 4 || closestIdx < 0)
                return;

            BallisticEnvironmentHit centerHit = _shotgunScratch[closestIdx];
            _shotgunClusterFlags[closestIdx] = true;
            SpawnTracerSegment(_stagedMuzzleOrigin, centerHit.Point, in caliber, isRicochet: false, _stagedAmmoMod);

            var centerEvent = new BallisticSurfaceImpactEvent(
                _stagedShotId,
                centerHit.PelletIndex,
                totalPellets,
                _stagedBallistics.WeaponId,
                _stagedOverclockTier,
                _stagedAmmoMod,
                centerHit.Point,
                avgNormal,
                centerHit.IncomingDirection,
                Vector3.zero,
                centerHit.DistanceMeters,
                centerHit.GrazingAngleDeg,
                1f,
                caliber.KineticImpulsePerPelletNs * verifiedCount,
                caliber.StructuralPropDamagePerPellet * verifiedCount,
                centerHit.SurfaceKind,
                BallisticImpactRole.ShotgunClusterCenter,
                centerHit.HitCollider,
                centerHit.AttachedRigidbody,
                isRemoteCosmeticOnly: false);
            EmitSurfaceImpact(in centerEvent);

            int satelliteTracerCount = 0;
            for (int i = 0; i < _stagedEnvHitCount; i++)
            {
                if (i == closestIdx)
                    continue;

                BallisticEnvironmentHit sat = _shotgunScratch[i];
                if (sat.HitCollider == null || sat.DistanceMeters > clusterMaxRange)
                    continue;
                if (Vector3.Dot(sat.Normal, refNormal) <= 0.90f)
                    continue;
                if ((sat.Point - centroid).sqrMagnitude > maxDistSq)
                    continue;

                _shotgunClusterFlags[i] = true;
                if (satelliteTracerCount < 4)
                {
                    SpawnTracerSegment(_stagedMuzzleOrigin, sat.Point, in caliber, isRicochet: false, _stagedAmmoMod);
                    satelliteTracerCount++;
                }

                var satEvent = new BallisticSurfaceImpactEvent(
                    _stagedShotId,
                    sat.PelletIndex,
                    totalPellets,
                    _stagedBallistics.WeaponId,
                    _stagedOverclockTier,
                    _stagedAmmoMod,
                    sat.Point,
                    sat.Normal,
                    sat.IncomingDirection,
                    Vector3.zero,
                    sat.DistanceMeters,
                    sat.GrazingAngleDeg,
                    1f,
                    caliber.KineticImpulsePerPelletNs,
                    caliber.StructuralPropDamagePerPellet,
                    sat.SurfaceKind,
                    BallisticImpactRole.ShotgunClusterSatellite,
                    sat.HitCollider,
                    sat.AttachedRigidbody,
                    isRemoteCosmeticOnly: false);
                EmitSurfaceImpact(in satEvent);
            }
        }

        private void ProcessImmediateCloseRangeHit(
            in BallisticEnvironmentHit envHit,
            in WeaponCaliberPhysicsSpec caliber,
            int totalPellets)
        {
            Vector3 dir = envHit.IncomingDirection.sqrMagnitude > 0.000001f
                ? envHit.IncomingDirection.normalized
                : Vector3.forward;

            SpawnTracerSegment(_stagedMuzzleOrigin, envHit.Point, in caliber, isRicochet: false, _stagedAmmoMod);

            uint seed = _stagedShotId ^ (uint)(envHit.PelletIndex * 73856093);
            if (BallisticMaterialPhysicsDomain.ShouldRicochet(
                in caliber, envHit.SurfaceKind, envHit.GrazingAngleDeg, 1.0f, seed))
            {
                Vector3 refl = ComputeScatteredReflection(dir, envHit.Normal, seed);
                TotalRicochets++;
                SpawnTracerSegment(envHit.Point, envHit.Point + refl * 2.5f, in caliber, isRicochet: true, _stagedAmmoMod);

                var ricochetEvent = new BallisticSurfaceImpactEvent(
                    _stagedShotId,
                    envHit.PelletIndex,
                    totalPellets,
                    _stagedBallistics.WeaponId,
                    _stagedOverclockTier,
                    _stagedAmmoMod,
                    envHit.Point,
                    envHit.Normal,
                    dir,
                    refl,
                    envHit.DistanceMeters,
                    envHit.GrazingAngleDeg,
                    1f,
                    caliber.KineticImpulsePerPelletNs,
                    caliber.StructuralPropDamagePerPellet,
                    envHit.SurfaceKind,
                    BallisticImpactRole.RicochetGouge,
                    envHit.HitCollider,
                    envHit.AttachedRigidbody,
                    isRemoteCosmeticOnly: false);
                EmitSurfaceImpact(in ricochetEvent);

                LaunchSingleProjectile(
                    _stagedShotId,
                    envHit.PelletIndex,
                    totalPellets,
                    _stagedBallistics.WeaponId,
                    _stagedOverclockTier,
                    _stagedAmmoMod,
                    in caliber,
                    envHit.Point + envHit.Normal * 0.02f,
                    refl,
                    _stagedBallistics.MaxRangeMeters,
                    _stagedHitMask,
                    _stagedInstigator,
                    isRemoteCosmeticOnly: false,
                    initialEnergy01: 0.48f,
                    initialDistance: envHit.DistanceMeters,
                    initialSpeedScale: 0.54f,
                    bouncesRemaining: 0,
                    penetrationsRemaining: MaxMaterialPenetrationsPerProjectile,
                    ignoreCollider: envHit.HitCollider);
                return;
            }

            float maxPenDepth = BallisticMaterialPhysicsDomain.ResolveMaxPenetrationDepthMeters(
                in caliber, envHit.SurfaceKind, 1.0f);
            if (maxPenDepth > 0.005f &&
                TryFindPenetrationExit(
                    envHit.HitCollider,
                    envHit.Point,
                    dir,
                    maxPenDepth,
                    _stagedHitMask,
                    out RaycastHit exitHit,
                    out float thickness))
            {
                float postEnergy = BallisticMaterialPhysicsDomain.ComputePostPenetrationEnergyRatio(
                    1.0f, thickness, maxPenDepth, envHit.SurfaceKind);
                TotalMaterialPenetrations++;

                var entryEvent = new BallisticSurfaceImpactEvent(
                    _stagedShotId,
                    envHit.PelletIndex,
                    totalPellets,
                    _stagedBallistics.WeaponId,
                    _stagedOverclockTier,
                    _stagedAmmoMod,
                    envHit.Point,
                    envHit.Normal,
                    dir,
                    Vector3.zero,
                    envHit.DistanceMeters,
                    envHit.GrazingAngleDeg,
                    1.0f,
                    caliber.KineticImpulsePerPelletNs,
                    caliber.StructuralPropDamagePerPellet,
                    envHit.SurfaceKind,
                    BallisticImpactRole.PenetrationEntry,
                    envHit.HitCollider,
                    envHit.AttachedRigidbody,
                    isRemoteCosmeticOnly: false);
                EmitSurfaceImpact(in entryEvent);

                var exitEvent = new BallisticSurfaceImpactEvent(
                    _stagedShotId,
                    envHit.PelletIndex,
                    totalPellets,
                    _stagedBallistics.WeaponId,
                    _stagedOverclockTier,
                    _stagedAmmoMod,
                    exitHit.point,
                    exitHit.normal,
                    dir,
                    Vector3.zero,
                    envHit.DistanceMeters + thickness,
                    envHit.GrazingAngleDeg,
                    postEnergy,
                    caliber.KineticImpulsePerPelletNs * postEnergy,
                    caliber.StructuralPropDamagePerPellet * postEnergy,
                    envHit.SurfaceKind,
                    BallisticImpactRole.PenetrationExit,
                    envHit.HitCollider,
                    envHit.AttachedRigidbody,
                    isRemoteCosmeticOnly: false);
                EmitSurfaceImpact(in exitEvent);

                if (postEnergy >= 0.12f)
                {
                    LaunchSingleProjectile(
                        _stagedShotId,
                        envHit.PelletIndex,
                        totalPellets,
                        _stagedBallistics.WeaponId,
                        _stagedOverclockTier,
                        _stagedAmmoMod,
                        in caliber,
                        exitHit.point + dir * 0.02f,
                        dir,
                        _stagedBallistics.MaxRangeMeters,
                        _stagedHitMask,
                        _stagedInstigator,
                        isRemoteCosmeticOnly: false,
                        initialEnergy01: postEnergy,
                        initialDistance: envHit.DistanceMeters + thickness,
                        initialSpeedScale: Mathf.Sqrt(postEnergy),
                        bouncesRemaining: MaxBouncesPerProjectile,
                        penetrationsRemaining: MaxMaterialPenetrationsPerProjectile - 1,
                        ignoreCollider: envHit.HitCollider);
                }
                return;
            }

            var embedEvent = new BallisticSurfaceImpactEvent(
                _stagedShotId,
                envHit.PelletIndex,
                totalPellets,
                _stagedBallistics.WeaponId,
                _stagedOverclockTier,
                _stagedAmmoMod,
                envHit.Point,
                envHit.Normal,
                dir,
                Vector3.zero,
                envHit.DistanceMeters,
                envHit.GrazingAngleDeg,
                1.0f,
                caliber.KineticImpulsePerPelletNs,
                caliber.StructuralPropDamagePerPellet,
                envHit.SurfaceKind,
                BallisticImpactRole.StandardEmbed,
                envHit.HitCollider,
                envHit.AttachedRigidbody,
                isRemoteCosmeticOnly: false);
            EmitSurfaceImpact(in embedEvent);
        }

        private void StepPoolInternal(float dt)
        {
            if (dt <= 0f || ActiveProjectileCount <= 0)
                return;

            float clampedDt = Mathf.Min(dt, MaxStepDtSec);

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Active)
                    continue;

                StepSingleSlot(ref _slots[i], clampedDt);
            }
        }

        private void StepSingleSlot(ref ProjectileSlot slot, float clampedDt)
        {
            slot.AgeSec += clampedDt;
            if (slot.AgeSec >= MaxProjectileLifetimeSec ||
                slot.DistanceTraveled >= slot.MaxRangeMeters ||
                slot.EnergyRatio01 < 0.12f)
            {
                DeactivateSlot(ref slot);
                return;
            }

            float speed = slot.Velocity.magnitude;
            if (speed <= 0.01f)
            {
                DeactivateSlot(ref slot);
                return;
            }

            Vector3 dragAccel = -slot.Velocity * (speed * slot.Caliber.AirDragCoefficient);
            Vector3 gravityAccel = Vector3.down * (9.81f * slot.Caliber.GravityScale);
            Vector3 nextVelocity = slot.Velocity + (dragAccel + gravityAccel) * clampedDt;
            Vector3 nextPos = slot.Position + (slot.Velocity + nextVelocity) * (0.5f * clampedDt);

            Vector3 delta = nextPos - slot.Position;
            float stepDist = delta.magnitude;
            if (stepDist <= 0.00001f)
            {
                slot.Velocity = nextVelocity;
                return;
            }

            Vector3 stepDir = delta / stepDist;
            int rawHitCount = Physics.RaycastNonAlloc(
                slot.Position, stepDir, _stepHits, stepDist, slot.HitMask, QueryTriggerInteraction.Ignore);

            if (rawHitCount <= 0)
            {
                SpawnTracerSegment(slot.Position, nextPos, in slot.Caliber, slot.BouncesRemaining == 0, slot.AmmoMod);
                slot.Position = nextPos;
                slot.Velocity = nextVelocity;
                slot.DistanceTraveled += stepDist;
                slot.IgnoreCollider = null;
                return;
            }

            SortHitsByDistance(_stepHits, rawHitCount);

            bool foundSolidHit = false;
            RaycastHit solidHit = default;
            for (int h = 0; h < rawHitCount; h++)
            {
                RaycastHit candidate = _stepHits[h];
                if (candidate.collider == null)
                    continue;
                if (ReferenceEquals(candidate.collider, slot.IgnoreCollider))
                    continue;
                if (IsSelfCollider(candidate.collider, slot.Instigator))
                    continue;
                if (candidate.collider.TryGetComponent<CoopZombieHitbox>(out _))
                    continue;

                solidHit = candidate;
                foundSolidHit = true;
                break;
            }

            if (!foundSolidHit)
            {
                SpawnTracerSegment(slot.Position, nextPos, in slot.Caliber, slot.BouncesRemaining == 0, slot.AmmoMod);
                slot.Position = nextPos;
                slot.Velocity = nextVelocity;
                slot.DistanceTraveled += stepDist;
                slot.IgnoreCollider = null;
                return;
            }

            SpawnTracerSegment(slot.Position, solidHit.point, in slot.Caliber, slot.BouncesRemaining == 0, slot.AmmoMod);

            float hitDistanceFromMuzzle = slot.DistanceTraveled + solidHit.distance;
            BallisticSurfaceKind surface = CoopBallisticSurfaceTag.Resolve(solidHit.collider);
            float grazingDeg = BallisticMaterialPhysicsDomain.ComputeGrazingAngleDegrees(
                Vector3.Dot(stepDir, solidHit.normal));
            float speedRetention01 = Mathf.Clamp01(speed / Mathf.Max(1f, slot.Caliber.MuzzleVelocityMps));
            uint seed = slot.ShotId ^ (uint)(slot.PelletIndex * 73856093) ^ (uint)(slot.BouncesRemaining * 19349663);

            // Branch 1: Low-angle ricochet on Metal / Concrete / Asphalt
            if (slot.BouncesRemaining > 0 &&
                BallisticMaterialPhysicsDomain.ShouldRicochet(
                    in slot.Caliber, surface, grazingDeg, speedRetention01, seed))
            {
                Vector3 refl = ComputeScatteredReflection(stepDir, solidHit.normal, seed);
                TotalRicochets++;
                SpawnTracerSegment(solidHit.point, solidHit.point + refl * 2.5f, in slot.Caliber, isRicochet: true, slot.AmmoMod);

                var ricochetEvent = new BallisticSurfaceImpactEvent(
                    slot.ShotId,
                    slot.PelletIndex,
                    slot.TotalPelletsInShot,
                    slot.WeaponId,
                    slot.OverclockTier,
                    slot.AmmoMod,
                    solidHit.point,
                    solidHit.normal,
                    stepDir,
                    refl,
                    hitDistanceFromMuzzle,
                    grazingDeg,
                    slot.EnergyRatio01,
                    slot.Caliber.KineticImpulsePerPelletNs * slot.EnergyRatio01,
                    slot.Caliber.StructuralPropDamagePerPellet * slot.EnergyRatio01,
                    surface,
                    BallisticImpactRole.RicochetGouge,
                    solidHit.collider,
                    solidHit.collider.attachedRigidbody,
                    slot.IsRemoteCosmeticOnly);
                EmitSurfaceImpact(in ricochetEvent);

                slot.Position = solidHit.point + solidHit.normal * 0.02f;
                slot.Velocity = refl * (speed * 0.54f);
                slot.DistanceTraveled = hitDistanceFromMuzzle;
                slot.EnergyRatio01 *= 0.48f;
                slot.BouncesRemaining--;
                slot.IgnoreCollider = solidHit.collider;
                return;
            }

            // Branch 2: Thin-cover penetration (Wood, Plaster, Glass, Thin Sheet Metal)
            float maxPenDepth = BallisticMaterialPhysicsDomain.ResolveMaxPenetrationDepthMeters(
                in slot.Caliber, surface, slot.EnergyRatio01);
            if (slot.PenetrationsRemaining > 0 &&
                maxPenDepth > 0.005f &&
                TryFindPenetrationExit(
                    solidHit.collider,
                    solidHit.point,
                    stepDir,
                    maxPenDepth,
                    slot.HitMask,
                    out RaycastHit exitHit,
                    out float thickness))
            {
                float incomingEnergy = slot.EnergyRatio01;
                float postEnergy = BallisticMaterialPhysicsDomain.ComputePostPenetrationEnergyRatio(
                    incomingEnergy, thickness, maxPenDepth, surface);
                TotalMaterialPenetrations++;

                var entryEvent = new BallisticSurfaceImpactEvent(
                    slot.ShotId,
                    slot.PelletIndex,
                    slot.TotalPelletsInShot,
                    slot.WeaponId,
                    slot.OverclockTier,
                    slot.AmmoMod,
                    solidHit.point,
                    solidHit.normal,
                    stepDir,
                    Vector3.zero,
                    hitDistanceFromMuzzle,
                    grazingDeg,
                    incomingEnergy,
                    slot.Caliber.KineticImpulsePerPelletNs * incomingEnergy,
                    slot.Caliber.StructuralPropDamagePerPellet * incomingEnergy,
                    surface,
                    BallisticImpactRole.PenetrationEntry,
                    solidHit.collider,
                    solidHit.collider.attachedRigidbody,
                    slot.IsRemoteCosmeticOnly);
                EmitSurfaceImpact(in entryEvent);

                var exitEvent = new BallisticSurfaceImpactEvent(
                    slot.ShotId,
                    slot.PelletIndex,
                    slot.TotalPelletsInShot,
                    slot.WeaponId,
                    slot.OverclockTier,
                    slot.AmmoMod,
                    exitHit.point,
                    exitHit.normal,
                    stepDir,
                    Vector3.zero,
                    hitDistanceFromMuzzle + thickness,
                    grazingDeg,
                    postEnergy,
                    slot.Caliber.KineticImpulsePerPelletNs * postEnergy,
                    slot.Caliber.StructuralPropDamagePerPellet * postEnergy,
                    surface,
                    BallisticImpactRole.PenetrationExit,
                    solidHit.collider,
                    solidHit.collider.attachedRigidbody,
                    slot.IsRemoteCosmeticOnly);
                EmitSurfaceImpact(in exitEvent);

                slot.EnergyRatio01 = postEnergy;
                if (slot.EnergyRatio01 < 0.12f)
                {
                    DeactivateSlot(ref slot);
                    return;
                }

                slot.Position = exitHit.point + stepDir * 0.02f;
                slot.Velocity = stepDir * (speed * Mathf.Sqrt(postEnergy / Mathf.Max(0.01f, incomingEnergy)));
                slot.DistanceTraveled = hitDistanceFromMuzzle + thickness;
                slot.PenetrationsRemaining--;
                slot.IgnoreCollider = solidHit.collider;
                return;
            }

            // Branch 3: Standard Embed
            var embedEvent = new BallisticSurfaceImpactEvent(
                slot.ShotId,
                slot.PelletIndex,
                slot.TotalPelletsInShot,
                slot.WeaponId,
                slot.OverclockTier,
                slot.AmmoMod,
                solidHit.point,
                solidHit.normal,
                stepDir,
                Vector3.zero,
                hitDistanceFromMuzzle,
                grazingDeg,
                slot.EnergyRatio01,
                slot.Caliber.KineticImpulsePerPelletNs * slot.EnergyRatio01,
                slot.Caliber.StructuralPropDamagePerPellet * slot.EnergyRatio01,
                surface,
                BallisticImpactRole.StandardEmbed,
                solidHit.collider,
                solidHit.collider.attachedRigidbody,
                slot.IsRemoteCosmeticOnly);
            EmitSurfaceImpact(in embedEvent);
            DeactivateSlot(ref slot);
        }

        private bool TryFindPenetrationExit(
            Collider targetCollider,
            Vector3 entryPoint,
            Vector3 dir,
            float maxPenDepth,
            int hitMask,
            out RaycastHit exitHit,
            out float thickness)
        {
            exitHit = default;
            thickness = 0f;
            if (targetCollider == null || maxPenDepth <= 0.005f)
                return false;

            float probeDist = maxPenDepth + 0.02f;
            Vector3 probeStart = entryPoint + dir * probeDist;
            int revCount = Physics.RaycastNonAlloc(
                probeStart, -dir, _reverseHits, probeDist, hitMask, QueryTriggerInteraction.Ignore);

            if (revCount <= 0)
                return false;

            bool found = false;
            float bestProbeDist = float.MaxValue;
            for (int i = 0; i < revCount; i++)
            {
                RaycastHit candidate = _reverseHits[i];
                if (!ReferenceEquals(candidate.collider, targetCollider))
                    continue;

                if (candidate.distance < bestProbeDist)
                {
                    bestProbeDist = candidate.distance;
                    exitHit = candidate;
                    found = true;
                }
            }

            if (!found)
                return false;

            thickness = Vector3.Distance(entryPoint, exitHit.point);
            return thickness > 0.0005f && thickness <= maxPenDepth + 0.001f;
        }

        private void EmitSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            TotalSurfaceImpactsEmitted++;
            for (int i = 0; i < _listeners.Length; i++)
            {
                IBallisticSurfaceImpactListener listener = _listeners[i];
                if (listener != null)
                    listener.OnBallisticSurfaceImpact(in impact);
            }
        }

        private void DeactivateSlot(ref ProjectileSlot slot)
        {
            if (slot.Active)
            {
                slot.Active = false;
                slot.Instigator = null;
                slot.IgnoreCollider = null;
                if (ActiveProjectileCount > 0)
                    ActiveProjectileCount--;
            }
        }

        private void OnRemoteShotObserved(in FireCommandPacket packet)
        {
            if (_localPlayerSlot != 0 && packet.PlayerSlot == _localPlayerSlot)
                return;

            if (_remoteCatalog == null)
                _remoteCatalog = BalanceCatalog.CreateDefaultV2();

            WeaponId weaponId = CoopWeaponIndexMap.FromByte(packet.WeaponIndex);
            WeaponBallisticsSpec spec = _remoteCatalog.GetBallistics(weaponId);
            Vector3 origin = new Vector3(packet.Origin.X, packet.Origin.Y, packet.Origin.Z);
            Vector3 dir = new Vector3(packet.Direction.X, packet.Direction.Y, packet.Direction.Z);

            LaunchDeterministicVisualShot(
                unchecked((uint)packet.ShotId),
                origin,
                dir,
                spec,
                packet.OverclockTier,
                packet.AmmoMod,
                packet.IsAiming,
                packet.HasDeadEye,
                DefaultSafeHitMask,
                instigator: null,
                isRemoteCosmeticOnly: true);
        }

        private static Vector3 ComputeScatteredReflection(Vector3 incomingDir, Vector3 normal, uint seed)
        {
            Vector3 refl = Vector3.Reflect(incomingDir, normal).normalized;
            BuildBasis(refl, out Vector3 right, out Vector3 up);

            uint rng = seed ^ 0x9E3779B9u;
            float scatterYaw = ((DeterministicBallisticsPrng.NextUnitFloat(ref rng) * 2f) - 1f) * (3.5f * Mathf.Deg2Rad);
            float scatterPitch = ((DeterministicBallisticsPrng.NextUnitFloat(ref rng) * 2f) - 1f) * (3.5f * Mathf.Deg2Rad);

            Vector3 scattered = (refl + right * scatterYaw + up * scatterPitch).normalized;
            float normalDot = Vector3.Dot(scattered, normal);
            if (normalDot < 0.08f)
                scattered = (scattered + normal * (0.08f - normalDot)).normalized;

            return scattered;
        }

        private static bool IsSelfCollider(Collider col, GameObject instigator)
        {
            if (col == null || instigator == null)
                return false;
            Transform t = col.transform;
            Transform root = instigator.transform;
            return t == root || t.IsChildOf(root);
        }

        private static void SortHitsByDistance(RaycastHit[] buffer, int count)
        {
            for (int i = 1; i < count; i++)
            {
                RaycastHit key = buffer[i];
                int j = i - 1;
                while (j >= 0 && buffer[j].distance > key.distance)
                {
                    buffer[j + 1] = buffer[j];
                    j--;
                }
                buffer[j + 1] = key;
            }
        }

        private void SpawnTracerSegment(
            Vector3 start,
            Vector3 end,
            in WeaponCaliberPhysicsSpec caliber,
            bool isRicochet,
            AmmoModType ammoMod)
        {
            if (!_tracersPrewarmed || (end - start).sqrMagnitude < 0.0025f)
                return;

            int idx = _tracerCursor % _tracers.Length;
            _tracerCursor = (_tracerCursor + 1) % _tracers.Length;
            ref TracerSlot slot = ref _tracers[idx];
            if (slot.Line == null)
                return;

            if (!slot.Active)
            {
                slot.Active = true;
                ActiveTracerCount++;
            }

            Color c0;
            Color c1;
            float w0;
            float w1;
            float duration;

            if (caliber.IsEnergyScorch || ammoMod == AmmoModType.ArcChain)
            {
                c0 = new Color(0.25f, 0.95f, 1.0f, 0.95f);
                c1 = new Color(0.65f, 1.0f, 1.0f, 0.35f);
                w0 = 0.022f;
                w1 = 0.006f;
                duration = 0.11f;
            }
            else if (isRicochet)
            {
                c0 = new Color(1.0f, 0.72f, 0.22f, 1.0f);
                c1 = new Color(1.0f, 0.38f, 0.08f, 0.25f);
                w0 = 0.018f;
                w1 = 0.004f;
                duration = 0.12f;
            }
            else if (caliber.IsShotgunBuckshot)
            {
                c0 = new Color(1.0f, 0.88f, 0.62f, 0.82f);
                c1 = new Color(1.0f, 0.70f, 0.35f, 0.20f);
                w0 = 0.010f;
                w1 = 0.003f;
                duration = 0.075f;
            }
            else if (caliber.CaliberClass == WeaponCaliberClass.IntermediateRifle556 ||
                     caliber.CaliberClass == WeaponCaliberClass.BattleRifle762 ||
                     caliber.CaliberClass == WeaponCaliberClass.Magnum357)
            {
                c0 = new Color(1.0f, 0.94f, 0.72f, 0.90f);
                c1 = new Color(1.0f, 0.80f, 0.42f, 0.20f);
                w0 = 0.012f;
                w1 = 0.003f;
                duration = 0.085f;
            }
            else
            {
                c0 = new Color(1.0f, 0.92f, 0.75f, 0.72f);
                c1 = new Color(1.0f, 0.82f, 0.55f, 0.15f);
                w0 = 0.008f;
                w1 = 0.002f;
                duration = 0.065f;
            }

            slot.AgeSec = 0f;
            slot.DurationSec = duration;
            slot.BaseStartWidth = w0;
            slot.BaseEndWidth = w1;
            slot.Line.startColor = c0;
            slot.Line.endColor = c1;
            slot.Line.startWidth = w0;
            slot.Line.endWidth = w1;
            slot.Line.widthMultiplier = 1f;
            slot.Line.SetPosition(0, start);
            slot.Line.SetPosition(1, end);
            slot.Line.enabled = true;
            slot.Go.SetActive(true);
        }

        private void StepTracersInternal(float dt)
        {
            if (dt <= 0f)
                return;

            for (int i = 0; i < _tracers.Length; i++)
            {
                if (!_tracers[i].Active)
                    continue;

                _tracers[i].AgeSec += dt;
                float t = _tracers[i].AgeSec / _tracers[i].DurationSec;
                if (t >= 1f)
                {
                    DeactivateTracerSlot(ref _tracers[i]);
                    continue;
                }

                _tracers[i].Line.widthMultiplier = 1f - t;
            }
        }

        private void DeactivateTracerSlot(ref TracerSlot slot)
        {
            if (!slot.Active)
                return;

            slot.Active = false;
            if (slot.Line != null)
                slot.Line.enabled = false;
            if (slot.Go != null)
                slot.Go.SetActive(false);
            if (ActiveTracerCount > 0)
                ActiveTracerCount--;
        }

        private static void BuildBasis(Vector3 forward, out Vector3 right, out Vector3 up)
        {
            Vector3 refUp = Mathf.Abs(forward.y) > 0.99f ? Vector3.forward : Vector3.up;
            right = Vector3.Cross(refUp, forward).normalized;
            up = Vector3.Cross(forward, right).normalized;
        }
    }
}
