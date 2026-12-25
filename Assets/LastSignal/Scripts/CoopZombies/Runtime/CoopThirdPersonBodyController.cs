using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.Rendering;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
#if LS_HAS_NGO
    /// <summary>
    /// NGO 2.x INetworkSerializable wrapper around <see cref="QuantizedThirdPersonPosture"/> (4 bytes on the wire).
    /// </summary>
    public struct ThirdPersonPostureNetPayload : INetworkSerializable, IEquatable<ThirdPersonPostureNetPayload>
    {
        public const int WireSizeBytes = QuantizedThirdPersonPosture.WireSizeBytes;

        public sbyte MoveXQuant;
        public sbyte MoveYQuant;
        public sbyte AimPitchQuant;
        public byte StanceFlags;

        public static ThirdPersonPostureNetPayload FromDomain(in QuantizedThirdPersonPosture domain)
        {
            return new ThirdPersonPostureNetPayload
            {
                MoveXQuant = domain.MoveXQuant,
                MoveYQuant = domain.MoveYQuant,
                AimPitchQuant = domain.AimPitchQuant,
                StanceFlags = domain.StanceFlags
            };
        }

        public QuantizedThirdPersonPosture ToDomain()
        {
            return new QuantizedThirdPersonPosture(MoveXQuant, MoveYQuant, AimPitchQuant, StanceFlags);
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref MoveXQuant);
            serializer.SerializeValue(ref MoveYQuant);
            serializer.SerializeValue(ref AimPitchQuant);
            serializer.SerializeValue(ref StanceFlags);
        }

        public bool Equals(ThirdPersonPostureNetPayload other)
        {
            return MoveXQuant == other.MoveXQuant
                && MoveYQuant == other.MoveYQuant
                && AimPitchQuant == other.AimPitchQuant
                && StanceFlags == other.StanceFlags;
        }

        public override bool Equals(object obj)
        {
            return obj is ThirdPersonPostureNetPayload other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MoveXQuant.GetHashCode();
                hash = (hash * 397) ^ MoveYQuant.GetHashCode();
                hash = (hash * 397) ^ AimPitchQuant.GetHashCode();
                hash = (hash * 397) ^ StanceFlags.GetHashCode();
                return hash;
            }
        }
    }
#endif

    /// <summary>
    /// Dual-Rig Full-Body 3D Character Controller:
    /// - Resolves Synty POLYGON Humanoid prefab strictly via CoopPolygonThemeCatalog (D-001)
    /// - Grounds 3P body cleanly at ThirdPersonBodyRoot (localPosition.y = 0)
    /// - Enforces IsOwner ShadowsOnly + 1P ViewModel Off vs !IsOwner On + 1P ViewModel disabled
    /// - Drives pre-hashed Animator locomotion/crouch/downed parameters and CoopThirdPersonWeaponIkDriver
    /// - Replicates 4-byte quantized posture over NGO 2.x within <= 80 KB/s with 0 B/frame steady-state GC.
    /// </summary>
    [DefaultExecutionOrder(55)]
#if LS_HAS_NGO
    public sealed class CoopThirdPersonBodyController : NetworkBehaviour
#else
    public sealed class CoopThirdPersonBodyController : MonoBehaviour
#endif
    {
        public const int DefaultWorldLayer = 0;

        private static readonly int HashMoveX = Animator.StringToHash("MoveX");
        private static readonly int HashMoveY = Animator.StringToHash("MoveY");
        private static readonly int HashMoveSpeed = Animator.StringToHash("MoveSpeed");
        private static readonly int HashCrouch = Animator.StringToHash("Crouch");
        private static readonly int HashIsCrouching = Animator.StringToHash("IsCrouching");
        private static readonly int HashIsSprinting = Animator.StringToHash("IsSprinting");
        private static readonly int HashIsAds = Animator.StringToHash("IsAds");
        private static readonly int HashDowned = Animator.StringToHash("Downed");
        private static readonly int HashIsDowned = Animator.StringToHash("IsDowned");
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashAimPitch = Animator.StringToHash("AimPitch");
        private static readonly int HashWeaponArchetype = Animator.StringToHash("WeaponArchetype");
        private static readonly int HashTrigFire = Animator.StringToHash("TrigFire");
        private static readonly int HashTrigReload = Animator.StringToHash("TrigReload");
        private static readonly int HashTrigMelee = Animator.StringToHash("TrigMelee");

        private static readonly List<Collider> _colliderScratch = new List<Collider>(8);
        private static readonly List<Transform> _transformScratch = new List<Transform>(64);
        private static readonly List<Renderer> _rendererScratch = new List<Renderer>(16);

        [Header("D-001 Theme Catalog & Rig Roots")]
        [SerializeField] private CoopPolygonThemeCatalog _themeCatalog;
        [SerializeField] private Transform _thirdPersonBodyRoot;
        [SerializeField] private Transform _firstPersonViewModelRoot;
        [SerializeField] private CoopFirstPersonViewModelRig _firstPersonArmsRig;
        [SerializeField] private CoopViewModelCameraSetup _viewModelCameraSetup;
        [SerializeField] private CoopViewModelCameraRig _viewModelCameraRig;

        [Header("Dual-Rig Visibility & Debug Inspection")]
        [SerializeField] private Camera _localFirstPersonCamera;
        [SerializeField] private bool _forceVisibleInLocalView;
        [SerializeField, Range(5f, 30f)] private float _maxNetSendRateHz = 20f;

#if LS_HAS_NGO
        private readonly NetworkVariable<ThirdPersonPostureNetPayload> _netPosture =
            new NetworkVariable<ThirdPersonPostureNetPayload>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Owner);

        private readonly NetworkVariable<byte> _netEquippedWeaponIndex =
            new NetworkVariable<byte>(
                0,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Owner);
