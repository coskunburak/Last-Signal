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
        private static readonly int AttackAlternateHash = Animator.StringToHash("AttackAlternate");
        private static readonly int HitReactHash = Animator.StringToHash("HitReact");
        private static readonly int DeathHash = Animator.StringToHash("Death");
        private static readonly int FlyingBackDeathHash = Animator.StringToHash("FlyingBackDeath");
        private static readonly int EmptyOverlayHash = Animator.StringToHash("Empty");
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

            if (!IsHostAuthority && _hasRemoteSnapshot && _agent == null && IsAlive)
            {
                float blend = Mathf.Min(1f, dt * 15f);
                transform.position = Vector3.Lerp(transform.position, _remoteTargetPos, blend);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _remoteTargetYaw, 0f), blend);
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
                if (_animator.layerCount > 1)
                    _animator.SetLayerWeight(1, 0f);
                PlayLayer0State(IdleHash, immediate: true);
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
                    targetHash = _lastLayer0StateHash != 0 ? _lastLayer0StateHash : IdleHash;
                    if (phaseChanged)
                        TriggerHitReactOverlay();
                    break;

                case CoopZombieLocomotionPhase.AttackSwing:
                    nextAnim = ZombieAnimState.Attack;
                    targetHash = AttackHash;
                    if (phaseChanged)
                        EmitZombieAudio(_audioCatalog != null ? _audioCatalog.ZombieAttackClips : null);
                    break;

                case CoopZombieLocomotionPhase.TearBarricade:
                    nextAnim = ZombieAnimState.TearBarricade;
                    targetHash = CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : AttackHash;
                    break;

                case CoopZombieLocomotionPhase.VaultWindow:
                    nextAnim = isCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Walk;
                    targetHash = isCrawler ? CrawlHash : LocomotionHash;
                    break;

                case CoopZombieLocomotionPhase.ApproachWindow:
                case CoopZombieLocomotionPhase.ChaseTarget:
                    if (isCrawler)
                    {
                        nextAnim = ZombieAnimState.Crawl;
                        targetHash = CrawlHash;
                    }
                    else if (moveSpeed >= 4.0f)
                    {
                        nextAnim = ZombieAnimState.Run;
                        targetHash = RunHash;
                    }
                    else
                    {
                        nextAnim = ZombieAnimState.Walk;
                        targetHash = LocomotionHash;
                    }
                    break;

                default:
                    nextAnim = ZombieAnimState.Idle;
                    targetHash = IdleHash;
                    break;
            }

            CurrentAnimState = nextAnim;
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

            DismemberMask = dismemberMask;
            ZombieAnimState remoteState = (ZombieAnimState)animState;
            IsCrawler = remoteState == ZombieAnimState.Crawl;
            CurrentHp = Mathf.Clamp01(healthRatio) * Mathf.Max(1f, _maxHp);
            IsAlive = remoteState != ZombieAnimState.Dead && healthRatio > 0f;
            CurrentAnimState = remoteState;

            int targetHash;
            switch (remoteState)
            {
                case ZombieAnimState.Walk:
                    targetHash = LocomotionHash;
                    break;
                case ZombieAnimState.Run:
                    targetHash = RunHash;
                    break;
                case ZombieAnimState.Crawl:
                    targetHash = CrawlHash;
                    break;
                case ZombieAnimState.Attack:
                    targetHash = AttackHash;
                    break;
                case ZombieAnimState.TearBarricade:
                    targetHash = CanPlayAnimatorState(0, AttackAlternateHash) ? AttackAlternateHash : AttackHash;
                    break;
                case ZombieAnimState.Stagger:
                    targetHash = _lastLayer0StateHash != 0 ? _lastLayer0StateHash : IdleHash;
                    TriggerHitReactOverlay();
                    break;
                case ZombieAnimState.Dead:
                    targetHash = _useFlyingDeath && CanPlayAnimatorState(0, FlyingBackDeathHash)
                        ? FlyingBackDeathHash
                        : DeathHash;
                    break;
                default:
                    targetHash = IdleHash;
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
            _renderers = GetComponentsInChildren<Renderer>(true);
            _hitboxes = GetComponentsInChildren<CoopZombieHitbox>(true);
            _propBlock = new MaterialPropertyBlock();
            _componentsCached = true;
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

        private void SyncDismembermentFromLegacy()
        {
            if (_zombieDismemberment == null)
                return;

            byte mask = (byte)(_zombieDismemberment.SeveredPartsMask & 0xFF);
            bool crawler = _zombieDismemberment.IsSevered(ZombieBodyPart.LeftLeg)
                || _zombieDismemberment.IsSevered(ZombieBodyPart.RightLeg);

            if (mask != DismemberMask || crawler != IsCrawler)
            {
                DismemberMask = mask;
                IsCrawler = crawler;
                _agent?.SyncDismemberState(mask, crawler);
            }
        }

        private void PlayLayer0State(int stateHash, bool immediate)
        {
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
            _animator.SetLayerWeight(1, 1f);
            _animator.SetFloat(HitReactSpeedHash, 1f);
            _animator.Play(HitReactHash, 1, 0f);
        }

        private void ClearHitReactOverlay()
        {
            if (_animator == null || !_animator.isActiveAndEnabled || _animator.layerCount <= 1)
                return;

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
                || _lastPhase == CoopZombieLocomotionPhase.ChaseTarget;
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
            float baseSpeed = IsCrawler ? _moveSpeed * 0.45f : _moveSpeed;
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
