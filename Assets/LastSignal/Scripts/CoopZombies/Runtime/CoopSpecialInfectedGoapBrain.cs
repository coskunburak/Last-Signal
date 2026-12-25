using System;
using CrashKonijn.Agent.Core;
using CrashKonijn.Agent.Runtime;
using CrashKonijn.Goap.Core;
using CrashKonijn.Goap.Runtime;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class FlankGoal : GoalBase { }
    public sealed class BreachBarricadeGoal : GoalBase { }
    public sealed class ScreamRangeGoal : GoalBase { }
    public sealed class EliminatePlayerGoal : GoalBase { }

    public sealed class TacticalActionData : IActionData
    {
        public ITarget Target { get; set; }
    }

    public sealed class MoveToFlankAction : GoapActionBase<TacticalActionData>
    {
        public override IActionRunState Perform(IMonoAgent agent, TacticalActionData data, IActionContext context)
        {
            CoopSpecialInfectedGoapBrain brain = agent.Injector.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            if (brain != null && data.Target != null)
                brain.NotifyGoapTarget(data.Target.Position);
            return ActionRunState.ContinueOrResolve;
        }
    }

    public sealed class BreachBarricadeAction : GoapActionBase<TacticalActionData>
    {
        public override IActionRunState Perform(IMonoAgent agent, TacticalActionData data, IActionContext context)
        {
            CoopSpecialInfectedGoapBrain brain = agent.Injector.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            if (brain != null && data.Target != null)
                brain.NotifyGoapTarget(data.Target.Position);
            return ActionRunState.ContinueOrResolve;
        }
    }

    public sealed class EmitHowlAction : GoapActionBase<TacticalActionData>
    {
        public override IActionRunState Perform(IMonoAgent agent, TacticalActionData data, IActionContext context)
        {
            CoopSpecialInfectedGoapBrain brain = agent.Injector.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            if (brain != null && data.Target != null)
                brain.NotifyGoapTarget(data.Target.Position);
            return ActionRunState.ContinueOrResolve;
        }
    }

    public sealed class MeleeRushAction : GoapActionBase<TacticalActionData>
    {
        public override IActionRunState Perform(IMonoAgent agent, TacticalActionData data, IActionContext context)
        {
            CoopSpecialInfectedGoapBrain brain = agent.Injector.GetCachedComponent<CoopSpecialInfectedGoapBrain>();
            if (brain != null && data.Target != null)
                brain.NotifyGoapTarget(data.Target.Position);
            return ActionRunState.ContinueOrResolve;
        }
    }

    /// <summary>
    /// Zero-GC GOAP controller that dispatches only queued special-infected planners via preallocated exact-size arrays.
    /// </summary>
    public sealed class CoopStaggeredGoapController : MonoBehaviour, IGoapController
    {
        private readonly IMonoGoapActionProvider[] _pendingQueue =
            new IMonoGoapActionProvider[SpecialInfectedTacticsDomain.MaxConcurrentGoapAgents];
        private readonly IMonoGoapActionProvider[][] _dispatchBuffers = BuildDispatchBuffers();

        private IGoap _goap;
        private int _pendingCount;
        private bool _hasInFlightJobs;

        private static IMonoGoapActionProvider[][] BuildDispatchBuffers()
        {
            int max = SpecialInfectedTacticsDomain.MaxConcurrentGoapAgents;
            var buffers = new IMonoGoapActionProvider[max + 1][];
            for (int i = 0; i <= max; i++)
                buffers[i] = new IMonoGoapActionProvider[i];
            return buffers;
        }

        public void Initialize(IGoap goap)
        {
            _goap = goap;
            _goap.Events.OnAgentResolve += HandleAgentResolve;
            _goap.Events.OnNoActionFound += HandleNoActionFound;
        }

        public void Disable()
        {
            if (_goap != null && _goap.Events != null)
            {
                _goap.Events.OnAgentResolve -= HandleAgentResolve;
                _goap.Events.OnNoActionFound -= HandleNoActionFound;
            }

            _pendingCount = 0;
            _hasInFlightJobs = false;
        }

        public void OnUpdate()
        {
            if (_goap == null || _pendingCount <= 0)
                return;

            int count = _pendingCount;
            _pendingCount = 0;
            IMonoGoapActionProvider[] batch = _dispatchBuffers[count];
            for (int i = 0; i < count; i++)
            {
                batch[i] = _pendingQueue[i];
                _pendingQueue[i] = null;
            }

            foreach (var runner in _goap.AgentTypeRunners.Values)
            {
                runner.Run(batch);
            }

            _hasInFlightJobs = true;
        }

        public void OnLateUpdate()
        {
            if (_goap == null || !_hasInFlightJobs)
                return;

            foreach (var runner in _goap.AgentTypeRunners.Values)
            {
                runner.Complete();
            }

            _hasInFlightJobs = false;
        }

        public void FlushPendingJobs()
        {
            OnUpdate();
            OnLateUpdate();
        }

        private void HandleNoActionFound(IMonoGoapActionProvider actionProvider, IGoalRequest request)
        {
            EnqueueUnique(actionProvider);
        }

        private void HandleAgentResolve(IMonoGoapActionProvider actionProvider)
        {
            EnqueueUnique(actionProvider);
        }

        private void EnqueueUnique(IMonoGoapActionProvider provider)
        {
            if (provider == null)
                return;

            for (int i = 0; i < _pendingCount; i++)
            {
                if (ReferenceEquals(_pendingQueue[i], provider))
                    return;
            }

            if (_pendingCount < _pendingQueue.Length)
                _pendingQueue[_pendingCount++] = provider;
        }
    }

    /// <summary>
    /// Singleton-free lazy hub managing the shared GOAP AgentType and enforcing the <= 6 concurrent planner cap.
    /// </summary>
    public static class CoopSpecialInfectedGoapHub
    {
        private const string AgentTypeId = "LastSignalSpecialInfected";

        private static readonly SpecialInfectedTacticsDomain SlotTracker = new SpecialInfectedTacticsDomain();
        private static GameObject _hubObject;
        private static CoopStaggeredGoapController _controller;
        private static GoapBehaviour _goapBehaviour;
        private static IAgentType _agentType;

        public static int ActiveGoapAgentCount => SlotTracker.ActiveGoapAgentCount;

        public static bool TryAcquirePlannerSlot(int entityId)
        {
            return SlotTracker.TryAcquireSlot(entityId);
        }

        public static bool ReleasePlannerSlot(int entityId)
        {
            return SlotTracker.ReleaseSlot(entityId);
        }

        public static IAgentType EnsureAgentType()
        {
            if (_agentType != null && _goapBehaviour != null && _hubObject != null)
                return _agentType;

            _hubObject = new GameObject("[CoopSpecialInfectedGoapHub]");
            _hubObject.hideFlags = HideFlags.HideAndDontSave;

            // IGoapController MUST exist on the same GameObject before GoapBehaviour.Awake runs.
            _controller = _hubObject.AddComponent<CoopStaggeredGoapController>();
            _goapBehaviour = _hubObject.AddComponent<GoapBehaviour>();

            AgentTypeConfig config = BuildAgentTypeConfig(_goapBehaviour.Config.GoapInjector);
            _goapBehaviour.Register(config);
            _agentType = _goapBehaviour.GetAgentType(AgentTypeId);
            return _agentType;
        }

        public static void FlushPendingJobs()
        {
            if (_controller != null)
                _controller.FlushPendingJobs();
        }

        public static void ResetForTests()
        {
            SlotTracker.ClearSlots();
            _agentType = null;
            _controller = null;
            _goapBehaviour = null;

            if (_hubObject != null)
            {
                UnityEngine.Object.DestroyImmediate(_hubObject);
                _hubObject = null;
            }
        }

        private static AgentTypeConfig BuildAgentTypeConfig(IGoapInjector injector)
        {
            var builder = new AgentTypeBuilder(injector, AgentTypeId);
            CapabilityBuilder cap = builder.CreateCapability("SpecialInfectedTactics");

            cap.AddGoal<FlankGoal>()
                .AddCondition<FlankPositionKey>(Comparison.GreaterThanOrEqual, 1);

            cap.AddGoal<BreachBarricadeGoal>()
                .AddCondition<BarricadeBreachedKey>(Comparison.GreaterThanOrEqual, 1);

            cap.AddGoal<ScreamRangeGoal>()
                .AddCondition<ScreamRangeKey>(Comparison.GreaterThanOrEqual, 1);

            cap.AddGoal<EliminatePlayerGoal>()
                .AddCondition<PlayerEliminatedKey>(Comparison.GreaterThanOrEqual, 1);

            cap.AddAction<MoveToFlankAction>()
                .SetTarget<FlankTargetKey>()
                .AddEffect<FlankPositionKey>(EffectType.Increase)
                .SetBaseCost(1f)
                .SetStoppingDistance(1.25f)
                .SetRequiresTarget(true)
                .SetValidateConditions(false)
                .SetValidateTarget(false)
                .SetMoveMode(ActionMoveMode.PerformWhileMoving);

            cap.AddAction<BreachBarricadeAction>()
                .SetTarget<WeakBarricadeTargetKey>()
                .AddCondition<WeakBarricadeKey>(Comparison.GreaterThanOrEqual, 1)
                .AddEffect<BarricadeBreachedKey>(EffectType.Increase)
                .SetBaseCost(1f)
                .SetStoppingDistance(1.50f)
                .SetRequiresTarget(true)
                .SetValidateConditions(false)
                .SetValidateTarget(false)
                .SetMoveMode(ActionMoveMode.PerformWhileMoving);

            cap.AddAction<EmitHowlAction>()
                .SetTarget<ScreamPositionTargetKey>()
                .AddEffect<ScreamRangeKey>(EffectType.Increase)
                .SetBaseCost(1f)
                .SetStoppingDistance(1.50f)
                .SetRequiresTarget(true)
                .SetValidateConditions(false)
                .SetValidateTarget(false)
                .SetMoveMode(ActionMoveMode.PerformWhileMoving);

            cap.AddAction<MeleeRushAction>()
                .SetTarget<PlayerTargetKey>()
                .AddEffect<PlayerEliminatedKey>(EffectType.Increase)
                .SetBaseCost(1f)
                .SetStoppingDistance(1.75f)
                .SetRequiresTarget(true)
                .SetValidateConditions(false)
                .SetValidateTarget(false)
                .SetMoveMode(ActionMoveMode.PerformWhileMoving);

            cap.AddWorldSensor<PlayerLineOfSightSensor>().SetKey<PlayerLineOfSightKey>();
            cap.AddWorldSensor<WeakBarricadeSensor>().SetKey<WeakBarricadeKey>();
            cap.AddWorldSensor<FlankPositionSensor>().SetKey<FlankPositionKey>();
            cap.AddWorldSensor<BarricadeBreachedSensor>().SetKey<BarricadeBreachedKey>();
            cap.AddWorldSensor<ScreamRangeSensor>().SetKey<ScreamRangeKey>();
            cap.AddWorldSensor<PlayerEliminatedSensor>().SetKey<PlayerEliminatedKey>();

            cap.AddTargetSensor<FlankTargetSensor>().SetTarget<FlankTargetKey>();
            cap.AddTargetSensor<WeakBarricadeTargetSensor>().SetTarget<WeakBarricadeTargetKey>();
            cap.AddTargetSensor<ScreamPositionTargetSensor>().SetTarget<ScreamPositionTargetKey>();
            cap.AddTargetSensor<PlayerTargetSensor>().SetTarget<PlayerTargetKey>();

            return builder.Build();
        }
    }

    /// <summary>
    /// Multi-threaded crashkonijn/GOAP tactical brain for special infected (Stalker, Howler, Breacher).
    /// Capped at <= 6 concurrent GOAP planners with 0.25s staggered replans and 0 B/frame steady-state GC.
    /// </summary>
    public sealed class CoopSpecialInfectedGoapBrain : MonoBehaviour, ITacticalAiBrain
    {
        private static int _nextFallbackEntityId = 100000;

        private GoapActionProvider _actionProvider;
        private AgentBehaviour _agentBehaviour;
        private int _entityId;
        private SpecialInfectedArchetype _archetype;
        private bool _configured;
        private bool _hasPlannerSlot;
        private bool _hasRequestedInitialGoal;
        private TacticalGoalKind _lastRequestedGoalKind;
        private float _replanElapsed;
        private float _slotRetryElapsed;
        private int _replanRequestCount;
        private string _activeGoapActionName = string.Empty;

        private Vector3 _playerWorldPosition;
        private Vector3 _weakBarricadeWorldPosition;
        private Vector3 _resolvedSteeringDestination;
        private bool _playerAimingAtSelf;
        private bool _hasWeakBarricadeNearby;
        private float _healthRatio01 = 1f;
        private bool _abilityOffCooldown = true;

        public int EntityId => _entityId;
        public SpecialInfectedArchetype Archetype => _archetype;
        public bool HasGoapPlannerSlot => _hasPlannerSlot;
        public TacticalGoalKind ActiveGoalKind { get; private set; }
        public Vector3 TacticalSteeringDestination => _resolvedSteeringDestination;
        public string ActiveGoapActionName => _activeGoapActionName;
        public int ReplanRequestCount => _replanRequestCount;
        public bool PlayerAimingAtSelf => _playerAimingAtSelf;
        public bool HasWeakBarricadeNearby => _hasWeakBarricadeNearby;
        public Vector3 PlayerWorldPosition => _playerWorldPosition;
        public Vector3 WeakBarricadeWorldPosition => _weakBarricadeWorldPosition;
        public bool UsePhysicsLineOfSightProbe { get; set; }

        public void Configure(int entityId, SpecialInfectedArchetype archetype)
        {
            if (_configured && _entityId != entityId && _hasPlannerSlot)
            {
                CoopSpecialInfectedGoapHub.ReleasePlannerSlot(_entityId);
                _hasPlannerSlot = false;
            }

            _entityId = entityId;
            _archetype = archetype;
            _configured = true;
            _hasRequestedInitialGoal = false;
            _replanRequestCount = 0;
            _slotRetryElapsed = 0f;
            _activeGoapActionName = string.Empty;

            if (TryAttachPlannerSlot())
                _replanElapsed = SpecialInfectedTacticsDomain.ComputeStaggeredInitialDelay(entityId);
        }

        public void SetTacticalSensors(
            Vector3 playerWorldPos,
            bool playerAimingAtSelf,
            bool hasWeakBarricadeNearby,
            Vector3 weakBarricadeWorldPos,
            float healthRatio01,
            bool abilityOffCooldown)
        {
            _playerWorldPosition = playerWorldPos;
            _playerAimingAtSelf = playerAimingAtSelf;
            _hasWeakBarricadeNearby = hasWeakBarricadeNearby;
            _weakBarricadeWorldPosition = weakBarricadeWorldPos;
            _healthRatio01 = Mathf.Clamp01(healthRatio01);
            _abilityOffCooldown = abilityOffCooldown;
        }

        public void TickBrain(float deltaTime, ref Vector3 steeringDestination, out bool shouldHoldPosition)
        {
            if (!_configured)
                Configure(System.Threading.Interlocked.Increment(ref _nextFallbackEntityId), _archetype);

            Vector3 selfPos = transform.position;
            float dx = _playerWorldPosition.x - selfPos.x;
            float dz = _playerWorldPosition.z - selfPos.z;
            float distToPlayer = Mathf.Sqrt(dx * dx + dz * dz);

            if (!_hasPlannerSlot)
            {
                _slotRetryElapsed += deltaTime;
                if (SpecialInfectedTacticsDomain.ShouldReplan(_slotRetryElapsed))
                {
                    _slotRetryElapsed = 0f;
                    TryAttachPlannerSlot();
                }

                if (!_hasPlannerSlot)
                {
                    ActiveGoalKind = TacticalGoalKind.DirectChase;
                    _resolvedSteeringDestination = _playerWorldPosition;
                    steeringDestination = _resolvedSteeringDestination;
                    shouldHoldPosition = false;
                    return;
                }
            }

            var snapshot = new TacticalSituationSnapshot(
                _archetype,
                distToPlayer,
                _playerAimingAtSelf,
                _hasWeakBarricadeNearby,
                _healthRatio01,
                _abilityOffCooldown);

            _replanElapsed += deltaTime;
            if (!_hasRequestedInitialGoal || SpecialInfectedTacticsDomain.ShouldReplan(_replanElapsed))
            {
                _replanElapsed = 0f;
                TacticalGoalKind desiredGoal = SpecialInfectedTacticsDomain.SelectHighestPriorityGoal(in snapshot);
                ActiveGoalKind = desiredGoal;
                UpdateDomainFallbackDestination(desiredGoal, selfPos, distToPlayer);

                if (!_hasRequestedInitialGoal || desiredGoal != _lastRequestedGoalKind)
                {
                    _hasRequestedInitialGoal = true;
                    _lastRequestedGoalKind = desiredGoal;
                    _replanRequestCount++;
                    _actionProvider.RequestGoal(MapGoalType(desiredGoal), resolve: true);
                }
            }

            _agentBehaviour.Run(deltaTime);

            steeringDestination = _resolvedSteeringDestination;
            shouldHoldPosition = ActiveGoalKind == TacticalGoalKind.MaintainScreamRange
                && SpecialInfectedTacticsDomain.IsWithinScreamRange(distToPlayer);
        }

        public bool TryTickTacticalBrain(
            CoopZombieAgent agent,
            in ZombieContext context,
            float sliceDt,
            Vector3 targetPosition,
            ref Vector3 steeringDestination,
            out bool shouldHoldPosition)
        {
            if (!_configured)
            {
                SpecialInfectedArchetype mapped = SpecialInfectedTacticsDomain.TryMapZombieArchetype(context.Archetype, out SpecialInfectedArchetype special)
                    ? special
                    : SpecialInfectedArchetype.Stalker;
                Configure(context.EntityId, mapped);
            }

            Vector3 barricadePos = agent != null && agent.AssignedBarricade != null
                ? agent.AssignedBarricade.transform.position
                : targetPosition;
            bool weakBarricade = agent != null && agent.AssignedBarricade != null && !agent.HasEnteredArena;
            bool aimedAt = !context.HasLineOfSight ? false : _playerAimingAtSelf;

            SetTacticalSensors(
                targetPosition,
                aimedAt,
                weakBarricade,
                barricadePos,
                context.CurrentHealthRatio,
                _abilityOffCooldown);

            TickBrain(sliceDt, ref steeringDestination, out shouldHoldPosition);
            return true;
        }

        internal void NotifyGoapTarget(Vector3 targetPos)
        {
            _resolvedSteeringDestination = targetPos;
        }

        private bool TryAttachPlannerSlot()
        {
            if (_hasPlannerSlot)
                return true;

            if (!CoopSpecialInfectedGoapHub.TryAcquirePlannerSlot(_entityId))
                return false;

            _hasPlannerSlot = true;
            IAgentType agentType = CoopSpecialInfectedGoapHub.EnsureAgentType();

            if (_actionProvider == null)
            {
                _actionProvider = gameObject.GetComponent<GoapActionProvider>();
                if (_actionProvider == null)
                    _actionProvider = gameObject.AddComponent<GoapActionProvider>();
                _actionProvider.LoggerConfig.DebugMode = CrashKonijn.Agent.Core.DebugMode.None;
            }

            if (_agentBehaviour == null)
            {
                _agentBehaviour = gameObject.GetComponent<AgentBehaviour>();
                if (_agentBehaviour == null)
                    _agentBehaviour = gameObject.AddComponent<AgentBehaviour>();
                _agentBehaviour.LoggerConfig.DebugMode = CrashKonijn.Agent.Core.DebugMode.None;
                _agentBehaviour.RunInUnityUpdate = false;
                _agentBehaviour.Events.OnActionStart += HandleActionStart;
            }

            _actionProvider.AgentType = agentType;
            _agentBehaviour.ActionProvider = _actionProvider;
            _hasRequestedInitialGoal = false;
            return true;
        }

        private void HandleActionStart(IAction action)
        {
            _activeGoapActionName = action != null ? action.GetType().Name : string.Empty;
        }

        private void UpdateDomainFallbackDestination(TacticalGoalKind goalKind, Vector3 selfPos, float distToPlayer)
        {
            switch (goalKind)
            {
                case TacticalGoalKind.FlankPlayer:
                case TacticalGoalKind.RepositionCover:
                    float angle = SpecialInfectedTacticsDomain.ComputeFlankAngleDegrees(_entityId);
                    float standOff = goalKind == TacticalGoalKind.RepositionCover
                        ? Mathf.Max(8f, distToPlayer)
                        : Mathf.Max(2.5f, Mathf.Min(distToPlayer * 0.75f, 6f));
                    SpecialInfectedTacticsDomain.ComputeFlankOffsetXZ(
                        selfPos.x,
                        selfPos.z,
                        _playerWorldPosition.x,
                        _playerWorldPosition.z,
                        angle,
                        standOff,
                        out float flankX,
                        out float flankZ);
                    _resolvedSteeringDestination = new Vector3(flankX, _playerWorldPosition.y, flankZ);
                    break;

                case TacticalGoalKind.MaintainScreamRange:
                    SpecialInfectedTacticsDomain.ComputeScreamRangePointXZ(
                        selfPos.x,
                        selfPos.z,
                        _playerWorldPosition.x,
                        _playerWorldPosition.z,
                        out float screamX,
                        out float screamZ);
                    _resolvedSteeringDestination = new Vector3(screamX, _playerWorldPosition.y, screamZ);
                    break;

                case TacticalGoalKind.BreachWeakestBarricade:
                    _resolvedSteeringDestination = _weakBarricadeWorldPosition;
                    break;

                default:
                    _resolvedSteeringDestination = _playerWorldPosition;
                    break;
            }
        }

        private static Type MapGoalType(TacticalGoalKind goalKind)
        {
            switch (goalKind)
            {
                case TacticalGoalKind.FlankPlayer:
                case TacticalGoalKind.RepositionCover:
                    return typeof(FlankGoal);
                case TacticalGoalKind.BreachWeakestBarricade:
                    return typeof(BreachBarricadeGoal);
                case TacticalGoalKind.MaintainScreamRange:
                    return typeof(ScreamRangeGoal);
                default:
                    return typeof(EliminatePlayerGoal);
            }
        }

        private void OnDisable()
        {
            if (_hasPlannerSlot)
            {
                CoopSpecialInfectedGoapHub.ReleasePlannerSlot(_entityId);
                _hasPlannerSlot = false;
            }
        }

        private void OnDestroy()
        {
            if (_agentBehaviour != null)
                _agentBehaviour.Events.OnActionStart -= HandleActionStart;

            if (_hasPlannerSlot)
            {
                CoopSpecialInfectedGoapHub.ReleasePlannerSlot(_entityId);
                _hasPlannerSlot = false;
            }
        }
    }
}
