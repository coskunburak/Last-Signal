using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityHFSM;

namespace LastSignal.CoopZombies.Runtime
{
    public enum WeaponHsmGroup : byte
    {
        Traversal = 0,
        Combat = 1
    }

    /// <summary>
    /// S035B pre-allocated UnityHFSM hierarchical state machine driving 1P weapon lifecycle
    /// (Combat sub-FSM: Ready/Firing/Reloading/MeleeBash; Traversal sub-FSM: Equip/SprintLowered).
    /// All states, transitions, and delegates are constructed once for 0 B/frame steady-state GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopWeaponStateMachineDriver : MonoBehaviour
    {
        [SerializeField] private CoopWeaponViewModelRig _viewModelRig;
        [SerializeField] private CoopPlayableUpperBodyMixer _upperBodyMixer;
        [SerializeField, Min(0.01f)] private float _equipDuration = CombatStateGraphDomain.DefaultEquipDurationSeconds;
        [SerializeField, Min(0.01f)] private float _fireRecoveryDuration = CombatStateGraphDomain.DefaultFireRecoverySeconds;
        [SerializeField, Min(0.01f)] private float _meleeDuration = CombatStateGraphDomain.DefaultMeleeDurationSeconds;
        [SerializeField, Min(0.05f)] private float _reloadDuration = CombatStateGraphDomain.DefaultReloadDurationSeconds;
        [SerializeField, Min(1)] private int _magCapacity = 30;

        private StateMachine<WeaponHsmGroup, WeaponHsmGroup, byte> _rootFsm;
        private StateMachine<WeaponHsmGroup, WeaponCycleState, byte> _combatFsm;
        private StateMachine<WeaponHsmGroup, WeaponCycleState, byte> _traversalFsm;

        private WeaponTransitionContext _context;
        private WeaponCycleState _currentState = WeaponCycleState.Ready;
        private WeaponCycleState _previousState = WeaponCycleState.Ready;

        private bool _fireBuffered;
        private bool _reloadBuffered;
        private bool _meleeBuffered;
        private bool _isSprinting;
        private int _ammoInMag = 30;
        private int _reserveAmmo = 120;
        private float _stateElapsed;
        private int _lastTickFrame = -1;
        private bool _initialized;
        private bool _suppressTransitionCounting;

        public event Action<WeaponCycleState, WeaponCycleState> StateTransitioned;

        public WeaponCycleState CurrentState => _currentState;
        public WeaponCycleState PreviousState => _previousState;
        public WeaponHsmGroup CurrentGroup => _initialized ? _rootFsm.ActiveStateName : WeaponHsmGroup.Combat;
        public float StateElapsedSeconds => _stateElapsed;
        public int TransitionCount { get; private set; }
        public int ReloadCanceledCount { get; private set; }
        public int ReloadCompletedCount { get; private set; }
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

            if (_viewModelRig == null)
                _viewModelRig = GetComponentInChildren<CoopWeaponViewModelRig>(true);
            if (_upperBodyMixer == null)
                _upperBodyMixer = GetComponentInChildren<CoopPlayableUpperBodyMixer>(true);

            _combatFsm = new StateMachine<WeaponHsmGroup, WeaponCycleState, byte>(needsExitTime: false, rememberLastState: false);
            _combatFsm.AddState(WeaponCycleState.Ready, new State<WeaponCycleState, byte>(onEnter: OnEnterReady));
            _combatFsm.AddState(WeaponCycleState.Firing, new State<WeaponCycleState, byte>(onEnter: OnEnterFiring));
            _combatFsm.AddState(WeaponCycleState.Reloading, new State<WeaponCycleState, byte>(onEnter: OnEnterReloading));
            _combatFsm.AddState(WeaponCycleState.MeleeBash, new State<WeaponCycleState, byte>(onEnter: OnEnterMeleeBash));
            _combatFsm.SetStartState(WeaponCycleState.Ready);

            // Combat transitions in deterministic priority order.
            _combatFsm.AddTransition(new Transition<WeaponCycleState>(WeaponCycleState.Ready, WeaponCycleState.MeleeBash, CanReadyToMelee));
            _combatFsm.AddTransition(new Transition<WeaponCycleState>(WeaponCycleState.Ready, WeaponCycleState.Firing, CanReadyToFire));
            _combatFsm.AddTransition(new Transition<WeaponCycleState>(WeaponCycleState.Ready, WeaponCycleState.Reloading, CanReadyToReload));

            _combatFsm.AddTransition(new Transition<WeaponCycleState>(WeaponCycleState.Firing, WeaponCycleState.MeleeBash, CanFiringToMelee));
            _combatFsm.AddTransition(new Transition<WeaponCycleState>(WeaponCycleState.Firing, WeaponCycleState.Reloading, CanFiringToReload));
            _combatFsm.AddTransition(new Transition<WeaponCycleState>(WeaponCycleState.Firing, WeaponCycleState.Ready, CanFiringToReady));

            _combatFsm.AddTransition(new Transition<WeaponCycleState>(
                WeaponCycleState.Reloading,
                WeaponCycleState.Ready,
                CanReloadComplete,
                onTransition: OnReloadCompletedTransition));
            _combatFsm.AddTransition(new Transition<WeaponCycleState>(
                WeaponCycleState.Reloading,
                WeaponCycleState.MeleeBash,
                CanReloadToMelee,
                onTransition: OnReloadCanceledTransition));
            _combatFsm.AddTransition(new Transition<WeaponCycleState>(
                WeaponCycleState.Reloading,
                WeaponCycleState.Firing,
                CanReloadToFire,
                onTransition: OnReloadCanceledTransition));

            _combatFsm.AddTransition(new Transition<WeaponCycleState>(WeaponCycleState.MeleeBash, WeaponCycleState.Ready, CanMeleeToReady));

            _traversalFsm = new StateMachine<WeaponHsmGroup, WeaponCycleState, byte>(needsExitTime: false, rememberLastState: false);
            _traversalFsm.AddState(WeaponCycleState.Equip, new State<WeaponCycleState, byte>(onEnter: OnEnterEquip));
            _traversalFsm.AddState(WeaponCycleState.SprintLowered, new State<WeaponCycleState, byte>(onEnter: OnEnterSprintLowered));
            _traversalFsm.SetStartState(WeaponCycleState.Equip);

            _rootFsm = new StateMachine<WeaponHsmGroup, WeaponHsmGroup, byte>();
            _rootFsm.AddState(WeaponHsmGroup.Combat, _combatFsm);
            _rootFsm.AddState(WeaponHsmGroup.Traversal, _traversalFsm);
            _rootFsm.SetStartState(WeaponHsmGroup.Combat);

            _rootFsm.AddTransition(new Transition<WeaponHsmGroup>(
                WeaponHsmGroup.Combat,
                WeaponHsmGroup.Traversal,
                CanCombatToSprintLowered,
                onTransition: OnCombatToSprintTransition));
            _rootFsm.AddTransition(new Transition<WeaponHsmGroup>(
                WeaponHsmGroup.Traversal,
                WeaponHsmGroup.Combat,
                CanEquipToReady,
                onTransition: OnTraversalToReadyTransition));
            _rootFsm.AddTransition(new Transition<WeaponHsmGroup>(
                WeaponHsmGroup.Traversal,
                WeaponHsmGroup.Combat,
                CanSprintToMelee,
                onTransition: OnTraversalToMeleeTransition));
            _rootFsm.AddTransition(new Transition<WeaponHsmGroup>(
                WeaponHsmGroup.Traversal,
                WeaponHsmGroup.Combat,
                CanSprintToReady,
                onTransition: OnTraversalToReadyTransition));

            _suppressTransitionCounting = true;
            _rootFsm.Init();
            _suppressTransitionCounting = false;

            TransitionCount = 0;
            ReloadCanceledCount = 0;
            ReloadCompletedCount = 0;
            _initialized = true;
        }

