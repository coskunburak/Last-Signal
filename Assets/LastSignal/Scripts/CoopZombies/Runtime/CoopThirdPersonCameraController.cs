using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Over-the-shoulder (OTS) third-person camera rig, two-stage sphere wall-collision solver,
    /// and crosshair-to-3D-world target convergence controller.
    /// Zero steady-state per-frame heap allocations (uses NonAlloc casts).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(72)]
    public sealed class CoopThirdPersonCameraController : MonoBehaviour
    {
        private const int RayBufferCapacity = 24;

        private readonly RaycastHit[] _sphereHits = new RaycastHit[RayBufferCapacity];
        private readonly RaycastHit[] _aimHits = new RaycastHit[RayBufferCapacity];

        private ThirdPersonCameraConfig _config = ThirdPersonCameraConfig.Default;
        private ThirdPersonCameraState _state;

        private CoopPlayerController _player;
        private Camera _playerCamera;
        private CoopThirdPersonBodyController _bodyController;
        private CoopDualRigVisibilityController _dualRigVisibility;
        private Transform _interactionProbeTransform;

        private bool _wasActiveLastFrame;
        private bool _hasSavedFpPose;
        private Vector3 _savedFpLocalPos;
        private Quaternion _savedFpLocalRot = Quaternion.identity;
        private float _savedFpFov = 78f;
        private float _savedFpNearClip = 0.05f;
        private float _shoulderSideSign = 1f;
        private float _smoothedLateralOffset;
        private bool _lateralInitialized;

        private Vector3 _lastCamPos;
        private Quaternion _lastCamRot = Quaternion.identity;
        private float _lastCamFov = 78f;
        private int _lastStepFrame = -1;

        private float _cameraYawDegrees;
        private bool _orbitYawInitialized;
        private bool _isFreeLooking;
        private float _freeLookMoveBasisYawDegrees;
        private float _freeLookHoldSeconds;
        private bool _freeLookMouseMoved;

        public bool IsThirdPersonActive { get; private set; }
        public bool IsThirdPersonModePreferred => _dualRigVisibility != null && _dualRigVisibility.IsThirdPersonDebugActive;
        public bool IsFirstPersonAdsOverrideActive { get; private set; }
        public bool IsThirdPersonCameraControllingPose => IsThirdPersonActive && !IsFirstPersonAdsOverrideActive;
        public ThirdPersonCameraViewPhase CurrentViewPhase { get; private set; }
        public float ShoulderSideSign => _shoulderSideSign;
        public float CameraYawDegrees => _cameraYawDegrees;
        public bool IsFreeLooking => _isFreeLooking;
        public float MovementBasisYawDegrees => _isFreeLooking ? _freeLookMoveBasisYawDegrees : _cameraYawDegrees;
        public Vector3 CurrentPivotWorldPos { get; private set; }
        public Vector3 CurrentAimWorldPoint { get; private set; }
        public Vector3 CurrentAimDirection { get; private set; } = Vector3.forward;
        public float CurrentConvergenceDistance { get; private set; }
        public ThirdPersonCameraConfig Config => _config;
        public Transform InteractionProbeTransform => _interactionProbeTransform;
        public ThirdPersonCameraSolveResult LastSolveResult { get; private set; }

        public void InitializeOrbitYaw(float yawDegrees)
        {
            _cameraYawDegrees = ThirdPersonCameraDomain.NormalizeDegrees360(yawDegrees);
            _orbitYawInitialized = true;
            _isFreeLooking = false;
            _freeLookMoveBasisYawDegrees = _cameraYawDegrees;
            _freeLookHoldSeconds = 0f;
            _freeLookMouseMoved = false;
        }

        public void SetOrbitYaw(float yawDegrees)
        {
            _cameraYawDegrees = ThirdPersonCameraDomain.NormalizeDegrees360(yawDegrees);
            _orbitYawInitialized = true;
        }

        public void AddOrbitYawDelta(float deltaYawDegrees)
        {
            if (!_orbitYawInitialized && _player != null)
                InitializeOrbitYaw(_player.transform.eulerAngles.y);

            _cameraYawDegrees = ThirdPersonCameraDomain.StepCameraOrbitYaw(_cameraYawDegrees, deltaYawDegrees);
            if (_isFreeLooking && Mathf.Abs(deltaYawDegrees) > 0.15f)
                _freeLookMouseMoved = true;
        }

        public void SetFreeLookState(bool active)
        {
            if (active && !_isFreeLooking)
            {
                if (!_orbitYawInitialized && _player != null)
                    InitializeOrbitYaw(_player.transform.eulerAngles.y);

                _freeLookMoveBasisYawDegrees = _cameraYawDegrees;
                _freeLookHoldSeconds = 0f;
                _freeLookMouseMoved = false;
            }
            _isFreeLooking = active;
        }

        public void ToggleShoulderSide()
        {
            _shoulderSideSign = _shoulderSideSign < 0f ? 1f : -1f;
        }

        public void SetShoulderSide(bool rightShoulder)
        {
            _shoulderSideSign = rightShoulder ? 1f : -1f;
        }

        public void SetConfig(in ThirdPersonCameraConfig config)
        {
            _config = config;
        }

        public void Configure(
            CoopPlayerController player,
            Camera playerCamera,
            CoopThirdPersonBodyController bodyController,
            CoopDualRigVisibilityController dualRigVisibility)
        {
            _player = player;
            _playerCamera = playerCamera;
            _bodyController = bodyController;
            _dualRigVisibility = dualRigVisibility;

            if (_interactionProbeTransform == null && _player != null)
            {
                GameObject probeGo = new GameObject("TPS_InteractionProbe");
                probeGo.transform.SetParent(_player.transform, false);
                probeGo.hideFlags = HideFlags.DontSave;
                _interactionProbeTransform = probeGo.transform;
            }
        }

        public void StepThirdPersonCameraImmediate(float deltaTime)
        {
            if (IsThirdPersonModePreferred && !IsFirstPersonAdsOverrideActive && _player != null && _player.CursorLocked)
            {
                Keyboard kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.bKey.wasPressedThisFrame)
                        ToggleShoulderSide();

                    if (kb.leftAltKey.wasPressedThisFrame && !_player.IsThirdPersonCombatLocked)
                        SetFreeLookState(true);

                    if (kb.leftAltKey.isPressed && _isFreeLooking)
                    {
                        if (_player.IsThirdPersonCombatLocked)
                            SetFreeLookState(false);
                        else
                            _freeLookHoldSeconds += Mathf.Max(0f, deltaTime);
                    }

                    if (kb.leftAltKey.wasReleasedThisFrame || (!kb.leftAltKey.isPressed && _isFreeLooking))
                    {
                        if (_isFreeLooking && _freeLookHoldSeconds < 0.22f && !_freeLookMouseMoved)
                            ToggleShoulderSide();
                        SetFreeLookState(false);
                    }
                }
            }
            else if (_isFreeLooking)
            {
                SetFreeLookState(false);
            }

            float baseFov = _player != null && _player.BaseFovDegrees > 30f ? _player.BaseFovDegrees : _savedFpFov;
            float pitchWithPunch = _player != null ? (_player.LookPitchDeg + _player.CameraPunchPitchDegrees) : 0f;
            ThirdPersonCameraInput input = _player != null
                ? new ThirdPersonCameraInput(
                    deltaTime,
                    pitchWithPunch,
                    _player.CurrentAdsAmount,
                    _player.IsSprinting,
                    _player.IsCrouching,
                    _player.IsSliding,
                    _player.IsProne,
                    _player.IsDowned,
                    baseFov,
                    wantsFirstPersonAds: false,
                    _shoulderSideSign)
                : new ThirdPersonCameraInput(deltaTime, 0f, 0f, false, false, false, false, false, baseFov, false, _shoulderSideSign);

            StepThirdPersonCameraWithInput(in input);
        }

        public void StepThirdPersonCameraWithInput(in ThirdPersonCameraInput input)
        {
            _lastStepFrame = Time.frameCount;

            if (_player == null || _playerCamera == null)
            {
                IsThirdPersonActive = false;
                IsFirstPersonAdsOverrideActive = false;
                CurrentViewPhase = ThirdPersonCameraViewPhase.Disabled;
                return;
            }

            bool shouldBeActive = IsThirdPersonModePreferred;
            if (!shouldBeActive)
            {
                RestoreFirstPersonCameraIfNeeded();
                return;
            }

            Transform camTr = _playerCamera.transform;
            if (!_wasActiveLastFrame)
            {
                CaptureFirstPersonCameraPose(camTr);
                _state.Reset();
                _smoothedLateralOffset = 0f;
                _lateralInitialized = false;
                _wasActiveLastFrame = true;
            }

            if (IsFirstPersonAdsOverrideActive && !input.WantsFirstPersonAds)
                _state.SmoothedFovDegrees = Mathf.Clamp(_playerCamera.fieldOfView, 35f, 115f);

            ThirdPersonCameraSolveResult solve = ThirdPersonCameraDomain.Step(ref _state, in input, in _config);
            LastSolveResult = solve;
            CurrentViewPhase = solve.Phase;

            if (solve.UseFirstPersonPresentation)
            {
                if (!IsFirstPersonAdsOverrideActive)
                {
                    RestoreSavedFirstPersonLocalTransformOnly();
                    if (_bodyController != null && _bodyController.TacticalRigDriver != null)
                        _bodyController.TacticalRigDriver.SetWorldAimTargetOverride(false, default);
                    _dualRigVisibility?.SetCameraTooCloseHideBody(false);
                    _dualRigVisibility?.SetFirstPersonAdsOverride(true);
                    _player.CameraDynamics?.SyncCurrentFovFromExternal(
                        _lastCamFov,
                        cheekWeldRollDeg: 0.85f * _shoulderSideSign,
                        cheekWeldPitchDeg: -0.55f);
                    _player.WeaponGrip?.SnapAdsMinimum(0.85f);
                    _player.WeaponGrip?.TriggerThirdPersonAdsEntrance(0.16f);
                    _player.ProceduralViewModelAnimator?.TriggerThirdPersonAdsEntrance(0.16f);
                    IsFirstPersonAdsOverrideActive = true;
                }

                IsThirdPersonActive = false;
                return;
            }

            if (IsFirstPersonAdsOverrideActive)
            {
                IsFirstPersonAdsOverrideActive = false;
                _dualRigVisibility?.SetFirstPersonAdsOverride(false);
            }
            else if (_dualRigVisibility != null && _dualRigVisibility.IsFirstPersonAdsOverrideActive)
            {
                _dualRigVisibility.SetFirstPersonAdsOverride(false);
            }

            IsThirdPersonActive = true;

            if (!_orbitYawInitialized)
                InitializeOrbitYaw(_player.transform.eulerAngles.y);

            Quaternion yawRot = Quaternion.Euler(0f, _cameraYawDegrees, 0f);
            Vector3 camPlanarRight = yawRot * Vector3.right;
            Vector3 playerPos = _player.transform.position;
            Vector3 neckOrigin = playerPos + Vector3.up * solve.LocalPivotOffset.Y;
            Vector3 safePivot = ResolveSafeShoulderPivot(neckOrigin, camPlanarRight, solve.LocalPivotOffset.X, input.DeltaTime);
            CurrentPivotWorldPos = safePivot;

            Quaternion lookRot = Quaternion.Euler(solve.ClampedPitchDegrees, _cameraYawDegrees, 0f);
            Vector3 camForward = lookRot * Vector3.forward;
            Vector3 camBack = -camForward;

            float targetCollisionDist = ResolveArmCollisionDistance(neckOrigin, safePivot, camBack, solve.DesiredDistanceMeters);
            float resolvedDistance = ThirdPersonCameraDomain.StepCollisionDistance(
                ref _state,
                targetCollisionDist,
                input.DeltaTime,
                in _config);

            if (resolvedDistance < 0.42f)
                _dualRigVisibility?.SetCameraTooCloseHideBody(true);
            else if (resolvedDistance >= 0.48f)
                _dualRigVisibility?.SetCameraTooCloseHideBody(false);

            Vector3 finalCamPos = safePivot + camBack * resolvedDistance;
            _lastCamPos = finalCamPos;
            _lastCamRot = lookRot;
            _lastCamFov = solve.TargetFovDegrees;

            camTr.SetPositionAndRotation(finalCamPos, lookRot);
            _playerCamera.fieldOfView = solve.TargetFovDegrees;
            float baseNearClip = _savedFpNearClip > 0.005f ? _savedFpNearClip : 0.05f;
            _playerCamera.nearClipPlane = Mathf.Min(baseNearClip, 0.06f);

            UpdateCrosshairConvergence(safePivot, finalCamPos, camForward, resolvedDistance, solve.Phase);
            UpdateInteractionProbeTransform(safePivot, camForward);
        }

        private void LateUpdate()
        {
            if (_player == null || _playerCamera == null)
                return;

            bool shouldBeActive = IsThirdPersonModePreferred;
            if (!shouldBeActive)
            {
                if (_wasActiveLastFrame || IsThirdPersonActive || IsFirstPersonAdsOverrideActive)
                    RestoreFirstPersonCameraIfNeeded();
                return;
            }

            if (_lastStepFrame != Time.frameCount)
            {
                StepThirdPersonCameraImmediate(Time.deltaTime);
                return;
            }

            if (IsFirstPersonAdsOverrideActive)
                return;

            _playerCamera.transform.SetPositionAndRotation(_lastCamPos, _lastCamRot);
            _playerCamera.fieldOfView = _lastCamFov;
        }

        public void RestoreFirstPersonCameraIfNeeded()
        {
            bool wasControllingOrOverride = _wasActiveLastFrame || IsThirdPersonActive || IsFirstPersonAdsOverrideActive;
            _wasActiveLastFrame = false;
            IsThirdPersonActive = false;
            IsFirstPersonAdsOverrideActive = false;
            CurrentViewPhase = ThirdPersonCameraViewPhase.Disabled;
            _smoothedLateralOffset = 0f;
            _lateralInitialized = false;
            _isFreeLooking = false;
            _orbitYawInitialized = false;
            _freeLookHoldSeconds = 0f;
            _freeLookMouseMoved = false;
            _state.Reset();
            _dualRigVisibility?.SetCameraTooCloseHideBody(false);
            _dualRigVisibility?.SetFirstPersonAdsOverride(false);

            if (!wasControllingOrOverride)
                return;

            if (_bodyController != null && _bodyController.TacticalRigDriver != null)
                _bodyController.TacticalRigDriver.SetWorldAimTargetOverride(false, default);

            if (_hasSavedFpPose && _playerCamera != null)
            {
                Transform camTr = _playerCamera.transform;
                camTr.localPosition = _savedFpLocalPos;
                camTr.localRotation = _savedFpLocalRot;
                _playerCamera.fieldOfView = _savedFpFov > 30f ? _savedFpFov : (_player != null ? _player.BaseFovDegrees : 78f);
                _playerCamera.nearClipPlane = _savedFpNearClip > 0.005f ? _savedFpNearClip : 0.05f;
                _hasSavedFpPose = false;
            }
        }

        private void RestoreSavedFirstPersonLocalTransformOnly()
        {
            if (!_hasSavedFpPose || _playerCamera == null)
                return;

            Transform camTr = _playerCamera.transform;
            camTr.localPosition = _savedFpLocalPos;
            camTr.localRotation = _savedFpLocalRot;
            _playerCamera.nearClipPlane = _savedFpNearClip > 0.005f ? _savedFpNearClip : 0.05f;
        }

        /// <summary>
        /// Computes a world-space shot ray originating from the player's visible 3P muzzle (or safe shoulder plane)
        /// and aimed strictly at the converged crosshair world target.
        /// </summary>
        public Ray ComputeAimConvergedShotRay(Vector3 fallbackOrigin, Vector3 fallbackDirection)
        {
            if (!IsThirdPersonActive || _playerCamera == null)
                return new Ray(fallbackOrigin, fallbackDirection.sqrMagnitude > 0.0001f ? fallbackDirection.normalized : Vector3.forward);

            Vector3 targetPoint = CurrentAimWorldPoint;
            Vector3 origin = ResolveShotRayOrigin();

            Vector3 toTarget = targetPoint - origin;
            if (toTarget.sqrMagnitude < 0.04f)
            {
                Vector3 camFwd = _playerCamera.transform.forward;
                return new Ray(origin, camFwd.sqrMagnitude > 0.0001f ? camFwd.normalized : Vector3.forward);
            }

            return new Ray(origin, toTarget.normalized);
        }

        public Vector3 ResolveWorldMuzzleOrigin(Vector3 fallbackOrigin)
        {
            if (_bodyController != null && _bodyController.ActiveWorldWeaponMuzzle != null)
                return _bodyController.ActiveWorldWeaponMuzzle.position;
            return fallbackOrigin;
        }

        private Vector3 ResolveShotRayOrigin()
        {
            Vector3 forward = _playerCamera != null ? _playerCamera.transform.forward : transform.forward;
            if (CurrentPivotWorldPos != Vector3.zero)
                return CurrentPivotWorldPos + forward * 0.42f;

            if (_bodyController != null && _bodyController.ActiveWorldWeaponMuzzle != null)
            {
                Vector3 muzzlePos = _bodyController.ActiveWorldWeaponMuzzle.position;
                if (Vector3.Dot(CurrentAimWorldPoint - muzzlePos, forward) > 0.25f)
                    return muzzlePos;
            }

            return (_player != null ? _player.transform.position + Vector3.up * 1.45f : transform.position + Vector3.up * 1.45f) + forward * 0.42f;
        }

        private void CaptureFirstPersonCameraPose(Transform camTr)
        {
            _savedFpLocalPos = camTr.localPosition;
            _savedFpLocalRot = camTr.localRotation;
            _savedFpFov = _player != null && _player.BaseFovDegrees > 30f
                ? _player.BaseFovDegrees
                : _playerCamera.fieldOfView;
            _savedFpNearClip = _playerCamera.nearClipPlane > 0.005f ? _playerCamera.nearClipPlane : 0.05f;
            _hasSavedFpPose = true;
        }

        private Vector3 ResolveSafeShoulderPivot(Vector3 neckOrigin, Vector3 rightDir, float signedRightOffsetMeters, float dt)
        {
            float targetOffset = signedRightOffsetMeters;
            if (Mathf.Abs(signedRightOffsetMeters) > 0.001f)
            {
                Vector3 castDir = signedRightOffsetMeters >= 0f ? rightDir : -rightDir;
                float castDist = Mathf.Abs(signedRightOffsetMeters);
                int mask = BuildWallCollisionLayerMask();

                const float stage1Radius = 0.20f;
                const float stage1Padding = 0.10f;
                int hitCount = Physics.SphereCastNonAlloc(
                    neckOrigin,
                    stage1Radius,
                    castDir,
                    _sphereHits,
                    castDist + stage1Padding,
                    mask,
                    QueryTriggerInteraction.Ignore);

                float closestDist = float.MaxValue;
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit hit = _sphereHits[i];
                    if (IsIgnoredWallCollider(hit.collider))
                        continue;
                    if (hit.distance < closestDist)
                        closestDist = hit.distance;
                }

                if (closestDist < float.MaxValue)
                {
                    float safeMag = Mathf.Min(castDist, Mathf.Max(0f, closestDist - stage1Padding));
                    targetOffset = (signedRightOffsetMeters >= 0f ? 1f : -1f) * safeMag;
                }
            }

            if (!_lateralInitialized || dt <= 0f)
            {
                _smoothedLateralOffset = targetOffset;
                _lateralInitialized = true;
            }
            else
            {
                float speed = Mathf.Abs(targetOffset) < Mathf.Abs(_smoothedLateralOffset) ? 30f : 10f;
                float alpha = 1f - Mathf.Exp(-speed * Mathf.Min(dt, 0.1f));
                _smoothedLateralOffset = Mathf.Lerp(_smoothedLateralOffset, targetOffset, alpha);
            }

            return neckOrigin + rightDir * _smoothedLateralOffset;
        }

        private float ResolveArmCollisionDistance(Vector3 neckOrigin, Vector3 safePivot, Vector3 camBack, float desiredDistance)
        {
            int mask = BuildWallCollisionLayerMask();
            const float stage2Radius = 0.18f;
            float wallPad = Mathf.Max(0.10f, _config.CollisionWallPaddingMeters);
            float probeDist = desiredDistance + wallPad;

            int hitCount = Physics.SphereCastNonAlloc(
                safePivot,
                stage2Radius,
                camBack,
                _sphereHits,
                probeDist,
                mask,
                QueryTriggerInteraction.Ignore);

            float sphereClosestDist = float.MaxValue;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _sphereHits[i];
                if (IsIgnoredWallCollider(hit.collider))
                    continue;

                if (hit.distance <= 0.0001f && hit.point == Vector3.zero)
                {
                    sphereClosestDist = Mathf.Min(sphereClosestDist, _config.MinCollisionDistanceMeters);
                    continue;
                }

                if (hit.distance < sphereClosestDist)
                    sphereClosestDist = hit.distance;
            }

            float sphereResolved = sphereClosestDist < float.MaxValue
                ? Mathf.Clamp(sphereClosestDist - wallPad, 0.06f, desiredDistance)
                : desiredDistance;

            // Capsule-safe fallback ray from neckOrigin toward desired camera position to catch thin crate corners.
            Vector3 desiredCamPos = safePivot + camBack * sphereResolved;
            Vector3 neckToCam = desiredCamPos - neckOrigin;
            float neckRayDist = neckToCam.magnitude;
            float rayResolved = sphereResolved;
            if (neckRayDist > 0.01f)
            {
                Vector3 neckRayDir = neckToCam / neckRayDist;
                int rayCount = Physics.RaycastNonAlloc(
                    neckOrigin,
                    neckRayDir,
                    _sphereHits,
                    neckRayDist + wallPad,
                    mask,
                    QueryTriggerInteraction.Ignore);

                float closestNeckHit = float.MaxValue;
                Vector3 closestNeckPoint = desiredCamPos;
                for (int i = 0; i < rayCount; i++)
                {
                    RaycastHit hit = _sphereHits[i];
                    if (IsIgnoredWallCollider(hit.collider))
                        continue;
                    if (hit.distance < closestNeckHit)
                    {
                        closestNeckHit = hit.distance;
                        closestNeckPoint = hit.point;
                    }
                }

                if (closestNeckHit < float.MaxValue)
                {
                    float projectedArmDist = Vector3.Dot(closestNeckPoint - safePivot, camBack) - wallPad;
                    rayResolved = Mathf.Clamp(projectedArmDist, 0.06f, desiredDistance);
                }
            }

            return Mathf.Min(sphereResolved, rayResolved);
        }

        private void UpdateCrosshairConvergence(
            Vector3 safePivot,
            Vector3 camPos,
            Vector3 camForward,
            float cameraToPivotDistance,
            ThirdPersonCameraViewPhase viewPhase)
        {
            Ray centerRay = new Ray(camPos, camForward);
            int aimMask = BuildAimRaycastLayerMask();
            float maxDist = _config.MaxConvergenceDistanceMeters;

            int hitCount = Physics.RaycastNonAlloc(
                centerRay,
                _aimHits,
                maxDist,
                aimMask,
                QueryTriggerInteraction.Ignore);

            bool hasForwardHit = false;
            float bestDist = float.MaxValue;
            Vector3 bestPoint = camPos + camForward * maxDist;

            // Plane strictly in front of shoulder/player center so walls behind camera or beside back are never targeted.
            Vector3 frontPlaneOrigin = safePivot + camForward * 0.25f;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _aimHits[i];
                if (IsPlayerOwnCollider(hit.collider))
                    continue;

                if (hit.distance <= cameraToPivotDistance + 0.15f)
                    continue;

                if (Vector3.Dot(hit.point - frontPlaneOrigin, camForward) <= 0.10f)
                    continue;

                if (hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    bestPoint = hit.point;
                    hasForwardHit = true;
                }
            }

            float resolvedForwardDist = ThirdPersonCameraDomain.ResolveConvergenceDistance(
                hasForwardHit,
                hasForwardHit ? bestDist : maxDist,
                cameraToPivotDistance,
                in _config);

            Vector3 aimWorldPoint = hasForwardHit
                ? bestPoint
                : camPos + camForward * resolvedForwardDist;

            // Ensure target never collapses too close behind player muzzle when grazing walls.
            if (Vector3.Dot(aimWorldPoint - frontPlaneOrigin, camForward) < _config.MinConvergenceDistanceMeters)
            {
                aimWorldPoint = safePivot + camForward * Mathf.Max(_config.MinConvergenceDistanceMeters, cameraToPivotDistance * 0.65f);
            }

            CurrentAimWorldPoint = aimWorldPoint;
            CurrentConvergenceDistance = Vector3.Distance(safePivot, aimWorldPoint);
            Vector3 dir = aimWorldPoint - safePivot;
            CurrentAimDirection = dir.sqrMagnitude > 0.0001f ? dir.normalized : camForward;

            if (_bodyController != null && _bodyController.TacticalRigDriver != null)
            {
                bool shouldDriveBodyAimIk = _player == null
                    || !_isFreeLooking
                    || _player.IsThirdPersonCombatLocked
                    || viewPhase == ThirdPersonCameraViewPhase.ThirdPersonAds;
                _bodyController.TacticalRigDriver.SetWorldAimTargetOverride(
                    shouldDriveBodyAimIk,
                    shouldDriveBodyAimIk ? aimWorldPoint : default);
            }
        }

        private void UpdateInteractionProbeTransform(Vector3 safePivot, Vector3 camForward)
        {
            if (_interactionProbeTransform == null)
                return;

            _interactionProbeTransform.SetPositionAndRotation(
                safePivot,
                Quaternion.LookRotation(camForward, Vector3.up));
        }

        private int BuildWallCollisionLayerMask()
        {
            int mask = Physics.DefaultRaycastLayers;
            mask &= ~(1 << 2); // Ignore Raycast
            if (CoopDualRigLayers.IsValid)
            {
                mask &= ~(1 << CoopDualRigLayers.FpViewModelLayer);
                mask &= ~(1 << CoopDualRigLayers.TpLocalBodyLayer);
            }
            return mask;
        }

        private int BuildAimRaycastLayerMask()
        {
            int mask = Physics.DefaultRaycastLayers;
            mask &= ~(1 << 2); // Ignore Raycast
            if (CoopDualRigLayers.IsValid)
            {
                mask &= ~(1 << CoopDualRigLayers.FpViewModelLayer);
                mask &= ~(1 << CoopDualRigLayers.TpLocalBodyLayer);
            }
            return mask;
        }

        private bool IsPlayerOwnCollider(Collider col)
        {
            if (col == null)
                return true;
            if (_player != null && col.transform.IsChildOf(_player.transform))
                return true;
            return col.transform.IsChildOf(transform);
        }

        private bool IsIgnoredWallCollider(Collider col)
        {
            if (IsPlayerOwnCollider(col))
                return true;
            if (col.isTrigger)
                return true;
            return col.GetComponentInParent<CoopZombieHitbox>() != null;
        }

        private void OnDestroy()
        {
            if (_interactionProbeTransform != null)
            {
                if (Application.isPlaying)
                    Destroy(_interactionProbeTransform.gameObject);
                else
                    DestroyImmediate(_interactionProbeTransform.gameObject);
                _interactionProbeTransform = null;
            }
        }
    }
}
