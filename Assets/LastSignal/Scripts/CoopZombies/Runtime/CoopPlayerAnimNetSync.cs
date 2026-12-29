using System;
using LastSignal.CoopZombies.Domain;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.Runtime
{
#if LS_HAS_NGO
    /// <summary>
    /// NGO 2.x INetworkSerializable wrapper around PlayerAnimNetState (9 bytes on the wire).
    /// </summary>
    public struct PlayerAnimNetPayload : INetworkSerializable, IEquatable<PlayerAnimNetPayload>
    {
        public sbyte MoveXQuantized;
        public sbyte MoveYQuantized;
        public short AimPitchCentideg;
        public byte WeaponSlot;
        public byte ActionCounter;
        public byte LastActionType;
        public ushort Flags;

        public PlayerAnimNetPayload(in PlayerAnimNetState state)
        {
            MoveXQuantized = state.MoveXQuantized;
            MoveYQuantized = state.MoveYQuantized;
            AimPitchCentideg = state.AimPitchCentideg;
            WeaponSlot = state.WeaponSlot;
            ActionCounter = state.ActionCounter;
            LastActionType = state.LastActionType;
            Flags = state.Flags;
        }

        public PlayerAnimNetState ToDomain()
        {
            return new PlayerAnimNetState
            {
                MoveXQuantized = MoveXQuantized,
                MoveYQuantized = MoveYQuantized,
                AimPitchCentideg = AimPitchCentideg,
                WeaponSlot = WeaponSlot,
                ActionCounter = ActionCounter,
                LastActionType = LastActionType,
                Flags = Flags
            };
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref MoveXQuantized);
            serializer.SerializeValue(ref MoveYQuantized);
            serializer.SerializeValue(ref AimPitchCentideg);
            serializer.SerializeValue(ref WeaponSlot);
            serializer.SerializeValue(ref ActionCounter);
            serializer.SerializeValue(ref LastActionType);
            serializer.SerializeValue(ref Flags);
        }

        public bool Equals(PlayerAnimNetPayload other)
        {
            return MoveXQuantized == other.MoveXQuantized
                && MoveYQuantized == other.MoveYQuantized
                && AimPitchCentideg == other.AimPitchCentideg
                && WeaponSlot == other.WeaponSlot
                && ActionCounter == other.ActionCounter
                && LastActionType == other.LastActionType
                && Flags == other.Flags;
        }

        public override bool Equals(object obj) => obj is PlayerAnimNetPayload other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = MoveXQuantized.GetHashCode();
                hash = (hash * 397) ^ MoveYQuantized.GetHashCode();
                hash = (hash * 397) ^ AimPitchCentideg.GetHashCode();
                hash = (hash * 397) ^ WeaponSlot.GetHashCode();
                hash = (hash * 397) ^ ActionCounter.GetHashCode();
                hash = (hash * 397) ^ LastActionType.GetHashCode();
                hash = (hash * 397) ^ Flags.GetHashCode();
                return hash;
            }
        }
    }
#endif

    /// <summary>
    /// 4P Co-op Quantized Character Animation Sync:
    /// - Replicates 9-byte PlayerAnimNetState at &lt;= 30 Hz via NGO 2.x NetworkVariable (NO NetworkAnimator)
    /// - Provides full Solo (LocalLoopback) parity driving CoopThirdPersonRigController directly
    /// - Smooth 100 ms remote interpolation ring buffer resilient to 120-150 ms RTT &amp; 2% packet loss
    /// - Monotonic ActionCounter (255 -> 0 wraparound safe) dispatching Fire/Reload/Melee &amp; 3P muzzle VFX
    /// - Strictly 0 B/frame steady-state GC allocations.
    /// </summary>
#if LS_HAS_NGO
    public sealed class CoopPlayerAnimNetSync : NetworkBehaviour
#else
    public sealed class CoopPlayerAnimNetSync : MonoBehaviour