        public void BindDependencies(CoopWeaponViewModelRig viewModelRig, CoopPlayableUpperBodyMixer upperBodyMixer)
        {
            _viewModelRig = viewModelRig;
            _upperBodyMixer = upperBodyMixer;
        }

        public void ConfigureDurations(
            float equipDuration = CombatStateGraphDomain.DefaultEquipDurationSeconds,
            float fireRecoveryDuration = CombatStateGraphDomain.DefaultFireRecoverySeconds,
            float meleeDuration = CombatStateGraphDomain.DefaultMeleeDurationSeconds,
            float reloadDuration = CombatStateGraphDomain.DefaultReloadDurationSeconds,
            int magCapacity = 30)
        {
            _equipDuration = Mathf.Max(0.01f, equipDuration);
            _fireRecoveryDuration = Mathf.Max(0.01f, fireRecoveryDuration);
            _meleeDuration = Mathf.Max(0.01f, meleeDuration);
            _reloadDuration = Mathf.Max(0.05f, reloadDuration);
            _magCapacity = Mathf.Max(1, magCapacity);
        }

        public void SetInputs(
            bool fireBuffered,
            bool reloadBuffered,
            bool meleeBuffered,
            bool isSprinting,
            int ammoInMag,
            int reserveAmmo)
        {
            _fireBuffered = fireBuffered;
            _reloadBuffered = reloadBuffered;
            _meleeBuffered = meleeBuffered;
            _isSprinting = isSprinting;
            _ammoInMag = ammoInMag < 0 ? 0 : ammoInMag;
            _reserveAmmo = reserveAmmo < 0 ? 0 : reserveAmmo;
        }

