using System;
using Hairibar.Ragdoll;
using Hairibar.Ragdoll.Animation;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopZombieActiveRagdollBridge : MonoBehaviour
    {
        public const float DefaultLimitSpring = 1000f;
        public const float DefaultLimitSpringDamping = 80f;
        public const float MinSafeLimitSpring = 100f;
        private const int ZoneCount = 5;

        [SerializeField] private RagdollDefinitionBindings _ragdollBindings;
        [SerializeField] private RagdollSettings _ragdollSettings;
        [SerializeField] private RagdollAnimator _ragdollAnimator;

        private readonly Rigidbody[] _zoneRigidbodies = new Rigidbody[ZoneCount];
        private readonly ConfigurableJoint[] _zoneJoints = new ConfigurableJoint[ZoneCount];
        private readonly RagdollBone[] _zoneHairibarBones = new RagdollBone[ZoneCount];

        private RagdollBone[] _hairibarBones = Array.Empty<RagdollBone>();
        private Rigidbody[] _allRigidbodies = Array.Empty<Rigidbody>();
        private ConfigurableJoint[] _allJoints = Array.Empty<ConfigurableJoint>();
        private Quaternion[] _restLocalRotations = Array.Empty<Quaternion>();

        private CoopActiveRagdollBudgetManager _budgetManager;
        private bool _rigInitialized;
        private bool _hasReceivedHit;
        private float _lastHitTime = -10f;
        private float _initialBlendAlpha;
        private float _recoveryDuration = 0.25f;
        private int _activePartialZoneIndex = -1;

        public bool IsPartialRagdollActive { get; private set; }
        public bool IsLethalRagdollActive { get; private set; }
        public bool IsRagdollSleeping { get; private set; }
        public float CurrentBlendAlpha { get; private set; }
        public float RemainingRecoverySeconds { get; private set; }
        public float LastAppliedImpulse { get; private set; }
        public RagdollHitZone LastHitZone { get; private set; }
        public bool HasSoftJointLimitsEnforced { get; private set; }
        public float MinConfiguredLimitSpring { get; private set; }
        public bool HasHairibarRagdollRig => _ragdollBindings != null && _ragdollBindings.IsInitialized;

        private void Awake()
        {
            InitializeRig();
        }

        private void OnDisable()
        {
            CoopActiveRagdollBudgetManager manager = _budgetManager != null ? _budgetManager : CoopActiveRagdollBudgetManager.Instance;
            if (manager != null)
                manager.ReleaseBridge(this);
        }

        private void OnDestroy()
        {
            CoopActiveRagdollBudgetManager manager = _budgetManager != null ? _budgetManager : CoopActiveRagdollBudgetManager.Instance;
            if (manager != null)
                manager.ReleaseBridge(this);
        }

        private void Update()
        {
            TickReaction(Time.deltaTime);
        }

        public void InitializeRig()
        {
            if (_ragdollBindings == null)
                _ragdollBindings = GetComponentInChildren<RagdollDefinitionBindings>(true);
            if (_ragdollSettings == null)
                _ragdollSettings = GetComponentInChildren<RagdollSettings>(true);
            if (_ragdollAnimator == null)
                _ragdollAnimator = GetComponentInChildren<RagdollAnimator>(true);

            CacheBonesAndZones();
            EnsureSoftJointLimits();
            AssignRagdollLayer();
            _rigInitialized = true;
        }

        public void ConfigureZoneBone(RagdollHitZone zone, Rigidbody rb, ConfigurableJoint joint = null)
        {
            if (rb == null)
                return;

            int zoneIndex = (int)zone;
            if (zoneIndex < 0 || zoneIndex >= ZoneCount)
                return;

            if (joint == null)
                joint = rb.GetComponent<ConfigurableJoint>();

            _zoneRigidbodies[zoneIndex] = rb;
            _zoneJoints[zoneIndex] = joint;

            EnsureRigidbodyTracked(rb);
            if (joint != null)
                EnsureJointTracked(joint);

            EnsureSoftJointLimits();
            AssignRagdollLayer();
            _rigInitialized = true;
        }

        public float GetTimeSinceLastHit(float nowSeconds)
        {
            if (!_hasReceivedHit)
                return 100f;

            float delta = nowSeconds - _lastHitTime;
            return delta < 0f ? 0f : delta;
        }

        public bool TryApplyHitReaction(
            HitZoneKind hitZone,
            Vector3 hitDirection,
            string weaponId,
            bool isMelee,
            bool isLethal,
            float distanceToPlayerMeters)
        {
            RagdollHitZone zone = ActiveRagdollReactionDomain.MapHitZone(hitZone);
            RagdollCaliberClass caliber = ActiveRagdollReactionDomain.InferCaliberClass(weaponId, isMelee);
            return TryApplyHitReaction(zone, caliber, hitDirection, isLethal, distanceToPlayerMeters);
        }

        public bool TryApplyHitReaction(
            RagdollHitZone zone,
            RagdollCaliberClass caliber,
            Vector3 hitDirection,
            bool isLethal,
            float distanceToPlayerMeters,
            float? nowOverride = null)
        {
            if (!_rigInitialized)
                InitializeRig();

            if (_budgetManager == null)
                _budgetManager = CoopActiveRagdollBudgetManager.EnsureInstance();

            float nowSeconds = nowOverride ?? Time.time;
            if (!_budgetManager.TryEvaluateAndAcquireSlot(
                    this,
                    zone,
                    caliber,
                    isLethal,
                    distanceToPlayerMeters,
                    nowSeconds,
                    out RagdollImpulseCommand command))
            {
                return false;
            }

            _hasReceivedHit = true;
            _lastHitTime = nowSeconds;
            LastHitZone = zone;
            LastAppliedImpulse = Mathf.Min(command.ImpulseNewtonSeconds, ActiveRagdollReactionDomain.MaxImpulseClamp);
            IsRagdollSleeping = false;

            Vector3 dir = hitDirection.sqrMagnitude > 0.0001f ? hitDirection.normalized : transform.forward;
            Vector3 clampedImpulse = dir * LastAppliedImpulse;

            if (command.FullRagdollLethal)
            {
                ActivateFullLethalRagdoll(zone, clampedImpulse);
            }
            else
            {
                ActivatePartialRagdoll(zone, command, clampedImpulse);
            }

            return true;
        }

        public void TickReaction(float deltaTime)
        {
            if (!IsPartialRagdollActive || IsLethalRagdollActive)
                return;

            float clampedDt = Mathf.Max(0f, deltaTime);
            RemainingRecoverySeconds = Mathf.Max(0f, RemainingRecoverySeconds - clampedDt);
            float progress = _recoveryDuration > 0.0001f ? 1f - (RemainingRecoverySeconds / _recoveryDuration) : 1f;
            CurrentBlendAlpha = Mathf.Lerp(_initialBlendAlpha, 0f, progress);

            if (_ragdollAnimator != null)
                _ragdollAnimator.MasterAlpha = Mathf.Clamp01(1f - CurrentBlendAlpha);

            if (_activePartialZoneIndex >= 0 && _activePartialZoneIndex < ZoneCount)
            {
                Rigidbody zoneRb = _zoneRigidbodies[_activePartialZoneIndex];
                if (zoneRb != null && !zoneRb.isKinematic)
                {
                    Quaternion restRot = FindRestLocalRotation(zoneRb);
                    zoneRb.transform.localRotation = Quaternion.Slerp(zoneRb.transform.localRotation, restRot, Mathf.Clamp01(progress));
                }
            }

            if (RemainingRecoverySeconds <= 0f)
            {
                CompletePartialRecovery();
            }
        }

        public void EnterRagdollSleep()
        {
            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                Rigidbody rb = _allRigidbodies[i];
                if (rb == null)
                    continue;

                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }

                rb.Sleep();
                rb.isKinematic = true;
            }

            IsRagdollSleeping = true;
            IsLethalRagdollActive = false;
            IsPartialRagdollActive = false;
            CurrentBlendAlpha = 0f;
            RemainingRecoverySeconds = 0f;
        }

        public void ForceRetireFromBudget()
        {
            if (IsLethalRagdollActive)
            {
                EnterRagdollSleep();
                return;
            }

            if (IsPartialRagdollActive)
            {
                RestorePartialBonesToKinematic();
                if (_ragdollAnimator != null)
                    _ragdollAnimator.MasterAlpha = 1f;

                IsPartialRagdollActive = false;
                CurrentBlendAlpha = 0f;
                RemainingRecoverySeconds = 0f;
                _activePartialZoneIndex = -1;
            }
        }

        public void ResetForPool()
        {
            CoopActiveRagdollBudgetManager manager = _budgetManager != null ? _budgetManager : CoopActiveRagdollBudgetManager.Instance;
            if (manager != null)
                manager.ReleaseBridge(this);

            RestoreAllBonesToKinematicRest();

            if (_ragdollAnimator != null)
            {
                _ragdollAnimator.enabled = true;
                _ragdollAnimator.MasterAlpha = 1f;
            }

            IsPartialRagdollActive = false;
            IsLethalRagdollActive = false;
            IsRagdollSleeping = false;
            CurrentBlendAlpha = 0f;
            RemainingRecoverySeconds = 0f;
            LastAppliedImpulse = 0f;
            _activePartialZoneIndex = -1;
            _hasReceivedHit = false;
            _lastHitTime = -10f;
        }

        private void ActivateFullLethalRagdoll(RagdollHitZone zone, Vector3 clampedImpulse)
        {
            IsPartialRagdollActive = false;
            IsLethalRagdollActive = true;
            CurrentBlendAlpha = 1f;
            RemainingRecoverySeconds = 0f;
            _activePartialZoneIndex = -1;

            if (_ragdollAnimator != null)
            {
                _ragdollAnimator.MasterAlpha = 0f;
                _ragdollAnimator.enabled = false;
            }

            for (int i = 0; i < _hairibarBones.Length; i++)
            {
                RagdollBone bone = _hairibarBones[i];
                if (bone != null)
                    bone.PowerSetting = PowerSetting.Unpowered;
            }

            for (int i = 0; i < _allJoints.Length; i++)
            {
                ConfigurableJoint joint = _allJoints[i];
                if (joint != null)
                {
                    joint.slerpDrive = new JointDrive
                    {
                        positionSpring = 0f,
                        positionDamper = 0f,
                        maximumForce = 0f
                    };
                }
            }

            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                Rigidbody rb = _allRigidbodies[i];
                if (rb == null)
                    continue;

                rb.isKinematic = false;
                rb.useGravity = true;
                rb.WakeUp();
            }

            Rigidbody targetRb = ResolveZoneOrFallbackRigidbody(zone);
            if (targetRb != null)
                targetRb.AddForce(clampedImpulse, ForceMode.Impulse);
        }

        private void ActivatePartialRagdoll(RagdollHitZone zone, in RagdollImpulseCommand command, Vector3 clampedImpulse)
        {
            IsPartialRagdollActive = true;
            IsLethalRagdollActive = false;
            _initialBlendAlpha = command.BlendAlpha;
            CurrentBlendAlpha = command.BlendAlpha;
            _recoveryDuration = Mathf.Max(0.01f, command.RecoverySeconds);
            RemainingRecoverySeconds = _recoveryDuration;
            _activePartialZoneIndex = (int)zone;

            if (_ragdollAnimator != null)
                _ragdollAnimator.MasterAlpha = Mathf.Clamp01(1f - command.BlendAlpha);

            int zoneIdx = (int)zone;
            RagdollBone zoneBone = zoneIdx >= 0 && zoneIdx < ZoneCount ? _zoneHairibarBones[zoneIdx] : null;
            if (zoneBone != null)
                zoneBone.PowerSetting = PowerSetting.Powered;

            ConfigurableJoint zoneJoint = zoneIdx >= 0 && zoneIdx < ZoneCount ? _zoneJoints[zoneIdx] : null;
            if (zoneJoint != null)
            {
                zoneJoint.slerpDrive = new JointDrive
                {
                    positionSpring = 180f,
                    positionDamper = 18f,
                    maximumForce = 200f
                };
            }

            Rigidbody targetRb = ResolveZoneOrFallbackRigidbody(zone);
            if (targetRb != null)
            {
                targetRb.isKinematic = false;
                targetRb.useGravity = false;
                targetRb.WakeUp();
                targetRb.AddForce(clampedImpulse, ForceMode.Impulse);
            }
        }

        private void CompletePartialRecovery()
        {
            RestorePartialBonesToKinematic();
            if (_ragdollAnimator != null)
                _ragdollAnimator.MasterAlpha = 1f;

            IsPartialRagdollActive = false;
            CurrentBlendAlpha = 0f;
            RemainingRecoverySeconds = 0f;
            _activePartialZoneIndex = -1;

            if (_budgetManager != null)
                _budgetManager.ReleaseBridge(this);
        }

        private void RestorePartialBonesToKinematic()
        {
            if (_activePartialZoneIndex >= 0 && _activePartialZoneIndex < ZoneCount)
            {
                RagdollBone zoneBone = _zoneHairibarBones[_activePartialZoneIndex];
                if (zoneBone != null)
                    zoneBone.PowerSetting = PowerSetting.Kinematic;

                Rigidbody zoneRb = _zoneRigidbodies[_activePartialZoneIndex];
                if (zoneRb != null)
                {
                    if (!zoneRb.isKinematic)
                    {
                        zoneRb.linearVelocity = Vector3.zero;
                        zoneRb.angularVelocity = Vector3.zero;
                    }
                    zoneRb.isKinematic = true;
                    zoneRb.transform.localRotation = FindRestLocalRotation(zoneRb);
                }
            }
        }

        private void RestoreAllBonesToKinematicRest()
        {
            for (int i = 0; i < _hairibarBones.Length; i++)
            {
                if (_hairibarBones[i] != null)
                    _hairibarBones[i].PowerSetting = PowerSetting.Kinematic;
            }

            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                Rigidbody rb = _allRigidbodies[i];
                if (rb == null)
                    continue;

                if (!rb.isKinematic)
                {
                    rb.linearVelocity = Vector3.zero;
                    rb.angularVelocity = Vector3.zero;
                }
                rb.isKinematic = true;
                if (i < _restLocalRotations.Length)
                    rb.transform.localRotation = _restLocalRotations[i];
            }
        }

        private void CacheBonesAndZones()
        {
            if (_ragdollBindings != null && _ragdollBindings.IsInitialized)
            {
                int boneCount = 0;
                foreach (RagdollBone _ in _ragdollBindings.Bones)
                    boneCount++;

                _hairibarBones = new RagdollBone[boneCount];
                _allRigidbodies = new Rigidbody[boneCount];
                _allJoints = new ConfigurableJoint[boneCount];
                _restLocalRotations = new Quaternion[boneCount];

                int idx = 0;
                foreach (RagdollBone bone in _ragdollBindings.Bones)
                {
                    _hairibarBones[idx] = bone;
                    _allRigidbodies[idx] = bone.Rigidbody;
                    _allJoints[idx] = bone.Joint;
                    _restLocalRotations[idx] = bone.Transform != null ? bone.Transform.localRotation : Quaternion.identity;
                    TryAssignZoneByName(bone.Name.ToString(), bone.Rigidbody, bone.Joint, bone);
                    idx++;
                }

                return;
            }

            _hairibarBones = Array.Empty<RagdollBone>();
            Rigidbody[] childRbs = GetComponentsInChildren<Rigidbody>(true);
            _allRigidbodies = childRbs ?? Array.Empty<Rigidbody>();
            _restLocalRotations = new Quaternion[_allRigidbodies.Length];
            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                Rigidbody rb = _allRigidbodies[i];
                if (rb == null)
                    continue;

                _restLocalRotations[i] = rb.transform.localRotation;
                ConfigurableJoint joint = rb.GetComponent<ConfigurableJoint>();
                TryAssignZoneByName(rb.gameObject.name, rb, joint, null);
            }

            ConfigurableJoint[] childJoints = GetComponentsInChildren<ConfigurableJoint>(true);
            _allJoints = childJoints ?? Array.Empty<ConfigurableJoint>();
        }

        private void EnsureSoftJointLimits()
        {
            if (_ragdollSettings != null)
            {
                if (_ragdollSettings.limitSpring < MinSafeLimitSpring)
                    _ragdollSettings.limitSpring = DefaultLimitSpring;
                if (_ragdollSettings.limitSpringDamping < 25f)
                    _ragdollSettings.limitSpringDamping = DefaultLimitSpringDamping;

                _ragdollSettings.enableJointProjection = true;
                _ragdollSettings.ApplySettings();
            }

            float minSpring = float.MaxValue;
            int enforcedCount = 0;

            for (int i = 0; i < _allJoints.Length; i++)
            {
                ConfigurableJoint joint = _allJoints[i];
                if (joint == null)
                    continue;

                SoftJointLimitSpring xSpring = joint.angularXLimitSpring;
                if (xSpring.spring < MinSafeLimitSpring)
                    xSpring.spring = DefaultLimitSpring;
                if (xSpring.damper < 25f)
                    xSpring.damper = DefaultLimitSpringDamping;
                joint.angularXLimitSpring = xSpring;

                SoftJointLimitSpring yzSpring = joint.angularYZLimitSpring;
                if (yzSpring.spring < MinSafeLimitSpring)
                    yzSpring.spring = DefaultLimitSpring;
                if (yzSpring.damper < 25f)
                    yzSpring.damper = DefaultLimitSpringDamping;
                joint.angularYZLimitSpring = yzSpring;

                joint.projectionMode = JointProjectionMode.PositionAndRotation;

                float jointMin = Mathf.Min(xSpring.spring, yzSpring.spring);
                if (jointMin < minSpring)
                    minSpring = jointMin;
                enforcedCount++;
            }

            if (enforcedCount > 0)
            {
                HasSoftJointLimitsEnforced = true;
                MinConfiguredLimitSpring = minSpring;
            }
            else if (_ragdollSettings != null && _ragdollSettings.limitSpring > 0f)
            {
                HasSoftJointLimitsEnforced = true;
                MinConfiguredLimitSpring = _ragdollSettings.limitSpring;
            }
            else
            {
                HasSoftJointLimitsEnforced = false;
                MinConfiguredLimitSpring = 0f;
            }
        }

        private void AssignRagdollLayer()
        {
            int ragdollLayer = LayerMask.NameToLayer("ZombieRagdoll");
            if (ragdollLayer < 0)
                return;

            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                Rigidbody rb = _allRigidbodies[i];
                if (rb == null || rb.gameObject == gameObject)
                    continue;

                if (rb.GetComponent<CoopZombieHitbox>() == null)
                    rb.gameObject.layer = ragdollLayer;
            }
        }

        private Rigidbody ResolveZoneOrFallbackRigidbody(RagdollHitZone zone)
        {
            int idx = (int)zone;
            if (idx >= 0 && idx < ZoneCount && _zoneRigidbodies[idx] != null)
                return _zoneRigidbodies[idx];

            for (int i = 0; i < ZoneCount; i++)
            {
                if (_zoneRigidbodies[i] != null)
                    return _zoneRigidbodies[i];
            }

            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                if (_allRigidbodies[i] != null)
                    return _allRigidbodies[i];
            }

            return null;
        }

        private Quaternion FindRestLocalRotation(Rigidbody rb)
        {
            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                if (_allRigidbodies[i] == rb && i < _restLocalRotations.Length)
                    return _restLocalRotations[i];
            }

            return Quaternion.identity;
        }

        private void TryAssignZoneByName(string boneName, Rigidbody rb, ConfigurableJoint joint, RagdollBone hairibarBone)
        {
            if (string.IsNullOrEmpty(boneName) || rb == null)
                return;

            if (ContainsIgnoreCase(boneName, "head") || ContainsIgnoreCase(boneName, "neck"))
            {
                AssignZoneSlotIfEmpty(RagdollHitZone.Head, rb, joint, hairibarBone);
            }
            else if (ContainsIgnoreCase(boneName, "leftarm") || ContainsIgnoreCase(boneName, "l_arm") ||
                     ContainsIgnoreCase(boneName, "left_arm") || ContainsIgnoreCase(boneName, "leftshoulder") ||
                     ContainsIgnoreCase(boneName, "l_upperarm"))
            {
                AssignZoneSlotIfEmpty(RagdollHitZone.LeftArm, rb, joint, hairibarBone);
            }
            else if (ContainsIgnoreCase(boneName, "rightarm") || ContainsIgnoreCase(boneName, "r_arm") ||
                     ContainsIgnoreCase(boneName, "right_arm") || ContainsIgnoreCase(boneName, "rightshoulder") ||
                     ContainsIgnoreCase(boneName, "r_upperarm"))
            {
                AssignZoneSlotIfEmpty(RagdollHitZone.RightArm, rb, joint, hairibarBone);
            }
            else if (ContainsIgnoreCase(boneName, "leg") || ContainsIgnoreCase(boneName, "thigh") ||
                     ContainsIgnoreCase(boneName, "calf") || ContainsIgnoreCase(boneName, "shin"))
            {
                AssignZoneSlotIfEmpty(RagdollHitZone.Legs, rb, joint, hairibarBone);
            }
            else if (ContainsIgnoreCase(boneName, "chest") || ContainsIgnoreCase(boneName, "spine") ||
                     ContainsIgnoreCase(boneName, "torso") || ContainsIgnoreCase(boneName, "pelvis") ||
                     ContainsIgnoreCase(boneName, "hips"))
            {
                AssignZoneSlotIfEmpty(RagdollHitZone.Chest, rb, joint, hairibarBone);
            }
        }

        private void AssignZoneSlotIfEmpty(RagdollHitZone zone, Rigidbody rb, ConfigurableJoint joint, RagdollBone hairibarBone)
        {
            int idx = (int)zone;
            if (_zoneRigidbodies[idx] == null)
            {
                _zoneRigidbodies[idx] = rb;
                _zoneJoints[idx] = joint;
                _zoneHairibarBones[idx] = hairibarBone;
            }
        }

        private void EnsureRigidbodyTracked(Rigidbody rb)
        {
            for (int i = 0; i < _allRigidbodies.Length; i++)
            {
                if (_allRigidbodies[i] == rb)
                    return;
            }

            int oldLen = _allRigidbodies.Length;
            Array.Resize(ref _allRigidbodies, oldLen + 1);
            Array.Resize(ref _restLocalRotations, oldLen + 1);
            _allRigidbodies[oldLen] = rb;
            _restLocalRotations[oldLen] = rb.transform.localRotation;
        }

        private void EnsureJointTracked(ConfigurableJoint joint)
        {
            for (int i = 0; i < _allJoints.Length; i++)
            {
                if (_allJoints[i] == joint)
                    return;
            }

            int oldLen = _allJoints.Length;
            Array.Resize(ref _allJoints, oldLen + 1);
            _allJoints[oldLen] = joint;
        }

        private static bool ContainsIgnoreCase(string source, string value)
        {
            return source.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