#endif
    {
        public const float MaxSendRateHz = 30f;
        public const float MinSendIntervalSeconds = 1f / MaxSendRateHz;
        public const double RemoteInterpolationDelaySeconds = 0.100;
        private const int RemoteBufferCapacity = 16;

        private struct TimedAnimSample
        {
            public double Timestamp;
            public PlayerAnimNetState State;
        }

        [Header("Character & VFX Bindings")]
        [SerializeField] private CoopThirdPersonRigController _rigController;
        [SerializeField] private CoopThirdPersonBodyController _bodyController;
        [SerializeField] private CoopThirdPersonVfxBridge _vfxBridge;
        [SerializeField] private CoopCharacterVisibilityController _visibilityController;

#if LS_HAS_NGO
        private readonly NetworkVariable<PlayerAnimNetPayload> _netAnimState =
            new NetworkVariable<PlayerAnimNetPayload>(
                default,
                NetworkVariableReadPermission.Everyone,
                NetworkVariableWritePermission.Owner);
#endif

        private readonly TimedAnimSample[] _remoteSamples = new TimedAnimSample[RemoteBufferCapacity];
        private int _remoteSampleCount;

        private PlayerAnimNetState _lastPublishedState;
        private float _sendAccumulatorSeconds;
        private byte _localActionCounter;
        private byte _localLastActionType;
        private bool _hasPendingActionFlush;

        private byte _lastProcessedActionCounter;
        private bool _hasActionBaseline;
        private bool _isNetSubscribed;
        private bool _forceSimulatedRemote;
        private int _lastRemoteUpdateFrame = -1;

        public bool IsNetSubscribed => _isNetSubscribed;
        public int BufferedSampleCount => _remoteSampleCount;
        public long TotalNetworkWrites { get; private set; }
        public long EstimatedWireBytesSent { get; private set; }
        public int ProcessedFireCount { get; private set; }
        public int ProcessedReloadCount { get; private set; }
        public int ProcessedMeleeCount { get; private set; }
        public float CurrentInterpolatedMoveX { get; private set; }
        public float CurrentInterpolatedMoveY { get; private set; }
        public float CurrentInterpolatedAimPitch { get; private set; }
        public PlayerAnimNetState LatestRemoteState { get; private set; }

        public bool IsLocalAuthority
        {
            get
            {
                if (_forceSimulatedRemote)
                    return false;
#if LS_HAS_NGO
                return !IsSpawned || IsOwner;
#else
                return true;
#endif
            }
        }

        private void Awake()
        {
            if (_rigController == null)
                _rigController = GetComponentInChildren<CoopThirdPersonRigController>(true);
            if (_bodyController == null)
                _bodyController = GetComponentInChildren<CoopThirdPersonBodyController>(true);
            if (_vfxBridge == null)
                _vfxBridge = GetComponentInChildren<CoopThirdPersonVfxBridge>(true);
            if (_visibilityController == null)
                _visibilityController = GetComponent<CoopCharacterVisibilityController>();
        }

        private void Update()
        {
            if (!IsLocalAuthority && _lastRemoteUpdateFrame != Time.frameCount)
            {
                StepRemoteInterpolation(Time.realtimeSinceStartupAsDouble, Time.deltaTime);
                _vfxBridge?.TickVfx(Time.deltaTime);
            }
        }

        private void OnDisable()
        {
            TeardownSyncState();
        }

#if LS_HAS_NGO
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (!_isNetSubscribed)
            {
                _netAnimState.OnValueChanged += HandleNetAnimStateChanged;
                _isNetSubscribed = true;
            }

            _visibilityController?.ConfigureForLocalOwner(IsOwner);

            if (!IsOwner)
                EnqueueRemoteState(_netAnimState.Value.ToDomain(), Time.realtimeSinceStartupAsDouble);
        }

        public override void OnNetworkDespawn()
        {
            TeardownSyncState();
            base.OnNetworkDespawn();
        }

        private void HandleNetAnimStateChanged(PlayerAnimNetPayload previousValue, PlayerAnimNetPayload newValue)
        {
            if (IsOwner)
                return;

            EnqueueRemoteState(newValue.ToDomain(), Time.realtimeSinceStartupAsDouble);
        }
