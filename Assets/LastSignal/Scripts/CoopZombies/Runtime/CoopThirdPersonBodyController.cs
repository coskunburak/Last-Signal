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
    public struct ThirdPersonExtendedAnimNetPayload : INetworkSerializable, IEquatable<ThirdPersonExtendedAnimNetPayload>
    {
        public byte WeaponType;
        public sbyte TurnAngleQuant;
        public sbyte VerticalVelocityQuant;
        public byte ExtendedFlags;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref WeaponType);
            serializer.SerializeValue(ref TurnAngleQuant);
            serializer.SerializeValue(ref VerticalVelocityQuant);
            serializer.SerializeValue(ref ExtendedFlags);
        }

        public bool Equals(ThirdPersonExtendedAnimNetPayload other)
        {
            return WeaponType == other.WeaponType
                && TurnAngleQuant == other.TurnAngleQuant
                && VerticalVelocityQuant == other.VerticalVelocityQuant
                && ExtendedFlags == other.ExtendedFlags;
        }

        public override bool Equals(object obj) => obj is ThirdPersonExtendedAnimNetPayload other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = WeaponType.GetHashCode();
                hash = (hash * 397) ^ TurnAngleQuant.GetHashCode();
                hash = (hash * 397) ^ VerticalVelocityQuant.GetHashCode();
                hash = (hash * 397) ^ ExtendedFlags.GetHashCode();
                return hash;
            }
        }
    }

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
        private static readonly int HashSpeed = Animator.StringToHash(CoopPlayerAnimatorParams.Speed);
        private static readonly int HashStance = Animator.StringToHash(CoopPlayerAnimatorParams.Stance);
        private static readonly int HashCrouch = Animator.StringToHash("Crouch");
        private static readonly int HashIsCrouching = Animator.StringToHash("IsCrouching");
        private static readonly int HashIsSprinting = Animator.StringToHash("IsSprinting");
        private static readonly int HashIsAds = Animator.StringToHash("IsAds");
        private static readonly int HashIsAiming = Animator.StringToHash(CoopPlayerAnimatorParams.IsAiming);
        private static readonly int HashIsReloading = Animator.StringToHash(CoopPlayerAnimatorParams.IsReloading);
        private static readonly int HashReloadSpeed = Animator.StringToHash("ReloadSpeed");
        private static readonly int HashIsProne = Animator.StringToHash(CoopPlayerAnimatorParams.IsProne);
        private static readonly int HashIsSliding = Animator.StringToHash(CoopPlayerAnimatorParams.IsSliding);
        private static readonly int HashIsRolling = Animator.StringToHash(CoopPlayerAnimatorParams.IsRolling);
        private static readonly int HashDowned = Animator.StringToHash("Downed");
        private static readonly int HashIsDowned = Animator.StringToHash("IsDowned");
        private static readonly int HashIsDead = Animator.StringToHash(CoopPlayerAnimatorParams.IsDead);
        private static readonly int HashIsReviving = Animator.StringToHash("IsReviving");
        private static readonly int HashIsWounded = Animator.StringToHash(CoopPlayerAnimatorParams.IsWounded);
        private static readonly int HashIsRelaxedIdle = Animator.StringToHash(CoopPlayerAnimatorParams.IsRelaxedIdle);
        private static readonly int HashIsGrounded = Animator.StringToHash("IsGrounded");
        private static readonly int HashVerticalVelocity = Animator.StringToHash(CoopPlayerAnimatorParams.VerticalVelocity);
        private static readonly int HashAimPitch = Animator.StringToHash("AimPitch");
        private static readonly int HashWeaponArchetype = Animator.StringToHash("WeaponArchetype");
        private static readonly int HashWeaponType = Animator.StringToHash(CoopPlayerAnimatorParams.WeaponType);
        private static readonly int HashTurnAngle = Animator.StringToHash(CoopPlayerAnimatorParams.TurnAngle);
        private static readonly int HashFireVariant = Animator.StringToHash(CoopPlayerAnimatorParams.FireVariant);
        private static readonly int HashMeleeVariant = Animator.StringToHash(CoopPlayerAnimatorParams.MeleeVariant);
        private static readonly int HashThrowVariant = Animator.StringToHash(CoopPlayerAnimatorParams.ThrowVariant);
        private static readonly int HashDamageDir = Animator.StringToHash(CoopPlayerAnimatorParams.DamageDir);
        private static readonly int HashDeathVariant = Animator.StringToHash(CoopPlayerAnimatorParams.DeathVariant);
        private static readonly int HashEquipActionId = Animator.StringToHash(CoopPlayerAnimatorParams.EquipActionId);
        private static readonly int HashMiscActionId = Animator.StringToHash(CoopPlayerAnimatorParams.MiscActionId);
        private static readonly int HashSocialId = Animator.StringToHash(CoopPlayerAnimatorParams.SocialId);
        private static readonly int HashTrigFire = Animator.StringToHash("TrigFire");
        private static readonly int HashTrigReload = Animator.StringToHash("TrigReload");
        private static readonly int HashTrigMelee = Animator.StringToHash("TrigMelee");
        private static readonly int HashTrigThrowGrenade = Animator.StringToHash(CoopPlayerAnimatorParams.TrigThrowGrenade);
        private static readonly int HashTrigJump = Animator.StringToHash(CoopPlayerAnimatorParams.TrigJump);
        private static readonly int HashTrigJumpInPlace = Animator.StringToHash(CoopPlayerAnimatorParams.TrigJumpInPlace);
        private static readonly int HashTrigRoll = Animator.StringToHash(CoopPlayerAnimatorParams.TrigRoll);
        private static readonly int HashTrigHitReact = Animator.StringToHash(CoopPlayerAnimatorParams.TrigHitReact);
        private static readonly int HashTrigDeath = Animator.StringToHash(CoopPlayerAnimatorParams.TrigDeath);
        private static readonly int HashTrigRevive = Animator.StringToHash(CoopPlayerAnimatorParams.TrigRevive);
        private static readonly int HashTrigEquip = Animator.StringToHash(CoopPlayerAnimatorParams.TrigEquip);
        private static readonly int HashTrigMisc = Animator.StringToHash(CoopPlayerAnimatorParams.TrigMisc);
        private static readonly int HashTrigSocial = Animator.StringToHash(CoopPlayerAnimatorParams.TrigSocial);
        private static readonly int HashTrigSocialFullBody = Animator.StringToHash(CoopPlayerAnimatorParams.TrigSocialFullBody);
        private static readonly int HashTrigIdleBreak = Animator.StringToHash(CoopPlayerAnimatorParams.TrigIdleBreak);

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

        private readonly NetworkVariable<ThirdPersonExtendedAnimNetPayload> _netExtendedAnim =
            new NetworkVariable<ThirdPersonExtendedAnimNetPayload>(
                default,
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
        private bool _hasSpeed;
        private bool _hasStance;
        private bool _hasCrouchFloat;
        private bool _hasCrouchBool;
        private bool _hasIsCrouching;
        private bool _hasIsSprinting;
        private bool _hasIsAds;
        private bool _hasIsAiming;
        private bool _hasIsReloading;
        private bool _hasReloadSpeed;
        private bool _hasIsProne;
        private bool _hasIsSliding;
        private bool _hasIsRolling;
        private bool _hasDownedBool;
        private bool _hasIsDowned;
        private bool _hasIsDead;
        private bool _hasIsReviving;
        private bool _hasIsWounded;
        private bool _hasIsRelaxedIdle;
        private bool _hasIsGrounded;
        private bool _hasVerticalVelocity;
        private bool _hasAimPitch;
        private bool _hasWeaponArchetype;
        private bool _hasWeaponType;
        private bool _hasTurnAngle;
        private bool _hasFireVariant;
        private bool _hasMeleeVariant;
        private bool _hasThrowVariant;
        private bool _hasDamageDir;
        private bool _hasDeathVariant;
        private bool _hasEquipActionId;
        private bool _hasMiscActionId;
        private bool _hasSocialId;
        private bool _hasTrigFire;
        private bool _hasTrigReload;
        private bool _hasTrigMelee;
        private bool _hasTrigThrowGrenade;
        private bool _hasTrigJump;
        private bool _hasTrigJumpInPlace;
        private bool _hasTrigRoll;
        private bool _hasTrigHitReact;
        private bool _hasTrigDeath;
        private bool _hasTrigRevive;
        private bool _hasTrigEquip;
        private bool _hasTrigMisc;
        private bool _hasTrigSocial;
        private bool _hasTrigSocialFullBody;
        private bool _hasTrigIdleBreak;

        private int _upperBodyLayerIndex = -1;
        private SoldierWeaponType _extendedWeaponType = SoldierWeaponType.Sidearm;
        private float _extendedVerticalVelocity;
        private float _extendedTurnAngleDeg;
        private bool _extendedIsRolling;
        private bool _extendedIsWounded;
        private bool _extendedIsRelaxedIdle;
        private bool _extendedIsDead;
        private bool _extendedIsReviving;
        private float _reloadSpeedScale = 1f;
        private float _fullClipActionOverrideTimer;
        private float _combatFireAimGraceTimer;
        private float _upperBodyLayerWeight = 1f;
        private bool _isThirdPersonFreeRoam;
        private bool _isThirdPersonCombatStrafe;
        private float _sprintAnimScale = 1f;
        private bool _wasReloadingLastFrame;
        private bool _wasGroundedLastFrame = true;
#if LS_HAS_NGO
        private ThirdPersonExtendedAnimNetPayload _lastSentExtended;
#endif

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
        public int RemoteActionRpcReceivedCount { get; private set; }
        public SoldierActionKind LastRemoteActionKind { get; private set; }
        public byte LastRemoteActionVariant { get; private set; }
        public bool LastRemoteActionFlag { get; private set; }

        public void ConfigureThemeCatalog(CoopPolygonThemeCatalog catalog)
        {
            if (catalog != null)
                _themeCatalog = catalog;
        }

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
                _netExtendedAnim.OnValueChanged += HandleNetExtendedAnimChanged;
                _isNetSubscribed = true;
            }

            if (_spawnedBodyInstance == null && _themeCatalog != null)
                InitializeBody(_themeCatalog);

            ApplyOwnershipVisibility(IsOwner);

            if (!IsOwner)
            {
                QuantizedThirdPersonPosture initial = _netPosture.Value.ToDomain();
                ApplyRemoteExtendedPayload(_netExtendedAnim.Value);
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

        private void HandleNetExtendedAnimChanged(ThirdPersonExtendedAnimNetPayload previousValue, ThirdPersonExtendedAnimNetPayload newValue)
        {
            if (IsOwner)
                return;

            ApplyRemoteExtendedPayload(in newValue);
            if (_spawnedBodyInstance != null)
                DriveBodyVisuals(in _currentSnapshot);
        }

        [Rpc(SendTo.Server, Delivery = RpcDelivery.Reliable)]
        private void SubmitSoldierActionServerRpc(byte actionKind, byte variantId, byte extraFlag)
        {
            if (!IsServer)
                return;

            BroadcastSoldierActionClientRpc(actionKind, variantId, extraFlag);
        }

        [Rpc(SendTo.NotOwner, Delivery = RpcDelivery.Reliable)]
        private void BroadcastSoldierActionClientRpc(byte actionKind, byte variantId, byte extraFlag)
        {
            if (IsOwner)
                return;

            var kind = (SoldierActionKind)actionKind;
            bool flag = extraFlag != 0;
            RemoteActionRpcReceivedCount++;
            LastRemoteActionKind = kind;
            LastRemoteActionVariant = variantId;
            LastRemoteActionFlag = flag;

            ExecuteSoldierActionLocal(kind, variantId, flag);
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
            if (_hasWeaponType && _bodyAnimator != null && _bodyAnimator.isActiveAndEnabled && _bodyAnimator.runtimeAnimatorController != null)
            {
                _extendedWeaponType = SoldierCombatVariantDomain.ResolveWeaponType(weaponId.Value);
                _bodyAnimator.SetInteger(HashWeaponType, (int)_extendedWeaponType);
            }

            return equipped;
        }

        public void SetExtendedAnimatorState(
            SoldierWeaponType weaponType,
            float verticalVelocity,
            float turnAngleDeg,
            bool isRolling,
            bool isWounded,
            bool isRelaxedIdle,
            bool isDead,
            bool isReviving,
            float reloadDurationSeconds = 1.70f)
        {
            _extendedWeaponType = weaponType;
            _extendedVerticalVelocity = verticalVelocity;
            _extendedTurnAngleDeg = turnAngleDeg;
            _extendedIsRolling = isRolling;
            _extendedIsWounded = isWounded;
            _extendedIsRelaxedIdle = isRelaxedIdle;
            _extendedIsDead = isDead;
            _extendedIsReviving = isReviving;
            float safeReloadDur = float.IsNaN(reloadDurationSeconds) || float.IsInfinity(reloadDurationSeconds)
                ? 1.70f
                : Mathf.Max(0.45f, reloadDurationSeconds);
            _reloadSpeedScale = Mathf.Clamp(1.70f / safeReloadDur, 0.55f, 2.20f);
        }

        public void CancelReloadAnimation()
        {
            _wasReloadingLastFrame = false;
            if (!HasActiveAnimatorController())
                return;

            if (_hasTrigReload) _bodyAnimator.ResetTrigger(HashTrigReload);
            if (_hasIsReloading) _bodyAnimator.SetBool(HashIsReloading, false);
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
            bool isMeleeShoving = false,
            bool isThirdPersonFreeRoam = false,
            bool isThirdPersonCombatStrafe = false)
        {
            _isThirdPersonFreeRoam = isThirdPersonFreeRoam;
            _isThirdPersonCombatStrafe = isThirdPersonCombatStrafe;
            if (_fullClipActionOverrideTimer > 0f && dt > 0f)
                _fullClipActionOverrideTimer = Mathf.Max(0f, _fullClipActionOverrideTimer - dt);
            if (_combatFireAimGraceTimer > 0f && dt > 0f)
                _combatFireAimGraceTimer = Mathf.Max(0f, _combatFireAimGraceTimer - dt);

            float effectiveAimPitchDeg = (_isThirdPersonFreeRoam
                && (flags & ThirdPersonStanceFlags.AimingAds) == 0
                && _combatFireAimGraceTimer <= 0f)
                ? 0f
                : aimPitchDeg;

            Float3 velXz;
            if (_isThirdPersonFreeRoam
                && (flags & (ThirdPersonStanceFlags.AimingAds | ThirdPersonStanceFlags.Downed | ThirdPersonStanceFlags.Sliding)) == 0
                && _combatFireAimGraceTimer <= 0f)
            {
                // In SurrounDead Free-Roam the root transforms smoothly toward movement heading;
                // drive the Blend Tree purely forward along root.forward so diagonal turns never double-rotate.
                float planarSpeed = Mathf.Sqrt(worldVelocity.x * worldVelocity.x + worldVelocity.z * worldVelocity.z);
                velXz = new Float3(transform.forward.x * planarSpeed, 0f, transform.forward.z * planarSpeed);
            }
            else
            {
                velXz = new Float3(worldVelocity.x, 0f, worldVelocity.z);
            }

            var fwdUnit = new Float3(transform.forward.x, 0f, transform.forward.z);
            var rightUnit = new Float3(transform.right.x, 0f, transform.right.z);

            _currentSnapshot = _postureState.Step(
                velXz,
                fwdUnit,
                rightUnit,
                maxSprintSpeed,
                effectiveAimPitchDeg,
                flags,
                dt);

            DriveBodyVisuals(in _currentSnapshot, isMeleeShoving, dt);

#if LS_HAS_NGO
            if (IsSpawned && IsOwner)
            {
                QuantizedThirdPersonPosture packed = ThirdPersonPostureCodec.Pack(in _currentSnapshot);
                float minInterval = 1f / Mathf.Max(1f, _maxNetSendRateHz);
                _sendAccumulatorSeconds += Mathf.Max(0f, dt);

                bool flagsChanged = packed.StanceFlags != _lastSentPacked.StanceFlags;
                bool payloadChanged = packed != _lastSentPacked;
                ThirdPersonExtendedAnimNetPayload extPayload = BuildExtendedNetPayload();
                bool extChanged = !extPayload.Equals(_lastSentExtended);

                if (flagsChanged || ((payloadChanged || extChanged) && _sendAccumulatorSeconds >= minInterval))
                {
                    _sendAccumulatorSeconds = 0f;
                    if (payloadChanged)
                    {
                        _lastSentPacked = packed;
                        _netPosture.Value = ThirdPersonPostureNetPayload.FromDomain(in packed);
                        TotalNetworkWrites++;
                        EstimatedWireBytesSent += ThirdPersonPostureNetPayload.WireSizeBytes;
                    }
                    if (extChanged)
                    {
                        _lastSentExtended = extPayload;
                        _netExtendedAnim.Value = extPayload;
                        TotalNetworkWrites++;
                        EstimatedWireBytesSent += 4;
                    }
                }
            }
#endif

            return _currentSnapshot;
        }

        public void TriggerFire() => TriggerFire(0);

        public void TriggerFire(int fireVariant)
        {
            byte v = (byte)Mathf.Clamp(fireVariant, 0, 2);
            ExecuteSoldierActionLocal(SoldierActionKind.Fire, v, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Fire, v, false);
        }

        public void TriggerReload()
        {
            ExecuteSoldierActionLocal(SoldierActionKind.Reload, 0, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Reload, 0, false);
        }

        public void TriggerMelee() => TriggerMelee(0);

        public void TriggerMelee(int meleeVariant)
        {
            byte v = (byte)Mathf.Clamp(meleeVariant, 0, 4);
            ExecuteSoldierActionLocal(SoldierActionKind.Melee, v, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Melee, v, false);
        }

        public void TriggerThrowGrenade(int throwVariant = 0)
        {
            byte v = (byte)Mathf.Clamp(throwVariant, 0, 3);
            ExecuteSoldierActionLocal(SoldierActionKind.ThrowGrenade, v, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.ThrowGrenade, v, false);
        }

        public void TriggerJump(bool isInPlaceHop = false)
        {
            ExecuteSoldierActionLocal(SoldierActionKind.Jump, 0, isInPlaceHop);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Jump, 0, isInPlaceHop);
        }

        public void TriggerRoll()
        {
            ExecuteSoldierActionLocal(SoldierActionKind.Roll, 0, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Roll, 0, false);
        }

        public void TriggerHitReact(int damageDir = 1)
        {
            byte v = (byte)Mathf.Clamp(damageDir, 0, 5);
            ExecuteSoldierActionLocal(SoldierActionKind.HitReact, v, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.HitReact, v, false);
        }

        public void TriggerEquip(int equipActionId)
        {
            byte v = (byte)Mathf.Clamp(equipActionId, 0, 12);
            if (v == 0) return;
            ExecuteSoldierActionLocal(SoldierActionKind.Equip, v, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Equip, v, false);
        }

        public void TriggerMisc(int miscActionId)
        {
            byte v = (byte)Mathf.Clamp(miscActionId, 0, 6);
            if (v == 0) return;
            ExecuteSoldierActionLocal(SoldierActionKind.Misc, v, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Misc, v, false);
        }

        public void TriggerSocial(int socialId, bool fullBody = false)
        {
            byte v = (byte)Mathf.Clamp(socialId, 0, 4);
            if (v == 0) return;
            ExecuteSoldierActionLocal(SoldierActionKind.Social, v, fullBody);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Social, v, fullBody);
        }

        public void TriggerDeath(int deathVariant = 0)
        {
            byte v = (byte)Mathf.Clamp(deathVariant, 0, 4);
            ExecuteSoldierActionLocal(SoldierActionKind.Death, v, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Death, v, false);
        }

        public void TriggerRevive()
        {
            ExecuteSoldierActionLocal(SoldierActionKind.Revive, 0, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.Revive, 0, false);
        }

        public void TriggerIdleBreak()
        {
            ExecuteSoldierActionLocal(SoldierActionKind.IdleBreak, 0, false);
            BroadcastSoldierActionIfOwner(SoldierActionKind.IdleBreak, 0, false);
        }

        public ThirdPersonPostureSnapshot ApplyRemoteQuantizedPosture(in QuantizedThirdPersonPosture packed, float dt)
        {
            _latestRemotePacked = packed;
            _hasRemotePosture = true;
            return StepRemoteSmoothing(dt);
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
            _extendedWeaponType = SoldierWeaponType.Sidearm;
            _extendedVerticalVelocity = 0f;
            _extendedTurnAngleDeg = 0f;
            _extendedIsRolling = false;
            _extendedIsWounded = false;
            _extendedIsRelaxedIdle = false;
            _extendedIsDead = false;
            _extendedIsReviving = false;
            _fullClipActionOverrideTimer = 0f;
            _combatFireAimGraceTimer = 0f;
            _upperBodyLayerWeight = 1f;
            _isThirdPersonFreeRoam = false;
            _isThirdPersonCombatStrafe = false;
            _sprintAnimScale = 1f;
            _reloadSpeedScale = 1f;
            _wasReloadingLastFrame = false;
            _wasGroundedLastFrame = true;
            RemoteActionRpcReceivedCount = 0;
            LastRemoteActionKind = SoldierActionKind.None;
            LastRemoteActionVariant = 0;
            LastRemoteActionFlag = false;
#if LS_HAS_NGO
            _lastSentExtended = default;
#endif

            _tacticalRigDriver?.ResetRigState();
            _weaponIkDriver?.ResetDriver();
            ApplyAnimatorParameters(in _currentSnapshot);
        }

        private ThirdPersonPostureSnapshot StepRemoteSmoothing(float dt)
        {
            _lastRemoteStepFrame = Time.frameCount;
            if (_fullClipActionOverrideTimer > 0f && dt > 0f)
                _fullClipActionOverrideTimer = Mathf.Max(0f, _fullClipActionOverrideTimer - dt);
            if (_combatFireAimGraceTimer > 0f && dt > 0f)
                _combatFireAimGraceTimer = Mathf.Max(0f, _combatFireAimGraceTimer - dt);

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

            DriveBodyVisuals(in _currentSnapshot, isMeleeShoving: false, dt: dt);
            return _currentSnapshot;
        }

        private void DriveBodyVisuals(in ThirdPersonPostureSnapshot snapshot, bool isMeleeShoving = false, float dt = 0f)
        {
            ApplyAnimatorParameters(in snapshot, dt);
            bool isProne = (snapshot.Flags & ThirdPersonStanceFlags.Prone) != 0;
            bool isSliding = (snapshot.Flags & ThirdPersonStanceFlags.Sliding) != 0;
            bool isDowned = (snapshot.Flags & ThirdPersonStanceFlags.Downed) != 0;
            bool isSprinting = (snapshot.Flags & ThirdPersonStanceFlags.Sprinting) != 0;
            bool isAds = (snapshot.Flags & ThirdPersonStanceFlags.AimingAds) != 0;
            bool isReloading = (snapshot.Flags & ThirdPersonStanceFlags.Reloading) != 0;
            bool hasActiveUpperAction = isReloading || _fullClipActionOverrideTimer > 0f || _combatFireAimGraceTimer > 0f;
            bool isSprintingFree = isSprinting && !isAds && !hasActiveUpperAction;
            float planarSpeed = Mathf.Sqrt(snapshot.SmoothedMoveX * snapshot.SmoothedMoveX + snapshot.SmoothedMoveY * snapshot.SmoothedMoveY);
            bool isFreeRoamMoving = _isThirdPersonFreeRoam && !isAds && !hasActiveUpperAction && planarSpeed > 0.12f;
            bool isLateralFreeLocomotion = !isAds && !hasActiveUpperAction && Mathf.Abs(snapshot.SmoothedMoveX) > 0.12f;
            bool suppressIk = isProne
                || isSliding
                || isDowned
                || isReloading
                || _extendedIsRolling
                || _extendedIsDead
                || _fullClipActionOverrideTimer > 0f;
            bool followChestLocomotion = !suppressIk && (isSprintingFree || isLateralFreeLocomotion || isFreeRoamMoving);
            bool isSprintCarry = !suppressIk && isSprintingFree;
            _weaponIkDriver?.ApplyPosture(in snapshot);
            _tacticalRigDriver?.ApplyPosture(in snapshot, isMeleeShoving, suppressIk, _extendedIsDead, followChestLocomotion, isSprintCarry);
            if (_tacticalRigDriver != null && dt > 0f)
                _tacticalRigDriver.TickRigImmediate(dt);
        }

        private void ApplyAnimatorParameters(in ThirdPersonPostureSnapshot snapshot, float dt = 0f)
        {
            if (!HasActiveAnimatorController())
                return;

            bool isCrouching = (snapshot.Flags & ThirdPersonStanceFlags.Crouching) != 0;
            bool isSprinting = (snapshot.Flags & ThirdPersonStanceFlags.Sprinting) != 0;
            bool isAds = (snapshot.Flags & ThirdPersonStanceFlags.AimingAds) != 0;
            bool isReloading = (snapshot.Flags & ThirdPersonStanceFlags.Reloading) != 0;
            bool isDowned = (snapshot.Flags & ThirdPersonStanceFlags.Downed) != 0;
            bool isProne = (snapshot.Flags & ThirdPersonStanceFlags.Prone) != 0;
            bool isSliding = (snapshot.Flags & ThirdPersonStanceFlags.Sliding) != 0;
            bool isGrounded = (snapshot.Flags & ThirdPersonStanceFlags.Airborne) == 0;
            float speed = Mathf.Clamp01(Mathf.Sqrt(snapshot.SmoothedMoveX * snapshot.SmoothedMoveX + snapshot.SmoothedMoveY * snapshot.SmoothedMoveY));

            bool reachSprintRing = isSprinting && !isAds && !isCrouching && !isProne && !isDowned;
            bool useStrafeLocomotion = (isAds
                || _combatFireAimGraceTimer > 0f
                || ((!_isThirdPersonFreeRoam || _isThirdPersonCombatStrafe) && speed > 0.05f))
                && !isDowned
                && !isSprinting;

            float targetLocoScale = 1.0f;
            if (speed > 0.005f)
            {
                if (reachSprintRing)
                {
                    targetLocoScale = 1.45f;
                }
                else if (isCrouching)
                {
                    float targetCrouchMag = Mathf.Clamp01(speed / 0.345f) * 0.60f;
                    targetLocoScale = targetCrouchMag / speed;
                }
                else if (!isProne && !isDowned)
                {
                    float targetStandMag = speed <= 0.35f
                        ? speed * (0.50f / 0.35f)
                        : 0.50f + Mathf.Clamp01((speed - 0.35f) / 0.34f) * 0.50f;
                    targetLocoScale = targetStandMag / speed;
                }
            }

            _sprintAnimScale = dt > 0f
                ? Mathf.MoveTowards(_sprintAnimScale, targetLocoScale, dt * 10f)
                : targetLocoScale;

            if (_hasMoveX) _bodyAnimator.SetFloat(HashMoveX, snapshot.SmoothedMoveX * _sprintAnimScale);
            if (_hasMoveY) _bodyAnimator.SetFloat(HashMoveY, snapshot.SmoothedMoveY * _sprintAnimScale);
            if (_hasMoveSpeed) _bodyAnimator.SetFloat(HashMoveSpeed, speed);
            if (_hasSpeed) _bodyAnimator.SetFloat(HashSpeed, speed);
            if (_hasCrouchFloat) _bodyAnimator.SetFloat(HashCrouch, snapshot.CrouchWeight);
            if (_hasCrouchBool) _bodyAnimator.SetBool(HashCrouch, isCrouching);
            if (_hasIsCrouching) _bodyAnimator.SetBool(HashIsCrouching, isCrouching);
            if (_hasIsSprinting) _bodyAnimator.SetBool(HashIsSprinting, isSprinting);
            if (_hasIsAds) _bodyAnimator.SetBool(HashIsAds, isAds && !isDowned);
            if (_hasIsAiming) _bodyAnimator.SetBool(HashIsAiming, useStrafeLocomotion);
            if (_hasIsReloading) _bodyAnimator.SetBool(HashIsReloading, isReloading);
            if (_hasReloadSpeed) _bodyAnimator.SetFloat(HashReloadSpeed, _reloadSpeedScale);
            if (_hasIsProne) _bodyAnimator.SetBool(HashIsProne, isProne);
            if (_hasIsSliding) _bodyAnimator.SetBool(HashIsSliding, isSliding);
            if (_hasIsRolling) _bodyAnimator.SetBool(HashIsRolling, _extendedIsRolling);
            if (_hasDownedBool) _bodyAnimator.SetBool(HashDowned, isDowned);
            if (_hasIsDowned) _bodyAnimator.SetBool(HashIsDowned, isDowned);
            if (_hasIsDead) _bodyAnimator.SetBool(HashIsDead, _extendedIsDead);
            if (_hasIsReviving) _bodyAnimator.SetBool(HashIsReviving, _extendedIsReviving);
            if (_hasIsWounded) _bodyAnimator.SetBool(HashIsWounded, _extendedIsWounded);
            if (_hasIsRelaxedIdle) _bodyAnimator.SetBool(HashIsRelaxedIdle, _extendedIsRelaxedIdle);
            if (_hasIsGrounded) _bodyAnimator.SetBool(HashIsGrounded, isGrounded);
            if (_hasVerticalVelocity) _bodyAnimator.SetFloat(HashVerticalVelocity, _extendedVerticalVelocity);
            if (_hasAimPitch) _bodyAnimator.SetFloat(HashAimPitch, snapshot.TotalAimPitchDeg / ThirdPersonPostureState.MaxAimPitchDegrees);
            if (_hasWeaponType) _bodyAnimator.SetInteger(HashWeaponType, (int)_extendedWeaponType);
            if (_hasTurnAngle) _bodyAnimator.SetFloat(HashTurnAngle, _extendedTurnAngleDeg);

            if (!isReloading && _wasReloadingLastFrame && _hasTrigReload)
                _bodyAnimator.ResetTrigger(HashTrigReload);
            _wasReloadingLastFrame = isReloading;

            if (!_wasGroundedLastFrame && isGrounded)
            {
                if (_hasTrigJump) _bodyAnimator.ResetTrigger(HashTrigJump);
                if (_hasTrigJumpInPlace) _bodyAnimator.ResetTrigger(HashTrigJumpInPlace);
            }
            _wasGroundedLastFrame = isGrounded;

            if ((speed > 0.10f || isAimingState(isAds, isReloading, isSprinting, isCrouching, isProne)) && _hasTrigIdleBreak)
                _bodyAnimator.ResetTrigger(HashTrigIdleBreak);

            if (_hasStance)
            {
                int stanceInt = _extendedIsDead
                    ? (int)SoldierStanceKind.Dead
                    : (isDowned ? (int)SoldierStanceKind.Downed
                    : (_extendedIsRolling ? (int)SoldierStanceKind.Rolling
                    : (isSliding ? (int)SoldierStanceKind.Sliding
                    : (!isGrounded ? (int)SoldierStanceKind.Airborne
                    : (isProne ? (int)SoldierStanceKind.Prone
                    : (isCrouching ? (int)SoldierStanceKind.Crouching : (int)SoldierStanceKind.Standing))))));
                _bodyAnimator.SetInteger(HashStance, stanceInt);
            }

            if (_upperBodyLayerIndex >= 0 && _upperBodyLayerIndex < _bodyAnimator.layerCount)
            {
                bool hasActiveUpperAction = isReloading || _fullClipActionOverrideTimer > 0f || _combatFireAimGraceTimer > 0f;
                bool isSprintingFree = isSprinting && !isAds && !hasActiveUpperAction;
                bool isFreeRoamMoving = _isThirdPersonFreeRoam && !isAds && !hasActiveUpperAction && speed > 0.12f;
                bool isLateralFreeLocomotion = !isAds && !hasActiveUpperAction && Mathf.Abs(snapshot.SmoothedMoveX) > 0.12f;
                bool hasProneUpperClips = _extendedWeaponType == SoldierWeaponType.Sidearm
                    || _extendedWeaponType == SoldierWeaponType.SidearmAlt
                    || _extendedWeaponType == SoldierWeaponType.DualSidearm
                    || _extendedWeaponType == SoldierWeaponType.AssaultRifle
                    || _extendedWeaponType == SoldierWeaponType.Rifle
                    || _extendedWeaponType == SoldierWeaponType.Heavy;
                bool suppressUpperLayer = _extendedIsDead
                    || _extendedIsRolling
                    || isSliding
                    || isSprintingFree
                    || isLateralFreeLocomotion
                    || isFreeRoamMoving
                    || ((isProne || isDowned) && !hasProneUpperClips);
                float targetUpperWeight = suppressUpperLayer ? 0f : 1f;
                _upperBodyLayerWeight = dt > 0f
                    ? Mathf.MoveTowards(_upperBodyLayerWeight, targetUpperWeight, dt * 12f)
                    : targetUpperWeight;
                _bodyAnimator.SetLayerWeight(_upperBodyLayerIndex, _upperBodyLayerWeight);
            }
        }

        private static bool isAimingState(bool isAds, bool isReloading, bool isSprinting, bool isCrouching, bool isProne)
        {
            return isAds || isReloading || isSprinting || isCrouching || isProne;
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
            _hasSpeed = false;
            _hasStance = false;
            _hasCrouchFloat = false;
            _hasCrouchBool = false;
            _hasIsCrouching = false;
            _hasIsSprinting = false;
            _hasIsAds = false;
            _hasIsAiming = false;
            _hasIsReloading = false;
            _hasReloadSpeed = false;
            _hasIsProne = false;
            _hasIsSliding = false;
            _hasIsRolling = false;
            _hasDownedBool = false;
            _hasIsDowned = false;
            _hasIsDead = false;
            _hasIsReviving = false;
            _hasIsWounded = false;
            _hasIsRelaxedIdle = false;
            _hasIsGrounded = false;
            _hasVerticalVelocity = false;
            _hasAimPitch = false;
            _hasWeaponArchetype = false;
            _hasWeaponType = false;
            _hasTurnAngle = false;
            _hasFireVariant = false;
            _hasMeleeVariant = false;
            _hasThrowVariant = false;
            _hasDamageDir = false;
            _hasDeathVariant = false;
            _hasEquipActionId = false;
            _hasMiscActionId = false;
            _hasSocialId = false;
            _hasTrigFire = false;
            _hasTrigReload = false;
            _hasTrigMelee = false;
            _hasTrigThrowGrenade = false;
            _hasTrigJump = false;
            _hasTrigJumpInPlace = false;
            _hasTrigRoll = false;
            _hasTrigHitReact = false;
            _hasTrigDeath = false;
            _hasTrigRevive = false;
            _hasTrigEquip = false;
            _hasTrigMisc = false;
            _hasTrigSocial = false;
            _hasTrigSocialFullBody = false;
            _hasTrigIdleBreak = false;
            _upperBodyLayerIndex = -1;

            if (_bodyAnimator == null || _bodyAnimator.runtimeAnimatorController == null)
                return;

            int upperIdx = _bodyAnimator.GetLayerIndex("UpperBody");
            if (upperIdx < 0) upperIdx = _bodyAnimator.GetLayerIndex("UpperBodyWeapon");
            _upperBodyLayerIndex = upperIdx;

            AnimatorControllerParameter[] parameters = _bodyAnimator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                int hash = parameters[i].nameHash;
                AnimatorControllerParameterType type = parameters[i].type;

                if (hash == HashMoveX && type == AnimatorControllerParameterType.Float) _hasMoveX = true;
                else if (hash == HashMoveY && type == AnimatorControllerParameterType.Float) _hasMoveY = true;
                else if (hash == HashMoveSpeed && type == AnimatorControllerParameterType.Float) _hasMoveSpeed = true;
                else if (hash == HashSpeed && type == AnimatorControllerParameterType.Float) _hasSpeed = true;
                else if (hash == HashStance && type == AnimatorControllerParameterType.Int) _hasStance = true;
                else if (hash == HashCrouch && type == AnimatorControllerParameterType.Float) _hasCrouchFloat = true;
                else if (hash == HashCrouch && type == AnimatorControllerParameterType.Bool) _hasCrouchBool = true;
                else if (hash == HashIsCrouching && type == AnimatorControllerParameterType.Bool) _hasIsCrouching = true;
                else if (hash == HashIsSprinting && type == AnimatorControllerParameterType.Bool) _hasIsSprinting = true;
                else if (hash == HashIsAds && type == AnimatorControllerParameterType.Bool) _hasIsAds = true;
                else if (hash == HashIsAiming && type == AnimatorControllerParameterType.Bool) _hasIsAiming = true;
                else if (hash == HashIsReloading && type == AnimatorControllerParameterType.Bool) _hasIsReloading = true;
                else if (hash == HashReloadSpeed && type == AnimatorControllerParameterType.Float) _hasReloadSpeed = true;
                else if (hash == HashIsProne && type == AnimatorControllerParameterType.Bool) _hasIsProne = true;
                else if (hash == HashIsSliding && type == AnimatorControllerParameterType.Bool) _hasIsSliding = true;
                else if (hash == HashIsRolling && type == AnimatorControllerParameterType.Bool) _hasIsRolling = true;
                else if (hash == HashDowned && type == AnimatorControllerParameterType.Bool) _hasDownedBool = true;
                else if (hash == HashIsDowned && type == AnimatorControllerParameterType.Bool) _hasIsDowned = true;
                else if (hash == HashIsDead && type == AnimatorControllerParameterType.Bool) _hasIsDead = true;
                else if (hash == HashIsReviving && type == AnimatorControllerParameterType.Bool) _hasIsReviving = true;
                else if (hash == HashIsWounded && type == AnimatorControllerParameterType.Bool) _hasIsWounded = true;
                else if (hash == HashIsRelaxedIdle && type == AnimatorControllerParameterType.Bool) _hasIsRelaxedIdle = true;
                else if (hash == HashIsGrounded && type == AnimatorControllerParameterType.Bool) _hasIsGrounded = true;
                else if (hash == HashVerticalVelocity && type == AnimatorControllerParameterType.Float) _hasVerticalVelocity = true;
                else if (hash == HashAimPitch && type == AnimatorControllerParameterType.Float) _hasAimPitch = true;
                else if (hash == HashWeaponArchetype && type == AnimatorControllerParameterType.Int) _hasWeaponArchetype = true;
                else if (hash == HashWeaponType && type == AnimatorControllerParameterType.Int) _hasWeaponType = true;
                else if (hash == HashTurnAngle && type == AnimatorControllerParameterType.Float) _hasTurnAngle = true;
                else if (hash == HashFireVariant && type == AnimatorControllerParameterType.Int) _hasFireVariant = true;
                else if (hash == HashMeleeVariant && type == AnimatorControllerParameterType.Int) _hasMeleeVariant = true;
                else if (hash == HashThrowVariant && type == AnimatorControllerParameterType.Int) _hasThrowVariant = true;
                else if (hash == HashDamageDir && type == AnimatorControllerParameterType.Int) _hasDamageDir = true;
                else if (hash == HashDeathVariant && type == AnimatorControllerParameterType.Int) _hasDeathVariant = true;
                else if (hash == HashEquipActionId && type == AnimatorControllerParameterType.Int) _hasEquipActionId = true;
                else if (hash == HashMiscActionId && type == AnimatorControllerParameterType.Int) _hasMiscActionId = true;
                else if (hash == HashSocialId && type == AnimatorControllerParameterType.Int) _hasSocialId = true;
                else if (hash == HashTrigFire && type == AnimatorControllerParameterType.Trigger) _hasTrigFire = true;
                else if (hash == HashTrigReload && type == AnimatorControllerParameterType.Trigger) _hasTrigReload = true;
                else if (hash == HashTrigMelee && type == AnimatorControllerParameterType.Trigger) _hasTrigMelee = true;
                else if (hash == HashTrigThrowGrenade && type == AnimatorControllerParameterType.Trigger) _hasTrigThrowGrenade = true;
                else if (hash == HashTrigJump && type == AnimatorControllerParameterType.Trigger) _hasTrigJump = true;
                else if (hash == HashTrigJumpInPlace && type == AnimatorControllerParameterType.Trigger) _hasTrigJumpInPlace = true;
                else if (hash == HashTrigRoll && type == AnimatorControllerParameterType.Trigger) _hasTrigRoll = true;
                else if (hash == HashTrigHitReact && type == AnimatorControllerParameterType.Trigger) _hasTrigHitReact = true;
                else if (hash == HashTrigDeath && type == AnimatorControllerParameterType.Trigger) _hasTrigDeath = true;
                else if (hash == HashTrigRevive && type == AnimatorControllerParameterType.Trigger) _hasTrigRevive = true;
                else if (hash == HashTrigEquip && type == AnimatorControllerParameterType.Trigger) _hasTrigEquip = true;
                else if (hash == HashTrigMisc && type == AnimatorControllerParameterType.Trigger) _hasTrigMisc = true;
                else if (hash == HashTrigSocial && type == AnimatorControllerParameterType.Trigger) _hasTrigSocial = true;
                else if (hash == HashTrigSocialFullBody && type == AnimatorControllerParameterType.Trigger) _hasTrigSocialFullBody = true;
                else if (hash == HashTrigIdleBreak && type == AnimatorControllerParameterType.Trigger) _hasTrigIdleBreak = true;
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
            NetworkManager nm = NetworkManager != null ? NetworkManager : NetworkManager.Singleton;
            bool isListening = nm != null && nm.IsListening;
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
                _netExtendedAnim.OnValueChanged -= HandleNetExtendedAnimChanged;
                _isNetSubscribed = false;
            }
