using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Ready-or-Not style weighted 1P camera head-bob controller (S-CHAR-05.1):
    /// Exclusively owns an isolated HeadBobPivot child transform beneath CameraPitchPivot so
    /// mouse-look pitch/yaw never overwrites head-bob. Drives asymmetric heel-strike drop,
    /// lateral weight transfer, planted-foot micro-roll, nose-down pitch dip, idle breathing,
    /// strafe roll, and velocity-scaled landing thuds with 0 B/frame steady-state GC.
    /// Respects Reduced Camera Shake accessibility toggle at 25% scale.
    /// </summary>
    [DefaultExecutionOrder(45)]
    [DisallowMultipleComponent]
    public sealed class CoopFirstPersonCameraBob : MonoBehaviour
    {
        public const float ReducedCameraShakeScale = 0.25f;

        [Header("Bindings")]
        [SerializeField] private Transform _bobPivot;
        [SerializeField] private CoopGaitCadenceDriver _gaitDriver;

        [Header("Idle Breathing")]
        [SerializeField, Range(0.1f, 1.0f)] private float _idleBreathFrequencyHz = 0.24f;
        [SerializeField, Range(0f, 0.01f)] private float _idleBreathAmpY = 0.004f;
        [SerializeField, Range(0f, 0.008f)] private float _idleBreathAmpX = 0.002f;
        [SerializeField, Range(0f, 1.0f)] private float _idleBreathRollDeg = 0.10f;
        [SerializeField, Range(0f, 1.0f)] private float _idleBreathPitchDeg = 0.12f;

        [Header("Spring Tuning")]
        [SerializeField, Range(4f, 24f)] private float _headPosSpringFrequencyHz = 10.0f;
        [SerializeField, Range(0.4f, 1.3f)] private float _headPosSpringDamping = 0.78f;
        [SerializeField, Range(4f, 24f)] private float _headRotSpringFrequencyHz = 9.5f;
        [SerializeField, Range(0.4f, 1.3f)] private float _headRotSpringDamping = 0.76f;
        [SerializeField, Range(5f, 22f)] private float _landingSpringFrequencyHz = 9.5f;
        [SerializeField, Range(0.4f, 1.2f)] private float _landingSpringDamping = 0.65f;

        [Header("Damage Punch (S-FEEL-01)")]
        [SerializeField, Range(8f, 20f)] private float _damagePunchSpringFrequencyHz = 12.5f;
        [SerializeField, Range(0.45f, 0.95f)] private float _damagePunchSpringDamping = 0.62f;
        [SerializeField] private float _maxPitchPunchDeg = 10f;
        [SerializeField] private float _maxRollPunchDeg = 11f;
        [SerializeField] private float _maxYawPunchDeg = 5f;
        [SerializeField] private float _maxPosPunchMeters = 0.045f;

        private SpringDamper3D _headPosSpring;
        private SpringDamper3D _headRotSpring;
        private SpringDamper3D _landingPosSpring;
        private SpringDamper3D _landingRotSpring;
        private SpringDamper3D _damagePosSpring;
        private SpringDamper3D _damageRotSpring;
        private Vector3 _currentDamagePosOffset;
        private Vector3 _currentDamageRotOffset;

        private Vector3 _baseLocalPos;
        private Quaternion _baseLocalRot = Quaternion.identity;
        private bool _hasCapturedBase;

        private float _targetBobX;
        private float _targetBobY;
        private float _targetPitchDeg;
        private float _targetRollDeg;
        private float _gaitIntensity;
        private float _adsAlpha;
        private bool _isSliding;
        private float _idlePhaseRad;
        private int _lastHeelStrikeFrame = -1;
        private bool _reducedCameraShake;
        private int _lastLateUpdateFrame = -1;

        private CoopMetaProfileService _subscribedMetaService;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public Transform BobPivot => _bobPivot != null ? _bobPivot : transform;
        public Vector3 CurrentPositionOffset { get; private set; }
        public Vector3 CurrentEulerDegrees { get; private set; }
        public float CurrentVerticalOffset => CurrentPositionOffset.y;
        public float CurrentLateralOffset => CurrentPositionOffset.x;
        public float CurrentPitchDegrees => CurrentEulerDegrees.x;
        public float CurrentRollDegrees => CurrentEulerDegrees.z;
        public float CurrentLandingDipOffset => _landingPosSpring.Value.Y;
        public Vector3 CurrentDamagePunchPosition => _currentDamagePosOffset;
        public Vector3 CurrentDamagePunchEulerDegrees => _currentDamageRotOffset;
        public bool ReducedCameraShake => _reducedCameraShake;
        public float EffectiveBobScale => _reducedCameraShake ? ReducedCameraShakeScale : 1.0f;

        public bool IsActiveLocalOwner
        {
            get
            {
#if LS_HAS_NGO
                if (!_networkObjectChecked)
                {
                    _cachedNetworkObject = GetComponentInParent<NetworkObject>();
                    _networkObjectChecked = true;
                }
                if (_cachedNetworkObject != null && _cachedNetworkObject.IsSpawned && !_cachedNetworkObject.IsOwner)
                    return false;
#endif
                return true;
            }
        }

        private void Awake()
        {
            if (_bobPivot == null)
                _bobPivot = transform;
            if (_gaitDriver == null)
                _gaitDriver = GetComponentInParent<CoopGaitCadenceDriver>();
            CaptureBasePoseIfNeeded();
            ApplyLocalOwnershipGuard();
        }

        private void OnEnable()
        {
            CaptureBasePoseIfNeeded();
            if (!ApplyLocalOwnershipGuard())
                return;

            SubscribeMetaProfileService();
        }

        private void OnDisable()
        {
            UnsubscribeMetaProfileService();
            ResetBob();
        }

        private void OnDestroy()
        {
            UnsubscribeMetaProfileService();
            ResetBob();
        }

#if LS_HAS_NGO
        public void NotifyNetworkDespawn()
        {
            UnsubscribeMetaProfileService();
            ResetBob();
        }
#endif

        public void Configure(Transform bobPivot, CoopGaitCadenceDriver gaitDriver = null)
        {
            if (bobPivot != null && !ReferenceEquals(_bobPivot, bobPivot))
            {
                RestoreBasePose();
                _bobPivot = bobPivot;
                _hasCapturedBase = false;
            }
            else if (_bobPivot == null)
            {
                _bobPivot = transform;
            }

            if (gaitDriver != null)
                _gaitDriver = gaitDriver;

            CaptureBasePoseIfNeeded();
            ApplyLocalOwnershipGuard();
        }

        public bool ApplyLocalOwnershipGuard()
        {
            bool localOwner = IsActiveLocalOwner;
            if (!localOwner && enabled)
                enabled = false;
            return localOwner;
        }

        public void SetReducedCameraShake(bool reduced)
        {
            _reducedCameraShake = reduced;
        }

        public void ApplyGaitStepOutput(in GaitStepOutput output, bool isSliding = false, float adsAlpha = 0f)
        {
            _isSliding = isSliding;
            _adsAlpha = Mathf.Clamp01(float.IsNaN(adsAlpha) || float.IsInfinity(adsAlpha) ? 0f : adsAlpha);

            if (isSliding)
            {
                _targetBobX = 0f;
                _targetBobY = 0f;
                _targetPitchDeg = 0f;
                _targetRollDeg = 0f;
                _gaitIntensity = 0f;
                return;
            }

            _targetBobX = output.CameraLateralOffset;
            _targetBobY = output.CameraVerticalOffset;
            _targetPitchDeg = output.CameraPitchOffsetDeg;
            _targetRollDeg = output.CameraRotOffsetDeg.Z;
            _gaitIntensity = Mathf.Clamp01(output.NormalizedSpreadContribution);

            if (output.FootstepEvent != FootstepEvent.None && _lastHeelStrikeFrame != Time.frameCount)
            {
                _lastHeelStrikeFrame = Time.frameCount;
                float adsAtten = 1f - (0.72f * _adsAlpha);
                float impact = Mathf.Clamp(output.ImpactStrength, 0.25f, 1.0f) * adsAtten * EffectiveBobScale;
                _headPosSpring.Impulse(new Float3(0f, -0.14f * impact, 0f));

                float rollSign = output.FootstepEvent == FootstepEvent.LeftPlanted ? 1f : -1f;
                _headRotSpring.Impulse(new Float3(2.8f * impact, 0f, rollSign * 2.2f * impact));
            }
        }

        public void TriggerLandingImpact(float verticalImpactSpeed)
        {
            if (float.IsNaN(verticalImpactSpeed) || float.IsInfinity(verticalImpactSpeed))
                return;

            float speed = Mathf.Abs(verticalImpactSpeed);
            if (speed < 1.5f)
                return;

            float norm = Mathf.Clamp01((speed - 1.5f) / 10.0f);
            float scale = EffectiveBobScale;
            float dipMeters = Mathf.Lerp(0.032f, 0.085f, norm) * scale;
            float pitchNodDeg = Mathf.Lerp(2.0f, 5.2f, norm) * scale;

            float impulseFactor = _landingSpringFrequencyHz * 2.15f;
            _landingPosSpring.Impulse(new Float3(0f, -dipMeters * impulseFactor, 0f));
            _landingRotSpring.Impulse(new Float3(pitchNodDeg * impulseFactor, 0f, 0f));
        }

        public void ConfigureDamagePunchTuning(
            float frequencyHz,
            float dampingRatio,
            float maxPitchDeg,
            float maxRollDeg,
            float maxYawDeg,
            float maxPosMeters)
        {
            _damagePunchSpringFrequencyHz = Mathf.Clamp(frequencyHz, 8f, 20f);
            _damagePunchSpringDamping = Mathf.Clamp(dampingRatio, 0.45f, 0.95f);
            _maxPitchPunchDeg = Mathf.Clamp(maxPitchDeg, 1f, 15f);
            _maxRollPunchDeg = Mathf.Clamp(maxRollDeg, 1f, 15f);
            _maxYawPunchDeg = Mathf.Clamp(maxYawDeg, 1f, 10f);
            _maxPosPunchMeters = Mathf.Clamp(maxPosMeters, 0.005f, 0.10f);
        }

        public void ApplyDamagePunch(in DamagePunchImpulse impulse)
        {
            if (!IsActiveLocalOwner)
                return;

            float scale = EffectiveBobScale;
            _damagePosSpring.Impulse(impulse.CameraPosVelocity * scale);
            _damageRotSpring.Impulse(impulse.CameraRotVelocity * scale);
        }

        public void ApplyShovePunch(bool isInterrupt)
        {
            if (!IsActiveLocalOwner)
                return;

            float scale = EffectiveBobScale;
            _damagePosSpring.Impulse(new Float3(0f, -0.04f, isInterrupt ? 0.36f : 0.24f) * scale);
            _damageRotSpring.Impulse(new Float3(isInterrupt ? -18f : -12f, 0f, isInterrupt ? -10f : -6f) * scale);
        }

        public void ResetDamagePunch()
        {
            _damagePosSpring.Reset();
            _damageRotSpring.Reset();
            _currentDamagePosOffset = Vector3.zero;
            _currentDamageRotOffset = Vector3.zero;
        }

        public void ResetBob()
        {
            _targetBobX = 0f;
            _targetBobY = 0f;
            _targetPitchDeg = 0f;
            _targetRollDeg = 0f;
            _gaitIntensity = 0f;
            _adsAlpha = 0f;
            _isSliding = false;
            _idlePhaseRad = 0f;
            _lastHeelStrikeFrame = -1;
            _headPosSpring.Reset();
            _headRotSpring.Reset();
            _landingPosSpring.Reset();
            _landingRotSpring.Reset();
            ResetDamagePunch();
            CurrentPositionOffset = Vector3.zero;
            CurrentEulerDegrees = Vector3.zero;
            _lastLateUpdateFrame = -1;
            RestoreBasePose();
        }

        public void TickCameraBob(float dt)
        {
            if (!IsActiveLocalOwner)
            {
                enabled = false;
                return;
            }

            CaptureBasePoseIfNeeded();

            float clampedDt = Mathf.Clamp(
                (float.IsNaN(dt) || float.IsInfinity(dt)) ? 0f : dt,
                0f,
                GaitCadenceSolver.MaxStepSeconds);

            float scale = EffectiveBobScale;

            if (clampedDt > 0f)
            {
                _idlePhaseRad += clampedDt * _idleBreathFrequencyHz * GaitCadenceSolver.TwoPi;
                if (_idlePhaseRad > GaitCadenceSolver.TwoPi)
                    _idlePhaseRad -= GaitCadenceSolver.TwoPi;
            }

            float breathWeight = _isSliding ? 0f : (1f - Mathf.Clamp01(_gaitIntensity)) * (1f - 0.65f * _adsAlpha);
            float breathX = Mathf.Cos(_idlePhaseRad * 0.5f) * _idleBreathAmpX * breathWeight;
            float breathY = Mathf.Sin(_idlePhaseRad) * _idleBreathAmpY * breathWeight;
            float breathPitch = Mathf.Sin(_idlePhaseRad) * _idleBreathPitchDeg * breathWeight;
            float breathRoll = Mathf.Cos(_idlePhaseRad * 0.5f) * _idleBreathRollDeg * breathWeight;

            Float3 targetPos = new Float3(
                (_targetBobX + breathX) * scale,
                (_targetBobY + breathY) * scale,
                0f);
            Float3 targetRot = new Float3(
                (_targetPitchDeg + breathPitch) * scale,
                0f,
                (_targetRollDeg + breathRoll) * scale);

            Float3 headPos = _headPosSpring.Step(targetPos, _headPosSpringFrequencyHz, _headPosSpringDamping, clampedDt);
            Float3 headRot = _headRotSpring.Step(targetRot, _headRotSpringFrequencyHz, _headRotSpringDamping, clampedDt);
            Float3 landPos = _landingPosSpring.Step(Float3.Zero, _landingSpringFrequencyHz, _landingSpringDamping, clampedDt);
            Float3 landRot = _landingRotSpring.Step(Float3.Zero, _landingSpringFrequencyHz, _landingSpringDamping, clampedDt);
            Float3 dmgPos = _damagePosSpring.Step(Float3.Zero, _damagePunchSpringFrequencyHz, _damagePunchSpringDamping, clampedDt);
            Float3 dmgRot = _damageRotSpring.Step(Float3.Zero, _damagePunchSpringFrequencyHz, _damagePunchSpringDamping, clampedDt);

            _currentDamagePosOffset = new Vector3(
                Mathf.Clamp(dmgPos.X, -_maxPosPunchMeters, _maxPosPunchMeters),
                Mathf.Clamp(dmgPos.Y, -_maxPosPunchMeters, _maxPosPunchMeters),
                Mathf.Clamp(dmgPos.Z, -_maxPosPunchMeters, _maxPosPunchMeters));
            _currentDamageRotOffset = new Vector3(
                Mathf.Clamp(dmgRot.X, -_maxPitchPunchDeg, _maxPitchPunchDeg),
                Mathf.Clamp(dmgRot.Y, -_maxYawPunchDeg, _maxYawPunchDeg),
                Mathf.Clamp(dmgRot.Z, -_maxRollPunchDeg, _maxRollPunchDeg));

            float totalX = Mathf.Clamp(headPos.X + landPos.X, -0.06f, 0.06f);
            float totalY = Mathf.Clamp(headPos.Y + landPos.Y, -0.11f, 0.06f);
            float totalPitch = Mathf.Clamp(headRot.X + landRot.X, -8f, 8f);
            float totalRoll = Mathf.Clamp(headRot.Z + landRot.Z, -5f, 5f);

            CurrentPositionOffset = new Vector3(
                totalX + _currentDamagePosOffset.x,
                totalY + _currentDamagePosOffset.y,
                _currentDamagePosOffset.z);
            CurrentEulerDegrees = new Vector3(
                totalPitch + _currentDamageRotOffset.x,
                _currentDamageRotOffset.y,
                totalRoll + _currentDamageRotOffset.z);

            Transform pivot = BobPivot;
            if (pivot != null)
            {
                pivot.localPosition = _baseLocalPos + CurrentPositionOffset;
                pivot.localRotation = _baseLocalRot * Quaternion.Euler(CurrentEulerDegrees);
            }
        }

        private void LateUpdate()
        {
            if (_lastLateUpdateFrame == Time.frameCount)
                return;
            _lastLateUpdateFrame = Time.frameCount;

            if (_gaitDriver != null && _gaitDriver.isActiveAndEnabled)
                ApplyGaitStepOutput(_gaitDriver.LatestOutput, _isSliding, _adsAlpha);

            TickCameraBob(Time.deltaTime);
        }

        private void CaptureBasePoseIfNeeded()
        {
            if (_hasCapturedBase)
                return;

            Transform pivot = BobPivot;
            if (pivot == null)
                return;

            _baseLocalPos = pivot.localPosition;
            _baseLocalRot = pivot.localRotation;
            _hasCapturedBase = true;
        }

        private void RestoreBasePose()
        {
            if (!_hasCapturedBase)
                return;

            Transform pivot = BobPivot;
            if (pivot != null)
            {
                pivot.localPosition = _baseLocalPos;
                pivot.localRotation = _baseLocalRot;
            }
        }

        private void SubscribeMetaProfileService()
        {
            CoopMetaProfileService service = CoopMetaProfileService.Instance;
            if (service == null)
                return;

            if (!ReferenceEquals(_subscribedMetaService, service))
            {
                UnsubscribeMetaProfileService();
                _subscribedMetaService = service;
                _subscribedMetaService.AccessibilityChanged += HandleAccessibilityChanged;
            }

            SetReducedCameraShake(_subscribedMetaService.CurrentProfile.Accessibility.ReducedCameraShake);
        }

        private void UnsubscribeMetaProfileService()
        {
            if (_subscribedMetaService != null)
            {
                _subscribedMetaService.AccessibilityChanged -= HandleAccessibilityChanged;
                _subscribedMetaService = null;
            }
        }

        private void HandleAccessibilityChanged(AccessibilityProfileSettings settings)
        {
            SetReducedCameraShake(settings.ReducedCameraShake);
        }
    }
}
