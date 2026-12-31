using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// 64-slot pre-warmed zero-GC physical Rigidbody chunk pool for caliber-driven debris ejection
    /// (concrete lumps, wood splinters, glass shards, scorched fragments) that physically bounce
    /// across floors and walls without blocking player movement or zombie NavMesh/colliders.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopPhysicalChunkPool : MonoBehaviour, IBallisticSurfaceImpactListener
    {
        public const int ChunkPoolCapacity = 64;
        public const int ChunkPhysicsLayer = 2; // Ignore Raycast
        public const float SleepQuietThresholdSec = 2.2f;
        public const float ShrinkDurationSec = 0.65f;

        private struct ChunkSlot
        {
            public bool Active;
            public GameObject Go;
            public Transform Tr;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public BoxCollider Box;
            public Rigidbody Rb;
            public Vector3 BaseScale;
            public float HoldDurationSec;
            public float AgeSec;
            public float QuietSec;
            public bool Slept;
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly ChunkSlot[] _slots = new ChunkSlot[ChunkPoolCapacity];
        private readonly Collider[] _ignoredActors = new Collider[4];
        private int _ignoredActorCount;
        private int _cursor;
        private bool _prewarmed;
        private bool _steppedExternally;

        private Mesh _concreteChunkMesh;
        private Mesh _woodSplinterMesh;
        private Mesh _glassShardMesh;
        private Material _concreteMat;
        private Material _woodMat;
        private Material _glassMat;
        private Material _scorchedMat;

        public static CoopPhysicalChunkPool Instance { get; private set; }

        public int ActiveChunkCount { get; private set; }
        public int TotalChunksSpawned { get; private set; }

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
            EnsurePoolRegistered();
        }

        private void OnDisable()
        {
            CoopBallisticProjectilePool.Instance?.UnregisterImpactListener(this);
        }

        private void OnDestroy()
        {
            if (_concreteChunkMesh != null) { Destroy(_concreteChunkMesh); _concreteChunkMesh = null; }
            if (_woodSplinterMesh != null) { Destroy(_woodSplinterMesh); _woodSplinterMesh = null; }
            if (_glassShardMesh != null) { Destroy(_glassShardMesh); _glassShardMesh = null; }
            if (_concreteMat != null) { Destroy(_concreteMat); _concreteMat = null; }
            if (_woodMat != null) { Destroy(_woodMat); _woodMat = null; }
            if (_glassMat != null) { Destroy(_glassMat); _glassMat = null; }
            if (_scorchedMat != null) { Destroy(_scorchedMat); _scorchedMat = null; }

            if (Instance == this)
                Instance = null;
        }

        private void Update()
        {
            if (_steppedExternally)
            {
                _steppedExternally = false;
                return;
            }

            if (ActiveChunkCount > 0)
                StepPoolInternal(Time.deltaTime);
        }

        public void EnsurePoolRegistered()
        {
            CoopBallisticProjectilePool.Instance?.RegisterImpactListener(this);
        }

        public void IgnoreActorCollider(Collider col)
        {
            if (col == null)
                return;

            for (int i = 0; i < _ignoredActorCount; i++)
            {
                if (ReferenceEquals(_ignoredActors[i], col))
                    return;
            }

            if (_ignoredActorCount < _ignoredActors.Length)
            {
                _ignoredActors[_ignoredActorCount++] = col;
                if (col.enabled && col.gameObject.activeInHierarchy)
                {
                    for (int s = 0; s < _slots.Length; s++)
                    {
                        if (_slots[s].Active && _slots[s].Box != null && _slots[s].Box.enabled)
                            Physics.IgnoreCollision(_slots[s].Box, col, true);
                    }
                }
            }
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;
            _prewarmed = true;

            // Isolate chunks from zombie hitboxes (8) and ragdolls (9) while colliding with world geometry (0).
            Physics.IgnoreLayerCollision(ChunkPhysicsLayer, 8, true);
            Physics.IgnoreLayerCollision(ChunkPhysicsLayer, 9, true);

            _concreteChunkMesh = BuildConcreteChunkMesh();
            _woodSplinterMesh = BuildWoodSplinterMesh();
            _glassShardMesh = BuildGlassShardMesh();

            Shader litShader = Shader.Find("Universal Render Pipeline/Simple Lit")
                               ?? Shader.Find("Universal Render Pipeline/Lit")
                               ?? Shader.Find("Universal Render Pipeline/Unlit");

            _concreteMat = CreateSharedMat(litShader, "M_LS_PhysChunk_Concrete", new Color(0.26f, 0.28f, 0.30f, 1f));
            _woodMat = CreateSharedMat(litShader, "M_LS_PhysChunk_Wood", new Color(0.46f, 0.32f, 0.18f, 1f));
            _glassMat = CreateSharedMat(litShader, "M_LS_PhysChunk_Glass", new Color(0.76f, 0.90f, 0.96f, 0.85f));
            _scorchedMat = CreateSharedMat(litShader, "M_LS_PhysChunk_Scorched", new Color(0.11f, 0.11f, 0.12f, 1f));

            for (int i = 0; i < _slots.Length; i++)
            {
                var go = new GameObject($"PhysChunk_{i:00}");
                go.layer = ChunkPhysicsLayer;
                go.transform.SetParent(transform, false);

                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = _concreteChunkMesh;

                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _concreteMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;

                var box = go.AddComponent<BoxCollider>();
                box.size = Vector3.one;

                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 1.4f;
                rb.linearDamping = 0.25f;
                rb.angularDamping = 0.35f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.isKinematic = true;
                rb.Sleep();

                go.SetActive(false);

                _slots[i] = new ChunkSlot
                {
                    Active = false,
                    Go = go,
                    Tr = go.transform,
                    Filter = filter,
                    Renderer = renderer,
                    Box = box,
                    Rb = rb
                };
            }
        }

        public void ResetAllChunks()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Active)
                    DeactivateSlot(ref _slots[i]);
            }

            _cursor = 0;
            TotalChunksSpawned = 0;
        }

        public void StepPool(float dt)
        {
            _steppedExternally = true;
            StepPoolInternal(dt);
        }

        public Rigidbody GetActiveChunkRigidbody(int activeIndex)
        {
            int seen = 0;
            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Active)
                    continue;
                if (seen == activeIndex)
                    return _slots[i].Rb;
                seen++;
            }
            return null;
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            EnsurePrewarmed();

            uint seed = impact.ShotId
                      ^ (uint)(impact.PelletIndex * 73856093)
                      ^ (uint)((int)impact.Role * 19349663)
                      ^ 0x517CC1B7u;

            ResolveSpawnProfile(
                in impact,
                seed,
                out int chunkCount,
                out float minSpeed,
                out float maxSpeed,
                out float minScale,
                out float maxScale,
                out float massKg);

            if (chunkCount <= 0)
                return;

            Vector3 normal = impact.Normal.sqrMagnitude > 0.000001f ? impact.Normal.normalized : Vector3.up;
            BuildBasis(normal, out Vector3 tangentA, out Vector3 tangentB);

            Mesh mesh;
            Material mat;
            switch (impact.SurfaceKind)
            {
                case BallisticSurfaceKind.Wood:
                    mesh = _woodSplinterMesh;
                    mat = _woodMat;
                    break;
                case BallisticSurfaceKind.Glass:
                    mesh = _glassShardMesh;
                    mat = _glassMat;
                    break;
                case BallisticSurfaceKind.Metal:
                    mesh = _concreteChunkMesh;
                    mat = _scorchedMat;
                    break;
                default:
                    mesh = _concreteChunkMesh;
                    mat = impact.WeaponId.Value == BalanceCatalog.ArcDisruptorWeaponId ? _scorchedMat : _concreteMat;
                    break;
            }

            Vector3 incoming = impact.IncomingDirection.sqrMagnitude > 0.000001f
                ? impact.IncomingDirection.normalized
                : -normal;
            Vector3 ejectAxis = impact.Role == BallisticImpactRole.PenetrationExit
                ? Vector3.Slerp(normal, incoming, 0.5f).normalized
                : normal;

            for (int c = 0; c < chunkCount; c++)
            {
                int slotIdx = _cursor % _slots.Length;
                _cursor = (_cursor + 1) % _slots.Length;
                ActivateSlot(
                    ref _slots[slotIdx],
                    impact.Point,
                    normal,
                    ejectAxis,
                    tangentA,
                    tangentB,
                    mesh,
                    mat,
                    minSpeed,
                    maxSpeed,
                    minScale,
                    maxScale,
                    massKg,
                    ref seed);
            }
        }

        private void ActivateSlot(
            ref ChunkSlot slot,
            Vector3 hitPoint,
            Vector3 normal,
            Vector3 ejectAxis,
            Vector3 tangentA,
            Vector3 tangentB,
            Mesh mesh,
            Material mat,
            float minSpeed,
            float maxSpeed,
            float minScale,
            float maxScale,
            float massKg,
            ref uint seed)
        {
            if (!slot.Active)
            {
                slot.Active = true;
                ActiveChunkCount++;
            }

            float jitterA = (NextUnitFloat(ref seed) * 2f - 1f) * 0.05f;
            float jitterB = (NextUnitFloat(ref seed) * 2f - 1f) * 0.05f;
            Vector3 spawnPos = hitPoint + normal * 0.07f + tangentA * jitterA + tangentB * jitterB;
            Quaternion rot = Quaternion.Euler(
                NextUnitFloat(ref seed) * 360f,
                NextUnitFloat(ref seed) * 360f,
                NextUnitFloat(ref seed) * 360f);

            float uniformScale = Mathf.Lerp(minScale, maxScale, NextUnitFloat(ref seed));
            Vector3 scale = new Vector3(
                uniformScale * Mathf.Lerp(0.85f, 1.35f, NextUnitFloat(ref seed)),
                uniformScale * Mathf.Lerp(0.65f, 1.15f, NextUnitFloat(ref seed)),
                uniformScale * Mathf.Lerp(0.85f, 1.35f, NextUnitFloat(ref seed)));

            slot.Filter.sharedMesh = mesh;
            slot.Renderer.sharedMaterial = mat;
            slot.BaseScale = scale;
            slot.HoldDurationSec = Mathf.Lerp(6.0f, 10.0f, NextUnitFloat(ref seed));
            slot.AgeSec = 0f;
            slot.QuietSec = 0f;
            slot.Slept = false;

            slot.Tr.SetPositionAndRotation(spawnPos, rot);
            slot.Tr.localScale = scale;
            slot.Go.SetActive(true);

            for (int a = 0; a < _ignoredActorCount; a++)
            {
                Collider actor = _ignoredActors[a];
                if (actor != null && actor.enabled && actor.gameObject.activeInHierarchy && slot.Box.enabled)
                    Physics.IgnoreCollision(slot.Box, actor, true);
            }

            slot.Rb.mass = massKg;
            slot.Rb.isKinematic = false;
            slot.Rb.linearVelocity = Vector3.zero;
            slot.Rb.angularVelocity = Vector3.zero;
            slot.Rb.WakeUp();

            float spreadA = (NextUnitFloat(ref seed) * 2f - 1f) * 0.72f;
            float spreadB = (NextUnitFloat(ref seed) * 2f - 1f) * 0.72f;
            Vector3 ejectDir = (ejectAxis + tangentA * spreadA + tangentB * spreadB + Vector3.up * 0.35f).normalized;
            float speed = Mathf.Lerp(minSpeed, maxSpeed, NextUnitFloat(ref seed));

            slot.Rb.AddForce(ejectDir * (speed * massKg), ForceMode.Impulse);
            Vector3 torque = new Vector3(
                (NextUnitFloat(ref seed) * 2f - 1f) * 0.65f,
                (NextUnitFloat(ref seed) * 2f - 1f) * 0.65f,
                (NextUnitFloat(ref seed) * 2f - 1f) * 0.65f);
            slot.Rb.AddTorque(torque, ForceMode.Impulse);

            TotalChunksSpawned++;
        }

        private void StepPoolInternal(float dt)
        {
            if (dt <= 0f)
                return;

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Active)
                    continue;

                ref ChunkSlot slot = ref _slots[i];
                slot.AgeSec += dt;

                if (!slot.Slept && !slot.Rb.isKinematic)
                {
                    if (slot.Rb.linearVelocity.sqrMagnitude < 0.04f &&
                        slot.Rb.angularVelocity.sqrMagnitude < 0.09f)
                    {
                        slot.QuietSec += dt;
                        if (slot.QuietSec >= SleepQuietThresholdSec)
                        {
                            slot.Slept = true;
                            slot.Rb.Sleep();
                        }
                    }
                    else
                    {
                        slot.QuietSec = 0f;
                    }
                }

                float shrinkStart = slot.HoldDurationSec;
                if (slot.AgeSec >= shrinkStart + ShrinkDurationSec)
                {
                    DeactivateSlot(ref slot);
                    continue;
                }

                if (slot.AgeSec > shrinkStart)
                {
                    float t = (slot.AgeSec - shrinkStart) / ShrinkDurationSec;
                    slot.Tr.localScale = slot.BaseScale * Mathf.Max(0.01f, 1f - t);
                }
            }
        }

        private void DeactivateSlot(ref ChunkSlot slot)
        {
            if (!slot.Active)
                return;

            slot.Active = false;
            if (slot.Rb != null)
            {
                if (!slot.Rb.isKinematic)
                {
                    slot.Rb.linearVelocity = Vector3.zero;
                    slot.Rb.angularVelocity = Vector3.zero;
                }
                slot.Rb.isKinematic = true;
                slot.Rb.Sleep();
            }
            if (slot.Go != null)
                slot.Go.SetActive(false);

            if (ActiveChunkCount > 0)
                ActiveChunkCount--;
        }

        private static void ResolveSpawnProfile(
            in BallisticSurfaceImpactEvent impact,
            uint seed,
            out int count,
            out float minSpeed,
            out float maxSpeed,
            out float minScale,
            out float maxScale,
            out float massKg)
        {
            if (impact.Role == BallisticImpactRole.ShotgunClusterCenter)
            {
                count = 9 + (int)(seed % 4u); // 9..12 jagged chunks
                minSpeed = 4.2f;
                maxSpeed = 8.4f;
                minScale = 0.055f;
                maxScale = 0.115f;
                massKg = 1.6f;
                return;
            }

            if (impact.Role == BallisticImpactRole.ShotgunClusterSatellite)
            {
                count = (impact.PelletIndex & 1) == 0 ? 1 : 0;
                minSpeed = 3.0f;
                maxSpeed = 5.5f;
                minScale = 0.04f;
                maxScale = 0.07f;
                massKg = 0.9f;
                return;
            }

            switch (impact.WeaponId.Value)
            {
                case "wpn_compact_45":
                    count = 2 + (int)(seed & 1u); // 2..3
                    minSpeed = 2.8f;
                    maxSpeed = 5.0f;
                    minScale = 0.048f;
                    maxScale = 0.082f;
                    massKg = 1.1f;
                    break;

                case "wpn_ar556_carbine":
                    count = 3 + (int)(seed & 1u); // 3..4
                    minSpeed = 4.0f;
                    maxSpeed = 7.0f;
                    minScale = 0.052f;
                    maxScale = 0.088f;
                    massKg = 1.3f;
                    break;

                case "wpn_357_revolver":
                case "wpn_mk14_scout":
                    count = 5 + (int)(seed & 1u); // 5..6
                    minSpeed = 5.0f;
                    maxSpeed = 9.0f;
                    minScale = 0.068f;
                    maxScale = 0.115f;
                    massKg = 2.2f;
                    break;

                case "wpn_arc_disruptor":
                    count = 4 + (int)(seed & 1u); // 4..5
                    minSpeed = 4.0f;
                    maxSpeed = 7.5f;
                    minScale = 0.055f;
                    maxScale = 0.095f;
                    massKg = 1.5f;
                    break;

                case "wpn_m870_pump":
                    count = 1 + (int)(seed & 1u); // 1..2 per individual spread pellet
                    minSpeed = 3.2f;
                    maxSpeed = 6.2f;
                    minScale = 0.045f;
                    maxScale = 0.080f;
                    massKg = 1.0f;
                    break;

                case "wpn_m9_9mm":
                default:
                    count = 2;
                    minSpeed = 2.5f;
                    maxSpeed = 4.5f;
                    minScale = 0.042f;
                    maxScale = 0.072f;
                    massKg = 0.9f;
                    break;
            }

            if (impact.SurfaceKind == BallisticSurfaceKind.Metal)
            {
                minScale *= 0.65f;
                maxScale *= 0.65f;
                massKg *= 1.4f;
            }
        }

        private static Material CreateSharedMat(Shader shader, string matName, Color color)
        {
            if (shader == null)
                return null;
            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.DontSave
            };
            if (mat.HasProperty(BaseColorId))
                mat.SetColor(BaseColorId, color);
            else
                mat.color = color;
            return mat;
        }

        private static Mesh BuildConcreteChunkMesh()
        {
            var mesh = new Mesh { name = "ConcreteChunkMesh", hideFlags = HideFlags.DontSave };
            Vector3[] verts =
            {
                new Vector3(-0.42f, -0.35f,  0.40f),
                new Vector3( 0.45f, -0.32f,  0.34f),
                new Vector3( 0.36f,  0.40f,  0.38f),
                new Vector3(-0.38f,  0.34f,  0.42f),
                new Vector3(-0.40f, -0.38f, -0.36f),
                new Vector3( 0.40f, -0.36f, -0.42f),
                new Vector3( 0.44f,  0.35f, -0.35f),
                new Vector3(-0.34f,  0.42f, -0.38f)
            };
            int[] tris =
            {
                0, 2, 1, 0, 3, 2,
                5, 7, 4, 5, 6, 7,
                4, 3, 0, 4, 7, 3,
                1, 6, 5, 1, 2, 6,
                3, 6, 2, 3, 7, 6,
                4, 1, 5, 4, 0, 1
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildWoodSplinterMesh()
        {
            var mesh = new Mesh { name = "WoodBoardSplinterMesh", hideFlags = HideFlags.DontSave };
            Vector3[] verts =
            {
                new Vector3(-0.18f, -0.10f,  0.85f),
                new Vector3( 0.22f, -0.09f,  0.72f),
                new Vector3( 0.16f,  0.11f,  0.76f),
                new Vector3(-0.15f,  0.09f,  0.88f),
                new Vector3(-0.20f, -0.11f, -0.82f),
                new Vector3( 0.19f, -0.10f, -0.86f),
                new Vector3( 0.21f,  0.10f, -0.78f),
                new Vector3(-0.17f,  0.11f, -0.84f)
            };
            int[] tris =
            {
                0, 2, 1, 0, 3, 2,
                5, 7, 4, 5, 6, 7,
                4, 3, 0, 4, 7, 3,
                1, 6, 5, 1, 2, 6,
                3, 6, 2, 3, 7, 6,
                4, 1, 5, 4, 0, 1
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildGlassShardMesh()
        {
            var mesh = new Mesh { name = "GlassShardMesh", hideFlags = HideFlags.DontSave };
            Vector3[] verts =
            {
                new Vector3( 0.00f,  0.55f,  0.08f),
                new Vector3(-0.48f, -0.35f,  0.07f),
                new Vector3( 0.44f, -0.25f,  0.09f),
                new Vector3( 0.00f,  0.55f, -0.08f),
                new Vector3(-0.48f, -0.35f, -0.07f),
                new Vector3( 0.44f, -0.25f, -0.09f)
            };
            int[] tris =
            {
                0, 1, 2,
                5, 4, 3,
                0, 3, 4, 0, 4, 1,
                1, 4, 5, 1, 5, 2,
                2, 5, 3, 2, 3, 0
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void BuildBasis(Vector3 normal, out Vector3 tangentA, out Vector3 tangentB)
        {
            Vector3 refUp = Mathf.Abs(normal.y) > 0.95f ? Vector3.forward : Vector3.up;
            tangentA = Vector3.Cross(refUp, normal).normalized;
            tangentB = Vector3.Cross(normal, tangentA).normalized;
        }

        private static float NextUnitFloat(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00FFFFFFu) / 16777215f;
        }
    }
}