#endif
        }

        private void ResetTransientUpperBodyTriggers()
        {
            if (_bodyAnimator == null) return;
            if (_hasTrigFire) _bodyAnimator.ResetTrigger(HashTrigFire);
            if (_hasTrigReload) _bodyAnimator.ResetTrigger(HashTrigReload);
            if (_hasTrigMelee) _bodyAnimator.ResetTrigger(HashTrigMelee);
            if (_hasTrigThrowGrenade) _bodyAnimator.ResetTrigger(HashTrigThrowGrenade);
            if (_hasTrigEquip) _bodyAnimator.ResetTrigger(HashTrigEquip);
            if (_hasTrigMisc) _bodyAnimator.ResetTrigger(HashTrigMisc);
            if (_hasTrigSocial) _bodyAnimator.ResetTrigger(HashTrigSocial);
        }

        private void ExecuteSoldierActionLocal(SoldierActionKind kind, byte variantId, bool flag)
        {
            if (!HasActiveAnimatorController())
                return;

            switch (kind)
            {
                case SoldierActionKind.Fire:
                    _combatFireAimGraceTimer = Mathf.Max(_combatFireAimGraceTimer, 0.58f);
                    if (_hasFireVariant) _bodyAnimator.SetInteger(HashFireVariant, variantId);
                    if (_hasTrigFire) _bodyAnimator.SetTrigger(HashTrigFire);
                    break;
                case SoldierActionKind.Reload:
                    ResetTransientUpperBodyTriggers();
                    if (_hasIsReloading) _bodyAnimator.SetBool(HashIsReloading, true);
                    if (_hasTrigReload) _bodyAnimator.SetTrigger(HashTrigReload);
                    break;
                case SoldierActionKind.Melee:
                    ResetTransientUpperBodyTriggers();
                    _fullClipActionOverrideTimer = Mathf.Max(_fullClipActionOverrideTimer, 0.50f);
                    if (_hasMeleeVariant) _bodyAnimator.SetInteger(HashMeleeVariant, variantId);
                    if (_hasTrigMelee) _bodyAnimator.SetTrigger(HashTrigMelee);
                    break;
                case SoldierActionKind.ThrowGrenade:
                    ResetTransientUpperBodyTriggers();
                    _fullClipActionOverrideTimer = Mathf.Max(_fullClipActionOverrideTimer, 0.60f);
                    if (_hasThrowVariant) _bodyAnimator.SetInteger(HashThrowVariant, variantId);
                    if (_hasTrigThrowGrenade) _bodyAnimator.SetTrigger(HashTrigThrowGrenade);
                    break;
                case SoldierActionKind.Jump:
                    if (flag && _hasTrigJumpInPlace) _bodyAnimator.SetTrigger(HashTrigJumpInPlace);
                    else if (_hasTrigJump) _bodyAnimator.SetTrigger(HashTrigJump);
                    break;
                case SoldierActionKind.Roll:
                    ResetTransientUpperBodyTriggers();
                    _fullClipActionOverrideTimer = Mathf.Max(_fullClipActionOverrideTimer, TacticalRollDomain.RollDurationSeconds);
                    if (_hasTrigRoll) _bodyAnimator.SetTrigger(HashTrigRoll);
                    break;
                case SoldierActionKind.HitReact:
                    if (_hasDamageDir) _bodyAnimator.SetInteger(HashDamageDir, variantId);
                    if (_hasTrigHitReact) _bodyAnimator.SetTrigger(HashTrigHitReact);
                    break;
                case SoldierActionKind.Equip:
                    ResetTransientUpperBodyTriggers();
                    _fullClipActionOverrideTimer = Mathf.Max(_fullClipActionOverrideTimer, 0.38f);
                    if (_hasEquipActionId) _bodyAnimator.SetInteger(HashEquipActionId, variantId);
                    if (_hasTrigEquip) _bodyAnimator.SetTrigger(HashTrigEquip);
                    break;
                case SoldierActionKind.Misc:
                    ResetTransientUpperBodyTriggers();
                    _fullClipActionOverrideTimer = Mathf.Max(_fullClipActionOverrideTimer, 0.60f);
                    if (_hasMiscActionId) _bodyAnimator.SetInteger(HashMiscActionId, variantId);
                    if (_hasTrigMisc) _bodyAnimator.SetTrigger(HashTrigMisc);
                    break;
                case SoldierActionKind.Social:
                    ResetTransientUpperBodyTriggers();
                    _fullClipActionOverrideTimer = Mathf.Max(_fullClipActionOverrideTimer, 1.60f);
                    if (_hasSocialId) _bodyAnimator.SetInteger(HashSocialId, variantId);
                    if (flag && _hasTrigSocialFullBody) _bodyAnimator.SetTrigger(HashTrigSocialFullBody);
                    else if (_hasTrigSocial) _bodyAnimator.SetTrigger(HashTrigSocial);
                    break;
                case SoldierActionKind.Death:
                    ResetTransientUpperBodyTriggers();
                    _extendedIsDead = true;
                    _fullClipActionOverrideTimer = 2.0f;
                    if (_hasIsDead) _bodyAnimator.SetBool(HashIsDead, true);
                    if (_hasDeathVariant) _bodyAnimator.SetInteger(HashDeathVariant, variantId);
                    if (_hasTrigDeath) _bodyAnimator.SetTrigger(HashTrigDeath);
                    break;
                case SoldierActionKind.Revive:
                    _extendedIsDead = false;
                    if (_hasIsDead) _bodyAnimator.SetBool(HashIsDead, false);
                    if (_hasTrigRevive) _bodyAnimator.SetTrigger(HashTrigRevive);
                    break;
                case SoldierActionKind.IdleBreak:
                    if (_hasTrigIdleBreak) _bodyAnimator.SetTrigger(HashTrigIdleBreak);
                    break;
            }
        }

        private void BroadcastSoldierActionIfOwner(SoldierActionKind kind, byte variantId, bool flag)
        {
#if LS_HAS_NGO
            if (!IsSpawned || !IsOwner)
                return;

            byte flagByte = flag ? (byte)1 : (byte)0;
            if (IsServer)
                BroadcastSoldierActionClientRpc((byte)kind, variantId, flagByte);
            else
                SubmitSoldierActionServerRpc((byte)kind, variantId, flagByte);
#endif
        }

