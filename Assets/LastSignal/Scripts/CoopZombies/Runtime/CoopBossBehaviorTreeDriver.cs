using CleverCrow.Fluid.BTs.Tasks;
using CleverCrow.Fluid.BTs.Trees;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public enum BossBehaviorActionKind : byte
    {
        None = 0,
        EnragedSlam = 1,
        TelegraphedRoar = 2,
        BarricadeSmash = 3,
        HeavyChase = 4
    }

    /// <summary>
    /// Code-driven Fluid Behavior Tree driver for Signal Husk boss combat selectors,
    /// compatible with the Fluid Behavior Tree runtime Inspector Tree Visualizer and 0 B/frame steady-state GC.
    /// </summary>
    public sealed class CoopBossBehaviorTreeDriver : MonoBehaviour, ITacticalAiBrain
    {
        public const float EnragedSlamRangeMeters = 4.5f;
        public const float EnragedHealthThreshold01 = SpecialInfectedTacticsDomain.BossEnragedHealthRatio;

        [SerializeField] private BehaviorTree _tree;

        private float _healthRatio01 = 1f;
        private float _distanceToPlayerMeters = 10f;
        private bool _hasWeakBarricadeNearby;
        private bool _roarOffCooldown;
        private bool _slamOffCooldown;
        private Vector3 _playerPosition;
        private Vector3 _weakBarricadePosition;

        private BossBehaviorActionKind _lastExecutedAction = BossBehaviorActionKind.None;
        private bool _lastTickSucceeded;
        private int _enragedSlamCount;
        private int _telegraphedRoarCount;
        private int _barricadeSmashCount;
        private int _heavyChaseCount;

        public bool HasValidTree => _tree != null;
        public string TreeName => _tree != null ? _tree.Name : string.Empty;
        public int TreeTickCount => _tree != null ? _tree.TickCount : 0;
        public int SelectorBranchCount =>
            _tree != null && _tree.Root.Children.Count > 0 && _tree.Root.Children[0].Children != null
                ? _tree.Root.Children[0].Children.Count
                : 0;
        public BossBehaviorActionKind LastExecutedAction => _lastExecutedAction;
        public bool LastTickSucceeded => _lastTickSucceeded;
        public int EnragedSlamCount => _enragedSlamCount;
        public int TelegraphedRoarCount => _telegraphedRoarCount;
        public int BarricadeSmashCount => _barricadeSmashCount;
        public int HeavyChaseCount => _heavyChaseCount;

        private void Awake()
        {
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (_tree != null)
                return;

            _tree = new BehaviorTreeBuilder(gameObject)
                .Name("SignalHuskBossTree")
                .Selector("BossAttackSelector")
                    .Sequence("EnragedSlamSequence")
                        .Condition("IsEnragedSlamReady", CheckEnragedSlamReady)
                        .Do("ExecuteEnragedSlam", ExecuteEnragedSlam)
                    .End()
                    .Sequence("TelegraphedRoarSequence")
                        .Condition("IsTelegraphedRoarReady", CheckTelegraphedRoarReady)
                        .Do("ExecuteTelegraphedRoar", ExecuteTelegraphedRoar)
                    .End()
                    .Sequence("BarricadeSmashSequence")
                        .Condition("IsBarricadeSmashReady", CheckBarricadeSmashReady)
                        .Do("ExecuteBarricadeSmash", ExecuteBarricadeSmash)
                    .End()
                    .Do("HeavyChaseAction", ExecuteHeavyChase)
                .End()
                .Build();
        }

        public void SetBossCombatContext(
            float healthRatio01,
            float distanceToPlayerMeters,
            bool hasWeakBarricadeNearby,
            bool roarOffCooldown,
            bool slamOffCooldown,
            Vector3 playerPosition,
            Vector3 weakBarricadePosition)
        {
            _healthRatio01 = Mathf.Clamp01(healthRatio01);
            _distanceToPlayerMeters = Mathf.Max(0f, distanceToPlayerMeters);
            _hasWeakBarricadeNearby = hasWeakBarricadeNearby;
            _roarOffCooldown = roarOffCooldown;
            _slamOffCooldown = slamOffCooldown;
            _playerPosition = playerPosition;
            _weakBarricadePosition = weakBarricadePosition;
        }

        public BossBehaviorActionKind TickTree(float deltaTime)
        {
            EnsureInitialized();

            TaskStatus status = _tree.Tick();
            _lastTickSucceeded = status == TaskStatus.Success;
            return _lastExecutedAction;
        }

        public bool TryTickTacticalBrain(
            CoopZombieAgent agent,
            in ZombieContext context,
            float sliceDt,
            Vector3 targetPosition,
            ref Vector3 steeringDestination,
            out bool shouldHoldPosition)
        {
            bool weakBarricade = agent != null && agent.AssignedBarricade != null && !agent.HasEnteredArena;
            Vector3 barricadePos = weakBarricade
                ? agent.AssignedBarricade.transform.position
                : targetPosition;

            SetBossCombatContext(
                context.CurrentHealthRatio,
                context.DistanceToTarget,
                weakBarricade,
                _roarOffCooldown,
                _slamOffCooldown,
                targetPosition,
                barricadePos);

            BossBehaviorActionKind action = TickTree(sliceDt);
            if (action == BossBehaviorActionKind.BarricadeSmash && weakBarricade)
                steeringDestination = _weakBarricadePosition;
            else
                steeringDestination = targetPosition;

            shouldHoldPosition = action == BossBehaviorActionKind.EnragedSlam
                || action == BossBehaviorActionKind.TelegraphedRoar;
            return true;
        }

        private bool CheckEnragedSlamReady()
        {
            return _slamOffCooldown
                && _healthRatio01 <= EnragedHealthThreshold01
                && _distanceToPlayerMeters <= EnragedSlamRangeMeters;
        }

        private TaskStatus ExecuteEnragedSlam()
        {
            _lastExecutedAction = BossBehaviorActionKind.EnragedSlam;
            _enragedSlamCount++;
            return TaskStatus.Success;
        }

        private bool CheckTelegraphedRoarReady()
        {
            return _roarOffCooldown;
        }

        private TaskStatus ExecuteTelegraphedRoar()
        {
            _lastExecutedAction = BossBehaviorActionKind.TelegraphedRoar;
            _telegraphedRoarCount++;
            return TaskStatus.Success;
        }

        private bool CheckBarricadeSmashReady()
        {
            return _hasWeakBarricadeNearby;
        }

        private TaskStatus ExecuteBarricadeSmash()
        {
            _lastExecutedAction = BossBehaviorActionKind.BarricadeSmash;
            _barricadeSmashCount++;
            return TaskStatus.Success;
        }

        private TaskStatus ExecuteHeavyChase()
        {
            _lastExecutedAction = BossBehaviorActionKind.HeavyChase;
            _heavyChaseCount++;
            return TaskStatus.Success;
        }
    }
}
