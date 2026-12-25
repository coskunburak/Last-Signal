using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Bridge
{
    /// <summary>
    /// S013 Bridge adapter linking Co-op Zombies host-authoritative simulation (CoopZombieAgent)
    /// to LastSignal.Runtime components (ZombieHealth, ZombieNavigation, Animator, Audio).
    /// Enforces host-only NavMesh authority, zero-alloc state-hashed animation transitions,
    /// Tier 1 ThreatCritical + zombie spatial audio, and idempotent ZombieHealth &lt;-&gt; Escrow sync.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ZombieRuntimeAdapter : MonoBehaviour, ICoopZombieDriver, ICoopZombieDriverBinder
    {
        private static readonly int IdleHash = Animator.StringToHash("Idle");
        private static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
        private static readonly int RunHash = Animator.StringToHash("Run");
        private static readonly int CrawlHash = Animator.StringToHash("Crawl");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int KickAttackHash = Animator.StringToHash("KickAttack");
        private static readonly int AttackAlternateHash = Animator.StringToHash("AttackAlternate");
        private static readonly int TearBarricadeHash = Animator.StringToHash("TearBarricade");
        private static readonly int VaultWindowHash = Animator.StringToHash("VaultWindow");
        private static readonly int TurnHash = Animator.StringToHash("Turn");
        private static readonly int HitReactHash = Animator.StringToHash("HitReact");
        private static readonly int DeathHash = Animator.StringToHash("Death");
        private static readonly int FlyingBackDeathHash = Animator.StringToHash("FlyingBackDeath");
        private static readonly int EmptyOverlayHash = Animator.StringToHash("Empty");
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        private static readonly int LocomotionSpeedHash = Animator.StringToHash("LocomotionSpeed");
        private static readonly int CrawlSpeedHash = Animator.StringToHash("CrawlSpeed");
        private static readonly int AttackSpeedHash = Animator.StringToHash("AttackSpeed");
        private static readonly int KickSpeedHash = Animator.StringToHash("KickSpeed");
        private static readonly int TurnSpeedHash = Animator.StringToHash("TurnSpeed");
        private static readonly int TurnMirrorHash = Animator.StringToHash("TurnMirror");
        private static readonly int HitReactSpeedHash = Animator.StringToHash("HitReactSpeed");

        private const float RunnerThreatIntervalSeconds = 3.5f;
        private const float HowlerThreatIntervalSeconds = 5.5f;
        private const float SignalHuskThreatIntervalSeconds = 6.5f;
        private const float WalkStrideMeters = 1.35f;
        private const float CrawlStrideMeters = 0.85f;
        private const float HitReactDurationSeconds = 0.42f;

        private CoopZombieAgent _agent;
        private NavMeshAgent _navAgent;
        private ZombieNavigation _legacyNavigation;
        private ZombieHealth _zombieHealth;
        private ZombieDismemberment _zombieDismemberment;
        private ZombieController _legacyController;
        private ZombieAnimationPresenter _legacyAnimationPresenter;
        private Animator _animator;
        private Transform _chestBone;
        private Transform _headBone;
        private Renderer[] _renderers;
        private CoopZombieHitbox[] _hitboxes;
        private MaterialPropertyBlock _propBlock;

        private CoopZombieMatchController _match;
        private CoopPriorityAudioDirector _audioDirector;
        private CoopAudioCatalogAsset _audioCatalog;

        public CoopBarricadeWindow BoundBarricade { get; private set; }
        public Transform BoundTargetPlayer { get; private set; }
        public CoopPolygonThemeCatalog BoundThemeCatalog { get; private set; }

        private bool _componentsCached;
        private bool _healthSubscribed;
        private bool _forwardingDamageToHealth;
        private float _maxHp = 100f;
        private float _moveSpeed = 1.8f;
        private int _lastLayer0StateHash;
        private int _lastObservedTearCycleCount;
        private int _lastAttackSequenceId = -1;
        private float _plankAimPitch;
        private float _smoothedMoveSpeed;
        private float _currentHitReactWeight;
        private CoopZombieLocomotionPhase _lastPhase = CoopZombieLocomotionPhase.Idle;
        private float _hitReactTimer;
        private float _threatCueTimer;
        private float _strideAccumulated;
        private Vector3 _lastPos;
        private bool _hasLastPos;
        private Vector3 _remoteTargetPos;
        private float _remoteTargetYaw;
        private bool _hasRemoteSnapshot;
        private bool _useFlyingDeath;
        private bool _hasMoveSpeedParam;
        private bool _hasLocomotionSpeedParam;
        private bool _hasCrawlSpeedParam;
        private bool _hasAttackSpeedParam;
        private bool _hasKickSpeedParam;
        private bool _hasTurnSpeedParam;
        private bool _hasTurnMirrorParam;
        private bool _hasHitReactSpeedParam;

        public int EntityId { get; private set; }
        public ZombieArchetype Archetype { get; private set; }
        public float CurrentHp { get; private set; }
        public bool IsAlive { get; private set; } = true;
        public bool IsCrawler { get; private set; }
        public byte DismemberMask { get; private set; }

        public bool IsHostAuthority { get; private set; } = true;
        public bool NavMeshAgentEnabled => _navAgent != null && _navAgent.enabled;
        public ZombieAnimState CurrentAnimState { get; private set; } = ZombieAnimState.Idle;

        private void Awake()
        {
            EnsureCachedComponents();
            DisableLegacyAutonomousComponents();
        }

        private void OnEnable()
        {
            EnsureCachedComponents();
            SubscribeHealthEvents();
        }

        private void OnDisable()
        {
            UnsubscribeHealthEvents();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            if (_hitReactTimer > 0f)
            {
                _hitReactTimer = Mathf.Max(0f, _hitReactTimer - dt);
                if (_hitReactTimer <= 0f)
                    ClearHitReactOverlay();
            }

            if (_animator != null && _animator.isActiveAndEnabled && _animator.layerCount > 1)
            {
                float targetWeight = _hitReactTimer > 0f ? 1f : 0f;
                float rampSpeed = targetWeight > _currentHitReactWeight ? 20f : 8f;
                if (!Mathf.Approximately(_currentHitReactWeight, targetWeight))
                {
                    _currentHitReactWeight = Mathf.MoveTowards(_currentHitReactWeight, targetWeight, dt * rampSpeed);
                    _animator.SetLayerWeight(1, _currentHitReactWeight);
                }
            }

            if (IsAlive && _animator != null && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController != null)
            {
                bool isMovingPhase = _lastPhase == CoopZombieLocomotionPhase.ApproachWindow ||
                                     _lastPhase == CoopZombieLocomotionPhase.ChaseTarget ||
                                     _lastPhase == CoopZombieLocomotionPhase.InvestigateDecoy;
                if (isMovingPhase && !IsCrawler &&
                    _navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh && !_navAgent.isStopped &&
                    _navAgent.velocity.sqrMagnitude > 0.04f)
                {
                    float vel = Mathf.Sqrt(_navAgent.velocity.x * _navAgent.velocity.x + _navAgent.velocity.z * _navAgent.velocity.z);
                    _smoothedMoveSpeed = Mathf.MoveTowards(_smoothedMoveSpeed, vel, dt * 10f);
                    ApplyLocomotionParameters(_smoothedMoveSpeed, isCrawler: false);
                }

                if ((_lastPhase == CoopZombieLocomotionPhase.TearBarricade ||
                     _lastPhase == CoopZombieLocomotionPhase.SpecialTelegraph) &&
                    _lastLayer0StateHash != 0 &&
                    !_animator.IsInTransition(0))
                {
                    AnimatorStateInfo stateInfo = _animator.GetCurrentAnimatorStateInfo(0);
                    if (!stateInfo.loop && stateInfo.shortNameHash == _lastLayer0StateHash && stateInfo.normalizedTime >= 0.95f)
                        _animator.Play(_lastLayer0StateHash, 0, 0f);
                }
            }

            if (!IsHostAuthority && _hasRemoteSnapshot && _agent == null && IsAlive)
            {
                float blend = Mathf.Min(1f, dt * 15f);
                transform.position = Vector3.Lerp(transform.position, _remoteTargetPos, blend);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _remoteTargetYaw, 0f), blend);
            }
        }

        private void LateUpdate()
        {
            if (_animator == null || !_animator.isActiveAndEnabled || _chestBone == null)
                return;

            float targetPitch = 0f;
            if (IsAlive && _lastPhase == CoopZombieLocomotionPhase.TearBarricade && _agent != null)
            {
                Vector3 delta = _agent.ActiveBarricadePlankWorldPos - _chestBone.position;
                float horiz = Mathf.Max(0.25f, Mathf.Sqrt(delta.x * delta.x + delta.z * delta.z));
                targetPitch = Mathf.Clamp(-Mathf.Atan2(delta.y, horiz) * Mathf.Rad2Deg, -18f, 28f);
            }

            _plankAimPitch = Mathf.MoveTowards(_plankAimPitch, targetPitch, Time.deltaTime * 140f);
            if (Mathf.Abs(_plankAimPitch) > 0.1f)
            {
                Vector3 rightAxis = transform.right;
                _chestBone.rotation = Quaternion.AngleAxis(_plankAimPitch * 0.70f, rightAxis) * _chestBone.rotation;
                if (_headBone != null)
                    _headBone.rotation = Quaternion.AngleAxis(_plankAimPitch * 0.30f, rightAxis) * _headBone.rotation;
            }
        }

        public void BindAgentContext(
            CoopZombieAgent agent,
            CoopZombieMatchController match,
            CoopBarricadeWindow barricade,
            Transform targetPlayer,
            CoopPolygonThemeCatalog catalog)
        {
            EnsureCachedComponents();
            DisableLegacyAutonomousComponents();

            _agent = agent;
            _match = match;
            BoundBarricade = barricade;
            BoundTargetPlayer = targetPlayer;
            BoundThemeCatalog = catalog;

            BindChildHitboxes(agent);
            CacheAudioDirectorOnce(match, targetPlayer);
        }

        public void ConfigureAuthority(bool isHostAuthority)
        {
            EnsureCachedComponents();
            IsHostAuthority = isHostAuthority;

            DisableLegacyAutonomousComponents();

            if (!isHostAuthority)
            {
                if (_navAgent != null)
                    _navAgent.enabled = false;
                return;
            }

            bool inVault = _agent != null && _agent.LocomotionPhase == CoopZombieLocomotionPhase.VaultWindow;
            if (_navAgent != null && IsAlive && !inVault)
            {
                if (!_navAgent.enabled)
                    _navAgent.enabled = true;

                if (NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 3.0f, NavMesh.AllAreas))
                {
                    if (!_navAgent.isOnNavMesh || (transform.position - navHit.position).sqrMagnitude > 0.01f)
                        _navAgent.Warp(navHit.position);
                }

                _navAgent.autoRepath = false;
                _navAgent.updateRotation = true;
                _navAgent.stoppingDistance = 0.15f;
                _navAgent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
                _navAgent.speed = EffectiveMoveSpeed();
            }
        }

        public void InitializeSpawn(int entityId, ZombieArchetype archetype, float maxHp, float moveSpeed, Vector3 spawnPosition)
        {
            EnsureCachedComponents();
            SubscribeHealthEvents();
            DisableLegacyAutonomousComponents();

            EntityId = entityId;
            Archetype = archetype;
            _maxHp = Mathf.Max(1f, maxHp);
            CurrentHp = _maxHp;
            _moveSpeed = Mathf.Max(0.1f, moveSpeed);
            IsAlive = true;
            IsCrawler = false;
            DismemberMask = 0;
            _useFlyingDeath = false;
            _lastLayer0StateHash = 0;
            _lastObservedTearCycleCount = 0;
            _lastAttackSequenceId = -1;
            _plankAimPitch = 0f;
            _smoothedMoveSpeed = 0f;
            _currentHitReactWeight = 0f;
            _lastPhase = CoopZombieLocomotionPhase.Idle;
            _hitReactTimer = 0f;
            _strideAccumulated = 0f;
            _hasRemoteSnapshot = false;
            _threatCueTimer = GetInitialThreatDelay(archetype, entityId);

            if ((transform.position - spawnPosition).sqrMagnitude > 0.0001f)
                transform.position = spawnPosition;
            _lastPos = transform.position;
            _hasLastPos = true;

            if (_zombieHealth != null)
                _zombieHealth.ConfigureMaxHealth(_maxHp);

            if (_zombieDismemberment != null)
                _zombieDismemberment.ResetState();

            if (_animator != null)
            {
                _animator.enabled = true;
                _animator.applyRootMotion = false;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _animator.Rebind();
                RefreshCachedHumanoidBones();
                CacheAnimatorParameters();
                _animator.speed = 1f;
                if (_animator.layerCount > 1)
                    _animator.SetLayerWeight(1, 0f);
                ApplyLocomotionParameters(0f, isCrawler: false);
                PlayLayer0State(IdleHash, immediate: true);
                _animator.Update(0f);
            }

            CurrentAnimState = ZombieAnimState.Idle;
            ConfigureAuthority(IsHostAuthority);

            if (archetype == ZombieArchetype.Howler)
                EmitThreatCue(ZombieArchetype.Howler);
            else if (archetype == ZombieArchetype.SignalHusk)
                EmitThreatCue(ZombieArchetype.SignalHusk);
        }

        public void TickHostSimulation(float deltaTime, Vector3 targetPosition, bool hasValidTarget)
        {
            if (!IsHostAuthority || !IsAlive || deltaTime <= 0f)
                return;

            if (_agent == null)
            {
                if (hasValidTarget && _navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh)
                {
                    _navAgent.isStopped = false;
                    _navAgent.speed = EffectiveMoveSpeed();
                    _navAgent.SetDestination(targetPosition);
                }

                float speed = _navAgent != null && _navAgent.enabled ? _navAgent.velocity.magnitude : (hasValidTarget ? EffectiveMoveSpeed() : 0f);
                CoopZombieLocomotionPhase phase = hasValidTarget ? CoopZombieLocomotionPhase.ChaseTarget : CoopZombieLocomotionPhase.Idle;
                SetLocomotionState(phase, speed, IsCrawler);
            }

            OnTimeSlicedHostTick(deltaTime, targetPosition, hasValidTarget);
        }

        public void OnTimeSlicedHostTick(float sliceDt, Vector3 targetPosition, bool hasValidTarget)
        {
            if (!IsHostAuthority || !IsAlive || sliceDt <= 0f)
                return;

            TickThreatCue(sliceDt);
            TickStrideFootsteps();
        }

        public void SetLocomotionState(CoopZombieLocomotionPhase phase, float moveSpeed, bool isCrawler)
        {
            if (phase == CoopZombieLocomotionPhase.Dead &&
                _agent != null &&
                _agent.DeathCollapseDriver != null &&
                _agent.DeathCollapseDriver.IsCollapsing)
            {
                CurrentAnimState = ZombieAnimState.Dead;
                return;
            }

            IsCrawler = isCrawler;
            bool phaseChanged = phase != _lastPhase;
            _lastPhase = phase;

            ZombieAnimState nextAnim;
            int targetHash;

            switch (phase)
            {
                case CoopZombieLocomotionPhase.Dead:
                    nextAnim = ZombieAnimState.Dead;
                    targetHash = _useFlyingDeath && CanPlayAnimatorState(0, FlyingBackDeathHash)
                        ? FlyingBackDeathHash
                        : DeathHash;
                    break;

                case CoopZombieLocomotionPhase.Staggered:
                    nextAnim = ZombieAnimState.Stagger;
                    targetHash = isCrawler
                        ? CrawlHash
                        : (_lastLayer0StateHash != 0 ? _lastLayer0StateHash : IdleHash);
                    if (phaseChanged)
                        TriggerHitReactOverlay();
                    break;

                case CoopZombieLocomotionPhase.AttackSwing:
                    if (isCrawler)
                    {
                        nextAnim = ZombieAnimState.Crawl;
                        targetHash = CrawlHash;
                        ApplyCrawlSpeedParameter(1.85f);
                        if (phaseChanged)
                            EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieAttackClips : null);
                    }
                    else
                    {
                        nextAnim = ZombieAnimState.Attack;
                        bool useAlt = _agent != null && _agent.KineticMechanics.UseAlternateSwipe;
                        targetHash = useAlt && CanPlayAnimatorState(0, AttackAlternateHash)
                            ? AttackAlternateHash
                            : AttackHash;
                        int seqId = _agent != null ? _agent.KineticMechanics.AttackSequenceId : 0;
                        ApplyAttackSpeedParameter(Archetype == ZombieArchetype.Runner ? 2.15f : 1.95f);
                        if (phaseChanged || seqId != _lastAttackSequenceId)
                        {
                            _lastAttackSequenceId = seqId;
                            EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieAttackClips : null);
                            ForceCrossFadeLayer0State(targetHash, 0.07f);
                        }
                    }
                    break;

                case CoopZombieLocomotionPhase.KickAttack:
                    if (isCrawler)
                    {
                        nextAnim = ZombieAnimState.Crawl;
                        targetHash = CrawlHash;
                        ApplyCrawlSpeedParameter(1.85f);
                        if (phaseChanged)
                            EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieAttackClips : null);
                    }
                    else
                    {
                        nextAnim = ZombieAnimState.KickAttack;
                        targetHash = CanPlayAnimatorState(0, KickAttackHash)
                            ? KickAttackHash
                            : (CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : AttackHash);
                        int seqId = _agent != null ? _agent.KineticMechanics.AttackSequenceId : 0;
                        ApplyKickSpeedParameter(2.15f);
                        if (phaseChanged || seqId != _lastAttackSequenceId)
                        {
                            _lastAttackSequenceId = seqId;
                            EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieAttackClips : null);
                            ForceCrossFadeLayer0State(targetHash, 0.07f);
                        }
                    }
                    break;

                case CoopZombieLocomotionPhase.Turn:
                    if (isCrawler)
                    {
                        nextAnim = ZombieAnimState.Crawl;
                        targetHash = CrawlHash;
                        ApplyCrawlSpeedParameter(1.0f);
                    }
                    else
                    {
                        nextAnim = ZombieAnimState.Turn;
                        targetHash = CanPlayAnimatorState(0, TurnHash) ? TurnHash : LocomotionHash;
                        if (phaseChanged && targetHash == TurnHash && _animator != null && _animator.isActiveAndEnabled)
                        {
                            if (_hasTurnMirrorParam)
                                _animator.SetBool(TurnMirrorHash, _agent != null && _agent.KineticMechanics.TurnMirror);
                            if (_hasTurnSpeedParam)
                                _animator.SetFloat(TurnSpeedHash, 2.35f);
                            ForceCrossFadeLayer0State(TurnHash, 0.08f);
                        }
                    }
                    break;

                case CoopZombieLocomotionPhase.TearBarricade:
                {
                    nextAnim = ZombieAnimState.TearBarricade;
                    targetHash = CanPlayAnimatorState(0, TearBarricadeHash)
                        ? TearBarricadeHash
                        : (CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : AttackHash);
                    int cycleCount = _agent != null ? _agent.BarricadeTearCycleCount : 0;
                    if (phaseChanged || cycleCount != _lastObservedTearCycleCount)
                    {
                        _lastObservedTearCycleCount = cycleCount;
                        ForceCrossFadeLayer0State(targetHash, 0.10f);
                    }
                    break;
                }

                case CoopZombieLocomotionPhase.VaultWindow:
                    if (!isCrawler && CanPlayAnimatorState(0, VaultWindowHash))
                    {
                        nextAnim = ZombieAnimState.Walk;
                        targetHash = VaultWindowHash;
                        if (phaseChanged)
                            ForceCrossFadeLayer0State(targetHash, 0.08f);
                    }
                    else
                    {
                        nextAnim = isCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Walk;
                        targetHash = isCrawler ? CrawlHash : LocomotionHash;
                    }
                    break;

                case CoopZombieLocomotionPhase.VaultCover:
                    nextAnim = isCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Run;
                    targetHash = isCrawler ? CrawlHash : RunHash;
                    if (isCrawler)
                        ApplyCrawlSpeedParameter(1.1f);
                    else
                        ApplyLocomotionParameters(Mathf.Max(3.6f, moveSpeed), isCrawler: false);
                    break;

                case CoopZombieLocomotionPhase.SpecialTelegraph:
                    nextAnim = ZombieAnimState.SpecialTelegraph;
                    targetHash = CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : IdleHash;
                    break;

                case CoopZombieLocomotionPhase.ApproachWindow:
                case CoopZombieLocomotionPhase.ChaseTarget:
                case CoopZombieLocomotionPhase.InvestigateDecoy:
                    if (isCrawler)
                    {
                        nextAnim = ZombieAnimState.Crawl;
                        targetHash = CrawlHash;
                        ApplyCrawlSpeedParameter(Mathf.Clamp(moveSpeed / 0.85f, 0.70f, 1.40f));
                    }
                    else
                    {
                        float resolvedSpeed = ResolveDrivenMoveSpeed(moveSpeed);
                        _smoothedMoveSpeed = resolvedSpeed;
                        ApplyLocomotionParameters(resolvedSpeed, isCrawler: false);
                        if (resolvedSpeed >= 3.45f)
                        {
                            nextAnim = ZombieAnimState.Run;
                            targetHash = RunHash;
                        }
                        else
                        {
                            nextAnim = ZombieAnimState.Walk;
                            targetHash = LocomotionHash;
                        }
                    }
                    break;

                default:
                    if (isCrawler)
                    {
                        nextAnim = ZombieAnimState.Crawl;
                        targetHash = CrawlHash;
                        ApplyCrawlSpeedParameter(0.12f);
                    }
                    else
                    {
                        nextAnim = ZombieAnimState.Idle;
                        targetHash = IdleHash;
                        _smoothedMoveSpeed = 0f;
                        ApplyLocomotionParameters(0f, isCrawler: false);
                    }
                    break;
            }

            CurrentAnimState = nextAnim;
            if (_animator != null && _animator.isActiveAndEnabled)
            {
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (UsesLegacyClipSpeedFallback())
                {
                    if (targetHash == CrawlHash)
                        _animator.speed = Mathf.Clamp(moveSpeed / 0.85f, 0.85f, 1.35f);
                    else if (targetHash == RunHash)
                        _animator.speed = Mathf.Clamp(moveSpeed / 4.0f, 0.90f, 1.45f);
                    else if (targetHash == LocomotionHash)
                        _animator.speed = Mathf.Clamp(moveSpeed / 1.6f, 0.85f, 1.65f);
                    else
                        _animator.speed = 1.0f;
                }
                else
                {
                    _animator.speed = 1.0f;
                }
            }

            PlayLayer0State(targetHash, immediate: phase == CoopZombieLocomotionPhase.Dead);
        }

        public void ApplyAuthoritativeDamage(float damage, byte hitZone, out bool severedToCrawler, out bool killed)
        {
            if (_agent != null && _agent.IsAlive)
            {
                _agent.ApplyAuthoritativeDamage(damage, hitZone, out severedToCrawler, out killed);
                return;
            }

            HitZoneKind zone = (HitZoneKind)hitZone;
            bool isHeadshot = zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule;
            NotifyDamageCommitted(damage, zone, isHeadshot, isMelee: false, AmmoModType.None, attacker: null, out killed);
            severedToCrawler = IsCrawler;
        }

        public void NotifyDamageCommitted(
            float appliedDamage,
            HitZoneKind hitZone,
            bool isHeadshot,
            bool isMelee,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            out bool killed)
        {
            EnsureCachedComponents();
            killed = false;

            if (!IsAlive || appliedDamage <= 0f)
                return;

            _useFlyingDeath = isHeadshot || appliedDamage >= _maxHp * 0.5f;

            if (_zombieHealth != null && _zombieHealth.IsAlive)
            {
                Vector3 center = transform.position + Vector3.up * 1.0f;
                Vector3 sourcePos = attacker != null
                    ? attacker.transform.position + Vector3.up * 1.5f
                    : center - (transform.forward.sqrMagnitude > 0.0001f ? transform.forward : Vector3.forward);

                Vector3 dir = center - sourcePos;
                if (dir.sqrMagnitude < 0.0001f)
                    dir = transform.forward.sqrMagnitude > 0.0001f ? transform.forward : Vector3.forward;
                else
                    dir.Normalize();

                Vector3 hitPoint = isHeadshot ? transform.position + Vector3.up * 1.62f : center;
                var info = new DamageInfo
                {
                    Amount = appliedDamage,
                    BaseAmount = appliedDamage,
                    Multiplier = 1f,
                    ShotId = 0,
                    HitCollider = null,
                    Direction = dir,
                    Region = isHeadshot ? DamageRegion.Head : DamageRegion.Body,
                    BodyPart = MapHitZoneToBodyPart(hitZone),
                    Category = isMelee ? DamageCategory.Melee : DamageCategory.Bullet,
                    SourcePosition = sourcePos,
                    HitPoint = hitPoint,
                    HitNormal = -dir,
                    Instigator = attacker != null ? attacker.gameObject : null
                };

                _forwardingDamageToHealth = true;
                try
                {
                    _zombieHealth.ReceiveDamage(info);
                }
                finally
                {
                    _forwardingDamageToHealth = false;
                }

                CurrentHp = _zombieHealth.CurrentHealth;
                IsAlive = _zombieHealth.IsAlive;
                killed = !IsAlive;
            }
            else
            {
                CurrentHp = Mathf.Max(0f, CurrentHp - appliedDamage);
                killed = CurrentHp <= 0f;
                IsAlive = !killed;
            }

            if (_agent != null && !_agent.IsAlive)
                killed = true;

            SyncDismembermentFromLegacy();

            if (killed)
            {
                IsAlive = false;
                if (_navAgent != null && _navAgent.enabled)
                    _navAgent.enabled = false;
                SetLocomotionState(CoopZombieLocomotionPhase.Dead, 0f, IsCrawler);
                EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieDeathClips : null);
            }
            else
            {
                TriggerHitReactOverlay();
                EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieHurtClips : null);
            }
        }

        public void ApplyShoveStagger(float durationSeconds, Vector3 shoveDirection, float pushDistanceMeters)
        {
            if (!IsAlive || durationSeconds <= 0f)
                return;

            SetLocomotionState(CoopZombieLocomotionPhase.Staggered, 0f, IsCrawler);
            TriggerHitReactOverlay(durationSeconds);
        }

        public void ApplyRemoteSnapshot(Vector3 position, float yawDegrees, byte animState, byte dismemberMask, float healthRatio, bool reducedGore)
        {
            EnsureCachedComponents();
            _remoteTargetPos = position;
            _remoteTargetYaw = yawDegrees;
            _hasRemoteSnapshot = true;

            byte sanitizedMask = (byte)(dismemberMask & DismemberFlags.ValidMask);
            DismemberMask = sanitizedMask;
            ZombieAnimState remoteState = (ZombieAnimState)animState;
            CurrentHp = Mathf.Clamp01(healthRatio) * Mathf.Max(1f, _maxHp);
            IsAlive = remoteState != ZombieAnimState.Dead && healthRatio > 0f;
            IsCrawler = IsAlive && (remoteState == ZombieAnimState.Crawl || DismemberFlags.HasAnyLeg(sanitizedMask));
            CurrentAnimState = remoteState;

            int targetHash;
            switch (remoteState)
            {
                case ZombieAnimState.Walk:
                    targetHash = IsCrawler ? CrawlHash : LocomotionHash;
                    ApplyLocomotionParameters(IsCrawler ? 0f : 1.8f, IsCrawler);
                    break;
                case ZombieAnimState.Run:
                    targetHash = IsCrawler ? CrawlHash : RunHash;
                    ApplyLocomotionParameters(IsCrawler ? 0f : 4.2f, IsCrawler);
                    break;
                case ZombieAnimState.Crawl:
                    targetHash = CrawlHash;
                    ApplyCrawlSpeedParameter(1.0f);
                    break;
                case ZombieAnimState.Attack:
                    targetHash = IsCrawler ? CrawlHash : AttackHash;
                    break;
                case ZombieAnimState.KickAttack:
                    targetHash = IsCrawler
                        ? CrawlHash
                        : (CanPlayAnimatorState(0, KickAttackHash)
                            ? KickAttackHash
                            : (CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : AttackHash));
                    break;
                case ZombieAnimState.Turn:
                    targetHash = IsCrawler
                        ? CrawlHash
                        : (CanPlayAnimatorState(0, TurnHash) ? TurnHash : LocomotionHash);
                    break;
                case ZombieAnimState.TearBarricade:
                    targetHash = CanPlayAnimatorState(0, TearBarricadeHash)
                        ? TearBarricadeHash
                        : (CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : AttackHash);
                    break;
                case ZombieAnimState.Stagger:
                    targetHash = IsCrawler
                        ? CrawlHash
                        : (_lastLayer0StateHash != 0 ? _lastLayer0StateHash : IdleHash);
                    TriggerHitReactOverlay();
                    break;
                case ZombieAnimState.SpecialTelegraph:
                    targetHash = CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : IdleHash;
                    break;
                case ZombieAnimState.Dead:
                    targetHash = _useFlyingDeath && CanPlayAnimatorState(0, FlyingBackDeathHash)
                        ? FlyingBackDeathHash
                        : DeathHash;
                    break;
                default:
                    targetHash = IsCrawler ? CrawlHash : IdleHash;
                    ApplyLocomotionParameters(0f, IsCrawler);
                    break;
            }

            PlayLayer0State(targetHash, immediate: remoteState == ZombieAnimState.Dead);
        }

        public void ResetForDespawn()
        {
            _forwardingDamageToHealth = false;
            _hasRemoteSnapshot = false;
            _hitReactTimer = 0f;
            _strideAccumulated = 0f;
            _hasLastPos = false;
            _lastLayer0StateHash = 0;
            _lastObservedTearCycleCount = 0;
            _lastAttackSequenceId = -1;
            _plankAimPitch = 0f;
            _smoothedMoveSpeed = 0f;
            _currentHitReactWeight = 0f;
            _lastPhase = CoopZombieLocomotionPhase.Idle;
            CurrentAnimState = ZombieAnimState.Idle;
            IsAlive = false;

            if (_animator != null && _animator.layerCount > 1)
                _animator.SetLayerWeight(1, 0f);

            ClearRendererPropertyBlocks();
        }

        private void ClearRendererPropertyBlocks()
        {
            if (_renderers == null || _propBlock == null)
                return;

            _propBlock.Clear();
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null)
                    _renderers[i].SetPropertyBlock(_propBlock);
            }
        }

        private void OnLegacyHealthDamageCommitted(DamageReceipt receipt)
        {
            if (_forwardingDamageToHealth)
                return;

            CurrentHp = _zombieHealth != null ? _zombieHealth.CurrentHealth : 0f;
            IsAlive = _zombieHealth != null && _zombieHealth.IsAlive && !receipt.Terminal;
            SyncDismembermentFromLegacy();

            HitZoneKind hitZone = MapBodyPartToHitZone(receipt.Hit.BodyPart, receipt.Hit.Region);
            bool isHeadshot = hitZone == HitZoneKind.Head || hitZone == HitZoneKind.BossNodule;
            bool isMelee = receipt.Hit.Category == DamageCategory.Melee;
            CoopPlayerController attacker = receipt.Hit.Instigator != null
                ? receipt.Hit.Instigator.GetComponentInParent<CoopPlayerController>()
                : null;

            _useFlyingDeath = isHeadshot || receipt.AppliedDamage >= _maxHp * 0.5f;

            if (_agent != null && _agent.IsAlive)
            {
                float forwardDamage = receipt.Terminal
                    ? Mathf.Max(receipt.AppliedDamage, _agent.CurrentHealth)
                    : receipt.AppliedDamage;

                if (forwardDamage > 0f)
                {
                    _agent.ReceiveExternalHealthDamage(
                        forwardDamage,
                        hitZone,
                        isHeadshot,
                        isMelee,
                        AmmoModType.None,
                        attacker,
                        out _);
                }
            }

            if (receipt.Terminal || !IsAlive)
            {
                IsAlive = false;
                if (_navAgent != null && _navAgent.enabled)
                    _navAgent.enabled = false;
                SetLocomotionState(CoopZombieLocomotionPhase.Dead, 0f, IsCrawler);
                EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieDeathClips : null);
            }
            else
            {
                TriggerHitReactOverlay();
                EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieHurtClips : null);
            }
        }

        private void EnsureCachedComponents()
        {
            if (_componentsCached)
                return;

            _agent = GetComponent<CoopZombieAgent>();
            _navAgent = GetComponent<NavMeshAgent>();
            _legacyNavigation = GetComponent<ZombieNavigation>();
            _zombieHealth = GetComponent<ZombieHealth>();
            _zombieDismemberment = GetComponent<ZombieDismemberment>();
            _legacyController = GetComponent<ZombieController>();
            _legacyAnimationPresenter = GetComponent<ZombieAnimationPresenter>();
            _animator = GetComponentInChildren<Animator>(true);
            RefreshCachedHumanoidBones();
            CacheAnimatorParameters();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _hitboxes = GetComponentsInChildren<CoopZombieHitbox>(true);
            _propBlock = new MaterialPropertyBlock();
            _componentsCached = true;
        }

        private void CacheAnimatorParameters()
        {
            _hasMoveSpeedParam = false;
            _hasLocomotionSpeedParam = false;
            _hasCrawlSpeedParam = false;
            _hasAttackSpeedParam = false;
            _hasKickSpeedParam = false;
            _hasTurnSpeedParam = false;
            _hasTurnMirrorParam = false;
            _hasHitReactSpeedParam = false;

            if (_animator == null || _animator.runtimeAnimatorController == null)
                return;

            int count = _animator.parameterCount;
            for (int i = 0; i < count; i++)
            {
                AnimatorControllerParameter param = _animator.GetParameter(i);
                int hash = param.nameHash;
                if (hash == MoveSpeedHash) _hasMoveSpeedParam = true;
                else if (hash == LocomotionSpeedHash) _hasLocomotionSpeedParam = true;
                else if (hash == CrawlSpeedHash) _hasCrawlSpeedParam = true;
                else if (hash == AttackSpeedHash) _hasAttackSpeedParam = true;
                else if (hash == KickSpeedHash) _hasKickSpeedParam = true;
                else if (hash == TurnSpeedHash) _hasTurnSpeedParam = true;
                else if (hash == TurnMirrorHash) _hasTurnMirrorParam = true;
                else if (hash == HitReactSpeedHash) _hasHitReactSpeedParam = true;
            }
        }

        private bool UsesLegacyClipSpeedFallback()
        {
            return !_hasMoveSpeedParam && !_hasLocomotionSpeedParam && !_hasCrawlSpeedParam;
        }

        private float ResolveDrivenMoveSpeed(float requestedMoveSpeed)
        {
            if (_navAgent != null && _navAgent.enabled && _navAgent.isOnNavMesh && !_navAgent.isStopped &&
                _navAgent.velocity.sqrMagnitude > 0.04f)
            {
                return Mathf.Sqrt(_navAgent.velocity.x * _navAgent.velocity.x + _navAgent.velocity.z * _navAgent.velocity.z);
            }

            return Mathf.Max(0f, requestedMoveSpeed);
        }

        private void ApplyLocomotionParameters(float speed, bool isCrawler)
        {
            if (_animator == null || !_animator.isActiveAndEnabled)
                return;

            if (_hasMoveSpeedParam)
                _animator.SetFloat(MoveSpeedHash, isCrawler ? 0f : speed);

            if (_hasLocomotionSpeedParam)
            {
                float refSpeed = speed >= 3.45f ? 4.0f : 1.6f;
                float scaled = speed > 0.05f ? Mathf.Clamp(speed / refSpeed, 0.70f, 1.55f) : 1.0f;
                _animator.SetFloat(LocomotionSpeedHash, scaled);
            }

            if (isCrawler)
                ApplyCrawlSpeedParameter(speed > 0.05f ? Mathf.Clamp(speed / 0.85f, 0.70f, 1.40f) : 0.12f);
        }

        private void ApplyCrawlSpeedParameter(float speedMul)
        {
            if (_animator != null && _animator.isActiveAndEnabled && _hasCrawlSpeedParam)
                _animator.SetFloat(CrawlSpeedHash, speedMul);
        }

        private void ApplyAttackSpeedParameter(float speedMul)
        {
            if (_animator != null && _animator.isActiveAndEnabled && _hasAttackSpeedParam)
                _animator.SetFloat(AttackSpeedHash, speedMul);
        }

        private void ApplyKickSpeedParameter(float speedMul)
        {
            if (_animator != null && _animator.isActiveAndEnabled && _hasKickSpeedParam)
                _animator.SetFloat(KickSpeedHash, speedMul);
        }

        private void ForceCrossFadeLayer0State(int stateHash, float transitionSeconds)
        {
            if (_agent != null && _agent.DeathCollapseDriver != null && _agent.DeathCollapseDriver.IsCollapsing)
                return;

            if (stateHash == 0 || !CanPlayAnimatorState(0, stateHash))
                return;

            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _lastLayer0StateHash = stateHash;
            _animator.CrossFadeInFixedTime(stateHash, transitionSeconds, 0, 0f);
        }

        private void RefreshCachedHumanoidBones()
        {
            if (_animator == null)
            {
                _chestBone = null;
                _headBone = null;
                return;
            }

            _chestBone = _animator.GetBoneTransform(HumanBodyBones.Chest)
                ?? _animator.GetBoneTransform(HumanBodyBones.Spine);
            _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
        }

        private void DisableLegacyAutonomousComponents()
        {
            if (_legacyController != null && _legacyController.enabled)
            {
                _legacyController.enabled = false;
                // ZombieController.OnDisable calls Shutdown() -> health.SetDamageEnabled(false).
                if (_zombieHealth != null)
                    _zombieHealth.SetDamageEnabled(true);
            }

            if (_legacyAnimationPresenter != null && _legacyAnimationPresenter.enabled)
                _legacyAnimationPresenter.enabled = false;

            if (_legacyNavigation != null && _legacyNavigation.enabled)
                _legacyNavigation.enabled = false;
        }

        private void BindChildHitboxes(CoopZombieAgent agent)
        {
            if (agent == null || _hitboxes == null)
                return;

            for (int i = 0; i < _hitboxes.Length; i++)
            {
                CoopZombieHitbox hb = _hitboxes[i];
                if (hb == null)
                    continue;

                HitZoneKind zone = ResolveHitboxZone(hb);
                hb.Bind(agent, zone);
            }
        }

        private static HitZoneKind ResolveHitboxZone(CoopZombieHitbox hb)
        {
            string goName = hb.gameObject.name;
            if (!string.IsNullOrEmpty(goName))
            {
                if (goName.IndexOf("BossNodule", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return HitZoneKind.BossNodule;
                if (goName.IndexOf("Head", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return HitZoneKind.Head;
                if (goName.IndexOf("LeftLeg", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return HitZoneKind.LeftLeg;
                if (goName.IndexOf("RightLeg", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return HitZoneKind.RightLeg;
                if (goName.IndexOf("LeftArm", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return HitZoneKind.LeftArm;
                if (goName.IndexOf("RightArm", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return HitZoneKind.RightArm;
                if (goName.IndexOf("Armor", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    return HitZoneKind.ArmorVest;
            }

            if (hb.TryGetComponent<ZombieHitRegion>(out ZombieHitRegion region))
                return MapBodyPartToHitZone(region.BodyPart, region.Region);

            return HitZoneKind.Torso;
        }

        private void CacheAudioDirectorOnce(CoopZombieMatchController match, Transform targetPlayer)
        {
            if (_audioDirector != null)
                return;

            if (targetPlayer != null)
            {
                _audioDirector = targetPlayer.GetComponent<CoopPriorityAudioDirector>()
                    ?? targetPlayer.GetComponentInChildren<CoopPriorityAudioDirector>();
            }

            if (_audioDirector == null && match != null)
            {
                _audioDirector = match.GetComponent<CoopPriorityAudioDirector>()
                    ?? match.GetComponentInChildren<CoopPriorityAudioDirector>();
            }

            if (_audioDirector == null)
                _audioDirector = FindAnyObjectByType<CoopPriorityAudioDirector>();

            _audioCatalog = _audioDirector != null ? _audioDirector.Catalog : null;
        }

        private void SubscribeHealthEvents()
        {
            if (_healthSubscribed || _zombieHealth == null)
                return;

            _zombieHealth.DamageCommitted += OnLegacyHealthDamageCommitted;
            _healthSubscribed = true;
        }

        private void UnsubscribeHealthEvents()
        {
            if (!_healthSubscribed || _zombieHealth == null)
                return;

            _zombieHealth.DamageCommitted -= OnLegacyHealthDamageCommitted;
            _healthSubscribed = false;
        }

        public static byte ConvertLegacyMaskToDismemberFlags(int legacyMask)
        {
            byte mask = DismemberFlags.None;
            if ((legacyMask & (1 << (int)ZombieBodyPart.Head)) != 0)
                mask |= DismemberFlags.Head;
            if ((legacyMask & ((1 << (int)ZombieBodyPart.LeftArm) | (1 << (int)ZombieBodyPart.LeftHand))) != 0)
                mask |= DismemberFlags.LArm;
            if ((legacyMask & ((1 << (int)ZombieBodyPart.RightArm) | (1 << (int)ZombieBodyPart.RightHand))) != 0)
                mask |= DismemberFlags.RArm;
            if ((legacyMask & (1 << (int)ZombieBodyPart.LeftLeg)) != 0)
                mask |= DismemberFlags.LLeg;
            if ((legacyMask & (1 << (int)ZombieBodyPart.RightLeg)) != 0)
                mask |= DismemberFlags.RLeg;
            return mask;
        }

        private void SyncDismembermentFromLegacy()
        {
            byte legacyConverted = _zombieDismemberment != null
                ? ConvertLegacyMaskToDismemberFlags(_zombieDismemberment.SeveredPartsMask)
                : DismemberFlags.None;

            byte agentMask = _agent != null
                ? (byte)(_agent.DismemberMask & DismemberFlags.ValidMask)
                : DismemberFlags.None;
            byte mask = (byte)(legacyConverted | agentMask);

            bool isDead = !IsAlive || (_agent != null && _agent.IsDead);
            bool canCrawl = _agent != null
                ? _agent.Archetype != ZombieArchetype.SignalHusk
                : Archetype != ZombieArchetype.SignalHusk;
            bool crawler = !isDead && (
                (_agent != null && _agent.IsCrawler)
                || (canCrawl && DismemberFlags.HasAnyLeg(mask)));

            if (mask != DismemberMask || crawler != IsCrawler)
            {
                DismemberMask = mask;
                IsCrawler = crawler;
                if (_agent != null && (_agent.DismemberMask != mask || _agent.IsCrawler != crawler))
                    _agent.SyncDismemberState(mask, crawler);
            }
        }

        private void PlayLayer0State(int stateHash, bool immediate)
        {
            if (_agent != null && _agent.DeathCollapseDriver != null && _agent.DeathCollapseDriver.IsCollapsing)
                return;

            if (stateHash == 0 || stateHash == _lastLayer0StateHash)
                return;

            if (!CanPlayAnimatorState(0, stateHash))
                return;

            _lastLayer0StateHash = stateHash;
            if (immediate)
                _animator.Play(stateHash, 0, 0f);
            else
                _animator.CrossFadeInFixedTime(stateHash, 0.12f, 0);
        }

        private void TriggerHitReactOverlay(float duration = HitReactDurationSeconds)
        {
            if (!CanPlayAnimatorState(1, HitReactHash))
                return;

            _hitReactTimer = Mathf.Max(_hitReactTimer, duration);
            _currentHitReactWeight = Mathf.Max(_currentHitReactWeight, 0.65f);
            _animator.SetLayerWeight(1, _currentHitReactWeight);
            if (_hasHitReactSpeedParam)
                _animator.SetFloat(HitReactSpeedHash, 1.85f);
            _animator.Play(HitReactHash, 1, 0f);
        }

        private void ClearHitReactOverlay()
        {
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.layerCount <= 1)
                return;

            _currentHitReactWeight = 0f;
            _animator.SetLayerWeight(1, 0f);
            if (CanPlayAnimatorState(1, EmptyOverlayHash))
                _animator.CrossFadeInFixedTime(EmptyOverlayHash, 0.08f, 1);
        }

        private bool CanPlayAnimatorState(int layer, int stateHash)
        {
            return _animator != null
                && _animator.isActiveAndEnabled
                && _animator.runtimeAnimatorController != null
                && layer >= 0
                && layer < _animator.layerCount
                && _animator.HasState(layer, stateHash);
        }

        private void TickThreatCue(float sliceDt)
        {
            if (_audioDirector == null || _audioCatalog == null)
                return;

            if (Archetype == ZombieArchetype.Howler && _agent != null && _agent.IsTelegraphingSpecial)
                return;

            float interval;
            switch (Archetype)
            {
                case ZombieArchetype.Runner:
                    interval = RunnerThreatIntervalSeconds;
                    break;
                case ZombieArchetype.Howler:
                    interval = HowlerThreatIntervalSeconds;
                    break;
                case ZombieArchetype.SignalHusk:
                    interval = SignalHuskThreatIntervalSeconds;
                    break;
                default:
                    return;
            }

            _threatCueTimer -= sliceDt;
            if (_threatCueTimer > 0f)
                return;

            _threatCueTimer = interval;
            EmitThreatCue(Archetype);
        }

        private void EmitThreatCue(ZombieArchetype archetype)
        {
            if (_audioDirector == null || _audioCatalog == null)
                return;

            AudioClip[] clips = null;
            switch (archetype)
            {
                case ZombieArchetype.Runner:
                    clips = _audioCatalog.RunnerBreathClips;
                    break;
                case ZombieArchetype.Howler:
                    clips = _audioCatalog.HowlerScreamClips;
                    break;
                case ZombieArchetype.SignalHusk:
                    clips = _audioCatalog.SignalHuskRoarClips;
                    break;
            }

            if (clips != null && clips.Length > 0)
                _audioDirector.PlayThreatCue(clips, transform.position);
        }

        private void TickStrideFootsteps()
        {
            Vector3 pos = transform.position;
            if (!_hasLastPos)
            {
                _lastPos = pos;
                _hasLastPos = true;
                return;
            }

            float dx = pos.x - _lastPos.x;
            float dz = pos.z - _lastPos.z;
            _lastPos = pos;

            bool movingPhase = _lastPhase == CoopZombieLocomotionPhase.ApproachWindow
                || _lastPhase == CoopZombieLocomotionPhase.ChaseTarget
                || _lastPhase == CoopZombieLocomotionPhase.InvestigateDecoy;
            if (!movingPhase)
                return;

            float dist = Mathf.Sqrt(dx * dx + dz * dz);
            if (dist <= 0.0001f)
                return;

            _strideAccumulated += dist;
            float threshold = IsCrawler ? CrawlStrideMeters : WalkStrideMeters;
            if (_strideAccumulated < threshold)
                return;

            _strideAccumulated = 0f;
            if (_audioCatalog != null)
                EmitZombieAudio(IsCrawler ? _audioCatalog.ZombieCrawlClips : _audioCatalog.ZombieFootstepClips);
        }

        private void EmitZombieAudio(AudioClip[] clips)
        {
            if (_audioDirector == null || clips == null || clips.Length == 0)
                return;

            _audioDirector.PlayZombieAudio(clips, transform.position);
        }

        private float EffectiveMoveSpeed()
        {
            float baseSpeed = IsCrawler ? BalanceCatalog.CrawlerMoveSpeedMps : _moveSpeed;
            return Mathf.Max(0.1f, baseSpeed);
        }

        private static float GetInitialThreatDelay(ZombieArchetype archetype, int entityId)
        {
            float stagger = (entityId & 7) * 0.35f;
            switch (archetype)
            {
                case ZombieArchetype.Runner: return 1.2f + stagger;
                case ZombieArchetype.Howler: return HowlerThreatIntervalSeconds;
                case ZombieArchetype.SignalHusk: return SignalHuskThreatIntervalSeconds;
                default: return 3.5f;
            }
        }

        private static ZombieBodyPart MapHitZoneToBodyPart(HitZoneKind zone)
        {
            switch (zone)
            {
                case HitZoneKind.Head:
                case HitZoneKind.BossNodule:
                    return ZombieBodyPart.Head;
                case HitZoneKind.LeftArm:
                    return ZombieBodyPart.LeftArm;
                case HitZoneKind.RightArm:
                    return ZombieBodyPart.RightArm;
                case HitZoneKind.LeftLeg:
                    return ZombieBodyPart.LeftLeg;
                case HitZoneKind.RightLeg:
                    return ZombieBodyPart.RightLeg;
                default:
                    return ZombieBodyPart.Torso;
            }
        }

        private static HitZoneKind MapBodyPartToHitZone(ZombieBodyPart part, DamageRegion region)
        {
            switch (part)
            {
                case ZombieBodyPart.Head:
                    return HitZoneKind.Head;
                case ZombieBodyPart.LeftArm:
                case ZombieBodyPart.LeftHand:
                    return HitZoneKind.LeftArm;
                case ZombieBodyPart.RightArm:
                case ZombieBodyPart.RightHand:
                    return HitZoneKind.RightArm;
                case ZombieBodyPart.LeftLeg:
                    return HitZoneKind.LeftLeg;
                case ZombieBodyPart.RightLeg:
                    return HitZoneKind.RightLeg;
                case ZombieBodyPart.Torso:
                    return HitZoneKind.Torso;
                default:
                    return region == DamageRegion.Head ? HitZoneKind.Head : HitZoneKind.Torso;
            }
        }
    }
}
