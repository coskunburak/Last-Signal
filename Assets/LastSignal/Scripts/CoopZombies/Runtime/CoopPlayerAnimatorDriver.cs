using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Production runtime driver for Kevin Iglesias Human Soldier Animations 2.0
    /// (<c>AC_CoopPlayer_Soldier</c> &amp; Female override). Zero steady-state GC allocations.
    /// Shared by 1P shadow body and S024 3P remote player puppets.
    /// </summary>
    public sealed class CoopPlayerAnimatorDriver : MonoBehaviour
    {
        private static readonly int HashMoveX = Animator.StringToHash(CoopPlayerAnimatorParams.MoveX);
        private static readonly int HashMoveY = Animator.StringToHash(CoopPlayerAnimatorParams.MoveY);
        private static readonly int HashSpeedNormalized = Animator.StringToHash(CoopPlayerAnimatorParams.SpeedNormalized);
        private static readonly int HashAimPitchNormalized = Animator.StringToHash(CoopPlayerAnimatorParams.AimPitchNormalized);

        private static readonly int HashWeaponClass = Animator.StringToHash(CoopPlayerAnimatorParams.WeaponClass);
        private static readonly int HashPosture = Animator.StringToHash(CoopPlayerAnimatorParams.Posture);
        private static readonly int HashDamageVariant = Animator.StringToHash(CoopPlayerAnimatorParams.DamageVariant);
        private static readonly int HashDeathVariant = Animator.StringToHash(CoopPlayerAnimatorParams.DeathVariant);

        private static readonly int HashIsAiming = Animator.StringToHash(CoopPlayerAnimatorParams.IsAiming);
        private static readonly int HashIsSprinting = Animator.StringToHash(CoopPlayerAnimatorParams.IsSprinting);
        private static readonly int HashIsReloading = Animator.StringToHash(CoopPlayerAnimatorParams.IsReloading);
        private static readonly int HashIsGrounded = Animator.StringToHash(CoopPlayerAnimatorParams.IsGrounded);
        private static readonly int HashIsDowned = Animator.StringToHash(CoopPlayerAnimatorParams.IsDowned);
        private static readonly int HashIsDead = Animator.StringToHash(CoopPlayerAnimatorParams.IsDead);
        private static readonly int HashIsBleeding = Animator.StringToHash(CoopPlayerAnimatorParams.IsBleeding);
        private static readonly int HashIsCrouching = Animator.StringToHash(CoopPlayerAnimatorParams.IsCrouching);
        private static readonly int HashIsSliding = Animator.StringToHash(CoopPlayerAnimatorParams.IsSliding);

        private static readonly int HashTrigFire = Animator.StringToHash(CoopPlayerAnimatorParams.TrigFire);
        private static readonly int HashTrigReload = Animator.StringToHash(CoopPlayerAnimatorParams.TrigReload);
        private static readonly int HashTrigThrowGrenade = Animator.StringToHash(CoopPlayerAnimatorParams.TrigThrowGrenade);
        private static readonly int HashTrigQuickMelee = Animator.StringToHash(CoopPlayerAnimatorParams.TrigQuickMelee);
        private static readonly int HashTrigWeaponSwap = Animator.StringToHash(CoopPlayerAnimatorParams.TrigWeaponSwap);
        private static readonly int HashTrigHitReact = Animator.StringToHash(CoopPlayerAnimatorParams.TrigHitReact);
        private static readonly int HashTrigDeath = Animator.StringToHash(CoopPlayerAnimatorParams.TrigDeath);
        private static readonly int HashTrigRevive = Animator.StringToHash(CoopPlayerAnimatorParams.TrigRevive);
        private static readonly int HashTrigJump = Animator.StringToHash(CoopPlayerAnimatorParams.TrigJump);

        private static readonly int HashSocialId = Animator.StringToHash(CoopPlayerAnimatorParams.SocialId);
        private static readonly int HashTrigRoll = Animator.StringToHash(CoopPlayerAnimatorParams.TrigRoll);
        private static readonly int HashTrigSocial = Animator.StringToHash(CoopPlayerAnimatorParams.TrigSocial);

        [Header("Human Soldier Animator Bindings")]
        [SerializeField] private Animator _animator;
        [SerializeField] private Transform _upperBodyAimBone;
        [SerializeField] private Transform _rightHandWeaponSocket;

        [Header("Locomotion & Upper-Body Aim Tuning")]
        [SerializeField, Range(0.01f, 0.25f)] private float _locomotionDampSeconds = 0.08f;
        [SerializeField, Range(15f, 75f)] private float _maxSpinePitchDegrees = 55f;
        [SerializeField] private bool _enableProceduralSpineAimPitch = true;

        private bool _hasSocialIdParam;
        private bool _hasTrigSocialParam;
        private bool _hasTrigRollParam;
        private Renderer[] _cachedRenderers = Array.Empty<Renderer>();
        private CoopPlayerAnimationState _lastAppliedState;
        private float _currentAimPitchDeg;
        private int _upperBodyLayerIndex = 1;
        private int _handsLayerIndex = 2;
        private bool _wasDowned;
        private bool _wasDead;

        public Animator Animator => _animator;
        public Transform UpperBodyAimBone => _upperBodyAimBone;
        public Transform RightHandWeaponSocket => _rightHandWeaponSocket;
        public CoopPlayerAnimationState LastAppliedState => _lastAppliedState;

        private void Awake()
        {
            ResolveComponents();
            CacheRenderers();
        }

        public void Configure(
            Animator animator,
            Transform upperBodyAimBone = null,
            Transform rightHandWeaponSocket = null)
        {
            _animator = animator != null ? animator : GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);
            _upperBodyAimBone = upperBodyAimBone;
            _rightHandWeaponSocket = rightHandWeaponSocket;
            ResolveComponents();
            CacheRenderers();
        }

        public void ApplyState(in CoopPlayerAnimationState state, float deltaTime)
        {
            _lastAppliedState = state;
            _currentAimPitchDeg = state.AimPitchNormalized * _maxSpinePitchDegrees;

            if (_animator == null || !_animator.isActiveAndEnabled)
                return;

            if (deltaTime > 0f && _locomotionDampSeconds > 0f)
            {
                _animator.SetFloat(HashMoveX, state.MoveX, _locomotionDampSeconds, deltaTime);
                _animator.SetFloat(HashMoveY, state.MoveY, _locomotionDampSeconds, deltaTime);
                _animator.SetFloat(HashSpeedNormalized, state.SpeedNormalized, _locomotionDampSeconds, deltaTime);
                _animator.SetFloat(HashAimPitchNormalized, state.AimPitchNormalized, _locomotionDampSeconds, deltaTime);
            }
            else
            {
                _animator.SetFloat(HashMoveX, state.MoveX);
                _animator.SetFloat(HashMoveY, state.MoveY);
                _animator.SetFloat(HashSpeedNormalized, state.SpeedNormalized);
                _animator.SetFloat(HashAimPitchNormalized, state.AimPitchNormalized);
            }

            _animator.SetInteger(HashWeaponClass, (int)state.WeaponClass);
            _animator.SetInteger(HashPosture, (int)state.Posture);
            _animator.SetBool(HashIsAiming, state.IsAiming);
            _animator.SetBool(HashIsSprinting, state.IsSprinting);
            _animator.SetBool(HashIsReloading, state.IsReloading);
            _animator.SetBool(HashIsGrounded, state.IsGrounded);
            _animator.SetBool(HashIsDowned, state.IsDowned);
            _animator.SetBool(HashIsDead, state.IsDead);
            _animator.SetBool(HashIsBleeding, state.IsBleeding);
            _animator.SetBool(HashIsCrouching, state.IsCrouching);
            _animator.SetBool(HashIsSliding, state.IsSliding);

            // Suppress upper-body & hands overlay layers during full-body Downed Prone or Death animations.
            float upperTargetWeight = (state.IsDowned || state.IsDead) ? 0f : 1f;
            float handsTargetWeight = (state.IsDowned || state.IsDead || state.WeaponClass == CoopSoldierWeaponClass.Unarmed) ? 0f : 1f;
            SetLayerWeightSmooth(_upperBodyLayerIndex, upperTargetWeight, deltaTime);
            SetLayerWeightSmooth(_handsLayerIndex, handsTargetWeight, deltaTime);

            if (_wasDowned && !state.IsDowned && !state.IsDead)
                _animator.SetTrigger(HashTrigRevive);
            if (!_wasDead && state.IsDead)
                _animator.SetTrigger(HashTrigDeath);

            _wasDowned = state.IsDowned;
            _wasDead = state.IsDead;
        }

        public void TriggerFire(bool isAiming)
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            _animator.SetBool(HashIsAiming, isAiming);
            _animator.SetTrigger(HashTrigFire);
        }

        public void TriggerReload()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            _animator.SetTrigger(HashTrigReload);
        }

        public void TriggerQuickMelee()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            _animator.SetTrigger(HashTrigQuickMelee);
        }

        public void TriggerThrowGrenade()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            _animator.SetTrigger(HashTrigThrowGrenade);
        }

        public void TriggerWeaponSwap()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            _animator.SetTrigger(HashTrigWeaponSwap);
        }

        public void TriggerHitReact(int variantIndex = 0)
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            int clamped = variantIndex < 0 ? 0 : (variantIndex % 5);
            _animator.SetInteger(HashDamageVariant, clamped);
            _animator.SetTrigger(HashTrigHitReact);
        }

        public void TriggerDeath(int variantIndex = 0)
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            int clamped = variantIndex < 0 ? 0 : (variantIndex % 5);
            _animator.SetInteger(HashDeathVariant, clamped);
            _animator.SetTrigger(HashTrigDeath);
        }

        public void TriggerRevive()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            _animator.SetTrigger(HashTrigRevive);
        }

        public void TriggerJump()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            _animator.SetTrigger(HashTrigJump);
        }

        public void TriggerSocial(int socialId)
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            if (_hasSocialIdParam) _animator.SetInteger(HashSocialId, Mathf.Clamp(socialId, 1, 4));
            if (_hasTrigSocialParam) _animator.SetTrigger(HashTrigSocial);
        }

        public void TriggerRoll()
        {
            if (_animator == null || !_animator.isActiveAndEnabled) return;
            if (_hasTrigRollParam) _animator.SetTrigger(HashTrigRoll);
        }

        public void SetBodyVisibilityMode(bool visible, bool castShadowsOnly = false)
        {
            if (_cachedRenderers == null || _cachedRenderers.Length == 0)
                CacheRenderers();

            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                Renderer r = _cachedRenderers[i];
                if (r == null) continue;

                r.enabled = visible || castShadowsOnly;
                r.shadowCastingMode = castShadowsOnly
                    ? ShadowCastingMode.ShadowsOnly
                    : ShadowCastingMode.On;
            }
        }

        private void LateUpdate()
        {
            if (!_enableProceduralSpineAimPitch || _upperBodyAimBone == null)
                return;
            if (_lastAppliedState.IsDead || _lastAppliedState.IsDowned)
                return;

            if (Mathf.Abs(_currentAimPitchDeg) > 0.05f)
                _upperBodyAimBone.localRotation *= Quaternion.Euler(_currentAimPitchDeg, 0f, 0f);
        }

        private void SetLayerWeightSmooth(int layerIndex, float targetWeight, float deltaTime)
        {
            if (_animator == null || layerIndex < 0 || layerIndex >= _animator.layerCount)
                return;

            if (deltaTime <= 0f)
            {
                _animator.SetLayerWeight(layerIndex, targetWeight);
                return;
            }

            float current = _animator.GetLayerWeight(layerIndex);
            float next = Mathf.MoveTowards(current, targetWeight, deltaTime * 10f);
            _animator.SetLayerWeight(layerIndex, next);
        }

        private void ResolveComponents()
        {
            if (_animator == null)
                _animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);

            if (_animator != null)
            {
                if (_animator.isHuman)
                {
                    if (_upperBodyAimBone == null)
                    {
                        _upperBodyAimBone = _animator.GetBoneTransform(HumanBodyBones.UpperChest)
                            ?? _animator.GetBoneTransform(HumanBodyBones.Chest)
                            ?? _animator.GetBoneTransform(HumanBodyBones.Spine);
                    }

                    if (_rightHandWeaponSocket == null)
                        _rightHandWeaponSocket = _animator.GetBoneTransform(HumanBodyBones.RightHand);
                }

                int upper = _animator.GetLayerIndex("UpperBody_Combat");
                if (upper >= 0) _upperBodyLayerIndex = upper;

                int hands = _animator.GetLayerIndex("Hands_Grip");
                if (hands >= 0) _handsLayerIndex = hands;

                _hasSocialIdParam = false;
                _hasTrigSocialParam = false;
                _hasTrigRollParam = false;
                if (_animator.runtimeAnimatorController != null)
                {
                    AnimatorControllerParameter[] ps = _animator.parameters;
                    for (int i = 0; i < ps.Length; i++)
                    {
                        if (ps[i].nameHash == HashSocialId) _hasSocialIdParam = true;
                        else if (ps[i].nameHash == HashTrigSocial) _hasTrigSocialParam = true;
                        else if (ps[i].nameHash == HashTrigRoll) _hasTrigRollParam = true;
                    }
                }
            }
        }

        private void CacheRenderers()
        {
            _cachedRenderers = GetComponentsInChildren<Renderer>(true) ?? Array.Empty<Renderer>();
        }

        private void OnDisable()
        {
            _wasDowned = false;
            _wasDead = false;
            _currentAimPitchDeg = 0f;
        }
    }
}
