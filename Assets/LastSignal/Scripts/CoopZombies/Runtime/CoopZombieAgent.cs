using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Host-authoritative POLYGON-ready zombie runtime agent supporting time-sliced NavMesh pursuit,
    /// barricade plank tearing + window vaulting, separated hitboxes (incl. SignalHusk nodule),
    /// client snapshot interpolation, and zero-alloc Bridge adapter delegation (S013).
    /// </summary>
    public sealed class CoopZombieAgent : MonoBehaviour, ICoopZombieDriver
    {
        public const float BaseMeleeReachMeters = 1.75f;
        public const float MeleeAttackCooldownSeconds = 1.15f;
        private const float AgentStoppingDistanceMeters = 0.15f;
        private static readonly int BaseColorShaderId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorShaderId = Shader.PropertyToID("_EmissionColor");

        public int EntityId { get; private set; }
        public ZombieArchetype Archetype { get; private set; }
        public float MaxHealth { get; private set; }
        public float CurrentHealth { get; private set; }
        public float MoveSpeed { get; private set; }
        public int ContactDamage { get; private set; }
        public bool IsDead { get; private set; }
        public bool IsStaggered => _staggerTimer > 0f;
        public float StaggerRemainingSeconds => _staggerTimer;

        public float CurrentHp => CurrentHealth;
        public bool IsAlive => !IsDead;
        public bool IsHostAuthority { get; private set; } = true;
        public int TimeSliceBucket => WaveDirectorDomain.GetAiTimeSliceBucket(EntityId);
        public ZombieAnimState CurrentAnimState { get; private set; } = ZombieAnimState.Idle;
        public CoopZombieLocomotionPhase LocomotionPhase { get; private set; } = CoopZombieLocomotionPhase.Idle;
        public bool IsCrawler { get; private set; }
        public bool CanConvertToCrawler => _dismemberState.CanConvertToCrawler;
        public byte DismemberMask { get; private set; }
        public bool WasHeadPopped { get; private set; }
        public DismemberHitOutcome LastHitOutcome { get; private set; }
        public float EffectiveMoveSpeedMeters => EffectiveMoveSpeed();
        public float EffectiveMeleeReachMeters => _dismemberState.GetEffectiveMeleeReach(BaseMeleeReachMeters);
        public bool IsNavMeshAgentEnabled => _navAgent != null && _navAgent.enabled;
        public bool IsTelegraphingSpecial => CurrentAnimState == ZombieAnimState.SpecialTelegraph;
        public CoopArchetypeBehaviors ArchetypeBehaviors => _archetypeBehaviors;
        public CoopSignalHuskBossController BossController => _bossController;
        public CoopZombieDeathCollapseDriver DeathCollapseDriver => _deathCollapseDriver;
        public CoopZombieHitFlinchDriver HitFlinchDriver => _hitFlinchDriver;
        public CoopZombieHitReactionPresenter HitReactionPresenter => _hitReactionPresenter;
        public CoopZombieHitReactionController LocationalHitReactionController => _locationalHitReactionController;
        public CoopVisceralGoreController VisceralGoreController => _visceralGoreController;
        public CoopOrganicDismembermentController OrganicDismembermentController => _organicDismembermentController;
        public CoopRegionalRagdollController RegionalRagdollController => _regionalRagdollController;
        public CoopZombieCrawlerTransition CrawlerTransition => _crawlerTransition;
        public CoopDismembermentNetSync DismembermentNetSync => _dismembermentNetSync;
        public CoopZombieActiveRagdollBridge ActiveRagdollBridge => _activeRagdollBridge;
        public bool UseCorpsePool { get; set; } = true;
        public CoopZombieKineticMechanics KineticMechanics => _kineticMechanics;
        public ITacticalAiBrain TacticalBrain => _tacticalBrain;
        public void SetTacticalAiBrain(ITacticalAiBrain brain) => _tacticalBrain = brain;
        public byte BossNodulesBroken => _bossController != null ? _bossController.BrokenNoduleCount : (byte)0;
        public int TargetPlayerSlot { get; private set; }
        public int AttackTokensDeniedCount { get; private set; }
        public bool LastAttackTokenDenied => _lastAttackTokenDenied;
        public int MeleeHitsLandedCount { get; private set; }
        public int TelegraphSnarlCount { get; private set; }
        public int MeleeWhiffCount { get; private set; }
        public ZombieMeleePhase MeleeWindupPhase => _meleeWindupState.Phase;
        public AudioSource TelegraphAudioSource => _telegraphAudioSource;
        public ZombieMeleeArchetypeConfig ActiveMeleeConfig
        {
            get
            {
                ZombieMeleeArchetypeConfig baseCfg = ZombieMeleeArchetypeConfig.ForArchetype(Archetype, IsCrawler);
                float reachScale = BaseMeleeReachMeters > 0.01f
                    ? Mathf.Clamp(EffectiveMeleeReachMeters / BaseMeleeReachMeters, 0.5f, 1.25f)
                    : 1f;
                return new ZombieMeleeArchetypeConfig(
                    baseCfg.TriggerRangeMeters * reachScale,
                    baseCfg.WindupDurationSec,
                    baseCfg.MeleeReachMeters * reachScale,
                    baseCfg.RecoveryDurationSec);
            }
        }
        public bool IsFollowingDecoy { get; private set; }
        public int BarricadeTearCycleCount { get; private set; }
        public float BarricadeTearNormalizedProgress =>
            _barricade != null && LocomotionPhase == CoopZombieLocomotionPhase.TearBarricade
                ? Mathf.Clamp01(_visualTearTimer / Mathf.Max(0.05f, BalanceCatalog.BarricadeTearSecondsPerPlank))
                : 0f;
        public Vector3 ActiveBarricadePlankWorldPos =>
            _barricade != null
                ? _barricade.GetActivePlankWorldPosition(_match != null ? _match.GetBarricadePlanks(_barricade.SocketId) : BalanceCatalog.MaxBarricadePlanks)
                : transform.position + Vector3.up * 1.15f;

        public Vector3 BodyWorldCenter => transform.position + Vector3.up * (IsCrawler ? 0.32f : 0.90f);
        public Vector3 HeadWorldCenter => transform.position + Vector3.up * (IsCrawler ? 0.42f : 1.62f);

        public ZombieHitboxFrame CaptureLagCompHitboxFrame()
        {
            Vector3 pos = transform.position;
            ZombieHitboxFrame baseFrame = ZombieHitboxFrame.CreateFromTransform(
                EntityId,
                Archetype,
                new Vec3(pos.x, pos.y, pos.z),
                transform.eulerAngles.y,
                IsCrawler,
                DismemberMask);

            if (!_hitboxesCached || _cachedHitboxes == null)
                return baseFrame;

            Vec3 bodyCenter = baseFrame.BodyCenter;
            Vec3 headCenter = baseFrame.HeadCenter;
            Vec3 leftArmCenter = baseFrame.LeftArmCenter;
            Vec3 rightArmCenter = baseFrame.RightArmCenter;
            Vec3 leftLegCenter = baseFrame.LeftLegCenter;
            Vec3 rightLegCenter = baseFrame.RightLegCenter;
            Vec3 noduleCenter = baseFrame.BossNoduleCenter;
            bool hasNodule = baseFrame.HasBossNodule;

            for (int i = 0; i < _cachedHitboxes.Length; i++)
            {
                CoopZombieHitbox hb = _cachedHitboxes[i];
                if (hb == null)
                    continue;
                if (_cachedHitboxColliders != null && i < _cachedHitboxColliders.Length &&
                    _cachedHitboxColliders[i] != null && !_cachedHitboxColliders[i].enabled)
                    continue;

                Vector3 wp = hb.transform.position;
                var v = new Vec3(wp.x, wp.y, wp.z);
                switch (hb.Zone)
                {
                    case HitZoneKind.Head:
                        headCenter = v;
                        break;
                    case HitZoneKind.Torso:
                    case HitZoneKind.ArmorVest:
                        bodyCenter = v;
                        break;
                    case HitZoneKind.LeftArm:
                        leftArmCenter = v;
                        break;
                    case HitZoneKind.RightArm:
                        rightArmCenter = v;
                        break;
                    case HitZoneKind.LeftLeg:
                        leftLegCenter = v;
                        break;
                    case HitZoneKind.RightLeg:
                        rightLegCenter = v;
                        break;
                    case HitZoneKind.BossNodule:
                        noduleCenter = v;
                        hasNodule = true;
                        break;
                }
            }

            return new ZombieHitboxFrame(
                EntityId,
                Archetype,
                IsCrawler,
                DismemberMask,
                bodyCenter,
                baseFrame.BodyRadius,
                headCenter,
                baseFrame.HeadRadius,
                leftArmCenter,
                rightArmCenter,
                baseFrame.ArmRadius,
                leftLegCenter,
                rightLegCenter,
                baseFrame.LegRadius,
                hasNodule,
                noduleCenter,
                hasNodule ? Mathf.Max(0.24f, baseFrame.BossNoduleRadius) : 0f);
        }

        private readonly RaycastHit[] _steeringHitBuffer = new RaycastHit[4];
        private readonly CoopDismembermentState _dismemberState = new CoopDismembermentState();

        private CoopZombieMatchController _match;
        private CoopBarricadeWindow _barricade;
        private Transform _targetPlayer;
        private NavMeshAgent _navAgent;
        private ICoopZombieDriver _externalDriver;
        private ICoopZombieDriverBinder _externalBinder;
        private ICoopDismembermentBridge _dismemberBridge;
        private CoopArchetypeBehaviors _archetypeBehaviors;
        private CoopSignalHuskBossController _bossController;
        private ITacticalAiBrain _tacticalBrain;
        private CoopZombieDeathCollapseDriver _deathCollapseDriver;
        private CoopZombieHitFlinchDriver _hitFlinchDriver;
        private CoopZombieHitReactionPresenter _hitReactionPresenter;
        private CoopZombieHitReactionController _locationalHitReactionController;
        private CoopVisceralGoreController _visceralGoreController;
        private CoopOrganicDismembermentController _organicDismembermentController;
        private CoopRegionalRagdollController _regionalRagdollController;
        private CoopZombieCrawlerTransition _crawlerTransition;
        private CoopDismembermentNetSync _dismembermentNetSync;
        private CoopZombieActiveRagdollBridge _activeRagdollBridge;
        private CoopZombieEyeGlowController _eyeGlowController;
        private readonly CoopZombieKineticMechanics _kineticMechanics = new CoopZombieKineticMechanics();
        private Renderer[] _renderers;
        private Color[] _baseColors;
        private bool[] _initialRendererEnabled;
        private MaterialPropertyBlock _propBlock;
        private CoopZombieHitbox[] _cachedHitboxes;
        private Collider[] _cachedHitboxColliders;
        private Vector3[] _cachedHitboxLocalPositions;
        private Renderer[] _cachedHitboxRenderers;
        private Renderer[] _cachedHeadEyeRenderers;
        private bool _hitboxesCached;

        private bool _deathNotified;
        private bool _hasEnteredInterior;
        private float _barricadeTearTimer;
        private float _visualTearTimer;
        private float _vaultTimer;
        private Vector3 _vaultStartPos;
        private Vector3 _vaultEndPos;
        private float _attackCooldown;
        private float _hitFlashTimer;
        private float _slowTimer;
        private float _cryoShatterBonus;
        private float _burnTimer;
        private float _burnDps;
        private float _burnDamageAccumulator;
        private CoopPlayerController _burnAttacker;
        private bool _deadEyeWeakpointHighlighted;
        private float _staggerTimer;
        private float _electroStunTimer;
        private bool _electroStunVisualActive;

        public bool IsBurning => _burnTimer > 0f;
        public bool IsCryoSlowed => _slowTimer > 0f;
        public bool IsElectroStunned => !IsDead && _electroStunTimer > 0f;
        public float ElectroStunRemainingSeconds => IsElectroStunned ? _electroStunTimer : 0f;
        public bool IsArmorPermanentlyShattered => _archetypeBehaviors != null && _archetypeBehaviors.ArmorState.IsPermanentlyShattered;
        public bool HasEnteredArena => _hasEnteredInterior;
        public CoopBarricadeWindow AssignedBarricade => _barricade;
        private float _shoveDecayTimer;
        private Vector3 _shoveVelocity;
        private bool _suppressStandardRagdollInCommit;
        private float _strandedStuckSeconds;
        private Vector3 _strandedAnchorPos;
        private bool _lastAttackTokenDenied;
        private Vector3 _facingTarget;
        private bool _hasFacingTarget;
        private Vector3 _remoteTargetPos;
        private float _remoteTargetYaw;
        private bool _hasRemoteSnapshot;
        private float _partialPathSeconds;
        private float _debrisCooldown;
        private Vector3 _activeDecoyPos;
        private Vector3 _lastHeardDecoyPos;
        private float _lastHeardDecoyTime = float.NegativeInfinity;
        private bool _hasLastThreeOverride;
        private bool _lastThreeOverride;
        private readonly Material[] _ownedRuntimeMaterials = new Material[4];
        private int _ownedRuntimeMaterialCount;
        private ZombieMeleeWindupState _meleeWindupState;
        private AudioSource _telegraphAudioSource;
        private int _pendingWindupDamage;
        private float _pendingWindupKnockbackMps;
        private uint _telegraphPitchSeed = 7919u;
        private bool _hasDeferredDeathCollapse;
        private Vector3 _deferredDeathHitDir;
        private string _deferredDeathWeaponId;
        private bool _deferredDeathIsMelee;
        private float _deferredDeathDistToAttacker;
        private bool _deferredDeathWasHeadPopped;
        private CoopZombieBleedTrailEmitter _bleedTrailEmitter;

        public CoopZombieBleedTrailEmitter BleedTrailEmitter => _bleedTrailEmitter;

        private void Awake()
        {
            _navAgent = GetComponent<NavMeshAgent>();
            RefreshExternalDriverCache();
            EnsureTelegraphAudioSource();
        }

        private void OnDisable()
        {
            _electroStunTimer = 0f;
            if (_electroStunVisualActive)
                ApplyElectroStunVisual(false);
            _meleeWindupState.CancelAndReset();
            _pendingWindupDamage = 0;
            _pendingWindupKnockbackMps = 0f;
            ClearActiveTearStrain();
            _archetypeBehaviors?.CancelHowlerTelegraph();
            if (_match != null && _match.SpawnDirector != null)
                _match.SpawnDirector.UnregisterAgent(this);
        }

        private void OnDestroy()
        {
            if (_match != null && _match.SpawnDirector != null)
                _match.SpawnDirector.UnregisterAgent(this);

            for (int i = 0; i < _ownedRuntimeMaterialCount; i++)
            {
                Material mat = _ownedRuntimeMaterials[i];
                if (mat != null)
                {
                    if (Application.isPlaying)
                        Destroy(mat);
                    else
                        DestroyImmediate(mat);
                }
                _ownedRuntimeMaterials[i] = null;
            }
            _ownedRuntimeMaterialCount = 0;
        }

        private void TrackOwnedRuntimeMaterial(Material mat)
        {
            if (mat == null || _ownedRuntimeMaterialCount >= _ownedRuntimeMaterials.Length)
                return;

            for (int i = 0; i < _ownedRuntimeMaterialCount; i++)
            {
                if (ReferenceEquals(_ownedRuntimeMaterials[i], mat))
                    return;
            }

            _ownedRuntimeMaterials[_ownedRuntimeMaterialCount++] = mat;
        }

        public void SetTargetPlayerSlot(int playerSlot)
        {
            TargetPlayerSlot = Mathf.Clamp(playerSlot, 0, 3);
        }

        public void ResetMeleeAttackCooldown()
        {
            _attackCooldown = Mathf.Max(_attackCooldown, MeleeAttackCooldownSeconds);
        }

        public void NotifyHeardDecoyNoise(Vector3 noisePos, float radius)
        {
            if (IsDead || !NoiseDecoyDomainState.CanAttractArchetype(Archetype))
                return;

            _lastHeardDecoyPos = noisePos;
            _lastHeardDecoyTime = Time.time;
        }

        public void SetExternalDriver(ICoopZombieDriver driver)
        {
            _externalDriver = ReferenceEquals(driver, this) ? null : driver;
            _externalBinder = _externalDriver as ICoopZombieDriverBinder;
        }

        public void Initialize(
            int entityId,
            ZombieArchetype archetype,
            float maxHp,
            ZombieArchetypeSpec spec,
            CoopZombieMatchController match,
            CoopBarricadeWindow barricade,
            Transform targetPlayer,
            CoopPolygonThemeCatalog catalog,
            float initialCurrentHp = -1f)
        {
            EntityId = entityId;
            Archetype = archetype;
            MaxHealth = Mathf.Max(1f, maxHp);
            CurrentHealth = (initialCurrentHp > 0f && !float.IsNaN(initialCurrentHp) && !float.IsInfinity(initialCurrentHp))
                ? Mathf.Min(initialCurrentHp, MaxHealth)
                : MaxHealth;
            if (archetype == ZombieArchetype.Shambler && match != null)
                MoveSpeed = ArchetypeBleedProcEvaluator.ComputeShamblerMoveSpeed(match.CurrentWave, entityId);
            else
                MoveSpeed = spec != null ? spec.MoveSpeedMps : 1.8f;
            ContactDamage = spec != null ? spec.ContactDamage : 25;
            _match = match;
            _barricade = barricade;
            _targetPlayer = targetPlayer;
            TargetPlayerSlot = 0;

            IsDead = false;
            _deathNotified = false;
            IsCrawler = false;
            DismemberMask = 0;
            WasHeadPopped = false;
            LastHitOutcome = default;
            _dismemberState.Reset(archetype, MaxHealth);
            if (CurrentHealth < MaxHealth)
                _dismemberState.ApplyHit(HitZoneKind.Torso, MaxHealth - CurrentHealth, armorMitigated: false, wasHowlerTelegraphing: false);
            _hasEnteredInterior = barricade == null;
            _barricadeTearTimer = 0f;
            _visualTearTimer = 0f;
            BarricadeTearCycleCount = 0;
            _vaultTimer = 0f;
            _attackCooldown = 0f;
            _hitFlashTimer = 0f;
            _slowTimer = 0f;
            _cryoShatterBonus = 0f;
            _burnTimer = 0f;
            _burnDps = 0f;
            _burnDamageAccumulator = 0f;
            _burnAttacker = null;
            _deadEyeWeakpointHighlighted = false;
            _staggerTimer = 0f;
            _electroStunTimer = 0f;
            if (_electroStunVisualActive)
                ApplyElectroStunVisual(false);
            _shoveDecayTimer = 0f;
            _shoveVelocity = Vector3.zero;
            _strandedStuckSeconds = 0f;
            _strandedAnchorPos = transform.position;
            _lastAttackTokenDenied = false;
            AttackTokensDeniedCount = 0;
            MeleeHitsLandedCount = 0;
            TelegraphSnarlCount = 0;
            MeleeWhiffCount = 0;
            _meleeWindupState.CancelAndReset();
            _pendingWindupDamage = 0;
            _pendingWindupKnockbackMps = 0f;
            IsFollowingDecoy = false;
            _hasFacingTarget = false;
            _hasRemoteSnapshot = false;
            _partialPathSeconds = 0f;
            _debrisCooldown = 0f;
            _activeDecoyPos = Vector3.zero;
            _lastHeardDecoyPos = Vector3.zero;
            _lastHeardDecoyTime = float.NegativeInfinity;
            _hasLastThreeOverride = false;
            _lastThreeOverride = false;

            LocomotionPhase = barricade != null
                ? CoopZombieLocomotionPhase.ApproachWindow
                : CoopZombieLocomotionPhase.ChaseTarget;
            CurrentAnimState = ZombieAnimState.Idle;

            RefreshExternalDriverCache();
            EnsureVisualAndHitboxes(catalog);
            RestoreHitboxesForSpawn();

            if (_navAgent == null)
                _navAgent = GetComponent<NavMeshAgent>();
            if (_navAgent != null)
            {
                _navAgent.height = 1.8f;
                _navAgent.stoppingDistance = AgentStoppingDistanceMeters;
                _navAgent.avoidancePriority = 30 + ((entityId & 0x7FFFFFFF) % 41);
            }
            SetHostAuthority(IsHostAuthority);

            _propBlock = new MaterialPropertyBlock();
            Renderer[] rawRenderers = GetComponentsInChildren<Renderer>(true);
            int bodyCount = 0;
            for (int i = 0; i < rawRenderers.Length; i++)
            {
                if (!IsAuxiliaryNonBodyRenderer(rawRenderers[i]))
                    bodyCount++;
            }

            _renderers = new Renderer[bodyCount];
            _baseColors = new Color[bodyCount];
            _initialRendererEnabled = new bool[bodyCount];
            int writeIdx = 0;
            for (int i = 0; i < rawRenderers.Length; i++)
            {
                Renderer r = rawRenderers[i];
                if (IsAuxiliaryNonBodyRenderer(r))
                    continue;

                _renderers[writeIdx] = r;
                _initialRendererEnabled[writeIdx] = r.enabled;
                if (r.sharedMaterial != null && r.sharedMaterial.HasProperty(BaseColorShaderId))
                    _baseColors[writeIdx] = r.sharedMaterial.GetColor(BaseColorShaderId);
                else
                    _baseColors[writeIdx] = catalog != null ? catalog.GetZombieColor(archetype) : Color.green;
                writeIdx++;
            }

            if (archetype == ZombieArchetype.Stalker && CoopLightingController.Instance != null)
                SetEyeEmissiveContrastMultiplier(CoopLightingController.Instance.CurrentStalkerEyeMultiplier);

            if (_externalBinder != null)
            {
                _externalBinder.BindAgentContext(this, match, barricade, targetPlayer, catalog);
                _externalBinder.ConfigureAuthority(IsHostAuthority);
            }

            if (_dismemberBridge != null)
            {
                _dismemberBridge.BindAgent(this, _match, catalog);
                _dismemberBridge.ResetForSpawn(archetype, MaxHealth);
            }

            if (_archetypeBehaviors == null)
                _archetypeBehaviors = GetComponent<CoopArchetypeBehaviors>() ?? gameObject.AddComponent<CoopArchetypeBehaviors>();
            _archetypeBehaviors.enabled = IsHostAuthority;
            _archetypeBehaviors.BindAndReset(this, _match, catalog, archetype, entityId);

            if (archetype == ZombieArchetype.SignalHusk)
            {
                if (_bossController == null)
                    _bossController = GetComponent<CoopSignalHuskBossController>() ?? gameObject.AddComponent<CoopSignalHuskBossController>();
                _bossController.enabled = IsHostAuthority;
                _bossController.BindAndReset(this, _match, catalog);
            }
            else if (_bossController != null)
            {
                _bossController.ResetForDespawn();
                _bossController.enabled = false;
            }

            if (_deathCollapseDriver == null)
                _deathCollapseDriver = GetComponent<CoopZombieDeathCollapseDriver>() ?? gameObject.AddComponent<CoopZombieDeathCollapseDriver>();
            _deathCollapseDriver.ResetStateOnly();
            _deathCollapseDriver.CacheAnimator();
            if (_hitFlinchDriver == null)
                _hitFlinchDriver = GetComponent<CoopZombieHitFlinchDriver>() ?? gameObject.AddComponent<CoopZombieHitFlinchDriver>();
            _hitFlinchDriver.RebindVisualRoot();
            _hitFlinchDriver.ResetForPool();
            _hitReactionPresenter = GetComponent<CoopZombieHitReactionPresenter>() ?? gameObject.AddComponent<CoopZombieHitReactionPresenter>();
            _hitReactionPresenter.RebindRig();
            _hitReactionPresenter.ResetVisualState();
            EnsureLocationalHitReactionController();
            _locationalHitReactionController.RebindRig();
            _locationalHitReactionController.ConfigureArchetype(archetype, IsCrawler);
            _locationalHitReactionController.ResetReaction();
            EnsureVisceralGoreController();
            _visceralGoreController.RebindHeadAndNeck();
            _visceralGoreController.ResetForPool();
            EnsureOrganicDismembermentController();
            _organicDismembermentController.RebindRig();
            _organicDismembermentController.ConfigureArchetype(archetype, IsCrawler);
            _organicDismembermentController.ResetForPool();
            EnsureGore02Controllers();
            _hasDeferredDeathCollapse = false;
            _regionalRagdollController?.ResetForPool();
            _crawlerTransition?.ResetForPool();
            _dismembermentNetSync?.ResetForPool();
            _activeRagdollBridge = GetComponent<CoopZombieActiveRagdollBridge>() ?? gameObject.AddComponent<CoopZombieActiveRagdollBridge>();
            _activeRagdollBridge.ResetForPool();
            _eyeGlowController = GetComponent<CoopZombieEyeGlowController>() ?? gameObject.AddComponent<CoopZombieEyeGlowController>();
            float eyeMult = archetype == ZombieArchetype.Stalker && CoopLightingController.Instance != null
                ? CoopLightingController.Instance.CurrentStalkerEyeMultiplier
                : 1f;
            _eyeGlowController.ConfigureForArchetype(archetype, eyeMult);
            _eyeGlowController.ResetForRespawn();
            _kineticMechanics.Reset();
            EnsureBleedTrailEmitter().ResetTrail(transform.position);

            _externalDriver?.InitializeSpawn(entityId, archetype, MaxHealth, MoveSpeed, transform.position);

            if (_match != null && _match.SpawnDirector != null)
                _match.SpawnDirector.RegisterAgent(this);
        }

        public void InitializeSpawn(int entityId, ZombieArchetype archetype, float maxHp, float moveSpeed, Vector3 spawnPosition)
        {
            EntityId = entityId;
            Archetype = archetype;
            MaxHealth = Mathf.Max(1f, maxHp);
            CurrentHealth = MaxHealth;
            MoveSpeed = moveSpeed;
            IsDead = false;
            _deathNotified = false;
            IsCrawler = false;
            DismemberMask = 0;
            WasHeadPopped = false;
            LastHitOutcome = default;
            _dismemberState.Reset(archetype, MaxHealth);
            _barricadeTearTimer = 0f;
            _visualTearTimer = 0f;
            BarricadeTearCycleCount = 0;
            _vaultTimer = 0f;
            _attackCooldown = 0f;
            _slowTimer = 0f;
            _cryoShatterBonus = 0f;
            _burnTimer = 0f;
            _burnDps = 0f;
            _burnDamageAccumulator = 0f;
            _burnAttacker = null;
            _deadEyeWeakpointHighlighted = false;
            _staggerTimer = 0f;
            _electroStunTimer = 0f;
            if (_electroStunVisualActive)
                ApplyElectroStunVisual(false);
            _shoveDecayTimer = 0f;
            _shoveVelocity = Vector3.zero;
            _strandedStuckSeconds = 0f;
            _strandedAnchorPos = spawnPosition;
            _lastAttackTokenDenied = false;
            AttackTokensDeniedCount = 0;
            MeleeHitsLandedCount = 0;
            TelegraphSnarlCount = 0;
            MeleeWhiffCount = 0;
            _meleeWindupState.CancelAndReset();
            _pendingWindupDamage = 0;
            _pendingWindupKnockbackMps = 0f;
            IsFollowingDecoy = false;
            TargetPlayerSlot = 0;
            _partialPathSeconds = 0f;
            _debrisCooldown = 0f;
            _activeDecoyPos = Vector3.zero;
            _lastHeardDecoyPos = Vector3.zero;
            _lastHeardDecoyTime = float.NegativeInfinity;
            _hasLastThreeOverride = false;
            _lastThreeOverride = false;
            transform.position = spawnPosition;
            LocomotionPhase = _barricade != null
                ? CoopZombieLocomotionPhase.ApproachWindow
                : CoopZombieLocomotionPhase.ChaseTarget;
            CurrentAnimState = ZombieAnimState.Idle;

            RestoreHitboxesForSpawn();
            if (_navAgent != null)
            {
                _navAgent.height = 1.8f;
                _navAgent.stoppingDistance = AgentStoppingDistanceMeters;
                _navAgent.avoidancePriority = 30 + ((entityId & 0x7FFFFFFF) % 41);
            }
            _dismemberBridge?.ResetForSpawn(archetype, MaxHealth);
            _archetypeBehaviors?.BindAndReset(this, _match, null, archetype, entityId);
            if (archetype == ZombieArchetype.SignalHusk)
                _bossController?.BindAndReset(this, _match, null);
            if (_eyeGlowController == null)
                _eyeGlowController = GetComponent<CoopZombieEyeGlowController>() ?? gameObject.AddComponent<CoopZombieEyeGlowController>();
            float eyeMult = archetype == ZombieArchetype.Stalker && CoopLightingController.Instance != null
                ? CoopLightingController.Instance.CurrentStalkerEyeMultiplier
                : 1f;
            _eyeGlowController.ConfigureForArchetype(archetype, eyeMult);
            _eyeGlowController.ResetForRespawn();
            EnsureLocationalHitReactionController();
            _locationalHitReactionController.RebindRig();
            _locationalHitReactionController.ConfigureArchetype(archetype, IsCrawler);
            _locationalHitReactionController.ResetReaction();
            EnsureVisceralGoreController();
            _visceralGoreController.RebindHeadAndNeck();
            _visceralGoreController.ResetForPool();
            EnsureOrganicDismembermentController();
            _organicDismembermentController.RebindRig();
            _organicDismembermentController.ConfigureArchetype(archetype, IsCrawler);
            _organicDismembermentController.ResetForPool();
            EnsureGore02Controllers();
            _hasDeferredDeathCollapse = false;
            _regionalRagdollController?.ResetForPool();
            _crawlerTransition?.ResetForPool();
            _dismembermentNetSync?.ResetForPool();
            EnsureBleedTrailEmitter().ResetTrail(spawnPosition);
            _externalDriver?.InitializeSpawn(entityId, archetype, MaxHealth, MoveSpeed, spawnPosition);
        }

        public void SetHostAuthority(bool isHost)
        {
            IsHostAuthority = isHost;

            if (_navAgent == null)
                _navAgent = GetComponent<NavMeshAgent>();

            if (!isHost)
            {
                if (_navAgent != null)
                    _navAgent.enabled = false;
                if (_archetypeBehaviors != null)
                    _archetypeBehaviors.enabled = false;
                if (_bossController != null)
                    _bossController.enabled = false;
                _externalBinder?.ConfigureAuthority(false);
                return;
            }

            if (_archetypeBehaviors != null && !_archetypeBehaviors.enabled)
                _archetypeBehaviors.enabled = true;
            if (_bossController != null && Archetype == ZombieArchetype.SignalHusk && !_bossController.enabled)
                _bossController.enabled = true;

            if (_navAgent != null && !IsDead && LocomotionPhase != CoopZombieLocomotionPhase.VaultWindow)
            {
                if (!_navAgent.enabled)
                    _navAgent.enabled = true;

                if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
                {
                    if (!_navAgent.isOnNavMesh || (transform.position - navHit.position).sqrMagnitude > 0.01f)
                        _navAgent.Warp(navHit.position);
                }

                _navAgent.avoidancePriority = 30 + ((EntityId & 0x7FFFFFFF) % 41);
                _navAgent.stoppingDistance = AgentStoppingDistanceMeters;
                _navAgent.speed = EffectiveMoveSpeed();
            }

            _externalBinder?.ConfigureAuthority(true);
        }

        public void TickHostSimulation(float deltaTime, Vector3 targetPosition, bool hasValidTarget)
        {
            ExecuteTimeSlicedHostTick(deltaTime, targetPosition, hasValidTarget);
        }

        public void StepTimeSliced(float sliceDt, Vector3 targetPosition, bool hasValidTarget, bool targetPlayerIsDowned = false)
        {
            ExecuteTimeSlicedHostTickInternal(sliceDt, targetPosition, hasValidTarget, targetPlayerIsDowned);
        }

        public void StepTimeSliced(float sliceDt, ReadOnlySpan<PlayerTargetCandidate> players, bool lastThreeActive)
        {
            _hasLastThreeOverride = true;
            _lastThreeOverride = lastThreeActive;

            if (players.Length == 0)
            {
                ExecuteTimeSlicedHostTickInternal(sliceDt, transform.position, hasValidTarget: false, targetPlayerIsDowned: false);
                return;
            }

            Vec3 zombiePos = new Vec3(transform.position.x, transform.position.y, transform.position.z);
            int idx = DownedPlayerThreatEvaluator.SelectBestTargetIndex(zombiePos, players);
            if (idx < 0)
            {
                ExecuteTimeSlicedHostTickInternal(sliceDt, transform.position, hasValidTarget: false, targetPlayerIsDowned: false);
                return;
            }

            ref readonly PlayerTargetCandidate chosen = ref players[idx];
            SetTargetPlayerSlot(chosen.PlayerId.Slot - 1);
            Vector3 targetPos = new Vector3(chosen.Position.X, chosen.Position.Y, chosen.Position.Z);
            ExecuteTimeSlicedHostTickInternal(sliceDt, targetPos, hasValidTarget: chosen.IsAlive, targetPlayerIsDowned: chosen.IsDowned);
        }

        public void ExecuteTimeSlicedHostTick(float sliceDt, Vector3 targetPosition, bool hasValidTarget)
        {
            ExecuteTimeSlicedHostTickInternal(sliceDt, targetPosition, hasValidTarget, targetPlayerIsDowned: false);
        }

        public void ExecuteTimeSlicedHostTick(float sliceDt, Vector3 targetPosition, bool hasValidTarget, bool targetPlayerIsDowned)
        {
            ExecuteTimeSlicedHostTickInternal(sliceDt, targetPosition, hasValidTarget, targetPlayerIsDowned);
        }

        private void ExecuteTimeSlicedHostTickInternal(float sliceDt, Vector3 targetPosition, bool hasValidTarget, bool targetPlayerIsDowned)
        {
            if (!IsHostAuthority || IsDead || sliceDt <= 0f)
                return;

            if (_attackCooldown > 0f)
                _attackCooldown = Mathf.Max(0f, _attackCooldown - sliceDt);

            if (_debrisCooldown > 0f)
                _debrisCooldown = Mathf.Max(0f, _debrisCooldown - sliceDt);

            float effectiveSpeed = EffectiveMoveSpeed();

            if (IsStaggered)
            {
                IsFollowingDecoy = false;
                _partialPathSeconds = 0f;
                LocomotionPhase = CoopZombieLocomotionPhase.Staggered;
                CurrentAnimState = ZombieAnimState.Stagger;
                StopNavAgentOnSlice();
                ForwardLocomotionToExternal(sliceDt, targetPosition, hasValidTarget, 0f);
                return;
            }

            if (LocomotionPhase == CoopZombieLocomotionPhase.VaultWindow)
            {
                IsFollowingDecoy = false;
                _partialPathSeconds = 0f;
                CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Walk;
                ForwardLocomotionToExternal(sliceDt, targetPosition, hasValidTarget, effectiveSpeed);
                return;
            }

            if (!_hasEnteredInterior && _barricade != null)
            {
                IsFollowingDecoy = false;
                _partialPathSeconds = 0f;
                TickBarricadeStateOnSlice(sliceDt, effectiveSpeed);
                ForwardLocomotionToExternal(sliceDt, targetPosition, hasValidTarget, effectiveSpeed);
                return;
            }

            bool wasFollowingDecoy = IsFollowingDecoy || LocomotionPhase == CoopZombieLocomotionPhase.InvestigateDecoy;
            bool runnerVaultingCover = _archetypeBehaviors != null && _archetypeBehaviors.IsRunnerVaultingCover;
            CoopWaveSpawnDirector spawnDirector = _match != null ? _match.SpawnDirector : null;
            if (!runnerVaultingCover && spawnDirector != null && spawnDirector.TryGetNearestActiveDecoy(transform.position, Archetype, out Vector3 decoyPos))
            {
                if (LocomotionPhase == CoopZombieLocomotionPhase.SpecialTelegraph)
                    _archetypeBehaviors?.CancelHowlerTelegraph();

                IsFollowingDecoy = true;
                _activeDecoyPos = decoyPos;
                _partialPathSeconds = 0f;
                LocomotionPhase = CoopZombieLocomotionPhase.InvestigateDecoy;

                float angle = EntityId * 2.399963f;
                int idAbs = EntityId == int.MinValue ? 0 : Mathf.Abs(EntityId);
                float ringDist = 1.25f + (idAbs % 3) * 0.45f;
                float distToDecoy = HorizontalDistance(transform.position, decoyPos);

                if (distToDecoy <= ringDist + 0.45f)
                {
                    _facingTarget = decoyPos;
                    _hasFacingTarget = true;
                    CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Idle;
                    if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                    {
                        _navAgent.isStopped = true;
                        _navAgent.velocity = Vector3.zero;
                    }
                    ForwardLocomotionToExternal(sliceDt, decoyPos, true, 0f);
                    return;
                }

                Vector3 standPos = decoyPos + new Vector3(Mathf.Cos(angle) * ringDist, 0f, Mathf.Sin(angle) * ringDist);
                Vector3 navStandPos = NavMesh.SamplePosition(standPos, out NavMeshHit ringHit, 1.5f, NavMesh.AllAreas)
                    ? ringHit.position
                    : decoyPos;
                CurrentAnimState = ResolveLocomotionAnimState(effectiveSpeed);
                MoveTowardOnSlice(navStandPos, effectiveSpeed, sliceDt);
                ForwardLocomotionToExternal(sliceDt, decoyPos, true, effectiveSpeed);
                return;
            }

            IsFollowingDecoy = false;
            if (wasFollowingDecoy && _navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh && _navAgent.isStopped)
                _navAgent.isStopped = false;

            if (!hasValidTarget || targetPlayerIsDowned)
            {
                _partialPathSeconds = 0f;
                LocomotionPhase = CoopZombieLocomotionPhase.Idle;
                CurrentAnimState = ZombieAnimState.Idle;
                StopNavAgentOnSlice();
                ForwardLocomotionToExternal(sliceDt, targetPosition, false, 0f);
                return;
            }

            Vector3 steeringDestination = targetPosition;
            float distToTarget = HorizontalDistance(transform.position, targetPosition);
            var ctx = new ZombieContext(
                EntityId,
                Archetype,
                new Vec3(transform.position.x, transform.position.y, transform.position.z),
                new Vec3(targetPosition.x, targetPosition.y, targetPosition.z),
                distToTarget,
                hasLineOfSight: true,
                isAlive: !IsDead,
                isCrawler: IsCrawler,
                isStaggered: IsStaggered,
                hasEnteredInterior: _hasEnteredInterior,
                currentHealthRatio: MaxHealth > 0f ? CurrentHealth / MaxHealth : 1f,
                currentWave: _match != null ? _match.CurrentWave : 1,
                isBlackoutWave: _match != null && _match.IsBlackoutActive);

            if (_bossController != null && Archetype == ZombieArchetype.SignalHusk)
            {
                if (_bossController.TickTimeSliced(in ctx, sliceDt, _targetPlayer, hasValidTarget, out bool bossHolds))
                {
                    if (bossHolds)
                    {
                        _partialPathSeconds = 0f;
                        StopNavAgentOnSlice();
                        ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                        return;
                    }
                }
            }

            if (_archetypeBehaviors != null)
            {
                if (_archetypeBehaviors.TickTimeSliced(in ctx, sliceDt, _targetPlayer, hasValidTarget, ref steeringDestination, out bool archHolds))
                {
                    if (archHolds)
                    {
                        _partialPathSeconds = 0f;
                        StopNavAgentOnSlice();
                        ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                        return;
                    }
                }
            }

            if (_tacticalBrain != null && _tacticalBrain.TryTickTacticalBrain(this, in ctx, sliceDt, targetPosition, ref steeringDestination, out bool brainHolds) && brainHolds)
            {
                _partialPathSeconds = 0f;
                StopNavAgentOnSlice();
                ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                return;
            }

            if (_kineticMechanics.IsAttackCommitActive || _meleeWindupState.Phase == ZombieMeleePhase.Windup)
            {
                _partialPathSeconds = 0f;
                _kineticMechanics.CancelTurn();
                if (_kineticMechanics.HasPendingMeleeStrike || _meleeWindupState.Phase == ZombieMeleePhase.Windup)
                {
                    _facingTarget = targetPosition;
                    _hasFacingTarget = true;
                }
                StopNavAgentOnSlice();
                ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                return;
            }

            ZombieMeleeArchetypeConfig meleeCfg = ActiveMeleeConfig;
            float meleeTriggerRange = Mathf.Max(EffectiveMeleeReachMeters, meleeCfg.TriggerRangeMeters);
            if (distToTarget <= EffectiveMeleeReachMeters || (distToTarget <= meleeTriggerRange && _attackCooldown <= 0f))
            {
                _partialPathSeconds = 0f;
                _kineticMechanics.CancelTurn();
                _facingTarget = targetPosition;
                _hasFacingTarget = true;
                StopNavAgentOnSlice();

                if (_attackCooldown <= 0f && _meleeWindupState.Phase == ZombieMeleePhase.Idle)
                {
                    bool tokenGranted = _match == null || _match.TryAcquireZombieAttackToken(TargetPlayerSlot, Time.time);
                    if (tokenGranted)
                    {
                        _lastAttackTokenDenied = false;
                        bool closeKick = _kineticMechanics.ShouldTriggerCloseQuartersKick(Archetype, IsCrawler, distToTarget);
                        bool useHeavyKick = closeKick || CoopZombieKineticMechanics.ShouldTriggerHeavyKick(Archetype, IsCrawler, MeleeHitsLandedCount);
                        if (closeKick)
                            _kineticMechanics.MarkCloseQuartersKickUsed();
                        if (useHeavyKick)
                        {
                            CoopZombieKineticMechanics.GetKickProfile(Archetype, out float dmgMult, out float knockbackMps);
                            int kickDamage = Mathf.Max(ContactDamage, Mathf.RoundToInt(ContactDamage * dmgMult));
                            BeginMeleeWindup(in meleeCfg, distToTarget, kickDamage, knockbackMps, isKick: true);
                        }
                        else
                        {
                            BeginMeleeWindup(in meleeCfg, distToTarget, ContactDamage, 0f, isKick: false);
                        }
                    }
                    else
                    {
                        _lastAttackTokenDenied = true;
                        AttackTokensDeniedCount++;
                        LocomotionPhase = CoopZombieLocomotionPhase.Idle;
                        CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Idle;
                    }
                }
                else
                {
                    LocomotionPhase = CoopZombieLocomotionPhase.Idle;
                    CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Idle;
                }

                ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                return;
            }

            if (_attackCooldown <= 0f &&
                _meleeWindupState.Phase == ZombieMeleePhase.Idle &&
                _kineticMechanics.TryBeginRunningLunge(transform, targetPosition, IsCrawler, effectiveSpeed, distToTarget, EffectiveMeleeReachMeters))
            {
                bool tokenGranted = _match == null || _match.TryAcquireZombieAttackToken(TargetPlayerSlot, Time.time);
                if (tokenGranted)
                {
                    _lastAttackTokenDenied = false;
                    _facingTarget = targetPosition;
                    _hasFacingTarget = true;
                    StopNavAgentOnSlice();

                    bool useHeavyKick = CoopZombieKineticMechanics.ShouldTriggerHeavyKick(Archetype, IsCrawler, MeleeHitsLandedCount);
                    if (useHeavyKick)
                    {
                        CoopZombieKineticMechanics.GetKickProfile(Archetype, out float dmgMult, out float knockbackMps);
                        int kickDamage = Mathf.Max(ContactDamage, Mathf.RoundToInt(ContactDamage * dmgMult));
                        BeginMeleeWindup(in meleeCfg, distToTarget, kickDamage, knockbackMps, isKick: true);
                    }
                    else
                    {
                        BeginMeleeWindup(in meleeCfg, distToTarget, ContactDamage, 0f, isKick: false);
                    }

                    ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                    return;
                }
                else
                {
                    _kineticMechanics.CancelAttackCommit();
                    _lastAttackTokenDenied = true;
                    AttackTokensDeniedCount++;
                }
            }

            if (_kineticMechanics.IsTurning ||
                _kineticMechanics.TryBeginSharpTurn(transform, steeringDestination, IsCrawler, distToTarget, EffectiveMeleeReachMeters))
            {
                StopNavAgentOnSlice();
                LocomotionPhase = CoopZombieLocomotionPhase.Turn;
                CurrentAnimState = ZombieAnimState.Turn;
                ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                return;
            }

            LocomotionPhase = CoopZombieLocomotionPhase.ChaseTarget;
            CurrentAnimState = ResolveLocomotionAnimState(effectiveSpeed);
            MoveTowardOnSlice(steeringDestination, effectiveSpeed, sliceDt);

            bool canDebrisThrow = !IsCrawler &&
                                  !IsDead &&
                                  hasValidTarget &&
                                  !targetPlayerIsDowned &&
                                  _navAgent != null &&
                                  _navAgent.enabled &&
                                  _navAgent.isOnNavMesh &&
                                  !_navAgent.pathPending &&
                                  _navAgent.pathStatus == NavMeshPathStatus.PathPartial &&
                                  distToTarget <= 14.0f &&
                                  (targetPosition.y - transform.position.y) >= 0.85f;
            if (canDebrisThrow)
            {
                _partialPathSeconds += sliceDt;
                if (_partialPathSeconds >= 3.0f && _debrisCooldown <= 0f)
                {
                    bool tokenGranted = _match == null || _match.TryAcquireZombieAttackToken(TargetPlayerSlot, Time.time);
                    if (tokenGranted)
                    {
                        _lastAttackTokenDenied = false;
                        _debrisCooldown = 2.0f;
                        _facingTarget = targetPosition;
                        _hasFacingTarget = true;
                        _match?.NotifyPlayerDamaged(15, transform.position, Archetype);
                    }
                    else
                    {
                        _lastAttackTokenDenied = true;
                        AttackTokensDeniedCount++;
                    }
                }
            }
            else if (_navAgent == null || !_navAgent.pathPending)
            {
                _partialPathSeconds = 0f;
            }

            ForwardLocomotionToExternal(sliceDt, targetPosition, true, effectiveSpeed);
        }

        private void Update()
        {
            if (IsDead)
                return;

            float dt = Time.deltaTime;

            if (_slowTimer > 0f)
            {
                _slowTimer = Mathf.Max(0f, _slowTimer - dt);
                if (_slowTimer <= 0f)
                    _cryoShatterBonus = 0f;
            }

            if (_burnTimer > 0f)
            {
                float step = Mathf.Min(dt, _burnTimer);
                _burnTimer = Mathf.Max(0f, _burnTimer - dt);
                _burnDamageAccumulator += _burnDps * step;
                if (_burnDamageAccumulator >= 1f)
                {
                    int wholeBurn = Mathf.FloorToInt(_burnDamageAccumulator);
                    _burnDamageAccumulator -= wholeBurn;
                    CommitDamageInternal(
                        wholeBurn,
                        HitZoneKind.Torso,
                        isHeadshot: false,
                        isMelee: false,
                        AmmoModType.None,
                        _burnAttacker,
                        notifyExternalBinder: false,
                        hitPoint: BodyWorldCenter,
                        hitDirection: Vector3.up,
                        hasExplicitHitVectors: true,
                        out bool killedByBurn,
                        out _);
                    if (killedByBurn)
                        return;
                }
            }

            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= dt;
                ApplyHitFlash(_hitFlashTimer > 0f);
            }

            if (_electroStunTimer > 0f)
            {
                _electroStunTimer = Mathf.Max(0f, _electroStunTimer - dt);
                if (_electroStunTimer <= 0f && _electroStunVisualActive)
                    ApplyElectroStunVisual(false);
            }

            if (!IsHostAuthority)
            {
                if (_hasRemoteSnapshot)
                {
                    float blend = Mathf.Min(1f, dt * 15f);
                    transform.position = Vector3.Lerp(transform.position, _remoteTargetPos, blend);
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _remoteTargetYaw, 0f), blend);
                    TickBleedTrail(dt);
                }
                return;
            }

            _kineticMechanics.TickTimers(dt);

            if (_staggerTimer > 0f)
            {
                _kineticMechanics.CancelAttackCommit();
                _meleeWindupState.CancelAndReset();
                _pendingWindupDamage = 0;
                _pendingWindupKnockbackMps = 0f;
                _staggerTimer = Mathf.Max(0f, _staggerTimer - dt);
                TickShoveDisplacement(dt);
                _bossController?.TickFrameUpdate(dt);
                if (_staggerTimer <= 0f && LocomotionPhase == CoopZombieLocomotionPhase.Staggered)
                {
                    LocomotionPhase = (!_hasEnteredInterior && _barricade != null)
                        ? CoopZombieLocomotionPhase.ApproachWindow
                        : CoopZombieLocomotionPhase.ChaseTarget;
                    CurrentAnimState = ResolveLocomotionAnimState(EffectiveMoveSpeed());
                    if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                        _navAgent.isStopped = false;
                }
                return;
            }

            if (LocomotionPhase != CoopZombieLocomotionPhase.VaultWindow &&
                _kineticMechanics.TickLungeDisplacement(dt, out Vector3 lungeStep))
            {
                ApplyLungeDisplacement(lungeStep);
            }

            if (LocomotionPhase != CoopZombieLocomotionPhase.VaultWindow &&
                _meleeWindupState.Phase != ZombieMeleePhase.Idle)
            {
                float dist = _targetPlayer != null ? HorizontalDistance(transform.position, _targetPlayer.position) : 0f;
                PlayerMatchLedger targetLedger = _match != null ? _match.GetLocalLedger() : null;
                bool targetAlive = targetLedger == null || (!targetLedger.IsDowned && !targetLedger.IsDead);
                StepMeleeWindupInternal(dist, targetAlive, dt);
            }

            if (LocomotionPhase != CoopZombieLocomotionPhase.VaultWindow &&
                _kineticMechanics.TickPendingMeleeStrike(dt, out int strikeDamage, out float strikeKnockback, out _))
            {
                bool inRange = _targetPlayer == null ||
                               HorizontalDistance(transform.position, _targetPlayer.position) <=
                               EffectiveMeleeReachMeters + CoopZombieKineticMechanics.MeleeImpactRangeGraceMeters;
                if (inRange)
                {
                    MeleeHitsLandedCount++;
                    _match?.NotifyPlayerDamaged(strikeDamage, transform.position, Archetype, strikeKnockback);
                    Vector3 hitDir = _targetPlayer != null ? (_targetPlayer.position - transform.position) : transform.forward;
                    CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.ZombieHeavyHit, transform.position, hitDir);
                }
            }

            if ((LocomotionPhase == CoopZombieLocomotionPhase.AttackSwing ||
                 LocomotionPhase == CoopZombieLocomotionPhase.KickAttack) &&
                !_kineticMechanics.IsAttackCommitActive)
            {
                LocomotionPhase = (!_hasEnteredInterior && _barricade != null)
                    ? CoopZombieLocomotionPhase.ApproachWindow
                    : CoopZombieLocomotionPhase.ChaseTarget;
                CurrentAnimState = ResolveLocomotionAnimState(EffectiveMoveSpeed());
                if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                    _navAgent.isStopped = false;
                _externalBinder?.SetLocomotionState(LocomotionPhase, EffectiveMoveSpeed(), IsCrawler);
            }

            if (LocomotionPhase == CoopZombieLocomotionPhase.VaultWindow)
            {
                _vaultTimer += dt;
                float duration = Mathf.Max(0.05f, BalanceCatalog.BarricadeVaultDurationSeconds);
                float t = Mathf.Clamp01(_vaultTimer / duration);
                Vector3 pos = Vector3.Lerp(_vaultStartPos, _vaultEndPos, t);
                pos.y += 0.52f * Mathf.Sin(t * Mathf.PI);
                transform.position = pos;
                FacePoint(_vaultEndPos, dt);

                if (t >= 1f)
                    FinishVaultWindow();
                return;
            }

            if (_kineticMechanics.IsTurning)
            {
                bool stillTurning = _kineticMechanics.TickTurnRotation(transform, dt);
                if (!stillTurning && LocomotionPhase == CoopZombieLocomotionPhase.Turn)
                {
                    LocomotionPhase = (!_hasEnteredInterior && _barricade != null)
                        ? CoopZombieLocomotionPhase.ApproachWindow
                        : CoopZombieLocomotionPhase.ChaseTarget;
                    CurrentAnimState = ResolveLocomotionAnimState(EffectiveMoveSpeed());
                    if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                        _navAgent.isStopped = false;
                }
                return;
            }

            if (LocomotionPhase == CoopZombieLocomotionPhase.TearBarricade && _barricade != null)
            {
                _visualTearTimer = Mathf.Min(BalanceCatalog.BarricadeTearSecondsPerPlank, _visualTearTimer + dt);
                int currentPlanks = _match != null ? _match.GetBarricadePlanks(_barricade.SocketId) : 0;
                _barricade.SetTearStrain(currentPlanks, BarricadeTearNormalizedProgress, transform.position);

                Vector3 idealStand = _barricade.transform.position - _barricade.transform.forward * 1.12f;
                idealStand.y = transform.position.y;
                if (HorizontalDistance(transform.position, idealStand) <= 1.65f)
                {
                    Vector3 aligned = Vector3.Lerp(transform.position, idealStand, Mathf.Min(1f, dt * 3.0f));
                    aligned.y = transform.position.y;
                    transform.position = aligned;
                }
            }

            if (_hasFacingTarget)
                FacePoint(_facingTarget, dt);

            _archetypeBehaviors?.TickFrameUpdate(dt);
            _bossController?.TickFrameUpdate(dt);
            TickBleedTrail(dt);
        }

        private void TickBarricadeStateOnSlice(float sliceDt, float effectiveSpeed)
        {
            Vector3 exterior = _barricade.ExteriorPosition;
            float distToBarricade = HorizontalDistance(transform.position, exterior);
            int planks = _match != null ? _match.GetBarricadePlanks(_barricade.SocketId) : 0;

            bool navStopped = _navAgent == null || !_navAgent.enabled || !_navAgent.isOnNavMesh ||
                              (!_navAgent.pathPending && _navAgent.velocity.sqrMagnitude < 0.01f);
            if (planks <= 0 && distToBarricade <= 2.10f && navStopped)
            {
                BeginVaultWindow();
                return;
            }

            float approachThreshold = LocomotionPhase == CoopZombieLocomotionPhase.TearBarricade ? 1.85f : 1.35f;
            if (distToBarricade > approachThreshold)
            {
                if (LocomotionPhase == CoopZombieLocomotionPhase.TearBarricade)
                    ClearActiveTearStrain();
                LocomotionPhase = CoopZombieLocomotionPhase.ApproachWindow;
                CurrentAnimState = ResolveLocomotionAnimState(effectiveSpeed);
                Vector3 navExterior = NavMesh.SamplePosition(exterior, out NavMeshHit extHit, 1.5f, NavMesh.AllAreas)
                    ? extHit.position
                    : exterior;
                MoveTowardOnSlice(navExterior, effectiveSpeed, sliceDt);
                return;
            }

            if (planks <= 0)
            {
                BeginVaultWindow();
                return;
            }

            if (LocomotionPhase != CoopZombieLocomotionPhase.TearBarricade)
                _visualTearTimer = _barricadeTearTimer;

            bool breachKick = CoopZombieKineticMechanics.ShouldUseBarricadeBreachKick(
                Archetype,
                IsCrawler,
                BarricadeTearCycleCount,
                _barricadeTearTimer,
                BalanceCatalog.BarricadeTearSecondsPerPlank,
                planks);
            LocomotionPhase = breachKick ? CoopZombieLocomotionPhase.KickAttack : CoopZombieLocomotionPhase.TearBarricade;
            CurrentAnimState = breachKick ? ZombieAnimState.KickAttack : ZombieAnimState.TearBarricade;
            _facingTarget = _barricade.InteriorPosition;
            _hasFacingTarget = true;
            StopNavAgentOnSlice();

            _barricadeTearTimer += sliceDt;
            if (_barricadeTearTimer >= BalanceCatalog.BarricadeTearSecondsPerPlank)
            {
                _barricadeTearTimer -= BalanceCatalog.BarricadeTearSecondsPerPlank;
                _visualTearTimer = 0f;
                BarricadeTearCycleCount++;
                if (_match != null)
                {
                    _match.DamageBarricade(_barricade.SocketId);
                    int remaining = _match.GetBarricadePlanks(_barricade.SocketId);
                    Vector3 plankPos = _barricade.GetActivePlankWorldPosition(remaining + 1);
                    _barricade.TriggerPlankTorn(remaining, transform.position);
                    _match.NotifyBarricadeTorn(plankPos);
                    if (remaining <= 0)
                        BeginVaultWindow();
                }
            }
        }

        private void ClearActiveTearStrain()
        {
            _visualTearTimer = 0f;
            _barricade?.ClearTearStrain();
        }

        private void BeginVaultWindow()
        {
            ClearActiveTearStrain();
            _barricade?.NotifyZombieVaultStarted(BalanceCatalog.BarricadeVaultDurationSeconds);
            LocomotionPhase = CoopZombieLocomotionPhase.VaultWindow;
            CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Walk;
            _vaultTimer = 0f;
            _vaultStartPos = transform.position;
            _vaultEndPos = _barricade != null ? _barricade.InteriorPosition : transform.position;
            _facingTarget = _vaultEndPos;
            _hasFacingTarget = true;

            if (_navAgent != null && _navAgent.enabled)
            {
                if (_navAgent.isOnNavMesh)
                    _navAgent.ResetPath();
                _navAgent.enabled = false;
            }
        }

        private void FinishVaultWindow()
        {
            transform.position = _vaultEndPos;
            _hasEnteredInterior = true;
            LocomotionPhase = CoopZombieLocomotionPhase.ChaseTarget;
            CurrentAnimState = ResolveLocomotionAnimState(EffectiveMoveSpeed());
            _strandedAnchorPos = transform.position;
            _strandedStuckSeconds = 0f;

            if (_navAgent != null && IsHostAuthority)
            {
                _navAgent.enabled = true;
                _navAgent.stoppingDistance = AgentStoppingDistanceMeters;
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
                    _navAgent.Warp(navHit.position);
                _navAgent.speed = EffectiveMoveSpeed();
            }
        }

        private void StopNavAgentOnSlice()
        {
            if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
            {
                _navAgent.isStopped = true;
                if (_navAgent.hasPath)
                    _navAgent.ResetPath();
            }
        }

        private void MoveTowardOnSlice(Vector3 destination, float speed, float sliceDt)
        {
            _facingTarget = destination;
            _hasFacingTarget = true;

            if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
            {
                if (_navAgent.isStopped)
                    _navAgent.isStopped = false;
                _navAgent.speed = speed;
                _navAgent.SetDestination(destination);
                return;
            }

            Vector3 toTarget = destination - transform.position;
            toTarget.y = 0f;
            float distSq = toTarget.sqrMagnitude;
            if (distSq < 0.0001f)
                return;

            float dist = Mathf.Sqrt(distSq);
            Vector3 dir = toTarget / dist;

            // Zero-alloc separation/wall slide steering on 10Hz fallback path.
            Vector3 probeOrigin = transform.position + Vector3.up * 0.9f;
            const int steeringMask = ~(1 << 2) & ~(1 << 29);
            int hitCount = Physics.RaycastNonAlloc(probeOrigin, dir, _steeringHitBuffer, 0.85f, steeringMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _steeringHitBuffer[i].collider;
                if (col == null || col.isTrigger)
                    continue;
                if (col.transform.root == transform.root)
                    continue;
                if (_targetPlayer != null && col.transform.root == _targetPlayer.root)
                    continue;
                if (col.TryGetComponent<CoopZombieHitbox>(out _) ||
                    col.TryGetComponent<CoopZombieAgent>(out _) ||
                    col.TryGetComponent<CoopPlayerController>(out _))
                    continue;

                Vector3 slide = Vector3.Cross(Vector3.up, _steeringHitBuffer[i].normal).normalized;
                if (Vector3.Dot(slide, dir) < 0f)
                    slide = -slide;
                dir = (dir * 0.25f + slide * 0.95f).normalized;
                break;
            }

            float step = Mathf.Min(dist, speed * sliceDt);
            Vector3 next = transform.position + dir * step;
            next.y = transform.position.y;
            transform.position = next;
        }

        public bool EvaluateStrandedSample(float sampleIntervalSeconds, Vector3 nearestLivingPlayerPos, bool hasLivingPlayer)
        {
            if (IsDead || !hasLivingPlayer)
            {
                _strandedStuckSeconds = 0f;
                _strandedAnchorPos = transform.position;
                return false;
            }

            if (LocomotionPhase == CoopZombieLocomotionPhase.ApproachWindow && _barricade != null)
            {
                int intactPlanks = _match != null ? _match.GetBarricadePlanks(_barricade.SocketId) : 0;
                if (intactPlanks > 0 && HorizontalDistance(transform.position, _barricade.ExteriorPosition) <= 3.5f)
                {
                    _strandedStuckSeconds = 0f;
                    _strandedAnchorPos = transform.position;
                    return false;
                }
            }

            if (LocomotionPhase == CoopZombieLocomotionPhase.InvestigateDecoy &&
                IsFollowingDecoy &&
                HorizontalDistance(transform.position, _activeDecoyPos) <= 2.75f)
            {
                _strandedStuckSeconds = 0f;
                _strandedAnchorPos = transform.position;
                return false;
            }

            bool eligiblePhase = LocomotionPhase == CoopZombieLocomotionPhase.ChaseTarget ||
                                 LocomotionPhase == CoopZombieLocomotionPhase.ApproachWindow ||
                                 LocomotionPhase == CoopZombieLocomotionPhase.InvestigateDecoy;
            if (!eligiblePhase)
            {
                _strandedStuckSeconds = 0f;
                _strandedAnchorPos = transform.position;
                return false;
            }

            float disp = HorizontalDistance(transform.position, _strandedAnchorPos);
            if (disp >= BalanceCatalog.StrandedMinDisplacementMeters)
            {
                _strandedStuckSeconds = 0f;
                _strandedAnchorPos = transform.position;
            }
            else
            {
                _strandedStuckSeconds += sampleIntervalSeconds;
            }

            float distToPlayer = HorizontalDistance(transform.position, nearestLivingPlayerPos);

            return StrandedZombieEvaluator.ShouldRequeue(
                distToPlayer,
                disp,
                _strandedStuckSeconds,
                !IsDead,
                IsCrawler);
        }

        public void RestorePreservedDismemberState(byte dismemberMask, bool isCrawler, byte bossNodulesBroken = 0)
        {
            byte newlySevered = _dismemberState.ApplyRemoteSnapshotMask(dismemberMask, IsDead, out _);
            _dismemberState.ForceCrawlerState(isCrawler);
            DismemberMask = _dismemberState.DismemberMask;
            IsCrawler = !IsDead && CanConvertToCrawler && (isCrawler || _dismemberState.IsCrawler);
            WasHeadPopped = _dismemberState.IsHeadPopped;

            if (newlySevered != DismemberFlags.None)
                DisableHitboxesForSeverFlag(newlySevered);

            _bossController?.RestoreBrokenNodulesForRespawn(bossNodulesBroken);

            if (_navAgent != null)
            {
                _navAgent.height = IsCrawler ? 0.65f : 1.8f;
                _navAgent.speed = EffectiveMoveSpeed();
            }

            ApplyCrawlerHitboxPosture(IsCrawler);

            if (IsCrawler && !IsDead)
                CurrentAnimState = ZombieAnimState.Crawl;

            if (_dismemberBridge != null)
                _dismemberBridge.RestorePreservedDismemberMask(DismemberMask, IsCrawler, IsDead, CoopGoreSettings.ReducedGoreEnabled);
            else if (newlySevered != DismemberFlags.None)
                HidePrimitiveRenderersForSeverFlag(newlySevered);

            _externalBinder?.SetLocomotionState(LocomotionPhase, EffectiveMoveSpeed(), IsCrawler);
        }

        private float EffectiveMoveSpeed()
        {
            if (IsDead)
                return 0f;

            bool lastThreeActive = false;
            if (_hasLastThreeOverride)
            {
                lastThreeActive = _lastThreeOverride && !IsDead && !IsCrawler && Archetype != ZombieArchetype.SignalHusk;
            }
            else if (_match != null && _match.IsLastThreeSprintActive && _match.WaveDirector != null)
            {
                lastThreeActive = LastThreeSprintEvaluator.ShouldApplyLastThreeSprint(
                    _match.WaveDirector.RemainingTotal,
                    _match.WaveDirector.PendingInQueue,
                    Archetype,
                    !IsDead,
                    IsCrawler);
            }

            float howlerMult = _archetypeBehaviors != null ? _archetypeBehaviors.HowlerSpeedBuffMultiplier : 1.0f;
            float ambushMult = _archetypeBehaviors != null ? _archetypeBehaviors.AmbushSpeedMultiplier : 1.0f;

            float speed = LastThreeSprintEvaluator.ComputeFinalMoveSpeed(
                Archetype,
                MoveSpeed,
                lastThreeActive,
                IsCrawler,
                _slowTimer > 0f,
                howlerMult);

            if (!IsCrawler && ambushMult > 1.0f)
                speed *= ambushMult;
            if (_hitReactionPresenter != null)
                speed *= _hitReactionPresenter.CurrentMicroStaggerSpeedMultiplier;
            if (_locationalHitReactionController != null)
                speed *= _locationalHitReactionController.CurrentMoveSpeedMultiplier;

            return speed;
        }

        public void RefreshMicroStaggerSpeed()
        {
            if (!IsDead && _navAgent != null && _navAgent.enabled)
                _navAgent.speed = EffectiveMoveSpeed();
        }

        public void CancelMeleeWindupFromStagger()
        {
            _meleeWindupState.CancelAndReset();
            _pendingWindupDamage = 0;
            _pendingWindupKnockbackMps = 0f;
            _kineticMechanics.Reset();
            RefreshMicroStaggerSpeed();
        }

        private CoopZombieHitReactionController EnsureLocationalHitReactionController()
        {
            if (_locationalHitReactionController == null)
                _locationalHitReactionController = GetComponent<CoopZombieHitReactionController>();
            if (_locationalHitReactionController == null)
                _locationalHitReactionController = gameObject.AddComponent<CoopZombieHitReactionController>();
            return _locationalHitReactionController;
        }

        private CoopVisceralGoreController EnsureVisceralGoreController()
        {
            if (_visceralGoreController == null)
                _visceralGoreController = GetComponent<CoopVisceralGoreController>();
            if (_visceralGoreController == null)
                _visceralGoreController = gameObject.AddComponent<CoopVisceralGoreController>();
            return _visceralGoreController;
        }

        public void CompleteDeferredDeathCollapse()
        {
            if (!_hasDeferredDeathCollapse)
                return;

            _hasDeferredDeathCollapse = false;
            CoopZombiePoolManager poolManager = _match != null ? _match.ZombiePoolManager : null;

            if (_regionalRagdollController != null)
            {
                _regionalRagdollController.EnsureInitialized();
                if (_regionalRagdollController.HasRagdollBodies)
                {
                    BallisticKillRagdollPlan collapsePlan = ExplosivePhysicsDomain.EvaluateBallisticKillRagdoll(
                        _deferredDeathWeaponId,
                        _deferredDeathIsMelee,
                        LimbZone.Head,
                        new Float3(_deferredDeathHitDir.x, _deferredDeathHitDir.y, _deferredDeathHitDir.z),
                        _deferredDeathDistToAttacker,
                        Archetype,
                        (uint)Mathf.Abs(EntityId * 7919 + 41));

                    DismembermentMask mask = _organicDismembermentController != null
                        ? _organicDismembermentController.CurrentMask
                        : DismembermentMask.HeadObliterated;

                    if (_regionalRagdollController.ActivateWeaponKillRagdoll(
                        LimbZone.Head,
                        mask,
                        BodyWorldCenter,
                        new Vector3(collapsePlan.WholeBodyVelocity.X, collapsePlan.WholeBodyVelocity.Y, collapsePlan.WholeBodyVelocity.Z),
                        new Vector3(collapsePlan.StruckBoneExtraVelocity.X, collapsePlan.StruckBoneExtraVelocity.Y, collapsePlan.StruckBoneExtraVelocity.Z),
                        new Vector3(collapsePlan.AngularSpinDegPerSec.X, collapsePlan.AngularSpinDegPerSec.Y, collapsePlan.AngularSpinDegPerSec.Z),
                        collapsePlan.MaxBoneSpeedCapMps,
                        collapsePlan.AutoSleepTimeoutSec))
                    {
                        CoopZombieDeathCorpsePool.EnsureInstance().TrackActiveRagdollCorpse(
                            this,
                            _regionalRagdollController,
                            poolManager,
                            _hitReactionPresenter);
                        return;
                    }
                }
            }

            ExecuteDeathCollapsePresentation(
                poolManager,
                _deferredDeathHitDir,
                _deferredDeathWeaponId,
                _deferredDeathIsMelee,
                _deferredDeathDistToAttacker,
                _deferredDeathWasHeadPopped);
        }

        private void ExecuteDeathCollapsePresentation(
            CoopZombiePoolManager poolManager,
            Vector3 hitDir,
            string weaponId,
            bool isMelee,
            float distToAttacker,
            bool wasHeadPopped)
        {
            if (UseCorpsePool)
            {
                CoopZombieDeathCorpsePool.EnsureInstance().SpawnPooledDeath(
                    this,
                    poolManager,
                    _hitReactionPresenter,
                    hitDir,
                    weaponId,
                    isMelee,
                    distToAttacker,
                    Archetype,
                    wasHeadPopped,
                    EntityId);
            }
            else
            {
                if (_deathCollapseDriver == null)
                    _deathCollapseDriver = GetComponent<CoopZombieDeathCollapseDriver>() ?? gameObject.AddComponent<CoopZombieDeathCollapseDriver>();
                _deathCollapseDriver.BeginDeathCollapse(
                    this,
                    poolManager,
                    hitDir,
                    weaponId,
                    isMelee,
                    Archetype,
                    wasHeadPopped,
                    EntityId);
            }
        }

        public void ApplyOrganicCrawlerTransition()
        {
            if (IsDead || !CanConvertToCrawler || IsCrawler)
                return;

            IsCrawler = true;
            _dismemberState.ForceCrawlerState(true);
            CurrentAnimState = ZombieAnimState.Crawl;
            if (_navAgent != null)
            {
                _navAgent.height = RagdollImpulseCalculator.CrawlerCapsuleHeightMeters;
                _navAgent.speed = EffectiveMoveSpeed();
            }
            ApplyCrawlerHitboxPosture(true);
            _externalBinder?.SetLocomotionState(LocomotionPhase, EffectiveMoveSpeed(), isCrawler: true);
        }

        private CoopOrganicDismembermentController EnsureOrganicDismembermentController()
        {
            if (_organicDismembermentController == null)
                _organicDismembermentController = GetComponent<CoopOrganicDismembermentController>();
            if (_organicDismembermentController == null)
                _organicDismembermentController = gameObject.AddComponent<CoopOrganicDismembermentController>();
            return _organicDismembermentController;
        }

        private void EnsureGore02Controllers()
        {
            if (_regionalRagdollController == null)
                _regionalRagdollController = GetComponent<CoopRegionalRagdollController>() ?? gameObject.AddComponent<CoopRegionalRagdollController>();
            if (_crawlerTransition == null)
                _crawlerTransition = GetComponent<CoopZombieCrawlerTransition>() ?? gameObject.AddComponent<CoopZombieCrawlerTransition>();
            if (_dismembermentNetSync == null)
                _dismembermentNetSync = GetComponent<CoopDismembermentNetSync>() ?? gameObject.AddComponent<CoopDismembermentNetSync>();
        }

        private ZombieAnimState ResolveLocomotionAnimState(float speed)
        {
            if (IsCrawler)
                return ZombieAnimState.Crawl;
            return speed >= 3.45f ? ZombieAnimState.Run : ZombieAnimState.Walk;
        }

        private void ForwardLocomotionToExternal(float sliceDt, Vector3 targetPosition, bool hasValidTarget, float speed)
        {
            if (_externalBinder == null)
                return;

            _externalBinder.SetLocomotionState(LocomotionPhase, speed, IsCrawler);
            _externalBinder.OnTimeSlicedHostTick(sliceDt, targetPosition, hasValidTarget);
        }

        public bool IsArmoredTorsoHit(HitZoneKind zone, AmmoModType ammoMod)
        {
            if (_match != null && _match.IsInstaDismemberActive)
                return false;

            if (Archetype != ZombieArchetype.ArmoredRiot)
                return false;

            if (_archetypeBehaviors != null)
                return _archetypeBehaviors.IsArmoredTorsoMitigated(zone, ammoMod);

            return (zone == HitZoneKind.Torso || zone == HitZoneKind.ArmorVest)
                && ammoMod != AmmoModType.ArmorShred;
        }

        public void ForceStagger(float durationSeconds)
        {
            if (IsDead || durationSeconds <= 0f)
                return;

            ClearActiveTearStrain();
            _meleeWindupState.CancelAndReset();
            _pendingWindupDamage = 0;
            _pendingWindupKnockbackMps = 0f;
            _kineticMechanics.CancelAttackCommit();
            _staggerTimer = Mathf.Max(_staggerTimer, durationSeconds);
            _attackCooldown = Mathf.Max(_attackCooldown, durationSeconds);
            LocomotionPhase = CoopZombieLocomotionPhase.Staggered;
            CurrentAnimState = ZombieAnimState.Stagger;
            StopNavAgentOnSlice();
            _externalBinder?.SetLocomotionState(LocomotionPhase, 0f, IsCrawler);
        }

        public void SetSpecialTelegraphState(bool active, Vector3 lookTarget)
        {
            if (IsDead)
                return;

            if (active)
            {
                bool wasTelegraphing = LocomotionPhase == CoopZombieLocomotionPhase.SpecialTelegraph;
                LocomotionPhase = CoopZombieLocomotionPhase.SpecialTelegraph;
                CurrentAnimState = ZombieAnimState.SpecialTelegraph;
                _facingTarget = lookTarget;
                _hasFacingTarget = true;
                StopNavAgentOnSlice();
                _externalBinder?.SetLocomotionState(LocomotionPhase, 0f, IsCrawler);
                if (!wasTelegraphing && Archetype == ZombieArchetype.Howler)
                    CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.HowlerScream, transform.position, Vector3.zero);
                else if (!wasTelegraphing && Archetype == ZombieArchetype.SignalHusk)
                    CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.SignalHuskRoar, transform.position, Vector3.zero);
            }
            else if (LocomotionPhase == CoopZombieLocomotionPhase.SpecialTelegraph)
            {
                LocomotionPhase = _hasEnteredInterior ? CoopZombieLocomotionPhase.ChaseTarget : CoopZombieLocomotionPhase.ApproachWindow;
                CurrentAnimState = ResolveLocomotionAnimState(EffectiveMoveSpeed());
                _externalBinder?.SetLocomotionState(LocomotionPhase, EffectiveMoveSpeed(), IsCrawler);
            }
        }

        public void SetVaultCoverState(bool active)
        {
            if (IsDead)
                return;

            if (active)
            {
                LocomotionPhase = CoopZombieLocomotionPhase.VaultCover;
                CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Run;
                if (_navAgent != null && _navAgent.enabled)
                {
                    if (_navAgent.isOnNavMesh)
                        _navAgent.ResetPath();
                    _navAgent.enabled = false;
                }
                _externalBinder?.SetLocomotionState(LocomotionPhase, EffectiveMoveSpeed(), IsCrawler);
            }
            else
            {
                if (_navAgent != null && IsHostAuthority && !IsDead)
                {
                    _navAgent.enabled = true;
                    _navAgent.stoppingDistance = AgentStoppingDistanceMeters;
                    if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
                        _navAgent.Warp(navHit.position);
                    _navAgent.speed = EffectiveMoveSpeed();
                }
                if (LocomotionPhase == CoopZombieLocomotionPhase.VaultCover)
                {
                    LocomotionPhase = CoopZombieLocomotionPhase.ChaseTarget;
                    CurrentAnimState = ResolveLocomotionAnimState(EffectiveMoveSpeed());
                    _externalBinder?.SetLocomotionState(LocomotionPhase, EffectiveMoveSpeed(), IsCrawler);
                }
            }
        }

        public bool ApplyDamage(int amount, bool isHeadshot, AmmoModType ammoMod, CoopPlayerController attacker)
        {
            HitZoneKind hitZone = isHeadshot ? HitZoneKind.Head : HitZoneKind.Torso;
            return ApplyDamage(amount, hitZone, isHeadshot, ammoMod, attacker);
        }

        public bool ApplyDamage(int amount, HitZoneKind hitZone, bool isHeadshot, AmmoModType ammoMod, CoopPlayerController attacker)
        {
            CommitDamageInternal(
                amount,
                hitZone,
                isHeadshot,
                isMelee: false,
                ammoMod,
                attacker,
                notifyExternalBinder: true,
                hitPoint: default,
                hitDirection: default,
                hasExplicitHitVectors: false,
                out bool killed,
                out _);
            return killed;
        }

        public bool ApplyDamage(
            int amount,
            HitZoneKind hitZone,
            bool isHeadshot,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            Vector3 hitPoint,
            Vector3 hitDirection,
            out DismemberHitOutcome outcome)
        {
            return ApplyDamage(
                amount,
                hitZone,
                isHeadshot,
                ammoMod,
                attacker,
                hitPoint,
                hitDirection,
                out outcome,
                attackerSlot: -1,
                out _);
        }

        public bool ApplyDamage(
            int amount,
            HitZoneKind hitZone,
            bool isHeadshot,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            Vector3 hitPoint,
            Vector3 hitDirection,
            out DismemberHitOutcome outcome,
            int attackerSlot,
            out int awardedSpDelta)
        {
            CommitDamageInternal(
                amount,
                hitZone,
                isHeadshot,
                isMelee: false,
                ammoMod,
                attacker,
                notifyExternalBinder: true,
                hitPoint: hitPoint,
                hitDirection: hitDirection,
                hasExplicitHitVectors: true,
                attackerSlot: attackerSlot,
                out bool killed,
                out outcome,
                out awardedSpDelta);
            return killed;
        }

        public bool ApplyMeleeDamage(
            int amount,
            CoopPlayerController attacker,
            float staggerSeconds = 0f,
            Vector3 shoveDirection = default,
            HitZoneKind hitZone = HitZoneKind.Torso)
        {
            bool isHeadMelee = hitZone == HitZoneKind.Head || hitZone == HitZoneKind.BossNodule;
            CommitDamageInternal(
                amount,
                hitZone,
                isHeadshot: isHeadMelee,
                isMelee: true,
                AmmoModType.None,
                attacker,
                notifyExternalBinder: true,
                hitPoint: default,
                hitDirection: shoveDirection,
                hasExplicitHitVectors: false,
                attackerSlot: -1,
                out bool killed,
                out _,
                out _);

            if (!killed && staggerSeconds > 0f)
                ApplyShoveStagger(staggerSeconds, shoveDirection);

            return killed;
        }

        public void ApplyAuthoritativeDamage(float damage, byte hitZone, out bool severedToCrawler, out bool killed)
        {
            HitZoneKind zone = (HitZoneKind)hitZone;
            bool isHeadshot = zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule;
            CommitDamageInternal(
                damage,
                zone,
                isHeadshot,
                isMelee: false,
                AmmoModType.None,
                attacker: null,
                notifyExternalBinder: true,
                hitPoint: default,
                hitDirection: default,
                hasExplicitHitVectors: false,
                attackerSlot: -1,
                out killed,
                out _,
                out _);
            severedToCrawler = IsCrawler;
        }

        public bool ReceiveExternalHealthDamage(
            float damage,
            HitZoneKind hitZone,
            bool isHeadshot,
            bool isMelee,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            out bool killed)
        {
            return CommitDamageInternal(
                damage,
                hitZone,
                isHeadshot,
                isMelee,
                ammoMod,
                attacker,
                notifyExternalBinder: false,
                hitPoint: default,
                hitDirection: default,
                hasExplicitHitVectors: false,
                attackerSlot: -1,
                out killed,
                out _,
                out _);
        }

        public void SyncDismemberState(byte dismemberMask, bool isCrawler)
        {
            byte newlySevered = _dismemberState.ApplyRemoteSnapshotMask(dismemberMask, IsDead, out bool convertedToCrawler);
            DismemberMask = _dismemberState.DismemberMask;
            IsCrawler = !IsDead && (isCrawler || _dismemberState.IsCrawler);
            WasHeadPopped = _dismemberState.IsHeadPopped;

            if (newlySevered != DismemberFlags.None)
                DisableHitboxesForSeverFlag(newlySevered);

            if (IsCrawler && !IsDead && LocomotionPhase != CoopZombieLocomotionPhase.TearBarricade && LocomotionPhase != CoopZombieLocomotionPhase.AttackSwing)
                CurrentAnimState = ZombieAnimState.Crawl;

            if (convertedToCrawler || isCrawler)
                ApplyCrawlerHitboxPosture(IsCrawler);
        }

        public void ApplyRemoteSnapshot(Vector3 position, float yawDegrees, byte animState, byte dismemberMask, float healthRatio, bool reducedGore)
        {
            _remoteTargetPos = position;
            _remoteTargetYaw = yawDegrees;
            _hasRemoteSnapshot = true;

            ZombieAnimState remoteState = (ZombieAnimState)animState;
            bool isDead = remoteState == ZombieAnimState.Dead || healthRatio <= 0f;

            byte newlySevered = _dismemberState.ApplyRemoteSnapshotMask(dismemberMask, isDead, out _);
            CurrentAnimState = remoteState;
            DismemberMask = _dismemberState.DismemberMask;
            IsCrawler = !isDead && (_dismemberState.IsCrawler || remoteState == ZombieAnimState.Crawl);
            WasHeadPopped = _dismemberState.IsHeadPopped;
            CurrentHealth = Mathf.Clamp01(healthRatio) * Mathf.Max(1f, MaxHealth);

            if (newlySevered != DismemberFlags.None)
                DisableHitboxesForSeverFlag(newlySevered);

            ApplyCrawlerHitboxPosture(IsCrawler);

            if (_dismemberBridge != null)
                _dismemberBridge.ApplyRemoteDismemberMask(DismemberMask, isDead, reducedGore);
            else if (newlySevered != DismemberFlags.None)
                HidePrimitiveRenderersForSeverFlag(newlySevered);

            if (isDead)
            {
                _hitFlashTimer = 0f;
                ApplyHitFlash(false);
                _eyeGlowController?.TriggerDeathExtinguish(CoopZombieEyeGlowController.DefaultDeathFadeSeconds);
                _archetypeBehaviors?.OnOwnerDied();
                _bossController?.OnOwnerDied();
                if (!CoopGoreSettings.ReducedGoreEnabled)
                {
                    Transform woundTr = _organicDismembermentController != null
                        ? (_organicDismembermentController.GetBoneTransform(LimbZone.Head) ?? transform)
                        : transform;
                    CoopArterialSprayPool.EnsureInstance().AcquireArterialFountain(
                        woundTr,
                        position + Vector3.up * 0.75f,
                        Vector3.down * 0.5f + transform.forward * 0.5f,
                        reducedGoreOverride: false,
                        durationOverrideSec: 2.60f,
                        isCorpseWoundBleed: true);
                }
            }
            if ((DismemberMask & DismemberFlags.Head) != 0)
                _eyeGlowController?.SetHeadPopped(true);

            _externalDriver?.ApplyRemoteSnapshot(position, yawDegrees, animState, dismemberMask, healthRatio, reducedGore);
        }

        private CoopZombieBleedTrailEmitter EnsureBleedTrailEmitter()
        {
            if (_bleedTrailEmitter == null)
                _bleedTrailEmitter = GetComponent<CoopZombieBleedTrailEmitter>() ?? gameObject.AddComponent<CoopZombieBleedTrailEmitter>();
            return _bleedTrailEmitter;
        }

        private void TickBleedTrail(float dt)
        {
            if (_bleedTrailEmitter == null)
                return;

            float hpRatio = MaxHealth > 0f ? CurrentHealth / MaxHealth : 1f;
            _bleedTrailEmitter.StepTrail(transform.position, dt, hpRatio, IsDead, IsCrawler, DismemberMask);
        }

        public void NotifyDespawning()
        {
            ClearActiveTearStrain();
            CoopZombieDeathCorpsePool.Instance?.ReleaseAgentIfTracked(this);
            _deathCollapseDriver?.ResetStateOnly();
            _hitFlinchDriver?.ResetForPool();
            _hitReactionPresenter?.ResetVisualState();
            if (_locationalHitReactionController != null)
                _locationalHitReactionController.ResetReaction();
            if (_visceralGoreController != null)
                _visceralGoreController.ResetForPool();
            if (_organicDismembermentController != null)
                _organicDismembermentController.ResetForPool();
            _crawlerTransition?.ResetForPool();
            _regionalRagdollController?.ResetForPool();
            _dismembermentNetSync?.ResetForPool();
            _hasDeferredDeathCollapse = false;
            _activeRagdollBridge?.ResetForPool();
            _kineticMechanics.Reset();
            _meleeWindupState.CancelAndReset();
            _pendingWindupDamage = 0;
            _pendingWindupKnockbackMps = 0f;
            _archetypeBehaviors?.CancelHowlerTelegraph();
            _archetypeBehaviors?.ResetForDespawn();
            _bossController?.ResetForDespawn();
            _externalBinder?.ResetForDespawn();
            _dismemberBridge?.ResetForDespawn();
            _eyeGlowController?.TriggerDeathExtinguish(0f);
            _electroStunTimer = 0f;
            if (_electroStunVisualActive)
                ApplyElectroStunVisual(false);
            _bleedTrailEmitter?.ResetTrail(transform.position);
            IsDead = true;
            DisableAllHitboxColliders();
            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        public void ResetForPool()
        {
            ClearActiveTearStrain();
            CoopZombieDeathCorpsePool.Instance?.ReleaseAgentIfTracked(this);
            _deathCollapseDriver?.ResetStateOnly();
            _hitFlinchDriver?.ResetForPool();
            _hitReactionPresenter?.ResetVisualState();
            if (_locationalHitReactionController != null)
                _locationalHitReactionController.ResetReaction();
            if (_visceralGoreController != null)
                _visceralGoreController.ResetForPool();
            if (_organicDismembermentController != null)
                _organicDismembermentController.ResetForPool();
            _crawlerTransition?.ResetForPool();
            _regionalRagdollController?.ResetForPool();
            _dismembermentNetSync?.ResetForPool();
            _hasDeferredDeathCollapse = false;
            _activeRagdollBridge?.ResetForPool();
            _kineticMechanics.Reset();
            _meleeWindupState.CancelAndReset();
            _pendingWindupDamage = 0;
            _pendingWindupKnockbackMps = 0f;
            TelegraphSnarlCount = 0;
            MeleeWhiffCount = 0;
            _archetypeBehaviors?.CancelHowlerTelegraph();
            _archetypeBehaviors?.ResetForDespawn();
            _bossController?.ResetForDespawn();
            _externalBinder?.ResetForDespawn();
            _dismemberBridge?.ResetForDespawn();

            _hitFlashTimer = 0f;
            _electroStunTimer = 0f;
            _electroStunVisualActive = false;
            ApplyHitFlash(false);
            RestoreHitboxesForSpawn();
            if (_eyeGlowController == null)
                _eyeGlowController = GetComponent<CoopZombieEyeGlowController>() ?? gameObject.AddComponent<CoopZombieEyeGlowController>();
            _eyeGlowController.ResetForRespawn();

            if (_renderers != null)
            {
                for (int i = 0; i < _renderers.Length; i++)
                {
                    if (_renderers[i] != null)
                    {
                        bool restoreEnabled = _initialRendererEnabled != null && i < _initialRendererEnabled.Length
                            ? _initialRendererEnabled[i]
                            : true;
                        _renderers[i].enabled = restoreEnabled;
                    }
                }
            }

            if (_navAgent != null && _navAgent.enabled)
                _navAgent.enabled = false;

            IsDead = false;
            _deathNotified = false;
            IsCrawler = false;
            DismemberMask = 0;
            WasHeadPopped = false;
            LastHitOutcome = default;
            CurrentHealth = MaxHealth;
            LocomotionPhase = CoopZombieLocomotionPhase.Idle;
            CurrentAnimState = ZombieAnimState.Idle;
            _staggerTimer = 0f;
            _shoveDecayTimer = 0f;
            _shoveVelocity = Vector3.zero;
            _slowTimer = 0f;
            _cryoShatterBonus = 0f;
            _burnTimer = 0f;
            _burnDps = 0f;
            _burnDamageAccumulator = 0f;
            _burnAttacker = null;
            _lastAttackTokenDenied = false;
            AttackTokensDeniedCount = 0;
            _dismemberState.Reset(Archetype, MaxHealth);
            _bleedTrailEmitter?.ResetTrail(transform.position);

            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one;

            if (gameObject.activeSelf)
                gameObject.SetActive(false);
        }

        private bool CommitDamageInternal(
            float amount,
            HitZoneKind hitZone,
            bool isHeadshot,
            bool isMelee,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            bool notifyExternalBinder,
            Vector3 hitPoint,
            Vector3 hitDirection,
            bool hasExplicitHitVectors,
            out bool killed,
            out DismemberHitOutcome outcome)
        {
            return CommitDamageInternal(
                amount,
                hitZone,
                isHeadshot,
                isMelee,
                ammoMod,
                attacker,
                notifyExternalBinder,
                hitPoint,
                hitDirection,
                hasExplicitHitVectors,
                attackerSlot: -1,
                out killed,
                out outcome,
                out _);
        }

        private bool CommitDamageInternal(
            float amount,
            HitZoneKind hitZone,
            bool isHeadshot,
            bool isMelee,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            bool notifyExternalBinder,
            Vector3 hitPoint,
            Vector3 hitDirection,
            bool hasExplicitHitVectors,
            int attackerSlot,
            out bool killed,
            out DismemberHitOutcome outcome,
            out int awardedSpDelta)
        {
            killed = false;
            outcome = default;
            awardedSpDelta = 0;
            if (IsDead || amount <= 0f)
                return false;

            bool armorMitigated = IsArmoredTorsoHit(hitZone, ammoMod);
            HitZoneKind effectiveDismemberZone = hitZone;
            if (_match != null && _match.IsInstaDismemberActive)
            {
                if (Archetype == ZombieArchetype.SignalHusk)
                {
                    amount *= BalanceCatalog.InstaDismemberBossDamageMultiplier;
                }
                else
                {
                    armorMitigated = false;
                    amount = Mathf.Max(amount, CurrentHealth + 100f);
                    if (effectiveDismemberZone == HitZoneKind.Torso || effectiveDismemberZone == HitZoneKind.ArmorVest)
                        effectiveDismemberZone = HitZoneKind.Head;
                }
            }

            bool wasHowlerTelegraphing = CurrentAnimState == ZombieAnimState.SpecialTelegraph
                || (_archetypeBehaviors != null && _archetypeBehaviors.IsTelegraphingHowler);

            if (Archetype == ZombieArchetype.ArmoredRiot &&
                (hitZone == HitZoneKind.Torso || hitZone == HitZoneKind.ArmorVest) &&
                ammoMod == AmmoModType.ArmorShred)
            {
                _archetypeBehaviors?.NotifyArmorShredApplied();
            }

            _hitFlashTimer = isMelee ? 0.10f : 0.09f;
            ApplyHitFlash(true);

            if (ammoMod == AmmoModType.CryoSlow)
                _slowTimer = Mathf.Max(_slowTimer, BalanceCatalog.CryoSlowDurationSeconds);

            if (_slowTimer > 0f && _cryoShatterBonus > 0f)
                amount *= (1.0f + _cryoShatterBonus);

            bool canKillZone = CoopDismembermentState.CanZoneCauseBrainDeath(effectiveDismemberZone, Archetype);
            bool externalKilled = false;
            if (notifyExternalBinder && _externalBinder != null)
            {
                _externalBinder.NotifyDamageCommitted(amount, effectiveDismemberZone, isHeadshot, isMelee, ammoMod, attacker, out externalKilled);
            }
            if (!canKillZone)
                externalKilled = false;

            float dismemberDamage = externalKilled ? Mathf.Max(amount, _dismemberState.CurrentHealth) : amount;
            outcome = _dismemberState.ApplyHit(effectiveDismemberZone, dismemberDamage, armorMitigated, wasHowlerTelegraphing);

            CurrentHealth = externalKilled ? 0f : _dismemberState.CurrentHealth;
            DismemberMask = _dismemberState.DismemberMask;
            IsCrawler = _dismemberState.IsCrawler;
            if (outcome.HeadPopped)
                WasHeadPopped = true;
            LastHitOutcome = outcome;

            Vector3 effectiveHitPoint;
            Vector3 effectiveHitDir;
            if (hasExplicitHitVectors)
            {
                effectiveHitPoint = hitPoint;
                effectiveHitDir = hitDirection.sqrMagnitude > 0.0001f ? hitDirection.normalized : transform.forward;
            }
            else
            {
                effectiveHitPoint = (hitZone == HitZoneKind.Head || isHeadshot) ? HeadWorldCenter : BodyWorldCenter;
                Vector3 fallbackDir = attacker != null
                    ? (effectiveHitPoint - (attacker.transform.position + Vector3.up * 1.4f))
                    : (hitDirection.sqrMagnitude > 0.0001f ? hitDirection : transform.forward);
                effectiveHitDir = fallbackDir.sqrMagnitude > 0.0001f ? fallbackDir.normalized : Vector3.forward;
            }

            if (outcome.NewlySeveredFlag != DismemberFlags.None)
                DisableHitboxesForSeverFlag(outcome.NewlySeveredFlag);

            if (outcome.ConvertedToCrawler)
            {
                CurrentAnimState = ZombieAnimState.Crawl;
                if (_navAgent != null)
                {
                    _navAgent.height = 0.65f;
                    _navAgent.speed = EffectiveMoveSpeed();
                }
                ApplyCrawlerHitboxPosture(true);
                _externalBinder?.SetLocomotionState(LocomotionPhase, EffectiveMoveSpeed(), isCrawler: true);
            }

            if (outcome.TriggeredBossNoduleStagger && (_bossController == null || _bossController.BrokenNoduleCount < 2))
            {
                ClearActiveTearStrain();
                _staggerTimer = Mathf.Max(_staggerTimer, BalanceCatalog.BossNoduleStaggerSeconds);
                LocomotionPhase = CoopZombieLocomotionPhase.Staggered;
                CurrentAnimState = ZombieAnimState.Stagger;
                if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                    _navAgent.ResetPath();
                _bossController?.OnBossNoduleBroken();
            }

            if (outcome.CancelledHowlerScream || (isHeadshot && (outcome.Killed || outcome.HeadPopped)))
                _archetypeBehaviors?.OnHeadshotInterrupt();

            string weaponId = isMelee
                ? BalanceCatalog.QuickMeleeWeaponId
                : (attacker != null && attacker.Loadout != null && attacker.Loadout.ActiveSlot != null && attacker.Loadout.ActiveSlot.Spec != null
                    ? attacker.Loadout.ActiveSlot.Spec.Id.Value
                    : null);

            if (_dismemberBridge != null)
            {
                _dismemberBridge.PresentSeverOutcome(in outcome, effectiveHitPoint, effectiveHitDir);
            }
            else if (outcome.NewlySeveredFlag != DismemberFlags.None)
            {
                HidePrimitiveRenderersForSeverFlag(outcome.NewlySeveredFlag);
            }

            if (outcome.HeadPopped || outcome.ConvertedToCrawler)
                _match?.NotifyDismembermentFeedback(effectiveHitPoint, outcome.HeadPopped, outcome.ConvertedToCrawler, effectiveHitDir);

            if (IsHostAuthority && outcome.LimbSevered)
                _match?.NotifyHostZombieLimbSevered(this, in outcome, effectiveHitPoint, effectiveHitDir);

            bool isLethal = outcome.Killed || (canKillZone && (CurrentHealth <= 0f || externalKilled));

            EnsureOrganicDismembermentController();
            EnsureGore02Controllers();
            LimbZone organicZone = _organicDismembermentController.ResolveLimbZone(effectiveDismemberZone, effectiveHitPoint);
            OrganicDismembermentCalculator.GetWeaponDismemberProfile(weaponId, out float baseDismemberEnergy, out float weaponEffectiveRange);
            float attackerDist = attacker != null ? Vector3.Distance(transform.position, attacker.transform.position) : 4.0f;
            _crawlerTransition?.SetLastImpactContext(effectiveHitPoint, effectiveHitDir, weaponId, attackerDist, MoveSpeed);
            LimbDamageResult organicResult = _organicDismembermentController.ApplyImpact(
                organicZone,
                effectiveHitPoint,
                dismemberDamage,
                baseDismemberEnergy,
                attackerDist,
                weaponEffectiveRange,
                allowFatalHeadObliteration: isLethal && (effectiveDismemberZone == HitZoneKind.Head || outcome.HeadPopped));

            BallisticKillRagdollPlan killPlan = default;
            Domain.DismembermentMask totalNewlySevered = organicResult.NewlySeveredFlags;
            if (isLethal && !_suppressStandardRagdollInCommit)
            {
                killPlan = ExplosivePhysicsDomain.EvaluateBallisticKillRagdoll(
                    weaponId,
                    isMelee,
                    organicZone,
                    new Float3(effectiveHitDir.x, effectiveHitDir.y, effectiveHitDir.z),
                    attackerDist,
                    Archetype,
                    (uint)Mathf.Abs(EntityId * 7919 + amount * 31 + 13));

                if (killPlan.GuaranteedSeverMask != Domain.DismembermentMask.None)
                    totalNewlySevered |= _organicDismembermentController.ApplyExplosiveDismembermentMask(killPlan.GuaranteedSeverMask);
            }

            if (_dismemberBridge == null && !_suppressStandardRagdollInCommit)
            {
                Vector3 chunkLaunchVel = isLethal
                    ? new Vector3(killPlan.WholeBodyVelocity.X, killPlan.WholeBodyVelocity.Y, killPlan.WholeBodyVelocity.Z)
                    : effectiveHitDir * Bo6KillFeelDomain.GetCaliberBaseSpeedMps(weaponId);

                if (totalNewlySevered != Domain.DismembermentMask.None)
                {
                    SpawnSeveredLimbChunksForMask(totalNewlySevered, chunkLaunchVel, weaponId, isMelee);
                }
                else
                {
                    byte legacyLimbFlags = (byte)(outcome.NewlySeveredFlag & ~DismemberFlags.Head);
                    if (legacyLimbFlags != DismemberFlags.None)
                    {
                        CoopSeveredLimbPool limbPool = _match != null && _match.SeveredLimbPool != null
                            ? _match.SeveredLimbPool
                            : CoopSeveredLimbPool.EnsureInstance();
                        if (limbPool != null)
                        {
                            Color tint = ResolveBodyTintColor();
                            float limbImpulse = CoopSeveredLimbPool.GetWeaponLimbImpulseMultiplier(weaponId, isMelee);
                            limbPool.TrySpawnSeveredLimb(
                                legacyLimbFlags,
                                effectiveHitPoint,
                                transform.rotation,
                                effectiveHitDir,
                                tint,
                                BalanceCatalog.SeveredLimbLifetimeSeconds,
                                limbImpulse,
                                out _);
                        }
                    }
                }
            }

            if (IsHostAuthority && totalNewlySevered != Domain.DismembermentMask.None)
                _dismembermentNetSync?.PublishState(_organicDismembermentController.CurrentMask, effectiveHitDir);

            bool isHeadObliterated = (totalNewlySevered & Domain.DismembermentMask.HeadObliterated) != 0
                || (isLethal && (isHeadshot || outcome.HeadPopped || effectiveDismemberZone == HitZoneKind.Head));
            bool isLimbSevered = (totalNewlySevered & (
                Domain.DismembermentMask.LeftUpperArm |
                Domain.DismembermentMask.LeftForearm |
                Domain.DismembermentMask.RightUpperArm |
                Domain.DismembermentMask.RightForearm |
                Domain.DismembermentMask.LeftLeg |
                Domain.DismembermentMask.RightLeg)) != 0 || outcome.LimbSevered;

            if (isLethal || totalNewlySevered != Domain.DismembermentMask.None)
            {
                bool isExplosiveOverkill = isLethal && !isHeadObliterated && !isLimbSevered
                    && MaxHealth > 0f && amount >= MaxHealth * 1.45f;
                KillFeedbackType bo6Type = isHeadObliterated
                    ? KillFeedbackType.CriticalHeadKill
                    : (isLimbSevered
                        ? KillFeedbackType.LimbSeverKill
                        : (isExplosiveOverkill ? KillFeedbackType.ExplosiveOverkill : KillFeedbackType.StandardKill));

                bool isLocalGoreShooter = attacker != null && attacker.IsLocalShooterOwner;
                CoopProceduralViewModelAnimator localGoreVm = isLocalGoreShooter ? attacker.ProceduralViewModelAnimator : null;
                CoopCameraDynamicsPresenter camDynamics = isLocalGoreShooter ? attacker.CameraDynamics : null;
                Camera fallbackCam = isLocalGoreShooter ? attacker.ViewCamera : null;
                Transform stumpTr = _organicDismembermentController.GetAttachedStumpTransform(organicZone);
                if (stumpTr == null)
                {
                    stumpTr = _organicDismembermentController.GetBoneTransform(organicZone)
                        ?? _organicDismembermentController.GetBoneTransform(LimbZone.Head)
                        ?? _organicDismembermentController.GetBoneTransform(LimbZone.Torso);
                }

                CoopExplosiveGoreOrchestrator.EnsureInstance().ExecuteExplosiveKill(
                    bo6Type,
                    organicZone,
                    effectiveHitPoint,
                    transform.position,
                    effectiveHitDir,
                    weaponId,
                    isLocalGoreShooter,
                    stumpTransform: stumpTr,
                    ragdollController: null,
                    eyeGlowController: _eyeGlowController,
                    localViewModel: localGoreVm,
                    cameraDynamics: camDynamics,
                    fallbackCamera: fallbackCam,
                    hitmarkerHud: CoopBo6HitmarkerHud.ActiveInstance,
                    scorePoints: isHeadObliterated ? 115 : (isLimbSevered ? 100 : 90),
                    distanceMeters: attackerDist);

                if (!CoopGoreSettings.ReducedGoreEnabled && totalNewlySevered != Domain.DismembermentMask.None)
                {
                    int extraFountains = 0;
                    CoopArterialSprayPool sprayPool = CoopArterialSprayPool.EnsureInstance();
                    for (int z = 0; z < 7 && extraFountains < 3; z++)
                    {
                        LimbZone extraZone = (LimbZone)z;
                        if (extraZone == organicZone)
                            continue;
                        Transform extraStump = _organicDismembermentController.GetAttachedStumpTransform(extraZone);
                        if (extraStump != null && extraStump.gameObject.activeInHierarchy)
                        {
                            sprayPool.AcquireArterialFountain(
                                extraStump,
                                extraStump.position,
                                effectiveHitDir,
                                reducedGoreOverride: false,
                                durationOverrideSec: 3.80f);
                            extraFountains++;
                        }
                    }
                }

                if (_organicDismembermentController.CurrentMask != Domain.DismembermentMask.None)
                    _regionalRagdollController?.DisableSeveredBonePhysics(_organicDismembermentController.CurrentMask);

                if (IsHostAuthority)
                {
                    _dismembermentNetSync?.PublishExplosiveGore(
                        bo6Type,
                        organicZone,
                        Bo6KillFeelDomain.GetCaliberBaseSpeedMps(weaponId),
                        effectiveHitDir);
                }
            }
            else if (!CoopGoreSettings.ReducedGoreEnabled)
            {
                bool heavyHit = isMelee
                    || isHeadshot
                    || attackerDist < 3.5f
                    || (MaxHealth > 0f && amount >= MaxHealth * 0.35f);

                CoopExpandingBloodDecalPool.EnsureInstance();
                CoopArterialSprayPool.EnsureInstance().SpawnBallisticSprayBurst(
                    effectiveHitPoint,
                    effectiveHitDir,
                    heavyHit ? 4 : 2,
                    isCriticalOrSever: false);
            }
            _hitReactionPresenter = _hitReactionPresenter != null ? _hitReactionPresenter : (GetComponent<CoopZombieHitReactionPresenter>() ?? gameObject.AddComponent<CoopZombieHitReactionPresenter>());
            ZombieHitReactionPlan reactionPlan = _hitReactionPresenter.HandleDamageImpact(
                effectiveDismemberZone,
                MaxHealth > 0f ? amount / MaxHealth : 1f,
                isLethal,
                Archetype == ZombieArchetype.ArmoredRiot || Archetype == ZombieArchetype.SignalHusk,
                _match != null && _match.IsInstaDismemberActive,
                effectiveHitPoint,
                effectiveHitDir,
                weaponId,
                isMelee);

            if (_activeRagdollBridge != null)
            {
                float ragdollDist = attacker != null ? Vector3.Distance(transform.position, attacker.transform.position) : 4.0f;
                _activeRagdollBridge.TryApplyHitReaction(effectiveDismemberZone, effectiveHitDir, weaponId, isMelee, isLethal, ragdollDist);
            }

            EnsureLocationalHitReactionController();
            _locationalHitReactionController.ConfigureArchetype(Archetype, IsCrawler);
            HitZoneKind locationalZone = isHeadshot && effectiveDismemberZone != HitZoneKind.BossNodule
                ? HitZoneKind.Head
                : effectiveDismemberZone;
            HitReactionImpulseResult locationalResult = _locationalHitReactionController.ApplyBulletHit(
                locationalZone,
                weaponId,
                isMelee,
                effectiveHitDir,
                isLethal);

            if (isLethal)
            {
                ClearActiveTearStrain();
                _kineticMechanics.Reset();
                _meleeWindupState.CancelAndReset();
                _pendingWindupDamage = 0;
                _pendingWindupKnockbackMps = 0f;
                _hitFlinchDriver?.ResetForPool();
                _locationalHitReactionController.ResetReaction();
                _hitFlashTimer = 0f;
                ApplyHitFlash(false);
                bool fatalHeadshot = isHeadshot || locationalZone == HitZoneKind.Head || locationalZone == HitZoneKind.BossNodule;
                _eyeGlowController?.TriggerDeathExtinguish(fatalHeadshot ? 0f : CoopZombieEyeGlowController.DefaultDeathFadeSeconds);
                if (Archetype == ZombieArchetype.Howler)
                    _archetypeBehaviors?.OnHeadshotInterrupt();
                IsDead = true;
                killed = true;
                if (!CoopGoreSettings.ReducedGoreEnabled)
                {
                    bool hadDismemberSpurt = _organicDismembermentController != null
                        && _organicDismembermentController.CurrentMask != Domain.DismembermentMask.None;
                    if (!hadDismemberSpurt)
                    {
                        Transform woundTr = _organicDismembermentController != null
                            ? (_organicDismembermentController.GetBoneTransform(LimbZone.Head) ?? transform)
                            : transform;
                        Vector3 bleedDir = (effectiveHitDir + Vector3.down * 0.35f).sqrMagnitude > 0.0001f
                            ? (effectiveHitDir + Vector3.down * 0.35f).normalized
                            : Vector3.forward;
                        CoopArterialSprayPool.EnsureInstance().AcquireArterialFountain(
                            woundTr,
                            transform.position + Vector3.up * 0.85f,
                            bleedDir,
                            reducedGoreOverride: false,
                            durationOverrideSec: 2.80f,
                            isCorpseWoundBleed: true);
                    }
                }
                _electroStunTimer = 0f;
                if (_electroStunVisualActive)
                    ApplyElectroStunVisual(false);
                LocomotionPhase = CoopZombieLocomotionPhase.Dead;
                CurrentAnimState = ZombieAnimState.Dead;
                DisableAllHitboxColliders();
                _hitReactionPresenter.CancelFlinchForDeath();
                _hitReactionPresenter.DisableAllColliders();
                if (_navAgent != null && _navAgent.enabled)
                    _navAgent.enabled = false;
                if (_archetypeBehaviors != null)
                {
                    _archetypeBehaviors.OnOwnerDied();
                    _archetypeBehaviors.enabled = false;
                }
                if (_bossController != null)
                {
                    _bossController.OnOwnerDied();
                    _bossController.enabled = false;
                }

                if (!_deathNotified)
                {
                    _deathNotified = true;
                    if (_match != null)
                        awardedSpDelta = _match.NotifyZombieKilledForSlot(this, isHeadshot, isMelee, attacker, attackerSlot);
                }

                CoopZombiePoolManager poolManager = _match != null ? _match.ZombiePoolManager : null;
                float distToAttacker = attacker != null ? Vector3.Distance(transform.position, attacker.transform.position) : 3.0f;
                bool anyHeadPopped = WasHeadPopped || outcome.HeadPopped || reactionPlan.TriggerHeadPop;

                if (_suppressStandardRagdollInCommit)
                {
                    _crawlerTransition?.CancelStumbleForDeath();
                    _deathCollapseDriver?.ResetStateOnly();
                    return true;
                }

                if (!killPlan.SuppressHeadlessStumble && _crawlerTransition != null && _crawlerTransition.IsHeadlessStumbling)
                {
                    _hasDeferredDeathCollapse = true;
                    _deferredDeathHitDir = effectiveHitDir;
                    _deferredDeathWeaponId = weaponId;
                    _deferredDeathIsMelee = isMelee;
                    _deferredDeathDistToAttacker = distToAttacker;
                    _deferredDeathWasHeadPopped = anyHeadPopped;
                    return true;
                }

                _crawlerTransition?.CancelStumbleForDeath();
                _deathCollapseDriver?.ResetStateOnly();

                bool ragdollActivated = false;
                if (_regionalRagdollController != null)
                {
                    _regionalRagdollController.EnsureInitialized();
                    if (_regionalRagdollController.ActivateWeaponKillRagdoll(
                        organicZone,
                        _organicDismembermentController.CurrentMask,
                        effectiveHitPoint,
                        new Vector3(killPlan.WholeBodyVelocity.X, killPlan.WholeBodyVelocity.Y, killPlan.WholeBodyVelocity.Z),
                        new Vector3(killPlan.StruckBoneExtraVelocity.X, killPlan.StruckBoneExtraVelocity.Y, killPlan.StruckBoneExtraVelocity.Z),
                        new Vector3(killPlan.AngularSpinDegPerSec.X, killPlan.AngularSpinDegPerSec.Y, killPlan.AngularSpinDegPerSec.Z),
                        killPlan.MaxBoneSpeedCapMps,
                        killPlan.AutoSleepTimeoutSec))
                    {
                        ragdollActivated = true;
                        CoopZombieDeathCorpsePool.EnsureInstance().TrackActiveRagdollCorpse(
                            this,
                            _regionalRagdollController,
                            poolManager,
                            _hitReactionPresenter);
                    }
                }

                if (!ragdollActivated)
                {
                    ExecuteDeathCollapsePresentation(
                        poolManager,
                        effectiveHitDir,
                        weaponId,
                        isMelee,
                        distToAttacker,
                        anyHeadPopped);
                }
                return true;
            }

            if (reactionPlan.MicroStaggerSeconds > 0f || locationalResult.TriggeredStaggerInterrupt)
                RefreshMicroStaggerSpeed();

            LiveHitKnockbackResult liveKnockback = ExplosivePhysicsDomain.ComputeLiveHitKnockback(
                new Float3(effectiveHitDir.x, effectiveHitDir.y, effectiveHitDir.z),
                amount,
                Bo6KillFeelDomain.GetCaliberBaseSpeedMps(weaponId),
                effectiveDismemberZone,
                Archetype);
            if (liveKnockback.PeakStaggerSpeedMps > 0.05f)
            {
                var pushVel = new Vector3(liveKnockback.ImpulseVelocityXZ.X, 0f, liveKnockback.ImpulseVelocityXZ.Z);
                float pushDuration = isMelee ? 0.16f : 0.11f;
                if (_shoveDecayTimer <= 0f || pushVel.sqrMagnitude > _shoveVelocity.sqrMagnitude)
                {
                    _shoveVelocity = pushVel;
                    _shoveDecayTimer = Mathf.Max(_shoveDecayTimer, pushDuration);
                }
            }

            if (_match != null)
                awardedSpDelta = _match.NotifyZombieHitForSlot(attacker, outcome.FeedbackTier, attackerSlot);
            return false;
        }

        public void ApplyIncendiaryBurn(float dps, float durationSeconds, CoopPlayerController attacker)
        {
            if (IsDead || dps <= 0f || durationSeconds <= 0f)
                return;

            _burnDps = Mathf.Max(_burnDps, dps);
            _burnTimer = Mathf.Max(_burnTimer, durationSeconds);
            if (attacker != null)
                _burnAttacker = attacker;
        }

        public void ApplyCryoChill(float durationSeconds, float shatterDamageBonus)
        {
            if (IsDead || durationSeconds <= 0f)
                return;

            _slowTimer = Mathf.Max(_slowTimer, durationSeconds);
            _cryoShatterBonus = Mathf.Max(_cryoShatterBonus, shatterDamageBonus);
        }

        public void ApplyArcChainStun(float stunSeconds, int bonusDamage, CoopPlayerController attacker)
        {
            if (IsDead)
                return;

            if (Archetype == ZombieArchetype.Howler)
                _archetypeBehaviors?.OnHeadshotInterrupt();

            if (stunSeconds > 0f && Archetype != ZombieArchetype.SignalHusk)
                ForceStagger(stunSeconds);

            if (bonusDamage > 0)
            {
                CommitDamageInternal(
                    bonusDamage,
                    HitZoneKind.Torso,
                    isHeadshot: false,
                    isMelee: false,
                    AmmoModType.None,
                    attacker,
                    notifyExternalBinder: true,
                    hitPoint: BodyWorldCenter,
                    hitDirection: Vector3.up,
                    hasExplicitHitVectors: true,
                    out _,
                    out _);
            }
        }

        public void ApplyArcDisruptorStun(float stunSeconds, int damage, CoopPlayerController attacker, int attackerSlot = 0)
        {
            if (IsDead)
                return;

            if (Archetype == ZombieArchetype.Howler)
                _archetypeBehaviors?.OnHeadshotInterrupt();

            float effectiveStun = Archetype == ZombieArchetype.SignalHusk
                ? stunSeconds * BalanceCatalog.ArcDisruptorBossStunScale
                : stunSeconds;

            if (effectiveStun > 0f)
            {
                ForceStagger(effectiveStun);
                _electroStunTimer = Mathf.Max(_electroStunTimer, effectiveStun);
                ApplyElectroStunVisual(true);
            }

            if (damage > 0)
            {
                CommitDamageInternal(
                    damage,
                    HitZoneKind.Torso,
                    isHeadshot: false,
                    isMelee: false,
                    AmmoModType.None,
                    attacker,
                    notifyExternalBinder: true,
                    hitPoint: BodyWorldCenter,
                    hitDirection: Vector3.up,
                    hasExplicitHitVectors: true,
                    attackerSlot,
                    out _,
                    out _,
                    out _);
            }
        }

        private void ApplyElectroStunVisual(bool stunned)
        {
            _electroStunVisualActive = stunned;
            if (_renderers == null || _propBlock == null)
                return;

            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
                if (_eyeGlowController != null && _eyeGlowController.OwnsRenderer(_renderers[i])) continue;
                _renderers[i].GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorShaderId, stunned ? new Color(0.18f, 0.88f, 1.00f, 1f) : _baseColors[i]);
                _renderers[i].SetPropertyBlock(_propBlock);
            }
        }

        public void ApplyPermanentArmorShatter()
        {
            if (IsDead || Archetype != ZombieArchetype.ArmoredRiot)
                return;

            _archetypeBehaviors?.NotifyPermanentArmorShatter();
        }

        public void ApplyAmmoModBonusDamage(int bonusDamage, CoopPlayerController attacker)
        {
            if (IsDead || bonusDamage <= 0)
                return;

            CommitDamageInternal(
                bonusDamage,
                HitZoneKind.Torso,
                isHeadshot: false,
                isMelee: false,
                AmmoModType.None,
                attacker,
                notifyExternalBinder: true,
                hitPoint: BodyWorldCenter,
                hitDirection: Vector3.up,
                hasExplicitHitVectors: true,
                out _,
                out _);
        }

        public void SetEyeEmissiveContrastMultiplier(float multiplier)
        {
            _eyeGlowController?.SetIntensityMultiplier(multiplier);
            if (_cachedHeadEyeRenderers == null || _propBlock == null || Archetype != ZombieArchetype.Stalker)
                return;

            Color eyeEmission = new Color(0.15f, 0.92f, 1.00f, 1f) * Mathf.Max(0.1f, multiplier);
            for (int i = 0; i < _cachedHeadEyeRenderers.Length; i++)
            {
                Renderer r = _cachedHeadEyeRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(EmissionColorShaderId, eyeEmission);
                r.SetPropertyBlock(_propBlock);
            }
        }

        public void SetDeadEyeWeakpointHighlight(bool active)
        {
            if (_deadEyeWeakpointHighlighted == active || _cachedHitboxes == null || _propBlock == null)
                return;

            _deadEyeWeakpointHighlighted = active;
            Color highlight = active ? new Color(0.82f, 0.36f, 1.0f, 1.0f) * 1.4f : Color.black;
            for (int i = 0; i < _cachedHitboxes.Length; i++)
            {
                CoopZombieHitbox hb = _cachedHitboxes[i];
                if (hb == null) continue;
                if (hb.Zone != HitZoneKind.Head && hb.Zone != HitZoneKind.BossNodule)
                    continue;
                Renderer r = _cachedHitboxRenderers != null && i < _cachedHitboxRenderers.Length ? _cachedHitboxRenderers[i] : null;
                if (r == null) continue;
                r.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(EmissionColorShaderId, highlight);
                r.SetPropertyBlock(_propBlock);
            }
        }

        public void ApplyShoveStagger(float durationSeconds, Vector3 shoveDirection, float pushDistanceMeters = 0.65f)
        {
            if (IsDead || durationSeconds <= 0f || Archetype == ZombieArchetype.SignalHusk)
                return;

            ClearActiveTearStrain();
            _kineticMechanics.CancelAttackCommit();
            _staggerTimer = Mathf.Max(_staggerTimer, durationSeconds);
            _attackCooldown = Mathf.Max(_attackCooldown, durationSeconds);
            _hitFlashTimer = Mathf.Max(_hitFlashTimer, 0.08f);
            LocomotionPhase = CoopZombieLocomotionPhase.Staggered;
            CurrentAnimState = ZombieAnimState.Stagger;
            ApplyHitFlash(true);

            Vector3 flatDir = shoveDirection;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.0001f && pushDistanceMeters > 0f)
            {
                const float pushDuration = 0.18f;
                _shoveDecayTimer = pushDuration;
                _shoveVelocity = flatDir.normalized * (pushDistanceMeters / pushDuration);
            }

            if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                _navAgent.ResetPath();

            _externalBinder?.ApplyShoveStagger(durationSeconds, shoveDirection, pushDistanceMeters);
        }

        public bool ApplyTacticalShove(
            float pushDistanceMeters,
            float staggerDurationSec,
            Vector3 shoveDirection,
            bool interruptedWindup)
        {
            if (IsDead)
                return false;

            ClearActiveTearStrain();
            _kineticMechanics.CancelAttackCommit();

            bool wasWindup = interruptedWindup || _meleeWindupState.Phase == ZombieMeleePhase.Windup;
            if (wasWindup)
                CancelMeleeWindupFromStagger();

            float safeStagger = Mathf.Max(0.15f, staggerDurationSec);
            _staggerTimer = Mathf.Max(_staggerTimer, safeStagger);
            _attackCooldown = Mathf.Max(_attackCooldown, safeStagger);
            _hitFlashTimer = Mathf.Max(_hitFlashTimer, 0.08f);
            LocomotionPhase = CoopZombieLocomotionPhase.Staggered;
            CurrentAnimState = ZombieAnimState.Stagger;
            ApplyHitFlash(true);

            Vector3 flatDir = shoveDirection;
            flatDir.y = 0f;
            if (flatDir.sqrMagnitude > 0.0001f && pushDistanceMeters > 0f)
            {
                const float pushDuration = 0.20f;
                _shoveDecayTimer = pushDuration;
                _shoveVelocity = flatDir.normalized * (pushDistanceMeters / pushDuration);
            }

            if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                _navAgent.ResetPath();

            EnsureLocationalHitReactionController().ApplyExternalStagger(safeStagger, flatDir, wasWindup);
            RefreshMicroStaggerSpeed();
            _externalBinder?.ApplyShoveStagger(safeStagger, flatDir, pushDistanceMeters);
            return true;
        }

        public bool ApplyExplosiveBlastDamage(
            in ZombieBlastEvaluation blastEval,
            Vector3 blastCenter,
            CoopPlayerController attacker,
            int attackerSlot,
            out bool limbSevered,
            out bool killed)
        {
            limbSevered = false;
            killed = false;
            if (!blastEval.InRadius || IsDead)
                return false;

            var launchVel = new Vector3(
                blastEval.LaunchVelocity.X,
                blastEval.LaunchVelocity.Y,
                blastEval.LaunchVelocity.Z);
            Vector3 launchDir = launchVel.sqrMagnitude > 0.0001f ? launchVel.normalized : Vector3.up;
            var angularDeg = new Vector3(
                blastEval.AngularImpulseDegPerSec.X,
                blastEval.AngularImpulseDegPerSec.Y,
                blastEval.AngularImpulseDegPerSec.Z);

            HitZoneKind targetHitZone = blastEval.PrimaryStruckZone switch
            {
                LimbZone.Head => HitZoneKind.Head,
                LimbZone.LeftUpperArm => HitZoneKind.LeftArm,
                LimbZone.LeftForearm => HitZoneKind.LeftArm,
                LimbZone.RightUpperArm => HitZoneKind.RightArm,
                LimbZone.RightForearm => HitZoneKind.RightArm,
                LimbZone.RightLeg => HitZoneKind.RightLeg,
                _ => HitZoneKind.LeftLeg
            };

            bool isPointBlankOverkill = blastEval.IsFatalOverkill
                && blastEval.NormalizedProximity >= 0.65f
                && Archetype != ZombieArchetype.SignalHusk;
            bool obliteratesHead = (blastEval.SeverMask & DismembermentMask.HeadObliterated) != 0 || isPointBlankOverkill;
            if (obliteratesHead && Archetype != ZombieArchetype.SignalHusk)
                targetHitZone = HitZoneKind.Head;

            int appliedDmg = isPointBlankOverkill
                ? Mathf.Max(Mathf.RoundToInt(blastEval.Damage), Mathf.CeilToInt(CurrentHealth + 50f))
                : Mathf.Max(1, Mathf.RoundToInt(blastEval.Damage));

            DismemberHitOutcome damageOutcome;
            try
            {
                _suppressStandardRagdollInCommit = true;
                killed = CommitDamageInternal(
                    appliedDmg,
                    targetHitZone,
                    isHeadshot: targetHitZone == HitZoneKind.Head,
                    isMelee: false,
                    AmmoModType.None,
                    attacker,
                    notifyExternalBinder: true,
                    hitPoint: BodyWorldCenter,
                    hitDirection: launchDir,
                    hasExplicitHitVectors: true,
                    attackerSlot,
                    out _,
                    out damageOutcome,
                    out _);
            }
            finally
            {
                _suppressStandardRagdollInCommit = false;
            }

            limbSevered = damageOutcome.LimbSevered;

            EnsureOrganicDismembermentController();
            EnsureGore02Controllers();

            if (killed || blastEval.NormalizedProximity >= 0.30f)
            {
                DismembermentMask extraSevered = _organicDismembermentController.ApplyExplosiveDismembermentMask(blastEval.SeverMask);
                if (extraSevered != DismembermentMask.None)
                {
                    limbSevered = true;
                    DismembermentMask unspawnedMask = extraSevered;
                    if (_dismemberBridge != null && damageOutcome.NewlySeveredFlag != DismemberFlags.None)
                    {
                        byte already = damageOutcome.NewlySeveredFlag;
                        if ((already & DismemberFlags.Head) != 0) unspawnedMask &= ~DismembermentMask.HeadObliterated;
                        if ((already & DismemberFlags.LArm) != 0) unspawnedMask &= ~(DismembermentMask.LeftUpperArm | DismembermentMask.LeftForearm);
                        if ((already & DismemberFlags.RArm) != 0) unspawnedMask &= ~(DismembermentMask.RightUpperArm | DismembermentMask.RightForearm);
                        if ((already & DismemberFlags.LLeg) != 0) unspawnedMask &= ~DismembermentMask.LeftLeg;
                        if ((already & DismemberFlags.RLeg) != 0) unspawnedMask &= ~DismembermentMask.RightLeg;
                    }
                    if (unspawnedMask != DismembermentMask.None)
                        SpawnSeveredLimbChunksForMask(unspawnedMask, launchVel);
                    if (!CoopGoreSettings.ReducedGoreEnabled)
                    {
                        CoopBallisticGibPool.EnsureInstance().SpawnGibBurst(
                            BodyWorldCenter,
                            launchDir,
                            (extraSevered & DismembermentMask.HeadObliterated) != 0,
                            Mathf.Clamp(launchVel.magnitude * 0.9f, 5.5f, 11.5f),
                            transform.position.y,
                            (uint)Mathf.Abs(EntityId * 7919 + 17));
                    }
                    if (IsHostAuthority)
                        _dismembermentNetSync?.PublishState(_organicDismembermentController.CurrentMask, launchDir);
                }
            }

            if (killed)
            {
                _hitFlashTimer = 0f;
                ApplyHitFlash(false);
                _eyeGlowController?.TriggerDeathExtinguish(0f);
                if (_archetypeBehaviors != null)
                {
                    _archetypeBehaviors.OnOwnerDied();
                    _archetypeBehaviors.enabled = false;
                }
                if (_bossController != null)
                {
                    _bossController.OnOwnerDied();
                    _bossController.enabled = false;
                }
                _crawlerTransition?.CancelStumbleForDeath();
                _hitReactionPresenter?.CancelFlinchForDeath();
                DisableAllHitboxColliders();
                _hitReactionPresenter?.DisableAllColliders();

                CoopZombiePoolManager poolManager = _match != null ? _match.ZombiePoolManager : null;
                bool launchedRagdoll = false;
                if (_regionalRagdollController != null)
                {
                    _regionalRagdollController.EnsureInitialized();
                    if (_regionalRagdollController.ActivateExplosiveBlastRagdoll(
                        blastEval.PrimaryStruckZone,
                        _organicDismembermentController.CurrentMask,
                        blastCenter,
                        launchVel,
                        angularDeg))
                    {
                        launchedRagdoll = true;
                        CoopZombieDeathCorpsePool.EnsureInstance().TrackActiveRagdollCorpse(
                            this,
                            _regionalRagdollController,
                            poolManager,
                            _hitReactionPresenter);
                    }
                }

                if (!launchedRagdoll)
                {
                    ExecuteDeathCollapsePresentation(
                        poolManager,
                        launchDir,
                        weaponId: null,
                        isMelee: false,
                        Vector3.Distance(transform.position, blastCenter),
                        (blastEval.SeverMask & DismembermentMask.HeadObliterated) != 0);
                }

                if (IsHostAuthority)
                {
                    _dismembermentNetSync?.PublishExplosiveGore(
                        KillFeedbackType.ExplosiveOverkill,
                        blastEval.PrimaryStruckZone,
                        Mathf.Clamp(launchVel.magnitude, 6.0f, ExplosivePhysicsDomain.MaxSafeLaunchSpeedMps),
                        launchDir);
                }
            }
            else
            {
                if ((_organicDismembermentController.CurrentMask & (DismembermentMask.LeftLeg | DismembermentMask.RightLeg)) != 0)
                    ApplyOrganicCrawlerTransition();
                var pushVel = new Vector3(launchVel.x, 0f, launchVel.z) * 0.72f;
                if (pushVel.sqrMagnitude > 0.04f)
                {
                    _shoveVelocity = pushVel;
                    _shoveDecayTimer = Mathf.Max(_shoveDecayTimer, 0.24f);
                }
                ForceStagger(0.75f);
            }

            return true;
        }

        private void SpawnSeveredLimbChunksForMask(
            DismembermentMask severedMask,
            Vector3 baseLaunchVel,
            string weaponId = null,
            bool isMelee = false)
        {
            if (CoopGoreSettings.ReducedGoreEnabled || severedMask == DismembermentMask.None)
                return;

            CoopSeveredLimbPool limbPool = _match != null && _match.SeveredLimbPool != null
                ? _match.SeveredLimbPool
                : CoopSeveredLimbPool.EnsureInstance();
            if (limbPool == null)
                return;

            Color tint = ResolveBodyTintColor();
            float weaponMult = !string.IsNullOrEmpty(weaponId)
                ? CoopSeveredLimbPool.GetWeaponLimbImpulseMultiplier(weaponId, isMelee)
                : 1.0f;
            float impulseScale = Mathf.Clamp(Mathf.Max(baseLaunchVel.magnitude * 0.24f, weaponMult), 1.0f, 2.8f);
            Vector3 dir = baseLaunchVel.sqrMagnitude > 0.0001f ? baseLaunchVel.normalized : Vector3.up;

            TrySpawnBlastChunk(limbPool, severedMask, DismembermentMask.HeadObliterated, LimbZone.Head, DismemberFlags.Head, dir, new Color(0.32f, 0.08f, 0.07f, 1f), impulseScale);
            TrySpawnBlastChunk(limbPool, severedMask, DismembermentMask.LeftUpperArm | DismembermentMask.LeftForearm, LimbZone.LeftUpperArm, DismemberFlags.LArm, dir, tint, impulseScale);
            TrySpawnBlastChunk(limbPool, severedMask, DismembermentMask.RightUpperArm | DismembermentMask.RightForearm, LimbZone.RightUpperArm, DismemberFlags.RArm, dir, tint, impulseScale);
            TrySpawnBlastChunk(limbPool, severedMask, DismembermentMask.LeftLeg, LimbZone.LeftLeg, DismemberFlags.LLeg, dir, tint, impulseScale);
            TrySpawnBlastChunk(limbPool, severedMask, DismembermentMask.RightLeg, LimbZone.RightLeg, DismemberFlags.RLeg, dir, tint, impulseScale);
        }

        private void TrySpawnBlastChunk(
            CoopSeveredLimbPool limbPool,
            DismembermentMask severedMask,
            DismembermentMask maskCheck,
            LimbZone zone,
            byte legacyFlag,
            Vector3 dir,
            Color tint,
            float impulseScale)
        {
            if ((severedMask & maskCheck) == 0)
                return;

            _organicDismembermentController.TryGetZoneBoneWorldPose(zone, out Vector3 bonePos, out Quaternion boneRot);
            limbPool.TrySpawnSeveredLimb(
                legacyFlag,
                bonePos,
                boneRot,
                dir,
                tint,
                BalanceCatalog.SeveredLimbLifetimeSeconds,
                impulseScale,
                out _);
        }

        private Color ResolveBodyTintColor()
        {
            Color fallback = new Color(0.32f, 0.42f, 0.34f, 1f);
            if (_renderers == null || _baseColors == null)
                return fallback;

            int count = Mathf.Min(_renderers.Length, _baseColors.Length);
            bool hasCandidate = false;
            Color bestCandidate = fallback;

            for (int i = 0; i < count; i++)
            {
                Renderer r = _renderers[i];
                if (r == null)
                    continue;
                if (_eyeGlowController != null && _eyeGlowController.OwnsRenderer(r))
                    continue;
                if (r.name.IndexOf("EyeGlow", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;

                Color c = _baseColors[i];
                if (c.r > 1.2f || c.g > 1.2f || c.b > 1.2f)
                    continue;

                var clamped = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), 1f);
                if (r is SkinnedMeshRenderer)
                    return clamped;

                if (!hasCandidate)
                {
                    bestCandidate = clamped;
                    hasCandidate = true;
                }
            }

            return hasCandidate ? bestCandidate : fallback;
        }

        private void ApplyLungeDisplacement(Vector3 displacement)
        {
            float dist = displacement.magnitude;
            if (dist <= 0.0001f)
                return;

            Vector3 probeOrigin = transform.position + Vector3.up * 0.9f;
            const int worldMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
            int hits = Physics.RaycastNonAlloc(probeOrigin, displacement / dist, _steeringHitBuffer, dist + 0.40f, worldMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                Collider col = _steeringHitBuffer[i].collider;
                if (col == null || col.isTrigger)
                    continue;
                if (col.transform.root == transform.root)
                    continue;
                if (col.TryGetComponent<CoopZombieHitbox>(out _) || col.TryGetComponent<CoopZombieAgent>(out _))
                    continue;
                return;
            }

            if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                _navAgent.Move(displacement);
            else
                transform.position += displacement;
        }

        private void TickShoveDisplacement(float dt)
        {
            if (_shoveDecayTimer <= 0f || dt <= 0f)
                return;

            float stepDt = Mathf.Min(dt, _shoveDecayTimer);
            _shoveDecayTimer -= stepDt;

            Vector3 displacement = _shoveVelocity * stepDt;
            float dist = displacement.magnitude;
            if (dist > 0.0001f)
            {
                Vector3 probeOrigin = transform.position + Vector3.up * 0.9f;
                const int wallMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
                bool blockedByWall = false;
                int hits = Physics.RaycastNonAlloc(
                    probeOrigin,
                    displacement / dist,
                    _steeringHitBuffer,
                    dist + 0.35f,
                    wallMask,
                    QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                {
                    Collider col = _steeringHitBuffer[i].collider;
                    if (col == null || col.isTrigger)
                        continue;
                    if (col.transform.root == transform.root)
                        continue;
                    if (col.TryGetComponent<CoopZombieHitbox>(out _) || col.TryGetComponent<CoopZombieAgent>(out _))
                        continue;
                    blockedByWall = true;
                    break;
                }

                if (!blockedByWall)
                {
                    if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                        _navAgent.Move(displacement);
                    else
                        transform.position += displacement;
                }
            }

            if (_shoveDecayTimer <= 0f)
                _shoveVelocity = Vector3.zero;
        }

        private void RefreshExternalDriverCache()
        {
            if (_externalDriver == null || _externalBinder == null)
            {
                ICoopZombieDriver[] drivers = GetComponents<ICoopZombieDriver>();
                for (int i = 0; i < drivers.Length; i++)
                {
                    if (!ReferenceEquals(drivers[i], this))
                    {
                        _externalDriver = drivers[i];
                        _externalBinder = drivers[i] as ICoopZombieDriverBinder;
                        break;
                    }
                }

                if (_externalBinder == null)
                    _externalBinder = GetComponent<ICoopZombieDriverBinder>();
            }

            if (_dismemberBridge == null)
                _dismemberBridge = GetComponent<ICoopDismembermentBridge>() ?? GetComponentInChildren<ICoopDismembermentBridge>(true);

            if (_tacticalBrain == null)
                _tacticalBrain = GetComponent<ITacticalAiBrain>();
        }

        private void EnsureVisualAndHitboxes(CoopPolygonThemeCatalog catalog)
        {
            bool hasCustomModel = GetComponentInChildren<Renderer>(true) != null;
            if (!hasCustomModel)
            {
                float scale = Archetype == ZombieArchetype.SignalHusk ? 1.35f :
                              Archetype == ZombieArchetype.ArmoredRiot ? 1.12f : 1.0f;
                Color bodyColor = catalog != null ? catalog.GetZombieColor(Archetype) : new Color(0.32f, 0.44f, 0.34f);
                Material bodyMat = catalog != null ? catalog.CreateRuntimeLitMaterial(bodyColor, 0.2f) : null;
                Material eyeMat = catalog != null ? catalog.CreateRuntimeLitMaterial(Color.red, 0.1f, new Color(1.4f, 0.15f, 0.1f)) : null;
                TrackOwnedRuntimeMaterial(bodyMat);
                TrackOwnedRuntimeMaterial(eyeMat);

                GameObject torso = GameObject.CreatePrimitive(PrimitiveType.Cube);
                torso.name = "ZombieBody";
                torso.transform.SetParent(transform, false);
                torso.transform.localPosition = new Vector3(0f, 0.96f * scale, 0f);
                torso.transform.localScale = new Vector3(0.54f * scale, 0.78f * scale, 0.34f * scale);
                if (bodyMat != null) torso.GetComponent<Renderer>().sharedMaterial = bodyMat;
                torso.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.Torso);

                GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                head.name = "ZombieHead";
                head.transform.SetParent(transform, false);
                head.transform.localPosition = new Vector3(0f, 1.62f * scale, 0f);
                head.transform.localScale = new Vector3(0.36f * scale, 0.36f * scale, 0.36f * scale);
                if (bodyMat != null) head.GetComponent<Renderer>().sharedMaterial = bodyMat;
                head.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.Head);

                GameObject leftArm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                leftArm.name = "ZombieLeftArm";
                leftArm.transform.SetParent(transform, false);
                leftArm.transform.localPosition = new Vector3(-0.42f * scale, 0.96f * scale, 0f);
                leftArm.transform.localScale = new Vector3(0.20f * scale, 0.72f * scale, 0.20f * scale);
                if (bodyMat != null) leftArm.GetComponent<Renderer>().sharedMaterial = bodyMat;
                leftArm.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.LeftArm);

                GameObject rightArm = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rightArm.name = "ZombieRightArm";
                rightArm.transform.SetParent(transform, false);
                rightArm.transform.localPosition = new Vector3(0.42f * scale, 0.96f * scale, 0f);
                rightArm.transform.localScale = new Vector3(0.20f * scale, 0.72f * scale, 0.20f * scale);
                if (bodyMat != null) rightArm.GetComponent<Renderer>().sharedMaterial = bodyMat;
                rightArm.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.RightArm);

                GameObject leftLeg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                leftLeg.name = "ZombieLeftLeg";
                leftLeg.transform.SetParent(transform, false);
                leftLeg.transform.localPosition = new Vector3(-0.17f * scale, 0.29f * scale, 0f);
                leftLeg.transform.localScale = new Vector3(0.22f * scale, 0.58f * scale, 0.22f * scale);
                if (bodyMat != null) leftLeg.GetComponent<Renderer>().sharedMaterial = bodyMat;
                leftLeg.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.LeftLeg);

                GameObject rightLeg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                rightLeg.name = "ZombieRightLeg";
                rightLeg.transform.SetParent(transform, false);
                rightLeg.transform.localPosition = new Vector3(0.17f * scale, 0.29f * scale, 0f);
                rightLeg.transform.localScale = new Vector3(0.22f * scale, 0.58f * scale, 0.22f * scale);
                if (bodyMat != null) rightLeg.GetComponent<Renderer>().sharedMaterial = bodyMat;
                rightLeg.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.RightLeg);

                if (Archetype == ZombieArchetype.SignalHusk)
                {
                    GameObject nodule = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    nodule.name = "Hitbox_BossNodule";
                    nodule.transform.SetParent(transform, false);
                    nodule.transform.localPosition = new Vector3(0f, 1.45f, -0.35f);
                    nodule.transform.localScale = new Vector3(0.38f, 0.38f, 0.38f);
                    Material noduleMat = catalog != null
                        ? catalog.CreateRuntimeLitMaterial(new Color(0.85f, 0.18f, 0.45f, 1f), 0.3f, new Color(1.5f, 0.25f, 0.65f))
                        : null;
                    TrackOwnedRuntimeMaterial(noduleMat);
                    if (noduleMat != null) nodule.GetComponent<Renderer>().sharedMaterial = noduleMat;
                    nodule.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.BossNodule);
                }

                // Glowing low-poly eyes for instant dark-arena readability
                _cachedHeadEyeRenderers = new Renderer[2];
                int eyeIndex = 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    eye.name = "EyeGlow";
                    Collider eyeCol = eye.GetComponent<Collider>();
                    if (eyeCol != null)
                    {
                        if (Application.isPlaying)
                            Destroy(eyeCol);
                        else
                            DestroyImmediate(eyeCol);
                    }
                    eye.transform.SetParent(head.transform, false);
                    eye.transform.localPosition = new Vector3(side * 0.24f, 0.12f, 0.48f);
                    eye.transform.localScale = new Vector3(0.18f, 0.14f, 0.12f);
                    Renderer eyeRend = eye.GetComponent<Renderer>();
                    if (eyeMat != null) eyeRend.sharedMaterial = eyeMat;
                    _cachedHeadEyeRenderers[eyeIndex++] = eyeRend;
                }
            }
            else
            {
                // Attach separated 6-zone + optional nodule hitboxes for imported POLYGON skeletal/mesh prefabs
                CoopZombieHitbox[] existing = GetComponentsInChildren<CoopZombieHitbox>(true);
                if (existing.Length == 0)
                {
                    CreateCapsuleHitbox("Hitbox_Torso", new Vector3(0f, 0.96f, 0f), 0.32f, 0.78f, HitZoneKind.Torso);
                    CreateSphereHitbox("Hitbox_Head", new Vector3(0f, 1.62f, 0f), 0.22f, HitZoneKind.Head);
                    CreateCapsuleHitbox("Hitbox_LeftArm", new Vector3(-0.42f, 0.96f, 0f), 0.12f, 0.68f, HitZoneKind.LeftArm);
                    CreateCapsuleHitbox("Hitbox_RightArm", new Vector3(0.42f, 0.96f, 0f), 0.12f, 0.68f, HitZoneKind.RightArm);
                    CreateCapsuleHitbox("Hitbox_LeftLeg", new Vector3(-0.17f, 0.34f, 0f), 0.14f, 0.66f, HitZoneKind.LeftLeg);
                    CreateCapsuleHitbox("Hitbox_RightLeg", new Vector3(0.17f, 0.34f, 0f), 0.14f, 0.66f, HitZoneKind.RightLeg);
                }
                else
                {
                    for (int i = 0; i < existing.Length; i++)
                    {
                        CoopZombieHitbox hb = existing[i];
                        if (hb != null && hb.Agent == null)
                            hb.Bind(this, InferHitZoneFromName(hb.gameObject.name));
                    }
                }

                if (Archetype == ZombieArchetype.SignalHusk)
                {
                    bool hasNodule = false;
                    for (int i = 0; i < existing.Length; i++)
                    {
                        if (existing[i] != null && existing[i].Zone == HitZoneKind.BossNodule)
                        {
                            hasNodule = true;
                            break;
                        }
                    }

                    if (!hasNodule)
                        CreateSphereHitbox("Hitbox_BossNodule", new Vector3(0f, 1.45f, -0.35f), 0.24f, HitZoneKind.BossNodule);
                }
            }

            if (!_hitboxesCached)
                CacheHitboxHierarchy();
        }

        private static HitZoneKind InferHitZoneFromName(string hitboxName)
        {
            if (string.IsNullOrEmpty(hitboxName))
                return HitZoneKind.Torso;

            if (hitboxName.IndexOf("Nodule", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return HitZoneKind.BossNodule;
            if (hitboxName.IndexOf("Head", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return HitZoneKind.Head;
            if (hitboxName.IndexOf("Armor", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                hitboxName.IndexOf("Vest", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return HitZoneKind.ArmorVest;
            if (hitboxName.IndexOf("LeftArm", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                hitboxName.IndexOf("LArm", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return HitZoneKind.LeftArm;
            if (hitboxName.IndexOf("RightArm", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                hitboxName.IndexOf("RArm", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return HitZoneKind.RightArm;
            if (hitboxName.IndexOf("LeftLeg", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                hitboxName.IndexOf("LLeg", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return HitZoneKind.LeftLeg;
            if (hitboxName.IndexOf("RightLeg", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                hitboxName.IndexOf("RLeg", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return HitZoneKind.RightLeg;

            return HitZoneKind.Torso;
        }

        private void CreateCapsuleHitbox(string hitboxName, Vector3 localPos, float radius, float height, HitZoneKind zone)
        {
            var go = new GameObject(hitboxName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var col = go.AddComponent<CapsuleCollider>();
            col.radius = radius;
            col.height = height;
            go.AddComponent<CoopZombieHitbox>().Bind(this, zone);
        }

        private void CreateSphereHitbox(string hitboxName, Vector3 localPos, float radius, HitZoneKind zone)
        {
            var go = new GameObject(hitboxName);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos;
            var col = go.AddComponent<SphereCollider>();
            col.radius = radius;
            go.AddComponent<CoopZombieHitbox>().Bind(this, zone);
        }

        private void CacheHitboxHierarchy()
        {
            _cachedHitboxes = GetComponentsInChildren<CoopZombieHitbox>(true);
            int count = _cachedHitboxes.Length;
            _cachedHitboxColliders = new Collider[count];
            _cachedHitboxLocalPositions = new Vector3[count];
            _cachedHitboxRenderers = new Renderer[count];

            for (int i = 0; i < count; i++)
            {
                CoopZombieHitbox hb = _cachedHitboxes[i];
                if (hb == null)
                    continue;

                _cachedHitboxColliders[i] = hb.GetComponent<Collider>();
                _cachedHitboxLocalPositions[i] = hb.transform.localPosition;
                _cachedHitboxRenderers[i] = hb.GetComponent<Renderer>();
            }

            _hitboxesCached = count > 0;
        }

        private void RestoreHitboxesForSpawn()
        {
            if (!_hitboxesCached)
                return;

            for (int i = 0; i < _cachedHitboxes.Length; i++)
            {
                if (_cachedHitboxes[i] != null && _cachedHitboxes[i].transform.parent == transform)
                    _cachedHitboxes[i].transform.localPosition = _cachedHitboxLocalPositions[i];

                if (_cachedHitboxColliders[i] != null)
                    _cachedHitboxColliders[i].enabled = true;

                if (_cachedHitboxRenderers[i] != null)
                    _cachedHitboxRenderers[i].enabled = true;
            }

            if (_cachedHeadEyeRenderers != null)
            {
                for (int i = 0; i < _cachedHeadEyeRenderers.Length; i++)
                {
                    if (_cachedHeadEyeRenderers[i] != null)
                        _cachedHeadEyeRenderers[i].enabled = true;
                }
            }
        }

        private void ApplyCrawlerHitboxPosture(bool crawler)
        {
            if (!_hitboxesCached)
                return;

            for (int i = 0; i < _cachedHitboxes.Length; i++)
            {
                CoopZombieHitbox hb = _cachedHitboxes[i];
                if (hb == null || hb.transform.parent != transform)
                    continue;

                Vector3 basePos = _cachedHitboxLocalPositions[i];
                if (!crawler)
                {
                    hb.transform.localPosition = basePos;
                    continue;
                }

                switch (hb.Zone)
                {
                    case HitZoneKind.Head:
                        hb.transform.localPosition = new Vector3(basePos.x, 0.42f, basePos.z + 0.35f);
                        break;
                    case HitZoneKind.Torso:
                    case HitZoneKind.ArmorVest:
                        hb.transform.localPosition = new Vector3(basePos.x, 0.32f, basePos.z);
                        break;
                    case HitZoneKind.LeftArm:
                    case HitZoneKind.RightArm:
                        hb.transform.localPosition = new Vector3(basePos.x, 0.34f, basePos.z + 0.18f);
                        break;
                    case HitZoneKind.LeftLeg:
                    case HitZoneKind.RightLeg:
                        hb.transform.localPosition = new Vector3(basePos.x, 0.24f, basePos.z - 0.25f);
                        break;
                    case HitZoneKind.BossNodule:
                        hb.transform.localPosition = new Vector3(basePos.x, 0.45f, basePos.z);
                        break;
                }
            }
        }

        private void DisableHitboxesForSeverFlag(byte severFlag)
        {
            if (severFlag == DismemberFlags.None || _cachedHitboxes == null)
                return;

            for (int i = 0; i < _cachedHitboxes.Length; i++)
            {
                CoopZombieHitbox hb = _cachedHitboxes[i];
                if (hb == null)
                    continue;

                byte zoneFlag = DismemberFlags.FromHitZone(hb.Zone);
                if (zoneFlag != DismemberFlags.None && (severFlag & zoneFlag) != 0)
                {
                    if (_cachedHitboxColliders[i] != null)
                        _cachedHitboxColliders[i].enabled = false;
                }
            }
        }

        private void HidePrimitiveRenderersForSeverFlag(byte severFlag)
        {
            if (severFlag == DismemberFlags.None || _cachedHitboxes == null)
                return;

            for (int i = 0; i < _cachedHitboxes.Length; i++)
            {
                CoopZombieHitbox hb = _cachedHitboxes[i];
                if (hb == null)
                    continue;

                byte zoneFlag = DismemberFlags.FromHitZone(hb.Zone);
                if (zoneFlag != DismemberFlags.None && (severFlag & zoneFlag) != 0)
                {
                    if (_cachedHitboxRenderers[i] != null)
                        _cachedHitboxRenderers[i].enabled = false;
                }
            }

            if ((severFlag & DismemberFlags.Head) != 0)
            {
                _eyeGlowController?.SetHeadPopped(true);
                if (_cachedHeadEyeRenderers != null)
                {
                    for (int i = 0; i < _cachedHeadEyeRenderers.Length; i++)
                    {
                        if (_cachedHeadEyeRenderers[i] != null)
                            _cachedHeadEyeRenderers[i].enabled = false;
                    }
                }
            }
        }

        private void DisableAllHitboxColliders()
        {
            if (_cachedHitboxColliders == null)
                return;

            for (int i = 0; i < _cachedHitboxColliders.Length; i++)
            {
                if (_cachedHitboxColliders[i] != null)
                    _cachedHitboxColliders[i].enabled = false;
            }
        }

        private bool IsAuxiliaryNonBodyRenderer(Renderer r)
        {
            if (r == null || r is ParticleSystemRenderer)
                return true;

            if (_eyeGlowController != null && _eyeGlowController.OwnsRenderer(r))
                return true;

            string n = r.gameObject.name;
            return string.Equals(n, "LeftEyeGlow", StringComparison.Ordinal)
                || string.Equals(n, "RightEyeGlow", StringComparison.Ordinal)
                || string.Equals(n, "EyeGlow", StringComparison.Ordinal)
                || string.Equals(n, "StalkerEyeGlow_L", StringComparison.Ordinal)
                || string.Equals(n, "StalkerEyeGlow_R", StringComparison.Ordinal)
                || string.Equals(n, "HowlerThroatGlow", StringComparison.Ordinal)
                || string.Equals(n, "BossNoduleGlow", StringComparison.Ordinal)
                || string.Equals(n, "SignalHuskShockwaveRing", StringComparison.Ordinal)
                || n.StartsWith("GoreStump", StringComparison.Ordinal)
                || n.StartsWith("JaggedStump_", StringComparison.Ordinal);
        }

        private void ApplyHitFlash(bool flash)
        {
            if (_renderers == null || _propBlock == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
                if (_eyeGlowController != null && _eyeGlowController.OwnsRenderer(_renderers[i])) continue;
                _renderers[i].GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorShaderId, flash ? new Color(0.95f, 0.32f, 0.28f, 1f) : _baseColors[i]);
                _renderers[i].SetPropertyBlock(_propBlock);
            }
        }

        private void FacePoint(Vector3 point, float dt)
        {
            Vector3 d = point - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.0001f)
            {
                Quaternion target = Quaternion.LookRotation(d.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, target, dt * 10f);
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public ZombieMeleeStepResult StepMeleeWindupForTesting(float distToTarget, bool targetAlive, float dt)
        {
            return StepMeleeWindupInternal(distToTarget, targetAlive, dt);
        }

        private void BeginMeleeWindup(
            in ZombieMeleeArchetypeConfig meleeCfg,
            float distToTarget,
            int damage,
            float knockbackMps,
            bool isKick)
        {
            if (_crawlerTransition != null && !_crawlerTransition.CanDealMeleeDamage)
                return;

            ZombieMeleeStepResult startRes = _meleeWindupState.Step(
                in meleeCfg,
                distToTarget,
                isTargetAlive: true,
                isZombieAlive: !IsDead,
                dt: 0f);
            if (!startRes.StartedTelegraph)
                return;

            _pendingWindupDamage = damage;
            _pendingWindupKnockbackMps = knockbackMps;
            _kineticMechanics.StartAttackCommit(isKick);
            LocomotionPhase = isKick ? CoopZombieLocomotionPhase.KickAttack : CoopZombieLocomotionPhase.AttackSwing;
            CurrentAnimState = isKick ? ZombieAnimState.KickAttack : ZombieAnimState.Attack;
            _attackCooldown = Mathf.Max(
                MeleeAttackCooldownSeconds,
                (isKick ? CoopZombieKineticMechanics.KickAnimHoldSeconds : CoopZombieKineticMechanics.AttackAnimHoldSeconds) + 0.15f);

            PlaySpatialTelegraphSnarl();
            TelegraphSnarlCount++;
        }

        private ZombieMeleeStepResult StepMeleeWindupInternal(float distToTarget, bool targetAlive, float dt)
        {
            if (_crawlerTransition != null && !_crawlerTransition.CanDealMeleeDamage)
            {
                _meleeWindupState.CancelAndReset();
                _pendingWindupDamage = 0;
                _pendingWindupKnockbackMps = 0f;
                return default;
            }

            ZombieMeleeArchetypeConfig meleeCfg = ActiveMeleeConfig;
            ZombieMeleeStepResult step = _meleeWindupState.Step(in meleeCfg, distToTarget, targetAlive, !IsDead, dt);

            if (step.StartedTelegraph)
            {
                PlaySpatialTelegraphSnarl();
                TelegraphSnarlCount++;
            }

            if (step.TriggeredImpactHit)
            {
                MeleeHitsLandedCount++;
                _match?.NotifyPlayerDamaged(_pendingWindupDamage, transform.position, Archetype, _pendingWindupKnockbackMps);
                Vector3 hitDir = _targetPlayer != null ? (_targetPlayer.position - transform.position) : transform.forward;
                CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.ZombieHeavyHit, transform.position, hitDir);
                _pendingWindupDamage = 0;
                _pendingWindupKnockbackMps = 0f;
            }
            else if (step.TriggeredWhiff)
            {
                MeleeWhiffCount++;
                PlaySpatialAirWhiff();
                _pendingWindupDamage = 0;
                _pendingWindupKnockbackMps = 0f;
            }

            return step;
        }

        private void EnsureTelegraphAudioSource()
        {
            if (_telegraphAudioSource != null)
                return;

            var childGo = new GameObject("SFeel03_ZombieTelegraphAudio");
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

        private void PlaySpatialTelegraphSnarl()
        {
            EnsureTelegraphAudioSource();
            AudioClip clip = CoopProceduralDamageSfx.GetZombieSnarlClip();
            if (_telegraphAudioSource != null && clip != null)
            {
                _telegraphPitchSeed = _telegraphPitchSeed * 1664525u + 1013904223u;
                float u = (_telegraphPitchSeed & 0xFFFFu) / 65535f;
                _telegraphAudioSource.pitch = Mathf.Lerp(0.92f, 1.08f, u);
                _telegraphAudioSource.PlayOneShot(clip, 0.78f);
            }
        }

        private void PlaySpatialAirWhiff()
        {
            EnsureTelegraphAudioSource();
            AudioClip clip = CoopProceduralDamageSfx.GetZombieWhiffClip();
            if (_telegraphAudioSource != null && clip != null)
            {
                _telegraphPitchSeed = _telegraphPitchSeed * 1664525u + 1013904223u;
                float u = (_telegraphPitchSeed & 0xFFFFu) / 65535f;
                _telegraphAudioSource.pitch = Mathf.Lerp(0.95f, 1.06f, u);
                _telegraphAudioSource.PlayOneShot(clip, 0.65f);
            }
        }
    }
}