        public void TriggerEquip()
        {
            EnsureInitialized();
            _traversalFsm.SetStartState(WeaponCycleState.Equip);
            if (_rootFsm.ActiveStateName == WeaponHsmGroup.Traversal)
                _traversalFsm.RequestStateChange(WeaponCycleState.Equip, forceInstantly: true);
            else
                _rootFsm.RequestStateChange(WeaponHsmGroup.Traversal, forceInstantly: true);
        }

        public void ResetToReady()
        {
            EnsureInitialized();
            _fireBuffered = false;
            _reloadBuffered = false;
            _meleeBuffered = false;
            _isSprinting = false;
            _stateElapsed = 0f;

            _suppressTransitionCounting = true;
            _combatFsm.SetStartState(WeaponCycleState.Ready);
            if (_rootFsm.ActiveStateName == WeaponHsmGroup.Combat)
                _combatFsm.RequestStateChange(WeaponCycleState.Ready, forceInstantly: true);
            else
                _rootFsm.RequestStateChange(WeaponHsmGroup.Combat, forceInstantly: true);
            _suppressTransitionCounting = false;

            TransitionCount = 0;
            ReloadCanceledCount = 0;
            ReloadCompletedCount = 0;
        }

        public void Tick(float deltaTime)
        {
            _lastTickFrame = Time.frameCount;
            EnsureInitialized();

            if (deltaTime > 0f)
                _stateElapsed += deltaTime;

            RebuildContext();
            _rootFsm.OnLogic();
        }

        private void RebuildContext()
        {
            _context = new WeaponTransitionContext(
                _fireBuffered,
                _reloadBuffered,
                _meleeBuffered,
                _isSprinting,
                _ammoInMag,
                _reserveAmmo,
                _stateElapsed,
                _reloadDuration);
        }

        private void EnterWeaponState(WeaponCycleState next)
        {
            _stateElapsed = 0f;
            _previousState = _currentState;
            _currentState = next;

            if (!_suppressTransitionCounting)
            {
                TransitionCount++;
                StateTransitioned?.Invoke(_previousState, next);
            }

            if (_viewModelRig != null)
                _viewModelRig.NotifyWeaponCycleState(next);

            if (_upperBodyMixer != null)
            {
                if (next == WeaponCycleState.Reloading)
                    _upperBodyMixer.PlayReload();
                else if (next == WeaponCycleState.MeleeBash)
                    _upperBodyMixer.PlayMeleeBash();
                else if (next == WeaponCycleState.Ready || next == WeaponCycleState.SprintLowered)
                    _upperBodyMixer.StopUpperBody();
            }
        }

        private void OnEnterReady(State<WeaponCycleState, byte> state) => EnterWeaponState(WeaponCycleState.Ready);
        private void OnEnterFiring(State<WeaponCycleState, byte> state) => EnterWeaponState(WeaponCycleState.Firing);
        private void OnEnterReloading(State<WeaponCycleState, byte> state) => EnterWeaponState(WeaponCycleState.Reloading);
        private void OnEnterMeleeBash(State<WeaponCycleState, byte> state) => EnterWeaponState(WeaponCycleState.MeleeBash);
        private void OnEnterEquip(State<WeaponCycleState, byte> state) => EnterWeaponState(WeaponCycleState.Equip);
        private void OnEnterSprintLowered(State<WeaponCycleState, byte> state) => EnterWeaponState(WeaponCycleState.SprintLowered);

