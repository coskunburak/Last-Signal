using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S025 Remote Client Zombie Puppet (<=40 active).
    /// Driven purely by 12-byte snapshots and reliable LimbSever packets with zero NavMeshAgents
    /// or host AI scripts on non-server clients, smooth 100ms interpolation, 9-state animator sync,
    /// 6-archetype visual variants, and instant DismemberMask / Head-Pop / Crawler / ReducedGore sync.
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopRemoteZombiePuppet : MonoBehaviour
    {
        private const int DefaultWorldLayer = 0;
        private const int GoreStumpLayer = 2; // Ignore Raycast
        private const float HitReactDurationSeconds = 0.42f;

        // Static pre-hashed Animator state & parameter IDs (zero steady-state GC)
        private static readonly int IdleHash = Animator.StringToHash("Idle");
        private static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
        private static readonly int RunHash = Animator.StringToHash("Run");
        private static readonly int CrawlHash = Animator.StringToHash("Crawl");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int KickAttackHash = Animator.StringToHash("KickAttack");
        private static readonly int AttackAlternateHash = Animator.StringToHash("AttackAlternate");
        private static readonly int TearBarricadeHash = Animator.StringToHash("TearBarricade");
        private static readonly int TurnHash = Animator.StringToHash("Turn");
        private static readonly int HitReactHash = Animator.StringToHash("HitReact");
        private static readonly int DeathHash = Animator.StringToHash("Death");
        private static readonly int FlyingBackDeathHash = Animator.StringToHash("FlyingBackDeath");
        private static readonly int EmptyOverlayHash = Animator.StringToHash("Empty");
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        private static readonly int HitReactSpeedHash = Animator.StringToHash("HitReactSpeed");

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private static readonly Color DefaultEyeRedColor = new Color(0.95f, 0.14f, 0.10f, 1f);
        private static readonly Color StalkerCyanEyeColor = new Color(0.15f, 0.92f, 1.00f, 1f);
        private static readonly Color RunnerAmberEyeColor = new Color(1.00f, 0.48f, 0.12f, 1f);
        private static readonly Color HowlerThroatIdleColor = new Color(0.85f, 0.45f, 0.10f, 1f);
        private static readonly Color HowlerThroatTelegraphColor = new Color(1.65f, 0.68f, 0.12f, 1f);
        private static readonly Color ArmorSlateColor = new Color(0.16f, 0.21f, 0.27f, 1f);
        private static readonly Color BossNoduleColor = new Color(0.85f, 0.18f, 0.45f, 1f);
        private static readonly Color BossNoduleEmission = new Color(1.45f, 0.22f, 0.60f, 1f);
        private static readonly Color GoreStumpCrimsonColor = new Color(0.46f, 0.05f, 0.07f, 1f);

        private static readonly string[] LegacyHostAiTypeNames =
        {
            "ZombieController",
            "ZombieNavigation",
            "ZombieHealth",
            "ZombieDismemberment",
            "ZombieAnimationPresenter",
            "ZombieAudio",
            "ZombieSpawner",
            "ZombieRagdoll"
        };

        // Process-wide shared materials (never destroyed per instance; SRP Batcher friendly)
        private static Shader _cachedUrpLitShader;
        private static Material _sharedBodyMat;
        private static Material _sharedEyeMat;
        private static Material _sharedSignifierMat;
        private static Material _sharedStumpMat;

        // Reusable strip scratch list (main thread only)
        private static readonly List<Component> _stripComponentScratch = new List<Component>(24);

        private readonly CoopRemoteZombieInterpolationBuffer _interpolationBuffer =
            new CoopRemoteZombieInterpolationBuffer(
                CoopRemoteZombieInterpolationConstants.DefaultBufferCapacity,
                CoopRemoteZombieInterpolationConstants.DefaultInterpolationDelaySeconds);

        private readonly GameObject[] _cachedArchetypePrefabRoots = new GameObject[6];
        private readonly Animator[] _cachedArchetypeAnimators = new Animator[6];
        private readonly bool[] _cachedHasTearState = new bool[6];
        private readonly bool[] _cachedHasAltAttackState = new bool[6];
        private readonly bool[] _cachedHasFlyingDeathState = new bool[6];
        private readonly bool[] _cachedHasKickState = new bool[6];
        private readonly bool[] _cachedHasTurnState = new bool[6];
        private readonly bool[] _cachedHasMoveSpeedParam = new bool[6];
        private readonly Transform[] _cachedBoneHead = new Transform[6];
        private readonly Transform[] _cachedBoneLArm = new Transform[6];
        private readonly Transform[] _cachedBoneRArm = new Transform[6];
        private readonly Transform[] _cachedBoneLLeg = new Transform[6];
        private readonly Transform[] _cachedBoneRLeg = new Transform[6];

        private MaterialPropertyBlock _bodyMpb;
        private MaterialPropertyBlock _eyeMpb;
        private MaterialPropertyBlock _signifierMpb;

        private CoopPolygonThemeCatalog _themeCatalog;
        private CoopVfxPoolManager _vfxPoolManager;
        private CoopSeveredLimbPool _severedLimbPool;

        // Procedural fallback articulated rig
        private Transform _visualRoot;
        private Transform _torsoTransform;
        private Transform _headTransform;
        private Transform _leftArmPivot;
        private Transform _rightArmPivot;
        private Transform _leftLegPivot;
        private Transform _rightLegPivot;
        private Transform _leftArmMesh;
        private Transform _rightArmMesh;
        private Transform _leftLegMesh;
        private Transform _rightLegMesh;
        private Renderer _torsoRenderer;
        private Renderer _headRenderer;
        private Renderer _leftArmRenderer;
        private Renderer _rightArmRenderer;
        private Renderer _leftLegRenderer;
        private Renderer _rightLegRenderer;
        private Renderer _leftEyeRenderer;
        private Renderer _rightEyeRenderer;

        // Pre-created archetype signifiers
        private GameObject _howlerThroatGlow;
        private Renderer _howlerThroatRenderer;
        private GameObject _armorVestPlate;
        private Renderer _armorVestRenderer;
        private GameObject _signalHuskNodulesRoot;
        private Renderer _leftBossNoduleRenderer;
        private Renderer _rightBossNoduleRenderer;

        // Pre-created gore stump caps
        private Transform _goreStumpsRoot;
        private GameObject _headStumpCap;
        private GameObject _leftArmStumpCap;
        private GameObject _rightArmStumpCap;
        private GameObject _leftLegStumpCap;
        private GameObject _rightLegStumpCap;

        // Prefab variant state
        private int _activePrefabArchetypeIndex = -1;
        private Animator _activePrefabAnimator;

        // Runtime state tracking
        private bool _isPoolInitialized;
        private bool _isGoreSubscribed;
        private bool _hasExplicitReducedGoreOverride;
        private bool _explicitReducedGoreOverride;
        private bool _hasLastInterpolateTime;
        private double _lastInterpolateTime;
        private float _proceduralPhase;
        private float _hitReactTimer;
        private int _lastLayer0Hash;
        private ZombieAnimState _lastDrivenAnimState = ZombieAnimState.Idle;
        private bool _hasLastDrivenAnimState;
        private bool _useAltRemoteAttack;
        private double _deadSinceRenderTime = -1.0;
        private AudioSource _telegraphAudioSource;
        private uint _telegraphPitchSeed = 5471u;

        public int PoolSlotIndex { get; private set; } = -1;
        public int EntityId { get; private set; }
        public bool IsActivated { get; private set; }
        public ZombieArchetype Archetype { get; private set; } = ZombieArchetype.Shambler;
        public ZombieAnimState CurrentAnimState { get; private set; } = ZombieAnimState.Idle;
        public byte DismemberMask { get; private set; }
        public bool IsCrawler { get; private set; }
        public bool IsHeadPopped { get; private set; }
        public bool IsDead { get; private set; }
        public float HealthRatio01 { get; private set; } = 1f;
        public float CurrentAppliedYawDeg { get; private set; }
        public int CurrentAppliedAnimatorHash { get; private set; }
        public bool HasInterpolatedState { get; private set; }
        public InterpolatedRemoteZombieState CurrentState { get; private set; }
        public ZombieSnapshotEntry CurrentEntry { get; private set; }
        public CoopRemoteZombieInterpolationBuffer InterpolationBuffer => _interpolationBuffer;
        public double InterpolationDelaySeconds
        {
            get => _interpolationBuffer.InterpolationDelaySeconds;
            set => _interpolationBuffer.InterpolationDelaySeconds = value;
        }

        public long TotalSnapshotsPushed { get; private set; }
        public long TotalInterpolations { get; private set; }
        public int AnimTransitionCount { get; private set; }
        public int HeadPopTriggerCount { get; private set; }
        public int LimbSeverTriggerCount { get; private set; }
        public int CrawlerTransitionCount { get; private set; }
        public int DetachedLimbSpawnCount { get; private set; }
        public int StrippedHostComponentCount { get; private set; }
        public float CurrentVisualScale { get; private set; } = 1f;
        public Color CurrentEyeColor { get; private set; } = DefaultEyeRedColor;
        public double DeadElapsedSeconds(double currentRenderTime) =>
            IsDead && _deadSinceRenderTime >= 0.0 ? Math.Max(0.0, currentRenderTime - _deadSinceRenderTime) : 0.0;

        public bool IsHowlerThroatActive => _howlerThroatGlow != null && _howlerThroatGlow.activeSelf;
        public bool IsArmorVestVisible => _armorVestPlate != null && _armorVestPlate.activeSelf;
        public bool AreBossNodulesVisible => _signalHuskNodulesRoot != null && _signalHuskNodulesRoot.activeSelf;
        public bool AreGoreStumpsVisible =>
            (_headStumpCap != null && _headStumpCap.activeSelf)
            || (_leftArmStumpCap != null && _leftArmStumpCap.activeSelf)
            || (_rightArmStumpCap != null && _rightArmStumpCap.activeSelf)
            || (_leftLegStumpCap != null && _leftLegStumpCap.activeSelf)
            || (_rightLegStumpCap != null && _rightLegStumpCap.activeSelf);

        public bool AreSeveredLimbsHidden
        {
            get
            {
                if (DismemberMask == DismemberFlags.None)
                    return false;

                if (_activePrefabArchetypeIndex >= 0)
                {
                    int idx = _activePrefabArchetypeIndex;
                    return CheckMaskHiddenOnTransforms(
                        DismemberMask,
                        _cachedBoneHead[idx],
                        _cachedBoneLArm[idx],
                        _cachedBoneRArm[idx],
                        _cachedBoneLLeg[idx],
                        _cachedBoneRLeg[idx]);
                }

                if ((DismemberMask & DismemberFlags.Head) != 0 && _headRenderer != null && _headRenderer.enabled)
                    return false;
                if ((DismemberMask & DismemberFlags.LArm) != 0 && _leftArmRenderer != null && _leftArmRenderer.enabled)
                    return false;
                if ((DismemberMask & DismemberFlags.RArm) != 0 && _rightArmRenderer != null && _rightArmRenderer.enabled)
                    return false;
                if ((DismemberMask & DismemberFlags.LLeg) != 0 && _leftLegRenderer != null && _leftLegRenderer.enabled)
                    return false;
                if ((DismemberMask & DismemberFlags.RLeg) != 0 && _rightLegRenderer != null && _rightLegRenderer.enabled)
                    return false;

                return true;
            }
        }

        public bool HasZeroHostAiComponents =>
            GetComponentInChildren<NavMeshAgent>(true) == null
            && GetComponentInChildren<NavMeshObstacle>(true) == null
            && GetComponentInChildren<CoopZombieAgent>(true) == null
            && GetComponentInChildren<CoopArchetypeBehaviors>(true) == null
            && GetComponentInChildren<CoopSignalHuskBossController>(true) == null
            && GetComponentInChildren<Collider>(true) == null;

        private void Awake()
        {
            EnsurePropertyBlocks();
            StrippedHostComponentCount += StripHostAiComponents(gameObject);
        }

        private void OnDisable()
        {
            UnsubscribeGoreSettings();
        }

        private void OnDestroy()
        {
            UnsubscribeGoreSettings();
        }

        private void LateUpdate()
        {
            if (!IsActivated || _activePrefabArchetypeIndex < 0)
                return;

            byte masked = (byte)(DismemberMask & DismemberFlags.ValidMask);
            if (masked == DismemberFlags.None)
                return;

            bool reducedGore = ResolveEffectiveReducedGore();
            ApplyPrefabBoneCollapse(_activePrefabArchetypeIndex, masked, collapse: !reducedGore);
        }

        public void InitializeForPool(
            int poolSlotIndex,
            CoopPolygonThemeCatalog themeCatalog = null,
            CoopVfxPoolManager vfxPoolManager = null,
            CoopSeveredLimbPool severedLimbPool = null)
        {
            EnsurePropertyBlocks();
            PoolSlotIndex = poolSlotIndex;
            _themeCatalog = themeCatalog;
            _vfxPoolManager = vfxPoolManager;
            _severedLimbPool = severedLimbPool;

            if (!_isPoolInitialized)
            {
                StrippedHostComponentCount += StripHostAiComponents(gameObject);
                EnsureSharedMaterials(_themeCatalog);
                BuildProceduralArticulatedRig();
                BuildGoreStumpCaps();
                _isPoolInitialized = true;
            }

            ResetForPool();
        }

        public void ActivateForEntity(int entityId, ZombieArchetype archetype)
        {
            if (!_isPoolInitialized)
                InitializeForPool(PoolSlotIndex, _themeCatalog, _vfxPoolManager, _severedLimbPool);

            EntityId = entityId & 0xFFFF;
            Archetype = ZombieSnapshotEntry.SanitizeArchetype(archetype);
            IsActivated = true;
            CurrentAnimState = ZombieAnimState.Idle;
            DismemberMask = DismemberFlags.None;
            IsCrawler = false;
            IsHeadPopped = false;
            IsDead = false;
            HealthRatio01 = 1f;
            HasInterpolatedState = false;
            CurrentState = default;
            CurrentEntry = default;
            _interpolationBuffer.Clear();
            TotalSnapshotsPushed = 0L;
            TotalInterpolations = 0L;
            AnimTransitionCount = 0;
            HeadPopTriggerCount = 0;
            LimbSeverTriggerCount = 0;
            CrawlerTransitionCount = 0;
            DetachedLimbSpawnCount = 0;
            _hasExplicitReducedGoreOverride = false;
            _hasLastInterpolateTime = false;
            _lastInterpolateTime = 0.0;
            _proceduralPhase = (EntityId & 31) * 0.19f;
            _hitReactTimer = 0f;
            _lastLayer0Hash = 0;
            _hasLastDrivenAnimState = false;
            _useAltRemoteAttack = false;
            _deadSinceRenderTime = -1.0;
            if (_telegraphAudioSource != null && _telegraphAudioSource.isPlaying)
                _telegraphAudioSource.Stop();

            SubscribeGoreSettings();
            if (!gameObject.activeSelf)
                gameObject.SetActive(true);

            ApplyArchetypeVisualVariant(Archetype);
            RefreshDismemberVisuals(ResolveEffectiveReducedGore());
            ApplyPoseAndAnimation(ZombieAnimState.Idle, IsCrawler, 0f, forceImmediate: true);
        }

        public void PushSnapshot(uint tick, in ZombieSnapshotEntry entry)
        {
            using (CoopProfilerMarkers.RemoteZombiePushSnapshot.Auto())
            {
                if (!IsActivated)
                    ActivateForEntity(entry.EntityId, entry.Archetype);

                if (_interpolationBuffer.PushSnapshot(tick, in entry))
                {
                    TotalSnapshotsPushed++;
                    CurrentEntry = entry;
                }
            }
        }

        public void Interpolate(double renderTime, bool reducedGore)
        {
            using (CoopProfilerMarkers.RemoteZombieInterpolate.Auto())
            {
                if (!IsActivated)
                    return;

                _hasExplicitReducedGoreOverride = true;
                _explicitReducedGoreOverride = reducedGore;

                float dt = ResolveDeltaTime(renderTime);
                UpdateHitReactTimer(dt);

                if (!_interpolationBuffer.Sample(renderTime, out InterpolatedRemoteZombieState state))
                    return;

                HasInterpolatedState = true;
                CurrentState = state;
                TotalInterpolations++;

                transform.position = new Vector3(state.Position.X, state.Position.Y, state.Position.Z);
                transform.rotation = Quaternion.Euler(0f, state.YawDeg, 0f);
                CurrentAppliedYawDeg = state.YawDeg;

                if (state.Archetype != Archetype)
                {
                    Archetype = state.Archetype;
                    ApplyArchetypeVisualVariant(Archetype);
                }

                ApplySnapshotStateCore(
                    state.Archetype,
                    state.AnimState,
                    state.DismemberMask,
                    state.HealthRatioByte,
                    reducedGore,
                    dt,
                    renderTime,
                    hitPoint: Vector3.zero,
                    hitDir: -transform.forward,
                    usePerLimbAnchor: true);
            }
        }

        /// <summary>
        /// Authoritative S025 Contract:
        /// Drives a remote client zombie puppet directly from a 12-byte ZombieSnapshotEntry.
        /// </summary>
        public void ApplySnapshot(in ZombieSnapshotEntry entry, bool reducedGore)
        {
            using (CoopProfilerMarkers.RemoteZombieDismemberSync.Auto())
            {
                if (!_isPoolInitialized)
                    InitializeForPool(PoolSlotIndex, _themeCatalog, _vfxPoolManager, _severedLimbPool);

                int normalizedId = entry.EntityId & 0xFFFF;
                if (!IsActivated || EntityId != normalizedId)
                    ActivateForEntity(normalizedId, entry.Archetype);

                _hasExplicitReducedGoreOverride = true;
                _explicitReducedGoreOverride = reducedGore;
                CurrentEntry = entry;

                transform.position = new Vector3(entry.PosX, entry.PosY, entry.PosZ);
                transform.rotation = Quaternion.Euler(0f, entry.YawDeg, 0f);
                CurrentAppliedYawDeg = entry.YawDeg;

                if (entry.Archetype != Archetype)
                {
                    Archetype = entry.Archetype;
                    ApplyArchetypeVisualVariant(Archetype);
                }

                ApplySnapshotStateCore(
                    entry.Archetype,
                    entry.AnimState,
                    entry.DismemberMask,
                    entry.HealthRatioByte,
                    reducedGore,
                    dt: CoopSnapshotCodec.FixedTickStepSeconds,
                    renderTime: Time.timeAsDouble,
                    hitPoint: Vector3.zero,
                    hitDir: -transform.forward,
                    usePerLimbAnchor: true);
            }
        }

        public void ApplyLimbSeverPacket(in LimbSeverPacket sever, bool reducedGore)
        {
            using (CoopProfilerMarkers.RemoteZombieDismemberSync.Auto())
            {
                if (!IsActivated)
                    return;

                _hasExplicitReducedGoreOverride = true;
                _explicitReducedGoreOverride = reducedGore;

                byte healthByte = IsDead ? (byte)0 : (byte)Mathf.Clamp(Mathf.RoundToInt(HealthRatio01 * 255f), 1, 255);
                ZombieAnimState targetAnim = (!IsDead && sever.ConvertedToCrawler && Archetype != ZombieArchetype.SignalHusk)
                    ? ZombieAnimState.Crawl
                    : CurrentAnimState;

                var hitPos = new Vector3(sever.HitPoint.X, sever.HitPoint.Y, sever.HitPoint.Z);
                var hitDir = new Vector3(sever.HitDirection.X, sever.HitDirection.Y, sever.HitDirection.Z);
                bool useAnchor = hitPos.sqrMagnitude < 0.0001f;
                Vector3 resolvedDir = hitDir.sqrMagnitude > 0.0001f ? hitDir.normalized : -transform.forward;

                ApplySnapshotStateCore(
                    Archetype,
                    targetAnim,
                    sever.NewDismemberMask,
                    healthByte,
                    reducedGore,
                    dt: 0f,
                    renderTime: Time.timeAsDouble,
                    hitPoint: hitPos,
                    hitDir: resolvedDir,
                    usePerLimbAnchor: useAnchor);
            }
        }

        public void ResetForPool()
        {
            UnsubscribeGoreSettings();
            _interpolationBuffer.Clear();

            EntityId = 0;
            IsActivated = false;
            Archetype = ZombieArchetype.Shambler;
            CurrentAnimState = ZombieAnimState.Idle;
            DismemberMask = DismemberFlags.None;
            IsCrawler = false;
            IsHeadPopped = false;
            IsDead = false;
            HealthRatio01 = 1f;
            CurrentAppliedYawDeg = 0f;
            CurrentAppliedAnimatorHash = 0;
            HasInterpolatedState = false;
            CurrentState = default;
            CurrentEntry = default;
            TotalSnapshotsPushed = 0L;
            TotalInterpolations = 0L;
            AnimTransitionCount = 0;
            HeadPopTriggerCount = 0;
            LimbSeverTriggerCount = 0;
            CrawlerTransitionCount = 0;
            DetachedLimbSpawnCount = 0;
            _hasExplicitReducedGoreOverride = false;
            _hasLastInterpolateTime = false;
            _lastInterpolateTime = 0.0;
            _proceduralPhase = 0f;
            _hitReactTimer = 0f;
            _lastLayer0Hash = 0;
            _hasLastDrivenAnimState = false;
            _useAltRemoteAttack = false;
            _deadSinceRenderTime = -1.0;
            if (_telegraphAudioSource != null && _telegraphAudioSource.isPlaying)
                _telegraphAudioSource.Stop();

            DeactivateAllArchetypePrefabs();
            RestoreAllLimbsAndHideStumps();

            if (_visualRoot != null)
            {
                _visualRoot.localPosition = Vector3.zero;
                _visualRoot.localRotation = Quaternion.identity;
                _visualRoot.localScale = Vector3.one;
            }

            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        /// <summary>
        /// WP-01: Strips NavMeshAgent, NavMeshObstacle, CoopZombieAgent, CoopArchetypeBehaviors,
        /// CoopSignalHuskBossController, legacy AI scripts, Rigidbodies, AudioListeners, and Colliders
        /// in dependency-safe passes so non-server client puppets execute zero AI or NavMesh logic.
        /// </summary>
        public static int StripHostAiComponents(GameObject root, bool destroyImmediateInEditMode = true)
        {
            if (root == null)
                return 0;

            int strippedCount = 0;
            // 4 dependency-ordered passes so [RequireComponent] dependents are removed before their dependencies:
            // Pass 0: leaf scripts (CoopZombieAgent, Hitboxes, Audio/VFX presenters, bridges, AudioListener)
            // Pass 1: mid-tier AI scripts (ZombieDismemberment, ZombieNavigation, ZombiePerception, etc.)
            // Pass 2: base AI scripts (ZombieHealth, ZombieController, ZombieNoiseListener)
            // Pass 3: engine components (NavMeshAgent, NavMeshObstacle, Collider, Rigidbody)
            for (int pass = 0; pass < 4; pass++)
            {
                _stripComponentScratch.Clear();
                root.GetComponentsInChildren(true, _stripComponentScratch);

                for (int i = 0; i < _stripComponentScratch.Count; i++)
                {
                    Component c = _stripComponentScratch[i];
                    if (c == null || c is Transform || c is CoopRemoteZombiePuppet)
                        continue;

                    int targetPass = ResolveStripPass(c);
                    if (targetPass != pass)
                        continue;

                    if (c is Behaviour behaviour)
                        behaviour.enabled = false;
                    else if (c is Collider col)
                        col.enabled = false;
                    else if (c is NavMeshObstacle obstacle)
                        obstacle.enabled = false;

                    // Cyclic [RequireComponent] pair (ZombieController <-> ZombieNoiseListener) on the same GO
                    // cannot be destroyed one-by-one without Unity logging an error; leave disabled if paired.
                    string typeName = c.GetType().Name;
                    if (pass == 2 && IsCyclicZombieControllerPair(c.gameObject, typeName))
                    {
                        strippedCount++;
                        continue;
                    }

                    // Guard NavMeshAgent if ZombieNavigation remained on the same GameObject
                    if (c is NavMeshAgent && HasComponentNamed(c.gameObject, "ZombieNavigation"))
                        continue;

                    if (destroyImmediateInEditMode || Application.isPlaying)
                        DestroyImmediate(c);
                    else
                        Destroy(c);

                    strippedCount++;
                }
            }

            _stripComponentScratch.Clear();
            return strippedCount;
        }

        private static int ResolveStripPass(Component c)
        {
            if (c is CoopZombieAgent ||
                c is CoopArchetypeBehaviors ||
                c is CoopSignalHuskBossController ||
                c is CoopZombieHitbox ||
                c is ICoopZombieDriver ||
                c is ICoopZombieDriverBinder ||
                c is ICoopDismembermentBridge ||
                c is ICoopAuditoryMemoryBridge ||
                c is AudioListener)
            {
                return 0;
            }

            if (c is NavMeshAgent || c is NavMeshObstacle || c is Collider || c is Rigidbody)
                return 3;

            string typeName = c.GetType().Name;
            switch (typeName)
            {
                case "ZombieBloodVfxPresenter":
                case "ZombieAudioPresenter":
                case "ZombieHitRegion":
                    return 0;
                case "ZombieDismemberment":
                case "ZombieNavigation":
                case "ZombiePerception":
                case "ZombieAnimationPresenter":
                case "ZombieAudio":
                case "ZombieSpawner":
                case "ZombieRagdoll":
                    return 1;
                case "ZombieHealth":
                case "ZombieController":
                case "ZombieNoiseListener":
                    return 2;
                default:
                    return -1;
            }
        }

        private static bool IsCyclicZombieControllerPair(GameObject go, string typeName)
        {
            if (go == null)
                return false;

            if (string.Equals(typeName, "ZombieController", StringComparison.Ordinal))
                return HasComponentNamed(go, "ZombieNoiseListener");
            if (string.Equals(typeName, "ZombieNoiseListener", StringComparison.Ordinal))
                return HasComponentNamed(go, "ZombieController");
            return false;
        }

        private static bool HasComponentNamed(GameObject go, string typeName)
        {
            if (go == null)
                return false;

            Component[] comps = go.GetComponents<Component>();
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] != null && string.Equals(comps[i].GetType().Name, typeName, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private void ApplySnapshotStateCore(
            ZombieArchetype archetype,
            ZombieAnimState incomingAnimState,
            byte incomingMask,
            byte healthRatioByte,
            bool reducedGore,
            float dt,
            double renderTime,
            Vector3 hitPoint,
            Vector3 hitDir,
            bool usePerLimbAnchor)
        {
            ZombieDismemberTransition transition = ZombieDismemberTransition.Evaluate(
                archetype,
                DismemberMask,
                IsCrawler,
                incomingMask,
                incomingAnimState,
                healthRatioByte);

            DismemberMask = transition.ResultingMask;
            IsCrawler = transition.IsCrawler;
            IsHeadPopped = transition.IsHeadPopped;
            IsDead = transition.IsDead;
            HealthRatio01 = healthRatioByte / 255f;

            if (IsDead)
            {
                if (_deadSinceRenderTime < 0.0)
                    _deadSinceRenderTime = renderTime;
            }
            else
            {
                _deadSinceRenderTime = -1.0;
            }

            if (transition.NewlySeveredFlags != DismemberFlags.None)
            {
                if (transition.HeadPoppedNow)
                    HeadPopTriggerCount++;
                LimbSeverTriggerCount += DismemberFlags.CountSeveredLimbs(transition.NewlySeveredFlags);

                if (!reducedGore)
                    SpawnDetachedLimbChunks(transition.NewlySeveredFlags, hitPoint, hitDir, usePerLimbAnchor);
            }

            if (transition.ConvertedToCrawlerNow)
                CrawlerTransitionCount++;

            RefreshDismemberVisuals(reducedGore);

            ZombieAnimState effectiveAnim = IsDead
                ? ZombieAnimState.Dead
                : (IsCrawler && (incomingAnimState == ZombieAnimState.Walk || incomingAnimState == ZombieAnimState.Run || incomingAnimState == ZombieAnimState.Idle)
                    ? ZombieAnimState.Crawl
                    : incomingAnimState);

            if (effectiveAnim == ZombieAnimState.Stagger &&
                (!_hasLastDrivenAnimState || _lastDrivenAnimState != ZombieAnimState.Stagger))
            {
                _hitReactTimer = HitReactDurationSeconds;
            }

            UpdateHowlerTelegraphGlow(archetype, !IsDead && effectiveAnim == ZombieAnimState.SpecialTelegraph, renderTime);
            ApplyPoseAndAnimation(effectiveAnim, IsCrawler, dt, forceImmediate: false);
        }

        private void ApplyPoseAndAnimation(ZombieAnimState animState, bool isCrawler, float dt, bool forceImmediate)
        {
            bool changed = !_hasLastDrivenAnimState || _lastDrivenAnimState != animState;
            if (changed && !forceImmediate)
            {
                AnimTransitionCount++;
                if ((animState == ZombieAnimState.Attack || animState == ZombieAnimState.KickAttack) && !IsDead)
                    PlayRemoteTelegraphSnarl();
            }

            _hasLastDrivenAnimState = true;
            _lastDrivenAnimState = animState;
            CurrentAnimState = animState;

            if (_activePrefabArchetypeIndex >= 0 && _activePrefabAnimator != null)
            {
                DrivePrefabAnimator(_activePrefabArchetypeIndex, _activePrefabAnimator, animState, isCrawler, forceImmediate);
                return;
            }

            DriveProceduralRigAnimation(animState, isCrawler, dt);
        }

        private void DrivePrefabAnimator(int archIdx, Animator anim, ZombieAnimState animState, bool isCrawler, bool forceImmediate)
        {
            if (anim == null || anim.runtimeAnimatorController == null)
                return;

            int targetHash;
            switch (animState)
            {
                case ZombieAnimState.Walk:
                    targetHash = isCrawler ? CrawlHash : LocomotionHash;
                    if (_cachedHasMoveSpeedParam[archIdx])
                        anim.SetFloat(MoveSpeedHash, isCrawler ? 0f : 1.8f);
                    break;
                case ZombieAnimState.Run:
                    targetHash = isCrawler ? CrawlHash : RunHash;
                    if (_cachedHasMoveSpeedParam[archIdx])
                        anim.SetFloat(MoveSpeedHash, isCrawler ? 0f : 4.2f);
                    break;
                case ZombieAnimState.Crawl:
                    targetHash = CrawlHash;
                    break;
                case ZombieAnimState.Attack:
                    if (isCrawler)
                    {
                        targetHash = CrawlHash;
                    }
                    else
                    {
                        if (forceImmediate || _lastLayer0Hash != AttackHash)
                            _useAltRemoteAttack = !_useAltRemoteAttack;
                        targetHash = _useAltRemoteAttack && _cachedHasAltAttackState[archIdx]
                            ? AttackAlternateHash
                            : AttackHash;
                    }
                    break;
                case ZombieAnimState.KickAttack:
                    targetHash = isCrawler
                        ? CrawlHash
                        : (_cachedHasKickState[archIdx]
                            ? KickAttackHash
                            : (_cachedHasAltAttackState[archIdx] ? AttackAlternateHash : AttackHash));
                    break;
                case ZombieAnimState.Turn:
                    targetHash = !isCrawler && _cachedHasTurnState[archIdx]
                        ? TurnHash
                        : (isCrawler ? CrawlHash : LocomotionHash);
                    break;
                case ZombieAnimState.TearBarricade:
                    targetHash = _cachedHasTearState[archIdx]
                        ? TearBarricadeHash
                        : (_cachedHasAltAttackState[archIdx] ? AttackAlternateHash : AttackHash);
                    break;
                case ZombieAnimState.Stagger:
                    targetHash = isCrawler
                        ? CrawlHash
                        : (_lastLayer0Hash != 0 ? _lastLayer0Hash : IdleHash);
                    if (anim.layerCount > 1)
                    {
                        anim.SetLayerWeight(1, 1f);
                        if (anim.HasState(1, HitReactHash))
                            anim.Play(HitReactHash, 1, 0f);
                    }
                    break;
                case ZombieAnimState.SpecialTelegraph:
                    targetHash = _cachedHasAltAttackState[archIdx] ? AttackAlternateHash : IdleHash;
                    break;
                case ZombieAnimState.Dead:
                    targetHash = IsHeadPopped && _cachedHasFlyingDeathState[archIdx]
                        ? FlyingBackDeathHash
                        : DeathHash;
                    break;
                default:
                    targetHash = isCrawler ? CrawlHash : IdleHash;
                    if (_cachedHasMoveSpeedParam[archIdx])
                        anim.SetFloat(MoveSpeedHash, 0f);
                    break;
            }

            CurrentAppliedAnimatorHash = targetHash;
            if (targetHash != _lastLayer0Hash || forceImmediate)
            {
                _lastLayer0Hash = targetHash;
                if (anim.HasState(0, targetHash))
                {
                    if (forceImmediate || animState == ZombieAnimState.Dead)
                        anim.Play(targetHash, 0, 0f);
                    else
                        anim.CrossFadeInFixedTime(targetHash, 0.10f, 0);
                }
            }
        }

        private void DriveProceduralRigAnimation(ZombieAnimState animState, bool isCrawler, float dt)
        {
            if (_visualRoot == null)
                return;

            int targetHash;
            switch (animState)
            {
                case ZombieAnimState.Walk: targetHash = isCrawler ? CrawlHash : LocomotionHash; break;
                case ZombieAnimState.Run: targetHash = isCrawler ? CrawlHash : RunHash; break;
                case ZombieAnimState.Crawl: targetHash = CrawlHash; break;
                case ZombieAnimState.Attack: targetHash = AttackHash; break;
                case ZombieAnimState.KickAttack: targetHash = KickAttackHash; break;
                case ZombieAnimState.Turn: targetHash = TurnHash; break;
                case ZombieAnimState.TearBarricade: targetHash = TearBarricadeHash; break;
                case ZombieAnimState.Stagger: targetHash = HitReactHash; break;
                case ZombieAnimState.SpecialTelegraph: targetHash = AttackAlternateHash; break;
                case ZombieAnimState.Dead: targetHash = IsHeadPopped ? FlyingBackDeathHash : DeathHash; break;
                default: targetHash = isCrawler ? CrawlHash : IdleHash; break;
            }
            CurrentAppliedAnimatorHash = targetHash;
            _lastLayer0Hash = targetHash;

            float rate = 1f;
            switch (animState)
            {
                case ZombieAnimState.Run: rate = 11f; break;
                case ZombieAnimState.Walk: rate = 6.5f; break;
                case ZombieAnimState.Crawl: rate = 5.5f; break;
                case ZombieAnimState.Attack:
                case ZombieAnimState.KickAttack:
                case ZombieAnimState.TearBarricade: rate = 9.0f; break;
                case ZombieAnimState.Turn: rate = 6.5f; break;
                case ZombieAnimState.SpecialTelegraph: rate = 8.0f; break;
                case ZombieAnimState.Idle: rate = 2.2f; break;
                case ZombieAnimState.Stagger: rate = 5.0f; break;
                case ZombieAnimState.Dead: rate = 0f; break;
            }

            if (dt > 0f && rate > 0f)
                _proceduralPhase += dt * rate;

            if (animState == ZombieAnimState.Dead)
            {
                float deadElapsed = _hasLastInterpolateTime
                    ? (float)DeadElapsedSeconds(_lastInterpolateTime)
                    : CoopZombieDeathCollapseDriver.PhaseACollapseDuration;
                float u = Mathf.Clamp01(deadElapsed / CoopZombieDeathCollapseDriver.PhaseACollapseDuration);
                float fallT = u * u;
                float targetPitch = IsHeadPopped
                    ? -CoopZombieDeathCollapseDriver.ProceduralFallPitchDegrees
                    : CoopZombieDeathCollapseDriver.ProceduralFallPitchDegrees;
                int absId = EntityId < 0 ? -EntityId : EntityId;
                float rollSign = ((absId * 73) & 1) == 0 ? 1f : -1f;
                float rollDeg = rollSign * (6f + ((absId * 37) % 6));
                float holdSeconds = (float)CoopRemoteZombieInterpolationConstants.DeadCorpseHoldSeconds;
                const float sinkDuration = 0.35f;
                float sinkStart = Mathf.Max(CoopZombieDeathCollapseDriver.PhaseACollapseDuration, holdSeconds - sinkDuration);
                float sinkU = deadElapsed > sinkStart ? Mathf.Clamp01((deadElapsed - sinkStart) / sinkDuration) : 0f;
                float sinkT = sinkU * sinkU * (3f - 2f * sinkU);
                float yPos = Mathf.Lerp(0f, 0.22f, fallT) - CoopZombieDeathCollapseDriver.SinkDepthMeters * sinkT;

                _visualRoot.localPosition = new Vector3(0f, yPos, 0f);
                _visualRoot.localRotation = Quaternion.Euler(targetPitch * fallT, 0f, rollDeg * fallT);
                ResetLimbPivotRotations();
                return;
            }

            if (isCrawler || animState == ZombieAnimState.Crawl)
            {
                float dragWave = Mathf.Sin(_proceduralPhase);
                _visualRoot.localPosition = new Vector3(0f, 0.28f, 0f);
                _visualRoot.localRotation = Quaternion.Euler(78f, dragWave * 6f, 0f);
                SetLimbRotations(
                    leftArmX: -75f + dragWave * 28f,
                    rightArmX: -75f - dragWave * 28f,
                    leftLegX: 8f,
                    rightLegX: -8f,
                    headX: -45f);
                return;
            }

            switch (animState)
            {
                case ZombieAnimState.Run:
                {
                    float s = Mathf.Sin(_proceduralPhase);
                    float lean = Archetype == ZombieArchetype.Runner ? 14f : 8f;
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Abs(s) * 0.05f, 0f);
                    _visualRoot.localRotation = Quaternion.Euler(lean, 0f, s * 3f);
                    SetLimbRotations(
                        leftArmX: -55f + s * 28f,
                        rightArmX: -55f - s * 28f,
                        leftLegX: -s * 36f,
                        rightLegX: s * 36f,
                        headX: -6f);
                    break;
                }
                case ZombieAnimState.Walk:
                {
                    float s = Mathf.Sin(_proceduralPhase);
                    _visualRoot.localPosition = new Vector3(0f, Mathf.Abs(s) * 0.025f, 0f);
                    _visualRoot.localRotation = Quaternion.Euler(4f, 0f, s * 2f);
                    SetLimbRotations(
                        leftArmX: -42f + s * 16f,
                        rightArmX: -42f - s * 16f,
                        leftLegX: -s * 22f,
                        rightLegX: s * 22f,
                        headX: 0f);
                    break;
                }
                case ZombieAnimState.Attack:
                {
                    float swipe = Mathf.Sin(_proceduralPhase);
                    _visualRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.Euler(10f, swipe * 8f, 0f);
                    SetLimbRotations(
                        leftArmX: -88f + swipe * 34f,
                        rightArmX: -88f - swipe * 34f,
                        leftLegX: 8f,
                        rightLegX: -8f,
                        headX: 6f);
                    break;
                }
                case ZombieAnimState.KickAttack:
                {
                    float kick = Mathf.Max(0f, Mathf.Sin(_proceduralPhase));
                    _visualRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.Euler(-12f * kick, 0f, 0f);
                    SetLimbRotations(
                        leftArmX: -32f,
                        rightArmX: -48f,
                        leftLegX: 12f,
                        rightLegX: -72f * kick,
                        headX: 8f);
                    break;
                }
                case ZombieAnimState.Turn:
                {
                    float pivot = Mathf.Sin(_proceduralPhase);
                    _visualRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.Euler(4f, pivot * 18f, 0f);
                    SetLimbRotations(
                        leftArmX: -44f,
                        rightArmX: -44f,
                        leftLegX: -pivot * 16f,
                        rightLegX: pivot * 16f,
                        headX: 0f);
                    break;
                }
                case ZombieAnimState.TearBarricade:
                {
                    float rip = Mathf.Sin(_proceduralPhase);
                    _visualRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.Euler(8f, 0f, rip * 4f);
                    SetLimbRotations(
                        leftArmX: -102f + rip * 26f,
                        rightArmX: -102f - rip * 26f,
                        leftLegX: 4f,
                        rightLegX: -4f,
                        headX: 4f);
                    break;
                }
                case ZombieAnimState.Stagger:
                {
                    _visualRoot.localPosition = new Vector3(0f, 0f, -0.06f);
                    _visualRoot.localRotation = Quaternion.Euler(-16f, 0f, 6f);
                    SetLimbRotations(
                        leftArmX: -20f,
                        rightArmX: -12f,
                        leftLegX: -10f,
                        rightLegX: 12f,
                        headX: -14f);
                    break;
                }
                case ZombieAnimState.SpecialTelegraph:
                {
                    float quiver = Mathf.Sin(_proceduralPhase * 1.8f);
                    _visualRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.Euler(-14f, 0f, quiver * 3f);
                    SetLimbRotations(
                        leftArmX: -36f,
                        rightArmX: -36f,
                        leftLegX: 0f,
                        rightLegX: 0f,
                        headX: -26f);
                    break;
                }
                default: // Idle
                {
                    float sway = Mathf.Sin(_proceduralPhase);
                    _visualRoot.localPosition = Vector3.zero;
                    _visualRoot.localRotation = Quaternion.Euler(0f, 0f, sway * 1.5f);
                    SetLimbRotations(
                        leftArmX: -16f + sway * 4f,
                        rightArmX: -16f - sway * 4f,
                        leftLegX: 0f,
                        rightLegX: 0f,
                        headX: sway * 3f);
                    break;
                }
            }
        }

        private void SetLimbRotations(float leftArmX, float rightArmX, float leftLegX, float rightLegX, float headX)
        {
            if (_leftArmPivot != null) _leftArmPivot.localRotation = Quaternion.Euler(leftArmX, 0f, 0f);
            if (_rightArmPivot != null) _rightArmPivot.localRotation = Quaternion.Euler(rightArmX, 0f, 0f);
            if (_leftLegPivot != null) _leftLegPivot.localRotation = Quaternion.Euler(leftLegX, 0f, 0f);
            if (_rightLegPivot != null) _rightLegPivot.localRotation = Quaternion.Euler(rightLegX, 0f, 0f);
            if (_headTransform != null) _headTransform.localRotation = Quaternion.Euler(headX, 0f, 0f);
        }

        private void ResetLimbPivotRotations()
        {
            SetLimbRotations(0f, 0f, 0f, 0f, 0f);
        }

        private void ApplyArchetypeVisualVariant(ZombieArchetype archetype)
        {
            float scale = ResolveArchetypeScale(archetype);
            CurrentVisualScale = scale;

            GameObject prefab = _themeCatalog != null ? _themeCatalog.GetZombiePrefab(archetype) : null;
            if (prefab != null)
            {
                ActivateArchetypePrefab(archetype, prefab);
                if (_visualRoot != null)
                    _visualRoot.gameObject.SetActive(false);
            }
            else
            {
                DeactivateAllArchetypePrefabs();
                if (_visualRoot != null)
                {
                    _visualRoot.gameObject.SetActive(true);
                    _visualRoot.localScale = Vector3.one * scale;
                }
            }

            if (_goreStumpsRoot != null)
                _goreStumpsRoot.localScale = Vector3.one * scale;

            Color bodyColor = _themeCatalog != null
                ? _themeCatalog.GetZombieColor(archetype)
                : ResolveFallbackArchetypeColor(archetype);
            Color eyeColor = ResolveEyeColor(archetype);
            CurrentEyeColor = eyeColor;

            ApplyBodyTintMpb(bodyColor);
            ApplyEyeTintMpb(eyeColor);

            if (_howlerThroatGlow != null)
                _howlerThroatGlow.SetActive(archetype == ZombieArchetype.Howler);
            if (_armorVestPlate != null)
                _armorVestPlate.SetActive(archetype == ZombieArchetype.ArmoredRiot);
            if (_signalHuskNodulesRoot != null)
                _signalHuskNodulesRoot.SetActive(archetype == ZombieArchetype.SignalHusk);

            UpdateHowlerTelegraphGlow(archetype, isTelegraphing: false, renderTime: 0.0);
        }

        private void ActivateArchetypePrefab(ZombieArchetype archetype, GameObject prefab)
        {
            int idx = (int)archetype;
            if (idx < 0 || idx >= _cachedArchetypePrefabRoots.Length)
                idx = 0;

            DeactivateAllArchetypePrefabs();

            GameObject instance = _cachedArchetypePrefabRoots[idx];
            if (instance == null)
            {
                // Stage instantiation under an inactive parent so NavMeshAgent.Awake/OnEnable and
                // legacy ZombieController/ZombieNavigation never run on non-server clients.
                var stage = new GameObject("__S025PrefabStage");
                stage.SetActive(false);

                GameObject rawClone = Instantiate(prefab, stage.transform, false);
                _stripComponentScratch.Clear();
                rawClone.GetComponentsInChildren(true, _stripComponentScratch);
                int hostCount = 0;
                for (int i = 0; i < _stripComponentScratch.Count; i++)
                {
                    Component c = _stripComponentScratch[i];
                    if (c != null && ResolveStripPass(c) >= 0)
                        hostCount++;
                }
                _stripComponentScratch.Clear();
                StrippedHostComponentCount += hostCount;

                instance = new GameObject("RemoteZombieVariant_" + archetype.ToString());
                instance.SetActive(false);
                instance.transform.SetParent(transform, false);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = rawClone.transform.localScale;

                Animator srcAnim = rawClone.GetComponent<Animator>();
                Animator anim = null;
                if (srcAnim != null)
                {
                    anim = instance.AddComponent<Animator>();
                    anim.runtimeAnimatorController = srcAnim.runtimeAnimatorController;
                    anim.avatar = srcAnim.avatar;
                    anim.applyRootMotion = false;
                    anim.cullingMode = srcAnim.cullingMode;
                    anim.updateMode = srcAnim.updateMode;
                }

                // Move visual hierarchy (skip hitbox-only child nodes that contain no Renderers)
                for (int i = rawClone.transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = rawClone.transform.GetChild(i);
                    bool isHitboxOnly = (child.GetComponent<CoopZombieHitbox>() != null || HasComponentNamed(child.gameObject, "ZombieHitRegion"))
                        && child.GetComponentInChildren<Renderer>(true) == null;
                    if (isHitboxOnly)
                        continue;

                    child.SetParent(instance.transform, worldPositionStays: false);
                }

                // Destroying the staging parent destroys all root & hitbox-only AI/NavMesh components atomically
                // with zero [RequireComponent] dependency errors.
                DestroyImmediate(stage);

                StrippedHostComponentCount += StripHostAiComponents(instance);

                if (anim == null)
                    anim = instance.GetComponentInChildren<Animator>(true);
                if (anim != null)
                {
                    anim.applyRootMotion = false;
                    anim.Rebind();
                }

                _cachedArchetypePrefabRoots[idx] = instance;
                _cachedArchetypeAnimators[idx] = anim;
                if (anim != null && anim.runtimeAnimatorController != null)
                {
                    _cachedHasTearState[idx] = anim.HasState(0, TearBarricadeHash);
                    _cachedHasAltAttackState[idx] = anim.HasState(0, AttackAlternateHash);
                    _cachedHasFlyingDeathState[idx] = anim.HasState(0, FlyingBackDeathHash);
                    _cachedHasKickState[idx] = anim.HasState(0, KickAttackHash);
                    _cachedHasTurnState[idx] = anim.HasState(0, TurnHash);
                    bool hasMoveSpeed = false;
                    int pCount = anim.parameterCount;
                    for (int p = 0; p < pCount; p++)
                    {
                        if (anim.GetParameter(p).nameHash == MoveSpeedHash)
                        {
                            hasMoveSpeed = true;
                            break;
                        }
                    }
                    _cachedHasMoveSpeedParam[idx] = hasMoveSpeed;
                }

                CachePrefabVariantBones(idx, instance.transform, anim);
            }

            instance.SetActive(true);
            _activePrefabArchetypeIndex = idx;
            _activePrefabAnimator = _cachedArchetypeAnimators[idx];
            _lastLayer0Hash = 0;
        }

        private void DeactivateAllArchetypePrefabs()
        {
            for (int i = 0; i < _cachedArchetypePrefabRoots.Length; i++)
            {
                if (_cachedArchetypePrefabRoots[i] != null && _cachedArchetypePrefabRoots[i].activeSelf)
                    _cachedArchetypePrefabRoots[i].SetActive(false);
            }
            _activePrefabArchetypeIndex = -1;
            _activePrefabAnimator = null;
        }

        private void CachePrefabVariantBones(int archIdx, Transform root, Animator anim)
        {
            FindRigBonesRecursive(archIdx, root);

            if (anim != null)
            {
                if (_cachedBoneHead[archIdx] == null) _cachedBoneHead[archIdx] = anim.GetBoneTransform(HumanBodyBones.Head);
                if (_cachedBoneLArm[archIdx] == null) _cachedBoneLArm[archIdx] = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                if (_cachedBoneRArm[archIdx] == null) _cachedBoneRArm[archIdx] = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
                if (_cachedBoneLLeg[archIdx] == null) _cachedBoneLLeg[archIdx] = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg) ?? anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                if (_cachedBoneRLeg[archIdx] == null) _cachedBoneRLeg[archIdx] = anim.GetBoneTransform(HumanBodyBones.RightLowerLeg) ?? anim.GetBoneTransform(HumanBodyBones.RightUpperLeg);
            }
        }

        private void FindRigBonesRecursive(int archIdx, Transform current)
        {
            if (current == null)
                return;

            for (int i = 0; i < current.childCount; i++)
            {
                Transform child = current.GetChild(i);
                string n = child.name;
                if (n == "B-head") _cachedBoneHead[archIdx] = child;
                else if (n == "B-upper_arm.L") _cachedBoneLArm[archIdx] = child;
                else if (n == "B-upper_arm.R") _cachedBoneRArm[archIdx] = child;
                else if (n == "B-shin.L") _cachedBoneLLeg[archIdx] = child;
                else if (n == "B-shin.R") _cachedBoneRLeg[archIdx] = child;
                else if (n == "B-thigh.L" && _cachedBoneLLeg[archIdx] == null) _cachedBoneLLeg[archIdx] = child;
                else if (n == "B-thigh.R" && _cachedBoneRLeg[archIdx] == null) _cachedBoneRLeg[archIdx] = child;

                if (child.childCount > 0)
                    FindRigBonesRecursive(archIdx, child);
            }
        }

        private void ApplyPrefabBoneCollapse(int archIdx, byte mask, bool collapse)
        {
            Vector3 targetScale = collapse ? Vector3.zero : Vector3.one;
            if ((mask & DismemberFlags.Head) != 0 && _cachedBoneHead[archIdx] != null)
                _cachedBoneHead[archIdx].localScale = targetScale;
            if ((mask & DismemberFlags.LArm) != 0 && _cachedBoneLArm[archIdx] != null)
                _cachedBoneLArm[archIdx].localScale = targetScale;
            if ((mask & DismemberFlags.RArm) != 0 && _cachedBoneRArm[archIdx] != null)
                _cachedBoneRArm[archIdx].localScale = targetScale;
            if ((mask & DismemberFlags.LLeg) != 0 && _cachedBoneLLeg[archIdx] != null)
                _cachedBoneLLeg[archIdx].localScale = targetScale;
            if ((mask & DismemberFlags.RLeg) != 0 && _cachedBoneRLeg[archIdx] != null)
                _cachedBoneRLeg[archIdx].localScale = targetScale;
        }

        private static bool CheckMaskHiddenOnTransforms(
            byte mask,
            Transform head,
            Transform lArm,
            Transform rArm,
            Transform lLeg,
            Transform rLeg)
        {
            if ((mask & DismemberFlags.Head) != 0 && head != null && head.localScale.sqrMagnitude > 0.0001f)
                return false;
            if ((mask & DismemberFlags.LArm) != 0 && lArm != null && lArm.localScale.sqrMagnitude > 0.0001f)
                return false;
            if ((mask & DismemberFlags.RArm) != 0 && rArm != null && rArm.localScale.sqrMagnitude > 0.0001f)
                return false;
            if ((mask & DismemberFlags.LLeg) != 0 && lLeg != null && lLeg.localScale.sqrMagnitude > 0.0001f)
                return false;
            if ((mask & DismemberFlags.RLeg) != 0 && rLeg != null && rLeg.localScale.sqrMagnitude > 0.0001f)
                return false;
            return true;
        }

        private void RefreshDismemberVisuals(bool reducedGore)
        {
            byte masked = (byte)(DismemberMask & DismemberFlags.ValidMask);
            bool showGore = masked != DismemberFlags.None && !reducedGore;

            if (!showGore)
            {
                RestoreAllLimbsAndHideStumps();
                return;
            }

            if (_activePrefabArchetypeIndex >= 0)
                ApplyPrefabBoneCollapse(_activePrefabArchetypeIndex, masked, collapse: true);

            bool headSevered = (masked & DismemberFlags.Head) != 0;
            bool lArmSevered = (masked & DismemberFlags.LArm) != 0;
            bool rArmSevered = (masked & DismemberFlags.RArm) != 0;
            bool lLegSevered = (masked & DismemberFlags.LLeg) != 0;
            bool rLegSevered = (masked & DismemberFlags.RLeg) != 0;

            if (_headRenderer != null) _headRenderer.enabled = !headSevered;
            if (_leftEyeRenderer != null) _leftEyeRenderer.enabled = !headSevered;
            if (_rightEyeRenderer != null) _rightEyeRenderer.enabled = !headSevered;
            if (_leftArmRenderer != null) _leftArmRenderer.enabled = !lArmSevered;
            if (_rightArmRenderer != null) _rightArmRenderer.enabled = !rArmSevered;
            if (_leftLegRenderer != null) _leftLegRenderer.enabled = !lLegSevered;
            if (_rightLegRenderer != null) _rightLegRenderer.enabled = !rLegSevered;

            if (_headStumpCap != null) _headStumpCap.SetActive(headSevered);
            if (_leftArmStumpCap != null) _leftArmStumpCap.SetActive(lArmSevered);
            if (_rightArmStumpCap != null) _rightArmStumpCap.SetActive(rArmSevered);
            if (_leftLegStumpCap != null) _leftLegStumpCap.SetActive(lLegSevered);
            if (_rightLegStumpCap != null) _rightLegStumpCap.SetActive(rLegSevered);
        }

        private void RestoreAllLimbsAndHideStumps()
        {
            if (_activePrefabArchetypeIndex >= 0)
                ApplyPrefabBoneCollapse(_activePrefabArchetypeIndex, DismemberFlags.ValidMask, collapse: false);

            if (_headRenderer != null) _headRenderer.enabled = true;
            if (_leftEyeRenderer != null) _leftEyeRenderer.enabled = true;
            if (_rightEyeRenderer != null) _rightEyeRenderer.enabled = true;
            if (_leftArmRenderer != null) _leftArmRenderer.enabled = true;
            if (_rightArmRenderer != null) _rightArmRenderer.enabled = true;
            if (_leftLegRenderer != null) _leftLegRenderer.enabled = true;
            if (_rightLegRenderer != null) _rightLegRenderer.enabled = true;

            if (_headStumpCap != null) _headStumpCap.SetActive(false);
            if (_leftArmStumpCap != null) _leftArmStumpCap.SetActive(false);
            if (_rightArmStumpCap != null) _rightArmStumpCap.SetActive(false);
            if (_leftLegStumpCap != null) _leftLegStumpCap.SetActive(false);
            if (_rightLegStumpCap != null) _rightLegStumpCap.SetActive(false);
        }

        private void SpawnDetachedLimbChunks(byte severMask, Vector3 sharedPos, Vector3 hitDir, bool usePerLimbAnchor)
        {
            CoopSeveredLimbPool pool = ResolveSeveredLimbPool();
            if (pool == null)
                return;

            Color tint = _themeCatalog != null
                ? _themeCatalog.GetZombieColor(Archetype)
                : ResolveFallbackArchetypeColor(Archetype);

            TrySpawnChunkForFlag(pool, severMask, DismemberFlags.Head, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnChunkForFlag(pool, severMask, DismemberFlags.LArm, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnChunkForFlag(pool, severMask, DismemberFlags.RArm, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnChunkForFlag(pool, severMask, DismemberFlags.LLeg, sharedPos, hitDir, tint, usePerLimbAnchor);
            TrySpawnChunkForFlag(pool, severMask, DismemberFlags.RLeg, sharedPos, hitDir, tint, usePerLimbAnchor);
        }

        private void TrySpawnChunkForFlag(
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
            if (flag == DismemberFlags.Head)
            {
                CoopGoreVfxPool gorePool = CoopGoreVfxPool.EnsureInstance();
                bool reduced = CoopGoreSettings.ReducedGoreEnabled;
                if (!reduced)
                {
                    gorePool.SpawnGibBurst(
                        spawnPos,
                        hitDir,
                        DismembermentFeelCalculator.HeadPopGibCount,
                        DismembermentFeelCalculator.DefaultBaseEjectionSpeedMps,
                        transform.position.y,
                        unchecked((uint)(EntityId * 73856093) ^ (uint)DetachedLimbSpawnCount));
                    gorePool.SpawnBloodLayers(spawnPos, hitDir, isHeadPop: true, reducedGore: false);
                    gorePool.ProjectBloodDecal(spawnPos, hitDir, sizeScale: 1.25f);

                    Camera cam = Camera.main;
                    float dist = cam != null ? Vector3.Distance(cam.transform.position, spawnPos) : float.PositiveInfinity;
                    DismembermentPlan remotePlan = DismembermentFeelCalculator.EvaluatePlan(
                        ZombieHitZone.Head,
                        isFatal: true,
                        isLimbSever: false,
                        dist,
                        reducedGore: false);
                    if (dist < VisceralBloodPersistenceDomain.LensMaxTriggerDistanceMeters
                        && remotePlan.LensDropletCount > 0
                        && CoopLensBloodSplatterHud.ActiveInstance != null)
                    {
                        CoopLensBloodSplatterHud.ActiveInstance.TriggerSplatter(remotePlan.LensDropletCount, remotePlan.LensBloodIntensity);
                    }
                }
                else
                {
                    gorePool.SpawnBloodLayers(spawnPos, hitDir, isHeadPop: true, reducedGore: true);
                }
                DetachedLimbSpawnCount++;
            }
            else if (pool.TrySpawnSeveredLimb(
                    flag,
                    spawnPos,
                    transform.rotation,
                    hitDir,
                    tint,
                    BalanceCatalog.SeveredLimbLifetimeSeconds,
                    out _))
            {
                DetachedLimbSpawnCount++;
            }

            if (_vfxPoolManager != null)
            {
                HitZoneKind zone = flag == DismemberFlags.Head ? HitZoneKind.Head : HitZoneKind.Torso;
                _vfxPoolManager.OnWeaponHitConfirmed(
                    HitFeedbackTier.KillOrDismember,
                    zone,
                    spawnPos,
                    -hitDir,
                    isEnvironment: false,
                    spDelta: flag == DismemberFlags.Head ? BalanceCatalog.HeadPopCritBonusSp : 0,
                    overclockTier: OverclockTier.Tier0);
            }
        }

        private Vector3 GetAnchorWorldPosition(byte flag)
        {
            switch (flag)
            {
                case DismemberFlags.Head:
                    return _headTransform != null ? _headTransform.position : transform.position + Vector3.up * 1.62f;
                case DismemberFlags.LArm:
                    return _leftArmMesh != null ? _leftArmMesh.position : transform.position + transform.TransformVector(new Vector3(-0.36f, 1.10f, 0f));
                case DismemberFlags.RArm:
                    return _rightArmMesh != null ? _rightArmMesh.position : transform.position + transform.TransformVector(new Vector3(0.36f, 1.10f, 0f));
                case DismemberFlags.LLeg:
                    return _leftLegMesh != null ? _leftLegMesh.position : transform.position + transform.TransformVector(new Vector3(-0.16f, 0.40f, 0f));
                case DismemberFlags.RLeg:
                    return _rightLegMesh != null ? _rightLegMesh.position : transform.position + transform.TransformVector(new Vector3(0.16f, 0.40f, 0f));
                default:
                    return transform.position + Vector3.up * 0.90f;
            }
        }

        private CoopSeveredLimbPool ResolveSeveredLimbPool()
        {
            if (_severedLimbPool != null)
                return _severedLimbPool;

            if (CoopSeveredLimbPool.Instance != null)
            {
                _severedLimbPool = CoopSeveredLimbPool.Instance;
                return _severedLimbPool;
            }

            return null;
        }

        private void BuildProceduralArticulatedRig()
        {
            var visualGo = new GameObject("VisualRoot");
            visualGo.layer = DefaultWorldLayer;
            visualGo.transform.SetParent(transform, false);
            visualGo.transform.localPosition = Vector3.zero;
            visualGo.transform.localRotation = Quaternion.identity;
            _visualRoot = visualGo.transform;

            GameObject torso = CreatePrimitivePart("ZombieBody", _visualRoot, new Vector3(0f, 0.96f, 0f), new Vector3(0.52f, 0.76f, 0.32f), _sharedBodyMat);
            _torsoTransform = torso.transform;
            _torsoRenderer = torso.GetComponent<Renderer>();

            GameObject head = CreatePrimitivePart("ZombieHead", _visualRoot, new Vector3(0f, 1.56f, 0f), new Vector3(0.34f, 0.34f, 0.34f), _sharedBodyMat);
            _headTransform = head.transform;
            _headRenderer = head.GetComponent<Renderer>();

            GameObject leftEye = CreatePrimitivePart("EyeGlow_L", _headTransform, new Vector3(-0.22f, 0.10f, 0.48f), new Vector3(0.18f, 0.14f, 0.12f), _sharedEyeMat);
            GameObject rightEye = CreatePrimitivePart("EyeGlow_R", _headTransform, new Vector3(0.22f, 0.10f, 0.48f), new Vector3(0.18f, 0.14f, 0.12f), _sharedEyeMat);
            _leftEyeRenderer = leftEye.GetComponent<Renderer>();
            _rightEyeRenderer = rightEye.GetComponent<Renderer>();
            _leftEyeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _rightEyeRenderer.shadowCastingMode = ShadowCastingMode.Off;

            _leftArmPivot = CreatePivot("LeftArmPivot", _visualRoot, new Vector3(-0.37f, 1.28f, 0f));
            GameObject lArm = CreatePrimitivePart("ZombieLeftArm", _leftArmPivot, new Vector3(0f, -0.30f, 0f), new Vector3(0.18f, 0.68f, 0.18f), _sharedBodyMat);
            _leftArmMesh = lArm.transform;
            _leftArmRenderer = lArm.GetComponent<Renderer>();

            _rightArmPivot = CreatePivot("RightArmPivot", _visualRoot, new Vector3(0.37f, 1.28f, 0f));
            GameObject rArm = CreatePrimitivePart("ZombieRightArm", _rightArmPivot, new Vector3(0f, -0.30f, 0f), new Vector3(0.18f, 0.68f, 0.18f), _sharedBodyMat);
            _rightArmMesh = rArm.transform;
            _rightArmRenderer = rArm.GetComponent<Renderer>();

            _leftLegPivot = CreatePivot("LeftLegPivot", _visualRoot, new Vector3(-0.15f, 0.58f, 0f));
            GameObject lLeg = CreatePrimitivePart("ZombieLeftLeg", _leftLegPivot, new Vector3(0f, -0.29f, 0f), new Vector3(0.20f, 0.58f, 0.20f), _sharedBodyMat);
            _leftLegMesh = lLeg.transform;
            _leftLegRenderer = lLeg.GetComponent<Renderer>();

            _rightLegPivot = CreatePivot("RightLegPivot", _visualRoot, new Vector3(0.15f, 0.58f, 0f));
            GameObject rLeg = CreatePrimitivePart("ZombieRightLeg", _rightLegPivot, new Vector3(0f, -0.29f, 0f), new Vector3(0.20f, 0.58f, 0.20f), _sharedBodyMat);
            _rightLegMesh = rLeg.transform;
            _rightLegRenderer = rLeg.GetComponent<Renderer>();

            // Archetype signifiers (zero-alloc toggle per archetype)
            _howlerThroatGlow = CreatePrimitivePart("HowlerThroatGlow", _visualRoot, new Vector3(0f, 1.34f, 0.12f), new Vector3(0.22f, 0.16f, 0.18f), _sharedSignifierMat);
            _howlerThroatRenderer = _howlerThroatGlow.GetComponent<Renderer>();
            _howlerThroatGlow.SetActive(false);

            _armorVestPlate = CreatePrimitivePart("ArmorVestPlate", _visualRoot, new Vector3(0f, 1.00f, 0f), new Vector3(0.60f, 0.64f, 0.40f), _sharedSignifierMat);
            _armorVestRenderer = _armorVestPlate.GetComponent<Renderer>();
            _armorVestPlate.SetActive(false);

            var nodulesGo = new GameObject("SignalHuskNodulesRoot");
            nodulesGo.layer = DefaultWorldLayer;
            nodulesGo.transform.SetParent(_visualRoot, false);
            _signalHuskNodulesRoot = nodulesGo;
            GameObject leftNodule = CreatePrimitivePart("BossNodule_L", _signalHuskNodulesRoot.transform, new Vector3(-0.24f, 1.36f, -0.18f), new Vector3(0.26f, 0.26f, 0.26f), _sharedSignifierMat, PrimitiveType.Sphere);
            GameObject rightNodule = CreatePrimitivePart("BossNodule_R", _signalHuskNodulesRoot.transform, new Vector3(0.24f, 1.36f, -0.18f), new Vector3(0.26f, 0.26f, 0.26f), _sharedSignifierMat, PrimitiveType.Sphere);
            _leftBossNoduleRenderer = leftNodule.GetComponent<Renderer>();
            _rightBossNoduleRenderer = rightNodule.GetComponent<Renderer>();
            _signalHuskNodulesRoot.SetActive(false);
        }

        private void BuildGoreStumpCaps()
        {
            var stumpsGo = new GameObject("GoreStumpsRoot");
            stumpsGo.layer = GoreStumpLayer;
            stumpsGo.transform.SetParent(transform, false);
            stumpsGo.transform.localPosition = Vector3.zero;
            stumpsGo.transform.localRotation = Quaternion.identity;
            _goreStumpsRoot = stumpsGo.transform;

            _headStumpCap = CreateGoreStumpCap("GoreStump_Head", PrimitiveType.Cylinder, _goreStumpsRoot, new Vector3(0f, 1.38f, 0f), new Vector3(0.14f, 0.05f, 0.14f));
            _leftArmStumpCap = CreateGoreStumpCap("GoreStump_LArm", PrimitiveType.Sphere, _goreStumpsRoot, new Vector3(-0.34f, 1.26f, 0f), new Vector3(0.11f, 0.11f, 0.11f));
            _rightArmStumpCap = CreateGoreStumpCap("GoreStump_RArm", PrimitiveType.Sphere, _goreStumpsRoot, new Vector3(0.34f, 1.26f, 0f), new Vector3(0.11f, 0.11f, 0.11f));
            _leftLegStumpCap = CreateGoreStumpCap("GoreStump_LLeg", PrimitiveType.Sphere, _goreStumpsRoot, new Vector3(-0.15f, 0.56f, 0f), new Vector3(0.12f, 0.12f, 0.12f));
            _rightLegStumpCap = CreateGoreStumpCap("GoreStump_RLeg", PrimitiveType.Sphere, _goreStumpsRoot, new Vector3(0.15f, 0.56f, 0f), new Vector3(0.12f, 0.12f, 0.12f));
        }

        private GameObject CreateGoreStumpCap(string capName, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale)
        {
            GameObject cap = GameObject.CreatePrimitive(type);
            cap.name = capName;
            cap.layer = GoreStumpLayer;
            Collider col = cap.GetComponent<Collider>();
            if (col != null)
                DestroyUnityObject(col, destroyImmediateInEditMode: true);

            cap.transform.SetParent(parent, false);
            cap.transform.localPosition = localPos;
            cap.transform.localRotation = Quaternion.identity;
            cap.transform.localScale = localScale;

            MeshRenderer mr = cap.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.sharedMaterial = _sharedStumpMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            cap.SetActive(false);
            return cap;
        }

        private static Transform CreatePivot(string pivotName, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(pivotName);
            go.layer = DefaultWorldLayer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            return go.transform;
        }

        private static GameObject CreatePrimitivePart(
            string partName,
            Transform parent,
            Vector3 localPos,
            Vector3 localScale,
            Material sharedMat,
            PrimitiveType primitiveType = PrimitiveType.Cube)
        {
            GameObject go = GameObject.CreatePrimitive(primitiveType);
            go.name = partName;
            go.layer = DefaultWorldLayer;
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                DestroyUnityObject(col, destroyImmediateInEditMode: true);

            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null && sharedMat != null)
                mr.sharedMaterial = sharedMat;

            return go;
        }

        private void ApplyBodyTintMpb(Color color)
        {
            EnsurePropertyBlocks();
            _bodyMpb.Clear();
            _bodyMpb.SetColor(BaseColorId, color);
            _bodyMpb.SetColor(ColorId, color);

            _torsoRenderer?.SetPropertyBlock(_bodyMpb);
            _headRenderer?.SetPropertyBlock(_bodyMpb);
            _leftArmRenderer?.SetPropertyBlock(_bodyMpb);
            _rightArmRenderer?.SetPropertyBlock(_bodyMpb);
            _leftLegRenderer?.SetPropertyBlock(_bodyMpb);
            _rightLegRenderer?.SetPropertyBlock(_bodyMpb);
        }

        private void ApplyEyeTintMpb(Color eyeColor)
        {
            EnsurePropertyBlocks();
            _eyeMpb.Clear();
            _eyeMpb.SetColor(BaseColorId, eyeColor);
            _eyeMpb.SetColor(ColorId, eyeColor);
            _eyeMpb.SetColor(EmissionColorId, eyeColor * (Archetype == ZombieArchetype.Stalker ? 1.8f : 1.2f));

            _leftEyeRenderer?.SetPropertyBlock(_eyeMpb);
            _rightEyeRenderer?.SetPropertyBlock(_eyeMpb);
        }

        private void UpdateHowlerTelegraphGlow(ZombieArchetype archetype, bool isTelegraphing, double renderTime)
        {
            EnsurePropertyBlocks();

            if (archetype == ZombieArchetype.Howler && _howlerThroatRenderer != null)
            {
                if (IsDead)
                {
                    if (_howlerThroatGlow != null && _howlerThroatGlow.activeSelf)
                        _howlerThroatGlow.SetActive(false);
                }
                else
                {
                    if (_howlerThroatGlow != null && !_howlerThroatGlow.activeSelf)
                        _howlerThroatGlow.SetActive(true);
                    float pulse = isTelegraphing ? (0.75f + 0.25f * Mathf.Sin((float)(renderTime * 16.0))) : 0.35f;
                    Color baseCol = isTelegraphing ? HowlerThroatTelegraphColor : HowlerThroatIdleColor;
                    _signifierMpb.Clear();
                    _signifierMpb.SetColor(BaseColorId, baseCol);
                    _signifierMpb.SetColor(EmissionColorId, baseCol * (isTelegraphing ? 1.6f * pulse : 0.28f));
                    _howlerThroatRenderer.SetPropertyBlock(_signifierMpb);
                }
            }
            else if (archetype == ZombieArchetype.ArmoredRiot && _armorVestRenderer != null)
            {
                _signifierMpb.Clear();
                _signifierMpb.SetColor(BaseColorId, ArmorSlateColor);
                _signifierMpb.SetColor(EmissionColorId, Color.black);
                _armorVestRenderer.SetPropertyBlock(_signifierMpb);
            }
            else if (archetype == ZombieArchetype.SignalHusk)
            {
                if (IsDead)
                {
                    if (_signalHuskNodulesRoot != null && _signalHuskNodulesRoot.activeSelf)
                        _signalHuskNodulesRoot.SetActive(false);
                }
                else
                {
                    if (_signalHuskNodulesRoot != null && !_signalHuskNodulesRoot.activeSelf)
                        _signalHuskNodulesRoot.SetActive(true);
                    _signifierMpb.Clear();
                    _signifierMpb.SetColor(BaseColorId, BossNoduleColor);
                    _signifierMpb.SetColor(EmissionColorId, BossNoduleEmission);
                    _leftBossNoduleRenderer?.SetPropertyBlock(_signifierMpb);
                    _rightBossNoduleRenderer?.SetPropertyBlock(_signifierMpb);
                }
            }

            if (IsDead)
            {
                if (_leftEyeRenderer != null && _leftEyeRenderer.enabled)
                    _leftEyeRenderer.enabled = false;
                if (_rightEyeRenderer != null && _rightEyeRenderer.enabled)
                    _rightEyeRenderer.enabled = false;
            }
        }

        private void UpdateHitReactTimer(float dt)
        {
            if (_hitReactTimer <= 0f || dt <= 0f)
                return;

            _hitReactTimer = Mathf.Max(0f, _hitReactTimer - dt);
            if (_hitReactTimer <= 0f && _activePrefabAnimator != null && _activePrefabAnimator.layerCount > 1)
            {
                _activePrefabAnimator.SetLayerWeight(1, 0f);
                if (_activePrefabAnimator.HasState(1, EmptyOverlayHash))
                    _activePrefabAnimator.Play(EmptyOverlayHash, 1, 0f);
            }
        }

        private float ResolveDeltaTime(double renderTime)
        {
            if (!_hasLastInterpolateTime || renderTime <= _lastInterpolateTime)
            {
                _hasLastInterpolateTime = true;
                _lastInterpolateTime = renderTime;
                return 0f;
            }

            float dt = (float)Math.Min(0.10, renderTime - _lastInterpolateTime);
            _lastInterpolateTime = renderTime;
            return dt;
        }

        private bool ResolveEffectiveReducedGore()
        {
            return _hasExplicitReducedGoreOverride
                ? _explicitReducedGoreOverride
                : CoopGoreSettings.ReducedGoreEnabled;
        }

        private void OnReducedGoreChanged(bool reducedGore)
        {
            _hasExplicitReducedGoreOverride = true;
            _explicitReducedGoreOverride = reducedGore;
            if (IsActivated)
                RefreshDismemberVisuals(reducedGore);
        }

        private void SubscribeGoreSettings()
        {
            if (_isGoreSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged += OnReducedGoreChanged;
            _isGoreSubscribed = true;
        }

        private void UnsubscribeGoreSettings()
        {
            if (!_isGoreSubscribed)
                return;

            CoopGoreSettings.ReducedGoreChanged -= OnReducedGoreChanged;
            _isGoreSubscribed = false;
        }

        private void EnsurePropertyBlocks()
        {
            if (_bodyMpb == null) _bodyMpb = new MaterialPropertyBlock();
            if (_eyeMpb == null) _eyeMpb = new MaterialPropertyBlock();
            if (_signifierMpb == null) _signifierMpb = new MaterialPropertyBlock();
        }

        private static void EnsureSharedMaterials(CoopPolygonThemeCatalog catalog)
        {
            if (_cachedUrpLitShader == null)
            {
                _cachedUrpLitShader = Shader.Find("Universal Render Pipeline/Lit");
                if (_cachedUrpLitShader == null && GraphicsSettings.currentRenderPipeline != null)
                    _cachedUrpLitShader = GraphicsSettings.currentRenderPipeline.defaultShader;
                if (_cachedUrpLitShader == null)
                    _cachedUrpLitShader = Shader.Find("Universal Render Pipeline/Unlit");
                if (_cachedUrpLitShader == null)
                    _cachedUrpLitShader = Shader.Find("Standard");
            }

            if (_sharedBodyMat == null)
                _sharedBodyMat = CreateSharedLitMaterial(catalog, Color.white, 0.20f, enableEmission: false);
            if (_sharedEyeMat == null)
                _sharedEyeMat = CreateSharedLitMaterial(catalog, DefaultEyeRedColor, 0.15f, enableEmission: true);
            if (_sharedSignifierMat == null)
                _sharedSignifierMat = CreateSharedLitMaterial(catalog, Color.white, 0.25f, enableEmission: true);
            if (_sharedStumpMat == null)
                _sharedStumpMat = CreateSharedLitMaterial(catalog, GoreStumpCrimsonColor, 0.35f, enableEmission: false);
        }

        private static Material CreateSharedLitMaterial(
            CoopPolygonThemeCatalog catalog,
            Color baseColor,
            float smoothness,
            bool enableEmission)
        {
            Material mat = catalog != null
                ? catalog.CreateRuntimeLitMaterial(baseColor, smoothness, enableEmission ? baseColor : (Color?)null)
                : new Material(_cachedUrpLitShader);

            mat.SetColor(BaseColorId, baseColor);
            if (mat.HasProperty(ColorId))
                mat.SetColor(ColorId, baseColor);
            if (mat.HasProperty(SmoothnessId))
                mat.SetFloat(SmoothnessId, smoothness);
            if (enableEmission)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, baseColor);
            }
            mat.hideFlags = HideFlags.HideAndDontSave;
            return mat;
        }

        private static float ResolveArchetypeScale(ZombieArchetype archetype)
        {
            switch (archetype)
            {
                case ZombieArchetype.Runner: return 0.94f;
                case ZombieArchetype.Howler: return 1.04f;
                case ZombieArchetype.ArmoredRiot: return 1.12f;
                case ZombieArchetype.Stalker: return 0.96f;
                case ZombieArchetype.SignalHusk: return 1.35f;
                default: return 1.00f;
            }
        }

        private static Color ResolveFallbackArchetypeColor(ZombieArchetype archetype)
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

        private static Color ResolveEyeColor(ZombieArchetype archetype)
        {
            switch (archetype)
            {
                case ZombieArchetype.Stalker: return StalkerCyanEyeColor;
                case ZombieArchetype.Runner: return RunnerAmberEyeColor;
                default: return DefaultEyeRedColor;
            }
        }

        private void PlayRemoteTelegraphSnarl()
        {
            if (_telegraphAudioSource == null)
            {
                var childGo = new GameObject("SFeel03_RemoteTelegraphAudio");
                childGo.transform.SetParent(transform, false);
                _telegraphAudioSource = childGo.AddComponent<AudioSource>();
                _telegraphAudioSource.playOnAwake = false;
                _telegraphAudioSource.loop = false;
                _telegraphAudioSource.spatialBlend = 1.0f;
                _telegraphAudioSource.dopplerLevel = 0f;
                _telegraphAudioSource.minDistance = 1.5f;
                _telegraphAudioSource.maxDistance = 14.0f;
                _telegraphAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
            }

            AudioClip clip = CoopProceduralDamageSfx.GetZombieSnarlClip();
            if (clip != null)
            {
                _telegraphPitchSeed = _telegraphPitchSeed * 1664525u + 1013904223u;
                float u = (_telegraphPitchSeed & 0xFFFFu) / 65535f;
                _telegraphAudioSource.pitch = Mathf.Lerp(0.92f, 1.08f, u);
                _telegraphAudioSource.PlayOneShot(clip, 0.72f);
            }
        }

        private static void DestroyUnityObject(UnityEngine.Object obj, bool destroyImmediateInEditMode)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else if (destroyImmediateInEditMode)
                DestroyImmediate(obj);
        }
    }
}
