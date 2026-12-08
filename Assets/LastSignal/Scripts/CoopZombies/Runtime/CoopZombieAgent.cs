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
        public byte BossNodulesBroken => _bossController != null ? _bossController.BrokenNoduleCount : (byte)0;
        public int TargetPlayerSlot { get; private set; }
        public int AttackTokensDeniedCount { get; private set; }
        public bool LastAttackTokenDenied => _lastAttackTokenDenied;
        public int MeleeHitsLandedCount { get; private set; }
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
        private Renderer[] _renderers;
        private Color[] _baseColors;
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

        public bool IsBurning => _burnTimer > 0f;
        public bool IsCryoSlowed => _slowTimer > 0f;
        public bool IsArmorPermanentlyShattered => _archetypeBehaviors != null && _archetypeBehaviors.ArmorState.IsPermanentlyShattered;
        public bool HasEnteredArena => _hasEnteredInterior;
        public CoopBarricadeWindow AssignedBarricade => _barricade;
        private float _shoveDecayTimer;
        private Vector3 _shoveVelocity;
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

        private void Awake()
        {
            _navAgent = GetComponent<NavMeshAgent>();
            RefreshExternalDriverCache();
        }

        private void OnDisable()
        {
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
            _shoveDecayTimer = 0f;
            _shoveVelocity = Vector3.zero;
            _strandedStuckSeconds = 0f;
            _strandedAnchorPos = transform.position;
            _lastAttackTokenDenied = false;
            AttackTokensDeniedCount = 0;
            MeleeHitsLandedCount = 0;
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
            _renderers = GetComponentsInChildren<Renderer>(true);
            _baseColors = new Color[_renderers.Length];
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null && _renderers[i].sharedMaterial != null && _renderers[i].sharedMaterial.HasProperty(BaseColorShaderId))
                    _baseColors[i] = _renderers[i].sharedMaterial.GetColor(BaseColorShaderId);
                else
                    _baseColors[i] = catalog != null ? catalog.GetZombieColor(archetype) : Color.green;
            }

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
            _archetypeBehaviors.BindAndReset(this, _match, catalog, archetype, entityId);

            if (archetype == ZombieArchetype.SignalHusk)
            {
                if (_bossController == null)
                    _bossController = GetComponent<CoopSignalHuskBossController>() ?? gameObject.AddComponent<CoopSignalHuskBossController>();
                _bossController.BindAndReset(this, _match, catalog);
            }
            else if (_bossController != null)
            {
                _bossController.ResetForDespawn();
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
            _shoveDecayTimer = 0f;
            _shoveVelocity = Vector3.zero;
            _strandedStuckSeconds = 0f;
            _strandedAnchorPos = spawnPosition;
            _lastAttackTokenDenied = false;
            AttackTokensDeniedCount = 0;
            MeleeHitsLandedCount = 0;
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

            if (distToTarget <= EffectiveMeleeReachMeters)
            {
                _partialPathSeconds = 0f;
                _facingTarget = targetPosition;
                _hasFacingTarget = true;
                StopNavAgentOnSlice();

                if (_attackCooldown <= 0f)
                {
                    bool tokenGranted = _match == null || _match.TryAcquireZombieAttackToken(TargetPlayerSlot, Time.time);
                    if (tokenGranted)
                    {
                        _lastAttackTokenDenied = false;
                        _attackCooldown = MeleeAttackCooldownSeconds;
                        MeleeHitsLandedCount++;
                        LocomotionPhase = CoopZombieLocomotionPhase.AttackSwing;
                        CurrentAnimState = ZombieAnimState.Attack;
                        _match?.NotifyPlayerDamaged(ContactDamage, transform.position, Archetype);
                    }
                    else
                    {
                        _lastAttackTokenDenied = true;
                        AttackTokensDeniedCount++;
                        LocomotionPhase = CoopZombieLocomotionPhase.Idle;
                        CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Idle;
                    }
                }
                else if (LocomotionPhase != CoopZombieLocomotionPhase.AttackSwing || _attackCooldown <= MeleeAttackCooldownSeconds - 0.45f)
                {
                    LocomotionPhase = CoopZombieLocomotionPhase.Idle;
                    CurrentAnimState = IsCrawler ? ZombieAnimState.Crawl : ZombieAnimState.Idle;
                }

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

            LocomotionPhase = CoopZombieLocomotionPhase.TearBarricade;
            CurrentAnimState = ZombieAnimState.TearBarricade;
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

            return speed;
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
                LocomotionPhase = CoopZombieLocomotionPhase.SpecialTelegraph;
                CurrentAnimState = ZombieAnimState.SpecialTelegraph;
                _facingTarget = lookTarget;
                _hasFacingTarget = true;
                StopNavAgentOnSlice();
                _externalBinder?.SetLocomotionState(LocomotionPhase, 0f, IsCrawler);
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

            _externalDriver?.ApplyRemoteSnapshot(position, yawDegrees, animState, dismemberMask, healthRatio, reducedGore);
        }

        public void NotifyDespawning()
        {
            ClearActiveTearStrain();
            _archetypeBehaviors?.CancelHowlerTelegraph();
            _archetypeBehaviors?.ResetForDespawn();
            _bossController?.ResetForDespawn();
            _externalBinder?.ResetForDespawn();
            _dismemberBridge?.ResetForDespawn();
            IsDead = true;
            DisableAllHitboxColliders();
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

            bool externalKilled = false;
            if (notifyExternalBinder && _externalBinder != null)
            {
                _externalBinder.NotifyDamageCommitted(amount, effectiveDismemberZone, isHeadshot, isMelee, ammoMod, attacker, out externalKilled);
            }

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

            if (_dismemberBridge != null)
            {
                _dismemberBridge.PresentSeverOutcome(in outcome, effectiveHitPoint, effectiveHitDir);
            }
            else if (outcome.NewlySeveredFlag != DismemberFlags.None)
            {
                HidePrimitiveRenderersForSeverFlag(outcome.NewlySeveredFlag);
                CoopSeveredLimbPool limbPool = _match != null && _match.SeveredLimbPool != null
                    ? _match.SeveredLimbPool
                    : CoopSeveredLimbPool.Instance;
                if (limbPool != null)
                {
                    Color tint = (_baseColors != null && _baseColors.Length > 0)
                        ? _baseColors[0]
                        : new Color(0.32f, 0.42f, 0.34f, 1f);
                    limbPool.TrySpawnSeveredLimb(
                        outcome.NewlySeveredFlag,
                        effectiveHitPoint,
                        transform.rotation,
                        effectiveHitDir,
                        tint,
                        BalanceCatalog.SeveredLimbLifetimeSeconds,
                        out _);
                }
            }

            if (outcome.HeadPopped || outcome.ConvertedToCrawler)
                _match?.NotifyDismembermentFeedback(effectiveHitPoint, outcome.HeadPopped, outcome.ConvertedToCrawler);

            if (IsHostAuthority && outcome.LimbSevered)
                _match?.NotifyHostZombieLimbSevered(this, in outcome, effectiveHitPoint, effectiveHitDir);

            if (outcome.Killed || CurrentHealth <= 0f || externalKilled)
            {
                ClearActiveTearStrain();
                if (Archetype == ZombieArchetype.Howler)
                    _archetypeBehaviors?.OnHeadshotInterrupt();
                IsDead = true;
                killed = true;
                LocomotionPhase = CoopZombieLocomotionPhase.Dead;
                CurrentAnimState = ZombieAnimState.Dead;
                DisableAllHitboxColliders();
                if (_navAgent != null && _navAgent.enabled)
                    _navAgent.enabled = false;

                if (!_deathNotified)
                {
                    _deathNotified = true;
                    if (_match != null)
                        awardedSpDelta = _match.NotifyZombieKilledForSlot(this, isHeadshot, isMelee, attacker, attackerSlot);
                }

                if (Application.isPlaying)
                    Destroy(gameObject);
                else
                    DestroyImmediate(gameObject);
                return true;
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

            if ((severFlag & DismemberFlags.Head) != 0 && _cachedHeadEyeRenderers != null)
            {
                for (int i = 0; i < _cachedHeadEyeRenderers.Length; i++)
                {
                    if (_cachedHeadEyeRenderers[i] != null)
                        _cachedHeadEyeRenderers[i].enabled = false;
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

        private void ApplyHitFlash(bool flash)
        {
            if (_renderers == null || _propBlock == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] == null) continue;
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
    }
}
