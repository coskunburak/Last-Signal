using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;

namespace LastSignal.CoopZombies.Runtime
{
    public sealed class CoopBarricadeWindow : CoopInteractable
    {
        private enum PlankAnimMode : byte
        {
            Rest = 0,
            Straining = 1,
            FlyingOff = 2,
            RepairFlyIn = 3
        }

        private struct PlankAnimSlot
        {
            public Transform Transform;
            public Collider Collider;
            public MeshFilter MeshFilter;
            public Renderer Renderer;
            public MaterialPropertyBlock TintBlock;
            public Color BaseWoodColor;
            public Vector3 BaseLocalPos;
            public Quaternion BaseLocalRot;
            public Vector3 BaseLocalScale;
            public bool HasCapturedBasePose;
            public BarricadePlankLayoutOffset Layout;
            public Vector3 RestLocalPos;
            public Quaternion RestLocalRot;
            public Vector3 RestLocalScale;
            public PlankAnimMode Mode;
            public float Timer;
            public float Duration;
            public float DelayRemaining;
            public float RattleTimer;
            public float RattleDuration;
            public float RattlePhase;
            public Vector3 WorldVelocity;
            public Vector3 AngularVelocity;
            public Vector3 StartLocalPos;
            public Quaternion StartLocalRot;
            public bool HasBounced;
            public bool ImpactFired;
            public bool PlayImpactAudio;
            public bool IsLocalPlayerInitiated;
            public int TargetPlankCountForImpact;
        }

        private const float FlyingOffDurationSeconds = 0.72f;
        private const float FlyingOffGravity = -14.5f;
        private const float FlyingOffShrinkWindowSeconds = 0.14f;
        private const float RepairFlyInDurationSeconds = BarricadeFeelDomain.RepairFlyInDurationSeconds;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly Color DefaultWoodColor = new Color(0.42f, 0.28f, 0.16f, 1.0f);

        [SerializeField] private string _socketId = "win_01";
        [SerializeField] private string _zoneId = "courtyard";
        [SerializeField] private Transform _exteriorPoint;
        [SerializeField] private Transform _interiorPoint;
        [SerializeField] private GameObject[] _plankVisuals = Array.Empty<GameObject>();
        [SerializeField] private bool _useAsymmetricCrookedLayout = true;

        private PlankAnimSlot[] _plankSlots = Array.Empty<PlankAnimSlot>();
        private CoopVfxPoolManager _vfxPool;
        private CoopPriorityAudioDirector _boundAudioDirector;
        private CoopPlayerController _lastLocalPlayer;
        private bool _slotsInitialized;
        private int _cachedPlanks = int.MinValue;
        private bool _cachedVaultBlocked;
        private bool _cachedCapReached;
        private string _cachedPrompt = string.Empty;
        private float _vaultGraceUntilTime = float.NegativeInfinity;

        public override InteractPriority Priority => InteractPriority.Barricade;
        public SocketId SocketId => new SocketId(_socketId);
        public ZoneId ZoneId => new ZoneId(_zoneId);
        public int CurrentVisualPlankCount { get; private set; } = BalanceCatalog.MaxBarricadePlanks;
        public int SynchronizedRepairAudioCount { get; private set; }
        public int SlamImpactCount { get; private set; }
        public bool HasAppliedAsymmetricLayout { get; private set; }
        public bool IsZombieVaultingOrGrace => Time.time < _vaultGraceUntilTime;
        public Vector3 ExteriorPosition => _exteriorPoint != null ? _exteriorPoint.position : transform.position + transform.forward * 1.4f;
        public Vector3 InteriorPosition => _interiorPoint != null ? _interiorPoint.position : transform.position - transform.forward * 1.6f;

        public int ActiveFlyInPlankCount
        {
            get
            {
                if (!_slotsInitialized || _plankSlots.Length == 0)
                    return 0;

                int active = 0;
                for (int i = 0; i < _plankSlots.Length; i++)
                {
                    if (_plankSlots[i].Mode == PlankAnimMode.RepairFlyIn)
                        active++;
                }
                return active;
            }
        }

        public bool TryGetPlankRestPose(int index, out Vector3 localPos, out Quaternion localRot, out Vector3 localScale)
        {
            EnsurePlankSlotsInitialized();
            if (index >= 0 && index < _plankSlots.Length && _plankSlots[index].Transform != null)
            {
                localPos = _plankSlots[index].RestLocalPos;
                localRot = _plankSlots[index].RestLocalRot;
                localScale = _plankSlots[index].RestLocalScale;
                return true;
            }

            localPos = Vector3.zero;
            localRot = Quaternion.identity;
            localScale = Vector3.one;
            return false;
        }

