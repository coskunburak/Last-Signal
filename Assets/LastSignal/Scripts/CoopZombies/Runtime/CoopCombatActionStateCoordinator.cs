using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    public readonly struct CombatActionFrameInput
    {
        public readonly float DeltaTime;
        public readonly bool CursorLocked;
        public readonly bool IsBlocked;
        public readonly bool IsQuickMeleeSwinging;
        public readonly bool CanSwapWeapon;
        public readonly bool CanSprintStamina;
        public readonly bool SprintWantsMoveForward;
        public readonly bool SprintHeld;
        public readonly bool FirePressedThisFrame;
        public readonly bool FireHeld;
        public readonly bool AdsPressedThisFrame;
        public readonly bool AdsHeld;
        public readonly bool ReloadPressedThisFrame;
        public readonly bool QuickMeleePressedThisFrame;
        public readonly bool SwapSlot0Pressed;
        public readonly bool SwapSlot1Pressed;
        public readonly bool CycleSlotPressed;
        public readonly bool IsAutoWeapon;
        public readonly float CurrentFireCooldown;

        public CombatActionFrameInput(
            float deltaTime,
            bool cursorLocked,
            bool isBlocked,
            bool isQuickMeleeSwinging,
            bool canSwapWeapon,
            bool canSprintStamina,
            bool sprintWantsMoveForward,
            bool sprintHeld,
            bool firePressedThisFrame,
            bool fireHeld,
            bool adsPressedThisFrame,
            bool adsHeld,
            bool reloadPressedThisFrame,
            bool quickMeleePressedThisFrame,
            bool swapSlot0Pressed,
            bool swapSlot1Pressed,
            bool cycleSlotPressed,
            bool isAutoWeapon,
            float currentFireCooldown)
        {
            DeltaTime = deltaTime;
            CursorLocked = cursorLocked;
            IsBlocked = isBlocked;
            IsQuickMeleeSwinging = isQuickMeleeSwinging;
            CanSwapWeapon = canSwapWeapon;
            CanSprintStamina = canSprintStamina;
            SprintWantsMoveForward = sprintWantsMoveForward;
            SprintHeld = sprintHeld;
            FirePressedThisFrame = firePressedThisFrame;
            FireHeld = fireHeld;
            AdsPressedThisFrame = adsPressedThisFrame;
            AdsHeld = adsHeld;
            ReloadPressedThisFrame = reloadPressedThisFrame;
            QuickMeleePressedThisFrame = quickMeleePressedThisFrame;
            SwapSlot0Pressed = swapSlot0Pressed;
            SwapSlot1Pressed = swapSlot1Pressed;
            CycleSlotPressed = cycleSlotPressed;
            IsAutoWeapon = isAutoWeapon;
            CurrentFireCooldown = currentFireCooldown;
        }
    }

    public readonly struct CombatActionFrameResult
    {
        public readonly bool ShouldSprint;
        public readonly bool ShouldAim;
        public readonly bool ExecuteFire;
        public readonly bool ExecuteReload;
        public readonly bool ExecuteQuickMelee;
        public readonly bool ExecuteSwapSlot;
        public readonly int SwapTargetSlot;
        public readonly WeaponCancelReason CancelReason;
        public readonly bool CancelCommittedAmmo;

        public CombatActionFrameResult(
            bool shouldSprint,
            bool shouldAim,
            bool executeFire,
            bool executeReload,
            bool executeQuickMelee,
            bool executeSwapSlot,
            int swapTargetSlot,
            WeaponCancelReason cancelReason,
            bool cancelCommittedAmmo)
        {
            ShouldSprint = shouldSprint;
            ShouldAim = shouldAim;
            ExecuteFire = executeFire;
            ExecuteReload = executeReload;
            ExecuteQuickMelee = executeQuickMelee;
            ExecuteSwapSlot = executeSwapSlot;
            SwapTargetSlot = swapTargetSlot;
            CancelReason = cancelReason;
            CancelCommittedAmmo = cancelCommittedAmmo;
        }
    }

    /// <summary>
    /// Coordinates S032B input buffering, sprint-to-fire transitions, ADS-from-sprint blending,
    /// and instant reload cancellation outside CoopPlayerController (ADR-008).
    /// Zero steady-state GC allocation; New Input System only.
    /// </summary>
    public sealed class CoopCombatActionStateCoordinator : MonoBehaviour
    {
        [SerializeField] private bool _allowFireReloadCancel = true;
        [SerializeField] private bool _toggleAdsMode = false;
        [SerializeField] private float _cancelRecenterDurationSeconds = 0.085f;
        [SerializeField] private float _chamberSettleFloorSeconds = WeaponResponsivenessProfile.DefaultChamberSettleSeconds;
        [SerializeField] private AudioSource _foleyAudioSource;
        [SerializeField] private AudioClip _reloadCancelFoleyClip;

        private readonly CombatInputBufferDomain _inputBuffer = new CombatInputBufferDomain();

        private float _sprintOutRemainingSeconds;
        private float _sprintOutTotalSeconds;
        private bool _wasSprintingLastFrame;
        private bool _adsToggleActive;
        private bool _isAdsFromSprintTransition;
        private float _activeAdsFromSprintDuration;
        private float _simTime;
        private WeaponCancelReason _lastCancelReason;
        private bool _lastCancelCommittedAmmo;

        public CombatInputBufferDomain InputBuffer => _inputBuffer;
        public bool IsInSprintOut => _sprintOutRemainingSeconds > 0f;
        public float SprintOutRemainingSeconds => _sprintOutRemainingSeconds;
        public float SprintOutProgress01
        {
            get
            {
                if (_wasSprintingLastFrame)
                    return 0f;
                if (_sprintOutRemainingSeconds <= 0f || _sprintOutTotalSeconds <= 0f)
                    return 1f;
                return Mathf.Clamp01(1f - (_sprintOutRemainingSeconds / _sprintOutTotalSeconds));
            }
        }

        public bool IsAdsFromSprintTransition => _isAdsFromSprintTransition;
        public float EffectiveAdsDurationOverride => _isAdsFromSprintTransition ? _activeAdsFromSprintDuration : 0f;
        public WeaponCancelReason LastCancelReason => _lastCancelReason;
        public bool LastCancelCommittedAmmo => _lastCancelCommittedAmmo;
        public float SimulationTime => _simTime;

        public bool AllowFireReloadCancel
        {
            get => _allowFireReloadCancel;
            set => _allowFireReloadCancel = value;
        }

        public bool ToggleAdsMode
        {
            get => _toggleAdsMode;
            set
            {
                _toggleAdsMode = value;
                if (!value)
                    _adsToggleActive = false;
            }
        }

        private void OnDisable()
        {
            ResetForInterruption();
        }

        private void OnDestroy()
        {
            ResetForInterruption();
        }

        public void ResetForInterruption()
        {
            _inputBuffer.ClearAll();
            _sprintOutRemainingSeconds = 0f;
            _sprintOutTotalSeconds = 0f;
            _wasSprintingLastFrame = false;
            _adsToggleActive = false;
            _isAdsFromSprintTransition = false;
            _activeAdsFromSprintDuration = 0f;
            _lastCancelReason = WeaponCancelReason.None;
            _lastCancelCommittedAmmo = false;
        }

        public void ForceExitSprint(in WeaponResponsivenessSpec spec, bool startAdsFromSprint = false)
        {
            if (_wasSprintingLastFrame)
            {
                _sprintOutTotalSeconds = spec.SprintToFireSeconds;
                _sprintOutRemainingSeconds = spec.SprintToFireSeconds;
                _wasSprintingLastFrame = false;
            }

            if (startAdsFromSprint)
            {
                _isAdsFromSprintTransition = true;
                _activeAdsFromSprintDuration = spec.AdsFromSprintSeconds;
            }
        }

        public static CombatActionFrameInput SampleDeviceInput(
            float deltaTime,
            bool cursorLocked,
            bool isBlocked,
            bool isQuickMeleeSwinging,
            bool canSwapWeapon,
            bool canSprintStamina,
            bool externalQuickMeleeInputActive,
            bool isAutoWeapon,
            float currentFireCooldown,
            bool allowOmnidirectionalSprint = false)
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad gp = Gamepad.current;

            float moveX = kb != null ? ((kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f)) : 0f;
            float moveZ = kb != null ? ((kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f)) : 0f;
            bool wantsSprintMove = allowOmnidirectionalSprint
                ? ((moveX * moveX + moveZ * moveZ) > 0.04f)
                : (moveZ > 0.2f);
            bool sprintHeld = kb != null && kb.leftShiftKey.isPressed;
            bool firePressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool fireHeld = mouse != null && mouse.leftButton.isPressed;
            bool adsPressed = mouse != null && mouse.rightButton.wasPressedThisFrame;
            bool adsHeld = mouse != null && mouse.rightButton.isPressed;
            bool reloadPressed = kb != null && kb.rKey.wasPressedThisFrame;
            bool quickMeleePressed = !externalQuickMeleeInputActive
                && ((kb != null && kb.cKey.wasPressedThisFrame)
                    || (gp != null && gp.rightStickButton.wasPressedThisFrame));
            bool swap0 = kb != null && kb.digit1Key.wasPressedThisFrame;
            bool swap1 = kb != null && kb.digit2Key.wasPressedThisFrame;
            bool cycle = (kb != null && kb.qKey.wasPressedThisFrame)
                || (mouse != null && Math.Abs(mouse.scroll.ReadValue().y) > 0.1f);

            return new CombatActionFrameInput(
                deltaTime,
                cursorLocked,
                isBlocked,
                isQuickMeleeSwinging,
                canSwapWeapon,
                canSprintStamina,
                wantsSprintMove,
                sprintHeld,
                firePressed,
                fireHeld,
                adsPressed,
                adsHeld,
                reloadPressed,
                quickMeleePressed,
                swap0,
                swap1,
                cycle,
                isAutoWeapon,
                currentFireCooldown);
        }

        public CombatActionFrameResult TickCombatStep(
            in CombatActionFrameInput input,
            CoopWeaponLoadout loadout,
            CoopFirstPersonWeaponGrip weaponGrip,
            ICoopWeaponDriver weaponDriver = null,
            bool isRolling = false,
            bool isSwapping = false)
        {
            float dt = input.DeltaTime > 0f ? input.DeltaTime : 0f;
            _simTime += dt;

            if (input.IsBlocked || !input.CursorLocked)
            {
                ResetForInterruption();
                return default;
            }

            if (isRolling)
            {
                _inputBuffer.ClearAll();
                _adsToggleActive = false;
                _isAdsFromSprintTransition = false;
                _wasSprintingLastFrame = false;
                return default;
            }

            WeaponSlotState activeSlot = loadout != null ? loadout.ActiveSlot : null;
            string weaponId = activeSlot != null && activeSlot.Spec != null ? activeSlot.Spec.Id.Value : string.Empty;
            WeaponResponsivenessSpec spec = WeaponResponsivenessProfile.GetSpecForWeapon(weaponId);

            bool isReloading = activeSlot != null
                ? activeSlot.IsReloading
                : (weaponDriver != null && weaponDriver.IsReloading);
            float reloadProgress01 = activeSlot != null ? activeSlot.ReloadProgress01 : 0f;
            int ammoInMag = activeSlot != null ? activeSlot.AmmoInMag : 1;
            bool isShellByShell = activeSlot != null && activeSlot.IsShellByShell;

            if (_toggleAdsMode)
            {
                if (input.AdsPressedThisFrame)
                    _adsToggleActive = !_adsToggleActive;
            }
            else
            {
                _adsToggleActive = false;
            }

            bool wantsAdsInput = _toggleAdsMode ? _adsToggleActive : input.AdsHeld;

            if (input.QuickMeleePressedThisFrame)
                _inputBuffer.PushAction(BufferedCombatAction.QuickMelee, _simTime, spec.MeleeBufferWindowSeconds);

            bool swapRequested = input.SwapSlot0Pressed || input.SwapSlot1Pressed || input.CycleSlotPressed;
            if (swapRequested)
            {
                int swapTarget = input.SwapSlot0Pressed ? 0 : (input.SwapSlot1Pressed ? 1 : -1);
                _inputBuffer.PushAction(BufferedCombatAction.WeaponSwap, _simTime, spec.FireBufferWindowSeconds, swapTarget);
            }

            if (input.FirePressedThisFrame)
            {
                float fireBufferWindow = (_wasSprintingLastFrame || _sprintOutRemainingSeconds > 0f)
                    ? (spec.FireBufferWindowSeconds + spec.SprintToFireSeconds)
                    : spec.FireBufferWindowSeconds;
                _inputBuffer.PushAction(BufferedCombatAction.Fire, _simTime, fireBufferWindow);
            }

            if (input.AdsPressedThisFrame)
                _inputBuffer.PushAction(BufferedCombatAction.AimDownSights, _simTime, spec.FireBufferWindowSeconds);

            if (input.ReloadPressedThisFrame)
                _inputBuffer.PushAction(BufferedCombatAction.Reload, _simTime, spec.FireBufferWindowSeconds);

            bool hasBufferedFire = _inputBuffer.HasBuffered(BufferedCombatAction.Fire, _simTime);
            bool hasBufferedSwap = input.CanSwapWeapon && _inputBuffer.HasBuffered(BufferedCombatAction.WeaponSwap, _simTime);
            bool hasBufferedMelee = _inputBuffer.HasBuffered(BufferedCombatAction.QuickMelee, _simTime);
            bool rawWantsSprint = input.SprintHeld && input.SprintWantsMoveForward && input.CanSprintStamina && !input.IsQuickMeleeSwinging;
            bool hasSprintBlockingAction = input.FirePressedThisFrame
                || input.FireHeld
                || hasBufferedFire
                || wantsAdsInput
                || input.QuickMeleePressedThisFrame
                || hasBufferedMelee
                || swapRequested
                || hasBufferedSwap;

            bool shouldSprint = rawWantsSprint && !hasSprintBlockingAction;

            if (_wasSprintingLastFrame && !shouldSprint)
            {
                _sprintOutTotalSeconds = spec.SprintToFireSeconds;
                _sprintOutRemainingSeconds = spec.SprintToFireSeconds;
                if (wantsAdsInput)
                {
                    _isAdsFromSprintTransition = true;
                    _activeAdsFromSprintDuration = spec.AdsFromSprintSeconds;
                }
            }
            else if (shouldSprint)
            {
                _sprintOutRemainingSeconds = 0f;
                _sprintOutTotalSeconds = spec.SprintToFireSeconds;
                _isAdsFromSprintTransition = false;
            }
            else if (_sprintOutRemainingSeconds > 0f)
            {
                _sprintOutRemainingSeconds = Mathf.Max(0f, _sprintOutRemainingSeconds - dt);
            }

            if (!wantsAdsInput || (weaponGrip != null && weaponGrip.AdsAmount >= 0.999f))
                _isAdsFromSprintTransition = false;

            _wasSprintingLastFrame = shouldSprint;

            WeaponCancelReason cancelReason = WeaponCancelReason.None;
            bool cancelCommittedAmmo = false;

            if (isReloading)
            {
                bool cancelMelee = hasBufferedMelee;
                bool cancelSwap = hasBufferedSwap;
                bool cancelFire = _allowFireReloadCancel && (hasBufferedFire || (input.IsAutoWeapon && input.FireHeld));
                bool cancelAds = wantsAdsInput && (input.AdsPressedThisFrame || _inputBuffer.HasBuffered(BufferedCombatAction.AimDownSights, _simTime));
                bool cancelSprint = shouldSprint;

                (bool shouldCancel, bool _, WeaponCancelReason evaluatedReason) =
                    CombatInputBufferDomain.EvaluateReloadCancel(
                        isReloading,
                        reloadProgress01,
                        ammoInMag,
                        isShellByShell,
                        in spec,
                        cancelMelee,
                        cancelSwap,
                        cancelFire,
                        cancelAds,
                        cancelSprint);

                if (shouldCancel)
                {
                    if (activeSlot != null && activeSlot.IsReloading)
                    {
                        loadout.CancelReload(
                            spec.ReloadCancelThreshold01,
                            _simTime,
                            _chamberSettleFloorSeconds,
                            out cancelCommittedAmmo);
                    }

                    if (weaponDriver != null)
                        weaponDriver.InterruptReloadForAction();

                    isReloading = false;
                    cancelReason = evaluatedReason;
                    _lastCancelReason = evaluatedReason;
                    _lastCancelCommittedAmmo = cancelCommittedAmmo;

                    weaponGrip?.TriggerCancelRecenterTween(evaluatedReason, _cancelRecenterDurationSeconds);

                    if (!cancelCommittedAmmo && _foleyAudioSource != null && _reloadCancelFoleyClip != null)
                        _foleyAudioSource.PlayOneShot(_reloadCancelFoleyClip, 0.45f);
                }
            }

            // Priority consumption: QuickMelee > WeaponSwap > Fire > AimDownSights > Reload
            if (!input.IsQuickMeleeSwinging && _inputBuffer.TryConsume(BufferedCombatAction.QuickMelee, _simTime, out _))
            {
                _adsToggleActive = false;
                _isAdsFromSprintTransition = false;
                return new CombatActionFrameResult(
                    shouldSprint: false,
                    shouldAim: false,
                    executeFire: false,
                    executeReload: false,
                    executeQuickMelee: true,
                    executeSwapSlot: false,
                    swapTargetSlot: 0,
                    cancelReason: cancelReason,
                    cancelCommittedAmmo: cancelCommittedAmmo);
            }

            if (!input.IsQuickMeleeSwinging && input.CanSwapWeapon
                && _inputBuffer.TryConsume(BufferedCombatAction.WeaponSwap, _simTime, out int swapTargetSlot))
            {
                _inputBuffer.Clear(BufferedCombatAction.Reload);
                _adsToggleActive = false;
                _isAdsFromSprintTransition = false;
                return new CombatActionFrameResult(
                    shouldSprint: false,
                    shouldAim: false,
                    executeFire: false,
                    executeReload: false,
                    executeQuickMelee: false,
                    executeSwapSlot: true,
                    swapTargetSlot: swapTargetSlot,
                    cancelReason: cancelReason,
                    cancelCommittedAmmo: cancelCommittedAmmo);
            }

            bool executeFire = false;
            bool fireEligible = !input.IsQuickMeleeSwinging
                && !isSwapping
                && !isReloading
                && _sprintOutRemainingSeconds <= 0f
                && !shouldSprint
                && input.CurrentFireCooldown <= 0f
                && (loadout == null || loadout.CanFireActiveAt(_simTime));

            if (fireEligible)
            {
                if (_inputBuffer.TryConsume(BufferedCombatAction.Fire, _simTime, out _))
                    executeFire = true;
                else if (input.IsAutoWeapon && input.FireHeld)
                    executeFire = true;
            }

            bool canAim = !input.IsQuickMeleeSwinging && !isSwapping && !isReloading && !shouldSprint;
            bool shouldAim = false;
            if (canAim && (wantsAdsInput || _inputBuffer.HasBuffered(BufferedCombatAction.AimDownSights, _simTime)))
            {
                _inputBuffer.TryConsume(BufferedCombatAction.AimDownSights, _simTime, out _);
                shouldAim = wantsAdsInput;
            }

            bool executeReload = false;
            if (!executeFire
                && !input.IsQuickMeleeSwinging
                && !isReloading
                && (loadout == null || loadout.CanReloadActive())
                && _inputBuffer.TryConsume(BufferedCombatAction.Reload, _simTime, out _))
            {
                executeReload = true;
                shouldAim = false;
                shouldSprint = false;
                _adsToggleActive = false;
                _isAdsFromSprintTransition = false;
            }

            return new CombatActionFrameResult(
                shouldSprint,
                shouldAim,
                executeFire,
                executeReload,
                executeQuickMelee: false,
                executeSwapSlot: false,
                swapTargetSlot: 0,
                cancelReason: cancelReason,
                cancelCommittedAmmo: cancelCommittedAmmo);
        }
    }
}
