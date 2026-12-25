using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-FEEL-05 WP-02: Zero-GC procedural additive bone hit-flinch and locational stumble
    /// controller driven in LateUpdate() strictly after Animator evaluation.
    /// Drives ZombieHitReactionState, interrupts active melee windup on heavy stagger,
    /// slows zombie locomotion during stagger, and immediately extinguishes eye glow on fatal headshot.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieHitReactionController : MonoBehaviour
    {
        public const float SettleAngleEpsilonDegrees = 0.02f;
        public const float SettleVelEpsilonDegPerSec = 0.05f;
        public const float MaxAngularVelocityDegPerSec = 600.0f;

        private CoopZombieAgent _agent;
        private Animator _animator;
        private CoopZombieEyeGlowController _eyeGlowController;
        private Transform _spineBone;
        private Transform _headBone;
        private bool _rigBound;

        private ZombieHitReactionState _reactionState;
        private ZombieStaggerArchetypeConfig _archetypeConfig = ZombieStaggerArchetypeConfig.Standard;
        private SpringDamper3D _spineSpring;
        private SpringDamper3D _headSpring;
        private float _currentMoveSpeedMultiplier = 1.0f;
        private bool _isFlinchActive;
        private int _lastManualUpdateFrame = -1;
        private int _lastManualLateUpdateFrame = -1;

        public float CurrentMoveSpeedMultiplier => _currentMoveSpeedMultiplier;
        public bool IsStaggered => _reactionState.IsStaggered;
        public float StaggerAccumulated => _reactionState.StaggerAccumulated;
        public float StaggerRemainingSec => _reactionState.StaggerRemainingSec;
        public float StaggerCooldownRemainingSec => _reactionState.StaggerCooldownRemainingSec;
        public bool IsFlinchActive => _isFlinchActive;
        public Float3 CurrentSpineFlinchDeg => _spineSpring.Value;
        public Float3 CurrentHeadFlinchDeg => _headSpring.Value;
        public Transform CachedSpineBone => _spineBone;
        public Transform CachedHeadBone => _headBone;
        public ZombieStaggerArchetypeConfig ArchetypeConfig => _archetypeConfig;
        public HitReactionImpulseResult LastImpulseResult { get; private set; }
        public int StaggerInterruptCount { get; private set; }

        private void Awake()
        {
            RebindRig();
        }

        private void OnEnable()
        {
            ResetReaction();
        }

        private void OnDisable()
        {
            ResetReaction();
        }

        public void ConfigureArchetype(ZombieArchetype archetype, bool isCrawler = false)
        {
            _archetypeConfig = ZombieStaggerArchetypeConfig.FromArchetype(archetype, isCrawler);
        }

        public void ConfigureArchetype(in ZombieStaggerArchetypeConfig config)
        {
            _archetypeConfig = config;
        }

        public void RebindRig()
        {
            _agent = GetComponent<CoopZombieAgent>();
            _animator = GetComponentInChildren<Animator>(true);
            _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();

            _spineBone = null;
            _headBone = null;

            if (_animator != null && _animator.isHuman)
            {
                _spineBone = _animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (_spineBone == null)
                    _spineBone = _animator.GetBoneTransform(HumanBodyBones.Chest);
                if (_spineBone == null)
                    _spineBone = _animator.GetBoneTransform(HumanBodyBones.Spine);

                _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
            }

            if (_spineBone == null)
                _spineBone = FindChildNamed(transform, "UpperChest");
            if (_spineBone == null)
                _spineBone = FindChildNamed(transform, "Chest");
            if (_spineBone == null)
                _spineBone = transform.childCount > 0 ? transform.GetChild(0) : transform;

            if (_headBone == null)
                _headBone = FindChildNamed(transform, "Head");
            if (_headBone == null)
                _headBone = FindChildNamed(transform, "Hitbox_Head");

            _rigBound = true;
        }

        public void BindBonesForTesting(
            Transform spineBone,
            Transform headBone,
            CoopZombieEyeGlowController eyeGlow = null,
            CoopZombieAgent agent = null)
        {
            _spineBone = spineBone;
            _headBone = headBone;
            if (eyeGlow != null)
                _eyeGlowController = eyeGlow;
            if (agent != null)
                _agent = agent;
            _rigBound = true;
        }

        public HitReactionImpulseResult ApplyBulletHit(
            HitZoneKind zoneKind,
            string weaponId,
            bool isMelee,
            Vector3 bulletDirectionWorld,
            bool isFatal = false)
        {
            ZombieHitZone zone = ZombieHitReactionState.MapHitZoneKind(zoneKind);
            float staggerPower = ZombieHitReactionState.GetWeaponStaggerPower(weaponId, isMelee);
            return ApplyBulletHit(zone, staggerPower, bulletDirectionWorld, isFatal);
        }

        public HitReactionImpulseResult ApplyBulletHit(
            ZombieHitZone zone,
            float weaponStaggerPower,
            Vector3 bulletDirectionWorld,
            bool isFatal = false)
        {
            if (!_rigBound)
                RebindRig();

            Vector3 localDirUnity = transform.InverseTransformDirection(bulletDirectionWorld);
            Float3 localDir = new Float3(localDirUnity.x, localDirUnity.y, localDirUnity.z);

            HitReactionImpulseResult result = _reactionState.ApplyHit(
                in _archetypeConfig,
                zone,
                weaponStaggerPower,
                localDir);
            LastImpulseResult = result;

            if (isFatal && zone == ZombieHitZone.Head)
            {
                if (_eyeGlowController == null)
                    _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
                if (_eyeGlowController != null)
                    _eyeGlowController.TriggerDeathExtinguish(0f);
                return result;
            }

            if (!isFatal)
            {
                _spineSpring.Value = (_spineSpring.Value + result.SpineRotImpulseDeg)
                    .Clamp(-ZombieHitReactionState.MaxBoneAngleDegrees, ZombieHitReactionState.MaxBoneAngleDegrees);
                _spineSpring.Velocity = (_spineSpring.Velocity + result.SpineRotImpulseDeg * 10.0f)
                    .Clamp(-MaxAngularVelocityDegPerSec, MaxAngularVelocityDegPerSec);

                _headSpring.Value = (_headSpring.Value + result.HeadRotImpulseDeg)
                    .Clamp(-ZombieHitReactionState.MaxBoneAngleDegrees, ZombieHitReactionState.MaxBoneAngleDegrees);
                _headSpring.Velocity = (_headSpring.Velocity + result.HeadRotImpulseDeg * 10.0f)
                    .Clamp(-MaxAngularVelocityDegPerSec, MaxAngularVelocityDegPerSec);

                _isFlinchActive = true;

                _currentMoveSpeedMultiplier = _reactionState.IsStaggered
                    ? ClampSpeedMult(_archetypeConfig.StaggerSpeedMultiplier)
                    : 1.0f;

                if (result.TriggeredStaggerInterrupt)
                {
                    StaggerInterruptCount++;
                    if (_agent != null)
                        _agent.CancelMeleeWindupFromStagger();
                }
            }

            return result;
        }

        public void ApplyExternalStagger(float staggerDurationSec, Vector3 impulseDirWorld, bool cancelWindup)
        {
            if (!_rigBound)
                RebindRig();

            if (float.IsNaN(staggerDurationSec) || float.IsInfinity(staggerDurationSec) || staggerDurationSec <= 0f)
                return;

            _reactionState.StaggerAccumulated = 0f;
            _reactionState.StaggerRemainingSec = Mathf.Max(_reactionState.StaggerRemainingSec, staggerDurationSec);
            _currentMoveSpeedMultiplier = ClampSpeedMult(_archetypeConfig.StaggerSpeedMultiplier);

            Float3 spineImpulse = new Float3(cancelWindup ? -22f : -16f, 0f, 0f)
                .Clamp(-ZombieHitReactionState.MaxBoneAngleDegrees, ZombieHitReactionState.MaxBoneAngleDegrees);
            Float3 headImpulse = new Float3(cancelWindup ? -14f : -10f, 0f, 0f)
                .Clamp(-ZombieHitReactionState.MaxBoneAngleDegrees, ZombieHitReactionState.MaxBoneAngleDegrees);

            _spineSpring.Value = (_spineSpring.Value + spineImpulse)
                .Clamp(-ZombieHitReactionState.MaxBoneAngleDegrees, ZombieHitReactionState.MaxBoneAngleDegrees);
            _spineSpring.Velocity = (_spineSpring.Velocity + spineImpulse * 10.0f)
                .Clamp(-MaxAngularVelocityDegPerSec, MaxAngularVelocityDegPerSec);

            _headSpring.Value = (_headSpring.Value + headImpulse)
                .Clamp(-ZombieHitReactionState.MaxBoneAngleDegrees, ZombieHitReactionState.MaxBoneAngleDegrees);
            _headSpring.Velocity = (_headSpring.Velocity + headImpulse * 10.0f)
                .Clamp(-MaxAngularVelocityDegPerSec, MaxAngularVelocityDegPerSec);

            _isFlinchActive = true;

            if (cancelWindup)
            {
                StaggerInterruptCount++;
                if (_agent != null)
                    _agent.CancelMeleeWindupFromStagger();
            }
            else if (_agent != null)
            {
                _agent.RefreshMicroStaggerSpeed();
            }
        }

        public void TickStagger(float dt)
        {
            if (!_reactionState.IsStaggered &&
                _reactionState.StaggerAccumulated <= 0f &&
                _reactionState.StaggerCooldownRemainingSec <= 0f)
            {
                if (!Mathf.Approximately(_currentMoveSpeedMultiplier, 1.0f))
                {
                    _currentMoveSpeedMultiplier = 1.0f;
                    if (_agent != null)
                        _agent.RefreshMicroStaggerSpeed();
                }
                return;
            }

            float prevMult = _currentMoveSpeedMultiplier;
            float nextMult = _reactionState.Step(in _archetypeConfig, dt);
            _currentMoveSpeedMultiplier = nextMult;

            if (_agent != null && Mathf.Abs(nextMult - prevMult) > 0.001f)
                _agent.RefreshMicroStaggerSpeed();
        }

        public void TickAndApplyBoneFlinch(float dt)
        {
            if (!_isFlinchActive)
                return;

            _spineSpring.Step(
                Float3.Zero,
                ZombieHitReactionState.BoneSpringFrequencyHz,
                ZombieHitReactionState.BoneSpringDampingRatio,
                dt);
            _spineSpring.Value = _spineSpring.Value.Clamp(
                -ZombieHitReactionState.MaxBoneAngleDegrees,
                ZombieHitReactionState.MaxBoneAngleDegrees);

            _headSpring.Step(
                Float3.Zero,
                ZombieHitReactionState.BoneSpringFrequencyHz,
                ZombieHitReactionState.BoneSpringDampingRatio,
                dt);
            _headSpring.Value = _headSpring.Value.Clamp(
                -ZombieHitReactionState.MaxBoneAngleDegrees,
                ZombieHitReactionState.MaxBoneAngleDegrees);

            bool spineSettled = _spineSpring.Value.MagnitudeSquared < (SettleAngleEpsilonDegrees * SettleAngleEpsilonDegrees)
                && _spineSpring.Velocity.MagnitudeSquared < (SettleVelEpsilonDegPerSec * SettleVelEpsilonDegPerSec);
            bool headSettled = _headSpring.Value.MagnitudeSquared < (SettleAngleEpsilonDegrees * SettleAngleEpsilonDegrees)
                && _headSpring.Velocity.MagnitudeSquared < (SettleVelEpsilonDegPerSec * SettleVelEpsilonDegPerSec);

            if (spineSettled && headSettled)
            {
                _spineSpring.Reset();
                _headSpring.Reset();
                _isFlinchActive = false;
                return;
            }

            Float3 sv = _spineSpring.Value;
            if (_spineBone != null && sv.MagnitudeSquared >= (SettleAngleEpsilonDegrees * SettleAngleEpsilonDegrees))
                _spineBone.localRotation = _spineBone.localRotation * Quaternion.Euler(sv.X, sv.Y, sv.Z);

            Float3 hv = _headSpring.Value;
            if (_headBone != null && hv.MagnitudeSquared >= (SettleAngleEpsilonDegrees * SettleAngleEpsilonDegrees))
                _headBone.localRotation = _headBone.localRotation * Quaternion.Euler(hv.X, hv.Y, hv.Z);
        }

        public void StepForTesting(float dt)
        {
            int frame = Time.frameCount;
            _lastManualUpdateFrame = frame;
            _lastManualLateUpdateFrame = frame;
            TickStagger(dt);
            TickAndApplyBoneFlinch(dt);
        }

        public void ResetReaction()
        {
            _reactionState.Reset();
            _spineSpring.Reset();
            _headSpring.Reset();
            _currentMoveSpeedMultiplier = 1.0f;
            _isFlinchActive = false;
            LastImpulseResult = default;
        }

        private void Update()
        {
            if (!Application.isPlaying || _lastManualUpdateFrame == Time.frameCount)
                return;

            TickStagger(Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || _lastManualLateUpdateFrame == Time.frameCount)
                return;

            TickAndApplyBoneFlinch(Time.deltaTime);
        }

        private static float ClampSpeedMult(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 1.0f;
            return Mathf.Clamp(value, 0.10f, 1.0f);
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
