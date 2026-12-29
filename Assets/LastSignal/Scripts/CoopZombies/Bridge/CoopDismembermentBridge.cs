using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// S014 Bridge presenting limb dismemberment, Head-Pop fracture chunks, gore stump caps,
    /// and mid-match Reduced Gore toggling with zero steady-state allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopDismembermentBridge : MonoBehaviour, ICoopDismembermentBridge
    {
        private static readonly ProfilerMarker DismemberResolveMarker =
            new ProfilerMarker("LastSignal.Combat.DismemberResolve");

        private const int GoreStumpLayer = 2; // Ignore Raycast
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private CoopZombieAgent _agent;
        private ZombieDismemberment _legacyDismemberment;
        private Animator _animator;
        private CoopZombieMatchController _match;
        private CoopPolygonThemeCatalog _themeCatalog;
        private CoopSeveredLimbPool _severedLimbPool;
        private CoopVfxPoolManager _vfxPool;
        private CoopOrganicDismembermentController _organicController;

        private ZombieArchetype _archetype = ZombieArchetype.Shambler;

        // Cached skeletal bones (KevinIglesias rig names + HumanBodyBones fallback)
        private Transform _headBone;
        private Transform _neckBone;
        private Transform _leftArmBone;
        private Transform _rightArmBone;
        private Transform _leftLegBone;
        private Transform _rightLegBone;
        private Transform _leftThighBone;
        private Transform _rightThighBone;

        // Cached primitive fallback limbs (if spawned without a custom model)
        private Transform _headPrimitive;
        private Transform _leftArmPrimitive;
        private Transform _rightArmPrimitive;
        private Transform _leftLegPrimitive;
        private Transform _rightLegPrimitive;

        private Vector3 _headPrimitiveBaseScale = Vector3.one;
        private Vector3 _leftArmPrimitiveBaseScale = Vector3.one;
        private Vector3 _rightArmPrimitiveBaseScale = Vector3.one;
        private Vector3 _leftLegPrimitiveBaseScale = Vector3.one;
        private Vector3 _rightLegPrimitiveBaseScale = Vector3.one;

        private Renderer[] _headPrimitiveRenderers;
        private Renderer[] _leftArmPrimitiveRenderers;
        private Renderer[] _rightArmPrimitiveRenderers;
        private Renderer[] _leftLegPrimitiveRenderers;
        private Renderer[] _rightLegPrimitiveRenderers;

        // Pre-created lightweight Gore Stump Caps
        private GameObject _headStumpCap;
        private GameObject _leftArmStumpCap;
        private GameObject _rightArmStumpCap;
        private GameObject _leftLegStumpCap;
        private GameObject _rightLegStumpCap;
        private Material _ownedStumpMaterial;
        private Material _ownedBoneMaterial;
        private Material[] _stumpSharedMaterials;
        private Mesh _ownedFallbackStumpMesh;

        private bool _cachesInitialized;
        private bool _stumpsCreated;
        private bool _isSubscribed;
        private bool _bonesCollapsedState;

        public byte DismemberMask { get; private set; }
        public bool IsCrawler { get; private set; }
        public bool IsHeadPopped { get; private set; }

        public GameObject LastDetachedLimbRoot { get; private set; }
        public int DetachedLimbSpawnCount { get; private set; }

        public bool AreGoreStumpsVisible =>
            (_headStumpCap != null && _headStumpCap.activeSelf)
            || (_leftArmStumpCap != null && _leftArmStumpCap.activeSelf)
            || (_rightArmStumpCap != null && _rightArmStumpCap.activeSelf)
            || (_leftLegStumpCap != null && _leftLegStumpCap.activeSelf)
            || (_rightLegStumpCap != null && _rightLegStumpCap.activeSelf)
            || (!IsReducedGoreActive() && _organicController != null && _organicController.ActiveAttachedStumpCount > 0);

        public bool AreSeveredBonesCollapsed
        {
            get
            {
                byte masked = (byte)(DismemberMask & DismemberFlags.ValidMask);
                if (masked == DismemberFlags.None || IsReducedGoreActive())
                    return false;

                bool hasAnyCachedTransform = false;
                if (!CheckLimbCollapsedIfPresent(masked, DismemberFlags.Head, _headBone, _headPrimitive, ref hasAnyCachedTransform))
                    return false;
                if (!CheckLimbCollapsedIfPresent(masked, DismemberFlags.LArm, _leftArmBone, _leftArmPrimitive, ref hasAnyCachedTransform))
                    return false;
                if (!CheckLimbCollapsedIfPresent(masked, DismemberFlags.RArm, _rightArmBone, _rightArmPrimitive, ref hasAnyCachedTransform))
                    return false;
                if (!CheckLimbCollapsedIfPresent(masked, DismemberFlags.LLeg, _leftLegBone, _leftLegPrimitive, ref hasAnyCachedTransform))
                    return false;
                if (!CheckLimbCollapsedIfPresent(masked, DismemberFlags.RLeg, _rightLegBone, _rightLegPrimitive, ref hasAnyCachedTransform))
                    return false;

                return hasAnyCachedTransform || _bonesCollapsedState;
            }
        }

        private void Awake()
        {
            CacheComponentReferences();
            CacheBoneAndPrimitiveTransforms();
            EnsureGoreStumpCaps();
            RefreshVisualState();
        }

        private void OnEnable()
        {
            SubscribeGoreEvents();
            RefreshVisualState();
        }

        private void OnDisable()
        {
            UnsubscribeGoreEvents();
        }

        private void OnDestroy()
        {
            UnsubscribeGoreEvents();
            DestroyOwnedStumpAsset(ref _ownedStumpMaterial);
            DestroyOwnedStumpAsset(ref _ownedBoneMaterial);
            DestroyOwnedStumpAsset(ref _ownedFallbackStumpMesh);
            _stumpSharedMaterials = null;
        }

        private static void DestroyOwnedStumpAsset<T>(ref T asset) where T : UnityEngine.Object
        {
            if (asset == null)
                return;
            if (Application.isPlaying)
                Destroy(asset);
            else
                DestroyImmediate(asset);
            asset = null;
        }

        private void LateUpdate()
        {
            byte masked = (byte)(DismemberMask & DismemberFlags.ValidMask);
            if (masked == DismemberFlags.None)
                return;

            bool reducedGore = IsReducedGoreActive();
            if (reducedGore)
            {
                ApplyBoneScalesForMask(masked, collapse: false);
                SetAllStumpCapsActive(false);
                _bonesCollapsedState = false;
            }
            else
            {
                ApplyBoneScalesForMask(masked, collapse: true);
                if (_organicController != null)
                    UpdateStumpCapsForMask(masked, visible: true);
                _bonesCollapsedState = true;
            }
        }

        public void BindAgent(CoopZombieAgent agent, CoopZombieMatchController match, CoopPolygonThemeCatalog catalog)
        {
            if (agent != null)
                _agent = agent;
            if (match != null)
                _match = match;
            if (catalog != null)
                _themeCatalog = catalog;

            CacheComponentReferences();
            CacheBoneAndPrimitiveTransforms();
            EnsureGoreStumpCaps();
            ResolveVfxPool(allowSceneLookup: true);
            ResolveSeveredLimbPool(allowCreate: false);
            RefreshVisualState();
        }

        public void ResetForSpawn(ZombieArchetype archetype, float maxHealth)
        {
            _archetype = archetype;
            DismemberMask = DismemberFlags.None;
            IsCrawler = false;
            IsHeadPopped = false;
            LastDetachedLimbRoot = null;
            DetachedLimbSpawnCount = 0;
            _bonesCollapsedState = false;

            // Ensure primitive caches exist if CoopZombieAgent created them right before BindAgent/ResetForSpawn.
            CachePrimitiveFallbacks();
            RestoreAllLimbsAndHideStumps();
        }

        public void PresentSeverOutcome(in DismemberHitOutcome outcome, Vector3 hitPoint, Vector3 hitDirection)
        {
            using (DismemberResolveMarker.Auto())
            {
                DismemberMask = (byte)(outcome.ResultingDismemberMask & DismemberFlags.ValidMask);
                IsCrawler = outcome.IsCrawler;
                if (outcome.HeadPopped)
                    IsHeadPopped = true;

                if (outcome.LimbSevered)
                {
                    byte flag = (byte)(outcome.NewlySeveredFlag & DismemberFlags.ValidMask);
                    Vector3 spawnPos = hitPoint.sqrMagnitude > 0.0001f
                        ? hitPoint
                        : GetAnchorWorldPosition(flag);
                    Vector3 dir = hitDirection.sqrMagnitude > 0.0001f ? hitDirection.normalized : transform.forward;

                    if (!IsReducedGoreActive())
                    {
                        SpawnDetachedLimbChunks(flag, spawnPos, dir);
                    }

                    RefreshVisualState();

                    ResolveVfxPool(allowSceneLookup: true);
                    _vfxPool?.OnWeaponHitConfirmed(
                        HitFeedbackTier.KillOrDismember,
                        outcome.Zone,
                        spawnPos,
                        -dir,
                        isEnvironment: false,
                        spDelta: outcome.HeadPopBonusSp,
                        overclockTier: OverclockTier.Tier0);
                }
                else
                {
                    RefreshVisualState();
                }
            }
        }

        public void ApplyRemoteDismemberMask(byte dismemberMask, bool isDead, bool reducedGore)
        {
            using (DismemberResolveMarker.Auto())
            {
                byte sanitized = (byte)(dismemberMask & DismemberFlags.ValidMask);
                byte newlySevered = (byte)(sanitized & ~DismemberMask);

                DismemberMask = (byte)(DismemberMask | sanitized);
                if (DismemberFlags.HasHead(DismemberMask))
                    IsHeadPopped = true;

                bool canCrawl = _agent != null ? _agent.CanConvertToCrawler : _archetype != ZombieArchetype.SignalHusk;
                IsCrawler = !isDead && ((_agent != null && _agent.IsCrawler) || (canCrawl && DismemberFlags.HasAnyLeg(DismemberMask)));

                if (newlySevered != DismemberFlags.None && !reducedGore && !IsReducedGoreActive())
                {
                    Vector3 fallbackDir = -transform.forward;
                    SpawnDetachedLimbChunks(newlySevered, Vector3.zero, fallbackDir, usePerLimbAnchor: true);
                }

                RefreshVisualState();
            }
        }

        public void RestorePreservedDismemberMask(byte dismemberMask, bool isCrawler, bool isDead, bool reducedGore)
        {
            using (DismemberResolveMarker.Auto())
            {
                CacheComponentReferences();
                CacheBoneAndPrimitiveTransforms();
                EnsureGoreStumpCaps();

                byte sanitized = (byte)(dismemberMask & DismemberFlags.ValidMask);
                DismemberMask = sanitized;
                IsHeadPopped = DismemberFlags.HasHead(sanitized);

                bool canCrawl = _agent != null ? _agent.CanConvertToCrawler : _archetype != ZombieArchetype.SignalHusk;
                IsCrawler = !isDead && canCrawl && (isCrawler || DismemberFlags.HasAnyLeg(sanitized));

                if (reducedGore || IsReducedGoreActive())
                    RestoreAllLimbsAndHideStumps();
                else
                    RefreshVisualState();
            }
        }

        public void ResetForDespawn()
        {
            DismemberMask = DismemberFlags.None;
            IsCrawler = false;
            IsHeadPopped = false;
            _bonesCollapsedState = false;
            RestoreAllLimbsAndHideStumps();
        }

        private void CacheComponentReferences()
        {
            if (_agent == null)
                _agent = GetComponent<CoopZombieAgent>();
            if (_legacyDismemberment == null)
                _legacyDismemberment = GetComponent<ZombieDismemberment>();
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);
            if (_organicController == null)
                _organicController = GetComponent<CoopOrganicDismembermentController>();
            if (_match == null)
                _match = CoopZombieMatchController.Instance;
            if (_themeCatalog == null && _match != null)
                _themeCatalog = _match.ThemeCatalog;
            if (_vfxPool == null)
                _vfxPool = GetComponentInParent<CoopVfxPoolManager>();
        }

        private void CacheBoneAndPrimitiveTransforms()
        {
            if (!_cachesInitialized)
            {
                FindRigBonesIterative(transform);

                if (_animator != null && _animator.isHuman)
                {
                    if (_headBone == null) _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
                    if (_neckBone == null) _neckBone = _animator.GetBoneTransform(HumanBodyBones.Neck);
                    if (_leftArmBone == null) _leftArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                    if (_rightArmBone == null) _rightArmBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                    if (_leftLegBone == null) _leftLegBone = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                    if (_rightLegBone == null) _rightLegBone = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                    if (_leftThighBone == null) _leftThighBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                    if (_rightThighBone == null) _rightThighBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                }
                else if (_animator != null)
                {
                    if (_headBone == null) _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
                    if (_neckBone == null) _neckBone = _animator.GetBoneTransform(HumanBodyBones.Neck);
                    if (_leftArmBone == null) _leftArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                    if (_rightArmBone == null) _rightArmBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                    if (_leftLegBone == null) _leftLegBone = _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                    if (_rightLegBone == null) _rightLegBone = _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                    if (_leftThighBone == null) _leftThighBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                    if (_rightThighBone == null) _rightThighBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                }

                if (_leftLegBone == null) _leftLegBone = _leftThighBone;
                if (_rightLegBone == null) _rightLegBone = _rightThighBone;

                _cachesInitialized = true;
            }

            CachePrimitiveFallbacks();
        }

        private void FindRigBonesIterative(Transform root)
        {
            if (root == null)
                return;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                string n = child.name;
                if (n == "B-head") _headBone = child;
                else if (n == "B-neck") _neckBone = child;
                else if (n == "B-upper_arm.L") _leftArmBone = child;
                else if (n == "B-upper_arm.R") _rightArmBone = child;
                else if (n == "B-shin.L") _leftLegBone = child;
                else if (n == "B-shin.R") _rightLegBone = child;
                else if (n == "B-thigh.L") _leftThighBone = child;
                else if (n == "B-thigh.R") _rightThighBone = child;

                if (child.childCount > 0)
                    FindRigBonesIterative(child);
            }
        }

        private void CachePrimitiveFallbacks()
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                string n = child.name;
                if (n == "ZombieHead" && _headPrimitive == null)
                {
                    _headPrimitive = child;
                    _headPrimitiveBaseScale = child.localScale;
                    _headPrimitiveRenderers = child.GetComponentsInChildren<Renderer>(true);
                }
                else if (n == "ZombieLeftArm" && _leftArmPrimitive == null)
                {
                    _leftArmPrimitive = child;
                    _leftArmPrimitiveBaseScale = child.localScale;
                    _leftArmPrimitiveRenderers = child.GetComponentsInChildren<Renderer>(true);
                }
                else if (n == "ZombieRightArm" && _rightArmPrimitive == null)
                {
                    _rightArmPrimitive = child;
                    _rightArmPrimitiveBaseScale = child.localScale;
                    _rightArmPrimitiveRenderers = child.GetComponentsInChildren<Renderer>(true);
                }
                else if (n == "ZombieLeftLeg" && _leftLegPrimitive == null)
                {
                    _leftLegPrimitive = child;
                    _leftLegPrimitiveBaseScale = child.localScale;
                    _leftLegPrimitiveRenderers = child.GetComponentsInChildren<Renderer>(true);
                }
                else if (n == "ZombieRightLeg" && _rightLegPrimitive == null)
                {
                    _rightLegPrimitive = child;
                    _rightLegPrimitiveBaseScale = child.localScale;
                    _rightLegPrimitiveRenderers = child.GetComponentsInChildren<Renderer>(true);
                }
            }
        }

        private void EnsureGoreStumpCaps()
        {
            if (_stumpsCreated)
                return;

            ResolveStumpMaterial();

            Transform headAnchor = ResolveHeadStumpAnchor(out Vector3 headLocalPos);
            _headStumpCap = CreateGoreStumpCap("GoreStump_Head", 0, headAnchor, headLocalPos, new Vector3(1.10f, 1.10f, 1.10f));

            Transform lArmAnchor = ResolveLimbStumpAnchor(_leftArmBone, null, new Vector3(-0.30f, 1.28f, 0f), out Vector3 lArmLocalPos);
            _leftArmStumpCap = CreateGoreStumpCap("GoreStump_LArm", 1, lArmAnchor, lArmLocalPos, new Vector3(0.80f, 0.80f, 0.80f));

            Transform rArmAnchor = ResolveLimbStumpAnchor(_rightArmBone, null, new Vector3(0.30f, 1.28f, 0f), out Vector3 rArmLocalPos);
            _rightArmStumpCap = CreateGoreStumpCap("GoreStump_RArm", 2, rArmAnchor, rArmLocalPos, new Vector3(0.80f, 0.80f, 0.80f));

            Transform lLegAnchor = ResolveLimbStumpAnchor(_leftLegBone, _leftThighBone, new Vector3(-0.14f, 0.56f, 0f), out Vector3 lLegLocalPos);
            _leftLegStumpCap = CreateGoreStumpCap("GoreStump_LLeg", 0, lLegAnchor, lLegLocalPos, new Vector3(0.95f, 0.95f, 0.95f));

            Transform rLegAnchor = ResolveLimbStumpAnchor(_rightLegBone, _rightThighBone, new Vector3(0.14f, 0.56f, 0f), out Vector3 rLegLocalPos);
            _rightLegStumpCap = CreateGoreStumpCap("GoreStump_RLeg", 1, rLegAnchor, rLegLocalPos, new Vector3(0.95f, 0.95f, 0.95f));

            _stumpsCreated = true;
        }

        private Transform ResolveHeadStumpAnchor(out Vector3 localPos)
        {
            if (_neckBone != null && _neckBone != _headBone)
            {
                localPos = _headBone != null
                    ? _neckBone.InverseTransformPoint(_headBone.position)
                    : new Vector3(0f, 0.05f, 0f);
                if (localPos.sqrMagnitude < 0.0001f)
                    localPos = new Vector3(0f, 0.05f, 0f);
                return _neckBone;
            }

            if (_headBone != null && _headBone.parent != null && _headBone.parent != _headBone)
            {
                localPos = _headBone.localPosition;
                return _headBone.parent;
            }

            localPos = new Vector3(0f, 1.44f, 0f);
            return transform;
        }

        private Transform ResolveLimbStumpAnchor(
            Transform collapsedBone,
            Transform preferredParentBone,
            Vector3 fallbackRootLocalPos,
            out Vector3 localPos)
        {
            if (preferredParentBone != null && preferredParentBone != collapsedBone)
            {
                localPos = collapsedBone != null
                    ? preferredParentBone.InverseTransformPoint(collapsedBone.position)
                    : new Vector3(0f, -0.35f, 0f);
                return preferredParentBone;
            }

            if (collapsedBone != null && collapsedBone.parent != null && collapsedBone.parent != collapsedBone)
            {
                localPos = collapsedBone.localPosition;
                return collapsedBone.parent;
            }

            localPos = fallbackRootLocalPos;
            return transform;
        }

        private GameObject CreateGoreStumpCap(
            string capName,
            int variantIndex,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale)
        {
            var cap = new GameObject(capName);
            cap.layer = GoreStumpLayer;

            cap.transform.SetParent(parent != null ? parent : transform, false);
            cap.transform.localPosition = localPos;
            cap.transform.localRotation = Quaternion.identity;
            cap.transform.localScale = localScale;

            MeshFilter mf = cap.AddComponent<MeshFilter>();
            if (CoopJaggedStumpPool.Instance != null)
            {
                mf.sharedMesh = CoopJaggedStumpPool.Instance.GetVariantMesh(variantIndex);
            }
            else
            {
                if (_ownedFallbackStumpMesh == null)
                    _ownedFallbackStumpMesh = CoopProductionMeshFactory.BuildSeveredHeadFragmentMesh();
                mf.sharedMesh = _ownedFallbackStumpMesh;
            }

            MeshRenderer mr = cap.AddComponent<MeshRenderer>();
            if (_stumpSharedMaterials != null)
                mr.sharedMaterials = _stumpSharedMaterials;
            else
                mr.sharedMaterial = _ownedStumpMaterial;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            cap.SetActive(false);
            return cap;
        }

        private void ResolveStumpMaterial()
        {
            if (_ownedStumpMaterial != null)
                return;

            Color crimsonFlesh = new Color(0.28f, 0.02f, 0.025f, 1f);
            Color boneColor = new Color(0.84f, 0.80f, 0.70f, 1f);

            if (_themeCatalog != null)
            {
                _ownedStumpMaterial = _themeCatalog.CreateRuntimeLitMaterial(crimsonFlesh, 0.82f);
                _ownedBoneMaterial = _themeCatalog.CreateRuntimeLitMaterial(boneColor, 0.40f);
                _stumpSharedMaterials = new[] { _ownedStumpMaterial, _ownedBoneMaterial };
                return;
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Lit")
                ?? (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.defaultShader : null)
                ?? Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Standard");

            _ownedStumpMaterial = new Material(shader);
            _ownedStumpMaterial.SetColor(BaseColorId, crimsonFlesh);
            if (_ownedStumpMaterial.HasProperty(SmoothnessId))
                _ownedStumpMaterial.SetFloat(SmoothnessId, 0.82f);

            _ownedBoneMaterial = new Material(shader);
            _ownedBoneMaterial.SetColor(BaseColorId, boneColor);
            if (_ownedBoneMaterial.HasProperty(SmoothnessId))
                _ownedBoneMaterial.SetFloat(SmoothnessId, 0.40f);

            _stumpSharedMaterials = new[] { _ownedStumpMaterial, _ownedBoneMaterial };
        }

        private void SpawnDetachedLimbChunks(byte severMask, Vector3 sharedPos, Vector3 hitDir, bool usePerLimbAnchor = false)
        {
            CoopSeveredLimbPool pool = ResolveSeveredLimbPool(allowCreate: true);
            if (pool == null)
                return;

            Color tint = _themeCatalog != null
                ? _themeCatalog.GetZombieColor(_archetype)
                : GetFallbackArchetypeColor(_archetype);

            TrySpawnSingleChunk(pool, severMask, DismemberFlags.Head, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnSingleChunk(pool, severMask, DismemberFlags.LArm, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnSingleChunk(pool, severMask, DismemberFlags.RArm, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnSingleChunk(pool, severMask, DismemberFlags.LLeg, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnSingleChunk(pool, severMask, DismemberFlags.RLeg, sharedPos, hitDir, tint, usePerLimbAnchor);
        }

        private void TrySpawnSingleChunk(
            CoopSeveredLimbPool pool,
            byte mask,
            byte flag,
            Vector3 sharedPos,
            Vector3 hitDir,
            Color tint,
            bool usePerLimbAnchor)
        {
            if ((mask & flag) == 0)
                return;

            Vector3 spawnPos = usePerLimbAnchor ? GetAnchorWorldPosition(flag) : sharedPos;
            Color resolvedTint = flag == DismemberFlags.Head
                ? new Color(0.32f, 0.08f, 0.07f, 1f)
                : tint;
            if (pool.TrySpawnSeveredLimb(
                flag,
                spawnPos,
                transform.rotation,
                hitDir,
                resolvedTint,
                BalanceCatalog.SeveredLimbLifetimeSeconds,
                out GameObject limbRoot))
            {
                if (limbRoot != null)
                {
                    LastDetachedLimbRoot = limbRoot;
                    DetachedLimbSpawnCount++;
                }
            }
        }

        private Vector3 GetAnchorWorldPosition(byte flag)
        {
            switch (flag)
            {
                case DismemberFlags.Head:
                    if (_headBone != null) return _headBone.position;
                    if (_headPrimitive != null) return _headPrimitive.position;
                    return transform.position + Vector3.up * 1.62f;
                case DismemberFlags.LArm:
                    if (_leftArmBone != null) return _leftArmBone.position;
                    if (_leftArmPrimitive != null) return _leftArmPrimitive.position;
                    return transform.position + transform.TransformVector(new Vector3(-0.32f, 1.18f, 0f));
                case DismemberFlags.RArm:
                    if (_rightArmBone != null) return _rightArmBone.position;
                    if (_rightArmPrimitive != null) return _rightArmPrimitive.position;
                    return transform.position + transform.TransformVector(new Vector3(0.32f, 1.18f, 0f));
                case DismemberFlags.LLeg:
                    if (_leftLegBone != null) return _leftLegBone.position;
                    if (_leftLegPrimitive != null) return _leftLegPrimitive.position;
                    return transform.position + transform.TransformVector(new Vector3(-0.14f, 0.45f, 0f));
                case DismemberFlags.RLeg:
                    if (_rightLegBone != null) return _rightLegBone.position;
                    if (_rightLegPrimitive != null) return _rightLegPrimitive.position;
                    return transform.position + transform.TransformVector(new Vector3(0.14f, 0.45f, 0f));
                default:
                    return transform.position + Vector3.up * 0.90f;
            }
        }

        private void RefreshVisualState()
        {
            byte masked = (byte)(DismemberMask & DismemberFlags.ValidMask);
            bool reducedGore = IsReducedGoreActive();
            bool showGore = masked != DismemberFlags.None && !reducedGore;

            if (!showGore)
            {
                RestoreAllLimbsAndHideStumps();
                return;
            }

            ApplyBoneScalesForMask(masked, collapse: true);
            ApplyPrimitiveVisibilityForMask(masked, hideSevered: true);
            UpdateStumpCapsForMask(masked, visible: true);
            _bonesCollapsedState = true;
        }

        private void RestoreAllLimbsAndHideStumps()
        {
            ApplyBoneScalesForMask(DismemberFlags.ValidMask, collapse: false);
            ApplyPrimitiveVisibilityForMask(DismemberFlags.ValidMask, hideSevered: false);
            SetAllStumpCapsActive(false);
            _bonesCollapsedState = false;
        }

        private void ApplyBoneScalesForMask(byte mask, bool collapse)
        {
            Vector3 targetScale = collapse ? Vector3.zero : Vector3.one;

            if ((mask & DismemberFlags.Head) != 0 && _headBone != null)
                _headBone.localScale = targetScale;
            if ((mask & DismemberFlags.LArm) != 0 && _leftArmBone != null)
                _leftArmBone.localScale = targetScale;
            if ((mask & DismemberFlags.RArm) != 0 && _rightArmBone != null)
                _rightArmBone.localScale = targetScale;
            if ((mask & DismemberFlags.LLeg) != 0 && _leftLegBone != null)
                _leftLegBone.localScale = targetScale;
            if ((mask & DismemberFlags.RLeg) != 0 && _rightLegBone != null)
                _rightLegBone.localScale = targetScale;

            ApplyPrimitiveScalesForMask(mask, collapse);
        }

        private void ApplyPrimitiveScalesForMask(byte mask, bool collapse)
        {
            if ((mask & DismemberFlags.Head) != 0 && _headPrimitive != null)
                _headPrimitive.localScale = collapse ? Vector3.zero : _headPrimitiveBaseScale;
            if ((mask & DismemberFlags.LArm) != 0 && _leftArmPrimitive != null)
                _leftArmPrimitive.localScale = collapse ? Vector3.zero : _leftArmPrimitiveBaseScale;
            if ((mask & DismemberFlags.RArm) != 0 && _rightArmPrimitive != null)
                _rightArmPrimitive.localScale = collapse ? Vector3.zero : _rightArmPrimitiveBaseScale;
            if ((mask & DismemberFlags.LLeg) != 0 && _leftLegPrimitive != null)
                _leftLegPrimitive.localScale = collapse ? Vector3.zero : _leftLegPrimitiveBaseScale;
            if ((mask & DismemberFlags.RLeg) != 0 && _rightLegPrimitive != null)
                _rightLegPrimitive.localScale = collapse ? Vector3.zero : _rightLegPrimitiveBaseScale;
        }

        private void ApplyPrimitiveVisibilityForMask(byte mask, bool hideSevered)
        {
            if ((mask & DismemberFlags.Head) != 0)
                SetRenderersEnabled(_headPrimitiveRenderers, !hideSevered);
            if ((mask & DismemberFlags.LArm) != 0)
                SetRenderersEnabled(_leftArmPrimitiveRenderers, !hideSevered);
            if ((mask & DismemberFlags.RArm) != 0)
                SetRenderersEnabled(_rightArmPrimitiveRenderers, !hideSevered);
            if ((mask & DismemberFlags.LLeg) != 0)
                SetRenderersEnabled(_leftLegPrimitiveRenderers, !hideSevered);
            if ((mask & DismemberFlags.RLeg) != 0)
                SetRenderersEnabled(_rightLegPrimitiveRenderers, !hideSevered);
        }

        private static void SetRenderersEnabled(Renderer[] renderers, bool enabled)
        {
            if (renderers == null)
                return;

            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                    renderers[i].enabled = enabled;
            }
        }

        private void UpdateStumpCapsForMask(byte mask, bool visible)
        {
            bool hasOrg = _organicController != null;
            if (_headStumpCap != null)
            {
                bool organicHandlesHead = hasOrg && _organicController.GetAttachedStumpHandle(LimbZone.Head) >= 0;
                bool show = visible && (mask & DismemberFlags.Head) != 0 && !organicHandlesHead;
                if (_headStumpCap.activeSelf != show)
                    _headStumpCap.SetActive(show);
            }
            if (_leftArmStumpCap != null)
            {
                bool organicHandlesLArm = hasOrg &&
                    (_organicController.GetAttachedStumpHandle(LimbZone.LeftUpperArm) >= 0 ||
                     _organicController.GetAttachedStumpHandle(LimbZone.LeftForearm) >= 0);
                bool show = visible && (mask & DismemberFlags.LArm) != 0 && !organicHandlesLArm;
                if (_leftArmStumpCap.activeSelf != show)
                    _leftArmStumpCap.SetActive(show);
            }
            if (_rightArmStumpCap != null)
            {
                bool organicHandlesRArm = hasOrg &&
                    (_organicController.GetAttachedStumpHandle(LimbZone.RightUpperArm) >= 0 ||
                     _organicController.GetAttachedStumpHandle(LimbZone.RightForearm) >= 0);
                bool show = visible && (mask & DismemberFlags.RArm) != 0 && !organicHandlesRArm;
                if (_rightArmStumpCap.activeSelf != show)
                    _rightArmStumpCap.SetActive(show);
            }
            if (_leftLegStumpCap != null)
            {
                bool organicHandlesLLeg = hasOrg && _organicController.GetAttachedStumpHandle(LimbZone.LeftLeg) >= 0;
                bool show = visible && (mask & DismemberFlags.LLeg) != 0 && !organicHandlesLLeg;
                if (_leftLegStumpCap.activeSelf != show)
                    _leftLegStumpCap.SetActive(show);
            }
            if (_rightLegStumpCap != null)
            {
                bool organicHandlesRLeg = hasOrg && _organicController.GetAttachedStumpHandle(LimbZone.RightLeg) >= 0;
                bool show = visible && (mask & DismemberFlags.RLeg) != 0 && !organicHandlesRLeg;
                if (_rightLegStumpCap.activeSelf != show)
                    _rightLegStumpCap.SetActive(show);
            }
        }

        private void SetAllStumpCapsActive(bool active)
        {
            if (_headStumpCap != null) _headStumpCap.SetActive(active);
            if (_leftArmStumpCap != null) _leftArmStumpCap.SetActive(active);
            if (_rightArmStumpCap != null) _rightArmStumpCap.SetActive(active);
            if (_leftLegStumpCap != null) _leftLegStumpCap.SetActive(active);
            if (_rightLegStumpCap != null) _rightLegStumpCap.SetActive(active);
        }

        private static bool CheckLimbCollapsedIfPresent(
            byte mask,
            byte flag,
            Transform bone,
            Transform primitive,
            ref bool hasAnyTransform)
        {
            if ((mask & flag) == 0)
                return true;

            if (bone != null)
            {
                hasAnyTransform = true;
                if (bone.localScale.sqrMagnitude > 0.0001f)
                    return false;
            }

            if (primitive != null)
            {
                hasAnyTransform = true;
                if (primitive.localScale.sqrMagnitude > 0.0001f)
                    return false;
            }

            return true;
        }

        private CoopSeveredLimbPool ResolveSeveredLimbPool(bool allowCreate)
        {
            if (_match != null && _match.SeveredLimbPool != null)
            {
                _severedLimbPool = _match.SeveredLimbPool;
                return _severedLimbPool;
            }

            if (CoopSeveredLimbPool.Instance != null)
            {
                _severedLimbPool = CoopSeveredLimbPool.Instance;
                return _severedLimbPool;
            }

            if (_severedLimbPool != null)
                return _severedLimbPool;

            _severedLimbPool = FindAnyObjectByType<CoopSeveredLimbPool>();
            if (_severedLimbPool == null && allowCreate && Application.isPlaying)
            {
                var poolGo = new GameObject("CoopSeveredLimbPool_Auto");
                _severedLimbPool = poolGo.AddComponent<CoopSeveredLimbPool>();
                _severedLimbPool.Initialize(_themeCatalog);
            }

            return _severedLimbPool;
        }

        private void ResolveVfxPool(bool allowSceneLookup)
        {
            if (_vfxPool != null)
                return;

            if (_match != null && _match.GetComponentInChildren<CoopVfxPoolManager>() != null)
                _vfxPool = _match.GetComponentInChildren<CoopVfxPoolManager>();

            if (_vfxPool == null && allowSceneLookup)
                _vfxPool = FindAnyObjectByType<CoopVfxPoolManager>();
        }

        private bool IsReducedGoreActive()
        {
            return CoopGoreSettings.ReducedGoreEnabled;
        }

        private void SubscribeGoreEvents()
        {
            if (_isSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged += OnCoopReducedGoreChanged;
            ZombieGorePreference.Changed += OnLegacyGraphicGoreChanged;
            _isSubscribed = true;
        }

        private void UnsubscribeGoreEvents()
        {
            if (!_isSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged -= OnCoopReducedGoreChanged;
            ZombieGorePreference.Changed -= OnLegacyGraphicGoreChanged;
            _isSubscribed = false;
        }

        private void OnCoopReducedGoreChanged(bool reducedGore)
        {
            RefreshVisualState();
        }

        private void OnLegacyGraphicGoreChanged(bool graphicGoreEnabled)
        {
            bool expectedReduced = !graphicGoreEnabled;
            if (CoopGoreSettings.ReducedGoreEnabled != expectedReduced)
                CoopGoreSettings.SetReducedGore(expectedReduced, persist: false);

            RefreshVisualState();
        }

        private static Color GetFallbackArchetypeColor(ZombieArchetype archetype)
        {
            switch (archetype)
            {
                case ZombieArchetype.Runner: return new Color(0.52f, 0.24f, 0.22f, 1f);
                case ZombieArchetype.Howler: return new Color(0.68f, 0.52f, 0.18f, 1f);
                case ZombieArchetype.ArmoredRiot: return new Color(0.24f, 0.30f, 0.38f, 1f);
                case ZombieArchetype.Stalker: return new Color(0.18f, 0.20f, 0.24f, 1f);
                case ZombieArchetype.SignalHusk: return new Color(0.58f, 0.14f, 0.32f, 1f);
                default: return new Color(0.32f, 0.42f, 0.34f, 1f);
            }
        }
    }
}
