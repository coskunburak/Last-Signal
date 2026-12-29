using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Production com.unity.animation.rigging Driver (S-CHAR-07):
    /// - Drives Synty Humanoid 3D body via RigBuilder + TacticalRig_SCHAR07:
    ///   MultiAimConstraint (Spine 0.25, Chest 0.40, Head 0.35) tracking AimTarget,
    ///   WeaponAimPivot positioned via TacticalRigKinematicsDomain, RightHand_IK -> Grip_R,
    ///   and LeftHand_IK -> ActiveTpWeapon.Grip_L (+ LeftElbowHint preventing elbow flips).
    /// - Calls RigBuilder.Build() ONLY on initialization or weapon swap (0 B/frame steady-state GC).
    /// </summary>
    [DefaultExecutionOrder(62)]
    [DisallowMultipleComponent]
    public sealed class CoopTacticalAnimationRigDriver : MonoBehaviour
    {
        private const int DefaultWorldLayer = 0;
        private const int PoolSlotCount = CoopWeaponIndexMap.WeaponCount + 1;
        private const int CrowbarSlotIndex = CoopWeaponIndexMap.WeaponCount;
        private const string TacticalRigName = "TacticalRig_SCHAR07";
        private const string LegacyRigName = "AimAndHandIKRig";

        private static readonly List<Collider> _colliderScratch = new List<Collider>(8);
        private static readonly List<Light> _lightScratch = new List<Light>(4);
        private static readonly List<AudioSource> _audioScratch = new List<AudioSource>(4);
        private static readonly List<Renderer> _rendererScratch = new List<Renderer>(8);
        private static readonly List<Transform> _transformScratch = new List<Transform>(32);

        [Header("Animation Rigging Hierarchy")]
        [SerializeField] private Animator _animator;
        [SerializeField] private RigBuilder _rigBuilder;
        [SerializeField] private Rig _tacticalRig;
        [SerializeField] private MultiAimConstraint _spineAimConstraint;
        [SerializeField] private MultiAimConstraint _chestAimConstraint;
        [SerializeField] private MultiAimConstraint _headAimConstraint;
        [SerializeField] private Transform _aimTarget;
        [SerializeField] private Transform _weaponAimPivot;
        [SerializeField] private TwoBoneIKConstraint _rightHandIk;
        [SerializeField] private Transform _rightHandIkTarget;
        [SerializeField] private Transform _rightElbowHint;
        [SerializeField] private TwoBoneIKConstraint _leftHandIk;
        [SerializeField] private Transform _leftHandIkTarget;
        [SerializeField] private Transform _leftElbowHint;

        private Transform _spineBone;
        private Transform _chestBone;
        private Transform _headBone;
        private Transform _rightUpperArmBone;
        private Transform _rightLowerArmBone;
        private Transform _rightHandBone;
        private Transform _rightIndexProximalBone;
        private Transform _rightMiddleProximalBone;
        private Transform _rightThumbProximalBone;
        private Transform _leftUpperArmBone;
        private Transform _leftLowerArmBone;
        private Transform _leftHandBone;
        private Transform _leftIndexProximalBone;
        private Transform _leftMiddleProximalBone;
        private Transform _leftThumbProximalBone;

        private static readonly string[] RightIndexBoneNames = { "IndexFinger_01.001", "IndexFinger_01 1", "IndexProximal_R" };
        private static readonly string[] RightMiddleBoneNames = { "Finger_01.001", "Finger_01 1", "MiddleProximal_R" };
        private static readonly string[] RightThumbBoneNames = { "Thumb_01.001", "Thumb_01 1", "ThumbProximal_R" };
        private static readonly string[] LeftIndexBoneNames = { "IndexFinger_01", "IndexProximal_L" };
        private static readonly string[] LeftMiddleBoneNames = { "Finger_01", "MiddleProximal_L" };
        private static readonly string[] LeftThumbBoneNames = { "Thumb_01", "ThumbProximal_L" };

        private Quaternion _rightHandToGripRotationOffset = Quaternion.identity;
        private Quaternion _leftHandToGripRotationOffset = Quaternion.identity;
        private Quaternion _chestToRootRotationOffset = Quaternion.identity;
        private Vector3 _chestRestLocalPos = new Vector3(0f, 1.15f, 0f);
        private bool _hasChestCalibration;

        [Header("S-CHAR-09 Grip Calibration")]
        [SerializeField] private CoopWeaponGripCatalog _gripCatalog;

        private Transform _weaponPoolRoot;
        private readonly GameObject[] _pooledWeaponInstances = new GameObject[PoolSlotCount];
        private readonly CoopWeaponSocketProfile[] _pooledWeaponProfiles = new CoopWeaponSocketProfile[PoolSlotCount];
        private readonly Renderer[][] _pooledWeaponRenderers = new Renderer[PoolSlotCount][];
        private Material _runtimeFallbackWeaponMat;

        private int _activeSlotIndex = -1;
        private WeaponId _activeWeaponId;
        private GameObject _activeWeaponInstance;
        private CoopWeaponSocketProfile _activeWeaponProfile;
        private Renderer[] _activeWeaponRenderers = Array.Empty<Renderer>();
        private WeaponGripProfileData _activeGripProfile = WeaponGripCalibrationDomain.M9Profile;

        private ThirdPersonPostureSnapshot _currentSnapshot;
        private TacticalRigKinematicsState _kinematicsState;
        private TacticalRigKinematicsResult _lastResult;
        private bool _isMeleeShoving;
        private bool _suppressIkForFullClip;
        private bool _isIkSuppressed;
        private float _ikSuppressionWeight01;
        private bool _isProneOrDowned;
        private bool _isDeadPosture;
        private bool _followChestLocomotion;
        private bool _isSprintCarryActive;
        private float _chestFollowBlend01;
        private float _sprintCarryBlend01;
        private bool _postureDirty;
        private bool _initialized;
        private int _lastTickFrame = -1;
        private bool _hasWorldAimTargetOverride;
        private Vector3 _worldAimTargetOverride;

        public Animator Animator => _animator;
        public RigBuilder RigBuilder => _rigBuilder;
        public Rig TacticalRig => _tacticalRig;
        public MultiAimConstraint SpineAimConstraint => _spineAimConstraint;
        public MultiAimConstraint ChestAimConstraint => _chestAimConstraint;
        public MultiAimConstraint HeadAimConstraint => _headAimConstraint;
        public Transform AimTarget => _aimTarget;
        public Transform WeaponAimPivot => _weaponAimPivot;
        public TwoBoneIKConstraint RightHandIk => _rightHandIk;
        public TwoBoneIKConstraint LeftHandIk => _leftHandIk;
        public Transform RightHandIkTarget => _rightHandIkTarget;
        public Transform LeftHandIkTarget => _leftHandIkTarget;
        public Transform RightElbowHint => _rightElbowHint;
        public Transform LeftElbowHint => _leftElbowHint;
        public Transform RightLowerArmBone => _rightLowerArmBone;
        public Transform LeftLowerArmBone => _leftLowerArmBone;
        public Transform RightHandBone => _rightHandBone;
        public Transform LeftHandBone => _leftHandBone;
        public WeaponId ActiveWeaponId => _activeWeaponId;
        public GameObject ActiveWeaponInstance => _activeWeaponInstance;
        public CoopWeaponSocketProfile ActiveWeaponProfile => _activeWeaponProfile;
        public Transform ActiveWeaponMuzzle => _activeWeaponProfile != null ? _activeWeaponProfile.Muzzle : null;
        public Transform ActiveWeaponFlashlightSocket => _activeWeaponProfile != null
            ? (_activeWeaponProfile.FlashlightSocket != null ? _activeWeaponProfile.FlashlightSocket : _activeWeaponProfile.Muzzle)
            : null;
        public Renderer[] ActiveWeaponRenderers => _activeWeaponRenderers;
        public TacticalRigKinematicsResult CurrentKinematics => _lastResult;
        public WeaponGripProfileData ActiveGripProfile => _activeGripProfile;
        public float CurrentLeftHandIkWeight => _leftHandIk != null ? _leftHandIk.weight : _lastResult.LeftHandIkWeight;
        public int RigBuildCount { get; private set; }
        public bool IsRigInitialized => _initialized;
        public int LastTickFrame => _lastTickFrame;
        public bool IsPostureDirty => _postureDirty;
        public float CurrentChestFollowBlend01 => _chestFollowBlend01;
        public float CurrentSprintCarryBlend01 => _sprintCarryBlend01;
        public Vector3 CurrentSprintChestPosDeltaLocal { get; private set; }
        public Vector3 CurrentSprintChestEulerDeltaLocal { get; private set; }

        public void SetWorldAimTargetOverride(bool enabled, Vector3 worldPoint)
        {
            _hasWorldAimTargetOverride = enabled;
            _worldAimTargetOverride = worldPoint;
        }

        public void SetGripCatalog(CoopWeaponGripCatalog catalog)
        {
            if (catalog != null)
                _gripCatalog = catalog;
        }

        private void Awake()
        {
            if (!_initialized)
                InitializeRig(_animator);
        }

        private void Update()
        {
            if (!_initialized)
                return;

            // RigBuilder evaluates after Update() and before LateUpdate(), so all IK targets,
            // AimTarget, WeaponAimPivot, and hints must be updated here in Update().
            if (_lastTickFrame != Time.frameCount || _postureDirty)
                TickRigImmediate(Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (!_initialized)
                return;

            // Keep 3P world weapon and FlashlightSocket anchored to the actual animated RightHand bone
            // whenever IK is suppressed (Prone, Downed, Slide, Roll, Reload, Melee, Throw, Social, Death).
            if (_isIkSuppressed || _ikSuppressionWeight01 > 0.5f)
                SyncWeaponPivotToRightHandImmediate();
        }

        private void OnDisable()
        {
            ResetRigState();
        }

        private void OnDestroy()
        {
            ResetRigState();

            for (int i = 0; i < _pooledWeaponInstances.Length; i++)
            {
                if (_pooledWeaponInstances[i] != null)
                {
                    DestroyEditOrPlay(_pooledWeaponInstances[i]);
                    _pooledWeaponInstances[i] = null;
                    _pooledWeaponProfiles[i] = null;
                    _pooledWeaponRenderers[i] = null;
                }
            }

            if (_weaponPoolRoot != null)
            {
                DestroyEditOrPlay(_weaponPoolRoot.gameObject);
                _weaponPoolRoot = null;
            }

            if (_runtimeFallbackWeaponMat != null)
            {
                DestroyEditOrPlay(_runtimeFallbackWeaponMat);
                _runtimeFallbackWeaponMat = null;
            }
        }

        /// <summary>
        /// Provisions or binds RigBuilder, TacticalRig_SCHAR07, MultiAimConstraints, WeaponAimPivot, and TwoBoneIKConstraints.
        /// Calls RigBuilder.Build() exactly once on initialization.
        /// </summary>
        public bool InitializeRig(Animator animatorOverride = null)
        {
            if (_initialized && _rigBuilder != null && _tacticalRig != null)
                return true;

            if (animatorOverride != null)
                _animator = animatorOverride;
            else if (_animator == null)
            {
                if (!TryGetComponent(out _animator))
                    _animator = GetComponentInChildren<Animator>(true);
            }

            if (_animator == null)
                return false;

            GameObject rigHost = _animator.gameObject;
            if (_rigBuilder == null && !rigHost.TryGetComponent(out _rigBuilder))
                _rigBuilder = rigHost.AddComponent<RigBuilder>();
            _rigBuilder.enabled = true;

            // Silence any legacy S-CHAR-03 AimAndHandIKRig so only TacticalRig_SCHAR07 drives the skeleton.
            Transform legacyRigTr = _animator.transform.Find(LegacyRigName);
            if (legacyRigTr != null && legacyRigTr.TryGetComponent<Rig>(out var legacyRig))
                legacyRig.weight = 0f;

            CacheHumanoidBones();
            EnsureTacticalRigHierarchy();
            EnsureWeaponPoolRoot();

            _kinematicsState.Reset(WeaponGripStyle.Pistol);
            _initialized = true;
            RebuildRigOnce();
            return true;
        }

        /// <summary>
        /// Equips a 3D world weapon onto WeaponAimPivot, dynamically binds RightHand_IK -> Grip_R
        /// and LeftHand_IK -> Grip_L, and rebuilds RigBuilder ONLY when swapping/spawning.
        /// </summary>
        public GameObject EquipWorldWeapon(WeaponId weaponId, CoopPolygonThemeCatalog catalog)
        {
            if (!_initialized)
                InitializeRig(_animator);

            EnsureWeaponPoolRoot();

            CoopWeaponGripCatalog resolvedGripCatalog = _gripCatalog != null
                ? _gripCatalog
                : (catalog != null ? catalog.GetWeaponGripCatalog() : null);
            _activeGripProfile = resolvedGripCatalog != null
                ? resolvedGripCatalog.ResolveProfile(weaponId.Value)
                : WeaponGripCalibrationDomain.GetDefaultProfile(weaponId.Value);

            int slotIndex = ResolvePoolSlot(weaponId);
            if (_activeSlotIndex == slotIndex && _activeWeaponInstance != null)
            {
                _activeWeaponProfile?.ApplyGripCalibration(weaponId.Value, resolvedGripCatalog, isThirdPerson: true);
                MountWeaponToPivot(_activeWeaponInstance, _activeWeaponProfile);
                TickRigImmediate(0f);
                return _activeWeaponInstance;
            }

            StowActiveWeaponToPool();

            GameObject weaponGo = _pooledWeaponInstances[slotIndex];
            if (weaponGo == null)
            {
                weaponGo = InstantiateOrCreateWorldWeapon(weaponId, catalog);
                _pooledWeaponInstances[slotIndex] = weaponGo;
                _pooledWeaponProfiles[slotIndex] = CoopWeaponSocketProfile.EnsureOnWeapon(
                    weaponGo,
                    weaponId.Value,
                    recalibrateGripL: true,
                    gripCatalog: resolvedGripCatalog,
                    isThirdPerson: true);

                _rendererScratch.Clear();
                weaponGo.GetComponentsInChildren(true, _rendererScratch);
                _pooledWeaponRenderers[slotIndex] = _rendererScratch.ToArray();
                _rendererScratch.Clear();
            }
            else
            {
                _pooledWeaponProfiles[slotIndex]?.ApplyGripCalibration(
                    weaponId.Value,
                    resolvedGripCatalog,
                    isThirdPerson: true);
            }

            CoopWeaponSocketProfile profile = _pooledWeaponProfiles[slotIndex];
            MountWeaponToPivot(weaponGo, profile);

            _activeSlotIndex = slotIndex;
            _activeWeaponId = weaponId;
            _activeWeaponInstance = weaponGo;
            _activeWeaponProfile = profile;
            _activeWeaponRenderers = _pooledWeaponRenderers[slotIndex] ?? Array.Empty<Renderer>();

            if (!_activeWeaponInstance.activeSelf)
                _activeWeaponInstance.SetActive(true);

            bool isMelee = !_activeGripProfile.UsesLeftHandSupport;
            RebindHandIkTargets(profile, isMelee);
            _kinematicsState.Reset(profile != null ? profile.GripStyle : TacticalRigKinematicsDomain.ResolveWeaponGripStyle(weaponId.Value));
            _kinematicsState.CurrentPivotLocalOffset = _activeGripProfile.ThirdPersonHighReadyPivotOffset;
            _kinematicsState.LeftHandIkWeight = isMelee ? 0f : 1f;

            TickRigImmediate(0f);
            RebuildRigOnce();
            return _activeWeaponInstance;
        }

        /// <summary>
        /// Updates the target posture snapshot consumed before RigBuilder evaluates in Update() (0 B/frame GC).
        /// </summary>
        public void ApplyPosture(
            in ThirdPersonPostureSnapshot snapshot,
            bool isMeleeShoving = false,
            bool suppressIkForFullClip = false,
            bool isDead = false,
            bool followChestLocomotion = false,
            bool isSprintCarry = false)
        {
            _currentSnapshot = snapshot;
            _isMeleeShoving = isMeleeShoving;
            _suppressIkForFullClip = suppressIkForFullClip;
            _isDeadPosture = isDead;
            _followChestLocomotion = followChestLocomotion;
            _isSprintCarryActive = isSprintCarry;
            _postureDirty = true;
        }

        /// <summary>
        /// Evaluates TacticalRigKinematicsDomain and updates AimTarget, WeaponAimPivot, hand IK targets,
        /// elbow hints, and constraint weights with 0 B/frame GC. Never calls RigBuilder.Build().
        /// </summary>
        public void TickRigImmediate(float dt)
        {
            if (!_initialized)
                return;

            _lastTickFrame = Time.frameCount;
            _postureDirty = false;

            if (_tacticalRig != null)
                _tacticalRig.weight = 1f;

            bool isDowned = (_currentSnapshot.Flags & ThirdPersonStanceFlags.Downed) != 0;
            bool isProne = (_currentSnapshot.Flags & ThirdPersonStanceFlags.Prone) != 0;
            bool isSliding = (_currentSnapshot.Flags & ThirdPersonStanceFlags.Sliding) != 0;
            bool isReloading = (_currentSnapshot.Flags & ThirdPersonStanceFlags.Reloading) != 0;
            bool isSprinting = (_currentSnapshot.Flags & ThirdPersonStanceFlags.Sprinting) != 0;
            bool isAds = (_currentSnapshot.Flags & ThirdPersonStanceFlags.AimingAds) != 0;
            bool suppressAllIk = isDowned || isProne || isSliding || _suppressIkForFullClip || _isDeadPosture;
            bool sprintCarry = !suppressAllIk && (_isSprintCarryActive || (isSprinting && !isAds && !isReloading));
            bool chestFollow = !suppressAllIk && (_followChestLocomotion || sprintCarry);
            _isProneOrDowned = isProne || isDowned;
            _isIkSuppressed = suppressAllIk;

            float clampedFollowDt = (float.IsNaN(dt) || float.IsInfinity(dt) || dt <= 0f) ? 0f : Mathf.Min(dt, 0.1f);
            float targetFollow = chestFollow ? 1f : 0f;
            float targetSprint = sprintCarry ? 1f : 0f;
            float targetIkSuppression = suppressAllIk ? 1f : 0f;
            if (clampedFollowDt <= 0f)
            {
                _chestFollowBlend01 = targetFollow;
                _sprintCarryBlend01 = targetSprint;
                _ikSuppressionWeight01 = targetIkSuppression;
            }
            else
            {
                _chestFollowBlend01 = Mathf.MoveTowards(_chestFollowBlend01, targetFollow, clampedFollowDt * 12f);
                _sprintCarryBlend01 = Mathf.MoveTowards(_sprintCarryBlend01, targetSprint, clampedFollowDt * 10f);
                _ikSuppressionWeight01 = Mathf.MoveTowards(_ikSuppressionWeight01, targetIkSuppression, clampedFollowDt * 14f);
            }

            Vector3 planarFwd = transform.forward;
            planarFwd.y = 0f;
            if (planarFwd.sqrMagnitude < 0.0001f)
                planarFwd = Vector3.forward;
            else
                planarFwd.Normalize();

            Vector3 up = Vector3.up;
            Vector3 right = Vector3.Cross(up, planarFwd).normalized;
            Vector3 rootPos = transform.position;

            // CoopPlayerController._pitchDeg uses Unity Euler X (negative = looking UP);
            // TacticalRigKinematicsDomain uses elevation pitch (positive = looking UP +Y).
            float elevationPitchDeg = -_currentSnapshot.TotalAimPitchDeg;
            WeaponGripStyle gripStyle = _activeWeaponProfile != null
                ? _activeWeaponProfile.GripStyle
                : TacticalRigKinematicsDomain.ResolveWeaponGripStyle(_activeWeaponId.Value);

            float adsWeight = (isAds && !isDowned && _activeGripProfile.SupportsAds) ? 1f : 0f;
            TacticalRigKinematicsResult baseResult = TacticalRigKinematicsDomain.Step(
                ref _kinematicsState,
                new Float3(rootPos.x, rootPos.y, rootPos.z),
                new Float3(planarFwd.x, 0f, planarFwd.z),
                elevationPitchDeg,
                gripStyle,
                adsWeight,
                _currentSnapshot.CrouchWeight,
                isReloading,
                _isMeleeShoving,
                isDowned,
                dt);

            Float3 calibratedPivot = WeaponGripCalibrationDomain.StepThirdPersonPivotOffset(
                _kinematicsState.CurrentPivotLocalOffset,
                in _activeGripProfile,
                adsWeight,
                _currentSnapshot.CrouchWeight,
                dt);
            _kinematicsState.CurrentPivotLocalOffset = calibratedPivot;

            float leftWeight = _activeGripProfile.UsesLeftHandSupport ? baseResult.LeftHandIkWeight : 0f;
            _kinematicsState.LeftHandIkWeight = leftWeight;
            _lastResult = new TacticalRigKinematicsResult(
                baseResult.AimTargetWorldPos,
                calibratedPivot,
                baseResult.ClampedPitchDeg,
                leftWeight,
                gripStyle);

            Vector3 pivotWorldPos = rootPos
                + right * _lastResult.WeaponPivotLocalOffset.X
                + up * _lastResult.WeaponPivotLocalOffset.Y
                + planarFwd * _lastResult.WeaponPivotLocalOffset.Z;

            Float3 aimTargetDomainPos = TacticalRigKinematicsDomain.ComputeAimTargetWorldPosition(
                new Float3(pivotWorldPos.x, pivotWorldPos.y, pivotWorldPos.z),
                new Float3(planarFwd.x, 0f, planarFwd.z),
                _lastResult.ClampedPitchDeg,
                TacticalRigKinematicsDomain.AimLookaheadMeters);

            Vector3 aimTargetPos = new Vector3(
                aimTargetDomainPos.X,
                aimTargetDomainPos.Y,
                aimTargetDomainPos.Z);

            if (_hasWorldAimTargetOverride)
            {
                Vector3 toOverride = _worldAimTargetOverride - pivotWorldPos;
                float distAlongFwd = Vector3.Dot(toOverride, planarFwd);
                if (distAlongFwd >= 2.25f && toOverride.sqrMagnitude >= 5.06f)
                {
                    Vector3 horiz = new Vector3(toOverride.x, 0f, toOverride.z);
                    if (horiz.sqrMagnitude > 0.0001f)
                    {
                        float yawDeg = Vector3.SignedAngle(planarFwd, horiz.normalized, up);
                        float clampedYawDeg = Mathf.Clamp(yawDeg, -18f, 18f);
                        Vector3 clampedHoriz = Quaternion.AngleAxis(clampedYawDeg, up) * planarFwd;
                        aimTargetPos = pivotWorldPos + clampedHoriz * horiz.magnitude + up * toOverride.y;
                    }
                }
            }

            if (_aimTarget != null)
                _aimTarget.position = aimTargetPos;

            Quaternion levelRootRot = Quaternion.LookRotation(planarFwd, up);
            Quaternion chestAlignedWorldRot = (_hasChestCalibration && _chestBone != null)
                ? (_chestBone.rotation * _chestToRootRotationOffset)
                : levelRootRot;

            if (_sprintCarryBlend01 > 0.001f && _hasChestCalibration && _chestBone != null)
            {
                Vector3 chestWorldDelta = _chestBone.position - transform.TransformPoint(_chestRestLocalPos);
                Vector3 localPosDelta = transform.InverseTransformDirection(chestWorldDelta);
                Float3 clampedPos = TacticalSprintCarryDomain.ClampChestMotionPosDelta(
                    new Float3(localPosDelta.x, localPosDelta.y, localPosDelta.z));

                Quaternion localChestRotDelta = Quaternion.Inverse(transform.rotation) * chestAlignedWorldRot;
                Vector3 rawEuler = localChestRotDelta.eulerAngles;
                rawEuler.x = NormalizeSignedAngleDegrees(rawEuler.x);
                rawEuler.y = NormalizeSignedAngleDegrees(rawEuler.y);
                rawEuler.z = NormalizeSignedAngleDegrees(rawEuler.z);
                Float3 clampedEuler = TacticalSprintCarryDomain.ClampChestMotionEulerDelta(
                    new Float3(rawEuler.x, rawEuler.y, rawEuler.z));

                CurrentSprintChestPosDeltaLocal = new Vector3(clampedPos.X, clampedPos.Y, clampedPos.Z) * _sprintCarryBlend01;
                CurrentSprintChestEulerDeltaLocal = new Vector3(clampedEuler.X, clampedEuler.Y, clampedEuler.Z) * _sprintCarryBlend01;
            }
            else
            {
                CurrentSprintChestPosDeltaLocal = Vector3.zero;
                CurrentSprintChestEulerDeltaLocal = Vector3.zero;
            }

            if (_weaponAimPivot != null)
            {
                if (suppressAllIk && _rightHandBone != null && _activeWeaponInstance != null)
                {
                    SyncWeaponPivotToRightHandImmediate();
                }
                else
                {
                    Vector3 aimDir = aimTargetPos - pivotWorldPos;
                    if (aimDir.sqrMagnitude < 0.0001f)
                        aimDir = planarFwd;
                    else
                        aimDir.Normalize();

                    Vector3 readyPos = pivotWorldPos;
                    Quaternion readyRot = Quaternion.LookRotation(aimDir, up);

                    if (_chestFollowBlend01 > 0.001f)
                    {
                        TacticalSprintCarryPose sprintPose = TacticalSprintCarryDomain.ResolveForGripClass(_activeGripProfile.GripClass);
                        Vector3 localCalibrated = new Vector3(
                            _lastResult.WeaponPivotLocalOffset.X,
                            _lastResult.WeaponPivotLocalOffset.Y,
                            _lastResult.WeaponPivotLocalOffset.Z);
                        Vector3 localFromChest = (localCalibrated - _chestRestLocalPos)
                            + new Vector3(
                                sprintPose.ThirdPersonChestLocalPosOffset.X,
                                sprintPose.ThirdPersonChestLocalPosOffset.Y,
                                sprintPose.ThirdPersonChestLocalPosOffset.Z) * _sprintCarryBlend01;

                        Vector3 chestAnchorWorld = (_hasChestCalibration && _chestBone != null)
                            ? _chestBone.position
                            : (rootPos + up * _chestRestLocalPos.y);
                        Vector3 chestPivotPos = chestAnchorWorld + (chestAlignedWorldRot * localFromChest);
                        if (chestPivotPos.y < rootPos.y + 0.96f)
                            chestPivotPos.y = rootPos.y + 0.96f;

                        Quaternion sprintCarryLocalRot = Quaternion.Euler(
                            sprintPose.CarryRotationEuler.X,
                            sprintPose.CarryRotationEuler.Y,
                            sprintPose.CarryRotationEuler.Z);
                        Quaternion chestPivotRot = chestAlignedWorldRot
                            * Quaternion.Slerp(Quaternion.identity, sprintCarryLocalRot, _sprintCarryBlend01);

                        readyPos = Vector3.Lerp(readyPos, chestPivotPos, _chestFollowBlend01);
                        readyRot = Quaternion.Slerp(readyRot, chestPivotRot, _chestFollowBlend01);
                    }

                    _weaponAimPivot.SetPositionAndRotation(readyPos, readyRot);
                }
            }

            float crouchDeltaY = TacticalRigKinematicsDomain.CrouchPivotOffsetDelta.Y * Mathf.Clamp01(_currentSnapshot.CrouchWeight);
            Quaternion hintBasis = _chestFollowBlend01 > 0.001f
                ? Quaternion.Slerp(levelRootRot, chestAlignedWorldRot, _chestFollowBlend01)
                : levelRootRot;
            Vector3 hintRight = hintBasis * Vector3.right;
            Vector3 hintUp = hintBasis * Vector3.up;
            Vector3 hintFwd = hintBasis * Vector3.forward;

            if (_rightElbowHint != null)
            {
                Float3 rHint = _activeGripProfile.ThirdPersonRightElbowHintLocal;
                _rightElbowHint.position = rootPos + (hintRight * rHint.X) + (hintUp * (rHint.Y + crouchDeltaY)) + (hintFwd * rHint.Z);
            }

            if (_leftElbowHint != null)
            {
                Float3 lHint = _activeGripProfile.ThirdPersonLeftElbowHintLocal;
                _leftElbowHint.position = rootPos + (hintRight * lHint.X) + (hintUp * (lHint.Y + crouchDeltaY)) + (hintFwd * lHint.Z);
            }

            bool hasWeapon = _activeWeaponInstance != null;
            if (_rightHandIkTarget != null)
            {
                if (hasWeapon && _activeWeaponProfile != null && _activeWeaponProfile.Grip_R != null)
                {
                    _rightHandIkTarget.SetPositionAndRotation(
                        _activeWeaponProfile.Grip_R.position,
                        _activeWeaponProfile.Grip_R.rotation * _rightHandToGripRotationOffset);
                }
                else if (_weaponAimPivot != null)
                {
                    _rightHandIkTarget.SetPositionAndRotation(
                        _weaponAimPivot.position,
                        _weaponAimPivot.rotation * _rightHandToGripRotationOffset);
                }
            }

            bool hasLeftGrip = hasWeapon && _activeGripProfile.UsesLeftHandSupport && _activeWeaponProfile != null && _activeWeaponProfile.Grip_L != null;
            if (_leftHandIkTarget != null && hasLeftGrip)
            {
                _leftHandIkTarget.SetPositionAndRotation(
                    _activeWeaponProfile.Grip_L.position,
                    _activeWeaponProfile.Grip_L.rotation * _leftHandToGripRotationOffset);
            }

            float ikBlend = Mathf.Clamp01(1f - _ikSuppressionWeight01);
            float aimWeightScale = ikBlend * Mathf.Clamp01(1f - _chestFollowBlend01);
            if (_spineAimConstraint != null)
                _spineAimConstraint.weight = TacticalRigKinematicsDomain.SpineAimWeight * aimWeightScale;
            if (_chestAimConstraint != null)
                _chestAimConstraint.weight = TacticalRigKinematicsDomain.ChestAimWeight * aimWeightScale;
            if (_headAimConstraint != null)
                _headAimConstraint.weight = TacticalRigKinematicsDomain.HeadAimWeight * aimWeightScale;

            if (_rightHandIk != null)
                _rightHandIk.weight = hasWeapon ? ikBlend : 0f;

            if (_leftHandIk != null)
                _leftHandIk.weight = hasLeftGrip ? (_lastResult.LeftHandIkWeight * ikBlend) : 0f;
        }

        /// <summary>
        /// Anchors WeaponAimPivot (3D world weapon + FlashlightSocket + TpVolumetricCone) directly
        /// onto the animated RightHand bone when standing IK is suppressed (Prone, Downed, Slide, Roll, Death).
        /// Zero steady-state GC allocations.
        /// </summary>
        public void SyncWeaponPivotToRightHandImmediate()
        {
            if (_weaponAimPivot == null || _rightHandBone == null || _activeWeaponInstance == null)
                return;

            Vector3 handPos = _rightHandBone.position;
            if (_isProneOrDowned && !_isDeadPosture)
            {
                float minProneY = transform.position.y + 0.14f;
                if (handPos.y < minProneY)
                    handPos.y = minProneY;

                Vector3 planarFwd = transform.forward;
                planarFwd.y = 0f;
                if (planarFwd.sqrMagnitude < 0.0001f)
                    planarFwd = Vector3.forward;
                else
                    planarFwd.Normalize();

                float pitchDeg = Mathf.Clamp(_lastResult.ClampedPitchDeg, -12f, PronePostureDomain.ProneMaxPitchDegrees);
                Vector3 aimHorizDir = planarFwd;
                if (_hasWorldAimTargetOverride)
                {
                    Vector3 toOverride = _worldAimTargetOverride - handPos;
                    if (toOverride.sqrMagnitude > 0.25f)
                    {
                        Vector3 dirNorm = toOverride.normalized;
                        pitchDeg = Mathf.Clamp(
                            Mathf.Asin(Mathf.Clamp(dirNorm.y, -0.98f, 0.98f)) * Mathf.Rad2Deg,
                            -12f,
                            PronePostureDomain.ProneMaxPitchDegrees);
                        Vector3 horiz = new Vector3(toOverride.x, 0f, toOverride.z);
                        if (horiz.sqrMagnitude > 0.04f)
                        {
                            horiz.Normalize();
                            if (Vector3.Dot(horiz, planarFwd) > 0.20f)
                                aimHorizDir = horiz;
                        }
                    }
                }

                float pitchRad = pitchDeg * Mathf.Deg2Rad;
                Vector3 aimDir = aimHorizDir * Mathf.Cos(pitchRad) + Vector3.up * Mathf.Sin(pitchRad);
                _weaponAimPivot.SetPositionAndRotation(handPos, Quaternion.LookRotation(aimDir.normalized, Vector3.up));
            }
            else
            {
                _weaponAimPivot.SetPositionAndRotation(
                    handPos,
                    _rightHandBone.rotation * Quaternion.Inverse(_rightHandToGripRotationOffset));
            }
        }

        /// <summary>
        /// Cleanly zeroes constraint weights and stows active 3D weapon back into the pool on disable/despawn.
        /// </summary>
        public void ResetRigState()
        {
            _currentSnapshot = default;
            _isMeleeShoving = false;
            _suppressIkForFullClip = false;
            _isIkSuppressed = false;
            _ikSuppressionWeight01 = 0f;
            _isProneOrDowned = false;
            _isDeadPosture = false;
            _followChestLocomotion = false;
            _isSprintCarryActive = false;
            _chestFollowBlend01 = 0f;
            _sprintCarryBlend01 = 0f;
            _postureDirty = false;
            _hasWorldAimTargetOverride = false;
            _worldAimTargetOverride = default;
            CurrentSprintChestPosDeltaLocal = Vector3.zero;
            CurrentSprintChestEulerDeltaLocal = Vector3.zero;
            _kinematicsState.Reset(WeaponGripStyle.Pistol);
            _lastResult = default;
            _lastTickFrame = -1;

            if (_spineAimConstraint != null) _spineAimConstraint.weight = 0f;
            if (_chestAimConstraint != null) _chestAimConstraint.weight = 0f;
            if (_headAimConstraint != null) _headAimConstraint.weight = 0f;
            if (_rightHandIk != null) _rightHandIk.weight = 0f;
            if (_leftHandIk != null) _leftHandIk.weight = 0f;

            StowActiveWeaponToPool();
        }

        private void CacheHumanoidBones()
        {
            if (_animator != null && _animator.isHuman)
            {
                _spineBone = _animator.GetBoneTransform(HumanBodyBones.Spine);
                _chestBone = _animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (_chestBone == null)
                    _chestBone = _animator.GetBoneTransform(HumanBodyBones.Chest);
                _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);

                _rightUpperArmBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _rightLowerArmBone = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _rightHandBone = _animator.GetBoneTransform(HumanBodyBones.RightHand);
                _rightIndexProximalBone = _animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
                _rightMiddleProximalBone = _animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                _rightThumbProximalBone = _animator.GetBoneTransform(HumanBodyBones.RightThumbProximal);

                _leftUpperArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _leftLowerArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                _leftHandBone = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
                _leftIndexProximalBone = _animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
                _leftMiddleProximalBone = _animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                _leftThumbProximalBone = _animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal);

                if (_rightIndexProximalBone == null && _rightHandBone != null)
                    _rightIndexProximalBone = FindDescendantByAnyName(_rightHandBone, RightIndexBoneNames);
                if (_rightMiddleProximalBone == null && _rightHandBone != null)
                    _rightMiddleProximalBone = FindDescendantByAnyName(_rightHandBone, RightMiddleBoneNames);
                if (_rightThumbProximalBone == null && _rightHandBone != null)
                    _rightThumbProximalBone = FindDescendantByAnyName(_rightHandBone, RightThumbBoneNames);
                if (_leftIndexProximalBone == null && _leftHandBone != null)
                    _leftIndexProximalBone = FindDescendantByAnyName(_leftHandBone, LeftIndexBoneNames);
                if (_leftMiddleProximalBone == null && _leftHandBone != null)
                    _leftMiddleProximalBone = FindDescendantByAnyName(_leftHandBone, LeftMiddleBoneNames);
                if (_leftThumbProximalBone == null && _leftHandBone != null)
                    _leftThumbProximalBone = FindDescendantByAnyName(_leftHandBone, LeftThumbBoneNames);
            }
            else
            {
                _spineBone = null;
                _chestBone = null;
                _headBone = null;
                _rightUpperArmBone = null;
                _rightLowerArmBone = null;
                _rightHandBone = null;
                _rightIndexProximalBone = null;
                _rightMiddleProximalBone = null;
                _rightThumbProximalBone = null;
                _leftUpperArmBone = null;
                _leftLowerArmBone = null;
                _leftHandBone = null;
                _leftIndexProximalBone = null;
                _leftMiddleProximalBone = null;
                _leftThumbProximalBone = null;
            }

            Vector3 fallbackThumbUp = transform.forward;
            _hasChestCalibration = _chestBone != null;
            if (_hasChestCalibration)
            {
                _chestToRootRotationOffset = Quaternion.Inverse(_chestBone.rotation) * transform.rotation;
                _chestRestLocalPos = transform.InverseTransformPoint(_chestBone.position);
            }
            else
            {
                _chestToRootRotationOffset = Quaternion.identity;
                _chestRestLocalPos = new Vector3(0f, 1.15f, 0f);
            }

            _rightHandToGripRotationOffset = CoopFirstPersonAnimationRigDriver.ComputeSyntyHandToGripRotationOffset(
                _rightHandBone,
                _rightLowerArmBone,
                _rightIndexProximalBone,
                _rightMiddleProximalBone,
                _rightThumbProximalBone,
                fallbackThumbUp);
            _leftHandToGripRotationOffset = CoopFirstPersonAnimationRigDriver.ComputeSyntyHandToGripRotationOffset(
                _leftHandBone,
                _leftLowerArmBone,
                _leftIndexProximalBone,
                _leftMiddleProximalBone,
                _leftThumbProximalBone,
                fallbackThumbUp);
        }

        private static float NormalizeSignedAngleDegrees(float angleDegrees)
        {
            angleDegrees %= 360f;
            if (angleDegrees > 180f)
                angleDegrees -= 360f;
            else if (angleDegrees < -180f)
                angleDegrees += 360f;
            return angleDegrees;
        }

        private static Transform FindDescendantByAnyName(Transform root, string[] names)
        {
            if (root == null || names == null)
                return null;

            for (int n = 0; n < names.Length; n++)
            {
                Transform match = FindDescendantExact(root, names[n]);
                if (match != null)
                    return match;
            }

            return null;
        }

        private static Transform FindDescendantExact(Transform root, string exactName)
        {
            if (root.name == exactName)
                return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform childMatch = FindDescendantExact(root.GetChild(i), exactName);
                if (childMatch != null)
                    return childMatch;
            }

            return null;
        }

        private void EnsureTacticalRigHierarchy()
        {
            if (_tacticalRig == null)
            {
                Transform existingRigTr = _animator.transform.Find(TacticalRigName);
                GameObject rigGo = existingRigTr != null ? existingRigTr.gameObject : new GameObject(TacticalRigName);
                if (existingRigTr == null)
                    rigGo.transform.SetParent(_animator.transform, false);
                if (!rigGo.TryGetComponent(out _tacticalRig))
                    _tacticalRig = rigGo.AddComponent<Rig>();
            }
            _tacticalRig.weight = 1f;

            List<RigLayer> layers = _rigBuilder.layers;
            if (layers == null)
            {
                layers = new List<RigLayer>(1);
                _rigBuilder.layers = layers;
            }
            layers.Clear();
            layers.Add(new RigLayer(_tacticalRig, true));

            Transform rigTr = _tacticalRig.transform;

            if (_aimTarget == null)
                _aimTarget = FindOrCreateRigChild(rigTr, "AimTarget", new Vector3(0f, 1.30f, TacticalRigKinematicsDomain.AimLookaheadMeters));

            var aimSources = new WeightedTransformArray(1);
            aimSources[0] = new WeightedTransform(_aimTarget, 1f);

            _spineAimConstraint = EnsureAimConstraint(rigTr, "SpineAim_IK", _spineAimConstraint, _spineBone, TacticalRigKinematicsDomain.SpineAimWeight, aimSources, transform.forward, transform.up);
            _chestAimConstraint = EnsureAimConstraint(rigTr, "ChestAim_IK", _chestAimConstraint, _chestBone, TacticalRigKinematicsDomain.ChestAimWeight, aimSources, transform.forward, transform.up);
            _headAimConstraint = EnsureAimConstraint(rigTr, "HeadAim_IK", _headAimConstraint, _headBone, TacticalRigKinematicsDomain.HeadAimWeight, aimSources, transform.forward, transform.up);

            if (_weaponAimPivot == null)
                _weaponAimPivot = FindOrCreateRigChild(rigTr, "WeaponAimPivot", new Vector3(0.11f, 1.32f, 0.44f));

            if (_rightHandIkTarget == null)
                _rightHandIkTarget = FindOrCreateRigChild(rigTr, "RightHandIkTarget", new Vector3(0.11f, 1.32f, 0.44f));
            if (_rightElbowHint == null)
                _rightElbowHint = FindOrCreateRigChild(rigTr, "RightElbowHint", new Vector3(0.32f, 1.08f, 0.14f));
            _rightHandIk = EnsureTwoBoneIk(
                rigTr,
                "RightHand_IK",
                _rightHandIk,
                _rightUpperArmBone,
                _rightLowerArmBone,
                _rightHandBone,
                _rightHandIkTarget,
                _rightElbowHint,
                initialWeight: 0f);

            if (_leftHandIkTarget == null)
                _leftHandIkTarget = FindOrCreateRigChild(rigTr, "LeftHandIkTarget", new Vector3(0.088f, 1.294f, 0.452f));
            if (_leftElbowHint == null)
                _leftElbowHint = FindOrCreateRigChild(rigTr, "LeftElbowHint", new Vector3(-0.30f, 1.08f, 0.20f));
            _leftHandIk = EnsureTwoBoneIk(
                rigTr,
                "LeftHand_IK",
                _leftHandIk,
                _leftUpperArmBone,
                _leftLowerArmBone,
                _leftHandBone,
                _leftHandIkTarget,
                _leftElbowHint,
                initialWeight: 0f);
        }

        private static Transform FindOrCreateRigChild(Transform parent, string name, Vector3 localPos)
        {
            Transform existing = parent.Find(name);
            if (existing != null)
                return existing;

            var go = new GameObject(name);
            go.layer = DefaultWorldLayer;
            Transform tr = go.transform;
            tr.SetParent(parent, false);
            tr.localPosition = localPos;
            tr.localRotation = Quaternion.identity;
            tr.localScale = Vector3.one;
            return tr;
        }

        private static MultiAimConstraint EnsureAimConstraint(
            Transform rigTr,
            string childName,
            MultiAimConstraint existing,
            Transform constrainedBone,
            float weight,
            WeightedTransformArray sources,
            Vector3 desiredWorldForward,
            Vector3 desiredWorldUp)
        {
            MultiAimConstraint constraint = existing;
            if (constraint == null)
            {
                Transform child = rigTr.Find(childName);
                GameObject go = child != null ? child.gameObject : new GameObject(childName);
                if (child == null)
                    go.transform.SetParent(rigTr, false);
                if (!go.TryGetComponent(out constraint))
                    constraint = go.AddComponent<MultiAimConstraint>();
            }

            if (constrainedBone == null)
            {
                constraint.weight = 0f;
                return constraint;
            }

            constraint.weight = weight;
            constraint.data = new MultiAimConstraintData
            {
                constrainedObject = constrainedBone,
                sourceObjects = sources,
                aimAxis = ResolveClosestConstraintAxis(constrainedBone, desiredWorldForward),
                upAxis = ResolveClosestConstraintAxis(constrainedBone, desiredWorldUp),
                worldUpType = MultiAimConstraintData.WorldUpType.SceneUp,
                limits = new Vector2(TacticalRigKinematicsDomain.MinAimPitchDeg, TacticalRigKinematicsDomain.MaxAimPitchDeg),
                maintainOffset = true,
                constrainedXAxis = true,
                constrainedYAxis = true,
                constrainedZAxis = true
            };
            return constraint;
        }

        private static TwoBoneIKConstraint EnsureTwoBoneIk(
            Transform rigTr,
            string childName,
            TwoBoneIKConstraint existing,
            Transform root,
            Transform mid,
            Transform tip,
            Transform target,
            Transform hint,
            float initialWeight)
        {
            TwoBoneIKConstraint ik = existing;
            if (ik == null)
            {
                Transform child = rigTr.Find(childName);
                GameObject go = child != null ? child.gameObject : new GameObject(childName);
                if (child == null)
                    go.transform.SetParent(rigTr, false);
                if (!go.TryGetComponent(out ik))
                    ik = go.AddComponent<TwoBoneIKConstraint>();
            }

            ik.weight = initialWeight;
            ik.data = new TwoBoneIKConstraintData
            {
                root = root,
                mid = mid,
                tip = tip,
                target = target,
                hint = hint,
                targetPositionWeight = 1f,
                targetRotationWeight = 1f,
                hintWeight = 0.85f,
                maintainTargetPositionOffset = false,
                maintainTargetRotationOffset = false
            };
            return ik;
        }

        private static MultiAimConstraintData.Axis ResolveClosestConstraintAxis(Transform bone, Vector3 desiredWorldDir)
        {
            Vector3 target = desiredWorldDir.normalized;
            MultiAimConstraintData.Axis bestAxis = MultiAimConstraintData.Axis.Z;
            float bestDot = -2f;

            EvaluateAxis(bone.right, MultiAimConstraintData.Axis.X);
            EvaluateAxis(-bone.right, MultiAimConstraintData.Axis.X_NEG);
            EvaluateAxis(bone.up, MultiAimConstraintData.Axis.Y);
            EvaluateAxis(-bone.up, MultiAimConstraintData.Axis.Y_NEG);
            EvaluateAxis(bone.forward, MultiAimConstraintData.Axis.Z);
            EvaluateAxis(-bone.forward, MultiAimConstraintData.Axis.Z_NEG);

            return bestAxis;

            void EvaluateAxis(Vector3 axisWorld, MultiAimConstraintData.Axis axisEnum)
            {
                float dot = Vector3.Dot(axisWorld.normalized, target);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    bestAxis = axisEnum;
                }
            }
        }

        private void RebindHandIkTargets(CoopWeaponSocketProfile profile, bool isMelee)
        {
            if (_rightHandIk != null)
            {
                TwoBoneIKConstraintData rData = _rightHandIk.data;
                rData.target = _rightHandIkTarget;
                rData.hint = _rightElbowHint;
                rData.targetPositionWeight = 1f;
                rData.targetRotationWeight = 1f;
                rData.hintWeight = 1f;
                _rightHandIk.data = rData;
            }

            if (_leftHandIk != null)
            {
                TwoBoneIKConstraintData lData = _leftHandIk.data;
                lData.target = _leftHandIkTarget;
                lData.hint = _leftElbowHint;
                lData.targetPositionWeight = 1f;
                lData.targetRotationWeight = 1f;
                lData.hintWeight = 0.85f;
                _leftHandIk.data = lData;
                if (isMelee || profile == null || profile.Grip_L == null)
                    _leftHandIk.weight = 0f;
            }

            if (_rightElbowHint != null)
                _rightElbowHint.localPosition = new Vector3(
                    _activeGripProfile.ThirdPersonRightElbowHintLocal.X,
                    _activeGripProfile.ThirdPersonRightElbowHintLocal.Y,
                    _activeGripProfile.ThirdPersonRightElbowHintLocal.Z);
            if (_leftElbowHint != null)
                _leftElbowHint.localPosition = new Vector3(
                    _activeGripProfile.ThirdPersonLeftElbowHintLocal.X,
                    _activeGripProfile.ThirdPersonLeftElbowHintLocal.Y,
                    _activeGripProfile.ThirdPersonLeftElbowHintLocal.Z);
        }

        private void RebuildRigOnce()
        {
            if (_rigBuilder == null || !_rigBuilder.enabled || _animator == null)
                return;

            if (_animator.gameObject.activeInHierarchy)
            {
                _rigBuilder.Build();
                RigBuildCount++;
            }
        }

        private void EnsureWeaponPoolRoot()
        {
            if (_weaponPoolRoot != null)
                return;

            var poolGo = new GameObject("TacticalRigWorldWeaponPool");
            poolGo.layer = DefaultWorldLayer;
            poolGo.transform.SetParent(transform, false);
            poolGo.SetActive(false);
            _weaponPoolRoot = poolGo.transform;
        }

        private void StowActiveWeaponToPool()
        {
            if (_activeWeaponInstance != null)
            {
                _activeWeaponInstance.SetActive(false);
                if (_weaponPoolRoot != null && _activeWeaponInstance.transform.parent != _weaponPoolRoot)
                    _activeWeaponInstance.transform.SetParent(_weaponPoolRoot, false);
            }

            _activeSlotIndex = -1;
            _activeWeaponId = default;
            _activeWeaponInstance = null;
            _activeWeaponProfile = null;
            _activeWeaponRenderers = Array.Empty<Renderer>();
        }

        private void MountWeaponToPivot(GameObject weaponGo, CoopWeaponSocketProfile profile)
        {
            if (_weaponAimPivot == null || weaponGo == null)
                return;

            Transform weaponTr = weaponGo.transform;
            weaponTr.SetParent(_weaponAimPivot, false);
            weaponTr.localRotation = Quaternion.identity;
            weaponTr.localScale = Vector3.one;
            weaponTr.localPosition = Vector3.zero;

            // Compensate any intrinsic weapon mesh/socket rotation so Muzzle.forward and FlashlightSocket.forward
            // stay strictly parallel to WeaponAimPivot.forward (+Z horizontal at 0 deg pitch).
            if (profile != null && profile.Muzzle != null)
            {
                Quaternion muzzleLocalInWeapon = Quaternion.Inverse(weaponTr.rotation) * profile.Muzzle.rotation;
                weaponTr.localRotation = Quaternion.Inverse(muzzleLocalInWeapon);

                if (profile.FlashlightSocket != null && profile.FlashlightSocket != profile.Muzzle)
                    profile.FlashlightSocket.rotation = _weaponAimPivot.rotation;
            }

            if (profile != null && profile.Grip_R != null)
            {
                Vector3 gripInPivot = _weaponAimPivot.InverseTransformPoint(profile.Grip_R.position);
                weaponTr.localPosition = -gripInPivot;
                profile.Grip_R.rotation = _weaponAimPivot.rotation;
                if (profile.Grip_L != null)
                    profile.Grip_L.rotation = _weaponAimPivot.rotation;
            }
        }

        private GameObject InstantiateOrCreateWorldWeapon(WeaponId weaponId, CoopPolygonThemeCatalog catalog)
        {
            GameObject prefab = catalog != null ? catalog.GetWeaponViewModel(weaponId) : null;
            GameObject weaponGo;

            if (prefab != null)
            {
                weaponGo = Instantiate(prefab, _weaponPoolRoot, false);
                weaponGo.name = "TP_World_" + weaponId.Value;
            }
            else
            {
                weaponGo = CreateFallbackWeaponVisual(weaponId, catalog);
            }

            SanitizeWorldWeaponHierarchy(weaponGo);
            weaponGo.SetActive(false);
            return weaponGo;
        }

        private GameObject CreateFallbackWeaponVisual(WeaponId weaponId, CoopPolygonThemeCatalog catalog)
        {
            var root = new GameObject("TP_World_" + weaponId.Value);
            root.layer = DefaultWorldLayer;
            root.transform.SetParent(_weaponPoolRoot, false);

            if (_runtimeFallbackWeaponMat == null)
            {
                if (catalog != null)
                {
                    _runtimeFallbackWeaponMat = catalog.CreateRuntimeLitMaterial(new Color(0.20f, 0.22f, 0.25f, 1f), 0.35f);
                }
                else
                {
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                    if (lit == null)
                        lit = Shader.Find("Universal Render Pipeline/Unlit");
                    if (lit != null)
                    {
                        _runtimeFallbackWeaponMat = new Material(lit);
                        _runtimeFallbackWeaponMat.SetColor("_BaseColor", new Color(0.20f, 0.22f, 0.25f, 1f));
                    }
                }
            }

            bool isPistol = TacticalRigKinematicsDomain.ResolveWeaponGripStyle(weaponId.Value) == WeaponGripStyle.Pistol;
            GameObject receiver = GameObject.CreatePrimitive(PrimitiveType.Cube);
            receiver.name = "Receiver";
            if (receiver.TryGetComponent<Collider>(out var col))
                DestroyEditOrPlay(col);
            receiver.transform.SetParent(root.transform, false);
            receiver.transform.localScale = isPistol
                ? new Vector3(0.05f, 0.08f, 0.22f)
                : new Vector3(0.065f, 0.09f, 0.46f);
            if (_runtimeFallbackWeaponMat != null && receiver.TryGetComponent<Renderer>(out var rend))
                rend.sharedMaterial = _runtimeFallbackWeaponMat;

            return root;
        }

        private static void SanitizeWorldWeaponHierarchy(GameObject weaponGo)
        {
            if (weaponGo == null)
                return;

            _transformScratch.Clear();
            weaponGo.GetComponentsInChildren(true, _transformScratch);
            for (int i = 0; i < _transformScratch.Count; i++)
                _transformScratch[i].gameObject.layer = DefaultWorldLayer;
            _transformScratch.Clear();

            _colliderScratch.Clear();
            weaponGo.GetComponentsInChildren(true, _colliderScratch);
            for (int i = 0; i < _colliderScratch.Count; i++)
            {
                if (_colliderScratch[i] != null)
                    _colliderScratch[i].enabled = false;
            }
            _colliderScratch.Clear();

            _lightScratch.Clear();
            weaponGo.GetComponentsInChildren(true, _lightScratch);
            for (int i = 0; i < _lightScratch.Count; i++)
            {
                if (_lightScratch[i] != null)
                    _lightScratch[i].enabled = false;
            }
            _lightScratch.Clear();

            _audioScratch.Clear();
            weaponGo.GetComponentsInChildren(true, _audioScratch);
            for (int i = 0; i < _audioScratch.Count; i++)
            {
                if (_audioScratch[i] != null)
                    _audioScratch[i].enabled = false;
            }
            _audioScratch.Clear();

            if (weaponGo.TryGetComponent<CoopWeaponViewModelRig>(out var vmRig))
                vmRig.enabled = false;
        }

        private static int ResolvePoolSlot(WeaponId weaponId)
        {
            if (string.Equals(weaponId.Value, "wpn_crowbar_melee", StringComparison.OrdinalIgnoreCase))
                return CrowbarSlotIndex;

            byte idx = CoopWeaponIndexMap.ToByte(weaponId);
            return idx < CoopWeaponIndexMap.WeaponCount ? idx : 0;
        }

        private static void DestroyEditOrPlay(UnityEngine.Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }
    }
}
