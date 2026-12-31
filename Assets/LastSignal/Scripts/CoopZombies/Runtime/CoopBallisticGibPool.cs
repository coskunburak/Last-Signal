using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-03 WP-02: Pre-warmed 40-slot ballistic gib pool.
    /// Spawns 8-10 irregular glossy skull/flesh gibs on HeadObliterated (4 on limb sever)
    /// along the +-30 deg exit cone with 400-900 deg/s spin, probes bounces with RaycastHit[1],
    /// and triggers rate-limited wet floor-bounce plop SFX with 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBallisticGibPool : MonoBehaviour
    {
        public const int PoolCapacity = 40;
        public const int GibVariantCount = 3;
        private const int GibLayer = 2; // Ignore Raycast
        private const float GravityMps2 = 18.0f;
        private const float GibLifetimeSec = 3.80f;
        private const float GibShrinkSec = 0.80f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");
        private static readonly int MetallicId = Shader.PropertyToID("_Metallic");

        private struct GibSlot
        {
            public GameObject Go;
            public Transform Tr;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 AngularVelDeg;
            public Vector3 BaseScale;
            public float AgeSec;
            public float FloorY;
            public bool BouncedOnce;
            public bool Active;
        }

        public static CoopBallisticGibPool Instance { get; private set; }

        private readonly GibSlot[] _gibs = new GibSlot[PoolCapacity];
        private readonly Mesh[] _variantMeshes = new Mesh[GibVariantCount];
        private readonly RaycastHit[] _bounceHits = new RaycastHit[4];
        private readonly Bo6GibBurstSample[] _bo6SampleBuffer = new Bo6GibBurstSample[16];

        private Transform _poolRoot;
        private Material _wetFleshMat;
        private bool _prewarmed;
        private int _nextSlotIndex;
        private int _lastManualFrame = -1;
        private int _surfaceLayerMask = ~((1 << 2) | (1 << 8) | (1 << 9) | (1 << 29) | (1 << 30) | (1 << 31));

        public bool IsPrewarmed => _prewarmed;
        public int ActiveGibCount { get; private set; }
        public int TotalGibsSpawned { get; private set; }
        public int TotalBouncePlopsTriggered { get; private set; }
        public int LastBurstFastCount { get; private set; }
        public int LastBurstMediumCount { get; private set; }
        public int LastBurstHeavyCount { get; private set; }

        public static CoopBallisticGibPool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopBallisticGibPool>();
            if (Instance == null)
            {
                var go = new GameObject("CoopBallisticGibPool");
                Instance = go.AddComponent<CoopBallisticGibPool>();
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

            StepPool(Time.deltaTime);
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;

            BuildAssets();

            var rootGo = new GameObject("BallisticGibPoolRoot");
            rootGo.layer = GibLayer;
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            for (int i = 0; i < PoolCapacity; i++)
            {
                var go = new GameObject("BallisticGib_" + i);
                go.layer = GibLayer;
                go.transform.SetParent(_poolRoot, false);

                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _variantMeshes[i % GibVariantCount];

                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _wetFleshMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;

                go.SetActive(false);

                _gibs[i] = new GibSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Filter = mf,
                    Renderer = mr,
                    Active = false
                };
            }

            ActiveGibCount = 0;
            _prewarmed = true;
        }

        public int SpawnGibBurst(
            Vector3 originWorld,
            Vector3 bulletDirWorld,
            bool isHeadPop,
            float baseSpeedMps,
            float floorY,
            uint seed)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled)
                return 0;

            int count = GoreAudioVfxDomain.ResolveGibCount(isHeadPop, seed);
            var dirDomain = new Float3(bulletDirWorld.x, bulletDirWorld.y, bulletDirWorld.z);
            float safeFloor = (!float.IsNaN(floorY) && !float.IsInfinity(floorY)) ? floorY : originWorld.y - 1.4f;

            for (int i = 0; i < count; i++)
            {
                GoreAudioVfxDomain.ComputeBallisticGibVelocity(
                    dirDomain,
                    baseSpeedMps,
                    i,
                    seed,
                    out Float3 linVel,
                    out Float3 angVel,
                    out float scaleMult);

                int idx = _nextSlotIndex;
                _nextSlotIndex = (_nextSlotIndex + 1) % PoolCapacity;

                ref GibSlot slot = ref _gibs[idx];
                if (!slot.Active)
                    ActiveGibCount++;

                slot.Active = true;
                slot.AgeSec = 0f;
                slot.BouncedOnce = false;
                slot.FloorY = safeFloor + 0.035f;
                slot.Position = originWorld + new Vector3((i - count * 0.5f) * 0.02f, 0.02f, 0f);
                slot.Velocity = new Vector3(linVel.X, linVel.Y, linVel.Z);
                slot.AngularVelDeg = new Vector3(angVel.X, angVel.Y, angVel.Z);
                float baseDim = (isHeadPop ? 0.068f : 0.056f) * scaleMult;
                slot.BaseScale = new Vector3(baseDim, baseDim * 0.85f, baseDim * 1.15f);

                slot.Filter.sharedMesh = _variantMeshes[(int)((seed + (uint)i) % GibVariantCount)];
                slot.Tr.position = slot.Position;
                slot.Tr.localScale = slot.BaseScale;
                slot.Go.SetActive(true);
                TotalGibsSpawned++;
            }

            return count;
        }

        public int SpawnTieredGibBurst(
            Vector3 originWorld,
            Vector3 bulletDirWorld,
            bool isHeadPop,
            float caliberBaseSpeedMps,
            float floorY,
            uint seed)
        {
            EnsurePrewarmed();

            LastBurstFastCount = 0;
            LastBurstMediumCount = 0;
            LastBurstHeavyCount = 0;

            if (CoopGoreSettings.ReducedGoreEnabled)
                return 0;

            int requestedCount = isHeadPop ? Bo6KillFeelDomain.HeadPopGibCount : Bo6KillFeelDomain.LimbSeverGibCount;
            var dirDomain = new Float3(bulletDirWorld.x, bulletDirWorld.y, bulletDirWorld.z);
            int count = Bo6KillFeelDomain.ComputeGibBurst(
                dirDomain,
                caliberBaseSpeedMps,
                requestedCount,
                seed,
                _bo6SampleBuffer);

            float safeFloor = (!float.IsNaN(floorY) && !float.IsInfinity(floorY)) ? floorY : originWorld.y - 1.4f;

            for (int i = 0; i < count; i++)
            {
                Bo6GibBurstSample sample = _bo6SampleBuffer[i];
                switch (sample.Tier)
                {
                    case GibBallisticTier.FastBoneSplinter:
                        LastBurstFastCount++;
                        break;
                    case GibBallisticTier.HeavyLobbedGore:
                        LastBurstHeavyCount++;
                        break;
                    default:
                        LastBurstMediumCount++;
                        break;
                }

                int idx = _nextSlotIndex;
                _nextSlotIndex = (_nextSlotIndex + 1) % PoolCapacity;

                ref GibSlot slot = ref _gibs[idx];
                if (!slot.Active)
                    ActiveGibCount++;

                slot.Active = true;
                slot.AgeSec = 0f;
                slot.BouncedOnce = false;
                slot.FloorY = safeFloor + 0.035f;
                slot.Position = originWorld + new Vector3((i - count * 0.5f) * 0.025f, 0.02f, 0f);
                slot.Velocity = new Vector3(sample.LinearVelocity.X, sample.LinearVelocity.Y, sample.LinearVelocity.Z);
                slot.AngularVelDeg = new Vector3(sample.AngularVelocityDeg.X, sample.AngularVelocityDeg.Y, sample.AngularVelocityDeg.Z);

                float baseDim = (isHeadPop ? 0.068f : 0.056f) * sample.ScaleMultiplier;
                slot.BaseScale = sample.Tier == GibBallisticTier.FastBoneSplinter
                    ? new Vector3(baseDim * 0.72f, baseDim * 0.65f, baseDim * 1.45f)
                    : new Vector3(baseDim, baseDim * 0.88f, baseDim * 1.15f);

                slot.Filter.sharedMesh = _variantMeshes[(int)sample.Tier % GibVariantCount];
                slot.Tr.position = slot.Position;
                slot.Tr.localScale = slot.BaseScale;
                slot.Go.SetActive(true);
                TotalGibsSpawned++;
            }

            return count;
        }

        public void ClearAll()
        {
            if (!_prewarmed)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (_gibs[i].Active)
                {
                    _gibs[i].Active = false;
                    if (_gibs[i].Go != null)
                        _gibs[i].Go.SetActive(false);
                }
            }
            ActiveGibCount = 0;
        }

        public void StepPool(float dt)
        {
            _lastManualFrame = Time.frameCount;
            if (!_prewarmed || ActiveGibCount <= 0)
                return;

            float clampedDt = GoreAudioVfxDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                ref GibSlot slot = ref _gibs[i];
                if (!slot.Active)
                    continue;

                slot.AgeSec += clampedDt;
                if (slot.AgeSec >= GibLifetimeSec)
                {
                    slot.Active = false;
                    slot.Go.SetActive(false);
                    if (ActiveGibCount > 0)
                        ActiveGibCount--;
                    continue;
                }

                slot.Velocity.y -= GravityMps2 * clampedDt;
                Vector3 nextPos = slot.Position + slot.Velocity * clampedDt;
                Vector3 stepDelta = nextPos - slot.Position;
                float stepDist = stepDelta.magnitude;

                if (stepDist > 0.001f)
                {
                    int hitCount = Physics.RaycastNonAlloc(
                        slot.Position,
                        stepDelta / stepDist,
                        _bounceHits,
                        stepDist + 0.035f,
                        _surfaceLayerMask,
                        QueryTriggerInteraction.Ignore);

                    if (TrySelectWorldBounceHit(hitCount, out RaycastHit hit))
                    {
                        nextPos = hit.point + hit.normal * 0.035f;
                        slot.Velocity = Vector3.Reflect(slot.Velocity, hit.normal) * 0.38f;
                        slot.AngularVelDeg *= 0.48f;
                        if (hit.normal.y >= 0.55f)
                            slot.FloorY = Mathf.Max(slot.FloorY, hit.point.y + 0.035f);
                        NotifyGibSurfaceBounce(nextPos, hit.normal, ref slot);
                    }
                }

                if (nextPos.y <= slot.FloorY)
                {
                    nextPos.y = slot.FloorY;
                    if (slot.Velocity.y < -0.55f)
                    {
                        slot.Velocity.y = -slot.Velocity.y * 0.30f;
                        slot.Velocity.x *= 0.55f;
                        slot.Velocity.z *= 0.55f;
                        slot.AngularVelDeg *= 0.45f;
                        NotifyGibSurfaceBounce(nextPos, Vector3.up, ref slot);
                    }
                    else
                    {
                        slot.Velocity = Vector3.zero;
                        slot.AngularVelDeg = Vector3.zero;
                    }
                }

                slot.Position = nextPos;
                slot.Tr.position = nextPos;
                if (slot.AngularVelDeg.sqrMagnitude > 0.01f)
                    slot.Tr.Rotate(slot.AngularVelDeg * clampedDt, Space.Self);

                float remaining = GibLifetimeSec - slot.AgeSec;
                if (remaining < GibShrinkSec)
                {
                    float s = Mathf.Clamp01(remaining / GibShrinkSec);
                    slot.Tr.localScale = slot.BaseScale * s;
                }
            }
        }

        private bool TrySelectWorldBounceHit(int hitCount, out RaycastHit bestHit)
        {
            bestHit = default;
            float bestDist = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit candidate = _bounceHits[i];
                Collider col = candidate.collider;
                if (col == null || col.isTrigger || col is CharacterController)
                    continue;
                if (col.GetComponent<CoopZombieHitbox>() != null || col.GetComponentInParent<CoopZombieAgent>() != null)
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

        private void NotifyGibSurfaceBounce(Vector3 worldPos, Vector3 hitNormal, ref GibSlot slot)
        {
            if (!CoopGoreSettings.ReducedGoreEnabled)
            {
                CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;
                if (decalPool != null)
                {
                    if (Mathf.Abs(hitNormal.y) < 0.55f)
                        decalPool.StampPhysicsWallOrPropSplatter(worldPos, hitNormal, slot.Velocity, sizeScale: 0.88f);
                    else
                        decalPool.AccumulateFloorBloodAtHit(worldPos, hitNormal, addedAreaM2: 0.095f);
                }
            }

            if (slot.BouncedOnce)
                return;

            slot.BouncedOnce = true;
            bool played = false;
            CoopBo6KillAudioController bo6Audio = CoopBo6KillAudioController.Instance;
            if (bo6Audio != null && bo6Audio.TriggerFloorDropPlop(worldPos, 0.42f))
                played = true;

            CoopGoreCrunchAudioController crunch = CoopGoreCrunchAudioController.Instance;
            if (!played && crunch != null && crunch.TriggerWetFloorPlop(worldPos, 0.42f))
                played = true;

            if (played)
                TotalBouncePlopsTriggered++;
        }

        private void HandleReducedGoreChanged(bool reduced)
        {
            if (reduced)
                ClearAll();
        }

        private void BuildAssets()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null)
                ?? Shader.Find("Standard")
                ?? Shader.Find("Sprites/Default");

            _wetFleshMat = new Material(urpLit)
            {
                name = "SGore03_BallisticGibWetFlesh",
                hideFlags = HideFlags.HideAndDontSave
            };
            Color wetCrimson = new Color(0.48f, 0.022f, 0.025f, 1f);
            _wetFleshMat.color = wetCrimson;
            if (_wetFleshMat.HasProperty(BaseColorId))
                _wetFleshMat.SetColor(BaseColorId, wetCrimson);
            if (_wetFleshMat.HasProperty(ColorId))
                _wetFleshMat.SetColor(ColorId, wetCrimson);
            if (_wetFleshMat.HasProperty(SmoothnessId))
                _wetFleshMat.SetFloat(SmoothnessId, 0.92f);
            if (_wetFleshMat.HasProperty(MetallicId))
                _wetFleshMat.SetFloat(MetallicId, 0.05f);

            _variantMeshes[0] = CreateIrregularGibMesh("SGore03_GibMesh_0", new Vector3(0.08f, 0.04f, -0.05f));
            _variantMeshes[1] = CreateIrregularGibMesh("SGore03_GibMesh_1", new Vector3(-0.07f, -0.05f, 0.08f));
            _variantMeshes[2] = CreateIrregularGibMesh("SGore03_GibMesh_2", new Vector3(0.05f, 0.09f, 0.06f));
        }

        private static Mesh CreateIrregularGibMesh(string meshName, Vector3 skew)
        {
            var mesh = new Mesh { name = meshName, hideFlags = HideFlags.HideAndDontSave };
            Vector3[] verts =
            {
                new Vector3( 0.00f,  0.58f,  0.10f) + skew,
                new Vector3( 0.52f,  0.12f,  0.34f),
                new Vector3( 0.32f, -0.45f, -0.42f) - skew * 0.5f,
                new Vector3(-0.48f, -0.22f, -0.35f),
                new Vector3(-0.38f,  0.28f,  0.46f) + skew * 0.4f,
                new Vector3( 0.05f, -0.55f,  0.28f)
            };
            int[] tris =
            {
                0, 1, 4,  0, 4, 3,  0, 3, 2,  0, 2, 1,
                5, 4, 1,  5, 3, 4,  5, 2, 3,  5, 1, 2
            };
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private void CleanupAssets()
        {
            for (int i = 0; i < _variantMeshes.Length; i++)
            {
                if (_variantMeshes[i] != null)
                {
                    if (Application.isPlaying)
                        Destroy(_variantMeshes[i]);
                    else
                        DestroyImmediate(_variantMeshes[i]);
                    _variantMeshes[i] = null;
                }
            }

            if (_wetFleshMat != null)
            {
                if (Application.isPlaying)
                    Destroy(_wetFleshMat);
                else
                    DestroyImmediate(_wetFleshMat);
                _wetFleshMat = null;
            }

            _prewarmed = false;
        }
    }
}