        private void Awake()
        {
            EnsurePlankSlotsInitialized();
        }

        private void Update()
        {
            if (!_slotsInitialized || _plankSlots.Length == 0)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            for (int i = 0; i < _plankSlots.Length; i++)
            {
                ref PlankAnimSlot slot = ref _plankSlots[i];
                if (slot.Transform == null)
                    continue;

                if (slot.Mode == PlankAnimMode.FlyingOff)
                {
                    StepFlyingOffSlot(ref slot, dt);
                }
                else if (slot.Mode == PlankAnimMode.RepairFlyIn)
                {
                    StepRepairFlyInSlot(ref slot, i, dt);
                }
                else if (slot.Mode == PlankAnimMode.Rest && slot.RattleDuration > 0f && slot.RattleTimer < slot.RattleDuration)
                {
                    StepNeighborRattle(ref slot, dt);
                }
            }
        }

        public void Configure(string socketId, string zoneId, Transform exteriorPoint, Transform interiorPoint, GameObject[] plankVisuals)
        {
            _socketId = socketId;
            _zoneId = zoneId;
            _exteriorPoint = exteriorPoint;
            _interiorPoint = interiorPoint;

            GameObject[] nextVisuals = plankVisuals ?? Array.Empty<GameObject>();
            _plankVisuals = nextVisuals;
            _slotsInitialized = false;
            _cachedPlanks = int.MinValue;
            EnsurePlankSlotsInitialized();
        }

        private static bool AreSameVisualArray(GameObject[] a, GameObject[] b)
        {
            if (ReferenceEquals(a, b))
                return true;
            if (a == null || b == null || a.Length != b.Length)
                return false;

            for (int i = 0; i < a.Length; i++)
            {
                if (!ReferenceEquals(a[i], b[i]))
                    return false;
            }
            return true;
        }

        public void SyncPlanks(int plankCount)
        {
            EnsurePlankSlotsInitialized();
            int clamped = Mathf.Clamp(plankCount, 0, BalanceCatalog.MaxBarricadePlanks);
            CurrentVisualPlankCount = clamped;

            for (int i = 0; i < _plankVisuals.Length; i++)
            {
                GameObject go = _plankVisuals[i];
                if (go == null)
                    continue;

                if (i < _plankSlots.Length)
                    ResetSlotToRest(ref _plankSlots[i]);

                go.SetActive(i < clamped);
            }
        }

        public void ApplyAuthoritativePlankCount(
            int plankCount,
            bool isInitialSync,
            CoopPriorityAudioDirector audio = null,
            bool playRepairAudio = true)
        {
            if (audio != null)
                _boundAudioDirector = audio;

            int clamped = Mathf.Clamp(plankCount, 0, BalanceCatalog.MaxBarricadePlanks);
            if (isInitialSync)
            {
                SyncPlanks(clamped);
                _cachedPlanks = int.MinValue;
                return;
            }

            if (clamped > CurrentVisualPlankCount)
            {
                TriggerPlankRepairedInternal(clamped, playAudio: playRepairAudio, isLocalPlayerInitiated: false, audioOverride: audio);
                _cachedPlanks = int.MinValue;
                if (playRepairAudio)
                    SynchronizedRepairAudioCount++;
            }
            else if (clamped < CurrentVisualPlankCount)
            {
                TriggerPlankTorn(clamped, ExteriorPosition);
                _cachedPlanks = int.MinValue;
            }
            else
            {
                CurrentVisualPlankCount = clamped;
            }
        }

        public Vector3 GetActivePlankWorldPosition(int currentPlanks)
        {
            if (_plankVisuals != null && _plankVisuals.Length > 0)
            {
                int index = Mathf.Clamp(currentPlanks - 1, 0, _plankVisuals.Length - 1);
                if (_plankVisuals[index] != null)
                    return _plankVisuals[index].transform.position;
            }

            return transform.position + Vector3.up * 1.15f;
        }

