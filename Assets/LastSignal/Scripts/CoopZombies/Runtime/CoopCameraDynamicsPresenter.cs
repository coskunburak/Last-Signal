using System;
using LastSignal.CoopZombies.Domain;
using PrimeTween;
using Unity.Cinemachine;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S032E Single-writer camera dynamics presenter:
    /// Owns <see cref="Camera.fieldOfView"/> (blending BaseFOV, Sprint/Slide FOV, ADS zoom, and shot punch),
    /// strafe + slide camera roll, figure-8 locomotion headbob, and 110 ms PrimeTween landing weight dip.
    /// Zero steady-state GC allocations.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopCameraDynamicsPresenter : MonoBehaviour
    {
        public const float LandingDipDurationSeconds = 0.110f;
        public const float MinLandingDipMeters = -0.06f;
        public const float MaxLandingDipMeters = -0.12f;

        private static readonly Action<CoopCameraDynamicsPresenter, float> ApplyLandingDipCallback =
            (presenter, progress01) => presenter.ApplyLandingDipProgress(progress01);

        [Header("Bindings")]
        [SerializeField] private CoopPlayerController _playerController;
        [SerializeField] private Camera _playerCamera;
        [SerializeField] private Transform _visualCameraRoot;
        [SerializeField] private CoopViewModelCameraRig _viewModelCameraRig;

        [Header("Dynamics Tuning")]
        [SerializeField, Range(0f, 1f)] private float _cameraMotionScale = 1.0f;
        [SerializeField, Range(0.02f, 0.25f)] private float _fovSmoothTimeSeconds = 0.085f;
        [SerializeField, Range(2f, 25f)] private float _rollSmoothSpeed = 12f;

        private readonly CameraDynamicsDomain _domain = new CameraDynamicsDomain();

        private Tween _landingDipTween;
        private float _currentFov = 90f;
        private float _fovVelocity;
        private float _currentRoll;
        private float _headbobPhase;
        private float _landingDipPeakMeters;
        private float _landingDipY;
        private Vector3 _visualRootBaseLocalPos;
        private Quaternion _visualRootBaseLocalRot = Quaternion.identity;
        private bool _hasVisualRootBase;
        private Vector3 _appliedFallbackOffset;
        private Vector3 _lastImpulseLocalPos;
        private Vector3 _lastImpulseEulerDegrees;
        private bool _fovInitialized;
        private int _lastManualTickFrame = -1;
        private bool _killFovPulseActive;
        private float _killFovPulseElapsedSec;
        private float _killFovPulsePeakDeg;
        private float _currentKillFovPulseDeg;
        private float _adsSettlePitchDeg;
        private float _adsSettleRollDeg;

        public float CurrentFovDegrees => _currentFov;
        public float CurrentKillFovPulseDegrees => _currentKillFovPulseDeg;
        public float CurrentRollDegrees => _currentRoll;
        public float CurrentLandingDipY => _landingDipY;
        public float CameraMotionScale => _domain.CameraMotionScale;
        public Vector3 CurrentSpatialImpulsePositionOffset => _lastImpulseLocalPos;
        public Vector3 CurrentSpatialImpulseEulerDegrees => _lastImpulseEulerDegrees;
        public float CurrentAdsAmount => _playerController != null ? _playerController.CurrentAdsAmount : 0f;
        public Vector3 SampleWorldPosition =>
            _playerCamera != null
                ? _playerCamera.transform.position
                : (_visualCameraRoot != null ? _visualCameraRoot.position : transform.position);
        public CameraDynamicsTarget LastTarget { get; private set; }

        private void Awake()
        {
            _domain.SetCameraMotionScale(_cameraMotionScale);
            if (_playerController == null)
                _playerController = GetComponent<CoopPlayerController>();
        }

        private void OnEnable()
        {
            CoopSpatialCameraImpulseDirector.RegisterPresenter(this);
        }

        private void OnDisable()
        {
            CoopSpatialCameraImpulseDirector.UnregisterPresenter(this);
            StopLandingDipTween();
            ResetKillFovPulse();
            ResetVisualOffsets();
            if (_playerCamera != null && _playerController != null)
                _playerCamera.fieldOfView = _playerController.BaseFovDegrees;
        }

        private void OnDestroy()
        {
            StopLandingDipTween();
        }

        public void Configure(
            CoopPlayerController controller,
            Camera playerCamera,
            Transform visualCameraRoot,
            CoopViewModelCameraRig viewModelCameraRig = null)
        {
            _playerController = controller;
            _playerCamera = playerCamera;
            _visualCameraRoot = visualCameraRoot;
            _viewModelCameraRig = viewModelCameraRig;
            _domain.SetCameraMotionScale(_cameraMotionScale);

            if (_visualCameraRoot != null && (_playerCamera == null || _visualCameraRoot != _playerCamera.transform))
            {
                _visualRootBaseLocalPos = _visualCameraRoot.localPosition;
                _visualRootBaseLocalRot = _visualCameraRoot.localRotation;
                _hasVisualRootBase = true;
            }
            else
            {
                _hasVisualRootBase = false;
            }

            if (isActiveAndEnabled)
                CoopSpatialCameraImpulseDirector.RegisterPresenter(this);

            if (_playerCamera != null)
            {
                _currentFov = _playerController != null ? _playerController.BaseFovDegrees : _playerCamera.fieldOfView;
                _fovVelocity = 0f;
                _fovInitialized = true;
            }
        }

        public void SetCameraMotionScale(float scale01)
        {
            _cameraMotionScale = Mathf.Clamp01(scale01);
            _domain.SetCameraMotionScale(_cameraMotionScale);
        }

        public void NotifyLandingImpact(float preLandVerticalVelocity)
        {
            if (float.IsNaN(preLandVerticalVelocity) || float.IsInfinity(preLandVerticalVelocity))
                return;

            float impactSpeed = Mathf.Abs(preLandVerticalVelocity);
            if (impactSpeed < 1.5f)
                return;

            float t = Mathf.Clamp01((impactSpeed - 2.0f) / 10.0f);
            float scale = _domain.CameraMotionScale;
            _landingDipPeakMeters = Mathf.Lerp(MinLandingDipMeters, MaxLandingDipMeters, t) * scale;
            if (Mathf.Abs(_landingDipPeakMeters) < 0.001f)
            {
                _landingDipY = 0f;
                return;
            }

            StopLandingDipTween();
            _landingDipTween = Tween.Custom(
                this,
                0f,
                1f,
                LandingDipDurationSeconds,
                ApplyLandingDipCallback,
                Ease.Linear);
        }

        public void TriggerKillFovPulse(float peakDeltaDeg)
        {
            if (float.IsNaN(peakDeltaDeg) || float.IsInfinity(peakDeltaDeg) || Mathf.Abs(peakDeltaDeg) <= 1e-5f)
                return;

            _killFovPulseActive = true;
            _killFovPulseElapsedSec = 0f;
            _killFovPulsePeakDeg = peakDeltaDeg;
            _currentKillFovPulseDeg = 0f;
        }

        public void ResetKillFovPulse()
        {
            _killFovPulseActive = false;
            _killFovPulseElapsedSec = 0f;
            _killFovPulsePeakDeg = 0f;
            _currentKillFovPulseDeg = 0f;
        }

        public void ResetState()
        {
            StopLandingDipTween();
            ResetKillFovPulse();
            ResetVisualOffsets();
            _currentRoll = 0f;
            _headbobPhase = 0f;
            _fovVelocity = 0f;
            _adsSettlePitchDeg = 0f;
            _adsSettleRollDeg = 0f;
            if (_playerController != null)
                _currentFov = _playerController.BaseFovDegrees;
            if (_playerCamera != null)
                _playerCamera.fieldOfView = _currentFov;
            LastTarget = default;
        }

        public void SyncCurrentFovFromExternal(
            float currentFovDegrees,
            float cheekWeldRollDeg = 0f,
            float cheekWeldPitchDeg = 0f)
        {
            float safeFov = (float.IsNaN(currentFovDegrees) || float.IsInfinity(currentFovDegrees))
                ? (_playerController != null ? _playerController.BaseFovDegrees : 78f)
                : currentFovDegrees;
            _currentFov = Mathf.Clamp(safeFov, CameraDynamicsDomain.MinFovDegrees, CameraDynamicsDomain.MaxFovDegrees);
            _fovVelocity = 0f;
            _fovInitialized = true;
            _adsSettleRollDeg = Mathf.Clamp(
                (float.IsNaN(cheekWeldRollDeg) || float.IsInfinity(cheekWeldRollDeg)) ? 0f : cheekWeldRollDeg,
                -2.5f,
                2.5f);
            _adsSettlePitchDeg = Mathf.Clamp(
                (float.IsNaN(cheekWeldPitchDeg) || float.IsInfinity(cheekWeldPitchDeg)) ? 0f : cheekWeldPitchDeg,
                -2.5f,
                2.5f);
            if (_playerCamera != null)
                _playerCamera.fieldOfView = _currentFov;
        }

        public void TickDynamics(float dt)
        {
            _lastManualTickFrame = Time.frameCount;
            StepInternal(dt);
        }

        private void LateUpdate()
        {
            if (_lastManualTickFrame == Time.frameCount)
                return;

            StepInternal(Time.deltaTime);
        }

        private void StepInternal(float dt)
        {
            if (_playerController == null)
            {
                SampleSpatialImpulse(0f, out _lastImpulseLocalPos, out _lastImpulseEulerDegrees);
                ApplyCameraOffsets(0f, _landingDipY, _lastImpulseLocalPos, _lastImpulseEulerDegrees, applyFallbackRotation: true);
                return;
            }

            if (_playerController.IsThirdPersonCameraActive)
                return;

            float safeDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt < 0f) ? 0f : dt;
            float baseFov = _playerController.BaseFovDegrees;
            if (!_fovInitialized)
            {
                _currentFov = baseFov;
                _fovInitialized = true;
            }

            float adsAmount = _playerController.CurrentAdsAmount;
            float adsZoom = _playerController.ActiveAdsZoomMultiplierPublic;
            float walkSpeed = Mathf.Max(0.1f, _playerController.WalkSpeed);
            float speedRatio = _playerController.HorizontalSpeedMps / walkSpeed;

            CoopFirstPersonCameraBob cameraBob = _playerController.FirstPersonCameraBob;
            bool hasDedicatedHeadBob = cameraBob != null && cameraBob.isActiveAndEnabled;
            CameraDynamicsTarget target = _domain.Evaluate(
                baseFovDegrees: baseFov,
                adsZoomMultiplier: adsZoom,
                adsAmount01: adsAmount,
                isGrounded: _playerController.IsGrounded,
                isSprinting: _playerController.IsSprinting,
                isSliding: _playerController.IsSliding,
                isCrouching: _playerController.IsCrouching,
                lateralInput: _playerController.LastLateralInput,
                horizontalSpeedRatio01: speedRatio,
                fovKickDegrees: _playerController.CameraPunchFovKick);
            LastTarget = target;

            float desiredRoll = hasDedicatedHeadBob ? target.SlideRollDegrees : target.TargetRollDegrees;
            if (safeDt > 0f)
            {
                _currentFov = Mathf.SmoothDamp(
                    _currentFov,
                    target.TargetFovDegrees,
                    ref _fovVelocity,
                    Mathf.Max(0.01f, _fovSmoothTimeSeconds),
                    float.PositiveInfinity,
                    safeDt);
                float rollBlend = 1f - Mathf.Exp(-_rollSmoothSpeed * safeDt);
                _currentRoll = Mathf.Lerp(_currentRoll, desiredRoll, rollBlend);
                if (Mathf.Abs(desiredRoll) < 0.001f && Mathf.Abs(_currentRoll) < 0.001f)
                    _currentRoll = 0f;
            }
            else
            {
                _currentFov = target.TargetFovDegrees;
                _currentRoll = desiredRoll;
            }

            if (float.IsNaN(_currentFov) || float.IsInfinity(_currentFov))
            {
                _currentFov = baseFov;
                _fovVelocity = 0f;
            }
            _currentFov = Mathf.Clamp(_currentFov, CameraDynamicsDomain.MinFovDegrees, CameraDynamicsDomain.MaxFovDegrees);

            if (_killFovPulseActive)
            {
                _killFovPulseElapsedSec += Mathf.Clamp(safeDt, 0f, Bo6KillFeelDomain.MaxStepDtSec);
                if (_killFovPulseElapsedSec >= Bo6KillFeelDomain.FovPulseTotalDurationSec)
                {
                    ResetKillFovPulse();
                }
                else
                {
                    _currentKillFovPulseDeg = Bo6KillFeelDomain.EvaluateFovPulseDeltaDeg(
                        _killFovPulseElapsedSec,
                        _killFovPulsePeakDeg);
                }
            }
            else
            {
                _currentKillFovPulseDeg = 0f;
            }

            float rollFovBoost = _playerController.IsRolling
                ? (5.5f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(_playerController.RollProgress01)))
                : 0f;
            float finalFov = Mathf.Clamp(
                _currentFov + _currentKillFovPulseDeg + rollFovBoost,
                CameraDynamicsDomain.MinFovDegrees,
                CameraDynamicsDomain.MaxFovDegrees);

            SampleSpatialImpulse(adsAmount, out _lastImpulseLocalPos, out _lastImpulseEulerDegrees);
            Transform lookPitchTr = _playerController.CameraPitchPivot != null
                ? _playerController.CameraPitchPivot
                : (_playerCamera != null ? _playerCamera.transform : null);
            bool hasDistinctVisualRoot = _visualCameraRoot != null
                && (_playerCamera == null || _visualCameraRoot != _playerCamera.transform)
                && (lookPitchTr == null || _visualCameraRoot != lookPitchTr);

            if (safeDt > 0f && (Mathf.Abs(_adsSettleRollDeg) > 0.0001f || Mathf.Abs(_adsSettlePitchDeg) > 0.0001f))
            {
                float settleDecay = Mathf.Exp(-14f * safeDt);
                _adsSettleRollDeg *= settleDecay;
                _adsSettlePitchDeg *= settleDecay;
                if (Mathf.Abs(_adsSettleRollDeg) < 0.001f) _adsSettleRollDeg = 0f;
                if (Mathf.Abs(_adsSettlePitchDeg) < 0.001f) _adsSettlePitchDeg = 0f;
            }

            if (_playerCamera != null)
                _playerCamera.fieldOfView = finalFov;

            if (lookPitchTr != null)
            {
                float rollTilt = _playerController.RollCameraTiltDegrees;
                float rollPitchNod = _playerController.RollCameraPitchNodDegrees;
                if (hasDistinctVisualRoot)
                {
                    lookPitchTr.localRotation = Quaternion.Euler(
                        _playerController.LookPitchDeg + _playerController.CameraPunchPitch + rollPitchNod + _adsSettlePitchDeg,
                        0f,
                        _playerController.CameraPunchRoll + _currentRoll + rollTilt + _adsSettleRollDeg);
                }
                else
                {
                    lookPitchTr.localRotation = Quaternion.Euler(
                        _playerController.LookPitchDeg + _playerController.CameraPunchPitch + rollPitchNod + _adsSettlePitchDeg + _lastImpulseEulerDegrees.x,
                        _lastImpulseEulerDegrees.y,
                        _playerController.CameraPunchRoll + _currentRoll + rollTilt + _adsSettleRollDeg + _lastImpulseEulerDegrees.z);
                }
            }

            if (_viewModelCameraRig != null)
                _viewModelCameraRig.SyncViewModelFovOnly(finalFov, adsAmount, adsZoom);

            float bobX = 0f;
            float bobY = 0f;
            if (!hasDedicatedHeadBob && target.HeadbobAmplitudeMeters > 0.0001f)
            {
                float bobRate = _playerController.IsSprinting ? 13.5f : 9.2f;
                _headbobPhase += safeDt * bobRate;
                if (_headbobPhase > Mathf.PI * 2f)
                    _headbobPhase -= Mathf.PI * 2f;

                bobX = Mathf.Cos(_headbobPhase * 0.5f) * target.HeadbobAmplitudeMeters * 0.65f;
                bobY = Mathf.Sin(_headbobPhase) * target.HeadbobAmplitudeMeters;
            }

            ApplyCameraOffsets(bobX, bobY + _landingDipY, _lastImpulseLocalPos, _lastImpulseEulerDegrees, applyFallbackRotation: false);
        }

        private void ApplyCameraOffsets(
            float offsetX,
            float offsetY,
            Vector3 impulseLocalPos,
            Vector3 impulseEulerDegrees,
            bool applyFallbackRotation)
        {
            if (_visualCameraRoot != null && (_playerCamera == null || _visualCameraRoot != _playerCamera.transform))
            {
                if (!_hasVisualRootBase)
                {
                    _visualRootBaseLocalPos = _visualCameraRoot.localPosition;
                    _visualRootBaseLocalRot = _visualCameraRoot.localRotation;
                    _hasVisualRootBase = true;
                }
                _visualCameraRoot.localPosition = _visualRootBaseLocalPos + new Vector3(offsetX, offsetY, 0f) + impulseLocalPos;
                _visualCameraRoot.localRotation = _visualRootBaseLocalRot * Quaternion.Euler(impulseEulerDegrees);
                return;
            }

            if (_playerCamera != null)
            {
                Transform camTr = _playerCamera.transform;
                Vector3 nextOffset = new Vector3(offsetX, offsetY, 0f) + impulseLocalPos;
                camTr.localPosition = (camTr.localPosition - _appliedFallbackOffset) + nextOffset;
                _appliedFallbackOffset = nextOffset;
                if (applyFallbackRotation)
                    camTr.localRotation = Quaternion.Euler(impulseEulerDegrees);
            }
        }

        private void SampleSpatialImpulse(
            float adsAmount01,
            out Vector3 clampedLocalPos,
            out Vector3 clampedEulerDegrees)
        {
            clampedLocalPos = Vector3.zero;
            clampedEulerDegrees = Vector3.zero;

            if (_domain.CameraMotionScale <= 0.0001f)
                return;

            CinemachineImpulseManager manager = CinemachineImpulseManager.Instance;
            if (manager == null)
                return;

            bool hasImpulse = manager.GetImpulseAt(
                SampleWorldPosition,
                distance2D: false,
                channelMask: ~0,
                out Vector3 rawPos,
                out Quaternion rawRot);

            if (!hasImpulse)
                return;

            if (!IsFinite(rawPos) || !IsFinite(rawRot))
                return;

            Transform spaceParent = (_visualCameraRoot != null && _visualCameraRoot.parent != null)
                ? _visualCameraRoot.parent
                : (_playerCamera != null && _playerCamera.transform.parent != null ? _playerCamera.transform.parent : null);

            Vector3 localPos = spaceParent != null ? spaceParent.InverseTransformVector(rawPos) : rawPos;

            float ceilingScale = _domain.CameraMotionScale * SpatialTraumaImpulseDomain.ComputeAdsScale(adsAmount01);
            float posLimit = SpatialTraumaImpulseDomain.MaxPositionOffsetMeters * ceilingScale;
            float rotLimit = SpatialTraumaImpulseDomain.MaxRotationDegrees * ceilingScale;

            float mag = localPos.magnitude;
            if (mag > 0.00001f)
            {
                float clampedMag = SpatialTraumaImpulseDomain.SoftClamp(mag, posLimit);
                localPos *= clampedMag / mag;
            }
            else
            {
                localPos = Vector3.zero;
            }

            Vector3 rawEuler = rawRot.eulerAngles;
            float pitch = NormalizeSignedAngle(rawEuler.x);
            float yaw = NormalizeSignedAngle(rawEuler.y);
            float roll = NormalizeSignedAngle(rawEuler.z);

            if (localPos.sqrMagnitude > 0.00000001f)
            {
                pitch += (-localPos.y * 28f) + (localPos.z * 18f);
                roll += -localPos.x * 38f;
            }

            clampedLocalPos = localPos;
            clampedEulerDegrees = new Vector3(
                SpatialTraumaImpulseDomain.SoftClamp(pitch, rotLimit),
                SpatialTraumaImpulseDomain.SoftClamp(yaw, rotLimit),
                SpatialTraumaImpulseDomain.SoftClamp(roll, rotLimit));
        }

        private static float NormalizeSignedAngle(float degrees)
        {
            float angle = degrees % 360f;
            if (angle > 180f) angle -= 360f;
            if (angle < -180f) angle += 360f;
            return angle;
        }

        private static bool IsFinite(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsInfinity(v.x) ||
                     float.IsNaN(v.y) || float.IsInfinity(v.y) ||
                     float.IsNaN(v.z) || float.IsInfinity(v.z));
        }

        private static bool IsFinite(Quaternion q)
        {
            return !(float.IsNaN(q.x) || float.IsInfinity(q.x) ||
                     float.IsNaN(q.y) || float.IsInfinity(q.y) ||
                     float.IsNaN(q.z) || float.IsInfinity(q.z) ||
                     float.IsNaN(q.w) || float.IsInfinity(q.w));
        }

        private void ResetVisualOffsets()
        {
            _landingDipY = 0f;
            _landingDipPeakMeters = 0f;
            _lastImpulseLocalPos = Vector3.zero;
            _lastImpulseEulerDegrees = Vector3.zero;
            if (_hasVisualRootBase && _visualCameraRoot != null)
            {
                _visualCameraRoot.localPosition = _visualRootBaseLocalPos;
                _visualCameraRoot.localRotation = _visualRootBaseLocalRot;
            }

            if (_playerCamera != null && _appliedFallbackOffset.sqrMagnitude > 0f)
            {
                _playerCamera.transform.localPosition -= _appliedFallbackOffset;
            }
            _appliedFallbackOffset = Vector3.zero;
        }

        private void ApplyLandingDipProgress(float progress01)
        {
            float p = Mathf.Clamp01(progress01);
            // Fast 30% downward compression followed by smooth 70% spring recovery.
            float curve = p < 0.30f
                ? Mathf.Sin((p / 0.30f) * Mathf.PI * 0.5f)
                : Mathf.Cos(((p - 0.30f) / 0.70f) * Mathf.PI * 0.5f);
            _landingDipY = _landingDipPeakMeters * Mathf.Max(0f, curve);
        }

        private void StopLandingDipTween()
        {
            if (_landingDipTween.isAlive)
                _landingDipTween.Stop();
        }
    }
}
