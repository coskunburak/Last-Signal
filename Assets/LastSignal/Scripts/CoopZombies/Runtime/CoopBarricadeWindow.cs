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
            public Vector3 RestLocalPos;
            public Quaternion RestLocalRot;
            public Vector3 RestLocalScale;
            public PlankAnimMode Mode;
            public float Timer;
            public float Duration;
            public Vector3 WorldVelocity;
            public Vector3 AngularVelocity;
            public Vector3 StartLocalPos;
            public Quaternion StartLocalRot;
            public bool HasBounced;
        }

        private const float FlyingOffDurationSeconds = 0.72f;
        private const float FlyingOffGravity = -14.5f;
        private const float FlyingOffShrinkWindowSeconds = 0.14f;
        private const float RepairFlyInDurationSeconds = 0.36f;

        [SerializeField] private string _socketId = "win_01";
        [SerializeField] private string _zoneId = "courtyard";
        [SerializeField] private Transform _exteriorPoint;
        [SerializeField] private Transform _interiorPoint;
        [SerializeField] private GameObject[] _plankVisuals = Array.Empty<GameObject>();

        private PlankAnimSlot[] _plankSlots = Array.Empty<PlankAnimSlot>();
        private CoopVfxPoolManager _vfxPool;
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
        public bool IsZombieVaultingOrGrace => Time.time < _vaultGraceUntilTime;
        public Vector3 ExteriorPosition => _exteriorPoint != null ? _exteriorPoint.position : transform.position + transform.forward * 1.4f;
        public Vector3 InteriorPosition => _interiorPoint != null ? _interiorPoint.position : transform.position - transform.forward * 1.6f;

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
                    StepRepairFlyInSlot(ref slot, dt);
                }
            }
        }

        public void Configure(string socketId, string zoneId, Transform exteriorPoint, Transform interiorPoint, GameObject[] plankVisuals)
        {
            _socketId = socketId;
            _zoneId = zoneId;
            _exteriorPoint = exteriorPoint;
            _interiorPoint = interiorPoint;
            _plankVisuals = plankVisuals ?? Array.Empty<GameObject>();
            _slotsInitialized = false;
            _cachedPlanks = int.MinValue;
            EnsurePlankSlotsInitialized();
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
            int clamped = Mathf.Clamp(plankCount, 0, BalanceCatalog.MaxBarricadePlanks);
            if (isInitialSync)
            {
                SyncPlanks(clamped);
                _cachedPlanks = int.MinValue;
                return;
            }

            if (clamped > CurrentVisualPlankCount)
            {
                TriggerPlankRepaired(clamped);
                _cachedPlanks = int.MinValue;
                if (playRepairAudio)
                {
                    SynchronizedRepairAudioCount++;
                    if (audio != null && audio.Catalog != null)
                        audio.PlayStationCue(audio.Catalog.BarricadeRepairClips, transform.position);
                }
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

            if (_vfxPool == null)
                _vfxPool = FindAnyObjectByType<CoopVfxPoolManager>();
            _vfxPool?.OnWeaponHitConfirmed(
                HitFeedbackTier.None,
                HitZoneKind.Torso,
                vfxPoint,
                -transform.forward,
                isEnvironment: true,
                spDelta: 0,
                OverclockTier.Tier0);
        }

        public void TriggerPlankRepaired(int newPlankCount)
        {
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
                    slot.Mode = PlankAnimMode.RepairFlyIn;
                    slot.Timer = 0f;
                    slot.Duration = RepairFlyInDurationSeconds;
                    slot.HasBounced = false;
                    if (slot.Collider != null)
                        slot.Collider.enabled = true;

                    float tiltSign = (i % 2 == 0) ? 1f : -1f;
                    slot.StartLocalPos = slot.RestLocalPos + new Vector3(0.18f * tiltSign, 0.16f, 0.72f);
                    slot.StartLocalRot = slot.RestLocalRot * Quaternion.Euler(12f, 24f * tiltSign, 16f * tiltSign);
                    slot.Transform.localPosition = slot.StartLocalPos;
                    slot.Transform.localRotation = slot.StartLocalRot;
                    slot.Transform.localScale = slot.RestLocalScale * 0.85f;
                    go.SetActive(true);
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
            bool repaired = match.TryRepairBarricade(SocketId);
            if (repaired) TriggerPlankRepaired(match.GetBarricadePlanks(SocketId));
            return repaired;
        }

        private void EnsurePlankSlotsInitialized()
        {
            if (_slotsInitialized && _plankSlots.Length == (_plankVisuals != null ? _plankVisuals.Length : 0))
                return;

            int count = _plankVisuals != null ? _plankVisuals.Length : 0;
            _plankSlots = count > 0 ? new PlankAnimSlot[count] : Array.Empty<PlankAnimSlot>();

            for (int i = 0; i < count; i++)
            {
                GameObject go = _plankVisuals[i];
                if (go == null)
                    continue;

                Transform tr = go.transform;
                _plankSlots[i] = new PlankAnimSlot
                {
                    Transform = tr,
                    Collider = go.GetComponent<Collider>(),
                    RestLocalPos = tr.localPosition,
                    RestLocalRot = tr.localRotation,
                    RestLocalScale = tr.localScale,
                    Mode = PlankAnimMode.Rest
                };
            }

            _slotsInitialized = true;
        }

        private static void ResetSlotToRest(ref PlankAnimSlot slot)
        {
            slot.Mode = PlankAnimMode.Rest;
            slot.Timer = 0f;
            slot.Duration = 0f;
            slot.HasBounced = false;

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

        private static void StepRepairFlyInSlot(ref PlankAnimSlot slot, float dt)
        {
            slot.Timer += dt;
            float duration = Mathf.Max(0.05f, slot.Duration);
            float t = Mathf.Clamp01(slot.Timer / duration);

            // Ease-out cubic swoop followed by a crisp nail-settle micro bounce (t > 0.78)
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv;
            float settle = t > 0.78f
                ? Mathf.Sin(((t - 0.78f) / 0.22f) * Mathf.PI) * 0.03f
                : 0f;

            Vector3 pos = Vector3.LerpUnclamped(slot.StartLocalPos, slot.RestLocalPos, eased);
            pos.z -= settle;
            slot.Transform.localPosition = pos;
            slot.Transform.localRotation = Quaternion.SlerpUnclamped(slot.StartLocalRot, slot.RestLocalRot, eased);
            slot.Transform.localScale = Vector3.Lerp(slot.RestLocalScale * 0.85f, slot.RestLocalScale, eased);

            if (t >= 1f)
                ResetSlotToRest(ref slot);
        }
    }
}