#if LS_HAS_NGO
        private ThirdPersonExtendedAnimNetPayload BuildExtendedNetPayload()
        {
            byte extFlags = 0;
            if (_extendedIsRolling) extFlags |= 1 << 0;
            if (_extendedIsWounded) extFlags |= 1 << 1;
            if (_extendedIsRelaxedIdle) extFlags |= 1 << 2;
            if (_extendedIsDead) extFlags |= 1 << 3;
            if (_extendedIsReviving) extFlags |= 1 << 4;

            float clampedTurn = Mathf.Clamp(_extendedTurnAngleDeg, -90f, 90f);
            float clampedVelY = Mathf.Clamp(_extendedVerticalVelocity, -20f, 20f);

            return new ThirdPersonExtendedAnimNetPayload
            {
                WeaponType = (byte)_extendedWeaponType,
                TurnAngleQuant = (sbyte)Mathf.RoundToInt(clampedTurn),
                VerticalVelocityQuant = (sbyte)Mathf.RoundToInt(clampedVelY * 6f),
                ExtendedFlags = extFlags
            };
        }

        private void ApplyRemoteExtendedPayload(in ThirdPersonExtendedAnimNetPayload payload)
        {
            _extendedWeaponType = (SoldierWeaponType)payload.WeaponType;
            _extendedTurnAngleDeg = payload.TurnAngleQuant;
            _extendedVerticalVelocity = payload.VerticalVelocityQuant / 6f;
            _extendedIsRolling = (payload.ExtendedFlags & (1 << 0)) != 0;
            _extendedIsWounded = (payload.ExtendedFlags & (1 << 1)) != 0;
            _extendedIsRelaxedIdle = (payload.ExtendedFlags & (1 << 2)) != 0;
            _extendedIsDead = (payload.ExtendedFlags & (1 << 3)) != 0;
            _extendedIsReviving = (payload.ExtendedFlags & (1 << 4)) != 0;
        }
#endif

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
