using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Distance-driven biomechanical gait cadence driver (S-CHAR-05).
    /// Computes horizontal speed, strafe speed, and smoothed forward acceleration from locomotion
    /// with 0 B/frame GC, stepping GaitCadenceSolver and firing deterministic OnFootstepStrike events.
    /// </summary>
    [DefaultExecutionOrder(30)]
    [DisallowMultipleComponent]
    public sealed class CoopGaitCadenceDriver : MonoBehaviour
    {
        [SerializeField] private CoopPlayerController _playerController;
        [SerializeField] private ViewModelMotionProfile _activeProfile;

        private GaitCadenceSolver _solver;
        private GaitCadenceConfig _fallbackConfig = GaitCadenceConfig.CreateDefault();
        private GaitStepOutput _latestOutput;

        private Vector3 _prevHorizontalVelocity;
        private bool _hasPrevVelocity;
        private float _smoothedForwardAccel;
        private float _horizontalSpeedMps;
        private float _strafeSpeedMps;
        private int _lastStepFrame = -1;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public event Action<FootSide, float> OnFootstepStrike;
        public event Action<bool, float> OnFootstepPlanted;

        public GaitStepOutput LatestOutput => _latestOutput;
        public float StridePhaseRad => _solver.StridePhaseRad;
        public float HorizontalSpeedMps => _horizontalSpeedMps;
        public float StrafeSpeedMps => _strafeSpeedMps;
        public float ForwardAccelMps2 => _smoothedForwardAccel;
        public ViewModelMotionProfile ActiveProfile => _activeProfile;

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
            if (_playerController == null)
                _playerController = GetComponent<CoopPlayerController>();
            ApplyLocalOwnershipGuard();
        }

        private void OnEnable()
        {
            ApplyLocalOwnershipGuard();
        }

        private void OnDisable()
        {
            ResetGait();
        }

        private void OnDestroy()
        {
            OnFootstepStrike = null;
            OnFootstepPlanted = null;
            ResetGait();
        }

#if LS_HAS_NGO
        public void NotifyNetworkDespawn()
        {
            OnFootstepStrike = null;
            OnFootstepPlanted = null;
            ResetGait();
        }
#endif

        public void Configure(CoopPlayerController playerController, ViewModelMotionProfile activeProfile = null)
        {
            _playerController = playerController;
            if (activeProfile != null)
                _activeProfile = activeProfile;
            ApplyLocalOwnershipGuard();
        }

        public void SetActiveProfile(ViewModelMotionProfile profile)
        {
            _activeProfile = profile;
        }

        public bool ApplyLocalOwnershipGuard()
        {
            bool localOwner = IsActiveLocalOwner;
            if (!localOwner && enabled)
                enabled = false;
            return localOwner;
        }

        public void ResetGait()
        {
            _solver.Reset();
            _latestOutput = default;
            _prevHorizontalVelocity = Vector3.zero;
            _hasPrevVelocity = false;
            _smoothedForwardAccel = 0f;
            _horizontalSpeedMps = 0f;
            _strafeSpeedMps = 0f;
            _lastStepFrame = -1;
        }

        private void Update()
        {
            if (!IsActiveLocalOwner)
            {
                enabled = false;
                return;
            }

            if (_playerController == null || _lastStepFrame == Time.frameCount)
                return;

            Vector3 horizVel = _playerController.transform.forward * 0f;
            // Fallback when CoopPlayerController does not call StepGait directly this frame
            if (_playerController.HorizontalSpeedMps > 0.0001f)
                horizVel = _playerController.transform.forward * _playerController.HorizontalSpeedMps;

            StepGait(
                horizVel,
                _playerController.transform.forward,
                _playerController.transform.right,
                _playerController.IsGrounded,
                _playerController.IsCrouching,
                _playerController.IsSprinting,
                _playerController.CurrentAdsAmount,
                Time.deltaTime);
        }

        public GaitStepOutput StepGait(
            Vector3 horizontalVelocity,
            Vector3 playerForward,
            Vector3 playerRight,
            bool isGrounded,
            bool isCrouching,
            bool isSprinting,
            float adsAlpha,
            float dt)
        {
            _lastStepFrame = Time.frameCount;

            float clampedDt = Mathf.Clamp(
                (float.IsNaN(dt) || float.IsInfinity(dt)) ? 0f : dt,
                0f,
                GaitCadenceSolver.MaxStepSeconds);

            Vector3 flatVel = new Vector3(horizontalVelocity.x, 0f, horizontalVelocity.z);
            float speed = Mathf.Sqrt(flatVel.x * flatVel.x + flatVel.z * flatVel.z);

            Vector3 fwd = new Vector3(playerForward.x, 0f, playerForward.z);
            if (fwd.sqrMagnitude > 0.0001f)
                fwd.Normalize();
            else
                fwd = Vector3.forward;

            Vector3 right = new Vector3(playerRight.x, 0f, playerRight.z);
            if (right.sqrMagnitude > 0.0001f)
                right.Normalize();
            else
                right = Vector3.right;

            float strafeSpeed = Vector3.Dot(flatVel, right);
            float forwardSpeed = Vector3.Dot(flatVel, fwd);

            if (!_hasPrevVelocity || clampedDt <= 0.0001f)
            {
                _prevHorizontalVelocity = flatVel;
                _hasPrevVelocity = true;
                if (clampedDt <= 0.0001f)
                    _smoothedForwardAccel = 0f;
            }
            else
            {
                float prevForwardSpeed = Vector3.Dot(_prevHorizontalVelocity, fwd);
                float rawAccel = (forwardSpeed - prevForwardSpeed) / clampedDt;
                float clampedAccel = Mathf.Clamp(rawAccel, -24f, 24f);
                float accelBlend = 1f - Mathf.Exp(-14f * clampedDt);
                _smoothedForwardAccel = Mathf.Lerp(_smoothedForwardAccel, clampedAccel, accelBlend);
                _prevHorizontalVelocity = flatVel;
            }

            _horizontalSpeedMps = speed;
            _strafeSpeedMps = strafeSpeed;

            GaitCadenceConfig cfg = _activeProfile != null
                ? _activeProfile.BuildGaitCadenceConfig()
                : _fallbackConfig;

            _latestOutput = _solver.Step(
                in cfg,
                speed,
                strafeSpeed,
                _smoothedForwardAccel,
                isGrounded,
                isCrouching,
                isSprinting,
                adsAlpha,
                clampedDt);

            if (_latestOutput.TriggeredFootstep || _latestOutput.FootstepEvent != FootstepEvent.None)
            {
                bool isLeft = _latestOutput.FootstepEvent != FootstepEvent.None
                    ? _latestOutput.FootstepEvent == FootstepEvent.LeftPlanted
                    : _latestOutput.LastFootSide == FootSide.Left;
                float strength = _latestOutput.ImpactStrength > 0.0001f
                    ? _latestOutput.ImpactStrength
                    : _latestOutput.NormalizedSpreadContribution;
                OnFootstepPlanted?.Invoke(isLeft, strength);
                OnFootstepStrike?.Invoke(_latestOutput.LastFootSide, strength);
            }

            return _latestOutput;
        }
    }
}