#endif

        private CoopDualRigFlashlightRouter _cachedFlashlightRouter;

        private GameObject _spawnedBodyInstance;
        private Animator _bodyAnimator;
        private CoopTacticalAnimationRigDriver _tacticalRigDriver;
        private CoopThirdPersonWeaponIkDriver _weaponIkDriver;
        private CoopThirdPersonRigController _legacyRigController;
        private Renderer[] _cachedBodyRenderers = Array.Empty<Renderer>();
        private Renderer[] _cachedFpViewModelRenderers = Array.Empty<Renderer>();
        private Material _runtimeFallbackBodyMat;

        private bool _hasMoveX;
        private bool _hasMoveY;
        private bool _hasMoveSpeed;
        private bool _hasCrouchFloat;
        private bool _hasCrouchBool;
        private bool _hasIsCrouching;
        private bool _hasIsSprinting;
        private bool _hasIsAds;
        private bool _hasDownedBool;
        private bool _hasIsDowned;
        private bool _hasIsGrounded;
        private bool _hasAimPitch;
        private bool _hasWeaponArchetype;
        private bool _hasTrigFire;
        private bool _hasTrigReload;
        private bool _hasTrigMelee;

        private ThirdPersonPostureState _postureState;
        private ThirdPersonPostureSnapshot _currentSnapshot;
        private QuantizedThirdPersonPosture _lastSentPacked;
        private QuantizedThirdPersonPosture _latestRemotePacked;
        private bool _hasRemotePosture;
        private bool _isLocalOwner = true;
        private bool _isSpectating;
        private bool _externalDualRigVisibilityManaged;
        private bool _temporarilyVisibleForCamera;
        private bool _isRenderPipelineSubscribed;
        private Action<ScriptableRenderContext, Camera> _onBeginCameraRendering;
        private Action<ScriptableRenderContext, Camera> _onEndCameraRendering;
        private bool _isNetSubscribed;
        private float _sendAccumulatorSeconds;
        private int _lastRemoteStepFrame = -1;

        public Transform ThirdPersonBodyRoot => _thirdPersonBodyRoot;
        public GameObject SpawnedBodyInstance => _spawnedBodyInstance;
        public Animator BodyAnimator => _bodyAnimator;
        public CoopTacticalAnimationRigDriver TacticalRigDriver => _tacticalRigDriver;
        public CoopThirdPersonWeaponIkDriver WeaponIkDriver => _weaponIkDriver;
        public CoopThirdPersonRigController LegacyRigController => _legacyRigController;
        public Renderer[] CachedBodyRenderers => _cachedBodyRenderers;
        public Renderer[] CachedFirstPersonRenderers => _cachedFpViewModelRenderers;
        public ThirdPersonPostureSnapshot CurrentSnapshot => _currentSnapshot;
        public bool IsLocalOwner => _isLocalOwner;
        public Camera LocalFirstPersonCamera => _localFirstPersonCamera;
        public WeaponId ActiveWeaponId => _tacticalRigDriver != null
            ? _tacticalRigDriver.ActiveWeaponId
            : (_weaponIkDriver != null ? _weaponIkDriver.ActiveWeaponId : default);
        public GameObject ActiveWorldWeaponInstance => _tacticalRigDriver != null
            ? _tacticalRigDriver.ActiveWeaponInstance
            : (_weaponIkDriver != null ? _weaponIkDriver.ActiveWeaponInstance : null);
        public Transform ActiveWorldWeaponMuzzle => _tacticalRigDriver != null
            ? _tacticalRigDriver.ActiveWeaponMuzzle
            : (_weaponIkDriver != null ? _weaponIkDriver.ActiveWeaponMuzzle : null);
        public Transform ActiveWorldWeaponFlashlightSocket => _tacticalRigDriver != null
            ? _tacticalRigDriver.ActiveWeaponFlashlightSocket
            : ActiveWorldWeaponMuzzle;
        public bool ExternalDualRigVisibilityManaged => _externalDualRigVisibilityManaged;
        public long TotalNetworkWrites { get; private set; }
        public long EstimatedWireBytesSent { get; private set; }
        public bool IsNetSubscribed => _isNetSubscribed;

        public bool ForceVisibleInLocalView
        {
            get => _forceVisibleInLocalView;
            set
            {
                if (_forceVisibleInLocalView == value)
                    return;
                _forceVisibleInLocalView = value;
                ApplyBodyAndWeaponShadowMode(_isLocalOwner);
            }
        }

        public bool ShowFullBodyInLocalView
        {
            get => _forceVisibleInLocalView;
            set => ForceVisibleInLocalView = value;
        }

        public bool IsSpectating
        {
            get => _isSpectating;
            set
            {
                if (_isSpectating == value)
                    return;
                _isSpectating = value;
                ApplyBodyAndWeaponShadowMode(_isLocalOwner);
            }
        }

        private void Awake()
        {
            EnsureRenderPipelineDelegates();
            if (_cachedFlashlightRouter == null)
                TryGetComponent(out _cachedFlashlightRouter);
            _postureState.Reset();
            if (_thirdPersonBodyRoot != null && _spawnedBodyInstance == null && _thirdPersonBodyRoot.childCount > 0)
                BindExistingBody(_thirdPersonBodyRoot.GetChild(0).gameObject);
            RefreshFirstPersonViewModelRenderers(_firstPersonViewModelRoot, _firstPersonArmsRig);
        }

        private void OnEnable()
        {
            SubscribeRenderPipelineCallbacks();
        }

        private void OnValidate()
        {
            if (Application.isPlaying && _spawnedBodyInstance != null)
                ApplyBodyAndWeaponShadowMode(_isLocalOwner);
        }

        private void Update()
        {
            if (!_isLocalOwner && _hasRemotePosture && _lastRemoteStepFrame != Time.frameCount)
                StepRemoteSmoothing(Time.deltaTime);
        }

        private void OnDisable()
        {
            UnsubscribeRenderPipelineCallbacks();
            ResetPostureAndVisibility();
        }

