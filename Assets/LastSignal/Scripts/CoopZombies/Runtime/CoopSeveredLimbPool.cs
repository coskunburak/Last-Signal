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
        private const float GravityMps2 = 18.0f;

        private static readonly ProfilerMarker StepMarker = new ProfilerMarker("LastSignal.Combat.SeveredLimbPoolStep");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        public static CoopSeveredLimbPool Instance { get; private set; }

        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;

        private sealed class LimbChunkSlot
        {
            public GameObject Root;
            public Transform Transform;
            public MeshFilter MeshFilter;
            public MeshRenderer Renderer;
            public BoxCollider Collider;
            public MaterialPropertyBlock Block;
            public Vector3 Velocity;
            public Vector3 AngularVelocity;
            public float HalfHeight;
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

            _onSlotExpired = slot =>
            {
                slot.Velocity = Vector3.zero;
                slot.AngularVelocity = Vector3.zero;
                slot.Settled = false;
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
            if (slot.Collider != null)
            {
                slot.Collider.center = Vector3.zero;
                slot.Collider.size = colliderSize;
                slot.Collider.isTrigger = true;
                slot.Collider.enabled = false;
            }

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
                ? Mathf.Clamp((3.5f + 1.5f * DeterministicBallisticsPrng.NextUnitFloat(ref seed)) * clampedImpulse, 3.5f, 5.5f)
                : (2.6f + 0.6f * DeterministicBallisticsPrng.NextUnitFloat(ref seed)) * clampedImpulse;
            float upwardBoost = 2.1f * Mathf.Lerp(1.0f, clampedImpulse, 0.55f);
            Vector3 lateral = Vector3.Cross(Vector3.up, dir);
            if (lateral.sqrMagnitude < 0.0001f)
                lateral = Vector3.right;
            else
                lateral.Normalize();

            slot.Velocity = dir * speedScale + lateral * (0.45f * lateralSign * clampedImpulse) + Vector3.up * upwardBoost;
            slot.AngularVelocity = new Vector3(
                260f * lateralSign * clampedImpulse,
                340f * clampedImpulse,
                -210f * lateralSign * clampedImpulse);
            slot.Settled = false;
            LastSpawnedVelocity = slot.Velocity;

            slot.Block.SetColor(BaseColorId, archetypeTint);
            slot.Block.SetColor(ColorId, archetypeTint);
            slot.Renderer.SetPropertyBlock(slot.Block);
            slot.Root.SetActive(true);

            spawnedRoot = slot.Root;
            return true;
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

                    slot.Velocity.y -= GravityMps2 * clampedDt;
                    Vector3 motion = slot.Velocity * clampedDt;
                    float dist = motion.magnitude;

                    if (dist > 0.0001f && slot.Velocity.y <= 0.25f)
                    {
                        Vector3 probeOrigin = slot.Transform.position + Vector3.up * 0.05f;
                        int hitCount = Physics.RaycastNonAlloc(
                            probeOrigin,
                            motion / dist,
                            _floorHits,
                            dist + slot.HalfHeight + 0.06f,
                            FloorProbeMask,
                            QueryTriggerInteraction.Ignore);

                        if (TrySelectClosestWorldFloorHit(hitCount, out RaycastHit hit))
                        {
                            Vector3 landedPos = hit.point + hit.normal * slot.HalfHeight;
                            if (Mathf.Abs(slot.Velocity.y) > 2.0f)
                            {
                                slot.Transform.position = landedPos;
                                slot.Velocity = new Vector3(
                                    slot.Velocity.x * 0.35f,
                                    Mathf.Abs(slot.Velocity.y) * 0.28f,
                                    slot.Velocity.z * 0.35f);
                                slot.AngularVelocity *= 0.45f;
                            }
                            else
                            {
                                slot.Transform.position = landedPos;
                                slot.Velocity = Vector3.zero;
                                slot.AngularVelocity = Vector3.zero;
                                slot.Settled = true;
                            }
                            continue;
                        }
                    }

                    slot.Transform.position += motion;
                    slot.Transform.Rotate(slot.AngularVelocity * clampedDt, Space.Self);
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
            mr.sharedMaterial = _sharedMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.enabled = false;

            go.SetActive(false);

            return new LimbChunkSlot
            {
                Root = go,
                Transform = go.transform,
                MeshFilter = mf,
                Renderer = mr,
                Collider = box,
                Block = new MaterialPropertyBlock(),
                HalfHeight = 0.10f
            };
        }

        private void ResolveSharedMaterial(CoopPolygonThemeCatalog catalog)
        {
            if (_sharedMaterial != null)
                return;

            if (catalog != null)
            {
                _ownedMaterial = catalog.CreateRuntimeLitMaterial(Color.white, 0.18f);
                _sharedMaterial = _ownedMaterial;
                return;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null)
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");

            _ownedMaterial = new Material(shader);
            _ownedMaterial.SetColor(BaseColorId, Color.white);
            if (_ownedMaterial.HasProperty("_Smoothness"))
                _ownedMaterial.SetFloat("_Smoothness", 0.18f);
            _sharedMaterial = _ownedMaterial;
        }

        private void BuildFacetedFractureMeshes()
        {
            // Head chunk: faceted cranium + jagged neck fracture bevel (~0.26 x 0.28 x 0.28 m)
            _headMesh = BuildFacetedChunkMesh(
                "CoopSeveredHeadChunkMesh",
                sides: 6,
                yLevels: new[] { -0.14f, -0.05f, 0.08f, 0.14f },
                radiiX: new[] { 0.085f, 0.125f, 0.130f, 0.075f },
                radiiZ: new[] { 0.095f, 0.135f, 0.140f, 0.080f },
                midBendZ: 0.015f,
                bottomSlantY: 0.025f);

            // Arm chunk: slender tapered forearm/bicep fracture prism (~0.14 x 0.42 x 0.14 m)
            _armMesh = BuildFacetedChunkMesh(
                "CoopSeveredArmChunkMesh",
                sides: 5,
                yLevels: new[] { -0.21f, -0.04f, 0.12f, 0.21f },
                radiiX: new[] { 0.045f, 0.062f, 0.070f, 0.052f },
                radiiZ: new[] { 0.045f, 0.060f, 0.068f, 0.050f },
                midBendZ: 0.020f,
                bottomSlantY: 0.032f);

            // Leg chunk: thicker bent thigh/shin fracture chunk (~0.18 x 0.52 x 0.19 m)
            _legMesh = BuildFacetedChunkMesh(
                "CoopSeveredLegChunkMesh",
                sides: 6,
                yLevels: new[] { -0.26f, -0.06f, 0.11f, 0.26f },
                radiiX: new[] { 0.058f, 0.082f, 0.092f, 0.072f },
                radiiZ: new[] { 0.065f, 0.088f, 0.098f, 0.076f },
                midBendZ: -0.035f,
                bottomSlantY: 0.040f);
        }

        private static Mesh BuildFacetedChunkMesh(
            string meshName,
            int sides,
            float[] yLevels,
            float[] radiiX,
            float[] radiiZ,
            float midBendZ,
            float bottomSlantY)
        {
            int ringCount = yLevels.Length;
            Vector3[,] rings = new Vector3[ringCount, sides];

            for (int r = 0; r < ringCount; r++)
            {
                float bendZ = (r == 1 || r == 2) ? midBendZ : 0f;
                for (int s = 0; s < sides; s++)
                {
                    float angle = (s / (float)sides) * Mathf.PI * 2f;
                    float cos = Mathf.Cos(angle);
                    float sin = Mathf.Sin(angle);
                    float slant = (r == 0) ? cos * bottomSlantY : 0f;
                    rings[r, s] = new Vector3(
                        cos * radiiX[r],
                        yLevels[r] + slant,
                        sin * radiiZ[r] + bendZ);
                }
            }

            // Flat-shaded triangles: side quads + bottom cap + top cap
            int sideTriCount = (ringCount - 1) * sides * 2;
            int capTriCount = sides * 2;
            int totalTris = sideTriCount + capTriCount;
            Vector3[] vertices = new Vector3[totalTris * 3];
            int[] triangles = new int[totalTris * 3];
            int v = 0;

            for (int r = 0; r < ringCount - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int next = (s + 1) % sides;
                    Vector3 b0 = rings[r, s];
                    Vector3 b1 = rings[r, next];
                    Vector3 t0 = rings[r + 1, s];
                    Vector3 t1 = rings[r + 1, next];

                    AddTri(vertices, triangles, ref v, b0, b1, t1);
                    AddTri(vertices, triangles, ref v, b0, t1, t0);
                }
            }

            Vector3 bottomCenter = new Vector3(0f, yLevels[0], 0f);
            Vector3 topCenter = new Vector3(0f, yLevels[ringCount - 1], 0f);

            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddTri(vertices, triangles, ref v, bottomCenter, rings[0, s], rings[0, next]);
                AddTri(vertices, triangles, ref v, topCenter, rings[ringCount - 1, next], rings[ringCount - 1, s]);
            }

            var mesh = new Mesh { name = meshName };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddTri(Vector3[] vertices, int[] triangles, ref int v, Vector3 a, Vector3 b, Vector3 c)
        {
            vertices[v] = a;
            triangles[v] = v;
            v++;
            vertices[v] = b;
            triangles[v] = v;
            v++;
            vertices[v] = c;
            triangles[v] = v;
            v++;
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
            _sharedMaterial = null;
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
