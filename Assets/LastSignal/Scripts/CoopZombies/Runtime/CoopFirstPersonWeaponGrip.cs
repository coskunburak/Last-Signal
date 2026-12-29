using System;
using LastSignal.CoopZombies.Domain;
using PrimeTween;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-arm-skeleton, 0 B/frame steady-state GC procedural FPS weapon grip.
    /// Drives ADS sight-anchor alignment (with Dead-Eye 0.70x acceleration), walk bob,
    /// jump/land dip, sprint tilt, mouse look sway, recoil kick/recovery, and reload tilt.
    /// </summary>
    public sealed class CoopFirstPersonWeaponGrip : MonoBehaviour
    {
        private const int MuzzleLightLayer = 2; // Ignore Raycast
        private const float MuzzleLightRange = 5.5f;
        private const float MuzzleLightPeakIntensity = 3.2f;
        private const float MuzzleLightShotgunPeakIntensity = 4.5f;
        private const float MuzzleLightDecayRate = 100f;
        private const float MuzzleLightCutoffIntensity = 0.05f;
        private static readonly Color MuzzleLightColor = new Color(1.0f, 0.745098f, 0.419608f, 1.0f);

        private CoopWeaponViewModelRig _rig;
        private WeaponId _weaponId;
        private WeaponBallisticsSpec _ballistics;
        private bool _hasBallistics;
        private Transform _weaponPivot;
        private Transform _unifiedMotionPivot;

        private float _adsAmount;
        private float _sprintWeight;
        private float _reloadWeight;
        private float _bobPhase;
        private float _bobBlend;
        private bool _wasGrounded = true;
        private bool _wasSprinting;
        private bool _landingImpulseAppliedThisFrame;

        private Vector2 _swayOffset;
        private float _swayRotPitch;
        private float _swayRotYaw;
        private readonly WeaponRecoilSpringDomain _recoilSpring = new WeaponRecoilSpringDomain();
        private WeaponSpringConfig _activeSpringConfig = WeaponSpringConfig.Pistol;
        private uint _shotJitterCounter;
        private float _meleeWeight;
        private float _equipWeight;
        private float _idlePhase;
        private float _strafeRoll;
        private bool _isSliding;
        private float _slideWeight;

        private Light _muzzlePointLight;
        private Transform _muzzleLightTransform;
        private int _lastMuzzleLightStepFrame = -1;

        private bool _hasCachedSight;
        private Transform _cachedSightTransform;
        private Vector3 _cachedAdsAlignedPos = new Vector3(0f, -0.15f, 0.32f);
        private Quaternion _cachedAdsAlignedRot = Quaternion.identity;

        private Vector3 _reloadPosePos;
        private Vector3 _reloadPoseEuler;

        private float _sprintOutProgress01 = 1f;
        private bool _hasExternalSprintOut;
        private float _adsDurationOverrideSeconds;
        private bool _isRolling;
        private float _rollProgress01;
        private float _rollTiltSign = 1f;
        private float _rollWeight;
        private Tween _cancelRecenterTween;
        private float _cancelRecenterWeight;
        private Vector3 _cancelStartPosOffset;
        private Vector3 _cancelStartEulerOffset;
        private Vector3 _externalSprintPosDelta;
        private Vector3 _externalSprintEulerDelta;
        private float _tpsAdsEntranceRemaining;
        private float _tpsAdsEntranceDuration = 0.16f;

        private static readonly Action<CoopFirstPersonWeaponGrip, float> ApplyCancelRecenterCallback =
            static (grip, value) => grip._cancelRecenterWeight = value;

        public float AdsAmount => _adsAmount;
        public CoopWeaponViewModelRig ActiveRig => _rig;
        public WeaponId ActiveWeaponId => _weaponId;
        public Transform WeaponPivot => _weaponPivot;
        public Transform UnifiedMotionPivot => _unifiedMotionPivot;
        public MechanicalReloadStage ActiveReloadStage { get; private set; }
        public Vector3 CurrentLocalPosition { get; private set; }
        public Quaternion CurrentLocalRotation { get; private set; } = Quaternion.identity;
        public float SprintOutProgress01 => _sprintOutProgress01;
        public float SlideWeight => _slideWeight;
        public float CurrentRollTuckWeight => _rollWeight;
        public float CurrentSlideCantRollDegrees => TacticalMovementDomain.WeaponCantRollDegrees * _slideWeight;
        public bool IsThirdPersonAdsEntranceActive => _tpsAdsEntranceRemaining > 0f;
        public bool IsCancelRecenterActive => _cancelRecenterTween.isAlive || _cancelRecenterWeight > 0.0001f;
        public float CancelRecenterWeight => _cancelRecenterWeight;
        public WeaponRecoilSpringDomain RecoilSpring => _recoilSpring;
        public WeaponSpringConfig ActiveSpringConfig => _activeSpringConfig;
        public Light MuzzlePointLight => _muzzlePointLight;
        public float ActiveMuzzleLightIntensity => _muzzlePointLight != null && _muzzlePointLight.enabled ? _muzzlePointLight.intensity : 0f;

        private void Awake()
        {
            EnsureMuzzleLight();
        }

        private void Update()
        {
            if (_muzzlePointLight != null && _muzzlePointLight.enabled && _lastMuzzleLightStepFrame != Time.frameCount)
                StepMuzzleLight(Time.deltaTime);
        }

        private void OnDisable()
        {
            StopCancelRecenterTween();
            _externalSprintPosDelta = Vector3.zero;
            _externalSprintEulerDelta = Vector3.zero;
            _tpsAdsEntranceRemaining = 0f;
            DisableMuzzleLightImmediate();
            _rig?.ResetBoltPosition();
        }

        private void OnDestroy()
        {
            StopCancelRecenterTween();
            DisableMuzzleLightImmediate();
        }

        private void StopCancelRecenterTween()
        {
            if (_cancelRecenterTween.isAlive)
                _cancelRecenterTween.Stop();
            _cancelRecenterWeight = 0f;
        }

        public void SetUnifiedMotionPivot(Transform unifiedMotionPivot)
        {
            _unifiedMotionPivot = unifiedMotionPivot;
        }

        public void BindRig(
            CoopWeaponViewModelRig rig,
            WeaponId weaponId,
            WeaponBallisticsSpec ballistics,
            Transform weaponPivot)
        {
            _rig = rig;
            _weaponId = weaponId;
            _ballistics = ballistics;
            _hasBallistics = true;
            _weaponPivot = weaponPivot;
            _activeSpringConfig = WeaponSpringConfig.GetPresetForWeapon(weaponId);

            EnsureMuzzleLight();
            DisableMuzzleLightImmediate();

            if (_rig != null)
            {
                _rig.transform.localScale = _rig.BaseViewScale;
                if (_weaponPivot != null && _rig.transform != _weaponPivot)
                {
                    _rig.transform.localPosition = Vector3.zero;
                    _rig.transform.localRotation = Quaternion.identity;
                }
            }

            CacheSightAlignment();
            ResetProceduralState();

            if (_weaponPivot != null)
            {
                Vector3 hipPos = _rig != null ? _rig.HipPositionOffset : new Vector3(0.20f, -0.18f, 0.42f);
                Quaternion hipRot = _rig != null ? Quaternion.Euler(_rig.HipRotationEuler) : Quaternion.identity;
                _weaponPivot.localPosition = hipPos;
                _weaponPivot.localRotation = hipRot;
                CurrentLocalPosition = hipPos;
                CurrentLocalRotation = hipRot;
            }
        }

        private void CacheSightAlignment()
        {
            if (_rig == null || _rig.AdsSightAnchor == null)
            {
                _hasCachedSight = false;
                _cachedSightTransform = null;
                _cachedAdsAlignedPos = new Vector3(0f, -0.15f, 0.32f);
                _cachedAdsAlignedRot = Quaternion.identity;
                return;
            }

            Transform root = _rig.transform;
            Vector3 localSight = root.InverseTransformPoint(_rig.AdsSightAnchor.position);
            Quaternion localSightRot = Quaternion.Inverse(root.rotation) * _rig.AdsSightAnchor.rotation;
            _cachedAdsAlignedRot = Quaternion.Inverse(localSightRot);
            _cachedAdsAlignedPos = new Vector3(0f, 0f, _rig.AdsSightDistance)
                - _cachedAdsAlignedRot * Vector3.Scale(localSight, root.localScale);
            _cachedSightTransform = _rig.AdsSightAnchor;
            _hasCachedSight = true;
        }

        public void NotifyWeaponEquipped()
        {
            _equipWeight = 1f;
            _adsAmount = 0f;
        }

        public void ResetProceduralState()
        {
            _adsAmount = 0f;
            _sprintWeight = 0f;
            _reloadWeight = 0f;
            ActiveReloadStage = MechanicalReloadStage.Ready;
            _reloadPosePos = Vector3.zero;
            _reloadPoseEuler = Vector3.zero;
            _bobBlend = 0f;
            _bobPhase = 0f;
            _wasGrounded = true;
            _wasSprinting = false;
            _landingImpulseAppliedThisFrame = false;
            _swayOffset = Vector2.zero;
            _swayRotPitch = 0f;
            _swayRotYaw = 0f;
            _recoilSpring.Reset();
            _meleeWeight = 0f;
            _equipWeight = 0f;
            _strafeRoll = 0f;
            _isSliding = false;
            _slideWeight = 0f;
            _isRolling = false;
            _rollProgress01 = 0f;
            _rollTiltSign = 1f;
            _rollWeight = 0f;
            _sprintOutProgress01 = 1f;
            _hasExternalSprintOut = false;
            _adsDurationOverrideSeconds = 0f;
            _cancelStartPosOffset = Vector3.zero;
            _cancelStartEulerOffset = Vector3.zero;
            StopCancelRecenterTween();
            _externalSprintPosDelta = Vector3.zero;
            _externalSprintEulerDelta = Vector3.zero;
            _tpsAdsEntranceRemaining = 0f;
            DisableMuzzleLightImmediate();
            _rig?.ResetBoltPosition();
        }

        public void SetExternalHumanSprintMotion(Vector3 localPosDelta, Vector3 localEulerDelta)
        {
            _externalSprintPosDelta = localPosDelta;
            _externalSprintEulerDelta = localEulerDelta;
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

        public static void StepThirdPersonAdsEntranceOffsets(
            ref float remainingSeconds,
            float durationSeconds,
            float deltaTime,
            out Vector3 posOffset,
            out Vector3 eulerOffset)
        {
            if (remainingSeconds <= 0f || durationSeconds <= 0.001f)
            {
                remainingSeconds = 0f;
                posOffset = Vector3.zero;
                eulerOffset = Vector3.zero;
                return;
            }

            if (deltaTime > 0f)
                remainingSeconds = Mathf.Max(0f, remainingSeconds - deltaTime);

            if (remainingSeconds <= 0f)
            {
                posOffset = Vector3.zero;
                eulerOffset = Vector3.zero;
                return;
            }

            float u = Mathf.Clamp01(1f - (remainingSeconds / durationSeconds));
            float oneMinusU = 1f - u;
            float rem = oneMinusU * oneMinusU * oneMinusU;
            float cushion = Mathf.Sin(u * Mathf.PI) * 0.0045f;

            posOffset = new Vector3(0.036f * rem, -0.062f * rem - cushion, -0.048f * rem);
            eulerOffset = new Vector3(7.0f * rem, -5.0f * rem, -8.5f * rem);
        }

        public void SetSlideState(bool isSliding)
        {
            _isSliding = isSliding;
        }

        public void SetRollState(bool isRolling, float rollProgress01, float tiltDirectionSign = 1f)
        {
            _isRolling = isRolling;
            _rollProgress01 = Mathf.Clamp01(rollProgress01);
            _rollTiltSign = tiltDirectionSign < 0f ? -1f : 1f;
        }

        public void SnapAdsMinimum(float minAdsAmount)
        {
            float clamped = Mathf.Clamp01(float.IsNaN(minAdsAmount) || float.IsInfinity(minAdsAmount) ? 0f : minAdsAmount);
            if (_adsAmount < clamped)
                _adsAmount = clamped;
        }

        public void OnWeaponSwapped()
        {
            _isSliding = false;
            _slideWeight = 0f;
            _isRolling = false;
            _rollProgress01 = 0f;
            _rollWeight = 0f;
            _externalSprintPosDelta = Vector3.zero;
            _externalSprintEulerDelta = Vector3.zero;
            _tpsAdsEntranceRemaining = 0f;
            DisableMuzzleLightImmediate();
            _recoilSpring.Reset();
            _rig?.ResetBoltPosition();
        }

        public void SetSprintOutState(float sprintOutProgress01, float adsDurationOverrideSeconds = 0f)
        {
            _sprintOutProgress01 = Mathf.Clamp01(sprintOutProgress01);
            _hasExternalSprintOut = true;
            _adsDurationOverrideSeconds = adsDurationOverrideSeconds > 0f ? adsDurationOverrideSeconds : 0f;
        }

        public void TriggerCancelRecenterTween(WeaponCancelReason reason, float durationSeconds = 0.085f)
        {
            if (reason == WeaponCancelReason.None)
                return;

            if (_cancelRecenterTween.isAlive)
                _cancelRecenterTween.Stop();

            _cancelStartPosOffset = _reloadPosePos * _reloadWeight;
            _cancelStartEulerOffset = _reloadPoseEuler * _reloadWeight;
            if (_cancelStartPosOffset.sqrMagnitude < 0.000001f && _cancelStartEulerOffset.sqrMagnitude < 0.0001f)
            {
                _cancelStartPosOffset = new Vector3(0f, -0.015f, -0.010f);
                _cancelStartEulerOffset = new Vector3(4f, -3f, 6f);
            }

            _reloadWeight = 0f;
            _reloadPosePos = Vector3.zero;
            _reloadPoseEuler = Vector3.zero;
            _cancelRecenterWeight = 1f;

            float dur = Mathf.Max(0.02f, durationSeconds);
            _cancelRecenterTween = Tween.Custom(
                this,
                1f,
                0f,
                dur,
                ApplyCancelRecenterCallback,
                Ease.OutCubic);
        }

        public void NotifyShotFired(float recoilPitchDegrees, float recoilYawDegrees)
        {
            _shotJitterCounter++;
            float signedJitter;
            if (Mathf.Abs(recoilYawDegrees) > 0.001f)
                signedJitter = Mathf.Clamp(recoilYawDegrees / Mathf.Max(0.5f, _activeSpringConfig.KickRollMaxDegrees), -1f, 1f);
            else
                signedJitter = (_shotJitterCounter & 1u) == 0u ? 0.65f : -0.65f;

            _recoilSpring.ApplyShotImpulse(in _activeSpringConfig, _adsAmount, signedJitter);
            _rig?.TriggerBoltBlowback();
            TriggerMuzzleFlashLight();
        }

        public void NotifySprintTransition(bool enteringSprint)
        {
            _wasSprinting = enteringSprint;
            _recoilSpring.ApplySprintTransitionRoll(enteringSprint);
        }

        public void NotifyLandingImpact(float verticalImpactSpeed)
        {
            _landingImpulseAppliedThisFrame = true;
            _recoilSpring.ApplyLandingDip(verticalImpactSpeed);
        }

        public void TriggerMuzzleFlashLight()
        {
            EnsureMuzzleLight();
            if (_muzzlePointLight == null)
                return;

            _muzzlePointLight.shadows = LightShadows.None;
            _muzzleLightTransform.position = ResolveMuzzleWorldPosition();
            _muzzlePointLight.intensity = string.Equals(_weaponId.Value, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase)
                ? MuzzleLightShotgunPeakIntensity
                : MuzzleLightPeakIntensity;
            _muzzlePointLight.enabled = true;
        }

        public void StepMuzzleLight(float dt)
        {
            _lastMuzzleLightStepFrame = Time.frameCount;
            if (_muzzlePointLight == null || !_muzzlePointLight.enabled || dt <= 0f)
                return;

            float nextIntensity = _muzzlePointLight.intensity * Mathf.Exp(-dt * MuzzleLightDecayRate);
            if (nextIntensity < MuzzleLightCutoffIntensity)
            {
                DisableMuzzleLightImmediate();
                return;
            }

            _muzzlePointLight.intensity = nextIntensity;
            _muzzleLightTransform.position = ResolveMuzzleWorldPosition();
        }

        public void DisableMuzzleLightImmediate()
        {
            if (_muzzlePointLight == null)
                return;

            _muzzlePointLight.intensity = 0f;
            _muzzlePointLight.enabled = false;
        }

        private void EnsureMuzzleLight()
        {
            if (_muzzlePointLight != null)
                return;

            var go = new GameObject("MuzzleFlashPointLight");
            go.layer = MuzzleLightLayer;
            _muzzleLightTransform = go.transform;
            _muzzleLightTransform.SetParent(transform, false);
            _muzzleLightTransform.localPosition = Vector3.zero;

            _muzzlePointLight = go.AddComponent<Light>();
            _muzzlePointLight.type = LightType.Point;
            _muzzlePointLight.shadows = LightShadows.None;
            _muzzlePointLight.color = MuzzleLightColor;
            _muzzlePointLight.range = MuzzleLightRange;
            _muzzlePointLight.intensity = 0f;
            _muzzlePointLight.enabled = false;
        }

        private Vector3 ResolveMuzzleWorldPosition()
        {
            if (_rig != null && _rig.MuzzleSocket != null)
                return _rig.MuzzleSocket.position;
            if (_weaponPivot != null)
                return _weaponPivot.position;
            return transform.position;
        }

        public void NotifyMeleeImpulse()
        {
            _meleeWeight = 1f;
        }

        public void TickPose(
            float dt,
            Vector3 horizontalVelocity,
            bool isGrounded,
            bool isSprinting,
            bool isAiming,
            bool isReloading,
            bool hasDeadEye,
            Vector2 lookDelta)
        {
            TickPose(
                dt,
                horizontalVelocity,
                isGrounded,
                isSprinting,
                isAiming,
                isReloading,
                hasDeadEye,
                lookDelta,
                isReloading ? MechanicalReloadStage.MagOut : MechanicalReloadStage.Ready,
                isReloading ? 0.5f : 0f,
                isShellByShell: false);
        }

        public void TickPose(
            float dt,
            Vector3 horizontalVelocity,
            bool isGrounded,
            bool isSprinting,
            bool isAiming,
            bool isReloading,
            bool hasDeadEye,
            Vector2 lookDelta,
            MechanicalReloadStage reloadStage,
            float reloadProgress01,
            bool isShellByShell)
        {
            if (_weaponPivot == null || dt <= 0f)
                return;

            float clampedDt = dt > 0.1f ? 0.1f : dt;

            // 1. ADS blend driven by WeaponBallisticsSpec.AdsDurationSeconds (+ Dead-Eye 0.70x) or Sprint-to-ADS override
            bool wantsAds = isAiming && !isReloading && !isSprinting;
            float baseAdsDuration = _hasBallistics
                ? _ballistics.GetEffectiveAdsDurationSeconds(hasDeadEye)
                : (hasDeadEye ? 0.18f * 0.70f : 0.18f);
            float adsDuration = _adsDurationOverrideSeconds > 0f
                ? (hasDeadEye ? _adsDurationOverrideSeconds * 0.70f : _adsDurationOverrideSeconds)
                : baseAdsDuration;
            float adsStep = clampedDt / Mathf.Max(0.05f, adsDuration);
            _adsAmount = Mathf.MoveTowards(_adsAmount, wantsAds ? 1f : 0f, adsStep);
            float adsBlend = _adsAmount * _adsAmount * (3f - 2f * _adsAmount);

            // 2. Hip and cached rig-local ADS sight-anchor pose
            Vector3 hipPos = _rig != null ? _rig.HipPositionOffset : new Vector3(0.20f, -0.18f, 0.42f);
            Quaternion hipRot = _rig != null ? Quaternion.Euler(_rig.HipRotationEuler) : Quaternion.identity;

            if (_rig != null && _rig.AdsSightAnchor != null && (!_hasCachedSight || _cachedSightTransform != _rig.AdsSightAnchor))
                CacheSightAlignment();

            Vector3 alignedPos = _hasCachedSight ? _cachedAdsAlignedPos : new Vector3(0f, -0.15f, 0.32f);
            Quaternion alignedRot = _hasCachedSight ? _cachedAdsAlignedRot : Quaternion.identity;

            Vector3 targetPos = Vector3.Lerp(hipPos, alignedPos, adsBlend);
            Quaternion targetRot = Quaternion.Slerp(hipRot, alignedRot, adsBlend);

            // 3. Velocity-scaled walk bob (attenuated during ADS)
            float horizSpeed = Mathf.Sqrt(horizontalVelocity.x * horizontalVelocity.x + horizontalVelocity.z * horizontalVelocity.z);
            float speedNorm = isGrounded ? Mathf.Clamp01(horizSpeed / 7.8f) : 0f;
            float bobTarget = speedNorm > 0.02f ? speedNorm : 0f;
            _bobBlend = Mathf.MoveTowards(_bobBlend, bobTarget, clampedDt * 8f);
            if (_bobBlend > 0.0001f)
                _bobPhase += clampedDt * (isSprinting ? 13.5f : 9.2f);
            else
                _bobPhase = 0f;

            float targetSlideWeight = (_isSliding && _adsAmount < 0.25f && !isReloading) ? 1f : 0f;
            _slideWeight = Mathf.MoveTowards(_slideWeight, targetSlideWeight, clampedDt * 12f);
            if (targetSlideWeight <= 0f && _slideWeight < 0.0001f)
                _slideWeight = 0f;

            float targetRollWeight = _isRolling ? Mathf.Sin(Mathf.PI * _rollProgress01) : 0f;
            _rollWeight = _isRolling
                ? Mathf.MoveTowards(_rollWeight, targetRollWeight, clampedDt * 18f)
                : Mathf.MoveTowards(_rollWeight, 0f, clampedDt * 12f);
            if (!_isRolling && _rollWeight < 0.0001f)
                _rollWeight = 0f;

            float bobAtten = (1f - adsBlend * 0.90f) * (1f - _slideWeight) * (1f - _rollWeight);
            float bobX = Mathf.Cos(_bobPhase * 0.5f) * 0.011f * _bobBlend * bobAtten;
            float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * -0.012f * _bobBlend * bobAtten;

            // 4. Jump / Land dip & Sprint transition inertia via 2nd-order damped spring
            if (_wasGrounded && !isGrounded)
            {
                _recoilSpring.ApplyJumpTakeoffLift();
            }
            else if (!_wasGrounded && isGrounded && !_landingImpulseAppliedThisFrame)
            {
                _recoilSpring.ApplyLandingDip(7.5f);
            }
            _wasGrounded = isGrounded;
            _landingImpulseAppliedThisFrame = false;

            // 5. Sprint carry tilt (-18 deg pitch, +26 deg yaw, -10 deg roll -> 0 deg with aggressive Ease.OutCubic snap)
            bool wantsSprint = isSprinting && !isAiming && !isReloading;
            if (wantsSprint != _wasSprinting)
            {
                _recoilSpring.ApplySprintTransitionRoll(wantsSprint);
                _wasSprinting = wantsSprint;
            }

            if (_hasExternalSprintOut)
            {
                if (wantsSprint)
                {
                    _sprintWeight = Mathf.MoveTowards(_sprintWeight, 1f, clampedDt * 12f);
                }
                else
                {
                    float inv = 1f - _sprintOutProgress01;
                    float targetSprintCant = (inv * inv * inv) * (1f - adsBlend);
                    _sprintWeight = targetSprintCant < 0.0001f ? 0f : targetSprintCant;
                }
            }
            else
            {
                _sprintWeight = Mathf.MoveTowards(_sprintWeight, wantsSprint ? 1f : 0f, clampedDt * 8.5f);
            }

            if (_sprintWeight > 0.0001f)
            {
                TacticalSprintCarryPose carryPose = TacticalSprintCarryDomain.ResolveForWeaponId(_weaponId.Value);
                Vector3 sprintPos = hipPos
                    + new Vector3(
                        carryPose.FirstPersonPosOffset.X,
                        carryPose.FirstPersonPosOffset.Y,
                        carryPose.FirstPersonPosOffset.Z)
                    + _externalSprintPosDelta;
                Quaternion sprintRot = Quaternion.Euler(
                    carryPose.CarryRotationEuler.X + _externalSprintEulerDelta.x,
                    carryPose.CarryRotationEuler.Y + _externalSprintEulerDelta.y,
                    carryPose.CarryRotationEuler.Z + _externalSprintEulerDelta.z);
                targetPos = Vector3.Lerp(targetPos, sprintPos, _sprintWeight);
                targetRot = Quaternion.Slerp(targetRot, sprintRot, _sprintWeight);
            }

            // 6. Mouse look sway (translational + rotational lag)
            float swayAtten = 1f - adsBlend * 0.75f;
            float swayTargetX = Mathf.Clamp(-lookDelta.x * 0.0016f, -0.022f, 0.022f) * swayAtten;
            float swayTargetY = Mathf.Clamp(-lookDelta.y * 0.0016f, -0.022f, 0.022f) * swayAtten;
            float rotSwayAtten = 1f - adsBlend * 0.85f;
            float targetSwayYaw = Mathf.Clamp(-lookDelta.x * 0.14f, -3.2f, 3.2f) * rotSwayAtten;
            float targetSwayPitch = Mathf.Clamp(lookDelta.y * 0.10f, -2.4f, 2.4f) * rotSwayAtten;
            float swayFollow = 1f - Mathf.Exp(-14f * clampedDt);
            _swayOffset.x = Mathf.Lerp(_swayOffset.x, swayTargetX, swayFollow);
            _swayOffset.y = Mathf.Lerp(_swayOffset.y, swayTargetY, swayFollow);
            _swayRotYaw = Mathf.Lerp(_swayRotYaw, targetSwayYaw, swayFollow);
            _swayRotPitch = Mathf.Lerp(_swayRotPitch, targetSwayPitch, swayFollow);
            if (Mathf.Abs(swayTargetX) < 0.0001f && Mathf.Abs(_swayOffset.x) < 0.0001f) _swayOffset.x = 0f;
            if (Mathf.Abs(swayTargetY) < 0.0001f && Mathf.Abs(_swayOffset.y) < 0.0001f) _swayOffset.y = 0f;
            if (Mathf.Abs(targetSwayYaw) < 0.001f && Mathf.Abs(_swayRotYaw) < 0.001f) _swayRotYaw = 0f;
            if (Mathf.Abs(targetSwayPitch) < 0.001f && Mathf.Abs(_swayRotPitch) < 0.001f) _swayRotPitch = 0f;

            // 7. 2nd-order damped spring recoil & inertia recovery + bolt blowback + muzzle PointLight
            _recoilSpring.Step(clampedDt, in _activeSpringConfig);
            _rig?.StepBoltBlowback(clampedDt);
            StepMuzzleLight(clampedDt);
            float dipOffsetY = _recoilSpring.PosY * (1f - adsBlend * 0.75f);

            // 8. 5-Stage Mechanical Reload articulation, melee, equip draw, idle breathing & strafe banking
            ActiveReloadStage = isReloading ? reloadStage : MechanicalReloadStage.Ready;
            _reloadWeight = Mathf.MoveTowards(_reloadWeight, isReloading ? 1f : 0f, clampedDt * 6.5f);
            if (!isReloading && _reloadWeight < 0.0001f)
                _reloadWeight = 0f;

            if (_reloadWeight > 0f)
            {
                ComputeReloadStageTargets(reloadStage, reloadProgress01, isShellByShell, out Vector3 stagePos, out Vector3 stageEuler);
                float reloadFollow = 1f - Mathf.Exp(-14f * clampedDt);
                _reloadPosePos = Vector3.Lerp(_reloadPosePos, stagePos, reloadFollow);
                _reloadPoseEuler = Vector3.Lerp(_reloadPoseEuler, stageEuler, reloadFollow);
            }
            else
            {
                _reloadPosePos = Vector3.zero;
                _reloadPoseEuler = Vector3.zero;
            }

            _meleeWeight = Mathf.MoveTowards(_meleeWeight, 0f, clampedDt * 5.0f);
            _equipWeight = Mathf.MoveTowards(_equipWeight, 0f, clampedDt * 4.5f);

            _idlePhase += clampedDt * 1.65f;
            if (_idlePhase > Mathf.PI * 2f)
                _idlePhase -= Mathf.PI * 2f;
            float hipOnly = 1f - adsBlend;
            float idleY = Mathf.Sin(_idlePhase) * 0.0014f * hipOnly;

            float strafeSpeed = Vector3.Dot(horizontalVelocity, transform.right);
            float targetStrafeRoll = Mathf.Clamp(strafeSpeed / 5.4f, -1f, 1f) * -2.2f * hipOnly;
            _strafeRoll = Mathf.Lerp(_strafeRoll, targetStrafeRoll, 1f - Mathf.Exp(-10f * clampedDt));
            if (Mathf.Abs(targetStrafeRoll) < 0.001f && Mathf.Abs(_strafeRoll) < 0.001f)
                _strafeRoll = 0f;

            StepThirdPersonAdsEntranceOffsets(
                ref _tpsAdsEntranceRemaining,
                _tpsAdsEntranceDuration,
                clampedDt,
                out Vector3 entrancePosOffset,
                out Vector3 entranceEulerOffset);

            bool coupleArmsAndWeapon = _unifiedMotionPivot != null && _weaponPivot.parent == _unifiedMotionPivot;
            if (coupleArmsAndWeapon)
            {
                Vector3 sharedPos = new Vector3(
                    bobX + _swayOffset.x,
                    bobY + dipOffsetY + idleY + _swayOffset.y,
                    _recoilSpring.PosZ);

                Quaternion sharedRot = Quaternion.Euler(
                    -_recoilSpring.PitchDeg + _swayRotPitch,
                    _recoilSpring.YawDeg + _swayRotYaw,
                    _recoilSpring.RollDeg - _swayOffset.x * 160f + _strafeRoll + TacticalMovementDomain.WeaponCantRollDegrees * _slideWeight);

                _unifiedMotionPivot.localPosition = sharedPos;
                _unifiedMotionPivot.localRotation = sharedRot;

                Vector3 weaponPos = targetPos + entrancePosOffset + new Vector3(
                    _reloadPosePos.x * _reloadWeight + _cancelStartPosOffset.x * _cancelRecenterWeight - _meleeWeight * 0.06f + 0.05f * _rollTiltSign * _rollWeight,
                    _reloadPosePos.y * _reloadWeight + _cancelStartPosOffset.y * _cancelRecenterWeight - _meleeWeight * 0.04f - _equipWeight * 0.14f - _slideWeight * 0.04f - 0.22f * _rollWeight,
                    _reloadPosePos.z * _reloadWeight + _cancelStartPosOffset.z * _cancelRecenterWeight + _meleeWeight * 0.14f - _equipWeight * 0.04f - 0.07f * _rollWeight);

                Quaternion weaponRot = targetRot * Quaternion.Euler(
                    entranceEulerOffset.x + _reloadPoseEuler.x * _reloadWeight + _cancelStartEulerOffset.x * _cancelRecenterWeight + _meleeWeight * 18f + _equipWeight * 22f + 26f * _rollWeight,
                    entranceEulerOffset.y + _reloadPoseEuler.y * _reloadWeight + _cancelStartEulerOffset.y * _cancelRecenterWeight - _meleeWeight * 22f - _equipWeight * 8f - 14f * _rollTiltSign * _rollWeight,
                    entranceEulerOffset.z + _reloadPoseEuler.z * _reloadWeight + _cancelStartEulerOffset.z * _cancelRecenterWeight + _meleeWeight * 26f + _equipWeight * 6f + 24f * _rollTiltSign * _rollWeight);

                _weaponPivot.localPosition = weaponPos;
                _weaponPivot.localRotation = weaponRot;
                CurrentLocalPosition = weaponPos;
                CurrentLocalRotation = weaponRot;
            }
            else
            {
                Vector3 additivePos = entrancePosOffset + new Vector3(
                    bobX + _swayOffset.x + _reloadPosePos.x * _reloadWeight + _cancelStartPosOffset.x * _cancelRecenterWeight - _meleeWeight * 0.06f + 0.05f * _rollTiltSign * _rollWeight,
                    bobY + dipOffsetY + idleY + _swayOffset.y + _reloadPosePos.y * _reloadWeight + _cancelStartPosOffset.y * _cancelRecenterWeight - _meleeWeight * 0.04f - _equipWeight * 0.14f - _slideWeight * 0.04f - 0.22f * _rollWeight,
                    _recoilSpring.PosZ + _reloadPosePos.z * _reloadWeight + _cancelStartPosOffset.z * _cancelRecenterWeight + _meleeWeight * 0.14f - _equipWeight * 0.04f - 0.07f * _rollWeight);

                Quaternion additiveRot = Quaternion.Euler(
                    entranceEulerOffset.x - _recoilSpring.PitchDeg + _swayRotPitch + _reloadPoseEuler.x * _reloadWeight + _cancelStartEulerOffset.x * _cancelRecenterWeight + _meleeWeight * 18f + _equipWeight * 22f + 26f * _rollWeight,
                    entranceEulerOffset.y + _recoilSpring.YawDeg + _swayRotYaw + _reloadPoseEuler.y * _reloadWeight + _cancelStartEulerOffset.y * _cancelRecenterWeight - _meleeWeight * 22f - _equipWeight * 8f - 14f * _rollTiltSign * _rollWeight,
                    entranceEulerOffset.z + _recoilSpring.RollDeg + _reloadPoseEuler.z * _reloadWeight + _cancelStartEulerOffset.z * _cancelRecenterWeight - _swayOffset.x * 160f + _meleeWeight * 26f + _equipWeight * 6f + _strafeRoll + TacticalMovementDomain.WeaponCantRollDegrees * _slideWeight + 24f * _rollTiltSign * _rollWeight);

                Vector3 finalPos = targetPos + additivePos;
                Quaternion finalRot = targetRot * additiveRot;

                _weaponPivot.localPosition = finalPos;
                _weaponPivot.localRotation = finalRot;
                CurrentLocalPosition = finalPos;
                CurrentLocalRotation = finalRot;
            }
        }

        private static void ComputeReloadStageTargets(
            MechanicalReloadStage stage,
            float reloadProgress01,
            bool isShellByShell,
            out Vector3 pos,
            out Vector3 euler)
        {
            float pulse = Mathf.Sin(Mathf.Clamp01(reloadProgress01) * Mathf.PI);
            if (isShellByShell)
            {
                pos = new Vector3(-0.01f, -0.055f + pulse * 0.028f, -0.025f);
                euler = new Vector3(14f - pulse * 5f, -12f, 32f);
                return;
            }

            switch (stage)
            {
                case MechanicalReloadStage.ReserveLocked:
                    pos = new Vector3(0.01f, -0.045f, -0.015f);
                    euler = new Vector3(10f, -8f, 16f);
                    break;
                case MechanicalReloadStage.MagOut:
                    pos = new Vector3(-0.02f, -0.095f, -0.025f);
                    euler = new Vector3(20f, -14f, 28f);
                    break;
                case MechanicalReloadStage.MagIn:
                    pos = new Vector3(-0.005f, -0.065f + pulse * 0.032f, -0.015f);
                    euler = new Vector3(12f - pulse * 6f, -9f, 20f - pulse * 8f);
                    break;
                case MechanicalReloadStage.Chambered:
                    pos = new Vector3(0.005f, -0.030f, -0.010f - pulse * 0.038f);
                    euler = new Vector3(6f - pulse * 7f, -4f, 10f - pulse * 6f);
                    break;
                default:
                    pos = new Vector3(0f, -0.050f, -0.015f);
                    euler = new Vector3(12f, -8f, 16f);
                    break;
            }
        }
    }
}