#if LS_HAS_NGO
        public override void OnDestroy()
#else
        private void OnDestroy()
#endif
        {
            UnsubscribeRenderPipelineCallbacks();
            ResetPostureAndVisibility();

            if (_spawnedBodyInstance != null)
            {
                DestroyEditOrPlay(_spawnedBodyInstance);
                _spawnedBodyInstance = null;
            }

            if (_runtimeFallbackBodyMat != null)
            {
                DestroyEditOrPlay(_runtimeFallbackBodyMat);
                _runtimeFallbackBodyMat = null;
            }

            _cachedBodyRenderers = Array.Empty<Renderer>();
            _cachedFpViewModelRenderers = Array.Empty<Renderer>();
#if LS_HAS_NGO
            base.OnDestroy();
#endif
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (!_isNetSubscribed)
            {
                _netPosture.OnValueChanged += HandleNetPostureChanged;
                _netEquippedWeaponIndex.OnValueChanged += HandleNetEquippedWeaponChanged;
                _isNetSubscribed = true;
            }

            ApplyOwnershipVisibility(IsOwner);

            if (!IsOwner)
            {
                QuantizedThirdPersonPosture initial = _netPosture.Value.ToDomain();
                ApplyRemoteQuantizedPosture(in initial, 0f);
                EquipWorldWeapon(DecodeReplicatedWeaponIndex(_netEquippedWeaponIndex.Value));
                _cachedFlashlightRouter?.UpdateWeaponSockets(null, ActiveWorldWeaponFlashlightSocket);
            }
        }

        public override void OnNetworkDespawn()
        {
            UnsubscribeNetPosture();
            ResetPostureAndVisibility();
            base.OnNetworkDespawn();
        }

        private void HandleNetPostureChanged(ThirdPersonPostureNetPayload previousValue, ThirdPersonPostureNetPayload newValue)
        {
            if (IsOwner)
                return;

            QuantizedThirdPersonPosture incoming = newValue.ToDomain();
            ApplyRemoteQuantizedPosture(in incoming, 0f);
        }

        private void HandleNetEquippedWeaponChanged(byte previousValue, byte newValue)
        {
            if (IsOwner)
                return;

            EquipWorldWeapon(DecodeReplicatedWeaponIndex(newValue));
            _cachedFlashlightRouter?.UpdateWeaponSockets(null, ActiveWorldWeaponFlashlightSocket);
        }
