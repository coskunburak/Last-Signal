using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S032.5 Stage 2: Zero-GC procedural bone hit-flinch solver driven in <c>LateUpdate</c>
    /// via under-damped angular springs on UpperChest/Chest/Spine and Head bones.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopZombieHitFlinchDriver : MonoBehaviour
    {
        public const float ChestSpringStiffness = 260f;
        public const float ChestSpringDamping = 22f;
        public const float HeadSpringStiffness = 320f;
        public const float HeadSpringDamping = 20f;
        public const float IdleAngleEpsilonDegrees = 0.05f;
        public const float IdleVelEpsilonDegrees = 0.10f;
        public const float MaxChestAngleDegrees = 24f;
        public const float MaxHeadAngleDegrees = 32f;

        private CoopZombieAgent _agent;
        private Transform _chestBone;
        private Transform _headBone;
        private bool _bonesBound;

        private float _chestAngle;
        private float _chestVel;
        private float _headAngle;
        private float _headVel;
        private Vector3 _flinchAxisLocal = Vector3.right;

        public float ChestFlinchAngleDegrees => _chestAngle;
        public float HeadFlinchAngleDegrees => _headAngle;
        public Transform BoundChestBone => _chestBone;
        public Transform BoundHeadBone => _headBone;

        public bool IsFlinching =>
            Mathf.Abs(_chestAngle) >= IdleAngleEpsilonDegrees
            || Mathf.Abs(_headAngle) >= IdleAngleEpsilonDegrees
            || Mathf.Abs(_chestVel) >= IdleVelEpsilonDegrees
            || Mathf.Abs(_headVel) >= IdleVelEpsilonDegrees;

        public static float GetArchetypeFlinchScale(ZombieArchetype archetype, HitZoneKind hitZone)
        {
            switch (archetype)
            {
                case ZombieArchetype.Shambler:
                case ZombieArchetype.Runner:
                case ZombieArchetype.Stalker:
                    return 1.00f;
                case ZombieArchetype.Howler:
                    return 1.15f;
                case ZombieArchetype.ArmoredRiot:
                    return 0.40f;
                case ZombieArchetype.SignalHusk:
                    return hitZone == HitZoneKind.BossNodule ? 1.20f : 0.30f;
                default:
                    return 1.00f;
            }
        }

        public static float GetWeaponFlinchImpulseScale(string weaponId, bool isMelee)
        {
            if (isMelee || string.Equals(weaponId, BalanceCatalog.QuickMeleeWeaponId, StringComparison.Ordinal))
                return 1.40f;

            if (string.Equals(weaponId, "wpn_m9_9mm", StringComparison.Ordinal))
                return 0.85f;
            if (string.Equals(weaponId, "wpn_compact_45", StringComparison.Ordinal))
                return 0.80f;
            if (string.Equals(weaponId, "wpn_ar556_carbine", StringComparison.Ordinal))
                return 1.00f;
            if (string.Equals(weaponId, "wpn_mk14_scout", StringComparison.Ordinal))
                return 1.20f;
            if (string.Equals(weaponId, "wpn_arc_disruptor", StringComparison.Ordinal))
                return 1.10f;
            if (string.Equals(weaponId, "wpn_357_revolver", StringComparison.Ordinal))
                return 1.35f;
            if (string.Equals(weaponId, "wpn_m870_pump", StringComparison.Ordinal))
                return 1.50f;

            return 1.00f;
        }

        private void Awake()
        {
            RebindVisualRoot();
        }

        public void RebindVisualRoot(Transform fallbackVisualRoot = null)
        {
            _agent = GetComponent<CoopZombieAgent>();
            Animator anim = GetComponentInChildren<Animator>(true);
            _chestBone = null;
            _headBone = null;

            if (anim != null && anim.isHuman)
            {
                _chestBone = anim.GetBoneTransform(HumanBodyBones.UpperChest)
                    ?? anim.GetBoneTransform(HumanBodyBones.Chest)
                    ?? anim.GetBoneTransform(HumanBodyBones.Spine);
                _headBone = anim.GetBoneTransform(HumanBodyBones.Head);
            }

            if (_chestBone == null)
                _chestBone = fallbackVisualRoot ?? (transform.childCount > 0 ? transform.GetChild(0) : transform);

            _bonesBound = true;
        }

        public void TriggerBulletFlinch(
            Vector3 hitDirectionWorld,
            HitZoneKind hitZone,
            float weaponImpulseScale,
            ZombieArchetype archetype)
        {
            if (_agent != null && _agent.IsDead)
                return;

            if (!_bonesBound)
                RebindVisualRoot();

            Vector3 flatWorld = new Vector3(hitDirectionWorld.x, 0f, hitDirectionWorld.z);
            if (flatWorld.sqrMagnitude < 0.0001f)
                flatWorld = -transform.forward;
            else
                flatWorld.Normalize();

            Vector3 localDir = transform.InverseTransformDirection(flatWorld);
            localDir.y = 0f;
            if (localDir.sqrMagnitude < 0.0001f)
                localDir = Vector3.back;
            else
                localDir.Normalize();

            Vector3 axis = Vector3.Cross(Vector3.up, localDir);
            _flinchAxisLocal = axis.sqrMagnitude > 0.0001f ? axis.normalized : Vector3.right;

            float massScale = GetArchetypeFlinchScale(archetype, hitZone);
            float clampedWeapon = Mathf.Clamp(weaponImpulseScale, 0.35f, 2.0f);
            float factor = clampedWeapon * massScale;

            _chestAngle = Mathf.Clamp(_chestAngle + 13f * factor, -MaxChestAngleDegrees, MaxChestAngleDegrees);
            _chestVel += 120f * factor;

            if (hitZone == HitZoneKind.Head || hitZone == HitZoneKind.BossNodule)
            {
                _headAngle = Mathf.Clamp(_headAngle + 21f * factor, -MaxHeadAngleDegrees, MaxHeadAngleDegrees);
                _headVel += 190f * factor;
            }
        }

        public void StepFlinch(float dt)
        {
            if (!IsFlinching)
                return;

            if (_agent != null && _agent.IsDead)
            {
                ResetForPool();
                return;
            }

            if (dt <= 0f)
                return;

            float clampedDt = dt > 0.05f ? 0.05f : dt;

            float chestAcc = -ChestSpringStiffness * _chestAngle - ChestSpringDamping * _chestVel;
            _chestVel += chestAcc * clampedDt;
            _chestAngle = Mathf.Clamp(_chestAngle + _chestVel * clampedDt, -MaxChestAngleDegrees, MaxChestAngleDegrees);

            float headAcc = -HeadSpringStiffness * _headAngle - HeadSpringDamping * _headVel;
            _headVel += headAcc * clampedDt;
            _headAngle = Mathf.Clamp(_headAngle + _headVel * clampedDt, -MaxHeadAngleDegrees, MaxHeadAngleDegrees);

            if (!IsFlinching)
            {
                _chestAngle = 0f;
                _chestVel = 0f;
                _headAngle = 0f;
                _headVel = 0f;
            }
        }

        private void LateUpdate()
        {
            if (!Application.isPlaying || !IsFlinching)
                return;

            StepFlinch(Time.deltaTime);

            if (_chestBone != null && Mathf.Abs(_chestAngle) >= IdleAngleEpsilonDegrees)
                _chestBone.localRotation = _chestBone.localRotation * Quaternion.AngleAxis(_chestAngle, _flinchAxisLocal);

            if (_headBone != null && Mathf.Abs(_headAngle) >= IdleAngleEpsilonDegrees)
                _headBone.localRotation = _headBone.localRotation * Quaternion.AngleAxis(_headAngle, _flinchAxisLocal);
        }

        public void ResetForPool()
        {
            _chestAngle = 0f;
            _chestVel = 0f;
            _headAngle = 0f;
            _headVel = 0f;
            _flinchAxisLocal = Vector3.right;
        }
    }
}
