using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-01 WP-03: Procedural jagged torn-flesh collar + fractured white-bone splinter mesh builder
    /// and pre-warmed 24-slot zero-GC stump pool. Generates 3 distinct silhouette variants once at Awake()
    /// so severed necks and limbs never look like flat Lego cuts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopJaggedStumpPool : MonoBehaviour
    {
        public const int PoolCapacity = 24;
        public const int VariantCount = 3;
        private const int StumpLayer = 2; // Ignore Raycast

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private struct StumpSlot
        {
            public GameObject Root;
            public Transform Tr;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public bool InUse;
            public bool PendingReparent;
            public int AcquiredOrder;
        }

        public static CoopJaggedStumpPool Instance { get; private set; }

        [Header("Stump Materials (Optional Overrides)")]
        [SerializeField] private Material _wetFleshMaterial;
        [SerializeField] private Material _boneMaterial;

        private readonly StumpSlot[] _slots = new StumpSlot[PoolCapacity];
        private readonly Mesh[] _variantMeshes = new Mesh[VariantCount];
        private Material[] _sharedMaterials;
        private Material _ownedWetFleshMaterial;
        private Material _ownedBoneMaterial;
        private Transform _poolRoot;
        private bool _prewarmed;
        private int _acquireSequence;
        private int _pendingReparentCount;

        public bool IsPrewarmed => _prewarmed;
        public int ActiveStumpCount { get; private set; }
        public int TotalAcquiredCount { get; private set; }

        public static CoopJaggedStumpPool EnsureInstance()
        {
            if (Instance != null)
                return Instance;

            Instance = FindAnyObjectByType<CoopJaggedStumpPool>();
            if (Instance == null)
            {
                var go = new GameObject("CoopJaggedStumpPool");
                Instance = go.AddComponent<CoopJaggedStumpPool>();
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

        private void OnDisable()
        {
            ReleaseAll(deferReparent: true);
        }

        private void OnDestroy()
        {
            ReleaseAll(deferReparent: true);
            CleanupOwnedAssets();
            if (ReferenceEquals(Instance, this))
                Instance = null;
        }

        private void LateUpdate()
        {
            if (_prewarmed && _pendingReparentCount > 0)
                FlushPendingReparents();
        }

        public Mesh GetVariantMesh(int variantIndex)
        {
            EnsurePrewarmed();
            int idx = Mathf.Clamp(variantIndex, 0, VariantCount - 1);
            return _variantMeshes[idx];
        }

        public void EnsurePrewarmed()
        {
            if (_prewarmed)
                return;

            ResolveMaterials();
            BuildVariantMeshes();

            var rootGo = new GameObject("JaggedStumpPoolRoot");
            rootGo.layer = StumpLayer;
            rootGo.transform.SetParent(transform, false);
            _poolRoot = rootGo.transform;

            for (int i = 0; i < PoolCapacity; i++)
                CreateSlot(i);

            ActiveStumpCount = 0;
            _pendingReparentCount = 0;
            _prewarmed = true;
        }

        private void CreateSlot(int index)
        {
            var go = new GameObject("JaggedStump_" + index);
            go.layer = StumpLayer;
            go.transform.SetParent(_poolRoot, false);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _variantMeshes[index % VariantCount];

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = _sharedMaterials;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;

            go.SetActive(false);

            _slots[index] = new StumpSlot
            {
                Root = go,
                Tr = go.transform,
                Filter = mf,
                Renderer = mr,
                InUse = false,
                PendingReparent = false,
                AcquiredOrder = 0
            };
        }

        private void FlushPendingReparents()
        {
            if (_pendingReparentCount <= 0)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                ref StumpSlot slot = ref _slots[i];
                if (!slot.PendingReparent)
                    continue;

                slot.PendingReparent = false;
                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                    slot.Tr.localScale = Vector3.one;
                    if (slot.Root != null)
                        slot.Root.SetActive(false);
                }
            }

            _pendingReparentCount = 0;
        }

        public int AcquireStump(
            Transform parentJoint,
            Vector3 localOffset,
            Quaternion localRotation,
            Vector3 localScale,
            int variantIndex = -1)
        {
            if (parentJoint == null)
                return -1;

            EnsurePrewarmed();
            FlushPendingReparents();

            int chosenSlot = -1;
            int oldestOrder = int.MaxValue;
            int oldestSlot = 0;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (!_slots[i].InUse)
                {
                    chosenSlot = i;
                    break;
                }

                if (_slots[i].AcquiredOrder < oldestOrder)
                {
                    oldestOrder = _slots[i].AcquiredOrder;
                    oldestSlot = i;
                }
            }

            if (chosenSlot < 0)
            {
                chosenSlot = oldestSlot;
                ReleaseStumpInternal(chosenSlot, deferReparent: false);
            }

            if (_slots[chosenSlot].Root == null || _slots[chosenSlot].Tr == null)
                CreateSlot(chosenSlot);

            int resolvedVariant = variantIndex >= 0
                ? variantIndex % VariantCount
                : (TotalAcquiredCount % VariantCount);

            ref StumpSlot slot = ref _slots[chosenSlot];
            slot.Filter.sharedMesh = _variantMeshes[resolvedVariant];
            slot.Tr.SetParent(parentJoint, false);
            slot.Tr.localPosition = localOffset;
            slot.Tr.localRotation = localRotation;
            slot.Tr.localScale = localScale;
            slot.InUse = true;
            slot.PendingReparent = false;
            slot.AcquiredOrder = ++_acquireSequence;
            slot.Root.SetActive(true);
            if (slot.Renderer != null)
                slot.Renderer.enabled = true;

            ActiveStumpCount++;
            TotalAcquiredCount++;
            return chosenSlot;
        }

        public void ReleaseStump(int handle, bool deferReparent = false)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return;

            ReleaseStumpInternal(handle, deferReparent);
        }

        public Transform GetStumpTransform(int handle)
        {
            if (!_prewarmed || handle < 0 || handle >= PoolCapacity)
                return null;

            return _slots[handle].InUse ? _slots[handle].Tr : null;
        }

        public void ReleaseAll(bool deferReparent = false)
        {
            if (!_prewarmed)
                return;

            for (int i = 0; i < PoolCapacity; i++)
            {
                if (_slots[i].InUse)
                    ReleaseStumpInternal(i, deferReparent);
            }
            ActiveStumpCount = 0;
        }

        private void ReleaseStumpInternal(int index, bool deferReparent)
        {
            ref StumpSlot slot = ref _slots[index];
            if (!slot.InUse)
                return;

            slot.InUse = false;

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
                if (slot.Root != null)
                    slot.Root.SetActive(false);

                if (slot.Tr != null && _poolRoot != null)
                {
                    slot.Tr.SetParent(_poolRoot, false);
                    slot.Tr.localPosition = Vector3.zero;
                    slot.Tr.localRotation = Quaternion.identity;
                    slot.Tr.localScale = Vector3.one;
                }
            }

            if (ActiveStumpCount > 0)
                ActiveStumpCount--;
        }

        private void ResolveMaterials()
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null)
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");

            if (_wetFleshMaterial == null)
            {
                _ownedWetFleshMaterial = new Material(urpLit);
                _ownedWetFleshMaterial.name = "M_JaggedStump_WetFlesh_Runtime";
                _ownedWetFleshMaterial.SetColor(BaseColorId, new Color(0.227f, 0.012f, 0.012f, 1f));
                _ownedWetFleshMaterial.SetColor(ColorId, new Color(0.227f, 0.012f, 0.012f, 1f));
                if (_ownedWetFleshMaterial.HasProperty(SmoothnessId))
                    _ownedWetFleshMaterial.SetFloat(SmoothnessId, 0.88f);
                _wetFleshMaterial = _ownedWetFleshMaterial;
            }

            if (_boneMaterial == null)
            {
                _ownedBoneMaterial = new Material(urpLit);
                _ownedBoneMaterial.name = "M_JaggedStump_Bone_Runtime";
                _ownedBoneMaterial.SetColor(BaseColorId, new Color(0.86f, 0.82f, 0.72f, 1f));
                _ownedBoneMaterial.SetColor(ColorId, new Color(0.86f, 0.82f, 0.72f, 1f));
                if (_ownedBoneMaterial.HasProperty(SmoothnessId))
                    _ownedBoneMaterial.SetFloat(SmoothnessId, 0.42f);
                _boneMaterial = _ownedBoneMaterial;
            }

            _sharedMaterials = new[] { _wetFleshMaterial, _boneMaterial };
        }

        private void BuildVariantMeshes()
        {
            _variantMeshes[0] = BuildJaggedStumpMesh("CoopJaggedStumpMesh_Var0", seed: 0x3A17u, shardCount: 3, boneSkew: 0.014f);
            _variantMeshes[1] = BuildJaggedStumpMesh("CoopJaggedStumpMesh_Var1", seed: 0x91E5u, shardCount: 2, boneSkew: -0.018f);
            _variantMeshes[2] = BuildJaggedStumpMesh("CoopJaggedStumpMesh_Var2", seed: 0xC4B9u, shardCount: 4, boneSkew: 0.011f);
        }

        private static Mesh BuildJaggedStumpMesh(string meshName, uint seed, int shardCount, float boneSkew)
        {
            const int sides = 12;
            const int rings = 4;

            var vertices = new List<Vector3>(256);
            var fleshTriangles = new List<int>(192);
            var boneTriangles = new List<int>(128);

            // 1) Torn-flesh outer collar (Submesh 0): flared organic cuff with jagged rim teeth
            float[] ringY = { -0.045f, -0.010f, 0.025f, 0.062f };
            float[] ringBaseRadius = { 0.095f, 0.112f, 0.104f, 0.072f };
            Vector3[,] ringVerts = new Vector3[rings, sides];

            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    float angle = (s / (float)sides) * Mathf.PI * 2f;
                    float jRadial = 1.0f + (HashUnit(seed, r * 31 + s) - 0.5f) * (r == rings - 1 ? 0.42f : 0.24f);
                    float toothLift = (r >= rings - 2)
                        ? ((s & 1) == 0 ? 0.026f : -0.014f) * (0.65f + HashUnit(seed + 17u, s))
                        : 0f;

                    float rad = ringBaseRadius[r] * jRadial;
                    ringVerts[r, s] = new Vector3(
                        Mathf.Cos(angle) * rad,
                        ringY[r] + toothLift,
                        Mathf.Sin(angle) * rad);
                }
            }

            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int next = (s + 1) % sides;
                    AddFlatTri(vertices, fleshTriangles, ringVerts[r, s], ringVerts[r, next], ringVerts[r + 1, next]);
                    AddFlatTri(vertices, fleshTriangles, ringVerts[r, s], ringVerts[r + 1, next], ringVerts[r + 1, s]);
                }
            }

            // Recessed wet meat cavity cap closing the jagged collar around the bone core
            Vector3 cavityCenter = new Vector3(0f, 0.012f, 0f);
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddFlatTri(vertices, fleshTriangles, cavityCenter, ringVerts[rings - 1, next], ringVerts[rings - 1, s]);
            }

            Vector3 baseCap = new Vector3(0f, -0.045f, 0f);
            for (int s = 0; s < sides; s++)
            {
                int next = (s + 1) % sides;
                AddFlatTri(vertices, fleshTriangles, baseCap, ringVerts[0, s], ringVerts[0, next]);
            }

            // 2) Protruding fractured bone shaft + jagged splinters (Submesh 1)
            const int boneSides = 7;
            Vector3[] boneBottom = new Vector3[boneSides];
            Vector3[] boneTop = new Vector3[boneSides];
            Vector3 topCenter = new Vector3(boneSkew, 0.115f, -boneSkew * 0.65f);
            Vector3 bottomCenter = new Vector3(0f, 0.005f, 0f);

            for (int s = 0; s < boneSides; s++)
            {
                float angle = (s / (float)boneSides) * Mathf.PI * 2f;
                float rBot = 0.044f * (0.88f + 0.24f * HashUnit(seed + 53u, s));
                float rTop = 0.036f * (0.80f + 0.35f * HashUnit(seed + 79u, s));
                float jaggedTip = ((s & 1) == 0 ? 0.032f : -0.012f) + 0.016f * HashUnit(seed + 101u, s);

                boneBottom[s] = new Vector3(Mathf.Cos(angle) * rBot, 0.005f, Mathf.Sin(angle) * rBot);
                boneTop[s] = new Vector3(
                    boneSkew + Mathf.Cos(angle) * rTop,
                    0.105f + jaggedTip,
                    -boneSkew * 0.65f + Mathf.Sin(angle) * rTop);
            }

            for (int s = 0; s < boneSides; s++)
            {
                int next = (s + 1) % boneSides;
                AddFlatTri(vertices, boneTriangles, boneBottom[s], boneBottom[next], boneTop[next]);
                AddFlatTri(vertices, boneTriangles, boneBottom[s], boneTop[next], boneTop[s]);
                AddFlatTri(vertices, boneTriangles, topCenter, boneTop[next], boneTop[s]);
                AddFlatTri(vertices, boneTriangles, bottomCenter, boneBottom[s], boneBottom[next]);
            }

            // Asymmetric sharp fractured bone splinters jutting off the rim
            for (int k = 0; k < shardCount; k++)
            {
                float shardAngle = ((k + 0.35f * HashUnit(seed + 131u, k)) / shardCount) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(shardAngle), 0f, Mathf.Sin(shardAngle));
                Vector3 tan = new Vector3(-dir.z, 0f, dir.x);

                Vector3 rootA = dir * 0.032f + tan * 0.014f + new Vector3(0f, 0.055f, 0f);
                Vector3 rootB = dir * 0.032f - tan * 0.014f + new Vector3(0f, 0.055f, 0f);
                Vector3 rootC = dir * 0.010f + new Vector3(0f, 0.072f, 0f);
                float tipHeight = 0.145f + 0.045f * HashUnit(seed + 193u, k);
                Vector3 tip = dir * (0.048f + 0.015f * HashUnit(seed + 211u, k)) + new Vector3(boneSkew, tipHeight, 0f);

                AddFlatTri(vertices, boneTriangles, rootA, rootB, tip);
                AddFlatTri(vertices, boneTriangles, rootB, rootC, tip);
                AddFlatTri(vertices, boneTriangles, rootC, rootA, tip);
            }

            var mesh = new Mesh { name = meshName };
            mesh.subMeshCount = 2;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(fleshTriangles, 0);
            mesh.SetTriangles(boneTriangles, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddFlatTri(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
        {
            int idx = verts.Count;
            verts.Add(a);
            verts.Add(b);
            verts.Add(c);
            tris.Add(idx);
            tris.Add(idx + 1);
            tris.Add(idx + 2);
        }

        private static float HashUnit(uint seed, int index)
        {
            uint h = seed ^ ((uint)(index + 1) * 0x9E3779B9u);
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return (h & 0xFFFFu) / 65535.0f;
        }

        private void CleanupOwnedAssets()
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

            if (_ownedWetFleshMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(_ownedWetFleshMaterial);
                else
                    DestroyImmediate(_ownedWetFleshMaterial);
                _ownedWetFleshMaterial = null;
            }

            if (_ownedBoneMaterial != null)
            {
                if (Application.isPlaying)
                    Destroy(_ownedBoneMaterial);
                else
                    DestroyImmediate(_ownedBoneMaterial);
                _ownedBoneMaterial = null;
            }

            _sharedMaterials = null;
            _prewarmed = false;
        }
    }
}
