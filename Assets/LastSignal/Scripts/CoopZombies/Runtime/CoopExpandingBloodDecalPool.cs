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
        public const int DripDecalPoolCapacity = 36;
        public const float WallDecalMaxDistanceMeters = 4.5f;
        public const float FloorDecalMaxDistanceMeters = 3.5f;
        private const float DecalProjectionDepthMeters = 0.55f;
        private const float DefaultBaseFadeFactor = 0.96f;

        private struct DecalSlot
        {
            public GameObject Go;
            public Transform Tr;
            public DecalProjector Projector;
            public bool Active;
            public bool IsExpanding;
            public float AgeSec;
            public float HoldDurationSec;
            public float FadeDurationSec;
            public float BaseFadeFactor;
            public float ExpandElapsedSec;
            public float ExpandDurationSec;
            public float MinRadiusM;
            public float MaxRadiusM;
            public float CurrentRadiusM;
        }

        public static CoopExpandingBloodDecalPool Instance { get; private set; }

        private readonly DecalSlot[] _decals = new DecalSlot[DecalPoolCapacity];
        private readonly DecalSlot[] _dripDecals = new DecalSlot[DripDecalPoolCapacity];
        private readonly RaycastHit[] _rayHits = new RaycastHit[4];

        private Transform _poolRoot;
        private Material _decalMaterial;
        private Material _dripDecalMaterial;
        private Texture2D _decalTex;
        private Texture2D _dripDecalTex;
        private bool _prewarmed;
        private int _nextSlotIndex;
        private int _nextDripSlotIndex;
        private int _lastManualFrame = -1;
        private int _surfaceLayerMask = ~((1 << 2) | (1 << 29));
        private uint _dripRngSeed = 0x9E3779B9u;

        public bool IsPrewarmed => _prewarmed;
        public int ActiveDecalCount { get; private set; }
        public int ActiveDripDecalCount { get; private set; }
        public int LastDecalSlotIndex { get; private set; } = -1;
        public int LastDripDecalSlotIndex { get; private set; } = -1;
        public int TotalDecalsPlaced { get; private set; }
        public int TotalDripDecalsPlaced { get; private set; }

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

            BuildDecalMaterials();

            var rootGo = new GameObject("ExpandingBloodDecalPoolRoot");
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            for (int i = 0; i < DecalPoolCapacity; i++)
            {
                var go = new GameObject("BloodDecalSlot_" + i);
                go.transform.SetParent(_poolRoot, false);

                var proj = go.AddComponent<DecalProjector>();
                proj.material = _decalMaterial;
                proj.size = new Vector3(0.95f, 0.95f, DecalProjectionDepthMeters);
                proj.fadeFactor = DefaultBaseFadeFactor;
                proj.drawDistance = 55f;
                proj.enabled = false;
                go.SetActive(false);

                _decals[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    Active = false,
                    IsExpanding = false,
                    BaseFadeFactor = DefaultBaseFadeFactor
                };
            }

            for (int i = 0; i < DripDecalPoolCapacity; i++)
            {
                var go = new GameObject("BloodDripDecalSlot_" + i);
                go.transform.SetParent(_poolRoot, false);

                var proj = go.AddComponent<DecalProjector>();
                proj.material = _dripDecalMaterial;
                proj.size = new Vector3(0.55f, 0.55f, DecalProjectionDepthMeters);
                proj.fadeFactor = DefaultBaseFadeFactor;
                proj.drawDistance = 50f;
                proj.enabled = false;
                go.SetActive(false);

                _dripDecals[i] = new DecalSlot
                {
                    Go = go,
                    Tr = go.transform,
                    Projector = proj,
                    Active = false,
                    IsExpanding = false,
                    BaseFadeFactor = DefaultBaseFadeFactor
                };
            }

            ActiveDecalCount = 0;
            ActiveDripDecalCount = 0;
            LastDecalSlotIndex = -1;
            LastDripDecalSlotIndex = -1;
            _nextSlotIndex = 0;
            _nextDripSlotIndex = 0;
            _prewarmed = true;
        }

        public int ProjectWallExitSplatter(
            Vector3 impactWorldPos,
            Vector3 bulletDirWorld,
            float sizeScale = 1.0f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DefaultFloorHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DefaultFloorFadeSec)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled)
                return -1;

            Vector3 dir = bulletDirWorld.sqrMagnitude > 0.0001f ? bulletDirWorld.normalized : Vector3.forward;

            Vector3 decalPos;
            Quaternion decalRot;

            if (TryFindNonZombieSurface(impactWorldPos, dir, WallDecalMaxDistanceMeters, out Vector3 hitPos, out Vector3 hitNormal))
            {
                decalPos = hitPos + hitNormal * 0.04f;
                decalRot = Quaternion.LookRotation(-hitNormal, Vector3.up);
            }
            else
            {
                decalPos = impactWorldPos + dir * 0.65f;
                decalRot = Quaternion.LookRotation(dir, Vector3.up);
            }

            float safeScale = (!float.IsNaN(sizeScale) && !float.IsInfinity(sizeScale) && sizeScale > 0.1f)
                ? sizeScale
                : 1.0f;
            float width = 1.05f * safeScale;

            return AcquireNextFifoSlot(
                decalPos,
                decalRot,
                width * 0.5f,
                width * 0.5f,
                0f,
                holdDurationSec,
                fadeDurationSec,
                isExpanding: false);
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
                floorRot = Quaternion.LookRotation(-hitNormal, Vector3.forward);
            }
            else
            {
                floorPos = new Vector3(corpseWorldPos.x, corpseWorldPos.y + 0.03f, corpseWorldPos.z);
                floorRot = Quaternion.Euler(90f, (TotalDecalsPlaced * 47f) % 360f, 0f);
            }

            return AcquireNextFifoSlot(
                floorPos,
                floorRot,
                minRadiusM,
                maxRadiusM,
                expandDurationSec,
                holdDurationSec,
                fadeDurationSec,
                isExpanding: true);
        }

        /// <summary>
        /// Spawns persistent ground blood splatter droplets scattered around an impact, explosive burst,
        /// falling gib bounce, or arterial spray arc. Zero runtime heap allocations.
        /// </summary>
        public int SpawnGroundBloodSplatterCluster(
            Vector3 originWorldPos,
            Vector3 sprayDirWorld,
            int dropletCount,
            float spreadRadiusM = 1.15f,
            float holdDurationSec = VisceralBloodPersistenceDomain.DripSplatterHoldSec,
            float fadeDurationSec = VisceralBloodPersistenceDomain.DripSplatterFadeSec)
        {
            EnsurePrewarmed();

            if (CoopGoreSettings.ReducedGoreEnabled || dropletCount <= 0)
                return 0;

            int count = dropletCount > 6 ? 6 : dropletCount;
            float safeSpread = (!float.IsNaN(spreadRadiusM) && !float.IsInfinity(spreadRadiusM) && spreadRadiusM > 0.05f)
                ? Mathf.Min(spreadRadiusM, 3.2f)
                : 1.0f;

            Vector3 horizontalDir = new Vector3(sprayDirWorld.x, 0f, sprayDirWorld.z);
            if (horizontalDir.sqrMagnitude > 0.0001f)
                horizontalDir.Normalize();
            else
                horizontalDir = Vector3.forward;

            float safeHold = VisceralBloodPersistenceDomain.SanitizeNonNegative(holdDurationSec);
            float safeFade = VisceralBloodPersistenceDomain.SanitizeNonNegative(fadeDurationSec);
            int placed = 0;

            for (int i = 0; i < count; i++)
            {
                float angleRad = NextDripFloat01() * (Mathf.PI * 2f);
                float radialFrac = 0.25f + NextDripFloat01() * 0.75f;
                float forwardBias = NextDripFloat01() * (safeSpread * 0.70f);
                Vector3 scatterOffset = new Vector3(
                    Mathf.Cos(angleRad) * safeSpread * radialFrac,
                    0f,
                    Mathf.Sin(angleRad) * safeSpread * radialFrac) + horizontalDir * forwardBias;

                Vector3 probeOrigin = originWorldPos + scatterOffset + Vector3.up * 0.65f;
                Vector3 decalPos;
                Quaternion decalRot;
                float yawRoll = NextDripFloat01() * 360f;

                if (TryFindNonZombieSurface(probeOrigin, Vector3.down, 4.2f, out Vector3 hitPos, out Vector3 hitNormal))
                {
                    decalPos = hitPos + hitNormal * 0.025f;
                    decalRot = Quaternion.LookRotation(-hitNormal, Vector3.forward) * Quaternion.Euler(0f, 0f, yawRoll);
                }
                else
                {
                    decalPos = new Vector3(probeOrigin.x, originWorldPos.y + 0.025f, probeOrigin.z);
                    decalRot = Quaternion.Euler(90f, yawRoll, 0f);
                }

                float sizeM = 0.42f + NextDripFloat01() * 0.56f;
                AcquireNextDripFifoSlot(decalPos, decalRot, sizeM, safeHold, safeFade > 0.05f ? safeFade : 1.0f);
                placed++;
            }

            return placed;
        }

        public void StepPools(float dt)
        {
            _lastManualFrame = Time.frameCount;
            if (!_prewarmed || (ActiveDecalCount <= 0 && ActiveDripDecalCount <= 0))
                return;

            float clampedDt = VisceralBloodPersistenceDomain.ClampDt(dt);
            if (clampedDt <= 0f)
                return;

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
                            slot.Projector.size = new Vector3(diameter, diameter, DecalProjectionDepthMeters);
                        }

                        if (slot.ExpandElapsedSec >= slot.ExpandDurationSec)
                            slot.IsExpanding = false;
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

        public float GetSlotRadius(int slotIndex)
        {
            if (!_prewarmed || slotIndex < 0 || slotIndex >= DecalPoolCapacity || !_decals[slotIndex].Active)
                return 0f;
            return _decals[slotIndex].CurrentRadiusM;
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
                slot.AgeSec = 0f;
                slot.ExpandElapsedSec = 0f;
                slot.CurrentRadiusM = 0f;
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
                slot.AgeSec = 0f;
                slot.ExpandElapsedSec = 0f;
                slot.CurrentRadiusM = 0f;
                if (slot.Projector != null)
                    slot.Projector.enabled = false;
                if (slot.Go != null)
                    slot.Go.SetActive(false);
            }

            ActiveDecalCount = 0;
            ActiveDripDecalCount = 0;
            LastDecalSlotIndex = -1;
            LastDripDecalSlotIndex = -1;
            _nextSlotIndex = 0;
            _nextDripSlotIndex = 0;
        }

        private int AcquireNextFifoSlot(
            Vector3 worldPos,
            Quaternion worldRot,
            float minRadiusM,
            float maxRadiusM,
            float expandDurationSec,
            float holdDurationSec,
            float fadeDurationSec,
            bool isExpanding)
        {
            int slotIndex = _nextSlotIndex;
            _nextSlotIndex = (_nextSlotIndex + 1) % DecalPoolCapacity;

            ref DecalSlot slot = ref _decals[slotIndex];
            if (!slot.Active)
                ActiveDecalCount++;

            float safeHold = VisceralBloodPersistenceDomain.SanitizeNonNegative(holdDurationSec);
            float safeFade = VisceralBloodPersistenceDomain.SanitizeNonNegative(fadeDurationSec);

            slot.Active = true;
            slot.IsExpanding = isExpanding;
            slot.AgeSec = 0f;
            slot.HoldDurationSec = safeHold;
            slot.FadeDurationSec = safeFade > 0.05f ? safeFade : 1.0f;
            slot.BaseFadeFactor = DefaultBaseFadeFactor;
            slot.ExpandElapsedSec = 0f;
            slot.ExpandDurationSec = expandDurationSec;
            slot.MinRadiusM = minRadiusM;
            slot.MaxRadiusM = maxRadiusM;
            slot.CurrentRadiusM = minRadiusM;

            slot.Tr.SetPositionAndRotation(worldPos, worldRot);
            if (slot.Projector != null)
            {
                float diameter = minRadiusM * 2.0f;
                slot.Projector.size = new Vector3(diameter, diameter, DecalProjectionDepthMeters);
                slot.Projector.fadeFactor = slot.BaseFadeFactor;
                int tileIdx = BloodSplatterKinematicsDomain.SelectFloorDecalTile(_dripRngSeed + (uint)TotalDecalsPlaced, !isExpanding);
                Vector4 st = CoopBloodAssetLibrary.ComputeTileST(tileIdx, 2, 2);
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
            float fadeDurationSec)
        {
            int slotIndex = _nextDripSlotIndex;
            _nextDripSlotIndex = (_nextDripSlotIndex + 1) % DripDecalPoolCapacity;

            ref DecalSlot slot = ref _dripDecals[slotIndex];
            if (!slot.Active)
                ActiveDripDecalCount++;

            slot.Active = true;
            slot.IsExpanding = false;
            slot.AgeSec = 0f;
            slot.HoldDurationSec = holdDurationSec;
            slot.FadeDurationSec = fadeDurationSec;
            slot.BaseFadeFactor = DefaultBaseFadeFactor;
            slot.ExpandElapsedSec = 0f;
            slot.ExpandDurationSec = 0f;
            slot.MinRadiusM = sizeM * 0.5f;
            slot.MaxRadiusM = sizeM * 0.5f;
            slot.CurrentRadiusM = sizeM * 0.5f;

            slot.Tr.SetPositionAndRotation(worldPos, worldRot);
            if (slot.Projector != null)
            {
                slot.Projector.size = new Vector3(sizeM, sizeM, DecalProjectionDepthMeters);
                slot.Projector.fadeFactor = slot.BaseFadeFactor;
                int tileIdx = BloodSplatterKinematicsDomain.SelectFloorDecalTile(_dripRngSeed + (uint)TotalDripDecalsPlaced, false);
                Vector4 st = CoopBloodAssetLibrary.ComputeTileST(tileIdx, 2, 2);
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
            Texture2D loadedFloorAtlas = CoopBloodAssetLibrary.GetFloorDecalAtlas2x2();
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

            Shader decalShader = Shader.Find("Shader Graphs/Decal")
                ?? Shader.Find("Universal Render Pipeline/Decal")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard");

            Texture2D poolTex = loadedFloorAtlas != null ? loadedFloorAtlas : _decalTex;
            Texture2D dripTex = loadedFloorAtlas != null ? loadedFloorAtlas : _dripDecalTex;
            _decalMaterial = CreateConfiguredDecalMaterial(decalShader, "SGore03_ExpandingWetBloodDecal", poolTex, 0.94f);
            _dripDecalMaterial = CreateConfiguredDecalMaterial(decalShader, "Visceral_GroundBloodDripDecal", dripTex, 0.94f);
        }

        private static Material CreateConfiguredDecalMaterial(Shader shader, string matName, Texture2D tex, float smoothness)
        {
            var mat = new Material(shader)
            {
                name = matName,
                hideFlags = HideFlags.HideAndDontSave
            };

            // Warm deep crimson-white multiplier so Nano Banana dark blood atlas renders glossy burgundy without double-blackening.
            Color baseMul = new Color(0.84f, 0.74f, 0.74f, 0.96f);
            mat.mainTexture = tex;
            mat.color = baseMul;
            if (mat.HasProperty("_BaseMap"))
                mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("Base_Map"))
                mat.SetTexture("Base_Map", tex);
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseMul);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);
            return mat;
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
            DestroyUnityObj(ref _decalMaterial);
            DestroyUnityObj(ref _dripDecalMaterial);
            DestroyUnityObj(ref _decalTex);
            DestroyUnityObj(ref _dripDecalTex);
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
