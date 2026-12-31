using System;
using LastSignal.CoopZombies.Domain;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Pre-warmed strict 24-slot FIFO pool for low-poly faceted severed limb chunks (S014).
    /// Uses Layer 2 (Ignore Raycast), disabled/trigger non-blocking colliders, shared URP/Lit material
    /// + per-slot MaterialPropertyBlock, RaycastNonAlloc floor probing, and 0 B/frame steady-state GC.
    /// </summary>
    public sealed class CoopSeveredLimbPool : MonoBehaviour
    {
        public const int MaxSeveredLimbs = BalanceCatalog.VfxSeveredLimbPoolCap;

        private const int LimbLayer = 2; // Ignore Raycast
        private const int FloorProbeMask = ~((1 << 2) | (1 << 29));
        private const float LimbSleepSpeedSq = 0.04f;
        private const float LimbMinSettleDelaySec = 0.45f;

        private static readonly ProfilerMarker StepMarker = new ProfilerMarker("LastSignal.Combat.SeveredLimbPoolStep");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static CoopSeveredLimbPool Instance { get; private set; }

        public static CoopSeveredLimbPool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopSeveredLimbPool>();
            if (Instance == null)
            {
                var go = new GameObject("CoopSeveredLimbPool");
                Instance = go.AddComponent<CoopSeveredLimbPool>();
            }
            Instance.Initialize(Instance._themeCatalog);
            return Instance;
        }

        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        private sealed class LimbChunkSlot
        {
            public GameObject Root;
            public Transform Transform;
            public MeshFilter MeshFilter;
            public MeshRenderer Renderer;
            public BoxCollider Collider;
            public Rigidbody Body;
            public MaterialPropertyBlock Block;
            public Vector3 Velocity;
            public Vector3 AngularVelocity;
            public float HalfHeight;
            public float AgeSec;
            public float DripTimerSec;
            public int DripsEmitted;
            public bool Settled;
        }

        private CoopRingBufferPool<LimbChunkSlot> _pool;
        private Action<LimbChunkSlot> _onSlotExpired;
        private readonly RaycastHit[] _floorHits = new RaycastHit[4];

        private Mesh _headMesh;
        private Mesh _armMesh;
        private Mesh _legMesh;
        private Material _sharedMaterial;
        private Material _ownedMaterial;
        private Material _wetFleshCapMaterial;
        private Material[] _sharedSubmeshMaterials;
        private PhysicsMaterial _limbPhysMaterial;

        private bool _isInitialized;
        private bool _isSubscribed;
        private int _lastManualStepFrame = -1;

        public int ActiveLimbCount => _pool != null ? _pool.ActiveCount : 0;
        public int EvictionCount => _pool != null ? _pool.EvictionCount : 0;
        public int TotalSpawnedCount => _pool != null ? _pool.TotalAcquired : 0;
        public float SimulatedTime { get; private set; }
        public bool IsInitialized => _isInitialized;

        public Mesh HeadChunkMesh => _headMesh;
        public Mesh ArmChunkMesh => _armMesh;
        public Mesh LegChunkMesh => _legMesh;

        private void Awake()
        {
            Instance = this;
            Initialize(_themeCatalog);
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;

            if (!_isInitialized)
                Initialize(_themeCatalog);

            SubscribeEvents();
            if (CoopGoreSettings.ReducedGoreEnabled)
                ClearAllLimbs();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            ClearAllLimbs();
            if (Instance == this)
                Instance = null;
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
            ClearAllLimbs();
            DestroyOwnedAssets();
            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (_lastManualStepFrame == Time.frameCount)
                return;

            StepSimulationInternal(Time.deltaTime);
        }

        public void Initialize(CoopPolygonThemeCatalog catalog = null)
        {
            if (catalog != null)
                _themeCatalog = catalog;

            if (_isInitialized)
                return;

            BuildFacetedFractureMeshes();
            ResolveSharedMaterial(_themeCatalog);
            EnsureLimbLayerAndMaterial();

            _onSlotExpired = slot =>
            {
                slot.Velocity = Vector3.zero;
                slot.AngularVelocity = Vector3.zero;
                slot.AgeSec = 0f;
                slot.DripTimerSec = 0f;
                slot.DripsEmitted = 0;
                slot.Settled = false;
                if (slot.Body != null)
                {
                    if (!slot.Body.isKinematic)
                    {
                        slot.Body.linearVelocity = Vector3.zero;
                        slot.Body.angularVelocity = Vector3.zero;
                    }
                    slot.Body.isKinematic = true;
                    slot.Body.useGravity = false;
                    slot.Body.Sleep();
                }
                if (slot.Collider != null)
                    slot.Collider.enabled = false;
                if (slot.Root != null)
                    slot.Root.SetActive(false);
            };

            var container = new GameObject("SeveredLimbsPool");
            container.layer = LimbLayer;
            container.transform.SetParent(transform, false);

            _pool = new CoopRingBufferPool<LimbChunkSlot>(MaxSeveredLimbs, i => CreateSlot(container.transform, i));
            _isInitialized = true;

            if (isActiveAndEnabled)
                SubscribeEvents();
        }

        public Vector3 LastSpawnedVelocity { get; private set; }

        public static float GetWeaponLimbImpulseMultiplier(string weaponId, bool isMelee)
        {
            if (isMelee || string.Equals(weaponId, BalanceCatalog.QuickMeleeWeaponId, StringComparison.Ordinal))
                return 1.50f;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
                return 1.00f;
            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
                return 1.10f;
            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
                return 1.25f;
            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
                return 1.45f;
            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
                return 1.45f;
            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
                return 1.65f;
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
                return 2.15f;

            return 1.00f;
        }

        public bool TrySpawnSeveredLimb(
            byte dismemberFlag,
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 impulseDir,
            Color archetypeTint,
            float lifetimeSeconds,
            out GameObject spawnedRoot)
        {
            return TrySpawnSeveredLimb(
                dismemberFlag,
                worldPos,
                worldRot,
                impulseDir,
                archetypeTint,
                lifetimeSeconds,
                1.0f,
                out spawnedRoot);
        }

        public bool TrySpawnSeveredLimb(
            byte dismemberFlag,
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 impulseDir,
            Color archetypeTint,
            float lifetimeSeconds,
            float impulseMultiplier,
            out GameObject spawnedRoot)
        {
            if (!_isInitialized)
                Initialize(_themeCatalog);

            if (CoopGoreSettings.ReducedGoreEnabled || dismemberFlag == DismemberFlags.None)
            {
                spawnedRoot = null;
                return false;
            }

            float safeLife = (float.IsNaN(lifetimeSeconds) || float.IsInfinity(lifetimeSeconds) || lifetimeSeconds <= 0f)
                ? BalanceCatalog.SeveredLimbLifetimeSeconds
                : lifetimeSeconds;

            LimbChunkSlot slot = _pool.AcquireNext(SimulatedTime, safeLife, out _);

            Mesh chunkMesh = SelectChunkMesh(dismemberFlag, out float halfHeight, out Vector3 colliderSize);
            slot.MeshFilter.sharedMesh = chunkMesh;
            slot.HalfHeight = halfHeight;

            slot.Transform.SetPositionAndRotation(worldPos, worldRot);

            Vector3 dir = impulseDir.sqrMagnitude > 0.0001f ? impulseDir.normalized : Vector3.up;
            uint seed = (uint)(_pool.TotalAcquired + 1);
            float lateralSign = (seed & 1u) == 0u ? 1f : -1f;
            float clampedImpulse = Mathf.Clamp(
                float.IsNaN(impulseMultiplier) || float.IsInfinity(impulseMultiplier) ? 1.0f : impulseMultiplier,
                0.5f,
                3.0f);
            bool isLegSever = (dismemberFlag & DismemberFlags.AllLegs) != 0;
            float speedScale = isLegSever
                ? Mathf.Clamp((3.5f + 1.5f * DeterministicBallisticsPrng.NextUnitFloat(ref seed)) * clampedImpulse, 3.5f, 8.5f)
                : (2.6f + 0.8f * DeterministicBallisticsPrng.NextUnitFloat(ref seed)) * clampedImpulse;
            float upwardBoost = 2.4f * Mathf.Lerp(1.0f, clampedImpulse, 0.55f);
            Vector3 lateral = Vector3.Cross(Vector3.up, dir);
            if (lateral.sqrMagnitude < 0.0001f)
                lateral = Vector3.right;
            else
                lateral.Normalize();

            slot.Velocity = dir * speedScale + lateral * (0.55f * lateralSign * clampedImpulse) + Vector3.up * upwardBoost;
            slot.AngularVelocity = new Vector3(
                280f * lateralSign * clampedImpulse,
                360f * clampedImpulse,
                -220f * lateralSign * clampedImpulse);
            slot.AgeSec = 0f;
            slot.DripTimerSec = 0f;
            slot.DripsEmitted = 0;
            slot.Settled = false;
            LastSpawnedVelocity = slot.Velocity;

            var necroticSlate = new Color(0.24f, 0.25f, 0.22f, 1f);
            Color blended = Color.Lerp(archetypeTint, necroticSlate, 0.55f);
            var safeTint = new Color(
                Mathf.Clamp(blended.r, 0f, 0.42f),
                Mathf.Clamp(blended.g, 0f, 0.42f),
                Mathf.Clamp(blended.b, 0f, 0.42f),
                1f);
            slot.Block.SetColor(BaseColorId, safeTint);
            slot.Block.SetColor(ColorId, safeTint);
            slot.Renderer.SetPropertyBlock(slot.Block, 0);
            slot.Root.SetActive(true);

            if (slot.Collider != null)
            {
                slot.Collider.center = Vector3.zero;
                slot.Collider.size = colliderSize;
                slot.Collider.isTrigger = false;
                slot.Collider.enabled = true;
            }

            if (slot.Body != null)
            {
                slot.Body.isKinematic = false;
                slot.Body.useGravity = true;
                slot.Body.linearVelocity = slot.Velocity;
                slot.Body.angularVelocity = slot.AngularVelocity * Mathf.Deg2Rad;
                slot.Body.WakeUp();
            }

            CoopArterialSprayPool.Instance?.SpawnBallisticSprayBurst(
                worldPos,
                slot.Velocity,
                packetCount: 10,
                isCriticalOrSever: true);

            spawnedRoot = slot.Root;
            return true;
        }

        public int ApplyExplosionImpulse(Vector3 blastCenter, float blastRadiusMeters, float maxLaunchSpeedMps)
        {
            if (!_isInitialized || _pool == null || _pool.ActiveCount == 0)
                return 0;

            int blastedCount = 0;
            Float3 centerDomain = new Float3(blastCenter.x, blastCenter.y, blastCenter.z);
            for (int i = 0; i < MaxSeveredLimbs; i++)
            {
                if (!_pool.IsSlotActive(i))
                    continue;

                LimbChunkSlot slot = _pool.GetItem(i);
                if (slot == null || slot.Root == null || !slot.Root.activeSelf)
                    continue;

                Vector3 pos = slot.Transform.position;
                Float3 velDomain = ExplosivePhysicsDomain.ComputeCorpseOrLimbBlastVelocity(
                    new Float3(pos.x, pos.y, pos.z),
                    in centerDomain,
                    blastRadiusMeters,
                    maxLaunchSpeedMps,
                    ExplosivePhysicsDomain.DefaultFragUpwardLiftMps * 0.9f,
                    multiplier: 1.15f);

                if (velDomain.MagnitudeSquared <= 0.01f)
                    continue;

                Vector3 launchVel = new Vector3(velDomain.X, velDomain.Y, velDomain.Z);
                Vector3 angularVelDeg = new Vector3(launchVel.z * 90f, 380f, -launchVel.x * 90f);
                slot.Velocity = launchVel;
                slot.AngularVelocity = angularVelDeg;
                slot.AgeSec = 0f;
                slot.Settled = false;

                if (slot.Collider != null)
                {
                    slot.Collider.isTrigger = false;
                    slot.Collider.enabled = true;
                }

                if (slot.Body != null)
                {
                    slot.Body.isKinematic = false;
                    slot.Body.useGravity = true;
                    slot.Body.linearVelocity = launchVel;
                    slot.Body.angularVelocity = angularVelDeg * Mathf.Deg2Rad;
                    slot.Body.WakeUp();
                }

                blastedCount++;
            }

            return blastedCount;
        }

        public void StepSimulation(float dt)
        {
            _lastManualStepFrame = Time.frameCount;
            StepSimulationInternal(dt);
        }

        public void ClearAllLimbs()
        {
            if (!_isInitialized || _pool == null)
                return;

            _pool.ClearAll(_onSlotExpired);
        }

        private void StepSimulationInternal(float dt)
        {
            if (!_isInitialized || float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f)
                return;

            using (StepMarker.Auto())
            {
                float clampedDt = dt > 0.05f ? 0.05f : dt;
                SimulatedTime += dt;

                _pool.TickExpirations(SimulatedTime, _onSlotExpired);

                if (_pool.ActiveCount == 0 || clampedDt <= 0f)
                    return;

                for (int i = 0; i < MaxSeveredLimbs; i++)
                {
                    if (!_pool.IsSlotActive(i))
                        continue;

                    LimbChunkSlot slot = _pool.GetItem(i);
                    if (slot.Settled)
                        continue;

                    slot.AgeSec += clampedDt;
                    if (!CoopGoreSettings.ReducedGoreEnabled && slot.AgeSec < 2.2f && slot.DripsEmitted < 16)
                    {
                        slot.DripTimerSec += clampedDt;
                        while (slot.DripTimerSec >= 0.08f && slot.DripsEmitted < 16)
                        {
                            slot.DripTimerSec -= 0.08f;
                            slot.DripsEmitted++;
                            CoopArterialSprayPool sprayPool = CoopArterialSprayPool.Instance;
                            if (sprayPool != null)
                            {
                                Vector3 curVel = slot.Body != null ? slot.Body.linearVelocity : slot.Velocity;
                                sprayPool.SpawnDrippingBloodPacket(
                                    slot.Transform.position,
                                    curVel * 0.55f + Vector3.down * 0.8f,
                                    volumeAreaM2: 0.085f);
                            }
                        }
                    }

                    bool justSettled = false;
                    if (slot.Body != null && !slot.Body.isKinematic)
                    {
                        if (slot.AgeSec >= LimbMinSettleDelaySec &&
                            slot.Body.linearVelocity.sqrMagnitude < LimbSleepSpeedSq &&
                            slot.Body.angularVelocity.sqrMagnitude < LimbSleepSpeedSq)
                        {
                            slot.Body.linearVelocity = Vector3.zero;
                            slot.Body.angularVelocity = Vector3.zero;
                            slot.Body.isKinematic = true;
                            slot.Body.useGravity = false;
                            slot.Body.Sleep();
                            slot.Settled = true;
                            justSettled = true;
                        }
                    }
                    else
                    {
                        slot.Settled = true;
                        justSettled = true;
                    }

                    if (justSettled && !CoopGoreSettings.ReducedGoreEnabled)
                    {
                        CoopArterialSprayPool sprayPool = CoopArterialSprayPool.Instance;
                        if (sprayPool != null)
                        {
                            Vector3 settleOrigin = slot.Transform.position + Vector3.up * 0.08f;
                            sprayPool.SpawnDrippingBloodPacket(settleOrigin + new Vector3(0.05f, 0f, 0f), Vector3.down * 1.4f, volumeAreaM2: 0.11f);
                            sprayPool.SpawnDrippingBloodPacket(settleOrigin + new Vector3(-0.05f, 0f, 0.04f), Vector3.down * 1.4f, volumeAreaM2: 0.11f);
                            sprayPool.SpawnDrippingBloodPacket(settleOrigin + new Vector3(0.02f, 0f, -0.05f), Vector3.down * 1.4f, volumeAreaM2: 0.11f);
                            sprayPool.SpawnDrippingBloodPacket(settleOrigin + new Vector3(-0.04f, 0f, -0.04f), Vector3.down * 1.4f, volumeAreaM2: 0.11f);
                        }
                    }
                }
            }
        }

        private bool TrySelectClosestWorldFloorHit(int hitCount, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _floorHits[i];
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

        private Mesh SelectChunkMesh(byte dismemberFlag, out float halfHeight, out Vector3 colliderSize)
        {
            if ((dismemberFlag & DismemberFlags.Head) != 0)
            {
                halfHeight = 0.13f;
                colliderSize = new Vector3(0.26f, 0.26f, 0.26f);
                return _headMesh;
            }

            if ((dismemberFlag & DismemberFlags.AllLegs) != 0)
            {
                halfHeight = 0.09f;
                colliderSize = new Vector3(0.18f, 0.52f, 0.18f);
                return _legMesh;
            }

            halfHeight = 0.07f;
            colliderSize = new Vector3(0.14f, 0.42f, 0.14f);
            return _armMesh;
        }

        private LimbChunkSlot CreateSlot(Transform parent, int index)
        {
            var go = new GameObject($"SeveredLimbChunk_{index}");
            go.layer = LimbLayer;
            go.transform.SetParent(parent, false);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _armMesh;

            var mr = go.AddComponent<MeshRenderer>();
            if (_sharedSubmeshMaterials != null)
                mr.sharedMaterials = _sharedSubmeshMaterials;
            else
                mr.sharedMaterial = _sharedMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = false;
            box.sharedMaterial = _limbPhysMaterial;
            box.enabled = false;

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 2.6f;
            rb.linearDamping = 0.28f;
            rb.angularDamping = 0.45f;
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            go.SetActive(false);

            return new LimbChunkSlot
            {
                Root = go,
                Transform = go.transform,
                MeshFilter = mf,
                Renderer = mr,
                Collider = box,
                Body = rb,
                Block = new MaterialPropertyBlock(),
                HalfHeight = 0.10f
            };
        }

        private void EnsureLimbLayerAndMaterial()
        {
            Physics.IgnoreLayerCollision(LimbLayer, LimbLayer, true);
            Physics.IgnoreLayerCollision(LimbLayer, CoopZombieRagdollBuilder.EnemyHitRegionLayer, true);
            Physics.IgnoreLayerCollision(LimbLayer, CoopZombieRagdollBuilder.ZombieRagdollLayer, true);
            Physics.IgnoreLayerCollision(LimbLayer, CoopZombieRagdollBuilder.ViewModelLayer, true);
            Physics.IgnoreLayerCollision(LimbLayer, CoopZombieRagdollBuilder.FirstPersonViewModelLayer, true);
            Physics.IgnoreLayerCollision(LimbLayer, CoopZombieRagdollBuilder.ThirdPersonLocalBodyLayer, true);

            if (_limbPhysMaterial == null)
            {
                _limbPhysMaterial = new PhysicsMaterial("SeveredLimbPhysMat")
                {
                    dynamicFriction = 0.50f,
                    staticFriction = 0.58f,
                    bounciness = 0.36f,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Average
                };
            }
        }

        private void ResolveSharedMaterial(CoopPolygonThemeCatalog catalog)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null)
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");

            if (_sharedMaterial == null)
            {
                if (catalog != null)
                {
                    _ownedMaterial = catalog.CreateRuntimeLitMaterial(Color.white, 0.18f);
                    _sharedMaterial = _ownedMaterial;
                }
                else
                {
                    _ownedMaterial = new Material(shader);
                    _ownedMaterial.SetColor(BaseColorId, Color.white);
                    if (_ownedMaterial.HasProperty("_Smoothness"))
                        _ownedMaterial.SetFloat("_Smoothness", 0.18f);
                    _sharedMaterial = _ownedMaterial;
                }
            }

            if (_wetFleshCapMaterial == null)
            {
                Color crimsonFlesh = new Color(0.38f, 0.025f, 0.025f, 1f);
                _wetFleshCapMaterial = catalog != null
                    ? catalog.CreateRuntimeLitMaterial(crimsonFlesh, 0.85f)
                    : new Material(shader);
                _wetFleshCapMaterial.SetColor(BaseColorId, crimsonFlesh);
                if (_wetFleshCapMaterial.HasProperty(ColorId))
                    _wetFleshCapMaterial.SetColor(ColorId, crimsonFlesh);
                if (_wetFleshCapMaterial.HasProperty("_Smoothness"))
                    _wetFleshCapMaterial.SetFloat("_Smoothness", 0.85f);
                _wetFleshCapMaterial.hideFlags = HideFlags.HideAndDontSave;
            }

            _sharedSubmeshMaterials = new[] { _sharedMaterial, _wetFleshCapMaterial };
        }

        private void BuildFacetedFractureMeshes()
        {
            _headMesh = CoopProductionMeshFactory.BuildSeveredHeadFragmentMesh();
            _armMesh = CoopProductionMeshFactory.BuildSeveredArmLimbMesh();
            _legMesh = CoopProductionMeshFactory.BuildSeveredLegLimbMesh();
        }

        private void OnReducedGoreChanged(bool reducedGore)
        {
            if (reducedGore)
                ClearAllLimbs();
        }

        private void OnSceneUnloaded(Scene scene)
        {
            ClearAllLimbs();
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

        private void DestroyOwnedAssets()
        {
            DestroyUnityObject(ref _headMesh);
            DestroyUnityObject(ref _armMesh);
            DestroyUnityObject(ref _legMesh);
            DestroyUnityObject(ref _ownedMaterial);
            DestroyUnityObject(ref _wetFleshCapMaterial);
            _sharedMaterial = null;
            _sharedSubmeshMaterials = null;
        }

        private static void DestroyUnityObject<T>(ref T obj) where T : UnityEngine.Object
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
