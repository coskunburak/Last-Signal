using System;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// New-Input-System FPS controller for Co-op CoD Zombies arena combat:
    /// WASD + Shift sprint + Space jump, LMB fire (hitscan + shotgun pellets),
    /// RMB ADS, R reload, V quick melee, 1/2/Scroll weapon swap, T flashlight, F/H interact.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class CoopPlayerController : MonoBehaviour
    {
        [Header("Camera & Viewmodel")]
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private Light _flashlight;
        [SerializeField] private Transform _weaponHolder;
        [SerializeField] private CoopFirstPersonWeaponGrip _weaponGrip;
        [SerializeField] private CoopViewModelCameraRig _viewModelCameraRig;
        [SerializeField] private CoopCrowbarSwingPresenter _crowbarPresenter;
        [SerializeField] private CoopHitmarkerPresenter _hitmarkerPresenter;
        [SerializeField] private float _baseFovDegrees = 90f;

        [Header("Movement & Combat Tuning")]
        [SerializeField] private float _walkSpeed = 5.4f;
        [SerializeField] private float _sprintMultiplier = 1.45f;
        [SerializeField] private float _gravity = -22f;
        [SerializeField] private float _jumpHeight = 1.25f;
        [SerializeField] private float _mouseSensitivity = 0.14f;
        [SerializeField] private float _adsSensitivityMultiplier = 0.60f;
        [SerializeField] private float _weaponSwapCooldownSeconds = 0.25f;

        public CoopWeaponLoadout Loadout { get; private set; }
        public float MaxHealth { get; private set; } = 100f;
        public float CurrentHealth { get; private set; } = 100f;
        public float MaxArmor { get; private set; } = 100f;
        public float CurrentArmor { get; private set; }
        public bool IsBleeding { get; private set; }
        public bool IsFlashlightOn => _flashlight != null && _flashlight.enabled;
        public Vector3 FlashlightOrigin => _flashlight != null
            ? _flashlight.transform.position
            : (_playerCamera != null ? _playerCamera.transform.position : transform.position + Vector3.up * 1.5f);
        public Vector3 FlashlightForward => _flashlight != null
            ? _flashlight.transform.forward
            : (_playerCamera != null ? _playerCamera.transform.forward : transform.forward);
        public bool IsReloading => Loadout?.ActiveSlot != null ? Loadout.ActiveSlot.IsReloading : _fallbackIsReloading;
        public float ReloadProgress01 => Loadout?.ActiveSlot != null && Loadout.ActiveSlot.IsReloading ? Loadout.ActiveSlot.ReloadProgress01 : 0f;
        public bool IsAiming { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsQuickMeleeSwinging => _quickMeleeState.IsSwingVisualActive || (_crowbarPresenter != null && _crowbarPresenter.IsSwinging);
        public bool CanSwapWeapon => _swapCooldownRemaining <= 0f && !IsQuickMeleeSwinging;
        public string ActivePrompt { get; private set; } = string.Empty;
        public string SecondaryPrompt { get; private set; } = string.Empty;
        public string TertiaryPrompt { get; private set; } = string.Empty;
        public float HitmarkerTimer { get; private set; }
        public bool LastHitWasHeadshot { get; private set; }
        public HitFeedbackTier LastHitTier { get; private set; }
        public float SelfReviveProgress01 { get; private set; }
        public bool CursorLocked { get; private set; }
        public CoopFirstPersonWeaponGrip WeaponGrip => _weaponGrip;
        public CoopViewModelCameraRig ViewModelCameraRig => _viewModelCameraRig;
        public Camera ViewCamera => _playerCamera;
        public int NoiseDecoyCharges => _match?.GetLocalLedger().NoiseDecoyCharges ?? 0;
        public CoopCrowbarSwingPresenter CrowbarPresenter => _crowbarPresenter;
        public CoopHitmarkerPresenter HitmarkerPresenter => _hitmarkerPresenter;
        public CoopStaminaDomain Stamina => _stamina;
        public CoopQuickMeleeState QuickMeleeState => _quickMeleeState;
        public MeleeStrikeResult LastMeleeResult { get; private set; }
        public float MeleeCooldownRemaining => _quickMeleeState.CooldownRemaining;
        public float CameraPunchPitch => _cameraPunchPitch;
        public float CameraPunchRoll => _cameraPunchRoll;
        public GameObject CurrentViewModel => _currentViewModel;
        public CoopWeaponViewModelRig ActiveViewModelRig => _activeViewModelRig;
        public Transform ActiveMuzzleSocket => _activeViewModelRig != null ? _activeViewModelRig.MuzzleSocket : null;
        public Transform ActiveEjectionPort => _activeViewModelRig != null ? _activeViewModelRig.EjectionPort : null;
        public float BaseFovDegrees => _baseFovDegrees;
        public float CurrentAdsAmount => _weaponGrip != null ? _weaponGrip.AdsAmount : (IsAiming ? 1f : 0f);
        public float HorizontalSpeedMps => Mathf.Sqrt(
            _lastHorizontalVelocity.x * _lastHorizontalVelocity.x +
            _lastHorizontalVelocity.z * _lastHorizontalVelocity.z);
        public bool IsGrounded => _cc == null || _cc.isGrounded;
        private float ActiveAdsZoomMultiplier => _activeViewModelRig != null ? _activeViewModelRig.AdsZoomMultiplier : 0.78f;

        private readonly CoopStaminaDomain _stamina = new CoopStaminaDomain();
        private readonly CoopQuickMeleeState _quickMeleeState = new CoopQuickMeleeState();
        private readonly Collider[] _fallbackMeleeColliders = new Collider[32];
        private readonly RaycastHit[] _fallbackMeleeBlockers = new RaycastHit[16];
        private readonly CoopZombieAgent[] _fallbackShoveTargets = new CoopZombieAgent[8];
        private readonly int[] _fallbackSeenIds = new int[16];
        private readonly ICoopShotFeedbackSink[] _shotFeedbackSinks = new ICoopShotFeedbackSink[4];

        private CoopZombieMatchController _match;
        private BalanceCatalog _catalog;
        private CharacterController _cc;
        private ICoopWeaponDriver _weaponDriver;
        private ICoopWeaponDriverBinder _weaponDriverBinder;
        private ICoopQuickMeleeDriver _quickMeleeDriver;
        private ICoopCombatFeedbackSink _feedbackSink;
        private GameObject _currentViewModel;
        private CoopWeaponViewModelRig _activeViewModelRig;
        private Material _viewModelMat;

        private float _pitchDeg;
        private float _verticalVelocity;
        private float _fireCooldown;
        private float _swapCooldownRemaining;
        private float _decoyThrowCooldown;
        private float _recoilOffset;
        private float _cameraPunchPitch;
        private float _cameraPunchRoll;
        private float _cameraPunchFovKick;
        private Vector3 _lastFallbackImpactPoint;
        private int _shotTickCounter;
        private uint _shotSequence;
        private bool _selfReviveUsedThisCycle;
        private bool _fallbackIsReloading;
        private bool _externalQuickMeleeInputActive;
        private bool _tertiaryConsumedThisFrame;
        private Vector3 _lastHorizontalVelocity;
        private Vector2 _lastLookDelta;
        private Vector3 _externalKnockbackVelocity;
        private float _bleedDamageAccumulator;
        private CoopPriorityAudioDirector _priorityAudioDirector;
        private CoopWeaponAudioPresenter _weaponAudioPresenter;

        private readonly Vector3 _hipWeaponPos = new Vector3(0.20f, -0.18f, 0.42f);
        private readonly Vector3 _adsWeaponPos = new Vector3(0.02f, -0.17f, 0.36f);

        private void Awake()
        {
            _cc = GetComponent<CharacterController>();
            _weaponDriver = GetComponent<ICoopWeaponDriver>();
            _weaponDriverBinder = _weaponDriver as ICoopWeaponDriverBinder ?? GetComponent<ICoopWeaponDriverBinder>();
            _quickMeleeDriver = _weaponDriver as ICoopQuickMeleeDriver ?? GetComponent<ICoopQuickMeleeDriver>();
            _feedbackSink = GetComponent<ICoopCombatFeedbackSink>();
            if (_weaponGrip == null) _weaponGrip = GetComponent<CoopFirstPersonWeaponGrip>();
            if (_viewModelCameraRig == null) _viewModelCameraRig = GetComponent<CoopViewModelCameraRig>();
            if (_crowbarPresenter == null) _crowbarPresenter = GetComponent<CoopCrowbarSwingPresenter>();
            if (_hitmarkerPresenter == null)
                _hitmarkerPresenter = GetComponent<CoopHitmarkerPresenter>() ?? GetComponentInChildren<CoopHitmarkerPresenter>();
            CacheAudioComponents();

            DiscoverShotFeedbackSinks();
        }

        public void SetWeaponDriver(ICoopWeaponDriver driver)
        {
            _weaponDriver = driver;
            _weaponDriverBinder = driver as ICoopWeaponDriverBinder;
            _quickMeleeDriver = driver as ICoopQuickMeleeDriver;
            SyncShotFeedbackSinksToDriver();
        }

        public void RegisterShotFeedbackSink(ICoopShotFeedbackSink sink)
        {
            if (sink == null)
                return;

            bool alreadyAdded = false;
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                if (ReferenceEquals(_shotFeedbackSinks[i], sink))
                {
                    alreadyAdded = true;
                    break;
                }
            }

            if (!alreadyAdded)
            {
                for (int i = 0; i < _shotFeedbackSinks.Length; i++)
                {
                    if (_shotFeedbackSinks[i] == null)
                    {
                        _shotFeedbackSinks[i] = sink;
                        break;
                    }
                }
            }

            if (_weaponDriver is ICoopShotFeedbackRegistrar registrar)
                registrar.RegisterShotFeedbackSink(sink);
        }

        public void UnregisterShotFeedbackSink(ICoopShotFeedbackSink sink)
        {
            if (sink == null)
                return;

            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                if (ReferenceEquals(_shotFeedbackSinks[i], sink))
                    _shotFeedbackSinks[i] = null;
            }

            if (_weaponDriver is ICoopShotFeedbackRegistrar registrar)
                registrar.UnregisterShotFeedbackSink(sink);
        }

        private void DiscoverShotFeedbackSinks()
        {
            ICoopShotFeedbackSink[] localSinks = GetComponents<ICoopShotFeedbackSink>();
            for (int i = 0; i < localSinks.Length; i++)
                RegisterShotFeedbackSink(localSinks[i]);
        }

        private void CacheAudioComponents()
        {
            if (_priorityAudioDirector == null)
                _priorityAudioDirector = GetComponent<CoopPriorityAudioDirector>() ?? GetComponentInChildren<CoopPriorityAudioDirector>();
            if (_weaponAudioPresenter == null)
                _weaponAudioPresenter = GetComponent<CoopWeaponAudioPresenter>() ?? GetComponentInChildren<CoopWeaponAudioPresenter>();
        }

        private CoopPriorityAudioDirector ResolvePriorityAudioDirector()
        {
            if (_priorityAudioDirector == null)
            {
                _priorityAudioDirector = GetComponent<CoopPriorityAudioDirector>()
                    ?? GetComponentInChildren<CoopPriorityAudioDirector>()
                    ?? FindAnyObjectByType<CoopPriorityAudioDirector>();
            }
            return _priorityAudioDirector;
        }

        private void SyncShotFeedbackSinksToDriver()
        {
            if (!(_weaponDriver is ICoopShotFeedbackRegistrar registrar))
                return;

            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    registrar.RegisterShotFeedbackSink(sink);
            }
        }

        public void SetFeedbackSink(ICoopCombatFeedbackSink sink) => _feedbackSink = sink;
        public void SetExternalQuickMeleeInputActive(bool active) => _externalQuickMeleeInputActive = active;

        public void ConfigureReferences(Camera cam, Light flashlight, Transform weaponHolder)
        {
            _playerCamera = cam;
            _flashlight = flashlight;
            _weaponHolder = weaponHolder;
        }

        public void ConfigureViewModelRig(CoopFirstPersonWeaponGrip weaponGrip, CoopViewModelCameraRig cameraRig)
        {
            _weaponGrip = weaponGrip;
            _viewModelCameraRig = cameraRig;
        }

        public void ConfigureHitmarkerPresenter(CoopHitmarkerPresenter presenter)
        {
            _hitmarkerPresenter = presenter;
        }

        public void SetBaseFovDegrees(float fovDegrees)
        {
            _baseFovDegrees = Mathf.Clamp(fovDegrees, 75f, 105f);
            _viewModelCameraRig?.SyncFov(
                _baseFovDegrees + _cameraPunchFovKick,
                CurrentAdsAmount,
                ActiveAdsZoomMultiplier);
        }

        public float GetEffectiveMouseSensitivity()
        {
            float adsScale = Mathf.Clamp(_adsSensitivityMultiplier, 0.25f, 1.0f);
            return _mouseSensitivity * Mathf.Lerp(1f, adsScale, CurrentAdsAmount);
        }

        public void Initialize(CoopZombieMatchController match, BalanceCatalog catalog)
        {
            _match = match;
            _catalog = catalog ?? BalanceCatalog.CreateDefaultV2();
            if (_cc == null) _cc = GetComponent<CharacterController>();
            if (_weaponDriver == null) _weaponDriver = GetComponent<ICoopWeaponDriver>();
            if (_weaponDriverBinder == null) _weaponDriverBinder = _weaponDriver as ICoopWeaponDriverBinder ?? GetComponent<ICoopWeaponDriverBinder>();
            if (_quickMeleeDriver == null) _quickMeleeDriver = _weaponDriver as ICoopQuickMeleeDriver ?? GetComponent<ICoopQuickMeleeDriver>();
            if (_feedbackSink == null) _feedbackSink = GetComponent<ICoopCombatFeedbackSink>();
            if (_hitmarkerPresenter == null)
                _hitmarkerPresenter = GetComponent<CoopHitmarkerPresenter>() ?? FindAnyObjectByType<CoopHitmarkerPresenter>() ?? gameObject.AddComponent<CoopHitmarkerPresenter>();
            CacheAudioComponents();
            DiscoverShotFeedbackSinks();
            SyncShotFeedbackSinksToDriver();
            Loadout = new CoopWeaponLoadout(_catalog);
            _stamina.Reset();
            _quickMeleeState.Reset();
            LastMeleeResult = default;
            _decoyThrowCooldown = 0f;
            _tertiaryConsumedThisFrame = false;
            _cameraPunchPitch = 0f;
            _cameraPunchRoll = 0f;
            _cameraPunchFovKick = 0f;
            _lastFallbackImpactPoint = Vector3.zero;

            if (_weaponDriverBinder != null)
                _weaponDriverBinder.BindLoadout(Loadout, _catalog, _match?.GetLocalLedger(), this);

            if (_weaponDriver != null && Loadout.ActiveSlot != null)
            {
                _weaponDriver.EquipWeapon(
                    Loadout.ActiveSlot.Spec.Id,
                    Loadout.ActiveSlot.OverclockTier,
                    Loadout.ActiveSlot.AmmoMod,
                    (byte)Loadout.ActiveSlot.SavedReloadStage);
            }

            if (_playerCamera == null)
                _playerCamera = GetComponentInChildren<Camera>();

            if (_weaponGrip == null)
                _weaponGrip = GetComponent<CoopFirstPersonWeaponGrip>() ?? gameObject.AddComponent<CoopFirstPersonWeaponGrip>();

            if (_playerCamera != null)
            {
                if (_viewModelCameraRig == null)
                    _viewModelCameraRig = GetComponent<CoopViewModelCameraRig>() ?? gameObject.AddComponent<CoopViewModelCameraRig>();
                _viewModelCameraRig.Configure(_playerCamera, _baseFovDegrees);
            }

            if (_weaponHolder == null && _playerCamera != null)
            {
                var holder = new GameObject("WeaponHolder");
                holder.transform.SetParent(_playerCamera.transform, false);
                holder.transform.localPosition = _hipWeaponPos;
                _weaponHolder = holder.transform;
            }

            CurrentHealth = MaxHealth;
            CurrentArmor = 0f;
            IsBleeding = false;
            _bleedDamageAccumulator = 0f;
            _externalKnockbackVelocity = Vector3.zero;
            RefreshEquippedViewModel();
            if (_crowbarPresenter == null)
                _crowbarPresenter = GetComponent<CoopCrowbarSwingPresenter>() ?? gameObject.AddComponent<CoopCrowbarSwingPresenter>();
            _crowbarPresenter.Initialize(_weaponHolder, _match?.ThemeCatalog);
            SetCursorLock(true);
        }

        private void Update()
        {
            if (_match == null || Loadout == null)
                return;

            if (_match.Phase == MatchPhase.SquadWipe || _match.Phase == MatchPhase.VictoryExfil)
            {
                if (CursorLocked) SetCursorLock(false);
                IsAiming = false;
                IsSprinting = false;
                _weaponDriverBinder?.SetAiming(false);
                _crowbarPresenter?.CancelSwing(_currentViewModel);
                return;
            }

            HandleCursorLockToggle();

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            bool downed = ledger != null && ledger.IsDowned;
            if (downed)
            {
                _crowbarPresenter?.CancelSwing(_currentViewModel);
                _quickMeleeState.CancelVisual();
            }

            StepQuickMelee(Time.deltaTime);

            float punchDecay = Mathf.Min(1f, Time.deltaTime * 16f);
            _cameraPunchPitch = Mathf.Lerp(_cameraPunchPitch, 0f, punchDecay);
            _cameraPunchRoll = Mathf.Lerp(_cameraPunchRoll, 0f, punchDecay);
            _cameraPunchFovKick = Mathf.Lerp(_cameraPunchFovKick, 0f, punchDecay);

            UpdateAimingState(downed);
            HandleLookAndMovement();
            TickHitmarkerPresenter(ledger, downed);

            if (downed)
            {
                HandleDownedSelfRevive();
                return;
            }

            if (HitmarkerTimer > 0f) HitmarkerTimer -= Time.deltaTime;
            if (_fireCooldown > 0f) _fireCooldown -= Time.deltaTime;
            if (_swapCooldownRemaining > 0f) _swapCooldownRemaining = Mathf.Max(0f, _swapCooldownRemaining - Time.deltaTime);
            if (_decoyThrowCooldown > 0f) _decoyThrowCooldown = Mathf.Max(0f, _decoyThrowCooldown - Time.deltaTime);

            UpdateWeaponReload(ledger);
            UpdateInteractionProbe();
            UpdateWeaponActions(ledger);
            UpdateViewModelPose();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                return;

            IsAiming = false;
            IsSprinting = false;
            SelfReviveProgress01 = 0f;
            _externalKnockbackVelocity = Vector3.zero;
            _decoyThrowCooldown = 0f;
            _lastLookDelta = Vector2.zero;
            _lastHorizontalVelocity = Vector3.zero;
            _cameraPunchPitch = 0f;
            _cameraPunchRoll = 0f;
            _cameraPunchFovKick = 0f;
            _weaponDriverBinder?.SetAiming(false);
            _weaponGrip?.ResetProceduralState();
            _crowbarPresenter?.CancelSwing(_currentViewModel);
            _quickMeleeState.CancelVisual();
        }

        private void UpdateAimingState(bool downed)
        {
            Mouse mouse = Mouse.current;
            bool wantsAim = !downed && CursorLocked && !IsReloading && !IsQuickMeleeSwinging && mouse != null && mouse.rightButton.isPressed;
            IsAiming = wantsAim;
            _weaponDriverBinder?.SetAiming(wantsAim);
        }

        private void HandleCursorLockToggle()
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                SetCursorLock(false);
            else if (!CursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                SetCursorLock(true);
        }

        private void SetCursorLock(bool locked)
        {
            CursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleLookAndMovement()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || _cc == null)
            {
                _lastLookDelta = Vector2.zero;
                _lastHorizontalVelocity = Vector3.zero;
                if (_playerCamera != null)
                    _playerCamera.transform.localRotation = Quaternion.Euler(_pitchDeg + _cameraPunchPitch, 0f, _cameraPunchRoll);
                return;
            }

            if (CursorLocked && mouse != null)
            {
                Vector2 look = mouse.delta.ReadValue();
                _lastLookDelta = look;
                float effectiveSens = GetEffectiveMouseSensitivity();
                transform.Rotate(0f, look.x * effectiveSens, 0f, Space.Self);
                _pitchDeg = Mathf.Clamp(_pitchDeg - look.y * effectiveSens, -82f, 82f);
            }
            else
            {
                _lastLookDelta = Vector2.zero;
            }

            if (_playerCamera != null)
                _playerCamera.transform.localRotation = Quaternion.Euler(_pitchDeg + _cameraPunchPitch, 0f, _cameraPunchRoll);

            float moveX = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float moveZ = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            Vector3 wish = (transform.right * moveX + transform.forward * moveZ);
            if (wish.sqrMagnitude > 1f) wish.Normalize();

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            bool downed = ledger != null && ledger.IsDowned;
            bool hasOverdrive = !downed && ledger != null && ledger.HasPerk(PerkType.Overdrive);
            bool sprinting = !downed && _stamina.CanSprint && kb.leftShiftKey.isPressed && moveZ > 0.2f && !IsAiming;
            IsSprinting = sprinting;
            if (sprinting && IsReloading)
                InterruptActiveReload();

            float speed = downed ? 1.8f : _walkSpeed;
            if (sprinting) speed *= _sprintMultiplier;
            if (hasOverdrive) speed *= 1.18f;

            _lastHorizontalVelocity = wish * speed;

            if (_cc.isGrounded && _verticalVelocity < 0f)
                _verticalVelocity = -2.0f;
            if (!downed && _cc.isGrounded && kb.spaceKey.wasPressedThisFrame && _stamina.TrySpendForJump())
                _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);

            _stamina.Tick(Time.deltaTime, sprinting, hasOverdrive);

            _verticalVelocity += _gravity * Time.deltaTime;
            Vector3 velocity = _lastHorizontalVelocity + _externalKnockbackVelocity + Vector3.up * _verticalVelocity;
            _cc.Move(velocity * Time.deltaTime);
            if (_externalKnockbackVelocity.sqrMagnitude > 0.0001f)
                _externalKnockbackVelocity = Vector3.Lerp(_externalKnockbackVelocity, Vector3.zero, Mathf.Min(1f, Time.deltaTime * 8f));
        }

        private void UpdateWeaponReload(PlayerMatchLedger ledger)
        {
            if (_weaponDriver != null)
            {
                _fallbackIsReloading = _weaponDriver.IsReloading;
                return;
            }

            if (Loadout == null)
                return;

            bool hasQuickHands = ledger != null && ledger.HasPerk(PerkType.QuickHands);
            Loadout.TickReloadActive(Time.deltaTime, hasQuickHands, out _);
            _fallbackIsReloading = Loadout.ActiveSlot != null && Loadout.ActiveSlot.IsReloading;
        }

        private void UpdateWeaponActions(PlayerMatchLedger ledger)
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad gp = Gamepad.current;

            // Flashlight toggle [T] (suppressed on frames where [T] consumed an interactable's tertiary prompt)
            if (kb != null && !_tertiaryConsumedThisFrame && kb.tKey.wasPressedThisFrame && _flashlight != null)
                _flashlight.enabled = !_flashlight.enabled;

            // Noise Decoy Throw [4 / G outside Intermission & skip frame / Gamepad LB]
            bool gAllowed = kb != null
                && kb.gKey.wasPressedThisFrame
                && (_match == null || (_match.Phase != MatchPhase.Intermission && _match.LastIntermissionSkipFrame != Time.frameCount));
            bool throwDecoyPressed = (kb != null && kb.digit4Key.wasPressedThisFrame)
                || gAllowed
                || (gp != null && gp.leftShoulder.wasPressedThisFrame);

            bool downedOrDead = ledger != null && (ledger.IsDowned || ledger.IsDead);
            if (throwDecoyPressed && CursorLocked && !downedOrDead && _decoyThrowCooldown <= 0f)
            {
                if (NoiseDecoyCharges <= 0)
                {
                    _decoyThrowCooldown = 0.35f;
                    ResolvePriorityAudioDirector()?.PlayUiDeniedCue();
                }
                else if (TryThrowNoiseDecoy())
                {
                    _decoyThrowCooldown = 0.35f;
                }
            }

            // Quick Melee [V / Gamepad R3] fallback when CoopInputBridge/PlayerInputReader is not active
            bool quickMeleePressed = (kb != null && kb.vKey.wasPressedThisFrame)
                || (gp != null && gp.rightStickButton.wasPressedThisFrame);
            if (!_externalQuickMeleeInputActive && quickMeleePressed)
                RequestQuickMelee();

            if (IsQuickMeleeSwinging)
            {
                if (_playerCamera != null && _viewModelCameraRig == null)
                    _playerCamera.fieldOfView = Mathf.Lerp(_playerCamera.fieldOfView, 72f + _cameraPunchFovKick, Time.deltaTime * 14f);
                return;
            }

            // Weapon switching [1], [2], [Q], or mouse scroll (with swap cooldown)
            if (CanSwapWeapon)
            {
                if (kb != null && kb.digit1Key.wasPressedThisFrame) TrySwitchSlot(0);
                else if (kb != null && kb.digit2Key.wasPressedThisFrame) TrySwitchSlot(1);
                else if ((kb != null && kb.qKey.wasPressedThisFrame) || (mouse != null && Math.Abs(mouse.scroll.ReadValue().y) > 0.1f))
                {
                    if (Loadout.CycleSlot())
                        OnWeaponSlotChanged();
                }
            }

            // Reload [R]
            if (kb != null && kb.rKey.wasPressedThisFrame && !IsReloading && Loadout.CanReloadActive())
                BeginReload(ledger);

            // ADS [RMB] (state updated pre-movement; re-sync after reload triggers)
            if (IsReloading && IsAiming)
            {
                IsAiming = false;
                _weaponDriverBinder?.SetAiming(false);
            }
            if (_playerCamera != null && _viewModelCameraRig == null)
            {
                float targetFov = (IsAiming ? 54f : 72f) + _cameraPunchFovKick;
                _playerCamera.fieldOfView = Mathf.Lerp(_playerCamera.fieldOfView, targetFov, Time.deltaTime * 14f);
            }

            // Fire [LMB]
            if (mouse == null) return;
            WeaponSlotState slot = Loadout.ActiveSlot;
            if (slot == null) return;

            bool isAuto = slot.Spec.Id.Value == "wpn_compact_45" || slot.Spec.Id.Value == "wpn_ar556_carbine";
            bool trigger = isAuto ? mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame;
            bool canFireCancel = IsReloading && slot.IsShellByShell && slot.AmmoInMag > 0;

            if (CursorLocked && trigger && (!IsReloading || canFireCancel) && _fireCooldown <= 0f)
            {
                if (slot.AmmoInMag <= 0)
                {
                    if (Loadout.CanReloadActive())
                        BeginReload(ledger);
                    else
                    {
                        _fireCooldown = 0.22f;
                        DispatchWeaponDryFire(slot.Spec.Id);
                    }
                    return;
                }

                if (canFireCancel)
                    Loadout.TryFireCancelReloadActive();

                FireActiveWeapon(slot, ledger);
            }
        }

        private void FireActiveWeapon(WeaponSlotState slot, PlayerMatchLedger ledger)
        {
            Ray centerRay = _playerCamera != null
                ? new Ray(_playerCamera.transform.position, _playerCamera.transform.forward)
                : new Ray(transform.position + Vector3.up * 1.6f, transform.forward);

            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec ballistics = _catalog.GetBallistics(slot.Spec.Id);
            bool hasDeadEye = ledger != null && ledger.HasPerk(PerkType.DeadEye);
            float spreadDeg = ballistics.GetEffectiveSpreadDegrees(IsAiming, hasDeadEye);

            if (_weaponDriver != null)
            {
                _shotSequence++;
                if (_weaponDriver.TryFire(_shotSequence, centerRay.origin, centerRay.direction, out CoopWeaponShotResult shotResult))
                {
                    _match?.NotifyPlayerAuditoryEvent(transform.position, 48f, 1.0f, isReload: false);
                    float driverCadence = slot.Spec.Id.Value == "wpn_compact_45" ? 0.085f :
                                          slot.Spec.Id.Value == "wpn_ar556_carbine" ? 0.105f :
                                          slot.Spec.Id.Value == "wpn_m870_pump" ? 0.72f :
                                          slot.Spec.Id.Value == "wpn_357_revolver" ? 0.34f : 0.18f;
                    if (ledger != null && ledger.HasPerk(PerkType.Overdrive))
                        driverCadence *= 0.80f;

                    _fireCooldown = driverCadence;
                    _recoilOffset = 0.09f;
                    NotifyGripShotFired(slot.Spec.Id);
                    _hitmarkerPresenter?.NotifyShotFired(ballistics.RecoilPitchDegrees, spreadDeg, IsAiming);

                    if (!(_weaponDriver is ICoopShotFeedbackRegistrar))
                    {
                        Vector3 muzzleOrigin = ActiveMuzzleSocket != null ? ActiveMuzzleSocket.position : centerRay.origin;
                        Vector3 endPoint = shotResult.ShotRangeMeters > 0f
                            ? shotResult.ImpactPoint
                            : centerRay.origin + shotResult.Direction * ballistics.MaxRangeMeters;
                        DispatchWeaponFired(
                            slot.Spec.Id,
                            slot.OverclockTier,
                            muzzleOrigin,
                            shotResult.Direction,
                            endPoint,
                            ActiveEjectionPort,
                            shotResult.ShotId);
                    }

                    if (shotResult.HitTier != CoopHitFeedbackTier.None)
                    {
                        HitFeedbackTier domainTier = shotResult.HitTier.ToDomainTier();
                        LastHitTier = domainTier;
                        HitmarkerTimer = HitFeedbackTierResolver.GetDurationSeconds(domainTier);
                        LastHitWasHeadshot = shotResult.HitZone == HitZoneKind.Head
                            || shotResult.HitZone == HitZoneKind.BossNodule;
                        _hitmarkerPresenter?.NotifyHit(domainTier);

                        if (!(_weaponDriver is ICoopShotFeedbackRegistrar))
                        {
                            int spDelta = domainTier == HitFeedbackTier.KillOrDismember
                                ? (shotResult.HitZone == HitZoneKind.Head ? BalanceCatalog.HeadshotKillSpReward : BalanceCatalog.BodyKillSpReward)
                                : BalanceCatalog.MeleeHitSpReward;
                            DispatchWeaponHitConfirmed(
                                domainTier,
                                shotResult.HitZone,
                                shotResult.ImpactPoint,
                                shotResult.ImpactNormal,
                                shotResult.HitEnvironment,
                                spDelta,
                                slot.OverclockTier);
                        }
                    }
                    else if (shotResult.HitEnvironment && !(_weaponDriver is ICoopShotFeedbackRegistrar))
                    {
                        DispatchWeaponHitConfirmed(
                            HitFeedbackTier.None,
                            HitZoneKind.Torso,
                            shotResult.ImpactPoint,
                            shotResult.ImpactNormal,
                            isEnvironment: true,
                            spDelta: 0,
                            slot.OverclockTier);
                    }
                }
                else if (slot.AmmoInMag <= 0 && !(_weaponDriver is ICoopShotFeedbackRegistrar))
                {
                    DispatchWeaponDryFire(slot.Spec.Id);
                }
                return;
            }

            if (!Loadout.TryConsumeRound())
            {
                DispatchWeaponDryFire(slot.Spec.Id);
                return;
            }
            _match?.NotifyPlayerAuditoryEvent(transform.position, 48f, 1.0f, isReload: false);

            float cadence = slot.Spec.Id.Value == "wpn_compact_45" ? 0.085f :
                            slot.Spec.Id.Value == "wpn_ar556_carbine" ? 0.105f :
                            slot.Spec.Id.Value == "wpn_m870_pump" ? 0.72f :
                            slot.Spec.Id.Value == "wpn_357_revolver" ? 0.34f : 0.18f;

            if (ledger != null && ledger.HasPerk(PerkType.Overdrive))
                cadence *= 0.80f;

            _fireCooldown = cadence;
            _recoilOffset = 0.09f;
            _shotSequence++;
            NotifyGripShotFired(slot.Spec.Id);
            _hitmarkerPresenter?.NotifyShotFired(ballistics.RecoilPitchDegrees, spreadDeg, IsAiming);

            int pellets = slot.Spec.Id.Value == "wpn_m870_pump" ? 8 : 1;
            const int safeMask = ~(1 << 2) & ~(1 << 29);

            Vector3 fallbackMuzzle = ActiveMuzzleSocket != null ? ActiveMuzzleSocket.position : centerRay.origin;
            Vector3 fallbackEndPoint = centerRay.origin + centerRay.direction * ballistics.MaxRangeMeters;
            Vector3 fallbackEndNormal = -centerRay.direction;
            bool fallbackHitEnv = false;
            HitFeedbackTier bestFallbackTier = HitFeedbackTier.None;
            HitZoneKind bestFallbackZone = HitZoneKind.Torso;
            Vector3 bestFallbackPoint = fallbackEndPoint;
            Vector3 bestFallbackNormal = fallbackEndNormal;
            int bestFallbackSp = 0;

            for (int p = 0; p < pellets; p++)
            {
                Vector3 dir = centerRay.direction;
                if (pellets > 1)
                {
                    float spread = IsAiming ? 0.035f : 0.06f;
                    dir = (dir +
                           _playerCamera.transform.right * UnityEngine.Random.Range(-spread, spread) +
                           _playerCamera.transform.up * UnityEngine.Random.Range(-spread, spread)).normalized;
                }

                if (Physics.Raycast(centerRay.origin, dir, out RaycastHit hit, ballistics.MaxRangeMeters, safeMask, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider.TryGetComponent<CoopZombieHitbox>(out CoopZombieHitbox hitbox) && hitbox.Agent != null && !hitbox.Agent.IsDead)
                    {
                        HitZoneKind zone = hitbox.Zone;
                        bool isArmorDeflect = hitbox.Agent.IsArmoredTorsoHit(zone, slot.AmmoMod);
                        bool headshot = zone == HitZoneKind.Head || zone == HitZoneKind.BossNodule;
                        int baseDmg = Loadout.GetEffectiveDamage(zone == HitZoneKind.Head, ledger);
                        float zoneMult = (hitbox.Agent.Archetype == ZombieArchetype.ArmoredRiot && (zone == HitZoneKind.ArmorVest || zone == HitZoneKind.Torso) && !isArmorDeflect)
                            ? 1.0f
                            : CoopDismembermentState.GetZoneDamageMultiplier(zone, isArmorDeflect);
                        HitZoneKind feedbackZone = (hitbox.Agent.Archetype == ZombieArchetype.ArmoredRiot && zone == HitZoneKind.ArmorVest && !isArmorDeflect)
                            ? HitZoneKind.Torso
                            : zone;
                        int dmg = Mathf.Max(1, Mathf.RoundToInt((baseDmg * zoneMult) / pellets));

                        bool killed = hitbox.Agent.ApplyDamage(dmg, feedbackZone, headshot, slot.AmmoMod, this, hit.point, dir, out DismemberHitOutcome outcome);
                        HitFeedbackTier tier = HitFeedbackTierResolver.Resolve(true, killed || outcome.LimbSevered || outcome.HeadPopped, feedbackZone, isArmorDeflect);
                        int spDelta = killed
                            ? (headshot ? BalanceCatalog.HeadshotKillSpReward : BalanceCatalog.BodyKillSpReward)
                            : BalanceCatalog.MeleeHitSpReward;

                        bool bestIsHeadshot = bestFallbackZone == HitZoneKind.Head || bestFallbackZone == HitZoneKind.BossNodule;
                        if (tier > bestFallbackTier || (tier == bestFallbackTier && headshot && !bestIsHeadshot))
                        {
                            bestFallbackTier = tier;
                            bestFallbackZone = zone;
                            bestFallbackPoint = hit.point;
                            bestFallbackNormal = hit.normal;
                            bestFallbackSp = spDelta;
                        }

                        fallbackEndPoint = hit.point;
                        fallbackEndNormal = hit.normal;
                        if (pellets <= 1)
                            DispatchWeaponHitConfirmed(tier, zone, hit.point, hit.normal, isEnvironment: false, spDelta, slot.OverclockTier);
                        continue;
                    }

                    fallbackEndPoint = hit.point;
                    fallbackEndNormal = hit.normal;
                    fallbackHitEnv = true;
                }

                // Also consult LagCompensationBuffer for moving target validation
                if (p == 0 && _match != null)
                {
                    _shotTickCounter++;
                    _match.LagComp.ValidateShot(
                        _shotTickCounter,
                        _shotTickCounter,
                        1f / 30f,
                        new Vec3(centerRay.origin.x, centerRay.origin.y, centerRay.origin.z),
                        new Vec3(dir.x, dir.y, dir.z),
                        85f);
                }
            }

            DispatchWeaponFired(
                slot.Spec.Id,
                slot.OverclockTier,
                fallbackMuzzle,
                centerRay.direction,
                fallbackEndPoint,
                ActiveEjectionPort,
                _shotSequence);

            if (bestFallbackTier != HitFeedbackTier.None)
            {
                if (pellets > 1)
                {
                    DispatchWeaponHitConfirmed(
                        bestFallbackTier,
                        bestFallbackZone,
                        bestFallbackPoint,
                        bestFallbackNormal,
                        isEnvironment: false,
                        bestFallbackSp,
                        slot.OverclockTier);
                }
                LastHitTier = bestFallbackTier;
                HitmarkerTimer = HitFeedbackTierResolver.GetDurationSeconds(bestFallbackTier);
                LastHitWasHeadshot = bestFallbackZone == HitZoneKind.Head || bestFallbackZone == HitZoneKind.BossNodule;
                _hitmarkerPresenter?.NotifyHit(bestFallbackTier);
            }
            else if (fallbackHitEnv)
            {
                DispatchWeaponHitConfirmed(
                    HitFeedbackTier.None,
                    HitZoneKind.Torso,
                    fallbackEndPoint,
                    fallbackEndNormal,
                    isEnvironment: true,
                    spDelta: 0,
                    slot.OverclockTier);
            }
        }

        public bool RequestQuickMelee()
        {
            if (_match == null || Loadout == null)
                return false;

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            if (ledger != null && (ledger.IsDowned || ledger.IsDead))
                return false;

            if (_quickMeleeState.CanMelee && !_stamina.CanQuickMelee)
            {
                _feedbackSink?.OnQuickMeleeRejected(insufficientStamina: true);
                return false;
            }

            if (!_quickMeleeState.TryBeginSwing(_stamina))
            {
                _feedbackSink?.OnQuickMeleeRejected(insufficientStamina: false);
                return false;
            }

            IsAiming = false;
            _weaponDriverBinder?.SetAiming(false);
            InterruptActiveReload();

            _recoilOffset = -0.14f;
            _cameraPunchPitch = -1.2f;
            _cameraPunchRoll = -2.4f;
            _weaponGrip?.NotifyMeleeImpulse();
            _crowbarPresenter?.BeginSwing(CoopQuickMeleeState.VisualSwingSeconds, _currentViewModel);

            Vector3 eyeOrigin = _playerCamera != null
                ? _playerCamera.transform.position
                : transform.position + Vector3.up * 0.65f;
            _feedbackSink?.OnQuickMeleeSwing(eyeOrigin);
            return true;
        }

        public bool StepQuickMelee(float deltaSeconds)
        {
            bool triggerStrike = _quickMeleeState.Tick(deltaSeconds, out _);
            _crowbarPresenter?.TickSwing(deltaSeconds, _currentViewModel);
            if (triggerStrike)
                PerformQuickMelee();
            return triggerStrike;
        }

        private void PerformQuickMelee()
        {
            Vector3 eyeOrigin = _playerCamera != null
                ? _playerCamera.transform.position
                : transform.position + Vector3.up * 0.65f;
            Vector3 eyeDir = _playerCamera != null
                ? _playerCamera.transform.forward
                : transform.forward;

            MeleeStrikeResult result = default;
            Vector3 impactPoint = eyeOrigin + eyeDir * 1.2f;

            if (_quickMeleeDriver != null)
            {
                if (_quickMeleeDriver.TryQuickMeleeStrike(
                    eyeOrigin,
                    eyeDir,
                    BalanceCatalog.QuickMeleeRangeMeters,
                    BalanceCatalog.QuickMeleeConeMinDot,
                    BalanceCatalog.QuickMeleeDamage,
                    BalanceCatalog.QuickMeleeShoveStaggerSeconds,
                    out result))
                {
                    impactPoint = _quickMeleeDriver.LastImpactPoint;
                }
            }
            else if (_weaponDriver != null)
            {
                bool hit = _weaponDriver.TryQuickMelee(eyeOrigin, eyeDir, out int hitId);
                result = new MeleeStrikeResult(
                    hit,
                    unchecked((ushort)hitId),
                    isKill: false,
                    staggerSeconds: hit ? BalanceCatalog.QuickMeleeShoveStaggerSeconds : 0f,
                    damageApplied: hit ? BalanceCatalog.QuickMeleeDamage : 0,
                    shoveTargetCount: hit ? 1 : 0,
                    signalPointsAwarded: hit ? BalanceCatalog.MeleeHitSpReward : 0);
            }
            else
            {
                if (ResolveFallbackConeMelee(
                    eyeOrigin,
                    eyeDir,
                    BalanceCatalog.QuickMeleeRangeMeters,
                    BalanceCatalog.QuickMeleeConeMinDot,
                    BalanceCatalog.QuickMeleeDamage,
                    BalanceCatalog.QuickMeleeShoveStaggerSeconds,
                    out result))
                {
                    impactPoint = _lastFallbackImpactPoint;
                }
            }

            LastMeleeResult = result;
            if (result.Hit)
            {
                HitFeedbackTier meleeTier = result.IsKill ? HitFeedbackTier.KillOrDismember : HitFeedbackTier.Body;
                LastHitTier = meleeTier;
                HitmarkerTimer = HitFeedbackTierResolver.GetDurationSeconds(meleeTier);
                LastHitWasHeadshot = false;
                _hitmarkerPresenter?.NotifyHit(meleeTier);
                _cameraPunchPitch = result.IsKill ? 4.2f : 2.8f;
                _cameraPunchRoll = result.IsKill ? 3.8f : 2.4f;
                _cameraPunchFovKick = result.IsKill ? -2.8f : -1.6f;
                _feedbackSink?.OnQuickMeleeImpact(impactPoint, result.IsKill, result.ShoveTargetCount);
                DispatchWeaponHitConfirmed(
                    meleeTier,
                    HitZoneKind.Torso,
                    impactPoint,
                    -eyeDir,
                    isEnvironment: false,
                    result.SignalPointsAwarded,
                    OverclockTier.Tier0);
            }
        }

        private bool ResolveFallbackConeMelee(
            Vector3 eyeOrigin,
            Vector3 eyeDirection,
            float rangeMeters,
            float coneMinDot,
            int damage,
            float staggerSeconds,
            out MeleeStrikeResult result)
        {
            const int maxShoveSecondaryTargets = 4;
            result = default;
            _lastFallbackImpactPoint = eyeOrigin;
            Vector3 forward = eyeDirection.sqrMagnitude > 0.000001f ? eyeDirection.normalized : Vector3.forward;
            const int safeMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

            int overlapCount = Physics.OverlapSphereNonAlloc(
                eyeOrigin, rangeMeters, _fallbackMeleeColliders, safeMask, QueryTriggerInteraction.Ignore);

            CoopZombieAgent nearestAgent = null;
            Vector3 nearestPoint = eyeOrigin;
            float nearestDist = float.MaxValue;
            int shoveCount = 0;
            int seenCount = 0;

            for (int i = 0; i < overlapCount; i++)
            {
                Collider col = _fallbackMeleeColliders[i];
                if (col == null) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;

                CoopZombieHitbox hitbox = col.GetComponent<CoopZombieHitbox>();
                CoopZombieAgent agent = hitbox != null ? hitbox.Agent : col.GetComponentInParent<CoopZombieAgent>();
                if (agent == null || agent.IsDead) continue;

                Vector3 closest = col.ClosestPoint(eyeOrigin);
                Vector3 toTarget = closest - eyeOrigin;
                float dist = toTarget.magnitude;
                if (dist > rangeMeters) continue;

                if (dist > 0.05f && Vector3.Dot(forward, toTarget / dist) < coneMinDot)
                    continue;

                if (IsMeleeBlockedByWall(eyeOrigin, closest, dist, safeMask))
                    continue;

                int entityKey = agent.EntityId != 0 ? agent.EntityId : RuntimeHelpers.GetHashCode(agent);
                if (!ContainsSeenId(entityKey, seenCount))
                {
                    if (seenCount < _fallbackSeenIds.Length) _fallbackSeenIds[seenCount++] = entityKey;
                    if (shoveCount < _fallbackShoveTargets.Length) _fallbackShoveTargets[shoveCount++] = agent;
                }

                if (dist < nearestDist)
                {
                    nearestDist = dist;
                    nearestAgent = agent;
                    nearestPoint = closest;
                }
            }

            if (nearestAgent == null)
            {
                for (int i = 0; i < shoveCount; i++)
                    _fallbackShoveTargets[i] = null;
                return false;
            }

            _lastFallbackImpactPoint = nearestPoint;
            ushort zombieId = unchecked((ushort)(nearestAgent.EntityId != 0
                ? nearestAgent.EntityId
                : RuntimeHelpers.GetHashCode(nearestAgent)));
            bool killed = nearestAgent.ApplyMeleeDamage(damage, this, staggerSeconds, forward);

            int staggeredCount = (!killed && staggerSeconds > 0f && nearestAgent.Archetype != ZombieArchetype.SignalHusk) ? 1 : 0;
            int secondaryApplied = 0;
            for (int i = 0; i < shoveCount; i++)
            {
                CoopZombieAgent other = _fallbackShoveTargets[i];
                _fallbackShoveTargets[i] = null;
                if (other == null || other == nearestAgent || other.IsDead)
                    continue;
                if (secondaryApplied >= maxShoveSecondaryTargets)
                    continue;

                if (staggerSeconds > 0f && other.Archetype != ZombieArchetype.SignalHusk)
                {
                    other.ApplyShoveStagger(staggerSeconds, forward);
                    staggeredCount++;
                    secondaryApplied++;
                }
            }

            result = new MeleeStrikeResult(
                hit: true,
                zombieId: zombieId,
                isKill: killed,
                staggerSeconds: staggerSeconds,
                damageApplied: damage,
                shoveTargetCount: staggeredCount,
                signalPointsAwarded: killed ? BalanceCatalog.MeleeKillSpReward : BalanceCatalog.MeleeHitSpReward);
            return true;
        }

        private bool ContainsSeenId(int id, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (_fallbackSeenIds[i] == id)
                    return true;
            }
            return false;
        }

        private bool IsMeleeBlockedByWall(Vector3 origin, Vector3 targetPoint, float distance, int mask)
        {
            if (distance <= 0.05f)
                return false;

            Vector3 dir = (targetPoint - origin) / distance;
            int hitCount = Physics.RaycastNonAlloc(origin, dir, _fallbackMeleeBlockers, distance, mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = _fallbackMeleeBlockers[i].collider;
                if (c == null) continue;
                if (c.transform == transform || c.transform.IsChildOf(transform)) continue;
                if (c.GetComponent<CoopZombieHitbox>() != null || c.GetComponentInParent<CoopZombieAgent>() != null)
                    continue;
                if (_fallbackMeleeBlockers[i].distance < distance - 0.05f)
                    return true;
            }
            return false;
        }

        private void BeginReload(PlayerMatchLedger ledger)
        {
            _match?.NotifyPlayerAuditoryEvent(transform.position, 18f, 0.75f, isReload: true);
            bool hasQuickHands = ledger != null && ledger.HasPerk(PerkType.QuickHands);
            if (_weaponDriver != null)
            {
                _weaponDriver.BeginOrResumeReload(hasQuickHands);
                _fallbackIsReloading = _weaponDriver.IsReloading;
                return;
            }

            if (Loadout.BeginOrResumeReloadActive(hasQuickHands))
                _fallbackIsReloading = true;
        }

        private void InterruptActiveReload()
        {
            if (_weaponDriver != null)
                _weaponDriver.InterruptReloadForAction();
            else
                Loadout?.InterruptReloadActive();
            _fallbackIsReloading = false;
        }

        public bool TrySwitchSlot(int idx)
        {
            if (!CanSwapWeapon || Loadout == null)
                return false;
            if (Loadout.SwitchSlot(idx))
            {
                OnWeaponSlotChanged();
                return true;
            }
            return false;
        }

        private void OnWeaponSlotChanged()
        {
            _swapCooldownRemaining = _weaponSwapCooldownSeconds;
            _fallbackIsReloading = false;

            if (_weaponDriver != null && Loadout?.ActiveSlot != null)
            {
                _weaponDriver.EquipWeapon(
                    Loadout.ActiveSlot.Spec.Id,
                    Loadout.ActiveSlot.OverclockTier,
                    Loadout.ActiveSlot.AmmoMod,
                    (byte)Loadout.ActiveSlot.SavedReloadStage);
            }

            _crowbarPresenter?.CancelSwing(_currentViewModel);
            _quickMeleeState.CancelVisual();
            RefreshEquippedViewModel();
            _weaponGrip?.NotifyWeaponEquipped();
            if (!(_weaponDriver is ICoopShotFeedbackRegistrar) && Loadout?.ActiveSlot?.Spec != null)
                DispatchWeaponEquipped(Loadout.ActiveSlot.Spec.Id);
        }

        private void UpdateInteractionProbe()
        {
            ActivePrompt = string.Empty;
            SecondaryPrompt = string.Empty;
            TertiaryPrompt = string.Empty;
            _tertiaryConsumedThisFrame = false;
            if (_playerCamera == null) return;

            Ray ray = new Ray(_playerCamera.transform.position, _playerCamera.transform.forward);
            const int safeMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
            if (!Physics.Raycast(ray, out RaycastHit hit, 3.4f, safeMask, QueryTriggerInteraction.Collide))
                return;

            CoopInteractable interactable = hit.collider.GetComponentInParent<CoopInteractable>();
            if (interactable == null) return;

            ActivePrompt = interactable.GetPrompt(_match, this);
            SecondaryPrompt = interactable.GetSecondaryPrompt(_match, this);
            TertiaryPrompt = interactable.GetTertiaryPrompt(_match, this);

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (kb.fKey.wasPressedThisFrame)
                interactable.TryInteract(_match, this);
            else if (kb.hKey.wasPressedThisFrame)
                interactable.TrySecondaryInteract(_match, this);
            else if (kb.tKey.wasPressedThisFrame && !string.IsNullOrEmpty(TertiaryPrompt))
            {
                _tertiaryConsumedThisFrame = true;
                if (!interactable.TryTertiaryInteract(_match, this))
                    ResolvePriorityAudioDirector()?.PlayUiDeniedCue();
            }
        }

        private void HandleDownedSelfRevive()
        {
            ActivePrompt = _selfReviveUsedThisCycle
                ? "DOWNED — BLEEDING OUT"
                : "[HOLD F] Field Self-Revive Injector";
            SecondaryPrompt = string.Empty;
            TertiaryPrompt = string.Empty;

            Keyboard kb = Keyboard.current;
            if (!_selfReviveUsedThisCycle && kb != null && kb.fKey.isPressed)
            {
                SelfReviveProgress01 += Time.deltaTime / 2.2f;
                if (SelfReviveProgress01 >= 1f)
                {
                    SelfReviveProgress01 = 0f;
                    _selfReviveUsedThisCycle = true;
                    _match.TrySelfRevive();
                }
            }
            else
            {
                SelfReviveProgress01 = Mathf.Max(0f, SelfReviveProgress01 - Time.deltaTime);
            }
        }

        public bool ApplyDamage(int damage)
        {
            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
            return CurrentHealth <= 0f;
        }

        public bool TryThrowNoiseDecoy()
        {
            if (_match == null)
                return false;

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            if (ledger != null && (ledger.IsDowned || ledger.IsDead))
                return false;

            Vector3 origin = _playerCamera != null
                ? _playerCamera.transform.position + _playerCamera.transform.forward * 0.45f
                : transform.position + Vector3.up * 1.5f + transform.forward * 0.45f;
            Vector3 forward = _playerCamera != null
                ? _playerCamera.transform.forward
                : transform.forward;

            if (_match.TryThrowNoiseDecoy(this, origin, forward * 16f + Vector3.up * 4.5f, out _))
            {
                IsAiming = false;
                _weaponDriverBinder?.SetAiming(false);
                InterruptActiveReload();
                return true;
            }

            return false;
        }

        public void NotifyExternalHitConfirmed(HitFeedbackTier tier, bool isKill)
        {
            HitFeedbackTier resolvedTier = isKill
                ? HitFeedbackTier.KillOrDismember
                : tier;
            if (resolvedTier == HitFeedbackTier.None)
                return;

            LastHitTier = resolvedTier;
            HitmarkerTimer = HitFeedbackTierResolver.GetDurationSeconds(resolvedTier);
            LastHitWasHeadshot = resolvedTier == HitFeedbackTier.CriticalHead;
            _hitmarkerPresenter?.NotifyHit(resolvedTier);

            if (_weaponAudioPresenter != null)
            {
                _weaponAudioPresenter.OnWeaponHitConfirmed(
                    resolvedTier,
                    HitZoneKind.Torso,
                    transform.position,
                    Vector3.up,
                    isEnvironment: false,
                    spDelta: 0,
                    OverclockTier.Tier0);
                return;
            }

            CoopPriorityAudioDirector dir = ResolvePriorityAudioDirector();
            if (dir != null && dir.Catalog != null)
            {
                AudioClip clip = CoopAudioCatalogAsset.PickClip(dir.Catalog.GetHitmarkerClips(resolvedTier), ++_shotSequence);
                if (clip != null)
                {
                    dir.PlayClip(
                        AudioPriorityTier.CombatFeedback,
                        clip,
                        transform.position,
                        spatial: false,
                        baseVolume: resolvedTier == HitFeedbackTier.KillOrDismember ? 0.95f : 0.72f,
                        basePitch: resolvedTier == HitFeedbackTier.KillOrDismember ? 1.36f : 1.0f,
                        pitchVariation: 0.02f,
                        fallbackDurationSeconds: 0.16f,
                        cueKey: "ExternalHit");
                }
            }
        }

        public void RegenerateHealth(float amount)
        {
            CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
        }

        public void RefreshPerkStats()
        {
            bool vanguard = _match != null && _match.HasPerk(PerkType.VanguardRig);
            float prevMax = MaxHealth;
            MaxHealth = vanguard ? 175f : 100f;
            if (MaxHealth > prevMax)
                CurrentHealth += (MaxHealth - prevMax);
        }

        public void SetArmor(float armorPoints)
        {
            CurrentArmor = Mathf.Clamp(armorPoints, 0f, MaxArmor);
        }

        public void ApplyBleed()
        {
            IsBleeding = true;
        }

        public void ClearBleed()
        {
            IsBleeding = false;
            _bleedDamageAccumulator = 0f;
        }

        public bool TickBleedDamage(float amount)
        {
            if (!IsBleeding || amount <= 0f)
                return false;

            _bleedDamageAccumulator += amount;
            if (_bleedDamageAccumulator >= 1f)
            {
                int whole = Mathf.FloorToInt(_bleedDamageAccumulator);
                _bleedDamageAccumulator -= whole;
                return ApplyDamage(whole);
            }
            return false;
        }

        public void ApplyExternalKnockback(Vector3 velocityImpulse)
        {
            _externalKnockbackVelocity += velocityImpulse;
            if (_externalKnockbackVelocity.y < 2.2f)
                _externalKnockbackVelocity.y = 2.2f;
        }

        public void RestoreAfterRevive()
        {
            CurrentHealth = MaxHealth * 0.75f;
            IsBleeding = false;
            _bleedDamageAccumulator = 0f;
            _externalKnockbackVelocity = Vector3.zero;
        }

        public void RefreshEquippedViewModel()
        {
            if (_weaponHolder == null || Loadout?.ActiveSlot == null) return;

            if (_currentViewModel != null)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(_currentViewModel);
                else
                    UnityEngine.Object.DestroyImmediate(_currentViewModel);
                _currentViewModel = null;
                _activeViewModelRig = null;
            }

            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();

            WeaponSpec spec = Loadout.ActiveSlot.Spec;
            GameObject prefab = _match?.ThemeCatalog != null ? _match.ThemeCatalog.GetWeaponViewModel(spec.Id) : null;

            if (prefab != null)
            {
                _currentViewModel = Instantiate(prefab, _weaponHolder, false);
                _currentViewModel.transform.localPosition = Vector3.zero;
                _currentViewModel.transform.localRotation = Quaternion.identity;
            }
            else
            {
                // Crisp Low-Poly procedural weapon silhouette until POLYGON weapon prefabs are registered
                _currentViewModel = new GameObject("VM_" + spec.Id.Value);
                _currentViewModel.transform.SetParent(_weaponHolder, false);
                _currentViewModel.transform.localPosition = Vector3.zero;
                _currentViewModel.transform.localRotation = Quaternion.identity;

                if (_viewModelMat == null && _match?.ThemeCatalog != null)
                    _viewModelMat = _match.ThemeCatalog.CreateRuntimeLitMaterial(new Color(0.18f, 0.20f, 0.22f), 0.38f);

                Color bodyTint = spec.IsWonderWeapon
                    ? new Color(0.20f, 0.78f, 0.96f)
                    : (Loadout.ActiveSlot.OverclockTier > OverclockTier.Tier0
                        ? new Color(0.70f, 0.28f, 0.88f)
                        : new Color(0.20f, 0.22f, 0.25f));

                Material bodyMat = _match?.ThemeCatalog != null
                    ? _match.ThemeCatalog.CreateRuntimeLitMaterial(bodyTint, 0.35f)
                    : _viewModelMat;

                bool isSidearm = spec.Id.Value == "wpn_m9_9mm" || spec.Id.Value == "wpn_357_revolver";
                var receiver = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(receiver.GetComponent<Collider>());
                receiver.transform.SetParent(_currentViewModel.transform, false);
                receiver.transform.localScale = isSidearm
                    ? new Vector3(0.06f, 0.08f, 0.24f)
                    : new Vector3(0.07f, 0.09f, 0.48f);
                if (bodyMat != null) receiver.GetComponent<Renderer>().sharedMaterial = bodyMat;

                var barrel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(barrel.GetComponent<Collider>());
                barrel.transform.SetParent(_currentViewModel.transform, false);
                barrel.transform.localPosition = new Vector3(0f, 0.02f, 0.24f);
                barrel.transform.localScale = new Vector3(0.035f, 0.035f, 0.22f);
                if (_viewModelMat != null) barrel.GetComponent<Renderer>().sharedMaterial = _viewModelMat;
            }

            CoopWeaponViewModelRig rig = _currentViewModel.GetComponent<CoopWeaponViewModelRig>();
            if (rig == null)
                rig = AttachFallbackRig(_currentViewModel, spec.Id);

            _activeViewModelRig = rig;
            rig.ApplyViewModelLayerRecursive();
            rig.ApplyOverclockVisual(Loadout.ActiveSlot.OverclockTier, spec.IsWonderWeapon);

            if (_weaponGrip != null)
            {
                WeaponBallisticsSpec ballistics = _catalog.GetBallistics(spec.Id);
                _weaponGrip.BindRig(rig, spec.Id, ballistics, _weaponHolder);
            }
        }

        public void OnWeaponAcquiredFromStation()
        {
            _swapCooldownRemaining = _weaponSwapCooldownSeconds;
            _fallbackIsReloading = false;

            if (_weaponDriver != null && Loadout?.ActiveSlot != null)
            {
                _weaponDriver.EquipWeapon(
                    Loadout.ActiveSlot.Spec.Id,
                    Loadout.ActiveSlot.OverclockTier,
                    Loadout.ActiveSlot.AmmoMod,
                    (byte)Loadout.ActiveSlot.SavedReloadStage);
            }

            _crowbarPresenter?.CancelSwing(_currentViewModel);
            _quickMeleeState.CancelVisual();
            RefreshEquippedViewModel();
            _weaponGrip?.NotifyWeaponEquipped();
            if (!(_weaponDriver is ICoopShotFeedbackRegistrar) && Loadout?.ActiveSlot?.Spec != null)
                DispatchWeaponEquipped(Loadout.ActiveSlot.Spec.Id);
        }

        public void OnActiveWeaponUpgraded()
        {
            WeaponSlotState slot = Loadout?.ActiveSlot;
            if (slot == null)
                return;

            if (_weaponDriver != null)
            {
                _weaponDriver.EquipWeapon(
                    slot.Spec.Id,
                    slot.OverclockTier,
                    slot.AmmoMod,
                    (byte)slot.SavedReloadStage);
            }

            _activeViewModelRig?.ApplyOverclockVisual(slot.OverclockTier, slot.Spec.IsWonderWeapon);
        }

        private CoopWeaponViewModelRig AttachFallbackRig(GameObject root, WeaponId weaponId)
        {
            var rig = root.AddComponent<CoopWeaponViewModelRig>();
            bool isSidearm = weaponId.Value == "wpn_m9_9mm" || weaponId.Value == "wpn_357_revolver";
            rig.HipPositionOffset = isSidearm ? new Vector3(0.19f, -0.17f, 0.40f) : new Vector3(0.21f, -0.18f, 0.43f);
            rig.AdsSightDistance = 0.24f;

            var muzzle = new GameObject("MuzzleSocket").transform;
            muzzle.SetParent(root.transform, false);
            muzzle.localPosition = new Vector3(0f, 0.02f, isSidearm ? 0.20f : 0.36f);

            var eject = new GameObject("EjectionPort").transform;
            eject.SetParent(root.transform, false);
            eject.localPosition = new Vector3(0.04f, 0.03f, 0.04f);

            var sight = new GameObject("AdsSightAnchor").transform;
            sight.SetParent(root.transform, false);
            sight.localPosition = new Vector3(0f, 0.06f, -0.04f);

            rig.MuzzleSocket = muzzle;
            rig.EjectionPort = eject;
            rig.AdsSightAnchor = sight;
            return rig;
        }

        private void NotifyGripShotFired(WeaponId weaponId)
        {
            if (_catalog == null) _catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec ballistics = _catalog.GetBallistics(weaponId);
            float yawSign = (_shotSequence & 1u) == 0u ? 1f : -1f;
            _weaponGrip?.NotifyShotFired(ballistics.RecoilPitchDegrees, yawSign * ballistics.RecoilYawDegrees);

            float aimScale = IsAiming ? 0.55f : 1.0f;
            _cameraPunchPitch = Mathf.Clamp(_cameraPunchPitch - ballistics.RecoilPitchDegrees * 0.35f * aimScale, -5f, 5f);
            _cameraPunchRoll = Mathf.Clamp(_cameraPunchRoll + yawSign * ballistics.RecoilYawDegrees * 0.45f * aimScale, -3.5f, 3.5f);
        }

        private void UpdateViewModelPose()
        {
            if (_weaponHolder == null) return;

            if (_weaponGrip != null)
            {
                bool hasDeadEye = _match != null && _match.HasPerk(PerkType.DeadEye);
                bool grounded = _cc == null || _cc.isGrounded;
                WeaponSlotState activeSlot = Loadout?.ActiveSlot;
                MechanicalReloadStage reloadStage = _weaponDriver != null
                    ? (MechanicalReloadStage)_weaponDriver.CurrentReloadStage
                    : (activeSlot != null ? activeSlot.ActiveReloadStage : MechanicalReloadStage.Ready);
                bool isShellByShell = activeSlot != null && activeSlot.IsShellByShell;

                _weaponGrip.TickPose(
                    Time.deltaTime,
                    _lastHorizontalVelocity,
                    grounded,
                    IsSprinting,
                    IsAiming,
                    IsReloading,
                    hasDeadEye,
                    _lastLookDelta,
                    reloadStage,
                    ReloadProgress01,
                    isShellByShell);

                if (_viewModelCameraRig != null)
                    _viewModelCameraRig.SyncFov(_baseFovDegrees + _cameraPunchFovKick, _weaponGrip.AdsAmount, ActiveAdsZoomMultiplier);
                return;
            }

            _recoilOffset = Mathf.Lerp(_recoilOffset, 0f, Time.deltaTime * 16f);
            Vector3 target = (IsAiming ? _adsWeaponPos : _hipWeaponPos) + new Vector3(0f, 0f, -_recoilOffset);
            if (IsReloading) target += new Vector3(0f, -0.09f, 0f);
            _weaponHolder.localPosition = Vector3.Lerp(_weaponHolder.localPosition, target, Time.deltaTime * 15f);
        }

        private void TickHitmarkerPresenter(PlayerMatchLedger ledger, bool downed)
        {
            if (_hitmarkerPresenter == null || Loadout?.ActiveSlot?.Spec == null)
                return;

            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();

            WeaponBallisticsSpec ballistics = _catalog.GetBallistics(Loadout.ActiveSlot.Spec.Id);
            bool hasDeadEye = ledger != null && ledger.HasPerk(PerkType.DeadEye);
            _hitmarkerPresenter.TickFeedback(
                Time.deltaTime,
                ballistics,
                IsAiming && !downed,
                hasDeadEye,
                downed ? 0f : CurrentAdsAmount,
                HorizontalSpeedMps,
                IsSprinting && !downed,
                IsGrounded);
        }

        private void DispatchWeaponFired(
            WeaponId weaponId,
            OverclockTier overclockTier,
            Vector3 muzzleOrigin,
            Vector3 shotDirection,
            Vector3 endPoint,
            Transform ejectionPort,
            uint shotId)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponFired(weaponId, overclockTier, muzzleOrigin, shotDirection, endPoint, ejectionPort, shotId);
            }
        }

        private void DispatchWeaponHitConfirmed(
            HitFeedbackTier tier,
            HitZoneKind zone,
            Vector3 hitPoint,
            Vector3 hitNormal,
            bool isEnvironment,
            int spDelta,
            OverclockTier overclockTier)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponHitConfirmed(tier, zone, hitPoint, hitNormal, isEnvironment, spDelta, overclockTier);
            }
        }

        private void DispatchWeaponDryFire(WeaponId weaponId)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponDryFire(weaponId);
            }
        }

        private void DispatchWeaponEquipped(WeaponId weaponId)
        {
            for (int i = 0; i < _shotFeedbackSinks.Length; i++)
            {
                ICoopShotFeedbackSink sink = _shotFeedbackSinks[i];
                if (sink != null)
                    sink.OnWeaponEquipped(weaponId);
            }
        }
    }
}