#endif

        /// <summary>
        /// Wires runtime dependencies outside tick loops.
        /// </summary>
        public void ConfigureDependencies(
            CoopThirdPersonRigController rigController,
            CoopThirdPersonVfxBridge vfxBridge,
            CoopCharacterVisibilityController visibilityController = null)
        {
            _rigController = rigController;
            _vfxBridge = vfxBridge;
            if (visibilityController != null)
                _visibilityController = visibilityController;
        }

        /// <summary>
        /// Enables simulated remote peer mode for deterministic PlayMode testing without live sockets.
        /// </summary>
        public void SetSimulatedRemoteMode(bool forceRemote)
        {
            _forceSimulatedRemote = forceRemote;
        }

        /// <summary>
        /// Records a discrete action trigger (1=Fire, 2=Reload, 3=Melee) with wraparound-safe ActionCounter.
        /// </summary>
        public void RecordLocalAction(byte actionType)
        {
            if (actionType == PlayerAnimNetState.ActionNone)
                return;

            _localActionCounter = PlayerAnimNetState.AdvanceActionCounter(_localActionCounter);
            _localLastActionType = actionType;
            _hasPendingActionFlush = true;

            if (IsLocalAuthority && !IsNgoSpawned())
                DispatchActionToRig(actionType, _lastPublishedState.WeaponSlot, isRemote: false);
        }

        /// <summary>
        /// Quantizes local animation state and either drives local 3P shadow rig (Solo)
        /// or dirty-throttles replication (&lt;= 30 Hz) to NetworkVariable (NGO).
        /// </summary>
        public void PublishLocalState(
            float moveX,
            float moveY,
            float aimPitchDegrees,
            byte weaponSlot,
            PlayerAnimFlags flags,
            float dt)
        {
            var next = new PlayerAnimNetState
            {
                MoveXQuantized = PlayerAnimNetState.QuantizeAxis(moveX),
                MoveYQuantized = PlayerAnimNetState.QuantizeAxis(moveY),
                AimPitchCentideg = PlayerAnimNetState.QuantizePitch(aimPitchDegrees),
                WeaponSlot = weaponSlot,
                ActionCounter = _localActionCounter,
                LastActionType = _localLastActionType,
                Flags = (ushort)flags
            };

            if (!IsNgoSpawned())
            {
                _lastPublishedState = next;
                _hasPendingActionFlush = false;
                ApplyStateImmediate(in next, dt, isRemote: false);
                return;
            }

#if LS_HAS_NGO
            if (!IsOwner)
                return;

            _sendAccumulatorSeconds += Mathf.Max(0f, dt);
            bool dirty = next != _lastPublishedState;
            if (_hasPendingActionFlush || (dirty && _sendAccumulatorSeconds >= MinSendIntervalSeconds))
            {
                _sendAccumulatorSeconds = 0f;
                _hasPendingActionFlush = false;
                _lastPublishedState = next;
                _netAnimState.Value = new PlayerAnimNetPayload(in next);
                TotalNetworkWrites++;
                EstimatedWireBytesSent += PlayerAnimNetState.WireSizeBytes;
            }
#endif
        }

        /// <summary>
        /// Pushes a received/simulated quantized remote snapshot into the 100 ms interpolation buffer (0 B GC).
        /// </summary>
        public void PushSimulatedRemoteState(in PlayerAnimNetState state, double timestampSeconds)
        {
            EnqueueRemoteState(in state, timestampSeconds);
        }

        /// <summary>
        /// Samples the 100 ms interpolation buffer and drives 3P locomotion, aim pitch IK, and slot visuals (0 B/frame).
        /// </summary>
        public void StepRemoteInterpolation(double renderTimeSeconds, float dt)
        {
            _lastRemoteUpdateFrame = Time.frameCount;
            if (_remoteSampleCount == 0)
                return;

            double targetTime = renderTimeSeconds - RemoteInterpolationDelaySeconds;

            float targetMoveX;
            float targetMoveY;
            float targetPitch;
            PlayerAnimNetState activeState;

            if (_remoteSampleCount == 1 || targetTime <= _remoteSamples[0].Timestamp)
            {
                activeState = _remoteSamples[0].State;
                targetMoveX = PlayerAnimNetState.DequantizeAxis(activeState.MoveXQuantized);
                targetMoveY = PlayerAnimNetState.DequantizeAxis(activeState.MoveYQuantized);
                targetPitch = PlayerAnimNetState.DequantizePitch(activeState.AimPitchCentideg);
            }
            else if (targetTime >= _remoteSamples[_remoteSampleCount - 1].Timestamp)
            {
                activeState = _remoteSamples[_remoteSampleCount - 1].State;
                targetMoveX = PlayerAnimNetState.DequantizeAxis(activeState.MoveXQuantized);
                targetMoveY = PlayerAnimNetState.DequantizeAxis(activeState.MoveYQuantized);
                targetPitch = PlayerAnimNetState.DequantizePitch(activeState.AimPitchCentideg);
            }
            else
            {
                int idxA = 0;
                int idxB = 1;
                for (int i = 0; i < _remoteSampleCount - 1; i++)
                {
                    if (_remoteSamples[i].Timestamp <= targetTime && _remoteSamples[i + 1].Timestamp >= targetTime)
                    {
                        idxA = i;
                        idxB = i + 1;
                        break;
                    }
                }

                TimedAnimSample a = _remoteSamples[idxA];
                TimedAnimSample b = _remoteSamples[idxB];
                double span = b.Timestamp - a.Timestamp;
                float alpha = span > 0.00001 ? Mathf.Clamp01((float)((targetTime - a.Timestamp) / span)) : 1f;

                targetMoveX = Mathf.Lerp(
                    PlayerAnimNetState.DequantizeAxis(a.State.MoveXQuantized),
                    PlayerAnimNetState.DequantizeAxis(b.State.MoveXQuantized),
                    alpha);
                targetMoveY = Mathf.Lerp(
                    PlayerAnimNetState.DequantizeAxis(a.State.MoveYQuantized),
                    PlayerAnimNetState.DequantizeAxis(b.State.MoveYQuantized),
                    alpha);
                targetPitch = Mathf.Lerp(
                    PlayerAnimNetState.DequantizePitch(a.State.AimPitchCentideg),
                    PlayerAnimNetState.DequantizePitch(b.State.AimPitchCentideg),
                    alpha);
                activeState = alpha >= 0.5f ? b.State : a.State;
            }

            float clampedDt = Mathf.Clamp(dt, 0f, 0.05f);
            float follow = clampedDt > 0f ? 1f - Mathf.Exp(-20f * clampedDt) : 1f;
            CurrentInterpolatedMoveX = Mathf.Lerp(CurrentInterpolatedMoveX, targetMoveX, follow);
            CurrentInterpolatedMoveY = Mathf.Lerp(CurrentInterpolatedMoveY, targetMoveY, follow);
            CurrentInterpolatedAimPitch = Mathf.Lerp(CurrentInterpolatedAimPitch, targetPitch, follow);

            ApplyRigParameters(
                CurrentInterpolatedMoveX,
                CurrentInterpolatedMoveY,
                CurrentInterpolatedAimPitch,
                in activeState,
                isRemote: true);
        }

        private void EnqueueRemoteState(in PlayerAnimNetState state, double timestampSeconds)
        {
            LatestRemoteState = state;

            if (_remoteSampleCount < RemoteBufferCapacity)
            {
                _remoteSamples[_remoteSampleCount] = new TimedAnimSample
                {
                    Timestamp = timestampSeconds,
                    State = state
                };
                _remoteSampleCount++;
            }
            else
            {
                // Shift fixed 16-slot array left by 1 (zero heap allocations)
                for (int i = 1; i < RemoteBufferCapacity; i++)
                    _remoteSamples[i - 1] = _remoteSamples[i];

                _remoteSamples[RemoteBufferCapacity - 1] = new TimedAnimSample
                {
                    Timestamp = timestampSeconds,
                    State = state
                };
            }

            // Ensure chronological order for out-of-order edge jitter
            for (int i = _remoteSampleCount - 1; i > 0; i--)
            {
                if (_remoteSamples[i].Timestamp < _remoteSamples[i - 1].Timestamp)
                {
                    TimedAnimSample tmp = _remoteSamples[i - 1];
                    _remoteSamples[i - 1] = _remoteSamples[i];
                    _remoteSamples[i] = tmp;
                }
                else
                {
                    break;
                }
            }

            // Monotonic ActionCounter dispatch (wraparound-safe 255 -> 0)
            if (!_hasActionBaseline)
            {
                _hasActionBaseline = true;
                _lastProcessedActionCounter = state.ActionCounter;
                if (state.LastActionType != PlayerAnimNetState.ActionNone)
                    DispatchActionToRig(state.LastActionType, state.WeaponSlot, isRemote: true);
            }
            else if (PlayerAnimNetState.IsActionCounterNewer(state.ActionCounter, _lastProcessedActionCounter))
            {
                _lastProcessedActionCounter = state.ActionCounter;
                DispatchActionToRig(state.LastActionType, state.WeaponSlot, isRemote: true);
            }
        }

        private void ApplyStateImmediate(in PlayerAnimNetState state, float dt, bool isRemote)
        {
            float moveX = PlayerAnimNetState.DequantizeAxis(state.MoveXQuantized);
            float moveY = PlayerAnimNetState.DequantizeAxis(state.MoveYQuantized);
            float pitch = PlayerAnimNetState.DequantizePitch(state.AimPitchCentideg);
            CurrentInterpolatedMoveX = moveX;
            CurrentInterpolatedMoveY = moveY;
            CurrentInterpolatedAimPitch = pitch;

            ApplyRigParameters(moveX, moveY, pitch, in state, isRemote);
            _vfxBridge?.TickVfx(dt);
        }

        private void ApplyRigParameters(
            float moveX,
            float moveY,
            float aimPitchDegrees,
            in PlayerAnimNetState state,
            bool isRemote)
        {
            if (isRemote)
                _vfxBridge?.SetEquippedWeaponSlot(state.WeaponSlot);

            if (_rigController == null)
                return;

            bool isSprinting = state.HasFlag(PlayerAnimFlags.Sprinting);
            bool isCrouching = state.HasFlag(PlayerAnimFlags.Crouching);
            bool isGrounded = state.HasFlag(PlayerAnimFlags.Grounded);
            bool isAds = state.HasFlag(PlayerAnimFlags.Ads);
            bool isDowned = state.HasFlag(PlayerAnimFlags.Downed);
            bool isReviving = state.HasFlag(PlayerAnimFlags.Reviving);

            _rigController.ApplyLocomotion(moveX, moveY, isSprinting, isCrouching, isGrounded);

            WeaponId weaponId = CoopWeaponIndexMap.FromByte(state.WeaponSlot);
            int archetype = (weaponId.Value == "wpn_m9_9mm" || weaponId.Value == "wpn_357_revolver") ? 0 : 1;
            _rigController.ApplyUpperBodyState(aimPitchDegrees, archetype, isAds, isDowned, isReviving);
        }

        private void DispatchActionToRig(byte actionType, byte weaponSlot, bool isRemote)
        {
            switch (actionType)
            {
                case PlayerAnimNetState.ActionFire:
                    ProcessedFireCount++;
                    _rigController?.TriggerFire();
                    _bodyController?.TriggerFire(0);
                    if (isRemote)
                        _vfxBridge?.PlayRemoteMuzzleFlash(weaponSlot);
                    break;
                case PlayerAnimNetState.ActionReload:
                    ProcessedReloadCount++;
                    _rigController?.TriggerReload();
                    _bodyController?.TriggerReload();
                    break;
                case PlayerAnimNetState.ActionMelee:
                    ProcessedMeleeCount++;
                    _rigController?.TriggerMelee();
                    _bodyController?.TriggerMelee(0);
                    break;
                case PlayerAnimNetState.ActionThrowGrenade:
                    _bodyController?.TriggerThrowGrenade(0);
                    break;
                case PlayerAnimNetState.ActionRoll:
                    _bodyController?.TriggerRoll();
                    break;
                case PlayerAnimNetState.ActionJump:
                    _bodyController?.TriggerJump(false);
                    break;
                case PlayerAnimNetState.ActionHitReact:
                    _bodyController?.TriggerHitReact(1);
                    break;
                case PlayerAnimNetState.ActionDeath:
                    _bodyController?.TriggerDeath(0);
                    break;
                case PlayerAnimNetState.ActionRevive:
                    _bodyController?.TriggerRevive();
                    break;
                case PlayerAnimNetState.ActionEquip:
                    _bodyController?.TriggerEquip(4);
                    break;
                case PlayerAnimNetState.ActionMisc:
                    _bodyController?.TriggerMisc(1);
                    break;
                case PlayerAnimNetState.ActionSocial:
                    _bodyController?.TriggerSocial(1, false);
                    break;
                case PlayerAnimNetState.ActionIdleBreak:
                    _bodyController?.TriggerIdleBreak();
                    break;
            }
        }

        private void TeardownSyncState()
        {
#if LS_HAS_NGO
            if (_isNetSubscribed)
            {
                _netAnimState.OnValueChanged -= HandleNetAnimStateChanged;
                _isNetSubscribed = false;
            }
#endif
            _vfxBridge?.ReleaseAllPooledVfx();
            if (_rigController != null)
            {
                _rigController.DetachWorldWeapon();
                if (_rigController.IkRig != null)
                    _rigController.IkRig.weight = 0f;
            }

            _remoteSampleCount = 0;
            _hasPendingActionFlush = false;
            _lastProcessedActionCounter = 0;
            _hasActionBaseline = false;
            _sendAccumulatorSeconds = 0f;
        }

        private bool IsNgoSpawned()
        {
#if LS_HAS_NGO
            return IsSpawned;
#else
            return false;
#endif
        }
    }
}