        public void SetTearStrain(int currentPlanks, float normalizedProgress01, Vector3 pullerWorldPos)
        {
            EnsurePlankSlotsInitialized();
            if (_plankSlots.Length == 0)
                return;

            int targetIndex = Mathf.Clamp(currentPlanks - 1, 0, _plankSlots.Length - 1);
            for (int i = 0; i < _plankSlots.Length; i++)
            {
                if (i != targetIndex && _plankSlots[i].Mode == PlankAnimMode.Straining)
                    ResetSlotToRest(ref _plankSlots[i]);
            }

            if (currentPlanks <= 0)
                return;

            ref PlankAnimSlot slot = ref _plankSlots[targetIndex];
            GameObject go = _plankVisuals[targetIndex];
            if (go == null || slot.Transform == null || !go.activeSelf || slot.Mode == PlankAnimMode.FlyingOff || slot.Mode == PlankAnimMode.RepairFlyIn)
                return;

            slot.Mode = PlankAnimMode.Straining;

            float p = Mathf.Clamp01(normalizedProgress01);
            float pullEnvelope = p < 0.12f ? 0f : Mathf.Clamp01((p - 0.12f) / 0.88f);
            float freq = Mathf.Lerp(22f, 38f, pullEnvelope);
            float timePhase = Time.time * freq + targetIndex * 1.7f;
            float rattleX = Mathf.Sin(timePhase) * 0.018f * pullEnvelope;
            float rattleY = Mathf.Cos(timePhase * 1.27f) * 0.022f * pullEnvelope;

            // Beat surges align with the 1.80s human-curve double wrench & peak snap
            float surge1 = Mathf.Exp(-Mathf.Pow((p - 0.40f) * 8f, 2f)) * 0.06f;
            float surge2 = Mathf.Exp(-Mathf.Pow((p - 0.62f) * 8f, 2f)) * 0.08f;
            float snapRamp = p > 0.72f ? Mathf.Clamp01((p - 0.72f) / 0.24f) * 0.15f : 0f;
            float outwardBend = Mathf.Min(0.15f, surge1 + surge2 + snapRamp);

            Vector3 localOffset = new Vector3(rattleX, rattleY, -outwardBend);
            slot.Transform.localPosition = slot.RestLocalPos + localOffset;

            float twistZ = Mathf.Sin(timePhase * 0.55f) * 7.5f * pullEnvelope;
            float yawY = Mathf.Sin((p - 0.35f) * Mathf.PI * 2f) * 6.0f * pullEnvelope;
            float pitchX = -8.5f * pullEnvelope;
            slot.Transform.localRotation = slot.RestLocalRot * Quaternion.Euler(pitchX, yawY, twistZ);
            slot.Transform.localScale = slot.RestLocalScale;
        }

        public void ClearTearStrain()
        {
            if (!_slotsInitialized)
                return;

            for (int i = 0; i < _plankSlots.Length; i++)
            {
                if (_plankSlots[i].Mode == PlankAnimMode.Straining)
                    ResetSlotToRest(ref _plankSlots[i]);
            }
        }

        public void TriggerPlankTorn(int remainingPlanks, Vector3 pullerWorldPos)
        {
            EnsurePlankSlotsInitialized();
            CurrentVisualPlankCount = Mathf.Clamp(remainingPlanks, 0, BalanceCatalog.MaxBarricadePlanks);
            if (_plankVisuals == null || _plankVisuals.Length == 0)
                return;

            int clampedRemaining = Mathf.Clamp(remainingPlanks, 0, _plankVisuals.Length);
            Vector3 vfxPoint = GetActivePlankWorldPosition(clampedRemaining + 1);

            for (int i = 0; i < _plankSlots.Length; i++)
            {
                GameObject go = _plankVisuals[i];
                if (go == null)
                    continue;

                ref PlankAnimSlot slot = ref _plankSlots[i];
                if (i == clampedRemaining && go.activeSelf)
                {
                    if (slot.Collider != null)
                        slot.Collider.enabled = false;

                    slot.Mode = PlankAnimMode.FlyingOff;
                    slot.Timer = 0f;
                    slot.Duration = FlyingOffDurationSeconds;
                    slot.HasBounced = false;

                    Vector3 outward = slot.Transform.position - pullerWorldPos;
                    outward.y = 0f;
                    if (outward.sqrMagnitude < 0.01f)
                        outward = -transform.forward;
                    else
                        outward = (-transform.forward * 0.65f - outward.normalized * 0.35f).normalized;

                    float lateralSign = (i % 2 == 0) ? 1f : -1f;
                    Vector3 side = Vector3.Cross(Vector3.up, -transform.forward) * lateralSign;
                    slot.WorldVelocity = outward * 3.8f + side * 1.45f + Vector3.up * 2.6f;
                    slot.AngularVelocity = new Vector3(310f * lateralSign, 240f, 420f * -lateralSign);
                    vfxPoint = slot.Transform.position;
                }
                else if (i < clampedRemaining)
                {
                    ResetSlotToRest(ref slot);
                    go.SetActive(true);
                }
                else if (slot.Mode != PlankAnimMode.FlyingOff)
                {
                    ResetSlotToRest(ref slot);
                    go.SetActive(false);
                }
            }

            Vector3 tearNormal = -transform.forward;
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.BarricadePlankTear, vfxPoint, tearNormal);
            TriggerNeighborPlankRattle(excludeIndex: clampedRemaining);

