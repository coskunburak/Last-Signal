using System;
using System.Runtime.CompilerServices;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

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
        public const float StandingColliderHeight = 1.80f;
        public const float CrouchingColliderHeight = 1.15f;
        public const float DownedColliderHeight = 0.90f;
        public const float StandingEyeHeightMeters = 1.60f;
        public const float CrouchingEyeHeightMeters = 1.05f;
        public const float DownedEyeHeightMeters = 0.62f;

        [Header("Camera & Viewmodel")]
        [SerializeField] private Transform _visualCameraRoot;
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private Light _flashlight;
        [SerializeField] private CoopTacticalFlashlightController _tacticalFlashlight;
        [SerializeField] private Transform _weaponHolder;
        [SerializeField] private CoopFirstPersonWeaponGrip _weaponGrip;
        [SerializeField] private CoopViewModelCameraRig _viewModelCameraRig;
        [SerializeField] private CoopViewModelCameraSetup _viewModelCameraSetup;
        [SerializeField] private Transform _unifiedFirstPersonMotionPivot;
        [SerializeField] private CoopFirstPersonViewModelRig _firstPersonArmsRig;
        [SerializeField] private CoopFirstPersonAnimationRigDriver _firstPersonAnimationRigDriver;
        [SerializeField] private CoopProceduralViewModelAnimator _proceduralViewModelAnimator;
        [SerializeField] private CoopThirdPersonRigController _thirdPersonRigController;
        [SerializeField] private CoopThirdPersonBodyController _thirdPersonBodyController;
        [SerializeField] private CoopCameraStackConfigurator _cameraStackConfigurator;
        [SerializeField] private CoopDualRigVisibilityController _dualRigVisibilityController;
        [SerializeField] private CoopDualRigFlashlightRouter _dualRigFlashlightRouter;
        [SerializeField] private CoopCharacterVisibilityController _characterVisibilityController;
        [SerializeField] private CoopCrowbarSwingPresenter _crowbarPresenter;
        [SerializeField] private CoopHitmarkerPresenter _hitmarkerPresenter;
        [SerializeField] private CoopPlayerPredictionController _predictionController;
        [SerializeField] private CoopPlayerAnimatorDriver _animatorDriver;
        [SerializeField] private CoopCombatActionStateCoordinator _combatCoordinator;
        [SerializeField] private CoopCameraDynamicsPresenter _cameraDynamics;
        [SerializeField] private CoopGaitCadenceDriver _gaitCadenceDriver;
        [SerializeField] private CoopFirstPersonCameraBob _cameraBob;
        [SerializeField] private CoopPhysicalCrosshairController _physicalCrosshair;
        [SerializeField] private CoopPlayerDamageFeedbackBridge _damageFeedbackBridge;
        [SerializeField] private CoopDamageHapticsDriver _damageHapticsDriver;
        [SerializeField] private CoopDamageAudioController _damageAudioController;
        [SerializeField] private CoopAudioDuckingDriver _audioDuckingDriver;
        [SerializeField] private CoopMuzzleStrobeController _muzzleStrobeController;
        [SerializeField] private CoopFlashlightFlickerController _flashlightFlickerController;
        [SerializeField] private CoopHitConfirmationAudio _hitConfirmationAudio;
        [SerializeField] private CoopTacticalShoveController _tacticalShoveController;
        [SerializeField] private CoopActiveReloadController _activeReloadController;
        [SerializeField] private CoopLowAmmoAcousticCue _lowAmmoAcousticCue;
        [SerializeField] private CoopProneAndPostureController _proneController;
        [SerializeField] private CoopTacticalRollController _rollController;
        [SerializeField] private CoopTurnInPlaceDriver _turnInPlaceDriver;
        [SerializeField] private CoopSocialEmoteController _socialEmoteController;
        [SerializeField] private CoopWeaponSwapAndMiscDriver _swapAndMiscDriver;
        [SerializeField] private CoopIdleVariationDriver _idleVariationDriver;
        [SerializeField] private float _baseFovDegrees = 90f;
        [SerializeField] private float _eyeHeightLerpSpeed = 12f;

        [Header("Movement & Combat Tuning")]
        [SerializeField] private float _walkSpeed = 5.4f;
        [SerializeField] private float _sprintMultiplier = 1.45f;
        [SerializeField] private float _gravity = -22f;
        [SerializeField] private float _jumpHeight = 1.25f;
        [SerializeField] private float _mouseSensitivity = 0.14f;
        [SerializeField] private float _adsSensitivityMultiplier = 0.60f;

        public CoopWeaponLoadout Loadout { get; private set; }
        public CoopPlayerHealthController HealthController => _healthController;
        public CoopAmmoModProcessor AmmoModProcessor => _ammoModProcessor;
        public CoopInteractionSensor InteractionSensor => _interactionSensor;
        public CoopOverclockUiOverlay OverclockOverlay => _overclockOverlay;
        public float MaxHealth => _healthController != null ? _healthController.MaxHealth : _fallbackMaxHealth;
        public float CurrentHealth => _healthController != null ? _healthController.CurrentHealth : _fallbackCurrentHealth;
        public float MaxArmor => _healthController != null ? _healthController.MaxArmor : 100f;
        public float CurrentArmor => _healthController != null ? _healthController.CurrentArmor : _fallbackCurrentArmor;
        public bool IsBleeding => _healthController != null ? _healthController.IsBleeding : _fallbackIsBleeding;
        public bool IsBandaging => _healthController != null && _healthController.IsBandaging;
        public float BandageProgress01 => _healthController != null ? _healthController.BandageProgress01 : 0f;
        public bool IsInvulnerable => _healthController != null && _healthController.IsInvulnerable;
        public bool IsDrinkingPerk => _perkDrinkTimer > 0f;
        public float PerkDrinkRemainingSeconds => _perkDrinkTimer;
        public LethalEquipmentType LethalType => _match?.GetLocalLedger()?.LethalType ?? LethalEquipmentType.FragGrenade;
        public int LethalCharges => _match?.GetLocalLedger()?.LethalCharges ?? 0;
        public int SelfReviveCharges => _match?.GetLocalLedger()?.SelfReviveCharges ?? 0;
        public string ParallelBarricadePrompt => _interactionSensor != null ? _interactionSensor.ParallelBarricadePrompt : string.Empty;
        public float HoldRepairProgress01 => _interactionSensor != null ? _interactionSensor.HoldRepairProgress01 : 0f;
        public float HoldReviveProgress01 => _interactionSensor != null ? _interactionSensor.HoldReviveProgress01 : 0f;
        public bool IsFlashlightOn => _tacticalFlashlight != null ? _tacticalFlashlight.IsOn : (_flashlight != null && _flashlight.enabled);
        public CoopTacticalFlashlightController TacticalFlashlight => _tacticalFlashlight;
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
        public bool IsCrouching { get; private set; }
        public bool IsProne => _proneController != null && _proneController.IsProne;
        public bool IsRolling => _rollController != null && _rollController.IsRolling;
        public float RollCameraTiltDegrees => _rollController != null ? _rollController.CameraTiltRollDegrees : 0f;
        public float RollCameraPitchNodDegrees => _rollController != null ? _rollController.CameraPitchNodDegrees : 0f;
        public float RollProgress01 => _rollController != null ? _rollController.RollProgress01 : 0f;
        public bool IsSocialWheelOpen => _socialEmoteController != null && _socialEmoteController.IsWheelOpen;
        public bool IsSliding => _slideLocomotion.Domain.IsSliding;
        public float LastLateralInput { get; private set; }
        public float CameraPunchFovKick => _cameraPunchFovKick;
        public float ActiveAdsZoomMultiplierPublic => ActiveAdsZoomMultiplier;
        public CoopCameraDynamicsPresenter CameraDynamics => _cameraDynamics;
        public TacticalMovementDomain TacticalMovement => _slideLocomotion.Domain;
        public bool IsQuickMeleeSwinging => _quickMeleeState.IsSwingVisualActive || (_crowbarPresenter != null && _crowbarPresenter.IsSwinging);
        public bool CanSwapWeapon => _swapCooldownRemaining <= 0f && !IsQuickMeleeSwinging && !IsRolling;
        public CoopProneAndPostureController ProneController => _proneController;
        public CoopTacticalRollController RollController => _rollController;
        public CoopTurnInPlaceDriver TurnInPlaceDriver => _turnInPlaceDriver;
        public CoopSocialEmoteController SocialEmoteController => _socialEmoteController;
        public CoopWeaponSwapAndMiscDriver SwapAndMiscDriver => _swapAndMiscDriver;
        public CoopIdleVariationDriver IdleVariationDriver => _idleVariationDriver;
        public string ActivePrompt { get; private set; } = string.Empty;
        public string SecondaryPrompt { get; private set; } = string.Empty;
        public string TertiaryPrompt { get; private set; } = string.Empty;
        public float HitmarkerTimer { get; private set; }
        public bool LastHitWasHeadshot { get; private set; }
        public HitFeedbackTier LastHitTier { get; private set; }
        public float SelfReviveProgress01 { get; private set; }
        public bool IsReviveInProgress { get; private set; }
        public bool IsSpectating => _isSpectating;
        public bool IsBeingRevivedByTeammate { get; private set; }
        public float BeingRevivedProgress01 { get; private set; }
        public int BeingRevivedBySlot { get; private set; }
        public bool CursorLocked { get; private set; }
        public CoopFirstPersonWeaponGrip WeaponGrip => _weaponGrip;
        public CoopViewModelCameraRig ViewModelCameraRig => _viewModelCameraRig;
        public CoopViewModelCameraSetup ViewModelCameraSetup => _viewModelCameraSetup;
        public Transform UnifiedFirstPersonMotionPivot => _unifiedFirstPersonMotionPivot;
        public CoopFirstPersonViewModelRig FirstPersonArmsRig => _firstPersonArmsRig;
        public CoopFirstPersonAnimationRigDriver FirstPersonAnimationRigDriver => _firstPersonAnimationRigDriver;
        public CoopProceduralViewModelAnimator ProceduralViewModelAnimator => _proceduralViewModelAnimator;
        public CoopThirdPersonRigController ThirdPersonRigController => _thirdPersonRigController;
        public CoopThirdPersonBodyController ThirdPersonBodyController => _thirdPersonBodyController;
        public CoopCameraStackConfigurator CameraStackConfigurator => _cameraStackConfigurator;
        public CoopDualRigVisibilityController DualRigVisibilityController => _dualRigVisibilityController;
        public CoopDualRigFlashlightRouter DualRigFlashlightRouter => _dualRigFlashlightRouter;
        public CoopCharacterVisibilityController CharacterVisibilityController => _characterVisibilityController;
        public GameObject CurrentThirdPersonWeapon => _spawnedThirdPersonWeaponGo;
        public WeaponSocketAuthoring ActiveWeaponSockets => _activeWeaponSockets;
        public bool IsLocalViewModelVisible => _localViewModelVisible;
        public Transform VisualCameraRoot => _visualCameraRoot;
        public CoopPlayerPredictionController PredictionController => _predictionController;
        public CoopPlayerAnimatorDriver AnimatorDriver => _animatorDriver;
        public CoopCombatActionStateCoordinator CombatCoordinator => _combatCoordinator;
        public CoopGaitCadenceDriver GaitCadenceDriver => _gaitCadenceDriver;
        public CoopFirstPersonCameraBob FirstPersonCameraBob => _cameraBob;
        public CoopPhysicalCrosshairController PhysicalCrosshairController => _physicalCrosshair;
        public CoopPlayerDamageFeedbackBridge DamageFeedbackBridge => _damageFeedbackBridge;
        public CoopDamageHapticsDriver DamageHapticsDriver => _damageHapticsDriver;
        public CoopDamageAudioController DamageAudioController => _damageAudioController;
        public CoopAudioDuckingDriver AudioDuckingDriver => _audioDuckingDriver;
        public CoopMuzzleStrobeController MuzzleStrobeController => _muzzleStrobeController;
        public CoopFlashlightFlickerController FlashlightFlickerController => _flashlightFlickerController;
        public CoopHitConfirmationAudio HitConfirmationAudio => _hitConfirmationAudio;
        public CoopTacticalShoveController TacticalShoveController => _tacticalShoveController;
        public CoopActiveReloadController ActiveReloadController => _activeReloadController;
        public CoopLowAmmoAcousticCue LowAmmoAcousticCue => _lowAmmoAcousticCue;
        public float TacticalShoveReadiness01 => _tacticalShoveController != null
            ? _tacticalShoveController.NormalizedReadiness
            : (MeleeCooldownRemaining <= 0f ? 1f : 0f);
        public bool IsLocalShooterOwner => EvaluateLocalShooterOwnership();
        public event Action<bool, bool> OnLocalShooterHitConfirmed;
        public float WalkSpeed => _walkSpeed;
        public float SprintMultiplier => _sprintMultiplier;
        public float Gravity => _gravity;
        public float JumpHeight => _jumpHeight;
        public Vector3 ExternalKnockbackVelocity => _externalKnockbackVelocity;
        public Camera ViewCamera => _playerCamera;
        public Transform EyeTransform => _playerCamera != null ? _playerCamera.transform : transform;
        public float LookPitchDeg => _pitchDeg;
        public int NoiseDecoyCharges => _match?.GetLocalLedger()?.NoiseDecoyCharges ?? 0;
        public CoopCrowbarSwingPresenter CrowbarPresenter => _crowbarPresenter;
        public CoopHitmarkerPresenter HitmarkerPresenter => _hitmarkerPresenter;
        public CoopStaminaDomain Stamina => _stamina;
        public CoopQuickMeleeState QuickMeleeState => _quickMeleeState;
        public MeleeStrikeResult LastMeleeResult { get; private set; }
        public float MeleeCooldownRemaining => _quickMeleeState.CooldownRemaining;
        public float CameraPunchPitch => _cameraPunchPitch;
        public float CameraPunchPitchDegrees => _cameraPunchPitch;
        public float CameraPunchRoll => _cameraPunchRoll;
        public string ActiveEffectiveWeaponId => _isQaCrowbarPreviewActive
            ? BalanceCatalog.QuickMeleeWeaponId
            : (Loadout?.ActiveSlot?.Spec?.Id.Value ?? string.Empty);
        public bool IsQaCrowbarPreviewActive => _isQaCrowbarPreviewActive;
        public GameObject CurrentViewModel => _currentViewModel;
        public CoopWeaponViewModelRig ActiveViewModelRig => _activeViewModelRig;
        public Transform ActiveMuzzleSocket => _activeViewModelRig != null ? _activeViewModelRig.MuzzleSocket : null;
        public Transform ActiveEjectionPort => _activeViewModelRig != null ? _activeViewModelRig.EjectionPort : null;
        public float BaseFovDegrees => _baseFovDegrees;
        public CoopThirdPersonCameraController ThirdPersonCameraController => _thirdPersonCameraController;
        public bool IsThirdPersonCameraActive => _thirdPersonCameraController != null
            ? _thirdPersonCameraController.IsThirdPersonCameraControllingPose
            : (_dualRigVisibilityController != null && _dualRigVisibilityController.IsThirdPersonPresentationActive);
        public bool IsThirdPersonCombatLocked => IsAiming
            || _thirdPersonCombatFaceTimer > 0f
            || IsQuickMeleeSwinging
            || (_match != null && _match.GetLocalLedger() != null && _match.GetLocalLedger().IsDowned);
        public bool IsThirdPersonFreeRoamActive => false;
        public bool IsDowned => _match != null && (_match.GetLocalLedger()?.IsDowned ?? false);
        public Transform CameraPitchPivot => _cameraPitchPivot;
        public Transform HeadBobPivot => _cameraBobPivot;
        public float CurrentEyeHeightLocalY => _cameraPitchPivot != null
            ? _cameraPitchPivot.localPosition.y
            : (_playerCamera != null ? _playerCamera.transform.localPosition.y : StandingEyeHeightMeters);
        public float CurrentAdsAmount => _weaponGrip != null ? _weaponGrip.AdsAmount : (IsAiming ? 1f : 0f);
        public float HorizontalSpeedMps => Mathf.Sqrt(
            _lastHorizontalVelocity.x * _lastHorizontalVelocity.x +
            _lastHorizontalVelocity.z * _lastHorizontalVelocity.z);
        public bool IsGrounded => _cc == null || _cc.isGrounded;
        private float ActiveAdsZoomMultiplier => _activeViewModelRig != null ? _activeViewModelRig.AdsZoomMultiplier : 0.78f;

        private readonly CoopStaminaDomain _stamina = new CoopStaminaDomain();
        private readonly CoopTacticalSlideLocomotion _slideLocomotion = new CoopTacticalSlideLocomotion();
        private readonly CoopQuickMeleeState _quickMeleeState = new CoopQuickMeleeState();
        private readonly CoyoteJumpDomain _coyoteJump = new CoyoteJumpDomain();
        private byte _fireCycleCounter;
        private byte _meleeComboToggle;
        private bool _wasBandagingFor3P;
        private bool _wasDeadFor3P;
        private bool _socialSubscribed;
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
        private GameObject _spawnedFirstPersonArmsGo;
        private GameObject _spawnedThirdPersonBodyGo;
        private GameObject _spawnedThirdPersonWeaponGo;
        private WeaponSocketAuthoring _activeWeaponSockets;
        private bool _localViewModelVisible = true;
        private bool _wasReloadingFor3P;
        private bool _hasDualRigSnapshot;
        private bool _lastDualRigOwner;
        private bool _lastDualRigDead;
        private bool _lastDualRigFlashlight;
        private bool _lastDualRigThirdPersonDebug;
#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
#endif
        private Material _viewModelMat;
        private Material _viewModelBodyMat;

        private float _pitchDeg;
        private float _verticalVelocity;
        private float _fireCooldown;
        private float _swapCooldownRemaining;
        private float _decoyThrowCooldown;
        private float _lethalThrowCooldown;
        private float _perkDrinkTimer;
        private float _recoilOffset;
        private float _cameraPunchPitch;
        private float _cameraPunchRoll;
        private float _cameraPunchFovKick;
        private bool _wasSprintingForGrip;
        private bool _wasGroundedForGrip = true;
        private float _preLandVerticalVelocity;
        private Vector3 _lastFallbackImpactPoint;
        private int _shotTickCounter;
        private uint _shotSequence;
        private bool _fallbackIsReloading;
        private bool _externalQuickMeleeInputActive;
        private bool _tertiaryConsumedThisFrame;
        private float _fallbackMaxHealth = 100f;
        private float _fallbackCurrentHealth = 100f;
        private float _fallbackCurrentArmor;
        private bool _fallbackIsBleeding;
        private Vector3 _lastHorizontalVelocity;
        private Vector2 _lastLookDelta;
        private Vector3 _externalKnockbackVelocity;
        private float _bleedDamageAccumulator;
        private bool _latchedJumpInput;
        private bool _isSpectating;
        private bool _wasDownedLastFrame;
        private bool _hasSavedPreDownedSlot;
        private int _preDownedSlotIndex;
        private WeaponSlotState _downedFallbackPistol;
        private bool _usingDownedFallbackPistol;
        private CoopPriorityAudioDirector _priorityAudioDirector;
        private CoopFootstepAudioPresenter _footstepPresenter;
        private CoopWeaponAudioPresenter _weaponAudioPresenter;
        private CoopPlayerHealthController _healthController;
        private CoopAmmoModProcessor _ammoModProcessor;
        private CoopArcDisruptorWeapon _arcDisruptorWeapon;
        private CoopChainArcVfx _chainArcVfx;
        private CoopInteractionSensor _interactionSensor;
        private CoopOverclockUiOverlay _overclockOverlay;
        private CombatActionFrameResult _combatFrameResult;
        private Transform _cameraPitchPivot;
        private Transform _cameraBobPivot;
        private CoopWeaponSocketProfile _activeFpWeaponSocketProfile;
        private CoopThirdPersonCameraController _thirdPersonCameraController;
        private bool _isThirdPersonOrbitActive;
        private float _thirdPersonCombatFaceTimer;
        private bool _wasThirdPersonOrbitMode;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static readonly string[] QaCalibrationWeaponCycle =
        {
            "wpn_m9_9mm",
            "wpn_m870_pump",
            "wpn_arc_disruptor",
            BalanceCatalog.QuickMeleeWeaponId
        };
        private int _qaWeaponCycleIndex;
#endif
        private bool _isQaCrowbarPreviewActive;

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
            if (_viewModelCameraSetup == null) _viewModelCameraSetup = GetComponent<CoopViewModelCameraSetup>();
            PurgeAnyLegacyFleshArms();
            if (_firstPersonAnimationRigDriver == null) _firstPersonAnimationRigDriver = GetComponentInChildren<CoopFirstPersonAnimationRigDriver>(true);
            if (_proceduralViewModelAnimator == null) _proceduralViewModelAnimator = GetComponent<CoopProceduralViewModelAnimator>();
            if (_thirdPersonRigController == null) _thirdPersonRigController = GetComponentInChildren<CoopThirdPersonRigController>(true);
            if (_thirdPersonBodyController == null) _thirdPersonBodyController = GetComponent<CoopThirdPersonBodyController>();
            if (_thirdPersonCameraController == null) _thirdPersonCameraController = GetComponent<CoopThirdPersonCameraController>();
            if (_cameraStackConfigurator == null) _cameraStackConfigurator = GetComponent<CoopCameraStackConfigurator>();
            if (_dualRigVisibilityController == null) _dualRigVisibilityController = GetComponent<CoopDualRigVisibilityController>();
            if (_dualRigFlashlightRouter == null) _dualRigFlashlightRouter = GetComponent<CoopDualRigFlashlightRouter>();
            if (_characterVisibilityController == null) _characterVisibilityController = GetComponent<CoopCharacterVisibilityController>();
#if LS_HAS_NGO
            _cachedNetworkObject = GetComponentInParent<NetworkObject>();
