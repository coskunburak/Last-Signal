using System;
using UnityEngine;
using UnityEngine.Animations.Rigging;
using UnityEngine.Rendering;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Serialized 15-bone finger transform block for one 1P ViewModel hand (3 phalanges x 5 digits).
    /// </summary>
    [Serializable]
    public struct HandFingerBones
    {
        public Transform Index1;
        public Transform Index2;
        public Transform Index3;
        public Transform Middle1;
        public Transform Middle2;
        public Transform Middle3;
        public Transform Ring1;
        public Transform Ring2;
        public Transform Ring3;
        public Transform Pinky1;
        public Transform Pinky2;
        public Transform Pinky3;
        public Transform Thumb1;
        public Transform Thumb2;
        public Transform Thumb3;
    }

    /// <summary>
    /// First-person rigged arms ViewModel controller driven by com.unity.animation.rigging Two-Bone IK
    /// and deterministic zero-allocation anatomical finger posing.
    /// Caches all RigBuilder, Rig, TwoBoneIKConstraint, Target, Hint, Finger Bone, and Renderer references in Awake()
    /// and updates hand IK targets + finger curls in LateUpdate() with 0 B/frame steady-state GC allocations.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class CoopFirstPersonViewModelRig : MonoBehaviour
    {
        public const int FingersPerHandBoneCount = 15;

        [Header("Animation Rigging Components")]
        [SerializeField] private RigBuilder _rigBuilder;
        [SerializeField] private Rig _ikRig;
        [SerializeField] private TwoBoneIKConstraint _rightArmIk;
        [SerializeField] private TwoBoneIKConstraint _leftArmIk;

        [Header("Persistent IK Targets & Pole Hints")]
        [SerializeField] private Transform _rightHandTarget;
        [SerializeField] private Transform _leftHandTarget;
        [SerializeField] private Transform _rightElbowHint;
        [SerializeField] private Transform _leftElbowHint;

        [Header("Finger Pose Bones (15 per Hand)")]
        [SerializeField] private HandFingerBones _rightFingers;
        [SerializeField] private HandFingerBones _leftFingers;

        [Header("Camera-Relative Rig Calibration")]
        [SerializeField] private Vector3 _rigLocalPositionOffset = Vector3.zero;
        [SerializeField] private Vector3 _rigLocalEulerOffset = Vector3.zero;
        [SerializeField] private Vector3 _rigLocalScale = Vector3.one;

        [Header("Per-Hand Grip Calibration Offsets")]
        [SerializeField] private Vector3 _rightHandPositionOffset = Vector3.zero;
        [SerializeField] private Vector3 _rightHandEulerOffset = Vector3.zero;
        [SerializeField] private Vector3 _leftHandPositionOffset = Vector3.zero;
        [SerializeField] private Vector3 _leftHandEulerOffset = Vector3.zero;

        // Precomputed finger curl offset tables (0 B/frame at runtime)
        private static readonly Quaternion[] RightPistolOffsets = BuildHandOffsets(
            signZ: -1f,
            index: new Vector3(16f, 4f, 44f), index2: 54f, index3: 34f,
            middle: new Vector3(0f, 0f, 62f), middle2: 84f, middle3: 58f,
            ring: new Vector3(0f, 0f, 64f), ring2: 86f, ring3: 62f,
            pinky: new Vector3(0f, 0f, 62f), pinky2: 82f, pinky3: 58f,
            thumb1: new Vector3(-16f, 8f, 18f), thumb2: new Vector3(-14f, 0f, 10f), thumb3: new Vector3(-10f, 0f, 4f));

        private static readonly Quaternion[] RightRifleOffsets = BuildHandOffsets(
            signZ: -1f,
            index: new Vector3(12f, 0f, 32f), index2: 44f, index3: 26f,
            middle: new Vector3(0f, 0f, 58f), middle2: 82f, middle3: 58f,
            ring: new Vector3(0f, 0f, 62f), ring2: 85f, ring3: 60f,
            pinky: new Vector3(0f, 0f, 60f), pinky2: 80f, pinky3: 56f,
            thumb1: new Vector3(-20f, 8f, 22f), thumb2: new Vector3(-20f, 0f, 12f), thumb3: new Vector3(-12f, 0f, 6f));

        private static readonly Quaternion[] RightMeleeOffsets = BuildHandOffsets(
            signZ: -1f,
            index: new Vector3(0f, 0f, 62f), index2: 86f, index3: 60f,
            middle: new Vector3(0f, 0f, 64f), middle2: 88f, middle3: 62f,
            ring: new Vector3(0f, 0f, 64f), ring2: 88f, ring3: 62f,
            pinky: new Vector3(0f, 0f, 60f), pinky2: 82f, pinky3: 56f,
            thumb1: new Vector3(-26f, 10f, 24f), thumb2: new Vector3(-24f, 0f, 14f), thumb3: new Vector3(-16f, 0f, 8f));

        // Left C-Clamp (MWII Ref Image 1): fingers wrap snugly under handguard, thumb rides flat & forward along top-left rail
        private static readonly Quaternion[] LeftRifleCClampOffsets = BuildHandOffsets(
            signZ: 1f,
            index: new Vector3(-4f, 0f, 48f), index2: 76f, index3: 54f,
            middle: new Vector3(0f, 0f, 56f), middle2: 82f, middle3: 58f,
            ring: new Vector3(2f, 0f, 58f), ring2: 84f, ring3: 60f,
            pinky: new Vector3(4f, 0f, 54f), pinky2: 78f, pinky3: 56f,
            thumb1: new Vector3(-20f, 10f, -18f), thumb2: new Vector3(-12f, 0f, -6f), thumb3: new Vector3(-6f, 0f, 0f));

        // Left Pistol Two-Handed (Ref Image 3): palm cups right knuckles, fingers wrap neatly under trigger guard, thumb straight forward
        private static readonly Quaternion[] LeftPistolTwoHandedOffsets = BuildHandOffsets(
            signZ: 1f,
            index: new Vector3(-4f, 0f, 54f), index2: 76f, index3: 54f,
            middle: new Vector3(0f, 0f, 58f), middle2: 80f, middle3: 58f,
            ring: new Vector3(2f, 0f, 60f), ring2: 82f, ring3: 60f,
            pinky: new Vector3(4f, 0f, 56f), pinky2: 78f, pinky3: 56f,
            thumb1: new Vector3(-6f, 14f, -4f), thumb2: new Vector3(0f, 0f, 0f), thumb3: new Vector3(0f, 0f, 0f));

        // Left Shotgun Pump: palm cradles bottom of pump forend, fingers curl up the right side, thumb along left side
        private static readonly Quaternion[] LeftShotgunPumpOffsets = BuildHandOffsets(
            signZ: 1f,
            index: new Vector3(-4f, 0f, 46f), index2: 72f, index3: 50f,
            middle: new Vector3(0f, 0f, 52f), middle2: 78f, middle3: 54f,
            ring: new Vector3(2f, 0f, 54f), ring2: 80f, ring3: 56f,
            pinky: new Vector3(4f, 0f, 50f), pinky2: 74f, pinky3: 52f,
            thumb1: new Vector3(-12f, 12f, -10f), thumb2: new Vector3(-8f, 0f, -4f), thumb3: new Vector3(-4f, 0f, 0f));

        // Left Reload Mag-Pinch / Slide Rack pose during HasLeftHandIkOverride
        private static readonly Quaternion[] LeftReloadPinchOffsets = BuildHandOffsets(
            signZ: 1f,
            index: new Vector3(0f, 0f, 36f), index2: 56f, index3: 42f,
            middle: new Vector3(0f, 0f, 44f), middle2: 66f, middle3: 48f,
            ring: new Vector3(0f, 0f, 52f), ring2: 72f, ring3: 52f,
            pinky: new Vector3(0f, 0f, 56f), pinky2: 74f, pinky3: 54f,
            thumb1: new Vector3(-24f, -6f, -16f), thumb2: new Vector3(-20f, 0f, -8f), thumb3: new Vector3(-12f, 0f, 0f));

        private Renderer[] _cachedRenderers;
        private WeaponSocketAuthoring _attachedSockets;
        private Transform _activeRightGrip;
        private Transform _activeLeftGrip;
        private Transform _activeRightHint;
        private Transform _activeLeftHint;
        private WeaponGripPoseType _activeGripPoseType = WeaponGripPoseType.RifleCClamp;

        private readonly Transform[] _rightFingerBones = new Transform[FingersPerHandBoneCount];
        private readonly Transform[] _leftFingerBones = new Transform[FingersPerHandBoneCount];
        private readonly Quaternion[] _rightFingerBindRots = new Quaternion[FingersPerHandBoneCount];
        private readonly Quaternion[] _leftFingerBindRots = new Quaternion[FingersPerHandBoneCount];
        private int _cachedFingerBoneCount;
        private bool _fingerBindCaptured;

        private Vector3 _defaultRightElbowHintLocalPos = new Vector3(0.32f, -0.26f, 0.08f);
        private Vector3 _defaultLeftElbowHintLocalPos = new Vector3(-0.32f, -0.26f, 0.08f);
        private Quaternion _rightHandOffsetRot = Quaternion.identity;
        private Quaternion _leftHandOffsetRot = Quaternion.identity;
        private bool _isVisible = true;
        private bool _initialized;

        private bool _hasLeftHandOverride;
        private float _leftHandOverrideBlend01;
        private Vector3 _leftHandOverrideWorldPos;
        private Quaternion _leftHandOverrideWorldRot = Quaternion.identity;

#if LS_HAS_NGO
        private NetworkObject _cachedNetworkObject;
        private bool _networkObjectChecked;
#endif

        public WeaponSocketAuthoring AttachedSockets => _attachedSockets;
        public bool IsWeaponAttached => _attachedSockets != null;
        public bool IsVisible => _isVisible;
        public RigBuilder RigBuilder => _rigBuilder;
        public Rig IkRig => _ikRig;
        public TwoBoneIKConstraint RightArmIk => _rightArmIk;
        public TwoBoneIKConstraint LeftArmIk => _leftArmIk;
        public Transform RightHandTarget => _rightHandTarget;
        public Transform LeftHandTarget => _leftHandTarget;
        public Transform RightElbowHint => _rightElbowHint;
        public Transform LeftElbowHint => _leftElbowHint;
        public Vector3 RigLocalPositionOffset => _rigLocalPositionOffset;
        public Vector3 RigLocalEulerOffset => _rigLocalEulerOffset;
        public Vector3 RigLocalScale => _rigLocalScale;
        public int CachedRenderersCount => _cachedRenderers != null ? _cachedRenderers.Length : 0;
        public int CachedFingerBoneCount => _cachedFingerBoneCount;
        public WeaponGripPoseType ActiveGripPoseType => _activeGripPoseType;
        public bool HasLeftHandIkOverride => _hasLeftHandOverride && _leftHandOverrideBlend01 > 0.0001f;
        public float LeftHandOverrideBlend01 => _leftHandOverrideBlend01;

        private void Awake()
        {
            InitializeCachesIfNeeded();
            PurgeLegacyFleshRendering();
        }

        private void OnEnable()
        {
            PurgeLegacyFleshRendering();
        }

        private void PurgeLegacyFleshRendering()
        {
            _isVisible = false;
            if (_ikRig != null)
                _ikRig.weight = 0f;
            if (_cachedRenderers == null)
                return;
            for (int i = 0; i < _cachedRenderers.Length; i++)
            {
                Renderer r = _cachedRenderers[i];
                if (r != null)
                    r.enabled = false;
            }
        }

        private void OnValidate()
        {
            _rightHandOffsetRot = Quaternion.Euler(_rightHandEulerOffset);
            _leftHandOffsetRot = Quaternion.Euler(_leftHandEulerOffset);
        }

        private void OnDisable()
        {
            DetachWeapon();
        }

        private void OnDestroy()
        {
            DetachWeapon();
        }

        private void LateUpdate()
        {
            SyncIkTargetsImmediate();
            ApplyFingerPoseImmediate();
        }

        /// <summary>
        /// Editor/test helper to wire serialized Animation Rigging references without runtime reflection.
        /// </summary>
        public void ConfigureRigReferences(
            RigBuilder rigBuilder,
            Rig ikRig,
            TwoBoneIKConstraint rightArmIk,
            TwoBoneIKConstraint leftArmIk,
            Transform rightHandTarget,
            Transform leftHandTarget,
            Transform rightElbowHint,
            Transform leftElbowHint,
            Vector3 rigLocalPositionOffset,
            Vector3 rigLocalEulerOffset,
            Vector3 rigLocalScale)
        {
            _rigBuilder = rigBuilder;
            _ikRig = ikRig;
            _rightArmIk = rightArmIk;
            _leftArmIk = leftArmIk;
            _rightHandTarget = rightHandTarget;
            _leftHandTarget = leftHandTarget;
            _rightElbowHint = rightElbowHint;
            _leftElbowHint = leftElbowHint;
            _rigLocalPositionOffset = rigLocalPositionOffset;
            _rigLocalEulerOffset = rigLocalEulerOffset;
            _rigLocalScale = rigLocalScale;
            _initialized = false;
            InitializeCachesIfNeeded();
        }

        /// <summary>
        /// Editor/test helper to wire all 30 finger bones explicitly for 0 B/frame runtime posing.
        /// </summary>
        public void ConfigureFingerBones(HandFingerBones rightFingers, HandFingerBones leftFingers)
        {
            _rightFingers = rightFingers;
            _leftFingers = leftFingers;
            _initialized = false;
            _fingerBindCaptured = false;
            InitializeCachesIfNeeded();
        }

        /// <summary>
        /// Binds both arms' Two-Bone IK targets and anatomical finger poses to the active weapon sockets (0 B/frame).
        /// </summary>
        public void AttachWeapon(WeaponSocketAuthoring sockets)
        {
            InitializeCachesIfNeeded();

            if (sockets == null)
            {
                DetachWeapon();
                return;
            }

            _attachedSockets = sockets;
            _activeRightGrip = sockets.RightHandGrip;
            _activeLeftGrip = sockets.LeftHandGrip;
            _activeRightHint = sockets.RightElbowHint;
            _activeLeftHint = sockets.LeftElbowHint;
            _activeGripPoseType = sockets.GripPoseType;

            if (_rightArmIk != null)
                _rightArmIk.weight = _activeRightGrip != null ? 1f : 0f;
            if (_leftArmIk != null)
                _leftArmIk.weight = _activeLeftGrip != null ? 1f : 0f;
            if (_ikRig != null)
                _ikRig.weight = _isVisible ? 1f : 0f;

            CoopWeaponViewModelRig.ApplyViewModelLayerRecursive(sockets.gameObject);
            SyncIkTargetsImmediate();
            ApplyFingerPoseImmediate();
        }

        /// <summary>
        /// Procedurally overrides the Left-Hand IK target (e.g., MagazinePivot or slide rack during reload)
        /// with zero allocations.
        /// </summary>
        public void SetLeftHandIkOverride(Vector3 worldPosition, Quaternion worldRotation, float blendWeight01)
        {
            float clamped = Mathf.Clamp01(blendWeight01);
            _leftHandOverrideBlend01 = clamped;
            _hasLeftHandOverride = clamped > 0.0001f;
            _leftHandOverrideWorldPos = worldPosition;
            _leftHandOverrideWorldRot = worldRotation;

            if (_leftArmIk != null && _attachedSockets != null)
            {
                if (_hasLeftHandOverride)
                    _leftArmIk.weight = _activeLeftGrip != null ? 1f : clamped;
                else
                    _leftArmIk.weight = _activeLeftGrip != null ? 1f : 0f;
            }
        }

        /// <summary>
        /// Clears any active Left-Hand IK override and restores normal LeftHandGrip tracking.
        /// </summary>
        public void ClearLeftHandIkOverride()
        {
            _hasLeftHandOverride = false;
            _leftHandOverrideBlend01 = 0f;
            if (_leftArmIk != null)
                _leftArmIk.weight = (_attachedSockets != null && _activeLeftGrip != null) ? 1f : 0f;
        }

        /// <summary>
        /// Clears active weapon socket references, resets finger bones to bind pose, and disables IK weights cleanly.
        /// </summary>
        public void DetachWeapon()
        {
            _attachedSockets = null;
            _activeRightGrip = null;
            _activeLeftGrip = null;
            _activeRightHint = null;
            _activeLeftHint = null;
            _hasLeftHandOverride = false;
            _leftHandOverrideBlend01 = 0f;

            if (_rightArmIk != null)
                _rightArmIk.weight = 0f;
            if (_leftArmIk != null)
                _leftArmIk.weight = 0f;
            if (_ikRig != null)
                _ikRig.weight = 0f;

            RestoreBindFingerPose();
        }

        /// <summary>
        /// Shows or hides all cached 1P arm renderers and IK evaluation with zero allocations.
        /// </summary>
        public void SetVisible(bool visible)
        {
            InitializeCachesIfNeeded();
            _isVisible = visible;

            if (_cachedRenderers != null)
            {
                for (int i = 0; i < _cachedRenderers.Length; i++)
                {
                    Renderer r = _cachedRenderers[i];
                    if (r != null)
                        r.enabled = visible;
                }
            }

            if (_ikRig != null)
                _ikRig.weight = (visible && _attachedSockets != null) ? 1f : 0f;
        }

        /// <summary>
        /// Evaluates local player ownership under NGO 2.x (defaults to true in Solo/LocalLoopback)
        /// and disables remote 1P ViewModel renderers/IK when not owned locally.
        /// </summary>
        public bool ApplyLocalOwnershipVisibility()
        {
            bool isLocalOwner = true;
#if LS_HAS_NGO
            if (!_networkObjectChecked)
            {
                _cachedNetworkObject = GetComponentInParent<NetworkObject>();
                _networkObjectChecked = true;
            }
            if (_cachedNetworkObject != null && _cachedNetworkObject.IsSpawned && !_cachedNetworkObject.IsOwner)
                isLocalOwner = false;
#endif
            SetVisible(isLocalOwner);
            return isLocalOwner;
        }

        /// <summary>
        /// Snaps persistent IK target & elbow hint transforms to the active weapon sockets (0 B/frame).
        /// </summary>
        public void SyncIkTargetsImmediate()
        {
            if (!_isVisible || _attachedSockets == null)
                return;

            if (_rightHandTarget != null && _activeRightGrip != null)
            {
                Quaternion targetRot = _activeRightGrip.rotation * _rightHandOffsetRot;
                Vector3 targetPos = _activeRightGrip.position + targetRot * _rightHandPositionOffset;
                _rightHandTarget.SetPositionAndRotation(targetPos, targetRot);
            }

            if (_leftHandTarget != null)
            {
                bool hasGrip = _activeLeftGrip != null;
                if (hasGrip && (!_hasLeftHandOverride || _leftHandOverrideBlend01 < 0.9999f))
                {
                    Quaternion gripRot = _activeLeftGrip.rotation * _leftHandOffsetRot;
                    Vector3 gripPos = _activeLeftGrip.position + gripRot * _leftHandPositionOffset;

                    if (_hasLeftHandOverride && _leftHandOverrideBlend01 > 0.0001f)
                    {
                        Quaternion overrideRot = _leftHandOverrideWorldRot * _leftHandOffsetRot;
                        Vector3 overridePos = _leftHandOverrideWorldPos + overrideRot * _leftHandPositionOffset;
                        _leftHandTarget.SetPositionAndRotation(
                            Vector3.Lerp(gripPos, overridePos, _leftHandOverrideBlend01),
                            Quaternion.Slerp(gripRot, overrideRot, _leftHandOverrideBlend01));
                    }
                    else
                    {
                        _leftHandTarget.SetPositionAndRotation(gripPos, gripRot);
                    }
                }
                else if (_hasLeftHandOverride)
                {
                    Quaternion overrideRot = _leftHandOverrideWorldRot * _leftHandOffsetRot;
                    Vector3 overridePos = _leftHandOverrideWorldPos + overrideRot * _leftHandPositionOffset;
                    _leftHandTarget.SetPositionAndRotation(overridePos, overrideRot);
                }
            }

            if (_rightElbowHint != null)
            {
                if (_activeRightHint != null)
                    _rightElbowHint.position = _activeRightHint.position;
                else
                    _rightElbowHint.localPosition = _defaultRightElbowHintLocalPos;
            }

            if (_leftElbowHint != null)
            {
                if (_activeLeftHint != null)
                    _leftElbowHint.position = _activeLeftHint.position;
                else
                    _leftElbowHint.localPosition = _defaultLeftElbowHintLocalPos;
            }
        }

        /// <summary>
        /// Applies precomputed ergonomic finger curls for the active weapon grip archetype (0 B/frame GC).
        /// </summary>
        public void ApplyFingerPoseImmediate()
        {
            if (!_isVisible || _attachedSockets == null || !_fingerBindCaptured)
                return;

            Quaternion[] rightOffsets = GetRightHandOffsets(_activeGripPoseType);
            ApplyHandOffsets(_rightFingerBones, _rightFingerBindRots, rightOffsets);

            if (_hasLeftHandOverride && _leftHandOverrideBlend01 > 0.001f)
            {
                Quaternion[] gripOffsets = GetLeftHandOffsets(_activeGripPoseType);
                ApplyBlendedHandOffsets(
                    _leftFingerBones,
                    _leftFingerBindRots,
                    gripOffsets,
                    LeftReloadPinchOffsets,
                    _leftHandOverrideBlend01);
            }
            else
            {
                Quaternion[] leftOffsets = GetLeftHandOffsets(_activeGripPoseType);
                ApplyHandOffsets(_leftFingerBones, _leftFingerBindRots, leftOffsets);
            }
        }

        /// <summary>
        /// Restores all cached finger bones back to their imported bind pose rotations (0 B/frame).
        /// </summary>
        public void RestoreBindFingerPose()
        {
            if (!_fingerBindCaptured)
                return;

            for (int i = 0; i < FingersPerHandBoneCount; i++)
            {
                Transform rb = _rightFingerBones[i];
                if (rb != null)
                    rb.localRotation = _rightFingerBindRots[i];

                Transform lb = _leftFingerBones[i];
                if (lb != null)
                    lb.localRotation = _leftFingerBindRots[i];
            }
        }

        private void InitializeCachesIfNeeded()
        {
            if (_initialized)
                return;

            _initialized = true;

            if (_rigBuilder == null)
                _rigBuilder = GetComponent<RigBuilder>();
            if (_ikRig == null)
                _ikRig = GetComponentInChildren<Rig>(true);

            _rightHandOffsetRot = Quaternion.Euler(_rightHandEulerOffset);
            _leftHandOffsetRot = Quaternion.Euler(_leftHandEulerOffset);

            if (_rightElbowHint != null)
                _defaultRightElbowHintLocalPos = _rightElbowHint.localPosition;
            if (_leftElbowHint != null)
                _defaultLeftElbowHintLocalPos = _leftElbowHint.localPosition;

            ResolveAndCacheFingerBones();

            _cachedRenderers = GetComponentsInChildren<Renderer>(true);
            CoopWeaponViewModelRig.ApplyViewModelLayerRecursive(gameObject);

            if (_cachedRenderers != null)
            {
                for (int i = 0; i < _cachedRenderers.Length; i++)
                {
                    Renderer r = _cachedRenderers[i];
                    if (r == null)
                        continue;

                    r.shadowCastingMode = ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.allowOcclusionWhenDynamic = false;
                    if (r is SkinnedMeshRenderer smr)
                        smr.updateWhenOffscreen = true;
                }
            }

#if LS_HAS_NGO
            _cachedNetworkObject = GetComponentInParent<NetworkObject>();
            _networkObjectChecked = true;
#endif
        }

        private void ResolveAndCacheFingerBones()
        {
            if (_rightFingers.Index1 == null)
            {
                Transform wristR = _rightArmIk != null ? _rightArmIk.data.tip : FindChildByNameRecursive(transform, "wrist.r");
                _rightFingers = CollectHandFingerBones(wristR, ".r");
            }
            if (_leftFingers.Index1 == null)
            {
                Transform wristL = _leftArmIk != null ? _leftArmIk.data.tip : FindChildByNameRecursive(transform, "wrist.l");
                _leftFingers = CollectHandFingerBones(wristL, ".l");
            }

            PopulateBoneArray(_rightFingers, _rightFingerBones);
            PopulateBoneArray(_leftFingers, _leftFingerBones);

            int count = 0;
            for (int i = 0; i < FingersPerHandBoneCount; i++)
            {
                Transform rb = _rightFingerBones[i];
                if (rb != null)
                {
                    if (!_fingerBindCaptured)
                        _rightFingerBindRots[i] = rb.localRotation;
                    count++;
                }
                else if (!_fingerBindCaptured)
                {
                    _rightFingerBindRots[i] = Quaternion.identity;
                }

                Transform lb = _leftFingerBones[i];
                if (lb != null)
                {
                    if (!_fingerBindCaptured)
                        _leftFingerBindRots[i] = lb.localRotation;
                    count++;
                }
                else if (!_fingerBindCaptured)
                {
                    _leftFingerBindRots[i] = Quaternion.identity;
                }
            }

            _cachedFingerBoneCount = count;
            _fingerBindCaptured = true;
        }

        public static HandFingerBones CollectHandFingerBones(Transform wrist, string suffix)
        {
            if (wrist == null)
                return default;

            return new HandFingerBones
            {
                Index1 = FindChildByNameRecursive(wrist, "finger_index1" + suffix),
                Index2 = FindChildByNameRecursive(wrist, "finger_index2" + suffix),
                Index3 = FindChildByNameRecursive(wrist, "finger_index3" + suffix),
                Middle1 = FindChildByNameRecursive(wrist, "finger_middle1" + suffix),
                Middle2 = FindChildByNameRecursive(wrist, "finger_middle2" + suffix),
                Middle3 = FindChildByNameRecursive(wrist, "finger_middle3" + suffix),
                Ring1 = FindChildByNameRecursive(wrist, "finger_ring1" + suffix),
                Ring2 = FindChildByNameRecursive(wrist, "finger_ring2" + suffix),
                Ring3 = FindChildByNameRecursive(wrist, "finger_ring3" + suffix),
                Pinky1 = FindChildByNameRecursive(wrist, "finger_pinky1" + suffix),
                Pinky2 = FindChildByNameRecursive(wrist, "finger_pinky2" + suffix),
                Pinky3 = FindChildByNameRecursive(wrist, "finger_pinky3" + suffix),
                Thumb1 = FindChildByNameRecursive(wrist, "finger_thumb1" + suffix),
                Thumb2 = FindChildByNameRecursive(wrist, "finger_thumb2" + suffix),
                Thumb3 = FindChildByNameRecursive(wrist, "finger_thumb3" + suffix),
            };
        }

        private static void PopulateBoneArray(in HandFingerBones src, Transform[] dst)
        {
            dst[0] = src.Index1;
            dst[1] = src.Index2;
            dst[2] = src.Index3;
            dst[3] = src.Middle1;
            dst[4] = src.Middle2;
            dst[5] = src.Middle3;
            dst[6] = src.Ring1;
            dst[7] = src.Ring2;
            dst[8] = src.Ring3;
            dst[9] = src.Pinky1;
            dst[10] = src.Pinky2;
            dst[11] = src.Pinky3;
            dst[12] = src.Thumb1;
            dst[13] = src.Thumb2;
            dst[14] = src.Thumb3;
        }

        private static void ApplyHandOffsets(Transform[] bones, Quaternion[] bindRots, Quaternion[] offsets)
        {
            for (int i = 0; i < FingersPerHandBoneCount; i++)
            {
                Transform b = bones[i];
                if (b != null)
                    b.localRotation = bindRots[i] * offsets[i];
            }
        }

        private static void ApplyBlendedHandOffsets(
            Transform[] bones,
            Quaternion[] bindRots,
            Quaternion[] fromOffsets,
            Quaternion[] toOffsets,
            float blend01)
        {
            for (int i = 0; i < FingersPerHandBoneCount; i++)
            {
                Transform b = bones[i];
                if (b != null)
                {
                    Quaternion blended = Quaternion.Slerp(fromOffsets[i], toOffsets[i], blend01);
                    b.localRotation = bindRots[i] * blended;
                }
            }
        }

        private static Quaternion[] GetRightHandOffsets(WeaponGripPoseType pose)
        {
            switch (pose)
            {
                case WeaponGripPoseType.PistolTwoHanded:
                    return RightPistolOffsets;
                case WeaponGripPoseType.MeleeOneHanded:
                    return RightMeleeOffsets;
                default:
                    return RightRifleOffsets;
            }
        }

        private static Quaternion[] GetLeftHandOffsets(WeaponGripPoseType pose)
        {
            switch (pose)
            {
                case WeaponGripPoseType.PistolTwoHanded:
                    return LeftPistolTwoHandedOffsets;
                case WeaponGripPoseType.ShotgunPump:
                    return LeftShotgunPumpOffsets;
                case WeaponGripPoseType.MeleeOneHanded:
                    return LeftReloadPinchOffsets;
                default:
                    return LeftRifleCClampOffsets;
            }
        }

        private static Quaternion[] BuildHandOffsets(
            float signZ,
            Vector3 index, float index2, float index3,
            Vector3 middle, float middle2, float middle3,
            Vector3 ring, float ring2, float ring3,
            Vector3 pinky, float pinky2, float pinky3,
            Vector3 thumb1, Vector3 thumb2, Vector3 thumb3)
        {
            return new[]
            {
                Quaternion.Euler(index.x, index.y, index.z * signZ),
                Quaternion.Euler(0f, 0f, index2 * signZ),
                Quaternion.Euler(0f, 0f, index3 * signZ),
                Quaternion.Euler(middle.x, middle.y, middle.z * signZ),
                Quaternion.Euler(0f, 0f, middle2 * signZ),
                Quaternion.Euler(0f, 0f, middle3 * signZ),
                Quaternion.Euler(ring.x, ring.y, ring.z * signZ),
                Quaternion.Euler(0f, 0f, ring2 * signZ),
                Quaternion.Euler(0f, 0f, ring3 * signZ),
                Quaternion.Euler(pinky.x, pinky.y, pinky.z * signZ),
                Quaternion.Euler(0f, 0f, pinky2 * signZ),
                Quaternion.Euler(0f, 0f, pinky3 * signZ),
                Quaternion.Euler(thumb1),
                Quaternion.Euler(thumb2),
                Quaternion.Euler(thumb3),
            };
        }

        private static Transform FindChildByNameRecursive(Transform parent, string exactName)
        {
            if (parent == null)
                return null;
            if (parent.name == exactName)
                return parent;

            int count = parent.childCount;
            for (int i = 0; i < count; i++)
            {
                Transform found = FindChildByNameRecursive(parent.GetChild(i), exactName);
                if (found != null)
                    return found;
            }
            return null;
        }
    }
}