            if (_vfxPool == null)
                _vfxPool = CoopVfxPoolManager.Instance != null ? CoopVfxPoolManager.Instance : FindAnyObjectByType<CoopVfxPoolManager>();
            _vfxPool?.SpawnBarricadeWoodImpactBurst(vfxPoint, tearNormal, isTear: true);
        }

        public void TriggerPlankRepaired(int newPlankCount)
        {
            TriggerPlankRepairedInternal(newPlankCount, playAudio: true, isLocalPlayerInitiated: false, audioOverride: null);
        }

        public void TriggerCarpenterCascadeRepair(int targetPlankCount, float initialDelaySeconds = 0f)
        {
            EnsurePlankSlotsInitialized();
            int clampedTarget = Mathf.Clamp(targetPlankCount, 0, BalanceCatalog.MaxBarricadePlanks);
            CurrentVisualPlankCount = clampedTarget;
            if (_plankVisuals == null || _plankVisuals.Length == 0)
                return;

            int cascadeOrder = 0;
            for (int i = 0; i < _plankSlots.Length && i < clampedTarget; i++)
            {
                GameObject go = _plankVisuals[i];
                if (go == null)
                    continue;

                ref PlankAnimSlot slot = ref _plankSlots[i];
                bool alreadyRestored = go.activeSelf && slot.Mode == PlankAnimMode.Rest;
                if (alreadyRestored || slot.Transform == null)
                    continue;

                float delay = Mathf.Max(0f, initialDelaySeconds) + (cascadeOrder * BarricadeFeelDomain.CarpenterPlankStaggerSeconds);
                bool playSlamAudio = (cascadeOrder & 1) == 0 || i == clampedTarget - 1;
                SetupRepairFlyInSlot(
                    ref slot,
                    i,
                    i + 1,
                    delaySeconds: delay,
                    playAudio: playSlamAudio,
                    isLocalPlayerInitiated: false);
                go.SetActive(true);
                cascadeOrder++;
            }

            for (int i = clampedTarget; i < _plankSlots.Length; i++)
            {
                GameObject go = _plankVisuals[i];
                if (go != null && _plankSlots[i].Mode != PlankAnimMode.FlyingOff)
                {
                    ResetSlotToRest(ref _plankSlots[i]);
                    go.SetActive(false);
                }
            }
        }

        private void TriggerPlankRepairedInternal(
            int newPlankCount,
            bool playAudio,
            bool isLocalPlayerInitiated,
            CoopPriorityAudioDirector audioOverride)
        {
            if (audioOverride != null)
                _boundAudioDirector = audioOverride;

            EnsurePlankSlotsInitialized();
            CurrentVisualPlankCount = Mathf.Clamp(newPlankCount, 0, BalanceCatalog.MaxBarricadePlanks);
            if (_plankVisuals == null || _plankVisuals.Length == 0)
                return;

            int clampedCount = Mathf.Clamp(newPlankCount, 0, _plankVisuals.Length);
            int repairedIndex = clampedCount - 1;

            for (int i = 0; i < _plankSlots.Length; i++)
            {
                GameObject go = _plankVisuals[i];
                if (go == null)
                    continue;

                ref PlankAnimSlot slot = ref _plankSlots[i];
                if (i == repairedIndex && slot.Transform != null)
                {
                    SetupRepairFlyInSlot(
                        ref slot,
                        i,
                        clampedCount,
                        delaySeconds: 0f,
                        playAudio: playAudio,
                        isLocalPlayerInitiated: isLocalPlayerInitiated);
                    go.SetActive(true);

                    if (playAudio)
                    {
                        CoopPriorityAudioDirector audioDirector = ResolveAudioDirector();
                        audioDirector?.PlayBarricadeSlideSwoosh(slot.Transform.position, i);
                    }

                    if (isLocalPlayerInitiated && _lastLocalPlayer != null)
                        _lastLocalPlayer.TriggerBarricadeGrabFeedback(slot.Layout.ApproachSideSign);
                }
                else if (i < clampedCount)
                {
                    if (slot.Mode != PlankAnimMode.RepairFlyIn)
                        ResetSlotToRest(ref slot);
                    go.SetActive(true);
                }
                else if (slot.Mode != PlankAnimMode.FlyingOff)
                {
                    ResetSlotToRest(ref slot);
                    go.SetActive(false);
                }
            }
        }