#endif
            if (_crowbarPresenter == null) _crowbarPresenter = GetComponent<CoopCrowbarSwingPresenter>();
            if (_hitmarkerPresenter == null)
                _hitmarkerPresenter = GetComponent<CoopHitmarkerPresenter>() ?? GetComponentInChildren<CoopHitmarkerPresenter>();
            _healthController = GetComponent<CoopPlayerHealthController>();
            _ammoModProcessor = GetComponent<CoopAmmoModProcessor>();
            _arcDisruptorWeapon = GetComponent<CoopArcDisruptorWeapon>();
            _chainArcVfx = GetComponent<CoopChainArcVfx>();
            _interactionSensor = GetComponent<CoopInteractionSensor>();
            _overclockOverlay = GetComponent<CoopOverclockUiOverlay>();
            if (_predictionController == null)
                _predictionController = GetComponent<CoopPlayerPredictionController>();
            if (_animatorDriver == null)
                _animatorDriver = GetComponent<CoopPlayerAnimatorDriver>() ?? GetComponentInChildren<CoopPlayerAnimatorDriver>(true);
            if (_combatCoordinator == null)
                _combatCoordinator = GetComponent<CoopCombatActionStateCoordinator>() ?? gameObject.AddComponent<CoopCombatActionStateCoordinator>();
            if (_cameraDynamics == null)
                _cameraDynamics = GetComponent<CoopCameraDynamicsPresenter>() ?? gameObject.AddComponent<CoopCameraDynamicsPresenter>();
            if (_gaitCadenceDriver == null)
                _gaitCadenceDriver = GetComponent<CoopGaitCadenceDriver>();
            if (_cameraBob == null)
                _cameraBob = GetComponentInChildren<CoopFirstPersonCameraBob>(true);
            if (_physicalCrosshair == null)
                _physicalCrosshair = GetComponent<CoopPhysicalCrosshairController>();
            if (_damageHapticsDriver == null)
                _damageHapticsDriver = GetComponent<CoopDamageHapticsDriver>();
            if (_damageFeedbackBridge == null)
                _damageFeedbackBridge = GetComponent<CoopPlayerDamageFeedbackBridge>();
            if (_damageAudioController == null)
                _damageAudioController = GetComponent<CoopDamageAudioController>();
            if (_audioDuckingDriver == null)
                _audioDuckingDriver = GetComponent<CoopAudioDuckingDriver>();
            if (_muzzleStrobeController == null)
                _muzzleStrobeController = GetComponent<CoopMuzzleStrobeController>();
            if (_flashlightFlickerController == null)
                _flashlightFlickerController = GetComponent<CoopFlashlightFlickerController>();
            _footstepPresenter = GetComponent<CoopFootstepAudioPresenter>();
            if (_tacticalFlashlight == null)
                _tacticalFlashlight = GetComponent<CoopTacticalFlashlightController>();
            EnsureExtendedSoldierControllers();
            CacheAudioComponents();

            DiscoverShotFeedbackSinks();
        }

        private void OnDisable()
        {
            _proceduralViewModelAnimator?.ResetAllSprings();
            _gaitCadenceDriver?.ResetGait();
            _cameraBob?.ResetBob();
            _physicalCrosshair?.ResetCrosshairState();
            _damageFeedbackBridge?.ResetFeedbackState();
            _damageHapticsDriver?.StopRumbleImmediate();
            _damageAudioController?.ResetAudioState();
            _audioDuckingDriver?.ResetDucking();
            _muzzleStrobeController?.ResetStrobe();
            _flashlightFlickerController?.ResetFlicker();
            _activeReloadController?.ResetState();
            _firstPersonArmsRig?.DetachWeapon();
            _firstPersonAnimationRigDriver?.ClearWeaponBinding();
            _thirdPersonRigController?.DetachWorldWeapon();
            _thirdPersonBodyController?.ResetPostureAndVisibility();
            _combatCoordinator?.ResetForInterruption();
            _slideLocomotion.Reset();
            _proneController?.ResetState();
            _rollController?.ResetState();
            _turnInPlaceDriver?.ResetState();
            _socialEmoteController?.CancelWheel();
            _socialEmoteController?.CancelActiveEmote();
            _swapAndMiscDriver?.ResetState();
            _idleVariationDriver?.ResetState();
            _coyoteJump.Reset();
            _cameraDynamics?.ResetState();
            _chainArcVfx?.ClearAllActive();
            RestoreThirdPersonDebugOrbitCameraIfActive();
        }

        private void OnDestroy()
        {
            _proceduralViewModelAnimator?.ResetAllSprings();
            _gaitCadenceDriver?.ResetGait();
            _cameraBob?.ResetBob();
            _physicalCrosshair?.ResetCrosshairState();
            _damageFeedbackBridge?.ResetFeedbackState();
            _damageHapticsDriver?.StopRumbleImmediate();
            _damageAudioController?.ResetAudioState();
            _audioDuckingDriver?.ResetDucking();
            _muzzleStrobeController?.ResetStrobe();
            _flashlightFlickerController?.ResetFlicker();
            _activeReloadController?.ResetState();
            _firstPersonArmsRig?.DetachWeapon();
            _firstPersonAnimationRigDriver?.ClearWeaponBinding();
            _thirdPersonRigController?.DetachWorldWeapon();
            _thirdPersonBodyController?.ResetPostureAndVisibility();
            if (_thirdPersonBodyController == null)
            {
                DestroyEditOrPlay(_spawnedThirdPersonWeaponGo);
                DestroyEditOrPlay(_spawnedThirdPersonBodyGo);
            }
            _spawnedThirdPersonWeaponGo = null;
            _spawnedThirdPersonBodyGo = null;
            DestroyEditOrPlay(_spawnedFirstPersonArmsGo);
            _spawnedFirstPersonArmsGo = null;
            DestroyRuntimeMaterial(ref _viewModelBodyMat);
            DestroyRuntimeMaterial(ref _viewModelMat);
        }

        private static void DestroyEditOrPlay(UnityEngine.Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(obj);
            else
                UnityEngine.Object.DestroyImmediate(obj);
        }

        private static void DestroyRuntimeMaterial(ref Material mat)
        {
            if (mat == null)
                return;

            if (Application.isPlaying)
                UnityEngine.Object.Destroy(mat);
            else
                UnityEngine.Object.DestroyImmediate(mat);
            mat = null;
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

        public void SetCrouching(bool crouching)
        {
            IsCrouching = crouching;
            ApplyPostureCapsuleAndEyeHeight(
                downed: false,
                crouching: crouching,
                dt: 0f,
                instant: !Application.isPlaying);
        }

        public void ApplyPostureCapsuleAndEyeHeight(
            bool downed,
            bool crouching,
            float dt,
            bool instant = false,
            bool sliding = false,
            bool prone = false,
            float rollDipOffset = 0f)
        {
            float targetHeight = downed
                ? DownedColliderHeight
                : (sliding ? TacticalMovementDomain.SlideColliderHeight
                : (prone ? PronePostureDomain.ProneColliderHeight
                : (crouching ? CrouchingColliderHeight : StandingColliderHeight)));
            float targetCenterY = targetHeight * 0.5f;
            float baseProneEye = _proneController != null
                ? _proneController.ComputeSafeProneEyeHeight(transform, _cc)
                : PronePostureDomain.ProneEyeHeightMeters;
            float targetEyeY = downed
                ? DownedEyeHeightMeters
                : (sliding ? TacticalMovementDomain.SlideEyeHeightMeters
                : (prone ? baseProneEye
                : (crouching ? CrouchingEyeHeightMeters : StandingEyeHeightMeters)));
            if (rollDipOffset > 0f)
                targetEyeY = Mathf.Max(0.35f, targetEyeY - rollDipOffset);

            if (_cc != null)
            {
                if (instant)
                {
                    if (_cc.center.y < 0.10f && transform.position.y >= 0.80f)
                    {
                        Vector3 pos = transform.position;
                        pos.y = Mathf.Max(0.05f, pos.y - targetCenterY);
                        transform.position = pos;
                    }
                    _cc.height = targetHeight;
                    Vector3 c = _cc.center;
                    c.y = targetCenterY;
                    _cc.center = c;
                }
                else if (!Mathf.Approximately(_cc.height, targetHeight) || !Mathf.Approximately(_cc.center.y, targetCenterY))
                {
                    float capsuleStep = Mathf.Max(0f, dt) * 10f;
                    _cc.height = Mathf.MoveTowards(_cc.height, targetHeight, capsuleStep);
                    Vector3 c = _cc.center;
                    c.y = Mathf.MoveTowards(c.y, targetCenterY, capsuleStep * 0.5f);
                    _cc.center = c;
                }
            }

            Transform eyeHeightTarget = _cameraPitchPivot != null
                ? _cameraPitchPivot
                : (_playerCamera != null ? _playerCamera.transform : null);
            if (eyeHeightTarget != null)
            {
                Vector3 localPos = eyeHeightTarget.localPosition;
                if (instant)
                {
                    if (!Mathf.Approximately(localPos.y, targetEyeY))
                    {
                        localPos.y = targetEyeY;
                        eyeHeightTarget.localPosition = localPos;
                    }
                }
                else if (!Mathf.Approximately(localPos.y, targetEyeY))
                {
                    float eyeSpeed = rollDipOffset > 0f ? Mathf.Max(22f, _eyeHeightLerpSpeed) : _eyeHeightLerpSpeed;
                    float t = 1f - Mathf.Exp(-Mathf.Max(1f, eyeSpeed) * Mathf.Max(0f, dt));
                    float nextY = Mathf.Lerp(localPos.y, targetEyeY, t);
                    if (Mathf.Abs(nextY - targetEyeY) < 0.001f)
                        nextY = targetEyeY;
                    localPos.y = nextY;
                    eyeHeightTarget.localPosition = localPos;
                }
            }
        }

        public void SetFlashlightEnabled(bool enabled)
        {
            if (_tacticalFlashlight != null) _tacticalFlashlight.SetEnabled(enabled);
            else if (_flashlight != null) _flashlight.enabled = enabled;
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

        public void ConfigureVisualCameraRoot(Transform visualCameraRoot)
        {
            _visualCameraRoot = visualCameraRoot;
            _predictionController?.SetVisualCameraRoot(visualCameraRoot);
        }

        public void ConfigurePredictionController(CoopPlayerPredictionController predictionController)
        {
            _predictionController = predictionController;
            if (_predictionController != null)
            {
                Transform camRoot = _visualCameraRoot != null
                    ? _visualCameraRoot
                    : (_playerCamera != null ? _playerCamera.transform : null);
                _predictionController.Configure(this, _cc, camRoot);
            }
        }

        public void ConfigureAnimatorDriver(CoopPlayerAnimatorDriver driver)
        {
            _animatorDriver = driver;
        }

        public CoopMovementTuning BuildMovementTuning()
        {
            return new CoopMovementTuning(
                walkSpeed: _walkSpeed,
                sprintMultiplier: _sprintMultiplier,
                downedSpeed: 1.1f,
                gravity: _gravity,
                jumpHeight: _jumpHeight,
                groundedStickVelocityY: -2.0f,
                arenaHalfExtentMeters: CoopSnapshotCodec.ArenaHalfExtentMeters,
                minY: -32.0f,
                maxY: 48.0f,
                speedhackToleranceMultiplier: 1.05f,
                maxVerticalSpeedDownMps: 40.0f);
        }

        public CoopMovementInputFrame CaptureMovementInputFrame(
            uint tick,
            float fixedDeltaTime,
            bool consumeLatchedJump = true)
        {
            Keyboard kb = Keyboard.current;
            float moveX = kb != null ? ((kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f)) : 0f;
            float moveZ = kb != null ? ((kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f)) : 0f;

            PlayerMatchLedger ledger = _match != null ? _match.GetLocalLedger() : null;
            bool downed = ledger != null && ledger.IsDowned;
            bool hasOverdrive = !downed && ledger != null && ledger.HasPerk(PerkType.Overdrive);
            bool hasPowerSurge = _match != null && _match.IsPowerSurgeActive;
            bool wantsSprint = kb != null && kb.leftShiftKey.isPressed;
            bool wantsJump = _latchedJumpInput || (kb != null && kb.spaceKey.isPressed);
            if (consumeLatchedJump)
                _latchedJumpInput = false;

            CoopMovementInputFlags flags = CoopMovementInputFlags.None;
            if (wantsSprint) flags |= CoopMovementInputFlags.Sprint;
            if (wantsJump) flags |= CoopMovementInputFlags.Jump;
            if (IsAiming) flags |= CoopMovementInputFlags.Aiming;
            if (downed) flags |= CoopMovementInputFlags.Downed;
            if (hasOverdrive) flags |= CoopMovementInputFlags.HasOverdrive;
            if (hasPowerSurge) flags |= CoopMovementInputFlags.HasPowerSurge;
            if (IsBandaging) flags |= CoopMovementInputFlags.IsBandaging;
            if (IsSliding) flags |= CoopMovementInputFlags.IsSliding;

            WeaponSlotState activeSlot = Loadout?.ActiveSlot;
            byte weaponIndex = activeSlot != null ? CoopWeaponIndexMap.ToByte(activeSlot.Spec.Id) : (byte)0;
            OverclockTier overclockTier = activeSlot != null ? activeSlot.OverclockTier : OverclockTier.Tier0;
            byte presentationMeta = CoopMovementInputFrame.PackPresentationMeta(
                weaponIndex,
                overclockTier,
                IsFlashlightOn,
                IsReloading,
                IsCrouching);

            return new CoopMovementInputFrame(
                tick,
                moveX,
                moveZ,
                transform.eulerAngles.y,
                _pitchDeg,
                flags,
                fixedDeltaTime,
                presentationMeta);
        }

        public void SetBaseFovDegrees(float fovDegrees)
        {
            _baseFovDegrees = Mathf.Clamp(fovDegrees, 75f, 105f);
            if (_cameraDynamics != null)
                _cameraDynamics.TickDynamics(0f);
            else
                _viewModelCameraRig?.SyncFov(_baseFovDegrees + _cameraPunchFovKick, CurrentAdsAmount, ActiveAdsZoomMultiplier);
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
            EnsureExtendedSoldierControllers();
            _stamina.Reset();
            _slideLocomotion.Reset();
            _proneController?.ResetState();
            _rollController?.ResetState();
            _turnInPlaceDriver?.ResetState();
            _socialEmoteController?.CancelWheel();
            _socialEmoteController?.CancelActiveEmote();
            _swapAndMiscDriver?.ResetState();
            _idleVariationDriver?.ResetState();
            _coyoteJump.Reset();
            _wasDeadFor3P = false;
            _wasBandagingFor3P = false;
            _quickMeleeState.Reset();
            LastMeleeResult = default;
            _decoyThrowCooldown = 0f;
            _lethalThrowCooldown = 0f;
            _perkDrinkTimer = 0f;
            _tertiaryConsumedThisFrame = false;
            _cameraPunchPitch = 0f;
            _cameraPunchRoll = 0f;
            _cameraPunchFovKick = 0f;
            _lastFallbackImpactPoint = Vector3.zero;

            if (_healthController == null)
                _healthController = GetComponent<CoopPlayerHealthController>() ?? gameObject.AddComponent<CoopPlayerHealthController>();
            _healthController.Initialize(_match, ResolvePriorityAudioDirector(), hasVanguardRig: false);

            if (_ammoModProcessor == null)
                _ammoModProcessor = GetComponent<CoopAmmoModProcessor>() ?? gameObject.AddComponent<CoopAmmoModProcessor>();
            _ammoModProcessor.Configure(_match, this, GetComponent<CoopVfxPoolManager>(), ResolvePriorityAudioDirector());

            if (_chainArcVfx == null)
                _chainArcVfx = GetComponent<CoopChainArcVfx>() ?? CoopChainArcVfx.Instance ?? gameObject.AddComponent<CoopChainArcVfx>();
            _chainArcVfx.SetThemeCatalog(_match != null ? _match.ThemeCatalog : null);

            if (_arcDisruptorWeapon == null)
                _arcDisruptorWeapon = GetComponent<CoopArcDisruptorWeapon>() ?? gameObject.AddComponent<CoopArcDisruptorWeapon>();
            _arcDisruptorWeapon.Configure(_match, _chainArcVfx, _match != null ? _match.WeaponNetworkBridge : null, GetComponent<CoopVfxPoolManager>());

            if (_overclockOverlay == null)
                _overclockOverlay = GetComponent<CoopOverclockUiOverlay>() ?? gameObject.AddComponent<CoopOverclockUiOverlay>();
            _overclockOverlay.Configure(_match, this);

            if (_interactionSensor == null)
                _interactionSensor = GetComponent<CoopInteractionSensor>() ?? gameObject.AddComponent<CoopInteractionSensor>();
            _interactionSensor.Initialize(_match, this, _overclockOverlay);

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
            if (_proceduralViewModelAnimator == null)
                _proceduralViewModelAnimator = GetComponent<CoopProceduralViewModelAnimator>() ?? gameObject.AddComponent<CoopProceduralViewModelAnimator>();
            if (_characterVisibilityController == null)
                _characterVisibilityController = GetComponent<CoopCharacterVisibilityController>() ?? gameObject.AddComponent<CoopCharacterVisibilityController>();

            if (_playerCamera != null)
            {
                if (_viewModelCameraRig == null)
                    _viewModelCameraRig = GetComponent<CoopViewModelCameraRig>() ?? gameObject.AddComponent<CoopViewModelCameraRig>();
                if (_viewModelCameraSetup == null)
                    _viewModelCameraSetup = GetComponent<CoopViewModelCameraSetup>() ?? gameObject.AddComponent<CoopViewModelCameraSetup>();
                _viewModelCameraSetup.Configure(_playerCamera, _baseFovDegrees);
                if (_cameraDynamics == null)
                    _cameraDynamics = GetComponent<CoopCameraDynamicsPresenter>() ?? gameObject.AddComponent<CoopCameraDynamicsPresenter>();
                _cameraDynamics.Configure(this, _playerCamera, _visualCameraRoot, _viewModelCameraRig);

                if (_gaitCadenceDriver == null)
                    _gaitCadenceDriver = GetComponent<CoopGaitCadenceDriver>() ?? gameObject.AddComponent<CoopGaitCadenceDriver>();
                _gaitCadenceDriver.Configure(this);
                _footstepPresenter?.BindGaitDriver(_gaitCadenceDriver);

                EnsureCameraGaitBobPivot();

                if (_physicalCrosshair == null)
                    _physicalCrosshair = GetComponent<CoopPhysicalCrosshairController>() ?? gameObject.AddComponent<CoopPhysicalCrosshairController>();
                _physicalCrosshair.ConfigureCamera(_playerCamera);
            }

            if (_damageHapticsDriver == null)
                _damageHapticsDriver = GetComponent<CoopDamageHapticsDriver>();
            if (_damageHapticsDriver == null)
                _damageHapticsDriver = gameObject.AddComponent<CoopDamageHapticsDriver>();

            if (_damageFeedbackBridge == null)
                _damageFeedbackBridge = GetComponent<CoopPlayerDamageFeedbackBridge>();
            if (_damageFeedbackBridge == null)
                _damageFeedbackBridge = gameObject.AddComponent<CoopPlayerDamageFeedbackBridge>();
            _damageFeedbackBridge.Configure(
                _match != null && _match.ThemeCatalog != null ? _match.ThemeCatalog.DefaultDamageFeedbackProfile : _damageFeedbackBridge.ActiveProfile,
                _cameraBob,
                _proceduralViewModelAnimator,
                _damageHapticsDriver,
                transform);
            _damageFeedbackBridge.ResetFeedbackState();

            if (_damageAudioController == null)
                _damageAudioController = GetComponent<CoopDamageAudioController>();
            if (_damageAudioController == null)
                _damageAudioController = gameObject.AddComponent<CoopDamageAudioController>();
            _damageAudioController.Configure(_damageFeedbackBridge, this);
            _damageAudioController.ResetAudioState();

            if (_audioDuckingDriver == null)
                _audioDuckingDriver = GetComponent<CoopAudioDuckingDriver>();
            if (_muzzleStrobeController == null)
                _muzzleStrobeController = GetComponent<CoopMuzzleStrobeController>();
            if (_flashlightFlickerController == null)
                _flashlightFlickerController = GetComponent<CoopFlashlightFlickerController>();
            if (_audioDuckingDriver == null)
                _audioDuckingDriver = gameObject.AddComponent<CoopAudioDuckingDriver>();
            _audioDuckingDriver.Configure(_damageFeedbackBridge, this, _playerCamera);
            _audioDuckingDriver.ResetDucking();

            if (_muzzleStrobeController == null)
                _muzzleStrobeController = GetComponent<CoopMuzzleStrobeController>();
            if (_muzzleStrobeController == null)
                _muzzleStrobeController = gameObject.AddComponent<CoopMuzzleStrobeController>();
            _muzzleStrobeController.ResetStrobe();

            if (_flashlightFlickerController == null)
                _flashlightFlickerController = GetComponent<CoopFlashlightFlickerController>();
            if (_flashlightFlickerController == null)
                _flashlightFlickerController = gameObject.AddComponent<CoopFlashlightFlickerController>();
            _flashlightFlickerController.Configure(_damageFeedbackBridge, this, _tacticalFlashlight, _flashlight);
            _flashlightFlickerController.ResetFlicker();

            if (_hitConfirmationAudio == null)
                _hitConfirmationAudio = GetComponent<CoopHitConfirmationAudio>();
            if (_hitConfirmationAudio == null)
                _hitConfirmationAudio = gameObject.AddComponent<CoopHitConfirmationAudio>();
            _hitConfirmationAudio.Configure(this);

            if (_tacticalShoveController == null)
                _tacticalShoveController = GetComponent<CoopTacticalShoveController>();
            if (_tacticalShoveController == null)
                _tacticalShoveController = gameObject.AddComponent<CoopTacticalShoveController>();
            _tacticalShoveController.Configure(this, _proceduralViewModelAnimator, _cameraBob);
            _tacticalShoveController.ResetShoveState();

            if (_activeReloadController == null)
                _activeReloadController = GetComponent<CoopActiveReloadController>();
            if (_activeReloadController == null)
                _activeReloadController = gameObject.AddComponent<CoopActiveReloadController>();
            _activeReloadController.Configure(this, _proceduralViewModelAnimator);
            _activeReloadController.ResetState();

            if (_lowAmmoAcousticCue == null)
                _lowAmmoAcousticCue = GetComponent<CoopLowAmmoAcousticCue>();
            if (_lowAmmoAcousticCue == null)
                _lowAmmoAcousticCue = gameObject.AddComponent<CoopLowAmmoAcousticCue>();
            _lowAmmoAcousticCue.Configure(this);

            _localViewModelVisible = EvaluateLocalViewModelOwnership();
            ApplyPostureCapsuleAndEyeHeight(downed: false, crouching: false, dt: 0f, instant: true);

            if (_weaponHolder == null && _playerCamera != null)
            {
                Transform motionPivot = EnsureUnifiedFirstPersonMotionPivot();
                var holder = new GameObject("FP_WeaponMount");
                holder.transform.SetParent(motionPivot != null ? motionPivot : _playerCamera.transform, false);
                holder.transform.localPosition = _hipWeaponPos;
                _weaponHolder = holder.transform;
            }
            else if (_weaponHolder != null && _playerCamera != null)
            {
                EnsureUnifiedFirstPersonMotionPivot();
            }

            EnsureFirstPersonArmsRig();
            EnsureThirdPersonSurvivorRig();
            SetLocalViewModelVisibility(_localViewModelVisible);

            _fallbackMaxHealth = 100f;
            _fallbackCurrentHealth = 100f;
            _fallbackCurrentArmor = 0f;
            _fallbackIsBleeding = false;
            _bleedDamageAccumulator = 0f;
            _latchedJumpInput = false;
            _externalKnockbackVelocity = Vector3.zero;
            _damageFeedbackBridge?.ResetFeedbackState();
            _isSpectating = false;
            if (_thirdPersonBodyController != null)
                _thirdPersonBodyController.IsSpectating = false;
            _wasDownedLastFrame = false;
            _hasSavedPreDownedSlot = false;
            _preDownedSlotIndex = 0;
            _usingDownedFallbackPistol = false;
            IsBeingRevivedByTeammate = false;
            BeingRevivedProgress01 = 0f;
            BeingRevivedBySlot = 0;
            if (_cc != null && !_cc.enabled)
                _cc.enabled = true;
            if (_weaponHolder != null && _weaponHolder.gameObject.activeSelf != _localViewModelVisible)
                _weaponHolder.gameObject.SetActive(_localViewModelVisible);
            if (_predictionController == null)
                _predictionController = GetComponent<CoopPlayerPredictionController>();
            if (_predictionController != null)
            {
                Transform camRoot = _visualCameraRoot != null
                    ? _visualCameraRoot
                    : (_playerCamera != null ? _playerCamera.transform : null);
                _predictionController.Configure(this, _cc, camRoot, _match?.Transport, (byte)Mathf.Clamp(_match != null ? _match.LocalPlayerId.Slot : 1, 1, CoopSnapshotCodec.MaxPlayers));
                _predictionController.BindSnapshotReceiver(_match?.SnapshotReceiver);
            }
            RefreshEquippedViewModel();
            _tacticalFlashlight?.Configure(_playerCamera, this, _flashlight);
            if (_dualRigFlashlightRouter != null)
            {
                Light spot = _flashlight != null
                    ? _flashlight
                    : (_tacticalFlashlight != null ? _tacticalFlashlight.SpotLight : null);
                _dualRigFlashlightRouter.Configure(
                    _tacticalFlashlight,
                    spot,
                    ResolveFpFlashlightSocket(),
                    _thirdPersonBodyController != null ? _thirdPersonBodyController.ActiveWorldWeaponFlashlightSocket : null);
                ApplyDualRigVisibilityNow();
            }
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
                _slideLocomotion.Reset();
                SetCrouching(false);
                _perkDrinkTimer = 0f;
                _overclockOverlay?.Close(restoreCursorLock: false);
                _interactionSensor?.ClearActiveStates();
                _match.UpdateDeadEyeWeakpointHighlights(false);
                _weaponDriverBinder?.SetAiming(false);
                _crowbarPresenter?.CancelSwing(_currentViewModel);
                _combatCoordinator?.ResetForInterruption();
                PlayerMatchLedger endLedger = _match.GetLocalLedger();
                SyncAnimatorDriverState(endLedger, endLedger != null && endLedger.IsDowned);
                return;
            }

            HandleCursorLockToggle();

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            bool dead = ledger != null && ledger.IsDead;
            if (dead)
            {
                if (!_wasDeadFor3P)
                {
                    _wasDeadFor3P = true;
                    _socialEmoteController?.CancelWheel();
                    _socialEmoteController?.CancelActiveEmote();
                    _rollController?.CancelRoll();
                    _proneController?.ResetState();
                    DamageDirectionSector sector = _damageFeedbackBridge != null
                        ? _damageFeedbackBridge.LastBearing.Sector
                        : DamageDirectionSector.Front;
                    byte deathVar = SoldierCombatVariantDomain.ResolveDeathVariant(sector, _shotSequence);
                    _thirdPersonBodyController?.TriggerDeath(deathVar);
                    _animatorDriver?.TriggerDeath(deathVar);
                }
                if (!_isSpectating)
                    EnterSpectatorMode();
                IsReviveInProgress = false;
                IsBeingRevivedByTeammate = false;
                BeingRevivedProgress01 = 0f;
                BeingRevivedBySlot = 0;
                SelfReviveProgress01 = 0f;
                _wasDownedLastFrame = false;
                _combatCoordinator?.ResetForInterruption();
                SyncAnimatorDriverState(ledger, downed: false);
                SyncDualRigVisibilityStateIfDirty(dead: true);
                RestoreThirdPersonDebugOrbitCameraIfActive();
                return;
            }
            else if (_isSpectating)
            {
                ExitSpectatorMode();
            }

            SyncDualRigVisibilityStateIfDirty(dead: false);

            bool downed = ledger != null && ledger.IsDowned;
            if (downed)
            {
                if (!_wasDownedLastFrame)
                {
                    _weaponGrip?.OnWeaponSwapped();
                    _damageFeedbackBridge?.ResetFeedbackState();
                    EnterDownedSidearmState();
                }
                _wasDownedLastFrame = true;
                _perkDrinkTimer = 0f;
                _overclockOverlay?.Close(restoreCursorLock: false);
                _crowbarPresenter?.CancelSwing(_currentViewModel);
                _quickMeleeState.CancelVisual();
            }
            else if (_wasDownedLastFrame)
            {
                _wasDownedLastFrame = false;
                RestoreAfterRevive();
            }

            if (_perkDrinkTimer > 0f)
                _perkDrinkTimer = Mathf.Max(0f, _perkDrinkTimer - Time.deltaTime);

            StepQuickMelee(Time.deltaTime);

            float punchDecay = 1f - Mathf.Exp(-18f * Time.deltaTime);
            _cameraPunchPitch = Mathf.Lerp(_cameraPunchPitch, 0f, punchDecay);
            _cameraPunchRoll = Mathf.Lerp(_cameraPunchRoll, 0f, punchDecay);
            _cameraPunchFovKick = Mathf.Lerp(_cameraPunchFovKick, 0f, punchDecay);
            if (Mathf.Abs(_cameraPunchPitch) < 0.001f) _cameraPunchPitch = 0f;
            if (Mathf.Abs(_cameraPunchRoll) < 0.001f) _cameraPunchRoll = 0f;
            if (Mathf.Abs(_cameraPunchFovKick) < 0.001f) _cameraPunchFovKick = 0f;

            if (HitmarkerTimer > 0f) HitmarkerTimer -= Time.deltaTime;
            if (_thirdPersonCombatFaceTimer > 0f)
                _thirdPersonCombatFaceTimer = Mathf.Max(0f, _thirdPersonCombatFaceTimer - Time.deltaTime);
            if (!downed)
            {
                if (_fireCooldown > 0f) _fireCooldown -= Time.deltaTime;
                if (_swapCooldownRemaining > 0f) _swapCooldownRemaining = Mathf.Max(0f, _swapCooldownRemaining - Time.deltaTime);
                if (_decoyThrowCooldown > 0f) _decoyThrowCooldown = Mathf.Max(0f, _decoyThrowCooldown - Time.deltaTime);
                if (_lethalThrowCooldown > 0f) _lethalThrowCooldown = Mathf.Max(0f, _lethalThrowCooldown - Time.deltaTime);
                UpdateWeaponReload(ledger);
                EvaluateCombatFrame(ledger);
            }
            else _combatFrameResult = default;

            UpdateAimingState(downed);
            _match.UpdateDeadEyeWeakpointHighlights(IsAiming && !downed && ledger != null && ledger.HasPerk(PerkType.DeadEye));
            HandleLookAndMovement();
            UpdateThirdPersonDebugOrbitCamera();
            TickHitmarkerPresenter(ledger, downed);

            if (!downed)
            {
                SelfReviveProgress01 = 0f;
                IsReviveInProgress = false;
                IsBeingRevivedByTeammate = false;
                BeingRevivedProgress01 = 0f;
                BeingRevivedBySlot = 0;
            }
            else
            {
                if (_fireCooldown > 0f) _fireCooldown -= Time.deltaTime;
                HandleDownedSidearmFire(ledger);
                HandleDownedSelfRevive();
                UpdateViewModelPose();
                SyncAnimatorDriverState(ledger, downed);
                return;
            }

            UpdateInteractionProbe();
            TickBandaging(ledger);
            UpdateWeaponActions(ledger);
            UpdateViewModelPose();
            SyncAnimatorDriverState(ledger, downed);
        }

        private void EvaluateCombatFrame(PlayerMatchLedger ledger)
        {
            if (_combatCoordinator == null || Loadout == null) { _combatFrameResult = default; return; }
            WeaponSlotState slot = Loadout.ActiveSlot;
            bool isAuto = slot != null && (slot.Spec.Id.Value == "wpn_compact_45" || slot.Spec.Id.Value == "wpn_ar556_carbine");
            bool blocked = (ledger != null && ledger.IsDead) || IsBandaging || IsDrinkingPerk || (_overclockOverlay != null && _overclockOverlay.IsOpen) || IsSocialWheelOpen;
            CombatActionFrameInput input = CoopCombatActionStateCoordinator.SampleDeviceInput(
                Time.deltaTime, CursorLocked, blocked, IsQuickMeleeSwinging, CanSwapWeapon,
                _stamina.CanSprint, _externalQuickMeleeInputActive, isAuto, _fireCooldown,
                allowOmnidirectionalSprint: false);
            _combatFrameResult = _combatCoordinator.TickCombatStep(
                in input,
                Loadout,
                _weaponGrip,
                _weaponDriver,
                isRolling: IsRolling,
                isSwapping: _swapAndMiscDriver != null && _swapAndMiscDriver.IsSwapping);
            if (_combatFrameResult.CancelReason != WeaponCancelReason.None)
            {
                _thirdPersonBodyController?.CancelReloadAnimation();
                _wasReloadingFor3P = false;
            }
            _fallbackIsReloading = _weaponDriver != null ? _weaponDriver.IsReloading : (Loadout.ActiveSlot != null && Loadout.ActiveSlot.IsReloading);
        }

        private void SyncAnimatorDriverState(PlayerMatchLedger ledger, bool downed)
        {
            if (_animatorDriver == null)
                return;

            WeaponId activeId = Loadout != null && Loadout.ActiveSlot != null
                ? Loadout.ActiveSlot.Spec.Id
                : default;
            var horizVel = new Vec3(_lastHorizontalVelocity.x, 0f, _lastHorizontalVelocity.z);
            bool dead = ledger != null && ledger.IsDead;

            CoopPlayerAnimationState animState = CoopPlayerAnimationMapper.BuildState(
                in horizVel,
                transform.eulerAngles.y,
                _pitchDeg,
                activeId,
                IsAiming,
                IsSprinting,
                IsReloading,
                IsGrounded,
                downed,
                dead,
                IsBleeding,
                isCrouching: IsCrouching,
                referenceRunSpeedMps: _walkSpeed,
                isSliding: IsSliding);
            _animatorDriver.ApplyState(in animState, Time.deltaTime);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
                return;

            IsAiming = false;
            IsSprinting = false;
            _slideLocomotion.Reset();
            _proneController?.ResetState();
            _rollController?.ResetState();
            _socialEmoteController?.CancelWheel();
            _socialEmoteController?.CancelActiveEmote();
            _cameraDynamics?.ResetState();
            _gaitCadenceDriver?.ResetGait();
            _cameraBob?.ResetBob();
            _physicalCrosshair?.ResetCrosshairState();
            _damageFeedbackBridge?.ResetFeedbackState();
            _damageHapticsDriver?.StopRumbleImmediate();
            SetCrouching(false);
            SelfReviveProgress01 = 0f;
            _perkDrinkTimer = 0f;
            _externalKnockbackVelocity = Vector3.zero;
            _decoyThrowCooldown = 0f;
            _lethalThrowCooldown = 0f;
            _lastLookDelta = Vector2.zero;
            _lastHorizontalVelocity = Vector3.zero;
            _latchedJumpInput = false;
            _cameraPunchPitch = 0f;
            _cameraPunchRoll = 0f;
            _cameraPunchFovKick = 0f;
            _match?.UpdateDeadEyeWeakpointHighlights(false);
            _weaponDriverBinder?.SetAiming(false);
            _weaponGrip?.ResetProceduralState();
            _crowbarPresenter?.CancelSwing(_currentViewModel);
            _quickMeleeState.CancelVisual();
            _combatCoordinator?.ResetForInterruption();
        }

        private void UpdateAimingState(bool downed)
        {
            Mouse mouse = Mouse.current;
            bool wantsAim = !downed && (_combatCoordinator != null
                ? _combatFrameResult.ShouldAim
                : (CursorLocked && !IsReloading && !IsQuickMeleeSwinging && !IsBandaging && !IsDrinkingPerk
                    && (_overclockOverlay == null || !_overclockOverlay.IsOpen)
                    && mouse != null && mouse.rightButton.isPressed));
            IsAiming = wantsAim;
            _weaponDriverBinder?.SetAiming(wantsAim);
        }

        private void HandleCursorLockToggle()
        {
            if (CoopMatchSummaryUi.ActiveInstance != null && CoopMatchSummaryUi.ActiveInstance.IsVisible)
                return;

            if (_overclockOverlay != null && (_overclockOverlay.IsOpen || _overclockOverlay.LastClosedFrame == Time.frameCount))
                return;

            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                SetCursorLock(false);
            else if (!CursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                SetCursorLock(true);
        }

        public void SetCursorLock(bool locked)
        {
            CursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleLookAndMovement()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool useThirdPersonOrbit = _dualRigVisibilityController != null
                && _dualRigVisibilityController.IsThirdPersonDebugActive
                && !(_thirdPersonCameraController != null && _thirdPersonCameraController.IsFirstPersonAdsOverrideActive);
            SyncThirdPersonOrbitTransition(useThirdPersonOrbit);

            if (kb == null || _cc == null)
            {
                _lastLookDelta = Vector2.zero;
                _lastHorizontalVelocity = Vector3.zero;
                Transform idlePitchTr = _cameraPitchPivot != null
                    ? _cameraPitchPivot
                    : (_playerCamera != null ? _playerCamera.transform : null);
                if (idlePitchTr != null)
                    idlePitchTr.localRotation = Quaternion.Euler(_pitchDeg + _cameraPunchPitch, 0f, _cameraPunchRoll);
                return;
            }

            if (CursorLocked && mouse != null)
            {
                Vector2 look = mouse.delta.ReadValue();
                _lastLookDelta = look;
                float effectiveSens = GetEffectiveMouseSensitivity();
                if (useThirdPersonOrbit && _thirdPersonCameraController != null)
                    _thirdPersonCameraController.AddOrbitYawDelta(look.x * effectiveSens);
                else
                    transform.Rotate(0f, look.x * effectiveSens, 0f, Space.Self);

                float nextPitch = _pitchDeg - look.y * effectiveSens;
                _pitchDeg = useThirdPersonOrbit && _thirdPersonCameraController != null
                    ? ThirdPersonCameraDomain.ClampPitch(nextPitch, _thirdPersonCameraController.Config)
                    : Mathf.Clamp(nextPitch, -82f, 82f);
            }
            else
            {
                _lastLookDelta = Vector2.zero;
            }

            Transform activePitchTr = _cameraPitchPivot != null
                ? _cameraPitchPivot
                : (_playerCamera != null ? _playerCamera.transform : null);
            float rollCameraTilt = _rollController != null ? _rollController.CameraTiltRollDegrees : 0f;
            float effectivePitch = IsProne
                ? Mathf.Clamp(_pitchDeg, -PronePostureDomain.ProneMaxPitchDegrees, PronePostureDomain.ProneMaxPitchDegrees)
                : _pitchDeg;
            _pitchDeg = effectivePitch;
            if (activePitchTr != null)
                activePitchTr.localRotation = Quaternion.Euler(effectivePitch + _cameraPunchPitch + RollCameraPitchNodDegrees, 0f, _cameraPunchRoll + rollCameraTilt);

            if (_predictionController != null && _predictionController.IsRemoteClientPredictionActive)
            {
                if (kb.spaceKey.wasPressedThisFrame)
                    _latchedJumpInput = true;

                CoopPredictedState predicted = _predictionController.CurrentPredictedState;
                IsSprinting = predicted.IsSprinting;
                if (IsSprinting != _wasSprintingForGrip)
                {
                    _wasSprintingForGrip = IsSprinting;
                    _weaponGrip?.NotifySprintTransition(IsSprinting);
                }
                PlayerMatchLedger remoteLedger = _match != null ? _match.GetLocalLedger() : null;
                bool remoteDowned = remoteLedger != null && remoteLedger.IsDowned;
                IsCrouching = !remoteDowned && !IsSprinting && IsGrounded && kb.leftCtrlKey.isPressed;
                if (_match != null)
                    ApplyPostureCapsuleAndEyeHeight(remoteDowned, IsCrouching, Time.deltaTime, instant: false);
                _lastHorizontalVelocity = new Vector3(predicted.Velocity.X, 0f, predicted.Velocity.Z);
                if (useThirdPersonOrbit && _thirdPersonCameraController != null && !IsRolling)
                {
                    if (ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(
                        transform.eulerAngles.y,
                        _thirdPersonCameraController.CameraYawDegrees,
                        _thirdPersonCameraController.MovementBasisYawDegrees,
                        _thirdPersonCameraController.IsFreeLooking,
                        IsThirdPersonCombatLocked || remoteDowned,
                        IsProne || remoteDowned,
                        out float predTargetYaw,
                        out float predTurnSpeed))
                    {
                        float predNextYaw = ThirdPersonCameraDomain.MoveTowardsAngleDegrees(
                            transform.eulerAngles.y,
                            predTargetYaw,
                            predTurnSpeed * Time.deltaTime);
                        transform.rotation = Quaternion.Euler(0f, predNextYaw, 0f);
                    }
                }
                if (!IsGrounded)
                    _preLandVerticalVelocity = Mathf.Min(_preLandVerticalVelocity, predicted.Velocity.Y);
                else if (!_wasGroundedForGrip)
                {
                    _weaponGrip?.NotifyLandingImpact(_preLandVerticalVelocity);
                    _proceduralViewModelAnimator?.TriggerLandingImpact(_preLandVerticalVelocity);
                    _cameraBob?.TriggerLandingImpact(_preLandVerticalVelocity);
                    _preLandVerticalVelocity = 0f;
                }
                _wasGroundedForGrip = IsGrounded;
                return;
            }

            float moveX = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float moveZ = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            LastLateralInput = moveX;

            Vector3 basisForward = transform.forward;
            Vector3 basisRight = transform.right;
            float moveBasisYaw = transform.eulerAngles.y;
            if (useThirdPersonOrbit && _thirdPersonCameraController != null)
            {
                moveBasisYaw = _thirdPersonCameraController.MovementBasisYawDegrees;
                Quaternion basisRot = Quaternion.Euler(0f, moveBasisYaw, 0f);
                basisForward = basisRot * Vector3.forward;
                basisRight = basisRot * Vector3.right;
            }

            Vector3 wish = basisRight * moveX + basisForward * moveZ;
            if (wish.sqrMagnitude > 1f) wish.Normalize();

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            bool downed = ledger != null && ledger.IsDowned;
            bool hasOverdrive = !downed && ledger != null && ledger.HasPerk(PerkType.Overdrive);
            bool combatLocked = IsThirdPersonCombatLocked || downed;

            if (useThirdPersonOrbit && _thirdPersonCameraController != null)
            {
                if (!IsRolling)
                {
                    if (ThirdPersonCameraDomain.ResolveTacticalThirdPersonBodyOrientation(
                        transform.eulerAngles.y,
                        _thirdPersonCameraController.CameraYawDegrees,
                        moveBasisYaw,
                        _thirdPersonCameraController.IsFreeLooking,
                        combatLocked,
                        IsProne || downed,
                        out float targetBodyYaw,
                        out float turnSpeedDegPerSec))
                    {
                        float nextYaw = ThirdPersonCameraDomain.MoveTowardsAngleDegrees(
                            transform.eulerAngles.y,
                            targetBodyYaw,
                            turnSpeedDegPerSec * Time.deltaTime);
                        transform.rotation = Quaternion.Euler(0f, nextYaw, 0f);
                    }
                }
                else if (_lastHorizontalVelocity.sqrMagnitude > 0.04f)
                {
                    float rollDirYaw = Mathf.Atan2(_lastHorizontalVelocity.x, _lastHorizontalVelocity.z) * Mathf.Rad2Deg;
                    float nextYaw = ThirdPersonCameraDomain.MoveTowardsAngleDegrees(
                        transform.eulerAngles.y,
                        rollDirYaw,
                        720f * Time.deltaTime);
                    transform.rotation = Quaternion.Euler(0f, nextYaw, 0f);
                }
            }

            if (downed && IsProne)
                _proneController?.ResetState();
            if (downed && IsRolling)
                _rollController?.CancelRoll();

            // [Z] Toggle Prone
            if (kb.zKey.wasPressedThisFrame && CursorLocked && _proneController != null)
            {
                if (_proneController.TryToggleProne(
                    transform, _cc, _playerCamera, downed, false, _cc.isGrounded, IsSliding, IsRolling,
                    out bool exitToCrouch))
                {
                    if (_proneController.IsProne)
                    {
                        IsSprinting = false;
                        IsAiming = false;
                        _weaponDriverBinder?.SetAiming(false);
                        _socialEmoteController?.CancelActiveEmote();
                    }
                    else
                    {
                        IsCrouching = exitToCrouch;
                    }
                }
            }

            // [X] Tactical Roll / Dodge
            if (kb.xKey.wasPressedThisFrame && CursorLocked && _rollController != null && !IsProne)
            {
                if (_rollController.TryStartRoll(wish, basisForward, basisRight, _stamina, _cc.isGrounded, downed, false, IsSliding))
                {
                    IsAiming = false;
                    IsSprinting = false;
                    _weaponDriverBinder?.SetAiming(false);
                    InterruptActiveReload();
                    _socialEmoteController?.CancelActiveEmote();
                    _thirdPersonBodyController?.TriggerRoll();
                    _animatorDriver?.TriggerRoll();
                }
            }

            // Jumping or Sprinting out of Prone (with ceiling headroom check)
            if (IsProne && (kb.spaceKey.wasPressedThisFrame || kb.leftShiftKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame))
            {
                if (_proneController != null && _proneController.TryExitProne(transform, _cc, out bool exitToCrouch))
                    IsCrouching = exitToCrouch || kb.leftCtrlKey.isPressed;
            }

            bool fallbackSprintDir = moveZ > 0.2f;
            bool sprinting = !downed && !IsProne && !IsRolling && (_combatCoordinator != null
                ? _combatFrameResult.ShouldSprint
                : (_stamina.CanSprint && kb.leftShiftKey.isPressed && fallbackSprintDir && !IsAiming));
            if (sprinting)
                _socialEmoteController?.CancelActiveEmote();

            float perkMult = (hasOverdrive ? BalanceCatalog.OverdriveMoveSpeedMultiplier : 1f)
                * (!downed && _healthController != null ? _healthController.MoveSpeedMultiplier : 1f)
                * (!downed && _damageFeedbackBridge != null ? _damageFeedbackBridge.GetHitSlowSpeedMultiplier() : 1f);
            bool cancelSlide = kb.spaceKey.wasPressedThisFrame || kb.leftShiftKey.wasPressedThisFrame;
            if (!_cc.isGrounded)
                _preLandVerticalVelocity = Mathf.Min(_preLandVerticalVelocity, _verticalVelocity);
            else if (!_wasGroundedForGrip)
            {
                _weaponGrip?.NotifyLandingImpact(_preLandVerticalVelocity);
                _proceduralViewModelAnimator?.TriggerLandingImpact(_preLandVerticalVelocity);
                if (_cameraBob == null || !_cameraBob.isActiveAndEnabled)
                    _cameraDynamics?.NotifyLandingImpact(_preLandVerticalVelocity);
                _cameraBob?.TriggerLandingImpact(_preLandVerticalVelocity);
                _footstepPresenter?.NotifyLandingImpact(_preLandVerticalVelocity);
                _preLandVerticalVelocity = 0f;
            }

            if (_cc.isGrounded && _verticalVelocity < 0f) _verticalVelocity = -2.0f;
            _verticalVelocity += _gravity * Time.deltaTime;

            bool jumpPressed = !downed && !IsProne && !IsRolling && kb.spaceKey.wasPressedThisFrame;
            _coyoteJump.Step(Time.deltaTime, _cc.isGrounded, jumpPressed);

            if (IsRolling && _rollController != null)
            {
                TacticalRollSnapshot rollSnap = _rollController.StepRoll(Time.deltaTime, _walkSpeed * perkMult, out Vector3 rollVel);
                _lastHorizontalVelocity = rollVel;
                IsSprinting = false;
                IsCrouching = false;
                ApplyPostureCapsuleAndEyeHeight(downed, false, Time.deltaTime, instant: false, sliding: false, prone: false, rollDipOffset: rollSnap.CameraEyeDipOffsetMeters);
                _cc.Move((rollVel + _externalKnockbackVelocity + Vector3.up * _verticalVelocity) * Time.deltaTime);
            }
            else if (IsProne)
            {
                _rollController?.StepRoll(Time.deltaTime, _walkSpeed, out _);
                float proneSpeed = _walkSpeed * PronePostureDomain.ProneMoveSpeedMultiplier * perkMult;
                _lastHorizontalVelocity = wish * proneSpeed;
                IsSprinting = false;
                IsCrouching = false;
                ApplyPostureCapsuleAndEyeHeight(downed, false, Time.deltaTime, instant: false, sliding: false, prone: true);
                _cc.Move((_lastHorizontalVelocity + _externalKnockbackVelocity + Vector3.up * _verticalVelocity) * Time.deltaTime);
            }
            else
            {
                _rollController?.StepRoll(Time.deltaTime, _walkSpeed, out _);
                _slideLocomotion.StepAndMove(
                    this, _cc, Time.deltaTime, downed, _cc.isGrounded, sprinting, kb.leftCtrlKey.isPressed, cancelSlide,
                    wish, _walkSpeed, _sprintMultiplier, perkMult, ref _lastHorizontalVelocity, _verticalVelocity, _externalKnockbackVelocity,
                    _footstepPresenter, out bool resSprint, out bool resCrouch);
                IsSprinting = resSprint;
                IsCrouching = resCrouch;
            }
            if (IsSprinting != _wasSprintingForGrip) { _wasSprintingForGrip = IsSprinting; _weaponGrip?.NotifySprintTransition(IsSprinting); }

            if (!downed && !IsProne && !IsRolling && !IsSliding && _coyoteJump.TryConsumeJump(_cc.isGrounded, HorizontalSpeedMps, out bool isInPlaceHop) && _stamina.TrySpendForJump())
            {
                _verticalVelocity = Mathf.Sqrt(_jumpHeight * -2f * _gravity);
                _animatorDriver?.TriggerJump();
                _thirdPersonBodyController?.TriggerJump(isInPlaceHop);
                _proceduralViewModelAnimator?.TriggerJumpImpulse();
            }

            if (IsThirdPersonCameraActive)
            {
                _turnInPlaceDriver?.ResetState();
                if (_thirdPersonBodyController != null && _thirdPersonBodyController.ThirdPersonBodyRoot != null)
                    _thirdPersonBodyController.ThirdPersonBodyRoot.localRotation = Quaternion.identity;
            }
            else
            {
                _turnInPlaceDriver?.StepTurn(
                    transform.eulerAngles.y,
                    HorizontalSpeedMps,
                    canTurnInPlace: !downed && !IsProne && !IsRolling && !IsSliding && _cc.isGrounded,
                    Time.deltaTime,
                    _thirdPersonBodyController != null ? _thirdPersonBodyController.ThirdPersonBodyRoot : null);
            }

            bool hasPowerSurge = _match != null && _match.IsPowerSurgeActive;
            _stamina.Tick(Time.deltaTime, IsSprinting, hasOverdrive, hasPowerSurge);
            _wasGroundedForGrip = _cc.isGrounded;
            if (_externalKnockbackVelocity.sqrMagnitude > 0.0001f)
                _externalKnockbackVelocity = Vector3.Lerp(_externalKnockbackVelocity, Vector3.zero, Mathf.Min(1f, Time.deltaTime * 8f));
        }

        private void OnControllerColliderHit(ControllerColliderHit hit) => _slideLocomotion.NotifyControllerColliderHit(hit);

        public void StepTacticalSlide(float dt, bool isGrounded, bool isSprinting, bool crouchPressed, bool cancelPressed, Vector3 wishDir, bool downed = false)
        {
            if (_cc == null) _cc = GetComponent<CharacterController>();
            _slideLocomotion.StepAndMove(this, _cc, dt, downed, isGrounded, isSprinting, crouchPressed, cancelPressed, wishDir, _walkSpeed, _sprintMultiplier, 1f, ref _lastHorizontalVelocity, 0f, Vector3.zero, _footstepPresenter, out bool resSprint, out bool resCrouch);
            IsSprinting = resSprint;
            IsCrouching = resCrouch;
        }

        private void UpdateWeaponReload(PlayerMatchLedger ledger)
        {
            if (_activeReloadController != null)
                _activeReloadController.StepReloadFromOwner(Time.deltaTime);

            if (_weaponDriver != null)
            {
                _fallbackIsReloading = _weaponDriver.IsReloading;
                return;
            }

            if (Loadout == null)
                return;

            if (_activeReloadController != null && _activeReloadController.IsFumblePaused)
            {
                _fallbackIsReloading = Loadout.ActiveSlot != null && Loadout.ActiveSlot.IsReloading;
                return;
            }

            bool hasQuickHands = ledger != null && ledger.HasPerk(PerkType.QuickHands);
            Loadout.TickReloadActive(Time.deltaTime, hasQuickHands, out _);
            _fallbackIsReloading = Loadout.ActiveSlot != null && Loadout.ActiveSlot.IsReloading;
        }

        private void UpdateWeaponActions(PlayerMatchLedger ledger)
        {
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;

            bool overlayOpen = _overclockOverlay != null && _overclockOverlay.IsOpen;

            // Flashlight toggle [T] (suppressed when Overclock overlay is open or when [T] consumed an interactable's tertiary prompt)
            if (kb != null && !overlayOpen && !_tertiaryConsumedThisFrame && kb.tKey.wasPressedThisFrame)
            {
                if (_tacticalFlashlight != null) _tacticalFlashlight.TryToggle();
                else if (_flashlight != null) _flashlight.enabled = !_flashlight.enabled;
            }

            bool downedOrDead = ledger != null && (ledger.IsDowned || ledger.IsDead);
            _swapAndMiscDriver?.TickSwap(Time.deltaTime);

            _socialEmoteController?.TickSocial(
                Time.deltaTime,
                CursorLocked,
                isBlocked: overlayOpen || IsRolling || IsSliding || IsReloading || IsQuickMeleeSwinging || IsBandaging || IsDrinkingPerk,
                ResolveActiveSoldierWeaponType(),
                HorizontalSpeedMps,
                IsProne,
                downedOrDead);

            if (_idleVariationDriver != null)
            {
                bool isIntermission = _match != null && _match.Phase == MatchPhase.Intermission;
                bool inCombatAct = IsAiming || IsReloading || IsQuickMeleeSwinging || IsRolling || IsSliding || (_fireCooldown > 0f) || (_socialEmoteController != null && _socialEmoteController.IsEmotePlaying);
                if (_idleVariationDriver.StepIdle(Time.deltaTime, HorizontalSpeedMps, _cc == null || _cc.isGrounded, IsCrouching, IsProne, IsAiming, IsReloading, inCombatAct, downedOrDead, isIntermission))
                    _thirdPersonBodyController?.TriggerIdleBreak();
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (kb != null && !overlayOpen && !downedOrDead
                && (kb.digit6Key.wasPressedThisFrame || kb.numpad6Key.wasPressedThisFrame))
            {
                CycleQaWeaponForInspection();
            }
#endif

            // Lethal Equipment Throw [G (outside Intermission skip frame) / 3 / Gamepad RB]
            bool gAllowed = kb != null
                && kb.gKey.wasPressedThisFrame
                && (_match == null || (_match.Phase != MatchPhase.Intermission && _match.LastIntermissionSkipFrame != Time.frameCount));
            bool throwLethalPressed = (kb != null && kb.digit3Key.wasPressedThisFrame)
                || gAllowed
                || (gp != null && gp.rightShoulder.wasPressedThisFrame);
            if (throwLethalPressed && CursorLocked && !overlayOpen && !downedOrDead && !IsRolling && _lethalThrowCooldown <= 0f)
            {
                if (LethalCharges <= 0)
                {
                    _lethalThrowCooldown = 0.35f;
                    ResolvePriorityAudioDirector()?.PlayUiDeniedCue();
                }
                else if (TryThrowLethal())
                {
                    _lethalThrowCooldown = 0.35f;
                }
            }

            // Noise Decoy Throw [4 / Gamepad LB]
            bool throwDecoyPressed = (kb != null && kb.digit4Key.wasPressedThisFrame)
                || (gp != null && gp.leftShoulder.wasPressedThisFrame);
            if (throwDecoyPressed && CursorLocked && !overlayOpen && !downedOrDead && !IsRolling && _decoyThrowCooldown <= 0f)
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

            if (IsBandaging || IsDrinkingPerk || overlayOpen || IsRolling || IsSocialWheelOpen)
                return;

            if (_combatFrameResult.ExecuteQuickMelee)
                RequestQuickMelee();

            if (IsQuickMeleeSwinging)
            {
                if (_cameraDynamics == null && _playerCamera != null && _viewModelCameraRig == null && !IsThirdPersonCameraActive)
                    _playerCamera.fieldOfView = Mathf.Lerp(_playerCamera.fieldOfView, 72f + _cameraPunchFovKick, Time.deltaTime * 14f);
                return;
            }

            if (_combatFrameResult.ExecuteSwapSlot)
            {
                _socialEmoteController?.CancelActiveEmote();
                if (_combatFrameResult.SwapTargetSlot >= 0)
                    TrySwitchSlot(_combatFrameResult.SwapTargetSlot);
                else if (Loadout.CycleSlot())
                    OnWeaponSlotChanged();
            }

            if (IsReloading && CursorLocked && !overlayOpen && !downedOrDead && kb != null && kb.rKey.wasPressedThisFrame)
                _activeReloadController?.TryActiveReloadInput(Loadout?.ActiveSlot);

            if (_combatFrameResult.ExecuteReload && !IsReloading && Loadout.CanReloadActive())
            {
                _socialEmoteController?.CancelActiveEmote();
                BeginReload(ledger);
            }

            // ADS [RMB] (state updated pre-movement; re-sync after reload triggers)
            if (IsReloading && IsAiming)
            {
                IsAiming = false;
                _weaponDriverBinder?.SetAiming(false);
            }
            if (IsAiming)
                _socialEmoteController?.CancelActiveEmote();
            if (_cameraDynamics == null && _playerCamera != null && _viewModelCameraRig == null && !IsThirdPersonCameraActive)
            {
                float targetFov = (IsAiming ? 54f : 72f) + _cameraPunchFovKick;
                _playerCamera.fieldOfView = Mathf.Lerp(_playerCamera.fieldOfView, targetFov, Time.deltaTime * 14f);
            }

            // Fire [LMB]
            WeaponSlotState slot = Loadout.ActiveSlot;
            if (slot == null) return;

            if (_combatFrameResult.ExecuteFire)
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

                FireActiveWeapon(slot, ledger);
            }
        }

        private Ray ResolveConvergedActionRay()
        {
            Ray fallbackRay = _playerCamera != null
                ? new Ray(_playerCamera.transform.position, _playerCamera.transform.forward)
                : new Ray(transform.position + Vector3.up * 1.6f, transform.forward);

            if (IsThirdPersonCameraActive && _thirdPersonCameraController != null)
                return _thirdPersonCameraController.ComputeAimConvergedShotRay(fallbackRay.origin, fallbackRay.direction);

            return fallbackRay;
        }

        private Vector3 ResolveActiveShotMuzzlePosition(Vector3 fallbackOrigin)
        {
            if (IsThirdPersonCameraActive && _thirdPersonBodyController != null && _thirdPersonBodyController.ActiveWorldWeaponMuzzle != null)
                return _thirdPersonBodyController.ActiveWorldWeaponMuzzle.position;

            return ActiveMuzzleSocket != null ? ActiveMuzzleSocket.position : fallbackOrigin;
        }

        private void FireActiveWeapon(WeaponSlotState slot, PlayerMatchLedger ledger)
        {
            NotifyThirdPersonCombatAction(0.60f, alignImmediatelyForAction: true);
            Ray centerRay = ResolveConvergedActionRay();

            Vector3 aimDirection = (!IsThirdPersonCameraActive && _physicalCrosshair != null)
                ? _physicalCrosshair.ComputeBlendedAimDirection(centerRay.origin, centerRay.direction, CurrentAdsAmount)
                : centerRay.direction;

            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec ballistics = _catalog.GetBallistics(slot.Spec.Id);
            bool hasDeadEye = ledger != null && ledger.HasPerk(PerkType.DeadEye);
            bool hasHollowPoint = ledger != null && ledger.HasPerk(PerkType.HollowPoint);
            float spreadDeg = ballistics.GetEffectiveSpreadDegrees(IsAiming, hasDeadEye);

            if (_match != null && _match.IsRemoteCoopClient && _match.WeaponNetworkBridge != null)
            {
                if (!Loadout.TryConsumeRound())
                {
                    DispatchWeaponDryFire(slot.Spec.Id);
                    return;
                }

                _match.NotifyPlayerAuditoryEvent(transform.position, 48f, 1.0f, isReload: false);
                float remoteCadence = slot.Spec.Id.Value == "wpn_compact_45" ? 0.085f :
                                      slot.Spec.Id.Value == "wpn_ar556_carbine" ? 0.105f :
                                      slot.Spec.Id.Value == "wpn_m870_pump" ? 0.72f :
                                      slot.Spec.Id.Value == "wpn_357_revolver" ? 0.34f : 0.18f;
                if (ledger != null && ledger.HasPerk(PerkType.Overdrive))
                    remoteCadence *= 0.80f;

                _fireCooldown = remoteCadence;
                Loadout.RecordActiveShotFired(_combatCoordinator != null ? _combatCoordinator.SimulationTime : Time.time, remoteCadence);
                _recoilOffset = 0.09f;
                _shotSequence++;
                NotifyGripShotFired(slot.Spec.Id);
                _socialEmoteController?.CancelActiveEmote();
                byte remoteFireVar = SoldierCombatVariantDomain.ResolveFireVariant(ref _fireCycleCounter);
                _thirdPersonBodyController?.TriggerFire(remoteFireVar);
                _animatorDriver?.TriggerFire(IsAiming);
                _hitmarkerPresenter?.NotifyShotFired(ballistics.RecoilPitchDegrees, spreadDeg, IsAiming);

                Vector3 remoteMuzzle = ResolveActiveShotMuzzlePosition(centerRay.origin);
                Vector3 remoteEnd = centerRay.origin + aimDirection * ballistics.MaxRangeMeters;
                DispatchWeaponFired(
                    slot.Spec.Id,
                    slot.OverclockTier,
                    remoteMuzzle,
                    aimDirection,
                    remoteEnd,
                    ActiveEjectionPort,
                    _shotSequence);

                byte playerSlot = (byte)Mathf.Clamp(
                    _match.Transport != null && _match.Transport.LocalPlayerSlot > 0
                        ? _match.Transport.LocalPlayerSlot
                        : _match.LocalPlayerId.Slot,
                    1,
                    CoopSnapshotCodec.MaxPlayers);
                int clientTick = _match.SnapshotReceiver != null && _match.SnapshotReceiver.LastAcceptedTick > 0u
                    ? unchecked((int)_match.SnapshotReceiver.LastAcceptedTick)
                    : unchecked((int)_match.CurrentServerTick);

                _match.WeaponNetworkBridge.SubmitFireCommand(
                    _shotSequence,
                    playerSlot,
                    clientTick,
                    centerRay.origin,
                    aimDirection,
                    slot.Spec.Id,
                    slot.OverclockTier,
                    slot.AmmoMod,
                    IsAiming,
                    hasDeadEye,
                    hasHollowPoint,
                    ballistics.MaxRangeMeters);
                return;
            }

            if (_weaponDriver != null)
            {
                _shotSequence++;
                if (_weaponDriver.TryFire(_shotSequence, centerRay.origin, aimDirection, out CoopWeaponShotResult shotResult))
                {
                    _match?.NotifyPlayerAuditoryEvent(transform.position, 48f, 1.0f, isReload: false);
                    float driverCadence = BalanceCatalog.GetWeaponFireIntervalSeconds(slot.Spec.Id);
                    if (ledger != null && ledger.HasPerk(PerkType.Overdrive))
                        driverCadence *= 0.80f;

                    _fireCooldown = driverCadence;
                    Loadout.RecordActiveShotFired(_combatCoordinator != null ? _combatCoordinator.SimulationTime : Time.time, driverCadence);
                    _recoilOffset = 0.09f;
                    NotifyGripShotFired(slot.Spec.Id);
                    _socialEmoteController?.CancelActiveEmote();
                    byte driverFireVar = SoldierCombatVariantDomain.ResolveFireVariant(ref _fireCycleCounter);
                    _thirdPersonBodyController?.TriggerFire(driverFireVar);
                    _animatorDriver?.TriggerFire(IsAiming);
                    _hitmarkerPresenter?.NotifyShotFired(ballistics.RecoilPitchDegrees, spreadDeg, IsAiming);

                    if (!(_weaponDriver is ICoopShotFeedbackRegistrar))
                    {
                        Vector3 muzzleOrigin = ResolveActiveShotMuzzlePosition(centerRay.origin);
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

                    if (_match != null &&
                        _match.Transport != null &&
                        _match.Transport.IsHost &&
                        _match.Transport.ConnectedPlayerCount > 1)
                    {
                        byte hostSlot = (byte)Mathf.Clamp(
                            _match.Transport.LocalPlayerSlot > 0 ? _match.Transport.LocalPlayerSlot : _match.LocalPlayerId.Slot,
                            1,
                            CoopSnapshotCodec.MaxPlayers);
                        _match.WeaponNetworkBridge?.BroadcastHostShotVfx(
                            shotResult.ShotId,
                            hostSlot,
                            unchecked((int)_match.CurrentServerTick),
                            centerRay.origin,
                            shotResult.Direction,
                            slot.Spec.Id,
                            slot.OverclockTier,
                            slot.AmmoMod,
                            IsAiming,
                            ballistics.MaxRangeMeters);
                    }

                    if (shotResult.HitTier != CoopHitFeedbackTier.None)
                    {
                        HitFeedbackTier domainTier = shotResult.HitTier.ToDomainTier();
                        LastHitTier = domainTier;
                        HitmarkerTimer = HitFeedbackTierResolver.GetDurationSeconds(domainTier);
                        LastHitWasHeadshot = shotResult.HitZone == HitZoneKind.Head
                            || shotResult.HitZone == HitZoneKind.BossNodule;
                        _hitmarkerPresenter?.NotifyHit(domainTier, LastHitWasHeadshot);
                        NotifyLocalShooterHitConfirmed(domainTier, LastHitWasHeadshot, domainTier == HitFeedbackTier.KillOrDismember);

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

            float cadence = BalanceCatalog.GetWeaponFireIntervalSeconds(slot.Spec.Id);

            if (ledger != null && ledger.HasPerk(PerkType.Overdrive))
                cadence *= 0.80f;

            _fireCooldown = cadence;
            Loadout.RecordActiveShotFired(_combatCoordinator != null ? _combatCoordinator.SimulationTime : Time.time, cadence);
            _recoilOffset = 0.09f;
            _shotSequence++;
            NotifyGripShotFired(slot.Spec.Id);
            _socialEmoteController?.CancelActiveEmote();
            byte fallbackFireVar = SoldierCombatVariantDomain.ResolveFireVariant(ref _fireCycleCounter);
            _thirdPersonBodyController?.TriggerFire(fallbackFireVar);
            _animatorDriver?.TriggerFire(IsAiming);
            _hitmarkerPresenter?.NotifyShotFired(ballistics.RecoilPitchDegrees, spreadDeg, IsAiming);

            int pellets = slot.Spec.Id.Value == "wpn_m870_pump" ? 8 : 1;
            const int safeMask = ~(1 << 2) & ~(1 << 29);

            Vector3 fallbackMuzzle = ResolveActiveShotMuzzlePosition(centerRay.origin);
            Vector3 fallbackEndPoint = centerRay.origin + aimDirection * ballistics.MaxRangeMeters;
            Vector3 fallbackEndNormal = -aimDirection;
            bool fallbackHitEnv = false;
            HitFeedbackTier bestFallbackTier = HitFeedbackTier.None;
            HitZoneKind bestFallbackZone = HitZoneKind.Torso;
            Vector3 bestFallbackPoint = fallbackEndPoint;
            Vector3 bestFallbackNormal = fallbackEndNormal;
            int bestFallbackSp = 0;
            bool anyFallbackKilled = false;

            CoopZombieAgent fallbackArcPrimary = null;
            Vector3 fallbackArcHitPoint = fallbackEndPoint;

            for (int p = 0; p < pellets; p++)
            {
                Vector3 dir = aimDirection;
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
                        float zoneMult = (hitbox.Agent.Archetype == ZombieArchetype.ArmoredRiot && (zone == HitZoneKind.ArmorVest || zone == HitZoneKind.Torso))
                            ? BalanceCatalog.ComputeArmoredTorsoDamageMultiplier(!isArmorDeflect, hasHollowPoint)
                            : CoopDismembermentState.GetZoneDamageMultiplier(zone, isArmorDeflect);
                        HitZoneKind feedbackZone = (hitbox.Agent.Archetype == ZombieArchetype.ArmoredRiot && zone == HitZoneKind.ArmorVest && !isArmorDeflect)
                            ? HitZoneKind.Torso
                            : zone;
                        int dmg = Mathf.Max(1, Mathf.RoundToInt((baseDmg * zoneMult) / pellets));

                        AmmoModType directMod = (slot.AmmoMod == AmmoModType.CryoSlow && _ammoModProcessor != null)
                            ? AmmoModType.None
                            : slot.AmmoMod;
                        bool killed = hitbox.Agent.ApplyDamage(dmg, feedbackZone, headshot, directMod, this, hit.point, dir, out DismemberHitOutcome outcome);
                        if (fallbackArcPrimary == null &&
                            string.Equals(slot.Spec.Id.Value, BalanceCatalog.ArcDisruptorWeaponId, StringComparison.Ordinal))
                        {
                            fallbackArcPrimary = hitbox.Agent;
                            fallbackArcHitPoint = hit.point;
                        }
                        if (killed)
                            anyFallbackKilled = true;
                        if (slot.AmmoMod != AmmoModType.None && _ammoModProcessor != null)
                            _ammoModProcessor.OnZombieHit(slot.AmmoMod, hitbox.Agent, dmg, Time.time);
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
                    CoopBallisticProjectilePool.Instance?.EmitFallbackEnvironmentHit(
                        _shotSequence,
                        p,
                        pellets,
                        slot.Spec.Id,
                        slot.OverclockTier,
                        slot.AmmoMod,
                        fallbackMuzzle,
                        dir,
                        in hit);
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
                aimDirection,
                fallbackEndPoint,
                ActiveEjectionPort,
                _shotSequence);

            if (fallbackArcPrimary != null)
                NotifyArcDisruptorPrimaryHit(fallbackArcPrimary, fallbackMuzzle, fallbackArcHitPoint, slot.OverclockTier, _shotSequence);

            if (_match != null &&
                _match.Transport != null &&
                _match.Transport.IsHost &&
                _match.Transport.ConnectedPlayerCount > 1)
            {
                byte hostSlot = (byte)Mathf.Clamp(
                    _match.Transport.LocalPlayerSlot > 0 ? _match.Transport.LocalPlayerSlot : _match.LocalPlayerId.Slot,
                    1,
                    CoopSnapshotCodec.MaxPlayers);
                _match.WeaponNetworkBridge?.BroadcastHostShotVfx(
                    _shotSequence,
                    hostSlot,
                    unchecked((int)_match.CurrentServerTick),
                    centerRay.origin,
                    aimDirection,
                    slot.Spec.Id,
                    slot.OverclockTier,
                    slot.AmmoMod,
                    IsAiming,
                    ballistics.MaxRangeMeters);
            }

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
                NotifyLocalShooterHitConfirmed(
                    bestFallbackTier,
                    LastHitWasHeadshot,
                    anyFallbackKilled || bestFallbackTier == HitFeedbackTier.KillOrDismember);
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

            if (_tacticalShoveController != null && !_tacticalShoveController.IsReady)
            {
                _feedbackSink?.OnQuickMeleeRejected(insufficientStamina: false);
                return false;
            }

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
            NotifyThirdPersonCombatAction(0.50f, alignImmediatelyForAction: true);

            _recoilOffset = -0.14f;
            _cameraPunchPitch = -1.2f;
            _cameraPunchRoll = -2.4f;
            _weaponGrip?.NotifyMeleeImpulse();
            _proceduralViewModelAnimator?.TriggerMeleeStrike();
            _thirdPersonRigController?.TriggerMelee();
            _socialEmoteController?.CancelActiveEmote();
            byte meleeVar = SoldierCombatVariantDomain.ResolveMeleeVariant(
                ResolveActiveSoldierWeaponType(),
                IsSprinting,
                _tacticalShoveController != null,
                ref _meleeComboToggle);
            _thirdPersonBodyController?.TriggerMelee(meleeVar);
            _animatorDriver?.TriggerQuickMelee();
            _crowbarPresenter?.BeginSwing(CoopQuickMeleeState.VisualSwingSeconds, _currentViewModel);

            Vector3 eyeOrigin = ResolveMeleeOrigin();
            Vector3 eyeDir = ResolveMeleeDirection(eyeOrigin);
            if (_tacticalShoveController != null)
                _tacticalShoveController.TryExecuteShove(transform.position, eyeDir, triggerViewModelAnimation: false);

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

        private Vector3 ResolveMeleeOrigin()
        {
            if (IsThirdPersonCameraActive)
            {
                float height = IsProne ? 0.52f : (IsCrouching || IsSliding ? 0.98f : 1.45f);
                return transform.position + Vector3.up * height;
            }

            return _playerCamera != null
                ? _playerCamera.transform.position
                : transform.position + Vector3.up * 1.45f;
        }

        private Vector3 ResolveMeleeDirection(Vector3 meleeOrigin)
        {
            if (IsThirdPersonCameraActive && _thirdPersonCameraController != null)
            {
                Vector3 toAim = _thirdPersonCameraController.CurrentAimWorldPoint - meleeOrigin;
                if (toAim.sqrMagnitude > 0.04f)
                    return toAim.normalized;
                if (_thirdPersonCameraController.CurrentAimDirection.sqrMagnitude > 0.04f)
                    return _thirdPersonCameraController.CurrentAimDirection;
            }

            return _playerCamera != null
                ? _playerCamera.transform.forward
                : transform.forward;
        }

        private void PerformQuickMelee()
        {
            Vector3 eyeOrigin = ResolveMeleeOrigin();
            Vector3 eyeDir = ResolveMeleeDirection(eyeOrigin);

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
                NotifyLocalShooterHitConfirmed(meleeTier, false, result.IsKill || meleeTier == HitFeedbackTier.KillOrDismember);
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
            HitZoneKind nearestZone = HitZoneKind.Torso;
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
                    nearestZone = (hitbox != null && (hitbox.Zone == HitZoneKind.Head || hitbox.Zone == HitZoneKind.BossNodule))
                        ? hitbox.Zone
                        : HitZoneKind.Torso;
                }
            }

            if (nearestAgent == null)
            {
                for (int i = 0; i < shoveCount; i++)
                    _fallbackShoveTargets[i] = null;
                return false;
            }

            if (nearestZone != HitZoneKind.Head && nearestZone != HitZoneKind.BossNodule)
            {
                if (Vector3.Distance(nearestPoint, nearestAgent.HeadWorldCenter) <= 0.42f
                    || (nearestAgent.IsCrawler && forward.y < -0.20f))
                {
                    nearestZone = HitZoneKind.Head;
                }
            }

            _lastFallbackImpactPoint = nearestPoint;
            ushort zombieId = unchecked((ushort)(nearestAgent.EntityId != 0
                ? nearestAgent.EntityId
                : RuntimeHelpers.GetHashCode(nearestAgent)));
            bool killed = nearestAgent.ApplyMeleeDamage(damage, this, staggerSeconds, forward, nearestZone);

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
                if (_fallbackIsReloading)
                    _animatorDriver?.TriggerReload();
                return;
            }

            if (Loadout.BeginOrResumeReloadActive(hasQuickHands))
            {
                _fallbackIsReloading = true;
                _animatorDriver?.TriggerReload();
                _activeReloadController?.NotifyReloadStarted(Loadout.ActiveSlot, hasQuickHands);
            }
        }

        private void InterruptActiveReload()
        {
            if (_weaponDriver != null)
                _weaponDriver.InterruptReloadForAction();
            else
                Loadout?.InterruptReloadActive();
            _activeReloadController?.ResetState();
            _fallbackIsReloading = false;
            _thirdPersonBodyController?.CancelReloadAnimation();
            _wasReloadingFor3P = false;
        }

        public bool TrySwitchSlot(int idx)
        {
            if (!CanSwapWeapon || Loadout == null)
                return false;
            _isQaCrowbarPreviewActive = false;
            if (Loadout.SwitchSlot(idx))
            {
                OnWeaponSlotChanged();
                return true;
            }
            return false;
        }

        private void OnWeaponSlotChanged()
        {
            _isQaCrowbarPreviewActive = false;
            _swapCooldownRemaining = CoopWeaponLoadout.GetEffectiveSwapSeconds(_match?.GetLocalLedger());
            _fallbackIsReloading = false;
            _activeReloadController?.ResetState();
            _thirdPersonBodyController?.CancelReloadAnimation();
            _wasReloadingFor3P = false;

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
            if (_swapAndMiscDriver != null)
                _swapAndMiscDriver.NotifyWeaponSwap(ResolveActiveSoldierWeaponType(), IsProne, _swapCooldownRemaining);
            else
                _animatorDriver?.TriggerWeaponSwap();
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

            Transform probeTransform = (IsThirdPersonCameraActive && _thirdPersonCameraController != null && _thirdPersonCameraController.InteractionProbeTransform != null)
                ? _thirdPersonCameraController.InteractionProbeTransform
                : _playerCamera.transform;

            if (_interactionSensor != null)
            {
                bool wasOverlayOpen = _overclockOverlay != null && _overclockOverlay.IsOpen;
                _interactionSensor.TickProbe(probeTransform, Time.deltaTime, allowInputExecution: !wasOverlayOpen);
                ActivePrompt = _interactionSensor.PrimaryPrompt;
                SecondaryPrompt = _interactionSensor.SecondaryPrompt;
                TertiaryPrompt = _interactionSensor.TertiaryPrompt;
                _tertiaryConsumedThisFrame = _interactionSensor.TertiaryConsumedThisFrame;

                if (wasOverlayOpen && _overclockOverlay != null && _overclockOverlay.IsOpen &&
                    Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                {
                    _overclockOverlay.Close(restoreCursorLock: true);
                }
                return;
            }

            Ray ray = new Ray(probeTransform.position, probeTransform.forward);
            const int safeMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
            if (!Physics.Raycast(ray, out RaycastHit hit, BalanceCatalog.StationInteractRangeMeters, safeMask, QueryTriggerInteraction.Collide))
                return;

            CoopInteractable interactable = hit.collider.GetComponentInParent<CoopInteractable>();
            if (interactable == null) return;

            ActivePrompt = interactable.GetPrompt(_match, this);
            SecondaryPrompt = interactable.GetSecondaryPrompt(_match, this);
            TertiaryPrompt = interactable.GetTertiaryPrompt(_match, this);

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (interactable is CoopBarricadeWindow)
            {
                if (kb.fKey.wasPressedThisFrame)
                    interactable.TryInteract(_match, this);
            }
            else
            {
                if (kb.eKey.wasPressedThisFrame)
                    interactable.TryInteract(_match, this);
                else if (kb.hKey.wasPressedThisFrame && !IsBleeding)
                    interactable.TrySecondaryInteract(_match, this);
                else if (kb.tKey.wasPressedThisFrame && !string.IsNullOrEmpty(TertiaryPrompt))
                {
                    _tertiaryConsumedThisFrame = true;
                    if (!interactable.TryTertiaryInteract(_match, this))
                        ResolvePriorityAudioDirector()?.PlayUiDeniedCue();
                }
            }
        }

        private void TickBandaging(PlayerMatchLedger ledger)
        {
            if (_healthController == null)
                return;

            bool downedOrDead = ledger != null && (ledger.IsDowned || ledger.IsDead);
            bool secondaryConsumed = _interactionSensor != null && _interactionSensor.SecondaryConsumedByStationThisFrame;
            Keyboard kb = Keyboard.current;
            bool holdBandage = !secondaryConsumed && kb != null && kb.hKey.isPressed;
            _healthController.TickBandage(Time.deltaTime, holdBandage, IsSprinting, downedOrDead, out _);
            if (_healthController.IsBandaging)
            {
                if (!_wasBandagingFor3P)
                {
                    _wasBandagingFor3P = true;
                    _socialEmoteController?.CancelActiveEmote();
                    _swapAndMiscDriver?.TriggerHealOrReviveMisc(IsProne);
                }
                IsAiming = false;
                _weaponDriverBinder?.SetAiming(false);
                if (IsReloading)
                    InterruptActiveReload();
            }
            else
            {
                _wasBandagingFor3P = false;
            }
        }

        private void HandleDownedSelfRevive()
        {
            PlayerMatchLedger ledger = _match != null ? _match.GetLocalLedger() : null;
            int charges = ledger != null ? ledger.SelfReviveCharges : 0;
            bool hasCharges = charges > 0;
            bool isSolo = _match != null && _match.IsSoloMatch;

            int localSlot = _match != null ? _match.LocalPlayerId.Slot : 1;
            CoopReviveNetworkController reviveNet = _match != null ? _match.ReviveNetworkController : null;
            bool teammateReviving = false;
            float netProgress = 0f;
            int reviverSlot = 0;
            if (reviveNet != null && reviveNet.TryGetSlotState(localSlot, out CoopPlayerVitalReplicatedSlot vitalSnap))
            {
                teammateReviving = vitalSnap.IsBeingRevived && vitalSnap.PrimaryReviverSlot != localSlot;
                netProgress = vitalSnap.ReviveProgress01;
                reviverSlot = vitalSnap.PrimaryReviverSlot;
            }

            IsBeingRevivedByTeammate = teammateReviving;
            BeingRevivedBySlot = reviverSlot;
            BeingRevivedProgress01 = netProgress;

            if (!isSolo && !hasCharges)
            {
                ActivePrompt = teammateReviving
                    ? $"BEING REVIVED BY P{reviverSlot} — BLEEDOUT PAUSED"
                    : "DOWNED — WAITING FOR TEAMMATE REVIVE";
                SecondaryPrompt = string.Empty;
                TertiaryPrompt = string.Empty;
                IsReviveInProgress = teammateReviving;
                SelfReviveProgress01 = 0f;
                return;
            }

            ActivePrompt = hasCharges
                ? $"[HOLD E] Field Self-Revive Injector ({charges} left)"
                : (teammateReviving ? $"BEING REVIVED BY P{reviverSlot} — BLEEDOUT PAUSED" : "DOWNED — NO SELF-REVIVES LEFT");
            SecondaryPrompt = string.Empty;
            TertiaryPrompt = string.Empty;

            Keyboard kb = Keyboard.current;
            bool holdingSelfRevive = hasCharges && kb != null && kb.eKey.isPressed;
            IsReviveInProgress = holdingSelfRevive || teammateReviving;

            if (reviveNet != null)
            {
                reviveNet.SubmitLocalReviveHold(localSlot, holdingSelfRevive);
                SelfReviveProgress01 = holdingSelfRevive || teammateReviving ? netProgress : Mathf.Max(0f, SelfReviveProgress01 - Time.deltaTime);
                return;
            }

            if (holdingSelfRevive)
            {
                float duration = CoopWeaponLoadout.GetEffectiveReviveSeconds(ledger);
                SelfReviveProgress01 += Time.deltaTime / Mathf.Max(0.1f, duration);
                if (SelfReviveProgress01 >= 1f)
                {
                    SelfReviveProgress01 = 0f;
                    IsReviveInProgress = false;
                    _match.TrySelfRevive();
                }
            }
            else
            {
                SelfReviveProgress01 = Mathf.Max(0f, SelfReviveProgress01 - Time.deltaTime);
            }
        }

        private void EnterDownedSidearmState()
        {
            if (Loadout == null)
                return;

            IsAiming = false;
            IsSprinting = false;
            _slideLocomotion.Reset();
            _proneController?.ResetState();
            _rollController?.ResetState();
            _socialEmoteController?.CancelWheel();
            _socialEmoteController?.CancelActiveEmote();
            _cameraDynamics?.ResetState();
            _gaitCadenceDriver?.ResetGait();
            _cameraBob?.ResetBob();
            _physicalCrosshair?.ResetCrosshairState();
            _damageFeedbackBridge?.ResetFeedbackState();
            _damageHapticsDriver?.StopRumbleImmediate();
            SetCrouching(false);
            InterruptActiveReload();
            _combatCoordinator?.ResetForInterruption();
            _weaponDriverBinder?.SetAiming(false);

            int m9Index = Loadout.FindSlotIndex(CoopWeaponLoadout.StarterWeaponId);
            if (m9Index >= 0)
            {
                _hasSavedPreDownedSlot = Loadout.ActiveSlotIndex != m9Index;
                _preDownedSlotIndex = Loadout.ActiveSlotIndex;
                _usingDownedFallbackPistol = false;
                if (Loadout.ActiveSlotIndex != m9Index)
                {
                    Loadout.SwitchSlot(m9Index);
                    OnWeaponSlotChanged();
                }
                return;
            }

            _hasSavedPreDownedSlot = true;
            _preDownedSlotIndex = Loadout.ActiveSlotIndex;
            _usingDownedFallbackPistol = true;

            if (_catalog != null && _catalog.Weapons.TryGetValue(CoopWeaponLoadout.StarterWeaponId, out WeaponSpec m9Spec))
            {
                if (_downedFallbackPistol == null)
                    _downedFallbackPistol = new WeaponSlotState(m9Spec);
                _downedFallbackPistol.SetAmmo(15, 45);
            }

            if (_weaponDriver != null)
            {
                _weaponDriver.EquipWeapon(
                    CoopWeaponLoadout.StarterWeaponId,
                    OverclockTier.Tier0,
                    AmmoModType.None,
                    (byte)MechanicalReloadStage.Ready);
            }

            if (_thirdPersonBodyController != null)
            {
                _thirdPersonBodyController.EquipWorldWeapon(CoopWeaponLoadout.StarterWeaponId);
                _spawnedThirdPersonWeaponGo = _thirdPersonBodyController.ActiveWorldWeaponInstance;
                _characterVisibilityController?.RefreshThirdPersonWeaponRenderers(_spawnedThirdPersonWeaponGo);
                _dualRigFlashlightRouter?.UpdateWeaponSockets(
                    ResolveFpFlashlightSocket(),
                    _thirdPersonBodyController.ActiveWorldWeaponFlashlightSocket);
                _dualRigVisibilityController?.NotifyHierarchyChanged();
            }
        }

        private void HandleDownedSidearmFire(PlayerMatchLedger ledger)
        {
            WeaponSlotState pistolSlot = _usingDownedFallbackPistol ? _downedFallbackPistol : Loadout?.ActiveSlot;
            if (pistolSlot == null)
                return;

            Mouse mouse = Mouse.current;
            if (CursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame && _fireCooldown <= 0f)
            {
                if (pistolSlot.AmmoInMag > 0)
                    FireActiveWeapon(pistolSlot, ledger);
                else
                    DispatchWeaponDryFire(pistolSlot.Spec.Id);
            }
        }

        public void EnterSpectatorMode()
        {
            if (_isSpectating)
                return;

            _isSpectating = true;
            if (_thirdPersonBodyController != null)
                _thirdPersonBodyController.IsSpectating = true;
            ApplyDualRigVisibilityNow();
            _wasDownedLastFrame = false;
            _usingDownedFallbackPistol = false;
            IsAiming = false;
            IsSprinting = false;
            _slideLocomotion.Reset();
            _proneController?.ResetState();
            _rollController?.ResetState();
            _socialEmoteController?.CancelWheel();
            _socialEmoteController?.CancelActiveEmote();
            _cameraDynamics?.ResetState();
            _gaitCadenceDriver?.ResetGait();
            _cameraBob?.ResetBob();
            _physicalCrosshair?.ResetCrosshairState();
            _damageFeedbackBridge?.ResetFeedbackState();
            _damageHapticsDriver?.StopRumbleImmediate();
            _damageAudioController?.ResetAudioState();
            _audioDuckingDriver?.ResetDucking();
            _muzzleStrobeController?.ResetStrobe();
            _flashlightFlickerController?.ResetFlicker();
            _activeReloadController?.ResetState();
            SetCrouching(false);
            ActivePrompt = string.Empty;
            SecondaryPrompt = string.Empty;
            TertiaryPrompt = string.Empty;
            _perkDrinkTimer = 0f;
            _overclockOverlay?.Close(restoreCursorLock: false);
            _interactionSensor?.ClearActiveStates();
            _weaponDriverBinder?.SetAiming(false);
            _crowbarPresenter?.CancelSwing(_currentViewModel);
            _quickMeleeState.CancelVisual();
            if (_flashlight != null)
                _flashlight.enabled = false;
            if (_weaponHolder != null)
                _weaponHolder.gameObject.SetActive(false);
            if (_cc != null)
                _cc.enabled = false;
        }

        public void ExitSpectatorMode()
        {
            if (!_isSpectating)
                return;

            _isSpectating = false;
            if (_thirdPersonBodyController != null)
                _thirdPersonBodyController.IsSpectating = false;
            ApplyDualRigVisibilityNow();
            if (_weaponHolder != null)
                _weaponHolder.gameObject.SetActive(true);
            if (_cc != null)
                _cc.enabled = true;
        }

        public void ExitSpectatorAndRespawn(Vector3 spawnPosition)
        {
            ExitSpectatorMode();

            if (_cc != null)
            {
                _cc.enabled = false;
                transform.position = spawnPosition;
                _cc.enabled = true;
            }
            else
            {
                transform.position = spawnPosition;
            }

            if (Loadout != null && _catalog != null)
            {
                Loadout.ResetToStarter(
                    _catalog,
                    CoopReviveDomain.IntermissionRespawnM9AmmoInMag,
                    CoopReviveDomain.IntermissionRespawnM9ReserveAmmo);
            }

            _hasSavedPreDownedSlot = false;
            _preDownedSlotIndex = 0;
            _usingDownedFallbackPistol = false;
            _wasDownedLastFrame = false;
            IsBeingRevivedByTeammate = false;
            BeingRevivedProgress01 = 0f;
            BeingRevivedBySlot = 0;
            SelfReviveProgress01 = 0f;
            IsReviveInProgress = false;

            if (_healthController != null)
            {
                _healthController.Initialize(_match, ResolvePriorityAudioDirector(), hasVanguardRig: false);
            }
            else
            {
                _fallbackMaxHealth = BalanceCatalog.BaseMaxHp;
                _fallbackCurrentHealth = BalanceCatalog.BaseMaxHp;
                _fallbackCurrentArmor = 0f;
                _fallbackIsBleeding = false;
            }

            _bleedDamageAccumulator = 0f;
            _verticalVelocity = 0f;
            _externalKnockbackVelocity = Vector3.zero;
            _damageFeedbackBridge?.ResetFeedbackState();
            _damageAudioController?.ResetAudioState();
            _audioDuckingDriver?.ResetDucking();
            _muzzleStrobeController?.ResetStrobe();
            _flashlightFlickerController?.ResetFlicker();
            _activeReloadController?.ResetState();
            ApplyPostureCapsuleAndEyeHeight(downed: false, crouching: false, dt: 0f, instant: true);
            OnWeaponSlotChanged();

            if (_predictionController != null)
            {
                Transform camRoot = _visualCameraRoot != null
                    ? _visualCameraRoot
                    : (_playerCamera != null ? _playerCamera.transform : null);
                _predictionController.Configure(this, _cc, camRoot, _match?.Transport, (byte)Mathf.Clamp(_match != null ? _match.LocalPlayerId.Slot : 1, 1, CoopSnapshotCodec.MaxPlayers));
                _predictionController.BindSnapshotReceiver(_match?.SnapshotReceiver);
            }
        }

        public void NotifyDamageFeedbackReceived(
            Vector3 attackerWorldPos,
            float rawDamage,
            float armorAbsorbed,
            float healthLost,
            float remainingHealthRatio,
            bool isArmorBreak,
            bool hasValidAttackerPosition = true)
        {
            _damageFeedbackBridge?.ReportAuthoritativeDamage(
                attackerWorldPos,
                rawDamage,
                armorAbsorbed,
                healthLost,
                remainingHealthRatio,
                isArmorBreak,
                hasValidAttackerPosition);

            if (rawDamage > 0f)
            {
                _socialEmoteController?.CancelActiveEmote();
                DamageDirectionSector sector = _damageFeedbackBridge != null
                    ? _damageFeedbackBridge.LastBearing.Sector
                    : DamageDirectionSector.Front;
                byte dir = SoldierCombatVariantDomain.ResolveDamageReactionDir(sector, isArmorBreak, rawDamage < 15f && !isArmorBreak);
                _thirdPersonBodyController?.TriggerHitReact(dir);
            }
        }

        public bool ApplyDamage(int damage)
        {
            if (damage > 0)
            {
                _socialEmoteController?.CancelActiveEmote();
                _animatorDriver?.TriggerHitReact(damage);
                _thirdPersonBodyController?.TriggerHitReact(1);
                _tacticalFlashlight?.TriggerFault(FlashlightFaultKind.MeleeHitJolt);
            }
            if (_healthController != null)
                return _healthController.ApplyDirectDamage(damage);

            _fallbackCurrentHealth = Mathf.Max(0f, _fallbackCurrentHealth - damage);
            return _fallbackCurrentHealth <= 0f;
        }

        public bool TryThrowLethal()
        {
            if (_match == null)
                return false;

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            if (ledger != null && (ledger.IsDowned || ledger.IsDead))
                return false;

            NotifyThirdPersonCombatAction(0.50f, alignImmediatelyForAction: true);
            Ray throwRay = ResolveConvergedActionRay();
            Vector3 forward = throwRay.direction;
            Vector3 origin = IsThirdPersonCameraActive
                ? throwRay.origin + forward * 0.25f
                : (_playerCamera != null
                    ? _playerCamera.transform.position + _playerCamera.transform.forward * 0.45f
                    : transform.position + Vector3.up * 1.5f + transform.forward * 0.45f);

            if (_match.TryThrowLethalEquipment(this, origin, forward * 15f + Vector3.up * 4.5f, out _))
            {
                IsAiming = false;
                _weaponDriverBinder?.SetAiming(false);
                InterruptActiveReload();
                _socialEmoteController?.CancelActiveEmote();
                bool isMolotov = LethalType == LethalEquipmentType.Molotov;
                byte throwVar = SoldierCombatVariantDomain.ResolveThrowVariant(isLethal: true, isMolotov, IsCrouching);
                _thirdPersonBodyController?.TriggerThrowGrenade(throwVar);
                _animatorDriver?.TriggerThrowGrenade();
                return true;
            }
            return false;
        }

        public void BeginPerkDrinkPresentation(PerkType perk)
        {
            _perkDrinkTimer = BalanceCatalog.PerkDrinkDurationSeconds;
            IsAiming = false;
            _weaponDriverBinder?.SetAiming(false);
            if (IsReloading)
                InterruptActiveReload();
            _cameraPunchPitch = -1.6f;
            _cameraPunchRoll = 2.0f;
            _weaponGrip?.NotifyMeleeImpulse();
            _socialEmoteController?.CancelActiveEmote();
            _swapAndMiscDriver?.TriggerRadioOrPerkMisc(IsProne);
            ResolvePriorityAudioDirector()?.PlayPerkDrink(transform.position);
        }

        public bool TryThrowNoiseDecoy()
        {
            if (_match == null)
                return false;

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            if (ledger != null && (ledger.IsDowned || ledger.IsDead))
                return false;

            NotifyThirdPersonCombatAction(0.50f, alignImmediatelyForAction: true);
            Ray throwRay = ResolveConvergedActionRay();
            Vector3 forward = throwRay.direction;
            Vector3 origin = IsThirdPersonCameraActive
                ? throwRay.origin + forward * 0.25f
                : (_playerCamera != null
                    ? _playerCamera.transform.position + _playerCamera.transform.forward * 0.45f
                    : transform.position + Vector3.up * 1.5f + transform.forward * 0.45f);

            if (_match.TryThrowNoiseDecoy(this, origin, forward * 16f + Vector3.up * 4.5f, out _))
            {
                IsAiming = false;
                _weaponDriverBinder?.SetAiming(false);
                InterruptActiveReload();
                _socialEmoteController?.CancelActiveEmote();
                byte throwVar = SoldierCombatVariantDomain.ResolveThrowVariant(isLethal: false, isMolotov: false, IsCrouching);
                _thirdPersonBodyController?.TriggerThrowGrenade(throwVar);
                _animatorDriver?.TriggerThrowGrenade();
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
            NotifyLocalShooterHitConfirmed(
                resolvedTier,
                LastHitWasHeadshot,
                isKill || resolvedTier == HitFeedbackTier.KillOrDismember);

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
            if (_healthController != null)
            {
                _healthController.RegenerateHealth(amount);
                return;
            }
            _fallbackCurrentHealth = Mathf.Min(_fallbackMaxHealth, _fallbackCurrentHealth + amount);
        }

        public void RefreshPerkStats()
        {
            bool vanguard = _match != null && _match.HasPerk(PerkType.VanguardRig);
            if (_healthController != null)
            {
                _healthController.SyncVanguardRig(vanguard);
                return;
            }
            float prevMax = _fallbackMaxHealth;
            _fallbackMaxHealth = vanguard ? BalanceCatalog.VanguardRigMaxHp : BalanceCatalog.BaseMaxHp;
            if (_fallbackMaxHealth > prevMax)
                _fallbackCurrentHealth = Mathf.Min(_fallbackMaxHealth, _fallbackCurrentHealth + (_fallbackMaxHealth - prevMax));
            else
                _fallbackCurrentHealth = Mathf.Min(_fallbackMaxHealth, _fallbackCurrentHealth);
        }

        public void SetArmor(float armorPoints)
        {
            if (_healthController != null)
            {
                _healthController.SetArmor(armorPoints);
                return;
            }
            _fallbackCurrentArmor = Mathf.Clamp(armorPoints, 0f, MaxArmor);
        }

        public void ApplyBleed()
        {
            if (_healthController != null)
            {
                _healthController.ApplyBleed();
                return;
            }
            _fallbackIsBleeding = true;
        }

        public void ClearBleed()
        {
            if (_healthController != null)
            {
                _healthController.ClearBleed();
                return;
            }
            _fallbackIsBleeding = false;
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
            bool vanguard = _match != null && _match.HasPerk(PerkType.VanguardRig);
            if (_healthController != null)
            {
                _healthController.CompleteRevive(vanguard);
            }
            else
            {
                _fallbackMaxHealth = vanguard ? BalanceCatalog.VanguardRigMaxHp : BalanceCatalog.BaseMaxHp;
                _fallbackCurrentHealth = _fallbackMaxHealth;
                _fallbackCurrentArmor = 0f;
                _fallbackIsBleeding = false;
            }
            _bleedDamageAccumulator = 0f;
            _latchedJumpInput = false;
            _externalKnockbackVelocity = Vector3.zero;
            _damageFeedbackBridge?.ResetFeedbackState();
            _damageAudioController?.ResetAudioState();
            _audioDuckingDriver?.ResetDucking();
            _muzzleStrobeController?.ResetStrobe();
            _flashlightFlickerController?.ResetFlicker();
            _activeReloadController?.ResetState();
            _wasDownedLastFrame = false;
            _wasDeadFor3P = false;
            _thirdPersonBodyController?.TriggerRevive();
            _usingDownedFallbackPistol = false;
            IsBeingRevivedByTeammate = false;
            BeingRevivedProgress01 = 0f;
            BeingRevivedBySlot = 0;
            SelfReviveProgress01 = 0f;
            IsReviveInProgress = false;

            if (_hasSavedPreDownedSlot && Loadout != null)
            {
                int restoreSlot = _preDownedSlotIndex;
                _hasSavedPreDownedSlot = false;
                if (Loadout.SwitchSlot(restoreSlot))
                    OnWeaponSlotChanged();
            }
            else if (Loadout?.ActiveSlot != null)
            {
                OnWeaponSlotChanged();
            }

            ApplyPostureCapsuleAndEyeHeight(downed: false, crouching: IsCrouching, dt: 0f, instant: true);
            if (_predictionController == null)
                _predictionController = GetComponent<CoopPlayerPredictionController>();
            if (_predictionController != null)
            {
                Transform camRoot = _visualCameraRoot != null
                    ? _visualCameraRoot
                    : (_playerCamera != null ? _playerCamera.transform : null);
                _predictionController.Configure(this, _cc, camRoot, _match?.Transport, (byte)Mathf.Clamp(_match != null ? _match.LocalPlayerId.Slot : 1, 1, CoopSnapshotCodec.MaxPlayers));
                _predictionController.BindSnapshotReceiver(_match?.SnapshotReceiver);
            }
        }

        public void RefreshEquippedViewModel()
        {
            if (_weaponHolder == null || Loadout?.ActiveSlot == null) return;

            _proceduralViewModelAnimator?.ResetAllSprings();
            _firstPersonArmsRig?.DetachWeapon();
            _firstPersonAnimationRigDriver?.ClearWeaponBinding();
            _thirdPersonRigController?.DetachWorldWeapon();
            _activeWeaponSockets = null;
            _activeFpWeaponSocketProfile = null;

            if (_spawnedThirdPersonWeaponGo != null && _thirdPersonBodyController == null)
                DestroyEditOrPlay(_spawnedThirdPersonWeaponGo);
            _spawnedThirdPersonWeaponGo = null;

            if (_currentViewModel != null)
            {
                _currentViewModel.SetActive(false);
                _currentViewModel.transform.SetParent(null, false);
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(_currentViewModel);
                else
                    UnityEngine.Object.DestroyImmediate(_currentViewModel);
                _currentViewModel = null;
                _activeViewModelRig = null;
            }
            DestroyRuntimeMaterial(ref _viewModelBodyMat);

            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();

            WeaponSpec spec = Loadout.ActiveSlot.Spec;
            WeaponId effectiveWeaponId = _isQaCrowbarPreviewActive
                ? new WeaponId(BalanceCatalog.QuickMeleeWeaponId)
                : spec.Id;
            CoopWeaponGripCatalog gripCatalog = _match?.ThemeCatalog != null
                ? _match.ThemeCatalog.GetWeaponGripCatalog()
                : null;
            WeaponGripProfileData calProfile = gripCatalog != null
                ? gripCatalog.ResolveProfile(effectiveWeaponId.Value)
                : WeaponGripCalibrationDomain.GetDefaultProfile(effectiveWeaponId.Value);

            GameObject prefab = _match?.ThemeCatalog != null ? _match.ThemeCatalog.GetWeaponViewModel(effectiveWeaponId) : null;

            if (prefab != null)
            {
                _currentViewModel = Instantiate(prefab, _weaponHolder, false);
                _currentViewModel.transform.localPosition = Vector3.zero;
                _currentViewModel.transform.localRotation = Quaternion.identity;
            }
            else
            {
                // Crisp Low-Poly procedural weapon silhouette until POLYGON weapon prefabs are registered
                _currentViewModel = new GameObject("VM_" + effectiveWeaponId.Value);
                _currentViewModel.transform.SetParent(_weaponHolder, false);
                _currentViewModel.transform.localPosition = Vector3.zero;
                _currentViewModel.transform.localRotation = Quaternion.identity;

                if (_viewModelMat == null && _match?.ThemeCatalog != null)
                    _viewModelMat = _match.ThemeCatalog.CreateRuntimeLitMaterial(new Color(0.18f, 0.20f, 0.22f), 0.38f);

                bool isWonder = !_isQaCrowbarPreviewActive && spec.IsWonderWeapon;
                Color bodyTint = isWonder
                    ? new Color(0.20f, 0.78f, 0.96f)
                    : (!_isQaCrowbarPreviewActive && Loadout.ActiveSlot.OverclockTier > OverclockTier.Tier0
                        ? new Color(0.70f, 0.28f, 0.88f)
                        : new Color(0.20f, 0.22f, 0.25f));

                if (_match?.ThemeCatalog != null)
                    _viewModelBodyMat = _match.ThemeCatalog.CreateRuntimeLitMaterial(bodyTint, 0.35f);

                Material bodyMat = _viewModelBodyMat != null ? _viewModelBodyMat : _viewModelMat;

                bool isSidearm = effectiveWeaponId.Value == "wpn_m9_9mm" || effectiveWeaponId.Value == "wpn_357_revolver";
                var receiver = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyEditOrPlay(receiver.GetComponent<Collider>());
                receiver.transform.SetParent(_currentViewModel.transform, false);
                receiver.transform.localScale = isSidearm
                    ? new Vector3(0.06f, 0.08f, 0.24f)
                    : new Vector3(0.07f, 0.09f, 0.48f);
                if (bodyMat != null) receiver.GetComponent<Renderer>().sharedMaterial = bodyMat;

                var barrel = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyEditOrPlay(barrel.GetComponent<Collider>());
                barrel.transform.SetParent(_currentViewModel.transform, false);
                barrel.transform.localPosition = new Vector3(0f, 0.02f, 0.24f);
                barrel.transform.localScale = new Vector3(0.035f, 0.035f, 0.22f);
                if (_viewModelMat != null) barrel.GetComponent<Renderer>().sharedMaterial = _viewModelMat;
            }

            CoopWeaponViewModelRig rig = _currentViewModel.GetComponent<CoopWeaponViewModelRig>();
            if (rig == null)
                rig = AttachFallbackRig(_currentViewModel, effectiveWeaponId);

            _activeViewModelRig = rig;
            if (!_currentViewModel.activeSelf)
                _currentViewModel.SetActive(true);
            ApplyActiveFirstPersonLayer(_currentViewModel);
            rig.ApplyOverclockVisual(
                _isQaCrowbarPreviewActive ? OverclockTier.Tier0 : Loadout.ActiveSlot.OverclockTier,
                !_isQaCrowbarPreviewActive && spec.IsWonderWeapon);

            Transform motionPivot = EnsureUnifiedFirstPersonMotionPivot();
            if (_weaponGrip != null)
            {
                _weaponGrip.SetUnifiedMotionPivot(motionPivot);
                _weaponGrip.OnWeaponSwapped();
                WeaponBallisticsSpec ballistics = _catalog.GetBallistics(
                    _isQaCrowbarPreviewActive ? spec.Id : effectiveWeaponId);
                _weaponGrip.BindRig(rig, effectiveWeaponId, ballistics, _weaponHolder);
            }

            EnsureFirstPersonArmsRig();
            EnsureThirdPersonSurvivorRig();
            _activeWeaponSockets = _currentViewModel.GetComponent<WeaponSocketAuthoring>();
            _activeFpWeaponSocketProfile = CoopWeaponSocketProfile.EnsureOnWeapon(
                _currentViewModel,
                effectiveWeaponId.Value,
                recalibrateGripL: true,
                gripCatalog: gripCatalog,
                isThirdPerson: false);
            bool fpArmsVisible = _dualRigVisibilityController != null
                ? _dualRigVisibilityController.CurrentPlan.FpRigActive
                : _localViewModelVisible;

            if (_firstPersonAnimationRigDriver != null)
            {
                _firstPersonAnimationRigDriver.SetGripCatalog(gripCatalog);
                _firstPersonAnimationRigDriver.SetWeaponState(effectiveWeaponId.Value, _activeFpWeaponSocketProfile, _currentViewModel.transform);
                _firstPersonAnimationRigDriver.SetVisible(fpArmsVisible);
            }

            if (_thirdPersonBodyController != null && _thirdPersonBodyController.SpawnedBodyInstance != null)
            {
                _thirdPersonBodyController.RefreshFirstPersonViewModelRenderers(
                    motionPivot != null ? motionPivot : _weaponHolder,
                    null,
                    _firstPersonAnimationRigDriver != null ? _firstPersonAnimationRigDriver.transform : null);
                _thirdPersonBodyController.EquipWorldWeapon(effectiveWeaponId);
                _spawnedThirdPersonWeaponGo = _thirdPersonBodyController.ActiveWorldWeaponInstance;
                _characterVisibilityController?.RefreshThirdPersonWeaponRenderers(_spawnedThirdPersonWeaponGo);
                _dualRigFlashlightRouter?.UpdateWeaponSockets(
                    ResolveFpFlashlightSocket(),
                    _thirdPersonBodyController.ActiveWorldWeaponFlashlightSocket);
            }
            else if (_thirdPersonRigController != null && prefab != null)
            {
                _spawnedThirdPersonWeaponGo = Instantiate(prefab);
                _spawnedThirdPersonWeaponGo.name = "TP_" + spec.Id.Value;
                WeaponSocketAuthoring worldSockets = _spawnedThirdPersonWeaponGo.GetComponent<WeaponSocketAuthoring>();
                _thirdPersonRigController.AttachWorldWeapon(worldSockets);
                _characterVisibilityController?.RefreshThirdPersonWeaponRenderers(_spawnedThirdPersonWeaponGo);
            }

            ViewModelMotionProfile motionProfile = _match?.ThemeCatalog != null
                ? _match.ThemeCatalog.GetViewModelMotionProfile(effectiveWeaponId)
                : null;

            if (_gaitCadenceDriver != null)
            {
                _gaitCadenceDriver.SetActiveProfile(motionProfile);
                _gaitCadenceDriver.ResetGait();
            }

            _cameraBob?.ResetBob();

            if (_proceduralViewModelAnimator != null)
            {
                _proceduralViewModelAnimator.ConfigureBindings(
                    _weaponHolder,
                    _playerCamera != null ? _playerCamera.transform : null,
                    null,
                    _cameraDynamics,
                    motionPivot);
                _proceduralViewModelAnimator.ConfigureGaitDriver(_gaitCadenceDriver);
                _proceduralViewModelAnimator.SetProfile(motionProfile, _activeWeaponSockets);
                _proceduralViewModelAnimator.SetGripCalibrationOverride(in calProfile);
            }

            if (_physicalCrosshair != null)
            {
                Transform muzzle = _activeWeaponSockets != null && _activeWeaponSockets.Muzzle != null
                    ? _activeWeaponSockets.Muzzle
                    : ActiveMuzzleSocket;
                _physicalCrosshair.ConfigureCamera(_playerCamera);
                _physicalCrosshair.SetWeaponMuzzle(muzzle, motionProfile);
                _physicalCrosshair.ResetCrosshairState();
            }

            if (_muzzleStrobeController != null)
            {
                Transform muzzle = _activeWeaponSockets != null && _activeWeaponSockets.Muzzle != null
                    ? _activeWeaponSockets.Muzzle
                    : ActiveMuzzleSocket;
                _muzzleStrobeController.SetMuzzleAnchor(muzzle);
            }

            if (_dualRigVisibilityController != null)
            {
                if ((_dualRigVisibilityController.FpRoot != motionPivot
                     || _dualRigVisibilityController.FpSecondaryRoot == null
                     || _dualRigVisibilityController.FpWeaponMountRoot != _weaponHolder)
                    && _spawnedFirstPersonArmsGo != null)
                {
                    EnsureDualRigIsolationSystems();
                }
                _dualRigFlashlightRouter?.UpdateWeaponSockets(
                    ResolveFpFlashlightSocket(),
                    _thirdPersonBodyController != null ? _thirdPersonBodyController.ActiveWorldWeaponFlashlightSocket : null);
                _dualRigVisibilityController.NotifyHierarchyChanged();
                ApplyDualRigVisibilityNow();
            }
            else
            {
                ApplyActiveFirstPersonLayer(_currentViewModel);
                if (_characterVisibilityController != null)
                {
                    _characterVisibilityController.ConfigureReferences(
                        _firstPersonArmsRig,
                        _viewModelCameraSetup,
                        _viewModelCameraRig,
                        _weaponHolder != null ? _weaponHolder.gameObject : null,
                        _spawnedThirdPersonBodyGo != null ? _spawnedThirdPersonBodyGo.transform : null,
                        _spawnedThirdPersonWeaponGo != null ? _spawnedThirdPersonWeaponGo.transform : null);
                    _characterVisibilityController.ConfigureForLocalOwner(_localViewModelVisible);
                    _thirdPersonBodyController?.ApplyOwnershipVisibility(_localViewModelVisible);
                }
            }
        }

        public void SetLocalViewModelVisibility(bool visible)
        {
            _localViewModelVisible = visible;
            if (_dualRigVisibilityController != null)
            {
                ApplyDualRigVisibilityNow();
            }
            else
            {
                _firstPersonAnimationRigDriver?.SetVisible(visible);
                _firstPersonArmsRig?.SetVisible(visible);
                _viewModelCameraSetup?.SetOverlayActive(visible);
                _viewModelCameraRig?.SetOverlayActive(visible);
                if (_weaponHolder != null && _weaponHolder.gameObject.activeSelf != visible)
                    _weaponHolder.gameObject.SetActive(visible);
                _characterVisibilityController?.ConfigureForLocalOwner(visible);
                _thirdPersonBodyController?.ApplyOwnershipVisibility(visible);
            }
            _gaitCadenceDriver?.ApplyLocalOwnershipGuard();
            _cameraBob?.ApplyLocalOwnershipGuard();
            _physicalCrosshair?.ApplyLocalOwnershipGuard();
        }

        public void EnsureHeadBobHierarchy()
        {
            EnsureCameraGaitBobPivot();
        }

        private void EnsureCameraGaitBobPivot()
        {
            if (_playerCamera == null)
                return;

            Transform camTr = _playerCamera.transform;
            Transform existingParent = camTr.parent;
            bool parentIsBobPivot = existingParent != null
                && (existingParent.name == "HeadBobPivot" || existingParent.name == "CameraGaitBobPivot");

            if (parentIsBobPivot)
            {
                _cameraBobPivot = existingParent;
                if (_cameraBobPivot.name != "HeadBobPivot")
                    _cameraBobPivot.name = "HeadBobPivot";

                if (_cameraBobPivot.parent != null && _cameraBobPivot.parent.name == "CameraPitchPivot")
                {
                    _cameraPitchPivot = _cameraBobPivot.parent;
                }
                else
                {
                    var pitchGo = new GameObject("CameraPitchPivot");
                    Transform rootParent = _cameraBobPivot.parent;
                    pitchGo.transform.SetParent(rootParent, false);
                    Vector3 eyeLocalPos = camTr.localPosition.sqrMagnitude > 0.0001f
                        ? camTr.localPosition
                        : _cameraBobPivot.localPosition;
                    Quaternion eyeLocalRot = camTr.localRotation != Quaternion.identity
                        ? camTr.localRotation
                        : _cameraBobPivot.localRotation;
                    pitchGo.transform.localPosition = eyeLocalPos;
                    pitchGo.transform.localRotation = eyeLocalRot;
                    pitchGo.transform.localScale = Vector3.one;

                    _cameraBobPivot.SetParent(pitchGo.transform, false);
                    _cameraBobPivot.localPosition = Vector3.zero;
                    _cameraBobPivot.localRotation = Quaternion.identity;
                    _cameraBobPivot.localScale = Vector3.one;

                    camTr.localPosition = Vector3.zero;
                    camTr.localRotation = Quaternion.identity;
                    camTr.localScale = Vector3.one;
                    _cameraPitchPivot = pitchGo.transform;
                }
            }
            else
            {
                Transform rootParent = existingParent;
                var pitchGo = new GameObject("CameraPitchPivot");
                pitchGo.transform.SetParent(rootParent, false);
                pitchGo.transform.localPosition = camTr.localPosition;
                pitchGo.transform.localRotation = camTr.localRotation;
                pitchGo.transform.localScale = Vector3.one;

                var bobGo = new GameObject("HeadBobPivot");
                bobGo.transform.SetParent(pitchGo.transform, false);
                bobGo.transform.localPosition = Vector3.zero;
                bobGo.transform.localRotation = Quaternion.identity;
                bobGo.transform.localScale = Vector3.one;

                camTr.SetParent(bobGo.transform, false);
                camTr.localPosition = Vector3.zero;
                camTr.localRotation = Quaternion.identity;
                camTr.localScale = Vector3.one;

                _cameraPitchPivot = pitchGo.transform;
                _cameraBobPivot = bobGo.transform;
            }

            if (_cameraBob == null)
            {
                _cameraBob = _cameraBobPivot.GetComponent<CoopFirstPersonCameraBob>()
                    ?? _cameraBobPivot.gameObject.AddComponent<CoopFirstPersonCameraBob>();
            }
            _cameraBob.Configure(_cameraBobPivot, _gaitCadenceDriver);
        }

        private void EnsureThirdPersonSurvivorRig()
        {
            if (_thirdPersonBodyController == null && !TryGetComponent(out _thirdPersonBodyController))
                _thirdPersonBodyController = gameObject.AddComponent<CoopThirdPersonBodyController>();
            _swapAndMiscDriver?.Configure(_thirdPersonBodyController, _animatorDriver);

            if (_thirdPersonBodyController != null)
            {
                if (_thirdPersonBodyController.SpawnedBodyInstance == null && _match?.ThemeCatalog != null)
                {
                    _thirdPersonBodyController.InitializeBody(
                        _match.ThemeCatalog,
                        _weaponHolder,
                        _firstPersonArmsRig,
                        _viewModelCameraSetup,
                        _viewModelCameraRig,
                        _playerCamera);
                }

                if (_thirdPersonBodyController.SpawnedBodyInstance != null)
                {
                    _spawnedThirdPersonBodyGo = _thirdPersonBodyController.SpawnedBodyInstance;
                    _thirdPersonRigController = _thirdPersonBodyController.LegacyRigController;

                    _characterVisibilityController?.ConfigureReferences(
                        _firstPersonArmsRig,
                        _viewModelCameraSetup,
                        _viewModelCameraRig,
                        _weaponHolder != null ? _weaponHolder.gameObject : null,
                        _thirdPersonBodyController.ThirdPersonBodyRoot != null
                            ? _thirdPersonBodyController.ThirdPersonBodyRoot
                            : _spawnedThirdPersonBodyGo.transform,
                        _spawnedThirdPersonWeaponGo != null ? _spawnedThirdPersonWeaponGo.transform : null);

                    EnsureDualRigIsolationSystems();
                    return;
                }
            }

            EnsureDualRigIsolationSystems();

            if (_thirdPersonRigController != null)
                return;

            GameObject survivorPrefab = _match?.ThemeCatalog != null
                ? _match.ThemeCatalog.GetThirdPersonSurvivorPrefab()
                : null;
            if (survivorPrefab == null)
                return;

            _spawnedThirdPersonBodyGo = Instantiate(survivorPrefab, transform, false);
            _spawnedThirdPersonBodyGo.name = "PF_Survivor_3P_Starter";
            _spawnedThirdPersonBodyGo.transform.localPosition = Vector3.zero;
            _spawnedThirdPersonBodyGo.transform.localRotation = Quaternion.identity;
            _spawnedThirdPersonBodyGo.transform.localScale = Vector3.one;
            _thirdPersonRigController = _spawnedThirdPersonBodyGo.GetComponent<CoopThirdPersonRigController>();

            _characterVisibilityController?.ConfigureReferences(
                _firstPersonArmsRig,
                _viewModelCameraSetup,
                _viewModelCameraRig,
                _weaponHolder != null ? _weaponHolder.gameObject : null,
                _spawnedThirdPersonBodyGo.transform,
                _spawnedThirdPersonWeaponGo != null ? _spawnedThirdPersonWeaponGo.transform : null);
        }

        private void EnsureDualRigIsolationSystems()
        {
            CoopDualRigLayers.EnsureInitialized();
            if (!CoopDualRigLayers.IsValid)
                return;

            bool isOwner = EvaluateLocalViewModelOwnership();

            // Always lock the URP MainCamera + ViewModelCamera stack first so 1P weapons NEVER disappear.
            if (_playerCamera != null)
            {
                if (_cameraStackConfigurator == null && !TryGetComponent(out _cameraStackConfigurator))
                    _cameraStackConfigurator = gameObject.AddComponent<CoopCameraStackConfigurator>();

                Camera overlayCam = _viewModelCameraRig != null ? _viewModelCameraRig.ViewModelCamera : null;
                _cameraStackConfigurator.Configure(
                    _playerCamera,
                    overlayCam,
                    _playerCamera.transform,
                    _baseFovDegrees,
                    isOwner);
            }

            if (_dualRigFlashlightRouter == null && !TryGetComponent(out _dualRigFlashlightRouter))
                _dualRigFlashlightRouter = gameObject.AddComponent<CoopDualRigFlashlightRouter>();

            Light spot = _flashlight != null
                ? _flashlight
                : (_tacticalFlashlight != null ? _tacticalFlashlight.SpotLight : null);
            Transform tpMuzzle = _thirdPersonBodyController != null
                ? _thirdPersonBodyController.ActiveWorldWeaponFlashlightSocket
                : null;
            _dualRigFlashlightRouter.Configure(
                _tacticalFlashlight,
                spot,
                ResolveFpFlashlightSocket(),
                tpMuzzle);

            if (_dualRigVisibilityController == null && !TryGetComponent(out _dualRigVisibilityController))
                _dualRigVisibilityController = gameObject.AddComponent<CoopDualRigVisibilityController>();

            Transform tpRoot = _thirdPersonBodyController != null
                ? _thirdPersonBodyController.ThirdPersonBodyRoot
                : (_spawnedThirdPersonBodyGo != null ? _spawnedThirdPersonBodyGo.transform : null);
            Transform tpShadowOffsetTarget = (_thirdPersonBodyController != null && _thirdPersonBodyController.SpawnedBodyInstance != null)
                ? _thirdPersonBodyController.SpawnedBodyInstance.transform
                : tpRoot;

            Transform fpArmsRoot = _firstPersonAnimationRigDriver != null
                ? _firstPersonAnimationRigDriver.transform
                : (_spawnedFirstPersonArmsGo != null ? _spawnedFirstPersonArmsGo.transform : null);

            _dualRigVisibilityController.Configure(
                _unifiedFirstPersonMotionPivot != null ? _unifiedFirstPersonMotionPivot : _weaponHolder,
                tpRoot,
                _cameraStackConfigurator,
                _dualRigFlashlightRouter,
                tpShadowOffsetTarget,
                fpArmsRoot,
                _weaponHolder);

            _thirdPersonBodyController?.SetExternalDualRigVisibilityManaged(true);
            if (_thirdPersonCameraController == null && !TryGetComponent(out _thirdPersonCameraController))
                _thirdPersonCameraController = gameObject.AddComponent<CoopThirdPersonCameraController>();
            _thirdPersonCameraController.Configure(this, _playerCamera, _thirdPersonBodyController, _dualRigVisibilityController);
            ApplyDualRigVisibilityNow();
        }

        private void SyncDualRigVisibilityStateIfDirty(bool dead)
        {
            if (_dualRigVisibilityController == null)
                return;

            bool isOwner = EvaluateLocalViewModelOwnership();
            bool isDeadOrSpectating = dead || _isSpectating;
            bool isFlashlightOn = IsFlashlightOn;
            bool isThirdPersonDebug = _dualRigVisibilityController.IsThirdPersonDebugActive;

            if (!_hasDualRigSnapshot
                || _lastDualRigOwner != isOwner
                || _lastDualRigDead != isDeadOrSpectating
                || _lastDualRigFlashlight != isFlashlightOn
                || _lastDualRigThirdPersonDebug != isThirdPersonDebug)
            {
                ApplyDualRigVisibilityNow();
            }
        }

        private void ApplyDualRigVisibilityNow()
        {
            if (_dualRigVisibilityController == null)
                return;

            bool isOwner = EvaluateLocalViewModelOwnership();
            bool isDeadOrSpectating = _isSpectating || (_match?.GetLocalLedger()?.IsDead ?? false);
            bool isFlashlightOn = IsFlashlightOn;
            bool isThirdPersonDebug = _dualRigVisibilityController.IsThirdPersonDebugActive;

            _hasDualRigSnapshot = true;
            _lastDualRigOwner = isOwner;
            _lastDualRigDead = isDeadOrSpectating;
            _lastDualRigFlashlight = isFlashlightOn;
            _lastDualRigThirdPersonDebug = isThirdPersonDebug;

            DualRigVisibilityPlan plan = _dualRigVisibilityController.ApplyState(
                isOwner,
                isThirdPersonDebug,
                isDeadOrSpectating,
                isFlashlightOn);

            _physicalCrosshair?.SetThirdPersonMode(IsThirdPersonCameraActive);
            _firstPersonAnimationRigDriver?.SetVisible(plan.FpRigActive);
            if (plan.FpRigActive)
            {
                if (_weaponHolder != null && !_weaponHolder.gameObject.activeSelf)
                    _weaponHolder.gameObject.SetActive(true);
                if (_currentViewModel != null && !IsQuickMeleeSwinging && !_currentViewModel.activeSelf)
                    _currentViewModel.SetActive(true);
                _firstPersonAnimationRigDriver?.SyncTransformsImmediate();
            }
        }

        private Transform ResolveFpFlashlightSocket()
        {
            if (_activeFpWeaponSocketProfile != null && _activeFpWeaponSocketProfile.FlashlightSocket != null)
                return _activeFpWeaponSocketProfile.FlashlightSocket;
            if (_activeWeaponSockets != null && _activeWeaponSockets.Muzzle != null)
                return _activeWeaponSockets.Muzzle;
            if (ActiveMuzzleSocket != null)
                return ActiveMuzzleSocket;
            if (_weaponHolder != null)
                return _weaponHolder;
            return _playerCamera != null ? _playerCamera.transform : transform;
        }

        private void EnsureThirdPersonCameraController()
        {
            if (_thirdPersonCameraController == null && !TryGetComponent(out _thirdPersonCameraController))
                _thirdPersonCameraController = gameObject.AddComponent<CoopThirdPersonCameraController>();
            if (_thirdPersonCameraController != null && _playerCamera != null)
                _thirdPersonCameraController.Configure(this, _playerCamera, _thirdPersonBodyController, _dualRigVisibilityController);
        }

        private void SyncThirdPersonOrbitTransition(bool useThirdPersonOrbit)
        {
            if (useThirdPersonOrbit == _wasThirdPersonOrbitMode)
                return;

            if (useThirdPersonOrbit)
            {
                EnsureThirdPersonCameraController();
                _thirdPersonCameraController?.InitializeOrbitYaw(transform.eulerAngles.y);
                _thirdPersonCombatFaceTimer = 0f;
            }
            else if (_thirdPersonCameraController != null)
            {
                transform.rotation = Quaternion.Euler(0f, _thirdPersonCameraController.CameraYawDegrees, 0f);
                _thirdPersonCombatFaceTimer = 0f;
            }

            _wasThirdPersonOrbitMode = useThirdPersonOrbit;
        }

        public void NotifyThirdPersonCombatAction(float lockDurationSeconds, bool alignImmediatelyForAction)
        {
            if (lockDurationSeconds > _thirdPersonCombatFaceTimer)
                _thirdPersonCombatFaceTimer = lockDurationSeconds;

            if (alignImmediatelyForAction && IsThirdPersonCameraActive && _thirdPersonCameraController != null)
            {
                _thirdPersonCameraController.SetFreeLookState(false);
                float currentYaw = transform.eulerAngles.y;
                float camYaw = _thirdPersonCameraController.CameraYawDegrees;
                float delta = ThirdPersonCameraDomain.DeltaAngleDegrees(currentYaw, camYaw);
                if (Mathf.Abs(delta) > 18f)
                {
                    float immediateStep = Mathf.Abs(delta) - 18f;
                    float nextYaw = ThirdPersonCameraDomain.MoveTowardsAngleDegrees(currentYaw, camYaw, immediateStep);
                    transform.rotation = Quaternion.Euler(0f, nextYaw, 0f);
                }
            }
        }

        private void UpdateThirdPersonDebugOrbitCamera()
        {
            if (_playerCamera == null || _dualRigVisibilityController == null || !_dualRigVisibilityController.IsThirdPersonDebugActive)
            {
                RestoreThirdPersonDebugOrbitCameraIfActive();
                return;
            }

            EnsureThirdPersonCameraController();
            if (_thirdPersonCameraController == null)
                return;

            _thirdPersonCameraController.StepThirdPersonCameraImmediate(Time.deltaTime);
            _isThirdPersonOrbitActive = _thirdPersonCameraController.IsThirdPersonCameraControllingPose;
            _physicalCrosshair?.SetThirdPersonMode(_isThirdPersonOrbitActive);
            _physicalCrosshair?.SetThirdPersonFreeLook(_isThirdPersonOrbitActive && _thirdPersonCameraController.IsFreeLooking);
        }

        private void RestoreThirdPersonDebugOrbitCameraIfActive()
        {
            if (_wasThirdPersonOrbitMode)
                SyncThirdPersonOrbitTransition(false);

            if (_thirdPersonCameraController != null)
                _thirdPersonCameraController.RestoreFirstPersonCameraIfNeeded();
            _isThirdPersonOrbitActive = false;
            _physicalCrosshair?.SetThirdPersonMode(false);
            _physicalCrosshair?.SetThirdPersonFreeLook(false);
        }

        private bool EvaluateLocalShooterOwnership()
        {
#if LS_HAS_NGO
            bool isListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!isListening)
                return true;
            if (_cachedNetworkObject == null)
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
            bool isOwner = _cachedNetworkObject == null || !_cachedNetworkObject.IsSpawned || _cachedNetworkObject.IsOwner;
            return TacticalRigKinematicsDomain.ResolveIsLocalOwner(isListening, isOwner);
#else
            return true;
#endif
        }

        private bool EvaluateLocalViewModelOwnership()
        {
#if LS_HAS_NGO
            bool isListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!isListening)
                return true;
            if (_cachedNetworkObject == null)
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
            bool isOwner = _cachedNetworkObject == null || !_cachedNetworkObject.IsSpawned || _cachedNetworkObject.IsOwner;
            return TacticalRigKinematicsDomain.ResolveIsLocalOwner(isListening, isOwner);
#else
            return _viewModelCameraSetup == null || _viewModelCameraSetup.IsLocalPlayerOwner();
#endif
        }

        private Transform EnsureUnifiedFirstPersonMotionPivot()
        {
            Transform parent = _playerCamera != null ? _playerCamera.transform : transform;
            if (_unifiedFirstPersonMotionPivot == null)
            {
                Transform existing = parent.Find("FP_UnifiedMotionPivot");
                if (existing != null)
                {
                    _unifiedFirstPersonMotionPivot = existing;
                }
                else
                {
                    var pivotGo = new GameObject("FP_UnifiedMotionPivot");
                    _unifiedFirstPersonMotionPivot = pivotGo.transform;
                    _unifiedFirstPersonMotionPivot.SetParent(parent, false);
                    _unifiedFirstPersonMotionPivot.localPosition = Vector3.zero;
                    _unifiedFirstPersonMotionPivot.localRotation = Quaternion.identity;
                    _unifiedFirstPersonMotionPivot.localScale = Vector3.one;
                }
            }

            if (_weaponHolder != null && _weaponHolder.parent != _unifiedFirstPersonMotionPivot)
                _weaponHolder.SetParent(_unifiedFirstPersonMotionPivot, false);

            ApplyActiveFirstPersonLayer(_unifiedFirstPersonMotionPivot.gameObject);
            return _unifiedFirstPersonMotionPivot;
        }

        private void ApplyActiveFirstPersonLayer(GameObject root)
        {
            if (root == null)
                return;

            CoopWeaponViewModelRig.ApplyViewModelLayerRecursive(root);
            if (CoopDualRigLayers.IsValid && (_dualRigVisibilityController != null || _cameraStackConfigurator != null))
                CoopDualRigLayers.ApplyLayerRecursive(root.transform, CoopDualRigLayers.FpViewModelLayer);
        }

        private void PurgeAnyLegacyFleshArms()
        {
            CoopFirstPersonViewModelRig[] legacyRigs = GetComponentsInChildren<CoopFirstPersonViewModelRig>(true);
            for (int i = 0; i < legacyRigs.Length; i++)
            {
                CoopFirstPersonViewModelRig legacy = legacyRigs[i];
                if (legacy != null)
                    DestroyEditOrPlay(legacy.gameObject);
            }

            if (_spawnedFirstPersonArmsGo != null && CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(_spawnedFirstPersonArmsGo))
            {
                DestroyEditOrPlay(_spawnedFirstPersonArmsGo);
                _spawnedFirstPersonArmsGo = null;
            }

            _firstPersonArmsRig = null;
        }

        private void EnsureFirstPersonArmsRig()
        {
            PurgeAnyLegacyFleshArms();
            if (_playerCamera == null)
                return;

            Transform motionPivot = EnsureUnifiedFirstPersonMotionPivot();
            if (_firstPersonAnimationRigDriver != null || _spawnedFirstPersonArmsGo != null)
            {
                if (_spawnedFirstPersonArmsGo != null && _spawnedFirstPersonArmsGo.transform.parent != motionPivot)
                    _spawnedFirstPersonArmsGo.transform.SetParent(motionPivot, false);
                return;
            }

            GameObject armsPrefab = _match?.ThemeCatalog != null
                ? _match.ThemeCatalog.GetFirstPersonArmsPrefab()
                : null;
            if (armsPrefab == null)
                return;

            if (CoopFirstPersonAnimationRigDriver.IsLegacyFleshArmsObject(armsPrefab))
            {
                Debug.LogError(
                    $"[S-CHAR-08.1] Rejected legacy flesh-toned FirstPersonArmsPrefab '{armsPrefab.name}'. " +
                    "Run 'Last Signal/Character Rig/Run Full S-CHAR-08.1 Unified POLYGON Setup' to bind PF_SyntyArms_1P_Starter.");
                return;
            }

            _spawnedFirstPersonArmsGo = Instantiate(armsPrefab, motionPivot, false);
            _spawnedFirstPersonArmsGo.name = "FP_SyntyArmsRoot";
            _firstPersonAnimationRigDriver = _spawnedFirstPersonArmsGo.GetComponent<CoopFirstPersonAnimationRigDriver>();
            if (_firstPersonAnimationRigDriver == null)
                _firstPersonAnimationRigDriver = _spawnedFirstPersonArmsGo.AddComponent<CoopFirstPersonAnimationRigDriver>();
            _firstPersonAnimationRigDriver.InitializeRigIfNeeded();
            ApplyActiveFirstPersonLayer(_spawnedFirstPersonArmsGo);
        }

        public void OnWeaponAcquiredFromStation()
        {
            _isQaCrowbarPreviewActive = false;
            _swapCooldownRemaining = CoopWeaponLoadout.GetEffectiveSwapSeconds(_match?.GetLocalLedger());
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
            if (_swapAndMiscDriver != null)
                _swapAndMiscDriver.NotifyWeaponSwap(ResolveActiveSoldierWeaponType(), IsProne, _swapCooldownRemaining);
            else
                _animatorDriver?.TriggerWeaponSwap();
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

        public void OnMaxAmmoGranted()
        {
            _fallbackIsReloading = false;
            _fireCooldown = 0f;
            if (_weaponDriver != null)
            {
                _weaponDriver.InterruptReloadForAction();
                if (_weaponDriver is ICoopMaxAmmoResettable resettable)
                    resettable.NotifyMaxAmmoGranted();
            }
            else
            {
                Loadout?.InterruptReloadActive();
            }
            _weaponGrip?.ResetProceduralState();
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

            WeaponSocketAuthoring sockets = root.GetComponent<WeaponSocketAuthoring>() ?? root.AddComponent<WeaponSocketAuthoring>();
            var rightGrip = new GameObject("RightHandGrip").transform;
            rightGrip.SetParent(root.transform, false);
            rightGrip.localPosition = isSidearm ? new Vector3(0f, -0.045f, -0.055f) : new Vector3(0f, -0.045f, -0.10f);

            var leftGrip = new GameObject("LeftHandGrip").transform;
            leftGrip.SetParent(root.transform, false);
            leftGrip.localPosition = isSidearm ? new Vector3(-0.015f, -0.050f, -0.035f) : new Vector3(-0.015f, -0.025f, 0.14f);

            var magPivot = new GameObject("MagazinePivot").transform;
            magPivot.SetParent(root.transform, false);
            magPivot.localPosition = isSidearm ? new Vector3(0f, -0.055f, -0.055f) : new Vector3(0f, -0.065f, 0.04f);

            sockets.RightHandGrip = rightGrip;
            sockets.LeftHandGrip = leftGrip;
            sockets.MagazinePivot = magPivot;
            sockets.Muzzle = muzzle;
            sockets.AdsPivot = sight;

            return rig;
        }

        private void NotifyGripShotFired(WeaponId weaponId)
        {
            if (_catalog == null) _catalog = BalanceCatalog.CreateDefaultV2();
            WeaponBallisticsSpec ballistics = _catalog.GetBallistics(weaponId);
            WeaponSpringConfig springCfg = WeaponSpringConfig.GetPresetForWeapon(weaponId);
            float yawSign = (_shotSequence & 1u) == 0u ? 1f : -1f;
            _weaponGrip?.NotifyShotFired(ballistics.RecoilPitchDegrees, yawSign * ballistics.RecoilYawDegrees);
            _proceduralViewModelAnimator?.TriggerFireRecoil();
            _muzzleStrobeController?.TriggerMuzzleStrobe(weaponId);
            _physicalCrosshair?.AddFireSpreadImpulse(ballistics.RecoilPitchDegrees * 2.5f);
            _thirdPersonRigController?.TriggerFire();
            _thirdPersonBodyController?.TriggerFire();

            float aimScale = IsAiming ? 0.55f : 1.0f;
            _cameraPunchPitch = Mathf.Clamp(_cameraPunchPitch - ballistics.RecoilPitchDegrees * springCfg.CameraPunchScale * aimScale, -6.5f, 6.5f);
            _cameraPunchRoll = Mathf.Clamp(_cameraPunchRoll + yawSign * ballistics.RecoilYawDegrees * 0.45f * springCfg.CameraPunchScale * aimScale, -4.0f, 4.0f);
            _cameraPunchFovKick = Mathf.Clamp(_cameraPunchFovKick + 1.2f * springCfg.CameraPunchScale * aimScale, -3.5f, 3.0f);
        }

        private void UpdateViewModelPose()
        {
            if (_weaponHolder == null || !_localViewModelVisible) return;
            bool isThirdPersonPresentation = IsThirdPersonCameraActive;

            if (_weaponGrip != null)
            {
                bool hasDeadEye = _match != null && _match.HasPerk(PerkType.DeadEye);
                bool grounded = _cc == null || _cc.isGrounded;
                WeaponSlotState activeSlot = Loadout?.ActiveSlot;
                MechanicalReloadStage reloadStage = _weaponDriver != null
                    ? (MechanicalReloadStage)_weaponDriver.CurrentReloadStage
                    : (activeSlot != null ? activeSlot.ActiveReloadStage : MechanicalReloadStage.Ready);
                bool isShellByShell = activeSlot != null && activeSlot.IsShellByShell;
                if (_combatCoordinator != null)
                    _weaponGrip.SetSprintOutState(_combatCoordinator.SprintOutProgress01, _combatCoordinator.EffectiveAdsDurationOverride);
                _weaponGrip.SetSlideState(IsSliding);
                _weaponGrip.SetRollState(IsRolling, RollProgress01, _rollController != null ? _rollController.TiltDirectionSign : 1f);

                CoopTacticalAnimationRigDriver tpRigForSprint = _thirdPersonBodyController != null
                    ? _thirdPersonBodyController.TacticalRigDriver
                    : null;
                Vector3 humanSprintPosDelta = tpRigForSprint != null
                    ? tpRigForSprint.CurrentSprintChestPosDeltaLocal
                    : Vector3.zero;
                Vector3 humanSprintEulerDelta = tpRigForSprint != null
                    ? tpRigForSprint.CurrentSprintChestEulerDeltaLocal
                    : Vector3.zero;
                string activeWeaponIdForSprint = activeSlot != null ? activeSlot.Spec.Id.Value : string.Empty;
                _weaponGrip.SetExternalHumanSprintMotion(humanSprintPosDelta, humanSprintEulerDelta);

                _weaponGrip.TickPose(
                    Time.deltaTime,
                    _lastHorizontalVelocity,
                    grounded,
                    IsSprinting,
                    IsAiming,
                    IsReloading || IsBandaging || IsDrinkingPerk,
                    hasDeadEye,
                    _lastLookDelta,
                    reloadStage,
                    ReloadProgress01,
                    isShellByShell);

                GaitStepOutput gaitOut = default;
                if (_gaitCadenceDriver != null && _gaitCadenceDriver.isActiveAndEnabled)
                {
                    gaitOut = _gaitCadenceDriver.StepGait(
                        _lastHorizontalVelocity,
                        transform.forward,
                        transform.right,
                        grounded,
                        IsCrouching,
                        IsSprinting,
                        CurrentAdsAmount,
                        Time.deltaTime);
                    _cameraBob?.ApplyGaitStepOutput(in gaitOut, IsSliding, CurrentAdsAmount);
                }

                if (_proceduralViewModelAnimator != null && _proceduralViewModelAnimator.ActiveProfile != null)
                {
                    _proceduralViewModelAnimator.SetLocomotionState(
                        _lastHorizontalVelocity,
                        transform.right,
                        grounded,
                        IsSprinting,
                        _lastLookDelta);
                    _proceduralViewModelAnimator.SetAdsState(IsAiming && !IsReloading && !IsSprinting);
                    _proceduralViewModelAnimator.SetReloadStage(
                        IsReloading ? (int)reloadStage : 0,
                        IsReloading ? ReloadProgress01 : 0f);
                    if (_gaitCadenceDriver != null && _gaitCadenceDriver.isActiveAndEnabled)
                        _proceduralViewModelAnimator.ApplyGaitStepOutput(in gaitOut);
                    _proceduralViewModelAnimator.SetExternalHumanSprintMotion(
                        humanSprintPosDelta,
                        humanSprintEulerDelta,
                        activeWeaponIdForSprint);
                    _proceduralViewModelAnimator.TickProceduralMotion(Time.deltaTime);
                }
                else
                {
                    _firstPersonArmsRig?.SyncIkTargetsImmediate();
                }

                if (_firstPersonAnimationRigDriver != null)
                {
                    bool isShoving = _quickMeleeState.IsSwingVisualActive;
                    _firstPersonAnimationRigDriver.SetCombatState(
                        CurrentAdsAmount,
                        (FirstPersonReloadStage)reloadStage,
                        IsReloading,
                        isShoving);
                }

                _physicalCrosshair?.SetLocomotionAndAdsState(CurrentAdsAmount, gaitOut.NormalizedSpreadContribution, grounded);

                if (_thirdPersonBodyController != null && _thirdPersonBodyController.SpawnedBodyInstance != null)
                {
                    bool downed3p = _match?.GetLocalLedger()?.IsDowned ?? false;
                    bool dead3p = _match?.GetLocalLedger()?.IsDead ?? false;
                    ThirdPersonStanceFlags flags = ThirdPersonStanceFlags.None;
                    if (IsCrouching) flags |= ThirdPersonStanceFlags.Crouching;
                    if (IsSprinting) flags |= ThirdPersonStanceFlags.Sprinting;
                    if (IsAiming && !downed3p) flags |= ThirdPersonStanceFlags.AimingAds;
                    if (IsReloading) flags |= ThirdPersonStanceFlags.Reloading;
                    if (downed3p) flags |= ThirdPersonStanceFlags.Downed;
                    if (IsProne) flags |= ThirdPersonStanceFlags.Prone;
                    if (IsSliding) flags |= ThirdPersonStanceFlags.Sliding;
                    if (!grounded) flags |= ThirdPersonStanceFlags.Airborne;

                    float effectiveReloadDurationSec = 1.70f;
                    if (activeSlot != null && !activeSlot.IsShellByShell)
                    {
                        bool hasQuickHands = _match?.GetLocalLedger()?.HasPerk(PerkType.QuickHands) ?? false;
                        effectiveReloadDurationSec = activeSlot.GetEffectiveReloadDurationSeconds(hasQuickHands);
                    }

                    _thirdPersonBodyController.SetExtendedAnimatorState(
                        ResolveActiveSoldierWeaponType(),
                        _verticalVelocity,
                        (_turnInPlaceDriver != null && !isThirdPersonPresentation) ? _turnInPlaceDriver.TurnAngleParamDegrees : 0f,
                        IsRolling,
                        IsBleeding || (CurrentHealth < MaxHealth * 0.35f),
                        _idleVariationDriver != null && _idleVariationDriver.IsRelaxedIdle,
                        dead3p,
                        IsReviveInProgress,
                        effectiveReloadDurationSec);

                    _thirdPersonBodyController.StepLocalPosture(
                        _lastHorizontalVelocity,
                        Mathf.Max(1f, _walkSpeed * _sprintMultiplier),
                        _pitchDeg,
                        flags,
                        Time.deltaTime,
                        IsQuickMeleeSwinging,
                        isThirdPersonFreeRoam: false,
                        isThirdPersonCombatStrafe: IsThirdPersonCameraActive && !IsSprinting && !downed3p);

                    if (!_wasReloadingFor3P && IsReloading)
                        _thirdPersonBodyController.TriggerReload();
                    _wasReloadingFor3P = IsReloading;
                }
                else if (_thirdPersonRigController != null)
                {
                    float normSpeed = Mathf.Max(1f, _walkSpeed);
                    float localMoveX = Vector3.Dot(_lastHorizontalVelocity, transform.right) / normSpeed;
                    float localMoveY = Vector3.Dot(_lastHorizontalVelocity, transform.forward) / normSpeed;
                    _thirdPersonRigController.ApplyLocomotion(localMoveX, localMoveY, IsSprinting, IsCrouching, grounded);

                    string wpnId = activeSlot != null ? activeSlot.Spec.Id.Value : string.Empty;
                    int archetype = (wpnId == "wpn_m9_9mm" || wpnId == "wpn_357_revolver")
                        ? 0
                        : (wpnId == "wpn_crowbar_melee" ? 2 : 1);
                    bool downed3p = _match?.GetLocalLedger()?.IsDowned ?? false;
                    _thirdPersonRigController.ApplyUpperBodyState(_pitchDeg, archetype, IsAiming, downed3p, IsReviveInProgress);

                    if (!_wasReloadingFor3P && IsReloading)
                        _thirdPersonRigController.TriggerReload();
                    _wasReloadingFor3P = IsReloading;
                }

                if (_cameraDynamics != null)
                    _cameraDynamics.TickDynamics(Time.deltaTime);
                else if (!isThirdPersonPresentation && _viewModelCameraRig != null)
                    _viewModelCameraRig.SyncFov(_baseFovDegrees + _cameraPunchFovKick, _weaponGrip.AdsAmount, ActiveAdsZoomMultiplier);
                if (!isThirdPersonPresentation && _cameraStackConfigurator != null)
                    _cameraStackConfigurator.SyncFov(_baseFovDegrees + _cameraPunchFovKick, _weaponGrip.AdsAmount, ActiveAdsZoomMultiplier);
                bool shouldShowFp = !isThirdPersonPresentation && _localViewModelVisible;
                if (_unifiedFirstPersonMotionPivot != null && _unifiedFirstPersonMotionPivot.gameObject.activeSelf != shouldShowFp)
                    _unifiedFirstPersonMotionPivot.gameObject.SetActive(shouldShowFp);
                if (_weaponHolder.gameObject.activeSelf != shouldShowFp)
                    _weaponHolder.gameObject.SetActive(shouldShowFp);
                if (_firstPersonAnimationRigDriver != null)
                {
                    if (_firstPersonAnimationRigDriver.gameObject.activeSelf != shouldShowFp)
                        _firstPersonAnimationRigDriver.gameObject.SetActive(shouldShowFp);
                    if (_firstPersonAnimationRigDriver.IsVisible != shouldShowFp)
                        _firstPersonAnimationRigDriver.SetVisible(shouldShowFp);
                    if (shouldShowFp)
                        _firstPersonAnimationRigDriver.SyncTransformsImmediate();
                }
                if (shouldShowFp && _currentViewModel != null && !IsQuickMeleeSwinging && !_currentViewModel.activeSelf)
                    _currentViewModel.SetActive(true);
                CoopVfxPoolManager.Instance?.SetLocalShooterContext(
                    _lastHorizontalVelocity + Vector3.up * _verticalVelocity,
                    _weaponGrip.AdsAmount);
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

        public void ApplyAuthoritativeHitConfirm(in HitConfirmPacket confirm, OverclockTier overclockTier = OverclockTier.Tier0)
        {
            if (!confirm.Confirmed)
                return;

            HitFeedbackTier tier = confirm.HitTier != HitFeedbackTier.None
                ? confirm.HitTier
                : HitFeedbackTierResolver.Resolve(
                    hit: true,
                    killedOrDismembered: confirm.Killed || confirm.Dismembered || confirm.HeadPopped,
                    zone: confirm.HitZone,
                    armorMitigated: confirm.IsArmorDeflect);

            LastHitTier = tier;
            HitmarkerTimer = HitFeedbackTierResolver.GetDurationSeconds(tier);
            LastHitWasHeadshot = confirm.IsHeadshot ||
                                 confirm.HitZone == HitZoneKind.Head ||
                                 confirm.HitZone == HitZoneKind.BossNodule;

            _hitmarkerPresenter?.NotifyHit(tier, LastHitWasHeadshot);
            NotifyLocalShooterHitConfirmed(
                tier,
                LastHitWasHeadshot,
                confirm.Killed || tier == HitFeedbackTier.KillOrDismember);
            if (confirm.SignalPointsDelta > 0)
                _hitmarkerPresenter?.NotifySpAwarded(confirm.SignalPointsDelta, tier);

            DispatchWeaponHitConfirmed(
                tier,
                confirm.HitZone,
                new Vector3(confirm.HitPoint.X, confirm.HitPoint.Y, confirm.HitPoint.Z),
                new Vector3(confirm.HitNormal.X, confirm.HitNormal.Y, confirm.HitNormal.Z),
                isEnvironment: false,
                confirm.SignalPointsDelta,
                overclockTier);
        }

        public void NotifyShoveHitConfirmed(bool interruptedWindup)
        {
            NotifyLocalShooterHitConfirmed(
                interruptedWindup ? HitFeedbackTier.CriticalHead : HitFeedbackTier.Body,
                isHeadshot: interruptedWindup,
                isFatal: false);
        }

        private void NotifyLocalShooterHitConfirmed(HitFeedbackTier tier, bool isHeadshot, bool isFatal)
        {
            if (tier == HitFeedbackTier.None || !IsLocalShooterOwner)
                return;

            if (_hitConfirmationAudio != null)
                _hitConfirmationAudio.PlayHitConfirmation(isHeadshot, isFatal);

            OnLocalShooterHitConfirmed?.Invoke(isHeadshot, isFatal);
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
            CoopVfxPoolManager.Instance?.SetLocalShooterContext(
                _lastHorizontalVelocity + Vector3.up * _verticalVelocity,
                CurrentAdsAmount);

            if (IsLocalShooterOwner && _lowAmmoAcousticCue != null && Loadout != null && Loadout.ActiveSlot != null)
            {
                _lowAmmoAcousticCue.NotifyLocalShotFired(
                    Loadout.ActiveSlot.AmmoInMag,
                    Loadout.ActiveSlot.EffectiveMagazineSize);
            }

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

        public void NotifyArcDisruptorPrimaryHit(
            CoopZombieAgent primaryTarget,
            Vector3 muzzleOrigin,
            Vector3 hitPoint,
            OverclockTier overclockTier,
            uint shotId)
        {
            if (_match != null && _match.IsRemoteCoopClient)
                return;

            if (_arcDisruptorWeapon == null)
            {
                _arcDisruptorWeapon = GetComponent<CoopArcDisruptorWeapon>() ?? gameObject.AddComponent<CoopArcDisruptorWeapon>();
                if (_chainArcVfx == null)
                    _chainArcVfx = GetComponent<CoopChainArcVfx>() ?? CoopChainArcVfx.Instance ?? gameObject.AddComponent<CoopChainArcVfx>();
                _arcDisruptorWeapon.Configure(_match, _chainArcVfx, _match != null ? _match.WeaponNetworkBridge : null, GetComponent<CoopVfxPoolManager>());
            }

            int slot = _match != null ? _match.LocalPlayerId.Slot : 1;
            _arcDisruptorWeapon.ExecuteChainFromPrimary(
                primaryTarget,
                muzzleOrigin,
                hitPoint,
                overclockTier,
                this,
                slot,
                shotId,
                applyPrimaryDamage: false,
                out _);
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

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [ContextMenu("QA: Cycle Next Calibration Weapon (6 Key)")]
        public string CycleQaWeaponForInspection()
        {
            string currentId = WeaponGripCalibrationDomain.NormalizeWeaponId(ActiveEffectiveWeaponId);
            for (int i = 0; i < QaCalibrationWeaponCycle.Length; i++)
            {
                if (string.Equals(QaCalibrationWeaponCycle[i], currentId, StringComparison.OrdinalIgnoreCase))
                {
                    _qaWeaponCycleIndex = i;
                    break;
                }
            }

            _qaWeaponCycleIndex = (_qaWeaponCycleIndex + 1) % QaCalibrationWeaponCycle.Length;
            string nextWeaponId = QaCalibrationWeaponCycle[_qaWeaponCycleIndex];
            EquipQaWeaponByIdForInspection(nextWeaponId);
            return nextWeaponId;
        }

        public bool EquipQaWeaponByIdForInspection(string weaponId)
        {
            if (Loadout == null)
                return false;

            string normalized = WeaponGripCalibrationDomain.NormalizeWeaponId(weaponId);
            _swapCooldownRemaining = 0f;
            _fallbackIsReloading = false;
            _activeReloadController?.ResetState();
            _crowbarPresenter?.CancelSwing(_currentViewModel);
            _quickMeleeState.CancelVisual();

            if (string.Equals(normalized, BalanceCatalog.QuickMeleeWeaponId, StringComparison.OrdinalIgnoreCase))
            {
                _isQaCrowbarPreviewActive = true;
                IsAiming = false;
                RefreshEquippedViewModel();
                return true;
            }

            _isQaCrowbarPreviewActive = false;
            if (_catalog == null)
                _catalog = BalanceCatalog.CreateDefaultV2();

            WeaponId targetId = new WeaponId(normalized);
            if (!_catalog.Weapons.TryGetValue(targetId, out WeaponSpec spec))
                return false;

            Loadout.EquipOrBuyWeapon(spec, out _);
            if (_weaponDriver != null)
            {
                _weaponDriver.EquipWeapon(
                    Loadout.ActiveSlot.Spec.Id,
                    Loadout.ActiveSlot.OverclockTier,
                    Loadout.ActiveSlot.AmmoMod,
                    (byte)Loadout.ActiveSlot.SavedReloadStage);
            }

            RefreshEquippedViewModel();
            _weaponGrip?.NotifyWeaponEquipped();
            if (_swapAndMiscDriver != null)
                _swapAndMiscDriver.NotifyWeaponSwap(ResolveActiveSoldierWeaponType(), IsProne, _swapCooldownRemaining);
            else
                _animatorDriver?.TriggerWeaponSwap();
            if (!(_weaponDriver is ICoopShotFeedbackRegistrar) && Loadout?.ActiveSlot?.Spec != null)
                DispatchWeaponEquipped(Loadout.ActiveSlot.Spec.Id);

            return true;
        }
#endif

        public void NotifyInteractionMiscCue(CoopInteractable interactable)
        {
            if (interactable == null || _swapAndMiscDriver == null)
                return;

            _socialEmoteController?.CancelActiveEmote();

            if (interactable is CoopExfilRadio || interactable is CoopRelayNodeInteractable || interactable is CoopPerkMachine)
                _swapAndMiscDriver.TriggerRadioOrPerkMisc(IsProne);
            else if (interactable is CoopDownedTeammateInteractable || interactable is CoopBarricadeWindow)
                _swapAndMiscDriver.TriggerHealOrReviveMisc(IsProne);
            else
                _swapAndMiscDriver.TriggerPickupMisc(IsProne);
        }

        public void ApplyBarricadeSlamCameraKick(float pitchDeltaDeg, float rollDeltaDeg)
        {
            float motionScale = _cameraDynamics != null ? Mathf.Clamp01(_cameraDynamics.CameraMotionScale) : 1f;
            if (motionScale <= 0.0001f)
                return;

            _cameraPunchPitch = Mathf.Clamp(_cameraPunchPitch + pitchDeltaDeg * motionScale, -6.5f, 6.5f);
            _cameraPunchRoll = Mathf.Clamp(_cameraPunchRoll + rollDeltaDeg * motionScale, -4.0f, 4.0f);
        }

        public void TriggerBarricadeGrabFeedback(float sideSign)
        {
            float motionScale = _cameraDynamics != null ? Mathf.Clamp01(_cameraDynamics.CameraMotionScale) : 1f;
            if (motionScale > 0.0001f)
                _proceduralViewModelAnimator?.TriggerBarricadeGrabPullImpulse(sideSign);

            _damageHapticsDriver?.TriggerDamageRumble(0.12f, 0.18f, 0.06f);
        }

        public void TriggerBarricadeSlamFeedback(
            int newPlankCount,
            int maxPlanks,
            float sideSign,
            bool isFinalSeal,
            Vector3 slamWorldPos)
        {
            float distanceMeters = Vector3.Distance(transform.position, slamWorldPos);
            float motionScale = _cameraDynamics != null ? Mathf.Clamp01(_cameraDynamics.CameraMotionScale) : 1f;

            BarricadeFeelDomain.ComputeRepairCameraKick(
                newPlankCount,
                maxPlanks,
                sideSign,
                motionScale,
                distanceMeters,
                out float pitchDeg,
                out float rollDeg);

            if (Mathf.Abs(pitchDeg) > 0.0001f || Mathf.Abs(rollDeg) > 0.0001f)
            {
                _cameraPunchPitch = Mathf.Clamp(_cameraPunchPitch + pitchDeg, -6.5f, 6.5f);
                _cameraPunchRoll = Mathf.Clamp(_cameraPunchRoll + rollDeg, -4.0f, 4.0f);
            }

            if (distanceMeters <= BarricadeFeelDomain.LocalCameraKickMaxDistanceMeters)
            {
                _proceduralViewModelAnimator?.TriggerBarricadePlankSlamImpulse(Mathf.Max(0, newPlankCount - 1), isFinalSeal);
                _damageHapticsDriver?.TriggerDamageRumble(
                    isFinalSeal ? 0.52f : 0.36f,
                    isFinalSeal ? 0.78f : 0.62f,
                    isFinalSeal ? 0.095f : 0.065f);
            }
        }

        public SoldierWeaponType ResolveActiveSoldierWeaponType()
        {
            if (_usingDownedFallbackPistol)
                return SoldierWeaponType.Sidearm;

            if (_isQaCrowbarPreviewActive)
                return SoldierWeaponType.Melee1H;

            WeaponSlotState slot = Loadout?.ActiveSlot;
            if (slot == null || slot.Spec == null)
                return SoldierWeaponType.Unarmed;

            return SoldierCombatVariantDomain.ResolveWeaponType(slot.Spec.Id.Value, slot.OverclockTier);
        }

        private void EnsureExtendedSoldierControllers()
        {
            if (_proneController == null)
                _proneController = GetComponent<CoopProneAndPostureController>() ?? gameObject.AddComponent<CoopProneAndPostureController>();
            if (_rollController == null)
                _rollController = GetComponent<CoopTacticalRollController>() ?? gameObject.AddComponent<CoopTacticalRollController>();
            if (_turnInPlaceDriver == null)
                _turnInPlaceDriver = GetComponent<CoopTurnInPlaceDriver>() ?? gameObject.AddComponent<CoopTurnInPlaceDriver>();
            if (_socialEmoteController == null)
                _socialEmoteController = GetComponent<CoopSocialEmoteController>() ?? gameObject.AddComponent<CoopSocialEmoteController>();
            _socialEmoteController.Configure(this);
            if (!_socialSubscribed)
            {
                _socialEmoteController.OnSocialEmoteTriggered += HandleSocialEmoteTriggered;
                _socialSubscribed = true;
            }
            if (_swapAndMiscDriver == null)
                _swapAndMiscDriver = GetComponent<CoopWeaponSwapAndMiscDriver>() ?? gameObject.AddComponent<CoopWeaponSwapAndMiscDriver>();
            _swapAndMiscDriver.Configure(_thirdPersonBodyController, _animatorDriver);
            if (_idleVariationDriver == null)
                _idleVariationDriver = GetComponent<CoopIdleVariationDriver>() ?? gameObject.AddComponent<CoopIdleVariationDriver>();
        }

        private void HandleSocialEmoteTriggered(SocialEmoteId emoteId, bool fullBody)
        {
            if (emoteId == SocialEmoteId.None)
                return;

            _thirdPersonBodyController?.TriggerSocial((int)emoteId, fullBody);
            _animatorDriver?.TriggerSocial((int)emoteId);
        }
    }
}
