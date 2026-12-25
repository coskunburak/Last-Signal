using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S024 Third-Person Remote Player Puppet Presenter.
    /// Consumes 100ms-buffered snapshots via <see cref="CoopRemotePlayerInterpolationBuffer"/>,
    /// drives <see cref="CoopPlayerAnimatorDriver"/> and procedural fallback soldier rig,
    /// equips active 3P weapons + Overclock visuals on Layer 0 with shadows enabled,
    /// renders teammate flashlight spot + shared volumetric cone, and plays remote muzzle flash bursts.
    /// Zero steady-state GC allocations.
    /// </summary>
    public sealed class CoopRemotePlayerPresenter : MonoBehaviour
    {
        private const int DefaultWorldLayer = 0;
        private const float MaxAimPitchDeg = 75f;
        private const float MuzzleFlashDurationSeconds = 0.055f;
        private const float ReferenceRunSpeedMps = 5.4f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        private static readonly int BlendId = Shader.PropertyToID("_Blend");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");

        private static readonly Color[] SlotAccentColors =
        {
            new Color(0.22f, 0.56f, 0.92f, 1f),
            new Color(0.20f, 0.78f, 0.45f, 1f),
            new Color(0.92f, 0.65f, 0.18f, 1f),
            new Color(0.90f, 0.30f, 0.36f, 1f)
        };

        private static readonly Color StandingTorsoBaseColor = new Color(0.22f, 0.25f, 0.29f, 1f);
        private static readonly Color BleedingCrimsonColor = new Color(0.84f, 0.08f, 0.10f, 1f);
        private static readonly Color BleedingReducedGoreAmberColor = new Color(0.94f, 0.64f, 0.12f, 1f);
        private static readonly Color Tier1OverclockEmission = new Color(0.16f, 0.62f, 1.05f, 1f);
        private static readonly Color Tier2OverclockEmission = new Color(0.86f, 0.24f, 0.98f, 1f);
        private static readonly Color Tier3OverclockEmission = new Color(1.12f, 0.48f, 0.14f, 1f);
        private static readonly Color WonderCyanEmission = new Color(0.14f, 0.78f, 0.98f, 1f);
        private static readonly Color Tier1BaseTint = new Color(0.28f, 0.58f, 0.88f, 1f);
        private static readonly Color Tier2BaseTint = new Color(0.74f, 0.30f, 0.86f, 1f);
        private static readonly Color Tier3BaseTint = new Color(0.92f, 0.48f, 0.20f, 1f);
        private static readonly Color WonderBaseTint = new Color(0.22f, 0.74f, 0.90f, 1f);

        private static readonly Vector3 HipSocketLocalPos = new Vector3(0.24f, 0.02f, 0.30f);
        private static readonly Vector3 AdsSocketLocalPos = new Vector3(0.10f, 0.10f, 0.36f);
        private static readonly Vector3 PrefabMountHipOffset = Vector3.zero;
        private static readonly Vector3 PrefabMountAdsOffset = new Vector3(-0.04f, 0.03f, 0.05f);

        // Process-wide shared static assets (never destroyed in OnDestroy).
        private static Mesh _sharedConeMesh;
        private static Material _sharedFlashlightConeMat;
        private static Shader _cachedUrpLitShader;
        private static Shader _cachedUrpUnlitShader;

        // Scratch lists used strictly during one-time rig / weapon instantiation (zero steady-state GC).
        private static readonly List<Collider> _colliderScratch = new List<Collider>(8);
        private static readonly List<AudioListener> _audioListenerScratch = new List<AudioListener>(2);
        private static readonly List<Renderer> _rendererScratch = new List<Renderer>(16);

        private readonly CoopRemotePlayerInterpolationBuffer _interpolationBuffer =
            new CoopRemotePlayerInterpolationBuffer(
                CoopRemotePlayerInterpolationConstants.DefaultBufferCapacity,
                CoopRemotePlayerInterpolationConstants.DefaultInterpolationDelaySeconds);

        private readonly GameObject[] _cachedWeaponInstances = new GameObject[CoopWeaponIndexMap.WeaponCount];
        private readonly Transform[] _cachedWeaponMuzzles = new Transform[CoopWeaponIndexMap.WeaponCount];
        private readonly CoopWeaponViewModelRig[] _cachedWeaponRigs = new CoopWeaponViewModelRig[CoopWeaponIndexMap.WeaponCount];
        private readonly Renderer[][] _cachedWeaponRenderers = new Renderer[CoopWeaponIndexMap.WeaponCount][];

        private MaterialPropertyBlock _slotAccentMpb;
        private MaterialPropertyBlock _bleedingMpb;
        private MaterialPropertyBlock _weaponOverclockMpb;
        private MaterialPropertyBlock _muzzleFlashMpb;

        private CoopPolygonThemeCatalog _themeCatalog;
        private CoopVfxPoolManager _vfxPoolManager;
        private BalanceCatalog _balanceCatalog;
        private bool _useFemaleVariant;
        private bool _isInitialized;

        // Rig references
        private GameObject _soldierBodyRoot;
        private CoopPlayerAnimatorDriver _animatorDriver;
        private Transform _upperBodyAimBone;
        private Transform _rightHandWeaponSocket;
        private Transform _weaponMountRoot;
        private bool _usingPrefabBody;

        // Procedural fallback rig references
        private Transform _visualRoot;
        private Transform _fallbackUpperBodyAimPivot;
        private Transform _fallbackRightHandWeaponSocket;
        private Renderer _torsoRenderer;
        private Renderer _visorRenderer;

        // Flashlight & volumetric cone
        private Transform _flashlightAnchor;
        private Light _flashlightSpotLight;
        private MeshFilter _flashlightConeMeshFilter;
        private MeshRenderer _flashlightConeRenderer;

        // Muzzle flash burst
        private GameObject _muzzleFlashBurstRoot;
        private Transform _muzzleFlashBurstTransform;
        private Light _muzzleFlashPointLight;
        private MeshRenderer _muzzleFlashQuadRenderer;
        private float _muzzleFlashBurstRemaining;
        private int _lastMuzzleDecayFrame = -1;
        private uint _remoteShotVfxSeq;

        // S028 Downed Revive Interactable
        private GameObject _reviveAnchorRoot;
        private CoopDownedTeammateInteractable _downedInteractable;
        private CapsuleCollider _reviveTriggerCollider;

        // Per-instance runtime materials (destroyed in OnDestroy)
        private Material _runtimeBodyLitMat;
        private Material _runtimeWeaponMetalMat;
        private Material _runtimeMuzzleBurstMat;

        // Edge / dirty tracking
        private byte _appliedWeaponIndex = byte.MaxValue;
        private OverclockTier _appliedOverclockTier = (OverclockTier)byte.MaxValue;
        private bool _wasReloading;
        private bool _wasBleeding;
        private bool _hasLastInterpolateRenderTime;
        private double _lastInterpolateRenderTime;

        public byte PlayerSlot { get; private set; } = 1;
        public CoopRemotePlayerInterpolationBuffer InterpolationBuffer => _interpolationBuffer;
        public bool HasInterpolatedState { get; private set; }
        public InterpolatedRemotePlayerState CurrentState { get; private set; }
        public double InterpolationDelaySeconds
        {
            get => _interpolationBuffer.InterpolationDelaySeconds;
            set => _interpolationBuffer.InterpolationDelaySeconds = value;
        }
        public long TotalSnapshotsPushed { get; private set; }
        public long TotalInterpolations { get; private set; }
        public float CurrentAppliedYawDeg { get; private set; }
        public float CurrentAppliedPitchDeg { get; private set; }
        public float CurrentAimPitchNormalized { get; private set; }
        public byte ActiveWeaponIndex { get; private set; }
        public WeaponId ActiveWeaponId => CoopWeaponIndexMap.FromByte(ActiveWeaponIndex);
        public OverclockTier ActiveOverclockTier { get; private set; }
        public GameObject ActiveWeaponObject { get; private set; }
        public Transform ActiveWeaponMuzzleSocket { get; private set; }
        public Light FlashlightSpotLight => _flashlightSpotLight;
        public MeshRenderer FlashlightConeRenderer => _flashlightConeRenderer;
        public MeshFilter FlashlightConeMeshFilter => _flashlightConeMeshFilter;
        public bool IsFlashlightActive => _flashlightSpotLight != null && _flashlightSpotLight.enabled;
        public Vector3 FlashlightOrigin => _flashlightAnchor != null
            ? _flashlightAnchor.position
            : transform.position + Vector3.up * 1.4f;
        public Vector3 FlashlightForward => _flashlightAnchor != null
            ? _flashlightAnchor.forward
            : transform.forward;
        public CoopPlayerAnimatorDriver AnimatorDriver => _animatorDriver;
        public long MuzzleFlashCount { get; private set; }
        public WeaponId LastMuzzleFlashWeaponId { get; private set; }
        public OverclockTier LastMuzzleFlashOverclockTier { get; private set; }
        public bool IsMuzzleFlashBurstActive =>
            _muzzleFlashBurstRemaining > 0f &&
            _muzzleFlashBurstRoot != null &&
            _muzzleFlashBurstRoot.activeSelf;
        public CoopDownedTeammateInteractable DownedInteractable => _downedInteractable;
        public Vector3 SpectatorFocusPosition => transform.position + Vector3.up * 1.45f;

        private void Awake()
        {
            EnsurePropertyBlocks();
            if (!_isInitialized)
                Initialize(PlayerSlot, _themeCatalog, _vfxPoolManager, _balanceCatalog, _useFemaleVariant);
        }

        public void Initialize(
            byte playerSlot,
            CoopPolygonThemeCatalog themeCatalog = null,
            CoopVfxPoolManager vfxPoolManager = null,
            BalanceCatalog balanceCatalog = null,
            bool useFemaleVariant = false)
        {
            EnsurePropertyBlocks();
            byte clampedSlot = (byte)Mathf.Clamp(playerSlot, 1, CoopSnapshotCodec.MaxPlayers);
            bool needsRigRebuild = !_isInitialized ||
                !ReferenceEquals(_themeCatalog, themeCatalog) ||
                _useFemaleVariant != useFemaleVariant;

            PlayerSlot = clampedSlot;
            _themeCatalog = themeCatalog;
            _vfxPoolManager = vfxPoolManager;
            _balanceCatalog = balanceCatalog ?? _balanceCatalog ?? BalanceCatalog.CreateDefaultV2();
            _useFemaleVariant = useFemaleVariant;
            _isInitialized = true;

            if (needsRigRebuild)
            {
                TeardownDynamicRigHierarchy();
                BuildRig();
                BuildReviveInteractable();
                BuildFlashlightRig();
                BuildMuzzleFlashBurst();
            }
            else if (_flashlightConeRenderer != null && _themeCatalog != null && _themeCatalog.TeammateFlashlightConeMaterial != null)
            {
                _flashlightConeRenderer.sharedMaterial = _themeCatalog.TeammateFlashlightConeMaterial;
            }

            _downedInteractable?.Configure(clampedSlot, "P" + clampedSlot, isDowned: false);
            if (_reviveTriggerCollider != null)
                _reviveTriggerCollider.enabled = false;

            ApplySlotAccentMpb();
            ResetPresenter();
            ApplyEquippedWeapon(0, OverclockTier.Tier0, triggerSwapAnimation: false);
        }

        public void PushSnapshot(uint tick, in PlayerSnapshotEntry entry)
        {
            using (CoopProfilerMarkers.RemotePlayerPushSnapshot.Auto())
            {
                if (_interpolationBuffer.PushSnapshot(tick, in entry))
                    TotalSnapshotsPushed++;
            }
        }

        public void Interpolate(double renderTime)
        {
            using (CoopProfilerMarkers.RemotePlayerInterpolate.Auto())
            {
                if (!_isInitialized)
                    Initialize(PlayerSlot, _themeCatalog, _vfxPoolManager, _balanceCatalog, _useFemaleVariant);

                float dt = ResolveDeltaTime(renderTime);
                DecayMuzzleFlashBurst(dt);

                if (!_interpolationBuffer.Sample(renderTime, out InterpolatedRemotePlayerState state))
                    return;

                HasInterpolatedState = true;
                CurrentState = state;
                TotalInterpolations++;

                transform.position = new Vector3(state.Position.X, state.Position.Y, state.Position.Z);
                transform.rotation = Quaternion.Euler(0f, state.YawDeg, 0f);
                CurrentAppliedYawDeg = state.YawDeg;
                CurrentAppliedPitchDeg = state.PitchDeg;

                float clampedPitch = Mathf.Clamp(state.PitchDeg, -MaxAimPitchDeg, MaxAimPitchDeg);
                Vec3 horizontalVelocity = state.HorizontalVelocity;
                CoopPlayerAnimationState animState = CoopPlayerAnimationMapper.BuildState(
                    in horizontalVelocity,
                    state.YawDeg,
                    state.PitchDeg,
                    state.ActiveWeaponId,
                    state.IsAiming,
                    state.IsSprinting,
                    state.IsReloading,
                    state.IsGrounded,
                    state.IsDowned,
                    state.IsDead,
                    state.IsBleeding,
                    state.IsCrouching,
                    ReferenceRunSpeedMps);

                CurrentAimPitchNormalized = animState.AimPitchNormalized;
                _animatorDriver?.ApplyState(in animState, dt);

                if (!_wasReloading && state.IsReloading)
                    _animatorDriver?.TriggerReload();
                _wasReloading = state.IsReloading;

                if (_fallbackUpperBodyAimPivot != null)
                {
                    _fallbackUpperBodyAimPivot.localRotation = (state.IsDowned || state.IsDead)
                        ? Quaternion.identity
                        : Quaternion.Euler(clampedPitch, 0f, 0f);
                }

                ApplyProceduralPosture(in state);
                ApplyBleedingVisual(in state, renderTime);
                ApplyWeaponSocketAdsOffset(state.IsAiming && !state.IsDowned && !state.IsDead);

                bool showBody = !state.IsDead;
                if (_soldierBodyRoot != null && _soldierBodyRoot.activeSelf != showBody)
                    _soldierBodyRoot.SetActive(showBody);
                if (_visualRoot != null && _visualRoot.gameObject.activeSelf != showBody)
                    _visualRoot.gameObject.SetActive(showBody);

                bool reviveInteractableActive = state.IsDowned && !state.IsDead;
                if (_downedInteractable != null && _downedInteractable.IsDowned != reviveInteractableActive)
                    _downedInteractable.SetDownedState(reviveInteractableActive);
                if (_reviveTriggerCollider != null && _reviveTriggerCollider.enabled != reviveInteractableActive)
                    _reviveTriggerCollider.enabled = reviveInteractableActive;

                byte weaponIdx = state.WeaponIndex < CoopWeaponIndexMap.WeaponCount ? state.WeaponIndex : (byte)0;
                if (weaponIdx != _appliedWeaponIndex || state.OverclockTier != _appliedOverclockTier)
                {
                    bool triggerSwap = _appliedWeaponIndex < CoopWeaponIndexMap.WeaponCount && weaponIdx != _appliedWeaponIndex;
                    ApplyEquippedWeapon(weaponIdx, state.OverclockTier, triggerSwap);
                }

                bool flashOn = state.IsFlashlightOn && !state.IsDead;
                SetFlashlightEnabled(flashOn);
            }
        }

        public void TriggerRemoteMuzzleFlash(WeaponId weaponId, OverclockTier overclockTier, Vector3 shotDirection)
        {
            if (!_isInitialized)
                Initialize(PlayerSlot, _themeCatalog, _vfxPoolManager, _balanceCatalog, _useFemaleVariant);

            MuzzleFlashCount++;
            LastMuzzleFlashWeaponId = weaponId;
            LastMuzzleFlashOverclockTier = overclockTier;

            Vector3 dir = shotDirection.sqrMagnitude > 0.0001f ? shotDirection.normalized : transform.forward;
            Vector3 muzzlePos = ActiveWeaponMuzzleSocket != null
                ? ActiveWeaponMuzzleSocket.position
                : (transform.position + Vector3.up * 1.35f + dir * 0.45f);

            if (_muzzleFlashBurstRoot != null)
            {
                Color tint = ResolveFlashTint(weaponId, overclockTier);
                if (_muzzleFlashBurstTransform != null)
                {
                    _muzzleFlashBurstTransform.SetPositionAndRotation(
                        muzzlePos,
                        SafeLookRotation(dir));
                }

                if (_muzzleFlashPointLight != null)
                    _muzzleFlashPointLight.color = tint;

                if (_muzzleFlashQuadRenderer != null)
                {
                    EnsurePropertyBlocks();
                    _muzzleFlashMpb.Clear();
                    _muzzleFlashMpb.SetColor(BaseColorId, tint);
                    _muzzleFlashMpb.SetColor(ColorId, tint);
                    _muzzleFlashQuadRenderer.SetPropertyBlock(_muzzleFlashMpb);
                }

                _muzzleFlashBurstRemaining = MuzzleFlashDurationSeconds;
                _muzzleFlashBurstRoot.SetActive(true);
            }

            if (_vfxPoolManager != null)
            {
                _vfxPoolManager.OnWeaponFired(
                    weaponId,
                    overclockTier,
                    muzzlePos,
                    dir,
                    muzzlePos + dir * 32f,
                    null,
                    ++_remoteShotVfxSeq);
            }

            _animatorDriver?.TriggerFire(CurrentState.IsAiming);
        }

        public void ResetPresenter()
        {
            _interpolationBuffer.Clear();
            HasInterpolatedState = false;
            CurrentState = default;
            TotalSnapshotsPushed = 0L;
            TotalInterpolations = 0L;
            CurrentAppliedYawDeg = 0f;
            CurrentAppliedPitchDeg = 0f;
            CurrentAimPitchNormalized = 0f;
            MuzzleFlashCount = 0L;
            LastMuzzleFlashWeaponId = default;
            LastMuzzleFlashOverclockTier = OverclockTier.Tier0;

            _wasReloading = false;
            _wasBleeding = false;
            _hasLastInterpolateRenderTime = false;
            _lastInterpolateRenderTime = 0.0;
            _muzzleFlashBurstRemaining = 0f;

            if (_muzzleFlashBurstRoot != null)
                _muzzleFlashBurstRoot.SetActive(false);

            SetFlashlightEnabled(false);

            if (_downedInteractable != null)
                _downedInteractable.SetDownedState(false);
            if (_reviveTriggerCollider != null)
                _reviveTriggerCollider.enabled = false;
            if (_soldierBodyRoot != null)
                _soldierBodyRoot.SetActive(true);
            if (_visualRoot != null)
            {
                _visualRoot.gameObject.SetActive(true);
                _visualRoot.localPosition = Vector3.zero;
                _visualRoot.localRotation = Quaternion.identity;
            }

            if (_fallbackUpperBodyAimPivot != null)
                _fallbackUpperBodyAimPivot.localRotation = Quaternion.identity;

            ApplyWeaponSocketAdsOffset(false);
            ApplySlotAccentMpb();
        }

        private void Update()
        {
            if (_muzzleFlashBurstRemaining > 0f && Time.frameCount != _lastMuzzleDecayFrame)
                DecayMuzzleFlashBurst(Time.deltaTime);
        }

        private void OnDisable()
        {
            CoopLightingController.Instance?.UnregisterPlayerFlashlight(_flashlightSpotLight);
            ResetPresenter();
        }

        private void OnDestroy()
        {
            CoopLightingController.Instance?.UnregisterPlayerFlashlight(_flashlightSpotLight);
            DestroyRuntimeObject(ref _runtimeBodyLitMat);
            DestroyRuntimeObject(ref _runtimeWeaponMetalMat);
            DestroyRuntimeObject(ref _runtimeMuzzleBurstMat);
        }

        private void BuildRig()
        {
            GameObject bodyPrefab = _themeCatalog != null
                ? _themeCatalog.GetPlayerSoldierBodyPrefab(_useFemaleVariant)
                : null;
            RuntimeAnimatorController animController = _themeCatalog != null
                ? _themeCatalog.GetPlayerSoldierAnimatorController(_useFemaleVariant)
                : null;

            if (bodyPrefab != null)
            {
                _usingPrefabBody = true;
                _soldierBodyRoot = Instantiate(bodyPrefab, transform, false);
                _soldierBodyRoot.name = "SoldierBodyRoot";
                _soldierBodyRoot.transform.localPosition = Vector3.zero;
                _soldierBodyRoot.transform.localRotation = Quaternion.identity;

                SanitizeRemoteHierarchy(_soldierBodyRoot, castShadows: true);

                Animator anim = _soldierBodyRoot.GetComponent<Animator>() ?? _soldierBodyRoot.GetComponentInChildren<Animator>(true);
                if (anim != null && animController != null)
                    anim.runtimeAnimatorController = animController;

                _animatorDriver = _soldierBodyRoot.GetComponent<CoopPlayerAnimatorDriver>();
                if (_animatorDriver == null)
                    _animatorDriver = _soldierBodyRoot.AddComponent<CoopPlayerAnimatorDriver>();

                _animatorDriver.Configure(anim);
                _animatorDriver.SetBodyVisibilityMode(visible: true, castShadowsOnly: false);

                _upperBodyAimBone = _animatorDriver.UpperBodyAimBone != null
                    ? _animatorDriver.UpperBodyAimBone
                    : _soldierBodyRoot.transform;
                _rightHandWeaponSocket = _animatorDriver.RightHandWeaponSocket != null
                    ? _animatorDriver.RightHandWeaponSocket
                    : _upperBodyAimBone;

                var mountGo = new GameObject("RemoteWeaponMount");
                mountGo.layer = DefaultWorldLayer;
                mountGo.transform.SetParent(_rightHandWeaponSocket, false);
                mountGo.transform.localPosition = PrefabMountHipOffset;
                mountGo.transform.localRotation = Quaternion.identity;
                _weaponMountRoot = mountGo.transform;
                return;
            }

            _usingPrefabBody = false;
            EnsureBodyMaterials();

            var visualGo = new GameObject("VisualRoot");
            visualGo.layer = DefaultWorldLayer;
            visualGo.transform.SetParent(transform, false);
            visualGo.transform.localPosition = Vector3.zero;
            visualGo.transform.localRotation = Quaternion.identity;
            _visualRoot = visualGo.transform;

            var pelvisGo = new GameObject("PelvisLegs");
            pelvisGo.layer = DefaultWorldLayer;
            pelvisGo.transform.SetParent(_visualRoot, false);
            pelvisGo.transform.localPosition = Vector3.zero;

            CreateProceduralLimb("LeftLeg", pelvisGo.transform, new Vector3(-0.12f, 0.45f, 0f), new Vector3(0.16f, 0.90f, 0.18f), _runtimeBodyLitMat);
            CreateProceduralLimb("RightLeg", pelvisGo.transform, new Vector3(0.12f, 0.45f, 0f), new Vector3(0.16f, 0.90f, 0.18f), _runtimeBodyLitMat);

            var upperGo = new GameObject("UpperBodyAimPivot");
            upperGo.layer = DefaultWorldLayer;
            upperGo.transform.SetParent(_visualRoot, false);
            upperGo.transform.localPosition = new Vector3(0f, 0.95f, 0f);
            upperGo.transform.localRotation = Quaternion.identity;
            _fallbackUpperBodyAimPivot = upperGo.transform;
            _upperBodyAimBone = _fallbackUpperBodyAimPivot;

            GameObject chestGo = CreateProceduralLimb("Chest", _fallbackUpperBodyAimPivot, new Vector3(0f, 0.25f, 0f), new Vector3(0.42f, 0.50f, 0.24f), _runtimeBodyLitMat);
            _torsoRenderer = chestGo.GetComponent<Renderer>();

            CreateProceduralLimb("LeftArm", _fallbackUpperBodyAimPivot, new Vector3(-0.26f, 0.22f, 0.08f), new Vector3(0.12f, 0.44f, 0.14f), _runtimeBodyLitMat);
            CreateProceduralLimb("RightArm", _fallbackUpperBodyAimPivot, new Vector3(0.26f, 0.22f, 0.12f), new Vector3(0.12f, 0.44f, 0.14f), _runtimeBodyLitMat);
            CreateProceduralLimb("Head", _fallbackUpperBodyAimPivot, new Vector3(0f, 0.64f, 0f), new Vector3(0.24f, 0.26f, 0.24f), _runtimeBodyLitMat);
            GameObject visorGo = CreateProceduralLimb("Visor", _fallbackUpperBodyAimPivot, new Vector3(0f, 0.66f, 0.11f), new Vector3(0.20f, 0.08f, 0.06f), _runtimeBodyLitMat);
            _visorRenderer = visorGo.GetComponent<Renderer>();

            var socketGo = new GameObject("RightHandWeaponSocket");
            socketGo.layer = DefaultWorldLayer;
            socketGo.transform.SetParent(_fallbackUpperBodyAimPivot, false);
            socketGo.transform.localPosition = HipSocketLocalPos;
            socketGo.transform.localRotation = Quaternion.identity;
            _fallbackRightHandWeaponSocket = socketGo.transform;
            _rightHandWeaponSocket = _fallbackRightHandWeaponSocket;
            _weaponMountRoot = _fallbackRightHandWeaponSocket;

            _animatorDriver = visualGo.AddComponent<CoopPlayerAnimatorDriver>();
            _animatorDriver.Configure(null, _fallbackUpperBodyAimPivot, _fallbackRightHandWeaponSocket);
        }

        private void BuildReviveInteractable()
        {
            _reviveAnchorRoot = new GameObject("ReviveInteractableAnchor");
            _reviveAnchorRoot.layer = DefaultWorldLayer;
            _reviveAnchorRoot.transform.SetParent(transform, false);
            _reviveAnchorRoot.transform.localPosition = new Vector3(0f, 0.45f, 0f);

            _reviveTriggerCollider = _reviveAnchorRoot.AddComponent<CapsuleCollider>();
            _reviveTriggerCollider.isTrigger = true;
            _reviveTriggerCollider.radius = 0.55f;
            _reviveTriggerCollider.height = 1.15f;
            _reviveTriggerCollider.enabled = false;

            _downedInteractable = _reviveAnchorRoot.AddComponent<CoopDownedTeammateInteractable>();
            _downedInteractable.Configure(PlayerSlot, "P" + PlayerSlot, isDowned: false);
        }

        private void BuildFlashlightRig()
        {
            Transform parentBone = _upperBodyAimBone != null
                ? _upperBodyAimBone
                : (_fallbackUpperBodyAimPivot != null ? _fallbackUpperBodyAimPivot : transform);

            var anchorGo = new GameObject("FlashlightAnchor");
            anchorGo.layer = DefaultWorldLayer;
            anchorGo.transform.SetParent(parentBone, false);
            anchorGo.transform.localPosition = _usingPrefabBody
                ? new Vector3(0.16f, 0.10f, 0.22f)
                : new Vector3(0.18f, 0.22f, 0.24f);
            anchorGo.transform.localRotation = Quaternion.identity;
            _flashlightAnchor = anchorGo.transform;

            _flashlightSpotLight = anchorGo.AddComponent<Light>();
            _flashlightSpotLight.type = LightType.Spot;
            _flashlightSpotLight.range = 24f;
            _flashlightSpotLight.spotAngle = 46f;
            _flashlightSpotLight.intensity = 18f;
            _flashlightSpotLight.color = new Color(0.92f, 0.96f, 1.0f, 1f);
            _flashlightSpotLight.shadows = LightShadows.None;
            _flashlightSpotLight.cullingMask &= ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
            _flashlightSpotLight.enabled = false;
            CoopLightingController.Instance?.RegisterPlayerFlashlight(_flashlightSpotLight, isLocalPlayer: false);

            var coneGo = new GameObject("VolumetricCone");
            coneGo.layer = DefaultWorldLayer;
            coneGo.transform.SetParent(_flashlightAnchor, false);
            coneGo.transform.localPosition = Vector3.zero;
            coneGo.transform.localRotation = Quaternion.identity;

            _flashlightConeMeshFilter = coneGo.AddComponent<MeshFilter>();
            _flashlightConeMeshFilter.sharedMesh = GetOrCreateSharedConeMesh();

            _flashlightConeRenderer = coneGo.AddComponent<MeshRenderer>();
            _flashlightConeRenderer.sharedMaterial = (_themeCatalog != null && _themeCatalog.TeammateFlashlightConeMaterial != null)
                ? _themeCatalog.TeammateFlashlightConeMaterial
                : GetOrCreateSharedFlashlightConeMaterial();
            _flashlightConeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _flashlightConeRenderer.receiveShadows = false;
            _flashlightConeRenderer.enabled = false;
        }

        private void BuildMuzzleFlashBurst()
        {
            _muzzleFlashBurstRoot = new GameObject("MuzzleFlashBurst");
            _muzzleFlashBurstRoot.layer = DefaultWorldLayer;
            _muzzleFlashBurstRoot.transform.SetParent(transform, false);
            _muzzleFlashBurstTransform = _muzzleFlashBurstRoot.transform;

            _muzzleFlashPointLight = _muzzleFlashBurstRoot.AddComponent<Light>();
            _muzzleFlashPointLight.type = LightType.Point;
            _muzzleFlashPointLight.range = 4.2f;
            _muzzleFlashPointLight.intensity = 5.5f;
            _muzzleFlashPointLight.color = new Color(1.0f, 0.84f, 0.48f, 1f);
            _muzzleFlashPointLight.shadows = LightShadows.None;
            _muzzleFlashPointLight.cullingMask &= ~(1 << CoopWeaponViewModelRig.ViewModelLayer);

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "MuzzleFlashQuad";
            quad.layer = DefaultWorldLayer;
            DestroyUnityObject(quad.GetComponent<Collider>());
            quad.transform.SetParent(_muzzleFlashBurstTransform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, 0.04f);
            quad.transform.localScale = new Vector3(0.24f, 0.24f, 0.24f);

            _muzzleFlashQuadRenderer = quad.GetComponent<MeshRenderer>();
            if (_runtimeMuzzleBurstMat == null)
                _runtimeMuzzleBurstMat = CreateRuntimeUnlitMaterial(new Color(1.0f, 0.85f, 0.45f, 1f));
            _muzzleFlashQuadRenderer.sharedMaterial = _runtimeMuzzleBurstMat;
            _muzzleFlashQuadRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _muzzleFlashQuadRenderer.receiveShadows = false;

            _muzzleFlashBurstRoot.SetActive(false);
        }

        private void ApplyEquippedWeapon(byte weaponIndex, OverclockTier overclockTier, bool triggerSwapAnimation)
        {
            byte idx = weaponIndex < CoopWeaponIndexMap.WeaponCount ? weaponIndex : (byte)0;

            if (_appliedWeaponIndex < CoopWeaponIndexMap.WeaponCount &&
                _appliedWeaponIndex != idx &&
                _cachedWeaponInstances[_appliedWeaponIndex] != null)
            {
                _cachedWeaponInstances[_appliedWeaponIndex].SetActive(false);
            }

            GameObject weaponGo = _cachedWeaponInstances[idx];
            if (weaponGo == null)
            {
                WeaponId weaponId = CoopWeaponIndexMap.FromByte(idx);
                weaponGo = CreateOrInstantiateWeapon(weaponId);
                _cachedWeaponInstances[idx] = weaponGo;
                _cachedWeaponRigs[idx] = weaponGo.GetComponent<CoopWeaponViewModelRig>();
                _cachedWeaponMuzzles[idx] = ResolveMuzzleSocket(weaponGo, _cachedWeaponRigs[idx]);

                _rendererScratch.Clear();
                weaponGo.GetComponentsInChildren(true, _rendererScratch);
                _cachedWeaponRenderers[idx] = _rendererScratch.ToArray();
                _rendererScratch.Clear();
            }

            weaponGo.SetActive(true);
            ActiveWeaponIndex = idx;
            ActiveOverclockTier = overclockTier;
            ActiveWeaponObject = weaponGo;
            ActiveWeaponMuzzleSocket = _cachedWeaponMuzzles[idx];

            WeaponId activeWeaponId = CoopWeaponIndexMap.FromByte(idx);
            bool isWonder = IsWonderWeapon(activeWeaponId);
            ApplyWeaponOverclockMpb(_cachedWeaponRenderers[idx], overclockTier, isWonder);

            if (triggerSwapAnimation)
                _animatorDriver?.TriggerWeaponSwap();

            _appliedWeaponIndex = idx;
            _appliedOverclockTier = overclockTier;
        }

        private GameObject CreateOrInstantiateWeapon(WeaponId weaponId)
        {
            Transform parent = _weaponMountRoot != null ? _weaponMountRoot : transform;
            GameObject prefab = _themeCatalog != null ? _themeCatalog.GetWeaponViewModel(weaponId) : null;
            GameObject weaponGo;

            if (prefab != null)
            {
                weaponGo = Instantiate(prefab, parent, false);
                weaponGo.name = "RemoteWeapon_" + weaponId.Value;
                weaponGo.transform.localPosition = Vector3.zero;
                weaponGo.transform.localRotation = Quaternion.identity;
                SanitizeRemoteHierarchy(weaponGo, castShadows: true);
                return weaponGo;
            }

            EnsureWeaponMetalMaterial();
            weaponGo = new GameObject("RemoteWeapon_" + weaponId.Value);
            weaponGo.layer = DefaultWorldLayer;
            weaponGo.transform.SetParent(parent, false);
            weaponGo.transform.localPosition = Vector3.zero;
            weaponGo.transform.localRotation = Quaternion.identity;

            CoopSoldierWeaponClass weaponClass = CoopPlayerAnimationMapper.ResolveWeaponClass(weaponId);
            bool isShotgun = string.Equals(weaponId.Value, "wpn_m870_pump", StringComparison.OrdinalIgnoreCase);
            bool isWonder = IsWonderWeapon(weaponId);

            Vector3 receiverScale;
            Vector3 barrelPos;
            Vector3 barrelScale;
            float muzzleZ;

            if (weaponClass == CoopSoldierWeaponClass.Sidearm)
            {
                receiverScale = new Vector3(0.05f, 0.08f, 0.22f);
                barrelPos = new Vector3(0f, 0.025f, 0.14f);
                barrelScale = new Vector3(0.03f, 0.03f, 0.14f);
                muzzleZ = 0.23f;
            }
            else if (isShotgun)
            {
                receiverScale = new Vector3(0.07f, 0.10f, 0.44f);
                barrelPos = new Vector3(0f, 0.025f, 0.34f);
                barrelScale = new Vector3(0.045f, 0.045f, 0.38f);
                muzzleZ = 0.54f;
            }
            else if (isWonder)
            {
                receiverScale = new Vector3(0.11f, 0.13f, 0.50f);
                barrelPos = new Vector3(0f, 0.015f, 0.34f);
                barrelScale = new Vector3(0.07f, 0.06f, 0.32f);
                muzzleZ = 0.52f;
            }
            else if (weaponClass == CoopSoldierWeaponClass.Rifle)
            {
                receiverScale = new Vector3(0.065f, 0.09f, 0.48f);
                barrelPos = new Vector3(0f, 0.02f, 0.36f);
                barrelScale = new Vector3(0.032f, 0.032f, 0.34f);
                muzzleZ = 0.54f;
            }
            else
            {
                receiverScale = new Vector3(0.065f, 0.095f, 0.40f);
                barrelPos = new Vector3(0f, 0.02f, 0.28f);
                barrelScale = new Vector3(0.035f, 0.035f, 0.26f);
                muzzleZ = 0.42f;
            }

            CreateProceduralLimb("Receiver", weaponGo.transform, Vector3.zero, receiverScale, _runtimeWeaponMetalMat);
            CreateProceduralLimb("Barrel", weaponGo.transform, barrelPos, barrelScale, _runtimeWeaponMetalMat);

            var muzzleGo = new GameObject("MuzzleSocket");
            muzzleGo.layer = DefaultWorldLayer;
            muzzleGo.transform.SetParent(weaponGo.transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 0.02f, muzzleZ);
            muzzleGo.transform.localRotation = Quaternion.identity;

            return weaponGo;
        }

        private Transform ResolveMuzzleSocket(GameObject weaponGo, CoopWeaponViewModelRig rig)
        {
            if (rig != null && rig.MuzzleSocket != null)
                return rig.MuzzleSocket;

            Transform existing = weaponGo.transform.Find("MuzzleSocket");
            if (existing != null)
                return existing;

            var fallback = new GameObject("MuzzleSocket");
            fallback.layer = DefaultWorldLayer;
            fallback.transform.SetParent(weaponGo.transform, false);
            fallback.transform.localPosition = new Vector3(0f, 0.02f, 0.42f);
            return fallback.transform;
        }

        private void ApplyWeaponOverclockMpb(Renderer[] renderers, OverclockTier tier, bool isWonderWeapon)
        {
            if (renderers == null || renderers.Length == 0)
                return;

            bool clear = tier == OverclockTier.Tier0 && !isWonderWeapon;
            if (clear)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer r = renderers[i];
                    if (r != null)
                        r.SetPropertyBlock(null);
                }
                return;
            }

            EnsurePropertyBlocks();
            Color emission = ResolveOverclockEmission(tier, isWonderWeapon);
            Color baseTint = ResolveOverclockBaseTint(tier, isWonderWeapon);

            _weaponOverclockMpb.Clear();
            _weaponOverclockMpb.SetColor(EmissionColorId, emission);
            _weaponOverclockMpb.SetColor(BaseColorId, baseTint);

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer r = renderers[i];
                if (r != null)
                    r.SetPropertyBlock(_weaponOverclockMpb);
            }
        }

        private void ApplyProceduralPosture(in InterpolatedRemotePlayerState state)
        {
            if (_visualRoot == null)
                return;

            if (state.IsDead)
            {
                _visualRoot.localPosition = new Vector3(0f, -0.85f, 0f);
                _visualRoot.localRotation = Quaternion.Euler(88f, 0f, 0f);
            }
            else if (state.IsDowned)
            {
                _visualRoot.localPosition = new Vector3(0f, -0.75f, 0f);
                _visualRoot.localRotation = Quaternion.Euler(72f, 0f, 0f);
            }
            else if (state.IsCrouching)
            {
                _visualRoot.localPosition = new Vector3(0f, -0.42f, 0f);
                _visualRoot.localRotation = Quaternion.identity;
            }
            else
            {
                _visualRoot.localPosition = Vector3.zero;
                _visualRoot.localRotation = Quaternion.identity;
            }
        }

        private void ApplyBleedingVisual(in InterpolatedRemotePlayerState state, double renderTime)
        {
            if (_torsoRenderer == null)
                return;

            bool bleeding = state.IsBleeding && !state.IsDead;
            if (bleeding)
            {
                double t = renderTime > 0.0 ? renderTime : Time.timeAsDouble;
                float pulse = 0.5f + 0.5f * Mathf.Sin((float)(t * 8.0));
                Color targetColor = CoopGoreSettings.ReducedGoreEnabled
                    ? BleedingReducedGoreAmberColor
                    : BleedingCrimsonColor;

                Color baseTint = Color.Lerp(StandingTorsoBaseColor, targetColor, 0.35f + 0.65f * pulse);
                Color emission = targetColor * (0.35f + 0.65f * pulse);

                EnsurePropertyBlocks();
                _bleedingMpb.Clear();
                _bleedingMpb.SetColor(BaseColorId, baseTint);
                _bleedingMpb.SetColor(EmissionColorId, emission);
                _torsoRenderer.SetPropertyBlock(_bleedingMpb);
                _wasBleeding = true;
            }
            else if (_wasBleeding)
            {
                _wasBleeding = false;
                ApplySlotAccentMpb();
            }
        }

        private void ApplyWeaponSocketAdsOffset(bool isAiming)
        {
            if (_usingPrefabBody)
            {
                if (_weaponMountRoot != null)
                    _weaponMountRoot.localPosition = isAiming ? PrefabMountAdsOffset : PrefabMountHipOffset;
                return;
            }

            if (_fallbackRightHandWeaponSocket != null)
                _fallbackRightHandWeaponSocket.localPosition = isAiming ? AdsSocketLocalPos : HipSocketLocalPos;
        }

        private void ApplySlotAccentMpb()
        {
            EnsurePropertyBlocks();
            Color slotColor = SlotAccentColors[(PlayerSlot - 1) % SlotAccentColors.Length];
            _slotAccentMpb.Clear();
            _slotAccentMpb.SetColor(BaseColorId, Color.Lerp(StandingTorsoBaseColor, slotColor, 0.45f));
            _slotAccentMpb.SetColor(EmissionColorId, Color.black);

            if (_torsoRenderer != null)
                _torsoRenderer.SetPropertyBlock(_slotAccentMpb);

            if (_visorRenderer != null)
            {
                _slotAccentMpb.SetColor(BaseColorId, slotColor);
                _slotAccentMpb.SetColor(EmissionColorId, slotColor * 0.45f);
                _visorRenderer.SetPropertyBlock(_slotAccentMpb);
            }
        }

        private void SetFlashlightEnabled(bool enabled)
        {
            if (_flashlightSpotLight != null && _flashlightSpotLight.enabled != enabled)
                _flashlightSpotLight.enabled = enabled;
            if (_flashlightConeRenderer != null && _flashlightConeRenderer.enabled != enabled)
                _flashlightConeRenderer.enabled = enabled;
        }

        private float ResolveDeltaTime(double renderTime)
        {
            float dt;
            if (_hasLastInterpolateRenderTime && renderTime > _lastInterpolateRenderTime)
            {
                double delta = renderTime - _lastInterpolateRenderTime;
                dt = delta > 0.25 ? 0.25f : (float)delta;
            }
            else
            {
                dt = Time.deltaTime;
            }

            _hasLastInterpolateRenderTime = true;
            _lastInterpolateRenderTime = renderTime;
            return dt;
        }

        private void DecayMuzzleFlashBurst(float dt)
        {
            _lastMuzzleDecayFrame = Time.frameCount;
            if (_muzzleFlashBurstRemaining <= 0f)
                return;

            _muzzleFlashBurstRemaining = Mathf.Max(0f, _muzzleFlashBurstRemaining - Mathf.Max(0f, dt));
            if (_muzzleFlashBurstRemaining <= 0f && _muzzleFlashBurstRoot != null)
                _muzzleFlashBurstRoot.SetActive(false);
        }

        private bool IsWonderWeapon(WeaponId weaponId)
        {
            if (_balanceCatalog != null &&
                _balanceCatalog.Weapons.TryGetValue(weaponId, out WeaponSpec spec) &&
                spec.IsWonderWeapon)
            {
                return true;
            }

            return string.Equals(weaponId.Value, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase);
        }

        private void EnsurePropertyBlocks()
        {
            if (_slotAccentMpb == null)
                _slotAccentMpb = new MaterialPropertyBlock();
            if (_bleedingMpb == null)
                _bleedingMpb = new MaterialPropertyBlock();
            if (_weaponOverclockMpb == null)
                _weaponOverclockMpb = new MaterialPropertyBlock();
            if (_muzzleFlashMpb == null)
                _muzzleFlashMpb = new MaterialPropertyBlock();
        }

        private void EnsureBodyMaterials()
        {
            if (_runtimeBodyLitMat == null)
                _runtimeBodyLitMat = CreateRuntimeLitMaterial(StandingTorsoBaseColor, 0.20f);
            EnsureWeaponMetalMaterial();
        }

        private void EnsureWeaponMetalMaterial()
        {
            if (_runtimeWeaponMetalMat == null)
                _runtimeWeaponMetalMat = CreateRuntimeLitMaterial(new Color(0.20f, 0.22f, 0.25f, 1f), 0.38f);
        }

        private Material CreateRuntimeLitMaterial(Color baseColor, float smoothness)
        {
            if (_themeCatalog != null)
                return _themeCatalog.CreateRuntimeLitMaterial(baseColor, smoothness);

            Shader shader = ResolveUrpLitShader();
            var mat = new Material(shader);
            mat.SetColor(BaseColorId, baseColor);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);
            return mat;
        }

        private Material CreateRuntimeUnlitMaterial(Color baseColor)
        {
            if (_themeCatalog != null)
                return _themeCatalog.CreateRuntimeUnlitMaterial(baseColor);

            Shader shader = ResolveUrpUnlitShader();
            var mat = new Material(shader);
            mat.SetColor(BaseColorId, baseColor);
            return mat;
        }

        private GameObject CreateProceduralLimb(
            string limbName,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Material sharedMat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = limbName;
            go.layer = DefaultWorldLayer;
            DestroyUnityObject(go.GetComponent<Collider>());

            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;

            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (sharedMat != null)
                    mr.sharedMaterial = sharedMat;
                mr.shadowCastingMode = ShadowCastingMode.On;
                mr.receiveShadows = true;
            }

            return go;
        }

        private void SanitizeRemoteHierarchy(GameObject root, bool castShadows)
        {
            if (root == null)
                return;

            SanitizeNodeRecursive(root.transform, castShadows);
        }

        private static void SanitizeNodeRecursive(Transform node, bool castShadows)
        {
            GameObject go = node.gameObject;
            if (go.layer != DefaultWorldLayer)
                go.layer = DefaultWorldLayer;

            _colliderScratch.Clear();
            go.GetComponents(_colliderScratch);
            for (int i = 0; i < _colliderScratch.Count; i++)
            {
                Collider col = _colliderScratch[i];
                if (col != null)
                {
                    col.enabled = false;
                    DestroyUnityObject(col);
                }
            }
            _colliderScratch.Clear();

            _audioListenerScratch.Clear();
            go.GetComponents(_audioListenerScratch);
            for (int i = 0; i < _audioListenerScratch.Count; i++)
            {
                AudioListener listener = _audioListenerScratch[i];
                if (listener != null)
                    DestroyUnityObject(listener);
            }
            _audioListenerScratch.Clear();

            _rendererScratch.Clear();
            go.GetComponents(_rendererScratch);
            for (int i = 0; i < _rendererScratch.Count; i++)
            {
                Renderer r = _rendererScratch[i];
                if (r == null) continue;
                r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = castShadows;
            }
            _rendererScratch.Clear();

            int childCount = node.childCount;
            for (int i = 0; i < childCount; i++)
                SanitizeNodeRecursive(node.GetChild(i), castShadows);
        }

        private void TeardownDynamicRigHierarchy()
        {
            if (_soldierBodyRoot != null)
            {
                DestroyUnityObject(_soldierBodyRoot);
                _soldierBodyRoot = null;
            }

            if (_visualRoot != null)
            {
                DestroyUnityObject(_visualRoot.gameObject);
                _visualRoot = null;
            }

            if (_flashlightAnchor != null)
            {
                DestroyUnityObject(_flashlightAnchor.gameObject);
                _flashlightAnchor = null;
                _flashlightSpotLight = null;
                _flashlightConeMeshFilter = null;
                _flashlightConeRenderer = null;
            }

            if (_muzzleFlashBurstRoot != null)
            {
                DestroyUnityObject(_muzzleFlashBurstRoot);
                _muzzleFlashBurstRoot = null;
                _muzzleFlashBurstTransform = null;
                _muzzleFlashPointLight = null;
                _muzzleFlashQuadRenderer = null;
            }

            if (_reviveAnchorRoot != null)
            {
                DestroyUnityObject(_reviveAnchorRoot);
                _reviveAnchorRoot = null;
                _downedInteractable = null;
                _reviveTriggerCollider = null;
            }

            for (int i = 0; i < _cachedWeaponInstances.Length; i++)
            {
                if (_cachedWeaponInstances[i] != null)
                {
                    DestroyUnityObject(_cachedWeaponInstances[i]);
                    _cachedWeaponInstances[i] = null;
                }
                _cachedWeaponMuzzles[i] = null;
                _cachedWeaponRigs[i] = null;
                _cachedWeaponRenderers[i] = null;
            }

            _animatorDriver = null;
            _upperBodyAimBone = null;
            _rightHandWeaponSocket = null;
            _weaponMountRoot = null;
            _fallbackUpperBodyAimPivot = null;
            _fallbackRightHandWeaponSocket = null;
            _torsoRenderer = null;
            _visorRenderer = null;
            ActiveWeaponObject = null;
            ActiveWeaponMuzzleSocket = null;
            _appliedWeaponIndex = byte.MaxValue;
            _appliedOverclockTier = (OverclockTier)byte.MaxValue;
        }

        private static Color ResolveOverclockEmission(OverclockTier tier, bool isWonderWeapon)
        {
            switch (tier)
            {
                case OverclockTier.Tier1:
                    return Tier1OverclockEmission;
                case OverclockTier.Tier2:
                    return Tier2OverclockEmission;
                case OverclockTier.Tier3:
                    return Tier3OverclockEmission;
                default:
                    return isWonderWeapon ? WonderCyanEmission : Color.black;
            }
        }

        private static Color ResolveOverclockBaseTint(OverclockTier tier, bool isWonderWeapon)
        {
            switch (tier)
            {
                case OverclockTier.Tier1:
                    return Tier1BaseTint;
                case OverclockTier.Tier2:
                    return Tier2BaseTint;
                case OverclockTier.Tier3:
                    return Tier3BaseTint;
                default:
                    return isWonderWeapon ? WonderBaseTint : Color.white;
            }
        }

        private static Color ResolveFlashTint(WeaponId weaponId, OverclockTier tier)
        {
            if (string.Equals(weaponId.Value, "wpn_arc_disruptor", StringComparison.OrdinalIgnoreCase))
                return new Color(0.22f, 0.88f, 1.0f, 1f);

            switch (tier)
            {
                case OverclockTier.Tier1:
                    return new Color(0.32f, 0.72f, 1.0f, 1f);
                case OverclockTier.Tier2:
                    return new Color(0.92f, 0.34f, 1.0f, 1f);
                case OverclockTier.Tier3:
                    return new Color(1.0f, 0.62f, 0.22f, 1f);
                default:
                    return new Color(1.0f, 0.86f, 0.45f, 1f);
            }
        }

        private static Quaternion SafeLookRotation(Vector3 forward)
        {
            if (forward.sqrMagnitude < 0.0001f)
                return Quaternion.identity;
            return Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        private static Mesh GetOrCreateSharedConeMesh()
        {
            if (_sharedConeMesh != null)
                return _sharedConeMesh;

            const int segments = 12;
            const float nearZ = 0.05f;
            const float farZ = 7.5f;
            const float nearRadius = 0.06f;
            const float farRadius = 1.65f;

            var mesh = new Mesh
            {
                name = "SharedTeammateFlashlightConeMesh"
            };

            var vertices = new Vector3[segments * 2];
            var colors = new Color[segments * 2];
            var uvs = new Vector2[segments * 2];
            var triangles = new int[segments * 6];

            Color nearColor = new Color(0.92f, 0.96f, 1.0f, 0.18f);
            Color farColor = new Color(0.92f, 0.96f, 1.0f, 0.00f);

            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);

                int nearIdx = i;
                int farIdx = segments + i;

                vertices[nearIdx] = new Vector3(cos * nearRadius, sin * nearRadius, nearZ);
                vertices[farIdx] = new Vector3(cos * farRadius, sin * farRadius, farZ);

                colors[nearIdx] = nearColor;
                colors[farIdx] = farColor;

                float u = i / (float)segments;
                uvs[nearIdx] = new Vector2(u, 0f);
                uvs[farIdx] = new Vector2(u, 1f);

                int next = (i + 1) % segments;
                int nextNear = next;
                int nextFar = segments + next;

                int triBase = i * 6;
                triangles[triBase + 0] = nearIdx;
                triangles[triBase + 1] = farIdx;
                triangles[triBase + 2] = nextFar;

                triangles[triBase + 3] = nearIdx;
                triangles[triBase + 4] = nextFar;
                triangles[triBase + 5] = nextNear;
            }

            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _sharedConeMesh = mesh;
            return _sharedConeMesh;
        }

        private static Material GetOrCreateSharedFlashlightConeMaterial()
        {
            if (_sharedFlashlightConeMat != null)
                return _sharedFlashlightConeMat;

            Shader shader = ResolveUrpUnlitShader();
            var mat = new Material(shader)
            {
                name = "SharedTeammateFlashlightConeMat"
            };

            mat.SetColor(BaseColorId, new Color(0.90f, 0.96f, 1.0f, 0.18f));
            if (mat.HasProperty(SurfaceId))
                mat.SetFloat(SurfaceId, 1f);
            if (mat.HasProperty(BlendId))
                mat.SetFloat(BlendId, 0f);
            if (mat.HasProperty(SrcBlendId))
                mat.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha);
            if (mat.HasProperty(DstBlendId))
                mat.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty(ZWriteId))
                mat.SetFloat(ZWriteId, 0f);

            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;

            _sharedFlashlightConeMat = mat;
            return _sharedFlashlightConeMat;
        }

        private static Shader ResolveUrpLitShader()
        {
            if (_cachedUrpLitShader != null)
                return _cachedUrpLitShader;

            _cachedUrpLitShader = Shader.Find("Universal Render Pipeline/Lit");
            if (_cachedUrpLitShader == null && GraphicsSettings.currentRenderPipeline != null)
                _cachedUrpLitShader = GraphicsSettings.currentRenderPipeline.defaultShader;
            if (_cachedUrpLitShader == null)
                _cachedUrpLitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (_cachedUrpLitShader == null)
                _cachedUrpLitShader = Shader.Find("Hidden/InternalErrorShader");
            return _cachedUrpLitShader;
        }

        private static Shader ResolveUrpUnlitShader()
        {
            if (_cachedUrpUnlitShader != null)
                return _cachedUrpUnlitShader;

            _cachedUrpUnlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            if (_cachedUrpUnlitShader == null)
                _cachedUrpUnlitShader = ResolveUrpLitShader();
            return _cachedUrpUnlitShader;
        }

        private static void DestroyUnityObject(UnityEngine.Object obj)
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
        }

        private static void DestroyRuntimeObject<T>(ref T obj) where T : UnityEngine.Object
        {
            if (obj == null)
                return;

            if (Application.isPlaying)
                Destroy(obj);
            else
                DestroyImmediate(obj);
            obj = null;
        }
    }
}
