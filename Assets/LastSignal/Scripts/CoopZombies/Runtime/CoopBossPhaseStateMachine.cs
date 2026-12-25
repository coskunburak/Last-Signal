using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityHFSM;

namespace LastSignal.CoopZombies.Runtime
{
    public enum BossArchetypeKind : byte
    {
        SignalHusk = 0,
        Howler = 1
    }

    public enum BossHsmGroup : byte
    {
        Active = 0,
        Dead = 1
    }

    /// <summary>
    /// S035B pre-allocated hierarchical UnityHFSM boss phase state machine for Signal Husk and Howler.
    /// Evaluates deterministic phase priority via <see cref="CombatStateGraphDomain.EvaluateBossPhase"/>
    /// and dispatches null-safe S034A camera impulses, S034D flashlight surges, and S035B Playables clips.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopBossPhaseStateMachine : MonoBehaviour
    {
        [SerializeField] private BossArchetypeKind _archetype = BossArchetypeKind.SignalHusk;
        [SerializeField] private CoopPlayableUpperBodyMixer _upperBodyMixer;

        private StateMachine<BossHsmGroup, BossHsmGroup, byte> _rootFsm;
        private StateMachine<BossHsmGroup, BossPhaseState, byte> _activeFsm;

        private float _hpRatio01 = 1f;
        private bool _inBarricadeRange;
        private bool _staggered;
        private bool _roarCooldownReady;
        private BossPhaseState _desiredPhase = BossPhaseState.Stalk;
        private BossPhaseState _currentPhase = BossPhaseState.Stalk;
        private BossPhaseState _previousPhase = BossPhaseState.Stalk;
        private float _phaseElapsed;
        private int _lastTickFrame = -1;
        private bool _initialized;
        private bool _suppressTransitionCounting;

        public event Action<BossPhaseState, BossPhaseState> PhaseTransitioned;

        public BossArchetypeKind Archetype => _archetype;
        public BossPhaseState CurrentPhase => _currentPhase;
        public BossPhaseState PreviousPhase => _previousPhase;
        public BossHsmGroup CurrentGroup => _initialized ? _rootFsm.ActiveStateName : BossHsmGroup.Active;
        public bool IsEnraged => _currentPhase == BossPhaseState.EnragedRush || CombatStateGraphDomain.IsBossEnraged(_hpRatio01);
        public float HpRatio01 => _hpRatio01;
        public float PhaseElapsedSeconds => _phaseElapsed;
        public int TransitionCount { get; private set; }
        public int RoarImpulseTriggerCount { get; private set; }
        public int FlashlightSurgeTriggerCount { get; private set; }
        public int EnrageTransitionCount { get; private set; }
        public bool IsInitialized => _initialized;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Update()
        {
            if (_lastTickFrame != Time.frameCount)
                Tick(Time.deltaTime);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            if (_upperBodyMixer == null)
                _upperBodyMixer = GetComponentInChildren<CoopPlayableUpperBodyMixer>(true);

            _activeFsm = new StateMachine<BossHsmGroup, BossPhaseState, byte>(needsExitTime: false, rememberLastState: false);
            _activeFsm.AddState(BossPhaseState.Stalk, new State<BossPhaseState, byte>(onEnter: OnEnterStalk));
            _activeFsm.AddState(BossPhaseState.BreachBarricade, new State<BossPhaseState, byte>(onEnter: OnEnterBreachBarricade));
            _activeFsm.AddState(BossPhaseState.TelegraphRoar, new State<BossPhaseState, byte>(onEnter: OnEnterTelegraphRoar));
            _activeFsm.AddState(BossPhaseState.EnragedRush, new State<BossPhaseState, byte>(onEnter: OnEnterEnragedRush));
            _activeFsm.AddState(BossPhaseState.MicroStagger, new State<BossPhaseState, byte>(onEnter: OnEnterMicroStagger));
            _activeFsm.SetStartState(BossPhaseState.Stalk);

            // Priority order: MicroStagger > EnragedRush > TelegraphRoar > BreachBarricade > Stalk.
            _activeFsm.AddTransitionFromAny(new Transition<BossPhaseState>(default, BossPhaseState.MicroStagger, IsDesiredMicroStagger));
            _activeFsm.AddTransitionFromAny(new Transition<BossPhaseState>(default, BossPhaseState.EnragedRush, IsDesiredEnragedRush));
            _activeFsm.AddTransitionFromAny(new Transition<BossPhaseState>(default, BossPhaseState.TelegraphRoar, IsDesiredTelegraphRoar));
            _activeFsm.AddTransitionFromAny(new Transition<BossPhaseState>(default, BossPhaseState.BreachBarricade, IsDesiredBreachBarricade));
            _activeFsm.AddTransitionFromAny(new Transition<BossPhaseState>(default, BossPhaseState.Stalk, IsDesiredStalk));

            _rootFsm = new StateMachine<BossHsmGroup, BossHsmGroup, byte>();
            _rootFsm.AddState(BossHsmGroup.Active, _activeFsm);
            _rootFsm.AddState(BossHsmGroup.Dead, new State<BossHsmGroup, byte>(onEnter: OnEnterDead));
            _rootFsm.SetStartState(BossHsmGroup.Active);

            _rootFsm.AddTransition(new Transition<BossHsmGroup>(BossHsmGroup.Active, BossHsmGroup.Dead, IsDesiredDead));
            _rootFsm.AddTransition(new Transition<BossHsmGroup>(
                BossHsmGroup.Dead,
                BossHsmGroup.Active,
                IsDesiredActive,
                onTransition: OnReviveToActiveTransition));

            _suppressTransitionCounting = true;
            _rootFsm.Init();
            _suppressTransitionCounting = false;

            TransitionCount = 0;
            RoarImpulseTriggerCount = 0;
            FlashlightSurgeTriggerCount = 0;
            EnrageTransitionCount = 0;
            _initialized = true;
        }

        public void Configure(BossArchetypeKind archetype, CoopPlayableUpperBodyMixer upperBodyMixer = null)
        {
            _archetype = archetype;
            if (upperBodyMixer != null)
                _upperBodyMixer = upperBodyMixer;
        }

        public void SetBossSignals(
            float hpRatio01,
            bool inBarricadeRange,
            bool staggered,
            bool roarCooldownReady)
        {
            _hpRatio01 = hpRatio01;
            _inBarricadeRange = inBarricadeRange;
            _staggered = staggered;
            _roarCooldownReady = roarCooldownReady;
        }

        public void ResetBoss(float hpRatio01 = 1f)
        {
            EnsureInitialized();
            _hpRatio01 = hpRatio01;
            _inBarricadeRange = false;
            _staggered = false;
            _roarCooldownReady = false;
            _desiredPhase = CombatStateGraphDomain.EvaluateBossPhase(_hpRatio01, false, false, false);
            _phaseElapsed = 0f;

            _suppressTransitionCounting = true;
            if (_desiredPhase == BossPhaseState.Dead)
            {
                _rootFsm.RequestStateChange(BossHsmGroup.Dead, forceInstantly: true);
            }
            else
            {
                _activeFsm.SetStartState(_desiredPhase);
                if (_rootFsm.ActiveStateName == BossHsmGroup.Active)
                    _activeFsm.RequestStateChange(_desiredPhase, forceInstantly: true);
                else
                    _rootFsm.RequestStateChange(BossHsmGroup.Active, forceInstantly: true);
            }
            _suppressTransitionCounting = false;

            TransitionCount = 0;
            RoarImpulseTriggerCount = 0;
            FlashlightSurgeTriggerCount = 0;
            EnrageTransitionCount = 0;
        }

        public void Tick(float deltaTime)
        {
            _lastTickFrame = Time.frameCount;
            EnsureInitialized();

            if (deltaTime > 0f)
                _phaseElapsed += deltaTime;

            _desiredPhase = CombatStateGraphDomain.EvaluateBossPhase(
                _hpRatio01,
                _inBarricadeRange,
                _staggered,
                _roarCooldownReady);

            _rootFsm.OnLogic();
        }

        private void EnterPhase(BossPhaseState next)
        {
            _phaseElapsed = 0f;
            _previousPhase = _currentPhase;
            _currentPhase = next;

            if (!_suppressTransitionCounting)
            {
                TransitionCount++;
                PhaseTransitioned?.Invoke(_previousPhase, next);
            }

            switch (next)
            {
                case BossPhaseState.TelegraphRoar:
                    TriggerRoarFeedback();
                    break;
                case BossPhaseState.EnragedRush:
                    if (!_suppressTransitionCounting)
                        EnrageTransitionCount++;
                    TriggerRoarFeedback();
                    break;
                case BossPhaseState.BreachBarricade:
                    if (_upperBodyMixer != null)
                        _upperBodyMixer.PlaySwipe();
                    break;
                case BossPhaseState.Dead:
                    if (_upperBodyMixer != null)
                        _upperBodyMixer.StopUpperBody();
                    break;
            }
        }

        private void TriggerRoarFeedback()
        {
            SpatialImpulseKind impulseKind = _archetype == BossArchetypeKind.Howler
                ? SpatialImpulseKind.HowlerScream
                : SpatialImpulseKind.SignalHuskRoar;

            if (CoopSpatialCameraImpulseDirector.TryTrigger(impulseKind, transform.position))
                RoarImpulseTriggerCount++;

            CoopTacticalFlashlightController.NotifyGlobalFault(FlashlightFaultKind.BossRoarSurge);
            FlashlightSurgeTriggerCount++;

            if (_upperBodyMixer != null)
                _upperBodyMixer.PlayRoar();
        }

        private void OnEnterStalk(State<BossPhaseState, byte> state) => EnterPhase(BossPhaseState.Stalk);
        private void OnEnterBreachBarricade(State<BossPhaseState, byte> state) => EnterPhase(BossPhaseState.BreachBarricade);
        private void OnEnterTelegraphRoar(State<BossPhaseState, byte> state) => EnterPhase(BossPhaseState.TelegraphRoar);
        private void OnEnterEnragedRush(State<BossPhaseState, byte> state) => EnterPhase(BossPhaseState.EnragedRush);
        private void OnEnterMicroStagger(State<BossPhaseState, byte> state) => EnterPhase(BossPhaseState.MicroStagger);
        private void OnEnterDead(State<BossHsmGroup, byte> state) => EnterPhase(BossPhaseState.Dead);

        private bool IsDesiredMicroStagger(Transition<BossPhaseState> t) => _desiredPhase == BossPhaseState.MicroStagger;
        private bool IsDesiredEnragedRush(Transition<BossPhaseState> t) => _desiredPhase == BossPhaseState.EnragedRush;
        private bool IsDesiredTelegraphRoar(Transition<BossPhaseState> t) => _desiredPhase == BossPhaseState.TelegraphRoar;
        private bool IsDesiredBreachBarricade(Transition<BossPhaseState> t) => _desiredPhase == BossPhaseState.BreachBarricade;
        private bool IsDesiredStalk(Transition<BossPhaseState> t) => _desiredPhase == BossPhaseState.Stalk;

        private bool IsDesiredDead(Transition<BossHsmGroup> t) => _desiredPhase == BossPhaseState.Dead;
        private bool IsDesiredActive(Transition<BossHsmGroup> t) => _desiredPhase != BossPhaseState.Dead;

        private void OnReviveToActiveTransition(Transition<BossHsmGroup> t)
        {
            BossPhaseState target = _desiredPhase == BossPhaseState.Dead ? BossPhaseState.Stalk : _desiredPhase;
            _activeFsm.SetStartState(target);
        }
    }
}
