using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum FracturableMaterialPreset : byte
    {
        Concrete = 0,
        Wood = 1,
        Glass = 2,
        Metal = 3
    }

    /// <summary>
    /// Zero-GC localized physics cell-fracturing component.
    /// Renders as 1 single intact mesh/collider until the first bullet impact, then seamlessly swaps
    /// to pre-built kinematic cell blocks that individually crack, splash-damage neighbors, detach into
    /// real non-kinematic tumbling Rigidbodies, and trigger gravity structural collapse on lost support.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopFracturableProp : MonoBehaviour
    {
        public const int DetachedChunkLayer = 2; // Ignore Raycast (never snags zombies/raycasts)
        public const float QuietSleepThresholdSec = 2.2f;
        public const float ShrinkOutDurationSec = 0.8f;

        private struct CellSlot
        {
            public int X;
            public int Y;
            public int Z;
            public GameObject Go;
            public Transform Tr;
            public BoxCollider Collider;
            public Rigidbody Rb;
            public MeshRenderer Renderer;
            public Vector3 InitialLocalPos;
            public Quaternion InitialLocalRot;
            public Vector3 InitialLocalScale;
            public float MaxHp;
            public float CurrentHp;
            public bool Detached;
            public bool Hidden;
            public float DetachedAgeSec;
            public float QuietSec;
            public bool Slept;
        }

        [SerializeField] private FracturableMaterialPreset _materialPreset = FracturableMaterialPreset.Concrete;
        [SerializeField] private Vector3Int _gridSize = new Vector3Int(4, 2, 2);
        [SerializeField] private Vector3 _propDimensions = new Vector3(2.4f, 1.2f, 0.7f);
        [SerializeField] private Material _intactMaterial;
        [SerializeField] private Material _interiorCellMaterial;
        [SerializeField, Range(0.25f, 0.95f)] private float _collapseThresholdRatio = 0.65f;
        [SerializeField] private float _detachedLifetimeSec = 12.0f;

        private GameObject _intactShellGo;
        private Collider _intactCollider;
        private CellSlot[] _cells = Array.Empty<CellSlot>();
        private Mesh _unitCubeMesh;
        private Material _runtimeFallbackMaterial;
        private bool _built;
        private bool _fracturedStarted;
        private bool _steppedExternally;

        private readonly Collider[] _ignoredActors = new Collider[4];
        private int _ignoredActorCount;

        public FracturableMaterialPreset MaterialPreset => _materialPreset;
        public Vector3Int GridSize => _gridSize;
        public Vector3 PropDimensions => _propDimensions;
        public int TotalCellCount => _cells.Length;
        public int DetachedCellCount { get; private set; }
        public int IntactCellCount => Math.Max(0, _cells.Length - DetachedCellCount);
        public bool IsFractured => _fracturedStarted;
        public bool GravityCollapseTriggered { get; private set; }

        public BallisticSurfaceKind SurfaceKind
        {
            get
            {
                switch (_materialPreset)
                {
                    case FracturableMaterialPreset.Wood:
                        return BallisticSurfaceKind.Wood;
                    case FracturableMaterialPreset.Glass:
                        return BallisticSurfaceKind.Glass;
                    case FracturableMaterialPreset.Metal:
                        return BallisticSurfaceKind.Metal;
                    case FracturableMaterialPreset.Concrete:
                    default:
                        return BallisticSurfaceKind.Concrete;
                }
            }
        }

        private void Awake()
        {
            EnsureBuilt();
        }

        private void OnEnable()
        {
            EnsureBuilt();
            CoopFracturablePropRegistry.Instance?.RegisterProp(this);
        }

        private void OnDisable()
        {
            CoopFracturablePropRegistry.Instance?.UnregisterProp(this);
        }

        private void OnDestroy()
        {
            if (_runtimeFallbackMaterial != null)
            {
                Destroy(_runtimeFallbackMaterial);
                _runtimeFallbackMaterial = null;
            }
        }

        private void Update()
        {
            if (_steppedExternally)
            {
                _steppedExternally = false;
                return;
            }

            if (DetachedCellCount > 0)
                StepPropInternal(Time.deltaTime);
        }

        public void Configure(
            FracturableMaterialPreset preset,
            Vector3Int gridSize,
            Vector3 dimensions,
            Material intactMaterial = null,
            Material interiorMaterial = null,
            float collapseThresholdRatio = 0.65f,
            float detachedLifetimeSec = 12.0f)
        {
            _materialPreset = preset;
            _gridSize = new Vector3Int(
                Mathf.Max(1, gridSize.x),
                Mathf.Max(1, gridSize.y),
                Mathf.Max(1, gridSize.z));
            _propDimensions = new Vector3(
                Mathf.Max(0.1f, dimensions.x),
                Mathf.Max(0.1f, dimensions.y),
                Mathf.Max(0.03f, dimensions.z));
            if (intactMaterial != null)
                _intactMaterial = intactMaterial;
            if (interiorMaterial != null)
                _interiorCellMaterial = interiorMaterial;
            _collapseThresholdRatio = Mathf.Clamp(collapseThresholdRatio, 0.25f, 0.95f);
            _detachedLifetimeSec = Mathf.Max(2.0f, detachedLifetimeSec);

            RebuildNow();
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
                    for (int i = 0; i < _cells.Length; i++)
                    {
                        if (_cells[i].Detached && !_cells[i].Hidden && _cells[i].Collider != null && _cells[i].Collider.enabled)
                            Physics.IgnoreCollision(_cells[i].Collider, col, true);
                    }
                }
            }
        }

        public void EnsureBuilt()
        {
            if (_built && _intactShellGo != null && _cells.Length > 0)
                return;

            // Attempt re-binding already authored children (Scene View -> Play Mode preservation).
            if (TryBindPrebuiltHierarchy())
                return;

            RebuildNow();
        }

        public bool OwnsCollider(Collider col)
        {
            if (col == null)
                return false;
            if (ReferenceEquals(col, _intactCollider))
                return true;

            for (int i = 0; i < _cells.Length; i++)
            {
                if (ReferenceEquals(col, _cells[i].Collider))
                    return true;
            }
            return false;
        }

        public bool IsWorldPointNearProp(Vector3 worldPoint, float marginMeters)
        {
            Vector3 local = transform.InverseTransformPoint(worldPoint);
            float hx = _propDimensions.x * 0.5f + marginMeters;
            float hy = _propDimensions.y + marginMeters;
            float hz = _propDimensions.z * 0.5f + marginMeters;
            return Mathf.Abs(local.x) <= hx && local.y >= -marginMeters && local.y <= hy && Mathf.Abs(local.z) <= hz;
        }

        public Rigidbody GetCellRigidbody(int index)
        {
            if ((uint)index >= (uint)_cells.Length)
                return null;
            return _cells[index].Rb;
        }

        public void StepProp(float dt)
        {
            _steppedExternally = true;
            StepPropInternal(dt);
        }

        public void ApplyBallisticImpact(in BallisticSurfaceImpactEvent impact)
        {
            if (impact.IsRemoteCosmeticOnly)
                return;

            EnsureBuilt();
            if (_cells.Length == 0)
                return;

            if (!_fracturedStarted)
                ActivateCellAssembly();

            Vector3 localHit = transform.InverseTransformPoint(impact.Point);
            int closestCellIdx = FindClosestIntactCellIndex(localHit);
            if (closestCellIdx < 0)
                return;

            WeaponCaliberPhysicsSpec caliber = WeaponImpactCaliberDomain.Resolve(
                impact.WeaponId, impact.OverclockTier, impact.AmmoMod);

            ResolveDamageProfile(in impact, in caliber, out float directDamage, out float splashRadius);

            Vector3 impulseDir = impact.IncomingDirection.sqrMagnitude > 0.000001f
                ? impact.IncomingDirection.normalized
                : -impact.Normal;
            Vector3 surfaceNormal = impact.Normal.sqrMagnitude > 0.000001f
                ? impact.Normal.normalized
                : -impulseDir;
            Vector3 impactOrigin = impact.Point;

            int detachedThisHit = 0;
            uint seed = impact.ShotId ^ (uint)(impact.PelletIndex * 73856093);

            for (int i = 0; i < _cells.Length; i++)
            {
                if (_cells[i].Detached)
                    continue;

                float dist = Vector3.Distance(_cells[i].InitialLocalPos, localHit);
                float dmg = 0f;
                if (i == closestCellIdx)
                {
                    dmg = directDamage;
                }
                else if (splashRadius > 0.01f && dist <= splashRadius)
                {
                    float falloff = Mathf.Clamp01(1f - (dist / (splashRadius * 1.25f)));
                    dmg = directDamage * falloff;
                }

                if (dmg <= 0.01f)
                    continue;

                _cells[i].CurrentHp -= dmg;
                if (_cells[i].CurrentHp <= 0f)
                {
                    DetachCell(
                        i,
                        impactOrigin,
                        impulseDir,
                        surfaceNormal,
                        Mathf.Max(impact.ImpulseNs, caliber.KineticImpulsePerPelletNs),
                        ref seed);
                    detachedThisHit++;
                }
            }

            if (detachedThisHit > 0)
                EvaluateStructuralCollapse(impactOrigin, impulseDir, surfaceNormal, ref seed);
        }

        public void ResetForNewMatch()
        {
            if (!_built)
            {
                EnsureBuilt();
                return;
            }

            float cellMaxHp = ResolveCellMaxHp(_materialPreset);
            for (int i = 0; i < _cells.Length; i++)
            {
                ref CellSlot cell = ref _cells[i];
                cell.CurrentHp = cellMaxHp;
                cell.Detached = false;
                cell.Hidden = false;
                cell.DetachedAgeSec = 0f;
                cell.QuietSec = 0f;
                cell.Slept = true;

                if (cell.Rb != null)
                {
                    if (!cell.Rb.isKinematic)
                    {
                        cell.Rb.linearVelocity = Vector3.zero;
                        cell.Rb.angularVelocity = Vector3.zero;
                    }
                    cell.Rb.isKinematic = true;
                    cell.Rb.useGravity = false;
                    cell.Rb.Sleep();
                }

                if (cell.Go != null)
                {
                    cell.Go.layer = 0;
                    cell.Tr.SetLocalPositionAndRotation(cell.InitialLocalPos, cell.InitialLocalRot);
                    cell.Tr.localScale = cell.InitialLocalScale;
                    cell.Go.SetActive(false);
                }
            }

            if (_intactShellGo != null)
                _intactShellGo.SetActive(true);
            if (_intactCollider != null)
                _intactCollider.enabled = true;

            _fracturedStarted = false;
            DetachedCellCount = 0;
            GravityCollapseTriggered = false;
        }

        private void RebuildNow()
        {
            // Destroy previous generated shell/cells cleanly.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child.name == "IntactShell" || child.name.StartsWith("Cell_", StringComparison.Ordinal))
                {
                    if (Application.isPlaying)
                        Destroy(child.gameObject);
                    else
                        DestroyImmediate(child.gameObject);
                }
            }

            Physics.IgnoreLayerCollision(DetachedChunkLayer, 8, true);
            Physics.IgnoreLayerCollision(DetachedChunkLayer, 9, true);

            Material intactMat = ResolveIntactMaterial();
            Material interiorMat = _interiorCellMaterial != null ? _interiorCellMaterial : intactMat;
            Mesh cubeMesh = ResolveUnitCubeMesh();

            // Single draw-call intact shell (pivot at bottom-center Y=0)
            _intactShellGo = new GameObject("IntactShell");
            _intactShellGo.layer = 0;
            _intactShellGo.transform.SetParent(transform, false);
            _intactShellGo.transform.localPosition = new Vector3(0f, _propDimensions.y * 0.5f, 0f);
            _intactShellGo.transform.localRotation = Quaternion.identity;
            _intactShellGo.transform.localScale = _propDimensions;

            var shellFilter = _intactShellGo.AddComponent<MeshFilter>();
            shellFilter.sharedMesh = cubeMesh;
            var shellRenderer = _intactShellGo.AddComponent<MeshRenderer>();
            shellRenderer.sharedMaterial = intactMat;
            var shellBox = _intactShellGo.AddComponent<BoxCollider>();
            _intactCollider = shellBox;

            var audioTag = GetComponent<CoopAudioSurfaceTag>();
            if (audioTag == null)
                audioTag = gameObject.AddComponent<CoopAudioSurfaceTag>();
            audioTag.Surface = ResolveAudioSurface(_materialPreset);

            var ballisticTag = GetComponent<CoopBallisticSurfaceTag>();
            if (ballisticTag == null)
                ballisticTag = gameObject.AddComponent<CoopBallisticSurfaceTag>();
            ballisticTag.Surface = SurfaceKind;

            int gx = Mathf.Max(1, _gridSize.x);
            int gy = Mathf.Max(1, _gridSize.y);
            int gz = Mathf.Max(1, _gridSize.z);
            int total = gx * gy * gz;
            _cells = new CellSlot[total];

            float cellW = _propDimensions.x / gx;
            float cellH = _propDimensions.y / gy;
            float cellD = _propDimensions.z / gz;
            Vector3 cellScale = new Vector3(cellW * 0.992f, cellH * 0.992f, cellD * 0.992f);

            float maxHp = ResolveCellMaxHp(_materialPreset);
            float mass = ResolveCellMassKg(_materialPreset);

            int idx = 0;
            for (int y = 0; y < gy; y++)
            {
                for (int x = 0; x < gx; x++)
                {
                    for (int z = 0; z < gz; z++)
                    {
                        float lx = -_propDimensions.x * 0.5f + cellW * (x + 0.5f);
                        float ly = cellH * (y + 0.5f);
                        float lz = -_propDimensions.z * 0.5f + cellD * (z + 0.5f);
                        Vector3 localPos = new Vector3(lx, ly, lz);

                        var cellGo = new GameObject($"Cell_{x}_{y}_{z}");
                        cellGo.layer = 0;
                        cellGo.transform.SetParent(transform, false);
                        cellGo.transform.localPosition = localPos;
                        cellGo.transform.localRotation = Quaternion.identity;
                        cellGo.transform.localScale = cellScale;

                        var filter = cellGo.AddComponent<MeshFilter>();
                        filter.sharedMesh = cubeMesh;

                        bool isExterior = x == 0 || x == gx - 1 || y == 0 || y == gy - 1 || z == 0 || z == gz - 1;
                        var renderer = cellGo.AddComponent<MeshRenderer>();
                        renderer.sharedMaterial = isExterior ? intactMat : interiorMat;

                        var box = cellGo.AddComponent<BoxCollider>();
                        var rb = cellGo.AddComponent<Rigidbody>();
                        rb.mass = mass;
                        rb.linearDamping = 0.25f;
                        rb.angularDamping = 0.35f;
                        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                        rb.useGravity = false;
                        rb.isKinematic = true;
                        rb.Sleep();

                        cellGo.SetActive(false);

                        _cells[idx++] = new CellSlot
                        {
                            X = x,
                            Y = y,
                            Z = z,
                            Go = cellGo,
                            Tr = cellGo.transform,
                            Collider = box,
                            Rb = rb,
                            Renderer = renderer,
                            InitialLocalPos = localPos,
                            InitialLocalRot = Quaternion.identity,
                            InitialLocalScale = cellScale,
                            MaxHp = maxHp,
                            CurrentHp = maxHp,
                            Detached = false,
                            Hidden = false,
                            Slept = true
                        };
                    }
                }
            }

            _built = true;
            _fracturedStarted = false;
            DetachedCellCount = 0;
            GravityCollapseTriggered = false;
        }

        private bool TryBindPrebuiltHierarchy()
        {
            Transform shellTr = transform.Find("IntactShell");
            if (shellTr == null)
                return false;

            int gx = Mathf.Max(1, _gridSize.x);
            int gy = Mathf.Max(1, _gridSize.y);
            int gz = Mathf.Max(1, _gridSize.z);
            int expected = gx * gy * gz;
            var foundCells = new CellSlot[expected];
            float maxHp = ResolveCellMaxHp(_materialPreset);

            int idx = 0;
            for (int y = 0; y < gy; y++)
            {
                for (int x = 0; x < gx; x++)
                {
                    for (int z = 0; z < gz; z++)
                    {
                        Transform cellTr = transform.Find($"Cell_{x}_{y}_{z}");
                        if (cellTr == null)
                            return false;

                        foundCells[idx++] = new CellSlot
                        {
                            X = x,
                            Y = y,
                            Z = z,
                            Go = cellTr.gameObject,
                            Tr = cellTr,
                            Collider = cellTr.GetComponent<BoxCollider>(),
                            Rb = cellTr.GetComponent<Rigidbody>(),
                            Renderer = cellTr.GetComponent<MeshRenderer>(),
                            InitialLocalPos = cellTr.localPosition,
                            InitialLocalRot = cellTr.localRotation,
                            InitialLocalScale = cellTr.localScale,
                            MaxHp = maxHp,
                            CurrentHp = maxHp,
                            Detached = false,
                            Hidden = false,
                            Slept = true
                        };
                    }
                }
            }

            _intactShellGo = shellTr.gameObject;
            _intactCollider = shellTr.GetComponent<Collider>();
            _cells = foundCells;
            _built = true;
            _fracturedStarted = false;
            DetachedCellCount = 0;
            GravityCollapseTriggered = false;
            return true;
        }

        private void ActivateCellAssembly()
        {
            _fracturedStarted = true;
            if (_intactCollider != null)
                _intactCollider.enabled = false;
            if (_intactShellGo != null)
                _intactShellGo.SetActive(false);

            for (int i = 0; i < _cells.Length; i++)
            {
                if (_cells[i].Go != null && !_cells[i].Hidden)
                {
                    _cells[i].Go.layer = 0;
                    _cells[i].Go.SetActive(true);
                    if (_cells[i].Rb != null)
                        _cells[i].Rb.isKinematic = true;
                }
            }
        }

        private int FindClosestIntactCellIndex(Vector3 localHit)
        {
            int bestIdx = -1;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _cells.Length; i++)
            {
                if (_cells[i].Detached)
                    continue;
                float dSq = (_cells[i].InitialLocalPos - localHit).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private void DetachCell(
            int index,
            Vector3 impactWorldPoint,
            Vector3 impulseDir,
            Vector3 surfaceNormal,
            float impulseNs,
            ref uint seed)
        {
            ref CellSlot cell = ref _cells[index];
            if (cell.Detached)
                return;

            cell.Detached = true;
            cell.DetachedAgeSec = 0f;
            cell.QuietSec = 0f;
            cell.Slept = false;
            DetachedCellCount++;

            // If there is intact structure directly behind the cell along impulseDir, spall outward along surfaceNormal
            // so the detached chunk pops free instead of jamming into kinematic backing cells.
            bool hasBackingNeighbor = HasNeighborAlongWorldDir(in cell, impulseDir);
            Vector3 baseEject = hasBackingNeighbor
                ? (surfaceNormal * 0.85f + Vector3.up * 0.35f).normalized
                : (impulseDir * 0.82f + Vector3.up * 0.25f).normalized;

            if (cell.Go != null)
            {
                cell.Go.layer = DetachedChunkLayer;
                if (cell.Tr != null)
                    cell.Tr.position += baseEject * 0.06f;
                cell.Go.SetActive(true);
            }

            if (cell.Collider != null && cell.Collider.enabled)
            {
                for (int a = 0; a < _ignoredActorCount; a++)
                {
                    Collider actor = _ignoredActors[a];
                    if (actor != null && actor.enabled && actor.gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(cell.Collider, actor, true);
                }
            }

            if (cell.Rb != null)
            {
                cell.Rb.isKinematic = false;
                cell.Rb.useGravity = true;
                cell.Rb.WakeUp();

                Vector3 jitter = new Vector3(
                    (NextUnitFloat(ref seed) * 2f - 1f) * 0.35f,
                    0.18f + NextUnitFloat(ref seed) * 0.30f,
                    (NextUnitFloat(ref seed) * 2f - 1f) * 0.35f);
                Vector3 forceDir = (baseEject + jitter).normalized;
                float speedMps = Mathf.Clamp(impulseNs * 0.65f, 2.2f, 8.5f);
                Vector3 spin = new Vector3(
                    (NextUnitFloat(ref seed) * 2f - 1f) * 2.2f,
                    (NextUnitFloat(ref seed) * 2f - 1f) * 2.2f,
                    (NextUnitFloat(ref seed) * 2f - 1f) * 2.2f);

                cell.Rb.linearVelocity = forceDir * speedMps;
                cell.Rb.angularVelocity = spin;
                cell.Rb.AddForceAtPosition(forceDir * (speedMps * 0.25f * cell.Rb.mass), impactWorldPoint, ForceMode.Impulse);
            }
        }

        private bool HasNeighborAlongWorldDir(in CellSlot cell, Vector3 worldDir)
        {
            Vector3 localDir = transform.InverseTransformDirection(worldDir);
            int dx = Mathf.Abs(localDir.x) >= Mathf.Abs(localDir.z)
                ? (localDir.x >= 0f ? 1 : -1)
                : 0;
            int dz = Mathf.Abs(localDir.z) > Mathf.Abs(localDir.x)
                ? (localDir.z >= 0f ? 1 : -1)
                : 0;
            return IsCellIntact(cell.X + dx, cell.Y, cell.Z + dz);
        }

        private void EvaluateStructuralCollapse(Vector3 impactPoint, Vector3 impulseDir, Vector3 surfaceNormal, ref uint seed)
        {
            if (_cells.Length == 0)
                return;

            float ratio = (float)DetachedCellCount / _cells.Length;
            if (ratio >= _collapseThresholdRatio)
            {
                GravityCollapseTriggered = true;
                for (int i = 0; i < _cells.Length; i++)
                {
                    if (!_cells[i].Detached)
                        DetachCell(i, impactPoint, impulseDir * 0.35f + Vector3.down * 0.25f, surfaceNormal, 3.0f, ref seed);
                }
                return;
            }

            // Iterative check for unsupported upper cells whose direct bottom support is gone.
            bool changed = true;
            while (changed)
            {
                changed = false;
                for (int i = 0; i < _cells.Length; i++)
                {
                    if (_cells[i].Detached || _cells[i].Y <= 0)
                        continue;

                    int belowIdx = FindCellAt(_cells[i].X, _cells[i].Y - 1, _cells[i].Z);
                    if (belowIdx >= 0 && !_cells[belowIdx].Detached)
                        continue;

                    int intactNeighbors = 0;
                    if (IsCellIntact(_cells[i].X - 1, _cells[i].Y, _cells[i].Z)) intactNeighbors++;
                    if (IsCellIntact(_cells[i].X + 1, _cells[i].Y, _cells[i].Z)) intactNeighbors++;
                    if (IsCellIntact(_cells[i].X, _cells[i].Y, _cells[i].Z - 1)) intactNeighbors++;
                    if (IsCellIntact(_cells[i].X, _cells[i].Y, _cells[i].Z + 1)) intactNeighbors++;

                    if (intactNeighbors < 2)
                    {
                        GravityCollapseTriggered = true;
                        DetachCell(i, impactPoint, Vector3.down * 0.5f + impulseDir * 0.25f, surfaceNormal, 2.5f, ref seed);
                        changed = true;
                    }
                }
            }
        }

        private int FindCellAt(int x, int y, int z)
        {
            if (x < 0 || y < 0 || z < 0 || x >= _gridSize.x || y >= _gridSize.y || z >= _gridSize.z)
                return -1;
            return (y * _gridSize.x * _gridSize.z) + (x * _gridSize.z) + z;
        }

        private bool IsCellIntact(int x, int y, int z)
        {
            int idx = FindCellAt(x, y, z);
            return idx >= 0 && idx < _cells.Length && !_cells[idx].Detached;
        }

        private void StepPropInternal(float dt)
        {
            if (dt <= 0f)
                return;

            for (int i = 0; i < _cells.Length; i++)
            {
                ref CellSlot cell = ref _cells[i];
                if (!cell.Detached || cell.Hidden)
                    continue;

                cell.DetachedAgeSec += dt;

                if (!cell.Slept && cell.Rb != null && !cell.Rb.isKinematic)
                {
                    if (cell.Rb.linearVelocity.sqrMagnitude < 0.04f &&
                        cell.Rb.angularVelocity.sqrMagnitude < 0.09f)
                    {
                        cell.QuietSec += dt;
                        if (cell.QuietSec >= QuietSleepThresholdSec)
                        {
                            cell.Slept = true;
                            cell.Rb.Sleep();
                        }
                    }
                    else
                    {
                        cell.QuietSec = 0f;
                    }
                }

                if (cell.DetachedAgeSec >= _detachedLifetimeSec + ShrinkOutDurationSec)
                {
                    cell.Hidden = true;
                    if (cell.Rb != null)
                    {
                        if (!cell.Rb.isKinematic)
                        {
                            cell.Rb.linearVelocity = Vector3.zero;
                            cell.Rb.angularVelocity = Vector3.zero;
                        }
                        cell.Rb.isKinematic = true;
                        cell.Rb.Sleep();
                    }
                    if (cell.Go != null)
                        cell.Go.SetActive(false);
                }
                else if (cell.DetachedAgeSec > _detachedLifetimeSec && cell.Tr != null)
                {
                    float t = (cell.DetachedAgeSec - _detachedLifetimeSec) / ShrinkOutDurationSec;
                    cell.Tr.localScale = cell.InitialLocalScale * Mathf.Max(0.01f, 1f - t);
                }
            }
        }

        private Material ResolveIntactMaterial()
        {
            if (_intactMaterial != null)
                return _intactMaterial;

            if (_runtimeFallbackMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                                ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                                ?? Shader.Find("Standard");
                if (shader != null)
                {
                    _runtimeFallbackMaterial = new Material(shader)
                    {
                        name = $"M_LS_FractureFallback_{_materialPreset}",
                        hideFlags = HideFlags.DontSave
                    };
                    switch (_materialPreset)
                    {
                        case FracturableMaterialPreset.Wood:
                            _runtimeFallbackMaterial.color = new Color(0.45f, 0.31f, 0.17f, 1f);
                            break;
                        case FracturableMaterialPreset.Glass:
                            _runtimeFallbackMaterial.color = new Color(0.75f, 0.90f, 0.96f, 0.55f);
                            break;
                        case FracturableMaterialPreset.Metal:
                            _runtimeFallbackMaterial.color = new Color(0.28f, 0.31f, 0.33f, 1f);
                            break;
                        case FracturableMaterialPreset.Concrete:
                        default:
                            _runtimeFallbackMaterial.color = new Color(0.20f, 0.22f, 0.25f, 1f);
                            break;
                    }
                }
            }
            return _runtimeFallbackMaterial;
        }

        private Mesh ResolveUnitCubeMesh()
        {
            if (_unitCubeMesh != null)
                return _unitCubeMesh;

            var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var mf = tmp.GetComponent<MeshFilter>();
            _unitCubeMesh = mf != null ? mf.sharedMesh : null;
            if (Application.isPlaying)
                Destroy(tmp);
            else
                DestroyImmediate(tmp);
            return _unitCubeMesh;
        }

        private static void ResolveDamageProfile(
            in BallisticSurfaceImpactEvent impact,
            in WeaponCaliberPhysicsSpec caliber,
            out float directDamage,
            out float splashRadius)
        {
            if (impact.Role == BallisticImpactRole.ShotgunClusterCenter)
            {
                directDamage = Mathf.Max(45f, impact.StructuralDamage * 0.85f);
                splashRadius = 0.78f;
                return;
            }

            if (impact.Role == BallisticImpactRole.ShotgunClusterSatellite)
            {
                directDamage = caliber.StructuralPropDamagePerPellet * 1.4f;
                splashRadius = 0.34f;
                return;
            }

            switch (impact.WeaponId.Value)
            {
                case "wpn_357_revolver":
                case "wpn_mk14_scout":
                    directDamage = caliber.StructuralPropDamagePerPellet * 1.55f;
                    splashRadius = 0.55f;
                    break;

                case "wpn_ar556_carbine":
                    directDamage = caliber.StructuralPropDamagePerPellet * 1.45f;
                    splashRadius = 0.32f;
                    break;

                case "wpn_arc_disruptor":
                    directDamage = 110f;
                    splashRadius = 0.65f;
                    break;

                case "wpn_m870_pump":
                    directDamage = caliber.StructuralPropDamagePerPellet * 1.4f;
                    splashRadius = 0.34f;
                    break;

                case "wpn_compact_45":
                case "wpn_m9_9mm":
                default:
                    directDamage = caliber.StructuralPropDamagePerPellet * 1.35f;
                    splashRadius = 0.22f;
                    break;
            }
        }

        private static float ResolveCellMaxHp(FracturableMaterialPreset preset)
        {
            switch (preset)
            {
                case FracturableMaterialPreset.Wood: return 28f;
                case FracturableMaterialPreset.Glass: return 8f;
                case FracturableMaterialPreset.Metal: return 110f;
                case FracturableMaterialPreset.Concrete:
                default: return 55f;
            }
        }

        private static float ResolveCellMassKg(FracturableMaterialPreset preset)
        {
            switch (preset)
            {
                case FracturableMaterialPreset.Wood: return 3.2f;
                case FracturableMaterialPreset.Glass: return 0.9f;
                case FracturableMaterialPreset.Metal: return 6.5f;
                case FracturableMaterialPreset.Concrete:
                default: return 5.0f;
            }
        }

        private static CoopSurfaceAudioTag ResolveAudioSurface(FracturableMaterialPreset preset)
        {
            switch (preset)
            {
                case FracturableMaterialPreset.Wood: return CoopSurfaceAudioTag.Wood;
                case FracturableMaterialPreset.Metal: return CoopSurfaceAudioTag.Metal;
                case FracturableMaterialPreset.Glass: return CoopSurfaceAudioTag.Default;
                case FracturableMaterialPreset.Concrete:
                default: return CoopSurfaceAudioTag.Concrete;
            }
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
