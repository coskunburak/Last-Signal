using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.AI;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-02 WP-02: Zero-GC regional ragdoll controller.
    /// Caches ragdoll Rigidbodies, Colliders, and initial local bone poses in Awake(),
    /// activates physics with localized AddForceAtPosition torque on the struck bone,
    /// clamps bone speeds &lt;= 9.5 m/s, auto-sleeps after 3.5s (or settle &lt; 0.08 m/s),
    /// and restores kinematic Animator/NavMeshAgent state cleanly on pool recycle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopRegionalRagdollController : MonoBehaviour
    {
        private const int ZoneSlotCount = 8;

        private Animator _animator;
        private NavMeshAgent _navAgent;
        private Rigidbody[] _ragdollBodies = Array.Empty<Rigidbody>();
        private Collider[] _ragdollColliders = Array.Empty<Collider>();
        private Transform[] _ragdollTransforms = Array.Empty<Transform>();
        private Vector3[] _initialLocalPositions = Array.Empty<Vector3>();
        private Quaternion[] _initialLocalRotations = Array.Empty<Quaternion>();
        private readonly Rigidbody[] _zoneRigidbodies = new Rigidbody[ZoneSlotCount];

        private readonly List<Rigidbody> _scratchBodies = new List<Rigidbody>(24);
        private readonly List<Collider> _scratchColliders = new List<Collider>(24);

        private bool _initialized;
        private bool _hadAnimator;
        private bool _hadNavAgent;
        private bool _animatorOriginallyEnabled;
        private bool _navAgentOriginallyEnabled;
        private float _ragdollElapsedSec;

        public bool IsRagdollActive { get; private set; }
        public bool IsAutoSlept { get; private set; }
        public float RagdollElapsedSeconds => _ragdollElapsedSec;
        public int RagdollBoneCount => _ragdollBodies != null ? _ragdollBodies.Length : 0;
        public bool HasRagdollBodies => _ragdollBodies != null && _ragdollBodies.Length > 0;
        public LimbZone LastStruckZone { get; private set; }
        public Vector3 LastAppliedImpulse { get; private set; }
        public Vector3 LastAppliedSpinTorque { get; private set; }
        public Rigidbody LastImpulsedRigidbody { get; private set; }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void FixedUpdate()
        {
            StepRagdollPhysics(Time.fixedDeltaTime);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            CacheRagdollRig();
            _initialized = true;
        }

        public void CacheRagdollRig()
        {
            _animator = GetComponentInChildren<Animator>(true);
            _navAgent = GetComponent<NavMeshAgent>();

            _hadAnimator = _animator != null;
            _animatorOriginallyEnabled = _animator != null && _animator.enabled;
            _hadNavAgent = _navAgent != null;
            _navAgentOriginallyEnabled = _navAgent != null && _navAgent.enabled;

            _scratchBodies.Clear();
            _scratchColliders.Clear();

            Rigidbody[] allBodies = GetComponentsInChildren<Rigidbody>(true);
            for (int i = 0; i < allBodies.Length; i++)
            {
                Rigidbody rb = allBodies[i];
                if (rb == null || rb.transform == transform)
                    continue;
                if (rb.GetComponent<CoopZombieHitbox>() != null)
                    continue;

                _scratchBodies.Add(rb);
                Collider[] cols = rb.GetComponents<Collider>();
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null && cols[c].GetComponent<CoopZombieHitbox>() == null)
                        _scratchColliders.Add(cols[c]);
                }
            }

            ApplyCachedArrays(_scratchBodies.ToArray(), _scratchColliders.ToArray());
        }

        public void BindRagdollRigForTesting(
            Animator animator,
            NavMeshAgent navAgent,
            Rigidbody[] bodies,
            Collider[] colliders = null)
        {
            _animator = animator;
            _navAgent = navAgent;

            _hadAnimator = _animator != null;
            _animatorOriginallyEnabled = _animator != null && _animator.enabled;
            _hadNavAgent = _navAgent != null;
            _navAgentOriginallyEnabled = _navAgent != null && _navAgent.enabled;

            Rigidbody[] safeBodies = bodies ?? Array.Empty<Rigidbody>();
            Collider[] resolvedColliders = colliders;
            if (resolvedColliders == null)
            {
                _scratchColliders.Clear();
                for (int i = 0; i < safeBodies.Length; i++)
                {
                    if (safeBodies[i] == null)
                        continue;
                    Collider[] cols = safeBodies[i].GetComponents<Collider>();
                    for (int c = 0; c < cols.Length; c++)
                    {
                        if (cols[c] != null)
                            _scratchColliders.Add(cols[c]);
                    }
                }
                resolvedColliders = _scratchColliders.ToArray();
            }

            ApplyCachedArrays(safeBodies, resolvedColliders);
            _initialized = true;
        }

        public void BindZoneRigidbody(LimbZone zone, Rigidbody rb)
        {
            int idx = (int)zone;
            if (idx >= 0 && idx < ZoneSlotCount)
                _zoneRigidbodies[idx] = rb;
        }

        public bool ActivateRagdoll(LimbZone struckZone, Vector3 hitWorldPoint, Vector3 impulseWorldNs)
        {
            EnsureInitialized();

            if (!HasRagdollBodies)
                return false;

            if (_animator != null)
                _animator.enabled = false;
            if (_navAgent != null && _navAgent.enabled)
                _navAgent.enabled = false;

            IsRagdollActive = true;
            IsAutoSlept = false;
            _ragdollElapsedSec = 0f;
            LastStruckZone = struckZone;
            LastAppliedImpulse = impulseWorldNs;
            LastImpulsedRigidbody = null;

            for (int i = 0; i < _ragdollColliders.Length; i++)
            {
                if (_ragdollColliders[i] != null)
                    _ragdollColliders[i].enabled = true;
            }

            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null)
                    continue;

                rb.isKinematic = false;
                rb.useGravity = true;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.WakeUp();
            }

            Rigidbody targetRb = ResolveZoneRigidbody(struckZone, hitWorldPoint);
            if (targetRb != null)
            {
                targetRb.AddForceAtPosition(impulseWorldNs, hitWorldPoint, ForceMode.Impulse);
                LastImpulsedRigidbody = targetRb;
            }

            ClampAllBoneVelocities();
            return true;
        }

        public bool ActivateRagdollWithTorque(
            LimbZone struckZone,
            Vector3 hitWorldPoint,
            Vector3 linearImpulseWorldNs,
            Vector3 spinTorqueWorldNms)
        {
            if (!ActivateRagdoll(struckZone, hitWorldPoint, linearImpulseWorldNs))
                return false;

            LastAppliedSpinTorque = spinTorqueWorldNms;
            if (LastImpulsedRigidbody != null)
                LastImpulsedRigidbody.AddTorque(spinTorqueWorldNms, ForceMode.Impulse);

            Rigidbody torsoRb = _zoneRigidbodies[(int)LimbZone.Torso];
            if (torsoRb != null && !ReferenceEquals(torsoRb, LastImpulsedRigidbody))
                torsoRb.AddTorque(spinTorqueWorldNms * 0.40f, ForceMode.Impulse);

            ClampAllBoneVelocities();
            return true;
        }

        public void StepRagdollPhysics(float dt)
        {
            if (!IsRagdollActive || IsAutoSlept)
                return;

            float clampedDt = HeadlessStumbleState.ClampDt(dt);
            _ragdollElapsedSec += clampedDt;

            if (_ragdollBodies == null || _ragdollBodies.Length == 0)
            {
                if (_ragdollElapsedSec >= RagdollImpulseCalculator.AutoSleepTimeoutSec)
                    IsAutoSlept = true;
                return;
            }

            float maxLinSq = 0f;
            float maxAngSq = 0f;
            float maxSpeed = RagdollImpulseCalculator.MaxRagdollBoneSpeedMps;
            float maxSpeedSq = maxSpeed * maxSpeed;

            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null || rb.isKinematic)
                    continue;

                Vector3 linVel = rb.linearVelocity;
                float linSq = linVel.sqrMagnitude;
                if (linSq > maxSpeedSq)
                {
                    linVel = linVel * (maxSpeed / Mathf.Sqrt(linSq));
                    rb.linearVelocity = linVel;
                    linSq = maxSpeedSq;
                }

                float angSq = rb.angularVelocity.sqrMagnitude;
                if (linSq > maxLinSq) maxLinSq = linSq;
                if (angSq > maxAngSq) maxAngSq = angSq;
            }

            float sleepThreshSq = RagdollImpulseCalculator.AutoSleepVelocityThresholdMps *
                                  RagdollImpulseCalculator.AutoSleepVelocityThresholdMps;

            bool timedOut = _ragdollElapsedSec >= RagdollImpulseCalculator.AutoSleepTimeoutSec;
            bool settled = _ragdollElapsedSec >= RagdollImpulseCalculator.AutoSleepMinDelaySec &&
                           maxLinSq < sleepThreshSq &&
                           maxAngSq < sleepThreshSq;

            if (timedOut || settled)
                FreezeRagdollBodies();
        }

        public void ResetForPool()
        {
            if (!_initialized)
                return;

            FreezeRagdollBodies();

            if (_ragdollTransforms != null)
            {
                for (int i = 0; i < _ragdollTransforms.Length; i++)
                {
                    Transform tr = _ragdollTransforms[i];
                    if (tr == null)
                        continue;

                    tr.localPosition = _initialLocalPositions[i];
                    tr.localRotation = _initialLocalRotations[i];
                }
            }

            if (_ragdollColliders != null)
            {
                for (int i = 0; i < _ragdollColliders.Length; i++)
                {
                    if (_ragdollColliders[i] != null)
                        _ragdollColliders[i].enabled = false;
                }
            }

            if (_hadAnimator && _animator != null)
                _animator.enabled = _animatorOriginallyEnabled || true;
            if (_hadNavAgent && _navAgent != null)
                _navAgent.enabled = _navAgentOriginallyEnabled;

            IsRagdollActive = false;
            IsAutoSlept = false;
            _ragdollElapsedSec = 0f;
            LastAppliedImpulse = Vector3.zero;
            LastAppliedSpinTorque = Vector3.zero;
            LastImpulsedRigidbody = null;
        }

        private void ApplyCachedArrays(Rigidbody[] bodies, Collider[] colliders)
        {
            _ragdollBodies = bodies;
            _ragdollColliders = colliders;

            int count = _ragdollBodies.Length;
            _ragdollTransforms = new Transform[count];
            _initialLocalPositions = new Vector3[count];
            _initialLocalRotations = new Quaternion[count];

            for (int i = 0; i < count; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null)
                    continue;

                Transform tr = rb.transform;
                _ragdollTransforms[i] = tr;
                _initialLocalPositions[i] = tr.localPosition;
                _initialLocalRotations[i] = tr.localRotation;

                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = true;
                rb.useGravity = false;
                rb.Sleep();
            }

            for (int i = 0; i < _ragdollColliders.Length; i++)
            {
                if (_ragdollColliders[i] != null)
                    _ragdollColliders[i].enabled = false;
            }

            ResolveZoneRigidbodies();
        }

        private void ResolveZoneRigidbodies()
        {
            for (int i = 0; i < ZoneSlotCount; i++)
                _zoneRigidbodies[i] = null;

            if (_animator != null && _animator.isHuman)
            {
                _zoneRigidbodies[(int)LimbZone.Head] = FindRigidbodyOnBone(_animator.GetBoneTransform(HumanBodyBones.Head));
                _zoneRigidbodies[(int)LimbZone.LeftUpperArm] = FindRigidbodyOnBone(_animator.GetBoneTransform(HumanBodyBones.LeftUpperArm));
                _zoneRigidbodies[(int)LimbZone.LeftForearm] = FindRigidbodyOnBone(_animator.GetBoneTransform(HumanBodyBones.LeftLowerArm));
                _zoneRigidbodies[(int)LimbZone.RightUpperArm] = FindRigidbodyOnBone(_animator.GetBoneTransform(HumanBodyBones.RightUpperArm));
                _zoneRigidbodies[(int)LimbZone.RightForearm] = FindRigidbodyOnBone(_animator.GetBoneTransform(HumanBodyBones.RightLowerArm));
                _zoneRigidbodies[(int)LimbZone.LeftLeg] = FindRigidbodyOnBone(_animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg));
                _zoneRigidbodies[(int)LimbZone.RightLeg] = FindRigidbodyOnBone(_animator.GetBoneTransform(HumanBodyBones.RightUpperLeg));
                _zoneRigidbodies[(int)LimbZone.Torso] = FindRigidbodyOnBone(
                    _animator.GetBoneTransform(HumanBodyBones.Chest)
                    ?? _animator.GetBoneTransform(HumanBodyBones.Spine)
                    ?? _animator.GetBoneTransform(HumanBodyBones.Hips));
            }

            TryAssignByName(LimbZone.Head, "B-head", "Head");
            TryAssignByName(LimbZone.LeftUpperArm, "B-upper_arm.L", "LeftUpperArm");
            TryAssignByName(LimbZone.LeftForearm, "B-forearm.L", "LeftLowerArm", "LeftForearm");
            TryAssignByName(LimbZone.RightUpperArm, "B-upper_arm.R", "RightUpperArm");
            TryAssignByName(LimbZone.RightForearm, "B-forearm.R", "RightLowerArm", "RightForearm");
            TryAssignByName(LimbZone.LeftLeg, "B-thigh.L", "LeftUpperLeg", "LeftLeg");
            TryAssignByName(LimbZone.RightLeg, "B-thigh.R", "RightUpperLeg", "RightLeg");
            TryAssignByName(LimbZone.Torso, "B-chest", "Chest", "B-hips");
        }

        private void TryAssignByName(LimbZone zone, string a, string b = null, string c = null)
        {
            int idx = (int)zone;
            if (_zoneRigidbodies[idx] != null || _ragdollBodies == null)
                return;

            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null)
                    continue;
                string n = rb.name;
                if (string.Equals(n, a, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(b) && string.Equals(n, b, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(c) && string.Equals(n, c, StringComparison.OrdinalIgnoreCase)))
                {
                    _zoneRigidbodies[idx] = rb;
                    return;
                }
            }
        }

        private Rigidbody ResolveZoneRigidbody(LimbZone zone, Vector3 hitWorldPoint)
        {
            int idx = (int)zone;
            if (idx >= 0 && idx < ZoneSlotCount && _zoneRigidbodies[idx] != null)
                return _zoneRigidbodies[idx];

            Rigidbody closest = null;
            float bestDistSq = float.MaxValue;
            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null)
                    continue;

                float dSq = (rb.worldCenterOfMass - hitWorldPoint).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    closest = rb;
                }
            }
            return closest;
        }

        private void ClampAllBoneVelocities()
        {
            float maxSpeed = RagdollImpulseCalculator.MaxRagdollBoneSpeedMps;
            float maxSpeedSq = maxSpeed * maxSpeed;

            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null || rb.isKinematic)
                    continue;

                Vector3 vel = rb.linearVelocity;
                float sq = vel.sqrMagnitude;
                if (sq > maxSpeedSq)
                    rb.linearVelocity = vel * (maxSpeed / Mathf.Sqrt(sq));
            }
        }

        private void FreezeRagdollBodies()
        {
            if (_ragdollBodies != null)
            {
                for (int i = 0; i < _ragdollBodies.Length; i++)
                {
                    Rigidbody rb = _ragdollBodies[i];
                    if (rb == null)
                        continue;

                    if (!rb.isKinematic)
                    {
                        rb.linearVelocity = Vector3.zero;
                        rb.angularVelocity = Vector3.zero;
                    }
                    rb.isKinematic = true;
                    rb.useGravity = false;
                    rb.Sleep();
                }
            }
            IsAutoSlept = true;
        }

        private static Rigidbody FindRigidbodyOnBone(Transform bone)
        {
            if (bone == null)
                return null;
            return bone.GetComponent<Rigidbody>();
        }
    }
}