        private bool CanReadyToMelee(Transition<WeaponCycleState> t) =>
            CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Ready, in _context);

        private bool CanReadyToFire(Transition<WeaponCycleState> t) =>
            CombatStateGraphDomain.CanFireFromReady(in _context);

        private bool CanReadyToReload(Transition<WeaponCycleState> t) =>
            CombatStateGraphDomain.CanStartReload(in _context, _magCapacity);

        private bool CanFiringToMelee(Transition<WeaponCycleState> t) =>
            CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Firing, in _context);

        private bool CanFiringToReload(Transition<WeaponCycleState> t) =>
            _stateElapsed >= _fireRecoveryDuration
            && CombatStateGraphDomain.CanStartReload(in _context, _magCapacity);

        private bool CanFiringToReady(Transition<WeaponCycleState> t) =>
            _stateElapsed >= _fireRecoveryDuration
            && (!_context.FireBuffered || _context.AmmoInMag <= 0);

        private bool CanReloadComplete(Transition<WeaponCycleState> t) =>
            CombatStateGraphDomain.IsReloadComplete(in _context);

        private bool CanReloadToMelee(Transition<WeaponCycleState> t) =>
            CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Reloading, in _context);

        private bool CanReloadToFire(Transition<WeaponCycleState> t) =>
            CombatStateGraphDomain.CanFireCancelReload(in _context);

        private bool CanMeleeToReady(Transition<WeaponCycleState> t) =>
            _stateElapsed >= _meleeDuration;

        private bool CanCombatToSprintLowered(Transition<WeaponHsmGroup> t)
        {
            WeaponCycleState active = _combatFsm.ActiveStateName;
            switch (active)
            {
                case WeaponCycleState.Ready:
                    return _context.IsSprinting
                        && !CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Ready, in _context);
                case WeaponCycleState.Firing:
                    return _stateElapsed >= _fireRecoveryDuration
                        && _context.IsSprinting
                        && !CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Firing, in _context);
                case WeaponCycleState.Reloading:
                    return !CombatStateGraphDomain.IsReloadComplete(in _context)
                        && !CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.Reloading, in _context)
                        && !CombatStateGraphDomain.CanFireCancelReload(in _context)
                        && CombatStateGraphDomain.CanSprintCancelReload(in _context);
                default:
                    return false;
            }
        }

        private bool CanEquipToReady(Transition<WeaponHsmGroup> t) =>
            _traversalFsm.ActiveStateName == WeaponCycleState.Equip && _stateElapsed >= _equipDuration;

        private bool CanSprintToMelee(Transition<WeaponHsmGroup> t) =>
            _traversalFsm.ActiveStateName == WeaponCycleState.SprintLowered
            && CombatStateGraphDomain.CanMeleeInterrupt(WeaponCycleState.SprintLowered, in _context);

        private bool CanSprintToReady(Transition<WeaponHsmGroup> t) =>
            _traversalFsm.ActiveStateName == WeaponCycleState.SprintLowered && !_context.IsSprinting;

        private void OnReloadCompletedTransition(Transition<WeaponCycleState> t) => ReloadCompletedCount++;
        private void OnReloadCanceledTransition(Transition<WeaponCycleState> t) => ReloadCanceledCount++;

        private void OnCombatToSprintTransition(Transition<WeaponHsmGroup> t)
        {
            if (_combatFsm.ActiveStateName == WeaponCycleState.Reloading)
                ReloadCanceledCount++;

            _traversalFsm.SetStartState(WeaponCycleState.SprintLowered);
        }

        private void OnTraversalToReadyTransition(Transition<WeaponHsmGroup> t)
        {
            _combatFsm.SetStartState(WeaponCycleState.Ready);
        }

        private void OnTraversalToMeleeTransition(Transition<WeaponHsmGroup> t)
        {
            _combatFsm.SetStartState(WeaponCycleState.MeleeBash);
        }
    }
}
