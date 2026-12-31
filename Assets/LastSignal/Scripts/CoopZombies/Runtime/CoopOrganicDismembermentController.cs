using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// S-GORE-01 WP-04 / WP-05: 7-zone organic dismemberment orchestrator.
    /// Bridges bullet impacts -> OrganicDismembermentState -> CoopOrganicWoundRenderer ->
    /// bone localScale = Vector3.zero -> CoopJaggedStumpPool attachment with randomized roll ->
    /// partial eye extinguish on HeadMangled &amp; full extinguish on HeadObliterated ->
    /// 100% clean object-pool recycle with 0 B/frame GC.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CoopOrganicDismembermentController : MonoBehaviour
    {
        public const int BoneSlotCount = 7;

        public delegate void DismembermentChangedHandler(
            DismembermentMask newlySevered,
            DismembermentMask fullMask,
            LimbZone zone);

        public event DismembermentChangedHandler OnDismembermentChanged;

        private readonly Transform[] _zoneBones = new Transform[BoneSlotCount];
        private readonly Transform[] _zoneParentJoints = new Transform[BoneSlotCount];
        private readonly Vector3[] _initialBoneScales = new Vector3[BoneSlotCount];
        private readonly int[] _stumpHandles = { -1, -1, -1, -1, -1, -1, -1 };
        private readonly int[] _arterialFountainHandles = { -1, -1, -1, -1, -1, -1, -1 };

        private OrganicDismembermentState _state;
        private byte _archetypeId;
        private CoopOrganicWoundRenderer _woundRenderer;
        private CoopZombieEyeGlowController _eyeGlowController;
        private CoopJaggedStumpPool _explicitStumpPool;
        private Animator _animator;
        private bool _initialized;
        private uint _rngSeed = 0xC0FFEE17u;

        public DismembermentMask CurrentMask => _state.Mask;
        public OrganicDismembermentState State => _state;
        public byte ArchetypeId => _archetypeId;
        public CoopOrganicWoundRenderer WoundRenderer => _woundRenderer;

        public int ActiveAttachedStumpCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < _stumpHandles.Length; i++)
                {
                    if (_stumpHandles[i] >= 0)
                        count++;
                }
                return count;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            ResetForPoolInternal(deferReparent: true);
        }

        private void OnDisable()
        {
            ResetForPoolInternal(deferReparent: true);
        }

        private void LateUpdate()
        {
            EnforceSeveredBoneScales();
        }

        public void EnforceSeveredBoneScales()
        {
            DismembermentMask mask = _state.Mask;
            if (mask == DismembermentMask.None)
                return;

            if ((mask & DismembermentMask.HeadObliterated) != 0)
                ScaleBoneToZero(LimbZone.Head);
            if ((mask & DismembermentMask.LeftUpperArm) != 0)
                ScaleBoneToZero(LimbZone.LeftUpperArm);
            if ((mask & DismembermentMask.LeftForearm) != 0)
                ScaleBoneToZero(LimbZone.LeftForearm);
            if ((mask & DismembermentMask.RightUpperArm) != 0)
                ScaleBoneToZero(LimbZone.RightUpperArm);
            if ((mask & DismembermentMask.RightForearm) != 0)
                ScaleBoneToZero(LimbZone.RightForearm);
            if ((mask & DismembermentMask.LeftLeg) != 0)
                ScaleBoneToZero(LimbZone.LeftLeg);
            if ((mask & DismembermentMask.RightLeg) != 0)
                ScaleBoneToZero(LimbZone.RightLeg);
        }

        public void EnsureInitialized()
        {
            if (_initialized)
                return;

            _animator = GetComponentInChildren<Animator>(true);
            _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
            _woundRenderer = GetComponent<CoopOrganicWoundRenderer>() ?? gameObject.AddComponent<CoopOrganicWoundRenderer>();

            RebindRig();
            _state.InitializeForArchetype(_archetypeId);
            _initialized = true;
        }

        public void ConfigureArchetype(byte archetypeId)
        {
            EnsureInitialized();
            _archetypeId = archetypeId;
            _state.InitializeForArchetype(_archetypeId);
        }

        public void ConfigureArchetype(ZombieArchetype archetype, bool isCrawler = false)
        {
            ConfigureArchetype(OrganicDismembermentCalculator.MapArchetype(archetype, isCrawler));
        }

        public void RebindRig()
        {
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>(true);

            for (int i = 0; i < BoneSlotCount; i++)
            {
                _zoneBones[i] = null;
                _zoneParentJoints[i] = null;
                _initialBoneScales[i] = Vector3.one;
            }

            Transform neck = null;
            Transform leftShoulder = null;
            Transform rightShoulder = null;
            Transform hips = null;

            if (_animator != null && _animator.isHuman)
            {
                _zoneBones[(int)LimbZone.Head] = _animator.GetBoneTransform(HumanBodyBones.Head);
                _zoneBones[(int)LimbZone.LeftUpperArm] = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                _zoneBones[(int)LimbZone.LeftForearm] = _animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                _zoneBones[(int)LimbZone.RightUpperArm] = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
                _zoneBones[(int)LimbZone.RightForearm] = _animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                _zoneBones[(int)LimbZone.LeftLeg] = _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                _zoneBones[(int)LimbZone.RightLeg] = _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);

                neck = _animator.GetBoneTransform(HumanBodyBones.Neck) ?? _animator.GetBoneTransform(HumanBodyBones.UpperChest);
                leftShoulder = _animator.GetBoneTransform(HumanBodyBones.LeftShoulder) ?? _animator.GetBoneTransform(HumanBodyBones.UpperChest);
                rightShoulder = _animator.GetBoneTransform(HumanBodyBones.RightShoulder) ?? _animator.GetBoneTransform(HumanBodyBones.UpperChest);
                hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
            }

            if (_zoneBones[(int)LimbZone.Head] == null)
                _zoneBones[(int)LimbZone.Head] = FindFirstChildNamed(transform, "B-head", "Head");
            if (_zoneBones[(int)LimbZone.LeftUpperArm] == null)
                _zoneBones[(int)LimbZone.LeftUpperArm] = FindFirstChildNamed(transform, "B-upper_arm.L", "LeftUpperArm");
            if (_zoneBones[(int)LimbZone.LeftForearm] == null)
                _zoneBones[(int)LimbZone.LeftForearm] = FindFirstChildNamed(transform, "B-forearm.L", "LeftLowerArm", "LeftForearm");
            if (_zoneBones[(int)LimbZone.RightUpperArm] == null)
                _zoneBones[(int)LimbZone.RightUpperArm] = FindFirstChildNamed(transform, "B-upper_arm.R", "RightUpperArm");
            if (_zoneBones[(int)LimbZone.RightForearm] == null)
                _zoneBones[(int)LimbZone.RightForearm] = FindFirstChildNamed(transform, "B-forearm.R", "RightLowerArm", "RightForearm");
            if (_zoneBones[(int)LimbZone.LeftLeg] == null)
                _zoneBones[(int)LimbZone.LeftLeg] = FindFirstChildNamed(transform, "B-thigh.L", "LeftUpperLeg", "LeftLeg");
            if (_zoneBones[(int)LimbZone.RightLeg] == null)
                _zoneBones[(int)LimbZone.RightLeg] = FindFirstChildNamed(transform, "B-thigh.R", "RightUpperLeg", "RightLeg");

            if (neck == null)
                neck = FindFirstChildNamed(transform, "B-neck", "Neck");
            if (leftShoulder == null)
                leftShoulder = FindFirstChildNamed(transform, "B-shoulder.L", "LeftShoulder");
            if (rightShoulder == null)
                rightShoulder = FindFirstChildNamed(transform, "B-shoulder.R", "RightShoulder");
            if (hips == null)
                hips = FindFirstChildNamed(transform, "B-hips", "Hips");

            _zoneParentJoints[(int)LimbZone.Head] = ResolveParentJoint(_zoneBones[(int)LimbZone.Head], neck);
            _zoneParentJoints[(int)LimbZone.LeftUpperArm] = ResolveParentJoint(_zoneBones[(int)LimbZone.LeftUpperArm], leftShoulder);
            _zoneParentJoints[(int)LimbZone.LeftForearm] = ResolveParentJoint(_zoneBones[(int)LimbZone.LeftForearm], _zoneBones[(int)LimbZone.LeftUpperArm]);
            _zoneParentJoints[(int)LimbZone.RightUpperArm] = ResolveParentJoint(_zoneBones[(int)LimbZone.RightUpperArm], rightShoulder);
            _zoneParentJoints[(int)LimbZone.RightForearm] = ResolveParentJoint(_zoneBones[(int)LimbZone.RightForearm], _zoneBones[(int)LimbZone.RightUpperArm]);
            _zoneParentJoints[(int)LimbZone.LeftLeg] = ResolveParentJoint(_zoneBones[(int)LimbZone.LeftLeg], hips);
            _zoneParentJoints[(int)LimbZone.RightLeg] = ResolveParentJoint(_zoneBones[(int)LimbZone.RightLeg], hips);

            for (int i = 0; i < BoneSlotCount; i++)
            {
                Transform bone = _zoneBones[i];
                if (bone != null && bone.localScale.sqrMagnitude > 0.0001f)
                    _initialBoneScales[i] = bone.localScale;
                else
                    _initialBoneScales[i] = Vector3.one;
            }
        }

        public void BindRigForTesting(
            Transform head,
            Transform neck,
            Transform leftUpperArm,
            Transform leftForearm,
            Transform rightUpperArm,
            Transform rightForearm,
            Transform leftLeg,
            Transform rightLeg,
            CoopOrganicWoundRenderer woundRenderer = null,
            CoopZombieEyeGlowController eyeGlow = null,
            CoopJaggedStumpPool stumpPool = null)
        {
            EnsureInitialized();

            _zoneBones[(int)LimbZone.Head] = head;
            _zoneBones[(int)LimbZone.LeftUpperArm] = leftUpperArm;
            _zoneBones[(int)LimbZone.LeftForearm] = leftForearm;
            _zoneBones[(int)LimbZone.RightUpperArm] = rightUpperArm;
            _zoneBones[(int)LimbZone.RightForearm] = rightForearm;
            _zoneBones[(int)LimbZone.LeftLeg] = leftLeg;
            _zoneBones[(int)LimbZone.RightLeg] = rightLeg;

            _zoneParentJoints[(int)LimbZone.Head] = ResolveParentJoint(head, neck);
            _zoneParentJoints[(int)LimbZone.LeftUpperArm] = ResolveParentJoint(leftUpperArm, transform);
            _zoneParentJoints[(int)LimbZone.LeftForearm] = ResolveParentJoint(leftForearm, leftUpperArm);
            _zoneParentJoints[(int)LimbZone.RightUpperArm] = ResolveParentJoint(rightUpperArm, transform);
            _zoneParentJoints[(int)LimbZone.RightForearm] = ResolveParentJoint(rightForearm, rightUpperArm);
            _zoneParentJoints[(int)LimbZone.LeftLeg] = ResolveParentJoint(leftLeg, transform);
            _zoneParentJoints[(int)LimbZone.RightLeg] = ResolveParentJoint(rightLeg, transform);

            for (int i = 0; i < BoneSlotCount; i++)
            {
                Transform bone = _zoneBones[i];
                _initialBoneScales[i] = (bone != null && bone.localScale.sqrMagnitude > 0.0001f)
                    ? bone.localScale
                    : Vector3.one;
            }

            if (woundRenderer != null)
                _woundRenderer = woundRenderer;
            if (eyeGlow != null)
                _eyeGlowController = eyeGlow;
            if (stumpPool != null)
                _explicitStumpPool = stumpPool;
        }

        public Transform GetBoneTransform(LimbZone zone)
        {
            int idx = (int)zone;
            if (idx < 0 || idx >= BoneSlotCount)
                return null;
            return _zoneBones[idx];
        }

        public bool TryGetZoneBoneWorldPose(LimbZone zone, out Vector3 worldPos, out Quaternion worldRot)
        {
            EnsureInitialized();
            Transform bone = GetBoneTransform(zone);
            if (bone != null)
            {
                worldPos = bone.position;
                worldRot = bone.rotation;
                return true;
            }

            float heightOffset = zone switch
            {
                LimbZone.Head => 1.55f,
                LimbZone.LeftLeg => 0.55f,
                LimbZone.RightLeg => 0.55f,
                _ => 1.25f
            };
            worldPos = transform.position + Vector3.up * heightOffset;
            worldRot = transform.rotation;
            return false;
        }

        public DismembermentMask ApplyExplosiveDismembermentMask(DismembermentMask mask)
        {
            EnsureInitialized();
            if (mask == DismembermentMask.None)
                return DismembermentMask.None;

            DismembermentMask newlySevered = ApplyRemoteDismembermentMask(mask, LimbZone.Head);
            return newlySevered;
        }

        public int GetAttachedStumpHandle(LimbZone zone)
        {
            int idx = (int)zone;
            if (idx < 0 || idx >= BoneSlotCount)
                return -1;
            return _stumpHandles[idx];
        }

        public Transform GetAttachedStumpTransform(LimbZone zone)
        {
            int handle = GetAttachedStumpHandle(zone);
            if (handle < 0)
                return null;

            CoopJaggedStumpPool pool = _explicitStumpPool != null ? _explicitStumpPool : CoopJaggedStumpPool.Instance;
            return pool != null ? pool.GetStumpTransform(handle) : null;
        }

        public LimbZone ResolveLimbZone(HitZoneKind zoneKind, Vector3 worldHitPoint)
        {
            EnsureInitialized();
            switch (zoneKind)
            {
                case HitZoneKind.Head:
                case HitZoneKind.BossNodule:
                    return LimbZone.Head;

                case HitZoneKind.LeftArm:
                    return ResolveArmSubZone(LimbZone.LeftUpperArm, LimbZone.LeftForearm, worldHitPoint);

                case HitZoneKind.RightArm:
                    return ResolveArmSubZone(LimbZone.RightUpperArm, LimbZone.RightForearm, worldHitPoint);

                case HitZoneKind.LeftLeg:
                    return LimbZone.LeftLeg;

                case HitZoneKind.RightLeg:
                    return LimbZone.RightLeg;

                case HitZoneKind.Torso:
                case HitZoneKind.ArmorVest:
                default:
                    return LimbZone.Torso;
            }
        }

        public LimbDamageResult ApplyImpact(
            LimbZone zone,
            Vector3 worldHitPoint,
            float damage,
            float dismemberEnergy,
            float distanceMeters,
            float effectiveRangeMeters,
            bool allowFatalHeadObliteration = true)
        {
            EnsureInitialized();

            LimbDamageResult result = _state.ApplyLimbImpact(
                zone,
                damage,
                dismemberEnergy,
                distanceMeters,
                effectiveRangeMeters,
                allowFatalHeadObliteration);

            bool reducedGore = CoopGoreSettings.ReducedGoreEnabled;
            if (!reducedGore && _woundRenderer != null && result.WoundRadiusMeters > 0f)
                _woundRenderer.AddWoundWorld(worldHitPoint, result.WoundRadiusMeters, out _);

            if (result.EnteredHeadMangled)
            {
                if (_eyeGlowController == null)
                    _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
                if (_eyeGlowController != null)
                {
                    Vector3 localHit = transform.InverseTransformPoint(worldHitPoint);
                    bool preferRightEye = Mathf.Abs(localHit.x) > 0.01f
                        ? localHit.x > 0f
                        : (NextSeed() & 1u) == 1u;
                    _eyeGlowController.ExtinguishSingleEye(preferRightEye);
                }
            }

            if (result.EnteredHeadObliterated)
            {
                if (_eyeGlowController == null)
                    _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
                if (_eyeGlowController != null)
                {
                    _eyeGlowController.TriggerDeathExtinguish(0f);
                    _eyeGlowController.SetHeadPopped(true);
                }

                ScaleBoneToZero(LimbZone.Head);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.Head, new Vector3(0f, 0.03f, 0f), Vector3.one * 1.15f);
            }

            if ((result.NewlySeveredFlags & DismembermentMask.LeftUpperArm) != 0)
            {
                ReleaseZoneStump(LimbZone.LeftForearm);
                ScaleBoneToZero(LimbZone.LeftUpperArm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.LeftUpperArm, Vector3.zero, Vector3.one * 0.85f);
            }
            else if ((result.NewlySeveredFlags & DismembermentMask.LeftForearm) != 0 &&
                     (_state.Mask & DismembermentMask.LeftUpperArm) == 0)
            {
                ScaleBoneToZero(LimbZone.LeftForearm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.LeftForearm, Vector3.zero, Vector3.one * 0.72f);
            }

            if ((result.NewlySeveredFlags & DismembermentMask.RightUpperArm) != 0)
            {
                ReleaseZoneStump(LimbZone.RightForearm);
                ScaleBoneToZero(LimbZone.RightUpperArm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.RightUpperArm, Vector3.zero, Vector3.one * 0.85f);
            }
            else if ((result.NewlySeveredFlags & DismembermentMask.RightForearm) != 0 &&
                     (_state.Mask & DismembermentMask.RightUpperArm) == 0)
            {
                ScaleBoneToZero(LimbZone.RightForearm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.RightForearm, Vector3.zero, Vector3.one * 0.72f);
            }

            if ((result.NewlySeveredFlags & DismembermentMask.LeftLeg) != 0)
            {
                ScaleBoneToZero(LimbZone.LeftLeg);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.LeftLeg, Vector3.zero, Vector3.one * 0.95f);
            }

            if ((result.NewlySeveredFlags & DismembermentMask.RightLeg) != 0)
            {
                ScaleBoneToZero(LimbZone.RightLeg);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.RightLeg, Vector3.zero, Vector3.one * 0.95f);
            }

            if (result.NewlySeveredFlags != DismembermentMask.None)
                OnDismembermentChanged?.Invoke(result.NewlySeveredFlags, result.FullMask, zone);

            return result;
        }

        public DismembermentMask ApplyRemoteDismembermentMask(
            DismembermentMask remoteMask,
            LimbZone triggerZone = LimbZone.Head)
        {
            EnsureInitialized();

            DismembermentMask newlySevered = remoteMask & ~_state.Mask;
            if (newlySevered == DismembermentMask.None)
                return DismembermentMask.None;

            _state.Mask |= newlySevered;
            bool reducedGore = CoopGoreSettings.ReducedGoreEnabled;

            if ((newlySevered & DismembermentMask.HeadObliterated) != 0)
            {
                if (_eyeGlowController == null)
                    _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
                if (_eyeGlowController != null)
                {
                    _eyeGlowController.TriggerDeathExtinguish(0f);
                    _eyeGlowController.SetHeadPopped(true);
                }

                ScaleBoneToZero(LimbZone.Head);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.Head, new Vector3(0f, 0.03f, 0f), Vector3.one * 1.15f);
            }
            else if ((newlySevered & DismembermentMask.HeadMangled) != 0)
            {
                if (_eyeGlowController == null)
                    _eyeGlowController = GetComponent<CoopZombieEyeGlowController>();
                _eyeGlowController?.ExtinguishSingleEye(preferRightEye: (NextSeed() & 1u) == 1u);
            }

            if ((newlySevered & DismembermentMask.LeftUpperArm) != 0)
            {
                ReleaseZoneStump(LimbZone.LeftForearm);
                ScaleBoneToZero(LimbZone.LeftUpperArm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.LeftUpperArm, Vector3.zero, Vector3.one * 0.85f);
            }
            else if ((newlySevered & DismembermentMask.LeftForearm) != 0 &&
                     (_state.Mask & DismembermentMask.LeftUpperArm) == 0)
            {
                ScaleBoneToZero(LimbZone.LeftForearm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.LeftForearm, Vector3.zero, Vector3.one * 0.72f);
            }

            if ((newlySevered & DismembermentMask.RightUpperArm) != 0)
            {
                ReleaseZoneStump(LimbZone.RightForearm);
                ScaleBoneToZero(LimbZone.RightUpperArm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.RightUpperArm, Vector3.zero, Vector3.one * 0.85f);
            }
            else if ((newlySevered & DismembermentMask.RightForearm) != 0 &&
                     (_state.Mask & DismembermentMask.RightUpperArm) == 0)
            {
                ScaleBoneToZero(LimbZone.RightForearm);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.RightForearm, Vector3.zero, Vector3.one * 0.72f);
            }

            if ((newlySevered & DismembermentMask.LeftLeg) != 0)
            {
                ScaleBoneToZero(LimbZone.LeftLeg);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.LeftLeg, Vector3.zero, Vector3.one * 0.95f);
            }

            if ((newlySevered & DismembermentMask.RightLeg) != 0)
            {
                ScaleBoneToZero(LimbZone.RightLeg);
                if (!reducedGore)
                    AttachJaggedStump(LimbZone.RightLeg, Vector3.zero, Vector3.one * 0.95f);
            }

            OnDismembermentChanged?.Invoke(newlySevered, _state.Mask, triggerZone);
            return newlySevered;
        }

        public void TriggerGore03Audiovisuals(
            DismembermentMask newlySevered,
            LimbZone zone,
            Vector3 impactWorldPos,
            Vector3 bulletDirWorld,
            float caliberEnergy,
            bool isLocalShooter,
            CoopProceduralViewModelAnimator localViewModel = null)
        {
            bool isHeadPop = (newlySevered & DismembermentMask.HeadObliterated) != 0;
            bool isLimbSever = (newlySevered & (
                DismembermentMask.LeftUpperArm |
                DismembermentMask.LeftForearm |
                DismembermentMask.RightUpperArm |
                DismembermentMask.RightForearm |
                DismembermentMask.LeftLeg |
                DismembermentMask.RightLeg)) != 0;

            if (!isHeadPop && !isLimbSever)
                return;

            LimbZone stumpZone = zone;
            if (isHeadPop)
                stumpZone = LimbZone.Head;
            else if ((newlySevered & DismembermentMask.LeftUpperArm) != 0)
                stumpZone = LimbZone.LeftUpperArm;
            else if ((newlySevered & DismembermentMask.RightUpperArm) != 0)
                stumpZone = LimbZone.RightUpperArm;

            int stumpIdx = (int)stumpZone;
            if (stumpIdx >= 0 && stumpIdx < BoneSlotCount)
            {
                ReleaseZoneArterialFountain(stumpIdx);
                Transform stumpTr = GetAttachedStumpTransform(stumpZone);
                _arterialFountainHandles[stumpIdx] = CoopArterialSprayPool.EnsureInstance().AcquireArterialFountain(
                    stumpTr,
                    impactWorldPos,
                    bulletDirWorld);
            }

            CoopBallisticGibPool.EnsureInstance().SpawnGibBurst(
                impactWorldPos,
                bulletDirWorld,
                isHeadPop,
                isHeadPop ? 6.8f : 5.4f,
                transform.position.y,
                NextSeed());

            if (!CoopGoreSettings.ReducedGoreEnabled)
            {
                CoopArterialSprayPool.EnsureInstance().SpawnBallisticSprayBurst(
                    impactWorldPos,
                    bulletDirWorld,
                    isHeadPop ? 8 : 6,
                    isCriticalOrSever: true);

                CoopExpandingBloodDecalPool decalPool = CoopExpandingBloodDecalPool.Instance;
                if (decalPool != null)
                {
                    decalPool.ProjectWallExitSplatter(
                        impactWorldPos,
                        bulletDirWorld,
                        isHeadPop ? 1.25f : 0.90f,
                        requireSolidSurface: true);

                    Vector3 exitDir = bulletDirWorld.sqrMagnitude > 0.0001f ? bulletDirWorld.normalized : Vector3.forward;
                    Vector3 exitVel = exitDir * (isHeadPop ? 9.5f : 7.2f) + Vector3.up * (isHeadPop ? 1.05f : 0.65f);
                    decalPool.ScheduleBallisticBloodSpray(
                        impactWorldPos,
                        exitVel,
                        rayCount: isHeadPop ? 4 : 2,
                        severity01: isHeadPop ? 1.0f : 0.75f,
                        seed: NextSeed(),
                        isCastOffArc: !isHeadPop,
                        isShotgunOrExplosive: isHeadPop);
                }
            }

            CoopGoreCrunchAudioController.EnsureInstance().TriggerCrunch(
                impactWorldPos,
                isHeadPop,
                caliberEnergy,
                isLocalShooter);

            if (isLocalShooter && isHeadPop)
            {
                if (localViewModel != null)
                    localViewModel.TriggerMicroHitstop(DismembermentFeelCalculator.HeadPopMicroHitstopSec);

                if (CoopLensBloodSplatterHud.ActiveInstance != null)
                {
                    Camera cam = Camera.main;
                    float distToCam = cam != null ? Vector3.Distance(cam.transform.position, impactWorldPos) : float.PositiveInfinity;
                    if (distToCam < VisceralBloodPersistenceDomain.LensMaxTriggerDistanceMeters)
                        CoopLensBloodSplatterHud.ActiveInstance.TriggerForDistance(distToCam);
                }
            }
        }

        public void ResetForPool()
        {
            ResetForPoolInternal(deferReparent: false);
        }

        private void ResetForPoolInternal(bool deferReparent)
        {
            if (!_initialized)
                return;

            for (int i = 0; i < BoneSlotCount; i++)
            {
                Transform bone = _zoneBones[i];
                if (bone != null)
                {
                    Vector3 restore = _initialBoneScales[i].sqrMagnitude > 0.0001f
                        ? _initialBoneScales[i]
                        : Vector3.one;
                    bone.localScale = restore;
                }
                ReleaseZoneStump((LimbZone)i, deferReparent);
            }

            _woundRenderer?.ClearWounds();
            _state.Reset(_archetypeId);
            _eyeGlowController?.ResetForRespawn();
        }

        private LimbZone ResolveArmSubZone(LimbZone upperZone, LimbZone forearmZone, Vector3 worldHitPoint)
        {
            Transform upper = _zoneBones[(int)upperZone];
            Transform forearm = _zoneBones[(int)forearmZone];
            if (upper == null || forearm == null)
                return upperZone;

            float dUpper = (worldHitPoint - upper.position).sqrMagnitude;
            float dForearm = (worldHitPoint - forearm.position).sqrMagnitude;
            return dForearm < dUpper ? forearmZone : upperZone;
        }

        private void ScaleBoneToZero(LimbZone zone)
        {
            int idx = (int)zone;
            if (idx < 0 || idx >= BoneSlotCount)
                return;

            Transform bone = _zoneBones[idx];
            if (bone != null)
                bone.localScale = Vector3.zero;
        }

        private void AttachJaggedStump(LimbZone zone, Vector3 localOffset, Vector3 localScale)
        {
            int idx = (int)zone;
            if (idx < 0 || idx >= BoneSlotCount || _stumpHandles[idx] >= 0)
                return;

            Transform parentJoint = _zoneParentJoints[idx] != null ? _zoneParentJoints[idx] : transform;
            CoopJaggedStumpPool pool = _explicitStumpPool != null
                ? _explicitStumpPool
                : CoopJaggedStumpPool.EnsureInstance();

            uint s = NextSeed();
            float rollDeg = (s % 360u);
            int variant = (int)((s >> 9) % CoopJaggedStumpPool.VariantCount);
            Quaternion rot = Quaternion.Euler(0f, rollDeg, 0f);

            _stumpHandles[idx] = pool.AcquireStump(parentJoint, localOffset, rot, localScale, variant);
        }

        private void ReleaseZoneStump(LimbZone zone, bool deferReparent = false)
        {
            int idx = (int)zone;
            if (idx < 0 || idx >= BoneSlotCount)
                return;

            ReleaseZoneArterialFountain(idx, deferReparent);

            int handle = _stumpHandles[idx];
            if (handle < 0)
                return;

            _stumpHandles[idx] = -1;
            CoopJaggedStumpPool pool = _explicitStumpPool != null ? _explicitStumpPool : CoopJaggedStumpPool.Instance;
            pool?.ReleaseStump(handle, deferReparent);
        }

        private void ReleaseZoneArterialFountain(int idx, bool deferReparent = false)
        {
            int fHandle = _arterialFountainHandles[idx];
            if (fHandle < 0)
                return;

            _arterialFountainHandles[idx] = -1;
            CoopArterialSprayPool.Instance?.ReleaseFountain(fHandle, deferReparent);
        }

        private uint NextSeed()
        {
            _rngSeed ^= _rngSeed << 13;
            _rngSeed ^= _rngSeed >> 17;
            _rngSeed ^= _rngSeed << 5;
            return _rngSeed;
        }

        private Transform ResolveParentJoint(Transform bone, Transform preferredParent)
        {
            if (preferredParent != null)
                return preferredParent;
            if (bone != null && bone.parent != null)
                return bone.parent;
            return transform;
        }

        private static Transform FindFirstChildNamed(Transform root, string primary, string secondary = null, string tertiary = null)
        {
            if (root == null)
                return null;

            Transform match = FindChildRecursive(root, primary);
            if (match != null || string.IsNullOrEmpty(secondary))
                return match;

            match = FindChildRecursive(root, secondary);
            if (match != null || string.IsNullOrEmpty(tertiary))
                return match;

            return FindChildRecursive(root, tertiary);
        }

        private static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (root == null || string.IsNullOrEmpty(targetName))
                return null;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (string.Equals(child.name, targetName, StringComparison.OrdinalIgnoreCase))
                    return child;

                Transform nested = FindChildRecursive(child, targetName);
                if (nested != null)
                    return nested;
            }

            return null;
        }
    }
}
