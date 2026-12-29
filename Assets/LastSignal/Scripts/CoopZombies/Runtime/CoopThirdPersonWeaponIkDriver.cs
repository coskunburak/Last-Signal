using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Tactical Third-Person weapon socket, upper-body aim pitch distribution (30% Spine / 40% UpperChest / 30% Head),
    /// and two-handed Left-Hand support IK driver.
    /// Caches all Humanoid bone transforms and pre-warms world weapon instances for 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(65)]
    public sealed class CoopThirdPersonWeaponIkDriver : MonoBehaviour
    {
        private const int DefaultWorldLayer = 0;
        private const int PoolSlotCount = CoopWeaponIndexMap.WeaponCount + 1;
        private const int CrowbarSlotIndex = CoopWeaponIndexMap.WeaponCount;

        private static readonly List<Collider> _colliderScratch = new List<Collider>(8);
        private static readonly List<Light> _lightScratch = new List<Light>(4);
        private static readonly List<AudioSource> _audioScratch = new List<AudioSource>(4);
        private static readonly List<Renderer> _rendererScratch = new List<Renderer>(8);
        private static readonly List<Transform> _transformScratch = new List<Transform>(32);

        [Header("Character Rig Bindings")]
        [SerializeField] private Animator _animator;
        [SerializeField] private Transform _rightHandWeaponSocket;
        [SerializeField] private Vector3 _leftHandGripRotationOffsetEuler = new Vector3(0f, 0f, -90f);

        [Header("S-CHAR-06.1 Tactical High-Ready Aim Pose")]
        [SerializeField] private float _standingShoulderHeight = 1.42f;
        [SerializeField] private float _crouchShoulderHeight = 0.98f;
        [SerializeField] private float _aimForwardReachMeters = 0.46f;
        [SerializeField] private float _aimRightShoulderOffset = 0.14f;
        [SerializeField] private float _maxAimPitchDeg = 75f;
        [SerializeField] private float _pitchSpringRate = 16f;
        [SerializeField] private bool _enableHighReadyElevation = true;

        private Transform _spineBone;
        private Transform _upperChestBone;
        private Transform _headBone;
        private Transform _rightUpperArmBone;
        private Transform _rightLowerArmBone;
        private Transform _rightHandBone;
        private Transform _leftUpperArmBone;
        private Transform _leftLowerArmBone;
        private Transform _leftHandBone;
        private bool _bonesCached;

        private Transform _weaponPoolRoot;
        private readonly GameObject[] _pooledWeaponInstances = new GameObject[PoolSlotCount];
        private readonly WeaponSocketAuthoring[] _pooledWeaponSockets = new WeaponSocketAuthoring[PoolSlotCount];
        private readonly Transform[] _pooledSupportGrips = new Transform[PoolSlotCount];
        private readonly Transform[] _pooledWeaponMuzzles = new Transform[PoolSlotCount];
        private readonly Renderer[][] _pooledWeaponRenderers = new Renderer[PoolSlotCount][];

        private Material _runtimeFallbackWeaponMat;
        private int _activeSlotIndex = -1;
        private WeaponId _activeWeaponId;
        private GameObject _activeWeaponInstance;
        private WeaponSocketAuthoring _activeWeaponSockets;
        private Transform _activeSupportGrip;
        private Transform _activeWeaponMuzzle;
        private Renderer[] _activeWeaponRenderers = Array.Empty<Renderer>();

        private ThirdPersonPostureSnapshot _currentSnapshot;
        private CoopTacticalAnimationRigDriver _tacticalRigDriver;
        private float _smoothedAimPitchDeg;
        private bool _hasSmoothedAimPitch;

        public Animator Animator => _animator;
        public CoopTacticalAnimationRigDriver TacticalRigDriver => _tacticalRigDriver;
        public Transform SpineBone => _spineBone;
        public Transform UpperChestBone => _upperChestBone;
        public Transform HeadBone => _headBone;
        public Transform RightUpperArmBone => _rightUpperArmBone;
        public Transform RightLowerArmBone => _rightLowerArmBone;
        public Transform RightHandBone => _rightHandBone;
        public Transform LeftUpperArmBone => _leftUpperArmBone;
        public Transform LeftLowerArmBone => _leftLowerArmBone;
        public Transform LeftHandBone => _leftHandBone;
        public Transform RightHandWeaponSocket => _tacticalRigDriver != null && _tacticalRigDriver.WeaponAimPivot != null
            ? _tacticalRigDriver.WeaponAimPivot
            : _rightHandWeaponSocket;
        public WeaponId ActiveWeaponId => _tacticalRigDriver != null ? _tacticalRigDriver.ActiveWeaponId : _activeWeaponId;
        public GameObject ActiveWeaponInstance => _tacticalRigDriver != null ? _tacticalRigDriver.ActiveWeaponInstance : _activeWeaponInstance;
        public WeaponSocketAuthoring ActiveWeaponSockets => _activeWeaponSockets;
        public Transform ActiveSupportGrip => _tacticalRigDriver != null && _tacticalRigDriver.ActiveWeaponProfile != null
            ? _tacticalRigDriver.ActiveWeaponProfile.Grip_L
            : _activeSupportGrip;
        public Transform ActiveWeaponMuzzle => _tacticalRigDriver != null ? _tacticalRigDriver.ActiveWeaponMuzzle : _activeWeaponMuzzle;
        public Renderer[] ActiveWeaponRenderers => _tacticalRigDriver != null ? _tacticalRigDriver.ActiveWeaponRenderers : _activeWeaponRenderers;
        public ThirdPersonPostureSnapshot CurrentPosture => _currentSnapshot;
        public TacticalAimPoseConfig AimPoseConfig => new TacticalAimPoseConfig(
            0.30f, 0.40f, 0.30f,
            _maxAimPitchDeg,
            _standingShoulderHeight,
            _crouchShoulderHeight,
            _aimForwardReachMeters,
            _aimRightShoulderOffset);
        public Vector3 CurrentHighReadyTargetWorldPos { get; private set; }
        public bool IsHighReadyActive { get; private set; }
        public float CurrentAppliedSpinePitchDeg { get; private set; }
        public float CurrentAppliedUpperChestPitchDeg { get; private set; }
        public float CurrentAppliedHeadPitchDeg { get; private set; }
        public float CurrentLeftHandIkWeight => _tacticalRigDriver != null
            ? _tacticalRigDriver.CurrentLeftHandIkWeight
            : _currentLeftHandIkWeight;
        private float _currentLeftHandIkWeight;

        private void Awake()
        {
            if (_animator == null && !TryGetComponent(out _animator))
                _animator = GetComponentInChildren<Animator>(true);
            if (_animator != null && !_bonesCached)
                BindCharacterRig(_animator, _rightHandWeaponSocket);
        }

        private void OnDisable()
        {
            ResetDriver();
        }

        private void OnDestroy()
        {
            ResetDriver();

            for (int i = 0; i < _pooledWeaponInstances.Length; i++)
            {
                if (_pooledWeaponInstances[i] != null)
                {
                    DestroyEditOrPlay(_pooledWeaponInstances[i]);
                    _pooledWeaponInstances[i] = null;
                    _pooledWeaponSockets[i] = null;
                    _pooledSupportGrips[i] = null;
                    _pooledWeaponMuzzles[i] = null;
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

        private void LateUpdate()
        {
            ApplyPostureLateUpdateImmediate();
        }

        public void SetTacticalRigDriver(CoopTacticalAnimationRigDriver tacticalRigDriver)
        {
            _tacticalRigDriver = tacticalRigDriver;
        }

        /// <summary>
        /// Caches Humanoid spine/chest/head/hand transforms and resolves the RightHand world weapon socket once.
        /// </summary>
        public void BindCharacterRig(Animator animator, Transform rightHandSocketOverride = null)
        {
            if (animator != null)
            {
                _animator = animator;
            }
            else if (!TryGetComponent(out _animator))
            {
                _animator = GetComponentInChildren<Animator>(true);
            }

            if (_animator != null && _animator.isHuman)
            {
                _spineBone = _animator.GetBoneTransform(HumanBodyBones.Spine);
                _upperChestBone = _animator.GetBoneTransform(HumanBodyBones.UpperChest)
                    ?? _animator.GetBoneTransform(HumanBodyBones.Chest);
                _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
                _rightUpperArmBone = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _rightLowerArmBone = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _rightHandBone = _animator.GetBoneTransform(HumanBodyBones.RightHand);
                _leftUpperArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _leftLowerArmBone = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                _leftHandBone = _animator.GetBoneTransform(HumanBodyBones.LeftHand);
            }
            else
            {
                _spineBone = null;
                _upperChestBone = null;
                _headBone = null;
                _rightUpperArmBone = null;
                _rightLowerArmBone = null;
                _rightHandBone = null;
                _leftUpperArmBone = null;
                _leftLowerArmBone = null;
                _leftHandBone = null;
            }

            ResolveRightHandSocket(rightHandSocketOverride);
            EnsureWeaponPoolRoot();
            _bonesCached = true;
        }

        /// <summary>
        /// Mounts a world-space weapon visual onto the RigBuilder WeaponAimPivot (or fallback pool) with 0 B/frame steady-state GC.
        /// </summary>
        public GameObject EquipWorldWeapon(WeaponId weaponId, CoopPolygonThemeCatalog catalog)
        {
            if (_tacticalRigDriver != null)
                return _tacticalRigDriver.EquipWorldWeapon(weaponId, catalog);

            if (!_bonesCached)
                BindCharacterRig(_animator, _rightHandWeaponSocket);

            EnsureWeaponPoolRoot();

            int slotIndex = ResolvePoolSlot(weaponId);
            if (_activeSlotIndex == slotIndex && _activeWeaponInstance != null)
                return _activeWeaponInstance;

            StowActiveWeaponToPool();

            GameObject weaponGo = _pooledWeaponInstances[slotIndex];
            if (weaponGo == null)
            {
                weaponGo = InstantiateOrCreateWorldWeapon(weaponId, catalog);
                _pooledWeaponInstances[slotIndex] = weaponGo;
                _pooledWeaponSockets[slotIndex] = weaponGo.GetComponent<WeaponSocketAuthoring>();
                _pooledSupportGrips[slotIndex] = ResolveOrCreateSupportGrip(weaponGo, _pooledWeaponSockets[slotIndex], weaponId);
                _pooledWeaponMuzzles[slotIndex] = ResolveOrCreateMuzzleSocket(weaponGo, _pooledWeaponSockets[slotIndex], weaponId);

                _rendererScratch.Clear();
                weaponGo.GetComponentsInChildren(true, _rendererScratch);
                _pooledWeaponRenderers[slotIndex] = _rendererScratch.ToArray();
                _rendererScratch.Clear();
            }

            WeaponSocketAuthoring sockets = _pooledWeaponSockets[slotIndex];
            MountWeaponToRightHandSocket(weaponGo, sockets);

            _activeSlotIndex = slotIndex;
            _activeWeaponId = weaponId;
            _activeWeaponInstance = weaponGo;
            _activeWeaponSockets = sockets;
            _activeSupportGrip = _pooledSupportGrips[slotIndex];
            _activeWeaponMuzzle = _pooledWeaponMuzzles[slotIndex];
            _activeWeaponRenderers = _pooledWeaponRenderers[slotIndex] ?? Array.Empty<Renderer>();

            if (!_activeWeaponInstance.activeSelf)
                _activeWeaponInstance.SetActive(true);

            return _activeWeaponInstance;
        }

        /// <summary>
        /// Updates the target posture snapshot forwarded to CoopTacticalAnimationRigDriver (0 B/frame).
        /// </summary>
        public void ApplyPosture(in ThirdPersonPostureSnapshot snapshot)
        {
            _currentSnapshot = snapshot;
            _tacticalRigDriver?.ApplyPosture(in snapshot);
        }

        /// <summary>
        /// Updates telemetry and ticks CoopTacticalAnimationRigDriver (ad-hoc C# bone Euler overrides retired in S-CHAR-07).
        /// </summary>
        public void ApplyPostureLateUpdateImmediate()
        {
            if (!_bonesCached && _animator != null)
                BindCharacterRig(_animator, _rightHandWeaponSocket);

            if (_tacticalRigDriver != null)
            {
                if (_tacticalRigDriver.LastTickFrame != Time.frameCount || _tacticalRigDriver.IsPostureDirty)
                    _tacticalRigDriver.TickRigImmediate(Time.deltaTime);
                TacticalRigKinematicsResult rigRes = _tacticalRigDriver.CurrentKinematics;
                CurrentAppliedSpinePitchDeg = rigRes.ClampedPitchDeg * TacticalRigKinematicsDomain.SpineAimWeight;
                CurrentAppliedUpperChestPitchDeg = rigRes.ClampedPitchDeg * TacticalRigKinematicsDomain.ChestAimWeight;
                CurrentAppliedHeadPitchDeg = rigRes.ClampedPitchDeg * TacticalRigKinematicsDomain.HeadAimWeight;
                _currentLeftHandIkWeight = _tacticalRigDriver.CurrentLeftHandIkWeight;
                CurrentHighReadyTargetWorldPos = _tacticalRigDriver.WeaponAimPivot != null
                    ? _tacticalRigDriver.WeaponAimPivot.position
                    : Vector3.zero;
                IsHighReadyActive = _tacticalRigDriver.ActiveWeaponInstance != null;
                return;
            }

            float targetPitch = _currentSnapshot.TotalAimPitchDeg;
            float dt = Time.deltaTime;
            if (!_hasSmoothedAimPitch || dt <= 0f || _pitchSpringRate <= 0f)
            {
                _smoothedAimPitchDeg = targetPitch;
                _hasSmoothedAimPitch = true;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-_pitchSpringRate * Mathf.Min(dt, 0.05f));
                _smoothedAimPitchDeg = Mathf.Lerp(_smoothedAimPitchDeg, targetPitch, alpha);
            }

            float clampedPitch = TacticalRigKinematicsDomain.ClampPitchDeg(_smoothedAimPitchDeg);
            CurrentAppliedSpinePitchDeg = clampedPitch * TacticalRigKinematicsDomain.SpineAimWeight;
            CurrentAppliedUpperChestPitchDeg = clampedPitch * TacticalRigKinematicsDomain.ChestAimWeight;
            CurrentAppliedHeadPitchDeg = clampedPitch * TacticalRigKinematicsDomain.HeadAimWeight;
            IsHighReadyActive = _enableHighReadyElevation && _activeWeaponInstance != null;
            _currentLeftHandIkWeight = _activeSupportGrip != null ? Mathf.Clamp01(_currentSnapshot.LeftHandIkWeight) : 0f;
        }

        /// <summary>
        /// Resets active posture weights and stows any mounted world weapon back into the pool.
        /// </summary>
        public void ResetDriver()
        {
            _currentSnapshot = default;
            _smoothedAimPitchDeg = 0f;
            _hasSmoothedAimPitch = false;
            IsHighReadyActive = false;
            CurrentHighReadyTargetWorldPos = Vector3.zero;
            CurrentAppliedSpinePitchDeg = 0f;
            CurrentAppliedUpperChestPitchDeg = 0f;
            CurrentAppliedHeadPitchDeg = 0f;
            _currentLeftHandIkWeight = 0f;

            _tacticalRigDriver?.ResetRigState();
            StowActiveWeaponToPool();
        }

        private void ResolveRightHandSocket(Transform rightHandSocketOverride)
        {
            if (rightHandSocketOverride != null)
            {
                _rightHandWeaponSocket = rightHandSocketOverride;
                return;
            }

            if (_rightHandWeaponSocket != null)
                return;

            if (_rightHandBone != null)
            {
                Transform existingMount = _rightHandBone.Find("RightHandWeaponMount")
                    ?? _rightHandBone.Find("RightHandWeaponSocket");
                if (existingMount != null)
                {
                    _rightHandWeaponSocket = existingMount;
                    return;
                }

                var socketGo = new GameObject("RightHandWeaponSocket");
                socketGo.layer = DefaultWorldLayer;
                socketGo.transform.SetParent(_rightHandBone, false);
                socketGo.transform.localPosition = Vector3.zero;
                socketGo.transform.localRotation = Quaternion.identity;
                _rightHandWeaponSocket = socketGo.transform;
                return;
            }

            var fallbackSocketGo = new GameObject("RightHandWeaponSocket");
            fallbackSocketGo.layer = DefaultWorldLayer;
            fallbackSocketGo.transform.SetParent(transform, false);
            fallbackSocketGo.transform.localPosition = new Vector3(0.22f, 1.25f, 0.30f);
            fallbackSocketGo.transform.localRotation = Quaternion.identity;
            _rightHandWeaponSocket = fallbackSocketGo.transform;
        }

        private void EnsureWeaponPoolRoot()
        {
            if (_weaponPoolRoot != null)
                return;

            var poolGo = new GameObject("ThirdPersonWorldWeaponPool");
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
            _activeWeaponSockets = null;
            _activeSupportGrip = null;
            _activeWeaponMuzzle = null;
            _activeWeaponRenderers = Array.Empty<Renderer>();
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
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Unlit");
                    if (lit != null)
                    {
                        _runtimeFallbackWeaponMat = new Material(lit);
                        _runtimeFallbackWeaponMat.SetColor("_BaseColor", new Color(0.20f, 0.22f, 0.25f, 1f));
                    }
                }
            }

            bool isSidearm = string.Equals(weaponId.Value, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId.Value, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId.Value, "wpn_compact_45", StringComparison.OrdinalIgnoreCase);

            GameObject receiver = GameObject.CreatePrimitive(PrimitiveType.Cube);
            receiver.name = "Receiver";
            DestroyEditOrPlay(receiver.GetComponent<Collider>());
            receiver.transform.SetParent(root.transform, false);
            receiver.transform.localScale = isSidearm
                ? new Vector3(0.05f, 0.08f, 0.22f)
                : new Vector3(0.065f, 0.09f, 0.46f);
            if (_runtimeFallbackWeaponMat != null)
                receiver.GetComponent<Renderer>().sharedMaterial = _runtimeFallbackWeaponMat;

            var sockets = root.AddComponent<WeaponSocketAuthoring>();
            var rightGrip = new GameObject("RightHandGrip").transform;
            rightGrip.SetParent(root.transform, false);
            rightGrip.localPosition = Vector3.zero;
            sockets.RightHandGrip = rightGrip;

            var leftGrip = new GameObject("LeftHandGrip").transform;
            leftGrip.SetParent(root.transform, false);
            leftGrip.localPosition = isSidearm
                ? new Vector3(0f, -0.03f, 0.04f)
                : new Vector3(0f, -0.02f, 0.24f);
            sockets.LeftHandGrip = leftGrip;

            return root;
        }

        private void SanitizeWorldWeaponHierarchy(GameObject weaponGo)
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

            // Remote/3P world weapons must never duplicate local-only strobe lights or 1P audio sources.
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

            CoopWeaponViewModelRig vmRig = weaponGo.GetComponent<CoopWeaponViewModelRig>();
            if (vmRig != null)
                vmRig.enabled = false;
        }

        private static Transform ResolveOrCreateSupportGrip(
            GameObject weaponGo,
            WeaponSocketAuthoring sockets,
            WeaponId weaponId)
        {
            if (sockets != null && sockets.LeftHandGrip != null)
                return sockets.LeftHandGrip;

            bool isMelee = string.Equals(weaponId.Value, "wpn_crowbar_melee", StringComparison.OrdinalIgnoreCase);
            if (isMelee)
                return null;

            bool isSidearm = string.Equals(weaponId.Value, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId.Value, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId.Value, "wpn_compact_45", StringComparison.OrdinalIgnoreCase);

            var anchor = new GameObject("SupportGripAnchor").transform;
            anchor.gameObject.layer = DefaultWorldLayer;
            anchor.SetParent(weaponGo.transform, false);
            anchor.localPosition = isSidearm
                ? new Vector3(0f, -0.03f, 0.04f)
                : new Vector3(0f, -0.02f, 0.24f);
            anchor.localRotation = Quaternion.identity;
            return anchor;
        }

        private static Transform ResolveOrCreateMuzzleSocket(
            GameObject weaponGo,
            WeaponSocketAuthoring sockets,
            WeaponId weaponId)
        {
            if (sockets != null && sockets.Muzzle != null)
                return sockets.Muzzle;

            Transform existing = weaponGo.transform.Find("MuzzleSocket") ?? weaponGo.transform.Find("Muzzle");
            if (existing != null)
                return existing;

            bool isSidearm = string.Equals(weaponId.Value, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId.Value, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId.Value, "wpn_compact_45", StringComparison.OrdinalIgnoreCase);

            var muzzle = new GameObject("TpMuzzleSocket").transform;
            muzzle.gameObject.layer = DefaultWorldLayer;
            muzzle.SetParent(weaponGo.transform, false);
            muzzle.localPosition = isSidearm
                ? new Vector3(0f, 0.02f, 0.22f)
                : new Vector3(0f, 0.02f, 0.48f);
            muzzle.localRotation = Quaternion.identity;
            return muzzle;
        }

        private void MountWeaponToRightHandSocket(GameObject weaponGo, WeaponSocketAuthoring sockets)
        {
            if (_rightHandWeaponSocket == null)
                return;

            Transform weaponTr = weaponGo.transform;
            weaponTr.SetParent(_rightHandWeaponSocket, false);
            weaponTr.localRotation = Quaternion.identity;

            if (sockets != null && sockets.RightHandGrip != null)
            {
                Vector3 gripLocal = weaponTr.InverseTransformPoint(sockets.RightHandGrip.position);
                weaponTr.localPosition = -gripLocal;
            }
            else
            {
                weaponTr.localPosition = Vector3.zero;
            }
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
