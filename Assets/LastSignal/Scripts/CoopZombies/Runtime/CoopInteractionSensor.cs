using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-GC 1:1 Prompt = Authority interaction sensor implementing the deterministic priority stack:
    /// ReviveTeammate (100) &gt; PowerUpOrb (90) &gt; Barricade (60) &gt; ArenaStation (50).
    /// </summary>
    public sealed class CoopInteractionSensor : MonoBehaviour
    {
        private const int BufferCapacity = 32;
        private const int SafeInteractMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
        private const float ReviveBreakGraceSeconds = 0.25f;
        private const float ReviveGraceMaxRangeMeters = 2.75f;

        private readonly Collider[] _overlapBuffer = new Collider[BufferCapacity];
        private readonly RaycastHit[] _losHits = new RaycastHit[8];
        private readonly InteractionCandidate[] _candidates = new InteractionCandidate[BufferCapacity];
        private readonly CoopInteractable[] _interactables = new CoopInteractable[BufferCapacity];

        private CoopZombieMatchController _match;
        private CoopPlayerController _player;
        private CoopOverclockUiOverlay _overclockOverlay;

        private CoopDownedTeammateInteractable _activeReviveSessionTarget;
        private float _reviveGraceTimer;
        private CoopBarricadeWindow _activeBarricadeRepairTarget;
        private int _activeNetworkReviveSlot;

        public CoopInteractable PrimaryTarget { get; private set; }
        public CoopInteractable ActiveStationTarget { get; private set; }
        public CoopBarricadeWindow ActiveBarricadeTarget { get; private set; }
        public CoopDownedTeammateInteractable ActiveReviveTarget { get; private set; }
        public InteractPriority CurrentPriority { get; private set; }
        public string PrimaryPrompt { get; private set; } = string.Empty;
        public string ParallelBarricadePrompt { get; private set; } = string.Empty;
        public string SecondaryPrompt { get; private set; } = string.Empty;
        public string TertiaryPrompt { get; private set; } = string.Empty;
        public float HoldRepairProgress01 { get; private set; }
        public float HoldReviveProgress01 { get; private set; }
        public bool TertiaryConsumedThisFrame { get; private set; }
        public bool SecondaryConsumedByStationThisFrame { get; private set; }

        public void Initialize(CoopZombieMatchController match, CoopPlayerController player, CoopOverclockUiOverlay overlay = null)
        {
            _match = match;
            _player = player;
            _overclockOverlay = overlay;
            ClearActiveStates();
        }

        public void SetOverclockOverlay(CoopOverclockUiOverlay overlay) => _overclockOverlay = overlay;

        public void ClearActiveStates()
        {
            ReleaseNetworkReviveHold();
            PrimaryTarget = null;
            ActiveStationTarget = null;
            ActiveBarricadeTarget = null;
            ActiveReviveTarget = null;
            _activeReviveSessionTarget = null;
            _activeBarricadeRepairTarget = null;
            CurrentPriority = InteractPriority.None;
            PrimaryPrompt = string.Empty;
            ParallelBarricadePrompt = string.Empty;
            SecondaryPrompt = string.Empty;
            TertiaryPrompt = string.Empty;
            HoldRepairProgress01 = 0f;
            HoldReviveProgress01 = 0f;
            _reviveGraceTimer = 0f;
            TertiaryConsumedThisFrame = false;
            SecondaryConsumedByStationThisFrame = false;
        }

        private void OnDisable()
        {
            ReleaseNetworkReviveHold();
        }

        public bool ValidateInteractionAuthority(Transform eyeTransform, CoopInteractable interactable)
        {
            if (eyeTransform == null || interactable == null)
                return false;

            if (!TryMeasureCandidate(eyeTransform, interactable, out InteractionCandidate candidate))
                return false;

            return InteractionPriorityArbitrator.ValidateGeometry(
                candidate.DistanceMeters,
                candidate.MaxRangeMeters,
                candidate.ViewConeDot,
                candidate.HasLineOfSight,
                candidate.Priority);
        }

        public void TickProbe(Transform eyeTransform, float dt, bool allowInputExecution)
        {
            TertiaryConsumedThisFrame = false;
            SecondaryConsumedByStationThisFrame = false;
            PrimaryPrompt = string.Empty;
            ParallelBarricadePrompt = string.Empty;
            SecondaryPrompt = string.Empty;
            TertiaryPrompt = string.Empty;
            PrimaryTarget = null;
            ActiveStationTarget = null;
            ActiveBarricadeTarget = null;
            ActiveReviveTarget = null;
            CurrentPriority = InteractPriority.None;

            if (eyeTransform == null || _match == null || _player == null)
                return;

            Vector3 eyePos = eyeTransform.position;
            Vector3 eyeFwd = eyeTransform.forward;

            int overlapCount = Physics.OverlapSphereNonAlloc(
                eyePos,
                BalanceCatalog.StationInteractRangeMeters,
                _overlapBuffer,
                SafeInteractMask,
                QueryTriggerInteraction.Collide);

            int candidateCount = 0;
            for (int i = 0; i < overlapCount && candidateCount < BufferCapacity; i++)
            {
                Collider col = _overlapBuffer[i];
                if (col == null)
                    continue;

                CoopInteractable interactable = col.GetComponentInParent<CoopInteractable>();
                if (interactable == null || !interactable.isActiveAndEnabled)
                    continue;
                if (interactable.transform.root == transform.root)
                    continue;

                int stationId = interactable.StationId;
                if (ContainsStationId(candidateCount, stationId))
                    continue;

                if (!TryMeasureCandidate(eyePos, eyeFwd, col, interactable, out InteractionCandidate candidate))
                    continue;

                if (interactable is CoopDownedTeammateInteractable downedTarget && !downedTarget.IsDowned)
                    continue;
                if (interactable.Priority == InteractPriority.PowerUpOrb && !interactable.CanExecute(_match, _player))
                    continue;

                _interactables[candidateCount] = interactable;
                _candidates[candidateCount] = candidate;
                candidateCount++;
            }

            ReadOnlySpan<InteractionCandidate> span = candidateCount > 0
                ? new ReadOnlySpan<InteractionCandidate>(_candidates, 0, candidateCount)
                : ReadOnlySpan<InteractionCandidate>.Empty;
            InteractionSelectionResult selection = InteractionPriorityArbitrator.SelectBest(span);

            if (!selection.HasSelection)
            {
                TickHoldAborts(dt, eyePos, eyeFwd, keepReviveGrace: true);
                return;
            }

            PrimaryTarget = FindInteractableById(candidateCount, selection.TopPriorityStationId);
            CurrentPriority = selection.TopPriorityTier;

            CoopInteractable eTarget = FindInteractableById(candidateCount, selection.ActiveEStationId);
            CoopInteractable fTarget = FindInteractableById(candidateCount, selection.ActiveFBarricadeStationId);

            ActiveReviveTarget = eTarget as CoopDownedTeammateInteractable;
            ActiveBarricadeTarget = fTarget as CoopBarricadeWindow;
            ActiveStationTarget = ActiveReviveTarget == null && !(eTarget is CoopBarricadeWindow) ? eTarget : null;

            if (ActiveReviveTarget != null)
            {
                PrimaryPrompt = ActiveReviveTarget.GetPrompt(_match, _player);
                HoldRepairProgress01 = 0f;
                _activeBarricadeRepairTarget = null;
                if (allowInputExecution)
                    StepReviveHold(ActiveReviveTarget, dt, eyePos, eyeFwd);
                return;
            }

            TickReviveGraceAborted(dt, eyePos, eyeFwd);

            if (selection.TopPriorityTier == InteractPriority.PowerUpOrb && PrimaryTarget != null)
            {
                PrimaryPrompt = PrimaryTarget.GetPrompt(_match, _player);
                if (allowInputExecution && PrimaryTarget.TryInteract(_match, _player))
                    _player.NotifyInteractionMiscCue(PrimaryTarget);
                HoldRepairProgress01 = 0f;
                _activeBarricadeRepairTarget = null;
                return;
            }

            if (ActiveStationTarget != null)
            {
                PrimaryPrompt = ActiveStationTarget.GetPrompt(_match, _player);
                SecondaryPrompt = ActiveStationTarget.GetSecondaryPrompt(_match, _player);
                TertiaryPrompt = ActiveStationTarget.GetTertiaryPrompt(_match, _player);
            }

            if (ActiveBarricadeTarget != null)
            {
                string barPrompt = ActiveBarricadeTarget.GetPrompt(_match, _player);
                if (ActiveStationTarget == null)
                    PrimaryPrompt = barPrompt;
                else
                    ParallelBarricadePrompt = barPrompt;
            }

            if (!allowInputExecution)
                return;

            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            // [E] executes primary Station interaction (or Barricade E-fallback only when no station is in focus)
            if (kb.eKey.wasPressedThisFrame)
            {
                if (ActiveStationTarget != null)
                {
                    bool canExecuteLocally = ActiveStationTarget.CanExecute(_match, _player);
                    if (TryExecuteValidated(eyeTransform, ActiveStationTarget))
                    {
                        _player.NotifyInteractionMiscCue(ActiveStationTarget);
                    }
                    else if (!canExecuteLocally || !_match.IsRemoteCoopClient)
                    {
                        _match.NotifyInteractionDenied();
                    }
                }
                else if (selection.AllowEFallbackOnBarricade && ActiveBarricadeTarget != null)
                {
                    TryRepairBarricadeStep(ActiveBarricadeTarget, dt: BalanceCatalog.BarricadeRepairHoldSeconds);
                }
            }

            // [F] Hold repairs Barricade (0.95s/plank, 0.57s w/ QuickHands) without conflicting with [E] stations
            if (ActiveBarricadeTarget != null && ActiveBarricadeTarget.CanRepairNow(_match))
            {
                bool fHeld = kb.fKey.isPressed;
                if (fHeld)
                    TryRepairBarricadeStep(ActiveBarricadeTarget, dt);
                else
                    ResetBarricadeRepairProgress();
            }
            else
            {
                ResetBarricadeRepairProgress();
            }

            // [T] Tertiary interaction (e.g., Noise Decoy craft at powered Overclock Bench)
            if (ActiveStationTarget != null && kb.tKey.wasPressedThisFrame && !string.IsNullOrEmpty(TertiaryPrompt))
            {
                TertiaryConsumedThisFrame = true;
                if (!ActiveStationTarget.TryTertiaryInteract(_match, _player))
                    _match.NotifyInteractionDenied();
            }

            // [H] Secondary interaction on Station ONLY when player is NOT actively bleeding (Bandage priority on [H])
            bool isBleeding = _player.IsBleeding;
            if (ActiveStationTarget != null && !isBleeding && kb.hKey.wasPressedThisFrame && !string.IsNullOrEmpty(SecondaryPrompt))
            {
                SecondaryConsumedByStationThisFrame = true;
                if (!ActiveStationTarget.TrySecondaryInteract(_match, _player))
                    _match.NotifyInteractionDenied();
            }
        }

        public bool TryRepairBarricadeStep(CoopBarricadeWindow window, float dt)
        {
            if (window == null || _match == null || _player == null)
                return false;

            if (!window.CanRepairNow(_match))
            {
                ResetBarricadeRepairProgress();
                return false;
            }

            if (!ReferenceEquals(_activeBarricadeRepairTarget, window))
            {
                _activeBarricadeRepairTarget = window;
                HoldRepairProgress01 = 0f;
            }

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            float repairSeconds = CoopWeaponLoadout.GetEffectiveBarricadeRepairSeconds(ledger);
            HoldRepairProgress01 = Mathf.Clamp01(HoldRepairProgress01 + (dt / Mathf.Max(0.05f, repairSeconds)));
            if (HoldRepairProgress01 >= 1.0f)
            {
                HoldRepairProgress01 = 0f;
                if (window.TryInteract(_match, _player))
                {
                    _player.NotifyInteractionMiscCue(window);
                    return true;
                }
                return false;
            }

            return false;
        }

        private void ResetBarricadeRepairProgress()
        {
            _activeBarricadeRepairTarget = null;
            HoldRepairProgress01 = 0f;
        }

        private void StepReviveHold(CoopDownedTeammateInteractable target, float dt, Vector3 eyePos, Vector3 eyeFwd)
        {
            Keyboard kb = Keyboard.current;
            bool eHeld = kb != null && kb.eKey.isPressed;
            if (!eHeld)
            {
                ReleaseNetworkReviveHold();
                _activeReviveSessionTarget = null;
                HoldReviveProgress01 = 0f;
                _reviveGraceTimer = 0f;
                return;
            }

            if (!ReferenceEquals(_activeReviveSessionTarget, target))
            {
                ReleaseNetworkReviveHold();
                _activeReviveSessionTarget = target;
                HoldReviveProgress01 = 0f;
            }

            _reviveGraceTimer = 0f;
            CoopReviveNetworkController reviveNet = _match != null ? _match.ReviveNetworkController : null;
            if (reviveNet != null && reviveNet.IsNetworkedAuthorityActive)
            {
                _activeNetworkReviveSlot = target.TargetPlayerSlot;
                reviveNet.SubmitLocalReviveHold(_activeNetworkReviveSlot, true);
                if (reviveNet.TryGetSlotState(_activeNetworkReviveSlot, out CoopPlayerVitalReplicatedSlot slotState))
                {
                    HoldReviveProgress01 = slotState.ReviveProgress01;
                    if (!slotState.IsDowned)
                    {
                        HoldReviveProgress01 = 0f;
                        _activeReviveSessionTarget = null;
                        ReleaseNetworkReviveHold();
                    }
                }
                return;
            }

            PlayerMatchLedger ledger = _match.GetLocalLedger();
            float reviveDuration = CoopWeaponLoadout.GetEffectiveReviveSeconds(ledger);
            HoldReviveProgress01 = Mathf.Clamp01(HoldReviveProgress01 + (dt / Mathf.Max(0.1f, reviveDuration)));
            if (HoldReviveProgress01 >= 1.0f)
            {
                HoldReviveProgress01 = 0f;
                _activeReviveSessionTarget = null;
                if (target.TryInteract(_match, _player))
                    _player.NotifyInteractionMiscCue(target);
            }
        }

        private void TickHoldAborts(float dt, Vector3 eyePos, Vector3 eyeFwd, bool keepReviveGrace)
        {
            ResetBarricadeRepairProgress();
            if (!keepReviveGrace)
            {
                ReleaseNetworkReviveHold();
                _activeReviveSessionTarget = null;
                HoldReviveProgress01 = 0f;
                _reviveGraceTimer = 0f;
                return;
            }
            TickReviveGraceAborted(dt, eyePos, eyeFwd);
        }

        private void TickReviveGraceAborted(float dt, Vector3 eyePos, Vector3 eyeFwd)
        {
            if (_activeReviveSessionTarget == null)
            {
                ReleaseNetworkReviveHold();
                HoldReviveProgress01 = 0f;
                _reviveGraceTimer = 0f;
                return;
            }

            Keyboard kb = Keyboard.current;
            bool eHeld = kb != null && kb.eKey.isPressed;
            if (!eHeld || !_activeReviveSessionTarget.IsDowned)
            {
                ReleaseNetworkReviveHold();
                _activeReviveSessionTarget = null;
                HoldReviveProgress01 = 0f;
                _reviveGraceTimer = 0f;
                return;
            }

            Vector3 targetPos = _activeReviveSessionTarget.InteractionAnchor.position;
            float dist = Vector3.Distance(eyePos, targetPos);
            bool hasLos = HasLineOfSightTo(eyePos, targetPos, _activeReviveSessionTarget.transform);
            if (dist <= ReviveGraceMaxRangeMeters && hasLos)
            {
                _reviveGraceTimer += dt;
                if (_reviveGraceTimer <= ReviveBreakGraceSeconds)
                    return; // 0.25s range-break grace: pause progress cleanly before cancelling
            }

            ReleaseNetworkReviveHold();
            _activeReviveSessionTarget = null;
            HoldReviveProgress01 = 0f;
            _reviveGraceTimer = 0f;
        }

        private void ReleaseNetworkReviveHold()
        {
            if (_activeNetworkReviveSlot != 0)
            {
                _match?.ReviveNetworkController?.SubmitLocalReviveHold(_activeNetworkReviveSlot, false);
                _activeNetworkReviveSlot = 0;
            }
        }

        private bool TryExecuteValidated(Transform eyeTransform, CoopInteractable target)
        {
            if (!ValidateInteractionAuthority(eyeTransform, target))
                return false;
            return target.TryInteract(_match, _player);
        }

        private bool TryMeasureCandidate(Transform eyeTransform, CoopInteractable interactable, out InteractionCandidate candidate)
        {
            Collider col = interactable.GetComponentInChildren<Collider>();
            return TryMeasureCandidate(eyeTransform.position, eyeTransform.forward, col, interactable, out candidate);
        }

        private bool TryMeasureCandidate(
            Vector3 eyePos,
            Vector3 eyeFwd,
            Collider col,
            CoopInteractable interactable,
            out InteractionCandidate candidate)
        {
            Vector3 anchorPos = interactable.InteractionAnchor != null
                ? interactable.InteractionAnchor.position
                : interactable.transform.position;
            Vector3 closest = col != null ? col.ClosestPoint(eyePos) : anchorPos;

            Vector3 toPoint = closest - eyePos;
            float dist = toPoint.magnitude;
            Vector3 dir = dist > 0.0001f ? (toPoint / dist) : eyeFwd;
            float dot = Vector3.Dot(eyeFwd.normalized, dir);
            bool hasLos = HasLineOfSightTo(eyePos, closest, interactable.transform);
            bool eligible = interactable.CanExecute(_match, _player);

            candidate = new InteractionCandidate(
                interactable.StationId,
                interactable.Priority,
                dist,
                dot,
                hasLos,
                eligible,
                interactable.MaxRangeMeters);
            return true;
        }

        private bool HasLineOfSightTo(Vector3 eyePos, Vector3 targetPos, Transform targetTransform)
        {
            Vector3 delta = targetPos - eyePos;
            float dist = delta.magnitude;
            if (dist <= 0.10f)
                return true;

            Vector3 dir = delta / dist;
            int hitCount = Physics.RaycastNonAlloc(eyePos, dir, _losHits, dist, SafeInteractMask, QueryTriggerInteraction.Ignore);
            Transform targetRoot = targetTransform.root;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _losHits[i];
                Collider c = hit.collider;
                if (c == null)
                    continue;
                if (c.transform.root == transform.root)
                    continue;
                if (c.transform == targetTransform || c.transform.IsChildOf(targetTransform) || targetTransform.IsChildOf(c.transform))
                    continue;
                if (c.transform.root == targetRoot && c.GetComponentInParent<CoopInteractable>() == targetTransform.GetComponentInParent<CoopInteractable>())
                    continue;
                if (c.GetComponentInParent<CoopZombieHitbox>() != null || c.GetComponentInParent<CoopZombieAgent>() != null)
                    continue;
                if (hit.distance < dist - 0.12f)
                    return false;
            }
            return true;
        }

        private bool ContainsStationId(int count, int stationId)
        {
            for (int i = 0; i < count; i++)
            {
                if (_candidates[i].StationId == stationId)
                    return true;
            }
            return false;
        }

        private CoopInteractable FindInteractableById(int count, int stationId)
        {
            if (stationId == 0)
                return null;
            for (int i = 0; i < count; i++)
            {
                if (_candidates[i].StationId == stationId)
                    return _interactables[i];
            }
            return null;
        }
    }
}
