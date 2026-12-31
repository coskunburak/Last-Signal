using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    public enum DebrisMeshKind : byte
    {
        Chip = 0,
        Splinter = 1,
        Shard = 2
    }

    /// <summary>
    /// 64-slot zero-GC physical impact debris chunk pool driven by analytical ballistic gravity,
    /// single-ray floor-plane bounce, angular tumble, and scale shrink-out (zero Unity Rigidbodies).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopImpactDebrisPool : MonoBehaviour, IBallisticSurfaceImpactListener
    {
        public const int DebrisPoolCapacity = 64;
        public const float GravityAcceleration = 16.5f;
        public const int DebrisLayer = 2;
        public const int FloorProbeMask = ~(1 << 2) & ~(1 << 29);

        private struct DebrisSlot
        {
            public bool Active;
            public GameObject Go;
            public Transform Tr;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public MaterialPropertyBlock Block;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 AngularVelDeg;
            public Vector3 EulerAngles;
            public Vector3 BaseScale;
            public float FloorY;
            public float Restitution;
            public int BounceCount;
            public bool Settled;
            public float AgeSec;
            public float LifetimeSec;
            public float ShrinkDurationSec;
        }

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        private readonly DebrisSlot[] _slots = new DebrisSlot[DebrisPoolCapacity];
        private readonly RaycastHit[] _floorProbeHits = new RaycastHit[4];

        private LightingQualityPreset _qualityPreset = LightingQualityPreset.High;
        private int _activeCapacity = DebrisPoolCapacity;
        private int _cursor;
        private bool _prewarmed;
        private bool _steppedExternally;

        private Mesh _chipMesh;
        private Mesh _splinterMesh;
        private Mesh _shardMesh;
        private Material _opaqueDebrisMat;
        private Material _emissiveDebrisMat;

        public static CoopImpactDebrisPool Instance { get; private set; }

        public LightingQualityPreset CurrentQualityPreset => _qualityPreset;
        public int ActiveCapacity => _activeCapacity;
        public int ActiveDebrisCount { get; private set; }
        public int TotalChunksSpawned { get; private set; }
        public int TotalFloorBounces { get; private set; }
        public DebrisMeshKind LastSpawnedMeshKind { get; private set; }
        public int LastImpactSpawnedCount { get; private set; }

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
            CoopBallisticProjectilePool.Instance?.RegisterImpactListener(this);
        }

        private void OnDisable()
        {
            CoopBallisticProjectilePool.Instance?.UnregisterImpactListener(this);
        }

        private void OnDestroy()
        {
            if (_chipMesh != null) { Destroy(_chipMesh); _chipMesh = null; }
            if (_splinterMesh != null) { Destroy(_splinterMesh); _splinterMesh = null; }
            if (_shardMesh != null) { Destroy(_shardMesh); _shardMesh = null; }
            if (_opaqueDebrisMat != null) { Destroy(_opaqueDebrisMat); _opaqueDebrisMat = null; }
            if (_emissiveDebrisMat != null) { Destroy(_emissiveDebrisMat); _emissiveDebrisMat = null; }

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

            if (ActiveDebrisCount > 0)
                StepPoolInternal(Time.deltaTime);
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;
            _prewarmed = true;

            _chipMesh = BuildChipMesh();
            _splinterMesh = BuildSplinterMesh();
            _shardMesh = BuildShardMesh();

            Shader litShader = Shader.Find("Universal Render Pipeline/Simple Lit")
                               ?? Shader.Find("Universal Render Pipeline/Lit")
                               ?? Shader.Find("Universal Render Pipeline/Unlit");
            Shader unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? litShader;

            _opaqueDebrisMat = new Material(litShader)
            {
                name = "M_LS_ImpactDebris_Opaque",
                hideFlags = HideFlags.DontSave
            };
            _opaqueDebrisMat.SetColor(BaseColorId, Color.white);

            _emissiveDebrisMat = new Material(unlitShader)
            {
                name = "M_LS_ImpactDebris_Emissive",
                hideFlags = HideFlags.DontSave
            };
            _emissiveDebrisMat.SetColor(BaseColorId, new Color(1.0f, 0.72f, 0.25f, 1f));

            for (int i = 0; i < _slots.Length; i++)
            {
                var go = new GameObject($"ImpactDebris_{i:00}");
                go.layer = DebrisLayer;
                go.transform.SetParent(transform, false);

                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = _chipMesh;

                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _opaqueDebrisMat;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

                go.SetActive(false);

                _slots[i] = new DebrisSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Filter = filter,
                    Renderer = renderer,
                    Block = new MaterialPropertyBlock()
                };
            }
        }

        public void ApplyQualityPreset(LightingQualityPreset preset)
        {
            _qualityPreset = preset;
            switch (preset)
            {
                case LightingQualityPreset.Low:
                    _activeCapacity = 16;
                    break;
                case LightingQualityPreset.Medium:
                    _activeCapacity = 36;
                    break;
                case LightingQualityPreset.High:
                default:
                    _activeCapacity = DebrisPoolCapacity;
                    break;
            }

            for (int i = _activeCapacity; i < _slots.Length; i++)
            {
                if (_slots[i].Active)
                    DeactivateSlot(ref _slots[i]);
            }
        }

        public void ResetAllDebris()
        {
            for (int i = 0; i < _slots.Length; i++)
            {
                if (_slots[i].Active)
                    DeactivateSlot(ref _slots[i]);
            }
            _cursor = 0;
            TotalChunksSpawned = 0;
            TotalFloorBounces = 0;
            LastImpactSpawnedCount = 0;
        }

        public void StepPool(float dt)
        {
            _steppedExternally = true;
            StepPoolInternal(dt);
        }

        public void OnBallisticSurfaceImpact(in BallisticSurfaceImpactEvent impact)
        {
            EnsurePrewarmed();
            if (_activeCapacity <= 0)
                return;

            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                impact.WeaponId, impact.OverclockTier, impact.AmmoMod);

            int chunkCount = ResolveChunkCount(in caliber, impact.Role);
            Vector3 normal = impact.Normal.sqrMagnitude > 0.000001f ? impact.Normal.normalized : Vector3.up;
            Vector3 baseDir = ResolveBaseEjectionDirection(in impact, normal);
            float floorY = ResolveFloorY(impact.Point, normal);

            uint seed = impact.ShotId ^ (uint)(impact.PelletIndex * 73856093) ^ (uint)((int)impact.Role * 19349663);
            BuildBasis(baseDir, out Vector3 tangentA, out Vector3 tangentB);

            int spawnedThisImpact = 0;
            for (int c = 0; c < chunkCount; c++)
            {
                uint chunkSeed = DeterministicBallisticsPrng.SplitMix32(seed + (uint)(c * 2654435761u));
                float u0 = DeterministicBallisticsPrng.NextUnitFloat(ref chunkSeed);
                float u1 = DeterministicBallisticsPrng.NextUnitFloat(ref chunkSeed);
                float u2 = DeterministicBallisticsPrng.NextUnitFloat(ref chunkSeed);
                float u3 = DeterministicBallisticsPrng.NextUnitFloat(ref chunkSeed);

                ResolveChunkStyle(
                    in caliber,
                    impact.SurfaceKind,
                    impact.Role,
                    impact.AmmoMod,
                    c,
                    u0,
                    out DebrisMeshKind meshKind,
                    out bool emissive,
                    out Color tint,
                    out Vector3 scale,
                    out float speedMin,
                    out float speedMax,
                    out float restitution);

                float angle = u1 * Mathf.PI * 2f;
                float spread = (impact.Role == BallisticImpactRole.RicochetGouge) ? 0.28f : 0.65f;
                Vector3 ejectDir = (baseDir + (tangentA * Mathf.Cos(angle) + tangentB * Mathf.Sin(angle)) * spread + Vector3.up * (0.18f + u2 * 0.25f)).normalized;
                float speed = Mathf.Lerp(speedMin, speedMax, u3);

                int slotIdx = _cursor % _activeCapacity;
                _cursor = (_cursor + 1) % _activeCapacity;

                ActivateChunkSlot(
                    ref _slots[slotIdx],
                    impact.Point + normal * 0.025f,
                    ejectDir * speed,
                    new Vector3((u0 - 0.5f) * 900f, (u1 - 0.5f) * 900f, (u2 - 0.5f) * 900f),
                    scale,
                    floorY,
                    restitution,
                    Mathf.Lerp(1.4f, 2.8f, u2),
                    meshKind,
                    emissive,
                    tint);

                LastSpawnedMeshKind = meshKind;
                spawnedThisImpact++;
            }

            LastImpactSpawnedCount = spawnedThisImpact;
        }

        private void ActivateChunkSlot(
            ref DebrisSlot slot,
            Vector3 startPos,
            Vector3 velocity,
            Vector3 angularVelDeg,
            Vector3 baseScale,
            float floorY,
            float restitution,
            float lifetimeSec,
            DebrisMeshKind meshKind,
            bool emissive,
            Color tint)
        {
            if (!slot.Active)
            {
                slot.Active = true;
                ActiveDebrisCount++;
            }

            slot.Position = startPos;
            slot.Velocity = velocity;
            slot.AngularVelDeg = angularVelDeg;
            slot.EulerAngles = angularVelDeg * 0.05f;
            slot.BaseScale = baseScale;
            slot.FloorY = floorY;
            slot.Restitution = restitution;
            slot.BounceCount = 0;
            slot.Settled = false;
            slot.AgeSec = 0f;
            slot.LifetimeSec = lifetimeSec;
            slot.ShrinkDurationSec = 0.35f;

            slot.Filter.sharedMesh = meshKind == DebrisMeshKind.Splinter
                ? _splinterMesh
                : (meshKind == DebrisMeshKind.Shard ? _shardMesh : _chipMesh);
            slot.Renderer.sharedMaterial = emissive ? _emissiveDebrisMat : _opaqueDebrisMat;
            slot.Block.SetColor(BaseColorId, tint);
            slot.Block.SetColor(ColorId, tint);
            if (emissive)
                slot.Block.SetColor(EmissionColorId, tint * 1.8f);
            slot.Renderer.SetPropertyBlock(slot.Block);

            slot.Tr.SetPositionAndRotation(startPos, Quaternion.Euler(slot.EulerAngles));
            slot.Tr.localScale = baseScale;
            slot.Go.SetActive(true);
            TotalChunksSpawned++;
        }

        private void StepPoolInternal(float dt)
        {
            if (dt <= 0f || ActiveDebrisCount <= 0)
                return;

            float clampedDt = Mathf.Min(dt, 0.05f);

            for (int i = 0; i < _slots.Length; i++)
            {
                if (!_slots[i].Active)
                    continue;

                StepSingleSlot(ref _slots[i], clampedDt);
            }
        }

        private void StepSingleSlot(ref DebrisSlot slot, float dt)
        {
            slot.AgeSec += dt;
            if (slot.AgeSec >= slot.LifetimeSec)
            {
                DeactivateSlot(ref slot);
                return;
            }

            if (!slot.Settled)
            {
                slot.Velocity.y -= GravityAcceleration * dt;
                slot.Position += slot.Velocity * dt;
                slot.EulerAngles += slot.AngularVelDeg * dt;

                if (slot.Position.y <= slot.FloorY && slot.Velocity.y < 0f)
                {
                    slot.Position.y = slot.FloorY;
                    slot.Velocity.y = -slot.Velocity.y * slot.Restitution;
                    slot.Velocity.x *= 0.68f;
                    slot.Velocity.z *= 0.68f;
                    slot.AngularVelDeg *= 0.62f;
                    slot.BounceCount++;
                    TotalFloorBounces++;

                    if (slot.BounceCount >= 3 || slot.Velocity.sqrMagnitude < 0.12f)
                    {
                        slot.Velocity = Vector3.zero;
                        slot.AngularVelDeg = Vector3.zero;
                        slot.Settled = true;
                    }
                }
            }

            float remaining = slot.LifetimeSec - slot.AgeSec;
            float scaleFactor = remaining < slot.ShrinkDurationSec
                ? Mathf.Clamp01(remaining / slot.ShrinkDurationSec)
                : 1f;

            slot.Tr.SetPositionAndRotation(slot.Position, Quaternion.Euler(slot.EulerAngles));
            slot.Tr.localScale = slot.BaseScale * scaleFactor;
        }

        private void DeactivateSlot(ref DebrisSlot slot)
        {
            if (!slot.Active)
                return;

            slot.Active = false;
            slot.Go.SetActive(false);
            if (ActiveDebrisCount > 0)
                ActiveDebrisCount--;
        }

        private float ResolveFloorY(Vector3 hitPoint, Vector3 normal)
        {
            if (normal.y > 0.5f)
                return hitPoint.y + 0.02f;

            int count = Physics.RaycastNonAlloc(
                hitPoint + normal * 0.05f,
                Vector3.down,
                _floorProbeHits,
                6.0f,
                FloorProbeMask,
                QueryTriggerInteraction.Ignore);

            if (count > 0)
            {
                float bestDist = float.MaxValue;
                float bestY = hitPoint.y - 1.5f;
                for (int i = 0; i < count; i++)
                {
                    if (_floorProbeHits[i].distance < bestDist)
                    {
                        bestDist = _floorProbeHits[i].distance;
                        bestY = _floorProbeHits[i].point.y + 0.02f;
                    }
                }
                return bestY;
            }

            return hitPoint.y - 1.5f;
        }

        private static int ResolveChunkCount(in WeaponCaliberPhysicsSpec caliber, BallisticImpactRole role)
        {
            switch (role)
            {
                case BallisticImpactRole.ShotgunClusterCenter:
                    return 7;
                case BallisticImpactRole.ShotgunClusterSatellite:
                    return 1;
                case BallisticImpactRole.PenetrationExit:
                    return 5;
                case BallisticImpactRole.RicochetGouge:
                    return 4;
                default:
                    return Mathf.Clamp(caliber.BaseDebrisChunkCount, 2, 5);
            }
        }

        private static Vector3 ResolveBaseEjectionDirection(in BallisticSurfaceImpactEvent impact, Vector3 normal)
        {
            if (impact.Role == BallisticImpactRole.PenetrationExit && impact.IncomingDirection.sqrMagnitude > 0.0001f)
                return impact.IncomingDirection.normalized;

            if (impact.Role == BallisticImpactRole.RicochetGouge)
            {
                if (impact.ReflectedDirection.sqrMagnitude > 0.0001f)
                    return impact.ReflectedDirection.normalized;
                if (impact.IncomingDirection.sqrMagnitude > 0.0001f)
                    return Vector3.Reflect(impact.IncomingDirection.normalized, normal).normalized;
            }

            return normal;
        }

        private static void ResolveChunkStyle(
            in WeaponCaliberPhysicsSpec caliber,
            BallisticSurfaceKind surface,
            BallisticImpactRole role,
            AmmoModType ammoMod,
            int chunkIndex,
            float unitRand,
            out DebrisMeshKind meshKind,
            out bool emissive,
            out Color tint,
            out Vector3 scale,
            out float speedMin,
            out float speedMax,
            out float restitution)
        {
            if (caliber.IsEnergyScorch || ammoMod == AmmoModType.ArcChain)
            {
                bool isSpark = (chunkIndex & 1) == 1;
                meshKind = isSpark ? DebrisMeshKind.Splinter : DebrisMeshKind.Chip;
                emissive = isSpark;
                tint = isSpark ? new Color(0.28f, 0.90f, 1.0f, 1f) : new Color(0.14f, 0.14f, 0.16f, 1f);
                scale = isSpark
                    ? new Vector3(0.012f, 0.012f, Mathf.Lerp(0.08f, 0.15f, unitRand))
                    : Vector3.one * Mathf.Lerp(0.028f, 0.055f, unitRand);
                speedMin = 3.2f;
                speedMax = 6.8f;
                restitution = 0.36f;
                return;
            }

            if (role == BallisticImpactRole.RicochetGouge || surface == BallisticSurfaceKind.Metal)
            {
                meshKind = DebrisMeshKind.Splinter;
                emissive = true;
                tint = (chunkIndex & 1) == 0
                    ? new Color(1.0f, 0.72f, 0.22f, 1f)
                    : new Color(1.0f, 0.92f, 0.58f, 1f);
                scale = new Vector3(0.010f, 0.010f, Mathf.Lerp(0.09f, 0.18f, unitRand));
                speedMin = 5.5f;
                speedMax = 10.5f;
                restitution = 0.48f;
                return;
            }

            if (surface == BallisticSurfaceKind.Wood)
            {
                meshKind = DebrisMeshKind.Splinter;
                emissive = false;
                tint = (chunkIndex & 1) == 0
                    ? new Color(0.58f, 0.40f, 0.22f, 1f)
                    : new Color(0.42f, 0.27f, 0.14f, 1f);
                scale = new Vector3(0.015f, 0.015f, Mathf.Lerp(0.11f, 0.22f, unitRand));
                speedMin = 2.8f;
                speedMax = 6.2f;
                restitution = 0.24f;
                return;
            }

            if (surface == BallisticSurfaceKind.Glass)
            {
                meshKind = DebrisMeshKind.Shard;
                emissive = false;
                tint = new Color(0.82f, 0.94f, 0.99f, 0.88f);
                float shardW = Mathf.Lerp(0.032f, 0.068f, unitRand);
                scale = new Vector3(shardW, 0.006f, shardW * 1.35f);
                speedMin = 3.0f;
                speedMax = 6.5f;
                restitution = 0.22f;
                return;
            }

            // Concrete / Asphalt / Plaster / Dirt
            meshKind = DebrisMeshKind.Chip;
            emissive = false;
            float shade = surface == BallisticSurfaceKind.Asphalt
                ? 0.26f
                : (surface == BallisticSurfaceKind.Plaster ? 0.78f : (surface == BallisticSurfaceKind.Dirt ? 0.40f : 0.56f));
            tint = new Color(shade, shade * 0.98f, shade * 0.95f, 1f);
            float chipSize = Mathf.Lerp(0.030f, 0.065f, unitRand);
            scale = new Vector3(chipSize, chipSize * 0.78f, chipSize * 1.15f);
            speedMin = 2.4f;
            speedMax = 5.4f;
            restitution = 0.32f;
        }

        private static Mesh BuildChipMesh()
        {
            var mesh = new Mesh { name = "ProceduralImpactChipMesh" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.4f, -0.4f),
                new Vector3( 0.5f, -0.3f, -0.5f),
                new Vector3( 0.4f,  0.5f, -0.3f),
                new Vector3(-0.4f,  0.4f, -0.5f),
                new Vector3(-0.4f, -0.5f,  0.5f),
                new Vector3( 0.4f, -0.4f,  0.4f),
                new Vector3( 0.5f,  0.4f,  0.5f),
                new Vector3(-0.5f,  0.5f,  0.4f)
            };
            mesh.triangles = new[]
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                2, 3, 7, 2, 7, 6,
                0, 4, 7, 0, 7, 3,
                1, 2, 6, 1, 6, 5
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildSplinterMesh()
        {
            var mesh = new Mesh { name = "ProceduralImpactSplinterMesh" };
            mesh.vertices = new[]
            {
                new Vector3( 0.0f,  0.0f,  0.65f),
                new Vector3(-0.45f, -0.35f, -0.55f),
                new Vector3( 0.45f, -0.35f, -0.55f),
                new Vector3( 0.35f,  0.45f, -0.50f),
                new Vector3(-0.35f,  0.45f, -0.50f)
            };
            mesh.triangles = new[]
            {
                0, 1, 2,
                0, 2, 3,
                0, 3, 4,
                0, 4, 1,
                1, 4, 3,
                1, 3, 2
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh BuildShardMesh()
        {
            var mesh = new Mesh { name = "ProceduralImpactShardMesh" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, -0.4f),
                new Vector3( 0.5f, -0.5f, -0.1f),
                new Vector3( 0.1f, -0.5f,  0.6f),
                new Vector3(-0.4f,  0.5f, -0.3f),
                new Vector3( 0.4f,  0.5f, -0.1f),
                new Vector3( 0.1f,  0.5f,  0.5f)
            };
            mesh.triangles = new[]
            {
                0, 1, 2,
                3, 5, 4,
                0, 3, 4, 0, 4, 1,
                1, 4, 5, 1, 5, 2,
                2, 5, 3, 2, 3, 0
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void BuildBasis(Vector3 forward, out Vector3 right, out Vector3 up)
        {
            Vector3 refUp = Mathf.Abs(forward.y) > 0.99f ? Vector3.forward : Vector3.up;
            right = Vector3.Cross(refUp, forward).normalized;
            up = Vector3.Cross(forward, right).normalized;
        }
    }
}