        private void SetupRepairFlyInSlot(
            ref PlankAnimSlot slot,
            int slotIndex,
            int targetPlankCount,
            float delaySeconds,
            bool playAudio,
            bool isLocalPlayerInitiated)
        {
            slot.Mode = PlankAnimMode.RepairFlyIn;
            slot.Timer = 0f;
            slot.Duration = RepairFlyInDurationSeconds;
            slot.DelayRemaining = delaySeconds;
            slot.RattleTimer = 0f;
            slot.RattleDuration = 0f;
            slot.HasBounced = false;
            slot.ImpactFired = false;
            slot.PlayImpactAudio = playAudio;
            slot.IsLocalPlayerInitiated = isLocalPlayerInitiated;
            slot.TargetPlankCountForImpact = targetPlankCount;

            if (slot.Collider != null)
                slot.Collider.enabled = true;

            float sideSign = slot.Layout.ApproachSideSign != 0f
                ? slot.Layout.ApproachSideSign
                : ((slotIndex % 2 == 0) ? 1f : -1f);

            slot.StartLocalPos = slot.RestLocalPos + new Vector3(0.32f * sideSign, -0.24f, 0.84f);
            slot.StartLocalRot = slot.RestLocalRot * Quaternion.Euler(18f, -28f * sideSign, 26f * sideSign);
            slot.Transform.localPosition = slot.StartLocalPos;
            slot.Transform.localRotation = slot.StartLocalRot;
            slot.Transform.localScale = delaySeconds > 0f
                ? slot.RestLocalScale * 0.001f
                : slot.RestLocalScale * 0.84f;
        }

        public void NotifyZombieVaultStarted(float vaultDurationSeconds)
        {
            _vaultGraceUntilTime = Mathf.Max(
                _vaultGraceUntilTime,
                Time.time + Mathf.Max(0f, vaultDurationSeconds) + BalanceCatalog.BarricadeVaultRepairGraceSeconds);
        }

        public bool CanRepairNow(CoopZombieMatchController match)
        {
            if (match == null || IsZombieVaultingOrGrace)
                return false;
            return match.GetBarricadePlanks(SocketId) < BalanceCatalog.MaxBarricadePlanks;
        }

        public override bool CanExecute(CoopZombieMatchController match, CoopPlayerController player)
        {
            return CanRepairNow(match);
        }

        public override string GetPrompt(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null) return string.Empty;
            int planks = match.GetBarricadePlanks(SocketId);
            bool vaultBlocked = IsZombieVaultingOrGrace;
            bool capReached = match.GetLocalLedger().BarricadeSpEarnedThisWave >= BalanceCatalog.BarricadeWaveSpCap;

