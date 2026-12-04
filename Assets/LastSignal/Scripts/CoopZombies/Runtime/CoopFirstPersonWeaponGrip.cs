using LastSignal.CoopZombies.Domain;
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
        private CoopWeaponViewModelRig _rig;
        private WeaponId _weaponId;
        private WeaponBallisticsSpec _ballistics;
        private bool _hasBallistics;
        private Transform _weaponPivot;

        private float _adsAmount;
        private float _sprintWeight;
        private float _reloadWeight;
        private float _bobPhase;
        private float _bobBlend;
        private float _jumpLandDip;
        private float _jumpLandVel;
        private bool _wasGrounded = true;

        private Vector2 _swayOffset;
        private float _swayRotPitch;
        private float _swayRotYaw;
        private float _recoilKickBack;
        private float _recoilKickPitch;
        private float _recoilKickYaw;
        private float _recoilKickRoll;
        private float _meleeWeight;
        private float _equipWeight;
        private float _idlePhase;
        private float _strafeRoll;

        private bool _hasCachedSight;
        private Transform _cachedSightTransform;
        private Vector3 _cachedAdsAlignedPos = new Vector3(0f, -0.15f, 0.32f);
        private Quaternion _cachedAdsAlignedRot = Quaternion.identity;

        private Vector3 _reloadPosePos;
        private Vector3 _reloadPoseEuler;

        public float AdsAmount => _adsAmount;
        public CoopWeaponViewModelRig ActiveRig => _rig;
        public WeaponId ActiveWeaponId => _weaponId;
        public Transform WeaponPivot => _weaponPivot;
        public MechanicalReloadStage ActiveReloadStage { get; private set; }
        public Vector3 CurrentLocalPosition { get; private set; }
        public Quaternion CurrentLocalRotation { get; private set; } = Quaternion.identity;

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
            _jumpLandDip = 0f;
            _jumpLandVel = 0f;
            _swayOffset = Vector2.zero;
            _swayRotPitch = 0f;
            _swayRotYaw = 0f;
            _recoilKickBack = 0f;
            _recoilKickPitch = 0f;
            _recoilKickYaw = 0f;
            _recoilKickRoll = 0f;
            _meleeWeight = 0f;
            _equipWeight = 0f;
            _strafeRoll = 0f;
        }

        public void NotifyShotFired(float recoilPitchDegrees, float recoilYawDegrees)
        {
            _recoilKickBack = Mathf.Min(0.085f, _recoilKickBack + 0.032f + recoilPitchDegrees * 0.006f);
            _recoilKickPitch = Mathf.Min(12f, _recoilKickPitch + Mathf.Max(0.8f, recoilPitchDegrees * 1.15f));
            _recoilKickYaw = Mathf.Clamp(_recoilKickYaw + recoilYawDegrees * 0.85f, -5f, 5f);
            _recoilKickRoll = Mathf.Clamp(_recoilKickRoll - recoilYawDegrees * 1.4f, -7f, 7f);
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

            // 1. ADS blend driven by WeaponBallisticsSpec.AdsDurationSeconds (+ Dead-Eye 0.70x)
            bool wantsAds = isAiming && !isReloading && !isSprinting;
            float adsDuration = _hasBallistics
                ? _ballistics.GetEffectiveAdsDurationSeconds(hasDeadEye)
                : (hasDeadEye ? 0.18f * 0.70f : 0.18f);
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

            float bobAtten = 1f - adsBlend * 0.90f;
            float bobX = Mathf.Cos(_bobPhase * 0.5f) * 0.011f * _bobBlend * bobAtten;
            float bobY = Mathf.Abs(Mathf.Sin(_bobPhase)) * -0.012f * _bobBlend * bobAtten;

            // 4. Jump / Land dip
            if (_wasGrounded && !isGrounded)
                _jumpLandVel += 0.14f;
            else if (!_wasGrounded && isGrounded)
            {
                if (_jumpLandVel > 0f)
                    _jumpLandVel = 0f;
                _jumpLandVel -= 0.36f;
            }
            _wasGrounded = isGrounded;

            float springForce = -_jumpLandDip * 95f - _jumpLandVel * 14f;
            _jumpLandVel += springForce * clampedDt;
            _jumpLandDip = Mathf.Clamp(_jumpLandDip + _jumpLandVel * clampedDt, -0.045f, 0.035f);
            if (isGrounded && Mathf.Abs(_jumpLandDip) < 0.0002f && Mathf.Abs(_jumpLandVel) < 0.001f)
            {
                _jumpLandDip = 0f;
                _jumpLandVel = 0f;
            }
            float dipOffsetY = _jumpLandDip * (1f - adsBlend * 0.75f);

            // 5. Sprint carry tilt
            bool wantsSprint = isSprinting && !isAiming && !isReloading;
            _sprintWeight = Mathf.MoveTowards(_sprintWeight, wantsSprint ? 1f : 0f, clampedDt * 8.5f);
            if (_sprintWeight > 0.0001f)
            {
                Vector3 sprintPos = hipPos + new Vector3(-0.045f, -0.050f, -0.030f);
                Quaternion sprintRot = Quaternion.Euler(10f, -24f, 12f);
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

            // 7. Recoil kick & recovery
            float recoveryRate = _hasBallistics ? _ballistics.RecoilRecoveryPerSecond : 8.5f;
            _recoilKickBack = Mathf.MoveTowards(_recoilKickBack, 0f, clampedDt * (0.28f + recoveryRate * 0.02f));
            _recoilKickPitch = Mathf.MoveTowards(_recoilKickPitch, 0f, clampedDt * recoveryRate * 2.2f);
            _recoilKickYaw = Mathf.MoveTowards(_recoilKickYaw, 0f, clampedDt * recoveryRate * 1.8f);
            _recoilKickRoll = Mathf.MoveTowards(_recoilKickRoll, 0f, clampedDt * recoveryRate * 2.5f);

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

            float recoilRotAtten = 1f - adsBlend * 0.35f;
            float recoilPosAtten = 1f - adsBlend * 0.35f;

            Vector3 additivePos = new Vector3(
                bobX + _swayOffset.x + _reloadPosePos.x * _reloadWeight - _meleeWeight * 0.06f,
                bobY + dipOffsetY + idleY + _swayOffset.y + _reloadPosePos.y * _reloadWeight - _meleeWeight * 0.04f - _equipWeight * 0.14f,
                -_recoilKickBack * recoilPosAtten + _reloadPosePos.z * _reloadWeight + _meleeWeight * 0.14f - _equipWeight * 0.04f);

            Quaternion additiveRot = Quaternion.Euler(
                -_recoilKickPitch * recoilRotAtten + _swayRotPitch + _reloadPoseEuler.x * _reloadWeight + _meleeWeight * 18f + _equipWeight * 22f,
                _recoilKickYaw * recoilRotAtten + _swayRotYaw + _reloadPoseEuler.y * _reloadWeight - _meleeWeight * 22f - _equipWeight * 8f,
                _recoilKickRoll * recoilRotAtten + _reloadPoseEuler.z * _reloadWeight - _swayOffset.x * 160f + _meleeWeight * 26f + _equipWeight * 6f + _strafeRoll);

            Vector3 finalPos = targetPos + additivePos;
            Quaternion finalRot = targetRot * additiveRot;

            _weaponPivot.localPosition = finalPos;
            _weaponPivot.localRotation = finalRot;
            CurrentLocalPosition = finalPos;
            CurrentLocalRotation = finalRot;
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
