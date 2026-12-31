using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-FEEL-08 WP-02: 100% pre-allocated, 0 B/frame steady-state GC pool for irregular
    /// ballistic gib chunks (30), ragged neck/limb stumps (12), 3-layer blood mist/arterial
    /// particle emitters (8), and a 24-slot FIFO ring-buffer of URP DecalProjectors.
    /// Zero runtime Instantiate/Destroy; honors Reduced Gore accessibility toggle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopGoreVfxPool : MonoBehaviour
    {
        public const int GibPoolCapacity = 30;
        public const int StumpPoolCapacity = 12;
        public const int BloodBurstPoolCapacity = 8;
        public const int DecalPoolCapacity = DismembermentFeelCalculator.DecalPoolCapacity; // 24
        public const float WallDecalMaxDistanceMeters = 5.5f;
        public const float FloorDecalMaxDistanceMeters = 4.0f;
        public const float GibLifetimeSeconds = 4.20f;
        public const float GibShrinkSeconds = 0.65f;
        public const float NeckArterialSpurtSeconds = 2.00f;
        private const int WorldCollisionExcludeMask = (1 << 2) | (1 << 8) | (1 << 9) | (1 << 29) | (1 << 30) | (1 << 31);

        private struct GibSlot
        {
            public GameObject Go;
            public Transform Tr;
            public MeshRenderer Renderer;
            public bool Active;
            public Vector3 Position;
            public Vector3 Velocity;
            public Vector3 AngularVelDeg;
            public Vector3 BaseScale;
            public float AgeSec;
            public float LifetimeSec;
            public float FloorY;
        }

        private struct StumpSlot
        {
            public GameObject Go;
            public Transform Tr;
            public MeshRenderer Renderer;
            public ParticleSystem SpurtPs;
            public bool InUse;
            public bool PendingReparent;
            public Transform AttachedSocket;
            public Vector3 LocalOffset;
            public float ArterialSpurtRemainingSec;
            public float SpurtEmitAccum;
        }

        private struct BloodBurstSlot
        {
            public GameObject Go;
            public Transform Tr;
            public ParticleSystem MistPs;
            public ParticleSystem SprayPs;
            public ParticleSystemRenderer MistRenderer;
            public ParticleSystemRenderer SprayRenderer;
        }

        private struct DecalSlot
        {
            public GameObject Go;
            public Transform Tr;
            public DecalProjector Projector;
            public bool Active;
            public float AgeSec;
            public float HoldDurationSec;
            public float FadeDurationSec;
        }

        public static CoopGoreVfxPool Instance { get; private set; }

        private readonly GibSlot[] _gibs = new GibSlot[GibPoolCapacity];
        private readonly StumpSlot[] _stumps = new StumpSlot[StumpPoolCapacity];
        private readonly BloodBurstSlot[] _bloodBursts = new BloodBurstSlot[BloodBurstPoolCapacity];
        private readonly DecalSlot[] _decals = new DecalSlot[DecalPoolCapacity];
        private readonly RaycastHit[] _decalRayHits = new RaycastHit[4];

        private Transform _poolRoot;
        private Mesh _gibMesh;
        private Mesh _stumpMesh;
        private Material _wetFleshMat;
        private Material _bloodParticleMat;
        private Material _reducedMistMat;
        private Material _decalMaterial;
        private Texture2D _decalTex;
        private Texture2D _mistTex;
        private bool _prewarmed;

        private int _nextGibIndex;
        private int _nextBurstIndex;
        private int _nextDecalIndex;
        private int _pendingReparentCount;
        private int _lastManualUpdateFrame = -1;
        private uint _rngSeed = 0x51F8A201u;
        private int _surfaceLayerMask;

        public int ActiveGibCount { get; private set; }
        public int ActiveStumpCount { get; private set; }
        public int ActiveDecalCount { get; private set; }
        public int LastDecalSlotIndex { get; private set; } = -1;
        public int TotalDecalsPlaced { get; private set; }
        public int TotalGibsLaunched { get; private set; }
        public int TotalBloodBurstsTriggered { get; private set; }
        public bool IsPrewarmed => _prewarmed;

        public static CoopGoreVfxPool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopGoreVfxPool>();
            if (Instance == null)
            {
                var go = new GameObject("CoopGoreVfxPool");
                Instance = go.AddComponent<CoopGoreVfxPool>();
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
            ClearAll(deferReparent: true);
        }

        private void OnDestroy()
        {
            CoopGoreSettings.ReducedGoreChanged -= HandleReducedGoreChanged;
            ClearAll(deferReparent: true);
            CleanupProceduralAssets();
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;

            _surfaceLayerMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

            var rootGo = new GameObject("GorePoolRoot");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            BuildProceduralAssets();
            PrewarmGibs();
            PrewarmStumps();
            PrewarmBloodBursts();
            PrewarmDecals();

            _prewarmed = true;
        }

        public void SpawnGibBurst(
            Vector3 impactWorldPos,
            Vector3 bulletDirectionWorld,
            int gibCount,
            float baseEjectionSpeedMps,
            float floorY,
            uint seed)
        {
            if (gibCount <= 0 || CoopGoreSettings.ReducedGoreEnabled)
                return;

            EnsurePrewarmed();
            Float3 bulletDir = new Float3(bulletDirectionWorld.x, bulletDirectionWorld.y, bulletDirectionWorld.z);

            int clampedCount = gibCount > 8 ? 8 : gibCount;
            for (int i = 0; i < clampedCount; i++)
            {
                GibLaunchImpulse imp = DismembermentFeelCalculator.ComputeGibImpulse(
                    bulletDir,
                    baseEjectionSpeedMps,
                    i,
                    seed);

                int idx = _nextGibIndex;
                _nextGibIndex = (_nextGibIndex + 1) % GibPoolCapacity;

                ref GibSlot slot = ref _gibs[idx];
                if (!slot.Active)
                    ActiveGibCount++;

                slot.Active = true;
                slot.Position = impactWorldPos;
                slot.Velocity = new Vector3(imp.LinearVelocity.X, imp.LinearVelocity.Y, imp.LinearVelocity.Z);
                slot.AngularVelDeg = new Vector3(imp.AngularVelocityDeg.X, imp.AngularVelocityDeg.Y, imp.AngularVelocityDeg.Z);
                slot.BaseScale = new Vector3(0.085f, 0.065f, 0.095f) * imp.ScaleMultiplier;
                slot.AgeSec = 0f;
                slot.LifetimeSec = GibLifetimeSeconds;
                slot.FloorY = Mathf.Min(floorY, impactWorldPos.y - 0.1f) + 0.04f;

                if (slot.Tr != null)
                {
                    slot.Tr.position = slot.Position;
                    slot.Tr.rotation = Quaternion.Euler(i * 47f, i * 83f, i * 29f);
                    slot.Tr.localScale = slot.BaseScale;
                }
                if (slot.Go != null && !slot.Go.activeSelf)
                    slot.Go.SetActive(true);
                if (slot.Renderer != null && !slot.Renderer.enabled)
                    slot.Renderer.enabled = true;

                TotalGibsLaunched++;
            }
        }

        public int AcquireStump(Transform socket, Vector3 localOffset, Vector3 localScale, bool withArterialSpurt)
        {
            if (socket == null || CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            EnsurePrewarmed();
            FlushPendingReparents();

            for (int i = 0; i < StumpPoolCapacity; i++)
            {
                if (_stumps[i].InUse)
                    continue;

                if (_stumps[i].Go == null || _stumps[i].Tr == null)
                    CreateStumpSlot(i);

                ref StumpSlot slot = ref _stumps[i];
                slot.InUse = true;
                slot.PendingReparent = false;
                slot.AttachedSocket = socket;
                slot.LocalOffset = localOffset;
                slot.ArterialSpurtRemainingSec = withArterialSpurt ? NeckArterialSpurtSeconds : 0f;
                slot.SpurtEmitAccum = 0f;

                if (slot.Tr != null)
                {
                    slot.Tr.SetParent(socket, false);
                    slot.Tr.localPosition = localOffset;
                    slot.Tr.localRotation = Quaternion.identity;
                    slot.Tr.localScale = localScale;
                }
                if (slot.Go != null)
                    slot.Go.SetActive(true);
                if (slot.Renderer != null)
                    slot.Renderer.enabled = true;

                ActiveStumpCount++;
                return i;
            }

            return -1;
        }

        public void ReleaseStump(int handle, bool deferReparent = false)
        {
            if ((uint)handle >= StumpPoolCapacity)
                return;

            ref StumpSlot slot = ref _stumps[handle];
            if (!slot.InUse)
                return;

            slot.InUse = false;
            slot.AttachedSocket = null;
            slot.ArterialSpurtRemainingSec = 0f;
            slot.SpurtEmitAccum = 0f;

            if (slot.SpurtPs != null)
                slot.SpurtPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            if (deferReparent)
            {
                if (slot.Renderer != null)
                    slot.Renderer.enabled = false;
                if (!slot.PendingReparent && slot.Tr != null && slot.Tr.parent != _poolRoot)
                {
                    slot.PendingReparent = true;
                    _pendingReparentCount++;
                }
            }
            else
            {
                if (slot.PendingReparent)
                {
                    slot.PendingReparent = false;
                    _pendingReparentCount = Mathf.Max(0, _pendingReparentCount - 1);
                }
                if (slot.Tr != null && _poolRoot != null)
                    slot.Tr.SetParent(_poolRoot, false);
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            ActiveStumpCount = Mathf.Max(0, ActiveStumpCount - 1);
        }

        public void SpawnBloodLayers(Vector3 impactWorldPos, Vector3 exitDirectionWorld, bool isHeadPop, bool reducedGore)
        {
            EnsurePrewarmed();

            Vector3 fwd = exitDirectionWorld.sqrMagnitude > 0.0001f ? exitDirectionWorld.normalized : Vector3.forward;
            int idx = _nextBurstIndex;
            _nextBurstIndex = (_nextBurstIndex + 1) % BloodBurstPoolCapacity;

            ref BloodBurstSlot slot = ref _bloodBursts[idx];
            if (slot.Go != null && !slot.Go.activeSelf)
                slot.Go.SetActive(true);

            if (slot.Tr != null)
            {
                slot.Tr.position = impactWorldPos;
                float pitch = (NextFloat01() - 0.5f) * 28f;
                float yaw = (NextFloat01() - 0.5f) * 34f;
                float roll = NextFloat01() * 360f;
                slot.Tr.rotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(pitch, yaw, roll);
            }

            Material activeMat = reducedGore ? _reducedMistMat : _bloodParticleMat;
            if (slot.MistRenderer != null && activeMat != null)
                slot.MistRenderer.sharedMaterial = activeMat;
            if (slot.SprayRenderer != null && activeMat != null)
                slot.SprayRenderer.sharedMaterial = activeMat;

            if (slot.MistPs != null)
                slot.MistPs.Emit(isHeadPop ? 30 : 16);

            if (!reducedGore && slot.SprayPs != null)
                slot.SprayPs.Emit(isHeadPop ? 42 : 22);

            TotalBloodBurstsTriggered++;
        }

        public int ProjectBloodDecal(Vector3 origin, Vector3 exitDirection, float sizeScale = 1.0f)
        {
            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            Vector3 dir = exitDirection.sqrMagnitude > 0.0001f ? exitDirection.normalized : Vector3.forward;

            CoopExpandingBloodDecalPool unifiedPool = CoopExpandingBloodDecalPool.Instance;
            if (unifiedPool != null)
            {
                int delegatedSlot = unifiedPool.ProjectWallExitSplatter(
                    origin,
                    dir,
                    sizeScale,
                    holdDurationSec: -1f,
                    fadeDurationSec: -1f,
                    requireSolidSurface: true);

                unifiedPool.ScheduleBallisticBloodSpray(
                    origin,
                    dir * 7.5f + Vector3.up * 0.65f,
                    rayCount: 2,
                    severity01: Mathf.Clamp01(sizeScale * 0.75f),
                    seed: _rngSeed++,
                    holdDurationSec: -1f,
                    fadeDurationSec: -1f);

                TotalDecalsPlaced++;
                return delegatedSlot;
            }

            EnsurePrewarmed();

            Vector3 placePos;
            Vector3 placeNormal;

            if (TryFindNonZombieSurface(origin, dir, WallDecalMaxDistanceMeters, out Vector3 wallPos, out Vector3 wallNormal))
            {
                placePos = wallPos + wallNormal * 0.02f;
                placeNormal = wallNormal;
            }
            else
            {
                Vector3 floorOrigin = new Vector3(origin.x + dir.x * 0.45f, origin.y + 0.15f, origin.z + dir.z * 0.45f);
                if (TryFindNonZombieSurface(floorOrigin, Vector3.down, FloorDecalMaxDistanceMeters, out Vector3 floorPos, out Vector3 floorNormal))
                {
                    placePos = floorPos + floorNormal * 0.02f;
                    placeNormal = floorNormal;
                }
                else
                {
                    placePos = new Vector3(origin.x + dir.x * 0.45f, 0.02f, origin.z + dir.z * 0.45f);
                    placeNormal = Vector3.up;
                }
            }

            int slotIndex = _nextDecalIndex;
            _nextDecalIndex = DismembermentFeelCalculator.AdvanceRingIndex(_nextDecalIndex, DecalPoolCapacity);

            ref DecalSlot slot = ref _decals[slotIndex];
            if (!slot.Active)
            {
                slot.Active = true;
                ActiveDecalCount = Mathf.Min(DecalPoolCapacity, ActiveDecalCount + 1);
            }

            slot.AgeSec = 0f;
            slot.HoldDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec;
            slot.FadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec;

            if (slot.Tr != null)
            {
                slot.Tr.position = placePos;
                float rollDeg = NextFloat01() * 360.0f;
                slot.Tr.rotation = Quaternion.LookRotation(-placeNormal, Vector3.up) * Quaternion.Euler(0f, 0f, rollDeg);
            }

            if (slot.Projector != null)
            {
                float s = Mathf.Clamp(sizeScale, 0.60f, 1.40f) * 0.95f;
                slot.Projector.pivot = Vector3.zero;
                slot.Projector.startAngleFade = 35.0f;
                slot.Projector.endAngleFade = 65.0f;
                slot.Projector.size = new Vector3(s, s, 0.45f);
                slot.Projector.fadeFactor = 0.90f;
                slot.Projector.drawDistance = 65f;
                int tileIdx = BloodSplatterKinematicsDomain.SelectFloorDecalTile(_rngSeed + (uint)TotalDecalsPlaced, true);
                Vector4 st = CoopBloodAssetLibrary.ComputeTileST(tileIdx, 2, 2);
                slot.Projector.uvScale = new Vector2(st.x, st.y);
                slot.Projector.uvBias = new Vector2(st.z, st.w);
                slot.Projector.enabled = true;
            }

            if (slot.Go != null && !slot.Go.activeSelf)
                slot.Go.SetActive(true);

            LastDecalSlotIndex = slotIndex;
            TotalDecalsPlaced++;
            return slotIndex;
        }

        public void StepPool(float dt)
        {
            if (!_prewarmed)
                return;

            FlushPendingReparents();

            if (ActiveGibCount <= 0 && ActiveStumpCount <= 0 && ActiveDecalCount <= 0)
                return;

            float safeDt = DismembermentFeelCalculator.ClampDt(dt);
            if (safeDt <= 0f)
                return;

            if (ActiveGibCount > 0)
            {
                for (int i = 0; i < GibPoolCapacity; i++)
                {
                    ref GibSlot slot = ref _gibs[i];
                    if (!slot.Active)
                        continue;

                    slot.AgeSec += safeDt;
                    if (slot.AgeSec >= slot.LifetimeSec)
                    {
                        slot.Active = false;
                        if (slot.Go != null && slot.Go.activeSelf)
                            slot.Go.SetActive(false);
                        ActiveGibCount = Mathf.Max(0, ActiveGibCount - 1);
                        continue;
                    }

                    slot.Velocity.y -= 14.0f * safeDt;
                    slot.Position += slot.Velocity * safeDt;

                    if (slot.Position.y <= slot.FloorY)
                    {
                        slot.Position.y = slot.FloorY;
                        if (slot.Velocity.y < 0f)
                            slot.Velocity.y = -slot.Velocity.y * 0.28f;
                        slot.Velocity.x *= 0.65f;
                        slot.Velocity.z *= 0.65f;
                        slot.AngularVelDeg *= 0.60f;
                    }

                    if (slot.Tr != null)
                    {
                        slot.Tr.position = slot.Position;
                        slot.Tr.Rotate(slot.AngularVelDeg * safeDt, Space.World);

                        float remaining = slot.LifetimeSec - slot.AgeSec;
                        if (remaining < GibShrinkSeconds)
                        {
                            float s = Mathf.Clamp01(remaining / GibShrinkSeconds);
                            slot.Tr.localScale = slot.BaseScale * s;
                        }
                    }
                }
            }

            if (ActiveStumpCount > 0)
            {
                for (int i = 0; i < StumpPoolCapacity; i++)
                {
                    ref StumpSlot slot = ref _stumps[i];
                    if (!slot.InUse || slot.ArterialSpurtRemainingSec <= 0f)
                        continue;

                    slot.ArterialSpurtRemainingSec -= safeDt;
                    slot.SpurtEmitAccum += safeDt;
                    if (slot.SpurtEmitAccum >= 0.04f)
                    {
                        slot.SpurtEmitAccum -= 0.04f;
                        if (slot.SpurtPs != null && !CoopGoreSettings.ReducedGoreEnabled)
                            slot.SpurtPs.Emit(4);
                    }
                }
            }

            if (ActiveDecalCount > 0)
            {
                for (int i = 0; i < DecalPoolCapacity; i++)
                {
                    ref DecalSlot slot = ref _decals[i];
                    if (!slot.Active)
                        continue;

                    slot.AgeSec += safeDt;
                    float alpha01 = VisceralBloodPersistenceDomain.EvaluateHoldFadeAlpha(
                        slot.AgeSec,
                        slot.HoldDurationSec,
                        slot.FadeDurationSec);

                    if (alpha01 <= 0.0001f)
                    {
                        slot.Active = false;
                        slot.AgeSec = 0f;
                        if (slot.Projector != null)
                            slot.Projector.enabled = false;
                        if (slot.Go != null && slot.Go.activeSelf)
                            slot.Go.SetActive(false);
                        ActiveDecalCount = Mathf.Max(0, ActiveDecalCount - 1);
                        continue;
                    }

                    if (slot.Projector != null)
                        slot.Projector.fadeFactor = 0.96f * alpha01;
                }
            }
        }

        public void StepPoolForTesting(float dt)
        {
            _lastManualUpdateFrame = Time.frameCount;
            StepPool(dt);
        }

        public void ClearAll(bool deferReparent = false)
        {
            if (!_prewarmed)
                return;

            for (int i = 0; i < GibPoolCapacity; i++)
            {
                _gibs[i].Active = false;
                if (_gibs[i].Go != null)
                    _gibs[i].Go.SetActive(false);
            }
            ActiveGibCount = 0;

            for (int i = 0; i < StumpPoolCapacity; i++)
                ReleaseStump(i, deferReparent);
            ActiveStumpCount = 0;

            for (int i = 0; i < BloodBurstPoolCapacity; i++)
            {
                if (_bloodBursts[i].MistPs != null)
                    _bloodBursts[i].MistPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (_bloodBursts[i].SprayPs != null)
                    _bloodBursts[i].SprayPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                if (_bloodBursts[i].Go != null)
                    _bloodBursts[i].Go.SetActive(false);
            }

            for (int i = 0; i < DecalPoolCapacity; i++)
            {
                _decals[i].Active = false;
                if (_decals[i].Projector != null)
                    _decals[i].Projector.enabled = false;
                if (_decals[i].Go != null)
                    _decals[i].Go.SetActive(false);
            }
            ActiveDecalCount = 0;
            LastDecalSlotIndex = -1;
            _nextDecalIndex = 0;
        }

        private void Update()
        {
            if (!Application.isPlaying || _lastManualUpdateFrame == Time.frameCount)
                return;

            StepPool(Time.deltaTime);
        }

        private void HandleReducedGoreChanged(bool reduced)
        {
            if (reduced)
                ClearAll();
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
                _decalRayHits,
                maxDistance,
                _surfaceLayerMask,
                QueryTriggerInteraction.Ignore);

            float bestDist = float.MaxValue;
            hitPos = default;
            hitNormal = Vector3.up;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                Collider col = _decalRayHits[i].collider;
                if (col == null || col.isTrigger)
                    continue;
                if (col.GetComponentInParent<CoopZombieAgent>() != null || col.TryGetComponent<CoopZombieHitbox>(out _))
                    continue;

                if (_decalRayHits[i].distance < bestDist)
                {
                    bestDist = _decalRayHits[i].distance;
                    hitPos = _decalRayHits[i].point;
                    hitNormal = _decalRayHits[i].normal;
                    found = true;
                }
            }

            return found;
        }

        private void PrewarmGibs()
        {
            for (int i = 0; i < GibPoolCapacity; i++)
            {
                var go = new GameObject($"GoreGib_{i}");
                go.transform.SetParent(_poolRoot, false);
                var mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = _gibMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _wetFleshMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;
                go.SetActive(false);

                _gibs[i] = new GibSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Renderer = mr,
                    Active = false
                };
            }
        }

        private void PrewarmStumps()
        {
            for (int i = 0; i < StumpPoolCapacity; i++)
                CreateStumpSlot(i);
        }

        private void CreateStumpSlot(int index)
        {
            var go = new GameObject($"GoreStump_{index}");
            go.transform.SetParent(_poolRoot, false);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _stumpMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _wetFleshMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            var spurtGo = new GameObject("ArterialSpurt");
            spurtGo.transform.SetParent(go.transform, false);
            spurtGo.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            ParticleSystem ps = ConfigureBloodParticleSystem(spurtGo, startSpeedMin: 1.8f, startSpeedMax: 4.0f, sizeMin: 0.04f, sizeMax: 0.095f, shapeAngle: 22f, lifeMin: 1.75f, lifeMax: 2.65f, gravityMod: 1.60f, maxParticles: 96);
            CoopBloodAssetLibrary.ConfigureTextureSheet4x4(ps);
            var spurtRelay = spurtGo.AddComponent<CoopPhysicsBloodCollisionRelay>();
            spurtRelay.Configure(ps, ~WorldCollisionExcludeMask, volumeAreaPerHitM2: 0.018f, dropletSizeScale: 0.78f, minImpactIntervalSec: 0.008f, preferAnimatedWallDrip: true, bounce: 0.015f, dampen: 0.94f, lifetimeLoss: 0.84f);
            var psr = spurtGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null)
            {
                if (_bloodParticleMat != null)
                    psr.sharedMaterial = _bloodParticleMat;
                psr.renderMode = ParticleSystemRenderMode.Stretch;
                psr.velocityScale = 0.025f;
                psr.lengthScale = 1.25f;
            }

            go.SetActive(false);

            _stumps[index] = new StumpSlot
            {
                Go = go,
                Tr = go.transform,
                Renderer = mr,
                SpurtPs = ps,
                InUse = false,
                PendingReparent = false
            };
        }

        private void FlushPendingReparents()
        {
            if (_pendingReparentCount <= 0)
                return;

            for (int i = 0; i < StumpPoolCapacity; i++)
            {
                ref StumpSlot slot = ref _stumps[i];
                if (!slot.PendingReparent)
                    continue;

                slot.PendingReparent = false;
                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                    slot.Tr.localScale = Vector3.one;
                    if (slot.Go != null)
                        slot.Go.SetActive(false);
                }
            }

            _pendingReparentCount = 0;
        }

        private void PrewarmBloodBursts()
        {
            for (int i = 0; i < BloodBurstPoolCapacity; i++)
            {
                var go = new GameObject($"BloodBurst_{i}");
                go.transform.SetParent(_poolRoot, false);

                var mistGo = new GameObject("BloodMist");
                mistGo.transform.SetParent(go.transform, false);
                ParticleSystem mistPs = ConfigureBloodParticleSystem(mistGo, startSpeedMin: 1.4f, startSpeedMax: 3.6f, sizeMin: 0.12f, sizeMax: 0.30f, shapeAngle: 52f, lifeMin: 1.65f, lifeMax: 2.55f, gravityMod: 1.60f, maxParticles: 96);
                CoopBloodAssetLibrary.ConfigureTextureSheet4x4(mistPs);
                CoopBloodAssetLibrary.ApplyAirDrag(mistPs, 2.8f, 0.16f);
                CoopBloodAssetLibrary.ApplyOrganicSizeOverLifetime(mistPs, 0.72f);
                var mistRelay = mistGo.AddComponent<CoopPhysicsBloodCollisionRelay>();
                mistRelay.Configure(mistPs, ~WorldCollisionExcludeMask, volumeAreaPerHitM2: 0.020f, dropletSizeScale: 0.82f, minImpactIntervalSec: 0.008f, preferAnimatedWallDrip: true, bounce: 0.015f, dampen: 0.94f, lifetimeLoss: 0.84f);
                var mistRend = mistGo.GetComponent<ParticleSystemRenderer>();
                if (mistRend != null && _bloodParticleMat != null)
                    mistRend.sharedMaterial = _bloodParticleMat;

                var sprayGo = new GameObject("ArterialSpray");
                sprayGo.transform.SetParent(go.transform, false);
                ParticleSystem sprayPs = ConfigureBloodParticleSystem(sprayGo, startSpeedMin: 4.5f, startSpeedMax: 9.2f, sizeMin: 0.045f, sizeMax: 0.11f, shapeAngle: 34f, lifeMin: 1.75f, lifeMax: 2.65f, gravityMod: 1.60f, maxParticles: 96);
                CoopBloodAssetLibrary.ConfigureTextureSheet4x4(sprayPs);
                CoopBloodAssetLibrary.ApplyOrganicSizeOverLifetime(sprayPs, 0.72f);
                var sprayRelay = sprayGo.AddComponent<CoopPhysicsBloodCollisionRelay>();
                sprayRelay.Configure(sprayPs, ~WorldCollisionExcludeMask, volumeAreaPerHitM2: 0.016f, dropletSizeScale: 0.78f, minImpactIntervalSec: 0.008f, preferAnimatedWallDrip: true, bounce: 0.015f, dampen: 0.94f, lifetimeLoss: 0.84f);
                var sprayRend = sprayGo.GetComponent<ParticleSystemRenderer>();
                if (sprayRend != null)
                {
                    if (_bloodParticleMat != null)
                        sprayRend.sharedMaterial = _bloodParticleMat;
                    sprayRend.renderMode = ParticleSystemRenderMode.Stretch;
                    sprayRend.velocityScale = 0.028f;
                    sprayRend.lengthScale = 1.30f;
                }

                go.SetActive(false);

                _bloodBursts[i] = new BloodBurstSlot
                {
                    Go = go,
                    Tr = go.transform,
                    MistPs = mistPs,
                    SprayPs = sprayPs,
                    MistRenderer = mistRend,
                    SprayRenderer = sprayRend
                };
            }
        }

        private void PrewarmDecals()
        {
            for (int i = 0; i < DecalPoolCapacity; i++)
            {
                var go = new GameObject($"GoreDecal_{i}");
                go.transform.SetParent(_poolRoot, false);
                var proj = go.AddComponent<DecalProjector>();
                if (_decalMaterial != null)
                    proj.material = _decalMaterial;
                proj.pivot = Vector3.zero;
                proj.startAngleFade = 35.0f;
                proj.endAngleFade = 65.0f;
                proj.size = new Vector3(0.95f, 0.95f, 0.45f);
                proj.fadeFactor = 0.90f;
                proj.drawDistance = 65f;
                proj.enabled = false;
                go.SetActive(false);

                _decals[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    Active = false
                };
            }
        }

        private static ParticleSystem ConfigureBloodParticleSystem(
            GameObject host,
            float startSpeedMin,
            float startSpeedMax,
            float sizeMin,
            float sizeMax,
            float shapeAngle,
            float lifeMin = 0.32f,
            float lifeMax = 0.72f,
            float gravityMod = 1.15f,
            int maxParticles = 64)
        {
            var ps = host.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.65f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMin, lifeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(startSpeedMin, startSpeedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.gravityModifier = gravityMod;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.66f, 0.56f, 0.56f, 0.88f),
                new Color(1.00f, 0.92f, 0.92f, 0.96f));

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = shapeAngle;
            shape.radius = 0.08f;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private void BuildProceduralAssets()
        {
            _gibMesh = CreateJaggedGibMesh();
            _stumpMesh = CreateRaggedStumpMesh();

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
            if (litShader == null)
                litShader = Shader.Find("Standard");
            if (litShader == null)
                litShader = Shader.Find("Sprites/Default");

            _wetFleshMat = new Material(litShader) { name = "SFeel08_WetCrimsonFlesh", hideFlags = HideFlags.HideAndDontSave };
            Color wetCrimson = new Color(0.34f, 0.03f, 0.03f, 1f);
            _wetFleshMat.color = wetCrimson;
            if (_wetFleshMat.HasProperty("_BaseColor"))
                _wetFleshMat.SetColor("_BaseColor", wetCrimson);
            if (_wetFleshMat.HasProperty("_Smoothness"))
                _wetFleshMat.SetFloat("_Smoothness", 0.85f);
            if (_wetFleshMat.HasProperty("_Metallic"))
                _wetFleshMat.SetFloat("_Metallic", 0.05f);

            Texture2D loadedSplatter = CoopBloodAssetLibrary.GetSplatterAtlas4x4();
            Texture2D loadedDecal = CoopBloodAssetLibrary.GetFloorDecalAtlas2x2();

            _mistTex = CreateSplatterTexture(32, isDecal: false);
            _decalTex = loadedDecal != null ? null : CreateSplatterTexture(64, isDecal: true);

            Shader particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particleShader == null)
                particleShader = Shader.Find("Particles/Standard Unlit");
            if (particleShader == null)
                particleShader = Shader.Find("Sprites/Default");

            _bloodParticleMat = CoopBloodAssetLibrary.CreateLitBloodParticleMaterial(
                "SFeel08_BloodSpray",
                loadedSplatter != null ? loadedSplatter : _mistTex,
                smoothness: 0.88f,
                ambientFloor: 0.20f);

            _reducedMistMat = CreateTransparentParticleMaterial(
                particleShader,
                "SFeel08_ReducedMist",
                _mistTex,
                new Color(0.22f, 0.22f, 0.24f, 0.55f));

            Texture2D activeDecalTex = loadedDecal != null ? loadedDecal : _decalTex;
            _decalMaterial = CoopBloodAssetLibrary.CreateRuntimeWetBloodDecalMaterial(
                "SFeel08_WetBloodDecal",
                isWallDrip: false,
                fallbackTex: activeDecalTex);
        }

        private static Material CreateTransparentParticleMaterial(Shader shader, string matName, Texture2D tex, Color tint)
        {
            var mat = new Material(shader) { name = matName, hideFlags = HideFlags.HideAndDontSave };
            mat.mainTexture = tex;
            mat.color = tint;
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Surface"))
                mat.SetFloat("_Surface", 1.0f);
            if (mat.HasProperty("_Blend"))
                mat.SetFloat("_Blend", 0.0f);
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

            mat.DisableKeyword("_ALPHATEST_ON");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private static Texture2D CreateSplatterTexture(int size, bool isDecal)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = isDecal ? "SFeel08_BloodDecalTex" : "SFeel08_BloodMistTex",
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
                    float edge = isDecal ? (0.64f + 0.16f * Mathf.Sin(angle * 5f) + 0.11f * Mathf.Cos(angle * 3f)) : 0.90f;
                    float alpha = r < edge ? Mathf.Clamp01(1.0f - (r / edge)) : 0f;
                    if (isDecal)
                        alpha = Mathf.SmoothStep(0f, 1f, alpha * 1.35f);
                    Color c = isDecal
                        ? new Color(0.68f, 0.025f, 0.028f, alpha)
                        : new Color(1.0f, 1.0f, 1.0f, alpha);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            return tex;
        }

        private static Mesh CreateJaggedGibMesh()
        {
            var mesh = new Mesh { name = "SFeel08_JaggedGib", hideFlags = HideFlags.HideAndDontSave };
            Vector3[] verts =
            {
                new Vector3( 0.00f,  0.58f,  0.10f),
                new Vector3( 0.52f,  0.12f,  0.34f),
                new Vector3( 0.32f, -0.45f, -0.42f),
                new Vector3(-0.48f, -0.22f, -0.35f),
                new Vector3(-0.38f,  0.28f,  0.46f),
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

        private static Mesh CreateRaggedStumpMesh()
        {
            var mesh = new Mesh { name = "SFeel08_RaggedStump", hideFlags = HideFlags.HideAndDontSave };
            const int segs = 8;
            Vector3[] verts = new Vector3[segs * 2 + 1];
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                float rBot = 0.52f;
                float rTop = (i & 1) == 0 ? 0.44f : 0.34f;
                float yTop = (i & 1) == 0 ? 0.56f : 0.42f;
                verts[i] = new Vector3(Mathf.Cos(a) * rBot, 0f, Mathf.Sin(a) * rBot);
                verts[segs + i] = new Vector3(Mathf.Cos(a) * rTop, yTop, Mathf.Sin(a) * rTop);
            }
            verts[segs * 2] = new Vector3(0f, 0.32f, 0f); // ragged inner hollow dip

            int[] tris = new int[segs * 9];
            int t = 0;
            for (int i = 0; i < segs; i++)
            {
                int next = (i + 1) % segs;
                tris[t++] = i;
                tris[t++] = segs + i;
                tris[t++] = segs + next;

                tris[t++] = i;
                tris[t++] = segs + next;
                tris[t++] = next;

                tris[t++] = segs + i;
                tris[t++] = segs * 2;
                tris[t++] = segs + next;
            }

            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private float NextFloat01()
        {
            _rngSeed ^= _rngSeed << 13;
            _rngSeed ^= _rngSeed >> 17;
            _rngSeed ^= _rngSeed << 5;
            return (_rngSeed & 0xFFFFu) / 65535.0f;
        }

        private void CleanupProceduralAssets()
        {
            DestroyProceduralObject(ref _gibMesh);
            DestroyProceduralObject(ref _stumpMesh);
            DestroyProceduralObject(ref _wetFleshMat);
            DestroyProceduralObject(ref _bloodParticleMat);
            DestroyProceduralObject(ref _reducedMistMat);
            DestroyProceduralObject(ref _decalMaterial);
            DestroyProceduralObject(ref _decalTex);
            DestroyProceduralObject(ref _mistTex);
        }

        private static void DestroyProceduralObject<T>(ref T asset) where T : Object
        {
            if (asset == null)
                return;
            if (Application.isPlaying)
                Destroy(asset);
            else
                DestroyImmediate(asset);
            asset = null;
        }
    }
}