            if (_cachedPlanks != planks || _cachedVaultBlocked != vaultBlocked || _cachedCapReached != capReached)
            {
                _cachedPlanks = planks;
                _cachedVaultBlocked = vaultBlocked;
                _cachedCapReached = capReached;

                if (planks >= BalanceCatalog.MaxBarricadePlanks)
                    _cachedPrompt = $"Barricade Repaired ({planks}/{BalanceCatalog.MaxBarricadePlanks})";
                else if (vaultBlocked)
                    _cachedPrompt = "Barricade Blocked (Zombie Vaulting)";
                else if (capReached)
                    _cachedPrompt = $"[HOLD F] Repair Barricade ({planks}/{BalanceCatalog.MaxBarricadePlanks})  [WAVE SP CAP]";
                else
                    _cachedPrompt = $"[HOLD F] Repair Barricade ({planks}/{BalanceCatalog.MaxBarricadePlanks})  +{BalanceCatalog.BarricadeRepairSpReward} SP";
            }
            return _cachedPrompt;
        }

        public override bool TryInteract(CoopZombieMatchController match, CoopPlayerController player)
        {
            if (match == null || IsZombieVaultingOrGrace) return false;
            if (player != null)
                _lastLocalPlayer = player;
            bool repaired = match.TryRepairBarricade(SocketId);
            if (repaired)
            {
                TriggerPlankRepairedInternal(
                    match.GetBarricadePlanks(SocketId),
                    playAudio: true,
                    isLocalPlayerInitiated: player != null,
                    audioOverride: null);
            }
            return repaired;
        }

        private void EnsurePlankSlotsInitialized()
        {
            int count = _plankVisuals != null ? _plankVisuals.Length : 0;
            if (_slotsInitialized && _plankSlots.Length == count)
                return;

            PlankAnimSlot[] previousSlots = _plankSlots;
            _plankSlots = count > 0 ? new PlankAnimSlot[count] : Array.Empty<PlankAnimSlot>();
            uint windowSeed = BarricadeFeelDomain.HashSocketId(_socketId);
            bool appliedAsymmetric = false;

            for (int i = 0; i < count; i++)
            {
                GameObject go = _plankVisuals[i];
                if (go == null)
                    continue;

                Transform tr = go.transform;
                bool preservedBase = false;
                Vector3 basePos = tr.localPosition;
                Quaternion baseRot = tr.localRotation;
                Vector3 baseScale = tr.localScale;
                Color baseWoodColor = DefaultWoodColor;
                MaterialPropertyBlock existingBlock = null;

                if (previousSlots != null)
                {
                    for (int p = 0; p < previousSlots.Length; p++)
                    {
                        if (ReferenceEquals(previousSlots[p].Transform, tr) && previousSlots[p].HasCapturedBasePose)
                        {
                            basePos = previousSlots[p].BaseLocalPos;
                            baseRot = previousSlots[p].BaseLocalRot;
                            baseScale = previousSlots[p].BaseLocalScale;
                            baseWoodColor = previousSlots[p].BaseWoodColor;
                            existingBlock = previousSlots[p].TintBlock;
                            preservedBase = true;
                            break;
                        }
                    }
                }

                Collider col = go.GetComponent<Collider>() ?? go.GetComponentInChildren<Collider>(true);
                MeshFilter mf = go.GetComponent<MeshFilter>() ?? go.GetComponentInChildren<MeshFilter>(true);
                Renderer rend = go.GetComponent<Renderer>() ?? go.GetComponentInChildren<Renderer>(true);

                if (mf != null && (mf.sharedMesh == null || string.Equals(mf.sharedMesh.name, "Cube", StringComparison.Ordinal)))
                {
                    mf.sharedMesh = CoopProductionMeshFactory.GetOrCreateSharedBarricadePlankMesh();
                    if (rend != null)
                    {
                        Material woodMat = rend.sharedMaterial;
                        Material nailMat = CoopProductionMeshFactory.GetOrCreateSharedBarricadeNailMaterial();
                        if (woodMat != null && nailMat != null)
                            rend.sharedMaterials = new[] { woodMat, nailMat };
                    }
                }

                if (!preservedBase && rend != null && rend.sharedMaterial != null)
                {
                    Material woodMat = rend.sharedMaterial;
                    if (woodMat.HasProperty(BaseColorId))
                        baseWoodColor = woodMat.GetColor(BaseColorId);
                    else if (woodMat.HasProperty(ColorId))
                        baseWoodColor = woodMat.GetColor(ColorId);
                }

                BarricadePlankLayoutOffset layout = BarricadeFeelDomain.ComputeCrookedPlankLayout(windowSeed, i, count);
                Vector3 restPos = basePos;
                Quaternion restRot = baseRot;
                Vector3 restScale = baseScale;

                if (_useAsymmetricCrookedLayout)
                {
                    restPos = basePos + new Vector3(layout.OffsetX, layout.OffsetY, layout.OffsetZ);
                    restRot = baseRot * Quaternion.Euler(layout.PitchDegX, layout.YawDegY, layout.RollDegZ);
                    restScale = new Vector3(
                        baseScale.x * layout.ScaleMultX,
                        baseScale.y * layout.ScaleMultY,
                        baseScale.z * layout.ScaleMultZ);
                    appliedAsymmetric = true;
                }

                MaterialPropertyBlock block = existingBlock ?? new MaterialPropertyBlock();
                if (rend != null && _useAsymmetricCrookedLayout)
                {
                    Color weathered = new Color(
                        Mathf.Clamp01(baseWoodColor.r * layout.WeatheredTintFactor),
                        Mathf.Clamp01(baseWoodColor.g * layout.WeatheredTintFactor),
                        Mathf.Clamp01(baseWoodColor.b * layout.WeatheredTintFactor),
                        baseWoodColor.a);
                    block.SetColor(BaseColorId, weathered);
                    block.SetColor(ColorId, weathered);
                    rend.SetPropertyBlock(block, 0);
                }

                tr.localPosition = restPos;
                tr.localRotation = restRot;
                tr.localScale = restScale;

                _plankSlots[i] = new PlankAnimSlot
                {
                    Transform = tr,
                    Collider = col,
                    MeshFilter = mf,
                    Renderer = rend,
                    TintBlock = block,
                    BaseWoodColor = baseWoodColor,
                    BaseLocalPos = basePos,
                    BaseLocalRot = baseRot,
                    BaseLocalScale = baseScale,
                    HasCapturedBasePose = true,
                    Layout = layout,
                    RestLocalPos = restPos,
                    RestLocalRot = restRot,
                    RestLocalScale = restScale,
                    Mode = PlankAnimMode.Rest
                };
            }

            HasAppliedAsymmetricLayout = appliedAsymmetric;
            _slotsInitialized = true;
        }

        private static void ResetSlotToRest(ref PlankAnimSlot slot)
        {
            slot.Mode = PlankAnimMode.Rest;
            slot.Timer = 0f;
            slot.Duration = 0f;
            slot.DelayRemaining = 0f;
            slot.RattleTimer = 0f;
            slot.RattleDuration = 0f;
            slot.HasBounced = false;
            slot.ImpactFired = false;
            slot.PlayImpactAudio = false;
            slot.IsLocalPlayerInitiated = false;

            if (slot.Transform != null)
            {
                slot.Transform.localPosition = slot.RestLocalPos;
                slot.Transform.localRotation = slot.RestLocalRot;
                slot.Transform.localScale = slot.RestLocalScale;
            }

            if (slot.Collider != null)
                slot.Collider.enabled = true;
        }

        private void StepFlyingOffSlot(ref PlankAnimSlot slot, float dt)
        {
            slot.Timer += dt;
            slot.WorldVelocity.y += FlyingOffGravity * dt;

            Vector3 pos = slot.Transform.position + slot.WorldVelocity * dt;
            if (pos.y <= 0.08f)
            {
                pos.y = 0.08f;
                if (!slot.HasBounced)
                {
                    slot.HasBounced = true;
                    slot.WorldVelocity.y = Mathf.Abs(slot.WorldVelocity.y) * 0.35f;
                    slot.WorldVelocity.x *= 0.65f;
                    slot.WorldVelocity.z *= 0.65f;
                }
                else
                {
                    slot.WorldVelocity.y = 0f;
                    slot.WorldVelocity.x *= Mathf.Max(0f, 1f - 4f * dt);
                    slot.WorldVelocity.z *= Mathf.Max(0f, 1f - 4f * dt);
                }
            }

            slot.Transform.position = pos;
            slot.Transform.rotation = slot.Transform.rotation * Quaternion.Euler(slot.AngularVelocity * dt);

            float remaining = slot.Duration - slot.Timer;
            if (remaining <= FlyingOffShrinkWindowSeconds)
            {
                float shrinkT = Mathf.Clamp01(remaining / FlyingOffShrinkWindowSeconds);
                slot.Transform.localScale = slot.RestLocalScale * shrinkT;
            }

            if (slot.Timer >= slot.Duration)
            {
                GameObject go = slot.Transform.gameObject;
                ResetSlotToRest(ref slot);
                go.SetActive(false);
            }
        }

        private void StepRepairFlyInSlot(ref PlankAnimSlot slot, int slotIndex, float dt)
        {
            if (slot.DelayRemaining > 0f)
            {
                slot.DelayRemaining -= dt;
                if (slot.DelayRemaining > 0f)
                {
                    slot.Transform.localScale = slot.RestLocalScale * 0.001f;
                    return;
                }

                slot.DelayRemaining = 0f;
                slot.Transform.localPosition = slot.StartLocalPos;
                slot.Transform.localRotation = slot.StartLocalRot;
                slot.Transform.localScale = slot.RestLocalScale * 0.84f;

                if (slot.PlayImpactAudio)
                    ResolveAudioDirector()?.PlayBarricadeSlideSwoosh(slot.Transform.position, slotIndex);
            }

            slot.Timer += dt;
            float duration = Mathf.Max(0.05f, slot.Duration);
            float t = Mathf.Clamp01(slot.Timer / duration);

            BarricadeFeelDomain.EvaluateRepairFlyIn(
                t,
                out float travelAlpha,
                out float slamOvertravelZ,
                out float settleRollDeg,
                out bool isPastImpact);

            Vector3 pos = Vector3.LerpUnclamped(slot.StartLocalPos, slot.RestLocalPos, travelAlpha);
            pos.z -= slamOvertravelZ;
            slot.Transform.localPosition = pos;

            if (isPastImpact)
                slot.Transform.localRotation = slot.RestLocalRot * Quaternion.Euler(0f, 0f, settleRollDeg);
            else
                slot.Transform.localRotation = Quaternion.SlerpUnclamped(slot.StartLocalRot, slot.RestLocalRot, travelAlpha);

            float scaleT = isPastImpact ? 1f : travelAlpha;
            slot.Transform.localScale = Vector3.Lerp(slot.RestLocalScale * 0.84f, slot.RestLocalScale, scaleT);

            if (isPastImpact && !slot.ImpactFired)
            {
                slot.ImpactFired = true;
                SlamImpactCount++;
                HandlePlankSlamImpact(ref slot, slotIndex);
            }

            if (t >= 1f)
                ResetSlotToRest(ref slot);
        }

        private void StepNeighborRattle(ref PlankAnimSlot slot, float dt)
        {
            slot.RattleTimer += dt;
            if (slot.RattleTimer >= slot.RattleDuration)
            {
                slot.RattleTimer = 0f;
                slot.RattleDuration = 0f;
                slot.Transform.localPosition = slot.RestLocalPos;
                slot.Transform.localRotation = slot.RestLocalRot;
                return;
            }

            BarricadeFeelDomain.EvaluateNeighborRattle(
                slot.RattleTimer,
                slot.RattleDuration,
                slot.RattlePhase,
                out float offsetZ,
                out float offsetY,
                out float rollDeg);

            slot.Transform.localPosition = slot.RestLocalPos + new Vector3(0f, offsetY, offsetZ);
            slot.Transform.localRotation = slot.RestLocalRot * Quaternion.Euler(0f, 0f, rollDeg);
        }

        private void HandlePlankSlamImpact(ref PlankAnimSlot slot, int slotIndex)
        {
            Vector3 slamWorldPos = slot.Transform.position;
            Vector3 impactNormal = transform.forward;
            int newPlankCount = Mathf.Clamp(
                slot.TargetPlankCountForImpact > 0 ? slot.TargetPlankCountForImpact : (slotIndex + 1),
                1,
                BalanceCatalog.MaxBarricadePlanks);
            bool isFinalSeal = newPlankCount >= BalanceCatalog.MaxBarricadePlanks;

            TriggerNeighborPlankRattle(excludeIndex: slotIndex);
            CoopSpatialCameraImpulseDirector.TryTrigger(SpatialImpulseKind.BarricadePlankSlam, slamWorldPos, -impactNormal);

            CoopPlayerController player = _lastLocalPlayer != null ? _lastLocalPlayer : FindAnyObjectByType<CoopPlayerController>();
            if (player != null)
            {
                _lastLocalPlayer = player;
                player.TriggerBarricadeSlamFeedback(
                    newPlankCount,
                    BalanceCatalog.MaxBarricadePlanks,
                    slot.Layout.ApproachSideSign,
                    isFinalSeal,
                    slamWorldPos);
            }

            if (slot.PlayImpactAudio)
            {
                ResolveAudioDirector()?.PlayBarricadePlankSlam(
                    slamWorldPos,
                    newPlankCount,
                    BalanceCatalog.MaxBarricadePlanks,
                    isFinalSeal);
            }

            if (_vfxPool == null)
                _vfxPool = CoopVfxPoolManager.Instance != null ? CoopVfxPoolManager.Instance : FindAnyObjectByType<CoopVfxPoolManager>();

            if (_vfxPool != null)
            {
                Vector3 leftJambPos = slot.Transform.TransformPoint(new Vector3(-0.42f, 0f, 0.35f));
                Vector3 rightJambPos = slot.Transform.TransformPoint(new Vector3(0.42f, 0f, 0.35f));
                _vfxPool.SpawnBarricadeWoodImpactBurst(leftJambPos, impactNormal, isTear: false);
                _vfxPool.SpawnBarricadeWoodImpactBurst(rightJambPos, impactNormal, isTear: false);
            }
        }

        private void TriggerNeighborPlankRattle(int excludeIndex)
        {
            if (!_slotsInitialized || _plankSlots.Length == 0)
                return;

            for (int i = 0; i < _plankSlots.Length; i++)
            {
                if (i == excludeIndex || _plankVisuals[i] == null || !_plankVisuals[i].activeSelf)
                    continue;

                if (_plankSlots[i].Mode == PlankAnimMode.Rest)
                {
                    _plankSlots[i].RattleTimer = 0f;
                    _plankSlots[i].RattleDuration = BarricadeFeelDomain.NeighborRattleDurationSeconds;
                    _plankSlots[i].RattlePhase = i * 1.45f;
                }
            }
        }

        private CoopPriorityAudioDirector ResolveAudioDirector()
        {
            if (_boundAudioDirector != null)
                return _boundAudioDirector;
            if (CoopPriorityAudioDirector.Instance != null)
                return CoopPriorityAudioDirector.Instance;
            return null;
        }
    }
}
