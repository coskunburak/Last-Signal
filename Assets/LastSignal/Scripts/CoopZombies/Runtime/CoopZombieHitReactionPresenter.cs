using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S032C WP-02 / WP-03 / WP-05: Zero-GC procedural additive skeletal hit-flinch presenter,
    /// micro-stagger tracker, head-pop bone scale controller, and local 25 ms zombie micro hit-stop.
    /// Caches Animator, skeletal bones, and colliders once in Awake/RebindRig.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieHitReactionPresenter : MonoBehaviour
    {
        public const float FastAttackSeconds = 0.025f;
        public const float MicroHitStopSeconds = 0.025f;
        public const float SettleEpsilonDegrees = 0.05f;
        public const float ArmWhipMaxDegrees = 18f;

        private CoopZombieAgent _agent;
        private Animator _animator;
        private Transform _spineBone;
        private Transform _headBone;
        private Transform _leftArmBone;
        private Transform _rightArmBone;
        private Collider[] _allColliders;
        private Vector3 _initialHeadScale = Vector3.one;
        private bool _rigBound;

        private readonly ZombieHitReactionDomain _reactionDomain = new ZombieHitReactionDomain();
        private ZombieHitReactionPlan _lastReactionPlan;

        private bool _flinchActive;
        private bool _headPopped;
        private float _flinchElapsed;
        private float _flinchDuration = 0.18f;
        private float _targetSpinePitch;
        private float _targetSpineYaw;
        private float _targetHeadPitch;
        private float _targetLeftArmYaw;
        private float _targetRightArmYaw;

        private float _currentSpinePitch;
        private float _currentSpineYaw;
        private float _currentHeadPitch;
        private float _currentLeftArmYaw;
        private float _currentRightArmYaw;

        private float _microStaggerRemaining;
        private float _microStaggerSpeedMul = 1.0f;

        private float _microHitStopRemaining;
        private float _savedAnimatorSpeed = 1.0f;
        private bool _animatorFrozenByHitStop;
        private int _lastManualStepFrame = -1;

        public bool IsFlinchActive => _flinchActive;
        public bool IsHeadPopped => _headPopped;
        public bool IsMicroStaggered => _microStaggerRemaining > 0f;
        public bool IsMicroHitStopActive => _microHitStopRemaining > 0f;
        public float CurrentMicroStaggerSpeedMultiplier => _microStaggerRemaining > 0f ? _microStaggerSpeedMul : 1.0f;
        public float CurrentSpinePitchDegrees => _currentSpinePitch;
        public float CurrentSpineYawDegrees => _currentSpineYaw;
        public float CurrentHeadPitchDegrees => _currentHeadPitch;
        public Transform CachedSpineBone => _spineBone;
        public Transform CachedHeadBone => _headBone;
        public Transform CachedLeftArmBone => _leftArmBone;
        public Transform CachedRightArmBone => _rightArmBone;
        public Animator CachedAnimator => _animator;
        public ZombieHitReactionPlan LastReactionPlan => _lastReactionPlan;

        private void Awake()
        {
            RebindRig();
        }

        /// <summary>
        /// Caches Animator, skeletal bones (with Spine/root fallbacks), and colliders once.
        /// Never invokes GetBoneTransform during Update/LateUpdate.
        /// </summary>
        public void RebindRig()
        {
            _agent = GetComponent<CoopZombieAgent>();
            _animator = GetComponentInChildren<Animator>(true);
            _allColliders = GetComponentsInChildren<Collider>(true);

            _spineBone = null;
            _headBone = null;
            _leftArmBone = null;
            _rightArmBone = null;

            if (_animator != null && _animator.isHuman)
            {
                _spineBone = _animator.GetBoneTransform(HumanBodyBones.UpperChest)
                    ?? _animator.GetBoneTransform(HumanBodyBones.Chest)
                    ?? _animator.GetBoneTransform(HumanBodyBones.Spine);
                _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
                _leftArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _rightArmBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            }

            if (_spineBone == null)
                _spineBone = transform.childCount > 0 ? transform.GetChild(0) : transform;

            if (_headBone == null)
                _headBone = FindChildNamed(transform, "Head") ?? FindChildNamed(transform, "Hitbox_Head");

            if (_headBone != null)
            {
                Vector3 headScale = _headBone.localScale;
                _initialHeadScale = headScale.sqrMagnitude > 0.0001f ? headScale : Vector3.one;
            }
            else
            {
                _initialHeadScale = Vector3.one;
            }

            _rigBound = true;
        }

        public ZombieHitReactionPlan HandleDamageImpact(
            HitZoneKind hitZone,
            float damageRatioOfMaxHp,
            bool isLethal,
            bool isHeavyOrBoss,
            bool instaDismemberActive,
            Vector3 hitPoint,
            Vector3 bulletDirectionWorld,
            string weaponId,
            bool isMelee,
            float simTimeOverride = -1f)
        {
            if (!_rigBound)
                RebindRig();

            float simTime = simTimeOverride >= 0f ? simTimeOverride : Time.time;
            ZombieHitReactionPlan plan = _reactionDomain.ComputeReaction(
                hitZone,
                damageRatioOfMaxHp,
                isLethal,
                isHeavyOrBoss,
                simTime);

            if (instaDismemberActive && isLethal && !isHeavyOrBoss && hitZone == HitZoneKind.Head && !plan.TriggerHeadPop)
            {
                plan = new ZombieHitReactionPlan(
                    plan.SpinePitchDegrees,
                    plan.SpineYawDegrees,
                    plan.HeadSnapPitchDegrees,
                    plan.FlinchDurationSeconds,
                    plan.MicroStaggerSeconds,
                    plan.MicroStaggerSpeedMul,
                    triggerHeadPop: true,
                    plan.TriggerLegStumble);
            }

            _lastReactionPlan = plan;

            if (!isLethal)
                ApplyHitReaction(in plan, bulletDirectionWorld);
            else
                CancelFlinchForDeath();

            CoopPriorityAudioDirector.Instance?.PlaySpatialFleshImpact(hitPoint, hitZone, isLethal);

            if (plan.TriggerHeadPop)
                TriggerHeadPop(hitPoint, bulletDirectionWorld);

            if (isLethal && (isMelee || string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal)))
                BeginMicroHitStop(MicroHitStopSeconds);

            return plan;
        }

        public void ApplyHitReaction(in ZombieHitReactionPlan plan, Vector3 bulletDirectionWorld)
        {
            if (!_rigBound)
                RebindRig();

            _lastReactionPlan = plan;
            _targetSpinePitch = plan.SpinePitchDegrees;
            _targetSpineYaw = plan.SpineYawDegrees;
            _targetHeadPitch = plan.HeadSnapPitchDegrees;
            _targetLeftArmYaw = plan.SpineYawDegrees > 15f ? ArmWhipMaxDegrees : 0f;
            _targetRightArmYaw = plan.SpineYawDegrees < -15f ? -ArmWhipMaxDegrees : 0f;

            _flinchElapsed = 0f;
            _flinchDuration = Mathf.Clamp(plan.FlinchDurationSeconds, 0.14f, 0.24f);
            _flinchActive = true;

            if (plan.MicroStaggerSeconds > 0f)
            {
                _microStaggerRemaining = plan.MicroStaggerSeconds;
                _microStaggerSpeedMul = plan.MicroStaggerSpeedMul;
            }
        }

        public void TriggerHeadPop(Vector3 worldPos, Vector3 bulletDirectionWorld)
        {
            if (!_rigBound)
                RebindRig();

            if (!CoopGoreSettings.ReducedGoreEnabled)
            {
                _headPopped = true;
                if (_headBone != null)
                    _headBone.localScale = Vector3.zero;
            }

            CoopVfxPoolManager.Instance?.EmitHeadPopBurst(worldPos, bulletDirectionWorld);
            CoopPriorityAudioDirector.Instance?.PlaySpatialHeadPopImpact(worldPos);
        }

        public void BeginMicroHitStop(float durationSeconds = MicroHitStopSeconds)
        {
            if (durationSeconds <= 0f)
                return;

            if (!_rigBound)
                RebindRig();

            _microHitStopRemaining = Mathf.Max(_microHitStopRemaining, durationSeconds);
            if (_animator != null && !_animatorFrozenByHitStop)
            {
                _savedAnimatorSpeed = _animator.speed > 0.01f ? _animator.speed : 1.0f;
                _animator.speed = 0f;
                _animatorFrozenByHitStop = true;
            }
        }

        public void DisableAllColliders()
        {
            if (_allColliders == null)
                _allColliders = GetComponentsInChildren<Collider>(true);

            for (int i = 0; i < _allColliders.Length; i++)
            {
                Collider col = _allColliders[i];
                if (col != null && !CoopZombieRagdollBuilder.IsRagdollCollider(col))
                    col.enabled = false;
            }
        }

        public void RestoreCollidersForSpawn()
        {
            if (_allColliders == null)
                return;

            for (int i = 0; i < _allColliders.Length; i++)
            {
                Collider col = _allColliders[i];
                if (col == null)
                    continue;

                if (CoopZombieRagdollBuilder.IsRagdollCollider(col))
                    col.enabled = false;
                else
                    col.enabled = true;
            }
        }

        public void ResetVisualState()
        {
            if (_headBone != null)
                _headBone.localScale = _initialHeadScale.sqrMagnitude > 0.0001f ? _initialHeadScale : Vector3.one;

            _headPopped = false;
            _flinchActive = false;
            _flinchElapsed = 0f;
            _targetSpinePitch = 0f;
            _targetSpineYaw = 0f;
            _targetHeadPitch = 0f;
            _targetLeftArmYaw = 0f;
            _targetRightArmYaw = 0f;
            _currentSpinePitch = 0f;
            _currentSpineYaw = 0f;
            _currentHeadPitch = 0f;
            _currentLeftArmYaw = 0f;
            _currentRightArmYaw = 0f;

            _microStaggerRemaining = 0f;
            _microStaggerSpeedMul = 1.0f;

            ReleaseMicroHitStop();
            _reactionDomain.Reset();
        }

        public void CancelFlinchForDeath()
        {
            _flinchActive = false;
            _currentSpinePitch = 0f;
            _currentSpineYaw = 0f;
            _currentHeadPitch = 0f;
            _currentLeftArmYaw = 0f;
            _currentRightArmYaw = 0f;
            ReleaseMicroHitStop();
        }

        private void Update()
        {
            if (!Application.isPlaying || _lastManualStepFrame == Time.frameCount)
                return;

            TickMicroStagger(Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (!_flinchActive && !_headPopped && _microHitStopRemaining <= 0f)
                return;

            if (!Application.isPlaying || _lastManualStepFrame == Time.frameCount)
                return;

            StepReactionInternal(Time.deltaTime, stepMicroStagger: false);
        }

        /// <summary>
        /// Deterministic simulation step for PlayMode tests and manual stepping.
        /// </summary>
        public void StepReaction(float dt)
        {
            _lastManualStepFrame = Time.frameCount;
            StepReactionInternal(dt, stepMicroStagger: true);
        }

        private void TickMicroStagger(float dt)
        {
            if (_microStaggerRemaining <= 0f || dt <= 0f)
                return;

            _microStaggerRemaining -= dt;
            if (_microStaggerRemaining <= 0f)
            {
                _microStaggerRemaining = 0f;
                _microStaggerSpeedMul = 1.0f;
                _agent?.RefreshMicroStaggerSpeed();
            }
        }

        private void StepReactionInternal(float dt, bool stepMicroStagger)
        {
            if (stepMicroStagger)
                TickMicroStagger(dt);

            if (_microHitStopRemaining > 0f && dt > 0f)
            {
                _microHitStopRemaining -= dt;
                if (_microHitStopRemaining <= 0f)
                    ReleaseMicroHitStop();
            }

            if (_flinchActive && dt > 0f)
            {
                float clampedDt = dt > 0.05f ? 0.05f : dt;
                _flinchElapsed += clampedDt;

                float envelope;
                if (_flinchElapsed < FastAttackSeconds)
                {
                    float a = Mathf.Clamp01(_flinchElapsed / FastAttackSeconds);
                    float inv = 1.0f - a;
                    envelope = 1.0f - inv * inv * inv;
                }
                else
                {
                    float releaseElapsed = _flinchElapsed - FastAttackSeconds;
                    float u = Mathf.Clamp01(releaseElapsed / Mathf.Max(0.05f, _flinchDuration));
                    if (u >= 1.0f)
                    {
                        envelope = 0f;
                    }
                    else
                    {
                        envelope = Mathf.Exp(-5.0f * u) * Mathf.Cos(u * Mathf.PI * 1.15f);
                    }
                }

                _currentSpinePitch = _targetSpinePitch * envelope;
                _currentSpineYaw = _targetSpineYaw * envelope;
                _currentHeadPitch = _targetHeadPitch * envelope;
                _currentLeftArmYaw = _targetLeftArmYaw * envelope;
                _currentRightArmYaw = _targetRightArmYaw * envelope;

                if (_flinchElapsed >= FastAttackSeconds + _flinchDuration ||
                    (Mathf.Abs(_currentSpinePitch) < SettleEpsilonDegrees &&
                     Mathf.Abs(_currentSpineYaw) < SettleEpsilonDegrees &&
                     Mathf.Abs(_currentHeadPitch) < SettleEpsilonDegrees))
                {
                    _flinchActive = false;
                    _currentSpinePitch = 0f;
                    _currentSpineYaw = 0f;
                    _currentHeadPitch = 0f;
                    _currentLeftArmYaw = 0f;
                    _currentRightArmYaw = 0f;
                }
            }

            if (_flinchActive)
            {
                if (_spineBone != null &&
                    (Mathf.Abs(_currentSpinePitch) >= SettleEpsilonDegrees ||
                     Mathf.Abs(_currentSpineYaw) >= SettleEpsilonDegrees))
                {
                    _spineBone.localRotation = _spineBone.localRotation *
                        Quaternion.Euler(_currentSpinePitch, _currentSpineYaw, 0f);
                }

                if (_headBone != null && !_headPopped && Mathf.Abs(_currentHeadPitch) >= SettleEpsilonDegrees)
                {
                    _headBone.localRotation = _headBone.localRotation *
                        Quaternion.Euler(_currentHeadPitch, 0f, 0f);
                }

                if (_leftArmBone != null && Mathf.Abs(_currentLeftArmYaw) >= SettleEpsilonDegrees)
                {
                    _leftArmBone.localRotation = _leftArmBone.localRotation *
                        Quaternion.Euler(0f, _currentLeftArmYaw, 0f);
                }

                if (_rightArmBone != null && Mathf.Abs(_currentRightArmYaw) >= SettleEpsilonDegrees)
                {
                    _rightArmBone.localRotation = _rightArmBone.localRotation *
                        Quaternion.Euler(0f, _currentRightArmYaw, 0f);
                }
            }

            if (_headPopped && _headBone != null)
                _headBone.localScale = Vector3.zero;
        }

        public void ClearMicroHitStopForCorpseHandoff()
        {
            _microHitStopRemaining = 0f;
            _animatorFrozenByHitStop = false;
        }

        private void ReleaseMicroHitStop()
        {
            _microHitStopRemaining = 0f;
            if (_animatorFrozenByHitStop && _animator != null)
                _animator.speed = _savedAnimatorSpeed > 0.01f ? _savedAnimatorSpeed : 1.0f;
            _animatorFrozenByHitStop = false;
        }

        private static Transform FindChildNamed(Transform root, string targetName)
        {
            if (root == null)
                return null;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return child;

                Transform nested = FindChildNamed(child, targetName);
                if (nested != null)
                    return nested;
            }

            return null;
        }
    }
}
