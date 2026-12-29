using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// AAA procedural 1P ViewModel motion composer (S-CHAR-02):
    /// Combines deterministic Pure C# SpringDamper solvers across Idle breathing, Walk figure-8 bob,
    /// Sprint tactical cant, Jump/Land dip, Mouse Look sway & strafe roll, ADS center-lock & dampening,
    /// Fire Recoil kick, 5-Stage Reload with Left-Hand IK override, and [V] Melee strike.
    /// Strictly 0 B/frame steady-state GC allocations.
    /// </summary>
    [DefaultExecutionOrder(40)]
    public sealed class CoopProceduralViewModelAnimator : MonoBehaviour
    {
        public const float ReducedCameraShakeScale = 0.25f;

        [Header("Bindings")]
        [SerializeField] private Transform _unifiedMotionPivot;
        [SerializeField] private Transform _weaponPivot;
        [SerializeField] private Transform _viewModelCameraTransform;
        [SerializeField] private CoopFirstPersonViewModelRig _armsRig;
        [SerializeField] private CoopCameraDynamicsPresenter _cameraDynamics;
        [SerializeField] private ViewModelMotionProfile _activeProfile;
        [SerializeField] private WeaponSocketAuthoring _activeSockets;
        [SerializeField] private CoopGaitCadenceDriver _gaitDriver;

        private SpringDamperFloat _adsSpring;
        private SpringDamperFloat _sprintSpring;
        private SpringDamperFloat _verticalDipSpring;
        private SpringDamper3D _swayPosSpring;
        private SpringDamper3D _swayRotSpring;
        private SpringDamper3D _recoilPosSpring;
        private SpringDamper3D _recoilRotSpring;
        private SpringDamper3D _reloadPosSpring;
        private SpringDamper3D _reloadRotSpring;
        private SpringDamper3D _meleePosSpring;
        private SpringDamper3D _meleeRotSpring;
        private SpringDamper3D _gaitImpulsePosSpring;
        private SpringDamper3D _gaitImpulseRotSpring;
        private SpringDamper3D _weaponGaitPosSpring;
        private SpringDamper3D _weaponGaitRotSpring;
        private SpringDamper3D _damageFlinchPosSpring;
        private SpringDamper3D _damageFlinchRotSpring;

        private float _damageFlinchSpringFrequencyHz = 14.0f;
        private float _damageFlinchSpringDamping = 0.65f;
        private float _damageFlinchAdsScale = 0.50f;
        private const float MaxDamageFlinchPosMeters = 0.030f;
        private const float MaxDamageFlinchRotDeg = 6.0f;
        private Vector3 _currentDamageFlinchPos;
        private Vector3 _currentDamageFlinchRot;

        private GaitStepOutput _latestGaitOutput;
        private bool _hasExternalGaitOutput;
        private int _lastHeelStrikeFrame = -1;
        private CoopGaitCadenceDriver _subscribedGaitDriver;

        private Vector3 _horizontalVelocity;
        private Vector3 _playerRightAxis = Vector3.right;
        private Vector2 _lookDelta;
        private bool _isGrounded = true;
        private bool _wasGrounded = true;
        private bool _isSprinting;
        private bool _isAiming;

        private int _reloadStage;
        private float _reloadStageProgress01;
        private bool _magInImpulseTriggered;
        private bool _chamberImpulseTriggered;

        private bool _isMeleeActive;
        private float _meleeElapsed;
        private bool _meleeImpactTriggered;
        private float _microHitstopRemainingSec;

        private float _idlePhase;
        private float _bobPhase;
        private float _bobBlend01;
        private uint _shotCounter;
        private int _lastTickFrame = -1;

        private bool _hasExplicitMotionScale;
        private float _explicitMotionScale = 1f;

        private bool _hasCachedAdsPivot;
        private Vector3 _cachedAdsAlignedPos = new Vector3(0f, -0.15f, 0.32f);
        private Quaternion _cachedAdsAlignedRot = Quaternion.identity;

        private bool _hasGripCalibrationOverride;
        private WeaponGripProfileData _gripCalibrationOverride;
        private Vector3 _externalSprintPosDelta;
        private Vector3 _externalSprintEulerDelta;
        private string _activeWeaponIdForSprint;
        private float _tpsAdsEntranceRemaining;
        private float _tpsAdsEntranceDuration = 0.16f;

        public ViewModelMotionProfile ActiveProfile => _activeProfile;
        public WeaponSocketAuthoring ActiveSockets => _activeSockets;
        public CoopFirstPersonViewModelRig ArmsRig => _armsRig;
        public Transform UnifiedMotionPivot => _unifiedMotionPivot;
        public Transform WeaponPivot => _weaponPivot;
        public bool IsAiming => _isAiming;
        public float AdsBlend01 => Mathf.Clamp01(_adsSpring.Value);
        public float SprintBlend01 => Mathf.Clamp01(_sprintSpring.Value);
        public int ActiveReloadStage => _reloadStage;
        public float ReloadStageProgress01 => _reloadStageProgress01;
        public bool IsMeleeActive => _isMeleeActive;
        public bool IsThirdPersonAdsEntranceActive => _tpsAdsEntranceRemaining > 0f;
        public bool IsMicroHitstopActive => _microHitstopRemainingSec > 0f;
        public float MicroHitstopRemainingSec => _microHitstopRemainingSec;
        public float LeftHandOverrideWeight01 { get; private set; }
        public Vector3 CurrentLocalPosition { get; private set; }
        public Quaternion CurrentLocalRotation { get; private set; } = Quaternion.identity;
        public Vector3 CurrentSwayLocalPosition => ToVector3(_swayPosSpring.Value);
        public Vector3 CurrentRecoilLocalPosition => ToVector3(_recoilPosSpring.Value);
        public Vector3 CurrentGaitImpulseLocalPosition => ToVector3(_gaitImpulsePosSpring.Value);
        public Vector3 CurrentGaitImpulseEulerDegrees => ToVector3(_gaitImpulseRotSpring.Value);
        public Vector3 CurrentDamageFlinchLocalPosition => _currentDamageFlinchPos;
        public Vector3 CurrentDamageFlinchEulerDegrees => _currentDamageFlinchRot;
        public float EffectiveMotionScale
        {
            get
            {
                if (_hasExplicitMotionScale)
                    return _explicitMotionScale;
                return _cameraDynamics != null ? Mathf.Clamp01(_cameraDynamics.CameraMotionScale) : 1f;
            }
        }

        private void Awake()
        {
            if (_armsRig == null)
                _armsRig = GetComponentInChildren<CoopFirstPersonViewModelRig>(true);
            if (_cameraDynamics == null)
                _cameraDynamics = GetComponent<CoopCameraDynamicsPresenter>();
            if (_gaitDriver == null)
                _gaitDriver = GetComponent<CoopGaitCadenceDriver>();
            CacheAdsAlignment();
        }

        private void OnEnable()
        {
            if (_gaitDriver != null)
                ConfigureGaitDriver(_gaitDriver);
        }

        private void OnDisable()
        {
            UnsubscribeGaitDriver();
            ResetAllSprings();
            _armsRig?.ClearLeftHandIkOverride();
        }

        private void OnDestroy()
        {
            UnsubscribeGaitDriver();
            ResetAllSprings();
            _armsRig?.ClearLeftHandIkOverride();
        }

        public void ConfigureGaitDriver(CoopGaitCadenceDriver driver)
        {
            if (ReferenceEquals(_subscribedGaitDriver, driver))
            {
                _gaitDriver = driver;
                return;
            }

            UnsubscribeGaitDriver();
            _gaitDriver = driver;
            if (_gaitDriver != null && isActiveAndEnabled)
            {
                _gaitDriver.OnFootstepStrike += HandleFootstepStrike;
                _subscribedGaitDriver = _gaitDriver;
            }
        }

        private void UnsubscribeGaitDriver()
        {
            if (_subscribedGaitDriver != null)
            {
                _subscribedGaitDriver.OnFootstepStrike -= HandleFootstepStrike;
                _subscribedGaitDriver = null;
            }
        }

        private void HandleFootstepStrike(FootSide side, float normalizedIntensity)
        {
            if (!_hasExternalGaitOutput)
                InjectHeelStrikeImpulse(side, normalizedIntensity);
        }

        public void ApplyGaitStepOutput(in GaitStepOutput output)
        {
            _latestGaitOutput = output;
            _hasExternalGaitOutput = true;

            if (output.TriggeredWeaponHeelSettle)
            {
                float strength = output.ImpactStrength > 0.001f ? output.ImpactStrength : output.NormalizedSpreadContribution;
                InjectHeelStrikeImpulse(output.WeaponSettleFootSide, strength);
            }
        }

        public void InjectHeelStrikeImpulse(FootSide footSide, float normalizedIntensity = 1f)
        {
            if (_activeProfile == null || _lastHeelStrikeFrame == Time.frameCount)
                return;

            _lastHeelStrikeFrame = Time.frameCount;

            float adsAtten = 1f - (0.82f * AdsBlend01);
            float intensity = Mathf.Clamp(normalizedIntensity, 0.35f, 1.35f);
            float scale = EffectiveMotionScale * adsAtten * intensity;
            float springHz = Mathf.Clamp(_activeProfile.GaitWeaponSpringFrequencyHz, 4f, 18f);
            float velFactor = 2.09f * (2f * Mathf.PI * springHz);

            _gaitImpulsePosSpring.Impulse(ToFloat3(_activeProfile.HeelStrikeImpulsePos * (velFactor * scale)));

            float rollAlt = footSide == FootSide.Left ? -0.45f : 0.45f;
            Vector3 rotImpulse = _activeProfile.HeelStrikeImpulseRot;
            rotImpulse.z += rollAlt;
            _gaitImpulseRotSpring.Impulse(ToFloat3(rotImpulse * (velFactor * scale)));
        }

        private void Update()
        {
            if (_activeProfile != null && _weaponPivot != null && _lastTickFrame != Time.frameCount)
                TickProceduralMotion(Time.deltaTime);
        }

        public void SetUnifiedMotionPivot(Transform unifiedMotionPivot)
        {
            _unifiedMotionPivot = unifiedMotionPivot;
        }

        public void ConfigureBindings(
            Transform weaponPivot,
            Transform viewModelCameraTransform,
            CoopFirstPersonViewModelRig armsRig,
            CoopCameraDynamicsPresenter cameraDynamics = null,
            Transform unifiedMotionPivot = null)
        {
            if (unifiedMotionPivot != null)
                _unifiedMotionPivot = unifiedMotionPivot;
            _weaponPivot = weaponPivot;
            _viewModelCameraTransform = viewModelCameraTransform;
            _armsRig = armsRig;
            if (cameraDynamics != null)
                _cameraDynamics = cameraDynamics;
            CacheAdsAlignment();
        }

        /// <summary>
        /// Assigns active weapon motion profile & socket authoring, recomputing ADS alignment and resetting transients.
        /// </summary>
        public void SetProfile(ViewModelMotionProfile profile, WeaponSocketAuthoring sockets)
        {
            _activeProfile = profile;
            _activeSockets = sockets;
            _reloadStage = 0;
            _reloadStageProgress01 = 0f;
            _magInImpulseTriggered = false;
            _chamberImpulseTriggered = false;
            _isMeleeActive = false;
            _meleeElapsed = 0f;
            _meleeImpactTriggered = false;
            _microHitstopRemainingSec = 0f;
            LeftHandOverrideWeight01 = 0f;
            _hasGripCalibrationOverride = false;

            _armsRig?.ClearLeftHandIkOverride();
            ResetAllSprings();
            CacheAdsAlignment();

            if (_activeProfile != null && _weaponPivot != null)
            {
                Vector3 hipPos = _activeProfile.HipPositionOffset;
                Quaternion hipRot = Quaternion.Euler(_activeProfile.HipRotationEuler);
                _weaponPivot.localPosition = hipPos;
                _weaponPivot.localRotation = hipRot;
                CurrentLocalPosition = hipPos;
                CurrentLocalRotation = hipRot;
            }
        }

        public void SetGripCalibrationOverride(in WeaponGripProfileData profile)
        {
            _gripCalibrationOverride = profile;
            _hasGripCalibrationOverride = true;

            if (_weaponPivot != null && !_isAiming)
            {
                Vector3 hipPos = new Vector3(
                    profile.FirstPersonHipAnchor.X,
                    profile.FirstPersonHipAnchor.Y,
                    profile.FirstPersonHipAnchor.Z);
                _weaponPivot.localPosition = hipPos;
                CurrentLocalPosition = hipPos;
            }
        }

        public void ClearGripCalibrationOverride()
        {
            _hasGripCalibrationOverride = false;
        }

        public void SetLocomotionState(
            Vector3 horizontalVelocity,
            Vector3 playerRightAxis,
            bool isGrounded,
            bool isSprinting,
            Vector2 lookDelta)
        {
            _horizontalVelocity = horizontalVelocity;
            _playerRightAxis = playerRightAxis.sqrMagnitude > 0.0001f ? playerRightAxis.normalized : Vector3.right;
            _isGrounded = isGrounded;
            _isSprinting = isSprinting;
            _lookDelta = lookDelta;
        }

        public void SetAdsState(bool isAiming)
        {
            _isAiming = isAiming;
        }

        public void SetReloadStage(int stageIndex, float stageNormalizedProgress)
        {
            int clampedStage = Mathf.Clamp(stageIndex, 0, 4);
            float clampedProg = Mathf.Clamp01(stageNormalizedProgress);

            if (clampedStage != _reloadStage)
            {
                _reloadStage = clampedStage;
                _magInImpulseTriggered = false;
                _chamberImpulseTriggered = false;

                if (_activeProfile != null && clampedStage == 2)
                    _reloadPosSpring.Impulse(ToFloat3(_activeProfile.MagOutReleaseJoltVelocity));
            }

            _reloadStageProgress01 = clampedProg;

            if (_activeProfile != null)
            {
                if (clampedStage == 3 && !_magInImpulseTriggered && clampedProg >= 0.65f)
                {
                    _magInImpulseTriggered = true;
                    _reloadPosSpring.Impulse(ToFloat3(_activeProfile.MagInSeatImpulseVelocity));
                }
                else if (clampedStage == 4 && !_chamberImpulseTriggered && clampedProg >= 0.40f)
                {
                    _chamberImpulseTriggered = true;
                    _reloadPosSpring.Impulse(new Float3(0f, 0f, -0.14f));
                }
            }
        }

        public void TriggerFireRecoil()
        {
            if (_activeProfile == null)
                return;

            _shotCounter++;
            float motionScale = EffectiveMotionScale;
            float adsScale = Mathf.Lerp(1f, _activeProfile.RecoilAdsScale, AdsBlend01);
            float scale = motionScale * adsScale;

            // Deterministic pseudo-random yaw/roll sign & variance (0 B GC)
            uint hash = _shotCounter * 2654435761u;
            float yawFactor = ((hash & 0xFFu) / 127.5f) - 1f;
            float rollSign = ((_shotCounter & 1u) == 0u) ? 1f : -1f;

            _recoilPosSpring.Impulse(new Float3(
                0f,
                _activeProfile.RecoilKickUpVelocity * scale,
                _activeProfile.RecoilKickBackVelocity * scale));

            _recoilRotSpring.Impulse(new Float3(
                -_activeProfile.RecoilPitchVelocity * scale,
                yawFactor * _activeProfile.RecoilYawRandomVelocity * scale,
                rollSign * _activeProfile.RecoilRollRandomVelocity * scale));
        }

        public void SetExternalHumanSprintMotion(Vector3 localPosDelta, Vector3 localEulerDelta, string weaponId = null)
        {
            _externalSprintPosDelta = localPosDelta;
            _externalSprintEulerDelta = localEulerDelta;
            if (!string.IsNullOrEmpty(weaponId))
                _activeWeaponIdForSprint = weaponId;
        }

        public void TriggerThirdPersonAdsEntrance(float durationSeconds = 0.16f)
        {
            if (float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) || durationSeconds <= 0.005f)
            {
                _tpsAdsEntranceRemaining = 0f;
                return;
            }

            _tpsAdsEntranceDuration = Mathf.Clamp(durationSeconds, 0.04f, 0.50f);
            _tpsAdsEntranceRemaining = _tpsAdsEntranceDuration;
        }

        public void TriggerMeleeStrike()
        {
            if (_activeProfile == null)
                return;

            _isMeleeActive = true;
            _meleeElapsed = 0f;
            _meleeImpactTriggered = false;
            _sprintSpring.Reset(0f);
        }

        public void TriggerMicroHitstop(float durationSec)
        {
            if (float.IsNaN(durationSec) || float.IsInfinity(durationSec) || durationSec <= 0f)
                return;

            float safeDur = Mathf.Clamp(durationSec, 0f, 0.15f);
            _microHitstopRemainingSec = Mathf.Max(_microHitstopRemainingSec, safeDur);
        }

        public void ClearMicroHitstop()
        {
            _microHitstopRemainingSec = 0f;
        }

        public void TriggerJumpImpulse()
        {
            if (_activeProfile == null)
                return;

            _verticalDipSpring.Impulse(_activeProfile.JumpLiftVelocity * EffectiveMotionScale);
        }

        public void TriggerLandingImpact(float verticalImpactSpeed)
        {
            if (_activeProfile == null)
                return;

            float speed = Mathf.Abs(verticalImpactSpeed);
            float dipMeters = Mathf.Clamp(speed * _activeProfile.LandDipScale, 0f, _activeProfile.MaxLandDipMeters);
            float impulseVel = -dipMeters * _activeProfile.VerticalSpringFrequencyHz * 2.2f * EffectiveMotionScale;
            _verticalDipSpring.Impulse(impulseVel);
        }

        public void SetMotionScale(float scale01)
        {
            _hasExplicitMotionScale = true;
            _explicitMotionScale = Mathf.Clamp01(scale01);
        }

        public void SetReducedCameraShake(bool reduced)
        {
            SetMotionScale(reduced ? ReducedCameraShakeScale : 1f);
        }

        public void ClearExplicitMotionScaleOverride()
        {
            _hasExplicitMotionScale = false;
        }

        public void ConfigureDamageFlinchTuning(float frequencyHz, float dampingRatio, float adsScale)
        {
            _damageFlinchSpringFrequencyHz = Mathf.Clamp(frequencyHz, 8f, 24f);
            _damageFlinchSpringDamping = Mathf.Clamp(dampingRatio, 0.45f, 1.0f);
            _damageFlinchAdsScale = Mathf.Clamp(adsScale, 0.10f, 1.0f);
        }

        public void ApplyDamageFlinch(in DamageFlinchImpulse impulse)
        {
            float adsScale = Mathf.Lerp(1f, _damageFlinchAdsScale, AdsBlend01);
            float scale = adsScale * Mathf.Clamp(EffectiveMotionScale, ReducedCameraShakeScale, 1f);
            _damageFlinchPosSpring.Impulse(impulse.ViewModelPosVelocity * scale);
            _damageFlinchRotSpring.Impulse(impulse.ViewModelRotVelocity * scale);
        }

        public void ApplyActiveReloadImpulse(bool isPerfect)
        {
            float scale = Mathf.Clamp(EffectiveMotionScale, ReducedCameraShakeScale, 1f);
            if (isPerfect)
            {
                _reloadPosSpring.Impulse(new Float3(0f, 0.16f, 0.14f) * scale);
                _reloadRotSpring.Impulse(new Float3(-24f, 6f, -12f) * scale);
            }
            else
            {
                _reloadPosSpring.Impulse(new Float3(0.10f, -0.08f, -0.06f) * scale);
                _reloadRotSpring.Impulse(new Float3(14f, -18f, 22f) * scale);
            }
        }

        public void TriggerBarricadeGrabPullImpulse(float sideSign)
        {
            if (_activeProfile == null || EffectiveMotionScale <= 0.0001f)
                return;

            float adsAtten = 1f - (0.65f * AdsBlend01);
            float scale = EffectiveMotionScale * adsAtten;
            float dir = sideSign < 0f ? -1f : 1f;

            _gaitImpulsePosSpring.Impulse(new Float3(-0.004f * dir, 0.009f, -0.009f) * scale);
            _gaitImpulseRotSpring.Impulse(new Float3(-1.1f, 0.6f * dir, 0.9f * dir) * scale);
        }

        public void TriggerBarricadePlankSlamImpulse(int plankIndex, bool isFinalSeal)
        {
            if (_activeProfile == null || EffectiveMotionScale <= 0.0001f)
                return;

            float adsAtten = 1f - (0.65f * AdsBlend01);
            float sealMult = isFinalSeal ? 1.30f : 1.0f;
            float scale = EffectiveMotionScale * adsAtten * sealMult;
            float sideSign = (plankIndex & 1) == 0 ? 1f : -1f;

            _gaitImpulsePosSpring.Impulse(new Float3(0.010f * sideSign, -0.022f, 0.026f) * scale);
            _gaitImpulseRotSpring.Impulse(new Float3(2.8f, -1.4f * sideSign, -2.6f * sideSign) * scale);
        }

        public void ResetDamageFlinch()
        {
            _damageFlinchPosSpring.Reset();
            _damageFlinchRotSpring.Reset();
            _currentDamageFlinchPos = Vector3.zero;
            _currentDamageFlinchRot = Vector3.zero;
        }

        public void ResetAllSprings()
        {
            _adsSpring.Reset();
            _sprintSpring.Reset();
            _verticalDipSpring.Reset();
            _swayPosSpring.Reset();
            _swayRotSpring.Reset();
            _recoilPosSpring.Reset();
            _recoilRotSpring.Reset();
            _reloadPosSpring.Reset();
            _reloadRotSpring.Reset();
            _meleePosSpring.Reset();
            _meleeRotSpring.Reset();
            _gaitImpulsePosSpring.Reset();
            _gaitImpulseRotSpring.Reset();
            _weaponGaitPosSpring.Reset();
            _weaponGaitRotSpring.Reset();
            ResetDamageFlinch();
            _externalSprintPosDelta = Vector3.zero;
            _externalSprintEulerDelta = Vector3.zero;
            _tpsAdsEntranceRemaining = 0f;
            _latestGaitOutput = default;
            _hasExternalGaitOutput = false;
            _lastHeelStrikeFrame = -1;
            _idlePhase = 0f;
            _bobPhase = 0f;
            if (_unifiedMotionPivot != null)
            {
                _unifiedMotionPivot.localPosition = Vector3.zero;
                _unifiedMotionPivot.localRotation = Quaternion.identity;
            }
            _bobBlend01 = 0f;
            _wasGrounded = _isGrounded;
            _isMeleeActive = false;
            _meleeElapsed = 0f;
            _meleeImpactTriggered = false;
            _microHitstopRemainingSec = 0f;
            _reloadStage = 0;
            _reloadStageProgress01 = 0f;
            LeftHandOverrideWeight01 = 0f;
        }

        /// <summary>
        /// Evaluates all procedural ViewModel motion layers and updates WeaponPivot + Left-Hand IK override (0 B/frame).
        /// </summary>
        public void TickProceduralMotion(float dt)
        {
            _lastTickFrame = Time.frameCount;
            if (_activeProfile == null || _weaponPivot == null)
                return;

            float clampedDt = Mathf.Clamp(dt, 0f, SpringDamperFloat.MaxStepSeconds);
            if (clampedDt <= 0f)
                return;

            if (_microHitstopRemainingSec > 0f)
            {
                _microHitstopRemainingSec = Mathf.Max(0f, _microHitstopRemainingSec - clampedDt);
                return;
            }

            float motionScale = EffectiveMotionScale;

            // 1. ADS Alignment Spring
            bool supportsAds = !_hasGripCalibrationOverride || _gripCalibrationOverride.SupportsAds;
            bool wantsAds = supportsAds && _isAiming && _reloadStage == 0 && !_isMeleeActive;
            float adsBlend = Mathf.Clamp01(_adsSpring.Step(
                wantsAds ? 1f : 0f,
                _activeProfile.AdsSpringFrequencyHz,
                _activeProfile.AdsSpringDamping,
                clampedDt));
            float adsSmooth = adsBlend * adsBlend * (3f - 2f * adsBlend);
            float adsDampen = Mathf.Lerp(1f, _activeProfile.AdsMotionMultiplier, adsSmooth);

            // 2. Sprint Cant Spring
            bool wantsSprint = _isSprinting && !wantsAds && _reloadStage == 0 && !_isMeleeActive;
            float sprintBlend = Mathf.Clamp01(_sprintSpring.Step(
                wantsSprint ? 1f : 0f,
                _activeProfile.SprintSpringFrequencyHz,
                _activeProfile.SprintSpringDamping,
                clampedDt));

            // 3. Jump / Land Vertical Weight Dip
            if (_wasGrounded && !_isGrounded)
                TriggerJumpImpulse();
            else if (!_wasGrounded && _isGrounded)
                TriggerLandingImpact(7.2f);
            _wasGrounded = _isGrounded;

            float verticalDip = _verticalDipSpring.Step(
                0f,
                _activeProfile.VerticalSpringFrequencyHz,
                _activeProfile.VerticalSpringDamping,
                clampedDt) * (1f - adsSmooth * 0.70f);

            // 4. Idle Breathing & Walk Figure-8 Bob
            _idlePhase += clampedDt * _activeProfile.IdleBreathFrequencyHz * Mathf.PI * 2f;
            if (_idlePhase > Mathf.PI * 2f)
                _idlePhase -= Mathf.PI * 2f;

            float horizSpeed = Mathf.Sqrt(_horizontalVelocity.x * _horizontalVelocity.x + _horizontalVelocity.z * _horizontalVelocity.z);
            float speedNorm = _isGrounded ? Mathf.Clamp01(horizSpeed / Mathf.Max(0.5f, _activeProfile.WalkReferenceSpeedMps)) : 0f;
            _bobBlend01 = Mathf.MoveTowards(_bobBlend01, speedNorm > 0.02f ? speedNorm : 0f, clampedDt * 8f);

            float bobFreq = Mathf.Lerp(_activeProfile.WalkBobFrequencyHz, _activeProfile.SprintBobFrequencyHz, sprintBlend);
            if (_bobBlend01 > 0.0001f)
            {
                _bobPhase += clampedDt * bobFreq;
                if (_bobPhase > Mathf.PI * 4f)
                    _bobPhase -= Mathf.PI * 4f;
            }
            else
            {
                _bobPhase = 0f;
            if (_unifiedMotionPivot != null)
            {
                _unifiedMotionPivot.localPosition = Vector3.zero;
                _unifiedMotionPivot.localRotation = Quaternion.identity;
            }
            }

            float breathWeight = (1f - _bobBlend01) * adsDampen * motionScale;
            float breathY = Mathf.Sin(_idlePhase) * _activeProfile.IdleBreathVerticalAmplitude * breathWeight;
            float breathRoll = Mathf.Cos(_idlePhase * 0.5f) * _activeProfile.IdleBreathRollDegrees * breathWeight;

            float gaitSpringHz = Mathf.Clamp(_activeProfile.GaitWeaponSpringFrequencyHz, 4f, 18f);
            float gaitSpringDamping = Mathf.Clamp(_activeProfile.GaitWeaponSpringDamping, 0.45f, 1.1f);

            float walkWeight = _bobBlend01 * (1f - sprintBlend) * adsDampen * motionScale;
            float bobX;
            float bobY;
            float bobZ = 0f;
            float bobRoll;
            float gaitPitch = 0f;
            float sprintSwayX = 0f;
            float sprintSwayY = 0f;
            if (_hasExternalGaitOutput)
            {
                Float3 smoothedGaitPos = _weaponGaitPosSpring.Step(
                    _latestGaitOutput.WeaponPosOffset * motionScale,
                    gaitSpringHz,
                    gaitSpringDamping,
                    clampedDt);
                Float3 smoothedGaitRot = _weaponGaitRotSpring.Step(
                    _latestGaitOutput.WeaponRotOffsetDeg * motionScale,
                    gaitSpringHz,
                    gaitSpringDamping,
                    clampedDt);

                bobX = smoothedGaitPos.X;
                bobY = smoothedGaitPos.Y;
                bobZ = smoothedGaitPos.Z;
                gaitPitch = smoothedGaitRot.X;
                bobRoll = smoothedGaitRot.Z;
            }
            else
            {
                _weaponGaitPosSpring.Step(Float3.Zero, gaitSpringHz, gaitSpringDamping, clampedDt);
                _weaponGaitRotSpring.Step(Float3.Zero, gaitSpringHz, gaitSpringDamping, clampedDt);

                bobX = Mathf.Cos(_bobPhase * 0.5f) * _activeProfile.WalkBobHorizontalAmplitude * walkWeight;
                bobY = -Mathf.Abs(Mathf.Sin(_bobPhase)) * _activeProfile.WalkBobVerticalAmplitude * walkWeight;
                bobRoll = Mathf.Sin(_bobPhase * 0.5f) * _activeProfile.WalkBobRollDegrees * walkWeight;

                float sprintBobWeight = _bobBlend01 * sprintBlend * motionScale;
                sprintSwayX = Mathf.Cos(_bobPhase * 0.5f) * _activeProfile.SprintSwayAmplitude * sprintBobWeight;
                sprintSwayY = -Mathf.Abs(Mathf.Sin(_bobPhase)) * (_activeProfile.SprintSwayAmplitude * 0.75f) * sprintBobWeight;
            }

            // 5. Mouse Look Sway & Strafe Roll Spring
            float lookLag = Mathf.Clamp(_activeProfile.LookLagMultiplier, 0.5f, 3f);
            float swayScale = adsDampen * motionScale * lookLag;
            float maxSwayPos = _activeProfile.MaxSwayPosition * lookLag;
            float maxSwayYaw = _activeProfile.MaxSwayYawDegrees * lookLag;
            float maxSwayPitch = _activeProfile.MaxSwayPitchDegrees * lookLag;
            float targetSwayX = Mathf.Clamp(-_lookDelta.x * _activeProfile.SwayPositionScale * swayScale, -maxSwayPos, maxSwayPos);
            float targetSwayY = Mathf.Clamp(-_lookDelta.y * _activeProfile.SwayPositionScale * swayScale, -maxSwayPos, maxSwayPos);
            float targetSwayYaw = Mathf.Clamp(-_lookDelta.x * _activeProfile.SwayYawScale * swayScale, -maxSwayYaw, maxSwayYaw);
            float targetSwayPitch = Mathf.Clamp(_lookDelta.y * _activeProfile.SwayPitchScale * swayScale, -maxSwayPitch, maxSwayPitch);
            float strafeSpeed = Vector3.Dot(_horizontalVelocity, _playerRightAxis);
            float targetStrafeRoll = _hasExternalGaitOutput
                ? 0f
                : Mathf.Clamp(strafeSpeed / Mathf.Max(0.5f, _activeProfile.WalkReferenceSpeedMps), -1f, 1f)
                    * -_activeProfile.StrafeRollDegrees * adsDampen * motionScale;

            Float3 swayPos = _swayPosSpring.Step(
                new Float3(targetSwayX, targetSwayY, 0f),
                _activeProfile.SwaySpringFrequencyHz,
                _activeProfile.SwaySpringDamping,
                clampedDt);
            Float3 swayRot = _swayRotSpring.Step(
                new Float3(targetSwayPitch, targetSwayYaw, targetStrafeRoll),
                _activeProfile.SwaySpringFrequencyHz,
                _activeProfile.SwaySpringDamping,
                clampedDt);

            Float3 gaitImpulsePos = _gaitImpulsePosSpring.Step(
                Float3.Zero,
                gaitSpringHz,
                gaitSpringDamping,
                clampedDt);
            Float3 gaitImpulseRot = _gaitImpulseRotSpring.Step(
                Float3.Zero,
                gaitSpringHz,
                gaitSpringDamping,
                clampedDt);

            // 6. Fire Recoil Spring
            Float3 recoilPos = _recoilPosSpring.Step(
                Float3.Zero,
                _activeProfile.RecoilPosSpringFrequencyHz,
                _activeProfile.RecoilPosSpringDamping,
                clampedDt);
            Float3 recoilRot = _recoilRotSpring.Step(
                Float3.Zero,
                _activeProfile.RecoilRotSpringFrequencyHz,
                _activeProfile.RecoilRotSpringDamping,
                clampedDt);

            // 7. 5-Stage Reload Pose Spring
            ComputeReloadTargets(_reloadStage, _reloadStageProgress01, out Vector3 reloadTargetPos, out Vector3 reloadTargetEuler);
            Float3 reloadPos = _reloadPosSpring.Step(
                ToFloat3(reloadTargetPos),
                _activeProfile.ReloadSpringFrequencyHz,
                _activeProfile.ReloadSpringDamping,
                clampedDt);
            Float3 reloadRot = _reloadRotSpring.Step(
                ToFloat3(reloadTargetEuler),
                _activeProfile.ReloadSpringFrequencyHz,
                _activeProfile.ReloadSpringDamping,
                clampedDt);

            // 8. Melee [V] Strike Arc Spring
            Vector3 meleeTargetPos = Vector3.zero;
            Vector3 meleeTargetEuler = Vector3.zero;
            if (_isMeleeActive)
            {
                float dur = Mathf.Max(0.12f, _profileMeleeDuration());
                _meleeElapsed += clampedDt;
                float t = Mathf.Clamp01(_meleeElapsed / dur);
                if (t < 0.28f)
                {
                    float w = Mathf.SmoothStep(0f, 1f, t / 0.28f);
                    meleeTargetPos = _activeProfile.MeleeWindupPosOffset * w;
                    meleeTargetEuler = _activeProfile.MeleeWindupEuler * w;
                }
                else if (t < 0.62f)
                {
                    float s = Mathf.SmoothStep(0f, 1f, (t - 0.28f) / 0.34f);
                    meleeTargetPos = Vector3.Lerp(_activeProfile.MeleeWindupPosOffset, _activeProfile.MeleeStrikePosOffset, s);
                    meleeTargetEuler = Vector3.Lerp(_activeProfile.MeleeWindupEuler, _activeProfile.MeleeStrikeEuler, s);
                    if (!_meleeImpactTriggered && t >= 0.42f)
                    {
                        _meleeImpactTriggered = true;
                        _meleePosSpring.Impulse(ToFloat3(_activeProfile.MeleeImpactKickVelocity));
                    }
                }
                else
                {
                    float r = Mathf.SmoothStep(0f, 1f, (t - 0.62f) / 0.38f);
                    meleeTargetPos = Vector3.Lerp(_activeProfile.MeleeStrikePosOffset, Vector3.zero, r);
                    meleeTargetEuler = Vector3.Lerp(_activeProfile.MeleeStrikeEuler, Vector3.zero, r);
                    if (t >= 1f)
                        _isMeleeActive = false;
                }
            }

            Float3 meleePos = _meleePosSpring.Step(
                ToFloat3(meleeTargetPos),
                _activeProfile.MeleeRecoverySpringFrequencyHz,
                _activeProfile.MeleeRecoverySpringDamping,
                clampedDt);
            Float3 meleeRot = _meleeRotSpring.Step(
                ToFloat3(meleeTargetEuler),
                _activeProfile.MeleeRecoverySpringFrequencyHz,
                _activeProfile.MeleeRecoverySpringDamping,
                clampedDt);

            Float3 flinchPos = _damageFlinchPosSpring.Step(
                Float3.Zero,
                _damageFlinchSpringFrequencyHz,
                _damageFlinchSpringDamping,
                clampedDt);
            Float3 flinchRot = _damageFlinchRotSpring.Step(
                Float3.Zero,
                _damageFlinchSpringFrequencyHz,
                _damageFlinchSpringDamping,
                clampedDt);

            _currentDamageFlinchPos = new Vector3(
                Mathf.Clamp(flinchPos.X, -MaxDamageFlinchPosMeters, MaxDamageFlinchPosMeters),
                Mathf.Clamp(flinchPos.Y, -MaxDamageFlinchPosMeters, MaxDamageFlinchPosMeters),
                Mathf.Clamp(flinchPos.Z, -MaxDamageFlinchPosMeters, MaxDamageFlinchPosMeters));
            _currentDamageFlinchRot = new Vector3(
                Mathf.Clamp(flinchRot.X, -MaxDamageFlinchRotDeg, MaxDamageFlinchRotDeg),
                Mathf.Clamp(flinchRot.Y, -MaxDamageFlinchRotDeg, MaxDamageFlinchRotDeg),
                Mathf.Clamp(flinchRot.Z, -MaxDamageFlinchRotDeg, MaxDamageFlinchRotDeg));

            // 9. Compose Base Pose (Hip <-> ADS <-> Sprint) + Additive Procedural Offsets
            Vector3 hipPos = _hasGripCalibrationOverride
                ? new Vector3(
                    _gripCalibrationOverride.FirstPersonHipAnchor.X,
                    _gripCalibrationOverride.FirstPersonHipAnchor.Y,
                    _gripCalibrationOverride.FirstPersonHipAnchor.Z)
                : _activeProfile.HipPositionOffset;
            Quaternion hipRot = Quaternion.Euler(_activeProfile.HipRotationEuler);
            Vector3 adsPos = _hasGripCalibrationOverride
                ? new Vector3(
                    _gripCalibrationOverride.FirstPersonAdsAnchor.X,
                    _gripCalibrationOverride.FirstPersonAdsAnchor.Y,
                    _gripCalibrationOverride.FirstPersonAdsAnchor.Z)
                : (_hasCachedAdsPivot ? _cachedAdsAlignedPos : new Vector3(0f, -0.15f, _activeProfile.AdsEyeReliefDistance));
            Quaternion adsRot = _hasGripCalibrationOverride
                ? Quaternion.identity
                : (_hasCachedAdsPivot ? _cachedAdsAlignedRot : Quaternion.identity);

            Vector3 basePos = Vector3.Lerp(hipPos, adsPos, adsSmooth);
            Quaternion baseRot = Quaternion.Slerp(hipRot, adsRot, adsSmooth);

            if (sprintBlend > 0.0001f)
            {
                TacticalSprintCarryPose carryPose = TacticalSprintCarryDomain.ResolveForWeaponId(_activeWeaponIdForSprint);
                Vector3 sprintPos = hipPos
                    + new Vector3(
                        carryPose.FirstPersonPosOffset.X,
                        carryPose.FirstPersonPosOffset.Y,
                        carryPose.FirstPersonPosOffset.Z)
                    + (_externalSprintPosDelta * sprintBlend);
                Quaternion sprintRot = Quaternion.Euler(
                    carryPose.CarryRotationEuler.X + (_externalSprintEulerDelta.x * sprintBlend),
                    carryPose.CarryRotationEuler.Y + (_externalSprintEulerDelta.y * sprintBlend),
                    carryPose.CarryRotationEuler.Z + (_externalSprintEulerDelta.z * sprintBlend));
                basePos = Vector3.Lerp(basePos, sprintPos, sprintBlend);
                baseRot = Quaternion.Slerp(baseRot, sprintRot, sprintBlend);
            }

            float dipPitch = -verticalDip * (_activeProfile.LandPitchDegrees / Mathf.Max(0.01f, _activeProfile.MaxLandDipMeters)) * 2.5f;
            CoopFirstPersonWeaponGrip.StepThirdPersonAdsEntranceOffsets(
                ref _tpsAdsEntranceRemaining,
                _tpsAdsEntranceDuration,
                clampedDt,
                out Vector3 entrancePosOffset,
                out Vector3 entranceEulerOffset);
            bool coupleArmsAndWeapon = _unifiedMotionPivot != null && _weaponPivot.parent == _unifiedMotionPivot;

            if (coupleArmsAndWeapon)
            {
                // Shared locomotion bob, sway, breathing, gait impulse, fire recoil, and flinch drive FP_UnifiedMotionPivot
                // so POLYGON 1P arms and weapon move identically as a rigid physical unit before RigBuilder evaluates.
                Vector3 sharedMotionPos = new Vector3(
                    bobX + sprintSwayX + swayPos.X + gaitImpulsePos.X + recoilPos.X + _currentDamageFlinchPos.x,
                    bobY + sprintSwayY + breathY + verticalDip + swayPos.Y + gaitImpulsePos.Y + recoilPos.Y + _currentDamageFlinchPos.y,
                    bobZ + swayPos.Z + gaitImpulsePos.Z + recoilPos.Z + _currentDamageFlinchPos.z);

                Quaternion sharedMotionRot = Quaternion.Euler(
                    swayRot.X + gaitPitch + gaitImpulseRot.X + recoilRot.X + dipPitch + _currentDamageFlinchRot.x,
                    swayRot.Y + gaitImpulseRot.Y + recoilRot.Y + _currentDamageFlinchRot.y,
                    breathRoll + bobRoll + swayRot.Z + gaitImpulseRot.Z + recoilRot.Z + _currentDamageFlinchRot.z);

                _unifiedMotionPivot.localPosition = sharedMotionPos;
                _unifiedMotionPivot.localRotation = sharedMotionRot;

                Vector3 weaponLocalPos = basePos + entrancePosOffset + new Vector3(
                    reloadPos.X + meleePos.X,
                    reloadPos.Y + meleePos.Y,
                    reloadPos.Z + meleePos.Z);
                Quaternion weaponLocalRot = baseRot * Quaternion.Euler(
                    entranceEulerOffset.x + reloadRot.X + meleeRot.X,
                    entranceEulerOffset.y + reloadRot.Y + meleeRot.Y,
                    entranceEulerOffset.z + reloadRot.Z + meleeRot.Z);

                _weaponPivot.localPosition = weaponLocalPos;
                _weaponPivot.localRotation = weaponLocalRot;
                CurrentLocalPosition = weaponLocalPos;
                CurrentLocalRotation = weaponLocalRot;
            }
            else
            {
                Vector3 additivePos = entrancePosOffset + new Vector3(
                    bobX + sprintSwayX + swayPos.X + gaitImpulsePos.X + recoilPos.X + reloadPos.X + meleePos.X + _currentDamageFlinchPos.x,
                    bobY + sprintSwayY + breathY + verticalDip + swayPos.Y + gaitImpulsePos.Y + recoilPos.Y + reloadPos.Y + meleePos.Y + _currentDamageFlinchPos.y,
                    bobZ + swayPos.Z + gaitImpulsePos.Z + recoilPos.Z + reloadPos.Z + meleePos.Z + _currentDamageFlinchPos.z);

                Quaternion additiveRot = Quaternion.Euler(
                    entranceEulerOffset.x + swayRot.X + gaitPitch + gaitImpulseRot.X + recoilRot.X + reloadRot.X + meleeRot.X + dipPitch + _currentDamageFlinchRot.x,
                    entranceEulerOffset.y + swayRot.Y + gaitImpulseRot.Y + recoilRot.Y + reloadRot.Y + meleeRot.Y + _currentDamageFlinchRot.y,
                    entranceEulerOffset.z + breathRoll + bobRoll + swayRot.Z + gaitImpulseRot.Z + recoilRot.Z + reloadRot.Z + meleeRot.Z + _currentDamageFlinchRot.z);

                Vector3 finalPos = basePos + additivePos;
                Quaternion finalRot = baseRot * additiveRot;

                _weaponPivot.localPosition = finalPos;
                _weaponPivot.localRotation = finalRot;
                CurrentLocalPosition = finalPos;
                CurrentLocalRotation = finalRot;
            }

            UpdateLeftHandIkOverride();
        }

        private float _profileMeleeDuration() => _activeProfile.MeleeDurationSeconds;

        private void ComputeReloadTargets(int stage, float progress01, out Vector3 pos, out Vector3 euler)
        {
            float pulse = Mathf.Sin(Mathf.Clamp01(progress01) * Mathf.PI);
            switch (stage)
            {
                case 1: // ReserveLocked
                    pos = _activeProfile.ReloadLockPosOffset;
                    euler = _activeProfile.ReloadLockEuler;
                    break;
                case 2: // MagOut
                    pos = _activeProfile.ReloadMagOutPosOffset;
                    euler = _activeProfile.ReloadMagOutEuler;
                    break;
                case 3: // MagIn
                    pos = _activeProfile.ReloadMagInPosOffset + new Vector3(0f, pulse * 0.025f, 0f);
                    euler = _activeProfile.ReloadMagInEuler + new Vector3(-pulse * 5f, 0f, -pulse * 6f);
                    break;
                case 4: // Chambered
                    pos = _activeProfile.ReloadChamberPosOffset + new Vector3(0f, 0f, -pulse * 0.032f);
                    euler = _activeProfile.ReloadChamberEuler + new Vector3(-pulse * 6f, 0f, -pulse * 5f);
                    break;
                default: // Ready
                    pos = Vector3.zero;
                    euler = Vector3.zero;
                    break;
            }
        }

        private void UpdateLeftHandIkOverride()
        {
            if (_armsRig == null)
                return;

            if (_activeSockets == null || _reloadStage == 0)
            {
                LeftHandOverrideWeight01 = 0f;
                _armsRig.ClearLeftHandIkOverride();
                _armsRig.SyncIkTargetsImmediate();
                return;
            }

            Transform weaponRoot = _activeSockets.transform;
            Transform magPivot = _activeSockets.MagazinePivot != null ? _activeSockets.MagazinePivot : weaponRoot;
            Quaternion baseHandRot = _activeSockets.LeftHandGrip != null ? _activeSockets.LeftHandGrip.rotation : weaponRoot.rotation;

            switch (_reloadStage)
            {
                case 1: // ReserveLocked: transition left hand toward MagazinePivot
                {
                    float blend = Mathf.SmoothStep(0f, 1f, _reloadStageProgress01) * 0.65f;
                    LeftHandOverrideWeight01 = blend;
                    _armsRig.SetLeftHandIkOverride(magPivot.position, baseHandRot, blend);
                    break;
                }
                case 2: // MagOut: pull magazine down/away from MagazinePivot
                {
                    float pull = Mathf.SmoothStep(0f, 1f, _reloadStageProgress01);
                    Vector3 worldPos = magPivot.position + weaponRoot.TransformVector(_activeProfile.MagOutHandPullOffset * pull);
                    LeftHandOverrideWeight01 = 1f;
                    _armsRig.SetLeftHandIkOverride(worldPos, baseHandRot, 1f);
                    break;
                }
                case 3: // MagIn: bring magazine up into MagazinePivot
                {
                    float insert = 1f - Mathf.SmoothStep(0f, 1f, _reloadStageProgress01);
                    Vector3 worldPos = magPivot.position + weaponRoot.TransformVector(_activeProfile.MagOutHandPullOffset * insert);
                    LeftHandOverrideWeight01 = 1f;
                    _armsRig.SetLeftHandIkOverride(worldPos, baseHandRot, 1f);
                    break;
                }
                case 4: // Chambered: rack slide/charging handle then blend back to LeftHandGrip
                {
                    float rackCurve = Mathf.Sin(Mathf.Clamp01(_reloadStageProgress01 / 0.65f) * Mathf.PI);
                    Vector3 localSlide = _activeProfile.ChamberHandStartLocalOffset + _activeProfile.ChamberHandRackDelta * rackCurve;
                    Vector3 worldPos = weaponRoot.TransformPoint(localSlide);
                    float blend = _reloadStageProgress01 < 0.65f
                        ? 1f
                        : Mathf.SmoothStep(1f, 0f, (_reloadStageProgress01 - 0.65f) / 0.35f);
                    LeftHandOverrideWeight01 = blend;
                    _armsRig.SetLeftHandIkOverride(worldPos, baseHandRot, blend);
                    break;
                }
                default:
                    LeftHandOverrideWeight01 = 0f;
                    _armsRig.ClearLeftHandIkOverride();
                    break;
            }

            _armsRig.SyncIkTargetsImmediate();
        }

        private void CacheAdsAlignment()
        {
            if (_activeProfile == null || _activeSockets == null || _activeSockets.AdsPivot == null)
            {
                _hasCachedAdsPivot = false;
                _cachedAdsAlignedPos = new Vector3(0f, -0.15f, _activeProfile != null ? _activeProfile.AdsEyeReliefDistance : 0.24f);
                _cachedAdsAlignedRot = Quaternion.identity;
                return;
            }

            Transform weaponRoot = _activeSockets.transform;
            Vector3 localSight = weaponRoot.InverseTransformPoint(_activeSockets.AdsPivot.position);
            Quaternion localSightRot = Quaternion.Inverse(weaponRoot.rotation) * _activeSockets.AdsPivot.rotation;

            _cachedAdsAlignedRot = Quaternion.Inverse(localSightRot) * Quaternion.Euler(_activeProfile.AdsRotationEuler);
            _cachedAdsAlignedPos = new Vector3(0f, 0f, _activeProfile.AdsEyeReliefDistance)
                + _activeProfile.AdsPositionOffset
                - _cachedAdsAlignedRot * Vector3.Scale(localSight, weaponRoot.localScale);
            _hasCachedAdsPivot = true;
        }

        private static Float3 ToFloat3(Vector3 v) => new Float3(v.x, v.y, v.z);
        private static Vector3 ToVector3(Float3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
