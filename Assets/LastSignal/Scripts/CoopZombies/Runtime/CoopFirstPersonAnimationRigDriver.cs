using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Unified Animation Rigging driver for the S-CHAR-08 extracted Synty first-person viewmodel arms.
    /// Evaluates in Update() (ExecutionOrder 60, after CoopProceduralViewModelAnimator at 40 and before
    /// Unity's RigBuilder PlayableGraph) with 0 B/frame steady-state GC. RigBuilder.Build() runs ONLY
    /// on initialization or weapon swap.
    /// </summary>
    [DefaultExecutionOrder(60)]
    [DisallowMultipleComponent]
    public sealed class CoopFirstPersonAnimationRigDriver : MonoBehaviour
    {
        public const string FirstPersonLayerName = "FP_ViewModel";
        private const string RigContainerName = "Rig_1P_IK";
        private const string RightHandConstraintName = "RightHand_IK";
        private const string LeftHandConstraintName = "LeftHand_IK";
        private const string RightHandTargetName = "RightHand_IK_Target";
        private const string LeftHandTargetName = "LeftHand_IK_Target";
        private const string RightElbowHintName = "RightElbowHint";
        private const string LeftElbowHintName = "LeftElbowHint";

        [Header("Core Rig References")]
        [SerializeField] private Animator _animator;
        [SerializeField] private RigBuilder _rigBuilder;
        [SerializeField] private Rig _ikRig;
        [SerializeField] private TwoBoneIKConstraint _rightHandIk;
        [SerializeField] private TwoBoneIKConstraint _leftHandIk;
        [SerializeField] private Transform _rightHandIkTarget;
        [SerializeField] private Transform _leftHandIkTarget;
        [SerializeField] private Transform _rightElbowHint;
        [SerializeField] private Transform _leftElbowHint;

        [Header("Resolved Arm & Hand Bones")]
        [SerializeField] private Transform _rightUpperArmBone;
        [SerializeField] private Transform _rightLowerArmBone;
        [SerializeField] private Transform _rightHandBone;
        [SerializeField] private Transform _leftUpperArmBone;
        [SerializeField] private Transform _leftLowerArmBone;
        [SerializeField] private Transform _leftHandBone;

        [Header("Bind-Pose Hand Alignment")]
        [SerializeField] private Quaternion _rightHandToGripRotationOffset = Quaternion.identity;
        [SerializeField] private Quaternion _leftHandToGripRotationOffset = Quaternion.identity;
        [SerializeField] private bool _bindPoseOffsetsCalibrated;

        [Header("S-CHAR-09 Grip Calibration")]
        [SerializeField] private CoopWeaponGripCatalog _gripCatalog;

        private CoopWeaponSocketProfile _activeSocketProfile;
        private Transform _explicitRightGrip;
        private Transform _explicitLeftGrip;
        private string _activeWeaponId = "wpn_m9_9mm";
        private FirstPersonRigState _domainState = FirstPersonRigState.CreateInitial();
        private WeaponGripProfileData _activeCalibrationProfile = WeaponGripCalibrationDomain.M9Profile;

        private float _adsFactor;
        private float _currentAdsBlend;
        private float _currentLeftHandIkWeight = 1f;
        private FirstPersonReloadStage _reloadStage = FirstPersonReloadStage.Ready;
        private bool _isReloading;
        private bool _isShoving;
        private bool _visible = true;
        private bool _initialized;
        private int _buildCount;

        private Renderer[] _cachedRenderers;
        private SkinnedMeshRenderer[] _cachedSkinnedRenderers;

        public Transform RightHandBone => _rightHandBone;
        public Transform LeftHandBone => _leftHandBone;
        public Transform RightHandIkTarget => _rightHandIkTarget;
        public Transform LeftHandIkTarget => _leftHandIkTarget;
        public Transform RightElbowHint => _rightElbowHint;
        public Transform LeftElbowHint => _leftElbowHint;
        public TwoBoneIKConstraint RightHandIkConstraint => _rightHandIk;
        public TwoBoneIKConstraint LeftHandIkConstraint => _leftHandIk;
        public RigBuilder RigBuilder => _rigBuilder;
        public CoopWeaponSocketProfile ActiveSocketProfile => _activeSocketProfile;
        public FirstPersonRigState CurrentDomainState => _domainState;
        public WeaponGripProfileData ActiveCalibrationProfile => _activeCalibrationProfile;
        public float CurrentLeftHandIkWeight => _leftHandIk != null ? _leftHandIk.weight : _currentLeftHandIkWeight;
        public float CurrentAdsBlend => _currentAdsBlend;
        public string ActiveWeaponId => _activeWeaponId;
        public int BuildCount => _buildCount;
        public bool IsRigReady => _initialized && _rightHandBone != null && _leftHandBone != null;
        public bool IsVisible => _visible;
        public Renderer[] CachedRenderers => _cachedRenderers;

        public void SetGripCatalog(CoopWeaponGripCatalog catalog)
        {
            if (catalog != null)
                _gripCatalog = catalog;
        }

        public static bool IsLegacyFleshArmsObject(GameObject go)
        {
            if (go == null)
                return false;

            if (go.GetComponentInChildren<CoopFirstPersonViewModelRig>(true) != null)
                return true;

            if (ContainsLegacyFleshToken(go.name))
                return true;

            Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                    continue;
                if (ContainsLegacyFleshToken(r.name))
                    return true;

                Material[] mats = r.sharedMaterials;
                if (mats == null)
                    continue;
                for (int m = 0; m < mats.Length; m++)
                {
                    Material mat = mats[m];
                    if (mat != null && ContainsLegacyFleshToken(mat.name))
                        return true;
                }
            }

            return false;
        }

        private static bool ContainsLegacyFleshToken(string value)
        {
            if (string.IsNullOrEmpty(value))
                return false;

            return value.IndexOf("WradArms", System.StringComparison.OrdinalIgnoreCase) >= 0
                || value.IndexOf("arm_albedo_pale", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static readonly string[] RightUpperNames = { "Shoulder_R", "UpperArm_R", "upperarm_r", "mixamorig:RightArm" };
        private static readonly string[] RightLowerNames = { "Elbow_R", "LowerArm_R", "Forearm_R", "lowerarm_r", "mixamorig:RightForeArm" };
        private static readonly string[] RightHandNames = { "Hand_R", "hand_r", "mixamorig:RightHand" };
        private static readonly string[] LeftUpperNames = { "Shoulder_L", "UpperArm_L", "upperarm_l", "mixamorig:LeftArm" };
        private static readonly string[] LeftLowerNames = { "Elbow_L", "LowerArm_L", "Forearm_L", "lowerarm_l", "mixamorig:LeftForeArm" };
        private static readonly string[] LeftHandNames = { "Hand_L", "hand_l", "mixamorig:LeftHand" };

        private static readonly string[] RightIndexHints = { "IndexFinger_01.001", "IndexFinger_01 1", "IndexProximal_R" };
        private static readonly string[] RightMiddleHints = { "Finger_01.001", "Finger_01 1", "MiddleProximal_R" };
        private static readonly string[] RightThumbHints = { "Thumb_01.001", "Thumb_01 1", "ThumbProximal_R" };
        private static readonly string[] LeftIndexHints = { "IndexFinger_01", "IndexProximal_L" };
        private static readonly string[] LeftMiddleHints = { "Finger_01", "MiddleProximal_L" };
        private static readonly string[] LeftThumbHints = { "Thumb_01", "ThumbProximal_L" };

        private void Awake()
        {
            InitializeRigIfNeeded();
        }

        public void InitializeRigIfNeeded()
        {
            if (_initialized && _rigBuilder != null && _rightHandIk != null && _leftHandIk != null)
                return;

            CacheRenderers();
            ApplyLayerAndShadowPolicy();
            EnsureAnimatorSetup();
            ResolveArmBones();
            CalibrateBindPoseHandOffsetsIfNeeded();
            EnsureAnimationRigHierarchy();
            ConfigureConstraintDataAndBuild();

            _domainState = FirstPersonRigState.CreateInitial();
            _initialized = true;
            ApplyVisibilityToRenderers();
        }

        public void ConfigureForEditorAuthoring()
        {
            _initialized = false;
            _bindPoseOffsetsCalibrated = false;
            InitializeRigIfNeeded();
        }

        public void SetWeaponState(string weaponId, CoopWeaponSocketProfile socketProfile, Transform weaponRoot = null)
        {
            InitializeRigIfNeeded();

            string normalizedWeaponId = WeaponGripCalibrationDomain.NormalizeWeaponId(weaponId);
            bool weaponChanged = !string.Equals(_activeWeaponId, normalizedWeaponId, System.StringComparison.OrdinalIgnoreCase)
                                 || _activeSocketProfile != socketProfile;

            _activeWeaponId = normalizedWeaponId;
            _activeCalibrationProfile = _gripCatalog != null
                ? _gripCatalog.ResolveProfile(normalizedWeaponId)
                : WeaponGripCalibrationDomain.GetDefaultProfile(normalizedWeaponId);

            if (socketProfile == null && weaponRoot != null)
            {
                socketProfile = CoopWeaponSocketProfile.EnsureOnWeapon(
                    weaponRoot.gameObject,
                    normalizedWeaponId,
                    recalibrateGripL: true,
                    gripCatalog: _gripCatalog,
                    isThirdPerson: false);
            }
            else if (socketProfile != null)
            {
                socketProfile.ApplyGripCalibration(normalizedWeaponId, _gripCatalog, isThirdPerson: false);
            }

            _activeSocketProfile = socketProfile;
            _explicitRightGrip = socketProfile != null ? socketProfile.GripR : null;
            _explicitLeftGrip = socketProfile != null ? socketProfile.GripL : null;

            if (weaponChanged)
            {
                _currentLeftHandIkWeight = _activeCalibrationProfile.UsesLeftHandSupport && _explicitLeftGrip != null
                    ? 1f
                    : 0f;
            }

            if (weaponChanged && _rigBuilder != null && _rightHandIk != null && _leftHandIk != null)
            {
                if (_buildCount == 0 && _rightHandBone != null && _leftHandBone != null)
                {
                    _rigBuilder.Build();
                    _buildCount++;
                }

                SyncTransformsImmediate();
            }
        }

        public void BindWeaponSockets(Transform rightGrip, Transform leftGrip, string weaponId = null)
        {
            InitializeRigIfNeeded();
            _activeSocketProfile = null;
            _explicitRightGrip = rightGrip;
            _explicitLeftGrip = leftGrip;
            if (!string.IsNullOrWhiteSpace(weaponId))
                _activeWeaponId = WeaponGripCalibrationDomain.NormalizeWeaponId(weaponId);

            _activeCalibrationProfile = _gripCatalog != null
                ? _gripCatalog.ResolveProfile(_activeWeaponId)
                : WeaponGripCalibrationDomain.GetDefaultProfile(_activeWeaponId);
            _currentLeftHandIkWeight = _activeCalibrationProfile.UsesLeftHandSupport && leftGrip != null ? 1f : 0f;

            SyncTransformsImmediate();
        }

        public void ClearWeaponBinding()
        {
            _activeSocketProfile = null;
            _explicitRightGrip = null;
            _explicitLeftGrip = null;
        }

        public void SetCombatState(
            float adsFactor,
            FirstPersonReloadStage reloadStage,
            bool isReloading,
            bool isShoving)
        {
            _adsFactor = FirstPersonViewModelRigDomain.Clamp01(adsFactor);
            _reloadStage = reloadStage;
            _isReloading = isReloading;
            _isShoving = isShoving;
        }

        public void SetVisible(bool visible)
        {
            if (_visible == visible)
            {
                ApplyVisibilityToRenderers();
                return;
            }

            _visible = visible;
            ApplyVisibilityToRenderers();
        }

        public void SyncTransformsImmediate()
        {
            InitializeRigIfNeeded();
            UpdateTargetsAndWeights(Time.deltaTime > 0f ? Time.deltaTime : 0.016f);
        }

        private void Update()
        {
            if (!_initialized || !_visible)
                return;

            UpdateTargetsAndWeights(Time.deltaTime);
        }

        private void UpdateTargetsAndWeights(float deltaTime)
        {
            Transform gripR = _activeSocketProfile != null ? _activeSocketProfile.GripR : _explicitRightGrip;
            Transform gripL = _activeSocketProfile != null ? _activeSocketProfile.GripL : _explicitLeftGrip;
            bool usesLeftHand = _activeCalibrationProfile.UsesLeftHandSupport && gripL != null;

            FirstPersonRigStepInput stepInput = new FirstPersonRigStepInput(
                deltaTime,
                _activeCalibrationProfile.SupportsAds ? _adsFactor : 0f,
                _reloadStage,
                _isReloading,
                _isShoving,
                usesLeftHand);

            _domainState = FirstPersonViewModelRigDomain.Step(_domainState, stepInput);
            _currentAdsBlend = WeaponGripCalibrationDomain.StepExponentialBlend(
                _currentAdsBlend,
                _activeCalibrationProfile.SupportsAds ? _adsFactor : 0f,
                WeaponGripCalibrationDomain.AdsBlendRate,
                deltaTime);
            _currentLeftHandIkWeight = WeaponGripCalibrationDomain.StepLeftHandIkWeight(
                _currentLeftHandIkWeight,
                _reloadStage,
                _isReloading,
                _isShoving,
                usesLeftHand,
                deltaTime);

            FirstPersonWeaponAnchorProfile anchorProfile =
                FirstPersonViewModelRigDomain.GetAnchorsForWeapon(_activeWeaponId);

            Float3 shoulderOffset = anchorProfile.ShoulderRigLocalOffset;
            transform.localPosition = new Vector3(shoulderOffset.X, shoulderOffset.Y, shoulderOffset.Z);
            transform.localRotation = Quaternion.Euler(0f, 0f, _domainState.CurrentReloadRollDeg * 0.25f);

            Transform hintSpace = transform.parent != null ? transform.parent : transform;
            if (_rightElbowHint != null)
            {
                Float3 rh = _activeCalibrationProfile.FirstPersonRightElbowHintLocal;
                _rightElbowHint.position = hintSpace.TransformPoint(new Vector3(rh.X, rh.Y, rh.Z));
            }

            if (_leftElbowHint != null)
            {
                Float3 lh = _activeCalibrationProfile.FirstPersonLeftElbowHintLocal;
                _leftElbowHint.position = hintSpace.TransformPoint(new Vector3(lh.X, lh.Y, lh.Z));
            }

            if (gripR != null && _rightHandIkTarget != null)
            {
                _rightHandIkTarget.SetPositionAndRotation(
                    gripR.position,
                    gripR.rotation * _rightHandToGripRotationOffset);
            }

            if (_leftHandIkTarget != null)
            {
                if (usesLeftHand)
                {
                    _leftHandIkTarget.SetPositionAndRotation(
                        gripL.position,
                        gripL.rotation * _leftHandToGripRotationOffset);
                }
                else
                {
                    Float3 tucked = WeaponGripCalibrationDomain.FirstPersonTuckedLeftHandLocal;
                    _leftHandIkTarget.position = hintSpace.TransformPoint(new Vector3(tucked.X, tucked.Y, tucked.Z));
                }
            }

            if (_ikRig != null)
                _ikRig.weight = gripR != null ? 1f : 0f;

            if (_rightHandIk != null)
                _rightHandIk.weight = gripR != null ? _domainState.CurrentRightHandIkWeight : 0f;

            if (_leftHandIk != null)
                _leftHandIk.weight = usesLeftHand ? _currentLeftHandIkWeight : 0f;
        }

        private void CacheRenderers()
        {
            _cachedRenderers = GetComponentsInChildren<Renderer>(true);
            _cachedSkinnedRenderers = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        }

        private void ApplyLayerAndShadowPolicy()
        {
            int fpLayer = LayerMask.NameToLayer(FirstPersonLayerName);
            int targetLayer = fpLayer >= 0 ? fpLayer : gameObject.layer;
            SetLayerRecursively(transform, targetLayer);

            if (_cachedRenderers != null)
            {
                for (int i = 0; i < _cachedRenderers.Length; i++)
                {
                    Renderer r = _cachedRenderers[i];
                    if (r == null)
                        continue;
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
            }

            if (_cachedSkinnedRenderers != null)
            {
                for (int i = 0; i < _cachedSkinnedRenderers.Length; i++)
                {
                    SkinnedMeshRenderer smr = _cachedSkinnedRenderers[i];
                    if (smr != null)
                        smr.updateWhenOffscreen = true;
                }
            }
        }

        private void ApplyVisibilityToRenderers()
        {
            if (_cachedRenderers == null)
                return;

            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                Renderer r = _cachedRenderers[i];
                if (r != null)
                    r.enabled = _visible;
            }
        }

        private void EnsureAnimatorSetup()
        {
            if (_animator == null)
                TryGetComponent(out _animator);

            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);

            if (_animator == null)
                _animator = gameObject.AddComponent<Animator>();

            _animator.applyRootMotion = false;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        private void ResolveArmBones()
        {
            if (_animator != null && _animator.isHuman)
            {
                if (_rightUpperArmBone == null) _rightUpperArmBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                if (_rightLowerArmBone == null) _rightLowerArmBone = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                if (_rightHandBone == null) _rightHandBone = _animator.GetBoneTransform(HumanBodyBones.RightHand);
                if (_leftUpperArmBone == null) _leftUpperArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                if (_leftLowerArmBone == null) _leftLowerArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                if (_leftHandBone == null) _leftHandBone = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
            }

            if (_rightUpperArmBone == null) _rightUpperArmBone = FindDescendantByAnyName(transform, RightUpperNames);
            if (_rightLowerArmBone == null) _rightLowerArmBone = FindDescendantByAnyName(transform, RightLowerNames);
            if (_rightHandBone == null) _rightHandBone = FindDescendantByAnyName(transform, RightHandNames);
            if (_leftUpperArmBone == null) _leftUpperArmBone = FindDescendantByAnyName(transform, LeftUpperNames);
            if (_leftLowerArmBone == null) _leftLowerArmBone = FindDescendantByAnyName(transform, LeftLowerNames);
            if (_leftHandBone == null) _leftHandBone = FindDescendantByAnyName(transform, LeftHandNames);
        }

        private void CalibrateBindPoseHandOffsetsIfNeeded()
        {
            if (_bindPoseOffsetsCalibrated)
                return;

            Transform rightIndex = null;
            Transform rightFinger = null;
            Transform rightThumb = null;
            Transform leftIndex = null;
            Transform leftFinger = null;
            Transform leftThumb = null;

            if (_animator != null && _animator.isHuman)
            {
                rightIndex = _animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
                rightFinger = _animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                rightThumb = _animator.GetBoneTransform(HumanBodyBones.RightThumbProximal);
                leftIndex = _animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
                leftFinger = _animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal);
                leftThumb = _animator.GetBoneTransform(HumanBodyBones.LeftThumbProximal);
            }

            if (rightIndex == null && _rightHandBone != null)
                rightIndex = FindDescendantByAnyName(_rightHandBone, RightIndexHints);
            if (rightFinger == null && _rightHandBone != null)
                rightFinger = FindDescendantByAnyName(_rightHandBone, RightMiddleHints);
            if (rightThumb == null && _rightHandBone != null)
                rightThumb = FindDescendantByAnyName(_rightHandBone, RightThumbHints);
            if (leftIndex == null && _leftHandBone != null)
                leftIndex = FindDescendantByAnyName(_leftHandBone, LeftIndexHints);
            if (leftFinger == null && _leftHandBone != null)
                leftFinger = FindDescendantByAnyName(_leftHandBone, LeftMiddleHints);
            if (leftThumb == null && _leftHandBone != null)
                leftThumb = FindDescendantByAnyName(_leftHandBone, LeftThumbHints);

            _rightHandToGripRotationOffset = ComputeSyntyHandToGripRotationOffset(
                _rightHandBone, _rightLowerArmBone, rightIndex, rightFinger, rightThumb, transform.forward);
            _leftHandToGripRotationOffset = ComputeSyntyHandToGripRotationOffset(
                _leftHandBone, _leftLowerArmBone, leftIndex, leftFinger, leftThumb, transform.forward);
            _bindPoseOffsetsCalibrated = true;
        }

        /// <summary>
        /// Pose-invariant Synty knuckle-plane calibration:
        /// uses (IndexFinger_01 + Finger_01) * 0.5 - Hand for fingersDir (+Z),
        /// and (IndexFinger_01 - Finger_01) across the palm knuckles for thumbUp (+Y),
        /// avoiding the diagonal thumb droop of Thumb_01.
        /// </summary>
        public static Quaternion ComputeSyntyHandToGripRotationOffset(
            Transform handBone,
            Transform lowerArmBone,
            Transform indexProximal,
            Transform fingerProximal,
            Transform thumbProximal,
            Vector3 fallbackUp)
        {
            if (handBone == null)
                return Quaternion.identity;

            Vector3 handPos = handBone.position;
            Vector3 fingersDir;
            if (indexProximal != null && fingerProximal != null)
                fingersDir = 0.5f * (indexProximal.position + fingerProximal.position) - handPos;
            else if (fingerProximal != null)
                fingersDir = fingerProximal.position - handPos;
            else if (indexProximal != null)
                fingersDir = indexProximal.position - handPos;
            else if (handBone.childCount > 0)
                fingersDir = handBone.GetChild(0).position - handPos;
            else if (lowerArmBone != null)
                fingersDir = handPos - lowerArmBone.position;
            else
                fingersDir = handBone.forward;

            if (fingersDir.sqrMagnitude < 1e-6f)
                return Quaternion.identity;
            fingersDir.Normalize();

            Vector3 rawUp = Vector3.zero;
            if (indexProximal != null && fingerProximal != null)
                rawUp = indexProximal.position - fingerProximal.position;
            else if (thumbProximal != null)
                rawUp = thumbProximal.position - handPos;

            Vector3 orthoUp = rawUp - fingersDir * Vector3.Dot(rawUp, fingersDir);
            if (orthoUp.sqrMagnitude < 1e-6f)
            {
                Vector3 safeFallback = fallbackUp.sqrMagnitude > 1e-6f ? fallbackUp.normalized : Vector3.forward;
                orthoUp = safeFallback - fingersDir * Vector3.Dot(safeFallback, fingersDir);
            }

            if (orthoUp.sqrMagnitude < 1e-6f)
                orthoUp = Vector3.Cross(fingersDir, Vector3.right);
            if (orthoUp.sqrMagnitude < 1e-6f)
                orthoUp = Vector3.up;
            orthoUp.Normalize();

            Quaternion handBindAnatomicalRotation = Quaternion.LookRotation(fingersDir, orthoUp);
            return Quaternion.Inverse(handBindAnatomicalRotation) * handBone.rotation;
        }

        private void EnsureAnimationRigHierarchy()
        {
            Transform rigRoot = _animator != null ? _animator.transform : transform;

            if (_rigBuilder == null)
            {
                if (!rigRoot.TryGetComponent(out _rigBuilder))
                    _rigBuilder = rigRoot.gameObject.AddComponent<RigBuilder>();
            }

            if (_ikRig == null)
            {
                Transform existingRig = rigRoot.Find(RigContainerName);
                if (existingRig == null)
                {
                    GameObject rigGo = new GameObject(RigContainerName);
                    rigGo.transform.SetParent(rigRoot, false);
                    existingRig = rigGo.transform;
                }

                if (!existingRig.TryGetComponent(out _ikRig))
                    _ikRig = existingRig.gameObject.AddComponent<Rig>();
            }

            _ikRig.weight = 1f;

            bool hasLayer = false;
            List<RigLayer> layers = _rigBuilder.layers;
            for (int i = 0; i < layers.Count; i++)
            {
                if (layers[i].rig == _ikRig)
                {
                    hasLayer = true;
                    break;
                }
            }

            if (!hasLayer)
                layers.Add(new RigLayer(_ikRig, true));

            if (_rightHandIkTarget == null)
                _rightHandIkTarget = FindOrCreateChild(_ikRig.transform, RightHandTargetName);
            if (_leftHandIkTarget == null)
                _leftHandIkTarget = FindOrCreateChild(_ikRig.transform, LeftHandTargetName);
            if (_rightElbowHint == null)
                _rightElbowHint = FindOrCreateChild(_ikRig.transform, RightElbowHintName);
            if (_leftElbowHint == null)
                _leftElbowHint = FindOrCreateChild(_ikRig.transform, LeftElbowHintName);

            _rightHandIk = EnsureTwoBoneConstraint(_ikRig.transform, _rightHandIk, RightHandConstraintName);
            _leftHandIk = EnsureTwoBoneConstraint(_ikRig.transform, _leftHandIk, LeftHandConstraintName);
        }

        private void ConfigureConstraintDataAndBuild()
        {
            BindConstraint(
                _rightHandIk,
                _rightUpperArmBone,
                _rightLowerArmBone,
                _rightHandBone,
                _rightHandIkTarget,
                _rightElbowHint);

            BindConstraint(
                _leftHandIk,
                _leftUpperArmBone,
                _leftLowerArmBone,
                _leftHandBone,
                _leftHandIkTarget,
                _leftElbowHint);

            if (_rigBuilder != null && _rightHandBone != null && _leftHandBone != null)
            {
                _rigBuilder.Build();
                _buildCount++;
            }
        }

        private static void BindConstraint(
            TwoBoneIKConstraint constraint,
            Transform rootBone,
            Transform midBone,
            Transform tipBone,
            Transform target,
            Transform hint)
        {
            if (constraint == null)
                return;

            TwoBoneIKConstraintData data = constraint.data;
            data.root = rootBone;
            data.mid = midBone;
            data.tip = tipBone;
            data.target = target;
            data.hint = hint;
            data.targetPositionWeight = 1f;
            data.targetRotationWeight = 1f;
            data.hintWeight = 0.85f;
            data.maintainTargetPositionOffset = false;
            data.maintainTargetRotationOffset = false;
            constraint.data = data;
            constraint.weight = 1f;
        }

        private static TwoBoneIKConstraint EnsureTwoBoneConstraint(
            Transform parent,
            TwoBoneIKConstraint existing,
            string constraintName)
        {
            if (existing != null)
                return existing;

            Transform child = FindOrCreateChild(parent, constraintName);
            if (!child.TryGetComponent(out TwoBoneIKConstraint constraint))
                constraint = child.gameObject.AddComponent<TwoBoneIKConstraint>();
            return constraint;
        }

        private static Transform FindOrCreateChild(Transform parent, string childName)
        {
            Transform existing = parent.Find(childName);
            if (existing != null)
                return existing;

            GameObject go = new GameObject(childName);
            go.transform.SetParent(parent, false);
            return go.transform;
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

        private static void SetLayerRecursively(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
                SetLayerRecursively(root.GetChild(i), layer);
        }
    }
}
