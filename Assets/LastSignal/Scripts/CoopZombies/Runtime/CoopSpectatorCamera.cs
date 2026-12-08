using System;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime.Diagnostics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace LastSignal.CoopZombies.Runtime
{
    public readonly struct CoopSpectatorTargetInfo
    {
        public readonly int Slot;
        public readonly Vector3 FocusPosition;
        public readonly float YawDeg;
        public readonly float CurrentHp;
        public readonly float MaxHp;
        public readonly bool IsDowned;
        public readonly bool IsValid;

        public CoopSpectatorTargetInfo(
            int slot,
            Vector3 focusPosition,
            float yawDeg,
            float currentHp,
            float maxHp,
            bool isDowned,
            bool isValid = true)
        {
            Slot = slot;
            FocusPosition = focusPosition;
            YawDeg = yawDeg;
            CurrentHp = currentHp;
            MaxHp = maxHp;
            IsDowned = isDowned;
            IsValid = isValid;
        }
    }

    /// <summary>
    /// S028 WP-05 Zero-GC Spectator Camera Controller (Teammate-Follow &amp; Free-Orbit).
    /// Cycles living/downed teammates with LMB/RMB or A/D/Arrow keys, toggles Orbit/Follow with Space,
    /// performs NonAlloc wall collision clamping, and restores the local player camera cleanly on Intermission respawn.
    /// </summary>
    public sealed class CoopSpectatorCamera : MonoBehaviour
    {
        private const int SafeCollisionMask = ~(1 << 2) & ~(1 << CoopWeaponViewModelRig.ViewModelLayer);
        private const float FollowDistanceMeters = 3.6f;
        private const float FollowHeightOffsetMeters = 0.55f;
        private const float FreeOrbitDistanceMeters = 9.0f;
        private const float FreeOrbitMoveSpeedMps = 8.5f;
        private const float CollisionRadiusMeters = 0.22f;
        private const float OrbitMouseSensitivity = 0.18f;

        private readonly CoopSpectatorTargetSelector _selector = new CoopSpectatorTargetSelector();
        private readonly CoopPlayerVitalReplicatedSlot[] _slotScratch = new CoopPlayerVitalReplicatedSlot[CoopSnapshotCodec.MaxPlayers];
        private readonly RaycastHit[] _collisionHits = new RaycastHit[4];

        private Camera _camera;
        private Transform _savedCameraParent;
        private Vector3 _savedCameraLocalPos;
        private Quaternion _savedCameraLocalRot;
        private bool _hasSavedCameraTransform;

        private CoopReviveNetworkController _reviveController;
        private CoopRemotePlayerManager _remotePlayerManager;
        private Func<int, CoopSpectatorTargetInfo> _customTargetInfoProvider;
        private Vector3 _fallbackArenaAnchor;
        private Vector3 _freeOrbitAnchor;
        private float _orbitYawDeg = 25f;
        private float _orbitPitchDeg = 24f;
        private int _localSlot = 1;
        private int _cachedSlotCount;

        public bool IsActive { get; private set; }
        public SpectatorCameraMode Mode => _selector.Mode;
        public int CurrentTargetSlot => _selector.CurrentTargetSlot;
        public float CurrentTargetHp { get; private set; }
        public float CurrentTargetMaxHp { get; private set; }
        public bool CurrentTargetIsDowned { get; private set; }
        public int AvailableTargetCount { get; private set; }

        public void Activate(
            Camera targetCamera,
            int localSlot,
            CoopReviveNetworkController reviveController,
            CoopRemotePlayerManager remotePlayerManager,
            Vector3 fallbackArenaAnchor,
            Func<int, CoopSpectatorTargetInfo> customTargetInfoProvider = null)
        {
            if (targetCamera == null)
                return;

            if (!IsActive || !ReferenceEquals(_camera, targetCamera))
            {
                _camera = targetCamera;
                _savedCameraParent = _camera.transform.parent;
                _savedCameraLocalPos = _camera.transform.localPosition;
                _savedCameraLocalRot = _camera.transform.localRotation;
                _hasSavedCameraTransform = true;
            }

            _localSlot = Mathf.Clamp(localSlot, 1, CoopSnapshotCodec.MaxPlayers);
            _reviveController = reviveController;
            _remotePlayerManager = remotePlayerManager;
            _fallbackArenaAnchor = fallbackArenaAnchor;
            _freeOrbitAnchor = fallbackArenaAnchor + Vector3.up * 2.2f;
            _customTargetInfoProvider = customTargetInfoProvider;
            _orbitPitchDeg = 22f;

            _camera.transform.SetParent(null, worldPositionStays: true);
            IsActive = true;

            RefreshSlotScratch();
            _selector.SelectInitialTarget(_localSlot, new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount));
            AvailableTargetCount = _selector.CountValidTargets(_localSlot, new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount));
            StepCamera(0f, allowInput: false);
        }

        public void Deactivate()
        {
            if (!IsActive)
                return;

            IsActive = false;
            _selector.Reset();
            CurrentTargetHp = 0f;
            CurrentTargetMaxHp = 0f;
            CurrentTargetIsDowned = false;
            AvailableTargetCount = 0;

            if (_camera != null && _hasSavedCameraTransform)
            {
                _camera.transform.SetParent(_savedCameraParent, worldPositionStays: false);
                _camera.transform.localPosition = _savedCameraLocalPos;
                _camera.transform.localRotation = _savedCameraLocalRot;
            }

            _hasSavedCameraTransform = false;
            _camera = null;
            _customTargetInfoProvider = null;
        }

        public int CycleNextTarget()
        {
            RefreshSlotScratch();
            int next = _selector.CycleTarget(_localSlot, +1, new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount));
            AvailableTargetCount = _selector.CountValidTargets(_localSlot, new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount));
            return next;
        }

        public int CyclePreviousTarget()
        {
            RefreshSlotScratch();
            int prev = _selector.CycleTarget(_localSlot, -1, new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount));
            AvailableTargetCount = _selector.CountValidTargets(_localSlot, new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount));
            return prev;
        }

        public SpectatorCameraMode ToggleOrbitMode()
        {
            RefreshSlotScratch();
            SpectatorCameraMode mode = _selector.ToggleMode(_localSlot, new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount));
            if (mode == SpectatorCameraMode.FreeOrbit && TryResolveTargetInfo(_selector.CurrentTargetSlot, out CoopSpectatorTargetInfo info) && info.IsValid)
                _freeOrbitAnchor = info.FocusPosition + Vector3.up * 1.2f;
            return mode;
        }

        public void StepCamera(float dt, bool allowInput = true)
        {
            if (!IsActive || _camera == null)
                return;

            using (CoopProfilerMarkers.SpectatorCameraUpdate.Auto())
            {
                RefreshSlotScratch();
                ReadOnlySpan<CoopPlayerVitalReplicatedSlot> span = _cachedSlotCount > 0
                    ? new ReadOnlySpan<CoopPlayerVitalReplicatedSlot>(_slotScratch, 0, _cachedSlotCount)
                    : ReadOnlySpan<CoopPlayerVitalReplicatedSlot>.Empty;
                AvailableTargetCount = _selector.CountValidTargets(_localSlot, span);

                if (_selector.Mode == SpectatorCameraMode.TeammateFollow)
                    _selector.ValidateCurrentTarget(_localSlot, span);

                if (allowInput)
                    ProcessInput(dt);

                if (_selector.Mode == SpectatorCameraMode.TeammateFollow &&
                    TryResolveTargetInfo(_selector.CurrentTargetSlot, out CoopSpectatorTargetInfo targetInfo) &&
                    targetInfo.IsValid)
                {
                    CurrentTargetHp = targetInfo.CurrentHp;
                    CurrentTargetMaxHp = targetInfo.MaxHp;
                    CurrentTargetIsDowned = targetInfo.IsDowned;

                    Vector3 focus = targetInfo.FocusPosition + Vector3.up * FollowHeightOffsetMeters;
                    Quaternion orbitRot = Quaternion.Euler(_orbitPitchDeg, _orbitYawDeg, 0f);
                    Vector3 desiredOffset = orbitRot * (Vector3.back * FollowDistanceMeters);
                    Vector3 finalPos = ClampCameraCollision(focus, desiredOffset, FollowDistanceMeters);

                    _camera.transform.position = finalPos;
                    _camera.transform.LookAt(focus);
                }
                else
                {
                    CurrentTargetHp = 0f;
                    CurrentTargetMaxHp = 0f;
                    CurrentTargetIsDowned = false;

                    Quaternion orbitRot = Quaternion.Euler(_orbitPitchDeg, _orbitYawDeg, 0f);
                    Vector3 desiredOffset = orbitRot * (Vector3.back * FreeOrbitDistanceMeters);
                    Vector3 finalPos = ClampCameraCollision(_freeOrbitAnchor, desiredOffset, FreeOrbitDistanceMeters);

                    _camera.transform.position = finalPos;
                    _camera.transform.LookAt(_freeOrbitAnchor);
                }
            }
        }

        private void LateUpdate()
        {
            if (!IsActive)
                return;
            StepCamera(Time.deltaTime, allowInput: true);
        }

        private void OnDisable()
        {
            Deactivate();
        }

        private void OnDestroy()
        {
            Deactivate();
        }

        private void ProcessInput(float dt)
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            if ((mouse != null && mouse.leftButton.wasPressedThisFrame) ||
                (kb != null && kb.rightArrowKey.wasPressedThisFrame))
            {
                CycleNextTarget();
            }
            else if ((mouse != null && mouse.rightButton.wasPressedThisFrame) ||
                     (kb != null && kb.leftArrowKey.wasPressedThisFrame))
            {
                CyclePreviousTarget();
            }

            if (kb != null && kb.spaceKey.wasPressedThisFrame)
                ToggleOrbitMode();

            if (mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                _orbitYawDeg = Mathf.Repeat(_orbitYawDeg + delta.x * OrbitMouseSensitivity, 360f);
                _orbitPitchDeg = Mathf.Clamp(_orbitPitchDeg - delta.y * OrbitMouseSensitivity, -15f, 68f);
            }

            if (_selector.Mode == SpectatorCameraMode.FreeOrbit && kb != null && dt > 0f)
            {
                float fwd = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                float strafe = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                if (Mathf.Abs(fwd) > 0.01f || Mathf.Abs(strafe) > 0.01f)
                {
                    Vector3 flatForward = Quaternion.Euler(0f, _orbitYawDeg, 0f) * Vector3.forward;
                    Vector3 flatRight = Quaternion.Euler(0f, _orbitYawDeg, 0f) * Vector3.right;
                    Vector3 moveDir = (flatForward * fwd + flatRight * strafe).normalized;
                    _freeOrbitAnchor += moveDir * (FreeOrbitMoveSpeedMps * dt);
                }
            }
            else if (kb != null)
            {
                if (kb.dKey.wasPressedThisFrame)
                    CycleNextTarget();
                else if (kb.aKey.wasPressedThisFrame)
                    CyclePreviousTarget();
            }
        }

        private void RefreshSlotScratch()
        {
            if (_reviveController != null)
            {
                _cachedSlotCount = _reviveController.GetAllSlotStates(_slotScratch);
                return;
            }

            _cachedSlotCount = 0;
        }

        private bool TryResolveTargetInfo(int slot, out CoopSpectatorTargetInfo info)
        {
            if (slot < 1 || slot > CoopSnapshotCodec.MaxPlayers)
            {
                info = default;
                return false;
            }

            if (_customTargetInfoProvider != null)
            {
                info = _customTargetInfoProvider(slot);
                if (info.IsValid)
                    return true;
            }

            bool hasSnap = TryFindSlotSnapshot(slot, out CoopPlayerVitalReplicatedSlot snap);
            float hp = hasSnap ? snap.HealthByte : 100f;
            float maxHp = hasSnap ? Math.Max(1f, snap.MaxHealthByte) : 100f;
            bool downed = hasSnap && snap.IsDowned;

            if (_remotePlayerManager != null &&
                _remotePlayerManager.TryGetPresenter(slot, out CoopRemotePlayerPresenter presenter) &&
                presenter != null)
            {
                info = new CoopSpectatorTargetInfo(
                    slot,
                    presenter.SpectatorFocusPosition,
                    presenter.CurrentAppliedYawDeg,
                    hp,
                    maxHp,
                    downed,
                    isValid: true);
                return true;
            }

            info = default;
            return false;
        }

        private bool TryFindSlotSnapshot(int slot, out CoopPlayerVitalReplicatedSlot snap)
        {
            for (int i = 0; i < _cachedSlotCount; i++)
            {
                if (_slotScratch[i].PlayerSlot == slot)
                {
                    snap = _slotScratch[i];
                    return true;
                }
            }
            snap = default;
            return false;
        }

        private Vector3 ClampCameraCollision(Vector3 focus, Vector3 offset, float desiredDistance)
        {
            if (desiredDistance <= 0.05f || offset.sqrMagnitude < 0.0001f)
                return focus;

            Vector3 dir = offset.normalized;
            int hitCount = Physics.SphereCastNonAlloc(
                focus,
                CollisionRadiusMeters,
                dir,
                _collisionHits,
                desiredDistance,
                SafeCollisionMask,
                QueryTriggerInteraction.Ignore);

            float minDist = desiredDistance;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = _collisionHits[i];
                if (hit.collider == null || hit.collider.isTrigger)
                    continue;
                if (hit.collider.GetComponentInParent<CoopZombieAgent>() != null ||
                    hit.collider.GetComponentInParent<CoopZombieHitbox>() != null ||
                    hit.collider.GetComponentInParent<CoopRemotePlayerPresenter>() != null)
                {
                    continue;
                }
                if (hit.distance < minDist)
                    minDist = Mathf.Max(0.45f, hit.distance - 0.1f);
            }

            return focus + dir * minDist;
        }
    }
}
