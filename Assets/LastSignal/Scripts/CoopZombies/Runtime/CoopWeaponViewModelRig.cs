using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Metadata and socket rig attached to normalized S008 first-person weapon viewmodel prefabs.
    /// Enforces Layer 29 (FirstPersonViewmodel), disables physics colliders, disables shadows/occlusion culling,
    /// and applies zero-allocation Overclock visual signifiers via MaterialPropertyBlock.
    /// </summary>
    public sealed class CoopWeaponViewModelRig : MonoBehaviour
    {
        public const int ViewModelLayer = 29; // ProjectSettings/TagManager.asset: FirstPersonViewmodel

        private static readonly List<Collider> _colliderScratch = new List<Collider>(4);
        private static readonly List<Renderer> _rendererScratch = new List<Renderer>(4);
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static MaterialPropertyBlock _overclockMpb;

        public Transform MuzzleSocket;
        public Transform EjectionPort;
        public Transform AdsSightAnchor;
        [Header("S032D Bolt / Slide Blowback (Optional)")]
        [SerializeField] public Transform BoltOrSlideTransform;
        [SerializeField] public Vector3 BoltBlowbackLocalOffset = new Vector3(0f, 0f, -0.045f);
        public Vector3 HipPositionOffset = new Vector3(0.20f, -0.18f, 0.42f);
        public Vector3 HipRotationEuler = Vector3.zero;
        public float AdsSightDistance = 0.24f;
        public float AdsZoomMultiplier = 0.78f;
        public Vector3 BaseViewScale = Vector3.one;

        private const float BoltBackDurationSeconds = 0.018f;
        private const float BoltForwardDurationSeconds = 0.037f;
        private const float BoltTotalDurationSeconds = 0.055f;

        private Vector3 _boltRestLocalPos;
        private bool _hasCachedBoltRestPos;
        private Transform _cachedBoltTransform;
        private float _boltBlowbackElapsed = -1f;
        private int _lastBoltStepFrame = -1;
        private WeaponCycleState _currentWeaponCycleState = WeaponCycleState.Ready;

        public bool IsBoltBlowbackActive => _boltBlowbackElapsed >= 0f;
        public Vector3 BoltRestLocalPosition => _boltRestLocalPos;
        public WeaponCycleState CurrentWeaponCycleState => _currentWeaponCycleState;

        public void NotifyWeaponCycleState(WeaponCycleState state)
        {
            _currentWeaponCycleState = state;
            if (state == WeaponCycleState.Firing)
                TriggerBoltBlowback();
        }

        private void Awake()
        {
            CacheBoltRestPosition();
        }

        private void OnDisable()
        {
            ResetBoltPosition();
        }

        private void Update()
        {
            if (_boltBlowbackElapsed >= 0f && _lastBoltStepFrame != Time.frameCount)
                StepBoltBlowback(Time.deltaTime);
        }

        public void TriggerBoltBlowback()
        {
            if (BoltOrSlideTransform == null)
                return;

            CacheBoltRestPosition();
            _boltBlowbackElapsed = 0f;
            BoltOrSlideTransform.localPosition = _boltRestLocalPos;
        }

        public void StepBoltBlowback(float dt)
        {
            _lastBoltStepFrame = Time.frameCount;
            if (_boltBlowbackElapsed < 0f || BoltOrSlideTransform == null || dt <= 0f)
                return;

            _boltBlowbackElapsed += dt;
            if (_boltBlowbackElapsed < BoltBackDurationSeconds)
            {
                float t = _boltBlowbackElapsed / BoltBackDurationSeconds;
                float eased = 1f - (1f - t) * (1f - t);
                BoltOrSlideTransform.localPosition = _boltRestLocalPos + BoltBlowbackLocalOffset * eased;
            }
            else if (_boltBlowbackElapsed < BoltTotalDurationSeconds)
            {
                float t = (_boltBlowbackElapsed - BoltBackDurationSeconds) / BoltForwardDurationSeconds;
                BoltOrSlideTransform.localPosition = _boltRestLocalPos + BoltBlowbackLocalOffset * (1f - t);
            }
            else
            {
                BoltOrSlideTransform.localPosition = _boltRestLocalPos;
                _boltBlowbackElapsed = -1f;
            }
        }

        public void ResetBoltPosition()
        {
            if (BoltOrSlideTransform != null && _hasCachedBoltRestPos && _cachedBoltTransform == BoltOrSlideTransform)
                BoltOrSlideTransform.localPosition = _boltRestLocalPos;

            _boltBlowbackElapsed = -1f;
        }

        private void CacheBoltRestPosition()
        {
            if (BoltOrSlideTransform == null)
                return;

            if (!_hasCachedBoltRestPos || _cachedBoltTransform != BoltOrSlideTransform)
            {
                _boltRestLocalPos = BoltOrSlideTransform.localPosition;
                _cachedBoltTransform = BoltOrSlideTransform;
                _hasCachedBoltRestPos = true;
            }
        }

        /// <summary>
        /// Assigns Layer 29 recursively across this viewmodel hierarchy and disables any colliders.
        /// </summary>
        public void ApplyViewModelLayerRecursive()
        {
            ApplyViewModelLayerRecursive(gameObject);
        }

        /// <summary>
        /// Zero-allocation Overclock / Wonder-Weapon visual signifier via MaterialPropertyBlock.
        /// Never instantiates or mutates sharedMaterials.
        /// </summary>
        public void ApplyOverclockVisual(OverclockTier tier, bool isWonderWeapon)
        {
            _rendererScratch.Clear();
            GetComponentsInChildren(true, _rendererScratch);

            bool clear = tier == OverclockTier.Tier0 && !isWonderWeapon;
            if (clear)
            {
                for (int i = 0; i < _rendererScratch.Count; i++)
                {
                    Renderer r = _rendererScratch[i];
                    if (r != null)
                        r.SetPropertyBlock(null);
                }
                _rendererScratch.Clear();
                return;
            }

            if (_overclockMpb == null)
                _overclockMpb = new MaterialPropertyBlock();

            Color emission = GetOverclockEmission(tier, isWonderWeapon);
            for (int i = 0; i < _rendererScratch.Count; i++)
            {
                Renderer r = _rendererScratch[i];
                if (r == null)
                    continue;

                _overclockMpb.Clear();
                _overclockMpb.SetColor(EmissionColorId, emission);
                r.SetPropertyBlock(_overclockMpb);
            }
            _rendererScratch.Clear();
        }

        private static Color GetOverclockEmission(OverclockTier tier, bool isWonderWeapon)
        {
            switch (tier)
            {
                case OverclockTier.Tier1:
                    return new Color(0.18f, 0.45f, 0.85f, 1f);
                case OverclockTier.Tier2:
                    return new Color(0.75f, 0.22f, 0.95f, 1f);
                case OverclockTier.Tier3:
                    return new Color(1.15f, 0.42f, 0.14f, 1f);
                default:
                    return isWonderWeapon
                        ? new Color(0.08f, 0.42f, 0.58f, 1f)
                        : Color.black;
            }
        }

        /// <summary>
        /// Zero-allocation recursive Layer 29 assignment and collider disabling for any viewmodel root.
        /// </summary>
        public static void ApplyViewModelLayerRecursive(GameObject root)
        {
            if (root == null)
                return;

            ApplyRecursive(root.transform);
        }

        private static void ApplyRecursive(Transform node)
        {
            GameObject go = node.gameObject;
            if (go.layer != ViewModelLayer)
                go.layer = ViewModelLayer;

            _colliderScratch.Clear();
            go.GetComponents(_colliderScratch);
            for (int i = 0; i < _colliderScratch.Count; i++)
            {
                if (_colliderScratch[i] != null && _colliderScratch[i].enabled)
                    _colliderScratch[i].enabled = false;
            }
            _colliderScratch.Clear();

            _rendererScratch.Clear();
            go.GetComponents(_rendererScratch);
            for (int i = 0; i < _rendererScratch.Count; i++)
            {
                Renderer r = _rendererScratch[i];
                if (r == null) continue;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.allowOcclusionWhenDynamic = false;
            }
            _rendererScratch.Clear();

            int childCount = node.childCount;
            for (int i = 0; i < childCount; i++)
                ApplyRecursive(node.GetChild(i));
        }
    }
}
