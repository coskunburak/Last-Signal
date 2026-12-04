using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopZombieHitbox : MonoBehaviour
    {
        public CoopZombieAgent Agent { get; private set; }
        public bool IsHead { get; private set; }
        public HitZoneKind Zone { get; private set; }

        public void Bind(CoopZombieAgent agent, bool isHead)
        {
            Agent = agent;
            IsHead = isHead;
            Zone = isHead ? HitZoneKind.Head : HitZoneKind.Torso;
        }

        public void Bind(CoopZombieAgent agent, HitZoneKind zone)
        {
            Agent = agent;
            Zone = zone;
            IsHead = zone == HitZoneKind.Head;
        }
    }

    /// <summary>
    /// Host-authoritative POLYGON-ready zombie runtime agent supporting time-sliced NavMesh pursuit,
    /// barricade plank tearing + window vaulting, separated hitboxes (incl. SignalHusk nodule),
    /// client snapshot interpolation, and zero-alloc Bridge adapter delegation (S013).
    /// </summary>
    public sealed class CoopZombieAgent : MonoBehaviour, ICoopZombieDriver
    {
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
        public byte DismemberMask { get; private set; }
        public bool IsNavMeshAgentEnabled => _navAgent != null && _navAgent.enabled;

        public Vector3 BodyWorldCenter => transform.position + Vector3.up * 0.90f;
        public Vector3 HeadWorldCenter => transform.position + Vector3.up * 1.62f;

        private readonly RaycastHit[] _steeringHitBuffer = new RaycastHit[4];

        private CoopZombieMatchController _match;
        private CoopBarricadeWindow _barricade;
        private Transform _targetPlayer;
        private NavMeshAgent _navAgent;
        private ICoopZombieDriver _externalDriver;
        private ICoopZombieDriverBinder _externalBinder;
        private Renderer[] _renderers;
        private Color[] _baseColors;
        private MaterialPropertyBlock _propBlock;

        private bool _deathNotified;
        private bool _hasEnteredInterior;
        private float _barricadeTearTimer;
        private float _vaultTimer;
        private Vector3 _vaultStartPos;
        private Vector3 _vaultEndPos;
        private float _attackCooldown;
        private float _hitFlashTimer;
        private float _slowTimer;
        private float _staggerTimer;
        private float _shoveDecayTimer;
        private Vector3 _shoveVelocity;
        private float _aliveSeconds;
        private Vector3 _lastPosition;
        private float _stuckTimer;
        private Vector3 _facingTarget;
        private bool _hasFacingTarget;
        private Vector3 _remoteTargetPos;
        private float _remoteTargetYaw;
        private bool _hasRemoteSnapshot;

        private void Awake()
        {
            _navAgent = GetComponent<NavMeshAgent>();
            RefreshExternalDriverCache();
        }

        private void OnDestroy()
        {
            if (_match != null && _match.SpawnDirector != null)
                _match.SpawnDirector.UnregisterAgent(this);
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
            CoopPolygonThemeCatalog catalog)
        {
            EntityId = entityId;
            Archetype = archetype;
            MaxHealth = Mathf.Max(1f, maxHp);
            CurrentHealth = MaxHealth;
            MoveSpeed = spec != null ? spec.MoveSpeedMps : 1.8f;
            ContactDamage = spec != null ? spec.ContactDamage : 25;
            _match = match;
            _barricade = barricade;
            _targetPlayer = targetPlayer;

            IsDead = false;
            _deathNotified = false;
            IsCrawler = false;
            DismemberMask = 0;
            _hasEnteredInterior = barricade == null;
            _barricadeTearTimer = 0f;
            _vaultTimer = 0f;
            _attackCooldown = 0f;
            _hitFlashTimer = 0f;
            _slowTimer = 0f;
            _staggerTimer = 0f;
            _shoveDecayTimer = 0f;
            _shoveVelocity = Vector3.zero;
            _aliveSeconds = 0f;
            _stuckTimer = 0f;
            _lastPosition = transform.position;
            _hasFacingTarget = false;
            _hasRemoteSnapshot = false;

            LocomotionPhase = barricade != null
                ? CoopZombieLocomotionPhase.ApproachWindow
                : CoopZombieLocomotionPhase.ChaseTarget;
            CurrentAnimState = ZombieAnimState.Idle;

            RefreshExternalDriverCache();
            EnsureVisualAndHitboxes(catalog);

            if (_navAgent == null)
                _navAgent = GetComponent<NavMeshAgent>();
            SetHostAuthority(IsHostAuthority);

            _propBlock = new MaterialPropertyBlock();
            _renderers = GetComponentsInChildren<Renderer>(true);
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null && _renderers[i].sharedMaterial != null && _renderers[i].sharedMaterial.HasProperty("_BaseColor"))
                    _baseColors[i] = _renderers[i].sharedMaterial.GetColor("_BaseColor");
                else
                    _baseColors[i] = catalog != null ? catalog.GetZombieColor(archetype) : Color.green;
            }

            if (_externalBinder != null)
            {
                _externalBinder.BindAgentContext(this, match, barricade, targetPlayer, catalog);
                _externalBinder.ConfigureAuthority(IsHostAuthority);
            }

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
            _barricadeTearTimer = 0f;
            _vaultTimer = 0f;
            _attackCooldown = 0f;
            _slowTimer = 0f;
            _staggerTimer = 0f;
            _shoveDecayTimer = 0f;
            _shoveVelocity = Vector3.zero;
            _aliveSeconds = 0f;
            _stuckTimer = 0f;
            transform.position = spawnPosition;
            _lastPosition = spawnPosition;
            LocomotionPhase = _barricade != null
                ? CoopZombieLocomotionPhase.ApproachWindow
                : CoopZombieLocomotionPhase.ChaseTarget;
            CurrentAnimState = ZombieAnimState.Idle;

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
                _externalBinder?.ConfigureAuthority(false);
                return;
            }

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
                _navAgent.speed = EffectiveMoveSpeed();
            }

            _externalBinder?.ConfigureAuthority(true);
        }

        public void TickHostSimulation(float deltaTime, Vector3 targetPosition, bool hasValidTarget)
        {
            ExecuteTimeSlicedHostTick(deltaTime, targetPosition, hasValidTarget);
        }

        public void ExecuteTimeSlicedHostTick(float sliceDt, Vector3 targetPosition, bool hasValidTarget)
        {
            if (!IsHostAuthority || IsDead || sliceDt <= 0f)
                return;

            _aliveSeconds += sliceDt;

            if (_slowTimer > 0f)
                _slowTimer = Mathf.Max(0f, _slowTimer - sliceDt);

            if (_attackCooldown > 0f)
                _attackCooldown = Mathf.Max(0f, _attackCooldown - sliceDt);

            float effectiveSpeed = EffectiveMoveSpeed();

            if (IsStaggered)
            {
                LocomotionPhase = CoopZombieLocomotionPhase.Staggered;
                CurrentAnimState = ZombieAnimState.Stagger;
                StopNavAgentOnSlice();
                ForwardLocomotionToExternal(sliceDt, targetPosition, hasValidTarget, 0f);
                return;
            }

            if (LocomotionPhase == CoopZombieLocomotionPhase.VaultWindow)
            {
                CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Walk;
                ForwardLocomotionToExternal(sliceDt, targetPosition, hasValidTarget, effectiveSpeed);
                return;
            }

            if (!_hasEnteredInterior && _barricade != null)
            {
                TickBarricadeStateOnSlice(sliceDt, effectiveSpeed);
                ForwardLocomotionToExternal(sliceDt, targetPosition, hasValidTarget, effectiveSpeed);
                return;
            }

            if (!hasValidTarget)
            {
                LocomotionPhase = CoopZombieLocomotionPhase.Idle;
                CurrentAnimState = ZombieAnimState.Idle;
                StopNavAgentOnSlice();
                ForwardLocomotionToExternal(sliceDt, targetPosition, false, 0f);
                return;
            }

            float distToTarget = HorizontalDistance(transform.position, targetPosition);
            if (distToTarget <= 1.75f)
            {
                LocomotionPhase = CoopZombieLocomotionPhase.AttackSwing;
                CurrentAnimState = ZombieAnimState.Attack;
                _facingTarget = targetPosition;
                _hasFacingTarget = true;
                StopNavAgentOnSlice();

                if (_attackCooldown <= 0f)
                {
                    _attackCooldown = 1.15f;
                    _match?.NotifyPlayerDamaged(ContactDamage, transform.position);
                }

                ForwardLocomotionToExternal(sliceDt, targetPosition, true, 0f);
                return;
            }

            LocomotionPhase = CoopZombieLocomotionPhase.ChaseTarget;
            CurrentAnimState = ResolveLocomotionAnimState(effectiveSpeed);
            MoveTowardOnSlice(targetPosition, effectiveSpeed, sliceDt);
            CheckStrandedTimeoutOnSlice(sliceDt, targetPosition);
            ForwardLocomotionToExternal(sliceDt, targetPosition, true, effectiveSpeed);
        }

        private void Update()
        {
            if (IsDead)
                return;

            float dt = Time.deltaTime;

            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= dt;
                ApplyHitFlash(_hitFlashTimer > 0f);
            }

            if (!IsHostAuthority)
            {
                if (_hasRemoteSnapshot)
                {
                    float blend = Mathf.Min(1f, dt * 15f);
                    transform.position = Vector3.Lerp(transform.position, _remoteTargetPos, blend);
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _remoteTargetYaw, 0f), blend);
                }
                return;
            }

            if (_staggerTimer > 0f)
            {
                _staggerTimer = Mathf.Max(0f, _staggerTimer - dt);
                TickShoveDisplacement(dt);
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

            if (LocomotionPhase == CoopZombieLocomotionPhase.VaultWindow)
            {
                _vaultTimer += dt;
                float duration = Mathf.Max(0.05f, BalanceCatalog.BarricadeVaultDurationSeconds);
                float t = Mathf.Clamp01(_vaultTimer / duration);
                Vector3 pos = Vector3.Lerp(_vaultStartPos, _vaultEndPos, t);
                pos.y += 0.45f * Mathf.Sin(t * Mathf.PI);
                transform.position = pos;
                FacePoint(_vaultEndPos, dt);

                if (t >= 1f)
                    FinishVaultWindow();
                return;
            }

            if (_hasFacingTarget)
                FacePoint(_facingTarget, dt);
        }

        private void TickBarricadeStateOnSlice(float sliceDt, float effectiveSpeed)
        {
            Vector3 exterior = _barricade.ExteriorPosition;
            float distToBarricade = HorizontalDistance(transform.position, exterior);

            if (LocomotionPhase != CoopZombieLocomotionPhase.TearBarricade && distToBarricade > 1.15f)
            {
                LocomotionPhase = CoopZombieLocomotionPhase.ApproachWindow;
                CurrentAnimState = ResolveLocomotionAnimState(effectiveSpeed);
                MoveTowardOnSlice(exterior, effectiveSpeed, sliceDt);
                return;
            }

            if (LocomotionPhase == CoopZombieLocomotionPhase.TearBarricade && distToBarricade > 1.65f)
            {
                LocomotionPhase = CoopZombieLocomotionPhase.ApproachWindow;
                CurrentAnimState = ResolveLocomotionAnimState(effectiveSpeed);
                MoveTowardOnSlice(exterior, effectiveSpeed, sliceDt);
                return;
            }

            int planks = _match != null ? _match.GetBarricadePlanks(_barricade.SocketId) : 0;
            if (planks <= 0)
            {
                BeginVaultWindow();
                return;
            }

            LocomotionPhase = CoopZombieLocomotionPhase.TearBarricade;
            CurrentAnimState = ZombieAnimState.TearBarricade;
            _facingTarget = _barricade.InteriorPosition;
            _hasFacingTarget = true;
            StopNavAgentOnSlice();

            _barricadeTearTimer += sliceDt;
            if (_barricadeTearTimer >= BalanceCatalog.BarricadeTearSecondsPerPlank)
            {
                _barricadeTearTimer -= BalanceCatalog.BarricadeTearSecondsPerPlank;
                if (_match != null)
                {
                    _match.DamageBarricade(_barricade.SocketId);
                    int remaining = _match.GetBarricadePlanks(_barricade.SocketId);
                    _barricade.SyncPlanks(remaining);
                    _match.NotifyBarricadeTorn(_barricade.transform.position);
                    if (remaining <= 0)
                        BeginVaultWindow();
                }
            }
        }

        private void BeginVaultWindow()
        {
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
            _lastPosition = transform.position;
            _stuckTimer = 0f;

            if (_navAgent != null && IsHostAuthority)
            {
                _navAgent.enabled = true;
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

        private void CheckStrandedTimeoutOnSlice(float sliceDt, Vector3 targetPosition)
        {
            if (LocomotionPhase != CoopZombieLocomotionPhase.ChaseTarget)
                return;

            if (HorizontalDistance(transform.position, _lastPosition) < 0.05f)
                _stuckTimer += sliceDt;
            else
                _stuckTimer = 0f;

            _lastPosition = transform.position;

            float distToPlayer = HorizontalDistance(transform.position, targetPosition);
            if ((distToPlayer > BalanceCatalog.StrandedDistanceMeters && _aliveSeconds > BalanceCatalog.StrandedStuckSeconds)
                || _stuckTimer >= BalanceCatalog.StrandedStuckSeconds)
            {
                _stuckTimer = 0f;
                _match?.RequeueZombie(this);
            }
        }

        private float EffectiveMoveSpeed()
        {
            float baseSpeed = IsCrawler ? MoveSpeed * 0.45f : MoveSpeed;
            return _slowTimer > 0f ? baseSpeed * 0.5f : baseSpeed;
        }

        private ZombieAnimState ResolveLocomotionAnimState(float speed)
        {
            if (IsCrawler)
                return ZombieAnimState.Crawl;
            return speed >= 4.0f ? ZombieAnimState.Run : ZombieAnimState.Walk;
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
            return Archetype == ZombieArchetype.ArmoredRiot
                && (zone == HitZoneKind.Torso || zone == HitZoneKind.ArmorVest)
                && ammoMod != AmmoModType.ArmorShred;
        }

        public bool ApplyDamage(int amount, bool isHeadshot, AmmoModType ammoMod, CoopPlayerController attacker)
        {
            HitZoneKind hitZone = isHeadshot ? HitZoneKind.Head : HitZoneKind.Torso;
            return ApplyDamage(amount, hitZone, isHeadshot, ammoMod, attacker);
        }

        public bool ApplyDamage(int amount, HitZoneKind hitZone, bool isHeadshot, AmmoModType ammoMod, CoopPlayerController attacker)
        {
            CommitDamageInternal(amount, hitZone, isHeadshot, isMelee: false, ammoMod, attacker, notifyExternalBinder: true, out bool killed);
            return killed;
        }

        public bool ApplyMeleeDamage(
            int amount,
            CoopPlayerController attacker,
            float staggerSeconds = 0f,
            Vector3 shoveDirection = default)
        {
            CommitDamageInternal(
                amount,
                HitZoneKind.Torso,
                isHeadshot: false,
                isMelee: true,
                AmmoModType.None,
                attacker,
                notifyExternalBinder: true,
                out bool killed);

            if (!killed && staggerSeconds > 0f)
                ApplyShoveStagger(staggerSeconds, shoveDirection);

            return killed;
        }

        public void ApplyAuthoritativeDamage(float damage, byte hitZone, out bool severedToCrawler, out bool killed)
        {
            HitZoneKind zone = (HitZoneKind)hitZone;
            bool isHeadshot = zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule;
            CommitDamageInternal(damage, zone, isHeadshot, isMelee: false, AmmoModType.None, attacker: null, notifyExternalBinder: true, out killed);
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
            return CommitDamageInternal(damage, hitZone, isHeadshot, isMelee, ammoMod, attacker, notifyExternalBinder: false, out killed);
        }

        public void SyncDismemberState(byte dismemberMask, bool isCrawler)
        {
            DismemberMask = dismemberMask;
            IsCrawler = isCrawler;
            if (isCrawler && !IsDead && LocomotionPhase != CoopZombieLocomotionPhase.TearBarricade && LocomotionPhase != CoopZombieLocomotionPhase.AttackSwing)
                CurrentAnimState = ZombieAnimState.Crawl;
        }

        public void ApplyRemoteSnapshot(Vector3 position, float yawDegrees, byte animState, byte dismemberMask, float healthRatio, bool reducedGore)
        {
            _remoteTargetPos = position;
            _remoteTargetYaw = yawDegrees;
            _hasRemoteSnapshot = true;

            CurrentAnimState = (ZombieAnimState)animState;
            DismemberMask = dismemberMask;
            IsCrawler = animState == (byte)ZombieAnimState.Crawl;
            CurrentHealth = Mathf.Clamp01(healthRatio) * Mathf.Max(1f, MaxHealth);

            _externalDriver?.ApplyRemoteSnapshot(position, yawDegrees, animState, dismemberMask, healthRatio, reducedGore);
        }

        public void NotifyDespawning()
        {
            _externalBinder?.ResetForDespawn();
        }

        private bool CommitDamageInternal(
            float amount,
            HitZoneKind hitZone,
            bool isHeadshot,
            bool isMelee,
            AmmoModType ammoMod,
            CoopPlayerController attacker,
            bool notifyExternalBinder,
            out bool killed)
        {
            killed = false;
            if (IsDead || amount <= 0f)
                return false;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            _hitFlashTimer = isMelee ? 0.10f : 0.09f;
            ApplyHitFlash(true);

            if (ammoMod == AmmoModType.CryoSlow)
                _slowTimer = 2.5f;

            bool externalKilled = false;
            if (notifyExternalBinder && _externalBinder != null)
            {
                _externalBinder.NotifyDamageCommitted(amount, hitZone, isHeadshot, isMelee, ammoMod, attacker, out externalKilled);
                if (externalKilled)
                    CurrentHealth = 0f;
            }

            if (CurrentHealth <= 0f || externalKilled)
            {
                IsDead = true;
                killed = true;
                LocomotionPhase = CoopZombieLocomotionPhase.Dead;
                CurrentAnimState = ZombieAnimState.Dead;
                if (_navAgent != null && _navAgent.enabled)
                    _navAgent.enabled = false;

                if (!_deathNotified)
                {
                    _deathNotified = true;
                    _match?.NotifyZombieKilled(this, isHeadshot, isMelee, attacker);
                }

                Destroy(gameObject);
                return true;
            }

            bool armorMitigated = IsArmoredTorsoHit(hitZone, ammoMod);
            HitFeedbackTier hitTier = HitFeedbackTierResolver.Resolve(
                hit: true,
                killedOrDismembered: false,
                zone: hitZone,
                armorMitigated: armorMitigated);
            _match?.NotifyZombieHit(attacker, hitTier);
            return false;
        }

        public void ApplyShoveStagger(float durationSeconds, Vector3 shoveDirection, float pushDistanceMeters = 0.65f)
        {
            if (IsDead || durationSeconds <= 0f || Archetype == ZombieArchetype.SignalHusk)
                return;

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
                if (!Physics.Raycast(probeOrigin, displacement / dist, dist + 0.35f, wallMask, QueryTriggerInteraction.Ignore))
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
            if (_externalDriver != null && _externalBinder != null)
                return;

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

                GameObject torso = GameObject.CreatePrimitive(PrimitiveType.Cube);
                torso.name = "ZombieBody";
                torso.transform.SetParent(transform, false);
                torso.transform.localPosition = new Vector3(0f, 0.85f * scale, 0f);
                torso.transform.localScale = new Vector3(0.58f * scale, 1.05f * scale, 0.34f * scale);
                if (bodyMat != null) torso.GetComponent<Renderer>().sharedMaterial = bodyMat;
                torso.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.Torso);

                GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
                head.name = "ZombieHead";
                head.transform.SetParent(transform, false);
                head.transform.localPosition = new Vector3(0f, 1.62f * scale, 0f);
                head.transform.localScale = new Vector3(0.36f * scale, 0.36f * scale, 0.36f * scale);
                if (bodyMat != null) head.GetComponent<Renderer>().sharedMaterial = bodyMat;
                head.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.Head);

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
                    if (noduleMat != null) nodule.GetComponent<Renderer>().sharedMaterial = noduleMat;
                    nodule.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.BossNodule);
                }

                // Glowing low-poly eyes for instant dark-arena readability
                for (int side = -1; side <= 1; side += 2)
                {
                    GameObject eye = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    eye.name = "EyeGlow";
                    Destroy(eye.GetComponent<Collider>());
                    eye.transform.SetParent(head.transform, false);
                    eye.transform.localPosition = new Vector3(side * 0.24f, 0.12f, 0.48f);
                    eye.transform.localScale = new Vector3(0.18f, 0.14f, 0.12f);
                    if (eyeMat != null) eye.GetComponent<Renderer>().sharedMaterial = eyeMat;
                }
            }
            else
            {
                // Attach separated body + head trigger/raycast hitboxes for imported POLYGON skeletal/mesh prefabs
                CoopZombieHitbox[] existing = GetComponentsInChildren<CoopZombieHitbox>(true);
                if (existing.Length == 0)
                {
                    var bodyGo = new GameObject("Hitbox_Body");
                    bodyGo.transform.SetParent(transform, false);
                    bodyGo.transform.localPosition = new Vector3(0f, 0.85f, 0f);
                    var bodyCol = bodyGo.AddComponent<CapsuleCollider>();
                    bodyCol.radius = 0.35f;
                    bodyCol.height = 1.2f;
                    bodyGo.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.Torso);

                    var headGo = new GameObject("Hitbox_Head");
                    headGo.transform.SetParent(transform, false);
                    headGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
                    var headCol = headGo.AddComponent<SphereCollider>();
                    headCol.radius = 0.22f;
                    headGo.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.Head);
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
                    {
                        var noduleGo = new GameObject("Hitbox_BossNodule");
                        noduleGo.transform.SetParent(transform, false);
                        noduleGo.transform.localPosition = new Vector3(0f, 1.45f, -0.35f);
                        var noduleCol = noduleGo.AddComponent<SphereCollider>();
                        noduleCol.radius = 0.24f;
                        noduleGo.AddComponent<CoopZombieHitbox>().Bind(this, HitZoneKind.BossNodule);
                    }
                }
            }
        }

        private void ApplyHitFlash(bool flash)
        {
            if (_renderers == null || _propBlock == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
                _renderers[i].GetPropertyBlock(_propBlock);
                _propBlock.SetColor("_BaseColor", flash ? new Color(0.95f, 0.32f, 0.28f, 1f) : _baseColors[i]);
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
    }
}
