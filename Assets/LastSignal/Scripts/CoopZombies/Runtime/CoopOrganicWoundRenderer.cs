using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-01 WP-02: Zero-GC MaterialPropertyBlock driver for URP_ZombieOrganicWound.shader.
    /// Maintains a 4-slot local-space wound sphere ring-buffer (_WoundSpheres[4]) with &lt; 0.12m
    /// impact merging (+0.04m up to 0.26m) and 0 runtime material allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopOrganicWoundRenderer : MonoBehaviour
    {
        public const int MaxWoundSpheres = 4;

        private static readonly int WoundSpheresId = Shader.PropertyToID("_WoundSpheres");

        [SerializeField] private Renderer[] _targetRenderers = Array.Empty<Renderer>();

        private readonly Vector4[] _woundSpheres = new Vector4[MaxWoundSpheres];
        private readonly Renderer[] _discoveryScratch = new Renderer[16];
        private MaterialPropertyBlock _mpb;
        private Transform _localSpaceReference;
        private int _nextSlotIndex;
        private int _activeWoundCount;
        private bool _initialized;

        public int ActiveWoundCount => _activeWoundCount;
        public int NextSlotIndex => _nextSlotIndex;
        public int TargetRendererCount => _targetRenderers != null ? _targetRenderers.Length : 0;

        public Vector4 GetWoundSphere(int index)
        {
            if (index < 0 || index >= MaxWoundSpheres)
                return Vector4.zero;
            return _woundSpheres[index];
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            if (!_initialized)
            {
                DiscoverRenderersIfNeeded();
                ResolveLocalSpaceReference();
                _initialized = true;
                PushPropertyBlock();
            }
        }

        public void BindRenderers(Renderer[] renderers, Transform localSpaceReference = null)
        {
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            _targetRenderers = renderers ?? Array.Empty<Renderer>();
            if (localSpaceReference != null)
            {
                _localSpaceReference = localSpaceReference;
            }
            else
            {
                ResolveLocalSpaceReference();
            }

            _initialized = true;
            PushPropertyBlock();
        }

        public void RebindRenderers()
        {
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            _targetRenderers = Array.Empty<Renderer>();
            DiscoverRenderersIfNeeded();
            ResolveLocalSpaceReference();
            _initialized = true;
            PushPropertyBlock();
        }

        public int AddWoundWorld(Vector3 worldHitPoint, float radiusMeters, out bool merged)
        {
            EnsureInitialized();
            Transform refTr = _localSpaceReference != null ? _localSpaceReference : transform;
            Vector3 localPos = refTr.InverseTransformPoint(worldHitPoint);
            return AddWoundLocal(localPos, radiusMeters, out merged);
        }

        public int AddWoundLocal(Vector3 localPos, float radiusMeters, out bool merged)
        {
            EnsureInitialized();

            float mergeDistSq = OrganicDismembermentCalculator.WoundMergeDistanceMeters *
                                OrganicDismembermentCalculator.WoundMergeDistanceMeters;

            for (int i = 0; i < MaxWoundSpheres; i++)
            {
                Vector4 existing = _woundSpheres[i];
                if (existing.w <= 0.0001f)
                    continue;

                float dx = localPos.x - existing.x;
                float dy = localPos.y - existing.y;
                float dz = localPos.z - existing.z;
                if ((dx * dx + dy * dy + dz * dz) <= mergeDistSq)
                {
                    existing.w = Mathf.Min(
                        OrganicDismembermentCalculator.WoundMaxMergedRadiusMeters,
                        existing.w + OrganicDismembermentCalculator.WoundMergeRadiusExpandMeters);
                    _woundSpheres[i] = existing;
                    merged = true;
                    PushPropertyBlock();
                    return i;
                }
            }

            float safeRadius = (!float.IsNaN(radiusMeters) && !float.IsInfinity(radiusMeters))
                ? Mathf.Clamp(radiusMeters, 0.07f, OrganicDismembermentCalculator.WoundMaxMergedRadiusMeters)
                : 0.09f;

            int slotIndex = _nextSlotIndex;
            _woundSpheres[slotIndex] = new Vector4(localPos.x, localPos.y, localPos.z, safeRadius);
            _nextSlotIndex = (_nextSlotIndex + 1) % MaxWoundSpheres;
            if (_activeWoundCount < MaxWoundSpheres)
                _activeWoundCount++;

            merged = false;
            PushPropertyBlock();
            return slotIndex;
        }

        public void ClearWounds()
        {
            if (_mpb == null)
                _mpb = new MaterialPropertyBlock();

            for (int i = 0; i < MaxWoundSpheres; i++)
                _woundSpheres[i] = Vector4.zero;

            _nextSlotIndex = 0;
            _activeWoundCount = 0;
            PushPropertyBlock();
        }

        private void DiscoverRenderersIfNeeded()
        {
            if (_targetRenderers != null && _targetRenderers.Length > 0)
            {
                for (int i = 0; i < _targetRenderers.Length; i++)
                {
                    if (_targetRenderers[i] != null)
                        return;
                }
            }

            CoopZombieEyeGlowController eyeCtrl = GetComponent<CoopZombieEyeGlowController>();
            Renderer[] candidates = GetComponentsInChildren<Renderer>(true);
            int count = 0;

            for (int i = 0; i < candidates.Length && count < _discoveryScratch.Length; i++)
            {
                Renderer r = candidates[i];
                if (r == null)
                    continue;
                if (eyeCtrl != null && eyeCtrl.OwnsRenderer(r))
                    continue;
                if (IsEyeOrStumpName(r.name))
                    continue;

                if (r is SkinnedMeshRenderer || r is MeshRenderer)
                    _discoveryScratch[count++] = r;
            }

            if (count == 0)
            {
                _targetRenderers = Array.Empty<Renderer>();
                return;
            }

            _targetRenderers = new Renderer[count];
            for (int i = 0; i < count; i++)
                _targetRenderers[i] = _discoveryScratch[i];
        }

        private void ResolveLocalSpaceReference()
        {
            if (_targetRenderers != null)
            {
                for (int i = 0; i < _targetRenderers.Length; i++)
                {
                    if (_targetRenderers[i] != null)
                    {
                        _localSpaceReference = _targetRenderers[i].transform;
                        return;
                    }
                }
            }
            _localSpaceReference = transform;
        }

        private void PushPropertyBlock()
        {
            if (_mpb == null || _targetRenderers == null)
                return;

            for (int i = 0; i < _targetRenderers.Length; i++)
            {
                Renderer r = _targetRenderers[i];
                if (r == null)
                    continue;

                r.GetPropertyBlock(_mpb);
                _mpb.SetVectorArray(WoundSpheresId, _woundSpheres);
                r.SetPropertyBlock(_mpb);
            }
        }

        private static bool IsEyeOrStumpName(string objectName)
        {
            if (string.IsNullOrEmpty(objectName))
                return false;

            return string.Equals(objectName, "LeftEyeGlow", StringComparison.Ordinal)
                || string.Equals(objectName, "RightEyeGlow", StringComparison.Ordinal)
                || string.Equals(objectName, "EyeGlow", StringComparison.Ordinal)
                || objectName.StartsWith("JaggedStump_", StringComparison.Ordinal);
        }
    }
}