#endif

        /// <summary>
        /// Spawns and binds the catalog-resolved Synty character under ThirdPersonBodyRoot (grounded at local y = 0).
        /// </summary>
        public bool InitializeBody(
            CoopPolygonThemeCatalog themeCatalog,
            Transform firstPersonViewModelRoot = null,
            CoopFirstPersonViewModelRig firstPersonArmsRig = null,
            CoopViewModelCameraSetup viewModelCameraSetup = null,
            CoopViewModelCameraRig viewModelCameraRig = null,
            Camera localFirstPersonCamera = null)
        {
            _themeCatalog = themeCatalog != null ? themeCatalog : _themeCatalog;
            if (firstPersonViewModelRoot != null)
                _firstPersonViewModelRoot = firstPersonViewModelRoot;
            if (firstPersonArmsRig != null)
                _firstPersonArmsRig = firstPersonArmsRig;
            if (viewModelCameraSetup != null)
                _viewModelCameraSetup = viewModelCameraSetup;
            if (viewModelCameraRig != null)
                _viewModelCameraRig = viewModelCameraRig;
            if (localFirstPersonCamera != null)
                _localFirstPersonCamera = localFirstPersonCamera;
            else if (_localFirstPersonCamera == null)
                _localFirstPersonCamera = _viewModelCameraSetup != null && _viewModelCameraSetup.BaseCamera != null
                    ? _viewModelCameraSetup.BaseCamera
                    : GetComponentInChildren<Camera>(true);

            EnsureBodyRootTransform();

            if (_spawnedBodyInstance == null)
            {
                GameObject bodyPrefab = _themeCatalog != null
                    ? (_themeCatalog.GetThirdPersonSurvivorPrefab() ?? _themeCatalog.GetPlayerSoldierBodyPrefab())
                    : null;
                if (bodyPrefab == null)
                    return false;

                _spawnedBodyInstance = Instantiate(bodyPrefab, _thirdPersonBodyRoot, false);
                _spawnedBodyInstance.name = bodyPrefab.name;
                BindExistingBody(_spawnedBodyInstance);
            }
            else
            {
                BindExistingBody(_spawnedBodyInstance);
            }

            RefreshFirstPersonViewModelRenderers(_firstPersonViewModelRoot, _firstPersonArmsRig);

            bool owner = EvaluateLocalOwnership();
            ApplyOwnershipVisibility(owner);
            return true;
        }

        private readonly List<Renderer> _extraFpRendererScratch = new List<Renderer>(8);

        /// <summary>
        /// Caches First-Person ViewModel renderers (arms + weapon) and enforces ShadowCastingMode.Off.
        /// </summary>
        public void RefreshFirstPersonViewModelRenderers(
            Transform firstPersonViewModelRoot,
            CoopFirstPersonViewModelRig firstPersonArmsRig = null,
            Transform extraFpArmsRoot = null)
        {
            if (firstPersonViewModelRoot != null)
                _firstPersonViewModelRoot = firstPersonViewModelRoot;
            if (firstPersonArmsRig != null)
                _firstPersonArmsRig = firstPersonArmsRig;

            _rendererScratch.Clear();
            if (_firstPersonViewModelRoot != null)
                _firstPersonViewModelRoot.GetComponentsInChildren(true, _rendererScratch);
            if (_firstPersonArmsRig != null)
            {
                Renderer[] armRenderers = _firstPersonArmsRig.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < armRenderers.Length; i++)
                {
                    Renderer r = armRenderers[i];
                    if (r != null && !_rendererScratch.Contains(r))
                        _rendererScratch.Add(r);
                }
            }

            if (extraFpArmsRoot != null && (_firstPersonArmsRig == null || extraFpArmsRoot != _firstPersonArmsRig.transform))
            {
                _extraFpRendererScratch.Clear();
                extraFpArmsRoot.GetComponentsInChildren(true, _extraFpRendererScratch);
                for (int i = 0; i < _extraFpRendererScratch.Count; i++)
                {
                    Renderer r = _extraFpRendererScratch[i];
                    if (r != null && !_rendererScratch.Contains(r))
                        _rendererScratch.Add(r);
                }
                _extraFpRendererScratch.Clear();
            }

            _cachedFpViewModelRenderers = _rendererScratch.Count > 0
                ? _rendererScratch.ToArray()
                : Array.Empty<Renderer>();
            _rendererScratch.Clear();

            ApplyFirstPersonShadowOff();
        }

        /// <summary>
        /// Enforces Dual-Rig visibility and shadow split with 0 B steady-state allocations.
        /// </summary>
        public void SetExternalDualRigVisibilityManaged(bool managed)
        {
            _externalDualRigVisibilityManaged = managed;
            if (managed)
                _temporarilyVisibleForCamera = false;
        }

        public void ApplyOwnershipVisibility(bool isOwner)
        {
            _isLocalOwner = isOwner;
            if (_externalDualRigVisibilityManaged)
                return;

            _firstPersonArmsRig?.SetVisible(isOwner);
            _viewModelCameraSetup?.SetOverlayActive(isOwner);
            _viewModelCameraRig?.SetOverlayActive(isOwner);
            if (_firstPersonViewModelRoot != null && _firstPersonViewModelRoot.gameObject.activeSelf != isOwner)
                _firstPersonViewModelRoot.gameObject.SetActive(isOwner);

            if (isOwner)
                ApplyFirstPersonShadowOff();

            ApplyBodyAndWeaponShadowMode(isOwner);
        }

        /// <summary>
        /// Switches 3P body &amp; weapon renderers to ShadowCastingMode.On when rendering Scene View or external/spectator cameras.
        /// </summary>
        public void PrepareVisibilityForCamera(Camera cam)
        {
            if (_externalDualRigVisibilityManaged || _spawnedBodyInstance == null || !_isLocalOwner || _forceVisibleInLocalView || _isSpectating || cam == null)
                return;

            Camera overlayCam = _viewModelCameraSetup != null ? _viewModelCameraSetup.ViewModelCamera : null;
            bool isExternalOrSceneCamera = cam.cameraType == CameraType.SceneView
                || (_localFirstPersonCamera != null && cam != _localFirstPersonCamera && cam != overlayCam);
            if (!isExternalOrSceneCamera)
                return;

            _temporarilyVisibleForCamera = true;
            ApplyRenderersShadowMode(_cachedBodyRenderers, ShadowCastingMode.On, receiveShadows: true);
            if (_tacticalRigDriver != null)
                ApplyRenderersShadowMode(_tacticalRigDriver.ActiveWeaponRenderers, ShadowCastingMode.On, receiveShadows: true);
            else if (_weaponIkDriver != null)
                ApplyRenderersShadowMode(_weaponIkDriver.ActiveWeaponRenderers, ShadowCastingMode.On, receiveShadows: true);
        }

        /// <summary>
        /// Restores local owner ShadowsOnly state after Scene View or external camera rendering completes.
        /// </summary>
        public void RestoreVisibilityAfterCamera()
        {
            if (!_temporarilyVisibleForCamera)
                return;

            _temporarilyVisibleForCamera = false;
            if (!_externalDualRigVisibilityManaged)
                ApplyBodyAndWeaponShadowMode(_isLocalOwner);
        }

        /// <summary>
        /// Equips a world-space weapon visual onto the RightHand socket and updates Dual-Rig shadow casting.
        /// </summary>
        public GameObject EquipWorldWeapon(WeaponId weaponId)
        {
            if (_tacticalRigDriver != null && _themeCatalog != null)
                _tacticalRigDriver.SetGripCatalog(_themeCatalog.GetWeaponGripCatalog());

            GameObject equipped = _tacticalRigDriver != null
                ? _tacticalRigDriver.EquipWorldWeapon(weaponId, _themeCatalog)
                : (_weaponIkDriver != null ? _weaponIkDriver.EquipWorldWeapon(weaponId, _themeCatalog) : null);

            if (equipped == null)
                return null;

#if LS_HAS_NGO
            if (IsSpawned && IsOwner)
            {
                byte encoded = EncodeReplicatedWeaponIndex(weaponId);
                if (_netEquippedWeaponIndex.Value != encoded)
                {
                    _netEquippedWeaponIndex.Value = encoded;
                    TotalNetworkWrites++;
                    EstimatedWireBytesSent += 1;
                }
            }
#endif

            ApplyWeaponRenderersShadowMode(_isLocalOwner);

            if (_hasWeaponArchetype && _bodyAnimator != null && _bodyAnimator.isActiveAndEnabled && _bodyAnimator.runtimeAnimatorController != null)
            {
                int archetype = TacticalRigKinematicsDomain.ResolveWeaponGripStyle(weaponId.Value) == WeaponGripStyle.Pistol
                    ? 0
                    : (string.Equals(weaponId.Value, "wpn_crowbar_melee", StringComparison.OrdinalIgnoreCase) ? 2 : 1);
                _bodyAnimator.SetInteger(HashWeaponArchetype, archetype);
            }

            return equipped;
        }

        /// <summary>
        /// Steps Pure C# ThirdPersonPostureDomain for the local owner, drives Animator + IK, and syncs 4-byte NGO payload.
        /// </summary>
        public ThirdPersonPostureSnapshot StepLocalPosture(
            Vector3 worldVelocity,
            float maxSprintSpeed,
            float aimPitchDeg,
            ThirdPersonStanceFlags flags,
            float dt,
            bool isMeleeShoving = false)
        {
            var velXz = new Float3(worldVelocity.x, 0f, worldVelocity.z);
            var fwdUnit = new Float3(transform.forward.x, 0f, transform.forward.z);
            var rightUnit = new Float3(transform.right.x, 0f, transform.right.z);

            _currentSnapshot = _postureState.Step(
                velXz,
                fwdUnit,
                rightUnit,
                maxSprintSpeed,
                aimPitchDeg,
                flags,
                dt);

            DriveBodyVisuals(in _currentSnapshot, isMeleeShoving);

#if LS_HAS_NGO
            if (IsSpawned && IsOwner)
            {
                QuantizedThirdPersonPosture packed = ThirdPersonPostureCodec.Pack(in _currentSnapshot);
                float minInterval = 1f / Mathf.Max(1f, _maxNetSendRateHz);
                _sendAccumulatorSeconds += Mathf.Max(0f, dt);

                bool flagsChanged = packed.StanceFlags != _lastSentPacked.StanceFlags;
                bool payloadChanged = packed != _lastSentPacked;
                if (flagsChanged || (payloadChanged && _sendAccumulatorSeconds >= minInterval))
                {
                    _sendAccumulatorSeconds = 0f;
                    _lastSentPacked = packed;
                    _netPosture.Value = ThirdPersonPostureNetPayload.FromDomain(in packed);
                    TotalNetworkWrites++;
                    EstimatedWireBytesSent += ThirdPersonPostureNetPayload.WireSizeBytes;
                }
            }
#endif

            return _currentSnapshot;
        }

        /// <summary>
        /// Applies a received 4-byte quantized posture snapshot for remote co-op peers with 0 B/frame GC.
        /// </summary>
        public ThirdPersonPostureSnapshot ApplyRemoteQuantizedPosture(in QuantizedThirdPersonPosture packed, float dt)
        {
            _latestRemotePacked = packed;
            _hasRemotePosture = true;
            return StepRemoteSmoothing(dt);
        }

        public void TriggerFire()
        {
            if (_hasTrigFire && HasActiveAnimatorController())
                _bodyAnimator.SetTrigger(HashTrigFire);
        }

        public void TriggerReload()
        {
            if (_hasTrigReload && HasActiveAnimatorController())
                _bodyAnimator.SetTrigger(HashTrigReload);
        }

        public void TriggerMelee()
        {
            if (_hasTrigMelee && HasActiveAnimatorController())
                _bodyAnimator.SetTrigger(HashTrigMelee);
        }

        /// <summary>
        /// Cleanly resets posture state, IK weights, and network subscriptions on disable/despawn/respawn.
        /// </summary>
        public void ResetPostureAndVisibility()
        {
            UnsubscribeNetPosture();
            _postureState.Reset();
            _currentSnapshot = new ThirdPersonPostureSnapshot(0f, 0f, 0f, 0f, 0f, 0f, 0f, ThirdPersonStanceFlags.None);
            _lastSentPacked = default;
            _latestRemotePacked = default;
            _hasRemotePosture = false;
            _sendAccumulatorSeconds = 0f;
            _lastRemoteStepFrame = -1;

            _tacticalRigDriver?.ResetRigState();
            _weaponIkDriver?.ResetDriver();
            ApplyAnimatorParameters(in _currentSnapshot);
        }

        private ThirdPersonPostureSnapshot StepRemoteSmoothing(float dt)
        {
            _lastRemoteStepFrame = Time.frameCount;

            if (dt <= 0f)
            {
                ThirdPersonPostureSnapshot snapped = ThirdPersonPostureCodec.UnpackToSnapshot(in _latestRemotePacked);
                _postureState.SmoothedMoveX = snapped.SmoothedMoveX;
                _postureState.SmoothedMoveY = snapped.SmoothedMoveY;
                _postureState.CrouchWeight = snapped.CrouchWeight;
                _postureState.LeftHandIkWeight = snapped.LeftHandIkWeight;
                _currentSnapshot = snapped;
            }
            else
            {
                ThirdPersonPostureCodec.Unpack(
                    in _latestRemotePacked,
                    out float targetMoveX,
                    out float targetMoveY,
                    out float aimPitchDeg,
                    out ThirdPersonStanceFlags flags);

                float clampedDt = Mathf.Clamp(dt, 0f, ThirdPersonPostureState.MaxDeltaTimeSeconds);
                float moveFollow = 1f - Mathf.Exp(-ThirdPersonPostureState.LocomotionSmoothingRate * clampedDt);
                float crouchFollow = 1f - Mathf.Exp(-ThirdPersonPostureState.CrouchBlendRate * clampedDt);
                float ikFollow = 1f - Mathf.Exp(-ThirdPersonPostureState.LeftHandIkBlendRate * clampedDt);

                _postureState.SmoothedMoveX = Mathf.Clamp(Mathf.Lerp(_postureState.SmoothedMoveX, targetMoveX, moveFollow), -1f, 1f);
                _postureState.SmoothedMoveY = Mathf.Clamp(Mathf.Lerp(_postureState.SmoothedMoveY, targetMoveY, moveFollow), -1f, 1f);

                float targetCrouch = (flags & ThirdPersonStanceFlags.Crouching) != 0 ? 1f : 0f;
                _postureState.CrouchWeight = Mathf.Clamp01(Mathf.Lerp(_postureState.CrouchWeight, targetCrouch, crouchFollow));

                bool suppressLeft = (flags & (ThirdPersonStanceFlags.Reloading | ThirdPersonStanceFlags.Downed)) != 0;
                float targetIk = suppressLeft ? 0f : 1f;
                _postureState.LeftHandIkWeight = Mathf.Clamp01(Mathf.Lerp(_postureState.LeftHandIkWeight, targetIk, ikFollow));

                float effectivePitch = (flags & ThirdPersonStanceFlags.Downed) != 0
                    ? 0f
                    : Mathf.Clamp(aimPitchDeg, -ThirdPersonPostureState.MaxAimPitchDegrees, ThirdPersonPostureState.MaxAimPitchDegrees);

                _currentSnapshot = new ThirdPersonPostureSnapshot(
                    _postureState.SmoothedMoveX,
                    _postureState.SmoothedMoveY,
                    _postureState.CrouchWeight,
                    effectivePitch * ThirdPersonPostureState.SpinePitchRatio,
                    effectivePitch * ThirdPersonPostureState.UpperChestPitchRatio,
                    effectivePitch * ThirdPersonPostureState.HeadPitchRatio,
                    _postureState.LeftHandIkWeight,
                    flags);
            }

            DriveBodyVisuals(in _currentSnapshot);
            return _currentSnapshot;
        }

        private void DriveBodyVisuals(in ThirdPersonPostureSnapshot snapshot, bool isMeleeShoving = false)
        {
            ApplyAnimatorParameters(in snapshot);
            _tacticalRigDriver?.ApplyPosture(in snapshot, isMeleeShoving);
            _weaponIkDriver?.ApplyPosture(in snapshot);
        }

        private void ApplyAnimatorParameters(in ThirdPersonPostureSnapshot snapshot)
        {
            if (!HasActiveAnimatorController())
                return;

            bool isCrouching = (snapshot.Flags & ThirdPersonStanceFlags.Crouching) != 0;
            bool isSprinting = (snapshot.Flags & ThirdPersonStanceFlags.Sprinting) != 0;
            bool isAds = (snapshot.Flags & ThirdPersonStanceFlags.AimingAds) != 0;
            bool isDowned = (snapshot.Flags & ThirdPersonStanceFlags.Downed) != 0;
            float speed = Mathf.Clamp01(Mathf.Sqrt(snapshot.SmoothedMoveX * snapshot.SmoothedMoveX + snapshot.SmoothedMoveY * snapshot.SmoothedMoveY));

            if (_hasMoveX) _bodyAnimator.SetFloat(HashMoveX, snapshot.SmoothedMoveX);
            if (_hasMoveY) _bodyAnimator.SetFloat(HashMoveY, snapshot.SmoothedMoveY);
            if (_hasMoveSpeed) _bodyAnimator.SetFloat(HashMoveSpeed, speed);
            if (_hasCrouchFloat) _bodyAnimator.SetFloat(HashCrouch, snapshot.CrouchWeight);
            if (_hasCrouchBool) _bodyAnimator.SetBool(HashCrouch, isCrouching);
            if (_hasIsCrouching) _bodyAnimator.SetBool(HashIsCrouching, isCrouching);
            if (_hasIsSprinting) _bodyAnimator.SetBool(HashIsSprinting, isSprinting);
            if (_hasIsAds) _bodyAnimator.SetBool(HashIsAds, isAds && !isDowned);
            if (_hasDownedBool) _bodyAnimator.SetBool(HashDowned, isDowned);
            if (_hasIsDowned) _bodyAnimator.SetBool(HashIsDowned, isDowned);
            if (_hasIsGrounded) _bodyAnimator.SetBool(HashIsGrounded, true);
            if (_hasAimPitch) _bodyAnimator.SetFloat(HashAimPitch, snapshot.TotalAimPitchDeg / ThirdPersonPostureState.MaxAimPitchDegrees);
        }

        private void EnsureBodyRootTransform()
        {
            if (_thirdPersonBodyRoot == null)
            {
                Transform existing = transform.Find("ThirdPersonBodyRoot");
                if (existing != null)
                {
                    _thirdPersonBodyRoot = existing;
                }
                else
                {
                    var rootGo = new GameObject("ThirdPersonBodyRoot");
                    rootGo.layer = DefaultWorldLayer;
                    _thirdPersonBodyRoot = rootGo.transform;
                    _thirdPersonBodyRoot.SetParent(transform, false);
                }
            }

            _thirdPersonBodyRoot.localPosition = Vector3.zero;
            _thirdPersonBodyRoot.localRotation = Quaternion.identity;
            _thirdPersonBodyRoot.localScale = Vector3.one;
        }

        private void BindExistingBody(GameObject bodyGo)
        {
            _spawnedBodyInstance = bodyGo;
            if (_spawnedBodyInstance == null)
                return;

            Transform bodyTr = _spawnedBodyInstance.transform;
            if (_thirdPersonBodyRoot != null && bodyTr.parent != _thirdPersonBodyRoot)
                bodyTr.SetParent(_thirdPersonBodyRoot, false);
            bodyTr.localPosition = Vector3.zero;
            bodyTr.localRotation = Quaternion.identity;
            bodyTr.localScale = Vector3.one;

            SanitizeBodyHierarchy(_spawnedBodyInstance);

            if (!_spawnedBodyInstance.TryGetComponent(out _bodyAnimator))
                _bodyAnimator = _spawnedBodyInstance.GetComponentInChildren<Animator>(true);
            if (_bodyAnimator != null)
            {
                _bodyAnimator.applyRootMotion = false;
                _bodyAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }

            CacheAnimatorParameters();

            _spawnedBodyInstance.TryGetComponent(out _legacyRigController);
            Transform rightMountOverride = null;
            if (_legacyRigController != null)
            {
                rightMountOverride = _legacyRigController.RightHandWeaponMount;
                _legacyRigController.enabled = false;
                if (_legacyRigController.IkRig != null)
                    _legacyRigController.IkRig.weight = 0f;
            }

            if (!_spawnedBodyInstance.TryGetComponent(out _tacticalRigDriver))
                _tacticalRigDriver = _spawnedBodyInstance.AddComponent<CoopTacticalAnimationRigDriver>();
            _tacticalRigDriver.InitializeRig(_bodyAnimator);

            if (!_spawnedBodyInstance.TryGetComponent(out _weaponIkDriver))
                _weaponIkDriver = _spawnedBodyInstance.AddComponent<CoopThirdPersonWeaponIkDriver>();
            _weaponIkDriver.BindCharacterRig(_bodyAnimator, rightMountOverride);
            _weaponIkDriver.SetTacticalRigDriver(_tacticalRigDriver);

            _rendererScratch.Clear();
            _spawnedBodyInstance.GetComponentsInChildren(true, _rendererScratch);
            _cachedBodyRenderers = _rendererScratch.Count > 0
                ? _rendererScratch.ToArray()
                : Array.Empty<Renderer>();
            _rendererScratch.Clear();

            VerifyAndNormalizeBodyMaterials();
        }

        private void SanitizeBodyHierarchy(GameObject bodyGo)
        {
            _transformScratch.Clear();
            bodyGo.GetComponentsInChildren(true, _transformScratch);
            for (int i = 0; i < _transformScratch.Count; i++)
                _transformScratch[i].gameObject.layer = DefaultWorldLayer;
            _transformScratch.Clear();

            _colliderScratch.Clear();
            bodyGo.GetComponentsInChildren(true, _colliderScratch);
            for (int i = 0; i < _colliderScratch.Count; i++)
            {
                if (_colliderScratch[i] != null)
                    _colliderScratch[i].enabled = false;
            }
            _colliderScratch.Clear();
        }

        private void VerifyAndNormalizeBodyMaterials()
        {
            Material overrideMat = _themeCatalog != null ? _themeCatalog.GetThirdPersonBodyMaterialOverride() : null;

            for (int i = 0; i < _cachedBodyRenderers.Length; i++)
            {
                Renderer r = _cachedBodyRenderers[i];
                if (r == null)
                    continue;

                if (r is SkinnedMeshRenderer smr)
                    smr.updateWhenOffscreen = true;

                Material[] mats = r.sharedMaterials;
                if (mats == null || mats.Length == 0)
                {
                    Material fallback = ResolveOrCreateUrpMaterial(overrideMat);
                    if (fallback != null)
                        r.sharedMaterial = fallback;
                    continue;
                }

                bool replacedAny = false;
                for (int m = 0; m < mats.Length; m++)
                {
                    if (!IsValidUrpMaterial(mats[m]))
                    {
                        Material fallback = ResolveOrCreateUrpMaterial(overrideMat);
                        if (fallback != null)
                        {
                            mats[m] = fallback;
                            replacedAny = true;
                        }
                    }
                }

                if (replacedAny)
                    r.sharedMaterials = mats;
            }
        }

        private Material ResolveOrCreateUrpMaterial(Material catalogOverride)
        {
            if (IsValidUrpMaterial(catalogOverride))
                return catalogOverride;

            if (_runtimeFallbackBodyMat == null)
            {
                if (_themeCatalog != null)
                {
                    _runtimeFallbackBodyMat = _themeCatalog.CreateRuntimeLitMaterial(new Color(0.28f, 0.31f, 0.34f, 1f), 0.22f);
                }
                else
                {
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Universal Render Pipeline/Simple Lit");
                    if (lit != null)
                    {
                        _runtimeFallbackBodyMat = new Material(lit);
                        _runtimeFallbackBodyMat.SetColor("_BaseColor", new Color(0.28f, 0.31f, 0.34f, 1f));
                    }
                }
            }

            return _runtimeFallbackBodyMat;
        }

        private static bool IsValidUrpMaterial(Material mat)
        {
            if (mat == null || mat.shader == null)
                return false;

            string shaderName = mat.shader.name;
            if (string.IsNullOrEmpty(shaderName))
                return false;

            return shaderName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal)
                || shaderName.StartsWith("Shader Graphs/", StringComparison.Ordinal);
        }

        private void CacheAnimatorParameters()
        {
            _hasMoveX = false;
            _hasMoveY = false;
            _hasMoveSpeed = false;
            _hasCrouchFloat = false;
            _hasCrouchBool = false;
            _hasIsCrouching = false;
            _hasIsSprinting = false;
            _hasIsAds = false;
            _hasDownedBool = false;
            _hasIsDowned = false;
            _hasIsGrounded = false;
            _hasAimPitch = false;
            _hasWeaponArchetype = false;
            _hasTrigFire = false;
            _hasTrigReload = false;
            _hasTrigMelee = false;

            if (_bodyAnimator == null || _bodyAnimator.runtimeAnimatorController == null)
                return;

            AnimatorControllerParameter[] parameters = _bodyAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                AnimatorControllerParameterType type = parameters[i].type;

                if (hash == HashMoveX && type == AnimatorControllerParameterType.Float) _hasMoveX = true;
                else if (hash == HashMoveY && type == AnimatorControllerParameterType.Float) _hasMoveY = true;
                else if (hash == HashMoveSpeed && type == AnimatorControllerParameterType.Float) _hasMoveSpeed = true;
                else if (hash == HashCrouch && type == AnimatorControllerParameterType.Float) _hasCrouchFloat = true;
                else if (hash == HashCrouch && type == AnimatorControllerParameterType.Bool) _hasCrouchBool = true;
                else if (hash == HashIsCrouching && type == AnimatorControllerParameterType.Bool) _hasIsCrouching = true;
                else if (hash == HashIsSprinting && type == AnimatorControllerParameterType.Bool) _hasIsSprinting = true;
                else if (hash == HashIsAds && type == AnimatorControllerParameterType.Bool) _hasIsAds = true;
                else if (hash == HashDowned && type == AnimatorControllerParameterType.Bool) _hasDownedBool = true;
                else if (hash == HashIsDowned && type == AnimatorControllerParameterType.Bool) _hasIsDowned = true;
                else if (hash == HashIsGrounded && type == AnimatorControllerParameterType.Bool) _hasIsGrounded = true;
                else if (hash == HashAimPitch && type == AnimatorControllerParameterType.Float) _hasAimPitch = true;
                else if (hash == HashWeaponArchetype && type == AnimatorControllerParameterType.Int) _hasWeaponArchetype = true;
                else if (hash == HashTrigFire && type == AnimatorControllerParameterType.Trigger) _hasTrigFire = true;
                else if (hash == HashTrigReload && type == AnimatorControllerParameterType.Trigger) _hasTrigReload = true;
                else if (hash == HashTrigMelee && type == AnimatorControllerParameterType.Trigger) _hasTrigMelee = true;
            }
        }

        private void ApplyFirstPersonShadowOff()
        {
            if (_cachedFpViewModelRenderers == null)
                return;

            for (int i = 0; i < _cachedFpViewModelRenderers.Length; i++)
            {
                Renderer r = _cachedFpViewModelRenderers[i];
                if (r == null)
                    continue;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        private ShadowCastingMode ResolveActiveShadowMode(bool isOwner)
        {
            return (!isOwner || _forceVisibleInLocalView || _isSpectating)
                ? ShadowCastingMode.On
                : ShadowCastingMode.ShadowsOnly;
        }

        private void ApplyBodyAndWeaponShadowMode(bool isOwner)
        {
            if (_externalDualRigVisibilityManaged)
                return;

            ShadowCastingMode mode = ResolveActiveShadowMode(isOwner);
            bool receiveShadows = mode == ShadowCastingMode.On;

            ApplyRenderersShadowMode(_cachedBodyRenderers, mode, receiveShadows);
            ApplyWeaponRenderersShadowMode(isOwner);
        }

        private void ApplyWeaponRenderersShadowMode(bool isOwner)
        {
            if (_externalDualRigVisibilityManaged)
                return;

            Renderer[] weaponRenderers = _tacticalRigDriver != null
                ? _tacticalRigDriver.ActiveWeaponRenderers
                : (_weaponIkDriver != null ? _weaponIkDriver.ActiveWeaponRenderers : null);
            if (weaponRenderers == null)
                return;

            ShadowCastingMode mode = ResolveActiveShadowMode(isOwner);
            bool receiveShadows = mode == ShadowCastingMode.On;

            ApplyRenderersShadowMode(weaponRenderers, mode, receiveShadows);
        }

        private void EnsureRenderPipelineDelegates()
        {
            if (_onBeginCameraRendering == null)
                _onBeginCameraRendering = HandleBeginCameraRendering;
            if (_onEndCameraRendering == null)
                _onEndCameraRendering = HandleEndCameraRendering;
        }

        private void SubscribeRenderPipelineCallbacks()
        {
            if (_isRenderPipelineSubscribed)
                return;

            EnsureRenderPipelineDelegates();
            RenderPipelineManager.beginCameraRendering += _onBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += _onEndCameraRendering;
            _isRenderPipelineSubscribed = true;
        }

        private void UnsubscribeRenderPipelineCallbacks()
        {
            _temporarilyVisibleForCamera = false;
            if (!_isRenderPipelineSubscribed)
                return;

            RenderPipelineManager.beginCameraRendering -= _onBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= _onEndCameraRendering;
            _isRenderPipelineSubscribed = false;
        }

        private void HandleBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            PrepareVisibilityForCamera(cam);
        }

        private void HandleEndCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            RestoreVisibilityAfterCamera();
        }

        private static void ApplyRenderersShadowMode(Renderer[] renderers, ShadowCastingMode mode, bool receiveShadows)
        {
            if (renderers == null)
                return;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r == null)
                    continue;

                if (!r.enabled)
                    r.enabled = true;
                r.shadowCastingMode = mode;
                r.receiveShadows = receiveShadows;
                if (r.gameObject.layer != DefaultWorldLayer)
                    r.gameObject.layer = DefaultWorldLayer;
            }
        }

        private bool HasActiveAnimatorController()
        {
            return _bodyAnimator != null
                && _bodyAnimator.isActiveAndEnabled
                && _bodyAnimator.runtimeAnimatorController != null;
        }

        private bool EvaluateLocalOwnership()
        {
#if LS_HAS_NGO
            bool isListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            if (!isListening)
                return true;
            return TacticalRigKinematicsDomain.ResolveIsLocalOwner(isListening, !IsSpawned || IsOwner);
#else
            return true;
#endif
        }

        private void UnsubscribeNetPosture()
        {
#if LS_HAS_NGO
            if (_isNetSubscribed)
            {
                _netPosture.OnValueChanged -= HandleNetPostureChanged;
                _netEquippedWeaponIndex.OnValueChanged -= HandleNetEquippedWeaponChanged;
                _isNetSubscribed = false;
            }
#endif
        }

        private static byte EncodeReplicatedWeaponIndex(WeaponId weaponId)
        {
            if (string.Equals(weaponId.Value, BalanceCatalog.QuickMeleeWeaponId, StringComparison.OrdinalIgnoreCase))
                return CoopWeaponIndexMap.WeaponCount;
            return CoopWeaponIndexMap.ToByte(weaponId);
        }

        private static WeaponId DecodeReplicatedWeaponIndex(byte encoded)
        {
            if (encoded == CoopWeaponIndexMap.WeaponCount)
                return new WeaponId(BalanceCatalog.QuickMeleeWeaponId);
            return CoopWeaponIndexMap.FromByte(encoded);
        }

        private static bool IsSidearm(string weaponId)
        {
            return string.Equals(weaponId, "wpn_m9_9mm", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "wpn_357_revolver", StringComparison.OrdinalIgnoreCase)
                || string.Equals(weaponId, "wpn_compact_45", StringComparison.OrdinalIgnoreCase);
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
