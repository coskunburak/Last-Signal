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
        private CharacterJoint[] _ragdollJoints = Array.Empty<CharacterJoint>();
        private Rigidbody[] _initialJointConnectedBodies = Array.Empty<Rigidbody>();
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
        private float _activeMaxBoneSpeedMps = RagdollImpulseCalculator.MaxRagdollBoneSpeedMps;
        private float _activeAutoSleepTimeoutSec = RagdollImpulseCalculator.AutoSleepTimeoutSec;
        private bool _isExplosiveLaunch;
        private DismembermentMask _severedMask;
        private float _prevChestSpeedMps;
        private int _slamCount;

        public bool IsRagdollActive { get; private set; }
        public bool IsAutoSlept { get; private set; }
        public float RagdollElapsedSeconds => _ragdollElapsedSec;
        public int RagdollBoneCount => _ragdollBodies != null ? _ragdollBodies.Length : 0;
        public bool HasRagdollBodies => _ragdollBodies != null && _ragdollBodies.Length > 0;
        public LimbZone LastStruckZone { get; private set; }
        public Vector3 LastAppliedImpulse { get; private set; }
        public Vector3 LastAppliedSpinTorque { get; private set; }
        public Rigidbody LastImpulsedRigidbody { get; private set; }
        public int TotalSlamImpacts { get; private set; }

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
            CoopZombieRagdollBuilder.EnsureRagdollRig(gameObject, out _);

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
            _activeMaxBoneSpeedMps = RagdollImpulseCalculator.MaxRagdollBoneSpeedMps;
            _activeAutoSleepTimeoutSec = RagdollImpulseCalculator.AutoSleepTimeoutSec;
            _isExplosiveLaunch = false;
            _prevChestSpeedMps = 0f;
            _slamCount = 0;
            LastStruckZone = struckZone;
            LastAppliedImpulse = impulseWorldNs;
            LastImpulsedRigidbody = null;

            EnableActiveBonePhysics();

            Rigidbody targetRb = ResolveZoneRigidbody(struckZone, hitWorldPoint);
            if (targetRb != null && !IsZoneSevered(struckZone))
            {
                targetRb.AddForceAtPosition(impulseWorldNs, hitWorldPoint, ForceMode.Impulse);
                LastImpulsedRigidbody = targetRb;
            }

            ClampAllBoneVelocities();
            return true;
        }

        public bool ActivateExplosiveBlastRagdoll(
            LimbZone primaryZone,
            DismembermentMask severMask,
            Vector3 blastCenter,
            Vector3 launchVelocityMps,
            Vector3 angularImpulseDegPerSec)
        {
            EnsureInitialized();
            if (!HasRagdollBodies)
                return false;

            if (_animator != null)
                _animator.enabled = false;
            if (_navAgent != null && _navAgent.enabled)
                _navAgent.enabled = false;

            _severedMask |= severMask;
            IsRagdollActive = true;
            IsAutoSlept = false;
            _ragdollElapsedSec = 0f;
            _activeMaxBoneSpeedMps = ExplosivePhysicsDomain.MaxSafeLaunchSpeedMps;
            _activeAutoSleepTimeoutSec = 5.2f;
            _isExplosiveLaunch = true;
            _prevChestSpeedMps = launchVelocityMps.magnitude;
            _slamCount = 0;
            LastStruckZone = primaryZone;
            LastAppliedImpulse = launchVelocityMps;
            LastAppliedSpinTorque = angularImpulseDegPerSec;
            LastImpulsedRigidbody = _zoneRigidbodies[(int)LimbZone.Torso] ?? _ragdollBodies[0];

            EnableActiveBonePhysics();
            ApplyBlastVelToAllBones(blastCenter, launchVelocityMps, angularImpulseDegPerSec);
            ClampAllBoneVelocities();
            return true;
        }

        public bool ActivateWeaponKillRagdoll(
            LimbZone struckZone,
            DismembermentMask severMask,
            Vector3 hitWorldPoint,
            Vector3 wholeBodyVelocityMps,
            Vector3 struckBoneExtraVelocityMps,
            Vector3 angularSpinDegPerSec,
            float maxBoneSpeedCapMps,
            float autoSleepTimeoutSec)
        {
            EnsureInitialized();
            if (!HasRagdollBodies)
                return false;

            if (_animator != null)
                _animator.enabled = false;
            if (_navAgent != null && _navAgent.enabled)
                _navAgent.enabled = false;

            _severedMask |= severMask;
            IsRagdollActive = true;
            IsAutoSlept = false;
            _ragdollElapsedSec = 0f;
            _activeMaxBoneSpeedMps = Mathf.Clamp(
                float.IsNaN(maxBoneSpeedCapMps) || float.IsInfinity(maxBoneSpeedCapMps) ? 10f : maxBoneSpeedCapMps,
                6.0f,
                ExplosivePhysicsDomain.MaxSafeLaunchSpeedMps);
            _activeAutoSleepTimeoutSec = Mathf.Clamp(
                float.IsNaN(autoSleepTimeoutSec) || float.IsInfinity(autoSleepTimeoutSec) ? 3.5f : autoSleepTimeoutSec,
                2.8f,
                5.5f);
            _isExplosiveLaunch = wholeBodyVelocityMps.y >= 1.4f || wholeBodyVelocityMps.magnitude >= 4.8f;
            _prevChestSpeedMps = wholeBodyVelocityMps.magnitude;
            _slamCount = 0;
            LastStruckZone = struckZone;
            LastAppliedImpulse = wholeBodyVelocityMps;
            LastAppliedSpinTorque = angularSpinDegPerSec;

            EnableActiveBonePhysics();

            Vector3 angularRad = angularSpinDegPerSec * Mathf.Deg2Rad;
            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null || rb.isKinematic)
                    continue;

                float spread = ((i & 1) == 0 ? 1.06f : 0.94f);
                rb.linearVelocity = wholeBodyVelocityMps * spread;
                rb.angularVelocity = angularRad * (0.55f + (i % 3) * 0.20f);
            }

            Rigidbody struckRb = ResolveZoneRigidbody(struckZone, hitWorldPoint);
            if (struckRb != null && !struckRb.isKinematic)
            {
                struckRb.linearVelocity += struckBoneExtraVelocityMps;
                struckRb.angularVelocity += angularRad * 0.65f;
                LastImpulsedRigidbody = struckRb;
            }
            else
            {
                LastImpulsedRigidbody = _zoneRigidbodies[(int)LimbZone.Torso] ?? _ragdollBodies[0];
            }

            Rigidbody torsoRb = _zoneRigidbodies[(int)LimbZone.Torso];
            if (torsoRb != null && !torsoRb.isKinematic && !ReferenceEquals(torsoRb, struckRb))
            {
                torsoRb.linearVelocity += struckBoneExtraVelocityMps * 0.45f;
                torsoRb.angularVelocity += angularRad * 0.40f;
            }

            ClampAllBoneVelocities();
            return true;
        }

        public bool ApplyBlastImpulseToActiveRagdoll(
            Vector3 blastCenter,
            float blastRadiusMeters,
            float maxLaunchSpeedMps)
        {
            if (!IsRagdollActive || !HasRagdollBodies)
                return false;

            Rigidbody centerRb = _zoneRigidbodies[(int)LimbZone.Torso] ?? _ragdollBodies[0];
            Vector3 refPos = centerRb != null ? centerRb.worldCenterOfMass : transform.position;
            Float3 blastVelDomain = ExplosivePhysicsDomain.ComputeCorpseOrLimbBlastVelocity(
                new Float3(refPos.x, refPos.y, refPos.z),
                new Float3(blastCenter.x, blastCenter.y, blastCenter.z),
                blastRadiusMeters,
                maxLaunchSpeedMps,
                ExplosivePhysicsDomain.DefaultFragUpwardLiftMps * 0.85f);

            if (blastVelDomain.MagnitudeSquared <= 0.01f)
                return false;

            IsAutoSlept = false;
            _ragdollElapsedSec = 0f;
            _activeMaxBoneSpeedMps = ExplosivePhysicsDomain.CorpseSecondaryLaunchCapMps;
            _activeAutoSleepTimeoutSec = 4.2f;
            _isExplosiveLaunch = true;
            _slamCount = 0;

            EnableActiveBonePhysics();
            var launchVel = new Vector3(blastVelDomain.X, blastVelDomain.Y, blastVelDomain.Z);
            var spinDeg = new Vector3(launchVel.z * 48f, 220f, -launchVel.x * 48f);
            ApplyBlastVelToAllBones(blastCenter, launchVel, spinDeg);
            ClampAllBoneVelocities();
            return true;
        }

        public void DisableSeveredBonePhysics(DismembermentMask newlySevered)
        {
            if (newlySevered == DismembermentMask.None)
                return;

            _severedMask |= newlySevered;
            if (!HasRagdollBodies)
                return;

            ApplySeveredMaskToBones();
        }

        public void FreezeForSink()
        {
            if (!IsRagdollActive)
                return;
            FreezeRagdollBodies();
        }

        private void EnableActiveBonePhysics()
        {
            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null)
                    continue;

                bool boneSevered = IsBoneSeveredIncludingAncestors(i);
                if (boneSevered)
                {
                    if (_ragdollJoints != null && i < _ragdollJoints.Length && _ragdollJoints[i] != null)
                        _ragdollJoints[i].connectedBody = null;

                    rb.detectCollisions = false;
                    rb.isKinematic = true;
                    rb.useGravity = false;
                    rb.Sleep();
                    continue;
                }

                if (_ragdollJoints != null && i < _ragdollJoints.Length && _ragdollJoints[i] != null)
                    _ragdollJoints[i].connectedBody = _initialJointConnectedBodies[i];

                rb.detectCollisions = true;
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.WakeUp();
            }

            for (int i = 0; i < _ragdollColliders.Length; i++)
            {
                Collider col = _ragdollColliders[i];
                if (col != null)
                    col.enabled = !IsColliderSevered(col);
            }
        }

        private void ApplyBlastVelToAllBones(
            Vector3 blastCenter,
            Vector3 baseLaunchVel,
            Vector3 baseAngularDegPerSec)
        {
            Vector3 baseAngularRad = baseAngularDegPerSec * Mathf.Deg2Rad;
            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null || rb.isKinematic)
                    continue;

                Vector3 boneDelta = rb.worldCenterOfMass - blastCenter;
                Vector3 localRadial = boneDelta.sqrMagnitude > 0.0001f ? boneDelta.normalized : baseLaunchVel.normalized;
                // Subtle per-bone variation creates natural flailing limbs instead of a rigid statue
                float boneSpread = ((i & 1) == 0 ? 1.06f : 0.94f);
                Vector3 limbJitter = new Vector3(
                    localRadial.x * 1.1f * ((i % 3) - 1) * 0.45f,
                    ((i % 2) == 0 ? 0.65f : -0.35f),
                    localRadial.z * 1.1f * (((i + 1) % 3) - 1) * 0.45f);

                rb.linearVelocity = baseLaunchVel * boneSpread + limbJitter;
                rb.angularVelocity = baseAngularRad * (0.7f + (i % 3) * 0.25f);
            }
        }

        private void ApplySeveredMaskToBones()
        {
            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb != null && IsBoneSeveredIncludingAncestors(i))
                {
                    if (_ragdollJoints != null && i < _ragdollJoints.Length && _ragdollJoints[i] != null)
                        _ragdollJoints[i].connectedBody = null;

                    rb.detectCollisions = false;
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

            for (int i = 0; i < _ragdollColliders.Length; i++)
            {
                Collider col = _ragdollColliders[i];
                if (col != null && IsColliderSevered(col))
                    col.enabled = false;
            }
        }

        private bool IsBoneSeveredIncludingAncestors(int bodyIndex)
        {
            if (_ragdollBodies == null || bodyIndex < 0 || bodyIndex >= _ragdollBodies.Length)
                return false;

            Rigidbody rb = _ragdollBodies[bodyIndex];
            if (rb == null)
                return false;

            if (IsTransformInSeveredMask(rb.transform))
                return true;

            if (_initialJointConnectedBodies != null && bodyIndex < _initialJointConnectedBodies.Length)
            {
                Rigidbody parentRb = _initialJointConnectedBodies[bodyIndex];
                if (parentRb != null && IsTransformInSeveredMask(parentRb.transform))
                    return true;
            }

            return false;
        }

        private bool IsColliderSevered(Collider col)
        {
            if (col == null)
                return false;
            if (IsTransformInSeveredMask(col.transform))
                return true;

            Rigidbody attached = col.attachedRigidbody;
            if (attached == null || _ragdollBodies == null)
                return false;

            for (int i = 0; i < _ragdollBodies.Length; i++)
            {
                if (ReferenceEquals(_ragdollBodies[i], attached))
                    return IsBoneSeveredIncludingAncestors(i);
            }
            return false;
        }

        private bool IsTransformInSeveredMask(Transform tr)
        {
            if (tr == null || _severedMask == DismembermentMask.None)
                return false;

            if ((_severedMask & DismembermentMask.HeadObliterated) != 0 && IsBoneOrChild(tr, LimbZone.Head))
                return true;
            if ((_severedMask & DismembermentMask.LeftUpperArm) != 0 &&
                (IsBoneOrChild(tr, LimbZone.LeftUpperArm) || IsBoneOrChild(tr, LimbZone.LeftForearm)))
                return true;
            if ((_severedMask & DismembermentMask.LeftForearm) != 0 && IsBoneOrChild(tr, LimbZone.LeftForearm))
                return true;
            if ((_severedMask & DismembermentMask.RightUpperArm) != 0 &&
                (IsBoneOrChild(tr, LimbZone.RightUpperArm) || IsBoneOrChild(tr, LimbZone.RightForearm)))
                return true;
            if ((_severedMask & DismembermentMask.RightForearm) != 0 && IsBoneOrChild(tr, LimbZone.RightForearm))
                return true;
            if ((_severedMask & DismembermentMask.LeftLeg) != 0 &&
                (IsBoneOrChild(tr, LimbZone.LeftLeg) || string.Equals(tr.name, "B-shin.L", StringComparison.OrdinalIgnoreCase)))
                return true;
            if ((_severedMask & DismembermentMask.RightLeg) != 0 &&
                (IsBoneOrChild(tr, LimbZone.RightLeg) || string.Equals(tr.name, "B-shin.R", StringComparison.OrdinalIgnoreCase)))
                return true;

            return false;
        }

        private bool IsZoneSevered(LimbZone zone)
        {
            switch (zone)
            {
                case LimbZone.Head: return (_severedMask & DismembermentMask.HeadObliterated) != 0;
                case LimbZone.LeftUpperArm: return (_severedMask & DismembermentMask.LeftUpperArm) != 0;
                case LimbZone.LeftForearm: return (_severedMask & (DismembermentMask.LeftUpperArm | DismembermentMask.LeftForearm)) != 0;
                case LimbZone.RightUpperArm: return (_severedMask & DismembermentMask.RightUpperArm) != 0;
                case LimbZone.RightForearm: return (_severedMask & (DismembermentMask.RightUpperArm | DismembermentMask.RightForearm)) != 0;
                case LimbZone.LeftLeg: return (_severedMask & DismembermentMask.LeftLeg) != 0;
                case LimbZone.RightLeg: return (_severedMask & DismembermentMask.RightLeg) != 0;
                default: return false;
            }
        }

        private bool IsBoneOrChild(Transform tr, LimbZone zone)
        {
            Rigidbody zoneRb = _zoneRigidbodies[(int)zone];
            return zoneRb != null && (ReferenceEquals(tr, zoneRb.transform) || tr.IsChildOf(zoneRb.transform));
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
            float maxSpeed = _activeMaxBoneSpeedMps;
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

            // Detect high-speed wall/floor body slams to spawn impact blood + wet thud SFX
            Rigidbody chestRb = _zoneRigidbodies[(int)LimbZone.Torso] ?? _ragdollBodies[0];
            if (chestRb != null && !chestRb.isKinematic && _slamCount < 2 && _ragdollElapsedSec < 2.2f)
            {
                float currentChestSpeed = chestRb.linearVelocity.magnitude;
                if (_prevChestSpeedMps - currentChestSpeed >= 4.4f && _prevChestSpeedMps >= 5.2f)
                {
                    _slamCount++;
                    TotalSlamImpacts++;
                    if (!CoopGoreSettings.ReducedGoreEnabled)
                    {
                        CoopExpandingBloodDecalPool.EnsureInstance().SpawnGroundBloodSplatterCluster(
                            chestRb.worldCenterOfMass, Vector3.down, dropletCount: 2, spreadRadiusM: 0.45f);
                        CoopGoreCrunchAudioController.Instance?.TriggerWetFloorPlop(chestRb.worldCenterOfMass, 0.72f);
                    }
                }
                _prevChestSpeedMps = currentChestSpeed;
            }

            float sleepThreshSq = RagdollImpulseCalculator.AutoSleepVelocityThresholdMps *
                                  RagdollImpulseCalculator.AutoSleepVelocityThresholdMps;

            float minSettleDelay = _isExplosiveLaunch ? 1.25f : RagdollImpulseCalculator.AutoSleepMinDelaySec;
            Rigidbody rootBody = (_ragdollBodies != null && _ragdollBodies.Length > 0) ? _ragdollBodies[0] : null;
            bool stillAirborneElevated = rootBody != null
                && !rootBody.isKinematic
                && (rootBody.worldCenterOfMass.y - transform.position.y) > 0.55f;

            bool timedOut = _ragdollElapsedSec >= _activeAutoSleepTimeoutSec;
            bool settled = _ragdollElapsedSec >= minSettleDelay &&
                           !stillAirborneElevated &&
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

            if (_ragdollBodies != null)
            {
                for (int i = 0; i < _ragdollBodies.Length; i++)
                {
                    if (_ragdollJoints != null && i < _ragdollJoints.Length && _ragdollJoints[i] != null)
                        _ragdollJoints[i].connectedBody = _initialJointConnectedBodies[i];

                    if (_ragdollBodies[i] != null)
                        _ragdollBodies[i].detectCollisions = true;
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
            _activeMaxBoneSpeedMps = RagdollImpulseCalculator.MaxRagdollBoneSpeedMps;
            _activeAutoSleepTimeoutSec = RagdollImpulseCalculator.AutoSleepTimeoutSec;
            _isExplosiveLaunch = false;
            _severedMask = DismembermentMask.None;
            _prevChestSpeedMps = 0f;
            _slamCount = 0;
            LastAppliedImpulse = Vector3.zero;
            LastAppliedSpinTorque = Vector3.zero;
            LastImpulsedRigidbody = null;
        }

        private void ApplyCachedArrays(Rigidbody[] bodies, Collider[] colliders)
        {
            _ragdollBodies = bodies;
            _ragdollColliders = colliders;

            int count = _ragdollBodies.Length;
            _ragdollJoints = new CharacterJoint[count];
            _initialJointConnectedBodies = new Rigidbody[count];
            _ragdollTransforms = new Transform[count];
            _initialLocalPositions = new Vector3[count];
            _initialLocalRotations = new Quaternion[count];

            for (int i = 0; i < count; i++)
            {
                Rigidbody rb = _ragdollBodies[i];
                if (rb == null)
                    continue;

                CharacterJoint joint = rb.GetComponent<CharacterJoint>();
                _ragdollJoints[i] = joint;
                _initialJointConnectedBodies[i] = joint != null ? joint.connectedBody : null;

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
            float maxSpeed = _activeMaxBoneSpeedMps;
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
