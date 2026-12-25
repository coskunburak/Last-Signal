using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Third-Person (3P) Humanoid character animation, Spine/Head vertical Aim Pitch IK (MultiAimConstraint),
    /// and world weapon Left-Hand Two-Bone IK controller.
    /// Caches all Animator hashes, Renderers, RigBuilder, and IK constraints in Awake() for 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(45)]
    public sealed class CoopThirdPersonRigController : MonoBehaviour
    {
        public const int DefaultWorldLayer = 0;
        public const float MinAimPitchDegrees = -75f;
        public const float MaxAimPitchDegrees = 75f;

        private static readonly int HashMoveX = Animator.StringToHash("MoveX");
        private static readonly int HashMoveY = Animator.StringToHash("MoveY");
        private static readonly int HashMoveSpeed = Animator.StringToHash("MoveSpeed");
        private static readonly int HashAimPitch = Animator.StringToHash("AimPitch");
        private static readonly int HashWeaponArchetype = Animator.StringToHash("WeaponArchetype");
        private static readonly int HashIsSprinting = Animator.StringToHash("IsSprinting");
        private static readonly int HashIsCrouching = Animator.StringToHash("IsCrouching");
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashIsAds = Animator.StringToHash("IsAds");
        private static readonly int HashIsDowned = Animator.StringToHash("IsDowned");
        private static readonly int HashIsReviving = Animator.StringToHash("IsReviving");
        private static readonly int HashTrigFire = Animator.StringToHash("TrigFire");
        private static readonly int HashTrigReload = Animator.StringToHash("TrigReload");
        private static readonly int HashTrigMelee = Animator.StringToHash("TrigMelee");

        private static readonly List<Collider> _colliderScratch = new List<Collider>(4);

        [Header("Animator & Rigging Components")]
        [SerializeField] private Animator _animator;
        [SerializeField] private RigBuilder _rigBuilder;
        [SerializeField] private Rig _ikRig;
        [SerializeField] private MultiAimConstraint _upperChestAimIk;
        [SerializeField] private MultiAimConstraint _headAimIk;
        [SerializeField] private Transform _aimTarget;
        [SerializeField] private TwoBoneIKConstraint _leftHandIk;
        [SerializeField] private Transform _leftHandTarget;
        [SerializeField] private Transform _leftElbowHint;
        [SerializeField] private Transform _rightHandWeaponMount;

        [Header("Aim Pitch & IK Tuning")]
        [SerializeField] private float _aimOriginHeight = 1.38f;
        [SerializeField] private float _aimTargetDistance = 4.0f;
        [SerializeField, Range(0f, 1f)] private float _upperChestAimWeight = 0.55f;
        [SerializeField, Range(0f, 1f)] private float _headAimWeight = 0.85f;
        [SerializeField] private float _reloadIkSuppressDuration = 1.2f;
        [SerializeField] private float _meleeIkSuppressDuration = 0.45f;
        [SerializeField] private Vector3 _leftHandRotationOffsetEuler = new Vector3(0f, 0f, -90f);

        private Renderer[] _cachedRenderers;
        private WeaponSocketAuthoring _attachedWorldWeaponSockets;
        private Transform _activeLeftHandGrip;
        private Quaternion _leftHandRotationOffset = Quaternion.Euler(0f, 0f, -90f);
        private int _upperBodyLayerIndex = -1;
        private float _upperBodyLayerWeight = 1f;
        private float _clampedAimPitchDegrees;
        private bool _isDowned;
        private bool _isReviving;
        private float _ikSuppressTimer;
        private bool _initialized;

        public Animator Animator => _animator;
        public RigBuilder RigBuilder => _rigBuilder;
        public Rig IkRig => _ikRig;
        public MultiAimConstraint UpperChestAimIk => _upperChestAimIk;
        public MultiAimConstraint HeadAimIk => _headAimIk;
        public Transform AimTarget => _aimTarget;
        public TwoBoneIKConstraint LeftHandIk => _leftHandIk;
        public Transform LeftHandTarget => _leftHandTarget;
        public Transform LeftElbowHint => _leftElbowHint;
        public Transform RightHandWeaponMount => _rightHandWeaponMount;
        public WeaponSocketAuthoring AttachedWorldWeaponSockets => _attachedWorldWeaponSockets;
        public float CurrentClampedAimPitchDegrees => _clampedAimPitchDegrees;
        public float UpperBodyLayerWeight => _upperBodyLayerWeight;
        public float LeftHandIkWeight => _leftHandIk != null ? _leftHandIk.weight : 0f;
        public Renderer[] CachedRenderers => _cachedRenderers;

        private void Awake()
        {
            InitializeCachesIfNeeded();
        }

        private void OnValidate()
        {
            _leftHandRotationOffset = Quaternion.Euler(_leftHandRotationOffsetEuler);
        }

        private void OnDisable()
        {
            _ikSuppressTimer = 0f;
            _isDowned = false;
            _isReviving = false;
            DetachWorldWeapon();
            SetAimConstraintWeights(0f, 0f);
        }

        private void OnDestroy()
        {
            _ikSuppressTimer = 0f;
            DetachWorldWeapon();
        }

        private void LateUpdate()
        {
            SyncThirdPersonIkImmediate(Time.deltaTime);
        }

        /// <summary>
        /// Editor/test helper to wire serialized Animator & Animation Rigging references.
        /// </summary>
        public void ConfigureRigReferences(
            Animator animator,
            RigBuilder rigBuilder,
            Rig ikRig,
            MultiAimConstraint upperChestAimIk,
            MultiAimConstraint headAimIk,
            Transform aimTarget,
            TwoBoneIKConstraint leftHandIk,
            Transform leftHandTarget,
            Transform leftElbowHint,
            Transform rightHandWeaponMount,
            Vector3? leftHandRotationOffsetEuler = null)
        {
            _animator = animator;
            _rigBuilder = rigBuilder;
            _ikRig = ikRig;
            _upperChestAimIk = upperChestAimIk;
            _headAimIk = headAimIk;
            _aimTarget = aimTarget;
            _leftHandIk = leftHandIk;
            _leftHandTarget = leftHandTarget;
            _leftElbowHint = leftElbowHint;
            _rightHandWeaponMount = rightHandWeaponMount;
            if (leftHandRotationOffsetEuler.HasValue)
                _leftHandRotationOffsetEuler = leftHandRotationOffsetEuler.Value;
            _initialized = false;
            InitializeCachesIfNeeded();
        }

        /// <summary>
        /// Drives Base Layer 8-way locomotion, sprint, crouch, and grounded Animator parameters (0 B/frame).
        /// </summary>
        public void ApplyLocomotion(float moveX, float moveY, bool isSprinting, bool isCrouching, bool isGrounded)
        {
            InitializeCachesIfNeeded();

            float clampedX = Mathf.Clamp(moveX, -1f, 1f);
            float clampedY = Mathf.Clamp(moveY, -1f, 1f);
            float speed = Mathf.Clamp01(Mathf.Sqrt(clampedX * clampedX + clampedY * clampedY));

            if (!HasActiveAnimatorController())
                return;

            _animator.SetFloat(HashMoveX, clampedX);
            _animator.SetFloat(HashMoveY, clampedY);
            _animator.SetFloat(HashMoveSpeed, speed);
            _animator.SetBool(HashIsSprinting, isSprinting);
            _animator.SetBool(HashIsCrouching, isCrouching);
            _animator.SetBool(HashIsGrounded, isGrounded);
        }

        /// <summary>
        /// Drives UpperBody layer archetype/ADS/downed/reviving states and vertical Aim Pitch MultiAimConstraints (0 B/frame).
        /// </summary>
        public void ApplyUpperBodyState(
            float aimPitchDegrees,
            int weaponArchetype,
            bool isAds,
            bool isDowned,
            bool isReviving)
        {
            InitializeCachesIfNeeded();

            _clampedAimPitchDegrees = Mathf.Clamp(aimPitchDegrees, MinAimPitchDegrees, MaxAimPitchDegrees);
            _isDowned = isDowned;
            _isReviving = isReviving;

            _upperBodyLayerWeight = isDowned ? 0f : 1f;

            if (HasActiveAnimatorController())
            {
                _animator.SetFloat(HashAimPitch, _clampedAimPitchDegrees / MaxAimPitchDegrees);
                _animator.SetInteger(HashWeaponArchetype, weaponArchetype);
                _animator.SetBool(HashIsAds, isAds && !isDowned);
                _animator.SetBool(HashIsDowned, isDowned);
                _animator.SetBool(HashIsReviving, isReviving);
                if (_upperBodyLayerIndex >= 0 && _upperBodyLayerIndex < _animator.layerCount)
                    _animator.SetLayerWeight(_upperBodyLayerIndex, _upperBodyLayerWeight);
            }

            if (_aimTarget != null)
            {
                Vector3 rayDir = Quaternion.Euler(_clampedAimPitchDegrees, 0f, 0f) * new Vector3(0f, 0f, _aimTargetDistance);
                _aimTarget.localPosition = new Vector3(0f, _aimOriginHeight, 0f) + rayDir;
            }

            bool suppressAim = isDowned || isReviving;
            SetAimConstraintWeights(
                suppressAim ? 0f : _upperChestAimWeight,
                suppressAim ? 0f : _headAimWeight);

            SyncThirdPersonIkImmediate(0f);
        }

        /// <summary>
        /// Parents a 3P world weapon onto RightHandWeaponMount, enforces Layer 0, and binds Left-Hand IK.
        /// </summary>
        public void AttachWorldWeapon(WeaponSocketAuthoring worldWeaponSockets)
        {
            InitializeCachesIfNeeded();

            if (worldWeaponSockets == null)
            {
                DetachWorldWeapon();
                return;
            }

            _attachedWorldWeaponSockets = worldWeaponSockets;
            _activeLeftHandGrip = worldWeaponSockets.LeftHandGrip;

            Transform weaponTr = worldWeaponSockets.transform;
            if (_rightHandWeaponMount != null)
            {
                weaponTr.SetParent(_rightHandWeaponMount, false);
                weaponTr.localRotation = Quaternion.identity;
                if (worldWeaponSockets.RightHandGrip != null)
                {
                    Vector3 gripLocal = weaponTr.InverseTransformPoint(worldWeaponSockets.RightHandGrip.position);
                    weaponTr.localPosition = -gripLocal;
                }
                else
                {
                    weaponTr.localPosition = Vector3.zero;
                }
            }

            PrepareWorldWeaponHierarchyRecursive(weaponTr);
            SyncThirdPersonIkImmediate(0f);
        }

        /// <summary>
        /// Detaches the active 3P world weapon and zeroes Left-Hand IK weight.
        /// </summary>
        public void DetachWorldWeapon()
        {
            _attachedWorldWeaponSockets = null;
            _activeLeftHandGrip = null;
            if (_leftHandIk != null)
                _leftHandIk.weight = 0f;
        }

        public void TriggerFire()
        {
            if (HasActiveAnimatorController())
                _animator.SetTrigger(HashTrigFire);
        }

        public void TriggerReload()
        {
            _ikSuppressTimer = Mathf.Max(_ikSuppressTimer, _reloadIkSuppressDuration);
            if (HasActiveAnimatorController())
                _animator.SetTrigger(HashTrigReload);
            SyncThirdPersonIkImmediate(0f);
        }

        public void TriggerMelee()
        {
            _ikSuppressTimer = Mathf.Max(_ikSuppressTimer, _meleeIkSuppressDuration);
            if (HasActiveAnimatorController())
                _animator.SetTrigger(HashTrigMelee);
            SyncThirdPersonIkImmediate(0f);
        }

        /// <summary>
        /// Updates Left-Hand IK weight and target transform cleanly with 0 B/frame GC.
        /// </summary>
        public void SyncThirdPersonIkImmediate(float dt = 0f)
        {
            if (dt > 0f && _ikSuppressTimer > 0f)
                _ikSuppressTimer = Mathf.Max(0f, _ikSuppressTimer - dt);

            bool suppressLeftHand = _isDowned || _isReviving || _ikSuppressTimer > 0f || _activeLeftHandGrip == null;
            if (_leftHandIk != null)
                _leftHandIk.weight = suppressLeftHand ? 0f : 1f;

            if (!suppressLeftHand && _leftHandTarget != null)
                _leftHandTarget.SetPositionAndRotation(_activeLeftHandGrip.position, _activeLeftHandGrip.rotation * _leftHandRotationOffset);
        }

        private void InitializeCachesIfNeeded()
        {
            if (_initialized)
                return;

            _initialized = true;
            _leftHandRotationOffset = Quaternion.Euler(_leftHandRotationOffsetEuler);

            if (_animator == null)
                _animator = GetComponent<Animator>() ?? GetComponentInChildren<Animator>(true);
            if (_rigBuilder == null)
                _rigBuilder = GetComponent<RigBuilder>() ?? GetComponentInChildren<RigBuilder>(true);
            if (_ikRig == null)
                _ikRig = GetComponentInChildren<Rig>(true);

            _cachedRenderers = GetComponentsInChildren<Renderer>(true);

            if (_animator != null && _animator.runtimeAnimatorController != null && _animator.layerCount > 1)
            {
                int idx = _animator.GetLayerIndex("UpperBody");
                _upperBodyLayerIndex = idx >= 0 ? idx : 1;
            }
            else
            {
                _upperBodyLayerIndex = -1;
            }
        }

        private bool HasActiveAnimatorController()
        {
            return _animator != null
                && _animator.isActiveAndEnabled
                && _animator.runtimeAnimatorController != null;
        }

        private void SetAimConstraintWeights(float upperChestWeight, float headWeight)
        {
            if (_upperChestAimIk != null)
                _upperChestAimIk.weight = upperChestWeight;
            if (_headAimIk != null)
                _headAimIk.weight = headWeight;
        }

        private static void PrepareWorldWeaponHierarchyRecursive(Transform node)
        {
            if (node == null)
                return;

            GameObject go = node.gameObject;
            if (go.layer != DefaultWorldLayer)
                go.layer = DefaultWorldLayer;

            _colliderScratch.Clear();
            go.GetComponents(_colliderScratch);
            for (int i = 0; i < _colliderScratch.Count; i++)
            {
                if (_colliderScratch[i] != null && _colliderScratch[i].enabled)
                    _colliderScratch[i].enabled = false;
            }
            _colliderScratch.Clear();

            int childCount = node.childCount;
            for (int i = 0; i < childCount; i++)
                PrepareWorldWeaponHierarchyRecursive(node.GetChild(i));
        }
    }
}
